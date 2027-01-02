using NUnit.Framework;
using UnityEngine;

namespace Shababeek.Interactions.Tests
{
    [TestFixture]
    public class HandMirrorTests
    {
        private static readonly HandPositioning Grip = new(new Vector3(0.06f, 0.1f, -0.05f), new Vector3(10f, 25f, 90f));

        [Test]
        public void Mirror_FlipsSidewaysPositionAndRotation()
        {
            var mirrored = HandMirror.Mirror(Grip);

            Assert.AreEqual(new Vector3(-0.06f, 0.1f, -0.05f), mirrored.positionOffset);
            Assert.AreEqual(new Vector3(10f, -25f, -90f), mirrored.rotationOffset);
        }

        [Test]
        public void Mirror_AroundAnOffCentreGrip_StaysOnThatGrip()
        {
            var mirrored = HandMirror.Mirror(Grip, 0.05f);

            Assert.AreEqual(0.04f, mirrored.positionOffset.x, 0.0001f);
        }

        [Test]
        public void Mirror_Twice_ReturnsTheOriginal()
        {
            var back = HandMirror.Mirror(HandMirror.Mirror(Grip, 0.2f), 0.2f);

            Assert.AreEqual(0f, Vector3.Distance(Grip.positionOffset, back.positionOffset), 0.0001f);
            Assert.AreEqual(Grip.rotationOffset, back.rotationOffset);
        }
    }
}
