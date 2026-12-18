using System.Collections.Generic;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class FoundryDuelTests
    {
        const float Dt = .02f;

        [Test]
        public void VR_첫_공방은_빨라져도_반격_입력은_기존_시간을_보장한다()
        {
            float Open(bool vr)
            {
                var d = new FoundryDuel(Sample, true);
                d.StartFromIntro(Vector2.up * 32);
                if (vr) d.SetVRPose(FinishPose.Tracking);
                int count = 0;
                while (!d.CounterOpen && count < 2000) { d.Tick(.01f,Vector2.zero,true,false); count++; }
                Assert.IsTrue(d.CounterOpen);
                int frames = 0;
                while (d.CounterOpen && frames < 500) { d.Tick(.01f,Vector2.zero,true,false); frames++; }
                Assert.AreEqual(2.1f, frames * .01f,.02f);
                return count * .01f;
            }
            float old = Open(false), current = Open(true);
            TestContext.WriteLine($"First window {old:F2} -> {current:F2}");
            Assert.Less(current, old * .8f);
        }

        [Test]
        public void VR_빗맞은_검은_체력을_깎지_않고_새_반격만_묵직하게_한번_맞는다()
        {
            var d = new FoundryDuel(Sample, true);
            d.StartFromIntro(Vector2.up * 32);
            var audio = new FoundrySoundFrame();
            void Strike(bool hit)
            {
                d.SetVRPose(FinishPose.Tracking);
                d.Tick(.01f,Vector2.zero,true,hit);
                audio.Read(d,Sample(d.Take),Vector3.zero,Vector3.forward*32,false);
            }
            Strike(true);
            Assert.IsTrue(d.Glanced);
            Assert.IsTrue(audio.Events.Exists(e=>e.Kind==SkirmishEventKind.PunchBounced));
            Strike(true);
            Assert.IsFalse(d.Glanced);
            Strike(false);
            Strike(true);
            Assert.IsTrue(d.Glanced);
            for (int i=0;i<1800 && !d.CounterOpen;i++) Strike(true);
            Assert.IsTrue(d.CounterOpen);
            Assert.AreEqual(100f,d.Health);
            Strike(false);
            Strike(true);
            Assert.IsTrue(d.SwordCounter);
            Assert.IsFalse(d.Glanced);
            Assert.Less(d.Health,100f);
            Assert.IsTrue(audio.Events.Exists(e=>e.Kind==SkirmishEventKind.PunchHit));
            Assert.IsFalse(audio.Events.Exists(e=>e.Kind==SkirmishEventKind.PunchBounced));
            // 2026-12-17 선우: 맞는 순간을 길게. 보스가 0.2초 서고, 0.62초에 걸쳐 느리게 제 빠르기로 돌아온다.
            for(int i=0;i<15;i++) Strike(i<5);
            Assert.Zero(d.Time,"맞는 순간 보스가 선다");
            Assert.IsFalse(d.SwordCounter);
            for(int i=0;i<10;i++) Strike(false);
            Assert.Greater(d.Time,0);
            Assert.Less(d.Time,.03f,"멈춘 직후에는 보스만 아주 느리게 움직여야 한다");
            for(int i=0;i<70;i++) Strike(false);
            float last=d.Time;
            Strike(false);
            Assert.AreEqual(.0185f,d.Time-last,.0001f,"반동 뒤에는 기존 1막 피격 재생 속도인 1.85배로 복귀한다");
        }

        [TestCase(30)]
        [TestCase(90)]
        public void VR_제자리_첫_방어_후_대시_없이_주먹_반격이_열린다(int hz)
        {
            var d = new FoundryDuel(Sample,true);
            d.StartFromIntro(Vector2.up*32);
            for(int i=0;i<hz*240;i++)
            {
                d.SetVRPose(FinishPose.Tracking);
                d.Tick(1f/hz,Vector2.zero,true,d.Act==1 && d.CounterOpen);
                if(d.Act==2 && d.CounterWindow)
                {
                    Assert.True(d.CounterOpen,$"첫 반격 거리 {d.Boss.magnitude}");
                    d.SetVRPose(FinishPose.Tracking);
                    d.Tick(1f/hz,Vector2.zero,false,true);
                    Assert.AreEqual(1,d.PunchCount);
                    return;
                }
            }
            Assert.Fail("2막 반격 구간에 도달하지 못했다");
        }

        internal static FoundryDuel.Timing Sample(string clip)
        {
            switch (clip)
            {
                case "wake": return new FoundryDuel.Timing { duration = 5.5f };
                case "ready": return new FoundryDuel.Timing { duration = 2.2f };
                case "clash": return new FoundryDuel.Timing { duration = 16f, wall = 1.5f, clash = 8f, snap = 12.2f };
                case "collapse": return new FoundryDuel.Timing { duration = 14.5f };
                case "arrival": return new FoundryDuel.Timing { duration = 1.9f };
                case "boost": return new FoundryDuel.Timing { duration = 2.1f };
                case "cross": return Attack(10f, 6.93f, 8.17f, 2.2f, 5f);
                case "ranged": return new FoundryDuel.Timing { duration = 3.5f };
                case "lunge": return Attack(6.73f, 3.67f, 4.9f, 2.3f);
                case "shoulder": return Attack(7.8f, 4.93f, 6.57f, 1.8f, 3.93f);
                case "jump": return Attack(6.6f, 3.7f, 5.26f, 2.833f);
                case "break": return new FoundryDuel.Timing { duration = 7.5f, wall = .94f, clash = 4.84f, snap = 5.97f };
                case "hurt": return new FoundryDuel.Timing { duration = 2.13f };
                case "fall": return new FoundryDuel.Timing { duration = 160f / 30f };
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

        [TestCase("cross")]
        [TestCase("shoulder")]
        public void 첫_타격만_막으면_제자리에서_끝타까지_이어지고_반격은_열리지_않는다(string clip)
        {
            var d = Until(clip);
            Vector2 start = d.Boss;
            float health = d.Health;
            d.Tick(d.NextHit + .01f, Vector2.zero, true, true);
            Assert.IsTrue(d.Blocked);
            Assert.AreEqual(1, d.HitIndex);
            Assert.IsFalse(d.GuardFailed || d.CounterWindow || d.Countered);
            Assert.Greater(d.NextHit, 1f);
            d.Tick(d.NextHit + .01f, Vector2.zero, false, true);
            Assert.IsTrue(d.Struck && d.GuardFailed);
            Assert.AreEqual(2, d.HitIndex);
            d.Tick(Sample(clip).recover - d.Time + .1f, Vector2.zero, true, true);
            Assert.AreEqual(clip, d.Clip);
            Assert.AreEqual(start, d.Boss);
            Assert.AreEqual(health, d.Health);
            Assert.IsTrue(d.GuardFailed);
            Assert.IsFalse(d.CounterWindow || d.Countered);
        }

        [Test]
        public void 조종석_전투에는_거리를_두고_칼이_맞물린_동안은_두_차례_밀고_들어온다()
        {
            var d = new FoundryDuel(Sample, true);
            float GapAt(float at)
            {
                d.Tick(at-d.Time,Vector2.zero,false,false);
                return d.Boss.magnitude;
            }
            for(int i=0;i<5000 && d.Clip!="break";i++)
            {
                d.Tick(Dt,Vector2.zero,true,d.CounterOpen);
                if(d.Blocked && d.Clip!="ranged")
                    Assert.That(d.Boss.magnitude,Is.EqualTo(31.5f).Within(.1f));
            }
            Assert.AreEqual("clash",d.Take);
            var beats=Sample(d.Take);
            float start=GapAt(beats.clash);
            float first=GapAt(Mathf.Lerp(beats.clash,beats.snap,.24f));
            float resisted=GapAt(Mathf.Lerp(beats.clash,beats.snap,.52f));
            float snap=GapAt(beats.snap+.01f);
            Assert.That(start,Is.EqualTo(42).Within(.1f));
            Assert.Less(first,start-3f);
            Assert.Greater(resisted,first+1f);
            Assert.Less(snap,first-1f);
            Assert.AreEqual(2,d.Act);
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
            Assert.AreEqual(3, order.FindAll(k => k == "boost").Count);
            if (!follow) Assert.AreEqual(2, order.FindAll(k => k == "shoulder").Count);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 첫_진입은_앞으로_한번에_걷고_공격_직전에_멈춘다(bool extended)
        {
            var d = new FoundryDuel(Sample, extended);
            var clips = new List<string>();
            float peak = 0f, distance = 0f, progress = 0f;
            int serial = -1;
            for (int i = 0; i < 600 && d.Clip != "cross"; i++)
            {
                if (serial != d.Serial)
                {
                    serial = d.Serial;
                    clips.Add(d.Clip);
                }
                if (d.Clip == "walk")
                {
                    Assert.Greater(Vector2.Dot(d.WalkDirection, d.Facing), .95f);
                    Assert.GreaterOrEqual(d.WalkProgress, progress);
                    Assert.GreaterOrEqual(d.WalkDistance, distance);
                    progress = d.WalkProgress;
                    distance = d.WalkDistance;
                    peak = Mathf.Max(peak, d.WalkSpeed);
                    if (d.WalkRemaining <= Dt) Assert.Less(d.WalkSpeed, 1f);
                }
                d.Tick(Dt, Vector2.zero, false, false);
            }
            CollectionAssert.AreEqual(extended ? new[] { "arrival", "boost", "walk" } : new[] { "arrival", "walk" }, clips);
            Assert.AreEqual("cross", d.Clip);
            Assert.That(peak, Is.InRange(8.7f, 9.51f));
            Assert.That(distance, Is.EqualTo(extended ? 12f : 14f).Within(.2f));
            Assert.Greater(progress, .99f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 추진과_도약은_방향별_높이에_도달하고_접지_시점에_끝난다(bool extended)
        {
            // Foundry.bytes의 도약은 60 Hz 기준 170번째 간격에서 첫 타가 닿는다.
            const float jumpHit = 170f / 60f;
            var d = new FoundryDuel(clip => clip == "jump"
                ? Attack(6.6f, 3.7f, 316f / 60f, jumpHit)
                : Sample(clip), extended);
            int forward = 0, retreats = 0, jumps = 0;
            float groundLift = 0f;

            float HeightAt(float time)
            {
                d.Tick(time - d.Time, Vector2.zero, true, false);
                return d.FlightHeight;
            }

            for (int i = 0; i < 2000 && !d.Finished; i++)
            {
                bool jump = d.Clip == "jump";
                if ((jump || d.Clip == "boost") && d.Time < .2f)
                {
                    float launch = jump ? 1.5f : .36f;
                    float land = jump ? jumpHit : 1.74f;
                    bool closing = d.Intro || (d.Act == 2 && d.Round == 1);
                    float peak = jump ? 12f : closing ? 10.5f : 6.3f;
                    if (jump) jumps++;
                    else if (closing) forward++;
                    else retreats++;

                    Assert.That(HeightAt(launch), Is.EqualTo(0f).Within(.001f));
                    Assert.Greater(HeightAt(launch + .04f), 0f);
                    Assert.That(HeightAt((launch + land) * .5f), Is.EqualTo(peak).Within(.01f));
                    Assert.Greater(HeightAt(land - .04f), 0f);
                    Assert.That(HeightAt(land + .001f), Is.EqualTo(0f).Within(.001f));
                    if (jump) Assert.IsTrue(d.Blocked);
                }
                else if (!jump && d.Clip != "boost")
                    groundLift = Mathf.Max(groundLift, Mathf.Abs(d.FlightHeight));
                d.Tick(.1f, Vector2.zero, true, d.CounterOpen);
            }
            Assert.IsTrue(d.Finished);
            Assert.AreEqual(0f, groundLift);
            Assert.AreEqual(extended ? 2 : 1, forward);
            Assert.AreEqual(extended ? 4 : 2, retreats);
            Assert.AreEqual(extended ? 2 : 1, jumps);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 마지막_도약을_막지_못하면_반격을_누르고_있어도_마무리가_시작되지_않는다(bool evade)
        {
            var d = Until("jump");
            d.Tick(1.6f - d.Time, Vector2.zero, false, true);
            Vector2 player = evade ? new Vector2(11f, -3f) : Vector2.zero;
            d.Tick(d.NextHit + Dt, player, evade, true);
            Assert.IsTrue(evade ? d.Whiffed : d.Struck);
            Assert.IsTrue(d.GuardFailed);
            d.Tick(Sample("jump").recover - d.Time + Dt, player, true, true);
            Assert.AreEqual("jump", d.Clip);
            Assert.IsFalse(d.Finishing || d.Forced || d.Countered || d.CounterWindow);
            Assert.AreEqual(-1f, d.FinishTime);
            Assert.AreEqual(20f, d.Health);
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void 마지막_양손_펀치는_모은_뒤_한번만_맞고_잠시_멈췄다가_쓰러진다(bool extended, bool hold)
        {
            var d = new FoundryDuel(Sample, extended);
            float remaining = extended ? 10f : 20f;
            for (int i = 0; i < 10000 && !(d.Health == remaining && d.CounterOpen); i++)
                d.Tick(Dt, Vector2.zero, true, d.CounterOpen);
            Assert.AreEqual("jump", d.Clip);
            Assert.IsTrue(d.CounterOpen);
            Assert.AreEqual(-1f, d.FinishTime);
            float pose = d.Time;
            d.Tick(Dt, Vector2.zero, false, true);
            Assert.IsTrue(d.Finishing && d.Forced);
            Assert.IsFalse(d.Countered || d.CounterOpen || d.CounterWindow);
            Assert.AreEqual(remaining, d.Health);

            d.Tick(FoundryDuel.FinishCharge - d.FinishTime, Vector2.zero, false, hold);
            Assert.That(d.FinishTime, Is.EqualTo(1.7f).Within(.001f));
            d.Tick(FoundryDuel.FinishImpact - d.FinishTime - .01f, Vector2.zero, false, hold);
            Assert.That(d.FinishTime, Is.EqualTo(1.99f).Within(.001f));
            Assert.IsTrue(d.Finishing && d.Forced);
            Assert.IsFalse(d.Countered || d.CounterWindow);
            Assert.AreEqual(remaining, d.Health);
            Assert.AreEqual("jump", d.Clip);
            Assert.AreEqual(pose, d.Time);

            d.Tick(.02f, Vector2.zero, false, hold);
            Assert.IsTrue(d.Countered && d.Forced && !d.Finishing);
            Assert.AreEqual(0f, d.Health);
            Assert.AreEqual("fall", d.Clip);
            d.Tick(FoundryDuel.FinishStop - .02f, Vector2.zero, false, hold);
            Assert.AreEqual(0f, d.Time);
            Assert.IsFalse(d.Countered);
            d.Tick(.04f, Vector2.zero, false, hold);
            Assert.That(d.Time, Is.InRange(.01f, .05f));
            Assert.That(FoundryDuel.FinishStop, Is.EqualTo(.55f).Within(.001f));
            Assert.That(d.FinishTime, Is.EqualTo(2.58f).Within(.02f));
            Assert.IsFalse(d.Countered);
            d.Tick(Sample(d.Take).duration, Vector2.zero, false, hold);
            Assert.IsTrue(d.Finished);
            Assert.IsFalse(d.Countered);
            Assert.AreEqual(0f, d.Health);
        }

        static void VRFrame(FoundryDuel d, FinishPose pose, float dt, bool counter = false)
        {
            d.SetVRPose(pose);
            d.Tick(dt, Vector2.zero, false, counter);
        }

        static FoundryDuel VRLastGuard(bool extended)
        {
            var d = new FoundryDuel(Sample, extended);
            float remaining = extended ? 10f : 20f;
            for (int i = 0; i < 10000 && !d.Finishing; i++)
            {
                d.SetVRPose(FinishPose.Tracking);
                d.Tick(Dt, Vector2.zero, true, d.Health > remaining && d.CounterOpen);
            }
            Assert.IsTrue(d.Finishing && d.Forced);
            Assert.IsFalse(d.Countered || d.VRArmed);
            Assert.AreEqual("jump", d.Clip);
            Assert.AreEqual(remaining, d.Health);
            return d;
        }

        [TestCase(true, 0f)]
        [TestCase(true, -3f)]
        [TestCase(false, 0f)]
        public void VR_도입_영상의_보스가_제자리에서_기동해_첫_공격부터_양손_피니시까지_이어진다(bool extended, float x)
        {
            var d = new FoundryDuel(Sample, extended);
            var at = new Vector2(x, SkirmishSettings.IntroBossDistance);
            d.StartFromIntro(at);
            Assert.AreEqual(extended ? "wake" : "arrival", d.Take);
            Assert.AreEqual(-at.normalized, d.Facing);
            int serial = d.Serial;
            for (int i = 0; i < 300 && d.Clip == "arrival"; i++)
            {
                Assert.AreEqual(at, d.Boss);
                VRFrame(d, FinishPose.Tracking, Dt);
            }
            Assert.AreEqual("cross", d.Clip);
            Assert.AreEqual(serial + 1, d.Serial);
            Assert.AreEqual(at, d.Boss);
            Assert.IsFalse(d.Intro);

            int counters = 0, finishes = 0;
            bool bind = false;
            var player = Vector2.zero;
            for (int i = 0; i < 10000 && !d.Finished; i++)
            {
                if (d.ApproachNeeded) player -= d.Facing * (Dt * 4f);
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                d.SetVRPose(d.VRArmed ? FinishPose.Extended :
                    d.Finishing ? FinishPose.Ready : FinishPose.Tracking);
                d.Tick(Dt, player, true, d.CounterOpen);
                if (d.Clip == "break" && d.Health == 40f) bind = true;
                if (!d.Countered) continue;
                counters++;
                if (d.Clip == "fall") finishes++;
            }
            Assert.IsTrue(bind && d.Finished);
            Assert.AreEqual(2, d.Act);
            Assert.AreEqual(extended ? 8 : 4, counters);
            Assert.AreEqual(1, finishes);
            Assert.AreEqual(0f, d.Health);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VR_양손을_당겨_충전하고_동시에_뻗는_순간에만_쓰러진다(bool extended)
        {
            var d = VRLastGuard(extended);
            float pose = d.Time;
            VRFrame(d, FinishPose.Tracking, 6f, true);
            VRFrame(d, FinishPose.Extended, 2f, true);
            Assert.AreEqual(0f, d.FinishTime);
            Assert.AreEqual(pose, d.Time);
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds - Dt);
            Assert.IsFalse(d.VRArmed);
            VRFrame(d, FinishPose.Ready, Dt);
            VRFrame(d, FinishPose.Ready, 5f);
            Assert.IsTrue(d.VRArmed);
            Assert.AreEqual(DualStrike.ChargeSeconds, d.FinishTime);
            Assert.AreEqual(extended ? 10f : 20f, d.Health);
            VRFrame(d, FinishPose.Extended, Dt);
            Assert.IsTrue(d.Countered && !d.VRArmed);
            Assert.AreEqual("fall", d.Clip);
            Assert.AreEqual(FoundryDuel.FinishImpact, d.FinishTime);
            Assert.AreEqual(0f, d.Health);
            VRFrame(d, FinishPose.Extended, FoundryDuel.FinishStop - Dt, true);
            Assert.AreEqual(0f, d.Time);
            Assert.IsFalse(d.Countered);
            VRFrame(d, FinishPose.Lost, Dt * 2f);
            Assert.That(d.Time, Is.EqualTo(Dt).Within(.001f));
            VRFrame(d, FinishPose.Extended, Sample(d.Take).duration, true);
            Assert.IsTrue(d.Finished);
            Assert.IsFalse(d.Countered);
        }

        [Test]
        public void VR_검이_깨지고_같은_자리에서_주먹_공방으로_이어진다()
        {
            var d = new FoundryDuel(Sample,true);
            d.StartFromIntro(Vector2.up*32);
            Vector2 player = Vector2.zero;
            float after = 0;
            bool broken = false;
            for (int i=0;i<9000;i++)
            {
                if (d.ApproachNeeded) player -= d.Facing * (.01f * 4);
                player = FoundryDuel.ClampPlayer(player,d.Boss);
                Vector2 before = d.Boss;
                d.SetVRPose(FinishPose.Tracking);
                d.Tick(.01f,player,true,d.CounterOpen);
                if (d.Act != 2) continue;
                broken = true;
                after += .01f;
                Assert.Less(Vector2.Distance(before,d.Boss),.85f);
                if (after < FoundryFracture.HiltLife) Assert.AreEqual("break",d.Clip);
                if (d.Clip == "shoulder") break;
            }
            Assert.True(broken);
            Assert.AreEqual("shoulder",d.Clip);
            Assert.Less(after,3.2f);
        }

        [TestCase(30, 2, true)]
        [TestCase(60, 3, true)]
        [TestCase(90, 3, true)]
        [TestCase(90, 3, false)]
        public void VR_새_동작마다_세_번까지_타격하고_마지막_양손_마무리는_유지한다(int hz, int hits, bool extended)
        {
            var d = new FoundryDuel(Sample, extended);
            var sound = new FoundrySoundFrame();
            var player = Vector2.zero;
            int swords = 0, fists = 0, heavy = 0, finish = 0, windows = 0;
            for (int i = 0; i < 300 * hz && !d.Finished; i++)
            {
                if (d.ApproachNeeded) player -= d.Facing * (4f / hz);
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                d.SetVRPose(d.VRArmed ? FinishPose.Extended :
                    d.Finishing ? FinishPose.Ready : FinishPose.Tracking);
                // Try one extra hit after the third, even if the HUD has closed.
                bool extra = d.PunchCount > 0 && d.PunchAge > .4f && (hits == 3 || d.PunchCount < hits);
                d.Tick(1f / hz, player, true, d.CounterOpen || extra);
                sound.Read(d, d.Clip == "break" ? Sample(d.Take) : default, Vector3.zero, Vector3.forward, false);
                if (d.Act == 1 || d.Forced) Assert.IsFalse(d.ComboOpen);
                if (!d.Countered) continue;
                if (d.Clip == "fall") { finish++; continue; }
                Assert.IsTrue(sound.Events.Exists(e => e.Kind == SkirmishEventKind.PunchHit));
                if (d.Act == 1) { swords++; continue; }
                if (d.PunchCount == 1) windows++;
                Assert.AreEqual(fists % hits + 1, d.PunchCount);
                Assert.AreEqual(d.PunchCount, sound.State.fistChain);
                if (sound.State.heavyHit) heavy++;
                fists++;
                Assert.AreEqual(40f - windows * (extended ? 10 : 20) - (fists - windows), d.Health);
            }
            Assert.IsTrue(d.Finished);
            Assert.AreEqual(extended ? 4 : 2, swords);
            Assert.AreEqual(extended ? 3 : 1, windows);
            Assert.AreEqual(hits * windows, fists);
            Assert.AreEqual(hits == 3 ? windows : 0, heavy);
            Assert.AreEqual(1, finish);
            Assert.AreEqual(0f, d.Health);
        }

        [Test]
        public void VR_제자리에서_크레인까지_걸음없이_추진하고_원래_순서로_복귀한다()
        {
            var d=new FoundryDuel(Sample,true);
            d.StartFromIntro(Vector2.up*31.5f);
            int serial=-1,salvos=0,swings=0;
            float lift=0,release=0;
            for(int i=0;i<8000 && d.Act==1;i++)
            {
                d.SetVRPose(FinishPose.Tracking);
                d.Tick(Dt,Vector2.zero,true,d.CounterOpen);
                if(serial!=d.Serial && d.Clip=="ranged")salvos++;
                serial=d.Serial;
                if(d.SwordCounter)swings++;
                if(d.Round>=3)Assert.AreNotEqual("walk",d.Clip);
                if(d.Clip=="boost" && d.Health==70)lift=Mathf.Max(lift,d.FlightHeight);
                if(d.Clip=="break" && d.Time<8f)release=Mathf.Max(release,d.FlightHeight);
            }
            Assert.AreEqual(2,d.Act);
            Assert.AreEqual(1,salvos);
            Assert.AreEqual(4,swings);
            Assert.That(lift,Is.InRange(.3f,1.81f));
            Assert.Greater(release,1f);
        }

        [Test]
        public void VR_주먹은_너무_이른_추가타를_거르고_200ms_간격으로_세번까지_받는다()
        {
            var d = new FoundryDuel(Sample, true);
            var player = Vector2.zero;
            d.SetVRPose(FinishPose.Tracking);
            for (int i = 0; i < 10000 && d.PunchCount == 0; i++)
            {
                if (d.ApproachNeeded) player -= d.Facing * (Dt * 4f);
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                d.Tick(Dt, player, true, d.CounterOpen);
            }
            Assert.AreEqual(1, d.PunchCount);
            for (int i = 0; i < 3; i++)
            {
                d.Tick(.10f, player, false, false);
                d.Tick(.01f, player, false, true);
                Assert.IsFalse(d.Countered);
                d.Tick(.08f, player, false, false);
                d.Tick(.01f, player, false, true);
                Assert.AreEqual(i < 2, d.Countered);
            }
            Assert.AreEqual(3, d.PunchCount);
            Assert.AreEqual(28f, d.Health);
            // 마지막 입력 후 0.21초까지 정지하고 이후에도 반동이 느리게 풀린다.
            float heldAt = d.Time;
            d.Tick(.02f, player, false, false);
            Assert.AreEqual(heldAt, d.Time);
            for (int k = 0; k < 15; k++) d.Tick(.02f, player, false, false);
            Assert.That(d.Time - heldAt, Is.InRange(.001f, .055f));
            for (int k = 0; k < 40; k++) d.Tick(.02f, player, false, false);
            Assert.That(d.Time - heldAt, Is.InRange(.012f, .065f));
            for (int k = 0; k < 42; k++) d.Tick(.02f, player, false, false);
            Assert.Greater(d.Time - heldAt, .16f);
        }

        [Test]
        public void VR_한_동작을_유지하거나_너무_이르거나_늦은_추가_입력은_연타가_아니다()
        {
            var d = new FoundryDuel(Sample, true);
            var player = Vector2.zero;
            d.SetVRPose(FinishPose.Tracking);
            for (int i = 0; i < 10000 && d.PunchCount == 0; i++)
            {
                if (d.ApproachNeeded) player -= d.Facing * (Dt * 4f);
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                d.Tick(Dt, player, true, d.CounterOpen);
            }
            Assert.AreEqual(1, d.PunchCount);
            d.Tick(Dt, player, false, false);
            for (int i = 0; i < 60; i++)
            {
                d.Tick(Dt, player, false, true);
                Assert.IsFalse(d.Countered);
            }
            // 맞는 순간 상대가 서고 느려지는 만큼(약 0.2초) 연타를 받는 틈도 실제 시간으로는 길어진다.
            d.Tick(.75f, player, false, false);
            Assert.IsFalse(d.ComboOpen);
            d.Tick(Dt, player, false, true);
            Assert.IsFalse(d.Countered);
            Assert.AreEqual(1, d.PunchCount);
            Assert.AreEqual(30f, d.Health);
        }

        [TestCase(30)]
        [TestCase(90)]
        public void VR_전체판_소리는_모든_방어와_반격에_맞고_막전환과_엔딩은_한번만_난다(int hz)
        {
            var duel = new FoundryDuel(Sample, true);
            duel.StartFromIntro(Vector2.up * SkirmishSettings.IntroBossDistance);
            var audio = new FoundrySoundFrame();
            var counts = new Dictionary<SkirmishEventKind, int>();
            int Heard(SkirmishEventKind kind) => counts.TryGetValue(kind, out int n) ? n : 0;
            int blocks = 0, sword = 0, fist = 0;
            var player = Vector2.zero;
            for (int i = 0; i < 300 * hz && !duel.Finished; i++)
            {
                if (duel.ApproachNeeded) player -= duel.Facing * (4f / hz);
                player = FoundryDuel.ClampPlayer(player, duel.Boss);
                duel.SetVRPose(duel.VRArmed ? FinishPose.Extended :
                    duel.Finishing ? FinishPose.Ready : FinishPose.Tracking);
                duel.Tick(1f / hz, player, true, duel.CounterOpen);
                if (duel.Blocked) blocks++;
                audio.Read(duel, duel.Clip == "break" ? Sample(duel.Take) : default, Vector3.zero, Vector3.forward * 32, false);
                Assert.AreEqual(SceneStage.Fight, audio.State.stage);
                Assert.AreEqual(duel.Act - 1, audio.State.act);
                foreach (var cue in audio.Events)
                {
                    counts[cue.Kind] = Heard(cue.Kind) + 1;
                    if (cue.Kind != SkirmishEventKind.PunchHit) continue;
                    if (audio.State.swordBroken) fist++; else sword++;
                }
            }
            Assert.True(duel.Finished);
            Assert.Greater(blocks, 0);
            Assert.AreEqual(blocks, Heard(SkirmishEventKind.GruntBlocked) + Heard(SkirmishEventKind.ShellBlocked));
            Assert.AreEqual(4, sword);
            Assert.AreEqual(3, fist);
            Assert.AreEqual(2, Heard(SkirmishEventKind.BossCannonFired));
            foreach (var cue in new[]{SkirmishEventKind.SwordBroken, SkirmishEventKind.ActChanged, SkirmishEventKind.DualChargeReady,
                SkirmishEventKind.FinaleBlow, SkirmishEventKind.GruntDown})
                Assert.AreEqual(1, Heard(cue), cue.ToString());
            Assert.AreEqual(SkirmishPhase.Cleared, audio.State.phase);
            audio.Read(duel, default, Vector3.zero, Vector3.zero, false);
            Assert.IsEmpty(audio.Events);
        }

        [TestCase(FinishPose.Lost)]
        [TestCase(FinishPose.Tracking)]
        [TestCase(FinishPose.Held)]
        public void VR_추적이나_트리거가_풀리면_다시_충전한다(FinishPose lost)
        {
            var d = VRLastGuard(false);
            VRFrame(d, FinishPose.Ready, 1f);
            d.Tick(Dt, Vector2.zero, true, true); // 새 추적 표본이 없으면 이전 자세를 반복 사용하지 않는다.
            Assert.AreEqual(0f, d.FinishTime);
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds);
            Assert.IsTrue(d.VRArmed);
            d.SetVRPose(lost);
            if (lost == FinishPose.Lost) Assert.IsFalse(d.VRArmed);
            d.Tick(Dt, Vector2.zero, true, true);
            VRFrame(d, FinishPose.Extended, Dt, true);
            Assert.AreEqual(0f, d.FinishTime);
            Assert.IsTrue(d.Finishing && !d.VRArmed);
            Assert.AreEqual(20f, d.Health);
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds);
            VRFrame(d, FinishPose.Extended, Dt);
            Assert.IsTrue(d.Countered);
        }

        [TestCase(FinishPose.LeftOut)]
        [TestCase(FinishPose.RightOut)]
        public void VR_한쪽_주먹이_먼저_나가면_양손_시간차를_확인한다(FinishPose first)
        {
            var d = VRLastGuard(false);
            var one = FinishPose.Tracking | FinishPose.Held | first;
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds);
            VRFrame(d, one, Dt);
            VRFrame(d, FinishPose.Extended, DualStrike.PairSeconds + Dt);
            Assert.IsFalse(d.Countered || d.VRArmed);
            Assert.AreEqual(20f, d.Health);
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds);
            VRFrame(d, one, Dt);
            VRFrame(d, FinishPose.Extended, DualStrike.PairSeconds);
            Assert.IsTrue(d.Countered);
        }

        [Test]
        public void VR_마지막_도약을_놓치면_양손을_모아도_충전할_수_없다()
        {
            var d = Until("jump");
            VRFrame(d, FinishPose.Ready, d.NextHit + Dt, true);
            Assert.IsTrue(d.Struck && d.GuardFailed);
            VRFrame(d, FinishPose.Ready, DualStrike.ChargeSeconds);
            VRFrame(d, FinishPose.Extended, Dt, true);
            Assert.IsFalse(d.Finishing || d.VRArmed || d.Countered);
            Assert.AreEqual(20f, d.Health);
        }

        [TestCase(15)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void 긴_시연은_네번씩_반격하고_두_차례_원거리_대응을_보여준다(int hz)
        {
            float dt = 1f / hz;
            var d = new FoundryDuel(Sample, extended: true);
            Assert.IsTrue(d.Extended && d.Intro);
            Assert.AreEqual("wake", d.Take);
            var player = Vector2.zero;
            var velocity = Vector2.zero;
            int frame = 0, openFrames = 0, counters = 0, shots = 0, serial = -1;
            float intro = 0f, clash = 0f, second = 0f, collapse = 0f;
            float closest = float.PositiveInfinity;
            float walkPeak = 0f, longestWalk = 0f, alignment = 1f;
            var attacks = new List<string>();
            while (frame < hz * 220 && !d.Finished)
            {
                if (d.Serial != serial)
                {
                    serial = d.Serial;
                    float now = frame * dt;
                    if (!d.Intro && intro == 0f) intro = now;
                    if (d.Take == "clash") clash = now;
                    if (d.Act == 2 && !d.Forced && second == 0f) second = now;
                    if (d.Take == "collapse") collapse = now;
                    if (!float.IsInfinity(d.NextHit) && d.Clip != "ranged") attacks.Add(d.Clip);
                }

                bool ranged = d.Clip == "ranged";
                bool dodge = ranged && d.Act == 1;
                Vector2 forward = (d.Boss - player).normalized;
                var direction = Vector2.zero;
                if (dodge && d.Time > FoundryDuel.AimLock && d.Time < 2.43f)
                    direction = new Vector2(-forward.y, forward.x);
                if (d.ApproachNeeded) direction = forward;
                velocity = d.Forced ? Vector2.zero : Vector2.MoveTowards(velocity, direction * 6.3f, dt * 30f);
                if (!d.Forced) player = FoundryDuel.ClampPlayer(player + velocity * dt, d.Boss);
                openFrames = d.CounterWindow ? openFrames + 1 : 0;
                bool counter = d.CounterOpen && openFrames * dt > .64f;
                Vector2 before = d.Boss;
                d.Tick(dt, player, !dodge && d.NextHit < .46f, counter);
                frame++;
                if (d.Clip == "walk" && serial == d.Serial)
                {
                    walkPeak = Mathf.Max(walkPeak, (d.Boss - before).magnitude / dt);
                    longestWalk = Mathf.Max(longestWalk, d.WalkDistance);
                    alignment = Mathf.Min(alignment, Mathf.Abs(Vector2.Dot(d.WalkDirection, d.Facing)));
                }
                closest = Mathf.Min(closest, (d.Boss - player).magnitude);
                if (ranged && (d.Blocked || d.Struck || d.Whiffed))
                {
                    Assert.IsTrue(dodge ? d.Whiffed : d.Blocked);
                    shots++;
                }
                if (!d.Countered) continue;
                counters++;
                Assert.AreEqual(counters <= 4 ? 100 - 15 * counters : 40 - 10 * (counters - 4), d.Health);
            }

            Assert.IsTrue(d.Finished);
            Assert.AreEqual(8, counters);
            Assert.AreEqual(2, shots);
            CollectionAssert.AreEqual(new[] { "cross", "lunge", "cross", "lunge", "shoulder", "jump", "shoulder", "jump" }, attacks);
            Assert.That(walkPeak, Is.InRange(9f, 9.51f));
            Assert.That(longestWalk, Is.InRange(10f, 13f));
            Assert.Greater(alignment, .8f);
            Assert.That(intro, Is.InRange(9f, 10f));
            Assert.That(clash - intro, Is.InRange(44f, 47f));
            Assert.That(second - clash, Is.InRange(15f, 17f));
            Assert.That(collapse - second, Is.InRange(46f, 49f));
            Assert.That(frame * dt - collapse, Is.InRange(14f, 16f));
            Assert.That(frame * dt, Is.InRange(130f, 134f));
            Assert.GreaterOrEqual(closest, 26.49f);
            Assert.Less(d.Boss.x, -8f);
            Assert.Greater((d.Boss - player).magnitude, 35f);
        }

        [TestCase(-11f, 12f)]
        [TestCase(11f, -3f)]
        public void 긴_시연은_검을_놓치고_다시_막아도_같은_라운드에서_이어진다(float x, float y)
        {
            var d = new FoundryDuel(Sample, true);
            var player = new Vector2(x, y);
            int misses = 0, counters = 0;
            for (int f = 0; f < 16000 && !d.Finished; f++)
            {
                player = FoundryDuel.ClampPlayer(player, d.Boss);
                bool guard = misses > 0 || d.Clip != "cross";
                d.Tick(Dt, player, guard, d.CounterOpen);
                if (d.Struck) misses++;
                if (d.Countered) counters++;
                if (d.GuardFailed)
                {
                    Assert.AreEqual(100f, d.Health);
                    Assert.AreEqual(1, d.Round);
                    Assert.IsFalse(d.CounterWindow);
                }
            }
            Assert.AreEqual(1, misses);
            Assert.AreEqual(8, counters);
            Assert.IsTrue(d.Finished);
        }
    }
}
