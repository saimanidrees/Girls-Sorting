using System;
using System.Collections;
using FinzAdmobOpenAds;
#if USE_ADMOB_OPEN_AD_8_5
using GoogleMobileAds.Api;
#endif
using UnityEngine;

public class AppOpenAdManager
{
    private static AppOpenAdManager instance;


#if USE_ADMOB_OPEN_AD_8_5

   
    private AppOpenAd ad;

    private DateTime loadTime;

    private bool isShowingAd = false;

    public bool showFirstOpen = false;

    public static bool ConfigOpenApp = true;
    public static bool ConfigResumeApp = true;

    public static bool hasDisplayedFirstAd = false;

   

    public static AppOpenAdManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = new AppOpenAdManager();
            }

            return instance;
        }
    }

    private bool IsAdAvailable
    {
        get
        {
            return

            ad != null && (System.DateTime.UtcNow - loadTime).TotalHours < 4;

        }
    }

    private int tierIndex = 1;

    // Stops every resume from starting another tier cascade while one is still in flight. The 60s expiry
    // means a load callback that never arrives can't block loading for the rest of the session.
    private bool isLoadingAd = false;
    private DateTime loadStartedAt;

    /// <summary>Loads an App Open ad now unless one is ready or already loading (the connection just came back).</summary>
    public void LoadIfMissing()
    {
        if (!IsAdAvailable && AdConstants.shouldDisplayAds()) LoadAd();
    }

    public void LoadAd()
    {

        // if (IAP_AD_REMOVED)
        //     return;

        if (isLoadingAd && (DateTime.UtcNow - loadStartedAt).TotalSeconds < 60) return;

        tierIndex = 1;
        LoadAOA();
    }

    public void LoadAOA()
    {
        isLoadingAd = true;
        loadStartedAt = DateTime.UtcNow;

        string id = AdsIds.AppOpenAdTier1();
        if (tierIndex == 2)
            id = AdsIds.AppOpenAdTier2();
        else if (tierIndex == 3)
            id = AdsIds.AppOpenAdTier3();

        // Debug.LogError($"Start request Open App Ads: Tier{tierIndex}- ID:{id}");
        AdRequest request = new AdRequest();
        
        AppOpenAd.Load(id, request, ((appOpenAd, error) =>
        {
            if (error != null)
            {
                // Handle the error.
                // Debug.Log, not LogFormat: an interpolated message containing '{' would throw a FormatException and abort the tier cascade.
                Debug.Log(
                    $"Failed to load AOA tier {tierIndex} - id: {id}. Reason: {error.GetMessage()}");
                tierIndex++;
                if (tierIndex <= 3)
                    LoadAOA();
                else
                {
                    tierIndex = 1;
                    isLoadingAd = false;
                }
                return;
            }

            isLoadingAd = false;

            //Debug.LogError(AppOpenAdLauncher.Instance != null);
            //Debug.LogError(AppOpenAdLauncher.Instance.showShowOpenAdOnOpen;
            if (ad != null && ad != appOpenAd)
            {
                try { ad.Destroy(); } catch (Exception) { /* the previous (expired) ad is already unusable */ }
            }
            ad = appOpenAd;
            tierIndex = 1;
            loadTime = DateTime.UtcNow;
            if (AppOpenAdLauncher.Instance!=null&&AppOpenAdLauncher.Instance.showShowOpenAdOnOpen && ConfigOpenApp)
            {
                //  Debug.LogError("LoadAppOpenAd show");
                ShowAdIfAvailable();
                AppOpenAdLauncher.Instance.showShowOpenAdOnOpen = false;
            }
        }));
    }
    public void ShowAdIfAvailable()
    {

      //  Debug.LogError("call 1");
        if (!AdConstants.shouldDisplayAds())
        {
            // Debug.Log("shouldDisplayAds");
            return;
        }
        // Never show over / right after another full-screen ad (interstitial, rewarded, App Open).
        if (!AppOpenGuard.AllowsShow("AdMob App Open"))
        {
            return;
        }
        //Debug.Log($"BILLI : Trying to ShowOpenAd AppOpenAdLauncher");
        Debug.Log("BILLI : IsAdAvailable" + IsAdAvailable + "isShowingAd" + isShowingAd);
        if (!IsAdAvailable || isShowingAd)
        {
            if (!IsAdAvailable)
            {
                LoadAd();
            }
            return;
        }
        // Unsubscribe first so repeated attempts on the same cached ad never stack handlers.
        ad.OnAdFullScreenContentClosed -= HandleAdDidDismissFullScreenContent;
        ad.OnAdFullScreenContentFailed -= HandleAdFailedToPresentFullScreenContent;
        ad.OnAdFullScreenContentOpened -= HandleAdDidPresentFullScreenContent;
        ad.OnAdImpressionRecorded -= HandleAdDidRecordImpression;
        ad.OnAdPaid -= HandlePaidEvent;

        ad.OnAdFullScreenContentClosed += HandleAdDidDismissFullScreenContent;
        ad.OnAdFullScreenContentFailed += HandleAdFailedToPresentFullScreenContent;
        ad.OnAdFullScreenContentOpened += HandleAdDidPresentFullScreenContent;
        ad.OnAdImpressionRecorded += HandleAdDidRecordImpression;
        ad.OnAdPaid += HandlePaidEvent;
        Debug.Log("BILLI : === Show AOA ===");
        if (FinzAnalysisManager.Instance)
        {
            FinzAnalysisManager.Instance?.AdAnalysis(AdController.AdType.OPEN_AD);
        }
        isShowingAd = true; // set before Show() so a second trigger can't start another one
        ad.Show();


    }

    private void HandleAdDidDismissFullScreenContent()
    {

        // Debug.LogError("Closed app open ad");
        // Set the ad to null to indicate that AppOpenAdManager no longer has another ad to show.
        ad = null;
        isShowingAd = false;
        AppOpenGuard.AdClosed();
        LoadAd();
    }

    private void HandleAdFailedToPresentFullScreenContent(AdError adError)
    {

        Debug.LogFormat("Failed to present the ad (reason: {0})", adError.GetMessage());
        // Set the ad to null to indicate that AppOpenAdManager no longer has another ad to show.
        ad = null;
        isShowingAd = false;
        LoadAd();
    }

    private void HandleAdDidPresentFullScreenContent()
    {

        //Debug.LogError("Displayed app open ad");
        isShowingAd = true;
        AppOpenGuard.AdOpened();
    }

    private void HandleAdDidRecordImpression()
    {

        //Debug.LogError("Recorded ad impression");
    }

    private void HandlePaidEvent(AdValue args)
    {

#if USE_ADMOB_PAID_EVENT
#if USE_ADMOB_OPEN_AD_8_5
        if (FinzAnalysisManager.Instance && ad != null)
            FinzAnalysisManager.Instance.PaidAdAnalytics(AdController.AdType.OPEN_AD.ToString(), ad.GetResponseInfo(), args);
#endif
#endif

        Debug.LogFormat("Received paid event. (currency: {0}, value: {1}",
                args.CurrencyCode, args.Value);
    }
#endif

  

}