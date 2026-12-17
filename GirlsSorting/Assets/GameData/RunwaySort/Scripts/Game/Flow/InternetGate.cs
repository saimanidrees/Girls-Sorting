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
    /// The last checkpoint the player got through online is saved (PlayerProgress.internetCheckedLevel), see <see cref="IsDue"/>;
    /// one left at the card (Quit, or the app closed) is asked again at the next launch.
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
        /// <summary>Remote seconds between the timed internet checks after the first checkpoint, or null when there is
        /// no remote value (use the default).</summary>
        public static Func<int?> RecheckSecondsProvider;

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

        /// <summary>Once the first checkpoint is passed, the internet is checked again every this many seconds and the
        /// card shows at once when it is gone (0 = no timed checks).</summary>
        public static int RecheckSeconds(int fallback) { return Read(RecheckSecondsProvider, fallback); }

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

    /// <summary>
    /// Why a connection check failed, as sent in analytics ("no_internet" reason, "internet_popup" reason). The check
    /// asks Google's connectivity address, which answers 204 only when the internet really works.
    /// </summary>
    public static class ConnectionCheck
    {
        /// <summary>The internet works.</summary>
        public const string Ok = "";
        /// <summary>No Wi-Fi or mobile data at all (flight mode, data off).</summary>
        public const string NoNetwork = "no_network";
        /// <summary>On a network, but the address could not be looked up: broken DNS or a blocking Private DNS.</summary>
        public const string DnsError = "dns_error";
        /// <summary>On a network, but no answer in time: a very slow or dead connection.</summary>
        public const string Timeout = "timeout";
        /// <summary>On a network, but the server could not be reached (refused, dropped, TLS failed).</summary>
        public const string NoConnection = "no_connection";
        /// <summary>An answer came, but not the real one: login-page Wi-Fi or a used-up data plan.</summary>
        public const string CaptivePortal = "captive_portal";
        /// <summary>The internet works but the ad servers are blocked (ad blocker, ad-blocking Private DNS).</summary>
        public const string AdsBlocked = "ads_blocked";

        /// <param name="reachable">False when the phone reports no network at all (no request was sent).</param>
        /// <param name="result">The request's result, as UnityWebRequest.Result.</param>
        /// <param name="responseCode">The HTTP status (204 when the internet works).</param>
        /// <param name="error">The request's error text, if any.</param>
        public static string Classify(bool reachable, UnityEngine.Networking.UnityWebRequest.Result result, long responseCode, string error)
        {
            if (!reachable) return NoNetwork;
            if (result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                return responseCode == 204 ? Ok : CaptivePortal;
            if (result == UnityEngine.Networking.UnityWebRequest.Result.ProtocolError) return CaptivePortal;
            string e = (error ?? "").ToLowerInvariant();
            if (e.Contains("resolve") || e.Contains("dns") || e.Contains("host not found")) return DnsError;
            if (e.Contains("timeout") || e.Contains("timed out")) return Timeout;
            return NoConnection;
        }

        /// <summary>The same for a finished request.</summary>
        public static string Classify(UnityEngine.Networking.UnityWebRequest request)
        {
            return Classify(true, request.result, request.responseCode, request.error);
        }
    }
}
