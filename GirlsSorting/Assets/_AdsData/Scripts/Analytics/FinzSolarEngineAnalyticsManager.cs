using UnityEngine;

#if USE_SOLARENGINE
using SolarEngine;
#endif

public class FinzSolarEngineAnalyticsManager : MonoBehaviour
{

    public static FinzSolarEngineAnalyticsManager instance = null;
   [SerializeField] private string appId = "";

 [SerializeField] private bool isSdkInitialized = false;

    private void Awake()
    {
        instance = this;
        isSdkInitialized = false;
#if USE_SOLARENGINE
        SolarEngine.Analytics.preInitSeSdk(appId);
#endif
        InitSolarEngine();
    }

    public void InitSolarEngine()
    {
        if (isSdkInitialized)
        {
            return;
        }
        Debug.Log("----Solar Engine SDK Initialization call ------");
#if USE_SOLARENGINE
        SEConfig seConfig = new SEConfig();
        seConfig.logEnabled = false;
        seConfig.isDebugModel = false;
        seConfig.initCompletedCallback = onInitCallback;
        SolarEngine.Analytics.initSeSdk(appId, seConfig);
#endif
    }
    private void onInitCallback(int code)
    {
        if (code == 0)
        {
            isSdkInitialized = true;
            Debug.Log("----Solar Engine SDK Initialization Complete ------");
        }
        else if (code == 101)
        {
            Invoke("InitSolarEngine", 10f);
            Debug.LogError("----Solar Engine failed Initialization failed, as pre-initialization is not called ------");
        }
        else if (code == 102)
        {
            Invoke("InitSolarEngine", 10f);
            Debug.LogError("----Solar Engine failed Initialization failed, due to illegal appkey ------");
        }
        else if (code == 103)
        {
            Invoke("InitSolarEngine", 10f);
            Debug.LogError("----Solar Engine failed Initialization failed, due to null context (Android only) ------");
        }
        else if (code == 104)
        {
            Invoke("InitSolarEngine", 10f);
            Debug.LogError("----Solar Engine failed Initialization failed, due to missing distinct_id (Android only) ------");
        }
    }



#if USE_IS
    public void PaidAdAnalytics(IronSourceImpressionData impressionData)
    {
#if USE_SOLARENGINE
        if (impressionData != null)
        {
            AdConstants.DebugGreen("-------- IS Paid Ad Evemt " + impressionData.adFormat + " " + impressionData.instanceName);
        }
        int adtype = 3;
        if (impressionData.adFormat.ToLower().Contains("banner"))
        {
            adtype = 5;
        }
        else if (impressionData.adFormat.ToLower().Contains("rewarded"))
        {
            adtype = 1;
        }
        else if (impressionData.adFormat.ToLower().Contains("interstitial"))
        {
            adtype = 3;
        }
        else {

        }
        ImpressionAttributes impressionAttributes = new ImpressionAttributes();
        impressionAttributes.ad_platform = impressionData.adNetwork;
        impressionAttributes.ad_id = impressionData.mediationAdUnitId;
        impressionAttributes.ad_type = adtype;
        impressionAttributes.ad_ecpm = (impressionData.revenue.Value*1000);
        impressionAttributes.currency_type = "USD";
        impressionAttributes.mediation_platform = "IS";//Please input the mediation platform you're using.
        impressionAttributes.is_rendered = true;
        SolarEngine.Analytics.trackAdImpression(impressionAttributes);
#endif

    }
#endif



#if USE_ADMOB_PAID_EVENT
    public void PaidAdAnalytics(string adString, GoogleMobileAds.Api.ResponseInfo info, GoogleMobileAds.Api.AdValue adValue)
    {

#if USE_SOLARENGINE
        if (info != null && adValue != null)
        {
            Debug.Log("-------- GP Paid Ad Evemt " + adString);
        }



        int adtype = 3;
        if (adString.ToLower().Contains("banner"))
        {
            adtype = 5;
        }
        else if (adString.ToLower().Contains("reward"))
        {
            adtype = 1;
        }
        else if (adString.ToLower().Contains("interstitial"))
        {
            adtype = 3;
        }
        else if (adString.ToLower().Contains("mrec"))
        {
            adtype = 10;
        }
        else
        {
            adtype = 0;
        }
        ImpressionAttributes impressionAttributes = new ImpressionAttributes();
        impressionAttributes.ad_platform = info.GetLoadedAdapterResponseInfo().AdSourceName;
        impressionAttributes.ad_id = info.GetLoadedAdapterResponseInfo().AdSourceInstanceId;
        impressionAttributes.ad_type = adtype;
        impressionAttributes.ad_ecpm = adValue.Value/1000;
        impressionAttributes.currency_type = "USD";
        impressionAttributes.mediation_platform = "admob";//Please input the mediation platform you're using.
        impressionAttributes.is_rendered = true;
        SolarEngine.Analytics.trackAdImpression(impressionAttributes);


#endif
    } // Paid events Admob
#endif



#if USE_MAX
    public void PaidAdAnalytics(string adString, MaxSdkBase.AdInfo adInfo)
    {
#if USE_SOLARENGINE
        int adtype = 3;
        if (adString.ToLower().Contains("banner"))
        {
            adtype = 5;
        }
        else if (adString.ToLower().Contains("reward"))
        {
            adtype = 1;
        }
        else if (adString.ToLower().Contains("interstitial"))
        {
            adtype = 3;
        }
        else if (adString.ToLower().Contains("mrec"))
        {
            adtype = 10;
        }
        else
        {
            adtype = 0;
        }
     
        ImpressionAttributes impressionAttributes = new ImpressionAttributes();
        impressionAttributes.ad_platform = adInfo.NetworkName;
        impressionAttributes.ad_id = adInfo.AdUnitIdentifier;
        impressionAttributes.ad_type = adtype;
        impressionAttributes.ad_ecpm = adInfo.Revenue*1000;
        impressionAttributes.currency_type = "USD";
        impressionAttributes.mediation_platform = "max";//Please input the mediation platform you're using.
        impressionAttributes.is_rendered = true;
        SolarEngine.Analytics.trackAdImpression(impressionAttributes);
#endif

    }
#endif


    }

