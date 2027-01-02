using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Draws a pose and its finger limits for fields outside the Pose Constrainer.</summary>
    [CustomPropertyDrawer(typeof(PoseConstrains))]
    public class PoseConstraintPropertyDrawer : PropertyDrawer
    {
        private static float Row => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return property.isExpanded ? Row * (2 + PoseAuthoring.LimitFields.Length) : EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            property.isExpanded = EditorGUI.Foldout(line, property.isExpanded, label, true);
            if (!property.isExpanded) return;

            EditorGUI.indentLevel++;
            line.y += Row;
            DrawPose(line, property.FindPropertyRelative("targetPoseIndex"));
            foreach (string finger in PoseAuthoring.LimitFields)
            {
                line.y += Row;
                EditorGUI.PropertyField(line, property.FindPropertyRelative(finger), new GUIContent(ObjectNames.NicifyVariableName(finger.Replace("FingerLimits", ""))));
            }

            EditorGUI.indentLevel--;
        }

        private static void DrawPose(Rect line, SerializedProperty index)
        {
            var config = HandPoseAssets.FindConfig();
            if (!config || !config.HandData)
            {
                EditorGUI.PropertyField(line, index, new GUIContent("Pose"));
                return;
            }

            string[] names = HandPoseAssets.NamesOf(config.HandData);
            EditorGUI.BeginChangeCheck();
            int chosen = EditorGUI.Popup(line, "Pose", Mathf.Clamp(index.intValue, 0, names.Length - 1), names);
            if (EditorGUI.EndChangeCheck()) index.intValue = chosen;
        }
    }
}
