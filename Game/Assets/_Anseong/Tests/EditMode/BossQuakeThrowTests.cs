using System.Collections.Generic;
using System.Linq;
using Anseong.Pilot;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    /// <summary>
    /// 땅 울림과 구조물 던지기(2026-12-05).
    /// 땅 울림: 발을 내리밟으면 충격이 땅을 타고 퍼진다. 걸어도 물러나도 닿고, 닿을 때 보스 쪽으로 막고 있으면 버틴다.
    /// 구조물 던지기: 물러나서 던진다. 던진 순간 로봇이 있던 자리에 떨어진다. 그 자리를 벗어나거나, 가까이 왔을 때 검을 휘둘러 쳐서 떨어뜨린다. 막으면 절반.
    /// </summary>
    public class BossQuakeThrowTests
    {
        const float Dt = 0.02f;

        static SkirmishSession Fight()
        {
            var settings = SkirmishSettings.BossAct1OnMap();
            var spec = settings.grunts[0].spec;
            spec.toughness = 1f; spec.firstTimeScale = 1f; spec.lure = 0f; spec.evade = 0f;
            var s = new SkirmishSession(settings) { Solo = true };
            s.SetReady(true, true);
            for (int i = 0; i < 2000 && s.State.gruntStep != GruntStep.Idle; i++) { s.SetMech(default); s.Tick(Dt); }
            Assert.AreEqual(GruntStep.Idle, s.State.gruntStep);
            return s;
        }

        static GruntSpec Spec(SkirmishSession s) => s.Settings.grunts[0].spec;

        /// <summary>그 공격 하나가 나가서 날아가는 것이 다 끝날 때까지 돌린다.</summary>
        static List<SkirmishEvent> One(SkirmishSession s, GruntAttack attack, System.Func<SkirmishState, MechInput> input)
        {
            s.ForceBossPattern(attack);
            var seen = new List<SkirmishEvent>();
            bool sent = false;
            for (int i = 0; i < 3000; i++)
            {
                s.SetMech(input(s.State));
                s.Tick(Dt);
                seen.AddRange(s.Events);
                sent |= s.Events.Any(e => e.Kind == SkirmishEventKind.QuakeStruck || e.Kind == SkirmishEventKind.WreckThrown);
                if (sent && !s.State.shells.Any(x => x.kind == ShellKind.Shockwave || x.kind == ShellKind.Wreck)) break;
            }
            Assert.IsTrue(sent, "공격이 나가지 않음");
            return seen;
        }

        static bool Has(List<SkirmishEvent> seen, SkirmishEventKind kind) => seen.Any(e => e.Kind == kind);
        static MechInput Guard(SkirmishState st) => new MechInput { guard = true, guardDirection = st.gruntPosition - st.mech, guardSide = PilotSide.Right };
        static Vector3 Sideways(SkirmishState st)
        {
            var toward = st.gruntPosition - st.mech; toward.y = 0f;
            return Vector3.Cross(Vector3.up, toward.normalized);
        }

        // ── 땅 울림 ──

        [Test]
        public void 땅_울림은_서_있으면_맞고_충격은_거리만큼_늦게_닿는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            float struckAt = -1f, hitAt = -1f, t = 0f, gap = 0f;
            s.ForceBossPattern(GruntAttack.Quake);
            for (int i = 0; i < 2000 && hitAt < 0f; i++, t += Dt)
            {
                s.SetMech(default);
                s.Tick(Dt);
                foreach (var e in s.Events)
                {
                    if (e.Kind == SkirmishEventKind.QuakeStruck) { struckAt = t; gap = Vector3.Distance(e.From, s.State.mech); }
                    if (e.Kind == SkirmishEventKind.MechHit) hitAt = t;
                }
            }
            Assert.Greater(struckAt, 0f);
            Assert.AreEqual(gap / Spec(s).quakeSpeed, hitAt - struckAt, 0.06f, "충격은 초속 45로 땅을 타고 온다");
            Assert.AreEqual(hull - Spec(s).quakeDamage, s.State.hull, 0.01f);
        }

        [Test]
        public void 땅_울림은_어느_쪽으로든_막고_있으면_버틴다()
        {
            foreach (var side in new[] { PilotSide.Left, PilotSide.Right })
            {
                var s = Fight();
                float hull = s.State.hull;
                var seen = One(s, GruntAttack.Quake, st => new MechInput { guard = true, guardDirection = st.gruntPosition - st.mech, guardSide = side });
                Assert.IsTrue(Has(seen, SkirmishEventKind.ShellBlocked));
                Assert.IsFalse(Has(seen, SkirmishEventKind.MechHit));
                Assert.AreEqual(hull, s.State.hull, 0.01f);
            }
        }

        [Test]
        public void 땅_울림은_걸어도_물러나도_닿는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = One(s, GruntAttack.Quake, st => new MechInput { move = Sideways(st) });
            Assert.IsTrue(Has(seen, SkirmishEventKind.MechHit), "옆으로 걸어도 닿는다");

            s = Fight();
            // 내리밟는 순간에 뒤로 확 빠진다.
            seen = One(s, GruntAttack.Quake, st => new MechInput { dash = st.gruntAttack == GruntAttack.Quake && st.gruntStep == GruntStep.Strike, move = (st.mech - st.gruntPosition).normalized });
            Assert.IsTrue(Has(seen, SkirmishEventKind.MechHit), "뒤로 빠져도 닿는다");
        }

        // ── 구조물 던지기 ──

        [Test]
        public void 구조물은_물러나서_던지고_서_있으면_맞는다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = One(s, GruntAttack.Throw, _ => default);
            var thrown = seen.First(e => e.Kind == SkirmishEventKind.WreckThrown);
            var from = thrown.From; from.y = 0f; var to = thrown.To; to.y = 0f;
            Assert.Greater(Vector3.Distance(from, to), Spec(s).shotDistance - 12f, "멀리 물러나서 던진다");
            Assert.IsTrue(Has(seen, SkirmishEventKind.MechHit));
            Assert.AreEqual(hull - Spec(s).throwDamage, s.State.hull, 0.01f);
        }

        [Test]
        public void 구조물은_높이_떴다가_떨어진다()
        {
            var s = Fight();
            s.ForceBossPattern(GruntAttack.Throw);
            float highest = 0f, flew = 0f;
            bool seenWreck = false;
            for (int i = 0; i < 3000; i++)
            {
                s.SetMech(default);
                s.Tick(Dt);
                var wreck = s.State.shells.FirstOrDefault(x => x.kind == ShellKind.Wreck);
                if (wreck != null) { seenWreck = true; highest = Mathf.Max(highest, wreck.position.y); flew += Dt; }
                else if (seenWreck) break;
            }
            Assert.IsTrue(seenWreck);
            Assert.Greater(highest, 40f, "던진 손(33m)보다 높이 뜬다");
            Assert.AreEqual(Spec(s).throwFlight, flew, 0.1f);
        }

        [Test]
        public void 구조물이_떨어지는_자리를_걸어서_벗어나면_빗나간다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = One(s, GruntAttack.Throw, st => new MechInput { move = st.shells.Any(x => x.kind == ShellKind.Wreck) ? Sideways(st) : Vector3.zero });
            Assert.IsTrue(Has(seen, SkirmishEventKind.ShellMissed));
            Assert.IsFalse(Has(seen, SkirmishEventKind.MechHit));
            Assert.AreEqual(hull, s.State.hull, 0.01f);
        }

        [Test]
        public void 구조물을_막으면_절반이_들어온다()
        {
            var s = Fight();
            float hull = s.State.hull;
            var seen = One(s, GruntAttack.Throw, Guard);
            Assert.IsTrue(Has(seen, SkirmishEventKind.ShellBlocked));
            Assert.AreEqual(hull - Spec(s).throwDamage * 0.5f, s.State.hull, 0.01f);
        }

        [Test]
        public void 구조물이_가까이_왔을_때_검을_휘두르면_쳐서_떨어뜨린다()
        {
            var s = Fight();
            float hull = s.State.hull;
            // 가슴에서 20m 안으로 들어오면 휘두른다.
            var seen = One(s, GruntAttack.Throw, st =>
            {
                var wreck = st.shells.FirstOrDefault(x => x.kind == ShellKind.Wreck);
                bool near = wreck != null && Vector3.Distance(wreck.position, SkirmishSession.Chest(st, s.Settings)) <= 20f;
                return new MechInput { swinging = near };
            });
            Assert.IsTrue(Has(seen, SkirmishEventKind.ShellIntercepted));
            Assert.IsFalse(Has(seen, SkirmishEventKind.MechHit));
            Assert.AreEqual(hull, s.State.hull, 0.01f);

            // 너무 일찍(아직 멀리 있을 때) 휘두르고 그 뒤로 가만히 있으면 맞는다.
            s = Fight();
            bool swung = false;
            seen = One(s, GruntAttack.Throw, st =>
            {
                bool now = !swung && st.shells.Any(x => x.kind == ShellKind.Wreck);
                swung |= now;
                return new MechInput { swinging = now };
            });
            Assert.IsTrue(Has(seen, SkirmishEventKind.MechHit));
        }

        // ── 줄 ──

        static List<List<GruntAttack>> Lines(GruntAttack[] pool, float seconds)
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            spec.firstTimeScale = 1f; spec.recoil = 0f; spec.lure = 0f; spec.evade = 0f;
            var robot = new Vector3(0f, 0f, 65f);
            var g = new GruntDuel(robot + Vector3.forward * 22f, spec, null, true);
            if (pool != null) g.SetAttacks(pool);
            var lines = new List<List<GruntAttack>>();
            int patterns = -1;
            for (float t = 0f; t < seconds; t += Dt)
            {
                g.Tick(Dt, robot, true, g.Side);
                foreach (var e in g.Events)
                {
                    if (e.Kind != GruntEventKind.TelegraphStarted) continue;
                    if (g.Patterns != patterns) { patterns = g.Patterns; lines.Add(new List<GruntAttack>()); }
                    lines[lines.Count - 1].Add(e.Attack);
                }
            }
            return lines;
        }

        [Test]
        public void 땅_울림과_구조물_던지기의_줄은_이막에_풀린다()
        {
            var spec = SkirmishSettings.BossAct1().grunts[0].spec;
            Assert.AreEqual(0.4f, spec.lines.Single(x => x.line == BossLine.Quake).at, 0.001f);
            Assert.AreEqual(0.4f, spec.lines.Single(x => x.line == BossLine.Wreck).at, 0.001f);
            // 공격 목록을 정해 준 확인용 판(줄을 쓰지 않고 목록에서 묶음을 고른다)에서는 포를 쏘고 땅 울림으로 잡는 묶음, 던지고 이어 가는 묶음이 나온다.
            var pool = new[]
            {
                GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Kick, GruntAttack.Sweep, GruntAttack.Slide, GruntAttack.JumpSlam,
                GruntAttack.Shot, GruntAttack.ChargedShot, GruntAttack.Rush, GruntAttack.Quake, GruntAttack.Throw,
            };
            var lines = Lines(pool, 1500f);
            Assert.IsTrue(lines.Any(l => l.Count >= 2 && GruntDuel.IsShot(l[0]) && l.Contains(GruntAttack.Quake)), "포를 쏘고 땅 울림으로 잡는 묶음");
            Assert.IsTrue(lines.Any(l => l[0] == GruntAttack.Throw && l.Count >= 2), "던지고 이어 가는 묶음");
        }
    }
}
