using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>닿음 판정(2026-12-06): 근접 공격의 맞음과 막힘을 보스의 대검이나 발이 실제로 로봇의 무엇에 닿았는지로 정한다.</summary>
    public class BossContactTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntDuel Engaged(GruntAttack attack = GruntAttack.Slam)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22.01f, new GruntSpec { attacks = new[] { attack } }, null) { ContactRules = true };
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step, "도착하면 기본 자세");
            return g;
        }

        static void Until(GruntDuel g, GruntStep step, bool guarding = false, PilotSide side = PilotSide.Right)
        {
            for (int i = 0; i < 1500; i++)
            {
                g.Tick(Dt, Robot, guarding, side);
                if (g.Step == step) return;
            }
            Assert.Fail("단계에 오지 않음: " + step + ", 지금 " + g.Step);
        }

        static List<GruntEventKind> Tick(GruntDuel g, BossTouch touch, bool guarding = false, PilotSide side = PilotSide.Right)
        {
            g.Touch(touch);
            g.Tick(Dt, Robot, guarding, side);
            return g.Events.Select(e => e.Kind).ToList();
        }

        static readonly BossTouch Body = new BossTouch { blade = TouchKind.Body, bladePart = "몸" };
        static readonly BossTouch Shield = new BossTouch { blade = TouchKind.Shield, bladePart = "방패" };
        static readonly BossTouch Sword = new BossTouch { blade = TouchKind.Sword, bladePart = "검" };

        [Test]
        public void 몸에_닿으면_막기를_누르고_있어도_맞는다()
        {
            var side = GruntDuel.IncomingSide(GruntAttack.Slam);
            var g = Engaged();
            Until(g, GruntStep.Strike, true, side);
            var seen = Tick(g, Body, true, side);
            CollectionAssert.Contains(seen, GruntEventKind.RobotHit, "방패가 길을 막지 못했으면 맞는다");
            CollectionAssert.DoesNotContain(seen, GruntEventKind.Blocked);
            Assert.AreEqual(TouchKind.Body, g.LastTouch);
        }

        [Test]
        public void 방패에_닿으면_막는_쪽이_달라도_막는다()
        {
            var wrong = GruntDuel.IncomingSide(GruntAttack.Slam) == PilotSide.Left ? PilotSide.Right : PilotSide.Left;
            var g = Engaged();
            Until(g, GruntStep.Strike, true, wrong);
            var seen = Tick(g, Shield, true, wrong);
            CollectionAssert.Contains(seen, GruntEventKind.Blocked, "닿은 자리가 방패면 막은 것이다(어느 쪽을 골랐는지는 보지 않는다)");
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
        }

        [Test]
        public void 닿기_바로_전에_방패를_들면_쳐낸다()
        {
            var side = GruntDuel.IncomingSide(GruntAttack.Slam);
            var g = Engaged();
            Until(g, GruntStep.Strike);
            g.Tick(Dt, Robot, true, side);
            var seen = Tick(g, Shield, true, side);
            CollectionAssert.Contains(seen, GruntEventKind.PerfectBlocked);
        }

        [Test]
        public void 막기를_안_눌러도_방패가_길에_있으면_막지만_쳐내지는_못한다()
        {
            var g = Engaged();
            Until(g, GruntStep.Strike);
            var seen = Tick(g, Shield);
            CollectionAssert.Contains(seen, GruntEventKind.Blocked);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.PerfectBlocked);
        }

        static readonly BossTouch Pushed = new BossTouch { sword = true, swordPoint = Robot + Vector3.up * 20f };

        /// <summary>내려치기가 끝날 때까지(또는 판정이 날 때까지) 그 사건들을 모은다.</summary>
        static List<GruntEventKind> ToEnd(GruntDuel g, bool guarding = false, PilotSide side = PilotSide.Right)
        {
            var seen = new List<GruntEventKind>();
            for (float t = 0f; g.Step == GruntStep.Strike && t < 3f; t += Dt)
            {
                g.Tick(Dt, Robot, guarding, side);
                seen.AddRange(g.Events.Select(e => e.Kind));
            }
            return seen;
        }

        [Test]
        public void 검으로는_막지_못한다_보스가_검을_밀고_들어와_끝까지_다른_데_안_닿으면_맞는다()
        {
            // 2026-12-09 선우: 검에 닿자마자 보스가 튕겨 나가는 것이 이상하다. 보스가 검을 밀고 들어와 피해를 준다.
            foreach (bool swinging in new[] { false, true })
            {
                var g = Engaged();
                Until(g, GruntStep.Strike);
                g.RobotSwinging = swinging;
                var first = Tick(g, Pushed);
                CollectionAssert.DoesNotContain(first, GruntEventKind.Blocked, "검에 닿은 순간 막지 않는다");
                CollectionAssert.DoesNotContain(first, GruntEventKind.PerfectBlocked, "검을 휘두르고 있어도 쳐내지 못한다");
                Assert.AreEqual(GruntStep.Strike, g.Step, "검에 닿아도 그 자리에서 판정하지 않고 계속 내려친다");
                var seen = ToEnd(g);
                CollectionAssert.Contains(seen, GruntEventKind.RobotHit, "밀린 검째 맞는다");
                CollectionAssert.DoesNotContain(seen, GruntEventKind.Blocked);
                CollectionAssert.DoesNotContain(seen, GruntEventKind.PerfectBlocked);
                CollectionAssert.DoesNotContain(seen, GruntEventKind.Whiffed);
            }
        }

        [Test]
        public void 몸에_일찍_맞으면_남은_내려치기만큼_거두기가_늘어_끝까지_휘두른다()
        {
            // 2026-12-09 선우: 고심해서 만든 때리는 동작이 끝까지 보여야 한다. 화면은 몸에 맞아도 튕기지 않고 휘두르며, 규칙은 그 시간을 준다.
            var early = Engaged();
            Until(early, GruntStep.Strike);
            float leftEarly = early.Timer;
            Tick(early, Body);
            Assert.AreEqual(GruntStep.Recover, early.Step);

            var late = Engaged();
            Until(late, GruntStep.Strike);
            while (late.Timer > 2f * Dt) late.Tick(Dt, Robot, false, PilotSide.Right);
            float leftLate = late.Timer;
            Tick(late, Body);
            Assert.AreEqual(GruntStep.Recover, late.Step);
            Assert.AreEqual(leftEarly - leftLate, early.Timer - late.Timer, 0.05f, "일찍 맞을수록 남은 내려치기만큼 오래 거둔다");
        }

        [Test]
        public void 검을_밀고_들어와도_그_뒤에_방패에_닿으면_막는다()
        {
            var g = Engaged();
            Until(g, GruntStep.Strike);
            Tick(g, Pushed);
            var seen = Tick(g, Shield);
            CollectionAssert.Contains(seen, GruntEventKind.Blocked);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
        }

        [Test]
        public void 예전_화면이_검을_닿음으로_보내도_막지_않는다()
        {
            var g = Engaged();
            Until(g, GruntStep.Strike);
            g.RobotSwinging = true;
            var first = Tick(g, Sword);
            CollectionAssert.DoesNotContain(first, GruntEventKind.Blocked);
            CollectionAssert.DoesNotContain(first, GruntEventKind.PerfectBlocked);
            CollectionAssert.Contains(ToEnd(g), GruntEventKind.RobotHit);
        }

        [Test]
        public void 닿으면_내려치기가_끝나기를_기다리지_않고_그_자리에서_판정한다()
        {
            var g = Engaged();
            Until(g, GruntStep.Strike);
            Assert.Greater(g.Timer, 2f * Dt, "내려치기가 아직 남아 있다");
            var seen = Tick(g, Body);
            CollectionAssert.Contains(seen, GruntEventKind.RobotHit);
            Assert.AreNotEqual(GruntStep.Strike, g.Step);
        }

        [Test]
        public void 끝까지_내려쳐도_안_닿으면_헛친다()
        {
            var side = GruntDuel.IncomingSide(GruntAttack.Slam);
            var g = Engaged();
            Until(g, GruntStep.Strike, true, side);
            var seen = new List<GruntEventKind>();
            float t = 0f;
            while (g.Step == GruntStep.Strike && t < 3f)
            {
                g.Tick(Dt, Robot, true, side);
                seen.AddRange(g.Events.Select(e => e.Kind));
                t += Dt;
            }
            CollectionAssert.Contains(seen, GruntEventKind.Whiffed, "시간이 다 됐어도 닿지 않았으면 맞지도 막지도 않았다");
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.Blocked);
            Assert.AreEqual(TouchKind.None, g.LastTouch);
        }

        [Test]
        public void 드는_동안_스친_것은_공격이_아니다()
        {
            var g = Engaged();
            Until(g, GruntStep.Hold);
            Tick(g, Body);
            Until(g, GruntStep.Strike);
            var seen = new List<GruntEventKind>();
            while (g.Step == GruntStep.Strike)
            {
                g.Tick(Dt, Robot, false, PilotSide.Right);
                seen.AddRange(g.Events.Select(e => e.Kind));
            }
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
            CollectionAssert.Contains(seen, GruntEventKind.Whiffed);
        }

        [Test]
        public void 발차기는_발이_닿아야_한다()
        {
            var g = Engaged(GruntAttack.Kick);
            Until(g, GruntStep.Strike);
            // 대검이 스친 것은 발차기가 아니다.
            CollectionAssert.DoesNotContain(Tick(g, Body), GruntEventKind.RobotHit);
            Assert.AreEqual(GruntStep.Strike, g.Step);
            CollectionAssert.Contains(Tick(g, new BossTouch { leg = TouchKind.Body, legPart = "몸" }), GruntEventKind.RobotHit);
        }

        [Test]
        public void 닿음_판정을_끄면_예전처럼_시간과_막는_쪽으로_정한다()
        {
            var side = GruntDuel.IncomingSide(GruntAttack.Slam);
            var g = Engaged();
            g.ContactRules = false;
            Until(g, GruntStep.Strike, true, side);
            var seen = new List<GruntEventKind>();
            while (g.Step == GruntStep.Strike)
            {
                g.Touch(Body);
                g.Tick(Dt, Robot, true, side);
                seen.AddRange(g.Events.Select(e => e.Kind));
            }
            CollectionAssert.Contains(seen, GruntEventKind.Blocked);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
        }
    }
}
