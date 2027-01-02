using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Draws one finger's limits on a single line: name, mode and value.</summary>
    [CustomPropertyDrawer(typeof(FingerConstraints))]
    public class FingerConstraintDrawer : PropertyDrawer
    {
        private const float ModeWidth = 62f;
        private const float NumberWidth = 38f;
        private const float Space = 4f;

        private static readonly GUIContent[] Modes =
        {
            new("Free", "The finger follows the player's own finger."),
            new("Range", "The player's finger moves it between the two values."),
            new("Fixed", "The finger stays at one value.")
        };

        /// <summary>The mode in effect. Data saved before modes existed is read the way FingerConstraints.Mode reads it.</summary>
        internal static FingerConstraintMode ResolveMode(SerializedProperty property)
        {
            return new FingerConstraints
            {
                mode = (FingerConstraintMode)property.FindPropertyRelative("mode").intValue,
                locked = property.FindPropertyRelative("locked").boolValue,
                min = property.FindPropertyRelative("min").floatValue,
                max = property.FindPropertyRelative("max").floatValue
            }.Mode;
        }

        /// <summary>Writes the mode and keeps the legacy locked flag in sync.</summary>
        internal static void WriteMode(SerializedProperty property, FingerConstraintMode mode)
        {
            property.FindPropertyRelative("mode").intValue = (int)mode;
            property.FindPropertyRelative("locked").boolValue = mode == FingerConstraintMode.Fixed;
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);
            var area = EditorGUI.PrefixLabel(position, label);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var mode = ResolveMode(property);
            EditorGUI.BeginChangeCheck();
            int chosen = EditorGUI.Popup(new Rect(area.x, area.y, ModeWidth, area.height), Mathf.Clamp((int)mode - 1, 0, 2), Modes);
            if (EditorGUI.EndChangeCheck())
            {
                mode = (FingerConstraintMode)(chosen + 1);
                WriteMode(property, mode);
            }

            area.xMin += ModeWidth + Space;
            if (mode == FingerConstraintMode.Range) DrawRange(area, property);
            else if (mode == FingerConstraintMode.Fixed) DrawFixed(area, property);

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        private static void DrawRange(Rect area, SerializedProperty property)
        {
            var minProperty = property.FindPropertyRelative("min");
            var maxProperty = property.FindPropertyRelative("max");
            float min = minProperty.floatValue;
            float max = maxProperty.floatValue;

            EditorGUI.BeginChangeCheck();
            min = EditorGUI.FloatField(new Rect(area.x, area.y, NumberWidth, area.height), Rounded(min));
            max = EditorGUI.FloatField(new Rect(area.xMax - NumberWidth, area.y, NumberWidth, area.height), Rounded(max));
            bool typed = EditorGUI.EndChangeCheck();

            EditorGUI.BeginChangeCheck();
            var slider = new Rect(area.x + NumberWidth + Space, area.y, area.width - 2f * (NumberWidth + Space), area.height);
            if (slider.width > 20f) EditorGUI.MinMaxSlider(slider, ref min, ref max, 0f, 1f);
            if (!EditorGUI.EndChangeCheck() && !typed) return;

            minProperty.floatValue = Mathf.Clamp01(Mathf.Min(min, max));
            maxProperty.floatValue = Mathf.Clamp01(Mathf.Max(min, max));
        }

        // Fixed keeps its value in min and leaves max alone, so switching back to Range restores the range.
        private static void DrawFixed(Rect area, SerializedProperty property)
        {
            var value = property.FindPropertyRelative("min");
            EditorGUI.BeginChangeCheck();
            float changed = EditorGUI.Slider(area, value.floatValue, 0f, 1f);
            if (EditorGUI.EndChangeCheck()) value.floatValue = changed;
        }

        private static float Rounded(float value) => Mathf.Round(value * 100f) / 100f;
    }
}
