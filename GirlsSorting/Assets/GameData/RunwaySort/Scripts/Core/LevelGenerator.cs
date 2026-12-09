using System;
using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>
    /// Turns a <see cref="LevelSpec"/> (one row of the level sheet) into a complete, proven-solvable
    /// <see cref="LevelDefinition"/>.
    ///
    /// The sheet fixes what the player sees at the start; this fills in what it leaves open: the colors under "?"
    /// bags, the models behind locks, every ramp that rolls in later, and the door colors. It works in three steps:
    ///
    ///  1. Plan. Pick an order for the collections and give each one its models, only ever from ramps that are on
    ///     the board (and unlocked) by the time that collection is due. That makes progress possible at every step.
    ///  2. Dress. Hand out door colors along the same plan and bag some of the models on later ramps.
    ///  3. Prove. Run the real rules through <see cref="BoardSolver"/>. Unsolvable candidates are thrown away.
    ///
    /// If the sheet's exact layout cannot be made to work it relaxes in tiers: pad the layout with a model or two,
    /// then keep only its shape, then build a fresh board from the row's numbers. Everything is seeded, so a bake is
    /// reproducible.
    /// </summary>
    public sealed class LevelGenerator
    {
        /// <summary>The sheet's start layout exactly as transcribed.</summary>
        public const int TierExact = 0;
        /// <summary>The layout plus 1–3 extra models (for layouts that do not hold one complete collection).</summary>
        public const int TierPadded = 1;
        /// <summary>The layout minus 1–4 models (for layouts with no room to make a first move).</summary>
        public const int TierLoosened = 2;
        /// <summary>The layout's shape only: same line lengths, bags and locks, colors re-dealt.</summary>
        public const int TierShape = 3;
        /// <summary>A fresh board built from the row's numbers.</summary>
        public const int TierFree = 4;

        public sealed class Settings
        {
            /// <summary>Solver budget per candidate.</summary>
            public int solverNodes = 150000;
            public int attemptsPerTier = 60;
            /// <summary>PlaytestBot games per candidate when the spec has a target band (0 = ignore bands).</summary>
            public int playtestGames = 60;
            /// <summary>Solvable candidates to try for a target band before keeping the closest.</summary>
            public int bandCandidates = 27;
        }

        public sealed class Report
        {
            public bool success;
            public int tier;
            public int attempt;
            public int candidatesTried;
            public int candidatesRejectedByPlanner;
            public int solverNodes;
            public int solutionMoves;
            /// <summary>PlaytestBot win rate of the kept candidate (-1 = no target band).</summary>
            public int playtestWin = -1;
            public int candidatesPlaytested;
            /// <summary>Why candidates were thrown away, indexed by the Reject* constants.</summary>
            public readonly int[] rejects = new int[RejectCount];
        }

        public const int RejectStart = 0;
        public const int RejectQueue = 1;
        public const int RejectSets = 2;
        public const int RejectPlan = 3;
        public const int RejectNotMixed = 4;
        public const int RejectUnsolved = 5;
        public const int RejectProvenLost = 6;
        public const int RejectCount = 7;

        sealed class Cell
        {
            public DressColor fixedColor;
            public DressColor color;
            public bool covered;
            public int set = -1;
            public Ramp ramp;
        }

        sealed class Ramp
        {
            public readonly List<Cell> cells = new List<Cell>();
            public LockType lockType;
            public DressColor lockColor;
            public int lockCount;
            public int lockRemaining;
            public DressColor door;
            /// <summary>A white door: a holding ramp no collection ever leaves through.</summary>
            public bool white;
            /// <summary>Door color fixed by the sheet layout (None = the generator chooses).</summary>
            public DressColor fixedDoor;
            /// <summary>White door fixed by the layout ("[W]").</summary>
            public bool fixedWhite;
            /// <summary>Number of collections after which this ramp's models can be reached (0 = from the start).</summary>
            public int availableAt;
            /// <summary>Incoming ramps: collections after which it rolls in (0 = on the board from the start).</summary>
            public int arriveAt;
            public int openedAt = -1;
            public bool consumed;
            // Planner scratch: open cells reachable this step, and how many the current collection has taken.
            public int openNow;
            public int takenNow;

            /// <summary>
            /// How many of this ramp's models one collection may take. Ramps the generator fills itself (incoming and
            /// locked ones) stay mixed; the sheet's own "?" cells are left free.
            /// </summary>
            public int PerSetCap
            {
                get
                {
                    // A reference wrap's models are all unknown, so one collection may take up to all but one of them.
                    if (refLock) return Math.Max(1, cells.Count - 1);
                    return isQueue || lockType != LockType.None ? Math.Max(1, (cells.Count + 1) / 2) : int.MaxValue;
                }
            }
            public bool isQueue;
            public bool refLock;

            public Cell Add(DressColor fixedColor, bool covered)
            {
                var cell = new Cell { fixedColor = fixedColor, covered = covered, ramp = this };
                cells.Add(cell);
                return cell;
            }
        }

        const int Unreachable = int.MaxValue;
        static readonly int[] NeedWeight = { 120, 40, 18, 9, 5, 3, 2 };

        /// <summary>Debug hook: receives a line whenever the planner rejects a candidate.</summary>
        public static Action<string> Trace;
        readonly BoardSolver _solver = new BoardSolver();
        readonly PlaytestBot _bot = new PlaytestBot();
        // Candidate style, varied by attempt so a target band has different boards to choose from:
        // how collections pick their models (0 = by difficulty, 1 = oldest first, flowing; 2 = evenly, tangled)
        // and how many covered models ride in on later ramps (percent of the sheet's number).
        int _style;
        int _coverPercent = 100;
        int _revealPercent;
        static readonly int[] CoverPercents = { 100, 0, 160 };
        static readonly int[] RevealPercents = { 0, 50, 100 };
        readonly BoardState _board = new BoardState();
        readonly List<Cell> _pool = new List<Cell>();
        readonly List<int> _weights = new List<int>();
        readonly int[] _fixedAvail = new int[DressColors.Count + 1];
        readonly int[] _fixedLeft = new int[DressColors.Count + 1];

        public LevelDefinition Generate(LevelSpec spec, Settings settings, out Report report)
        {
            report = new Report();
            bool banded = settings.playtestGames > 0 && spec.playtestMax >= 0;
            LevelDefinition best = null;
            int bestDistance = int.MaxValue;

            bool isReference = spec.reference.Count > 0;
            int arrangements = isReference ? CountArrangements(spec) : 0;
            int arrangementCap = Math.Max(1, Math.Min(arrangements, spec.maxArrangements));
            // Reference levels may also try one or two extra empty white ramps (more parking than the reference), which our
            // door rule and one-row board can need; only when the band is not met without it.
            int whiteSteps = banded ? spec.maxExtraWhites + 1 : 1;
            int attemptsPerTier = isReference ? 9 * arrangementCap * whiteSteps : settings.attemptsPerTier;
            int firstTier = spec.HasLayout || isReference ? TierExact : TierFree;
            for (int tier = firstTier; tier <= TierFree; tier++)
            {
                // Without a band the first solvable tier wins. With one, a missed band may try the next tiers
                // (padded = a little harder, loosened = a little easier, same shape = colors re-dealt), but never
                // a fresh board, and a looser tier must beat the sheet's own layout clearly to replace it.
                if (best != null && (!banded || bestDistance == 0 || tier == TierFree)) break;
                if ((spec.exact || isReference) && tier > TierExact) break;
                int solvedHere = 0;
                for (int attempt = 0; attempt < attemptsPerTier; attempt++)
                {
                    report.candidatesTried++;
                    var rng = new Rng((ulong)spec.SeedLevel * 1000003UL + (ulong)tier * 10007UL + (ulong)attempt);
                    // Attempt 0 is always the plain style, so levels without a target bake as before.
                    _style = banded ? attempt % 3 : 0;
                    _coverPercent = banded ? CoverPercents[(attempt / 3) % CoverPercents.Length] : 100;
                    _revealPercent = banded ? RevealPercents[(attempt / 9) % RevealPercents.Length] : 0;
                    // A level copied from the reference keeps its covered models exactly as drawn.
                    if (spec.exact) { _revealPercent = 0; _coverPercent = 100; }
                    if (isReference)
                    {
                        // Each board/queue split is tried with three planner styles and three reveal levels: our door
                        // rule and one-row board make the reference harder, so showing some "?" is allowed.
                        // Without a band: the plain split only. With one: each split is tried with 0, 1 and 2 extra
                        // white ramps before moving on, so easier versions are in reach of the candidate budget.
                        int arrangement = attempt / (9 * whiteSteps);
                        int extraWhites = (attempt / 9) % whiteSteps;
                        if (arrangement >= arrangementCap) break;
                        if (!Arrange(spec, arrangement, extraWhites)) continue;
                        _style = attempt % 3;
                        _revealPercent = banded ? RevealPercents[(attempt / 3) % 3] : 0;
                        _coverPercent = 100;
                        if (spec.revealPercent >= 0) _revealPercent = spec.revealPercent;
                    }
                    int reject;
                    LevelDefinition def = TryBuild(spec, tier, attempt, rng, out reject);
                    if (def == null)
                    {
                        report.candidatesRejectedByPlanner++;
                        report.rejects[reject]++;
                        continue;
                    }

                    // Too few ways to begin: skip before the costly solve and play test.
                    if (FirstCollectionOptions(def) < spec.minFirstOptions)
                    {
                        report.rejects[RejectPlan]++;
                        continue;
                    }

                    _board.Load(def);
                    // A tutorial line must be legal on this board and leave it winnable.
                    if (!PlayTutorial(spec, def))
                    {
                        report.rejects[RejectUnsolved]++;
                        continue;
                    }
                    BoardSolver.Result result = _solver.Solve(_board, settings.solverNodes);
                    report.solverNodes += result.nodes;
                    if (!result.solved)
                    {
                        report.rejects[result.exhausted ? RejectProvenLost : RejectUnsolved]++;
                        continue;
                    }

                    def.solutionMoves = result.moves;
                    def.generatorTier = tier;
                    def.generatorAttempt = attempt;

                    int distance = 0;
                    if (banded)
                    {
                        report.candidatesPlaytested++;
                        def.playtestWin = _bot.WinPercent(def, spec.playtestGames > 0 ? spec.playtestGames : settings.playtestGames, (ulong)spec.SeedLevel * 7919UL + 17UL);
                        if (def.playtestWin < spec.playtestMin) distance = spec.playtestMin - def.playtestWin;
                        else if (def.playtestWin > spec.playtestMax) distance = def.playtestWin - spec.playtestMax;
                        def.playtestEarlyStuck = _bot.EarlyStuckPercent;
                        // A level should get harder as it goes on, not be tight from the first move.
                        if (spec.maxEarlyStuck >= 0 && def.playtestEarlyStuck > spec.maxEarlyStuck)
                            distance += (def.playtestEarlyStuck - spec.maxEarlyStuck + 1) / 2;
                    }
                    int margin = best != null && tier != report.tier ? 6 : 0;
                    if (distance + margin < bestDistance)
                    {
                        best = def;
                        bestDistance = distance;
                        report.tier = tier;
                        report.attempt = attempt;
                        report.solutionMoves = result.moves;
                        report.playtestWin = def.playtestWin;
                    }
                    solvedHere++;
                    if (distance == 0 || solvedHere >= (isReference ? 3 * settings.bandCandidates : settings.bandCandidates)) break;
                }
            }
            report.success = best != null;
            return best;
        }

        // ------------------------------------------------------------------ reference levels

        sealed class Bottle
        {
            public RampSpec spec;
            public int index;
            public bool white;
        }

        readonly List<Bottle> _bottles = new List<Bottle>();
        readonly List<Bottle> _whites = new List<Bottle>();
        readonly List<Bottle> _filled = new List<Bottle>();
        readonly List<int> _combo = new List<int>();

        void SortBottles(LevelSpec spec, out int boardSize, out int boardWhites, out int pick)
        {
            _bottles.Clear(); _whites.Clear(); _filled.Clear();
            for (int i = 0; i < spec.reference.Count; i++)
            {
                RampSpec rs = spec.reference[i];
                var b = new Bottle { spec = rs, index = i, white = rs.whiteDoor };
                _bottles.Add(b);
                if (b.white) _whites.Add(b); else _filled.Add(b);
            }
            // Every collection needs its own colored door, so bottles beyond the goal are white; when the reference
            // has more filled bottles than colors, the last plain ones become white too.
            int extra = spec.reference.Count - spec.goal - _whites.Count;
            for (int i = _filled.Count - 1; i >= 0 && extra > 0; i--)
            {
                if (_filled[i].spec.IsLocked) continue;
                _filled[i].white = true;
                _whites.Add(_filled[i]);
                _filled.RemoveAt(i);
                extra--;
            }
            // Open bottles are tried on the board before wrapped ones: a level only moves on through collections.
            _filled.Sort((a, b) => a.spec.IsLocked != b.spec.IsLocked ? (a.spec.IsLocked ? 1 : -1) : a.index - b.index);
            boardSize = Math.Min(LevelSpec.MaxStartRamps, spec.reference.Count);
            // White ramps that hold models start on the board (their models would otherwise arrive last, behind
            // everything), then up to two empty ones for parking.
            int filledWhites = _whites.Count - CountEmpty(_whites);
            int emptyOnBoard = Math.Min(Math.Min(CountEmpty(_whites), 2), Math.Max(0, boardSize - 1 - filledWhites));
            boardWhites = Math.Min(filledWhites, boardSize - 1) + emptyOnBoard;
            pick = Math.Min(boardSize - boardWhites, _filled.Count);
            boardWhites = boardSize - pick > boardWhites ? Math.Min(_whites.Count, boardSize - pick) : boardWhites;
        }

        static int CountEmpty(List<Bottle> bottles)
        {
            int n = 0;
            for (int i = 0; i < bottles.Count; i++) if (bottles[i].spec.cells.Count == 0) n++;
            return n;
        }

        int CountArrangements(LevelSpec spec)
        {
            int boardSize, boardWhites, pick;
            SortBottles(spec, out boardSize, out boardWhites, out pick);
            long c = 1;
            for (int i = 0; i < pick; i++) c = c * (_filled.Count - i) / (i + 1);
            return (int)Math.Min(c, 1000);
        }

        /// <summary>
        /// Fills the spec's layout and queue from its reference bottles: up to six on screen (the empty white ramps
        /// first, for parking), the rest rolling in in screenshot order. <paramref name="arrangement"/> picks which
        /// filled bottles start on the board, in lexicographic order, so the first is "the first ones in the video".
        /// </summary>
        bool Arrange(LevelSpec spec, int arrangement, int extraWhites)
        {
            int boardSize, boardWhites, pick;
            SortBottles(spec, out boardSize, out boardWhites, out pick);
            _combo.Clear();
            for (int i = 0; i < pick; i++) _combo.Add(i);
            for (int a = 0; a < arrangement; a++)
            {
                int k = pick - 1;
                while (k >= 0 && _combo[k] == _filled.Count - pick + k) k--;
                if (k < 0) return false;
                _combo[k]++;
                for (int m = k + 1; m < pick; m++) _combo[m] = _combo[m - 1] + 1;
            }

            var onBoard = new bool[_bottles.Count];
            for (int i = 0; i < pick; i++) onBoard[_filled[_combo[i]].index] = true;
            int whitesPlaced = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _whites.Count && whitesPlaced < boardWhites; i++)
                    if ((_whites[i].spec.cells.Count > 0) == (pass == 0) && !onBoard[_whites[i].index])
                    {
                        onBoard[_whites[i].index] = true;
                        whitesPlaced++;
                    }

            spec.layout.Clear();
            spec.queueLayout.Clear();
            int covered = 0;
            for (int e = 0; e < extraWhites; e++)
            {
                // One more empty white ramp in place of the last filled bottle on the board, which rolls in instead.
                int last = -1;
                for (int i = _bottles.Count - 1; i >= 0; i--) if (onBoard[i] && !_bottles[i].white) { last = i; break; }
                if (last < 0) return false;
                onBoard[last] = false;
                spec.layout.Add(new RampSpec { whiteDoor = true });
            }
            for (int i = 0; i < _bottles.Count; i++)
            {
                if (!onBoard[i]) continue;
                spec.layout.Add(Copy(_bottles[i]));
                if (!_bottles[i].spec.IsLocked)
                    for (int c = 0; c < _bottles[i].spec.cells.Count; c++) if (_bottles[i].spec.cells[c].covered) covered++;
            }
            // Incoming: colored bottles in screenshot order, then the white ones (white ramps always come last).
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _bottles.Count; i++)
                    if (!onBoard[i] && _bottles[i].white == (pass == 1)) spec.queueLayout.Add(Copy(_bottles[i]));
            spec.ramps = spec.layout.Count;
            spec.covered = covered;
            spec.queueCovered = 0;
            return true;
        }

        static RampSpec Copy(Bottle b)
        {
            var rs = new RampSpec { lockType = b.spec.lockType, lockColor = b.spec.lockColor, lockCount = b.spec.lockCount, whiteDoor = b.white };
            for (int c = 0; c < b.spec.cells.Count; c++) rs.cells.Add(b.spec.cells[c]);
            return rs;
        }

        /// <summary>Plays the spec's tutorial line on <c>_board</c> and stores it on the level. False if a move is illegal.</summary>
        bool PlayTutorial(LevelSpec spec, LevelDefinition def)
        {
            if (string.IsNullOrEmpty(spec.tutorial)) return true;
            string[] tokens = spec.tutorial.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var moves = new int[tokens.Length * 3];
            for (int i = 0; i < tokens.Length; i++)
            {
                string[] parts = tokens[i].Split('/', '>');
                if (parts.Length != 3) throw new FormatException("Bad tutorial move '" + tokens[i] + "' on level " + spec.level);
                moves[i * 3] = int.Parse(parts[0]);
                moves[i * 3 + 1] = int.Parse(parts[1]);
                moves[i * 3 + 2] = int.Parse(parts[2]);
                if (!_board.TryMove(moves[i * 3], moves[i * 3 + 1], moves[i * 3 + 2])) return false;
            }
            def.tutorialMoves = moves;
            def.tutorialTips = spec.tutorialTips != null ? (string[])spec.tutorialTips.Clone() : new string[0];
            return true;
        }

        // ------------------------------------------------------------------ candidate construction

        LevelDefinition TryBuild(LevelSpec spec, int tier, int attempt, Rng rng, out int reject)
        {
            int capacity = spec.capacity;
            int goal = spec.goal;

            reject = RejectStart;
            List<Ramp> start = tier == TierFree ? BuildFreeStart(spec, rng) : BuildLayoutStart(spec, tier, attempt, rng);
            if (start == null) return null;

            // As in the reference game: the first ramp on the board is the only white one; every other start ramp
            // has a colored door, empty and locked ones included.
            // A layout may name its white ramps ("[W]", e.g. two empty bottles in the reference); otherwise the
            // first ramp without a fixed door is the white one.
            int whiteStart = 0;
            for (int i = 0; i < start.Count; i++)
                if (start[i].fixedWhite) { start[i].white = true; whiteStart++; }
            if (whiteStart == 0 && spec.reference.Count == 0)
            {
                int firstWhite = 0;
                while (firstWhite < start.Count && (start[firstWhite].lockType != LockType.None || start[firstWhite].fixedDoor != DressColor.None))
                    firstWhite++;
                if (firstWhite == start.Count) return null;
                start[firstWhite].white = true;
                whiteStart = 1;
            }

            int startCells = 0;
            for (int i = 0; i < start.Count; i++) startCells += start[i].cells.Count;
            int remaining = goal * capacity - startCells;
            if (remaining < 0) return null;

            reject = RejectQueue;
            List<Ramp> queue = spec.queueLayout.Count > 0
                ? BuildFixedQueue(spec, remaining)
                : BuildQueue(spec, start.Count - whiteStart, remaining, rng);
            if (queue == null) return null;

            var all = new List<Ramp>(start.Count + queue.Count);
            all.AddRange(start);
            all.AddRange(queue);

            reject = RejectSets;
            int[] sets = DecideSets(spec, all, rng);
            if (sets == null) return null;

            reject = RejectPlan;
            DressColor[] order = PlanCollections(spec, all, start, sets, rng);
            if (order == null) return null;

            if (!AssignDoors(all, order, rng)) { if (Trace != null) Trace("doors failed"); return null; }
            CoverQueueModels(spec, queue, rng);
            // An eased level that shows every "?" shows them on the incoming ramps too (ropes keep theirs).
            if (spec.revealPercent >= 100)
                for (int r = 0; r < all.Count; r++)
                    if (all[r].lockType == LockType.None)
                        for (int c = 0; c < all[r].cells.Count; c++) all[r].cells[c].covered = false;

            reject = RejectNotMixed;
            if (!LooksMixed(all, capacity)) return null;
            return ToDefinition(spec, start, queue);
        }

        /// <summary>The sheet's start layout. Colors the sheet recorded are fixed; "?" and locked cells are open.</summary>
        List<Ramp> BuildLayoutStart(LevelSpec spec, int tier, int attempt, Rng rng)
        {
            int capacity = spec.capacity;
            var ramps = new List<Ramp>(spec.layout.Count);
            int layoutCovered = 0;

            for (int r = 0; r < spec.layout.Count; r++)
            {
                RampSpec rs = spec.layout[r];
                // Re-dealt colors (Shape tier) would not fit the recorded doors, so those are dropped there.
                var ramp = new Ramp { fixedDoor = tier >= TierShape ? DressColor.None : rs.door, fixedWhite = rs.whiteDoor };
                if (rs.IsLocked)
                {
                    FillLockedRamp(ramp, rs, capacity, rng);
                }
                else
                {
                    for (int c = 0; c < rs.cells.Count; c++)
                    {
                        CellSpec cs = rs.cells[c];
                        ramp.Add(tier >= TierShape || cs.covered ? DressColor.None : cs.color, cs.covered);
                        if (cs.covered) layoutCovered++;
                    }
                }
                ramps.Add(ramp);
            }

            // The sheet's covered count is sometimes higher than the "?" it drew; the rest wait behind the locks.
            HideBehindLocks(ramps, spec.covered - layoutCovered, rng);

            // Target bands may ask for a gentler board: show some of the sheet's "?" models uncovered.
            if (_revealPercent > 0)
            {
                _pool.Clear();
                for (int r = 0; r < ramps.Count; r++)
                    if (ramps[r].lockType == LockType.None)
                        for (int c = 0; c < ramps[r].cells.Count; c++)
                            if (ramps[r].cells[c].covered) _pool.Add(ramps[r].cells[c]);
                rng.Shuffle(_pool);
                int reveal = (_pool.Count * _revealPercent + 99) / 100;
                for (int i = 0; i < reveal; i++) _pool[i].covered = false;
            }

            if (tier == TierLoosened)
            {
                int drop = 1 + attempt % 4;
                for (int d = 0; d < drop; d++)
                {
                    // Take from the fullest lines, never the model at the end (the one the sheet shows on top).
                    _weights.Clear();
                    for (int r = 0; r < ramps.Count; r++)
                    {
                        Ramp ramp = ramps[r];
                        _weights.Add(ramp.lockType == LockType.None && ramp.cells.Count >= 3 ? 1 << Math.Min(8, ramp.cells.Count) : 0);
                    }
                    int pick = rng.PickWeighted(_weights);
                    if (pick < 0) break;
                    List<Cell> cells = ramps[pick].cells;
                    _pool.Clear();
                    for (int c = 0; c < cells.Count - 1; c++)
                        if (!cells[c].covered) _pool.Add(cells[c]);
                    if (_pool.Count == 0) continue;
                    cells.Remove(_pool[rng.Range(_pool.Count)]);
                }
            }

            if (tier == TierPadded)
            {
                int pad = 1 + attempt % 3;
                for (int p = 0; p < pad; p++)
                {
                    _pool.Clear();
                    for (int r = 0; r < ramps.Count; r++)
                    {
                        Ramp ramp = ramps[r];
                        if (ramp.lockType == LockType.None && ramp.cells.Count > 0 && ramp.cells.Count < capacity)
                            _pool.Add(ramp.cells[0]);
                    }
                    if (_pool.Count == 0) break;
                    Ramp target = _pool[rng.Range(_pool.Count)].ramp;
                    // Insert towards the door so the model the player can reach stays the one the sheet shows.
                    target.cells.Insert(rng.Range(target.cells.Count), new Cell { ramp = target });
                }
            }

            UncoverLineEnds(ramps);
            return ramps;
        }

        /// <summary>A start board built from the row's numbers alone (used when the sheet has no layout, or as a last resort).</summary>
        List<Ramp> BuildFreeStart(LevelSpec spec, Rng rng)
        {
            int capacity = spec.capacity;
            int count = spec.ramps;
            int empties = spec.empties;
            var locks = new List<RampSpec>();
            int covered = spec.covered;

            if (spec.HasLayout)
            {
                empties = 0;
                for (int r = 0; r < spec.layout.Count; r++)
                {
                    if (spec.layout[r].IsLocked) locks.Add(spec.layout[r]);
                    else if (spec.layout[r].cells.Count == 0) empties++;
                }
            }
            else
            {
                locks.AddRange(spec.freeLocks);
            }

            int normal = count - empties - locks.Count;
            if (normal <= 0) return null;

            var slots = new List<int>(count);
            for (int i = 0; i < count; i++) slots.Add(i);
            rng.Shuffle(slots);
            // The first ramp is the white holding ramp, so it is never a lock: it gets models.
            slots.Remove(0);
            slots.Add(0);

            var ramps = new List<Ramp>(count);
            for (int i = 0; i < count; i++) ramps.Add(new Ramp());

            int cursor = 0;
            cursor += empties; // the first `empties` shuffled slots stay empty
            for (int l = 0; l < locks.Count; l++) FillLockedRamp(ramps[slots[cursor++]], locks[l], capacity, rng);

            var open = new List<Ramp>(normal);
            for (; cursor < count; cursor++) open.Add(ramps[slots[cursor]]);

            int fillPercent = spec.ShapeDifficulty != LevelDifficulty.Normal ? 80 : 72;
            int target = Math.Max(normal, Math.Min(normal * capacity - 1, normal * capacity * fillPercent / 100));
            for (int i = 0; i < open.Count; i++) open[i].Add(DressColor.None, false);
            int placed = normal;
            int guard = 0;
            while (placed < target && guard++ < 1000)
            {
                Ramp ramp = open[rng.Range(open.Count)];
                if (ramp.cells.Count >= capacity) continue;
                ramp.Add(DressColor.None, false);
                placed++;
            }

            // Bag models anywhere except the end of a line.
            _pool.Clear();
            for (int i = 0; i < open.Count; i++)
                for (int c = 0; c < open[i].cells.Count - 1; c++) _pool.Add(open[i].cells[c]);
            rng.Shuffle(_pool);
            int bagged = Math.Min(covered, _pool.Count);
            for (int i = 0; i < bagged; i++) _pool[i].covered = true;
            HideBehindLocks(ramps, covered - bagged, rng);

            return ramps;
        }

        static void FillLockedRamp(Ramp ramp, RampSpec spec, int capacity, Rng rng)
        {
            ramp.lockType = spec.lockType;
            ramp.lockColor = spec.lockColor;
            ramp.lockCount = spec.lockCount;
            ramp.lockRemaining = spec.lockCount;
            ramp.availableAt = Unreachable;
            // A reference wrap lists its models ("#Y ? ? ? ?"); otherwise the rope hides two or three.
            ramp.refLock = spec.cells.Count > 0;
            int n = spec.cells.Count > 0 ? Math.Min(capacity, spec.cells.Count)
                : rng == null ? capacity - 1 : Math.Max(2, capacity - 1 - rng.Range(2));
            for (int i = 0; i < n; i++) ramp.Add(DressColor.None, false);
        }

        void HideBehindLocks(List<Ramp> ramps, int missing, Rng rng)
        {
            if (missing <= 0) return;
            _pool.Clear();
            for (int r = 0; r < ramps.Count; r++)
            {
                if (ramps[r].lockType == LockType.None) continue;
                for (int c = 0; c < ramps[r].cells.Count - 1; c++)
                    if (!ramps[r].cells[c].covered) _pool.Add(ramps[r].cells[c]);
            }
            rng.Shuffle(_pool);
            for (int i = 0; i < _pool.Count && i < missing; i++) _pool[i].covered = true;
        }

        /// <summary>The model at the end of a line is always visible, so a trailing "?" swaps with the model before it.</summary>
        static void UncoverLineEnds(List<Ramp> ramps)
        {
            for (int r = 0; r < ramps.Count; r++)
            {
                List<Cell> cells = ramps[r].cells;
                int last = cells.Count - 1;
                if (last < 0 || !cells[last].covered) continue;
                int swap = last - 1;
                while (swap >= 0 && cells[swap].covered) swap--;
                if (swap >= 0)
                {
                    Cell t = cells[swap];
                    cells[swap] = cells[last];
                    cells[last] = t;
                }
                else
                {
                    cells[last].covered = false;
                }
            }
        }

        /// <summary>
        /// The ramps that roll in, shaped like the reference game's: one colored ramp for every collection the
        /// colored start ramps cannot cover, then white ramps last: as few as can carry the models that do not fit
        /// on the colored ones, and at least one. With the white ramp on the start board that usually makes two
        /// white ramps per level, and always exactly <c>goal</c> colored ones. Colored ramps arrive as full as the
        /// remaining models allow; white ramps carry the rest and often arrive empty.
        /// </summary>
        /// <summary>Incoming ramps exactly as the spec lists them (reference bottles that do not fit on screen).</summary>
        static List<Ramp> BuildFixedQueue(LevelSpec spec, int remaining)
        {
            var queue = new List<Ramp>(spec.queueLayout.Count);
            int cells = 0;
            for (int i = 0; i < spec.queueLayout.Count; i++)
            {
                RampSpec rs = spec.queueLayout[i];
                var ramp = new Ramp { isQueue = true, availableAt = i + 1, arriveAt = i + 1, white = rs.whiteDoor, fixedWhite = rs.whiteDoor, fixedDoor = rs.door };
                if (rs.IsLocked)
                {
                    FillLockedRamp(ramp, rs, spec.capacity, null);
                    ramp.isQueue = false; // a rope keeps its own models; no per-collection cap
                    ramp.arriveAt = i + 1;
                }
                else
                {
                    for (int c = 0; c < rs.cells.Count; c++)
                        ramp.Add(rs.cells[c].covered ? DressColor.None : rs.cells[c].color, rs.cells[c].covered);
                }
                cells += rs.cells.Count;
                queue.Add(ramp);
            }
            return cells == remaining ? queue : null;
        }

        static List<Ramp> BuildQueue(LevelSpec spec, int coloredStart, int remaining, Rng rng)
        {
            int capacity = spec.capacity;
            int colored = spec.goal - coloredStart;
            // A start board that already holds every model (level 1: one red line to finish) needs nothing rolling in.
            if (colored == 0 && remaining == 0) return new List<Ramp>();
            if (colored < 1) return null;
            int whites = Math.Max(1, (remaining - colored * capacity + capacity - 1) / capacity);
            // A ramp's models can only leave in collections made after it rolls in: ramp i arrives after i
            // collections, so the last white ramp must still leave at least one collection to come.
            if (colored + whites >= spec.goal) return null;

            // As in the reference, colored incoming ramps arrive as full as the models allow; white ones carry only
            // what does not fit (often nothing).
            int low = Math.Max(0, remaining - whites * capacity);
            int high = Math.Min(remaining, colored * capacity);
            if (low > high) return null;
            int coloredTotal = high;
            int whiteTotal = remaining - coloredTotal;

            var sizes = new List<int>(colored + whites);
            Spread(sizes, coloredTotal, colored, rng);
            Spread(sizes, whiteTotal, whites, rng);

            var queue = new List<Ramp>(colored + whites);
            for (int i = 0; i < colored + whites; i++)
            {
                var ramp = new Ramp { isQueue = true, availableAt = i + 1, white = i >= colored };
                for (int c = 0; c < sizes[i]; c++) ramp.Add(DressColor.None, false);
                queue.Add(ramp);
            }
            return queue;
        }

        /// <summary>Appends <paramref name="count"/> sizes adding up to <paramref name="total"/>, as even as possible, in random order.</summary>
        static void Spread(List<int> sizes, int total, int count, Rng rng)
        {
            int first = sizes.Count;
            for (int i = 0; i < count; i++) sizes.Add(total / count + (i < total % count ? 1 : 0));
            for (int i = count - 1; i > 0; i--)
            {
                int k = rng.Range(i + 1);
                int t = sizes[first + i];
                sizes[first + i] = sizes[first + k];
                sizes[first + k] = t;
            }
        }

        /// <summary>How many collections each color gets. Every color gets one; colors crowding the start board get the extras.</summary>
        int[] DecideSets(LevelSpec spec, List<Ramp> start, Rng rng)
        {
            int capacity = spec.capacity;
            var fixedCount = new int[DressColors.Count + 1];
            for (int r = 0; r < start.Count; r++)
                for (int c = 0; c < start[r].cells.Count; c++)
                    fixedCount[(int)start[r].cells[c].fixedColor]++;

            var sets = new int[DressColors.Count + 1];
            int total = 0;
            for (int i = 0; i < spec.colors.Length; i++)
            {
                int c = (int)spec.colors[i];
                sets[c] = Math.Max(1, (fixedCount[c] + capacity - 1) / capacity);
                total += sets[c];
            }
            for (int c = 1; c <= DressColors.Count; c++)
                if (fixedCount[c] > 0 && sets[c] == 0) return null; // layout uses a color the row does not list

            // A door fixed in the layout needs a collection of its color to leave through it.
            var doorCount = new int[DressColors.Count + 1];
            for (int r = 0; r < start.Count; r++) doorCount[(int)start[r].fixedDoor]++;
            for (int c = 1; c <= DressColors.Count; c++)
            {
                if (doorCount[c] == 0) continue;
                bool listed = false;
                for (int i = 0; i < spec.colors.Length; i++) listed |= (int)spec.colors[i] == c;
                if (!listed) return null;
                if (sets[c] < doorCount[c])
                {
                    total += doorCount[c] - sets[c];
                    sets[c] = doorCount[c];
                }
            }
            if (total > spec.goal) return null;

            while (total < spec.goal)
            {
                _weights.Clear();
                bool any = false;
                for (int i = 0; i < spec.colors.Length; i++)
                {
                    int c = (int)spec.colors[i];
                    int w = sets[c] == 1 ? 6 + 2 * Math.Min(fixedCount[c], capacity) : sets[c] == 2 ? 1 : 0;
                    _weights.Add(w);
                    any |= w > 0;
                }
                if (!any) for (int i = 0; i < _weights.Count; i++) _weights[i] = 1;
                sets[(int)spec.colors[rng.PickWeighted(_weights)]]++;
                total++;
            }
            return sets;
        }

        /// <summary>
        /// Chooses the collection order and deals models to each collection. Collection j may only use models that
        /// are reachable after j-1 collections: start ramps, queue ramps that have rolled in, locks that have opened.
        /// </summary>
        DressColor[] PlanCollections(LevelSpec spec, List<Ramp> all, List<Ramp> start, int[] sets, Rng rng)
        {
            int capacity = spec.capacity;
            int goal = spec.goal;
            bool hard = spec.ShapeDifficulty != LevelDifficulty.Normal;
            var order = new DressColor[goal];

            for (int j = 1; j <= goal; j++)
            {
                int reachable = j - 1;
                _pool.Clear();
                Array.Clear(_fixedAvail, 0, _fixedAvail.Length);
                Array.Clear(_fixedLeft, 0, _fixedLeft.Length);
                int usableOpen = 0;
                for (int r = 0; r < all.Count; r++)
                {
                    Ramp ramp = all[r];
                    ramp.openNow = 0;
                    ramp.takenNow = 0;
                    for (int c = 0; c < ramp.cells.Count; c++)
                        if (ramp.cells[c].set < 0 && ramp.cells[c].fixedColor != DressColor.None) _fixedLeft[(int)ramp.cells[c].fixedColor]++;
                    if (ramp.availableAt > reachable) continue;
                    for (int c = 0; c < ramp.cells.Count; c++)
                    {
                        Cell cell = ramp.cells[c];
                        if (cell.set >= 0) continue;
                        if (cell.fixedColor != DressColor.None)
                        {
                            _fixedAvail[(int)cell.fixedColor]++;
                        }
                        else
                        {
                            _pool.Add(cell);
                            ramp.openNow++;
                        }
                    }
                    usableOpen += Math.Min(ramp.openNow, ramp.PerSetCap);
                }

                _weights.Clear();
                for (int i = 0; i < spec.colors.Length; i++)
                {
                    int c = (int)spec.colors[i];
                    int w = 0;
                    // A color's last collection must take every model of it the layout fixes, so it waits until
                    // all of them are reachable (some may still be on ramps that roll in later).
                    if (sets[c] > 0 && !(sets[c] == 1 && (_fixedAvail[c] > capacity || _fixedLeft[c] > _fixedAvail[c])))
                    {
                        int need = capacity - Math.Min(_fixedAvail[c], capacity);
                        if (need <= usableOpen)
                        {
                            w = NeedWeight[need];
                            // Open VIP locks early, while their models can still matter.
                            if (LocksWaitingFor(start, spec.colors[i])) w *= 8;
                        }
                    }
                    _weights.Add(w);
                }
                int pick = rng.PickWeighted(_weights);
                if (pick < 0)
                {
                    if (Trace != null)
                    {
                        var sb = new System.Text.StringBuilder("no color at j=" + j + " usableOpen=" + usableOpen + " :");
                        for (int i = 0; i < spec.colors.Length; i++) { int c = (int)spec.colors[i]; sb.Append(" " + spec.colors[i] + " s" + sets[c] + " a" + _fixedAvail[c] + " l" + _fixedLeft[c]); }
                        Trace(sb.ToString());
                    }
                    return null;
                }
                DressColor color = spec.colors[pick];
                int ci = (int)color;

                // Fixed models of this color first...
                int toTake = Math.Min(_fixedAvail[ci], capacity);
                int taken = 0;
                if (toTake > 0)
                {
                    var fixedCells = new List<Cell>();
                    for (int r = 0; r < all.Count; r++)
                    {
                        Ramp ramp = all[r];
                        if (ramp.availableAt > reachable) continue;
                        for (int c = 0; c < ramp.cells.Count; c++)
                            if (ramp.cells[c].set < 0 && ramp.cells[c].fixedColor == color) fixedCells.Add(ramp.cells[c]);
                    }
                    rng.Shuffle(fixedCells);
                    for (; taken < toTake; taken++)
                    {
                        fixedCells[taken].set = j - 1;
                        fixedCells[taken].color = color;
                    }
                }

                // ...then open cells. Outside Hard levels, models that have waited longest tend to go first, which
                // keeps the board flowing; Hard levels pick evenly, leaving more old models in the way.
                for (; taken < capacity; taken++)
                {
                    _weights.Clear();
                    for (int i = 0; i < _pool.Count; i++)
                    {
                        Ramp from = _pool[i].ramp;
                        if (from.takenNow >= from.PerSetCap)
                        {
                            _weights.Add(0);
                            continue;
                        }
                        int age = Math.Min(4, reachable - from.availableAt);
                        bool even = _style == 2 || (_style == 0 && hard);
                        bool flow = _style == 1 || (_style == 0 && spec.breather);
                        _weights.Add(even ? 3 : flow ? 1 + 3 * age : 2 + age);
                    }
                    int cellIndex = rng.PickWeighted(_weights);
                    if (cellIndex < 0) { if (Trace != null) Trace("no cell for " + color + " at j=" + j); return null; }
                    Cell cell = _pool[cellIndex];
                    _pool[cellIndex] = _pool[_pool.Count - 1];
                    _pool.RemoveAt(_pool.Count - 1);
                    cell.set = j - 1;
                    cell.color = color;
                    cell.ramp.takenNow++;
                }

                sets[ci]--;
                order[j - 1] = color;

                for (int r = 0; r < all.Count; r++)
                {
                    Ramp ramp = all[r];
                    if (ramp.availableAt != Unreachable) continue;
                    // A rope opens on its color's collection, or on arrival if that came first; a backstage rope
                    // counts only the collections made while it is on the board.
                    if (ramp.lockType == LockType.Color && ramp.lockColor == color) ramp.availableAt = Math.Max(j, ramp.arriveAt);
                    else if (ramp.lockType == LockType.Count && j > ramp.arriveAt && --ramp.lockRemaining <= 0) ramp.availableAt = j;
                }
            }

            for (int r = 0; r < all.Count; r++)
                for (int c = 0; c < all[r].cells.Count; c++)
                    if (all[r].cells[c].set < 0) { if (Trace != null) Trace("leftover cell on ramp " + r + " lock=" + all[r].lockType); return null; } // e.g. a lock that would only open on the last collection
            return order;
        }

        static bool LocksWaitingFor(List<Ramp> start, DressColor color)
        {
            for (int r = 0; r < start.Count; r++)
                if (start[r].availableAt == Unreachable && start[r].lockType == LockType.Color && start[r].lockColor == color)
                    return true;
            return false;
        }

        /// <summary>
        /// Walks the plan again and, for each collection, picks the ramp it leaves through: the reachable colored
        /// ramp, not yet used, already holding most of that collection nearest its door. That ramp gets a door of
        /// the color. There are exactly as many colored ramps as collections, so every one is used once; the two
        /// white ramps never clear. Fails if some collection has no ramp left to leave through.
        /// </summary>
        static bool AssignDoors(List<Ramp> all, DressColor[] order, Rng rng)
        {
            for (int j = 1; j <= order.Length; j++)
            {
                Ramp best = null;
                int bestScore = -1;
                for (int r = 0; r < all.Count; r++)
                {
                    Ramp ramp = all[r];
                    if (ramp.white || ramp.consumed || ramp.availableAt > j - 1) continue;
                    // A door the sheet fixed only takes its own color, and always gets it when it is reachable.
                    if (ramp.fixedDoor != DressColor.None && ramp.fixedDoor != order[j - 1]) continue;
                    int prefix = 0;
                    while (prefix < ramp.cells.Count && ramp.cells[prefix].set == j - 1) prefix++;
                    int inSet = 0;
                    for (int c = 0; c < ramp.cells.Count; c++)
                        if (ramp.cells[c].set == j - 1) inSet++;
                    int score = prefix * 6 + inSet * 2 + rng.Range(2) + (ramp.fixedDoor != DressColor.None ? 1000 : 0);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = ramp;
                    }
                }
                if (best == null) return false;
                best.consumed = true;
                best.door = order[j - 1];
            }
            return true;
        }

        void CoverQueueModels(LevelSpec spec, List<Ramp> queue, Rng rng)
        {
            int wanted = spec.queueCovered * _coverPercent / 100;
            if (wanted <= 0) return;
            _pool.Clear();
            for (int r = 0; r < queue.Count; r++)
                for (int c = 0; c < queue[r].cells.Count - 1; c++) _pool.Add(queue[r].cells[c]);
            rng.Shuffle(_pool);

            int placed = 0;
            for (int i = 0; i < _pool.Count && placed < wanted; i++)
            {
                Ramp ramp = _pool[i].ramp;
                int already = 0;
                for (int c = 0; c < ramp.cells.Count; c++)
                    if (ramp.cells[c].covered) already++;
                if (already >= 2) continue;
                _pool[i].covered = true;
                placed++;
            }
        }

        /// <summary>Rejects boards with a ramp that is already a finished collection, or an incoming ramp of one color.</summary>
        static bool LooksMixed(List<Ramp> all, int capacity)
        {
            for (int r = 0; r < all.Count; r++)
            {
                List<Cell> cells = all[r].cells;
                int minUniform = all[r].isQueue ? 3 : capacity;
                if (cells.Count < minUniform) continue;
                bool uniform = true;
                for (int c = 1; c < cells.Count; c++)
                    if (cells[c].color != cells[0].color) { uniform = false; break; }
                if (uniform) return false;
            }
            return true;
        }

        static LevelDefinition ToDefinition(LevelSpec spec, List<Ramp> start, List<Ramp> queue)
        {
            var def = new LevelDefinition
            {
                level = spec.level,
                difficulty = spec.difficulty,
                intro = spec.intro,
                breather = spec.breather,
                capacity = spec.capacity,
                goal = spec.goal,
                colors = (DressColor[])spec.colors.Clone(),
                note = spec.note,
                startRamps = ToDefs(start),
                queue = ToDefs(queue)
            };
            return def;
        }

        /// <summary>
        /// How many colors could be collected first: a starting ramp has that color's door and the open (unlocked)
        /// starting ramps hold a full line of it. Nothing rolls in before the first collection, so 1 means the
        /// level has a single way to begin; easy levels should offer two or more.
        /// </summary>
        public static int FirstCollectionOptions(LevelDefinition level)
        {
            var count = new int[DressColors.Count + 1];
            var door = new bool[DressColors.Count + 1];
            for (int r = 0; r < level.startRamps.Length; r++)
            {
                RampDef ramp = level.startRamps[r];
                if (ramp.lockType != LockType.None) continue;
                door[(int)ramp.door] = true;
                for (int m = 0; m < ramp.models.Length; m++) count[(int)ramp.models[m].color]++;
            }
            int options = 0;
            for (int c = 1; c < count.Length; c++)
                if (door[c] && count[c] >= level.capacity) options++;
            return options;
        }

        static RampDef[] ToDefs(List<Ramp> ramps)
        {
            var defs = new RampDef[ramps.Count];
            for (int r = 0; r < ramps.Count; r++)
            {
                Ramp ramp = ramps[r];
                var def = new RampDef
                {
                    door = ramp.door,
                    lockType = ramp.lockType,
                    lockColor = ramp.lockColor,
                    lockCount = ramp.lockCount,
                    models = new ModelDef[ramp.cells.Count]
                };
                for (int c = 0; c < ramp.cells.Count; c++)
                    def.models[c] = new ModelDef(ramp.cells[c].color, ramp.cells[c].covered);
                defs[r] = def;
            }
            return defs;
        }
    }
}
