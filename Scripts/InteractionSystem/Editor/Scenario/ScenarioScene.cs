using System;
using System.Collections.Generic;
using System.Linq;
using Shababeek.Sequencing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Shababeek.Interactions.Editors
{
    /// <summary>The parts of a scene or open prefab that run and react to one sequence.</summary>
    internal sealed class ScenarioScene
    {
        private readonly List<AbstractSequenceAction> _actions = new();
        private readonly List<StepEventListener> _listeners = new();

        /// <summary>The component that runs the sequence. Null when it is not in the scene.</summary>
        public MonoBehaviour Runner { get; }

        private ScenarioScene(IEnumerable<GameObject> roots, SequenceNode sequence)
        {
            var runners = new List<MonoBehaviour>();
            foreach (var root in roots)
            {
                _actions.AddRange(root.GetComponentsInChildren<AbstractSequenceAction>(true));
                _listeners.AddRange(root.GetComponentsInChildren<StepEventListener>(true));
                if (!sequence) continue;
                runners.AddRange(root.GetComponentsInChildren<SequenceBehaviour>(true).Where(runner => runner.sequence == sequence));
                runners.AddRange(root.GetComponentsInChildren<BranchingSequenceBehaviour>(true).Where(runner => runner.sequence == sequence));
            }

            if (runners.Count > 1) throw new InvalidOperationException($"Several objects run '{sequence.name}': {string.Join(", ", runners.Select(runner => runner.name))}. Keep one.");
            Runner = runners.FirstOrDefault();
        }

        /// <summary>Looks through the open prefab, or else through every open scene.</summary>
        public static ScenarioScene Open(SequenceNode sequence) => new(OpenRoots(), sequence);

        /// <summary>Looks only under one object.</summary>
        public static ScenarioScene Under(GameObject root, SequenceNode sequence) => new(new[] { root }, sequence);

        private static IEnumerable<GameObject> OpenRoots()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) return new[] { stage.prefabContentsRoot };
            return Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(scene => scene.isLoaded).SelectMany(scene => scene.GetRootGameObjects());
        }

        /// <summary>Path of the scene or prefab a new scenario object would go into.</summary>
        public static string CurrentPath
        {
            get
            {
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                return stage != null ? stage.assetPath : SceneManager.GetActiveScene().path;
            }
        }

        /// <summary>Whether a scene or prefab is open.</summary>
        public static bool IsOpen(string path)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) return stage.assetPath == path;
            return Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(scene => scene.isLoaded && scene.path == path);
        }

        /// <summary>The actions that can finish a step.</summary>
        public IEnumerable<AbstractSequenceAction> ActionsOf(Step step) => _actions.Where(action => action && action.Step == step);

        /// <summary>The listener entries that react to a step.</summary>
        public IEnumerable<(StepEventListener listener, SerializedProperty entry)> ListenersOf(Step step)
        {
            foreach (var listener in _listeners)
            {
                if (!listener || listener.StepList == null || listener.StepList.All(entry => entry.step != step)) continue;
                var list = new SerializedObject(listener).FindProperty("stepList");
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("step").objectReferenceValue == step) yield return (listener, list.GetArrayElementAtIndex(i));
            }
        }
    }

    /// <summary>A throwaway object in a hidden scene, for trying things out.</summary>
    internal sealed class ScenarioScratch : IDisposable
    {
        private readonly Scene _scene = EditorSceneManager.NewPreviewScene();

        public ScenarioScratch()
        {
            Root = new GameObject("Scratch");
            SceneManager.MoveGameObjectToScene(Root, _scene);
        }

        /// <summary>The object to build on.</summary>
        public GameObject Root { get; }

        public void Dispose() => EditorSceneManager.ClosePreviewScene(_scene);
    }
}
