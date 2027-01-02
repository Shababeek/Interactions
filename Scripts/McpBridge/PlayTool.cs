using System;
using System.Threading.Tasks;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using Shababeek.Interactions.Automation;
using UnityEngine;

namespace Shababeek.Interactions.Mcp
{
    /// <summary>MCP tool that plays the open scene through the VR hands. A thin layer over <see cref="Playtest"/>.</summary>
    [McpForUnityTool("shababeek_play", Description =
        "Play the running Unity scene with the VR hands and check what happened. Needs play mode. " +
        "Actions: help (command list), describe (what is near the player), run (script of hand commands and checks), " +
        "status, journal (what happened since an id), variables, sequences, screenshot, abort, stop.")]
    public static class PlayTool
    {
        private const float DefaultWait = 20f;
        private const float LongestWait = 50f;

        public class Parameters
        {
            [ToolParameter("help, describe, run, status, journal, variables, sequences, screenshot, abort or stop")]
            public string action { get; set; }

            [ToolParameter("run: commands separated by new lines or ';', e.g. 'grab right Lever; expect Lever is held'", Required = false)]
            public string script { get; set; }

            [ToolParameter("run: keep going after a failed step", Required = false)]
            public bool? continue_on_fail { get; set; }

            [ToolParameter("run: seconds to wait for the result before returning, 20 by default, 50 at most. Poll with status after that", Required = false)]
            public float? wait { get; set; }

            [ToolParameter("status: run id, the latest by default. journal: only entries after this id", Required = false)]
            public int? id { get; set; }

            [ToolParameter("describe: radius around the head in metres, 1.5 by default", Required = false)]
            public float? radius { get; set; }

            [ToolParameter("variables: part of a name or file. screenshot: file name", Required = false)]
            public string name { get; set; }
        }

        public static async Task<object> HandleCommand(JObject @params)
        {
            var request = @params.ToObject<Parameters>();
            string action = (request.action ?? string.Empty).ToLowerInvariant();
            if (action == "help") return new SuccessResponse(Playtest.Help);
            if (!Application.isPlaying) return new ErrorResponse("Enter play mode first.");

            switch (action)
            {
                case "describe": return Respond(Playtest.Describe(request.radius ?? 1.5f));
                case "run": return await Run(request);
                case "status": return Respond(Playtest.Status(request.id ?? -1));
                case "journal": return Respond(Playtest.Journal(request.id ?? 0));
                case "variables": return Respond(Playtest.Variables(request.name));
                case "sequences": return Respond(Playtest.Sequences());
                case "screenshot": return new SuccessResponse("Saved at the end of this frame.", new { path = Playtest.Screenshot(request.name) });
                case "abort": return Respond(Playtest.Abort());
                case "stop": return Respond(Playtest.Stop());
                default: return new ErrorResponse($"Unknown action '{request.action}'. Use action 'help'.");
            }
        }

        private static async Task<object> Run(Parameters request)
        {
            var queued = JObject.Parse(Playtest.Run(request.script, request.continue_on_fail ?? false));
            if (!(bool)queued["ok"]) return new ErrorResponse((string)queued["error"]);

            int runId = (int)queued["runId"];
            float deadline = Time.realtimeSinceStartup + Mathf.Clamp(request.wait ?? DefaultWait, 0f, LongestWait);
            while (true)
            {
                var status = JObject.Parse(Playtest.Status(runId));
                string state = (string)status["state"];
                if (state != "queued" && state != "running") return new SuccessResponse($"Run {runId} {state}.", status);
                if (!Application.isPlaying) return new ErrorResponse("Play mode ended during the run.", status);
                if (Time.realtimeSinceStartup >= deadline)
                    return new SuccessResponse($"Run {runId} is still {state}. Call status with id {runId}.", status);
                await Task.Delay(100);
            }
        }

        private static object Respond(string json)
        {
            var data = JObject.Parse(json);
            bool failed = data.TryGetValue("ok", StringComparison.Ordinal, out var ok) && !(bool)ok;
            return failed ? new ErrorResponse((string)data["error"]) : (object)new SuccessResponse("ok", data);
        }
    }
}
