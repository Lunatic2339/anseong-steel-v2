using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class DispatchSequenceTests
    {
        static readonly Vector3 Hand=new Vector3(.19f,-.21f,.33f);
        const float Wait=DispatchSequence.HoldAt;

        [TestCase(30)]
        [TestCase(90)]
        public void 교신_끝마다_새_입력_한번만_받고_ATLAS_출격_명령_후_버튼이_켜진다(int hz)
        {
            var s=new DispatchSequence();
            float dt=1f/hz;
            var stops=new[]{31.51f,33.62f,36.25f,37.97f};
            float t=DispatchSequence.Start;
            for(int i=0;i<stops.Length;i++)
            {
                Assert.AreEqual(i,s.Page);
                for(;t<stops[i];t+=dt)
                {
                    var swipe=Hand-Vector3.right*Mathf.Repeat(t*1.3f,.25f);
                    Assert.False(s.Tick(t,dt,swipe,null,true,true));
                    Assert.False(s.Waiting || s.CanLaunch);
                }
                Assert.False(s.Tick(t,dt,Hand,null,true,true));
                Assert.True(s.CanAdvance);
                Assert.AreEqual(i==3,s.CanLaunch);
                Assert.False(s.Tick(t,dt,Hand,null,false,false));
                Assert.True(s.Tick(t,dt,Hand,null,true,false));
                Assert.False(s.Waiting);
                Assert.AreEqual(i==3,s.Approved);
            }
        }

        [TestCase(30)]
        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void 화면_세_번과_출격_한_번은_각각_새_손동작을_받는다(int hz)
        {
            var s=new DispatchSequence();
            float dt=1f/hz;
            for(int i=0;i<3;i++)
            {
                int cues=0;
                for(int k=0;k<hz;k++)
                {
                    var p=Hand-Vector3.right*(.21f*Mathf.Clamp01(k*dt/.3f));
                    if(s.Tick(Wait,dt,i==1?p:null,i!=1?p:null,false,false)) cues++;
                }
                Assert.AreEqual(1,cues);
                Assert.AreEqual(i+1,s.Page);
                Assert.AreEqual(i+1,s.Scroll,.001f);
                Assert.True(s.Waiting);
            }
            Assert.True(s.CanLaunch);
            // 손이 이미 버튼에 겹치거나 추적이 끊겨도 승인되지 않는다.
            s.Tick(Wait,0,null,null,false,false);
            var key=DispatchSequence.Button;
            for(int i=0;i<hz;i++)s.Tick(Wait,dt,key,null,false,false);
            Assert.False(s.Approved);
            int launches=0;
            for(int i=0;i<hz;i++)
            {
                var p=key-Vector3.forward*(.13f*(1-Mathf.Clamp01(i*dt/.35f)));
                if(s.Tick(Wait,dt,p,null,false,false))launches++;
            }
            Assert.AreEqual(1,launches);
            Assert.True(s.Approved);
            Assert.False(s.Waiting);
            s.Reset();
            Assert.False(s.Active || s.Approved || s.CanLaunch);
            Assert.Zero(s.Page);
        }

        [Test]
        public void 버튼_계속_누름이나_옆으로_스친_손은_출격하지_않는다()
        {
            var s=new DispatchSequence();
            bool Act(bool a,bool trigger=false)=>s.Tick(Wait,.02f,null,Hand,a,trigger);
            for(int i=0;i<40;i++)Act(true);
            Assert.AreEqual(0,s.Page);
            for(int i=0;i<3;i++)
            {
                Act(false);
                Assert.True(Act(true));
                for(int k=0;k<60;k++)Act(true,true);
                Assert.AreEqual(i+1,s.Page);
                Assert.False(s.Approved);
            }
            for(int i=0;i<=24;i++)s.Tick(Wait,.02f,null,DispatchSequence.Button+Vector3.right*(.24f-i*.01f),false,false);
            Assert.False(s.Approved);
            Assert.True(Act(false,true));
            Assert.True(s.Approved);
            s.Tick(DispatchSequence.End,.02f,null,Hand,true,true);
            Assert.False(s.Active || s.Approved || s.Waiting);
        }

        [Test]
        public void 포효_중이거나_추적을_잃거나_제자리에서_손을_흔들어도_넘기지_않는다()
        {
            var s=new DispatchSequence();
            s.Tick(25,.02f,null,Hand,true,false);
            Assert.False(s.Active);
            for(int i=0;i<120;i++)
            {
                s.Tick(Wait,.02f,Hand+Vector3.left*(i%10*.01f),null,false,false);
                if(i%10==0)s.Tick(Wait,.02f,null,null,false,false);
            }
            Assert.AreEqual(0,s.Page);
            Assert.True(s.Waiting);
            Assert.False(s.Tick(Wait,.02f,null,null,true,true));
            Assert.False(s.Tick(Wait,.02f,null,Hand,true,true));
            Assert.False(s.Tick(Wait,.2f,null,Hand-Vector3.right*.3f,true,true));
        }
    }
}
