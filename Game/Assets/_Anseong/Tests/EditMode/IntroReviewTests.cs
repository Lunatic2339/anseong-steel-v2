using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class IntroReviewTests
    {
        [TestCase(58f)]
        [TestCase(55.7f)]
        public void ReviewOnlyPreparesTheRealEntrance(float cut)
        {
            var s = SkirmishSettings.BossAct1OnMap();
            s.singlePlayer = s.intro = true;
            s.introVideoCut = cut;
            var game = new SkirmishSession(s);
            IntroReviewClock.PrepareScene(game);
            Assert.AreEqual(SceneStage.Entrance, game.State.stage);
            Assert.AreEqual(s.IntroSeat, game.State.mech);
            Assert.AreEqual(SkirmishSettings.IntroBossDistance, Vector3.Distance(game.State.mech, game.State.gruntPosition), .01f);
            Assert.AreEqual(cut + SkirmishSettings.IntroLead, s.IntroHandoff, .001f);
        }

        [Test]
        public void QuarterSpeedLoopsBeforeCombat()
        {
            var clock = new IntroReviewClock();
            Assert.AreEqual(0, clock.FilmFrame);
            clock.Advance(6f);
            Assert.AreEqual(0f, clock.Seconds);
            Assert.AreEqual(IntroReviewClock.Frames - 1, clock.FilmFrame);
            clock.Advance((IntroReviewClock.End - .1f) / clock.Speed);
            Assert.Greater(clock.Seconds, SkirmishSettings.IntroOpen);
            clock.Advance(.5f);
            Assert.AreEqual(IntroReviewClock.Start, clock.Seconds);
            Assert.AreEqual(0, clock.FilmFrame);
        }

        [Test]
        public void CompareFreezesBothSidesOfCutWithIdenticalBounds()
        {
            var clock = new IntroReviewClock();
            var s = new SkirmishSettings();
            clock.Compare();
            clock.Advance(80);
            Assert.True(clock.Paused);
            Assert.Zero(clock.Seconds);
            Assert.False(clock.CompareLive);
            IntroScreen.Aperture(s, 9f/16, clock.Seconds, out var video, out var mask);
            clock.Compare();
            Assert.True(clock.CompareLive);
            IntroScreen.Aperture(s, 9f/16, clock.Seconds, out var vr, out var nextMask);
            Assert.AreEqual(mask, nextMask);
            Assert.AreEqual(1, video.z);
            Assert.AreEqual(video, vr);
            clock.Compare();
            Assert.False(clock.CompareLive);
            Assert.Zero(clock.Seconds);
            clock.Compare();
            clock.Step(1);
            Assert.False(clock.CompareLive);
            Assert.Greater(clock.Seconds, 0f);
        }

        [Test]
        public void WindowMatchesFilmThenGrowsToNativePerspectiveWithoutCropping()
        {
            var s = new SkirmishSettings();
            const float aspect = 9f / 16f;
            float halfHeight = Mathf.Tan(s.introVideoFov * .5f * Mathf.Deg2Rad);
            float start = IntroScreen.WorldScale(s, aspect, -1);
            Assert.That(start, Is.InRange(.45f,.46f));
            float previous = start;
            for (int i=-60; i<=120; ++i)
            {
                float time = i / 60f;
                float zoom = IntroScreen.WorldScale(s, aspect, time);
                IntroScreen.Aperture(s, aspect, time, out var film, out var hole);
                Assert.AreEqual(film.y, halfHeight * zoom, .00001f);
                Assert.GreaterOrEqual(zoom, previous);
                Assert.GreaterOrEqual(hole.x + .00001f, halfHeight / aspect * zoom);
                Assert.GreaterOrEqual(hole.y + .00001f, halfHeight * zoom);
                if (hole.w < 1f) Assert.AreEqual(1f, zoom);
                previous = zoom;
            }
            Assert.AreEqual(1f, previous);
            Assert.Zero(IntroScreen.MatchWeight(SkirmishSettings.IntroOpen));
        }

        [TestCase(60)]
        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void PushKeepsMovingAndAcceleratingAcrossCut(int hz)
        {
            var s = new SkirmishSettings();
            float Size(int frame) => IntroScreen.WorldScale(s, 9f/16f, (float)frame / hz);
            float before = Size(0) - Size(-1);
            float after = Size(1) - Size(0);
            Assert.Greater(before, .15f / hz);
            Assert.AreEqual(1f, after / before, .04f);
            float step = before;
            for (int i = 1; i <= hz; ++i)
            {
                float next = Size(i) - Size(i-1);
                Assert.Greater(next, step);
                step = next;
            }
            Assert.AreEqual(1f, Size(hz * 3 / 2));
        }

        [Test]
        public void ScrubAcrossCutThenRestart()
        {
            var clock = new IntroReviewClock();
            clock.Step(-1);
            Assert.AreEqual(IntroReviewClock.Start, clock.Seconds);
            for (int i = 0; i < IntroReviewClock.Frames; i++) clock.Step(1);
            Assert.Zero(clock.Seconds);
            clock.Step(1);
            Assert.AreEqual(1f/60f, clock.Seconds, .0001f);
            clock.Step(-1); clock.Step(-1);
            Assert.AreEqual(-1f/60f, clock.Seconds, .0001f);
            Assert.True(clock.Paused);
            clock.ChangeSpeed();
            clock.Restart();
            Assert.False(clock.Paused);
            Assert.AreEqual(.1f, clock.Speed);
            clock.Advance(1f);
            Assert.AreEqual(-1.4f, clock.Seconds, .0001f);
            clock.Toggle();
            clock.Advance(1f);
            Assert.AreEqual(-1.4f, clock.Seconds, .0001f);
            clock.Toggle();
            clock.Advance(1f);
            Assert.AreEqual(-1.3f, clock.Seconds, .0001f);
        }
    }
}
