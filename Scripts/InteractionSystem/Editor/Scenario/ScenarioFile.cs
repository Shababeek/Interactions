using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Shababeek.ReactiveVars.Editors;
using Shababeek.Sequencing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("Shababeek.Interactions.Editor.Tests")]

namespace Shababeek.Interactions.Editors
{
    /// <summary>What checking, applying or updating a scenario file found and did.</summary>
    public class ScenarioReport
    {
        /// <summary>Whether it worked. When false, nothing was changed.</summary>
        public bool ok;
        /// <summary>The scenario file.</summary>
        public string file;
        /// <summary>Why it failed, with line numbers.</summary>
        public List<string> errors = new();
        /// <summary>Things worth knowing that did not stop it.</summary>
        public List<string> warnings = new();
        /// <summary>Lines that differ: + is new, - goes away.</summary>
        public List<string> changes = new();
        /// <summary>True when the scene was edited by hand since the file was last applied, so applying needs overwrite.</summary>
        public bool conflict;
        /// <summary>The sequence asset.</summary>
        public string sequence;
        /// <summary>The object in the scene that runs it.</summary>
        public string sceneObject;
    }

    /// <summary>
    /// Keeps a scenario file and the sequence it describes the same. The file's source line says which side is
    /// right. Edit mode only, and the scene is never saved.
    /// </summary>
    public static class ScenarioFile
    {
        /// <summary>File extension, with the dot.</summary>
        public const string Extension = ".scenario";

        /// <summary>What a file looked like when it was last applied, kept with the importer so it is under version control.</summary>
        [Serializable]
        private class State
        {
            public string scene;
            public string text;
        }

        #region Checking and applying

        /// <summary>Reads a file and lists its problems and what applying it would change. Changes nothing.</summary>
        public static ScenarioReport Check(string path) => Run(path, false, report => Compare(path, report, out _));

        /// <summary>
        /// Makes the sequence and the scene match the file. Refuses when the scene is the source, or when it was
        /// edited by hand since the last time, unless <paramref name="overwrite"/> is set.
        /// </summary>
        public static ScenarioReport Apply(string path, bool overwrite = false)
        {
            return Run(path, true, report =>
            {
                var scenario = Compare(path, report, out var sequence);
                if (report.errors.Count > 0) return;
                if (scenario.source == ScenarioSource.Scene) throw new InvalidOperationException("The scene is the source of this file. Update the file from the scene, or make the file the source first.");
                if (report.conflict && !overwrite) throw new InvalidOperationException("The scene or the sequence was changed by hand since this file was last applied. The lines with - would be lost. Apply with overwrite, or make the scene the source and update the file.");
                Build(path, scenario, sequence, report);
            });
        }

        private static ScenarioReport Run(string path, bool changes, Action<ScenarioReport> action)
        {
            var report = new ScenarioReport { file = path };
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Leave play mode first.");
                if (changes && EditorApplication.isCompiling) throw new InvalidOperationException("Unity is compiling. Try again when it is done.");
                action(report);
            }
            catch (Exception problem) when (problem is InvalidOperationException || problem is ArgumentException || problem is FormatException || problem is IOException)
            {
                report.errors.Add(problem.Message);
            }

            report.ok = report.errors.Count == 0;
            return report;
        }

        private static Scenario Compare(string path, ScenarioReport report, out SequenceNode sequence)
        {
            sequence = null;
            var scenario = Load(path, report.errors);
            if (report.errors.Count > 0) return scenario;
            Review(scenario, report);

            sequence = FindSequence(scenario, path);
            var state = LoadState(path);
            if (state != null && !string.IsNullOrEmpty(state.scene) && !ScenarioScene.IsOpen(state.scene)) throw new InvalidOperationException($"This file belongs to {state.scene}. Open it first.");
            if (string.IsNullOrEmpty(ScenarioScene.CurrentPath)) throw new InvalidOperationException("Save the scene once before using a scenario with it.");

            string wanted = Trial(scenario, path, report);
            string current = string.Empty;
            if (sequence)
            {
                var scene = ScenarioScene.Open(sequence);
                current = Canonical(ScenarioReader.Read(sequence, scene, new List<string>()));
                report.sequence = AssetDatabase.GetAssetPath(sequence);
                if (scene.Runner) report.sceneObject = Automation.PlaytestTargets.PathOf(scene.Runner.transform);
                report.conflict = current != (state?.text ?? string.Empty);
            }

            report.changes.AddRange(Difference(current, wanted));
            return scenario;
        }

        /// <summary>Builds the scenario on throwaway copies, to find every problem and to see it the way the scene would be read back.</summary>
        private static string Trial(Scenario scenario, string path, ScenarioReport report)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var sequence = NewSequence(scenario);
            sequence.hideFlags = HideFlags.HideAndDontSave;
            using var names = new ScenarioNames(scenario, ScenarioNames.DefaultContainer(scenario, path), true);
            using var scratch = new ScenarioScratch();
            try
            {
                var builder = new ScenarioBuilder(scenario, names, true);
                builder.Build(sequence, scratch.Root, null);
                report.errors.AddRange(builder.Errors);
                report.warnings.AddRange(builder.Warnings);
                report.changes.AddRange(names.Created.Select(created => $"+ {created}"));
                return report.errors.Count > 0 ? string.Empty : Canonical(ScenarioReader.Read(sequence, ScenarioScene.Under(scratch.Root, sequence), new List<string>()));
            }
            finally
            {
                foreach (var step in ScenarioReader.StepsOf(sequence)) Object.DestroyImmediate(step);
                Object.DestroyImmediate(sequence);
                Undo.RevertAllDownToGroup(group);
            }
        }

        private static void Build(string path, Scenario scenario, SequenceNode sequence, ScenarioReport report)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName($"Apply {scenario.name}");
            int group = Undo.GetCurrentGroup();
            if (!sequence)
            {
                sequence = NewSequence(scenario);
                AssetDatabase.CreateAsset(sequence, $"{Folder(path)}/{scenario.name}.asset");
            }

            var scene = ScenarioScene.Open(sequence);
            var root = scene.Runner ? scene.Runner.gameObject : NewRoot(scenario.name);
            using var names = new ScenarioNames(scenario, ScenarioNames.DefaultContainer(scenario, path), false);
            var builder = new ScenarioBuilder(scenario, names, false);
            builder.Build(sequence, root, scene);
            report.errors.AddRange(builder.Errors);
            report.warnings.AddRange(builder.Warnings.Except(report.warnings));

            AssetDatabase.SaveAssetIfDirty(sequence);
            string sequencePath = AssetDatabase.GetAssetPath(sequence);
            AssetDatabase.ImportAsset(sequencePath);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Undo.CollapseUndoOperations(group);
            report.sequence = sequencePath;
            report.sceneObject = Automation.PlaytestTargets.PathOf(root.transform);
            SaveState(path, sequence);
        }

        private static SequenceNode NewSequence(Scenario scenario)
        {
            SequenceNode sequence;
            if (scenario.branching)
            {
                var branching = ScriptableObject.CreateInstance<BranchingSequence>();
                branching.Init();
                sequence = branching;
            }
            else
            {
                var plain = ScriptableObject.CreateInstance<Sequence>();
                plain.Init();
                sequence = plain;
            }

            sequence.name = scenario.name;
            return sequence;
        }

        private static GameObject NewRoot(string name)
        {
            var root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Apply Scenario");
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) Undo.SetTransformParent(root.transform, stage.prefabContentsRoot.transform, false, "Apply Scenario");
            return root;
        }

        /// <summary>Points out things that are allowed but are usually a mistake.</summary>
        private static void Review(Scenario scenario, ScenarioReport report)
        {
            if (scenario.steps.Count == 0) report.errors.Add("There are no steps.");
            if (!scenario.branching)
            {
                foreach (var step in scenario.steps.Where(step => step.links.Count > 0)) report.errors.Add($"Line {step.links[0].line}: 'go' only works in a branching scenario. Start the file with 'branching {scenario.name}'.");
                if (scenario.watch || scenario.entry != null) report.errors.Add("'watch' and 'entry' only work in a branching scenario.");
            }

            foreach (var step in scenario.steps)
            {
                if (step.name.Contains('/')) report.errors.Add($"Line {step.line}: a step name cannot contain /.");
                if (step.waits.Count == 0 && !step.waitAudio && !(scenario.watch && step.links.Any(link => link.check != null)))
                    report.warnings.Add($"Line {step.line}: nothing in this file finishes '{step.name}'. Add a wait, or finish it from your own script.");
                int always = step.links.FindIndex(link => link.check == null);
                if (always >= 0 && always < step.links.Count - 1) report.warnings.Add($"Line {step.links[always + 1].line}: never taken, because the 'go' above it has no condition.");
                if (always < 0 && step.links.Count > 0) report.warnings.Add($"Line {step.line}: when no condition of '{step.name}' holds, the sequence ends. Add a last 'go' without a condition if that is not meant.");
            }

            if (!scenario.branching || scenario.steps.Count == 0) return;
            var reached = new HashSet<string>();
            var open = new Queue<string>();
            open.Enqueue(scenario.entry ?? scenario.steps[0].name);
            while (open.Count > 0)
            {
                string name = open.Dequeue();
                if (!reached.Add(name)) continue;
                foreach (var link in scenario.steps.Where(step => step.name == name).SelectMany(step => step.links))
                    if (link.target != null) open.Enqueue(link.target);
            }

            // Steps behind a missing 'go' cannot be reached either, but naming only the first one shows where it is missing.
            var lost = scenario.steps.Where(step => !reached.Contains(step.name)).ToList();
            var first = lost.Where(step => !lost.Any(other => other != step && other.links.Any(link => link.target == step.name))).ToList();
            foreach (var step in first.Count > 0 ? first : lost)
                report.warnings.Add($"Line {step.line}: no step leads to '{step.name}'. Add 'go {step.name}' to the step before it.");
        }

        #endregion

        #region Updating the file

        /// <summary>Rewrites the file from the scene. Refuses when the file is the source. Comments in the file are lost.</summary>
        public static ScenarioReport Update(string path)
        {
            return Run(path, true, report =>
            {
                var old = Load(path, report.errors);
                if (report.errors.Count > 0) return;
                if (old.source == ScenarioSource.File) throw new InvalidOperationException("This file is the source. Apply it, or make the scene the source first.");
                Rewrite(path, old, report);
            });
        }

        private static void Rewrite(string path, Scenario old, ScenarioReport report)
        {
            var sequence = FindSequence(old, path);
            if (!sequence) throw new InvalidOperationException($"There is no sequence '{old.name}' to read.");
            var state = LoadState(path);
            if (state != null && !string.IsNullOrEmpty(state.scene) && !ScenarioScene.IsOpen(state.scene)) throw new InvalidOperationException($"This file belongs to {state.scene}. Open it first.");

            var notes = new List<string>();
            var read = ScenarioReader.Read(sequence, ScenarioScene.Open(sequence), notes);
            read.source = old.source;
            read.container = old.container;
            read.variables.AddRange(old.variables.Where(variable => read.variables.All(other => other.name != variable.name)));
            read.events.AddRange(old.events.Where(name => !read.events.Contains(name)));

            string before = File.ReadAllText(path);
            string after = ScenarioText.Write(read, notes);
            report.changes.AddRange(Difference(before, after));
            report.warnings.AddRange(notes);
            report.sequence = AssetDatabase.GetAssetPath(sequence);
            WriteFile(path, after);
            SaveState(path, sequence);
        }

        /// <summary>Writes a new file from a sequence that already exists. The scene is its source.</summary>
        public static ScenarioReport Export(SequenceNode sequence, string path)
        {
            return Run(path, true, report =>
            {
                CheckPath(path);
                if (!sequence) throw new ArgumentException("No sequence to read.");
                if (File.Exists(path)) throw new InvalidOperationException($"'{path}' already exists.");
                var notes = new List<string>();
                var scene = ScenarioScene.Open(sequence);
                if (!scene.Runner) report.warnings.Add($"No object in the open scene runs '{sequence.name}', so the file only holds what the asset knows.");
                var read = ScenarioReader.Read(sequence, scene, notes);
                read.source = ScenarioSource.Scene;
                report.warnings.AddRange(notes);
                report.sequence = AssetDatabase.GetAssetPath(sequence);
                ReactiveAssets.EnsureFolder(Folder(path));
                WriteFile(path, ScenarioText.Write(read, notes));
                SaveState(path, sequence);
            });
        }

        /// <summary>Changes which side is right. Turning to the file first brings it up to date with the scene, so nothing is lost.</summary>
        public static ScenarioReport SetSource(string path, ScenarioSource source)
        {
            return Run(path, true, report =>
            {
                var scenario = Load(path, report.errors);
                if (report.errors.Count > 0 || scenario.source == source) return;
                if (source == ScenarioSource.File) Rewrite(path, scenario, report);
                WriteFile(path, ScenarioText.WithSource(File.ReadAllText(path), source));
            });
        }

        /// <summary>Writes the text of a file and imports it. Creates missing folders.</summary>
        public static ScenarioReport Write(string path, string text)
        {
            return Run(path, true, report =>
            {
                CheckPath(path);
                ScenarioText.Parse(text, report.errors);
                if (report.errors.Count > 0) return;
                ReactiveAssets.EnsureFolder(Folder(path));
                WriteFile(path, text);
            });
        }

        #endregion

        #region Files

        private static Scenario Load(string path, List<string> errors)
        {
            CheckPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException($"There is no file '{path}'.");
            if (!AssetImporter.GetAtPath(path)) AssetDatabase.ImportAsset(path);
            return ScenarioText.Parse(File.ReadAllText(path), errors);
        }

        private static void CheckPath(string path)
        {
            bool valid = !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && !path.Contains("..");
            if (!valid) throw new ArgumentException($"'{path}' is not a path like Assets/Story/Boiler{Extension}.");
        }

        private static void WriteFile(string path, string text)
        {
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path);
        }

        private static string Folder(string path) => Path.GetDirectoryName(path)?.Replace('\\', '/');

        private static SequenceNode FindSequence(Scenario scenario, string path)
        {
            string own = $"{Folder(path)}/{scenario.name}.asset";
            var sequence = AssetDatabase.LoadAssetAtPath<SequenceNode>(own);
            if (!sequence && AssetDatabase.LoadMainAssetAtPath(own)) throw new InvalidOperationException($"'{own}' exists but is not a sequence.");
            if (!sequence) sequence = ReactiveAssets.FindExact<SequenceNode>(scenario.name);
            if (sequence && sequence is BranchingSequence != scenario.branching)
                throw new InvalidOperationException($"{AssetDatabase.GetAssetPath(sequence)} is a {sequence.GetType().Name}, but the file describes a {(scenario.branching ? nameof(BranchingSequence) : nameof(Sequence))}. Use another name.");
            return sequence;
        }

        private static State LoadState(string path)
        {
            string data = AssetImporter.GetAtPath(path)?.userData;
            return string.IsNullOrEmpty(data) ? null : JsonUtility.FromJson<State>(data);
        }

        private static void SaveState(string path, SequenceNode sequence)
        {
            var scene = ScenarioScene.Open(sequence);
            string owner = scene.Runner ? OwnerOf(scene.Runner) : null;
            var importer = AssetImporter.GetAtPath(path);
            importer.userData = JsonUtility.ToJson(new State { scene = owner, text = Canonical(ScenarioReader.Read(sequence, scene, new List<string>())) });
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static string OwnerOf(Component component)
        {
            var stage = PrefabStageUtility.GetPrefabStage(component.gameObject);
            return stage != null ? stage.assetPath : component.gameObject.scene.path;
        }

        /// <summary>A scenario as text without the things that may differ while the scene still matches.</summary>
        private static string Canonical(Scenario scenario)
        {
            scenario.source = ScenarioSource.File;
            scenario.container = null;
            scenario.variables.Clear();
            scenario.events.Clear();
            return ScenarioText.Write(scenario);
        }

        /// <summary>Lines that are only in one of two texts, with the step they belong to.</summary>
        internal static List<string> Difference(string before, string after)
        {
            var old = Lines(before);
            var changes = new List<string>();
            foreach (string line in Lines(after))
                if (!old.Remove(line)) changes.Add("+ " + line);
            changes.AddRange(old.Select(line => "- " + line));
            return changes;
        }

        private static List<string> Lines(string text)
        {
            var lines = new List<string>();
            string step = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith("step ", StringComparison.Ordinal)) step = line;
                lines.Add(step == null || line == step ? line : $"{step}: {line}");
            }

            return lines;
        }

        #endregion
    }
}
