using System.Collections.Generic;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class FoundryDuelTests
    {
        const float Dt = .02f;

        static FoundryDuel.Timing Sample(string clip)
        {
            switch (clip)
            {
                case "arrival": return new FoundryDuel.Timing { duration = 1.9f };
                case "boost": return new FoundryDuel.Timing { duration = 2.1f };
                case "cross": return Attack(10f, 6.93f, 8.17f, 2.2f, 5f);
                case "ranged": return new FoundryDuel.Timing { duration = 3.5f };
                case "lunge": return Attack(6.73f, 3.67f, 4.9f, 2.3f);
                case "shoulder": return Attack(7.8f, 4.93f, 6.57f, 1.8f, 3.93f);
                case "jump": return Attack(6.6f, 3.7f, 5.26f, 2.833f);
                case "break": return new FoundryDuel.Timing { duration = 7.5f, wall = .94f, clash = 4.84f, snap = 5.97f };
                case "hurt": return new FoundryDuel.Timing { duration = 2.13f };
                case "fall": return new FoundryDuel.Timing { duration = 4f };
                default: throw new System.ArgumentException(clip);
            }
        }

        static FoundryDuel.Timing Attack(float seconds, float open, float recover, params float[] hits) =>
            new FoundryDuel.Timing { duration = seconds, open = open, recover = recover, hits = hits };

        static FoundryDuel Until(string clip)
        {
            var d = new FoundryDuel(Sample);
            for (int i = 0; i < 4000 && d.Clip != clip; i++)
                d.Tick(Dt, Vector2.zero, true, d.CounterOpen);
            Assert.AreEqual(clip, d.Clip);
            return d;
        }

        [TestCase("cross", 0)]
        [TestCase("cross", 1)]
        [TestCase("shoulder", 0)]
        [TestCase("shoulder", 1)]
        public void 연속기_한번이라도_놓치면_다음_시도까지_틈이_없다(string clip, int missed)
        {
            var d = Until(clip);
            int serial = d.Serial, blocked = 0, struck = 0;
            for (int i = 0; i < 800 && d.Serial == serial; i++)
            {
                d.Tick(Dt, Vector2.zero, d.HitIndex != missed, true);
                if (d.Blocked) blocked++;
                if (d.Struck) struck++;
                Assert.IsFalse(d.CounterWindow || d.Countered);
            }
            Assert.AreEqual(1, blocked);
            Assert.AreEqual(1, struck);
            Assert.AreNotEqual(serial, d.Serial);
            for (int i = 0; i < 800 && !d.CounterWindow; i++)
                d.Tick(Dt, Vector2.zero, true, false);
            Assert.IsTrue(d.CounterWindow);
            Assert.IsFalse(d.GuardFailed);
        }

        [Test]
        public void 마지막_방어_직후에는_휘청이고_한번만_반격한다()
        {
            var d = Until("cross");
            d.Tick(5.1f, Vector2.zero, true, false);
            Assert.AreEqual(2, d.HitIndex);
            Assert.IsFalse(d.CounterOpen);
            d.Tick(1.9f, Vector2.zero, true, false);
            Assert.IsTrue(d.CounterOpen);
            d.Tick(1.92f, Vector2.zero, false, false);
            Assert.IsTrue(d.CounterOpen);
            d.Tick(Dt, Vector2.zero, false, true);
            Assert.IsTrue(d.Countered);
            Assert.AreEqual("hurt", d.Clip);
            d.Tick(Dt, Vector2.zero, false, true);
            Assert.IsFalse(d.Countered);
            Assert.AreEqual(70f, d.Health);
        }

        [Test]
        public void 전부_막고_한발_따라가면_주먹이_닿는다()
        {
            var d = Until("shoulder");
            d.Tick(5f, Vector2.zero, true, false);
            Assert.IsTrue(d.CounterWindow && d.ApproachNeeded);
            d.Tick(Dt, Vector2.zero, false, true);
            Assert.IsFalse(d.Countered);
            d.Tick(.5f, -d.Facing * 2.6f, false, true);
            Assert.IsTrue(d.Countered);
            Assert.AreEqual(20f, d.Health);
        }

        [TestCase(false, 0f)]
        [TestCase(true, 0f)]
        [TestCase(false, 2.7f)]
        public void 포격은_미리_겨눈_곳으로_날아가고_다음_근접_방어와_별개다(bool shield, float side)
        {
            var d = Until("ranged");
            d.Tick(1.54f, Vector2.zero, false, false);
            var p = Vector2.right * side;
            d.Tick(.1f, p, shield, false);
            Assert.IsTrue(d.Flying);
            Assert.AreEqual(Vector2.zero, d.Aim);
            d.Tick(.91f, p, shield, false);
            Assert.IsFalse(d.Flying || d.CounterWindow || d.GuardFailed);
            Assert.AreEqual(side > 0f, d.Whiffed);
            Assert.AreEqual(shield, d.Blocked);
            Assert.AreEqual(!shield && side == 0f, d.Struck);
            for (int i = 0; i < 500 && !d.CounterOpen; i++)
                d.Tick(Dt, p, true, false);
            Assert.AreEqual("lunge", d.Clip);
            Assert.IsTrue(d.CounterOpen);
        }

        [Test]
        public void 돌진_시작_후_목표를_바꾸지_않고_헛치면_반격_기회가_없다()
        {
            var d = Until("lunge");
            d.Tick(1.5f, Vector2.zero, false, false);
            Vector2 heading = d.Facing;
            d.Tick(1f, new Vector2(-11f, -3f), true, false);
            Assert.AreEqual(heading, d.Facing);
            Assert.IsTrue(d.Whiffed && d.GuardFailed);
            d.Tick(2f, Vector2.zero, true, true);
            Assert.IsFalse(d.CounterWindow || d.Countered);
        }

        [TestCase(0f, 0f, false)]
        [TestCase(0f, 0f, true)]
        [TestCase(-11f, -3f, true)]
        [TestCase(11f, 12f, true)]
        public void 시작부터_쓰러짐까지_이동과_막전환을_확인한다(float x, float y, bool follow)
        {
            var d = new FoundryDuel(Sample);
            var player = new Vector2(x, y);
            var order = new List<string>();
            int counters = 0, serial = -1;
            float wallGap = 100f, largestBoost = 0f;
            for (int i = 0; i < 5000 && !d.Finished; i++)
            {
                if (d.Serial != serial)
                {
                    serial = d.Serial;
                    order.Add(d.Clip);
                }
                if (d.ApproachNeeded && follow) player -= d.Facing * (Dt * 4f);
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                Vector2 before = d.Boss;
                d.Tick(Dt, player, true, d.CounterOpen);
                Assert.Less((d.Boss - before).magnitude, 1.9f);
                Assert.GreaterOrEqual((d.Boss - player).magnitude, 18.49f);
                if (d.Countered) counters++;
                if (d.Clip == "boost") largestBoost = Mathf.Max(largestBoost, d.WalkDistance);
                if (d.Clip != "break") continue;
                wallGap = Mathf.Min(wallGap, (d.Boss - FoundryDuel.WallPoint).magnitude);
                Assert.IsTrue(d.Forced);
                Assert.AreEqual(40f, d.Health);
                Assert.AreEqual(d.Time < Sample("break").snap ? 1 : 2, d.Act);
            }
            Assert.IsTrue(d.Finished, string.Join(" ", order));
            Assert.AreEqual(4, counters);
            Assert.AreEqual(0f, d.Health);
            Assert.AreEqual("fall", d.Clip);
            Assert.That(wallGap, Is.EqualTo(5f).Within(.01f));
            Assert.Greater(largestBoost, 10f);
            Assert.AreEqual(1, order.FindAll(k => k == "break").Count);
            Assert.AreEqual(1, order.FindAll(k => k == "ranged").Count);
            Assert.AreEqual(2, order.FindAll(k => k == "boost").Count);
            if (!follow) Assert.AreEqual(2, order.FindAll(k => k == "shoulder").Count);
        }
    }
}
