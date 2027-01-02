using System.Collections.Generic;
using System.Linq;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shababeek.Interactions.Automation;
using Shababeek.Interactions.Editors;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Mcp
{
    /// <summary>MCP tool that builds and checks interactables in edit mode. A thin layer over <see cref="InteractableBuilder"/>.</summary>
    [McpForUnityTool("shababeek_build", Description =
        "Build or update VR interactables in the open scene or prefab, in edit mode. Never saves the scene. " +
        "action 'build' takes items, one or a list of: {type, name, target, part, parent, position, rotation, axis, pivot, min, max, distance, " +
        "steps, start, sweep, wrap, turns, returns, locked, hands, button, kinematic, throwable, label, depth, radius, output, container}. " +
        "Only type is required. part is the piece that moves; leave target empty to wrap it, or both empty for a simple shape. " +
        "Angles are degrees from the rest pose, distances are metres. output is the variable (or, for a button, the event) it writes, created when missing. " +
        "Building again on the same target updates it. " +
        "action 'list' shows what is already in the scene: path, settings (ready to change and build again) and the variables, events and calls it is connected to; narrow it with filter and type. " +
        "action 'types' lists the types, action 'validate' checks the project and open scenes.")]
    public static class BuildTool
    {
        public class Parameters
        {
            [ToolParameter("build, list, types or validate", DefaultValue = "build", Required = false)]
            public string action { get; set; }

            [ToolParameter("build: one item or a list of items. Example: [{\"type\":\"lever\",\"target\":\"Console\",\"part\":\"Arm\",\"axis\":\"x\",\"min\":0,\"max\":60,\"output\":\"Throttle\"}]", Required = false)]
            public object items { get; set; }

            [ToolParameter("list: part of a path, variable or event name", Required = false)]
            public string filter { get; set; }

            [ToolParameter("list: only this type", Required = false)]
            public string type { get; set; }

            [ToolParameter("list: how many to leave out from the start, for the next page", Required = false)]
            public int? skip { get; set; }

            [ToolParameter("list: how many to return, 40 by default", Required = false)]
            public int? max { get; set; }

            [ToolParameter(SceneGuard.Description, Required = false)]
            public string scene { get; set; }
        }

        public static object HandleCommand(JObject @params)
        {
            string action = ((string)@params["action"] ?? "build").ToLowerInvariant();
            string wrongScene = SceneGuard.Problem(@params);
            if (wrongScene != null) return new ErrorResponse(wrongScene);
            switch (action)
            {
                case "types": return new SuccessResponse("Interactable types.", InteractableBuilder.Types);
                case "list": return List(@params);
                case "validate": return Validate();
                case "build": return Build(@params["items"]);
                default: return new ErrorResponse($"Unknown action '{action}'. Use build, list, types or validate.");
            }
        }

        private static object Build(JToken items)
        {
            if (items != null && items.Type == JTokenType.String) items = JToken.Parse((string)items);
            if (items == null || !items.HasValues) return new ErrorResponse("items is empty.");

            var list = items is JArray array ? array : new JArray(items);
            var results = new List<BuildResult>();
            int failed = 0;
            string problem = null;
            foreach (var item in list)
            {
                // A misspelled field would otherwise be ignored without a word.
                var unknown = UnknownField(item as JObject);
                var result = unknown == null
                    ? InteractableBuilder.Build(item.ToObject<InteractableSpec>())
                    : new BuildResult { error = unknown };
                results.Add(result);
                if (result.ok) continue;
                failed++;
                problem ??= result.error;
            }

            return failed == 0
                ? new SuccessResponse($"Built {results.Count}. The scene is not saved.", results)
                : (object)new ErrorResponse($"{failed} of {results.Count} failed: {problem}{(failed < results.Count ? " The others are in the scene, which is not saved." : string.Empty)}", results);
        }

        private static string UnknownField(JObject item)
        {
            if (item == null) return "Each item must be an object.";
            foreach (var property in item.Properties())
                if (typeof(InteractableSpec).GetField(property.Name) == null) return $"Unknown field '{property.Name}'. Use: {string.Join(", ", typeof(InteractableSpec).GetFields().Select(field => field.Name))}.";
            return null;
        }

        private static object List(JObject @params)
        {
            int skip = (int?)@params["skip"] ?? 0;
            var page = SceneInventory.List((string)@params["filter"], (string)@params["type"], skip, (int?)@params["max"] ?? 40);
            // Settings that are not set would be most of the answer.
            var compact = JsonSerializer.Create(new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore, DefaultValueHandling = DefaultValueHandling.Ignore });
            string rest = page.total > skip + page.entries.Count ? $" Use skip {skip + page.entries.Count} for more." : string.Empty;
            return new SuccessResponse($"{page.entries.Count} of {page.total}.{rest}", JArray.FromObject(page.entries, compact));
        }

        // The same problem on many objects is one entry, with the objects it is on.
        private static object Validate()
        {
            var found = SetupValidator.Run();
            var grouped = found.GroupBy(issue => (issue.Severity, issue.Message, issue.FixLabel)).Select(group => new
            {
                severity = group.Key.Severity.ToString(),
                message = group.Key.Message,
                fix = group.Key.FixLabel,
                where = group.Select(issue => PlaceOf(issue.Context)).Where(place => place != null).ToArray()
            }).ToArray();
            return new SuccessResponse($"{found.Count} problem(s).", grouped);
        }

        private static string PlaceOf(Object context)
        {
            switch (context)
            {
                case Component component when component.gameObject.scene.IsValid(): return PlaytestTargets.PathOf(component.transform);
                case GameObject item when item.scene.IsValid(): return PlaytestTargets.PathOf(item.transform);
                default: return context ? AssetDatabase.GetAssetPath(context) : null;
            }
        }
    }
}
