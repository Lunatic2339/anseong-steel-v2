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
            clock.Advance(17f);
            Assert.Greater(clock.Seconds, SkirmishSettings.IntroOpen);
            clock.Advance(1f);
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
            IntroScreen.Aperture(s, 9f/16, clock.Seconds, out var video, out var mask);
            clock.Compare();
            IntroScreen.Aperture(s, 9f/16, clock.Seconds, out var vr, out var nextMask);
            Assert.AreEqual(mask, nextMask);
            Assert.AreEqual(1, video.z);
            Assert.Zero(vr.z);
            clock.Compare();
            Assert.Zero(clock.Seconds);
        }

        [Test]
        public void WindowMatchesFilmThenGrowsToNativePerspectiveWithoutCropping()
        {
            var s = new SkirmishSettings();
            const float aspect = 9f / 16f;
            float halfHeight = Mathf.Tan(s.introVideoFov * .5f * Mathf.Deg2Rad);
            float start = IntroScreen.WorldScale(s, aspect, 0);
            Assert.That(start, Is.InRange(.45f,.46f));
            Assert.AreEqual(start, IntroScreen.WorldScale(s, aspect, .3f));
            float previous = start;
            for (int i=0; i<=240; ++i)
            {
                float time = i / 60f;
                float zoom = IntroScreen.WorldScale(s, aspect, time);
                IntroScreen.Aperture(s, aspect, time, out var film, out var hole);
                Assert.AreEqual(film.y, halfHeight * start, .00001f);
                Assert.GreaterOrEqual(zoom, previous);
                Assert.GreaterOrEqual(hole.x + .00001f, halfHeight / aspect * zoom);
                Assert.GreaterOrEqual(hole.y + .00001f, halfHeight * zoom);
                if (hole.w < 1f) Assert.AreEqual(1f, zoom);
                previous = zoom;
            }
            Assert.AreEqual(1f, previous);
            Assert.Zero(IntroScreen.MatchWeight(SkirmishSettings.IntroOpen));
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
