using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>새 보스전의 이번 프레임을 기존 전투 믹서에 전달한다. 판정이나 전투 시간은 바꾸지 않는다.</summary>
    public sealed class FoundrySoundFrame
    {
        public readonly SkirmishState State = new SkirmishState { epoch = -2, stage = SceneStage.Fight, gruntIndex = 0 };
        public readonly List<SkirmishEvent> Events = new List<SkirmishEvent>(8);
        int serial = -1;
        float lastTime;
        bool armed, secondAct;
        internal bool Ignition { get; private set; }

        public void Read(FoundryDuel duel, FoundryDuel.Timing timing, Vector3 pilot, Vector3 boss, bool dashed)
        {
            Events.Clear();
            if (serial != duel.Serial) { serial = duel.Serial; lastTime = -1f; }
            bool Crossed(float t) => lastTime < t && duel.Time >= t;
            var st = State;
            st.phase = duel.Finished ? SkirmishPhase.Cleared : SkirmishPhase.Fighting;
            st.mech = pilot;
            st.gruntPosition = boss;
            st.gruntHp = duel.Health;
            st.fistChain = duel.PunchCount;
            st.heavyHit = duel.PunchCount == 3;
            bool ranged = duel.Clip == "ranged", fall = duel.Clip == "fall";
            bool clash = duel.Clip == "break";
            st.act = duel.Act - 1;
            st.swordBroken = duel.Act == 2 || (clash && duel.ReleaseAge >= 0f);
            st.gruntStep = duel.Clip == "walk" ? GruntStep.Approach :
                !ranged && duel.NextHit <= .36f ? GruntStep.Strike : GruntStep.Idle;
            st.gruntAttack = duel.Clip == "jump" ? GruntAttack.JumpSlam :
                duel.Clip == "lunge" ? GruntAttack.Thrust : GruntAttack.Swing;
            st.finale = fall ? FinaleStep.Blow : duel.VRArmed ? FinaleStep.Armed :
                duel.Finishing ? FinaleStep.Charge : FinaleStep.None;
            st.finaleProgress = Mathf.Clamp01(duel.FinishTime / FoundryDuel.FinishCharge);

            Vector3 source = boss + Vector3.up * 24f;
            Vector3 seat = pilot + Vector3.up * 28f;
            void Cue(SkirmishEventKind kind, Vector3 target, int id = 0) =>
                Events.Add(new SkirmishEvent { Kind = kind, Id = id, From = source, To = target });
            if (dashed) Cue(SkirmishEventKind.MechDashed, seat);
            if (ranged && Crossed(FoundryDuel.ShotStart)) Cue(SkirmishEventKind.BossCannonFired, seat);
            if (duel.Blocked) Cue(ranged ? SkirmishEventKind.ShellBlocked : SkirmishEventKind.GruntBlocked, seat, (int)st.gruntAttack);
            if (duel.Struck) Cue(SkirmishEventKind.MechHit, seat);
            if (duel.Whiffed) Cue(ranged ? SkirmishEventKind.ShellMissed : SkirmishEventKind.GruntWhiffed, pilot);
            if (duel.Countered) Cue(fall ? SkirmishEventKind.FinaleBlow : SkirmishEventKind.PunchHit, source);
            if (duel.Glanced) Cue(SkirmishEventKind.PunchBounced, source);
            if (duel.VRArmed && !armed) Cue(SkirmishEventKind.DualChargeReady, seat);
            Ignition = (duel.LowBoost && Crossed(.18f)) ||
                (clash && duel.Extended && Crossed(FoundryDuel.ReturnStart));
            if (duel.Clip == "boost" && Crossed(1.74f)) Cue(SkirmishEventKind.BossLanded, boss);
            if (clash)
            {
                if (Crossed(timing.wall)) Cue(SkirmishEventKind.BossCrashed, source);
                if (Crossed(timing.clash)) Cue(SkirmishEventKind.FinaleCaught, seat);
                if (Crossed(timing.snap)) Cue(SkirmishEventKind.SwordBroken, seat);
            }
            if (duel.Act == 2 && !secondAct) Cue(SkirmishEventKind.ActChanged, source);
            if (fall && Crossed(duel.Extended ? 9f : 1.8f)) Cue(SkirmishEventKind.BossBraced, boss, 1);
            if (fall && Crossed(duel.Extended ? 11.65f : 3.5f)) Cue(SkirmishEventKind.GruntDown, boss);
            secondAct = duel.Act == 2;
            armed = duel.VRArmed;
            lastTime = duel.Time;
        }

    }
}
