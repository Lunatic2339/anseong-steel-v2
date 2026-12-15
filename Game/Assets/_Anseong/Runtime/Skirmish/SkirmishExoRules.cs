using Anseong.Haptics;
using Anseong.Pilot;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스전에서 일어난 일 하나 → 그 팔의 포스피드백 장치에 보낼 명령 한 줄(순수). 보낼 것이 없으면 null.
    /// 오른팔 = 검·주먹, 왼팔 = 방패. 장치는 등의 스풀이 컨트롤러까지 이어진 줄을 감는 스텝모터다(Hardware/exo-stepper/규약.md).
    /// <para>선우 2026-12-14: 칼로 때림·주먹이 맞음·방패로 막음·직접 건물 파괴에 그 팔을 붙잡는다.
    /// 그 밖의 느낌(팔을 펼 때 끌리는 맛, 가드로 돌아올 때 빨리 감기)은 장치가 팔 거리로 알아서 준다.</para>
    /// 시간은 <see cref="ExoCueSettings"/>의 값을 쓰고, 세기는 늘 최대다.
    /// </summary>
    public static class SkirmishExoRules
    {
        /// <summary>딱 맞춰 막았을 때 붙잡는 시간(ms). 그냥 막은 것보다 짧고 또렷하게.</summary>
        public const int PerfectMs = 150;

        static string Max(int ms) => ExoProtocol.Resist(ExoProtocol.MaxStrength, ms);

        /// <summary>같은 팔의 검·손·전완이 여러 조각을 연달아 깨도 마지막 파괴 후 잠시 끊겨야 다시 반응한다.</summary>
        public sealed class BuildingFeedback
        {
            const double QuietSeconds = 0.25;
            readonly double[] next = new double[2];

            // 이미 나간 타격·막기 명령을 더 짧은 건물 충격으로 덮지 않는다.
            public void PrioritizeCombat(PilotSide arm, string command, double now)
            {
                if (ExoProtocol.TryParseResist(command, out _, out int ms))
                    next[(int)arm] = System.Math.Max(next[(int)arm], now + ms * 0.001);
            }

            public string OnBreak(PilotSide arm, SkirmishState state, ExoCueSettings cues, double now)
            {
                if (state.phase != SkirmishPhase.Fighting || state.finale != FinaleStep.None ||
                    (state.stage != SceneStage.Fight && state.stage != SceneStage.None)) return null;
                int i = (int)arm;
                bool ready = now >= next[i];
                next[i] = System.Math.Max(next[i], now + QuietSeconds);
                return ready ? Max(cues.hitMs) : null;
            }
        }

        public static string CommandFor(SkirmishEventKind kind, PilotSide arm, ExoCueSettings s, bool leftPunch = false, bool exhibition = false)
        {
            bool left = arm == PilotSide.Left;
            bool strikingArm = arm == (leftPunch ? PilotSide.Left : PilotSide.Right);
            switch (kind)
            {
                // 실제 타격한 팔만 잡아 준다.
                case SkirmishEventKind.PunchHit:
                    return strikingArm ? Max(s.hitMs) : null;
                case SkirmishEventKind.PunchBounced:
                    return strikingArm ? Max(s.guardMs) : null;
                case SkirmishEventKind.FinaleBlow:
                    // DualFinish.Launch는 두 팔을 함께 내민 경우에만 발생한다.
                    return exhibition || strikingArm ? Max(s.guardMs) : null;
                // 방패로 받음: 왼팔.
                case SkirmishEventKind.GruntBlocked:
                case SkirmishEventKind.ShellBlocked:
                    return left ? Max(s.guardMs) : null;
                // 딱 맞춰 막음(모아 쏜 포탄을 받아친 것 포함): 짧고 또렷하게.
                case SkirmishEventKind.GruntPerfectBlock:
                    return left ? Max(PerfectMs) : null;
                // 마무리에서 마지막 내려베기를 방패로 받아 냄: 장치가 받는 가장 긴 시간.
                case SkirmishEventKind.FinaleCaught:
                    return left ? Max(ExoProtocol.MaxResistMs) : null;
                // 싸움이 끊기는 순간에는 붙잡던 것을 놓는다(장치는 팔을 계속 따라간다).
                case SkirmishEventKind.GruntDown:
                case SkirmishEventKind.Cleared:
                case SkirmishEventKind.Failed:
                case SkirmishEventKind.Rebooting:
                    return ExoProtocol.EndAction;
                default:
                    return null;
            }
        }
    }
}
