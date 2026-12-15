using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    // 한 프레임의 두 손을 함께 읽는다. 일반 펀치의 공용 쿨다운이나 타격 번호를 사용하지 않는다.
    [System.Flags]
    public enum FinishPose : byte
    {
        Lost = 0, Tracking = 1, LeftBack = 2, RightBack = 4, LeftOut = 8, RightOut = 16, Held = 32,
        Ready = Tracking | Held | LeftBack | RightBack,
        Extended = Tracking | Held | LeftOut | RightOut
    }

    public static class DualStrike
    {
        public const float ChargeSeconds = 1.7f, PairSeconds = 0.38f;
        public const float Stop = 0.20f, Land = 1.38f, Crash = 2.05f, End = 3.15f;
        public static FinishPose Hand(bool left, Vector3 point, ArmCalibration arm)
        {
            // 눈 기준으로 보정 때 저장한 가드와 전방 끝 사이의 거리를 양팔마다 따로 쓴다.
            // 아래로 늘어뜨린 손, 몸을 옆으로 벌린 자세로는 충전하거나 발사할 수 없다.
            float reach = arm.IsComplete ? arm.ReachPoint.z : 0.58f;
            float back = arm.IsComplete ? Mathf.Min(arm.Guard.z, reach * .65f) : .22f;
            float side = left ? -point.x : point.x;
            if (side < -.09f || side > .58f || point.y < -.52f || point.y > .18f || point.z < -.08f)
                return 0;
            if (point.z <= Mathf.Lerp(back, reach, .26f))
                return left ? FinishPose.LeftBack : FinishPose.RightBack;
            if (point.z >= Mathf.Lerp(back, reach, .74f))
                return left ? FinishPose.LeftOut : FinishPose.RightOut;
            return 0;
        }

        public static bool Guard(bool exhibition, bool trigger, bool grip) => exhibition ? grip : trigger;
        public static bool LeftStrike(bool fists, bool trigger, bool guard) => fists && trigger && !guard;
    }

    public sealed partial class GruntDuel
    {
        // 마무리 이동은 걷기 경계 밖까지 간다. 마지막에 일반 사망 넉백을 또 더하지 않는다.
        internal void FinalePosition(Vector3 at) => Position = at;
    }

    public sealed partial class SkirmishSession
    {
        bool ChargedFinish => Settings.Exhibition && State.gruntIndex >= 0 && Settings.grunts[State.gruntIndex].finale;
        float FinishThreshold => grunt.MaxHp * .05f;
        float strikeWindow;
        Vector3 finishFrom, finishTarget, crashPoint;
        bool hitStructure;

        void BeginLastAttack()
        {
            var st = State;
            slide = default;
            st.sliding = false;
            dashLeft = 0f;
            mechVelocity = Vector3.zero;
            st.shells.Clear();
            st.weakTimer = st.lockProgress = 0f;
            st.lockTarget = -1;
            grunt.Halt();
            finishFrom = grunt.Position;
            var away = SkirmishMath.Flat(finishFrom - st.mech);
            if (away == Vector3.zero) away = Quaternion.Euler(0f, Settings.mechYaw, 0f) * Vector3.forward;
            finishTarget = st.mech + away * Mathf.Clamp(Settings.fistCounterDistance, 14f, 20f);
            finishTarget.y = finishFrom.y;
            FinaleNext(FinaleStep.Raise, SkirmishEventKind.FinaleStarted);
        }

        void Launch()
        {
            var st = State;
            finishFrom = grunt.Position;
            Vector3 away = SkirmishMath.Flat(finishFrom - st.mech);
            finishTarget = finishFrom + away * 68f;
            hitStructure = false;
            // 시야 안에서 실제로 무너질 수 있는 벽을 찾는다. 탁 트인 곳이면 그대로 땅을 긁는다.
            for (int i = 0; i < 17 && ArenaWreck.Ray != null; i++)
            {
                float angle = ((i+1)/2) * (i%2 == 0 ? -4f : 4f);
                var axis = Quaternion.Euler(0f, angle, 0f) * away;
                float nearest = 90f;
                for (int j = 0; j < 4; j++)
                {
                    var p = finishFrom + Vector3.up * (5f + 4f*j);
                    float d = ArenaWreck.Distance(p, axis, nearest);
                    if (d <= 0f || d > nearest) continue;
                    nearest = d;
                    crashPoint = p + d * axis;
                }
                if (nearest < 34f || nearest >= 90f) continue;
                finishTarget = finishFrom + (nearest - 5f) * axis;
                hitStructure = true;
                break;
            }
            grunt.ForceHp(0f);
            st.slowMotion = DualStrike.Stop;
            FinaleNext(FinaleStep.Blow, SkirmishEventKind.FinaleBlow);
        }

        void LaunchStep()
        {
            var st = State;
            float t = finaleWait;
            float u = Mathf.InverseLerp(DualStrike.Stop, DualStrike.Land, t);
            float slideTime = Mathf.InverseLerp(DualStrike.Land, DualStrike.Crash, t);
            float travel = .68f * u + .32f * slideTime * (1.4f - .4f * slideTime);
            var at = Vector3.Lerp(finishFrom, finishTarget, travel) + Vector3.up * (4f * 10f * u * (1f-u));
            grunt.FinalePosition(at);
            st.finaleProgress = Mathf.Clamp01(t / DualStrike.End);
            if (t >= DualStrike.Land && t - real < DualStrike.Land)
                Emit(SkirmishEventKind.BossLanded, 0, finishFrom, at);
            if (t >= DualStrike.Crash && t - real < DualStrike.Crash)
                Emit(SkirmishEventKind.BossCrashed, hitStructure ? 1 : 0, finishFrom, hitStructure ? crashPoint : at);
            if (t < DualStrike.End) return;
            grunt.Fall();
            grunt.FinalePosition(finishTarget);
            actEnded = true;
            st.gruntsDown++;
            var center = finishTarget + Vector3.up * 12f;
            Emit(SkirmishEventKind.GruntDown, st.gruntIndex, center, center);
        }

        bool DualFinish()
        {
            var st = State;
            if (st.finale == FinaleStep.None)
            {
                if (grunt.Hp > FinishThreshold) return false;
                var acts = Settings.grunts[st.gruntIndex].acts;
                if (acts != null && st.act < acts.Length) return false;
                BeginLastAttack();
            }
            finaleWait += real;
            st.finishPose = mech.finishPose;
            switch (st.finale)
            {
                case FinaleStep.Raise:
                    float u = Mathf.Clamp01(finaleWait / Mathf.Max(.1f, Settings.finaleRaiseSeconds));
                    grunt.FinalePosition(Vector3.Lerp(finishFrom, finishTarget, Mathf.SmoothStep(0f, 1f, u)));
                    if (u >= 1f) { st.finale = FinaleStep.Catch; finaleWait = 0f; }
                    break;
                case FinaleStep.Catch:
                    // 대검이 내려오면 방패로 받아낸다. 처음 놓쳐도 입력을 기다리며 피해를 주지 않는다.
                    st.finaleProgress = mech.guard && finaleWait > .65f
                        ? Mathf.Clamp01(st.finaleProgress + real / Mathf.Max(.1f, Settings.finaleCatchHold)) : 0f;
                    if (st.finaleProgress >= 1f)
                    {
                        st.statBlocks++;
                        st.swordBroken = true;
                        st.guarding = st.shieldOpen = false;
                        FinaleNext(FinaleStep.Charge, SkirmishEventKind.FinaleCaught);
                    }
                    break;
                case FinaleStep.Charge:
                    st.finaleProgress = mech.finishPose == FinishPose.Ready
                        ? Mathf.Clamp01(st.finaleProgress + real / DualStrike.ChargeSeconds) : 0f;
                    if (st.finaleProgress >= 1f)
                    {
                        strikeWindow = 0f;
                        FinaleNext(FinaleStep.Armed, SkirmishEventKind.DualChargeReady);
                        st.finaleProgress = 1f;
                    }
                    break;
                case FinaleStep.Armed:
                    bool held = (mech.finishPose & (FinishPose.Tracking | FinishPose.Held)) == (FinishPose.Tracking | FinishPose.Held);
                    if ((mech.finishPose & (FinishPose.LeftOut | FinishPose.RightOut)) != 0 || strikeWindow > 0f)
                        strikeWindow += real;
                    if (!held || strikeWindow > DualStrike.PairSeconds)
                    {
                        st.finale = FinaleStep.Charge;
                        st.finaleProgress = 0f;
                        finaleWait = 0f;
                    }
                    else if (mech.finishPose == FinishPose.Extended) Launch();
                    break;
                case FinaleStep.Blow:
                    LaunchStep();
                    break;
            }
            CopyGrunt();
            st.weakPoint = FinaleChest;
            st.heavyHit = st.bossDriven = false;
            st.fistChain = st.pursuit = 0;
            return true;
        }
    }
}
