using System;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Where the camera stands around a staged hand, and how close it is.</summary>
    internal readonly struct HandView
    {
        /// <summary>Direction from the hand to the camera.</summary>
        public readonly Vector3 From;
        /// <summary>The direction that is up in the picture.</summary>
        public readonly Vector3 Up;
        /// <summary>1 fits the hand.</summary>
        public readonly float Zoom;

        private HandView(Vector3 from, Vector3 up, float zoom)
        {
            From = from;
            Up = up;
            Zoom = zoom;
        }

        /// <summary>A view turned around the hand by hand.</summary>
        public static HandView Orbit(Vector2 angles, float zoom) => new(Quaternion.Euler(angles.y, angles.x, 0f) * Vector3.back, Vector3.up, zoom);

        /// <summary>One of the views in <see cref="HandPoseStage.ViewNames"/>.</summary>
        public static HandView Side(string name, float zoom = 1f)
        {
            bool vertical = name == "top" || name == "bottom";
            return new HandView(DirectionOf(name), vertical ? Vector3.forward : Vector3.up, zoom);
        }

        private static Vector3 DirectionOf(string name)
        {
            switch (name)
            {
                case "top": return Vector3.up;
                case "bottom": return Vector3.down;
                case "front": return Vector3.forward;
                case "back": return Vector3.back;
                case "left": return Vector3.left;
                case "right": return Vector3.right;
                case "corner": return new Vector3(1f, 1f, 1f).normalized;
                default: throw new ArgumentException($"Unknown view '{name}'. Use: {string.Join(", ", HandPoseStage.ViewNames)}.");
            }
        }
    }
}
