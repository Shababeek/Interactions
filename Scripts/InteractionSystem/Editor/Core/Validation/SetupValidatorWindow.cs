using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Lists the problems found by the <see cref="SetupValidator"/>, with buttons to select or fix each one.</summary>
    public class SetupValidatorWindow : EditorWindow
    {
        private List<ValidationIssue> _issues;
        private Vector2 _scroll;

        [MenuItem("Shababeek/Setup Validator", priority = 20)]
        public static void Open()
        {
            var window = GetWindow<SetupValidatorWindow>("Setup Validator");
            window.minSize = new Vector2(420f, 240f);
            window.Refresh();
        }

        private void OnEnable() => Refresh();

        private void OnFocus() => Refresh();

        private void Refresh()
        {
            _issues = SetupValidator.Run();
            Repaint();
        }

        private void OnGUI()
        {
            if (_issues == null) Refresh();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int errors = _issues.FindAll(issue => issue.Severity == ValidationSeverity.Error).Count;
                int warnings = _issues.Count - errors;
                GUILayout.Label(_issues.Count == 0 ? "No problems found" : $"{errors} error(s), {warnings} warning(s)", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Check Again", EditorStyles.toolbarButton)) Refresh();
            }

            if (_issues.Count == 0)
            {
                EditorGUILayout.HelpBox("The Config, the open scenes and the collision matrix passed every check.", MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            ValidationIssue applied = null;
            foreach (var issue in _issues)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var type = issue.Severity == ValidationSeverity.Error ? MessageType.Error : MessageType.Warning;
                    EditorGUILayout.HelpBox(issue.Message, type);
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(130f)))
                    {
                        using (new EditorGUI.DisabledScope(issue.Context == null))
                        {
                            if (GUILayout.Button("Select"))
                            {
                                Selection.activeObject = issue.Context;
                                EditorGUIUtility.PingObject(issue.Context);
                            }
                        }

                        if (issue.Fix != null && GUILayout.Button(issue.FixLabel)) applied = issue;
                    }
                }
            }

            EditorGUILayout.EndScrollView();

            if (applied == null) return;
            applied.Fix();
            Refresh();
        }
    }
}
