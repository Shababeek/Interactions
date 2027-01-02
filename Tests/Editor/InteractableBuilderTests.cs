using System.Collections.Generic;
using NUnit.Framework;
using Shababeek.Interactions.Editors;
using Shababeek.ReactiveVars;
using UnityEditor;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    [TestFixture]
    public class InteractableBuilderTests
    {
        private const string Container = "Assets/InteractableBuilderTests.asset";
        private readonly List<GameObject> _created = new();
        private int _undoGroup;

        [SetUp]
        public void SetUp()
        {
            Undo.IncrementCurrentGroup();
            _undoGroup = Undo.GetCurrentGroup();
        }

        [TearDown]
        public void TearDown()
        {
            // The test runner undoes everything once it is back in the user's scene. Steps left here would bring
            // deleted test objects back to life in it.
            Undo.RevertAllDownToGroup(_undoGroup);
            foreach (var item in _created)
                if (item) Object.DestroyImmediate(item);
            _created.Clear();
            AssetDatabase.DeleteAsset(Container);
        }

        private static IEnumerable<string> AllTypes => InteractableBuilder.Types;

        [TestCaseSource(nameof(AllTypes))]
        public void EveryType_BuildsFromNothing_AndCanBeTouched(string type)
        {
            var result = Build(new InteractableSpec { type = type, name = "BuilderTest_" + type });

            Assert.IsTrue(result.ok, result.error);
            Assert.IsNotNull(result.gameObject.GetComponentInChildren<Collider>(true));
        }

        [TestCaseSource(nameof(AllTypes))]
        public void EveryType_ConnectsItsOutput_Once(string type)
        {
            var spec = new InteractableSpec { type = type, name = "BuilderTest_" + type, output = "BuilderTestOut", container = Container };
            var first = Build(spec);
            Assert.IsTrue(first.ok, first.error);

            spec.target = first.path;
            int components = first.gameObject.GetComponents<Component>().Length;
            var second = Build(spec);

            Assert.IsTrue(second.ok, second.error);
            Assert.AreSame(first.gameObject, second.gameObject);
            Assert.AreEqual(components, second.gameObject.GetComponents<Component>().Length);
            var container = AssetDatabase.LoadAssetAtPath<VariableContainer>(Container);
            Assert.AreEqual(1, container.VariableCount + container.EventCount);
        }

        [TestCaseSource(nameof(AllTypes))]
        public void EveryType_ReadsBackAsItWasBuilt(string type)
        {
            var built = Build(new InteractableSpec { type = type, name = "BuilderTest_" + type, output = "BuilderTestOut", container = Container });
            Assert.IsTrue(built.ok, built.error);

            var found = SceneInventory.List(built.path, type);

            Assert.AreEqual(1, found.total);
            var settings = found.entries[0].settings;
            Assert.AreEqual(type, settings.type);
            Assert.AreEqual("BuilderTestOut", settings.output);
            Assert.IsTrue(found.entries[0].links.Exists(link => link.Contains("BuilderTestOut")));

            settings.container = Container;
            var again = Build(settings);
            Assert.IsTrue(again.ok, again.error);
            Assert.AreSame(built.gameObject, again.gameObject);
            Assert.AreEqual(Describe(settings), Describe(ReadAgain(again, settings.container)));
        }

        [Test]
        public void Lever_TravelsWithItsOwnLength()
        {
            var built = Build(new InteractableSpec { type = "lever", name = "BuilderTestShortLever", axis = "x", min = 0f, max = 60f });
            Assert.IsTrue(built.ok, built.error);

            // The simple lever is 16 cm tall, and is held near its end.
            float length = new SerializedObject(built.gameObject.GetComponent<LeverInteractable>()).FindProperty("projectionDistance").floatValue;
            Assert.AreEqual(0.136f, length, 0.01f);
        }

        [Test]
        public void Settings_AreReadInTheBuildersOwnTerms()
        {
            var built = Build(new InteractableSpec { type = "slider", name = "BuilderTestSlider", axis = "-z", distance = 0.2f, steps = 5, start = 2, hands = "left", button = "trigger" });
            Assert.IsTrue(built.ok, built.error);

            var settings = InteractableBuilder.Read(built.gameObject.GetComponent<SliderInteractable>());

            Assert.AreEqual("-z", settings.axis);
            Assert.AreEqual(0.2f, settings.distance);
            Assert.AreEqual(5, settings.steps);
            Assert.AreEqual(2, settings.start);
            Assert.AreEqual("left", settings.hands);
            Assert.AreEqual("trigger", settings.button);
        }

        private static string Describe(InteractableSpec spec)
        {
            return string.Join(", ", System.Array.ConvertAll(typeof(InteractableSpec).GetFields(), field => $"{field.Name}={field.GetValue(spec)}"));
        }

        private static InteractableSpec ReadAgain(BuildResult result, string container)
        {
            var settings = SceneInventory.List(result.path).entries[0].settings;
            settings.container = container;
            return settings;
        }

        [Test]
        public void Lever_MovesOnlyThePart_AndKeepsItInPlace()
        {
            var root = Create("BuilderTestConsole", null, new Vector3(1f, 2f, 3f));
            root.rotation = Quaternion.Euler(0f, 30f, 0f);
            var arm = Create("BuilderTestArm", root, new Vector3(0.1f, 0.2f, 0f));
            var screen = Create("BuilderTestScreen", root, Vector3.zero);
            var before = arm.position;

            var result = Build(new InteractableSpec { type = "lever", target = root.name, part = arm.name, axis = "x", min = -10f, max = 50f });

            Assert.IsTrue(result.ok, result.error);
            var lever = root.GetComponent<LeverInteractable>();
            Assert.AreEqual(new Vector2(-10f, 50f), lever.AngleRange);
            Assert.IsTrue(arm.IsChildOf(((ConstrainedInteractableBase)lever).InteractableObject));
            Assert.IsFalse(screen.IsChildOf(((ConstrainedInteractableBase)lever).InteractableObject));
            Assert.AreEqual(0f, Vector3.Distance(before, arm.position), 0.0001f);
        }

        [Test]
        public void Slider_TravelsFromWhereThePartIs()
        {
            var knob = Create("BuilderTestKnob", null, new Vector3(0.5f, 0f, 0f));

            var result = Build(new InteractableSpec { type = "slider", part = knob.name, axis = "-z", distance = 0.2f, steps = 5 });

            Assert.IsTrue(result.ok, result.error);
            var serialized = new SerializedObject(result.gameObject.GetComponent<SliderInteractable>());
            var travel = serialized.FindProperty("localEnd").vector3Value - serialized.FindProperty("localStart").vector3Value;
            Assert.AreEqual(0f, Vector3.Distance(Vector3.back * 0.2f, travel), 0.0001f);
            Assert.AreEqual(5, serialized.FindProperty("numberOfSteps").intValue);
        }

        [Test]
        public void WrappingTheSamePartAgain_UpdatesIt()
        {
            var knob = Create("BuilderTestKnob", null, Vector3.zero);
            var first = Build(new InteractableSpec { type = "dial", part = knob.name, steps = 4 });

            var second = Build(new InteractableSpec { type = "dial", part = knob.name, steps = 6 });

            Assert.IsTrue(second.ok, second.error);
            Assert.AreSame(first.gameObject, second.gameObject);
            Assert.AreEqual(6, second.gameObject.GetComponent<DialInteractable>().NumberOfSteps);
        }

        [Test]
        public void FailedBuild_LeavesTheSceneAsItWas()
        {
            var part = Create("BuilderTestPart", null, Vector3.one);

            var result = Build(new InteractableSpec { type = "lever", part = part.name, min = 10f, max = 50f });

            Assert.IsFalse(result.ok);
            StringAssert.Contains("include 0", result.error);
            Assert.IsNull(part.parent);
            Assert.AreEqual(0, Object.FindObjectsByType<LeverInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
        }

        [Test]
        public void AmbiguousName_IsRefused()
        {
            Create("BuilderTestTwin", null, Vector3.zero);
            Create("BuilderTestTwin", null, Vector3.one);

            var result = Build(new InteractableSpec { type = "grabbable", target = "BuilderTestTwin" });

            Assert.IsFalse(result.ok);
            StringAssert.Contains("2 objects match", result.error);
        }

        private BuildResult Build(InteractableSpec spec)
        {
            var result = InteractableBuilder.Build(spec);
            if (result.gameObject) _created.Add(result.gameObject);
            return result;
        }

        private Transform Create(string name, Transform parent, Vector3 localPosition)
        {
            var created = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.name = name;
            created.transform.SetParent(parent, false);
            created.transform.localPosition = localPosition;
            created.transform.localScale = Vector3.one * 0.1f;
            if (parent) parent.localScale = Vector3.one;
            _created.Add(created);
            return created.transform;
        }
    }
}
