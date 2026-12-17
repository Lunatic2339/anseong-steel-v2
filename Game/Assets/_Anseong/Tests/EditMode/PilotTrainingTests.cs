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
        public void 검이_지나간_뒤에_막거나_추적이_끊기면_성공으로_세지_않는다()
        {
            var p = new PilotTraining();
            p.Begin();
            void Frame(bool guard, bool tracked=true) =>
                p.Tick(.02f,tracked,guard,false,false,false,new Vector3(-.14f,-.15f,.3f),default);
            for(int i=0;i<97;i++)Frame(false);
            for(int i=0;i<30;i++)Frame(true);
            Assert.Zero(p.Completed);
            Frame(true,false);
            for(int i=0;i<110;i++)Frame(true);
            Assert.Zero(p.Completed);
            Assert.True(p.Release);
            Frame(false);
            for(int i=0;i<98;i++)Frame(true);
            Assert.AreEqual(1,p.Completed);
        }

        [TestCase(30)]
        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void 가로베기를_두번_막고_표적에_검과_주먹을_각각_두번_맞힌다(int fps)
        {
            var p = new PilotTraining();
            p.Begin();
            void Act(float seconds,bool press=false,float miss=0,bool useLeft=false)
            {
                for (int n=0;n<Mathf.RoundToInt(fps*seconds);n++)
                {
                    bool block=p.Step==PilotTraining.Lesson.Guard;
                    Vector3 Hand(bool left) => PilotTraining.Example(p.Step,(float)n/fps,left)+Vector3.down*miss;
                    p.Tick(1f/fps,true,press && block,press && !block && useLeft,
                        press && !block && !useLeft,false,Hand(true),Hand(false));
                }
            }
            Act(.12f);
            Act(.8f,true);
            Assert.Zero(p.Completed);
            Act(1.05f,true,.45f);
            Assert.Zero(p.Completed);
            Act(.73f,true);
            Assert.Zero(p.Completed);
            Act(1.89f,true);
            Assert.AreEqual(1,p.Completed);
            Act(2.1f,true); // 그립을 놓지 않으면 다음 가로베기가 시작되지 않는다.
            Assert.AreEqual(PilotTraining.Lesson.Guard,p.Step);
            Act(.12f); Act(1.83f,true); Act(1f);
            Assert.AreEqual(PilotTraining.Lesson.Slash,p.Step);
            Act(1f,true,.45f);
            Assert.Zero(p.Completed);
            Act(.2f); Act(1f,true); Act(1f);
            Assert.AreEqual(1,p.Completed);
            Act(1f,true); Act(1f);
            Assert.AreEqual(PilotTraining.Lesson.Punch,p.Step);
            Act(1f,true,.45f);
            Assert.Zero(p.Completed);
            Act(.2f); Act(1f,true); Act(1f);
            Assert.False(p.Done);
            Act(1f,true,0,true); Act(1f);
            Assert.True(p.Done);
        }

        [Test]
        public void 일반_타격은_실제_접촉이_필요하고_하던_동작이_반격으로_넘어가지_않는다()
        {
            var slash = new FoundrySlash();
            bool Swing(bool contact) =>
                slash.Tick(true,Vector3.left*.04f,Vector3.forward,.02f,contact);
            for (int i=0;i<8;i++) Assert.False(Swing(false));
            Assert.True(Swing(true));
            Assert.False(Swing(true));
            slash.Reset();
            for (int i=0;i<4;i++) Assert.False(Swing(true));
            slash.ChangeWindow();
            Assert.False(Swing(true));
            slash.Reset();
            for (int i=0;i<4;i++) Assert.False(Swing(i==3));
            bool passed = Swing(false) || Swing(false);
            Assert.True(passed);
        }
    }
}
