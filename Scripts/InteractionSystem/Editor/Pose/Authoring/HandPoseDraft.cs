using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// The pose being made in the Hand Pose Studio. Kept apart from the window so that undo steps hold only this,
    /// and no asset or hand is touched until it is saved.
    /// </summary>
    internal sealed class HandPoseDraft : ScriptableObject
    {
        /// <summary>Name to save under.</summary>
        public string poseName = "New Pose";
        /// <summary>The single pose, or the closed end.</summary>
        public HandPoseShape shape = new();
        /// <summary>The open end, when the pose opens and closes.</summary>
        public HandPoseShape openShape = new();
        /// <summary>The pose follows the player's fingers between two ends.</summary>
        public bool opensAndCloses;
        /// <summary>A pose was loaded into this draft.</summary>
        public bool started;
        /// <summary>Still the relaxed hand, so another hand shows its own.</summary>
        public bool untouched;

        /// <summary>Object shown beside the hand.</summary>
        public GameObject item;
        /// <summary>The object was moved by hand, so it stays where it is.</summary>
        public bool itemMoved;
        /// <summary>Object position relative to the hand.</summary>
        public Vector3 itemPosition;
        /// <summary>Object rotation relative to the hand, in degrees.</summary>
        public Vector3 itemAngles;

        /// <summary>Puts the object in the same place for the other hand.</summary>
        public void MirrorItem()
        {
            itemPosition.x = -itemPosition.x;
            itemAngles = new Vector3(itemAngles.x, -itemAngles.y, -itemAngles.z);
        }
    }
}
