#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using UnityEngine;

namespace Shababeek.Interactions.Automation
{
    /// <summary>Finds variables, events, sequences and steps by name, and reads and writes variables as text.</summary>
    public static class PlaytestAssets
    {
        private const int MaxListed = 80;

        /// <summary>A sequence that is running, with the step it is on.</summary>
        public readonly struct RunningSequence
        {
            /// <summary>The Sequence or BranchingSequence.</summary>
            public readonly SequenceNode Node;
            /// <summary>The step it is waiting on.</summary>
            public readonly Step Current;
            /// <summary>Index of that step.</summary>
            public readonly int Index;
            /// <summary>Number of steps.</summary>
            public readonly int Count;

            internal RunningSequence(SequenceNode node, Step current, int index, int count)
            {
                Node = node;
                Current = current;
                Index = index;
                Count = count;
            }
        }

        /// <summary>
        /// Finds a variable, event, sequence or step by name. An exact name wins over part of one. When
        /// several match equally, qualify it with the file it lives in: "Container/Name".
        /// </summary>
        public static T Find<T>(string token, out string error) where T : ScriptableObject
        {
            error = null;
            if (string.IsNullOrWhiteSpace(token))
            {
                error = "no name given";
                return null;
            }

            int slash = token.LastIndexOf('/');
            string file = slash < 0 ? null : token.Substring(0, slash);
            string name = token.Substring(slash + 1);

            var matches = BestMatches(Resources.FindObjectsOfTypeAll<T>(), file, name, out int rank);
            if (rank < 3)
            {
                // A better match may exist in an asset nothing has loaded yet.
                var fromDisk = BestMatches(LoadByName<T>(file ?? name, name), file, name, out int diskRank);
                if (diskRank > rank) matches = fromDisk;
            }

            if (matches.Count == 1) return matches[0];
            if (matches.Count == 0)
            {
                error = $"no {typeof(T).Name} named '{token}'";
                return null;
            }

            var names = new List<string>();
            foreach (var match in matches)
                if (names.Count < 6) names.Add(QualifiedName(match));
            error = $"'{token}' matches {matches.Count} {typeof(T).Name}s: {string.Join(", ", names)}. Use File/Name";
            return null;
        }

        /// <summary>The name of the asset with the file it is stored in, such as "Reactor/Power".</summary>
        public static string QualifiedName(ScriptableObject asset)
        {
            string file = FileOf(asset);
            return file.Length == 0 || file == asset.name ? asset.name : $"{file}/{asset.name}";
        }

        /// <summary>Sequences that are running now.</summary>
        public static List<RunningSequence> RunningSequences()
        {
            var running = new List<RunningSequence>();
            foreach (var node in Resources.FindObjectsOfTypeAll<SequenceNode>())
            {
                Step current;
                int index, count;
                if (node is Sequence sequence && sequence.Started && sequence.Steps != null)
                {
                    current = sequence.CurrentStep;
                    index = sequence.CurrentStepIndex;
                    count = sequence.Steps.Count;
                }
                else if (node is BranchingSequence branching && branching.Started)
                {
                    current = branching.CurrentStep;
                    index = branching.CurrentStepIndex;
                    count = branching.AllSteps.Count;
                }
                else continue;

                // A sequence asset can still say Started from an earlier play session; a live one has a live step.
                if (current != null && current.StepStatus == SequenceStatus.Started)
                    running.Add(new RunningSequence(node, current, index, count));
            }

            return running;
        }

        /// <summary>Writes a variable from text: numbers, true or false, on or off, x,y,z, a hex colour or plain text.</summary>
        public static bool TryWrite(ScriptableVariable variable, string text, out string error)
        {
            error = null;
            switch (variable)
            {
                case ScriptableVariable<bool> flag when TryParseBool(text, out bool on):
                    flag.Value = on;
                    return true;
                case EnumVariable choice when !PlaytestTargets.TryParseFloat(text, out _):
                    int before = choice.Value;
                    choice.SetEnumValue(text);
                    if (choice.Value != before || choice.GetEnumName() == text) return true;
                    error = $"'{variable.name}' has no option '{text}'";
                    return false;
                case INumericalVariable number when PlaytestTargets.TryParseFloat(text, out float value):
                    number.SetFromFloat(value);
                    return true;
                case ScriptableVariable<int> whole when PlaytestTargets.TryParseFloat(text, out float value):
                    whole.Value = Mathf.RoundToInt(value);
                    return true;
                case ScriptableVariable<string> words:
                    words.Value = text;
                    return true;
                case ScriptableVariable<Vector3> vector when PlaytestTargets.TryParseVector(text, out var point):
                    vector.Value = point;
                    return true;
                case ScriptableVariable<Vector2> vector when TryParseVector2(text, out var point):
                    vector.Value = point;
                    return true;
                case ScriptableVariable<Color> colour when ColorUtility.TryParseHtmlString(text, out var parsed):
                    colour.Value = parsed;
                    return true;
                default:
                    error = $"cannot write '{text}' to {variable.GetType().Name} '{variable.name}'";
                    return false;
            }
        }

        /// <summary>JSON list of loaded variables whose name or file contains the filter.</summary>
        public static string DescribeVariables(string filter)
        {
            var found = new List<ScriptableVariable>();
            foreach (var variable in Resources.FindObjectsOfTypeAll<ScriptableVariable>())
                if (string.IsNullOrEmpty(filter) || Contains(QualifiedName(variable), filter)) found.Add(variable);
            found.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));

            var json = new StringBuilder("{\"ok\":true,\"total\":").Append(found.Count).Append(",\"variables\":[");
            for (int i = 0; i < found.Count && i < MaxListed; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("{\"name\":").Append(PlaytestTargets.Quote(QualifiedName(found[i])));
                json.Append(",\"type\":").Append(PlaytestTargets.Quote(found[i].GetType().Name));
                json.Append(",\"value\":").Append(PlaytestTargets.Quote(found[i].ToString())).Append('}');
            }

            return json.Append("]}").ToString();
        }

        /// <summary>JSON list of the running sequences and the step each one waits on.</summary>
        public static string DescribeSequences()
        {
            var json = new StringBuilder("{\"ok\":true,\"sequences\":[");
            var running = RunningSequences();
            for (int i = 0; i < running.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("{\"name\":").Append(PlaytestTargets.Quote(running[i].Node.name));
                json.Append(",\"step\":").Append(PlaytestTargets.Quote(running[i].Current.name));
                json.Append(",\"index\":").Append(running[i].Index);
                json.Append(",\"steps\":").Append(running[i].Count).Append('}');
            }

            return json.Append("]}").ToString();
        }

        internal static bool TryParseBool(string text, out bool value)
        {
            string word = (text ?? string.Empty).ToLowerInvariant();
            value = word == "true" || word == "on" || word == "yes" || word == "1";
            return value || word == "false" || word == "off" || word == "no" || word == "0";
        }

        internal static bool TryParseVector2(string text, out Vector2 value)
        {
            value = default;
            string[] parts = (text ?? string.Empty).Split(',');
            return parts.Length == 2
                   && PlaytestTargets.TryParseFloat(parts[0], out value.x)
                   && PlaytestTargets.TryParseFloat(parts[1], out value.y);
        }

        private static List<T> BestMatches<T>(IEnumerable<T> candidates, string file, string name, out int bestRank) where T : ScriptableObject
        {
            bestRank = 0;
            var best = new List<T>();
            foreach (var candidate in candidates)
            {
                if (candidate == null) continue;
                int rank = Rank(candidate.name, name);
                if (rank == 0 || rank < bestRank) continue;
                if (file != null && !string.Equals(FileOf(candidate), file, StringComparison.OrdinalIgnoreCase)) continue;
                if (rank > bestRank) best.Clear();
                bestRank = rank;
                if (!best.Contains(candidate)) best.Add(candidate);
            }

            return best;
        }

        // Steps are stored as "Sequence-3_Name", so the part after the underscore counts as the name too.
        private static int Rank(string candidate, string name)
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)) return 3;
            int underscore = candidate.IndexOf('_');
            if (underscore >= 0 && string.Equals(candidate.Substring(underscore + 1), name, StringComparison.OrdinalIgnoreCase)) return 2;
            return Contains(candidate, name) ? 1 : 0;
        }

        private static IEnumerable<T> LoadByName<T>(string fileName, string assetName) where T : ScriptableObject
        {
            var paths = new HashSet<string>();
            foreach (string search in new[] { fileName, assetName })
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets(search))
                    if (paths.Count < 50) paths.Add(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));

            foreach (string path in paths)
            {
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
                    if (asset is T match) yield return match;
            }
        }

        private static string FileOf(ScriptableObject asset)
        {
            string path = UnityEditor.AssetDatabase.GetAssetPath(asset);
            return string.IsNullOrEmpty(path) ? string.Empty : System.IO.Path.GetFileNameWithoutExtension(path);
        }

        private static bool Contains(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
#endif
