using System.Collections.Generic;
using NUnit.Framework;
using Shababeek.Interactions.Core;
using Shababeek.Interactions.Editors;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    [TestFixture]
    public class SetupValidatorTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created)
                if (created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        private GameObject NewObject(string name)
        {
            var created = new GameObject(name);
            _created.Add(created);
            return created;
        }

        private static ValidationIssue IssueFor(List<ValidationIssue> issues, Object context)
        {
            return issues.Find(issue => issue.Context == context);
        }

        [Test]
        public void AnInteractableWithoutACollider_IsAWarning()
        {
            var grabable = NewObject("NoCollider").AddComponent<Grabable>();
            var issues = new List<ValidationIssue>();

            SetupValidator.CheckScene(null, issues);

            var issue = IssueFor(issues, grabable);
            Assert.IsNotNull(issue);
            Assert.AreEqual(ValidationSeverity.Warning, issue.Severity);
        }

        [Test]
        public void AnInteractableWithAColliderOnAChild_Passes()
        {
            var host = NewObject("WithCollider");
            var child = new GameObject("Shape");
            child.transform.SetParent(host.transform);
            child.AddComponent<BoxCollider>();
            var grabable = host.AddComponent<Grabable>();
            var issues = new List<ValidationIssue>();

            SetupValidator.CheckScene(null, issues);

            Assert.IsNull(IssueFor(issues, grabable));
        }

        [Test]
        public void ASocketWithoutACollider_IsAWarning()
        {
            var socket = NewObject("Socket").AddComponent<Socket>();
            var issues = new List<ValidationIssue>();

            SetupValidator.CheckScene(null, issues);

            var issue = IssueFor(issues, socket);
            Assert.IsNotNull(issue);
            Assert.AreEqual(ValidationSeverity.Warning, issue.Severity);
        }

        [Test]
        public void TeleportWithNoLayers_IsAWarning()
        {
            var teleport = NewObject("Teleport").AddComponent<TeleportLocomotion>();
            var serialized = new UnityEditor.SerializedObject(teleport);
            serialized.FindProperty("teleportLayers").intValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var issues = new List<ValidationIssue>();

            SetupValidator.CheckScene(null, issues);

            Assert.IsNotNull(IssueFor(issues, teleport));
        }

        [Test]
        public void AnEmptyConfig_ReportsItsLayersAndHandData()
        {
            var config = ScriptableObject.CreateInstance<Config>();
            _created.Add(config);
            var issues = new List<ValidationIssue>();

            SetupValidator.CheckConfig(config, issues);

            Assert.IsTrue(issues.Exists(issue => issue.Message.Contains("Left Hand layer")));
            Assert.IsTrue(issues.Exists(issue => issue.Message.Contains("Hand Data")));
            Assert.IsTrue(issues.TrueForAll(issue => issue.Context == config));
        }
    }
}
