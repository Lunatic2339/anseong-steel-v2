using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>보스전의 규칙: 대검 왼쪽 베기와 오른쪽 베기, 튕겨난 동안에만 피해, 스캔과 약점 사격, 자폭 드론. 막은 둘이다(기획 문서 2절): 체력 480(40%)에서 검을 잃고 2막, 60에서 마무리(BossFinaleTests). 줄의 구성과 차례는 BossDocLineTests.</summary>
    public class BossActTests
    {
        const float Dt = 0.02f;
        static readonly Vector3 Robot = new Vector3(0f, 0f, 65f);

        /// <summary>
        /// 규칙(피해, 시간, 판정)을 재는 시험은 공격을 정해진 순서로 치는 보스로 한다. 판단(상황을 보고 고르기)은 아래의 판단 시험에서 따로 본다.
        /// </summary>
        static GruntSpec BossSpec()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.brain = false;
            spec.tempo = 1f;
            spec.toughness = 1f;
            spec.damageScale = 1f; spec.recoil = 0f;
            spec.attacks = new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam };
            spec.comboFlow = false; spec.comboMercy = 0f;
            return spec;
        }

        /// <summary>상황을 보고 공격 목록에서 묶음을 고르는 보스(줄을 쓰지 않는 확인용 판의 판단. 실제 보스전의 줄은 BossDocLineTests에서 본다).</summary>
        static GruntSpec ThinkingSpec(int seed = 7)
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            Assert.IsTrue(spec.brain, "보스전의 보스는 판단을 켠 채로 나온다");
            spec.lines = null;
            spec.firstTimeScale = 1f;
            spec.brainSeed = seed;
            // 판단을 재는 시험이다: 튕겨나 밀려나는 것은 끈다.
            spec.recoil = 0f;
            spec.attacks = new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Feint, GruntAttack.Thrust, GruntAttack.BigSlam, GruntAttack.AimHeli, GruntAttack.CallSwarm };
            return spec;
        }

        /// <summary>보스가 고른 공격을 count개 모은다. play는 로봇이 어떻게 구는가(막는가, 어디에 있는가).</summary>
        static List<GruntAttack> Chosen(GruntDuel g, int count, System.Func<GruntDuel, (Vector3 robot, bool guard)> play, System.Action<GruntDuel> each = null)
        {
            var list = new List<GruntAttack>();
            var last = g.Step;
            for (int i = 0; i < 200000 && list.Count < count; i++)
            {
                var (robot, guard) = play(g);
                g.Tick(Dt, robot, guard, g.Side);
                each?.Invoke(g);
                if (g.Step == GruntStep.Rise && last != GruntStep.Rise) list.Add(g.Attack);
                last = g.Step;
            }
            return list;
        }

        [Test]
        public void 대비_P1이_휘두르기_시작하면_옆으로_빠져_피하고_되받아친다()
        {
            var spec = ThinkingSpec();
            spec.evade = 1f;
            var g = Boss(spec);
            var from = g.Position;
            g.RobotSwinging = true;
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.IsTrue(Has(g, GruntEventKind.Evaded));
            Assert.Greater(g.EvadeLeft, 0.5f);
            Assert.AreEqual(PunchResult.OutOfReach, g.Punch(25f), "피하는 중에는 닿지 않는다");
            for (int i = 0; i < 40; i++) g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.Greater(Vector3.Distance(from, g.Position), 6f, "옆으로 8쯤 빠진다");
            Assert.AreEqual(22f, Vector3.Distance(Robot, g.Position), 2f, "거리는 그대로다(옆으로 돈다)");
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.IsTrue(g.Attack == GruntAttack.Slam || g.Attack == GruntAttack.Swing, "되받아치는 것은 내려치기나 휘두르기");
            // 방금 피했으면 바로 또 피하지는 못한다.
            RunUntil(g, x => x.Step == GruntStep.Idle);
            g.RobotSwinging = false; g.Tick(Dt, Robot, false, PilotSide.Left);
            g.RobotSwinging = true; g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.IsFalse(Has(g, GruntEventKind.Evaded));
        }

        [Test]
        public void 대비_피하지_않게_두면_피하지_않는다()
        {
            var spec = ThinkingSpec();
            spec.evade = 0f;
            var g = Boss(spec);
            g.RobotSwinging = true;
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.IsFalse(Has(g, GruntEventKind.Evaded));
            Assert.AreEqual(PunchResult.Bounced, g.Punch(25f));
        }

        [Test]
        public void 대비_포를_퍼부으면_대검으로_가리고_그동안_P1의_검이_두_배로_흔든다()
        {
            var spec = ThinkingSpec();
            spec.evade = 0f; spec.coverHits = 12; spec.coverSeconds = 1.6f;
            var g = Boss(spec);
            for (int i = 0; i < 11; i++) g.CannonHit(4f);
            Assert.AreEqual(0f, g.CoverLeft);
            float before = g.Posture;
            g.CannonHit(4f);
            Assert.AreEqual(1.6f, g.CoverLeft, 0.01f);
            Assert.IsTrue(Has(g, GruntEventKind.Covered));
            // 가리는 동안 포는 자세를 흔들지 못한다.
            float covered = g.Posture;
            for (int i = 0; i < 5; i++) g.CannonHit(4f);
            Assert.AreEqual(covered, g.Posture);
            // P1의 검은 두 배로 흔든다.
            g.Punch(25f);
            Assert.AreEqual(covered + 50f, g.Posture, 0.01f);
            // 가리는 동안에는 공격을 시작하지 않는다.
            for (float t = 0f; t < 1.4f; t += Dt) g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step);
            Assert.Greater(before + 1f, 0f);
        }

        [Test]
        public void 뒤로_빠지기_0초45에_10을_물러나고_3초_뒤에_다시_쓸_수_있다()
        {
            var s = Fight(new[] { GruntAttack.Slam });
            Play(s, 1f, mech: false, gunner: false);
            var from = s.State.mech;
            var away = (from - s.State.gruntPosition); away.y = 0f; away.Normalize();
            void Step(bool dash, float seconds)
            {
                for (float t = 0f; t < seconds - 1e-4f; t += Dt) { s.SetMech(new MechInput { dash = dash }); s.SetGunner(default); s.Tick(Dt); }
            }
            Step(true, 0.2f);
            float half = Vector3.Dot(s.State.mech - from, away);
            Assert.Greater(half, 6f, "처음에 빠르다: 절반의 시간에 절반보다 훨씬 많이 간다");
            Step(true, 0.3f);
            Assert.AreEqual(10f, Vector3.Dot(s.State.mech - from, away), 0.3f);
            Assert.Greater(s.State.dashCool, 2f);
            // 누른 채로 있어도, 바로 다시 눌러도 또 빠지지 않는다.
            Step(false, 0.1f); Step(true, 0.5f);
            Assert.AreEqual(10f, Vector3.Dot(s.State.mech - from, away), 0.3f);
            // 3초가 지나면 다시 된다.
            Step(false, 2.5f); Step(true, 0.5f);
            Assert.AreEqual(14f, Vector3.Dot(s.State.mech - from, away), 0.3f, "다시 빠지되 마당 끝(뒤로 14)에서 멈춘다");
        }

        [Test]
        public void 로봇의_몸이_보스_쪽으로_천천히_돈다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.droneEvery = 0f;
            Assert.Greater(settings.mechTurnSpeed, 0f);
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            float before = 0f, fastest = 0f, widest = 0f;
            for (float t = 0f; t < 60f; t += Dt)
            {
                // 방패는 보스 쪽을 덮는다(포탄과 땅 울림도 막는다).
                s.SetMech(new MechInput { guard = true, guardSide = s.State.gruntSide, guardDirection = s.State.gruntPosition - s.State.mech }); s.SetGunner(default); s.Tick(Dt);
                // 재기동해서 처음 자리로 돌아간 것은 몸을 돌린 것이 아니다.
                if (s.State.phase == SkirmishPhase.Fighting) fastest = Mathf.Max(fastest, Mathf.Abs(Mathf.DeltaAngle(before, s.State.mechTurn)) / Dt);
                before = s.State.mechTurn;
                widest = Mathf.Max(widest, Mathf.Abs(s.State.mechTurn));
                if (s.State.phase != SkirmishPhase.Fighting || !s.State.GruntAlive || s.State.gruntStep == GruntStep.Approach) continue;
                var to = s.State.gruntPosition - s.State.mech;
                float want = Mathf.DeltaAngle(settings.mechYaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                // 보스의 걸음(초속 9, 거리 20쯤이면 1초에 25도)을 느린 몸이 다 따라가지는 못한다. 크게 뒤처지지만 않으면 된다.
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(s.State.mechTurn, want)), 45f, $"t={t:0.0}");
            }
            Assert.LessOrEqual(fastest, settings.mechTurnSpeed + 0.01f, "정해진 빠르기보다 빨리 돌지 않는다");
            Assert.Greater(widest, 10f, "보스가 둘레를 돌면 몸이 따라 돈다");
        }

        [Test]
        public void 튕겨난_보스가_뒤로_밀려난다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.droneEvery = 0f; settings.mechTurnSpeed = 0f;
            var spec = settings.grunts[0].spec;
            spec.brain = false; spec.tempo = 1f; spec.firstTimeScale = 1f; spec.attacks = new[] { GruntAttack.Slam };
            Assert.Greater(spec.recoil, 0f);
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            float near = -1f, far = -1f;
            bool was = false;
            for (float t = 0f; t < 40f && far < 0f; t += Dt)
            {
                // 닿는 순간에 맞춰 막는다(딱 맞춰 막으면 보스가 튕겨난다).
                bool guard = s.State.gruntStep == GruntStep.Strike && s.State.gruntImpactIn <= 0.15f;
                s.SetMech(new MechInput { guard = guard, guardSide = s.State.gruntSide }); s.SetGunner(default); s.Tick(Dt);
                bool now = s.State.gruntStep == GruntStep.Stagger;
                float d = Vector3.Distance(s.State.gruntPosition, s.State.mech);
                if (now && !was) near = d;
                if (now && near >= 0f && s.State.gruntTimer < 0.3f) far = d;
                was = now;
            }
            Assert.GreaterOrEqual(near, 0f, "튕겨나지 않았다");
            Assert.AreEqual(spec.recoil, far - near, 1f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 시연_쳐낸_직후_첫_검만_강화되고_방패는_쉬면_회복한다(bool perfect)
        {
            var g = Boss(BossSpec(), true);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            g.ContactRules = true;
            RunUntil(g, x => x.Step == GruntStep.Strike, !perfect);
            g.Touch(new BossTouch { blade = TouchKind.Shield });
            g.Tick(Dt, Robot, true, g.Side);
            Assert.AreEqual(perfect ? 1f : 0.75f, g.GuardEnergy, 0.001f);
            Assert.AreEqual(perfect ? 0.35f : 0.1f, g.PostureFraction, 0.001f);
            float hp = g.Hp;
            g.Punch(40f);
            Assert.AreEqual(perfect ? 60f : 40f, hp - g.Hp, 0.01f);
            Assert.AreEqual(perfect, g.HeavyHit);
            hp = g.Hp;
            g.Punch(40f);
            Assert.AreEqual(40f, hp - g.Hp, 0.01f);
            for (int i = 0; i < 40; i++) g.Tick(Dt, Robot, false, g.Side);
            Assert.AreEqual(1f, g.GuardEnergy);
        }

        [Test]
        public void 시연_두_번_연속_쳐내면_즉시_긴_틈이_열린다()
        {
            var g = Boss(ThinkingSpec(), true);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            g.Force(GruntAttack.Swing, GruntAttack.Slam);
            g.ContactRules = true;
            for (int i = 1; i <= 2; i++)
            {
                RunUntil(g, x => x.Step == GruntStep.Strike);
                g.Touch(new BossTouch { blade = TouchKind.Shield });
                g.Tick(Dt, Robot, true, g.Side);
                Assert.IsTrue(Has(g, GruntEventKind.PerfectBlocked));
                Assert.AreEqual(i == 1 ? GruntStep.Recover : GruntStep.Stagger, g.Step);
            }
            Assert.IsTrue(g.Broken);
            Assert.Greater(g.Timer, 4.9f);
            Assert.AreEqual(0f, g.PostureFraction);
        }

        [Test]
        public void 시연_네번째_주먹은_강타이고_쉬면_첫타부터()
        {
            var g = FistOpening(true);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            foreach (float expected in new[] { 25f, 30f, 40f, 60f })
            {
                float hp = g.Hp;
                g.Punch(25f);
                Assert.AreEqual(expected, hp - g.Hp, 0.01f);
                Assert.AreEqual(expected == 60f, g.HeavyHit);
            }
            Assert.IsTrue(g.Driven);
            Assert.AreEqual(PunchResult.OutOfReach, g.Punch(25f));
            for (int i = 0; i < 120; i++) g.Tick(Dt, Robot, false, g.Side);
            Assert.IsFalse(g.Driven);
            Assert.AreEqual(0, g.FistChain);

            g = FistOpening(true);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            g.Punch(25f);
            g.Punch(25f);
            for (int i = 0; i < 80; i++) g.Tick(Dt, Robot, false, g.Side);
            Assert.AreEqual(0, g.FistChain);
            float before = g.Hp;
            g.Punch(25f);
            Assert.AreEqual(25f, before - g.Hp, 0.01f);
        }

        static GruntDuel FistOpening(bool perfect)
        {
            var spec = BossSpec();
            spec.recoil = 6f;
            var g = Boss(spec, true);
            g.FistCounterDistance = SkirmishSettings.BossAct1().fistCounterDistance;
            g.ContactRules = true;
            RunUntil(g, x => x.Step == GruntStep.Strike, !perfect);
            g.Touch(new BossTouch { blade = TouchKind.Shield });
            g.Tick(Dt, Robot, true, g.Side);
            Assert.IsTrue(Has(g, perfect ? GruntEventKind.PerfectBlocked : GruntEventKind.Blocked));
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            return g;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 주먹_반격은_쳐냈을_때만_가까워지고_일반_막기는_그_자리에_남는다(bool perfect)
        {
            var g = FistOpening(perfect);
            float start = Vector3.Distance(g.Position, Robot);
            float end = perfect ? g.FistCounterDistance : start;
            g.Tick(Dt, Robot, false, g.Side);
            if (perfect) Assert.That(Vector3.Distance(g.Position, Robot), Is.InRange(end + 0.01f, start - 0.01f));
            for (int i = 0; i < 50; i++) g.Tick(Dt, Robot, false, g.Side);
            Assert.AreEqual(end, Vector3.Distance(g.Position, Robot), 0.01f);
            Assert.AreEqual(PunchResult.Hit, g.Punch(25f));
        }

        [TestCase(-5f)]
        [TestCase(3f)]
        public void 쳐낸_뒤_보스는_물러나는_플레이어를_쫓지_않고_접근하면_일찍_멈춘다(float move)
        {
            var g = FistOpening(true);
            var moved = Robot + Vector3.forward * move;
            for (int i = 0; i < 50; i++) g.Tick(Dt, moved, false, g.Side);
            Assert.AreEqual(g.FistCounterDistance + Mathf.Max(0f, -move), Vector3.Distance(g.Position, moved), 0.01f);
        }

        // ── 1인 보스의 공격(2026-12-04) ──

        static GruntDuel One(GruntAttack attack, float away = 22f)
        {
            var spec = BossSpec();
            spec.attacks = new[] { attack };
            spec.firstTimeScale = 1f;
            return new GruntDuel(Robot + Vector3.forward * away, spec, null) ;
        }

        /// <summary>닿는 순간까지 돌리고 그 틱의 사건을 돌려준다. robot은 그 순간까지 로봇이 있을 자리를 정한다.</summary>
        static List<GruntEventKind> ToImpact(GruntDuel g, System.Func<GruntDuel, Vector3> robot, System.Func<GruntDuel, bool> guard, PilotSide side = PilotSide.Right)
        {
            for (float t = 0f; t < 30f; t += Dt)
            {
                bool striking = g.Step == GruntStep.Strike;
                g.Tick(Dt, robot(g), guard(g), side);
                if (striking && g.Step != GruntStep.Strike) return g.Events.Select(e => e.Kind).ToList();
            }
            Assert.Fail("닿지 않음. 상태: " + g.Step);
            return null;
        }

        [Test]
        public void 발차기는_어느_쪽으로든_막으면_되고_막아도_틈은_나지_않는다()
        {
            var g = One(GruntAttack.Kick);
            var seen = ToImpact(g, _ => Robot, _ => true, PilotSide.Left);
            CollectionAssert.Contains(seen, GruntEventKind.Blocked);
            Assert.AreEqual(GruntStep.Recover, g.Step);
            g = One(GruntAttack.Kick);
            ToImpact(g, _ => Robot, _ => false);
            Assert.AreEqual(g.Spec.kickDamage, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount, 0.01f);
        }

        [Test]
        public void 시연_방패를_계속_들어_여력이_없어도_회전_베기를_막고_반격한다()
        {
            var g = One(GruntAttack.Sweep);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            for (int i = 0; i < 5; i++)
            {
                var seen = ToImpact(g, _ => Robot, _ => true);
                CollectionAssert.Contains(seen, GruntEventKind.Blocked);
                CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
                Assert.AreEqual(GruntStep.Stagger, g.Step);
            }
            Assert.AreEqual(0f, g.GuardEnergy);
        }

        [Test]
        public void 회전_베기는_막아도_절반이_들어오고_뒤로_빠지면_긴_틈이_난다()
        {
            var g = One(GruntAttack.Sweep);
            ToImpact(g, _ => Robot, _ => true);
            Assert.AreEqual(g.Spec.sweepDamage * 0.5f, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount, 0.01f);
            // 닿기 0.3초 전에 10을 물러난다.
            g = One(GruntAttack.Sweep);
            var at = g.Position;
            var seen = ToImpact(g, x => x.Step == GruntStep.Strike && x.ImpactIn < 0.3f ? Robot + Vector3.back * 10f : Robot, _ => false);
            CollectionAssert.Contains(seen, GruntEventKind.Whiffed);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.AreEqual(g.Spec.sweepStagger, g.Timer, 0.05f);
            for (int i = 0; i < 20; i++) g.Tick(Dt, Robot + Vector3.back * 10f, false, PilotSide.Left);
            Assert.Less(Vector3.Distance(at, g.Position), 0.5f, "헛친 것이지 튕겨난 것이 아니다: 밀려나지 않는다");
        }

        [Test]
        public void 뛰어_내려찍기는_뛰는_순간의_자리로_떨어지고_벗어나면_헛친다()
        {
            // 멀리(45)서 뛰어 들어온다.
            var g = One(GruntAttack.JumpSlam, 45f);
            var seen = ToImpact(g, _ => Robot, _ => false);
            CollectionAssert.Contains(seen, GruntEventKind.RobotHit);
            Assert.AreEqual(g.Spec.jumpDamage, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount, 0.01f);
            Assert.AreEqual(g.Spec.jumpLand, Vector3.Distance(g.Position, Robot), 0.5f, "로봇 앞에 내려앉는다");
            // 뛰어오른 뒤에 옆으로 10을 벗어난다.
            g = One(GruntAttack.JumpSlam, 45f);
            seen = ToImpact(g, x => x.Step == GruntStep.Strike ? Robot + Vector3.right * 10f : Robot, _ => false);
            CollectionAssert.Contains(seen, GruntEventKind.Whiffed);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.RobotHit);
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.AreEqual(g.Spec.jumpLand, Vector3.Distance(g.Position, Robot), 0.5f, "뛰는 순간 로봇이 있던 자리로 떨어졌다");
        }

        [Test]
        public void 미끄러져_베기는_물러난_로봇을_쫓아_들어와서_닿는다()
        {
            // 보스가 대검을 드는 것을 보고 로봇이 12를 물러난다. 보통 베기면 닿지 않는다.
            var back = Robot + Vector3.back * 12f;
            System.Func<GruntDuel, Vector3> retreat = x => x.Telegraphing ? back : Robot;
            var g = One(GruntAttack.Swing);
            CollectionAssert.Contains(ToImpact(g, retreat, _ => false), GruntEventKind.Whiffed);
            g = One(GruntAttack.Slide);
            // 대검을 오른손에 쥔 보스의 앞손 베기라 로봇의 왼쪽에서 들어온다(GruntDuel.IncomingSide).
            var seen = ToImpact(g, retreat, _ => true, PilotSide.Left);
            CollectionAssert.DoesNotContain(seen, GruntEventKind.Whiffed);
            Assert.AreEqual(GruntStep.Stagger, g.Step, "왼쪽으로 막으면 튕겨난다");
            Assert.AreEqual(22f, Vector3.Distance(g.Position, back), 0.5f, "맞붙는 거리까지 들어왔다");
        }

        [Test]
        public void 연속기의_가운데는_막아도_끊기지_않고_마지막을_막아야_틈이_난다()
        {
            var spec = ThinkingSpec(5);
            spec.attacks = new[] { GruntAttack.Slam, GruntAttack.Swing };
            spec.lure = 0f;
            Assert.IsTrue(spec.comboFlow);
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null);
            int flowed = 0, opened = 0, hits = 0;
            for (float t = 0f; t < 120f; t += Dt)
            {
                bool striking = g.Step == GruntStep.Strike;
                int left = g.PlannedLeft;
                // 미리 막고 있는다(딱 맞춘 것이 아니다).
                g.Tick(Dt, Robot, true, g.Side);
                if (!striking || g.Step == GruntStep.Strike) continue;
                hits += g.Events.Count(e => e.Kind == GruntEventKind.RobotHit);
                if (g.Step == GruntStep.Recover) { flowed++; Assert.Greater(left, 0, "틈이 나지 않은 것은 묶음의 가운데였다"); }
                if (g.Step == GruntStep.Stagger) { opened++; Assert.AreEqual(0, left, "틈이 난 것은 묶음의 마지막이었다"); }
            }
            Assert.AreEqual(0, hits);
            Assert.Greater(flowed, 5);
            Assert.Greater(opened, 5);
        }

        [Test]
        public void 잇달아_맞으면_뒤의_것은_절반만_들어온다()
        {
            var spec = ThinkingSpec(5);
            spec.attacks = new[] { GruntAttack.Slam, GruntAttack.Swing };
            spec.lure = 0f; spec.damageScale = 1f;
            Assert.Greater(spec.comboMercy, 0f);
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec, null);
            float since = 999f; int full = 0, half = 0;
            for (float t = 0f; t < 60f; t += Dt)
            {
                g.Tick(Dt, Robot, false, PilotSide.Left);
                since += Dt;
                foreach (var e in g.Events)
                {
                    if (e.Kind != GruntEventKind.RobotHit) continue;
                    bool soon = since < spec.comboMercy - Dt;
                    if (since > spec.comboMercy + Dt || soon) Assert.AreEqual(soon ? 7.5f : 15f, e.Amount, 0.01f);
                    if (soon) half++; else full++;
                    since = 0f;
                }
            }
            Assert.Greater(full, 3);
            Assert.Greater(half, 3);
        }

        [Test]
        public void 정확히_막아도_마지막까지_이어지고_모두_막아야_한번만_튕긴다()
        {
            var g = Boss(ThinkingSpec(), true);
            g.Force(GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Backhand);
            for (int i = 0; i < 3; i++)
            {
                RunUntil(g, x => x.Step == GruntStep.Strike && x.ImpactIn <= 0.12f);
                RunUntil(g, x => x.Step != GruntStep.Strike, true, g.Side);
                Assert.IsTrue(Has(g, GruntEventKind.PerfectBlocked));
                Assert.AreEqual(i < 2 ? GruntStep.Recover : GruntStep.Stagger, g.Step);
                Assert.AreEqual(2 - i, g.PlannedLeft);
            }
        }

        [TestCase(false, -1)]
        [TestCase(false, 0)]
        [TestCase(false, 1)]
        [TestCase(false, 2)]
        [TestCase(true, -1)]
        [TestCase(true, 0)]
        [TestCase(true, 1)]
        [TestCase(true, 2)]
        public void 방패에_막힌_일격은_모두_막은_묶음의_끝에서만_틈이_난다(bool exhibition, int missed)
        {
            var g = Boss(ThinkingSpec(), true);
            if (exhibition) g.BeginExhibition(SkirmishSettings.BossAct1());
            g.ContactRules = true;
            g.Force(GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Backhand);
            for (int i = 0; i < 3; i++)
            {
                RunUntil(g, x => x.Step == GruntStep.Strike);
                bool blocked = i != missed;
                g.Touch(new BossTouch { blade = blocked ? TouchKind.Shield : TouchKind.Body });
                g.Tick(Dt, Robot, i != 1, g.Side);
                Assert.IsTrue(Has(g, !blocked ? GruntEventKind.RobotHit
                    : i == 1 ? GruntEventKind.Blocked : GruntEventKind.PerfectBlocked));
                Assert.AreEqual(i == 2 && missed < 0 ? GruntStep.Stagger : GruntStep.Recover, g.Step);
                Assert.AreEqual(2 - i, g.PlannedLeft);
            }
            g.Force(GruntAttack.Slam);
            RunUntil(g, x => x.Step == GruntStep.Strike);
            g.Touch(new BossTouch { blade = TouchKind.Shield });
            g.Tick(Dt, Robot, false, g.Side);
            Assert.AreEqual(GruntStep.Stagger, g.Step, "새 단타에 직전 묶음의 결과가 남았다.");
        }

        [Test]
        public void 시연_네번_연속_쳐내도_세번째에_게이지가_차서_끊기지_않는다()
        {
            var g = Boss(ThinkingSpec(), true);
            g.BeginExhibition(SkirmishSettings.BossAct1());
            g.ContactRules = true;
            g.Force(GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam);
            for (int i = 0; i < 4; i++)
            {
                RunUntil(g, x => x.Step == GruntStep.Strike);
                g.Touch(new BossTouch { blade = TouchKind.Shield });
                g.Tick(Dt, Robot, true, g.Side);
                Assert.AreEqual(i == 3 ? GruntStep.Stagger : GruntStep.Recover, g.Step);
                Assert.AreEqual(i == 3, g.Broken);
            }
        }

        [Test]
        public void 일인_보스는_막이_둘이고_이막이_더_빠르다()
        {
            var settings = SkirmishSettings.BossAct1();
            Assert.IsTrue(settings.singlePlayer);
            var wave = settings.grunts[0];
            Assert.AreEqual(1, wave.acts.Length, "둘째 막 하나");
            Assert.IsTrue(wave.acts[0].breakWeapons, "2막에 들어갈 때 검을 잃는다");
            Assert.Less(wave.acts[0].tempo, wave.spec.tempo);
            CollectionAssert.DoesNotContain(wave.spec.attacks, GruntAttack.AimHeli);
            Assert.Greater(wave.spec.lines.Length, 9, "줄은 보스 체력에 따라 풀린다");
        }

        [Test]
        public void P2가_짚은_땅이_3초_남는다()
        {
            var s = Fight(new[] { GruntAttack.Slam });
            Play(s, 1f, mech: false, gunner: false);
            var post = s.Settings.gunnerPost;
            var spot = s.State.mech + new Vector3(6f, 0f, 9f);
            s.SetMech(default);
            s.SetGunner(new GunnerInput { pointer = (spot - post).normalized, mark = true });
            s.Tick(Dt);
            Assert.AreEqual(3f, s.State.markTimer, 0.05f);
            Assert.Less(Vector3.Distance(spot, s.State.gunnerMark), 0.2f, "지시기가 가리킨 땅");
            s.SetGunner(default);
            for (float t = 0f; t < 2f; t += Dt) s.Tick(Dt);
            Assert.AreEqual(1f, s.State.markTimer, 0.1f);
            for (float t = 0f; t < 1.2f; t += Dt) s.Tick(Dt);
            Assert.AreEqual(0f, s.State.markTimer);
        }

        [Test]
        public void 넓은_싸움터_맵에서는_통로_400m를_쓰고_처음_자리가_그_안에_있다()
        {
            var s = SkirmishSettings.BossAct1OnMap();
            Assert.AreEqual(2, s.mechZones.Length);
            bool In(Vector3 p) => s.mechZones.Any(z => p.x >= z.x && p.x <= z.z && p.z >= z.y && p.z <= z.w);
            Assert.IsTrue(In(s.mechStart));
            Assert.IsTrue(In(s.grunts[0].start));
            Assert.Greater(s.mechZones.Max(z => z.z) - s.mechZones.Min(z => z.x), 380f, "동서로 400m쯤");
            CollectionAssert.AreEqual(s.mechZones, s.arenaZones, "보스도 같은 통로 안에만 선다");
        }

        [Test]
        public void 넓은_싸움터_유인하는_보스는_멀리_걸어가_기다리고_벽_밖으로는_나가지_않는다()
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(3), null);
            // 벽: 로봇 둘레 좌우 40, 앞 80, 뒤 10.
            g.Bounds = p => new Vector3(Mathf.Clamp(p.x, Robot.x - 40f, Robot.x + 40f), p.y, Mathf.Clamp(p.z, Robot.z - 10f, Robot.z + 80f));
            float farthest = 0f;
            for (float t = 0f; t < 240f; t += Dt)
            {
                g.Tick(Dt, Robot, true, g.Side);
                var p = g.Position;
                Assert.LessOrEqual(Mathf.Abs(p.x - Robot.x), 40.01f);
                Assert.LessOrEqual(p.z - Robot.z, 80.01f);
                Assert.GreaterOrEqual(p.z - Robot.z, -10.01f);
                farthest = Mathf.Max(farthest, Vector3.Distance(p, Robot));
            }
            Assert.Greater(farthest, 22f + 15f, "가만히 선 로봇에게서 멀리 걸어가 기다린 적이 있다");
            Assert.Less(Vector3.Distance(g.Position, Robot), 60f);
        }

        [Test]
        public void 넓은_싸움터_헬기가_싸움을_따라온다()
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            settings.droneEvery = 0f;
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            // 앞 장면(준비, 드론, 등장)을 넘겨 싸움에서 시작한다.
            for (int i = 0; i < 8 && s.State.stage != SceneStage.Fight && s.State.stage != SceneStage.None; i++) { s.SkipStage(); s.Tick(Dt); }
            Play(s, 30f, until: x => x.State.GruntAlive && x.State.gruntStep == GruntStep.Idle, mech: false, gunner: false);
            Assert.IsTrue(s.State.GruntAlive, "보스가 나와 있어야 한다: " + s.State.stage);
            var home = settings.gunnerHome;
            var startAt = s.State.mech;
            // 로봇이 뒤(서쪽)로 12초 걷는다: 초속 8로 90m쯤.
            var back = Quaternion.Euler(0f, settings.mechYaw, 0f) * Vector3.back;
            for (float t = 0f; t < 12f; t += Dt) { s.SetMech(new MechInput { move = back, guard = true, guardSide = s.State.gruntSide }); s.SetGunner(default); s.Tick(Dt); }
            Assert.Greater(Vector3.Dot(s.State.mech - startAt, back), 60f, "로봇이 서쪽으로 걸어갔다");
            Assert.IsTrue(s.State.heliMoved);
            Assert.AreEqual(home.y, settings.gunnerPost.y, 0.01f, "높이는 그대로");
            Assert.Greater(Vector3.Dot(settings.gunnerPost - home, back), 40f, "싸움을 따라 서쪽으로 옮겨 왔다");
            var middle = (s.State.mech + s.State.gruntPosition) * 0.5f;
            var flat = settings.gunnerPost - middle; flat.y = 0f;
            Assert.Less(flat.magnitude, 75f, "싸움에서 너무 멀어지지 않는다");
            // 새 판은 처음 자리에서 시작한다.
            var again = new SkirmishSession(settings);
            Assert.AreEqual(home, settings.gunnerPost);
            Assert.IsNotNull(again);
        }

        [Test]
        public void 판단_같은_씨앗이면_같은_판이_나오고_씨앗이_다르면_달라진다()
        {
            List<GruntAttack> Run(int seed) => Chosen(new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(seed), null), 24, x => (Robot, true));
            CollectionAssert.AreEqual(Run(7), Run(7));
            CollectionAssert.AreNotEqual(Run(7), Run(8));
        }

        [Test]
        public void 판단_쓸_수_있는_공격을_골고루_쓰고_순서가_되풀이되지_않는다()
        {
            var seen = Chosen(new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(), null), 40, x => (Robot, true));
            foreach (var a in new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Feint, GruntAttack.Thrust, GruntAttack.BigSlam, GruntAttack.AimHeli, GruntAttack.CallSwarm })
                CollectionAssert.Contains(seen, a, "40번 안에 한 번은 나와야 한다");
            // 앞 열 개와 그다음 열 개가 같으면 순서대로 도는 것이다.
            CollectionAssert.AreNotEqual(seen.GetRange(0, 10), seen.GetRange(10, 10));
        }

        [Test]
        public void 판단_혼자_할_때는_헬기를_노리지_않는다()
        {
            var seen = Chosen(new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(), null, true), 40, x => (Robot, true));
            CollectionAssert.DoesNotContain(seen, GruntAttack.AimHeli);
        }

        [Test]
        public void 판단_로봇이_물러나서_피하면_돌진으로_쫓는다()
        {
            int Thrusts(bool retreat)
            {
                int total = 0;
                for (int seed = 1; seed <= 6; seed++)
                {
                    var g = new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(seed), null);
                    var robot = Robot;
                    var seen = Chosen(g, 30, x =>
                    {
                        // 물러나는 로봇: 예고가 시작되면 보스에게서 멀어지고, 보스가 서 있을 때는 그 자리에 선다. 막지 않는다.
                        if (retreat && (x.Step == GruntStep.Rise || x.Step == GruntStep.Hold || x.Step == GruntStep.Strike))
                        {
                            var away = robot - x.Position; away.y = 0f;
                            robot += away.normalized * (8f * Dt);
                        }
                        return (robot, !retreat);
                    });
                    total += seen.Count(a => a == GruntAttack.Thrust);
                }
                return total;
            }
            Assert.Greater(Thrusts(true), Thrusts(false) * 1.5f, "물러나는 로봇에게 돌진을 훨씬 자주 쓴다");
        }

        [Test]
        public void 판단_P2가_예고를_흔들면_헬기를_더_자주_노린다()
        {
            int Aims(bool shake)
            {
                int total = 0;
                for (int seed = 1; seed <= 6; seed++)
                {
                    var g = new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(seed), null);
                    var seen = Chosen(g, 30, x => (Robot, true), x =>
                    {
                        if (shake && (x.Step == GruntStep.Rise || x.Step == GruntStep.Hold)) x.CannonHit(4f);
                    });
                    total += seen.Count(a => a == GruntAttack.AimHeli);
                }
                return total;
            }
            Assert.Greater(Aims(true), Aims(false) * 1.5f);
        }

        [Test]
        public void 판단_묶음_안에서는_바로_이어_치고_묶음_사이에는_자리를_옮긴다()
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, ThinkingSpec(), null);
            // 공격을 마치고 서기 시작한 때부터 다음 예고까지의 시간과 옮긴 거리. left는 그 사이에 새 묶음을 골랐으면 0, 같은 묶음을 이어 쳤으면 1.
            var gaps = new List<(float seconds, float moved, int left)>();
            float since = 0f; var at = g.Position; var last = g.Step; bool counting = false; int patternsAtLastRise = -1;
            for (int i = 0; i < 60000 && gaps.Count < 30; i++)
            {
                g.Tick(Dt, Robot, true, g.Side);
                if (g.Step == GruntStep.Idle && last != GruntStep.Idle) { since = 0f; at = g.Position; counting = true; }
                if (counting) since += Dt;
                if (g.Step == GruntStep.Rise && last != GruntStep.Rise)
                {
                    if (counting && patternsAtLastRise >= 0) gaps.Add((since, Vector3.Distance(at, g.Position), g.Patterns == patternsAtLastRise ? 1 : 0));
                    patternsAtLastRise = g.Patterns;
                    counting = false;
                }
                last = g.Step;
            }
            var inside = gaps.Where(x => x.left > 0).ToList();
            var between = gaps.Where(x => x.left == 0).ToList();
            Assert.Greater(inside.Count, 3, "묶음 안의 이음이 있어야 한다(둘 이상을 잇는 묶음)");
            Assert.Greater(between.Count, 3);
            Assert.Less(inside.Average(x => x.seconds), 0.5f, "묶음 안에서는 0.25초쯤 서고 바로 친다");
            Assert.Greater(between.Average(x => x.seconds), inside.Average(x => x.seconds) + 0.3f, "묶음 사이에는 더 오래 선다");
            Assert.Greater(between.Max(x => x.moved), 4f, "묶음 사이에 자리를 옮기는 때가 있다");
        }

        /// <summary>로봇 앞 22에 서서 기본 자세가 된 보스.</summary>
        static GruntDuel Boss(GruntSpec spec = null, bool solo = false)
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f, spec ?? BossSpec(), null, solo);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Idle, g.Step, "22 앞에서 시작하면 바로 기본 자세");
            return g;
        }

        static float RunUntil(GruntDuel g, System.Func<GruntDuel, bool> until, bool guarding = false, PilotSide side = PilotSide.Right, float limit = 30f)
        {
            float t = 0f;
            while (t < limit)
            {
                g.Tick(Dt, Robot, guarding, side);
                t += Dt;
                if (until(g)) return t;
            }
            Assert.Fail("제한 시간 안에 조건이 되지 않음. 상태: " + g.Step);
            return t;
        }

        static SkirmishSession Act1(bool solo = false, float refill = 1f)
        {
            // 규칙의 숫자를 재는 시험이다: 맷집 1(피해가 그대로 들어간다).
            var plain = SkirmishSettings.BossAct1();
            plain.grunts[0].spec.toughness = 1f;
            // 막이 바뀌는 순간의 수치를 재는 시험이다: 내구도는 가득 채운다.
            plain.actRefill = refill;
            var s = new SkirmishSession(plain) { Solo = solo };
            s.SetReady(true, true);
            return s;
        }

        static List<SkirmishEventKind> Play(SkirmishSession s, float seconds, bool mech = true, bool gunner = true, System.Func<SkirmishSession, bool> until = null)
        {
            var seen = new List<SkirmishEventKind>();
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
            {
                s.SetMech(mech ? SkirmishBots.Mech(s.State, s.Settings) : default);
                s.SetGunner(gunner ? SkirmishBots.Gunner(s.State, s.Settings) : default);
                s.Tick(Dt);
                seen.AddRange(s.Events.Select(e => e.Kind));
                if (until != null && until(s)) break;
            }
            return seen;
        }

        [Test]
        public void 체력은_1200이고_혼자_할_때는_900이다()
        {
            Assert.AreEqual(1200f, Boss().Hp);
            Assert.AreEqual(900f, Boss(solo: true).Hp);
        }

        [Test]
        public void 튕겨난_동안에만_주먹이_들어간다()
        {
            // 자세 규칙을 끈 보스의 바탕 규칙이다. 자세 규칙(틈 밖에서 막아 내며 조금 들어감)은 BossPostureTests가 본다.
            var plain = BossSpec();
            plain.postureBreak = 0f;
            var g = Boss(plain);
            Assert.AreEqual(PunchResult.Bounced, g.Punch(25f), "기본 자세에서는 튕긴다");
            RunUntil(g, x => x.Step == GruntStep.Hold);
            Assert.AreEqual(PunchResult.Bounced, g.Punch(25f), "예고 중에도 튕긴다");
            Assert.AreEqual(1200f, g.Hp);

            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Left);
            Assert.AreEqual(PunchResult.Hit, g.Punch(25f));
            Assert.AreEqual(1175f, g.Hp);

            RunUntil(g, x => x.Step == GruntStep.Idle);
            Assert.AreEqual(PunchResult.Bounced, g.Punch(35f), "틈이 닫히면 다시 튕긴다");
            Assert.AreEqual(1175f, g.Hp);
        }

        [Test]
        public void 포도_튕겨난_동안에만_들어가고_그때는_온전히_들어간다()
        {
            var g = Boss();
            g.CannonHit(4f);
            Assert.AreEqual(1200f, g.Hp, "틈 밖에서는 안 박힌다");
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Left);
            g.CannonHit(4f);
            Assert.AreEqual(1196f, g.Hp, "틈에는 한 발 4가 그대로");
        }

        [Test]
        public void 예고는_1초2이고_처음_나올_때만_1점5배다()
        {
            var g = Boss();
            // 순서: 왼쪽, 오른쪽, 오른쪽, 왼쪽 … 첫 왼쪽과 첫 오른쪽은 1.8초, 그 뒤는 1.2초.
            var lengths = new List<float>();
            for (int i = 0; i < 4; i++)
            {
                RunUntil(g, x => x.Step == GruntStep.Rise);
                lengths.Add(RunUntil(g, x => x.Step == GruntStep.Recover));
            }
            Assert.AreEqual(1.8f, lengths[0], 0.05f, "첫 왼쪽 베기");
            Assert.AreEqual(1.8f, lengths[1], 0.05f, "첫 오른쪽 베기");
            Assert.AreEqual(1.2f, lengths[2], 0.05f, "두 번째 오른쪽 베기");
            Assert.AreEqual(1.2f, lengths[3], 0.05f, "두 번째 왼쪽 베기");
        }

        [Test]
        public void 내려치기는_오른쪽으로_가로_베기는_왼쪽으로_막아야_한다()
        {
            // 막는 쪽은 동작에서 칼이 들어오는 쪽에 맞춘다(2026-12-05).
            var g = Boss();
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(GruntAttack.Slam, g.Attack);
            RunUntil(g, x => x.Step != GruntStep.Rise && x.Step != GruntStep.Hold && x.Step != GruntStep.Strike, guarding: true, side: PilotSide.Left);
            Assert.AreEqual(GruntStep.Recover, g.Step, "내려치기를 왼쪽으로 막으면 맞는다");

            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(GruntAttack.Swing, g.Attack);
            RunUntil(g, x => x.Step != GruntStep.Rise && x.Step != GruntStep.Hold && x.Step != GruntStep.Strike, guarding: true, side: PilotSide.Left);
            Assert.AreEqual(GruntStep.Stagger, g.Step, "가로 베기는 왼쪽으로 막는다");
        }

        [Test]
        public void 막으면_2초_딱_맞춰_막으면_3초_튕겨난다()
        {
            var g = Boss();
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Right);
            Assert.AreEqual(2f, g.Timer, 0.03f, "미리 들고 있었으면 2초");

            // 다음은 가로 베기(왼쪽에서): 닿기 0.2초 전에 막는 자세를 든다.
            RunUntil(g, x => x.Step == GruntStep.Strike && x.Timer <= 0.2f);
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Left);
            Assert.AreEqual(3f, g.Timer, 0.03f, "딱 맞춰 막으면 3초");
        }

        [Test]
        public void 못_막으면_15를_맞고_1초2_뒤에_다시_공격한다()
        {
            var g = Boss();
            float damage = 0f;
            RunUntil(g, x =>
            {
                foreach (var e in x.Events) if (e.Kind == GruntEventKind.RobotHit) damage += e.Amount;
                return x.Step == GruntStep.Recover;
            });
            Assert.AreEqual(15f, damage);
            Assert.AreEqual(1.9f, RunUntil(g, x => x.Step == GruntStep.Rise), 0.11f, "회복 0.7 + 옆으로 10을 걸어 자리를 잡는 1.2");
        }

        [Test]
        public void 강한_탄은_예고를_끊고_2초_튕겨나게_한다()
        {
            var g = Boss();
            RunUntil(g, x => x.Step == GruntStep.Hold);
            Assert.IsTrue(g.StrongHit(90f, 2f));
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.AreEqual(2f, g.Timer, 0.001f);
            Assert.AreEqual(1110f, g.Hp, "강한 탄의 피해 90은 언제나 들어간다");
            Assert.AreEqual(PunchResult.Hit, g.Punch(25f), "끊긴 틈에 주먹이 들어간다");

            bool hit = false;
            RunUntil(g, x => { hit |= x.Events.Any(e => e.Kind == GruntEventKind.RobotHit); return x.Step == GruntStep.Idle; });
            Assert.IsFalse(hit, "끊긴 공격은 들어오지 않는다");
        }

        [Test]
        public void 내구도가_낮으면_예고가_1점3배로_길어진다()
        {
            var spec = BossSpec();
            spec.firstTimeScale = 1f;
            var g = Boss(spec);
            g.TelegraphScale = 1.3f;
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(1.2f * 1.3f, RunUntil(g, x => x.Step == GruntStep.Recover), 0.05f);
        }

        [Test]
        public void 돌격형은_예전_그대로다()
        {
            var g = new GruntDuel(Robot + Vector3.forward * 22f);
            g.Tick(Dt, Robot, false, PilotSide.Left);
            Assert.AreEqual(PunchResult.Hit, g.Punch(20f), "돌격형은 기본 자세에서 절반이 들어간다");
            Assert.AreEqual(90f, g.Hp);
            g.CannonHit(10f);
            Assert.AreEqual(89f, g.Hp, 0.001f, "포는 10분의 1");
        }

        [Test]
        public void 두_사람이_두_막을_끝까지_한다()
        {
            var s = Act1();
            var seen = Play(s, 900f, until: x => x.State.phase != SkirmishPhase.Fighting);

            Assert.AreEqual(SkirmishPhase.Cleared, s.State.phase);
            Assert.AreEqual(0f, s.State.gruntHp, "체력 60에서 마무리로 넘어가고, 마지막 일격에 쓰러진다");
            Assert.AreEqual(FinaleStep.Blow, s.State.finale);
            Assert.AreEqual(1, s.State.act, "2막까지 갔다");
            Assert.AreEqual(GruntStep.Dead, s.State.gruntStep, "마무리의 일격에 쓰러진다");
            Assert.AreEqual(1, seen.Count(k => k == SkirmishEventKind.ActChanged));
            Assert.AreEqual(1, seen.Count(k => k == SkirmishEventKind.SwordBroken));
            CollectionAssert.Contains(seen, SkirmishEventKind.GruntBlocked);
            CollectionAssert.Contains(seen, SkirmishEventKind.PunchHit);
            Debug.Log($"[BossActTests] 자동 조작 둘이서 두 막: {s.State.elapsed:0.0}초, 남은 내구도 {s.State.hull:0}");
        }

        // ── 막 전환 (기획안 2026-11-26 4절, 넘어가는 순간은 2026-11-27 선우 확인) ──

        /// <summary>
        /// 물러서는 막 전환의 규칙을 재는 판: 체력 800에 물러서는 막을 하나 끼워 넣는다.
        /// 지금 보스전의 막 전환은 검을 부러뜨리는 것 하나뿐이지만(기획 문서 2절), 물러서는 전환의 규칙은 그대로 있다.
        /// </summary>
        static SkirmishSession WithRegroupAct(float refill = 1f)
        {
            var plain = SkirmishSettings.BossAct1();
            plain.grunts[0].spec.toughness = 1f;
            plain.actRefill = refill;
            plain.grunts[0].acts = new[] { new GruntAct { belowHp = 800f }, plain.grunts[0].acts[0] };
            var s = new SkirmishSession(plain);
            s.SetReady(true, true);
            return s;
        }

        static void PlayUntil(SkirmishSession s, System.Func<SkirmishState, bool> until, string what, bool mech = true)
        {
            Play(s, 900f, mech: mech, until: x => until(x.State));
            Assert.IsTrue(until(s.State), "도달하지 못함: " + what);
        }

        [Test]
        public void 한_방에_선을_넘겨도_체력은_그_선에서_멈춘다()
        {
            var g = Boss();
            g.HpFloor = 800f;
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true);
            g.Punch(1000f);
            Assert.AreEqual(800f, g.Hp);
            Assert.IsTrue(g.Alive);
        }

        [Test]
        public void 물러서는_막_전환은_체력이_그_선에서_멈추고_깎인_내구도의_절반이_돌아온다()
        {
            var s = WithRegroupAct(0.5f);
            // 처음 몇 초는 막지 않아 내구도를 깎아 둔다.
            Play(s, 6f, mech: false, gunner: false);
            Assert.Less(s.State.hull, 100f);
            float before = s.State.hull;
            PlayUntil(s, st => { if (st.act == 0) before = st.hull; return st.act == 1; }, "2막");

            Assert.AreEqual(800f, s.State.gruntHp, "넘치는 피해는 버린다");
            Assert.Less(before, 100f);
            Assert.AreEqual((before + 100f) * 0.5f, s.State.hull, 0.01f);
            Assert.AreEqual(GruntStep.Regroup, s.State.gruntStep);
            Assert.AreEqual(2f, s.State.gruntTimer, 0.05f, "2초 물러선다");
            Assert.IsFalse(s.State.shells.Any(x => x.kind == ShellKind.BigShell), "날아오던 드론은 치운다");
            Assert.IsFalse(s.State.swordBroken);
        }

        [Test]
        public void 물러서는_동안에는_서로_피해가_없고_끝나면_다시_싸운다()
        {
            var s = WithRegroupAct();
            PlayUntil(s, st => st.act == 1, "2막");
            var seen = new List<SkirmishEventKind>();
            float far = 0f;
            int seq = 1000;
            for (int i = 0; i < Mathf.RoundToInt(1.9f / Dt); i++)
            {
                // 막지 않고 계속 벤다.
                s.SetMech(new MechInput { punchSeq = ++seq, punchDamage = 25f });
                var aim = (SkirmishSession.GruntCenter(s.State, s.Settings) - s.Settings.gunnerPost).normalized;
                s.SetGunner(new GunnerInput { fire = true, aim = aim, pointer = aim });
                s.Tick(Dt);
                seen.AddRange(s.Events.Select(e => e.Kind));
                far = Mathf.Max(far, Vector3.Distance(s.State.mech, s.State.gruntPosition));
            }
            Assert.AreEqual(GruntStep.Regroup, s.State.gruntStep);
            Assert.AreEqual(800f, s.State.gruntHp);
            Assert.AreEqual(100f, s.State.hull);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.PunchHit);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.ShellFired);
            Assert.AreEqual(28f, far, 0.1f, "22에서 6 물러선다");

            PlayUntil(s, st => st.gruntStep == GruntStep.Rise, "다시 공격");
            Assert.AreEqual(1, s.State.act);
        }

        [Test]
        public void 막마다_자폭_드론이_잦아진다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.grunts[0].spec.toughness = 1f;
            // 둘이 하는 판의 규칙이다(1인 게임의 보스전에는 드론이 없다).
            settings.droneEvery = 12f; settings.grunts[0].acts[0].droneEvery = 10f;
            // 말이 필요한 예고 중에는 드론이 뜨지 않으니 기본 공격만 남기고 본다.
            settings.grunts[0].acts[0].attacks = new[] { GruntAttack.Slam, GruntAttack.Swing };
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            PlayUntil(s, st => st.act == 1, "2막");
            // 막기만 하고 치지 않아 2막에 머문다.
            float waited = 0f;
            bool fired = false;
            while (waited < 60f && !fired)
            {
                var input = SkirmishBots.Mech(s.State, s.Settings);
                input.punchDamage = 0f;
                s.SetMech(input);
                s.SetGunner(default);
                s.Tick(Dt);
                waited += Dt;
                fired = s.Events.Any(e => e.Kind == SkirmishEventKind.ShellFired);
            }
            Assert.IsTrue(fired);
            Assert.AreEqual(1, s.State.act);
            Assert.AreEqual(10f, waited, 0.5f, "2막은 10초마다");
        }

        [Test]
        public void 체력_480에서_2막이_되고_일격에_검을_잃는다_방패는_남는다()
        {
            var s = Act1();
            PlayUntil(s, st => st.act == 1, "2막");
            Assert.AreEqual(480f, s.State.gruntHp, "넘치는 피해는 버린다(40%)");
            Assert.AreEqual(100f, s.State.hull);
            // 막 전환(기획 문서 10절): 뒤로 크게 물러나는 데서 시작한다. 포효하고 달려와 두 손으로 내리찍고, 힘겨루기 끝에 검이 부러진다.
            Assert.AreEqual((byte)BreakerStage.Retreat, s.State.gruntBreaker, "뒤로 크게 물러난다");
            Assert.AreEqual(GruntAttack.BigSlam, s.State.gruntAttack, "두 손으로 내리찍는다");
            Assert.IsFalse(s.State.swordBroken, "일격이 닿기 전에는 아직 들고 있다");

            // 막지 않아도 피해가 없다.
            var seen = Play(s, 30f, mech: false, gunner: false, until: x => x.State.swordBroken);
            Assert.IsTrue(s.State.swordBroken);
            Assert.IsFalse(s.State.shieldBroken, "방패는 끝까지 있다");
            Assert.AreEqual(100f, s.State.hull);
            Assert.AreEqual(480f, s.State.gruntHp);
            Assert.AreEqual(s.Settings.breakSlowSeconds, s.State.slowMotion, 1e-4f, "부러지는 순간 느려진다");
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.ShieldBroken);
            CollectionAssert.Contains(seen, SkirmishEventKind.SwordBroken);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.MechHit);
        }

        [Test]
        public void 막_전환은_물러나_포효하고_달려와_내리찍고_힘겨루기_끝에_검이_부러진다()
        {
            var s = Act1();
            PlayUntil(s, st => st.act == 1, "2막");
            var stages = new List<BreakerStage>();
            float startGap = Vector3.Distance(s.State.mech, s.State.gruntPosition), farthest = 0f;
            for (int i = 0; i < 3000 && !s.State.swordBroken; i++)
            {
                // 내내 막고 버틴다(내리찍기는 왼쪽에서 온다).
                s.SetMech(new MechInput { guard = true, guardSide = GruntDuel.IncomingSide(GruntAttack.BigSlam) });
                s.SetGunner(default);
                s.Tick(Dt);
                var at = (BreakerStage)s.State.gruntBreaker;
                if (stages.Count == 0 || stages[stages.Count - 1] != at) stages.Add(at);
                farthest = Mathf.Max(farthest, Vector3.Distance(s.State.mech, s.State.gruntPosition));
            }
            Assert.IsTrue(s.State.swordBroken, "검이 부러진다");
            CollectionAssert.AreEqual(new[] { BreakerStage.Retreat, BreakerStage.Roar, BreakerStage.Charge, BreakerStage.Slam, BreakerStage.Clash, BreakerStage.None }, stages);
            Assert.Greater(farthest, startGap + 20f, "크게 물러났다가");
            // 대검이 길어서 칼끼리 맞대는 거리(breakerSlamDistance)에서 멈춘다. 0이면 평소 싸우는 거리.
            float slamAt = s.Grunt.Spec.breakerSlamDistance > 0f ? s.Grunt.Spec.breakerSlamDistance : s.Settings.grunt.engageDistance;
            Assert.AreEqual(slamAt, Vector3.Distance(s.State.mech, s.State.gruntPosition), 1f, "내리찍는 거리까지 달려왔다");
            Assert.GreaterOrEqual(s.Grunt.PostureFraction, 0.49f, "힘겨루기 내내 버티면 자세 게이지가 반쯤 찬 채로 2막을 시작한다");
        }

        [Test]
        public void 검을_잃은_뒤에는_주먹_피해가_들어간다()
        {
            var s = Act1();
            PlayUntil(s, st => st.swordBroken, "검을 잃음");
            int seq = 5000;
            for (int i = 0; i < 6000 && s.State.gruntHp >= 480f; i++)
            {
                var input = SkirmishBots.Mech(s.State, s.Settings);
                if (s.State.gruntStep == GruntStep.Stagger) seq = 5001;
                // 틈에 한 번만 친다. 틈 밖에서 치면 막아 내면서도 조금 들어가므로(자세 규칙) 그때는 치지 않는다.
                input.punchSeq = seq; input.punchDamage = seq == 5001 ? 35f : 0f;
                s.SetMech(input);
                s.SetGunner(default);
                s.Tick(Dt);
            }
            Assert.AreEqual(445f, s.State.gruntHp, "검 40이 아니라 훅 35");
        }

        [Test]
        public void 강한_탄은_물러서는_보스와_부수는_일격을_끊지_못한다()
        {
            var g = Boss();
            g.Regroup(2f);
            Assert.IsFalse(g.StrongHit(90f, 4f));
            Assert.AreEqual(GruntStep.Regroup, g.Step);
            g.BeginBreaker();
            Assert.IsFalse(g.StrongHit(90f, 4f));
            Assert.IsTrue(g.Breaker);
            Assert.AreEqual(1200f, g.Hp);
        }

        [Test]
        public void 이막에서_재기동하면_2막의_처음부터_검_없이_다시_한다()
        {
            var s = Act1();
            PlayUntil(s, st => st.swordBroken, "검을 잃음");
            PlayUntil(s, st => st.gruntHp < 480f, "2막에서 조금 깎음");
            // 아무것도 하지 않아 내구도가 0이 된다.
            var seen = Play(s, 300f, mech: false, gunner: false, until: x => x.Events.Any(e => e.Kind == SkirmishEventKind.SceneRestarted));
            CollectionAssert.Contains(seen, SkirmishEventKind.Rebooting);
            Play(s, 1f, mech: false, gunner: false);

            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.AreEqual(1, s.State.act);
            Assert.AreEqual(480f, s.State.gruntHp);
            Assert.AreEqual(100f, s.State.hull);
            Assert.IsTrue(s.State.swordBroken && !s.State.shieldBroken, "다시 해도 검은 없고 방패는 있다");
            Assert.AreEqual(0, s.State.rebootsLeft);
        }

        [Test]
        public void 혼자_할_때는_막의_선도_같은_비율로_낮다()
        {
            var s = Act1(solo: true);
            PlayUntil(s, st => st.act == 1, "2막");
            Assert.AreEqual(360f, s.State.gruntHp);
        }

        [Test]
        public void 막기만_하고_치지_않으면_체력이_깎이지_않는다()
        {
            var s = Act1();
            for (int i = 0; i < Mathf.RoundToInt(40f / Dt); i++)
            {
                var input = SkirmishBots.Mech(s.State, s.Settings);
                input.punchDamage = 0f;
                s.SetMech(input);
                s.SetGunner(default);
                s.Tick(Dt);
            }
            Assert.AreEqual(1200f, s.State.gruntHp);
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
        }

        [Test]
        public void 틈_밖에서는_P2의_포가_보스를_깎지_못한다()
        {
            var s = Act1();
            // P1은 아무것도 하지 않아 틈이 생기지 않는다. 재기동 전까지만 본다.
            for (int i = 0; i < Mathf.RoundToInt(8f / Dt); i++)
            {
                s.SetMech(default);
                var aim = (SkirmishSession.GruntCenter(s.State, s.Settings) - s.Settings.gunnerPost).normalized;
                s.SetGunner(new GunnerInput { fire = true, aim = aim, pointer = aim });
                s.Tick(Dt);
            }
            Assert.AreEqual(1200f, s.State.gruntHp);
        }

        [Test]
        public void P1의_검은_틈에_한_번_40이_들어간다()
        {
            var s = Act1();
            Assert.AreEqual(40f, s.Settings.swordDamage);
            // 막기만 하다가 튕겨난 틈에 한 번 벤다(입력에 실린 주먹 피해 25는 쓰이지 않는다).
            int seq = 0;
            for (int i = 0; i < 2000 && !(s.State.gruntHp > 0f && s.State.gruntHp < 1200f); i++)
            {
                var input = SkirmishBots.Mech(s.State, s.Settings);
                if (s.State.gruntStep == GruntStep.Stagger) seq = 1;
                input.punchSeq = seq; input.punchDamage = 25f;
                s.SetMech(input);
                s.SetGunner(default);
                s.Tick(Dt);
            }
            Assert.AreEqual(1160f, s.State.gruntHp);
        }

        [Test]
        public void 맵_위_자리는_기획안_2절의_좌표와_같다()
        {
            var s = SkirmishSettings.BossAct1OnMap();
            Assert.AreEqual(90f, s.mechYaw, "동쪽을 본다");
            Assert.Less(Vector3.Distance(new Vector3(100f, 0f, 632f), s.mechStart), 0.01f);
            Assert.Less(Vector3.Distance(new Vector3(122f, 0f, 632f), s.grunts[0].start), 0.01f, "보스는 로봇 앞 22");
            Assert.Less(Vector3.Distance(new Vector3(111f, 40f, 595f), s.gunnerPost), 0.01f, "P2 헬기 자리");
            Assert.AreEqual(15f, s.gunnerPitch, "기수를 15도 숙인다");
            Assert.AreEqual(0f, s.gunnerYaw, 0.01f, "P2는 북쪽을 본다");
            Assert.Greater(s.droneFrom.x, 200f, "자폭 드론은 동쪽에서 온다");
        }

        [Test]
        public void 맵_위_자리에서도_끝까지_간다()
        {
            var s = new SkirmishSession(SkirmishSettings.BossAct1OnMap());
            s.SetReady(true, true);
            var seen = Play(s, 900f, until: x => x.State.phase != SkirmishPhase.Fighting);
            Assert.AreEqual(SkirmishPhase.Cleared, s.State.phase);
            CollectionAssert.Contains(seen, SkirmishEventKind.GruntBlocked);
            // 싸움이 동서 통로를 옮겨 다닌다. 보스는 통로 안에서 쓰러진다.
            var end = s.State.gruntPosition;
            Assert.IsTrue(end.x > -175f && end.x < 280f && end.z > 590f && end.z < 690f, $"보스가 통로 밖에서 쓰러졌다: {end}");
        }

        // ── 특별한 공격 다섯 (기획안 4절의 표) ──

        /// <summary>그 공격만 되풀이하는 보스. 처음 나올 때 예고가 길어지는 것은 끈다.</summary>
        static GruntDuel Only(params GruntAttack[] attacks)
        {
            var spec = BossSpec();
            spec.attacks = attacks;
            spec.firstTimeScale = 1f;
            return Boss(spec);
        }

        static bool Has(GruntDuel g, GruntEventKind kind) => g.Events.Any(e => e.Kind == kind);

        [Test]
        public void 속임_베기는_2초2_뒤에_오고_숨겨진_쪽으로_막아야_튕겨난다()
        {
            var g = Only(GruntAttack.Feint);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(2.2f, g.ImpactIn, 0.03f);
            Assert.AreEqual(PilotSide.Right, g.Side, "첫 속임 베기는 오른쪽");
            // 틀린 쪽으로 막으면 맞는다.
            RunUntil(g, x => x.Step == GruntStep.Recover, guarding: true, side: PilotSide.Left);
            Assert.IsTrue(Has(g, GruntEventKind.RobotHit));
            Assert.AreEqual(15f, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount);
            // 둘째는 왼쪽. 맞는 쪽으로 막으면 튕겨난다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(PilotSide.Left, g.Side);
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Left);
            Assert.AreEqual(2f, g.Timer, 0.05f);
        }

        [Test]
        public void 큰_내려베기는_딱_맞춰_막아야만_4초_틈이_난다()
        {
            var g = Only(GruntAttack.BigSlam);
            // 첫째(3.0초): 처음부터 막고 있으면 피해도 틈도 없다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(3.0f, g.ImpactIn, 0.03f);
            RunUntil(g, x => x.Step == GruntStep.Recover, guarding: true);
            Assert.IsTrue(Has(g, GruntEventKind.Blocked));
            Assert.IsFalse(Has(g, GruntEventKind.RobotHit));
            // 둘째(2.4초): 못 막으면 40.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(2.4f, g.ImpactIn, 0.03f);
            RunUntil(g, x => x.Step == GruntStep.Recover);
            Assert.AreEqual(40f, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount);
            // 셋째(3.6초): 닿기 0.2초 전에 막으면 4초 튕겨난다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(3.6f, g.ImpactIn, 0.03f);
            RunUntil(g, x => x.ImpactIn <= 0.2f);
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Right);
            Assert.IsTrue(Has(g, GruntEventKind.PerfectBlocked));
            Assert.AreEqual(4f, g.Timer, 0.05f);
        }

        [Test]
        public void 돌진은_막아도_30을_맞고_옆으로_비켜_있으면_지나쳐서_3초_멈춘다()
        {
            var g = Only(GruntAttack.Thrust);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(1.6f, g.ImpactIn, 0.03f);
            RunUntil(g, x => x.Step == GruntStep.Recover, guarding: true);
            Assert.AreEqual(30f, g.Events.First(e => e.Kind == GruntEventKind.RobotHit).Amount);

            // 다음 돌진: 예고가 시작되면 옆으로 걸어 나간다(초속 8). 4 넘게 벗어나 있으면 빗나간다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            var from = Robot;
            var bossAt = g.Position;
            var robot = Robot;
            for (int i = 0; i < 400 && g.Step != GruntStep.Stagger; i++)
            {
                robot = Vector3.MoveTowards(robot, from + Vector3.right * 9f, 8f * Dt);
                g.Tick(Dt, robot, false, PilotSide.Left);
            }
            Assert.AreEqual(GruntStep.Stagger, g.Step);
            Assert.IsTrue(Has(g, GruntEventKind.ThrustPassed));
            Assert.IsTrue(g.Passed);
            Assert.AreEqual(3f, g.Timer, 0.05f);
            // 예고 동안 걸어 나가는 로봇을 조금 따라온 뒤에 14를 내지른다.
            Assert.That(Vector3.Distance(bossAt, g.Position), Is.InRange(13f, 17f), "14쯤 내지른다");
            Assert.Less(Vector3.Distance(from, g.Position), 9f, "피한 로봇이 아니라 로봇이 있던 자리로 간다");
            Assert.AreEqual(PunchResult.Hit, g.Punch(25f), "지나친 동안은 틈이다");
        }

        /// <summary>발놀림이 있는 보스: 공격 중에는 발을 붙이고, 공격 사이에 걸어서 자리를 잡는다.</summary>
        static GruntDuel Footed(params GruntAttack[] attacks)
        {
            var spec = BossSpec();
            spec.attacks = attacks;
            spec.firstTimeScale = 1f;
            spec.plantFeet = true; spec.footSpeed = 9f; spec.circle = 5f; spec.reachMiss = 7f;
            return Boss(spec);
        }

        [Test]
        public void 공격하는_동안에는_발을_붙이고_로봇을_따라_미끄러지지_않는다()
        {
            var g = Footed(GruntAttack.Slam);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            var planted = g.Position;
            var robot = Robot;
            for (int i = 0; i < 400 && g.Step != GruntStep.Idle; i++)
            {
                robot = Vector3.MoveTowards(robot, Robot + Vector3.right * 6f, 8f * Dt);
                g.Tick(Dt, robot, false, PilotSide.Left);
                if (g.Step != GruntStep.Idle) Assert.AreEqual(0f, Vector3.Distance(planted, g.Position), 1e-4f, g.Step.ToString());
            }
            Assert.AreEqual(GruntStep.Idle, g.Step);
            // 공격을 마치면 걸어서(초속 9를 넘지 않게) 로봇 둘레를 돌고 다시 22 앞에 선다.
            var before = g.Position;
            g.Tick(Dt, robot, false, PilotSide.Left);
            Assert.LessOrEqual(Vector3.Distance(before, g.Position), 9f * Dt + 1e-4f);
            for (int i = 0; i < 400 && g.Step == GruntStep.Idle; i++) g.Tick(Dt, robot, false, PilotSide.Left);
            Assert.AreEqual(GruntStep.Rise, g.Step, "자리를 잡은 뒤에 다음 공격을 시작한다");
            Assert.AreEqual(22f, Vector3.Distance(robot, g.Position), 1.6f);
            Assert.Greater(Vector3.Distance(planted, g.Position), 3f, "제자리가 아니라 옆으로 돌아 있다");
        }

        [Test]
        public void 물러나_있으면_대검이_닿지_않고_틈도_나지_않는다()
        {
            var g = Footed(GruntAttack.Slam);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            var robot = Robot;
            var back = (Robot - g.Position).normalized;
            bool hit = false, whiff = false;
            for (int i = 0; i < 400 && g.Step != GruntStep.Recover; i++)
            {
                robot = Vector3.MoveTowards(robot, Robot + back * 9f, 8f * Dt);
                g.Tick(Dt, robot, false, PilotSide.Left);
                hit |= Has(g, GruntEventKind.RobotHit);
                whiff |= Has(g, GruntEventKind.Whiffed);
            }
            Assert.IsTrue(whiff);
            Assert.IsFalse(hit);
            Assert.AreEqual(GruntStep.Recover, g.Step);
        }

        [Test]
        public void 대검을_든_동안_포를_퍼부으면_예고가_흔들려_막기_쉽고_약해진다()
        {
            GruntDuel Shaky()
            {
                var spec = BossSpec();
                spec.attacks = new[] { GruntAttack.Slam };
                spec.firstTimeScale = 1f;
                spec.shakeHits = 10;
                return Boss(spec);
            }
            // 서 있을 때 쏜 것은 세지 않는다.
            var g = Shaky();
            for (int i = 0; i < 20; i++) g.CannonHit(4f);
            Assert.AreEqual(0f, g.Shake);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            for (int i = 0; i < 9; i++) g.CannonHit(4f);
            Assert.IsFalse(g.Shaken);
            g.CannonHit(4f);
            Assert.IsTrue(g.Shaken);
            Assert.IsTrue(Has(g, GruntEventKind.Shaken));
            // 미리 들고 있던 방패(딱 맞춘 것이 아니다)로도 딱 맞춰 막은 만큼 길게 튕겨난다.
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: g.Side);
            Assert.AreEqual(3f, g.Timer, 0.03f);
            // 다음 예고는 다시 처음부터다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(0f, g.Shake);

            // 못 막으면 절반만 맞는다.
            var h = Shaky();
            RunUntil(h, x => x.Step == GruntStep.Rise);
            for (int i = 0; i < 10; i++) h.CannonHit(4f);
            float damage = 0f;
            RunUntil(h, x =>
            {
                foreach (var e in x.Events) if (e.Kind == GruntEventKind.RobotHit) damage += e.Amount;
                return x.Step == GruntStep.Recover;
            });
            Assert.AreEqual(7.5f, damage);
        }

        [Test]
        public void 돌진을_조금만_비키면_맞는다()
        {
            var g = Only(GruntAttack.Thrust);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            var robot = Robot;
            bool hit = false;
            for (int i = 0; i < 400 && g.Step != GruntStep.Recover && g.Step != GruntStep.Stagger; i++)
            {
                robot = Vector3.MoveTowards(robot, Robot + Vector3.right * 3f, 8f * Dt);
                g.Tick(Dt, robot, false, PilotSide.Left);
                hit |= Has(g, GruntEventKind.RobotHit);
            }
            Assert.IsTrue(hit, "3 비킨 것으로는 모자라다(4 넘게)");
        }

        [Test]
        public void 헬기를_노림은_오른쪽으로_막아_주면_튕겨나고_차례가_돌면_다시_나온다()
        {
            var g = Only(GruntAttack.AimHeli, GruntAttack.Slam);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(GruntAttack.AimHeli, g.Attack);
            Assert.AreEqual(2.5f, g.ImpactIn, 0.03f);
            RunUntil(g, x => x.Step == GruntStep.Stagger, guarding: true, side: PilotSide.Right);
            // 보스전에서는 한 번으로 끝나지 않는다. 차례(헬기를 노림, 내려베기)가 돌 때마다 다시 나온다.
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(GruntAttack.Slam, g.Attack);
            RunUntil(g, x => x.Step == GruntStep.Recover);
            RunUntil(g, x => x.Step == GruntStep.Rise);
            Assert.AreEqual(GruntAttack.AimHeli, g.Attack);

            var h = Only(GruntAttack.AimHeli, GruntAttack.Slam);
            RunUntil(h, x => x.Step == GruntStep.Recover, guarding: true, side: PilotSide.Left);
            Assert.IsTrue(Has(h, GruntEventKind.HeliShot), "왼쪽으로 막으면 헬기로 나간다");
            Assert.IsFalse(Has(h, GruntEventKind.RobotHit));
        }

        static SkirmishSession Fight(GruntAttack[] attacks, bool solo = false)
        {
            var settings = SkirmishSettings.BossAct1();
            settings.grunts[0].spec.toughness = 1f;
            settings.grunts[0].spec.attacks = attacks;
            settings.grunts[0].spec.firstTimeScale = 1f;
            // 규칙을 재는 시험이다: 정해진 순서로 친다.
            settings.grunts[0].spec.brain = false;
            settings.grunts[0].spec.tempo = 1f;
            settings.grunts[0].spec.toughness = 1f;
            settings.grunts[0].spec.damageScale = 1f; settings.grunts[0].spec.recoil = 0f;
            settings.actRefill = 1f; settings.mechTurnSpeed = 0f;
            settings.droneEvery = 0f;
            var s = new SkirmishSession(settings) { Solo = solo };
            s.SetReady(true, true);
            return s;
        }

        [Test]
        public void 헬기를_노린_일격은_숨지_않으면_포를_5초_멈춘다()
        {
            var s = Fight(new[] { GruntAttack.AimHeli, GruntAttack.Slam });
            Play(s, 10f, mech: false, gunner: false, until: x => x.Events.Any(e => e.Kind == SkirmishEventKind.HeliShot));
            Assert.AreEqual(5f, s.State.cannonJam, 0.05f);
            Assert.AreEqual(100f, s.State.hull, "로봇은 피해가 없다");
            // 멈춘 동안에는 포가 나가지 않는다.
            var shots = Gun(s, 1f, x => new GunnerInput { fire = true, aim = AtBoss(x), pointer = AtBoss(x) });
            CollectionAssert.DoesNotContain(shots, SkirmishEventKind.CannonShot);

            var hidden = Fight(new[] { GruntAttack.AimHeli, GruntAttack.Slam });
            Gun(hidden, 10f, x => new GunnerInput { hide = true }, x => x.Events.Any(e => e.Kind == SkirmishEventKind.HeliShot));
            Assert.IsTrue(hidden.Events.Any(e => e.Kind == SkirmishEventKind.HeliShot));
            Assert.AreEqual(0f, hidden.State.cannonJam, "숨으면 피한다");
        }

        [Test]
        public void 자폭_떼는_3초_뒤에_넷이_한꺼번에_오고_혼자_할_때는_둘이다()
        {
            var s = Fight(new[] { GruntAttack.CallSwarm, GruntAttack.Slam });
            var seen = Play(s, 10f, mech: false, gunner: false, until: x => x.Events.Any(e => e.Kind == SkirmishEventKind.SwarmCalled));
            Assert.AreEqual(4, seen.Count(k => k == SkirmishEventKind.ShellFired));
            Assert.AreEqual(4, s.State.shells.Count(x => x.kind == ShellKind.BigShell));
            Assert.AreEqual(3.5f, s.State.elapsed, 0.2f, "자세 0.5초 뒤 예고 3초");

            var solo = Fight(new[] { GruntAttack.CallSwarm, GruntAttack.Slam }, solo: true);
            var alone = Play(solo, 10f, mech: false, gunner: false, until: x => x.Events.Any(e => e.Kind == SkirmishEventKind.SwarmCalled));
            Assert.AreEqual(2, alone.Count(k => k == SkirmishEventKind.ShellFired));
        }

        [Test]
        public void 스틱을_밀면_걷고_마당_밖으로는_나가지_못한다()
        {
            var s = Fight(new[] { GruntAttack.Slam });
            Play(s, 1f, mech: false, gunner: false);
            var start = s.State.mech;
            // 넓은 쪽(왼쪽, 헬기 반대편)으로 걷는다. 이름은 그대로 두었다: 아래의 right는 걷는 방향이다.
            var right = Quaternion.Euler(0f, s.Settings.mechYaw, 0f) * Vector3.left;
            void Walk(Vector3 direction, float seconds)
            {
                for (float t = 0f; t < seconds - 1e-4f; t += Dt) { s.SetMech(new MechInput { move = direction }); s.SetGunner(default); s.Tick(Dt); }
            }
            Walk(right, 1f);
            float aside = Vector3.Dot(s.State.mech - start, right);
            Assert.AreEqual(5.2f, aside, 0.6f, "초속 8, 0.7초에 걸쳐 빨라진다(무거운 출발)");
            Assert.AreEqual(22f, Vector3.Distance(s.State.mech, s.State.gruntPosition), 1.5f, "보스는 22를 맞춰 따라온다");
            // 스틱을 놓으면 그 자리에 선다(돌아오지 않는다).
            Walk(Vector3.zero, 1f);
            Assert.AreEqual(aside + 1.8f, Vector3.Dot(s.State.mech - start, right), 0.4f, "0.45초에 걸쳐 1.8 밀리며 선다");
            // 계속 가도 마당(왼쪽 18)을 넘지 못한다.
            Walk(right, 5f);
            Assert.AreEqual(18f, Vector3.Dot(s.State.mech - start, right), 0.1f);
        }

        [Test]
        public void 말이_필요한_예고_중에는_자폭_드론이_뜨지_않는다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.grunts[0].spec.toughness = 1f;
            settings.grunts[0].spec.attacks = new[] { GruntAttack.Feint };
            settings.droneEvery = 1f;
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            int fired = 0;
            for (int i = 0; i < Mathf.RoundToInt(20f / Dt); i++)
            {
                s.SetMech(default); s.SetGunner(default);
                bool calling = s.Grunt != null && s.Grunt.NeedsCall;
                s.Tick(Dt);
                bool shot = s.Events.Any(e => e.Kind == SkirmishEventKind.ShellFired);
                if (shot) fired++;
                if (calling && s.Grunt.NeedsCall) Assert.IsFalse(shot, "속임 베기 예고 중에 드론이 떴다");
            }
            Assert.Greater(fired, 0, "예고 사이에는 뜬다");
        }

        // ── 스캔과 약점 사격 (기획안 2026-11-27) ──

        static Vector3 AtBoss(SkirmishSession s) => (SkirmishSession.GruntCenter(s.State, s.Settings) - s.Settings.gunnerPost).normalized;
        static Vector3 AtWeakPoint(SkirmishSession s) => (s.State.weakPoint - s.Settings.gunnerPost).normalized;

        /// <summary>P2 입력을 정해 주며 돌린다. P1은 아무것도 하지 않는다.</summary>
        static List<SkirmishEventKind> Gun(SkirmishSession s, float seconds, System.Func<SkirmishSession, GunnerInput> input, System.Func<SkirmishSession, bool> until = null)
        {
            var seen = new List<SkirmishEventKind>();
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
            {
                s.SetMech(default);
                s.SetGunner(input(s));
                s.Tick(Dt);
                seen.AddRange(s.Events.Select(e => e.Kind));
                if (until != null && until(s)) break;
            }
            return seen;
        }

        /// <summary>보스가 선 뒤 버튼을 누른 채 보스를 겨눠 약점이 뜬 상태.</summary>
        static SkirmishSession Scanned()
        {
            var s = Act1();
            Gun(s, 0.1f, _ => default);
            Gun(s, 3f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true }, x => x.State.weakTimer > 0f);
            Assert.Greater(s.State.weakTimer, 0f, "스캔이 끝나면 약점이 뜬다");
            return s;
        }

        [Test]
        public void 버튼을_누른_채_2초_겨누면_약점이_4초_뜬다()
        {
            var s = Act1();
            Gun(s, 0.1f, _ => default);
            var seen = Gun(s, 1.9f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            Assert.AreEqual(0f, s.State.weakTimer, "2초가 되기 전에는 안 뜬다");
            Assert.AreEqual(SkirmishSession.GruntTarget, s.State.lockTarget);
            Assert.Greater(s.State.lockProgress, 0.9f);
            seen = Gun(s, 0.2f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            CollectionAssert.Contains(seen, SkirmishEventKind.WeakPointShown);
            Assert.AreEqual(4f, s.State.weakTimer, 0.15f);

            // 누른 채 4초가 지나면 꺼지고, 놓았다가 다시 눌러야 스캔이 된다.
            Gun(s, 4.2f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            Assert.AreEqual(0f, s.State.weakTimer);
            Assert.AreEqual(0f, s.State.lockProgress);
            Assert.AreEqual(3, s.State.missiles, "쏘지 않았으면 줄지 않는다");
        }

        [Test]
        public void 조준이_벗어나면_스캔은_처음부터다()
        {
            var s = Act1();
            Gun(s, 0.1f, _ => default);
            Gun(s, 1.5f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            Assert.Greater(s.State.lockProgress, 0.7f);
            Gun(s, 0.1f, x => new GunnerInput { aim = Vector3.up, lockHeld = true });
            Assert.AreEqual(0f, s.State.lockProgress);
            Gun(s, 1.5f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            Assert.AreEqual(0f, s.State.weakTimer, "다시 2초를 채워야 한다");
        }

        [Test]
        public void 스캔하는_동안에는_포가_나가지_않는다()
        {
            var s = Act1();
            Gun(s, 0.1f, _ => default);
            var seen = Gun(s, 1f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true, fire = true });
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.CannonShot);
            seen = Gun(s, 0.5f, x => new GunnerInput { aim = AtBoss(x), fire = true });
            CollectionAssert.Contains(seen, SkirmishEventKind.CannonShot);
        }

        [Test]
        public void 강한_탄은_쓰면_다시_찬다()
        {
            var s = Scanned();
            s.Settings.missileRecharge = 2f;
            Gun(s, 0.2f, x => new GunnerInput { aim = AtWeakPoint(x), lockHeld = true });
            Gun(s, 0.2f, x => new GunnerInput { aim = AtWeakPoint(x) });
            Assert.AreEqual(2, s.State.missiles);
            Gun(s, 2.2f, _ => default);
            Assert.AreEqual(3, s.State.missiles, "2초 뒤 한 발이 다시 찬다");
            Gun(s, 3f, _ => default);
            Assert.AreEqual(3, s.State.missiles, "셋을 넘지 않는다");
        }

        [Test]
        public void 약점을_겨누고_놓으면_강한_탄이_맞아_예고를_끊고_4초_튕겨난다()
        {
            var s = Scanned();
            float before = s.State.gruntHp;
            // 약점으로 조준을 옮긴 뒤 놓는다.
            Gun(s, 0.2f, x => new GunnerInput { aim = AtWeakPoint(x), lockHeld = true });
            var seen = Gun(s, 3f, x => new GunnerInput { aim = AtWeakPoint(x) }, x => x.State.gruntStep == GruntStep.Stagger);

            Assert.AreEqual(2, s.State.missiles);
            CollectionAssert.Contains(seen, SkirmishEventKind.MissileFired);
            CollectionAssert.Contains(seen, SkirmishEventKind.MissileHit);
            CollectionAssert.Contains(seen, SkirmishEventKind.EnemyStaggered);
            Assert.AreEqual(GruntStep.Stagger, s.State.gruntStep);
            Assert.AreEqual(4f, s.State.gruntTimer, 0.05f);
            Assert.AreEqual(before - 90f, s.State.gruntHp, 0.001f);
            Assert.AreEqual(0f, s.State.weakTimer, "쏘면 표시는 꺼진다");
        }

        [Test]
        public void 약점을_벗어나_놓으면_한_발만_줄어든다()
        {
            var s = Scanned();
            float before = s.State.gruntHp;
            var away = Quaternion.Euler(0f, 25f, 0f) * AtWeakPoint(s);
            Gun(s, 0.1f, x => new GunnerInput { aim = away, lockHeld = true });
            var seen = Gun(s, 4f, x => new GunnerInput { aim = away });

            Assert.AreEqual(2, s.State.missiles);
            CollectionAssert.Contains(seen, SkirmishEventKind.MissileFired);
            CollectionAssert.Contains(seen, SkirmishEventKind.MissileLost);
            CollectionAssert.DoesNotContain(seen, SkirmishEventKind.MissileHit);
            Assert.AreEqual(before, s.State.gruntHp);
        }

        [Test]
        public void 약점은_등_어깨_옆구리를_차례로_돌고_셋_다_허리_위다()
        {
            var s = Act1();
            Gun(s, 0.1f, _ => default);
            var heights = new List<float>();
            for (int i = 0; i < 3; i++)
            {
                Gun(s, 3f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true }, x => x.State.weakTimer > 0f);
                heights.Add(s.State.weakPoint.y);
                Assert.Less(Vector3.Distance(s.State.weakPoint, SkirmishSession.GruntCenter(s.State, s.Settings)), 20f, "약점은 보스 몸에 있다");
                // 취소하고 놓으면 쏘지 않고 다음 스캔으로.
                Gun(s, 0.1f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true, cancel = true });
                Gun(s, 0.1f, _ => default);
            }
            Assert.AreEqual(3, s.State.missiles, "취소하면 쓰지 않는다");
            Assert.Greater(heights[0], 20f, "등");
            Assert.Greater(heights[1], 20f, "어깨");
            Assert.Greater(heights[2], 17.5f, "옆구리도 허리(키의 절반) 위");
            Assert.Less(heights[2], heights[1], "옆구리는 어깨보다 낮다");
        }

        [Test]
        public void 혼자_할_때는_스캔이_없다()
        {
            var s = Act1(solo: true);
            Gun(s, 0.1f, _ => default);
            Gun(s, 3f, x => new GunnerInput { aim = AtBoss(x), lockHeld = true });
            Assert.AreEqual(0f, s.State.weakTimer);
            Assert.AreEqual(0f, s.State.lockProgress);
        }

        [Test]
        public void 자폭_드론은_12초마다_오고_막지_않으면_25를_맞는다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.grunts[0].spec.toughness = 1f;
            // 둘이 하는 판의 규칙이다(1인 게임의 보스전에는 드론이 없다).
            settings.droneEvery = 12f;
            // 보스의 공격은 빼고 드론만 본다.
            settings.grunt.idleSeconds = 1000f;
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            var seen = Play(s, 30f, mech: false, gunner: false);
            Assert.AreEqual(2, seen.Count(k => k == SkirmishEventKind.ShellFired), "12초와 24초에 하나씩");
            Assert.AreEqual(1, seen.Count(k => k == SkirmishEventKind.MechHit), "첫 드론이 닿았다(둘째는 아직 날아오는 중)");
            Assert.AreEqual(75f, s.State.hull);
        }

        [Test]
        public void P2가_자폭_드론을_두_발로_떨어뜨린다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.grunts[0].spec.toughness = 1f;
            settings.droneEvery = 12f;
            settings.grunt.idleSeconds = 1000f;
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            var seen = Play(s, 30f, mech: false, gunner: true);
            CollectionAssert.Contains(seen, SkirmishEventKind.ShellIntercepted);
            Assert.AreEqual(100f, s.State.hull);
        }

        [Test]
        public void 혼자_할_때는_체력_900에서_시작해_45에서_마무리로_넘어간다()
        {
            var s = Act1(solo: true);
            Play(s, 1f);
            Assert.AreEqual(900f, s.State.gruntHp);
            Play(s, 900f, until: x => x.State.finale != FinaleStep.None);
            Assert.AreEqual(45f, s.State.gruntHp);
            Play(s, 60f, until: x => x.State.phase != SkirmishPhase.Fighting);
            Assert.AreEqual(SkirmishPhase.Cleared, s.State.phase);
            Assert.AreEqual(0f, s.State.gruntHp);
        }

        [Test]
        public void 아무것도_안_하면_재기동_한_번_뒤에_실패한다()
        {
            var s = Act1();
            var seen = Play(s, 300f, mech: false, gunner: false, until: x => x.State.phase == SkirmishPhase.Failed);
            Assert.AreEqual(SkirmishPhase.Failed, s.State.phase);
            Assert.AreEqual(1, seen.Count(k => k == SkirmishEventKind.Rebooting));
            Assert.AreEqual(1200f, s.State.gruntHp);
        }

        [Test]
        public void 다시_시작하면_1막도_처음으로_돌아간다()
        {
            var s = Act1();
            Play(s, 900f, until: x => x.State.phase != SkirmishPhase.Fighting);
            s.Reset();
            s.SetReady(true, true);
            Play(s, 1f, mech: false, gunner: false);
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.AreEqual(1200f, s.State.gruntHp);
            Assert.AreEqual(0, s.State.act);
            Assert.IsFalse(s.State.swordBroken || s.State.shieldBroken, "검과 방패도 돌아온다");
            Assert.AreEqual(0, s.State.gruntsDown);
        }
    }
}
