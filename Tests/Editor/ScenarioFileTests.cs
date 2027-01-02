using System.Linq;
using NUnit.Framework;
using Shababeek.Interactions.Editors;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using Shababeek.Sequencing.Editors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    public class ScenarioFileTests
    {
        private const string Folder = "Assets/ScenarioFileTests";
        private const string Path = Folder + "/TestBoiler.scenario";
        private const string ScenePath = Folder + "/Scene.unity";

        private const string Text = @"branching TestBoiler
source file
autostart

float TestPressure = 0.25
bool TestValveOpen
event TestAlarm

step Open
  on start set TestValveOpen = true
  on start hide TestLamp
  wait TestPressure > 0.8
  wait 30 seconds
  go Burst if TestPressure > 0.8 raise TestAlarm
  go Done

step Burst
  wait event TestAlarm
  on finish call TestLamp Light.intensity 2.5

step Done
  wait 0 seconds
";

        private string _sceneBefore;

        [SetUp]
        public void SetUp()
        {
            // These tests open a scene of their own, which must never throw away someone's unsaved work.
            // The test runner works in an unnamed scene of its own, which other tests leave changed.
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var open = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (open.isDirty && !string.IsNullOrEmpty(open.path)) Assert.Ignore("The open scene has unsaved changes.");
            }

            _sceneBefore = EditorSceneManager.GetActiveScene().path;
            AssetDatabase.CreateFolder("Assets", "ScenarioFileTests");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("TestLamp", typeof(Light));
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        [TearDown]
        public void TearDown()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) return;
            if (string.IsNullOrEmpty(_sceneBefore)) EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            else EditorSceneManager.OpenScene(_sceneBefore);
            AssetDatabase.DeleteAsset(Folder);
        }

        private static void Write(string text) => AssertOk(ScenarioFile.Write(Path, text));

        private static ScenarioReport AssertOk(ScenarioReport report)
        {
            Assert.IsTrue(report.ok, string.Join("\n", report.errors));
            return report;
        }

        private static BranchingSequence Sequence => AssetDatabase.LoadAssetAtPath<BranchingSequence>(Folder + "/TestBoiler.asset");

        [Test]
        public void Check_changes_nothing()
        {
            Write(Text);
            var report = AssertOk(ScenarioFile.Check(Path));
            Assert.IsNotEmpty(report.changes);
            Assert.IsNull(Sequence);
            Assert.IsNull(GameObject.Find("TestBoiler"));
            Assert.IsEmpty(AssetDatabase.FindAssets("TestPressure"));
        }

        [Test]
        public void Apply_builds_steps_links_waits_and_effects()
        {
            Write(Text);
            AssertOk(ScenarioFile.Apply(Path));

            var sequence = Sequence;
            CollectionAssert.AreEqual(new[] { "Open", "Burst", "Done" }, sequence.AllSteps.Select(StepNames.Short));
            Assert.AreEqual(sequence.AllSteps[0], sequence.EntryStep);
            var links = sequence.TransitionGroups.Single().transitions;
            Assert.AreEqual(sequence.AllSteps[1], links[0].TargetStep);
            Assert.AreEqual("TestAlarm", links[0].TransitionEvent.name);
            Assert.AreEqual(ComparisonType.GreaterThan, links[0].Condition.Comparison);
            Assert.IsNull(links[1].Condition.Variable);

            var root = GameObject.Find("TestBoiler");
            Assert.IsTrue(root.GetComponent<BranchingSequenceBehaviour>().StartOnAwake);
            var open = root.transform.Find("Open");
            Assert.AreEqual(sequence.AllSteps[0], open.GetComponent<ConditionAction>().Step);
            Assert.AreEqual(1, open.GetComponents<TimerAction>().Length);
            Assert.AreEqual(2, open.GetComponent<StepEventListener>().StepList[0].onStepStarted.GetPersistentEventCount());
            Assert.AreEqual("set_intensity", root.transform.Find("Burst").GetComponent<StepEventListener>().StepList[0].onStepCompleted.GetPersistentMethodName(0));

            var container = AssetDatabase.LoadAssetAtPath<VariableContainer>(Folder + "/TestBoiler Variables.asset");
            Assert.AreEqual(0.25f, container.GetVariable<FloatVariable>("TestPressure").Value);
        }

        [Test]
        public void Applying_twice_changes_nothing_and_keeps_references()
        {
            Write(Text);
            AssertOk(ScenarioFile.Apply(Path));
            var step = Sequence.AllSteps[1];
            var timer = Object.FindAnyObjectByType<TimerAction>();

            var check = AssertOk(ScenarioFile.Check(Path));
            Assert.IsEmpty(check.changes);
            Assert.IsFalse(check.conflict);
            AssertOk(ScenarioFile.Apply(Path));
            Assert.AreSame(step, Sequence.AllSteps[1]);
            Assert.IsTrue(timer);
        }

        [Test]
        public void Editing_the_file_updates_in_place_and_removes_what_is_gone()
        {
            Write(Text);
            AssertOk(ScenarioFile.Apply(Path));
            var burst = Sequence.AllSteps[1];

            Write(Text.Replace("step Burst", "step Explode was Burst").Replace("go Burst", "go Explode").Replace("  wait 30 seconds\n", ""));
            AssertOk(ScenarioFile.Apply(Path));

            Assert.AreSame(burst, Sequence.AllSteps[1]);
            Assert.AreEqual("Explode", StepNames.Short(burst));
            var root = GameObject.Find("TestBoiler").transform;
            Assert.IsNotNull(root.Find("Explode"));
            Assert.IsNull(root.Find("Burst"));
            Assert.IsNull(root.Find("Open").GetComponent<TimerAction>());
        }

        [Test]
        public void Hand_edits_are_not_overwritten_without_asking()
        {
            Write(Text);
            AssertOk(ScenarioFile.Apply(Path));
            InteractableBuilder.Set(GameObject.Find("TestBoiler").transform.Find("Open").GetComponent<TimerAction>(), ("time", 5f));

            var refused = ScenarioFile.Apply(Path);
            Assert.IsFalse(refused.ok);
            Assert.IsTrue(refused.conflict);
            CollectionAssert.Contains(refused.changes, "- step Open: wait 5 seconds");
            AssertOk(ScenarioFile.Apply(Path, true));
            Assert.IsEmpty(AssertOk(ScenarioFile.Check(Path)).changes);
        }

        [Test]
        public void The_scene_can_be_the_source()
        {
            Write(Text);
            AssertOk(ScenarioFile.Apply(Path));
            AssertOk(ScenarioFile.SetSource(Path, ScenarioSource.Scene));
            InteractableBuilder.Set(GameObject.Find("TestBoiler").transform.Find("Open").GetComponent<TimerAction>(), ("time", 5f));

            Assert.IsFalse(ScenarioFile.Apply(Path).ok);
            AssertOk(ScenarioFile.Update(Path));
            StringAssert.Contains("wait 5 seconds", System.IO.File.ReadAllText(Path));

            AssertOk(ScenarioFile.SetSource(Path, ScenarioSource.File));
            Assert.IsEmpty(AssertOk(ScenarioFile.Check(Path)).changes);
        }

        [Test]
        public void A_hand_made_sequence_is_not_taken_over_silently()
        {
            var sequence = ScriptableObject.CreateInstance<BranchingSequence>();
            sequence.Init();
            AssetDatabase.CreateAsset(sequence, Folder + "/TestBoiler.asset");
            Write(Text);
            Assert.IsFalse(ScenarioFile.Apply(Path).ok);
        }

        [Test]
        public void Problems_are_found_before_anything_is_built()
        {
            Write(Text.Replace("TestLamp", "NoSuchLamp").Replace("go Done", "go Nowhere"));
            var report = ScenarioFile.Apply(Path);
            Assert.AreEqual(3, report.errors.Count, string.Join("\n", report.errors));
            StringAssert.StartsWith("Line ", report.errors[0]);
            Assert.IsNull(Sequence);
        }
    }
}
