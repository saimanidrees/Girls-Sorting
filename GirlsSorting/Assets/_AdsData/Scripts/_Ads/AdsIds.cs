
using UnityEngine;
public static class AdsIds
{
    #if USE_MAX
    public static string SDKKey()
    {
        #if UNITY_ANDROID
            return "VTCD1lu3AeRCH0n3OhKA2DfisH431CuWm5lnrcr_GGBXHzbfewrh8UO-mS2nfwIP_2Aqe_qvG_RXy1Cby1I4Vg";
        #elif UNITY_IOS
            return "VTCD1lu3AeRCH0n3OhKA2DfisH431CuWm5lnrcr_GGBXHzbfewrh8UO-mS2nfwIP_2Aqe_qvG_RXy1Cby1I4Vg";
        #else
            return "";
        #endif
    }
    public static string InterstitialAdUnitId()
    {
        #if UNITY_ANDROID
            return "18cafcfa67beab1f";
        #elif UNITY_IOS
            return "f0fb3f6f161db5c2";
        #else
            return "";
        #endif
    }
    public static string RewardedAdUnitId()
    {
        #if UNITY_ANDROID
            return "d842951e9fe12a48";
        #elif UNITY_IOS
            return "80bb048a85d62985";
        #else
            return "";
        #endif
    }
    public static string BannerAdUnitId()
    {
        #if UNITY_ANDROID
            return "76f4f1dbab1c313a";
        #elif UNITY_IOS
            return "bbf56def479aa90d";
        #else
            return "";
        #endif
    }
    public static string MRECBannerAdUnitId()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "72976717a8cbb48a";
        #else
            return "";
        #endif
    }

    #if USE_MAX && THREE_TIER_INTER
    public static string InterstitialAdUnitIdTier1()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "";
        #else
            return "";
        #endif
    }
    public static string InterstitialAdUnitIdTier2()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "";
        #else
            return "";
        #endif
    }
    public static string InterstitialAdUnitIdTier3()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "";
        #else
            return "";
        #endif
    }
    #endif

    #if USE_MAX && USE_MAX_OPENADS
    public static string AppOpenAdUnitId_MAX()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "dfe56438afbc64c9";
        #else
            return "";
        #endif
    }
    #endif
    #endif

    #if  USE_ADMOB_SIMPLE_BANNER
    public static string BannerAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

       #if  USE_ADMOB_MREC_BANNER
    public static string MrecAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

           #if  USE_ADMOB_STATIC_AD
    public static string StaticAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

       #if  USE_ADMOB_INTERSITITIAL_AD
    public static string InterstitialAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

       #if  USE_ADMOB_REWARD_AD
    public static string RewardAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

       #if  USE_ADMOB_REWARD_INTERSITITIAL_AD
    public static string RewardIntersititialAdUnitIdAdmob()
    {
        #if UNITY_ANDROID
            return "";
        #elif UNITY_IOS
            return "ec6805c550a1dd8d";
        #else
            return "";
        #endif
    }
    #endif

    #if USE_ADMOB_OPEN_AD_8_5
    public static string AppOpenAdTier1()
    {
        #if UNITY_ANDROID
            return "ca-app-pub-4921234158243313/7714296809";
        #elif UNITY_IOS
            return "ca-app-pub-4921234158243313/8787860970";
        #else
            return "";
        #endif
    }
    public static string AppOpenAdTier2()
    {
        #if UNITY_ANDROID
            return "ca-app-pub-4921234158243313/4479748479";
        #elif UNITY_IOS
            return "ca-app-pub-4921234158243313/8162557901";
        #else
            return "";
        #endif
    }
    public static string AppOpenAdTier3()
    {
        #if UNITY_ANDROID
            return "ca-app-pub-4921234158243313/7892379873";
        #elif UNITY_IOS
            return "ca-app-pub-4921234158243313/7970986216";
        #else
            return "";
        #endif
    }
    #endif
}