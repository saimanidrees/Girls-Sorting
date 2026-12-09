using UnityEngine;

namespace RunwaySort
{
    public enum Cast
    {
        New, // the chibi girls (default)
        Old  // the slim runway girls
    }

    /// <summary>
    /// Which set of girls this player sees. Firebase Remote Config key <see cref="RemoteKey"/> ("new" or "old")
    /// decides it once, on the first launch after install, if the value arrives during the splash window; otherwise
    /// the player gets the default. The choice is saved and never changes afterwards, so a player keeps the same girls.
    /// The ads bridge (outside the game assembly) reports the remote value with <see cref="ReportRemote"/>.
    /// </summary>
    public static class GirlCast
    {
        public const string RemoteKey = "girls_cast";
        public const Cast Default = Cast.New;
        const string SavedKey = "runwaysort.girlsCast";

        static string _remote;

        /// <summary>The Remote Config value, when Firebase has delivered one this session.</summary>
        public static void ReportRemote(string value)
        {
            _remote = value;
        }

        public static bool IsDecided { get { return PlayerPrefs.HasKey(SavedKey); } }

        /// <summary>This player's girls: the saved choice, or the default before one is made.</summary>
        public static Cast Current
        {
            get { return IsDecided ? Parse(PlayerPrefs.GetString(SavedKey)) : Default; }
        }

        /// <summary>End of the splash window: the first launch fixes the girls for good, from Remote Config if it came.</summary>
        public static void Decide()
        {
            if (IsDecided) return;
            Cast cast = Parse(_remote);
            PlayerPrefs.SetString(SavedKey, cast == Cast.Old ? "old" : "new");
            PlayerPrefs.Save();
            Debug.Log("[GirlCast] decided " + cast + (_remote == null ? " (no remote value, default)" : " (remote \"" + _remote + "\")"));
        }

        static Cast Parse(string value)
        {
            return value != null && value.Trim().ToLowerInvariant() == "old" ? Cast.Old : Default;
        }
    }
}
