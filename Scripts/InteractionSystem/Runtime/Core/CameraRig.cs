using Shababeek.Interactions.Animations;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;
using Shababeek.ReactiveVars.Rx;

namespace Shababeek.Interactions.Core
{
    /// <summary>Specifies a layer assignment for a target transform.</summary>
    [System.Serializable]
    public struct LayerAssignment
    {
        [Tooltip("The target object to assign the layer to.")]
        public Transform target;

        [Tooltip("The layer index to assign to the target object and all its children.")]
        public int layer;
    }

    /// <summary>Player rig: owns the camera offset, creates the hands and keeps them on their layers.</summary>
    [AddComponentMenu("Shababeek/Interactions/Camera Rig")]
    public class CameraRig : MonoBehaviour
    {
        [Header("Core Configuration")]
        [Tooltip("Configuration asset containing hand data, layer settings, and input configuration.")]
        [SerializeField] private Config config;

        [Tooltip("Whether to automatically initialize hands when the rig starts. Disable for manual control.")]
        [SerializeField][HideInInspector] private bool initializeHands = true;

        [Header("Tracking Configuration")]
        [Tooltip("The tracking method used for hand interactions. Physics-based provides more realistic physics, Transform-based is more performant.")]
        [SerializeField][HideInInspector] private InteractionSystemType trackingMethod = InteractionSystemType.PhysicsBased;

        [Header("Hand Pivots")]
        [Tooltip("Transform for the left hand pivot point. This defines where the left hand will be positioned relative to the camera rig.")]
        [SerializeField][HideInInspector] private Transform leftHandPivot;

        [Tooltip("Transform for the right hand pivot point. This defines where the right hand will be positioned relative to the camera rig.")]
        [SerializeField][HideInInspector] private Transform rightHandPivot;

        [Header("Interactor Configuration")]
        [Tooltip("Type of interactor to use for the left hand. Trigger provides direct collision detection, Ray provides distance-based interaction.")]
        [SerializeField] private HandInteractorType leftHandInteractorType = HandInteractorType.Trigger;

        [Tooltip("Type of interactor to use for the right hand. Trigger provides direct collision detection, Ray provides distance-based interaction.")]
        [SerializeField] private HandInteractorType rightHandInteractorType = HandInteractorType.Trigger;

        [Header("Camera Configuration")]
        [Tooltip("Transform used to offset the camera position and height. Usually a child of the main camera.")]
        [SerializeField] private Transform offsetObject;

        [Tooltip("The XR camera component for the camera rig. Automatically found if not assigned.")]
        [SerializeField] private Camera xrCamera;

        [Tooltip("Height offset for the camera rig in world units. Default is 1 unit (typical standing height).")]
        [SerializeField] private float cameraHeight = 1f;

        [Tooltip("Whether to align the player's physical facing with the rig's authored forward every time the rig is enabled and on tracking-origin updates.")]
        [SerializeField] private bool alignRigForwardOnTracking = true;

        [Header("Eyelid Effect")]
        [Tooltip("Eyelid overlay effect used for blink transitions between steps.")]
        [SerializeField] private EyelidEffect eyelidEffect;

        [Tooltip("Duration in seconds for a single close or open transition.")]
        [SerializeField] private float eyelidTransitionDuration = 2f;

        [Header("Layer Management")]
        [Tooltip("Whether to automatically initialize layers for the camera rig and hands on startup.")]
        [SerializeField][HideInInspector] private bool initializeLayers = true;

        [Tooltip("Custom layer assignments for specific objects. These will be applied during initialization.")]
        [SerializeField] private LayerAssignment[] customLayerAssignments;

        #region Private Fields

        private bool _trackingInitialized = false;
        private HandPoseController _leftPoseController, _rightPoseController;
        private float _lastCameraHeight;
        private Quaternion _authoredRotation;
        private bool _handsVisible = true;
        private HandData _activeHandData;
        private IDisposable _handDataSubscription;
        private readonly Dictionary<HandData, HandSet> _handSets = new();

        private sealed class HandSet
        {
            public HandPoseController Left;
            public HandPoseController Right;
        }

        #endregion

        #region Public Properties

        /// <summary>
        /// Left hand prefab 
        /// </summary>
        public HandPoseController LeftHandPrefab => config?.HandData?.LeftHandPrefab;

        /// <summary>
        /// Right hand prefab 
        /// </summary>
        public HandPoseController RightHandPrefab => config?.HandData?.RightHandPrefab;

        /// <summary>
        /// Configuration asset.
        /// </summary>
        public Config Config => config;

        /// <summary>
        /// Offset transform used for camera positioning.
        /// </summary>
        public Transform Offset => offsetObject;

        /// <summary>The XR camera used as the head/eye transform.</summary>
        public Camera XRCamera => xrCamera;

        /// <summary>Transform the left hand follows.</summary>
        public Transform LeftHandPivot => leftHandPivot;

        /// <summary>Transform the right hand follows.</summary>
        public Transform RightHandPivot => rightHandPivot;

        /// <summary>
        /// Camera height. Automatically updates the offset object position.
        /// </summary>
        public float CameraHeight
        {
            get => cameraHeight;
            set
            {
                if (Mathf.Approximately(cameraHeight, value)) return;
                cameraHeight = value;
                ApplyCameraHeight();
            }
        }

        #endregion

        #region Activation Ownership

        private object _activeOwner;

        /// <summary>
        /// Activates the rig for the given owner. A later owner replaces the previous one without deactivating first.
        /// </summary>
        public void ActivateFor(object owner)
        {
            if (owner == null) return;
            _activeOwner = owner;
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        /// <summary>
        /// Deactivates the rig only when the caller is still the active owner.
        /// </summary>
        public void DeactivateFor(object owner)
        {
            if (owner == null || _activeOwner != owner) return;
            _activeOwner = null;
            gameObject.SetActive(false);
        }

        #endregion

        #region Eyelid Control

        /// <summary>Snap lids fully closed (no animation).</summary>
        public void CloseLids() => eyelidEffect?.SetClosed();

        /// <summary>Snap lids fully open (no animation).</summary>
        public void OpenLids() => eyelidEffect?.SetOpen();

        

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            _authoredRotation = transform.rotation;

            if (xrCamera == null)
                xrCamera = GetComponentInChildren<Camera>(true);

            CreateAndInitializeHands();
            InitializeLayers();
            SubscribeToHandDataChanges();
        }

        private void OnDestroy()
        {
            _handDataSubscription?.Dispose();
            _handDataSubscription = null;
        }

        private  void OnEnable()
        {
            eyelidEffect?.SetClosed();
            ApplyCurrentHandData();
            _= HandleRigPositionUpdate();
        }

        private async Awaitable HandleRigPositionUpdate()
        {
            await SubscribeToTrackingEventsWhenReady();
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            if (!isActiveAndEnabled) return;
            ApplyInitialTrackingAlignment();
            if (!isActiveAndEnabled) return;
            await WaitForActiveHeadTracking();
            if (!isActiveAndEnabled) return;
            ApplyInitialTrackingAlignment();
        }

        private void OnDisable()
        {
            UnsubscribeFromTrackingEvents();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!Mathf.Approximately(_lastCameraHeight, cameraHeight))
            {
                _lastCameraHeight = cameraHeight;
                ApplyCameraHeight();
            }
        }
#endif

        #endregion

        #region Camera Height Management

        private void ApplyCameraHeight()
        {
            if (offsetObject == null) return;

            if (_trackingInitialized && xrCamera != null)
            {
                RecenterCameraToRig();
            }
            else
            {
                offsetObject.transform.localPosition = Vector3.up * cameraHeight;
                offsetObject.transform.localRotation = Quaternion.identity;
            }
        }

        #endregion

        #region XR Tracking

        private async Awaitable SubscribeToTrackingEventsWhenReady()
        {
            const int maxFramesToWait = 600;
            var subsystems = new List<XRInputSubsystem>();

            for (int frame = 0; frame < maxFramesToWait; frame++)
            {
                subsystems.Clear();
                SubsystemManager.GetSubsystems(subsystems);
                if (subsystems.Count > 0) break;

                await Awaitable.NextFrameAsync();
                if (this == null || !isActiveAndEnabled) return;
            }

            foreach (var subsystem in subsystems)
            {
                // Anchor tracking to the physical floor. Without this the runtime default can
                // be Device mode, where positions are relative to wherever the headset was at
                // session start (e.g. on a desk) — RecenterCameraToRig then bakes that stale
                // reference into the rig offset and the player spawns elevated until the
                // headset's recenter button re-zeroes the origin.
                if ((subsystem.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0)
                    subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);

                subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
                subsystem.trackingOriginUpdated += OnTrackingOriginUpdated;
            }
        }

        private void UnsubscribeFromTrackingEvents()
        {
            var subsystems = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var subsystem in subsystems)
            {
                subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
            }
        }

        private async Awaitable WaitForActiveHeadTracking()
        {
            const int maxFramesToWait = 240;
            var nodeStates = new List<XRNodeState>();

            for (int frame = 0; frame < maxFramesToWait; frame++)
            {
                InputTracking.GetNodeStates(nodeStates);
                foreach (var state in nodeStates)
                {
                    // tracked alone isn't enough — over Link the head can report tracked while
                    // the pose is still at origin. Require a real position so the alignment
                    // doesn't bake a zero/stale head pose into the rig offset.
                    if ((state.nodeType == XRNode.CenterEye || state.nodeType == XRNode.Head) && state.tracked
                        && state.TryGetPosition(out var headPosition) && headPosition.sqrMagnitude > 0.0001f)
                        return;
                }

                await Awaitable.NextFrameAsync();
                if (this == null || !isActiveAndEnabled) return;
            }
        }

        private static bool IsHeadTracked()
        {
            var nodeStates = new List<XRNodeState>();
            InputTracking.GetNodeStates(nodeStates);
            foreach (var state in nodeStates)
            {
                if ((state.nodeType == XRNode.CenterEye || state.nodeType == XRNode.Head) && state.tracked)
                    return true;
            }
            return false;
        }

        private async void OnTrackingOriginUpdated(XRInputSubsystem subsystem)
        {
            try
            {
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (this == null || !isActiveAndEnabled) return;
            ApplyInitialTrackingAlignment();
        }

        private void ApplyInitialTrackingAlignment()
        {
            if (xrCamera == null || offsetObject == null) return;

            if (alignRigForwardOnTracking)
            {
                AlignRigForwardToHead();
            }

            RecenterCameraToRig();
        }

        private void AlignRigForwardToHead()
        {
            // Head forward expressed in rig-local space, flattened to yaw only.
            Vector3 headLocalForward = Quaternion.Inverse(transform.rotation) * xrCamera.transform.forward;
            headLocalForward.y = 0f;
            if (headLocalForward.sqrMagnitude <= 0.001f) return;

            // Counter-rotate the rig by the head's local yaw so the player's physical
            // facing lines up with the rig's authored forward. Idempotent: computed from
            // the authored rotation, so re-running on every enable never drifts.
            var headLocalYaw = Quaternion.LookRotation(headLocalForward);
            transform.rotation = _authoredRotation * Quaternion.Inverse(headLocalYaw);
            _trackingInitialized = true;
        }


        private void RecenterCameraToRig()
        {
            if (xrCamera == null || offsetObject == null) return;

            // Reset offsetObject rotation to identity first
            offsetObject.localRotation = Quaternion.identity;

            // Get camera's current local position relative to offsetObject
            Vector3 cameraLocalPos = xrCamera.transform.localPosition;

            // Target: Camera should be at (0, cameraHeight, 0) in rig's local space
            // Formula: offsetObject.localPosition + cameraLocalPos = (0, cameraHeight, 0)
            // Therefore: offsetObject.localPosition = (0, cameraHeight, 0) - cameraLocalPos
            Vector3 targetCameraPosInRigSpace = new Vector3(0f, cameraHeight, 0f);
            offsetObject.localPosition = targetCameraPosInRigSpace - cameraLocalPos;
        }

        #endregion

        #region Layer Management

        private void InitializeLayers()
        {
            if (!initializeLayers || config == null) return;

            ChangeLayerRecursive(transform, config.PlayerLayer);

            if (leftHandPivot != null)
                ChangeLayerRecursive(leftHandPivot, config.LeftHandLayer);
            if (rightHandPivot != null)
                ChangeLayerRecursive(rightHandPivot, config.RightHandLayer);

            // Hands are spawned under the rig root, so the player-layer recursion above overwrites
            // their hand layers. Reapply the hand layers to the spawned hand hierarchies.
            foreach (var set in _handSets.Values)
                ApplyHandLayers(set);

            if (customLayerAssignments != null)
            {
                foreach (var assignment in customLayerAssignments)
                {
                    if (assignment.target != null)
                        ChangeLayerRecursive(assignment.target, assignment.layer);
                }
            }
        }

        private void ApplyHandLayers(HandSet set)
        {
            if (!initializeLayers || config == null) return;
            if (set.Left != null) ChangeLayerRecursive(set.Left.transform, config.LeftHandLayer);
            if (set.Right != null) ChangeLayerRecursive(set.Right.transform, config.RightHandLayer);
        }

        private static void ChangeLayerRecursive(Transform transform, int layer)
        {
            if (transform == null) return;

            transform.gameObject.layer = layer;
            for (var i = 0; i < transform.childCount; i++)
            {
                ChangeLayerRecursive(transform.GetChild(i), layer);
            }
        }

        #endregion

        #region Hand Initialization

        private void CreateAndInitializeHands()
        {
            if (!initializeHands || config?.HandData == null) return;

            // Provider ownership lives on the Config asset, not on the rig. Touching these
            // properties forces lazy creation of a single shared provider per hand on the
            // Config's runtime host GameObject, so multiple rigs reuse the same providers.
            _ = config.LeftHandProvider;
            _ = config.RightHandProvider;

            ShowHandSet(config.HandData);
            InitializeHandTrackingPivotDriver();
        }

        private void InitializeHandTrackingPivotDriver()
        {
#if XR_HANDS_AVAILABLE
            if (!Application.isPlaying || config.InputType == Config.TrackingType.ControllerTracking) return;
            if (leftHandPivot == null || rightHandPivot == null) return;

            if (!TryGetComponent(out HandTrackingPivotDriver driver))
                driver = gameObject.AddComponent<HandTrackingPivotDriver>();
            driver.Initialize(config, leftHandPivot, rightHandPivot);
#endif
        }

        private void SubscribeToHandDataChanges()
        {
            if (config == null || _handDataSubscription != null) return;
            _handDataSubscription = config.HandDataChanged.Subscribe(_ => ApplyCurrentHandData());
        }

        /// <summary>
        /// Brings the shown hands in line with <see cref="Config.HandData"/>. Safe to call at any
        /// time; does nothing when they already match.
        /// </summary>
        private void ApplyCurrentHandData()
        {
            if (!initializeHands || config == null) return;

            var wanted = config.HandData;
            if (wanted == null || wanted == _activeHandData) return;

            if (!config.IsCompatible(wanted, out var reason))
            {
                Debug.LogError($"[CameraRig] Ignoring hand set '{wanted.name}': {reason}", this);
                return;
            }

            ShowHandSet(wanted);
        }

        private void ShowHandSet(HandData data)
        {
            if (data == null || data == _activeHandData) return;

            var firstShow = _activeHandData == null;

            if (!_handSets.TryGetValue(data, out var set))
            {
                set = BuildHandSet(data);
                _handSets[data] = set;
            }

            // Deactivating the outgoing hands releases whatever they hold, because interactors
            // release on disable.
            if (_handSets.TryGetValue(_activeHandData ?? data, out var previous) && previous != set)
            {
                if (previous.Left != null) previous.Left.gameObject.SetActive(false);
                if (previous.Right != null) previous.Right.gameObject.SetActive(false);
            }

            _activeHandData = data;
            _leftPoseController = set.Left;
            _rightPoseController = set.Right;

            SetHandVisible(_leftPoseController, _handsVisible);
            SetHandVisible(_rightPoseController, _handsVisible);

            if (!firstShow && _handsVisible)
                TeleportHands();
        }

        private HandSet BuildHandSet(HandData data)
        {
            var set = new HandSet
            {
                Left = InitializeHand(data.LeftHandPrefab, leftHandPivot, HandIdentifier.Left, leftHandInteractorType),
                Right = InitializeHand(data.RightHandPrefab, rightHandPivot, HandIdentifier.Right, rightHandInteractorType)
            };

            ConfigureTracking(set.Left, leftHandPivot);
            ConfigureTracking(set.Right, rightHandPivot);
            ApplyHandLayers(set);
            return set;
        }

        private void ConfigureTracking(HandPoseController hand, Transform pivot)
        {
            if (hand == null) return;

            switch (trackingMethod)
            {
                case InteractionSystemType.TransformBased:
                    InitializeKinematicRigidbody(hand.gameObject);
                    AttachKinematicFollower(hand.gameObject, pivot);
                    break;
                case InteractionSystemType.PhysicsBased:
                    InitializePhysics(hand.gameObject, pivot);
                    break;
            }
        }

        private void InitializeKinematicRigidbody(GameObject hand)
        {
            if (hand == null) return;

            var rb = hand.GetComponent<Rigidbody>();
            if (rb == null) rb = hand.AddComponent<Rigidbody>();

            rb.isKinematic = true;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        private void InitializePhysics(GameObject hand, Transform target)
        {
            if (hand == null || target == null) return;

            var rb = hand.GetComponent<Rigidbody>();
            if (rb == null) rb = hand.AddComponent<Rigidbody>();

            rb.mass = config.HandMass;
            rb.linearDamping = config.HandLinearDamping;
            rb.angularDamping = config.HandAngularDamping;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var follower = hand.AddComponent<PhysicsHandFollower>();
            follower.Target = target;
            //follower.ApplySettings(config.FollowerSettings);
        }

        private void AttachKinematicFollower(GameObject hand, Transform target)
        {
            if (hand == null || target == null) return;

            var follower = hand.GetComponent<KinematicHandFollower>();
            if (follower == null) follower = hand.AddComponent<KinematicHandFollower>();
            follower.Target = target;
        }

        private HandPoseController InitializeHand(HandPoseController handPrefab, Transform handPivot,
            HandIdentifier handIdentifier, HandInteractorType interactorType)
        {
            if (handPrefab == null || handPivot == null) return null;

            // Hands are spawned directly under the CameraRig root rather than inside the pivot so
            // that a single humanoid skeleton can own the whole hand hierarchy. The hand's world
            // transform is synced to the pivot by PhysicsHandFollower or KinematicHandFollower.
            var hand = Instantiate(handPrefab, transform);
            var handTransform = hand.transform;
            handTransform.SetPositionAndRotation(handPivot.position, handPivot.rotation);

            var handGameObject = hand.gameObject;
            var handController = handGameObject.GetComponent<Hand>();
            handController ??= handGameObject.AddComponent<Hand>();

            handController.HandIdentifier = handIdentifier;
            handController.Config = config;

            // Mirror the side onto the pose controller so muscle-based pin-bone resolution picks
            // the matching humanoid bone (LeftHand vs RightHand). Finger muscle writes are
            // side-agnostic; only the pin side depends on this.
            hand.Hand = handIdentifier;

            // Get-or-add both interactors, then enable only the requested one. The previous
            // code NRE'd when the prefab lacked a TriggerInteractor, and in the Ray branch
            // added a duplicate TriggerInteractor while leaving the prefab's original enabled —
            // two live interactors fighting over the same interactable state machine.
            var triggerInteractor = handGameObject.GetComponent<TriggerInteractor>();
            if (triggerInteractor == null) triggerInteractor = handGameObject.AddComponent<TriggerInteractor>();
            var raycastInteractor = handGameObject.GetComponent<RaycastInteractor>();
            if (raycastInteractor == null) raycastInteractor = handGameObject.AddComponent<RaycastInteractor>();

            triggerInteractor.enabled = interactorType == HandInteractorType.Trigger;
            raycastInteractor.enabled = interactorType != HandInteractorType.Trigger;


            return hand;
        }

        #endregion

        #region Relocation

        /// <summary>
        /// Whether the headset currently reports a real head pose. A node can report
        /// <c>tracked</c> while its position is still at the origin — over Link this happens for
        /// several frames after the session starts — so a non-zero position is required too.
        /// Callers relocating the rig gate on this before aligning, because aligning against a
        /// zero pose bakes a wrong offset into the rig that only a headset recenter clears.
        /// </summary>
        public bool HeadTrackingValid
        {
            get
            {
                var nodeStates = new List<XRNodeState>();
                InputTracking.GetNodeStates(nodeStates);
                foreach (var state in nodeStates)
                {
                    if ((state.nodeType == XRNode.CenterEye || state.nodeType == XRNode.Head) && state.tracked
                        && state.TryGetPosition(out var headPosition) && headPosition.sqrMagnitude > 0.0001f)
                        return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Moves the rig root to a new pose and eye height, bringing the hands with it.
        /// <para>
        /// This is deliberately a primitive rather than a full transition: it does not touch the
        /// eyelids, does not wait for tracking, and does not know what a destination means. The
        /// caller owns the sequence — hide the view, move, confirm arrival, reveal — because only
        /// the caller knows what "arrived" has to include for its world.
        /// </para>
        /// <para>
        /// Alignment is not applied here. Call <see cref="AlignToHead"/> once
        /// <see cref="HeadTrackingValid"/> reports true; doing it inside this call would align
        /// against whatever pose the headset happened to be reporting mid-move.
        /// </para>
        /// </summary>
        /// <param name="position">World position for the rig root.</param>
        /// <param name="rotation">World rotation for the rig root, before head-yaw alignment.</param>
        /// <param name="newCameraHeight">Eye height in metres to adopt at the destination.</param>
        public void TeleportTo(Vector3 position, Quaternion rotation, float newCameraHeight)
        {
            transform.SetPositionAndRotation(position, rotation);

            // AlignRigForwardToHead counter-rotates from the authored rotation so that repeated
            // alignment never drifts. That reference was captured in Awake, and leaving it there
            // would make the next alignment rotate the rig back toward where it first stood,
            // silently undoing this move.
            _authoredRotation = rotation;

            cameraHeight = newCameraHeight;
            _lastCameraHeight = newCameraHeight;
            ApplyCameraHeight();

            TeleportHands();
        }

        /// <summary>
        /// Snaps both hands onto their pivots, discarding the momentum they had at the old
        /// location. Hands are children of the rig, so the move carries their transforms along —
        /// but a physics hand's rigidbody keeps its velocity and its interpolation history, and a
        /// velocity-driven follower would otherwise try to cross the gap under its own power.
        /// </summary>
        public void TeleportHands()
        {
            TeleportHand(_leftPoseController, leftHandPivot);
            TeleportHand(_rightPoseController, rightHandPivot);
        }

        /// <summary>
        /// Recovers any hand that is not on its pivot: teleports it, carries what it holds, and
        /// lets it pass the collider that trapped it until clear. Unlike <see cref="TeleportHands"/>
        /// this is for hands that failed to settle, not hands that were just relocated.
        /// </summary>
        public void RecoverHands(float tolerance = 0.02f)
        {
            RecoverHand(_leftPoseController, leftHandPivot, tolerance);
            RecoverHand(_rightPoseController, rightHandPivot, tolerance);
        }

        private static void RecoverHand(HandPoseController hand, Transform pivot, float tolerance)
        {
            if (hand == null || pivot == null || !hand.gameObject.activeInHierarchy) return;
            if (HandSettled(hand, pivot, tolerance)) return;

            var physicsFollower = hand.GetComponent<PhysicsHandFollower>();
            if (physicsFollower != null)
                physicsFollower.Recover("failed to settle on arrival");
            else
                TeleportHand(hand, pivot);
        }

        private static void TeleportHand(HandPoseController hand, Transform pivot)
        {
            if (hand == null || pivot == null) return;

            var handObject = hand.gameObject;

            var physicsFollower = handObject.GetComponent<PhysicsHandFollower>();
            if (physicsFollower != null)
            {
                physicsFollower.Teleport(pivot.position, pivot.rotation);
                return;
            }

            var kinematicFollower = handObject.GetComponent<KinematicHandFollower>();
            if (kinematicFollower != null)
            {
                kinematicFollower.Teleport(pivot.position, pivot.rotation);
                return;
            }

            // A hand with no follower still has to arrive, or it stays at the previous station.
            handObject.transform.SetPositionAndRotation(pivot.position, pivot.rotation);
        }

        /// <summary>
        /// Shows or hides the player's hands.
        /// <para>
        /// Some places are not places you have hands: a dream, a cutscene, a body you are not in
        /// yet. Each of those used to be a rig built with hand creation switched off, which stopped
        /// being possible once one Rig served the whole game — hands are now built once and must be
        /// hidden rather than never made.
        /// </para>
        /// <para>
        /// The whole hand object is deactivated rather than just its renderer, so a hidden hand
        /// cannot still grab things it is invisible for. That also releases whatever it was holding
        /// on the way out, because the interactor releases on disable. Which interactor was enabled
        /// is untouched, so showing the hands again restores the trigger/ray choice as authored.
        /// </para>
        /// </summary>
        public void SetHandsVisible(bool visible)
        {
            _handsVisible = visible;
            SetHandVisible(_leftPoseController, visible);
            SetHandVisible(_rightPoseController, visible);
        }

        private static void SetHandVisible(HandPoseController hand, bool visible)
        {
            if (hand == null) return;
            if (hand.gameObject.activeSelf == visible) return;
            hand.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Re-runs forward alignment and camera recentering against the head's current pose.
        /// Only meaningful once <see cref="HeadTrackingValid"/> is true.
        /// </summary>
        public void AlignToHead() => ApplyInitialTrackingAlignment();

        /// <summary>
        /// Whether the hands are within <paramref name="tolerance"/> metres of their pivots — the
        /// check a caller uses to confirm the hands finished arriving before revealing the view.
        /// </summary>
        public bool HandsSettled(float tolerance = 0.02f)
        {
            return HandSettled(_leftPoseController, leftHandPivot, tolerance)
                && HandSettled(_rightPoseController, rightHandPivot, tolerance);
        }

        private static bool HandSettled(HandPoseController hand, Transform pivot, float tolerance)
        {
            if (hand == null || pivot == null) return true;

            // A hidden hand has no follower running, so it will never close the gap to its pivot.
            // Waiting for it would hold the eyelids shut until the arrival timeout every single
            // time the player arrives somewhere they have no hands.
            if (!hand.gameObject.activeInHierarchy) return true;

            return (hand.transform.position - pivot.position).sqrMagnitude <= tolerance * tolerance;
        }

        #endregion

        #region Blinking

        /// <summary>
        /// How closed the eyelids are right now: 0 fully open, 1 fully closed. A rig with no
        /// eyelid overlay reports 0, because nothing is hiding anything. Callers use this to avoid
        /// closing lids that are already shut — a redundant close is not merely wasted time, it
        /// holds the player in the dark for a second animation they cannot see the point of.
        /// </summary>
        public float LidsClosedAmount => eyelidEffect != null ? eyelidEffect.ClosedAmount : 0f;

        /// <summary>Animate lids closed to hide the scene.</summary>
        public async Awaitable BlinkIn(CancellationToken cancellationToken = default)
        {
            if (eyelidEffect == null) return;
            eyelidEffect.Close(eyelidTransitionDuration);
            await Awaitable.WaitForSecondsAsync(eyelidTransitionDuration, cancellationToken);
        }

        /// <summary>
        /// Animate lids to a partial closed amount — drowsy, still seeing through the gap.
        /// 0 is fully open, 1 fully closed.
        /// </summary>
        /// <param name="duration">Seconds for the transition. Negative uses the rig's default.</param>
        public async Awaitable BlinkTo(float closedAmount, float duration = -1f, CancellationToken cancellationToken = default)
        {
            if (eyelidEffect == null) return;

            if (duration < 0f) duration = eyelidTransitionDuration;

            eyelidEffect.SetPartial(closedAmount, duration);
            await Awaitable.WaitForSecondsAsync(duration, cancellationToken);
        }

        /// <summary>Animate lids open to reveal the scene.</summary>
        public async Awaitable BlinkOut(CancellationToken cancellationToken = default)
        {
            if (eyelidEffect == null) return;
            eyelidEffect.Open(eyelidTransitionDuration);
            await Awaitable.WaitForSecondsAsync(eyelidTransitionDuration, cancellationToken);
        }

        /// <summary>
        /// Plays repeated close-then-open eyelid cycles, then ends with lids closed.
        /// One cycle is a full close followed by a full open.
        /// </summary>
        public async Awaitable PlayEyelidCyclesThenClose(
            int cycleCount,
            float intervalBetweenTransitions,
            CancellationToken cancellationToken = default)
        {
            if (eyelidEffect == null) return;

            for (int i = 0; i < cycleCount; i++)
            {
                await BlinkIn(cancellationToken);

                if (intervalBetweenTransitions > 0f)
                    await Awaitable.WaitForSecondsAsync(intervalBetweenTransitions, cancellationToken);

                await BlinkOut(cancellationToken);

                if (intervalBetweenTransitions > 0f)
                    await Awaitable.WaitForSecondsAsync(intervalBetweenTransitions, cancellationToken);
            }

            await BlinkIn(cancellationToken);
        }

        #endregion
    }

    #region Enums

    /// <summary>Type of hand tracking system to use.</summary>
    public enum InteractionSystemType
    {
        /// <summary>Transform-based hand tracking (kinematic).</summary>
        TransformBased,
        /// <summary>Physics-based hand tracking (dynamic rigidbody).</summary>
        PhysicsBased
    }

    /// <summary>Type of interactor to use for hand interactions.</summary>
    public enum HandInteractorType
    {
        /// <summary>Trigger-based interactor for direct collisions.</summary>
        Trigger,
        /// <summary>Ray-based interactor for distance interactions.</summary>
        Ray
    }

    #endregion
}