using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>
    /// Hand tuning from live player data, applied by the level baker after a level is generated. Each entry swaps the
    /// dress colors of two start cells (ramp, index, ramp, index; index 0 = door end). Garment bags stay where they
    /// are. The bake is deterministic, so the same swaps always give the same board. A swap set that would make the
    /// level unsolvable is not applied. The LevelDatabase asset already holds the tuned levels.
    /// </summary>
    public static class LevelTuning
    {
        static readonly Dictionary<int, int[][]> Swaps = new Dictionary<int, int[][]>
        {
            // Level 8 (2026-12-02): the bot jammed before the first collection in 67% of games; 50 of 72 players
            // jammed. Two swaps: early jams about 25%, win rate unchanged (about 93%).
            { 8, new[] { new[] { 0, 1, 3, 2 }, new[] { 1, 3, 2, 2 } } },
            // Level 10 (2026-12-02): the onboarding peak jammed in the opening in 62% of games, 18% of players quit
            // there. Five swaps (8 models): early jams about 15-22%, bot win about 87% (was 61%), still the peak of 6-11.
            { 10, new[] { new[] { 0, 0, 3, 3 }, new[] { 0, 3, 1, 1 }, new[] { 0, 3, 2, 3 }, new[] { 0, 1, 3, 1 }, new[] { 0, 3, 1, 3 } } },
        };

        public static bool Has(int level) { return Swaps.ContainsKey(level); }

        /// <summary>Applies this level's swaps and refreshes its solution length and playtest numbers. False if the
        /// level has no tuning or the tuned board would not be solvable (the level is then left as generated).</summary>
        public static bool Apply(LevelDefinition level)
        {
            int[][] swaps;
            if (level == null || !Swaps.TryGetValue(level.level, out swaps)) return false;

            for (int i = 0; i < swaps.Length; i++)
            {
                int[] s = swaps[i];
                if (s[0] >= level.startRamps.Length || s[2] >= level.startRamps.Length
                    || s[1] >= level.startRamps[s[0]].models.Length || s[3] >= level.startRamps[s[2]].models.Length) return false;
            }
            for (int i = 0; i < swaps.Length; i++) SwapColors(level, swaps[i]);

            var state = new BoardState();
            state.Load(level);
            BoardSolver.Result solved = new BoardSolver().Solve(state, 200000);
            if (!solved.solved)
            {
                for (int i = swaps.Length - 1; i >= 0; i--) SwapColors(level, swaps[i]); // undo, keep the generated board
                return false;
            }
            var bot = new PlaytestBot();
            level.solutionMoves = solved.moves;
            level.playtestWin = bot.WinPercent(level, 300, (ulong)level.level * 7919UL);
            level.playtestEarlyStuck = bot.EarlyStuckPercent;
            return true;
        }

        static void SwapColors(LevelDefinition level, int[] s)
        {
            ModelDef a = level.startRamps[s[0]].models[s[1]];
            ModelDef b = level.startRamps[s[2]].models[s[3]];
            DressColor c = a.color;
            a.color = b.color;
            b.color = c;
            level.startRamps[s[0]].models[s[1]] = a;
            level.startRamps[s[2]].models[s[3]] = b;
        }
    }
}
