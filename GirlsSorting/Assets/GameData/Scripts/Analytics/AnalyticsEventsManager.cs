using System.Collections.Generic;
using Firebase.Analytics;
using GameAnalyticsSDK;
using UnityEngine;
public class AnalyticsEventsManager : MonoBehaviour
{
    public enum LevelState
    {
        Start,
        Complete,
        Fail
    }
    #region Constants 
    private const string UserLevelString = "Level", UserModeString = "Mode", UserTaskString = "Task", LevelAnalysisString = "LevelAnalysis";
    #endregion
    
    [SerializeField] private bool showLogs = false;
    public static AnalyticsEventsManager Instance;
    private void Awake()
    {
        Instance = this;
        GameAnalytics.Initialize();
        DontDestroyOnLoad(gameObject);
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Debug.unityLogger.logEnabled = showLogs;
        MaxSdk.SetVerboseLogging(showLogs);
    }
    private void OnEnable()
    {
        MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent += OnMaxInterstitialLoadFailed;
    }
    private void OnDisable()
    {
        MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent -= OnMaxInterstitialLoadFailed;
    }
    public void ShowLogs(string str)
    {
        if(showLogs)
            Debug.Log(str);
    }
    public bool AreLogsEnabled()
    {
        return showLogs;
    }
    
    #region ProgressionEvents
    public void CustomEvent(string eventName)
    {
        ShowLogs("Sending Custom Event: " + eventName);
        GameAnalytics.NewDesignEvent(eventName);
        GameAnalytics.NewProgressionEvent(GAProgressionStatus.Start, eventName);
    }
    public void ProgressionEventStart(int levelNo)
    {
        ProgressionEventSingleMode(GAProgressionStatus.Start, levelNo);
        FirebaseAnalyticsEvent(LevelState.Start, levelNo);
    }
    public void ProgressionEventComplete(int levelNo)
    {
        ProgressionEventSingleMode(GAProgressionStatus.Complete, levelNo);
        FirebaseAnalyticsEvent(LevelState.Complete, levelNo);
    }
    public void ProgressionEventFail(int levelNo)
    {
        ProgressionEventSingleMode(GAProgressionStatus.Fail, levelNo);
        FirebaseAnalyticsEvent(LevelState.Fail, levelNo);
    }
    private void ProgressionEventSingleMode(GAProgressionStatus status, int levelNo)
    {
        var msg = UserLevelString + levelNo;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(status, msg);
    }
    private void ProgressionEventMultipleModes(GAProgressionStatus status, int modeNo, int levelNo)
    {
        var msg = UserModeString + modeNo + UserLevelString + levelNo;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(status, msg);
    }
    public void ProgressionEventPerTask(int levelNo, int taskNo)
    {
        var msg = UserLevelString + levelNo + UserTaskString + taskNo;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(GAProgressionStatus.Complete, msg);
    }
    public void ProgressionEventPerTask(int levelNo, string taskName)
    {
        var msg = UserLevelString + levelNo + UserTaskString + taskName;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(GAProgressionStatus.Complete, msg);
        GameAnalytics.NewDesignEvent(msg);
    }
    public void ProgressionEventPerTaskWithLevelName(string levelName, string taskName, int taskIndex)
    {
        var msg = levelName + taskName + taskIndex;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(GAProgressionStatus.Complete, msg);
        GameAnalytics.NewDesignEvent(msg);
    }

    public void ProgressionEventPerTaskWithLevelName(string levelName, string taskName)
    {
        var msg = levelName + taskName;
        ShowLogs("Sending Progression Event: " + msg);
        GameAnalytics.NewProgressionEvent(GAProgressionStatus.Complete, msg);
        GameAnalytics.NewDesignEvent(msg);
    }

    #endregion
    
    #region Ad Events

    /// <summary>
    /// The device had no internet when an ad was about to load. Sent once per offline streak.
    /// GameAnalytics: design event "Ads:NoInternet:&lt;ad_type&gt;". Firebase: "no_internet" with ad_type, level and
    /// reason: no_network (no Wi-Fi or data), dns_error (connected but addresses don't resolve), timeout,
    /// no_connection (connected but the server is unreachable) or captive_portal (login-page Wi-Fi, used-up data);
    /// see RunwaySort.ConnectionCheck.
    /// Firebase keeps it on the device and uploads it when the internet returns (events over 72 hours late are dropped).
    /// </summary>
    public void NoInternet(string adType, string reason)
    {
        var level = LevelProgress.LevelCounter;
        ShowLogs("Sending Ad Event: no internet (" + adType + ", level " + level + ", " + reason + ")");
        try
        {
            GameAnalytics.NewDesignEvent("Ads:NoInternet:" + adType, level);
            LogFirebase("no_internet",
                new Parameter("ad_type", adType),
                new Parameter("level", level),
                new Parameter("reason", string.IsNullOrEmpty(reason) ? "unknown" : reason));
        }
        catch (System.Exception e)
        {
            ShowLogs("No internet event not sent: " + e.Message);
        }
    }

    private void OnMaxInterstitialLoadFailed(string adUnitId, MaxSdkBase.ErrorInfo errorInfo)
    {
        InterstitialLoadFailed("max", adUnitId, (int)errorInfo.Code, errorInfo.Message);
    }

    /// <summary>
    /// An interstitial failed to load. GameAnalytics: design event "Ads:Interstitial:LoadFailed:&lt;network&gt;"
    /// with the error code as its value. Firebase: "interstitial_load_failed" with network, error_code,
    /// error_message and level. Fires on every failed attempt, including the kit's automatic retries.
    /// </summary>
    public void InterstitialLoadFailed(string network, string adUnitId, int errorCode, string errorMessage)
    {
        var level = LevelProgress.LevelCounter;
        ShowLogs("Sending Ad Event: interstitial load failed (" + network + ", code " + errorCode + ", level " + level + "): " + errorMessage);
        try
        {
            GameAnalytics.NewDesignEvent("Ads:Interstitial:LoadFailed:" + network, errorCode);
            var message = errorMessage ?? string.Empty;
            if (message.Length > 100) message = message.Substring(0, 100); // Firebase limit for string parameters
            LogFirebase("interstitial_load_failed",
                new Parameter("network", network),
                new Parameter("error_code", errorCode),
                new Parameter("error_message", message),
                new Parameter("level", level));
        }
        catch (System.Exception e)
        {
            ShowLogs("Interstitial load failed event not sent: " + e.Message);
        }
    }

    #endregion

    #region Runway Sort player journey
    // GameAnalytics: design events "Area:Action[:Detail]" with a value. Firebase: snake_case events with
    // parameters, so funnels (launch -> level_start -> level_complete per level) can be built in either tool.

    public void GameLaunch(bool firstLaunch, int savedLevel, int session)
    {
        ShowLogs("Sending Journey Event: game launch (first " + firstLaunch + ", level " + savedLevel + ", session " + session + ")");
        GameAnalytics.NewDesignEvent(firstLaunch ? "Launch:First" : "Launch:Return", savedLevel);
        LogFirebase("game_launch",
            new Parameter("first_launch", firstLaunch ? 1 : 0),
            new Parameter("level", savedLevel),
            new Parameter("session", session));
        if (firstLaunch) LogFirebase("first_launch_rs");
        SetFirebaseUserProperty("install_build", InstallBuild(firstLaunch));
    }

    private const string InstallBuildKey = "analytics.installBuild";

    /// <summary>
    /// The app version this install started on, kept on the device from the first launch, for the "install_build"
    /// user property: build cohorts that don't depend on first_open's version (which some installs lack or report
    /// from a later build). Installs from before this property existed report "pre_" + the version they first ran
    /// it on (their real install build is unknown). Cleared with the app's data.
    /// </summary>
    private static string InstallBuild(bool firstLaunch)
    {
        string build = PlayerPrefs.GetString(InstallBuildKey, "");
        if (string.IsNullOrEmpty(build))
        {
            build = firstLaunch ? Application.version : "pre_" + Application.version;
            PlayerPrefs.SetString(InstallBuildKey, build);
            PlayerPrefs.Save();
        }
        return build;
    }

    public void GameplayReady(float secondsSinceLaunch)
    {
        ShowLogs("Sending Journey Event: gameplay ready after " + secondsSinceLaunch.ToString("0.0") + " s");
        GameAnalytics.NewDesignEvent("Launch:GameplayReady", secondsSinceLaunch);
        LogFirebase("gameplay_ready", new Parameter("seconds", (double)secondsSinceLaunch));
    }

    public void LevelStart(int level, string difficulty, int attempt)
    {
        ProgressionEventStart(level);
        GameAnalytics.NewDesignEvent("Level:Attempt:" + UserLevelString + level, attempt);
        LogFirebase("level_start",
            new Parameter("level", level),
            new Parameter("difficulty", difficulty),
            new Parameter("attempt", attempt));
    }

    public void LevelComplete(int level, string difficulty, string rating, float seconds, int attempt, int undos, int hints,
        bool extraRamp, int reward, int streak)
    {
        ProgressionEventComplete(level);
        GameAnalytics.NewDesignEvent("Level:Time:" + UserLevelString + level, seconds);
        GameAnalytics.NewDesignEvent("Level:Attempts:" + UserLevelString + level, attempt);
        GameAnalytics.NewDesignEvent("Level:Rating:" + rating, level);
        LogFirebase("level_complete",
            new Parameter("level", level),
            new Parameter("difficulty", difficulty),
            new Parameter("rating", rating),
            new Parameter("seconds", (double)seconds),
            new Parameter("attempt", attempt),
            new Parameter("undos", undos),
            new Parameter("hints", hints),
            new Parameter("extra_ramp", extraRamp ? 1 : 0),
            new Parameter("reward", reward),
            new Parameter("streak", streak));
        SetFirebaseUserProperty("max_level", level.ToString());
    }

    /// <summary>
    /// The one event for a lost attempt: the player restarted the level (from the jam card, the settings or "Are you
    /// sure?"). Firebase "level_fail" with reason:
    ///   restart_stuck  restarted after the out-of-moves card ("level_stuck");
    ///   restart_lost   restarted on a board that could no longer be won, moves still left ("level_lost");
    ///   restart        restarted while the board could still be won.
    /// The other level events mark moments inside an attempt, not its end: "level_stuck" (no moves left, the jam
    /// card opened) and "level_lost" (the board became unwinnable). An attempt ends in "level_complete" or
    /// "level_fail", or in neither when the player leaves the game.
    /// </summary>
    public void LevelFail(int level, string reason, float seconds, int attempt)
    {
        ProgressionEventFail(level);
        GameAnalytics.NewDesignEvent("Level:Fail:" + reason + ":" + UserLevelString + level, seconds);
        LogFirebase("level_fail",
            new Parameter("level", level),
            new Parameter("reason", reason),
            new Parameter("seconds", (double)seconds),
            new Parameter("attempt", attempt));
    }

    public void LevelStuck(int level, float seconds)
    {
        GameAnalytics.NewDesignEvent("Level:Stuck:" + UserLevelString + level, seconds);
        LogFirebase("level_stuck", new Parameter("level", level), new Parameter("seconds", (double)seconds));
    }

    /// <summary>The board became impossible to win while moves were left; the game showed the early warning (or the
    /// rescue card, see "rescue_offer"). Not a lost level: the attempt goes on and can still be won with Undo, Rewind
    /// or an Extra Ramp. Once per dead end (again only after the board was winnable again in between).
    /// GameAnalytics: "Level:Lost:&lt;level&gt;" (value = seconds). Firebase: "level_lost" with level, seconds, moves.</summary>
    public void LevelLost(int level, float seconds, int moves)
    {
        GameAnalytics.NewDesignEvent("Level:Lost:" + UserLevelString + level, seconds);
        LogFirebase("level_lost", new Parameter("level", level), new Parameter("seconds", (double)seconds), new Parameter("moves", moves));
    }

    /// <summary>The No Internet / Ads Blocked card. Firebase "internet_popup":
    /// action: "shown"; "restored" (back online, the game went on); "quit" (pressed Quit, the app closed);
    ///         "left" (sent the app to the background or closed it with the card up; a later "restored" means the
    ///         player came back, e.g. after turning Wi-Fi on). Ads Blocked uses "adblock_shown" and so on.
    /// reason: why the check failed: no_network, dns_error, timeout, no_connection, captive_portal, ads_blocked
    ///         (see RunwaySort.ConnectionCheck); empty for "restored".
    /// seconds: how long the card had been up ("restored", "quit", "left").
    /// Sent while offline, Firebase keeps it on the device and uploads it once the internet is back.</summary>
    public void InternetPopup(string action, int level, float seconds, string reason)
    {
        GameAnalytics.NewDesignEvent("Internet:Popup:" + action, level);
        LogFirebase("internet_popup", new Parameter("action", action), new Parameter("level", level),
            new Parameter("seconds", (double)seconds), new Parameter("reason", reason ?? ""));
    }

    /// <summary>The lost-board rescue card (an extra ramp would make the board winnable again). Firebase
    /// "rescue_offer": action "shown", "ramp" (took the ramp), "undo" (took Undo instead) or "declined" (closed it);
    /// with_ad 1 when the ramp costs a rewarded video. The video itself is "rewarded_ad" with placement "rescue_ramp".</summary>
    public void RescueOffer(string action, int level, bool withAd)
    {
        GameAnalytics.NewDesignEvent("Rescue:" + action, level);
        LogFirebase("rescue_offer", new Parameter("action", action), new Parameter("level", level), new Parameter("with_ad", withAd ? 1 : 0));
    }

    public void BoosterUsed(string booster, int level, bool paidWithCoins)
    {
        GameAnalytics.NewDesignEvent("Booster:" + booster + ":" + (paidWithCoins ? "Coins" : "Stock"), level);
        LogFirebase("booster_used",
            new Parameter("booster", booster),
            new Parameter("level", level),
            new Parameter("paid_with_coins", paidWithCoins ? 1 : 0));
    }

    public void ScreenOpened(string screen, int level)
    {
        GameAnalytics.NewDesignEvent("Screen:" + screen, level);
        LogFirebase("screen_open", new Parameter("screen", screen), new Parameter("level", level));
    }

    /// <summary>A rewarded video request ended: Rewarded, Cancelled or Unavailable.</summary>
    public void RewardedAd(string placement, string result, int level)
    {
        GameAnalytics.NewDesignEvent("Ads:Rewarded:" + placement + ":" + result, level);
        LogFirebase("rewarded_ad",
            new Parameter("placement", placement),
            new Parameter("result", result),
            new Parameter("level", level));
    }

    public void TutorialComplete(int level)
    {
        GameAnalytics.NewDesignEvent("Tutorial:Complete:" + UserLevelString + level);
        LogFirebase("tutorial_complete", new Parameter("level", level));
    }

    #endregion

    #region Firebase Analytics

    private void FirebaseAnalyticsEvent(LevelState state, int levelNo)
    {
        var payload = new Dictionary<string, string>
        {
            { state.ToString(), levelNo.ToString() }
        };
        
        SendToFirebase(payload);
    }

    private void SendToFirebase(Dictionary<string, string> payload)
    {
        var firebaseParameters = new List<Parameter>(payload.Count);
        foreach (var pair in payload)
        {
            firebaseParameters.Add(new Parameter(pair.Key, pair.Value ?? string.Empty));
        }
        LogFirebase(LevelAnalysisString, firebaseParameters.ToArray());
    }

    // Firebase must finish its async dependency check (FinzAnalysisManager) before events are logged; anything
    // sent earlier (the launch event, the first level start) waits here and goes out as soon as it is ready.
    private readonly List<KeyValuePair<string, Parameter[]>> _firebaseQueue = new List<KeyValuePair<string, Parameter[]>>();

    private static bool FirebaseReady
    {
        get { return FinzAnalysisManager.Instance != null && FinzAnalysisManager.Instance.sendAnalytics; }
    }

    /// <summary>Logs a Firebase event now, or as soon as Firebase is initialised.</summary>
    public void LogFirebase(string eventName, params Parameter[] parameters)
    {
        if (!FirebaseReady)
        {
            if (_firebaseQueue.Count < 100) _firebaseQueue.Add(new KeyValuePair<string, Parameter[]>(eventName, parameters));
            return;
        }
        try
        {
            FirebaseAnalytics.LogEvent(eventName, parameters);
        }
        catch (System.Exception e)
        {
            ShowLogs("Firebase event " + eventName + " not sent: " + e.Message);
        }
    }

    private void Update()
    {
        if (_pendingUserProperties.Count > 0 && FirebaseReady)
        {
            var properties = new List<KeyValuePair<string, string>>(_pendingUserProperties);
            _pendingUserProperties.Clear();
            foreach (var p in properties) SetFirebaseUserProperty(p.Key, p.Value);
        }
        if (_firebaseQueue.Count == 0 || !FirebaseReady) return;
        var pending = _firebaseQueue.ToArray();
        _firebaseQueue.Clear();
        foreach (var e in pending) LogFirebase(e.Key, e.Value);
    }

    private readonly Dictionary<string, string> _pendingUserProperties = new Dictionary<string, string>();

    private void SetFirebaseUserProperty(string name, string value)
    {
        if (!FirebaseReady)
        {
            _pendingUserProperties[name] = value; // set once Firebase is ready (see Update)
            return;
        }
        try { FirebaseAnalytics.SetUserProperty(name, value); }
        catch (System.Exception e) { ShowLogs("Firebase user property " + name + " not set: " + e.Message); }
    }

    #endregion
}