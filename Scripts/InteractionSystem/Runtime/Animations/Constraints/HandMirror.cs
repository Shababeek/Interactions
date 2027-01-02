using UnityEngine;

namespace Shababeek.Interactions
{
    /// <summary>Turns one hand's grip into the matching grip for the other hand.</summary>
    public static class HandMirror
    {
        /// <summary>
        /// Mirrors a grip left to right, across the plane at <paramref name="planeX"/> on the object's X axis.
        /// Use the grip's own X for a handle that is off to one side.
        /// </summary>
        public static HandPositioning Mirror(HandPositioning grip, float planeX = 0f)
        {
            var position = grip.positionOffset;
            var rotation = grip.rotationOffset;
            return new HandPositioning(
                new Vector3(2f * planeX - position.x, position.y, position.z),
                new Vector3(rotation.x, -rotation.y, -rotation.z));
        }
    }
}
