using Anseong.Skirmish;
using Anseong.Haptics;
using Anseong.Pilot;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>주먹이나 검이 적의 몸에 실제로 닿았는지, 휘두르기 한 번이 한 대로만 쳐지는지.</summary>
    public class PunchContactTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void 타격한_쪽_손에_진동과_저항이_간다(bool left)
        {
            var impact = new SkirmishEvent { Kind = SkirmishEventKind.PunchHit, LeftPunch = left };
            var jolt = SkirmishImpactFeel.Sum(new[] { impact }, new SkirmishState { swordBroken = true }, false);
            Assert.AreEqual(left, jolt.leftOnly);
            Assert.AreEqual(!left, jolt.rightOnly);
            var cues = new ExoCueSettings();
            foreach (var kind in new[] { SkirmishEventKind.PunchHit, SkirmishEventKind.PunchBounced, SkirmishEventKind.FinaleBlow })
            {
                Assert.AreEqual(left, SkirmishExoRules.CommandFor(kind, PilotSide.Left, cues, left) != null);
                Assert.AreEqual(!left, SkirmishExoRules.CommandFor(kind, PilotSide.Right, cues, left) != null);
            }
        }

        [Test]
        public void 방패를_내리거나_옆으로_옮기거나_추적이_튀어도_펀치가_되지_않는다()
        {
            var gate = new LeftPunchGate();
            bool Move(Vector3 delta, bool free = true) => gate.Tick(free, delta, Vector3.forward, 0.02f, 1.5f);
            var jab = Vector3.forward * 0.04f;
            for (int i = 0; i < 6; i++) Assert.IsFalse(Move(jab, false));
            for (int i = 0; i < 6; i++) Assert.IsFalse(Move(jab));
            for (int i = 0; i < 5; i++) Assert.IsFalse(Move(Vector3.down * 0.05f));
            for (int i = 0; i < 5; i++) Assert.IsFalse(Move(Vector3.right * 0.06f + jab));
            Assert.IsFalse(Move(Vector3.forward));
            Assert.IsFalse(Move(jab));
            for (int i = 0; i < 3; i++) Assert.IsFalse(Move(Vector3.zero));
            Assert.IsFalse(Move(jab));
            Assert.IsTrue(Move(jab));
        }

        static readonly Vector3 Bottom = new Vector3(0f, 0f, 20f), Top = new Vector3(0f, 35f, 20f);

        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void VR_검은_짧은_왕복을_더하지_않고_긴_동작_중_접촉할_때_한번만_반응한다(int hz)
        {
            var gate = new FoundrySlash();
            float dt = 1f / hz;
            foreach (var axis in new[] { Vector3.right, Vector3.down })
            {
                for (int i = 0; i < 30; i++)
                {
                    float step = i % 6 < 3 ? .02f : -.02f;
                    Assert.IsFalse(gate.Tick(true, axis * step, Vector3.forward, dt, true));
                }
                gate.Reset();
                int hits = 0;
                for (int i = 1; i <= hz / 2; i++)
                {
                    // 1m/s의 큰 동작. 20cm를 넘은 뒤 23cm 지점에 모델 접촉이 온다.
                    if (!gate.Tick(true, axis * dt, Vector3.forward, dt, i * dt >= .23f)) continue;
                    hits++;
                    Assert.That(i * dt, Is.InRange(.23f, .23f + dt));
                }
                Assert.AreEqual(1, hits);
                gate.Reset();
            }
        }

        [Test]
        public void VR_검은_추적_끊김과_놓은_트리거를_넘어_누적하지_않고_접촉이_짧아도_끝까지_받는다()
        {
            var gate = new FoundrySlash();
            for (int i = 0; i < 20; i++)
                Assert.False(gate.Tick(true, Vector3.forward * .02f, Vector3.forward, .01f, true));
            for (int i = 0; i < 4; i++)
                Assert.False(gate.Tick(true, Vector3.right * .02f, Vector3.forward, .01f, true));
            gate.Reset();
            bool Move(float dx, bool held = true, float dt = .01f)
                => gate.Tick(held, Vector3.right * dx, Vector3.forward, dt, false);
            for (int i = 0; i < 9; i++) Assert.IsFalse(Move(.02f));
            Assert.IsFalse(Move(.02f, false));
            for (int i = 0; i < 9; i++) Assert.IsFalse(Move(.02f));
            Assert.IsFalse(Move(.4f));
            for (int i = 0; i < 9; i++) Assert.IsFalse(Move(.02f));
            Assert.IsFalse(Move(.2f, true, .2f));
            for (int i = 0; i < 12; i++) Assert.IsFalse(Move(.021f));
            Assert.IsFalse(Move(.021f));
            Assert.IsTrue(gate.Tick(true, Vector3.right * .021f, Vector3.forward, .01f, true));
            for (int i = 0; i < 30; i++) Assert.IsFalse(Move(.021f));
        }

        [Test]
        public void VR_왼손은_가속_구간을_포함해_8cm를_넘겨도_충분한_속도가_필요하다()
        {
            var gate = new LeftPunchGate();
            const float limit = FoundryDuel.PunchSpeed;
            bool Hit(float speed, bool free = true) => gate.Tick(free, Vector3.forward * (speed * .02f),
                Vector3.forward, .02f, limit, true) && speed >= limit;
            for (int i = 0; i < 3; i++) Assert.IsFalse(Hit(0));
            for (int i = 0; i < 3; i++) Assert.IsFalse(Hit(1f));
            Assert.IsTrue(Hit(1.35f));
            Assert.IsFalse(Hit(0f, false));
            for (int i = 0; i < 6; i++) Assert.IsFalse(Hit(1.4f));
            for (int i = 0; i < 3; i++) Assert.IsFalse(Hit(0));
            for (int i = 0; i < 10; i++) Assert.IsFalse(Hit(1.05f));
            Assert.IsTrue(Hit(1.15f));
        }

        [Test]
        public void 검은_양옆과_상하로_베고_뒤로_거두거나_추적이_튈_때는_치지_않는다()
        {
            foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward })
            {
                var turn = Quaternion.Euler(0, 70, 0);
                Assert.IsTrue(PunchContact.TrySwordSpeed(turn * dir * 2f, turn * Vector3.forward, 0.011f, out float speed));
                Assert.AreEqual(2f, speed, 0.001f);
                Assert.AreEqual(SwingEvent.Hit, new PunchSwing().Tick(true, speed, 1.5f, true, 0.011f, 0.6f));
            }
            Assert.IsTrue(PunchContact.TrySwordSpeed(Vector3.back * 3f, Vector3.forward, 0.011f, out var back));
            Assert.Zero(back);
            Assert.IsFalse(PunchContact.TrySwordSpeed(Vector3.up * 20f, Vector3.forward, 0.011f, out _));
            Assert.IsFalse(PunchContact.TrySwordSpeed(Vector3.up * 2f, Vector3.forward, 0.2f, out _));
        }

        [Test]
        public void 두_화면_사이로_검이_지나가도_실제로_몸통을_지날_때만_맞는다()
        {
            var a = new Vector3(-9, 4, -12);
            var b = new Vector3(9, 4, -12);
            bool Swept(float length) => PunchContact.SweptBlade(a, a + Vector3.forward * length,
                b, b + Vector3.forward * length, Top - Bottom, 3f);
            Assert.IsTrue(Swept(14f));
            Assert.IsFalse(Swept(5f));
        }

        [Test]
        public void 오른손은_보정한_각도에서_돌고_비교_모드와_검이_부러진_뒤에는_원래대로_고정된다()
        {
            var root = new GameObject("Arm");
            try
            {
                var rotation = Quaternion.Euler(0, 62, 0);
                root.transform.rotation = rotation;
                Transform Bone(Transform parent)
                {
                    var bone = new GameObject("Bone").transform;
                    bone.SetParent(parent, false);
                    bone.localPosition = Vector3.forward;
                    return bone;
                }
                var upper = Bone(root.transform);
                var fore = Bone(upper);
                var hand = Bone(fore);
                var right = new SkirmishMechArms.Arm { upper = upper, fore = fore, hand = hand,
                    fistForwardLocal = Vector3.forward, fistBackLocal = Vector3.up };
                var arms = root.AddComponent<SkirmishMechArms>();
                arms.Bind(root.transform, new SkirmishMechArms.Arm(), right, null);
                arms.BindSword(Bone(hand).gameObject.AddComponent<MeshRenderer>());
                var neutral = Quaternion.Euler(25f, -7f, 11f);
                var leftReach = rotation * new Vector3(-0.2f, -0.18f, 0.55f);
                var rightReach = rotation * new Vector3(0.2f, -0.18f, 0.55f);
                Assert.IsTrue(arms.CalibrateReach(Vector3.zero, rotation, leftReach, rightReach, rotation * neutral));
                Assert.IsTrue(arms.CalibrateGuard(Vector3.zero, rotation, rotation * new Vector3(-0.16f, -0.1f, 0.18f),
                    rotation * new Vector3(0.16f, -0.1f, 0.18f)));
                void Pose(Quaternion q)
                {
                    arms.SetHands(Vector3.zero, rotation, leftReach, rightReach, q);
                    arms.Apply(0.02f, true);
                }
                var fixedPose = hand.localRotation;
                Pose(rotation * neutral);
                var first = hand.rotation;
                Vector3 at = hand.position;
                var turn = rotation * Quaternion.Euler(30, 0, 0) * neutral;
                Pose(turn);
                Assert.That(Quaternion.Angle(first, hand.rotation), Is.InRange(28f, 32f));
                Assert.Less(Vector3.Distance(at, hand.position), 0.001f);
                Pose(default);
                Assert.Less(Quaternion.Angle(fixedPose, hand.localRotation), 0.1f);
                Pose(turn);
                arms.SetSword(false);
                Pose(turn);
                Assert.Less(Quaternion.Angle(fixedPose, hand.localRotation), 0.1f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void 검_끝이_몸통에_들어가면_닿은_것이다()
        {
            // 주먹은 몸통 8 밖에 있지만 검 길이 14가 닿는다.
            Assert.IsTrue(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.forward, 14f, Bottom, Top, 8f, out var point));
            Assert.AreEqual(14f, point.z, 0.01f, "몸통에 가장 가까운 자리는 검 끝이다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.forward, 2f, Bottom, Top, 8f, out _), "맨주먹은 안 닿는다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 20f, 0f), Vector3.right, 14f, Bottom, Top, 8f, out _), "옆으로 뻗으면 안 닿는다");
            Assert.IsFalse(PunchContact.Touches(new Vector3(0f, 60f, 0f), Vector3.forward, 14f, Bottom, Top, 8f, out _), "머리 위로 지나가면 안 닿는다");
        }

        [Test]
        public void 휘두르기_한_번은_닿는_순간_한_대만_친다()
        {
            var swing = new PunchSwing();
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 0.5f, 1.5f, true, 0.02f, 0.6f), "느리면 시작하지 않는다");
            Assert.AreEqual(SwingEvent.None, swing.Tick(false, 3f, 1.5f, true, 0.02f, 0.6f), "쥐지 않으면 시작하지 않는다");
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f), "아직 안 닿았다");
            Assert.AreEqual(SwingEvent.Hit, swing.Tick(true, 3f, 1.5f, true, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 3f, 1.5f, true, 0.02f, 0.6f), "닿아 있어도 한 대뿐이다");
            Assert.AreEqual(SwingEvent.None, swing.Tick(true, 0.1f, 1.5f, true, 0.02f, 0.6f), "맞힌 휘두르기는 조용히 끝난다");
            Assert.IsFalse(swing.Swinging);
        }

        [Test]
        public void 닿지_못하고_끝나면_빗나간_것이다()
        {
            var swing = new PunchSwing();
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.Missed, swing.Tick(true, 0.2f, 1.5f, false, 0.02f, 0.6f), "손이 느려지면 끝난다");
            Assert.AreEqual(SwingEvent.Started, swing.Tick(true, 3f, 1.5f, false, 0.02f, 0.6f));
            Assert.AreEqual(SwingEvent.Missed, swing.Tick(true, 3f, 1.5f, false, 0.7f, 0.6f), "너무 오래 걸려도 끝난다");
        }
    }
}
