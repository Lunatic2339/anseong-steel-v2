using System.Linq;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 보스전 마무리. 느린 시간 속에서 화면이 시키는 일을 해내야 넘어간다. 여기서는 지지 않는다.
    /// 1인 시연은 마지막 공격을 막고 두 손으로 충전한 뒤 친다. 일반 1인 모드는 가슴을 연 뒤 왼팔로 붙들고 한 번 더 친다.
    /// 2인(꺼 둔 갈래): P1이 받아 내고, P2가 가슴을 터뜨리고, 둘이 같은 때에 넣는다.
    /// </summary>
    public class BossFinaleTests
    {
        const float Dt = 0.02f;

        /// <summary>맞붙은 지 1초 뒤에 마무리가 시작되는 보스전. 저절로 넘어가는 것은 끈다. two = 헬기와 P2가 있는 판.</summary>
        static SkirmishSession Start(float auto = 0f, bool two = false)
        {
            var settings = SkirmishSettings.BossAct1();
            settings.singlePlayer = !two;
            settings.finaleAfterSeconds = 1f;
            settings.finaleAutoSeconds = auto;
            settings.droneEvery = 0f;
            var s = new SkirmishSession(settings) { Solo = !two };
            s.SetReady(true, true);
            return s;
        }

        static bool Run(SkirmishSession s, float seconds, System.Func<SkirmishState, bool> until, MechInput mech = default, GunnerInput gunner = default)
        {
            for (float t = 0f; t < seconds; t += Dt)
            {
                s.SetMech(mech);
                s.SetGunner(gunner);
                s.Tick(Dt);
                if (until != null && until(s.State)) return true;
            }
            return until == null;
        }

        static GunnerInput AtChest(SkirmishSession s, bool fire = false, bool hold = false)
        {
            var aim = (s.State.weakPoint - s.Settings.gunnerPost).normalized;
            return new GunnerInput { aim = aim, pointer = aim, fire = fire, lockHeld = hold };
        }

        static MechInput Punch(int seq, bool guard = false) => new MechInput { punchSeq = seq, punchDamage = 25f, guard = guard };

        static SkirmishSession ExhibitionOpening()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.intro = settings.singlePlayer = true;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            s.Tick(Dt);
            s.SkipStage(); s.SkipStage();
            for (int i = 0; i < 9000; i++)
            {
                var st = s.State;
                if (st.swordBroken && st.gruntStep == GruntStep.Stagger && !st.bossDriven) return s;
                var input = SkirmishBots.Mech(st, settings);
                s.SetMech(input);
                s.Tick(Dt);
            }
            Assert.Fail("검 파손 뒤 반격 기회가 오지 않았다");
            return s;
        }

        static MechInput Pose(FinishPose p) => new MechInput { finishPose = p };

        static SkirmishSession ToCharge(bool left = false)
        {
            var s = ExhibitionOpening();
            var st = s.State;
            s.Settings.finaleAfterSeconds = .01f;
            s.Grunt.ForceHp(.08f * s.Grunt.MaxHp);
            Run(s, .1f, null);
            Assert.AreEqual(FinaleStep.None, st.finale);
            int hits = st.statHits;
            Run(s, Dt, null, new MechInput { punchSeq = 9001, punchDamage = 9000f, leftPunch = left });
            Assert.AreEqual(.05f * s.Grunt.MaxHp, st.gruntHp, .001f);
            Assert.AreEqual(hits + 1, st.statHits);
            Run(s, Dt, null);
            Assert.AreEqual(FinaleStep.Raise, st.finale);
            Run(s, 5f, null);
            Assert.AreEqual(FinaleStep.Catch, st.finale);
            Assert.IsTrue(Run(s, 1f, x => x.finale == FinaleStep.Charge, new MechInput { guard = true }));
            return s;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 시연_마지막_방어_충전_동시타격_비행_격파(bool left)
        {
            var s = ToCharge(left);
            var st = s.State;
            var origin = st.gruntPosition;
            int hits = st.statHits;
            Run(s, 2f, null, Pose(FinishPose.Extended));
            Assert.AreEqual(0, st.finaleProgress);
            Run(s, .9f, null, Pose(FinishPose.Ready));
            Assert.That(st.finaleProgress, Is.InRange(.50f, .56f));
            Assert.IsTrue(st.FistsCharged);
            Run(s, Dt, null);
            Assert.Zero(st.finaleProgress);
            Run(s, 2f, null, Pose(FinishPose.Ready));
            Assert.AreEqual(FinaleStep.Armed, st.finale);
            Run(s, .22f, null, Pose(FinishPose.Extended & ~FinishPose.RightOut));
            Run(s, Dt, null, Pose(FinishPose.Extended));
            Assert.AreEqual(FinaleStep.Blow, st.finale);
            Assert.AreEqual(0f, st.gruntHp);
            Assert.IsFalse(st.FistsCharged);
            Assert.AreEqual(1, s.Events.Count(e => e.Kind == SkirmishEventKind.FinaleBlow));
            Run(s, .16f, null);
            Assert.AreEqual(origin, st.gruntPosition);
            Run(s, .6f, null);
            Assert.Greater(st.gruntPosition.y - origin.y, 5f);
            Assert.Greater(Vector3.Distance(origin, st.gruntPosition), 15f);
            Assert.IsTrue(Run(s, 2f, x => s.Events.Any(e => e.Kind == SkirmishEventKind.BossLanded)));
            Assert.IsTrue(Run(s, 1f, x => s.Events.Any(e => e.Kind == SkirmishEventKind.BossCrashed)));
            Assert.AreEqual(SkirmishPhase.Fighting, st.phase);
            Assert.IsTrue(Run(s, 2f, x => x.phase == SkirmishPhase.Cleared));
            Assert.AreEqual(68f, Vector3.Distance(origin, st.gruntPosition), .01f);
            Assert.AreEqual(1, st.gruntsDown);
            Assert.AreEqual(hits + 1, st.statHits);
        }

        [Test]
        public void 한쪽만_뻗거나_추적을_잃어도_오발하지_않고_같은_자리에서_재시도()
        {
            var s = ToCharge();
            var st = s.State;
            var pos = st.mech;
            Run(s, 2f, null, Pose(FinishPose.Ready));
            Run(s, .5f, null, Pose(FinishPose.Extended & ~FinishPose.LeftOut));
            Run(s, Dt, null, Pose(FinishPose.Extended));
            Assert.AreEqual(FinaleStep.Charge, st.finale);
            Run(s, 2f, null, Pose(FinishPose.Ready));
            Run(s, Dt, null, Pose(FinishPose.Lost));
            Run(s, 17f, null, new MechInput { dash = true, move = Vector3.left, punchDamage = 1000f, punchSeq = 888 });
            Assert.AreEqual(FinaleStep.Charge, st.finale);
            Assert.AreEqual(pos, st.mech);
            Run(s, 2f, null, Pose(FinishPose.Ready));
            Run(s, Dt, null, Pose(FinishPose.Extended));
            Assert.AreEqual(FinaleStep.Blow, st.finale);
        }

        [Test]
        public void 기체가_옆으로_돌아도_보정한_두_손의_정면을_같이_인식한다()
        {
            var root = new GameObject("Dual pose test");
            try
            {
                var arms = root.AddComponent<SkirmishMechArms>();
                var eye = new Vector3(105f, 30f, 644f);
                var facing = Quaternion.Euler(0, 70f, 0);
                var body = Quaternion.Euler(0, 103f, 0);
                var gaze = facing * Vector3.forward;
                var l0 = eye + facing * new Vector3(-.16f, -.1f, .18f);
                var r0 = eye + facing * new Vector3(.16f, -.1f, .18f);
                var l1 = eye + facing * new Vector3(-.2f, -.18f, .55f);
                var r1 = eye + facing * new Vector3(.2f, -.18f, .61f);
                Assert.IsTrue(arms.CalibrateReach(eye, facing, l1, r1));
                Assert.IsTrue(arms.CalibrateGuard(eye, facing, l0, r0));
                arms.SetHands(eye, body, l0, r0);
                Assert.AreEqual(FinishPose.Ready, arms.ReadFinishPose(true, body, gaze));
                arms.SetHands(eye, body, l1, r1);
                Assert.AreEqual(FinishPose.Extended, arms.ReadFinishPose(true, body, gaze));
                Assert.AreNotEqual(FinishPose.Extended, arms.ReadFinishPose(false, body, gaze));
                arms.SetHands(eye, body, l1, r1 + Vector3.down);
                Assert.AreNotEqual(FinishPose.Extended, arms.ReadFinishPose(true, body, gaze));
                arms.ClearHands();
                Assert.AreEqual(FinishPose.Lost, arms.ReadFinishPose(true, body, gaze));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void 양팔_마무리는_벽에_충돌을_한_번만_보낸다()
        {
            var s = ToCharge();
            var before = ArenaWreck.Ray;
            try
            {
                ArenaWreck.Ray = (from, dir, max) => max >= 58f ? 58f : -1f;
                Run(s, 2f, null, Pose(FinishPose.Ready));
                var start = s.State.gruntPosition;
                int crashes = 0;
                for (int i = 0; i < 220; ++i)
                {
                    Run(s, Dt, null, Pose(FinishPose.Extended));
                    foreach (var e in s.Events.Where(e => e.Kind == SkirmishEventKind.BossCrashed))
                    {
                        Assert.AreEqual(1, e.Id);
                        var delta = e.To - start;
                        Assert.AreEqual(58f, new Vector2(delta.x, delta.z).magnitude, .01f);
                        crashes++;
                    }
                }
                Assert.AreEqual(1, crashes);
                Assert.AreEqual(53f, Vector3.Distance(start, s.State.gruntPosition), .01f);
            }
            finally { ArenaWreck.Ray = before; }
        }

        [Test]
        public void 전시판은_왼손_그립으로_막고_검지가_공격한다()
        {
            Assert.IsTrue(DualStrike.Guard(true, false, true));
            Assert.IsFalse(DualStrike.Guard(true, true, false));
            Assert.IsTrue(DualStrike.Guard(false, true, false));
            Assert.IsFalse(DualStrike.LeftStrike(false, true, false));
            Assert.IsFalse(DualStrike.LeftStrike(true, true, true));
            Assert.IsFalse(DualStrike.LeftStrike(true, false, false));
            Assert.IsTrue(DualStrike.LeftStrike(true, true, false));
        }

        [Test]
        public void 시연_막는_중에_왼손_타격은_무시하고_손을_풀면_펀치가_된다()
        {
            var s = ExhibitionOpening();
            int hits = s.State.statHits;
            var strike = new MechInput { guard = true, punchSeq = 9001, leftPunch = true, punchDamage = 5f };
            Run(s, Dt, null, strike);
            Assert.IsTrue(s.State.shieldOpen);
            strike.guard = false;
            Run(s, Dt, null, strike);
            Assert.IsFalse(s.State.shieldOpen);
            Assert.AreEqual(hits, s.State.statHits);
            strike.punchSeq++;
            Run(s, Dt, null, strike);
            Assert.IsTrue(s.Events.Single(e => e.Kind == SkirmishEventKind.PunchHit).LeftPunch);
            Run(s, 0.3f, null, strike);
            Assert.AreEqual(hits + 1, s.State.statHits);
            Assert.AreEqual(FinaleStep.None, s.State.finale);
        }

        static SkirmishSession AtCatch(bool two = false)
        {
            var s = Start(two: two);
            Assert.IsTrue(Run(s, 20f, st => st.finale == FinaleStep.Catch), "보스가 칼을 든 뒤 P1의 차례가 온다");
            return s;
        }

        static SkirmishSession AtOpen(bool two = false)
        {
            var s = AtCatch(two);
            Assert.IsTrue(Run(s, 2f, st => st.finale == FinaleStep.Open, new MechInput { guard = true }), "막으면 받아 낸다");
            return s;
        }

        /// <summary>1인 게임: 가슴을 세 번 쳐서 터뜨린 직후.</summary>
        static SkirmishSession AtFinish()
        {
            var s = AtOpen();
            for (int i = 1; i <= 3; i++) Run(s, 0.3f, null, Punch(i));
            Assert.AreEqual(FinaleStep.Together, s.State.finale, "세 번 치면 터진다");
            return s;
        }

        static SkirmishSession AtTogether()
        {
            var s = AtOpen(two: true);
            Assert.IsTrue(Run(s, 3f, st => st.finale == FinaleStep.Together, default, AtChest(s, fire: true)), "가슴을 맞히면 터진다");
            return s;
        }

        [Test]
        public void 시간이_다_되면_체력과_상관없이_마무리가_시작되고_보스는_더_공격하지_않는다()
        {
            var s = Start();
            Assert.IsTrue(Run(s, 20f, st => st.finale == FinaleStep.Raise));
            Assert.Greater(s.State.gruntHp, 800f, "체력이 남아 있어도 시작한다");
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleStarted));
            float hull = s.State.hull;
            Run(s, 10f, null);
            Assert.AreEqual(FinaleStep.Catch, s.State.finale, "아무도 안 하면 그 단계에서 기다린다");
            Assert.AreEqual(hull, s.State.hull, "마무리에서는 맞지 않는다");
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.Greater(s.State.slowMotion, 0f, "마무리 내내 시간이 느리다");
            Assert.IsFalse(s.State.shells.Any(x => x.kind == ShellKind.BigShell), "자폭 드론은 오지 않는다");
        }

        [Test]
        public void P1이_막고_있어야_받아_낸다()
        {
            var s = AtCatch();
            Run(s, 0.2f, null, new MechInput { guard = true });
            Assert.AreEqual(FinaleStep.Catch, s.State.finale, "0.3초를 채우기 전");
            Run(s, 0.1f, null);
            Assert.AreEqual(0f, s.State.finaleProgress, "팔을 내리면 처음부터");
            Assert.IsTrue(Run(s, 1f, st => st.finale == FinaleStep.Open, new MechInput { guard = true }));
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleCaught));
        }

        [Test]
        public void 일인_가슴을_주먹으로_세_번_쳐야_터진다()
        {
            var s = AtOpen();
            // 가만히 있거나 막고만 있으면 차지 않는다. 저절로 넘어가지 않는다.
            Run(s, 3f, null, new MechInput { guard = true });
            Assert.AreEqual(FinaleStep.Open, s.State.finale);
            Assert.AreEqual(0f, s.State.finaleProgress);
            // 한 대마다 한 칸. 주먹이 들어간 사건이 가슴 자리에서 난다.
            Run(s, Dt, null, Punch(1));
            Assert.AreEqual(1f / 3f, s.State.finaleProgress, 0.01f);
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.PunchHit));
            Run(s, 0.5f, null, Punch(1));
            Assert.AreEqual(1f / 3f, s.State.finaleProgress, 0.01f, "같은 주먹은 한 번만 센다");
            Run(s, 0.3f, null, Punch(2));
            Assert.AreEqual(FinaleStep.Open, s.State.finale);
            Run(s, Dt, null, Punch(3));
            Assert.AreEqual(FinaleStep.Together, s.State.finale);
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleOpened));
            Assert.IsFalse(s.State.finaleMech, "가슴을 터뜨린 주먹은 끝내는 주먹으로 치지 않는다");
        }

        [Test]
        public void 일인_왼팔로_붙든_채_오른_주먹을_내야_끝난다()
        {
            var s = AtFinish();
            // 주먹만: 잠깐 유효하다가 사라진다.
            Run(s, Dt, null, Punch(4));
            Assert.IsTrue(s.State.finaleMech);
            Assert.IsFalse(s.State.finaleGunner);
            Run(s, 3f, null, Punch(4));
            Assert.IsFalse(s.State.finaleMech, "1.5초가 지나면 다시 내야 한다");
            Assert.AreEqual(FinaleStep.Together, s.State.finale);
            // 붙들기만.
            Run(s, 3f, null, new MechInput { guard = true, punchSeq = 4, punchDamage = 25f });
            Assert.IsTrue(s.State.finaleGunner, "왼팔로 붙들고 있다");
            Assert.AreEqual(FinaleStep.Together, s.State.finale);
            // 붙든 채로 주먹.
            Assert.IsTrue(Run(s, 0.1f, st => st.finale == FinaleStep.Blow, Punch(5, guard: true)));
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleBlow));
            Assert.IsTrue(Run(s, 4f, st => st.phase == SkirmishPhase.Cleared));
            Assert.AreEqual(0f, s.State.gruntHp);
            Assert.AreEqual(GruntStep.Dead, s.State.gruntStep);
            Assert.AreEqual(1, s.State.gruntsDown);
        }

        [Test]
        public void 일인_주먹을_먼저_내고_곧바로_붙들어도_끝난다()
        {
            var s = AtFinish();
            Run(s, 1f, null, Punch(4));
            Assert.IsTrue(Run(s, 0.1f, st => st.finale == FinaleStep.Blow, new MechInput { guard = true, punchSeq = 4, punchDamage = 25f }));
        }

        [Test]
        public void 일인_멀리_있으면_다가가야_한다()
        {
            var s = AtCatch();
            Assert.IsTrue(SkirmishSession.FinaleNear(s.State, s.Settings), "맞붙은 거리에서는 바로 할 수 있다");
            // 뒤로 걸어서 물러난다(마당 끝까지).
            var back = Quaternion.Euler(0f, s.Settings.mechYaw, 0f) * Vector3.back;
            Run(s, 6f, null, new MechInput { move = back });
            Assert.IsFalse(SkirmishSession.FinaleNear(s.State, s.Settings));
            Run(s, 2f, null, new MechInput { guard = true });
            Assert.AreEqual(FinaleStep.Catch, s.State.finale, "멀리서는 막아도 받아 낸 것이 아니다");
            Assert.AreEqual(0f, s.State.finaleProgress);
            // 다시 다가가서 막는다.
            Run(s, 6f, st => SkirmishSession.FinaleNear(st, s.Settings), new MechInput { move = -back });
            Assert.IsTrue(Run(s, 1f, st => st.finale == FinaleStep.Open, new MechInput { guard = true }));
        }

        [Test]
        public void 일인_보스가_멀리_있을_때는_들어온_뒤에_시작한다()
        {
            // 포를 쏘러 멀리 물러나 있을 때 마무리할 때가 된다. 로봇이 걷는 범위는 거기까지 닿지 않는다.
            var settings = SkirmishSettings.BossAct1();
            settings.finaleAfterSeconds = 6f;
            settings.droneEvery = 0f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            Assert.IsTrue(Run(s, 60f, st => st.gruntStep != GruntStep.Approach && st.gruntStep != GruntStep.Waiting), "보스가 와서 맞붙는다");
            s.ForceBossPattern(GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot);
            bool far = false;
            Assert.IsTrue(Run(s, 60f, st =>
            {
                far |= !SkirmishSession.FinaleNear(st, s.Settings);
                return st.finale != FinaleStep.None;
            }, new MechInput { guard = true }), "마무리는 시작된다");
            Assert.IsTrue(far, "보스가 닿지 않는 데까지 물러났었다");
            Assert.IsTrue(SkirmishSession.FinaleNear(s.State, s.Settings), "시작할 때는 주먹이 닿는 거리다");
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
        }

        [Test]
        public void 일인_자동_조작이_혼자_마무리를_끝낸다()
        {
            var s = Start();
            bool done = false;
            for (float t = 0f; t < 40f && !done; t += Dt)
            {
                s.SetMech(SkirmishBots.Mech(s.State, s.Settings));
                s.Tick(Dt);
                done = s.State.phase == SkirmishPhase.Cleared;
            }
            Assert.IsTrue(done);
        }

        [Test]
        public void 이인_P2가_가슴의_표시를_쏴야_터진다()
        {
            var s = AtOpen(two: true);
            // 다른 곳을 쏘거나, 겨누기만 하고 안 쏘면 차지 않는다. P1의 주먹으로도 차지 않는다.
            Run(s, 2f, null, Punch(1), new GunnerInput { aim = Vector3.up, fire = true });
            Assert.AreEqual(0f, s.State.finaleProgress);
            Run(s, 2f, null, default, AtChest(s));
            Assert.AreEqual(0f, s.State.finaleProgress);
            Run(s, 1f, null, default, AtChest(s, fire: true));
            Assert.AreEqual(FinaleStep.Open, s.State.finale);
            Assert.Greater(s.State.finaleProgress, 0.5f);
            Assert.IsTrue(Run(s, 1f, st => st.finale == FinaleStep.Together, default, AtChest(s, fire: true)));
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleOpened));
        }

        [Test]
        public void 이인_한_사람만으로는_끝나지_않는다()
        {
            var s = AtTogether();
            // P1만: 주먹은 잠깐 유효하다가 사라진다. 막고 있어도 P2의 몫이 되지 않는다.
            Run(s, Dt, null, Punch(1, guard: true));
            Assert.IsTrue(s.State.finaleMech);
            Run(s, 3f, null, Punch(1, guard: true));
            Assert.IsFalse(s.State.finaleMech, "1.5초가 지나면 다시 내야 한다");
            Assert.AreEqual(FinaleStep.Together, s.State.finale);
            // P2만.
            Run(s, 3f, null, Punch(1), AtChest(s, hold: true));
            Assert.IsTrue(s.State.finaleGunner);
            Assert.AreEqual(FinaleStep.Together, s.State.finale);
            Assert.AreEqual(-1, s.State.lockTarget, "마무리에서는 스캔이 돌지 않는다");
        }

        [Test]
        public void 이인_둘이_같은_때에_하면_보스가_쓰러지고_끝난다()
        {
            var s = AtTogether();
            // P1이 먼저 주먹을 내고, 1초 뒤에 P2가 누른다.
            Run(s, 1f, null, Punch(1));
            Assert.IsTrue(Run(s, 0.1f, st => st.finale == FinaleStep.Blow, Punch(1), AtChest(s, hold: true)));
            Assert.IsTrue(s.Events.Any(e => e.Kind == SkirmishEventKind.FinaleBlow));
            Assert.IsTrue(Run(s, 4f, st => st.phase == SkirmishPhase.Cleared));
            Assert.AreEqual(0f, s.State.gruntHp);
            Assert.AreEqual(GruntStep.Dead, s.State.gruntStep);
            Assert.AreEqual(1, s.State.gruntsDown);
        }

        [Test]
        public void 아무도_안_하면_15초마다_저절로_넘어가서_멈춰_있지_않는다()
        {
            var s = Start(auto: 15f);
            Assert.IsTrue(Run(s, 60f, st => st.phase == SkirmishPhase.Cleared), "1 + 1.2 + 15 × 3 + 2초 안에 끝난다");
        }

        [Test]
        public void 이인_자동_조작_둘이_마무리를_끝낸다()
        {
            var s = Start(two: true);
            bool done = false;
            for (float t = 0f; t < 30f && !done; t += Dt)
            {
                s.SetMech(SkirmishBots.Mech(s.State, s.Settings));
                s.SetGunner(SkirmishBots.Gunner(s.State, s.Settings));
                s.Tick(Dt);
                done = s.State.phase == SkirmishPhase.Cleared;
            }
            Assert.IsTrue(done);
        }
    }
}
