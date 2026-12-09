using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Ad formats that can be triggered from the demo scenes. Each one is tied to the scripting
/// define symbol that compiles its code into the plugin.
/// </summary>
public enum AdDemoFeature
{
    Max = 0,
    AdmobBanner = 1,
    AdmobMrec = 2,
    AdmobStatic = 3,
    AdmobInterstitial = 4,
    AdmobRewarded = 5,
    AdmobRewardedInterstitial = 6
}

public static class AdDemoFeatures
{
    public static bool IsEnabled(AdDemoFeature feature)
    {
        switch (feature)
        {
            case AdDemoFeature.Max:
#if USE_MAX
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobBanner:
#if USE_ADMOB_SIMPLE_BANNER
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobMrec:
#if USE_ADMOB_MREC_BANNER
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobStatic:
#if USE_ADMOB_STATIC_AD
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobInterstitial:
#if USE_ADMOB_INTERSITITIAL_AD
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobRewarded:
#if USE_ADMOB_REWARD_AD
                return true;
#else
                return false;
#endif
            case AdDemoFeature.AdmobRewardedInterstitial:
#if USE_ADMOB_REWARD_INTERSITITIAL_AD
                return true;
#else
                return false;
#endif
            default:
                return false;
        }
    }

    public static string RequiredSymbol(AdDemoFeature feature)
    {
        switch (feature)
        {
            case AdDemoFeature.Max: return "USE_MAX";
            case AdDemoFeature.AdmobBanner: return "USE_ADMOB_SIMPLE_BANNER";
            case AdDemoFeature.AdmobMrec: return "USE_ADMOB_MREC_BANNER";
            case AdDemoFeature.AdmobStatic: return "USE_ADMOB_STATIC_AD";
            case AdDemoFeature.AdmobInterstitial: return "USE_ADMOB_INTERSITITIAL_AD";
            case AdDemoFeature.AdmobRewarded: return "USE_ADMOB_REWARD_AD";
            case AdDemoFeature.AdmobRewardedInterstitial: return "USE_ADMOB_REWARD_INTERSITITIAL_AD";
            default: return "";
        }
    }
}

/// <summary>
/// Drives the plugin demo UI. Every button in TestHomeScene calls one of the public methods below;
/// each method logs what it does (shown in the on-screen event log) and forwards to AdController.
/// Nothing here loads ads on demand - the plugin loads and caches ads by itself.
/// </summary>
public class TestingAds : MonoBehaviour
{
    [Serializable]
    public class FeatureBadge
    {
        public Text label;
        public AdDemoFeature feature;
    }

    [Header("UI (all optional)")]
    [Tooltip("One-line status: AdController found / SDK initialized.")]
    public Text statusText;
    [Tooltip("Subtitle label; shows the plugin version read from AdConstants.PluginVersion.")]
    public Text subtitleText;
    [Tooltip("On-screen event log.")]
    public Text debugText;
    [Min(1)] public int maxLogLines = 8;
    [Tooltip("ENABLED / OFF labels, driven by the plugin's scripting define symbols.")]
    public FeatureBadge[] badges = new FeatureBadge[0];

    [Header("Loading bar (boot scene only)")]
    [Tooltip("Optional: the component that switches scenes. Its delay is used as the bar's duration.")]
    public LoadSceneManager sceneSwitcher;
    [Tooltip("Fill rectangle of the loading bar (its right anchor is moved from 0 to 1).")]
    public RectTransform loadingFill;
    public Text loadingLabel;
    [Tooltip("Used when no scene switcher is assigned.")]
    public float loadingSeconds = 8f;

    private readonly Queue<string> logLines = new Queue<string>();
    private float nextStatusRefresh;
    private float loadingStartTime;

    private static readonly Color BadgeOn = new Color(0.35f, 0.85f, 0.55f, 1f);
    private static readonly Color BadgeOff = new Color(1f, 0.72f, 0.28f, 1f);

    #region Unity

    private void Awake()
    {
        EnsureCompatibleInputModule();
    }

    // Projects whose Player Settings > Active Input Handling is "Input System Package (New)" can't use the legacy
    // StandaloneInputModule: it reads UnityEngine.Input every frame and throws "You are trying to read Input
    // using the UnityEngine.Input class...". In that case the demo EventSystem is switched to the Input System UI module.
    private static void EnsureCompatibleInputModule()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        foreach (var legacy in FindObjectsByType<StandaloneInputModule>(FindObjectsSortMode.None))
        {
            var host = legacy.gameObject;
            legacy.enabled = false;
            if (host.GetComponent<InputSystemUIInputModule>() == null)
            {
                var module = host.AddComponent<InputSystemUIInputModule>();
                module.AssignDefaultActions();
            }
            Destroy(legacy);
        }
#endif
    }

    private void OnEnable()
    {
        Application.logMessageReceived += OnLogMessage;
        loadingStartTime = Time.unscaledTime;
        if (subtitleText != null) subtitleText.text = "MAX Plugin v" + AdConstants.PluginVersion + "  -  interactive ad demo";
        RefreshBadges();
        RefreshStatus();
        RefreshLog();
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= OnLogMessage;
    }

    private void Update()
    {
        UpdateLoadingBar();

        if (Time.unscaledTime < nextStatusRefresh) return;
        nextStatusRefresh = Time.unscaledTime + 0.5f;
        RefreshStatus();
    }

    #endregion

    #region Banners - MAX

    public void ShowMaxBanner() { Banner(AdController.BannerAdTypes.BANNER, true, "MAX Banner", AdDemoFeature.Max); }
    public void HideMaxBanner() { Banner(AdController.BannerAdTypes.BANNER, false, "MAX Banner", AdDemoFeature.Max); }

    public void ShowMaxAdaptiveBanner() { Banner(AdController.BannerAdTypes.ADAPTIVE, true, "MAX Adaptive Banner", AdDemoFeature.Max); }
    public void HideMaxAdaptiveBanner() { Banner(AdController.BannerAdTypes.ADAPTIVE, false, "MAX Adaptive Banner", AdDemoFeature.Max); }

    public void ShowMaxMrec() { Banner(AdController.BannerAdTypes.MREC_BANNER, true, "MAX MREC", AdDemoFeature.Max); }
    public void HideMaxMrec() { Banner(AdController.BannerAdTypes.MREC_BANNER, false, "MAX MREC", AdDemoFeature.Max); }

    #endregion

    #region Banners - AdMob

    public void ShowAdmobBanner() { Banner(AdController.BannerAdTypes.BANNER_ADMOB, true, "AdMob Banner", AdDemoFeature.AdmobBanner); }
    public void HideAdmobBanner() { Banner(AdController.BannerAdTypes.BANNER_ADMOB, false, "AdMob Banner", AdDemoFeature.AdmobBanner); }

    public void ShowAdmobAdaptiveBanner() { Banner(AdController.BannerAdTypes.ADAPTIVE_ADMOB, true, "AdMob Adaptive Banner", AdDemoFeature.AdmobBanner); }
    public void HideAdmobAdaptiveBanner() { Banner(AdController.BannerAdTypes.ADAPTIVE_ADMOB, false, "AdMob Adaptive Banner", AdDemoFeature.AdmobBanner); }

    public void ShowAdmobMrec() { Banner(AdController.BannerAdTypes.MREC_ADMOB, true, "AdMob MREC", AdDemoFeature.AdmobMrec); }
    public void HideAdmobMrec() { Banner(AdController.BannerAdTypes.MREC_ADMOB, false, "AdMob MREC", AdDemoFeature.AdmobMrec); }

    #endregion

    #region Full screen - MAX

    public void ShowMaxInterstitial() { FullScreen(AdController.AdType.INTERSTITIAL, "MAX Interstitial", AdDemoFeature.Max); }
    public void ShowMaxStatic() { FullScreen(AdController.AdType.STATIC, "MAX Static Ad", AdDemoFeature.Max); }
    public void ShowMaxRewarded() { FullScreen(AdController.AdType.REWARDED, "MAX Rewarded", AdDemoFeature.Max); }
    public void ShowMaxRewardedInterstitial() { FullScreen(AdController.AdType.REWARDED_INTERSTITIAL, "MAX Rewarded Interstitial", AdDemoFeature.Max); }

    #endregion

    #region Full screen - AdMob

    public void ShowAdmobInterstitial() { FullScreen(AdController.AdType.INTERSTITIAL_ADMOB, "AdMob Interstitial", AdDemoFeature.AdmobInterstitial); }
    public void ShowAdmobStatic() { FullScreen(AdController.AdType.STATIC_ADMOB, "AdMob Static Ad", AdDemoFeature.AdmobStatic); }
    public void ShowAdmobRewarded() { FullScreen(AdController.AdType.REWARD_ADMOB, "AdMob Rewarded", AdDemoFeature.AdmobRewarded); }
    public void ShowAdmobRewardedInterstitial() { FullScreen(AdController.AdType.REWARDED_INTERSTITIAL_ADMOB, "AdMob Rewarded Interstitial", AdDemoFeature.AdmobRewardedInterstitial); }

    #endregion

    #region Tools

    public void ShowMediationDebugger()
    {
        Debug.Log("[Demo] Open MAX Mediation Debugger");
#if USE_MAX
        if (MaxSdk.IsInitialized()) MaxSdk.ShowMediationDebugger();
        else Debug.LogWarning("[Demo] The MAX SDK is not initialized yet - try again in a moment.");
#else
        Debug.LogWarning("[Demo] USE_MAX is not defined - the Mediation Debugger is unavailable.");
#endif
    }

    public void ShowRateUs()
    {
        Debug.Log("[Demo] Open Rate Us prompt");
        if (!AdControllerReady()) return;
        AdController.instance.PromptRateMenu();
    }

    #endregion

    #region Helpers

    private void Banner(AdController.BannerAdTypes type, bool show, string label, AdDemoFeature feature)
    {
        Debug.Log("[Demo] " + (show ? "Show " : "Hide ") + label);
        if (!Preflight(feature)) return;

        if (show) AdController.instance.ShowBannerAd(type);
        else AdController.instance.HideBannerAd(type);
    }

    private void FullScreen(AdController.AdType type, string label, AdDemoFeature feature)
    {
        Debug.Log("[Demo] Show " + label);
        if (!Preflight(feature)) return;

        AdController.instance.ShowAd(type);
    }

    private bool AdControllerReady()
    {
        if (AdController.instance != null) return true;
        Debug.LogWarning("[Demo] AdController not found - start the demo from TestPluginScene.");
        return false;
    }

    // The call is made even when the format is compiled out, so the demo exercises every code path;
    // the warning just explains why nothing may appear.
    private bool Preflight(AdDemoFeature feature)
    {
        if (!AdControllerReady()) return false;

        if (!AdDemoFeatures.IsEnabled(feature))
        {
            Debug.LogWarning("[Demo] This format is switched off in this build (" + AdDemoFeatures.RequiredSymbol(feature) + " is not defined) - the call may do nothing.");
        }
        return true;
    }

    #endregion

    #region UI refresh

    private void UpdateLoadingBar()
    {
        if (loadingFill == null) return;

        float duration = sceneSwitcher != null ? sceneSwitcher.delay : loadingSeconds;
        float progress = duration > 0.01f ? Mathf.Clamp01((Time.unscaledTime - loadingStartTime) / duration) : 1f;

        loadingFill.anchorMax = new Vector2(progress, 1f);
        if (loadingLabel != null) loadingLabel.text = Mathf.RoundToInt(progress * 100f) + "%";
    }

    private void RefreshBadges()
    {
        if (badges == null) return;
        foreach (var badge in badges)
        {
            if (badge == null || badge.label == null) continue;
            bool on = AdDemoFeatures.IsEnabled(badge.feature);
            badge.label.text = on ? "ENABLED" : "OFF";
            badge.label.color = on ? BadgeOn : BadgeOff;
        }
    }

    private void RefreshStatus()
    {
        if (statusText == null) return;

        string message;
        if (AdController.instance == null)
            message = "<color=#ff6b6b>AdController not found - start from TestPluginScene</color>";
        else if (!AdController.instance.isSdkInitialized)
            message = "<color=#ffc857>Starting the ads SDK...</color>";
        else
            message = "<color=#5fd98c>Ads SDK ready</color>";

        statusText.text = message;
    }

    private void OnLogMessage(string condition, string stackTrace, LogType type)
    {
        if (debugText == null || string.IsNullOrEmpty(condition)) return;

        int newline = condition.IndexOf('\n');
        string message = (newline >= 0 ? condition.Substring(0, newline) : condition).Trim('-', '=', ' ', '\t', '\r');
        if (message.Length == 0) return;
        if (message.Length > 110) message = message.Substring(0, 107) + "...";
        message = message.Replace('<', '(').Replace('>', ')');

        string color;
        switch (type)
        {
            case LogType.Error:
            case LogType.Exception:
            case LogType.Assert:
                color = "#ff6b6b";
                break;
            case LogType.Warning:
                color = "#ffc857";
                break;
            default:
                color = "#cfd8ea";
                break;
        }

        logLines.Enqueue("<color=#6c7a99>" + DateTime.Now.ToString("HH:mm:ss") + "</color>  <color=" + color + ">" + message + "</color>");
        while (logLines.Count > Mathf.Max(1, maxLogLines)) logLines.Dequeue();
        RefreshLog();
    }

    private void RefreshLog()
    {
        if (debugText == null) return;
        debugText.text = logLines.Count == 0
            ? "<color=#6c7a99>Waiting for events...</color>"
            : string.Join("\n", logLines.ToArray());
    }

    #endregion
}
