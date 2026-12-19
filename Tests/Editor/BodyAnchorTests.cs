using NUnit.Framework;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    [TestFixture]
    public class BodyAnchorTests
    {
        private static readonly Vector3 RightHip = BodyAnchor.GetPresetOffset(BodyLocation.RightHip);

        [Test]
        public void Solve_PlacesTheHipBelowTheHead_OnThePlayersRight()
        {
            BodyAnchor.Solve(new Vector3(1f, 1.6f, 2f), 0f, 0f, RightHip, out var position, out var rotation);

            Assert.AreEqual(1f + RightHip.x, position.x, 0.0001f);
            Assert.AreEqual(1.6f * RightHip.y, position.y, 0.0001f);
            Assert.AreEqual(2f + RightHip.z, position.z, 0.0001f);
            Assert.AreEqual(Quaternion.identity, rotation);
        }

        [Test]
        public void Solve_TurnsTheOffsetWithTheBody()
        {
            BodyAnchor.Solve(new Vector3(0f, 1.6f, 0f), 0f, 90f, new Vector3(0.2f, 0.5f, 0f), out var position, out _);

            Assert.AreEqual(0f, position.x, 0.0001f);
            Assert.AreEqual(-0.2f, position.z, 0.0001f, "facing +X, the player's right is -Z");
        }

        [Test]
        public void Solve_ScalesHeightWithThePlayer_AndRespectsTheFloor()
        {
            BodyAnchor.Solve(new Vector3(0f, 3f, 0f), 2f, 0f, new Vector3(0f, 0.5f, 0f), out var seated, out _);
            Assert.AreEqual(2.5f, seated.y, 0.0001f, "half of a 1 m head height above a floor at 2 m");
        }

        [Test]
        public void FollowYaw_IgnoresHeadTurnsInsideTheThreshold()
        {
            Assert.AreEqual(10f, BodyAnchor.FollowYaw(10f, 45f, 40f, 360f));
            Assert.AreEqual(10f, BodyAnchor.FollowYaw(10f, -25f, 40f, 360f));
        }

        [Test]
        public void FollowYaw_TurnsOnlyByTheExcess_AndNoFasterThanTheStep()
        {
            Assert.AreEqual(20f, BodyAnchor.FollowYaw(0f, 60f, 40f, 360f), 0.0001f);
            Assert.AreEqual(5f, BodyAnchor.FollowYaw(0f, 60f, 40f, 5f), 0.0001f);
            Assert.AreEqual(-20f, BodyAnchor.FollowYaw(0f, -60f, 40f, 360f), 0.0001f);
        }

        [Test]
        public void FollowYaw_TakesTheShortWayAcrossTheWrap()
        {
            Assert.AreEqual(340f, BodyAnchor.FollowYaw(350f, 300f, 40f, 360f), 0.0001f);
        }

        [Test]
        public void LeftAndRightPresets_MirrorEachOther()
        {
            var left = BodyAnchor.GetPresetOffset(BodyLocation.LeftShoulder);
            var right = BodyAnchor.GetPresetOffset(BodyLocation.RightShoulder);
            Assert.AreEqual(-left.x, right.x);
            Assert.AreEqual(left.y, right.y);
            Assert.AreEqual(left.z, right.z);
        }
    }
}
