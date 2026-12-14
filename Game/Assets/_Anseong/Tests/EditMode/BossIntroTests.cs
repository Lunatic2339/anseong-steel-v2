using System.Collections.Generic;
using System.Linq;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 1인 시연은 방패와 검 연습을 마치면 바로 등장으로 넘어간다.
    /// 1인 게임(2026-12-05)에는 헬기의 이륙과 P2의 몫이 없다. 2인 갈래는 꺼 둔 채로 남아 있다.
    /// </summary>
    public class BossIntroTests
    {
        const float Dt = 0.02f;

        [Test]
        public void 영상_마지막_장의_크기는_창이_열릴_때_고정되고_여백은_완전히_걷힌다()
        {
            var s = new SkirmishSettings { introVideoSeconds = 1393f / 24f };
            Assert.AreEqual(58f, s.IntroHandoff - SkirmishSettings.IntroLead, 0.0001f);
            const float aspect = 9f / 16f;
            float fit = Mathf.Tan(s.introVideoFov * Mathf.Deg2Rad * 0.5f);
            IntroScreen.Aperture(s, aspect, 0f, out var first, out var hole);
            IntroScreen.Aperture(s, aspect, 0.35f, out var held, out _);
            Assert.AreEqual(first, held);
            Assert.AreEqual(1f, first.z);
            Assert.AreEqual(1f, hole.w);
            float prev = 0f;
            for (int i = 0; i <= 200; i++)
            {
                IntroScreen.Aperture(s, aspect, i / 50f, out var screen, out hole);
                Assert.GreaterOrEqual(hole.y, prev);
                Assert.GreaterOrEqual(hole.y + 0.0001f, screen.y);
                Assert.AreEqual(screen.x * aspect, screen.y, 0.0001f);
                if (screen.z < 1f) Assert.AreEqual(fit, screen.y, 0.0001f);
                prev = hole.y;
            }
            Assert.Greater(hole.y, fit * 2f);
            Assert.AreEqual(0f, hole.w, 0.0001f);
            IntroScreen.Aperture(s, aspect, SkirmishSettings.IntroOpen, out var end, out _);
            Assert.AreEqual(0f, end.z);
        }

        [Test]
        public void 영상_재생_중_스틱과_대시를_눌러도_시작_구도가_흐트러지지_않는다()
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            settings.intro = true;
            settings.introVideoSeconds = 1393f / 24f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            s.Tick(Dt);
            for (int i = 0; i < 4 && s.State.stage != SceneStage.Entrance; i++) s.SkipStage();
            for (int i = 0; i < 3100; i++)
            {
                s.SetMech(new MechInput { move = Vector3.right, dash = i % 2 == 0 });
                s.Tick(Dt);
                if (s.State.stageTimer < SkirmishSettings.IntroLead + Dt) continue;
                Assert.AreEqual(SceneStage.Entrance, s.State.stage);
                Assert.AreEqual(settings.IntroSeat, s.State.mech);
                Assert.AreEqual(0f, s.State.dashCool);
                Assert.AreEqual(SkirmishSettings.IntroBossDistance, Vector3.Distance(s.State.mech, s.State.gruntPosition), 0.01f);
            }
            Run(s, 1.6f, null, false);
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            s.SetMech(new MechInput { move = Vector3.right });
            s.Tick(Dt);
            Assert.Greater(Vector3.Distance(s.State.mech, settings.IntroSeat), 0f);
        }

        /// <param name="two">헬기와 P2가 있는 판.</param>
        static SkirmishSession Start(bool two = false)
        {
            var settings = SkirmishSettings.BossAct1();
            settings.intro = true;
            settings.singlePlayer = !two;
            if (two) settings.introDrones = 4;
            var s = new SkirmishSession(settings) { Solo = !two };
            s.SetReady(true, true);
            return s;
        }

        /// <summary>자동 조작(또는 가만히 있는 사람)으로 돌린다. 그동안 나온 사건을 모은다.</summary>
        static List<SkirmishEvent> Run(SkirmishSession s, float seconds, System.Func<SkirmishState, bool> until, bool bots = true)
        {
            var seen = new List<SkirmishEvent>();
            for (float t = 0f; t < seconds; t += Dt)
            {
                s.SetMech(bots ? SkirmishBots.Mech(s.State, s.Settings) : default);
                s.SetGunner(bots && !s.Solo ? SkirmishBots.Gunner(s.State, s.Settings) : default);
                s.Tick(Dt);
                seen.AddRange(s.Events);
                if (until != null && until(s.State)) break;
            }
            return seen;
        }

        [Test]
        public void 앞_장면을_켜지_않으면_보스가_바로_나온다()
        {
            var s = new SkirmishSession(SkirmishSettings.BossAct1());
            s.SetReady(true, true);
            s.Tick(Dt); s.Tick(Dt);
            Assert.AreEqual(SceneStage.None, s.State.stage);
            Assert.AreEqual(0, s.State.gruntIndex);
            Assert.AreEqual(1f, s.State.lift);
        }

        [Test]
        public void 일인_준비_장면은_헬기를_기다리지_않고_세_가지를_해_보면_넘어간다()
        {
            var s = Start();
            s.Tick(Dt);
            Assert.AreEqual(SceneStage.Setup, s.State.stage);
            Assert.AreEqual(1f, s.State.lift, "헬기가 없으니 떠오르기를 기다리지 않는다");
            Assert.AreEqual(-1, s.State.gruntIndex, "보스는 아직 없다");
            Run(s, 20f, st => st.stage == SceneStage.Entrance);
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            Assert.Less(s.State.elapsed, 10f, "자동 조작은 5초 남짓에 다 해 본다. 그 뒤 한 숨 돌리고 넘어간다");
        }

        [Test]
        public void 일인_방패와_검만으로_준비를_마치고_기존_씬의_드론_설정도_무시한다()
        {
            var s = Start();
            s.Settings.introDrones = 4;
            s.SetMech(new MechInput { punchSeq = 77, punchDamage = 25f });
            s.Tick(Dt);
            Assert.AreEqual(0, s.State.tried & SkirmishState.TrySwing, "이전 판의 마지막 입력은 검 연습으로 세지 않는다");
            s.SetMech(new MechInput { guard = true, guardSide = Anseong.Pilot.PilotSide.Left });
            s.Tick(Dt);
            s.SetMech(new MechInput { guard = true, guardSide = Anseong.Pilot.PilotSide.Right });
            s.Tick(Dt);
            s.SetMech(new MechInput { punchSeq = 1, punchDamage = 25f });
            s.Tick(Dt);
            Run(s, 3f, st => st.stage == SceneStage.Entrance, bots: false);
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            Assert.AreEqual(0, s.State.tried & (SkirmishState.TryStep | SkirmishState.TryDash));
        }

        [Test]
        public void 이인_준비_장면에서는_헬기가_15초에_걸쳐_떠오른다()
        {
            var s = Start(two: true);
            Run(s, 7.5f, null, bots: false);
            Assert.AreEqual(SceneStage.Setup, s.State.stage);
            Assert.AreEqual(-1, s.State.gruntIndex, "보스는 아직 없다");
            Assert.AreEqual(0.5f, s.State.lift, 0.01f);
            var at = SkirmishSession.GunnerAt(s.State, s.Settings);
            Assert.AreEqual((s.Settings.gunnerStart.y + s.Settings.gunnerPost.y) * 0.5f, at.y, 0.5f);
            Run(s, 8f, null, bots: false);
            Assert.AreEqual(1f, s.State.lift);
            Assert.AreEqual(s.Settings.gunnerPost, SkirmishSession.GunnerAt(s.State, s.Settings));
        }

        [Test]
        public void 이인_떠오르는_동안에는_포가_나가지_않는다()
        {
            var s = Start(two: true);
            var aim = (s.Settings.wrecks[0] + Vector3.up * 2f - s.Settings.gunnerPost).normalized;
            bool shot = false;
            for (float t = 0f; t < 10f; t += Dt)
            {
                s.SetGunner(new GunnerInput { fire = true, aim = aim, pointer = aim });
                s.Tick(Dt);
                shot |= s.Events.Any(e => e.Kind == SkirmishEventKind.CannonShot);
            }
            Assert.IsFalse(shot);
            Assert.AreEqual(0, s.State.tried & SkirmishState.TryWreck);
        }

        [Test]
        public void 이인_둘_다_해_보면_넘어간다()
        {
            var s = Start(two: true);
            var seen = Run(s, 60f, st => st.stage == SceneStage.Drones);
            Assert.AreEqual(SceneStage.Drones, s.State.stage);
            Assert.Less(s.State.elapsed, 30f);
            Assert.AreEqual(3, seen.Count(e => e.Kind == SkirmishEventKind.WreckHit), "폐차 셋");
        }

        [Test]
        public void 아무것도_안_하면_기다리고_운영자가_넘긴다()
        {
            // 시간으로 끊지 않는다. 다 해 볼 때까지 기다린다.
            var s = Start();
            Assert.AreEqual(0f, s.Settings.setupSeconds);
            Run(s, 90f, null, bots: false);
            Assert.AreEqual(SceneStage.Setup, s.State.stage);
            s.SkipStage();
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);

            // 길이를 정해 둔 장면에서는 그 시간이 지나면 넘어간다.
            var timed = Start();
            timed.Settings.setupSeconds = 45f;
            Run(timed, 44f, null, bots: false);
            Assert.AreEqual(SceneStage.Setup, timed.State.stage);
            Run(timed, 2f, null, bots: false);
            Assert.AreEqual(SceneStage.Entrance, timed.State.stage);
        }

        [Test]
        public void 보스전에서_운영자가_넘기면_다음_막으로_가고_마지막에는_마무리로_간다()
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage(); s.SkipStage();
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            Run(s, 3f, null);
            Assert.AreEqual(0, s.State.act);
            s.SkipStage();
            Run(s, 1f, null);
            Assert.AreEqual(1, s.State.act, "2막으로(막은 둘이다)");
            Run(s, 8f, null);
            s.SkipStage();
            // 보스가 멀리 물러나 있으면 불러들인 뒤에 마무리가 시작된다.
            Run(s, 30f, st => st.finale != FinaleStep.None);
            Assert.AreNotEqual(FinaleStep.None, s.State.finale, "마지막 막에서는 마무리로");
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
        }

        [Test]
        public void 이인_자폭_드론_넷이_오고_넷째는_빠르다()
        {
            var s = Start(two: true);
            Run(s, 60f, st => st.stage == SceneStage.Drones);
            var speeds = new List<float>();
            var known = new HashSet<int>();
            for (float t = 0f; t < 120f && s.State.stage == SceneStage.Drones; t += Dt)
            {
                s.SetMech(SkirmishBots.Mech(s.State, s.Settings));
                s.Tick(Dt);
                foreach (var shell in s.State.shells)
                    if (shell.kind == ShellKind.BigShell && known.Add(shell.id)) speeds.Add(shell.velocity.magnitude);
            }
            Assert.AreEqual(4, speeds.Count);
            Assert.Greater(speeds[3], speeds[0] * 2f, "넷째는 빠르다");
            Assert.AreEqual(speeds[0], speeds[2], 0.01f);
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
        }

        [Test]
        public void 등장_장면에서_보스가_멀리서_나타나_걸어오고_다_오면_보스전이다()
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage();
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            var seen = Run(s, 0.1f, null, bots: false);
            Assert.AreEqual(0, s.State.gruntIndex, "보스가 나타났다");
            Assert.AreEqual(GruntStep.Approach, s.State.gruntStep);
            Assert.Less(Vector3.Distance(s.State.gruntPosition, s.Settings.entranceFrom), 3f, "나타나는 자리에서");
            float far = Vector3.Distance(s.State.gruntPosition, s.State.mech);
            Assert.Greater(far, 100f);
            float hull = s.State.hull;
            seen = Run(s, 60f, st => st.stage == SceneStage.Fight, bots: false);
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            Assert.IsTrue(seen.Any(e => e.Kind == SkirmishEventKind.StageChanged && e.Id == (int)SceneStage.Fight));
            Assert.Less(Vector3.Distance(s.State.gruntPosition, s.State.mech), s.Settings.grunt.engageDistance + 1f, "로봇 앞까지 왔다");
            Assert.AreEqual(hull, s.State.hull, "걸어오는 동안에는 맞지 않는다");
            Assert.AreEqual(0, s.State.gruntIndex);
            Assert.Greater(s.State.gruntHp, 0f);
        }

        [Test]
        public void 등장의_사건은_보스가_나타나는_자리에서_난다()
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage();
            var e = s.Events.Last(x => x.Kind == SkirmishEventKind.StageChanged);
            Assert.AreEqual((int)SceneStage.Entrance, e.Id);
            Assert.AreEqual(s.Settings.entranceFrom, e.From);
        }

        [Test]
        public void 등장을_넘기면_보스가_보스전의_제자리에서_나온다()
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage();
            Run(s, 2f, null, bots: false);
            Assert.Greater(Vector3.Distance(s.State.gruntPosition, s.State.mech), 100f);
            s.SkipStage();
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            Run(s, 1f, null, bots: false);
            Assert.AreEqual(0, s.State.gruntIndex);
            Assert.Less(Vector3.Distance(s.State.gruntPosition, s.State.mech), s.Settings.grunt.engageDistance + 8f);
        }

        [Test]
        public void 걸어_나오지_않는_장면에서는_정해_둔_시간_뒤에_보스가_나온다()
        {
            var s = Start();
            s.Settings.entranceWalk = false;
            s.Tick(Dt);
            s.SkipStage();
            Run(s, 19f, null, bots: false);
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            Assert.AreEqual(-1, s.State.gruntIndex);
            Run(s, 2f, st => st.gruntIndex >= 0, bots: false);
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            Assert.AreEqual(0, s.State.gruntIndex, "보스가 나온다");
        }

        [Test]
        public void 운영자가_장면을_넘길_수_있다()
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage();
            Assert.AreEqual(1f, s.State.lift);
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            s.SkipStage();
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            s.SkipStage();
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
        }

        [Test]
        public void 이인_자폭_드론_장면에서는_지지_않고_깎인_내구도는_보스가_나올_때_다시_찬다()
        {
            var s = Start(two: true);
            s.Tick(Dt);
            s.SkipStage();
            bool hurt = false;
            for (float t = 0f; t < 200f && s.State.stage == SceneStage.Drones; t += Dt)
            {
                s.Tick(Dt);
                hurt |= s.State.hull < s.Settings.mechHull;
            }
            Assert.IsTrue(hurt, "안 막으면 깎인다");
            Assert.AreEqual(SceneStage.Entrance, s.State.stage, "한 번 다시 한 뒤에는 그냥 넘어간다");
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.AreEqual(s.Settings.mechHull, s.State.hull);
            Assert.AreEqual(s.Settings.reboots, s.State.rebootsLeft, "재기동 횟수를 쓰지 않는다");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 시연_제자리에서_미리_막고_틈에_한번씩_쳐도_끝까지_가고_바로_재도전할_수_있다(bool mistakes)
        {
            var s = Start();
            s.Tick(Dt);
            s.SkipStage();
            s.SkipStage();
            int seq = 0;
            bool hit = false, fists = false;
            float wait = 0f, seconds = 0f;
            int attacks = 0;
            bool winding = false, miss = false;
            for (; seconds < 600f && s.State.phase == SkirmishPhase.Fighting; seconds += Dt)
            {
                var st = s.State;
                bool wind = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
                if (!winding && wind) miss = mistakes && ++attacks % 4 == 0;
                winding = wind;
                bool opening = st.finale == FinaleStep.None && st.gruntStep == GruntStep.Stagger;
                bool finish = st.finale == FinaleStep.Open || st.finale == FinaleStep.Together;
                if (!opening && !finish) { wait = 0f; hit = false; }
                else if ((wait += Dt) >= 0.75f && (!hit || finish))
                {
                    wait = 0f;
                    seq++;
                    hit = true;
                    fists |= opening && st.swordBroken;
                }
                s.SetMech(new MechInput
                {
                    guard = !opening && !finish && !(miss && wind && st.finale == FinaleStep.None), guardSide = st.gruntSide, guardDirection = st.gruntPosition - st.mech,
                    punchSeq = seq, punchDamage = 25f
                });
                s.Tick(Dt);
                Assert.IsFalse(st.shells.Exists(x => x.kind == ShellKind.BigShell));
            }
            var end = s.State;
            TestContext.WriteLine($"시연 {seconds:0.0}초, 주먹/검 {seq}, 쳐내기 {end.statPerfect}, 내구도 {end.hull:0}");
            Assert.AreEqual(SkirmishPhase.Cleared, end.phase, $"막 {end.act} 보스 {end.gruntHp} 마무리 {end.finale}");
            Assert.IsTrue(fists);
            Assert.AreEqual(0, end.statPerfect);
            s.RetryFight();
            Assert.AreEqual(SceneStage.Fight, s.State.stage);
            Assert.AreEqual(SkirmishPhase.Fighting, s.State.phase);
            Assert.AreEqual(0, s.State.statHits);
            Assert.IsFalse(s.State.swordBroken);
            Assert.AreEqual(s.Settings.mechHull, s.State.hull);
            Assert.Greater(s.State.epoch, end.epoch);
        }

        [Test]
        public void 일인_자동_조작이_처음부터_끝까지_간다()
        {
            var s = Start();
            Run(s, 900f, st => st.phase != SkirmishPhase.Fighting);
            Assert.AreEqual(SkirmishPhase.Cleared, s.State.phase);
        }

        [Test]
        public void 이인_자동_조작_둘이_처음부터_끝까지_간다()
        {
            var s = Start(two: true);
            Run(s, 900f, st => st.phase != SkirmishPhase.Fighting);
            Assert.AreEqual(SkirmishPhase.Cleared, s.State.phase);
        }

        [Test]
        public void 등장_영상이_있으면_보스는_넘기는_장면처럼_멀리_낮은_자세로_서서_기다리다가_보스전에서_달려든다()
        {
            var s = Start();
            s.Settings.introVideoSeconds = 8f;
            s.Tick(Dt);
            for (int i = 0; i < 4 && s.State.stage != SceneStage.Entrance; i++) s.SkipStage();
            Assert.AreEqual(SceneStage.Entrance, s.State.stage);
            Assert.AreEqual(1f + 8f, s.Settings.IntroHandoff, 0.001f, "영상이 넘기는 시각보다 짧으면 영상 끝에서 넘긴다");
            bool attacked = false;
            for (float t = 0f; t < s.Settings.IntroVideoTotal - 0.1f; t += Dt)
            {
                s.SetMech(default);
                s.Tick(Dt);
                var step = s.State.gruntStep;
                attacked |= step == GruntStep.Rise || step == GruntStep.Hold || step == GruntStep.Strike;
            }
            Assert.AreEqual(SceneStage.Entrance, s.State.stage, "영상이 끝나기 전에는 보스전이 아니다");
            Assert.AreEqual(0, s.State.gruntIndex, "보스는 처음부터 나와 있다");
            Assert.AreEqual(SkirmishSettings.IntroBossDistance, Vector3.Distance(s.State.gruntPosition, s.State.mech), 0.5f, "넘기는 장면처럼 멀리 서 있다");
            Assert.AreEqual(GruntStep.Idle, s.State.gruntStep);
            Assert.AreEqual(BossStance.Low, GruntDuel.StanceOf(s.State.gruntLine), "낮은 시작 자세로 보인다");
            Assert.IsFalse(attacked, "영상을 보는 동안 보스는 공격하지 않는다");
            Run(s, 0.3f, null, false);
            Assert.AreEqual(SceneStage.Fight, s.State.stage, "열리고 기다린 뒤 보스전이 시작된다");
            Run(s, 3f, st => st.gruntStep == GruntStep.Idle, false);
            Assert.AreEqual(22f, Vector3.Distance(s.State.gruntPosition, s.State.mech), 1f, "보스전이 시작되면 보스전 자리까지 달려든다");
        }

        [Test]
        public void 등장_영상이_없으면_예전처럼_보스가_걸어온다()
        {
            var s = Start();
            Assert.AreEqual(0f, s.Settings.IntroVideoTotal);
            s.Tick(Dt);
            for (int i = 0; i < 4 && s.State.stage != SceneStage.Entrance; i++) s.SkipStage();
            s.Tick(Dt);
            Assert.Greater(Vector3.Distance(s.State.gruntPosition, s.Settings.grunts[0].start), 50f, "보스는 멀리서 나타난다");
        }
    }
}
