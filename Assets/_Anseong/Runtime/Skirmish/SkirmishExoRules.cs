using Anseong.Haptics;
using Anseong.Pilot;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스전에서 일어난 일 하나 → 그 팔의 포스피드백 장치에 보낼 명령 한 줄(순수). 보낼 것이 없으면 null.
    /// 오른팔 = 검·주먹, 왼팔 = 방패.
    /// 장치는 등에서 어깨를 넘어 전완에 이어진 줄을 모터가 당겨 팔꿈치를 접는다(선우 2026-12-04). 팔을 바깥으로 밀어 주는 힘은 없다.
    /// 그래서 쓸 수 있는 느낌은 둘이다: 받아냄(짧게 확 당김)과 풀림(당기다 놓음). 오래 누르는 당김은 발열 한도를 잰 뒤에 넣는다.
    /// 세기와 시간은 <see cref="ExoCueSettings"/>의 임시값이다(실물로 잰 값이 아니다).
    /// </summary>
    public static class SkirmishExoRules
    {
        /// <summary>딱 맞춰 막았을 때 당기는 시간(ms). 그냥 막은 것보다 짧고 또렷하게.</summary>
        public const int PerfectMs = 150;

        public static string CommandFor(SkirmishEventKind kind, PilotSide arm, ExoCueSettings s)
        {
            bool left = arm == PilotSide.Left, right = arm == PilotSide.Right;
            switch (kind)
            {
                // 벤 것·친 것이 들어감: 오른팔이 짧게 걸린다.
                case SkirmishEventKind.PunchHit:
                    return right ? ExoProtocol.Resist(s.hitStrength, s.hitMs) : null;
                // 틈 밖이라 대검에 튕김: 더 세고 길게 걸린다.
                case SkirmishEventKind.PunchBounced:
                    return right ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
                // 방패로 받음: 왼팔이 몸 쪽으로 밀려 들어온다.
                case SkirmishEventKind.GruntBlocked:
                case SkirmishEventKind.ShellBlocked:
                    return left ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
                // 딱 맞춰 막음(모아 쏜 포탄을 받아친 것 포함): 같은 세기로 짧게.
                case SkirmishEventKind.GruntPerfectBlock:
                    return left ? ExoProtocol.Resist(s.guardStrength, PerfectMs) : null;
                // 마무리에서 마지막 내려베기를 받아 냄: 가장 길게(장치가 받는 가장 긴 시간).
                case SkirmishEventKind.FinaleCaught:
                    return left ? ExoProtocol.Resist(s.guardStrength, ExoProtocol.MaxResistMs) : null;
                // 3막에 들어서며 방패와 검이 부서짐: 그 팔이 세게 걸린다.
                case SkirmishEventKind.ShieldBroken:
                    return left ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
                case SkirmishEventKind.SwordBroken:
                case SkirmishEventKind.FinaleBlow:
                    return right ? ExoProtocol.Resist(s.guardStrength, s.guardMs) : null;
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

        /// <summary>오른손 휘두르기: 시작하면 줄을 미리 감아 두고(P), 닿지 않고 끝나면 바로 푼다(X).</summary>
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
