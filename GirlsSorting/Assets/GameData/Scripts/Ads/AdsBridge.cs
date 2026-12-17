using RunwaySort;
using UnityEngine;

/// <summary>
/// Connects the game to the ads kit (AdController, in the AdsInitializer prefab):
/// - at launch: starts the ad SDKs and decides whether the banner strip is kept (no strip after "No Ads");
/// - once MAX is initialised: shows the bottom banner (the game keeps its UI above it, see BannerSpace);
/// - interstitials, on "Next show" after a won level: the first once level <see cref="firstInterstitialLevel"/> is
///   finished, then after every <see cref="levelsBetweenInterstitials"/> finished levels. An ad only counts once MAX
///   reports it displayed; if it could not show (not loaded, the kit's own time gap, display failed) it stays due and
///   is tried again after the very next level. The count is saved, so it survives the player leaving and returning;
///   restarts do not count, only finished levels;
/// - rewarded videos: plugs RunwaySort.RewardedAds into the kit (hint / extra ramp when out of stock and coins):
///   it calls the kit's ShowAd(REWARDED) and the reward comes only from the kit's own callbacks, gaveReward (watched:
///   reward), cancelRewardedAd (closed early) and noRewardedVideo (nothing to show). No timers of our own.
///   When nothing at all can show, the reward is given free up to <see cref="freeRewardsPerDay"/> times a day (FreeNoAd);
/// - while a full-screen ad plays: the game's sound is paused (when the kit reports it);
/// - Remote Config 'girls_cast' ("new" / "old") is handed to RunwaySort.GirlCast, which fixes the girls on the first launch;
/// - the launch App Open ad may only show during the splash window: when it closes, the launch ad is switched off;
/// - Remote Config 'internet_check_first_level' and 'internet_check_every' (default 5 and 5, see RunwaySort.InternetGate):
///   the level whose win brings the first No Internet checkpoint after install, then the gap between later ones;
/// - Remote Config 'internet_recheck_seconds' (default 60, 0 = off): after the first checkpoint, the internet is checked
///   again every this many seconds and the No Internet card shows at once when it is gone;
/// - Remote Config 'adblock_check_enabled' (default false) turns on the Ads Blocked card at the internet checkpoints,
///   never for players who bought No Ads;
/// - when the No Internet or Ads Blocked card closes, the ads that are not loaded are requested at once.
/// Lives in the Splash scene and is kept across scenes.
/// </summary>
public class AdsBridge : MonoBehaviour
{
    [Tooltip("The first interstitial comes after this level is finished.")]
    [SerializeField] private int firstInterstitialLevel = 10;
    [Tooltip("After that, one interstitial every this many finished levels (counted from the last ad that actually showed).")]
    [SerializeField] private int levelsBetweenInterstitials = 5;
    [Tooltip("When no ad at all can be shown (no internet or no fill), the hint / extra ramp is given free this many times per day (shared). Firebase Remote Config key 'free_rewards_per_day' overrides it.")]
    [SerializeField] private int freeRewardsPerDay = 3;

    private const string FreeRewardsRemoteKey = "free_rewards_per_day";
    private const string FreeRewardDayKey = "runwaysort.ads.freeRewardDay";
    private const string FreeRewardCountKey = "runwaysort.ads.freeRewardCount";

    private System.Action<RunwaySort.RewardedResult> _rewardedDone;

    private const string FirstShownKey = "runwaysort.ads.firstInterstitialShown";
    private const string LevelsSinceKey = "runwaysort.ads.levelsSinceInterstitial";
    [SerializeField] private AdController.BannerAdTypes bannerType = AdController.BannerAdTypes.BANNER;

    private static AdsBridge _instance;
    private bool _started;
    private bool _awaitingInterstitial;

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
        GameEvents.LaunchWindowClosed += OnLaunchWindowClosed;
        GameEvents.NextShowPressed += OnNextShow;
        GameEvents.InternetPopup += OnInternetPopup;
#if USE_FIREBASE && USE_REMOTE_CONFIG
        AdController.onFirebaseRemoteConfigSuccess += OnRemoteConfig;
#endif
        AdController.maxSdkInitializationAddition += OnAdsReady;
        MaxSdkCallbacks.Interstitial.OnAdDisplayedEvent += OnInterstitialDisplayed;
        MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent += OnInterstitialDisplayFailed;
        AdController.updateGameSoundMethod += OnGameSound;
        AdController.gaveRewardMethod += OnRewardGiven;
        AdController.cancelRewardedAdMethod += OnRewardCancelled;
        AdController.noRewardedVideoMethod += OnNoRewardedVideo;
        RewardedAds.Provider = ShowRewarded;
        InternetGate.EnabledProvider = InternetCheckEnabled;
        InternetGate.AdsCheckProvider = AdsCheckEnabled;
        InternetGate.FirstLevelProvider = InternetCheckFirstLevel;
        InternetGate.EveryProvider = InternetCheckEvery;
        InternetGate.RecheckSecondsProvider = InternetRecheckSeconds;
    }

    private void OnDisable()
    {
        GameEvents.GameLaunched -= OnGameLaunched;
        GameEvents.LaunchWindowClosed -= OnLaunchWindowClosed;
        GameEvents.NextShowPressed -= OnNextShow;
        GameEvents.InternetPopup -= OnInternetPopup;
#if USE_FIREBASE && USE_REMOTE_CONFIG
        AdController.onFirebaseRemoteConfigSuccess -= OnRemoteConfig;
#endif
        AdController.maxSdkInitializationAddition -= OnAdsReady;
        MaxSdkCallbacks.Interstitial.OnAdDisplayedEvent -= OnInterstitialDisplayed;
        MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent -= OnInterstitialDisplayFailed;
        AdController.updateGameSoundMethod -= OnGameSound;
        AdController.gaveRewardMethod -= OnRewardGiven;
        AdController.cancelRewardedAdMethod -= OnRewardCancelled;
        AdController.noRewardedVideoMethod -= OnNoRewardedVideo;
        if (RewardedAds.Provider == (System.Action<string, System.Action<RewardedResult>>)ShowRewarded) RewardedAds.Provider = null;
        InternetGate.EnabledProvider = null;
        InternetGate.AdsCheckProvider = null;
        InternetGate.FirstLevelProvider = null;
        InternetGate.EveryProvider = null;
        InternetGate.RecheckSecondsProvider = null;
    }

    private void OnGameLaunched(bool firstLaunch, int savedLevel)
    {
        BannerSpace.Reserved = AdConstants.shouldDisplayAds();
        if (_started || AdController.instance == null) return;
        _started = true;
        AdController.instance.StartAdController();
    }

    private void OnAdsReady()
    {
        BannerSpace.Reserved = AdConstants.shouldDisplayAds();
        if (BannerSpace.Reserved && AdController.instance != null) AdController.instance.ShowBannerAd(bannerType);
    }

    /// <summary>
    /// The No Internet / Ads Blocked card closed because ads can be reached again: load whatever is missing now
    /// rather than when the ads kit's own retry timers come round.
    /// </summary>
    private void OnInternetPopup(string action, int level, float seconds, string reason)
    {
        if (action != "restored" && action != "adblock_restored") return;
        if (AdController.instance != null) AdController.instance.ReloadMissingAds();
#if USE_ADMOB_OPEN_AD_8_5
        if (AppOpenAdManager.Instance != null) AppOpenAdManager.Instance.LoadIfMissing();
#endif
        Log("connection back (" + action + "): missing ads requested");
    }

    /// <summary>The splash window is over: an App Open that has not shown by now does not show for this launch.</summary>
    private void OnLaunchWindowClosed()
    {
        if (FinzAdmobOpenAds.AppOpenAdLauncher.Instance != null && FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen)
        {
            FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen = false;
            Log("launch window closed: launch App Open switched off");
        }
#if USE_ADMOB_OPEN_AD_8_5
        AppOpenAdManager.Instance.showFirstOpen = false;
#endif
    }

#if USE_FIREBASE && USE_REMOTE_CONFIG
    private void OnRemoteConfig(System.Collections.Generic.IDictionary<string, Firebase.RemoteConfig.ConfigValue> values)
    {
        try
        {
            Firebase.RemoteConfig.ConfigValue v;
            if (values == null || !values.TryGetValue(GirlCast.RemoteKey, out v))
                v = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue(GirlCast.RemoteKey);
            if (v.Source != Firebase.RemoteConfig.ValueSource.StaticValue)
            {
                GirlCast.ReportRemote(v.StringValue);
                Log("remote " + GirlCast.RemoteKey + " = " + v.StringValue);
            }
        }
        catch (System.Exception) { } // missing or unreadable: the default girls
    }
#endif

    private void OnNextShow(int nextLevel)
    {
        _awaitingInterstitial = false;
        int finished = nextLevel - 1; // the level just won
        int since = PlayerPrefs.GetInt(LevelsSinceKey, 0) + 1;
        PlayerPrefs.SetInt(LevelsSinceKey, since);
        PlayerPrefs.Save();

        bool firstShown = PlayerPrefs.GetInt(FirstShownKey, 0) == 1;
        bool due = firstShown ? since >= levelsBetweenInterstitials : finished >= firstInterstitialLevel;
        Log("level " + finished + " finished, " + since + " since last ad, first shown " + firstShown + " -> " + (due ? "DUE" : "not due"));
        if (!due) return;

        if (AdController.instance == null || !AdConstants.shouldDisplayAds())
        {
            Log("no ad controller or ads disabled, stays due");
            return;
        }
        _awaitingInterstitial = true;
        AdController.instance.ShowAd(AdController.AdType.INTERSTITIAL);
        // If MAX never reports it displayed (not loaded, kit time gap), nothing is recorded: it is due again next level.
    }

    private void OnInterstitialDisplayed(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        if (!_awaitingInterstitial) return; // an interstitial shown by someone else does not reset our count
        _awaitingInterstitial = false;
        PlayerPrefs.SetInt(FirstShownKey, 1);
        PlayerPrefs.SetInt(LevelsSinceKey, 0);
        PlayerPrefs.Save();
        Log("interstitial shown, next one in " + levelsBetweenInterstitials + " levels");
    }

    private void OnInterstitialDisplayFailed(string adUnitId, MaxSdkBase.ErrorInfo errorInfo, MaxSdkBase.AdInfo adInfo)
    {
        if (!_awaitingInterstitial) return;
        _awaitingInterstitial = false;
        Log("interstitial failed to display (" + errorInfo.Code + "), retry after the next level");
    }

    private static void Log(string message)
    {
#if UNITY_EDITOR
        Debug.Log("[Ads] " + message);
#endif
    }

    // ------------------------------------------------------------------ rewarded

    private void ShowRewarded(string placement, System.Action<RewardedResult> done)
    {
        if (AdController.instance == null)
        {
            done(NoAdResult());
            return;
        }
        // The one case where the kit would never answer: no rewarded video ready, so it falls back to an
        // interstitial, but interstitials are off (No Ads bought) and ShowAd(INTERSTITIAL) returns silently.
        if (!AdController.instance.IsRewardedAdAvailable() && !AdConstants.shouldDisplayAds())
        {
            done(NoAdResult());
            return;
        }
        _rewardedDone = done;
        Log("rewarded requested for " + placement);
        AdController.instance.ShowAd(AdController.AdType.REWARDED);
    }

    private void OnRewardGiven() { AnswerRewarded(RewardedResult.Rewarded); }
    private void OnRewardCancelled() { AnswerRewarded(RewardedResult.Cancelled); }
    // Neither a rewarded video nor the interstitial stand-in could show.
    private void OnNoRewardedVideo()
    {
        if (_rewardedDone == null) return; // not our request: don't spend a free use
        AnswerRewarded(NoAdResult());
    }

    /// <summary>No ad could show: FreeNoAd while today's free uses last, otherwise Unavailable.</summary>
    private RewardedResult NoAdResult()
    {
        string today = System.DateTime.Now.ToString("yyyyMMdd");
        if (PlayerPrefs.GetString(FreeRewardDayKey, "") != today)
        {
            PlayerPrefs.SetString(FreeRewardDayKey, today);
            PlayerPrefs.SetInt(FreeRewardCountKey, 0);
        }
        int used = PlayerPrefs.GetInt(FreeRewardCountKey, 0);
        int limit = FreeRewardsPerDay();
        if (used >= limit)
        {
            Log("no ad, free uses spent (" + used + "/" + limit + ")");
            return RewardedResult.Unavailable;
        }
        PlayerPrefs.SetInt(FreeRewardCountKey, used + 1);
        PlayerPrefs.Save();
        Log("no ad, given free (" + (used + 1) + "/" + limit + ")");
        return RewardedResult.FreeNoAd;
    }

    /// <summary>Remote Config "internet_check_enabled" (default true). Firebase keeps the last fetched value on the
    /// device, so a value set remotely still applies when the player is offline.</summary>
    private static bool InternetCheckEnabled()
    {
#if USE_FIREBASE && USE_REMOTE_CONFIG
        try
        {
            var value = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue("internet_check_enabled");
            if (value.Source != Firebase.RemoteConfig.ValueSource.StaticValue) return value.BooleanValue;
        }
        catch (System.Exception) { } // Firebase not ready or bad value: keep the check on
#endif
        return true;
    }

    /// <summary>Remote Config "internet_check_first_level": the level whose win brings the first internet checkpoint
    /// after install. Null when not set remotely (the game's default, 5, applies).</summary>
    private static int? InternetCheckFirstLevel() { return RemoteInt("internet_check_first_level"); }

    /// <summary>Remote Config "internet_check_every": won levels between later internet checkpoints. Null when not
    /// set remotely (the game's default, 5, applies).</summary>
    private static int? InternetCheckEvery() { return RemoteInt("internet_check_every"); }

    /// <summary>Remote Config "internet_recheck_seconds": seconds between the timed internet checks after the first
    /// checkpoint (0 = off). Null when not set remotely (the game's default, 60, applies).</summary>
    private static int? InternetRecheckSeconds() { return RemoteInt("internet_recheck_seconds"); }

    /// <summary>A whole number from Remote Config, or null when it was never fetched, is not set or is not a number.</summary>
    private static int? RemoteInt(string key)
    {
#if USE_FIREBASE && USE_REMOTE_CONFIG
        try
        {
            var value = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue(key);
            if (value.Source != Firebase.RemoteConfig.ValueSource.StaticValue)
            {
                long number;
                if (long.TryParse(value.StringValue.Trim(), out number)) return (int)System.Math.Min(System.Math.Max(number, 0L), 100000L);
            }
        }
        catch (System.Exception) { } // Firebase not ready: the default
#endif
        return null;
    }

    /// <summary>Remote Config "adblock_check_enabled" (default false), and never after No Ads was bought.</summary>
    private static bool AdsCheckEnabled()
    {
        if (!AdConstants.shouldDisplayAds()) return false;
#if USE_FIREBASE && USE_REMOTE_CONFIG
        try
        {
            var value = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue("adblock_check_enabled");
            if (value.Source != Firebase.RemoteConfig.ValueSource.StaticValue) return value.BooleanValue;
        }
        catch (System.Exception) { } // Firebase not ready or bad value: keep the check off
#endif
        return false;
    }

    private int FreeRewardsPerDay()
    {
#if USE_FIREBASE && USE_REMOTE_CONFIG
        try
        {
            var value = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue(FreeRewardsRemoteKey);
            if (value.Source != Firebase.RemoteConfig.ValueSource.StaticValue) return Mathf.Max(0, (int)value.LongValue);
        }
        catch (System.Exception) { } // Firebase not ready or bad value: use the inspector value
#endif
        return freeRewardsPerDay;
    }

    private void AnswerRewarded(RewardedResult result)
    {
        if (_rewardedDone == null) return;
        var done = _rewardedDone;
        _rewardedDone = null;
        Log("rewarded -> " + result);
        done(result);
    }

    private void OnGameSound(bool on)
    {
        AudioListener.pause = !on;
    }
}
