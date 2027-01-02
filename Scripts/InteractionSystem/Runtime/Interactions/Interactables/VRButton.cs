using System;
using Shababeek.Diagnostics;
using Shababeek.Interactions.Core;
using Shababeek.ReactiveVars;
using TMPro;
using Shababeek.ReactiveVars.Rx;
using UnityEngine;
using UnityEngine.Events;

namespace Shababeek.Interactions
{
    /// <summary>
    /// Determines how the button visually represents its inactive state.
    /// </summary>
    public enum ButtonInactiveMode
    {
        /// <summary>Swaps between two GameObjects for active/inactive visuals.</summary>
        SwapGameObjects,
        /// <summary>Sets an Animator bool to toggle active/inactive visuals.</summary>
        AnimationBool,
        /// <summary>Changes the button height to indicate inactive state.</summary>
        HeightChange
    }

    /// <summary>
    /// VR button component that provides physical button interaction with visual feedback.
    /// Handles trigger-based activation, button press animations, and click events
    /// with configurable press depth and cooldown periods.
    /// </summary>
    /// <remarks>
    /// This component creates a physical button that can be pressed by VR controllers.
    /// It provides smooth press animations and prevents rapid-fire clicking through cooldown.
    /// The button raises events for click, button down, and button up actions with
    /// corresponding observables for reactive programming.
    /// </remarks>
    [AddComponentMenu(menuName: "Shababeek/Interactions/Interactables/VRButton")]
    public class VRButton : MonoBehaviour
    {
        [Tooltip("Event invoked when the button is clicked (pressed and released).")]
        [SerializeField] private UnityEvent onClick = new();

        [Tooltip("Event invoked when the button is pressed down.")]
        [SerializeField] private UnityEvent onButtonDown = new();

        [Tooltip("Event invoked when the button is released.")]
        [SerializeField] private UnityEvent onButtonUp = new();

        [Tooltip("The transform of the button visual element that moves during press.")]
        [SerializeField] private Transform button;

        [Tooltip("Position of the button when not pressed.")]
        [SerializeField] private Vector3 normalPosition = new Vector3(0, .5f, 0);

        [Tooltip("Position of the button when fully pressed.")]
        [SerializeField] private Vector3 pressedPosition = new Vector3(0, .2f, 0);


        [Tooltip("Speed of button press animation.")]
        [SerializeField] private float pressSpeed = 10;

        [Tooltip("Minimum time in seconds between successive button presses.")]
        [SerializeField] private float coolDownTime = .2f;

        [Tooltip("Name substring to identify the pressing collider.")]
        [SerializeField] private string pressColliderNameFilter = "";

        [Tooltip(
            "Only accept a press from a collider that belongs to a Hand. Leave this off for a " +
            "button bolted to the world, where anything may press it. Turn it on for a button " +
            "mounted on a prop the player carries around a room, where a table edge or a dropped " +
            "box would otherwise press it as readily as a finger does.")]
        [SerializeField] private bool handsOnly;

        [Header("Label")]
        [Tooltip("Text mesh used to display the button label.")]
        [SerializeField] private TMP_Text labelText;

        [Header("Inactive Mode")]
        [Tooltip("How the button represents its inactive state visually.")]
        [SerializeField] private ButtonInactiveMode inactiveMode = ButtonInactiveMode.SwapGameObjects;

        [Tooltip("GameObject shown when the button is active (SwapGameObjects mode).")]
        [SerializeField] private GameObject activeVisual;

        [Tooltip("GameObject shown when the button is inactive (SwapGameObjects mode).")]
        [SerializeField] private GameObject inactiveVisual;

        [Tooltip("Animator used for active/inactive transitions (AnimationBool mode).")]
        [SerializeField] private Animator buttonAnimator;

        [Tooltip("Animator bool parameter name for active state (AnimationBool mode).")]
        [SerializeField] private string activeBoolName = "Active";

        [Tooltip("Button height when inactive (HeightChange mode).")]
        [SerializeField] private float inactiveHeight = 0.05f;

        [Header("Audio Feedback")]
        [Tooltip("AudioSource for button sounds. Auto-created if left empty.")]
        [SerializeField] private AudioSource audioSource;

        [Tooltip("Sound played when the button is pressed down. Leave empty to disable.")]
        [SerializeField] private AudioClip pressSound;

        [Tooltip("Sound played when the button is released (click). Leave empty to disable.")]
        [SerializeField] private AudioClip releaseSound;

        [Tooltip("Volume of button sounds.")]
        [SerializeField] [Range(0f, 1f)] private float soundVolume = 1f;

        [Header("Haptic Feedback")]
        [Tooltip("Send haptic impulse on button press.")]
        [SerializeField] private bool useHaptics = false;

        [Tooltip("Haptic amplitude on press (0–1).")]
        [SerializeField] [Range(0f, 1f)] private float hapticAmplitude = 0.5f;

        [Tooltip("Haptic duration on press in seconds.")]
        [SerializeField] private float hapticDuration = 0.1f;

        [Tooltip("Optional haptic pattern asset; overrides amplitude/duration when assigned.")]
        [SerializeField] private HapticPattern hapticPattern;

        [ReadOnly][SerializeField] private bool isDown;

        /// <summary>
        /// A hand that may never press this button, assigned at runtime. Only consulted when
        /// <see cref="handsOnly"/> is on.
        /// </summary>
        /// <remarks>
        /// This exists for buttons mounted on a held prop. The hand doing the holding has its
        /// fingers curled around the grip inches from the controls, so without this it presses
        /// them by standing still — and the player never gets to press anything, because the
        /// button is already down before their other hand arrives.
        /// </remarks>
        public Hand IgnoredHand { get; set; }

        private float _coolDownTimer = 0;
        private float _t = 0;
        private bool _isActive = true;
        private Vector3 _originalScale;

        /// <summary>
        /// Observable that fires when the button is clicked.
        /// </summary>
        /// <value>An observable that emits a Unit when the button is activated.</value>
        public IObservable<Unit> OnClick => onClick.AsObservable();

        /// <summary>
        /// Observable that fires when the button is pressed down.
        /// </summary>
        /// <value>An observable that emits a Unit when the button is pressed down.</value>
        public IObservable<Unit> OnButtonDown => onButtonDown.AsObservable();

        /// <summary>
        /// Observable that fires when the button is released.
        /// </summary>
        /// <value>An observable that emits a Unit when the button is released.</value>
        public IObservable<Unit> OnButtonUp => onButtonUp.AsObservable();

        /// <summary>
        /// Gets or sets the button transform that moves during press animations.
        /// </summary>
        /// <value>The transform of the button visual element.</value>
        public Transform Button
        {
            get => button;
            set => button = value;
        }

        /// <summary>
        /// Gets or sets the button label text.
        /// </summary>
        public string Label
        {
            get => labelText != null ? labelText.text : string.Empty;
            set { if (labelText != null) labelText.text = value; }
        }

        /// <summary>
        /// Gets how far the button is currently pressed, from 0 (released) to 1 (fully pressed).
        /// </summary>
        public float PressAmount => _t;

        /// <summary>
        /// Gets or sets whether the button is interactable.
        /// </summary>
        public bool IsActive
        {
            get => _isActive;
            set => SetActive(value);
        }

        void Awake()
        {
            if (button == null)
            {
                button = transform.GetChild(0);
            }
            _originalScale = transform.localScale;

            if ((pressSound != null || releaseSound != null) && audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.spatialBlend = 1f;
                audioSource.playOnAwake = false;
            }
        }

        /// <summary>
        /// Activates or deactivates the button using the configured inactive mode.
        /// </summary>
        public void SetActive(bool active)
        {
            // Deliberately not toggling `enabled`: Update drives the press animation and
            // OnTriggerExit ends the press, so a listener that deactivates the button from
            // inside onButtonDown would otherwise freeze it half-pressed with isDown stuck.
            _isActive = active;

            switch (inactiveMode)
            {
                case ButtonInactiveMode.SwapGameObjects:
                    if (activeVisual != null) activeVisual.SetActive(active);
                    if (inactiveVisual != null) inactiveVisual.SetActive(!active);
                    break;

                case ButtonInactiveMode.AnimationBool:
                    if (buttonAnimator != null) buttonAnimator.SetBool(activeBoolName, active);
                    break;

                case ButtonInactiveMode.HeightChange:
                    var scale = _originalScale;
                    if (!active) scale.y = inactiveHeight;
                    transform.localScale = scale;
                    break;
            }
        }

        private void Update()
        {
            _coolDownTimer += Time.deltaTime;
            _t += (isDown ? Time.deltaTime : -Time.deltaTime) * pressSpeed;
            _t = Mathf.Clamp01(_t);
            button.transform.localPosition = Vector3.Lerp(normalPosition, pressedPosition, _t);
        }

        /// <summary>
        /// Whether this collider is allowed to press the button.
        /// </summary>
        /// <remarks>
        /// Off by default, so every button authored before this existed behaves exactly as it
        /// always did: whatever enters, presses. When on, the test walks up to the rig's hand
        /// root, which is the only reliable marker available — the finger colliders ship
        /// untagged, on layer 0, and every one of them is named "Capsule", so neither a layer
        /// mask nor <see cref="pressColliderNameFilter"/> can tell a fingertip from a filing cabinet.
        /// </remarks>
        private bool Accepts(Collider other)
        {
            if (!handsOnly) return true;

            var pressingHand = other.GetComponentInParent<Hand>();
            return pressingHand != null && pressingHand != IgnoredHand;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled || !_isActive) return;
            if (pressColliderNameFilter != "" && !other.gameObject.name.Contains(pressColliderNameFilter)) return;
            if (!Accepts(other)) return;
            if (_coolDownTimer < coolDownTime) return;
            if (isDown) return;
            _coolDownTimer = 0;
            ActivityMonitor.Report(ActivityKind.Button, this, "pressed");
            onButtonDown.Invoke();
            isDown = true;
            PlaySound(pressSound);
            if (useHaptics) SendHaptic(other);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!isDown) return;

            // A collider that was never allowed to press must not be allowed to release either.
            // Without this, a rejected collider leaving the volume ends a press some other,
            // legitimate finger is still holding down.
            if (!Accepts(other)) return;

            ActivityMonitor.Report(ActivityKind.Button, this, "clicked");
            onButtonUp.Invoke();
            onClick.Invoke();
            isDown = false;
            PlaySound(releaseSound);
        }

        private void PlaySound(AudioClip clip)
        {
            if (audioSource == null || clip == null) return;
            audioSource.PlayOneShotTracked(clip, soundVolume);
        }

        private void SendHaptic(Collider other)
        {
            var name = other.gameObject.name.ToLowerInvariant();
            bool isLeft = name.Contains("left");
            bool isRight = name.Contains("right");

            if (isLeft || (!isLeft && !isRight))
                TrySendHaptic(UnityEngine.XR.XRNode.LeftHand);
            if (isRight || (!isLeft && !isRight))
                TrySendHaptic(UnityEngine.XR.XRNode.RightHand);
        }

        private async void TrySendHaptic(UnityEngine.XR.XRNode node)
        {
            if (hapticPattern != null)
            {
                try
                {
                    await HapticPatternPlayer.PlayOnNode(hapticPattern, node, destroyCancellationToken);
                }
                catch (System.OperationCanceledException)
                {
                    // Button destroyed mid-pattern — nothing to clean up.
                }
                return;
            }

            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            device.SendHapticImpulse(0, hapticAmplitude, hapticDuration);
        }
    }
}