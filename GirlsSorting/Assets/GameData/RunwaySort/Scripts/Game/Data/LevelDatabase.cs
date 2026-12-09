using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// The baked levels. Built by "Runway Sort ▸ Build ▸ Bake Levels" from <see cref="LevelSpecTable"/>; every entry
    /// was proven solvable at bake time. Levels past the last baked one replay levels from <see cref="loopFromLevel"/>
    /// on with the dress colors shuffled, which keeps them solvable without running the generator on a device.
    /// </summary>
    [CreateAssetMenu(menuName = "Runway Sort/Level Database", fileName = "LevelDatabase")]
    public sealed class LevelDatabase : ScriptableObject
    {
        public LevelDefinition[] levels = new LevelDefinition[0];
        [Tooltip("After the last baked level, loop from this level number with shuffled colors.")]
        public int loopFromLevel = 51;

        public int Count { get { return levels.Length; } }

        public LevelDefinition Get(int levelNumber)
        {
            if (levels.Length == 0) return null;
            if (levelNumber < 1) levelNumber = 1;
            if (levelNumber <= levels.Length) return levels[levelNumber - 1];

            int first = Mathf.Clamp(loopFromLevel, 1, levels.Length) - 1;
            int span = levels.Length - first;
            LevelDefinition source = levels[first + (levelNumber - levels.Length - 1) % span];
            return Remix(source, levelNumber);
        }

        static LevelDefinition Remix(LevelDefinition source, int levelNumber)
        {
            // Renaming colors consistently changes how a level looks but not how it plays.
            var map = new DressColor[DressColors.Count + 1];
            var shuffled = (DressColor[])source.colors.Clone();
            new Rng((ulong)levelNumber * 7919UL).Shuffle(shuffled);
            for (int i = 0; i < source.colors.Length; i++) map[(int)source.colors[i]] = shuffled[i];

            var copy = new LevelDefinition
            {
                level = levelNumber,
                difficulty = source.difficulty,
                intro = LevelIntro.None,
                breather = source.breather,
                capacity = source.capacity,
                goal = source.goal,
                colors = shuffled,
                note = source.note,
                solutionMoves = source.solutionMoves,
                playtestWin = source.playtestWin,
                playtestEarlyStuck = source.playtestEarlyStuck,
                startRamps = Remix(source.startRamps, map),
                queue = Remix(source.queue, map)
            };
            return copy;
        }

        static RampDef[] Remix(RampDef[] ramps, DressColor[] map)
        {
            var result = new RampDef[ramps.Length];
            for (int r = 0; r < ramps.Length; r++)
            {
                RampDef src = ramps[r];
                var dst = new RampDef
                {
                    door = map[(int)src.door],
                    lockType = src.lockType,
                    lockColor = map[(int)src.lockColor],
                    lockCount = src.lockCount,
                    models = new ModelDef[src.models.Length]
                };
                for (int m = 0; m < src.models.Length; m++)
                    dst.models[m] = new ModelDef(map[(int)src.models[m].color], src.models[m].covered);
                result[r] = dst;
            }
            return result;
        }
    }
}
