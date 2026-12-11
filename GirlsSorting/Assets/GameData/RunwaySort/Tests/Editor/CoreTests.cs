using System.Collections.Generic;
using NUnit.Framework;
using RunwaySort.Core;
using UnityEditor;

namespace RunwaySort.Tests
{
    /// <summary>
    /// EditMode tests for the rules, the generator and the baked levels. Run from Window ▸ General ▸ Test Runner.
    ///
    /// Boards are written door-to-end, ramps separated by '|':
    ///   R O Y G C B P L K   a model in that color        r o y ...   the same, covered by a garment bag
    ///   -                   an empty ramp                [R]         this ramp has a Red door (no bracket: a white
    ///                                                                   door, a holding ramp that never clears)
    ///   #R                  VIP lock opened by Red       #2          backstage lock opened by 2 collections
    /// </summary>
    public class CoreTests
    {
        static LevelDefinition Level(int capacity, int goal, string start, string queue = "")
        {
            return new LevelDefinition
            {
                level = 1,
                capacity = capacity,
                goal = goal,
                startRamps = Ramps(start),
                queue = Ramps(queue)
            };
        }

        static RampDef[] Ramps(string text)
        {
            var ramps = new List<RampDef>();
            if (string.IsNullOrWhiteSpace(text)) return ramps.ToArray();
            foreach (string part in text.Split('|'))
            {
                var ramp = new RampDef();
                var models = new List<ModelDef>();
                foreach (string token in part.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    if (token == "-") continue;
                    if (token[0] == '[')
                    {
                        ramp.door = DressColors.FromCode(token[1]);
                    }
                    else if (token[0] == '#')
                    {
                        if (char.IsDigit(token[1]))
                        {
                            ramp.lockType = LockType.Count;
                            ramp.lockCount = token[1] - '0';
                        }
                        else
                        {
                            ramp.lockType = LockType.Color;
                            ramp.lockColor = DressColors.FromCode(token[1]);
                        }
                    }
                    else
                    {
                        models.Add(new ModelDef(DressColors.FromCode(token[0]), char.IsLower(token[0])));
                    }
                }
                ramp.models = models.ToArray();
                ramps.Add(ramp);
            }
            return ramps.ToArray();
        }

        static BoardState Board(int capacity, int goal, string start, string queue = "")
        {
            var board = new BoardState();
            board.Load(Level(capacity, goal, start, queue));
            return board;
        }

        static bool Has(List<BoardEvent> events, BoardEventType type)
        {
            return events.Exists(e => e.type == type);
        }

        // ------------------------------------------------------------------ the drop rule

        [Test]
        public void Drop_NeedsMatchingColorOrEmptyRamp()
        {
            BoardState b = Board(3, 2, "R B | B | R | -");
            Assert.IsTrue(b.CanDrop(0, 1, 1), "Blue onto a ramp ending in Blue");
            Assert.IsFalse(b.CanDrop(0, 1, 2), "Blue onto a ramp ending in Red");
            Assert.IsTrue(b.CanDrop(0, 1, 3), "anything onto an empty ramp");
            Assert.IsFalse(b.CanDrop(0, 1, 0), "a ramp is not a target for itself");
        }

        [Test]
        public void Drop_MatchesTheFirstModelOfTheGroup()
        {
            // Dragging the Red in "B R Y" takes Yellow with her; only the Red has to match.
            BoardState b = Board(4, 2, "B R Y | R | Y");
            Assert.IsTrue(b.CanDrop(0, 1, 1));
            Assert.IsFalse(b.CanDrop(0, 1, 2));
            Assert.IsTrue(b.TryMove(0, 1, 1));
            Assert.AreEqual(1, b.Count(0));
            Assert.AreEqual(3, b.Count(1));
            Assert.AreEqual(DressColor.Yellow, b.ColorAt(1, 2), "the group keeps its order");
        }

        [Test]
        public void Drop_NeedsRoomForTheWholeGroup()
        {
            BoardState b = Board(3, 2, "B R R | R R | -");
            Assert.IsFalse(b.CanDrop(0, 1, 1), "two models do not fit in one free spot");
            Assert.IsTrue(b.CanDrop(0, 2, 1), "one does");
        }

        // ------------------------------------------------------------------ collections and the queue

        [Test]
        public void FullSingleColorRamp_WalksOut_AndNextRampRollsIn()
        {
            BoardState b = Board(3, 2, "[R] R R | R B | -", "B B");
            var events = new List<BoardEvent>();
            Assert.IsTrue(b.TryMove(1, 1, 2, events), "park Blue on the empty ramp");
            Assert.AreEqual(0, b.Collections);

            events.Clear();
            Assert.IsTrue(b.TryMove(1, 0, 0, events), "third Red completes the ramp");
            Assert.AreEqual(1, b.Collections);
            Assert.IsTrue(Has(events, BoardEventType.RampCollected));
            Assert.IsTrue(Has(events, BoardEventType.RampRemoved));
            Assert.IsTrue(Has(events, BoardEventType.RampSpawned));
            Assert.AreEqual(3, b.RampCount, "one ramp left, one rolled in");
            Assert.AreEqual(2, b.Count(2), "the new ramp is last and carries its models");
            Assert.AreEqual(0, b.QueueRemaining);
        }

        [Test]
        public void LastCollection_WinsTheLevel_AndTheBoardShrinks()
        {
            BoardState b = Board(2, 1, "[R] R | R | -");
            var events = new List<BoardEvent>();
            Assert.IsTrue(b.TryMove(1, 0, 0, events));
            Assert.IsTrue(b.IsWon);
            Assert.AreEqual(BoardEventType.LevelWon, events[events.Count - 1].type);
            Assert.AreEqual(2, b.RampCount, "no queue left, so the cleared ramp is not replaced");
        }

        // ------------------------------------------------------------------ doors

        [Test]
        public void ColoredDoor_OnlyClearsItsOwnColor()
        {
            BoardState b = Board(2, 2, "[B] R | R | [R] - | B | B");
            Assert.IsTrue(b.TryMove(1, 0, 0), "two Reds on the Blue-door ramp");
            Assert.AreEqual(0, b.Collections, "wrong door: nothing walks out");
            Assert.IsTrue(b.TryMove(0, 0, 2), "carry them to the Red door");
            Assert.AreEqual(1, b.Collections);
        }

        [Test]
        public void WhiteDoor_NeverClears()
        {
            BoardState b = Board(2, 1, "K | K | [K] -");
            Assert.IsTrue(b.TryMove(1, 0, 0), "two Pinks under a white door");
            Assert.AreEqual(0, b.Collections, "a white door is a holding ramp");
            Assert.IsTrue(b.TryMove(0, 0, 2), "carry them to the Pink door");
            Assert.IsTrue(b.IsWon);
        }

        // ------------------------------------------------------------------ covered models

        [Test]
        public void CoveredModel_CannotMove_BlocksThoseAhead_AndRevealsWhenLast()
        {
            BoardState b = Board(4, 2, "R b G | G | -");
            Assert.AreEqual(2, b.MinGrabIndex(0), "only the model behind the bag can be grabbed");
            Assert.IsFalse(b.CanGrab(0, 1), "the covered model herself");
            Assert.IsFalse(b.CanGrab(0, 0), "the model between her and the door");

            var events = new List<BoardEvent>();
            Assert.IsTrue(b.TryMove(0, 2, 1, events));
            Assert.IsTrue(Has(events, BoardEventType.ModelRevealed));
            Assert.IsFalse(b.IsCovered(0, 1));
            Assert.AreEqual(DressColor.Blue, b.ColorAt(0, 1));
            Assert.IsTrue(b.CanGrab(0, 0), "with the bag gone the whole line can move");
        }

        [Test]
        public void LineEnd_IsNeverCovered()
        {
            BoardState b = Board(3, 1, "R r | -");
            Assert.IsFalse(b.IsCovered(0, 1), "a bag at the end of the line comes off as the level loads");
        }

        // ------------------------------------------------------------------ locks

        [Test]
        public void VipLock_OpensOnACollectionOfItsColor()
        {
            BoardState b = Board(2, 3, "[R] R | R | #R G | B | G | -");
            Assert.IsTrue(b.IsLocked(2));
            Assert.IsFalse(b.CanGrab(2, 0), "nothing leaves a locked ramp");
            Assert.IsFalse(b.CanDrop(4, 0, 2), "nothing enters a locked ramp");

            var events = new List<BoardEvent>();
            Assert.IsTrue(b.TryMove(1, 0, 0, events));
            Assert.IsTrue(Has(events, BoardEventType.LockOpened));
            for (int r = 0; r < b.RampCount; r++) Assert.IsFalse(b.IsLocked(r));
        }

        [Test]
        public void CountLock_OpensAfterThatManyCollections()
        {
            BoardState b = Board(2, 4, "[R] R | R | [B] B | B | #2 G K | -");
            var events = new List<BoardEvent>();
            Assert.IsTrue(b.TryMove(1, 0, 0, events));
            Assert.IsTrue(Has(events, BoardEventType.LockProgress));
            Assert.IsFalse(Has(events, BoardEventType.LockOpened));

            events.Clear();
            // The Red ramp left, so the board is now: - | B | B | #1 G K | -
            Assert.IsTrue(b.TryMove(2, 0, 1, events));
            Assert.IsTrue(Has(events, BoardEventType.LockOpened));
        }

        // ------------------------------------------------------------------ undo, boosters, being stuck

        [Test]
        public void MoveBack_RestoresPositions_ButNotGarmentBags()
        {
            BoardState b = Board(4, 2, "R b G | G | -");
            Assert.IsTrue(b.TryMove(0, 2, 1));
            Assert.IsTrue(b.MoveBack(1, 0, 1));
            Assert.AreEqual(3, b.Count(0));
            Assert.AreEqual(DressColor.Green, b.ColorAt(0, 2));
            Assert.IsFalse(b.IsCovered(0, 1), "what the player has seen stays seen");
        }

        [Test]
        public void ExtraRamp_AddsOneEmptyRamp_OncePerLevel()
        {
            BoardState b = Board(2, 2, "R B | B R");
            Assert.IsFalse(b.HasUsefulMove(), "jammed");
            Assert.AreEqual(2, b.AddExtraRamp());
            Assert.IsTrue(b.HasUsefulMove());
            Assert.AreEqual(-1, b.AddExtraRamp(), "only one per level");
        }

        // ------------------------------------------------------------------ solver

        [Test]
        public void Solver_FindsALine_ThatWinsWhenReplayed()
        {
            LevelDefinition level = Level(3, 3, "[R] R B Y | [B] B Y R | [Y] Y R B | - | -");
            var board = new BoardState();
            board.Load(level);
            var path = new List<BoardMove>();
            BoardSolver.Result result = new BoardSolver().Solve(board, 50000, path);
            Assert.IsTrue(result.solved);
            foreach (BoardMove m in path) Assert.IsTrue(board.TryMove(m.from, m.index, m.to));
            Assert.IsTrue(board.IsWon);
        }

        [Test]
        public void Solver_ProvesAJammedBoardLost()
        {
            BoardState b = Board(2, 2, "R B | B R");
            BoardSolver.Result result = new BoardSolver().Solve(b, 10000);
            Assert.IsFalse(result.solved);
            Assert.IsTrue(result.exhausted);
        }

        // ------------------------------------------------------------------ the baked levels

        [Test]
        public void LevelTable_HasAllRows_OnTheConceptCurve()
        {
            Assert.AreEqual(LevelSpecTable.LevelCount, LevelSpecTable.All.Length);
            LevelSpec first = LevelSpecTable.Get(1);
            Assert.AreEqual(2, first.ramps);
            Assert.AreEqual(3, first.capacity);
            Assert.AreEqual(1, first.goal);
            Assert.AreEqual(1, first.colors.Length);

            for (int n = 1; n <= LevelSpecTable.LevelCount; n++)
            {
                LevelSpec spec = LevelSpecTable.Get(n);
                Assert.AreEqual(n, spec.level);
                LevelDifficulty expected = n > 10 && n % 10 == 4 ? LevelDifficulty.Hard
                    : n > 10 && n % 10 == 9 ? LevelDifficulty.SuperHard : LevelDifficulty.Normal;
                Assert.AreEqual(expected, spec.difficulty, "Hard at …4, Super Hard at …9 from level 11 (level " + n + ")");
                Assert.That(spec.playtestMin, Is.InRange(0, spec.playtestMax), "target band, level " + n);
                Assert.That(spec.ramps, Is.InRange(2, LevelSpec.MaxStartRamps), "one row of at most six ramps, level " + n);
                int whites = 0;
                foreach (RampSpec rs in spec.layout) if (rs.whiteDoor) whites++;
                Assert.That(spec.goal, Is.GreaterThanOrEqualTo(spec.ramps - System.Math.Max(1, whites)), "doors need a collection per colored ramp, level " + n);
                Assert.That(spec.capacity, Is.InRange(2, 6), "line length, level " + n);
                Assert.That(spec.goal, Is.InRange(1, 14), "goal, level " + n);
                Assert.That(spec.colors.Length, Is.InRange(1, 9), "colors, level " + n);
                if (n < 7) Assert.AreEqual(0, spec.covered, "no covered models before level 7");
            }
            Assert.AreEqual(LevelIntro.Covered, LevelSpecTable.Get(7).intro);
            Assert.AreEqual(LevelIntro.VipLock, LevelSpecTable.Get(20).intro);
            // Levels 1–50 follow the reference, which has no backstage (count) lock.
        }

        [Test]
        public void BakedLevels_MatchTheirRows_AndAreSolvable()
        {
            var database = AssetDatabase.LoadAssetAtPath<LevelDatabase>("Assets/GameData/RunwaySort/Data/LevelDatabase.asset");
            Assert.IsNotNull(database, "Run Runway Sort ▸ Build ▸ Bake Levels first.");
            Assert.AreEqual(LevelSpecTable.LevelCount, database.Count);

            var solver = new BoardSolver();
            var board = new BoardState();
            var path = new List<BoardMove>();
            for (int n = 1; n <= database.Count; n++)
            {
                LevelDefinition level = database.Get(n);
                LevelSpec spec = LevelSpecTable.Get(n);
                Assert.AreEqual(spec.capacity, level.capacity, "line length, level " + n);
                Assert.AreEqual(spec.goal, level.goal, "goal, level " + n);
                Assert.AreEqual(spec.ramps, level.startRamps.Length, "start ramps, level " + n);

                // Every color fills whole collections, and the models add up to the goal.
                var perColor = new int[DressColors.Count + 1];
                int total = 0;
                foreach (RampDef ramp in level.startRamps) Count(ramp, perColor, ref total);
                foreach (RampDef ramp in level.queue) Count(ramp, perColor, ref total);
                Assert.AreEqual(level.goal * level.capacity, total, "model count, level " + n);

                // One colored door per collection, as many of each color as that color has collections.
                var doors = new int[DressColors.Count + 1];
                foreach (RampDef ramp in level.startRamps) doors[(int)ramp.door]++;
                foreach (RampDef ramp in level.queue) doors[(int)ramp.door]++;
                for (int c = 1; c <= DressColors.Count; c++)
                    Assert.AreEqual(perColor[c] / level.capacity, doors[c], DressColors.DisplayName((DressColor)c) + " doors, level " + n);
                // As in the reference game: the first start ramp is the only white one on the board, and the
                // incoming white ramps (at least one) arrive after all the colored ones.
                int whiteStarts = 0;
                for (int r = 0; r < level.startRamps.Length; r++)
                    whiteStarts += level.startRamps[r].door == DressColor.None ? 1 : 0;
                LevelSpec refSpec = LevelSpecTable.Get(n);
                bool fromReference = n <= 10 || refSpec.exact || refSpec.reference.Count > 0;
                if (!fromReference) Assert.AreEqual(1, whiteStarts, "exactly one white ramp on the start board, level " + n);
                for (int r = 0; r < level.startRamps.Length && !fromReference; r++)
                    Assert.AreEqual(r == 0, level.startRamps[r].door == DressColor.None, "start ramp " + r + " white?, level " + n);
                bool whiteSeen = false;
                foreach (RampDef ramp in level.queue)
                {
                    if (ramp.door == DressColor.None) whiteSeen = true;
                    else Assert.IsFalse(whiteSeen, "white incoming ramps come last, level " + n);
                }
                Assert.IsTrue(whiteSeen || level.queue.Length == 0 || fromReference, "at least one white incoming ramp, level " + n);
                for (int c = 1; c <= DressColors.Count; c++)
                    Assert.AreEqual(0, perColor[c] % level.capacity, DressColors.DisplayName((DressColor)c) + " count, level " + n);

                board.Load(level);
                BoardSolver.Result result = solver.Solve(board, 300000, path);
                Assert.IsTrue(result.solved, "level " + n + " must be solvable");
                foreach (BoardMove m in path) Assert.IsTrue(board.TryMove(m.from, m.index, m.to), "replay, level " + n);
                Assert.IsTrue(board.IsWon, "replay wins level " + n);
            }
        }

        static void Count(RampDef ramp, int[] perColor, ref int total)
        {
            foreach (ModelDef model in ramp.models)
            {
                perColor[(int)model.color]++;
                total++;
            }
        }

        [Test]
        public void LevelsPastTheLast_AreRecoloredCopies_AndStillSolvable()
        {
            var database = AssetDatabase.LoadAssetAtPath<LevelDatabase>("Assets/GameData/RunwaySort/Data/LevelDatabase.asset");
            Assert.IsNotNull(database);
            var solver = new BoardSolver();
            var board = new BoardState();
            foreach (int n in new[] { 101, 114, 130, 161 })
            {
                LevelDefinition level = database.Get(n);
                Assert.AreEqual(n, level.level);
                board.Load(level);
                Assert.IsTrue(solver.Solve(board, 300000).solved, "level " + n);
            }
        }

        [Test]
        public void RandomPlay_NeverBreaksTheBoard()
        {
            var database = AssetDatabase.LoadAssetAtPath<LevelDatabase>("Assets/GameData/RunwaySort/Data/LevelDatabase.asset");
            Assert.IsNotNull(database);
            var board = new BoardState();
            var legal = new List<BoardMove>();
            for (int n = 1; n <= database.Count; n += 3)
            {
                LevelDefinition level = database.Get(n);
                int total = level.goal * level.capacity;
                var rng = new Rng((ulong)n);
                for (int game = 0; game < 10; game++)
                {
                    board.Load(level);
                    for (int step = 0; step < 300 && !board.IsWon; step++)
                    {
                        legal.Clear();
                        for (int f = 0; f < board.RampCount; f++)
                            for (int i = 0; i < board.Count(f); i++)
                                for (int t = 0; t < board.RampCount; t++)
                                    if (board.CanDrop(f, i, t)) legal.Add(new BoardMove(f, i, t));
                        if (legal.Count == 0) break;
                        BoardMove m = legal[rng.Range(legal.Count)];
                        Assert.IsTrue(board.TryMove(m.from, m.index, m.to));

                        int onBoard = 0, queued = 0;
                        for (int r = 0; r < board.RampCount; r++)
                        {
                            onBoard += board.Count(r);
                            Assert.LessOrEqual(board.Count(r), board.Capacity);
                            Assert.IsFalse(board.IsComplete(r), "a complete ramp must have walked out");
                            if (!board.IsLocked(r) && board.Count(r) > 0)
                                Assert.IsFalse(board.IsCovered(r, board.Count(r) - 1), "line end is never covered");
                        }
                        for (int q = board.QueueIndex; q < level.queue.Length; q++) queued += level.queue[q].models.Length;
                        Assert.AreEqual(total, onBoard + queued + board.Collections * level.capacity, "models are conserved");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ internet checkpoints

        [Test]
        public void InternetCheck_FirstValueOnceThenGap()
        {
            // defaults 5 / 5: 5, 10, 15 ... as in 0.0.2
            var due = new List<int>();
            int last = 0;
            for (int won = 1; won <= 20; won++)
                if (RunwaySort.InternetGate.IsDue(won, last, 5, 5)) { due.Add(won); last = won; }
            CollectionAssert.AreEqual(new[] { 5, 10, 15, 20 }, due);

            // first 20, then every 7: the first value is used once, later ones count from the previous checkpoint
            due.Clear();
            last = 0;
            for (int won = 1; won <= 45; won++)
                if (RunwaySort.InternetGate.IsDue(won, last, 20, 7)) { due.Add(won); last = won; }
            CollectionAssert.AreEqual(new[] { 20, 27, 34, 41 }, due);
        }

        [Test]
        public void InternetCheck_FirstValueIgnoredAfterFirstCheckpoint()
        {
            // once a checkpoint happened (level 5), a later change of the first value does not matter
            Assert.IsFalse(RunwaySort.InternetGate.IsDue(8, 5, 8, 5));
            Assert.IsTrue(RunwaySort.InternetGate.IsDue(10, 5, 50, 5));
            // first value raised remotely before the player reached it: the new value applies
            Assert.IsFalse(RunwaySort.InternetGate.IsDue(5, 0, 20, 5));
            Assert.IsTrue(RunwaySort.InternetGate.IsDue(20, 0, 20, 5));
            // 0 switches off the first checkpoint, or the ones after it
            Assert.IsFalse(RunwaySort.InternetGate.IsDue(100, 0, 0, 5));
            Assert.IsFalse(RunwaySort.InternetGate.IsDue(100, 5, 5, 0));
        }

        [Test]
        public void InternetCheck_RemoteValuesOverrideDefaults()
        {
            var first = RunwaySort.InternetGate.FirstLevelProvider;
            var every = RunwaySort.InternetGate.EveryProvider;
            try
            {
                RunwaySort.InternetGate.FirstLevelProvider = null;
                RunwaySort.InternetGate.EveryProvider = () => null;
                Assert.AreEqual(5, RunwaySort.InternetGate.FirstLevel(5));
                Assert.AreEqual(5, RunwaySort.InternetGate.Every(5));
                RunwaySort.InternetGate.FirstLevelProvider = () => 12;
                RunwaySort.InternetGate.EveryProvider = () => -3;
                Assert.AreEqual(12, RunwaySort.InternetGate.FirstLevel(5));
                Assert.AreEqual(0, RunwaySort.InternetGate.Every(5));
                RunwaySort.InternetGate.EveryProvider = () => { throw new System.Exception("not ready"); };
                Assert.AreEqual(5, RunwaySort.InternetGate.Every(5));
            }
            finally
            {
                RunwaySort.InternetGate.FirstLevelProvider = first;
                RunwaySort.InternetGate.EveryProvider = every;
            }
        }

        [Test]
        public void InternetCheck_OldSavesKeepTheirRhythm()
        {
            // level = the next level to play, so 23 means level 22 was the last won: last checkpoint 20, next 25
            var old = new RunwaySort.PlayerProgress { level = 23 };
            RunwaySort.SaveService.MoveToInternetSchedule(old);
            Assert.IsTrue(old.internetScheduleSet);
            Assert.AreEqual(20, old.internetCheckedLevel);
            Assert.IsFalse(RunwaySort.InternetGate.IsDue(24, old.internetCheckedLevel, 5, 5));
            Assert.IsTrue(RunwaySort.InternetGate.IsDue(25, old.internetCheckedLevel, 5, 5));

            // an old save that never got to level 5 still gets the first-install value
            var early = new RunwaySort.PlayerProgress { level = 4 };
            RunwaySort.SaveService.MoveToInternetSchedule(early);
            Assert.AreEqual(0, early.internetCheckedLevel);

            // a save already on the new schedule is left alone
            var current = new RunwaySort.PlayerProgress { level = 40, internetCheckedLevel = 33, internetScheduleSet = true };
            RunwaySort.SaveService.MoveToInternetSchedule(current);
            Assert.AreEqual(33, current.internetCheckedLevel);
        }

        [Test]
        public void ConnectionCheck_NamesWhyTheCheckFailed()
        {
            var success = UnityEngine.Networking.UnityWebRequest.Result.Success;
            var connection = UnityEngine.Networking.UnityWebRequest.Result.ConnectionError;
            var protocol = UnityEngine.Networking.UnityWebRequest.Result.ProtocolError;
            Assert.AreEqual(RunwaySort.ConnectionCheck.Ok, RunwaySort.ConnectionCheck.Classify(true, success, 204, null));
            Assert.AreEqual("no_network", RunwaySort.ConnectionCheck.Classify(false, success, 204, null));
            Assert.AreEqual("captive_portal", RunwaySort.ConnectionCheck.Classify(true, success, 200, null));
            Assert.AreEqual("captive_portal", RunwaySort.ConnectionCheck.Classify(true, protocol, 302, "HTTP/1.1 302 Found"));
            Assert.AreEqual("dns_error", RunwaySort.ConnectionCheck.Classify(true, connection, 0, "Cannot resolve destination host"));
            Assert.AreEqual("timeout", RunwaySort.ConnectionCheck.Classify(true, connection, 0, "Request timeout"));
            Assert.AreEqual("no_connection", RunwaySort.ConnectionCheck.Classify(true, connection, 0, "Cannot connect to destination host"));
            Assert.AreEqual("no_connection", RunwaySort.ConnectionCheck.Classify(true, connection, 0, null));
        }
    }
}
