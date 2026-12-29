#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Shababeek.Interactions.Automation;
using Shababeek.Interactions.Core;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shababeek.Interactions.Tests
{
    /// <summary>
    /// Smoke tests for the scripted playtest driver: a bare rig with real trigger interactors
    /// reaches for an interactable and selects it through scripted input.
    /// </summary>
    [TestFixture]
    public class PlaytestDriverTests
    {
        private sealed class Outcome
        {
            public bool Done;
            public PlaytestResult Result;
        }

        private GameObject _rigObject;
        private GameObject _targetObject;
        private Config _config;
        private PlaytestDriver _driver;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<Config>();

            _rigObject = new GameObject("PlaytestRig");
            _rigObject.SetActive(false);
            _rigObject.transform.position = new Vector3(0f, 200f, 0f);

            var cameraObject = new GameObject("Head");
            cameraObject.transform.SetParent(_rigObject.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            var camera = cameraObject.AddComponent<Camera>();

            var leftPivot = CreateChild("LeftPivot", new Vector3(-0.2f, 0.9f, 0.3f));
            var rightPivot = CreateChild("RightPivot", new Vector3(0.2f, 0.9f, 0.3f));

            var rig = _rigObject.AddComponent<CameraRig>();
            SetPrivate(rig, "config", _config);
            SetPrivate(rig, "initializeHands", false);
            SetPrivate(rig, "initializeLayers", false);
            SetPrivate(rig, "alignRigForwardOnTracking", false);
            SetPrivate(rig, "leftHandPivot", leftPivot);
            SetPrivate(rig, "rightHandPivot", rightPivot);
            SetPrivate(rig, "xrCamera", camera);

            CreateHand(HandIdentifier.Left, leftPivot);
            CreateHand(HandIdentifier.Right, rightPivot);

            _rigObject.SetActive(true);
            _driver = PlaytestDriver.Attach(rig);
        }

        [TearDown]
        public void TearDown()
        {
            if (_driver != null) _driver.End();
            if (_rigObject != null) Object.Destroy(_rigObject);
            if (_targetObject != null) Object.Destroy(_targetObject);
            if (_config != null) Object.Destroy(_config);
        }

        [UnityTest]
        public IEnumerator Grab_ThenRelease_GoesThroughTheRealInteractor()
        {
            Assert.IsTrue(_driver.Begin(out var error), error);
            var target = CreateTarget(new Vector3(0.15f, 1.0f, 0.5f));
            yield return null;

            var grab = new Outcome();
            Capture(_driver.Grab(HandIdentifier.Right, target), grab);
            yield return WaitFor(grab);

            Assert.IsTrue(grab.Result.Ok, grab.Result.Message);
            Assert.IsTrue(target.IsSelected);
            Assert.AreEqual(HandIdentifier.Right, target.CurrentInteractor.HandIdentifier);

            var release = new Outcome();
            Capture(_driver.Release(HandIdentifier.Right), release);
            yield return WaitFor(release);

            Assert.IsTrue(release.Result.Ok, release.Result.Message);
            Assert.IsFalse(target.IsSelected);
        }

        [UnityTest]
        public IEnumerator Grab_BeyondReach_FailsWithoutMoving()
        {
            Assert.IsTrue(_driver.Begin(out var error), error);
            var target = CreateTarget(new Vector3(0f, 1.0f, 3f));
            yield return null;

            var grab = new Outcome();
            Capture(_driver.Grab(HandIdentifier.Left, target), grab);
            yield return WaitFor(grab);

            Assert.IsFalse(grab.Result.Ok);
            StringAssert.Contains("out of reach", grab.Result.Message);
            Assert.IsFalse(target.IsSelected);
        }

        [UnityTest]
        public IEnumerator End_RestoresTheLiveProvider()
        {
            var live = _config[HandIdentifier.Left];
            Assert.IsTrue(_driver.Begin(out var error), error);
            Assert.IsInstanceOf<ScriptedHandInputProvider>(_config[HandIdentifier.Left]);
            yield return null;

            _driver.End();

            Assert.AreSame(live, _config[HandIdentifier.Left]);
        }

        private Transform CreateChild(string name, Vector3 localPosition)
        {
            var child = new GameObject(name);
            child.transform.SetParent(_rigObject.transform, false);
            child.transform.localPosition = localPosition;
            return child.transform;
        }

        private void CreateHand(HandIdentifier id, Transform pivot)
        {
            var handObject = new GameObject($"Hand_{id}");
            handObject.SetActive(false);
            handObject.transform.SetParent(_rigObject.transform, false);
            handObject.transform.SetPositionAndRotation(pivot.position, pivot.rotation);
            var hand = handObject.AddComponent<Hand>();
            hand.HandIdentifier = id;
            hand.Config = _config;
            handObject.AddComponent<TriggerInteractor>();
            handObject.AddComponent<KinematicHandFollower>().Target = pivot;
            handObject.SetActive(true);
        }

        private TestInteractable CreateTarget(Vector3 rigLocalPosition)
        {
            _targetObject = new GameObject("PlaytestTarget");
            _targetObject.transform.position = _rigObject.transform.TransformPoint(rigLocalPosition);
            _targetObject.AddComponent<SphereCollider>().radius = 0.04f;
            return _targetObject.AddComponent<TestInteractable>();
        }

        private static async void Capture(Awaitable<PlaytestResult> action, Outcome outcome)
        {
            outcome.Result = await action;
            outcome.Done = true;
        }

        private static IEnumerator WaitFor(Outcome outcome)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!outcome.Done && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(outcome.Done, "the playtest action never finished");
        }

        private static void SetPrivate(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"field '{fieldName}' not found");
            field.SetValue(target, value);
        }
    }
}
#endif
