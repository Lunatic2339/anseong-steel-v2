using System;
using System.Collections.Generic;
using System.IO;
using Anseong.Skirmish;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>발차기, 방패 깨기, 회전, 난무, 돌진의 실제 접촉 판정을 기록한다. 장면을 저장하지 않는다.</summary>
    public static class BossMotionContacts
    {
        const float Dt = 0.02f;
        const string Output = "Logs/BossBalance15/";
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("배치 검증 전용");
            Directory.CreateDirectory(Output);
            var previous = Environment.GetEnvironmentVariable("BOSS_REVIEW");
            var blend = BossMotion.BlendOutsidePlay;
            try
            {
                Environment.SetEnvironmentVariable("BOSS_REVIEW", "balance-contacts");
                BossMotion.BlendOutsidePlay = true;
                var settings = SkirmishSettings.BossAct1OnMap();
                SkirmishSandboxMenu.Build(settings, true, out var view, out _);
                view.StepPreviewArms = true;
                var motion = UnityEngine.Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
                if (motion == null) throw new InvalidOperationException("보스가 없다");
                int trial = 0;
                var rows = new List<string> { "line,mode,tick,attack,beat,step,verdict,kind,part,x,y,z,hull,clip" };
                foreach (var line in new[] { BossLine.Rush, BossLine.Flurry, BossLine.PushCut, BossLine.ShieldBreak, BossLine.SweepEnd })
                foreach (var fullStance in new[] { false, true })
                foreach (var mode in new[] { "open", "guard", "parry", "guardAfterRush", "parryAfterRush" })
                {
                    if (line != BossLine.Rush && mode.EndsWith("AfterRush")) continue;
                    if (fullStance && GruntDuel.StanceOf(line) == BossStance.Mid) continue;
                    string run = fullStance ? mode + "Full" : mode;
                    var custom = SkirmishSettings.BossAct1OnMap();
                    custom.droneEvery = 0f;
                    for (int g = 0; g < custom.grunts.Length && g < settings.grunts.Length; g++)
                        if (custom.grunts[g].spec != null && settings.grunts[g].spec != null)
                            custom.grunts[g].spec.chainTimes = settings.grunts[g].spec.chainTimes;
                    var session = new SkirmishSession(custom);
                    // 같은 화면을 재사용하므로 매 시험마다 새 epoch로 이전 팔과 접촉 기록을 끊는다.
                    for (int i = 0; i <= trial; i++) session.Reset();
                    trial++;
                    session.SetReady(true, true);
                    var aim = Vector3.forward;
                    void Tick(int tick)
                    {
                        var state = session.State;
                        var action = state.gruntAttack;
                        var step = state.gruntStep;
                        int beat = state.gruntBeat;
                        var mech = SkirmishBots.Mech(state, settings);
                        mech.punchDamage = 0f;
                        if (tick >= 0)
                        {
                            mech.move = Vector3.zero;
                            mech.dash = false;
                            mech.guardSide = state.gruntSide;
                            bool ready = step == GruntStep.Rise || step == GruntStep.Hold || step == GruntStep.Strike;
                            mech.guard = ready && (!mode.EndsWith("AfterRush") || action == GruntAttack.TurnCut) &&
                                (mode.StartsWith("guard") || mode.StartsWith("parry") && state.gruntImpactIn <= 0.25f);
                        }
                        if (SkirmishMath.Direction(ref mech.aim)) aim = mech.aim;
                        session.SetMech(mech);
                        session.SetGunner(default);
                        session.ContactRules = custom.contactRules && motion.HitsReady;
                        var touch = motion.TakeTouch();
                        if (session.ContactRules) session.SetBossTouch(touch);
                        session.Tick(Dt);
                        view.Show(session, aim, 0f);
                        if (tick < 0) return;
                        if (!session.ContactRules) throw new InvalidOperationException("접촉 판정이 꺼져 있다");
                        void Note(string verdict, TouchKind kind, string part, Vector3 p) =>
                            rows.Add(FormattableString.Invariant($"{(int)line},{run},{tick},{action},{beat},{step},{verdict},{kind},{part},{p.x:F3},{p.y:F3},{p.z:F3},{state.hull},{motion.Shown}"));
                        if (touch.blade != TouchKind.None && step == GruntStep.Strike)
                            Note("Contact", touch.blade, touch.bladePart, touch.bladePoint);
                        foreach (var e in session.Events)
                        {
                            switch (e.Kind)
                            {
                                case SkirmishEventKind.MechHit:
                                case SkirmishEventKind.GruntBlocked:
                                case SkirmishEventKind.GruntPerfectBlock:
                                case SkirmishEventKind.GruntWhiffed:
                                case SkirmishEventKind.ThrustPassed:
                                    var boss = session.Boss;
                                    Note(e.Kind.ToString(), boss.LastTouch, boss.LastTouchPart, boss.LastTouchPoint);
                                    break;
                            }
                        }
                    }
                    int wait = 0;
                    while (session.State.gruntIndex < 0 || session.State.gruntStep != GruntStep.Idle)
                    {
                        if (++wait > 3000) throw new InvalidOperationException("보스 대기 진입 실패");
                        Tick(-1);
                    }
                    session.ForceBossDocLine(line);
                    // 강제로 줄을 골랐을 때 대기 시간이 짧으면 준비 자세를 생략한다. 연속 사진의 전체 준비 조건도 따로 돌린다.
                    if (fullStance)
                    {
                        var boss = session.Boss;
                        var pause = typeof(GruntDuel).GetField("nextPause", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        var timer = typeof(GruntDuel).GetProperty("Timer");
                        timer.SetValue(boss, (boss.Settings.idleSeconds + (float)pause.GetValue(boss)) * boss.Tempo);
                    }
                    int before = rows.Count;
                    int pattern = session.BossPatterns;
                    for (int tick = 0; tick < 1200; tick++)
                    {
                        Tick(tick);
                        if (session.BossPatterns != pattern || session.State.gruntStep == GruntStep.Stagger && session.BossPlannedLeft == 0) break;
                        if (tick == 1199) throw new InvalidOperationException($"줄이 끝나지 않았다 {line} {run}");
                    }
                    if (rows.Count == before) throw new InvalidOperationException($"기록된 판정 없음 {line} {run}");
                }
                File.WriteAllLines(Output + "contacts.csv", rows);
                Debug.Log($"[BossMotionContacts] {trial} trials, {rows.Count-1} rows");
            }
            finally
            {
                Environment.SetEnvironmentVariable("BOSS_REVIEW", previous);
                BossMotion.BlendOutsidePlay = blend;
            }
        }
    }
}
