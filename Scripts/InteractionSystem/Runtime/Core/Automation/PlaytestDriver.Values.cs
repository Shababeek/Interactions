#if UNITY_EDITOR
using System;
using System.Text;
using Shababeek.Interactions.Core;
using UnityEngine;
using UnityEngine.Events;

namespace Shababeek.Interactions.Automation
{
    public sealed partial class PlaytestDriver
    {
        private sealed class ControlAdapter
        {
            public Func<float[]> Read;
            public float[] Target;
            public float[] Tolerance;
            public bool Orbit;
            public Func<Vector3> OrbitCentre;
            public Func<Vector3> OrbitAxis;
            public float WrapPeriod;
            public Func<string> VerifyAfterRelease;
            public Func<string> Describe;
        }

        #region Constrained controls

        /// <summary>
        /// Grabs a lever, dial, slider, drawer, wheel or joystick and moves the hand until the
        /// control reads the requested value. Values are normalized unless they are steps.
        /// </summary>
        public async Awaitable<PlaytestResult> SetValue(HandIdentifier id, InteractableBase control, float[] values,
            bool valuesAreSteps = false, bool keepHolding = false)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (control == null) return PlaytestResult.Fail("the control is missing");
            if (!TryBuildAdapter(control, values, valuesAreSteps, out var adapter, out var error))
                return PlaytestResult.Fail(error);

            if (!IsHolding(interactor, control))
            {
                var grab = await Grab(id, control);
                if (!grab.Ok) return grab;
            }

            await WaitSeconds(0.1f);
            bool solved = adapter.Orbit ? await SolveOrbit(slot, adapter) : await SolveByProbing(slot, adapter);
            string reading = Format(adapter.Read());
            string target = adapter.Describe != null ? adapter.Describe() : Format(adapter.Target);

            if (!solved)
            {
                if (!keepHolding) await Release(id);
                return PlaytestResult.Fail(
                    $"could not bring {control.name} to {target}; it stalled at {reading}. " +
                    "It may be locked, clamped, or beyond the hand's travel");
            }

            // The value was reached, but a seated player has to be able to get a hand there too.
            if (!InReach(interactor.GetInteractionPoint(), out var reachFailure))
            {
                if (!keepHolding) await Release(id);
                return PlaytestResult.Fail($"{control.name} reached {target}, but only with the hand {reachFailure.Message}");
            }

            if (keepHolding) return PlaytestResult.Pass($"{control.name} at {target}, still holding");

            var release = await Release(id);
            if (!release.Ok) return release;

            if (adapter.VerifyAfterRelease != null)
            {
                await WaitSeconds(0.6f);
                string problem = adapter.VerifyAfterRelease();
                if (problem != null) return PlaytestResult.Fail($"{control.name}: {problem}");
            }

            return PlaytestResult.Pass($"{control.name} set to {target}");
        }

        private static bool TryBuildAdapter(InteractableBase control, float[] values, bool steps,
            out ControlAdapter adapter, out string error)
        {
            adapter = null;
            error = null;
            if (values == null || values.Length == 0)
            {
                error = "no value given";
                return false;
            }

            float value = values[0];
            switch (control)
            {
                case DialInteractable dial:
                {
                    int count = Mathf.Max(1, dial.NumberOfSteps);
                    int step = Mathf.Clamp(steps ? Mathf.RoundToInt(value) : Mathf.RoundToInt(Mathf.Clamp01(value) * (count - 1)), 0, count - 1);
                    adapter = new ControlAdapter
                    {
                        Orbit = true,
                        Read = () => new[] { dial.CurrentAngle },
                        Target = new[] { dial.AngleForStep(step) },
                        Tolerance = new[] { Mathf.Max(1f, Mathf.Abs(dial.AnglePerStep) * 0.3f) },
                        OrbitCentre = () => OrbitTransform(dial).position,
                        OrbitAxis = dial.GetSignedWorldAxis,
                        WrapPeriod = GetPrivate(dial, "wrapAround", false) ? Mathf.Abs(dial.MaxAngle - dial.MinAngle) : 0f,
                        Describe = () => $"step {step}",
                        VerifyAfterRelease = () => dial.CurrentStep == step ? null : $"settled on step {dial.CurrentStep}, wanted {step}"
                    };
                    return true;
                }
                case WheelInteractable wheel:
                    adapter = new ControlAdapter
                    {
                        Orbit = true,
                        Read = () => new[] { wheel.CurrentAngle },
                        Target = new[] { Mathf.Clamp(value, -1f, 1f) * wheel.MaxRotations * 360f },
                        Tolerance = new[] { 4f },
                        OrbitCentre = () => OrbitTransform(wheel).position,
                        OrbitAxis = wheel.GetSignedWorldAxis
                    };
                    return true;
                case RotaryInteractableBase rotary:
                    adapter = new ControlAdapter
                    {
                        Orbit = true,
                        Read = () => new[] { rotary.CurrentAngle },
                        Target = new[] { value },
                        Tolerance = new[] { 3f },
                        OrbitCentre = () => OrbitTransform(rotary).position,
                        OrbitAxis = rotary.GetSignedWorldAxis
                    };
                    return true;
                case SliderInteractable slider:
                {
                    int count = Mathf.Max(1, slider.NumberOfSteps);
                    int step = Mathf.Clamp(steps ? Mathf.RoundToInt(value) : slider.NormalizedToStep(value), 0, count - 1);
                    adapter = new ControlAdapter
                    {
                        Read = () => new[] { slider.CurrentNormalized },
                        Target = new[] { count > 1 ? (float)step / (count - 1) : 0f },
                        Tolerance = new[] { count > 1 ? 0.3f / (count - 1) : 0.05f },
                        Describe = () => $"step {step}",
                        VerifyAfterRelease = () => slider.CurrentStep == step ? null : $"settled on step {slider.CurrentStep}, wanted {step}"
                    };
                    return true;
                }
                case LinearInteractableBase linear:
                    adapter = new ControlAdapter
                    {
                        Read = () => new[] { linear.CurrentNormalized },
                        Target = new[] { Mathf.Clamp01(value) },
                        Tolerance = new[] { 0.03f }
                    };
                    return true;
                case ToggleSwitchInteractable toggle:
                {
                    int count = Mathf.Max(1, toggle.NumberOfSteps);
                    int step = Mathf.Clamp(steps ? Mathf.RoundToInt(value) : Mathf.RoundToInt(Mathf.Clamp01(value) * (count - 1)), 0, count - 1);
                    adapter = new ControlAdapter
                    {
                        Read = () => new[] { toggle.CurrentNormalizedAngle },
                        Target = new[] { count > 1 ? (float)step / (count - 1) : 0f },
                        Tolerance = new[] { count > 1 ? 0.3f / (count - 1) : 0.05f },
                        Describe = () => $"step {step}",
                        VerifyAfterRelease = () => toggle.CurrentStep == step ? null : $"settled on step {toggle.CurrentStep}, wanted {step}"
                    };
                    return true;
                }
                case RotaryLeverBase lever:
                    adapter = new ControlAdapter
                    {
                        Read = () => new[] { lever.CurrentNormalizedAngle },
                        Target = new[] { Mathf.Clamp01(value) },
                        Tolerance = new[] { 0.04f }
                    };
                    return true;
                case JoystickInteractable joystick:
                    if (values.Length < 2)
                    {
                        error = "a joystick needs two values (x and y, each -1 to 1)";
                        return false;
                    }

                    adapter = new ControlAdapter
                    {
                        Read = () => new[] { joystick.NormalizedRotation.x, joystick.NormalizedRotation.y },
                        Target = new[] { Mathf.Clamp(values[0], -1f, 1f), Mathf.Clamp(values[1], -1f, 1f) },
                        Tolerance = new[] { 0.1f, 0.1f }
                    };
                    return true;
                default:
                    error = $"{control.GetType().Name} has no value the driver knows how to set";
                    return false;
            }
        }

        private static Transform OrbitTransform(ConstrainedInteractableBase control)
        {
            return control.InteractableObject != null ? control.InteractableObject : control.transform;
        }

        private async Awaitable<bool> SolveOrbit(HandSlot slot, ControlAdapter adapter)
        {
            Vector3 centre = adapter.OrbitCentre();
            Vector3 axis = adapter.OrbitAxis().normalized;
            Vector3 radial = Vector3.ProjectOnPlane(slot.Pivot.position - centre, axis);

            // A hand sitting on the axis has no angle to speak of; step out to a usable radius.
            if (radial.magnitude < 0.05f)
            {
                Vector3 direction = radial.sqrMagnitude > 1e-6f
                    ? radial.normalized
                    : Vector3.ProjectOnPlane(HeadPosition - centre, axis).normalized;
                if (direction.sqrMagnitude < 0.5f) direction = Vector3.Cross(axis, Vector3.up).normalized;
                if (direction.sqrMagnitude < 0.5f) direction = Vector3.Cross(axis, Vector3.right).normalized;
                await MovePivot(slot, slot.Pivot.position + direction * (0.06f - radial.magnitude), slot.Pivot.rotation, handSpeed * 0.5f);
                await WaitSeconds(0.15f);
            }

            float Error()
            {
                float e = adapter.Target[0] - adapter.Read()[0];
                if (adapter.WrapPeriod > 0f) e = Mathf.Repeat(e + adapter.WrapPeriod * 0.5f, adapter.WrapPeriod) - adapter.WrapPeriod * 0.5f;
                return e;
            }

            float tolerance = adapter.Tolerance[0];
            float sign = 1f;
            bool flipped = false;
            float timeout = 4f + Mathf.Abs(Error()) / 60f;
            float elapsed = 0f;
            float checkAt = 0.5f;
            float checkError = Mathf.Abs(Error());
            float realEnd = Time.realtimeSinceStartup + timeout * 3f + 2f;
            int stableFrames = 0;

            while (elapsed < timeout && Time.realtimeSinceStartup < realEnd)
            {
                float error = Error();
                if (Mathf.Abs(error) <= tolerance)
                {
                    if (++stableFrames >= 6) return true;
                }
                else
                {
                    stableFrames = 0;
                    float degrees = sign * Mathf.Clamp(error * 5f, -150f, 150f) * FrameTime;
                    centre = adapter.OrbitCentre();
                    axis = adapter.OrbitAxis().normalized;
                    var turn = Quaternion.AngleAxis(degrees, axis);
                    slot.Pivot.SetPositionAndRotation(centre + turn * (slot.Pivot.position - centre), turn * slot.Pivot.rotation);
                }

                elapsed += Time.deltaTime;
                if (elapsed >= checkAt)
                {
                    // Turning the wrong way makes the error grow; reverse once.
                    if (!flipped && Mathf.Abs(error) > checkError + tolerance)
                    {
                        sign = -sign;
                        flipped = true;
                    }

                    checkError = Mathf.Abs(error);
                    checkAt = elapsed + 0.5f;
                }

                await NextFrame();
            }

            return Mathf.Abs(Error()) <= tolerance;
        }

        private async Awaitable<bool> SolveByProbing(HandSlot slot, ControlAdapter adapter)
        {
            float[,] jacobian = null;
            int reprobes = 0;
            int stalls = 0;

            for (int iteration = 0; iteration < 30; iteration++)
            {
                float[] error = ErrorOf(adapter);
                if (Score(error, adapter.Tolerance) <= 1f) return true;

                if (jacobian == null)
                {
                    jacobian = await Probe(slot, adapter);
                    if (jacobian == null) return false;
                    error = ErrorOf(adapter);
                }

                Vector3 step = Vector3.ClampMagnitude(SolveStep(jacobian, error) * 0.85f, 0.08f);
                if (step.sqrMagnitude < 1e-8f)
                {
                    jacobian = null;
                    if (++reprobes > 3) return false;
                    continue;
                }

                float before = Score(error, adapter.Tolerance);
                await MovePivot(slot, slot.Pivot.position + step, slot.Pivot.rotation, handSpeed * 0.6f);
                await WaitSeconds(0.12f);
                float after = Score(ErrorOf(adapter), adapter.Tolerance);

                if (after > before * 0.85f)
                {
                    if (++stalls < 2) continue;
                    stalls = 0;
                    jacobian = null;
                    if (++reprobes > 3) return after <= 1f;
                }
                else
                {
                    stalls = 0;
                }
            }

            return Score(ErrorOf(adapter), adapter.Tolerance) <= 1f;
        }

        private async Awaitable<float[,]> Probe(HandSlot slot, ControlAdapter adapter)
        {
            // A hand resting past the end of a track reads a clamped value, so a small nudge shows
            // nothing. Widen the nudge before deciding the control does not respond.
            foreach (float distance in new[] { 0.03f, 0.08f, 0.16f })
            {
                var jacobian = await ProbeAt(slot, adapter, distance);
                if (jacobian != null) return jacobian;
            }

            return null;
        }

        private async Awaitable<float[,]> ProbeAt(HandSlot slot, ControlAdapter adapter, float distance)
        {
            int count = adapter.Target.Length;
            var jacobian = new float[count, 3];
            Vector3 origin = slot.Pivot.position;
            Quaternion rotation = slot.Pivot.rotation;
            float[] centre = adapter.Read();
            bool responsive = false;

            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 direction = Vector3.zero;
                direction[axis] = 1f;

                await MovePivot(slot, origin + direction * distance, rotation, handSpeed * 0.6f);
                await WaitSeconds(0.12f);
                float[] plus = adapter.Read();

                await MovePivot(slot, origin - direction * distance, rotation, handSpeed * 0.6f);
                await WaitSeconds(0.12f);
                float[] minus = adapter.Read();

                for (int i = 0; i < count; i++)
                {
                    // One side can be clamped; trust whichever side actually moved the value.
                    float forward = (plus[i] - centre[i]) / distance;
                    float backward = (centre[i] - minus[i]) / distance;
                    jacobian[i, axis] = Mathf.Abs(forward) >= Mathf.Abs(backward) ? forward : backward;
                    if (Mathf.Abs(plus[i] - minus[i]) > adapter.Tolerance[i] * 0.05f) responsive = true;
                }
            }

            await MovePivot(slot, origin, rotation, handSpeed * 0.6f);
            await WaitSeconds(0.12f);
            return responsive ? jacobian : null;
        }

        private static Vector3 SolveStep(float[,] jacobian, float[] error)
        {
            int count = error.Length;
            if (count == 1) return RowStep(jacobian, 0, error[0]);

            Vector3 a = Row(jacobian, 0);
            Vector3 b = Row(jacobian, 1);
            float aa = Vector3.Dot(a, a);
            float ab = Vector3.Dot(a, b);
            float bb = Vector3.Dot(b, b);
            float determinant = aa * bb - ab * ab;
            if (Mathf.Abs(determinant) < 1e-6f) return RowStep(jacobian, 0, error[0]) + RowStep(jacobian, 1, error[1]);

            float x = (bb * error[0] - ab * error[1]) / determinant;
            float y = (aa * error[1] - ab * error[0]) / determinant;
            return a * x + b * y;
        }

        private static Vector3 Row(float[,] jacobian, int row)
        {
            return new Vector3(jacobian[row, 0], jacobian[row, 1], jacobian[row, 2]);
        }

        private static Vector3 RowStep(float[,] jacobian, int row, float error)
        {
            Vector3 gradient = Row(jacobian, row);
            float magnitude = gradient.sqrMagnitude;
            return magnitude < 1e-8f ? Vector3.zero : gradient * (error / magnitude);
        }

        private static float[] ErrorOf(ControlAdapter adapter)
        {
            float[] reading = adapter.Read();
            var error = new float[reading.Length];
            for (int i = 0; i < reading.Length; i++) error[i] = adapter.Target[i] - reading[i];
            return error;
        }

        private static float Score(float[] error, float[] tolerance)
        {
            float worst = 0f;
            for (int i = 0; i < error.Length; i++) worst = Mathf.Max(worst, Mathf.Abs(error[i]) / tolerance[i]);
            return worst;
        }

        private static string Format(float[] values)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) builder.Append(", ");
                builder.Append(values[i].ToString("0.###"));
            }

            return builder.ToString();
        }

        #endregion

        #region Forced actions

        /// <summary>Teleports the hand onto an interactable and selects it without the reach or hover checks.</summary>
        public async Awaitable<PlaytestResult> ForceGrab(HandIdentifier id, InteractableBase target)
        {
            if (!TryGetSlot(id, out var slot, out var interactor, out var failure)) return failure;
            if (target == null || !target.isActiveAndEnabled) return PlaytestResult.Fail("the target is missing, inactive or disabled");
            if (GetHeld(id) != null) await Release(id);

            SnapHand(id, AimPoint(target, interactor));
            await WaitUntil(() => interactor.CurrentInteractable == target, 0.3f);
            if (interactor.CurrentInteractable != target)
            {
                if (interactor.CurrentInteractable != null) interactor.Release(interactor.CurrentInteractable);
                interactor.CurrentInteractable = target;
            }

            var button = SelectionButtonFor(target);
            slot.HeldWith = button;
            slot.Provider.SetButton(button, true);
            await NextFrame();
            if (!IsHolding(interactor, target)) interactor.Select();
            await NextFrame();

            return IsHolding(interactor, target)
                ? PlaytestResult.ForcedPass($"{id} hand force-grabbed {target.name}")
                : PlaytestResult.Fail($"{target.name} refused selection even when forced (state {target.CurrentState})");
        }

        /// <summary>Fires a button's events directly, with no hand involved.</summary>
        public PlaytestResult ForcePress(MonoBehaviour button)
        {
            switch (button)
            {
                case VRButton vrButton:
                    GetPrivate<UnityEvent>(vrButton, "onButtonDown", null)?.Invoke();
                    GetPrivate<UnityEvent>(vrButton, "onButtonUp", null)?.Invoke();
                    GetPrivate<UnityEvent>(vrButton, "onClick", null)?.Invoke();
                    return PlaytestResult.ForcedPass($"fired click events on {button.name}");
                case VRToggleButton toggle:
                    toggle.SetState(!toggle.IsToggledOn);
                    return PlaytestResult.ForcedPass($"{button.name} toggled {(toggle.IsToggledOn ? "on" : "off")}");
                case Switch flick:
                    flick.Toggle();
                    return PlaytestResult.ForcedPass($"{button.name} switched {(flick.IsOn ? "on" : "off")}");
                default:
                    return PlaytestResult.Fail("that is not a VRButton, VRToggleButton or Switch");
            }
        }

        /// <summary>Writes a control's value through its own setter, with no hand involved.</summary>
        public PlaytestResult ForceSet(InteractableBase control, float[] values, bool valuesAreSteps = false)
        {
            if (control == null || values == null || values.Length == 0) return PlaytestResult.Fail("control or value missing");
            float value = values[0];
            switch (control)
            {
                case DialInteractable dial:
                    if (valuesAreSteps) dial.SetStep(Mathf.RoundToInt(value));
                    else dial.SetNormalized(value);
                    return PlaytestResult.ForcedPass($"{control.name} forced to step {dial.CurrentStep}");
                case WheelInteractable wheel:
                    wheel.SetNormalized(value);
                    return PlaytestResult.ForcedPass($"{control.name} forced to {wheel.NormalizedValue:0.###}");
                case SliderInteractable slider:
                    if (valuesAreSteps) slider.SetStep(Mathf.RoundToInt(value));
                    else slider.SetNormalized(value);
                    return PlaytestResult.ForcedPass($"{control.name} forced to step {slider.CurrentStep}");
                case ToggleSwitchInteractable toggle:
                    if (valuesAreSteps) toggle.SetStep(Mathf.RoundToInt(value));
                    else toggle.SetNormalizedStep(value);
                    return PlaytestResult.ForcedPass($"{control.name} forced to step {toggle.CurrentStep}");
                case RotaryLeverBase lever:
                    lever.SetNormalizedAngle(value);
                    return PlaytestResult.ForcedPass($"{control.name} forced to {lever.CurrentNormalizedAngle:0.###}");
                case JoystickInteractable joystick:
                    if (values.Length < 2) return PlaytestResult.Fail("a joystick needs two values");
                    joystick.SetNormalizedRotation(values[0], values[1]);
                    return PlaytestResult.ForcedPass($"{control.name} forced to {values[0]:0.##}, {values[1]:0.##}");
                default:
                    return PlaytestResult.Fail($"{control.GetType().Name} has no setter the driver can force");
            }
        }

        /// <summary>Inserts a socketable into a socket directly.</summary>
        public async Awaitable<PlaytestResult> ForceSocket(Socketable socketable, AbstractSocket socket)
        {
            if (socketable == null || socket == null) return PlaytestResult.Fail("socketable or socket missing");
            if (socketable.TryGetComponent(out InteractableBase interactable) && interactable.IsSelected)
            {
                var holder = interactable.CurrentInteractor;
                if (holder != null) await Release(holder.HandIdentifier);
            }

            return socketable.Insert(socket)
                ? PlaytestResult.ForcedPass($"{socketable.name} forced into {socket.name}")
                : PlaytestResult.Fail($"{socket.name} refused {socketable.name} even when forced");
        }

        #endregion
    }
}
#endif
