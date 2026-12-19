using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Shababeek.Interactions.Core;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shababeek.Interactions.Tests
{
    [TestFixture]
    public class TeleportLocomotionTests
    {
        private const int FloorLayer = 0;
        private const int WallLayer = 2;
        private static readonly LayerMask Floor = 1 << FloorLayer;
        private static readonly LayerMask Walls = 1 << WallLayer;

        private readonly System.Collections.Generic.List<GameObject> _created = new System.Collections.Generic.List<GameObject>();
        private readonly Vector3[] _points = new Vector3[41];

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created)
                if (created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        private GameObject Box(string name, Vector3 position, Vector3 size, int layer, Quaternion? rotation = null)
        {
            var box = new GameObject(name) { layer = layer };
            box.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            box.AddComponent<BoxCollider>().size = size;
            _created.Add(box);
            Physics.SyncTransforms();
            return box;
        }

        private TeleportArcResult Trace(Vector3 origin, Vector3 direction, float maxSlope = 30f)
        {
            return TeleportArc.Trace(origin, direction.normalized * 6f, 9.81f, 0.05f, Floor, Walls, maxSlope, _points);
        }

        [Test]
        public void Arc_LandsOnTheFloor_AheadOfTheHand()
        {
            Box("Floor", new Vector3(0f, 100f - 0.5f, 0f), new Vector3(40f, 1f, 40f), FloorLayer);

            var result = Trace(new Vector3(0f, 101.2f, 0f), new Vector3(0f, 0.3f, 1f));

            Assert.IsTrue(result.Hit);
            Assert.IsTrue(result.Valid);
            Assert.AreEqual(100f, result.Point.y, 0.01f);
            Assert.Greater(result.Point.z, 2f);
            Assert.AreEqual(result.Point, _points[result.PointCount - 1]);
        }

        [Test]
        public void Arc_ThatHitsAWall_IsNotValid()
        {
            Box("Floor", new Vector3(0f, 100f - 0.5f, 0f), new Vector3(40f, 1f, 40f), FloorLayer);
            Box("Wall", new Vector3(0f, 101f, 1.5f), new Vector3(6f, 6f, 0.2f), WallLayer);

            var result = Trace(new Vector3(0f, 101.2f, 0f), new Vector3(0f, 0.3f, 1f));

            Assert.IsTrue(result.Hit);
            Assert.IsFalse(result.Valid);
            Assert.Less(result.Point.z, 1.5f);
        }

        [Test]
        public void Arc_OntoASteepSlope_IsNotValid()
        {
            Box("Ramp", new Vector3(0f, 100f, 3f), new Vector3(40f, 1f, 40f), FloorLayer, Quaternion.Euler(-50f, 0f, 0f));

            var result = Trace(new Vector3(0f, 104f, -3f), new Vector3(0f, -0.2f, 1f));

            Assert.IsTrue(result.Hit);
            Assert.IsFalse(result.Valid);
        }

        [Test]
        public void Arc_ThatHitsNothing_ReportsNoHit()
        {
            var result = Trace(new Vector3(0f, 500f, 0f), Vector3.up);

            Assert.IsFalse(result.Hit);
            Assert.IsFalse(result.Valid);
            Assert.AreEqual(_points.Length, result.PointCount);
        }

        [Test]
        public void RigPosition_KeepsTheHeadsSidewaysOffset()
        {
            var rig = TeleportLocomotion.GetRigPositionFor(new Vector3(10f, 0f, 10f), new Vector3(1f, 0f, 1f), new Vector3(1.3f, 1.6f, 0.8f));

            Assert.AreEqual(new Vector3(9.7f, 0f, 10.2f), rig);
        }

        [UnityTest]
        public IEnumerator TeleportImmediate_PutsTheHeadAboveThePoint_AndRaisesTheEvent()
        {
            var rig = new GameObject("Rig");
            _created.Add(rig);
            rig.SetActive(false);
            var head = new GameObject("Head").transform;
            head.SetParent(rig.transform, false);
            head.localPosition = new Vector3(0.4f, 1.6f, -0.2f);
            var teleport = rig.AddComponent<TeleportLocomotion>();
            typeof(TeleportLocomotion).GetField("head", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(teleport, head);
            rig.SetActive(true);
            yield return null;

            Vector3 reported = Vector3.zero;
            teleport.OnTeleported.AddListener(point => reported = point);
            teleport.TeleportImmediate(new Vector3(5f, 2f, 7f));

            Assert.AreEqual(5f, head.position.x, 0.0001f);
            Assert.AreEqual(7f, head.position.z, 0.0001f);
            Assert.AreEqual(2f, rig.transform.position.y, 0.0001f);
            Assert.AreEqual(new Vector3(5f, 2f, 7f), reported);
            Assert.IsFalse(teleport.IsAiming);
        }
    }

    [TestFixture]
    public class BodyAnchorPlayTests
    {
        [UnityTest]
        public IEnumerator FollowsTheHead_ButNotSmallHeadTurns()
        {
            var head = new GameObject("Head").transform;
            head.position = new Vector3(0f, 1.6f, 0f);
            var anchorObject = new GameObject("Anchor");
            anchorObject.SetActive(false);
            var anchor = anchorObject.AddComponent<BodyAnchor>();
            typeof(BodyAnchor).GetField("head", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(anchor, head);
            anchor.Location = BodyLocation.RightHip;
            anchorObject.SetActive(true);
            yield return null;

            var offset = BodyAnchor.GetPresetOffset(BodyLocation.RightHip);
            Assert.AreEqual(offset.x, anchorObject.transform.position.x, 0.001f);
            Assert.AreEqual(1.6f * offset.y, anchorObject.transform.position.y, 0.001f);

            head.position = new Vector3(3f, 1.6f, 0f);
            head.rotation = Quaternion.Euler(0f, 20f, 0f);
            yield return null;

            Assert.AreEqual(3f + offset.x, anchorObject.transform.position.x, 0.001f, "moves with the head");
            Assert.AreEqual(0f, anchorObject.transform.eulerAngles.y, 0.001f, "a 20 degree look does not turn the body");

            Object.DestroyImmediate(head.gameObject);
            Object.DestroyImmediate(anchorObject);
        }
    }
}
