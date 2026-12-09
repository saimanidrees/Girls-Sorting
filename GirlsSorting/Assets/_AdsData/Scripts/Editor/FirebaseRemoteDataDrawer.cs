using UnityEngine;
using UnityEditor;

[CustomPropertyDrawer(typeof(FinzAnalysisManager.FirebaseRemoteData))]
public class FirebaseRemoteDataDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        // Get all the serialized properties from your class
        SerializedProperty nameProp = property.FindPropertyRelative("name");
        SerializedProperty typeProp = property.FindPropertyRelative("type");
        SerializedProperty numProp = property.FindPropertyRelative("DefaultValue_Number");
        SerializedProperty strProp = property.FindPropertyRelative("DefaultValue_String");
        SerializedProperty boolProp = property.FindPropertyRelative("DefaultValue_Boolean");
        SerializedProperty jsonProp = property.FindPropertyRelative("DefaultValue_Json");
        SerializedProperty onFetchedProp = property.FindPropertyRelative("onFetched");

        // Calculate a standard line rect
        Rect fieldRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);

        // 1. Draw Name
        EditorGUI.PropertyField(fieldRect, nameProp);
        fieldRect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        // 2. Draw Type Enum
        EditorGUI.PropertyField(fieldRect, typeProp);
        fieldRect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        // 3. Draw Conditional Field based on DataType Enum selection
        int enumIndex = typeProp.enumValueIndex;
        
        switch (enumIndex)
        {
            case 0: // NUMBER
                EditorGUI.PropertyField(fieldRect, numProp);
                break;
            case 1: // STRING
                EditorGUI.PropertyField(fieldRect, strProp);
                break;
            case 2: // BOOLEAN
                EditorGUI.PropertyField(fieldRect, boolProp);
                break;
            case 3: // JSON
                EditorGUI.PropertyField(fieldRect, jsonProp);
                break;
        }
        fieldRect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        // 4. Draw the RemoteEvent (UnityEvent)
        // UnityEvents can have dynamic heights, so we must ask EditorGUI for its exact height
        float eventHeight = EditorGUI.GetPropertyHeight(onFetchedProp);
        fieldRect.height = eventHeight;
        EditorGUI.PropertyField(fieldRect, onFetchedProp);

        EditorGUI.EndProperty();
    }

    // You must override GetPropertyHeight so the Unity list knows how much vertical space to allocate
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float totalHeight = 0f;

        // Space for: Name, Type, and ONE conditional field
        totalHeight += (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing) * 3;

        // Space for the UnityEvent (onFetched)
        SerializedProperty onFetchedProp = property.FindPropertyRelative("onFetched");
        totalHeight += EditorGUI.GetPropertyHeight(onFetchedProp) + EditorGUIUtility.standardVerticalSpacing;

        return totalHeight;
    }
}