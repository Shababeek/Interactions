using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Hierarchy menu entry that creates a body holster: a Body Anchor with a Socket under it.</summary>
    public static class BodyHolsterMenu
    {
        private const float DetectionRadius = 0.12f;

        [MenuItem("GameObject/Shababeek/Create/Body Holster", priority = 20)]
        public static void CreateBodyHolster()
        {
            var holster = new GameObject("Holster (Right Hip)");
            var rig = Object.FindFirstObjectByType<CameraRig>();
            if (rig != null) holster.transform.SetParent(rig.transform, false);
            holster.AddComponent<BodyAnchor>();

            var socketObject = new GameObject("Socket");
            socketObject.transform.SetParent(holster.transform, false);
            var trigger = socketObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = DetectionRadius;
            socketObject.AddComponent<Socket>();

            Undo.RegisterCreatedObjectUndo(holster, "Create Body Holster");
            Selection.activeGameObject = holster;
        }
    }
}
