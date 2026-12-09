using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DevTools
{
    /// <summary>
    /// The scenes the dev shortcuts open (F1, F2, F3, …) and the one F5 plays. Kept here instead of in the Build
    /// Settings, so the list can hold test scenes and its order never depends on the build.
    /// </summary>
    [CreateAssetMenu(menuName = "Dev Tools/Scene List", fileName = "DevSceneList")]
    public sealed class DevSceneList : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Shown in the Scene Settings and Shortcuts windows. Empty = the scene's file name.")]
            public string label;
            public SceneAsset scene;

            public string Path { get { return scene != null ? AssetDatabase.GetAssetPath(scene) : null; } }
            public string Name { get { return !string.IsNullOrEmpty(label) ? label : scene != null ? scene.name : "(empty)"; } }
        }

        [Tooltip("Scene 1 opens with F1, scene 2 with F2, scene 3 with F3.")]
        public List<Entry> scenes = new List<Entry>();

        [Tooltip("F5 opens this scene (index into the list) and enters Play mode.")]
        public int playScene;

        [Tooltip("Ask to save changed scenes before a shortcut opens another one. Off = changes are discarded.")]
        public bool askToSave = true;

        [Tooltip("While playing, F1-F3 load the scene into Play mode instead of stopping.")]
        public bool loadInPlayMode = true;

        const string DefaultPath = "Assets/DevTools/Editor/DevSceneList.asset";

        /// <summary>The project's list (the first one found), made with sensible defaults when there is none.</summary>
        public static DevSceneList Instance
        {
            get
            {
                if (_instance != null) return _instance;
                string[] guids = AssetDatabase.FindAssets("t:" + nameof(DevSceneList));
                if (guids.Length > 0)
                {
                    _instance = AssetDatabase.LoadAssetAtPath<DevSceneList>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    if (_instance != null) return _instance;
                }
                _instance = CreateInstance<DevSceneList>();
                foreach (string path in new[]
                         {
                             "Assets/GameData/Scenes/Splash.unity",
                             "Assets/GameData/Scenes/GamePlay.unity",
                             "Assets/GameData/RunwaySort/Scenes/Demo.unity"
                         })
                {
                    var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                    if (scene != null) _instance.scenes.Add(new Entry { scene = scene });
                }
                AssetDatabase.CreateAsset(_instance, DefaultPath);
                AssetDatabase.SaveAssets();
                return _instance;
            }
        }

        static DevSceneList _instance;

        public Entry Get(int index)
        {
            return index >= 0 && index < scenes.Count ? scenes[index] : null;
        }
    }
}
