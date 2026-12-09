using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevTools
{
    /// <summary>
    /// Editor shortcuts for day-to-day testing. All are listed (and rebindable) under "Dev Tools" in
    /// Edit ▸ Shortcuts; Tools ▸ Dev Tools ▸ Shortcuts shows the current keys.
    /// </summary>
    public static class DevShortcuts
    {
        public const string Category = "Dev Tools/";

        /// <summary>id → what it does, in the order the Shortcuts window lists them.</summary>
        public static readonly KeyValuePair<string, string>[] Descriptions =
        {
            new KeyValuePair<string, string>(Category + "Open Scene 1", "Open scene 1 of the Scene List"),
            new KeyValuePair<string, string>(Category + "Open Scene 2", "Open scene 2 of the Scene List"),
            new KeyValuePair<string, string>(Category + "Open Scene 3", "Open scene 3 of the Scene List"),
            new KeyValuePair<string, string>(Category + "Play From Start Scene", "Open the play scene (scene 1) and enter Play mode; stops if playing"),
            new KeyValuePair<string, string>(Category + "Clear Console", "Clear the Console"),
            new KeyValuePair<string, string>(Category + "Clear PlayerPrefs", "Delete all PlayerPrefs (the game's save lives there)"),
            new KeyValuePair<string, string>(Category + "Reset Time Scale", "Set Time.timeScale back to 1"),
            new KeyValuePair<string, string>(Category + "Copy Transform", "Copy the selected object's transform (and RectTransform layout)"),
            new KeyValuePair<string, string>(Category + "Paste Transform", "Paste the copied transform onto every selected object"),
        };

        // ------------------------------------------------------------------ scenes

        [Shortcut(Category + "Open Scene 1", KeyCode.F1)]
        static void OpenScene1() { OpenSlot(0); }

        [Shortcut(Category + "Open Scene 2", KeyCode.F2)]
        static void OpenScene2() { OpenSlot(1); }

        [Shortcut(Category + "Open Scene 3", KeyCode.F3)]
        static void OpenScene3() { OpenSlot(2); }

        [Shortcut(Category + "Play From Start Scene", KeyCode.F5)]
        static void PlayFromStart()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                Notify("Play mode stopped");
                return;
            }
            DevSceneList list = DevSceneList.Instance;
            if (!OpenScene(list.Get(list.playScene), list)) return;
            EditorApplication.isPlaying = true;
        }

        public static void OpenSlot(int index)
        {
            DevSceneList list = DevSceneList.Instance;
            DevSceneList.Entry entry = list.Get(index);
            if (EditorApplication.isPlaying)
            {
                if (entry == null || entry.scene == null || !list.loadInPlayMode)
                {
                    Notify("Stop Play mode first");
                    return;
                }
                // no Build Settings needed: the editor can load any scene asset into Play mode
                EditorSceneManager.LoadSceneInPlayMode(entry.Path, new LoadSceneParameters(LoadSceneMode.Single));
                Notify("Loaded " + entry.Name);
                return;
            }
            OpenScene(entry, list);
        }

        public static bool OpenScene(DevSceneList.Entry entry, DevSceneList list)
        {
            if (entry == null || entry.scene == null)
            {
                Notify("No scene in that slot. Tools ▸ Dev Tools ▸ Scene Settings");
                return false;
            }
            if (list.askToSave && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(entry.Path, OpenSceneMode.Single);
            Notify(entry.Name);
            return true;
        }

        // ------------------------------------------------------------------ console, prefs, time

        [Shortcut(Category + "Clear Console", KeyCode.Alpha4)]
        public static void ClearConsole()
        {
            Type entries = Type.GetType("UnityEditor.LogEntries, UnityEditor");
            MethodInfo clear = entries != null ? entries.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public) : null;
            if (clear != null) clear.Invoke(null, null);
            Notify("Console cleared");
        }

        [Shortcut(Category + "Clear PlayerPrefs", KeyCode.Alpha5)]
        public static void ClearPlayerPrefs()
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            Notify("PlayerPrefs cleared");
            Debug.Log("Dev Tools: PlayerPrefs cleared (game progress reset).");
        }

        [Shortcut(Category + "Reset Time Scale", KeyCode.Alpha6)]
        public static void ResetTimeScale()
        {
            Time.timeScale = 1f;
            Notify("Time scale 1");
        }

        // ------------------------------------------------------------------ transform clipboard

        struct Copied
        {
            public bool valid;
            public string from;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
            public bool rect;
            public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
        }

        static Copied _copied;

        public static bool HasCopy { get { return _copied.valid; } }
        public static string CopySource { get { return _copied.from; } }

        [Shortcut(Category + "Copy Transform", KeyCode.Alpha7)]
        public static void CopyTransform()
        {
            Transform t = Selection.activeTransform;
            if (t == null)
            {
                Notify("Select an object to copy");
                return;
            }
            _copied = new Copied
            {
                valid = true,
                from = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale
            };
            var rt = t as RectTransform;
            if (rt != null)
            {
                _copied.rect = true;
                _copied.anchorMin = rt.anchorMin;
                _copied.anchorMax = rt.anchorMax;
                _copied.pivot = rt.pivot;
                _copied.anchoredPosition = rt.anchoredPosition;
                _copied.sizeDelta = rt.sizeDelta;
            }
            Notify("Copied " + t.name);
        }

        [Shortcut(Category + "Paste Transform", KeyCode.Alpha8)]
        public static void PasteTransform()
        {
            if (!_copied.valid)
            {
                Notify("Nothing copied yet (7)");
                return;
            }
            Transform[] targets = Selection.transforms;
            if (targets.Length == 0)
            {
                Notify("Select objects to paste onto");
                return;
            }
            Undo.RecordObjects(targets, "Paste Transform");
            foreach (Transform t in targets)
            {
                var rt = t as RectTransform;
                if (rt != null && _copied.rect)
                {
                    rt.anchorMin = _copied.anchorMin;
                    rt.anchorMax = _copied.anchorMax;
                    rt.pivot = _copied.pivot;
                    rt.anchoredPosition = _copied.anchoredPosition;
                    rt.sizeDelta = _copied.sizeDelta;
                    rt.localRotation = _copied.rotation;
                    rt.localScale = _copied.scale;
                }
                else
                {
                    t.localPosition = _copied.position;
                    t.localRotation = _copied.rotation;
                    t.localScale = _copied.scale;
                }
            }
            Notify("Pasted onto " + (targets.Length == 1 ? targets[0].name : targets.Length + " objects"));
        }

        // ------------------------------------------------------------------ windows

        [MenuItem("Tools/Dev Tools/Scene Settings", false, 1)]
        static void OpenSceneSettings() { DevSceneSettingsWindow.Open(); }

        [MenuItem("Tools/Dev Tools/Shortcuts", false, 2)]
        static void OpenShortcutList() { DevShortcutsWindow.Open(); }

        // ------------------------------------------------------------------ feedback

        /// <summary>A short message over the window that has focus (or the Scene view).</summary>
        static void Notify(string message)
        {
            EditorWindow window = EditorWindow.focusedWindow != null ? EditorWindow.focusedWindow : SceneView.lastActiveSceneView;
            if (window != null) window.ShowNotification(new GUIContent(message), 1.2f);
        }
    }
}
