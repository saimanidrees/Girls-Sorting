using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
#if USE_MAX && UNITY_EDITOR
using AppLovinMax.Scripts.IntegrationManager.Editor;
#endif

#if USE_FIREBASE
using Firebase;
#endif
#if USE_FIREBASE && USE_REMOTE_CONFIG
using Firebase.RemoteConfig;
#endif

using UnityEngine;

public class AdController : MonoBehaviour
{
    #region Variables
    public enum BannerAdTypes
    {
        BANNER, ADAPTIVE, MREC_BANNER, BANNER_ADMOB, MREC_ADMOB, ADAPTIVE_ADMOB
    }

    public enum AdType
    {
        STATIC, INTERSTITIAL, REWARDED, REWARDED_INTERSTITIAL, NO_AD, OPEN_AD, OPEN_AD_MAX, INTERSTITIAL_LIMITED,INTERSTITIAL_ADMOB, REWARDED_INTERSTITIAL_ADMOB, STATIC_ADMOB, REWARD_ADMOB
    }

#if USE_MAX
    [Header("Banner")]
    public bool isSmartBanner;
   public bool isAdaptiveBanner = false;
   public bool showBannerOnIntialization = false;
    public bool shouldHaveBannerBg = false;
   public MaxSdkBase.BannerPosition bannerPosition;

   [Header("MREC")]
    public MaxSdkBase.AdViewPosition NativeBannerPos;


    [Header("INTERSTITIAL")]
     public bool AdmobInterstitialBackFillToInter = false;
#if THREE_TIER_INTER
    [ReadOnly]  public int currentInterstitialTier = 0;
     private string currentInterId = "";
#endif
    
    [Header("REWARD")]
    public bool shouldResetIntersititialTimeOnReward = false;
    public bool MaxInterstitialBackFill = false;
     public bool AdmobRewardedBackFillToReward = false;
     public bool AdmobInterstitialBackFillToReward = false;
  public bool loadAndShowRewardSystem = false;
    
#endif
    [Header("OTHER")]
   public bool callAdmobOnly = false;

 public bool dontDestroyOnLoad = true;
 [Header("INDICATORS")]
 [ReadOnly]   public bool isSdkInitialized = false;
 [ReadOnly]  private int bannerRetryAttempt;
 [ReadOnly]  public int mRecRetryAttempt;
 [ReadOnly]public int interstitialRetryAttempt;
    private int rewardedRetryAttempt;

    private int staticAdCount = 0;

    private DateTime currentTime_banner; // current banner ad time for show ads delay
    public DateTime currentTime_Interstitial; // current interstitial ad time for show ads delay
    private DateTime currentTime_Rewarded; // current rewarded ad time for show ads delay
    private DateTime currentTime_AppOpenAd; // current static ad time for show ads delay

    private bool isBannerAdShowing = false;
    private bool isBannerLoaded = false;          // the last banner load (or refresh) succeeded
    private bool isMRECBannerAdShowing = false;

    private bool isBannerAdisbeingLoaded;
    private bool isMRECBannerAdisbeingLoaded;
    private bool isInterstitialAdisbeingLoaded;
    private bool isRewardedAdisbeingLoaded;
    private bool isAppOpenAdisbeingLoaded;
    private float interstitialLoadTimer = 0f;
    private float rewardedLoadTimer = 0f;
    private const float TIMEOUT_SECONDS = 120f;
    private bool noInternetReported = false;      // "no_internet" is sent once per offline streak
    private const float OFFLINE_RECHECK_SECONDS = 30f;
    private bool hasInternet = true;              // result of the last real internet check (assume online until checked)
    private string lastOfflineReason = "";        // why the last check failed (RunwaySort.ConnectionCheck), for "no_internet"
    private Coroutine internetCheckRoutine;
    private float lastInternetCheckTime = -999f;
    private const float INTERNET_CHECK_SECONDS = 30f;
    private const string INTERNET_CHECK_URL = "https://clients3.google.com/generate_204"; // answers 204 only when the internet really works

    public static AdController instance;
    // Property to access the instance
    public static AdController Instance
    {
        get
        {
            if (instance == null)
            {
                Debug.LogError("AdController instance is null. Make sure the instance is initialized before accessing it.");
            }

            return instance;
        }
    }

    //========================= BANNER AD CALLBACKS =========================//
    // On Banner failed to Load
    public delegate void bannerLoadingFailed();
    public static event bannerLoadingFailed bannerLoadingFailedMethod;
    // On Banner showing
    public delegate void bannerLoadingSuccessful();
    public static event bannerLoadingSuccessful bannerLoadingSuccessfulMethod;

    //========================= NATIVE BANNER AD CALLBACKS =========================//
    // On Native Banner failed to Load
    public delegate void nativeBannerLoadingFailed();
    public static event nativeBannerLoadingFailed nativeBannerLoadingFailedMethod;
    // On Native Banner showing
    public delegate void nativeBannerShow();
    public static event nativeBannerShow nativeBannerShowMethod;

    //========================= Initilization Addition CALLBACKS =========================//

    public delegate void maxSDKInitializationAddition();
    public static event maxSDKInitializationAddition maxSdkInitializationAddition;

    //========================= REWARDED CALLBACKS =========================//

    public delegate void rewardedVideoWatched();
    public static event rewardedVideoWatched gaveRewardMethod;

    //========================= REVIEW DIALOG CALLBACKS =========================//
    // On Gave rewarded Ad
    public delegate void reviewDialog();
    public static event reviewDialog reviewDialogMethod;
    // On No rewarded Ad
    public delegate void NoRewardedAd();
    public static event NoRewardedAd noRewardedVideoMethod;
    // On rewarded Cancle
    public delegate void cancelRewardedAd();
    public static event cancelRewardedAd cancelRewardedAdMethod;
    // On rewarded Ad Load
    public delegate void rewardedAdLoad();
    public static event rewardedAdLoad rewardedAdLoadMethod;
    // On rewarded Ad Load Failed
    public delegate void rewardedAdLoadFailed();
    public static event rewardedAdLoadFailed rewardedAdLoadFailedMethod;
    // On rewarded Ad Show 
    public delegate void rewardedAdShowing();
    public static event rewardedAdShowing rewardedAdShowingMethod;
    // On rewarded Ad Show Failed
    public delegate void rewardedAdShowingFailed();
    public static event rewardedAdShowingFailed rewardedAdShowingFailedMethod;

    //========================= FIREBASE REMOTE CONFIG CALLBACKS =========================//
#if USE_FIREBASE && USE_REMOTE_CONFIG
    public delegate void FirebaseRemoteConfig(IDictionary<string, ConfigValue> keyValues);
    public static event FirebaseRemoteConfig onFirebaseRemoteConfigSuccess;
#endif

    //========================= GAME SOUND CALLBACKS =========================//
    public delegate void SoundDelegate(bool soundStatus);
    public static event SoundDelegate updateGameSoundMethod;

    //========================= IN APP REVIEW MANAGER =========================//
    [HideInInspector]
    public InappReviewManager iapInstance;




    #endregion

    private void OnValidate()
    {
        LoadAdapters();
    }

    
    [ReadOnly]  public List<string> adaptersUsed = new List<string>();
    public void LoadAdapters()
    {
#if UNITY_EDITOR && USE_MAX
        AppLovinEditorCoroutine.StartCoroutine(AppLovinIntegrationManager.Instance.LoadPluginData(data =>
        {
            if (data == null) return;
            adaptersUsed.Clear();
            for (int i = 0; i < data.MediatedNetworks.Length; i++)
            {
                var dependencyFilePath = MaxSdkUtils.GetAssetPathForExportPath(data.MediatedNetworks[i].DependenciesFilePath);
                if (File.Exists(dependencyFilePath))
                {
                    adaptersUsed.Add(data.MediatedNetworks[i].DisplayName);

                }
            }
        }));
#endif
    }

    public void Awake()
    {

        // Ensure that only one instance of the singleton class exists
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return; // a duplicate must not go on to set consent or count another game session
        }
        else
        {
            instance = this;
            if (dontDestroyOnLoad)
                DontDestroyOnLoad(this);
        }

#if USE_MAX 
        MaxSdk.SetHasUserConsent(true);
        MaxSdk.SetDoNotSell(false);
#endif
#if UNITY_IOS && USE_FB_ADAPTER && !UNITY_EDITOR

        AudienceNetwork.AdSettings.SetAdvertiserTrackingEnabled(true);   // Give True or false in value here for authorization
#endif




        AdConstants.CountGameSession();
    }
    public void StartAdController()
    {
        
        
        Debug.Log("------ Start Ad Controller ----");// Validation Call Donot remove it
        Screen.sleepTimeout = SleepTimeout.NeverSleep;

        iapInstance = GetComponent<InappReviewManager>(); // Gettings in app review manager
        if (iapInstance == null)
            iapInstance = gameObject.AddComponent<InappReviewManager>();
        if (GetComponent<DeviceSettingsManager>())
        {
            GetComponent<DeviceSettingsManager>().ApplyDeviceSettings(); // Applying remote settings
        }
#if USE_MAX
        MaxSdkCallbacks.OnSdkInitializedEvent += sdkConfiguration =>
        {
            // AppLovin SDK is initialized, configure and start loading ads.
            isSdkInitialized = true;
            Debug.Log("MAX SDK Initialized");
            TryShowMaxDebugger(); // only when Remote Config 'max_debugger' is true

#if USE_MAX && USE_MAX_OPENADS
            if (FinzAdmobOpenAds.AppOpenAdLauncher.Instance && FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen)
            {
                InitializeAppOpenAds();
            }
#endif
            InitializeBannerAds();
            InitializeMRecAds();
            InitializeInterstitialAds();

            InitializeRewardedAds();

#if USE_MAX && USE_MAX_OPENADS
            if (FinzAdmobOpenAds.AppOpenAdLauncher.Instance == null||!(FinzAdmobOpenAds.AppOpenAdLauncher.Instance && FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen))
            {
                InitializeAppOpenAds();
            }
#endif
            if (maxSdkInitializationAddition != null)
            {
                maxSdkInitializationAddition.Invoke();
            }
            // MaxSdk.ShowMediationDebugger();
        };

        MaxSdk.SetSdkKey(AdsIds.SDKKey());
        MaxSdk.InitializeSdk();
#endif


    }

    #region Calling Methods



    #region New Plugin Methods

    public void ShowBannerAd(BannerAdTypes type, bool IsFirstCall = false)
    {
        if (AdConstants.shouldDisplayAds() == false)
            return;

        switch (type)
        {
            case BannerAdTypes.BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance) {
                        AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowBanner();
                }
                break;

            case BannerAdTypes.ADAPTIVE:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowBanner();
                }
                break;
            case BannerAdTypes.BANNER_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;
            case BannerAdTypes.ADAPTIVE_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;

            case BannerAdTypes.MREC_BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_MREC_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.MREC_ADMOB);
                    }
#endif
                }
                else
                {

                    ShowMRec();
                }

                break;

            case BannerAdTypes.MREC_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.ShowBannerAd(BannerAdTypes.MREC_ADMOB);
                }
                break;
        }
    }

    public void DestroyBannerAd(BannerAdTypes type)
    {
        switch (type)
        {
            case BannerAdTypes.BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {

                    HideBanner();
                }
                break;

            case BannerAdTypes.ADAPTIVE:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {
                    HideBanner();
                }
                break;

            case BannerAdTypes.BANNER_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;
            case BannerAdTypes.ADAPTIVE_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;

            case BannerAdTypes.MREC_BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_MREC_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.MREC_ADMOB);
                    }
#endif
                }
                else
                {
                    HideMRec();
                }
                break;
            case BannerAdTypes.MREC_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.DestroyBannerAd(BannerAdTypes.MREC_ADMOB);
                }
                break;
        }
    }

    public void HideBannerAd(BannerAdTypes type)
    {

        switch (type)
        {
            case BannerAdTypes.BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.HideBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {
                    HideBanner();
                }
                break;

            case BannerAdTypes.ADAPTIVE:
                if (callAdmobOnly)
                {
#if USE_ADMOB_SIMPLE_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.HideBannerAd(BannerAdTypes.BANNER_ADMOB);
                    }
#endif
                }
                else
                {
                    HideBanner();
                }
                break;
            case BannerAdTypes.BANNER_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.HideBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;
            case BannerAdTypes.ADAPTIVE_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.HideBannerAd(BannerAdTypes.BANNER_ADMOB);
                }
                break;

            case BannerAdTypes.MREC_BANNER:
                if (callAdmobOnly)
                {
#if USE_ADMOB_MREC_BANNER

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.HideBannerAd(BannerAdTypes.MREC_ADMOB);
                    }
#endif
                }
                else
                {
                    HideMRec();
                }
                break;
            case BannerAdTypes.MREC_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.HideBannerAd(BannerAdTypes.MREC_ADMOB);
                }
                break;
        }
    }

    public void LoadAd(AdType type)
    {
        switch (type)
        {
            case AdType.STATIC:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (callAdmobOnly)
                {
#if USE_ADMOB_STATIC_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.loadAd(AdType.STATIC_ADMOB);
                    }
#endif
                }
                else
                {
                    LoadInterstitial();
                }
                break;

            case AdType.INTERSTITIAL:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (callAdmobOnly)
                {
#if USE_ADMOB_INTERSITITIAL_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.loadAd(AdType.INTERSTITIAL_ADMOB);
                    }
#endif
                }
                else
                {
                    LoadInterstitial();
                }
                break;

            case AdType.REWARDED:
                if (callAdmobOnly)
                {
#if USE_ADMOB_REWARD_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.loadAd(AdType.REWARD_ADMOB);
                    }
#endif
                }
                else
                {
                    LoadRewardedAd();
                }
                break;

            case AdType.REWARDED_INTERSTITIAL:
                if (callAdmobOnly)
                {
#if USE_ADMOB_REWARD_INTERSITITIAL_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.loadAd(AdType.REWARDED_INTERSTITIAL_ADMOB);
                    }
#endif
                }
                else
                {
                    LoadRewardedAd();
                }
                break;
        }
    }

    public void ShowAd(AdType type)
    {


        switch (type)
        {
            case AdType.STATIC:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (callAdmobOnly)
                {
#if USE_ADMOB_STATIC_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.showAd(AdType.STATIC_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowInterstitial();
                }
                break;
            case AdType.STATIC_ADMOB:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.showAd(AdType.STATIC_ADMOB);
                }
                break;

            case AdType.INTERSTITIAL:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (callAdmobOnly)
                {
#if USE_ADMOB_INTERSITITIAL_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowInterstitial();
                }
                break;
            case AdType.INTERSTITIAL_ADMOB:
                if (AdConstants.shouldDisplayAds() == false)
                    return;
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB);
                }
                break;

            case AdType.REWARDED:
                Debug.Log("-------- Rewarded Ad Show Call Show ad function --------");
                if (callAdmobOnly)
                {
#if USE_ADMOB_REWARD_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.showAd(AdType.REWARD_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowRewardedAd();
                }
                break;

            case AdType.REWARDED_INTERSTITIAL:
                if (callAdmobOnly)
                {
#if USE_ADMOB_REWARD_INTERSITITIAL_AD

                    if (AdmobAdController.Instance)
                    {
                        AdmobAdController.Instance.showAd(AdType.REWARDED_INTERSTITIAL_ADMOB);
                    }
#endif
                }
                else
                {
                    ShowRewardedAd();
                }
                break;
            case AdType.REWARD_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.showAd(AdType.REWARD_ADMOB);
                }
                break;
            case AdType.REWARDED_INTERSTITIAL_ADMOB:
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.showAd(AdType.REWARDED_INTERSTITIAL_ADMOB);
                }
                break;
        }

    }

    #endregion



    #endregion
    #region Banner Ad Methods
#if USE_MAX

    private void InitializeBannerAds()
    {
        if (IsBannerAdReadyToLoad())
        {
            Debug.Log("-------- Initializing Banner ad --------");


            // Attach Callbacks
            MaxSdkCallbacks.Banner.OnAdLoadedEvent += OnBannerAdLoadedEvent;
            MaxSdkCallbacks.Banner.OnAdLoadFailedEvent += OnBannerAdFailedEvent;
            MaxSdkCallbacks.Banner.OnAdClickedEvent += OnBannerAdClickedEvent;
            MaxSdkCallbacks.Banner.OnAdRevenuePaidEvent += OnBannerAdRevenuePaidEvent;

            // Banners are automatically sized to 320x50 on phones and 728x90 on tablets.
            // You may use the utility method `MaxSdkUtils.isTablet()` to help with view sizing adjustments.
            if (isSmartBanner)
                MaxSdk.SetBannerWidth(AdsIds.BannerAdUnitId(), Screen.width);
            else
            {
                MaxSdk.SetBannerWidth(AdsIds.BannerAdUnitId(), 320);
            }



         
            MaxSdk.CreateBanner(AdsIds.BannerAdUnitId(), bannerPosition);
            if (isAdaptiveBanner)
            {
                MaxSdk.SetBannerExtraParameter(AdsIds.BannerAdUnitId(), "adaptive_banner", "true");
            }
            if (shouldHaveBannerBg)
            {
                MaxSdk.SetBannerBackgroundColor(AdsIds.BannerAdUnitId(), Color.black);
            }

            if (showBannerOnIntialization)
                ShowBanner();
        }
    }
    private void unregisterBannerEvents()
    {
        MaxSdkCallbacks.Banner.OnAdLoadedEvent -= OnBannerAdLoadedEvent;
        MaxSdkCallbacks.Banner.OnAdLoadFailedEvent -= OnBannerAdFailedEvent;
        MaxSdkCallbacks.Banner.OnAdClickedEvent -= OnBannerAdClickedEvent;
        MaxSdkCallbacks.Banner.OnAdRevenuePaidEvent -= OnBannerAdRevenuePaidEvent;
    }
#endif

    private void ShowBanner()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.BannerAdUnitId())) return; // no MAX banner ad unit configured

        //if (IsBannerAdAvailable())
        //{
        //    isBannerAdShowing = false;
        Debug.Log("-------- Showing Banner ad --------");
        isBannerAdisbeingLoaded = true;
        isBannerAdShowing = true;
        MaxSdk.ShowBanner(AdsIds.BannerAdUnitId());
        //}
#endif
    }

    private void LoadBanner()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.BannerAdUnitId())) return; // no MAX banner ad unit configured

        //if (IsBannerAdAvailable())
        //{
        // isBannerAdShowing = false;

        if (!isBannerAdisbeingLoaded)
        {
            Debug.Log("-------- Loading Banner ad --------");
            isBannerAdisbeingLoaded = true;
            MaxSdk.LoadBanner(AdsIds.BannerAdUnitId());
        }
        else {
            Debug.Log("-------- Load Banner ad call canceled Banner already in loading state --------");
        }
        //}
#endif
    }

    private void HideBanner()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.BannerAdUnitId())) return; // no MAX banner ad unit configured

        //if (IsBannerAdAvailable())
        //{
        showBannerOnIntialization = false;
        isBannerAdShowing = false;
        Debug.Log("-------- Hiding Banner ad --------");
        MaxSdk.HideBanner(AdsIds.BannerAdUnitId());
        //}
#endif
    }

    private void ToggleBannerVisibility(bool show)
    {

//#if USE_MAX
//        if (isBannerAdShowing)
//        {
//            if (show)
//            {
//                MaxSdk.ShowBanner(AdsIds.BannerAdUnitId());
//            }
//            else
//            {

//                MaxSdk.HideBanner(AdsIds.BannerAdUnitId());
//            }
//        }
//#endif
    }

    public bool IsBannerAdAvailable()
    {
#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.BannerAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showBannerAd && !isBannerAdisbeingLoaded && isSdkInitialized;
#else
        return false;

#endif
    }

    public bool IsBannerAdReadyToLoad()
    {
#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.BannerAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showBannerAd && isSdkInitialized;
#else
        return false;

#endif
    }

#if USE_MAX

    private void OnBannerAdLoadedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Banner ad is ready to be shown.
        // If you have already called MaxSdk.ShowBanner(BannerAdUnitId) it will automatically be shown on the next ad refresh.
        if (FinzAnalysisManager.Instance)
        {
            if (isAdaptiveBanner)
            {
                FinzAnalysisManager.Instance.AdAnalysis(BannerAdTypes.ADAPTIVE);
            }
            else
            {
                FinzAnalysisManager.Instance.AdAnalysis(BannerAdTypes.BANNER);
            }
        }
        Debug.Log("-------- Banner ad loaded --------");
        isBannerLoaded = true;
        isBannerAdisbeingLoaded = false;
        bannerRetryAttempt = 0;
        if (showBannerOnIntialization)
        {
            ShowBannerAd(BannerAdTypes.BANNER);
        }
        else if (!isBannerAdShowing) {
            HideBannerAd(BannerAdTypes.BANNER);
        }

        showBannerOnIntialization = false;
        BannerAdLoadingSuccessful();
    }

    private void OnBannerAdFailedEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo)
    {
        // Banner ad failed to load. MAX will automatically try loading a new ad internally.
        Debug.Log("-------- Banner ad failed to load with error code: " + errorInfo.Code + " --------");
        isBannerLoaded = false;
        isBannerAdisbeingLoaded = false;
     
        bannerRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, bannerRetryAttempt));
        Invoke("LoadBanner", (float)retryDelay);
        showBannerOnIntialization = false;
        BannerLoadingFailed();
    }

    private void OnBannerAdClickedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        Debug.Log("-------- Banner ad clicked --------");
        //  MaxSdk.StopBannerAutoRefresh(AdsIds.BannerAdUnitId());
    }

    private void OnBannerAdRevenuePaidEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Banner ad revenue paid. Use this callback to track user revenue.
        Debug.Log("-------- Banner ad revenue paid --------");

        // Ad revenue
        double revenue = adInfo.Revenue;

        // Miscellaneous data
        string countryCode = MaxSdk.GetSdkConfiguration().CountryCode; // "US" for the United States, etc - Note: Do not confuse this with currency code which is "USD" in most cases!
        string networkName = adInfo.NetworkName; // Display name of the network that showed the ad (e.g. "AdColony")
        string adUnitIdentifier = adInfo.AdUnitIdentifier; // The MAX Ad Unit ID
        string placement = adInfo.Placement; // The placement this ad's postbacks are tied to

        TrackAdRevenue("Banner", adInfo);
    }

#endif
    #endregion
    #region MREC Ad Methods
#if USE_MAX

    private void InitializeMRecAds()
    {

        if (string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId()))
        {
            return;
        }

        Debug.Log("-------- Initializing MRec Banner Ad  --------");

        // Attach Callbacks
        MaxSdkCallbacks.MRec.OnAdLoadedEvent += OnMRecAdLoadedEvent;
        MaxSdkCallbacks.MRec.OnAdLoadFailedEvent += OnMRecAdFailedEvent;
        MaxSdkCallbacks.MRec.OnAdClickedEvent += OnMRecAdClickedEvent;
        MaxSdkCallbacks.MRec.OnAdRevenuePaidEvent += OnMRecAdRevenuePaidEvent;

        // MRECs are automatically sized to 300x250.
        MaxSdk.CreateMRec(AdsIds.MRECBannerAdUnitId(), NativeBannerPos);

    }
    private void unregisterMRecEvents()
    {

        //MaxSdkCallbacks.MRec.OnAdLoadedEvent -= OnMRecAdLoadedEvent;
        //MaxSdkCallbacks.MRec.OnAdLoadFailedEvent -= OnMRecAdFailedEvent;
        //MaxSdkCallbacks.MRec.OnAdClickedEvent -= OnMRecAdClickedEvent;
        //MaxSdkCallbacks.MRec.OnAdRevenuePaidEvent -= OnMRecAdRevenuePaidEvent;
    }

#endif

    private void ShowMRec()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId()))
        {
            return;
        }

        isMRECBannerAdShowing = true;
        isMRECBannerAdisbeingLoaded = true;
        //Debug.LogError(1);
        Debug.Log("-------- Showing MRec Banner ad --------");
        MaxSdk.ShowMRec(AdsIds.MRECBannerAdUnitId());
#endif
    }

    private void LoadMRec()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId()))
        {
            return;
        }

        isMRECBannerAdShowing = false;
        isMRECBannerAdisbeingLoaded = true;
        //   Debug.LogError(1);
        MaxSdk.ShowMRec(AdsIds.MRECBannerAdUnitId());
#endif
    }

    private void HideMRec()
    {

#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId())) return; // no MAX MREC ad unit configured

        Debug.Log("-------- Hide Mrec Banner ad --------");
        isMRECBannerAdShowing = false;
        MaxSdk.HideMRec(AdsIds.MRECBannerAdUnitId());
#endif
    }


    private void ToggleMRecVisibility(bool show)
    {
//#if USE_MAX
//        if (isMRECBannerAdShowing)
//        {
//            if (show)
//            {
//                // Debug.LogError(1);
//                MaxSdk.ShowMRec(AdsIds.MRECBannerAdUnitId());
//            }
//            else
//            {
//                //  Debug.LogError(1);
//                MaxSdk.HideMRec(AdsIds.MRECBannerAdUnitId());
//            }
//        }
//#endif
    }

    public bool IsMRecBannerAdAvailable()
    {

#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showNativeBannerAd && !isMRECBannerAdisbeingLoaded && isSdkInitialized;
#else
        return false;

#endif
    }

    public bool IsMRecBannerAdReadToLoad()
    {

#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.MRECBannerAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showNativeBannerAd && isSdkInitialized;
#else
        return false;

#endif
    }

#if USE_MAX

    private void OnMRecAdLoadedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {

        // MRec ad is ready to be shown.
        // If you have already called MaxSdk.ShowMRec(MRecAdUnitId) it will automatically be shown on the next MRec refresh.
        if (FinzAnalysisManager.Instance)
            FinzAnalysisManager.Instance.AdAnalysis(BannerAdTypes.MREC_BANNER);
        Debug.Log("-------- MRec ad loaded --------");
        isMRECBannerAdisbeingLoaded = false;
       
        mRecRetryAttempt = 0;
        NativeBannerLoadSuccessful();
        if (!isMRECBannerAdShowing) {
            HideBannerAd(BannerAdTypes.MREC_BANNER);
        }
    }

    private void OnMRecAdFailedEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo)
    {

        // MRec ad failed to load. MAX will automatically try loading a new ad internally.
        Debug.Log("-------- MRec ad failed to load with error code: " + errorInfo.Code + " --------");
        isMRECBannerAdisbeingLoaded = false;
      
        mRecRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, mRecRetryAttempt));
        // Invoke("LoadMRec", (float)mRecRetryAttempt);
        NativeBannerLoadingFailed();
    }

    private void OnMRecAdClickedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        Debug.Log("-------- MRec ad clicked --------");
    }

    private void OnMRecAdRevenuePaidEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {

        // MRec ad revenue paid. Use this callback to track user revenue.
        Debug.Log("-------- MRec ad revenue paid --------");

        // Ad revenue
        double revenue = adInfo.Revenue;

        // Miscellaneous data
        string countryCode = MaxSdk.GetSdkConfiguration().CountryCode; // "US" for the United States, etc - Note: Do not confuse this with currency code which is "USD"!
        string networkName = adInfo.NetworkName; // Display name of the network that showed the ad (e.g. "AdColony")
        string adUnitIdentifier = adInfo.AdUnitIdentifier; // The MAX Ad Unit ID
        string placement = adInfo.Placement; // The placement this ad's postbacks are tied to

        TrackAdRevenue("Native", adInfo);
    }
#endif

    #endregion
    #region App Open Ads Max
#if USE_MAX && USE_MAX_OPENADS
    int appOpenRetryAttempt = 0;
    void reloadAppOpen()
    {
        if (string.IsNullOrEmpty(AdsIds.AppOpenAdUnitId_MAX())) return; // no MAX App Open ad unit configured

        MaxSdk.LoadAppOpenAd(AdsIds.AppOpenAdUnitId_MAX());

    }
    private void InitializeAppOpenAds()
    {
        if (IsAppOpenAdReadyToLoad())
        {
            Debug.Log("-------- Initializing App Open Ad --------");

            ResetAppOpenTime(); // resetting time
            // attach callbacks
            MaxSdkCallbacks.AppOpen.OnAdHiddenEvent += OnAppOpenDismissedEvent;
            MaxSdkCallbacks.AppOpen.OnAdLoadedEvent += OnAppOpenLoadedEvent;
            MaxSdkCallbacks.AppOpen.OnAdLoadFailedEvent += OnAppOpenLoadFailedEvent;
            MaxSdkCallbacks.AppOpen.OnAdDisplayFailedEvent += OnAppOpenDisplayFailedEvent;
            MaxSdkCallbacks.AppOpen.OnAdRevenuePaidEvent += OnAppOpenPaidEvent;
        }
        if (FinzAdmobOpenAds.AppOpenAdLauncher.Instance && FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen)
        {
            ShowAppLovinAppOpen();

        }

    }

     public void ShowAppLovinAppOpen()
    {
        if (string.IsNullOrEmpty(AdsIds.AppOpenAdUnitId_MAX())) return; // no MAX App Open ad unit configured

        if (AdConstants.IsAdWasShowing == true)
        {
            AdConstants.IsAdWasShowing = false;
            return;
        }

        if (AdConstants.shouldDisplayAds() == false)
        {
            return;
        }

#if USE_MAX && USE_MAX_OPENADS

        if (MaxSdk.IsAppOpenAdReady(AdsIds.AppOpenAdUnitId_MAX()))
        {
            if (FinzAnalysisManager.Instance)
            {
                FinzAnalysisManager.Instance.AdAnalysis(AdType.OPEN_AD_MAX);
            }
            AdConstants.IsAdWasShowing = true;
            MaxSdk.ShowAppOpenAd(AdsIds.AppOpenAdUnitId_MAX());
        }
        else
        {
            Debug.Log("Load App Open Ad");

            MaxSdk.LoadAppOpenAd(AdsIds.AppOpenAdUnitId_MAX());
        }


#endif
    }

    public bool IsAppOpenAdAvailable()
    {
#if USE_MAX && USE_MAX_OPENADS
        return !string.IsNullOrEmpty(AdsIds.AppOpenAdUnitId_MAX()) && MaxSdk.IsAppOpenAdReady(AdsIds.AppOpenAdUnitId_MAX()) && AdConstants.shouldDisplayAds() && AdConstants.showApplovinAppOpen && DateTime.Now >= currentTime_AppOpenAd.AddSeconds(AdConstants.adDelay) && isSdkInitialized;
#else
        return false;

#endif
    }

    public bool IsAppOpenAdReadyToLoad()
    {
#if USE_MAX && USE_MAX_OPENADS
        return !string.IsNullOrEmpty(AdsIds.AppOpenAdUnitId_MAX()) && AdConstants.shouldDisplayAds() && AdConstants.showApplovinAppOpen && !isAppOpenAdisbeingLoaded && isSdkInitialized;
#else
        return false;

#endif
    }

       private void OnAppOpenLoadedEvent(string arg1, MaxSdkBase.AdInfo arg2)
    {
        isAppOpenAdisbeingLoaded = false;
        if (FinzAdmobOpenAds.AppOpenAdLauncher.Instance && FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen)
        {
            ShowAppLovinAppOpen();
            FinzAdmobOpenAds.AppOpenAdLauncher.Instance.showShowOpenAdOnOpen = false;
        }
        Debug.Log("=============> Loaded App Open Ads <===============");
    }

    private void OnAppOpenLoadFailedEvent(string arg1, MaxSdkBase.ErrorInfo arg2)
    {
        isAppOpenAdisbeingLoaded = false;
        Debug.Log("=============> Load Failed App Open Ads <===============");
        appOpenRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, appOpenRetryAttempt));
        Invoke("reloadAppOpen", (float)retryDelay);
    }

    private void OnAppOpenDisplayFailedEvent(string arg1, MaxSdkBase.ErrorInfo arg2, MaxSdkBase.AdInfo arg3)
    {
        Debug.Log("=============> Display Failed App Open Ads <===============");
        //UpdateGame_Sounds_Banners(true);
        AdConstants.IsAdWasShowing = false;

    }

    public void OnAppOpenDismissedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        if (IsAppOpenAdReadyToLoad())
        {
            Debug.Log("=============> Closed App Open Ads <===============");
            ResetAppOpenTime(); // resetting time
            //UpdateGame_Sounds_Banners(true);
            isAppOpenAdisbeingLoaded = true;
            reloadAppOpen();
        }
    }

    private void OnAppOpenPaidEvent(string addUnitId, MaxSdkBase.AdInfo adInfo)
    {
        Debug.Log("=============> App Open Ads Renevue Paid <===============");
#if USE_MAX
        TrackAdRevenue("App_Open", adInfo);
#endif
    }


#endif


    #endregion

    #region Interstitial Ad Methods
#if USE_MAX

    private void InitializeInterstitialAds()
    {
#if THREE_TIER_INTER
        currentInterstitialTier = 1;
        currentInterId = AdsIds.InterstitialAdUnitIdTier1();
#endif
        if (IsInterstitialReadyToLoad())
        {
            Debug.Log("-------- Initializing interstitial Ad --------");

            ResetInterstitialTime(); // resetting time
            // Attach callbacks
            MaxSdkCallbacks.Interstitial.OnAdLoadedEvent += OnInterstitialLoadedEvent;
            MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent += OnInterstitialFailedEvent;
            MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent += InterstitialFailedToDisplayEvent;
            MaxSdkCallbacks.Interstitial.OnAdHiddenEvent += OnInterstitialDismissedEvent;
            MaxSdkCallbacks.Interstitial.OnAdRevenuePaidEvent += OnInterstitialRevenuePaidEvent;

            // Load the first interstitial
            LoadInterstitial();
        }
    }

    private void updateInterstitialTierCount()
    {
#if THREE_TIER_INTER && USE_MAX
        if (currentInterstitialTier == 0)
        {
            currentInterstitialTier = 1;
        }
        else if (currentInterstitialTier == 1)
        {
            currentInterstitialTier = 2;
        }
        else if (currentInterstitialTier == 2)
        {
            currentInterstitialTier = 3;
        }
        else if (currentInterstitialTier == 3)
        {
            currentInterstitialTier = 1;
        }
        else
        {
            currentInterstitialTier = 3;
        }
#endif
    }
    private void unregisterInterstitialEvents()
    {
        MaxSdkCallbacks.Interstitial.OnAdLoadedEvent -= OnInterstitialLoadedEvent;
        MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent -= OnInterstitialFailedEvent;
        MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent -= InterstitialFailedToDisplayEvent;
        MaxSdkCallbacks.Interstitial.OnAdHiddenEvent -= OnInterstitialDismissedEvent;
        MaxSdkCallbacks.Interstitial.OnAdRevenuePaidEvent -= OnInterstitialRevenuePaidEvent;

    }
#endif

    // The MAX interstitial ad unit that LoadInterstitial would request right now (tier-aware with THREE_TIER_INTER).
    private string GetInterstitialIdToLoad()
    {
#if USE_MAX
#if THREE_TIER_INTER
        if (currentInterstitialTier == 2) return AdsIds.InterstitialAdUnitIdTier2();
        if (currentInterstitialTier == 1 || currentInterstitialTier == 0) return AdsIds.InterstitialAdUnitIdTier1();
        return AdsIds.InterstitialAdUnitIdTier3();
#else
        return AdsIds.InterstitialAdUnitId();
#endif
#else
        return "";
#endif
    }

    /// <summary>
    /// True when the device has no internet: no ad request is sent and the load is re-checked in 30s.
    /// Sends the "no_internet" analytics event once per offline streak (reset when the internet is back).
    /// </summary>
    private bool SkipLoadBecauseOffline(string adType, string loadMethod)
    {
        // (re)start the internet check if it never ran or has stopped (e.g. the object was disabled)
        if (internetCheckRoutine == null || Time.realtimeSinceStartup - lastInternetCheckTime > INTERNET_CHECK_SECONDS * 3)
        {
            if (internetCheckRoutine != null) StopCoroutine(internetCheckRoutine);
            lastInternetCheckTime = Time.realtimeSinceStartup;
            internetCheckRoutine = StartCoroutine(InternetCheckLoop());
        }
        bool online = Application.internetReachability != NetworkReachability.NotReachable && hasInternet;
        if (online)
        {
            noInternetReported = false;
            return false;
        }
        if (!noInternetReported)
        {
            noInternetReported = true;
            string reason = Application.internetReachability == NetworkReachability.NotReachable ? RunwaySort.ConnectionCheck.NoNetwork : lastOfflineReason;
            if (AnalyticsEventsManager.Instance) AnalyticsEventsManager.Instance.NoInternet(adType, reason);
        }
        CancelInvoke(loadMethod);
        Invoke(loadMethod, OFFLINE_RECHECK_SECONDS);
        return true;
    }

    /// <summary>
    /// The game has just confirmed the connection works again (its No Internet or Ads Blocked card closed). Every MAX ad
    /// that is not loaded and not already loading is requested now, instead of waiting out the 30s offline recheck or
    /// the failure back-off (up to 64s). Ads that are loaded, or on their way, are left alone.
    /// </summary>
    public void ReloadMissingAds()
    {
        hasInternet = true;
        noInternetReported = false;
#if USE_MAX
        if (!isSdkInitialized) return; // MAX starts loading everything itself once it finishes initializing

        if (!string.IsNullOrEmpty(AdsIds.BannerAdUnitId()) && AdConstants.shouldDisplayAds() && !isBannerLoaded)
        {
            Debug.Log("-------- Reload missing ad: banner --------");
            CancelInvoke(nameof(LoadBanner));
            bannerRetryAttempt = 0;
            isBannerAdisbeingLoaded = false; // ShowBanner leaves it set; a failed banner has nothing in flight
            LoadBanner();
        }
        if (!IsInterstitialAdAvailable(false) && IsInterstitialReadyToLoad())
        {
            Debug.Log("-------- Reload missing ad: interstitial --------");
            CancelInvoke(nameof(LoadInterstitial));
            interstitialRetryAttempt = 0;
            LoadInterstitial();
        }
        if (!string.IsNullOrEmpty(AdsIds.RewardedAdUnitId()) && !MaxSdk.IsRewardedAdReady(AdsIds.RewardedAdUnitId()) && IsRewardedAdReadyToLoad())
        {
            Debug.Log("-------- Reload missing ad: rewarded --------");
            CancelInvoke(nameof(LoadRewardedAd));
            rewardedRetryAttempt = 0;
            LoadRewardedAd();
        }
#endif
    }

    // Real internet check, Wi-Fi or mobile data alike: asks Google's connectivity URL every 30s.
    // Wi-Fi with no internet, finished data packages and login-page Wi-Fi all count as offline.
    private IEnumerator InternetCheckLoop()
    {
        while (internetCheckRoutine != null || lastInternetCheckTime >= 0f)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                hasInternet = false; // no network at all, no request needed
                lastOfflineReason = RunwaySort.ConnectionCheck.NoNetwork;
            }
            else
            {
                using (var req = UnityEngine.Networking.UnityWebRequest.Head(INTERNET_CHECK_URL))
                {
                    req.timeout = 5;
                    yield return req.SendWebRequest();
                    lastOfflineReason = RunwaySort.ConnectionCheck.Classify(req);
                    hasInternet = lastOfflineReason == RunwaySort.ConnectionCheck.Ok;
                }
            }
            lastInternetCheckTime = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(INTERNET_CHECK_SECONDS);
        }
    }

    void LoadInterstitial()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(GetInterstitialIdToLoad())) return; // no MAX interstitial ad unit configured
        if (SkipLoadBecauseOffline("interstitial", nameof(LoadInterstitial))) return;

        if (IsInterstitialReadyToLoad())
        {
            isInterstitialAdisbeingLoaded = true;


#if THREE_TIER_INTER
            if (currentInterstitialTier == 1 || currentInterstitialTier == 0)
            {
                MaxSdk.LoadInterstitial(AdsIds.InterstitialAdUnitIdTier1());
                currentInterId = AdsIds.InterstitialAdUnitIdTier1();
            }
            else if (currentInterstitialTier == 2)
            {
                MaxSdk.LoadInterstitial(AdsIds.InterstitialAdUnitIdTier2());
                currentInterId = AdsIds.InterstitialAdUnitIdTier2();
            }
            else if (currentInterstitialTier == 3)
            {
                MaxSdk.LoadInterstitial(AdsIds.InterstitialAdUnitIdTier3());
                currentInterId = AdsIds.InterstitialAdUnitIdTier3();
            }
            else
            {
                currentInterstitialTier = 3;
                MaxSdk.LoadInterstitial(AdsIds.InterstitialAdUnitIdTier3());
            }
#else


            MaxSdk.LoadInterstitial(AdsIds.InterstitialAdUnitId());
#endif
        }
#endif
        }

        void ShowInterstitial()
    {
#if USE_MAX
#if THREE_TIER_INTER
        if (string.IsNullOrEmpty(currentInterId))
#else
        if (string.IsNullOrEmpty(AdsIds.InterstitialAdUnitId()))
#endif
        {
            // no MAX interstitial ad unit configured; if this call was a stand-in for a rewarded ad, tell the game there is none
            if (AdConstants.isMaxInterReward)
            {
                AdConstants.isMaxInterReward = false;
                NoAdAvailable();
            }
            return;
        }

        if (IsInterstitialAdAvailable(!AdConstants.isMaxInterReward))
        {
            //interstitialStatusText.text = "Showing";
            if (FinzAnalysisManager.Instance)
                FinzAnalysisManager.Instance.AdAnalysis(AdType.INTERSTITIAL);
            UpdateGame_Sounds_Banners(false);
            AdConstants.resumeFromAds = true;
            
#if THREE_TIER_INTER
            MaxSdk.ShowInterstitial(currentInterId);
            #else
                     MaxSdk.ShowInterstitial(AdsIds.InterstitialAdUnitId());
            #endif
            
   
        }
        else
        {

            if (AdConstants.isMaxInterReward)
            {
                AdConstants.isMaxInterReward = false;
                NoAdAvailable();

            }
            else {
#if USE_ADMOB_INTERSITITIAL_AD
                if (AdmobInterstitialBackFillToInter&&AdmobAdController.Instance) {
                    AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB);
                }
#endif

            }

            Debug.Log("-------- Interstitial Ad is not ready yet --------");
            if (!IsInvoking(nameof(LoadInterstitial))) LoadInterstitial(); // don't bypass the retry backoff

        }
#endif
        

    }

    public bool IsInterstitialAdAvailable(bool shouldCheckForDelay = true)
    {
#if USE_MAX
        
#if THREE_TIER_INTER
        if (shouldCheckForDelay)
        {
            
            return !string.IsNullOrEmpty(currentInterId) && MaxSdk.IsInterstitialReady(currentInterId) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && isSdkInitialized && DateTime.Now >= currentTime_Interstitial.AddSeconds(AdConstants.adDelay);
        }
        else {
            return !string.IsNullOrEmpty(currentInterId) && MaxSdk.IsInterstitialReady(currentInterId) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && isSdkInitialized;

        }
        #else
         if (shouldCheckForDelay)
        {
            
            return !string.IsNullOrEmpty(AdsIds.InterstitialAdUnitId()) && MaxSdk.IsInterstitialReady(AdsIds.InterstitialAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && isSdkInitialized && DateTime.Now >= currentTime_Interstitial.AddSeconds(AdConstants.adDelay);
        }
        else {
            return !string.IsNullOrEmpty(AdsIds.InterstitialAdUnitId()) && MaxSdk.IsInterstitialReady(AdsIds.InterstitialAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && isSdkInitialized;

        }
        #endif
        
        
        
       
#else
        return false;

#endif
    }

    public bool IsInterstitialReadyToLoad()
    {
#if USE_MAX
        
#if THREE_TIER_INTER
        return !string.IsNullOrEmpty(currentInterId) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && !isInterstitialAdisbeingLoaded && isSdkInitialized;
        #else
         return !string.IsNullOrEmpty(AdsIds.InterstitialAdUnitId()) && AdConstants.shouldDisplayAds() && AdConstants.showInterstitialAd && !isInterstitialAdisbeingLoaded && isSdkInitialized;
        #endif
        
        
        
        
       
#else
        return false;

#endif
    }

#if USE_MAX

    private void OnInterstitialLoadedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Interstitial ad is ready to be shown. MaxSdk.IsInterstitialReady(interstitialAdUnitId) will now return 'true'
        //interstitialStatusText.text = "Loaded";

#if THREE_TIER_INTER
        Debug.Log("-------- Interstitial Tier "+ currentInterstitialTier + " loaded --------");
#else
   Debug.Log("-------- Interstitial loaded --------");
#endif


        isInterstitialAdisbeingLoaded = false;
        // Reset retry attempt
        interstitialRetryAttempt = 0;
    }

    private void OnInterstitialFailedEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo)
    {
        isInterstitialAdisbeingLoaded = false;
        // Interstitial ad failed to load. We recommend retrying with exponentially higher delays up to a maximum delay (in this case 64 seconds).
       

        //interstitialStatusText.text = "Load failed: " + errorInfo.Code + "\nRetrying in " + retryDelay + "s...";

#if THREE_TIER_INTER
        Debug.Log("-------- Interstitial Tier " + currentInterstitialTier + "failed to load with error code: " + errorInfo.Code + " --------");
        if (currentInterstitialTier == 3)
        {
            interstitialRetryAttempt++;
            double retryDelay = Math.Pow(2, Math.Min(6, interstitialRetryAttempt));
            Invoke("LoadInterstitial", (float)retryDelay);
        }
        else
        {
            Invoke("LoadInterstitial", 1f);
        }
        updateInterstitialTierCount();
        
#else
    Debug.Log("-------- Interstitial failed to load with error code: " + errorInfo.Code + " --------");
         interstitialRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, interstitialRetryAttempt));
        Invoke("LoadInterstitial", (float)retryDelay);
#endif


      
       
    }

    private void InterstitialFailedToDisplayEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo, MaxSdkBase.AdInfo adInfo)
    {
        updateInterstitialTierCount();
        AdConstants.resumeFromAds = false;
        // Interstitial ad failed to display. We recommend loading the next ad

#if THREE_TIER_INTER
        Debug.Log("-------- Interstitial Tier " + currentInterstitialTier + "failed to display with error code: " + errorInfo.Code + " --------");
#else
   Debug.Log("-------- Interstitial failed to display with error code: " + errorInfo.Code + " --------");
#endif


        UpdateGame_Sounds_Banners(true);
        interstitialRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, interstitialRetryAttempt));
        Invoke("LoadInterstitial", (float)retryDelay);

        if (AdConstants.isMaxInterReward)
        {
            AdConstants.isMaxInterReward = false;
            NoAdAvailable();

        }
        else {
#if USE_ADMOB_INTERSITITIAL_AD
            if (AdmobInterstitialBackFillToInter&&AdmobAdController.Instance)
            {
                AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB);
            }
#endif
        }


    }

    private void OnInterstitialDismissedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        AdConstants.resumeFromAds = false;
        AdConstants.IsAdWasShowing = true;
        if (AdConstants.isMaxInterReward)
        {
            AdConstants.sawRewarded = true;
            AdConstants.isMaxInterReward = false;
            DecideForReward();

        }
        // Interstitial ad is hidden. Pre-load the next ad

#if THREE_TIER_INTER
        currentInterstitialTier = 1;
        Debug.Log("-------- Interstitial Tier " + currentInterstitialTier + " dismissed --------");
#else
   Debug.Log("-------- Interstitial dismissed --------");
#endif

        ResetInterstitialTime(); // resetting time
        UpdateGame_Sounds_Banners(true);
        interstitialRetryAttempt = 2;
        double retryDelay = Math.Pow(2, Math.Min(6, interstitialRetryAttempt));
        Invoke("LoadInterstitial", (float)retryDelay);

    }

    private void OnInterstitialRevenuePaidEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Interstitial ad revenue paid. Use this callback to track user revenue.
        Debug.Log("-------- Interstitial revenue paid --------");
        AdConstants.IsAdWasShowing = true;
        // Ad revenue
        double revenue = adInfo.Revenue;

        // Miscellaneous data
        string countryCode = MaxSdk.GetSdkConfiguration().CountryCode; // "US" for the United States, etc - Note: Do not confuse this with currency code which is "USD" in most cases!
        string networkName = adInfo.NetworkName; // Display name of the network that showed the ad (e.g. "AdColony")
        string adUnitIdentifier = adInfo.AdUnitIdentifier; // The MAX Ad Unit ID
        string placement = adInfo.Placement; // The placement this ad's postbacks are tied to

        TrackAdRevenue("Interstitial", adInfo);
    }
#endif

#endregion
        #region Rewarded Ad Methods
#if USE_MAX

        private void InitializeRewardedAds()
    {
        if (IsRewardedAdReadyToLoad())
        {
            Debug.Log("-------- Initializing Rewarded Ad --------");

            ResetRewardedTime(); // resetting time
            // Attach callbacks
            MaxSdkCallbacks.Rewarded.OnAdLoadedEvent += OnRewardedAdLoadedEvent;
            MaxSdkCallbacks.Rewarded.OnAdLoadFailedEvent += OnRewardedAdFailedEvent;
            MaxSdkCallbacks.Rewarded.OnAdDisplayFailedEvent += OnRewardedAdFailedToDisplayEvent;
            MaxSdkCallbacks.Rewarded.OnAdDisplayedEvent += OnRewardedAdDisplayedEvent;
            MaxSdkCallbacks.Rewarded.OnAdClickedEvent += OnRewardedAdClickedEvent;
            MaxSdkCallbacks.Rewarded.OnAdHiddenEvent += OnRewardedAdDismissedEvent;
            MaxSdkCallbacks.Rewarded.OnAdReceivedRewardEvent += OnRewardedAdReceivedRewardEvent;
            MaxSdkCallbacks.Rewarded.OnAdRevenuePaidEvent += OnRewardedAdRevenuePaidEvent;

            // Load the first RewardedAd
            if (!loadAndShowRewardSystem)
            {
                LoadRewardedAd();
            }
        }
    }
    private void unregisterRewardedEvents()
    {
        MaxSdkCallbacks.Rewarded.OnAdLoadedEvent -= OnRewardedAdLoadedEvent;
        MaxSdkCallbacks.Rewarded.OnAdLoadFailedEvent -= OnRewardedAdFailedEvent;
        MaxSdkCallbacks.Rewarded.OnAdDisplayFailedEvent -= OnRewardedAdFailedToDisplayEvent;
        MaxSdkCallbacks.Rewarded.OnAdDisplayedEvent -= OnRewardedAdDisplayedEvent;
        MaxSdkCallbacks.Rewarded.OnAdClickedEvent -= OnRewardedAdClickedEvent;
        MaxSdkCallbacks.Rewarded.OnAdHiddenEvent -= OnRewardedAdDismissedEvent;
        MaxSdkCallbacks.Rewarded.OnAdReceivedRewardEvent -= OnRewardedAdReceivedRewardEvent;
        MaxSdkCallbacks.Rewarded.OnAdRevenuePaidEvent -= OnRewardedAdRevenuePaidEvent;

    }
#endif
    public void resetRewardedAdisbeingLoaded()
    {
        isRewardedAdisbeingLoaded = false;
    }
    private void LoadRewardedAd()
    {
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.RewardedAdUnitId())) return; // no MAX rewarded ad unit configured
        if (SkipLoadBecauseOffline("rewarded", nameof(LoadRewardedAd))) return;

        if (IsRewardedAdReadyToLoad())
        {        //rewardedStatusText.text = "Loading...";
            isRewardedAdisbeingLoaded = true;
            Invoke("resetRewardedAdisbeingLoaded", 60);
            MaxSdk.LoadRewardedAd(AdsIds.RewardedAdUnitId());
        }
#endif
    }

    private void ShowRewardedAd()
    {
        AdConstants.sawRewarded = false;
        AdConstants.isMaxInterReward = false;
#if USE_MAX
        if (string.IsNullOrEmpty(AdsIds.RewardedAdUnitId()))
        {
            NoAdAvailable(); // no MAX rewarded ad unit configured - tell the game there is no ad instead of leaving it waiting
            return;
        }




        if (IsRewardedAdAvailable())
        {
            //rewardedStatusText.text = "Showing";
            if (FinzAnalysisManager.Instance)
                FinzAnalysisManager.Instance.AdAnalysis(AdType.REWARDED);
            UpdateGame_Sounds_Banners(false);
            AdConstants.resumeFromAds = true;
            Debug.Log("-------- Rewarded Ad Show Call --------");
            MaxSdk.ShowRewardedAd(AdsIds.RewardedAdUnitId());
        }
        else if (loadAndShowRewardSystem)
        {

            Debug.Log("-------- Rewarded Ad is not ready yet loading now --------");
            Instantiate(Resources.Load("InAppLoadingMenu"));
            LoadRewardedAd();
        }
        else
        {


            Debug.Log("-------- Rewarded Ad is not ready yet --------");

            if (MaxInterstitialBackFill)
            {
                AdConstants.isMaxInterReward = true;
                ShowAd(AdType.INTERSTITIAL);
            }
            else if (AdmobInterstitialBackFillToReward) {

#if USE_ADMOB_INTERSITITIAL_AD
                if (AdmobAdController.Instance) {
                    AdmobAdController.Instance.isShowingIntersitialReward = true;
                    AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB,false);
                }
#endif
            }
            else if (AdmobRewardedBackFillToReward)
            {
#if USE_ADMOB_REWARD_AD
                AdConstants.isMaxInterReward = true;
                if (AdmobAdController.Instance)
                {
                    AdmobAdController.Instance.showAd(AdType.REWARDED);
                }
#else
NoAdAvailable();
#endif

            }
            else
            {

                NoAdAvailable();
            }

            LoadRewardedAd();




        }
#endif
            }


    public bool IsRewardedAdAvailable()
    {
#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.RewardedAdUnitId()) && MaxSdk.IsRewardedAdReady(AdsIds.RewardedAdUnitId()) && AdConstants.showRewardedAd && DateTime.Now >= currentTime_Rewarded.AddSeconds(AdConstants.AdDelayReward) && isSdkInitialized;
#else
        return false;

#endif
    }

    public bool IsRewardedAdReadyToLoad()
    {
#if USE_MAX
        return !string.IsNullOrEmpty(AdsIds.RewardedAdUnitId()) && AdConstants.showRewardedAd && !isRewardedAdisbeingLoaded && isSdkInitialized;
#else
        return false;

#endif
    }

#if USE_MAX
    private void Update()
    {
        // --- Interstitial Timeout Logic ---
        if (isInterstitialAdisbeingLoaded)
        {
            interstitialLoadTimer += Time.deltaTime;
        
            // If 120 seconds have passed, force it to false
            if (interstitialLoadTimer >= TIMEOUT_SECONDS)
            {
                isInterstitialAdisbeingLoaded = false;
                interstitialLoadTimer = 0f; // Reset timer
                Debug.LogWarning("Interstitial ad load timed out. Forcing isInterstitialAdisbeingLoaded to false.");
            }
        }
        else
        {
            // If the bool gets set to false from an ad callback, instantly reset the timer
            interstitialLoadTimer = 0f;
        }


        // --- Rewarded Timeout Logic ---
        if (isRewardedAdisbeingLoaded)
        {
            rewardedLoadTimer += Time.deltaTime;
        
            if (rewardedLoadTimer >= TIMEOUT_SECONDS)
            {
                isRewardedAdisbeingLoaded = false;
                rewardedLoadTimer = 0f; 
                Debug.LogWarning("Rewarded ad load timed out. Forcing isRewardedAdisbeingLoaded to false.");
            }
        }
        else
        {
            // Resets the timer as soon as the rewarded ad successfully loads (or fails) and flips the bool
            rewardedLoadTimer = 0f;
        }
    }

    private void OnRewardedAdLoadedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Rewarded ad is ready to be shown. MaxSdk.IsRewardedAdReady(rewardedAdUnitId) will now return 'true'
        //rewardedStatusText.text = "Loaded";
        Debug.Log("-------- Rewarded ad loaded --------");
        isRewardedAdisbeingLoaded = false;
        CancelInvoke("resetRewardedAdisbeingLoaded");
        RewardedAdLoaded();
        // Reset retry attempt
        rewardedRetryAttempt = 0;
        if (loadAndShowRewardSystem)
        {

       
            UpdateGame_Sounds_Banners(false);
            AdConstants.resumeFromAds = true;
            MaxSdk.ShowRewardedAd(AdsIds.RewardedAdUnitId());
        }
    }

    private void OnRewardedAdFailedEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo)
    {
        // Rewarded ad failed to load. We recommend retrying with exponentially higher delays up to a maximum delay (in this case 64 seconds).
       
        //rewardedStatusText.text = "Load failed: " + errorInfo.Code + "\nRetrying in " + retryDelay + "s...";
        Debug.Log("-------- Rewarded ad failed to load with error code: " + errorInfo.Code + " --------");
        isRewardedAdisbeingLoaded = false;
        CancelInvoke("resetRewardedAdisbeingLoaded");
        RewardedAdLoadFailed();
        rewardedRetryAttempt++;
        double retryDelay = Math.Pow(2, Math.Min(6, rewardedRetryAttempt));

        Invoke("LoadRewardedAd", (float)retryDelay);
    }

    private void OnRewardedAdFailedToDisplayEvent(string adUnitId, MaxSdkBase.ErrorInfo errorInfo, MaxSdkBase.AdInfo adInfo)
    {
        AdConstants.resumeFromAds = false;
        // Rewarded ad failed to display. We recommend loading the next ad
        Debug.Log("-------- Rewarded ad failed to display with error code: " + errorInfo.Code + " --------");
        UpdateGame_Sounds_Banners(true);

        if (MaxInterstitialBackFill)
        {
            AdConstants.isMaxInterReward = true;
            ShowAd(AdType.INTERSTITIAL);
        }
        else if (AdmobInterstitialBackFillToReward)
        {

#if USE_ADMOB_INTERSITITIAL_AD
            if (AdmobAdController.Instance)
            {
                AdmobAdController.Instance.isShowingIntersitialReward = true;
                AdmobAdController.Instance.showAd(AdType.INTERSTITIAL_ADMOB, false);
            }
#endif
        }
        else if (AdmobRewardedBackFillToReward)
        {
#if USE_ADMOB_REWARD_AD
            AdConstants.isMaxInterReward = true;
            if (AdmobAdController.Instance)
            {
                AdmobAdController.Instance.showAd(AdType.REWARDED);
            }
#else
NoAdAvailable();
#endif

        }
        else
        {
            NoAdAvailable();
        }
        RewardedAdShowingFailed();
        if (!loadAndShowRewardSystem)
        {
            rewardedRetryAttempt++;
            double retryDelay = Math.Pow(2, Math.Min(6, rewardedRetryAttempt));

            Invoke("LoadRewardedAd", (float)retryDelay);
        }
    }

    private void OnRewardedAdDisplayedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {



        Debug.Log("-------- Rewarded ad displayed --------");
        AdConstants.IsAdWasShowing = true;
        RewardedAdShowing();
    }

    private void OnRewardedAdClickedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        Debug.Log("-------- Rewarded ad clicked --------");
    }

    private void OnRewardedAdDismissedEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        AdConstants.resumeFromAds = false;
        // Rewarded ad is hidden. Pre-load the next ad
        Debug.Log("-------- Rewarded ad dismissed --------");
        ResetRewardedTime(); // resetting time
        UpdateGame_Sounds_Banners(true);
        AdConstants.IsAdWasShowing = true;
        DecideForReward();
        if (!loadAndShowRewardSystem)
        {
            rewardedRetryAttempt = 2;
            double retryDelay = Math.Pow(2, Math.Min(6, rewardedRetryAttempt));

            Invoke("LoadRewardedAd", (float)retryDelay);
        }
    }

    private void OnRewardedAdReceivedRewardEvent(string adUnitId, MaxSdk.Reward reward, MaxSdkBase.AdInfo adInfo)
    {
        // Rewarded ad was displayed and user should receive the reward
        Debug.Log("-------- Rewarded ad received reward --------");
        AdConstants.sawRewarded = true;
    }

    private void OnRewardedAdRevenuePaidEvent(string adUnitId, MaxSdkBase.AdInfo adInfo)
    {
        // Rewarded ad revenue paid. Use this callback to track user revenue.
        Debug.Log("-------- Rewarded ad revenue paid --------");
        AdConstants.IsAdWasShowing = true;
        // Ad revenue
        double revenue = adInfo.Revenue;

        // Miscellaneous data
        string countryCode = MaxSdk.GetSdkConfiguration().CountryCode; // "US" for the United States, etc - Note: Do not confuse this with currency code which is "USD" in most cases!
        string networkName = adInfo.NetworkName; // Display name of the network that showed the ad (e.g. "AdColony")
        string adUnitIdentifier = adInfo.AdUnitIdentifier; // The MAX Ad Unit ID
        string placement = adInfo.Placement; // The placement this ad's postbacks are tied to

        TrackAdRevenue("Rewarded", adInfo);
    }

#endif

    #endregion
    

    #region Paid Impression
#if USE_MAX
    private void TrackAdRevenue(string adString, MaxSdkBase.AdInfo adInfo)
    {
        //Debug.LogFormat("ad_platform: Applovin \n AppLovin ad_source: {0}\nad_unit_name: {1}\nad_format: {2}\nvalue: {3}\ncurrency: USD"
        //             , adInfo.NetworkName, adInfo.AdUnitIdentifier, adInfo.AdFormat, adInfo.Revenue);
        if (FinzAnalysisManager.Instance)
            FinzAnalysisManager.Instance.PaidAdAnalytics(adString, adInfo);

    }
#endif
    #endregion
    #region RATE US
    IEnumerator showingIOSRate(bool ratePopUp = false)
    {
#if UNITY_IOS

        Ping googPing = new Ping("8.8.8.8");
        // keep in mind that 'Ping' only accepts IP addresses, it doesn't 
        // do DNS lookup. This address may not work for your location-
        // Google owns many servers the world over.


        while (!googPing.isDone)
        {
            yield return new WaitForSecondsRealtime(2);
        }
        // Debug.Log(googPing.time);

        if (googPing.time > 0 && googPing.time < 500)
        {
            yield return new WaitForSecondsRealtime(1);

            if (UnityEngine.iOS.Device.RequestStoreReview())
            {
                if (ratePopUp) // this is for controlling time scale
                    Instantiate(Resources.Load("IOSRateMenuSupport"));

            }
        }


#else
        yield return null;
#endif

    }

    public void PromptRateMenu(bool ratePopUp = false)
    {

#if UNITY_IOS
        // Show Rate us here
        if (AdConstants.GetInternetStatus())
        {
           // Debug.LogWarning("$$Tag: Rate us called " );
            StartCoroutine(showingIOSRate(ratePopUp));

        }
#elif UNITY_ANDROID //&& !UNITY_EDITOR

        if (AdConstants.shouldDisplayRateMenu())
        {
            DestroyBannerAd(BannerAdTypes.MREC_BANNER);
#if !SHOW_NATIVE_RATE
            if (reviewDialogMethod != null)
                reviewDialogMethod();
#elif SHOW_NATIVE_RATE
            AdController.instance?.iapInstance.showRateMenu();
#endif

            //  AdConstants.userHasRatedApp();
        }

#endif


    }

    #endregion
    #region User Callback


    private void BannerAdLoadingSuccessful()
    {
#if USE_DELEGATES
        if (bannerLoadingSuccessfulMethod != null)
        {
            bannerLoadingSuccessfulMethod.Invoke();
        }
#endif
    }

    private void BannerLoadingFailed()
    {
#if USE_DELEGATES

        if (bannerLoadingFailedMethod != null)
        {
            bannerLoadingFailedMethod.Invoke();
        }
#endif
    }

    public void NativeBannerLoadingFailed()
    {
#if USE_DELEGATES

        if (nativeBannerLoadingFailedMethod != null)
        {
            nativeBannerLoadingFailedMethod.Invoke();
        }
#endif
    }

    public void NativeBannerLoadSuccessful()
    {
#if USE_DELEGATES

        if (nativeBannerShowMethod != null)
        {
            nativeBannerShowMethod.Invoke();
        }
#endif
    }




    public void DecideForReward()
    {
        Debug.Log("AdConstants.sawRewarded"+ AdConstants.sawRewarded);
        if (AdConstants.sawRewarded)
        {
            // Debug.LogError(3 + "AdConstants.sawRewarded" + AdConstants.sawRewarded);
            GaveReward();
        }
        else
        {
            //Debug.LogError(4 + "AdConstants.sawRewarded" + AdConstants.sawRewarded);
            CancelReward();
        }



    }

    public void RewardedAdLoaded()
    {
#if USE_DELEGATES

        if (rewardedAdLoadMethod != null)
        {
            rewardedAdLoadMethod.Invoke();
        }
#endif
    }


    private void RewardedAdLoadFailed()
    {
#if USE_DELEGATES

        if (rewardedAdLoadFailedMethod != null)
        {
            rewardedAdLoadFailedMethod.Invoke();
        }
#endif
    }

    private void RewardedAdShowing()
    {
#if USE_DELEGATES

        if (rewardedAdShowingMethod != null)
            rewardedAdShowingMethod.Invoke();
#endif
    }

    private void RewardedAdShowingFailed()
    {
#if USE_DELEGATES

        if (rewardedAdShowingFailedMethod != null)
            rewardedAdShowingFailedMethod.Invoke();
#endif
    }

    private void GaveReward()
    {

#if USE_MAX
        if (shouldResetIntersititialTimeOnReward)
        {
            ResetInterstitialTime();
        }
#endif

        Debug.Log("-------- Gave Reward --------");
        if (gaveRewardMethod != null)
            gaveRewardMethod();
    }

    private void CancelReward()
    {
        Debug.Log("-------- Reward Skipped --------");

        if (cancelRewardedAdMethod != null)
            cancelRewardedAdMethod();
    }


    public void NoAdAvailable()
    {
        Debug.Log("-------- No Rewarded Ad Available --------");

        if (noRewardedVideoMethod != null)
            noRewardedVideoMethod();
    }

    private void UpdateGameSound(bool status)
    {
        Debug.Log("-------- Game Sound => " + (status == true ? "ON" : "OFF") + " --------");
        if (updateGameSoundMethod != null)
            updateGameSoundMethod(status);
    }


    // ------------------------------------------------------------------ MAX Mediation Debugger, remote switch
    // Remote Config bool "max_debugger" (default false). When true the Mediation Debugger opens once per app launch,
    // as soon as both MAX is initialized and the value has been fetched, whichever comes last. Target it with a Remote
    // Config condition (installation ID / app version of a test device) so live players never see it.
    private const string MaxDebuggerRemoteKey = "max_debugger";
    private bool maxDebuggerRemote;
    private bool maxDebuggerShown;

    private void TryShowMaxDebugger()
    {
#if USE_MAX
        if (!maxDebuggerRemote || maxDebuggerShown || !isSdkInitialized) return;
        maxDebuggerShown = true;
        Debug.Log("[MAX] Remote Config max_debugger = true: opening the Mediation Debugger");
        MaxSdk.ShowMediationDebugger();
#endif
    }

#if USE_FIREBASE && USE_REMOTE_CONFIG
    private void ReadMaxDebuggerFlag(IDictionary<string, ConfigValue> values)
    {
        try
        {
            ConfigValue v;
            if (values == null || !values.TryGetValue(MaxDebuggerRemoteKey, out v))
                v = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.GetValue(MaxDebuggerRemoteKey);
            maxDebuggerRemote = v.Source != ValueSource.StaticValue && v.BooleanValue;
        }
        catch (Exception) { maxDebuggerRemote = false; } // missing or not a bool: stay off
        TryShowMaxDebugger();
    }

    public void OnFirebaseCompleteFetching(IDictionary<string, ConfigValue> fetchValue)
    {
        ReadMaxDebuggerFlag(fetchValue);
        if (onFirebaseRemoteConfigSuccess != null)
        {
            onFirebaseRemoteConfigSuccess(fetchValue);
        }
    }
#endif

    #endregion
    #region Ads Delay Management

    public void ResetInterstitialTime()
    {
        currentTime_Interstitial = DateTime.Now;
    }
    private void ResetBannerTime()
    {
        currentTime_banner = DateTime.Now;
    }
    private void ResetRewardedTime()
    {
        currentTime_Rewarded = DateTime.Now;
    }

    private void ResetAppOpenTime()
    {
        currentTime_AppOpenAd = DateTime.Now;
    }

    #endregion
    #region Ads

    bool previousSoundState;

    public void UpdateGame_Sounds_Banners(bool status)
    {
        //ToggleBannerVisibility(status);
        ////ToggleAdaptiveBannerVisibility(status);
        ////ToggleMRecVisibility(status);
        //if (!status)
        //    previousSoundState = status;
        //UpdateGameSound(status ? previousSoundState : false);
    }
    #endregion






}


