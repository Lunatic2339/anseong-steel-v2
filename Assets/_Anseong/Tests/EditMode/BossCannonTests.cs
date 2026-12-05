using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 보스의 왼팔 포(2026-12-05): 멀리 물러나서 세 발씩 끊어 쏘고 모아 쏘기로 끝낸다. 포탄은 조준선이 멈춘 자리로 실제로 날아온다.
    /// 보통 탄은 방패로 막거나 계속 걸어서 벗어난다. 모아 쏜 탄은 그냥 막으면 절반이 들어오고, 딱 맞춰 막으면 되돌아가 보스가 맞는다.
    /// </summary>
    public class BossCannonTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntSpec Spec()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.lure = 0f; spec.evade = 0f;
            return spec;
        }

        /// <summary>로봇 앞 22에 서 있다가 포 묶음을 받은 보스.</summary>
        static GruntDuel Ranged(params GruntAttack[] sequence)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, Spec(), null, true);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            g.Force(sequence);
            return g;
        }

        [Test]
        public void 포는_멀리_물러난_뒤에_겨누기_시작한다()
        {
            var g = Ranged(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            Assert.IsTrue(g.Ranging);
            float waited = 0f;
            while (!g.Telegraphing && waited < 10f) { g.Tick(Dt, Robot, false, PilotSide.Left); waited += Dt; }
            Assert.AreEqual(GruntAttack.Shot, g.Attack);
            Assert.AreEqual(g.Spec.shotDistance, Vector3.Distance(g.Position, Robot), 2f, "쏘는 거리까지 물러났다");
            Assert.Less(waited, 4f, "뒷걸음으로 달려서 물러난다");
            Assert.IsTrue(g.Aiming && g.CannonUp);
        }

        [Test]
        public void 세_발씩_끊어_쏘고_모아_쏘기로_끝낸다()
        {
            var g = Ranged(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            var fired = new List<(float at, bool charged)>();
            for (float t = 0f; t < 40f && fired.Count < 7; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                foreach (var e in g.Events) if (e.Kind == GruntEventKind.CannonFired) fired.Add((t, e.Amount > 0.5f));
            }
            Assert.AreEqual(7, fired.Count);
            Assert.IsTrue(fired.Take(6).All(x => !x.charged) && fired[6].charged, "마지막만 모아 쏜 것이다");
            float inBurst = fired[1].at - fired[0].at, between = fired[3].at - fired[2].at, beforeCharged = fired[6].at - fired[5].at;
            Assert.Less(inBurst, 1.4f, "한 묶음 안에서는 1.4초 안에 다음 발이 나간다");
            Assert.AreEqual(inBurst, fired[2].at - fired[1].at, 0.05f);
            Assert.Greater(between, inBurst + 0.6f, "세 발을 쏘면 한 박자 쉰다");
            Assert.Greater(beforeCharged, 3f, "모아 쏘기는 오래 모은다");
            Assert.IsFalse(g.Ranging, "다 쏘면 다시 맞붙으러 온다");
        }

        [Test]
        public void 조준선은_걷는_로봇을_뒤따라오고_서_있으면_로봇에_멈춘다()
        {
            // 서 있는 로봇: 쏘는 순간 조준선이 로봇 위에 있다.
            var g = Ranged(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            for (float t = 0f; t < 20f; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                if (g.Events.Any(e => e.Kind == GruntEventKind.CannonFired)) break;
            }
            Assert.Less(Vector3.Distance(g.AimPoint, Robot), 0.1f);

            // 겨누기 시작할 때부터 옆으로 초속 8로 걷는 로봇: 쏠 때마다 조준선이 뒤에 처져 있다.
            g = Ranged(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            var robot = Robot;
            var behind = new List<float>();
            for (float t = 0f; t < 20f && behind.Count < 3; t += Dt)
            {
                if (g.CannonUp) robot += Vector3.right * 8f * Dt;
                g.Tick(Dt, robot, false, PilotSide.Left);
                if (g.Events.Any(e => e.Kind == GruntEventKind.CannonFired)) behind.Add(Vector3.Distance(g.AimPoint, robot));
            }
            Assert.AreEqual(3, behind.Count);
            Assert.IsTrue(behind.All(d => d > 4.5f), "세 발 모두 포탄이 닿는 거리(4.5) 밖을 겨눴다: " + string.Join(", ", behind.Select(d => d.ToString("0.0"))));
        }

        [Test]
        public void 모아_쏘기의_조준선은_걸어서_벗어나지_못한다()
        {
            var g = Ranged(GruntAttack.ChargedShot);
            var robot = Robot;
            float behind = -1f;
            for (float t = 0f; t < 20f && behind < 0f; t += Dt)
            {
                if (g.CannonUp) robot += Vector3.right * 8f * Dt;
                g.Tick(Dt, robot, false, PilotSide.Left);
                if (g.Events.Any(e => e.Kind == GruntEventKind.CannonFired)) behind = Vector3.Distance(g.AimPoint, robot);
            }
            Assert.Less(behind, 6.5f, "모아 쏜 탄이 닿는 거리(6.5) 안이다");
        }

        [Test]
        public void 쏘는_사이에_로봇이_바짝_다가오면_남은_발을_버리고_맞붙는다()
        {
            var g = Ranged(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            var robot = Robot;
            int fired = 0;
            for (float t = 0f; t < 40f; t += Dt)
            {
                // 첫 발이 나간 뒤로 보스에게 초속 8로 걸어간다.
                if (fired > 0) robot = Vector3.MoveTowards(robot, g.Position, 8f * Dt);
                g.Tick(Dt, robot, true, PilotSide.Right);
                fired += g.Events.Count(e => e.Kind == GruntEventKind.CannonFired);
                if (fired > 0 && !GruntDuel.IsShot(g.Attack) && g.Telegraphing) break;
            }
            Assert.Less(fired, 7, "다 쏘지 않았다");
            Assert.IsFalse(GruntDuel.IsShot(g.Attack), "근접 공격으로 넘어갔다");
        }

        // ── 포탄(교전 규칙) ──

        /// <param name="onMap">맵 위의 싸움터(동서로 긴 통로, 폭 66)에서 싸운다. 회색 상자 마당은 오른쪽이 6밖에 안 돼서 걸어서 벗어나는 것을 볼 수 없다.</param>
        static SkirmishSession Fight(bool onMap = false)
        {
            var settings = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
            var spec = settings.grunts[0].spec;
            spec.toughness = 1f; spec.firstTimeScale = 1f; spec.lure = 0f; spec.evade = 0f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            // 보스가 다가와 설 때까지.
            for (int i = 0; i < 2000 && s.State.gruntStep != GruntStep.Idle; i++) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(GruntStep.Idle, s.State.gruntStep);
            return s;
        }

        /// <summary>포 묶음이 끝날 때까지(포탄이 다 사라질 때까지) 돌린다. input은 틱마다의 로봇 입력.</summary>
        static List<SkirmishEventKind> Volley(SkirmishSession s, System.Func<SkirmishSession, MechInput> input, params GruntAttack[] sequence)
        {
            s.ForceBossPattern(sequence);
            var seen = new List<SkirmishEventKind>();
            int fired = 0;
            for (int i = 0; i < 3000; i++)
            {
                s.SetMech(input(s));
                s.Tick(Dt);
                foreach (var e in s.Events) { seen.Add(e.Kind); if (e.Kind == SkirmishEventKind.BossCannonFired) fired++; }
                if (fired >= sequence.Length && !s.State.shells.Any(x => x.kind >= ShellKind.CannonShell)) break;
            }
            Assert.AreEqual(sequence.Length, fired, "다 쏘지 않음");
            return seen;
        }

        static MechInput Guard(SkirmishSession s) => new MechInput { guard = true, guardDirection = s.State.gruntPosition - s.State.mech, guardSide = PilotSide.Right };

        [Test]
        public void 서_있으면_세_발을_다_맞고_방패를_들면_다_막는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = Volley(s, _ => default, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            Assert.AreEqual(3, seen.Count(k => k == SkirmishEventKind.MechHit));
            Assert.AreEqual(hull - 3f * s.Settings.bossShellDamage, s.State.hull, 0.01f);

            s = Fight();
            hull = s.State.hull;
            seen = Volley(s, Guard, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            Assert.AreEqual(3, seen.Count(k => k == SkirmishEventKind.ShellBlocked));
            Assert.AreEqual(hull, s.State.hull, 0.01f);
        }

        [Test]
        public void 계속_걸으면_포탄이_지나가서_뒤에서_터진다()
        {
            var s = Fight(onMap: true);
            float hull = s.State.hull;
            // 보스에서 로봇으로 가는 선의 옆쪽으로 걷는다.
            MechInput Walk(SkirmishSession x)
            {
                var toward = x.State.gruntPosition - x.State.mech; toward.y = 0f;
                return new MechInput { move = x.State.gruntAiming ? Vector3.Cross(Vector3.up, toward.normalized) : Vector3.zero };
            }
            var seen = Volley(s, Walk, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            Assert.GreaterOrEqual(seen.Count(k => k == SkirmishEventKind.ShellMissed), 2, "적어도 두 발은 빗나간다");
            Assert.GreaterOrEqual(s.State.hull, hull - s.Settings.bossShellDamage - 0.01f, "많아야 한 발 맞는다");
        }

        [Test]
        public void 모아_쏜_탄은_미리_막으면_절반이_들어온다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = Volley(s, Guard, GruntAttack.ChargedShot);
            CollectionAssert.Contains(seen, SkirmishEventKind.ShellBlocked);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.ShellReflected);
            Assert.AreEqual(hull - s.Settings.bossChargedDamage * 0.5f, s.State.hull, 0.01f);
        }

        [Test]
        public void 모아_쏜_탄을_딱_맞춰_막으면_되돌아가_보스가_맞고_틈이_열린다()
        {
            var s = Fight();
            float hull = s.State.hull, hp = s.State.gruntHp;
            // 포탄이 0.2초 안에 닿을 때 방패를 든다.
            MechInput Timed(SkirmishSession x)
            {
                var shell = x.State.shells.FirstOrDefault(k => k.kind == ShellKind.ChargedShell);
                bool close = shell != null && Vector3.Distance(shell.position, x.MechChest) / shell.velocity.magnitude <= 0.2f;
                return close ? Guard(x) : default;
            }
            var seen = Volley(s, Timed, GruntAttack.ChargedShot);
            CollectionAssert.Contains(seen, SkirmishEventKind.ShellReflected);
            CollectionAssert.Contains(seen, SkirmishEventKind.GruntPerfectBlock);
            CollectionAssert.Contains(seen, SkirmishEventKind.ReflectedHit);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.MechHit);
            Assert.AreEqual(hull, s.State.hull, 0.01f);
            Assert.AreEqual(hp - s.Settings.bossReflectDamage, s.State.gruntHp, 0.01f, "받아친 포탄의 피해가 온전히 들어간다");
            Assert.AreEqual(GruntStep.Stagger, s.State.gruntStep);
            Assert.Greater(s.State.gruntTimer, 3f, "긴 틈이 열린다");
        }

        [Test]
        public void 판단하는_보스는_근접_묶음을_친_뒤에야_포를_쓰고_잇달아_쓰지_않는다()
        {
            var spec = Spec();
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null, true);
            // 포격이 풀린 체력(80% 아래)에서 본다.
            g.StartAt(g.MaxHp * 0.75f);
            var leads = new List<bool>();     // 묶음의 첫 공격이 포였나
            int patterns = 0;
            for (float t = 0f; t < 600f && leads.Count < 30; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                if (g.Patterns != patterns && g.Telegraphing) { patterns = g.Patterns; leads.Add(GruntDuel.IsShot(g.Attack)); }
            }
            Assert.IsTrue(leads.Any(x => x), "포를 쓰는 묶음이 나온다");
            Assert.IsFalse(leads.Take(spec.shotAfterPatterns).Any(x => x), "처음 몇 묶음은 근접이다");
            for (int i = 1; i < leads.Count; i++) Assert.IsFalse(leads[i] && leads[i - 1], "포 묶음이 잇달아 나오지 않는다");
        }
    }
}
