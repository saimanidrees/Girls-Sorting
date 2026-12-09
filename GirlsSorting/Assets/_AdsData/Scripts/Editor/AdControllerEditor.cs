using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(AdController))]
public class AdControllerEditor : Editor
{
    // Global Settings
    private SerializedProperty callAdmobOnly, dontDestroyOnLoad;
    
    // Banner Settings
    private SerializedProperty isSmartBanner, isAdaptiveBanner, showBannerOnIntialization, shouldHaveBannerBg, bannerPosition;
    
    // MREC Settings
    private SerializedProperty nativeBannerPos;
    
    // Interstitial Settings
    private SerializedProperty admobInterstitialBackFillToInter, currentInterstitialTier, currentInterId;
    
    // Rewarded Settings
    private SerializedProperty shouldResetIntersititialTimeOnReward, maxInterstitialBackFill, admobRewardedBackFillToReward, admobInterstitialBackFillToReward, loadAndShowRewardSystem;
    
    // Indicators
    private SerializedProperty isSdkInitialized, mRecRetryAttempt, interstitialRetryAttempt, adaptersUsed;

    private GUIStyle headerStyle;

    private void OnEnable()
    {
        // Global
        callAdmobOnly = serializedObject.FindProperty("callAdmobOnly");
        dontDestroyOnLoad = serializedObject.FindProperty("dontDestroyOnLoad");

        // Banner (Wrapped safely in case USE_MAX is disabled)
        isSmartBanner = serializedObject.FindProperty("isSmartBanner");
        isAdaptiveBanner = serializedObject.FindProperty("isAdaptiveBanner");
        showBannerOnIntialization = serializedObject.FindProperty("showBannerOnIntialization");
        shouldHaveBannerBg = serializedObject.FindProperty("shouldHaveBannerBg");
        bannerPosition = serializedObject.FindProperty("bannerPosition");

        // MREC
        nativeBannerPos = serializedObject.FindProperty("NativeBannerPos");

        // Interstitial
        admobInterstitialBackFillToInter = serializedObject.FindProperty("AdmobInterstitialBackFillToInter");
        currentInterstitialTier = serializedObject.FindProperty("currentInterstitialTier");
        currentInterId = serializedObject.FindProperty("currentInterId");

        // Rewarded
        shouldResetIntersititialTimeOnReward = serializedObject.FindProperty("shouldResetIntersititialTimeOnReward");
        maxInterstitialBackFill = serializedObject.FindProperty("MaxInterstitialBackFill");
        admobRewardedBackFillToReward = serializedObject.FindProperty("AdmobRewardedBackFillToReward");
        admobInterstitialBackFillToReward = serializedObject.FindProperty("AdmobInterstitialBackFillToReward");
        loadAndShowRewardSystem = serializedObject.FindProperty("loadAndShowRewardSystem");

        // Indicators
        isSdkInitialized = serializedObject.FindProperty("isSdkInitialized");
        mRecRetryAttempt = serializedObject.FindProperty("mRecRetryAttempt");
        interstitialRetryAttempt = serializedObject.FindProperty("interstitialRetryAttempt");
        adaptersUsed = serializedObject.FindProperty("adaptersUsed");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // Initialize custom header styling
        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                margin = new RectOffset(4, 0, 10, 4)
            };
        }

        // 1. Script Reference (Locked)
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        }
        GUILayout.Space(5);

        // 2. GLOBAL CONFIGURATION
        DrawCategoryHeader("🌐 Global Configuration");
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        DrawPropertySafe(callAdmobOnly);
        DrawPropertySafe(dontDestroyOnLoad);
        EditorGUILayout.EndVertical();

        // 3. BANNER SETTINGS
        if (isSmartBanner != null) // Safely checks if USE_MAX properties exist
        {
            DrawCategoryHeader("🏷️ Banner Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(isSmartBanner);
            DrawPropertySafe(isAdaptiveBanner);
            DrawPropertySafe(showBannerOnIntialization);
            DrawPropertySafe(shouldHaveBannerBg);
            DrawPropertySafe(bannerPosition);
            EditorGUILayout.EndVertical();
        }

        // 4. MREC SETTINGS
        if (nativeBannerPos != null)
        {
            DrawCategoryHeader("🔲 MREC / Native Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(nativeBannerPos);
            EditorGUILayout.EndVertical();
        }

        // 5. INTERSTITIAL SETTINGS
        if (admobInterstitialBackFillToInter != null)
        {
            DrawCategoryHeader("📺 Interstitial Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawPropertySafe(admobInterstitialBackFillToInter);
            DrawPropertySafe(currentInterstitialTier);
            DrawPropertySafe(currentInterId);
            EditorGUILayout.EndVertical();
        }

        // 6. REWARDED SETTINGS (Includes your custom Backfill Logic)
        if (maxInterstitialBackFill != null)
        {
            DrawCategoryHeader("🎁 Rewarded Settings");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            
            DrawPropertySafe(shouldResetIntersititialTimeOnReward);
            GUILayout.Space(5); // Small divider inside the box

            // Execute the isolated backfill view logic
            bool anyTrue = maxInterstitialBackFill.boolValue || 
                           admobRewardedBackFillToReward.boolValue || 
                           admobInterstitialBackFillToReward.boolValue || 
                           loadAndShowRewardSystem.boolValue;

            if (!anyTrue || maxInterstitialBackFill.boolValue) DrawPropertySafe(maxInterstitialBackFill);
            if (!anyTrue || admobRewardedBackFillToReward.boolValue) DrawPropertySafe(admobRewardedBackFillToReward);
            if (!anyTrue || admobInterstitialBackFillToReward.boolValue) DrawPropertySafe(admobInterstitialBackFillToReward);
            if (!anyTrue || loadAndShowRewardSystem.boolValue) DrawPropertySafe(loadAndShowRewardSystem);

            EditorGUILayout.EndVertical();
        }

        // 7. RUNTIME INDICATORS (Read-Only fields)
        DrawCategoryHeader("📊 Runtime Indicators");
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        DrawPropertySafe(isSdkInitialized);
        DrawPropertySafe(mRecRetryAttempt);
        DrawPropertySafe(interstitialRetryAttempt);
        
        GUILayout.Space(5);
        DrawPropertySafe(adaptersUsed);
        EditorGUILayout.EndVertical();
        
        GUILayout.Space(10);

        serializedObject.ApplyModifiedProperties();
    }

    /// <summary>
    /// Draws a stylized section header
    /// </summary>
    private void DrawCategoryHeader(string title)
    {
        EditorGUILayout.LabelField(title, headerStyle);
    }

    /// <summary>
    /// Safely draws a property only if it exists (prevents #if compiler errors)
    /// </summary>
    private void DrawPropertySafe(SerializedProperty prop)
    {
        if (prop != null)
        {
            EditorGUILayout.PropertyField(prop, true);
        }
    }
}