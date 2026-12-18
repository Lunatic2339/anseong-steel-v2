using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public sealed class PilotGlovePoseTests
    {
        [TestCase(-1, .18f, -.2f, .545f)]
        [TestCase( 1, .18f, -.2f, .545f)]
        [TestCase(-1, .137f, -.122f, .287f)]
        [TestCase( 1, .137f, -.122f, .287f)]
        public void BothStagesKeepGripAndWristConnected(int side, float x, float y, float z)
        {
            var grip = new Vector3(side*x,y,z);
            var offset = new Vector3(-side*.017f,.008f,.068f);
            for (int pitch = -90; pitch <= 90; pitch += 15)
            for (int yaw = -90; yaw <= 90; yaw += 15)
            for (int roll = -90; roll <= 90; roll += 30)
            {
                var raw = Quaternion.Euler(pitch,yaw,roll);
                PilotGlovePose.Solve(side,grip,raw,out var hand,out var arm);
                Assert.Less(Vector3.Distance(grip,hand.MultiplyPoint3x4(offset)),.00001f);
                Assert.AreEqual(arm.GetColumn(3),hand.GetColumn(3));
                Assert.LessOrEqual(Vector3.Angle(arm.GetColumn(2),hand.GetColumn(2)),8f);
            }
        }

        [Test]
        public void SwordFollowsThumbAndWristAtFixedLength()
        {
            Vector3 grip=new Vector3(.21f,-.11f,.42f);
            var wrist=Quaternion.Euler(14,23,40);
            var blade=PilotGlovePose.Sword(grip,wrist,20f);
            Assert.Less(Vector3.Distance(grip,blade.MultiplyPoint3x4(Vector3.zero)),.0001f);
            var tip=blade.MultiplyVector(Vector3.forward);
            Assert.AreEqual(1.12f,tip.magnitude,.0001f);
            Assert.AreEqual(20f,Vector3.Angle(wrist*Vector3.up,tip),.01f);
            Assert.Greater(Vector3.Dot(wrist*Vector3.forward,blade.MultiplyVector(Vector3.up)),.9f);
        }

        [Test]
        public void TwistingTheGripTurnsTheWholeGlove()
        {
            var p = new Vector3(.21f,-.207f,.55f);
            PilotGlovePose.Solve(1,p,Quaternion.identity,out var a,out var b);
            PilotGlovePose.Solve(1,p,Quaternion.Euler(0,0,65),out var c,out var d);
            Assert.AreEqual(65f,Quaternion.Angle(a.rotation,c.rotation),.02f);
            Assert.AreEqual(65f,Quaternion.Angle(b.rotation,d.rotation),.02f);
        }
    }
}
