using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class FoundryRefractionTests
    {
        [Test]
        public void 접점은_손이나_검을_향하되_장갑_바깥으로_벗어나지_않는다()
        {
            Vector3 body=Vector3.forward*30;
            Vector3 Front(Vector3 a,Vector3 b)=>FoundryRefraction.Contact(Vector3.zero,body,a,b);
            var hit=Front(new Vector3(-3,2,20),new Vector3(-3,2,28));
            Assert.That(hit.x,Is.EqualTo(-3).Within(.001f));
            Assert.That(hit.y,Is.EqualTo(2).Within(.001f));
            Assert.That(hit.z,Is.EqualTo(24.4f).Within(.001f));
            var far=Vector3.right*20;
            Assert.That(Front(far,far).x,Is.EqualTo(4.4f).Within(.001f));
        }

        [Test]
        public void 빗맞으면_파동이_없고_연타는_겹쳐도_각자_접점에_남고_종료된다()
        {
            var parent=new GameObject("Ripple test");
            try
            {
                var d=new FoundryDuel(FoundryDuelTests.Sample,true);
                d.StartFromIntro(Vector2.up*32);
                using(var waves=new FoundryRefraction(parent.transform))
                {
                    Assert.That(parent.transform.childCount,Is.EqualTo(3));
                    const float dt=.02f;
                    bool glanced=false,sword=false,combo=false,finish=false;
                    Vector2 pilot=default;
                    int index=0;
                    for(int i=0;i<6000&&!d.Finished;i++)
                    {
                        if(d.ApproachNeeded)pilot-=d.Facing*(4*dt);
                        pilot=FoundryDuel.ClampPlayer(pilot,d.Boss);
                        var pose=d.VRArmed?FinishPose.Extended:d.Finishing?FinishPose.Ready:FinishPose.Tracking;
                        d.SetVRPose(pose);
                        d.Tick(dt,pilot,true,i==0 || d.CounterOpen || (d.ComboOpen && d.PunchAge>.19f));
                        Vector3 location=new Vector3(i,1,2);
                        waves.Tick(d,i*dt,location);
                        if(d.Glanced)
                        {
                            glanced=true;
                            Assert.False(parent.transform.GetChild(0).gameObject.activeSelf);
                        }
                        int count=0;
                        foreach(Transform child in parent.transform)
                        {
                            if(!child.gameObject.activeSelf)continue;
                            count++;
                            Assert.AreEqual(d.Countered && child.GetSiblingIndex()==index,child.position==location);
                        }
                        if(!d.Countered)continue;
                        var span=parent.transform.GetChild(index).localScale.x;
                        if(d.SwordCounter) { sword=true; Assert.AreEqual(32f,span); }
                        if(d.PunchCount==3)Assert.GreaterOrEqual(span,45f);
                        if(d.Clip=="fall")Assert.Greater(span,48f);
                        Assert.Greater(count,0);
                        index=(index+1)%3;

                        combo|=d.PunchCount==2 && count>=2;
                        finish|=d.Clip=="fall";
                    }
                    Assert.True(glanced && sword && combo && finish && d.Finished);
                    foreach(Transform child in parent.transform)Assert.False(child.gameObject.activeSelf);
                }
                Assert.Zero(parent.transform.childCount);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
