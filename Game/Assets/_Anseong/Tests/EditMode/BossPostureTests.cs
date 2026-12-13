using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 틈 밖에서도 칠 수 있다: 보스가 대검으로 막아 내면서 조금 들어가고, 막아 낸 피해가 쌓이면 자세가 무너져 틈이 열린다.
    /// 보스의 공격은 그대로 막아야 한다(예고와 일격은 끊기지 않는다).
    /// </summary>
    public class BossPostureTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntDuel Boss()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.toughness = 1f;
            spec.firstTimeScale = 1f;
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null, false);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            return g;
        }

        static void Run(GruntDuel g, float seconds, bool guarding = false)
        {
            for (float t = 0f; t < seconds; t += Dt) g.Tick(Dt, Robot, guarding, PilotSide.Left);
        }

        static bool RunUntil(GruntDuel g, System.Func<GruntDuel, bool> until, float limit, bool guarding = false)
        {
            for (float t = 0f; t < limit; t += Dt)
            {
                g.Tick(Dt, Robot, guarding, PilotSide.Left);
                if (until(g)) return true;
            }
            return false;
        }

        [Test]
        public void 틈_밖에서_치면_막아_내지만_조금_들어가고_자세가_흔들린다()
        {
            var g = Boss();
            Assert.AreEqual(PunchResult.Bounced, g.Punch(40f));
            Assert.AreEqual(1200f - 6f, g.Hp, 0.001f, "막아 낸 피해의 15%는 들어간다");
            Assert.AreEqual(40f / 240f, g.PostureFraction, 0.001f);
            Assert.Greater(g.BlockShow, 0f, "막는 자세를 보여 준다");
        }

        [Test]
        public void 막아_낸_피해가_240_쌓이면_자세가_무너져_틈이_열린다()
        {
            var g = Boss();
            for (int i = 0; i < 6; i++) g.Punch(40f);
            Assert.AreEqual(1f, g.PostureFraction, 0.001f);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.IsTrue(g.Events.Any(e => e.Kind == GruntEventKind.GuardBroken));
            // 2026-12-09: 팀원의 무너짐(1.8초)과 일어서기(2초)를 다 틀고 1초 버티도록 5초.
            Assert.AreEqual(5f, g.Timer, 0.05f);
            Assert.AreEqual(0f, g.PostureFraction);
            float before = g.Hp;
            Assert.AreEqual(PunchResult.Hit, g.Punch(40f), "무너진 틈에는 온전히 들어간다");
            Assert.AreEqual(before - 40f, g.Hp, 0.001f);
        }

        [Test]
        public void 무너지면_뒤로_밀려나지_않고_그_자리에_꿇는다()
        {
            var g = Boss();
            var at = g.Position;
            for (int i = 0; i < 6; i++) g.Punch(40f);
            Run(g, 1.5f);
            Assert.IsTrue(g.Broken);
            Assert.AreEqual(0f, Vector3.Distance(at, g.Position), 0.01f, "기획 9절: 뒤로 밀려나지 않는다");
        }

        [Test]
        public void 예고와_일격은_끊기지_않고_공격을_마친_뒤에_무너진다()
        {
            var g = Boss();
            Assert.IsTrue(RunUntil(g, x => x.Step == GruntStep.Hold, 10f));
            for (int i = 0; i < 6; i++) g.Punch(40f);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Hold, g.Step, "예고는 그대로 이어진다");
            // 막지 않아 맞고, 그 뒤 회복하는 동안 자세가 무너진다.
            bool struck = false;
            Assert.IsTrue(RunUntil(g, x => { struck |= x.Step == GruntStep.Strike; return x.Step == GruntStep.Stagger; }, 5f));
            Assert.IsTrue(struck, "일격은 나왔다");
        }

        [Test]
        public void 한동안_안_맞으면_자세를_다시_잡는다()
        {
            var g = Boss();
            g.Punch(40f); g.Punch(40f);
            Assert.Greater(g.PostureFraction, 0.3f);
            Run(g, 1.0f, guarding: true);
            Assert.Greater(g.PostureFraction, 0.3f, "1.5초까지는 그대로다");
            Run(g, 3.0f, guarding: true);
            Assert.AreEqual(0f, g.PostureFraction, 0.001f);
        }

        [Test]
        public void 무너진_뒤_한동안은_자세_피해가_쌓이지_않는다()
        {
            var g = Boss();
            for (int i = 0; i < 6; i++) g.Punch(40f);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.IsTrue(RunUntil(g, x => x.Step == GruntStep.Idle, 6f, guarding: true));
            g.Punch(40f);
            Assert.AreEqual(0f, g.PostureFraction, "5초 동안은 쌓이지 않는다(틈이 끝없이 이어지지 않게)");
        }

        [Test]
        public void P2의_포도_자세를_흔들지만_체력은_깎지_못한다()
        {
            var g = Boss();
            g.CannonHit(4f);
            Assert.AreEqual(1200f, g.Hp);
            Assert.AreEqual(3f / 240f, g.PostureFraction, 0.0001f);
        }
    }
}
