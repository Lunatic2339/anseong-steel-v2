using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anseong.Haptics;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>플레이어 쪽: 조종석의 속임 베기 판독, 방패가 향한 방향, 보스전 사건 → 포스피드백 장치 명령과 그 한도·기록.</summary>
    public class PlayerCockpitTests
    {
        const PilotSide L = PilotSide.Left, R = PilotSide.Right;

        // ── 조종석 화면 ──

        [Test]
        public void 속임_베기_판독은_불_셋이_차례로_켜진_뒤에_쪽이_나온다()
        {
            Assert.AreEqual(0, MechHoloHud.FeintLamps(0f, 0.6f));
            Assert.AreEqual(1, MechHoloHud.FeintLamps(0.25f, 0.6f));
            Assert.AreEqual(2, MechHoloHud.FeintLamps(0.45f, 0.6f));
            Assert.AreEqual(3, MechHoloHud.FeintLamps(0.6f, 0.6f), "셋이 다 켜지면 쪽이 나온다");
            Assert.AreEqual(3, MechHoloHud.FeintLamps(5f, 0.6f));
            Assert.AreEqual(3, MechHoloHud.FeintLamps(0f, 0f), "판독 시간이 0이면 바로 나온다");
        }

        [Test]
        public void 때를_알리는_고리는_모아_쏜_포탄이_닿을_때까지_남은_시간을_센다()
        {
            var s = SkirmishSettings.BossAct1OnMap();
            var st = new SkirmishState { gruntIndex = 0, gruntHp = 500f, gruntStep = GruntStep.Idle, mech = new Vector3(0f, 0f, 0f), gruntPosition = new Vector3(0f, 0f, 50f) };
            Assert.AreEqual(-1f, MechHoloHud.PerfectContactIn(st, s), "아무것도 없으면 고리도 없다");

            // 모으는 중: 쏘기까지 남은 시간 + 포구에서 가슴까지 날아올 시간.
            var chest = SkirmishSession.Chest(st, s);
            st.gruntStep = GruntStep.Hold; st.gruntAttack = GruntAttack.ChargedShot; st.gruntImpactIn = 2f;
            st.gruntAiming = true; st.gruntMuzzle = chest + Vector3.forward * s.bossChargedSpeed * 0.4f;
            Assert.AreEqual(2.4f, MechHoloHud.PerfectContactIn(st, s), 0.01f);

            // 날아오는 중: 남은 거리로 센다(예고가 끝났어도).
            st.gruntStep = GruntStep.Recover; st.gruntImpactIn = 0f;
            st.shells.Add(new SkirmishShell { kind = ShellKind.ChargedShell, position = chest + Vector3.forward * 26f, velocity = Vector3.back * 130f });
            Assert.AreEqual(0.2f, MechHoloHud.PerfectContactIn(st, s), 0.01f);
            st.shells.Clear();
            Assert.AreEqual(-1f, MechHoloHud.PerfectContactIn(st, s));

            // 보통 탄에는 고리가 없다(들고 있으면 막힌다).
            st.gruntStep = GruntStep.Hold; st.gruntAttack = GruntAttack.Shot; st.gruntImpactIn = 1f;
            Assert.AreEqual(-1f, MechHoloHud.PerfectContactIn(st, s));

            // 큰 내려베기: 혼자 할 때만 계기가 때를 알려 준다.
            st.gruntAttack = GruntAttack.BigSlam; st.gruntImpactIn = 1.3f;
            s.singlePlayer = true;
            Assert.AreEqual(1.3f, MechHoloHud.PerfectContactIn(st, s), 1e-4f);
            s.singlePlayer = false;
            Assert.AreEqual(-1f, MechHoloHud.PerfectContactIn(st, s), "둘이 할 때는 P2가 불러 준다");

            Assert.AreEqual(1f, MechHoloHud.TimingRingScale(0f, 1.5f), 1e-4f, "닿는 순간 표적 테두리에 딱 붙는다");
            Assert.AreEqual(1.6f, MechHoloHud.TimingRingScale(0.75f, 1.5f), 1e-4f);
            Assert.AreEqual(2.2f, MechHoloHud.TimingRingScale(9f, 1.5f), 1e-4f, "멀면 가장 큰 크기에서 기다린다");
        }

        // ── 방패 방향 ──

        [Test]
        public void 방패는_보고_있는_쪽을_덮는다()
        {
            var facing = SkirmishLocalInput.GuardFacing(Quaternion.Euler(20f, 40f, 0f) * Vector3.forward, Quaternion.Euler(20f, 40f, 0f) * Vector3.up);
            Assert.AreEqual(0f, facing.y, 1e-5f);
            Assert.AreEqual(40f, Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg, 0.1f);
            // 고개를 거의 바닥으로 숙여도 방향을 잃지 않는다.
            var down = SkirmishLocalInput.GuardFacing(Quaternion.Euler(89f, 40f, 0f) * Vector3.forward, Quaternion.Euler(89f, 40f, 0f) * Vector3.up);
            Assert.AreEqual(40f, Mathf.Atan2(down.x, down.z) * Mathf.Rad2Deg, 1f);
            var up = SkirmishLocalInput.GuardFacing(Quaternion.Euler(-89f, 40f, 0f) * Vector3.forward, Quaternion.Euler(-89f, 40f, 0f) * Vector3.up);
            Assert.AreEqual(40f, Mathf.Atan2(up.x, up.z) * Mathf.Rad2Deg, 1f);
        }

        // ── 포스피드백 장치: 사건 → 명령 ──

        [Test]
        public void 건물은_실제_팔_뼈와_검_방패만_구분한다()
        {
            var root = new GameObject("test robot");
            Transform Bone(string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root.transform);
                return t;
            }
            try
            {
                var robot = root.AddComponent<SkirmishMechArms>();
                var left = new SkirmishMechArms.Arm { hand = Bone("a"), fore = Bone("b") };
                var right = new SkirmishMechArms.Arm { hand = Bone("c"), fore = Bone("d") };
                robot.Bind(root.transform, left, right, null);
                Assert.AreEqual(L, robot.ContactArm(new HitBody.Part { kind = HitBody.Kind.Shield }));
                Assert.AreEqual(R, robot.ContactArm(new HitBody.Part { kind = HitBody.Kind.Blade }));
                foreach (var bone in new[] { left.hand, left.fore })
                    Assert.AreEqual(L, robot.ContactArm(new HitBody.Part { bone = bone }));
                foreach (var bone in new[] { right.hand, right.fore })
                    Assert.AreEqual(R, robot.ContactArm(new HitBody.Part { bone = bone }));
                Assert.IsNull(robot.ContactArm(new HitBody.Part { bone = Bone("RightHand") }));
                Assert.IsNull(robot.ContactArm(new HitBody.Part { bone = root.transform }));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void 연속_파괴는_팔마다_한_번이고_막던_팔은_막기를_유지한다()
        {
            var feedback = new SkirmishExoRules.BuildingFeedback();
            var st = new SkirmishState { phase = SkirmishPhase.Fighting, stage = SceneStage.Fight };
            var s = new ExoCueSettings();
            string hit = ExoProtocol.Resist(ExoProtocol.MaxStrength, s.hitMs);
            Assert.AreEqual(hit, feedback.OnBreak(R, st, s, 0));
            Assert.IsNull(feedback.OnBreak(R, st, s, 0));
            Assert.AreEqual(hit, feedback.OnBreak(L, st, s, 0));
            Assert.IsNull(feedback.OnBreak(R, st, s, 0.2));
            Assert.IsNull(feedback.OnBreak(R, st, s, 0.4));
            Assert.AreEqual(hit, feedback.OnBreak(R, st, s, 0.7));
            feedback.PrioritizeCombat(L, SkirmishExoRules.CommandFor(SkirmishEventKind.GruntBlocked, L, s), 1);
            Assert.IsNull(feedback.OnBreak(L, st, s, 1.28));
            Assert.AreEqual(hit, feedback.OnBreak(R, st, s, 1.28));
            Assert.AreEqual(hit, feedback.OnBreak(L, st, s, 1.6));
        }

        [Test]
        public void 전투_밖과_마무리에서는_건물_파괴_신호를_보내지_않는다()
        {
            var feedback = new SkirmishExoRules.BuildingFeedback();
            var s = new ExoCueSettings();
            var st = new SkirmishState { stage = SceneStage.Fight };
            foreach (SkirmishPhase phase in System.Enum.GetValues(typeof(SkirmishPhase)))
            {
                st.phase = phase;
                if (phase != SkirmishPhase.Fighting) Assert.IsNull(feedback.OnBreak(L, st, s, 1));
            }
            st.phase = SkirmishPhase.Fighting;
            foreach (var stage in new[] { SceneStage.Setup, SceneStage.Entrance, SceneStage.Drones })
            {
                st.stage = stage;
                Assert.IsNull(feedback.OnBreak(L, st, s, 2));
            }
            st.stage = SceneStage.Fight;
            st.finale = FinaleStep.Catch;
            Assert.IsNull(feedback.OnBreak(L, st, s, 3));
        }

        [Test]
        public void 칼이나_주먹이_맞거나_방패로_막으면_그_팔을_최대_힘으로_붙잡고_그_밖에는_보내지_않는다()
        {
            // 설정의 세기는 쓰지 않는다: 이 셋에는 늘 가장 센 힘(선우 2026-12-14).
            var s = new ExoCueSettings { hitStrength = 10, guardStrength = 10, pilotHitStrength = 10 };
            int max = ExoProtocol.MaxStrength;
            foreach (var kind in new[] { SkirmishEventKind.GruntBlocked, SkirmishEventKind.ShellBlocked })
            {
                Assert.AreEqual(ExoProtocol.Resist(max, s.guardMs), SkirmishExoRules.CommandFor(kind, L, s), kind.ToString());
                Assert.IsNull(SkirmishExoRules.CommandFor(kind, R, s), kind.ToString());
            }
            Assert.AreEqual(ExoProtocol.Resist(max, SkirmishExoRules.PerfectMs), SkirmishExoRules.CommandFor(SkirmishEventKind.GruntPerfectBlock, L, s), "딱 맞춰 막으면 짧게");
            Assert.AreEqual(ExoProtocol.Resist(max, ExoProtocol.MaxResistMs), SkirmishExoRules.CommandFor(SkirmishEventKind.FinaleCaught, L, s), "마지막 내려베기는 가장 길게");

            Assert.AreEqual(ExoProtocol.Resist(max, s.hitMs), SkirmishExoRules.CommandFor(SkirmishEventKind.PunchHit, R, s));
            Assert.IsNull(SkirmishExoRules.CommandFor(SkirmishEventKind.PunchHit, L, s));
            foreach (var kind in new[] { SkirmishEventKind.PunchBounced, SkirmishEventKind.FinaleBlow })
            {
                Assert.AreEqual(ExoProtocol.Resist(max, s.guardMs), SkirmishExoRules.CommandFor(kind, R, s), kind.ToString());
                Assert.IsNull(SkirmishExoRules.CommandFor(kind, L, s), kind.ToString());
            }
            // 못 막고 맞음, 방패·검이 부서짐: 보내지 않는다.
            foreach (var kind in new[] { SkirmishEventKind.MechHit, SkirmishEventKind.ShieldBroken, SkirmishEventKind.SwordBroken })
                foreach (var arm in new[] { L, R })
                    Assert.IsNull(SkirmishExoRules.CommandFor(kind, arm, s), kind.ToString());
        }

        [Test]
        public void 싸움이_끊기면_붙잡던_것을_놓는다()
        {
            var s = new ExoCueSettings();
            foreach (var kind in new[] { SkirmishEventKind.GruntDown, SkirmishEventKind.Cleared, SkirmishEventKind.Failed, SkirmishEventKind.Rebooting })
                foreach (var arm in new[] { L, R })
                    Assert.AreEqual(ExoProtocol.EndAction, SkirmishExoRules.CommandFor(kind, arm, s), kind.ToString());
            // 화면이나 소리만 쓰는 사건에는 보내지 않는다.
            foreach (var kind in new[] { SkirmishEventKind.GruntTelegraph, SkirmishEventKind.MechDashed, SkirmishEventKind.BossCannonFired, SkirmishEventKind.ShellReflected })
                Assert.IsNull(SkirmishExoRules.CommandFor(kind, L, s), kind.ToString());
        }

        [Test]
        public void 명령은_어떤_값이_와도_장치가_받는_범위_안이다()
        {
            var wild = new ExoCueSettings { guardStrength = 9999, guardMs = 99999, hitStrength = -5, hitMs = 0, pilotHitStrength = 300, pilotHitMs = 5000, strikePrepareMs = 99999 };
            foreach (SkirmishEventKind kind in System.Enum.GetValues(typeof(SkirmishEventKind)))
                foreach (var arm in new[] { L, R })
                {
                    string command = SkirmishExoRules.CommandFor(kind, arm, wild);
                    if (command == null || command == ExoProtocol.EndAction) continue;
                    Assert.IsTrue(ExoProtocol.TryParseResist(command, out int strength, out int ms), $"{kind}: {command}");
                    Assert.That(strength, Is.InRange(0, ExoProtocol.MaxStrength), kind.ToString());
                    Assert.That(ms, Is.InRange(1, ExoProtocol.MaxResistMs), kind.ToString());
                }
        }

        // ── 한도 ──

        [Test]
        public void 한도는_세기를_낮추고_한_구간에_당기는_시간의_합을_넘기지_않는다()
        {
            var limiter = new ExoLimiter(new ExoSafetySettings { maxStrength = 180, windowSeconds = 10f, maxOnMs = 700, minMs = 20 });
            Assert.AreEqual("R,180,300", limiter.Apply("R,220,300", 0.0, out string note));
            Assert.AreEqual("세기 낮춤", note);
            Assert.AreEqual("R,100,300", limiter.Apply("R,100,300", 1.0, out note));
            Assert.AreEqual("", note);
            Assert.AreEqual("R,100,100", limiter.Apply("R,100,300", 2.0, out note), "남은 100만 당긴다");
            Assert.AreEqual("길이 줄임", note);
            Assert.IsNull(limiter.Apply("R,100,300", 3.0, out note), "남은 것이 없으면 버린다");
            Assert.AreEqual("한도라 버림", note);
            Assert.AreEqual(700, limiter.OnMs(3.0));
            // 푸는 명령과 미리 감는 명령은 늘 지나간다.
            Assert.AreEqual("X", limiter.Apply("X", 3.0, out _));
            Assert.AreEqual("P,400", limiter.Apply("P,400", 3.0, out _));
            // 구간이 지나면 다시 당길 수 있다.
            Assert.AreEqual("R,100,300", limiter.Apply("R,100,300", 10.5, out _), "처음 것(0초)이 구간 밖으로 나갔다");

            // 당기기(J)도 같은 한도를 나눠 쓰고, 팔 거리(L)는 그대로 지나간다.
            var pull = new ExoLimiter(new ExoSafetySettings { maxStrength = 200, windowSeconds = 10f, maxOnMs = 400, minMs = 20 });
            Assert.AreEqual("J,200,30,300", pull.Apply("J,255,30,300", 0.0, out note));
            Assert.AreEqual("세기 낮춤", note);
            Assert.AreEqual("R,200,100", pull.Apply("R,255,300", 1.0, out _), "당기기에 쓴 만큼 붙잡기가 줄어든다");
            Assert.AreEqual("L,500,-120", pull.Apply("L,500,-120", 1.0, out _));
        }

        // ── 실제 한 판: 자동 조작이 싸우는 동안 나오는 사건을 장치 명령으로 바꿔 기록한다 ──

        [Test]
        public void 한_판을_돌리면_막음_맞음_벰에서_명령이_나오고_기록_파일에_남는다()
        {
            var settings = SkirmishSettings.BossAct1();
            settings.intro = false;
            var session = new SkirmishSession(settings) { Solo = true };
            session.SetReady(true, true);
            for (int i = 0; i < 8 && session.State.stage != SceneStage.Fight && session.State.stage != SceneStage.None; i++) { session.SkipStage(); session.Tick(0.02f); }
            string path = Path.Combine(Application.temporaryCachePath, "exo-test-log.csv");
            var cues = new ExoCueSettings();
            var kinds = new HashSet<SkirmishEventKind>();
            int commands = 0;
            float skill = SkirmishBots.Skill;
            SkirmishBots.Skill = 0.7f;
            try
            {
                using (var exo = new ExoOutput(null, null, new ExoSafetySettings(), path))
                {
                    Assert.AreEqual(ExoLinkState.Off, exo.State(L), "포트가 없으면 장치는 꺼져 있다");
                    for (int tick = 0; tick < 50 * 240 && session.State.phase == SkirmishPhase.Fighting; tick++)
                    {
                        session.SetMech(SkirmishBots.Mech(session.State, settings));
                        session.Tick(0.02f);
                        foreach (var e in session.Events)
                            foreach (var arm in new[] { L, R })
                            {
                                string command = SkirmishExoRules.CommandFor(e.Kind, arm, cues);
                                if (command == null) continue;
                                kinds.Add(e.Kind);
                                commands++;
                                exo.Send(arm, command, e.Kind.ToString(), tick * 0.02, false);
                            }
                    }
                }
            }
            finally { SkirmishBots.Skill = skill; }

            Assert.IsTrue(kinds.Contains(SkirmishEventKind.GruntBlocked) || kinds.Contains(SkirmishEventKind.GruntPerfectBlock), "막은 것이 장치로 간다");
            Assert.IsTrue(kinds.Contains(SkirmishEventKind.PunchHit), "검이 들어간 것이 장치로 간다");
            var lines = File.ReadAllLines(path);
            Assert.AreEqual("time_s,arm,event,command,link,note", lines[0]);
            Assert.AreEqual(commands, lines.Length - 1, "보내려던 명령은 버려진 것까지 전부 적힌다");
            Assert.IsTrue(lines.Skip(1).All(l => l.Contains(",Off,")), "장치가 없으니 전부 기록만이다");
            Assert.IsTrue(lines.Skip(1).Any(l => l.Contains("GruntBlocked") || l.Contains("GruntPerfectBlock")));
            File.Delete(path);
        }
    }
}
