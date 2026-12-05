using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 모아 돌진(2026-12-05): 멀리 물러나 추진기를 모았다가 대검을 앞세워 곧게 들어온다. 출발하는 순간 로봇이 있던 자리로 온다.
    /// 서 있으면 맞고, 미리 막고 있으면 절반, 딱 맞춰 막으면 튕겨난다. 출발 전부터 옆으로 걷고 있으면 헛찌르고 미끄러져 나가 긴 틈이 난다.
    /// </summary>
    public class BossRushTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntSpec Spec()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.lure = 0f; spec.evade = 0f;
            return spec;
        }

        /// <summary>level: 모으는 단계. 1이면 흰빛(쳐낼 수 있다), 2부터 붉은빛(쳐낼 수 없다). 정해 주지 않으면 2.</summary>
        static GruntDuel Rushing(int level = 2)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, Spec(), null, true);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            g.Force(GruntAttack.Rush);
            g.ForceCharge = level;
            return g;
        }

        static float Gap(GruntDuel g, Vector3 robot) => Vector3.Distance(g.Position, robot);

        /// <summary>닿을 때까지(또는 지나칠 때까지) 돌린다. guard는 닿기까지 남은 초를 받아 막는지를 돌려준다.</summary>
        static List<GruntEvent> Until(GruntDuel g, System.Func<float, bool> guard, System.Func<GruntDuel, Vector3> robot = null)
        {
            var seen = new List<GruntEvent>();
            for (float t = 0f; t < 30f; t += Dt)
            {
                bool telegraph = g.Telegraphing && g.Attack == GruntAttack.Rush;
                g.Tick(Dt, robot != null ? robot(g) : Robot, telegraph && guard(g.ImpactIn), PilotSide.Left);
                seen.AddRange(g.Events);
                if (g.Events.Any(e => e.Kind == GruntEventKind.RobotHit || e.Kind == GruntEventKind.PerfectBlocked || e.Kind == GruntEventKind.ThrustPassed)) break;
            }
            return seen;
        }

        [Test]
        public void 멀리_물러나서_오래_모은_뒤에_출발한다()
        {
            var g = Rushing();
            Assert.IsTrue(g.Ranging);
            float waited = 0f;
            while (!g.Telegraphing && waited < 10f) { g.Tick(Dt, Robot, false, PilotSide.Left); waited += Dt; }
            Assert.AreEqual(GruntAttack.Rush, g.Attack);
            Assert.AreEqual(g.Spec.rushDistance, Gap(g, Robot), 2f, "모으는 거리(60)까지 물러났다");
            Assert.Greater(g.ImpactIn, 3.5f, "예고가 길다(모으는 시간 + 날아오는 시간)");
            // 모으는 동안에는 그 자리에 서 있다.
            var at = g.Position;
            while (g.Step != GruntStep.Strike) g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.Less(Vector3.Distance(at, g.Position), 0.5f);
            // 천천히 떠서 점점 빨라진다: 날아오는 시간의 절반이 지났을 때 간 거리는 절반에 한참 못 미친다.
            float total = g.Timer, whole = Gap(g, Robot) - g.Spec.rushStop;
            while (g.Step == GruntStep.Strike && g.Timer > total * 0.5f) g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.Less(Vector3.Distance(at, g.Position), whole * 0.35f);
        }

        [Test]
        public void 서_있으면_맞고_보스는_칼끝이_닿는_거리에_멈춘다()
        {
            var g = Rushing();
            var seen = Until(g, _ => false);
            var hit = seen.Single(e => e.Kind == GruntEventKind.RobotHit);
            Assert.AreEqual(g.Spec.rushDamage, hit.Amount, 0.01f);
            Assert.AreEqual(g.Spec.rushStop, Gap(g, Robot), 0.5f);
            Assert.AreEqual(GruntStep.Recover, g.Step);
        }

        [Test]
        public void 미리_막고_있으면_절반이_들어온다()
        {
            var g = Rushing();
            var seen = Until(g, _ => true);
            Assert.AreEqual(g.Spec.rushDamage * 0.5f, seen.Single(e => e.Kind == GruntEventKind.RobotHit).Amount, 0.01f);
        }

        [Test]
        public void 조금_모은_것을_딱_맞춰_막으면_튕겨나_긴_틈이_난다()
        {
            var g = Rushing(1);
            var seen = Until(g, left => left <= 0.2f);
            Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.PerfectBlocked));
            Assert.IsFalse(seen.Any(e => e.Kind == GruntEventKind.RobotHit));
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.Greater(g.Timer, 3f);
        }

        [Test]
        public void 옆으로_넉넉히_벗어나_있으면_헛찌르고_미끄러져_나가_틈이_난다()
        {
            var g = Rushing();
            var robot = Robot;
            // 출발한 뒤로 옆으로 초속 8로 움직인다(규칙만 보는 시험이라 가속은 없다).
            var seen = Until(g, _ => false, x => { if (x.Step == GruntStep.Strike) robot += Vector3.right * 8f * Dt; return robot; });
            Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.ThrustPassed));
            Assert.IsFalse(seen.Any(e => e.Kind == GruntEventKind.RobotHit));
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.IsTrue(g.Passed);
            Assert.Greater(g.Timer, 3f, "긴 틈");
            // 달려오던 힘으로 더 미끄러져 나간다.
            var stopped = g.Position;
            for (int i = 0; i < 100; i++) g.Tick(Dt, robot, false, PilotSide.Left);
            Assert.AreEqual(g.Spec.rushOverrun, Vector3.Distance(stopped, g.Position), 1f);
            Assert.AreEqual(GruntStep.Stagger, g.Step, "미끄러진 뒤에도 틈이 남아 있다");
        }

        // ── 교전 규칙(로봇의 걸음에는 가속이 있다) ──

        static SkirmishSession Fight()
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            var spec = settings.grunts[0].spec;
            spec.toughness = 1f; spec.firstTimeScale = 1f; spec.lure = 0f; spec.evade = 0f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            for (int i = 0; i < 2000 && s.State.gruntStep != GruntStep.Idle; i++) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(GruntStep.Idle, s.State.gruntStep);
            return s;
        }

        /// <summary>모아 돌진 한 번이 끝날 때까지 돌린다.</summary>
        static List<SkirmishEventKind> Rush(SkirmishSession s, System.Func<SkirmishState, MechInput> input)
        {
            s.ForceBossPattern(GruntAttack.Rush);
            var seen = new List<SkirmishEventKind>();
            bool begun = false;
            for (int i = 0; i < 3000; i++)
            {
                s.SetMech(input(s.State));
                s.Tick(Dt);
                foreach (var e in s.Events) seen.Add(e.Kind);
                var st = s.State;
                begun |= st.gruntAttack == GruntAttack.Rush && st.gruntStep == GruntStep.Strike;
                if (begun && st.gruntStep != GruntStep.Strike) break;
            }
            Assert.IsTrue(begun, "돌진이 나오지 않음");
            return seen;
        }

        static Vector3 Sideways(SkirmishState st)
        {
            var toward = st.gruntPosition - st.mech; toward.y = 0f;
            return Vector3.Cross(Vector3.up, toward.normalized);
        }

        [Test]
        public void 출발_전부터_옆으로_걷고_있으면_벗어난다()
        {
            var s = Fight();
            float hull = s.State.hull;
            // 닿기 2초 전부터 계속 걷는다.
            var seen = Rush(s, st => new MechInput { move = st.gruntAttack == GruntAttack.Rush && st.gruntImpactIn > 0f && st.gruntImpactIn <= 2f ? Sideways(st) : Vector3.zero });
            CollectionAssert.Contains(seen, SkirmishEventKind.ThrustPassed);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.MechHit);
            Assert.AreEqual(hull, s.State.hull, 0.01f);
            Assert.AreEqual(GruntStep.Stagger, s.State.gruntStep);
        }

        [Test]
        public void 출발한_것을_보고_한참_뒤에야_걸으면_맞는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            // 날아오는 시간의 절반이 지난 뒤에야 걷기 시작한다.
            float half = s.Settings.grunts[0].spec.rushSeconds * s.Settings.grunts[0].spec.tempo * 0.5f;
            var seen = Rush(s, st => new MechInput { move = st.gruntAttack == GruntAttack.Rush && st.gruntStep == GruntStep.Strike && st.gruntImpactIn <= half ? Sideways(st) : Vector3.zero });
            CollectionAssert.Contains(seen, SkirmishEventKind.MechHit);
            Assert.AreEqual(hull - s.Settings.grunts[0].spec.rushDamage, s.State.hull, 0.01f);
        }

        [Test]
        public void 모아_돌진은_체력_60에서_풀리고_이막에서는_포로_몰아넣고_돌진하는_줄도_나온다()
        {
            var spec = Spec();
            Assert.AreEqual(0.6f, spec.lines.Single(x => x.line == BossLine.Rush).at, 0.001f);
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null, true);
            g.StartAt(g.MaxHp * 0.4f);
            var lines = new List<List<GruntAttack>>();
            int patterns = -1;
            for (float t = 0f; t < 2400f; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                {
                    if (e.Kind != GruntEventKind.TelegraphStarted) continue;
                    if (g.Patterns != patterns) { patterns = g.Patterns; lines.Add(new List<GruntAttack>()); }
                    lines[lines.Count - 1].Add(e.Attack);
                }
            }
            Assert.IsTrue(lines.Any(l => l.Count >= 2 && GruntDuel.IsShot(l[0]) && l.Contains(GruntAttack.Rush)), "포를 쏘고 돌진하는 줄");
            Assert.IsTrue(lines.Any(l => l[0] == GruntAttack.Rush), "돌진으로 시작하는 줄");
            Assert.IsTrue(lines.Any(l => l.Count >= 2 && l[0] == GruntAttack.Rush && l[1] == GruntAttack.TurnCut), "돌진이 닿으면 돌아서며 벤다");
        }
    }
}
