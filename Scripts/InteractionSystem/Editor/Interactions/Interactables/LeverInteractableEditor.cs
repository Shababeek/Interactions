using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Inspector of a lever.</summary>
    [CustomEditor(typeof(LeverInteractable))]
    [CanEditMultipleObjects]
    public class LeverInteractableEditor : RotaryLeverEditor
    {
        protected override string Summary => "A lever that stays where it is left, anywhere between its two limits.";

        protected override void DrawCustomEvents()
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("onLeverChanged"), new GUIContent("On Lever Changed", "Raised while it moves, with its position from 0 to 1."));
        }
    }
}
