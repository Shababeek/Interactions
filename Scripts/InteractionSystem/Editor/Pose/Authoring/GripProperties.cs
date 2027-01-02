using System;
using System.Collections.Generic;
using Shababeek.Interactions.Animations.Constraints;
using Shababeek.Interactions.Core;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// The serialized fields of one hand's grip on an object: where the hand sits, its pose and its finger limits.
    /// The Inspector and the pose tools both edit grips through this.
    /// </summary>
    internal sealed class GripProperties
    {
        private readonly SerializedProperty _positioning;
        private readonly float _mirrorPlane;

        /// <summary>Pose index and finger limits.</summary>
        public SerializedProperty Limits { get; }

        private GripProperties(SerializedProperty limits, SerializedProperty positioning, float mirrorPlane)
        {
            Limits = limits;
            _positioning = positioning;
            _mirrorPlane = mirrorPlane;
        }

        /// <summary>The hand's place on the object.</summary>
        public HandPositioning Positioning
        {
            get => new(_positioning.FindPropertyRelative("positionOffset").vector3Value, _positioning.FindPropertyRelative("rotationOffset").vector3Value);
            set
            {
                _positioning.FindPropertyRelative("positionOffset").vector3Value = value.positionOffset;
                _positioning.FindPropertyRelative("rotationOffset").vector3Value = value.rotationOffset;
            }
        }

        /// <summary>A finger's limits (0=Thumb..4=Pinky).</summary>
        public SerializedProperty Finger(int finger) => Limits.FindPropertyRelative(PoseAuthoring.LimitFields[finger]);

        /// <summary>Each finger's curl when the player's fingers are all curled by this much.</summary>
        public float[] Curls(float input)
        {
            var curls = new float[5];
            for (int f = 0; f < curls.Length; f++)
            {
                float min = Finger(f).FindPropertyRelative("min").floatValue;
                float max = Finger(f).FindPropertyRelative("max").floatValue;
                curls[f] = new FingerConstraints(FingerConstraintDrawer.ResolveMode(Finger(f)), min, max).GetConstrainedValue(input);
            }

            return curls;
        }

        /// <summary>The grip of a hand on the object itself.</summary>
        public static GripProperties OfObject(SerializedObject constrainer, HandIdentifier hand)
        {
            string side = hand == HandIdentifier.Left ? "left" : "right";
            return new GripProperties(constrainer.FindProperty(side + "PoseConstraints"), constrainer.FindProperty(side + "HandPositioning"), 0f);
        }

        /// <summary>The grip of a hand on one of the object's grab points.</summary>
        public static GripProperties OfPoint(SerializedObject constrainer, int point, HandIdentifier hand)
        {
            string side = hand == HandIdentifier.Left ? "left" : "right";
            var entry = constrainer.FindProperty("grabPoints").GetArrayElementAtIndex(point);
            // A grab point can sit away from the object's centre, so its hands mirror around the point itself.
            return new GripProperties(entry.FindPropertyRelative(side + "PoseConstraints"), entry.FindPropertyRelative(side + "HandPositioning"),
                entry.FindPropertyRelative("localPosition").vector3Value.x);
        }

        /// <summary>The grip a hand has on the object now, at its first grab point if it has several. Null when the object does not place the hand.</summary>
        public static GripProperties InUse(SerializedObject constrainer, HandIdentifier hand)
        {
            switch ((HandConstrainType)constrainer.FindProperty("constraintType").intValue)
            {
                case HandConstrainType.Constrained: return OfObject(constrainer, hand);
                case HandConstrainType.MultiPoint when constrainer.FindProperty("grabPoints").arraySize > 0: return OfPoint(constrainer, 0, hand);
                default: return null;
            }
        }

        /// <summary>
        /// The grip a request means. Switches the object to hand poses when it has none, and to grab points when
        /// a point is named. A new point name adds a point that starts as a copy of the object's own grip.
        /// </summary>
        public static GripProperties Find(SerializedObject constrainer, HandIdentifier hand, string point, List<string> notes)
        {
            var mode = constrainer.FindProperty("constraintType");
            var current = (HandConstrainType)mode.intValue;
            if (string.IsNullOrEmpty(point))
            {
                if (current == HandConstrainType.MultiPoint) throw new InvalidOperationException("This object has several grab points. Name one in point.");
                if (current != HandConstrainType.Constrained)
                {
                    mode.intValue = (int)HandConstrainType.Constrained;
                    notes?.Add($"Hand mode changed from {current} to Constrained, so the pose is used.");
                }

                return OfObject(constrainer, hand);
            }

            if (current != HandConstrainType.MultiPoint)
            {
                mode.intValue = (int)HandConstrainType.MultiPoint;
                notes?.Add($"Hand mode changed from {current} to MultiPoint, so grab points are used.");
            }

            int index = IndexOfPoint(constrainer, point);
            if (index < 0)
            {
                index = AddPoint(constrainer, point);
                notes?.Add($"Added grab point '{point}'.");
            }

            return OfPoint(constrainer, index, hand);
        }

        /// <summary>The other hand's grip in the same place.</summary>
        public static GripProperties Other(SerializedObject constrainer, HandIdentifier hand, string point)
        {
            var other = hand == HandIdentifier.Left ? HandIdentifier.Right : HandIdentifier.Left;
            return string.IsNullOrEmpty(point) ? OfObject(constrainer, other) : OfPoint(constrainer, IndexOfPoint(constrainer, point), other);
        }

        private static int IndexOfPoint(SerializedObject constrainer, string point)
        {
            var points = constrainer.FindProperty("grabPoints");
            for (int i = 0; i < points.arraySize; i++)
                if (string.Equals(points.GetArrayElementAtIndex(i).FindPropertyRelative("pointName").stringValue, point, StringComparison.OrdinalIgnoreCase)) return i;
            return int.TryParse(point, out int index) && index >= 0 && index < points.arraySize ? index : -1;
        }

        /// <summary>Adds a grab point that starts with the object's own grips. Returns its index.</summary>
        public static int AddPoint(SerializedObject constrainer, string name)
        {
            var points = constrainer.FindProperty("grabPoints");
            int index = points.arraySize;
            points.arraySize++;
            var entry = points.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("pointName").stringValue = name ?? $"Grab Point {index + 1}";
            entry.FindPropertyRelative("localPosition").vector3Value = Vector3.zero;
            entry.FindPropertyRelative("localRotation").vector3Value = Vector3.zero;
            foreach (var hand in new[] { HandIdentifier.Left, HandIdentifier.Right })
            {
                var from = OfObject(constrainer, hand);
                var to = OfPoint(constrainer, index, hand);
                CopyLimits(from.Limits, to.Limits);
                to.Positioning = from.Positioning;
            }

            return index;
        }

        /// <summary>Gives another grip this one's pose and limits, and its place mirrored left to right.</summary>
        public void MirrorTo(GripProperties other)
        {
            CopyLimits(Limits, other.Limits);
            other.Positioning = HandMirror.Mirror(Positioning, _mirrorPlane);
        }

        private static void CopyLimits(SerializedProperty from, SerializedProperty to)
        {
            to.FindPropertyRelative("targetPoseIndex").intValue = from.FindPropertyRelative("targetPoseIndex").intValue;
            foreach (string field in PoseAuthoring.LimitFields)
            {
                var source = from.FindPropertyRelative(field);
                var target = to.FindPropertyRelative(field);
                FingerConstraintDrawer.WriteMode(target, FingerConstraintDrawer.ResolveMode(source));
                target.FindPropertyRelative("min").floatValue = source.FindPropertyRelative("min").floatValue;
                target.FindPropertyRelative("max").floatValue = source.FindPropertyRelative("max").floatValue;
            }
        }
    }
}
