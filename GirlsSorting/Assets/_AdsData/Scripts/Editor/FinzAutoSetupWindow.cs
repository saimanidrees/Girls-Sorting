using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System;
using System.Collections;
using System.Reflection;

public class FinzAutoSetupWindow : EditorWindow
{
    private class SetupStep
    {
        public string title;
        public string description;
        public bool isComplete;
    }

    public class TemplateItem
    {
        public string id;
        public string fileName;
        public bool isInstalled;
    }

    public class PackageItem
    {
        public string id;
        public bool isSelected;
        public bool isMandatory;
        public bool isInstalled; 

        // Version the dev picked (packages come from Google's official registry).
        public string selectedVersion;
        public List<string> versions = new List<string>();   // newest first
        public string[] versionsArray = new string[0];
    }

    public class PermissionItem
    {
        public string id;
        public bool isSelected;
        public bool isMandatory;
        public bool isInstalled;
    }

    public class SDKItem
    {
        public string id;
        public string url;
        public string fileName;
        public bool isImported;
        public bool isSetupComplete;
        public bool isMigratedToUpm;

        public string sdkKey = "";
        public string privacyPolicyUrl = "";
        public string admobAppId = "";
        public string appsFlyerDevKey = "";
        public string appsFlyerAppId = ""; // iOS only (iTunes application id)
        
        public bool enableMaxOpenAds = false;
        public bool enableMaxThreeTierInter = false;
        public bool enableAdmobOpenAd = false;

        // Set for the SDKs downloaded from the vendor's own GitHub releases (AppLovin MAX, AdMob).
        public FinzSdkSources.Source source;
        public List<FinzSdkSources.Release> releases = new List<FinzSdkSources.Release>();
        public string[] releaseLabels = new string[0];
        public int selectedReleaseIndex;
    }

    public class AdapterItem
    {
        public string id;                // label shown to the dev
        public string[] nameAliases;     // AppLovin "Name" values (also the UPM package token), normalized
        public string[] displayAliases;  // fragments of AppLovin "DisplayName", normalized
        public bool isSelected;
        public bool isInstalled;
        public int state;                // 0 idle, 1 installing, 2 done, 3 failed
        public string message = "";
    }

    private List<AdapterItem> adapterChecklist;
    private List<SetupStep> checklist;
    private List<TemplateItem> templateChecklist;
    private List<PackageItem> packageChecklist;
    private List<PermissionItem> permissionChecklist;
    private List<SDKItem> sdkChecklist;
    
    private Vector2 scrollPos;
    
    // UI Tab State
    private int selectedTab = 0;
    private const string PREF_SELECTED_TAB = "FinzSetup_SelectedTab";
    
    // Master Automation State Machine Key
    private const string PREF_AUTO_STATE = "FinzSetup_AutoState";
    
    [NonSerialized] private bool isExecutingClean = false;
    [NonSerialized] private bool isInstallingPackages = false;
    [NonSerialized] private SDKItem currentlyImportingSDK = null;
    
    private string currentDownloadId = "";
    private float downloadProgress = 0f;
    [NonSerialized] private int pkgBatchTotal = 0;
    [NonSerialized] private int pkgBatchDone = 0;

    // Clean Slate runs one sub-step per timed editor tick (see TickCleanSequence) so progress is visible.
    private static readonly int[] CleanStepOrder = { 0, 1, 3, 4, 5 };
    private const double CleanStepDelaySeconds = 0.35;
    private static bool s_cleanReloadLocked;
    [NonSerialized] private int cleanQueuePos = -1;
    [NonSerialized] private double cleanNextStepAt;
    [NonSerialized] private int cleanFailedIndex = -1;
    [NonSerialized] private string cleanError = "";

    // EditorPrefs are shared by every Unity project on this machine. The "step done / SDK set up" flags describe ONE project,
    // so their keys carry a short id of the project folder - otherwise a fresh project would show steps as already done.
    private static string cachedProjectId;
    private static string ProjectScopedKey(string key)
    {
        if (cachedProjectId == null)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] hash = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Application.dataPath));
                cachedProjectId = BitConverter.ToString(hash, 0, 4).Replace("-", "");
            }
        }
        return key + "_" + cachedProjectId;
    }

    private const string PREF_CLEAN_DONE = "FinzSetup_CleanDone";
    private const string PREF_MAX_SETUP = "FinzSetup_MAX_SetupComplete";
    private const string PREF_ADMOB_SETUP = "FinzSetup_AdMob_SetupComplete";
    private const string PREF_APPSFLYER_SETUP = "FinzSetup_AppsFlyer_SetupComplete";
    private const string PREF_PENDING_IMPORT = "FinzSetup_PendingImportId";
    private const string PREF_PENDING_MAX_MIGRATION = "FinzSetup_PendingMaxUpmMigration";
    private const string PREF_MAX_MIGRATION_DEADLINE_UTC = "FinzSetup_PendingMaxUpmMigrationDeadlineUtc";
    private const string PREF_MAX_MIGRATION_LAST_ATTEMPT_UTC = "FinzSetup_PendingMaxUpmMigrationLastAttemptUtc";
    private const string PREF_MAX_MIGRATION_AUTO_ATTEMPTS = "FinzSetup_MaxUpmMigrationAutoAttempts";
    private const int MAX_MIGRATION_AUTO_ATTEMPT_LIMIT = 3;
    private const string PREF_PENDING_ADAPTERS = "FinzSetup_PendingMaxAdapters";
    private const string PREF_ADAPTER_PREFIX = "FinzSetup_MaxAdapter_";
    // Same EditorPrefs key AppLovin's Integration Manager ("Enable Verbose Logging") and MaxSdk.SetVerboseLogging use.
    private const string MAX_VERBOSE_LOGGING_PREF_KEY = "com.applovin.verbose_logging_enabled";

    // Persistent Settings Keys
    private const string PREF_MAX_SDK_KEY = "FinzSetup_MaxSdkKey";
    private const string PREF_MAX_PRIVACY = "FinzSetup_MaxPrivacy";
    private const string PREF_MAX_ADMOB_ID = "FinzSetup_MaxAdmobId";
    private const string PREF_MAX_OPENADS = "FinzSetup_MaxOpenAds";
    private const string PREF_MAX_THREE_TIER = "FinzSetup_MaxThreeTier";
    private const string PREF_ADMOB_APP_ID = "FinzSetup_AdmobAppId";
    private const string PREF_ADMOB_OPEN_AD = "FinzSetup_AdmobOpenAd";
    private const string PREF_APPSFLYER_DEV_KEY = "FinzSetup_AppsFlyerDevKey";
    private const string PREF_APPSFLYER_APP_ID = "FinzSetup_AppsFlyerAppId";

    private readonly string[] rootCleanupFolders = { "AppsFlyer", "GeneratedLocalRepo", "GoogleMobileAds", "MaxSdk", "PlayServicesResolver", "LevelPlay" };
    private readonly string[] androidCleanupItems = { "AndroidManifest", "baseProjectTemplate", "FirebaseApp", "FirebaseCrashlytics", "googlemobileads-unity", "GoogleMobileAdsPlugin", "gradleTemplate", "LauncherManifest", "launcherTemplate", "mainTemplate", "settingsTemplate" };
    private readonly string[] iosCleanupItems = { "GADUADNetworkExtras", "NativeTemplates", "unity-plugin-library" };

    private readonly string[] pluginSymbols = {
        "USE_MAX", "USE_MAX_OPENADS", "THREE_TIER_INTER", "USE_MAX_LOW_INTERSITITAL", "USE_MAX_SECOND_BANNER",
        "USE_ADMOB_SIMPLE_BANNER", "USE_ADMOB_MREC_BANNER", "USE_ADMOB_STATIC_AD",
        "USE_ADMOB_INTERSITITIAL_AD", "USE_ADMOB_REWARD_AD", "USE_ADMOB_REWARD_INTERSITITIAL_AD",
        "USE_ADMOB_PAID_EVENT", "USE_ADMOB_OPEN_AD_8_5", "USE_ADMOB_OPEN_AD_7_2_0", "USE_TIER_APP_OPEN", "Admob_Ads",
        "LEVELPLAY_DEPENDENCIES_INSTALLED", "USE_IS",
        "USE_FIREBASE", "USE_REMOTE_CONFIG", "USE_CRASHLYTICS",
        "SHOW_NATIVE_RATE", "USE_DELEGATES", "USE_PATCH", "USE_IDLE_MREC", "USE_EDITOR_TOOLS",
        "USE_APPSFLYER", "USE_APPSFLYER_6_15", "USE_FACEBOOK", "USE_FB_ADAPTER",
        "USE_BYTEBREW", "USE_ODEE", "USE_SOLARENGINE"
    };

    private readonly string[] packageKeywordsToRemove = { 
        "com.applovin", "com.finz", "com.google.firebase", "com.google.play", "com.google.external-dependency-manager", 
        "com.google.android.appbundle", "advertisement", "com.unity.ads", "levelplay", "ironsource", "multiplayer" 
    };

    [MenuItem("Finz/Auto Setup Dashboard")]
    public static void ShowWindow()
    {
        var window = GetWindow<FinzAutoSetupWindow>("Finz Setup Wizard");
        window.minSize = new Vector2(750, 750);
        window.Show();
    }

    private void OnEnable()
    {
        selectedTab = EditorPrefs.GetInt(PREF_SELECTED_TAB, 0);
        EditorApplication.update += MasterStateMachineUpdate;

        string pendingImportId = EditorPrefs.GetString(PREF_PENDING_IMPORT, "");
        if (!string.IsNullOrEmpty(pendingImportId))
        {
            EditorPrefs.DeleteKey(PREF_PENDING_IMPORT);
            // A domain reload (triggered by the newly imported scripts recompiling) can sever the
            // importPackageCompleted callback before OnSDKImportCompleted ever runs. If the SDK
            // that was mid-import was AppLovin MAX, still flag it for auto-migration so
            // MasterStateMachineUpdate picks it up once compilation settles.
            if (pendingImportId == "AppLovin MAX") EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, true);
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                try { CleanupDuplicateResolvers(); }
                catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Post-reload resolver cleanup failed: {ex.Message}"); }
                currentlyImportingSDK = null;
                isInstallingPackages = false;
                Repaint();
            };
        }

        Dictionary<string, bool> oldPkgSelections = new Dictionary<string, bool>();
        if (packageChecklist != null) foreach (var pkg in packageChecklist) oldPkgSelections[pkg.id] = pkg.isSelected;

        Dictionary<string, bool> oldPermSelections = new Dictionary<string, bool>();
        if (permissionChecklist != null) foreach (var perm in permissionChecklist) oldPermSelections[perm.id] = perm.isSelected;

        InitializeChecklist();
        InitializeTemplates();
        InitializePackages();
        InitializePermissions();
        InitializeSDKs();
        InitializeAdapters();

        foreach (var pkg in packageChecklist) if (oldPkgSelections.ContainsKey(pkg.id)) pkg.isSelected = oldPkgSelections[pkg.id];

        if (!SessionState.GetBool(FinzGoogleRegistry.FetchedSessionKey, false)) RefreshPackageVersionsAsync();
        if (!SessionState.GetBool(FinzSdkSources.FetchedSessionKey, false)) RefreshSdkReleasesAsync();
        foreach (var perm in permissionChecklist) if (oldPermSelections.ContainsKey(perm.id)) perm.isSelected = oldPermSelections[perm.id];

        try
        {
            CheckInstalledPackages();
            CheckInstalledPermissions();
            CheckInstalledSDKs();
            CheckInstalledTemplates();
        }
        catch (Exception ex)
        {
            // These read project files from disk purely to populate checkmarks in the UI —
            // a failure here must never block the window from opening.
            Debug.LogWarning($"[Finz Wizard] Could not fully refresh installed-state checks on open: {ex.Message}");
        }

        if (EditorPrefs.GetBool(ProjectScopedKey(PREF_CLEAN_DONE), false) && checklist != null) foreach (var step in checklist) step.isComplete = true;

        DisableMaxVerboseLogging();

        // MAX may already be imported (e.g. from an earlier session, where the post-import hook
        // below never got to run or gave up). Make sure it still ends up migrated to UPM.
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            RequestMaxMigrationIfNeeded(manual: false);
        };
    }

    private void OnDisable()
    {
        EditorPrefs.SetInt(PREF_SELECTED_TAB, selectedTab);
        EditorApplication.update -= MasterStateMachineUpdate;
    }

    private void OnDestroy()
    {
        // Window closed: never leave a script-reload lock behind. A queued adapter install stays
        // flagged in EditorPrefs and resumes the next time the window is open.
        ReleaseCleanReloadLock();
        ReleaseAdapterReloadLock();
    }

    // --- MASTER STATE MACHINE (AUTOMATED WORKFLOW) ---
    private void MasterStateMachineUpdate()
    {
        TickCleanSequence();
        TickAdapterInstall();

        // Runs independently of the automation state below — covers both the "Master Setup"
        // flow and a standalone manual "Integrate" click on the AppLovin MAX tile. Gated on
        // compilation being finished because AppLovinPluginMigrationHelper only exists once the
        // just-imported MAX editor scripts have actually compiled into an assembly.
        if (EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false) && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, false);
            EditorApplication.delayCall += () =>
            {
                try
                {
                    TryAutoMigrateMaxToUnityPackageManager();
                }
                catch (Exception ex)
                {
                    var inner = ex.InnerException ?? ex;
                    Debug.LogError($"[Finz Wizard] Automatic AppLovin MAX UPM migration failed: {inner.Message}");
                    if (this != null)
                    {
                        EditorUtility.DisplayDialog("Finz Wizard",
                            $"AppLovin MAX was imported, but automatic migration to the Unity Package Manager failed:\n\n{inner.Message}\n\nYou can finish this manually from Window > AppLovin MAX > Integration Manager using the \"Upgrade All Adapters and Migrate to UPM\" button.",
                            "OK");
                    }
                }
            };
        }

        int state = EditorPrefs.GetInt(PREF_AUTO_STATE, 0);
        if (state == 0) return;

        // Suspend tracking if Unity is busy compiling
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        try
        {
            if (state == 1)
            {
                // Transition immediately to state 2 to survive the upcoming Domain Reload safely
                EditorPrefs.SetInt(PREF_AUTO_STATE, 2);
                ExecuteCleanSequence();
            }
            else if (state == 2 && !isExecutingClean)
            {
                // Phase 1 is done, inject templates and start package downloads
                if (UsesAndroidTemplates) EnsureCustomTemplatesExist();
                CheckInstalledTemplates();

                EditorPrefs.SetInt(PREF_AUTO_STATE, 3);
                selectedTab = 1; // Visually switch to the Dependencies step
                EditorPrefs.SetInt(PREF_SELECTED_TAB, selectedTab);
                StartPackageImportAsync();
            }
            else if (state == 3 && !isInstallingPackages && currentlyImportingSDK == null)
            {
                // Phase 2 is completely done, finalize permissions
                EditorPrefs.SetInt(PREF_AUTO_STATE, 4); // Prevents duplicate fires
                EditorApplication.delayCall += () =>
                {
                    if (this == null) return;
                    try
                    {
                        InjectPermissions();
                        DisableMaxVerboseLogging();
                        RequestMaxMigrationIfNeeded(manual: false);
                        EditorPrefs.SetInt(PREF_AUTO_STATE, 0);
                        selectedTab = 3; // Visually switch to SDK tab
                        EditorPrefs.SetInt(PREF_SELECTED_TAB, selectedTab);
                        EditorUtility.DisplayDialog("Finz Wizard Automation", "Master Setup Complete!\n\nAll core packages, templates, and permissions have been successfully injected. You can now proceed to configure your SDKs.", "Awesome");
                    }
                    catch (Exception ex)
                    {
                        AbortAutomation($"Failed while finalizing permissions: {ex.Message}");
                    }
                    finally
                    {
                        Repaint();
                    }
                };
            }
        }
        catch (Exception ex)
        {
            // Without this, a single exception here would repeat on every single frame
            // (EditorApplication.update fires dozens of times a second) since the triggering
            // state would never advance — flooding the Console and leaving automation stuck.
            AbortAutomation($"Unexpected error during automated step {state}: {ex.Message}");
        }
    }

    // Cleanly halts the automated Master Setup flow instead of silently retrying (and
    // re-failing) the same step every frame. Safe to call from any context.
    private void AbortAutomation(string reason)
    {
        Debug.LogError($"[Finz Wizard] Automated setup aborted — {reason}");
        EditorPrefs.SetInt(PREF_AUTO_STATE, 0);
        ReleaseCleanReloadLock();
        cleanQueuePos = -1;
        isExecutingClean = false;
        isInstallingPackages = false;
        currentlyImportingSDK = null;
        if (this != null)
        {
            EditorUtility.DisplayDialog("Finz Wizard Automation", $"Automated setup stopped because of an error:\n\n{reason}\n\nNo further steps will run automatically. Check the Console for details, then retry the affected phase manually from its tab (or use Force Unlock).", "OK");
            Repaint();
        }
    }

    private void InitializeChecklist()
    {
        checklist = new List<SetupStep>
        {
            new SetupStep { title = "Clear Scripting Define Symbols", description = "Removes all 25+ legacy Finz plugin symbols from Player Settings.", isComplete = false },
            new SetupStep { title = "Purge Legacy SDK Folders", description = "Deletes old SDK directories (MAX, AdMob, AppsFlyer) while protecting _AdsData.", isComplete = false },
            new SetupStep { title = "Purge Conflicting Plugins", description = "Removes old Android/iOS manifests, Gradle templates, and native libraries.", isComplete = false },
            new SetupStep { title = "Clean Local .tgz Packages", description = "Deletes downloaded Finz packages from the Packages/Custom/ folder.", isComplete = false },
            new SetupStep { title = "Scrub manifest.json", description = "Removes Scoped Registries, IronSource, Unity Ads, and Multiplayer packages.", isComplete = false },
            new SetupStep { title = "Configure Project Settings", description = "Applies Android API Levels, rendering configs, and custom Gradle Publishing Settings.", isComplete = false }
        };
    }

    private void InitializeTemplates()
    {
        templateChecklist = new List<TemplateItem>
        {
            new TemplateItem { id = "Main Manifest", fileName = "AndroidManifest.xml", isInstalled = false },
            new TemplateItem { id = "Launcher Manifest", fileName = "LauncherManifest.xml", isInstalled = false },
            new TemplateItem { id = "Launcher Gradle", fileName = "launcherTemplate.gradle", isInstalled = false },
            new TemplateItem { id = "Main Gradle", fileName = "mainTemplate.gradle", isInstalled = false },
            new TemplateItem { id = "Base Gradle", fileName = "baseProjectTemplate.gradle", isInstalled = false },
            new TemplateItem { id = "Gradle Properties", fileName = "gradleTemplate.properties", isInstalled = false },
            new TemplateItem { id = "Gradle Settings", fileName = "settingsTemplate.gradle", isInstalled = false }
        };
    }

    private void InitializePackages()
    {
        packageChecklist = new List<PackageItem>
        {
            new PackageItem { id = "com.google.external-dependency-manager", isSelected = true, isMandatory = true, isInstalled = false },
            new PackageItem { id = "com.google.android.appbundle", isSelected = true, isMandatory = true, isInstalled = false },
            new PackageItem { id = "com.google.play.common", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.play.core", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.play.review", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.firebase.app", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.firebase.analytics", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.firebase.remote-config", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.firebase.crashlytics", isSelected = false, isMandatory = false, isInstalled = false },
            new PackageItem { id = "com.google.firebase.messaging", isSelected = false, isMandatory = false, isInstalled = false }
        };

        foreach (var pkg in packageChecklist) ApplyPackageVersions(pkg, FinzGoogleRegistry.LoadCachedVersions(pkg.id));
    }

    // ---- package versions (read from Google's archive page; shared with Finz > Packages Manager) ----

    [NonSerialized] private bool isRefreshingPackageVersions;
    [NonSerialized] private string packageVersionsStatus = "";

    private void ApplyPackageVersions(PackageItem pkg, IEnumerable<string> found)
    {
        var list = found.Where(v => !string.IsNullOrEmpty(v)).Distinct().ToList();
        list.Sort((a, b) => FinzGoogleRegistry.CompareVersions(b, a)); // newest first
        pkg.versions = list;
        pkg.versionsArray = list.ToArray();

        string saved = FinzGoogleRegistry.GetSavedSelection(pkg.id);
        if (!string.IsNullOrEmpty(pkg.selectedVersion) && list.Contains(pkg.selectedVersion)) { /* keep current choice */ }
        else if (!string.IsNullOrEmpty(saved) && list.Contains(saved)) pkg.selectedVersion = saved;
        else pkg.selectedVersion = list.Count > 0 ? list[0] : null;
    }

    // All Firebase modules must use the same version, so choosing it for one chooses it for all.
    private void SetFirebasePackageVersion(string version)
    {
        foreach (var pkg in packageChecklist)
        {
            if (!FinzGoogleRegistry.IsFirebase(pkg.id)) continue;
            if (pkg.versions.Contains(version)) pkg.selectedVersion = version;
            FinzGoogleRegistry.SaveSelection(pkg.id, pkg.selectedVersion);
        }
    }

    private string GetPackageDownloadUrl(PackageItem pkg)
    {
        return FinzGoogleRegistry.UrlFor(pkg.id, pkg.selectedVersion);
    }

    private async void RefreshPackageVersionsAsync()
    {
        if (isRefreshingPackageVersions) return;
        isRefreshingPackageVersions = true;
        packageVersionsStatus = "Reading versions from Google...";
        Repaint();

        try
        {
            using (UnityWebRequest req = UnityWebRequest.Get(FinzGoogleRegistry.ArchiveUrl))
            {
                req.SetRequestHeader("User-Agent", "Mozilla/5.0");
                req.timeout = 60;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if (this == null) return;
                    await Task.Delay(50);
                }
                if (this == null) return;

                if (req.result != UnityWebRequest.Result.Success)
                {
                    packageVersionsStatus = "Could not reach Google's archive page - using saved version lists.";
                    return;
                }

                string html = req.downloadHandler.text;
                int updated = 0;
                foreach (var pkg in packageChecklist)
                {
                    var found = FinzGoogleRegistry.ParseVersions(html, pkg.id);
                    if (found.Count == 0) continue;
                    FinzGoogleRegistry.SaveCachedVersions(pkg.id, found);
                    ApplyPackageVersions(pkg, found);
                    updated++;
                }

                if (updated > 0)
                {
                    SessionState.SetBool(FinzGoogleRegistry.FetchedSessionKey, true);
                    packageVersionsStatus = "Versions loaded from Google.";
                }
                else
                {
                    packageVersionsStatus = "Google's archive page listed no packages - using saved version lists.";
                }
            }
        }
        catch (Exception ex)
        {
            packageVersionsStatus = "Could not read versions: " + ex.Message;
        }
        finally
        {
            isRefreshingPackageVersions = false;
            if (this != null) Repaint();
        }
    }

    private void InitializePermissions()
    {
        permissionChecklist = new List<PermissionItem>
        {
            new PermissionItem { id = "android.permission.INTERNET", isSelected = true, isMandatory = true, isInstalled = false },
            new PermissionItem { id = "android.permission.ACCESS_NETWORK_STATE", isSelected = true, isMandatory = true, isInstalled = false },
            new PermissionItem { id = "com.google.android.gms.permission.AD_ID", isSelected = true, isMandatory = true, isInstalled = false },
            new PermissionItem { id = "android.permission.READ_PHONE_STATE", isSelected = true, isMandatory = true, isInstalled = false },
            new PermissionItem { id = "android.permission.ACCESS_WIFI_STATE", isSelected = true, isMandatory = true, isInstalled = false },
            new PermissionItem { id = "android.permission.VIBRATE", isSelected = false, isMandatory = false, isInstalled = false },
            new PermissionItem { id = "android.permission.POST_NOTIFICATIONS", isSelected = false, isMandatory = false, isInstalled = false }
        };
    }

    private void InitializeAdapters()
    {
        adapterChecklist = new List<AdapterItem>
        {
            NewAdapter("BidMachine", new[] { "bidmachine" }, new[] { "bidmachine" }),
            NewAdapter("Bigo Ads", new[] { "bigoads", "bigo" }, new[] { "bigoads", "bigo" }),
            NewAdapter("DT Exchange", new[] { "fyber", "dtexchange" }, new[] { "dtexchange", "fyber" }),
            NewAdapter("Facebook (Meta Audience Network)", new[] { "facebook", "meta" }, new[] { "facebook", "meta" }),
            NewAdapter("Google Ad Manager", new[] { "googleadmanager", "admanager" }, new[] { "googleadmanager", "admanager" }),
            NewAdapter("Google AdMob", new[] { "google", "admob" }, new[] { "googleadmob", "admob" }),
            NewAdapter("InMobi", new[] { "inmobi" }, new[] { "inmobi" }),
            NewAdapter("Liftoff", new[] { "vungle", "liftoff" }, new[] { "liftoff", "vungle" }),
            NewAdapter("Mintegral", new[] { "mintegral" }, new[] { "mintegral" }),
            NewAdapter("Pangle", new[] { "bytedance", "pangle" }, new[] { "pangle" }),
            NewAdapter("Unity Ads", new[] { "unityads", "unity" }, new[] { "unityads" }),
            NewAdapter("Verve", new[] { "verve", "hybid" }, new[] { "verve" }),
            NewAdapter("Yandex", new[] { "yandex" }, new[] { "yandex" })
        };
    }

    private AdapterItem NewAdapter(string id, string[] nameAliases, string[] displayAliases)
    {
        return new AdapterItem
        {
            id = id,
            nameAliases = nameAliases,
            displayAliases = displayAliases,
            isSelected = EditorPrefs.GetBool(PREF_ADAPTER_PREFIX + id, false)
        };
    }

    private void InitializeSDKs()
    {
        sdkChecklist = new List<SDKItem>
        {
            new SDKItem { 
                id = "AppLovin MAX", 
                source = FinzSdkSources.AppLovin, 
                fileName = "AppLovin.unitypackage", 
                isImported = false,
                isSetupComplete = false,
                sdkKey = EditorPrefs.GetString(PREF_MAX_SDK_KEY, "VTCD1lu3AeRCH0n3OhKA2DfisH431CuWm5lnrcr_GGBXHzbfewrh8UO-mS2nfwIP_2Aqe_qvG_RXy1Cby1I4Vg"),
                privacyPolicyUrl = EditorPrefs.GetString(PREF_MAX_PRIVACY, ""),
                admobAppId = EditorPrefs.GetString(PREF_MAX_ADMOB_ID, ""),
                enableMaxOpenAds = EditorPrefs.GetBool(PREF_MAX_OPENADS, false),
                enableMaxThreeTierInter = EditorPrefs.GetBool(PREF_MAX_THREE_TIER, false)
            },
            new SDKItem { 
                id = "AdMob", 
                source = FinzSdkSources.AdMob, 
                fileName = "GoogleMobileAds.unitypackage", 
                isImported = false, 
                isSetupComplete = false,
                admobAppId = EditorPrefs.GetString(PREF_ADMOB_APP_ID, ""),
                enableAdmobOpenAd = EditorPrefs.GetBool(PREF_ADMOB_OPEN_AD, false)
            },
            new SDKItem { 
                id = "AppsFlyer", 
                url = "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Appsflyer.unitypackage", 
                fileName = "Appsflyer.unitypackage", 
                isImported = false, 
                isSetupComplete = false,
                appsFlyerDevKey = EditorPrefs.GetString(PREF_APPSFLYER_DEV_KEY, ""),
                appsFlyerAppId = EditorPrefs.GetString(PREF_APPSFLYER_APP_ID, "")
            }
        };

        foreach (var sdkItem in sdkChecklist)
        {
            if (sdkItem.source != null) ApplySdkReleases(sdkItem, FinzSdkSources.LoadCached(sdkItem.source));
        }
    }

    // ---- SDK versions from the vendors' own GitHub releases (shared with Finz > SDKs Manager) ----

    [NonSerialized] private bool isRefreshingSdkReleases;

    private void ApplySdkReleases(SDKItem sdk, List<FinzSdkSources.Release> releases)
    {
        string keep = sdk.releases.Count > 0 && sdk.selectedReleaseIndex < sdk.releases.Count ? sdk.releases[sdk.selectedReleaseIndex].version : FinzSdkSources.GetSavedVersion(sdk.source);

        sdk.releases = releases;
        sdk.releaseLabels = releases.Select(r => "v" + r.version).ToArray();
        int index = releases.FindIndex(r => r.version == keep);
        sdk.selectedReleaseIndex = index >= 0 ? index : 0; // newest unless a version was chosen before
    }

    private string ResolveSdkUrl(SDKItem sdk)
    {
        if (sdk.source == null) return sdk.url;
        if (sdk.releases.Count == 0) return null;
        return sdk.releases[Mathf.Clamp(sdk.selectedReleaseIndex, 0, sdk.releases.Count - 1)].url;
    }

    private async void RefreshSdkReleasesAsync()
    {
        if (isRefreshingSdkReleases) return;
        isRefreshingSdkReleases = true;

        try
        {
            bool allLoaded = true;
            foreach (var sdk in sdkChecklist.Where(x => x.source != null).ToList())
            {
                using (UnityWebRequest req = UnityWebRequest.Get(FinzSdkSources.ApiUrl(sdk.source)))
                {
                    req.timeout = 30;
                    FinzSdkSources.ApplyHeaders(req);
                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        if (this == null) return;
                        await Task.Delay(50);
                    }
                    if (this == null) return;

                    List<FinzSdkSources.Release> found = null;
                    if (req.result == UnityWebRequest.Result.Success)
                        found = FinzSdkSources.ParseReleases(req.downloadHandler.text, sdk.source);

                    if (found != null && found.Count > 0)
                    {
                        FinzSdkSources.SaveCached(sdk.source, found);
                        ApplySdkReleases(sdk, found);
                    }
                    else
                    {
                        allLoaded = false;
                        Debug.LogWarning($"[Finz Wizard] Could not read the {sdk.id} releases from GitHub - using the saved version list.");
                    }
                }
            }

            if (allLoaded) SessionState.SetBool(FinzSdkSources.FetchedSessionKey, true);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not read SDK versions: {ex.Message}");
        }
        finally
        {
            isRefreshingSdkReleases = false;
            if (this != null) Repaint();
        }
    }

    private void DrawSdkVersionPopup(SDKItem sdk)
    {
        if (sdk.source == null) return;

        EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean || sdk.releases.Count == 0);
        if (sdk.releases.Count == 0)
        {
            GUILayout.Label("Fetching versions...", EditorStyles.miniLabel, GUILayout.Width(120));
        }
        else
        {
            int picked = EditorGUILayout.Popup(sdk.selectedReleaseIndex, sdk.releaseLabels, GUILayout.Width(110));
            if (picked != sdk.selectedReleaseIndex && picked >= 0 && picked < sdk.releases.Count)
            {
                sdk.selectedReleaseIndex = picked;
                FinzSdkSources.SaveVersion(sdk.source, sdk.releases[picked].version);
            }
        }
        EditorGUI.EndDisabledGroup();
    }

    private void CheckInstalledTemplates()
    {
        if (templateChecklist == null) return;
        foreach (var tmpl in templateChecklist)
        {
            tmpl.isInstalled = File.Exists(Path.Combine(Application.dataPath, "Plugins/Android", tmpl.fileName));
        }
    }

    private void CheckInstalledPackages()
    {
        if (packageChecklist == null) return;
        string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        if (!File.Exists(manifestPath))
        {
            // No manifest means nothing is installed - don't leave stale "installed" ticks behind.
            foreach (var pkg in packageChecklist) { pkg.isInstalled = false; if (pkg.isMandatory) pkg.isSelected = true; }
            return;
        }

        string json;
        try { json = File.ReadAllText(manifestPath); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not read manifest.json to check installed packages: {ex.Message}"); return; }

        foreach (var pkg in packageChecklist)
        {
            // Match the id as a dependency key ("id": ...), not as any quoted string - e.g. the EDM id
            // also appears inside the scopes array of a scoped registry.
            pkg.isInstalled = Regex.IsMatch(json, "\"" + Regex.Escape(pkg.id) + "\"\\s*:");
            if (pkg.isInstalled) pkg.isSelected = false;
            else if (pkg.isMandatory) pkg.isSelected = true;
        }
    }

    private void CheckInstalledPermissions()
    {
        if (permissionChecklist == null) return;
        string androidManifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
        if (!File.Exists(androidManifestPath))
        {
            foreach (var perm in permissionChecklist) { perm.isInstalled = false; if (perm.isMandatory) perm.isSelected = true; }
            return;
        }

        string xml;
        try { xml = File.ReadAllText(androidManifestPath); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not read AndroidManifest.xml to check installed permissions: {ex.Message}"); return; }

        foreach (var perm in permissionChecklist)
        {
            perm.isInstalled = xml.Contains($"\"{perm.id}\"");
            if (perm.isInstalled) perm.isSelected = false;
            else if (perm.isMandatory) perm.isSelected = true;
        }
    }

    private void CheckInstalledSDKs()
    {
        if (sdkChecklist == null) return;

        string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        string manifestJson = "";
        try { if (File.Exists(manifestPath)) manifestJson = File.ReadAllText(manifestPath); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not read manifest.json to check installed SDKs: {ex.Message}"); }

        foreach (var sdk in sdkChecklist)
        {
            if (sdk.id == "AppLovin MAX")
            {
                // MAX counts as integrated only when its scripts are in Assets/MaxSdk (unitypackage import) or the package is in
                // manifest.json (after the UPM migration). A leftover Assets/MaxSdk folder alone (e.g. just the settings asset) does not.
                bool maxInAssets = Directory.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "MaxSdk/Scripts")));
                bool maxInUpm = manifestJson.Contains("\"com.applovin.mediation.ads\"") || manifestJson.Contains("\"com.applovin.max\"");
                sdk.isImported = maxInAssets || maxInUpm;
                sdk.isSetupComplete = sdk.isImported && EditorPrefs.GetBool(ProjectScopedKey(PREF_MAX_SETUP), false);
                sdk.isMigratedToUpm = IsMaxMigratedToUnityPackageManager();
            }
            else if (sdk.id == "AdMob")
            {
                sdk.isImported = Directory.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "GoogleMobileAds")));
                sdk.isSetupComplete = sdk.isImported && EditorPrefs.GetBool(ProjectScopedKey(PREF_ADMOB_SETUP), false);
            }
            else if (sdk.id == "AppsFlyer")
            {
                sdk.isImported = Directory.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "AppsFlyer")));
                sdk.isSetupComplete = sdk.isImported && EditorPrefs.GetBool(ProjectScopedKey(PREF_APPSFLYER_SETUP), false);
            }
        }

        CheckInstalledAdapters(manifestJson);
    }

    // An adapter counts as installed when both its Android and iOS UPM packages are in manifest.json.
    private void CheckInstalledAdapters(string manifestJson = null)
    {
        if (adapterChecklist == null) return;

        if (manifestJson == null)
        {
            string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
            try { manifestJson = File.Exists(manifestPath) ? File.ReadAllText(manifestPath) : ""; }
            catch { manifestJson = ""; }
        }

        foreach (var adapter in adapterChecklist)
        {
            adapter.isInstalled = adapter.nameAliases.Any(alias =>
                manifestJson.Contains($"\"com.applovin.mediation.adapters.{alias}.android\"") &&
                manifestJson.Contains($"\"com.applovin.mediation.adapters.{alias}.ios\""));
            if (adapter.isInstalled) adapter.isSelected = false;
        }
    }

    // =====================================================================================
    // WIZARD UI — one step at a time, with a stepper, per-step progress bars and Back/Next.
    // (All setup logic lives in the methods further down; this section is presentation only.)
    // =====================================================================================

    private static readonly Color AccentColor = new Color(0.25f, 0.55f, 1f);
    private static readonly Color DoneColor = new Color(0.3f, 0.8f, 0.4f);
    private static readonly Color WarnColor = new Color(1f, 0.7f, 0.2f);
    private static readonly Color ErrorColor = new Color(0.9f, 0.3f, 0.3f);
    private static readonly Color MutedColor = new Color(0.62f, 0.62f, 0.62f);
    private static readonly Color TrackColor = new Color(0.5f, 0.5f, 0.5f, 0.25f);
    private static readonly Color CardColor = new Color(0.5f, 0.5f, 0.5f, 0.08f);
    private static readonly Color BorderColor = new Color(0.5f, 0.5f, 0.5f, 0.3f);

    private const int StepCount = 4;
    private readonly string[] stepTitles = { "Clean Slate", "Dependencies", "Permissions", "SDKs" };

    [NonSerialized] private GUIStyle titleStyle, mutedWrapStyle, barLabelStyle, circleStyle, stepLabelStyle, cardStyle, iconStyle, bigButtonStyle;

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 };
        mutedWrapStyle = new GUIStyle(EditorStyles.label) { wordWrap = true };
        mutedWrapStyle.normal.textColor = MutedColor;
        barLabelStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
        barLabelStyle.normal.textColor = Color.white;
        circleStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
        circleStyle.normal.textColor = Color.white;
        stepLabelStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.UpperCenter, fontSize = 11 };
        cardStyle = new GUIStyle { padding = new RectOffset(14, 14, 12, 12), margin = new RectOffset(0, 0, 0, 10) };
        iconStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
        bigButtonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 13 };
    }

    private void OnInspectorUpdate()
    {
        // Keeps pulsing icons / indeterminate bars moving while something is running.
        if (IsAnythingRunning()) Repaint();
    }

    private bool IsAutoRunning() { return EditorPrefs.GetInt(PREF_AUTO_STATE, 0) != 0; }

    private bool IsAnythingRunning()
    {
        return isExecutingClean || isInstallingPackages || currentlyImportingSDK != null || IsAutoRunning() || EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false) || adapterInstalling;
    }

    // ---------- progress model ----------

    private bool IsStepBusy(int step)
    {
        switch (step)
        {
            case 0: return isExecutingClean;
            case 1: return isInstallingPackages && currentlyImportingSDK == null;
            case 3: return currentlyImportingSDK != null || EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false) || adapterInstalling;
            default: return false;
        }
    }

    // The custom templates are Android-only, so they are ignored (not drawn, not counted, not generated) on iOS.
    private static bool UsesAndroidTemplates { get { return EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS; } }

    private float GetStepProgress(int step)
    {
        switch (step)
        {
            case 0:
                if (checklist == null || checklist.Count == 0) return 0f;
                return checklist.Count(s => s.isComplete) / (float)checklist.Count;

            case 1:
            {
                if (packageChecklist == null || templateChecklist == null) return 0f;
                int templateCount = UsesAndroidTemplates ? templateChecklist.Count : 0;
                int total = packageChecklist.Count(p => p.isMandatory || p.isInstalled) + templateCount;
                if (total == 0) return 1f;
                int done = packageChecklist.Count(p => (p.isMandatory || p.isInstalled) && p.isInstalled) + (UsesAndroidTemplates ? templateChecklist.Count(t => t.isInstalled) : 0);
                float ratio = done / (float)total;
                if (isInstallingPackages && currentlyImportingSDK == null && pkgBatchTotal > 0)
                {
                    float batch = Mathf.Clamp01((pkgBatchDone + Mathf.Clamp01(downloadProgress)) / pkgBatchTotal);
                    ratio = ratio + (1f - ratio) * batch;
                }
                return Mathf.Clamp01(ratio);
            }

            case 2:
            {
                if (!UsesAndroidTemplates) return 1f; // Android manifest permissions don't apply to iOS
                if (permissionChecklist == null || permissionChecklist.Count == 0) return 0f;
                int mandatory = permissionChecklist.Count(p => p.isMandatory);
                if (mandatory == 0) return permissionChecklist.Any(p => p.isInstalled) ? 1f : 0f;
                return permissionChecklist.Count(p => p.isMandatory && p.isInstalled) / (float)mandatory;
            }

            case 3:
                if (sdkChecklist == null || sdkChecklist.Count == 0) return 0f;
                return sdkChecklist.Count(s => IsSdkConfigured(s)) / (float)sdkChecklist.Count;
        }
        return 0f;
    }

    private bool IsStepComplete(int step) { return GetStepProgress(step) >= 0.999f; }

    private float GetOverallProgress()
    {
        float sum = 0f;
        for (int i = 0; i < StepCount; i++) sum += GetStepProgress(i);
        return sum / StepCount;
    }

    private string GetAutoRunActivity(out float progress)
    {
        switch (EditorPrefs.GetInt(PREF_AUTO_STATE, 0))
        {
            case 1:
                progress = 0.3f * GetStepProgress(0);
                return "Phase 1/3 — Cleaning the project";
            case 2:
                progress = 0.3f;
                return "Phase 2/3 — Generating Android templates";
            case 3:
                progress = 0.3f + 0.6f * Mathf.Clamp01(pkgBatchTotal > 0 ? (pkgBatchDone + downloadProgress) / pkgBatchTotal : 0f);
                return pkgBatchTotal > 0 ? $"Phase 2/3 — Downloading dependencies ({Mathf.Min(pkgBatchDone + 1, pkgBatchTotal)}/{pkgBatchTotal})" : "Phase 2/3 — Installing dependencies";
            default:
                progress = 0.95f;
                return "Phase 3/3 — Injecting permissions";
        }
    }

    // ---------- drawing primitives ----------

    private static void DrawBorder(Rect r)
    {
        EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), BorderColor);
        EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), BorderColor);
        EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), BorderColor);
        EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), BorderColor);
    }

    private void BeginCard(string heading = null, string hint = null)
    {
        Rect r = EditorGUILayout.BeginVertical(cardStyle);
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(r, CardColor);
            DrawBorder(r);
        }
        if (!string.IsNullOrEmpty(heading))
        {
            GUILayout.Label(heading, EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(hint)) GUILayout.Label(hint, mutedWrapStyle);
            GUILayout.Space(6);
        }
    }

    private void EndCard() { EditorGUILayout.EndVertical(); }

    private void DrawProgressBar(float value, string label, Color fill, bool indeterminate = false, float height = 20f)
    {
        Rect r = GUILayoutUtility.GetRect(10, height, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(r, TrackColor);
            if (indeterminate)
            {
                float w = r.width * 0.3f;
                float t = (float)((EditorApplication.timeSinceStartup * 0.8) % 1.0);
                float x = Mathf.Lerp(-w, r.width, t);
                float left = Mathf.Max(x, 0f);
                float right = Mathf.Min(x + w, r.width);
                if (right > left) EditorGUI.DrawRect(new Rect(r.x + left, r.y, right - left, r.height), fill);
            }
            else
            {
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
            }
        }
        GUI.Label(r, label, barLabelStyle);
    }

    private static string PulseIcon() { return "●"; }

    private static Color PulseColor(Color c)
    {
        float a = 0.45f + 0.55f * Mathf.PingPong((float)EditorApplication.timeSinceStartup * 1.6f, 1f);
        return new Color(c.r, c.g, c.b, a);
    }

    private void DrawStatusRow(string icon, Color iconColor, string title, string detail = null, string tag = null, Color? tagColor = null)
    {
        EditorGUILayout.BeginHorizontal();
        Color prev = GUI.contentColor;
        GUI.contentColor = iconColor;
        GUILayout.Label(icon, iconStyle, GUILayout.Width(24));
        GUI.contentColor = prev;

        EditorGUILayout.BeginVertical();
        GUILayout.Label(title, EditorStyles.label);
        if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();

        GUILayout.FlexibleSpace();
        if (!string.IsNullOrEmpty(tag))
        {
            GUI.contentColor = tagColor ?? MutedColor;
            GUILayout.Label(tag, EditorStyles.miniBoldLabel);
            GUI.contentColor = prev;
        }
        EditorGUILayout.EndHorizontal();
        DrawSeparator();
    }

    // The current step registers its main action here; it is drawn in the pinned footer so it is
    // always visible, no matter how far the step's content is scrolled.
    [NonSerialized] private string footerActionLabel;
    [NonSerialized] private bool footerActionEnabled;
    [NonSerialized] private Action footerAction;

    private void SetFooterAction(string label, bool enabled, Action action)
    {
        footerActionLabel = label;
        footerActionEnabled = enabled;
        footerAction = action;
    }

    // ---------- window chrome ----------

    private void OnGUI()
    {
        EnsureStyles();
        bool autoRunning = IsAutoRunning();
        footerActionLabel = null;
        footerAction = null;

        DrawToolbar();

        GUILayout.Space(8);
        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(20, 20, 0, 0) });
        DrawHeader();
        if (autoRunning) DrawAutoRunBanner();
        EditorGUI.BeginDisabledGroup(autoRunning);
        DrawStepper();
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndVertical();

        GUILayout.Space(4);

        EditorGUI.BeginDisabledGroup(autoRunning);
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(20, 20, 6, 16) });

        switch (selectedTab)
        {
            case 0: DrawStepClean(); break;
            case 1: DrawStepDependencies(); break;
            case 2: DrawStepPermissions(); break;
            case 3: DrawStepSDKs(); break;
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.EndScrollView();

        DrawFooter();
        EditorGUI.EndDisabledGroup();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz Wizard", EditorStyles.toolbarButton, GUILayout.Width(90));

        GUI.backgroundColor = new Color(0.2f, 0.8f, 0.3f);
        EditorGUI.BeginDisabledGroup(IsAutoRunning());
        if (GUILayout.Button("▶ Run Full Automated Setup", EditorStyles.toolbarButton, GUILayout.Width(180)))
        {
            if (EditorUtility.DisplayDialog("Run Master Setup", "This will automatically execute Steps 1 through 3 sequentially.\n\nIt will clean the project (everything it removes is first copied to the FinzBackup folder next to Assets), generate Android templates, download dependencies, and inject permissions.\n\nAre you sure you want to run the full setup?", "Yes, Run Setup", "Cancel"))
            {
                selectedTab = 0;
                EditorPrefs.SetInt(PREF_SELECTED_TAB, 0);
                EditorPrefs.SetInt(PREF_AUTO_STATE, 1);
            }
        }
        EditorGUI.EndDisabledGroup();
        GUI.backgroundColor = Color.white;

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("Force Unlock", EditorStyles.toolbarButton, GUILayout.Width(90)))
        {
            ReleaseCleanReloadLock();
            cleanQueuePos = -1;
            CancelAdapterInstall();
            isExecutingClean = false;
            isInstallingPackages = false;
            currentlyImportingSDK = null;
            EditorPrefs.SetInt(PREF_AUTO_STATE, 0);
            Repaint();
        }

        if (GUILayout.Button("Reset Data", EditorStyles.toolbarButton, GUILayout.Width(80)))
        {
            EditorPrefs.DeleteKey(ProjectScopedKey(PREF_CLEAN_DONE));
            EditorPrefs.DeleteKey(ProjectScopedKey(PREF_MAX_SETUP));
            EditorPrefs.DeleteKey(ProjectScopedKey(PREF_ADMOB_SETUP));
            EditorPrefs.DeleteKey(ProjectScopedKey(PREF_APPSFLYER_SETUP));
            EditorPrefs.DeleteKey(PREF_PENDING_IMPORT);
            EditorPrefs.DeleteKey(PREF_AUTO_STATE);

            EditorPrefs.DeleteKey(PREF_MAX_SDK_KEY);
            EditorPrefs.DeleteKey(PREF_MAX_PRIVACY);
            EditorPrefs.DeleteKey(PREF_MAX_ADMOB_ID);
            EditorPrefs.DeleteKey(PREF_MAX_OPENADS);
            EditorPrefs.DeleteKey(PREF_MAX_THREE_TIER);
            EditorPrefs.DeleteKey(PREF_ADMOB_APP_ID);
            EditorPrefs.DeleteKey(PREF_ADMOB_OPEN_AD);
            EditorPrefs.DeleteKey(PREF_APPSFLYER_DEV_KEY);
            EditorPrefs.DeleteKey(PREF_APPSFLYER_APP_ID);

            ReleaseCleanReloadLock();
            cleanQueuePos = -1;
            cleanFailedIndex = -1;
            cleanError = "";
            InitializeChecklist();
            InitializeTemplates();
            InitializePackages();
            InitializePermissions();
            InitializeSDKs();
            if (adapterChecklist != null) foreach (var ad in adapterChecklist) EditorPrefs.DeleteKey(PREF_ADAPTER_PREFIX + ad.id);
            CancelAdapterInstall();
            InitializeAdapters();
            CheckInstalledPackages();
            CheckInstalledPermissions();
            CheckInstalledSDKs();
            CheckInstalledTemplates();
            isExecutingClean = false;
            isInstallingPackages = false;
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawHeader()
    {
        BeginCard();
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.BeginVertical();
        GUILayout.Label("Finz Setup", titleStyle);
        GUILayout.Label($"Step {selectedTab + 1} of {StepCount} — {stepTitles[selectedTab]}", mutedWrapStyle);
        EditorGUILayout.EndVertical();
        GUILayout.FlexibleSpace();
        float overall = GetOverallProgress();
        GUILayout.Label($"{Mathf.RoundToInt(overall * 100f)}%", titleStyle);
        EditorGUILayout.EndHorizontal();
        GUILayout.Space(6);
        DrawProgressBar(overall, "Overall setup progress", overall >= 0.999f ? DoneColor : AccentColor, false, 16f);
        EndCard();
    }

    private void DrawAutoRunBanner()
    {
        float progress;
        string activity = GetAutoRunActivity(out progress);

        BeginCard("Automated setup in progress", "Please keep this window open. Steps advance on their own — no clicks needed.");
        DrawProgressBar(progress, $"{activity}  ({Mathf.RoundToInt(progress * 100f)}%)", AccentColor, progress <= 0.001f, 22f);
        EndCard();
    }

    private void DrawStepper()
    {
        Rect area = GUILayoutUtility.GetRect(10, 68, GUILayout.ExpandWidth(true));
        const float margin = 50f;
        const float radius = 16f;
        float colW = (area.width - margin * 2f) / StepCount;
        bool repaint = Event.current.type == EventType.Repaint;

        for (int i = 0; i < StepCount; i++)
        {
            float cx = area.x + margin + colW * (i + 0.5f);
            float cy = area.y + 22f;
            bool done = IsStepComplete(i);
            bool current = i == selectedTab;
            bool busy = IsStepBusy(i);

            if (repaint && i < StepCount - 1)
            {
                EditorGUI.DrawRect(new Rect(cx + radius + 4f, cy - 1.5f, colW - radius * 2f - 8f, 3f), done ? DoneColor : TrackColor);
            }

            Color fill = done ? DoneColor : (current ? AccentColor : new Color(0.45f, 0.45f, 0.45f, 1f));
            if (busy) fill = PulseColor(AccentColor);

            if (repaint)
            {
                if (current)
                {
                    Handles.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.25f);
                    Handles.DrawSolidDisc(new Vector3(cx, cy, 0f), Vector3.forward, radius + 5f);
                }
                Handles.color = fill;
                Handles.DrawSolidDisc(new Vector3(cx, cy, 0f), Vector3.forward, radius);
                Handles.color = Color.white;
            }

            GUI.Label(new Rect(cx - radius, cy - radius, radius * 2f, radius * 2f), done ? "✔" : (i + 1).ToString(), circleStyle);

            Color prev = GUI.contentColor;
            GUI.contentColor = current ? Color.white : MutedColor;
            GUI.Label(new Rect(cx - colW * 0.5f, cy + radius + 6f, colW, 20f), stepTitles[i], stepLabelStyle);
            GUI.contentColor = prev;

            Rect hit = new Rect(cx - colW * 0.5f, area.y, colW, area.height);
            EditorGUIUtility.AddCursorRect(hit, MouseCursor.Link);
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none)) GoToStep(i);
        }
    }

    private void GoToStep(int step)
    {
        selectedTab = Mathf.Clamp(step, 0, StepCount - 1);
        EditorPrefs.SetInt(PREF_SELECTED_TAB, selectedTab);
        GUI.FocusControl(null);
        scrollPos = Vector2.zero;
    }

    private void DrawFooter()
    {
        Rect line = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(line, BorderColor);

        GUILayout.Space(6);
        GUIStyle centered = new GUIStyle(mutedWrapStyle) { alignment = TextAnchor.MiddleCenter };
        GUILayout.Label(IsStepComplete(selectedTab) ? "✔ This step is complete" : "This step still needs to be run", centered);

        EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(20, 20, 4, 12) });

        EditorGUI.BeginDisabledGroup(selectedTab == 0);
        if (GUILayout.Button("◀  Back", GUILayout.Width(110), GUILayout.Height(34))) GoToStep(selectedTab - 1);
        EditorGUI.EndDisabledGroup();

        GUILayout.FlexibleSpace();

        if (!string.IsNullOrEmpty(footerActionLabel))
        {
            EditorGUI.BeginDisabledGroup(!footerActionEnabled);
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = AccentColor;
            if (GUILayout.Button(footerActionLabel, bigButtonStyle, GUILayout.Width(340), GUILayout.Height(34)) && footerAction != null)
            {
                footerAction();
            }
            GUI.backgroundColor = prevBg;
            EditorGUI.EndDisabledGroup();
        }

        GUILayout.FlexibleSpace();

        bool last = selectedTab == StepCount - 1;
        Color prev = GUI.backgroundColor;
        if (IsStepComplete(selectedTab)) GUI.backgroundColor = DoneColor;
        if (GUILayout.Button(last ? "Finish  ✔" : "Next  ▶", GUILayout.Width(110), GUILayout.Height(34)))
        {
            if (!last) GoToStep(selectedTab + 1);
            else ShowFinishSummary();
        }
        GUI.backgroundColor = prev;

        EditorGUILayout.EndHorizontal();
    }

    private void ShowFinishSummary()
    {
        var pending = new List<string>();
        for (int i = 0; i < StepCount; i++) if (!IsStepComplete(i)) pending.Add($"Step {i + 1} — {stepTitles[i]}");

        if (pending.Count == 0) EditorUtility.DisplayDialog("Finz Setup", "All steps are complete. You're ready to go!", "Great");
        else EditorUtility.DisplayDialog("Finz Setup", "Some steps are not finished yet:\n\n• " + string.Join("\n• ", pending), "OK");
    }

    private void DrawStepHeader(int step, string description)
    {
        GUILayout.Label($"Step {step + 1} · {stepTitles[step]}", titleStyle);
        GUILayout.Label(description, mutedWrapStyle);
        GUILayout.Space(10);
    }

    // ---------- step 1: clean slate ----------

    private void DrawStepClean()
    {
        DrawStepHeader(0, "Purges legacy mediation files and prepares a clean environment.");

        int total = checklist.Count;
        int done = checklist.Count(s => s.isComplete);
        string barLabel = isExecutingClean ? $"Cleaning… {done}/{total}" : (done == total ? "Complete" : "Ready to run");

        BeginCard();
        DrawProgressBar(GetStepProgress(0), barLabel, done == total && !isExecutingClean ? DoneColor : AccentColor, false, 20f);
        EndCard();

        int runningIndex = isExecutingClean ? checklist.FindIndex(s => !s.isComplete) : -1;

        BeginCard("What this step does");
        for (int i = 0; i < checklist.Count; i++)
        {
            var step = checklist[i];
            if (step.isComplete) DrawStatusRow("✔", DoneColor, step.title, step.description, "Done", DoneColor);
            else if (i == cleanFailedIndex) DrawStatusRow("✖", ErrorColor, step.title, step.description, "Failed", ErrorColor);
            else if (i == runningIndex) DrawStatusRow(PulseIcon(), PulseColor(AccentColor), step.title, step.description, "Running…", AccentColor);
            else DrawStatusRow("○", MutedColor, step.title, step.description, "Waiting", MutedColor);
        }
        EndCard();

        if (!string.IsNullOrEmpty(cleanError)) EditorGUILayout.HelpBox(cleanError, MessageType.Error);

        string label = isExecutingClean ? "Cleaning…" : (done == total ? "Run Clean Slate Again" : "Run Clean Slate");
        SetFooterAction(label, !isExecutingClean && !isInstallingPackages, () =>
        {
            // PREF_AUTO_STATE is persisted in EditorPrefs and survives domain reloads, but
            // isExecutingClean/isInstallingPackages reset to false on every reload. If a prior
            // "Run Full Automated Setup" run was ever left mid-flight (e.g. a domain reload
            // landed between phases), the state machine can still be sitting at state 2/3 even
            // though the window looks idle. Left alone, MasterStateMachineUpdate would fire
            // EnsureCustomTemplatesExist() moments after this manual purge and silently
            // regenerate AndroidManifest.xml/the gradle templates this button is meant to
            // delete. A standalone manual clean must cancel any such leftover automation first.
            EditorPrefs.SetInt(PREF_AUTO_STATE, 0);
            ExecuteCleanSequence();
        });
    }

    // ---------- step 2: dependencies ----------

    private void DrawStepDependencies()
    {
        DrawStepHeader(1, "Select the packages to import. Core dependencies are locked. Android templates are generated automatically.");

        bool downloading = isInstallingPackages && currentlyImportingSDK == null;
        BeginCard();
        if (downloading && pkgBatchTotal > 0)
        {
            int shown = Mathf.Min(pkgBatchDone + 1, pkgBatchTotal);
            float batch = Mathf.Clamp01((pkgBatchDone + Mathf.Clamp01(downloadProgress)) / pkgBatchTotal);
            DrawProgressBar(batch, $"Downloading {currentDownloadId}  ({shown}/{pkgBatchTotal} · {Mathf.RoundToInt(batch * 100f)}%)", AccentColor, false, 22f);
        }
        else if (downloading)
        {
            DrawProgressBar(0f, "Working…", AccentColor, true, 22f);
        }
        else
        {
            float p = GetStepProgress(1);
            DrawProgressBar(p, p >= 0.999f ? "All dependencies ready" : $"{Mathf.RoundToInt(p * 100f)}% of required dependencies ready", p >= 0.999f ? DoneColor : AccentColor, false, 22f);
        }
        EndCard();

        bool requiresFirebaseApp = packageChecklist.Any(p => (p.id == "com.google.firebase.analytics" || p.id == "com.google.firebase.remote-config" || p.id == "com.google.firebase.crashlytics") && (p.isSelected || p.isInstalled));

        BeginCard("Packages");
        foreach (var pkg in packageChecklist)
        {
            if (pkg.id == "com.google.firebase.app")
            {
                if (requiresFirebaseApp) { pkg.isSelected = true; pkg.isMandatory = true; } else pkg.isMandatory = false;
            }

            EditorGUILayout.BeginHorizontal();
            bool activeDownload = downloading && currentDownloadId == pkg.id;
            Color prev = GUI.contentColor;

            if (pkg.isInstalled)
            {
                GUI.contentColor = DoneColor;
                GUILayout.Label("✔", iconStyle, GUILayout.Width(24));
                GUI.contentColor = prev;
                GUILayout.Label(pkg.id, EditorStyles.label);
                GUILayout.FlexibleSpace();
                GUI.contentColor = DoneColor;
                GUILayout.Label("Installed", EditorStyles.miniBoldLabel);
                GUI.contentColor = prev;
            }
            else
            {
                EditorGUI.BeginDisabledGroup(pkg.isMandatory || isInstallingPackages);
                pkg.isSelected = EditorGUILayout.Toggle(pkg.isSelected, GUILayout.Width(24));
                EditorGUI.EndDisabledGroup();
                GUILayout.Label(pkg.id, EditorStyles.label);
                GUILayout.FlexibleSpace();

                EditorGUI.BeginDisabledGroup(isInstallingPackages || pkg.versionsArray.Length == 0);
                int versionIndex = Mathf.Max(0, Array.IndexOf(pkg.versionsArray, pkg.selectedVersion));
                int pickedIndex = EditorGUILayout.Popup(versionIndex, pkg.versionsArray, GUILayout.Width(110));
                if (pickedIndex != versionIndex && pickedIndex >= 0 && pickedIndex < pkg.versionsArray.Length)
                {
                    string picked = pkg.versionsArray[pickedIndex];
                    if (FinzGoogleRegistry.IsFirebase(pkg.id)) SetFirebasePackageVersion(picked);
                    else
                    {
                        pkg.selectedVersion = picked;
                        FinzGoogleRegistry.SaveSelection(pkg.id, picked);
                    }
                }
                EditorGUI.EndDisabledGroup();

                if (activeDownload)
                {
                    GUI.contentColor = AccentColor;
                    GUILayout.Label("Downloading…", EditorStyles.miniBoldLabel);
                }
                else if (pkg.isMandatory)
                {
                    GUI.contentColor = MutedColor;
                    GUILayout.Label("Mandatory", EditorStyles.miniBoldLabel);
                }
                GUI.contentColor = prev;
            }
            EditorGUILayout.EndHorizontal();
            DrawSeparator();
        }

        GUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(string.IsNullOrEmpty(packageVersionsStatus) ? "Packages are downloaded from Google's official registry. Pick a version for each (Firebase packages share one version)." : packageVersionsStatus, EditorStyles.miniLabel);
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(isRefreshingPackageVersions || isInstallingPackages);
        if (GUILayout.Button("Refresh Versions", GUILayout.Width(120))) RefreshPackageVersionsAsync();
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();

        int pendingCount = packageChecklist.Count(p => p.isSelected && !p.isInstalled);
        bool canImport = !isExecutingClean && !isInstallingPackages && pendingCount > 0;
        string importLabel = downloading ? "Downloading Packages…" : (pendingCount > 0 ? $"Import {pendingCount} Selected Package{(pendingCount == 1 ? "" : "s")}" : "Nothing to Import");

        GUILayout.Space(8);
        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(!canImport);
        Color importPrevBg = GUI.backgroundColor;
        GUI.backgroundColor = AccentColor;
        if (GUILayout.Button(importLabel, bigButtonStyle, GUILayout.Width(340), GUILayout.Height(34)))
        {
            StartPackageImportAsync();
        }
        GUI.backgroundColor = importPrevBg;
        EditorGUI.EndDisabledGroup();
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        EndCard();

        if (UsesAndroidTemplates)
        {
            BeginCard("Android custom templates");
            foreach (var tmpl in templateChecklist)
            {
                if (tmpl.isInstalled) DrawStatusRow("✔", DoneColor, tmpl.fileName, null, "Generated", DoneColor);
                else DrawStatusRow("✖", ErrorColor, tmpl.fileName, null, "Missing", ErrorColor);
            }
            GUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Force Generate / Refresh Templates", GUILayout.Width(280), GUILayout.Height(26)))
            {
                EnsureCustomTemplatesExist();
                CheckInstalledTemplates();
                Repaint();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EndCard();
        }

        SetFooterAction(importLabel, canImport, StartPackageImportAsync);
    }

    // ---------- step 3: permissions ----------

    private void DrawStepPermissions()
    {
        if (!UsesAndroidTemplates)
        {
            DrawStepHeader(2, "Android runtime permissions are not used on iOS.");
            EditorGUILayout.HelpBox("This step only applies to Android (AndroidManifest.xml). Nothing to do on iOS.", MessageType.Info);
            SetFooterAction("Not needed on iOS", false, InjectPermissions);
            return;
        }

        DrawStepHeader(2, "Injects mandatory and optional runtime permissions directly into AndroidManifest.xml.");

        float p = GetStepProgress(2);
        BeginCard();
        DrawProgressBar(p, p >= 0.999f ? "All mandatory permissions injected" : $"{Mathf.RoundToInt(p * 100f)}% of mandatory permissions injected", p >= 0.999f ? DoneColor : AccentColor, false, 22f);
        EndCard();

        BeginCard("Permissions");
        foreach (var perm in permissionChecklist)
        {
            EditorGUILayout.BeginHorizontal();
            Color prev = GUI.contentColor;

            if (perm.isInstalled)
            {
                GUI.contentColor = DoneColor;
                GUILayout.Label("✔", iconStyle, GUILayout.Width(24));
                GUI.contentColor = prev;
                GUILayout.Label(perm.id, EditorStyles.label);
                GUILayout.FlexibleSpace();
                GUI.contentColor = DoneColor;
                GUILayout.Label("Injected", EditorStyles.miniBoldLabel);
                GUI.contentColor = prev;
            }
            else
            {
                EditorGUI.BeginDisabledGroup(perm.isMandatory);
                perm.isSelected = EditorGUILayout.Toggle(perm.isSelected, GUILayout.Width(24));
                EditorGUI.EndDisabledGroup();
                GUILayout.Label(perm.id, EditorStyles.label);
                GUILayout.FlexibleSpace();
                if (perm.isMandatory)
                {
                    GUI.contentColor = MutedColor;
                    GUILayout.Label("Mandatory", EditorStyles.miniBoldLabel);
                    GUI.contentColor = prev;
                }
            }
            EditorGUILayout.EndHorizontal();
            DrawSeparator();
        }
        EndCard();

        if (!File.Exists(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml")))
        {
            EditorGUILayout.HelpBox("AndroidManifest.xml doesn't exist yet. Finish Step 2 (templates) first, then inject permissions.", MessageType.Warning);
        }

        int pendingCount = permissionChecklist.Count(x => x.isSelected && !x.isInstalled);
        string label = pendingCount > 0 ? $"Inject {pendingCount} Selected Permission{(pendingCount == 1 ? "" : "s")}" : "Nothing to Inject";
        SetFooterAction(label, !isExecutingClean && !isInstallingPackages && pendingCount > 0, InjectPermissions);
    }

    // ---------- step 4: SDKs ----------

    private void DrawStepSDKs()
    {
        DrawStepHeader(3, "Downloads each SDK, removes duplicate resolvers after import, and applies the required settings.");

        BeginCard();
        if (currentlyImportingSDK != null)
        {
            if (downloadProgress < 1f)
                DrawProgressBar(downloadProgress, $"Downloading {currentlyImportingSDK.id}  ({Mathf.RoundToInt(downloadProgress * 100f)}%)", AccentColor, false, 22f);
            else
                DrawProgressBar(0f, $"Importing {currentlyImportingSDK.id} and compiling scripts…", AccentColor, true, 22f);
        }
        else if (adapterInstalling && adapterQueue != null && adapterQueue.Count > 0)
        {
            int doneCount = adapterQueue.Count(a => a.state >= 2);
            DrawProgressBar((float)doneCount / adapterQueue.Count, $"{adapterStatusText}  ({doneCount}/{adapterQueue.Count})", AccentColor, adapterPluginData == null, 22f);
        }
        else if (EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false))
        {
            DrawProgressBar(0f, "Migrating AppLovin MAX to the Unity Package Manager…", AccentColor, true, 22f);
        }
        else
        {
            float p = GetStepProgress(3);
            int done = sdkChecklist.Count(s => IsSdkConfigured(s));
            DrawProgressBar(p, $"{done}/{sdkChecklist.Count} SDKs set up", p >= 0.999f ? DoneColor : AccentColor, false, 22f);
        }
        EndCard();

        foreach (var sdk in sdkChecklist)
        {
            BeginCard();
            EditorGUILayout.BeginHorizontal();

            GUILayout.Label(sdk.id, EditorStyles.boldLabel, GUILayout.Width(140));
            Color prev = GUI.contentColor;
            if (currentlyImportingSDK == sdk)
            {
                GUI.contentColor = PulseColor(AccentColor);
                GUILayout.Label("● Installing…", EditorStyles.miniBoldLabel);
            }
            else if (IsSdkConfigured(sdk))
            {
                GUI.contentColor = DoneColor;
                GUILayout.Label("✔ Setup Complete", EditorStyles.miniBoldLabel);
            }
            else if (sdk.isImported)
            {
                GUI.contentColor = WarnColor;
                string pending = GetSdkSetupProblem(sdk);
                GUILayout.Label(pending == null ? "⚠ Pending Setup" : "⚠ Pending Setup — " + pending, EditorStyles.miniBoldLabel);
            }
            else
            {
                GUI.contentColor = MutedColor;
                GUILayout.Label("Not installed", EditorStyles.miniBoldLabel);
            }
            GUI.contentColor = prev;

            GUILayout.FlexibleSpace();
            DrawSdkVersionPopup(sdk);
            EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean);
            string integrateBtnText = currentlyImportingSDK == sdk ? "Wait..." : (sdk.isImported ? "Re-integrate" : "Integrate");
            if (GUILayout.Button(integrateBtnText, GUILayout.Width(120), GUILayout.Height(24)))
            {
                StartSDKIntegrationAsync(sdk);
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();

            if (sdk.isImported && sdk.id == "AppLovin MAX") DrawMaxSetup(sdk);
            else if (sdk.isImported && sdk.id == "AdMob") DrawAdMobSetup(sdk);
            else if (sdk.isImported && sdk.id == "AppsFlyer") DrawAppsFlyerSetup(sdk);

            EndCard();
        }
    }

    private void DrawMaxSetup(SDKItem sdk)
    {
        GUILayout.Space(8);

        if (!sdk.isMigratedToUpm)
        {
            EditorGUILayout.HelpBox("AppLovin MAX adapters are NOT migrated to the Unity Package Manager. Use the button below, or Window > AppLovin MAX > Integration Manager > \"Upgrade All Adapters and Migrate to UPM\", before publishing.", MessageType.Error);
            EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean || EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false));
            if (GUILayout.Button("Migrate to UPM Now", GUILayout.Height(24)))
            {
                RequestMaxMigrationIfNeeded(manual: true);
            }
            EditorGUI.EndDisabledGroup();
            GUILayout.Space(6);
        }

        EditorGUI.BeginChangeCheck();
        sdk.sdkKey = EditorGUILayout.TextField("AppLovin SDK Key:", sdk.sdkKey);
        sdk.privacyPolicyUrl = EditorGUILayout.TextField("Privacy Policy URL:", sdk.privacyPolicyUrl);
        sdk.admobAppId = EditorGUILayout.TextField("AdMob App ID (Optional):", sdk.admobAppId);

        GUILayout.Space(5);
        sdk.enableMaxOpenAds = EditorGUILayout.Toggle("MAX Open Ads", sdk.enableMaxOpenAds);
        sdk.enableMaxThreeTierInter = EditorGUILayout.Toggle("MAX THREE TIER INTERSITITIAL", sdk.enableMaxThreeTierInter);

        if (EditorGUI.EndChangeCheck())
        {
            EditorPrefs.SetString(PREF_MAX_SDK_KEY, sdk.sdkKey);
            EditorPrefs.SetString(PREF_MAX_PRIVACY, sdk.privacyPolicyUrl);
            EditorPrefs.SetString(PREF_MAX_ADMOB_ID, sdk.admobAppId);
            EditorPrefs.SetBool(PREF_MAX_OPENADS, sdk.enableMaxOpenAds);
            EditorPrefs.SetBool(PREF_MAX_THREE_TIER, sdk.enableMaxThreeTierInter);
        }

        DrawAdapterPicker();

        GUILayout.Space(10);
        EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean);
        if (GUILayout.Button("Save MAX Settings", GUILayout.Height(30)))
        {
            SaveMaxConfiguration(sdk);
        }
        EditorGUI.EndDisabledGroup();
    }

    private void DrawAdMobSetup(SDKItem sdk)
    {
        GUILayout.Space(8);

        var maxSdk = sdkChecklist.FirstOrDefault(s => s.id == "AppLovin MAX");
        bool hasMaxAdmobId = maxSdk != null && !string.IsNullOrEmpty(maxSdk.admobAppId);

        EditorGUI.BeginChangeCheck();
        if (hasMaxAdmobId)
        {
            sdk.admobAppId = maxSdk.admobAppId;
            EditorGUILayout.LabelField("AdMob App ID (Auto-Copied from MAX):", sdk.admobAppId);
        }
        else
        {
            sdk.admobAppId = EditorGUILayout.TextField("AdMob App ID:", sdk.admobAppId);
        }

        GUILayout.Space(5);
        sdk.enableAdmobOpenAd = EditorGUILayout.Toggle("ADMOB OPEN AD", sdk.enableAdmobOpenAd);

        if (EditorGUI.EndChangeCheck())
        {
            if (!hasMaxAdmobId) EditorPrefs.SetString(PREF_ADMOB_APP_ID, sdk.admobAppId);
            EditorPrefs.SetBool(PREF_ADMOB_OPEN_AD, sdk.enableAdmobOpenAd);
        }

        GUILayout.Space(10);
        EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean);
        if (GUILayout.Button("Save AdMob Settings", GUILayout.Height(30)))
        {
            SaveAdMobConfiguration(sdk);
        }
        EditorGUI.EndDisabledGroup();
    }

    private void DrawAppsFlyerSetup(SDKItem sdk)
    {
        GUILayout.Space(8);

        EditorGUI.BeginChangeCheck();
        sdk.appsFlyerDevKey = EditorGUILayout.TextField("AppsFlyer Dev Key:", sdk.appsFlyerDevKey);
        if (EditorGUI.EndChangeCheck())
        {
            EditorPrefs.SetString(PREF_APPSFLYER_DEV_KEY, sdk.appsFlyerDevKey);
        }

        // The iTunes App ID is only used on iOS (on Android the validator requires it to stay empty).
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS)
        {
            EditorGUI.BeginChangeCheck();
            sdk.appsFlyerAppId = EditorGUILayout.TextField("AppsFlyer App ID (iOS):", sdk.appsFlyerAppId);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetString(PREF_APPSFLYER_APP_ID, sdk.appsFlyerAppId);
            }
        }

        GUILayout.Space(10);
        EditorGUI.BeginDisabledGroup(isInstallingPackages || isExecutingClean);
        if (GUILayout.Button("Save AppsFlyer Settings", GUILayout.Height(30)))
        {
            SaveAppsFlyerConfiguration(sdk);
        }
        EditorGUI.EndDisabledGroup();
    }

    private void DrawSeparator()
    {
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.2f));
    }

    // --- SCRIPTING DEFINE SYMBOLS AUTOMATION ---
    private void AddScriptingSymbol(string newSymbol)
    {
        BuildTargetGroup[] targetGroups = { BuildTargetGroup.Android, BuildTargetGroup.iOS, BuildTargetGroup.Standalone };
        foreach (var group in targetGroups)
        {
            string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
            List<string> symbols = defines.Split(';').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
            
            if (!symbols.Contains(newSymbol))
            {
                symbols.Add(newSymbol);
                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", symbols));
            }
        }
    }

    // --- PHASE 4: SDK ASYNC DOWNLOAD & SAFE IMPORT ---

    private async void StartSDKIntegrationAsync(SDKItem sdk)
    {
        if (this == null || sdk == null) return;

        isInstallingPackages = true;
        currentlyImportingSDK = sdk;
        downloadProgress = 0f;
        Repaint();

        try
        {
            string tempDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/"));
            if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);
            string savePath = Path.Combine(tempDir, sdk.fileName);

            try { if (File.Exists(savePath)) File.Delete(savePath); } catch { /* stale temp file; the fresh download below overwrites it anyway */ }

            string downloadUrl = ResolveSdkUrl(sdk);
            if (string.IsNullOrEmpty(downloadUrl))
            {
                Debug.LogError($"[Finz Wizard] No download version available for {sdk.id} yet — wait for the version list to load and try again.");
                isInstallingPackages = false;
                currentlyImportingSDK = null;
                Repaint();
                return;
            }

            using (UnityWebRequest req = UnityWebRequest.Get(downloadUrl))
            {
                req.timeout = 600; // generous for large SDK packages, but a stalled connection can no longer hang forever
                req.downloadHandler = new DownloadHandlerFile(savePath, true);
                var operation = req.SendWebRequest();

                while (!operation.isDone)
                {
                    if (this == null) return;
                    downloadProgress = req.downloadProgress;
                    Repaint();
                    await Task.Delay(20);
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError($"[Finz Wizard] Failed to download {sdk.id}: {req.error}");
                    isInstallingPackages = false;
                    currentlyImportingSDK = null;
                    Repaint();
                    return;
                }
            }

            if (this == null) return;

            if (!File.Exists(savePath) || new FileInfo(savePath).Length == 0 || (sdk.source != null && !FinzGoogleRegistry.LooksLikeGzip(savePath)))
            {
                Debug.LogError($"[Finz Wizard] Downloaded file for {sdk.id} is missing, empty or not a valid package — aborting import.");
                isInstallingPackages = false;
                currentlyImportingSDK = null;
                Repaint();
                return;
            }

            downloadProgress = 1f; // download finished — the UI switches to an "importing…" bar
            EditorPrefs.SetString(PREF_PENDING_IMPORT, sdk.id);

            AssetDatabase.importPackageCompleted += OnSDKImportCompleted;
            AssetDatabase.importPackageCancelled += OnSDKImportCancelled;
            AssetDatabase.importPackageFailed += OnSDKImportFailed;

            EditorApplication.LockReloadAssemblies();
            try
            {
                AssetDatabase.ImportPackage(savePath, false);
            }
            catch
            {
                // ImportPackage() normally reports failure asynchronously via OnSDKImportFailed;
                // this only catches it throwing synchronously, which would otherwise leave
                // LockReloadAssemblies() locked forever — requiring an Editor restart to recover.
                CleanupSDKImportCallbacks();
                EditorApplication.UnlockReloadAssemblies();
                EditorPrefs.DeleteKey(PREF_PENDING_IMPORT);
                throw;
            }
            // From here on, isInstallingPackages/currentlyImportingSDK are cleared by whichever
            // of OnSDKImportCompleted/Cancelled/Failed fires once the async import finishes.
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Wizard] SDK integration failed for {sdk.id}: {ex.Message}");
            isInstallingPackages = false;
            currentlyImportingSDK = null;
            if (this != null) Repaint();
        }
    }

    private void CleanupDuplicateResolvers()
    {
        string extManager = Path.GetFullPath(Path.Combine(Application.dataPath, "ExternalDependencyManager"));
        string playResolver = Path.GetFullPath(Path.Combine(Application.dataPath, "PlayServicesResolver"));

        bool changed = false;
        try
        {
            if (Directory.Exists(extManager)) { FileUtil.DeleteFileOrDirectory(extManager); changed = true; }
            if (File.Exists(extManager + ".meta")) { File.Delete(extManager + ".meta"); changed = true; }

            if (Directory.Exists(playResolver)) { FileUtil.DeleteFileOrDirectory(playResolver); changed = true; }
            if (File.Exists(playResolver + ".meta")) { File.Delete(playResolver + ".meta"); changed = true; }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not fully clean up duplicate dependency resolvers: {ex.Message}");
        }

        if (changed) AssetDatabase.Refresh();
    }

    private void OnSDKImportCompleted(string packageName)
    {
        // Unsubscribe/unlock unconditionally — these are static Editor-wide calls that must
        // always run even if this window was closed while the import was still in flight.
        CleanupSDKImportCallbacks();
        EditorApplication.UnlockReloadAssemblies();
        if (this == null) return;

        bool wasImportingMaxSdk = currentlyImportingSDK != null && currentlyImportingSDK.id == "AppLovin MAX";
        isInstallingPackages = false;
        currentlyImportingSDK = null;
        AssetDatabase.Refresh();
        try { CleanupDuplicateResolvers(); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Resolver cleanup after SDK import failed: {ex.Message}"); }

        // Don't attempt the migration inline here — the Refresh() above may still need to
        // recompile AppLovin's newly-imported editor scripts (possibly via a domain reload),
        // so AppLovinPluginMigrationHelper may not be loadable via reflection yet. Persist the
        // intent instead; MasterStateMachineUpdate picks it up once compilation has settled,
        // surviving any reload in between.
        if (wasImportingMaxSdk)
        {
            EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_AUTO_ATTEMPTS);
            EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, true);
            DisableMaxVerboseLogging();
        }
    }

    private void OnSDKImportCancelled(string packageName)
    {
        CleanupSDKImportCallbacks();
        EditorApplication.UnlockReloadAssemblies();
        EditorPrefs.DeleteKey(PREF_PENDING_IMPORT);
        if (this == null) return;
        currentlyImportingSDK = null;
        isInstallingPackages = false;
        Repaint();
    }

    private void OnSDKImportFailed(string packageName, string errorMessage)
    {
        CleanupSDKImportCallbacks();
        EditorApplication.UnlockReloadAssemblies();
        EditorPrefs.DeleteKey(PREF_PENDING_IMPORT);
        if (this == null) return;
        currentlyImportingSDK = null;
        isInstallingPackages = false;
        Repaint();
    }

    private void CleanupSDKImportCallbacks()
    {
        AssetDatabase.importPackageCompleted -= OnSDKImportCompleted;
        AssetDatabase.importPackageCancelled -= OnSDKImportCancelled;
        AssetDatabase.importPackageFailed -= OnSDKImportFailed;
    }

    // --- AUTOMATIC "UPGRADE ALL ADAPTERS AND MIGRATE TO UPM" ---
    // Mirrors clicking that button in AppLovin's own Integration Manager window
    // (AppLovinIntegrationManagerWindow.DrawPluginMigrationHelper, which calls
    // AppLovinPluginMigrationHelper.MigrateToUnityPackageManager(pluginData, deleteEdm)).
    // That type/method lives in AppLovin's own MaxSdk.Scripts.IntegrationManager.Editor assembly
    // and only exists in the project *after* the MAX SDK package above has been imported and
    // compiled, so — exactly like every other third-party SDK lookup in this file — it is found
    // via GetTypeFromAllAssemblies rather than a direct compile-time reference. The method itself
    // is also declared `internal`, which blocks a direct cross-assembly call regardless, so
    // invoking it through reflection is required, not just a style choice.
    // Cheap, read-only status check for the UI checklist (and reused as the first check inside
    // TryAutoMigrateMaxToUnityPackageManager below) — never triggers a migration itself.
    private bool IsMaxMigratedToUnityPackageManager()
    {
        try
        {
            var integrationManagerType = GetTypeFromAllAssemblies("AppLovinIntegrationManager");
            var isPluginInPackageManagerProp = integrationManagerType?.GetProperty("IsPluginInPackageManager", BindingFlags.Public | BindingFlags.Static);
            if (isPluginInPackageManagerProp != null && isPluginInPackageManagerProp.GetValue(null) is bool migrated)
            {
                return migrated;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not check AppLovin MAX UPM migration status: {ex.Message}");
        }
        return false;
    }

    private void TryAutoMigrateMaxToUnityPackageManager()
    {
        var integrationManagerType = GetTypeFromAllAssemblies("AppLovinIntegrationManager");
        if (integrationManagerType == null)
        {
            Debug.LogWarning("[Finz Wizard] AppLovin MAX was imported, but the AppLovinIntegrationManager type was not found — skipping automatic UPM migration. You can run it manually from the AppLovin Integration Manager window.");
            return;
        }

        var migrationHelperType = GetTypeFromAllAssemblies("AppLovinPluginMigrationHelper");
        if (migrationHelperType == null)
        {
            Debug.LogWarning("[Finz Wizard] AppLovin MAX was imported, but the AppLovinPluginMigrationHelper type was not found — skipping automatic UPM migration.");
            return;
        }

        // Already migrated (e.g. user already ran it manually, or this somehow fires twice) — nothing to do.
        try
        {
            var isPluginInPackageManagerProp = integrationManagerType.GetProperty("IsPluginInPackageManager", BindingFlags.Public | BindingFlags.Static);
            if (isPluginInPackageManagerProp != null && isPluginInPackageManagerProp.GetValue(null) is bool alreadyMigrated && alreadyMigrated)
            {
                Debug.Log("[Finz Wizard] AppLovin MAX is already using the Unity Package Manager — skipping auto-migration.");
                ClearMaxMigrationWaitState();
                return;
            }
        }
        catch (Exception ex)
        {
            // Non-fatal: if we can't tell whether it's already migrated, fall through and try anyway.
            Debug.LogWarning($"[Finz Wizard] Could not check AppLovin UPM migration status: {ex.Message}");
        }

        // AppLovin's own MigrateToUnityPackageManager -> DeletePluginFiles() does a raw
        // File.Move on Assets/MaxSdk/Resources/AppLovinSettings.asset, assuming it is already
        // flushed to disk. A large SDK package (MaxSdk has hundreds of files: adapters, docs,
        // mediation data, etc.) can keep the asset pipeline busy finishing imports well after
        // isCompiling/isUpdating both report false and importPackageCompleted has already fired —
        // observed in practice taking longer than a handful of quick retries. So: throttle actual
        // attempts to roughly once per second (each one forces a real, non-cheap AssetDatabase
        // refresh — hammering it every editor frame would stall the UI for no benefit), and allow
        // up to a full minute of real wall-clock time before giving up, which survives any domain
        // reload in between since it's backed by EditorPrefs rather than in-memory state.
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long lastAttemptUnix;
        if (long.TryParse(EditorPrefs.GetString(PREF_MAX_MIGRATION_LAST_ATTEMPT_UTC, ""), out lastAttemptUnix) && nowUnix - lastAttemptUnix < 1)
        {
            EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, true);
            return;
        }
        EditorPrefs.SetString(PREF_MAX_MIGRATION_LAST_ATTEMPT_UTC, nowUnix.ToString());

        try
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Forced asset refresh before UPM migration failed (continuing anyway): {ex.Message}");
        }

        var settingsAssetPath = ResolveAppLovinSettingsAssetPath(integrationManagerType);
        if (settingsAssetPath != null && !File.Exists(settingsAssetPath))
        {
            // The official AppLovin package does not ship AppLovinSettings.asset - nothing else creates it
            // until AppLovin's own window is opened, so waiting for it alone never ends. Create it ourselves.
            TryCreateAppLovinSettingsAsset();
        }

        if (settingsAssetPath != null && !File.Exists(settingsAssetPath))
        {
            long deadlineUnix;
            if (!long.TryParse(EditorPrefs.GetString(PREF_MAX_MIGRATION_DEADLINE_UTC, ""), out deadlineUnix))
            {
                deadlineUnix = nowUnix + 60;
                EditorPrefs.SetString(PREF_MAX_MIGRATION_DEADLINE_UTC, deadlineUnix.ToString());
            }

            if (nowUnix < deadlineUnix)
            {
                EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, true);
                Debug.LogWarning($"[Finz Wizard] {settingsAssetPath} isn't on disk yet — still waiting for the asset pipeline to settle ({deadlineUnix - nowUnix}s left) before retrying automatic UPM migration.");
                return;
            }

            ClearMaxMigrationWaitState();
            string fullPathForDiagnostics;
            try { fullPathForDiagnostics = Path.GetFullPath(settingsAssetPath); }
            catch { fullPathForDiagnostics = settingsAssetPath; }
            Debug.LogWarning($"[Finz Wizard] {settingsAssetPath} (resolved to {fullPathForDiagnostics}) never appeared on disk after waiting 60s — skipping automatic UPM migration. You can run it manually from the AppLovin Integration Manager window once the project has settled.");
            return;
        }
        ClearMaxMigrationWaitState();

        var loadSyncMethod = integrationManagerType.GetMethod("LoadPluginDataSync", BindingFlags.Public | BindingFlags.Static);
        if (loadSyncMethod == null)
        {
            Debug.LogWarning("[Finz Wizard] Could not find AppLovinIntegrationManager.LoadPluginDataSync — skipping automatic UPM migration.");
            return;
        }

        object pluginData;
        try
        {
            // Synchronous blocking web request to AppLovin's plugin-data endpoint — same data
            // the Integration Manager window loads (asynchronously) to populate its own UI.
            pluginData = loadSyncMethod.Invoke(null, null);
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            Debug.LogWarning($"[Finz Wizard] Could not fetch AppLovin plugin data (check internet connection) — skipping automatic UPM migration: {inner.Message}");
            return;
        }

        if (pluginData == null)
        {
            Debug.LogWarning("[Finz Wizard] AppLovin plugin data download failed — skipping automatic UPM migration. You can retry manually from the AppLovin Integration Manager window.");
            return;
        }

        var migrateMethod = migrationHelperType.GetMethod("MigrateToUnityPackageManager", BindingFlags.NonPublic | BindingFlags.Static);
        if (migrateMethod == null)
        {
            Debug.LogWarning("[Finz Wizard] Could not find AppLovinPluginMigrationHelper.MigrateToUnityPackageManager — skipping automatic UPM migration.");
            return;
        }

        // Mirrors choosing "Remove Automatically" in AppLovin's own EDM-detected dialog — the
        // whole point of this migration is consolidating everything under UPM, so leaving the
        // old Assets/ExternalDependencyManager folder behind would just reintroduce duplicates.
        bool deleteExternalDependencyManager;
        try
        {
            deleteExternalDependencyManager = Directory.Exists(Path.Combine(Application.dataPath, "ExternalDependencyManager"));
        }
        catch
        {
            deleteExternalDependencyManager = false;
        }

        // Let exceptions from here propagate to the caller (MasterStateMachineUpdate's delayCall),
        // which already logs and shows a dialog pointing the user at the manual fallback.
        migrateMethod.Invoke(null, new object[] { pluginData, deleteExternalDependencyManager });
        Debug.Log("[Finz Wizard] AppLovin MAX automatically migrated to the Unity Package Manager.");
        EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_AUTO_ATTEMPTS);
        DisableMaxVerboseLogging();
        AssetDatabase.Refresh();
        if (this != null)
        {
            CheckInstalledSDKs();
            Repaint();
        }
    }

    // AppLovin's "Enable Verbose Logging" toggle is just an EditorPrefs bool (not part of AppLovinSettings.asset).
    private static void DisableMaxVerboseLogging()
    {
        try
        {
            if (EditorPrefs.GetBool(MAX_VERBOSE_LOGGING_PREF_KEY, false))
            {
                EditorPrefs.SetBool(MAX_VERBOSE_LOGGING_PREF_KEY, false);
                Debug.Log("[Finz Wizard] Disabled AppLovin MAX \"Enable Verbose Logging\".");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not disable AppLovin MAX verbose logging: {ex.Message}");
        }
    }

    // True only when the MAX editor scripts are loaded AND report that the plugin still lives under Assets/.
    private bool IsMaxImportedButNotMigrated()
    {
        try
        {
            var integrationManagerType = GetTypeFromAllAssemblies("AppLovinIntegrationManager");
            var prop = integrationManagerType?.GetProperty("IsPluginInPackageManager", BindingFlags.Public | BindingFlags.Static);
            return prop != null && prop.GetValue(null) is bool migrated && !migrated;
        }
        catch
        {
            return false;
        }
    }

    // Queues the migration (picked up by MasterStateMachineUpdate once compilation settles). Automatic
    // callers are capped so a persistent failure can't retry on every domain reload; the manual button isn't.
    private void RequestMaxMigrationIfNeeded(bool manual)
    {
        if (isInstallingPackages || isExecutingClean) return;
        if (!IsMaxImportedButNotMigrated())
        {
            if (!manual && IsMaxMigratedToUnityPackageManager()) EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_AUTO_ATTEMPTS);
            return;
        }

        if (manual)
        {
            EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_AUTO_ATTEMPTS);
            ClearMaxMigrationWaitState();
        }
        else
        {
            int attempts = EditorPrefs.GetInt(PREF_MAX_MIGRATION_AUTO_ATTEMPTS, 0);
            if (attempts >= MAX_MIGRATION_AUTO_ATTEMPT_LIMIT) return;
            EditorPrefs.SetInt(PREF_MAX_MIGRATION_AUTO_ATTEMPTS, attempts + 1);
        }
        EditorPrefs.SetBool(PREF_PENDING_MAX_MIGRATION, true);
    }

    // =====================================================================================
    // MAX MEDIATION ADAPTERS — enable a network, it is imported (Android + iOS) through UPM
    // =====================================================================================

    [NonSerialized] private bool adapterInstalling;
    [NonSerialized] private List<AdapterItem> adapterQueue;
    [NonSerialized] private int adapterQueuePos;
    [NonSerialized] private double adapterNextAt;
    [NonSerialized] private object adapterPluginData;
    [NonSerialized] private string adapterStatusText = "";
    [NonSerialized] private bool adapterAskedMigration;
    [NonSerialized] private double adapterWaitSince;
    private static bool s_adapterReloadLocked;

    private bool IsAdapterInstallPending() { return adapterInstalling || EditorPrefs.GetBool(PREF_PENDING_ADAPTERS, false); }

    private void DrawAdapterPicker()
    {
        if (adapterChecklist == null) return;

        bool busy = IsAdapterInstallPending();

        GUILayout.Space(12);
        GUILayout.Label("Mediation Adapters", EditorStyles.boldLabel);
        GUILayout.Label("Enable the networks you need — they are imported automatically (Android + iOS) through the Unity Package Manager.", mutedWrapStyle);
        GUILayout.Space(4);

        foreach (var adapter in adapterChecklist)
        {
            EditorGUILayout.BeginHorizontal();
            Color prev = GUI.contentColor;

            if (adapter.isInstalled)
            {
                GUI.contentColor = DoneColor;
                GUILayout.Label("✔", iconStyle, GUILayout.Width(24));
                GUI.contentColor = prev;
                GUILayout.Label(adapter.id, EditorStyles.label);
                GUILayout.FlexibleSpace();
                GUI.contentColor = DoneColor;
                GUILayout.Label("Installed", EditorStyles.miniBoldLabel);
                GUI.contentColor = prev;
            }
            else
            {
                EditorGUI.BeginDisabledGroup(busy);
                EditorGUI.BeginChangeCheck();
                adapter.isSelected = EditorGUILayout.Toggle(adapter.isSelected, GUILayout.Width(24));
                if (EditorGUI.EndChangeCheck()) EditorPrefs.SetBool(PREF_ADAPTER_PREFIX + adapter.id, adapter.isSelected);
                EditorGUI.EndDisabledGroup();
                GUILayout.Label(adapter.id, EditorStyles.label);
                GUILayout.FlexibleSpace();

                if (adapter.state == 1) { GUI.contentColor = PulseColor(AccentColor); GUILayout.Label("● Installing…", EditorStyles.miniBoldLabel); }
                else if (adapter.state == 3) { GUI.contentColor = ErrorColor; GUILayout.Label("✖ Failed", EditorStyles.miniBoldLabel); }
                else if (busy && adapter.isSelected) { GUI.contentColor = MutedColor; GUILayout.Label("Queued", EditorStyles.miniBoldLabel); }
                GUI.contentColor = prev;
            }
            EditorGUILayout.EndHorizontal();

            if (!adapter.isInstalled && adapter.state == 3 && !string.IsNullOrEmpty(adapter.message))
            {
                GUILayout.Label("      " + adapter.message, EditorStyles.miniLabel);
            }
        }

        GUILayout.Space(6);
        int pending = adapterChecklist.Count(a => a.isSelected && !a.isInstalled);

        if (!string.IsNullOrEmpty(adapterStatusText))
        {
            GUILayout.Label(adapterStatusText, mutedWrapStyle);
        }

        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginDisabledGroup(busy);
        if (GUILayout.Button("Select All", GUILayout.Width(90))) SetAllAdapters(true);
        if (GUILayout.Button("Clear", GUILayout.Width(70))) SetAllAdapters(false);
        EditorGUI.EndDisabledGroup();
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(busy || pending == 0 || isInstallingPackages || isExecutingClean);
        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = AccentColor;
        string label = busy ? "Installing Adapters…" : (pending > 0 ? $"Install {pending} Selected Adapter{(pending == 1 ? "" : "s")}" : "No Adapters Selected");
        if (GUILayout.Button(label, GUILayout.Width(240), GUILayout.Height(24))) RequestAdapterInstall(manual: true);
        GUI.backgroundColor = prevBg;
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();
    }

    private void SetAllAdapters(bool value)
    {
        foreach (var adapter in adapterChecklist)
        {
            if (adapter.isInstalled) continue;
            adapter.isSelected = value;
            EditorPrefs.SetBool(PREF_ADAPTER_PREFIX + adapter.id, value);
        }
    }

    // Queues the install of every enabled, not-yet-installed adapter. The actual work is done by
    // TickAdapterInstall once MAX is loaded and migrated to UPM (adapters can only be added as UPM packages).
    private void RequestAdapterInstall(bool manual)
    {
        if (adapterChecklist == null || adapterInstalling) return;
        CheckInstalledAdapters();
        if (!adapterChecklist.Any(a => a.isSelected && !a.isInstalled))
        {
            if (manual) adapterStatusText = "";
            return;
        }

        foreach (var adapter in adapterChecklist) { adapter.state = 0; adapter.message = ""; }
        adapterAskedMigration = false;
        adapterWaitSince = 0;
        adapterStatusText = "Preparing adapter install…";
        EditorPrefs.SetBool(PREF_PENDING_ADAPTERS, true);

        if (IsMaxImportedButNotMigrated())
        {
            adapterAskedMigration = true;
            RequestMaxMigrationIfNeeded(manual);
        }
        Repaint();
    }

    private void CancelAdapterInstall()
    {
        adapterInstalling = false;
        adapterQueue = null;
        adapterPluginData = null;
        adapterStatusText = "";
        EditorPrefs.SetBool(PREF_PENDING_ADAPTERS, false);
        ReleaseAdapterReloadLock();
    }

    private static void ReleaseAdapterReloadLock()
    {
        if (!s_adapterReloadLocked) return;
        s_adapterReloadLocked = false;
        EditorApplication.UnlockReloadAssemblies();
    }

    private static string NormalizeToken(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char c in value) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static object GetMemberValue(object target, string name)
    {
        if (target == null) return null;
        var field = target.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
        if (field != null) return field.GetValue(target);
        var prop = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(target);
    }

    private IEnumerable<object> EnumerateCatalogNetworks(object pluginData)
    {
        foreach (string listName in new[] { "MediatedNetworks", "PartnerMicroSdks" })
        {
            var array = GetMemberValue(pluginData, listName) as Array;
            if (array == null) continue;
            foreach (var network in array) if (network != null) yield return network;
        }
    }

    private object FindCatalogNetwork(object pluginData, AdapterItem adapter)
    {
        foreach (var network in EnumerateCatalogNetworks(pluginData))
        {
            string name = NormalizeToken(GetMemberValue(network, "Name") as string);
            string display = NormalizeToken(GetMemberValue(network, "DisplayName") as string);
            if (adapter.nameAliases.Contains(name)) return network;
            if (display.Length > 0 && adapter.displayAliases.Any(alias => display.Contains(alias))) return network;
        }
        return null;
    }

    private void FinishAdapterInstall()
    {
        int failed = adapterQueue != null ? adapterQueue.Count(a => a.state == 3) : 0;
        adapterInstalling = false;
        EditorPrefs.SetBool(PREF_PENDING_ADAPTERS, false);
        adapterStatusText = failed == 0 ? "Adapters installed." : $"{failed} adapter(s) could not be installed — see the Console.";
        ReleaseAdapterReloadLock();
        AssetDatabase.Refresh();
        CheckInstalledAdapters();
        Repaint();
    }

    // Runs every editor update (from MasterStateMachineUpdate): waits for MAX to be loaded and
    // migrated, then installs one adapter per tick so progress is visible.
    private void TickAdapterInstall()
    {
        if (!adapterInstalling)
        {
            if (!EditorPrefs.GetBool(PREF_PENDING_ADAPTERS, false)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || isInstallingPackages || isExecutingClean) return;

            var integrationManagerType = GetTypeFromAllAssemblies("AppLovinIntegrationManager");
            if (integrationManagerType == null)
            {
                adapterStatusText = "Waiting for AppLovin MAX to finish importing…";
                return;
            }

            if (IsMaxImportedButNotMigrated())
            {
                adapterStatusText = "Waiting for the AppLovin MAX → UPM migration to finish…";
                if (adapterWaitSince <= 0) adapterWaitSince = EditorApplication.timeSinceStartup;
                if (!adapterAskedMigration)
                {
                    adapterAskedMigration = true;
                    RequestMaxMigrationIfNeeded(manual: false);
                }

                // Don't wait forever: if the migration is no longer running and still hasn't happened, stop and say so.
                if (!EditorPrefs.GetBool(PREF_PENDING_MAX_MIGRATION, false) && EditorApplication.timeSinceStartup - adapterWaitSince > 90)
                {
                    CancelAdapterInstall();
                    adapterWaitSince = 0;
                    adapterStatusText = "Adapters were not installed: AppLovin MAX is not migrated to the Unity Package Manager yet. Click \"Migrate to UPM Now\", then install the adapters again.";
                    Repaint();
                }
                return;
            }
            adapterWaitSince = 0;

            var todo = adapterChecklist.Where(a => a.isSelected && !a.isInstalled).ToList();
            if (todo.Count == 0)
            {
                EditorPrefs.SetBool(PREF_PENDING_ADAPTERS, false);
                adapterStatusText = "";
                return;
            }

            adapterQueue = todo;
            adapterQueuePos = 0;
            adapterPluginData = null;
            foreach (var adapter in todo) { adapter.state = 0; adapter.message = ""; }
            adapterInstalling = true;
            adapterStatusText = "Fetching the adapter catalog from AppLovin…";
            adapterNextAt = EditorApplication.timeSinceStartup + 0.3;

            // Package changes trigger a recompile/reload; hold it until the whole queue is done.
            if (!s_adapterReloadLocked)
            {
                EditorApplication.LockReloadAssemblies();
                s_adapterReloadLocked = true;
            }
            Repaint();
            return;
        }

        if (EditorApplication.timeSinceStartup < adapterNextAt) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        try
        {
            if (adapterPluginData == null)
            {
                var integrationManagerType = GetTypeFromAllAssemblies("AppLovinIntegrationManager");
                var loadSync = integrationManagerType?.GetMethod("LoadPluginDataSync", BindingFlags.Public | BindingFlags.Static);
                if (loadSync == null) throw new Exception("AppLovinIntegrationManager.LoadPluginDataSync was not found.");

                adapterPluginData = loadSync.Invoke(null, null);
                if (adapterPluginData == null) throw new Exception("Could not download the AppLovin adapter catalog (check your internet connection).");

                adapterStatusText = "Installing adapters…";
                adapterNextAt = EditorApplication.timeSinceStartup + 0.2;
                Repaint();
                return;
            }

            if (adapterQueuePos >= adapterQueue.Count)
            {
                FinishAdapterInstall();
                return;
            }

            var item = adapterQueue[adapterQueuePos];
            if (item.state == 0)
            {
                item.state = 1;
                adapterStatusText = $"Installing {item.id}…";
                adapterNextAt = EditorApplication.timeSinceStartup + 0.2;
                Repaint();
                return;
            }

            InstallAdapter(item);
            adapterQueuePos++;
            adapterNextAt = EditorApplication.timeSinceStartup + 0.15;
            Repaint();
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            Debug.LogError($"[Finz Wizard] Adapter install aborted: {inner.Message}");
            if (adapterQueue != null)
            {
                foreach (var a in adapterQueue.Where(a => a.state < 2)) { a.state = 3; a.message = inner.Message; }
            }
            FinishAdapterInstall();
        }
    }

    private void InstallAdapter(AdapterItem item)
    {
        var network = FindCatalogNetwork(adapterPluginData, item);
        if (network == null)
        {
            string available = string.Join(", ", EnumerateCatalogNetworks(adapterPluginData).Select(n => $"{GetMemberValue(n, "Name")} ({GetMemberValue(n, "DisplayName")})"));
            item.state = 3;
            item.message = "Not found in the AppLovin catalog.";
            Debug.LogWarning($"[Finz Wizard] Could not match adapter '{item.id}' to an AppLovin network. Available: {available}");
            return;
        }

        var packages = GetMemberValue(network, "Packages") as Array;
        if (packages == null || packages.Length == 0)
        {
            item.state = 3;
            item.message = "AppLovin lists no UPM packages for this network.";
            return;
        }

        try
        {
            var upmType = GetTypeFromAllAssemblies("AppLovinUpmPackageManager");
            if (upmType == null) throw new Exception("AppLovinUpmPackageManager type not found.");

            var upmManager = Activator.CreateInstance(upmType);
            var addNetwork = upmType.GetMethod("AddNetwork", BindingFlags.Public | BindingFlags.Instance);
            if (addNetwork == null) throw new Exception("AppLovinUpmPackageManager.AddNetwork not found.");

            // Same call the Integration Manager's own "Install" button makes: adds the network's
            // Android + iOS packages to manifest.json and resolves the Package Manager.
            var routine = addNetwork.Invoke(upmManager, new object[] { network, false }) as IEnumerator;
            while (routine != null && routine.MoveNext()) { }

            item.state = 2;
            Debug.Log($"[Finz Wizard] Installed MAX adapter '{item.id}' ({GetMemberValue(network, "Name")}) for Android + iOS.");
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            item.state = 3;
            item.message = inner.Message;
            Debug.LogError($"[Finz Wizard] Failed to install adapter '{item.id}': {inner.Message}");
        }
    }

    // AppLovinSettings.Instance creates Assets/MaxSdk/Resources/AppLovinSettings.asset the first time it is read
    // (exactly what AppLovin's Integration Manager window does when it opens).
    private void TryCreateAppLovinSettingsAsset()
    {
        try
        {
            var settingsType = GetTypeFromAllAssemblies("AppLovinSettings");
            var instanceProp = settingsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            if (instanceProp == null)
            {
                Debug.LogWarning("[Finz Wizard] Could not find AppLovinSettings.Instance - unable to create the AppLovin settings asset automatically.");
                return;
            }

            instanceProp.GetValue(null, null);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Creating the AppLovin settings asset failed: {(ex.InnerException ?? ex).Message}");
        }
    }

    private void ClearMaxMigrationWaitState()
    {
        EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_DEADLINE_UTC);
        EditorPrefs.DeleteKey(PREF_MAX_MIGRATION_LAST_ATTEMPT_UTC);
    }

    // Mirrors AppLovinIntegrationManager.PluginParentDirectory + AppLovinPluginMigrationHelper's
    // own "<parent>/MaxSdk/Resources/AppLovinSettings.asset" path construction, read via
    // reflection purely to pre-flight-check the file exists before AppLovin's code touches it.
    private string ResolveAppLovinSettingsAssetPath(Type integrationManagerType)
    {
        try
        {
            var pluginParentDirProp = integrationManagerType.GetProperty("PluginParentDirectory", BindingFlags.Public | BindingFlags.Static);
            var pluginParentDir = pluginParentDirProp?.GetValue(null) as string;
            if (string.IsNullOrEmpty(pluginParentDir)) return null;
            return Path.Combine(pluginParentDir, "MaxSdk", "Resources", "AppLovinSettings.asset");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not resolve AppLovinSettings.asset path: {ex.Message}");
            return null;
        }
    }

    // What an SDK still needs before it can count as set up (null = nothing missing). The "Setup Complete" badge, the
    // progress bar and the Save buttons all use this, so a saved-but-empty field can never show as complete.
    private string GetSdkSetupProblem(SDKItem sdk)
    {
        if (sdk == null) return null;

        switch (sdk.id)
        {
            case "AppLovin MAX":
                if (string.IsNullOrWhiteSpace(sdk.sdkKey)) return "AppLovin SDK Key is required";
                if (string.IsNullOrWhiteSpace(sdk.privacyPolicyUrl)) return "Privacy Policy URL is required";
                if (!Uri.TryCreate(sdk.privacyPolicyUrl.Trim(), UriKind.Absolute, out Uri privacyUri) ||
                    (privacyUri.Scheme != Uri.UriSchemeHttp && privacyUri.Scheme != Uri.UriSchemeHttps))
                    return "Privacy Policy URL must be a full link starting with https://";
                return null;

            case "AdMob":
                // When MAX has an AdMob App ID the AdMob card reuses it (see DrawAdMobSetup).
                var maxSdk = sdkChecklist?.FirstOrDefault(s => s.id == "AppLovin MAX");
                bool hasId = !string.IsNullOrWhiteSpace(sdk.admobAppId) || (maxSdk != null && !string.IsNullOrWhiteSpace(maxSdk.admobAppId));
                return hasId ? null : "AdMob App ID is required";

            case "AppsFlyer":
                if (string.IsNullOrWhiteSpace(sdk.appsFlyerDevKey)) return "AppsFlyer Dev Key is required";
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS && string.IsNullOrWhiteSpace(sdk.appsFlyerAppId)) return "AppsFlyer App ID is required on iOS";
                return null;
        }
        return null;
    }

    private bool IsSdkConfigured(SDKItem sdk)
    {
        return sdk != null && sdk.isSetupComplete && GetSdkSetupProblem(sdk) == null;
    }

    // Returns true when the required values are present; otherwise tells the user what is missing and clears any stale "complete" flag.
    private bool EnsureSdkRequiredFields(SDKItem sdk)
    {
        string problem = GetSdkSetupProblem(sdk);
        if (problem == null) return true;

        sdk.isSetupComplete = false;
        string setupKey = sdk.id == "AppLovin MAX" ? PREF_MAX_SETUP : (sdk.id == "AdMob" ? PREF_ADMOB_SETUP : PREF_APPSFLYER_SETUP);
        EditorPrefs.SetBool(ProjectScopedKey(setupKey), false);
        EditorUtility.DisplayDialog("Finz Wizard", $"{sdk.id} was not saved.\n\n{problem}.", "OK");
        return false;
    }

    private void SaveMaxConfiguration(SDKItem sdk)
    {
        if (sdk == null) return;
        if (!EnsureSdkRequiredFields(sdk)) return;
        try
        {
            SaveMaxConfigurationInternal(sdk);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Wizard] Failed saving AppLovin MAX configuration: {ex.Message}");
            if (this != null) EditorUtility.DisplayDialog("Finz Wizard", $"Failed to save AppLovin MAX settings:\n\n{ex.Message}", "OK");
        }
        finally
        {
            if (this != null) Repaint();
        }
    }

    private void SaveMaxConfigurationInternal(SDKItem sdk)
    {
        sdk.sdkKey = (sdk.sdkKey ?? "").Trim();
        sdk.privacyPolicyUrl = (sdk.privacyPolicyUrl ?? "").Trim();
        sdk.admobAppId = (sdk.admobAppId ?? "").Trim();

        string[] guids = AssetDatabase.FindAssets("t:AppLovinSettings");
        string path = guids.Length > 0 ? AssetDatabase.GUIDToAssetPath(guids[0]) : "";

        if (string.IsNullOrEmpty(path))
        {
            var maxSettingsType = GetTypeFromAllAssemblies("AppLovinSettings");
            if (maxSettingsType != null)
            {
                var inst = ScriptableObject.CreateInstance(maxSettingsType);
                string resourcesDir = Path.Combine(Application.dataPath, "MaxSdk/Resources");
                if (!Directory.Exists(resourcesDir)) Directory.CreateDirectory(resourcesDir);
                path = "Assets/MaxSdk/Resources/AppLovinSettings.asset";
                AssetDatabase.CreateAsset(inst, path);
                AssetDatabase.SaveAssets();
            }
        }

        if (!string.IsNullOrEmpty(path))
        {
            var settingsAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (settingsAsset != null)
            {
                var so = new SerializedObject(settingsAsset);
                
                if (!SetProperty(so, "sdkKey", sdk.sdkKey))
                    throw new InvalidOperationException("AppLovinSettings has no 'sdkKey' field - the AppLovin plugin layout may have changed, so the SDK key was not saved.");
                SetProperty(so, "adReviewEnabled", true);
                SetProperty(so, "qualityServiceEnabled", true); // "Enable MAX Ad Review" in the Integration Manager
                
                SetProperty(so, "termsAndPrivacyPolicyFlowSettings.isEnabled", true);
                SetProperty(so, "termsAndPrivacyPolicyFlowSettings.privacyPolicyUrl", sdk.privacyPolicyUrl);
                SetProperty(so, "termsAndPrivacyPolicyFlowSettings.showInGdprRegion", true);
                
                SetProperty(so, "consentFlowSettings.isEnabled", true);
                SetProperty(so, "consentFlowSettings.privacyPolicyUrl", sdk.privacyPolicyUrl);
                
                SetProperty(so, "overrideUserTrackingUsageDescription", false);
                SetProperty(so, "localizeUserTrackingUsageDescription", true);
                
                if (!string.IsNullOrEmpty(sdk.admobAppId))
                {
                    // Only the active platform's field is written; the other platform's ID is left as it was.
                    if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS)
                        SetFirstExistingProperty(so, sdk.admobAppId, "adMobIosAppId", "adMobIOSAppId");
                    else
                        SetFirstExistingProperty(so, sdk.admobAppId, "adMobAndroidAppId");
                }
                
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(settingsAsset);
                AssetDatabase.SaveAssets();
            }
        }

        ApplyAppLovinPrivacySettings(sdk.privacyPolicyUrl);

        DisableMaxVerboseLogging();
        RequestMaxMigrationIfNeeded(manual: false);
        RequestAdapterInstall(manual: false);

        AddScriptingSymbol("USE_MAX");
        if (sdk.enableMaxOpenAds) AddScriptingSymbol("USE_MAX_OPENADS");
        if (sdk.enableMaxThreeTierInter) AddScriptingSymbol("THREE_TIER_INTER");

        sdk.isSetupComplete = true;
        EditorPrefs.SetBool(ProjectScopedKey(PREF_MAX_SETUP), true);
    }

    // AppLovin keeps the Terms & Privacy Policy flow / consent settings in AppLovinInternalSettings
    // (ProjectSettings/AppLovinInternalSettings.json) - not in AppLovinSettings.asset - so they are written
    // through AppLovin's own settings object, exactly as the Integration Manager window does.
    private void ApplyAppLovinPrivacySettings(string privacyPolicyUrl)
    {
        try
        {
            var settingsType = GetTypeFromAllAssemblies("AppLovinInternalSettings");
            var instance = settingsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
            if (instance == null)
            {
                Debug.LogWarning("[Finz Wizard] AppLovin's internal settings are not available yet - the privacy flow was not configured. Save the MAX settings again once MAX has finished importing.");
                return;
            }

            Action<string, object> set = (name, value) =>
            {
                var prop = settingsType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (prop != null && prop.CanWrite) prop.SetValue(instance, value, null);
            };

            set("ConsentFlowEnabled", true);
            if (!string.IsNullOrEmpty(privacyPolicyUrl)) set("ConsentFlowPrivacyPolicyUrl", privacyPolicyUrl);
            else Debug.LogWarning("[Finz Wizard] The Privacy Policy URL is empty - the consent flow is enabled but has no URL to show.");
            set("ShouldShowTermsAndPrivacyPolicyAlertInGDPR", true);
            set("OverrideDefaultUserTrackingUsageDescriptions", false);
            set("UserTrackingUsageLocalizationEnabled", true);

            settingsType.GetMethod("Save", BindingFlags.Public | BindingFlags.Instance)?.Invoke(instance, null);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not apply the AppLovin privacy settings: {(ex.InnerException ?? ex).Message}");
        }
    }

    private void SaveAdMobConfiguration(SDKItem sdk)
    {
        if (sdk == null) return;
        if (!EnsureSdkRequiredFields(sdk)) return;
        try
        {
            SaveAdMobConfigurationInternal(sdk);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Wizard] Failed saving AdMob configuration: {ex.Message}");
            if (this != null) EditorUtility.DisplayDialog("Finz Wizard", $"Failed to save AdMob settings:\n\n{ex.Message}", "OK");
        }
        finally
        {
            if (this != null) Repaint();
        }
    }

    private void SaveAdMobConfigurationInternal(SDKItem sdk)
    {
        sdk.admobAppId = (sdk.admobAppId ?? "").Trim();

        string[] guids = AssetDatabase.FindAssets("t:GoogleMobileAdsSettings");
        string path = guids.Length > 0 ? AssetDatabase.GUIDToAssetPath(guids[0]) : "";

        if (string.IsNullOrEmpty(path))
        {
            var admobSettingsType = GetTypeFromAllAssemblies("GoogleMobileAdsSettings");
            if (admobSettingsType != null)
            {
                var inst = ScriptableObject.CreateInstance(admobSettingsType);
                string resourcesDir = Path.Combine(Application.dataPath, "GoogleMobileAds/Resources");
                if (!Directory.Exists(resourcesDir)) Directory.CreateDirectory(resourcesDir);
                path = "Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset";
                AssetDatabase.CreateAsset(inst, path);
                AssetDatabase.SaveAssets();
            }
        }

        if (!string.IsNullOrEmpty(path))
        {
            var settingsAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (settingsAsset != null)
            {
                var so = new SerializedObject(settingsAsset);
                
                // Only the active platform's field is written; the other platform's ID is left as it was.
                bool idWritten = EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS
                    ? SetFirstExistingProperty(so, sdk.admobAppId, "adMobIOSAppId", "adMobIosAppId", "GoogleMobileAdsIOSAppId")
                    : SetFirstExistingProperty(so, sdk.admobAppId, "adMobAndroidAppId", "GoogleMobileAdsAndroidAppId");
                if (!idWritten)
                    throw new InvalidOperationException("GoogleMobileAdsSettings has no AdMob App ID field - the Google Mobile Ads plugin layout may have changed, so the App ID was not saved.");
                
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(settingsAsset);
                AssetDatabase.SaveAssets();
            }
        }

        AddScriptingSymbol("Admob_Ads");
        AddScriptingSymbol("USE_ADMOB_PAID_EVENT");
        if (sdk.enableAdmobOpenAd) AddScriptingSymbol("USE_ADMOB_OPEN_AD_8_5");

        sdk.isSetupComplete = true;
        EditorPrefs.SetBool(ProjectScopedKey(PREF_ADMOB_SETUP), true);
    }

    private void SaveAppsFlyerConfiguration(SDKItem sdk)
    {
        if (sdk == null) return;
        if (!EnsureSdkRequiredFields(sdk)) return;
        try
        {
            SaveAppsFlyerConfigurationInternal(sdk);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Wizard] Failed saving AppsFlyer configuration: {ex.Message}");
            if (this != null) EditorUtility.DisplayDialog("Finz Wizard", $"Failed to save AppsFlyer settings:\n\n{ex.Message}", "OK");
        }
        finally
        {
            if (this != null) Repaint();
        }
    }

    private void SaveAppsFlyerConfigurationInternal(SDKItem sdk)
    {
        sdk.appsFlyerDevKey = (sdk.appsFlyerDevKey ?? "").Trim();
        sdk.appsFlyerAppId = (sdk.appsFlyerAppId ?? "").Trim();
        // iOS gets the typed App ID; any other platform must keep it empty. (The typed value stays saved in EditorPrefs for when the project is switched back to iOS.)
        string appIdToWrite = EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS ? sdk.appsFlyerAppId : "";

        string[] guids = AssetDatabase.FindAssets("AppsFlyerObject t:Prefab");
        string path = guids.Length > 0 ? AssetDatabase.GUIDToAssetPath(guids[0]) : "";

        if (!string.IsNullOrEmpty(path))
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                MonoBehaviour[] scripts = prefab.GetComponents<MonoBehaviour>();
                foreach (var s in scripts)
                {
                    if (s != null && s.GetType().Name.Contains("AppsFlyerObjectScript"))
                    {
                        var so = new SerializedObject(s);
                        if (!SetProperty(so, "devKey", sdk.appsFlyerDevKey))
                            throw new InvalidOperationException("The AppsFlyer object has no 'devKey' field - the dev key was not saved.");
                        if (!SetProperty(so, "appID", appIdToWrite))
                            throw new InvalidOperationException("The AppsFlyer object has no 'appID' field - the App ID was not saved.");
                        SetProperty(so, "isDebug", false); // debug mode must never ship, on any platform
                        so.ApplyModifiedProperties();
                        EditorUtility.SetDirty(prefab);
                        AssetDatabase.SaveAssets();
                        break;
                    }
                }
            }
        }
        else
        {
            Debug.LogWarning("[Finz Wizard] AppsFlyerObject prefab not found. Is the SDK fully imported?");
        }

        AddScriptingSymbol("USE_APPSFLYER_6_15");

        sdk.isSetupComplete = true;
        EditorPrefs.SetBool(ProjectScopedKey(PREF_APPSFLYER_SETUP), true);
    }

    // Writes the value into the first of the given field names that exists on the object (plugin versions spell them differently).
    private bool SetFirstExistingProperty(SerializedObject so, object value, params string[] propPaths)
    {
        foreach (string propPath in propPaths)
            if (SetProperty(so, propPath, value)) return true;
        return false;
    }

    // Returns false when the field does not exist (or the value type is unsupported), so callers can
    // refuse to report a step as complete when nothing was actually written.
    private bool SetProperty(SerializedObject so, string propPath, object value)
    {
        if (so == null || string.IsNullOrEmpty(propPath)) return false;

        var prop = so.FindProperty(propPath);
        if (prop == null)
        {
            string capitalized = char.ToUpper(propPath[0]) + propPath.Substring(1);
            prop = so.FindProperty(capitalized);
        }

        if (prop == null) return false;

        if (value is bool b) prop.boolValue = b;
        else if (value is string s) prop.stringValue = s;
        else if (value is int i) prop.intValue = i;
        else return false;
        return true;
    }

    // Found types are cached: this is called every editor tick while adapter installs are pending, and each
    // uncached call walks every type in every loaded assembly. Misses are not cached (the type may load later).
    private readonly Dictionary<string, Type> typeLookupCache = new Dictionary<string, Type>();

    private Type GetTypeFromAllAssemblies(string typeName)
    {
        if (typeLookupCache.TryGetValue(typeName, out Type cached) && cached != null) return cached;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try { foreach (var type in assembly.GetTypes()) { if (type.Name == typeName) { typeLookupCache[typeName] = type; return type; } } } catch { }
        }
        return null;
    }

    // --- SAFE FILE WRITES (backup + basic integrity check before touching critical project files) ---

    private static bool IsBalanced(string text, char open, char close)
    {
        int depth = 0;
        foreach (char c in text)
        {
            if (c == open) depth++;
            else if (c == close)
            {
                depth--;
                if (depth < 0) return false;
            }
        }
        return depth == 0;
    }

    private static bool LooksLikeValidJson(string json)
    {
        return !string.IsNullOrWhiteSpace(json) && IsBalanced(json, '{', '}') && IsBalanced(json, '[', ']');
    }

    private static bool LooksLikeValidAndroidManifest(string xml)
    {
        return !string.IsNullOrWhiteSpace(xml)
            && xml.Contains("<manifest")
            && xml.Contains("<application")
            && xml.Contains("</manifest>");
    }

    // Unity's manifest template ships a second launcher <activity> named com.unity3d.player.UnityPlayerGameActivity, preceded by the comment
    // "Used when Application Entry is set to GameActivity, otherwise remove this activity block". Finz projects use Activity, so that
    // block must not be in the manifest. Only that exact activity (and that comment) is matched - nothing else in the manifest is touched.
    // Comments are ignored when looking for the activity, so the comment alone never counts as a hit.
    private static readonly Regex XmlCommentRegex = new Regex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private const string GameActivityNamePattern = @"<activity(?=\s)[^>]*android:name\s*=\s*""com\.unity3d\.player\.UnityPlayerGameActivity""";
    private static readonly Regex GameActivityPresentRegex = new Regex(GameActivityNamePattern, RegexOptions.Compiled);
    private static readonly Regex GameActivityBlockRegex = new Regex(
        @"(?:[ \t]*<!--[^>]*?set to GameActivity[^>]*?-->[ \t]*\r?\n)?[ \t]*" + GameActivityNamePattern + @"[^>]*?(?:/>|>.*?</activity>)[ \t]*\r?\n?",
        RegexOptions.Singleline | RegexOptions.Compiled);

    internal static bool ManifestHasGameActivity(string xml)
    {
        return !string.IsNullOrEmpty(xml) && GameActivityPresentRegex.IsMatch(XmlCommentRegex.Replace(xml, ""));
    }

    internal static string RemoveGameActivityBlock(string xml)
    {
        return GameActivityBlockRegex.Replace(xml, "");
    }

    // Removes the GameActivity <activity> block from Assets/Plugins/Android/AndroidManifest.xml (previous version is backed up
    // to FinzBackup first). Returns true only when the file was changed.
    internal static bool RemoveGameActivityFromManifestFile()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
        if (!File.Exists(path)) return false;

        string xml;
        try { xml = File.ReadAllText(path); }
        catch (Exception ex) { Debug.LogError($"[Finz Wizard] Could not read AndroidManifest.xml: {ex.Message}"); return false; }
        if (!ManifestHasGameActivity(xml)) return false;

        string cleaned = RemoveGameActivityBlock(xml);
        if (ManifestHasGameActivity(cleaned))
        {
            Debug.LogWarning("[Finz Wizard] AndroidManifest.xml has a GameActivity <activity> block in a shape the wizard could not remove safely - please delete it by hand.");
            return false;
        }

        if (!TryWriteCriticalFile(path, cleaned, LooksLikeValidAndroidManifest, "AndroidManifest.xml")) return false;
        AssetDatabase.ImportAsset("Assets/Plugins/Android/AndroidManifest.xml", ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("[Finz Wizard] Removed the GameActivity <activity> block from AndroidManifest.xml (previous version saved under FinzBackup).");
        return true;
    }

    // Backups live in <project>/FinzBackup/<timestamp>/ - outside Assets/, so Unity never imports them - and
    // only the first copy of a path per session is kept, i.e. its state before the wizard touched it.
    private static string s_backupStamp;

    private static bool TryBackupPath(string path)
    {
        try
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string full = Path.GetFullPath(path);
            if (!File.Exists(full) && !Directory.Exists(full)) return true;

            string relative = full.StartsWith(projectRoot) ? full.Substring(projectRoot.Length).TrimStart('/', '\\') : Path.GetFileName(full);
            if (s_backupStamp == null) s_backupStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            string dest = Path.Combine(projectRoot, "FinzBackup", s_backupStamp, relative);
            if (File.Exists(dest) || Directory.Exists(dest)) return true;

            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            if (Directory.Exists(full)) FileUtil.CopyFileOrDirectory(full, dest);
            else File.Copy(full, dest);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not back up '{path}': {ex.Message}");
            return false;
        }
    }

    // Writes a project-critical file (manifest.json / AndroidManifest.xml) only after a basic
    // structural sanity check passes, and backs up the previous version first (see TryBackupPath)
    // so a bad regex transform can never silently brick the file with no way back.
    private static bool TryWriteCriticalFile(string path, string newContent, Func<string, bool> looksValid, string whatFor)
    {
        if (looksValid != null && !looksValid(newContent))
        {
            Debug.LogError($"[Finz Wizard] Refusing to write {whatFor} — the generated content failed a basic integrity check, so no changes were made to avoid corrupting the file. Original left untouched at '{path}'.");
            return false;
        }

        try
        {
            TryBackupPath(path);
            File.WriteAllText(path, newContent);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Finz Wizard] Failed writing {whatFor} at '{path}': {ex.Message}");
            return false;
        }
    }

    // --- PHASE 1-3 CORE CONFIGURATION METHODS ---

    private void ExecuteCleanSequence()
    {
        if (isExecutingClean) return;

        isExecutingClean = true;
        cleanQueuePos = 0;
        cleanFailedIndex = -1;
        cleanError = "";
        foreach (var step in checklist) step.isComplete = false;

        // Sub-steps run across several editor ticks; hold off any script-reload (e.g. from the
        // define-symbol change) until the whole sequence is finished so it can't be cut short.
        if (!s_cleanReloadLocked)
        {
            EditorApplication.LockReloadAssemblies();
            s_cleanReloadLocked = true;
        }

        cleanNextStepAt = EditorApplication.timeSinceStartup + CleanStepDelaySeconds;
        Repaint();
    }

    private static void ReleaseCleanReloadLock()
    {
        if (!s_cleanReloadLocked) return;
        s_cleanReloadLocked = false;
        EditorApplication.UnlockReloadAssemblies();
    }

    private void FinishCleanSequence()
    {
        isExecutingClean = false;
        cleanQueuePos = -1;
        ReleaseCleanReloadLock();
        Repaint();
    }

    // Called every editor update (from MasterStateMachineUpdate): runs the next Clean Slate sub-step
    // once its short delay has elapsed.
    private void TickCleanSequence()
    {
        if (!isExecutingClean || cleanQueuePos < 0) return;
        if (EditorApplication.timeSinceStartup < cleanNextStepAt) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        int idx = cleanQueuePos < CleanStepOrder.Length ? CleanStepOrder[cleanQueuePos] : -1;

        try
        {
            if (idx >= 0)
            {
                switch (idx)
                {
                    case 0: ClearDefineSymbols(); break;
                    case 1: PurgeLegacyFiles(); checklist[2].isComplete = true; break; // also covers "Purge Conflicting Plugins"
                    case 3: DeleteLocalTgzPackages(); break;
                    case 4: ScrubManifestJson(); break;
                    case 5: ConfigureProjectSettings(false); break;
                }
                checklist[idx].isComplete = true;
                cleanQueuePos++;
                cleanNextStepAt = EditorApplication.timeSinceStartup + CleanStepDelaySeconds;
                Repaint();
                return;
            }

            EditorPrefs.SetBool(ProjectScopedKey(PREF_CLEAN_DONE), true);

            AssetDatabase.Refresh();
            UnityEditor.PackageManager.Client.Resolve();
            CheckInstalledPackages();
            CheckInstalledPermissions();
            CheckInstalledTemplates();
            FinishCleanSequence();
        }
        catch (Exception ex)
        {
            cleanFailedIndex = idx >= 0 ? idx : checklist.Count - 1;
            cleanError = $"Clean Slate failed on \"{checklist[cleanFailedIndex].title}\": {ex.Message}";
            Debug.LogError($"[Finz Wizard] Clean Slate sequence failed partway through: {ex.Message}");
            FinishCleanSequence();
            // An automated run must stop here instead of carrying on to the next phase.
            if (IsAutoRunning()) AbortAutomation(cleanError);
        }
    }

    private async void StartPackageImportAsync()
    {
        if (packageChecklist == null) return;
        var selected = packageChecklist.Where(p => p.isSelected && !p.isInstalled).ToList();
        if (selected.Count == 0) return;

        pkgBatchTotal = selected.Count;
        pkgBatchDone = 0;

        string packagesPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/Custom/"));
        if (!Directory.Exists(packagesPath)) Directory.CreateDirectory(packagesPath);

        List<string> successfullyDownloadedPackages = new List<string>();
        
        try
        {
            isInstallingPackages = true;
            foreach (var pkg in selected)
            {
                if (this == null) return; 

                currentDownloadId = pkg.id;
                downloadProgress = 0f;
                Repaint();

                if (string.IsNullOrEmpty(pkg.selectedVersion))
                {
                    Debug.LogWarning($"[Finz Wizard] No version available for package '{pkg.id}' - skipped.");
                    pkgBatchDone++;
                    continue;
                }

                string tgzPath = Path.Combine(packagesPath, $"{pkg.id}.tgz");
                try { if (File.Exists(tgzPath)) File.Delete(tgzPath); } catch { }

                using (UnityWebRequest req = UnityWebRequest.Get(GetPackageDownloadUrl(pkg)))
                {
                    req.timeout = 600;
                    req.downloadHandler = new DownloadHandlerFile(tgzPath, true);
                    var operation = req.SendWebRequest();

                    while (!operation.isDone)
                    {
                        if (this == null) return; 
                        downloadProgress = req.downloadProgress;
                        Repaint();
                        await Task.Delay(20);
                    }

                    if (req.result == UnityWebRequest.Result.Success && FinzGoogleRegistry.LooksLikeGzip(tgzPath))
                    {
                        successfullyDownloadedPackages.Add(pkg.id);
                    }
                    else
                    {
                        Debug.LogWarning($"[Finz Wizard] Download for package '{pkg.id}' v{pkg.selectedVersion} did not produce a valid file — it will not be registered in manifest.json.");
                    }
                }
                pkgBatchDone++;
            }

            if (this == null) return; 
            InjectPackagesIntoManifest(successfullyDownloadedPackages);
        }
        finally
        {
            isInstallingPackages = false;
            pkgBatchTotal = 0;
            pkgBatchDone = 0;
            Repaint();
        }
    }

    private void InjectPackagesIntoManifest(List<string> packagesToInject)
    {
        if (packagesToInject == null || packagesToInject.Count == 0) return;

        string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        if (File.Exists(manifestPath))
        {
            string json;
            try { json = File.ReadAllText(manifestPath); }
            catch (Exception ex) { Debug.LogError($"[Finz Wizard] Could not read manifest.json: {ex.Message}"); return; }

            foreach (string packageId in packagesToInject)
            {
                string dependencyEntry = $"\"{packageId}\": \"file:Custom/{packageId}.tgz\"";

                if (!json.Contains($"\"{packageId}\""))
                {
                    Match match = Regex.Match(json, @"\""dependencies\""\s*:\s*\{");
                    if (match.Success)
                    {
                        int insertIndex = match.Index + match.Length;
                        json = json.Insert(insertIndex, $"\n    {dependencyEntry},");
                    }
                    else
                    {
                        Debug.LogWarning($"[Finz Wizard] Could not find a \"dependencies\" block in manifest.json — '{packageId}' was downloaded but not registered. Add it manually if needed.");
                    }
                }
            }

            json = Regex.Replace(json, @",\s*,", ",");
            json = Regex.Replace(json, @",(\s*})", "$1", RegexOptions.Multiline);

            TryWriteCriticalFile(manifestPath, json, LooksLikeValidJson, "Packages/manifest.json");
        }

        AssetDatabase.Refresh();
        UnityEditor.PackageManager.Client.Resolve();
        CheckInstalledPackages();
        ApplyDynamicScriptingSymbols();
    }

    private void InjectPermissions()
    {
        if (permissionChecklist == null || !UsesAndroidTemplates) return;
        string androidManifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "Plugins/Android/AndroidManifest.xml"));
        if (!File.Exists(androidManifestPath)) return;
        RemoveGameActivityFromManifestFile();

        string xml;
        try { xml = File.ReadAllText(androidManifestPath); }
        catch (Exception ex) { Debug.LogError($"[Finz Wizard] Could not read AndroidManifest.xml: {ex.Message}"); return; }

        bool changed = false;
        bool missingApplicationTag = false;

        foreach (var perm in permissionChecklist)
        {
            if (perm.isSelected && !perm.isInstalled)
            {
                if (!xml.Contains($"\"{perm.id}\""))
                {
                    string permissionNode = $"<uses-permission android:name=\"{perm.id}\" />";
                    int appIndex = xml.IndexOf("<application");
                    if (appIndex != -1)
                    {
                        xml = xml.Insert(appIndex, permissionNode + "\n    ");
                        changed = true;
                    }
                    else
                    {
                        missingApplicationTag = true;
                    }
                }
            }
        }

        if (missingApplicationTag)
        {
            Debug.LogWarning("[Finz Wizard] AndroidManifest.xml has no <application> tag — could not inject one or more permissions. Regenerate the manifest template (Phase 2) and try again.");
        }

        if (changed)
        {
            if (TryWriteCriticalFile(androidManifestPath, xml, LooksLikeValidAndroidManifest, "AndroidManifest.xml"))
            {
                AssetDatabase.Refresh();
                CheckInstalledPermissions();
            }
        }
    }

    // "Compression Method" under Build Profiles > iOS > Platform Settings. EditorUserBuildSettings.Get/SetCompressionType and the
    // UnityEditor.Compression enum are internal, so they are reached through reflection (also used by the Publishing Checklist).
    private static readonly BindingFlags CompressionApiFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // "Default", "LZ4" or "LZ4HC"; null when Unity's API for it could not be reached.
    internal static string GetIosCompressionMethod()
    {
        try
        {
            var get = typeof(EditorUserBuildSettings).GetMethod("GetCompressionType", CompressionApiFlags, null, new[] { typeof(BuildTargetGroup) }, null);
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

    internal static bool SetIosCompressionToLz4Hc()
    {
        try
        {
            var set = typeof(EditorUserBuildSettings).GetMethod("SetCompressionType", CompressionApiFlags);
            if (set == null) return false;
            object lz4Hc = Enum.Parse(set.GetParameters()[1].ParameterType, "Lz4HC");
            set.Invoke(null, new object[] { BuildTargetGroup.iOS, lz4Hc });
            return GetIosCompressionMethod() == "LZ4HC";
        }
        catch (Exception) { return false; }
    }

    private void ConfigureProjectSettings(bool enableTemplates = true)
    {
        ApplyEdmSettings();

        // iOS projects must build with LZ4HC compression (the Publishing Checklist verifies this).
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS)
        {
            if (!SetIosCompressionToLz4Hc())
                Debug.LogWarning("[Finz Wizard] Could not set the iOS Compression Method to LZ4HC - set it manually in File > Build Profiles > iOS.");

            // Player Settings > Other Settings > "Multithreaded Rendering" must be off on iOS.
            PlayerSettings.SetMobileMTRendering(UnityEditor.Build.NamedBuildTarget.iOS, false);

            // Player Settings > Resolution and Presentation > "Hide home button on iPhone X" must be on.
            PlayerSettings.iOS.hideHomeButton = true;
        }

        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25; 
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;            
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
        PlayerSettings.stripEngineCode = false; // "Strip Engine Code" must be off (the Publishing Checklist verifies this)
        PlayerSettings.runInBackground = true;  // "Run Without Focus" must be on (the Publishing Checklist verifies this)
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation; // "Default Orientation" = Auto Rotation (the Publishing Checklist verifies this)
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;          // "Fullscreen Mode" = Fullscreen Window (the Publishing Checklist verifies this)

        var allPlayerSettings = Resources.FindObjectsOfTypeAll<PlayerSettings>();
        if (allPlayerSettings.Length == 0)
        {
            Debug.LogWarning("[Finz Wizard] Could not locate the PlayerSettings object via Resources.FindObjectsOfTypeAll — skipping the androidApplicationEntry/minify tweaks (everything else in this step still applied).");
        }
        else
        {
            var playerSettingsObj = new SerializedObject(allPlayerSettings[0]);
            // androidApplicationEntry is a [Flags] enum: Activity = 1, GameActivity = 2. A value of
            // 0 means neither checkbox is selected, which Unity's own Player Settings inspector
            // rejects ("At least one application entry has to be selected") — must force Activity (1).
            var appEntry = playerSettingsObj.FindProperty("androidApplicationEntry");
            if (appEntry != null) appEntry.intValue = 1;

            var minifyRel = playerSettingsObj.FindProperty("AndroidMinifyRelease");
            if (minifyRel != null) minifyRel.boolValue = false;

            var minifyDebug = playerSettingsObj.FindProperty("AndroidMinifyDebug");
            if (minifyDebug != null) minifyDebug.boolValue = false;

            playerSettingsObj.ApplyModifiedProperties();
        }

        // Property names exactly as serialized in ProjectSettings.asset (the "Custom ... Template" toggles).
        string[] customTemplateProps = {
            "useCustomMainManifest", "useCustomLauncherManifest",
            "useCustomMainGradleTemplate", "useCustomLauncherGradleManifest",
            "useCustomBaseGradleTemplate", "useCustomGradlePropertiesTemplate",
            "useCustomGradleSettingsTemplate"
        };

        UnityEngine.Object templateSettings = allPlayerSettings.Length > 0 ? allPlayerSettings[0] : null;
        if (templateSettings == null && File.Exists("ProjectSettings/ProjectSettings.asset"))
        {
            var projectSettingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (projectSettingsAssets.Length > 0) templateSettings = projectSettingsAssets[0];
        }

        if (templateSettings == null)
        {
            Debug.LogWarning("[Finz Wizard] Could not load the PlayerSettings object — skipping the custom Gradle template toggle step.");
        }
        else
        {
            var projectSettingsObj = new SerializedObject(templateSettings);
            foreach (string propName in customTemplateProps)
            {
                var prop = projectSettingsObj.FindProperty(propName);
                if (prop == null) Debug.LogWarning($"[Finz Wizard] Player setting '{propName}' was not found — it was left unchanged.");
                else prop.boolValue = enableTemplates;
            }
            projectSettingsObj.ApplyModifiedProperties();
        }

        AssetDatabase.SaveAssets();
    }

    // External Dependency Manager keeps its settings in ProjectSettings/GvhProjectSettings.xml. Set them
    // through EDM's own SettingsDialog so the running Editor picks them up; fall back to the XML file.
    private void ApplyEdmSettings()
    {
        var edmValues = new (string property, string xmlKey, bool value)[]
        {
            ("UseGradleDaemon", "GooglePlayServices.UseGradleDaemon", true),
            ("EnableAutoResolution", "GooglePlayServices.AutoResolverEnabled", false),
            ("AutoResolveOnBuild", "GooglePlayServices.AutoResolveOnBuild", false),
            ("InstallAndroidPackages", "GooglePlayServices.AndroidPackageInstallationEnabled", true),
        };

        Type dialogType = null;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try { dialogType = assembly.GetType("GooglePlayServices.SettingsDialog"); } catch { }
            if (dialogType != null) break;
        }

        var unsetKeys = new List<(string xmlKey, bool value)>();
        foreach (var item in edmValues)
        {
            var prop = dialogType?.GetProperty(item.property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (prop != null && prop.CanWrite)
            {
                try { prop.SetValue(null, item.value, null); continue; }
                catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not set EDM setting {item.property}: {ex.Message}"); }
            }
            unsetKeys.Add((item.xmlKey, item.value));
        }

        if (unsetKeys.Count == 0) return;

        try
        {
            string xmlPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../ProjectSettings/GvhProjectSettings.xml"));
            if (!File.Exists(xmlPath)) return;

            string xml = File.ReadAllText(xmlPath);
            foreach (var (xmlKey, value) in unsetKeys)
            {
                string valueText = value ? "True" : "False";
                string pattern = $@"(<projectSetting\s+name=""{Regex.Escape(xmlKey)}""\s+value="")(True|False)("")";
                if (Regex.IsMatch(xml, pattern)) xml = Regex.Replace(xml, pattern, "${1}" + valueText + "${3}");
                else xml = xml.Replace("</projectSettings>", $"  <projectSetting name=\"{xmlKey}\" value=\"{valueText}\" />\n</projectSettings>");
            }
            File.WriteAllText(xmlPath, xml);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Could not update GvhProjectSettings.xml: {ex.Message}");
        }
    }

    private string GetAndroidEnginePath()
    {
        try
        {
            // Unity's own lookup — correct for Hub installs on macOS (module sits beside Unity.app) and Windows.
            string apiPath = BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None);
            if (!string.IsNullOrEmpty(apiPath) && Directory.Exists(apiPath))
            {
                if (Directory.Exists(Path.Combine(apiPath, "Apk"))) return apiPath;
                string nested = Path.Combine(apiPath, "AndroidPlayer");
                if (Directory.Exists(Path.Combine(nested, "Apk"))) return nested;
            }

            string path1 = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer");
            if (Directory.Exists(path1)) return path1;

            var appParent = Directory.GetParent(EditorApplication.applicationPath);
            if (appParent != null)
            {
                string path2 = Path.Combine(appParent.FullName, "PlaybackEngines/AndroidPlayer");
                if (Directory.Exists(path2)) return path2;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Finz Wizard] Error locating AndroidPlayer installation directory: {ex.Message}");
        }

        return "";
    }

    private void EnsureCustomTemplatesExist()
    {
        string pluginsAndroidPath = Path.Combine(Application.dataPath, "Plugins/Android");
        if (!Directory.Exists(pluginsAndroidPath)) Directory.CreateDirectory(pluginsAndroidPath);

        string enginePath = GetAndroidEnginePath();
        if (string.IsNullOrEmpty(enginePath))
        {
            Debug.LogError("[Finz Wizard] Could not locate AndroidPlayer installation directory to copy templates. Please verify your Android Build Support installation.");
            return;
        }

        Dictionary<string, string> templatePaths = new Dictionary<string, string>
        {
            { "AndroidManifest.xml", "Apk/UnityManifest.xml|Apk/AndroidManifest.xml" }, // Unity 6 names the template UnityManifest.xml
            { "LauncherManifest.xml", "Apk/LauncherManifest.xml" },
            { "launcherTemplate.gradle", "Tools/GradleTemplates/launcherTemplate.gradle" },
            { "baseProjectTemplate.gradle", "Tools/GradleTemplates/baseProjectTemplate.gradle" },
            { "mainTemplate.gradle", "Tools/GradleTemplates/mainTemplate.gradle" },
            { "gradleTemplate.properties", "Tools/GradleTemplates/gradleTemplate.properties" },
            { "settingsTemplate.gradle", "Tools/GradleTemplates/settingsTemplate.gradle" }
        };

        foreach (var kvp in templatePaths)
        {
            string dest = Path.Combine(pluginsAndroidPath, kvp.Key);
            if (!File.Exists(dest))
            {
                try
                {
                    string[] candidates = kvp.Value.Split('|');
                    string exactPath = candidates.Select(c => Path.Combine(enginePath, c)).FirstOrDefault(File.Exists);
                    if (exactPath != null)
                    {
                        File.Copy(exactPath, dest);
                    }
                    else
                    {
                        string[] foundFiles = Directory.GetFiles(enginePath, Path.GetFileName(candidates[0]), SearchOption.AllDirectories);
                        if (foundFiles.Length > 0) File.Copy(foundFiles[0], dest);
                        else Debug.LogWarning($"[Finz Wizard] Could not find template '{kvp.Key}' anywhere under '{enginePath}' — skipping it.");
                    }
                }
                catch (Exception ex)
                {
                    // One missing/locked template shouldn't stop the rest from being generated.
                    Debug.LogWarning($"[Finz Wizard] Failed to generate template '{kvp.Key}': {ex.Message}");
                }
            }

            if (File.Exists(dest))
            {
                AssetDatabase.ImportAsset("Assets/Plugins/Android/" + kvp.Key, ImportAssetOptions.ForceSynchronousImport);
            }
        }

        RemoveGameActivityFromManifestFile();
        ConfigureProjectSettings(true);
    }

    private void ApplyDynamicScriptingSymbols()
    {
        if (packageChecklist == null) return;
        string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        if (!File.Exists(manifestPath)) return;

        string json;
        try { json = File.ReadAllText(manifestPath); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not read manifest.json to apply scripting symbols: {ex.Message}"); return; }

        List<string> activePackages = new List<string>();
        foreach (var pkg in packageChecklist) if (json.Contains($"\"{pkg.id}\"")) activePackages.Add(pkg.id);

        BuildTargetGroup[] targetGroups = { BuildTargetGroup.Android, BuildTargetGroup.iOS, BuildTargetGroup.Standalone };
        Dictionary<string, string> packageToSymbol = new Dictionary<string, string>
        {
            { "com.google.firebase.remote-config", "USE_REMOTE_CONFIG" },
            { "com.google.firebase.analytics", "USE_FIREBASE" },
            { "com.google.firebase.crashlytics", "USE_CRASHLYTICS" },
            { "com.google.play.review", "SHOW_NATIVE_RATE" }
        };

        foreach (var group in targetGroups)
        {
            string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
            List<string> symbols = defines.Split(';').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
            bool modified = false;

            foreach (var kvp in packageToSymbol)
            {
                if (activePackages.Contains(kvp.Key) && !symbols.Contains(kvp.Value))
                {
                    symbols.Add(kvp.Value);
                    modified = true;
                }
            }
            if (modified) PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", symbols));
        }
    }

    private void ClearDefineSymbols()
    {
        BuildTargetGroup[] targetGroups = { BuildTargetGroup.Android, BuildTargetGroup.iOS, BuildTargetGroup.Standalone };
        foreach (var group in targetGroups)
        {
            string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
            List<string> symbols = defines.Split(';').Select(s => s.Trim()).ToList();
            bool modified = false;
            foreach (var sym in pluginSymbols) if (symbols.Remove(sym)) modified = true;
            if (modified) PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", symbols));
        }
    }

    private void PurgeLegacyFiles()
    {
        List<string> pathsToDelete = new List<string>();
        foreach (string folder in rootCleanupFolders)
        {
            string targetFolder = Path.Combine(Application.dataPath, folder);
            if (Directory.Exists(targetFolder)) pathsToDelete.Add(targetFolder);
        }

        string androidDir = Path.Combine(Application.dataPath, "Plugins/Android");
        if (Directory.Exists(androidDir))
        {
            try
            {
                foreach (var entry in Directory.GetFileSystemEntries(androidDir))
                {
                    string nameWithoutExt = Path.GetFileNameWithoutExtension(entry);
                    string fileName = Path.GetFileName(entry);
                    if (fileName.Contains("ANRSupervisor") || fileName.EndsWith(".meta")) continue;
                    if (androidCleanupItems.Any(item => nameWithoutExt.Equals(item, StringComparison.OrdinalIgnoreCase) || fileName.StartsWith(item, StringComparison.OrdinalIgnoreCase)))
                        pathsToDelete.Add(entry);
                }
            }
            catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not scan '{androidDir}' for legacy files: {ex.Message}"); }
        }

        string iosDir = Path.Combine(Application.dataPath, "Plugins/iOS");
        if (Directory.Exists(iosDir))
        {
            try
            {
                foreach (var entry in Directory.GetFileSystemEntries(iosDir))
                {
                    string nameWithoutExt = Path.GetFileNameWithoutExtension(entry);
                    string fileName = Path.GetFileName(entry);
                    if (fileName.EndsWith(".meta")) continue;
                    if (iosCleanupItems.Any(item => nameWithoutExt.Equals(item, StringComparison.OrdinalIgnoreCase) || fileName.StartsWith(item, StringComparison.OrdinalIgnoreCase)))
                        pathsToDelete.Add(entry);
                }
            }
            catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not scan '{iosDir}' for legacy files: {ex.Message}"); }
        }

        foreach (string path in pathsToDelete)
        {
            string normalizedPath = path.Replace("\\", "/");
            if (normalizedPath.Contains("/_AdsData/") || normalizedPath.Contains("ANRSupervisor")) continue;

            // Never delete something that could not be copied to FinzBackup first.
            if (!TryBackupPath(path))
            {
                Debug.LogWarning($"[Finz Wizard] Skipped deleting '{path}' because it could not be backed up.");
                continue;
            }

            try
            {
                FileUtil.DeleteFileOrDirectory(path);
                if (File.Exists(path + ".meta")) File.Delete(path + ".meta");
            }
            catch (Exception ex)
            {
                // One locked/in-use file (e.g. held by an external process or AV scan)
                // shouldn't abort cleanup of everything else in the list.
                Debug.LogWarning($"[Finz Wizard] Could not delete '{path}' during cleanup: {ex.Message}");
            }
        }

        if (s_backupStamp != null) Debug.Log($"[Finz Wizard] Everything removed by Clean Slate was copied to the project's FinzBackup/{s_backupStamp} folder first.");
    }

    private void DeleteLocalTgzPackages()
    {
        string packagesCustomPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/Custom"));
        if (!Directory.Exists(packagesCustomPath)) return;

        string[] tgzFiles;
        try { tgzFiles = Directory.GetFiles(packagesCustomPath, "*.tgz", SearchOption.AllDirectories); }
        catch (Exception ex) { Debug.LogWarning($"[Finz Wizard] Could not scan '{packagesCustomPath}' for .tgz files: {ex.Message}"); return; }

        foreach (var file in tgzFiles) try { File.Delete(file); } catch { /* best-effort cleanup; a leftover stale .tgz is harmless */ }
    }

    private void ScrubManifestJson()
    {
        string manifestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Packages/manifest.json"));
        if (!File.Exists(manifestPath)) return;

        string json;
        try { json = File.ReadAllText(manifestPath); }
        catch (Exception ex) { Debug.LogError($"[Finz Wizard] Could not read manifest.json: {ex.Message}"); return; }

        json = Regex.Replace(json, @"\{\s*""name""\s*:\s*""package\.openupm\.com""[^}]+\}\s*,?", "", RegexOptions.Multiline);
        json = Regex.Replace(json, @"\{\s*""name""\s*:\s*""AppLovin MAX Unity""[^}]+\}\s*,?", "", RegexOptions.Multiline);
        json = Regex.Replace(json, @"""scopedRegistries""\s*:\s*\[\s*\]\s*,?", "", RegexOptions.Multiline);

        var lines = json.Split('\n').ToList();
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string lineLower = lines[i].ToLower();
            if (packageKeywordsToRemove.Any(keyword => lineLower.Contains(keyword)) || lineLower.Contains("\"file:custom/")) lines.RemoveAt(i);
        }

        json = string.Join("\n", lines);
        json = Regex.Replace(json, @",(\s*})", "$1", RegexOptions.Multiline);
        json = Regex.Replace(json, @",(\s*])", "$1", RegexOptions.Multiline);
        TryWriteCriticalFile(manifestPath, json, LooksLikeValidJson, "Packages/manifest.json");
    }
}