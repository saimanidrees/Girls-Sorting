using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(AdmobAdController))]
public class AdmobAdControllerEditor : Editor
{
    // Global Settings
    private SerializedProperty lowMemoryLimit;

    // Banner Settings
    private SerializedProperty isAdaptiveBanner, isBannerAdBeingRequested, banner_Position, bannerView, Banner_adSize;

    // MREC Settings
    private SerializedProperty mrecBannerView, isMrecBannerAdBeingRequested, mrec_banner_Position;

    // Static Settings
    private SerializedProperty staticAdmobAd, shouldLoadStaticOnInitilization, isLoadingAdmobStaticAd, staticRetryAttempt;

    // Interstitial Settings
    private SerializedProperty interstitialAdmobAd, shouldLoadIntersititialOnInitilization, shouldCallStaticOnFail, shouldAdDelay, isLoadingAdmobInterstitialAd, interstitialRetryAttempt;

    // Rewarded Settings
    private SerializedProperty rewardedAd, shouldLoadRewardOnInitilization, shouldCallRewardedIntersititialOnFail, rewardRetryAttempt, hasRewardedGaveReward, isRewardedAdAdBeingLoaded;

    // Rewarded Interstitial Settings
    private SerializedProperty rewardedInterstitialAd, shouldLoadRewardIntersititialOnInitilization, shouldCallIntersititialOnFail, isRewardedInterstitialAdAdBeingLoaded, rewardedInterstitialRetryAttempt, isShowingIntersitialReward, hasGaveReward;

    private GUIStyle headerStyle;

    private void OnEnable()
    {
        // Global
        lowMemoryLimit = serializedObject.FindProperty("lowMemoryLimit");

        // Banner
        isAdaptiveBanner = serializedObject.FindProperty("isAdaptiveBanner");
        isBannerAdBeingRequested = serializedObject.FindProperty("isBannerAdBeingRequested");
        banner_Position = serializedObject.FindProperty("banner_Position");
        bannerView = serializedObject.FindProperty("bannerView");
        Banner_adSize = serializedObject.FindProperty("Banner_adSize");

        // MREC
        mrecBannerView = serializedObject.FindProperty("mrecBannerView");
        isMrecBannerAdBeingRequested = serializedObject.FindProperty("isMrecBannerAdBeingRequested");
        mrec_banner_Position = serializedObject.FindProperty("mrec_banner_Position");

        // Static
        staticAdmobAd = serializedObject.FindProperty("staticAdmobAd");
        shouldLoadStaticOnInitilization = serializedObject.FindProperty("shouldLoadStaticOnInitilization");
        isLoadingAdmobStaticAd = serializedObject.FindProperty("isLoadingAdmobStaticAd");
        staticRetryAttempt = serializedObject.FindProperty("staticRetryAttempt");

        // Interstitial
        interstitialAdmobAd = serializedObject.FindProperty("interstitialAdmobAd");
        shouldLoadIntersititialOnInitilization = serializedObject.FindProperty("shouldLoadIntersititialOnInitilization");
        shouldCallStaticOnFail = serializedObject.FindProperty("shouldCallStaticOnFail");
        shouldAdDelay = serializedObject.FindProperty("shouldAdDelay");
        isLoadingAdmobInterstitialAd = serializedObject.FindProperty("isLoadingAdmobInterstitialAd");
        interstitialRetryAttempt = serializedObject.FindProperty("interstitialRetryAttempt");

        // Rewarded
        rewardedAd = serializedObject.FindProperty("rewardedAd");
        shouldLoadRewardOnInitilization = serializedObject.FindProperty("shouldLoadRewardOnInitilization");
        shouldCallRewardedIntersititialOnFail = serializedObject.FindProperty("shouldCallRewardedIntersititialOnFail");
        rewardRetryAttempt = serializedObject.FindProperty("rewardRetryAttempt");
        hasRewardedGaveReward = serializedObject.FindProperty("hasRewardedGaveReward");
        isRewardedAdAdBeingLoaded = serializedObject.FindProperty("isRewardedAdAdBeingLoaded");

        // Rewarded Interstitial
        rewardedInterstitialAd = serializedObject.FindProperty("rewardedInterstitialAd");
        shouldLoadRewardIntersititialOnInitilization = serializedObject.FindProperty("shouldLoadRewardIntersititialOnInitilization");
        shouldCallIntersititialOnFail = serializedObject.FindProperty("shouldCallIntersititialOnFail");
        isRewardedInterstitialAdAdBeingLoaded = serializedObject.FindProperty("isRewardedInterstitialAdAdBeingLoaded");
        rewardedInterstitialRetryAttempt = serializedObject.FindProperty("rewardedInterstitialRetryAttempt");
        isShowingIntersitialReward = serializedObject.FindProperty("isShowingIntersitialReward");
        hasGaveReward = serializedObject.FindProperty("hasGaveReward");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                margin = new RectOffset(4, 0, 10, 4)
            };
        }

        // 1. Script Reference
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        }
        GUILayout.Space(5);

        // 2. GLOBAL SETTINGS
        if (lowMemoryLimit != null)
        {
            DrawCategoryHeader("⚙️ Global Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(lowMemoryLimit);
            EditorGUILayout.EndVertical();
        }

        // 3. BANNER SETTINGS
        if (banner_Position != null) // Safely checks if USE_ADMOB_SIMPLE_BANNER is enabled
        {
            DrawCategoryHeader("🏷️ Banner Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(isAdaptiveBanner);
            DrawPropertySafe(banner_Position);
            DrawPropertySafe(Banner_adSize);
            GUILayout.Space(5);
            DrawPropertySafe(isBannerAdBeingRequested);
            DrawPropertySafe(bannerView);
            EditorGUILayout.EndVertical();
        }

        // 4. MREC SETTINGS
        if (mrec_banner_Position != null)
        {
            DrawCategoryHeader("🔲 MREC Banner Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(mrec_banner_Position);
            GUILayout.Space(5);
            DrawPropertySafe(isMrecBannerAdBeingRequested);
            DrawPropertySafe(mrecBannerView);
            EditorGUILayout.EndVertical();
        }

        // 5. STATIC SETTINGS
        if (shouldLoadStaticOnInitilization != null)
        {
            DrawCategoryHeader("🖼️ Static Ad Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(shouldLoadStaticOnInitilization);
            GUILayout.Space(5);
            DrawPropertySafe(isLoadingAdmobStaticAd);
            DrawPropertySafe(staticRetryAttempt);
            DrawPropertySafe(staticAdmobAd);
            EditorGUILayout.EndVertical();
        }

        // 6. INTERSTITIAL SETTINGS
        if (shouldLoadIntersititialOnInitilization != null)
        {
            DrawCategoryHeader("📺 Interstitial Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(shouldLoadIntersititialOnInitilization);
            DrawPropertySafe(shouldCallStaticOnFail);
            DrawPropertySafe(shouldAdDelay);
            GUILayout.Space(5);
            DrawPropertySafe(isLoadingAdmobInterstitialAd);
            DrawPropertySafe(interstitialRetryAttempt);
            DrawPropertySafe(interstitialAdmobAd);
            EditorGUILayout.EndVertical();
        }

        // 7. REWARDED SETTINGS
        if (shouldLoadRewardOnInitilization != null)
        {
            DrawCategoryHeader("🎁 Rewarded Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(shouldLoadRewardOnInitilization);
            DrawPropertySafe(shouldCallRewardedIntersititialOnFail);
            GUILayout.Space(5);
            DrawPropertySafe(isRewardedAdAdBeingLoaded);
            DrawPropertySafe(rewardRetryAttempt);
            DrawPropertySafe(hasRewardedGaveReward);
            DrawPropertySafe(rewardedAd);
            EditorGUILayout.EndVertical();
        }

        // 8. REWARDED INTERSTITIAL SETTINGS
        if (shouldLoadRewardIntersititialOnInitilization != null)
        {
            DrawCategoryHeader("⏭️ Rewarded Interstitial Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(shouldLoadRewardIntersititialOnInitilization);
            DrawPropertySafe(shouldCallIntersititialOnFail);
            GUILayout.Space(5);
            DrawPropertySafe(isRewardedInterstitialAdAdBeingLoaded);
            DrawPropertySafe(rewardedInterstitialRetryAttempt);
            DrawPropertySafe(isShowingIntersitialReward);
            DrawPropertySafe(hasGaveReward);
            DrawPropertySafe(rewardedInterstitialAd);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(10);
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawCategoryHeader(string title)
    {
        EditorGUILayout.LabelField(title, headerStyle);
    }

    private void DrawPropertySafe(SerializedProperty prop)
    {
        if (prop != null)
        {
            EditorGUILayout.PropertyField(prop, true);
        }
    }
}