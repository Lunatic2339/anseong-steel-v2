using System.Collections.Generic;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>조종석의 떨림과 내려앉음, 사건마다의 충격 세기.</summary>
    public class ImpactFeelTests
    {
        const float Dt = 1f / 90f;

        [Test]
        public void 떨림은_정해진_폭_안에서_움직이다가_정해진_시간에_멎는다()
        {
            var feel = new MechCameraFeel();
            var s = new CameraFeelSettings();
            feel.Tick(Vector3.zero, Dt, s);
            feel.Shake(1f, 0.5f);
            float largest = 0f;
            bool moved = false;
            for (int i = 0; i < 45; i++)
            {
                feel.Tick(Vector3.zero, Dt, s);
                largest = Mathf.Max(largest, feel.Offset.magnitude);
                if (feel.Offset.sqrMagnitude > 1e-8f) moved = true;
            }
            Assert.IsTrue(moved);
            Assert.LessOrEqual(largest, s.shakeSize * 1.3f, "세 축을 합쳐도 정한 폭을 크게 넘지 않는다");
            Assert.Greater(largest, s.shakeSize * 0.4f, "가장 센 떨림은 눈에 보일 만큼은 된다");
            for (int i = 0; i < 10; i++) feel.Tick(Vector3.zero, Dt, s);
            Assert.AreEqual(Vector3.zero, feel.Offset, "0.5초 뒤에는 멎는다");
        }

        [Test]
        public void 약한_떨림이_센_떨림을_덮지_않는다()
        {
            var feel = new MechCameraFeel();
            var s = new CameraFeelSettings();
            feel.Shake(1f, 0.5f);
            feel.Tick(Vector3.zero, Dt, s);
            float before = feel.ShakeNow;
            feel.Shake(0.2f, 0.2f);
            Assert.AreEqual(before, feel.ShakeNow, 1e-5f);
        }

        [Test]
        public void 바깥의_충격에는_아래로만_내려앉았다가_돌아온다()
        {
            var feel = new MechCameraFeel();
            var s = new CameraFeelSettings();
            feel.Tick(Vector3.zero, Dt, s);
            feel.Thud(1f);
            float deepest = 0f;
            int steps = feel.Steps;
            for (int i = 0; i < 200; i++)
            {
                feel.Tick(Vector3.zero, Dt, s);
                Assert.AreEqual(0f, feel.Offset.x, 1e-6f);
                Assert.AreEqual(0f, feel.Offset.z, 1e-6f);
                Assert.LessOrEqual(feel.Offset.y, 1e-6f);
                deepest = Mathf.Min(deepest, feel.Offset.y);
                Assert.IsFalse(feel.Stepped, "발소리로 세지 않는다");
            }
            Assert.AreEqual(-s.thudDip, deepest, 0.004f);
            Assert.AreEqual(steps, feel.Steps);
            Assert.AreEqual(0f, feel.Offset.y, 1e-4f, "2초 뒤에는 돌아와 있다");
        }

        [Test]
        public void 떨림을_끄면_떨지_않는다()
        {
            var feel = new MechCameraFeel();
            var s = new CameraFeelSettings { shakes = false };
            feel.Shake(1f, 0.5f);
            for (int i = 0; i < 20; i++) { feel.Tick(Vector3.zero, Dt, s); Assert.AreEqual(Vector3.zero, feel.Offset); }
        }

        static SkirmishEvent E(SkirmishEventKind kind, Vector3 from, Vector3 to, int id = 0) => new SkirmishEvent { Kind = kind, Id = id, From = from, To = to };

        [Test]
        public void 맞은_것이_막은_것보다_세고_큰_일격이_보통_일격보다_세다()
        {
            var st = new SkirmishState();
            var hit = SkirmishImpactFeel.For(E(SkirmishEventKind.MechHit, Vector3.forward, Vector3.zero), st);
            var block = SkirmishImpactFeel.For(E(SkirmishEventKind.GruntBlocked, Vector3.forward, Vector3.zero, (int)GruntAttack.Slam), st);
            var big = SkirmishImpactFeel.For(E(SkirmishEventKind.GruntBlocked, Vector3.forward, Vector3.zero, (int)GruntAttack.BigSlam), st);
            Assert.Greater(hit.shake, big.shake);
            Assert.Greater(big.shake, block.shake);
            Assert.Greater(hit.stop, block.stop);
            Assert.Greater(block.stop, 0f);
        }

        [Test]
        public void 딱_맞춰_막은_것과_내_검은_화면을_세우지_않는다()
        {
            // 딱 맞춰 막으면 규칙이 시간을 느리게 하고, 내 검이 들어가면 규칙이 보스와 오른팔을 세운다. 겹치지 않게 한다.
            var st = new SkirmishState();
            Assert.AreEqual(0f, SkirmishImpactFeel.For(E(SkirmishEventKind.GruntPerfectBlock, Vector3.forward, Vector3.zero), st).stop);
            var sword = SkirmishImpactFeel.For(E(SkirmishEventKind.PunchHit, Vector3.zero, Vector3.forward), st);
            Assert.AreEqual(0f, sword.stop);
            Assert.IsTrue(sword.rightOnly, "검을 쥔 손에만 온다");
            Assert.Greater(sword.rumble, 0f);
        }

        [Test]
        public void 땅을_친_대검은_가까울수록_세다()
        {
            var st = new SkirmishState { mech = Vector3.zero };
            var near = SkirmishImpactFeel.For(E(SkirmishEventKind.GruntWhiffed, Vector3.zero, new Vector3(0f, 0f, 12f)), st);
            var far = SkirmishImpactFeel.For(E(SkirmishEventKind.GruntWhiffed, Vector3.zero, new Vector3(0f, 0f, 120f)), st);
            Assert.Greater(near.thud, far.thud);
            Assert.Greater(far.thud, 0f);
            Assert.AreEqual(1f, near.thud, 1e-4f);
        }

        [Test]
        public void 여러_사건이_겹치면_가장_센_것_하나만_남는다()
        {
            var st = new SkirmishState { mech = Vector3.zero, gruntPosition = new Vector3(0f, 0f, 22f) };
            var events = new List<SkirmishEvent>
            {
                E(SkirmishEventKind.GruntBlocked, Vector3.forward, Vector3.zero),
                E(SkirmishEventKind.MechHit, Vector3.forward, Vector3.zero),
                E(SkirmishEventKind.MechLanded, Vector3.zero, Vector3.zero),
            };
            var sum = SkirmishImpactFeel.Sum(events, st, true);
            Assert.AreEqual(1f, sum.shake, 1e-5f);
            Assert.AreEqual(1f, sum.thud, 1e-5f);
            Assert.AreEqual(0.09f, sum.stop, 1e-5f);
            // 사건이 없고 보스의 발만 디뎠을 때: 떨지 않고 내려앉기만 한다.
            var foot = SkirmishImpactFeel.Sum(null, st, true);
            Assert.AreEqual(0f, foot.shake);
            Assert.Greater(foot.thud, 0.3f);
        }

        [Test]
        public void 모든_사건을_넣어도_세기가_0과_1_사이다()
        {
            var st = new SkirmishState { mech = Vector3.zero, gruntPosition = new Vector3(0f, 0f, 22f) };
            foreach (SkirmishEventKind kind in System.Enum.GetValues(typeof(SkirmishEventKind)))
            {
                var j = SkirmishImpactFeel.For(E(kind, Vector3.forward * 20f, Vector3.zero, 1), st);
                Assert.That(j.shake, Is.InRange(0f, 1f), kind.ToString());
                Assert.That(j.thud, Is.InRange(0f, 1f), kind.ToString());
                Assert.That(j.rumble, Is.InRange(0f, 1f), kind.ToString());
                Assert.That(j.stop, Is.InRange(0f, 0.15f), kind.ToString());
            }
        }

        [Test]
        public void 파일의_크기를_재면_큰_파일은_줄이고_작은_파일은_키운다()
        {
            AudioClip Tone(float amplitude)
            {
                var clip = AudioClip.Create("tone", 22050, 1, 44100, false);
                var data = new float[22050];
                for (int i = 0; i < data.Length; i++) data[i] = amplitude * Mathf.Sin(i * 0.05f);
                clip.SetData(data, 0);
                return clip;
            }
            float loud = SkirmishSound.Level(Tone(0.9f)), quiet = SkirmishSound.Level(Tone(0.05f));
            Assert.Less(loud, 1f);
            Assert.Greater(quiet, 1f);
            // 재어 맞춘 뒤의 세기는 같다(0.25).
            Assert.AreEqual(0.25f, 0.9f / Mathf.Sqrt(2f) * loud, 0.02f);
            Assert.AreEqual(1f, SkirmishSound.Level(null));
        }
    }
}
