using System.Collections.Generic;
using NUnit.Framework;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Core;
using Shababeek.Interactions.Editors;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    public class GripPropertiesTests
    {
        private GameObject _object;
        private SerializedObject _serialized;

        [SetUp]
        public void SetUp()
        {
            _object = new GameObject("GripTest");
            _serialized = new SerializedObject(_object.AddComponent<PoseConstrainer>());
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_object);

        private static void Limit(GripProperties grip, int finger, FingerConstraintMode mode, float min, float max)
        {
            FingerConstraintDrawer.WriteMode(grip.Finger(finger), mode);
            grip.Finger(finger).FindPropertyRelative("min").floatValue = min;
            grip.Finger(finger).FindPropertyRelative("max").floatValue = max;
        }

        [Test]
        public void Curls_follow_the_limits()
        {
            var grip = GripProperties.OfObject(_serialized, HandIdentifier.Right);
            Limit(grip, 0, FingerConstraintMode.Free, 0f, 1f);
            Limit(grip, 1, FingerConstraintMode.Range, 0.2f, 0.6f);
            Limit(grip, 2, FingerConstraintMode.Fixed, 0.3f, 0.9f);

            float[] closed = grip.Curls(1f);
            float[] open = grip.Curls(0f);
            Assert.AreEqual(1f, closed[0], 1e-4f);
            Assert.AreEqual(0.6f, closed[1], 1e-4f);
            Assert.AreEqual(0.2f, open[1], 1e-4f);
            Assert.AreEqual(0.3f, closed[2], 1e-4f);
            Assert.AreEqual(0.3f, open[2], 1e-4f);
        }

        [Test]
        public void Mirroring_there_and_back_restores_the_grip()
        {
            var right = GripProperties.OfObject(_serialized, HandIdentifier.Right);
            var left = GripProperties.OfObject(_serialized, HandIdentifier.Left);
            var place = new HandPositioning(new Vector3(0.05f, 0.02f, -0.1f), new Vector3(10f, 40f, 80f));
            right.Positioning = place;
            Limit(right, 3, FingerConstraintMode.Range, 0.1f, 0.7f);

            right.MirrorTo(left);
            Assert.AreEqual(-place.positionOffset.x, left.Positioning.positionOffset.x, 1e-4f);
            Assert.AreEqual(0.7f, left.Curls(1f)[3], 1e-4f);

            left.MirrorTo(right);
            Assert.Less(Vector3.Distance(place.positionOffset, right.Positioning.positionOffset), 1e-4f);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(place.rotationOffset), Quaternion.Euler(right.Positioning.rotationOffset)), 0.05f);
        }

        [Test]
        public void A_new_grab_point_starts_with_the_objects_grip()
        {
            var right = GripProperties.OfObject(_serialized, HandIdentifier.Right);
            Limit(right, 1, FingerConstraintMode.Fixed, 0.4f, 1f);
            var notes = new List<string>();

            var point = GripProperties.Find(_serialized, HandIdentifier.Right, "Handle", notes);
            Assert.AreEqual(0.4f, point.Curls(1f)[1], 1e-4f);
            Assert.AreEqual((int)HandConstrainType.MultiPoint, _serialized.FindProperty("constraintType").intValue);
            Assert.AreEqual(2, notes.Count);

            GripProperties.Find(_serialized, HandIdentifier.Right, "handle", notes);
            Assert.AreEqual(1, _serialized.FindProperty("grabPoints").arraySize);
        }
    }
}
