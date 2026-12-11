using RunwaySort;
using RunwaySort.Core;
using UnityEngine;

/// <summary>
/// Listens to the game's events (RunwaySort.GameEvents) and sends them through AnalyticsEventsManager:
/// game launch, gameplay ready, level start / complete / fail (GameAnalytics progression + Firebase),
/// stuck, boosters, screens and tutorial completion.
/// The level number keeps counting after all levels are done (101, 102, ...), so the funnel stays unique.
/// Lives with AnalyticsEventsManager in the Splash scene (kept across scenes). When GamePlay is played directly
/// in the editor there is no AnalyticsEventsManager, so events are only logged here.
/// </summary>
public class LevelProgressionAnalytics : MonoBehaviour
{
    [SerializeField] private bool logInEditor = true;

    private int _startedLevel = -1;
    private int _attempt = 1;
    private static LevelProgressionAnalytics _instance;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        if (transform.parent == null) DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        GameEvents.GameLaunched += OnGameLaunched;
        GameEvents.GameplayReady += OnGameplayReady;
        GameEvents.LevelStarted += OnLevelStarted;
        GameEvents.LevelCompleted += OnLevelCompleted;
        GameEvents.LevelFailed += OnLevelFailed;
        GameEvents.LevelStuck += OnLevelStuck;
        GameEvents.LevelLost += OnLevelLost;
        GameEvents.InternetPopup += OnInternetPopup;
        GameEvents.RescueOffer += OnRescueOffer;
        GameEvents.BoosterUsed += OnBoosterUsed;
        GameEvents.ScreenOpened += OnScreenOpened;
        GameEvents.TutorialCompleted += OnTutorialCompleted;
        GameEvents.RewardedAd += OnRewardedAd;
    }

    private void OnDisable()
    {
        GameEvents.GameLaunched -= OnGameLaunched;
        GameEvents.GameplayReady -= OnGameplayReady;
        GameEvents.LevelStarted -= OnLevelStarted;
        GameEvents.LevelCompleted -= OnLevelCompleted;
        GameEvents.LevelFailed -= OnLevelFailed;
        GameEvents.LevelStuck -= OnLevelStuck;
        GameEvents.LevelLost -= OnLevelLost;
        GameEvents.InternetPopup -= OnInternetPopup;
        GameEvents.RescueOffer -= OnRescueOffer;
        GameEvents.BoosterUsed -= OnBoosterUsed;
        GameEvents.ScreenOpened -= OnScreenOpened;
        GameEvents.TutorialCompleted -= OnTutorialCompleted;
        GameEvents.RewardedAd -= OnRewardedAd;
    }

    private void OnGameLaunched(bool firstLaunch, int savedLevel)
    {
        var analytics = AnalyticsEventsManager.Instance;
        int session = AdConstants.getGameSession();
        Log("GAME LAUNCH (first " + firstLaunch + ", saved level " + savedLevel + ", session " + session + ")", analytics);
        if (analytics) analytics.GameLaunch(firstLaunch, savedLevel, session);
    }

    private void OnGameplayReady(float seconds)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("GAMEPLAY READY after " + seconds.ToString("0.0") + " s", analytics);
        if (analytics) analytics.GameplayReady(seconds);
    }

    private void OnLevelStarted(int level, LevelDifficulty difficulty, int attempt)
    {
        _startedLevel = level;
        _attempt = attempt;
        var analytics = AnalyticsEventsManager.Instance;
        Log("Level " + level + " START (" + difficulty + ", attempt " + attempt + ")", analytics);
        if (analytics) analytics.LevelStart(level, difficulty.ToString(), attempt);
    }

    private void OnLevelCompleted(LevelResult r)
    {
        if (_startedLevel != r.level) Log("Level " + r.level + " completed without a matching start", null);
        _startedLevel = -1;
        var analytics = AnalyticsEventsManager.Instance;
        Log("Level " + r.level + " COMPLETE (" + r.rating + ", " + r.seconds.ToString("0") + " s, attempt " + r.attempt
            + ", undo " + r.undos + ", hint " + r.hints + ", ramp " + r.extraRamp + ", +" + r.reward + ")", analytics);
        if (analytics)
            analytics.LevelComplete(r.level, r.difficulty.ToString(), r.rating, r.seconds, r.attempt, r.undos, r.hints,
                r.extraRamp, r.reward, r.streak);
    }

    private void OnLevelFailed(int level, string reason, float seconds)
    {
        _startedLevel = -1;
        var analytics = AnalyticsEventsManager.Instance;
        Log("Level " + level + " FAIL (" + reason + ", " + seconds.ToString("0") + " s)", analytics);
        if (analytics) analytics.LevelFail(level, reason, seconds, _attempt);
    }

    private void OnLevelStuck(int level, float seconds)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Level " + level + " STUCK after " + seconds.ToString("0") + " s", analytics);
        if (analytics) analytics.LevelStuck(level, seconds);
    }

    private void OnInternetPopup(string action, int level, float seconds, string reason)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("INTERNET POPUP " + action + " after level " + level + (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")")
            + (seconds > 0f ? ", waited " + seconds.ToString("0") + " s" : ""), analytics);
        if (analytics) analytics.InternetPopup(action, level, seconds, reason);
    }

    private void OnRescueOffer(string action, int level, bool withAd)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("RESCUE OFFER " + action + " on level " + level + (withAd ? " (ad)" : " (stock/coins)"), analytics);
        if (analytics) analytics.RescueOffer(action, level, withAd);
    }

    private void OnLevelLost(int level, float seconds, int moves)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Level " + level + " LOST (warned) after " + seconds.ToString("0") + " s, " + moves + " moves", analytics);
        if (analytics) analytics.LevelLost(level, seconds, moves);
    }

    private void OnBoosterUsed(string booster, int level, bool paidWithCoins)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Booster " + booster + " on level " + level + (paidWithCoins ? " (coins)" : " (stock)"), analytics);
        if (analytics) analytics.BoosterUsed(booster, level, paidWithCoins);
    }

    private void OnScreenOpened(string screen, int level)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Screen " + screen + " (level " + level + ")", analytics);
        if (analytics) analytics.ScreenOpened(screen, level);
    }

    private void OnTutorialCompleted(int level)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Tutorial complete (level " + level + ")", analytics);
        if (analytics) analytics.TutorialComplete(level);
    }

    private void OnRewardedAd(string placement, string result, int level)
    {
        var analytics = AnalyticsEventsManager.Instance;
        Log("Rewarded " + placement + " -> " + result + " (level " + level + ")", analytics);
        if (analytics) analytics.RewardedAd(placement, result, level);
    }

    private void Log(string message, AnalyticsEventsManager analytics)
    {
#if UNITY_EDITOR
        if (logInEditor)
            Debug.Log("[Analytics] " + message + (analytics ? "" : "  (AnalyticsEventsManager not loaded, start from Splash to send)"));
#endif
    }
}
