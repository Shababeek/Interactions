using System;
using Shababeek.Diagnostics;
using Shababeek.ReactiveVars;
using UnityEngine;
using Shababeek.Interactions.Core;
using Shababeek.ReactiveVars.Rx;

namespace Shababeek.Interactions
{
    /// <summary>
    /// Defines which hands can interact with an interactable object.
    /// </summary>
    [Flags]
    public enum InteractionHand
    {
        Left = 1,
        Right = 2,
    }
    /// <summary>
    /// Controls whether an interactable adopts the hand's layer when selected.
    /// </summary>
    public enum LayerBehavior
    {
        MatchHand = 1,
        KeepOriginal = 2,
    }

    /// <summary>
    /// Base class for all interactable objects in the interaction system.
    /// Provides the foundation for hover, selection, and activation interactions.
    /// </summary>
    public abstract class InteractableBase : MonoBehaviour
    {
        [Tooltip("Specifies which hands can interact with this object (Left, Right, or Both).")]
        [SerializeField] private InteractionHand interactionHand = (InteractionHand.Left | InteractionHand.Right);

        [Tooltip("The button that triggers selection of this interactable (Grip or Trigger).")]
        [SerializeField] private XRButton selectionButton = XRButton.Grip;

        [Tooltip("Whether this interactable should adopt the hand's layer while selected.")] 
        [SerializeField] private LayerBehavior layerBehavior = LayerBehavior.MatchHand;

        [SerializeField] private InteractorUnityEvent onSelected = new();
        [SerializeField] private InteractorUnityEvent onDeselected = new();
        [SerializeField] private InteractorUnityEvent onHoverStart = new();
        [SerializeField] private InteractorUnityEvent onHoverEnd = new();
        [SerializeField] private InteractorUnityEvent onUseStarted = new();
        [SerializeField] private InteractorUnityEvent onUseEnded = new();
        [SerializeField] private InteractorUnityEvent onThumbPressed = new();
        [SerializeField] private InteractorUnityEvent onThumbReleased = new();
        [SerializeField] private InteractorUnityEvent onAPressed = new();
        [SerializeField] private InteractorUnityEvent onAReleased = new();
        [SerializeField] private InteractorUnityEvent onBPressed = new();
        [SerializeField] private InteractorUnityEvent onBReleased = new();
        
        [Tooltip("Indicates whether this interactable is currently selected.")]
        [SerializeField] [ReadOnly] private bool isSelected;
        [Tooltip("The interactor that is currently interacting with this object.")] 
        [SerializeField] [ReadOnly] private InteractorBase currentInteractor;
        [Tooltip("The current interaction state of this interactable.")] 
        [SerializeField] [ReadOnly] private InteractionState currentState;

        [Tooltip("Seconds after release before the object returns to its own layers, so it does not collide with the hand that dropped it.")]
        [SerializeField] private float delayBeforeChangingLayers = .1f;

        [Tooltip("Indicates whether this interactable is currently being used (secondary button pressed).")]
        [SerializeField] [ReadOnly] private bool isUsing;

        private PoseConstrainer _constrainer;

        private Collider[] _colliders;
        private int[] _collisionLayers;
        private int _layer;
        private bool _layersOverridden;
        private int _layerRestoreVersion;

        /// <summary>Pose Constrainer on this object, if it has one.</summary>
        public PoseConstrainer Constrainer => _constrainer ??= GetComponent<PoseConstrainer>();

        /// <summary>Misspelled name of <see cref="Constrainer"/>, kept so existing scripts compile.</summary>
        [Obsolete("Use Constrainer.")]
        public PoseConstrainer Constrainter => Constrainer;

        // Scale compensation - prevents shearing during editor pose setup and runtime manipulation
        protected Transform ScaleCompensator;

        /// <summary>
        /// Transform used for pose constraints and hand positioning.
        /// Returns the scale compensator if it exists, otherwise returns this transform.
        /// </summary>
        public Transform ConstraintTransform => ScaleCompensator ? ScaleCompensator : transform;

        /// <summary>
        /// Gets the interactableObject child transform if it exists.
        /// This is the standard location for models/visuals in all interactables.
        /// </summary>
        public Transform InteractableObject => !ScaleCompensator ? null : ScaleCompensator.Find("interactableObject");

        /// <summary>
        /// Indicates whether this interactable is currently selected by an interactor.
        /// </summary>
        public bool IsSelected => isSelected;

        /// <summary>
        /// Observable that fires when this interactable is selected by an interactor.
        /// </summary>
        public IObservable<InteractorBase> OnSelected => onSelected.AsObservable();

        /// <summary>
        /// Observable that fires when this interactable is deselected by an interactor.
        /// </summary>
        public IObservable<InteractorBase> OnDeselected => onDeselected.AsObservable();

        /// <summary>
        /// Observable that fires when an interactor starts hovering over this interactable.
        /// </summary>
        public IObservable<InteractorBase> OnHoverStarted => onHoverStart.AsObservable();

        /// <summary>
        /// Observable that fires when an interactor stops hovering over this interactable.
        /// </summary>
        /// <value>An observable that emits the interactor that stopped hovering.</value>
        public IObservable<InteractorBase> OnHoverEnded => onHoverEnd.AsObservable();

        /// <summary>
        /// Observable that fires when the secondary button is pressed while this interactable is selected.
        /// </summary>
        /// <value>An observable that emits the interactor that activated this object.</value>
        public IObservable<InteractorBase> OnUseStarted => onUseStarted.AsObservable();

        /// <summary>
        /// Observable that fires when the secondary button is released while this interactable is selected.
        /// </summary>
        /// <value>An observable that emits the interactor that deactivated this object.</value>
        public IObservable<InteractorBase> OnUseEnded => onUseEnded.AsObservable();

        /// <summary>
        /// Observable that fires when a thumb button (A/B) is pressed while this interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnThumbPressed => onThumbPressed.AsObservable();

        /// <summary>
        /// Observable that fires when a thumb button (A/B) is released while this interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnThumbReleased => onThumbReleased.AsObservable();

        /// <summary>
        /// Observable that fires when the A (primary) face button is pressed while this
        /// interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnAPressed => onAPressed.AsObservable();

        /// <summary>
        /// Observable that fires when the A (primary) face button is released while this
        /// interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnAReleased => onAReleased.AsObservable();

        /// <summary>
        /// Observable that fires when the B (secondary) face button is pressed while this
        /// interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnBPressed => onBPressed.AsObservable();

        /// <summary>
        /// Observable that fires when the B (secondary) face button is released while this
        /// interactable is selected.
        /// </summary>
        public IObservable<InteractorBase> OnBReleased => onBReleased.AsObservable();

        /// <summary>
        /// The button that triggers selection of this interactable.
        /// </summary>
        /// <value>The XR button used for selection (Grip or Trigger).</value>
        public XRButton SelectionButton => selectionButton;

        /// <summary>
        /// The current interaction state of this interactable.
        /// </summary>  
        /// <value>The current interaction state (None, Hovering, Selected).</value>
        public InteractionState CurrentState => currentState;

        /// <summary>
        /// The interactor that is currently interacting with this object.
        /// </summary>
        /// <value>The current interactor, or null if no interaction is active.</value>
        public InteractorBase CurrentInteractor => currentInteractor;

        /// <summary>
        /// Indicates whether this interactable is currently being used (secondary button pressed).
        /// </summary>
        /// <value>True if the interactable is being used, false otherwise.</value>
        public bool IsUsing => isUsing;


        /// <summary>Hands allowed to interact with this object.</summary>
        public InteractionHand InteractionHand
        {
            get => interactionHand;
            set => interactionHand = value;
        }

        /// <summary>Pose Constrainer used for the given hand.</summary>
        public PoseConstrainer this[HandIdentifier index] => Constrainer;

        protected virtual void Awake()
        {
            ValidateAndCreateHierarchy();
            InitializeInteractable();
        }

        /// <summary>
        /// Handles state changes for this interactable.
        /// This method manages the transition between different interaction states
        /// and invokes the appropriate events in the interactable.
        /// </summary>
        /// <param name="state">The new interaction state to transition to.</param>
        /// <param name="interactor">The interactor that triggered the state change.</param>
        public void OnStateChanged(InteractionState state, InteractorBase interactor)
        {
            if (this.currentState == state) return;
            currentInteractor = interactor;
            switch (state)
            {
                case InteractionState.None:
                    HandleNoneState();
                    break;
                case InteractionState.Hovering:
                    HandleHoverState();
                    break;
                case InteractionState.Selected:
                    HandleSelectionState();
                    break;
            }
        }

        private void HandleNoneState()
        {
            if (currentState == InteractionState.Selected)
            {
                isUsing = false;
                DeSelected();
                isSelected = false;
                ReportActivity("released");
                onDeselected.Invoke(currentInteractor);
                if (layerBehavior == LayerBehavior.MatchHand)
                    RestoreLayers();
            }
            else if (currentState == InteractionState.Hovering)
            {
                EndHover();
                ReportActivity("hover ended");
                onHoverEnd.Invoke(currentInteractor);
            }

            currentState = InteractionState.None;
            currentInteractor = null;
        }

        private void HandleHoverState()
        {
            if (currentState == InteractionState.Selected)
            {
                isUsing = false;
                DeSelected();
                isSelected = false;
                ReportActivity("released");
                onDeselected.Invoke(currentInteractor);
                if (layerBehavior == LayerBehavior.MatchHand)
                    RestoreLayers();
            }

            currentState = InteractionState.Hovering;
            StartHover();
            ReportActivity("hovered");
            onHoverStart.Invoke(currentInteractor);
        }

        private void HandleSelectionState()
        {
            if (currentState == InteractionState.Hovering)
            {
                try
                {
                    onHoverEnd.Invoke(currentInteractor);
                }
                catch (Exception ee)
                {
                    Debug.LogError(ee, this);
                }

                EndHover();
            }

            try
            {
                if (Select())
                {
                    SettleAbortedSelection();
                    return;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            isSelected = true;
            try
            {
                ReportActivity("grabbed");
                onSelected.Invoke(currentInteractor);

                // A new selection cancels any restore still pending from the previous release.
                _layerRestoreVersion++;
                if (layerBehavior == LayerBehavior.MatchHand)
                {
                    // Capture only while the object is on its own layers. On a quick re-grab
                    // (hand-to-hand pass) it is still on the previous hand's layer.
                    if (!_layersOverridden)
                    {
                        _layer = gameObject.layer;
                        for (int i = 0; i < _collisionLayers.Length; i++)
                        {
                            _collisionLayers[i] = _colliders[i].gameObject.layer;
                        }
                    }

                    _layersOverridden = true;
                    foreach (var collider in _colliders)
                    {
                        collider.gameObject.layer = currentInteractor.gameObject.layer;
                    }

                    gameObject.layer = currentInteractor.gameObject.layer;
                }
            }
            catch (Exception ee)
            {
                Debug.LogError(ee, this);
            }

            currentState = InteractionState.Selected;
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        private void ReportActivity(string what)
        {
            if (!ActivityMonitor.IsRecording) return;
            string hand = currentInteractor ? $" by {currentInteractor.HandIdentifier}" : string.Empty;
            ActivityMonitor.Report(ActivityKind.Interactable, this, what + hand);
        }

        private void SettleAbortedSelection()
        {
            // Hover end has already been raised, so land in None: the next hover then raises hover
            // start again instead of being ignored as a repeat, and no stale interactor is kept.
            if (currentState == InteractionState.Selected) return;
            currentState = InteractionState.None;
            currentInteractor = null;
        }

        private async void RestoreLayers()
        {
            if (_colliders == null || _collisionLayers == null || !_layersOverridden) return;
            int version = ++_layerRestoreVersion;
            try
            {
                await Awaitable.WaitForSecondsAsync(delayBeforeChangingLayers, destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (version != _layerRestoreVersion) return; // re-selected during the delay
            for (var i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i]) _colliders[i].gameObject.layer = _collisionLayers[i];
            }

            gameObject.layer = _layer;
            _layersOverridden = false;
        }

        /// <summary>
        /// Called when the secondary button is pressed while this interactable is selected.
        /// Override this method to implement custom use behavior.
        /// </summary>
        protected virtual void UseStarted()
        {
        }

        /// <summary>
        /// Called when an interactor starts hovering over this interactable.
        /// Override this method to implement custom hover start behavior.
        /// </summary>
        protected virtual void StartHover()
        {
        }

        /// <summary>
        /// Called when an interactor stops hovering over this interactable.
        /// Override this method to implement custom hover end behavior.
        /// </summary>
        protected virtual void EndHover()
        {
        }

        /// <summary>
        /// Attempts to select this interactable.
        /// </summary>
        /// <returns>True if selection should be cancelled/aborted, false to proceed normally.</returns>
        protected abstract bool Select();

        /// <summary>
        /// Called when this interactable is deselected.
        /// Override this method to implement custom deselection behavior.
        /// </summary>
        protected abstract void DeSelected();

        /// <summary>
        /// Called when the secondary button is released while this interactable is selected.
        /// Override this method to implement custom use end behavior.
        /// </summary>
        protected virtual void UseEnded()
        {
        }

        /// <summary>
        /// Checks if the specified hand is valid for interacting with this object.
        /// </summary>
        /// <param name="hand">The hand identifier to check</param>
        /// <returns>True if the hand can interact with this object, false otherwise</returns>
        public bool CanInteract(HandIdentifier hand)
        {
            var handID = (int)hand;
            var valid = (int)interactionHand;
            var useableHand = (valid & handID) != 0;
            return useableHand && enabled && gameObject.activeInHierarchy;
        }

        /// <summary>
        /// Whether the given transform belongs to an interactor currently holding this object
        /// (the interactor itself or any of its children, e.g. hand colliders). Used by feature
        /// components (blades, etc.) to avoid self-hits. The base checks the primary interactor;
        /// interactables that support extra grips override to widen the check.
        /// </summary>
        public virtual bool IsHeldBy(Transform other)
        {
            return currentInteractor != null && other.IsChildOf(currentInteractor.transform);
        }

        /// <summary>
        /// Whether a second interactor may join while this interactable is selected.
        /// Two-handed interactables override this; the default refuses.
        /// </summary>
        public virtual bool CanAcceptSecondaryInteractor(InteractorBase interactor) => false;

        /// <summary>
        /// Attempts to attach a second interactor to an already-selected interactable.
        /// Runs outside the primary state machine. Returns true when accepted.
        /// </summary>
        public virtual bool TrySecondarySelect(InteractorBase interactor) => false;

        /// <summary>
        /// Detaches the given secondary interactor. No-op when it is not the secondary holder.
        /// </summary>
        public virtual void SecondaryDeselect(InteractorBase interactor) { }

        /// <summary>
        /// Whether the use/activation action is currently permitted while selected.
        /// Subclasses override to gate activation (e.g. an object that must be held with
        /// two hands before it can be used). Default always allows use.
        /// </summary>
        protected virtual bool CanBeUsed => true;

        /// <summary>
        /// Starts the use action for this interactable.
        /// Called when the secondary button is pressed while selected.
        /// </summary>
        /// <param name="interactorBase">The interactor that started using this object</param>
        public void StartUsing(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected && CanBeUsed)
            {
                isUsing = true;
                ReportActivity("use started");
                onUseStarted.Invoke(currentInteractor);
                UseStarted();
            }
        }

        /// <summary>
        /// Stops the use action for this interactable.
        /// Called when the secondary button is released while selected.
        /// </summary>
        /// <param name="interactorBase">The interactor that stopped using this object</param>
        public void StopUsing(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                isUsing = false;
                ReportActivity("use ended");
                onUseEnded.Invoke(currentInteractor);
                UseEnded();
            }
        }

        /// <summary>
        /// Called when a thumb button (A/B) is pressed while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void ThumbPress(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onThumbPressed.Invoke(currentInteractor);
                ThumbPressed();
            }
        }

        /// <summary>
        /// Called when a thumb button (A/B) is released while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void ThumbRelease(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onThumbReleased.Invoke(currentInteractor);
                ThumbReleased();
            }
        }

        /// <summary>
        /// Called when a thumb button is pressed while this interactable is selected.
        /// Override this method to implement custom thumb press behavior.
        /// </summary>
        protected virtual void ThumbPressed()
        {
        }

        /// <summary>
        /// Called when a thumb button is released while this interactable is selected.
        /// Override this method to implement custom thumb release behavior.
        /// </summary>
        protected virtual void ThumbReleased()
        {
        }

        /// <summary>
        /// Called when the A (primary) face button is pressed while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void APress(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onAPressed.Invoke(currentInteractor);
                APressed();
            }
        }

        /// <summary>
        /// Called when the A (primary) face button is released while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void ARelease(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onAReleased.Invoke(currentInteractor);
                AReleased();
            }
        }

        /// <summary>
        /// Called when the B (secondary) face button is pressed while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void BPress(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onBPressed.Invoke(currentInteractor);
                BPressed();
            }
        }

        /// <summary>
        /// Called when the B (secondary) face button is released while this interactable is selected.
        /// </summary>
        /// <param name="interactorBase">The interactor holding this object.</param>
        public void BRelease(InteractorBase interactorBase)
        {
            if (this.currentState == InteractionState.Selected)
            {
                onBReleased.Invoke(currentInteractor);
                BReleased();
            }
        }

        /// <summary>
        /// Called when the A (primary) face button is pressed while this interactable is selected.
        /// Override this method to implement custom A press behavior. Under hand tracking the
        /// provider's thumb-curl fallback is what feeds this — a tracked hand has no face buttons.
        /// </summary>
        protected virtual void APressed()
        {
        }

        /// <summary>
        /// Called when the A (primary) face button is released while this interactable is selected.
        /// Override this method to implement custom A release behavior.
        /// </summary>
        protected virtual void AReleased()
        {
        }

        /// <summary>
        /// Called when the B (secondary) face button is pressed while this interactable is selected.
        /// Override this method to implement custom B press behavior. Note that under hand
        /// tracking this never fires — there is no gesture standing in for B.
        /// </summary>
        protected virtual void BPressed()
        {
        }

        /// <summary>
        /// Called when the B (secondary) face button is released while this interactable is selected.
        /// Override this method to implement custom B release behavior.
        /// </summary>
        protected virtual void BReleased()
        {
        }

        /// <summary>
        /// The holding interactor's thumbstick, in the range [-1, 1] per axis. Zero when
        /// nothing holds this, when the holding hand has no stick (hand tracking), or when
        /// the config's thumbstick action was never wired — consumers treat zero as neutral
        /// rather than "no data".
        /// </summary>
        protected Vector2 Thumbstick => CurrentInteractor != null ? CurrentInteractor.Thumbstick : Vector2.zero;

        protected virtual void Reset()
        {
            ValidateAndCreateHierarchy();
        }

        protected virtual void OnValidate()
        {
            ValidateAndCreateHierarchy();
        }

        /// <summary>
        /// Override this method in derived classes for custom initialization logic.
        /// </summary>
        protected virtual void InitializeInteractable()
        {
            // Override in derived classes
            _colliders = gameObject.GetComponentsInChildren<Collider>(true);
            _collisionLayers = new int[_colliders.Length];
        }

        /// <summary>Creates the scale compensator and interactable object children if they are missing.</summary>
        public void ValidateAndCreateHierarchy()
        {
            ValidateScaleCompensator();
            ValidateInteractableObject();
        }

        protected void ValidateScaleCompensator()
        {
            if (ScaleCompensator != null && ScaleCompensator.parent == transform)
            {
                return; // Already valid
            }

            var existing = transform.Find("ScaleCompensator");

            if (existing != null)
            {
                if (existing.parent == transform)
                {
                    ScaleCompensator = existing;
                    UpdateScaleCompensatorScale();
                    return;
                }
            }

            CreateScaleCompensator();
        }

        protected void CreateScaleCompensator()
        {
            ScaleCompensator = new GameObject("ScaleCompensator").transform;
            ScaleCompensator.SetParent(transform, false);
            ScaleCompensator.localPosition = Vector3.zero;
            ScaleCompensator.localRotation = Quaternion.identity;

            UpdateScaleCompensatorScale();
        }

        protected void UpdateScaleCompensatorScale()
        {
            if (!ScaleCompensator) return;

            if (transform.parent)
            {
                var parentScale = transform.parent.lossyScale;
                if (Mathf.Approximately(parentScale.x, 0f) ||
                    Mathf.Approximately(parentScale.y, 0f) ||
                    Mathf.Approximately(parentScale.z, 0f))
                {
                    Debug.LogWarning(
                        $"Parent of {gameObject.name} has zero scale. Scale compensator created but not compensating.",
                        this);
                    ScaleCompensator.localScale = Vector3.one;
                    return;
                }

                ScaleCompensator.localScale = new Vector3(
                    1f / parentScale.x,
                    1f / parentScale.y,
                    1f / parentScale.z
                );
            }
            else
            {
                ScaleCompensator.localScale = Vector3.one;
            }
        }

        protected virtual void ValidateInteractableObject()
        {
            if (!ScaleCompensator) return;
            var existing = ScaleCompensator.Find("interactableObject");
            if (existing != null)
            {
                return;
            }

            var wrongLocation = transform.Find("interactableObject");
            if (wrongLocation != null)
            {
                wrongLocation.SetParent(ScaleCompensator, true);
                return;
            }

            CreateInteractableObject();
        }

        protected virtual void CreateInteractableObject()
        {
            var interactableObject = new GameObject("interactableObject").transform;
            interactableObject.SetParent(ScaleCompensator, false);
            interactableObject.localPosition = Vector3.zero;
            interactableObject.localRotation = Quaternion.identity;
            interactableObject.localScale = Vector3.one;
        }

        protected virtual void OnDestroy()
        {
            if (ScaleCompensator)
            {
                // Only destroy if we're not in the middle of a scene unload
                if (ScaleCompensator.gameObject)
                {
                    DestroyImmediate(ScaleCompensator.gameObject);
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (currentState is InteractionState.Selected or InteractionState.Hovering)
            {
                currentInteractor?.Release(this);
            }
        }
    }
}