using UnityEngine;

namespace Shababeek.Interactions.Core
{
    /// <summary>What a teleport arc ended on.</summary>
    public struct TeleportArcResult
    {
        /// <summary>True when the arc hit something.</summary>
        public bool Hit;
        /// <summary>True when the hit is a place the player may teleport to.</summary>
        public bool Valid;
        /// <summary>Where the arc ended.</summary>
        public Vector3 Point;
        /// <summary>Surface normal at the hit.</summary>
        public Vector3 Normal;
        /// <summary>How many entries of the points buffer were filled.</summary>
        public int PointCount;
    }

    /// <summary>Traces the curved aiming line used by <see cref="TeleportLocomotion"/>.</summary>
    public static class TeleportArc
    {
        /// <summary>
        /// Follows a thrown-object path from origin until it hits a collider or runs out of segments.
        /// The path is written to points. A hit is valid when its layer is in teleportLayers and the
        /// surface is no steeper than maxSlope degrees.
        /// </summary>
        public static TeleportArcResult Trace(Vector3 origin, Vector3 velocity, float gravity, float timeStep,
            LayerMask teleportLayers, LayerMask blockingLayers, float maxSlope, Vector3[] points)
        {
            var result = new TeleportArcResult { PointCount = 1, Point = origin, Normal = Vector3.up };
            if (points == null || points.Length < 2) return result;

            int mask = teleportLayers.value | blockingLayers.value;
            points[0] = origin;
            Vector3 previous = origin;
            for (int i = 1; i < points.Length; i++)
            {
                float time = i * timeStep;
                Vector3 next = origin + velocity * time + Vector3.down * (0.5f * gravity * time * time);
                if (Physics.Linecast(previous, next, out var hit, mask, QueryTriggerInteraction.Ignore))
                {
                    points[i] = hit.point;
                    result.PointCount = i + 1;
                    result.Hit = true;
                    result.Point = hit.point;
                    result.Normal = hit.normal;
                    result.Valid = IsValidSurface(hit.collider.gameObject.layer, hit.normal, teleportLayers, maxSlope);
                    return result;
                }

                points[i] = next;
                result.PointCount = i + 1;
                result.Point = next;
                previous = next;
            }

            return result;
        }

        /// <summary>True when a surface on this layer, with this normal, can be teleported onto.</summary>
        public static bool IsValidSurface(int layer, Vector3 normal, LayerMask teleportLayers, float maxSlope)
        {
            bool layerAllowed = (teleportLayers.value & (1 << layer)) != 0;
            return layerAllowed && Vector3.Angle(normal, Vector3.up) <= maxSlope;
        }
    }
}
