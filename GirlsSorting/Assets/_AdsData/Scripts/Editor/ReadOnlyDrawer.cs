using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(ReadOnlyAttribute))]
public class ReadOnlyDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        // Disable the GUI to make the field read-only
        GUI.enabled = false;
        
        // Draw the property as normal
        EditorGUI.PropertyField(position, property, label, true);
        
        // Re-enable the GUI so it doesn't affect fields drawn after this one
        GUI.enabled = true;
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        // Ensure properties like arrays/lists retain their proper height
        return EditorGUI.GetPropertyHeight(property, label, true);
    }
}