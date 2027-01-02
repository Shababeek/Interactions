using System;
using System.Collections.Generic;
using System.IO;
using Shababeek.Interactions.Automation;
using Shababeek.Interactions.Core;
using Shababeek.Interactions.Drivers;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Editors;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Builds and configures interactables from a description, in the editor. Building again on the same
    /// object updates it. Each build is one undo step, and a build that fails leaves the scene as it was.
    /// </summary>
    public static class InteractableBuilder
    {
        private const float DefaultReturnSpeed = 5f;
        private const float DefaultButtonDepth = 0.01f;
        private const float DefaultSocketRadius = 0.1f;
        private const float ShortestArm = 0.03f;
        private const float GripAlongArm = 0.85f;

        private static readonly Dictionary<string, Type> Components = new(StringComparer.OrdinalIgnoreCase)
        {
            { "grabbable", typeof(Grabable) },
            { "item", typeof(Grabable) },
            { "twohanded", typeof(TwoHandedGrabable) },
            { "lever", typeof(LeverInteractable) },
            { "toggleswitch", typeof(ToggleSwitchInteractable) },
            { "door", typeof(DoorInteractable) },
            { "dial", typeof(DialInteractable) },
            { "wheel", typeof(WheelInteractable) },
            { "slider", typeof(SliderInteractable) },
            { "drawer", typeof(DrawerInteractable) },
            { "joystick", typeof(JoystickInteractable) },
            { "button", typeof(VRButton) },
            { "togglebutton", typeof(VRToggleButton) },
            { "switch", typeof(Switch) },
            { "socket", typeof(Socket) }
        };

        /// <summary>Every kind of interactable that can be built. An item is a grabbable that fits sockets.</summary>
        public static IEnumerable<string> Types => Components.Keys;

        /// <summary>Builds or updates one interactable.</summary>
        public static BuildResult Build(InteractableSpec spec) => Build(spec, null, null);

        /// <summary>Builds or updates one interactable on objects at hand instead of ones found by name.</summary>
        public static BuildResult Build(InteractableSpec spec, Transform target, Transform part)
        {
            var result = new BuildResult();
            if (Application.isPlaying)
            {
                result.error = "Leave play mode first. Changes made while playing are lost.";
                return result;
            }

            string kind = (spec.type ?? string.Empty).Replace("_", "").Replace(" ", "").ToLowerInvariant();
            if (!Components.TryGetValue(kind, out var componentType))
            {
                result.error = $"Unknown type '{spec.type}'. Use one of: {string.Join(", ", Types)}.";
                return result;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Build {kind}");
            try
            {
                var component = Place(spec, kind, componentType, target, part, result);
                Configure(component, spec, kind, result);
                if (!string.IsNullOrEmpty(spec.output)) ConnectOutput(component, kind, spec, result);

                EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
                result.ok = true;
                result.gameObject = component.gameObject;
                result.path = PlaytestTargets.PathOf(component.transform);
                result.type = component.GetType().Name;
                Undo.CollapseUndoOperations(group);
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                result.ok = false;
                result.error = exception.Message;
                if (!(exception is InvalidOperationException) && !(exception is ArgumentException)) Debug.LogException(exception);
            }

            return result;
        }

        #region Placing

        private static Component Place(InteractableSpec spec, string kind, Type type, Transform target, Transform part, BuildResult result)
        {
            if (!target && !string.IsNullOrEmpty(spec.target)) target = SceneLookup.Find(spec.target);
            if (!part && !string.IsNullOrEmpty(spec.part)) part = SceneLookup.Find(spec.part, target);

            if (target)
            {
                var existing = target.GetComponent(type);
                if (existing) return existing;
                if (target.TryGetComponent(out InteractableBase other))
                    throw new InvalidOperationException($"'{target.name}' is already a {other.GetType().Name}. Remove it first to make it a {type.Name}.");
            }

            if (typeof(ConstrainedInteractableBase).IsAssignableFrom(type)) return PlaceConstrained(spec, kind, type, target, part);
            switch (kind)
            {
                case "button":
                case "togglebutton": return PlaceButton(spec, type, target, part, result);
                case "switch": return PlaceSwitch(spec, target, part);
                case "socket": return PlaceSocket(spec, target, result);
                default:
                    var host = target ? target : part;
                    if (!host) host = NewShape(spec, PrimitiveType.Cube, Vector3.one * 0.1f).transform;
                    return Undo.AddComponent(host.gameObject, type);
            }
        }

        private static Component PlaceConstrained(InteractableSpec spec, string kind, Type type, Transform root, Transform part)
        {
            if (root && !part) throw new InvalidOperationException($"Say which part of '{root.name}' moves, in part.");
            if (part && part == root) throw new InvalidOperationException("The moving part cannot be the target itself. Leave target empty to wrap the part.");
            if (!root && part)
            {
                // The part was wrapped by an earlier build: update that one instead of wrapping it again. The
                // wrapper takes the part's name, so the name may now lead to either of them.
                if (part.TryGetComponent(type, out var own)) return own;
                var wrapper = part.GetComponentInParent(type, true) as ConstrainedInteractableBase;
                if (wrapper && wrapper.InteractableObject && part.parent == wrapper.InteractableObject) return wrapper;
            }

            if (part) RequireMovable(part);

            if (!root)
            {
                root = NewObject(spec, part ? spec.name ?? part.name : spec.name ?? ObjectNames.NicifyVariableName(type.Name.Replace("Interactable", ""))).transform;
                if (part)
                {
                    if (string.IsNullOrEmpty(spec.parent))
                    {
                        Undo.SetTransformParent(root, part.parent, "Wrap part");
                        root.SetSiblingIndex(part.GetSiblingIndex());
                    }

                    root.SetPositionAndRotation(part.position, part.rotation);
                    root.localScale = Vector3.one;
                }
                else part = DefaultShape(kind, root);
            }

            var component = (ConstrainedInteractableBase)Undo.AddComponent(root.gameObject, type);
            component.ValidateAndCreateHierarchy();
            // Not registered for undo: adding the component already covers the objects it creates, and registering
            // them again makes undo destroy the part that is moved into them.
            var moving = component.InteractableObject;

            // The moving object sits at the hinge and keeps the root's rotation, because the axis and the
            // hand's angle are both measured in the root's space.
            moving.position = part.TransformPoint(ToVector(spec.pivot, Vector3.zero));
            Undo.SetTransformParent(part, moving, "Move part");
            if (component is LeverInteractable || component is ToggleSwitchInteractable) MatchArm(component, part, spec);
            return component;
        }

        // The hand has to travel in proportion to this length, so a default meant for a long lever makes a short one
        // stiff and puts its end out of reach.
        private static void MatchArm(ConstrainedInteractableBase lever, Transform part, InteractableSpec spec)
        {
            var bounds = LocalBounds(part, lever.transform);
            var hinge = lever.transform.InverseTransformPoint(lever.InteractableObject.position);
            var reach = Vector3.Max(Abs(bounds.min - hinge), Abs(bounds.max - hinge));
            int axis = spec.axis == null ? new SerializedObject(lever).FindProperty("rotationAxis").intValue : (int)ToRotationAxis(ParseAxis(spec.axis));
            reach[axis] = 0f;
            float length = Mathf.Max(reach.x, reach.y, reach.z) * Mathf.Abs(lever.transform.lossyScale.x);
            Set(lever, ("projectionDistance", Mathf.Max(ShortestArm, length * GripAlongArm)));
        }

        private static Vector3 Abs(Vector3 value) => new(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));

        private static Component PlaceButton(InteractableSpec spec, Type type, Transform target, Transform cap, BuildResult result)
        {
            if (!target)
            {
                if (cap) throw new InvalidOperationException("Name the button's base in target, and its cap in part.");
                target = NewObject(spec, spec.name ?? "Button").transform;
                var body = Shape(PrimitiveType.Cube, "Base", target, new Vector3(0f, 0.005f, 0f), new Vector3(0.06f, 0.01f, 0.06f));
                cap = Shape(PrimitiveType.Cylinder, "Cap", target, new Vector3(0f, 0.018f, 0f), new Vector3(0.04f, 0.008f, 0.04f));
                Object.DestroyImmediate(body.GetComponent<Collider>());
                Object.DestroyImmediate(cap.GetComponent<Collider>());
            }

            if (!cap) throw new InvalidOperationException("Say which part of the button is its cap, in part.");
            float depth = spec.depth ?? DefaultButtonDepth;
            var component = Undo.AddComponent(target.gameObject, type);
            Set(component, ("button", cap), ("normalPosition", cap.localPosition), ("pressedPosition", cap.localPosition + Vector3.down * depth));

            if (!HasTrigger(target))
            {
                var trigger = Undo.AddComponent<BoxCollider>(target.gameObject);
                var bounds = LocalBounds(cap, target);
                trigger.isTrigger = true;
                trigger.center = bounds.center;
                trigger.size = bounds.size;
                result.notes.Add("Added a trigger collider around the cap.");
            }

            return component;
        }

        private static Component PlaceSwitch(InteractableSpec spec, Transform target, Transform body)
        {
            if (!target)
            {
                target = NewObject(spec, spec.name ?? "Switch").transform;
                body = Shape(PrimitiveType.Cube, "Body", target, new Vector3(0f, 0.01f, 0f), new Vector3(0.04f, 0.015f, 0.02f));
                Object.DestroyImmediate(body.GetComponent<Collider>());
            }

            if (!body) throw new InvalidOperationException("Say which part of the switch flips, in part.");
            var component = Undo.AddComponent<Switch>(target.gameObject);
            component.SwitchBody = body;
            if (!HasTrigger(target))
            {
                var trigger = Undo.AddComponent<BoxCollider>(target.gameObject);
                var bounds = LocalBounds(body, target);
                trigger.isTrigger = true;
                trigger.center = bounds.center;
                trigger.size = bounds.size * 1.2f;
            }

            return component;
        }

        private static Component PlaceSocket(InteractableSpec spec, Transform target, BuildResult result)
        {
            if (!target) target = NewObject(spec, spec.name ?? "Socket").transform;
            var component = Undo.AddComponent<Socket>(target.gameObject);
            if (!target.TryGetComponent(out Collider _))
            {
                // Items look for the socket on the same object as the collider they overlap.
                var trigger = Undo.AddComponent<SphereCollider>(target.gameObject);
                trigger.isTrigger = true;
                trigger.radius = spec.radius ?? DefaultSocketRadius;
                result.notes.Add($"Added a trigger sphere with a {trigger.radius:0.###} m radius.");
            }

            return component;
        }

        private static void RequireMovable(Transform part)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(part) && !PrefabUtility.IsAnyPrefabInstanceRoot(part.gameObject))
                throw new InvalidOperationException($"'{part.name}' is inside a prefab instance, so it cannot be re-parented here. Open the prefab, or unpack it, and build there.");
        }

        #endregion

        #region Configuring

        private static void Configure(Component component, InteractableSpec spec, string kind, BuildResult result)
        {
            if (component is InteractableBase)
            {
                if (spec.hands != null) Set(component, ("interactionHand", ParseHands(spec.hands)));
                if (spec.button != null) Set(component, ("selectionButton", ParseEnum<XRButton>(spec.button, "button")));
            }

            var axis = spec.axis == null ? (Vector3?)null : ParseAxis(spec.axis);
            switch (component)
            {
                case RotaryLeverBase lever:
                    if (axis.HasValue) Set(lever, ("rotationAxis", ToRotationAxis(axis.Value)));
                    if (spec.min.HasValue || spec.max.HasValue)
                        Set(lever, ("angleRange", Range(spec.min ?? lever.AngleRange.x, spec.max ?? lever.AngleRange.y)));
                    if (lever is ToggleSwitchInteractable) SetSteps(lever, spec);
                    if (lever is DoorInteractable && spec.locked.HasValue) Set(lever, ("startLocked", spec.locked.Value));
                    break;
                case RotaryInteractableBase rotary:
                    if (axis.HasValue) Set(rotary, ("rotationAxis", ToRotationAxis(axis.Value)));
                    if (rotary is WheelInteractable && spec.turns.HasValue) Set(rotary, ("maxRotations", spec.turns.Value));
                    if (rotary is DialInteractable)
                    {
                        SetSteps(rotary, spec);
                        if (spec.sweep.HasValue) Set(rotary, ("totalAngle", spec.sweep.Value));
                        if (spec.wrap.HasValue) Set(rotary, ("wrapAround", spec.wrap.Value));
                    }

                    break;
                case LinearInteractableBase linear:
                    if (axis.HasValue || spec.distance.HasValue) SetTravel(linear, axis, spec.distance);
                    if (linear is SliderInteractable) SetSteps(linear, spec);
                    break;
                case JoystickInteractable joystick:
                    if (spec.min.HasValue || spec.max.HasValue)
                    {
                        var range = Range(spec.min ?? -spec.max.Value, spec.max ?? -spec.min.Value);
                        Set(joystick, ("xRotationRange", range), ("zRotationRange", range));
                    }

                    break;
                case TwoHandedGrabable:
                case Grabable:
                    ConfigureGrabbable(component, spec, kind, result);
                    break;
                case VRButton button when spec.label != null:
                    var label = new SerializedObject(button).FindProperty("labelText").objectReferenceValue as TMPro.TMP_Text;
                    if (label == null) label = AddLabel(button);
                    Undo.RecordObject(label, "Label");
                    label.text = spec.label;
                    break;
            }

            if (spec.returns.HasValue && component is ConstrainedInteractableBase constrained)
            {
                Set(constrained, ("returnWhenDeselected", spec.returns.Value));
                var speed = new SerializedObject(constrained).FindProperty("returnSpeed").floatValue;
                if (spec.returns.Value && speed <= 0f) Set(constrained, ("returnSpeed", DefaultReturnSpeed));
            }

            if (component is InteractableBase && component.GetComponentInChildren<Collider>(true) == null) AddCollider(component, result);
        }

        private static void ConfigureGrabbable(Component component, InteractableSpec spec, string kind, BuildResult result)
        {
            var host = component.gameObject;
            if (!host.TryGetComponent(out Rigidbody body))
            {
                body = Undo.AddComponent<Rigidbody>(host);
                result.notes.Add("Added a Rigidbody.");
            }

            if (spec.kinematic.HasValue)
            {
                Undo.RecordObject(body, "Kinematic");
                body.isKinematic = spec.kinematic.Value;
            }

            if (spec.throwable.HasValue) Set(component, ("canBeThrown", spec.throwable.Value));
            if (kind == "item" && !host.TryGetComponent(out Socketable _)) Undo.AddComponent<Socketable>(host);

            foreach (var mesh in host.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mesh.convex) continue;
                Undo.RecordObject(mesh, "Convex");
                mesh.convex = true;
                result.notes.Add($"Made the mesh collider on '{mesh.name}' convex; a moving body needs that.");
            }
        }

        private static void SetSteps(Component component, InteractableSpec spec)
        {
            if (spec.steps.HasValue)
            {
                if (spec.steps.Value < 2) throw new ArgumentException("steps must be 2 or more.");
                Set(component, ("numberOfSteps", spec.steps.Value));
            }

            int count = new SerializedObject(component).FindProperty("numberOfSteps").intValue;
            if (!spec.start.HasValue) return;
            if (spec.start.Value < 0 || spec.start.Value >= count) throw new ArgumentException($"start must be from 0 to {count - 1}.");
            Set(component, ("startingStep", spec.start.Value));
        }

        private static void SetTravel(LinearInteractableBase linear, Vector3? axis, float? distance)
        {
            var serialized = new SerializedObject(linear);
            var current = serialized.FindProperty("localEnd").vector3Value - serialized.FindProperty("localStart").vector3Value;
            float length = distance ?? current.magnitude;
            if (length <= 0f) throw new ArgumentException("distance must be above 0. Use axis -x, -y or -z to go the other way.");
            var start = linear.InteractableObject.localPosition;
            Set(linear, ("localStart", start), ("localEnd", start + (axis ?? current.normalized) * length));
        }

        private static void AddCollider(Component component, BuildResult result)
        {
            var host = component is ConstrainedInteractableBase constrained ? constrained.InteractableObject : component.transform;
            if (host.GetComponentInChildren<Renderer>(true) == null)
            {
                result.notes.Add("There is no collider and no mesh to fit one to. Hands cannot touch it until it has a collider.");
                return;
            }

            var box = Undo.AddComponent<BoxCollider>(host.gameObject);
            var bounds = LocalBounds(host, host);
            box.center = bounds.center;
            box.size = bounds.size;
            result.notes.Add($"Added a box collider on '{host.name}' so hands can touch it.");
        }

        private static TMPro.TMP_Text AddLabel(VRButton button)
        {
            var cap = (Transform)new SerializedObject(button).FindProperty("button").objectReferenceValue;
            var label = new GameObject("Label");
            Undo.RegisterCreatedObjectUndo(label, "Label");
            label.transform.SetParent(button.transform, false);
            var bounds = LocalBounds(cap, button.transform);
            label.transform.localPosition = bounds.center + Vector3.up * (bounds.extents.y + 0.001f);
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            label.transform.SetParent(cap, true);
            var text = label.AddComponent<TMPro.TextMeshPro>();
            text.fontSize = 0.1f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(bounds.size.x, bounds.size.z);
            Set(button, ("labelText", text));
            return text;
        }

        #endregion

        #region Reading back

        /// <summary>The builder's name for what a component is, or null when it is not something that can be built.</summary>
        public static string KindOf(Component component)
        {
            if (component is Grabable && component.GetType() == typeof(Grabable)) return component.TryGetComponent(out Socketable _) ? "item" : "grabbable";
            foreach (var pair in Components)
                if (pair.Value == component.GetType()) return pair.Key;
            return null;
        }

        /// <summary>The settings a component has now. Building them again on the same object changes nothing.</summary>
        public static InteractableSpec Read(Component component)
        {
            string kind = KindOf(component);
            return kind == null ? null : Read(component, kind, PlaytestTargets.PathOf(component.transform));
        }

        internal static InteractableSpec Read(Component component, string kind, string path)
        {
            var spec = new InteractableSpec { type = kind, target = path };
            var fields = new SerializedObject(component);
            if (component is InteractableBase interactable)
            {
                var hands = interactable.InteractionHand;
                if (hands == InteractionHand.Left || hands == InteractionHand.Right) spec.hands = hands.ToString().ToLowerInvariant();
                spec.button = interactable.SelectionButton.ToString().ToLowerInvariant();
            }

            if (component is RotaryLeverBase || component is RotaryInteractableBase) spec.axis = "xyz"[fields.FindProperty("rotationAxis").intValue].ToString();
            if (component is ToggleSwitchInteractable || component is DialInteractable || component is SliderInteractable)
            {
                spec.steps = fields.FindProperty("numberOfSteps").intValue;
                spec.start = fields.FindProperty("startingStep").intValue;
            }

            switch (component)
            {
                case RotaryLeverBase lever:
                    (spec.min, spec.max) = (lever.AngleRange.x, lever.AngleRange.y);
                    if (lever is DoorInteractable) spec.locked = fields.FindProperty("startLocked").boolValue;
                    break;
                case WheelInteractable:
                    spec.turns = fields.FindProperty("maxRotations").floatValue;
                    break;
                case DialInteractable:
                    spec.sweep = fields.FindProperty("totalAngle").floatValue;
                    spec.wrap = fields.FindProperty("wrapAround").boolValue;
                    break;
                case LinearInteractableBase:
                    ReadTravel(fields, spec);
                    break;
                case JoystickInteractable:
                    var range = fields.FindProperty("xRotationRange").vector2Value;
                    // One range stands for both directions, so it is only given when they are the same.
                    if (range == fields.FindProperty("zRotationRange").vector2Value) (spec.min, spec.max) = (range.x, range.y);
                    break;
                case VRButton when fields.FindProperty("labelText").objectReferenceValue is TMPro.TMP_Text label:
                    spec.label = label.text;
                    break;
            }

            if (component is Grabable || component is TwoHandedGrabable)
            {
                if (component.TryGetComponent(out Rigidbody body)) spec.kinematic = body.isKinematic;
                spec.throwable = fields.FindProperty("canBeThrown").boolValue;
            }
            else if (component is ConstrainedInteractableBase) spec.returns = fields.FindProperty("returnWhenDeselected").boolValue;

            spec.output = ReadOutput(component, kind);
            return spec;
        }

        private static void ReadTravel(SerializedObject linear, InteractableSpec spec)
        {
            var travel = linear.FindProperty("localEnd").vector3Value - linear.FindProperty("localStart").vector3Value;
            foreach (string axis in new[] { "x", "y", "z", "-x", "-y", "-z" })
                if (Vector3.Dot(travel.normalized, ParseAxis(axis)) > 0.9999f) spec.axis = axis;
            // A slanted rail has no axis name, and building it with only a distance would keep its direction.
            spec.distance = Mathf.Round(travel.magnitude * 10000f) / 10000f;
        }

        private static string ReadOutput(Component component, string kind)
        {
            switch (component)
            {
                case VRButton: return TargetOf<GameEvent>(component, "onClick");
                case VRToggleButton: return TargetOf<ScriptableVariable>(component, "onToggledOn");
                case DoorInteractable: return TargetOf<ScriptableVariable>(component, "onMoved");
            }

            var (_, writerType, field) = OutputOf(component, kind);
            if (writerType == null || !component.TryGetComponent(writerType, out var writer)) return null;
            var variable = new SerializedObject(writer).FindProperty(field).objectReferenceValue;
            return variable ? variable.name : null;
        }

        private static string TargetOf<T>(Component component, string field) where T : ScriptableObject
        {
            var calls = EventOf<UnityEventBase>(component, field);
            for (int i = 0; i < calls.GetPersistentEventCount(); i++)
                if (calls.GetPersistentTarget(i) is T target) return target.name;
            return null;
        }

        #endregion

        #region Outputs

        private static void ConnectOutput(Component component, string kind, InteractableSpec spec, BuildResult result)
        {
            string container = spec.container ?? DefaultContainerPath(component.gameObject);
            if (component is VRButton button)
            {
                var gameEvent = ReactiveAssets.GetOrCreateEvent(spec.output, container, out bool createdEvent);
                if (!Calls(button, "onClick", gameEvent))
                {
                    Undo.RecordObject(button, "Connect event");
                    UnityEventTools.AddVoidPersistentListener(EventOf<UnityEvent>(button, "onClick"), gameEvent.Raise);
                    EditorUtility.SetDirty(button);
                }

                result.notes.Add(Describe(gameEvent, createdEvent));
                return;
            }

            var (variableType, writerType, field) = OutputOf(component, kind);
            var variable = ReactiveAssets.GetOrCreateVariable(spec.output, variableType, container, out bool created);
            result.notes.Add(Describe(variable, created));

            if (writerType != null)
            {
                if (!component.TryGetComponent(writerType, out var writer)) writer = Undo.AddComponent(component.gameObject, writerType);
                Set(writer, (field, variable));
                return;
            }

            if (component is VRToggleButton toggle && !Calls(toggle, "onToggledOn", variable))
            {
                var write = SetterOf<bool>(variable);
                Undo.RecordObject(toggle, "Connect variable");
                UnityEventTools.AddBoolPersistentListener(EventOf<UnityEvent>(toggle, "onToggledOn"), write, true);
                UnityEventTools.AddBoolPersistentListener(EventOf<UnityEvent>(toggle, "onToggledOff"), write, false);
                EditorUtility.SetDirty(toggle);
            }
            else if (component is DoorInteractable door && !Calls(door, "onMoved", variable))
            {
                Undo.RecordObject(door, "Connect variable");
                UnityEventTools.AddPersistentListener(EventOf<UnityEvent<float>>(door, "onMoved"), SetterOf<float>(variable));
                EditorUtility.SetDirty(door);
            }
        }

        private static (Type variable, Type writer, string field) OutputOf(Component component, string kind)
        {
            switch (component)
            {
                case LeverInteractable: return (typeof(FloatVariable), typeof(LeverVariableWriter), "normalizedOutput");
                case WheelInteractable: return (typeof(FloatVariable), typeof(WheelVariableWriter), "normalizedOutput");
                case DrawerInteractable: return (typeof(FloatVariable), typeof(DrawerVariableWriter), "positionOutput");
                case DialInteractable: return (typeof(IntVariable), typeof(DialVariableWriter), "stepVariable");
                case SliderInteractable: return (typeof(IntVariable), typeof(SliderVariableWriter), "stepVariable");
                case ToggleSwitchInteractable: return (typeof(IntVariable), typeof(ToggleSwitchVariableWriter), "stepVariable");
                case JoystickInteractable: return (typeof(Vector2Variable), typeof(JoystickVariableWriter), "vector2Output");
                case Switch: return (typeof(BoolVariable), typeof(SwitchVariableWriter), "stateVariable");
                case Socket: return (typeof(BoolVariable), typeof(SocketToBoolDriver), "isOccupiedVariable");
                case DoorInteractable: return (typeof(FloatVariable), null, null);
                case VRToggleButton: return (typeof(BoolVariable), null, null);
                case Grabable when kind == "item": return (typeof(BoolVariable), typeof(SocketableToBoolDriver), "isSocketedVariable");
                default: return (typeof(BoolVariable), typeof(InteractableToBoolDriver), "selectedVariable");
            }
        }

        private static string Describe(ScriptableObject asset, bool created)
        {
            return $"{(created ? "Created" : "Uses")} {asset.GetType().Name} '{asset.name}' in {AssetDatabase.GetAssetPath(asset)}.";
        }

        /// <summary>Variable Container used when none is named: next to the object's scene or prefab.</summary>
        public static string DefaultContainerPath(GameObject host)
        {
            var stage = PrefabStageUtility.GetPrefabStage(host);
            string path = stage != null ? stage.assetPath : host.scene.path;
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Save the scene first, or name a container, so new variables have somewhere to go.");
            return $"{Path.GetDirectoryName(path)?.Replace('\\', '/')}/{Path.GetFileNameWithoutExtension(path)} Variables.asset";
        }

        internal static UnityAction<T> SetterOf<T>(ScriptableVariable variable)
        {
            var setter = typeof(ScriptableVariable<T>).GetProperty(nameof(ScriptableVariable<T>.Value)).GetSetMethod();
            return (UnityAction<T>)Delegate.CreateDelegate(typeof(UnityAction<T>), variable, setter);
        }

        private static T EventOf<T>(Component component, string field) where T : UnityEventBase
        {
            return PlaytestDriver.GetPrivate<T>(component, field, null) ?? throw new InvalidOperationException($"{component.GetType().Name} has no event '{field}'.");
        }

        private static bool Calls(Component component, string field, Object target)
        {
            var calls = EventOf<UnityEventBase>(component, field);
            for (int i = 0; i < calls.GetPersistentEventCount(); i++)
                if (calls.GetPersistentTarget(i) == target) return true;
            return false;
        }

        #endregion

        #region Shapes

        private static GameObject NewObject(InteractableSpec spec, string name)
        {
            var created = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(created, "Create " + name);
            StageUtility.PlaceGameObjectInCurrentStage(created);
            if (!string.IsNullOrEmpty(spec.parent)) Undo.SetTransformParent(created.transform, SceneLookup.Find(spec.parent), "Parent");
            created.transform.localPosition = ToVector(spec.position, Vector3.zero);
            created.transform.localRotation = Quaternion.Euler(ToVector(spec.rotation, Vector3.zero));
            created.transform.localScale = Vector3.one;
            return created;
        }

        private static GameObject NewShape(InteractableSpec spec, PrimitiveType shape, Vector3 size)
        {
            var created = NewObject(spec, spec.name ?? "Grabbable");
            Shape(shape, "Visual", created.transform, Vector3.zero, size);
            return created;
        }

        private static Transform DefaultShape(string kind, Transform root)
        {
            switch (kind)
            {
                case "lever":
                case "toggleswitch":
                case "joystick":
                    return Shape(PrimitiveType.Capsule, "Handle", Group("Arm", root), new Vector3(0f, 0.08f, 0f), new Vector3(0.03f, 0.08f, 0.03f)).parent;
                case "dial":
                    return Shape(PrimitiveType.Cylinder, "Knob", Group("Dial", root), Vector3.zero, new Vector3(0.08f, 0.015f, 0.08f)).parent;
                case "wheel":
                    var rim = Shape(PrimitiveType.Cylinder, "Rim", Group("Wheel", root), Vector3.zero, new Vector3(0.35f, 0.015f, 0.35f));
                    rim.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    return rim.parent;
                case "door":
                    return Shape(PrimitiveType.Cube, "Panel", Group("Door", root), new Vector3(0.45f, 1f, 0f), new Vector3(0.9f, 2f, 0.05f)).parent;
                case "drawer":
                    return Shape(PrimitiveType.Cube, "Box", Group("Drawer", root), Vector3.zero, new Vector3(0.4f, 0.15f, 0.4f)).parent;
                default:
                    return Shape(PrimitiveType.Cube, "Handle", Group("Slider", root), Vector3.zero, Vector3.one * 0.04f).parent;
            }
        }

        private static Transform Group(string name, Transform parent)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private static Transform Shape(PrimitiveType shape, string name, Transform parent, Vector3 position, Vector3 size)
        {
            var created = GameObject.CreatePrimitive(shape).transform;
            created.name = name;
            created.SetParent(parent, false);
            created.localPosition = position;
            created.localScale = size;
            return created;
        }

        private static bool HasTrigger(Transform target)
        {
            foreach (var collider in target.GetComponents<Collider>())
                if (collider.isTrigger) return true;
            return false;
        }

        private static Bounds LocalBounds(Transform source, Transform space)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
            {
                var local = renderer.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = Vector3.Scale(local.extents, new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1));
                    var point = space.InverseTransformPoint(renderer.transform.TransformPoint(local.center + offset));
                    if (any) bounds.Encapsulate(point);
                    else bounds = new Bounds(point, Vector3.zero);
                    any = true;
                }
            }

            return any ? bounds : new Bounds(space.InverseTransformPoint(source.position), Vector3.one * 0.05f);
        }

        #endregion

        #region Values

        /// <summary>Sets serialized fields by name with undo. Throws when a field does not exist.</summary>
        public static void Set(Object target, params (string field, object value)[] values)
        {
            var serialized = new SerializedObject(target);
            foreach (var (field, value) in values)
            {
                var property = serialized.FindProperty(field) ?? throw new InvalidOperationException($"{target.GetType().Name} has no field '{field}'.");
                switch (value)
                {
                    case bool flag: property.boolValue = flag; break;
                    case int number: property.intValue = number; break;
                    case float number: property.floatValue = number; break;
                    case string text: property.stringValue = text; break;
                    case Vector2 vector: property.vector2Value = vector; break;
                    case Vector3 vector: property.vector3Value = vector; break;
                    case Enum choice: property.intValue = Convert.ToInt32(choice); break;
                    case null: property.objectReferenceValue = null; break;
                    case Object reference:
                        property.objectReferenceValue = reference;
                        if (property.objectReferenceValue != reference)
                            throw new InvalidOperationException($"{target.GetType().Name}.{field} does not accept a {reference.GetType().Name}.");
                        break;
                    default: throw new ArgumentException($"Cannot write a {value.GetType().Name} to {field}.");
                }
            }

            serialized.ApplyModifiedProperties();
        }

        private static InteractionHand ParseHands(string hands)
        {
            return hands.Equals("both", StringComparison.OrdinalIgnoreCase)
                ? InteractionHand.Left | InteractionHand.Right
                : ParseEnum<InteractionHand>(hands, "hands");
        }

        private static T ParseEnum<T>(string text, string what) where T : struct
        {
            if (Enum.TryParse(text, true, out T value)) return value;
            throw new ArgumentException($"{what} '{text}' is not one of: {string.Join(", ", Enum.GetNames(typeof(T)))}.");
        }

        private static Vector3 ParseAxis(string axis)
        {
            switch (axis.Trim().ToLowerInvariant())
            {
                case "x": return Vector3.right;
                case "y": return Vector3.up;
                case "z": return Vector3.forward;
                case "-x": return Vector3.left;
                case "-y": return Vector3.down;
                case "-z": return Vector3.back;
                default: throw new ArgumentException($"axis '{axis}' is not x, y, z, -x, -y or -z.");
            }
        }

        private static RotationAxis ToRotationAxis(Vector3 axis)
        {
            if (axis.x + axis.y + axis.z < 0f) throw new ArgumentException("A turning axis is x, y or z. Swap min and max to turn the other way.");
            return axis.x > 0f ? RotationAxis.Right : axis.y > 0f ? RotationAxis.Up : RotationAxis.Forward;
        }

        private static Vector2 Range(float min, float max)
        {
            if (min >= max) throw new ArgumentException($"min ({min}) must be below max ({max}).");
            if (min > 0f || max < 0f) throw new ArgumentException("The range is measured from the rest pose, so it must include 0.");
            return new Vector2(min, max);
        }

        private static Vector3 ToVector(float[] values, Vector3 fallback)
        {
            if (values == null || values.Length == 0) return fallback;
            if (values.Length != 3) throw new ArgumentException("A position, rotation or pivot needs three numbers.");
            return new Vector3(values[0], values[1], values[2]);
        }

        #endregion
    }
}
