using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class CinemaStageTests
    {
        [Test]
        public void 보정이_끝나면_암전_중에만_관제석으로_옮긴다()
        {
            Assert.Zero(CinemaStage.Blackout(-SkirmishSettings.IntroLead));
            Assert.AreEqual(1f,CinemaStage.Blackout(CinemaStage.Enter));
            Assert.AreEqual(1f,CinemaStage.Blackout(0f));
            Assert.Zero(CinemaStage.Blackout(.5f));
        }

        [Test]
        public void 카메라_세_채널과_창밖_포효_동안_관제석은_고정된다()
        {
            var root=new GameObject("Dispatch shot test");
            try
            {
                var stage=root.AddComponent<CinemaStage>();
                var shot=typeof(CinemaStage).GetMethod("Shot",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic);
                shot.Invoke(stage,new object[]{0f});
                Vector3 at=stage.TrackingPosition;
                var look=stage.Look;
                int channel=1, changes=0;
                for (int i=0;i<406;i++)
                {
                    float t=i*.1f;
                    shot.Invoke(stage,new object[]{t});
                    Assert.AreEqual(at,stage.TrackingPosition);
                    Assert.AreEqual(look,stage.Look);
                    if(channel!=CinemaStage.Channel(t)){changes++;channel=CinemaStage.Channel(t);}
                    if(t>=20)Assert.Zero(channel);
                }
                Assert.AreEqual(3,changes);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void 포효와_관제실_사이에_시야를_닫지_않는다()
        {
            for(int i=22*90;i<39*90;i++)
                Assert.Zero(CinemaStage.Blackout(i/90f));
        }

        [TestCase(40.60f)]
        [TestCase(CinemaStage.Inside)]
        public void 공간을_바꾸는_순간만_가리고_전후에는_양안을_연다(float cut)
        {
            Assert.AreEqual(1f,CinemaStage.Blackout(cut),.001f);
            Assert.Zero(CinemaStage.Blackout(cut-.8f));
            Assert.Zero(CinemaStage.Blackout(cut+.8f));
        }

        [Test]
        public void 탑승_중에_카메라가_순간이동하지_않고_머리_뒤로_들어간다()
        {
            var pivot=new Vector3(87.42f,28.66f,632f);
            var start=new Vector3(109,6,576);
            var last=start;
            var facing=Quaternion.LookRotation(new Vector3(108,17,632)-start);
            float length=0;
            bool nearVisor=false;
            const int frames=240;
            for(int i=0;i<=frames;i++)
            {
                float t=Mathf.Lerp(CinemaStage.Approach,CinemaStage.Inside,i/(float)frames);
                CinemaStage.ApproachPose(t,pivot,out var eye,out var look,out float fov);
                float d=Vector3.Distance(eye,last);
                Assert.Less(d,.55f);
                Assert.Less(Quaternion.Angle(facing,look),2.2f);
                Assert.That(fov,Is.InRange(47.99f,75.21f));
                if(eye.z>625 && eye.z<629 && eye.x>pivot.x && eye.y>pivot.y)nearVisor=true;
                length+=d;
                last=eye;facing=look;
            }
            Assert.IsTrue(nearVisor);
            Assert.Greater(length,60f);
            Assert.Less(last.x,pivot.x);
            Assert.AreEqual(pivot.z,last.z,.01f);
            Assert.Less(Vector3.Angle(facing*Vector3.forward,Vector3.right),3f);
        }

        [Test]
        public void 뒤통수를_통과할_때만_가리고_좌석에_부드럽게_안착한다()
        {
            Assert.Zero(CinemaStage.Blackout(55.58f));
            Assert.AreEqual(1f,CinemaStage.Blackout(CinemaStage.Inside));
            Assert.Zero(CinemaStage.Blackout(55.84f));
            float last=CinemaStage.SeatTravel(CinemaStage.Inside);
            Assert.Less(last,-.4f);
            for(int i=1;i<=60;i++)
            {
                float z=CinemaStage.SeatTravel(CinemaStage.Inside+i/90f);
                Assert.That(z-last,Is.InRange(0f,.03f));
                last=z;
            }
            Assert.Zero(last);
        }

        [Test]
        public void 조종석에서_보스가_물러난_뒤_게임_시작_거리와_일치한다()
        {
            float last=CinemaStage.CockpitDistance(CinemaStage.Inside);
            Assert.Less(last,SkirmishSettings.IntroBossDistance);
            for(int i=0;i<=300;i++)
            {
                float d=CinemaStage.CockpitDistance(CinemaStage.Inside+i/90f);
                Assert.GreaterOrEqual(d,last-.0001f);
                Assert.LessOrEqual(d,SkirmishSettings.IntroBossDistance);
                last=d;
            }
            Assert.AreEqual(SkirmishSettings.IntroBossDistance,last,.001f);
        }
    }
}
