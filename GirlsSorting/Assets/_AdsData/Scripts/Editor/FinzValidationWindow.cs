using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Object = UnityEngine.Object;

public class FinzValidationWindow : EditorWindow
{
    private string companyName;
    private string productName;
    private string version;
    private string buildVersionCode;
    private string bundleIdentifier;
    private string currentDate;
    private BuildTarget currentTarget;
    private List<string> currentActiveDefines = new List<string>();

    // Manifest & Package State
    private bool manifestExists;
    private string manifestContent = "";
    private string upmManifestContent = "";
    private Dictionary<string, string> packageVersions = new Dictionary<string, string>();
    private List<string> installedMaxAdapters = new List<string>();

    // MAX Settings State
    private bool isMaxInstalled = false;
    private bool appLovinSettingsFound = false;
    private bool isMaxMigratedToUpm = false;
    private string maxSdkVersion = "";
    private string maxSdkKey = "";
    private string maxPrivacyUrl = "";
    private string maxAdMobAndroidId = "";
    private string maxAdMobIosId = "";
    private bool maxAdReviewEnabled = false;
    private bool maxTermsFlowEnabled = false;
    private bool maxGdprFlowEnabled = false;
    private bool maxOverrideTracking = false;
    private bool maxLocalizeTracking = false;
    private bool maxVerboseLoggingEnabled = false;

    // Google Mobile Ads (AdMob) Settings State
    private bool gmaSettingsFound = false;
    private string gmaSdkVersion = "";
    private string gmaAndroidAppId = "";
    private string gmaIosAppId = "";
    private bool gmaEnableGradlePreprocessor = false;
    private bool gmaEnableKotlinxCoroutines = false;

    // External Dependency Manager (EDM) Settings State
    private bool edmUseGradleDaemon = false;
    private bool edmAutoResolve = false;
    private bool edmResolveOnBuild = false;
    private bool edmInstallAndroidPackages = false;

    // Firebase Configuration State
    private bool firebaseConfigFound = false;
    private string firebaseDetectedFilePath = "";
    private string firebaseDetectedProjectId = "";
    private string firebaseDetectedAppId = "";
    private string firebaseDetectedPackageName = "";
    private bool firebasePackageMatch = false;
    private bool isFirebaseStandardFileName = false;
    private string firebaseConflictWarning = "";

    // UI State
    private Vector2 scrollPos;
    private bool foldoutProjectInfo = true;
    private bool foldoutAdsIds = true;
    private bool foldoutScriptingDef = true;
    private bool foldoutPermissions = true;
    private bool foldoutPackages = true;
    private bool foldoutPlayerSettings = true;
    private bool foldoutMaxSettings = true;
    private bool foldoutGmaSettings = true;
    private bool foldoutEdmSettings = true;
    private bool foldoutFirebase = true;
    private bool foldoutRuntime = true;

    // Runtime Test State Keys (SessionState-backed: survives Play Mode domain reload,
    // auto-cleared when the Editor session ends — unlike EditorPrefs these don't persist
    // forever on disk or leak across different projects opened on the same machine)
    private const string PREF_TEST_RUNNING = "FinzVal_TestRunning";
    private const string PREF_TEST_COMPLETE = "FinzVal_TestComplete";
    private const string PREF_TEST_STARTED_AT = "FinzVal_TestStartedAt";
    private const float RuntimeTestTimeoutSeconds = 60f;   // the automatic Play Mode test stops itself after this long
    private const float RuntimeTestSettleSeconds = 3f;     // ...or this long after every check has been detected
    private const string PREF_RES_ADCONTROLLER = "FinzVal_ResAdController";
    private const string PREF_RES_ANALYSIS = "FinzVal_ResAnalysis";
    private const string PREF_RES_APPSFLYER_FOUND = "FinzVal_ResAppsFlyerFound";
    private const string PREF_RES_APPSFLYER_DDOL = "FinzVal_ResAppsFlyerDDOL";
    private const string PREF_RES_APPSFLYER_APPID_VALID = "FinzVal_ResAppsFlyerAppIdValid";
    private const string PREF_RES_APPSFLYER_APPID_VAL = "FinzVal_ResAppsFlyerAppIdValue";
    
    private const string PREF_START_LOG = "FinzVal_Start_Log";
    private const string PREF_START_STATE = "FinzVal_Start_State";
    private const string PREF_START_EVENT = "FinzVal_Start_Event";
    private const string PREF_START_SDK = "FinzVal_Start_SDK";

    // Reflection type cache — resolved lazily once per domain (fields reset automatically
    // on domain reload since System.Type isn't Unity-serializable), reused on every
    // RuntimeTestUpdate tick instead of re-scanning all assemblies every frame.
    private Type _cachedAdControllerType;
    private Type _cachedAnalysisManagerType;
    private Type _cachedMaxSdkType;
    private Type _cachedAppLovinIntegrationManagerType;

    // Derived state shared between the on-screen GUI and the PDF exporter so both
    // render from the exact same computed values instead of recomputing independently.
    private bool isGoogleAdapterInstalled;
    private string activeGmaAppId;
    private string activeMaxAppId;

    // Cached GUIStyle instances — IMGUI's OnGUI fires many times per second (repaint, layout,
    // mouse-move events), so allocating a new GUIStyle per row on every pass is wasteful.
    // Each is mutated (text color only, verified — nothing else) and reused sequentially
    // across rows within a single OnGUI/PDF pass; safe since every row's Label/DrawRow call
    // consumes the color immediately before the next row overwrites it.
    private GUIStyle _boldLabelStyle;
    private GUIStyle BoldLabelStyle => _boldLabelStyle ??= new GUIStyle(EditorStyles.boldLabel);

    private GUIStyle _labelStyle;
    private GUIStyle LabelStyle => _labelStyle ??= new GUIStyle(EditorStyles.label);

    private GUIStyle _miniLabelStyle;
    private GUIStyle MiniLabelStyle => _miniLabelStyle ??= new GUIStyle(EditorStyles.miniLabel);

    private GUIStyle _rowStyle;
    private GUIStyle RowStyle => _rowStyle ??= new GUIStyle { padding = new RectOffset(8, 8, 4, 4) };

    private GUIStyle _sectionStyle;
    private GUIStyle SectionStyle => _sectionStyle ??= new GUIStyle { padding = new RectOffset(15, 15, 15, 15) };

    [MenuItem("Finz/Publishing Checklist")]
    public static void ShowWindow()
    {
        var window = GetWindow<FinzValidationWindow>("Publishing Checklist");
        window.minSize = new Vector2(700, 800);
        window.Show();
    }

    private void OnEnable()
    {
        // Opening the window runs nothing: no project scan, no update/log/play-mode hooks.
        // Everything starts from the "Start Verification" button.

        // A Play Mode runtime test survives domain reloads (SessionState), so its hooks must be
        // re-attached after one — but only while a test is genuinely in flight.
        if (SessionState.GetBool(PREF_TEST_RUNNING, false))
        {
            SubscribeRuntimeHooks();
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // Play Mode already ended (e.g. the exit triggered the reload) — finalize now.
                SessionState.SetBool(PREF_TEST_RUNNING, false);
                SessionState.SetBool(PREF_TEST_COMPLETE, true);
            }
        }

        // A finished report survives domain reloads within the same Editor session (e.g. after a
        // "Fix (Enable)" scripting-symbol change or entering Play Mode) so it isn't lost.
        if (SessionState.GetBool(PREF_VAL_PHASE_DONE, false))
        {
            FetchProjectMetadata();
            phase = ValidationPhase.Done;
            pendingExpandAllFoldouts = true;
        }
    }

    private void OnDisable()
    {
        StopVerification();
        UnsubscribeRuntimeHooks();
    }

    private void OnDestroy()
    {
        // Window closed (not a domain reload): leave nothing running or "in progress" behind.
        StopVerification();
        UnsubscribeRuntimeHooks();
        SessionState.SetBool(PREF_VAL_PHASE_DONE, false);
        SessionState.SetBool(PREF_TEST_RUNNING, false);
        SessionState.SetBool(PREF_TEST_COMPLETE, false);
    }

    private void SubscribeRuntimeHooks()
    {
        UnsubscribeRuntimeHooks();
        EditorApplication.update += RuntimeTestUpdate;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        Application.logMessageReceived += OnLogMessageReceived;
    }

    private void UnsubscribeRuntimeHooks()
    {
        EditorApplication.update -= RuntimeTestUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        Application.logMessageReceived -= OnLogMessageReceived;
    }

    // No OnFocus refresh: this tool runs once every few days/weeks before a publish build,
    // not continuously, so project state is refreshed only at explicit trigger points —
    // Start Verification, PDF export (ExportValidationPdf), and the Play Mode runtime
    // test (RuntimeTestUpdate/OnPlayModeStateChanged) — not on window open or Editor focus.

    // Full synchronous refresh (PDF export, "Fix" buttons). The Start Verification flow runs the
    // very same pieces one at a time instead — see BuildVerificationStages().
    private void FetchProjectMetadata()
    {
        FetchProjectBasics();
        FetchManifests();
        FetchPackageVersions();
        FetchMaxSettings();
        FetchGoogleMobileAdsSettings();
        FetchEdmSettings();
        FetchFirebaseSettings();
        ComputeDerivedState();
    }

    private void FetchProjectBasics()
    {
        customTemplateCache.Clear();
        appsFlyerPropCache.Clear();
        currentTarget = EditorUserBuildSettings.activeBuildTarget;
        companyName = PlayerSettings.companyName;
        productName = PlayerSettings.productName;
        version = PlayerSettings.bundleVersion;
        bundleIdentifier = Application.identifier;
        currentDate = DateTime.Now.ToString("MM/dd/yyyy");

        string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
        currentActiveDefines = defines.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                                      .Select(s => s.Trim()).ToList();

#if UNITY_ANDROID
        buildVersionCode = PlayerSettings.Android.bundleVersionCode.ToString();
#elif UNITY_IOS
        buildVersionCode = PlayerSettings.iOS.buildNumber;
#else
        buildVersionCode = "N/A";
#endif

        FetchCallAdmobOnlyState();
    }

    // AdController.callAdmobOnly silently turns off every MAX ad call (only AdMob is requested), so a build with it
    // ticked loses all MAX revenue. Each place it is switched on is listed; empty means it is off everywhere.
    private readonly List<string> callAdmobOnlyLocations = new List<string>();
    private bool CallAdmobOnlyEnabled => callAdmobOnlyLocations.Count > 0;

    private static readonly Regex CallAdmobOnlyOnRegex = new Regex(@"callAdmobOnly:\s*1\b|propertyPath:\s*callAdmobOnly\s+value:\s*1\b", RegexOptions.Compiled);

    private void FetchCallAdmobOnlyState()
    {
        callAdmobOnlyLocations.Clear();

        // Live objects: catches a tick that is not saved yet, and the play-mode instance.
        Type adControllerType = GetTypeFromAllAssemblies("AdController");
        if (adControllerType != null)
        {
            foreach (Object o in Resources.FindObjectsOfTypeAll(adControllerType))
            {
                var comp = o as Component;
                if (comp == null || !comp.gameObject.scene.IsValid() || (comp.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
                try
                {
                    var prop = new SerializedObject(comp).FindProperty("callAdmobOnly");
                    if (prop != null && prop.boolValue)
                        callAdmobOnlyLocations.Add($"Object \"{comp.gameObject.name}\" in scene {DescribeScenePath(comp.gameObject.scene.path)}");
                }
                catch { /* intentionally silent: an unreadable component just isn't reported, the saved-file scan below still runs */ }
            }
        }

        // Saved files: every prefab (the AdController normally lives in the AdsInitializer prefab) and every scene in the
        // build. A tick is stored either as "callAdmobOnly: 1" or as a prefab-instance override ("propertyPath: callAdmobOnly" / "value: 1").
        var paths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
        foreach (var scene in EditorBuildSettings.scenes)
            if (scene != null && scene.enabled && !string.IsNullOrEmpty(scene.path)) paths.Add(scene.path);

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        foreach (string path in paths.Distinct())
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(projectRoot, path));
                if (text.IndexOf("callAdmobOnly", StringComparison.Ordinal) < 0) continue;
                if (CallAdmobOnlyOnRegex.IsMatch(text)) callAdmobOnlyLocations.Add($"Saved file {path}");
            }
            catch { /* intentionally silent: a file that cannot be read as text (binary serialization, locked) is skipped */ }
        }
    }

    private void FetchManifests()
    {
        string androidManifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
        manifestExists = File.Exists(androidManifestPath);
        manifestContent = manifestExists ? File.ReadAllText(androidManifestPath) : "";

        string upmManifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        upmManifestContent = File.Exists(upmManifestPath) ? File.ReadAllText(upmManifestPath) : "";

    }

    private void ComputeDerivedState()
    {
        // Derived once here so OnGUI and ExportValidationPdf both read the same values
        // instead of each recomputing them independently from the fields above.
        isGoogleAdapterInstalled = installedMaxAdapters.Contains("google") || installedMaxAdapters.Contains("googleadmanager") || installedMaxAdapters.Contains("admob");
        activeGmaAppId = currentTarget == BuildTarget.Android ? gmaAndroidAppId : gmaIosAppId;
        activeMaxAppId = currentTarget == BuildTarget.Android ? maxAdMobAndroidId : maxAdMobIosId;
    }

    private bool CheckAdMobAndroidFiles()
    {
        string[] possibleDirs = {
            Path.Combine(Application.dataPath, "Plugins/Android"),
            Path.Combine(Application.dataPath, "Plugin/Android")
        };

        foreach (var dir in possibleDirs)
        {
            if (Directory.Exists(dir))
            {
                try
                {
                    var entries = Directory.GetFileSystemEntries(dir, "*.*", SearchOption.AllDirectories);
                    if (entries.Any(f => {
                        string fn = Path.GetFileName(f).ToLower();
                        return !fn.EndsWith(".meta") && (fn.Contains("googlemobileads") || fn.Contains("gma"));
                    }))
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Finz Validation] Failed scanning '{dir}' for AdMob Android files: {ex.Message}");
                }
            }
        }
        return false;
    }

    private bool CheckAdMobIosFiles()
    {
        string[] possibleDirs = {
            Path.Combine(Application.dataPath, "Plugins/iOS"),
            Path.Combine(Application.dataPath, "Plugin/iOS"),
            Path.Combine(Application.dataPath, "Plugins/IOS"),
            Path.Combine(Application.dataPath, "Plugin/IOS")
        };

        foreach (var dir in possibleDirs)
        {
            if (Directory.Exists(dir))
            {
                try
                {
                    var entries = Directory.GetFileSystemEntries(dir, "*.*", SearchOption.AllDirectories);
                    if (entries.Any(f => {
                        string fn = Path.GetFileName(f).ToLower();
                        return !fn.EndsWith(".meta") && (fn.Contains("gadu") || fn.Contains("googlemobileads") || fn.Contains("unity-plugin-library"));
                    }))
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Finz Validation] Failed scanning '{dir}' for AdMob iOS files: {ex.Message}");
                }
            }
        }
        return false;
    }

    // --- STRUCTURAL FIREBASE SCANNER ---
    private void FetchFirebaseSettings()
    {
        firebaseConfigFound = false;
        firebaseDetectedFilePath = "";
        firebaseDetectedProjectId = "";
        firebaseDetectedAppId = "";
        firebaseDetectedPackageName = "";
        firebasePackageMatch = false;
        isFirebaseStandardFileName = false;
        firebaseConflictWarning = "";

        try
        {
            IEnumerable<string> allFiles = Directory.EnumerateFiles(Application.dataPath, "*.*", SearchOption.AllDirectories);

            // A config is "better" when its package matches the bundle id (2) and it has the standard file
            // name (1), so a stray backup copy can't win just because it was enumerated first.
            int androidScore = -1;
            int iosScore = -1;

            bool androidJsonFound = false;
            string androidJsonPath = "";
            string androidProjId = "";
            string androidAppId = "";
            string androidPkg = "";

            bool iosPlistFound = false;
            string iosPlistPath = "";
            string iosProjId = "";
            string iosAppId = "";
            string iosBundle = "";

            foreach (var file in allFiles)
            {
                // Only these extensions can hold a Firebase config (see the checks below). Opening
                // every other file (textures, audio, models, .aar/.jar...) made this scan take
                // minutes on Windows, where antivirus inspects each read.
                string ext = Path.GetExtension(file).ToLower();
                if (!(ext == ".json" || ext == ".plist" || ext == ".xml" || ext == ".txt" || ext.Length == 0))
                    continue;

                if (androidScore >= 3 && iosScore >= 3) break;

                // The Firebase Unity SDK generates this editor-only copy (from either platform's config); it isn't an Android config
                if (Path.GetFileName(file).Equals("google-services-desktop.json", StringComparison.OrdinalIgnoreCase)) continue;

                try { if (new FileInfo(file).Length > 512 * 1024) continue; } catch { continue; }

                string content;
                // intentionally silent: skipping one unreadable file out of a whole-project
                // scan isn't an error worth surfacing per-file; the outer catch below still
                // reports genuine scan failures
                try { content = File.ReadAllText(file); } catch { continue; }

                if (ext == ".json" || ext == ".txt" || string.IsNullOrEmpty(ext))
                {
                    if (content.Contains("\"project_info\"") && content.Contains("\"mobilesdk_app_id\"") && content.Contains("\"project_id\""))
                    {
                        // A google-services.json can hold several clients; prefer the one for this bundle id.
                        string foundPkg = "";
                        bool pkgMatchesBundle = false;
                        foreach (Match mPkg in Regex.Matches(content, @"\""package_name\""\s*:\s*\""([^\""]+)\"""))
                        {
                            string candidatePkg = mPkg.Groups[1].Value;
                            if (foundPkg.Length == 0) foundPkg = candidatePkg;
                            if (string.Equals(candidatePkg, bundleIdentifier, StringComparison.OrdinalIgnoreCase))
                            {
                                foundPkg = candidatePkg;
                                pkgMatchesBundle = true;
                                break;
                            }
                        }

                        int score = (pkgMatchesBundle ? 2 : 0) + (Path.GetFileName(file).Equals("google-services.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                        if (score > androidScore)
                        {
                            androidScore = score;
                            androidJsonFound = true;
                            androidJsonPath = "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
                            androidPkg = foundPkg;

                            var mProj = Regex.Match(content, @"\""project_id\""\s*:\s*\""([^\""]+)\""");
                            androidProjId = mProj.Success ? mProj.Groups[1].Value : "";

                            var mApp = Regex.Match(content, @"\""mobilesdk_app_id\""\s*:\s*\""([^\""]+)\""");
                            androidAppId = mApp.Success ? mApp.Groups[1].Value : "";
                        }
                    }
                }

                if (ext == ".plist" || ext == ".xml" || ext == ".txt" || string.IsNullOrEmpty(ext))
                {
                    if (content.Contains("<key>GOOGLE_APP_ID</key>") && content.Contains("<key>PROJECT_ID</key>") &&
                       (content.Contains("<plist") || content.Contains("<key>API_KEY</key>")))
                    {
                        var mBundle = Regex.Match(content, @"<key>BUNDLE_ID</key>\s*<string>([^<]+)</string>");
                        string plistBundle = mBundle.Success ? mBundle.Groups[1].Value : "";

                        int score = (string.Equals(plistBundle, bundleIdentifier, StringComparison.OrdinalIgnoreCase) ? 2 : 0) +
                                    (Path.GetFileName(file).Equals("GoogleService-Info.plist", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                        if (score > iosScore)
                        {
                            iosScore = score;
                            iosPlistFound = true;
                            iosPlistPath = "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
                            iosBundle = plistBundle;

                            var mProj = Regex.Match(content, @"<key>PROJECT_ID</key>\s*<string>([^<]+)</string>");
                            iosProjId = mProj.Success ? mProj.Groups[1].Value : "";

                            var mApp = Regex.Match(content, @"<key>GOOGLE_APP_ID</key>\s*<string>([^<]+)</string>");
                            iosAppId = mApp.Success ? mApp.Groups[1].Value : "";
                        }
                    }
                }
            }

            if (currentTarget == BuildTarget.Android)
            {
                if (androidJsonFound)
                {
                    firebaseConfigFound = true;
                    firebaseDetectedFilePath = androidJsonPath;
                    firebaseDetectedProjectId = androidProjId;
                    firebaseDetectedAppId = androidAppId;
                    firebaseDetectedPackageName = androidPkg;
                    firebasePackageMatch = string.Equals(bundleIdentifier, androidPkg, StringComparison.OrdinalIgnoreCase);
                    isFirebaseStandardFileName = Path.GetFileName(androidJsonPath).Equals("google-services.json", StringComparison.OrdinalIgnoreCase);
                }

                if (iosPlistFound)
                {
                    firebaseConflictWarning = $"Warning: iOS Plist detected ({Path.GetFileName(iosPlistPath)}) in an Android build.";
                }
            }
            else if (currentTarget == BuildTarget.iOS)
            {
                if (iosPlistFound)
                {
                    firebaseConfigFound = true;
                    firebaseDetectedFilePath = iosPlistPath;
                    firebaseDetectedProjectId = iosProjId;
                    firebaseDetectedAppId = iosAppId;
                    firebaseDetectedPackageName = iosBundle;
                    firebasePackageMatch = string.Equals(bundleIdentifier, iosBundle, StringComparison.OrdinalIgnoreCase);
                    isFirebaseStandardFileName = Path.GetFileName(iosPlistPath).Equals("GoogleService-Info.plist", StringComparison.OrdinalIgnoreCase);
                }

                if (androidJsonFound)
                {
                    firebaseConflictWarning = $"Warning: Android JSON detected ({Path.GetFileName(androidJsonPath)}) in an iOS build.";
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Validator] Error scanning Firebase files: {ex.Message}");
        }
    }

    // --- FETCH EXTERNAL DEPENDENCY MANAGER SETTINGS ---
    private void FetchEdmSettings()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../ProjectSettings/GvhProjectSettings.xml"));
        string xmlContent = File.Exists(path) ? File.ReadAllText(path) : "";

        edmUseGradleDaemon = GetEdmSetting("GooglePlayServices.UseGradleDaemon", true, xmlContent);
        edmAutoResolve = GetEdmSetting("GooglePlayServices.AutoResolverEnabled", true, xmlContent);
        edmResolveOnBuild = GetEdmSetting("GooglePlayServices.AutoResolveOnBuild", true, xmlContent);
        edmInstallAndroidPackages = GetEdmSetting("GooglePlayServices.AndroidPackageInstallationEnabled", true, xmlContent);
    }

    private bool GetEdmSetting(string key, bool defaultVal, string xmlContent)
    {
        if (!string.IsNullOrEmpty(xmlContent))
        {
            var match = Regex.Match(xmlContent, $@"<projectSetting\s+name=\""{key}\""\s+value=\""(True|False)\""\s*/>", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Groups[1].Value.Equals("True", StringComparison.OrdinalIgnoreCase);
            }
        }
        return EditorPrefs.GetBool(key, defaultVal); // EDM itself stores its settings in EditorPrefs — this reads its real values, not our test state
    }

    // --- FETCH APPLOVIN MAX SETTINGS ---
    private void FetchMaxSettings()
    {
        maxSdkVersion = "";
        maxSdkKey = ""; 
        maxPrivacyUrl = ""; 
        maxAdMobAndroidId = "";
        maxAdMobIosId = "";
        maxAdReviewEnabled = false; 
        maxTermsFlowEnabled = false; 
        maxGdprFlowEnabled = false; 
        maxOverrideTracking = false; 
        maxLocalizeTracking = false;
        maxVerboseLoggingEnabled = false;
        appLovinSettingsFound = false;
        UpdateSettingsReadability("AppLovinSettings.asset", null);

        Type maxSdkType = _cachedMaxSdkType ??= GetTypeFromAllAssemblies("MaxSdk");
        if (maxSdkType != null)
        {
            var verProp = maxSdkType.GetProperty("Version", BindingFlags.Public | BindingFlags.Static);
            if (verProp != null) maxSdkVersion = verProp.GetValue(null) as string;
        }
        if (string.IsNullOrEmpty(maxSdkVersion))
        {
            if (packageVersions.ContainsKey("com.applovin.mediation.ads")) maxSdkVersion = packageVersions["com.applovin.mediation.ads"];
            else if (packageVersions.ContainsKey("com.applovin.max")) maxSdkVersion = packageVersions["com.applovin.max"];
        }

        string targetPath = "";
        string[] guids = AssetDatabase.FindAssets("AppLovinSettings");
        foreach (var guid in guids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                targetPath = p;
                break;
            }
        }

        if (!string.IsNullOrEmpty(targetPath))
        {
            appLovinSettingsFound = true;
            UpdateSettingsReadability("AppLovinSettings.asset", targetPath);
            try 
            {
                string rawText = File.ReadAllText(targetPath);
                maxSdkKey = ExtractYamlString(rawText, "sdkkey:");
                maxAdMobAndroidId = ExtractYamlString(rawText, "admobandroidappid:");
                maxAdMobIosId = ExtractYamlString(rawText, "admobiosappid:");

                string lowerYaml = rawText.ToLower();
                if (lowerYaml.Contains("adreviewenabled: 1") || lowerYaml.Contains("qualityserviceenabled: 1")) maxAdReviewEnabled = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Finz Validation] Failed parsing AppLovinSettings.asset: {ex.Message}");
            }
        }

        // "Enable Verbose Logging" lives in EditorPrefs (AppLovin Integration Manager > Other Settings), not in the settings asset.
        maxVerboseLoggingEnabled = EditorPrefs.GetBool("com.applovin.verbose_logging_enabled", false);

        string internalJsonPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../ProjectSettings/AppLovinInternalSettings.json"));
        if (File.Exists(internalJsonPath))
        {
            try
            {
                string jsonText = File.ReadAllText(internalJsonPath);
                var urlMatch = Regex.Match(jsonText, @"\""consentFlowPrivacyPolicyUrl\""\s*:\s*\""([^\""]*)\""");
                if (urlMatch.Success) maxPrivacyUrl = urlMatch.Groups[1].Value;

                if (Regex.IsMatch(jsonText, @"\""consentFlowEnabled\""\s*:\s*true", RegexOptions.IgnoreCase)) maxTermsFlowEnabled = true;
                if (Regex.IsMatch(jsonText, @"\""shouldShowTermsAndPrivacyPolicyAlertInGDPR\""\s*:\s*true", RegexOptions.IgnoreCase)) maxGdprFlowEnabled = true;
                if (Regex.IsMatch(jsonText, @"\""overrideDefaultUserTrackingUsageDescriptions\""\s*:\s*true", RegexOptions.IgnoreCase)) maxOverrideTracking = true;
                if (Regex.IsMatch(jsonText, @"\""userTrackingUsageLocalizationEnabled\""\s*:\s*true", RegexOptions.IgnoreCase)) maxLocalizeTracking = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Finz Validation] Failed parsing AppLovinInternalSettings.json: {ex.Message}");
            }
        }

        isMaxInstalled = appLovinSettingsFound ||
                         File.Exists(internalJsonPath) ||
                         AssetDatabase.IsValidFolder("Assets/MaxSdk") ||
                         upmManifestContent.Contains("applovin");

        isMaxMigratedToUpm = false;
        try
        {
            Type integrationManagerType = _cachedAppLovinIntegrationManagerType ??= GetTypeFromAllAssemblies("AppLovinIntegrationManager");
            PropertyInfo isInPackageManagerProp = integrationManagerType?.GetProperty("IsPluginInPackageManager", BindingFlags.Public | BindingFlags.Static);
            if (isInPackageManagerProp != null && isInPackageManagerProp.GetValue(null) is bool migrated)
            {
                isMaxMigratedToUpm = migrated;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Validation] Failed checking AppLovin MAX UPM migration state: {ex.Message}");
        }
    }

    // --- FETCH GOOGLE MOBILE ADS (ADMOB) SETTINGS ---
    private void FetchGoogleMobileAdsSettings()
    {
        gmaSettingsFound = false;
        gmaSdkVersion = "";
        gmaAndroidAppId = "";
        gmaIosAppId = "";
        gmaEnableGradlePreprocessor = false;
        gmaEnableKotlinxCoroutines = false;
        UpdateSettingsReadability("GoogleMobileAdsSettings.asset", null);

        try
        {
            string gmaDir = Path.Combine(Application.dataPath, "GoogleMobileAds");
            string[] manifestFiles = Directory.Exists(gmaDir) 
                ? Directory.GetFiles(gmaDir, "GoogleMobileAds_version-*", SearchOption.TopDirectoryOnly)
                : Directory.GetFiles(Application.dataPath, "GoogleMobileAds_version-*", SearchOption.AllDirectories);

            foreach (var f in manifestFiles)
            {
                string fileName = Path.GetFileName(f);
                var match = Regex.Match(fileName, @"GoogleMobileAds_version-([0-9\.]+)(?:_manifest)?");
                if (match.Success)
                {
                    gmaSdkVersion = match.Groups[1].Value;
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Validation] Failed scanning for GoogleMobileAds version file: {ex.Message}");
        }

        if (string.IsNullOrEmpty(gmaSdkVersion))
        {
            Type gmaVerType = GetTypeFromAllAssemblies("GoogleMobileAdsVersion");
            if (gmaVerType != null)
            {
                var field = gmaVerType.GetField("Version", BindingFlags.Public | BindingFlags.Static);
                if (field != null) gmaSdkVersion = field.GetValue(null) as string;
            }
            if (string.IsNullOrEmpty(gmaSdkVersion) && packageVersions.ContainsKey("com.google.ads.mobile"))
            {
                gmaSdkVersion = packageVersions["com.google.ads.mobile"];
            }
        }

        string gmaPath = "Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset";
        if (!File.Exists(gmaPath))
        {
            string[] guids = AssetDatabase.FindAssets("GoogleMobileAdsSettings");
            foreach (var guid in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                {
                    gmaPath = p;
                    break;
                }
            }
        }

        if (File.Exists(gmaPath))
        {
            gmaSettingsFound = true;
            UpdateSettingsReadability("GoogleMobileAdsSettings.asset", gmaPath);
            try
            {
                string rawText = File.ReadAllText(gmaPath);
                gmaAndroidAppId = ExtractYamlString(rawText, "admobandroidappid:");
                gmaIosAppId = ExtractYamlString(rawText, "admobiosappid:");

                string lower = rawText.ToLower();
                if (lower.Contains("enablegradlebuildpreprocessor: 1")) gmaEnableGradlePreprocessor = true;
                if (lower.Contains("enablekotlinxcoroutinespackagingoption: 1") || lower.Contains("enablekotlinxcoroutines: 1")) gmaEnableKotlinxCoroutines = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Finz Validation] Failed parsing GoogleMobileAdsSettings.asset: {ex.Message}");
            }
        }
    }

    // Settings assets (AppLovin / Google Mobile Ads) that exist but are saved in Unity's binary format (Project Settings > Editor >
    // Asset Serialization = Mixed / Force Binary). Their values are read as text above, so for these files the values cannot be known.
    private readonly List<string> unreadableSettingsAssets = new List<string>();

    private static bool IsTextSerialized(string assetPath)
    {
        try
        {
            using (var fs = new FileStream(assetPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var head = new byte[5];
                int n = fs.Read(head, 0, head.Length);
                return n < head.Length || Encoding.ASCII.GetString(head) == "%YAML"; // text assets start with "%YAML 1.1"
            }
        }
        catch (Exception) { return true; } // can't tell - don't claim it is unreadable
    }

    // Records (or clears) the "saved as binary" state for one settings file; pass null when the file doesn't exist.
    private void UpdateSettingsReadability(string fileName, string assetPathOrNull)
    {
        unreadableSettingsAssets.RemoveAll(p => Path.GetFileName(p) == fileName);
        if (assetPathOrNull != null && File.Exists(assetPathOrNull) && !IsTextSerialized(assetPathOrNull)) unreadableSettingsAssets.Add(assetPathOrNull);
    }

    private string UnreadableSettingsMessage()
    {
        return "These settings files are saved in a binary format, so the checklist cannot read their values:\n\n" +
               string.Join("\n", unreadableSettingsAssets.Select(p => "•  " + p)) +
               "\n\nRows that depend on them (AppLovin SDK Key, AdMob App ID, MAX Ad Review, Gradle pre-processor, kotlinx.coroutines) can show failures that are not real." +
               $"\n\nThis project's Asset Serialization mode is \"{EditorSettings.serializationMode}\".";
    }

    // Modal on purpose, like the Call Admob Only dialog: a banner can be scrolled past, a dialog cannot.
    private void PromptSwitchToForceText()
    {
        if (this == null || unreadableSettingsAssets.Count == 0) return;
        bool switchNow = EditorUtility.DisplayDialog("Settings files can't be read",
            UnreadableSettingsMessage() +
            "\n\nSwitch the project to Force Text? The files above are re-saved as text; other assets stay as they are until they are next saved. " +
            "If the project is under version control, expect those files to show as changed.",
            "Switch to Force Text", "Not now");
        if (switchNow) SwitchToForceTextAndReserialize();
    }

    private void SwitchToForceTextAndReserialize()
    {
        var paths = unreadableSettingsAssets.ToList();
        try
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            AssetDatabase.SaveAssets();
            AssetDatabase.ForceReserializeAssets(paths);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Validation] Could not switch to Force Text: {ex.Message}");
        }

        FetchMaxSettings();
        FetchGoogleMobileAdsSettings();
        Repaint();

        if (unreadableSettingsAssets.Count > 0)
            EditorUtility.DisplayDialog("Still can't read", "Some settings files are still saved in a binary format:\n\n" +
                string.Join("\n", unreadableSettingsAssets.Select(p => "•  " + p)) + "\n\nRe-save them from their inspectors (change a value and change it back), then press Re-run Verification.", "OK");
        else
            Debug.Log("[Finz Validation] Switched Asset Serialization to Force Text and re-saved the settings files. Press Re-run Verification to refresh the results.");
    }

    private void DrawUnreadableSettingsBanner()
    {
        if (unreadableSettingsAssets.Count == 0) return;
        EditorGUILayout.HelpBox(UnreadableSettingsMessage(), MessageType.Warning);
        if (GUILayout.Button("Switch to Force Text and re-save these files", GUILayout.Height(24)))
            EditorApplication.delayCall += PromptSwitchToForceText; // after this layout pass, not in the middle of it
        GUILayout.Space(10);
    }

    private string ExtractYamlString(string yamlText, string keyLower)
    {
        string[] lines = yamlText.Split('\n');
        foreach (var l in lines)
        {
            if (l.Trim().ToLower().StartsWith(keyLower))
            {
                int colonIdx = l.IndexOf(':');
                if (colonIdx >= 0)
                {
                    string val = l.Substring(colonIdx + 1).Trim();
                    if (val.StartsWith("\"") && val.EndsWith("\"") && val.Length >= 2) val = val.Substring(1, val.Length - 2);
                    else if (val.StartsWith("'") && val.EndsWith("'") && val.Length >= 2) val = val.Substring(1, val.Length - 2);
                    return val.Trim();
                }
            }
        }
        return "";
    }

    // ---- MAX adapters: every adapter found in the project, with its Android / iOS version ----

    private class AdapterInfo
    {
        public string key;            // normalized name used in package ids / folder names ("google", "unityads", ...)
        public string displayName;
        public string androidVersion = "";
        public string iosVersion = "";
        public string source = "";    // "Package Manager" or "Assets"
    }

    private readonly Dictionary<string, AdapterInfo> maxAdapterInfos = new Dictionary<string, AdapterInfo>();

    // The adapters your team uses most - listed as "not installed" when missing.
    private static readonly string[] CommonAdapterKeys =
    {
        "bidmachine", "bigoads", "fyber", "facebook", "googleadmanager", "google", "inmobi", "vungle", "mintegral", "bytedance", "unityads", "verve", "yandex"
    };

    private static string AdapterDisplayName(string key)
    {
        switch (key)
        {
            case "google": return "Google AdMob";
            case "googleadmanager": return "Google Ad Manager";
            case "facebook": return "Meta Audience Network (Facebook)";
            case "bytedance": return "Pangle";
            case "vungle": return "Liftoff (Vungle)";
            case "fyber": return "DT Exchange (Fyber)";
            case "unityads": return "Unity Ads";
            case "bidmachine": return "BidMachine";
            case "bigoads": return "Bigo Ads";
            case "inmobi": return "InMobi";
            case "mintegral": return "Mintegral";
            case "verve": return "Verve";
            case "yandex": return "Yandex";
            default: return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(key.ToLower());
        }
    }

    // AppLovin's UPM adapter versions pack the real version into one number: "25050000.0.0" = 25.5.0.0,
    // "4210000.0.0" = 4.21.0.0, "801070001.0.0" = 8.1.7.0.1 (two digits per component, counted from the right).
    private static string DecodeAdapterPackageVersion(string packageVersion)
    {
        if (string.IsNullOrEmpty(packageVersion)) return "";
        string head = packageVersion.Split('.')[0];
        if (head.Length == 0 || !head.All(char.IsDigit)) return packageVersion;

        var parts = new List<string>();
        while (head.Length > 2)
        {
            parts.Insert(0, int.Parse(head.Substring(head.Length - 2)).ToString());
            head = head.Substring(0, head.Length - 2);
        }
        parts.Insert(0, int.Parse(head).ToString());
        return string.Join(".", parts.ToArray());
    }

    private AdapterInfo GetOrAddAdapter(string key)
    {
        AdapterInfo info;
        if (!maxAdapterInfos.TryGetValue(key, out info))
        {
            info = new AdapterInfo { key = key, displayName = AdapterDisplayName(key) };
            maxAdapterInfos[key] = info;
        }
        return info;
    }

    private void CollectMaxAdapters()
    {
        maxAdapterInfos.Clear();

        // 1) Package Manager: com.applovin.mediation.adapters.<name>.(android|ios) (and ...dsp.<name>...)
        var nameRegex = new Regex(@"^com\.applovin\.mediation\.(?:adapters|dsp)\.([a-z0-9\-]+)\.(android|ios)$");
        var packageNames = new HashSet<string>(packageVersions.Keys);
        foreach (Match m in Regex.Matches(upmManifestContent, @"\""(com\.applovin\.mediation\.(?:adapters|dsp)\.[a-z0-9\-]+\.(?:android|ios))\""")) packageNames.Add(m.Groups[1].Value);

        foreach (string packageName in packageNames)
        {
            var match = nameRegex.Match(packageName);
            if (!match.Success) continue;

            var info = GetOrAddAdapter(match.Groups[1].Value);
            info.source = "Package Manager";
            string version;
            string decoded = packageVersions.TryGetValue(packageName, out version) ? DecodeAdapterPackageVersion(version) : "";
            if (match.Groups[2].Value == "android") info.androidVersion = decoded; else info.iosVersion = decoded;
        }

        // 2) Assets: Assets/MaxSdk/Mediation/<Name>/Editor/Dependencies.xml (adapters imported the old way, not migrated yet)
        try
        {
            string mediationDir = Path.Combine(Application.dataPath, "MaxSdk/Mediation");
            if (Directory.Exists(mediationDir))
            {
                foreach (string dir in Directory.GetDirectories(mediationDir))
                {
                    string key = Path.GetFileName(dir).ToLower();
                    var info = GetOrAddAdapter(key);
                    if (string.IsNullOrEmpty(info.source)) info.source = "Assets";

                    string depsPath = Path.Combine(dir, "Editor/Dependencies.xml");
                    if (!File.Exists(depsPath)) continue;
                    string xml = File.ReadAllText(depsPath);

                    var android = Regex.Match(xml, @"androidPackage\s+spec=""[^""]*applovin\.mediation[^""]*:([0-9][0-9\.]*)""", RegexOptions.IgnoreCase);
                    var ios = Regex.Match(xml, @"iosPod\s+name=""AppLovinMediation[^""]*""\s+version=""([0-9][0-9\.]*)""", RegexOptions.IgnoreCase);
                    if (android.Success && string.IsNullOrEmpty(info.androidVersion)) info.androidVersion = android.Groups[1].Value;
                    if (ios.Success && string.IsNullOrEmpty(info.iosVersion)) info.iosVersion = ios.Groups[1].Value;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Validation] Failed scanning Assets/MaxSdk/Mediation for adapters: {ex.Message}");
        }

        installedMaxAdapters.Clear();
        foreach (var key in maxAdapterInfos.Keys.OrderBy(k => AdapterDisplayName(k))) installedMaxAdapters.Add(key);
    }

    private static string FormatAdapterVersions(AdapterInfo info)
    {
        string android = string.IsNullOrEmpty(info.androidVersion) ? "not installed" : "v" + info.androidVersion;
        string ios = string.IsNullOrEmpty(info.iosVersion) ? "not installed" : "v" + info.iosVersion;
        return "Android " + android + "   |   iOS " + ios;
    }

    private List<AdapterInfo> GetSortedAdapterInfos()
    {
        return installedMaxAdapters.Where(k => maxAdapterInfos.ContainsKey(k)).Select(k => maxAdapterInfos[k]).ToList();
    }

    private string GetMissingCommonAdaptersText()
    {
        var missing = CommonAdapterKeys.Where(k => !maxAdapterInfos.ContainsKey(k)).Select(AdapterDisplayName).ToArray();
        return missing.Length == 0 ? "" : string.Join(", ", missing);
    }

    private void FetchPackageVersions()
    {
        packageVersions.Clear();
        installedMaxAdapters.Clear();

        try
        {
            var packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            foreach (var p in packages) packageVersions[p.name] = p.version;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Validation] Failed reading registered packages: {ex.Message}");
        }

        string lockPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/packages-lock.json"));
        if (File.Exists(lockPath))
        {
            string lockJson = File.ReadAllText(lockPath);
            var matches = Regex.Matches(lockJson, @"\""([a-zA-Z0-9_\.\-]+)\""\s*:\s*\{[^}]*\""version\""\s*:\s*\""([^\""]+)\""");
            foreach (Match m in matches)
            {
                if (!packageVersions.ContainsKey(m.Groups[1].Value) || string.IsNullOrEmpty(packageVersions[m.Groups[1].Value]))
                    packageVersions[m.Groups[1].Value] = m.Groups[2].Value;
            }
        }

        CollectMaxAdapters();
    }

    private void OnLogMessageReceived(string condition, string stackTrace, LogType type)
    {
        if (!SessionState.GetBool(PREF_TEST_RUNNING, false)) return;
        if (condition.IndexOf("Start Ad Controller", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("StartAdController", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            if (!SessionState.GetBool(PREF_START_LOG, false))
            {
                SessionState.SetBool(PREF_START_LOG, true);
                Repaint();
            }
        }
    }

    private Component _adControllerInstCached;
    private Component _analysisInstCached;

    private void RuntimeTestUpdate()
    {
        if (!SessionState.GetBool(PREF_TEST_RUNNING, false) || !EditorApplication.isPlaying) return;

        var adControllerType = _cachedAdControllerType ??= GetTypeFromAllAssemblies("AdController");
        Component adControllerInst = _adControllerInstCached;
        if (adControllerType != null)
        {
            if (adControllerInst == null) adControllerInst = _adControllerInstCached = Object.FindFirstObjectByType(adControllerType) as Component;
            if (adControllerInst != null && !SessionState.GetBool(PREF_RES_ADCONTROLLER, false))
            {
                SessionState.SetBool(PREF_RES_ADCONTROLLER, true);
                Repaint();
            }
        }

        var analysisType = _cachedAnalysisManagerType ??= GetTypeFromAllAssemblies("FinzAnalysisManager");
        Component analysisInst = _analysisInstCached;
        if (analysisType != null)
        {
            if (analysisInst == null) analysisInst = _analysisInstCached = Object.FindFirstObjectByType(analysisType) as Component;
            if (analysisInst != null && !SessionState.GetBool(PREF_RES_ANALYSIS, false))
            {
                SessionState.SetBool(PREF_RES_ANALYSIS, true);
                Repaint();
            }
        }

        // Only probe until the AppsFlyer component has been found (the search walks every loaded component).
        if (currentActiveDefines.Contains("USE_APPSFLYER_6_15") && !SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false))
        {
            Component appsFlyerComp = FindAppsFlyerRuntimeComponent();
            if (appsFlyerComp != null)
            {
                SessionState.SetBool(PREF_RES_APPSFLYER_FOUND, true);
                bool isDDOL = appsFlyerComp.gameObject.scene.buildIndex < 0;
                SessionState.SetBool(PREF_RES_APPSFLYER_DDOL, isDDOL);

                string runtimeAppId = ReadStringProp(appsFlyerComp, new string[] { "appID", "appId", "iosAppId", "appID_iOS", "appleAppID" }, out _);
                bool appIdValid = !string.IsNullOrWhiteSpace(runtimeAppId);

                SessionState.SetBool(PREF_RES_APPSFLYER_APPID_VALID, appIdValid);
                SessionState.SetString(PREF_RES_APPSFLYER_APPID_VAL, runtimeAppId);
                Repaint();
            }
        }

        if (adControllerInst != null && !SessionState.GetBool(PREF_START_STATE, false))
        {
            if (CheckAdControllerState(adControllerInst))
            {
                SessionState.SetBool(PREF_START_STATE, true);
                Repaint();
            }
        }

        if (analysisInst != null && !SessionState.GetBool(PREF_START_EVENT, false))
        {
            if (CheckUnityEventWiring(analysisInst))
            {
                SessionState.SetBool(PREF_START_EVENT, true);
                Repaint();
            }
        }

        if (!SessionState.GetBool(PREF_START_SDK, false))
        {
            if (CheckMaxSdkInitialized())
            {
                SessionState.SetBool(PREF_START_SDK, true);
                Repaint();
            }
        }

        // The automatic Play Mode test ends by itself: shortly after everything has been detected, or on timeout.
        float elapsed = (float)(EditorApplication.timeSinceStartup - SessionState.GetFloat(PREF_TEST_STARTED_AT, 0f));
        bool startAdSeen = SessionState.GetBool(PREF_START_LOG, false) || SessionState.GetBool(PREF_START_STATE, false) ||
                           SessionState.GetBool(PREF_START_EVENT, false) || SessionState.GetBool(PREF_START_SDK, false);
        bool everythingSeen = SessionState.GetBool(PREF_RES_ADCONTROLLER, false) && SessionState.GetBool(PREF_RES_ANALYSIS, false) && startAdSeen &&
                              (!currentActiveDefines.Contains("USE_APPSFLYER_6_15") || SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false));
        if ((everythingSeen && elapsed > RuntimeTestSettleSeconds) || elapsed > RuntimeTestTimeoutSeconds)
        {
            EditorApplication.isPlaying = false;
        }
    }

    private Component FindAppsFlyerRuntimeComponent()
    {
        var allComps = Resources.FindObjectsOfTypeAll<Component>();
        foreach (var c in allComps)
        {
            if (c != null && c.gameObject.scene.IsValid() && c.GetType().Name.Contains("AppsFlyer"))
            {
                ReadStringProp(c, new string[] { "devKey", "dev_key", "appsFlyerDevKey", "devID", "devId" }, out bool found);
                if (found) return c;
            }
        }
        return null;
    }

    private string FetchAppsFlyerDevKey()
    {
        return FetchAppsFlyerComponentProperty(new string[] { "devKey", "dev_key", "appsFlyerDevKey", "devID", "devId" });
    }

    private string FetchAppsFlyerAppId()
    {
        return FetchAppsFlyerComponentProperty(new string[] { "appID", "appId", "iosAppId", "appID_iOS", "appleAppID" });
    }

    // Cleared by FetchProjectBasics; OnGUI and the PDF would otherwise rescan every prefab on each repaint.
    private readonly Dictionary<string, string> appsFlyerPropCache = new Dictionary<string, string>();

    private string FetchAppsFlyerComponentProperty(string[] possibleFieldNames)
    {
        string cacheKey = string.Join("|", possibleFieldNames);
        if (appsFlyerPropCache.TryGetValue(cacheKey, out string cachedValue)) return cachedValue;

        string result = ScanAppsFlyerComponentProperty(possibleFieldNames);
        appsFlyerPropCache[cacheKey] = result;
        return result;
    }

    // Developers sometimes type the AppsFlyer keys on the prefab instance in the scene without applying them to the
    // prefab asset (or the other way round), so a value counts if EITHER place has it: the first non-empty value wins,
    // scene instance first, then prefab assets. Only when every place is empty/missing is the result "".
    private string ScanAppsFlyerComponentProperty(string[] possibleFieldNames)
    {
        foreach (string val in CollectAppsFlyerPropertyValues(possibleFieldNames))
            if (!string.IsNullOrWhiteSpace(val)) return val;
        return "";
    }

    // Every value of the field across AppsFlyer components in loaded scenes (play-mode objects included) and prefab assets.
    private List<string> CollectAppsFlyerPropertyValues(string[] possibleFieldNames)
    {
        var values = new List<string>();

        var allComps = Resources.FindObjectsOfTypeAll<Component>();
        foreach (var c in allComps)
        {
            if (c != null && c.gameObject.scene.IsValid() && (c.gameObject.hideFlags & HideFlags.HideInHierarchy) == 0 && c.GetType().Name.Contains("AppsFlyer"))
            {
                string val = ReadStringProp(c, possibleFieldNames, out bool found);
                if (found) values.Add(val);
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:Prefab");
        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                var comps = prefab.GetComponentsInChildren<Component>(true);
                foreach (var c in comps)
                {
                    if (c != null && c.GetType().Name.Contains("AppsFlyer"))
                    {
                        string val = ReadStringProp(c, possibleFieldNames, out bool found);
                        if (found) values.Add(val);
                    }
                }
            }
        }
        return values;
    }

    private string ReadStringProp(Component c, string[] possibleFieldNames, out bool foundField)
    {
        foundField = false;
        try
        {
            SerializedObject so = new SerializedObject(c);
            foreach (var fieldName in possibleFieldNames)
            {
                var prop = so.FindProperty(fieldName);
                if (prop != null && prop.propertyType == SerializedPropertyType.String)
                {
                    foundField = true;
                    return prop.stringValue;
                }
                if (prop != null && prop.propertyType == SerializedPropertyType.Boolean) // bool fields (e.g. isDebug) come back as "1"/"0"
                {
                    foundField = true;
                    return prop.boolValue ? "1" : "0";
                }
            }
        }
        catch { /* intentionally silent: probing for an optional field across several possible names, a miss is expected and not an error */ }
        return "";
    }

    // "Is Debug" on the AppsFlyer object; true if it is ticked on the scene instance OR on a prefab asset (debug must never ship from either).
    private bool IsAppsFlyerDebugEnabled()
    {
        const string cacheKey = "isDebug(any)";
        if (!appsFlyerPropCache.TryGetValue(cacheKey, out string cached))
        {
            cached = CollectAppsFlyerPropertyValues(new string[] { "isDebug" }).Contains("1") ? "1" : "0";
            appsFlyerPropCache[cacheKey] = cached;
        }
        return cached == "1";
    }

    private bool CheckAdControllerState(Component adController)
    {
        Type type = adController.GetType();
        FieldInfo field = type.GetField("isSdkInitialized", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (field != null && field.FieldType == typeof(bool) && (bool)field.GetValue(adController)) return true;

        PropertyInfo prop = type.GetProperty("isSdkInitialized", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (prop != null && prop.PropertyType == typeof(bool) && (bool)prop.GetValue(adController)) return true;

        return false;
    }

    private bool CheckUnityEventWiring(Component manager)
    {
        FieldInfo[] fields = manager.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (var field in fields)
        {
            if (typeof(UnityEventBase).IsAssignableFrom(field.FieldType))
            {
                if (field.GetValue(manager) is UnityEventBase uEvent)
                {
                    int count = uEvent.GetPersistentEventCount();
                    for (int i = 0; i < count; i++)
                    {
                        string methodName = uEvent.GetPersistentMethodName(i);
                        if (string.Equals(methodName, "StartAdController", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
        }
        return false;
    }

    private bool CheckMaxSdkInitialized()
    {
        Type maxSdkType = _cachedMaxSdkType ??= GetTypeFromAllAssemblies("MaxSdk");
        if (maxSdkType != null)
        {
            MethodInfo isInitMethod = maxSdkType.GetMethod("IsInitialized", BindingFlags.Public | BindingFlags.Static);
            if (isInitMethod != null)
            {
                object res = isInitMethod.Invoke(null, null);
                if (res is bool b && b) return true;
            }
        }
        return false;
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            if (SessionState.GetBool(PREF_TEST_RUNNING, false))
            {
                SessionState.SetBool(PREF_TEST_RUNNING, false);
                SessionState.SetBool(PREF_TEST_COMPLETE, true);
                Repaint();
            }
        }
    }

    // Found types are cached (misses are not, the type may load later) - each uncached call walks every type in every assembly.
    private readonly Dictionary<string, Type> typeLookupCache = new Dictionary<string, Type>();

    private Type GetTypeFromAllAssemblies(string typeName)
    {
        if (typeLookupCache.TryGetValue(typeName, out Type cached) && cached != null) return cached;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            // intentionally silent: dynamic/reflection-only assemblies routinely throw
            // ReflectionTypeLoadException here, which is expected noise, not a real error
            try { foreach (var type in assembly.GetTypes()) { if (type.Name == typeName) { typeLookupCache[typeName] = type; return type; } } } catch { }
        }
        return null;
    }

    private void EnableScriptingSymbol(string symbol)
    {
        var group = EditorUserBuildSettings.selectedBuildTargetGroup;
        string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
        var list = defines.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
        
        if (!list.Contains(symbol))
        {
            list.Add(symbol);
            PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", list));
            FetchProjectMetadata();
            Repaint();
        }
    }

    // Serialized "Custom ... Template" toggle for each template file in ProjectSettings.asset.
    private static readonly Dictionary<string, string> TemplateToggleProps = new Dictionary<string, string>
    {
        { "AndroidManifest.xml", "useCustomMainManifest" },
        { "LauncherManifest.xml", "useCustomLauncherManifest" },
        { "mainTemplate.gradle", "useCustomMainGradleTemplate" },
        { "launcherTemplate.gradle", "useCustomLauncherGradleManifest" },
        { "baseProjectTemplate.gradle", "useCustomBaseGradleTemplate" },
        { "gradleTemplate.properties", "useCustomGradlePropertiesTemplate" },
        { "settingsTemplate.gradle", "useCustomGradleSettingsTemplate" },
    };

    // Cleared by FetchProjectBasics, so OnGUI and the PDF don't hit the disk once per repaint.
    private readonly Dictionary<string, bool> customTemplateCache = new Dictionary<string, bool>();

    // True when the template file exists and (for the templates Unity toggles) the matching
    // "Custom ... Template" player setting is switched on — a file alone does nothing.
    private bool CheckCustomTemplateExists(string fileName)
    {
        if (customTemplateCache.TryGetValue(fileName, out bool cached)) return cached;

        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android", fileName));
        bool result = File.Exists(path);

        if (result && TemplateToggleProps.TryGetValue(fileName, out string toggleProp))
        {
            var settings = Resources.FindObjectsOfTypeAll<PlayerSettings>();
            if (settings.Length > 0)
            {
                var prop = new SerializedObject(settings[0]).FindProperty(toggleProp);
                if (prop != null && !prop.boolValue) result = false;
            }
        }

        customTemplateCache[fileName] = result;
        return result;
    }

    private void OnGUI()
    {
        switch (phase)
        {
            case ValidationPhase.Idle: DrawIdleView(); break;
            case ValidationPhase.Running: DrawRunningView(); break;
            default: DrawResultsView(); break;
        }
    }

    private void OnInspectorUpdate()
    {
        // Keeps the "running" pulse animating between stages.
        if (phase == ValidationPhase.Running) Repaint();
    }

    private void DrawResultsView()
    {
        if (pendingExpandAllFoldouts && Event.current.type == EventType.Layout)
        {
            // Every section must be on screen for the summary to see all of its checks.
            foldoutProjectInfo = foldoutAdsIds = foldoutScriptingDef = foldoutPermissions = foldoutPackages = true;
            foldoutPlayerSettings = foldoutMaxSettings = foldoutGmaSettings = foldoutEdmSettings = foldoutFirebase = foldoutRuntime = true;
            pendingExpandAllFoldouts = false;
        }

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz Publishing Checklist", EditorStyles.toolbarButton, GUILayout.Width(170));
        GUILayout.FlexibleSpace();
        
        if (GUILayout.Button("↻ Re-run Verification", EditorStyles.toolbarButton, GUILayout.Width(140)))
        {
            StartVerificationFlow();
        }
        EditorGUILayout.EndHorizontal();

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        EditorGUILayout.BeginVertical(SectionStyle);

        DrawCallAdmobOnlyBanner();
        DrawUnreadableSettingsBanner();
        DrawSummaryCard();
        GUILayout.Space(15);

        // ==============================================================
        // 0. CRITICAL SAFETY CHECKS (a failure here must be impossible to miss)
        // ==============================================================
        BeginSectionRecord("0. Critical Safety Checks");
        GUILayout.Label("0. Critical Safety Checks", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        ValidatePlayerSettingRow("Call Admob Only (AdController)", !CallAdmobOnlyEnabled, "OFF",
            "ON - all MAX ad calls are disabled, only AdMob is called");
        EditorGUILayout.EndVertical();
        GUILayout.Space(15);

        // ==============================================================
        // 1. PROJECT INFO
        // ==============================================================
        activeRecordList = null;
        foldoutProjectInfo = EditorGUILayout.Foldout(foldoutProjectInfo, "1. Project Info", true, EditorStyles.foldoutHeader);
        if (foldoutProjectInfo)
        {
            BeginSectionRecord("1. Project Info");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            DrawMetadataRow("Date", currentDate);
            DrawSeparator();

            EditorGUILayout.BeginHorizontal(RowStyle);
            GUILayout.Label("Target Platform", GUILayout.Width(220));
            GUIStyle platformStyle = BoldLabelStyle;
            platformStyle.normal.textColor = currentTarget == BuildTarget.Android ? new Color(0.2f, 0.8f, 0.2f) : new Color(0.2f, 0.6f, 1f);
            GUILayout.Label(currentTarget.ToString().ToUpper(), platformStyle);
            EditorGUILayout.EndHorizontal();

            DrawMetadataRow("Company Name", string.IsNullOrEmpty(companyName) ? "NOT SET" : companyName);
            DrawMetadataRow("Product Name", string.IsNullOrEmpty(productName) ? "NOT SET" : productName);
            DrawMetadataRow("Package Name / Bundle ID", string.IsNullOrEmpty(bundleIdentifier) ? "NOT SET" : bundleIdentifier);

            DrawSeparator();

            DrawMetadataRow("Version (bundleVersion)", string.IsNullOrEmpty(version) ? "NOT SET" : version);
            DrawMetadataRow("Bundle Version Code", string.IsNullOrEmpty(buildVersionCode) ? "NOT SET" : buildVersionCode);

            DrawSeparator();
            DrawMetadataRow("Privacy Policy URL", string.IsNullOrEmpty(maxPrivacyUrl) ? "✖ MISSING / EMPTY" : maxPrivacyUrl, string.IsNullOrEmpty(maxPrivacyUrl));

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 2. ADS IDS
        // ==============================================================
        activeRecordList = null;
        foldoutAdsIds = EditorGUILayout.Foldout(foldoutAdsIds, "2. Ads Ids", true, EditorStyles.foldoutHeader);
        if (foldoutAdsIds)
        {
            BeginSectionRecord("2. Ads Ids");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            bool anyAdsEnabled = false;

#if USE_MAX
            anyAdsEnabled = true;
            GUILayout.Label(" AppLovin MAX", EditorStyles.boldLabel);
            DrawSeparator();
            
            ValidateAdId("AppLovin SDK Key", maxSdkKey);
            
            if (isGoogleAdapterInstalled)
            {
                if (currentTarget == BuildTarget.Android)
                {
                    ValidateAdId("AdMob App ID (Android)", maxAdMobAndroidId);
                }
                else if (currentTarget == BuildTarget.iOS)
                {
                    ValidateAdId("AdMob App ID (iOS)", maxAdMobIosId);
                }
            }

            ValidateAdId("Banner", AdsIds.BannerAdUnitId());
            ValidateAdId("MREC Banner (optional)", AdsIds.MRECBannerAdUnitId(), true);
            ValidateAdId("Interstitial", AdsIds.InterstitialAdUnitId());
            ValidateAdId("Rewarded", AdsIds.RewardedAdUnitId());

    #if THREE_TIER_INTER
            ValidateAdId("Interstitial Tier 1", AdsIds.InterstitialAdUnitIdTier1());
            ValidateAdId("Interstitial Tier 2", AdsIds.InterstitialAdUnitIdTier2());
            ValidateAdId("Interstitial Tier 3", AdsIds.InterstitialAdUnitIdTier3());
    #endif

    #if USE_MAX_OPENADS
            ValidateAdId("App Open", AdsIds.AppOpenAdUnitId_MAX());
    #endif
            GUILayout.Space(10);
#endif

#if USE_ADMOB_SIMPLE_BANNER || USE_ADMOB_MREC_BANNER || USE_ADMOB_STATIC_AD || USE_ADMOB_INTERSITITIAL_AD || USE_ADMOB_REWARD_AD || USE_ADMOB_REWARD_INTERSITITIAL_AD || USE_ADMOB_OPEN_AD_8_5
            anyAdsEnabled = true;
            GUILayout.Label(" Google AdMob", EditorStyles.boldLabel);
            DrawSeparator();
    #if USE_ADMOB_SIMPLE_BANNER
            ValidateAdId("AdMob Banner", AdsIds.BannerAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_MREC_BANNER
            ValidateAdId("AdMob MREC (optional)", AdsIds.MrecAdUnitIdAdmob(), true);
    #endif
    #if USE_ADMOB_STATIC_AD
            ValidateAdId("AdMob Static", AdsIds.StaticAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_INTERSITITIAL_AD
            ValidateAdId("AdMob Interstitial", AdsIds.InterstitialAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_REWARD_AD
            ValidateAdId("AdMob Rewarded", AdsIds.RewardAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_REWARD_INTERSITITIAL_AD
            ValidateAdId("AdMob Rewarded Interstitial", AdsIds.RewardIntersititialAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_OPEN_AD_8_5
            ValidateAdId("AdMob App Open Tier 1", AdsIds.AppOpenAdTier1());
            ValidateAdId("AdMob App Open Tier 2", AdsIds.AppOpenAdTier2());
            ValidateAdId("AdMob App Open Tier 3", AdsIds.AppOpenAdTier3());
    #endif
#endif

            if (currentActiveDefines.Contains("USE_APPSFLYER_6_15"))
            {
                if (anyAdsEnabled) GUILayout.Space(10);
                anyAdsEnabled = true;
                GUILayout.Label(" AppsFlyer", EditorStyles.boldLabel);
                DrawSeparator();
                
                string afDevKey = FetchAppsFlyerDevKey();
                ValidateAdId("AppsFlyer Dev Key", afDevKey);

                bool afDebugOn = IsAppsFlyerDebugEnabled(); // must be off on every platform
                ValidatePlayerSettingRow("AppsFlyer Is Debug", !afDebugOn, "Disabled", afDebugOn ? "Enabled" : "Disabled");

                if (currentTarget == BuildTarget.iOS)
                {
                    string afAppId = FetchAppsFlyerAppId();
                    Record("AppsFlyer App ID", string.IsNullOrWhiteSpace(afAppId) ? LevelFail : LevelPass, "Required for iOS (empty)");
                    EditorGUILayout.BeginHorizontal(RowStyle);
                    GUILayout.Label("AppsFlyer App ID", GUILayout.Width(220));
                    
                    if (string.IsNullOrWhiteSpace(afAppId))
                    {
                        GUIStyle redAlert = BoldLabelStyle;
                        redAlert.normal.textColor = Color.red;
                        GUILayout.Label("✖ REQUIRED FOR IOS (EMPTY)", redAlert);
                    }
                    else
                    {
                        using (new EditorGUI.DisabledScope(true)) { EditorGUILayout.TextField(afAppId, GUILayout.ExpandWidth(true)); }
                    }
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    // The AppsFlyer App ID is iOS-only; on any other platform it must stay empty.
                    string afAppId = FetchAppsFlyerAppId();
                    bool appIdEmpty = string.IsNullOrWhiteSpace(afAppId);
                    Record("AppsFlyer App ID", appIdEmpty ? LevelPass : LevelFail, "Must be empty on Android (iOS only) - currently set to \"" + afAppId + "\"");
                    EditorGUILayout.BeginHorizontal(RowStyle);
                    GUILayout.Label("AppsFlyer App ID", GUILayout.Width(220));
                    GUIStyle appIdStyle = BoldLabelStyle;
                    appIdStyle.normal.textColor = appIdEmpty ? new Color(0.2f, 0.8f, 0.2f) : Color.red;
                    GUILayout.Label(appIdEmpty ? "✔ Empty (correct for Android)" : "✖ MUST BE EMPTY ON ANDROID (" + afAppId + ")", appIdStyle);
                    EditorGUILayout.EndHorizontal();
                }
            }

            if (!anyAdsEnabled)
            {
                EditorGUILayout.HelpBox("No SDKs are currently enabled in the Scripting Define Symbols. Enable MAX, AdMob, or AppsFlyer to validate IDs.", MessageType.Warning);
            }

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 3. SCRIPTING DEFINITION
        // ==============================================================
        activeRecordList = null;
        foldoutScriptingDef = EditorGUILayout.Foldout(foldoutScriptingDef, "3. Scripting Definition", true, EditorStyles.foldoutHeader);
        if (foldoutScriptingDef)
        {
            BeginSectionRecord("3. Scripting Definition");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            ValidateScriptingSymbol("AdMob Paid Event (USE_ADMOB_PAID_EVENT)", "USE_ADMOB_PAID_EVENT");
            DrawSeparator();
            ValidateScriptingSymbol("AppsFlyer 6.15+ (USE_APPSFLYER_6_15)", "USE_APPSFLYER_6_15");
            DrawSeparator();

            if (isMaxInstalled) 
            {
                ValidateScriptingSymbol("AppLovin MAX (USE_MAX)", "USE_MAX");
                DrawSeparator();
            }

            ValidatePackageScriptingSymbol("Firebase Remote Config", "com.google.firebase.remote-config", "USE_REMOTE_CONFIG");
            ValidatePackageScriptingSymbol("Google Analytics", "com.google.firebase.analytics", "USE_FIREBASE");
            ValidatePackageScriptingSymbol("Firebase Crashlytics", "com.google.firebase.crashlytics", "USE_CRASHLYTICS");
            ValidatePackageScriptingSymbol("In-App Review", "com.google.play.review", "SHOW_NATIVE_RATE");

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 4. ANDROID PERMISSIONS
        // ==============================================================
        activeRecordList = null;
        if (currentTarget == BuildTarget.iOS)
        {
            // Android-only: nothing here is checked (or counted in the summary) for an iOS build
            GUILayout.Label("4. Android Permissions — not used in iOS builds", EditorStyles.miniLabel);
        }
        else
        {
            foldoutPermissions = EditorGUILayout.Foldout(foldoutPermissions, "4. Android Permissions", true, EditorStyles.foldoutHeader);
            if (foldoutPermissions)
            {
                BeginSectionRecord("4. Android Permissions");
                GUILayout.Space(5);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                GUILayout.Space(5);

                Record("AndroidManifest.xml", manifestExists ? LevelPass : LevelFail, "Not found in Plugins/Android");
                if (!manifestExists)
                {
                    GUIStyle redAlert = BoldLabelStyle;
                    redAlert.normal.textColor = Color.red;
                    GUILayout.Label("✖ ERROR: AndroidManifest.xml NOT FOUND in Plugins/Android", redAlert);
                    EditorGUILayout.HelpBox("The manifest file is entirely missing. Please generate it before validating permissions.", MessageType.Error);
                }
                else
                {
                    GUILayout.Label(" Mandatory Permissions", EditorStyles.boldLabel);
                    DrawSeparator();
                    ValidatePermissionRow("INTERNET", "android.permission.INTERNET", true);
                    ValidatePermissionRow("ACCESS_NETWORK_STATE", "android.permission.ACCESS_NETWORK_STATE", true);
                    ValidatePermissionRow("AD_ID (Google Play Services)", "com.google.android.gms.permission.AD_ID", true);
                    ValidatePermissionRow("READ_PHONE_STATE", "android.permission.READ_PHONE_STATE", true);
                    ValidatePermissionRow("ACCESS_WIFI_STATE", "android.permission.ACCESS_WIFI_STATE", true);

                    GUILayout.Space(10);
                    GUILayout.Label(" Optional Permissions", EditorStyles.boldLabel);
                    DrawSeparator();
                    ValidatePermissionRow("VIBRATE (Optional)", "android.permission.VIBRATE", false);
                    ValidatePermissionRow("POST_NOTIFICATIONS (Optional)", "android.permission.POST_NOTIFICATIONS", false);

                    GUILayout.Space(10);
                    GUILayout.Label(" Manifest Contents", EditorStyles.boldLabel);
                    DrawSeparator();
                    ValidateNoGameActivityRow();
                }

                GUILayout.Space(5);
                EditorGUILayout.EndVertical();
            }
        }

        GUILayout.Space(15);

        // ==============================================================
        // 5. PACKAGE DEPENDENCIES
        // ==============================================================
        activeRecordList = null;
        foldoutPackages = EditorGUILayout.Foldout(foldoutPackages, "5. Package Dependencies", true, EditorStyles.foldoutHeader);
        if (foldoutPackages)
        {
            BeginSectionRecord("5. Package Dependencies");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            bool edmInAssets = Directory.Exists(Path.Combine(Application.dataPath, "ExternalDependencyManager")) || 
                               Directory.Exists(Path.Combine(Application.dataPath, "PlayServicesResolver"));
            
            Record("No legacy EDM in Assets", edmInAssets ? LevelFail : LevelPass, "ExternalDependencyManager / PlayServicesResolver folder found in Assets");
            if (edmInAssets)
            {
                GUIStyle redAlert = BoldLabelStyle;
                redAlert.normal.textColor = Color.red;
                GUILayout.Label("✖ ERROR: Legacy EDM found in Assets directory!", redAlert);
                EditorGUILayout.HelpBox("External Dependency Manager must ONLY exist in the Package Manager. Delete the 'ExternalDependencyManager' or 'PlayServicesResolver' folder from your project Assets.", MessageType.Error);
                DrawSeparator();
            }

            GUILayout.Label(" Mandatory Packages", EditorStyles.boldLabel);
            DrawSeparator();
            ValidatePackageRow("External Dependency Manager", "com.google.external-dependency-manager", true);
            ValidatePackageRow("Firebase App (Core)", "com.google.firebase.app", true);
            ValidatePackageRow("Google Analytics (Firebase)", "com.google.firebase.analytics", true);
            if (currentTarget != BuildTarget.iOS) ValidatePackageRow("Google Android App Bundle", "com.google.android.appbundle", true); // Android-only

            GUILayout.Space(10);
            GUILayout.Label(" Optional Packages", EditorStyles.boldLabel);
            DrawSeparator();
            ValidatePackageRow("In-App Purchasing (Unity IAP)", "com.unity.purchasing", false);
            ValidatePackageRow("Firebase Crashlytics", "com.google.firebase.crashlytics", false);
            ValidatePackageRow("Firebase Cloud Messaging", "com.google.firebase.messaging", false);
            ValidatePackageRow("Firebase Remote Config", "com.google.firebase.remote-config", false);
            ValidatePackageRow("Google Play Common", "com.google.play.common", false);
            ValidatePackageRow("Google Play Core", "com.google.play.core", false);
            ValidatePackageRow("Google Play In-app Review", "com.google.play.review", false);

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 6. UNITY PLAYER SETTINGS
        // ==============================================================
        activeRecordList = null;
        foldoutPlayerSettings = EditorGUILayout.Foldout(foldoutPlayerSettings, "6. Unity Player Settings", true, EditorStyles.foldoutHeader);
        if (foldoutPlayerSettings)
        {
            BeginSectionRecord("6. Unity Player Settings");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            GUILayout.Label(" Build & Optimization Settings", EditorStyles.boldLabel);
            DrawSeparator();
            
            bool stripEngineValid = !PlayerSettings.stripEngineCode;
            ValidatePlayerSettingRow("Strip Engine Code", stripEngineValid, "Disabled", PlayerSettings.stripEngineCode ? "Enabled" : "Disabled");

            if (currentTarget == BuildTarget.iOS)
            {
                string iosCompression = GetIosCompressionMethod();
                ValidatePlayerSettingRow("iOS Compression Method", iosCompression == "LZ4HC", "LZ4HC", iosCompression ?? "Unknown (could not read)");
                ValidatePlayerSettingRow("Hide Home Button on iPhone X", PlayerSettings.iOS.hideHomeButton, "Enabled", PlayerSettings.iOS.hideHomeButton ? "Enabled" : "Disabled");
            }

            if (currentTarget != BuildTarget.iOS) // Android-only: iOS has no custom templates / Android configuration
            {
                GUILayout.Space(10);
                GUILayout.Label(" Publishing Custom Templates", EditorStyles.boldLabel);
                DrawSeparator();

                bool mainMan = CheckCustomTemplateExists("AndroidManifest.xml");
                ValidatePlayerSettingRow("Custom Main Manifest", mainMan, "Enabled", mainMan ? "Enabled" : "Disabled");

                bool launchMan = CheckCustomTemplateExists("LauncherManifest.xml");
                ValidatePlayerSettingRow("Custom Launcher Manifest", launchMan, "Enabled", launchMan ? "Enabled" : "Disabled");

                bool mainGrad = CheckCustomTemplateExists("mainTemplate.gradle");
                ValidatePlayerSettingRow("Custom Main Gradle Template", mainGrad, "Enabled", mainGrad ? "Enabled" : "Disabled");

                bool launchGrad = CheckCustomTemplateExists("launcherTemplate.gradle");
                ValidatePlayerSettingRow("Custom Launcher Gradle", launchGrad, "Enabled", launchGrad ? "Enabled" : "Disabled");

                bool baseGrad = CheckCustomTemplateExists("baseProjectTemplate.gradle");
                ValidatePlayerSettingRow("Custom Base Gradle", baseGrad, "Enabled", baseGrad ? "Enabled" : "Disabled");

                bool propGrad = CheckCustomTemplateExists("gradleTemplate.properties");
                ValidatePlayerSettingRow("Custom Gradle Properties", propGrad, "Enabled", propGrad ? "Enabled" : "Disabled");

                bool setGrad = CheckCustomTemplateExists("settingsTemplate.gradle");
                ValidatePlayerSettingRow("Custom Gradle Settings", setGrad, "Enabled", setGrad ? "Enabled" : "Disabled");

                bool proguard = CheckCustomTemplateExists("proguard-user.txt");
                ValidatePlayerSettingRow("Custom Proguard File", !proguard, "Disabled", proguard ? "Enabled" : "Disabled");

                GUILayout.Space(10);
                GUILayout.Label(" Android Configuration", EditorStyles.boldLabel);
                DrawSeparator();

                SerializedObject projectSettingsObj = new SerializedObject(Resources.FindObjectsOfTypeAll<PlayerSettings>()[0]);
                SerializedProperty appEntryProp = projectSettingsObj.FindProperty("androidApplicationEntry");
            
                bool isActivity = false;
                string actualEntry = "Activity (Default)";
                if (appEntryProp != null)
                {
                    int val = appEntryProp.intValue;
                    isActivity = (val == 1);
                    actualEntry = val == 1 ? "Activity" : (val == 2 ? "GameActivity" : (val == 0 ? "NONE SELECTED" : "Custom/Mixed"));
                }
                else
                {
                    isActivity = true;
                }
                ValidatePlayerSettingRow("Application Entry Point", isActivity, "Activity", actualEntry);

                bool hasArmV7 = (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARMv7) != 0;
                bool hasArm64 = (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0;
                bool archValid = hasArmV7 && hasArm64;
                ValidatePlayerSettingRow("Target Architectures", archValid, "ARMv7 + ARM64", archValid ? "ARMv7 + ARM64" : "Missing architectures");

                bool minApiValid = PlayerSettings.Android.minSdkVersion == AndroidSdkVersions.AndroidApiLevel25;
                ValidatePlayerSettingRow("Minimum API Level", minApiValid, "API Level 25 (Nougat)", PlayerSettings.Android.minSdkVersion.ToString());

                bool targetApiValid = (int)PlayerSettings.Android.targetSdkVersion >= 36;
                ValidatePlayerSettingRow("Target API Level", targetApiValid, "API Level 36 or higher", ((int)PlayerSettings.Android.targetSdkVersion).ToString());
            }

            GUILayout.Space(10);
            GUILayout.Label(" Resolution & Presentation", EditorStyles.boldLabel);
            DrawSeparator();

            bool orientationValid = PlayerSettings.defaultInterfaceOrientation == UIOrientation.AutoRotation;
            ValidatePlayerSettingRow("Default Orientation", orientationValid, "Auto Rotation", PlayerSettings.defaultInterfaceOrientation.ToString());

            bool fullScreenValid = PlayerSettings.fullScreenMode == FullScreenMode.FullScreenWindow;
            ValidatePlayerSettingRow("Fullscreen Mode", fullScreenValid, "Fullscreen Window", PlayerSettings.fullScreenMode.ToString());

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 7. APPLOVIN MAX SETTINGS
        // ==============================================================
        activeRecordList = null;
        foldoutMaxSettings = EditorGUILayout.Foldout(foldoutMaxSettings, "7. AppLovin MAX Settings", true, EditorStyles.foldoutHeader);
        if (foldoutMaxSettings)
        {
            BeginSectionRecord("7. AppLovin MAX Settings");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            Record("AppLovin MAX plugin", isMaxInstalled ? LevelPass : LevelFail, "Not detected in Packages or Assets");
            if (!isMaxInstalled)
            {
                GUIStyle redAlert = BoldLabelStyle;
                redAlert.normal.textColor = Color.red;
                GUILayout.Label("✖ ERROR: AppLovin MAX Plugin NOT FOUND", redAlert);
                EditorGUILayout.HelpBox("AppLovin MAX SDK was not detected in Packages or Assets.", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.BeginHorizontal(RowStyle);
                GUILayout.Label("MAX SDK Version", GUILayout.Width(260));
                GUIStyle verStyle = BoldLabelStyle;
                verStyle.normal.textColor = new Color(0.2f, 0.6f, 1f);
                GUILayout.Label(string.IsNullOrEmpty(maxSdkVersion) ? "Installed (Unknown Version)" : $"v{maxSdkVersion}", verStyle);
                EditorGUILayout.EndHorizontal();

                Record("Adapters migrated to UPM", isMaxMigratedToUpm ? LevelPass : LevelFail, "Adapters are still raw Assets — run \"Upgrade All Adapters and Migrate to UPM\"");
                EditorGUILayout.BeginHorizontal(RowStyle);
                GUILayout.Label("Adapters Migrated to UPM", GUILayout.Width(260));
                if (isMaxMigratedToUpm)
                {
                    GUIStyle okStyle = BoldLabelStyle;
                    okStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                    GUILayout.Label("✔ MIGRATED", okStyle);
                }
                else
                {
                    GUIStyle failStyle = BoldLabelStyle;
                    failStyle.normal.textColor = Color.red;
                    GUILayout.Label("✖ NOT MIGRATED", failStyle);
                }
                EditorGUILayout.EndHorizontal();
                if (!isMaxMigratedToUpm)
                {
                    EditorGUILayout.HelpBox("AppLovin MAX adapters are still installed as raw Assets instead of Unity Packages. Open Window > AppLovin MAX > Integration Manager and click \"Upgrade All Adapters and Migrate to UPM\" before publishing.", MessageType.Error);
                }

                DrawSeparator();

                ValidateOptionalSettingRow("Enable MAX Ad Review (Optional)", maxAdReviewEnabled);
                ValidatePlayerSettingRow("Terms and Privacy Policy Flow", maxTermsFlowEnabled, "Enabled", maxTermsFlowEnabled ? "Enabled" : "Disabled");
                ValidatePlayerSettingRow("Show Flow in GDPR Regions", maxGdprFlowEnabled, "Enabled", maxGdprFlowEnabled ? "Enabled" : "Disabled");
                ValidatePlayerSettingRow("Override User Tracking Desc.", !maxOverrideTracking, "Disabled", maxOverrideTracking ? "Enabled" : "Disabled");
                ValidatePlayerSettingRow("Localize User Tracking Desc.", maxLocalizeTracking, "Enabled", maxLocalizeTracking ? "Enabled" : "Disabled");
                ValidatePlayerSettingRow("Enable Verbose Logging", !maxVerboseLoggingEnabled, "Disabled", maxVerboseLoggingEnabled ? "Enabled" : "Disabled");

                GUILayout.Space(15);
                GUILayout.Label(" Installed MAX Adapters", EditorStyles.boldLabel);
                DrawSeparator();

                if (installedMaxAdapters.Count == 0)
                {
                    GUIStyle naStyle = LabelStyle;
                    naStyle.normal.textColor = Color.gray;
                    GUILayout.Label("   No Adapters Installed", naStyle);
                }
                else
                {
                    GUILayout.Label($"   {installedMaxAdapters.Count} adapter{(installedMaxAdapters.Count == 1 ? "" : "s")} installed", EditorStyles.miniLabel);
                    foreach (var adapter in GetSortedAdapterInfos())
                    {
                        EditorGUILayout.BeginHorizontal(RowStyle);
                        GUILayout.Label(adapter.displayName, GUILayout.Width(260));
                        GUIStyle passStyle = BoldLabelStyle;
                        passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                        GUILayout.Label("✔ " + FormatAdapterVersions(adapter), passStyle);
                        EditorGUILayout.EndHorizontal();
                    }
                }

                string missingAdapters = GetMissingCommonAdaptersText();
                if (missingAdapters.Length > 0)
                {
                    GUILayout.Space(4);
                    GUILayout.Label("   Not installed: " + missingAdapters, EditorStyles.miniLabel);
                }
            }

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 8. GOOGLE MOBILE ADS (ADMOB) SETTINGS
        // ==============================================================
        activeRecordList = null;
        foldoutGmaSettings = EditorGUILayout.Foldout(foldoutGmaSettings, "8. Google Mobile Ads (AdMob) Settings", true, EditorStyles.foldoutHeader);
        if (foldoutGmaSettings)
        {
            BeginSectionRecord("8. Google Mobile Ads (AdMob) Settings");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            Record("GoogleMobileAdsSettings.asset", gmaSettingsFound ? LevelPass : LevelFail, "Not found under Assets/GoogleMobileAds/Resources");
            if (!gmaSettingsFound)
            {
                GUIStyle redAlert = BoldLabelStyle;
                redAlert.normal.textColor = Color.red;
                GUILayout.Label("✖ ERROR: GoogleMobileAdsSettings.asset NOT FOUND", redAlert);
                EditorGUILayout.HelpBox("Google Mobile Ads settings asset was not found under Assets/GoogleMobileAds/Resources.", MessageType.Error);
            }
            else
            {
                EditorGUILayout.BeginHorizontal(RowStyle);
                GUILayout.Label("Google Mobile Ads SDK Version", GUILayout.Width(260));
                GUIStyle verStyle = BoldLabelStyle;
                verStyle.normal.textColor = new Color(0.2f, 0.6f, 1f);
                GUILayout.Label(string.IsNullOrEmpty(gmaSdkVersion) ? "Installed (Unknown Version)" : $"v{gmaSdkVersion}", verStyle);
                EditorGUILayout.EndHorizontal();

                DrawSeparator();

                string platformLabel = currentTarget == BuildTarget.Android ? "Android" : "iOS";
                bool isIdNotEmpty = !string.IsNullOrWhiteSpace(activeGmaAppId);
                bool doesMatchMax = !isGoogleAdapterInstalled || string.Equals(activeGmaAppId, activeMaxAppId, StringComparison.Ordinal);

                Record($"AdMob App ID ({platformLabel})", (!isIdNotEmpty || (isGoogleAdapterInstalled && !doesMatchMax)) ? LevelFail : LevelPass, !isIdNotEmpty ? "Empty / missing ID" : "Does not match the AdMob App ID set in MAX");
                EditorGUILayout.BeginHorizontal(RowStyle);
                GUILayout.Label($"AdMob App ID ({platformLabel})", GUILayout.Width(260));

                if (!isIdNotEmpty)
                {
                    GUIStyle failStyle = BoldLabelStyle;
                    failStyle.normal.textColor = Color.red;
                    GUILayout.Label("✖ EMPTY / MISSING ID", failStyle);
                }
                else if (isGoogleAdapterInstalled && !doesMatchMax)
                {
                    GUIStyle failStyle = BoldLabelStyle;
                    failStyle.normal.textColor = Color.red;
                    GUILayout.Label($"✖ MISMATCH WITH MAX (MAX: {activeMaxAppId})", failStyle);
                }
                else
                {
                    GUIStyle passStyle = BoldLabelStyle;
                    passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                    string matchText = isGoogleAdapterInstalled ? "✔ PASS (Matches MAX)" : "✔ PASS (Valid)";
                    GUILayout.Label($"{matchText} — {activeGmaAppId}", passStyle);
                }
                EditorGUILayout.EndHorizontal();

                DrawSeparator();

                ValidatePlayerSettingRow("Enable Gradle build pre-processor", gmaEnableGradlePreprocessor, "Enabled", gmaEnableGradlePreprocessor ? "Enabled" : "Disabled");
                ValidatePlayerSettingRow("Enable kotlinx.coroutines packaging", gmaEnableKotlinxCoroutines, "Enabled", gmaEnableKotlinxCoroutines ? "Enabled" : "Disabled");
            }

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 9. EXTERNAL DEPENDENCY MANAGER SETTINGS
        // ==============================================================
        activeRecordList = null;
        foldoutEdmSettings = EditorGUILayout.Foldout(foldoutEdmSettings, "9. External Dependency Manager", true, EditorStyles.foldoutHeader);
        if (foldoutEdmSettings)
        {
            BeginSectionRecord("9. External Dependency Manager");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            ValidatePlayerSettingRow("Use Gradle Daemon", edmUseGradleDaemon == true, "Enabled", edmUseGradleDaemon ? "Enabled" : "Disabled");
            ValidatePlayerSettingRow("Enable Auto-Resolution", edmAutoResolve == false, "Disabled", edmAutoResolve ? "Enabled" : "Disabled");
            ValidatePlayerSettingRow("Enable Resolution On Build", edmResolveOnBuild == false, "Disabled", edmResolveOnBuild ? "Enabled" : "Disabled");
            ValidatePlayerSettingRow("Install Android Packages", edmInstallAndroidPackages == true, "Enabled", edmInstallAndroidPackages ? "Enabled" : "Disabled");

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 10. FIREBASE CONFIGURATION
        // ==============================================================
        activeRecordList = null;
        foldoutFirebase = EditorGUILayout.Foldout(foldoutFirebase, "10. Firebase Configuration", true, EditorStyles.foldoutHeader);
        if (foldoutFirebase)
        {
            BeginSectionRecord("10. Firebase Configuration");
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            string expectedFileType = currentTarget == BuildTarget.Android ? "google-services.json (Android)" : "GoogleService-Info.plist (iOS)";

            Record("Firebase config file", firebaseConfigFound ? LevelPass : LevelFail, $"Missing ({expectedFileType})");
            EditorGUILayout.BeginHorizontal(RowStyle);
            GUILayout.Label("Firebase Config File", GUILayout.Width(260));

            if (firebaseConfigFound)
            {
                GUIStyle passStyle = BoldLabelStyle;
                passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                string note = isFirebaseStandardFileName ? "Standard Name" : "Detected via Structure";
                GUILayout.Label($"✔ PASS ({note})", passStyle);
            }
            else
            {
                GUIStyle failStyle = BoldLabelStyle;
                failStyle.normal.textColor = Color.red;
                GUILayout.Label($"✖ MISSING ({expectedFileType})", failStyle);
            }
            EditorGUILayout.EndHorizontal();

            if (firebaseConfigFound)
            {
                DrawMetadataRow("File Location", firebaseDetectedFilePath);
                DrawMetadataRow("Firebase Project ID", firebaseDetectedProjectId);
                DrawMetadataRow("Google App ID", firebaseDetectedAppId);

                Record("Firebase package / bundle match", firebasePackageMatch ? LevelPass : LevelFail, $"File: {firebaseDetectedPackageName} | App: {bundleIdentifier}");
                EditorGUILayout.BeginHorizontal(RowStyle);
                GUILayout.Label("Package / Bundle Match", GUILayout.Width(260));
                if (firebasePackageMatch)
                {
                    GUIStyle passStyle = BoldLabelStyle;
                    passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                    GUILayout.Label($"✔ MATCH ({firebaseDetectedPackageName})", passStyle);
                }
                else
                {
                    GUIStyle failStyle = BoldLabelStyle;
                    failStyle.normal.textColor = Color.red;
                    GUILayout.Label($"✖ MISMATCH (File: {firebaseDetectedPackageName} | App: {bundleIdentifier})", failStyle);
                }
                EditorGUILayout.EndHorizontal();
            }

            if (!string.IsNullOrEmpty(firebaseConflictWarning))
            {
                DrawSeparator();
                GUIStyle warnStyle = BoldLabelStyle;
                warnStyle.normal.textColor = new Color(1f, 0.6f, 0.1f);
                Record("Firebase config conflict", LevelWarn, firebaseConflictWarning);
                GUILayout.Label($"⚠ {firebaseConflictWarning}", warnStyle);
            }

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        GUILayout.Space(15);

        // ==============================================================
        // 11. RUNTIME TEST
        // ==============================================================
        activeRecordList = null; // the runtime test is a manual, separate step — not part of the verification verdict
        foldoutRuntime = EditorGUILayout.Foldout(foldoutRuntime, "11. Runtime Execution Test", true, EditorStyles.foldoutHeader);
        if (foldoutRuntime)
        {
            GUILayout.Space(5);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(5);

            bool isTestRunning = SessionState.GetBool(PREF_TEST_RUNNING, false);
            bool isTestComplete = SessionState.GetBool(PREF_TEST_COMPLETE, false);

            if (isTestRunning && EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("PLAY MODE TEST IN PROGRESS\n\nThe game is being checked automatically. It stops by itself once everything has been detected (or after about 60 seconds). You can also stop it yourself.", MessageType.Warning);
                GUILayout.Space(10);

                DrawLiveProbeRow("AdController Component", SessionState.GetBool(PREF_RES_ADCONTROLLER, false));
                DrawLiveProbeRow("FinzAnalysisManager Component", SessionState.GetBool(PREF_RES_ANALYSIS, false));
                DrawLiveStartAdRow();

                if (currentActiveDefines.Contains("USE_APPSFLYER_6_15"))
                {
                    DrawLiveProbeRow("AppsFlyer Script Found", SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false));
                    DrawLiveProbeRow("AppsFlyer in DontDestroyOnLoad", SessionState.GetBool(PREF_RES_APPSFLYER_DDOL, false));
                    
                    if (currentTarget == BuildTarget.iOS)
                    {
                        DrawLiveAppIdRow(currentTarget);
                    }
                }

                GUILayout.Space(10);
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                GUI.backgroundColor = new Color(0.9f, 0.4f, 0.4f);
                if (GUILayout.Button("⏹ Stop Play Mode & Finalize Results", GUILayout.Width(260), GUILayout.Height(30)))
                {
                    EditorApplication.isPlaying = false;
                }
                GUI.backgroundColor = Color.white;
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                EditorGUILayout.HelpBox("The Play Mode test runs automatically at the end of \"Start Verification\" (with the first scene open) and its results appear here. Use the button below to run it again.", MessageType.Info);

                if (isTestComplete)
                {
                    GUILayout.Space(10);
                    DrawTestResultRow("AdController Found", SessionState.GetBool(PREF_RES_ADCONTROLLER, false));
                    DrawTestResultRow("FinzAnalysisManager Found", SessionState.GetBool(PREF_RES_ANALYSIS, false));
                    DrawFinalStartAdResultRow();

                    if (currentActiveDefines.Contains("USE_APPSFLYER_6_15"))
                    {
                        DrawTestResultRow("AppsFlyer Script Present", SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false));
                        DrawTestResultRow("AppsFlyer DontDestroyOnLoad", SessionState.GetBool(PREF_RES_APPSFLYER_DDOL, false));
                        
                        if (currentTarget == BuildTarget.iOS)
                        {
                            DrawFinishedAppIdRow(currentTarget);
                        }
                    }
                }
                else
                {
                    GUILayout.Space(6);
                    GUILayout.Label("Play Mode test: not run yet.", EditorStyles.miniLabel);
                }

                GUILayout.Space(15);
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                GUI.backgroundColor = new Color(0.2f, 0.8f, 0.3f);
                if (GUILayout.Button("▶ Run Play Mode Test", GUILayout.Width(220), GUILayout.Height(30)))
                {
                    if (EnsureFirstSceneOpen() && runtimeTestEnabledForRun) StartRuntimeTest();
                }
                GUI.backgroundColor = Color.white;
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }

            GUILayout.Space(5);
            EditorGUILayout.EndVertical();
        }

        // --- FOOTER EXPORT ACTION ---
        GUILayout.Space(20);
        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        GUI.backgroundColor = new Color(0.3f, 0.6f, 1f);
        if (GUILayout.Button("📄 Export Publishing Checklist PDF", GUILayout.Width(300), GUILayout.Height(34)))
        {
            ExportValidationPdf();
        }
        GUI.backgroundColor = Color.white;
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        GUILayout.Space(10);

        EditorGUILayout.EndVertical();
        EditorGUILayout.EndScrollView();

        // Snapshot taken only after a full Repaint so the summary card at the top never changes
        // between a Layout pass and its Repaint pass (that would desync IMGUI's control count).
        if (Event.current.type == EventType.Repaint) RebuildSummarySnapshot();
    }

    // =====================================================================================
    // RUNTIME (PLAY MODE) TEST + FIRST SCENE
    // =====================================================================================

    [NonSerialized] private bool runtimeTestEnabledForRun = true;

    private static EditorBuildSettingsScene GetFirstBuildScene()
    {
        return EditorBuildSettings.scenes.FirstOrDefault(sc => sc != null && sc.enabled);
    }

    private static string DescribeScenePath(string path)
    {
        return string.IsNullOrEmpty(path) ? "(unsaved scene)" : path;
    }

    private static bool IsFirstSceneOpen()
    {
        var first = GetFirstBuildScene();
        if (first == null) return false;
        return string.Equals(EditorSceneManager.GetActiveScene().path, first.path, StringComparison.OrdinalIgnoreCase);
    }

    private static bool OpenFirstScene()
    {
        var first = GetFirstBuildScene();
        if (first == null) return false;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        EditorSceneManager.OpenScene(first.path, OpenSceneMode.Single);
        return true;
    }

    // Verification plays the game from the scene that is open, so the first scene (the one that holds the
    // AdsInitializer prefab) must be open. Returns false when the dev cancelled.
    private bool EnsureFirstSceneOpen()
    {
        runtimeTestEnabledForRun = true;

        var first = GetFirstBuildScene();
        if (first == null)
        {
            bool go = EditorUtility.DisplayDialog("Publishing Verification",
                "No scene is enabled in File > Build Profiles / Build Settings, so the Play Mode test can't be started.\n\nRun the project checks without the Play Mode test?",
                "Run checks only", "Cancel");
            runtimeTestEnabledForRun = false;
            return go;
        }

        if (IsFirstSceneOpen()) return true;

        int choice = EditorUtility.DisplayDialogComplex("Open the first scene?",
            "The Play Mode test starts the game from the scene that is open, and it must be your first scene (the one with the AdsInitializer prefab).\n\n" +
            "First scene: " + first.path + "\nCurrently open: " + DescribeScenePath(EditorSceneManager.GetActiveScene().path) + "\n\nOpen the first scene now?",
            "Open First Scene", "Cancel", "Continue Anyway");

        if (choice == 0) return OpenFirstScene();
        return choice == 2;
    }

    // Entry point of the Start / Re-run buttons.
    private void StartVerificationFlow()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Publishing Verification", "Stop Play Mode first, then start the verification.", "OK");
            return;
        }
        if (!EnsureFirstSceneOpen()) return;
        StartVerification();
    }

    private void ResetRuntimeResults()
    {
        SessionState.SetBool(PREF_TEST_RUNNING, false);
        SessionState.SetBool(PREF_TEST_COMPLETE, false);
        SessionState.SetBool(PREF_RES_ADCONTROLLER, false);
        SessionState.SetBool(PREF_RES_ANALYSIS, false);
        SessionState.SetBool(PREF_RES_APPSFLYER_FOUND, false);
        SessionState.SetBool(PREF_RES_APPSFLYER_DDOL, false);
        SessionState.SetBool(PREF_RES_APPSFLYER_APPID_VALID, false);
        SessionState.SetString(PREF_RES_APPSFLYER_APPID_VAL, "");
        SessionState.SetBool(PREF_START_LOG, false);
        SessionState.SetBool(PREF_START_STATE, false);
        SessionState.SetBool(PREF_START_EVENT, false);
        SessionState.SetBool(PREF_START_SDK, false);
    }

    // Enters Play Mode and watches the running game (see RuntimeTestUpdate). Stops itself when done.
    private void StartRuntimeTest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        ResetRuntimeResults();
        SessionState.SetBool(PREF_TEST_RUNNING, true);
        SessionState.SetFloat(PREF_TEST_STARTED_AT, (float)EditorApplication.timeSinceStartup);

        SubscribeRuntimeHooks();
        EditorApplication.isPlaying = true;
    }

    // =====================================================================================
    // VERIFICATION FLOW — Idle (Start button) → Running (checks one by one) → Done (report)
    // =====================================================================================

    private enum ValidationPhase { Idle, Running, Done }

    private const string PREF_VAL_PHASE_DONE = "FinzVal_PhaseDone";

    private const int LevelPass = 0;
    private const int LevelWarn = 1;
    private const int LevelFail = 2;

    private static readonly Color VcAccent = new Color(0.25f, 0.55f, 1f);
    private static readonly Color VcGreen = new Color(0.3f, 0.8f, 0.4f);
    private static readonly Color VcAmber = new Color(1f, 0.7f, 0.2f);
    private static readonly Color VcRed = new Color(0.9f, 0.3f, 0.3f);
    private static readonly Color VcMuted = new Color(0.62f, 0.62f, 0.62f);
    private static readonly Color VcTrack = new Color(0.5f, 0.5f, 0.5f, 0.25f);
    private static readonly Color VcCard = new Color(0.5f, 0.5f, 0.5f, 0.08f);
    private static readonly Color VcBorder = new Color(0.5f, 0.5f, 0.5f, 0.3f);

    [NonSerialized] private ValidationPhase phase = ValidationPhase.Idle;
    [NonSerialized] private bool pendingExpandAllFoldouts;

    private class VerifyStage
    {
        public string title;
        public string detail;
        public Action run;
        public int state;      // 0 pending, 1 running, 2 done, 3 failed
        public string error;
    }

    [NonSerialized] private List<VerifyStage> stages;
    [NonSerialized] private int stageIndex;
    [NonSerialized] private double nextStageAt;

    private static readonly string[] CheckedSections =
    {
        "Project info & versioning", "Ads IDs (MAX, AdMob, AppsFlyer)", "Scripting define symbols", "Android permissions",
        "Package dependencies", "Unity Player settings & Android templates", "AppLovin MAX settings", "AdMob settings",
        "External Dependency Manager", "Firebase configuration", "Play Mode test (the game is started automatically)"
    };

    // ---------- check recording (feeds the summary; recorded once per Layout pass) ----------

    private class CheckRecord
    {
        public string name;
        public string detail;
        public int level;
    }

    private class SummarySection
    {
        public string title;
        public int pass, warn, fail;
        public List<string> problems = new List<string>();
    }

    private readonly List<string> sectionOrder = new List<string>();
    private readonly Dictionary<string, List<CheckRecord>> sectionRecords = new Dictionary<string, List<CheckRecord>>();
    [NonSerialized] private List<CheckRecord> activeRecordList;
    [NonSerialized] private List<SummarySection> summary;
    [NonSerialized] private string summarySignature = "";

    private void BeginSectionRecord(string section)
    {
        List<CheckRecord> list;
        if (!sectionRecords.TryGetValue(section, out list))
        {
            list = new List<CheckRecord>();
            sectionRecords[section] = list;
            sectionOrder.Add(section);
        }
        activeRecordList = list;
        if (Event.current.type == EventType.Layout) list.Clear();
    }

    private void Record(string name, int level, string detail)
    {
        if (activeRecordList == null || Event.current == null || Event.current.type != EventType.Layout) return;
        activeRecordList.Add(new CheckRecord { name = name, level = level, detail = level == LevelPass ? "" : detail });
    }

    private void RebuildSummarySnapshot()
    {
        var list = new List<SummarySection>();
        foreach (string title in sectionOrder)
        {
            var sec = new SummarySection { title = title };
            foreach (var r in sectionRecords[title])
            {
                if (r.level == LevelPass) sec.pass++;
                else if (r.level == LevelWarn) { sec.warn++; sec.problems.Add($"⚠ {r.name} — {r.detail}"); }
                else { sec.fail++; sec.problems.Add($"✖ {r.name} — {r.detail}"); }
            }
            list.Add(sec);
        }

        string sig = string.Join("|", list.Select(x => $"{x.title}:{x.pass}/{x.warn}/{x.fail}"));
        summary = list;
        if (sig != summarySignature)
        {
            summarySignature = sig;
            Repaint();
        }
    }

    // ---------- verification run ----------

    private void BuildVerificationStages()
    {
        stages = new List<VerifyStage>
        {
            new VerifyStage { title = "Project identity & build target", detail = "Company, product, bundle ID, versions, scripting symbols", run = FetchProjectBasics },
            new VerifyStage { title = "Android & package manifests", detail = "Plugins/Android/AndroidManifest.xml and Packages/manifest.json", run = FetchManifests },
            new VerifyStage { title = "Installed package versions", detail = "Reading packages-lock.json and installed adapters", run = FetchPackageVersions },
            new VerifyStage { title = "AppLovin MAX settings", detail = "SDK key, consent flow, ad review, verbose logging, UPM migration", run = FetchMaxSettings },
            new VerifyStage { title = "Google Mobile Ads (AdMob) settings", detail = "App IDs, Gradle pre-processor, kotlinx.coroutines", run = FetchGoogleMobileAdsSettings },
            new VerifyStage { title = "External Dependency Manager settings", detail = "GvhProjectSettings.xml / EDM preferences", run = FetchEdmSettings },
            new VerifyStage { title = "Firebase configuration", detail = "Scanning project files for google-services.json / GoogleService-Info.plist (can take a moment)", run = FetchFirebaseSettings },
            new VerifyStage { title = "Ad adapters & derived state", detail = "Matching AdMob adapter, active App IDs", run = ComputeDerivedState },
            new VerifyStage { title = "Compiling the report", detail = "Evaluating every check", run = () => { } }
        };
    }

    private void StartVerification()
    {
        sectionRecords.Clear();
        sectionOrder.Clear();
        activeRecordList = null;
        summary = null;
        summarySignature = "";
        SessionState.SetBool(PREF_VAL_PHASE_DONE, false);
        ResetRuntimeResults(); // results of an earlier Play Mode test must never look like results of this run

        BuildVerificationStages();
        stageIndex = 0;
        nextStageAt = EditorApplication.timeSinceStartup + 0.3;
        phase = ValidationPhase.Running;

        EditorApplication.update -= VerificationUpdate;
        EditorApplication.update += VerificationUpdate;
        Repaint();
    }

    private void StopVerification()
    {
        EditorApplication.update -= VerificationUpdate;
    }

    private void CancelVerification()
    {
        StopVerification();
        phase = ValidationPhase.Idle;
        Repaint();
    }

    private void FinishVerification()
    {
        StopVerification();
        phase = ValidationPhase.Done;
        pendingExpandAllFoldouts = true;
        scrollPos = Vector2.zero;
        SessionState.SetBool(PREF_VAL_PHASE_DONE, true);
        Repaint();

        // Modal on purpose: the red banner can be scrolled past, a dialog cannot.
        if (CallAdmobOnlyEnabled)
        {
            EditorApplication.delayCall += () => EditorUtility.DisplayDialog("Call Admob Only is ON",
                CallAdmobOnlyExplanation + "\n\nSwitched on in:\n" + string.Join("\n", callAdmobOnlyLocations),
                "I understand");
        }

        if (unreadableSettingsAssets.Count > 0) EditorApplication.delayCall += PromptSwitchToForceText;

        // The verification also plays the game: after the static checks, Play Mode starts automatically.
        if (runtimeTestEnabledForRun)
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && phase == ValidationPhase.Done) StartRuntimeTest();
            };
        }
    }

    // Runs one stage per tick (each is shown as "running" for a moment first) — only subscribed
    // while a verification is actually in progress.
    private void VerificationUpdate()
    {
        if (phase != ValidationPhase.Running || stages == null) return;
        if (EditorApplication.timeSinceStartup < nextStageAt) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        if (stageIndex >= stages.Count)
        {
            FinishVerification();
            return;
        }

        var stage = stages[stageIndex];
        if (stage.state == 0)
        {
            stage.state = 1;
            nextStageAt = EditorApplication.timeSinceStartup + 0.2;
            Repaint();
            return;
        }

        try
        {
            stage.run();
            stage.state = 2;
        }
        catch (Exception ex)
        {
            stage.state = 3;
            stage.error = ex.Message;
            Debug.LogWarning($"[Finz Validation] Step '{stage.title}' failed: {ex.Message}");
        }

        stageIndex++;
        nextStageAt = EditorApplication.timeSinceStartup + (stageIndex >= stages.Count ? 0.5 : 0.15);
        Repaint();
    }

    // ---------- drawing ----------

    [NonSerialized] private GUIStyle _vTitle, _vMuted, _vBarLabel, _vIcon, _vBig, _vWarnTitle, _vWarnBody;

    private void EnsureVerifyStyles()
    {
        if (_vTitle != null) return;
        _vTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 };
        _vMuted = new GUIStyle(EditorStyles.label) { wordWrap = true };
        _vMuted.normal.textColor = VcMuted;
        _vBarLabel = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
        _vBarLabel.normal.textColor = Color.white;
        _vIcon = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
        _vBig = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 14 };
        _vWarnTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 20, wordWrap = true };
        _vWarnTitle.normal.textColor = Color.white;
        _vWarnBody = new GUIStyle(EditorStyles.label) { fontSize = 12, wordWrap = true };
        _vWarnBody.normal.textColor = Color.white;
    }

    private const string CallAdmobOnlyExplanation =
        "\"Call Admob Only\" is ticked on the AdController. Because of this, ALL AppLovin MAX ad calls are DISABLED and only AdMob ads are requested. " +
        "A build published like this earns nothing from MAX. Untick \"Call Admob Only\" on the AdController (AdsInitializer prefab) unless this build must be AdMob-only on purpose.";

    // Shown above everything else while the flag is on, so it cannot be scrolled past or folded away.
    private void DrawCallAdmobOnlyBanner()
    {
        if (!CallAdmobOnlyEnabled) return;
        EnsureVerifyStyles();

        Rect r = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(16, 16, 14, 14), margin = new RectOffset(0, 0, 0, 12) });
        if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(r, new Color(0.72f, 0.07f, 0.07f));

        GUILayout.Label("⚠  CRITICAL: \"Call Admob Only\" IS ON", _vWarnTitle);
        GUILayout.Space(4);
        GUILayout.Label("MAX ads are completely disabled in this project.", new GUIStyle(_vWarnBody) { fontStyle = FontStyle.Bold });
        GUILayout.Space(2);
        GUILayout.Label(CallAdmobOnlyExplanation, _vWarnBody);
        GUILayout.Space(6);
        GUILayout.Label("Switched on in:", new GUIStyle(_vWarnBody) { fontStyle = FontStyle.Bold });
        foreach (string location in callAdmobOnlyLocations) GUILayout.Label("•  " + location, _vWarnBody);

        EditorGUILayout.EndVertical();
    }

    private static Color VcPulse(Color c)
    {
        float a = 0.45f + 0.55f * Mathf.PingPong((float)EditorApplication.timeSinceStartup * 1.6f, 1f);
        return new Color(c.r, c.g, c.b, a);
    }

    private void BeginVerifyCard()
    {
        Rect r = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(16, 16, 12, 12), margin = new RectOffset(0, 0, 0, 10) });
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(r, VcCard);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), VcBorder);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), VcBorder);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), VcBorder);
            EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), VcBorder);
        }
    }

    private void DrawVerifyBar(float value, string label, Color fill, float height = 22f)
    {
        Rect r = GUILayoutUtility.GetRect(10, height, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(r, VcTrack);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
        }
        GUI.Label(r, label, _vBarLabel);
    }

    private void DrawVerifyToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz Publishing Checklist", EditorStyles.toolbarButton, GUILayout.Width(170));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawIdleView()
    {
        EnsureVerifyStyles();
        DrawVerifyToolbar();

        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(24, 24, 24, 24) });

        GUILayout.Label("Publishing Verification", _vTitle);
        GUILayout.Label("Checks this project against the Finz publishing requirements. Nothing runs until you click Start.", _vMuted);
        GUILayout.Space(14);

        // ---- instructions: the first scene must be open ----
        BeginVerifyCard();
        GUILayout.Label("Before you start", EditorStyles.boldLabel);
        GUILayout.Space(4);
        GUILayout.Label("1.  Open your game's FIRST scene - the scene that contains the AdsInitializer prefab (and the AppsFlyerObject prefab).", _vMuted);
        GUILayout.Label("2.  Press \"Start Verification\". The project checks run first, then the game starts in Play Mode by itself to test the ads setup.", _vMuted);
        GUILayout.Label("3.  Leave the Play Mode test alone - it stops automatically (about 3 to 60 seconds) and the full report appears.", _vMuted);
        GUILayout.Space(8);

        var firstScene = GetFirstBuildScene();
        string openScene = EditorSceneManager.GetActiveScene().path;
        bool firstOpen = IsFirstSceneOpen();
        EditorGUILayout.BeginHorizontal();
        Color prevContent = GUI.contentColor;
        GUI.contentColor = firstScene == null ? VcAmber : (firstOpen ? VcGreen : VcAmber);
        GUILayout.Label(firstScene == null ? "⚠" : (firstOpen ? "✔" : "⚠"), _vIcon, GUILayout.Width(24));
        GUI.contentColor = prevContent;
        EditorGUILayout.BeginVertical();
        if (firstScene == null)
        {
            GUILayout.Label("No scene is enabled in Build Settings - add your first scene there.", EditorStyles.label);
        }
        else
        {
            GUILayout.Label(firstOpen ? "The first scene is open." : "The first scene is not open.", EditorStyles.label);
            GUILayout.Label("First scene: " + firstScene.path, EditorStyles.miniLabel);
            if (!firstOpen) GUILayout.Label("Open now: " + DescribeScenePath(openScene), EditorStyles.miniLabel);
        }
        EditorGUILayout.EndVertical();
        GUILayout.FlexibleSpace();
        if (firstScene != null && !firstOpen && GUILayout.Button("Open First Scene", GUILayout.Width(140), GUILayout.Height(24)))
        {
            OpenFirstScene();
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();

        BeginVerifyCard();
        GUILayout.Label("What will be checked", EditorStyles.boldLabel);
        GUILayout.Space(4);
        foreach (string item in CheckedSections)
        {
            EditorGUILayout.BeginHorizontal();
            Color prev = GUI.contentColor;
            GUI.contentColor = VcMuted;
            GUILayout.Label("○", _vIcon, GUILayout.Width(22));
            GUI.contentColor = prev;
            GUILayout.Label(item, EditorStyles.label);
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();

        GUILayout.Space(10);
        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = VcAccent;
        if (GUILayout.Button("▶  Start Verification", _vBig, GUILayout.Width(320), GUILayout.Height(42)))
        {
            StartVerificationFlow();
        }
        GUI.backgroundColor = prevBg;
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("Tip: save your work first - the verification enters Play Mode.", _vMuted);

        EditorGUILayout.EndVertical();
    }

    private void DrawRunningView()
    {
        EnsureVerifyStyles();
        DrawVerifyToolbar();

        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(24, 24, 24, 24) });

        GUILayout.Label("Verifying project…", _vTitle);
        GUILayout.Label("Each check runs one after another. This only takes a few seconds.", _vMuted);
        GUILayout.Space(12);

        int total = stages != null ? stages.Count : 1;
        int done = stages != null ? stages.Count(x => x.state >= 2) : 0;
        bool anyRunning = stages != null && stages.Any(x => x.state == 1);
        float progress = Mathf.Clamp01((done + (anyRunning ? 0.5f : 0f)) / total);

        BeginVerifyCard();
        DrawVerifyBar(progress, $"{Mathf.RoundToInt(progress * 100f)}%  ·  step {Mathf.Min(done + 1, total)} of {total}", VcAccent, 24f);
        EditorGUILayout.EndVertical();

        BeginVerifyCard();
        if (stages != null)
        {
            foreach (var st in stages)
            {
                EditorGUILayout.BeginHorizontal();
                Color prev = GUI.contentColor;
                string icon;
                switch (st.state)
                {
                    case 1: icon = "●"; GUI.contentColor = VcPulse(VcAccent); break;
                    case 2: icon = "✔"; GUI.contentColor = VcGreen; break;
                    case 3: icon = "⚠"; GUI.contentColor = VcAmber; break;
                    default: icon = "○"; GUI.contentColor = VcMuted; break;
                }
                GUILayout.Label(icon, _vIcon, GUILayout.Width(24));
                GUI.contentColor = prev;

                EditorGUILayout.BeginVertical();
                GUILayout.Label(st.title, st.state == 1 ? EditorStyles.boldLabel : EditorStyles.label);
                if (st.state == 1) GUILayout.Label(st.detail, EditorStyles.miniLabel);
                if (st.state == 3) GUILayout.Label("Could not complete: " + st.error, EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();

                GUILayout.FlexibleSpace();
                string tag = st.state == 1 ? "Checking…" : (st.state == 2 ? "Done" : (st.state == 3 ? "Error" : ""));
                if (tag.Length > 0)
                {
                    GUI.contentColor = st.state == 3 ? VcAmber : (st.state == 1 ? VcAccent : VcGreen);
                    GUILayout.Label(tag, EditorStyles.miniBoldLabel);
                    GUI.contentColor = prev;
                }
                EditorGUILayout.EndHorizontal();
            }
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Cancel", GUILayout.Width(120), GUILayout.Height(28))) CancelVerification();
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    private void DrawSummaryCard()
    {
        EnsureVerifyStyles();

        BeginVerifyCard();

        if (summary == null)
        {
            GUILayout.Label("Compiling results…", EditorStyles.boldLabel);
            EditorGUILayout.EndVertical();
            return;
        }

        int pass = summary.Sum(x => x.pass);
        int warn = summary.Sum(x => x.warn);
        int fail = summary.Sum(x => x.fail);
        var scanErrors = stages != null ? stages.Where(x => x.state == 3).ToList() : new List<VerifyStage>();

        bool allGood = fail == 0 && scanErrors.Count == 0;
        Color headColor = allGood ? VcGreen : VcRed;
        string headline = allGood
            ? (warn == 0 ? "✔ All checks passed" : $"✔ No blocking issues — {warn} warning{(warn == 1 ? "" : "s")}")
            : $"✖ {fail + scanErrors.Count} issue{(fail + scanErrors.Count == 1 ? "" : "s")} need{(fail + scanErrors.Count == 1 ? "s" : "")} attention before publishing";

        Color prevColor = GUI.contentColor;
        GUI.contentColor = headColor;
        GUILayout.Label(headline, _vTitle);
        GUI.contentColor = prevColor;
        GUILayout.Label($"{pass + warn + fail} checks  ·  {pass} passed  ·  {warn} warning{(warn == 1 ? "" : "s")}  ·  {fail} failed", _vMuted);

        float ratio = (pass + warn + fail) > 0 ? pass / (float)(pass + warn + fail) : 0f;
        GUILayout.Space(6);
        DrawVerifyBar(ratio, $"{Mathf.RoundToInt(ratio * 100f)}% passing", allGood ? VcGreen : VcRed, 18f);
        GUILayout.Space(10);

        foreach (var sec in summary)
        {
            EditorGUILayout.BeginHorizontal();
            Color prev = GUI.contentColor;
            string icon = sec.fail > 0 ? "✖" : (sec.warn > 0 ? "⚠" : "✔");
            GUI.contentColor = sec.fail > 0 ? VcRed : (sec.warn > 0 ? VcAmber : VcGreen);
            GUILayout.Label(icon, _vIcon, GUILayout.Width(24));
            GUI.contentColor = prev;
            GUILayout.Label(sec.title, EditorStyles.label);
            GUILayout.FlexibleSpace();
            string tag = sec.fail > 0 ? $"{sec.fail} failed" : (sec.warn > 0 ? $"{sec.warn} warning{(sec.warn == 1 ? "" : "s")}" : "Passed");
            GUI.contentColor = sec.fail > 0 ? VcRed : (sec.warn > 0 ? VcAmber : VcGreen);
            GUILayout.Label(tag, EditorStyles.miniBoldLabel);
            GUI.contentColor = prev;
            EditorGUILayout.EndHorizontal();

            foreach (string problem in sec.problems)
            {
                GUILayout.Label("      " + problem, EditorStyles.miniLabel);
            }
        }

        foreach (var st in scanErrors)
        {
            GUILayout.Label($"⚠ Scan step \"{st.title}\" could not complete: {st.error}", EditorStyles.miniLabel);
        }

        EditorGUILayout.EndVertical();
    }

    // A setting that is fine either way: enabled passes, disabled is only listed as a warning (never a failure).
    private void ValidateOptionalSettingRow(string displayName, bool isEnabled)
    {
        Record(displayName, isEnabled ? LevelPass : LevelWarn, "Disabled (optional)");
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(displayName, GUILayout.Width(260));
        GUIStyle style = BoldLabelStyle;
        if (isEnabled)
        {
            style.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ Enabled", style);
        }
        else
        {
            style.normal.textColor = new Color(1f, 0.6f, 0.1f);
            GUILayout.Label("⚠ Disabled (optional)", style);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void ValidatePlayerSettingRow(string displayName, bool isValid, string expectedText, string actualText)
    {
        Record(displayName, isValid ? LevelPass : LevelFail, $"Found: {actualText} | Expected: {expectedText}");
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(displayName, GUILayout.Width(260));

        if (isValid)
        {
            GUIStyle passStyle = BoldLabelStyle;
            passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label($"✔ PASS ({expectedText})", passStyle);
        }
        else
        {
            GUIStyle failStyle = BoldLabelStyle;
            failStyle.normal.textColor = Color.red;
            GUILayout.Label($"✖ FAIL (Found: {actualText} | Expected: {expectedText})", failStyle);
        }
        EditorGUILayout.EndHorizontal();
    }

    // Shared predicates — single source of truth for "is X present" checks, used by both
    // the on-screen Validate*Row helpers and the DrawPdf*Row helpers so they can't drift.
    private bool HasPackage(string packageId) => upmManifestContent.Contains($"\"{packageId}\"") || packageVersions.ContainsKey(packageId);
    private bool HasPermission(string permissionId) => manifestContent.Contains($"\"{permissionId}\"");
    private bool HasDefine(string symbol) => currentActiveDefines.Contains(symbol);

    private void ValidatePackageScriptingSymbol(string packageName, string packageId, string symbol)
    {
        bool hasPackage = HasPackage(packageId);
        bool hasSymbol = HasDefine(symbol);
        if (hasPackage) Record($"{packageName} ({symbol})", hasSymbol ? LevelPass : LevelFail, $"Scripting symbol {symbol} is missing");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label($"{packageName} ({symbol})", GUILayout.Width(260));

        if (!hasPackage)
        {
            GUIStyle naStyle = LabelStyle;
            naStyle.normal.textColor = Color.gray;
            GUILayout.Label("— N/A (Package Not Installed)", naStyle);
        }
        else if (hasSymbol)
        {
            GUIStyle passStyle = BoldLabelStyle;
            passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ PASS (Symbol Active)", passStyle);
        }
        else
        {
            GUIStyle failStyle = BoldLabelStyle;
            failStyle.normal.textColor = Color.red;
            GUILayout.Label("✖ MISSING SYMBOL", failStyle, GUILayout.Width(150));

            Color orig = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.4f, 0.8f, 1f);
            if (GUILayout.Button("Fix (Enable)", GUILayout.Width(100), GUILayout.Height(18)))
            {
                EnableScriptingSymbol(symbol);
            }
            GUI.backgroundColor = orig;
        }

        EditorGUILayout.EndHorizontal();
    }

    // --- Self-contained helpers (this window deliberately does not depend on any other Finz script) ---

    // "Compression Method" under Build Profiles > iOS. EditorUserBuildSettings.GetCompressionType and the UnityEditor.Compression enum
    // are internal, so they are reached through reflection. Returns "Default", "LZ4" or "LZ4HC"; null when Unity's API could not be reached.
    private static string GetIosCompressionMethod()
    {
        try
        {
            var get = typeof(EditorUserBuildSettings).GetMethod("GetCompressionType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(BuildTargetGroup) }, null);
            if (get == null) return null;
            switch (get.Invoke(null, new object[] { BuildTargetGroup.iOS }).ToString())
            {
                case "Lz4": return "LZ4";
                case "Lz4HC": return "LZ4HC";
                default: return "Default";
            }
        }
        catch (Exception) { return null; }
    }

    // Unity's manifest template ships a second launcher <activity> named com.unity3d.player.UnityPlayerGameActivity, preceded by the comment
    // "Used when Application Entry is set to GameActivity, otherwise remove this activity block". Only that exact activity (and that comment)
    // is matched - nothing else in the manifest is touched. Comments are ignored when looking for the activity, so the comment alone never counts.
    private static readonly Regex XmlCommentRegex = new Regex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private const string GameActivityNamePattern = @"<activity(?=\s)[^>]*android:name\s*=\s*""com\.unity3d\.player\.UnityPlayerGameActivity""";
    private static readonly Regex GameActivityPresentRegex = new Regex(GameActivityNamePattern, RegexOptions.Compiled);
    private static readonly Regex GameActivityBlockRegex = new Regex(
        @"(?:[ \t]*<!--[^>]*?set to GameActivity[^>]*?-->[ \t]*\r?\n)?[ \t]*" + GameActivityNamePattern + @"[^>]*?(?:/>|>.*?</activity>)[ \t]*\r?\n?",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static bool ManifestHasGameActivity(string xml)
    {
        return !string.IsNullOrEmpty(xml) && GameActivityPresentRegex.IsMatch(XmlCommentRegex.Replace(xml, ""));
    }

    // Removes the GameActivity <activity> block from Assets/Plugins/Android/AndroidManifest.xml (previous version is copied to
    // <project>/FinzBackup/<timestamp>/ first). Returns true only when the file was changed.
    private static bool RemoveGameActivityFromManifestFile()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
        if (!File.Exists(path)) return false;

        string xml;
        try { xml = File.ReadAllText(path); }
        catch (Exception ex) { Debug.LogError($"[Finz Validator] Could not read AndroidManifest.xml: {ex.Message}"); return false; }
        if (!ManifestHasGameActivity(xml)) return false;

        string cleaned = GameActivityBlockRegex.Replace(xml, "");
        if (ManifestHasGameActivity(cleaned))
        {
            Debug.LogWarning("[Finz Validator] AndroidManifest.xml has a GameActivity <activity> block in a shape that could not be removed safely - please delete it by hand.");
            return false;
        }
        if (!cleaned.Contains("<manifest") || !cleaned.Contains("<application") || !cleaned.Contains("</manifest>"))
        {
            Debug.LogError("[Finz Validator] Refusing to write AndroidManifest.xml - the result failed a basic integrity check. Original left untouched.");
            return false;
        }

        try
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string backup = Path.Combine(projectRoot, "FinzBackup", DateTime.Now.ToString("yyyyMMdd_HHmmss"), "Assets", "Plugins", "Android", "AndroidManifest.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.Copy(path, backup, true);
            File.WriteAllText(path, cleaned);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Validator] Failed updating AndroidManifest.xml: {ex.Message}");
            return false;
        }

        AssetDatabase.ImportAsset("Assets/Plugins/Android/AndroidManifest.xml", ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("[Finz Validator] Removed the GameActivity <activity> block from AndroidManifest.xml (previous version saved under FinzBackup).");
        return true;
    }

    // Unity's manifest template carries a second launcher <activity> for GameActivity; Finz projects use Activity, so it must not be there.
    private void ValidateNoGameActivityRow()
    {
        bool present = ManifestHasGameActivity(manifestContent);
        Record("No GameActivity block in AndroidManifest.xml", present ? LevelFail : LevelPass,
            "AndroidManifest.xml contains the GameActivity <activity> block (UnityPlayerGameActivity) - remove it");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label("GameActivity block in manifest", GUILayout.Width(260));
        GUIStyle style = BoldLabelStyle;
        if (!present)
        {
            style.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ PASS (Not present)", style);
        }
        else
        {
            style.normal.textColor = Color.red;
            GUILayout.Label("✖ FAIL (GameActivity <activity> found - must be removed)", style);

            Color orig = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.4f, 0.8f, 1f);
            if (GUILayout.Button("Fix (Remove)", GUILayout.Width(100), GUILayout.Height(18)))
            {
                RemoveGameActivityFromManifestFile();
                EditorApplication.delayCall += () => { FetchProjectMetadata(); Repaint(); }; // after this layout pass, not in the middle of it
            }
            GUI.backgroundColor = orig;
        }
        EditorGUILayout.EndHorizontal();
    }

    private void ValidatePackageRow(string displayName, string packageId, bool isMandatory)
    {
        bool hasPkg = HasPackage(packageId);
        string pkgVer = packageVersions.ContainsKey(packageId) ? packageVersions[packageId] : "";
        Record(displayName, hasPkg ? LevelPass : (isMandatory ? LevelFail : LevelWarn), isMandatory ? "Required package is missing" : "Optional package is not installed");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(displayName, GUILayout.Width(220));

        if (!string.IsNullOrEmpty(pkgVer))
        {
            GUIStyle verStyle = MiniLabelStyle;
            verStyle.normal.textColor = new Color(0.3f, 0.7f, 1f);
            GUILayout.Label($"v{pkgVer}", verStyle, GUILayout.Width(80));
        }
        else
        {
            GUIStyle verStyle = MiniLabelStyle;
            verStyle.normal.textColor = Color.gray;
            GUILayout.Label("—", verStyle, GUILayout.Width(80));
        }

        if (hasPkg)
        {
            GUIStyle passStyle = BoldLabelStyle;
            passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ INSTALLED", passStyle);
        }
        else
        {
            GUIStyle failStyle = BoldLabelStyle;
            if (isMandatory)
            {
                failStyle.normal.textColor = Color.red;
                GUILayout.Label("✖ MISSING (Required)", failStyle);
            }
            else
            {
                failStyle.normal.textColor = new Color(1f, 0.6f, 0.1f);
                GUILayout.Label("⚠ Not Installed (Optional)", failStyle);
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private void ValidatePermissionRow(string displayName, string permissionId, bool isMandatory)
    {
        bool hasPerm = HasPermission(permissionId);
        Record(displayName, hasPerm ? LevelPass : (isMandatory ? LevelFail : LevelWarn), isMandatory ? "Required permission is missing" : "Optional permission is missing");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(displayName, GUILayout.Width(220));

        if (hasPerm)
        {
            GUIStyle passStyle = BoldLabelStyle;
            passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ PRESENT", passStyle);
        }
        else
        {
            GUIStyle failStyle = BoldLabelStyle;
            if (isMandatory)
            {
                failStyle.normal.textColor = Color.red;
                GUILayout.Label("✖ MISSING (Required)", failStyle);
            }
            else
            {
                failStyle.normal.textColor = new Color(1f, 0.6f, 0.1f);
                GUILayout.Label("⚠ MISSING (Optional)", failStyle);
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private void ValidateScriptingSymbol(string labelName, string symbol)
    {
        bool hasSymbol = HasDefine(symbol);
        Record(labelName, hasSymbol ? LevelPass : LevelFail, $"Scripting symbol {symbol} is missing");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(labelName, GUILayout.Width(260));

        if (hasSymbol)
        {
            GUIStyle passStyle = BoldLabelStyle;
            passStyle.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ PASS (Symbol Active)", passStyle);
        }
        else
        {
            GUIStyle failStyle = BoldLabelStyle;
            failStyle.normal.textColor = Color.red;
            GUILayout.Label("✖ MISSING SYMBOL", failStyle, GUILayout.Width(150));

            Color orig = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.4f, 0.8f, 1f);
            if (GUILayout.Button("Fix (Enable)", GUILayout.Width(100), GUILayout.Height(18)))
            {
                EnableScriptingSymbol(symbol);
            }
            GUI.backgroundColor = orig;
        }

        EditorGUILayout.EndHorizontal();
    }

    // optional = the ID may be left empty without failing the checklist; an empty one is listed as a warning instead.
    private void ValidateAdId(string displayName, string idValue, bool optional = false)
    {
        bool empty = string.IsNullOrWhiteSpace(idValue);
        Record(displayName, empty ? (optional ? LevelWarn : LevelFail) : LevelPass, optional ? "Empty (optional ID)" : "Empty / missing ID");
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(displayName, GUILayout.Width(220));

        if (empty && optional)
        {
            GUIStyle optionalStyle = BoldLabelStyle;
            optionalStyle.normal.textColor = new Color(1f, 0.6f, 0.1f);
            GUILayout.Label("⚠ EMPTY (optional)", optionalStyle);
        }
        else if (empty)
        {
            GUIStyle redAlertStyle = BoldLabelStyle;
            redAlertStyle.normal.textColor = Color.red;
            GUILayout.Label("✖ EMPTY / MISSING ID", redAlertStyle);
        }
        else
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(idValue, GUILayout.ExpandWidth(true));
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawLiveProbeRow(string label, bool detected)
    {
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(label, GUILayout.Width(220));

        GUIStyle style = BoldLabelStyle;
        style.normal.textColor = detected ? new Color(0.2f, 0.8f, 0.2f) : new Color(1f, 0.6f, 0.1f);
        GUILayout.Label(detected ? "✔ DETECTED" : "⏳ WAITING FOR INSTANTIATION...", style);

        EditorGUILayout.EndHorizontal();
    }

    private void DrawLiveAppIdRow(BuildTarget target)
    {
        bool found = SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false);
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label($"AppsFlyer App ID Valid ({target})", GUILayout.Width(220));

        GUIStyle style = BoldLabelStyle;
        if (!found)
        {
            style.normal.textColor = new Color(1f, 0.6f, 0.1f);
            GUILayout.Label("⏳ WAITING FOR INSTANTIATION...", style);
        }
        else
        {
            bool isValid = SessionState.GetBool(PREF_RES_APPSFLYER_APPID_VALID, false);
            string val = SessionState.GetString(PREF_RES_APPSFLYER_APPID_VAL, "");
            
            if (isValid)
            {
                style.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
                GUILayout.Label("✔ PASS", style);
            }
            else
            {
                style.normal.textColor = Color.red;
                if (target == BuildTarget.Android)
                    GUILayout.Label($"✖ FAIL (Found: {val})", style);
                else
                    GUILayout.Label("✖ FAIL (Required for iOS)", style);
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawFinishedAppIdRow(BuildTarget target)
    {
        bool isValid = SessionState.GetBool(PREF_RES_APPSFLYER_APPID_VALID, false);
        string val = SessionState.GetString(PREF_RES_APPSFLYER_APPID_VAL, "");

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label($"AppsFlyer App ID Valid ({target})", GUILayout.Width(220));

        GUIStyle style = BoldLabelStyle;
        if (isValid)
        {
            style.normal.textColor = new Color(0.2f, 0.8f, 0.2f);
            GUILayout.Label("✔ PASS", style);
        }
        else
        {
            style.normal.textColor = Color.red;
            if (target == BuildTarget.Android)
                GUILayout.Label($"✖ FAIL (Must be empty, found: {val})", style);
            else
                GUILayout.Label("✖ FAIL (Required for iOS)", style);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawLiveStartAdRow()
    {
        bool log = SessionState.GetBool(PREF_START_LOG, false);
        bool state = SessionState.GetBool(PREF_START_STATE, false);
        bool evt = SessionState.GetBool(PREF_START_EVENT, false);
        bool sdk = SessionState.GetBool(PREF_START_SDK, false);
        bool any = log || state || evt || sdk;

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label("StartAdController() Call", GUILayout.Width(220));

        GUIStyle style = BoldLabelStyle;
        style.normal.textColor = any ? new Color(0.2f, 0.8f, 0.2f) : new Color(1f, 0.6f, 0.1f);
        
        if (any)
        {
            List<string> methods = new List<string>();
            if (state) methods.Add("State Flag");
            if (evt) methods.Add("Event Callback");
            if (sdk) methods.Add("SDK Active");
            if (log) methods.Add("Log");
            GUILayout.Label($"✔ DETECTED [{string.Join(", ", methods)}]", style);
        }
        else
        {
            GUILayout.Label("⏳ WAITING FOR EXECUTION / EVENT...", style);
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawFinalStartAdResultRow()
    {
        bool log = SessionState.GetBool(PREF_START_LOG, false);
        bool state = SessionState.GetBool(PREF_START_STATE, false);
        bool evt = SessionState.GetBool(PREF_START_EVENT, false);
        bool sdk = SessionState.GetBool(PREF_START_SDK, false);
        bool passed = log || state || evt || sdk;

        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label("StartAdController() Executed", GUILayout.Width(220));

        GUIStyle statusStyle = BoldLabelStyle;
        statusStyle.normal.textColor = passed ? new Color(0.2f, 0.8f, 0.2f) : Color.red;

        if (passed)
        {
            List<string> methods = new List<string>();
            if (state) methods.Add("State Flag");
            if (evt) methods.Add("Event Callback");
            if (sdk) methods.Add("SDK Active");
            if (log) methods.Add("Log");
            GUILayout.Label($"✔ PASS (Verified via: {string.Join(", ", methods)})", statusStyle);
        }
        else
        {
            GUILayout.Label("✖ FAILED / NOT CALLED", statusStyle);
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawTestResultRow(string label, bool passed)
    {
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(label, GUILayout.Width(220));

        GUIStyle statusStyle = BoldLabelStyle;
        statusStyle.normal.textColor = passed ? new Color(0.2f, 0.8f, 0.2f) : Color.red;
        GUILayout.Label(passed ? "✔ PASS" : "✖ MISSING", statusStyle);

        EditorGUILayout.EndHorizontal();
    }

    private void DrawMetadataRow(string label, string value, bool isError = false)
    {
        if (isError) Record(label, LevelFail, "Missing / empty");
        EditorGUILayout.BeginHorizontal(RowStyle);
        GUILayout.Label(label, GUILayout.Width(220));

        if (isError)
        {
            GUIStyle errStyle = BoldLabelStyle;
            errStyle.normal.textColor = Color.red;
            GUILayout.Label(value, errStyle);
        }
        else
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(value, GUILayout.ExpandWidth(true));
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSeparator()
    {
        GUILayout.Space(4);
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.25f));
        GUILayout.Space(4);
    }

    // --- STANDALONE PDF EXPORTER ---
    private void ExportValidationPdf()
    {
        // Refresh project state right before export — this is one of the three explicit
        // trigger points (window open / play test / PDF export) data is re-read at, since
        // this tool runs only occasionally before a publish build rather than continuously.
        // Ask for the file first so the dialog opens immediately; the data refresh follows.
        string rawName = string.IsNullOrEmpty(PlayerSettings.productName) ? "Project" : PlayerSettings.productName;
        var nameChars = new StringBuilder();
        char[] invalidChars = Path.GetInvalidFileNameChars();
        foreach (char ch in rawName)
            nameChars.Append(invalidChars.Contains(ch) || char.IsWhiteSpace(ch) ? '_' : ch);
        string safeProductName = nameChars.ToString().Trim('_', '.');
        if (safeProductName.Length == 0) safeProductName = "Project";
        if (safeProductName.Length > 40) safeProductName = safeProductName.Substring(0, 40).TrimEnd('_', '.');

        string defaultName = $"{safeProductName}_{DateTime.Now:yyyy-MM-dd}.pdf";
        string path = EditorUtility.SaveFilePanel("Export Publishing Checklist PDF", "", defaultName, "pdf");
        if (string.IsNullOrEmpty(path)) return;

        // PDF operators need '.' as the decimal separator; on a comma-decimal OS locale the numbers
        // ("595,28") would make the file invalid. Restored in the finally block below.
        System.Globalization.CultureInfo previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            EditorUtility.DisplayProgressBar("Exporting PDF", "Collecting project data...", 0.3f);
            FetchProjectMetadata();
            EditorUtility.DisplayProgressBar("Exporting PDF", "Writing PDF...", 0.8f);

            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            FinzPdfDocument pdf = new FinzPdfDocument();

            // Header Banner
            string titleString = string.IsNullOrEmpty(productName) ? "PUBLISHING CHECKLIST" : $"{productName.ToUpper()} PUBLISHING CHECKLIST";
            pdf.DrawHeader(titleString, $"Generated: {currentDate} | Platform: {currentTarget}");

            if (CallAdmobOnlyEnabled)
            {
                var warningLines = new List<string> { CallAdmobOnlyExplanation, "Switched on in:" };
                warningLines.AddRange(callAdmobOnlyLocations.Select(l => "- " + l));
                pdf.DrawWarningBanner("CRITICAL: \"CALL ADMOB ONLY\" IS ON - MAX ADS ARE DISABLED", warningLines);
            }
            if (unreadableSettingsAssets.Count > 0)
            {
                var unreadableLines = new List<string> { "These settings files are saved in a binary format, so their values could not be read:" };
                unreadableLines.AddRange(unreadableSettingsAssets.Select(p => "- " + p));
                unreadableLines.Add("AppLovin SDK Key, AdMob App ID, MAX Ad Review, Gradle pre-processor and kotlinx.coroutines results below may be wrong.");
                pdf.DrawWarningBanner("SOME SETTINGS COULD NOT BE READ - RESULTS MAY BE WRONG", unreadableLines);
            }
            pdf.DrawSection("CRITICAL SAFETY CHECKS");
            pdf.DrawRow("Call Admob Only (AdController)",
                CallAdmobOnlyEnabled ? "FAIL - ON (all MAX ad calls disabled, only AdMob is called)" : "PASS (Off)",
                CallAdmobOnlyEnabled ? Color.red : new Color(0.1f, 0.6f, 0.2f));

            // ==========================================
            // TAB 1: PROJECT INFO
            // ==========================================
            pdf.DrawMajorSection("PROJECT INFO");
            
            pdf.DrawSection("1. PROJECT IDENTITY & VERSIONING");
            pdf.DrawRow("Product Name", productName);
            pdf.DrawRow("Company Name", companyName);
            pdf.DrawRow("Bundle Identifier", bundleIdentifier);
            pdf.DrawRow("Version (bundleVersion)", version);
            pdf.DrawRow("Bundle Version Code", buildVersionCode);
            pdf.DrawRow("Target Platform", currentTarget.ToString());
            pdf.DrawRow("Privacy Policy URL", string.IsNullOrEmpty(maxPrivacyUrl) ? "MISSING" : maxPrivacyUrl, string.IsNullOrEmpty(maxPrivacyUrl) ? Color.red : Color.black);

            // ==========================================
            // TAB 2: FOR MARKETING
            // ==========================================
            pdf.DrawMajorSection("FOR MARKETING");
            
            // 1. AppLovin MAX
            bool hasMaxDefine = currentActiveDefines.Contains("USE_MAX");
            bool allMaxSettingsOk = isMaxInstalled &&
                                    isMaxMigratedToUpm &&
                                    maxTermsFlowEnabled &&
                                    maxGdprFlowEnabled &&
                                    !maxOverrideTracking &&
                                    maxLocalizeTracking &&
                                    !maxVerboseLoggingEnabled;
            bool hasPrivacyPolicy = !string.IsNullOrWhiteSpace(maxPrivacyUrl);
            bool isMaxMarketingComplete = allMaxSettingsOk && hasPrivacyPolicy && hasMaxDefine;

            pdf.DrawSection("APPLOVIN MAX");
            if (isMaxMarketingComplete)
            {
                string maxVerText = string.IsNullOrEmpty(maxSdkVersion) ? "" : $"v{maxSdkVersion} ";
                pdf.DrawRow("Setup", $"{maxVerText}PASS", new Color(0.1f, 0.6f, 0.2f));
            }
            else
            {
                List<string> issues = new List<string>();
                if (!hasMaxDefine) issues.Add("Symbol Missing");
                if (!isMaxInstalled) issues.Add("MAX Not Installed");
                if (isMaxInstalled && !isMaxMigratedToUpm) issues.Add("Adapters Not Migrated to UPM");
                if (!hasPrivacyPolicy) issues.Add("Missing Privacy Policy");
                if (!allMaxSettingsOk) issues.Add("Settings Incomplete");
                string issueText = "FAIL (" + string.Join(", ", issues) + ")";
                pdf.DrawRow("Setup", issueText, Color.red);
            }

            if (installedMaxAdapters.Count == 0)
            {
                pdf.DrawRow("Installed Adapters", "None Installed", Color.gray);
            }
            else
            {
                foreach (var adapter in GetSortedAdapterInfos())
                {
                    pdf.DrawRow(adapter.displayName, FormatAdapterVersions(adapter), new Color(0.1f, 0.6f, 0.2f));
                }
                string missingAdaptersPdf = GetMissingCommonAdaptersText();
                if (missingAdaptersPdf.Length > 0) pdf.DrawRow("Not installed", missingAdaptersPdf, Color.gray);
            }

            // 2. AdMob
            bool hasAdmobDefine = currentActiveDefines.Contains("USE_ADMOB_PAID_EVENT");
            bool admobAndroidFiles = CheckAdMobAndroidFiles();
            bool admobIosFiles = CheckAdMobIosFiles();
            bool hasAdmobAppId = !string.IsNullOrWhiteSpace(activeGmaAppId);
            bool admobSettingsOk = gmaSettingsFound && gmaEnableGradlePreprocessor && gmaEnableKotlinxCoroutines;
            bool isAdmobMarketingComplete = admobSettingsOk && hasAdmobAppId && admobAndroidFiles && admobIosFiles && hasAdmobDefine;

            pdf.DrawSection("ADMOB");
            if (isAdmobMarketingComplete)
            {
                string admobVerText = string.IsNullOrEmpty(gmaSdkVersion) ? "" : $"v{gmaSdkVersion} ";
                pdf.DrawRow("Setup", $"{admobVerText}PASS", new Color(0.1f, 0.6f, 0.2f));
            }
            else
            {
                List<string> issues = new List<string>();
                if (!hasAdmobDefine) issues.Add("Symbol Missing");
                if (!gmaSettingsFound) issues.Add("Settings Missing");
                else if (!admobSettingsOk) issues.Add("Settings Incomplete");
                if (!hasAdmobAppId) issues.Add("Missing App ID");
                if (!admobAndroidFiles) issues.Add("Missing Plugins/Android Files");
                if (!admobIosFiles) issues.Add("Missing Plugins/iOS Files");
                pdf.DrawRow("Setup", "FAIL (" + string.Join(", ", issues) + ")", Color.red);
            }
            pdf.DrawRow("App ID", hasAdmobAppId ? activeGmaAppId : "MISSING", hasAdmobAppId ? Color.black : Color.red);

            // 3. Firebase
            bool hasAnalytics = upmManifestContent.Contains("\"com.google.firebase.analytics\"") || packageVersions.ContainsKey("com.google.firebase.analytics");
            bool hasCrashlytics = upmManifestContent.Contains("\"com.google.firebase.crashlytics\"") || packageVersions.ContainsKey("com.google.firebase.crashlytics");
            string analyticsVer = packageVersions.ContainsKey("com.google.firebase.analytics") ? packageVersions["com.google.firebase.analytics"] : "";
            string crashlyticsVer = packageVersions.ContainsKey("com.google.firebase.crashlytics") ? packageVersions["com.google.firebase.crashlytics"] : "";
            string firebaseBaseVer = packageVersions.ContainsKey("com.google.firebase.app") ? packageVersions["com.google.firebase.app"] : analyticsVer;
            bool hasFirebaseApp = upmManifestContent.Contains("\"com.google.firebase.app\"") || packageVersions.ContainsKey("com.google.firebase.app");
            // Only Firebase App and Analytics are compulsory; Crashlytics (and the other Firebase modules) are optional.
            bool isFirebaseMarketingComplete = hasFirebaseApp && hasAnalytics && firebaseConfigFound;

            pdf.DrawSection("FIREBASE");
            if (isFirebaseMarketingComplete)
            {
                string fbVerText = string.IsNullOrEmpty(firebaseBaseVer) ? "" : $"v{firebaseBaseVer} ";
                pdf.DrawRow("Setup", $"{fbVerText}PASS", new Color(0.1f, 0.6f, 0.2f));
            }
            else
            {
                List<string> issues = new List<string>();
                if (!hasFirebaseApp) issues.Add("Missing Firebase App");
                if (!hasAnalytics) issues.Add("Missing Analytics");
                if (!firebaseConfigFound) issues.Add("Missing Config File");
                pdf.DrawRow("Setup", "FAIL (" + string.Join(", ", issues) + ")", Color.red);
            }

            pdf.DrawRow("Google Analytics", hasAnalytics ? $"INSTALLED (v{analyticsVer})" : "MISSING", hasAnalytics ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("Crashlytics (optional)", hasCrashlytics ? $"INSTALLED (v{crashlyticsVer})" : "Not installed (optional)", hasCrashlytics ? new Color(0.1f, 0.6f, 0.2f) : Color.gray);

            // 4. AppsFlyer
            bool hasAppsFlyerDefine = currentActiveDefines.Contains("USE_APPSFLYER_6_15");
            string afDevKey = FetchAppsFlyerDevKey();
            string afAppId = FetchAppsFlyerAppId();
            bool hasAfDevKey = !string.IsNullOrWhiteSpace(afDevKey);
            // iOS needs the App ID; every other platform must leave it empty.
            bool hasAfAppId = currentTarget == BuildTarget.iOS ? !string.IsNullOrWhiteSpace(afAppId) : string.IsNullOrWhiteSpace(afAppId);
            bool afDebugEnabled = IsAppsFlyerDebugEnabled();
            bool isAppsFlyerMarketingComplete = hasAppsFlyerDefine && hasAfDevKey && hasAfAppId && !afDebugEnabled;

            pdf.DrawSection("APPSFLYER");
            if (isAppsFlyerMarketingComplete)
            {
                pdf.DrawRow("Setup", "Done (PASS)", new Color(0.1f, 0.6f, 0.2f));
            }
            else
            {
                List<string> issues = new List<string>();
                if (!hasAppsFlyerDefine) issues.Add("SDK Not Enabled");
                if (!hasAfDevKey) issues.Add("Missing Dev Key / Prefab");
                if (afDebugEnabled) issues.Add("Is Debug enabled");
                if (!hasAfAppId) issues.Add(currentTarget == BuildTarget.iOS ? "Missing App ID" : "App ID must be empty on Android");
                pdf.DrawRow("Setup", "FAIL (" + string.Join(", ", issues) + ")", Color.red);
            }

            pdf.DrawRow("Dev Key", hasAfDevKey ? afDevKey : "MISSING", hasAfDevKey ? Color.black : Color.red);
            pdf.DrawRow("Is Debug", !afDebugEnabled ? "PASS (Disabled)" : "FAIL (Enabled)", !afDebugEnabled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

            // 5. Project Settings (Marketing)
            pdf.DrawSection("PROJECT SETTINGS");
            pdf.DrawRow("Orientation", PlayerSettings.defaultInterfaceOrientation.ToString());
            
            bool stripDisabled = !PlayerSettings.stripEngineCode;
            pdf.DrawRow("Strip Engine Code", stripDisabled ? "Disabled (PASS)" : "Enabled (FAIL)", stripDisabled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            
            if (currentTarget != BuildTarget.iOS) // Android-only rows
            {
                pdf.DrawRow("Min API Level", PlayerSettings.Android.minSdkVersion.ToString().Replace("AndroidApiLevel", ""));
                pdf.DrawRow("Target API Level", ((int)PlayerSettings.Android.targetSdkVersion).ToString());

                bool permsOk = manifestContent.Contains("android.permission.INTERNET") &&
                               manifestContent.Contains("android.permission.ACCESS_NETWORK_STATE") &&
                               manifestContent.Contains("com.google.android.gms.permission.AD_ID") &&
                               manifestContent.Contains("android.permission.READ_PHONE_STATE") &&
                               manifestContent.Contains("android.permission.ACCESS_WIFI_STATE");
                pdf.DrawRow("Android Permissions", permsOk ? "PASS" : "MISSING", permsOk ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            }

            // ==========================================
            // TAB 3: FOR DEV
            // ==========================================
            pdf.DrawMajorSection("FOR DEV");

            // 2. Ads Ids
            pdf.DrawSection("2. ADS IDS");
#if USE_MAX
            DrawPdfAdIdRow(pdf, "AppLovin SDK Key", maxSdkKey);
            
            if (isGoogleAdapterInstalled)
            {
                if (currentTarget == BuildTarget.Android) DrawPdfAdIdRow(pdf, "AdMob App ID (Android)", maxAdMobAndroidId);
                else if (currentTarget == BuildTarget.iOS) DrawPdfAdIdRow(pdf, "AdMob App ID (iOS)", maxAdMobIosId);
            }

            DrawPdfAdIdRow(pdf, "Banner", AdsIds.BannerAdUnitId());
            DrawPdfAdIdRow(pdf, "MREC Banner (optional)", AdsIds.MRECBannerAdUnitId(), true);
            DrawPdfAdIdRow(pdf, "Interstitial", AdsIds.InterstitialAdUnitId());
            DrawPdfAdIdRow(pdf, "Rewarded", AdsIds.RewardedAdUnitId());

    #if THREE_TIER_INTER
            DrawPdfAdIdRow(pdf, "Interstitial Tier 1", AdsIds.InterstitialAdUnitIdTier1());
            DrawPdfAdIdRow(pdf, "Interstitial Tier 2", AdsIds.InterstitialAdUnitIdTier2());
            DrawPdfAdIdRow(pdf, "Interstitial Tier 3", AdsIds.InterstitialAdUnitIdTier3());
    #endif

    #if USE_MAX_OPENADS
            DrawPdfAdIdRow(pdf, "App Open", AdsIds.AppOpenAdUnitId_MAX());
    #endif
#endif

#if USE_ADMOB_SIMPLE_BANNER || USE_ADMOB_MREC_BANNER || USE_ADMOB_STATIC_AD || USE_ADMOB_INTERSITITIAL_AD || USE_ADMOB_REWARD_AD || USE_ADMOB_REWARD_INTERSITITIAL_AD || USE_ADMOB_OPEN_AD_8_5
    #if USE_ADMOB_SIMPLE_BANNER
            DrawPdfAdIdRow(pdf, "AdMob Banner", AdsIds.BannerAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_MREC_BANNER
            DrawPdfAdIdRow(pdf, "AdMob MREC (optional)", AdsIds.MrecAdUnitIdAdmob(), true);
    #endif
    #if USE_ADMOB_STATIC_AD
            DrawPdfAdIdRow(pdf, "AdMob Static", AdsIds.StaticAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_INTERSITITIAL_AD
            DrawPdfAdIdRow(pdf, "AdMob Interstitial", AdsIds.InterstitialAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_REWARD_AD
            DrawPdfAdIdRow(pdf, "AdMob Rewarded", AdsIds.RewardAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_REWARD_INTERSITITIAL_AD
            DrawPdfAdIdRow(pdf, "AdMob Rewarded Interstitial", AdsIds.RewardIntersititialAdUnitIdAdmob());
    #endif
    #if USE_ADMOB_OPEN_AD_8_5
            DrawPdfAdIdRow(pdf, "AdMob App Open Tier 1", AdsIds.AppOpenAdTier1());
            DrawPdfAdIdRow(pdf, "AdMob App Open Tier 2", AdsIds.AppOpenAdTier2());
            DrawPdfAdIdRow(pdf, "AdMob App Open Tier 3", AdsIds.AppOpenAdTier3());
    #endif
#endif

            if (currentActiveDefines.Contains("USE_APPSFLYER_6_15"))
            {
                DrawPdfAdIdRow(pdf, "AppsFlyer Dev Key", FetchAppsFlyerDevKey());
                if (currentTarget == BuildTarget.iOS)
                {
                    DrawPdfAdIdRow(pdf, "AppsFlyer App ID", FetchAppsFlyerAppId());
                }
                else
                {
                    string pdfAfAppId = FetchAppsFlyerAppId();
                    bool pdfAppIdEmpty = string.IsNullOrWhiteSpace(pdfAfAppId);
                    pdf.DrawRow("AppsFlyer App ID", pdfAppIdEmpty ? "PASS (Empty - iOS only)" : $"FAIL (must be empty on Android: {pdfAfAppId})", pdfAppIdEmpty ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                }
            }

            // 3. Scripting Defines
            pdf.DrawSection("3. SCRIPTING DEFINE SYMBOLS");
            DrawPdfSymbolRow(pdf, "AdMob Paid Event", "USE_ADMOB_PAID_EVENT");
            DrawPdfSymbolRow(pdf, "AppsFlyer 6.15+", "USE_APPSFLYER_6_15");
            if (isMaxInstalled) DrawPdfSymbolRow(pdf, "AppLovin MAX", "USE_MAX");
            DrawPdfSymbolRow(pdf, "Google Analytics (Firebase)", "USE_FIREBASE");
            DrawPdfSymbolRow(pdf, "Firebase Remote Config", "USE_REMOTE_CONFIG");
            DrawPdfSymbolRow(pdf, "Firebase Crashlytics", "USE_CRASHLYTICS");
            DrawPdfSymbolRow(pdf, "In-App Native Review", "SHOW_NATIVE_RATE");

            if (currentTarget != BuildTarget.iOS) // Android-only section
            {
                // 4. Android Permissions
                pdf.DrawSection("4. ANDROID MANIFEST PERMISSIONS");
                pdf.DrawRow("Manifest Exists", manifestExists ? "YES (Plugins/Android)" : "MISSING", manifestExists ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                DrawPdfPermRow(pdf, "INTERNET", "android.permission.INTERNET");
                DrawPdfPermRow(pdf, "ACCESS_NETWORK_STATE", "android.permission.ACCESS_NETWORK_STATE");
                DrawPdfPermRow(pdf, "AD_ID (Google Play Services)", "com.google.android.gms.permission.AD_ID");
                DrawPdfPermRow(pdf, "READ_PHONE_STATE", "android.permission.READ_PHONE_STATE");
                DrawPdfPermRow(pdf, "ACCESS_WIFI_STATE", "android.permission.ACCESS_WIFI_STATE");
                DrawPdfPermRow(pdf, "VIBRATE (Optional)", "android.permission.VIBRATE");
                DrawPdfPermRow(pdf, "POST_NOTIFICATIONS (Optional)", "android.permission.POST_NOTIFICATIONS");
                if (manifestExists)
                {
                    bool hasGameActivity = ManifestHasGameActivity(manifestContent);
                    pdf.DrawRow("GameActivity block in manifest", hasGameActivity ? "FAIL (present - must be removed)" : "PASS (Not present)",
                        hasGameActivity ? Color.red : new Color(0.1f, 0.6f, 0.2f));
                }
            }

            // 5. Package Dependencies & Exact Versions
            pdf.DrawSection("5. PACKAGE DEPENDENCIES & VERSIONS");
            DrawPdfPackageRow(pdf, "External Dependency Manager", "com.google.external-dependency-manager", true);
            DrawPdfPackageRow(pdf, "Firebase App (Core)", "com.google.firebase.app", true);
            DrawPdfPackageRow(pdf, "Google Analytics (Firebase)", "com.google.firebase.analytics", true);
            if (currentTarget != BuildTarget.iOS) DrawPdfPackageRow(pdf, "Google Android App Bundle", "com.google.android.appbundle", true); // Android-only
            DrawPdfPackageRow(pdf, "Firebase Crashlytics", "com.google.firebase.crashlytics", false);
            DrawPdfPackageRow(pdf, "Firebase Cloud Messaging", "com.google.firebase.messaging", false);
            DrawPdfPackageRow(pdf, "Firebase Remote Config", "com.google.firebase.remote-config", false);
            DrawPdfPackageRow(pdf, "Google Play Common", "com.google.play.common", false);
            DrawPdfPackageRow(pdf, "Google Play Core", "com.google.play.core", false);
            DrawPdfPackageRow(pdf, "Google Play In-app Review", "com.google.play.review", false);

            // 6. Unity Player Settings
            pdf.DrawSection("6. UNITY PLAYER SETTINGS");
            pdf.DrawRow("Strip Engine Code", !PlayerSettings.stripEngineCode ? "PASS (Disabled)" : "FAIL (Enabled)", !PlayerSettings.stripEngineCode ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            if (currentTarget == BuildTarget.iOS)
            {
                string iosCompression = GetIosCompressionMethod();
                bool iosCompressionOk = iosCompression == "LZ4HC";
                pdf.DrawRow("iOS Compression Method", iosCompressionOk ? "PASS (LZ4HC)" : $"FAIL ({iosCompression ?? "Unknown"} - must be LZ4HC)", iosCompressionOk ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Hide Home Button on iPhone X", PlayerSettings.iOS.hideHomeButton ? "PASS (Enabled)" : "FAIL (Disabled)", PlayerSettings.iOS.hideHomeButton ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            }

            if (currentTarget != BuildTarget.iOS) // Android-only: iOS has no custom templates / Android configuration
            {
                pdf.DrawRow("Custom Main Manifest", CheckCustomTemplateExists("AndroidManifest.xml") ? "PASS" : "FAIL", CheckCustomTemplateExists("AndroidManifest.xml") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Launcher Manifest", CheckCustomTemplateExists("LauncherManifest.xml") ? "PASS" : "FAIL", CheckCustomTemplateExists("LauncherManifest.xml") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Main Gradle Template", CheckCustomTemplateExists("mainTemplate.gradle") ? "PASS" : "FAIL", CheckCustomTemplateExists("mainTemplate.gradle") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Launcher Gradle", CheckCustomTemplateExists("launcherTemplate.gradle") ? "PASS" : "FAIL", CheckCustomTemplateExists("launcherTemplate.gradle") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Base Gradle", CheckCustomTemplateExists("baseProjectTemplate.gradle") ? "PASS" : "FAIL", CheckCustomTemplateExists("baseProjectTemplate.gradle") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Gradle Properties", CheckCustomTemplateExists("gradleTemplate.properties") ? "PASS" : "FAIL", CheckCustomTemplateExists("gradleTemplate.properties") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Gradle Settings", CheckCustomTemplateExists("settingsTemplate.gradle") ? "PASS" : "FAIL", CheckCustomTemplateExists("settingsTemplate.gradle") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Custom Proguard File", !CheckCustomTemplateExists("proguard-user.txt") ? "PASS (Disabled)" : "FAIL (Enabled)", !CheckCustomTemplateExists("proguard-user.txt") ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

                SerializedObject projectSettingsObj = new SerializedObject(Resources.FindObjectsOfTypeAll<PlayerSettings>()[0]);
                SerializedProperty appEntryProp = projectSettingsObj.FindProperty("androidApplicationEntry");
                int appEntry = appEntryProp != null ? appEntryProp.intValue : 1;
                bool appEntryValid = appEntryProp == null || appEntry == 1;
                string appEntryText = appEntryValid ? "PASS (Activity)" : (appEntry == 0 ? "FAIL (NONE SELECTED)" : (appEntry == 2 ? "FAIL (GameActivity)" : "FAIL (Custom/Mixed)"));
                pdf.DrawRow("Application Entry Point", appEntryText, appEntryValid ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            
                bool hasArmV7 = (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARMv7) != 0;
                bool hasArm64 = (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0;
                pdf.DrawRow("Target Architectures", (hasArmV7 && hasArm64) ? "PASS (ARMv7 + ARM64)" : "FAIL", (hasArmV7 && hasArm64) ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Minimum API Level", PlayerSettings.Android.minSdkVersion == AndroidSdkVersions.AndroidApiLevel25 ? "PASS (Level 25)" : "FAIL", PlayerSettings.Android.minSdkVersion == AndroidSdkVersions.AndroidApiLevel25 ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Target API Level", (int)PlayerSettings.Android.targetSdkVersion >= 36 ? $"PASS (Level {(int)PlayerSettings.Android.targetSdkVersion})" : "FAIL", (int)PlayerSettings.Android.targetSdkVersion >= 36 ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            }

            pdf.DrawRow("Default Orientation", PlayerSettings.defaultInterfaceOrientation == UIOrientation.AutoRotation ? "PASS (Auto Rotation)" : "FAIL", PlayerSettings.defaultInterfaceOrientation == UIOrientation.AutoRotation ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("Fullscreen Mode", PlayerSettings.fullScreenMode == FullScreenMode.FullScreenWindow ? "PASS (Fullscreen Window)" : "FAIL", PlayerSettings.fullScreenMode == FullScreenMode.FullScreenWindow ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

            // 7. AppLovin MAX Settings
            pdf.DrawSection("7. APPLOVIN MAX SETTINGS");
            pdf.DrawRow("AppLovin MAX Plugin", isMaxInstalled ? $"INSTALLED (v{maxSdkVersion})" : "MISSING", isMaxInstalled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            if (isMaxInstalled) {
                pdf.DrawRow("Adapters Migrated to UPM", isMaxMigratedToUpm ? "PASS (Migrated)" : "FAIL (NOT Migrated - run Integration Manager migration before publishing)", isMaxMigratedToUpm ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("MAX Ad Review (optional)", maxAdReviewEnabled ? "PASS (Enabled)" : "Disabled (optional)", maxAdReviewEnabled ? new Color(0.1f, 0.6f, 0.2f) : Color.gray);
                pdf.DrawRow("Terms and Privacy Flow", maxTermsFlowEnabled ? "PASS (Enabled)" : "FAIL", maxTermsFlowEnabled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Show in GDPR Regions", maxGdprFlowEnabled ? "PASS (Enabled)" : "FAIL", maxGdprFlowEnabled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Override User Tracking Desc.", !maxOverrideTracking ? "PASS (Disabled)" : "FAIL", !maxOverrideTracking ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Localize User Tracking Desc.", maxLocalizeTracking ? "PASS (Enabled)" : "FAIL", maxLocalizeTracking ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Enable Verbose Logging", !maxVerboseLoggingEnabled ? "PASS (Disabled)" : "FAIL (Enabled)", !maxVerboseLoggingEnabled ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

                pdf.DrawRow("--- INSTALLED ADAPTERS ---", "");
                if (installedMaxAdapters.Count == 0)
                {
                    pdf.DrawRow("Adapters", "None Installed", Color.gray);
                }
                else
                {
                    pdf.DrawRow("Adapters installed", installedMaxAdapters.Count.ToString(), Color.black);
                    foreach (var adapter in GetSortedAdapterInfos())
                    {
                        pdf.DrawRow(adapter.displayName, FormatAdapterVersions(adapter), new Color(0.1f, 0.6f, 0.2f));
                    }
                    string missingAdaptersPdf2 = GetMissingCommonAdaptersText();
                    if (missingAdaptersPdf2.Length > 0) pdf.DrawRow("Not installed", missingAdaptersPdf2, Color.gray);
                }
            }

            // 8. Google Mobile Ads (AdMob) Settings
            pdf.DrawSection("8. GOOGLE MOBILE ADS (ADMOB) SETTINGS");
            pdf.DrawRow("Google Mobile Ads SDK", gmaSettingsFound ? $"INSTALLED (v{gmaSdkVersion})" : "MISSING", gmaSettingsFound ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            if (gmaSettingsFound) {
                string platformLabel = currentTarget == BuildTarget.Android ? "Android" : "iOS";
                bool isIdNotEmpty = !string.IsNullOrWhiteSpace(activeGmaAppId);
                bool doesMatchMax = !isGoogleAdapterInstalled || string.Equals(activeGmaAppId, activeMaxAppId, StringComparison.Ordinal);

                string statusText = !isIdNotEmpty ? "FAIL (Missing)" : (isGoogleAdapterInstalled && !doesMatchMax ? $"FAIL (Mismatch with MAX: {activeMaxAppId})" : $"PASS ({activeGmaAppId})");
                Color statusColor = (isIdNotEmpty && doesMatchMax) ? new Color(0.1f, 0.6f, 0.2f) : Color.red;
                pdf.DrawRow($"AdMob App ID ({platformLabel})", statusText, statusColor);

                pdf.DrawRow("Gradle Build Pre-processor", gmaEnableGradlePreprocessor ? "PASS (Enabled)" : "FAIL", gmaEnableGradlePreprocessor ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("Kotlinx Coroutines Packaging", gmaEnableKotlinxCoroutines ? "PASS (Enabled)" : "FAIL", gmaEnableKotlinxCoroutines ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            }

            // 9. External Dependency Manager Settings
            pdf.DrawSection("9. EXTERNAL DEPENDENCY MANAGER");
            pdf.DrawRow("Use Gradle Daemon", edmUseGradleDaemon ? "PASS (Enabled)" : "FAIL (Disabled)", edmUseGradleDaemon ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("Enable Auto-Resolution", !edmAutoResolve ? "PASS (Disabled)" : "FAIL (Enabled)", !edmAutoResolve ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("Enable Resolution On Build", !edmResolveOnBuild ? "PASS (Disabled)" : "FAIL (Enabled)", !edmResolveOnBuild ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("Install Android Packages", edmInstallAndroidPackages ? "PASS (Enabled)" : "FAIL (Disabled)", edmInstallAndroidPackages ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

            // 10. Firebase Configuration
            pdf.DrawSection("10. FIREBASE CONFIGURATION");
            string expectedFileType = currentTarget == BuildTarget.Android ? "google-services.json" : "GoogleService-Info.plist";
            pdf.DrawRow($"Config File ({currentTarget})", firebaseConfigFound ? $"PASS ({Path.GetFileName(firebaseDetectedFilePath)})" : $"MISSING ({expectedFileType})", firebaseConfigFound ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            if (firebaseConfigFound)
            {
                pdf.DrawRow("Firebase Project ID", firebaseDetectedProjectId);
                pdf.DrawRow("Google App ID", firebaseDetectedAppId);
                pdf.DrawRow("Package ID Match", firebasePackageMatch ? $"PASS ({firebaseDetectedPackageName})" : $"FAIL (Mismatch: {firebaseDetectedPackageName})", firebasePackageMatch ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            }
            if (!string.IsNullOrEmpty(firebaseConflictWarning))
            {
                pdf.DrawRow("Platform Conflict", firebaseConflictWarning, new Color(1f, 0.5f, 0f));
            }

            // 11. Runtime Checks
            pdf.DrawSection("11. RUNTIME VALIDATION RESULTS");
            if (!SessionState.GetBool(PREF_TEST_COMPLETE, false))
            {
                pdf.DrawRow("Play Mode Test", "NOT RUN - start the verification with the first scene open", Color.gray);
            }
            else
            {
            pdf.DrawRow("AdController Found", SessionState.GetBool(PREF_RES_ADCONTROLLER, false) ? "PASS" : "MISSING", SessionState.GetBool(PREF_RES_ADCONTROLLER, false) ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            pdf.DrawRow("FinzAnalysisManager Found", SessionState.GetBool(PREF_RES_ANALYSIS, false) ? "PASS" : "MISSING", SessionState.GetBool(PREF_RES_ANALYSIS, false) ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
            
            bool startAdPassed = SessionState.GetBool(PREF_START_LOG, false) || SessionState.GetBool(PREF_START_STATE, false) || SessionState.GetBool(PREF_START_EVENT, false) || SessionState.GetBool(PREF_START_SDK, false);
            pdf.DrawRow("StartAdController() Call", startAdPassed ? "PASS (Verified)" : "NOT EXECUTED", startAdPassed ? new Color(0.1f, 0.6f, 0.2f) : Color.red);

            if (currentActiveDefines.Contains("USE_APPSFLYER_6_15"))
            {
                pdf.DrawRow("AppsFlyer Component", SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false) ? "PASS" : "MISSING", SessionState.GetBool(PREF_RES_APPSFLYER_FOUND, false) ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                pdf.DrawRow("AppsFlyer DontDestroyOnLoad", SessionState.GetBool(PREF_RES_APPSFLYER_DDOL, false) ? "PASS" : "FAIL", SessionState.GetBool(PREF_RES_APPSFLYER_DDOL, false) ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                
                if (currentTarget == BuildTarget.iOS)
                {
                    bool isValid = SessionState.GetBool(PREF_RES_APPSFLYER_APPID_VALID, false);
                    pdf.DrawRow($"AppsFlyer App ID ({currentTarget})", isValid ? "PASS" : "FAIL", isValid ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
                }
            }
            }

            pdf.Save(path);
            EditorUtility.RevealInFinder(path);
            Debug.Log($"[Finz Validator] QA Report PDF successfully generated: {path}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Validator] Failed to export PDF: {ex.Message}");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previousCulture;
            EditorUtility.ClearProgressBar();
        }
    }

    private void DrawPdfAdIdRow(FinzPdfDocument pdf, string label, string val, bool optional = false)
    {
        if (string.IsNullOrWhiteSpace(val))
        {
            if (optional) pdf.DrawRow(label, "EMPTY (optional)", Color.gray);
            else pdf.DrawRow(label, "MISSING / EMPTY", Color.red);
        }
        else
        {
            pdf.DrawRow(label, val, Color.black);
        }
    }

    private void DrawPdfPackageRow(FinzPdfDocument pdf, string name, string id, bool mandatory)
    {
        bool installed = HasPackage(id);
        string ver = packageVersions.ContainsKey(id) ? $"v{packageVersions[id]}" : "Unknown Version";
        string status = installed ? $"INSTALLED ({ver})" : (mandatory ? "MISSING (Required)" : "Not Installed (Optional)");
        Color c = installed ? new Color(0.1f, 0.6f, 0.2f) : (mandatory ? Color.red : Color.gray);
        pdf.DrawRow(name, status, c);
    }

    private void DrawPdfSymbolRow(FinzPdfDocument pdf, string name, string symbol)
    {
        bool active = HasDefine(symbol);
        pdf.DrawRow($"{name} ({symbol})", active ? "ACTIVE (PASS)" : "INACTIVE", active ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
    }

    private void DrawPdfPermRow(FinzPdfDocument pdf, string name, string permId)
    {
        bool present = HasPermission(permId);
        pdf.DrawRow(name, present ? "PRESENT (PASS)" : "MISSING", present ? new Color(0.1f, 0.6f, 0.2f) : Color.red);
    }

    // --- LIGHTWEIGHT STANDALONE PDF 1.4 BUILDER ---
    private class FinzPdfDocument
    {
        private class Page
        {
            public List<string> Ops = new List<string>();
        }

        private List<Page> pages = new List<Page>();
        private Page curPage;
        private float curY = 800f;
        private const float PageWidth = 595.28f;
        private const float PageHeight = 841.89f;
        private const float MarginL = 40f;

        public FinzPdfDocument()
        {
            NewPage();
        }

        private void NewPage()
        {
            curPage = new Page();
            pages.Add(curPage);
            curY = 800f;
        }

        private void CheckPage(float needed = 25f)
        {
            if (curY - needed < 50f)
            {
                NewPage();
            }
        }

        public void DrawHeader(string title, string subtitle)
        {
            curPage.Ops.Add($"0.12 0.15 0.20 rg 0 760 {PageWidth:F2} 82 re f");
            AddText(title, MarginL, 805, 15, true, Color.white);
            AddText(subtitle, MarginL, 785, 9, false, new Color(0.7f, 0.85f, 1f));
            curY = 735f;
        }

        // Full-width red block with white text; long lines are wrapped to fit the page.
        public void DrawWarningBanner(string title, IList<string> lines)
        {
            const int maxChars = 95;
            var wrapped = new List<string>();
            foreach (string line in lines)
            {
                string current = "";
                foreach (string word in (line ?? "").Split(' '))
                {
                    if (current.Length > 0 && current.Length + 1 + word.Length > maxChars) { wrapped.Add(current); current = word; }
                    else current = current.Length == 0 ? word : current + " " + word;
                }
                wrapped.Add(current);
            }

            float height = 34f + wrapped.Count * 12f;
            CheckPage(height + 10f);
            float top = curY + 6f;
            curPage.Ops.Add($"0.72 0.07 0.07 rg {MarginL:F2} {top - height:F2} {PageWidth - (MarginL * 2):F2} {height:F2} re f");
            AddText(title, MarginL + 10, top - 20f, 12, true, Color.white);
            float y = top - 36f;
            foreach (string line in wrapped)
            {
                AddText(line, MarginL + 10, y, 9, false, Color.white);
                y -= 12f;
            }
            curY = top - height - 6f;
        }

        public void DrawMajorSection(string title)
        {
            CheckPage(50f);
            curY -= 15f;
            curPage.Ops.Add($"0.15 0.30 0.50 rg {MarginL:F2} {curY - 6:F2} {PageWidth - (MarginL * 2):F2} 24 re f");
            AddText(title, MarginL + 10, curY + 2, 12, true, Color.white);
            curY -= 25f;
        }

        public void DrawSection(string title)
        {
            CheckPage(40f);
            curY -= 10f;
            curPage.Ops.Add($"0.92 0.94 0.96 rg {MarginL:F2} {curY - 3:F2} {PageWidth - (MarginL * 2):F2} 18 re f");
            AddText(title, MarginL + 6, curY + 2, 10, true, new Color(0.15f, 0.25f, 0.35f));
            curY -= 20f;
        }

        public void DrawRow(string label, string val, Color? valColor = null)
        {
            CheckPage(18f);
            Color c = valColor ?? Color.black;
            AddText(label, MarginL + 8, curY, 8.5f, false, new Color(0.25f, 0.25f, 0.25f));
            AddText(val, MarginL + 250, curY, 8.5f, true, c);

            curPage.Ops.Add($"0.90 0.90 0.90 RG 0.5 w {MarginL + 6:F2} {curY - 4:F2} m {PageWidth - MarginL - 6:F2} {curY - 4:F2} l S");
            curY -= 15f;
        }

        private void AddText(string text, float x, float y, float size, bool bold, Color color)
        {
            if (string.IsNullOrEmpty(text)) text = "";
            string font = bold ? "/F2" : "/F1";
            string safe = SanitizeAscii(text).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            curPage.Ops.Add($"BT {font} {size:F1} Tf {color.r:F3} {color.g:F3} {color.b:F3} rg {x:F2} {y:F2} Td ({safe}) Tj ET");
        }

        // The PDF content stream is written out with Encoding.ASCII (see Save()), since the
        // base-14 fonts referenced here only have glyphs for the ASCII range. Without this,
        // any non-ASCII character (status glyphs copied in from the on-screen UI, smart
        // quotes/em-dashes in a product name, etc.) silently turns into '?' at save time.
        // Map the common ones to a readable ASCII equivalent instead, and fall back to '?'
        // only for anything else.
        private static string SanitizeAscii(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            // Handle outside-the-BMP glyphs (surrogate pairs, e.g. 📄 U+1F4C4) as whole-string
            // replacements first — a surrogate pair can't be matched as a single char below.
            text = text.Replace("📄", "[PDF]");

            var sb = new StringBuilder(text.Length);
            foreach (char ch in text)
            {
                switch (ch)
                {
                    case '✔': sb.Append("[OK]"); break;
                    case '✖': sb.Append("[X]"); break;
                    case '⚠': sb.Append("[!]"); break;
                    case '⏳': sb.Append("[...]"); break;
                    case '▶': sb.Append('>'); break;
                    case '⏹': sb.Append("[STOP]"); break;
                    case '—': sb.Append('-'); break;
                    case '…': sb.Append("..."); break;
                    case '‘': case '’': sb.Append('\''); break;
                    case '“': case '”': sb.Append('"'); break;
                    default:
                        sb.Append(ch <= 127 ? ch : '?');
                        break;
                }
            }
            return sb.ToString();
        }

        public void Save(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (StreamWriter sw = new StreamWriter(fs, Encoding.ASCII))
            {
                List<long> offsets = new List<long>();
                sw.Write("%PDF-1.4\n");
                sw.Flush();

                offsets.Add(fs.Position);
                sw.Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                sw.Flush();

                int pageCount = pages.Count;
                StringBuilder kids = new StringBuilder();
                for (int i = 0; i < pageCount; i++) kids.Append($"{3 + (i * 2)} 0 R ");
                
                offsets.Add(fs.Position);
                sw.Write($"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pageCount} >>\nendobj\n");
                sw.Flush();

                int font1Obj = 3 + (pageCount * 2);
                int font2Obj = font1Obj + 1;

                for (int i = 0; i < pageCount; i++)
                {
                    int pageObj = 3 + (i * 2);
                    int contentObj = pageObj + 1;

                    offsets.Add(fs.Position);
                    sw.Write($"{pageObj} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth:F2} {PageHeight:F2}] /Contents {contentObj} 0 R /Resources << /Font << /F1 {font1Obj} 0 R /F2 {font2Obj} 0 R >> >> >>\nendobj\n");
                    sw.Flush();

                    string streamData = string.Join("\n", pages[i].Ops);
                    byte[] streamBytes = Encoding.ASCII.GetBytes(streamData);

                    offsets.Add(fs.Position);
                    sw.Write($"{contentObj} 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n{streamData}\nendstream\nendobj\n");
                    sw.Flush();
                }

                offsets.Add(fs.Position);
                sw.Write($"{font1Obj} 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");
                sw.Flush();

                offsets.Add(fs.Position);
                sw.Write($"{font2Obj} 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");
                sw.Flush();

                long xrefPos = fs.Position;
                int totalObjs = 1 + offsets.Count;
                sw.Write($"xref\n0 {totalObjs}\n0000000000 65535 f \n");
                foreach (long off in offsets) sw.Write($"{off:D10} 00000 n \n");

                sw.Write($"trailer\n<< /Size {totalObjs} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
                sw.Flush();
            }
        }
    }
}