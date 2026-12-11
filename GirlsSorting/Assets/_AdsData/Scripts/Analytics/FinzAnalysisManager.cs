using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

#if USE_FIREBASE
using Firebase.Analytics;
using Firebase;
using System.Threading.Tasks;
using Firebase.Extensions;
#if USE_FIREBASE && USE_REMOTE_CONFIG
using Firebase.RemoteConfig;
#endif
#endif
#if USE_FIREBASE && USE_CRASHLYTICS
using Firebase.Crashlytics;

#endif
#if USE_ADMOB_PAID_EVENT
using GoogleMobileAds.Api;
#endif
#if USE_APPSFLYER || USE_APPSFLYER_6_15
using AppsFlyerSDK;
#endif

#if USE_FACEBOOK
using Facebook.Unity;
#endif


public class FinzAnalysisManager : MonoBehaviour
{


    // Variables
    #region Variables

  



    public static FinzAnalysisManager Instance;
    // Property to access the instance
    public static FinzAnalysisManager instance
    {
        get
        {
            if (Instance == null)
            {
                Debug.LogError("FinzAnalysisManager instance is null. Make sure the instance is initialized before accessing it.");
            }

            return Instance;
        }
    }
    [Serializable]
    public class RemoteEvent : UnityEvent<FirebaseRemoteData>
    {
        // todo
    }
    [Serializable]
    public class FirebaseRemoteData
    {
        public enum DataType
        {
            NUMBER, STRING, BOOLEAN, JSON
        }
        public string name;
        public DataType type;
      
        public int DefaultValue_Number;
     
        public string DefaultValue_String;
    
        public bool DefaultValue_Boolean;
    
        public string DefaultValue_Json;
        public RemoteEvent onFetched;
    }
   
    public List<FirebaseRemoteData> remote_Data = new List<FirebaseRemoteData>(); // array containing all the data of remote config
    private FirebaseRemoteData remote_adsSettings, remote_LowEndDevices;
  
    public UnityEvent OnFirebaseInitialized; // Callback after firebase is Initialized
  
    public UnityEvent OnRemoteConfigInitialized; // Callback after firebase is Initialized
    [ReadOnly]   public bool sendAnalytics = false;
 
    
    #endregion

    // Initializations for analtytics
    #region Initialization

    public void Awake()
    {

        // Ensure that only one instance of the singleton class exists
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
        }
        else
        {
            Instance = this;
        }
    }
    void Start()
    {
        firebaseAnalysis(); // Firebase Initialization calling
        SetupPluginRemoteData();



    }

    #region Firebase

    async void firebaseAnalysis()
    {
        try
        {

#if USE_FIREBASE

            IDictionary<Firebase.Analytics.ConsentType, Firebase.Analytics.ConsentStatus> consentValues = new Dictionary<Firebase.Analytics.ConsentType, Firebase.Analytics.ConsentStatus>
                            {
                                { Firebase.Analytics.ConsentType.AdUserData, Firebase.Analytics.ConsentStatus.Granted },
                                { Firebase.Analytics.ConsentType.AnalyticsStorage, Firebase.Analytics.ConsentStatus.Granted },
                                { Firebase.Analytics.ConsentType.AdPersonalization, Firebase.Analytics.ConsentStatus.Granted },
                                { Firebase.Analytics.ConsentType.AdStorage, Firebase.Analytics.ConsentStatus.Granted }
                                // Add more entries as needed
                            };

            Firebase.Analytics.FirebaseAnalytics.SetConsent(consentValues);

            Debug.Log("Checking Dependencies");
            DependencyStatus dependencyStatus = await FirebaseApp.CheckAndFixDependenciesAsync();
#if USE_CRASHLYTICS
            Crashlytics.IsCrashlyticsCollectionEnabled = true;
#endif
            if (dependencyStatus == DependencyStatus.Available)
            {
                var app = FirebaseApp.DefaultInstance;
                sendAnalytics = true;
                Debug.Log("=================> Firebase Initialized Successfully =================>");

            }
            else
            {
                Debug.Log("=================> Firebase Initialization Failed =================>");
                Invoke("firebaseAnalysis", 10f);
            }

#endif
        }
        catch (Exception e)
        {

        }
        if (OnFirebaseInitialized != null)
            OnFirebaseInitialized.Invoke();

    }

    #endregion



    #endregion

    // public Analytics Methods
    #region Analytics Methods

    #region Ads Analysis
    public void AdAnalysis(AdController.BannerAdTypes adType)
    {
        if (sendAnalytics == false)  // if adcontroller is not intialized or analytics are not enabled from user
            return;

        switch (adType)
        {
            case AdController.BannerAdTypes.BANNER:
                AdAnalysis("ad_banner");
                break;
            case AdController.BannerAdTypes.ADAPTIVE:
                AdAnalysis("ad_adaptive_banner");
                break;
            case AdController.BannerAdTypes.MREC_BANNER:
                AdAnalysis("ad_mrec_banner");
                break;
            case AdController.BannerAdTypes.BANNER_ADMOB:
                AdAnalysis("ad_admob_banner");
                break;
            case AdController.BannerAdTypes.MREC_ADMOB:
                AdAnalysis("ad_admob_mrec");
                break;
            case AdController.BannerAdTypes.ADAPTIVE_ADMOB:
                AdAnalysis("ad_admob_adaptive_banner");
                break;


        }
    }

    public void AdAnalysis(AdController.AdType adType)
    {
        if (sendAnalytics == false)  // if adcontroller is not intialized or analytics are not enabled from user
            return;

        switch (adType)
        {
            case AdController.AdType.STATIC:
                AdAnalysis("ad_static");
                break;
            case AdController.AdType.INTERSTITIAL:
#if THREE_TIER_INTER && USE_MAX
                AdAnalysis("ad_interstitial_tier_"+AdController.instance.currentInterstitialTier);
#else
                AdAnalysis("ad_interstitial");
#endif
                break;
            case AdController.AdType.REWARDED:
                AdAnalysis("ad_rewarded");
                break;
            case AdController.AdType.REWARDED_INTERSTITIAL:
                AdAnalysis("ad_rewarded_interstitial");
                break;
            case AdController.AdType.NO_AD:
                AdAnalysis("ad_no_reward");
                break;
            case AdController.AdType.OPEN_AD:
                AdAnalysis("ad_app_open");
                break;
            case AdController.AdType.OPEN_AD_MAX:
                AdAnalysis("ad_app_open_max");
                break;
            case AdController.AdType.STATIC_ADMOB:
                AdAnalysis("ad_admob_static");
                break;
            case AdController.AdType.INTERSTITIAL_ADMOB:
                AdAnalysis("ad_admob_interstitial");
                break;
            case AdController.AdType.REWARD_ADMOB:
                AdAnalysis("ad_admob_rewarded");
                break;
            case AdController.AdType.REWARDED_INTERSTITIAL_ADMOB:
                AdAnalysis("ad_admob_interstitial_rewarded");
                break;


        }
    }

    private void AdAnalysis(string adType)
    {
        if (sendAnalytics == false)  // if adcontroller is not intialized or analytics are not enabled from user
            return;

#if USE_FIREBASE

        try
        {
            //FirebaseAnalytics.LogEvent("Ads_Analysis", // Sending Analytics to firebase
            // new Parameter("Ads", adType) // sending ads type send from Adcontroller
            // );

            FirebaseAnalytics.LogEvent(adType); // sending ads type send from Adcontroller

        }
        catch (Exception e)
        {
            Debug.LogError(e);
        }

#endif
    }




    #endregion

    #region Paid Events
#if USE_MAX
    public void PaidAdAnalytics(string adString, MaxSdkBase.AdInfo adInfo)
    {
        // if adcontroller is not intialized or analytics are not enabled from user or any args or parameter is send with null
        if (sendAnalytics == false)
            return;
#if USE_SOLARENGINE
        FinzSolarEngineAnalyticsManager.instance.PaidAdAnalytics(adString, adInfo);
#endif
#if USE_FACEBOOK
        Dictionary<string, object> additionalParamsFb = new Dictionary<string, object>();
        additionalParamsFb.Add(AppEventParameterName.Currency, "USD");
        FB.LogAppEvent("AdImpression", (float)adInfo.Revenue, additionalParamsFb);
#endif
#if USE_FIREBASE
        double revenue = adInfo.Revenue;
        var impressionParameters = new[]
        {
                     new Parameter("ad_platform", "AppLovin"),
                     new Parameter("ad_source", adInfo.NetworkName),
                     new Parameter("ad_unit_name", adInfo.AdUnitIdentifier),
                     new Parameter("ad_format", adInfo.AdFormat),
                     new Parameter("value", revenue),
                     new Parameter("currency", "USD"), // All AppLovin revenue is sent in USD
                };
        FirebaseAnalytics.LogEvent("ad_impression", impressionParameters);

#if USE_APPSFLYER
        //--------AppsFlyer AdRevenue Events--------
        Dictionary<string, string> dic = new Dictionary<string, string>();
        dic.Add("ad_unit_name", adInfo.AdUnitIdentifier);
        dic.Add("ad_format", adInfo.AdFormat);
        AppsFlyerSDK.AppsFlyerAdRevenue.logAdRevenue(adInfo.NetworkName, AppsFlyerSDK.AppsFlyerAdRevenueMediationNetworkType.AppsFlyerAdRevenueMediationNetworkTypeApplovinMax, revenue, "USD", dic);

#endif
#if USE_APPSFLYER_6_15
        Dictionary<string, string> additionalParams = new Dictionary<string, string>();

        additionalParams.Add(AdRevenueScheme.AD_UNIT, adInfo.AdUnitIdentifier);
        additionalParams.Add(AdRevenueScheme.AD_TYPE, adInfo.AdFormat);
        var logRevenue = new AFAdRevenueData(adInfo.NetworkName, MediationNetwork.ApplovinMax, "USD", (double)adInfo.Revenue);
        AppsFlyer.logAdRevenue(logRevenue, additionalParams);
#endif
#endif
        if (FinzCustomEventsManager.instance != null)
        {
            FinzCustomEventsManager.instance.updateCustomEvents(revenue);
        }
#if USE_BYTEBREW

        if (FinzByteBrewAnalyticsManager.instance != null
            && adInfo != null)
        {
            if (adString.ToLower().Contains("reward"))
            {
                FinzByteBrewAnalyticsManager.instance.RewardPaidAdImpression("max", adInfo.NetworkName, revenue);
            }
            else if (adString.ToLower().Contains("inter"))
            {
                FinzByteBrewAnalyticsManager.instance.InterstitialPaidAdImpression("max", adInfo.NetworkName, revenue);
            }
            else
            {

            }
        }
#endif
    }

#endif

#if USE_ADMOB_PAID_EVENT
    /// <summary>
    /// The ad_format of an AdMob impression, in AppLovin MAX's words (BANNER, MREC, INTER, REWARDED,
    /// REWARDED_INTER) plus APP_OPEN, from the ad type the AdMob controller passes (e.g. "OPEN_AD", "BANNER_ADMOB").
    /// </summary>
    static string AdMobFormat(string adString)
    {
        string s = (adString ?? "").ToUpperInvariant();
        if (s.Contains("OPEN")) return "APP_OPEN";
        if (s.Contains("REWARDED_INTER")) return "REWARDED_INTER";
        if (s.Contains("REWARD")) return "REWARDED";
        if (s.Contains("INTER")) return "INTER";
        if (s.Contains("MREC")) return "MREC";
        if (s.Contains("BANNER")) return "BANNER";
        if (s.Contains("STATIC")) return "STATIC";
        return string.IsNullOrEmpty(s) ? "UNKNOWN" : s;
    }

    public void PaidAdAnalytics(string adString, ResponseInfo info, GoogleMobileAds.Api.AdValue adValue)
    {
        // if adcontroller is not intialized or analytics are not enabled from user or any args or parameter is send with null
        if (!sendAnalytics || info == null || adValue == null)
            return;

#if USE_SOLARENGINE
        FinzSolarEngineAnalyticsManager.instance.PaidAdAnalytics(adString,info,adValue);
#endif

#if USE_FIREBASE
        decimal currentImpressionRevenue = (decimal)(adValue.Value / Mathf.Pow(10, 6));
        Debug.Log("currentImpressionRevenue    " + currentImpressionRevenue);
        decimal previousTroasCache = Decimal.Parse(getAdValue(adString), System.Globalization.NumberStyles.Float);
        Debug.Log("previousTroasCache    " + previousTroasCache);
        decimal currentTroasCache = (decimal)(previousTroasCache + currentImpressionRevenue);
        Debug.Log("currentTroasCache    " + currentTroasCache);

            try
            {



                FirebaseAnalytics.LogEvent("ad_impression", // sending Paid events details to Firebase
                new Parameter("value", (double)currentTroasCache),
                new Parameter("currency", "" + adValue.CurrencyCode.ToString()),
                new Parameter("precision", "" + adValue.Precision.ToString()),
                new Parameter("network", "" + info.GetMediationAdapterClassName().ToString()),
                // Same names and format values as the AppLovin MAX impressions, so both can be grouped together.
                new Parameter("ad_platform", "AdMob"),
                new Parameter("ad_format", AdMobFormat(adString))
                );

                setAdValue(adString, "0");


#if USE_FACEBOOK
                Dictionary<string, object> additionalParamsFb = new Dictionary<string, object>();
                additionalParamsFb.Add(AppEventParameterName.Currency, "USD");
                FB.LogAppEvent("AdImpression", (float)currentTroasCache, additionalParamsFb);
#endif

            }
            catch (Exception e)
            {
                Debug.Log(e);
            }
     



#endif
#if USE_APPSFLYER
                //--------AppsFlyer AdRevenue Events--------


                Dictionary<string, string> dic = new Dictionary<string, string>();
                dic.Add("ad_unit_name", info.GetLoadedAdapterResponseInfo()?.AdSourceInstanceName ?? "");
                dic.Add("ad_format", adString);
                AppsFlyerSDK.AppsFlyerAdRevenue.logAdRevenue(info.GetMediationAdapterClassName().ToString(), AppsFlyerSDK.AppsFlyerAdRevenueMediationNetworkType.AppsFlyerAdRevenueMediationNetworkTypeGoogleAdMob, adValue.Value / 1000000d, adValue.CurrencyCode.ToString(), dic); // AdValue.Value is in micro-units
#endif
#if USE_APPSFLYER_6_15
                //--------AppsFlyer AdRevenue Events--------


                Dictionary<string, string> additionalParams = new Dictionary<string, string>();

                additionalParams.Add(AdRevenueScheme.AD_UNIT, info.GetLoadedAdapterResponseInfo()?.AdSourceInstanceName ?? "");
                additionalParams.Add(AdRevenueScheme.AD_TYPE, adString);
                var logRevenue = new AFAdRevenueData(info.GetMediationAdapterClassName().ToString(), MediationNetwork.GoogleAdMob, adValue.CurrencyCode.ToString(), adValue.Value / 1000000d); // AdValue.Value is in micro-units
                AppsFlyer.logAdRevenue(logRevenue, additionalParams);
#endif
#if USE_BYTEBREW

                if (FinzByteBrewAnalyticsManager.instance != null
                    && info != null
                    && adValue != null)
                {
                    if (adString.ToLower().Contains("reward"))
                    {
                        FinzByteBrewAnalyticsManager.instance.RewardPaidAdImpression("Google", "admob", (double)currentImpressionRevenue);
                    }
                    else if (adString.ToLower().Contains("inter"))
                    {
                        FinzByteBrewAnalyticsManager.instance.InterstitialPaidAdImpression("Google", "admob", (double)currentImpressionRevenue);
                    }
                    else
                    {

                    }
                }
#endif
    } // Paid events Admob

#endif

    #region Playerpref

    private void setAdValue(string str, string val)
    {
        PlayerPrefs.SetString("tROAS" + str, val); // Saving Troas values
    }

    private string getAdValue(string str)
    {
        return PlayerPrefs.GetString("tROAS" + str, "0"); // Getting Troas values
    }



    #endregion

    #endregion

    #endregion
    // Firebase Remote Config
    #region Remote Configurations


    #region Remote Config 

    private void SetupPluginRemoteData()
    {
        if (GetComponent<DeviceSettingsManager>() == null)
        {
            return;
        }
        AdsSettings adsettings = GetComponent<DeviceSettingsManager>()._adsSettings;
        if (adsettings != null)
        {
            remote_adsSettings = new FirebaseRemoteData();
            remote_adsSettings.type = FirebaseRemoteData.DataType.JSON;
            remote_adsSettings.name = "Device_Settings";
            remote_adsSettings.DefaultValue_Json = JsonUtility.ToJson(adsettings.deviceSettings);
            remote_adsSettings.onFetched = new RemoteEvent();
            remote_adsSettings.onFetched.RemoveAllListeners();
            remote_adsSettings.onFetched.AddListener(OnFetchAdsSettings);
            if (string.IsNullOrEmpty(remote_adsSettings.DefaultValue_Json) == false)
            {
                remote_Data.Add(remote_adsSettings);
                Debug.LogFormat("Defaul Device Json Settings {0}", remote_adsSettings.DefaultValue_Json);
            }
            else
                Debug.LogErrorFormat("Json Devices Formatting Failed", remote_adsSettings.DefaultValue_Json);


            remote_LowEndDevices = new FirebaseRemoteData();
            remote_LowEndDevices.name = "LowEndDevices";
            remote_LowEndDevices.type = FirebaseRemoteData.DataType.JSON;
            remote_LowEndDevices.DefaultValue_Json = JsonUtility.ToJson(adsettings.lowEndDevices);
            remote_LowEndDevices.onFetched = new RemoteEvent();
            remote_LowEndDevices.onFetched.RemoveAllListeners();
            remote_LowEndDevices.onFetched.AddListener(OnFetchLowEndDevicesSettings);
            if (string.IsNullOrEmpty(remote_LowEndDevices.DefaultValue_Json) == false)
            {
                remote_Data.Add(remote_LowEndDevices);
                Debug.LogFormat("Defaul Low End Json Settings {0}", remote_LowEndDevices.DefaultValue_Json);
            }
            else
                Debug.LogErrorFormat("Json Low End Formatting Failed", remote_LowEndDevices.DefaultValue_Json);
        }

    }


    public void FetchFireBase()
    {
#if USE_REMOTE_CONFIG && USE_FIREBASE
        try
        {
            FetchDataAsync();
        }
        catch (Exception e)
        {
            Debug.Log(e.Message);
        }

#else
        if (OnRemoteConfigInitialized != null)
            OnRemoteConfigInitialized.Invoke();

#endif
    }
#if USE_REMOTE_CONFIG && USE_FIREBASE
    private Task FetchDataAsync()
    {

        System.Threading.Tasks.Task fetchTask =
        Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.FetchAsync(
            TimeSpan.Zero);
        return fetchTask.ContinueWithOnMainThread(FetchComplete);

    }
#endif
#if USE_REMOTE_CONFIG && USE_FIREBASE
    // Invoke() can only call parameterless methods, so the old Invoke("FetchComplete", 10f) retries never ran.
    // This retries the fetch itself, at most 5 times.
    private int remoteConfigFetchRetries = 0;
    private void RetryRemoteConfigFetch()
    {
        if (remoteConfigFetchRetries >= 5) return;
        remoteConfigFetchRetries++;
        FetchDataAsync();
    }

    private void FetchComplete(Task fetchTask)
    {


        try
        {
            if (fetchTask.IsCanceled)
            {
                Debug.Log("Fetch canceled.");
                Invoke(nameof(RetryRemoteConfigFetch), 10f);

            }
            else if (fetchTask.IsFaulted)
            {
                Debug.Log("Fetch encountered an error.");
                Invoke(nameof(RetryRemoteConfigFetch), 10f);

            }
            else if (fetchTask.IsCompleted)
            {
                Debug.Log("Fetch completed successfully!");

            }


            var info = Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.Info;
            switch (info.LastFetchStatus)
            {
                case Firebase.RemoteConfig.LastFetchStatus.Success:
                    Firebase.RemoteConfig.FirebaseRemoteConfig.DefaultInstance.ActivateAsync()
                    .ContinueWithOnMainThread(task =>
                    {
                        Debug.Log(String.Format("Remote data loaded and ready (last fetch time {0}).", info.FetchTime));
                    });
                    OnRemoteDataFetched();
                    if (OnRemoteConfigInitialized != null)
                        OnRemoteConfigInitialized.Invoke();
                    break;
                case Firebase.RemoteConfig.LastFetchStatus.Failure:

                    Debug.Log(AdConstants.Colorize("Firebase Local Json Activated", "Red", true));

                    // On failed
                    if (OnRemoteConfigInitialized != null)
                        OnRemoteConfigInitialized.Invoke();
                    switch (info.LastFetchFailureReason)
                    {
                        case Firebase.RemoteConfig.FetchFailureReason.Error:
                            Debug.Log("Fetch failed for unknown reason");
                            break;
                        case Firebase.RemoteConfig.FetchFailureReason.Throttled:
                            Debug.Log("Fetch throttled until " + info.ThrottledEndTime);
                            break;
                    }
                    Invoke("FetchFireBase", 10f);
                    break;
                case Firebase.RemoteConfig.LastFetchStatus.Pending:
                    Debug.Log("Latest Fetch call still pending.");
                    break;
            }
        }
        catch (Exception e)
        {
            Debug.Log(e.Message);
        }

    }
#endif

    #endregion

#if USE_REMOTE_CONFIG && USE_FIREBASE

    private void OnRemoteDataFetched()
    {
        try
        {
            IDictionary<string, ConfigValue> fetchValue = FirebaseRemoteConfig.DefaultInstance.AllValues;

            foreach (var item in fetchValue)
            {

                for (int i = 0; i < remote_Data.Count; i++)
                {

                    if (remote_Data[i].name.Contains(item.Key))
                    {
                        switch (remote_Data[i].type)
                        {
                            case FirebaseRemoteData.DataType.NUMBER:

                                //Debug.Log(string.Format("Name: {0} Value: {1}", item.Key, item.Value.DoubleValue));
                                remote_Data[i].DefaultValue_Number = (int)item.Value.DoubleValue;

                                break;

                            case FirebaseRemoteData.DataType.STRING:

                                //Debug.Log(string.Format("Name: {0} Value: {1}", item.Key, item.Value.StringValue));
                                remote_Data[i].DefaultValue_String = item.Value.StringValue;

                                break;

                            case FirebaseRemoteData.DataType.BOOLEAN:

                                //Debug.Log(string.Format("Name: {0} Value: {1}", item.Key, item.Value.BooleanValue));
                                remote_Data[i].DefaultValue_Boolean = item.Value.BooleanValue;

                                break;

                            case FirebaseRemoteData.DataType.JSON:

                                //Debug.Log(string.Format("Name: {0} Value: {1}", item.Key, item.Value.StringValue));
                                remote_Data[i].DefaultValue_Json = item.Value.StringValue;

                                break;
                        }
                        // Calling the Callback with updated data 
                        if (remote_Data[i].onFetched != null)
                            remote_Data[i].onFetched.Invoke(remote_Data[i]);
                    }
                }
            }


            if (AdController.instance)
                AdController.instance.OnFirebaseCompleteFetching(fetchValue); // Calling delegate method for user firebase cusstom remote config data
            Debug.Log(AdConstants.Colorize("Custom Firebase Fetched", "Green", true));
        }
        catch (Exception e)
        {
            Debug.Log(e.Message);

            Debug.Log(AdConstants.Colorize("Firebase Local Json Activated Reason:" + e.Message, "Red", true));



        }

    }
#endif





    #endregion

    #region Remote Methods

    public void OnFetchAdsSettings(FirebaseRemoteData data)
    {
        Debug.Log(AdConstants.Colorize("Android Ads Settings Fetched Sucessfully Data: " + data.DefaultValue_Json, "Green", true));
        GetComponent<DeviceSettingsManager>().deviceSettingsJson = data.DefaultValue_Json;
    }

    public void OnFetchLowEndDevicesSettings(FirebaseRemoteData data)
    {
        Debug.Log(AdConstants.Colorize("Low End Devices Ads Settings Fetched Sucessfully Data: " + data.DefaultValue_Json, "Green", true));

    }



    #endregion

    #region Generic Funtions
    /// <summary>
    /// Log an event with no parameters. Useful for event with no subsates. like user login event
    /// </summary>
    ///
#if USE_FIREBASE
    public void SendCustomEvent(string eventName)
    {
        if (sendAnalytics == false)
            return;

        FirebaseAnalytics.LogEvent(eventName);

    }
#endif
    /// <summary>
    /// Send Custom event to firebase with parameter whoes value is in floating point. Useful for event like Level progress.
    /// </summary>
#if USE_FIREBASE
    public void SendCustomEvent(string eventName, string parameterName, float parameterValue)
    {
        if (sendAnalytics == false)
            return;

        FirebaseAnalytics.LogEvent(eventName, parameterName, parameterValue);

    }
#endif
    /// <summary>
    /// Send Custom event to firebase with parameter whoes value is in integer. Like Score Event
    /// </summary>
#if USE_FIREBASE
    public void SendCustomEvent(string eventName, string parameterName, int parameterValue)
    {
        if (sendAnalytics == false)
            return;

        FirebaseAnalytics.LogEvent(eventName, parameterName, parameterValue);

    }
#endif
    /// <summary>
    /// Send Custom event to firebase with parameter whoes value is in string. Like PowerUp useage etc. 
    /// </summary>
    /// <param name="eventName">The name of the parameter you want to send. Like First_PowerUp</param>
    /// <param name="parameterValue">The value / state of the parameter you want to send. Like PowerUp_Used</param>
    /// <param name="parameterHeading">The heading for the all the value / states that may exist. Like State</param>
#if USE_FIREBASE
    public void SendCustomEvent(string eventName, string parameterHeading, string parameterValue = "state")
    {
        if (sendAnalytics == false)
            return;

        FirebaseAnalytics.LogEvent(eventName, parameterHeading, parameterValue);

    }
#endif

    /// <summary>
    /// Log an event with multiple parameters, passed as a struct. Useful for event with subSates. like LevelUp Event with following one or more parameters
    /// new Parameter(FirebaseAnalytics.ParameterLevel, 5),
    /// new Parameter(FirebaseAnalytics.ParameterCharacter, "mrspoon"),
    /// new Parameter("hit_accuracy", 3.14f)};
    /// </summary>
    ///
#if USE_FIREBASE
    public void SendCustomEvent(string eventName, Parameter[] parameters)
    {
        if (sendAnalytics == false)
            return;
   
        FirebaseAnalytics.LogEvent(eventName, parameters);

    }
#endif
    #endregion

    #region Inapp

    // string price = args.purchasedProduct.metadata.localizedPrice.ToString();
    //  string currency = args.purchasedProduct.metadata.isoCurrencyCode;
    public void appsflyerInappPurchaseEvent(string currency, string revenue)
    {

#if USE_APPSFLYER
        Dictionary<string, string> purchaseEvent = new Dictionary<string, string>();
        purchaseEvent.Add(AFInAppEvents.CURRENCY, currency);
        purchaseEvent.Add(AFInAppEvents.REVENUE, revenue);
        purchaseEvent.Add(AFInAppEvents.QUANTITY, "1");
        purchaseEvent.Add(AFInAppEvents.CONTENT_TYPE, "category_a");
        AppsFlyer.sendEvent(AFInAppEvents.PURCHASE, purchaseEvent);

#endif
    }
    #endregion


}
