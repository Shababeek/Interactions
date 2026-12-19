using Shababeek.Interactions.Core;
using UnityEngine;

namespace Shababeek.Interactions
{
    /// <summary>Where on the player's body a <see cref="BodyAnchor"/> sits.</summary>
    public enum BodyLocation
    {
        LeftHip,
        RightHip,
        Chest,
        LeftShoulder,
        RightShoulder,
        Back,
        Custom
    }

    /// <summary>
    /// Keeps this object at a spot on the player's body, such as a hip or a shoulder, so sockets
    /// placed under it work as holsters. The body follows the head's position, but only turns
    /// once the head has turned far enough, so looking around does not swing the holsters away.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Body Anchor")]
    [DefaultExecutionOrder(100)]
    public class BodyAnchor : MonoBehaviour
    {
        [Tooltip("The tracked head. Found from the Camera Rig, or the main camera, if left empty.")]
        [SerializeField] private Transform head;

        [Tooltip("The object whose height counts as the floor. Uses the Camera Rig if left empty.")]
        [SerializeField] private Transform floor;

        [Tooltip("Where on the body this anchor sits. Custom uses the offset below.")]
        [SerializeField] private BodyLocation location = BodyLocation.RightHip;

        [Tooltip("Used when Location is Custom. X is metres to the player's right, Y is height as a fraction of head height (0 floor, 1 head), Z is metres forward.")]
        [SerializeField] private Vector3 customOffset = new Vector3(0.2f, 0.55f, 0.05f);

        [Tooltip("How far the head can turn, in degrees, before the body follows.")]
        [SerializeField, Range(0f, 90f)] private float turnThreshold = 40f;

        [Tooltip("How fast the body catches up with the head once it starts turning, in degrees per second.")]
        [SerializeField, Min(0f)] private float turnSpeed = 240f;

        private float _bodyYaw;
        private bool _initialised;

        /// <summary>Where on the body this anchor sits.</summary>
        public BodyLocation Location
        {
            get => location;
            set => location = value;
        }

        /// <summary>The offset in use: metres right, fraction of head height, metres forward.</summary>
        public Vector3 Offset => location == BodyLocation.Custom ? customOffset : GetPresetOffset(location);

        private void OnEnable()
        {
            ResolveReferences();
            _initialised = false;
        }

        private void LateUpdate()
        {
            if (head == null) ResolveReferences();
            if (head == null) return;

            float headYaw = head.eulerAngles.y;
            _bodyYaw = _initialised
                ? FollowYaw(_bodyYaw, headYaw, turnThreshold, turnSpeed * Time.deltaTime)
                : headYaw;
            _initialised = true;

            float floorHeight = floor != null ? floor.position.y : 0f;
            Solve(head.position, floorHeight, _bodyYaw, Offset, out var position, out var rotation);
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>Works out the anchor pose from the head position, the floor height and the body's facing.</summary>
        public static void Solve(Vector3 headPosition, float floorHeight, float bodyYaw, Vector3 offset,
            out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Euler(0f, bodyYaw, 0f);
            float headHeight = Mathf.Max(0f, headPosition.y - floorHeight);
            Vector3 onFloor = new Vector3(headPosition.x, floorHeight, headPosition.z);
            position = onFloor + rotation * new Vector3(offset.x, 0f, offset.z) + Vector3.up * (headHeight * offset.y);
        }

        /// <summary>Returns the new body yaw: unchanged while the head stays within the threshold, otherwise turned toward the head by at most maxStep degrees.</summary>
        public static float FollowYaw(float bodyYaw, float headYaw, float threshold, float maxStep)
        {
            float difference = Mathf.DeltaAngle(bodyYaw, headYaw);
            float excess = Mathf.Abs(difference) - threshold;
            if (excess <= 0f) return bodyYaw;
            return bodyYaw + Mathf.Sign(difference) * Mathf.Min(excess, maxStep);
        }

        /// <summary>The built-in offset for a body location: metres right, fraction of head height, metres forward.</summary>
        public static Vector3 GetPresetOffset(BodyLocation location)
        {
            switch (location)
            {
                case BodyLocation.LeftHip: return new Vector3(-0.2f, 0.55f, 0.05f);
                case BodyLocation.RightHip: return new Vector3(0.2f, 0.55f, 0.05f);
                case BodyLocation.Chest: return new Vector3(0f, 0.75f, 0.15f);
                case BodyLocation.LeftShoulder: return new Vector3(-0.17f, 0.9f, -0.08f);
                case BodyLocation.RightShoulder: return new Vector3(0.17f, 0.9f, -0.08f);
                case BodyLocation.Back: return new Vector3(0f, 0.75f, -0.18f);
                default: return Vector3.zero;
            }
        }

        private void ResolveReferences()
        {
            var rig = GetComponentInParent<CameraRig>();
            if (rig == null) rig = FindFirstObjectByType<CameraRig>();
            if (head == null && rig != null && rig.XRCamera != null) head = rig.XRCamera.transform;
            if (head == null && Camera.main != null) head = Camera.main.transform;
            if (floor == null && rig != null) floor = rig.transform;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, 0.06f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.12f);
        }
    }
}
