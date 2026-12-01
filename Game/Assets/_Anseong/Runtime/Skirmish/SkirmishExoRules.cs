using Anseong.Haptics;
using Anseong.Pilot;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스전에서 일어난 일 하나 → 그 팔의 포스피드백 장치에 보낼 명령 한 줄(순수). 보낼 것이 없으면 null.
    /// 오른팔 = 검·주먹, 왼팔 = 방패. 장치는 팔을 펼 때 막는 쪽으로만 힘을 낸다.
    /// 세기와 시간은 <see cref="ExoCueSettings"/>의 임시값이다(실물로 잰 값이 아니다).
    /// </summary>
    public static class SkirmishExoRules
    {
        public static string CommandFor(SkirmishEventKind kind, PilotSide arm, ExoCueSettings s)
        {
            switch (kind)
            {
                // 벤 것·친 것이 들어감: 오른팔이 짧게 막힌다.
                case SkirmishEventKind.PunchHit:
                    return arm == PilotSide.Right ? ExoProtocol.Resist(s.hitStrength, s.hitMs) : null;
                // 틈 밖이라 튕김: 더 세고 길게 막힌다.
                case SkirmishEventKind.PunchBounced:
                    return arm == PilotSide.Right ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
                // 방패로 받음: 왼팔이 밀린다.
                case SkirmishEventKind.GruntBlocked:
                case SkirmishEventKind.GruntPerfectBlock:
                case SkirmishEventKind.ShellBlocked:
                case SkirmishEventKind.FinaleCaught:
                    return arm == PilotSide.Left ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
                // 못 막고 맞음: 두 팔 짧게.
                case SkirmishEventKind.MechHit:
                    return ExoProtocol.Resist(s.pilotHitStrength, s.pilotHitMs);
                // 싸움이 끊기는 순간에는 바로 푼다.
                case SkirmishEventKind.GruntDown:
                case SkirmishEventKind.Cleared:
                case SkirmishEventKind.Failed:
                case SkirmishEventKind.Rebooting:
                    return ExoProtocol.Release;
                default:
                    return null;
            }
        }

        /// <summary>오른손 휘두르기: 시작하면 끈을 미리 감아 두고(P), 닿지 않고 끝나면 바로 푼다(X).</summary>
        public static string CommandFor(SwingEvent swing, ExoCueSettings s)
        {
            switch (swing)
            {
                case SwingEvent.Started: return s.prepareOnStrike ? ExoProtocol.Prepare(s.strikePrepareMs) : null;
                case SwingEvent.Missed: return s.releaseOnMiss ? ExoProtocol.Release : null;
                default: return null;
            }
        }
    }
}
