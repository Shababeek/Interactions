using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Shared Inspector of interactables whose part moves along a fixed path.</summary>
    [CustomEditor(typeof(ConstrainedInteractableBase))]
    public abstract class ConstrainedInteractableEditor : InteractableBaseEditor
    {
        private SerializedProperty _part;
        private SerializedProperty _returns;
        private SerializedProperty _returnSpeed;

        protected override void OnEnable()
        {
            base.OnEnable();
            _part = serializedObject.FindProperty("interactableObject");
            _returns = serializedObject.FindProperty("returnWhenDeselected");
            _returnSpeed = serializedObject.FindProperty("returnSpeed");
        }

        protected override void DrawCustomProperties()
        {
            var scale = ((Component)target).transform.localScale;
            if (!Mathf.Approximately(scale.x, scale.y) || !Mathf.Approximately(scale.y, scale.z))
                EditorGUILayout.HelpBox("This object is scaled unevenly, which skews the hand and the movement. Use one number for all three axes here, and stretch the mesh inside it instead.", MessageType.Warning);

            EditorGUILayout.PropertyField(_part, new GUIContent("Moving Part", "The piece that moves, such as the arm of a lever and not the whole lever."));
            if (!_part.hasMultipleDifferentValues && !_part.objectReferenceValue) EditorGUILayout.HelpBox("Nothing moves until a part is assigned.", MessageType.Warning);
            if (!ReturnsAlways) EditorGUILayout.PropertyField(_returns, new GUIContent("Return When Let Go", "Goes back to where it started when the hand lets go."));
            if (ReturnsAlways || _returns.boolValue) EditorGUILayout.PropertyField(_returnSpeed, new GUIContent(ReturnsAlways ? "Snap Speed" : "Return Speed", "How fast it moves when let go."));
        }

        /// <summary>True when letting go always moves the part, whatever the setting says.</summary>
        protected virtual bool ReturnsAlways => false;
    }
}
