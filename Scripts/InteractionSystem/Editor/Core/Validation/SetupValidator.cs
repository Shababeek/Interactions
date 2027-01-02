using System;
using System.Collections.Generic;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    public enum ValidationSeverity
    {
        Error,
        Warning
    }

    /// <summary>One problem found by the <see cref="SetupValidator"/>.</summary>
    public class ValidationIssue
    {
        public ValidationSeverity Severity;
        public string Message;
        /// <summary>The asset or scene object the problem is on. May be null.</summary>
        public Object Context;
        /// <summary>Button label for the automatic fix. Null when there is none.</summary>
        public string FixLabel;
        /// <summary>Applies the automatic fix. Null when there is none.</summary>
        public Action Fix;
    }

    /// <summary>
    /// Checks the project and the open scenes for the setup mistakes that most often stop
    /// interactions from working, and reports them as a list.
    /// </summary>
    public static class SetupValidator
    {
        /// <summary>Runs every check on the project and the open scenes.</summary>
        public static List<ValidationIssue> Run()
        {
            var issues = new List<ValidationIssue>();
            var config = FindConfig(issues);
            if (config != null) CheckConfig(config, issues);
            CheckScene(config, issues);
            return issues;
        }

        /// <summary>Checks a Config asset: layers, hand data, hand prefabs and the collision matrix.</summary>
        public static void CheckConfig(Config config, List<ValidationIssue> issues)
        {
            CheckLayer(config, "Left Hand", config.LeftHandLayer, issues);
            CheckLayer(config, "Right Hand", config.RightHandLayer, issues);
            CheckLayer(config, "Interactable", config.InteractableLayer, issues);
            CheckLayer(config, "Player", config.PlayerLayer, issues);
            CheckCollisionMatrix(config, issues);

            var handData = config.DefaultHandData;
            if (handData == null)
            {
                Add(issues, ValidationSeverity.Error, "The Config has no Hand Data. Hands cannot be created without it.", config);
                return;
            }

            CheckHandPrefab(handData, handData.LeftHandPrefab, "left", issues);
            CheckHandPrefab(handData, handData.RightHandPrefab, "right", issues);
            if (handData.Poses == null || handData.Poses.Length == 0)
                Add(issues, ValidationSeverity.Error, $"Hand Data '{handData.name}' has no poses.", handData);
        }

        /// <summary>Checks the open scenes: Camera Rig, interactables, sockets, teleport and missing scripts.</summary>
        public static void CheckScene(Config config, List<ValidationIssue> issues)
        {
            var rigs = Object.FindObjectsByType<CameraRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (rigs.Length == 0)
                Add(issues, ValidationSeverity.Warning, "No Camera Rig in the open scenes. Use Shababeek > Initialize Scene to add one.", null);
            if (rigs.Length > 1)
                Add(issues, ValidationSeverity.Warning, $"{rigs.Length} active Camera Rigs in the open scenes. Only one should be active.", rigs[1]);

            foreach (var rig in rigs)
            {
                if (rig.Config == null)
                {
                    var target = rig;
                    Add(issues, ValidationSeverity.Error, $"Camera Rig '{rig.name}' has no Config assigned.", rig,
                        config != null ? "Assign Config" : null,
                        config != null ? () => AssignConfig(target, config) : (Action)null);
                }

                if (rig.XRCamera == null)
                    Add(issues, ValidationSeverity.Error, $"Camera Rig '{rig.name}' has no XR Camera assigned.", rig);
            }

            foreach (var interactable in Object.FindObjectsByType<InteractableBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!HasSolidOrTriggerCollider(interactable))
                    Add(issues, ValidationSeverity.Warning,
                        $"'{interactable.name}' ({ObjectNames.NicifyVariableName(interactable.GetType().Name)}) has no Collider on it or its children, so a hand cannot touch it. Fine if it is only ever selected from code.",
                        interactable);
            }

            foreach (var socket in Object.FindObjectsByType<AbstractSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (socket.GetComponentInChildren<Collider>(true) == null)
                    Add(issues, ValidationSeverity.Warning,
                        $"Socket '{socket.name}' has no Collider, so objects cannot detect it.", socket);
            }

            foreach (var teleport in Object.FindObjectsByType<TeleportLocomotion>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var layers = new SerializedObject(teleport).FindProperty("teleportLayers");
                if (layers != null && layers.intValue == 0)
                    Add(issues, ValidationSeverity.Warning,
                        $"Teleport Locomotion on '{teleport.name}' has no Teleport Layers, so there is nowhere to land.", teleport);
            }

            CheckMissingScripts(issues);
        }

        private static Config FindConfig(List<ValidationIssue> issues)
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(Config));
            Config first = null;
            int count = 0;
            foreach (string guid in guids)
            {
                var config = AssetDatabase.LoadAssetAtPath<Config>(AssetDatabase.GUIDToAssetPath(guid));
                if (config == null) continue;
                count++;
                if (first == null) first = config;
            }

            if (count == 0)
                Add(issues, ValidationSeverity.Error, "No Config asset in the project. Run Shababeek > Setup Wizard to create one.", null);

            foreach (var rig in Object.FindObjectsByType<CameraRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (rig.Config != null) return rig.Config;
            return first;
        }

        private static void CheckLayer(Config config, string label, int layer, List<ValidationIssue> issues)
        {
            if (layer == 0)
                Add(issues, ValidationSeverity.Error, $"The {label} layer is not set on the Config (it is on Default).", config);
            else if (string.IsNullOrEmpty(LayerMask.LayerToName(layer)))
                Add(issues, ValidationSeverity.Error, $"The {label} layer on the Config points to layer {layer}, which has no name in Tags and Layers.", config);
        }

        private static void CheckCollisionMatrix(Config config, List<ValidationIssue> issues)
        {
            int left = config.LeftHandLayer, right = config.RightHandLayer, player = config.PlayerLayer;
            if (left == 0 || right == 0 || player == 0) return;

            bool handsHitPlayer = !Physics.GetIgnoreLayerCollision(player, left) || !Physics.GetIgnoreLayerCollision(player, right);
            bool handsHitEachOther = !Physics.GetIgnoreLayerCollision(left, right);
            if (!handsHitPlayer && !handsHitEachOther) return;

            string what = handsHitPlayer ? "The hand layers collide with the Player layer" : "The two hand layers collide with each other";
            Add(issues, ValidationSeverity.Warning, what + ". Physics hands can then push the player or jam against each other.", config,
                "Fix collision matrix", () => ApplyCollisionMatrix(left, right, player));
        }

        private static void CheckHandPrefab(HandData handData, HandPoseController prefab, string side, List<ValidationIssue> issues)
        {
            if (prefab == null)
            {
                Add(issues, ValidationSeverity.Error, $"Hand Data '{handData.name}' has no {side} hand prefab.", handData);
                return;
            }

            if (prefab.GetComponentInChildren<HandFingerRig>(true) == null)
                Add(issues, ValidationSeverity.Warning,
                    $"The {side} hand prefab '{prefab.name}' has no Hand Finger Rig. Auto-Fit and procedural grab poses need it.", prefab,
                    "Add Finger Rig", () =>
                    {
                        if (!HandFingerRigSetup.AddToPrefab(prefab, handData, out string message)) Debug.LogWarning($"[HandFingerRig] {prefab.name}: {message}", prefab);
                    });
        }

        private static void CheckMissingScripts(List<ValidationIssue> issues)
        {
            int reported = 0;
            foreach (var transform in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
                if (missing == 0) continue;
                if (reported++ >= 20) break;
                Add(issues, ValidationSeverity.Warning, $"'{transform.name}' has {missing} missing script(s).", transform.gameObject);
            }
        }

        private static bool HasSolidOrTriggerCollider(Component component)
        {
            return component.GetComponentInChildren<Collider>(true) != null;
        }

        private static void AssignConfig(CameraRig rig, Config config)
        {
            var serialized = new SerializedObject(rig);
            serialized.FindProperty("config").objectReferenceValue = config;
            serialized.ApplyModifiedProperties();
        }

        private static void ApplyCollisionMatrix(int left, int right, int player)
        {
            Physics.IgnoreLayerCollision(left, left);
            Physics.IgnoreLayerCollision(right, right);
            Physics.IgnoreLayerCollision(right, left);
            Physics.IgnoreLayerCollision(player, left);
            Physics.IgnoreLayerCollision(player, right);
            Physics.IgnoreLayerCollision(player, player);
        }

        private static void Add(List<ValidationIssue> issues, ValidationSeverity severity, string message, Object context,
            string fixLabel = null, Action fix = null)
        {
            issues.Add(new ValidationIssue { Severity = severity, Message = message, Context = context, FixLabel = fixLabel, Fix = fix });
        }
    }
}
