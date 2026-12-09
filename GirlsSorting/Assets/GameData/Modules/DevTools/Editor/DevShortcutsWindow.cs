using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace DevTools
{
    /// <summary>Lists the Dev Tools shortcuts with their current keys (as rebound in Edit ▸ Shortcuts).</summary>
    public sealed class DevShortcutsWindow : EditorWindow
    {
        Vector2 _scroll;
        GUIStyle _key;

        public static void Open()
        {
            var window = GetWindow<DevShortcutsWindow>("Shortcuts");
            window.minSize = new Vector2(460f, 320f);
            window.Show();
        }

        void OnFocus() { Repaint(); }

        void OnGUI()
        {
            if (_key == null)
            {
                _key = new GUIStyle(EditorStyles.miniButton) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            }
            DevSceneList list = DevSceneList.Instance;

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Dev Shortcuts", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("Work while any editor window has focus (not while typing in a field). " +
                                       "Change keys in Edit ▸ Shortcuts, category \"Dev Tools\".", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(6f);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var pair in DevShortcuts.Descriptions)
            {
                string binding = ShortcutManager.instance.GetShortcutBinding(pair.Key).ToString();
                if (string.IsNullOrEmpty(binding)) binding = "—";
                string what = pair.Value;
                if (pair.Key.EndsWith("Scene 1")) what += Scene(list, 0);
                else if (pair.Key.EndsWith("Scene 2")) what += Scene(list, 1);
                else if (pair.Key.EndsWith("Scene 3")) what += Scene(list, 2);
                else if (pair.Key.EndsWith("Start Scene")) what = "Open " + SceneName(list, list.playScene) + " and play; stops if playing";
                else if (pair.Key.EndsWith("Paste Transform") && DevShortcuts.HasCopy) what += "  (copied: " + DevShortcuts.CopySource + ")";

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(binding, _key, GUILayout.Width(64f), GUILayout.Height(22f));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(pair.Key.Substring(DevShortcuts.Category.Length), EditorStyles.boldLabel);
                        GUILayout.Label(what, EditorStyles.wordWrappedMiniLabel);
                    }
                }
            }
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Scene Settings")) DevSceneSettingsWindow.Open();
                if (GUILayout.Button("Rebind Keys…")) EditorApplication.ExecuteMenuItem("Edit/Shortcuts...");
            }
            EditorGUILayout.Space(4f);
        }

        static string Scene(DevSceneList list, int index)
        {
            return " — " + SceneName(list, index);
        }

        static string SceneName(DevSceneList list, int index)
        {
            DevSceneList.Entry entry = list.Get(index);
            return entry != null && entry.scene != null ? entry.Name : "(not set)";
        }
    }
}
