using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace DevTools
{
    /// <summary>Edits the Scene List: which scenes F1-F3 open, which one F5 plays, and how switching behaves.</summary>
    public sealed class DevSceneSettingsWindow : EditorWindow
    {
        SerializedObject _so;
        ReorderableList _list;
        Vector2 _scroll;

        public static void Open()
        {
            var window = GetWindow<DevSceneSettingsWindow>("Scene Settings");
            window.minSize = new Vector2(420f, 300f);
            window.Show();
        }

        void OnEnable()
        {
            Bind();
        }

        void Bind()
        {
            DevSceneList asset = DevSceneList.Instance;
            _so = new SerializedObject(asset);
            SerializedProperty scenes = _so.FindProperty("scenes");
            _list = new ReorderableList(_so, scenes, true, true, true, true);
            _list.elementHeight = EditorGUIUtility.singleLineHeight + 6f;
            _list.drawHeaderCallback = r =>
            {
                float x = r.x + 14f;
                EditorGUI.LabelField(new Rect(x, r.y, 40f, r.height), "Key", EditorStyles.miniBoldLabel);
                EditorGUI.LabelField(new Rect(x + 44f, r.y, 120f, r.height), "Label", EditorStyles.miniBoldLabel);
                EditorGUI.LabelField(new Rect(x + 168f, r.y, 200f, r.height), "Scene", EditorStyles.miniBoldLabel);
            };
            _list.drawElementCallback = (r, index, active, focused) =>
            {
                SerializedProperty entry = scenes.GetArrayElementAtIndex(index);
                r.y += 3f;
                r.height = EditorGUIUtility.singleLineHeight;
                string key = index < 3 ? "F" + (index + 1) : "—";
                EditorGUI.LabelField(new Rect(r.x, r.y, 40f, r.height), key, EditorStyles.boldLabel);
                EditorGUI.PropertyField(new Rect(r.x + 44f, r.y, 120f, r.height), entry.FindPropertyRelative("label"), GUIContent.none);
                float right = 104f;
                EditorGUI.PropertyField(new Rect(r.x + 168f, r.y, r.width - 168f - right, r.height),
                    entry.FindPropertyRelative("scene"), GUIContent.none);
                bool play = _so.FindProperty("playScene").intValue == index;
                if (GUI.Toggle(new Rect(r.xMax - right + 6f, r.y, 46f, r.height), play, "F5", EditorStyles.miniButton) && !play)
                    _so.FindProperty("playScene").intValue = index;
                if (GUI.Button(new Rect(r.xMax - 50f, r.y, 50f, r.height), "Open", EditorStyles.miniButton))
                {
                    _so.ApplyModifiedProperties();
                    DevShortcuts.OpenScene(asset.Get(index), asset);
                    GUIUtility.ExitGUI();
                }
            };
            _list.onAddCallback = l =>
            {
                int i = l.serializedProperty.arraySize;
                l.serializedProperty.arraySize++;
                SerializedProperty entry = l.serializedProperty.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("label").stringValue = string.Empty;
                entry.FindPropertyRelative("scene").objectReferenceValue = null;
            };
        }

        void OnGUI()
        {
            if (_so == null || _so.targetObject == null) Bind();
            _so.Update();

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Scene List", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("F1, F2 and F3 open the first three scenes. F5 opens the scene marked F5 and plays. " +
                                       "The Build Settings are not used.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4f);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            _list.DoLayoutList();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Open Scene"))
                {
                    var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(EditorSceneManager.GetActiveScene().path);
                    if (scene != null)
                    {
                        SerializedProperty scenes = _so.FindProperty("scenes");
                        int i = scenes.arraySize;
                        scenes.arraySize++;
                        scenes.GetArrayElementAtIndex(i).FindPropertyRelative("label").stringValue = string.Empty;
                        scenes.GetArrayElementAtIndex(i).FindPropertyRelative("scene").objectReferenceValue = scene;
                    }
                }
                if (GUILayout.Button("Select Asset")) { Selection.activeObject = _so.targetObject; EditorGUIUtility.PingObject(_so.targetObject); }
            }

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Options", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_so.FindProperty("askToSave"), new GUIContent("Ask to save before switching"));
            EditorGUILayout.PropertyField(_so.FindProperty("loadInPlayMode"), new GUIContent("F1-F3 load scene while playing"));

            EditorGUILayout.Space(10f);
            if (GUILayout.Button("Show All Shortcuts")) DevShortcutsWindow.Open();
            EditorGUILayout.EndScrollView();

            if (_so.ApplyModifiedProperties()) AssetDatabase.SaveAssetIfDirty(_so.targetObject);
        }
    }
}
