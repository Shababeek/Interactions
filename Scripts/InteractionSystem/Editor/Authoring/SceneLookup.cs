using System;
using System.Collections.Generic;
using Shababeek.Interactions.Automation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shababeek.Interactions.Editors
{
    /// <summary>Finds objects by name or path in the open prefab, or else in the open scenes. Inactive objects count.</summary>
    public static class SceneLookup
    {
        /// <summary>
        /// Finds one object by hierarchy path, end of a path, or name. Throws when nothing matches or when
        /// several objects match equally well, so a tool never changes the wrong one.
        /// </summary>
        public static Transform Find(string token, Transform under = null)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("No object named.");

            var exact = new List<Transform>();
            var byPath = new List<Transform>();
            var byName = new List<Transform>();
            foreach (var candidate in All(under))
            {
                string path = PlaytestTargets.PathOf(candidate);
                if (path == token) exact.Add(candidate);
                else if (path.EndsWith("/" + token, StringComparison.Ordinal)) byPath.Add(candidate);
                else if (string.Equals(candidate.name, token, StringComparison.OrdinalIgnoreCase)) byName.Add(candidate);
            }

            var matches = exact.Count > 0 ? exact : byPath.Count > 0 ? byPath : byName;
            if (matches.Count == 1) return matches[0];
            if (matches.Count == 0) throw new InvalidOperationException($"No object named '{token}'{(under ? $" under '{under.name}'" : " in the open scenes")}.");
            var paths = matches.GetRange(0, Mathf.Min(5, matches.Count)).ConvertAll(PlaytestTargets.PathOf);
            throw new InvalidOperationException($"{matches.Count} objects match '{token}': {string.Join(", ", paths)}. Use a longer path.");
        }

        /// <summary>Every component of a kind in the open prefab, or else in the open scenes. Inactive objects count.</summary>
        public static IEnumerable<T> Components<T>() where T : Component
        {
            foreach (var root in Roots(null))
                foreach (var component in root.GetComponentsInChildren<T>(true))
                    if (component) yield return component;
        }

        private static IEnumerable<Transform> All(Transform under)
        {
            foreach (var root in Roots(under))
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    yield return child;
        }

        private static IEnumerable<GameObject> Roots(Transform under)
        {
            if (under)
            {
                yield return under.gameObject;
                yield break;
            }

            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                yield return stage.prefabContentsRoot;
                yield break;
            }

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects()) yield return root;
            }
        }
    }
}
