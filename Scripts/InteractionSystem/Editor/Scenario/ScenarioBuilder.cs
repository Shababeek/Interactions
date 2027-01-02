using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using Shababeek.Sequencing.Editors;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Makes a sequence and a scene object match a scenario. The same code runs on throwaway copies to check a
    /// file, so what passes the check is what gets built.
    /// </summary>
    internal sealed class ScenarioBuilder
    {
        private readonly Scenario _scenario;
        private readonly ScenarioNames _names;
        private readonly bool _trial;
        private readonly Dictionary<string, Step> _steps = new();

        public ScenarioBuilder(Scenario scenario, ScenarioNames names, bool trial)
        {
            _scenario = scenario;
            _names = names;
            _trial = trial;
        }

        /// <summary>Problems found, with line numbers.</summary>
        public List<string> Errors { get; } = new();

        /// <summary>Things worth knowing that do not stop the build.</summary>
        public List<string> Warnings { get; } = new();

        /// <summary>Updates the sequence and everything under the scene object. Existing parts are changed in place, so references to them survive.</summary>
        public void Build(SequenceNode sequence, GameObject root, ScenarioScene scene)
        {
            _names.Declare(Warnings, Guard);
            BuildSteps(sequence, root.transform, scene);
            InteractableBuilder.Set(sequence, ("volume", _scenario.volume ?? 0.5f), ("pitch", _scenario.pitch ?? 1f));
            if (sequence is BranchingSequence) BuildLinks(sequence);

            Component runner = root.GetComponent<SequenceBehaviour>();
            if (sequence is BranchingSequence) runner = root.GetComponent<BranchingSequenceBehaviour>();
            if (!runner) runner = Undo.AddComponent(root, sequence is BranchingSequence ? typeof(BranchingSequenceBehaviour) : typeof(SequenceBehaviour));
            InteractableBuilder.Set(runner, ("sequence", sequence), ("startOnAwake", _scenario.autostart), ("delay", _scenario.delay ?? 0f));

            for (int i = 0; i < _scenario.steps.Count; i++)
            {
                var step = _scenario.steps[i];
                if (!_steps.TryGetValue(step.name, out var asset)) continue;
                var host = HostOf(root.transform, step, i);
                BuildWaits(step, asset, host, root.transform, scene);
                BuildEffects(step, asset, host, root.transform, scene);
            }

            if (!_trial) EditorUtility.SetDirty(sequence);
        }

        private void Guard(int line, Action action)
        {
            try
            {
                action();
            }
            catch (Exception problem) when (problem is InvalidOperationException || problem is FormatException || problem is ArgumentException)
            {
                Errors.Add(line > 0 ? $"Line {line}: {problem.Message}" : problem.Message);
            }
        }

        #region Sequence

        private void BuildSteps(SequenceNode sequence, Transform root, ScenarioScene scene)
        {
            if (!_trial) Undo.RecordObject(sequence, "Apply Scenario");
            if (sequence is Sequence plain && plain.Steps == null) plain.Init();
            var list = ScenarioReader.StepsOf(sequence);
            var old = list.Where(step => step).ToList();
            list.Clear();

            foreach (var step in _scenario.steps)
            {
                if (_steps.ContainsKey(step.name))
                {
                    Errors.Add($"Line {step.line}: there are two steps named '{step.name}'.");
                    continue;
                }

                var asset = old.Find(candidate => StepNames.Short(candidate) == step.name);
                if (!asset && step.was != null) asset = old.Find(candidate => StepNames.Short(candidate) == step.was);
                if (asset) old.Remove(asset);
                else asset = NewStep(sequence);

                if (!_trial) Undo.RecordObject(asset, "Apply Scenario");
                asset.name = StepNames.Full(sequence, list.Count + (sequence is BranchingSequence ? 0 : 1), step.name);
                list.Add(asset);
                _steps.Add(step.name, asset);
                Guard(step.line, () => BuildAudio(step, asset));
                if (!_trial) EditorUtility.SetDirty(asset);
            }

            foreach (var removed in old) RemoveStep(removed, root, scene);
            if (sequence is BranchingSequence branching) BuildEntry(branching, list);
        }

        private Step NewStep(SequenceNode sequence)
        {
            var step = ScriptableObject.CreateInstance<Step>();
            if (_trial) step.hideFlags = HideFlags.HideAndDontSave;
            else AssetDatabase.AddObjectToAsset(step, sequence);
            return step;
        }

        private void RemoveStep(Step step, Transform root, ScenarioScene scene)
        {
            if (scene != null)
            {
                var parts = scene.ActionsOf(step).Cast<Component>().Concat(scene.ListenersOf(step).Select(pair => pair.listener)).ToList();
                foreach (var part in parts)
                {
                    var host = part.transform;
                    // Only the object made for this step is the scenario's own. A listener elsewhere may serve other steps too.
                    if (host.parent != root || host.name != StepNames.Short(step))
                    {
                        Warnings.Add($"'{StepNames.Short(step)}' is gone, but a {part.GetType().Name} on '{part.name}' still points to it.");
                        continue;
                    }

                    Undo.DestroyObjectImmediate(part);
                    if (host.childCount == 0 && host.GetComponents<Component>().Length == 1) Undo.DestroyObjectImmediate(host.gameObject);
                }
            }

            if (!_trial) AssetDatabase.RemoveObjectFromAsset(step);
            Object.DestroyImmediate(step, true);
        }

        private void BuildAudio(ScenarioStep step, Step asset)
        {
            if (step.waitAudio && step.audio == null) throw new InvalidOperationException($"'{step.name}' waits for audio but has none.");
            var clip = step.audio == null ? null : (AudioClip)ScenarioNames.Asset(typeof(AudioClip), step.audio);
            InteractableBuilder.Set(asset, ("audioClip", clip), ("audioOnly", step.waitAudio), ("canBeFinishedBeforeStarted", step.early));
            InteractableBuilder.Set(asset, ("audioDelay", step.audioDelay ?? 0.1f));
        }

        private void BuildEntry(BranchingSequence sequence, List<Step> steps)
        {
            var entry = steps.FirstOrDefault();
            if (_scenario.entry != null && !_steps.TryGetValue(_scenario.entry, out entry)) Errors.Add($"The entry step '{_scenario.entry}' does not exist.");
            InteractableBuilder.Set(sequence, ("entryStep", entry), ("reactiveConditionMonitoring", _scenario.watch));
        }

        private void BuildLinks(SequenceNode sequence)
        {
            var serialized = new SerializedObject(sequence);
            var groups = serialized.FindProperty("transitionGroups");
            groups.ClearArray();
            foreach (var step in _scenario.steps)
            {
                if (step.links.Count == 0 || !_steps.TryGetValue(step.name, out var from)) continue;
                groups.InsertArrayElementAtIndex(groups.arraySize);
                var group = groups.GetArrayElementAtIndex(groups.arraySize - 1);
                group.FindPropertyRelative("fromStep").objectReferenceValue = from;
                var links = group.FindPropertyRelative("transitions");
                links.ClearArray();
                foreach (var link in step.links)
                {
                    links.InsertArrayElementAtIndex(links.arraySize);
                    Guard(link.line, () => BuildLink(link, links.GetArrayElementAtIndex(links.arraySize - 1)));
                }
            }

            serialized.ApplyModifiedProperties();
        }

        private void BuildLink(ScenarioLink link, SerializedProperty property)
        {
            Step target = null;
            if (link.target != null && !_steps.TryGetValue(link.target, out target)) throw new InvalidOperationException($"There is no step '{link.target}'.");
            property.FindPropertyRelative("targetStep").objectReferenceValue = target;
            property.FindPropertyRelative("label").stringValue = link.label ?? string.Empty;
            property.FindPropertyRelative("transitionEvent").objectReferenceValue = link.raise == null ? null : _names.Event(link.raise);
            BuildCheck(link.check, property.FindPropertyRelative("condition"));
        }

        private void BuildCheck(ScenarioCheck check, SerializedProperty condition)
        {
            condition.FindPropertyRelative("variable").objectReferenceValue = null;
            if (check == null) return;

            var variable = _names.Variable(check.variable);
            string field = ScenarioReader.ValueFieldOf(variable) ?? throw new InvalidOperationException($"'{check.variable}' is a {variable.GetType().Name}. Only bool, int, float and text can be compared.");
            if ((variable is BoolVariable || variable is TextVariable) && check.op != "=" && check.op != "!=") throw new FormatException($"'{check.variable}' can only be compared with = or !=.");
            condition.FindPropertyRelative("variable").objectReferenceValue = variable;
            condition.FindPropertyRelative("comparison").intValue = ScenarioReader.ComparisonOf(check.op);
            _names.WriteValue(condition.FindPropertyRelative(field), null, check.value);
        }

        #endregion

        #region Scene

        private static Transform HostOf(Transform root, ScenarioStep step, int index)
        {
            var host = root.Find(step.name);
            if (!host && step.was != null) host = root.Find(step.was);
            if (!host)
            {
                host = new GameObject(step.name).transform;
                Undo.RegisterCreatedObjectUndo(host.gameObject, "Apply Scenario");
                Undo.SetTransformParent(host, root, false, "Apply Scenario");
            }

            Undo.RecordObject(host.gameObject, "Apply Scenario");
            host.name = step.name;
            host.SetSiblingIndex(Mathf.Min(index, root.childCount - 1));
            return host;
        }

        private void BuildWaits(ScenarioStep step, Step asset, Transform host, Transform root, ScenarioScene scene)
        {
            var existing = scene == null ? new List<AbstractSequenceAction>() : scene.ActionsOf(asset).ToList();
            foreach (var wait in step.waits)
                Guard(wait.line, () =>
                {
                    var type = ActionType(wait.action);
                    var action = existing.Find(candidate => candidate.GetType() == type);
                    if (action) existing.Remove(action);
                    else action = (AbstractSequenceAction)Undo.AddComponent(host.gameObject, type);
                    BuildWait(wait, action, asset);
                });

            foreach (var action in existing)
            {
                if (action.transform.IsChildOf(root)) Undo.DestroyObjectImmediate(action);
                else Warnings.Add($"'{step.name}' can also be finished by a {action.GetType().Name} on '{action.name}', which is not in the file. It was left alone.");
            }
        }

        private void BuildWait(ScenarioWait wait, AbstractSequenceAction action, Step asset)
        {
            using var scratch = new ScenarioScratch();
            var fresh = new SerializedObject(scratch.Root.AddComponent(action.GetType()));
            var serialized = new SerializedObject(action);
            serialized.FindProperty("step").objectReferenceValue = asset;

            var fields = ScenarioReader.FieldsOf(serialized).ToList();
            foreach (var field in fields)
                if (ScenarioNames.HasTextForm(field)) serialized.CopyFromSerializedProperty(fresh.FindProperty(field.name));

            if (wait.check != null) BuildCheck(wait.check, serialized.FindProperty("condition"));
            foreach (var (name, value) in wait.fields.Select(pair => (pair.Key, pair.Value)))
            {
                var field = fields.Find(candidate => candidate.name.Equals(name, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException($"{action.GetType().Name} has no '{name}'. It has: {string.Join(", ", fields.Where(ScenarioNames.HasTextForm).Select(candidate => candidate.name))}.");
                _names.WriteValue(serialized.FindProperty(field.name), ScenarioNames.FieldOf(action.GetType(), field.name).FieldType, value);
            }

            serialized.ApplyModifiedProperties();
        }

        /// <summary>The sequence action a name stands for, with or without "Action" at the end.</summary>
        private static Type ActionType(string name)
        {
            var types = TypeCache.GetTypesDerivedFrom<AbstractSequenceAction>().Where(type => !type.IsAbstract).ToList();
            var found = types.FindAll(type => type.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || type.Name.Equals(name + "Action", StringComparison.OrdinalIgnoreCase));
            if (found.Count == 1) return found[0];
            if (found.Count > 1) throw new InvalidOperationException($"Several actions are called '{name}': {string.Join(", ", found.Select(type => type.FullName))}.");
            throw new InvalidOperationException($"There is no action '{name}'. There are: {string.Join(", ", types.Select(type => type.Name).OrderBy(type => type, StringComparer.Ordinal))}.");
        }

        private void BuildEffects(ScenarioStep step, Step asset, Transform host, Transform root, ScenarioScene scene)
        {
            var elsewhere = new HashSet<string>();
            if (scene != null)
                foreach (var (listener, entry) in scene.ListenersOf(asset))
                    if (!listener.transform.IsChildOf(root)) elsewhere.UnionWith(DescribeEntry(entry));

            host.TryGetComponent(out StepEventListener own);
            if (step.effects.Count == 0)
            {
                if (own) Undo.DestroyObjectImmediate(own);
                return;
            }

            var built = new StepEventListener.StepWithEvents { step = asset, onStepStarted = new UnityEvent(), onStepCompleted = new UnityEvent() };
            foreach (var effect in step.effects)
                Guard(effect.line, () =>
                {
                    var only = new StepEventListener.StepWithEvents { step = asset, onStepStarted = new UnityEvent(), onStepCompleted = new UnityEvent() };
                    AddEffect(effect, effect.onFinish ? only.onStepCompleted : only.onStepStarted);
                    if (elsewhere.Count > 0 && elsewhere.Contains(DescribeBuilt(only))) return;
                    AddEffect(effect, effect.onFinish ? built.onStepCompleted : built.onStepStarted);
                });

            if (built.onStepStarted.GetPersistentEventCount() + built.onStepCompleted.GetPersistentEventCount() == 0)
            {
                if (own) Undo.DestroyObjectImmediate(own);
                return;
            }

            if (!own) own = Undo.AddComponent<StepEventListener>(host.gameObject);
            Undo.RecordObject(own, "Apply Scenario");
            own.StepList = new List<StepEventListener.StepWithEvents> { built };
            EditorUtility.SetDirty(own);
        }

        private static string DescribeBuilt(StepEventListener.StepWithEvents entry)
        {
            using var scratch = new ScenarioScratch();
            var listener = scratch.Root.AddComponent<StepEventListener>();
            listener.StepList = new List<StepEventListener.StepWithEvents> { entry };
            return DescribeEntry(new SerializedObject(listener).FindProperty("stepList").GetArrayElementAtIndex(0)).FirstOrDefault();
        }

        private static IEnumerable<string> DescribeEntry(SerializedProperty entry)
        {
            var effects = new List<ScenarioEffect>();
            ScenarioReader.ReadEffects(entry, effects, null, null, null);
            return effects.Select(effect => (effect.onFinish ? "finish " : "start ") + ScenarioText.Describe(effect));
        }

        private void AddEffect(ScenarioEffect effect, UnityEvent unityEvent)
        {
            switch (effect.verb)
            {
                case ScenarioVerb.Set: AddSet(effect, unityEvent); break;
                case ScenarioVerb.Raise: UnityEventTools.AddVoidPersistentListener(unityEvent, _names.Event(effect.target).Raise); break;
                case ScenarioVerb.Show:
                case ScenarioVerb.Hide:
                    UnityEventTools.AddBoolPersistentListener(unityEvent, SceneLookup.Find(effect.target).gameObject.SetActive, effect.verb == ScenarioVerb.Show);
                    break;
                case ScenarioVerb.Call: AddCall(effect, unityEvent); break;
            }
        }

        private void AddSet(ScenarioEffect effect, UnityEvent unityEvent)
        {
            var variable = _names.Variable(effect.target);
            switch (variable)
            {
                case ScriptableVariable<bool>: UnityEventTools.AddBoolPersistentListener(unityEvent, InteractableBuilder.SetterOf<bool>(variable), ScenarioNames.Flag(effect.value)); break;
                case ScriptableVariable<int>: UnityEventTools.AddIntPersistentListener(unityEvent, InteractableBuilder.SetterOf<int>(variable), ScenarioNames.Whole(effect.value)); break;
                case ScriptableVariable<float>: UnityEventTools.AddFloatPersistentListener(unityEvent, InteractableBuilder.SetterOf<float>(variable), ScenarioNames.Number(effect.value)); break;
                case ScriptableVariable<string>: UnityEventTools.AddStringPersistentListener(unityEvent, InteractableBuilder.SetterOf<string>(variable), effect.value); break;
                default: throw new InvalidOperationException($"'{effect.target}' is a {variable.GetType().Name}. Only bool, int, float and text can be set by a step.");
            }
        }

        private void AddCall(ScenarioEffect effect, UnityEvent unityEvent)
        {
            int dot = effect.method.LastIndexOf('.');
            if (dot <= 0) throw new FormatException($"'{effect.method}' is not Component.Method.");
            string componentName = effect.method.Substring(0, dot);
            string methodName = effect.method.Substring(dot + 1);

            var owner = SceneLookup.Find(effect.target);
            var target = owner.GetComponents<Component>().FirstOrDefault(component => component && component.GetType().Name.Equals(componentName, StringComparison.OrdinalIgnoreCase));
            if (!target) throw new InvalidOperationException($"'{effect.target}' has no {componentName}.");

            int arguments = effect.value == null ? 0 : 1;
            var method = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).FirstOrDefault(candidate =>
                             (candidate.Name.Equals(methodName, StringComparison.OrdinalIgnoreCase) || candidate.Name.Equals("set_" + methodName, StringComparison.OrdinalIgnoreCase))
                             && candidate.ReturnType == typeof(void) && candidate.GetParameters().Length == arguments && (arguments == 0 || CanPass(candidate.GetParameters()[0].ParameterType)))
                         ?? throw new InvalidOperationException($"{componentName} has no public '{methodName}' that takes {(arguments == 0 ? "no value" : "one bool, int, float, text or object")} and returns nothing.");

            var type = arguments == 0 ? null : method.GetParameters()[0].ParameterType;
            if (type == null) UnityEventTools.AddVoidPersistentListener(unityEvent, Bind<UnityAction>(target, method));
            else if (type == typeof(bool)) UnityEventTools.AddBoolPersistentListener(unityEvent, Bind<UnityAction<bool>>(target, method), ScenarioNames.Flag(effect.value));
            else if (type == typeof(int)) UnityEventTools.AddIntPersistentListener(unityEvent, Bind<UnityAction<int>>(target, method), ScenarioNames.Whole(effect.value));
            else if (type == typeof(float)) UnityEventTools.AddFloatPersistentListener(unityEvent, Bind<UnityAction<float>>(target, method), ScenarioNames.Number(effect.value));
            else if (type == typeof(string)) UnityEventTools.AddStringPersistentListener(unityEvent, Bind<UnityAction<string>>(target, method), effect.value);
            else
                GetType().GetMethod(nameof(AddObjectCall), BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(type)
                    .Invoke(null, new object[] { unityEvent, target, method, _names.Reference(type, effect.value) });
        }

        private static void AddObjectCall<T>(UnityEvent unityEvent, Object target, MethodInfo method, Object value) where T : Object
        {
            UnityEventTools.AddObjectPersistentListener(unityEvent, Bind<UnityAction<T>>(target, method), (T)value);
        }

        private static bool CanPass(Type type) => type == typeof(bool) || type == typeof(int) || type == typeof(float) || type == typeof(string) || typeof(Object).IsAssignableFrom(type);

        private static T Bind<T>(Object target, MethodInfo method) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), target, method);

        #endregion
    }
}
