using System;
using RunwaySort.Core;

namespace RunwaySort
{
    /// <summary>What a finished level looked like, for analytics.</summary>
    public struct LevelResult
    {
        public int level;
        public LevelDifficulty difficulty;
        /// <summary>"Flawless", "Legendary" or "Great".</summary>
        public string rating;
        public int reward;
        public int streak;
        public float seconds;
        public int attempt;
        public int undos;
        public int hints;
        public bool extraRamp;
    }

    /// <summary>
    /// What the game tells the outside world (analytics, ads). The game raises these and never depends on who
    /// listens, so ads and analytics SDKs stay out of the game assembly: bridges in Assets/GameData/Scripts
    /// subscribe (LevelProgressionAnalytics, AdsBridge). Every event is static, so listeners may live in any scene.
    /// </summary>
    public static class GameEvents
    {
        /// <summary>The app has started (Splash). Args: is this the first launch ever, the saved next level.</summary>
        public static event Action<bool, int> GameLaunched;
        /// <summary>The splash window is over: from now on the app no longer counts as opening (no launch App Open ad).</summary>
        public static event Action LaunchWindowClosed;
        /// <summary>The first level of this session is on screen (end of the loading screen). Arg: seconds since launch.</summary>
        public static event Action<float> GameplayReady;

        /// <summary>A level began. Args: level, difficulty, attempt number at this level (1 = first try).</summary>
        public static event Action<int, LevelDifficulty, int> LevelStarted;
        public static event Action<LevelResult> LevelCompleted;
        /// <summary>The player gave up on a level (Restart). Args: level, reason ("restart", "restart_stuck"), seconds played.</summary>
        public static event Action<int, string, float> LevelFailed;
        /// <summary>No moves left: the jam popup opened. Args: level, seconds played.</summary>
        public static event Action<int, float> LevelStuck;
        /// <summary>The board became impossible to win while moves were still left; the game warned the player.
        /// Args: level, seconds played, moves made.</summary>
        public static event Action<int, float, int> LevelLost;
        /// <summary>The "No Internet" / "Ads Blocked" card. Args: action ("shown", "restored", "quit", "left": the app was
        /// sent to the background or closed while the card was up; "adblock_..." for Ads Blocked), level just finished,
        /// seconds waited, reason the check failed (see <see cref="ConnectionCheck"/>; "" once restored).</summary>
        public static event Action<string, int, float, string> InternetPopup;
        /// <summary>The lost-board rescue card. Args: action ("shown", "ramp", "undo", "declined"), level, whether the
        /// ramp costs a rewarded video (none in stock, not enough coins).</summary>
        public static event Action<string, int, bool> RescueOffer;

        /// <summary>Args: booster ("undo", "hint", "extra_ramp"), level, paid with coins (false = from stock).</summary>
        public static event Action<string, int, bool> BoosterUsed;
        /// <summary>Args: screen name ("settings", "lookbook", "how_to_play"), level.</summary>
        public static event Action<string, int> ScreenOpened;
        /// <summary>The player tapped "Next show" on the photo shoot. Arg: the level about to start.</summary>
        public static event Action<int> NextShowPressed;
        /// <summary>A tutorial level was finished. Arg: level.</summary>
        public static event Action<int> TutorialCompleted;
        /// <summary>A rewarded ad request ended. Args: placement ("hint", "extra_ramp"), result ("Rewarded",
        /// "Cancelled", "Unavailable"), level.</summary>
        public static event Action<string, string, int> RewardedAd;

        internal static bool FirstLaunch;

        internal static void RaiseGameLaunched(bool firstLaunch, int savedLevel)
        {
            FirstLaunch = firstLaunch;
            if (GameLaunched != null) GameLaunched(firstLaunch, savedLevel);
        }

        internal static void RaiseLaunchWindowClosed()
        {
            if (LaunchWindowClosed != null) LaunchWindowClosed();
        }

        internal static void RaiseGameplayReady(float secondsSinceLaunch)
        {
            if (GameplayReady != null) GameplayReady(secondsSinceLaunch);
        }

        internal static void RaiseLevelStarted(int level, LevelDifficulty difficulty, int attempt)
        {
            if (LevelStarted != null) LevelStarted(level, difficulty, attempt);
        }

        internal static void RaiseLevelCompleted(LevelResult result)
        {
            if (LevelCompleted != null) LevelCompleted(result);
        }

        internal static void RaiseLevelFailed(int level, string reason, float seconds)
        {
            if (LevelFailed != null) LevelFailed(level, reason, seconds);
        }

        internal static void RaiseLevelStuck(int level, float seconds)
        {
            if (LevelStuck != null) LevelStuck(level, seconds);
        }

        internal static void RaiseInternetPopup(string action, int level, float seconds, string reason)
        {
            if (InternetPopup != null) InternetPopup(action, level, seconds, reason ?? "");
        }

        internal static void RaiseRescueOffer(string action, int level, bool withAd)
        {
            if (RescueOffer != null) RescueOffer(action, level, withAd);
        }

        internal static void RaiseLevelLost(int level, float seconds, int moves)
        {
            if (LevelLost != null) LevelLost(level, seconds, moves);
        }

        internal static void RaiseBoosterUsed(string booster, int level, bool paidWithCoins)
        {
            if (BoosterUsed != null) BoosterUsed(booster, level, paidWithCoins);
        }

        internal static void RaiseScreenOpened(string screen, int level)
        {
            if (ScreenOpened != null) ScreenOpened(screen, level);
        }

        internal static void RaiseNextShowPressed(int level)
        {
            if (NextShowPressed != null) NextShowPressed(level);
        }

        internal static void RaiseRewardedAd(string placement, string result, int level)
        {
            if (RewardedAd != null) RewardedAd(placement, result, level);
        }

        internal static void RaiseTutorialCompleted(int level)
        {
            if (TutorialCompleted != null) TutorialCompleted(level);
        }
    }
}
