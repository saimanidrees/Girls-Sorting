using System;
using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>One cell of a transcribed start layout. <see cref="DressColor.None"/> = the sheet did not record the color.</summary>
    public struct CellSpec
    {
        public DressColor color;
        public bool covered;
    }

    /// <summary>One ramp of a transcribed start layout.</summary>
    public sealed class RampSpec
    {
        public LockType lockType;
        public DressColor lockColor;
        public int lockCount;
        /// <summary>The door color the sheet (or the reference video) gives this ramp; None = not recorded.</summary>
        public DressColor door;
        /// <summary>"[W]": this ramp has a white door (a holding ramp). Lets a layout have more than one.</summary>
        public bool whiteDoor;
        public readonly List<CellSpec> cells = new List<CellSpec>();

        public bool IsLocked { get { return lockType != LockType.None; } }
    }

    /// <summary>
    /// One row of the level progression sheet: the numbers a level must hit plus, where the sheet recorded it, the
    /// start layout. The sheet never records what is under a "?" bag, behind a lock or on the ramps that roll in
    /// later, so <see cref="LevelGenerator"/> fills those in and proves the result solvable.
    /// </summary>
    public sealed class LevelSpec
    {
        public int level;
        public LevelDifficulty difficulty;
        public int ramps;
        public int capacity;
        public int goal;
        public DressColor[] colors;
        /// <summary>Covered models on the board at the start.</summary>
        public int covered;
        /// <summary>Covered models arriving on later ramps; -1 = derive from <see cref="covered"/>.</summary>
        public int queueCovered = -1;
        public LevelIntro intro;
        /// <summary>Tutorial line as "from/index>to" moves separated by spaces (rules slot order), or null.</summary>
        public string tutorial;
        /// <summary>Caption shown with each scripted tutorial move, same order as <see cref="tutorial"/>; null = none.</summary>
        public string[] tutorialTips;
        public bool breather;
        /// <summary>Where the level sits in the 10-level rhythm (see LevelSpecTable.RoleFor). Logs only.</summary>
        public string role;
        /// <summary>The layout is copied from the reference and must be used exactly: no padded or loosened tiers.</summary>
        public bool exact;
        /// <summary>
        /// Target band for <see cref="PlaytestBot"/>'s win rate, in percent. The generator keeps the candidate that
        /// lands inside it (or closest). -1 = no target: the first solvable candidate is kept.
        /// </summary>
        public int playtestMin = -1, playtestMax = -1;
        /// <summary>
        /// Most PlaytestBot games (percent) allowed to get stuck in the opening, before a third of the goal is
        /// collected; -1 = no limit. Keeps a level easy to get into, so its difficulty grows as it goes on.
        /// </summary>
        public int maxEarlyStuck = -1;
        /// <summary>Reference levels with a band: most empty white ramps the generator may add in place of filled
        /// bottles (which then roll in).</summary>
        public int maxExtraWhites = 2;
        /// <summary>Fewest colors the starting board should let the player collect first
        /// (<see cref="LevelGenerator.FirstCollectionOptions"/>); 0 = no minimum.</summary>
        public int minFirstOptions;
        /// <summary>Reference levels: most board/queue splits of the bottles to try.</summary>
        public int maxArrangements = 24;
        /// <summary>Reference levels: percent of the unlocked "?" models shown uncovered; -1 = let the band decide.</summary>
        public int revealPercent = -1;
        /// <summary>Bot games per candidate; 0 = the generator's default. Eased levels use more for an accurate pick.</summary>
        public int playtestGames;
        /// <summary>
        /// A level moved to another slot keeps the board it had: it is generated with its old number and difficulty
        /// (<see cref="SeedLevel"/>, <see cref="ShapeDifficulty"/>) while <see cref="level"/> and
        /// <see cref="difficulty"/> follow the new slot. 0 = not moved.
        /// </summary>
        public int movedFrom;
        public LevelDifficulty movedDifficulty;
        public int SeedLevel { get { return movedFrom > 0 ? movedFrom : level; } }
        public LevelDifficulty ShapeDifficulty { get { return movedFrom > 0 ? movedDifficulty : difficulty; } }
        public string note;

        /// <summary>Start layout, door to end of line, or empty when the sheet did not record one.</summary>
        public readonly List<RampSpec> layout = new List<RampSpec>();
        public bool HasLayout { get { return layout.Count > 0; } }

        /// <summary>
        /// Incoming ramps fixed by the reference, in arrival order (same notation as <see cref="layout"/>), or empty
        /// to let the generator build them. The board shows one row of at most <see cref="MaxStartRamps"/> ramps,
        /// so reference bottles beyond that arrive here, one after each collection.
        /// </summary>
        public readonly List<RampSpec> queueLayout = new List<RampSpec>();

        /// <summary>
        /// The reference level's bottles in screenshot order (layout notation, door end first; "[W] -" an empty
        /// bottle, "#Y ? ? ? ?" a wrapped bottle). When set, the generator chooses which bottles start in the one row
        /// on screen and which roll in (<see cref="layout"/> and <see cref="queueLayout"/> are filled per candidate).
        /// </summary>
        public readonly List<RampSpec> reference = new List<RampSpec>();

        /// <summary>One row on screen: at most six ramps at the start (the Extra Ramp booster can add one).</summary>
        public const int MaxStartRamps = 6;

        // Used only when there is no layout.
        public int empties;
        public readonly List<RampSpec> freeLocks = new List<RampSpec>();

        /// <summary>
        /// Parses the compact layout notation: ramps separated by '|', tokens by spaces.
        /// A color letter (R O Y G C B P L K), '?' = covered model, '-' = empty ramp,
        /// '#R' = VIP lock opened by a Red collection, '#2' = backstage lock opened by 2 collections.
        /// </summary>
        public static void ParseLayout(string text, List<RampSpec> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(text)) return;
            string[] ramps = text.Split('|');
            for (int r = 0; r < ramps.Length; r++)
            {
                var ramp = new RampSpec();
                string[] tokens = ramps[r].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int t = 0; t < tokens.Length; t++)
                {
                    string token = tokens[t];
                    if (token == "-") continue;
                    if (token[0] == '[')
                    {
                        // "[R]": this ramp's door is Red. "[W]": a white door.
                        if (token.Length != 3 || token[2] != ']') throw new FormatException("Bad door token in layout: " + text);
                        if (token[1] == 'W') { ramp.whiteDoor = true; continue; }
                        ramp.door = DressColors.FromCode(token[1]);
                        if (ramp.door == DressColor.None) throw new FormatException("Bad door color in layout: " + text);
                        continue;
                    }
                    if (token[0] == '#')
                    {
                        if (token.Length < 2) throw new FormatException("Bad lock token in layout: " + text);
                        if (char.IsDigit(token[1]))
                        {
                            ramp.lockType = LockType.Count;
                            ramp.lockCount = token[1] - '0';
                        }
                        else
                        {
                            ramp.lockType = LockType.Color;
                            ramp.lockColor = DressColors.FromCode(token[1]);
                            if (ramp.lockColor == DressColor.None) throw new FormatException("Bad lock color in layout: " + text);
                        }
                        continue;
                    }
                    if (token == "?")
                    {
                        ramp.cells.Add(new CellSpec { covered = true });
                        continue;
                    }
                    DressColor color = DressColors.FromCode(token[0]);
                    if (token.Length != 1 || color == DressColor.None) throw new FormatException("Bad token '" + token + "' in layout: " + text);
                    ramp.cells.Add(new CellSpec { color = color });
                }
                into.Add(ramp);
            }
        }

        public static DressColor[] ParseColors(string codes)
        {
            var list = new List<DressColor>();
            for (int i = 0; i < codes.Length; i++)
            {
                if (codes[i] == ' ') continue;
                DressColor c = DressColors.FromCode(codes[i]);
                if (c == DressColor.None) throw new FormatException("Bad color code '" + codes[i] + "'");
                if (!list.Contains(c)) list.Add(c);
            }
            return list.ToArray();
        }
    }
}
