using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 포와 근접을 엮은 줄(2026-12-05): 쏘고 들어오기, 베고 빠지며 쏘기, 포로 묶어 두고 뛰어들기.
    /// 포만 쏘는 줄은 하나만 남았고, 포가 든 줄은 모두 마무리(모아 쏘기나 근접 일격)로 끝난다.
    /// </summary>
    public class BossLineTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntSpec Spec()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.lure = 0f; spec.evade = 0f;
            // 여기서는 줄을 짜는 방식만 본다. 포가 과부하로 터지면 포가 든 줄을 셀 수 없으니 끈다(과부하는 BossCannonTests).
            spec.cannonHeatLimit = 0f;
            return spec;
        }

        /// <summary>로봇 앞 22에 서 있는 보스.</summary>
        static GruntDuel Standing(GruntSpec spec = null)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec ?? Spec(), null, true);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            return g;
        }

        static float Gap(GruntDuel g, Vector3 robot) => Vector3.Distance(g.Position, robot);

        [Test]
        public void 쏘고_들어오기는_조금만_물러나_두_발을_쏘고_미끄러져_들어와_벤다()
        {
            var g = Standing();
            g.ForceAt(g.Spec.shotMidDistance, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam);
            var fired = new List<float>();
            var firedFrom = new List<float>();
            var begun = new List<(GruntAttack attack, float at, float gap)>();
            for (float t = 0f; t < 30f && begun.Count < 4; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                foreach (var e in g.Events)
                {
                    if (e.Kind == GruntEventKind.CannonFired) { fired.Add(t); firedFrom.Add(Gap(g, Robot)); }
                    if (e.Kind == GruntEventKind.TelegraphStarted) begun.Add((e.Attack, t, Gap(g, Robot)));
                }
            }
            CollectionAssert.AreEqual(new[] { GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam }, begun.Select(x => x.attack).ToArray());
            Assert.AreEqual(2, fired.Count);
            Assert.IsTrue(firedFrom.All(d => Mathf.Abs(d - g.Spec.shotMidDistance) < 2f), "가까운 거리(36)에서 쏜다: " + string.Join(", ", firedFrom));
            Assert.Less(begun[2].at - fired[1], 1f, "둘째 발을 쏘고 1초 안에 들어오기 시작한다(걸어서 자리를 잡지 않는다)");
            Assert.AreEqual(g.Spec.shotMidDistance, begun[2].gap, 2f, "쏘던 자리에서 바로 들어온다");
            Assert.AreEqual(g.Settings.engageDistance, begun[3].gap, 2f, "미끄러져 들어와 맞붙는 거리에서 내려친다");
        }

        [Test]
        public void 베고_빠지며_쏘기는_막혀도_끊기지_않고_물러나서_쏘고_모아_쏘기로_끝낸다()
        {
            var g = Standing();
            g.Force(GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            var fired = new List<(bool charged, float gap)>();
            bool staggered = false;
            int blocked = 0;
            for (float t = 0f; t < 40f && fired.Count < 3; t += Dt)
            {
                // 처음부터 맞는 쪽으로 막고 있는다(딱 맞춰 막은 것이 아니다).
                g.Tick(Dt, Robot, true, g.Side);
                staggered |= g.Step == GruntStep.Stagger;
                foreach (var e in g.Events)
                {
                    if (e.Kind == GruntEventKind.Blocked) blocked++;
                    if (e.Kind == GruntEventKind.CannonFired) fired.Add((e.Amount > 0.5f, Gap(g, Robot)));
                }
            }
            Assert.AreEqual(2, blocked, "두 번 베는 것을 다 막았다");
            Assert.IsFalse(staggered, "줄의 가운데라 막아도 틈이 나지 않는다");
            Assert.AreEqual(3, fired.Count);
            Assert.IsTrue(fired.All(x => Mathf.Abs(x.gap - g.Spec.shotDistance) < 2f), "멀리(50) 물러나서 쏜다");
            Assert.IsTrue(!fired[0].charged && !fired[1].charged && fired[2].charged, "마지막이 모아 쏘기다");
        }

        [Test]
        public void 쏘는_사이에_다가오면_남은_포만_버리고_줄의_마무리는_친다()
        {
            var g = Standing();
            g.ForceAt(g.Spec.shotMidDistance, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam);
            var robot = Robot;
            int fired = 0;
            var after = new List<GruntAttack>();
            for (float t = 0f; t < 40f && after.Count < 2; t += Dt)
            {
                if (fired > 0) robot = Vector3.MoveTowards(robot, g.Position, 8f * Dt);
                g.Tick(Dt, robot, false, PilotSide.Left);
                foreach (var e in g.Events)
                {
                    if (e.Kind == GruntEventKind.CannonFired) fired++;
                    if (e.Kind == GruntEventKind.TelegraphStarted && !GruntDuel.IsShot(e.Attack)) after.Add(e.Attack);
                }
            }
            Assert.Less(fired, 3, "다 쏘지 않았다");
            CollectionAssert.AreEqual(new[] { GruntAttack.Slide, GruntAttack.Slam }, after.ToArray(), "남은 포만 버리고 들어와서 벤다");
        }

        /// <summary>판단하는 보스를 오래 돌려 고른 줄들을 모은다(줄마다 예고가 시작된 공격의 차례).</summary>
        static List<List<GruntAttack>> Lines(GruntSpec spec, float seconds, GruntAttack[] pool = null, float hp = 1f)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null, true);
            if (pool != null) g.SetAttacks(pool);
            if (hp < 1f) g.StartAt(g.MaxHp * hp);
            var lines = new List<List<GruntAttack>>();
            int patterns = -1;
            for (float t = 0f; t < seconds; t += Dt)
            {
                // 맞는 쪽으로 계속 막고 있는다: 줄이 끝까지 간다.
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                {
                    if (e.Kind != GruntEventKind.TelegraphStarted) continue;
                    if (g.Patterns != patterns) { patterns = g.Patterns; lines.Add(new List<GruntAttack>()); }
                    lines[lines.Count - 1].Add(e.Attack);
                }
            }
            // 마지막 줄은 끝까지 못 갔을 수 있다.
            if (lines.Count > 0) lines.RemoveAt(lines.Count - 1);
            return lines;
        }

        [Test]
        public void 판단하는_보스는_포를_근접과_엮어서_쓰고_포가_든_줄은_마무리로_끝난다()
        {
            // 포격과 포를 엮은 줄이 풀린 체력(70% 아래)에서 본다.
            var lines = Lines(Spec(), 1500f, null, 0.65f);
            var gun = lines.Where(l => l.Any(GruntDuel.IsShot)).ToList();
            Assert.GreaterOrEqual(gun.Count, 8, "포가 든 줄이 여러 번 나온다");
            int mixed = gun.Count(l => l.Any(a => !GruntDuel.IsShot(a)));
            Assert.Greater(mixed, gun.Count - mixed, "근접과 엮인 줄이 포만 쏘는 줄보다 많다");
            foreach (var l in gun)
                Assert.AreNotEqual(GruntAttack.Shot, l[l.Count - 1], "보통 탄으로 끝나는 줄은 없다: " + string.Join(" ", l));
            // 근접으로 시작해서 포로 넘어가는 줄과, 포로 시작해서 근접으로 끝나는 줄이 둘 다 나온다.
            Assert.IsTrue(gun.Any(l => !GruntDuel.IsShot(l[0]) && l.Any(GruntDuel.IsShot)), "베고 빠지며 쏘는 줄");
            Assert.IsTrue(gun.Any(l => GruntDuel.IsShot(l[0]) && !GruntDuel.IsShot(l[l.Count - 1])), "쏘고 들어오는 줄");
            // 포가 든 줄이 잇달아 나오지 않는다.
            for (int i = 1; i < lines.Count; i++)
                Assert.IsFalse(lines[i].Any(GruntDuel.IsShot) && lines[i - 1].Any(GruntDuel.IsShot), "포가 든 줄이 잇달아 나왔다");
        }

        [Test]
        public void 뛰어_내려찍기가_있는_막에서는_포로_묶어_두고_뛰어든다()
        {
            // 공격 목록을 정해 준 확인용 판(줄을 쓰지 않고 목록에서 묶음을 고른다).
            var act2 = new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Kick, GruntAttack.Sweep, GruntAttack.Slide, GruntAttack.JumpSlam, GruntAttack.BigSlam, GruntAttack.Shot, GruntAttack.ChargedShot };
            var lines = Lines(Spec(), 1200f, act2);
            Assert.IsTrue(lines.Any(l => l.Count >= 2 && GruntDuel.IsShot(l[0]) && l[l.Count - 1] == GruntAttack.JumpSlam),
                "포로 시작해서 뛰어 내려찍기로 끝나는 줄이 나온다");
        }
    }
}
