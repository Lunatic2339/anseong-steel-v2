using System;
using System.Collections.Generic;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>돌격형 일반병의 상태. 제작 명세 "돌격형 일반병" 표와 같다.</summary>
    public enum GruntStep : byte
    {
        /// <summary>로봇을 향해 걷다가 마지막 구간은 달려든다. 주먹이 닿지 않는다.</summary>
        Approach,
        /// <summary>기본 자세. 주먹이 절반 들어간다.</summary>
        Idle,
        /// <summary>예고: 팔을 올리는 중.</summary>
        Rise,
        /// <summary>예고: 팔을 든 채 멈춤. 명세의 "예고 시간"이 이 구간이다.</summary>
        Hold,
        /// <summary>예고: 내려치는 중. 끝나는 순간에 막기 판정을 한다.</summary>
        Strike,
        /// <summary>공격이 안 막혀서 팔을 거두는 중.</summary>
        Recover,
        /// <summary>튕겨남. 가슴이 열려 있다.</summary>
        Stagger,
        /// <summary>가드 굳힘. 주먹이 튕긴다. 포로만 열 수 있다.</summary>
        Guard,
        /// <summary>아군 드론에 붙들려 멈춤.</summary>
        Frozen,
        Dead,
        /// <summary>맞붙은 적이 따로 있어서 로봇에서 35 떨어져 기다림. 주먹이 닿지 않는다. 둘이 할 때는 6초마다 큰 탄을 쏜다.</summary>
        Waiting,
        /// <summary>막이 바뀌는 사이: 한 발 물러서서 자세를 다시 잡는다. 서로 피해가 없다(보스).</summary>
        Regroup,
    }

    public enum GruntAttack : byte
    {
        /// <summary>내려치기. 거의 정수리에서 내려온다. 로봇의 오른쪽으로 막는다(IncomingSide).</summary>
        Slam,
        /// <summary>가로 베기. 앞손으로 크게 휘둘러 로봇의 왼쪽에서 들어온다. 왼쪽으로 막는다(IncomingSide).</summary>
        Swing,
        // 아래는 보스의 특별한 공격(기획안 4절의 표).
        /// <summary>속임 베기. 어느 쪽인지는 등 뒤 불의 색으로만 나온다. 그쪽으로 막으면 튕겨난다.</summary>
        Feint,
        /// <summary>헬기를 노림. P1이 오른쪽으로 막아 주면 튕겨난다. 아니면 P2가 숨어야 한다. 한 막에 한 번.</summary>
        AimHeli,
        /// <summary>자폭 떼 부르기. 대검을 땅에 꽂고, 끝나면 자폭 드론 넷이 한꺼번에 온다. 한 막에 한 번.</summary>
        CallSwarm,
        /// <summary>큰 내려베기. 딱 맞춰 막아야만 틈이 난다. 미리 막고 있으면 피해만 없다.</summary>
        BigSlam,
        /// <summary>찌르며 돌진. 막을 수 없다. 옆으로 비켜 있으면 지나쳐서 등을 보인다.</summary>
        Thrust,
        // 아래는 1인 보스의 공격(2026-12-04). 답이 서로 다르다.
        /// <summary>발차기. 예고가 짧고 약하다. 어느 쪽으로든 막으면 되지만 막아도 틈은 나지 않는다. 틈 밖에서 두드리면 자주 나온다.</summary>
        Kick,
        /// <summary>회전 베기. 넓게 쓸어서 막아도 절반은 들어온다. 뒤로 빠져서 헛치게 하면 긴 틈이 난다. 딱 맞춰 막아도 틈이 난다.</summary>
        Sweep,
        /// <summary>뛰어 내려찍기. 뛰는 순간 로봇이 있던 자리로 떨어진다. 그 자리에서 벗어나면 헛치고 긴 틈이 난다. 멀리 있을 때 들어오는 수단이다.</summary>
        JumpSlam,
        /// <summary>미끄러져 들어오며 베기. 물러난 로봇을 쫓아 들어와 벤다. 뒤로 빠지는 것으로는 못 피한다. 로봇의 왼쪽에서 오므로 왼쪽으로 막는다.</summary>
        Slide,
        // 아래는 왼팔 포(2026-12-05). 보스가 멀리 물러나서 쏜다. 포탄은 교전 규칙이 실제로 날린다.
        /// <summary>포 한 발. 조준선이 로봇을 느리게 따라오다가 멈추고 나간다. 방패로 막거나, 계속 걸어서 조준선을 벗어난다.</summary>
        Shot,
        /// <summary>모아 쏘기. 오래 모으고 조준선이 로봇을 놓치지 않는다. 그냥 막으면 절반이 들어오고, 딱 맞춰 막으면 포탄이 되돌아가 보스가 맞는다.</summary>
        ChargedShot,
        // 아래는 추진기(2026-12-05).
        /// <summary>모아 돌진. 멀리 물러나 추진기를 모았다가 대검을 앞세워 곧게 들어온다. 출발하는 순간 로봇이 있던 자리로 온다. 출발 전부터 옆으로 걷고 있으면 헛찌르고 긴 틈이 난다. 딱 맞춰 막아도 튕겨난다. 미리 막고 있으면 절반이 들어온다.</summary>
        Rush,
        // 아래는 남은 원거리 수단(2026-12-05).
        /// <summary>땅 울림. 발을 높이 들었다가 내리밟는다. 충격이 땅을 타고 퍼져서 걸어도 물러나도 닿는다. 닿을 때 보스 쪽으로 방패를 들고 있으면(어느 쪽이든) 버틴다.</summary>
        Quake,
        /// <summary>구조물 던지기. 물러나서 땅의 구조물을 집어 던진다. 높이 떠서 던지는 순간 로봇이 있던 자리에 떨어진다. 걸어서 그 자리를 벗어나거나, 가까이 왔을 때 검(주먹)을 휘둘러 쳐서 떨어뜨린다. 막으면 절반.</summary>
        Throw,
        // 아래는 기획 문서 7절의 줄에 쓰는 낱 동작(2026-12-05). 판정은 아직 가로 베기·내려치기와 같고, 동작과 오는 쪽이 다르다.
        /// <summary>낮은 자세 베기. 아래에서 올라와 든 방패의 밑을 노린다. 로봇의 왼쪽에서 오므로 왼쪽으로 막는다.</summary>
        LowCut,
        /// <summary>반대쪽 가로 베기. 몸을 낮추며 로봇의 오른쪽에서 수평으로 온다. 오른쪽으로 막는다.</summary>
        Backhand,
        /// <summary>돌아서며 가로 베기. 모아 돌진의 끝에 붙는다. 돌진이 멈춘 자리에서 몸을 돌리며 맞붙는 거리까지 들어와 벤다. 오른쪽으로 막는다.</summary>
        TurnCut,
    }

    /// <summary>보스의 줄. 번호는 기획 문서(docs/기획-보스전.md) 7절의 번호다. 11부터는 포를 근접과 엮은 줄.</summary>
    public enum BossLine : byte
    {
        None = 0,
        /// <summary>1 좌우 베기: 내려치기 – 가로 베기.</summary>
        LeftRight = 1,
        /// <summary>2 밀어내고 베기: 발차기 … 내려치기. 2막에서는 멀리 밀려났으면 미끄러져 들어와 벤다.</summary>
        PushCut = 2,
        /// <summary>3 엇박 베기: 내려치기(들고 오래 끎) … 가로 베기(바로) – 내려치기.</summary>
        Offbeat = 3,
        /// <summary>4 방패 깨기: 하단 자세에서 가로 베기 – 낮은 자세 베기 … 모아 베기.</summary>
        ShieldBreak = 4,
        /// <summary>5 쓸어 마무리: 가로 베기 – 가로 베기(반대쪽) … 회전 베기. 2막에서는 셋째가 내려치기일 때가 있다.</summary>
        SweepEnd = 5,
        /// <summary>6 난무: 상단 자세에서 내려치기 – 가로 베기 – 내려치기 … 가로 베기 … 모아 베기(회전 베기일 때가 있다).</summary>
        Flurry = 6,
        /// <summary>7 포격: 3연사 … 3연사 … 모아 쏘기.</summary>
        Barrage = 7,
        /// <summary>8 구조물 던지기: 던지기 … 던지기 … 모아 돌진.</summary>
        Wreck = 8,
        /// <summary>9 땅 울림: 충격파 … 충격파(빠름) – 뛰어 내려찍기.</summary>
        Quake = 9,
        /// <summary>10 모아 돌진: 모으기 → 돌진 찌르기 – 돌아서며 가로 베기.</summary>
        Rush = 10,
        /// <summary>쏘고 들어오기: 조금만 물러나 두 발, 미끄러져 들어와 베고, 내려친다.</summary>
        ShootIn = 11,
        /// <summary>베고 빠지며 쏘기: 두 번 베고 물러나 두 발, 모아 쏘기.</summary>
        CutShoot = 12,
        /// <summary>포로 몰아넣고 돌진: 세 발을 걸어서 피하게 해 놓고 모아 돌진.</summary>
        ShootRush = 13,
    }

    /// <summary>막 전환(기획 문서 10절)의 단계: 물러나기 → 포효 → 달려오기 → 두 손으로 내리찍기 → 힘겨루기 → 검이 부러짐.</summary>
    public enum BreakerStage : byte
    {
        None,
        /// <summary>뒤로 크게 물러난다.</summary>
        Retreat,
        /// <summary>제자리에서 포효한다.</summary>
        Roar,
        /// <summary>로봇에게 달려온다.</summary>
        Charge,
        /// <summary>두 손으로 대검을 머리 위로 들었다가 내리찍는다(보통 예고 단계: 올림, 멈춤, 내려침).</summary>
        Slam,
        /// <summary>방패에 대검을 눌러 힘겨루기를 한다. 끝에 로봇의 검이 부러진다.</summary>
        Clash,
    }

    /// <summary>줄을 시작하기 전의 자세. 어느 줄인지 알리는 것이다(문서 5절).</summary>
    public enum BossStance : byte
    {
        /// <summary>중단: 대검을 몸 앞에 비스듬히.</summary>
        Mid,
        /// <summary>상단: 대검을 크게 돌리고 포효(난무).</summary>
        High,
        /// <summary>하단: 대검 끝을 땅에 끈다(방패 깨기).</summary>
        Low,
        /// <summary>중단에서 몸을 크게 튼다(쓸어 마무리).</summary>
        Twist,
    }

    /// <summary>줄 하나가 풀리는 때.</summary>
    [Serializable]
    public struct LineGate
    {
        public BossLine line;
        [Range(0f, 1f), Tooltip("보스 체력이 처음의 이 비율 이하가 되면 이 줄이 나온다. 1 = 처음부터.")]
        public float at;
    }

    /// <summary>줄 안의 일격 하나. 박자와 종류가 딸려 있다.</summary>
    public struct Beat
    {
        public GruntAttack attack;
        /// <summary>이 일격 앞에서 더 쉬는 시간(초, 템포를 곱하기 전). 문서의 `…`.</summary>
        public float rest;
        /// <summary>든 채 버티는 시간에 곱한다(들고 오래 끎 2.2, 바로 0.4). 0이면 그대로.</summary>
        public float hold;
        /// <summary>종류. 던지기: 0 쇳덩이(높이 떠서 떨어진다), 1 파이프(곧게 날아온다). 땅 울림: 1이면 빠른 것.</summary>
        public byte kind;
    }

    /// <summary>
    /// 줄 파일(팀원이 줄을 한 동작으로 이은 ST_n) 속 일격 하나의 박자(초, 줄 파일의 원래 빠르기). 장면을 만들 때 줄 파일과 프레임 표에서 채운다(BossMotionChains.FillTimes).
    /// `–`(바로 이어짐)과 `…`(든 채 한 박자)의 차이, 들고 오래 끄는 것은 줄 파일 속에 이미 들어 있다. 규칙이 일격마다 정한 시간을 덧씌우면 그 차이가 사라진다.
    /// </summary>
    [System.Serializable]
    public struct ChainBeatTime
    {
        public BossLine line;
        [Tooltip("몇째 일격(1부터).")] public int beat;
        public GruntAttack attack;
        [Min(0f), Tooltip("앞 일격의 토막 끝(첫 일격은 이 일격의 토막 시작)에서 다 든 순간까지.")] public float rise;
        [Min(0f), Tooltip("다 든 뒤 든 채 버티는 구간.")] public float hold;
        [Min(0f), Tooltip("버팀이 끝난 뒤 닿는 순간까지.")] public float strike;
        [Min(0f), Tooltip("닿는 순간부터 이 일격의 토막 끝까지(다음 일격을 드는 움직임이 시작하는 곳. 마지막 일격은 서 있기).")] public float recover;
        [Tooltip("막아야 하는 쪽을 줄 파일의 동작에 맞춘다. 0 = 공격 종류의 규칙대로(IncomingSide), 1 = 왼쪽, 2 = 오른쪽.")] public byte side;
    }

    public enum PunchResult : byte
    {
        /// <summary>아직 다가오는 중이거나 이미 쓰러져서 닿지 않음.</summary>
        OutOfReach,
        /// <summary>가드에 튕김. 피해 없음.</summary>
        Bounced,
        Hit,
        /// <summary>이 주먹으로 쓰러뜨림(마무리 한 방).</summary>
        Finished,
    }

    public enum GruntEventKind : byte
    {
        SprintStarted,
        Arrived,
        /// <summary>팔을 들기 시작함. Attack에 어느 공격인지.</summary>
        TelegraphStarted,
        Blocked,
        /// <summary>딱 맞춰 막음. 튕겨남이 길어진다.</summary>
        PerfectBlocked,
        /// <summary>로봇이 맞음. Amount가 피해.</summary>
        RobotHit,
        /// <summary>주먹이 들어감. Amount가 실제로 깎인 체력.</summary>
        PunchHit,
        PunchBounced,
        GuardClosed,
        /// <summary>포에 가드가 깨짐.</summary>
        GuardBroken,
        /// <summary>가드를 스스로 풂.</summary>
        GuardReleased,
        Frozen,
        /// <summary>쓰러짐. Amount가 뒤로 밀려나는 거리.</summary>
        Down,
        /// <summary>큰 탄을 쏘려고 멈춰 서서 겨누기 시작함.</summary>
        ShellWindupStarted,
        /// <summary>큰 탄이 나감.</summary>
        ShellFired,
        /// <summary>P2의 강한 탄에 맞아 예고가 끊기고 튕겨남(보스).</summary>
        StrongHit,
        /// <summary>검과 방패를 부수는 일격이 닿음(보스 3막에 들어갈 때). 막든 안 막든 피해는 없다.</summary>
        WeaponsBroken,
        /// <summary>헬기를 노린 일격이 막히지 않고 나감. P2가 숨었는지는 교전 규칙이 본다.</summary>
        HeliShot,
        /// <summary>대검을 땅에 꽂아 자폭 떼를 부름.</summary>
        SwarmCalled,
        /// <summary>P2의 포에 예고가 흔들림. 이번 일격은 막기 쉽고 약하다.</summary>
        Shaken,
        /// <summary>P1이 휘두르는 것을 보고 옆으로 빠져 피함. 곧 되받아친다.</summary>
        Evaded,
        /// <summary>P2의 포를 대검으로 가림. 그동안 P1 쪽이 빈다.</summary>
        Covered,
        /// <summary>로봇이 물러나 있어 대검이 닿지 않음.</summary>
        Whiffed,
        /// <summary>돌진이 빗나가 로봇을 지나침. 등을 보인 채 멈춘다.</summary>
        ThrustPassed,
        /// <summary>왼팔 포가 나감. Amount 1 = 모아 쏜 것. 포탄은 교전 규칙이 조준선이 멈춘 자리로 날린다.</summary>
        CannonFired,
        /// <summary>발을 내리밟아 땅이 울림. 충격은 교전 규칙이 땅을 따라 퍼뜨린다.</summary>
        QuakeStruck,
        /// <summary>구조물이 손을 떠남. 교전 규칙이 지금 로봇이 있는 자리로 던진다.</summary>
        Thrown,
        /// <summary>왼팔 포가 과부하로 터짐. 보스가 크게 휘청이고, 그 뒤로 포를 쓰지 않는다.</summary>
        CannonBurst,
        Driven, Braced,
    }

    public struct GruntEvent
    {
        public GruntEventKind Kind;
        public GruntAttack Attack;
        public float Amount;
    }

    /// <summary>돌격형 공통 수치. 전부 첫 시험값이고 헤드셋으로 해 보고 고친다(제작 명세).</summary>
    [Serializable]
    public class GruntSettings
    {
        [Header("거리와 속도 (m, m/s)")]
        [Tooltip("맞붙는 거리. 로봇 중심에서 이만큼 떨어져 선다.")]
        [Min(1f)] public float engageDistance = 22f;
        [Min(0.1f)] public float walkSpeed = 8f;
        [Tooltip("설 자리까지 이 거리 안이면 달려든다.")]
        [Min(0f)] public float sprintDistance = 30f;
        [Min(0.1f)] public float sprintSpeed = 16f;
        [Tooltip("로봇이 물러나면 이 속도로 따라붙는다.")]
        [Min(0.1f)] public float chaseSpeed = 12f;

        [Tooltip("막이 바뀌는 사이에 맞붙는 거리에서 이만큼 더 물러선다(보스).")]
        [Min(0f)] public float regroupBack = 6f;

        [Tooltip("맞붙은 적이 따로 있을 때 기다리는 거리.")]
        [Min(1f)] public float waitDistance = 35f;

        [Header("큰 탄 (기다리는 적, 서 있는 적)")]
        [Tooltip("기다리는 적이 큰 탄을 쏘는 간격.")]
        [Min(0.5f)] public float shellEvery = 6f;
        [Tooltip("큰 탄을 쏘기 전에 멈춰 서서 겨누는 시간.")]
        [Min(0f)] public float shellWindup = 2f;

        [Header("시간 (초)")]
        [Min(0f)] public float idleSeconds = 0.5f;
        [Tooltip("팔을 올리는 시간. 동작 파일의 '올림' 구간.")]
        [Min(0f)] public float riseSeconds = 0.4f;
        [Tooltip("내려치는 시간. 동작 파일의 '타격' 구간.")]
        [Min(0f)] public float strikeSeconds = 0.3f;
        [Min(0f)] public float recoverSeconds = 0.7f;
        [Min(0.1f)] public float staggerSeconds = 2f;
        [Tooltip("공격이 닿기 전 이 시간 안에 막는 자세가 되었으면 딱 맞춰 막기.")]
        [Min(0f)] public float perfectWindow = 0.3f;
        [Tooltip("딱 맞춰 막으면 튕겨남이 이만큼 길어진다.")]
        [Min(0f)] public float perfectBonus = 1f;
        [Min(0.1f)] public float guardSeconds = 4f;
        [Tooltip("혼자 할 때 가드가 스스로 풀리는 시간.")]
        [Min(0.1f)] public float guardSecondsSolo = 3f;
        [Min(0.1f)] public float guardBreakStagger = 2.5f;
        [Min(0f), Tooltip("주먹이 꽂힌 순간 적이 멈추는 시간. 튕길 때는 멈추지 않는다. 0 = 끔.")]
        public float hitStopSeconds = 0.06f;
        [Min(0f), Tooltip("마무리 한 방은 이만큼 멈춘 뒤에 밀려나며 쓰러진다. 0 = 바로.")]
        public float finishStopSeconds = 0.1f;

        [Header("피해")]
        [Tooltip("막지 못했을 때 로봇이 받는 피해.")]
        [Min(0f)] public float hitDamage = 15f;
        [Tooltip("기본 자세와 드론에 멈춘 동안 주먹이 들어가는 비율.")]
        [Range(0f, 1f)] public float halfOpenMultiplier = 0.5f;
        [Tooltip("가드 중에 포 피해가 이만큼 쌓이면 가드가 깨진다.")]
        [Min(1f)] public float guardBreakDamage = 40f;
        [Tooltip("P2의 포가 체력을 깎는 비율. 쓰러뜨리는 것은 P1의 몫이라 포로는 죽지 않는다.")]
        [Range(0f, 1f)] public float cannonHpMultiplier = 0.1f;
        [Tooltip("마무리 한 방에 뒤로 밀려나는 거리.")]
        [Min(0f)] public float finishKnockback = 15f;
    }

    /// <summary>적 한 명의 설정. 장면별 표에서 적마다 다른 값.</summary>
    [Serializable]
    public class GruntSpec
    {
        [Min(1f)] public float hp = 100f;
        [Tooltip("공격 순서. 끝까지 가면 처음으로 돌아간다.")]
        public GruntAttack[] attacks = { GruntAttack.Slam };
        [Tooltip("팔을 든 채 멈춰 있는 시간. 장면 1의 첫 적만 1.2.")]
        [Min(0f)] public float holdSeconds = 0.9f;
        [Tooltip("첫 가드까지 필요한 주먹 피해. 0이면 guardEveryDamage를 쓴다.")]
        [Min(0f)] public float firstGuardDamage;
        [Tooltip("가드와 가드 사이에 필요한 주먹 피해. 0이면 가드를 굳히지 않는다.")]
        [Min(0f)] public float guardEveryDamage = 60f;
        [Tooltip("다가오지 않고 제자리에 서 있다가, 로봇이 맞붙는 거리 안으로 오면 싸운다(장면 2의 첫 적).")]
        public bool standStill;

        [Header("보스 (기획안 2026-11-26)")]
        [Tooltip("튕겨난 동안에만 주먹과 포가 체력을 깎는다. 그 밖에는 튕긴다.")]
        public bool openOnlyWhenStaggered;
        [Tooltip("공격마다 처음 나올 때 예고를 이만큼 늘린다. 1 = 그대로.")]
        [Min(1f)] public float firstTimeScale = 1f;
        [Tooltip("혼자 할 때의 체력. 0이면 hp와 같다.")]
        [Min(0f)] public float soloHp;
        [Tooltip("P2의 강한 탄이 잠글 수 있다. 맞으면 어떤 예고든 끊기고 튕겨난다.")]
        public bool strongShotTarget;
        [Tooltip("헬기를 노림과 자폭 떼 부르기가 한 막에 한 번씩만 나온다. 끄면 차례가 돌 때마다 다시 나온다.")]
        public bool specialsOnce = true;

        [Header("자세 (틈 밖에서 맞았을 때)")]
        [Min(0f), Tooltip("틈 밖에서 맞으면 대검으로 막아 낸다. 막아 낸 피해가 이만큼 쌓이면 자세가 무너져 틈이 열린다. 0 = 끔(틈 밖에서는 그냥 튕긴다).")]
        public float postureBreak;
        [Range(0f, 1f), Tooltip("막아 낸 주먹·검의 피해 가운데 그래도 들어가는 비율.")]
        public float postureChip = 0.15f;
        [Min(0f), Tooltip("틈 밖에서 맞은 P2의 포 한 발이 쌓는 자세 피해.")]
        public float postureCannon = 3f;
        [Min(0f), Tooltip("이만큼(초) 안 맞으면 쌓인 자세 피해가 줄어들기 시작한다.")]
        public float postureHold = 1.5f;
        [Min(0f), Tooltip("줄어드는 빠르기(초당).")]
        public float postureDecay = 40f;
        [Min(0.1f), Tooltip("자세가 무너졌을 때 열리는 틈(초).")]
        public float postureStagger = 2.5f;
        [Min(0f), Tooltip("자세가 무너진 뒤 이만큼(초)은 자세 피해가 쌓이지 않는다. 틈이 끝없이 이어지지 않게.")]
        public float postureRest = 5f;
        [Min(0f), Tooltip("막아 낸 뒤 막는 자세를 유지하는 시간(초). 화면용.")]
        public float postureBlockShow = 0.6f;

        [Header("왼팔 포의 과부하 (2026-12-05 선우: 1막에 포가 과부하로 못 쓰게 된다. 플레이어와 보스가 막마다 무기 하나씩 잃는다)")]
        [Min(0f), Tooltip("포에 쌓인 열이 이만큼을 넘은 채로 모아 쏘면 포가 터진다. 0 = 끔.")] public float cannonHeatLimit;
        [Min(0f), Tooltip("한 발에 쌓이는 열. 보통 탄, 모아 쏜 탄.")] public float cannonHeatShot = 1f, cannonHeatCharged = 3f;
        [Min(0.1f), Tooltip("포가 터져 휘청이는 시간(초). 긴 틈이다.")] public float cannonBurstStagger = 4f;

        [Header("막 전환 (기획 문서 10절: 물러나 포효하고 달려와 두 손으로 내리찍고, 힘겨루기 끝에 검이 부러진다)")]
        [Min(0f), Tooltip("맞붙는 거리에서 이만큼 더 물러난다(m).")] public float breakerBack = 30f;
        [Min(0.1f), Tooltip("물러나는 빠르기(m/s). 크게 빠지는 뒷걸음.")] public float breakerBackSpeed = 14f;
        [Min(0.1f), Tooltip("물러나는 데 쓰는 가장 긴 시간(초). 벽에 막혀도 넘어가게.")] public float breakerBackMax = 4f;
        [Min(0f), Tooltip("물러난 자리에서 망가진 포를 떨쳐 내던지는 시간(초). 포가 없으면 포효한다.")] public float breakerRoar = 3f;
        [Min(0.1f), Tooltip("달려오는 빠르기(m/s).")] public float breakerChargeSpeed = 18f;
        [Min(0.1f), Tooltip("달려오는 데 쓰는 가장 긴 시간(초).")] public float breakerChargeMax = 5f;
        [Min(0f), Tooltip("달려와 멈춰 두 손으로 내리찍는 거리(m). 0이면 평소 싸우는 거리. 대검(26m)이 길어서 평소 거리에서 맞대면 칼끝이 로봇 몸을 지나간다(2026-12-06 칼끼리 맞대기).")] public float breakerSlamDistance;
        [Min(0f), Tooltip("힘겨루기 시간(초). 끝에 로봇의 검이 부러진다.")] public float breakerClash = 2.5f;
        [Range(0f, 1f), Tooltip("힘겨루기 내내 막고 버티면 2막을 보스의 자세 게이지가 이만큼 찬 채로 시작한다(기획 문서 10절).")] public float breakerHeldPosture = 0.5f;

        [Header("보스의 특별한 공격 (예고 = 올림 0.4 + 멈춤 + 내려침 0.3)")]
        [Min(0f), Tooltip("속임 베기의 멈춤. 예고 2.2초.")] public float feintHold = 1.5f;
        [Tooltip("속임 베기가 오는 쪽의 순서(난수 없이 차례로 돈다).")]
        public PilotSide[] feintSides = { PilotSide.Right, PilotSide.Left, PilotSide.Left, PilotSide.Right, PilotSide.Left, PilotSide.Right, PilotSide.Right };
        [Min(0f), Tooltip("헬기를 노림의 멈춤. 예고 2.5초.")] public float aimHold = 1.8f;
        [Min(0f), Tooltip("자폭 떼 부르기의 멈춤. 3초 뒤에 온다.")] public float swarmHold = 2.3f;
        [Tooltip("큰 내려베기의 멈춤 순서. 예고 3.0, 2.4, 3.6초.")]
        public float[] bigHolds = { 2.3f, 1.7f, 2.9f };
        [Min(0f), Tooltip("큰 내려베기를 딱 맞춰 막았을 때 튕겨나는 시간.")] public float bigStagger = 4f;
        [Min(0f), Tooltip("큰 내려베기를 못 막았을 때의 피해.")] public float bigDamage = 40f;
        [Min(0f), Tooltip("찌르며 돌진의 멈춤. 예고 1.6초.")] public float thrustHold = 0.9f;
        [Min(0f), Tooltip("돌진에 맞았을 때의 피해. 막아도 들어온다.")] public float thrustDamage = 30f;
        [Min(0f), Tooltip("돌진의 순간 로봇이 옆으로 이만큼 넘게 비켜 있으면 빗나간다.")] public float dodgeDistance = 6f;
        [Tooltip("로봇이 걸어 다니는 싸움: 돌진은 예고가 시작될 때 로봇이 있던 자리로 간다. 그 선에서 옆으로 dodgeDistance 넘게 걸어 나가 있으면 빗나간다.")]
        public bool dodgeByWalking;

        [Header("1인 보스의 공격 (2026-12-04)")]
        [Min(0f), Tooltip("발차기의 멈춤. 짧아야 끊는 맛이 난다.")] public float kickHold = 0.15f;
        [Min(0f), Tooltip("발차기에 맞았을 때의 피해.")] public float kickDamage = 10f;
        [Min(0f), Tooltip("회전 베기의 멈춤.")] public float sweepHold = 1.1f;
        [Min(0f), Tooltip("회전 베기에 맞았을 때의 피해. 막고 있으면 절반.")] public float sweepDamage = 30f;
        [Min(0.1f), Tooltip("회전 베기를 헛쳤을 때 열리는 틈(초).")] public float sweepStagger = 2.5f;
        [Min(0f), Tooltip("뛰어 내려찍기의 멈춤(몸을 웅크리는 시간).")] public float jumpHold = 0.9f;
        [Min(0.1f), Tooltip("뛰어서 떨어지기까지(초, 템포를 곱하기 전).")] public float jumpSeconds = 0.8f;
        [Min(0f), Tooltip("뛰어 내려찍기에 맞았을 때의 피해. 막고 있으면 절반.")] public float jumpDamage = 40f;
        [Min(0f), Tooltip("뛰는 순간 로봇이 있던 자리에서 이만큼(m) 넘게 벗어나 있으면 헛친다.")] public float jumpRadius = 9f;
        [Min(0f), Tooltip("로봇이 있던 자리에서 이만큼(m) 앞에 내려앉는다.")] public float jumpLand = 16f;
        [Min(0.1f), Tooltip("뛰어 내려찍기를 헛쳤을 때 열리는 틈(초).")] public float jumpStagger = 3f;
        [Min(0f), Tooltip("미끄러져 들어오며 베기의 멈춤.")] public float slideHold = 0.6f;
        [Min(0f), Tooltip("미끄러져 들어오는 거리(m)의 한도.")] public float slideLunge = 16f;
        [Min(0.1f), Tooltip("미끄러져 들어오며 베는 데 걸리는 시간(초, 템포를 곱하기 전).")] public float slideSeconds = 0.5f;
        [Tooltip("연속기: 묶음의 마지막이 아닌 일격은 그냥 막아서는 틈이 나지 않고 다음 일격이 이어진다. 딱 맞춰 막으면 그 자리에서 끊기고 틈이 난다.")]
        public bool comboFlow;
        [Min(0f), Tooltip("연속기 안에서 일격을 마치고 다음 일격으로 넘어가는 시간(초, 템포를 곱하기 전).")] public float comboRecover = 0.3f;
        [Range(0.3f, 1f), Tooltip("연속기의 둘째 일격부터는 예고가 이만큼 짧다.")] public float comboTempo = 0.75f;
        [Min(0f), Tooltip("맞은 뒤 이만큼(초) 안에 또 맞으면 그 피해는 절반이다. 연속기에서 한 번 틀렸다고 내구도가 한꺼번에 날아가지 않게. 0이면 없다.")]
        public float comboMercy = 0f;

        [Header("왼팔 포 (2026-12-05)")]
        [Min(0f), Tooltip("포를 쏠 때 로봇에게서 떨어져 서는 거리(m).")] public float shotDistance = 50f;
        [Min(0.1f), Tooltip("포를 쏘러 물러나는 빠르기(m/s).")] public float shotBackSpeed = 14f;
        [Min(0f), Tooltip("첫 발의 멈춤(겨누는 시간).")] public float shotHold = 0.9f;
        [Min(0f), Tooltip("이어 쏘는 발의 멈춤.")] public float shotHoldNext = 0.3f;
        [Range(0.2f, 1f), Tooltip("이어 쏘는 발은 예고가 이만큼 짧다.")] public float shotTempo = 0.5f;
        [Min(0f), Tooltip("쏘고 나서 포를 다시 잡는 시간(초, 템포를 곱하기 전).")] public float shotRecover = 0.15f;
        [Min(0f), Tooltip("한 발과 다음 발 사이에 서 있는 시간(초, 템포를 곱하기 전).")] public float shotGap = 0.1f;
        [Min(1), Tooltip("이만큼 쏘면 한 박자 쉰다.")] public int burst = 3;
        [Min(0f), Tooltip("연사와 연사 사이, 모아 쏘기 앞에서 쉬는 시간(초, 템포를 곱하기 전).")] public float burstPause = 0.8f;
        [Min(0f), Tooltip("조준선이 로봇을 따라오는 빠르기(m/s). 로봇의 걸음(8)보다 느려야 걸어서 벗어난다.")] public float shotTrack = 6f;
        [Min(0f), Tooltip("모아 쏘기의 멈춤(모으는 시간).")] public float chargeHold = 2.2f;
        [Min(0f), Tooltip("모아 쏘기의 조준선이 따라오는 빠르기(m/s). 걸어서는 못 벗어난다.")] public float chargeTrack = 30f;
        [Min(0.1f), Tooltip("되돌아온 포탄에 맞았을 때 열리는 틈(초).")] public float reflectStagger = 4f;
        [Min(0f), Tooltip("쏘는 사이에 로봇이 맞붙는 거리에서 이만큼(m) 안으로 다가와 있으면 남은 발을 버리고 근접 묶음으로 넘어간다. 코앞에서 포를 쏘고 서 있지 않게.")]
        public float shotCloseIn = 6f;
        [Min(0), Tooltip("싸움을 시작하고 묶음을 이만큼 친 뒤부터 포를 쓴다(처음부터 물러나서 쏘지 않게).")] public int shotAfterPatterns = 2;
        [Min(0), Tooltip("포를 쓴 뒤 다른 묶음을 이만큼 치기 전에는 다시 쓰지 않는다.")] public int shotRest = 2;
        [Min(0f), Tooltip("쏘고 바로 들어오는 줄에서 물러나 서는 거리(m). 미끄러져 베기(slideLunge)로 한 번에 들어올 수 있는 거리여야 한다.")] public float shotMidDistance = 36f;

        [Header("땅 울림과 구조물 던지기 (2026-12-05)")]
        [Min(0f), Tooltip("땅 울림의 멈춤(발을 든 채 버티는 시간).")] public float quakeHold = 1f;
        [Min(1f), Tooltip("충격이 땅을 타고 퍼지는 빠르기(m/s).")] public float quakeSpeed = 45f;
        [Min(1f), Tooltip("충격이 닿는 거리(m). 이보다 멀면 닿기 전에 사라진다.")] public float quakeReach = 110f;
        [Min(0f), Tooltip("충격에 맞았을 때의 피해. 막고 있으면 없다.")] public float quakeDamage = 18f;
        [Min(0f), Tooltip("구조물 던지기의 멈춤(집어서 머리 위로 드는 시간).")] public float throwHold = 1.8f;
        [Min(0.3f), Tooltip("던진 구조물이 떨어지기까지(초).")] public float throwFlight = 2.2f;
        [Min(0f), Tooltip("가장 높이 떴을 때의 높이(m, 던진 자리와 떨어질 자리를 이은 선 위로).")] public float throwArc = 26f;
        [Min(0f), Tooltip("떨어진 자리에서 이 거리(m) 안에 로봇이 있으면 맞는다.")] public float throwRadius = 11f;
        [Min(0f), Tooltip("구조물에 맞았을 때의 피해. 막고 있으면 절반.")] public float throwDamage = 35f;
        [Min(0f), Tooltip("구조물이 로봇의 가슴에서 이 거리(m) 안에 왔을 때 검이나 주먹을 휘두르면 쳐서 떨어뜨린다.")] public float throwStrike = 24f;

        [Header("줄 (기획 문서 7절, 2026-12-05)")]
        [Tooltip("줄마다 풀리는 보스 체력의 비율. 비어 있지 않으면 공격 목록에서 묶음을 고르지 않고 이 줄들을 쓴다. 사람이 해 보고 고칠 값이다.")]
        public LineGate[] lines;
        [Range(0f, 1f), Tooltip("보스 체력이 이 비율 이하(2막)이면 줄의 끝이 갈리기 시작하고, 그때의 첫 줄은 땅 울림이다.")] public float variantsAt = 0.4f;
        [Tooltip("난무가 나오는 보스 체력의 비율. 차례로 한 번씩.")] public float[] flurryAt = { 0.2f, 0.09f };
        [Min(1), Tooltip("근접 줄을 이만큼(또는 하나 더) 친 뒤에 뒤로 크게 빠져 원거리 줄을 쓴다.")] public int meleeBeforeRange = 2;
        [Min(0f), Tooltip("줄 안의 한 박자 쉼(초, 템포를 곱하기 전). 문서의 `…`.")] public float beatRest = 0.6f;
        [Min(1f), Tooltip("엇박 베기의 첫 일격: 든 채 버티는 시간이 이 배다.")] public float dragHold = 2.2f;
        [Range(0.1f, 1f), Tooltip("바로 나오는 일격(엇박 베기의 둘째, 빠른 충격파): 든 채 버티는 시간이 이 배다.")] public float quickHold = 0.4f;
        [Tooltip("줄 파일의 박자(장면을 만들 때 채운다). 있으면 그 줄의 일격은 위의 쉼·버팀 배율과 들기·버티기·치기·거두기 시간 대신 이것을 쓰고, 일격 사이에 따로 서 있지 않는다.")]
        public ChainBeatTime[] chainTimes = new ChainBeatTime[0];
        [Range(0.3f, 1.5f), Tooltip("줄 파일을 트는 빠르기(1 = 팀원이 만든 빠르기). 박자의 시간을 이것으로 나눈다.")] public float chainSpeed = 1f;
        [Min(0f), Tooltip("자세로 알리는 줄(하단, 상단, 몸을 틂)을 시작하기 전에 그 자세로 서 있는 시간(초, 템포를 곱하기 전). 상단은 이 두 배.")] public float stanceSeconds = 0.8f;
        [Min(0f), Tooltip("땅 울림 줄에서 물러나 서는 거리(m).")] public float quakeDistance = 40f;
        [Min(1f), Tooltip("빠른 충격파가 퍼지는 빠르기의 배수.")] public float quakeQuick = 1.5f;
        [Min(0.3f), Tooltip("던진 파이프가 닿기까지(초). 곧게 날아온다.")] public float pipeFlight = 1.3f;
        [Min(0f), Tooltip("파이프가 겨눈 자리에서 이 거리(m) 안에 로봇이 있으면 맞는다. 방패로 막으면 피해가 없다.")] public float pipeRadius = 7f;
        [Min(0f), Tooltip("파이프에 맞았을 때의 피해.")] public float pipeDamage = 22f;
        [Tooltip("확인용: None이 아니면 고르지 않고 이 줄만 되풀이한다.")] public BossLine onlyDoc;

        [Header("모아 돌진 (2026-12-05)")]
        [Min(0f), Tooltip("추진기를 모을 때 로봇에게서 떨어져 서는 거리(m).")] public float rushDistance = 60f;
        [Min(0.1f), Tooltip("모으는 한 단계의 시간(멈춤). 한 단계만 모으면 흰빛(쳐낼 수 있다), 두 단계부터 붉은빛(쳐낼 수 없다. 옆으로 걸어 나간다). 세 단계까지.")] public float rushStage = 1f;
        [Min(0.1f), Tooltip("출발해서 닿기까지(초, 템포를 곱하기 전). 천천히 떠서 점점 빨라진다.")] public float rushSeconds = 0.9f;
        [Min(0.1f), Tooltip("한 단계만 모은 돌진이 닿기까지(초, 템포를 곱하기 전). 짧아서 출발한 뒤에 걸어서는 못 벗어난다.")] public float rushQuickSeconds = 0.55f;
        [Min(0f), Tooltip("출발할 때 로봇이 있던 자리에서 이만큼(m) 앞에 멈춘다. 대검을 내뻗은 끝이 그 자리에 닿는 거리다(MS_thrust에서 잰 값: 엉덩이에서 칼끝까지 앞으로 34m).")] public float rushStop = 30f;
        [Min(0f), Tooltip("닿는 순간 로봇이 그 선에서 옆으로 이만큼(m) 넘게 벗어나 있으면 헛찌른다. 로봇의 걸음(초속 8)으로 날아오는 동안만 걸어서는 조금 모자라고, 출발 전부터 걷고 있어야 넘는다.")] public float rushWidth = 7f;
        [Min(0f), Tooltip("모아 돌진에 맞았을 때의 피해. 막고 있으면 절반.")] public float rushDamage = 45f;
        [Min(0f), Tooltip("헛찌른 뒤 달려오던 힘으로 더 미끄러져 나가는 거리(m).")] public float rushOverrun = 22f;
        [Min(0.1f), Tooltip("헛찌른 뒤 열리는 틈(초).")] public float rushStagger = 3.5f;

        [Min(0f), Tooltip("로봇이 맞았을 때의 피해에 곱한다(일격, 큰 내려베기, 돌진 모두).")]
        public float damageScale = 1f;

        [Min(0f), Tooltip("튕겨났을 때 로봇에게서 뒤로 밀려나는 거리(m). 0이면 그 자리에서 비틀거린다. 돌진이 빗나가 지나친 것은 밀려나지 않는다.")]
        public float recoil = 0f;
        [Min(0.05f), Tooltip("밀려나는 데 걸리는 시간(초). 처음에 빠르고 끝에 느려진다.")]
        public float recoilSeconds = 0.6f;

        [Min(0.3f), Tooltip("템포. 1보다 크면 그만큼 느리다: 예고(드는 시간, 버티는 시간, 내려치는 시간), 공격 뒤의 회복, 공격 사이에 서 있는 시간이 모두 이 배가 된다. 튕겨난 시간(틈)은 그대로다.")]
        public float tempo = 1f;
        [Min(0.1f), Tooltip("맷집. 받는 피해를 이 값으로 나눈다(자세가 쌓이는 것은 그대로). 체력 숫자와 막이 바뀌는 지점은 두고 한 판의 길이만 늘릴 때 쓴다.")]
        public float toughness = 1f;

        [Header("판단 (정해진 순서가 아니라 상황을 보고 패턴을 고른다)")]
        [Tooltip("켜면 공격 목록을 순서대로 돌지 않는다. 목록은 '이 막에서 쓸 수 있는 공격'이 되고, 보스가 상황(로봇이 물러나는지, 잘 막는지, P2가 흔드는지, 거리)을 보고 짧은 묶음(패턴)을 고른다. 이동도 패턴에 딸려 있다.")]
        public bool brain;
        [Tooltip("판단의 무작위 씨앗. 같은 씨앗이면 같은 입력에 늘 같은 판이 나온다(테스트, 두 PC).")] public int brainSeed = 20261210;
        [Min(0f), Tooltip("물러났다가 들어오는 패턴에서 물러나는 거리(m).")] public float backstep = 7f;
        [Min(0f), Tooltip("한 묶음 안에서 공격과 공격 사이에 서 있는 시간(초). 짧아야 연속으로 몰아치는 것처럼 보인다.")] public float comboGap = 0.25f;
        [Tooltip("확인용: 비어 있지 않으면 고르지 않고 이 줄만 되풀이한다(실행 인자 -bossLine).")] public GruntAttack[] onlyLine;
        [Min(0f), Tooltip("확인용: onlyLine에서 포를 쏠 때 서는 거리(m). 0이면 멀리.")] public float onlyLineRange;
        [Min(0f), Tooltip("유인: 보스가 이만큼(m) 떨어진 곳으로 걸어가서 로봇이 따라오기를 기다린다. 싸움이 싸움터를 옮겨 다니게 된다. 0이면 유인하지 않는다.")] public float lure = 0f;
        [Min(0f), Tooltip("유인해 놓고 기다리는 시간(초). 로봇이 안 오면 돌진으로 들어간다(돌진이 있으면).")] public float lureWait = 4f;

        [Header("대비 (플레이어의 동작을 보고 움직인다)")]
        [Range(0f, 1f), Tooltip("서 있는 보스에게 P1이 팔을 휘두르기 시작할 때 옆으로 빠져 피할 확률(자세가 멀쩡할 때). 자세가 쌓일수록 줄어든다. 0이면 피하지 않는다.")]
        public float evade = 0f;
        [Min(0f), Tooltip("피할 때 옆으로 빠지는 거리(m).")] public float evadeDistance = 8f;
        [Min(0f), Tooltip("한 번 피한 뒤 다시 피할 수 있을 때까지(초).")] public float evadeCooldown = 5f;
        [Min(0), Tooltip("서 있는 보스에게 P2의 포가 잇달아 이만큼 맞으면 대검을 헬기 쪽으로 세워 가린다. 0이면 가리지 않는다.")] public int coverHits = 0;
        [Min(0f), Tooltip("가리고 있는 시간(초). 그동안 포는 자세를 흔들지 못하고, P1의 검은 자세를 두 배로 흔든다.")] public float coverSeconds = 1.6f;

        [Header("P2가 예고를 흔든다")]
        [Min(0), Tooltip("보스가 대검을 든 동안(예고) P2의 포가 이만큼 맞으면 예고가 흔들린다: 그 일격은 방향만 맞춰 막아도 딱 맞춰 막은 것이 되고, 못 막아도 피해가 절반이다. 0이면 없다.")]
        public int shakeHits = 0;

        [Header("발놀림 (보스가 미끄러지지 않고 걸어서 자리를 잡는다)")]
        [Tooltip("공격하는 동안(예고부터 자세를 푸는 데까지)과 튕겨난 동안에는 발을 땅에 붙이고 로봇을 따라 움직이지 않는다. 자리는 공격 사이에 걸어서 잡는다.")]
        public bool plantFeet;
        [Min(0.1f), Tooltip("공격 사이에 자리를 잡으러 걷는 빠르기(m/s). 로봇보다 조금 빨라야 따라잡는다.")] public float footSpeed = 9f;
        [Min(0f), Tooltip("공격을 마칠 때마다 로봇 둘레를 이만큼(m) 옆으로 돈다. 왼쪽과 오른쪽을 번갈아. 0이면 돌지 않는다.")] public float circle = 0f;
        [Min(0f), Tooltip("일격의 순간 로봇이 맞붙는 거리보다 이만큼(m) 넘게 물러나 있으면 대검이 닿지 않는다(헛침). 0이면 거리를 보지 않는다.")] public float reachMiss = 0f;
        [Min(0f), Tooltip("자리를 못 잡았어도 이 시간(초)이 지나면 그대로 공격을 시작한다.")] public float settleSeconds = 4f;
        [Min(0f), Tooltip("빗나간 돌진이 앞으로 나가는 거리.")] public float thrustLunge = 14f;
        [Min(0f), Tooltip("돌진이 빗나간 뒤 등을 보인 채 멈춰 있는 시간(긴 틈).")] public float thrustStagger = 3f;
    }

    /// <summary>
    /// 돌격형 일반병 한 명과 로봇의 싸움 규칙. 서버(호스트)만 돌린다. MonoBehaviour·네트워크와 분리된 순수 클래스.
    /// 같은 입력을 같은 순서로 넣으면 항상 같은 결과가 나온다(난수 없음).
    /// 쓰는 순서: Tick → (그 틱의 Punch, CannonHit, Freeze) → Events 읽기. Tick이 Events를 비운다.
    /// </summary>
    public sealed partial class GruntDuel
    {
        public readonly GruntSettings Settings;
        public readonly GruntSpec Spec;
        /// <summary>true면 가드가 guardSecondsSolo 뒤에 스스로 풀린다(P2가 없을 때).</summary>
        public bool Solo;
        /// <summary>2막 주먹 반격 거리. 검을 쓰는 동안은 0.</summary>
        public float FistCounterDistance { get; set; }
        public SkirmishSettings Exhibition { get; private set; }
        public void BeginExhibition(SkirmishSettings settings)
        {
            if (Exhibition != null) return;
            Exhibition = settings;
            Hp = MaxHp = Mathf.Max(1f, MaxHp * settings.demoBossHealth);
        }

        public float GuardEnergy { get; private set; } = 1f;
        public int FistChain { get; private set; }
        public bool HeavyHit { get; private set; }
        float chainLeft;
        bool swordCounter;
        int perfectRun;
        bool missedGuard;
        bool deferShieldBreak;

        public GruntStep Step { get; private set; }
        public Vector3 Position { get; private set; }
        public float Hp { get; private set; }
        /// <summary>지금 단계가 끝날 때까지 남은 초.</summary>
        public float Timer { get; private set; }
        /// <summary>지금 예고 중이거나 마지막으로 한 공격.</summary>
        public GruntAttack Attack { get; private set; }
        public bool Alive => Step != GruntStep.Dead;
        /// <summary>타격 멈춤이 끝날 때까지 남은 초. 이 동안 적의 시간은 흐르지 않는다.</summary>
        public float Stop { get; private set; }
        /// <summary>마무리 한 방을 맞고 멈춰 있는 중. 멈춤이 끝나면 밀려나며 쓰러진다.</summary>
        public bool Finishing { get; private set; }
        /// <summary>맞붙은 적이 따로 있어서 뒤에서 기다리는 역할. <see cref="Hold"/>와 <see cref="Release"/>로 바꾼다.</summary>
        public bool Held { get; private set; }
        /// <summary>기다리는 동안 6초마다 큰 탄을 쏜다. 혼자 할 때는 끈다.</summary>
        public bool FireShells;
        /// <summary>큰 탄을 겨누는 중이면 발사까지 남은 초. 아니면 0.</summary>
        public float ShellWindup { get; private set; }
        public readonly List<GruntEvent> Events = new List<GruntEvent>();
        float shellCooldown;

        /// <summary>처음 체력(혼자 할 때는 soloHp).</summary>
        public float MaxHp { get; private set; }
        /// <summary>예고 길이에 곱하는 값. 로봇 내구도가 낮을 때 교전 규칙이 올린다. 다음 예고부터 적용된다.</summary>
        public float TelegraphScale = 1f;
        /// <summary>지금의 템포(1보다 크면 느리다). 처음에는 Spec.tempo. 막이 바뀌면 교전 규칙이 그 막의 값으로 바꾼다.</summary>
        public float Tempo = 1f;
        /// <summary>체력이 이 값 아래로는 내려가지 않는다(보스: 한 방에 막 하나를 건너뛰지 않게). 교전 규칙이 막마다 정한다. 0 = 없음.</summary>
        public float HpFloor;
        /// <summary>틈 밖에서 막아 낸 피해가 쌓인 양. Spec.postureBreak에 닿으면 자세가 무너진다.</summary>
        public float Posture { get; private set; }
        /// <summary>싸움터의 테두리: 어느 점을 넣으면 싸움터 안의 가장 가까운 점을 돌려준다(교전 규칙이 넣는다). 없으면 어디든 간다.</summary>
        public Func<Vector3, Vector3> Bounds;
        /// <summary>P1이 지금 팔을 휘두르고 있다(교전 규칙이 틱마다 넣는다).</summary>
        public bool RobotSwinging;
        /// <summary>피하는 중인 남은 시간(초). 이 동안 P1의 검은 닿지 않는다.</summary>
        public float EvadeLeft { get; private set; }
        /// <summary>P2의 포를 가리고 있는 남은 시간(초).</summary>
        public float CoverLeft { get; private set; }
        bool wasSwinging;
        float evadeCool, coverCool, coverQuiet;
        int coverCount;
        /// <summary>이번 예고가 P2의 포에 얼마나 흔들렸나(0~1). 1이면 흔들린 것이다.</summary>
        public float Shake { get; private set; }
        public bool Shaken => Shake >= 1f;
        /// <summary>쌓인 자세 피해의 비율(0~1). 자세 규칙이 꺼져 있으면 0.</summary>
        public float PostureFraction => Spec.postureBreak > 0f ? Mathf.Clamp01(Posture / Spec.postureBreak) : 0f;
        /// <summary>방금 막아 냈다(화면에서 막는 자세를 보여 줄 남은 시간).</summary>
        public float BlockShow { get; private set; }
        float postureQuiet, postureResting;
        bool postureBroke;
        /// <summary>자세가 무너져 열린 틈이다(대검을 짚고 무릎을 꿇는다). 쳐내져 튕겨난 것, 헛친 것과 화면에서 다르게 보인다.</summary>
        public bool Broken => postureBroke && Step == GruntStep.Stagger;
        /// <summary>운영자가 막을 넘길 때: 체력을 이 값까지 내린다(더 낮으면 그대로).</summary>
        public void ForceHp(float hp) => Hp = Mathf.Min(Hp, Mathf.Max(0f, hp));
        /// <summary>검과 방패를 부수는 일격을 예고하거나 내려치는 중. 끊을 수 없고 피해가 없다.</summary>
        public bool Breaker { get; private set; }
        /// <summary>포에 쌓인 열.</summary>
        public float CannonHeat { get; private set; }
        /// <summary>포에 쌓인 열의 비율(0~1). 과부하 규칙이 꺼져 있으면 0. 화면이 포신을 달아오르게 한다.</summary>
        public float CannonHeatFraction => Spec.cannonHeatLimit > 0f ? Mathf.Clamp01(CannonHeat / Spec.cannonHeatLimit) : 0f;
        /// <summary>포가 과부하로 망가졌다. 포를 쓰는 줄을 고르지 않는다.</summary>
        public bool CannonBroken { get; private set; }
        /// <summary>포를 망가진 것으로 둔다(재기동으로 2막부터 다시 할 때).</summary>
        public void BreakCannon() { if (Spec.cannonHeatLimit > 0f) { CannonBroken = true; CannonHeat = Spec.cannonHeatLimit; } }
        /// <summary>포를 쓰는 줄: 포격, 쏘고 들어오기, 베고 빠지며 쏘기, 포로 몰아넣고 돌진.</summary>
        public static bool IsCannonLine(BossLine line) => line == BossLine.Barrage || line == BossLine.ShootIn || line == BossLine.CutShoot || line == BossLine.ShootRush;
        /// <summary>막 전환의 어느 단계인가. 화면이 동작을 고를 때 쓴다.</summary>
        public BreakerStage BreakerAt { get; private set; }
        bool clashHeld;
        float breakerLeft;

        /// <summary>로봇이 지금 옆으로 비켜 있는 거리. 교전 규칙이 매 틱 넣는다(돌진 판정에 쓴다).</summary>
        public float Dodge;
        /// <summary>지금 공격을 막아야 하는 쪽(속임 베기는 숨겨진 답). 큰 내려베기는 어느 쪽이든 된다.</summary>
        public PilotSide Side => Attack == GruntAttack.Feint ? feintSide : chainSide == 1 ? PilotSide.Left : chainSide == 2 ? PilotSide.Right
            : Attack == GruntAttack.BigSlam ? PilotSide.Left : IncomingSide(Attack);
        /// <summary>줄 파일의 일격이 막아야 하는 쪽을 동작에 맞춘 것(<see cref="ChainBeatTime.side"/>). 0이면 공격 종류의 규칙대로.</summary>
        byte chainSide;
        /// <summary>예고하는 중(팔을 올림, 멈춤, 내려침).</summary>
        public bool Telegraphing => Step == GruntStep.Rise || Step == GruntStep.Hold || Step == GruntStep.Strike;
        /// <summary>P2가 보고 말해 줘야 하는 예고 중. 이 동안에는 자폭 드론을 띄우지 않는다.</summary>
        public bool NeedsCall => Telegraphing && !Breaker && (Attack == GruntAttack.Feint || Attack == GruntAttack.BigSlam || Attack == GruntAttack.AimHeli);
        /// <summary>공격이 닿을 때까지 남은 초. 예고 중이 아니면 0. 큰 내려베기의 불 셋이 이것을 보고 꺼진다.</summary>
        public float ImpactIn => Step == GruntStep.Rise ? Timer + (holdFor + strikeFor) * phaseScale
            : Step == GruntStep.Hold ? Timer + strikeFor * phaseScale
            : Step == GruntStep.Strike ? Timer : 0f;
        /// <summary>돌진이 빗나가 로봇을 지나쳐 등을 보이고 있다.</summary>
        public bool Passed => passed;

        /// <summary>지금 치는 줄(문서 7절의 번호). 줄을 고른 순간부터, 첫 일격의 예고 전에도 나온다(자세로 알린다). 시험으로 정해 준 묶음과 되받아치기는 None.</summary>
        public BossLine Line { get; private set; }
        /// <summary>지금 줄에서 몇째 일격까지 시작했나(0 = 아직 자세를 잡는 중, 1 = 첫 일격).</summary>
        public int BeatIndex => chainIndex;
        /// <summary>지금 일격의 종류(<see cref="Beat.kind"/>).</summary>
        public byte Kind => planned.Last.kind;
        /// <summary>줄(문서 7절)로 싸우는 보스인가.</summary>
        public bool LineMode => Spec.brain && Spec.lines != null && Spec.lines.Length > 0 && (attackList == null || attackList.Length == 0);
        /// <summary>이번 일격을 몇 단계까지 모으는가(1~3). 모으는 공격(모아 돌진, 줄로 싸울 때의 모아 베기)이 아니면 0. 보스는 어느 단계에서든 푼다.</summary>
        public int ChargeLevel { get; private set; }
        /// <summary>지금까지 불이 들어온 단계(0~3). 든 채 버티는 동안 한 단계씩 오른다.</summary>
        public int ChargeStage => ChargeLevel <= 0 || !Telegraphing ? 0 : Step == GruntStep.Rise ? 0 : Step == GruntStep.Strike ? ChargeLevel
            : Mathf.Clamp(1 + Mathf.FloorToInt((holdFor * phaseScale - Timer) / Mathf.Max(0.01f, holdFor * phaseScale / ChargeLevel)), 1, ChargeLevel);
        /// <summary>붉은빛: 쳐낼 수 없는 공격이다(회전 베기, 뛰어 내려찍기, 두 단계 넘게 모은 돌진). 모아 돌진은 둘째 단계의 불이 들어오는 순간부터 붉다.</summary>
        public bool Red => Telegraphing && !Breaker && (Attack == GruntAttack.Sweep || Attack == GruntAttack.JumpSlam || Attack == GruntAttack.Rush && ChargeStage >= 2);
        /// <summary>시험, 확인용: 0이 아니면 다음 모으는 공격을 이 단계까지 모은다.</summary>
        public int ForceCharge;
        /// <summary>그 줄을 시작하기 전의 자세.</summary>
        public static BossStance StanceOf(BossLine line) => line == BossLine.Flurry ? BossStance.High : line == BossLine.ShieldBreak ? BossStance.Low
            : line == BossLine.SweepEnd ? BossStance.Twist : BossStance.Mid;

        public static bool IsShot(GruntAttack attack) => attack == GruntAttack.Shot || attack == GruntAttack.ChargedShot;
        /// <summary>포의 조준선이 가리키는 땅 위의 자리(로봇의 발 높이). 겨누는 동안 로봇을 따라오고, 쏘기 직전에 멈춘다.</summary>
        public Vector3 AimPoint { get; private set; }
        /// <summary>지금 포를 겨누고 있다(조준선이 보인다).</summary>
        public bool Aiming => Telegraphing && !Breaker && IsShot(Attack);
        /// <summary>왼팔 포를 들고 있다: 겨누는 중이거나, 방금 쏘고 반동을 받는 중이거나, 다음 발을 쏘려고 든 채 서 있다. 화면이 팔을 내리지 않게 본다.</summary>
        public bool CannonUp => Aiming || IsShot(Attack) && !Breaker && (Step == GruntStep.Recover || Step == GruntStep.Idle && planned.Count > 0 && IsShot(planned.Peek()));
        /// <summary>멀리 물러나 서서 하는 공격인가(포, 모아 돌진).</summary>
        public static bool StandsOff(GruntAttack attack) => IsShot(attack) || attack == GruntAttack.Rush || attack == GruntAttack.Throw;
        /// <summary>다음에 칠 것이 물러나 서서 하는 공격이다. 이 동안에는 맞붙는 거리가 아니라 <see cref="StandRange"/>에 선다(근접을 치다가 포로 넘어가는 줄이면 여기서 물러난다).</summary>
        public bool Ranging => planned.Count > 0 && (StandsOff(planned.Peek()) || planned.Peek() == GruntAttack.Quake && Line == BossLine.Quake || QuakeLeap);
        /// <summary>땅 울림 줄의 첫 뛰어 내려찍기: 물러난 자리(quakeDistance)에서 뛰어든다(2026-12-12 선우: 충격파는 없앤다. 줄은 뛰어 내려찍기 둘).</summary>
        bool QuakeLeap => Line == BossLine.Quake && planned.Count >= 2 && planned.Peek() == GruntAttack.JumpSlam;
        /// <summary>다음 공격을 하려고 서는 거리(m).</summary>
        public float StandRange => planned.Count == 0 ? ShotRange : planned.Peek() == GruntAttack.Rush ? Spec.rushDistance : planned.Peek() == GruntAttack.Quake || QuakeLeap ? Spec.quakeDistance : ShotRange;
        /// <summary>지금 줄에서 포를 쏠 때 서는 거리(m). 멀리(<see cref="GruntSpec.shotDistance"/>) 아니면 쏘고 바로 들어오는 줄의 가까운 거리(<see cref="GruntSpec.shotMidDistance"/>).</summary>
        public float ShotRange => shotRange > 0f ? shotRange : Spec.shotDistance;
        float shotRange;
        /// <summary>막는 자세를 같은 쪽으로 유지한 시간(초). 교전 규칙이 포탄을 딱 맞춰 받아쳤는지 볼 때 쓴다.</summary>
        public float GuardHeldFor => guardHeldFor;
        int shotsInRow;             // 이번 묶음에서 잇달아 쏜 발 수(조준선을 이어 가고, 세 발마다 쉰다)
        int patternsSinceShot = 9;

        GruntAttack[] attackList;   // 막이 바뀌며 갈아 끼운 공격 순서. 없으면 Spec.attacks
        PilotSide feintSide;
        int feintCount, bigCount, onceUsed;
        float holdFor;              // 지금 예고의 멈춤 시간(배율 적용 전)
        float strikeFor = 0.3f;     // 지금 예고의 내려치는 시간(배율 적용 전). 뛰어 내려찍기와 미끄러져 베기는 길다
        int chainIndex;             // 지금 묶음에서 몇째 일격인가(0 = 첫 일격)
        int pokesRecent;            // 틈 밖에서 두드린 횟수(발차기로 끊을지 정할 때 본다)
        Vector3 leapFrom, leapTo, takeoffRobot;
        float leapTotal, leapSpeed;
        bool passed;
        int attackIndex, guardsDone;
        int attacksSeen;        // 한 번이라도 나온 공격(비트)
        float phaseScale = 1f;  // 지금 예고에 적용된 배율
        float guardMeter, cannonMeter, guardHeldFor;
        bool wasGuarding, sprinting;
        Vector3 lastRobot;
        PilotSide lastGuardSide;

        /// <param name="solo">혼자 하는 판이면 true. soloHp가 있으면 그 체력으로 시작한다.</param>
        public GruntDuel(Vector3 start, GruntSpec spec = null, GruntSettings settings = null, bool solo = false)
        {
            Settings = settings ?? new GruntSettings();
            Spec = spec ?? new GruntSpec();
            Solo = solo;
            Position = start;
            Hp = MaxHp = solo && Spec.soloHp > 0f ? Spec.soloHp : Spec.hp;
            Tempo = Spec.tempo;
            Step = GruntStep.Approach;
        }

        /// <summary>공격이 로봇의 어느 쪽으로 오는가.</summary>
        /// <summary>맞붙지 말고 35 거리에서 기다리게 한다. 등장하자마자 부른다.</summary>
        public void Hold() => Held = true;

        /// <summary>기다리던 적이 싸우러 들어온다. 겨누던 큰 탄은 취소된다.</summary>
        public void Release()
        {
            if (!Held) return;
            Held = false;
            ShellWindup = 0f;
            if (Step == GruntStep.Waiting) { Step = GruntStep.Approach; sprinting = false; }
        }

        /// <summary>큰 탄 한 발을 겨누기 시작한다. 다가오는 중이거나 기다리는 중에만 된다.</summary>
        public bool BeginShell()
        {
            if ((Step != GruntStep.Approach && Step != GruntStep.Waiting) || ShellWindup > 0f) return false;
            ShellWindup = Mathf.Max(0.0001f, Settings.shellWindup);
            Emit(GruntEventKind.ShellWindupStarted);
            return true;
        }

        void TickShell(float dt)
        {
            if (ShellWindup <= 0f) return;
            ShellWindup -= dt;
            if (ShellWindup > 0f) return;
            ShellWindup = 0f;
            Emit(GruntEventKind.ShellFired);
        }

        /// <summary>막이 바뀌는 사이: seconds 동안 물러서서 자세를 다시 잡는다. 하던 공격은 끊긴다.</summary>
        public void Regroup(float seconds)
        {
            if (!Alive || Finishing) return;
            Stop = 0f; ShellWindup = 0f; Breaker = false; BreakerAt = BreakerStage.None; passed = false;
            Step = GruntStep.Regroup;
            Timer = Mathf.Max(0.0001f, seconds);
        }

        /// <summary>마무리가 시작될 때: 하던 것을 모두 끊고 선다. 이후의 자세는 화면이 마무리 단계를 보고 잡는다.</summary>
        public void Halt()
        {
            if (!Alive) return;
            Stop = 0f; ShellWindup = 0f; Breaker = false; BreakerAt = BreakerStage.None; passed = false; Finishing = false;
            Step = GruntStep.Idle;
            Timer = 0f;
        }

        /// <summary>마무리의 마지막 일격이 끝났을 때: 체력과 상관없이 쓰러진다.</summary>
        public void Fall()
        {
            if (!Alive) return;
            Hp = 0f;
            Finish();
        }

        /// <summary>검과 방패를 부수는 일격을 시작한다(왼쪽 내려베기, 예고는 처음 나오는 공격만큼 길다). 하던 공격은 끊긴다.</summary>
        public void BeginBreaker()
        {
            if (!Alive || Finishing) return;
            Stop = 0f; ShellWindup = 0f; Breaker = true; passed = false;
            planned.Clear();
            Line = BossLine.None; lineFirst = false;
            // 막 전환(기획 문서 10절): 뒤로 크게 물러나 포효하고, 달려와 두 손으로 내리찍고, 힘겨루기 끝에 검이 부러진다.
            // 포는 1막에서 과부하로 터지지 않았어도 여기서 망가진 것으로 둔다(물러난 자리에서 떨쳐 내던진다).
            BreakCannon();
            Attack = GruntAttack.BigSlam;
            BreakerAt = BreakerStage.Retreat;
            Step = GruntStep.Regroup;
            drive = default;
            Pursuit = 0;
            PickDestination(2);
            breakerLeft = Spec.breakerBackMax;
            Timer = 0f;
        }

        /// <summary>
        /// 막 전환의 물러나기, 포효, 달려오기, 힘겨루기를 돈다. 내리찍기(Slam)는 보통 예고 단계(올림, 멈춤, 내려침)로 돌고, 닿으면 Impact가 힘겨루기를 시작한다.
        /// 이 틱을 여기서 다 썼으면 true.
        /// </summary>
        bool TickBreaker(float dt, Vector3 robot, bool guarding)
        {
            var s = Settings;
            var away = SkirmishMath.Flat(Position - robot);
            if (away == Vector3.zero) away = Vector3.forward;
            var gapV = Position - robot; gapV.y = 0f;
            float gap = gapV.magnitude;
            switch (BreakerAt)
            {
                case BreakerStage.Retreat:
                {
                    breakerLeft -= dt;
                    float want = s.engageDistance + Spec.breakerBack;
                    if (Pursuit == 2 && breakerLeft > 0f && Vector3.Distance(Position, fallbackPoint) > 0.5f)
                    {
                        Position = Vector3.MoveTowards(Position, fallbackPoint, Spec.breakerBackSpeed * dt);
                        if (Bounds != null) Position = Bounds(Position);
                        return true;
                    }
                    if (Pursuit == 0 && gap < want - 0.5f && breakerLeft > 0f)
                    {
                        var next = Position + away * Mathf.Min(Spec.breakerBackSpeed * dt, want - gap);
                        Position = Bounds != null ? Bounds(next) : next;
                        return true;
                    }
                    BreakerAt = BreakerStage.Roar;
                    Step = GruntStep.Idle;
                    breakerLeft = Spec.breakerRoar;
                    return true;
                }
                case BreakerStage.Roar:
                    breakerLeft -= dt;
                    if (breakerLeft > 0f) return true;
                    Pursuit = 0;
                    BreakerAt = BreakerStage.Charge;
                    Step = GruntStep.Approach;
                    breakerLeft = Spec.breakerChargeMax;
                    Emit(GruntEventKind.SprintStarted);
                    return true;
                case BreakerStage.Charge:
                {
                    breakerLeft -= dt;
                    float stop = Spec.breakerSlamDistance > 0f ? Spec.breakerSlamDistance : s.engageDistance;
                    if (gap > stop + 0.5f && breakerLeft > 0f)
                    {
                        var next = Position - away * Mathf.Min(Spec.breakerChargeSpeed * dt, gap - stop);
                        Position = Bounds != null ? Bounds(next) : next;
                        return true;
                    }
                    BreakerAt = BreakerStage.Slam;
                    Attack = GruntAttack.BigSlam;
                    holdFor = Spec.holdSeconds;
                    // 두 손으로 내리찍는 것은 보통 일격의 두 배 시간에 내려온다(결과가 정해진 장면이라 막기 판정이 너그러워도 된다. 거인의 무게가 보이게).
                    strikeFor = s.strikeSeconds * 2f;
                    phaseScale = Mathf.Max(1f, Spec.firstTimeScale);
                    Step = GruntStep.Rise;
                    Timer = s.riseSeconds * phaseScale;
                    Emit(GruntEventKind.TelegraphStarted);
                    return true;
                }
                case BreakerStage.Clash:
                    clashHeld &= guarding;
                    breakerLeft -= dt;
                    if (breakerLeft > 0f) return true;
                    Breaker = false;
                    BreakerAt = BreakerStage.None;
                    // 끝까지 막고 버텼으면 대검을 옆으로 흘려 내고, 보스는 자세가 반쯤 흔들린 채로 2막을 시작한다.
                    if (clashHeld && Spec.postureBreak > 0f) { Posture = Mathf.Max(Posture, Spec.postureBreak * Spec.breakerHeldPosture); postureQuiet = 0f; }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.WeaponsBroken);
                    return true;
            }
            return false;
        }

        /// <summary>다음 예고부터 이 순서로 공격한다(막마다 공격 목록이 다르다).</summary>
        public void SetAttacks(GruntAttack[] attacks)
        {
            attackList = attacks;
            attackIndex = 0;
            onceUsed = 0;
            // 막이 바뀌면 새 공격을 먼저 보여 주도록 기억을 지운다.
            planned.Clear();
            seenThisAct = 0;
        }

        /// <summary>다음에 칠 묶음을 정해 준다(시험, 확인용). 고르던 묶음은 버린다. 포로 시작하는 묶음이면 먼저 멀리 물러난다.</summary>
        public void Force(params GruntAttack[] sequence) => ForceAt(0f, sequence);

        /// <summary>같은 것인데 포를 쏠 때 서는 거리를 정해 준다. 0이면 멀리(shotDistance).</summary>
        public void ForceAt(float range, params GruntAttack[] sequence)
        {
            shotRange = Mathf.Max(0f, range);
            planned.Clear();
            chainIndex = 0; shotsInRow = 0;
            Line = BossLine.None; lineFirst = false;
            foreach (var a in sequence) planned.Enqueue(a);
            circleLeft = 0f; retreatFor = 0f; lureFor = 0f; skipSettle = false; settling = 0f;
        }

        /// <summary>같은 것인데 일격마다 박자와 종류를 정해 준다(던지는 물건, 빠른 충격파).</summary>
        public void ForceBeats(float range, params Beat[] beats)
        {
            ForceAt(range);
            foreach (var b in beats) planned.Enqueue(b);
        }

        /// <summary>다음에 칠 줄을 정해 준다(시험, 확인용). variants면 2막처럼 끝이 갈린다.</summary>
        public void ForceLine(BossLine line, bool variants = false)
        {
            planned.Clear();
            chainIndex = 0; shotsInRow = 0;
            circleLeft = 0f; retreatFor = 0f; lureFor = 0f; skipSettle = false; settling = 0f;
            Line = line; lineFirst = false;
            Compose(line, variants, false);
        }

        /// <summary>재기동 뒤에 막의 처음 체력에서 다시 시작할 때.</summary>
        public void StartAt(float hp) => Hp = Mathf.Clamp(hp, 1f, MaxHp);

        /// <summary>체력을 깎되 least와 <see cref="HpFloor"/> 아래로는 내리지 않는다. 실제로 깎인 양을 돌려준다.</summary>
        float Lose(float amount, float least)
        {
            float before = Hp;
            amount /= Mathf.Max(0.1f, Spec.toughness);
            Hp = Mathf.Max(Mathf.Min(Hp, Mathf.Max(least, HpFloor)), Hp - Mathf.Max(0f, amount));
            return before - Hp;
        }

        /// <summary>
        /// 일격이 로봇의 어느 쪽으로 오는가(막는 쪽). 막는 쪽을 동작에 맞춘다(2026-12-05 선우). 동작은 팀원이 의뢰서대로 만드는 것을 그대로 쓴다.
        /// 보스는 대검을 오른손에 쥐어서 앞손으로 휘두르는 베기는 보스의 오른쪽 = 로봇의 왼쪽에서 들어온다(Logs/motion-blade-all.txt의 칼끝 x로 잼).
        /// 왼쪽: 가로 베기(AN_swing ← GS_slash_1), 낮은 자세 베기(AN_low ← GS_slash_5), 미끄러져 베기(GS_slide_attack_1),
        /// 회전 베기(AN_spin ← GS_high_spin_attack_1. 한 바퀴 돌아 앞을 낮게 가로지를 때 보스의 오른쪽에서 왼쪽으로 간다. 2026-12-10 팀원 B 것으로 바꾸며 오른쪽에서 고침).
        /// 오른쪽: 반대쪽 가로 베기(AN_swing2 ← GS_slash_3), 돌아서며 가로 베기(GS_slash_4 앞 토막),
        /// 내려치기(AN_slam ← GS_attack_1. 거의 정수리에서 내려온다. 좌우 베기(줄 1)에서 가로 베기와 다른 쪽이어야 해서 오른쪽).
        /// 줄 파일의 일격은 프레임 표에서 쪽을 따로 정할 수 있다(<see cref="ChainBeatTime.side"/>, <see cref="Side"/>).
        /// </summary>
        public static PilotSide IncomingSide(GruntAttack attack) => attack == GruntAttack.Swing || attack == GruntAttack.LowCut || attack == GruntAttack.Slide || attack == GruntAttack.Sweep ? PilotSide.Left : PilotSide.Right;

        /// <summary>조종석의 방향 안내와 방패 자세 보정이 같은 일격에만 적용된다.</summary>
        public static bool DirectionalCut(GruntAttack attack) =>
            attack == GruntAttack.Slam || attack == GruntAttack.Swing || attack == GruntAttack.Backhand
            || attack == GruntAttack.TurnCut || attack == GruntAttack.LowCut || attack == GruntAttack.Slide;

        /// <summary>이 상태에서 주먹이 들어가는 비율. 0이면 닿지 않거나 튕긴다.</summary>
        public float PunchMultiplier()
        {
            switch (Step)
            {
                case GruntStep.Approach:
                case GruntStep.Guard:
                case GruntStep.Dead:
                case GruntStep.Waiting:
                case GruntStep.Regroup:
                    return 0f;
                case GruntStep.Stagger:
                    return 1f;
                case GruntStep.Idle:
                case GruntStep.Frozen:
                    return Spec.openOnlyWhenStaggered ? 0f : Settings.halfOpenMultiplier;
                default:
                    return Spec.openOnlyWhenStaggered ? 0f : 1f;
            }
        }

        /// <param name="robot">로봇의 위치(발).</param>
        /// <param name="guarding">왼팔이 막는 자세인가(기존 막기 판정의 결과).</param>
        /// <param name="guardSide">막는 팔이 덮고 있는 쪽.</param>
        public void Tick(float dt, Vector3 robot, bool guarding, PilotSide guardSide)
        {
            Events.Clear();
            TouchedNow = false;
            lastRobot = robot;
            if (!Alive || dt <= 0f) return;
            sinceHit += dt;
            if (Exhibition != null)
            {
                if (!guarding) GuardEnergy = Mathf.MoveTowards(GuardEnergy, 1f, Exhibition.guardRecovery * dt);
                chainLeft -= dt;
                if (Step != GruntStep.Stagger || chainLeft <= 0f) FistChain = 0;
                if (Step != GruntStep.Stagger) swordCounter = HeavyHit = false;
            }

            // 자세: 안 맞으면 다시 잡는다. 다 쌓였으면 공격을 마치고 서 있을 때 무너진다(예고와 일격은 끊지 않는다. 막아야 하는 것은 그대로다).
            BlockShow = Mathf.Max(0f, BlockShow - dt);
            postureResting = Mathf.Max(0f, postureResting - dt);
            postureQuiet += dt;
            if (Step != GruntStep.Stagger) postureBroke = false;
            if (Exhibition == null && postureQuiet > Spec.postureHold) Posture = Mathf.Max(0f, Posture - Spec.postureDecay * dt);
            if (!deferShieldBreak && Spec.postureBreak > 0f && Posture >= Spec.postureBreak && (Step == GruntStep.Idle || Step == GruntStep.Recover) && !Breaker && !Finishing)
                BreakPosture();

            // 대비: P1이 팔을 휘두르기 시작하는 것을 보면 옆으로 빠진다. 지칠수록(자세가 쌓일수록) 못 피한다.
            evadeCool = Mathf.Max(0f, evadeCool - dt);
            EvadeLeft = Mathf.Max(0f, EvadeLeft - dt);
            CoverLeft = Mathf.Max(0f, CoverLeft - dt);
            coverCool = Mathf.Max(0f, coverCool - dt);
            coverQuiet += dt;
            if (coverQuiet > 1f) coverCount = 0;
            if (Spec.evade > 0f && RobotSwinging && !wasSwinging && Step == GruntStep.Idle && evadeCool <= 0f && CoverLeft <= 0f && !Breaker && !Finishing)
            {
                evadeCool = Spec.evadeCooldown * 0.3f;
                if (Roll() < Spec.evade * (1f - PostureFraction))
                {
                    evadeCool = Spec.evadeCooldown;
                    EvadeLeft = 0.7f;
                    var away = SkirmishMath.Flat(Position - robot);
                    var side = Vector3.Cross(Vector3.up, away == Vector3.zero ? Vector3.forward : away);
                    float sign = Roll() < 0.5f ? -1f : 1f;
                    if (Avoid.HasValue)
                    {
                        float Near(Vector3 p) { var d = p - Avoid.Value; d.y = 0f; return d.magnitude; }
                        if (Near(Position + side * (sign * Spec.evadeDistance)) < Near(robot) - 2f) sign = -sign;
                    }
                    circleLeft = sign * Spec.evadeDistance;
                    retreatFor = 0f;
                    // 피한 뒤에는 바로 되받아친다.
                    planned.Clear();
                    Line = BossLine.None; lineFirst = false; chainIndex = 0;
                    planned.Enqueue(Roll() < 0.5f ? GruntAttack.Slam : GruntAttack.Swing);
                    Timer = Mathf.Max(Timer, 0.75f);
                    Emit(GruntEventKind.Evaded);
                }
            }
            wasSwinging = RobotSwinging;

            // 막는 자세를 같은 쪽으로 얼마나 유지했는지. 딱 맞춰 막기 판정에 쓴다.
            if (guarding && wasGuarding && guardSide == lastGuardSide) guardHeldFor += dt;
            else guardHeldFor = 0f;
            wasGuarding = guarding;
            lastGuardSide = guardSide;

            if (Stop > 0f)
            {
                // 타격 멈춤: 남은 시간만큼 적의 시간을 세우고, 넘친 시간만 흘려보낸다.
                Stop -= dt;
                if (Stop > 0f) return;
                dt = -Stop;
                Stop = 0f;
                if (Finishing) { Finish(); return; }
            }

            if (AdvanceDrive(dt)) return;
            if (Step != GruntStep.Stagger) droveThisOpening = false;
            if (Breaker && BreakerAt != BreakerStage.Slam && BreakerAt != BreakerStage.None && TickBreaker(dt, robot, guarding)) return;

            if (Step == GruntStep.Approach)
            {
                // 겨누는 동안에는 멈춰 선다.
                if (ShellWindup <= 0f)
                {
                    if (Spec.standStill && !Held) StandStill(robot); else Advance(dt, robot);
                }
                TickShell(dt);
                return;
            }
            if (Step == GruntStep.Waiting)
            {
                if (ShellWindup <= 0f)
                {
                    Chase(dt, robot);
                    if (FireShells)
                    {
                        shellCooldown -= dt;
                        if (shellCooldown <= 0f && BeginShell()) shellCooldown = Settings.shellEvery - Settings.shellWindup;
                    }
                }
                TickShell(dt);
                return;
            }
            // 돌진이 빗나가 지나친 동안에는 그 자리에 멈춰 있다.
            // 발놀림이 있는 보스는 공격 사이(서 있을 때)에만 걸어서 자리를 잡고, 공격하는 동안에는 발을 땅에 붙인다.
            if (Spec.plantFeet)
            {
                if (Step == GruntStep.Idle || Step == GruntStep.Regroup || Step == GruntStep.Guard) Footwork(dt, robot);
            }
            else if (Step != GruntStep.Frozen && !(passed && Step == GruntStep.Stagger)) Chase(dt, robot);

            // 포: 겨누는 동안(드는 단계, 멈춤) 조준선이 로봇을 따라온다. 내려치는 단계(쏘기 직전)에 들어가면 멈추고, 그 자리로 나간다.
            if (IsShot(Attack) && !Breaker && (Step == GruntStep.Rise || Step == GruntStep.Hold))
                AimPoint = Vector3.MoveTowards(AimPoint, robot, (Attack == GruntAttack.ChargedShot ? Spec.chargeTrack : Spec.shotTrack) * dt);

            // 뛰어 내려찍기와 미끄러져 베기는 내려치는 동안 몸이 실제로 간다(천천히 떠서 빨리 떨어진다 / 빨리 들어와서 선다).
            if (Step == GruntStep.Strike && !Breaker && leapTotal > 0f && Travels(Attack))
            {
                float k = Mathf.Clamp01(1f - (Timer - dt) / leapTotal);
                // 뛰어 내려찍기는 천천히 떠서 천천히 앉고, 미끄러져 베기는 빨리 들어와서 서고, 모아 돌진은 천천히 떠서 가장 빠를 때 닿는다.
                k = Attack == GruntAttack.JumpSlam ? k * k * (3f - 2f * k) : Attack == GruntAttack.Rush ? k * k : 1f - (1f - k) * (1f - k);   // 돌아서며 베기도 미끄러져 베기처럼
                Position = Vector3.Lerp(leapFrom, leapTo, k);
            }

            // 검을 잃은 뒤에는 막아 낸 상대를 뒤로 밀지 않는다. 쳐낸 순간에만 앞으로 쏠린다.
            bool staggered = Step == GruntStep.Stagger && !passed;
            if (Exhibition == null && staggered && !wasStaggered && Spec.recoil > 0f && FistCounterDistance <= 0f)
            {
                recoilDirection = SkirmishMath.Flat(Position - robot);
                recoilDistance = Spec.recoil;
                recoilLeft = recoilTotal = recoilDirection == Vector3.zero ? 0f : Spec.recoilSeconds;
            }
            wasStaggered = staggered;
            if (Step != GruntStep.Stagger) recoilLeft = 0f;
            if (recoilLeft > 0f)
            {
                float step = Mathf.Min(dt, recoilLeft);
                float speed = 2f * recoilDistance / recoilTotal * ((recoilLeft - step * 0.5f) / recoilTotal);
                float travel = speed * step;
                if (staggered && FistCounterDistance > 0f)
                {
                    // 방향과 이동량은 쳐낸 순간에 고정한다. 플레이어가 먼저 다가오면 일찍 멈춘다.
                    float room = Vector3.Dot(robot - Position, recoilDirection) - FistCounterDistance;
                    if (room <= travel) { travel = Mathf.Max(0f, room); recoilLeft = step; }
                }
                Position += recoilDirection * travel;
                recoilLeft -= dt;
            }

            if (Bounds != null && Step != GruntStep.Approach) Position = Bounds(Position);

            // 닿음 판정(ContactRules): 내려치는 동안 대검이나 발이 로봇에 닿았으면 남은 시간을 기다리지 않고 그 자리에서 판정한다.
            TouchImpact(guarding);
            Timer -= dt;
            // 한 틱에 여러 단계가 끝날 수 있다. 남은 시간은 다음 단계로 넘긴다.
            for (int guard = 0; Timer <= 0f && Alive && guard < 8; guard++)
            {
                switch (Step)
                {
                    case GruntStep.Idle:
                        // 자리를 잡을 때까지 기다린다(너무 오래 걸리면 그대로 시작한다).
                        if (lureFor > 0f) { Timer += 0.1f; break; }
                        // 칠 줄이 없으면(싸움의 첫 줄, 가드를 푼 뒤) 여기서 먼저 고른다. 물러나 서는 줄이면 물러난 뒤에 예고를 시작하게.
                        if (Spec.brain && planned.Count == 0)
                            Plan(attackList != null && attackList.Length > 0 ? attackList : Spec.attacks != null && Spec.attacks.Length > 0 ? Spec.attacks : new[] { GruntAttack.Slam });
                        if (Spec.plantFeet && !skipSettle && !Settled(robot) && settling < Spec.settleSeconds) { settling += 0.1f; Timer += 0.1f; break; }
                        settling = 0f; skipSettle = false;
                        BeginTelegraph();
                        break;
                    case GruntStep.Rise: Enter(GruntStep.Hold, holdFor * phaseScale); break;
                    case GruntStep.Hold: Enter(GruntStep.Strike, strikeFor * phaseScale); BeginStrike(); break;
                    case GruntStep.Strike:
                        // 닿음 판정: 다 내려쳤는데 아직 안 닿았으면 화면이 마지막 자세를 재어 올 때까지 조금 기다린다(그래도 안 닿으면 헛친 것).
                        if (AwaitTouch(dt, guarding)) break;
                        Impact(guarding, guardSide); break;
                    case GruntStep.Stagger:
                        // 지나쳤던 돌진은 돌아서서 제자리로 걸어온다.
                        if (passed) { passed = false; Enter(GruntStep.Recover, Settings.recoverSeconds * Tempo); break; }
                        Enter(GruntStep.Idle, AfterAttack()); break;
                    case GruntStep.Recover:
                        // 공격을 마칠 때마다 로봇 둘레를 조금 돈다(왼쪽, 오른쪽 번갈아).
                        Enter(GruntStep.Idle, AfterAttack()); break;
                    case GruntStep.Regroup:
                        Enter(GruntStep.Idle, Settings.idleSeconds); break;
                    case GruntStep.Frozen:
                        // 기다리던 적은 풀려나도 다시 기다린다.
                        if (Held) { Step = GruntStep.Waiting; Timer = 0f; shellCooldown = Settings.shellEvery - Settings.shellWindup; }
                        else Enter(GruntStep.Idle, Settings.idleSeconds);
                        break;
                    case GruntStep.Guard:
                        Emit(GruntEventKind.GuardReleased);
                        BeginTelegraph();
                        break;
                }
            }
        }

        /// <summary>P1의 주먹이 몸통에 닿았을 때. damage는 잽 25, 훅 35 같은 원래 피해.</summary>
        public PunchResult Punch(float damage, bool deferFall = false)
        {
            if (Driven || Step == GruntStep.Approach || Step == GruntStep.Waiting || Step == GruntStep.Dead || Finishing) return PunchResult.OutOfReach;
            // 피하는 중에는 닿지 않는다.
            if (EvadeLeft > 0f) return PunchResult.OutOfReach;
            if (Step == GruntStep.Guard || PunchMultiplier() <= 0f)
            {
                // 보스는 틈 밖에서 맞으면 대검으로 막아 낸다. 조금은 들어가고, 막아 낸 만큼 자세가 흔들린다.
                if (TakesPosture)
                {
                    Lose(damage * Spec.postureChip, 1f);
                    // 대검을 헬기 쪽으로 세워 포를 가리는 동안에는 P1 쪽이 비어 두 배로 흔들린다.
                    AddPosture(damage * (CoverLeft > 0f ? 2f : 1f));
                    BlockShow = Spec.postureBlockShow;
                }
                pokesRecent = Mathf.Min(pokesRecent + 1, 6);
                Emit(GruntEventKind.PunchBounced);
                return PunchResult.Bounced;
            }
            HeavyHit = false;
            if (Exhibition != null && Step == GruntStep.Stagger && damage > 0f)
            {
                if (FistCounterDistance > 0f)
                {
                    FistChain = FistChain % 4 + 1;
                    chainLeft = Exhibition.punchChainSeconds;
                    damage *= SkirmishSettings.FistBonus(FistChain);
                    HeavyHit = FistChain == 4;
                }
                else if (swordCounter)
                {
                    damage *= Exhibition.swordCounterBonus;
                    HeavyHit = true;
                    swordCounter = false;
                }
            }
            float applied = Lose(damage * PunchMultiplier(), 0f);
            Emit(GruntEventKind.PunchHit, applied);
            if (applied > 0f) DriveBack();
            if (Hp <= 0f)
            {
                Hp = 0f;
                // 시연에서는 마지막 일격의 연출이 끝나면 세션이 Fall을 딱 한 번 부른다.
                if (deferFall) { Halt(); return PunchResult.Finished; }
                Finishing = true;
                Stop = Settings.finishStopSeconds;
                if (Stop <= 0f) Finish();
                return PunchResult.Finished;
            }
            Stop = Settings.hitStopSeconds * (HeavyHit ? 1.5f : 1f);
            // 가드는 튕겨남이나 회복이 끝나기를 기다리지 않고 그 자리에서 바로 굳힌다.
            guardMeter += applied;
            float threshold = guardsDone == 0 && Spec.firstGuardDamage > 0f ? Spec.firstGuardDamage : Spec.guardEveryDamage;
            if (Spec.guardEveryDamage > 0f && Step != GruntStep.Frozen && guardMeter >= threshold)
            {
                guardMeter = 0f;
                cannonMeter = 0f;
                guardsDone++;
                Step = GruntStep.Guard;
                Timer = Solo ? Settings.guardSecondsSolo : Settings.guardSeconds;
                Emit(GruntEventKind.GuardClosed);
            }
            return PunchResult.Hit;
        }

        /// <summary>지금 맞으면 막아 내면서 자세 피해가 쌓이는 상태인가. 다가오는 중, 막이 바뀌는 사이, 검·방패를 부수는 일격, 튕겨난 동안은 아니다.</summary>
        bool TakesPosture => Spec.postureBreak > 0f && Spec.openOnlyWhenStaggered && !Breaker && !Finishing
                             && (Step == GruntStep.Idle || Step == GruntStep.Rise || Step == GruntStep.Hold || Step == GruntStep.Strike
                                 || Step == GruntStep.Recover || Step == GruntStep.Frozen);

        void BreakPosture()
        {
            deferShieldBreak = false;
            Posture = 0f;
            postureBroke = true;
            postureResting = Spec.postureRest;
            brokeSinceLine = true;
            Step = GruntStep.Stagger;
            Timer = Spec.postureStagger;
            // 기획 9절: 자세가 무너지면 대검을 짚고 앞으로 무릎을 꿇는다(뒤로 밀려나지 않는다). 튕겨날 때의 밀림(recoil)이 무너짐에도 걸려
            // 무릎 꿇는 0.5초 동안 5m 밀려났고, 땅에 묶인 발 위로 몸만 미끄러져 무릎 꿇은 다리가 앞으로 7m 뻗었다(2026-12-12). 헛침과 같이 밀지 않는다.
            wasStaggered = true;
            Emit(GruntEventKind.GuardBroken);
        }

        // 일반 막기와 정확한 막기를 섞어도 된다. 별도 판정인 포탄 발사를 근접 막기 실패로 세지 않는다.
        bool CompletesGuard(bool chained) =>
            !chained && (!Spec.comboFlow || !missedGuard);

        void GuardReaction(bool chained, float recover, bool perfect, float opening)
        {
            if (CompletesGuard(chained)) Enter(GruntStep.Stagger, opening);
            else Enter(GruntStep.Recover, recover);
            Emit(perfect ? GruntEventKind.PerfectBlocked : GruntEventKind.Blocked);
        }

        // 방패를 계속 들어도 막을 수 있다. 내려 쉬거나 쳐내면 자세를 무너뜨리는 힘을 회복한다.
        void ExhibitionBlock(bool chained, float recover, bool perfect)
        {
            if (!perfect || chainIndex <= 1) perfectRun = 0;
            if (perfect)
            {
                perfectRun++;
                GuardEnergy = 1f;
                AddPosture(Spec.postureBreak * (perfectRun > 1 ? 0.5f : 0.35f));
            }
            else
            {
                AddPosture(Spec.postureBreak * 0.1f * GuardEnergy);
                GuardEnergy = Mathf.Max(0f, GuardEnergy - Exhibition.guardCost);
            }

            bool complete = CompletesGuard(chained);
            bool fullLine = perfectRun >= 2 && perfectRun == chainIndex && complete;
            // 중간에 게이지가 차도 다음 틱의 자동 무릎 꿇기가 남은 일격을 취소하지 않게 한다.
            deferShieldBreak = !complete && Spec.postureBreak > 0f && Posture >= Spec.postureBreak;
            if (complete && Spec.postureBreak > 0f && (Posture >= Spec.postureBreak || fullLine))
            {
                planned.Clear();
                BreakPosture();
            }
            else if (!complete) Enter(GruntStep.Recover, recover);
            else Enter(GruntStep.Stagger, Mathf.Max(3f, Settings.staggerSeconds) + (perfect ? Settings.perfectBonus : 0f));

            swordCounter = perfect && Step == GruntStep.Stagger;
            Emit(perfect ? GruntEventKind.PerfectBlocked : GruntEventKind.Blocked);
        }

        void AddPosture(float amount)
        {
            postureQuiet = 0f;
            if (postureResting > 0f) return;
            if (amount > 0f) deferShieldBreak = false;
            Posture = Mathf.Min(Spec.postureBreak, Posture + Mathf.Max(0f, amount));
        }

        /// <summary>P2의 포가 맞았을 때. 체력은 조금만 깎고, 가드 중이면 가드를 연다.</summary>
        public void CannonHit(float damage)
        {
            if (!Alive || Finishing || damage <= 0f) return;
            // 서 있는 보스에게 포를 퍼부으면 대검을 헬기 쪽으로 세워 가린다. 가리는 동안 포는 자세를 흔들지 못한다.
            if (CoverLeft > 0f) return;
            if (Spec.coverHits > 0 && Step == GruntStep.Idle && coverCool <= 0f && !Breaker)
            {
                coverQuiet = 0f;
                if (++coverCount >= Spec.coverHits)
                {
                    coverCount = 0;
                    CoverLeft = Spec.coverSeconds;
                    coverCool = Spec.coverSeconds + 6f;
                    BlockShow = Spec.coverSeconds;
                    Timer = Mathf.Max(Timer, Spec.coverSeconds);
                    Emit(GruntEventKind.Covered);
                    return;
                }
            }
            // 틈 밖의 보스에게는 튕기지만, 자세는 조금씩 흔든다(P1의 검과 같이 쌓인다).
            if (TakesPosture) AddPosture(Spec.postureCannon);
            // 대검을 든 동안 퍼부으면 예고가 흔들린다. P1이 막기 쉬워진다.
            if (Spec.shakeHits > 0 && !Shaken && !Breaker && (Step == GruntStep.Rise || Step == GruntStep.Hold)
                && (Attack == GruntAttack.Slam || Attack == GruntAttack.Swing || Attack == GruntAttack.BigSlam || Attack == GruntAttack.Feint))
            {
                Shake = Mathf.Min(1f, Shake + 1f / Spec.shakeHits);
                if (Shaken) Emit(GruntEventKind.Shaken);
            }
            // 보스는 튕겨난 동안에만, 그 대신 온전히 들어간다.
            float share = !Spec.openOnlyWhenStaggered ? Settings.cannonHpMultiplier : Step == GruntStep.Stagger ? 1f : 0f;
            // 포로는 쓰러지지 않는다.
            Lose(damage * share, 1f);
            if (Step != GruntStep.Guard) return;
            cannonMeter += damage;
            if (cannonMeter < Settings.guardBreakDamage) return;
            cannonMeter = 0f;
            Step = GruntStep.Stagger;
            Timer = Settings.guardBreakStagger;
            Emit(GruntEventKind.GuardBroken);
        }

        /// <summary>
        /// P2의 강한 탄이 맞았을 때(보스). 피해는 언제나 들어가고, 예고 중이든 아니든 seconds 동안 튕겨난다.
        /// 아직 다가오는 중이면 안 맞는다.
        /// </summary>
        public bool StrongHit(float damage, float seconds)
        {
            if (!Alive || Finishing || Step == GruntStep.Approach || Step == GruntStep.Waiting) return false;
            // 막이 바뀌는 사이와 검·방패를 부수는 일격은 끊지 못한다.
            if (Step == GruntStep.Regroup || Breaker) return false;
            // 쓰러뜨리는 것은 P1의 몫이다.
            Lose(damage, 1f);
            Timer = Step == GruntStep.Stagger ? Mathf.Max(Timer, seconds) : seconds;
            Step = GruntStep.Stagger;
            Emit(GruntEventKind.StrongHit, damage);
            return true;
        }

        /// <summary>
        /// 받아친 포탄이 보스에게 되돌아와 맞았다. 피해가 온전히 들어가고(이것으로 쓰러지지는 않는다) seconds 동안 틈이 열린다. 치던 묶음은 끊긴다.
        /// </summary>
        public bool Reflected(float damage, float seconds)
        {
            if (!Alive || Finishing || Step == GruntStep.Approach || Step == GruntStep.Waiting || Step == GruntStep.Regroup || Breaker) return false;
            Lose(damage, 1f);
            planned.Clear();
            Timer = Step == GruntStep.Stagger ? Mathf.Max(Timer, seconds) : seconds;
            Step = GruntStep.Stagger;
            // 멀리서 맞은 것이라 로봇에게서 더 밀려나지 않는다.
            wasStaggered = true;
            return true;
        }

        /// <summary>아군 드론이 붙어 멈춰 세운다. 끝나면 기본 자세로 돌아간다.</summary>
        public void Freeze(float seconds)
        {
            if (!Alive || Finishing || seconds <= 0f) return;
            Step = GruntStep.Frozen;
            Timer = seconds;
            ShellWindup = 0f;
            Emit(GruntEventKind.Frozen);
        }

        /// <summary>마무리 한 방의 멈춤이 끝난 순간: 뒤로 밀려나며 쓰러진다.</summary>
        void Finish()
        {
            Finishing = false;
            Stop = 0f;
            Step = GruntStep.Dead;
            Timer = 0f;
            var away = SkirmishMath.Flat(Position - lastRobot);
            Position += (away == Vector3.zero ? Vector3.forward : away) * Settings.finishKnockback;
            Emit(GruntEventKind.Down, Settings.finishKnockback);
        }

        Vector3 StandPoint(Vector3 robot)
        {
            if (Pursuit == 1 && Ranging) return fallbackPoint;
            var away = SkirmishMath.Flat(Position - robot);
            if (away == Vector3.zero) away = Vector3.forward;
            float distance = Held ? Settings.waitDistance : Settings.engageDistance + (Step == GruntStep.Regroup ? Settings.regroupBack : 0f)
                + (retreatFor > 0f ? Spec.backstep : 0f) + (Ranging ? Mathf.Max(0f, StandRange - Settings.engageDistance) : 0f);
            var p = robot + away * distance;
            p.y = Position.y;
            return p;
        }

        void Advance(float dt, Vector3 robot)
        {
            var s = Settings;
            var stand = StandPoint(robot);
            float left = Vector3.Distance(Position, stand);
            if (!sprinting && left <= s.sprintDistance)
            {
                sprinting = true;
                Emit(GruntEventKind.SprintStarted);
            }
            float step = (sprinting ? s.sprintSpeed : s.walkSpeed) * dt;
            if (left > step) { Position = Vector3.MoveTowards(Position, stand, step); return; }
            Position = stand;
            if (Held)
            {
                Step = GruntStep.Waiting;
                Timer = 0f;
                shellCooldown = s.shellEvery - s.shellWindup;
                return;
            }
            Step = GruntStep.Idle;
            Timer = s.idleSeconds;
            Emit(GruntEventKind.Arrived);
        }

        /// <summary>제자리에 서 있다가 로봇이 맞붙는 거리 안으로 오면 기본 자세로 싸움을 시작한다.</summary>
        void StandStill(Vector3 robot)
        {
            var flat = Position - robot;
            flat.y = 0f;
            if (flat.magnitude > Settings.engageDistance) return;
            Step = GruntStep.Idle;
            Timer = Settings.idleSeconds;
            Emit(GruntEventKind.Arrived);
        }

        float circleLeft, circleSign = -1f, settling;
        bool skipSettle;
        /// <summary>줄 안에서 다음 일격이 서 있던 자리에서 바로 들어오는 것이라, 그때까지 걷지 않고 서 있는다.</summary>
        bool HoldGround => skipSettle && chainIndex > 0 && planned.Count > 0 && FromWhereItStands(planned.Peek());
        /// <summary>걸어가서 자리를 잡지 않고 서 있던 곳에서 바로 하는 공격(뛰어 내려찍기, 미끄러져 베기, 땅 울림).</summary>
        static bool FromWhereItStands(GruntAttack attack) => attack == GruntAttack.JumpSlam || attack == GruntAttack.Slide || attack == GruntAttack.Quake || attack == GruntAttack.TurnCut;

        /// <summary>보스가 이 점(헬기 자리)에 로봇보다 가까워지는 쪽으로는 돌지 않는다. 헬기 밑으로 들어가면 P2의 눈에서 기수에 가린다.</summary>
        public Vector3? Avoid;

        /// <summary>다음에 로봇 둘레를 돌 거리(부호가 방향). 왼쪽과 오른쪽을 번갈아 고르되, Avoid에 가까워지는 쪽이면 반대로 돈다.</summary>
        float NextCircle()
        {
            if (!Spec.plantFeet || Spec.circle <= 0f) return 0f;
            circleSign = Spec.brain ? (Roll() < 0.5f ? -1f : 1f) : -circleSign;
            if (Avoid.HasValue)
            {
                var away = SkirmishMath.Flat(Position - lastRobot);
                var side = Vector3.Cross(Vector3.up, away == Vector3.zero ? Vector3.forward : away);
                float Near(Vector3 p) { var d = p - Avoid.Value; d.y = 0f; return d.magnitude; }
                if (Near(Position + side * (circleSign * Spec.circle)) < Near(lastRobot) - 2f) circleSign = -circleSign;
            }
            return circleSign * Spec.circle * (Spec.brain ? 0.7f + 0.6f * Roll() : 1f);
        }

        // ── 판단 ──
        // 보스는 공격을 하나씩 순서대로 꺼내지 않는다. 묶음(패턴)을 하나 고르고, 그 묶음을 다 치면 다시 고른다.
        // 고를 때 보는 것: 로봇이 물러나서 헛친 적이 있는가, 잇달아 막혔는가, 어느 공격이 들어갔는가, P2가 예고를 흔들었는가, 지금 거리.
        // 묶음마다 이동이 딸려 있다: 바로 몰아치기(이동 없음), 옆으로 돌기, 한 발 물러났다 들어오기.

        enum MoveStyle { Press, Circle, Back, Lure, Far }
        /// <summary>줄(묶음) 하나. range는 그 줄에서 포를 쏠 때 서는 거리(0 = 멀리).</summary>
        struct Combo { public GruntAttack[] attacks; public MoveStyle move; public float pause, weight, range; }
        Vector3 lurePoint;
        float lureFor;
        /// <summary>줄에 남은 일격들. 일격마다 박자와 종류가 딸려 있다(<see cref="Beat"/>).</summary>
        sealed class BeatQueue
        {
            readonly Queue<Beat> queue = new Queue<Beat>();
            /// <summary>마지막으로 꺼낸 일격(지금 치는 것).</summary>
            public Beat Last;
            public int Count => queue.Count;
            public GruntAttack Peek() => queue.Peek().attack;
            public Beat PeekBeat() => queue.Peek();
            public void Enqueue(GruntAttack attack) => queue.Enqueue(new Beat { attack = attack });
            public void Enqueue(Beat beat) => queue.Enqueue(beat);
            public GruntAttack Dequeue() { Last = queue.Dequeue(); return Last.attack; }
            public void Clear() => queue.Clear();
            /// <summary>맨 앞의 일격을 다른 공격으로 바꾼다(박자는 그대로).</summary>
            public void ReplaceHead(GruntAttack attack)
            {
                var all = queue.ToArray();
                queue.Clear();
                all[0].attack = attack;
                foreach (var b in all) queue.Enqueue(b);
            }
        }

        readonly BeatQueue planned = new BeatQueue();
        readonly List<Combo> options = new List<Combo>();
        // 줄(문서 7절)
        readonly List<KeyValuePair<BossLine, float>> lineOptions = new List<KeyValuePair<BossLine, float>>();
        int linesSeen, flurriesDone, meleeSinceRange, rangeAfter = -1, rushesDone;
        bool lineFirst, openedSecond, brokeSinceLine;
        BossLine lastLine;
        uint rng;
        int blocksInRow, whiffsRecent, shakesRecent, thrustsDodged, patternsSinceSwarm = 9, seenThisAct;
        GruntAttack lastLead = (GruntAttack)255, lastHit = (GruntAttack)255;
        MoveStyle nextMove;
        float nextPause, retreatFor;
        /// <summary>지금 치고 있는 묶음에 남은 공격의 수(확인용).</summary>
        public int PlannedLeft => planned.Count;
        /// <summary>지금까지 고른 묶음의 수(확인용).</summary>
        public int Patterns { get; private set; }

        float Roll()
        {
            if (rng == 0) rng = (uint)Spec.brainSeed * 2654435761u + 1u;
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFF) / (float)0x1000000;
        }

        /// <summary>다음 묶음을 고른다. pool은 이 막에서 쓸 수 있는 공격이다.</summary>
        /// <summary>쓸 수 있는 공격만 남긴다: 포가 망가졌으면 쏘기를 뺀다(다 빠지면 내려치기).</summary>
        GruntAttack[] Usable(GruntAttack[] pool)
        {
            if (!CannonBroken || pool == null) return pool;
            var keep = Array.FindAll(pool, a => !IsShot(a));
            return keep.Length > 0 ? keep : new[] { GruntAttack.Slam };
        }

        void Plan(GruntAttack[] pool)
        {
            pool = Usable(pool);
            Patterns++;
            chainIndex = 0;
            shotsInRow = 0;
            options.Clear();
            if (Spec.onlyLine != null && Spec.onlyLine.Length > 0)
            {
                foreach (var a in Spec.onlyLine) planned.Enqueue(a);
                shotRange = Spec.onlyLineRange;
                nextMove = MoveStyle.Press; nextPause = 0.3f;
                Line = BossLine.None; lineFirst = false;
                return;
            }
            if (LineMode || Spec.onlyDoc != BossLine.None) { PlanLine(); return; }
            Line = BossLine.None; lineFirst = false;
            var flat = Position - lastRobot; flat.y = 0f;
            bool far = flat.magnitude > Settings.engageDistance + 3f;
            float range = 0f;
            void Add(float weight, MoveStyle move, float pause, params GruntAttack[] sequence)
            {
                if (weight <= 0f) return;
                bool shotCounted = false;
                foreach (var a in sequence)
                {
                    if (Array.IndexOf(pool, a) < 0) return;
                    if (a == GruntAttack.AimHeli && Solo) return;
                    // 포는 한 묶음에 여러 발이 들어 있다. 한 번만 센다.
                    if (a == GruntAttack.Shot) { if (shotCounted) continue; shotCounted = true; }
                    // 이 막에서 아직 안 보여 준 공격은 먼저 보여 준다.
                    if ((seenThisAct & (1 << (int)a)) == 0) weight *= 2.5f;
                }
                // 같은 것으로 시작하는 묶음을 연달아 고르지 않는다.
                if (sequence[0] == lastLead) weight *= 0.35f;
                options.Add(new Combo { attacks = sequence, move = move, pause = pause, weight = weight, range = range });
            }
            // 몰아치기: 왼쪽 오른쪽을 섞어 연달아.
            Add(0.7f, MoveStyle.Press, 0f, GruntAttack.Slam, GruntAttack.Swing);
            Add(0.7f, MoveStyle.Press, 0f, GruntAttack.Swing, GruntAttack.Slam);
            // 같은 쪽 두 번: 방금 들어간 쪽이면 더 자주.
            Add(lastHit == GruntAttack.Slam ? 1.6f : 0.4f, MoveStyle.Press, 0.2f, GruntAttack.Slam, GruntAttack.Slam);
            Add(lastHit == GruntAttack.Swing ? 1.6f : 0.4f, MoveStyle.Press, 0.2f, GruntAttack.Swing, GruntAttack.Swing);
            // 옆으로 돌아서 한 번.
            Add(0.7f, MoveStyle.Circle, 0.5f, GruntAttack.Slam);
            Add(0.7f, MoveStyle.Circle, 0.5f, GruntAttack.Swing);
            // 잘 막으면 속인다.
            Add(0.4f + 0.5f * blocksInRow, MoveStyle.Circle, 0.4f, GruntAttack.Feint);
            Add(0.3f + 0.4f * blocksInRow, MoveStyle.Press, 0.2f, GruntAttack.Swing, GruntAttack.Feint);
            // 물러나서 피하면 돌진으로 쫓는다. 돌진을 잘 피하면 덜 쓴다.
            Add((0.4f + 1.2f * whiffsRecent + (far ? 1f : 0f)) / (1f + thrustsDodged), MoveStyle.Back, 0.3f, GruntAttack.Thrust);
            // 잘 막으면 딱 맞춰야 하는 큰 것을 섞는다. 물러났다가 들어오며.
            Add(0.4f + 0.3f * blocksInRow, MoveStyle.Back, 0.8f, GruntAttack.BigSlam);
            // P2가 예고를 흔들면 헬기를 노린다.
            Add(0.25f + 0.9f * shakesRecent, MoveStyle.Circle, 0.4f, GruntAttack.AimHeli);
            // 유인: 멀리 걸어가서 기다린다. 따라오면 그 자리에서 싸움이 이어진다(싸움터를 넓게 쓴다).
            if (Spec.lure > 0f && Spec.plantFeet)
            {
                Add(0.7f, MoveStyle.Lure, 0.2f, GruntAttack.Slam, GruntAttack.Swing);
                Add(0.5f, MoveStyle.Lure, 0.2f, GruntAttack.Swing);
                Add(0.4f, MoveStyle.Lure, 0.4f, GruntAttack.BigSlam);
            }
            // ── 1인 보스의 묶음(2026-12-04). 공격 목록에 그 공격이 있는 막에서만 나온다. ──
            // 세 번 연달아: 왼쪽 오른쪽을 섞는다. 마지막을 막아야 틈이 난다.
            Add(0.9f, MoveStyle.Press, 0f, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Slam);
            Add(0.9f, MoveStyle.Press, 0f, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Swing);
            Add(0.6f, MoveStyle.Circle, 0.2f, GruntAttack.Swing, GruntAttack.Swing, GruntAttack.Slam);
            // 발차기로 끊고 벤다. 틈 밖에서 두드릴수록 자주.
            Add(0.8f + 0.5f * pokesRecent, MoveStyle.Press, 0f, GruntAttack.Kick, GruntAttack.Slam);
            Add(0.4f + 0.4f * pokesRecent, MoveStyle.Press, 0f, GruntAttack.Kick, GruntAttack.Swing, GruntAttack.Slam);
            Add(0.4f, MoveStyle.Press, 0f, GruntAttack.Slam, GruntAttack.Kick, GruntAttack.Swing);
            // 잘 막으면 막아도 들어오는 회전 베기를 섞는다. 연속기의 끝에 붙이기도 한다.
            Add(0.5f + 0.4f * blocksInRow, MoveStyle.Circle, 0.3f, GruntAttack.Sweep);
            Add(0.3f + 0.3f * blocksInRow, MoveStyle.Press, 0.1f, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Sweep);
            // 물러나서 피하면 미끄러져 들어오며 벤다.
            Add(0.4f + 1f * whiffsRecent + (far ? 1.2f : 0f), MoveStyle.Press, 0.2f, GruntAttack.Slide, GruntAttack.Slam);
            Add(0.3f + 0.8f * whiffsRecent + (far ? 1f : 0f), MoveStyle.Press, 0.2f, GruntAttack.Slide);
            // 멀면 뛰어서 들어온다. 가까우면 한 발 물러났다가 뛴다.
            Add(0.8f + (far ? 1.5f : 0f), MoveStyle.Back, 0.5f, GruntAttack.JumpSlam);
            Add(0.5f + (far ? 0.8f : 0f), MoveStyle.Back, 0.4f, GruntAttack.JumpSlam, GruntAttack.Swing);
            // 연속기의 끝이 딱 맞춰야 하는 큰 것.
            Add(0.3f + 0.3f * blocksInRow, MoveStyle.Press, 0.2f, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.BigSlam);
            if (Spec.lure > 0f && Spec.plantFeet) Add(0.5f, MoveStyle.Lure, 0.3f, GruntAttack.JumpSlam);
            // 자폭 떼는 가끔만.
            Add(patternsSinceSwarm >= 3 ? 0.35f : 0f, MoveStyle.Back, 0.6f, GruntAttack.CallSwarm);
            // ── 왼팔 포(2026-12-05). 근접 묶음을 몇 번 친 뒤부터 쓴다. 포만 쏘는 줄은 하나뿐이고, 나머지는 근접과 엮여 있고 마무리가 있다. ──
            float gun = !CannonBroken && Patterns > Spec.shotAfterPatterns && patternsSinceShot >= Spec.shotRest ? 1f : 0f;
            // 물러나서 세 발, 모아 쏘기로 끝낸다(받아치면 긴 틈).
            Add(gun * (0.45f + (far ? 0.5f : 0f)), MoveStyle.Far, 0.3f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            // 베고 빠지며 쏘기: 두 번 베고(막아도 끊기지 않는다) 뒷걸음으로 달려 물러나 두 발, 모아 쏘기로 끝낸다.
            Add(gun * 0.9f, MoveStyle.Press, 0f, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            Add(gun * 0.6f, MoveStyle.Press, 0f, GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            // 포로 묶어 두고 뛰어든다: 멀리서 세 발을 쏘고 그 자리에서 뛰어 내려찍는다(뛰어 내려찍기가 있는 막부터).
            Add(gun * 0.8f, MoveStyle.Far, 0.3f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.JumpSlam);
            // 쏘고 들어오기: 조금만 물러나 두 발을 쏘고, 미끄러져 들어와 베고, 내려쳐서 끝낸다.
            range = Spec.shotMidDistance;
            Add(gun * 0.9f, MoveStyle.Far, 0.2f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam);
            // 차서 밀어내고 쏘고 들어오기: 틈 밖에서 두드릴수록 자주.
            Add(gun * (0.4f + 0.4f * pokesRecent), MoveStyle.Press, 0f, GruntAttack.Kick, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide);
            range = 0f;
            // ── 모아 돌진(2026-12-05). 멀리 물러나 추진기를 모았다가 곧게 들어온다. 포와 같이 "물러나 서는 줄"로 센다. ──
            // 포로 몰아넣고 돌진: 세 발을 걸어서 피하게 해 놓고, 더 물러나 모았다가 들어온다.
            Add(gun * 0.9f, MoveStyle.Far, 0.3f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Rush);
            // 돌진하고 그 자리에서 내려친다. 멀리 있으면 더 자주.
            Add(gun * (0.6f + (far ? 0.6f : 0f)), MoveStyle.Far, 0.3f, GruntAttack.Rush, GruntAttack.Slam);
            Add(gun * 0.4f, MoveStyle.Far, 0.3f, GruntAttack.Rush);
            // ── 땅 울림(2026-12-05). 걸어도 물러나도 닿는다. 움직여서 피하는 것들 사이에 섞는다. ──
            // 물러나서 헛치게 하면 발을 구른다.
            Add(0.45f + 0.5f * whiffsRecent, MoveStyle.Press, 0.2f, GruntAttack.Quake);
            // 발을 구르고 바로 벤다(방패를 든 쪽을 다시 골라야 한다).
            Add(0.5f, MoveStyle.Press, 0f, GruntAttack.Quake, GruntAttack.Swing, GruntAttack.Slam);
            // 뒤로 빠지게 해 놓고 발을 구른다.
            Add(0.4f + 0.3f * whiffsRecent, MoveStyle.Circle, 0.2f, GruntAttack.Sweep, GruntAttack.Quake);
            // 포를 걸어서 피하는 로봇을 땅 울림으로 잡는다. 모아 돌진이 있으면 그 뒤에 들어온다(걷고, 버티고, 다시 걷는다).
            Add(gun * 0.7f, MoveStyle.Far, 0.3f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Quake);
            Add(gun * 0.7f, MoveStyle.Far, 0.3f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Quake, GruntAttack.Rush);
            // ── 구조물 던지기(2026-12-05). 물러나서 던진다. 떨어지는 자리를 벗어나게 해 놓고 그다음 것을 넣는다. ──
            Add(gun * 0.8f, MoveStyle.Far, 0.3f, GruntAttack.Throw, GruntAttack.JumpSlam);
            Add(gun * 0.7f, MoveStyle.Far, 0.3f, GruntAttack.Throw, GruntAttack.Rush);
            Add(gun * 0.6f, MoveStyle.Far, 0.3f, GruntAttack.Throw, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
            // 베고 빠지며 던진다.
            Add(gun * 0.6f, MoveStyle.Press, 0f, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Throw, GruntAttack.Quake);

            if (options.Count == 0)
            {
                // 쓸 수 있는 묶음이 없으면(공격이 하나뿐인 보스 등) 목록의 것을 차례로.
                planned.Enqueue(pool[attackIndex++ % pool.Length]);
                nextMove = MoveStyle.Circle; nextPause = 0f;
                return;
            }
            float total = 0f;
            foreach (var o in options) total += o.weight;
            float pick = Roll() * total;
            var chosen = options[options.Count - 1];
            foreach (var o in options)
            {
                pick -= o.weight;
                if (pick <= 0f) { chosen = o; break; }
            }
            foreach (var a in chosen.attacks) planned.Enqueue(a);
            nextMove = chosen.move; nextPause = chosen.pause;
            shotRange = chosen.range;
            lastLead = chosen.attacks[0];
            patternsSinceSwarm = Array.IndexOf(chosen.attacks, GruntAttack.CallSwarm) >= 0 ? 0 : patternsSinceSwarm + 1;
            // 포가 든 줄이면(어디에 들었든) 다시 센다.
            patternsSinceShot = Array.Exists(chosen.attacks, StandsOff) ? 0 : patternsSinceShot + 1;
            // 기억은 조금씩 흐려진다.
            pokesRecent = Mathf.Max(0, pokesRecent - 2);
            whiffsRecent = Mathf.Max(0, whiffsRecent - 1);
            shakesRecent = Mathf.Max(0, shakesRecent - 1);
        }

        static bool IsRangedLine(BossLine line) => line == BossLine.Barrage || line == BossLine.Wreck || line == BossLine.Quake || line == BossLine.Rush
                                                   || line == BossLine.ShootIn || line == BossLine.CutShoot || line == BossLine.ShootRush;

        /// <summary>그 줄이 지금 보스 체력에서 풀려 있나.</summary>
        bool Unlocked(BossLine line)
        {
            float hp = MaxHp > 0f ? Hp / MaxHp : 1f;
            if (Spec.lines != null)
                foreach (var g in Spec.lines)
                    if (g.line == line && hp <= g.at + 0.0005f) return true;
            return false;
        }

        float LineWeight(BossLine line, bool far)
        {
            switch (line)
            {
                case BossLine.PushCut: return 0.8f + 0.4f * pokesRecent + (far ? 0.8f : 0f);    // 틈 밖에서 두드리면 차서 끊는다. 물러나 있으면 쫓는다
                case BossLine.Offbeat: return 0.9f + 0.2f * blocksInRow;
                case BossLine.ShieldBreak: return 0.8f + 0.3f * blocksInRow;                       // 잘 막으면 막기로는 안 되는 것을
                case BossLine.SweepEnd: return 0.8f + 0.3f * blocksInRow;
                case BossLine.Rush: return 1f + (far ? 0.6f : 0f);
                case BossLine.Quake: return 1f + 0.4f * whiffsRecent;                              // 물러나서 피하면 물러나도 닿는 것을
                case BossLine.ShootIn: case BossLine.CutShoot: return 1.1f;                   // 포만 따로 쏘는 것보다 근접과 엮은 줄이 먼저다
                case BossLine.ShootRush: return 0.6f;
                default: return 1f;
            }
        }

        /// <summary>
        /// 다음 줄을 고른다(문서 7절 "어느 줄이 언제 나오나", 8절). 보스 체력에 따라 풀린 줄 가운데서:
        /// 2막에 들어선 뒤의 첫 줄은 땅 울림, 난무는 정해진 체력에서 한 번씩, 새로 풀린 줄은 먼저 보여 주고,
        /// 그 밖에는 근접 줄을 두세 번 친 뒤(또는 자세가 무너졌다 일어선 뒤)에 뒤로 크게 빠져 원거리 줄을 쓴다. 같은 줄을 잇달아 쓰지 않는다.
        /// </summary>
        void PlanLine()
        {
            float hp = MaxHp > 0f ? Hp / MaxHp : 1f;
            bool second = hp <= Spec.variantsAt + 0.0005f;
            var flat = Position - lastRobot; flat.y = 0f;
            bool far = flat.magnitude > Settings.engageDistance + 6f;
            if (rangeAfter < 0) rangeAfter = Spec.meleeBeforeRange + (Roll() < 0.5f ? 1 : 0);
            var pick = Spec.onlyDoc;
            if (pick == BossLine.None && second && !openedSecond)
            {
                openedSecond = true;
                if (Unlocked(BossLine.Quake)) pick = BossLine.Quake;
            }
            if (pick == BossLine.None && Spec.flurryAt != null && flurriesDone < Spec.flurryAt.Length && hp <= Spec.flurryAt[flurriesDone] + 0.0005f && Unlocked(BossLine.Flurry))
            {
                flurriesDone++;
                pick = BossLine.Flurry;
            }
            // 새로 풀린 줄(문서의 열 개)은 먼저 보여 준다. 포를 엮은 줄은 섞여 나올 때 처음 보면 된다.
            if (pick == BossLine.None && Spec.lines != null)
                foreach (var g in Spec.lines)
                {
                    if (g.line == BossLine.Flurry || g.line == BossLine.None || (int)g.line > 10) continue;
                    if (CannonBroken && IsCannonLine(g.line)) continue;
                    if (hp <= g.at + 0.0005f && (linesSeen & (1 << (int)g.line)) == 0) { pick = g.line; break; }
                }
            if (pick == BossLine.None)
            {
                bool wantRange = meleeSinceRange >= rangeAfter || brokeSinceLine;
                for (int pass = 0; pass < 3 && lineOptions.Count == 0 && Spec.lines != null; pass++)
                    foreach (var g in Spec.lines)
                    {
                        if (g.line == BossLine.Flurry || g.line == BossLine.None || hp > g.at + 0.0005f) continue;
                        if (CannonBroken && IsCannonLine(g.line)) continue;
                        // 첫 바퀴: 원하는 거리의 줄 가운데 방금 친 것이 아닌 것. 둘째: 거리를 가리지 않는다. 셋째: 아무것이나.
                        if (pass == 0 && IsRangedLine(g.line) != wantRange) continue;
                        if (pass < 2 && g.line == lastLine) continue;
                        lineOptions.Add(new KeyValuePair<BossLine, float>(g.line, LineWeight(g.line, far)));
                    }
                float total = 0f;
                foreach (var o in lineOptions) total += o.Value;
                float roll = Roll() * total;
                pick = lineOptions.Count > 0 ? lineOptions[lineOptions.Count - 1].Key : BossLine.LeftRight;
                foreach (var o in lineOptions)
                {
                    roll -= o.Value;
                    if (roll <= 0f) { pick = o.Key; break; }
                }
                lineOptions.Clear();
            }
            int bit = 1 << (int)pick;
            Line = pick;
            lineFirst = (linesSeen & bit) == 0;
            linesSeen |= bit;
            lastLine = pick;
            brokeSinceLine = false;
            if (IsRangedLine(pick))
            {
                meleeSinceRange = 0;
                patternsSinceShot = 0;
                rangeAfter = Spec.meleeBeforeRange + (Roll() < 0.5f ? 1 : 0);
            }
            else { meleeSinceRange++; patternsSinceShot++; }
            Compose(pick, second, far);
            lastLead = planned.Count > 0 ? planned.Peek() : GruntAttack.Slam;
            pokesRecent = Mathf.Max(0, pokesRecent - 2);
            whiffsRecent = Mathf.Max(0, whiffsRecent - 1);
            shakesRecent = Mathf.Max(0, shakesRecent - 1);
        }

        /// <summary>
        /// 줄의 일격들을 대기열에 넣는다(문서 7절의 표). `–`는 바로 이어지고 `…`는 한 박자(<see cref="GruntSpec.beatRest"/>) 쉰다.
        /// variants(2막)면 줄의 끝이 갈린다. far면 로봇이 멀리 있어서 밀어내고 베기가 차지 않고 미끄러져 들어온다.
        /// 자루 치기(1번의 끝 갈림)는 동작이 없어서 아직 넣지 않는다.
        /// </summary>
        void Compose(BossLine line, bool variants, bool far)
        {
            float r = Spec.beatRest;
            nextMove = MoveStyle.Press; nextPause = 0.2f; shotRange = 0f;
            void B(GruntAttack attack, float rest = 0f, float hold = 0f, int kind = 0) =>
                planned.Enqueue(new Beat { attack = attack, rest = rest, hold = hold, kind = (byte)kind });
            switch (line)
            {
                case BossLine.LeftRight:
                    nextMove = MoveStyle.Circle;
                    B(GruntAttack.Slam); B(GruntAttack.Swing);
                    break;
                case BossLine.PushCut:
                    if (far) { B(GruntAttack.Slide); B(GruntAttack.Slam); }
                    else { B(GruntAttack.Kick); B(GruntAttack.Slam, r); }
                    break;
                case BossLine.Offbeat:
                    B(GruntAttack.Slam, 0f, Spec.dragHold); B(GruntAttack.Swing, r, Spec.quickHold); B(GruntAttack.Slam);
                    break;
                case BossLine.ShieldBreak:
                    nextPause = Spec.stanceSeconds;
                    B(GruntAttack.Swing); B(GruntAttack.LowCut); B(GruntAttack.BigSlam, r);
                    break;
                case BossLine.SweepEnd:
                    nextMove = MoveStyle.Circle; nextPause = Spec.stanceSeconds;
                    B(GruntAttack.Swing); B(GruntAttack.Backhand);
                    if (variants && Roll() < 0.4f) B(GruntAttack.Slam, r); else B(GruntAttack.Sweep, r);
                    break;
                case BossLine.Flurry:
                    nextMove = MoveStyle.Back; nextPause = Spec.stanceSeconds * 2f;
                    B(GruntAttack.Slam); B(GruntAttack.Swing); B(GruntAttack.Slam); B(GruntAttack.Swing, r);
                    if (Roll() < 0.4f) B(GruntAttack.Sweep, r); else B(GruntAttack.BigSlam, r);
                    break;
                case BossLine.Barrage:
                    nextMove = MoveStyle.Far; nextPause = 0.3f;
                    for (int i = 0; i < 2 * Mathf.Max(1, Spec.burst); i++) B(GruntAttack.Shot);
                    B(GruntAttack.ChargedShot);
                    break;
                case BossLine.Wreck:
                    nextMove = MoveStyle.Far; nextPause = 0.3f;
                    B(GruntAttack.Throw, 0f, 0f, Roll() < 0.5f ? 1 : 0); B(GruntAttack.Throw, r, 0f, Roll() < 0.5f ? 1 : 0); B(GruntAttack.Rush, r);
                    break;
                case BossLine.Quake:
                    nextMove = MoveStyle.Far; nextPause = 0.3f;
                    // 2026-12-12 선우(발 구르기가 어색하다, 충격파는 없애야겠다): 충격파 둘을 빼고 뛰어 내려찍기 둘로 친다. 첫째는 물러난 자리에서 뛰어들고,
                    // 둘째는 내려앉은 자리에서 곧바로(버티기가 짧게) 한 번 더 뛴다. 다른 박자 둘, 마지막은 자리를 벗어나는 답은 그대로다.
                    B(GruntAttack.JumpSlam); B(GruntAttack.JumpSlam, r, Spec.quickHold);
                    break;
                case BossLine.Rush:
                    nextMove = MoveStyle.Far; nextPause = 0.3f;
                    B(GruntAttack.Rush); B(GruntAttack.TurnCut);
                    break;
                case BossLine.ShootIn:
                    nextMove = MoveStyle.Far; shotRange = Spec.shotMidDistance;
                    B(GruntAttack.Shot); B(GruntAttack.Shot); B(GruntAttack.Slide); B(GruntAttack.Slam);
                    break;
                case BossLine.CutShoot:
                    B(GruntAttack.Swing); B(GruntAttack.Slam); B(GruntAttack.Shot); B(GruntAttack.Shot); B(GruntAttack.ChargedShot);
                    break;
                case BossLine.ShootRush:
                    nextMove = MoveStyle.Far; nextPause = 0.3f;
                    B(GruntAttack.Shot); B(GruntAttack.Shot); B(GruntAttack.Shot); B(GruntAttack.Rush, r);
                    break;
                default:
                    B(GruntAttack.Slam);
                    break;
            }
        }

        /// <summary>
        /// 공격 하나를 마치고 서는 시간을 돌려주고, 그동안의 이동을 정한다.
        /// 묶음이 남아 있으면 짧게 서고 바로 다음 것을 친다. 묶음을 다 쳤으면 다음 묶음을 고르고 그 묶음의 이동(돌기, 물러났다 들어오기)을 한다.
        /// </summary>
        float AfterAttack()
        {
            if (!Spec.brain)
            {
                circleLeft = NextCircle();
                return Settings.idleSeconds * Tempo;
            }
            if (planned.Count > 0 && IsShot(Attack) && IsShot(planned.Peek()))
            {
                // 거리는 보스가 정한다: 로봇이 바짝 다가왔으면 쏘던 것을 그만두고 맞붙는다.
                // 남은 포만 버린다. 줄의 마무리(들어와서 베기)는 그대로 친다.
                var near = Position - lastRobot; near.y = 0f;
                if (near.magnitude < Settings.engageDistance + Spec.shotCloseIn)
                    while (planned.Count > 0 && IsShot(planned.Peek())) planned.Dequeue();
            }
            if (Pursuit == 1 && !Ranging) Pursuit = 0;
            if (planned.Count == 0 && StartPursuit()) return 0.3f;
            if (planned.Count > 0)
            {
                circleLeft = 0f; retreatFor = 0f;
                // 밀어내고 베기의 끝 갈림(2막): 차인 로봇이 멀리 물러나 있으면 내려치지 않고 미끄러져 들어와 벤다.
                if (Line == BossLine.PushCut && Attack == GruntAttack.Kick && planned.Peek() == GruntAttack.Slam && Hp <= MaxHp * Spec.variantsAt + 0.01f)
                {
                    var gap = Position - lastRobot; gap.y = 0f;
                    if (gap.magnitude > Settings.engageDistance + Mathf.Max(2f, Spec.reachMiss * 0.6f)) planned.ReplaceHead(GruntAttack.Slide);
                }
                // 쏘고 나서 들어오는 일격(뛰어 내려찍기, 미끄러져 베기)은 걸어가서 자리를 잡지 않고 쏘던 자리에서 바로 들어온다.
                if (FromWhereItStands(planned.Peek())) skipSettle = true;
                if (IsShot(Attack) && IsShot(planned.Peek()))
                {
                    // 이어 쏘는 발은 자리를 다시 잡지 않고 바로 겨눈다. 세 발마다, 그리고 모아 쏘기 앞에서 한 박자 쉰다.
                    skipSettle = true;
                    bool pause = planned.Peek() == GruntAttack.ChargedShot || shotsInRow % Mathf.Max(1, Spec.burst) == 0;
                    return (pause ? Spec.burstPause : Spec.shotGap) * Tempo;
                }
                // 이 일격과 다음 일격이 다 줄 파일 속이면 따로 서 있지 않는다(쉼과 `–`·`…`의 차이는 줄 파일 속에 있다).
                if (chainRecover >= 0f && ChainTime(Line, chainIndex + 1, planned.Peek(), out _)) return 0f;
                return (Spec.comboGap + planned.PeekBeat().rest) * Tempo;
            }
            var pool = attackList != null && attackList.Length > 0 ? attackList
                : Spec.attacks != null && Spec.attacks.Length > 0 ? Spec.attacks : new[] { GruntAttack.Slam };
            Plan(pool);
            circleLeft = nextMove == MoveStyle.Circle ? NextCircle() : 0f;
            retreatFor = nextMove == MoveStyle.Back && Spec.plantFeet ? 0.9f : 0f;
            lureFor = 0f;
            // 뛰어 내려찍기와 미끄러져 베기는 걸어가서 자리를 잡지 않고 서 있던 곳에서 바로 들어온다(물러나 서는 줄의 첫 충격파는 물러난 뒤에 한다).
            if (planned.Count > 0 && FromWhereItStands(planned.Peek()) && !Ranging) skipSettle = true;
            if (nextMove == MoveStyle.Lure)
            {
                // 로봇에게서 멀어지는 쪽, 왼쪽, 오른쪽 가운데 싸움터 안에서 가장 멀리 갈 수 있는 쪽으로 간다(벽에 막힌 쪽은 고르지 않는다).
                var away = SkirmishMath.Flat(Position - lastRobot);
                if (away == Vector3.zero) away = Vector3.forward;
                var side = Vector3.Cross(Vector3.up, away);
                Vector3 best = Position; float far = 0f;
                foreach (var direction in new[] { away, (away + side).normalized, (away - side).normalized, side, -side })
                {
                    var p = Position + direction * Spec.lure;
                    if (Bounds != null) p = Bounds(p);
                    if (Avoid.HasValue)
                    {
                        // 헬기 밑으로는 가지 않는다.
                        var under = p - Avoid.Value; under.y = 0f;
                        if (under.magnitude < 25f) continue;
                    }
                    float d = Vector3.Distance(p, Position) + Roll() * 3f;
                    if (d > far) { far = d; best = p; }
                }
                if (far > Spec.lure * 0.5f) { lurePoint = best; lureFor = Spec.lureWait + far / Mathf.Max(0.1f, Spec.footSpeed); }
                else circleLeft = NextCircle();
            }
            return (Settings.idleSeconds + nextPause) * Tempo;
        }

        /// <summary>일어난 일을 기억한다(다음 묶음을 고를 때 쓴다).</summary>
        void Remember(GruntEventKind kind)
        {
            switch (kind)
            {
                case GruntEventKind.Blocked:
                case GruntEventKind.PerfectBlocked: blocksInRow = Mathf.Min(blocksInRow + 1, 4); break;
                case GruntEventKind.RobotHit: blocksInRow = 0; lastHit = Attack; break;
                case GruntEventKind.Whiffed: whiffsRecent = Mathf.Min(whiffsRecent + 2, 4); break;
                case GruntEventKind.ThrustPassed: thrustsDodged = Mathf.Min(thrustsDodged + 1, 3); whiffsRecent = 0; break;
                case GruntEventKind.Shaken: shakesRecent = Mathf.Min(shakesRecent + 2, 4); break;
            }
        }

        /// <summary>맞붙는 자리에 거의 와 있나.</summary>
        bool Settled(Vector3 robot)
        {
            if (lureFor > 0f || retreatFor > 0f || Mathf.Abs(circleLeft) >= 0.5f) return false;
            var stand = StandPoint(robot);
            // 싸움터 끝에 막혀 더 못 물러나면 거기가 자리다.
            if (Bounds != null && Ranging) stand = Bounds(stand);
            return Vector3.Distance(Position, stand) < 1.5f;
        }

        /// <summary>공격 사이의 걸음: 먼저 로봇 둘레를 돌 만큼 돌고(옆걸음), 맞붙는 거리로 다가가거나 물러선다. 걷는 빠르기를 넘지 않는다.</summary>
        void Footwork(float dt, Vector3 robot)
        {
            // 피할 때는 평소 걸음의 두 배 가까이로 빠진다. 포를 쏘러 물러날 때는 뒷걸음으로 달린다.
            float step = (Ranging ? Mathf.Max(Spec.footSpeed, Spec.shotBackSpeed) : Spec.footSpeed * (EvadeLeft > 0f ? 1.8f : 1f)) * dt;
            retreatFor = Mathf.Max(0f, retreatFor - dt);
            if (HoldGround) return;
            if (lureFor > 0f)
            {
                // 유인: 정해 둔 자리로 걸어가서 로봇이 맞붙는 거리 안으로 올 때까지 기다린다.
                lureFor -= dt;
                Position = Vector3.MoveTowards(Position, lurePoint, step);
                var gap = Position - robot; gap.y = 0f;
                bool arrived = Vector3.Distance(Position, lurePoint) < 1f;
                if (arrived && gap.magnitude <= Settings.engageDistance + 3f) lureFor = 0f;      // 따라왔다: 여기서 싸운다
                else if (lureFor <= 0f)
                {
                    // 안 따라왔다: 돌진이 있으면 돌진으로 들어가고, 없으면 걸어서 돌아간다.
                    lureFor = 0f;
                    var pool = attackList != null && attackList.Length > 0 ? attackList : Spec.attacks;
                    bool jump = pool != null && Array.IndexOf(pool, GruntAttack.JumpSlam) >= 0;
                    if (jump || (pool != null && Array.IndexOf(pool, GruntAttack.Thrust) >= 0 && gap.magnitude <= Settings.engageDistance + Spec.thrustLunge + 8f))
                    {
                        planned.Clear();
                        planned.Enqueue(jump ? GruntAttack.JumpSlam : GruntAttack.Thrust);
                        Timer = 0f;
                        skipSettle = true;
                    }
                }
                return;
            }
            if (Mathf.Abs(circleLeft) > 0.01f)
            {
                var away = SkirmishMath.Flat(Position - robot);
                var side = Vector3.Cross(Vector3.up, away == Vector3.zero ? Vector3.forward : away);
                float go = Mathf.Min(step, Mathf.Abs(circleLeft)) * Mathf.Sign(circleLeft);
                Position += side * go;
                circleLeft -= go;
                step -= Mathf.Abs(go);
                if (step <= 0f) return;
            }
            Position = Vector3.MoveTowards(Position, StandPoint(robot), step);
        }

        /// <summary>일격의 순간 로봇이 대검이 닿지 않는 곳까지 물러나 있나.</summary>
        bool OutOfReach()
        {
            // 닿음 판정 중이면 실제로 닿았는지가 곧 닿는 거리다.
            if (touchJudging) return !touchReached;
            if (Spec.reachMiss <= 0f) return false;
            var flat = Position - lastRobot;
            flat.y = 0f;
            return flat.magnitude > Settings.engageDistance + Spec.reachMiss;
        }

        void Chase(float dt, Vector3 robot)
        {
            var stand = StandPoint(robot);
            if (Vector3.Distance(Position, stand) < 0.01f) return;
            Position = Vector3.MoveTowards(Position, stand, Settings.chaseSpeed * dt);
        }

        /// <summary>이번 예고가 시작될 때 로봇이 있던 자리. 걸어서 피하는 돌진이 이 자리를 노린다.</summary>
        Vector3 telegraphRobot;

        /// <summary>예고가 시작될 때의 (보스 → 로봇) 선에서 로봇이 지금 옆으로 벗어난 거리.</summary>
        float WalkedAside()
        {
            var line = SkirmishMath.Flat(telegraphRobot - Position);
            if (line == Vector3.zero) return 0f;
            var moved = lastRobot - telegraphRobot;
            moved.y = 0f;
            return Mathf.Abs(Vector3.Dot(moved, Vector3.Cross(Vector3.up, line)));
        }

        void BeginTelegraph()
        {
            telegraphRobot = lastRobot;
            Shake = 0f;
            ChargeLevel = 0;
            bool follow = false;
            strikeFor = Settings.strikeSeconds;
            var attacks = Usable(attackList != null && attackList.Length > 0 ? attackList
                : Spec.attacks != null && Spec.attacks.Length > 0 ? Spec.attacks : new[] { GruntAttack.Slam });
            Attack = GruntAttack.Slam;
            if (Spec.brain)
            {
                if (planned.Count == 0) Plan(attacks);
                Attack = planned.Dequeue();
                if ((int)Attack < 31) seenThisAct |= 1 << (int)Attack;
                follow = Spec.comboFlow && chainIndex > 0;
                if (!follow) missedGuard = false;
                chainIndex++;
            }
            else for (int tries = 0; tries < attacks.Length; tries++)
            {
                var next = attacks[attackIndex % attacks.Length];
                attackIndex++;
                // 헬기를 노림과 자폭 떼 부르기는 한 막에 한 번. 혼자 할 때는 헬기를 노리지 않는다.
                bool once = Spec.specialsOnce && (next == GruntAttack.AimHeli || next == GruntAttack.CallSwarm);
                if (once && ((onceUsed & (1 << (int)next)) != 0 || (Solo && next == GruntAttack.AimHeli))) continue;
                if (once) onceUsed |= 1 << (int)next;
                Attack = next;
                break;
            }
            // 포: 묶음의 첫 발은 지금 로봇이 있는 자리를 겨누고, 이어 쏘는 발은 조준선을 이어 간다.
            bool nextShot = Attack == GruntAttack.Shot && shotsInRow > 0;
            if (IsShot(Attack)) { if (shotsInRow == 0) AimPoint = lastRobot; shotsInRow++; }
            else shotsInRow = 0;
            switch (Attack)
            {
                case GruntAttack.Feint:
                    holdFor = Spec.feintHold;
                    feintSide = Spec.feintSides != null && Spec.feintSides.Length > 0 ? Spec.feintSides[feintCount++ % Spec.feintSides.Length] : PilotSide.Left;
                    break;
                case GruntAttack.AimHeli: holdFor = Spec.aimHold; break;
                case GruntAttack.CallSwarm: holdFor = Spec.swarmHold; break;
                case GruntAttack.BigSlam:
                    holdFor = Spec.bigHolds != null && Spec.bigHolds.Length > 0 ? Spec.bigHolds[bigCount++ % Spec.bigHolds.Length] : Spec.holdSeconds;
                    if (Line != BossLine.None || ForceCharge > 0)
                    {
                        // 줄 안의 모아 베기: 1막에서는 늘 두 단계, 2막에서는 모으는 단계가 매번 다르다. 많이 모을수록 오래 든다.
                        ChargeLevel = ForceCharge > 0 ? Mathf.Clamp(ForceCharge, 1, 3) : Hp <= MaxHp * Spec.variantsAt + 0.01f ? 1 + Mathf.Min(2, (int)(Roll() * 3f)) : 2;
                        if (Spec.bigHolds != null && Spec.bigHolds.Length >= 3)
                        {
                            float low = Mathf.Min(Spec.bigHolds[0], Spec.bigHolds[1], Spec.bigHolds[2]), high = Mathf.Max(Spec.bigHolds[0], Spec.bigHolds[1], Spec.bigHolds[2]);
                            holdFor = ChargeLevel == 1 ? low : ChargeLevel == 3 ? high : Spec.bigHolds[0] + Spec.bigHolds[1] + Spec.bigHolds[2] - low - high;
                        }
                    }
                    break;
                case GruntAttack.Thrust: holdFor = Spec.thrustHold; break;
                case GruntAttack.Kick: holdFor = Spec.kickHold; break;
                case GruntAttack.Sweep: holdFor = Spec.sweepHold; break;
                case GruntAttack.JumpSlam: holdFor = Spec.jumpHold; strikeFor = Spec.jumpSeconds; break;
                case GruntAttack.Slide: holdFor = Spec.slideHold; strikeFor = Spec.slideSeconds; break;
                case GruntAttack.TurnCut: holdFor = Spec.slideHold; strikeFor = Spec.slideSeconds; break;
                case GruntAttack.Shot: holdFor = nextShot ? Spec.shotHoldNext : Spec.shotHold; break;
                case GruntAttack.ChargedShot: holdFor = Spec.chargeHold; break;
                case GruntAttack.Rush:
                    // 모은 정도: 한 단계(흰빛, 짧게 모으고 빠르게 온다)부터 세 단계까지. 처음 나올 때는 두 단계(붉은빛).
                    ChargeLevel = ForceCharge > 0 ? Mathf.Clamp(ForceCharge, 1, 3) : !LineMode || rushesDone == 0 ? 2 : Roll() < 0.4f ? 1 : Roll() < 0.6f ? 2 : 3;
                    rushesDone++;
                    holdFor = Spec.rushStage * ChargeLevel;
                    strikeFor = ChargeLevel == 1 ? Spec.rushQuickSeconds : Spec.rushSeconds;
                    break;
                case GruntAttack.Quake: holdFor = Spec.quakeHold; break;
                case GruntAttack.Throw: holdFor = Spec.throwHold; break;
                default: holdFor = Spec.holdSeconds; break;
            }
            // 박자: 들고 오래 끄는 일격, 바로 나오는 일격.
            if (Spec.brain && planned.Last.hold > 0f) holdFor *= planned.Last.hold;
            ForceCharge = 0;
            int bit = 1 << (int)Attack;
            // 처음 나올 때는 예고가 길다. 줄로 싸울 때는 줄 단위로(처음 나오는 줄은 일격마다 길다), 아니면 공격 단위로.
            bool first = Line != BossLine.None ? lineFirst : (attacksSeen & bit) == 0;
            phaseScale = Mathf.Max(0.1f, TelegraphScale) * Tempo * (first ? Mathf.Max(1f, Spec.firstTimeScale) : 1f)
                         * (nextShot ? Spec.shotTempo : follow && !IsShot(Attack) ? Spec.comboTempo : 1f);
            attacksSeen |= bit;
            // 줄 파일의 일격: 줄 파일 속 박자대로 들고, 버티고, 친다. 예고를 늘려야 하면(처음 나오는 줄, 로봇이 많이 상함) 다 든 자세로 그만큼 더 버틴다.
            if (ChainTime(Line, chainIndex, Attack, out var beatTime))
            {
                float speed = Mathf.Max(0.1f, Spec.chainSpeed);
                float rise = Mathf.Max(0.05f, beatTime.rise / speed), hold = beatTime.hold / speed;
                float longer = Mathf.Max(0.1f, TelegraphScale) * (first ? Mathf.Max(1f, Spec.firstTimeScale) : 1f);
                holdFor = hold + (rise + hold) * Mathf.Max(0f, longer - 1f);
                strikeFor = Mathf.Max(0.05f, beatTime.strike / speed);
                chainRecover = Mathf.Max(0.05f, beatTime.recover / speed) * Tempo;
                chainSide = beatTime.side;
                phaseScale = Tempo;
                Enter(GruntStep.Rise, rise * Tempo);
            }
            else
            {
                chainRecover = -1f;
                chainSide = 0;
                Enter(GruntStep.Rise, Settings.riseSeconds * phaseScale);
            }
            Emit(GruntEventKind.TelegraphStarted);
        }

        /// <summary>줄 파일의 일격이 거두는 시간(템포를 곱한 초). 줄 파일의 일격이 아니면 -1.</summary>
        float chainRecover = -1f;

        /// <summary>지금 줄의 beat째(1부터) 일격이 줄 파일에 있고 공격이 표와 같으면 그 박자(<see cref="GruntSpec.chainTimes"/>).</summary>
        bool ChainTime(BossLine line, int beat, GruntAttack attack, out ChainBeatTime time)
        {
            time = default;
            if (!Spec.brain || line == BossLine.None || Spec.chainTimes == null) return false;
            foreach (var t in Spec.chainTimes)
                if (t.line == line && t.beat == beat && t.attack == attack) { time = t; return true; }
            return false;
        }

        /// <summary>내려치는 동안 몸이 실제로 가는 공격.</summary>
        static bool Travels(GruntAttack attack) => attack == GruntAttack.JumpSlam || attack == GruntAttack.Slide || attack == GruntAttack.Rush || attack == GruntAttack.TurnCut;

        /// <summary>내려치기 시작하는 순간: 뛰어 내려찍기는 지금 로봇이 있는 자리를 겨누고, 미끄러져 베기는 맞붙는 거리까지 들어온다. 모아 돌진은 지금 로봇이 있는 자리로 곧게 간다.</summary>
        void BeginStrike()
        {
            leapTotal = 0f;
            if (Breaker || !Travels(Attack)) return;
            var gap = Position - lastRobot; gap.y = 0f;
            var away = gap.sqrMagnitude > 1e-4f ? gap.normalized : Vector3.forward;
            leapFrom = Position;
            takeoffRobot = lastRobot;
            if (Attack == GruntAttack.JumpSlam) leapTo = lastRobot + away * Mathf.Min(Spec.jumpLand, Mathf.Max(gap.magnitude, 1f));
            else if (Attack == GruntAttack.Rush) leapTo = Position - away * Mathf.Max(0f, gap.magnitude - Spec.rushStop);
            else leapTo = Position - away * Mathf.Clamp(gap.magnitude - Settings.engageDistance, 0f, Spec.slideLunge);
            leapTo.y = Position.y;
            if (Bounds != null) leapTo = Bounds(leapTo);
            leapTotal = Mathf.Max(0.02f, Timer);
            // 천천히 떠서 점점 빨라졌을 때 닿는 순간의 빠르기(m/s).
            leapSpeed = 2f * Vector3.Distance(leapFrom, leapTo) / leapTotal;
        }

        /// <summary>헛쳐서 열린 틈: 튕겨난 것이 아니므로 뒤로 밀려나지 않는다.</summary>
        void Open(float seconds)
        {
            planned.Clear();
            Enter(GruntStep.Stagger, seconds);
            wasStaggered = true;
            Emit(GruntEventKind.Whiffed);
        }

        void Impact(bool guarding, PilotSide guardSide)
        {
            var s = Settings;
            // 닿아서 일찍 판정이 났으면 그 자리에 선다(로봇에 부딪힌 자리를 지나 내려앉지 않는다).
            if (leapTotal > 0f && !Breaker && Travels(Attack)) { if (!touchJudging) Position = leapTo; leapTotal = 0f; }
            bool chained = Spec.comboFlow && planned.Count > 0;
            // 줄 파일의 일격은 줄 파일 속 거두는 움직임만큼 거둔다(그 끝이 곧 다음 일격을 드는 움직임의 시작이다).
            float recover = chainRecover >= 0f ? chainRecover : (chained ? Spec.comboRecover : s.recoverSeconds) * Tempo;
            if (Breaker)
            {
                // 두 손 내리찍기가 닿았다: 막든 안 막든 피해는 없고, 대검을 방패에 눌러 힘겨루기를 한다. 끝에 검이 부러진다(TickBreaker).
                BreakerAt = BreakerStage.Clash;
                Step = GruntStep.Hold;
                Timer = Spec.breakerClash;
                breakerLeft = Spec.breakerClash;
                clashHeld = guarding;
                return;
            }
            if (IsShot(Attack))
            {
                bool charged = Attack == GruntAttack.ChargedShot;
                // 과부하: 열이 한계를 넘은 채로 모아 쏘면 포탄 대신 포가 터진다. 보스는 크게 휘청이고(긴 틈), 그 뒤로 포를 쓰지 않는다.
                if (charged && Spec.cannonHeatLimit > 0f && CannonHeat >= Spec.cannonHeatLimit && !CannonBroken)
                {
                    CannonBroken = true;
                    planned.Clear();
                    Line = BossLine.None; lineFirst = false;
                    Enter(GruntStep.Stagger, Spec.cannonBurstStagger);
                    wasStaggered = true;
                    Emit(GruntEventKind.CannonBurst);
                    return;
                }
                CannonHeat += charged ? Spec.cannonHeatCharged : Spec.cannonHeatShot;
                // 포탄이 나간다. 맞았는지는 교전 규칙이 포탄을 날려서 본다.
                Enter(GruntStep.Recover, (charged ? s.recoverSeconds * 1.5f : Spec.shotRecover) * Tempo);
                Emit(GruntEventKind.CannonFired, charged ? 1f : 0f);
                return;
            }
            if (Attack == GruntAttack.Quake || Attack == GruntAttack.Throw)
            {
                // 충격과 구조물은 교전 규칙이 실제로 보낸다. 맞았는지는 거기서 본다.
                Enter(GruntStep.Recover, recover);
                Emit(Attack == GruntAttack.Quake ? GruntEventKind.QuakeStruck : GruntEventKind.Thrown);
                return;
            }
            // 물러나 있으면 대검이 닿지 않는다. 피해도 없고 틈도 없다(틈은 막아야 난다).
            if ((Attack == GruntAttack.Slam || Attack == GruntAttack.Swing || Attack == GruntAttack.BigSlam || Attack == GruntAttack.Kick || Attack == GruntAttack.Slide
                 || Attack == GruntAttack.LowCut || Attack == GruntAttack.Backhand || Attack == GruntAttack.TurnCut) && OutOfReach())
            {
                Enter(GruntStep.Recover, recover);
                Emit(GruntEventKind.Whiffed);
                return;
            }
            switch (Attack)
            {
                case GruntAttack.CallSwarm:
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.SwarmCalled);
                    return;
                case GruntAttack.AimHeli:
                    // P1이 오른쪽(헬기 쪽)으로 막아 주면 튕겨난다. 아니면 헬기로 나간다(로봇 피해는 없다).
                    if (guarding && guardSide == PilotSide.Right)
                    {
                        Enter(GruntStep.Stagger, s.staggerSeconds);
                        Emit(GruntEventKind.Blocked);
                        return;
                    }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.HeliShot);
                    return;
                case GruntAttack.Thrust:
                    // 막을 수 없다. 옆으로 비켜 있으면 지나쳐서 등을 보인 채 멈춘다(긴 틈).
                    if (NoReach((Spec.dodgeByWalking ? WalkedAside() : Dodge) > Spec.dodgeDistance))
                    {
                        // 걸어서 피했으면 보스는 로봇이 있던 자리로 내지른다(피한 로봇의 옆을 지나간다).
                        var toward = SkirmishMath.Flat((Spec.dodgeByWalking ? telegraphRobot : lastRobot) - Position);
                        Position += toward * Spec.thrustLunge;
                        passed = true;
                        Step = GruntStep.Stagger;
                        Timer = Spec.thrustStagger;
                        Emit(GruntEventKind.ThrustPassed);
                        return;
                    }
                    if (Exhibition != null && guarding) { ExhibitionBlock(chained, recover, false); return; }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.RobotHit, Spec.thrustDamage * Spec.damageScale);
                    return;
                case GruntAttack.Rush:
                {
                    // 출발할 때 로봇이 있던 자리로 곧게 왔다. 그 선에서 옆으로 벗어나 있으면 헛찌르고, 달려오던 힘으로 미끄러져 나가 멈춘다(긴 틈).
                    var lane = SkirmishMath.Flat(takeoffRobot - leapFrom);
                    var moved = lastRobot - takeoffRobot; moved.y = 0f;
                    float aside = lane == Vector3.zero ? 0f : Mathf.Abs(Vector3.Dot(moved, Vector3.Cross(Vector3.up, lane)));
                    if (NoReach(aside > Spec.rushWidth))
                    {
                        planned.Clear();
                        passed = true;
                        Step = GruntStep.Stagger;
                        Timer = Spec.rushStagger;
                        recoilDirection = lane;
                        recoilDistance = Spec.rushOverrun;
                        recoilLeft = recoilTotal = Mathf.Clamp(leapSpeed > 1f ? 2f * Spec.rushOverrun / leapSpeed : 0.6f, 0.4f, 1.5f);
                        Emit(GruntEventKind.ThrustPassed);
                        return;
                    }
                    if (Exhibition != null && guarding) { ExhibitionBlock(chained, recover, ChargeLevel <= 1 && JustInTime(guardHeldFor <= s.perfectWindow)); return; }
                    // 한 단계만 모은 것(흰빛)은 닿는 순간 쳐내면 튕겨난다. 두 단계부터(붉은빛)는 쳐낼 수 없다.
                    if (ChargeLevel <= 1 && guarding && JustInTime(guardHeldFor <= s.perfectWindow))
                    {
                        GuardReaction(chained, recover, true, Spec.bigStagger);
                        return;
                    }
                    // 많이 모을수록 세다(한 단계 0.75배, 두 단계 1배, 세 단계 1.25배). 맞히거나 막혔으면 줄이 이어진다(돌아서며 가로 베기).
                    Enter(GruntStep.Recover, recover);
                    Emit(GruntEventKind.RobotHit, Spec.rushDamage * Spec.damageScale * (0.5f + 0.25f * Mathf.Max(1, ChargeLevel)) * (guarding ? 0.5f : 1f));
                    return;
                }
                case GruntAttack.Kick:
                    // 어느 쪽으로든 막으면 된다. 막아도 틈은 나지 않는다(다음 일격이 바로 온다).
                    Enter(GruntStep.Recover, chainRecover >= 0f ? chainRecover : (chained ? Spec.comboRecover : s.recoverSeconds * 0.6f) * Tempo);
                    if (guarding) Emit(GruntEventKind.Blocked); else Emit(GruntEventKind.RobotHit, Spec.kickDamage * Spec.damageScale);
                    return;
                case GruntAttack.Sweep:
                    // 뒤로 빠져 있으면 크게 헛쳐서 긴 틈이 난다. 딱 맞춰 막아도 튕겨난다. 그냥 막으면 절반이 들어온다.
                    if (OutOfReach()) { Open(Spec.sweepStagger); return; }
                    if (Exhibition != null && guarding) { ExhibitionBlock(chained, recover, false); return; }
                    if (guarding && JustInTime(guardHeldFor <= s.perfectWindow))
                    {
                        GuardReaction(chained, recover, true, s.staggerSeconds + s.perfectBonus);
                        return;
                    }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.RobotHit, Spec.sweepDamage * Spec.damageScale * (guarding ? 0.5f : 1f));
                    return;
                case GruntAttack.JumpSlam:
                {
                    // 뛰는 순간 로봇이 있던 자리에 떨어진다. 거기서 벗어났으면 헛치고 긴 틈이 난다.
                    var moved = lastRobot - takeoffRobot; moved.y = 0f;
                    if (NoReach(moved.magnitude > Spec.jumpRadius)) { Open(Spec.jumpStagger); return; }
                    if (Exhibition != null && guarding) { ExhibitionBlock(chained, recover, false); return; }
                    if (guarding && JustInTime(guardHeldFor <= s.perfectWindow))
                    {
                        GuardReaction(chained, recover, true, Spec.bigStagger);
                        return;
                    }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    Emit(GruntEventKind.RobotHit, Spec.jumpDamage * Spec.damageScale * (guarding ? 0.5f : 1f));
                    return;
                }
                case GruntAttack.BigSlam:
                    if (Exhibition != null && guarding) { ExhibitionBlock(chained, recover, JustInTime(guardHeldFor <= s.perfectWindow)); return; }
                    // 딱 맞춰 막아야만 틈이 난다. 미리 막고 있으면 피해만 없다.
                    if (guarding && (JustInTime(guardHeldFor <= s.perfectWindow) || Shaken))
                    {
                        GuardReaction(chained, recover, true, Spec.bigStagger);
                        return;
                    }
                    Enter(GruntStep.Recover, s.recoverSeconds * Tempo);
                    if (guarding) Emit(GruntEventKind.Blocked); else Emit(GruntEventKind.RobotHit, Spec.bigDamage * Spec.damageScale * (Shaken ? 0.5f : 1f));
                    return;
            }
            if (guarding && guardSide == Side)
            {
                bool perfect = JustInTime(guardHeldFor <= s.perfectWindow) || Shaken;
                if (Exhibition != null) { ExhibitionBlock(chained, recover, perfect); return; }
                GuardReaction(chained, recover, perfect, s.staggerSeconds + (perfect ? s.perfectBonus : 0f));
                return;
            }
            Enter(GruntStep.Recover, recover);
            Emit(GruntEventKind.RobotHit, s.hitDamage * Spec.damageScale * (Shaken ? 0.5f : 1f));
        }

        /// <summary>다음 단계로 넘어간다. 지난 단계에서 넘친 시간은 새 단계에서 뺀다.</summary>
        bool wasStaggered;
        float recoilLeft, recoilTotal = 1f, recoilDistance;
        Vector3 recoilDirection;

        void Enter(GruntStep step, float seconds)
        {
            Step = step;
            Timer = seconds + Mathf.Min(0f, Timer);
        }

        float sinceHit = 999f;

        void Emit(GruntEventKind kind, float amount = 0f)
        {
            if (Spec.brain && (kind == GruntEventKind.RobotHit || kind == GruntEventKind.Whiffed || kind == GruntEventKind.ThrustPassed))
                missedGuard = true;
            if (kind == GruntEventKind.RobotHit || kind == GruntEventKind.Whiffed) perfectRun = 0;
            if ((kind == GruntEventKind.PerfectBlocked || Exhibition != null && (kind == GruntEventKind.Blocked || kind == GruntEventKind.GuardBroken))
                && FistCounterDistance > 0f && Step == GruntStep.Stagger)
            {
                recoilDirection = SkirmishMath.Flat(lastRobot - Position);
                recoilDistance = Mathf.Max(0f, Vector3.Dot(lastRobot - Position, recoilDirection) - FistCounterDistance);
                // 멀리서 멈춘 돌진도 순간 이동하지 않도록 이동 시간에 보폭을 반영한다.
                recoilLeft = recoilTotal = Mathf.Max(Spec.recoilSeconds, recoilDistance / Mathf.Max(1f, Spec.footSpeed));
            }
            if (kind == GruntEventKind.RobotHit)
            {
                if (Spec.comboMercy > 0f && sinceHit < Spec.comboMercy) amount *= 0.5f;
                sinceHit = 0f;
            }
            Remember(kind);
            Events.Add(new GruntEvent { Kind = kind, Attack = Attack, Amount = amount });
        }
    }
}
