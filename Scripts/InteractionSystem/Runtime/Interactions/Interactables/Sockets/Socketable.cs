using System;
using Shababeek.Diagnostics;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Rx;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Shababeek.Interactions
{
    /// <summary>
    /// Component that allows objects to be socketed into specific locations using trigger-based detection.
    /// Handles socket detection, positioning, and return-to-original-position functionality.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Interactables/Socketable")]
    [RequireComponent(typeof(Grabable))]
    [RequireComponent(typeof(VariableTweener))]
    public class Socketable : MonoBehaviour
    {
        [Tooltip("Whether the object should return to its socket when deselected.")]
        [SerializeField] private bool shouldReturnToLastSocket = true;

        [Tooltip("Whether to use smooth animation when returning to socket.")]
        [SerializeField] private bool useSmoothReturn = true;

        [Tooltip("Duration in seconds for the return animation.")]
        [SerializeField] private float returnDuration = 0.5f;

#if ENABLE_INPUT_SYSTEM
        [Tooltip("Debug key (editor / development builds only) to manually socket or return the object.")]
        [SerializeField] private Key debugKey = Key.P;
#else
        [Tooltip("Debug key (editor / development builds only) to manually socket or return the object.")]
        [SerializeField] private KeyCode debugKey = KeyCode.P;
#endif

        [Tooltip("Optional visual indicator transform to show socket positions.")]
        [SerializeField] private Transform indicator;

        [Tooltip("Event invoked when the object is socketed or unsocketed.")]
        [SerializeField] private SocketEvent onSocketed = new();

        [Header("Socket Detection")]
        [Tooltip("Radius of the detection sphere for finding nearby sockets.")]
        [SerializeField] private float detectionRadius = 0.5f;

        [Tooltip("Offset from this object's position for socket detection sphere.")]
        [SerializeField] private Vector3 detectionOffset = Vector3.zero;

        [Tooltip("Physics layers scanned during socket detection. Combined with Socketable Mask — both must match.")]
        [SerializeField] private LayerMask socketLayerMask = -1;


        [Tooltip("Bitmask of categories this socketable belongs to. Matched against each socket's accepted mask via bitwise AND. Default is everything.")]
        [FormerlySerializedAs("category")]
        [SerializeField] private SocketMask socketableMask = SocketMask.FromInt(~0);

        [Tooltip("The socket this object is currently inserted into.")]
        [ReadOnly] [SerializeField] private AbstractSocket socket;

        [Tooltip("Whether this object is currently in a socket.")]
        [ReadOnly] [SerializeField] private bool isSocketed = false;

        private Transform _initialParent;
        private Vector3 _initialLocalPosition;
        private Quaternion _initialLocalRotation;
        private Vector3 _initialLocalScale;
        private Transform _indicatorHomeParent;
        private Vector3 _indicatorHomeLocalPosition;
        private Quaternion _indicatorHomeLocalRotation;
        private Vector3 _indicatorHomeLocalScale;
        private AbstractSocket _lastSocket;
        private Transform _socketTransform;
        private InteractableBase _interactable;
        private VariableTweener _tweener;
        private TransformTweenable _returnTweenable;
        private bool _isReturning = false;
        private readonly Subject<Unit> _unsocketed = new();
        private readonly Subject<Unit> _returned = new();
        private Transform _returnTarget;
        private Action _returnCompleteHandler;
        // Sized generously: OverlapSphereNonAlloc fills this in undefined order and
        // silently drops overflow. With a wide socketLayerMask a busy scene can return
        // many colliders in the detection sphere; too small a buffer can omit the socket
        // collider on random frames, nulling the socket ref right before release.
        private readonly Collider[] _overlapResults = new Collider[32];
        /// <summary>
        /// Gets the transform of the socket this object is currently inserted into.
        /// </summary>
        public Transform SocketTransform => _socketTransform;

        /// <summary>
        /// Gets whether the object is currently socketed.
        /// </summary>
        public bool IsSocketed
        {
            get => isSocketed;
            private set
            {
                bool wasSocketed = isSocketed;
                isSocketed = value;
                if (wasSocketed != value) ActivityMonitor.Report(ActivityKind.Socket, this, value ? $"socketed in {(socket ? socket.name : "?")}" : "left its socket");
                if (wasSocketed && !value) _unsocketed.OnNext(Unit.Default);
            }
        }

        /// <summary>Fires when the object leaves a socket.</summary>
        public IObservable<Unit> OnUnsocketedAsObservable => _unsocketed;

        /// <summary>Fires when the object has finished returning to its original position.</summary>
        public IObservable<Unit> OnReturnedAsObservable => _returned;

        /// <summary>
        /// Gets the currently detected socket.
        /// </summary>
        public AbstractSocket CurrentSocket => socket;

        /// <summary>
        /// Bitmask of categories this socketable belongs to. Matched against each socket's accepted mask.
        /// </summary>
        public SocketMask SocketableMask => socketableMask;

        /// <summary>
        /// Gets whether the object is currently returning to its original position.
        /// </summary>
        public bool IsReturning => _isReturning;

        /// <summary>Raised when this object is placed in a socket.</summary>
        public IObservable<AbstractSocket> OnSocketedAsObservable => onSocketed.AsObservable();

        private void Awake()
        {
            _tweener = GetComponent<VariableTweener>();
            _returnTweenable = new TransformTweenable();

            if (indicator)
            {
                _indicatorHomeParent = indicator.parent;
                _indicatorHomeLocalPosition = indicator.localPosition;
                _indicatorHomeLocalRotation = indicator.localRotation;
                _indicatorHomeLocalScale = indicator.localScale;
                indicator.gameObject.SetActive(false);
            }

            // Captured unconditionally: LerpToPosition restores this scale on every socket insert,
            // regardless of shouldReturnToLastSocket, so it must always hold the authored value.
            _initialLocalScale = transform.localScale;

            if (shouldReturnToLastSocket)
            {
                _initialParent = transform.parent;
                _initialLocalPosition = transform.localPosition;
                _initialLocalRotation = transform.localRotation;
            }

            _interactable = GetComponent<InteractableBase>();
            _interactable.OnDeselected
                .Do(_ => RecoverSocketOnRelease())
                .Where(_ => !IsSocketed && socket != null && socket.CanSocket() && socket.CanSocket(this))
                .Select(_=>socket)
                .Do(soc => Insert(soc))
                .Subscribe().AddTo(this);
            _interactable.OnDeselected
                .Where(_ => shouldReturnToLastSocket && !IsSocketed && (socket == null || !socket.CanSocket()))
                .Do(_ => Return()).Subscribe().AddTo(this);

            _interactable.OnSelected
                .Where(_ => IsSocketed)
                .Do(_ => IsSocketed = false)
                .Do(_ => socket.Remove(this))
                .Subscribe().AddTo(this);
        }

        /// <summary>
        /// Detaches from the current socket at the very START of a grab, before the grab poses
        /// the hand. Sockets scale/reparent stored items and the hand-attachment offset is derived
        /// from the item's live scale/transform, so the item must be restored to its real scale,
        /// parent and physics first or the hand ends up mis-placed. Returns true if it was socketed
        /// and has now been detached. Idempotent: the OnSelected GRAB handler no-ops afterwards
        /// because IsSocketed is already false.
        /// </summary>
        public bool DetachForGrab()
        {
            if (!IsSocketed || socket == null) return false;
            var soc = socket;
            IsSocketed = false;
            socket = null;
            soc.Remove(this);
            return true;
        }

        /// <summary>Places this object in the socket. Returns false when the socket is full or does not accept it.</summary>
        public bool Insert(AbstractSocket soc)
        {
            // Authoritative acceptance check: availability AND category mask.
            // Every caller (release flow, external inserters, drivers) routes through here,
            // so enforcing the mask here prevents a non-matching socketable (e.g. mask=Nothing)
            // from being socketed by any path that skipped the pre-check.
            if (!soc.CanSocket() || !soc.CanSocket(this))
            {
                return false;
            }

            this.socket = soc;
            // Clear hover state/visuals before socketing; DetectSockets stops running once
            // isSocketed is true, so EndHovering would otherwise never fire and the hover
            // indicator would remain visible.
            soc.EndHovering(this);
            var t = soc.Insert(this);
            if (t == null)
            {
                return false;
            }
            IsSocketed = true;
            onSocketed.Invoke(soc);
            _lastSocket = soc;
            _socketTransform = t;
            LerpToPosition(t);
            return true;
        }

        private void Update()
        {
            if (!_interactable.IsSelected)
            {
                HideIndicator();
                return;
            }
            DetectSockets();
            HandleIndicator();
            DebugKeyHandling();
        }

        private void HandleIndicator()
        {
            if (!isSocketed && socket != null && socket.CanSocket())
            {
                ShowIndicator(socket);
            }
            else
            {
                HideIndicator();
            }
        }

        private void ShowIndicator(AbstractSocket soc)
        {
            if (!indicator) return;
            if (indicator.parent != soc.transform)
            {
                indicator.SetParent(soc.transform, worldPositionStays: true);
            }

            var pivotInfo = soc.GetPivotForSocketable(this);
            indicator.SetPositionAndRotation(pivotInfo.position, pivotInfo.rotation);
            if (!indicator.gameObject.activeSelf)
            {
                indicator.gameObject.SetActive(true);
            }
        }

        private void HideIndicator()
        {
            if (!indicator) return;
            if (indicator.gameObject.activeSelf)
            {
                indicator.gameObject.SetActive(false);
            }

            if (indicator.parent != _indicatorHomeParent)
            {
                indicator.SetParent(_indicatorHomeParent, worldPositionStays: false);
                indicator.localPosition = _indicatorHomeLocalPosition;
                indicator.localRotation = _indicatorHomeLocalRotation;
                indicator.localScale = _indicatorHomeLocalScale;
            }
        }

        private bool DebugKeyPressed()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            return false;
#elif ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard[debugKey].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(debugKey);
#else
            return false;
#endif
        }

        private void DebugKeyHandling()
        {
            if (!DebugKeyPressed()) return;
            if (isSocketed)
            {
                socket.Remove(this);
                Return();
            }
            else
            {
                if (!socket || !socket.CanSocket()) return;
                socket.EndHovering(this);
                IsSocketed = true;
                var parentSocket = socket.Insert(this);
                LerpToPosition(parentSocket);
            }
        }

        private void LerpToPosition(Transform pivot)
        {
            //_interactable.OnStateChanged(InteractionState.None, _interactable.CurrentInteractor);
            transform.parent = pivot.transform;
            transform.position = pivot.transform.position;
            transform.rotation = pivot.transform.rotation;
            // Reparenting with worldPositionStays bakes the socket's lossy scale into localScale;
            // restore the authored scale so repeated socket/unsocket cycles don't drift toward 0.
            // Sockets that resize their contents (inventory grid scale-to-fit) supply their own.
            transform.localScale = socket != null && socket.TryGetSocketedScale(this, out var socketedScale)
                ? socketedScale
                : _initialLocalScale;
        }

        private void Return()
        {
            if (_isReturning) return;
            IsSocketed = false;
            transform.parent = null;
            if (!shouldReturnToLastSocket) return;
            bool canReuseLast = _lastSocket != null && _lastSocket.CanSocket() && _lastSocket.CanSocket(this);
            if (canReuseLast)
                Insert(_lastSocket);
            else
                ReturnToParent();
        }

        private void ReturnToParent()
        {
            if (useSmoothReturn && _tweener != null)
            {
                ReturnWithTween();
            }
            else
            {
                ReturnImmediate();
            }
        }

        private void ReturnImmediate()
        {
            transform.SetParent(_initialParent);
            transform.localPosition = _initialLocalPosition;
            transform.localRotation = _initialLocalRotation;
            transform.localScale = _initialLocalScale;
            _returned.OnNext(Unit.Default);
        }

        // Drops the previous return's completion handler and helper object so repeated returns
        // do not stack handlers or leave "_ReturnTarget" objects behind.
        private void ClearReturnTween()
        {
            if (_returnCompleteHandler != null)
            {
                _returnTweenable.OnTweenComplete -= _returnCompleteHandler;
                _returnCompleteHandler = null;
            }

            if (_returnTarget != null) Destroy(_returnTarget.gameObject);
            _returnTarget = null;
        }

        private void ReturnWithTween()
        {
            ClearReturnTween();
            _isReturning = true;

            var targetTransform = new GameObject($"{gameObject.name}_ReturnTarget").transform;
            _returnTarget = targetTransform;
            if (_initialParent != null)
            {
                targetTransform.SetParent(_initialParent);
                targetTransform.localPosition = _initialLocalPosition;
                targetTransform.localRotation = _initialLocalRotation;
            }
            else
            {
                targetTransform.position = transform.position;
                targetTransform.rotation = transform.rotation;
            }

            // Initialize and start the tween
            _returnTweenable.Initialize(transform, targetTransform);
            _tweener.AddTweenable(_returnTweenable);

            // Set up completion callback
            _returnCompleteHandler = () =>
            {
                transform.SetParent(_initialParent);
                transform.localPosition = _initialLocalPosition;
                transform.localRotation = _initialLocalRotation;
                transform.localScale = _initialLocalScale;


                ClearReturnTween();
                _isReturning = false;
                _returned.OnNext(Unit.Default);
            };
            _returnTweenable.OnTweenComplete += _returnCompleteHandler;
        }


        private void DetectSockets()
        {
            if (isSocketed) return;

            var closestSocket = FindClosestAcceptableSocket();

            // Handle socket enter
            if (closestSocket != null && closestSocket != socket)
            {
                // End hovering on previous socket if it exists
                if (socket != null)
                {
                    socket.EndHovering(this);
                }

                socket = closestSocket;
                socket.StartHovering(this);
            }

            // Handle socket exit
            if (closestSocket == null && socket != null)
            {
                socket.EndHovering(this);
                socket = null;
            }
        }

        /// <summary>
        /// Overlap-scans the detection sphere and returns the nearest socket that is both
        /// available (<see cref="AbstractSocket.CanSocket()"/>) and accepts this socketable
        /// (<see cref="AbstractSocket.CanSocket(Socketable)"/>), or null if none qualify.
        /// </summary>
        private AbstractSocket FindClosestAcceptableSocket()
        {
            // Calculate world position of detection sphere center with local offset
            Vector3 detectionCenter = transform.TransformPoint(detectionOffset);

            // Physics layer mask narrows the overlap query; category mask gates the match below.
            int hitCount =
                Physics.OverlapSphereNonAlloc(detectionCenter, detectionRadius, _overlapResults, socketLayerMask.value);

            AbstractSocket closestSocket = null;
            float closestDistance = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                var col = _overlapResults[i];
                if (col == null) continue;
                var detectedSocket = col.GetComponent<AbstractSocket>();
                if (detectedSocket == null) continue;

                bool canSocket = detectedSocket.CanSocket();
                bool canAcceptMe = detectedSocket.CanSocket(this);
                float distance = Vector3.Distance(detectionCenter, col.transform.position);

                if (!canSocket || !canAcceptMe) continue;

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestSocket = detectedSocket;
                }
            }

            return closestSocket;
        }

        /// <summary>
        /// Re-detects the closest acceptable socket at release time. DetectSockets only runs
        /// while selected and nulls <see cref="socket"/> on any frame the socket collider is
        /// missing from the (capped, order-undefined) overlap results, so the live ref can be
        /// stale/null on the exact release frame. Re-scanning here from the current position
        /// keeps a still-hovered socket valid so the OnDeselected insert path can fire.
        /// </summary>
        private void RecoverSocketOnRelease()
        {
            if (isSocketed) return;
            if (socket != null && socket.CanSocket() && socket.CanSocket(this)) return;

            var recovered = FindClosestAcceptableSocket();
            if (recovered == null || recovered == socket) return;

            if (socket != null) socket.EndHovering(this);
            socket = recovered;
            socket.StartHovering(this);
        }

        /// <summary>
        /// Shows the indicator at the specified position and rotation, detached from this object.
        /// </summary>
        public void Indicate(Vector3 position, Quaternion rotation)
        {
            if (!indicator) return;
            if (isSocketed)
            {
                HideIndicator();
                return;
            }

            var parent = socket != null ? socket.transform : null;
            if (indicator.parent != parent)
            {
                indicator.SetParent(parent, worldPositionStays: true);
            }

            indicator.SetPositionAndRotation(position, rotation);
            indicator.gameObject.SetActive(true);
        }

        /// <summary>
        /// Hides the socket indicator and returns it to its original parent.
        /// </summary>
        public void StopIndication()
        {
            HideIndicator();
        }

        /// <summary>
        /// Forces the object to return to its original position immediately without animation.
        /// </summary>
        public void ForceReturn()
        {
            if (_isReturning)
            {
                if (_tweener != null)
                {
                    _tweener.RemoveTweenable(_returnTweenable);
                }

                ClearReturnTween();

                _isReturning = false;
            }

            ReturnImmediate();
        }

        /// <summary>
        /// Forces the object to return to its original position with smooth animation.
        /// </summary>
        public void ForceReturnWithTween()
        {
            if (_isReturning)
            {
                // Stop any ongoing tween
                if (_tweener != null)
                {
                    _tweener.RemoveTweenable(_returnTweenable);
                }

                ClearReturnTween();

                _isReturning = false;
            }

            ReturnWithTween();
        }

        /// <summary>Leaves the current socket, if any, and goes back to where the object started.</summary>
        public void ReturnToOriginalState()
        {
            if (isSocketed && socket != null)
            {
                _lastSocket = null;
                socket.Remove(this);
            }

            if (socket != null)
            {
                socket.EndHovering(this);
            }

            IsSocketed = false;
            socket = null;
            HideIndicator();
            ForceReturn();
        }

        private void OnDrawGizmosSelected()
        {
            if (detectionRadius <= 0) return;

            // Calculate world position of detection sphere center with local offset
            Vector3 detectionCenter = transform.TransformPoint(detectionOffset);

            // Draw wire sphere to visualize detection range
            Gizmos.color = new Color(0f, 1f, 0f, 0.5f); // Green with transparency
            Gizmos.DrawWireSphere(detectionCenter, detectionRadius);

            // Draw a line from transform to detection center
            Gizmos.color = new Color(0f, 1f, 0f, 0.3f);
            Gizmos.DrawLine(transform.position, detectionCenter);

            // Draw a small sphere at the detection center
            Gizmos.color = new Color(0f, 1f, 0f, 0.8f);
            Gizmos.DrawSphere(detectionCenter, 0.02f);

            // Reset color
            Gizmos.color = Color.white;
        }
    }

    /// <summary>UnityEvent that carries a socket.</summary>
    [System.Serializable]
    public class SocketEvent : UnityEvent<AbstractSocket>
    {
    }
}