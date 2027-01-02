using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Shababeek.Interactions.Mcp
{
    /// <summary>Lets a request name the scene it is meant for, so nothing is built in another one that happens to be open.</summary>
    internal static class SceneGuard
    {
        public const string Description = "Name or path of the scene or prefab this is meant for. The request is refused when another one is open";

        /// <summary>Why a request must not run, or null when its scene is the open one or it names none.</summary>
        public static string Problem(JObject request)
        {
            string wanted = (string)request["scene"];
            if (string.IsNullOrEmpty(wanted)) return null;
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            string open = stage != null ? stage.assetPath : SceneManager.GetActiveScene().path;
            bool same = string.Equals(open, wanted, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Path.GetFileNameWithoutExtension(open), Path.GetFileNameWithoutExtension(wanted), StringComparison.OrdinalIgnoreCase) && !wanted.Contains("/");
            return same ? null : $"This is meant for '{wanted}', but '{(string.IsNullOrEmpty(open) ? "an unsaved scene" : open)}' is open. Nothing was changed.";
        }
    }
}
