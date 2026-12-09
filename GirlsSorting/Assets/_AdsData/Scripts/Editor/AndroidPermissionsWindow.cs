using UnityEditor;
using UnityEngine;
using System.IO;
using System.Xml;

public class AndroidPermissionsWindow : EditorWindow
{
    private static readonly string ManifestPath = "Assets/Plugins/Android/AndroidManifest.xml";
    private Vector2 scrollPos;

    private readonly string[] requiredPermissions = new string[]
    {
        "android.permission.INTERNET",
        "android.permission.ACCESS_NETWORK_STATE",
        "com.google.android.gms.permission.AD_ID",
        "android.permission.READ_PHONE_STATE",
        "android.permission.ACCESS_WIFI_STATE",
        "android.permission.VIBRATE",
        "android.permission.POST_NOTIFICATIONS"
    };

    [MenuItem("Finz/Android Permissions")]
    public static void ShowWindow()
    {
        AndroidPermissionsWindow window = GetWindow<AndroidPermissionsWindow>("Permissions");
        window.minSize = new Vector2(500, 300);
        // Removed maxSize so the window can be resized comfortably
    }

    private void OnGUI()
    {
        if (!File.Exists(ManifestPath))
        {
            GUILayout.Space(20);
            EditorGUILayout.HelpBox("AndroidManifest.xml not found. A manifest is required to manage permissions.", MessageType.Warning);
            GUILayout.Space(10);
            
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Create Default AndroidManifest.xml", GUILayout.Width(250), GUILayout.Height(30)))
            {
                CreateDefaultManifest();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            return;
        }

        XmlDocument manifestDoc = new XmlDocument();
        try
        {
            manifestDoc.Load(ManifestPath);
        }
        catch (XmlException ex)
        {
            EditorGUILayout.HelpBox($"Failed to parse AndroidManifest.xml: {ex.Message}", MessageType.Error);
            return;
        }

        XmlNode manifestNode = manifestDoc.SelectSingleNode("/manifest");
        if (manifestNode == null)
        {
            EditorGUILayout.HelpBox("Invalid AndroidManifest.xml structure. Missing <manifest> root node.", MessageType.Error);
            return;
        }

        // --- NATIVE TOOLBAR ---
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Finz Permissions", EditorStyles.toolbarButton, GUILayout.Width(130));
        GUILayout.FlexibleSpace();
        
        if (GUILayout.Button("Add All", EditorStyles.toolbarButton, GUILayout.Width(90)))
        {
            AddAllPermissions(manifestDoc, manifestNode);
        }
        if (GUILayout.Button("Remove All", EditorStyles.toolbarButton, GUILayout.Width(90)))
        {
            RemoveAllPermissions(manifestDoc, manifestNode);
        }
        EditorGUILayout.EndHorizontal();

        // --- MAIN CONTENT AREA ---
        EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 10, 10) });

        // Table Header
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        GUILayout.Label("Permission Node", EditorStyles.boldLabel, GUILayout.MinWidth(250), GUILayout.ExpandWidth(true));
        GUILayout.Label("Status", EditorStyles.boldLabel, GUILayout.Width(80));
        GUILayout.Label("Action", EditorStyles.boldLabel, GUILayout.Width(90));
        EditorGUILayout.EndHorizontal();

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, EditorStyles.helpBox);

        for (int i = 0; i < requiredPermissions.Length; i++)
        {
            string permission = requiredPermissions[i];
            bool hasPermission = HasPermission(manifestNode, permission);

            EditorGUILayout.BeginHorizontal(new GUIStyle { padding = new RectOffset(5, 5, 2, 2) });

            // Name Column
            GUILayout.Label(permission, GUILayout.MinWidth(250), GUILayout.ExpandWidth(true));

            // Status Column
            if (hasPermission)
            {
                GUI.contentColor = new Color(0.2f, 0.8f, 0.2f); // Green text
                GUILayout.Label("Active", EditorStyles.boldLabel, GUILayout.Width(80));
                GUI.contentColor = Color.white;
            }
            else
            {
                GUI.contentColor = Color.gray;
                GUILayout.Label("Missing", EditorStyles.boldLabel, GUILayout.Width(80));
                GUI.contentColor = Color.white;
            }

            // Action Column
            if (hasPermission)
            {
                Color originalColor = GUI.backgroundColor;
                GUI.backgroundColor = new Color(1f, 0.6f, 0.6f); // Soft Red
                if (GUILayout.Button("Remove", GUILayout.Width(90)))
                {
                    RemovePermissionNode(manifestNode, permission);
                    SaveManifest(manifestDoc);
                }
                GUI.backgroundColor = originalColor;
            }
            else
            {
                Color originalColor = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.6f, 1f, 0.6f); // Soft Green
                if (GUILayout.Button("Add", GUILayout.Width(90)))
                {
                    AddPermissionNode(manifestDoc, manifestNode, permission);
                    SaveManifest(manifestDoc);
                }
                GUI.backgroundColor = originalColor;
            }

            EditorGUILayout.EndHorizontal();

            // Draw a faint separator line between rows
            if (i < requiredPermissions.Length - 1)
            {
                Rect rect = EditorGUILayout.GetControlRect(false, 1);
                rect.x += 5; rect.width -= 10;
                EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.2f));
            }
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    // --- BATCH OPERATIONS ---
    private void AddAllPermissions(XmlDocument manifestDoc, XmlNode manifestNode)
    {
        bool changed = false;
        foreach (string permission in requiredPermissions)
        {
            if (!HasPermission(manifestNode, permission))
            {
                AddPermissionNode(manifestDoc, manifestNode, permission);
                changed = true;
            }
        }

        if (changed) SaveManifest(manifestDoc);
    }

    private void RemoveAllPermissions(XmlDocument manifestDoc, XmlNode manifestNode)
    {
        bool changed = false;
        foreach (string permission in requiredPermissions)
        {
            if (HasPermission(manifestNode, permission))
            {
                RemovePermissionNode(manifestNode, permission);
                changed = true;
            }
        }

        if (changed) SaveManifest(manifestDoc);
    }

    // --- XML NODE LOGIC ---
    private bool HasPermission(XmlNode manifestNode, string permission)
    {
        XmlNodeList usesPermissions = manifestNode.SelectNodes("uses-permission");
        foreach (XmlNode node in usesPermissions)
        {
            XmlAttribute nameAttr = node.Attributes["android:name"];
            if (nameAttr != null && nameAttr.Value == permission)
            {
                return true;
            }
        }
        return false;
    }

    private void AddPermissionNode(XmlDocument manifestDoc, XmlNode manifestNode, string permission)
    {
        XmlElement permissionElement = manifestDoc.CreateElement("uses-permission");
        permissionElement.SetAttribute("name", "http://schemas.android.com/apk/res/android", permission);
        manifestNode.AppendChild(permissionElement);
    }

    private void RemovePermissionNode(XmlNode manifestNode, string permission)
    {
        XmlNodeList usesPermissions = manifestNode.SelectNodes("uses-permission");
        foreach (XmlNode node in usesPermissions)
        {
            XmlAttribute nameAttr = node.Attributes["android:name"];
            if (nameAttr != null && nameAttr.Value == permission)
            {
                manifestNode.RemoveChild(node);
                break; // Remove one instance and break
            }
        }
    }

    private void SaveManifest(XmlDocument manifestDoc)
    {
        manifestDoc.Save(ManifestPath);
        AssetDatabase.Refresh();
        Debug.Log("✅ AndroidManifest.xml updated.");
    }

    private void CreateDefaultManifest()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath));

        // Use the project's real application id instead of a placeholder package name.
        string defaultManifest = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<manifest xmlns:android=""http://schemas.android.com/apk/res/android""
    package=""{System.Security.SecurityElement.Escape(Application.identifier)}"">
    <application />
</manifest>";

        File.WriteAllText(ManifestPath, defaultManifest);
        AssetDatabase.Refresh();
        Debug.Log("✅ AndroidManifest.xml created at: " + ManifestPath);
    }
}