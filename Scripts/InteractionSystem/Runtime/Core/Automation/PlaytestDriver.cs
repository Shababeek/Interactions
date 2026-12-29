#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Shababeek.Interactions.Core;
using Shababeek.ReactiveVars.Rx;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>
    /// Drives a <see cref="CameraRig"/> from code: it moves the hand pivots and feeds scripted
    /// button input, so grabs, presses and socket drops run through the real interaction pipeline.
    /// Editor only. Attach with <see cref="Attach"/>, or use the <see cref="Playtest"/> facade.
    /// </summary>
    [AddComponentMenu("")]
    public sealed partial class PlaytestDriver : MonoBehaviour
    {
        [Tooltip("Hand travel speed in metres per second.")]
        [SerializeField] private float handSpeed = 0.8f;

        [Tooltip("Furthest a hand target may be from the head, in metres. Zero or less turns the reach check off.")]
        [SerializeField] private float maxReach = 0.95f;

        [Tooltip("How close the real hand must get to its scripted pose to count as arrived, in metres.")]
        [SerializeField] private float settleTolerance = 0.03f;

        [Tooltip("Seconds to wait for a hand to arrive or a state to change before the step fails.")]
        [SerializeField] private float stepTimeout = 1.5f;

        private CameraRig _rig;
        private Config _config;
        private HandSlot _left;
        private HandSlot _right;
        private GameObject _providerHost;
        private CancellationTokenSource _cts;
        private bool _driving;
        private Vector3 _headLocalPosition;
        private Quaternion _headLocalRotation;
        private readonly List<Behaviour> _disabledTracking = new();

        private sealed class HandSlot
        {
            public HandIdentifier Id;
            public Transform Pivot;
            public ScriptedHandInputProvider Provider;
            public IHandInputProvider CachedProvider;
            public Vector3 OriginalLocalPosition;
            public Quaternion OriginalLocalRotation;
            public ScriptedButton HeldWith = ScriptedButton.Grip;
        }

        #region Public state

        /// <summary>True while this driver owns the rig's hands and head.</summary>
        public bool IsDriving => _driving;

        /// <summary>The rig being driven.</summary>
        public CameraRig Rig => _rig;

        /// <summary>Hand travel speed in metres per second.</summary>
        public float HandSpeed
        {
            get => handSpeed;
            set => handSpeed = Mathf.Max(0.05f, value);
        }

        /// <summary>Reach limit from the head in metres. Zero or less turns the check off.</summary>
        public float MaxReach
        {
            get => maxReach;
            set => maxReach = value;
        }

        /// <summary>World position of the head camera.</summary>
        public Vector3 HeadPosition => Head != null ? Head.position : transform.position;

        private Transform Head => _rig != null && _rig.XRCamera != null ? _rig.XRCamera.transform : null;

        #endregion

        #region Lifecycle

        /// <summary>Adds a driver to the rig, or returns the one already there.</summary>
        public static PlaytestDriver Attach(CameraRig rig)
        {
            if (rig == null) return null;
            if (!rig.TryGetComponent(out PlaytestDriver driver))
                driver = rig.gameObject.AddComponent<PlaytestDriver>();
            driver._rig = rig;
            return driver;
        }

        /// <summary>Takes over the rig: swaps in scripted input and stops live tracking.</summary>
        public bool Begin(out string error)
        {
            error = null;
            if (_driving) return true;
            if (_rig == null) _rig = GetComponent<CameraRig>();
            if (_rig == null || _rig.Config == null)
            {
                error = "PlaytestDriver needs a CameraRig with a Config.";
                return false;
            }

            if (_rig.LeftHandPivot == null || _rig.RightHandPivot == null)
            {
                error = "The CameraRig has no hand pivots.";
                return false;
            }

            _config = _rig.Config;
            _cts = new CancellationTokenSource();
            _providerHost = new GameObject("[Playtest] Input Providers");
            _providerHost.transform.SetParent(transform, false);
            _left = CreateSlot(HandIdentifier.Left, _rig.LeftHandPivot);
            _right = CreateSlot(HandIdentifier.Right, _rig.RightHandPivot);
            DisableLiveTracking();
            DropStaleInteractions();

            if (Head != null)
            {
                _headLocalPosition = Head.localPosition;
                _headLocalRotation = Head.localRotation;
            }

            _driving = true;
            _left.Pivot.SetPositionAndRotation(RestPoint(HandIdentifier.Left), _rig.transform.rotation);
            _right.Pivot.SetPositionAndRotation(RestPoint(HandIdentifier.Right), _rig.transform.rotation);
            _rig.TeleportHands();
            return true;
        }

        /// <summary>Releases everything and hands the rig back to live input.</summary>
        public void End()
        {
            if (!_driving) return;
            _driving = false;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            RestoreSlot(_left);
            RestoreSlot(_right);
            DropStaleInteractions();

            if (Head != null) Head.SetLocalPositionAndRotation(_headLocalPosition, _headLocalRotation);

            foreach (var behaviour in _disabledTracking)
            {
                if (behaviour != null) behaviour.enabled = true;
            }

            _disabledTracking.Clear();

            if (_providerHost != null) Destroy(_providerHost);
            _providerHost = null;
            if (_rig != null) _rig.TeleportHands();
        }

        private void OnDisable() => End();

        private HandSlot CreateSlot(HandIdentifier id, Transform pivot)
        {
            var slot = new HandSlot
            {
                Id = id,
                Pivot = pivot,
                CachedProvider = _config[id],
                Provider = _providerHost.AddComponent<ScriptedHandInputProvider>(),
                OriginalLocalPosition = pivot.localPosition,
                OriginalLocalRotation = pivot.localRotation
            };
            _config.SetHandProvider(id, slot.Provider);
            return slot;
        }

        private void RestoreSlot(HandSlot slot)
        {
            if (slot == null) return;
            if (slot.Provider != null) slot.Provider.ReleaseAll();
            if (_config != null && slot.CachedProvider as UnityEngine.Object != null)
                _config.SetHandProvider(slot.Id, slot.CachedProvider);
            if (slot.Pivot != null)
                slot.Pivot.SetLocalPositionAndRotation(slot.OriginalLocalPosition, slot.OriginalLocalRotation);
        }

        private void DropStaleInteractions()
        {
            // A hover or grab made under the old provider listens to the old provider's buttons.
            DropStaleInteraction(HandIdentifier.Left);
            DropStaleInteraction(HandIdentifier.Right);
        }

        private void DropStaleInteraction(HandIdentifier id)
        {
            var interactor = GetInteractor(id);
            if (interactor != null && interactor.CurrentInteractable != null)
                interactor.Release(interactor.CurrentInteractable);
        }

        private void DisableLiveTracking()
        {
            _disabledTracking.Clear();
            var behaviours = _rig.GetComponentsInChildren<Behaviour>(true);

            // The pivot driver re-enables pose drivers when it is switched off, so it goes first.
            DisableByTypeName(behaviours, "HandTrackingPivotDriver");
            DisableByTypeName(behaviours, "TrackedPoseDriver");
        }

        private void DisableByTypeName(Behaviour[] behaviours, string typeName)
        {
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null || !behaviour.enabled) continue;
                if (behaviour.GetType().Name != typeName) continue;
                behaviour.enabled = false;
                _disabledTracking.Add(behaviour);
            }
        }

        #endregion

        #region Lookup

        /// <summary>The live hand for a side, or null when hands are hidden.</summary>
        public Hand GetHand(HandIdentifier id)
        {
            if (_rig == null) return null;
            foreach (var hand in _rig.GetComponentsInChildren<Hand>(false))
            {
                if (hand.HandIdentifier == id && hand.GetComponent<InteractorBase>() != null) return hand;
            }

            return null;
        }

        /// <summary>The enabled interactor on a hand.</summary>
        public InteractorBase GetInteractor(HandIdentifier id)
        {
            var hand = GetHand(id);
            if (hand == null) return null;
            foreach (var interactor in hand.GetComponents<InteractorBase>())
            {
                if (interactor.enabled) return interactor;
            }

            return null;
        }

        /// <summary>The scripted input provider for a hand.</summary>
        public ScriptedHandInputProvider GetProvider(HandIdentifier id) => Slot(id)?.Provider;

        /// <summary>What a hand is holding, or null.</summary>
        public InteractableBase GetHeld(HandIdentifier id)
        {
            var interactor = GetInteractor(id);
            if (interactor == null) return null;
            var current = interactor.CurrentInteractable;
            if (current == null || !current.IsSelected) return null;
            return current.CurrentInteractor == interactor || interactor.IsSecondaryHold ? current : null;
        }

        private HandSlot Slot(HandIdentifier id)
        {
            return id switch
            {
                HandIdentifier.Left => _left,
                HandIdentifier.Right => _right,
                _ => null
            };
        }

        private bool TryGetSlot(HandIdentifier id, out HandSlot slot, out InteractorBase interactor, out PlaytestResult failure)
        {
            slot = null;
            interactor = null;
            failure = default;
            if (!_driving)
            {
                failure = PlaytestResult.Fail("the playtest driver is not running");
                return false;
            }

            slot = Slot(id);
            if (slot == null)
            {
                failure = PlaytestResult.Fail($"'{id}' is not a hand");
                return false;
            }

            interactor = GetInteractor(id);
            if (interactor == null)
            {
                failure = PlaytestResult.Fail($"the {id} hand is hidden or has no enabled interactor right now");
                return false;
            }

            return true;
        }

        private Vector3 RestPoint(HandIdentifier id)
        {
            float side = id == HandIdentifier.Left ? -0.22f : 0.22f;
            return HeadPosition + _rig.transform.rotation * new Vector3(side, -0.35f, 0.3f);
        }

        private bool InReach(Vector3 point, out PlaytestResult failure)
        {
            failure = default;
            if (maxReach <= 0f) return true;
            float distance = Vector3.Distance(HeadPosition, point);
            if (distance <= maxReach) return true;
            failure = PlaytestResult.Fail($"out of reach: target is {distance:0.00} m from the head, limit is {maxReach:0.00} m");
            return false;
        }

        #endregion

        #region Timing and motion

        // A long frame (a compile, a scene load) must not turn a smooth reach into a jump.
        private static float FrameTime => Mathf.Min(Time.deltaTime, 0.05f);

        private Awaitable NextFrame() => Awaitable.NextFrameAsync(_cts.Token);

        private async Awaitable WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            float realEnd = Time.realtimeSinceStartup + seconds * 5f + 1f;
            while (Time.time < end && Time.realtimeSinceStartup < realEnd) await NextFrame();
        }

        private async Awaitable<bool> WaitUntil(Func<bool> condition, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            int frames = 0;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end && frames >= 10) return false;
                frames++;
                await NextFrame();
            }

            return true;
        }

        private async Awaitable MovePivot(HandSlot slot, Vector3 position, Quaternion rotation, float speed)
        {
            var pivot = slot.Pivot;
            Vector3 startPosition = pivot.position;
            Quaternion startRotation = pivot.rotation;
            float distance = Vector3.Distance(startPosition, position);
            float angle = Quaternion.Angle(startRotation, rotation);
            float duration = Mathf.Max(0.1f, distance / Mathf.Max(0.05f, speed), angle / 360f);
            float elapsed = 0f;
            float realEnd = Time.realtimeSinceStartup + duration * 5f + 2f;

            while (elapsed < duration && Time.realtimeSinceStartup < realEnd)
            {
                elapsed += FrameTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                pivot.SetPositionAndRotation(
                    Vector3.Lerp(startPosition, position, k),
                    Quaternion.Slerp(startRotation, rotation, k));
                await NextFrame();
            }

            pivot.SetPositionAndRotation(position, rotation);
        }

        private static Vector3 PivotFor(InteractorBase interactor, Vector3 point, Quaternion rotation)
        {
            var hand = interactor.transform;
            Vector3 local = Quaternion.Inverse(hand.rotation) * (interactor.GetInteractionPoint() - hand.position);
            return point - rotation * local;
        }

        private static float Gap(HandSlot slot, InteractorBase interactor)
        {
            return Vector3.Distance(interactor.transform.position, slot.Pivot.position);
        }

        private async Awaitable<PlaytestResult> Settle(HandSlot slot, InteractorBase interactor)
        {
            bool arrived = await WaitUntil(() => interactor == null || Gap(slot, interactor) <= settleTolerance, stepTimeout);
            if (arrived) return PlaytestResult.Pass();
            return PlaytestResult.Fail(
                $"the {slot.Id} hand stopped {Gap(slot, interactor) * 100f:0.#} cm short of where it was sent; something is blocking it");
        }

        #endregion

        #region Hands and head

        /// <summary>Moves a hand so its interaction point reaches a world position.</summary>
        public async Awaitable<PlaytestResult> MoveHand(HandIdentifier id, Vector3 point, Quaternion? rotation = null, float speed = -1f)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (!InReach(point, out failure)) return failure;
            var targetRotation = rotation ?? slot.Pivot.rotation;
            await MovePivot(slot, PivotFor(interactor, point, targetRotation), targetRotation, speed > 0f ? speed : handSpeed);
            return await Settle(slot, interactor);
        }

        /// <summary>Returns a hand to its rest pose below the head.</summary>
        public async Awaitable<PlaytestResult> RestHand(HandIdentifier id)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            await MovePivot(slot, RestPoint(id), _rig.transform.rotation, handSpeed);
            return await Settle(slot, interactor);
        }

        /// <summary>Teleports a hand to a world position, skipping travel and collisions.</summary>
        public PlaytestResult SnapHand(HandIdentifier id, Vector3 point)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            slot.Pivot.position = PivotFor(interactor, point, slot.Pivot.rotation);
            _rig.TeleportHands();
            return PlaytestResult.ForcedPass($"{id} hand teleported");
        }

        /// <summary>Turns the head to face a world position.</summary>
        public async Awaitable<PlaytestResult> LookAt(Vector3 point)
        {
            if (!_driving) return PlaytestResult.Fail("the playtest driver is not running");
            var head = Head;
            if (head == null) return PlaytestResult.Fail("the rig has no camera");
            Vector3 direction = point - head.position;
            if (direction.sqrMagnitude < 1e-6f) return PlaytestResult.Pass();

            Quaternion from = head.rotation;
            Quaternion to = Quaternion.LookRotation(direction.normalized, Vector3.up);
            float duration = Mathf.Max(0.15f, Quaternion.Angle(from, to) / 240f);
            float realEnd = Time.realtimeSinceStartup + duration * 5f + 1f;
            for (float t = 0f; t < duration && Time.realtimeSinceStartup < realEnd; t += FrameTime)
            {
                head.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
                await NextFrame();
            }

            head.rotation = to;
            return PlaytestResult.Pass();
        }

        /// <summary>Presses or releases a raw controller button.</summary>
        public PlaytestResult SetButton(HandIdentifier id, ScriptedButton button, bool down)
        {
            var slot = Slot(id);
            if (!_driving || slot == null) return PlaytestResult.Fail("the playtest driver is not running");
            slot.Provider.SetButton(button, down);
            return PlaytestResult.Pass($"{id} {button} {(down ? "down" : "up")}");
        }

        /// <summary>Sets a hand's thumbstick axis.</summary>
        public PlaytestResult SetThumbstick(HandIdentifier id, Vector2 value)
        {
            var slot = Slot(id);
            if (!_driving || slot == null) return PlaytestResult.Fail("the playtest driver is not running");
            slot.Provider.Thumbstick = Vector2.ClampMagnitude(value, 1f);
            return PlaytestResult.Pass($"{id} thumbstick {value.x:0.##},{value.y:0.##}");
        }

        #endregion

        #region Grab, release, use

        /// <summary>Reaches for an interactable, hovers it and presses its selection button.</summary>
        public async Awaitable<PlaytestResult> Grab(HandIdentifier id, InteractableBase target)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (target == null || !target.isActiveAndEnabled) return PlaytestResult.Fail("the target is missing, inactive or disabled");

            var held = GetHeld(id);
            if (held == target) return PlaytestResult.Pass($"already holding {target.name}");
            if (held != null) return PlaytestResult.Fail($"the {id} hand is already holding {held.name}");
            if (!target.CanInteract(id)) return PlaytestResult.Fail($"{target.name} does not accept the {id} hand");
            if (target.IsSelected && !target.CanAcceptSecondaryInteractor(interactor))
                return PlaytestResult.Fail($"{target.name} is already held by {DescribeHolder(target)}");

            Vector3 aim = AimPoint(target, interactor);
            if (!InReach(aim, out failure)) return failure;

            await MovePivot(slot, PivotFor(interactor, aim, slot.Pivot.rotation), slot.Pivot.rotation, handSpeed);
            bool hovering = await WaitUntil(() => interactor.CurrentInteractable == target, stepTimeout);

            if (!hovering)
            {
                foreach (var collider in target.GetComponentsInChildren<Collider>())
                {
                    if (!collider.enabled) continue;
                    Vector3 centre = collider.bounds.center;
                    await MovePivot(slot, PivotFor(interactor, centre, slot.Pivot.rotation), slot.Pivot.rotation, handSpeed);
                    hovering = await WaitUntil(() => interactor.CurrentInteractable == target, 0.4f);
                    if (hovering) break;
                }
            }

            if (!hovering)
            {
                var other = interactor.CurrentInteractable;
                float distance = Vector3.Distance(interactor.GetInteractionPoint(), AimPoint(target, interactor));
                string hoverText = other != null ? $"it is hovering {other.name} instead" : "it is hovering nothing";
                return PlaytestResult.Fail(
                    $"the {id} hand could not hover {target.name}: {hoverText}, {distance * 100f:0.#} cm away " +
                    $"(hand {Gap(slot, interactor) * 100f:0.#} cm from where it was sent)");
            }

            var button = SelectionButtonFor(target);
            slot.HeldWith = button;
            slot.Provider.SetButton(button, true);
            bool selected = await WaitUntil(() => IsHolding(interactor, target), 0.6f);
            if (!selected)
            {
                slot.Provider.SetButton(button, false);
                return PlaytestResult.Fail(
                    $"pressed {button} while hovering {target.name} but it was not selected (state {target.CurrentState})");
            }

            await WaitSeconds(0.15f);
            return PlaytestResult.Pass($"{id} hand holding {target.name} with {button}");
        }

        /// <summary>Lets go of whatever the hand holds.</summary>
        public async Awaitable<PlaytestResult> Release(HandIdentifier id)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            var held = GetHeld(id);
            slot.Provider.SetButton(ScriptedButton.Grip, false);
            slot.Provider.SetButton(ScriptedButton.Trigger, false);
            if (held == null) return PlaytestResult.Pass("nothing was held");

            bool released = await WaitUntil(() => held == null || !IsHolding(interactor, held), 0.6f);
            return released
                ? PlaytestResult.Pass($"released {(held != null ? held.name : "item")}")
                : PlaytestResult.Fail($"released the button but {held.name} is still held");
        }

        /// <summary>Presses the activation button on the held item for a duration.</summary>
        public async Awaitable<PlaytestResult> Use(HandIdentifier id, float seconds = 0.2f)
        {
            if (!TryGetSlot(id, out var slot, out _, out var failure)) return failure;
            var held = GetHeld(id);
            if (held == null) return PlaytestResult.Fail($"the {id} hand is not holding anything to use");

            var button = slot.HeldWith == ScriptedButton.Grip ? ScriptedButton.Trigger : ScriptedButton.Grip;
            bool used = false;
            slot.Provider.SetButton(button, true);
            float end = Time.time + Mathf.Max(0.05f, seconds);
            float realEnd = Time.realtimeSinceStartup + seconds * 5f + 1f;
            do
            {
                await NextFrame();
                if (held != null && held.IsUsing) used = true;
            } while (Time.time < end && Time.realtimeSinceStartup < realEnd);

            slot.Provider.SetButton(button, false);
            await NextFrame();
            if (held == null) return PlaytestResult.Pass("used; the item was consumed");
            return used
                ? PlaytestResult.Pass($"used {held.name} with {button} for {seconds:0.##} s")
                : PlaytestResult.Fail($"pressed {button} while holding {held.name} but it never reported being used");
        }

        private static bool IsHolding(InteractorBase interactor, InteractableBase target)
        {
            if (interactor == null || target == null || !target.IsSelected) return false;
            return target.CurrentInteractor == interactor ||
                   (interactor.IsSecondaryHold && interactor.CurrentInteractable == target);
        }

        private static ScriptedButton SelectionButtonFor(InteractableBase target)
        {
            return target.SelectionButton == XRButton.Trigger ? ScriptedButton.Trigger : ScriptedButton.Grip;
        }

        private static string DescribeHolder(InteractableBase target)
        {
            var holder = target.CurrentInteractor;
            return holder != null ? $"the {holder.HandIdentifier} hand" : "something else";
        }

        private static Vector3 AimPoint(InteractableBase target, InteractorBase interactor)
        {
            var collider = target.GetComponentInChildren<Collider>();
            if (collider == null) return target.transform.position;
            Vector3 point = SafeClosestPoint(collider, interactor.GetInteractionPoint());
            return point + Vector3.ClampMagnitude(collider.bounds.center - point, 0.01f);
        }

        private static Vector3 SafeClosestPoint(Collider collider, Vector3 point)
        {
            if (collider is MeshCollider { convex: false }) return collider.bounds.ClosestPoint(point);
            return collider.ClosestPoint(point);
        }

        #endregion

        #region Buttons and sockets

        /// <summary>Pokes a VRButton or VRToggleButton with a hand collider and pulls back.</summary>
        public async Awaitable<PlaytestResult> Press(HandIdentifier id, MonoBehaviour button)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (button == null || !button.isActiveAndEnabled) return PlaytestResult.Fail("the button is missing, inactive or disabled");

            bool down = false;
            bool clicked = false;
            IDisposable downSubscription = null;
            IDisposable clickSubscription = null;

            switch (button)
            {
                case VRButton vrButton:
                    if (!vrButton.IsActive) return PlaytestResult.Fail($"{button.name} is switched inactive, so it ignores presses");
                    downSubscription = vrButton.OnButtonDown.Do(_ => down = true).Subscribe();
                    clickSubscription = vrButton.OnClick.Do(_ => clicked = true).Subscribe();
                    break;
                case VRToggleButton toggle:
                    if (!toggle.Active) return PlaytestResult.Fail($"{button.name} is switched inactive, so it ignores presses");
                    downSubscription = toggle.OnToggled.Do(_ =>
                    {
                        down = true;
                        clicked = true;
                    }).Subscribe();
                    break;
                default:
                    return PlaytestResult.Fail($"{button.GetType().Name} is not a pressable button");
            }

            try
            {
                var zone = PressZone(button, out bool zoneDisabled);
                if (zone == null)
                {
                    return PlaytestResult.Fail(zoneDisabled
                        ? $"{button.name} has its press collider switched off, so the game is not accepting presses on it right now"
                        : $"{button.name} has no collider to press");
                }

                string mask = GetPrivate(button, "pressColliderNameFilter", string.Empty);
                Vector3 outward = PressOutwardDirection(button);
                if (!TryFindPressTip(interactor, mask, outward, out var tipLocal))
                    return PlaytestResult.Fail(
                        $"the {id} hand has no enabled collider whose name contains '{mask}', so it cannot press {button.name}");

                Vector3 centre = zone.bounds.center;
                if (!InReach(centre, out failure)) return failure;

                Quaternion rotation = slot.Pivot.rotation;
                Vector3 hover = centre + outward * 0.1f - rotation * tipLocal;
                Vector3 pushed = centre - outward * 0.015f - rotation * tipLocal;

                await MovePivot(slot, hover, rotation, handSpeed);
                await WaitSeconds(0.1f);

                // Something overhangs the button (a lamp, a fan head): come in from the player's
                // side instead, first at an angle and then straight along the line from the head.
                Vector3 fromHead = (HeadPosition - centre).normalized;
                Vector3[] alternatives = { (outward + fromHead).normalized, fromHead };
                for (int i = 0; i < alternatives.Length && Gap(slot, interactor) > 0.04f; i++)
                {
                    hover = centre + alternatives[i] * 0.1f - rotation * tipLocal;
                    await MovePivot(slot, hover, rotation, handSpeed);
                    await WaitSeconds(0.25f);
                }

                await MovePivot(slot, pushed, rotation, 0.25f);
                await WaitUntil(() => down, 0.4f);

                // The hand can be turned or nudged aside on the way in, so steer whichever part
                // of it is nearest onto the button instead of trusting the planned path.
                for (int attempt = 0; attempt < 10 && !down; attempt++)
                {
                    if (!TryNearestHandPoint(interactor, mask, zone.bounds.center, out var nearest)) break;
                    Vector3 correction = Vector3.ClampMagnitude(zone.bounds.center - nearest, 0.05f);
                    if (correction.magnitude < 0.003f || Gap(slot, interactor) > 0.15f) break;
                    await MovePivot(slot, slot.Pivot.position + correction, rotation, 0.25f);
                    await WaitUntil(() => down, 0.25f);
                }

                await WaitSeconds(0.1f);
                float shortBy = Gap(slot, interactor);
                await MovePivot(slot, hover, rotation, 0.4f);
                await WaitUntil(() => clicked, 0.8f);

                if (!down)
                {
                    return PlaytestResult.Fail(
                        $"the {id} hand pushed into {button.name} but no press registered " +
                        $"(hand ended {shortBy * 100f:0.#} cm short; check cooldown, hands-only and collider mask '{mask}')");
                }

                return clicked
                    ? PlaytestResult.Pass($"pressed {button.name}")
                    : PlaytestResult.Fail($"{button.name} went down but never fired its click on release");
            }
            finally
            {
                downSubscription?.Dispose();
                clickSubscription?.Dispose();
            }
        }

        /// <summary>Carries the held item to a socket, waits for the socket to notice, and lets go.</summary>
        public async Awaitable<PlaytestResult> PlaceInSocket(HandIdentifier id, AbstractSocket socket)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (socket == null || !socket.isActiveAndEnabled) return PlaytestResult.Fail("the socket is missing, inactive or disabled");

            var held = GetHeld(id);
            if (held == null) return PlaytestResult.Fail($"the {id} hand is not holding anything to place");
            if (!held.TryGetComponent(out Socketable socketable))
                return PlaytestResult.Fail($"{held.name} is not socketable");
            if (!socket.CanSocket() || !socket.CanSocket(socketable))
                return PlaytestResult.Fail($"{socket.name} refuses {held.name} (occupied, locked or the wrong category)");

            Vector3 pivot = socket.GetPivotForSocketable(socketable).position;
            if (!InReach(pivot, out failure)) return failure;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector3 delta = socket.GetPivotForSocketable(socketable).position - socketable.transform.position;
                if (delta.magnitude < 0.01f) break;
                await MovePivot(slot, slot.Pivot.position + delta, slot.Pivot.rotation, handSpeed);
                await WaitSeconds(0.15f);
            }

            bool detected = await WaitUntil(() => socketable == null || socketable.CurrentSocket == socket, stepTimeout);
            if (!detected)
            {
                float distance = Vector3.Distance(socket.GetPivotForSocketable(socketable).position, socketable.transform.position);
                var hovered = socketable.CurrentSocket;
                return PlaytestResult.Fail(
                    $"held {held.name} {distance * 100f:0.#} cm from {socket.name} but the socket was not picked up " +
                    $"(item is targeting {(hovered != null ? hovered.name : "no socket")}); still holding it");
            }

            var release = await Release(id);
            if (!release.Ok) return release;

            bool socketed = await WaitUntil(() => socketable == null || (socketable.IsSocketed && socketable.CurrentSocket == socket), stepTimeout);
            return socketed
                ? PlaytestResult.Pass($"placed {held.name} in {socket.name}")
                : PlaytestResult.Fail($"released {held.name} over {socket.name} but it did not socket");
        }

        private static Collider PressZone(MonoBehaviour button, out bool disabled)
        {
            // The button hears trigger events from colliders on its own object, so those decide.
            disabled = false;
            var own = button.GetComponents<Collider>();
            if (own.Length > 0)
            {
                Collider solid = null;
                foreach (var collider in own)
                {
                    if (!collider.enabled) continue;
                    if (collider.isTrigger) return collider;
                    solid ??= collider;
                }

                disabled = solid == null;
                return solid;
            }

            foreach (var collider in button.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && collider.isTrigger) return collider;
            }

            return null;
        }

        private static Vector3 PressOutwardDirection(MonoBehaviour button)
        {
            var cap = GetPrivate<Transform>(button, "button", null);
            if (cap == null && button.transform.childCount > 0) cap = button.transform.GetChild(0);
            var space = cap != null && cap.parent != null ? cap.parent : button.transform;
            Vector3 normal = GetPrivate(button, "normalPosition", new Vector3(0f, 0.5f, 0f));
            Vector3 pressed = GetPrivate(button, "pressedPosition", new Vector3(0f, 0.2f, 0f));
            Vector3 outward = space.TransformVector(normal - pressed);
            return outward.sqrMagnitude > 1e-10f ? outward.normalized : button.transform.up;
        }

        private static bool TryFindPressTip(InteractorBase interactor, string mask, Vector3 outward, out Vector3 tipLocal)
        {
            tipLocal = Vector3.zero;
            var hand = interactor.transform;
            bool found = false;
            float best = float.MaxValue;

            foreach (var collider in hand.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled) continue;
                if (!string.IsNullOrEmpty(mask) && !collider.gameObject.name.Contains(mask)) continue;
                Vector3 tip = SafeClosestPoint(collider, collider.bounds.center - outward);
                float along = Vector3.Dot(tip - hand.position, outward);
                if (along >= best) continue;
                best = along;
                tipLocal = Quaternion.Inverse(hand.rotation) * (tip - hand.position);
                found = true;
            }

            return found;
        }

        private static bool TryNearestHandPoint(InteractorBase interactor, string mask, Vector3 target, out Vector3 nearest)
        {
            nearest = Vector3.zero;
            bool found = false;
            float best = float.MaxValue;

            foreach (var collider in interactor.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled) continue;
                if (!string.IsNullOrEmpty(mask) && !collider.gameObject.name.Contains(mask)) continue;
                Vector3 point = SafeClosestPoint(collider, target);
                float distance = (point - target).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = point;
                found = true;
            }

            return found;
        }

        internal static T GetPrivate<T>(object target, string fieldName, T fallback)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field == null) continue;
                return field.GetValue(target) is T value ? value : fallback;
            }

            return fallback;
        }

        #endregion
    }
}
#endif
