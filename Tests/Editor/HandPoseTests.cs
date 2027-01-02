using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shababeek.Interactions.Animations;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Core;
using Shababeek.Interactions.Editors;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    /// <summary>Runs against every hand in the project, because each has a skeleton of its own.</summary>
    public class HandPoseTests
    {
        private static IEnumerable<string> Hands => AssetDatabase.FindAssets("t:HandData").Select(AssetDatabase.GUIDToAssetPath);

        private static HandData Load(string path)
        {
            var data = AssetDatabase.LoadAssetAtPath<HandData>(path);
            if (!data.LeftHandPrefab || !data.RightHandPrefab) Assert.Ignore("No hand prefabs.");
            return data;
        }

        [TestCaseSource(nameof(Hands))]
        public void Finds_every_finger(string path)
        {
            var data = Load(path);
            foreach (var hand in new[] { data.LeftHandPrefab, data.RightHandPrefab })
                Assert.IsNotNull(HandJoints.Find(hand, data, out string error), $"{hand.name}: {error}");
        }

        [TestCaseSource(nameof(Hands))]
        public void Every_joint_reads_back_as_it_was_set(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            var model = stage.Model();
            var shape = new HandPoseShape();
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < model.JointCount(f); j++)
                {
                    shape.fingers[f].joints[j].bend = -25f + 17f * f + 9f * j;
                    shape.fingers[f].joints[j].side = 20f - 11f * f;
                    shape.fingers[f].joints[j].twist = -15f + 8f * j;
                }

            stage.ShowShape(shape);
            var read = model.Read();
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < model.JointCount(f); j++)
                {
                    Assert.AreEqual(shape.fingers[f].joints[j].bend, read.fingers[f].joints[j].bend, 0.1f, $"bend {f} {j}");
                    Assert.AreEqual(shape.fingers[f].joints[j].side, read.fingers[f].joints[j].side, 0.1f, $"side {f} {j}");
                    Assert.AreEqual(shape.fingers[f].joints[j].twist, read.fingers[f].joints[j].twist, 0.1f, $"twist {f} {j}");
                }
        }

        [TestCaseSource(nameof(Hands))]
        public void A_saved_pose_reads_exactly(string path)
        {
            var data = Load(path);
            using var stage = new HandPoseStage(data, HandIdentifier.Right);
            for (int pose = 0; pose < data.Poses.Length; pose++)
            {
                var shape = stage.ReadPose(pose, false);
                var joints = HandJoints.Find(stage.Hand, data, out _);
                var before = Enumerable.Range(0, 5).SelectMany(f => joints[f]).Select(bone => bone.localRotation).ToArray();
                stage.ShowShape(new HandPoseShape());
                stage.ShowShape(shape);
                var after = Enumerable.Range(0, 5).SelectMany(f => joints[f]).Select(bone => bone.localRotation).ToArray();
                for (int i = 0; i < before.Length; i++) Assert.Less(Quaternion.Angle(before[i], after[i]), 0.1f, $"{data.Poses[pose].Name}, joint {i}");
            }
        }

        [TestCaseSource(nameof(Hands))]
        public void Fingers_open_wider_than_relaxed_and_spread_apart(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            var model = stage.Model();
            var relaxed = model.Read();
            float TipGap() => Vector3.Distance(model.EndOf(1, model.JointCount(1) - 1), model.EndOf(4, model.JointCount(4) - 1));
            float gap = TipGap();

            var wide = relaxed.Clone();
            wide.Bend -= 20f;
            wide.Spread += 20f;
            stage.ShowShape(wide);
            Assert.Greater(TipGap(), gap * 1.1f);
            Assert.AreEqual(relaxed.fingers[2].joints[1].bend - 20f, model.Read().fingers[2].joints[1].bend, 0.1f);
        }

        [TestCaseSource(nameof(Hands))]
        public void A_joint_can_be_pointed_anywhere(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            var model = stage.Model();
            var shape = model.Read();
            var start = model.StartOf(1, 0);
            var bone = model.EndOf(1, 0) - start;
            var target = start + Quaternion.Euler(20f, -15f, 10f) * bone;
            model.PointAt(shape, 1, 0, target);
            stage.ShowShape(shape);

            // The direction and not the position: an unevenly scaled wrist changes the length of the bone as it turns.
            Assert.Less(Vector3.Angle(target - start, model.EndOf(1, 0) - start), 0.5f);
        }

        [TestCaseSource(nameof(Hands))]
        public void A_second_picture_shows_the_new_shape(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            var shape = stage.ReadPose(0, false);
            stage.HoldFraming();
            stage.ShowShape(shape);
            var before = Pixels(stage);
            shape.Bend += 40f;
            stage.ShowShape(shape);
            var after = Pixels(stage);
            Assert.Greater(before.Where((pixel, i) => Mathf.Abs(pixel.r - after[i].r) + Mathf.Abs(pixel.g - after[i].g) > 30).Count(), 20, "The picture still shows the old shape.");
        }

        [TestCaseSource(nameof(Hands))]
        public void Nothing_poses_the_hand_by_itself(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            Assert.IsFalse(stage.Hand.isActiveAndEnabled);
            Assert.AreEqual(UnityEngine.Playables.DirectorUpdateMode.Manual, stage.Hand.Graph.GetTimeUpdateMode());
        }

        [TestCaseSource(nameof(Hands))]
        public void An_object_sits_in_the_hand_as_its_grip_says(string path)
        {
            var data = Load(path);
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                item.transform.SetPositionAndRotation(new Vector3(3f, 1f, 2f), Quaternion.Euler(10f, 20f, 30f));
                var serialized = new SerializedObject(item.AddComponent<PoseConstrainer>());
                serialized.FindProperty("constraintType").intValue = (int)HandConstrainType.Constrained;
                var grip = new HandPositioning(new Vector3(0.1f, 0.02f, -0.03f), new Vector3(15f, 40f, 80f));
                GripProperties.OfObject(serialized, HandIdentifier.Right).Positioning = grip;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                using var stage = new HandPoseStage(data, HandIdentifier.Right);
                stage.ShowObject(item);
                var (position, rotation) = stage.PlaceInHand(HandIdentifier.Right);

                // Seen from the object placed there, the hand is where the grip puts it.
                var hand = Quaternion.Inverse(rotation);
                Assert.Less(Vector3.Distance(grip.positionOffset, hand * -position), 0.0001f);
                Assert.Less(Quaternion.Angle(Quaternion.Euler(grip.rotationOffset), hand), 0.1f);
            }
            finally
            {
                Object.DestroyImmediate(item);
            }
        }

        private static Color32[] Pixels(HandPoseStage stage)
        {
            var picture = stage.TakePictures(new[] { "right" }, 96);
            var pixels = picture.GetPixels32();
            Object.DestroyImmediate(picture);
            return pixels;
        }

        [TestCaseSource(nameof(Hands))]
        public void Pictures_show_the_hand(string path)
        {
            using var stage = new HandPoseStage(Load(path), HandIdentifier.Right);
            stage.ShowPose(0, new float[5]);
            var picture = stage.TakePictures(new[] { "top", "front", "right" }, 96);
            var pixels = picture.GetPixels32();
            Object.DestroyImmediate(picture);
            Assert.Greater(pixels.Select(pixel => (pixel.r << 16) | (pixel.g << 8) | pixel.b).Distinct().Count(), 20, "The picture is flat.");
        }
    }
}
