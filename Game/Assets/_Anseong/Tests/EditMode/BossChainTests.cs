using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 줄 파일(팀원이 줄 1~6을 한 동작으로 이어 만든 ST_1~6, 2026-12-09): 프레임 표를 일격마다의 토막으로 읽고,
    /// 지금 일격이 그 줄의 표와 같을 때만 그 토막을 쓰고, 일격 사이에 서 있기로 돌아가지 않고 이어 튼다.
    /// </summary>
    public class BossChainTests
    {
        const float Dt = 0.02f;

        // 팀원에게 보낸 표의 머리줄 그대로(맨 앞의 BOM 포함).
        const string Head = "﻿파일,이름,몇째 일격,전체 프레임 수,들기 시작,다 든 순간,닿는 순간,거두기 끝,오는 방향(위/왼쪽/오른쪽/아래/정면),메모,참고: 다 든 지점(비율),참고: 닿는 지점(비율)\n";

        [Test]
        public void 프레임_표에서_줄_파일의_일격_토막을_읽고_빈_경계를_메운다()
        {
            string csv = Head
                + "GS_slash_1.fbx,가로 베기,1,38,,,,,,,0.35,0.50~0.55\n"
                + "AN_slam.fbx,내려치기,1,40,,12,20,,위,,,\n"
                + "ST_3.fbx,엇박 베기,1,100,,20,30,,위,\"오래 끎, 반 초\",,\n"
                + "ST_3.fbx,엇박 베기,2,100,,50,60,,왼쪽,,,\n"
                + "ST_3.fbx,엇박 베기,3,100,,80,90,,위,,,\n";
            var rows = BossChainTable.Read(csv);
            Assert.AreEqual(3, rows.Count, "낱 동작(AN_, GS_)의 줄은 읽지 않는다");
            Assert.AreEqual(BossLine.Offbeat, BossChainTable.LineOf(rows[0].file));
            var chain = BossChainTable.Build(BossLine.Offbeat, null, 100f, rows);
            CollectionAssert.AreEqual(new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam }, chain.beats.Select(b => b.attack).ToArray());
            var b0 = chain.beats[0]; var b1 = chain.beats[1]; var b2 = chain.beats[2];
            Assert.AreEqual(0f, b0.start, 1e-4f, "첫 일격은 파일의 처음(서 있기)에서");
            Assert.AreEqual(0.19f, b0.ready, 1e-4f, "표의 프레임은 1부터: 20번 = (20 - 1) / 100");
            Assert.AreEqual(0.29f, b0.hit, 1e-4f);
            Assert.AreEqual(0.39f, b0.end, 1e-4f, "경계는 앞 일격이 닿는 순간과 다음 일격을 다 든 순간의 가운데");
            Assert.AreEqual(b0.end, b1.start, 1e-4f, "토막은 빈틈없이 잇닿는다");
            Assert.AreEqual(0.69f, b1.end, 1e-4f);
            Assert.AreEqual(b1.end, b2.start, 1e-4f);
            Assert.AreEqual(1f, b2.end, 1e-4f, "마지막 일격은 파일의 끝(서 있기)까지");
        }

        [Test]
        public void 다_든_순간을_범위로_적으면_버티는_구간이_되고_적은_경계는_그대로_쓴다()
        {
            string csv = Head
                + "ST_4.fbx,방패 깨기,1,200,5,30,40,,,,,\n"
                + "ST_4.fbx,방패 깨기,2,200,50,60,70,,,,,\n"
                + "ST_4.fbx,방패 깨기,3,200,,100~140 (버티는 구간),160,190,,,,\n";
            var chain = BossChainTable.Build(BossLine.ShieldBreak, null, 200f, BossChainTable.Read(csv));
            Assert.AreEqual(0.02f, chain.beats[0].start, 1e-4f, "들기 시작을 적었으면 그 자리");
            Assert.AreEqual(0.245f, chain.beats[0].end, 1e-4f, "다음 일격의 들기 시작이 이 일격의 끝");
            Assert.AreEqual(0.495f, chain.beats[2].ready, 1e-4f);
            Assert.AreEqual(0.695f, chain.beats[2].holdUntil, 1e-4f);
            Assert.AreEqual(0.945f, chain.beats[2].end, 1e-4f, "거두기 끝을 적었으면 그 자리");
            Assert.AreEqual(GruntAttack.BigSlam, chain.beats[2].attack);
            Assert.Less(chain.beats[2].holdSpeed, chain.beats[0].holdSpeed, "모아 베기는 버티는 구간을 더 천천히 늘여 튼다");
        }

        [Test]
        public void 닿는_순간이_빈_일격부터는_토막을_만들지_않는다()
        {
            string csv = Head + "ST_1.fbx,좌우 베기,1,60,,10,20,,,,,\nST_1.fbx,좌우 베기,2,60,,35,,,,,,\n";
            var chain = BossChainTable.Build(BossLine.LeftRight, null, 60f, BossChainTable.Read(csv));
            Assert.IsNotNull(chain.beats[0]);
            Assert.IsNull(chain.beats[1]);
        }

        /// <summary>보스가 그 줄을 끝까지 치며 예고를 시작한 공격들(로봇은 맞는 쪽으로 막는다).</summary>
        static GruntAttack[] Played(BossLine line)
        {
            var robot = new Vector3(0f, 0f, 65f);
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.evade = 0f;
            var g = new GruntDuel(robot + Vector3.forward * 22f, spec, null, true);
            g.Tick(Dt, robot, false, PilotSide.Left);
            g.ForceLine(line, false);
            int patterns = g.Patterns;
            var seen = new List<GruntAttack>();
            for (float t = 0f; t < 80f && g.Patterns == patterns; t += Dt)
            {
                g.Tick(Dt, robot, true, g.Side);
                foreach (var e in g.Events)
                    if (e.Kind == GruntEventKind.TelegraphStarted && g.Patterns == patterns) seen.Add(e.Attack);
            }
            return seen.ToArray();
        }

        [Test]
        public void 줄_파일의_일격_차례가_보스가_치는_줄과_같다()
        {
            foreach (var line in new[] { BossLine.LeftRight, BossLine.PushCut, BossLine.Offbeat, BossLine.ShieldBreak, BossLine.SweepEnd, BossLine.Flurry })
            {
                var want = BossChainTable.BeatsOf(line);
                var got = Played(line);
                Assert.AreEqual(want.Length, got.Length, line + " 일격 수");
                for (int i = 0; i < want.Length; i++)
                {
                    // 난무의 끝은 모아 베기 아니면 회전 베기다(그때는 낱 동작으로 튼다).
                    if (line == BossLine.Flurry && i == want.Length - 1 && got[i] == GruntAttack.Sweep) continue;
                    Assert.AreEqual(want[i], got[i], $"{line} {i + 1}째");
                }
            }
        }

        [Test]
        public void 다_든_뒤_버티는_구간의_끝을_대검_끝이_다시_움직이는_곳으로_잰다()
        {
            // 크게 내리찍기(GS_casting_1): 머리 위로 치켜들고(0.15) 버티다가(0.30까지, 의뢰서의 참고값) 대검을 머리 뒤로 넘겨(0.30~0.40) 땅까지 내리찍는다(0.5).
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx");
            var clip = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/_Anseong/Art/BossMecha/Motions/GS_casting_1.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            if (asset == null || clip == null) Assert.Ignore("보스 모델이나 동작 파일이 없다");
            var model = Object.Instantiate(asset);
            try
            {
                var animator = model.GetComponent<Animator>();
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var bones = model.GetComponentsInChildren<Transform>(true);
                var blade = hand.InverseTransformDirection(bones.First(t => t.name.StartsWith("middle1_base_r")).position - bones.First(t => t.name.StartsWith("pinky1_base_r")).position).normalized;
                float strike = BossChainTable.StrikeStart(model, hand, blade, 20f, clip, 0.15f, 0.5f);
                Assert.That(strike, Is.InRange(0.26f, 0.32f), "버티다가 대검을 머리 뒤로 넘기기 시작하는 자리");
            }
            finally { Object.DestroyImmediate(model); }
        }

        static BossMotion.Chain Offbeat(AnimationClip clip) => new BossMotion.Chain
        {
            line = BossLine.Offbeat, clip = clip,
            beats = new[]
            {
                new BossMotion.ChainBeat { attack = GruntAttack.Slam, start = 0f, ready = 0.2f, hit = 0.3f, end = 0.4f },
                new BossMotion.ChainBeat { attack = GruntAttack.Swing, start = 0.4f, ready = 0.5f, hit = 0.6f, end = 0.7f },
                new BossMotion.ChainBeat { attack = GruntAttack.Slam, start = 0.7f, ready = 0.8f, hit = 0.9f, end = 1f },
            },
        };

        [Test]
        public void 지금_일격이_그_줄의_표와_같을_때만_줄_파일을_쓴다()
        {
            var clip = new AnimationClip();
            var chains = new[] { Offbeat(clip) };
            Assert.IsTrue(BossMotion.PickChainBeat(chains, BossLine.Offbeat, 2, GruntAttack.Swing, out int c, out int b));
            Assert.AreEqual(0, c); Assert.AreEqual(1, b);
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.Offbeat, 2, GruntAttack.Kick, out _, out _), "갈린 일격은 낱 동작으로");
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.Offbeat, 4, GruntAttack.Slam, out _, out _), "표보다 많은 일격");
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.Offbeat, 0, GruntAttack.Slam, out _, out _), "아직 자세를 잡는 중");
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.LeftRight, 1, GruntAttack.Slam, out _, out _), "줄 파일이 없는 줄");
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.None, 1, GruntAttack.Slam, out _, out _), "줄이 아닌 공격");
            chains[0].clip = null;
            Assert.IsFalse(BossMotion.PickChainBeat(chains, BossLine.Offbeat, 1, GruntAttack.Slam, out _, out _), "동작이 없는 줄 파일");
            Object.DestroyImmediate(clip);
        }

        [Test]
        public void 닿아서_되돌아갔으면_다음_토막의_시작으로_건너가고_아니면_그대로_잇는다()
        {
            var ch = Offbeat(null);
            Assert.AreEqual(-1f, BossMotion.ChainRejoin(ch.beats[0], ch.beats[1], 0.35f), "거두는 중: 그대로 이어 든다");
            Assert.AreEqual(-1f, BossMotion.ChainRejoin(ch.beats[0], ch.beats[1], 0.5f), "다 든 자리");
            Assert.AreEqual(0.4f, BossMotion.ChainRejoin(ch.beats[0], ch.beats[1], 0.25f), 1e-4f, "막혀 온 길로 되돌아갔다: 이어 틀면 방금 친 일격을 다시 지나간다");
            Assert.AreEqual(0.4f, BossMotion.ChainRejoin(ch.beats[0], ch.beats[1], 0.55f), 1e-4f, "다음 일격을 다 든 자리를 지났다");
            Assert.AreEqual(-1f, BossMotion.ChainRejoin(null, ch.beats[0], 0f), "첫 일격");
        }

        static AnimationClip Clip(string name, float seconds)
        {
            var clip = new AnimationClip { name = name };
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, seconds, 1f));
            return clip;
        }

        /// <summary>단계 하나를 seconds 동안 보인다. impact는 그 단계가 시작할 때 닿기까지 남은 초(예고 중일 때).</summary>
        static List<(AnimationClip clip, float at)> Show(BossMotion m, SkirmishState st, SkirmishSettings s, GruntStep step, float seconds, float impact = 0f)
        {
            var seen = new List<(AnimationClip, float)>();
            st.gruntStep = step;
            for (float t = 0f; t < seconds - 1e-4f; t += Dt)
            {
                st.gruntTimer = seconds - t;
                st.gruntImpactIn = impact > 0f ? impact - t : 0f;
                m.Show(st, s, Dt);
                seen.Add((m.ShownClip, m.ShownAt));
            }
            return seen;
        }

        [Test]
        public void 일격_사이에_서_있기로_돌아가지_않고_줄_파일을_이어_틀고_갈린_일격은_낱_동작으로_튼다()
        {
            var go = new GameObject("Boss chain test");
            var clips = new List<AnimationClip>();
            try
            {
                var idle = Clip("idle", 2f); var st3 = Clip("ST_3", 4f); var kick = Clip("kick", 1.5f);
                clips.AddRange(new[] { idle, st3, kick });
                var animator = go.AddComponent<Animator>();
                var m = go.AddComponent<BossMotion>();
                m.Bind(animator, null, Vector3.forward, Vector3.up, null, 20f);
                m.idle = idle;
                m.kick = new BossMotion.Move { clip = kick, ready = 0.3f, hit = 0.5f };
                m.chains = new[] { Offbeat(st3) };
                var s = SkirmishSettings.BossAct1();
                var st = new SkirmishState { gruntHp = 100f, gruntPosition = new Vector3(0f, 0f, 22f), gruntLine = BossLine.Offbeat };

                Show(m, st, s, GruntStep.Idle, 0.2f);
                Assert.AreEqual(idle, m.ShownClip);

                // 1째: 내려치기.
                st.gruntBeat = 1; st.gruntAttack = GruntAttack.Slam;
                var rise = Show(m, st, s, GruntStep.Rise, 1f, 1.8f);
                Assert.AreEqual(st3, rise.Last().clip);
                Show(m, st, s, GruntStep.Hold, 0.5f, 0.8f);
                var strike = Show(m, st, s, GruntStep.Strike, 0.3f, 0.3f);
                Assert.AreEqual(st3, strike.Last().clip);
                Assert.AreEqual(0.3f, strike.Last().at, 0.02f, "닿는 순간");
                var recover = Show(m, st, s, GruntStep.Recover, 0.3f);
                // 일격 사이: 서 있기가 아니라 줄 파일을 다음 일격을 드는 쪽으로 이어 튼다.
                var gap = Show(m, st, s, GruntStep.Idle, 0.4f);
                Assert.IsTrue(gap.All(x => x.clip == st3), "일격 사이에도 줄 파일");
                float before = recover.Last().at;
                foreach (var x in gap) { Assert.GreaterOrEqual(x.at, before - 1e-4f, "앞으로만 간다"); before = x.at; }
                Assert.LessOrEqual(gap.Last().at, 0.5f + 1e-4f, "다음 일격을 다 든 자리를 넘지 않는다");
                Assert.Greater(gap.Last().at, recover.Last().at, "멈춰 있지 않다");

                // 2째: 가로 베기. 서 있던 자리에서 그대로 이어 든다(뒤로 튀지 않는다).
                st.gruntBeat = 2; st.gruntAttack = GruntAttack.Swing;
                rise = Show(m, st, s, GruntStep.Rise, 1f, 1.8f);
                Assert.AreEqual(st3, rise[0].clip);
                Assert.GreaterOrEqual(rise[0].at, gap.Last().at - 1e-4f);
                Assert.AreEqual(0.5f, rise.Last().at, 0.01f);
                Show(m, st, s, GruntStep.Hold, 0.5f, 0.8f);
                Show(m, st, s, GruntStep.Strike, 0.3f, 0.3f);
                Show(m, st, s, GruntStep.Recover, 0.3f);
                Show(m, st, s, GruntStep.Idle, 0.3f);

                // 3째가 갈려 다른 공격(발차기)이 오면 낱 동작으로.
                st.gruntBeat = 3; st.gruntAttack = GruntAttack.Kick;
                rise = Show(m, st, s, GruntStep.Rise, 1f, 1.8f);
                Assert.AreEqual(kick, rise.Last().clip);
                Show(m, st, s, GruntStep.Hold, 0.5f, 0.8f);
                Show(m, st, s, GruntStep.Strike, 0.3f, 0.3f);
                Show(m, st, s, GruntStep.Recover, 0.3f);
                // 줄의 끝: 서 있기로.
                gap = Show(m, st, s, GruntStep.Idle, 0.3f);
                Assert.AreEqual(idle, gap.Last().clip);
            }
            finally
            {
                Object.DestroyImmediate(go);
                foreach (var c in clips) Object.DestroyImmediate(c);
            }
        }

        [Test]
        public void 줄의_마지막_일격을_거두면_서_있기로_돌아간다()
        {
            var go = new GameObject("Boss chain end test");
            var clips = new List<AnimationClip>();
            try
            {
                var idle = Clip("idle", 2f); var st1 = Clip("ST_1", 3f);
                clips.AddRange(new[] { idle, st1 });
                var animator = go.AddComponent<Animator>();
                var m = go.AddComponent<BossMotion>();
                m.Bind(animator, null, Vector3.forward, Vector3.up, null, 20f);
                m.idle = idle;
                m.chains = new[]
                {
                    new BossMotion.Chain
                    {
                        line = BossLine.LeftRight, clip = st1,
                        beats = new[]
                        {
                            new BossMotion.ChainBeat { attack = GruntAttack.Slam, start = 0f, ready = 0.2f, hit = 0.3f, end = 0.45f },
                            new BossMotion.ChainBeat { attack = GruntAttack.Swing, start = 0.45f, ready = 0.6f, hit = 0.7f, end = 1f },
                        },
                    },
                };
                var s = SkirmishSettings.BossAct1();
                var st = new SkirmishState { gruntHp = 100f, gruntPosition = new Vector3(0f, 0f, 22f), gruntLine = BossLine.LeftRight };
                // 첫 일격이 딱 맞춰 막혀 튕겨나면(틈) 줄은 끊긴다: 그 뒤 서 있는 단계에서 줄 파일을 잇지 않는다.
                st.gruntBeat = 1; st.gruntAttack = GruntAttack.Slam;
                Show(m, st, s, GruntStep.Rise, 1f, 1.8f);
                Show(m, st, s, GruntStep.Hold, 0.5f, 0.8f);
                Show(m, st, s, GruntStep.Strike, 0.3f, 0.3f);
                Show(m, st, s, GruntStep.Stagger, 1f);
                Assert.AreEqual(idle, Show(m, st, s, GruntStep.Idle, 0.3f).Last().clip);
                // 끝까지 친 줄.
                for (int beat = 1; beat <= 2; beat++)
                {
                    st.gruntBeat = (byte)beat; st.gruntAttack = beat == 1 ? GruntAttack.Slam : GruntAttack.Swing;
                    Show(m, st, s, GruntStep.Rise, 1f, 1.8f);
                    Show(m, st, s, GruntStep.Hold, 0.5f, 0.8f);
                    Show(m, st, s, GruntStep.Strike, 0.3f, 0.3f);
                    Show(m, st, s, GruntStep.Recover, beat == 1 ? 0.3f : 1.5f);
                    if (beat == 1) Assert.AreEqual(st1, Show(m, st, s, GruntStep.Idle, 0.3f).Last().clip);
                }
                Assert.AreEqual(idle, Show(m, st, s, GruntStep.Idle, 0.3f).Last().clip, "마지막 일격 뒤에는 서 있기");
            }
            finally
            {
                Object.DestroyImmediate(go);
                foreach (var c in clips) Object.DestroyImmediate(c);
            }
        }

        [Test]
        public void 줄_파일의_박자가_있으면_그대로_들고_치고_거두며_일격_사이에_서_있지_않는다()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.evade = 0f;
            spec.chainTimes = new[]
            {
                new ChainBeatTime { line = BossLine.LeftRight, beat = 1, attack = GruntAttack.Slam, rise = 1.2f, hold = 0f, strike = 0.3f, recover = 0.5f },
                new ChainBeatTime { line = BossLine.LeftRight, beat = 2, attack = GruntAttack.Swing, rise = 0.9f, hold = 0.2f, strike = 0.3f, recover = 1f },
            };
            var robot = new Vector3(0f, 0f, 65f);
            var g = new GruntDuel(robot + Vector3.forward * 22f, spec, null, true);
            g.Tick(Dt, robot, false, PilotSide.Left);
            g.ForceLine(BossLine.LeftRight);
            // 일격마다 단계가 몇 초였는지 모은다(로봇은 제자리에서 맞는 쪽으로 막는다).
            var spans = new List<(int beat, GruntStep step, float seconds)>();
            var last = g.Step; int lastBeat = g.BeatIndex; float since = 0f;
            for (float t = 0f; t < 20f; t += Dt)
            {
                g.Tick(Dt, robot, true, g.Side);
                since += Dt;
                if (g.Step == last && g.BeatIndex == lastBeat) continue;
                spans.Add((lastBeat, last, since));
                // 둘째 일격을 다 치면(막혀 거두든 튕겨나든) 그 줄은 끝이다.
                bool done = lastBeat == 2 && last == GruntStep.Strike;
                since = 0f; last = g.Step; lastBeat = g.BeatIndex;
                if (done) break;
            }
            float Span(int beat, GruntStep step) => spans.Where(x => x.beat == beat && x.step == step).Sum(x => x.seconds);
            string seen = string.Join(", ", spans.Select(x => $"{x.beat}째 {x.step} {x.seconds:0.00}"));
            // 줄 파일의 박자에도 보스의 빠르기(Tempo, 크면 느리다)는 곱한다. 화면은 규칙의 단계 시간에 맞춰 줄 파일을 트므로 그만큼 느리게 튼다.
            float k = g.Tempo;
            Assert.AreEqual(1.2f * k, Span(1, GruntStep.Rise), 0.05f, "1째 들기: " + seen);
            Assert.AreEqual(0f, Span(1, GruntStep.Hold), 0.03f, "1째 버팀 없음: " + seen);
            Assert.AreEqual(0.3f * k, Span(1, GruntStep.Strike), 0.05f, "1째 치기: " + seen);
            Assert.AreEqual(0.5f * k, Span(1, GruntStep.Recover), 0.05f, "1째 거두기: " + seen);
            Assert.Less(Span(1, GruntStep.Idle), 0.03f, "일격 사이에 서 있지 않는다(`–`): " + seen);
            Assert.AreEqual(0.9f * k, Span(2, GruntStep.Rise), 0.05f, "2째 들기: " + seen);
            Assert.AreEqual(0.2f * k, Span(2, GruntStep.Hold), 0.05f, "2째 버팀: " + seen);
            Assert.AreEqual(0.3f * k, Span(2, GruntStep.Strike), 0.05f, "2째 치기: " + seen);
        }

        [Test]
        public void 한_손_판의_왼팔은_들_때_내밀고_나갈_때_접거나_당기고_거둘_때_풀린다()
        {
            // 패턴 1 둘째 일격(ST_1, 가로 베기)의 토막: 시작 0.46, 다 듦 0.68, 닿음 0.77, 끝 1.
            const float start = 0.46f, ready = 0.68f, hit = 0.77f, end = 1f;
            void At(float u, out float w, out float s, out float wp, out float sp) => BossMotion.CounterPhase(u, start, ready, ready, hit, end, out w, out s, out wp, out sp);

            At(0.40f, out var w, out var s, out _, out _);
            Assert.AreEqual(0f, w + s, 1e-4f, "토막 앞에서는 대기 자세");
            At(0.57f, out w, out s, out var wp, out _);
            Assert.That(w > 0.2f && w < 0.8f && s == 0f, $"드는 중간: 반쯤 내밀었다(내밂 {w}, 접음 {s})");
            Assert.AreEqual(w, wp, 1e-4f, "내미는 구간도 드는 만큼 튼다");
            At(ready, out w, out s, out _, out _);
            Assert.AreEqual(1f, w, 1e-4f, "다 들었을 때 다 내밀었다");
            At((ready + hit) * 0.5f, out w, out s, out _, out var sp);
            Assert.AreEqual(1f, w + s, 1e-4f, "나가는 동안 내민 팔이 접히는 팔로 넘어간다");
            Assert.That(s > 0.3f && sp > 0.3f, $"나가는 중간: 접고 있다({s})");
            At(hit, out w, out s, out _, out sp);
            Assert.AreEqual(1f, s, 1e-4f, "닿을 때 다 접었다");
            Assert.AreEqual(0f, w, 1e-4f);
            At(0.999f, out w, out s, out _, out sp);
            Assert.That(s < 0.01f && sp == 1f, $"거두고 나면 대기 자세로(접음 {s})");

            // 버티는 구간(줄 파일 속 '…')이 있으면 그동안은 내민 채로, 버팀이 끝난 뒤부터 접는다.
            BossMotion.CounterPhase(0.72f, start, ready, 0.74f, hit, end, out w, out s, out _, out _);
            Assert.AreEqual(1f, w, 1e-4f, "버티는 동안은 내민 채");
            Assert.AreEqual(0f, s, 1e-4f);
        }

        [Test]
        public void 한_손_판의_왼팔은_가로_베기에_접고_내려치기에_당기고_발차기에_내민다()
        {
            Assert.AreEqual(BossMotion.ArmCounter.Tuck, BossMotion.CounterOf(GruntAttack.Swing));
            Assert.AreEqual(BossMotion.ArmCounter.Pull, BossMotion.CounterOf(GruntAttack.Slam));
            Assert.AreEqual(BossMotion.ArmCounter.Pull, BossMotion.CounterOf(GruntAttack.Backhand), "반대쪽 가로 베기는 팔을 벌린다(뒤로)");
            Assert.AreEqual(BossMotion.ArmCounter.Reach, BossMotion.CounterOf(GruntAttack.Kick));
            Assert.AreEqual(BossMotion.ArmCounter.None, BossMotion.CounterOf(GruntAttack.Shot), "포를 쏠 때는 왼팔이 제 일을 한다");
        }
    }
}
