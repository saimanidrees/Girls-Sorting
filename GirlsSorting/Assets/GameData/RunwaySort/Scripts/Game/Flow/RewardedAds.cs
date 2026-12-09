using System;

namespace RunwaySort
{
    public enum RewardedResult
    {
        /// <summary>The player watched the ad: give the reward.</summary>
        Rewarded,
        /// <summary>The ad was closed before the end: no reward.</summary>
        Cancelled,
        /// <summary>No ad could be shown (not loaded, no network, ads not set up).</summary>
        Unavailable,
        /// <summary>No ad could be shown, but the reward was given anyway (limited free uses per day, see AdsBridge).</summary>
        FreeNoAd
    }

    /// <summary>
    /// The game's door to rewarded video ads. The ads SDK stays outside the game assembly: a bridge
    /// (Assets/GameData/Scripts/Ads/AdsBridge) plugs in <see cref="Provider"/>. With no provider (e.g. GamePlay
    /// started directly in the editor) every request answers <see cref="RewardedResult.Unavailable"/>.
    /// </summary>
    public static class RewardedAds
    {
        /// <summary>(placement, callback). The callback must be called exactly once, on the main thread.</summary>
        public static Action<string, Action<RewardedResult>> Provider;

        public static bool Busy { get; private set; }

        /// <summary>Shows a rewarded ad for <paramref name="placement"/> ("hint", "extra_ramp", ...).</summary>
        public static void Show(string placement, Action<RewardedResult> done)
        {
            if (Busy) return;
            if (Provider == null)
            {
                Report(placement, RewardedResult.Unavailable, done);
                return;
            }
            Busy = true;
            Provider(placement, result =>
            {
                Busy = false;
                Report(placement, result, done);
            });
        }

        static void Report(string placement, RewardedResult result, Action<RewardedResult> done)
        {
            GameEvents.RaiseRewardedAd(placement, result.ToString(), LevelProgress.LevelCounter);
            if (done != null) done(result);
        }
    }
}
