using System;
using Shababeek.Interactions.Animations;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Turns the finger joints of a hand by a <see cref="HandPoseShape"/>, and reads any pose back as one. The
    /// hand's default poses only tell it which way each joint closes; they do not limit what it can do.
    /// </summary>
    internal sealed class HandPoseModel
    {
        private const float SmallestBend = 3f;

        // A joint's own directions at the relaxed pose: along the bone, the axis it closes around, and the axis it
        // moves sideways around. They are at right angles, so bend, side and twist describe every rotation.
        private sealed class Joint
        {
            public Transform Bone;
            public Quaternion Relaxed;
            public Vector3 End;
            public Vector3 Along;
            public Vector3 BendAxis;
            public Vector3 SideAxis;
            public float SideSign = 1f;
            public float RelaxedBend;
        }

        private readonly Joint[][] _fingers = new Joint[5][];
        private readonly HandPoseShape _fist;

        /// <summary>Learns the joints. The hand must have a running pose graph, which is used and left at the relaxed pose.</summary>
        public HandPoseModel(HandPoseController hand, HandJoints joints)
        {
            Evaluate(hand, 0, 0f);
            for (int f = 0; f < _fingers.Length; f++)
                _fingers[f] = Array.ConvertAll(joints[f], bone => new Joint { Bone = bone, Relaxed = bone.localRotation });

            Evaluate(hand, 0, 1f);
            var closing = Array.ConvertAll(_fingers, finger => Array.ConvertAll(finger, ClosingAxis));

            Evaluate(hand, 0, 0f);
            for (int f = 0; f < _fingers.Length; f++) LearnDirections(_fingers[f], closing[f], joints.TipOf(f), f == 0);
            for (int f = 0; f < _fingers.Length; f++) LearnSides(f);

            Evaluate(hand, 0, 1f);
            _fist = Read();
            Evaluate(hand, 0, 0f);
        }

        /// <summary>Evaluates one of the hand's poses with every finger at the same curl.</summary>
        public static void Evaluate(HandPoseController hand, int pose, float curl)
        {
            hand.CurrentPoseIndex = pose;
            for (int f = 0; f < 5; f++) hand[f] = curl;
            hand.EvaluatePoseImmediate();
        }

        /// <summary>Number of joints a finger has.</summary>
        public int JointCount(int finger) => _fingers[finger].Length;

        /// <summary>A shape between the relaxed hand (0) and its fist (1), to start from.</summary>
        public FingerShape Curled(int finger, float curl)
        {
            var shape = new FingerShape();
            for (int j = 0; j < _fingers[finger].Length; j++)
            {
                var fist = _fist.fingers[finger].joints[j];
                shape.joints[j].bend = Mathf.LerpUnclamped(_fingers[finger][j].RelaxedBend, fist.bend, curl);
                shape.joints[j].side = fist.side * curl;
                shape.joints[j].twist = fist.twist * curl;
            }

            return shape;
        }

        /// <summary>Turns the fingers.</summary>
        public void Apply(HandPoseShape shape)
        {
            for (int f = 0; f < _fingers.Length; f++)
                for (int j = 0; j < _fingers[f].Length; j++) Apply(_fingers[f][j], shape.fingers[f].joints[j]);
        }

        private static void Apply(Joint joint, JointShape shape)
        {
            joint.Bone.localRotation = joint.Relaxed
                                       * Quaternion.AngleAxis(shape.bend - joint.RelaxedBend, joint.BendAxis)
                                       * Quaternion.AngleAxis(shape.side * joint.SideSign, joint.SideAxis)
                                       * Quaternion.AngleAxis(shape.twist * joint.SideSign, joint.Along);
        }

        /// <summary>Reads the shape the fingers have now, whatever pose put them there.</summary>
        public HandPoseShape Read()
        {
            var shape = new HandPoseShape();
            for (int f = 0; f < _fingers.Length; f++)
                for (int j = 0; j < _fingers[f].Length; j++)
                {
                    var joint = _fingers[f][j];
                    var read = shape.fingers[f].joints[j];
                    var change = Quaternion.Inverse(joint.Relaxed) * joint.Bone.localRotation;
                    Point(joint, read, change * joint.Along);

                    var pointed = Quaternion.AngleAxis(read.bend - joint.RelaxedBend, joint.BendAxis) * Quaternion.AngleAxis(read.side * joint.SideSign, joint.SideAxis);
                    read.twist = AngleAround(Quaternion.Inverse(pointed) * change, joint.Along) * joint.SideSign;
                }

            return shape;
        }

        /// <summary>World position where a joint's bone ends: the next joint, or the fingertip.</summary>
        public Vector3 EndOf(int finger, int joint) => _fingers[finger][joint].Bone.TransformPoint(_fingers[finger][joint].End);

        /// <summary>World position of a joint.</summary>
        public Vector3 StartOf(int finger, int joint) => _fingers[finger][joint].Bone.position;

        /// <summary>Turns one joint of a shape so that its bone points at a world position. The twist stays.</summary>
        public void PointAt(HandPoseShape shape, int finger, int index, Vector3 target)
        {
            var joint = _fingers[finger][index];
            var offset = target - joint.Bone.position;

            // As a vector and not through the rotation, so that it also holds for a hand mirrored by a negative scale.
            if (joint.Bone.parent) offset = joint.Bone.parent.InverseTransformVector(offset);
            var direction = Quaternion.Inverse(joint.Relaxed) * offset;
            if (direction.sqrMagnitude > 1e-12f) Point(joint, shape.fingers[finger].joints[index], direction.normalized);
        }

        // Turning the bone by bend and then side sends it to: cos(side) * (cos(bend) * along + sin(bend) * (bendAxis x along)) - sin(side) * bendAxis.
        private static void Point(Joint joint, JointShape shape, Vector3 direction)
        {
            float side = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(direction, joint.BendAxis), -1f, 1f)) * Mathf.Rad2Deg;
            float bend = Mathf.Atan2(Vector3.Dot(direction, joint.SideAxis), Vector3.Dot(direction, joint.Along)) * Mathf.Rad2Deg;
            shape.side = side * joint.SideSign;
            shape.bend = bend + joint.RelaxedBend;
        }

        #region Learning the joints

        private static Vector3 ClosingAxis(Joint joint)
        {
            (Quaternion.Inverse(joint.Relaxed) * joint.Bone.localRotation).ToAngleAxis(out float angle, out var axis);
            if (angle > 180f)
            {
                angle = 360f - angle;
                axis = -axis;
            }

            return angle < SmallestBend ? Vector3.zero : axis;
        }

        private static void LearnDirections(Joint[] finger, Vector3[] closing, Vector3 tip, bool thumb)
        {
            for (int j = 0; j < finger.Length; j++)
            {
                var joint = finger[j];
                joint.End = j + 1 < finger.Length ? joint.Bone.InverseTransformPoint(finger[j + 1].Bone.position) : tip;
                if (joint.End.sqrMagnitude < 1e-12f) joint.End = Vector3.up * 0.02f;
                joint.Along = joint.End.normalized;

                var axis = closing[j] == Vector3.zero ? NeighbourAxis(finger, closing, j) : closing[j];
                joint.BendAxis = Vector3.ProjectOnPlane(axis, joint.Along).normalized;
                if (joint.BendAxis == Vector3.zero) joint.BendAxis = Vector3.Cross(joint.Along, Mathf.Abs(joint.Along.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
                joint.SideAxis = Vector3.Cross(joint.BendAxis, joint.Along);

                // The base of the thumb has no bone in front of it that it could be in line with.
                if (j > 0 || !thumb) joint.RelaxedBend = BendFrom(joint, j > 0 ? finger[j - 1].Bone : joint.Bone.parent);
            }
        }

        // A joint that the default fist leaves straight closes the same way as its neighbour.
        private static Vector3 NeighbourAxis(Joint[] finger, Vector3[] closing, int index)
        {
            for (int j = 0; j < finger.Length; j++)
                if (closing[j] != Vector3.zero) return finger[index].Bone.InverseTransformVector(finger[j].Bone.TransformVector(closing[j]));
            return Vector3.zero;
        }

        private static float BendFrom(Joint joint, Transform previous)
        {
            if (!previous) return 0f;
            var before = Vector3.ProjectOnPlane(joint.Bone.InverseTransformVector(joint.Bone.position - previous.position), joint.BendAxis);
            return before.sqrMagnitude < 1e-10f ? 0f : Vector3.SignedAngle(before, joint.Along, joint.BendAxis);
        }

        private void LearnSides(int finger)
        {
            var reference = EndOf(finger == 2 ? 1 : 2, 0);
            var knuckle = _fingers[finger][0];
            knuckle.Bone.localRotation = knuckle.Relaxed * Quaternion.AngleAxis(10f, knuckle.SideAxis);
            float plus = Vector3.Distance(EndOf(finger, 0), reference);
            knuckle.Bone.localRotation = knuckle.Relaxed * Quaternion.AngleAxis(-10f, knuckle.SideAxis);
            float minus = Vector3.Distance(EndOf(finger, 0), reference);
            knuckle.Bone.localRotation = knuckle.Relaxed;
            knuckle.SideSign = plus >= minus ? 1f : -1f;

            // The knuckle shows the side most clearly, so the other joints follow it.
            for (int j = 1; j < _fingers[finger].Length; j++) _fingers[finger][j].SideSign = SignLike(knuckle, _fingers[finger][j]);
        }

        private static float SignLike(Joint knuckle, Joint joint)
        {
            var knuckleAxis = knuckle.Bone.TransformVector(knuckle.SideAxis);
            return Vector3.Dot(knuckleAxis, joint.Bone.TransformVector(joint.SideAxis)) >= 0f ? knuckle.SideSign : -knuckle.SideSign;
        }

        #endregion

        private static float AngleAround(Quaternion rotation, Vector3 axis)
        {
            float along = Vector3.Dot(new Vector3(rotation.x, rotation.y, rotation.z), axis);
            return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(along, rotation.w) * Mathf.Rad2Deg);
        }
    }
}
