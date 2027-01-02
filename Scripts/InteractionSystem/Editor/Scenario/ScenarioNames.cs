using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Shababeek.Interactions.Automation;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Editors;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>
    /// Turns the names and values in a scenario file into objects and back. A trial uses stand-ins for variables
    /// and events that do not exist yet, so checking a file creates nothing.
    /// </summary>
    internal sealed class ScenarioNames : IDisposable
    {
        private readonly Scenario _scenario;
        private readonly string _container;
        private readonly bool _trial;
        private readonly Dictionary<string, GameEvent> _declared = new();
        private readonly List<Object> _standIns = new();

        public ScenarioNames(Scenario scenario, string container, bool trial)
        {
            _scenario = scenario;
            _container = container;
            _trial = trial;
        }

        /// <summary>What was created, for the report.</summary>
        public List<string> Created { get; } = new();

        public void Dispose()
        {
            foreach (var standIn in _standIns) Object.DestroyImmediate(standIn);
        }

        #region Variables and events

        /// <summary>Finds or creates everything the scenario declares, and gives new variables their starting value.</summary>
        public void Declare(List<string> warnings, Action<int, Action> guard)
        {
            foreach (var variable in _scenario.variables)
                guard(variable.line, () => DeclareVariable(variable, warnings));
            foreach (string name in _scenario.events)
                guard(0, () => DeclareEvent(name));
        }

        private void DeclareVariable(ScenarioVariable declared, List<string> warnings)
        {
            if (_declared.ContainsKey(declared.name)) throw new InvalidOperationException($"'{declared.name}' is declared twice.");
            var type = ReactiveAssets.TypeOf(declared.type);
            bool created = false;
            var variable = _trial ? FindVariable(declared.name, type) : ReactiveAssets.GetOrCreateVariable(declared.name, type, _container, out created);
            if (!variable)
            {
                variable = (ScriptableVariable)StandIn(declared.name, type);
                created = true;
            }

            _declared.Add(declared.name, variable);
            if (created) Created.Add($"{declared.type} {declared.name}");
            if (declared.value == null) return;

            // A variable from elsewhere in the project may be shared, so its value is not this file's to change.
            if (!created && AssetDatabase.GetAssetPath(variable) != _container)
            {
                if (ValueOf(variable) != declared.value) warnings.Add($"'{declared.name}' belongs to {AssetDatabase.GetAssetPath(variable)} and keeps its value there, {ValueOf(variable)}.");
                return;
            }

            var target = _trial && !created ? Object.Instantiate(variable) : variable;
            if (target != variable) _standIns.Add(target);
            var serialized = new SerializedObject(target);
            WriteValue(serialized.FindProperty("value"), typeof(Object), declared.value);
            if (serialized.ApplyModifiedProperties() && !_trial) AssetDatabase.SaveAssetIfDirty(target);
        }

        private static ScriptableVariable FindVariable(string name, Type type)
        {
            var existing = ReactiveAssets.FindExact<ScriptableVariable>(name);
            if (!existing || type.IsInstanceOfType(existing)) return existing;
            throw new InvalidOperationException($"'{name}' already exists as a {existing.GetType().Name} in {AssetDatabase.GetAssetPath(existing)}.");
        }

        private void DeclareEvent(string name)
        {
            if (_declared.ContainsKey(name)) throw new InvalidOperationException($"'{name}' is declared twice.");
            bool created = false;
            var gameEvent = _trial ? ReactiveAssets.FindExact<GameEvent>(name) : ReactiveAssets.GetOrCreateEvent(name, _container, out created);
            if (!gameEvent)
            {
                gameEvent = (GameEvent)StandIn(name, typeof(GameEvent));
                created = true;
            }

            _declared.Add(name, gameEvent);
            if (created) Created.Add($"event {name}");
        }

        private ScriptableObject StandIn(string name, Type type)
        {
            var standIn = ScriptableObject.CreateInstance(type);
            standIn.name = name;
            standIn.hideFlags = HideFlags.HideAndDontSave;
            _standIns.Add(standIn);
            return standIn;
        }

        public ScriptableVariable Variable(string name)
        {
            if (_declared.TryGetValue(name, out var declared) && declared is ScriptableVariable variable) return variable;
            var found = ReactiveAssets.FindExact<ScriptableVariable>(name);
            return found ? found : throw new InvalidOperationException($"No variable '{name}'. Declare it at the top, as in 'float {name} = 0'.");
        }

        public GameEvent Event(string name)
        {
            if (_declared.TryGetValue(name, out var declared)) return declared;
            var found = ReactiveAssets.FindExact<GameEvent>(name);
            return found ? found : throw new InvalidOperationException($"No event '{name}'. Declare it at the top, as in 'event {name}'.");
        }

        /// <summary>A variable's value as it is written in a file, or null when its type has no text form.</summary>
        public static string ValueOf(ScriptableVariable variable)
        {
            var value = new SerializedObject(variable).FindProperty("value");
            return value == null ? null : ReadValue(value, null);
        }

        #endregion

        #region Fields

        /// <summary>The field behind a serialized property of a component.</summary>
        public static FieldInfo FieldOf(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }

            return null;
        }

        /// <summary>Whether a field of this kind can be written in a file.</summary>
        public static bool HasTextForm(SerializedProperty property)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean:
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.Float:
                case SerializedPropertyType.String:
                case SerializedPropertyType.Enum:
                case SerializedPropertyType.Vector2:
                case SerializedPropertyType.Vector3:
                case SerializedPropertyType.Color:
                case SerializedPropertyType.ObjectReference:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Writes text into a serialized property. Throws with the accepted form when it does not fit.</summary>
        public void WriteValue(SerializedProperty property, Type type, string text)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean: property.boolValue = Flag(text); break;
                case SerializedPropertyType.Integer: property.intValue = Whole(text); break;
                case SerializedPropertyType.Float: property.floatValue = Number(text); break;
                case SerializedPropertyType.String: property.stringValue = text; break;
                case SerializedPropertyType.Enum: property.intValue = Choice(type, text); break;
                case SerializedPropertyType.Vector2:
                    float[] pair = Numbers(text, 2);
                    property.vector2Value = new Vector2(pair[0], pair[1]);
                    break;
                case SerializedPropertyType.Vector3:
                    float[] triple = Numbers(text, 3);
                    property.vector3Value = new Vector3(triple[0], triple[1], triple[2]);
                    break;
                case SerializedPropertyType.Color:
                    if (!ColorUtility.TryParseHtmlString(text, out var color)) throw new FormatException($"'{text}' is not a color. Use a name or \"#RRGGBB\".");
                    property.colorValue = color;
                    break;
                case SerializedPropertyType.ObjectReference: property.objectReferenceValue = Reference(type, text); break;
                default: throw new FormatException($"'{property.name}' cannot be set from a file.");
            }
        }

        /// <summary>Reads a serialized property as text. Null when it is empty or has no text form.</summary>
        public static string ReadValue(SerializedProperty property, Type type)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean: return property.boolValue ? "true" : "false";
                case SerializedPropertyType.Integer: return property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Float: return ScenarioText.Number(property.floatValue);
                case SerializedPropertyType.String: return property.stringValue;
                case SerializedPropertyType.Enum: return Enum.ToObject(type, property.intValue).ToString();
                case SerializedPropertyType.Vector2: return Join(property.vector2Value.x, property.vector2Value.y);
                case SerializedPropertyType.Vector3: return Join(property.vector3Value.x, property.vector3Value.y, property.vector3Value.z);
                case SerializedPropertyType.Color: return "#" + ColorUtility.ToHtmlStringRGBA(property.colorValue);
                case SerializedPropertyType.ObjectReference: return property.objectReferenceValue ? NameOf(property.objectReferenceValue) : null;
                default: return null;
            }
        }

        public static bool Flag(string text)
        {
            return bool.TryParse(text, out bool flag) ? flag : throw new FormatException($"'{text}' is not true or false.");
        }

        public static int Whole(string text)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole) ? whole : throw new FormatException($"'{text}' is not a whole number.");
        }

        public static float Number(string text)
        {
            return ScenarioText.TryNumber(text, out float number) ? number : throw new FormatException($"'{text}' is not a number.");
        }

        private static float[] Numbers(string text, int count)
        {
            string[] parts = text.Split(',');
            if (parts.Length != count) throw new FormatException($"'{text}' is not {count} numbers with commas and no spaces.");
            return Array.ConvertAll(parts, Number);
        }

        private static int Choice(Type type, string text)
        {
            bool known = !ScenarioText.TryNumber(text, out _) && Enum.TryParse(type, text, true, out _);
            return known ? Convert.ToInt32(Enum.Parse(type, text, true)) : throw new FormatException($"'{text}' is not one of: {string.Join(", ", Enum.GetNames(type))}.");
        }

        private static string Join(params float[] values) => string.Join(",", values.Select(ScenarioText.Number));

        #endregion

        #region Objects

        /// <summary>The object of a type that a name stands for: a component or object in the scene, or an asset.</summary>
        public Object Reference(Type type, string name)
        {
            if (type == typeof(GameObject)) return SceneLookup.Find(name).gameObject;
            if (typeof(Component).IsAssignableFrom(type))
            {
                var found = SceneLookup.Find(name);
                var component = found.GetComponent(type);
                if (!component) component = found.GetComponentInChildren(type, true);
                return component ? component : throw new InvalidOperationException($"'{name}' has no {type.Name}.");
            }

            if (typeof(ScriptableVariable).IsAssignableFrom(type) || type == typeof(GameEvent))
            {
                Object asset = type == typeof(GameEvent) ? Event(name) : Variable(name);
                return type.IsInstanceOfType(asset) ? asset : throw new InvalidOperationException($"'{name}' is a {asset.GetType().Name}, but a {type.Name} is needed.");
            }

            return Asset(type, name);
        }

        /// <summary>Finds an asset by path, or by exact name when only one has it.</summary>
        public static Object Asset(Type type, string name)
        {
            if (name.StartsWith("Assets/", StringComparison.Ordinal) || name.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var loaded = AssetDatabase.LoadAssetAtPath(name, type);
                return loaded ? loaded : throw new InvalidOperationException($"No {type.Name} at '{name}'.");
            }

            var found = AssetsNamed(type, name);
            if (found.Count == 1) return found[0];
            if (found.Count == 0) throw new InvalidOperationException($"No {type.Name} named '{name}'.");
            throw new InvalidOperationException($"{found.Count} assets are named '{name}': {string.Join(", ", found.Take(5).Select(AssetDatabase.GetAssetPath))}. Use the path.");
        }

        private static List<Object> AssetsNamed(Type type, string name)
        {
            var found = new List<Object>();
            foreach (string path in AssetDatabase.FindAssets($"\"{name}\" t:{type.Name}").Select(AssetDatabase.GUIDToAssetPath).Distinct())
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (asset && asset.name == name && type.IsInstanceOfType(asset)) found.Add(asset);
            return found;
        }

        /// <summary>The shortest name that finds this object again.</summary>
        public static string NameOf(Object target)
        {
            var transform = target is GameObject owner ? owner.transform : target is Component component ? component.transform : null;
            if (transform && !EditorUtility.IsPersistent(transform))
            {
                try
                {
                    if (SceneLookup.Find(transform.name) == transform) return transform.name;
                }
                catch (InvalidOperationException)
                {
                    // Several objects share the name, so the path is needed.
                }

                return PlaytestTargets.PathOf(transform);
            }

            string path = AssetDatabase.GetAssetPath(target);
            bool named = target is GameEvent || string.IsNullOrEmpty(path) || !AssetDatabase.IsMainAsset(target);
            return named || AssetsNamed(target.GetType(), target.name).Count == 1 ? target.name : path;
        }

        /// <summary>Where new variables go when the file names no container.</summary>
        public static string DefaultContainer(Scenario scenario, string file)
        {
            return scenario.container ?? $"{Path.GetDirectoryName(file)?.Replace('\\', '/')}/{scenario.name} Variables.asset";
        }

        #endregion
    }
}
