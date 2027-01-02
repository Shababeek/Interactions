using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a door. The hinge can be dragged in the Scene view.</summary>
    [CustomEditor(typeof(DoorInteractable))]
    [CanEditMultipleObjects]
    public class DoorInteractableEditor : RotaryLeverEditor
    {
        private DoorInteractable _door;

        protected override string Summary => "A hinged door. Place it closed: 0 degrees is shut. When it starts locked, a Door Handle or your own event unlocks it.";

        protected override (string min, string max) EndNames => ("Closed", "Open");

        protected override void OnEnable()
        {
            base.OnEnable();
            _door = (DoorInteractable)target;
        }

        protected override void DrawCustomProperties()
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("startLocked"), new GUIContent("Start Locked", "Stays shut until it is unlocked."));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("hingeOffset"), new GUIContent("Hinge Offset", "From the door's origin to its hinge. Drag the handle in the Scene view to place it."));
            base.DrawCustomProperties();
        }

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onMoved"), new GUIContent("On Moved", "Raised while it moves. 0 is closed, 1 is open."));
            foreach (string field in new[] { "onOpened", "onClosed", "onUnlocked", "onLocked" }) EditorGUILayout.PropertyField(serializedObject.FindProperty(field));
        }

        protected override void DrawCustomDebugInfo()
        {
            base.DrawCustomDebugInfo();
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(serializedObject.FindProperty("isLocked"));
        }

        protected override Vector3 Hinge
        {
            get
            {
                var part = _door.InteractableObject;
                // While the door is posed open its origin has swung away, so the hinge is found through its rotation.
                float swung = _door.IsPreviewingPose || Application.isPlaying ? _door.CurrentAngle : 0f;
                var (axis, _) = _door.GetRotationAxis();
                var offset = part.parent ? part.parent.TransformVector(_door.HingeOffset) : _door.HingeOffset;
                return part.position + Quaternion.AngleAxis(swung, axis) * offset;
            }
        }

        protected override void OnSceneGUI()
        {
            base.OnSceneGUI();
            if (!_door.InteractableObject) return;

            var hinge = Hinge;
            var (axis, _) = _door.GetRotationAxis();
            float size = HandleUtility.GetHandleSize(hinge);
            Handles.color = Color.yellow;
            Handles.DrawLine(hinge - axis * size * 1.5f, hinge + axis * size * 1.5f);
            Handles.Label(hinge + axis * size * 1.5f, "Hinge");
            if (_door.IsPreviewingPose || Application.isPlaying) return;

            EditorGUI.BeginChangeCheck();
            var moved = Handles.PositionHandle(hinge, _door.InteractableObject.rotation);
            if (!EditorGUI.EndChangeCheck()) return;
            var offset = moved - _door.InteractableObject.position;
            var parent = _door.InteractableObject.parent;
            serializedObject.FindProperty("hingeOffset").vector3Value = parent ? parent.InverseTransformVector(offset) : offset;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
