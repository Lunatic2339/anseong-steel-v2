using System.Linq;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 결과 화면에 쓰는 기록: 보스전에 걸린 시간, P1이 막은 횟수·넣은 타격·받은 피해·재기동, 그것으로 매기는 등급.
    /// (2인 갈래의 P2 기록: 떨어뜨린 드론과 넣은 피해.)
    /// </summary>
    public class BossResultTests
    {
        const float Dt = 0.02f;

        static SkirmishSession Play(bool mech, bool gunner, float seconds, System.Func<SkirmishState, bool> until = null)
        {
            var settings = SkirmishSettings.BossAct1();
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            for (float t = 0f; t < seconds; t += Dt)
            {
                s.SetMech(mech ? SkirmishBots.Mech(s.State, settings) : default);
                s.SetGunner(gunner ? SkirmishBots.Gunner(s.State, settings) : default);
                s.Tick(Dt);
                if (until != null && until(s.State)) break;
            }
            return s;
        }

        [Test]
        public void 끝까지_하면_기록이_남는다()
        {
            var s = Play(true, true, 900f, st => st.phase != SkirmishPhase.Fighting);
            var st = s.State;
            Assert.AreEqual(SkirmishPhase.Cleared, st.phase);
            Assert.Greater(st.statSeconds, 10f);
            Assert.Greater(st.statBlocks, 0, "자동 조작은 막는다");
            Assert.LessOrEqual(st.statPerfect, st.statBlocks);
            Assert.Greater(st.statGunnerDamage, 0f, "P2가 틈에 쏜다");
            Assert.Greater(st.statHits, 0, "틈에 넣은 타격을 센다");
            Assert.AreEqual(0, st.statReboots);
            Assert.AreNotEqual("", BossFightHud.Grade(st), "격파했으면 등급이 있다");
        }

        [Test]
        public void 앞_장면은_기록에_넣지_않는다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.intro = true;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            // 준비 장면에서 막아 보고, 자폭 드론을 안 막아서 맞는다.
            for (float t = 0f; t < 5f; t += Dt) { s.SetMech(new MechInput { guard = true }); s.Tick(Dt); }
            s.SkipStage();
            for (float t = 0f; t < 200f && s.State.stage == SceneStage.Drones; t += Dt) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            Assert.AreEqual(0f, s.State.statSeconds);
            Assert.AreEqual(0f, s.State.statTaken);
            Assert.AreEqual(0, s.State.statBlocks);
            // 보스전부터 센다.
            s.SkipStage();
            for (float t = 0f; t < 5f; t += Dt) s.Tick(Dt);
            Assert.AreEqual(5f, s.State.statSeconds, 0.05f);
        }

        [Test]
        public void 재기동하면_횟수가_남고_기록은_이어진다()
        {
            var s = Play(false, false, 300f, st => st.phase == SkirmishPhase.Rebooting);
            Assert.AreEqual(SkirmishPhase.Rebooting, s.State.phase, "안 막으면 쓰러져 재기동한다");
            Assert.AreEqual(1, s.State.statReboots);
            float taken = s.State.statTaken, seconds = s.State.statSeconds;
            for (float t = 0f; t < 5f; t += Dt) s.Tick(Dt);
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.AreEqual(1, s.State.statReboots);
            Assert.GreaterOrEqual(s.State.statTaken, taken);
            Assert.Greater(s.State.statSeconds, seconds);
        }

        [Test]
        public void 등급은_격파했을_때만_매기고_재기동과_받은_피해로_정한다()
        {
            var st = new SkirmishState { phase = SkirmishPhase.Failed };
            Assert.AreEqual("", BossFightHud.Grade(st));
            st.phase = SkirmishPhase.Cleared;
            st.statTaken = 30f;
            Assert.AreEqual("S", BossFightHud.Grade(st));
            st.statTaken = 80f;
            Assert.AreEqual("A", BossFightHud.Grade(st));
            st.statTaken = 150f;
            Assert.AreEqual("B", BossFightHud.Grade(st));
            st.statReboots = 1;
            st.statTaken = 10f;
            Assert.AreEqual("C", BossFightHud.Grade(st));
        }

        [Test]
        public void 안_막으면_받은_피해가_쌓이고_막은_횟수는_0이다()
        {
            var s = Play(false, false, 20f);
            Assert.AreEqual(0, s.State.statBlocks);
            Assert.Greater(s.State.statTaken, 0f);
            Assert.AreEqual(0f, s.State.statGunnerDamage);
        }

        [Test]
        public void 걸린_시간은_느린_시간과_상관없이_실제_시간이다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.finaleAfterSeconds = 1f;
            settings.finaleAutoSeconds = 0f;
            var s = new SkirmishSession(settings);
            s.SetReady(true, true);
            for (int i = 0; i < 500; i++) s.Tick(Dt);
            Assert.AreNotEqual(FinaleStep.None, s.State.finale, "마무리(느린 시간) 중");
            Assert.AreEqual(10f, s.State.statSeconds, 0.05f);
            Assert.Less(s.State.elapsed, 9f, "규칙의 시간은 느리게 갔다");
        }

        [Test]
        public void 기록은_두_PC에_같이_간다()
        {
            var s = Play(true, true, 60f);
            var copy = new SkirmishState();
            NetSkirmishState.From(s.State, Vector3.forward, Vector3.forward).CopyTo(copy);
            Assert.AreEqual(s.State.statBlocks, copy.statBlocks);
            Assert.AreEqual(s.State.statPerfect, copy.statPerfect);
            Assert.AreEqual(s.State.statDrones, copy.statDrones);
            Assert.AreEqual(s.State.statTaken, copy.statTaken);
            Assert.AreEqual(s.State.statGunnerDamage, copy.statGunnerDamage);
            Assert.AreEqual(s.State.statSeconds, copy.statSeconds);
        }
    }
}
