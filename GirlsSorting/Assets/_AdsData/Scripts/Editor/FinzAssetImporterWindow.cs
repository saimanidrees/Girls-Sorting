using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System;
using Unity.EditorCoroutines.Editor;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Where the AppLovin MAX and Google Mobile Ads (AdMob) Unity packages come from: the SDK vendors' own GitHub
/// releases. Shared by the SDKs Manager window and the Auto Setup wizard (Step 4), so both list the same
/// versions and remember the same choice.
/// </summary>
public static class FinzSdkSources
{
    public const string FetchedSessionKey = "FinzSdk_ReleasesFetchedThisSession";
    private const string CachePrefix = "FinzSdk_Releases_";
    private const string SelectedPrefix = "FinzSdk_SelectedVersion_";

    [Serializable]
    public class Release
    {
        public string version;
        public string url;
    }

    public class Source
    {
        public string key;
        public string repo;
        public Regex assetPattern;      // group 1 = version
        public Release[] fallback;      // used until GitHub has been read (or when it can't be reached)
    }

    public static readonly Source AppLovin = new Source
    {
        key = "AppLovinMax",
        repo = "AppLovin/AppLovin-MAX-Unity-Plugin",
        assetPattern = new Regex(@"^AppLovin-MAX-Unity-Plugin-(\d+\.\d+\.\d+)-.*\.unitypackage$"),
        fallback = new[]
        {
            new Release { version = "8.6.6", url = "https://github.com/AppLovin/AppLovin-MAX-Unity-Plugin/releases/download/release_8_6_6/AppLovin-MAX-Unity-Plugin-8.6.6-Android-13.6.4-iOS-13.6.4.unitypackage" },
            new Release { version = "8.6.5", url = "https://github.com/AppLovin/AppLovin-MAX-Unity-Plugin/releases/download/release_8_6_5/AppLovin-MAX-Unity-Plugin-8.6.5-Android-13.6.4-iOS-13.6.4.unitypackage" }
        }
    };

    public static readonly Source AdMob = new Source
    {
        key = "GoogleMobileAds",
        repo = "googleads/googleads-mobile-unity",
        assetPattern = new Regex(@"^GoogleMobileAds-v(\d+\.\d+\.\d+)\.unitypackage$"),
        fallback = new[]
        {
            new Release { version = "11.5.0", url = "https://github.com/googleads/googleads-mobile-unity/releases/download/v11.5.0/GoogleMobileAds-v11.5.0.unitypackage" },
            new Release { version = "11.4.0", url = "https://github.com/googleads/googleads-mobile-unity/releases/download/v11.4.0/GoogleMobileAds-v11.4.0.unitypackage" }
        }
    };

    // GitHub's JSON as Unity's JsonUtility can read it (it can't read a top-level array, so it is wrapped).
    [Serializable] private class GhAsset { public string name; public string browser_download_url; }
    [Serializable] private class GhRelease { public string tag_name; public bool prerelease; public bool draft; public GhAsset[] assets; }
    [Serializable] private class GhReleaseList { public GhRelease[] items; }
    [Serializable] private class ReleaseCache { public List<Release> items = new List<Release>(); }

    public static string ApiUrl(Source source)
    {
        return "https://api.github.com/repos/" + source.repo + "/releases?per_page=100";
    }

    public static void ApplyHeaders(UnityEngine.Networking.UnityWebRequest request)
    {
        request.SetRequestHeader("Accept", "application/vnd.github+json");
        request.SetRequestHeader("User-Agent", "FinzPlugin");
        request.timeout = 60;
    }

    // Returns null when the response isn't a release list (rate limit, error page, ...).
    public static List<Release> ParseReleases(string json, Source source)
    {
        if (string.IsNullOrEmpty(json) || !json.TrimStart().StartsWith("[")) return null;

        GhReleaseList list;
        try { list = JsonUtility.FromJson<GhReleaseList>("{\"items\":" + json + "}"); }
        catch { return null; }
        if (list == null || list.items == null) return null;

        var result = new List<Release>();
        foreach (var release in list.items)
        {
            if (release == null || release.draft || release.prerelease || release.assets == null) continue;
            foreach (var asset in release.assets)
            {
                if (asset == null || string.IsNullOrEmpty(asset.name)) continue;
                var match = source.assetPattern.Match(asset.name);
                if (!match.Success) continue;

                string version = match.Groups[1].Value;
                if (!result.Any(r => r.version == version))
                    result.Add(new Release { version = version, url = asset.browser_download_url });
                break;
            }
        }

        result.Sort((a, b) => FinzGoogleRegistry.CompareVersions(b.version, a.version)); // newest first
        return result;
    }

    public static List<Release> LoadCached(Source source)
    {
        string json = EditorPrefs.GetString(CachePrefix + source.key, "");
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                var cache = JsonUtility.FromJson<ReleaseCache>(json);
                if (cache != null && cache.items != null && cache.items.Count > 0) return cache.items;
            }
            catch { /* fall through to the built-in list */ }
        }
        return source.fallback.ToList();
    }

    public static void SaveCached(Source source, List<Release> releases)
    {
        EditorPrefs.SetString(CachePrefix + source.key, JsonUtility.ToJson(new ReleaseCache { items = releases }));
    }

    public static string GetSavedVersion(Source source)
    {
        return EditorPrefs.GetString(SelectedPrefix + source.key, "");
    }

    public static void SaveVersion(Source source, string version)
    {
        EditorPrefs.SetString(SelectedPrefix + source.key, version ?? "");
    }
}

public class FinzAssetImporterWindow : EditorWindow
{
    private class AssetInfo
    {
        public string name;
        public string url;
        public string fileName;
        public string versionUrl;
        public string remoteVersion = "…";
        public string category;

        // Set for the SDKs that are downloaded from the vendor's own GitHub releases (version list + chooser).
        public FinzSdkSources.Source source;
        public List<FinzSdkSources.Release> releases = new List<FinzSdkSources.Release>();
        public string[] releaseLabels = new string[0];
        public int selectedIndex;

        public AssetInfo(string url, string fileName, string versionUrl, string category)
        {
            this.url = url;
            this.fileName = fileName;
            this.versionUrl = versionUrl;
            this.category = category;
        }

        public AssetInfo(FinzSdkSources.Source source, string displayName, string fileName, string category)
        {
            this.source = source;
            this.name = displayName;
            this.fileName = fileName;
            this.category = category;
        }
    }

    [Serializable]
    private class VersionData
    {
        public string name;
        public string version;
    }

    private List<AssetInfo> assets = new List<AssetInfo>
    {
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/UnityLevelPlay.unitypackage", "LevelPlay.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/UnityLevelPlay.json", "LevelPlay SDKs"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Adquality.unitypackage", "Adquality.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Adquality.json", "LevelPlay SDKs"),
        new AssetInfo(FinzSdkSources.AdMob, "Google Mobile Ads (AdMob)", "GoogleMobileAds.unitypackage", "AdMob SDKs"),
        new AssetInfo(FinzSdkSources.AppLovin, "AppLovin MAX", "AppLovin.unitypackage", "AppLovin MAX SDKs"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Appsflyer.unitypackage", "Appsflyer.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Appsflyer.json", "MMP & Attribution"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Facebook.unitypackage", "Facebook.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Facebook.json", "MMP & Attribution"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/ByteBrewSDK.unitypackage", "ByteBrewSDK.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/ByteBrewSDK.json", "Analytics"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/GadsmeSDK.unitypackage", "GadsmeSDK.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/GadsmeSDK.json", "Custom SDKs"),
        new AssetInfo("https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Odeeo.unitypackage", "Odeeo.unitypackage", "https://raw.githubusercontent.com/FinzDevSupport/FinzSdk/main/Odeeo.json", "Custom SDKs")
    };

    private bool isDownloading = false;
    private float downloadProgress = 0f;
    private string status = "";
    private string releasesStatus = "";
    private Vector2 scrollPos;

    [MenuItem("Finz/SDKs Manager")]
    public static void ShowWindow()
    {
        var window = GetWindow<FinzAssetImporterWindow>("Finz SDKs");
        window.minSize = new Vector2(600, 450);
        window.Show();
    }

    private void OnEnable()
    {
        CleanTempFolder();

        bool fetchReleases = !SessionState.GetBool(FinzSdkSources.FetchedSessionKey, false);
        foreach (var asset in assets)
        {
            if (asset.source != null)
            {
                ApplyReleases(asset, FinzSdkSources.LoadCached(asset.source));
                if (fetchReleases) EditorCoroutineUtility.StartCoroutine(FetchReleases(asset), this);
            }
            else
            {
                EditorCoroutineUtility.StartCoroutine(FetchVersion(asset), this);
            }
        }
    }

    // ---- vendor releases (AppLovin MAX, Google Mobile Ads) ----

    private void ApplyReleases(AssetInfo asset, List<FinzSdkSources.Release> releases)
    {
        string keep = asset.releases.Count > 0 && asset.selectedIndex < asset.releases.Count ? asset.releases[asset.selectedIndex].version : FinzSdkSources.GetSavedVersion(asset.source);

        asset.releases = releases;
        asset.releaseLabels = releases.Select(r => "v" + r.version).ToArray();
        int index = releases.FindIndex(r => r.version == keep);
        asset.selectedIndex = index >= 0 ? index : 0; // newest unless a version was chosen before
    }

    private IEnumerator FetchReleases(AssetInfo asset)
    {
        releasesStatus = "Reading versions from " + asset.source.repo + " ...";
        Repaint();

        UnityWebRequest request = UnityWebRequest.Get(FinzSdkSources.ApiUrl(asset.source));
        request.timeout = 30;
        FinzSdkSources.ApplyHeaders(request);
        yield return request.SendWebRequest();

        List<FinzSdkSources.Release> found = null;
        if (request.result == UnityWebRequest.Result.Success)
            found = FinzSdkSources.ParseReleases(request.downloadHandler.text, asset.source);

        if (found != null && found.Count > 0)
        {
            FinzSdkSources.SaveCached(asset.source, found);
            ApplyReleases(asset, found);
            SessionState.SetBool(FinzSdkSources.FetchedSessionKey, true);
            releasesStatus = "Versions loaded from the SDK vendors' GitHub releases.";
        }
        else
        {
            releasesStatus = "Could not read " + asset.source.repo + " (network or GitHub rate limit) - using the saved version list.";
        }

        request.Dispose();
        Repaint();
    }

    // --- SAFE MEMORY MANAGEMENT ---
    private void CleanTempFolder()
    {
        string tempPath = Path.Combine(Application.dataPath, "../Temp/");
        if (!Directory.Exists(tempPath)) return;

        foreach (var asset in assets)
        {
            string filePath = Path.Combine(tempPath, asset.fileName);
            if (File.Exists(filePath))
            {
                try { File.Delete(filePath); } 
                catch { /* Ignored if locked by Unity */ }
            }
        }
    }

    private void OnGUI()
    {
        GUI.enabled = !isDownloading;

        // --- NATIVE TOOLBAR ---
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz SDK Importer", EditorStyles.toolbarButton, GUILayout.Width(150));
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Refresh Versions", EditorStyles.toolbarButton, GUILayout.Width(120)))
        {
            foreach (var asset in assets)
            {
                if (asset.source != null)
                {
                    EditorCoroutineUtility.StartCoroutine(FetchReleases(asset), this);
                    continue;
                }
                asset.remoteVersion = "…";
                EditorCoroutineUtility.StartCoroutine(FetchVersion(asset), this);
            }
        }
        EditorGUILayout.EndHorizontal();

        // --- MAIN CONTENT AREA ---
        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 10, 10) });

        // Table Header
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        GUILayout.Label("SDK Name", EditorStyles.boldLabel, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));
        GUILayout.Label("Remote Version", EditorStyles.boldLabel, GUILayout.Width(120));
        GUILayout.Label("Action", EditorStyles.boldLabel, GUILayout.Width(130));
        EditorGUILayout.EndHorizontal();

        // Scrollable List
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, EditorStyles.helpBox);

        var grouped = assets.GroupBy(a => a.category);

        foreach (var group in grouped)
        {
            EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(0, 0, 5, 10) });
            
            // Group Header
            GUILayout.Label(group.Key.ToUpper(), EditorStyles.boldLabel);
            DrawSeparator();

            // Group Items
            var groupList = group.ToList();
            for (int i = 0; i < groupList.Count; i++)
            {
                var asset = groupList[i];
                EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });

                // Name Column
                GUILayout.Label(asset.name, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));

                // Version Column
                if (asset.source != null)
                {
                    if (asset.releases.Count == 0)
                    {
                        GUILayout.Label("Fetching...", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(120));
                    }
                    else
                    {
                        int picked = EditorGUILayout.Popup(asset.selectedIndex, asset.releaseLabels, GUILayout.Width(120));
                        if (picked != asset.selectedIndex && picked >= 0 && picked < asset.releases.Count)
                        {
                            asset.selectedIndex = picked;
                            FinzSdkSources.SaveVersion(asset.source, asset.releases[picked].version);
                        }
                    }
                }
                else
                {
                    string vText = asset.remoteVersion == "…" ? "Fetching..." : "v" + asset.remoteVersion;
                    GUILayout.Label(vText, EditorStyles.centeredGreyMiniLabel, GUILayout.Width(120));
                }

                // Action Column
                if (isDownloading)
                {
                    GUI.enabled = false;
                    GUILayout.Button("Wait...", GUILayout.Width(130));
                    GUI.enabled = true;
                }
                else
                {
                    EditorGUI.BeginDisabledGroup(asset.source != null && asset.releases.Count == 0);
                    if (GUILayout.Button("Download & Import", GUILayout.Width(130)))
                    {
                        string path = Path.Combine(Application.dataPath, "../Temp/" + asset.fileName);
                        if (asset.source != null)
                        {
                            var release = asset.releases[Mathf.Clamp(asset.selectedIndex, 0, asset.releases.Count - 1)];
                            EditorCoroutineUtility.StartCoroutine(DownloadAndImportAsset(release.url, path, true), this);
                        }
                        else
                        {
                            EditorCoroutineUtility.StartCoroutine(DownloadAndImportAsset(asset.url, path), this);
                        }
                    }
                    EditorGUI.EndDisabledGroup();
                }

                EditorGUILayout.EndHorizontal();

                // Subtle row separator (except for last item)
                if (i < groupList.Count - 1)
                {
                    Rect rect = EditorGUILayout.GetControlRect(false, 1);
                    rect.x += 5; rect.width -= 10;
                    EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.1f));
                }
            }
            EditorGUILayout.EndVertical();
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
        GUI.enabled = true;

        if (!string.IsNullOrEmpty(releasesStatus))
        {
            GUILayout.Label(releasesStatus, EditorStyles.miniLabel);
        }

        // --- FIXED FOOTER (Progress Bar) ---
        if (isDownloading)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Label($"Status: {status}", EditorStyles.miniLabel);
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 15), Mathf.Clamp01(downloadProgress), $"{(downloadProgress * 100f):F0}%");
            EditorGUILayout.EndVertical();
        }
    }

    private void DrawSeparator()
    {
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.4f));
        GUILayout.Space(2);
    }

    private IEnumerator FetchVersion(AssetInfo asset)
    {
        UnityWebRequest request = UnityWebRequest.Get(asset.versionUrl);
        request.timeout = 30;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            asset.name = asset.fileName.Replace(".unitypackage", "");
            asset.remoteVersion = "N/A";
            Repaint();
            yield break;
        }

        try
        {
            var data = JsonUtility.FromJson<VersionData>(request.downloadHandler.text);
            asset.name = data.name;
            asset.remoteVersion = data.version;
        }
        catch
        {
            asset.name = asset.fileName.Replace(".unitypackage", "");
            asset.remoteVersion = "Invalid";
        }

        Repaint();
    }

    private IEnumerator DownloadAndImportAsset(string url, string savePath, bool validatePackage = false)
    {
        isDownloading = true;
        status = $"Downloading {Path.GetFileNameWithoutExtension(savePath)}...";
        Repaint();

        // Ensure Temp directory exists
        string tempDir = Path.GetDirectoryName(savePath);
        if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);

        UnityWebRequest www = UnityWebRequest.Get(url);
        www.timeout = 600; // generous for large SDK packages, but a stalled connection can no longer hang forever
        www.downloadHandler = new DownloadHandlerFile(savePath, true);
        var op = www.SendWebRequest();

        while (!op.isDone)
        {
            downloadProgress = op.progress;
            Repaint();
            yield return null;
        }

        if (www.result == UnityWebRequest.Result.Success && validatePackage && !FinzGoogleRegistry.LooksLikeGzip(savePath))
        {
            Debug.LogError("[AssetImporter] The downloaded file is not a valid Unity package - import cancelled.");
            try { if (File.Exists(savePath)) File.Delete(savePath); } catch { }
            isDownloading = false;
            status = "Download failed.";
            Repaint();
            yield break;
        }

        if (www.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[AssetImporter] Download failed: {www.error}");
            isDownloading = false;
            status = "Download failed.";
            Repaint();
            yield break;
        }

        Debug.Log($"[AssetImporter] Download complete. Starting import for: {savePath}");

        // Hand over to Unity's native package importer
        AssetDatabase.ImportPackage(savePath, true);

        isDownloading = false;
        status = "";
        downloadProgress = 0f;
        Repaint();
    }
}