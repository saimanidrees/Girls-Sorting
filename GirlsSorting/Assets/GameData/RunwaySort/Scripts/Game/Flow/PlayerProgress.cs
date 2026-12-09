using System;
using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>Everything that persists between sessions.</summary>
    [Serializable]
    public sealed class PlayerProgress
    {
        public int level = 1;
        public int coins;
        public int streak;
        public int bestStreak;
        public int hints;
        public int extraRamps;
        public bool hintsGranted;
        public bool extraRampsGranted;
        public bool sound = true;
        public bool music = true;
        public bool vibration = true;
        public bool notifications = true;
        /// <summary>Tries at <see cref="attemptsLevel"/> so far, including the current one (analytics).</summary>
        public int attempts;
        public int attemptsLevel;
        /// <summary>Levels started / completed over the player's lifetime (analytics).</summary>
        public int levelsStarted;
        public int levelsCompleted;
        /// <summary>Bit per <see cref="LevelIntro"/> value already shown.</summary>
        public int introsSeen;
        /// <summary>Polaroids collected per star, indexed by <see cref="DressColor"/>.</summary>
        public int[] lookbook = new int[DressColors.Count + 1];

        public bool HasSeen(LevelIntro intro) { return (introsSeen & (1 << (int)intro)) != 0; }
        public void MarkSeen(LevelIntro intro) { introsSeen |= 1 << (int)intro; }
    }

    /// <summary>PlayerPrefs-backed save. One JSON blob, one key, versioned so the format can change later.</summary>
    public static class SaveService
    {
        const string Key = "runwaysort.progress.v1";

        public static PlayerProgress Load()
        {
            PlayerProgress progress = null;
            string json = PlayerPrefs.GetString(Key, null);
            if (!string.IsNullOrEmpty(json))
            {
                try { progress = JsonUtility.FromJson<PlayerProgress>(json); }
                catch (Exception e) { Debug.LogWarning("Runway Sort: save data unreadable, starting fresh. " + e.Message); }
            }
            if (progress == null) progress = new PlayerProgress();
            if (progress.lookbook == null || progress.lookbook.Length != DressColors.Count + 1)
            {
                var book = new int[DressColors.Count + 1];
                if (progress.lookbook != null) Array.Copy(progress.lookbook, book, Math.Min(book.Length, progress.lookbook.Length));
                progress.lookbook = book;
            }
            if (progress.level < 1) progress.level = 1;
            return progress;
        }

        public static void Save(PlayerProgress progress)
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(progress));
            PlayerPrefs.Save();
        }

        public static void Wipe()
        {
            PlayerPrefs.DeleteKey(Key);
        }
    }
}
