using System;

namespace RunwaySort
{
    /// <summary>
    /// Whether the game asks for an internet connection at the end of every few levels (see GameManager,
    /// internetCheckEvery). On by default. A bridge outside the game assembly plugs in <see cref="EnabledProvider"/>
    /// to read Remote Config "internet_check_enabled" (Firebase keeps the last fetched value on the device, so this
    /// also works offline).
    /// At the same checkpoints the game can also ask for the ad servers to be reachable (players with an ad blocker or
    /// an ad-blocking Private DNS have internet but no ads). Off by default: the bridge plugs in
    /// <see cref="AdsCheckProvider"/> to read Remote Config "adblock_check_enabled" and to skip players who bought No Ads.
    /// </summary>
    public static class InternetGate
    {
        public static Func<bool> EnabledProvider;
        public static Func<bool> AdsCheckProvider;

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
    }
}
