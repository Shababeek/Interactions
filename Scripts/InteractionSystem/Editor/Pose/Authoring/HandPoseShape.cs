using System;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>How one finger joint is turned, in degrees.</summary>
    [Serializable]
    public class JointShape
    {
        /// <summary>0 is in line with the bone before it. Positive closes the hand, negative bends the joint backwards.</summary>
        public float bend;
        /// <summary>Sideways from the relaxed hand. Positive moves away from the middle finger; for the middle finger, away from the index.</summary>
        public float side;
        /// <summary>Around the bone's own length, from the relaxed hand.</summary>
        public float twist;
    }

    /// <summary>The joints of one finger.</summary>
    [Serializable]
    public class FingerShape
    {
        /// <summary>Knuckle, middle joint, and the joint nearest the tip.</summary>
        public JointShape[] joints = { new(), new(), new() };

        /// <summary>The joint that joins the finger to the palm.</summary>
        public JointShape Knuckle => joints[0];

        /// <summary>Average bend of the joints in degrees. Setting it turns every joint by the same amount more or less.</summary>
        public float Bend
        {
            get => (joints[0].bend + joints[1].bend + joints[2].bend) / 3f;
            set
            {
                float change = value - Bend;
                foreach (var joint in joints) joint.bend += change;
            }
        }
    }

    /// <summary>The shape of a whole hand, thumb to pinky. Every joint is free, so it does not depend on the hand's default poses.</summary>
    [Serializable]
    public class HandPoseShape
    {
        // How far each finger moves when the whole hand is spread, compared to the pinky, which moves the most.
        private static readonly float[] SpreadShare = { 1f, 0.65f, 0f, 0.5f, 1f };

        /// <summary>Thumb, index, middle, ring, pinky.</summary>
        public FingerShape[] fingers = { new(), new(), new(), new(), new() };

        /// <summary>Average bend of all fingers in degrees. Setting it turns every joint by the same amount more or less.</summary>
        public float Bend
        {
            get
            {
                float total = 0f;
                foreach (var finger in fingers) total += finger.Bend;
                return total / fingers.Length;
            }
            set
            {
                float change = value - Bend;
                foreach (var finger in fingers) finger.Bend += change;
            }
        }

        /// <summary>How far the fingers are apart, as the sideways angle of the pinky. Setting it fans the whole hand.</summary>
        public float Spread
        {
            get => fingers[4].Knuckle.side;
            set
            {
                float change = value - Spread;
                for (int f = 0; f < fingers.Length; f++) fingers[f].Knuckle.side += change * SpreadShare[f];
            }
        }

        /// <summary>An independent copy.</summary>
        public HandPoseShape Clone() => JsonUtility.FromJson<HandPoseShape>(JsonUtility.ToJson(this));
    }
}
