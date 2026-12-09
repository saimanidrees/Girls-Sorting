using System.Diagnostics;
using System.IO;
using System.Text;
using RunwaySort.Core;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// Bakes <see cref="LevelSpecTable"/> into the LevelDatabase asset. Every level is generated from its sheet row
    /// and proven solvable by the same solver the game uses for hints. The bake is deterministic: the same table
    /// always produces the same levels.
    /// </summary>
    public static class LevelBaker
    {
        [MenuItem("Runway Sort/Build/Bake Levels")]
        public static void BakeMenu()
        {
            Bake(true);
        }

        public static LevelDatabase Bake(bool log)
        {
            var generator = new LevelGenerator();
            var settings = new LevelGenerator.Settings();
            var levels = new LevelDefinition[LevelSpecTable.LevelCount];
            var report = new StringBuilder();
            var watch = Stopwatch.StartNew();
            int failed = 0;

            try
            {
                for (int i = 0; i < levels.Length; i++)
                {
                    LevelSpec spec = LevelSpecTable.All[i];
                    EditorUtility.DisplayProgressBar("Runway Sort", "Baking level " + spec.level, i / (float)levels.Length);

                    LevelGenerator.Report r;
                    LevelDefinition level = generator.Generate(spec, settings, out r);
                    if (level == null)
                    {
                        failed++;
                        report.AppendLine("Level " + spec.level + ": FAILED after " + r.candidatesTried + " candidates");
                        continue;
                    }
                    if (LevelTuning.Has(spec.level))
                    {
                        bool tuned = LevelTuning.Apply(level);
                        report.AppendLine("Level " + spec.level + (tuned ? ": hand-tuned (LevelTuning)" : ": hand tuning NOT applied (would be unsolvable)"));
                    }
                    levels[i] = level;
                    report.AppendLine("Level " + spec.level
                        + " [" + spec.role + "]"
                        + (level.playtestWin >= 0 ? ", bot wins " + level.playtestWin + "% (target " + spec.playtestMin + "–" + spec.playtestMax + ")" : "")
                        + (level.playtestEarlyStuck >= 0 ? ", stuck early " + level.playtestEarlyStuck + "%" + (spec.maxEarlyStuck >= 0 ? " (max " + spec.maxEarlyStuck + ")" : "") : "")
                        + ", " + LevelGenerator.FirstCollectionOptions(level) + " way(s) to begin"
                        + ": " + TierName(r.tier)
                        + ", " + level.startRamps.Length + " ramps + " + level.queue.Length + " queued"
                        + ", solved in " + r.solutionMoves + " moves"
                        + " (" + r.candidatesTried + (r.candidatesTried == 1 ? " candidate)" : " candidates)"));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (failed > 0)
            {
                Debug.LogError("Runway Sort: " + failed + " level(s) could not be generated. Database left unchanged.\n" + report);
                return null;
            }

            Directory.CreateDirectory(BuildPaths.Data);
            var database = AssetDatabase.LoadAssetAtPath<LevelDatabase>(BuildPaths.LevelDatabase);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<LevelDatabase>();
                AssetDatabase.CreateAsset(database, BuildPaths.LevelDatabase);
            }
            database.levels = levels;
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();

            if (log)
                Debug.Log("Runway Sort: baked " + levels.Length + " levels in " + watch.ElapsedMilliseconds + " ms.\n" + report);
            return database;
        }

        static string TierName(int tier)
        {
            switch (tier)
            {
                case LevelGenerator.TierExact: return "sheet layout";
                case LevelGenerator.TierPadded: return "sheet layout + extra models";
                case LevelGenerator.TierLoosened: return "sheet layout - a few models";
                case LevelGenerator.TierShape: return "sheet shape, colors re-dealt";
                default: return "generated from the row's numbers";
            }
        }
    }
}
