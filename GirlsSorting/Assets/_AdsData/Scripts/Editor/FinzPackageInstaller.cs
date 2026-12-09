using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using System.Collections;
using System.IO;
using Unity.EditorCoroutines.Editor;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Shared by the Packages Manager and the Auto Setup wizard: where the Google packages come from, how the
/// available versions are read from https://developers.google.com/unity/archive, and where the chosen
/// versions are remembered (so both windows agree).
/// </summary>
public static class FinzGoogleRegistry
{
    public const string ArchiveUrl = "https://developers.google.com/unity/archive";
    public const string RegistryBase = "https://dl.google.com/games/registry/unity";
    public const string FetchedSessionKey = "FinzPkg_VersionsFetchedThisSession";
    public const string CachePrefix = "FinzPkg_Versions_";
    public const string SelectedPrefix = "FinzPkg_Selected_";

    // Used until the archive page has been read (or when it can't be reached).
    private static readonly Dictionary<string, string[]> fallbacks = new Dictionary<string, string[]>
    {
        { "com.google.external-dependency-manager", new[] { "1.2.190", "1.2.189", "1.2.188" } },
        { "com.google.android.appbundle", new[] { "1.9.0", "1.8.0", "1.7.0" } },
        { "com.google.play.common", new[] { "1.9.2", "1.9.1", "1.9.0" } },
        { "com.google.play.core", new[] { "1.8.5", "1.8.4", "1.8.3" } },
        { "com.google.play.review", new[] { "1.8.3", "1.8.2", "1.8.1" } },
        { "com.google.firebase.app", new[] { "13.17.0", "13.16.0", "13.15.0" } },
        { "com.google.firebase.analytics", new[] { "13.17.0", "13.16.0", "13.15.0" } },
        { "com.google.firebase.remote-config", new[] { "13.17.0", "13.16.0", "13.15.0" } },
        { "com.google.firebase.crashlytics", new[] { "13.17.0", "13.16.0", "13.15.0" } },
        { "com.google.firebase.messaging", new[] { "13.17.0", "13.16.0", "13.15.0" } }
    };

    public static string UrlFor(string name, string version)
    {
        return RegistryBase + "/" + name + "/" + name + "-" + version + ".tgz";
    }

    public static bool IsFirebase(string name)
    {
        return name != null && name.StartsWith("com.google.firebase.");
    }

    public static string[] Fallback(string name)
    {
        string[] list;
        return fallbacks.TryGetValue(name, out list) ? list : new string[0];
    }

    public static int CompareVersions(string a, string b)
    {
        Version va, vb;
        string ca = (a ?? "").Split('-')[0];
        string cb = (b ?? "").Split('-')[0];
        if (Version.TryParse(ca, out va) && Version.TryParse(cb, out vb))
        {
            int c = va.CompareTo(vb);
            if (c != 0) return c;
            // same numbers: a pre-release ("-preview") is older than the release
            bool aPre = (a ?? "").Contains("-"), bPre = (b ?? "").Contains("-");
            if (aPre == bPre) return string.CompareOrdinal(a, b);
            return aPre ? -1 : 1;
        }
        return string.CompareOrdinal(a, b);
    }

    public static List<string> ParseVersions(string html, string name)
    {
        var found = new HashSet<string>();
        if (string.IsNullOrEmpty(html)) return new List<string>();

        string pattern = "registry/unity/" + Regex.Escape(name) + "/" + Regex.Escape(name) + @"-(\d+\.\d+\.\d+(?:-[0-9A-Za-z.\-]+?)?)\.tgz";
        foreach (Match m in Regex.Matches(html, pattern)) found.Add(m.Groups[1].Value);
        return found.ToList();
    }

    public static List<string> LoadCachedVersions(string name)
    {
        string cached = EditorPrefs.GetString(CachePrefix + name, "");
        return string.IsNullOrEmpty(cached) ? Fallback(name).ToList() : cached.Split(';').ToList();
    }

    public static void SaveCachedVersions(string name, IEnumerable<string> versions)
    {
        EditorPrefs.SetString(CachePrefix + name, string.Join(";", versions.ToArray()));
    }

    public static string GetSavedSelection(string name)
    {
        return EditorPrefs.GetString(SelectedPrefix + name, "");
    }

    public static void SaveSelection(string name, string version)
    {
        EditorPrefs.SetString(SelectedPrefix + name, version ?? "");
    }

    public static bool LooksLikeGzip(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 1024) return false;
            using (var stream = File.OpenRead(path))
            {
                return stream.ReadByte() == 0x1f && stream.ReadByte() == 0x8b;
            }
        }
        catch { return false; }
    }
}

/// <summary>
/// Finz > Packages Manager. Downloads the Firebase / Google Play / External Dependency Manager UPM
/// packages straight from Google's official registry (the files listed on
/// https://developers.google.com/unity/archive), lets the developer pick the version of each one,
/// and registers them in Packages/manifest.json as local tarballs (file:Custom/&lt;name&gt;.tgz).
///
/// Compatibility with the Auto Setup wizard: files are still saved as Packages/Custom/&lt;name&gt;.tgz and
/// referenced as "&lt;name&gt;": "file:Custom/&lt;name&gt;.tgz" - exactly what the wizard writes and detects.
/// </summary>
public class FinzPackageInstaller : EditorWindow
{
    private const string ArchiveUrl = FinzGoogleRegistry.ArchiveUrl;
    private const string VersionsFetchedSessionKey = FinzGoogleRegistry.FetchedSessionKey;
    private const string VersionsCachePrefix = FinzGoogleRegistry.CachePrefix;
    private const string SelectedVersionPrefix = FinzGoogleRegistry.SelectedPrefix;

    private class PackageInfo
    {
        public string name;
        public bool isFirebase;
        public string[] fallbackVersions;               // used until / unless the archive page can be read
        public List<string> versions = new List<string>(); // newest first
        public string[] versionsArray = new string[0];
        public string selected;

        public PackageInfo(string name, bool isFirebase, params string[] fallbackVersions)
        {
            this.name = name;
            this.isFirebase = isFirebase;
            this.fallbackVersions = fallbackVersions;
        }

        public string UrlFor(string version)
        {
            return FinzGoogleRegistry.UrlFor(name, version);
        }
    }

    private List<PackageInfo> packages = new List<PackageInfo>
    {
        new PackageInfo("com.google.external-dependency-manager", false),
        new PackageInfo("com.google.android.appbundle", false),
        new PackageInfo("com.google.play.common", false),
        new PackageInfo("com.google.play.core", false),
        new PackageInfo("com.google.play.review", false),
        new PackageInfo("com.google.firebase.app", true),
        new PackageInfo("com.google.firebase.analytics", true),
        new PackageInfo("com.google.firebase.remote-config", true),
        new PackageInfo("com.google.firebase.crashlytics", true),
        new PackageInfo("com.google.firebase.messaging", true)
    };

    private HashSet<string> installedPackages = new HashSet<string>();
    private Dictionary<string, string> installedVersions = new Dictionary<string, string>();

    private float downloadProgress = 0f;
    private string status = "";
    private string versionsStatus = "";
    private bool isDownloading = false;
    private bool isFetchingVersions = false;
    private Vector2 scrollPos;
    private double lastVersionCheckTime = 0;
    private double refreshInstalledVersionsUntil = 0; // after an install, re-read versions while Unity resolves the package

    [MenuItem("Finz/Packages Manager")]
    public static void ShowWindow()
    {
        var window = GetWindow<FinzPackageInstaller>("Finz Packages");
        window.minSize = new Vector2(640, 400);
        window.EnsureNoEmptyScopes();
    }

    // --- AUTO-FIX FOR MANIFEST ERROR ---
    private void EnsureNoEmptyScopes()
    {
        string manifestPath = Path.Combine(Application.dataPath, "../Packages/manifest.json");
        if (!File.Exists(manifestPath)) return;

        string json = File.ReadAllText(manifestPath);
        // Automatically find empty arrays and inject a dummy scope to satisfy Unity's strict parser
        string fixedJson = Regex.Replace(json, @"\""scopes\""\s*:\s*\[\s*\]", "\"scopes\": [\n        \"com.finz.dummy\"\n      ]");

        if (json != fixedJson)
        {
            File.WriteAllText(manifestPath, fixedJson);
            AssetDatabase.Refresh();
            Debug.Log("[Installer] Auto-repaired empty scopes in manifest.json to clear registry errors.");
        }
    }

    private void OnEnable()
    {
        EnsureNoEmptyScopes();
        LoadInstalledPackages();
        LoadCachedVersions();

        // The archive page is read once per Editor session (or on demand with "Refresh Versions").
        if (!SessionState.GetBool(VersionsFetchedSessionKey, false))
        {
            EditorCoroutineUtility.StartCoroutine(FetchVersionsFromArchive(), this);
        }
    }

    private void Update()
    {
        if (isDownloading) return;

        if (EditorApplication.timeSinceStartup - lastVersionCheckTime > 1.5)
        {
            lastVersionCheckTime = EditorApplication.timeSinceStartup;
            bool needsRepaint = false;

            bool refreshAll = EditorApplication.timeSinceStartup < refreshInstalledVersionsUntil;

            foreach (var pkgName in installedPackages.ToList())
            {
                // Built-in modules never exist in Library/PackageCache - skip them instead of re-scanning the folder for each, every tick.
                if (pkgName.StartsWith("com.unity.modules.")) continue;

                if (refreshAll || !installedVersions.ContainsKey(pkgName) || installedVersions[pkgName] == "-")
                {
                    string ver = FetchVersionFromLocalFiles(pkgName);
                    string previous;
                    installedVersions.TryGetValue(pkgName, out previous);
                    if (ver != "-" && ver != previous)
                    {
                        installedVersions[pkgName] = ver;
                        needsRepaint = true;
                    }
                }
            }

            if (needsRepaint) Repaint();
        }
    }

    #region Versions (read from Google's archive page)

    private static int CompareVersions(string a, string b)
    {
        return FinzGoogleRegistry.CompareVersions(a, b);
    }

    private void ApplyVersions(PackageInfo pkg, IEnumerable<string> found)
    {
        var list = found.Where(v => !string.IsNullOrEmpty(v)).Distinct().ToList();

        // Keep a custom/older installed version selectable even if it isn't on the archive page.
        string installed;
        if (installedVersions.TryGetValue(pkg.name, out installed) && installed != "-" && !list.Contains(installed))
            list.Add(installed);

        list.Sort((a, b) => CompareVersions(b, a)); // newest first
        pkg.versions = list;
        pkg.versionsArray = list.ToArray();

        string saved = EditorPrefs.GetString(SelectedVersionPrefix + pkg.name, "");
        if (!string.IsNullOrEmpty(pkg.selected) && list.Contains(pkg.selected)) { /* keep current choice */ }
        else if (installed != null && installed != "-" && list.Contains(installed)) pkg.selected = installed;
        else if (!string.IsNullOrEmpty(saved) && list.Contains(saved)) pkg.selected = saved;
        else pkg.selected = list.Count > 0 ? list[0] : null;
    }

    private void LoadCachedVersions()
    {
        foreach (var pkg in packages)
        {
            string cached = EditorPrefs.GetString(VersionsCachePrefix + pkg.name, "");
            var list = string.IsNullOrEmpty(cached) ? pkg.fallbackVersions.ToList() : cached.Split(';').ToList();
            ApplyVersions(pkg, list);
        }
        if (string.IsNullOrEmpty(versionsStatus)) versionsStatus = "Using saved version lists. Click Refresh Versions to read the latest from Google.";
    }

    private IEnumerator FetchVersionsFromArchive()
    {
        if (isFetchingVersions) yield break;
        isFetchingVersions = true;
        versionsStatus = "Reading versions from developers.google.com/unity/archive ...";
        Repaint();

        UnityWebRequest www = UnityWebRequest.Get(ArchiveUrl);
        www.SetRequestHeader("User-Agent", "Mozilla/5.0");
        www.timeout = 60;
        var op = www.SendWebRequest();
        while (!op.isDone) yield return null;

        if (www.result != UnityWebRequest.Result.Success)
        {
            versionsStatus = "Could not reach the Google archive page (" + www.error + ") - using saved version lists.";
            isFetchingVersions = false;
            www.Dispose();
            Repaint();
            yield break;
        }

        string html = www.downloadHandler.text;
        www.Dispose();

        int updated = 0;
        foreach (var pkg in packages)
        {
            var found = FinzGoogleRegistry.ParseVersions(html, pkg.name);

            if (found.Count > 0)
            {
                ApplyVersions(pkg, found);
                FinzGoogleRegistry.SaveCachedVersions(pkg.name, found);
                updated++;
            }
        }

        if (updated > 0)
        {
            SessionState.SetBool(VersionsFetchedSessionKey, true);
            versionsStatus = "Versions loaded from Google (" + DateTime.Now.ToString("HH:mm") + ").";
        }
        else
        {
            versionsStatus = "The archive page did not list any packages - using saved version lists.";
        }

        isFetchingVersions = false;
        Repaint();
    }

    // All Firebase modules must use exactly the same version, so choosing a version for one of them
    // chooses it for all of them.
    private void SetFirebaseVersion(string version)
    {
        foreach (var pkg in packages)
        {
            if (!pkg.isFirebase) continue;
            if (pkg.versions.Contains(version)) pkg.selected = version;
            EditorPrefs.SetString(SelectedVersionPrefix + pkg.name, pkg.selected ?? "");
        }
    }

    // Installed Firebase packages (with a known version) that are not all on the same version.
    private bool GetFirebaseMismatch(out string highestInstalled, out string summary)
    {
        highestInstalled = null;
        summary = "";

        var installedFirebase = packages
            .Where(p => p.isFirebase && installedPackages.Contains(p.name) && installedVersions.ContainsKey(p.name) && installedVersions[p.name] != "-")
            .ToList();
        if (installedFirebase.Count < 2) return false;

        var distinct = installedFirebase.Select(p => installedVersions[p.name]).Distinct().ToList();
        if (distinct.Count < 2) return false;

        highestInstalled = distinct.OrderByDescending(v => v, Comparer<string>.Create(CompareVersions)).First();
        summary = string.Join(", ", installedFirebase.Select(p => p.name.Replace("com.google.firebase.", "") + " v" + installedVersions[p.name]).ToArray());
        return true;
    }

    // The set of packages that must be installed together when `trigger` is installed/updated to `version`.
    // Firebase: every installed Firebase package moves to the same version, and Firebase App is added
    // whenever any other Firebase module is installed (they all depend on it).
    private Dictionary<PackageInfo, string> BuildInstallTargets(PackageInfo trigger, string version)
    {
        var targets = new Dictionary<PackageInfo, string>();
        targets[trigger] = version;

        if (trigger.isFirebase)
        {
            foreach (var pkg in packages)
            {
                if (!pkg.isFirebase || pkg == trigger) continue;
                if (!installedPackages.Contains(pkg.name)) continue;
                if (!pkg.versions.Contains(version))
                {
                    Debug.LogWarning($"[Installer] {pkg.name} has no version {version} on Google's archive - it was left unchanged.");
                    continue;
                }
                targets[pkg] = version;
            }

            var app = packages.FirstOrDefault(p => p.name == "com.google.firebase.app");
            if (app != null && !targets.ContainsKey(app) && !installedPackages.Contains(app.name) && app.versions.Contains(version))
                targets[app] = version;
        }

        return targets;
    }

    // Skips targets that are already installed at the requested version.
    private Dictionary<PackageInfo, string> DropAlreadyInstalled(Dictionary<PackageInfo, string> targets)
    {
        var result = new Dictionary<PackageInfo, string>();
        foreach (var kv in targets)
        {
            string installedVer;
            bool same = installedPackages.Contains(kv.Key.name) && installedVersions.TryGetValue(kv.Key.name, out installedVer) && installedVer == kv.Value;
            if (!same) result[kv.Key] = kv.Value;
        }
        return result;
    }

    #endregion

    private void OnGUI()
    {
        GUI.enabled = !isDownloading;

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz Dependencies", EditorStyles.toolbarButton, GUILayout.Width(130));
        GUILayout.FlexibleSpace();

        GUI.enabled = !isDownloading && !isFetchingVersions;
        if (GUILayout.Button("Refresh Versions", EditorStyles.toolbarButton, GUILayout.Width(110)))
        {
            EditorCoroutineUtility.StartCoroutine(FetchVersionsFromArchive(), this);
        }
        GUI.enabled = !isDownloading;

        if (GUILayout.Button("Import All", EditorStyles.toolbarButton, GUILayout.Width(100)))
        {
            EditorCoroutineUtility.StartCoroutine(DownloadAndImportAll(), this);
        }
        if (GUILayout.Button("Remove All", EditorStyles.toolbarButton, GUILayout.Width(100)))
        {
            RemoveAllPackages();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 10, 10) });

        DrawFirebaseVersionRow();
        DrawFirebaseMismatchBanner();

        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        GUILayout.Label("Package Name", EditorStyles.boldLabel, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));
        GUILayout.Label("Installed", EditorStyles.boldLabel, GUILayout.Width(95));
        GUILayout.Label("Version", EditorStyles.boldLabel, GUILayout.Width(110));
        GUILayout.Label("Action", EditorStyles.boldLabel, GUILayout.Width(100));
        EditorGUILayout.EndHorizontal();

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, EditorStyles.helpBox);

        for (int i = 0; i < packages.Count; i++)
        {
            var pkg = packages[i];
            bool isInstalled = installedPackages.Contains(pkg.name);
            string installedVer = (isInstalled && installedVersions.ContainsKey(pkg.name) && installedVersions[pkg.name] != "-")
                ? installedVersions[pkg.name] : null;

            EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });

            GUILayout.Label(pkg.name, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));

            // Installed version (arrow when Google has something newer)
            string installedText = installedVer != null ? "v" + installedVer : (isInstalled ? "?" : "-");
            bool newerAvailable = installedVer != null && pkg.versions.Count > 0 && CompareVersions(pkg.versions[0], installedVer) > 0;
            var installedContent = new GUIContent(newerAvailable ? installedText + "  ↑" : installedText,
                newerAvailable ? "A newer version is available: " + pkg.versions[0] : "");
            GUILayout.Label(installedContent, EditorStyles.centeredGreyMiniLabel, GUILayout.Width(95));

            // Version chooser
            EditorGUI.BeginDisabledGroup(pkg.versionsArray.Length == 0 || isDownloading);
            int current = Mathf.Max(0, Array.IndexOf(pkg.versionsArray, pkg.selected));
            int chosen = EditorGUILayout.Popup(current, pkg.versionsArray, GUILayout.Width(110));
            if (chosen != current && chosen >= 0 && chosen < pkg.versionsArray.Length)
            {
                if (pkg.isFirebase)
                {
                    SetFirebaseVersion(pkg.versionsArray[chosen]);
                }
                else
                {
                    pkg.selected = pkg.versionsArray[chosen];
                    EditorPrefs.SetString(SelectedVersionPrefix + pkg.name, pkg.selected);
                }
            }
            EditorGUI.EndDisabledGroup();

            string latest = pkg.versions.Count > 0 ? pkg.versions[0] : null;
            bool updateAvailable = installedVer != null && latest != null && CompareVersions(latest, installedVer) > 0;
            bool selectionDiffers = installedVer != null && !string.IsNullOrEmpty(pkg.selected) && pkg.selected != installedVer;

            if (isDownloading)
            {
                GUI.enabled = false;
                GUILayout.Button("Wait...", GUILayout.Width(100));
                GUI.enabled = true;
            }
            else if (!isInstalled)
            {
                EditorGUI.BeginDisabledGroup(string.IsNullOrEmpty(pkg.selected));
                if (GUILayout.Button("Install", GUILayout.Width(100)))
                {
                    StartInstall(pkg, pkg.selected);
                }
                EditorGUI.EndDisabledGroup();
            }
            else if (selectionDiffers || updateAvailable)
            {
                // A different version is chosen -> Update / Downgrade to it. Otherwise a newer release exists -> Update to the latest.
                string targetVersion = selectionDiffers ? pkg.selected : latest;
                bool upgrade = CompareVersions(targetVersion, installedVer) > 0;

                Color originalColor = GUI.backgroundColor;
                GUI.backgroundColor = upgrade ? new Color(0.7f, 1f, 0.7f) : new Color(1f, 0.85f, 0.6f);
                var tip = new GUIContent(upgrade ? "Update" : "Downgrade",
                    pkg.isFirebase ? "Installs v" + targetVersion + " for ALL installed Firebase packages so they stay on the same version." : "Installs v" + targetVersion);
                if (GUILayout.Button(tip, GUILayout.Width(72)))
                {
                    StartInstall(pkg, targetVersion);
                }
                GUI.backgroundColor = originalColor;

                if (GUILayout.Button(new GUIContent("\u2715", "Remove"), GUILayout.Width(24)))
                {
                    RemovePackage(pkg.name);
                }
            }
            else
            {
                if (GUILayout.Button("Remove", GUILayout.Width(100)))
                {
                    RemovePackage(pkg.name);
                }
            }

            EditorGUILayout.EndHorizontal();

            if (i < packages.Count - 1)
            {
                Rect rect = EditorGUILayout.GetControlRect(false, 1);
                rect.x += 5; rect.width -= 10;
                EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.2f));
            }
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.EndVertical();
        GUI.enabled = true;

        if (!string.IsNullOrEmpty(versionsStatus))
        {
            GUILayout.Label(versionsStatus, EditorStyles.miniLabel);
        }

        if (isDownloading)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label($"Status: {status}", EditorStyles.miniLabel);
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 15), Mathf.Clamp01(downloadProgress), $"{(downloadProgress * 100f):F0}%");
            EditorGUILayout.EndVertical();
        }
    }

    // The Firebase modules must all be the same version, so one chooser sets them together.
    private void DrawFirebaseVersionRow()
    {
        var firebaseApp = packages.FirstOrDefault(p => p.name == "com.google.firebase.app");
        if (firebaseApp == null || firebaseApp.versionsArray.Length == 0) return;

        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        GUILayout.Label("Firebase version (applies to all Firebase packages)", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(isDownloading);
        int current = Mathf.Max(0, Array.IndexOf(firebaseApp.versionsArray, firebaseApp.selected));
        int chosen = EditorGUILayout.Popup(current, firebaseApp.versionsArray, GUILayout.Width(110));
        if (chosen != current && chosen >= 0 && chosen < firebaseApp.versionsArray.Length)
        {
            SetFirebaseVersion(firebaseApp.versionsArray[chosen]);
        }
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();

        GUILayout.Space(4);
    }

    // Warns when installed Firebase packages are not all on the same version and offers a one-click fix.
    private void DrawFirebaseMismatchBanner()
    {
        string highest, summary;
        if (!GetFirebaseMismatch(out highest, out summary)) return;

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Firebase packages are on different versions", EditorStyles.boldLabel);
        GUILayout.Label(summary, EditorStyles.miniLabel);
        GUILayout.Label("Firebase modules must all use the same version, otherwise the build can fail.", EditorStyles.miniLabel);
        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(isDownloading);
        if (GUILayout.Button("Sync all Firebase packages to v" + highest, GUILayout.Width(280)))
        {
            var anyFirebase = packages.First(p => p.isFirebase && installedPackages.Contains(p.name));
            SetFirebaseVersion(highest);
            StartInstall(anyFirebase, highest);
        }
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
        GUILayout.Space(4);
    }

    // --- BULLETPROOF DELETION LOGIC ---
    // deleteTarballs: true when really removing a package; false when the entry is only being
    // replaced during an install/update (the freshly downloaded .tgz must stay on disk).
    private void SafeRemoveFromDependencies(List<string> lines, HashSet<string> packagesToRemove, bool deleteTarballs)
    {
        bool inDependencies = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();

            if (trimmed.StartsWith("\"dependencies\""))
            {
                inDependencies = true;
                continue;
            }

            if (inDependencies)
            {
                // Stop immediately if we leave the dependencies block
                if (trimmed.StartsWith("}") || trimmed.StartsWith("\"scopedRegistries\""))
                    break;

                foreach (string pkg in packagesToRemove)
                {
                    if (trimmed.StartsWith($"\"{pkg}\""))
                    {
                        if (deleteTarballs)
                        {
                            string tgzPath = Path.Combine(Application.dataPath, $"../Packages/Custom/{pkg}.tgz");
                            if (File.Exists(tgzPath)) File.Delete(tgzPath);
                        }

                        lines.RemoveAt(i);
                        i--; // Adjust index backwards since we removed a line
                        break;
                    }
                }
            }
        }
    }

    // --- DOWNLOADS ---

    private static bool LooksLikeGzip(string path)
    {
        return FinzGoogleRegistry.LooksLikeGzip(path);
    }

    // Downloads one package version to Packages/Custom/<name>.tgz. Returns the path via onDone (null on failure).
    private IEnumerator DownloadPackageFile(PackageInfo pkg, string version, Action<string> onDone)
    {
        string packagesPath = Path.Combine(Application.dataPath, "../Packages/Custom/");
        if (!Directory.Exists(packagesPath)) Directory.CreateDirectory(packagesPath);
        string tgzPath = Path.Combine(packagesPath, pkg.name + ".tgz");

        if (File.Exists(tgzPath))
        {
            try { File.Delete(tgzPath); }
            catch (Exception ex)
            {
                Debug.LogError($"[Installer] Failed to delete old package file for {pkg.name}: {ex.Message}");
                onDone(null);
                yield break;
            }
        }

        string url = pkg.UrlFor(version);
        UnityWebRequest www = UnityWebRequest.Get(url);
        www.timeout = 600; // Firebase packages are large; this only stops a stalled connection from hanging forever
        www.downloadHandler = new DownloadHandlerFile(tgzPath, true);
        var asyncOp = www.SendWebRequest();

        while (!asyncOp.isDone)
        {
            downloadProgress = asyncOp.progress;
            Repaint();
            yield return null;
        }

        bool ok = www.result == UnityWebRequest.Result.Success && LooksLikeGzip(tgzPath);
        if (!ok)
        {
            Debug.LogError($"[Installer] Failed to download {pkg.name} {version} from {url}: {(www.result == UnityWebRequest.Result.Success ? "file is not a valid package" : www.error)}");
            try { if (File.Exists(tgzPath)) File.Delete(tgzPath); } catch { }
            www.Dispose();
            onDone(null);
            yield break;
        }

        www.Dispose();
        onDone(tgzPath);
    }

    // Entry point for Install / Update / Downgrade of one package (Firebase packages move together).
    private void StartInstall(PackageInfo pkg, string version)
    {
        if (string.IsNullOrEmpty(version) || isDownloading) return;

        var targets = DropAlreadyInstalled(BuildInstallTargets(pkg, version));
        EditorCoroutineUtility.StartCoroutine(InstallSet(targets), this);
    }

    private IEnumerator DownloadAndImportAll()
    {
        // Selected versions; Firebase packages share one version, so they stay consistent.
        var targets = new Dictionary<PackageInfo, string>();
        foreach (var p in packages)
        {
            if (!string.IsNullOrEmpty(p.selected)) targets[p] = p.selected;
        }

        yield return InstallSet(DropAlreadyInstalled(targets));
    }

    // Downloads every target (one after another, with progress), then registers them all in manifest.json in one go.
    private IEnumerator InstallSet(Dictionary<PackageInfo, string> targets)
    {
        if (targets == null || targets.Count == 0)
        {
            status = "Everything is already installed at the selected versions.";
            Repaint();
            yield break;
        }

        isDownloading = true;
        var validDownloads = new Dictionary<string, string>();
        int index = 0;

        foreach (var kv in targets)
        {
            index++;
            status = $"Downloading {kv.Key.name} v{kv.Value} ({index}/{targets.Count})...";
            downloadProgress = 0f;
            Repaint();

            string resultPath = null;
            yield return DownloadPackageFile(kv.Key, kv.Value, path => resultPath = path);
            if (resultPath != null) validDownloads[kv.Key.name] = resultPath;
        }

        if (validDownloads.Count > 0)
        {
            status = "Updating manifest...";
            Repaint();
            InsertPackagesAtStartOfManifest(validDownloads);
        }

        isDownloading = false;
        status = validDownloads.Count == targets.Count ? "Done." : "Finished with errors - see the Console.";
        downloadProgress = 0f;

        LoadInstalledPackages();
        // Unity resolves the new tarballs asynchronously; keep re-reading the installed versions for a minute.
        refreshInstalledVersionsUntil = EditorApplication.timeSinceStartup + 60;
        Repaint();
    }

    private void InsertPackagesAtStartOfManifest(Dictionary<string, string> packageDict)
    {
        string manifestPath = Path.Combine(Application.dataPath, "../Packages/manifest.json");
        if (!File.Exists(manifestPath)) return;

        List<string> lines = File.ReadAllLines(manifestPath).ToList();

        // 1. Safe Removal of the old entry (the freshly downloaded .tgz files are kept)
        SafeRemoveFromDependencies(lines, new HashSet<string>(packageDict.Keys), false);

        // 2. Find Insert Index
        int insertIndex = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Contains("\"dependencies\""))
            {
                if (lines[i].Contains("{")) { insertIndex = i + 1; break; }
                else if (i + 1 < lines.Count && lines[i + 1].Contains("{")) { insertIndex = i + 2; break; }
            }
        }

        // 3. Insert
        if (insertIndex != -1)
        {
            List<string> newEntries = new List<string>();
            foreach (var pkg in packages)
            {
                if (packageDict.ContainsKey(pkg.name))
                {
                    string tgzFile = Path.GetFileName(packageDict[pkg.name]);
                    newEntries.Add($"    \"{pkg.name}\": \"file:Custom/{tgzFile}\",");
                }
            }
            lines.InsertRange(insertIndex, newEntries);

            // If nothing follows the new entries inside the block, the last one must not end with a comma.
            int after = insertIndex + newEntries.Count;
            while (after < lines.Count && lines[after].Trim().Length == 0) after++;
            if (newEntries.Count > 0 && after < lines.Count && lines[after].Trim().StartsWith("}"))
            {
                int last = insertIndex + newEntries.Count - 1;
                lines[last] = lines[last].TrimEnd().TrimEnd(',');
            }

            File.WriteAllLines(manifestPath, lines);

            AssetDatabase.Refresh();
            UnityEditor.PackageManager.Client.Resolve();
        }
    }

    private void RemoveAllPackages()
    {
        string manifestPath = Path.Combine(Application.dataPath, "../Packages/manifest.json");
        if (!File.Exists(manifestPath)) return;

        List<string> lines = File.ReadAllLines(manifestPath).ToList();

        SafeRemoveFromDependencies(lines, new HashSet<string>(packages.Select(p => p.name)), true);

        File.WriteAllLines(manifestPath, lines);
        AssetDatabase.Refresh();
        UnityEditor.PackageManager.Client.Resolve();

        LoadInstalledPackages();
    }

    private void RemovePackage(string packageName)
    {
        string manifestPath = Path.Combine(Application.dataPath, "../Packages/manifest.json");
        if (!File.Exists(manifestPath)) return;

        List<string> lines = File.ReadAllLines(manifestPath).ToList();

        SafeRemoveFromDependencies(lines, new HashSet<string> { packageName }, true);

        File.WriteAllLines(manifestPath, lines);
        AssetDatabase.Refresh();
        UnityEditor.PackageManager.Client.Resolve();

        LoadInstalledPackages();
    }

    private void LoadInstalledPackages()
    {
        installedPackages.Clear();
        installedVersions.Clear();

        string manifestPath = Path.Combine(Application.dataPath, "../Packages/manifest.json");
        if (!File.Exists(manifestPath)) return;

        string[] lines = File.ReadAllLines(manifestPath);
        bool insideDependencies = false;

        foreach (var rawLine in lines)
        {
            string line = rawLine.Trim();

            if (line.StartsWith("\"dependencies\""))
            {
                insideDependencies = true;
                continue;
            }

            if (insideDependencies)
            {
                if (line.StartsWith("}")) break;

                int colonIndex = line.IndexOf(':');
                if (colonIndex > 0)
                {
                    string key = line.Substring(0, colonIndex).Trim().Trim('"');
                    if (!string.IsNullOrEmpty(key))
                    {
                        installedPackages.Add(key);
                        installedVersions[key] = key.StartsWith("com.unity.modules.") ? "-" : FetchVersionFromLocalFiles(key);
                    }
                }
            }
        }
    }

    private string FetchVersionFromLocalFiles(string packageName)
    {
        try
        {
            string cachePath = Path.Combine(Application.dataPath, "../Library/PackageCache");
            if (!Directory.Exists(cachePath)) return "-";

            string[] dirs = Directory.GetDirectories(cachePath, packageName + "@*");

            if (dirs.Length == 0)
            {
                string exactPath = Path.Combine(cachePath, packageName);
                if (Directory.Exists(exactPath)) dirs = new string[] { exactPath };
            }

            if (dirs.Length > 0)
            {
                string latestDir = dirs.OrderByDescending(d => Directory.GetCreationTime(d)).First();
                string packageJsonPath = Path.Combine(latestDir, "package.json");

                if (File.Exists(packageJsonPath))
                {
                    string json = File.ReadAllText(packageJsonPath);
                    Match match = Regex.Match(json, @"\""version\""\s*:\s*\""([^\""]+)\""");
                    if (match.Success)
                    {
                        return match.Groups[1].Value;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Installer] Error parsing version for {packageName}: {ex.Message}");
        }

        return "-";
    }
}
