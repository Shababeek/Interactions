using UnityEditor;
using UnityEngine;
using Shababeek.Interactions;

namespace Shababeek.Interactions.Editors
{
    [CustomEditor(typeof(DrawerInteractable))]
    [CanEditMultipleObjects]
    public class DrawerInteractableEditor : LinearInteractableEditor
    {
        private SerializedProperty _onMovedProp;
        private SerializedProperty _onOpenedProp;
        private SerializedProperty _onClosedProp;

        protected override void OnEnable()
        {
            base.OnEnable();
            _onMovedProp = serializedObject.FindProperty("onMoved");
            _onOpenedProp = serializedObject.FindProperty("onOpened");
            _onClosedProp = serializedObject.FindProperty("onClosed");
        }

        protected override string Summary => "A part that slides between two points and stays where it is left, such as a drawer.";

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(_onMovedProp);
            EditorGUILayout.PropertyField(_onOpenedProp);
            EditorGUILayout.PropertyField(_onClosedProp);
        }

        private void OnSceneGUI()
        {
            DrawRailHandles();
        }
    }
}
