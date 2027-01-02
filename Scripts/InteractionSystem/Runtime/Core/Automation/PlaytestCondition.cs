#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Shababeek.Diagnostics;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>
    /// A check an agent can write as text, such as <c>var Power &gt;= 0.5</c>, <c>Lever is held</c> or
    /// <c>event DoorOpened raised</c>. Used by the expect and until commands.
    /// </summary>
    public sealed class PlaytestCondition
    {
        private const float Tolerance = 0.01f;

        /// <summary>The forms a condition can take.</summary>
        public const string Help =
            "  var <name> <op> <value>            op: = != < <= > >=   'is' also means =\n" +
            "  <control> <op> <value>             lever/drawer 0..1, wheel -1..1, dial/slider/toggle step; joystick: <name>.x or <name>.y\n" +
            "  <object> is <state>                held, hovered, free, socketed, on, off, active, inactive, clicked\n" +
            "  <item> in <socket>\n" +
            "  event <name> raised [times]        since the script started\n" +
            "  step <name> is <started|completed|inactive>     sequence <name> is <same>\n" +
            "  sound <clip> played                since the script started";

        private readonly List<string> _words;
        private readonly int _sinceId;
        private readonly float _sinceTime;
        private ScriptableObject _asset;
        private Component _target;

        private PlaytestCondition(List<string> words, int sinceId, float sinceTime)
        {
            _words = words;
            _sinceId = sinceId;
            _sinceTime = sinceTime;
        }

        /// <summary>
        /// Reads a condition from words. Things that count since a moment, such as raised events, use
        /// the journal entry number and unscaled time given here.
        /// </summary>
        public static PlaytestCondition Parse(IEnumerable<string> words, int sinceId, float sinceTime)
        {
            var split = new List<string>();
            foreach (string word in words)
            {
                // "Power >=0.5" and "Power >= 0.5" mean the same.
                string op = LeadingOperator(word);
                if (op != null && word.Length > op.Length)
                {
                    split.Add(op);
                    split.Add(word.Substring(op.Length));
                }
                else split.Add(word);
            }

            return new PlaytestCondition(split, sinceId, sinceTime);
        }

        /// <summary>Checks the condition now. <paramref name="actual"/> says what was found.</summary>
        public bool Check(Vector3 near, out string actual)
        {
            if (_words.Count < 3)
            {
                actual = "incomplete condition. Forms:\n" + Help;
                return false;
            }

            switch (_words[0].ToLowerInvariant())
            {
                case "var": return CheckVariable(out actual);
                case "event": return CheckEvent(out actual);
                case "step": return CheckNode<Step>(out actual);
                case "sequence": return CheckNode<SequenceNode>(out actual);
                case "sound": return CheckSound(out actual);
                default: return CheckObject(near, out actual);
            }
        }

        private bool CheckVariable(out string actual)
        {
            if (!Resolve<ScriptableVariable>(_words[1], out var variable, out actual)) return false;
            if (_words.Count < 4)
            {
                actual = $"{variable.name} is {variable}; the condition needs an operator and a value";
                return false;
            }

            actual = $"{variable.name} is {variable}";
            string expected = _words[3];
            switch (variable)
            {
                case ScriptableVariable<bool> flag when PlaytestAssets.TryParseBool(expected, out bool on):
                    return CompareNumbers(flag.Value ? 1f : 0f, _words[2], on ? 1f : 0f, ref actual);
                case EnumVariable choice when !PlaytestTargets.TryParseFloat(expected, out _):
                    return CompareText(choice.GetEnumName(), _words[2], expected, ref actual);
                case INumericalVariable number when PlaytestTargets.TryParseFloat(expected, out float value):
                    return CompareNumbers(number.AsFloat, _words[2], value, ref actual);
                case ScriptableVariable<int> whole when PlaytestTargets.TryParseFloat(expected, out float value):
                    return CompareNumbers(whole.Value, _words[2], value, ref actual);
                case ScriptableVariable<Vector3> vector when PlaytestTargets.TryParseVector(expected, out var point):
                    return CompareNumbers(Vector3.Distance(vector.Value, point), _words[2], 0f, ref actual);
                case ScriptableVariable<Vector2> vector when PlaytestAssets.TryParseVector2(expected, out var point):
                    return CompareNumbers(Vector2.Distance(vector.Value, point), _words[2], 0f, ref actual);
                default:
                    return CompareText(variable.ToString(), _words[2], expected, ref actual);
            }
        }

        private bool CheckEvent(out string actual)
        {
            if (!Resolve<GameEvent>(_words[1], out var gameEvent, out actual)) return false;
            if (!string.Equals(_words[2], "raised", StringComparison.OrdinalIgnoreCase))
            {
                actual = $"expected 'raised' after the event name, got '{_words[2]}'";
                return false;
            }

            int wanted = _words.Count > 3 && int.TryParse(_words[3], out int times) ? times : 1;
            int count = ActivityMonitor.CountSince(_sinceId, gameEvent);
            actual = $"{gameEvent.name} was raised {count} time(s)";
            return count >= wanted;
        }

        private bool CheckNode<T>(out string actual) where T : SequenceNode
        {
            if (!Resolve<T>(_words[1], out var node, out actual)) return false;
            var status = StatusOf(node);
            actual = $"{node.name} is {status.ToString().ToLowerInvariant()}";
            if (Enum.TryParse(_words[_words.Count - 1], true, out SequenceStatus wanted)) return status == wanted;
            actual += "; expected started, completed or inactive";
            return false;
        }

        private static SequenceStatus StatusOf(SequenceNode node)
        {
            switch (node)
            {
                case Step step: return step.StepStatus;
                case Sequence sequence when sequence.Started: return SequenceStatus.Started;
                case Sequence sequence:
                    return sequence.Steps.Count > 0 && sequence.CurrentStepIndex >= sequence.Steps.Count
                        ? SequenceStatus.Completed
                        : SequenceStatus.Inactive;
                case BranchingSequence branching when branching.Started: return SequenceStatus.Started;
                case BranchingSequence branching:
                    return branching.ExecutionPath.Count > 0 ? SequenceStatus.Completed : SequenceStatus.Inactive;
                default: return SequenceStatus.Inactive;
            }
        }

        private bool CheckSound(out string actual)
        {
            AudioMonitor.Begin();
            foreach (var sound in AudioMonitor.Recent)
            {
                if (sound.StartTime < _sinceTime) continue;
                if (sound.Clip.IndexOf(_words[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                actual = $"{sound.Clip} played from {sound.EmitterPath}";
                return true;
            }

            actual = $"no sound matching '{_words[1]}' has started";
            return false;
        }

        private bool CheckObject(Vector3 near, out string actual)
        {
            string name = _words[0];
            string verb = _words[1].ToLowerInvariant();
            string expected = _words[2];

            if (verb == "in")
            {
                if (!Resolve<Socketable>(name, near, out var item, out actual)) return false;
                var socket = item.IsSocketed ? item.CurrentSocket : null;
                actual = socket == null ? $"{item.name} is not in a socket" : $"{item.name} is in {PlaytestTargets.PathOf(socket.transform)}";
                return socket != null && PlaytestTargets.Find<AbstractSocket>(expected, socket.transform.position, out _) == socket;
            }

            if (verb == "is" && !PlaytestTargets.TryParseFloat(expected, out _)) return CheckState(name, near, expected, out actual);

            string axis = null;
            if (name.EndsWith(".x", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".y", StringComparison.OrdinalIgnoreCase))
            {
                axis = name.Substring(name.Length - 1).ToLowerInvariant();
                name = name.Substring(0, name.Length - 2);
            }

            if (!Resolve<InteractableBase>(name, near, out var control, out actual)) return false;
            if (!TryNumber(control, axis, out float number))
            {
                actual = $"{control.name} ({control.GetType().Name}) has no number to compare" + (control is JoystickInteractable ? "; use .x or .y" : "");
                return false;
            }

            actual = $"{control.name} is {PlaytestTargets.Number(number)}";
            if (PlaytestTargets.TryParseFloat(expected, out float value)) return CompareNumbers(number, verb, value, ref actual);
            actual += $"; '{expected}' is not a number";
            return false;
        }

        private bool CheckState(string name, Vector3 near, string state, out string actual)
        {
            state = state.ToLowerInvariant();
            if (_target == null)
            {
                _target = PlaytestTargets.Find<InteractableBase>(name, near, out string error);
                var button = Playtest.FindButton(name, near, true, out _);
                bool namedExactly = button != null && string.Equals(button.name, name, StringComparison.OrdinalIgnoreCase);
                if (_target == null || (namedExactly && !string.Equals(_target.name, name, StringComparison.OrdinalIgnoreCase)))
                    _target = button != null ? button : _target;
                if (_target == null)
                {
                    actual = error;
                    return false;
                }
            }

            switch (_target)
            {
                case InteractableBase item:
                    bool socketed = item.TryGetComponent(out Socketable socketable) && socketable.IsSocketed;
                    actual = $"{item.name} is {(item.IsSelected ? "held" : item.CurrentState == InteractionState.Hovering ? "hovered" : "free")}{(socketed ? ", socketed" : "")}";
                    switch (state)
                    {
                        case "held": return item.IsSelected;
                        case "hovered": return item.CurrentState == InteractionState.Hovering;
                        case "free": return !item.IsSelected;
                        case "socketed": return socketed;
                    }

                    break;
                case VRButton button:
                    int clicks = Clicks(button);
                    actual = $"{button.name} is {(button.IsActive ? "active" : "inactive")}, clicked {clicks} time(s)";
                    switch (state)
                    {
                        case "active": return button.IsActive;
                        case "inactive": return !button.IsActive;
                        case "clicked": return clicks > 0;
                    }

                    break;
                case VRToggleButton toggle:
                    actual = $"{toggle.name} is {(toggle.IsToggledOn ? "on" : "off")}, {(toggle.Active ? "active" : "inactive")}";
                    switch (state)
                    {
                        case "on": return toggle.IsToggledOn;
                        case "off": return !toggle.IsToggledOn;
                        case "active": return toggle.Active;
                        case "inactive": return !toggle.Active;
                    }

                    break;
                case Switch flick:
                    actual = $"{flick.name} is {(flick.IsOn ? "on" : "off")}";
                    if (state == "on") return flick.IsOn;
                    if (state == "off") return !flick.IsOn;
                    break;
                default:
                    actual = $"{_target.name} has no states to check";
                    return false;
            }

            actual += $"; it has no state '{state}'";
            return false;
        }

        private int Clicks(VRButton button)
        {
            int clicks = 0;
            foreach (var entry in ActivityMonitor.Since(_sinceId))
                if (entry.Source == button && entry.What == "clicked") clicks++;
            return clicks;
        }

        private static bool TryNumber(InteractableBase control, string axis, out float number)
        {
            number = 0f;
            switch (control)
            {
                case JoystickInteractable joystick when axis != null:
                    number = axis == "x" ? joystick.NormalizedRotation.x : joystick.NormalizedRotation.y;
                    return true;
                case DialInteractable dial:
                    number = dial.CurrentStep;
                    return true;
                case SliderInteractable slider:
                    number = slider.CurrentStep;
                    return true;
                case ToggleSwitchInteractable toggle:
                    number = toggle.CurrentStep;
                    return true;
                case WheelInteractable wheel:
                    number = wheel.NormalizedValue;
                    return true;
                case RotaryInteractableBase rotary:
                    number = rotary.CurrentAngle;
                    return true;
                case LinearInteractableBase linear:
                    number = linear.CurrentNormalized;
                    return true;
                case RotaryLeverBase lever:
                    number = lever.CurrentNormalizedAngle;
                    return true;
                default:
                    return false;
            }
        }

        private bool Resolve<T>(string name, out T asset, out string error) where T : ScriptableObject
        {
            error = null;
            if (_asset == null) _asset = PlaytestAssets.Find<T>(name, out error);
            asset = _asset as T;
            return asset != null;
        }

        private bool Resolve<T>(string name, Vector3 near, out T target, out string error) where T : Component
        {
            error = null;
            if (_target == null) _target = PlaytestTargets.Find<T>(name, near, out error);
            target = _target as T;
            return target != null;
        }

        private static bool CompareNumbers(float actual, string op, float expected, ref string message)
        {
            switch (op.ToLowerInvariant())
            {
                case "=":
                case "==":
                case "is": return Mathf.Abs(actual - expected) <= Tolerance;
                case "!=": return Mathf.Abs(actual - expected) > Tolerance;
                case "<": return actual < expected;
                case "<=": return actual <= expected + Tolerance;
                case ">": return actual > expected;
                case ">=": return actual >= expected - Tolerance;
                default:
                    message += $"; unknown operator '{op}'";
                    return false;
            }
        }

        private static bool CompareText(string actual, string op, string expected, ref string message)
        {
            bool same = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            switch (op.ToLowerInvariant())
            {
                case "=":
                case "==":
                case "is": return same;
                case "!=": return !same;
                default:
                    message += $"; text can only be compared with = or !=, not '{op}'";
                    return false;
            }
        }

        private static string LeadingOperator(string word)
        {
            foreach (string op in new[] { "==", "!=", "<=", ">=", "=", "<", ">" })
                if (word.StartsWith(op, StringComparison.Ordinal)) return op;
            return null;
        }
    }
}
#endif
