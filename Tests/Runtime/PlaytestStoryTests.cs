#if UNITY_EDITOR
using NUnit.Framework;
using Shababeek.Diagnostics;
using Shababeek.Interactions.Automation;
using Shababeek.ReactiveVars;
using Shababeek.Sequencing;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    /// <summary>Checks, variable access and the activity journal that playtest scripts use.</summary>
    [TestFixture]
    public class PlaytestStoryTests
    {
        private FloatVariable _power;
        private BoolVariable _open;
        private GameEvent _alarm;
        private int _since;

        [SetUp]
        public void SetUp()
        {
            _power = Create<FloatVariable>("StoryTestPower");
            _open = Create<BoolVariable>("StoryTestOpen");
            _alarm = Create<GameEvent>("StoryTestAlarm");
            ActivityMonitor.StartRecording();
            _since = ActivityMonitor.LastId;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_power);
            Object.DestroyImmediate(_open);
            Object.DestroyImmediate(_alarm);
        }

        [TestCase("var StoryTestPower >= 0.5", true)]
        [TestCase("var StoryTestPower >=0.5", true)]
        [TestCase("var StoryTestPower < 0.5", false)]
        [TestCase("var StoryTestPower is 0.75", true)]
        [TestCase("var StoryTestOpen is true", true)]
        [TestCase("var StoryTestOpen is off", false)]
        [TestCase("var StoryTestMissing is 1", false)]
        public void VariableCondition(string condition, bool expected)
        {
            _power.Value = 0.75f;
            _open.Value = true;

            Assert.AreEqual(expected, Check(condition, out string actual), actual);
        }

        [Test]
        public void EventCondition_CountsOnlySinceTheScriptStarted()
        {
            _alarm.Raise();
            _since = ActivityMonitor.LastId;
            Assert.IsFalse(Check("event StoryTestAlarm raised", out _));

            _alarm.Raise();
            Assert.IsTrue(Check("event StoryTestAlarm raised", out _));
            Assert.IsFalse(Check("event StoryTestAlarm raised 2", out _));
        }

        [Test]
        public void Journal_MergesRapidChangesOfOneVariable()
        {
            for (int i = 1; i <= 10; i++) _power.Value = i;

            var entries = ActivityMonitor.Since(_since).FindAll(entry => entry.Source == _power);
            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual(10, entries[0].Count);
            Assert.AreEqual("1", entries[0].FirstValue);
            Assert.AreEqual("10", entries[0].Value);
        }

        [Test]
        public void TryWrite_ParsesTextForTheVariableType()
        {
            Assert.IsTrue(PlaytestAssets.TryWrite(_power, "0.25", out _));
            Assert.AreEqual(0.25f, _power.Value);
            Assert.IsTrue(PlaytestAssets.TryWrite(_open, "on", out _));
            Assert.IsTrue(_open.Value);
            Assert.IsFalse(PlaytestAssets.TryWrite(_power, "high", out string error));
            StringAssert.Contains("StoryTestPower", error);
        }

        [Test]
        public void StepCondition_FollowsTheSequence()
        {
            var sequence = Create<Sequence>("StoryTestSequence");
            sequence.Init();
            sequence.Steps.Add(Create<Step>("StoryTestSequence-1_PullStoryLever"));
            sequence.Steps.Add(Create<Step>("StoryTestSequence-2_OpenStoryDoor"));
            try
            {
                sequence.Begin();
                Assert.IsTrue(Check("step PullStoryLever is started", out string actual), actual);
                Assert.IsTrue(PlaytestAssets.RunningSequences().Exists(s => s.Node == sequence && s.Index == 0));

                sequence.NextStep();
                Assert.IsTrue(Check("step PullStoryLever is completed", out actual), actual);
                Assert.IsTrue(Check("step OpenStoryDoor is started", out actual), actual);

                sequence.NextStep();
                Assert.IsTrue(Check("sequence StoryTestSequence is completed", out actual), actual);
            }
            finally
            {
                foreach (var step in sequence.Steps) Object.DestroyImmediate(step);
                Object.DestroyImmediate(sequence);
            }
        }

        private bool Check(string condition, out string actual)
        {
            return PlaytestCondition.Parse(condition.Split(' '), _since, Time.unscaledTime).Check(Vector3.zero, out actual);
        }

        private static T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            return asset;
        }
    }
}
#endif
