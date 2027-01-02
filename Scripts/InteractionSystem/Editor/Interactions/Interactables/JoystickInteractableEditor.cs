using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a joystick. Its limits and projection plane can be dragged in the Scene view.</summary>
    [CustomEditor(typeof(JoystickInteractable))]
    [CanEditMultipleObjects]
    public class JoystickInteractableEditor : ConstrainedInteractableEditor
    {
        private JoystickInteractable _joystickComponent;
        private SerializedProperty _projectionPlaneHeightProp;
        private SerializedProperty _projectionMethodProp;
        private SerializedProperty _xRotationRangeProp;
        private SerializedProperty _zRotationRangeProp;
        private SerializedProperty _onRotationChangedProp;
        private SerializedProperty _isLockedProp;
        private SerializedProperty _currentRotationProp;
        private SerializedProperty _normalizedRotationProp;

        private static bool _editJoystickRange = false;
        
        private const float MaxAngleLimit = 85f;

        protected override void OnEnable()
        {
            base.OnEnable();

            _joystickComponent = (JoystickInteractable)target;
            _projectionPlaneHeightProp = serializedObject.FindProperty("projectionPlaneHeight");
            _projectionMethodProp = serializedObject.FindProperty("projectionMethod");
            _xRotationRangeProp = serializedObject.FindProperty("xRotationRange");
            _zRotationRangeProp = serializedObject.FindProperty("zRotationRange");
            _isLockedProp = serializedObject.FindProperty("isLocked");
            _onRotationChangedProp = serializedObject.FindProperty("onRotationChanged");
            _currentRotationProp = serializedObject.FindProperty("currentRotation");
            _normalizedRotationProp = serializedObject.FindProperty("normalizedRotation");
        }

        protected override string Summary => "A stick that tilts in two directions.";

        protected override void DrawCustomProperties()
        {
            base.DrawCustomProperties();
            LimitHandles.RangeField(_xRotationRangeProp, "Forward And Back", "Lowest and highest tilt around the local X axis, in degrees.", MaxAngleLimit);
            LimitHandles.RangeField(_zRotationRangeProp, "Left And Right", "Lowest and highest tilt around the local Z axis, in degrees.", MaxAngleLimit);
            EditorGUILayout.PropertyField(_projectionMethodProp, new GUIContent("Projection Method",
                "Direction Projection: only sideways hand movement tilts it, like an arcade stick.\nPlane Intersection: the height of the hand counts too, like a real joystick."));
            EditorGUILayout.PropertyField(_projectionPlaneHeightProp, new GUIContent("Projection Height", "Height of the plane the hand is measured on. Larger values need more hand movement."));
            EditorGUILayout.PropertyField(_isLockedProp);
        }

        protected override void DrawImportantSettings() => _editJoystickRange = LimitHandles.EditButton(_editJoystickRange, "Limits");

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(_onRotationChangedProp, new GUIContent("On Rotation Changed", "Raised while it moves, with its tilt."));
        }

        protected override void DrawCustomDebugInfo()
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(_currentRotationProp, new GUIContent("Angles"));
                EditorGUILayout.PropertyField(_normalizedRotationProp, new GUIContent("Position (-1 to 1)"));
            }
        }

        private void OnSceneGUI()
        {
            if (_joystickComponent == null || _joystickComponent.InteractableObject == null) return;
            
            serializedObject.Update();
            var part = _joystickComponent.InteractableObject;
            var position = part.position;
            var radius = HandleUtility.GetHandleSize(position) * 0.8f;
            // In play mode the stick tilts, and only its parent still shows where the limits are.
            var frame = Application.isPlaying && part.parent ? part.parent : part;

            // Draw projection plane
            DrawProjectionPlaneHandle(position, radius);
            
            LimitHandles.RangeArc(position, frame.right, frame.up, radius, _xRotationRangeProp, MaxAngleLimit, _editJoystickRange, Color.red);
            LimitHandles.RangeArc(position, frame.forward, frame.up, radius, _zRotationRangeProp, MaxAngleLimit, _editJoystickRange, new Color(0.4f, 0.6f, 1f));
            Handles.color = Color.white;
        }

        private void DrawProjectionPlaneHandle(Vector3 position, float radius)
        {
            Transform pivot = _joystickComponent.InteractableObject;
            float planeHeight = _joystickComponent.ProjectionPlaneHeight;
            Vector3 planeCenter = pivot.position + pivot.up * planeHeight;
            
            // Draw plane
            Handles.color = new Color(0f, 1f, 1f, 0.1f);
            Handles.DrawSolidDisc(planeCenter, pivot.up, radius);
            Handles.color = new Color(0f, 1f, 1f, 0.5f);
            Handles.DrawWireDisc(planeCenter, pivot.up, radius);
            
            // Draw support line
            Handles.color = Color.cyan;
            Handles.DrawLine(pivot.position, planeCenter);
            
            // Draw plane height handle
            EditorGUI.BeginChangeCheck();
            Vector3 newPlaneCenter = Handles.Slider(planeCenter, pivot.up, 
                HandleUtility.GetHandleSize(planeCenter) * 0.15f, Handles.ConeHandleCap, 0.01f);
            
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_joystickComponent, "Adjust Projection Plane Height");
                float newHeight = Vector3.Dot(newPlaneCenter - pivot.position, pivot.up);
                _projectionPlaneHeightProp.floatValue = Mathf.Max(0.01f, newHeight);
                serializedObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(_joystickComponent);
            }
        }
    }
}