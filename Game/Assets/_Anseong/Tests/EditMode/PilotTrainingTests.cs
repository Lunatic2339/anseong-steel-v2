using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public sealed class PilotTrainingTests
    {
        [Test]
        public void 시범_동작을_그대로_따라하면_검과_양손_펀치가_인식된다()
        {
            foreach(int rate in new[]{30,72,90,120})
            foreach(bool left in new[]{false,true})
            {
                var slash = new FoundrySlash();
                var punch = new LeftPunchGate();
                float dt=1f/rate;
                bool hit=false, extended=false;
                for(int i=1;i<=rate;i++)
                {
                    Vector3 Delta(PilotTraining.Lesson step) =>
                        PilotTraining.Example(step,i*dt,left)-PilotTraining.Example(step,(i-1)*dt,left);
                    hit |= slash.Tick(true,Delta(PilotTraining.Lesson.Slash),Vector3.forward,dt,true);
                    Vector3 move=Delta(PilotTraining.Lesson.Punch);
                    extended |= punch.Tick(true,move,Vector3.forward,dt,FoundryDuel.PunchSpeed,true)
                        && move.z>=FoundryDuel.PunchSpeed*dt;
                }
                Assert.True(hit);
                Assert.True(extended);
            }
        }

        [Test]
        public void 정렬_중_먼저_쥐어도_준비되면_한번만_저장한다()
        {
            var input = new ExhibitionButtons();
            Assert.False(input.ConfirmPose(true,false,false,false));
            Assert.False(input.ConfirmPose(true,true,true,false));
            Assert.True(input.ConfirmPose(true,true,true,true));
            Assert.False(input.ConfirmPose(true,true,true,true));
            Assert.False(input.ConfirmPose(true,false,true,true));
            Assert.False(input.ConfirmPose(true,true,true,true));
        }

        [Test]
        public void 보정에서_누른_A는_건너뛰지_않고_추적이_끊기면_다시_눌러야_한다()
        {
            var p = new PilotTraining();
            p.Begin();
            void Run(bool held, bool tracked = true, int frames = 50)
            {
                for (int i=0;i<frames;i++) p.Tick(.02f,tracked,false,false,false,held,default,default);
            }
            Run(true);
            Assert.False(p.Done);
            Run(false);
            Run(true,true,28);
            Run(true,false);
            Run(true);
            Assert.False(p.Done);
            Run(false);
            Run(true);
            Assert.True(p.Done);
            p.Begin();
            Assert.AreEqual(PilotTraining.Lesson.Guard,p.Step);
        }

        [Test]
        public void 방패_검_펀치를_각각_두번_성공해야_끝난다()
        {
            var p = new PilotTraining();
            p.Begin();
            Vector3 b = default;
            void Run(int n=50,bool guard=false,bool rt=false,Vector3 delta=default,bool low=false)
            {
                for(int i=0;i<n;i++)
                    p.Tick(.02f,true,guard,false,rt,false,new Vector3(-.2f,low ? -.55f : -.14f,.3f),b+=delta);
            }
            Run();
            Run(guard:true,low:true);
            Assert.Zero(p.Completed);
            Run(100,guard:true);
            Assert.AreEqual(1,p.Completed);
            Run(guard:true);
            Assert.AreEqual(PilotTraining.Lesson.Guard,p.Step);
            Run(); Run(36,guard:true); Run();
            Assert.AreEqual(PilotTraining.Lesson.Slash,p.Step);
            Run(rt:true); Run();
            Assert.Zero(p.Completed);
            Run(9,rt:true,delta:Vector3.left*.03f); Run();
            Assert.AreEqual(1,p.Completed);
            Run(9,rt:true,delta:Vector3.left*.03f); Run();
            Assert.AreEqual(PilotTraining.Lesson.Punch,p.Step);
            Run(rt:true); Run();
            Assert.Zero(p.Completed);
            Run(6,rt:true,delta:Vector3.forward*.03f); Run();
            Assert.False(p.Done);
            Run(6,rt:true,delta:Vector3.forward*.03f); Run();
            Assert.True(p.Done);
        }

        [Test]
        public void 일반_타격은_실제_접촉이_필요하고_하던_동작이_반격으로_넘어가지_않는다()
        {
            var slash = new FoundrySlash();
            bool Swing(bool contact, bool assist=false) =>
                slash.Tick(true,Vector3.left*.04f,Vector3.forward,.02f,contact,assist);
            for (int i=0;i<8;i++) Assert.False(Swing(false));
            Assert.True(Swing(true));
            Assert.False(Swing(true));
            slash.Reset();
            for (int i=0;i<4;i++) Assert.False(Swing(true));
            slash.ChangeWindow();
            Assert.False(Swing(true,true));
            slash.Reset();
            for (int i=0;i<4;i++) Assert.False(Swing(i==3));
            bool passed = Swing(false) || Swing(false);
            Assert.True(passed);
        }
    }
}
