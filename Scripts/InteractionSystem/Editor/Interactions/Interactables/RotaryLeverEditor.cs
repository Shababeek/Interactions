using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Shared editor for everything that swings between two angles: lever, toggle switch and door. Draws the
    /// axis and limits, a preview that poses the object without play mode, and the arc in the Scene view.
    /// </summary>
    public abstract class RotaryLeverEditor : ConstrainedInteractableEditor
    {
        private const float Limit = 180f;
        private static bool _editLimits;
        private static bool _fireEvents;

        private RotaryLeverBase _lever;
        private SerializedProperty _axis;
        private SerializedProperty _range;
        private SerializedProperty _distance;
        private SerializedProperty _angle;
        private SerializedProperty _normalized;

        /// <summary>Names of the two ends, as the preview buttons show them.</summary>
        protected virtual (string min, string max) EndNames => ("Min", "Max");

        protected override void OnEnable()
        {
            base.OnEnable();
            _lever = (RotaryLeverBase)target;
            _axis = serializedObject.FindProperty("rotationAxis");
            _range = serializedObject.FindProperty("angleRange");
            _distance = serializedObject.FindProperty("projectionDistance");
            _angle = serializedObject.FindProperty("currentAngle");
            _normalized = serializedObject.FindProperty("currentNormalizedAngle");
        }

        protected override void DrawImportantSettings() => _editLimits = LimitHandles.EditButton(_editLimits, "Limits");

        protected override void DrawCustomProperties()
        {
            base.DrawCustomProperties();
            EditorGUILayout.PropertyField(_axis, new GUIContent("Rotation Axis", "The axis it swings around."));
            LimitHandles.RangeField(_range, "Angle Range", "Lowest and highest angle in degrees, measured from the pose it has in the scene.", Limit);
            EditorGUILayout.PropertyField(_distance, new GUIContent("Projection Distance", "How far the hand is assumed to be from the hinge. Larger values need more hand movement."));
            DrawPreview();
        }

        protected override void DrawCustomDebugInfo()
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(_angle, new GUIContent("Angle"));
                EditorGUILayout.PropertyField(_normalized, new GUIContent("Position (0-1)"));
            }
        }

        private void DrawPreview()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            if (!_lever.InteractableObject)
            {
                EditorGUILayout.HelpBox("Assign the moving part to preview it.", MessageType.Warning);
                return;
            }

            var range = _lever.AngleRange;
            float angle = Application.isPlaying ? _lever.CurrentAngle : _lever.PreviewAngle;
            EditorGUI.BeginChangeCheck();
            float position = EditorGUILayout.Slider(new GUIContent("Position", "Poses it between its limits. 0 is the lowest angle, 1 the highest."), Mathf.InverseLerp(range.x, range.y, angle), 0f, 1f);
            bool slid = EditorGUI.EndChangeCheck();

            EditorGUILayout.BeginHorizontal();
            bool min = GUILayout.Button(EndNames.min);
            bool max = GUILayout.Button(EndNames.max);
            bool rest;
            using (new EditorGUI.DisabledScope(Application.isPlaying || !_lever.IsPreviewingPose)) rest = GUILayout.Button(new GUIContent("Rest", "Puts it back where it was before the preview."));
            EditorGUILayout.EndHorizontal();
            _fireEvents = EditorGUILayout.ToggleLeft(new GUIContent("Raise Events While Previewing", "Also raises the change events, so what it drives reacts."), _fireEvents);

            if (min || max || slid) Pose(min ? 0f : max ? 1f : position);
            else if (rest) EndPreview();
        }

        private void Pose(float position)
        {
            foreach (RotaryLeverBase lever in targets)
            {
                if (!lever.InteractableObject) continue;
                if (Application.isPlaying)
                {
                    lever.SetAngle(Mathf.Lerp(lever.AngleRange.x, lever.AngleRange.y, position));
                    continue;
                }

                Undo.RecordObjects(new Object[] { lever, lever.InteractableObject }, "Preview Pose");
                lever.SetPreviewNormalizedAngle(position, _fireEvents);
                MarkChanged(lever);
            }

            Refresh();
        }

        private void EndPreview()
        {
            foreach (RotaryLeverBase lever in targets)
            {
                if (!lever.IsPreviewingPose) continue;
                if (lever.InteractableObject) Undo.RecordObjects(new Object[] { lever, lever.InteractableObject }, "End Preview");
                else Undo.RecordObject(lever, "End Preview");
                lever.ClearPreviewPose();
                MarkChanged(lever);
            }

            Refresh();
        }

        private static void MarkChanged(RotaryLeverBase lever)
        {
            EditorUtility.SetDirty(lever);
            if (lever.InteractableObject) EditorUtility.SetDirty(lever.InteractableObject);
        }

        // The component changed behind the serialized copy, which would otherwise write its old values back.
        private void Refresh()
        {
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        protected virtual void OnSceneGUI()
        {
            if (!_lever || !_lever.InteractableObject) return;
            serializedObject.Update();

            var pivot = Hinge;
            // Measured from the rest pose, so the arc stays put while the part swings.
            var (axis, zero) = _lever.GetRestRotationAxis();
            float radius = HandleUtility.GetHandleSize(pivot) * 1.2f;
            LimitHandles.RangeArc(pivot, axis, zero, radius, _range, Limit, _editLimits, Color.cyan);
            DrawMarks(pivot, axis, zero, radius);

            float angle = _lever.CurrentAngle;
            var tip = pivot + Quaternion.AngleAxis(angle, axis) * zero * radius;
            Handles.color = Color.yellow;
            Handles.DrawLine(pivot, tip, 3f);
            if (!_editLimits && LimitHandles.DragEnd(pivot, axis, zero, radius, ref angle, value => Mathf.Clamp(value, _lever.AngleRange.x, _lever.AngleRange.y)))
                Pose(Mathf.InverseLerp(_lever.AngleRange.x, _lever.AngleRange.y, angle));
            Handles.color = Color.white;
        }

        /// <summary>World position it swings around.</summary>
        protected virtual Vector3 Hinge => _lever.InteractableObject.position;

        /// <summary>Draws extra marks on the arc.</summary>
        protected virtual void DrawMarks(Vector3 pivot, Vector3 axis, Vector3 zero, float radius)
        {
        }
    }
}
