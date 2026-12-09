using System;
using System.Collections;
using System.Collections.Generic;
#if USE_FIREBASE && USE_REMOTE_CONFIG
using Firebase.RemoteConfig;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;

public class PluginCallbacksTest : MonoBehaviour
{
    public static PluginCallbacksTest instance;
    public GameObject reward = null;
    public GameObject noReward = null;
    // Property to access the instance
    public static PluginCallbacksTest Instance
    {
        get
        {
            if (instance == null)
            {
                Debug.LogError("PluginCallbacksTest instance is null. Make sure the instance is initialized before accessing it.");
            }

            return instance;
        }
    }
    public string dummyRemoteKey;
    public int dummyDefaultRemoteValue;
    public void Awake()
    {

        // Ensure that only one instance of the singleton class exists
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
        }
        else
        {
            instance = this;
            DontDestroyOnLoad(this);
        }
        HideToasts();
    }

    private void OnEnable()
    {
        AdController.gaveRewardMethod += EarnedReward;
        //AdController.loadNextScene += LoadScene;

        AdController.noRewardedVideoMethod += NoRewardedVideo; //AdController.noVideoDialogMethod += noVideoDialog;
        AdController.cancelRewardedAdMethod += CancelRewardedAd;

        AdController.reviewDialogMethod += promptReviewDialog;

#if USE_FIREBASE && USE_REMOTE_CONFIG
        AdController.onFirebaseRemoteConfigSuccess += OnRemoteDataFetched;
#endif
        //AdController.crossPromotiongMethod += ShowCrossPromotions;
    }

    private void OnDisable()
    {
        AdController.gaveRewardMethod -= EarnedReward;

        AdController.noRewardedVideoMethod -= NoRewardedVideo;  //    AdController.noVideoDialogMethod -= noVideoDialog;
        AdController.cancelRewardedAdMethod -= CancelRewardedAd;

        AdController.reviewDialogMethod -= promptReviewDialog;

#if USE_FIREBASE && USE_REMOTE_CONFIG

        AdController.onFirebaseRemoteConfigSuccess -= OnRemoteDataFetched;
#endif
    }

    public void EarnedReward()
    {
        Debug.Log("========== Earned Reward =================");
        ShowToast(reward);
    }


    public void CancelRewardedAd()
    {
        Debug.Log("========== Cancel Reward =================");
    }

    public void NoRewardedVideo()
    {
        // will ad gave reward logic here.
        Debug.Log("=========================================================== No Rewards===========================================================");
        ShowToast(noReward);

    }

    public void promptReviewDialog()
    {
        if (AdConstants.shouldDisplayRateMenu())
        {
            Debug.Log("Rate event called");
            if (Screen.orientation == ScreenOrientation.Portrait)
                Instantiate(Resources.Load("PotraitNativeAndroidRateDialogMenu"));
            else
                Instantiate(Resources.Load("NativeAndroidRateDialogMenu"));

            if (AdController.instance)
                AdController.instance.DestroyBannerAd(AdController.BannerAdTypes.MREC_BANNER);
        }

    }

    private void OnRemoteDataFetched(
#if USE_FIREBASE && USE_REMOTE_CONFIG
        IDictionary<string, ConfigValue> fetchValue
#endif
        )

    {

        Debug.Log("==============> Firebase Data Fetched => User Side <==============");
        try
        {
#if USE_FIREBASE && USE_REMOTE_CONFIG
            fetchValue = FirebaseRemoteConfig.DefaultInstance.AllValues;

            foreach (var item in fetchValue)
            {
                if (dummyRemoteKey.Contains(item.Key))
                {
                    dummyDefaultRemoteValue = (int)item.Value.DoubleValue;
                }
            }
#endif
        }
        catch (Exception e)
        {
            Debug.LogError("Error Occur: "+e.Message);
        }
    }
    // The toast UI lives under this (DontDestroyOnLoad) object, so it survives scene changes.
    // Only one toast is visible at a time; a new one restarts the timer.
    private Coroutine toastRoutine;

    private void HideToasts()
    {
        if (reward) reward.SetActive(false);
        if (noReward) noReward.SetActive(false);
    }

    private void ShowToast(GameObject toast)
    {
        if (toast == null) return;

        if (toastRoutine != null) StopCoroutine(toastRoutine);
        HideToasts();
        toastRoutine = StartCoroutine(ToastRoutine(toast, 2.5f));
    }

    private IEnumerator ToastRoutine(GameObject toast, float seconds)
    {
        toast.SetActive(true);
        yield return new WaitForSecondsRealtime(seconds);
        toast.SetActive(false);
        toastRoutine = null;
    }
}
