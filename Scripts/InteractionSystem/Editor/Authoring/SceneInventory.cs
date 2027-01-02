using System;
using System.Collections.Generic;
using Shababeek.Interactions.Automation;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>One interactable, button or socket that is in the scene.</summary>
    public class InventoryEntry
    {
        /// <summary>Hierarchy path.</summary>
        public string path;
        /// <summary>Component type.</summary>
        public string component;
        /// <summary>True when the object is switched off.</summary>
        public bool inactive;
        /// <summary>Its settings as the builder takes them, so they can be changed and built again. Null for kinds the builder does not know.</summary>
        public InteractableSpec settings;
        /// <summary>Variables, events and calls it is connected to, such as "LeverVariableWriter.normalizedOutput: Reactor/Throttle".</summary>
        public List<string> links = new();
    }

    /// <summary>A part of the list.</summary>
    public class SceneInventoryPage
    {
        /// <summary>How many match in all.</summary>
        public int total;
        /// <summary>The ones asked for, by path.</summary>
        public List<InventoryEntry> entries = new();
    }

    /// <summary>Lists what can be touched in the open scenes or prefab, with the settings and connections of each. Changes nothing.</summary>
    public static class SceneInventory
    {
        private const string TargetEnding = ".m_Target";
        private const string CallsPart = ".m_PersistentCalls.m_Calls.Array.data[";

        /// <summary>
        /// Lists the interactables whose path or connections contain the filter, optionally of one builder type or
        /// component. Empty arguments match everything.
        /// </summary>
        public static SceneInventoryPage List(string filter = null, string type = null, int skip = 0, int max = 40)
        {
            var found = new List<InventoryEntry>();
            foreach (var component in Components())
            {
                string kind = InteractableBuilder.KindOf(component);
                string name = component.GetType().Name;
                if (!string.IsNullOrEmpty(type) && !Same(type, kind) && !Same(type, name)) continue;
                var entry = new InventoryEntry
                {
                    path = PlaytestTargets.PathOf(component.transform),
                    component = name,
                    inactive = !component.gameObject.activeInHierarchy,
                    links = LinksOf(component.gameObject)
                };
                if (!Matches(entry, filter)) continue;
                if (kind != null) entry.settings = InteractableBuilder.Read(component, kind, entry.path);
                found.Add(entry);
            }

            found.Sort((a, b) => EditorUtility.NaturalCompare(a.path, b.path));
            skip = Mathf.Clamp(skip, 0, found.Count);
            return new SceneInventoryPage { total = found.Count, entries = found.GetRange(skip, Mathf.Min(Mathf.Max(0, max), found.Count - skip)) };
        }

        private static IEnumerable<Component> Components()
        {
            foreach (var behaviour in SceneLookup.Components<MonoBehaviour>())
                if (behaviour is InteractableBase || behaviour is AbstractSocket || InteractableBuilder.KindOf(behaviour) != null) yield return behaviour;
        }

        private static List<string> LinksOf(GameObject host)
        {
            var links = new List<string>();
            foreach (var behaviour in host.GetComponents<MonoBehaviour>())
            {
                if (!behaviour) continue;
                string owner = behaviour.GetType().Name;
                var property = new SerializedObject(behaviour).GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference || !property.objectReferenceValue) continue;
                    var value = property.objectReferenceValue;
                    string field = property.propertyPath;
                    int calls = field.IndexOf(CallsPart, StringComparison.Ordinal);
                    if (calls >= 0)
                    {
                        if (!field.EndsWith(TargetEnding, StringComparison.Ordinal)) continue;
                        string call = field.Substring(0, field.Length - TargetEnding.Length);
                        string method = property.serializedObject.FindProperty(call + ".m_MethodName").stringValue;
                        links.Add($"{owner}.{field.Substring(0, calls)}: {NameOf(value)}.{method}");
                    }
                    else if (!(value is HapticPattern) && (value is ScriptableVariable || value is GameEvent || value is SequenceNode)) links.Add($"{owner}.{field}: {NameOf(value)}");
                }
            }

            return links;
        }

        private static string NameOf(UnityEngine.Object value)
        {
            switch (value)
            {
                case ScriptableObject asset: return PlaytestAssets.QualifiedName(asset);
                case Component component: return $"{component.name} {component.GetType().Name}";
                default: return value.name;
            }
        }

        private static bool Matches(InventoryEntry entry, string filter)
        {
            return string.IsNullOrEmpty(filter) || Contains(entry.path, filter) || entry.links.Exists(link => Contains(link, filter));
        }

        private static bool Contains(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool Same(string a, string b) => string.Equals(a.Replace("_", "").Replace(" ", ""), b, StringComparison.OrdinalIgnoreCase);
    }
}
