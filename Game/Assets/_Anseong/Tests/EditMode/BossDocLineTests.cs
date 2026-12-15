using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 기획 문서(docs/기획-보스전.md) 7절의 줄(2026-12-05): 줄 열 개와 포를 엮은 줄 셋의 구성, 박자, 보스 체력에 따라 풀리는 차례,
    /// 근접 줄 두세 번 뒤에 물러나는 것, 2막의 첫 줄과 난무, 끝의 갈림, 모아 돌진의 빛깔(조금 모으면 흰빛, 많이 모으면 붉은빛), 던지는 물건 둘.
    /// </summary>
    public class BossDocLineTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        static GruntSpec Spec()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.evade = 0f;
            return spec;
        }

        /// <summary>로봇 앞 22에 서 있는 보스. hp는 처음 체력에 대한 비율.</summary>
        static GruntDuel Boss(float hp = 1f, GruntSpec spec = null)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec ?? Spec(), null, true);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            if (hp < 1f) g.StartAt(g.MaxHp * hp);
            return g;
        }

        struct Played { public BossLine line; public List<GruntAttack> attacks; }

        /// <summary>로봇은 제자리에서 맞는 쪽으로 계속 막는다. 보스가 고른 줄과 그 줄에서 예고가 시작된 공격을 차례로 모은다.</summary>
        static List<Played> Run(GruntDuel g, float seconds)
        {
            var lines = new List<Played>();
            for (float t = 0f; t < seconds; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                {
                    if (e.Kind != GruntEventKind.TelegraphStarted) continue;
                    if (g.BeatIndex == 1) lines.Add(new Played { line = g.Line, attacks = new List<GruntAttack>() });
                    if (lines.Count > 0) lines[lines.Count - 1].attacks.Add(e.Attack);
                }
            }
            // 마지막 줄은 끝까지 못 갔을 수 있다.
            if (lines.Count > 0) lines.RemoveAt(lines.Count - 1);
            return lines;
        }

        /// <summary>정해 준 줄 하나를 끝까지 치게 하고 예고가 시작된 공격을 모은다.</summary>
        static GruntAttack[] Beats(BossLine line, bool variants = false, GruntDuel boss = null)
        {
            var g = boss ?? Boss();
            g.ForceLine(line, variants);
            int patterns = g.Patterns;
            var seen = new List<GruntAttack>();
            for (float t = 0f; t < 80f && g.Patterns == patterns; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                    if (e.Kind == GruntEventKind.TelegraphStarted && g.Patterns == patterns) seen.Add(e.Attack);
            }
            Assert.AreNotEqual(patterns, g.Patterns, line + " 줄이 끝나지 않음");
            return seen.ToArray();
        }

        const GruntAttack Slam = GruntAttack.Slam, Swing = GruntAttack.Swing, Shot = GruntAttack.Shot;

        [Test]
        public void 줄_열_개와_포를_엮은_줄_셋이_문서의_구성대로_나온다()
        {
            CollectionAssert.AreEqual(new[] { Slam, Swing }, Beats(BossLine.LeftRight), "1 좌우 베기");
            CollectionAssert.AreEqual(new[] { GruntAttack.Kick, Slam }, Beats(BossLine.PushCut), "2 밀어내고 베기");
            CollectionAssert.AreEqual(new[] { Slam, Swing, Slam }, Beats(BossLine.Offbeat), "3 엇박 베기");
            CollectionAssert.AreEqual(new[] { Swing, GruntAttack.LowCut, GruntAttack.BigSlam }, Beats(BossLine.ShieldBreak), "4 방패 깨기");
            CollectionAssert.AreEqual(new[] { Swing, GruntAttack.Backhand, GruntAttack.Sweep }, Beats(BossLine.SweepEnd), "5 쓸어 마무리");
            var flurry = Beats(BossLine.Flurry);
            CollectionAssert.AreEqual(new[] { Slam, Swing, Slam, Swing }, flurry.Take(4).ToArray(), "6 난무의 앞 넷");
            Assert.AreEqual(5, flurry.Length);
            Assert.IsTrue(flurry[4] == GruntAttack.BigSlam || flurry[4] == GruntAttack.Sweep, "난무의 끝은 모아 베기나 회전 베기");
            CollectionAssert.AreEqual(new[] { Shot, Shot, Shot, Shot, Shot, Shot, GruntAttack.ChargedShot }, Beats(BossLine.Barrage), "7 포격");
            CollectionAssert.AreEqual(new[] { GruntAttack.Throw, GruntAttack.Throw, GruntAttack.Rush }, Beats(BossLine.Wreck), "8 구조물 던지기");
            CollectionAssert.AreEqual(new[] { GruntAttack.JumpSlam, GruntAttack.JumpSlam }, Beats(BossLine.Quake), "9 땅 울림(2026-12-12: 충격파를 빼고 뛰어 내려찍기 둘)");
            CollectionAssert.AreEqual(new[] { GruntAttack.Rush, GruntAttack.TurnCut }, Beats(BossLine.Rush), "10 모아 돌진");
            CollectionAssert.AreEqual(new[] { Shot, Shot, GruntAttack.Slide, Slam }, Beats(BossLine.ShootIn), "쏘고 들어오기");
            CollectionAssert.AreEqual(new[] { Swing, Slam, Shot, Shot, GruntAttack.ChargedShot }, Beats(BossLine.CutShoot), "베고 빠지며 쏘기");
            CollectionAssert.AreEqual(new[] { Shot, Shot, Shot, GruntAttack.Rush }, Beats(BossLine.ShootRush), "포로 몰아넣고 돌진");
        }

        [Test]
        public void 새_낱_동작은_오는_쪽이_정해져_있다()
        {
            Assert.AreEqual(PilotSide.Left, GruntDuel.IncomingSide(GruntAttack.LowCut));
            Assert.AreEqual(PilotSide.Right, GruntDuel.IncomingSide(GruntAttack.Backhand));
            Assert.AreEqual(PilotSide.Right, GruntDuel.IncomingSide(GruntAttack.TurnCut));
            Assert.AreEqual(BossStance.Low, GruntDuel.StanceOf(BossLine.ShieldBreak));
            Assert.AreEqual(BossStance.High, GruntDuel.StanceOf(BossLine.Flurry));
            Assert.AreEqual(BossStance.Twist, GruntDuel.StanceOf(BossLine.SweepEnd));
            Assert.AreEqual(BossStance.Mid, GruntDuel.StanceOf(BossLine.LeftRight));
        }

        [Test]
        public void 엇박_베기는_첫_일격을_오래_끌고_한_박자_쉰_뒤에_둘째가_바로_나온다()
        {
            var g = Boss();
            g.ForceLine(BossLine.Offbeat);
            var began = new List<(float at, float impactIn)>();
            var landed = new List<float>();
            for (float t = 0f; t < 30f && began.Count < 3; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                {
                    if (e.Kind == GruntEventKind.TelegraphStarted) began.Add((t, g.ImpactIn));
                    if (e.Kind == GruntEventKind.Blocked || e.Kind == GruntEventKind.RobotHit) landed.Add(t);
                }
            }
            Assert.AreEqual(3, began.Count);
            // 좌우 베기의 첫 일격과 견준다.
            var plain = Boss();
            plain.ForceLine(BossLine.LeftRight);
            float usual = 0f;
            for (float t = 0f; t < 10f && usual <= 0f; t += Dt)
            {
                plain.Tick(Dt, Robot, true, plain.Side);
                if (plain.Events.Any(e => e.Kind == GruntEventKind.TelegraphStarted)) usual = plain.ImpactIn;
            }
            Assert.Greater(began[0].impactIn, usual * 1.3f, "첫 일격은 든 채 오래 끈다");
            Assert.Less(began[1].impactIn, usual * 0.8f, "둘째는 바로 나온다");
            Assert.Greater(began[1].at - landed[0], g.Spec.beatRest * g.Tempo, "첫 일격과 둘째 사이에 한 박자 쉰다");
            Assert.Less(began[2].at - landed[1], g.Spec.beatRest * g.Tempo, "둘째와 셋째는 바로 이어진다");
        }

        [Test]
        public void 처음에는_좌우_베기와_밀어내고_베기만_나온다()
        {
            var lines = Run(Boss(), 300f).Select(x => x.line).ToList();
            Assert.Greater(lines.Count, 10);
            CollectionAssert.AreEquivalent(new[] { BossLine.LeftRight, BossLine.PushCut }, lines.Distinct().ToArray());
            for (int i = 1; i < lines.Count; i++) Assert.AreNotEqual(lines[i - 1], lines[i], "같은 줄을 잇달아 쓰지 않는다");
        }

        [Test]
        public void 체력이_깎이면_새_줄이_풀리고_풀린_줄을_먼저_보여_준다()
        {
            // 80~60%: 엇박 베기, 쓸어 마무리, 포격이 더해진다.
            var at75 = Run(Boss(0.75f), 400f).Select(x => x.line).ToList();
            CollectionAssert.AreEqual(new[] { BossLine.LeftRight, BossLine.PushCut, BossLine.Offbeat, BossLine.SweepEnd, BossLine.Barrage }, at75.Take(5).ToArray(),
                "아직 안 보여 준 줄을 차례로 먼저 보여 준다");
            CollectionAssert.AreEquivalent(new[] { BossLine.LeftRight, BossLine.PushCut, BossLine.Offbeat, BossLine.SweepEnd, BossLine.Barrage }, at75.Distinct().ToArray());
            // 60~40%: 방패 깨기, 모아 돌진이 더해진다. 포를 엮은 줄도 나온다. 2막의 줄은 아직 없다.
            var at55 = Run(Boss(0.55f), 900f).Select(x => x.line).Distinct().ToList();
            CollectionAssert.Contains(at55, BossLine.ShieldBreak);
            CollectionAssert.Contains(at55, BossLine.Rush);
            Assert.IsTrue(at55.Contains(BossLine.ShootIn) || at55.Contains(BossLine.CutShoot), "포를 근접과 엮은 줄");
            foreach (var later in new[] { BossLine.Quake, BossLine.Wreck, BossLine.Flurry, BossLine.ShootRush })
                CollectionAssert.DoesNotContain(at55, later);
        }

        [Test]
        public void 근접_줄을_두세_번_친_뒤에_물러나서_원거리_줄을_쓴다()
        {
            var lines = Run(Boss(0.55f), 1200f).Select(x => x.line).ToList();
            // 처음에는 새 줄을 차례로 보여 준다. 그 뒤부터 본다.
            lines = lines.Skip(8).ToList();
            Assert.Greater(lines.Count, 15);
            bool Ranged(BossLine l) => l == BossLine.Barrage || l == BossLine.Rush || l == BossLine.ShootIn || l == BossLine.CutShoot;
            int melee = 0, ranged = 0;
            foreach (var l in lines)
            {
                if (Ranged(l)) { ranged++; Assert.LessOrEqual(ranged, 1, "원거리 줄을 잇달아 쓰지 않는다"); melee = 0; }
                else { melee++; Assert.LessOrEqual(melee, 3, "근접 줄은 많아야 세 번"); ranged = 0; }
            }
            Assert.IsTrue(lines.Any(Ranged));
            for (int i = 1; i < lines.Count; i++) Assert.AreNotEqual(lines[i - 1], lines[i], "같은 줄을 잇달아 쓰지 않는다");
        }

        [Test]
        public void 이막의_첫_줄은_땅_울림이고_구조물_던지기가_더해진다()
        {
            var lines = Run(Boss(0.4f), 900f).Select(x => x.line).ToList();
            Assert.AreEqual(BossLine.Quake, lines[0]);
            CollectionAssert.Contains(lines, BossLine.Wreck);
            CollectionAssert.DoesNotContain(lines, BossLine.Flurry, "난무는 아직이다");
            Assert.AreEqual(1, lines.Count(l => l == BossLine.Quake) > 0 ? 1 : 0);
        }

        [Test]
        public void 난무는_정해진_체력에서_한_번씩만_나온다()
        {
            Assert.AreEqual(1, Run(Boss(0.2f), 900f).Count(x => x.line == BossLine.Flurry), "20%에서 한 번");
            Assert.AreEqual(2, Run(Boss(0.09f), 900f).Count(x => x.line == BossLine.Flurry), "9%까지 내려가면 한 번 더");
            Assert.AreEqual(0, Run(Boss(0.3f), 600f).Count(x => x.line == BossLine.Flurry));
        }

        [Test]
        public void 일막에서는_줄의_끝이_갈리지_않고_이막에서는_갈린다()
        {
            // 쓸어 마무리의 셋째: 1막에서는 늘 회전 베기, 2막에서는 내려치기일 때가 있다.
            var first = new List<GruntAttack>(); var second = new List<GruntAttack>();
            var a = Boss(); var b = Boss();
            for (int i = 0; i < 30; i++) { first.Add(Beats(BossLine.SweepEnd, false, a)[2]); second.Add(Beats(BossLine.SweepEnd, true, b)[2]); }
            Assert.IsTrue(first.All(x => x == GruntAttack.Sweep));
            CollectionAssert.Contains(second, GruntAttack.Sweep);
            CollectionAssert.Contains(second, Slam);
        }

        [Test]
        public void 밀어내고_베기는_이막에서_차인_로봇이_멀리_있으면_미끄러져_들어온다()
        {
            GruntAttack Second(float hp)
            {
                var g = Boss(hp);
                g.ForceLine(BossLine.PushCut, hp <= 0.4f);
                var robot = Robot;
                var seen = new List<GruntAttack>();
                bool kicked = false;
                for (float t = 0f; t < 20f && seen.Count < 2; t += Dt)
                {
                    // 차인 뒤로 12 물러난다.
                    if (kicked) robot = Vector3.MoveTowards(robot, Robot + Vector3.back * 12f, 30f * Dt);
                    g.Tick(Dt, robot, true, g.Side);
                    foreach (var e in g.Events)
                    {
                        if (e.Kind == GruntEventKind.TelegraphStarted) seen.Add(e.Attack);
                        if (e.Attack == GruntAttack.Kick && (e.Kind == GruntEventKind.Blocked || e.Kind == GruntEventKind.RobotHit || e.Kind == GruntEventKind.Whiffed)) kicked = true;
                    }
                }
                Assert.AreEqual(GruntAttack.Kick, seen[0]);
                return seen[1];
            }
            Assert.AreEqual(Slam, Second(1f), "1막에서는 늘 내려친다");
            Assert.AreEqual(GruntAttack.Slide, Second(0.4f), "2막에서는 쫓아 들어온다");
        }

        [Test]
        public void 처음_나오는_줄은_예고가_길다()
        {
            var spec = Spec();
            spec.firstTimeScale = 1.5f;
            var g = Boss(1f, spec);
            var first = new Dictionary<BossLine, List<float>>();
            for (float t = 0f; t < 200f; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                if (g.Events.Any(e => e.Kind == GruntEventKind.TelegraphStarted) && g.BeatIndex == 1)
                {
                    if (!first.ContainsKey(g.Line)) first[g.Line] = new List<float>();
                    first[g.Line].Add(g.ImpactIn);
                }
            }
            foreach (var line in new[] { BossLine.LeftRight, BossLine.PushCut })
            {
                Assert.Greater(first[line].Count, 2);
                Assert.AreEqual(1.5f, first[line][0] / first[line][1], 0.05f, line + ": 처음에만 1.5배");
                Assert.AreEqual(first[line][1], first[line][2], 0.01f);
            }
        }

        [Test]
        public void 땅_울림_줄은_물러난_자리에서_뛰어들고_곧바로_한_번_더_뛴다()
        {
            // 2026-12-12 선우: 충격파(발 구르기)는 없앤다. 뛰어 내려찍기 둘: 물러난 자리에서 뛰어들고, 내려앉은 자리에서 빠르게 한 번 더.
            var g = Boss();
            g.ForceLine(BossLine.Quake);
            var from = new List<float>();
            var holds = new List<float>();
            for (float t = 0f; t < 40f && from.Count < 2; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                foreach (var e in g.Events)
                    if (e.Kind == GruntEventKind.TelegraphStarted) { from.Add(Vector3.Distance(g.Position, Robot)); holds.Add(g.ImpactIn); }
            }
            Assert.AreEqual(g.Spec.quakeDistance, from[0], 2f, "물러난 자리에서 뛰어든다");
            Assert.Less(from[1], 25f, "둘째는 내려앉은 자리에서");
            Assert.Less(holds[1], holds[0] * 0.75f, "둘째는 빠르다");
            for (float t = 0f; t < 10f && g.Attack == GruntAttack.JumpSlam && g.Telegraphing; t += Dt) g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.Less(Vector3.Distance(g.Position, Robot), 25f);
        }

        // ── 모아 돌진의 빛깔 ──

        /// <summary>모아 돌진 줄을 정해 준 단계까지 모아 치게 한다. guard는 닿기까지 남은 초를 받는다. 로봇은 walk가 true를 돌려주는 동안 옆으로 초속 8로 움직인다.</summary>
        static List<GruntEvent> Rush(GruntDuel g, int level, System.Func<float, bool> guard, System.Func<GruntDuel, bool> walk = null)
        {
            g.ForceLine(BossLine.Rush);
            g.ForceCharge = level;
            var robot = Robot;
            var seen = new List<GruntEvent>();
            for (float t = 0f; t < 40f; t += Dt)
            {
                bool rushing = g.Telegraphing && g.Attack == GruntAttack.Rush;
                if (rushing && walk != null && walk(g)) robot += Vector3.right * 8f * Dt;
                g.Tick(Dt, robot, rushing && guard(g.ImpactIn), PilotSide.Left);
                seen.AddRange(g.Events);
                if (g.Events.Any(e => e.Attack == GruntAttack.Rush && (e.Kind == GruntEventKind.RobotHit || e.Kind == GruntEventKind.PerfectBlocked || e.Kind == GruntEventKind.ThrustPassed))) break;
            }
            return seen;
        }

        [Test]
        public void 흰빛_돌진을_쳐내도_이어지는_가로_베기까지_막아야_튕겨난다()
        {
            var g = Boss();
            bool red = false;
            g.ForceLine(BossLine.Rush); g.ForceCharge = 1;
            var seen = new List<GruntEvent>();
            for (float t = 0f; t < 40f; t += Dt)
            {
                bool rushing = g.Telegraphing && g.Attack == GruntAttack.Rush;
                g.Tick(Dt, Robot, rushing && g.ImpactIn <= 0.2f, PilotSide.Left);
                red |= g.Red;
                seen.AddRange(g.Events);
                if (g.Events.Any(e => e.Kind == GruntEventKind.RobotHit || e.Kind == GruntEventKind.PerfectBlocked)) break;
            }
            Assert.IsFalse(red, "끝까지 흰빛");
            Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.PerfectBlocked));
            Assert.AreEqual(GruntStep.Recover, g.Step);
            Assert.AreEqual(1, g.PlannedLeft);
            for (float t = 0f; t < 15f && g.Step != GruntStep.Stagger; t += Dt)
                g.Tick(Dt, Robot, true, g.Side);
            Assert.AreEqual(GruntAttack.TurnCut, g.Attack);
            Assert.AreEqual(0, g.PlannedLeft);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
        }

        [Test]
        public void 조금_모은_돌진은_빨라서_걸어서는_못_벗어난다()
        {
            var g = Boss();
            // 예고가 시작될 때부터 계속 걷는다.
            var seen = Rush(g, 1, _ => false, _ => true);
            Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.RobotHit), "출발한 순간의 자리로 빠르게 와서 맞는다");
        }

        [Test]
        public void 많이_모은_돌진은_붉은빛이고_쳐낼_수_없고_걸어서_벗어난다()
        {
            foreach (int level in new[] { 2, 3 })
            {
                // 닿는 순간 막아도 튕겨나지 않고 절반이 들어온다.
                var g = Boss();
                var seen = Rush(g, level, left => left <= 0.2f);
                Assert.IsFalse(seen.Any(e => e.Kind == GruntEventKind.PerfectBlocked), level + "단계는 쳐낼 수 없다");
                var hit = seen.Single(e => e.Kind == GruntEventKind.RobotHit);
                Assert.AreEqual(g.Spec.rushDamage * (0.5f + 0.25f * level) * 0.5f, hit.Amount, 0.01f);
                // 붉은빛이 된 뒤부터 걸으면 벗어난다.
                g = Boss();
                bool white = false;
                seen = Rush(g, level, _ => false, x => { white |= x.Step == GruntStep.Hold && !x.Red; return x.Red; });
                Assert.IsTrue(white, "처음에는 흰빛이다(첫 단계)");
                Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.ThrustPassed), level + "단계: 붉은빛을 보고 걸으면 헛찌른다");
            }
        }

        [Test]
        public void 모으는_단계가_하나씩_오른다()
        {
            var g = Boss();
            g.ForceLine(BossLine.Rush); g.ForceCharge = 3;
            var stages = new List<int>();
            for (float t = 0f; t < 40f; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                if (g.Attack == GruntAttack.Rush && g.Telegraphing && (stages.Count == 0 || stages[stages.Count - 1] != g.ChargeStage)) stages.Add(g.ChargeStage);
                if (g.Events.Any(e => e.Kind == GruntEventKind.RobotHit)) break;
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, stages.ToArray());
        }

        [Test]
        public void 돌진이_맞거나_막히면_돌아서며_벤다_빗나가면_줄이_끊긴다()
        {
            // 맞았다: 돌아서며 가로 베기가 이어지고, 맞붙는 거리까지 들어온다.
            var g = Boss();
            Rush(g, 2, _ => false);
            bool turned = false;
            for (float t = 0f; t < 10f; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                turned |= g.Events.Any(e => e.Kind == GruntEventKind.TelegraphStarted && e.Attack == GruntAttack.TurnCut);
                if (g.Events.Any(e => e.Attack == GruntAttack.TurnCut && e.Kind == GruntEventKind.RobotHit)) break;
            }
            Assert.IsTrue(turned);
            Assert.AreEqual(g.Settings.engageDistance, Vector3.Distance(g.Position, Robot), 1f);
            // 빗나갔다: 줄이 끊기고 틈이 난다.
            g = Boss();
            var seen = Rush(g, 2, _ => false, x => x.Red);
            Assert.IsTrue(seen.Any(e => e.Kind == GruntEventKind.ThrustPassed));
            Assert.AreEqual(0, g.PlannedLeft);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
        }

        // ── 교전 규칙 ──

        static SkirmishSession Fight()
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            var spec = settings.grunts[0].spec;
            spec.firstTimeScale = 1f; spec.evade = 0f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            for (int i = 0; i < 2000 && s.State.gruntStep != GruntStep.Idle; i++) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(GruntStep.Idle, s.State.gruntStep);
            return s;
        }

        static MechInput Guard(SkirmishState st) => new MechInput { guard = true, guardDirection = st.gruntPosition - st.mech, guardSide = st.gruntSide };

        [Test]
        public void 상태에_줄과_몇째_일격인지와_빛깔이_나온다()
        {
            var s = Fight();
            s.ForceBossDocLine(BossLine.ShieldBreak);
            s.SetMech(default); s.Tick(Dt);
            Assert.AreEqual(BossLine.ShieldBreak, s.State.gruntLine);
            Assert.AreEqual(0, s.State.gruntBeat, "아직 자세를 잡는 중");
            for (int i = 0; i < 1000 && s.State.gruntBeat == 0; i++) { s.SetMech(Guard(s.State)); s.Tick(Dt); }
            Assert.AreEqual(1, s.State.gruntBeat);
            Assert.AreEqual(GruntAttack.Swing, s.State.gruntAttack);
            Assert.IsFalse(s.State.gruntRed);
            // 쓸어 마무리의 끝(회전 베기)은 붉은빛이다.
            s = Fight();
            s.ForceBossDocLine(BossLine.SweepEnd);
            bool red = false, redElsewhere = false;
            for (int i = 0; i < 2000 && s.BossPlannedLeft + (s.State.gruntStep == GruntStep.Idle ? 0 : 1) > 0; i++)
            {
                s.SetMech(Guard(s.State)); s.Tick(Dt);
                if (s.State.gruntLine != BossLine.SweepEnd) break;
                if (s.State.gruntAttack == GruntAttack.Sweep) red |= s.State.gruntRed; else redElsewhere |= s.State.gruntRed;
            }
            Assert.IsTrue(red);
            Assert.IsFalse(redElsewhere, "줄 하나에 붉은빛은 하나뿐이다");
        }

        /// <summary>던진 것 하나가 끝날 때까지 돌린다.</summary>
        static List<SkirmishEventKind> Thrown(SkirmishSession s, int kind, System.Func<SkirmishState, MechInput> input, out ShellKind flew)
        {
            s.ForceBossBeats(0f, new Beat { attack = GruntAttack.Throw, kind = (byte)kind });
            var seen = new List<SkirmishEventKind>();
            bool thrown = false;
            flew = ShellKind.Missile;
            for (int i = 0; i < 4000; i++)
            {
                s.SetMech(input(s.State));
                s.Tick(Dt);
                foreach (var e in s.Events) { seen.Add(e.Kind); thrown |= e.Kind == SkirmishEventKind.WreckThrown; }
                foreach (var shell in s.State.shells) if (shell.kind == ShellKind.Wreck || shell.kind == ShellKind.Pipe) flew = shell.kind;
                if (thrown && s.State.shells.Count == 0) break;
            }
            Assert.IsTrue(thrown, "던지지 않음");
            return seen;
        }

        [Test]
        public void 던진_파이프는_곧게_와서_방패로_막으면_피해가_없고_못_막으면_맞는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = Thrown(s, 1, Guard, out var flew);
            Assert.AreEqual(ShellKind.Pipe, flew);
            CollectionAssert.Contains(seen, SkirmishEventKind.ShellBlocked);
            Assert.AreEqual(hull, s.State.hull, 0.01f);

            s = Fight();
            seen = Thrown(s, 1, _ => default, out flew);
            CollectionAssert.Contains(seen, SkirmishEventKind.MechHit);
            Assert.AreEqual(hull - s.Settings.grunts[0].spec.pipeDamage, s.State.hull, 0.01f);

            // 쇳덩이는 그대로다: 막아도 절반이 들어온다.
            s = Fight();
            Thrown(s, 0, Guard, out flew);
            Assert.AreEqual(ShellKind.Wreck, flew);
            Assert.AreEqual(hull - s.Settings.grunts[0].spec.throwDamage * 0.5f, s.State.hull, 0.01f);
        }

        [Test]
        public void 빠른_충격파는_더_빨리_퍼진다()
        {
            float Speed(int kind)
            {
                var s = Fight();
                s.ForceBossBeats(0f, new Beat { attack = GruntAttack.Quake, kind = (byte)kind });
                for (int i = 0; i < 2000; i++)
                {
                    s.SetMech(default); s.Tick(Dt);
                    var wave = s.State.shells.FirstOrDefault(x => x.kind == ShellKind.Shockwave);
                    if (wave != null) return wave.velocity.magnitude;
                }
                Assert.Fail("충격파가 나오지 않음");
                return 0f;
            }
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            Assert.AreEqual(spec.quakeSpeed, Speed(0), 0.01f);
            Assert.AreEqual(spec.quakeSpeed * spec.quakeQuick, Speed(1), 0.01f);
        }

        [Test]
        public void 막은_둘이고_이막에_들어갈_때_검만_잃는다()
        {
            var settings = SkirmishSettings.BossAct1();
            Assert.AreEqual(1, settings.grunts[0].acts.Length, "둘째 막 하나뿐");
            Assert.AreEqual(0.4f, settings.grunts[0].acts[0].belowHp / settings.grunts[0].spec.hp, 0.001f, "40%에서 넘어간다");
            Assert.AreEqual(settings.grunts[0].spec.variantsAt, settings.grunts[0].acts[0].belowHp / settings.grunts[0].spec.hp, 0.001f, "줄의 끝이 갈리는 선과 같다");
            settings.intro = true;
            settings.singlePlayer = true;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            // 앞 장면을 넘겨 싸움에서 시작하고, 보스가 자리를 잡으면 운영자가 막을 넘긴다.
            for (int i = 0; i < 8 && s.State.stage != SceneStage.Fight; i++) { s.SkipStage(); s.Tick(Dt); }
            for (int i = 0; i < 3000 && s.State.gruntStep != GruntStep.Idle; i++) { s.SetMech(default); s.Tick(Dt); }
            s.SkipStage();
            for (int i = 0; i < 3000 && !s.State.swordBroken; i++) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(1, s.State.act);
            Assert.IsTrue(s.State.swordBroken, "검이 부러진다");
            Assert.IsFalse(s.State.shieldBroken, "방패는 끝까지 있다");
        }
    }
}
