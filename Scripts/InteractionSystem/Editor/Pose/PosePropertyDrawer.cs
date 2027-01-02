using Shababeek.Interactions.Animations;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Draws a hand pose: name and kind on one line, then its clips.</summary>
    [CustomPropertyDrawer(typeof(PoseData))]
    public class PosePropertyDrawer : PropertyDrawer
    {
        private const float KindWidth = 120f;
        private static readonly string[] Kinds = { "Opens and closes", "Single pose" };

        private static float Row => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        private static bool IsSingle(SerializedProperty property) => property.FindPropertyRelative("type").intValue == (int)PoseData.PoseType.Static;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Row * (IsSingle(property) ? 2 : 3);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(new Rect(line.x, line.y, line.width - KindWidth - 4f, line.height), property.FindPropertyRelative("name"), new GUIContent("Name"));

            var kind = property.FindPropertyRelative("type");
            EditorGUI.BeginChangeCheck();
            int chosen = EditorGUI.Popup(new Rect(line.xMax - KindWidth, line.y, KindWidth, line.height), kind.intValue, Kinds);
            if (EditorGUI.EndChangeCheck()) kind.intValue = chosen;

            bool single = IsSingle(property);
            line.y += Row;
            EditorGUI.PropertyField(line, property.FindPropertyRelative("open"), new GUIContent(single ? "Clip" : "Open Clip"));
            if (single) return;
            line.y += Row;
            EditorGUI.PropertyField(line, property.FindPropertyRelative("closed"), new GUIContent("Closed Clip"));
        }
    }
}
