#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Shababeek.Interactions.Core;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>Finds scene objects by name or path and describes what is around the player as JSON.</summary>
    public static class PlaytestTargets
    {
        private const int MaxListed = 60;

        /// <summary>
        /// Finds the best active component matching a token: a full hierarchy path, a name, or part
        /// of either. Ties go to the one nearest <paramref name="near"/>.
        /// </summary>
        public static T Find<T>(string token, Vector3 near, out string error) where T : Component
        {
            error = null;
            if (string.IsNullOrWhiteSpace(token))
            {
                error = "no target named";
                return null;
            }

            T best = null;
            int bestRank = 0;
            float bestDistance = float.MaxValue;
            var all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None);

            foreach (var candidate in all)
            {
                int rank = Rank(candidate.transform, token);
                if (rank == 0) continue;
                float distance = (candidate.transform.position - near).sqrMagnitude;
                if (rank < bestRank || (rank == bestRank && distance >= bestDistance)) continue;
                best = candidate;
                bestRank = rank;
                bestDistance = distance;
            }

            if (best == null) error = $"no active {typeof(T).Name} matches '{token}'{Suggest(all, near)}";
            return best;
        }

        /// <summary>Full hierarchy path of a transform.</summary>
        public static string PathOf(Transform transform)
        {
            if (transform == null) return string.Empty;
            var builder = new StringBuilder(transform.name);
            for (var parent = transform.parent; parent != null; parent = parent.parent)
            {
                builder.Insert(0, '/');
                builder.Insert(0, parent.name);
            }

            return builder.ToString();
        }

        /// <summary>Parses "x,y,z" into a vector.</summary>
        public static bool TryParseVector(string token, out Vector3 value)
        {
            value = Vector3.zero;
            if (string.IsNullOrEmpty(token)) return false;
            var parts = token.Split(',');
            if (parts.Length != 3) return false;
            return TryParseFloat(parts[0], out value.x) && TryParseFloat(parts[1], out value.y) && TryParseFloat(parts[2], out value.z);
        }

        /// <summary>Parses a float with a dot decimal separator.</summary>
        public static bool TryParseFloat(string token, out float value)
        {
            return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>JSON snapshot of the hands and every interactable, button and socket near the head.</summary>
        public static string Describe(PlaytestDriver driver, float radius)
        {
            Vector3 head = driver != null ? driver.HeadPosition : Vector3.zero;
            float reach = driver != null ? driver.MaxReach : 0f;
            var json = new StringBuilder(4096);
            json.Append('{');
            json.Append("\"driving\":").Append(Bool(driver != null && driver.IsDriving));
            json.Append(",\"radius\":").Append(Number(radius));
            json.Append(",\"head\":").Append(Vector(head));

            json.Append(",\"hands\":[");
            if (driver != null && driver.IsDriving)
            {
                AppendHand(json, driver, HandIdentifier.Left);
                json.Append(',');
                AppendHand(json, driver, HandIdentifier.Right);
            }

            json.Append(']');

            json.Append(",\"interactables\":[");
            AppendNearby(json, UnityEngine.Object.FindObjectsByType<InteractableBase>(FindObjectsSortMode.None), head, radius, reach,
                (builder, item) =>
                {
                    builder.Append(",\"state\":").Append(Quote(item.CurrentState.ToString()));
                    builder.Append(",\"selectionButton\":").Append(Quote(item.SelectionButton.ToString()));
                    if (item.CurrentInteractor != null)
                        builder.Append(item.IsSelected ? ",\"heldBy\":" : ",\"hoveredBy\":").Append(Quote(item.CurrentInteractor.HandIdentifier.ToString()));
                    string value = ValueOf(item);
                    if (value != null) builder.Append(",\"value\":").Append(Quote(value));
                    if (item.TryGetComponent(out Socketable socketable))
                    {
                        builder.Append(",\"socketable\":true");
                        if (socketable.IsSocketed && socketable.CurrentSocket != null)
                            builder.Append(",\"inSocket\":").Append(Quote(PathOf(socketable.CurrentSocket.transform)));
                    }
                });
            json.Append(']');

            json.Append(",\"buttons\":[");
            var buttons = new List<MonoBehaviour>();
            buttons.AddRange(UnityEngine.Object.FindObjectsByType<VRButton>(FindObjectsSortMode.None));
            buttons.AddRange(UnityEngine.Object.FindObjectsByType<VRToggleButton>(FindObjectsSortMode.None));
            buttons.AddRange(UnityEngine.Object.FindObjectsByType<Switch>(FindObjectsSortMode.None));
            AppendNearby(json, buttons.ToArray(), head, radius, reach, (builder, item) =>
            {
                switch (item)
                {
                    case VRButton button:
                        builder.Append(",\"active\":").Append(Bool(button.IsActive));
                        if (!string.IsNullOrEmpty(button.Label)) builder.Append(",\"label\":").Append(Quote(button.Label));
                        break;
                    case VRToggleButton toggle:
                        builder.Append(",\"active\":").Append(Bool(toggle.Active));
                        builder.Append(",\"on\":").Append(Bool(toggle.IsToggledOn));
                        break;
                    case Switch flick:
                        builder.Append(",\"on\":").Append(Bool(flick.IsOn));
                        builder.Append(",\"note\":\"force press only\"");
                        break;
                }
            });
            json.Append(']');

            json.Append(",\"sockets\":[");
            AppendNearby(json, UnityEngine.Object.FindObjectsByType<AbstractSocket>(FindObjectsSortMode.None), head, radius, reach,
                (builder, item) => builder.Append(",\"free\":").Append(Bool(item.CanSocket())));
            json.Append(']');

            json.Append('}');
            return json.ToString();
        }

        internal static string Quote(string text)
        {
            if (text == null) return "null";
            var builder = new StringBuilder(text.Length + 2);
            builder.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ') builder.Append(' ');
                        else builder.Append(c);
                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }

        internal static string Bool(bool value) => value ? "true" : "false";

        internal static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        internal static string Vector(Vector3 value) => $"[{Number(value.x)},{Number(value.y)},{Number(value.z)}]";

        private static int Rank(Transform transform, string token)
        {
            string name = transform.name;
            if (string.Equals(name, token, StringComparison.OrdinalIgnoreCase)) return 3;
            if (token.IndexOf('/') < 0 && name.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0)
            {
                // Cheap reject before building the path, unless an ancestor might match.
                bool ancestorMatches = false;
                for (var parent = transform.parent; parent != null && !ancestorMatches; parent = parent.parent)
                    ancestorMatches = parent.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
                return ancestorMatches ? 1 : 0;
            }

            string path = PathOf(transform);
            if (string.Equals(path, token, StringComparison.OrdinalIgnoreCase)) return 4;
            if (path.EndsWith(token, StringComparison.OrdinalIgnoreCase)) return 2;
            return path.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
        }

        private static string Suggest<T>(T[] all, Vector3 near) where T : Component
        {
            if (all.Length == 0) return "; there are none in the scene";
            var sorted = new List<T>(all);
            sorted.Sort((a, b) => (a.transform.position - near).sqrMagnitude.CompareTo((b.transform.position - near).sqrMagnitude));
            var builder = new StringBuilder("; nearest are ");
            for (int i = 0; i < sorted.Count && i < 5; i++)
            {
                if (i > 0) builder.Append(", ");
                builder.Append(sorted[i].name);
            }

            return builder.ToString();
        }

        private static void AppendHand(StringBuilder json, PlaytestDriver driver, HandIdentifier id)
        {
            var interactor = driver.GetInteractor(id);
            var provider = driver.GetProvider(id);
            json.Append("{\"hand\":").Append(Quote(id.ToString()));
            json.Append(",\"visible\":").Append(Bool(interactor != null));
            if (interactor != null)
            {
                json.Append(",\"position\":").Append(Vector(interactor.GetInteractionPoint()));
                var held = driver.GetHeld(id);
                var current = interactor.CurrentInteractable;
                if (held != null) json.Append(",\"holding\":").Append(Quote(PathOf(held.transform)));
                else if (current != null) json.Append(",\"hovering\":").Append(Quote(PathOf(current.transform)));
            }

            if (provider != null)
            {
                json.Append(",\"grip\":").Append(Bool(provider.IsDown(ScriptedButton.Grip)));
                json.Append(",\"trigger\":").Append(Bool(provider.IsDown(ScriptedButton.Trigger)));
            }

            json.Append('}');
        }

        private static void AppendNearby<T>(StringBuilder json, T[] items, Vector3 head, float radius, float reach,
            Action<StringBuilder, T> extra) where T : Component
        {
            var nearby = new List<(T item, Vector3 position, float distance)>();
            foreach (var item in items)
            {
                Vector3 position = CentreOf(item);
                float distance = Vector3.Distance(position, head);
                if (distance <= radius) nearby.Add((item, position, distance));
            }

            nearby.Sort((a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < nearby.Count && i < MaxListed; i++)
            {
                var (item, position, distance) = nearby[i];
                if (i > 0) json.Append(',');
                json.Append("{\"name\":").Append(Quote(item.name));
                json.Append(",\"path\":").Append(Quote(PathOf(item.transform)));
                json.Append(",\"type\":").Append(Quote(item.GetType().Name));
                json.Append(",\"position\":").Append(Vector(position));
                json.Append(",\"distance\":").Append(Number(distance));
                if (reach > 0f) json.Append(",\"inReach\":").Append(Bool(distance <= reach));
                extra?.Invoke(json, item);
                json.Append('}');
            }
        }

        internal static Vector3 CentreOf(Component item)
        {
            var collider = item.GetComponentInChildren<Collider>();
            return collider != null ? collider.bounds.center : item.transform.position;
        }

        private static string ValueOf(InteractableBase item)
        {
            switch (item)
            {
                case DialInteractable dial:
                    return $"step {dial.CurrentStep} of {dial.NumberOfSteps}";
                case WheelInteractable wheel:
                    return $"{Number(wheel.NormalizedValue)} (-1..1)";
                case RotaryInteractableBase rotary:
                    return $"{Number(rotary.CurrentAngle)} deg";
                case SliderInteractable slider:
                    return $"step {slider.CurrentStep} of {slider.NumberOfSteps}";
                case LinearInteractableBase linear:
                    return $"{Number(linear.CurrentNormalized)} (0..1)";
                case ToggleSwitchInteractable toggle:
                    return $"step {toggle.CurrentStep} of {toggle.NumberOfSteps}";
                case RotaryLeverBase lever:
                    return $"{Number(lever.CurrentNormalizedAngle)} (0..1)";
                case JoystickInteractable joystick:
                    return $"{Number(joystick.NormalizedRotation.x)},{Number(joystick.NormalizedRotation.y)} (-1..1)";
                default:
                    return null;
            }
        }
    }
}
#endif
