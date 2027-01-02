using System;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>The range slider, edit button and Scene view arc shared by everything that turns or slides between two limits.</summary>
    internal static class LimitHandles
    {
        private const float NumberWidth = 50f;
        private const float SmallestRange = 1f;
        private static readonly Color Fill = new(0.3f, 0.7f, 1f, 0.15f);

        /// <summary>A button that turns Scene view handles on and off, and says so.</summary>
        public static bool EditButton(bool editing, string what)
        {
            var content = new GUIContent($" Edit {what} In Scene View", EditorGUIUtility.IconContent("EditCollider").image, $"Shows handles in the Scene view for dragging the {what.ToLowerInvariant()}.");
            return GUILayout.Toggle(editing, content, GUI.skin.button, GUILayout.Height(22f));
        }

        /// <summary>One line with a minimum, a slider and a maximum in degrees. Objects with different ranges keep theirs until it is used.</summary>
        public static void RangeField(SerializedProperty range, string label, string tooltip, float limit)
        {
            var line = EditorGUILayout.GetControlRect();
            var content = EditorGUI.BeginProperty(line, new GUIContent(label, tooltip), range);
            var area = EditorGUI.PrefixLabel(line, content);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            float min = range.vector2Value.x;
            float max = range.vector2Value.y;

            EditorGUI.BeginChangeCheck();
            EditorGUI.showMixedValue = range.hasMultipleDifferentValues;
            min = EditorGUI.DelayedFloatField(new Rect(area.x, area.y, NumberWidth, area.height), Rounded(min));
            max = EditorGUI.DelayedFloatField(new Rect(area.xMax - NumberWidth, area.y, NumberWidth, area.height), Rounded(max));
            bool typed = EditorGUI.EndChangeCheck();

            EditorGUI.BeginChangeCheck();
            EditorGUI.MinMaxSlider(new Rect(area.x + NumberWidth + 4f, area.y, area.width - 2f * NumberWidth - 8f, area.height), ref min, ref max, -limit, limit);
            bool slid = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = false;
            if (typed || slid) range.vector2Value = Clamp(min, max, limit);

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        /// <summary>Draws a range as an arc. While editing, its ends can be dragged. Returns whether the range changed.</summary>
        public static bool RangeArc(Vector3 pivot, Vector3 axis, Vector3 zero, float radius, SerializedProperty range, float limit, bool editing, Color color, string name = "")
        {
            var value = range.vector2Value;
            var from = Quaternion.AngleAxis(value.x, axis) * zero;
            var to = Quaternion.AngleAxis(value.y, axis) * zero;

            Handles.color = new Color(color.r, color.g, color.b, Fill.a);
            Handles.DrawSolidArc(pivot, axis, from, value.y - value.x, radius);
            Handles.color = color;
            Handles.DrawWireArc(pivot, axis, from, value.y - value.x, radius);
            Handles.Label(pivot + from * (radius * 1.05f), $"{name}{value.x:0.#}°");
            Handles.Label(pivot + to * (radius * 1.05f), $"{name}{value.y:0.#}°");
            if (!editing) return false;

            bool changed = DragEnd(pivot, axis, zero, radius, ref value.x, angle => Mathf.Clamp(angle, -limit, range.vector2Value.y - SmallestRange));
            changed |= DragEnd(pivot, axis, zero, radius, ref value.y, angle => Mathf.Clamp(angle, range.vector2Value.x + SmallestRange, limit));
            if (!changed) return false;

            range.vector2Value = value;
            range.serializedObject.ApplyModifiedProperties();
            return true;
        }

        /// <summary>A handle that turns around a pivot. Returns whether it was dragged.</summary>
        public static bool DragEnd(Vector3 pivot, Vector3 axis, Vector3 zero, float radius, ref float angle, Func<float, float> clamp)
        {
            var position = pivot + Quaternion.AngleAxis(angle, axis) * zero * radius;
            EditorGUI.BeginChangeCheck();
            var dragged = Handles.FreeMoveHandle(position, HandleUtility.GetHandleSize(position) * 0.08f, Vector3.zero, Handles.DotHandleCap);
            if (!EditorGUI.EndChangeCheck()) return false;
            angle = clamp(Vector3.SignedAngle(zero, Vector3.ProjectOnPlane(dragged - pivot, axis), axis));
            return true;
        }

        private static Vector2 Clamp(float min, float max, float limit)
        {
            min = Mathf.Clamp(min, -limit, limit - SmallestRange);
            return new Vector2(min, Mathf.Clamp(max, min + SmallestRange, limit));
        }

        private static float Rounded(float value) => Mathf.Round(value * 10f) / 10f;
    }
}
