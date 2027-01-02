using System.Collections.Generic;
using System.IO;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using Shababeek.Interactions.Editors;

namespace Shababeek.Interactions.Mcp
{
    /// <summary>MCP tool that makes hand poses and grips and answers with pictures. A thin layer over <see cref="PoseAuthoring"/>.</summary>
    [McpForUnityTool("shababeek_pose", Description =
        "Make custom VR hand poses and set how hands hold objects, in edit mode. Every answer has one picture with several views; look at it, correct, and repeat. " +
        "action 'list' (target optional) shows the poses, and how an object is held. " +
        "action 'pose' edits a custom pose: {name, from, fingers:{index:{knuckle,middle,tip,spread,twist}}, open_fingers, save, hand, hand_data}. " +
        "Angles are free and in degrees: 0 is a straight joint, positive closes, negative bends backwards (open wider than relaxed); spread is sideways, positive away from the middle finger. " +
        "joints:[[bend,side,twist] x3] sets every joint in full, and curl 0..1 is a quick start between relaxed and fist. 'all' sets every finger. Nothing is kept until save is true. " +
        "action 'grip' edits an object: {target, hand, pose, position, rotation, move, turn, fingers:{index:0.6 | [0,0.6] | \"free\"}, fit, mirror, point}. " +
        "fit closes each finger until it touches; the answer says which fingers touch, stop short or go in. " +
        "Both take views (top, bottom, front, back, left, right, corner; top, front, right by default) and size. The scene is never saved.")]
    public static class PoseTool
    {
        public class Parameters
        {
            [ToolParameter("list, pose or grip")]
            public string action { get; set; }

            [ToolParameter("The pose or grip, as described for the action. Example: {\"target\":\"Mug\",\"hand\":\"right\",\"pose\":\"Cylinder\",\"position\":[0.06,0,0],\"fit\":true,\"mirror\":true}", Required = false)]
            public object request { get; set; }

            [ToolParameter("Send the picture inside the answer as base64 too, for agents that cannot open files", Required = false)]
            public bool? inline_image { get; set; }

            [ToolParameter(SceneGuard.Description, Required = false)]
            public string scene { get; set; }
        }

        public static object HandleCommand(JObject @params)
        {
            string wrongScene = SceneGuard.Problem(@params);
            if (wrongScene != null) return new ErrorResponse(wrongScene);
            var request = @params["request"];
            if (request != null && request.Type == JTokenType.String) request = JToken.Parse((string)request);
            var body = request as JObject ?? new JObject();

            PoseReport report;
            switch (((string)@params["action"] ?? string.Empty).ToLowerInvariant())
            {
                case "list":
                    report = PoseAuthoring.Describe((string)body["target"], (string)body["hand_data"]);
                    break;
                case "pose":
                    if (Unknown<PoseRequest>(body) is { } unknownPose) return unknownPose;
                    report = PoseAuthoring.Pose(body.ToObject<PoseRequest>());
                    break;
                case "grip":
                    if (Unknown<GripRequest>(body) is { } unknownGrip) return unknownGrip;
                    ExpandLimits(body["fingers"] as JObject);
                    report = PoseAuthoring.Grip(body.ToObject<GripRequest>());
                    break;
                default:
                    return new ErrorResponse("action must be list, pose or grip.");
            }

            if (!report.ok) return new ErrorResponse(report.error);
            var data = JObject.FromObject(report);
            if ((bool?)@params["inline_image"] == true && report.image != null)
                data["imageBase64"] = System.Convert.ToBase64String(File.ReadAllBytes(report.image));
            return new SuccessResponse("ok", data);
        }

        // Short forms: 0.6 holds a finger there, [0, 0.6] gives it a range, "free" removes the limit.
        private static void ExpandLimits(JObject fingers)
        {
            if (fingers == null) return;
            foreach (var property in new List<JProperty>(fingers.Properties()))
            {
                switch (property.Value.Type)
                {
                    case JTokenType.Integer:
                    case JTokenType.Float:
                        property.Value = new JObject { ["value"] = property.Value };
                        break;
                    case JTokenType.Array when property.Value is JArray { Count: 2 } range:
                        property.Value = new JObject { ["min"] = range[0], ["max"] = range[1] };
                        break;
                    case JTokenType.String when (string)property.Value == "free":
                        property.Value = new JObject { ["free"] = true };
                        break;
                }
            }
        }

        // A misspelled field would otherwise be ignored without a word.
        private static object Unknown<T>(JObject body)
        {
            foreach (var property in body.Properties())
                if (typeof(T).GetField(property.Name) == null) return new ErrorResponse($"Unknown field '{property.Name}'. Use: {string.Join(", ", System.Array.ConvertAll(typeof(T).GetFields(), field => field.Name))}.");
            return null;
        }
    }
}
