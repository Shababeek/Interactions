using System;
using Shababeek.Diagnostics;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Rx;
using UnityEngine;
using UnityEngine.Events;

namespace Shababeek.Interactions
{
    /// <summary>
    /// Toggle button that stays pressed until pressed again.
    /// Unlike VRButton which releases on trigger exit, VRToggleButton latches
    /// in the pressed state and only releases on a second press after cooldown.
    /// </summary>
    [AddComponentMenu("Shababeek/Interactions/Interactables/VRToggleButton")]
    public class VRToggleButton : MonoBehaviour
    {
        [Header("Events")]
        [Tooltip("Event invoked whenever the button toggles (on or off).")]
        [SerializeField] private UnityEvent onToggled = new();

        [Tooltip("Event invoked when the button toggles on.")]
        [SerializeField] private UnityEvent onToggledOn = new();

        [Tooltip("Event invoked when the button toggles off.")]
        [SerializeField] private UnityEvent onToggledOff = new();

        [Header("Button Configuration")]
        [Tooltip("The transform of the button visual that moves during press animation.")]
        [SerializeField] private Transform button;

        [Tooltip("Position of the button when not pressed.")]
        [SerializeField] private Vector3 normalPosition = new Vector3(0, .5f, 0);

        [Tooltip("Position of the button when fully pressed.")]
        [SerializeField] private Vector3 pressedPosition = new Vector3(0, .2f, 0);

        [Tooltip("Speed of button press/release animation.")]
        [SerializeField] private float pressSpeed = 10;

        [Tooltip("Minimum time in seconds between successive toggle actions.")]
        [SerializeField] private float coolDownTime = .4f;

        [Tooltip("Only filter colliders whose name contains this string. Leave empty to accept all.")]
        [SerializeField] private string pressColliderNameFilter = "";

        [Header("Audio Feedback")]
        [Tooltip("AudioSource for button sounds. Auto-created if left empty.")]
        [SerializeField] private AudioSource audioSource;

        [Tooltip("Sound played when the button toggles on. Leave empty to disable.")]
        [SerializeField] private AudioClip toggleOnSound;

        [Tooltip("Sound played when the button toggles off. Leave empty to disable.")]
        [SerializeField] private AudioClip toggleOffSound;

        [Tooltip("Volume of button sounds.")]
        [SerializeField] [Range(0f, 1f)] private float soundVolume = 1f;

        [Header("Haptic Feedback")]
        [Tooltip("Send haptic impulse when the button toggles.")]
        [SerializeField] private bool useHaptics = false;

        [Tooltip("Haptic amplitude on toggle (0–1).")]
        [SerializeField] [Range(0f, 1f)] private float hapticAmplitude = 0.5f;

        [Tooltip("Haptic duration on toggle in seconds.")]
        [SerializeField] private float hapticDuration = 0.1f;

        [Tooltip("Optional haptic pattern asset; overrides amplitude/duration when assigned.")]
        [SerializeField] private HapticPattern hapticPattern;

        [Header("State")]
        [Tooltip("When false the button ignores all input and cannot be toggled.")]
        [SerializeField] private bool active = true;

        [Tooltip("Current toggle state — true means the button is pressed down.")]
        [ReadOnly] [SerializeField] private bool isToggledOn;

        private float _coolDownTimer;
        private float _animationT;

        /// <summary>
        /// Observable that fires every time the toggle state changes.
        /// </summary>
        public IObservable<Unit> OnToggled => onToggled.AsObservable();

        /// <summary>
        /// Observable that fires when the button is toggled on.
        /// </summary>
        public IObservable<Unit> OnToggledOn => onToggledOn.AsObservable();

        /// <summary>
        /// Observable that fires when the button is toggled off.
        /// </summary>
        public IObservable<Unit> OnToggledOff => onToggledOff.AsObservable();

        /// <summary>
        /// Whether the button is currently in the pressed (on) state.
        /// </summary>
        public bool IsToggledOn => isToggledOn;

        /// <summary>
        /// Controls whether the button accepts input. When false the button cannot be toggled.
        /// </summary>
        public bool Active
        {
            get => active;
            set => active = value;
        }

        /// <summary>
        /// Gets or sets the button visual transform.
        /// </summary>
        public Transform Button
        {
            get => button;
            set => button = value;
        }

        void Awake()
        {
            if (button == null)
            {
                button = transform.GetChild(0);
            }

            _animationT = isToggledOn ? 1f : 0f;
            _coolDownTimer = coolDownTime;

            if ((toggleOnSound != null || toggleOffSound != null) && audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.spatialBlend = 1f;
                audioSource.playOnAwake = false;
            }
        }

        private void Update()
        {
            _coolDownTimer += Time.deltaTime;
            AnimateButton();
        }

        private void AnimateButton()
        {
            _animationT += (isToggledOn ? Time.deltaTime : -Time.deltaTime) * pressSpeed;
            _animationT = Mathf.Clamp01(_animationT);
            button.localPosition = Vector3.Lerp(normalPosition, pressedPosition, _animationT);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled) return;
            if (!active) return;
            if (pressColliderNameFilter != "" && !other.gameObject.name.Contains(pressColliderNameFilter)) return;
            if (_coolDownTimer < coolDownTime) return;

            _coolDownTimer = 0;
            isToggledOn = !isToggledOn;

            ActivityMonitor.Report(ActivityKind.Button, this, isToggledOn ? "toggled on" : "toggled off");
            onToggled.Invoke();

            if (isToggledOn)
                onToggledOn.Invoke();
            else
                onToggledOff.Invoke();

            PlaySound(isToggledOn ? toggleOnSound : toggleOffSound);
            if (useHaptics) SendHaptic(other);
        }

        private void PlaySound(AudioClip clip)
        {
            if (audioSource == null || clip == null) return;
            audioSource.PlayOneShotTracked(clip, soundVolume);
        }

        private void SendHaptic(Collider other)
        {
            var colliderName = other.gameObject.name.ToLowerInvariant();
            bool isLeft = colliderName.Contains("left");
            bool isRight = colliderName.Contains("right");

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

        /// <summary>
        /// Sets the toggle state without triggering events.
        /// </summary>
        /// <param name="on">Desired toggle state.</param>
        public void SetStateWithoutNotify(bool on)
        {
            isToggledOn = on;
        }

        /// <summary>
        /// Sets the toggle state and triggers the appropriate events.
        /// </summary>
        /// <param name="on">Desired toggle state.</param>
        public void SetState(bool on)
        {
            if (isToggledOn == on) return;

            isToggledOn = on;
            ActivityMonitor.Report(ActivityKind.Button, this, isToggledOn ? "toggled on" : "toggled off");
            onToggled.Invoke();

            if (isToggledOn)
                onToggledOn.Invoke();
            else
                onToggledOff.Invoke();
        }
    }
}
