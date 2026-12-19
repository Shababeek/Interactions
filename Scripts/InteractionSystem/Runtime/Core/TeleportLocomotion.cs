using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace Shababeek.Interactions.Core
{
    /// <summary>
    /// Teleport movement. Push the stick forward to aim a curved line from the hand, release to
    /// jump to where it lands. Works next to <see cref="CameraRigLocomotion"/> on the same rig.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Teleport Locomotion")]
    public class TeleportLocomotion : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("The object that is moved. Uses the Camera Rig on this object, or this object, if left empty.")]
        [SerializeField] private Transform rigRoot;

        [Tooltip("The tracked head. Found from the Camera Rig, or the main camera, if left empty.")]
        [SerializeField] private Transform head;

        [Tooltip("The line starts here and follows its forward direction. Uses the right hand of the Camera Rig if left empty.")]
        [SerializeField] private Transform aimOrigin;

        [Header("Input")]
        [Tooltip("Stick action used to aim. A Vector2; pushing it forward starts aiming and releasing it teleports.")]
        [SerializeField] private InputActionProperty aimAction;

        [Tooltip("How far forward the stick must be pushed to start aiming.")]
        [SerializeField, Range(0.1f, 0.95f)] private float aimThreshold = 0.7f;

        [Tooltip("Aiming ends, and the teleport happens, when the stick falls below this.")]
        [SerializeField, Range(0.05f, 0.9f)] private float releaseThreshold = 0.3f;

        [Header("Arc")]
        [Tooltip("How hard the line is thrown, in metres per second. Higher reaches further.")]
        [SerializeField, Min(0.1f)] private float launchSpeed = 6f;

        [Tooltip("How fast the line curves down, in metres per second squared.")]
        [SerializeField, Min(0.1f)] private float arcGravity = 9.81f;

        [Tooltip("How many straight pieces the line is made of. More reaches further and looks smoother.")]
        [SerializeField, Range(8, 128)] private int segments = 40;

        [Header("Surfaces")]
        [Tooltip("Layers the player may teleport onto.")]
        [SerializeField] private LayerMask teleportLayers = 1;

        [Tooltip("Layers that stop the line without being a place to land, such as walls.")]
        [SerializeField] private LayerMask blockingLayers = ~0;

        [Tooltip("The steepest surface, in degrees from flat, the player may land on.")]
        [SerializeField, Range(0f, 89f)] private float maxSlope = 30f;

        [Header("Visuals")]
        [Tooltip("Draws the aiming line. One is created if left empty.")]
        [SerializeField] private LineRenderer line;

        [Tooltip("Shown at the landing point while it is valid. A ring is created if left empty.")]
        [SerializeField] private Transform reticle;

        [Tooltip("Line colour when the landing point is valid.")]
        [SerializeField] private Color validColor = new Color(0.2f, 0.85f, 1f, 1f);

        [Tooltip("Line colour when there is nowhere to land.")]
        [SerializeField] private Color invalidColor = new Color(1f, 0.3f, 0.25f, 1f);

        [Header("Comfort")]
        [Tooltip("Close the Camera Rig's eyelids for a moment during the jump. Needs an Eyelid Effect on the rig.")]
        [SerializeField] private bool blink = true;

        [Tooltip("Seconds the eyelids take to close, and again to open.")]
        [SerializeField, Min(0f)] private float blinkDuration = 0.12f;

        [Header("Events")]
        [Tooltip("Invoked after the player has been moved. The parameter is the landing point.")]
        [SerializeField] private UnityEvent<Vector3> onTeleported = new UnityEvent<Vector3>();

        private const float TimeStep = 0.05f;
        private const int ReticleSides = 28;
        private const float ReticleRadius = 0.25f;

        private CameraRig _rig;
        private Vector3[] _points;
        private TeleportArcResult _aim;
        private bool _teleporting;

        /// <summary>True while the player is holding the stick forward and the line is shown.</summary>
        public bool IsAiming { get; private set; }

        /// <summary>True when the line currently ends on a place the player may teleport to.</summary>
        public bool HasValidTarget => IsAiming && _aim.Valid;

        /// <summary>Invoked after the player has been moved. The parameter is the landing point.</summary>
        public UnityEvent<Vector3> OnTeleported => onTeleported;

        private void Awake()
        {
            ResolveReferences();
            EnsureDefaultBinding();
            _points = new Vector3[segments + 1];
        }

        private void OnEnable()
        {
            aimAction.action?.Enable();
            ShowVisuals(false);
        }

        private void OnDisable()
        {
            if (aimAction.reference == null) aimAction.action?.Disable();
            IsAiming = false;
            ShowVisuals(false);
        }

        private void Update()
        {
            if (_teleporting || aimOrigin == null) return;

            float push = aimAction.action != null ? aimAction.action.ReadValue<Vector2>().y : 0f;
            if (!IsAiming)
            {
                if (push < aimThreshold) return;
                IsAiming = true;
            }

            if (push < releaseThreshold)
            {
                IsAiming = false;
                ShowVisuals(false);
                if (_aim.Valid) Teleport(_aim.Point);
                return;
            }

            _aim = TeleportArc.Trace(aimOrigin.position, aimOrigin.forward * launchSpeed, arcGravity, TimeStep,
                teleportLayers, blockingLayers, maxSlope, _points);
            DrawAim();
        }

        /// <summary>Moves the player so their head ends up above the point, with the blink if it is enabled.</summary>
        public async void Teleport(Vector3 point)
        {
            if (_teleporting) return;
            _teleporting = true;
            try
            {
                bool useBlink = blink && _rig != null && blinkDuration > 0f;
                if (useBlink) await _rig.BlinkTo(1f, blinkDuration, destroyCancellationToken);
                TeleportImmediate(point);
                if (useBlink) await _rig.BlinkTo(0f, blinkDuration, destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _teleporting = false;
            }
        }

        /// <summary>Moves the player at once so their head ends up above the point.</summary>
        public void TeleportImmediate(Vector3 point)
        {
            if (rigRoot == null) return;

            rigRoot.position = GetRigPositionFor(point, rigRoot.position, head != null ? head.position : rigRoot.position);
            Physics.SyncTransforms();
            if (_rig != null) _rig.TeleportHands();
            onTeleported.Invoke(point);
        }

        /// <summary>Where the rig must stand for the head to be above the target. The head's sideways offset from the rig is kept.</summary>
        public static Vector3 GetRigPositionFor(Vector3 target, Vector3 rigPosition, Vector3 headPosition)
        {
            Vector3 headOffset = headPosition - rigPosition;
            headOffset.y = 0f;
            return target - headOffset;
        }

        private void DrawAim()
        {
            if (line != null)
            {
                line.enabled = true;
                line.positionCount = _aim.PointCount;
                for (int i = 0; i < _aim.PointCount; i++) line.SetPosition(i, _points[i]);
                var color = _aim.Valid ? validColor : invalidColor;
                line.startColor = color;
                line.endColor = color;
            }

            if (reticle == null) return;
            reticle.gameObject.SetActive(_aim.Valid);
            if (!_aim.Valid) return;
            reticle.SetPositionAndRotation(_aim.Point + _aim.Normal * 0.01f,
                Quaternion.FromToRotation(Vector3.up, _aim.Normal));
        }

        private void ShowVisuals(bool visible)
        {
            if (line != null) line.enabled = visible;
            if (reticle != null) reticle.gameObject.SetActive(visible);
        }

        private void ResolveReferences()
        {
            _rig = GetComponent<CameraRig>();
            if (_rig == null) _rig = GetComponentInParent<CameraRig>();
            if (rigRoot == null) rigRoot = _rig != null ? _rig.transform : transform;
            if (head == null && _rig != null && _rig.XRCamera != null) head = _rig.XRCamera.transform;
            if (head == null && Camera.main != null) head = Camera.main.transform;
            if (aimOrigin == null && _rig != null) aimOrigin = _rig.RightHandPivot;
            if (line == null) line = CreateLine("Teleport Arc", false);
            if (reticle == null) reticle = CreateReticle();
        }

        private LineRenderer CreateLine(string objectName, bool loop)
        {
            var lineObject = new GameObject(objectName);
            lineObject.transform.SetParent(transform, false);
            var created = lineObject.AddComponent<LineRenderer>();
            created.useWorldSpace = !loop;
            created.loop = loop;
            created.widthMultiplier = 0.012f;
            created.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            created.receiveShadows = false;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) created.sharedMaterial = new Material(shader);
            created.startColor = created.endColor = validColor;
            return created;
        }

        private Transform CreateReticle()
        {
            var ring = CreateLine("Teleport Reticle", true);
            ring.positionCount = ReticleSides;
            for (int i = 0; i < ReticleSides; i++)
            {
                float angle = i * Mathf.PI * 2f / ReticleSides;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * ReticleRadius, 0f, Mathf.Sin(angle) * ReticleRadius));
            }

            return ring.transform;
        }

        private void EnsureDefaultBinding()
        {
            if (aimAction.action == null)
                aimAction = new InputActionProperty(new InputAction("Teleport Aim", InputActionType.Value, expectedControlType: "Vector2"));
            if (aimAction.action.bindings.Count > 0) return;

            aimAction.action.AddBinding("<XRController>{RightHand}/thumbstick");
            aimAction.action.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/t");
        }
    }
}
