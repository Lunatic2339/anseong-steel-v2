using Anseong.Skirmish;
using NUnit.Framework;

namespace Anseong.Tests
{
    public class CinemaStageTests
    {
        [Test]
        public void 보정이_끝나면_암전_중에만_상공으로_옮긴다()
        {
            Assert.Zero(CinemaStage.Blackout(-SkirmishSettings.IntroLead));
            Assert.AreEqual(1f,CinemaStage.Blackout(CinemaStage.Enter));
            Assert.AreEqual(1f,CinemaStage.Blackout(0f));
            Assert.Zero(CinemaStage.Blackout(.5f));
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
