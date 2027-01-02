using System;
using System.Collections.Generic;
using System.IO;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Core;
using Shababeek.ReactiveVars.Editors;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Finds the project's hands and stores custom poses in Hand Data assets.</summary>
    public static class HandPoseAssets
    {
        private const string Maker = "Hand Pose Studio";

        private static readonly string[] RotationFields = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
        private static readonly string[] PositionFields = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };

        /// <summary>The Config of the open scene's Camera Rig, or the project's first Config.</summary>
        public static Config FindConfig()
        {
            var rig = Object.FindAnyObjectByType<CameraRig>();
            if (rig && rig.Config) return rig.Config;
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(Config));
            return guids.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<Config>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        /// <summary>The hand in use, or the one with this asset name. Throws when there is none.</summary>
        public static HandData FindHandData(string name = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                var config = FindConfig();
                return config && config.HandData
                    ? config.HandData
                    : throw new InvalidOperationException("The Config has no Hand Data. Name one, or assign it on the Config.");
            }

            var names = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(HandData)))
            {
                var data = AssetDatabase.LoadAssetAtPath<HandData>(AssetDatabase.GUIDToAssetPath(guid));
                if (!data) continue;
                if (string.Equals(data.name, name, StringComparison.OrdinalIgnoreCase)) return data;
                names.Add(data.name);
            }

            throw new InvalidOperationException($"No Hand Data named '{name}'. There is: {string.Join(", ", names)}.");
        }

        /// <summary>Every Hand Data asset in the project that has hand prefabs, by name.</summary>
        public static HandData[] AllHands()
        {
            var hands = new List<HandData>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(HandData)))
            {
                var data = AssetDatabase.LoadAssetAtPath<HandData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data && (data.LeftHandPrefab || data.RightHandPrefab)) hands.Add(data);
            }

            hands.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            return hands.ToArray();
        }

        /// <summary>Index of a pose by name, as used by pose constraints. Throws when there is none.</summary>
        public static int IndexOf(HandData data, string pose)
        {
            int index = Array.FindIndex(data.Poses, p => string.Equals(p.Name, pose, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) return index;
            throw new InvalidOperationException($"'{data.name}' has no pose '{pose}'. It has: {string.Join(", ", NamesOf(data))}.");
        }

        /// <summary>Names of the poses, in index order.</summary>
        public static string[] NamesOf(HandData data) => Array.ConvertAll(data.Poses, pose => pose.Name);

        // Clips from the first version carry the shape itself instead of the maker's name.
        private static bool IsOurs(string path)
        {
            string mark = AssetImporter.GetAtPath(path)?.userData ?? string.Empty;
            return mark == Maker || mark.Contains("\"shape\"");
        }

        /// <summary>
        /// Saves a pose into a Hand Data asset under a name, replacing the custom pose that has it. New poses go
        /// to the end of the list, so objects that use the other poses keep them. Returns the pose's index.
        /// </summary>
        internal static int Save(HandData data, string name, AnimationClip open, AnimationClip closed)
        {
            var serialized = new SerializedObject(data);
            var poses = serialized.FindProperty("poses");
            int slot = SlotOf(poses, name);
            if (slot < 0)
            {
                slot = poses.arraySize;
                poses.InsertArrayElementAtIndex(slot);
            }

            var entry = poses.GetArrayElementAtIndex(slot);
            entry.FindPropertyRelative("name").stringValue = name;
            entry.FindPropertyRelative("open").objectReferenceValue = open;
            entry.FindPropertyRelative("closed").objectReferenceValue = closed;
            entry.FindPropertyRelative("type").intValue = (int)(closed ? PoseData.PoseType.Dynamic : PoseData.PoseType.Static);
            serialized.ApplyModifiedProperties();
            data.InvalidatePoseCache();
            AssetDatabase.SaveAssetIfDirty(data);
            return IndexOf(data, name);
        }

        /// <summary>Throws when a name cannot be used for a custom pose.</summary>
        internal static void CheckName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("The pose needs a name.");
            if (name.Equals("Default", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("'Default' is the hand's own open and closed pose. Use another name.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains("/")) throw new ArgumentException($"'{name}' cannot be used as a file name.");
        }

        private static int SlotOf(SerializedProperty poses, string name)
        {
            for (int i = 0; i < poses.arraySize; i++)
            {
                var entry = poses.GetArrayElementAtIndex(i);
                string entryName = entry.FindPropertyRelative("name").stringValue;
                if (string.IsNullOrEmpty(entryName) && entry.FindPropertyRelative("open").objectReferenceValue) entryName = entry.FindPropertyRelative("open").objectReferenceValue.name;
                if (string.Equals(entryName, name, StringComparison.OrdinalIgnoreCase)) return i;
            }

            return -1;
        }

        /// <summary>Writes the hand's current bones to a clip asset next to the Hand Data, in a Poses folder.</summary>
        internal static AnimationClip WriteClip(HandData data, string fileName, HandPoseController hand)
        {
            string folder = $"{Path.GetDirectoryName(AssetDatabase.GetAssetPath(data))?.Replace('\\', '/')}/Poses";
            ReactiveAssets.EnsureFolder(folder);
            string path = $"{folder}/{data.name}_{fileName}.anim";

            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip && !IsOurs(path))
                throw new InvalidOperationException($"'{path}' exists and was not made by the pose tools. Use another name.");

            bool isNew = !clip;
            if (isNew) clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(path) };
            else
            {
                Undo.RegisterCompleteObjectUndo(clip, "Save pose");
                clip.ClearCurves();
            }

            var animator = hand.GetComponentInChildren<Animator>(true);
            if (animator.avatar && animator.avatar.isHuman) WriteMuscles(clip, animator, hand.Hand);
            else WriteBones(clip, animator.transform, data.DefaultPose.OpenAnimationClip);

            if (isNew) AssetDatabase.CreateAsset(clip, path);
            else EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);

            var importer = AssetImporter.GetAtPath(path);
            importer.userData = Maker;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        }

        // Every bone the default pose moves is written, not only the fingers: a bone that one clip moves and
        // another leaves out falls back to the model's rest pose when the hand switches between them.
        private static void WriteBones(AnimationClip clip, Transform root, AnimationClip template)
        {
            var paths = new HashSet<string>();
            foreach (var binding in AnimationUtility.GetCurveBindings(template))
                if (binding.type == typeof(Transform) && binding.path.Length > 0) paths.Add(binding.path);

            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (string path in paths)
            {
                var bone = root.Find(path);
                if (!bone) continue;
                for (int i = 0; i < RotationFields.Length; i++) Add(path, RotationFields[i], bone.localRotation[i]);
                for (int i = 0; i < PositionFields.Length; i++) Add(path, PositionFields[i], bone.localPosition[i]);
            }

            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

            void Add(string path, string field, float value)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), field));
                curves.Add(new AnimationCurve(new Keyframe(0f, value)));
            }
        }

        private static void WriteMuscles(AnimationClip clip, Animator animator, HandIdentifier side)
        {
            var pose = new HumanPose();
            using (var handler = new HumanPoseHandler(animator.avatar, animator.transform)) handler.GetHumanPose(ref pose);

            string from = side == HandIdentifier.Right ? "Right " : "Left ";
            for (int m = 0; m < HumanTrait.MuscleCount; m++)
            {
                string muscle = HumanTrait.MuscleName[m];
                if (!muscle.StartsWith(from) || !IsFingerMuscle(muscle)) continue;
                string property = FingerProperty(muscle.Substring(from.Length));
                foreach (string hand in new[] { "LeftHand.", "RightHand." })
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), hand + property), new AnimationCurve(new Keyframe(0f, pose.muscles[m])));
            }
        }

        private static bool IsFingerMuscle(string muscle)
        {
            foreach (string finger in new[] { " Thumb ", " Index ", " Middle ", " Ring ", " Little " })
                if (muscle.Contains(finger)) return true;
            return false;
        }

        // The muscle "Index 1 Stretched" is animated by the property "Index.1 Stretched".
        private static string FingerProperty(string muscle)
        {
            int space = muscle.IndexOf(' ');
            return muscle.Substring(0, space) + "." + muscle.Substring(space + 1);
        }
    }
}
