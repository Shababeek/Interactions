using System.IO;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using Shababeek.Interactions.Editors;
using Shababeek.ReactiveVars.Editors;
using Shababeek.Sequencing;

namespace Shababeek.Interactions.Mcp
{
    /// <summary>MCP tool that reads and writes scenario files. A thin layer over <see cref="ScenarioFile"/>.</summary>
    [McpForUnityTool("shababeek_scenario", Description =
        "Write what happens in an experience as a short text file and build it: variables, events, and a sequence or branching sequence with what each step waits for and does. " +
        "Actions: help (the file format, read it first), list (filter: the scenario files, sequences, variables and events that exist), write (path, text), check (path: problems and what would change), " +
        "apply (path, overwrite: builds or updates the sequence asset and its scene object), update (path: rewrites the file from the scene), " +
        "source (path, source: file or scene, which side is right), export (sequence, path: a file from a sequence that already exists). " +
        "Applying again updates in place. Edit mode only. Never saves the scene.")]
    public static class ScenarioTool
    {
        public class Parameters
        {
            [ToolParameter("help, list, write, check, apply, update, source or export", DefaultValue = "help", Required = false)]
            public string action { get; set; }

            [ToolParameter("The scenario file, such as Assets/Story/Boiler.scenario", Required = false)]
            public string path { get; set; }

            [ToolParameter("write: the whole file", Required = false)]
            public string text { get; set; }

            [ToolParameter("apply: replace changes made by hand since the file was last applied. Ask the user first", Required = false)]
            public bool overwrite { get; set; }

            [ToolParameter("source: file or scene", Required = false)]
            public string source { get; set; }

            [ToolParameter("list: part of a name. Leave out to list everything", Required = false)]
            public string filter { get; set; }

            [ToolParameter("export: name of the sequence asset", Required = false)]
            public string sequence { get; set; }

            [ToolParameter(SceneGuard.Description, Required = false)]
            public string scene { get; set; }
        }

        public static object HandleCommand(JObject @params)
        {
            string action = ((string)@params["action"] ?? "help").ToLowerInvariant();
            string path = (string)@params["path"];
            string wrongScene = SceneGuard.Problem(@params);
            if (wrongScene != null) return new ErrorResponse(wrongScene);
            switch (action)
            {
                case "help": return new SuccessResponse("The scenario file format.", ScenarioText.Help);
                case "list": return new SuccessResponse("What is in the project.", StoryCatalog.List((string)@params["filter"]));
                case "write":
                {
                    var written = ScenarioFile.Write(path, (string)@params["text"]);
                    return Respond(written.ok ? ScenarioFile.Check(path) : written, "Written. This is what applying it would change.");
                }
                case "check": return Respond(ScenarioFile.Check(path), "No errors.");
                case "apply": return Respond(ScenarioFile.Apply(path, (bool?)@params["overwrite"] ?? false), "Applied. The scene is not saved.");
                case "update":
                {
                    var updated = ScenarioFile.Update(path);
                    return Respond(updated, updated.ok ? File.ReadAllText(path) : null);
                }
                case "source":
                    if (!System.Enum.TryParse((string)@params["source"], true, out ScenarioSource source)) return new ErrorResponse("source is file or scene.");
                    return Respond(ScenarioFile.SetSource(path, source), $"The {source.ToString().ToLowerInvariant()} is now the source.");
                case "export": return Export((string)@params["sequence"], path);
                default: return new ErrorResponse($"Unknown action '{action}'. Use help, list, write, check, apply, update, source or export.");
            }
        }

        private static object Export(string name, string path)
        {
            try
            {
                var sequence = string.IsNullOrEmpty(name) ? null : ReactiveAssets.FindExact<SequenceNode>(name);
                var exported = ScenarioFile.Export(sequence, path);
                return Respond(exported, exported.ok ? File.ReadAllText(path) : null);
            }
            catch (System.InvalidOperationException problem)
            {
                return new ErrorResponse(problem.Message);
            }
        }

        private static object Respond(ScenarioReport report, string message)
        {
            if (!report.ok) return new ErrorResponse(string.Join("\n", report.errors), report);
            return new SuccessResponse(report.warnings.Count == 0 ? message : $"{message} {report.warnings.Count} warning(s), see warnings.", report);
        }
    }
}
