using System;

namespace RunwaySort.Core
{
    /// <summary>One model standing on a ramp.</summary>
    [Serializable]
    public struct ModelDef
    {
        public DressColor color;
        /// <summary>In a garment bag: the color is hidden until nobody stands behind her.</summary>
        public bool covered;

        public ModelDef(DressColor color, bool covered = false)
        {
            this.color = color;
            this.covered = covered;
        }
    }

    /// <summary>A ramp as it enters the board. <c>models[0]</c> is the model nearest the door.</summary>
    [Serializable]
    public sealed class RampDef
    {
        /// <summary>The door's color: a full line of that color clears here. <see cref="DressColor.None"/> is a white
        /// door, a holding ramp that never clears.</summary>
        public DressColor door;
        public LockType lockType;
        public DressColor lockColor;
        public int lockCount;
        public ModelDef[] models = Array.Empty<ModelDef>();
    }

    /// <summary>
    /// A fully specified level: the ramps on the board at the start and the ramps that roll in, one after each
    /// completed collection. Plain data, so it serializes inside a ScriptableObject and loads with no parsing.
    /// </summary>
    [Serializable]
    public sealed class LevelDefinition
    {
        public int level;
        public LevelDifficulty difficulty;
        public LevelIntro intro;
        public bool breather;

        /// <summary>Max models per ramp (3–6).</summary>
        public int capacity;
        /// <summary>Collections needed to win.</summary>
        public int goal;
        /// <summary>The dress colors used, in sheet order. Drives the photo-shoot line-up.</summary>
        public DressColor[] colors = Array.Empty<DressColor>();

        public RampDef[] startRamps = Array.Empty<RampDef>();
        public RampDef[] queue = Array.Empty<RampDef>();

        public string note;

        // Bake diagnostics.
        public int solutionMoves;
        /// <summary>PlaytestBot win rate (percent) measured at bake time; -1 = not measured.</summary>
        public int playtestWin = -1;
        /// <summary>Percent of PlaytestBot games stuck in the opening (before a third of the goal); -1 = not measured.</summary>
        public int playtestEarlyStuck = -1;
        /// <summary>
        /// Tutorial levels: the line the hints walk the player through, as (from, index, to) triples in rules slot
        /// order. Checked legal and still winnable at bake time. Empty for other levels.
        /// </summary>
        public int[] tutorialMoves = new int[0];
        /// <summary>Caption for each scripted tutorial move (empty = keep the current caption).</summary>
        public string[] tutorialTips = new string[0];
        public int generatorTier;
        public int generatorAttempt;
    }
}
