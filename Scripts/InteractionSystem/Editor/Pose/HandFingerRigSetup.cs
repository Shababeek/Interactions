using System.Collections.Generic;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Fills in and adds the <see cref="HandFingerRig"/> that Auto-Fit needs on hand prefabs.</summary>
    public static class HandFingerRigSetup
    {
        private const float FingerRadius = 0.008f;

        /// <summary>
        /// Fills a rig's finger bones from the hand's avatar or finger masks. Adds small tip objects where the
        /// skeleton ends before the fingertip. Returns false and changes nothing when a finger cannot be found.
        /// </summary>
        public static bool Populate(HandFingerRig rig, HandData data, out string message)
        {
            var hand = rig.GetComponentInParent<HandPoseController>(true);
            if (!hand)
            {
                message = "The rig must be on or under a Hand Pose Controller.";
                return false;
            }

            var joints = HandJoints.Find(hand, data ? data : hand.HandData, out message);
            if (joints == null) return false;

            var fingers = new HandFingerRig.FingerBones[5];
            for (int f = 0; f < fingers.Length; f++)
            {
                var bones = joints[f];
                fingers[f] = new HandFingerRig.FingerBones
                {
                    tip = FindOrAddTip(joints, f),
                    mid = bones[bones.Length - 2],
                    radius = FingerRadius
                };
            }

            rig.SetFingers(fingers);
            message = "All five fingers found.";
            return true;
        }

        private static Transform FindOrAddTip(HandJoints joints, int finger)
        {
            var last = joints[finger][joints[finger].Length - 1];
            var end = HandJoints.EndBoneOf(last);
            if (end) return end;

            // The probe has a radius of its own, so it sits that far inside the skin.
            var tip = joints.TipOf(finger);
            float inset = FingerRadius / Mathf.Max(1e-6f, Mathf.Abs(last.lossyScale.x));
            var added = new GameObject($"{(FingerName)finger}Tip").transform;
            Undo.RegisterCreatedObjectUndo(added.gameObject, "Add finger tip");
            added.SetParent(last, false);
            added.localPosition = tip.normalized * Mathf.Max(0f, tip.magnitude - inset);
            return added;
        }

        /// <summary>Adds a filled-in rig to a hand prefab asset and saves it. Returns false and changes nothing when it cannot.</summary>
        public static bool AddToPrefab(HandPoseController prefab, HandData data, out string message)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab"))
            {
                message = $"'{prefab.name}' is not a prefab asset.";
                return false;
            }

            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var hand = root.GetComponentInChildren<HandPoseController>(true);
                var rig = root.GetComponentInChildren<HandFingerRig>(true);
                if (rig && rig.IsValid)
                {
                    message = "Already has a complete rig.";
                    return true;
                }

                if (!rig) rig = hand.gameObject.AddComponent<HandFingerRig>();
                if (!Populate(rig, data, out message)) return false;
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) message = $"Could not save '{path}'.";
                return saved;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Adds a rig to every hand prefab used by a Hand Data asset that lacks one. Returns one line per prefab.</summary>
        public static List<string> AddToAllHands()
        {
            var report = new List<string>();
            var done = new HashSet<HandPoseController>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(HandData)))
            {
                var data = AssetDatabase.LoadAssetAtPath<HandData>(AssetDatabase.GUIDToAssetPath(guid));
                if (!data) continue;
                foreach (var prefab in new[] { data.LeftHandPrefab, data.RightHandPrefab })
                {
                    if (!prefab || !done.Add(prefab)) continue;
                    bool ok = AddToPrefab(prefab, data, out string message);
                    report.Add($"{(ok ? "OK" : "FAILED")} {data.name} / {prefab.name}: {message}");
                }
            }

            return report;
        }

        [MenuItem("Shababeek/Add Finger Rigs To All Hands")]
        private static void AddToAllHandsMenu()
        {
            if (!EditorUtility.DisplayDialog("Add Finger Rigs",
                    "Add a Hand Finger Rig to every hand prefab that has none? Prefabs are saved.", "Add", "Cancel")) return;
            Debug.Log("[HandFingerRig]\n" + string.Join("\n", AddToAllHands()));
        }
    }
}
