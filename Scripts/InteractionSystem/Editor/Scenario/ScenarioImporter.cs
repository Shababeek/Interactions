using System.Collections.Generic;
using System.IO;
using Shababeek.Sequencing;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Lets Unity show scenario files as text assets.</summary>
    [ScriptedImporter(1, "scenario")]
    public class ScenarioImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            string text = File.ReadAllText(context.assetPath);
            var errors = new List<string>();
            ScenarioText.Parse(text, errors);
            foreach (string error in errors) context.LogImportError(error);

            var asset = new TextAsset(text);
            context.AddObjectToAsset("text", asset);
            context.SetMainObject(asset);
        }
    }

    /// <summary>Inspector of a scenario file: which side is the source, and the buttons that bring the two together.</summary>
    [CustomEditor(typeof(ScenarioImporter))]
    public class ScenarioImporterEditor : ScriptedImporterEditor
    {
        private static readonly string[] Sources = { "This File", "The Scene" };

        private ScenarioReport _report;
        private bool _applied;
        private bool _showText;

        protected override bool needsApplyRevert => false;

        private string Path => ((ScenarioImporter)target).assetPath;

        public override void OnInspectorGUI()
        {
            var errors = new List<string>();
            string text = File.ReadAllText(Path);
            var scenario = ScenarioText.Parse(text, errors);

            EditorGUILayout.LabelField(scenario.name ?? "Scenario", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{(scenario.branching ? "Branching sequence" : "Sequence")} with {scenario.steps.Count} steps", EditorStyles.miniLabel);
            foreach (string error in errors) EditorGUILayout.HelpBox(error, MessageType.Error);

            using (new EditorGUI.DisabledScope(errors.Count > 0 || Application.isPlaying))
            {
                DrawSource(scenario);
                DrawActions(scenario);
            }

            if (_report != null) DrawReport();
            EditorGUILayout.Space();
            _showText = EditorGUILayout.Foldout(_showText, "Text", true);
            if (_showText) EditorGUILayout.SelectableLabel(text, EditorStyles.textArea, GUILayout.Height(EditorStyles.textArea.CalcHeight(new GUIContent(text), EditorGUIUtility.currentViewWidth - 40f)));
            ApplyRevertGUI();
        }

        private void DrawSource(Scenario scenario)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Source Of Truth");
            int chosen = GUILayout.Toolbar((int)scenario.source, Sources);
            if (chosen == (int)scenario.source) return;
            var source = (ScenarioSource)chosen;
            if (source == ScenarioSource.File && !EditorUtility.DisplayDialog("Make The File The Source", "The file is first updated from the scene, which removes its comments. After that, edit the file and apply it.", "Continue", "Cancel")) return;
            Show(ScenarioFile.SetSource(Path, source), true);
        }

        private void DrawActions(Scenario scenario)
        {
            EditorGUILayout.Space();
            if (scenario.source == ScenarioSource.Scene)
            {
                if (GUILayout.Button("Update File From Scene", GUILayout.Height(26f))) Show(ScenarioFile.Update(Path), true);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Check", GUILayout.Height(26f))) Show(ScenarioFile.Check(Path), false);
            if (GUILayout.Button("Apply To Scene", GUILayout.Height(26f))) ApplyFile();
            EditorGUILayout.EndHorizontal();
        }

        private void ApplyFile()
        {
            var check = ScenarioFile.Check(Path);
            bool overwrite = false;
            if (check.ok && check.conflict)
            {
                overwrite = EditorUtility.DisplayDialog("Apply Scenario", "The scene or the sequence was changed by hand since this file was last applied:\n\n" + string.Join("\n", check.changes), "Overwrite", "Cancel");
                if (!overwrite)
                {
                    Show(check, false);
                    return;
                }
            }

            Show(check.ok ? ScenarioFile.Apply(Path, overwrite) : check, check.ok);
        }

        private void Show(ScenarioReport report, bool applied)
        {
            _report = report;
            _applied = applied;
            GUIUtility.ExitGUI();
        }

        private void DrawReport()
        {
            EditorGUILayout.Space();
            foreach (string error in _report.errors) EditorGUILayout.HelpBox(error, MessageType.Error);
            foreach (string warning in _report.warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
            if (_report.changes.Count == 0)
            {
                if (_report.ok) EditorGUILayout.LabelField("The file and the scene match.");
                return;
            }

            EditorGUILayout.LabelField(_applied && _report.ok ? "Changed" : "Would Change", EditorStyles.boldLabel);
            foreach (string change in _report.changes) EditorGUILayout.LabelField(change, EditorStyles.wordWrappedMiniLabel);
        }
    }

    /// <summary>Menu items that create scenario files.</summary>
    internal static class ScenarioMenus
    {
        private const string Template =
@"sequence ""New Scenario""
source file
autostart

step Begin
  wait 2 seconds
";

        [MenuItem("Assets/Create/Shababeek/Sequencing/Scenario File")]
        private static void Create()
        {
#if UNITY_6000_5_OR_NEWER
            ProjectWindowUtil.CreateAssetWithTextContent("New Scenario" + ScenarioFile.Extension, Template);
#else
            ProjectWindowUtil.CreateAssetWithContent("New Scenario" + ScenarioFile.Extension, Template);
#endif
        }

        [MenuItem("CONTEXT/SequenceNode/Write Scenario File")]
        private static void Export(MenuCommand command)
        {
            var sequence = (SequenceNode)command.context;
            string path = System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(sequence), ScenarioFile.Extension);
            var report = ScenarioFile.Export(sequence, path);
            if (report.ok) Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
            else EditorUtility.DisplayDialog("Write Scenario File", string.Join("\n", report.errors), "OK");
        }
    }
}
