using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Hierarchy menus for the interactables that had none. They run the same builder that agents use.</summary>
    internal static class MakeIntoMenus
    {
        private const string Root = "GameObject/Shababeek/Make Into/";

        [MenuItem(Root + "Dial", priority = 106)]
        private static void Dial() => Wrap("dial");

        [MenuItem(Root + "Slider", priority = 107)]
        private static void Slider() => Wrap("slider");

        [MenuItem(Root + "Toggle Switch", priority = 108)]
        private static void ToggleSwitch() => Wrap("toggleswitch");

        [MenuItem(Root + "Door", priority = 109)]
        private static void Door() => Wrap("door");

        [MenuItem(Root + "Two Handed Grabbable", priority = 110)]
        private static void TwoHanded() => Wrap("twohanded");

        [MenuItem(Root + "Socket Item", priority = 111)]
        private static void Item() => AddTo("item");

        [MenuItem(Root + "Socket", priority = 112)]
        private static void Socket() => AddTo("socket");

        [MenuItem(Root + "Dial", true)]
        [MenuItem(Root + "Slider", true)]
        [MenuItem(Root + "Toggle Switch", true)]
        [MenuItem(Root + "Door", true)]
        [MenuItem(Root + "Two Handed Grabbable", true)]
        [MenuItem(Root + "Socket Item", true)]
        [MenuItem(Root + "Socket", true)]
        private static bool HasSelection() => Selection.activeTransform != null;

        private static void Wrap(string type) => Build(new InteractableSpec { type = type }, asPart: true);

        private static void AddTo(string type) => Build(new InteractableSpec { type = type }, asPart: false);

        private static void Build(InteractableSpec spec, bool asPart)
        {
            var selected = Selection.activeTransform;
            var result = InteractableBuilder.Build(spec, asPart ? null : selected, asPart ? selected : null);
            if (!result.ok)
            {
                EditorUtility.DisplayDialog("Make Into", result.error, "OK");
                return;
            }

            Selection.activeGameObject = result.gameObject;
            foreach (string note in result.notes) Debug.Log($"[{result.gameObject.name}] {note}", result.gameObject);
        }
    }
}
