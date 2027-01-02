using System.Collections.Generic;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// The bending bones of each finger of a hand, base to tip. Found through the humanoid avatar on
    /// muscle-based hands and through the finger masks on the others, so it works on any rig that can be posed.
    /// </summary>
    public sealed class HandJoints
    {
        private const int JointsPerFinger = 3;
        private static readonly string[] EndBoneEndings = { "end", "tip", "nub" };

        private static readonly HumanBodyBones[] LeftBones =
        {
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal
        };

        private static readonly HumanBodyBones[] RightBones =
        {
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal
        };

        private readonly Transform[][] _fingers;

        private HandJoints(Transform[][] fingers) => _fingers = fingers;

        /// <summary>Bones of a finger (0=Thumb..4=Pinky), base to tip. Two or three of them.</summary>
        public Transform[] this[int finger] => _fingers[finger];

        /// <summary>Finds the finger bones of a hand, in a scene or inside a prefab. Returns null and a reason when it cannot.</summary>
        public static HandJoints Find(HandPoseController hand, HandData data, out string error)
        {
            error = null;
            var animator = hand.GetComponentInChildren<Animator>(true);
            if (!animator)
            {
                error = $"'{hand.name}' has no Animator.";
                return null;
            }

            bool humanoid = animator.avatar && animator.avatar.isHuman;
            if (!humanoid && !data)
            {
                error = $"'{hand.name}' has no Hand Data, so its finger masks are unknown.";
                return null;
            }

            var fingers = humanoid ? FromAvatar(animator, hand.Hand) : FromMasks(animator.transform, data);
            for (int f = 0; f < fingers.Length; f++)
            {
                if (fingers[f] != null && fingers[f].Length >= 2) continue;
                error = humanoid
                    ? $"The avatar of '{hand.name}' has no {(FingerName)f} bones."
                    : $"The {(FingerName)f} mask of '{data.name}' does not lead to finger bones in '{hand.name}'.";
                return null;
            }

            return new HandJoints(fingers);
        }

        private static Transform[][] FromAvatar(Animator animator, HandIdentifier side)
        {
            // Animator.GetBoneTransform needs a live animator, which a prefab being edited does not have.
            var byName = new Dictionary<string, Transform>();
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true)) byName.TryAdd(bone.name, bone);
            var byHumanName = new Dictionary<string, Transform>();
            foreach (var human in animator.avatar.humanDescription.human)
                if (byName.TryGetValue(human.boneName, out var bone)) byHumanName[human.humanName] = bone;

            var bones = side == HandIdentifier.Right ? RightBones : LeftBones;
            var fingers = new Transform[5][];
            for (int f = 0; f < fingers.Length; f++)
            {
                var chain = new List<Transform>();
                for (int j = 0; j < JointsPerFinger; j++)
                    if (byHumanName.TryGetValue(HumanTrait.BoneName[(int)bones[f * JointsPerFinger + j]], out var bone)) chain.Add(bone);
                fingers[f] = chain.ToArray();
            }

            return fingers;
        }

        private static Transform[][] FromMasks(Transform root, HandData data)
        {
            var masked = new HashSet<Transform>[5];
            var uses = new Dictionary<Transform, int>();
            for (int f = 0; f < masked.Length; f++)
            {
                masked[f] = new HashSet<Transform>();
                var mask = data[f];
                if (!mask) continue;
                for (int i = 0; i < mask.transformCount; i++)
                {
                    string path = mask.GetTransformPath(i);
                    if (path.Length == 0 || !mask.GetTransformActive(i)) continue;
                    var bone = root.Find(path);
                    if (!bone || IsEndBone(bone) || !masked[f].Add(bone)) continue;
                    uses[bone] = uses.TryGetValue(bone, out int count) ? count + 1 : 1;
                }
            }

            var fingers = new Transform[5][];
            for (int f = 0; f < fingers.Length; f++) fingers[f] = LongestChain(root, masked[f], uses);
            return fingers;
        }

        private static Transform[] LongestChain(Transform root, HashSet<Transform> bones, Dictionary<Transform, int> uses)
        {
            Transform deepest = null;
            int deepestLevel = -1;
            foreach (var bone in bones)
            {
                int level = 0;
                for (var parent = bone; parent != root && parent; parent = parent.parent) level++;
                if (level <= deepestLevel) continue;
                deepest = bone;
                deepestLevel = level;
            }

            // Palm bones are often in the mask too. They come first in the chain, or are shared by fingers.
            var chain = new List<Transform>();
            for (var bone = deepest; bone && bones.Contains(bone) && uses[bone] == 1 && chain.Count < JointsPerFinger; bone = bone.parent)
                chain.Insert(0, bone);
            return chain.ToArray();
        }

        private static bool IsEndBone(Transform bone)
        {
            string name = bone.name.ToLowerInvariant();
            foreach (string ending in EndBoneEndings)
                if (name.EndsWith("_" + ending) || name.EndsWith("." + ending) || name.EndsWith(" " + ending) || bone.name.EndsWith(char.ToUpperInvariant(ending[0]) + ending.Substring(1)))
                    return true;
            return false;
        }

        /// <summary>
        /// Position of the fingertip in the last bone's space: the end bone when the rig has one, otherwise
        /// the furthest skin along the finger.
        /// </summary>
        public Vector3 TipOf(int finger)
        {
            var bones = _fingers[finger];
            var last = bones[bones.Length - 1];
            var end = EndBoneOf(last);
            if (end) return end.localPosition;

            var previous = bones[bones.Length - 2];
            var direction = last.InverseTransformPoint(last.position * 2f - previous.position);
            float length = direction.magnitude;
            if (length < 1e-6f) return Vector3.zero;
            direction /= length;
            float reach = FurthestSkin(last, direction);
            return direction * (reach > 0f ? reach : length * 0.7f);
        }

        /// <summary>The bone at the fingertip, when the rig has one past the last joint.</summary>
        internal static Transform EndBoneOf(Transform last)
        {
            // Colliders and other helpers are often parented to the last bone too.
            foreach (Transform child in last)
                if (child.localPosition.sqrMagnitude > 1e-10f && child.GetComponents<Component>().Length == 1) return child;
            return null;
        }

        private static float FurthestSkin(Transform bone, Vector3 direction)
        {
            float furthest = 0f;
            foreach (var skin in bone.root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int index = System.Array.IndexOf(skin.bones, bone);
                var mesh = skin.sharedMesh;
                if (index < 0 || !mesh || !mesh.isReadable) continue;

                var toBone = mesh.bindposes[index];
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                for (int v = 0; v < weights.Length; v++)
                {
                    if (WeightOf(weights[v], index) < 0.5f) continue;
                    furthest = Mathf.Max(furthest, Vector3.Dot(toBone.MultiplyPoint3x4(vertices[v]), direction));
                }
            }

            return furthest;
        }

        private static float WeightOf(BoneWeight weight, int bone)
        {
            float total = 0f;
            if (weight.boneIndex0 == bone) total += weight.weight0;
            if (weight.boneIndex1 == bone) total += weight.weight1;
            if (weight.boneIndex2 == bone) total += weight.weight2;
            if (weight.boneIndex3 == bone) total += weight.weight3;
            return total;
        }
    }
}
