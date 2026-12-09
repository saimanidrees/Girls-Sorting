using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;


[InitializeOnLoad]
public static class FinzStartUpRoutine
{


    private const string UpdateCheckSessionKey = "FinzPluginUpdateCheckedThisSession";
    private static EditorApplication.CallbackFunction updateCallback;

    static FinzStartUpRoutine()
    {
        // Check if we've already done the update check in this session
        if (SessionState.GetBool(UpdateCheckSessionKey, false))
            return;

        // CI / command-line builds must never block on, or pop dialogs from, a network check.
        if (Application.isBatchMode)
            return;




        // Mark as checked so it only runs once this session
        SessionState.SetBool(UpdateCheckSessionKey, true);

        Debug.Log("🚀 Project just opened – checking for Finz plugin updates...");

        string updateUrl = "https://drive.google.com/uc?export=download&id=14d8Oe2RHy4LkWyT_BC1wuzWm5ddmx-CM";
        UnityWebRequest request = UnityWebRequest.Get(updateUrl);
        request.timeout = 30;
        request.SendWebRequest();

        updateCallback = () =>
        {
            if (!request.isDone) return;

            EditorApplication.update -= updateCallback;

            if (string.IsNullOrEmpty(request.error))
            {
                try
                {
                    UpdateData data = JsonUtility.FromJson<UpdateData>(request.downloadHandler.text);
                    string currentVersion = AdConstants.PluginVersion;

                    if (data != null && AdConstants.IsNewerVersion(data.version, currentVersion))
                    {
                        bool open = EditorUtility.DisplayDialog(
                            $"Finz Plugin {data.version} Available",
                            $"New Version: {data.version}\n\nChangelog:\n{data.changelog}",
                            "Download",
                            "Later"
                        );

                        // The URL comes from remote JSON - only ever open a web address.
                        if (open && !string.IsNullOrEmpty(data.downloadUrl) && data.downloadUrl.StartsWith("https://"))
                        {
                            Application.OpenURL(data.downloadUrl);
                        }
                    }
                    else
                    {
                        Debug.Log("✅ Finz Plugin is up-to-date.");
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
        };

        EditorApplication.update += updateCallback;
    }

    [Serializable]
    public class UpdateData
    {
        public string version;
        public string changelog;
        public string downloadUrl;
    }




}