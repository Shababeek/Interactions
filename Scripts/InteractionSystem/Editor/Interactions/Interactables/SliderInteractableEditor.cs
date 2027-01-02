using UnityEditor;
using UnityEngine;
using Shababeek.Interactions;

namespace Shababeek.Interactions.Editors
{
    [CustomEditor(typeof(SliderInteractable))]
    [CanEditMultipleObjects]
    public class SliderInteractableEditor : LinearInteractableEditor
    {
        private SliderInteractable _slider;
        private SerializedProperty _numberOfStepsProp;
        private SerializedProperty _startingStepProp;
        private SerializedProperty _onStepChangedProp;
        private SerializedProperty _onStepConfirmedProp;
        private SerializedProperty _onMovedProp;
        private SerializedProperty _currentStepProp;

        protected override void OnEnable()
        {
            base.OnEnable();
            _slider = (SliderInteractable)target;

            _numberOfStepsProp = serializedObject.FindProperty("numberOfSteps");
            _startingStepProp = serializedObject.FindProperty("startingStep");
            _onStepChangedProp = serializedObject.FindProperty("onStepChanged");
            _onStepConfirmedProp = serializedObject.FindProperty("onStepConfirmed");
            _onMovedProp = serializedObject.FindProperty("onMoved");
            _currentStepProp = serializedObject.FindProperty("currentStep");
        }

        protected override string Summary => "A handle that slides along a rail and snaps to the nearest step when let go.";

        protected override void DrawCustomProperties()
        {
            base.DrawCustomProperties();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Steps", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_numberOfStepsProp, new GUIContent("Number Of Steps"));
            EditorGUILayout.PropertyField(_startingStepProp, new GUIContent("Starting Step"));

            int steps = Mathf.Max(2, _numberOfStepsProp.intValue);
            float railLength = (_slider.LocalEnd - _slider.LocalStart).magnitude;
            float distancePerStep = steps > 1 ? railLength / (steps - 1) : 0f;
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.FloatField("Distance Per Step", distancePerStep);
            EditorGUI.EndDisabledGroup();

            DrawStepHaptics();
        }

        protected override bool ReturnsAlways => true;

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(_onStepChangedProp,
                new GUIContent("On Step Changed", "Fires with new step index when the step changes"));
            EditorGUILayout.PropertyField(_onStepConfirmedProp,
                new GUIContent("On Step Confirmed", "Fires with step index when snap completes"));
            EditorGUILayout.PropertyField(_onMovedProp,
                new GUIContent("On Moved", "Fires continuously with normalized position (0-1)"));
        }

        protected override void DrawCustomDebugInfo()
        {
            base.DrawCustomDebugInfo();

            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.PropertyField(_currentStepProp, new GUIContent("Current Step"));
            EditorGUI.EndDisabledGroup();
        }

        private void OnSceneGUI()
        {
            DrawRailHandles();

            if (_slider == null || _slider.InteractableObject == null) return;

            // Draw step markers along the rail
            Transform tr = _slider.transform;
            Vector3 worldStart = tr.TransformPoint(_slider.LocalStart);
            Vector3 worldEnd = tr.TransformPoint(_slider.LocalEnd);
            float size = HandleUtility.GetHandleSize(Vector3.Lerp(worldStart, worldEnd, 0.5f));

            int steps = Mathf.Max(2, _numberOfStepsProp.intValue);
            for (int i = 0; i < steps; i++)
            {
                float t = (float)i / (steps - 1);
                Vector3 pos = Vector3.Lerp(worldStart, worldEnd, t);
                bool active = Application.isPlaying && i == _currentStepProp.intValue;
                Handles.color = active ? Color.green : Color.cyan;
                Handles.SphereHandleCap(0, pos, Quaternion.identity, size * 0.035f, EventType.Repaint);
            }
        }
    }
}
