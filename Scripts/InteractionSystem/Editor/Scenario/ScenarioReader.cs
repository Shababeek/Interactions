using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Editors;
using Shababeek.Sequencing;
using Shababeek.Sequencing.Editors;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Reads a sequence and what the scene does with it back into a scenario.</summary>
    internal static class ScenarioReader
    {
        private static readonly string[] Comparisons = { "=", "!=", ">", "<", ">=", "<=" };
        private const float DefaultVolume = 0.5f;

        /// <summary>Reads a sequence and the parts of a scene that belong to it. Notes say what has no place in a file.</summary>
        public static Scenario Read(SequenceNode sequence, ScenarioScene scene, List<string> notes)
        {
            var scenario = new Scenario { name = sequence.name, branching = sequence is BranchingSequence };
            var serialized = new SerializedObject(sequence);
            float volume = serialized.FindProperty("volume").floatValue;
            float pitch = serialized.FindProperty("pitch").floatValue;
            if (!Mathf.Approximately(volume, DefaultVolume)) scenario.volume = volume;
            if (!Mathf.Approximately(pitch, 1f)) scenario.pitch = pitch;
            ReadBehaviour(scenario, scene.Runner, notes);

            var steps = StepsOf(sequence);
            var used = new HashSet<Object>();
            foreach (var step in steps)
            {
                if (!step) continue;
                string name = StepNames.Short(step);
                if (scenario.steps.Any(other => other.name == name)) throw new InvalidOperationException($"'{sequence.name}' has two steps named '{name}'. Rename one, because a file tells steps apart by name.");
                scenario.steps.Add(ReadStep(step, name, scene, used, notes));
            }

            if (sequence is BranchingSequence branching)
            {
                scenario.watch = branching.ReactiveConditionMonitoring;
                if (branching.EntryStep && steps.Count > 0 && branching.EntryStep != steps[0]) scenario.entry = StepNames.Short(branching.EntryStep);
                ReadLinks(scenario, serialized, used);
            }

            foreach (var asset in used.OrderBy(asset => asset.name, StringComparer.Ordinal)) Declare(scenario, asset);
            return scenario;
        }

        /// <summary>The steps of either kind of sequence, in order.</summary>
        public static List<Step> StepsOf(SequenceNode sequence)
        {
            return (sequence is BranchingSequence branching ? branching.AllSteps : ((Sequence)sequence).Steps) ?? new List<Step>();
        }

        private static void Declare(Scenario scenario, Object asset)
        {
            if (asset is ScriptableVariable variable)
            {
                string type = ReactiveAssets.TypeNames.FirstOrDefault(name => ReactiveAssets.TypeOf(name) == variable.GetType());
                if (type != null) scenario.variables.Add(new ScenarioVariable { type = type, name = variable.name, value = ScenarioNames.ValueOf(variable) });
            }
            else if (asset.GetType() == typeof(GameEvent)) scenario.events.Add(asset.name);
        }

        private static void ReadBehaviour(Scenario scenario, MonoBehaviour runner, List<string> notes)
        {
            if (!runner) return;
            var serialized = new SerializedObject(runner);
            scenario.autostart = serialized.FindProperty("startOnAwake").boolValue;
            float delay = serialized.FindProperty("delay").floatValue;
            if (delay > 0f) scenario.delay = delay;
            foreach (string field in new[] { "onSequenceStarted", "onSequenceCompleted" })
                if (CallsOf(serialized.FindProperty(field)).arraySize > 0) notes.Add($"{runner.name}: {ObjectNames.NicifyVariableName(field)} has calls");
        }

        #region Steps

        private static ScenarioStep ReadStep(Step step, string name, ScenarioScene scene, HashSet<Object> used, List<string> notes)
        {
            var read = new ScenarioStep { name = name };
            var serialized = new SerializedObject(step);
            var clip = serialized.FindProperty("audioClip").objectReferenceValue;
            if (clip)
            {
                read.audio = ScenarioNames.NameOf(clip);
                read.audioDelay = serialized.FindProperty("audioDelay").floatValue;
                read.waitAudio = serialized.FindProperty("audioOnly").boolValue;
            }

            read.early = serialized.FindProperty("canBeFinishedBeforeStarted").boolValue;
            if (serialized.FindProperty("overridePitch").boolValue) notes.Add($"{name}: has its own pitch");
            foreach (string field in new[] { "onStarted", "onCompleted" })
                if (CallsOf(serialized.FindProperty(field)).arraySize > 0) notes.Add($"{name}: the step asset's {ObjectNames.NicifyVariableName(field)} has calls");

            foreach (var action in scene.ActionsOf(step)) read.waits.Add(ReadWait(action, used, notes));
            foreach (var (_, entry) in scene.ListenersOf(step)) ReadEffects(entry, read.effects, used, $"{name}", notes);
            return read;
        }

        private static ScenarioWait ReadWait(AbstractSequenceAction action, HashSet<Object> used, List<string> notes)
        {
            var wait = new ScenarioWait { action = action.GetType().Name };
            using var defaults = new ScenarioScratch();
            var fresh = new SerializedObject(defaults.Root.AddComponent(action.GetType()));
            var serialized = new SerializedObject(action);
            if (action is ConditionAction)
            {
                wait.check = ReadCheck(serialized.FindProperty("condition"), used);
                if (wait.check != null) return wait;
            }

            foreach (var property in FieldsOf(serialized))
            {
                if (ScenarioNames.HasTextForm(property))
                {
                    var type = ScenarioNames.FieldOf(action.GetType(), property.name)?.FieldType;
                    string value = ScenarioNames.ReadValue(property, type);
                    if (value == null || value == ScenarioNames.ReadValue(fresh.FindProperty(property.name), type)) continue;
                    wait.fields.Add(new KeyValuePair<string, string>(property.name, value));
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is GameEvent asset) used.Add(asset);
                }
                else if (!SerializedProperty.DataEquals(property, fresh.FindProperty(property.name)))
                    notes.Add($"{action.name}: {action.GetType().Name} has its own {property.displayName}");
            }

            return wait;
        }

        /// <summary>The fields of an action that a person sets in the Inspector, without the step itself.</summary>
        public static IEnumerable<SerializedProperty> FieldsOf(SerializedObject action)
        {
            var type = action.targetObject.GetType();
            var property = action.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == "m_Script" || property.name == "step") continue;
                var field = ScenarioNames.FieldOf(type, property.name);
                if (field != null && field.GetCustomAttribute<ReadOnly>() == null) yield return property.Copy();
            }
        }

        private static ScenarioCheck ReadCheck(SerializedProperty condition, HashSet<Object> used)
        {
            var variable = condition.FindPropertyRelative("variable").objectReferenceValue as ScriptableVariable;
            if (!variable) return null;
            used.Add(variable);
            string field = ValueFieldOf(variable);
            return new ScenarioCheck
            {
                variable = variable.name,
                op = Comparisons[condition.FindPropertyRelative("comparison").intValue],
                value = field == null ? string.Empty : ScenarioNames.ReadValue(condition.FindPropertyRelative(field), null)
            };
        }

        /// <summary>The field of a branch condition that holds the value for this variable type. Null when it cannot be compared.</summary>
        public static string ValueFieldOf(ScriptableVariable variable)
        {
            switch (variable)
            {
                case BoolVariable: return "boolValue";
                case IntVariable: return "intValue";
                case FloatVariable: return "floatValue";
                case TextVariable: return "stringValue";
                default: return null;
            }
        }

        /// <summary>The number Unity stores for a comparison written as text.</summary>
        public static int ComparisonOf(string op) => Array.IndexOf(Comparisons, op);

        private static void ReadLinks(Scenario scenario, SerializedObject sequence, HashSet<Object> used)
        {
            var groups = sequence.FindProperty("transitionGroups");
            for (int g = 0; g < groups.arraySize; g++)
            {
                var from = groups.GetArrayElementAtIndex(g).FindPropertyRelative("fromStep").objectReferenceValue as Step;
                var step = from ? scenario.steps.FirstOrDefault(candidate => candidate.name == StepNames.Short(from)) : null;
                if (step == null) continue;
                var links = groups.GetArrayElementAtIndex(g).FindPropertyRelative("transitions");
                for (int i = 0; i < links.arraySize; i++)
                {
                    var link = links.GetArrayElementAtIndex(i);
                    var target = link.FindPropertyRelative("targetStep").objectReferenceValue as Step;
                    var raise = link.FindPropertyRelative("transitionEvent").objectReferenceValue;
                    string label = link.FindPropertyRelative("label").stringValue;
                    if (raise) used.Add(raise);
                    step.links.Add(new ScenarioLink
                    {
                        target = target ? StepNames.Short(target) : null,
                        check = ReadCheck(link.FindPropertyRelative("condition"), used),
                        raise = raise ? raise.name : null,
                        label = string.IsNullOrEmpty(label) ? null : label
                    });
                }
            }
        }

        #endregion

        #region Effects

        /// <summary>The stored calls of a Unity event.</summary>
        public static SerializedProperty CallsOf(SerializedProperty unityEvent) => unityEvent.FindPropertyRelative("m_PersistentCalls.m_Calls");

        /// <summary>Reads what one listener entry does into a list of effects.</summary>
        public static void ReadEffects(SerializedProperty entry, List<ScenarioEffect> effects, HashSet<Object> used, string owner, List<string> notes)
        {
            foreach (bool onFinish in new[] { false, true })
            {
                var calls = CallsOf(entry.FindPropertyRelative(onFinish ? "onStepCompleted" : "onStepStarted"));
                for (int i = 0; i < calls.arraySize; i++)
                {
                    var effect = ReadCall(calls.GetArrayElementAtIndex(i), used);
                    if (effect == null)
                    {
                        notes?.Add($"{owner}: {(onFinish ? "on finish" : "on start")} has a call to '{calls.GetArrayElementAtIndex(i).FindPropertyRelative("m_MethodName").stringValue}' that a file cannot describe");
                        continue;
                    }

                    effect.onFinish = onFinish;
                    effects.Add(effect);
                }
            }
        }

        private static ScenarioEffect ReadCall(SerializedProperty call, HashSet<Object> used)
        {
            var target = call.FindPropertyRelative("m_Target").objectReferenceValue;
            string method = call.FindPropertyRelative("m_MethodName").stringValue;
            if (!target || string.IsNullOrEmpty(method)) return null;

            var arguments = call.FindPropertyRelative("m_Arguments");
            string value;
            switch ((PersistentListenerMode)call.FindPropertyRelative("m_Mode").intValue)
            {
                case PersistentListenerMode.Void:
                case PersistentListenerMode.EventDefined: value = null; break;
                case PersistentListenerMode.Object: value = ScenarioNames.ReadValue(arguments.FindPropertyRelative("m_ObjectArgument"), null); break;
                case PersistentListenerMode.Int: value = ScenarioNames.ReadValue(arguments.FindPropertyRelative("m_IntArgument"), null); break;
                case PersistentListenerMode.Float: value = ScenarioNames.ReadValue(arguments.FindPropertyRelative("m_FloatArgument"), null); break;
                case PersistentListenerMode.String: value = arguments.FindPropertyRelative("m_StringArgument").stringValue; break;
                case PersistentListenerMode.Bool: value = ScenarioNames.ReadValue(arguments.FindPropertyRelative("m_BoolArgument"), null); break;
                default: return null;
            }

            switch (target)
            {
                case ScriptableVariable variable when method == "set_Value" && value != null:
                    used?.Add(variable);
                    return new ScenarioEffect { verb = ScenarioVerb.Set, target = variable.name, value = value };
                case GameEvent gameEvent when method == "Raise" && value == null:
                    used?.Add(gameEvent);
                    return new ScenarioEffect { verb = ScenarioVerb.Raise, target = gameEvent.name };
                case GameObject owner when method == "SetActive" && value != null:
                    return new ScenarioEffect { verb = value == "true" ? ScenarioVerb.Show : ScenarioVerb.Hide, target = ScenarioNames.NameOf(owner) };
                case Component component:
                    string name = method.StartsWith("set_", StringComparison.Ordinal) ? method.Substring(4) : method;
                    return new ScenarioEffect { verb = ScenarioVerb.Call, target = ScenarioNames.NameOf(component), method = $"{component.GetType().Name}.{name}", value = value };
                default: return null;
            }
        }

        #endregion
    }
}
