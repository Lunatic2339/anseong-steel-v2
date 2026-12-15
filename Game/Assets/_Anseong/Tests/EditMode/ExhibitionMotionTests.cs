using System.Linq;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class ExhibitionMotionTests
    {
        const float Dt = 0.02f;

        [TestCase(GruntAttack.Slam, 2, 0)]
        [TestCase(GruntAttack.Swing, 2, 0)]
        [TestCase(GruntAttack.Kick, 5, 2)]
        [TestCase(GruntAttack.BigSlam, 7, 3)]
        [TestCase(GruntAttack.JumpSlam, 7, 3)]
        [TestCase(GruntAttack.Sweep, 6, 3)]
        [TestCase(GruntAttack.Rush, 10, 4)]
        [TestCase(GruntAttack.Shot, 0, 0)]
        [TestCase(GruntAttack.ChargedShot, 4, 1)]
        public void 밀림은_공격과_방어로_결정한다(GruntAttack attack, int hit, int guard)
        {
            Assert.AreEqual(hit, MechSlide.Metres(attack, false));
            Assert.AreEqual(guard, MechSlide.Metres(attack, true));
        }

        [TestCase(50)]
        [TestCase(72)]
        [TestCase(90)]
        public void 헤드셋_밀림은_속도와_거리에_상한이_있고_끝에서_제동한다(int hz)
        {
            var slide = new MechSlide();
            Assert.IsFalse(slide.Start(Vector3.right, 10f, true, 0f));
            Assert.IsTrue(slide.Start(Vector3.right + Vector3.up, 10f, true, 1f));
            Assert.IsFalse(slide.Start(Vector3.left, 5f, true, 1f));
            Vector3 moved = Vector3.zero;
            float peak = 0f, speed = 0f;
            for (int i = 0; i < 3 * hz && slide.Active; i++)
            {
                var step = slide.Travel(1f / hz);
                speed = step.magnitude * hz;
                peak = Mathf.Max(peak, speed);
                moved += step;
            }
            Assert.AreEqual(2.4f, moved.x, 0.0001f);
            Assert.AreEqual(0f, moved.y);
            Assert.LessOrEqual(peak, 2.001f);
            Assert.Less(speed, 0.1f);
        }

        [Test]
        public void 조종석_반응은_겹쳐도_상한을_넘지_않고_밀릴_때_걸음이_나지_않는다()
        {
            var f = new MechCameraFeel();
            var s = new CameraFeelSettings();
            f.Tick(Vector3.zero, Dt, s, false, true);
            f.Impact(Vector3.back, 0.2f);
            f.Thud(1f);
            f.Shake(1f, 0.5f);
            for (int i = 1; i <= 100; i++)
            {
                f.Tick(i * Vector3.forward * Dt * 6f, Dt, s, true, true);
                Assert.LessOrEqual(f.Offset.magnitude, 0.05501f);
            }
            Assert.AreEqual(0, f.Steps);
            Assert.AreEqual(Vector3.zero, f.Offset);
            s.maxOffset = 0f;
            f.Impact(Vector3.left, 0.1f);
            f.Tick(Vector3.forward * 12f, Dt, s, false, true);
            Assert.AreEqual(Vector3.zero, f.Offset);
        }

        [Test]
        public void 헤드셋_충격은_조종석에만_전해지고_추적_원점과_회전을_건드리지_않는다()
        {
            var rig = new GameObject("Tracking origin");
            var frame = new GameObject("Cockpit");
            try
            {
                rig.SetActive(false);
                var local = rig.AddComponent<SkirmishLocalInput>();
                var type = typeof(SkirmishLocalInput);
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                type.GetField("rig", fields).SetValue(local, rig.transform);
                type.GetField("cockpit", fields).SetValue(local, frame.transform);
                type.GetProperty("VrActive").SetValue(local, true);
                local.SetSeat(SkirmishSeat.Mech);
                rig.transform.rotation = Quaternion.Euler(2f, 79f, 4f);
                var rotation = rig.transform.rotation;
                var mech = new Vector3(100f, 0f, 632f);
                local.FollowMech(mech, Dt);
                var eye = rig.transform.position;
                var rest = frame.transform.position;
                local.Feel.Impact(Vector3.back, 0.2f);
                local.Feel.Shake(1f, 0.45f);
                local.Feel.Thud(1f);
                float peak = 0f;
                for (int i = 1; i <= 90; i++)
                {
                    var translation = Vector3.right * (i / 90f);
                    local.FollowMech(mech + translation, 1f / 90f, true);
                    Assert.Less(Vector3.Distance(eye + translation, rig.transform.position), 0.0001f);
                    Assert.AreEqual(rotation, rig.transform.rotation);
                    peak = Mathf.Max(peak, Vector3.Distance(rest + translation, frame.transform.position));
                }
                Assert.That(peak, Is.InRange(0.03f, 0.0551f));
            }
            finally
            {
                Object.DestroyImmediate(rig);
                Object.DestroyImmediate(frame);
            }
        }

        static SkirmishSession Fight(bool headset)
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            settings.intro = true;
            var s = new SkirmishSession(settings) { Solo = true, Headset = headset };
            s.SetReady(true, true);
            s.Tick(Dt);
            s.SkipStage();
            s.SkipStage();
            s.Tick(Dt);
            return s;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 연속_공격에는_한번만_밀리고_제동한다(bool blocked)
        {
            var s = Fight(true);
            s.ForceBossPattern(GruntAttack.Kick, GruntAttack.Slam);
            var origin = s.State.mech;
            int pushes = 0, brakes = 0;
            for (int i = 0; i < 500; i++)
            {
                s.SetMech(new MechInput { guard = blocked, guardSide = s.State.gruntSide });
                s.Tick(Dt);
                pushes += s.Events.Count(e => e.Kind == SkirmishEventKind.MechSliding);
                brakes += s.Events.Count(e => e.Kind == SkirmishEventKind.MechBraced);
                if (s.State.gruntBeat == 2 && (s.State.gruntStep == GruntStep.Recover || s.State.gruntStep == GruntStep.Stagger)) break;
            }
            Assert.AreEqual(1, pushes);
            Assert.AreEqual(1, brakes);
            Assert.AreEqual(blocked ? 0.7f : 1.75f, Vector3.Distance(origin, s.State.mech), 0.002f);
            s.Reset();
            Assert.IsFalse(s.State.sliding);
        }

        [Test]
        public void 돌진_도중_추적이_끊겨도_처음_정한_거리만_간다()
        {
            var s = Fight(true);
            var origin = s.State.mech;
            s.SetMech(new MechInput { dash = true, move = Vector3.forward });
            s.Tick(Dt);
            Assert.AreEqual(3f, Vector3.Distance(origin, s.Events.Single(e => e.Kind == SkirmishEventKind.MechDashed).To), 0.001f);
            s.Headset = false;
            s.SetMech(default);
            for (int i = 0; i < 50; i++) s.Tick(Dt);
            Assert.AreEqual(3f, Vector3.Distance(origin, s.State.mech), 0.002f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 쳐내거나_밀림을_꺼두면_강공격에도_발이_고정된다(bool perfect)
        {
            var s = Fight(true);
            s.Settings.pushScale = perfect ? 1f : 0f;
            s.ForceBossPattern(GruntAttack.BigSlam);
            var origin = s.State.mech;
            bool resolved = false;
            for (int i = 0; i < 450; i++)
            {
                s.SetMech(new MechInput { guard = !perfect || s.State.gruntStep == GruntStep.Strike && s.State.gruntTimer < 0.1f, guardSide = s.State.gruntSide });
                s.Tick(Dt);
                resolved |= s.Events.Any(e => e.Kind == (perfect ? SkirmishEventKind.GruntPerfectBlock : SkirmishEventKind.GruntBlocked));
                Assert.IsFalse(s.State.sliding);
                Assert.AreEqual(origin, s.State.mech);
                if (resolved) break;
            }
            Assert.IsTrue(resolved);
        }

        [TestCase(false, true, true)]
        [TestCase(false, true, false)]
        [TestCase(true, true, false)]
        [TestCase(true, false, false)]
        public void 맵_전투_추격은_선택이고_두_막과_강타를_거쳐_완주한다(bool follow, bool headset, bool single)
        {
            var s = Fight(headset);
            var st = s.State;
            var origin = st.mech;
            int seq = 0, legs = 0, driven = 0, braces = 0;
            float wait = 0f, far = 0f;
            bool hit = false;
            for (int i = 0; i < 30000 && st.phase == SkirmishPhase.Fighting; i++)
            {
                bool opening = st.gruntStep == GruntStep.Stagger && !st.bossDriven;
                bool finish = st.finale == FinaleStep.Open || st.finale == FinaleStep.Together;
                if (!opening && !finish) { wait = 0f; hit = false; }
                else if ((wait += Dt) > 0.68f && (!single || !hit || finish)) { seq++; wait = 0f; hit = true; }
                if (st.pursuit > 0) legs |= 1 << st.pursuit;
                var to = st.gruntPosition - st.mech;
                s.SetMech(new MechInput { guard = !opening && !finish, guardSide = st.gruntSide, guardDirection = to,
                    finishPose = st.finale == FinaleStep.Armed ? FinishPose.Extended : FinishPose.Ready,
                    move = follow && st.pursuit != 0 ? to.normalized : Vector3.zero, punchSeq = seq, punchDamage = 25f });
                s.Tick(Dt);
                far = Mathf.Max(far, Vector3.Distance(origin, st.mech));
                if (s.Events.Any(e => e.Kind == SkirmishEventKind.BossDriven))
                    TestContext.WriteLine($"강타 시 기체 {st.mech}, 보스 {st.gruntPosition}");
                driven += s.Events.Count(e => e.Kind == SkirmishEventKind.BossDriven);
                braces += s.Events.Count(e => e.Kind == SkirmishEventKind.BossBraced);
                Assert.That(st.mech.z, Is.InRange(600f, 666f));
            }
            TestContext.WriteLine($"추격 {follow}, VR 제한 {headset}, 단타 {single}, 소요 {st.statSeconds:F1}초, 시작점에서 최대 {far:F1}m, 이동 {legs}, 강타 {driven}회");
            Assert.AreEqual(SkirmishPhase.Cleared, st.phase);
            Assert.AreEqual(6, legs);
            Assert.Greater(driven, 0);
            Assert.AreEqual(driven, braces);
            if (follow) Assert.Greater(far, 25f);
            if (single) Assert.AreEqual(1, driven);
        }
    }
}
