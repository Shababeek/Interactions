using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a toggle switch.</summary>
    [CustomEditor(typeof(ToggleSwitchInteractable))]
    [CanEditMultipleObjects]
    public class ToggleSwitchInteractableEditor : RotaryLeverEditor
    {
        private SerializedProperty _steps;

        protected override string Summary => "A switch that swings like a lever and snaps to the nearest step when let go.";

        protected override void OnEnable()
        {
            base.OnEnable();
            _steps = serializedObject.FindProperty("numberOfSteps");
        }

        protected override void DrawCustomProperties()
        {
            EditorGUILayout.PropertyField(_steps, new GUIContent("Steps", "Number of positions it can rest in."));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("startingStep"), new GUIContent("Starting Step", "Step it starts on. The first is 0."));
            base.DrawCustomProperties();
            DrawStepHaptics();
        }

        protected override bool ReturnsAlways => true;

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onStepChanged"), new GUIContent("On Step Changed", "Raised with the step as it passes each one."));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onStepConfirmed"), new GUIContent("On Step Confirmed", "Raised with the step it snaps to when let go."));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onValueChanged"), new GUIContent("On Value Changed", "Raised while it moves, with its position from 0 to 1."));
        }

        protected override void DrawCustomDebugInfo()
        {
            base.DrawCustomDebugInfo();
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(serializedObject.FindProperty("currentStep"));
        }

        protected override void DrawMarks(Vector3 pivot, Vector3 axis, Vector3 zero, float radius)
        {
            var toggle = (ToggleSwitchInteractable)target;
            int steps = Mathf.Max(2, _steps.intValue);
            Handles.color = Color.yellow;
            for (int i = 0; i < steps; i++)
            {
                float angle = Mathf.Lerp(toggle.AngleRange.x, toggle.AngleRange.y, i / (steps - 1f));
                var mark = pivot + Quaternion.AngleAxis(angle, axis) * zero * radius;
                Handles.DrawWireDisc(mark, axis, radius * 0.04f);
                Handles.Label(mark, $" {i}");
            }
        }
    }
}
