using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>보스의 공격이 로봇의 무엇에 처음 닿았나.</summary>
    public enum TouchKind : byte
    {
        None,
        /// <summary>로봇의 몸(팔, 다리 포함): 맞았다.</summary>
        Body,
        /// <summary>펴 든 방패: 막았다.</summary>
        Shield,
        /// <summary>로봇의 검. 검으로는 막지 못한다(2026-12-09 선우): 보스가 검을 밀고 들어오고, 그 뒤 방패나 몸에 닿는 것으로 정한다.</summary>
        Sword,
    }

    /// <summary>화면의 판정 상자가 잰 닿음(BossMotion.TakeTouch). 대검(날, 자루)과 다리(발차기)를 따로 적는다.</summary>
    public struct BossTouch
    {
        public TouchKind blade, leg;
        /// <summary>처음 닿은 로봇 상자의 이름(기록용).</summary>
        public string bladePart, legPart;
        /// <summary>처음 닿은 자리(월드). 불꽃과 소리가 여기서 난다.</summary>
        public Vector3 bladePoint, legPoint;
        /// <summary>보스의 대검이나 발이 로봇의 검에 닿았다(밀고 들어온다). blade와 leg는 로봇의 검을 빼고 잰 것이다.</summary>
        public bool sword;
        /// <summary>로봇의 검에 처음 닿은 자리(월드).</summary>
        public Vector3 swordPoint;
        public bool Any => blade != TouchKind.None || leg != TouchKind.None || sword;
    }

    /// <summary>
    /// 닿음 판정(2026-12-06): 근접 공격의 맞음과 막힘을 내려치기가 끝나는 시간이 아니라, 보스의 대검이나 발이 실제로 로봇의 무엇에 닿았는지로 정한다.
    /// 방패에 닿으면 막은 것, 몸에 닿으면 막기를 누르고 있었어도 맞은 것이다. 끝까지 내려쳐도 안 닿았으면 헛친 것이다.
    /// 로봇의 검으로는 막지 못한다(2026-12-09 선우: 검에 닿자마자 보스가 튕겨 나가는 것이 이상하다): 보스가 검을 밀고 들어온다.
    /// 그 뒤 방패나 몸에 닿으면 그것으로 정하고, 끝까지 검만 밀고 들어왔으면 밀린 검째 맞은 것이다.
    /// 쳐내기는 방패로만: 닿기 바로 전(perfectWindow 안)에 막기를 시작했을 때.
    /// 판정 상자는 화면에만 있으므로 화면이 없을 때(시험, 화면 없는 서버)는 켜지 않는다. 그때는 예전대로 시간과 막는 쪽으로 정한다.
    /// </summary>
    public sealed partial class GruntDuel
    {
        /// <summary>화면이 다 내려친 자세를 재어 올 때까지 기다리는 시간(초). 화면은 규칙보다 한 프레임 늦게 잰다.</summary>
        public const float TouchWaitSeconds = 0.06f;

        /// <summary>켜면 근접 공격을 닿음으로 판정한다. 교전 규칙이 매 틱 화면의 판정 상자가 준비됐는지로 맞춘다.</summary>
        public bool ContactRules { get; set; }
        /// <summary>마지막으로 닿음으로 판정한 공격이 무엇에 닿았나(None이면 헛침).</summary>
        public TouchKind LastTouch { get; private set; }
        /// <summary>마지막으로 판정한 닿음이 처음 닿은 로봇 상자(기록용).</summary>
        public string LastTouchPart { get; private set; }
        /// <summary>마지막으로 판정한 닿음의 자리(월드).</summary>
        public Vector3 LastTouchPoint { get; private set; }
        /// <summary>이번 틱의 판정이 실제로 닿은 것으로 났다(사건의 자리를 LastTouchPoint로 쓴다).</summary>
        public bool TouchedNow { get; private set; }

        BossTouch touch;
        float touchWaited;
        bool touchJudging, touchReached, touchPerfect;
        /// <summary>이번 내려치기에서 보스가 로봇의 검을 밀고 들어왔나, 그 자리.</summary>
        bool swordPushed;
        Vector3 swordPushedAt;

        /// <summary>화면이 잰 닿음을 받는다. 다음 Tick에서 쓴다. 여러 번 받으면 처음 닿은 것을 남긴다.</summary>
        public void Touch(BossTouch t)
        {
            if (touch.blade == TouchKind.None && t.blade != TouchKind.None) { touch.blade = t.blade; touch.bladePart = t.bladePart; touch.bladePoint = t.bladePoint; }
            if (touch.leg == TouchKind.None && t.leg != TouchKind.None) { touch.leg = t.leg; touch.legPart = t.legPart; touch.legPoint = t.legPoint; }
            if (!touch.sword && t.sword) { touch.sword = true; touch.swordPoint = t.swordPoint; }
        }

        /// <summary>대검이나 발이 실제로 로봇에 가는 근접 공격. 이것만 닿음으로 판정한다.</summary>
        public static bool ByContact(GruntAttack attack) =>
            attack == GruntAttack.Slam || attack == GruntAttack.Swing || attack == GruntAttack.BigSlam || attack == GruntAttack.Kick
            || attack == GruntAttack.Slide || attack == GruntAttack.LowCut || attack == GruntAttack.Backhand || attack == GruntAttack.TurnCut
            || attack == GruntAttack.Sweep || attack == GruntAttack.JumpSlam || attack == GruntAttack.Thrust || attack == GruntAttack.Rush;

        /// <summary>지금 닿음으로 판정하는 중인가(막 전환의 두 손 내리찍기는 힘겨루기로 따로 간다).</summary>
        bool JudgesByTouch => ContactRules && !Breaker && Step == GruntStep.Strike && ByContact(Attack);

        /// <summary>Tick의 앞에서: 내려치는 동안 닿았으면 그 자리에서 판정한다. 내려치는 단계가 아니면 받은 닿음을 버린다(드는 동안 스친 것은 공격이 아니다).</summary>
        void TouchImpact(bool guarding)
        {
            if (!JudgesByTouch) { touch = default; touchWaited = 0f; swordPushed = false; return; }
            // 로봇의 검에 닿았다: 막지 못하고 밀고 들어온다. 판정은 그 뒤에 닿는 것(방패, 몸)이나 내려치기의 끝으로 미룬다.
            if (touch.sword && !swordPushed) { swordPushed = true; swordPushedAt = touch.swordPoint; }
            touch.sword = false;
            bool kick = Attack == GruntAttack.Kick;
            var kind = kick ? touch.leg : touch.blade;
            if (kind == TouchKind.Sword)
            {
                if (!swordPushed) { swordPushed = true; swordPushedAt = kick ? touch.legPoint : touch.bladePoint; }
                if (kick) touch.leg = TouchKind.None; else touch.blade = TouchKind.None;
                return;
            }
            if (kind == TouchKind.None) return;
            LastTouchPoint = kick ? touch.legPoint : touch.bladePoint;
            ImpactByTouch(kind, kick ? touch.legPart : touch.bladePart, guarding);
        }

        /// <summary>다 내려쳤는데 아직 안 닿았다. 닿음 판정으로 다루면 true: 조금 더 기다리거나, 다 기다렸으면 헛친 것으로 판정했다. false면 예전 판정을 쓴다.</summary>
        bool AwaitTouch(float dt, bool guarding)
        {
            if (!JudgesByTouch) return false;
            if (touchWaited < TouchWaitSeconds) { touchWaited += dt; Timer = 1e-4f; return true; }
            // 끝까지 검만 밀고 들어왔다: 밀린 검째 맞은 것이다.
            if (swordPushed) { LastTouchPoint = swordPushedAt; ImpactByTouch(TouchKind.Body, "로봇 검을 밀고 들어옴", guarding); return true; }
            ImpactByTouch(TouchKind.None, null, guarding);
            return true;
        }

        void ImpactByTouch(TouchKind kind, string part, bool guarding)
        {
            touchJudging = true;
            touchReached = kind != TouchKind.None;
            // 쳐내기: 방패로만, 닿기 바로 전에 막기를 시작했을 때.
            touchPerfect = kind == TouchKind.Shield && guarding && guardHeldFor <= Settings.perfectWindow;
            LastTouch = kind;
            LastTouchPart = part;
            TouchedNow = touchReached;
            touch = default; touchWaited = 0f; swordPushed = false;
            // 방패에 닿았으면 막은 쪽이 맞는 것이다(어느 쪽을 막고 있었는지는 닿은 자리가 이미 말해 준다). 검은 막지 못한다.
            bool guarded = kind == TouchKind.Shield;
            // 몸에 맞았으면 대검은 튕기지 않고 끝까지 휘두른다(화면). 남은 내려치기 시간만큼 거두는 단계를 늘여 그 휘두름이 원래 빠르기로 보이게 한다.
            float strikeLeft = Mathf.Max(0f, Timer);
            try { Impact(guarded, Side); }
            finally { touchJudging = false; }
            if (kind == TouchKind.Body && Step == GruntStep.Recover) Timer += strikeLeft;
        }

        /// <summary>닿음 판정 중이면 닿지 않았는가, 아니면 규칙의 거리로 본 값.</summary>
        bool NoReach(bool byRule) => touchJudging ? !touchReached : byRule;

        /// <summary>닿음 판정 중이면 쳐내기였는가, 아니면 규칙의 막기 시간으로 본 값.</summary>
        bool JustInTime(bool byRule) => touchJudging ? touchPerfect : byRule;
    }
}
