using System;
using System.Collections.Generic;
using System.Linq;
using Shababeek.Interactions.Automation;
using Shababeek.ReactiveVars;
using Shababeek.ReactiveVars.Editors;
using Shababeek.Sequencing;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>What a story can be built from, and what is there already.</summary>
    public class StoryCatalogPage
    {
        /// <summary>Scenario files in the project.</summary>
        public List<string> files = new();
        /// <summary>Sequences, with the kind and number of steps, and the scene object that runs each one if it is open.</summary>
        public List<string> sequences = new();
        /// <summary>Variables and events by the asset they live in, such as "float Throttle = 0.5" and "event HornPressed".</summary>
        public Dictionary<string, List<string>> variables = new();
        /// <summary>How many variables and events match in all.</summary>
        public int total;
    }

    /// <summary>Lists the scenario files, sequences, variables and events of the project by name. Changes nothing.</summary>
    public static class StoryCatalog
    {
        private const int MaxVariables = 150;

        /// <summary>Lists everything whose name or asset name contains the filter.</summary>
        public static StoryCatalogPage List(string filter = null)
        {
            var page = new StoryCatalogPage();
            page.files = AssetDatabase.GetAllAssetPaths()
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(ScenarioFile.Extension, StringComparison.OrdinalIgnoreCase) && Contains(path, filter))
                .OrderBy(path => path).ToList();

            // Steps are sequence nodes too, but belong to their sequence.
            foreach (var sequence in Assets<SequenceNode>().Where(asset => !(asset is Step) && Matches(asset, filter))) page.sequences.Add(Describe(sequence));

            foreach (var asset in Assets<ScriptableVariable>().Concat<ScriptableObject>(Assets<GameEvent>()).Distinct().Where(asset => Matches(asset, filter)))
            {
                if (++page.total > MaxVariables) continue;
                string path = AssetDatabase.GetAssetPath(asset);
                if (!page.variables.TryGetValue(path, out var list)) page.variables.Add(path, list = new List<string>());
                list.Add(Describe(asset));
            }

            return page;
        }

        private static IEnumerable<T> Assets<T>() where T : ScriptableObject
        {
            return AssetDatabase.FindAssets("t:" + typeof(T).Name).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(path => path)
                .SelectMany(path => AssetDatabase.LoadAllAssetsAtPath(path).OfType<T>()).Distinct();
        }

        private static string Describe(SequenceNode sequence)
        {
            string kind = sequence is BranchingSequence ? "branching" : "sequence";
            int steps = sequence is BranchingSequence branching ? branching.AllSteps.Count : sequence is Sequence plain && plain.Steps != null ? plain.Steps.Count : 0;
            var host = ScenarioScene.Open(sequence).Runner;
            string runner = host ? $", run by {PlaytestTargets.PathOf(host.transform)}" : string.Empty;
            return $"{kind} {PlaytestAssets.QualifiedName(sequence)}, {steps} steps{runner}";
        }

        private static string Describe(ScriptableObject asset)
        {
            if (!(asset is ScriptableVariable variable)) return asset.GetType() == typeof(GameEvent) ? $"event {asset.name}" : $"{asset.GetType().Name} {asset.name}";
            string type = ReactiveAssets.TypeNames.FirstOrDefault(name => ReactiveAssets.TypeOf(name) == variable.GetType()) ?? variable.GetType().Name;
            string value = ScenarioNames.ValueOf(variable);
            return string.IsNullOrEmpty(value) ? $"{type} {asset.name}" : $"{type} {asset.name} = {value}";
        }

        private static bool Matches(ScriptableObject asset, string filter) => Contains(PlaytestAssets.QualifiedName(asset), filter);

        private static bool Contains(string text, string part) => string.IsNullOrEmpty(part) || text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
