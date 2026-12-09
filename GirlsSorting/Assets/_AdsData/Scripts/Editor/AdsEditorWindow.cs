using UnityEngine;
using UnityEditor;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using UnityEngine.Networking;

public class AdsEditorWindow : EditorWindow
{
    private Vector2 mainScrollPos;
    private static readonly string filePathAfterAsset = "_AdsData/Scripts/_Ads/AdsIds.cs";
    private static string CurrentVersion { get { return AdConstants.PluginVersion; } }
    private EditorApplication.CallbackFunction updateCallback;

    private readonly Dictionary<string, (string name, string symbol)[]> pluginSymbolGroups = new()
    {
        { "AppLovin MAX Integration", new[] {
            ("MAX SDK", "USE_MAX"),
            ("MAX Open Ads", "USE_MAX_OPENADS"),
            ("MAX THREE TIER INTERSITITIAL", "THREE_TIER_INTER")
        }},
        { "Google AdMob Integration", new[] {
            ("ADMOB BANNER", "USE_ADMOB_SIMPLE_BANNER"),
            ("ADMOB MREC BANNER", "USE_ADMOB_MREC_BANNER"),
            ("ADMOB STATIC", "USE_ADMOB_STATIC_AD"),
            ("ADMOB INTERSITITIAL", "USE_ADMOB_INTERSITITIAL_AD"),
            ("ADMOB REWARD", "USE_ADMOB_REWARD_AD"),
            ("ADMOB REWARD INTERSITITIAL", "USE_ADMOB_REWARD_INTERSITITIAL_AD"),
            ("ADMOB PAID EVENT", "USE_ADMOB_PAID_EVENT"),
            ("ADMOB OPEN AD 7.8", "USE_ADMOB_OPEN_AD_8_5")
        }},
        { "Firebase Services", new[] {
            ("FIREBASE", "USE_FIREBASE"),
            ("REMOTE CONFIG", "USE_REMOTE_CONFIG"),
            ("CRASHLYTICS", "USE_CRASHLYTICS")
        }},
        { "Analytics & Utilities", new[] {
            ("NATIVE RATE", "SHOW_NATIVE_RATE"),
            ("DELEGATES", "USE_DELEGATES"),
            ("PATCH", "USE_PATCH"),
            ("APPFLYER 6.15+", "USE_APPSFLYER_6_15"),
            ("FACEBOOK SDK", "USE_FACEBOOK"),
            ("BYTEBREW", "USE_BYTEBREW"),
            ("ODEE SDK", "USE_ODEE"),
            ("SOLAR ENGINE", "USE_SOLARENGINE"),
            ("EDITOR TOOLS", "USE_EDITOR_TOOLS")
        }}
    };

    [MenuItem("Finz/Ads Window")]
    private static void ShowWindow()
    {
        var window = GetWindow<AdsEditorWindow>();
        window.titleContent = new GUIContent("Finz Ads");
        window.minSize = new Vector2(750, 500);
        window.Show();
    }

    private void OnEnable()
    {
        UpdateInitialKeys();
    }

    private void OnLostFocus()
    {
        ForceSaveKeys();
    }

    private void ForceSaveKeys()
    {
        string filePath = Path.Combine(Application.dataPath, filePathAfterAsset);
        foreach (var item in adsKeyData)
        {
            if (item.Value.GetIsChanged(filePath))
            {
                UpdateScript(filePath);
                break;
            }
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label($"Finz Ads Plugin v{CurrentVersion}", EditorStyles.toolbarButton, GUILayout.Width(180));
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Force Save Keys", EditorStyles.toolbarButton, GUILayout.Width(120)))
        {
            ForceSaveKeys();
            GUI.FocusControl(null); 
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        DrawSidebar();

        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 10, 10) });
        mainScrollPos = GUILayout.BeginScrollView(mainScrollPos);

        DrawAdsKeysSection();
        GUILayout.Space(20);
        DrawFeaturesSection();

        GUILayout.EndScrollView();
        EditorGUILayout.EndVertical();

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSidebar()
    {
        GUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(200), GUILayout.ExpandHeight(true));
        GUILayout.Space(5);

        Texture2D logo = Resources.Load<Texture2D>("finz_logo");
        if (logo != null)
        {
            float maxWidth = 120;
            float aspectRatio = (float)logo.width / logo.height;
            float height = maxWidth / aspectRatio;

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(logo, GUILayout.Width(maxWidth), GUILayout.Height(height));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
        }

        GUILayout.Label("🛠 Tools Manager", EditorStyles.boldLabel);
        if (GUILayout.Button("Check For Update", GUILayout.Height(25))) CheckRemoteUpdate();
        
#if UNITY_ANDROID
        if (GUILayout.Button("Permissions Manager", GUILayout.Height(25)))
        {
            AndroidPermissionsWindow.ShowWindow();
        }
#endif
        
        if (GUILayout.Button("Package Manager", GUILayout.Height(25)))
        {
            FinzPackageInstaller.ShowWindow();
        }
        
        if (GUILayout.Button("SDK Importer", GUILayout.Height(25)))
        {
            Type type = Type.GetType("FinzAssetImporterWindow");
            if (type != null) GetWindow(type, false, "SDK Importer", true).Show();
        }

        GUILayout.Space(15);
        DrawSeparator();
        GUILayout.Space(5);

        GUILayout.Label("🔗 Quick Links", EditorStyles.boldLabel);
        if (GUILayout.Button("Dev Talk", GUILayout.Height(25))) Application.OpenURL("https://docs.google.com/spreadsheets/d/1B_BR8wsZLXTV3MSw3pFX0_KABjJaTgvJAL9myRb1-cE/edit?gid=0#gid=0");
        if (GUILayout.Button("Dev Drive", GUILayout.Height(25))) Application.OpenURL("https://drive.google.com/drive/u/2/folders/1EVlk0wjyl5hUpLcHS0MCET8hAgxJcSIF");
        if (GUILayout.Button("Bug Report", GUILayout.Height(25))) Application.OpenURL("https://docs.google.com/forms/d/e/1FAIpQLSdcnaj1URaW7vjR7S7aG7_OxCQEFq0i_cTZ_F6tDemUysDM1g/viewform");
        if (GUILayout.Button("Change Logs", GUILayout.Height(25))) Application.OpenURL("https://docs.google.com/spreadsheets/d/1B_BR8wsZLXTV3MSw3pFX0_KABjJaTgvJAL9myRb1-cE/edit?gid=507242275#gid=507242275");

        GUILayout.EndVertical();
    }

    private void DrawAdsKeysSection()
    {
        GUILayout.Label("🔑 Ad Unit IDs", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        bool anyDisplayed = false;
        foreach (var item in adsKeyData)
        {
            if (item.Value.ShouldDisplay())
            {
                item.Value.DisplayUI();
                anyDisplayed = true;
            }
        }

        if (!anyDisplayed)
        {
            GUILayout.Space(10);
            EditorGUILayout.HelpBox("No Ad networks are currently active. Enable MAX or AdMob below to input keys.", MessageType.Info);
            GUILayout.Space(10);
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawFeaturesSection()
    {
        GUILayout.Label("⚙️ Plugin Configuration (Defines)", EditorStyles.boldLabel);

        foreach (var group in pluginSymbolGroups)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            // Group Header
            EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });
            GUILayout.Label(group.Key, EditorStyles.boldLabel, GUILayout.Width(220));

            // Only display batch buttons for Firebase Services
            if (group.Key == "Firebase Services")
            {
                if (GUILayout.Button("Enable All", EditorStyles.miniButtonLeft, GUILayout.Width(75)))
                {
                    foreach (var symbolData in group.Value) AddDefineSymbols.Add(symbolData.symbol);
                }
                if (GUILayout.Button("Disable All", EditorStyles.miniButtonRight, GUILayout.Width(75)))
                {
                    foreach (var symbolData in group.Value) AddDefineSymbols.Clear(symbolData.symbol);
                }
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("Status", EditorStyles.boldLabel, GUILayout.Width(80));
            GUILayout.Label("Action", EditorStyles.boldLabel, GUILayout.Width(90));
            EditorGUILayout.EndHorizontal();

            DrawSeparator();

            // Group Items
            for (int i = 0; i < group.Value.Length; i++)
            {
                var symbolData = group.Value[i];
                bool isActive = AddDefineSymbols.CheckSymbol(symbolData.symbol); 

                EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });
                
                GUILayout.Label(symbolData.name, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));

                if (isActive)
                {
                    GUI.contentColor = new Color(0.2f, 0.8f, 0.2f);
                    GUILayout.Label("Active", EditorStyles.boldLabel, GUILayout.Width(80));
                    GUI.contentColor = Color.white;

                    Color orig = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(1f, 0.6f, 0.6f);
                    if (GUILayout.Button("Disable", GUILayout.Width(90)))
                    {
                        AddDefineSymbols.Clear(symbolData.symbol);
                    }
                    GUI.backgroundColor = orig;
                }
                else
                {
                    GUI.contentColor = Color.gray;
                    GUILayout.Label("Inactive", EditorStyles.boldLabel, GUILayout.Width(80));
                    GUI.contentColor = Color.white;

                    Color orig = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
                    if (GUILayout.Button("Enable", GUILayout.Width(90)))
                    {
                        AddDefineSymbols.Add(symbolData.symbol);
                    }
                    GUI.backgroundColor = orig;
                }

                EditorGUILayout.EndHorizontal();

                if (i < group.Value.Length - 1)
                {
                    Rect rect = EditorGUILayout.GetControlRect(false, 1);
                    EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.1f));
                }
            }
            EditorGUILayout.EndVertical();
            GUILayout.Space(10); 
        }
    }

    private void DrawSeparator()
    {
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.4f));
    }

    // ====================================================================================
    // CORE LOGIC & DATA CLASSES
    // ====================================================================================

    public class AdKeyData
    {
        public string androidKey = "", iOSKey = "";
        string propertyName, functionName;
        Func<bool> showCondition;

        public AdKeyData(string propertyName, string functionName, Func<bool> showCondition)
        {
            this.propertyName = propertyName;
            this.functionName = functionName;
            this.showCondition = showCondition;
        }

        public bool ShouldDisplay() => showCondition();

        public void DisplayUI()
        {
            EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });
            
            GUILayout.Label(propertyName, GUILayout.Width(220));

            string currentKey = IsAndroid ? androidKey : iOSKey;
            
            GUIStyle fieldStyle = new GUIStyle(EditorStyles.textField) { wordWrap = false };
            string newKey = EditorGUILayout.TextField(currentKey, fieldStyle, GUILayout.ExpandWidth(true));

            if (!string.IsNullOrEmpty(newKey) && newKey.Contains(" "))
            {
                Color orig = GUI.backgroundColor;
                GUI.backgroundColor = Color.yellow;
                if (GUILayout.Button("Fix Spaces", GUILayout.Width(80)))
                {
                    newKey = newKey.Replace(" ", "");
                }
                GUI.backgroundColor = orig;
            }
            else
            {
                GUILayout.Space(84);
            }

            if (IsAndroid) androidKey = newKey;
            else iOSKey = newKey;

            EditorGUILayout.EndHorizontal();
        }

        public void GetValuesFromFile(string filePath)
        {
            androidKey = GetKey(functionName, true, filePath);
            iOSKey = GetKey(functionName, false, filePath);
        }

        public bool GetIsChanged(string filePath)
        {
            return androidKey != GetKey(functionName, true, filePath) || iOSKey != GetKey(functionName, false, filePath);
        }

        bool IsAndroid
        {
            get
            {
#if UNITY_ANDROID
                return true;
#elif UNITY_IOS
                return false;
#endif
                return true;
            }
        }

        public enum Platform { Android, iOS }
        private const string Pattern = @"public static string {0}\(\)\s*{{\s*#if UNITY_ANDROID\s*return ""(.*?)"";\s*#elif UNITY_IOS\s*return ""(.*?)"";\s*#else\s*return """";\s*#endif\s*}}";

        public string GetKey(string functionName, bool isAndroid, string filePath)
        {
            if (!File.Exists(filePath)) return "";
            
            string fileContent = File.ReadAllText(filePath);
            string formattedPattern = string.Format(Pattern, functionName);
            Match match = Regex.Match(fileContent, formattedPattern, RegexOptions.Singleline);
            
            if (match.Success)
            {
                int groupIndex = isAndroid ? 1 : 2;
                return match.Groups[groupIndex].Value;
            }
            return "";
        }
    }

    static bool IsMax()
    {
#if USE_MAX
        return true;
#else
        return false;
#endif
    }

    static bool IsThreeTierIntersititial()
    {
#if THREE_TIER_INTER
        return true;
#else
        return false;
#endif
    }

    static bool IsMAX_OpenAds()
    {
#if USE_MAX_OPENADS
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_OpenAds()
    {
#if USE_ADMOB_OPEN_AD_8_5
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_SimpleBanner()
    {
#if USE_ADMOB_SIMPLE_BANNER
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_Intersititial()
    {
#if USE_ADMOB_INTERSITITIAL_AD
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_Reward()
    {
#if USE_ADMOB_REWARD_AD
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_RewardIntersititial()
    {
#if USE_ADMOB_REWARD_INTERSITITIAL_AD
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_Static()
    {
#if USE_ADMOB_STATIC_AD
        return true;
#else
        return false;
#endif
    }

    static bool IsAdMob_MrecBanner()
    {
#if USE_ADMOB_MREC_BANNER
        return true;
#else
        return false;
#endif
    }

    public enum IDType
    {
        SDKKey, InterstitialAdUnitId, RewardedAdUnitId, BannerAdUnitId, MRECBannerAdUnitId,
        AppOpenAdUnitId_MAX, AppOpenAdTier1, AppOpenAdTier2, AppOpenAdTier3,
        AdmobBanner, AdmobMrecBanner, AdmobIntersititial, AdmobStatic, AdmobReward, AdmobRewardIntersititial,
        InterstitialAdUnitIdTier1, InterstitialAdUnitIdTier2, InterstitialAdUnitIdTier3
    }

    Dictionary<IDType, AdKeyData> adsKeyData = new()
    {
        { IDType.SDKKey, new("SDK Key", "SDKKey", IsMax) },
        { IDType.InterstitialAdUnitId, new("Interstitial Ad Id", "InterstitialAdUnitId", () => IsMax() && !IsThreeTierIntersititial()) },
        { IDType.InterstitialAdUnitIdTier1, new("Interstitial Tier 1 Ad Id", "InterstitialAdUnitIdTier1", () => IsMax() && IsThreeTierIntersititial()) },
        { IDType.InterstitialAdUnitIdTier2, new("Interstitial Tier 2 Ad Id", "InterstitialAdUnitIdTier2", () => IsMax() && IsThreeTierIntersititial()) },
        { IDType.InterstitialAdUnitIdTier3, new("Interstitial Tier 3 Ad Id", "InterstitialAdUnitIdTier3", () => IsMax() && IsThreeTierIntersititial()) },
        { IDType.RewardedAdUnitId, new("Rewarded Ad Id", "RewardedAdUnitId", IsMax) },
        { IDType.BannerAdUnitId, new("Banner Ad Id", "BannerAdUnitId", IsMax) },
        { IDType.MRECBannerAdUnitId, new("MREC Banner Ad Id", "MRECBannerAdUnitId", IsMax) },
        { IDType.AppOpenAdUnitId_MAX, new("App OpenAd Id MAX", "AppOpenAdUnitId_MAX", () => IsMax() && IsMAX_OpenAds()) },
        { IDType.AdmobBanner, new("Admob Banner Id", "BannerAdUnitIdAdmob", IsAdMob_SimpleBanner) },
        { IDType.AdmobMrecBanner, new("Admob MREC Id", "MrecAdUnitIdAdmob", IsAdMob_MrecBanner) },
        { IDType.AdmobStatic, new("Admob Static Id", "StaticAdUnitIdAdmob", IsAdMob_Static) },
        { IDType.AdmobIntersititial, new("Admob Interstitial Id", "InterstitialAdUnitIdAdmob", IsAdMob_Intersititial) },
        { IDType.AdmobReward, new("Admob Reward Id", "RewardAdUnitIdAdmob", IsAdMob_Reward) },
        { IDType.AdmobRewardIntersititial, new("Admob Reward Interstitial Id", "RewardIntersititialAdUnitIdAdmob", IsAdMob_RewardIntersititial) },
        { IDType.AppOpenAdTier1, new("App OpenAd Tier 1", "AppOpenAdTier1", IsAdMob_OpenAds) },
        { IDType.AppOpenAdTier2, new("App OpenAd Tier 2", "AppOpenAdTier2", IsAdMob_OpenAds) },
        { IDType.AppOpenAdTier3, new("App OpenAd Tier 3", "AppOpenAdTier3", IsAdMob_OpenAds) }
    };

    void UpdateInitialKeys()
    {
        string filePath = Path.Combine(Application.dataPath, filePathAfterAsset);
        foreach (var item in adsKeyData)
        {
            item.Value.GetValuesFromFile(filePath);
        }
    }

    void UpdateScript(string fileName)
    {
        string dirPath = Path.GetDirectoryName(fileName);
        if (!Directory.Exists(dirPath))
        {
            Directory.CreateDirectory(dirPath);
        }

        string newString = $@"
using UnityEngine;
public static class AdsIds
{{
    #if USE_MAX
    public static string SDKKey()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.SDKKey].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.SDKKey].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string InterstitialAdUnitId()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.InterstitialAdUnitId].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.InterstitialAdUnitId].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string RewardedAdUnitId()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.RewardedAdUnitId].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.RewardedAdUnitId].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string BannerAdUnitId()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.BannerAdUnitId].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.BannerAdUnitId].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string MRECBannerAdUnitId()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.MRECBannerAdUnitId].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.MRECBannerAdUnitId].iOSKey}"";
        #else
            return """";
        #endif
    }}

    #if USE_MAX && THREE_TIER_INTER
    public static string InterstitialAdUnitIdTier1()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier1].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier1].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string InterstitialAdUnitIdTier2()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier2].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier2].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string InterstitialAdUnitIdTier3()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier3].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.InterstitialAdUnitIdTier3].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

    #if USE_MAX && USE_MAX_OPENADS
    public static string AppOpenAdUnitId_MAX()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AppOpenAdUnitId_MAX].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AppOpenAdUnitId_MAX].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif
    #endif

    #if  USE_ADMOB_SIMPLE_BANNER
    public static string BannerAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobBanner].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobBanner].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

       #if  USE_ADMOB_MREC_BANNER
    public static string MrecAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobMrecBanner].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobMrecBanner].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

           #if  USE_ADMOB_STATIC_AD
    public static string StaticAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobStatic].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobStatic].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

       #if  USE_ADMOB_INTERSITITIAL_AD
    public static string InterstitialAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobIntersititial].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobIntersititial].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

       #if  USE_ADMOB_REWARD_AD
    public static string RewardAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobReward].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobReward].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

       #if  USE_ADMOB_REWARD_INTERSITITIAL_AD
    public static string RewardIntersititialAdUnitIdAdmob()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AdmobRewardIntersititial].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AdmobRewardIntersititial].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif

    #if USE_ADMOB_OPEN_AD_8_5
    public static string AppOpenAdTier1()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AppOpenAdTier1].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AppOpenAdTier1].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string AppOpenAdTier2()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AppOpenAdTier2].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AppOpenAdTier2].iOSKey}"";
        #else
            return """";
        #endif
    }}
    public static string AppOpenAdTier3()
    {{
        #if UNITY_ANDROID
            return ""{adsKeyData[IDType.AppOpenAdTier3].androidKey}"";
        #elif UNITY_IOS
            return ""{adsKeyData[IDType.AppOpenAdTier3].iOSKey}"";
        #else
            return """";
        #endif
    }}
    #endif
}}";
        try
        {
            File.WriteAllText(fileName, newString);
            AssetDatabase.Refresh();
            Debug.Log($"[Finz] AdsIds.cs successfully saved and compiled.");
        }
        catch (Exception error)
        {
            Debug.LogError("[Finz] Error creating file: " + error.Message);
        }
    }

    #region Auto-Updater
    public static void CheckForUpdateFromStartup()
    {
        AdsEditorWindow tempWindow = CreateInstance<AdsEditorWindow>();
        tempWindow.CheckRemoteUpdate();
    }

    public void CheckRemoteUpdate()
    {
        if (updateCallback != null) return; // a check is already running - a second click must not overwrite its callback

        string updateUrl = "https://drive.google.com/uc?export=download&id=14d8Oe2RHy4LkWyT_BC1wuzWm5ddmx-CM";
        UnityWebRequest request = UnityWebRequest.Get(updateUrl);
        request.timeout = 30;
        request.SendWebRequest();

        updateCallback = () =>
        {
            if (request.isDone)
            {
                EditorApplication.update -= updateCallback;
                updateCallback = null;

                if (string.IsNullOrEmpty(request.error))
                {
                    try
                    {
                        UpdateData data = JsonUtility.FromJson<UpdateData>(request.downloadHandler.text);

                        if (data != null && AdConstants.IsNewerVersion(data.version, CurrentVersion))
                        {
                            bool open = EditorUtility.DisplayDialog(
                                $"Finz Plugin {data.version} Available",
                                $"New Version: {data.version}\n\nChangelog:\n{data.changelog}",
                                "Download",
                                "Later"
                            );

                            // The URL comes from remote JSON - only ever open a web address.
                            if (open && !string.IsNullOrEmpty(data.downloadUrl) && data.downloadUrl.StartsWith("https://")) Application.OpenURL(data.downloadUrl);
                        }
                        else
                        {
                            EditorUtility.DisplayDialog($"Up to date",
                                $"You are running the latest version: {CurrentVersion}\n\nChangelog:\n{(data != null ? data.changelog : "")}", "OK");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("Update check failed: " + ex.Message);
                    }
                }
                else
                {
                    Debug.LogWarning("Update check failed: " + request.error);
                }

                request.Dispose();
            }
        };

        EditorApplication.update += updateCallback;
    }
    #endregion
}

[Serializable]
public class UpdateData
{
    public string version;
    public string changelog;
    public string downloadUrl;
}