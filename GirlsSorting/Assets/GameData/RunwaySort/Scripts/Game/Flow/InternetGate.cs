using System;

namespace RunwaySort
{
    /// <summary>
    /// Whether, and after which levels, the game asks for an internet connection before the next level (see
    /// GameManager, NextShow). On by default. A bridge outside the game assembly plugs in the providers to read
    /// Remote Config (Firebase keeps the last fetched values on the device, so they also apply offline):
    /// - "internet_check_enabled" (<see cref="EnabledProvider"/>): switches the checkpoints off;
    /// - "internet_check_first_level" (<see cref="FirstLevelProvider"/>): the first checkpoint after install comes once
    ///   this level is won. Used only once per install: after that first checkpoint it no longer matters;
    /// - "internet_check_every" (<see cref="EveryProvider"/>): every later checkpoint comes this many won levels after
    ///   the previous one, on any day.
    /// The levels where checkpoints happened are saved (PlayerProgress.internetCheckedLevel), see <see cref="IsDue"/>.
    /// At the same checkpoints the game can also ask for the ad servers to be reachable (players with an ad blocker or
    /// an ad-blocking Private DNS have internet but no ads). Off by default: the bridge plugs in
    /// <see cref="AdsCheckProvider"/> to read Remote Config "adblock_check_enabled" and to skip players who bought No Ads.
    /// </summary>
    public static class InternetGate
    {
        public static Func<bool> EnabledProvider;
        public static Func<bool> AdsCheckProvider;
        /// <summary>Remote level of the first checkpoint, or null when there is no remote value (use the default).</summary>
        public static Func<int?> FirstLevelProvider;
        /// <summary>Remote gap between later checkpoints, or null when there is no remote value (use the default).</summary>
        public static Func<int?> EveryProvider;

        public static bool Enabled
        {
            get
            {
                try { return EnabledProvider == null || EnabledProvider(); }
                catch (Exception) { return true; }
            }
        }

        public static bool AdsCheckEnabled
        {
            get
            {
                try { return AdsCheckProvider != null && AdsCheckProvider(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>The level whose win brings the first checkpoint after install (0 = no checkpoints).</summary>
        public static int FirstLevel(int fallback) { return Read(FirstLevelProvider, fallback); }

        /// <summary>How many won levels after the previous checkpoint the next one comes (0 = no more after the first).</summary>
        public static int Every(int fallback) { return Read(EveryProvider, fallback); }

        static int Read(Func<int?> provider, int fallback)
        {
            int? value = null;
            try { if (provider != null) value = provider(); }
            catch (Exception) { } // unreadable: the default
            return Math.Max(0, value ?? fallback);
        }

        /// <summary>
        /// Whether winning <paramref name="wonLevel"/> brings a checkpoint. <paramref name="lastCheckedLevel"/> is the
        /// level of the previous checkpoint, 0 while there has been none since install: then the first-level value
        /// decides, afterwards only the gap from the previous checkpoint does.
        /// </summary>
        public static bool IsDue(int wonLevel, int lastCheckedLevel, int firstLevel, int every)
        {
            if (lastCheckedLevel <= 0) return firstLevel > 0 && wonLevel >= firstLevel;
            return every > 0 && wonLevel >= lastCheckedLevel + every;
        }
    }
}
