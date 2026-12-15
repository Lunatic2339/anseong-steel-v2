using System;
using System.Collections.Generic;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>Z2 교전의 진행 상태.</summary>
    public enum SkirmishPhase : byte
    {
        /// <summary>두 사람이 준비하기 전.</summary>
        Waiting,
        Fighting,
        /// <summary>일반병 둘을 잡고 날아가던 탄도 다 정리됨.</summary>
        Cleared,
        /// <summary>고로 내구도 또는 메카 내구도가 0.</summary>
        Failed,
        /// <summary>내구도 0에서 한 판에 한 번 "기체 재기동". 끝나면 그 장면의 처음부터 다시 싸운다.</summary>
        Rebooting,
    }

    public enum EnemyStep : byte
    {
        /// <summary>자기 자리로 걸어가는 중.</summary>
        Advance,
        /// <summary>발사 예고(G3는 큰 탄, G4는 고로 포격 충전).</summary>
        Windup,
        Recover,
        /// <summary>미사일이나 누적 피해로 멈칫함. 예고가 취소된다.</summary>
        Stagger,
        Dead,
    }

    public enum ShellKind : byte
    {
        /// <summary>G3가 메카에게 쏘는 느린 큰 탄. 공중포대가 요격하거나 메카가 가드로 막는다.</summary>
        BigShell,
        /// <summary>G4가 고로에 쏘는 포격탄. 발사 뒤에는 못 막는다.</summary>
        FurnaceShell,
        /// <summary>공중포대의 유도 미사일.</summary>
        Missile,
        /// <summary>보스가 발을 굴러 땅을 타고 퍼지는 충격. position은 로봇 쪽으로 오는 앞머리, from이 내리밟은 자리. 닿을 때 막고 있으면 버틴다.</summary>
        Shockwave,
        /// <summary>보스가 던진 구조물. 높이 떠서 to에 떨어진다. 그 자리를 벗어나거나 가까이 왔을 때 검으로 쳐서 떨어뜨린다.</summary>
        Wreck,
        /// <summary>보스가 던진 파이프. to로 곧게 날아온다. 방패로 막거나, 닿기 전에 검으로 쳐서 떨어뜨린다.</summary>
        Pipe,
        /// <summary>보스의 왼팔 포가 쏜 포탄. 조준선이 멈춘 자리로 곧게 날아온다. 방패로 막거나 걸어서 벗어난다.</summary>
        CannonShell,
        /// <summary>보스가 모아 쏜 포탄. 그냥 막으면 절반이 들어오고, 딱 맞춰 막으면 되돌아간다.</summary>
        ChargedShell,
        /// <summary>P1이 받아쳐 보스에게 되돌아가는 포탄.</summary>
        ReflectedShell,
    }

    public enum SkirmishEventKind : byte
    {
        WindupStarted,
        ShellFired,
        ShellIntercepted,
        ShellBlocked,
        ShellMissed,
        MechHit,
        CannonShot,
        MechGunShot,
        MissileFired,
        MissileHit,
        MissileLost,
        EnemyStaggered,
        EnemyDown,
        FurnaceHit,
        Cleared,
        Failed,
        // 돌격형. Id는 공격 종류(0 = 내려치기, 1 = 휘두르기) 또는 돌격형 번호.
        GruntArrived,
        GruntTelegraph,
        GruntBlocked,
        GruntPerfectBlock,
        PunchHit,
        PunchBounced,
        GuardClosed,
        GuardBroken,
        GruntDown,
        /// <summary>차폐판이 부서짐. 이후로는 맨팔로 막는다(판정은 같다).</summary>
        ShieldBroken,
        /// <summary>돌격형이 큰 탄을 겨누기 시작함. Id는 돌격형 번호.</summary>
        GruntShellWindup,
        /// <summary>내구도 0. 재기동이 시작됨.</summary>
        Rebooting,
        /// <summary>재기동이 끝나 그 장면의 처음으로 돌아감.</summary>
        SceneRestarted,
        /// <summary>P2의 스캔이 끝나 보스의 약점이 표시됨. To가 약점 자리.</summary>
        WeakPointShown,
        /// <summary>보스전의 막이 바뀜. Id가 새 막(1 = 2막, 2 = 3막). 로봇 내구도가 가득 찬다.</summary>
        ActChanged,
        /// <summary>오른팔 검이 부러짐. 이후로는 주먹으로 친다. 방패도 같이 부서지면 ShieldBroken이 같이 나온다.</summary>
        SwordBroken,
        /// <summary>보스가 헬기를 노린 일격이 나감. Id 1 = P2가 맞아 포가 멈춤, 0 = 숨어서 피함.</summary>
        HeliShot,
        /// <summary>보스가 자폭 떼를 부름. 드론마다 ShellFired가 따로 나온다.</summary>
        SwarmCalled,
        /// <summary>보스의 돌진이 빗나가 로봇을 지나침. Id가 그 공격(찌르며 돌진, 모아 돌진).</summary>
        ThrustPassed,
        /// <summary>P1이 옆으로 한 걸음 비키기 시작함. Id -1 = 왼쪽, 1 = 오른쪽.</summary>
        SideStep,
        /// <summary>P2의 포에 보스의 예고가 흔들림. 이번 일격은 막기 쉽고 약하다.</summary>
        GruntShaken,
        /// <summary>P1이 확 빠지기 시작함. From에서 To로.</summary>
        MechDashed,
        /// <summary>빠진 뒤 멈춰 섬(착지).</summary>
        MechLanded,
        /// <summary>보스가 P1의 휘두르기를 보고 옆으로 빠져 피함.</summary>
        GruntEvaded,
        /// <summary>보스가 P2의 포를 대검으로 가림. 그동안 P1 쪽이 빈다.</summary>
        GruntCovered,
        /// <summary>로봇이 물러나 있어 보스의 대검이 닿지 않고 땅을 침. To가 대검이 떨어진 자리.</summary>
        GruntWhiffed,
        /// <summary>마무리가 시작됨: 보스가 마지막 내려베기를 들고 시간이 느려진다.</summary>
        FinaleStarted,
        /// <summary>P1이 마지막 내려베기를 받아 냄. 이제 P2가 가슴을 쏜다.</summary>
        FinaleCaught,
        /// <summary>P2의 사격에 보스의 가슴이 터져 속이 드러남. 이제 둘이 같이 끝낸다.</summary>
        FinaleOpened,
        /// <summary>두 사람의 마지막 일격이 같이 들어감.</summary>
        FinaleBlow,
        /// <summary>장면이 바뀜. Id가 새 장면(<see cref="SceneStage"/>).</summary>
        StageChanged,
        /// <summary>준비 장면에서 P2가 폐차를 맞힘. Id가 폐차 번호.</summary>
        WreckHit,
        /// <summary>보스의 왼팔 포가 나감. Id 1 = 모아 쏜 것. From이 포구, To가 겨눈 자리.</summary>
        BossCannonFired,
        /// <summary>P1이 모아 쏜 포탄을 딱 맞춰 받아쳐 되돌려 보냄. From이 받아친 자리, To가 보스.</summary>
        ShellReflected,
        /// <summary>되돌아간 포탄이 보스에게 맞음. To가 맞은 자리.</summary>
        ReflectedHit,
        /// <summary>보스가 발을 내리밟아 땅이 울림. Id가 충격의 번호, From이 내리밟은 자리. 충격이 닿으면 ShellBlocked(버팀)나 MechHit이 나온다.</summary>
        QuakeStruck,
        /// <summary>보스가 구조물을 던짐. Id가 그 번호, From이 손, To가 떨어질 자리. 끝은 MechHit(맞음), ShellMissed(빗나가 땅에 떨어짐), ShellIntercepted(쳐서 떨어뜨림).</summary>
        WreckThrown,
        /// <summary>보스의 왼팔 포가 과부하로 터짐. From이 포구.</summary>
        BossCannonBurst,
        MechSliding, MechBraced, BossDriven, BossBraced,
        DualChargeReady, BossLanded, BossCrashed,
    }

    /// <summary>보스전 앞의 장면들(기획안 5절). 쓰지 않는 싸움에서는 None에 머문다.</summary>
    public enum SceneStage : byte
    {
        None,
        /// <summary>장면 0 배치: P2의 헬기가 떠오르고, 두 사람이 조작을 한 번씩 해 본다.</summary>
        Setup,
        /// <summary>장면 1: 자폭 드론 여섯이 하나씩 온다.</summary>
        Drones,
        /// <summary>장면 2: 보스 등장 영상. 화면이 어두워지고 영상이 나온다.</summary>
        Entrance,
        /// <summary>장면 3: 보스전.</summary>
        Fight,
    }

    /// <summary>
    /// 보스전 마무리의 단계. 느린 시간 속에서 화면이 할 일을 알려 주고, 그것을 해내야 넘어간다. 여기서는 지지 않는다.
    /// 1인 전시판은 마지막 공격 방어 → 양손 충전 → 동시 타격 → 비행과 충돌.
    /// </summary>
    public enum FinaleStep : byte
    {
        None,
        /// <summary>보스가 대검을 머리 위로 든다(할 일 없음).</summary>
        Raise,
        /// <summary>P1: 왼팔을 들어 막는다.</summary>
        Catch,
        /// <summary>1인: P1이 가슴을 주먹으로 여러 번 친다. 2인: P2가 가슴의 표시를 쏜다.</summary>
        Open,
        /// <summary>일반 1인은 막으며 오른 주먹. 2인은 P1의 주먹과 P2의 지시기를 함께 쓴다.</summary>
        Together,
        /// <summary>일격이 들어가 보스가 넘어가는 중.</summary>
        Blow,
        Charge, Armed,
    }

    /// <summary>한 틱에 일어난 일. 화면·소리·진동이 이것을 보고 반응한다.</summary>
    public struct SkirmishEvent
    {
        public SkirmishEventKind Kind;
        /// <summary>적 번호(0 = G3, 1 = G4) 또는 탄 번호.</summary>
        public int Id;
        public Vector3 From, To;
        public bool LeftPunch;
    }

    [Serializable]
    public class SkirmishEnemy
    {
        public int id;
        public Vector3 position;
        public float hp;
        public EnemyStep step;
        /// <summary>지금 단계가 끝날 때까지 남은 초.</summary>
        public float timer;
        /// <summary>이번 예고 동안 받은 피해. 문턱을 넘으면 예고가 끊긴다.</summary>
        public float windupDamage;
        /// <summary>0보다 크면 다시 멈칫하지 않는다(계속 멈춰 세우는 것 방지).</summary>
        public float staggerImmunity;
        public bool atPost;
        public bool Alive => step != EnemyStep.Dead;
    }

    [Serializable]
    public class SkirmishShell
    {
        public int id;
        public ShellKind kind;
        public Vector3 position, velocity;
        /// <summary>미사일이 쫓는 적 번호.</summary>
        public int target;
        /// <summary>요격까지 남은 명중 수(큰 탄만).</summary>
        public int hitsLeft;
        public float life;
        /// <summary>떠난 자리와 떨어질 자리, 떠난 뒤로 지난 시간과 날아가는 시간(땅 울림과 던진 구조물만. 규칙만 쓴다).</summary>
        public Vector3 from, to;
        public float age, duration;
    }

    [Serializable]
    public class SkirmishState
    {
        /// <summary>재시작마다 1씩 오른다. 이전 판의 입력·탄을 구별하는 데 쓴다.</summary>
        public int epoch = 1;
        public SkirmishPhase phase;
        public bool mechReady, gunnerReady;
        public float elapsed;

        public Vector3 mech;
        public float hull;
        public bool guarding;
        public Vector3 guardDirection;
        /// <summary>막는 팔이 덮고 있는 쪽(돌격형의 공격을 막을 때 본다).</summary>
        public PilotSide guardSide;
        /// <summary>차폐판이 펴져 있다(P2 화면의 로봇도 같이 펴고 접는다). 부서지면 false.</summary>
        public bool shieldOpen = true;
        /// <summary>차폐판이 부서졌다(장면 6). 막기 판정은 그대로다.</summary>
        public bool shieldBroken;
        /// <summary>오른팔 검이 부러졌다(보스 3막). 이후로는 입력에 실린 주먹 피해를 쓴다.</summary>
        public bool swordBroken;
        /// <summary>맞붙은 적(보스)과의 싸움이 지금 몇 막인가. 0 = 1막.</summary>
        public int act;
        /// <summary>딱 맞춰 막은 뒤 느린 시간이 끝날 때까지 남은 실제 초. 0이면 평소 속도.</summary>
        public float slowMotion;

        /// <summary>지금 나와 있는 돌격형 번호. 아직 없으면 -1.</summary>
        public int gruntIndex = -1;
        public Vector3 gruntPosition;
        public float gruntHp, gruntTimer;
        public GruntStep gruntStep;
        public GruntAttack gruntAttack;
        /// <summary>지금 공격을 막아야 하는 쪽. 속임 베기의 답이기도 하다(P2 화면의 등 뒤 불이 이것을 본다. P1에게는 보여 주지 않는다).</summary>
        public PilotSide gruntSide;
        /// <summary>공격이 닿을 때까지 남은 초. 예고 중이 아니면 0.</summary>
        public float gruntImpactIn;
        /// <summary>보스가 지금 치는 줄(기획 문서 7절의 번호). 줄을 고른 순간부터 나온다: gruntBeat가 0인 동안은 그 줄의 시작 자세(<see cref="GruntDuel.StanceOf"/>)를 잡는 때다.</summary>
        public BossLine gruntLine;
        /// <summary>그 줄에서 몇째 일격까지 시작했나(0 = 아직 자세를 잡는 중).</summary>
        public byte gruntBeat;
        /// <summary>지금 일격의 종류. 던지기: 0 쇳덩이, 1 파이프. 땅 울림: 1이면 빠른 것.</summary>
        public byte gruntKind;
        /// <summary>모으는 공격(모아 돌진, 모아 베기)에서 지금까지 불이 들어온 단계(0~3).</summary>
        public byte gruntCharge;
        /// <summary>붉은빛: 지금 예고하는 공격은 쳐낼 수 없다. 아니면 흰빛이다.</summary>
        public bool gruntRed;
        /// <summary>이번 예고가 P2의 포에 얼마나 흔들렸나(0~1).</summary>
        public float gruntShake;
        /// <summary>보스의 자세가 얼마나 흔들렸나(0~1). 1이 되면 자세가 무너져 틈이 열린다.</summary>
        public float gruntPosture;
        // 1인 시연의 로컬 연출용. 네트워크 판에는 전달하지 않는다.
        public float guardEnergy = 1f;
        public int fistChain;
        public bool heavyHit;
        public bool sliding, bossDriven;
        public int pursuit;
        public float bossDamage;
        public bool BossSmoking => GruntAlive && gruntHp > 0f && bossDamage >= 0.85f;
        public bool FistsCharged => finale == FinaleStep.Armed || finale == FinaleStep.Charge && finaleProgress > 0f;
        public FinishPose finishPose;
        /// <summary>보스의 자세가 무너져 열린 틈이다(무릎을 꿇은 동안). 화면용.</summary>
        public bool gruntBroken;
        /// <summary>막 전환의 단계(GruntDuel.BreakerStage). 화면이 동작을 고를 때 쓴다.</summary>
        public byte gruntBreaker;
        /// <summary>보스의 왼팔 포에 쌓인 열(0~1)과 망가졌는지. 화면이 포신을 달아오르게 하고, 막 전환에서 떨쳐 내던진다.</summary>
        public float gruntCannonHeat;
        public bool gruntCannonBroken;
        /// <summary>보스가 방금 막아 냈다(막는 자세를 보여 줄 남은 시간, 초).</summary>
        public float gruntBlock;
        public int gruntsDown;
        public bool GruntAlive => gruntIndex >= 0 && gruntStep != GruntStep.Dead;
        /// <summary>맞붙은 돌격형이 큰 탄을 겨누는 중이면 발사까지 남은 초(서 있는 적).</summary>
        public float gruntShell;
        /// <summary>보스가 왼팔 포를 들고 있다(겨누는 중, 쏜 직후, 다음 발 사이). 조준선은 예고 단계에서만 보인다. gruntAim이 조준선이 가리키는 자리(로봇의 가슴 높이), gruntMuzzle이 포구.</summary>
        public bool gruntAiming;
        public Vector3 gruntAim, gruntMuzzle;

        /// <summary>뒤에서 기다리는 돌격형 번호. 없으면 -1.</summary>
        public int backIndex = -1;
        public Vector3 backPosition;
        public float backHp;
        public GruntStep backStep;
        /// <summary>기다리는 돌격형이 큰 탄을 겨누는 중이면 발사까지 남은 초.</summary>
        public float backShell;

        /// <summary>남은 재기동 횟수(한 판에 한 번).</summary>
        public int rebootsLeft;
        /// <summary>재기동이 끝날 때까지 남은 초.</summary>
        public float rebootTimer;

        public SkirmishEnemy[] enemies;
        public List<SkirmishShell> shells = new List<SkirmishShell>();

        public int missiles;
        /// <summary>미사일이 잠그는 중인 적 번호. 없으면 -1.</summary>
        public int lockTarget = -1;
        /// <summary>잠금 진행(0~1). 1이면 놓을 때 발사된다.</summary>
        public float lockProgress;
        /// <summary>기관포 열(0~1). 1에 닿으면 식을 때까지 못 쏜다.</summary>
        public float cannonHeat;
        public bool cannonOverheated;
        /// <summary>보스의 일격을 맞아 포가 멈춰 있는 남은 초.</summary>
        public float cannonJam;
        /// <summary>로봇이 옆으로 비켜 있는 거리(오른쪽이 +). mech에 이미 들어 있다.</summary>
        public float sideStep;
        /// <summary>뒤로 빠지기를 다시 쓸 수 있을 때까지 남은 시간(초). 0이면 쓸 수 있다.</summary>
        public float dashCool;
        /// <summary>로봇의 몸이 처음 방향(mechYaw)에서 돌아가 있는 각도(도, 오른쪽이 +).</summary>
        public float mechTurn;

        /// <summary>
        /// 같은 특별한 공격을 연속으로 놓친 횟수(속임 베기, 큰 내려베기, 찌르며 돌진). 한 번 맞히면 0으로 돌아간다.
        /// 2 이상이면 다음에는 사령관이 답을 말해 준다(기획안 "말이 안 통할 때", 대사 5-1 ~ 5-4).
        /// </summary>
        public byte missFeint, missBig, missThrust;
        /// <summary>P2의 포가 닫힌 보스에게 튕긴 적이 있다(대사 2-2를 한 번 띄운다).</summary>
        public bool cannonBounced;

        /// <summary>지금 장면과 그 장면에 들어온 뒤의 실제 초.</summary>
        public SceneStage stage;
        public float stageTimer;
        /// <summary>P2의 헬기가 떠오른 정도(0 = 로봇 발 옆, 1 = 제자리). 앞 장면을 쓰지 않으면 늘 1이다.</summary>
        public float lift = 1f;
        /// <summary>준비 장면에서 해 본 것(아래 Try 값들을 더한 것).</summary>
        public byte tried;
        public const byte TryLeft = 1, TryRight = 2, TrySwing = 4, TryStep = 8, TryWreck = 16, TryAllMech = 15, TryAll = 127;
        /// <summary>뒤로 확 빠지기를 해 봤다(빠지기가 있는 장면의 1인 게임에서만 본다).</summary>
        public const byte TryDash = 128;

        // 결과 화면에 쓰는 기록(기획안 "결과 화면"). 재기동해도 이어서 센다.
        /// <summary>싸운 실제 시간(초). 느린 시간과 상관없다.</summary>
        public float statSeconds;
        /// <summary>P1이 막은 횟수(자폭 드론을 막은 것 포함)와 그 가운데 딱 맞춰 막은 횟수.</summary>
        public int statBlocks, statPerfect;
        /// <summary>로봇이 받은 피해의 합.</summary>
        public float statTaken;
        /// <summary>P1의 검과 주먹이 틈에 제대로 들어간 횟수, 재기동한 횟수(서버에서만 센다. 1인 게임의 결과 화면용).</summary>
        public int statHits, statReboots;
        /// <summary>P2가 떨어뜨린 자폭 드론 수.</summary>
        public int statDrones;
        /// <summary>P2가 보스에게 넣은 피해의 합(틈에 넣은 연사와 강한 탄).</summary>
        public float statGunnerDamage;

        /// <summary>보스전 마무리의 지금 단계.</summary>
        public FinaleStep finale;
        /// <summary>그 단계에서 한 사람이 채우는 정도(0~1): 막고 있는 시간, 가슴을 맞힌 시간.</summary>
        public float finaleProgress;
        /// <summary>같이 끝내기에서 각자 자기 몫을 하고 있다. 1인 게임에서는 finaleMech = 오른 주먹을 냈다, finaleGunner = 왼팔로 붙들고 있다.</summary>
        public bool finaleMech, finaleGunner;

        /// <summary>고로가 더 버틸 수 있는 피격 수.</summary>
        public int furnace;

        /// <summary>보스의 약점 표시가 꺼질 때까지 남은 초. 0이면 표시가 없다. 스캔 진행은 lockProgress(표적은 GruntTarget)를 쓴다.</summary>
        public float weakTimer;
        /// <summary>P2가 짚은 땅의 자리와, 그 표시가 남아 있는 시간(초).</summary>
        public Vector3 gunnerMark;
        /// <summary>헬기의 지금 자리(싸움을 따라 움직인다). heliMoved가 꺼져 있으면 설정의 자리 그대로다.</summary>
        public Vector3 heliPost;
        public bool heliMoved;
        public float markTimer;
        /// <summary>표시된 약점의 자리.</summary>
        public Vector3 weakPoint;
    }

    /// <summary>P1 메카 입력. 방향은 월드 기준.</summary>
    public struct MechInput
    {
        public FinishPose finishPose;
        /// <summary>이동(x 동서, z 남북, 길이 0~1).</summary>
        public Vector3 move;
        public bool guard;
        /// <summary>가드하는 팔이 향한 수평 방향.</summary>
        public Vector3 guardDirection;
        public bool fire;
        /// <summary>오른팔 포가 향한 방향.</summary>
        public Vector3 aim;
        /// <summary>막는 팔이 덮고 있는 쪽. 왼손이 얼굴 가운데보다 왼쪽이면 Left.</summary>
        public PilotSide guardSide;
        /// <summary>주먹을 낼 때마다 1씩 올린다. 값이 바뀐 틱에 한 번만 판정한다.</summary>
        public int punchSeq;
        /// <summary>해당 번호의 타격이 왼손에서 나왔다. 검이 부러진 뒤에만 쓴다.</summary>
        public bool leftPunch;
        /// <summary>그 주먹의 피해(잽 25, 훅 35).</summary>
        public float punchDamage;
        /// <summary>휘두른 세기에 따른 피해 배수. 0이면 1로 친다(자동 조작, 키보드).</summary>
        public float punchPower;
        /// <summary>조종사가 차폐판을 접어 두었다(버튼으로 펴고 접는 방식일 때만 true가 된다).</summary>
        public bool shieldFolded;
        /// <summary>지금 팔을 휘두르는 중이다(보스가 이것을 보고 피할 수 있다). 자동 조작은 쓰지 않는다.</summary>
        public bool swinging;
        /// <summary>뒤로 빠지기 버튼을 누르고 있다(누르는 순간에 한 번 빠진다).</summary>
        public bool dash;
    }

    /// <summary>P2 공중포대 입력. 방향은 월드 기준.</summary>
    public struct GunnerInput
    {
        /// <summary>오른손 기관포 방향.</summary>
        public Vector3 aim;
        public bool fire;
        /// <summary>왼손 미사일 지시기 방향.</summary>
        public Vector3 pointer;
        /// <summary>누르고 있는 동안 잠그고, 놓으면 발사.</summary>
        public bool lockHeld;
        /// <summary>잠금 취소. 미사일을 쓰지 않는다.</summary>
        public bool cancel;
        /// <summary>조종석 턱 아래로 숙였거나 옆으로 비켜 있다(보스가 헬기를 노릴 때 피한다).</summary>
        public bool hide;
        /// <summary>왼손 지시기가 가리키는 땅을 P1에게 짚어 준다("저기로", "저기서 온다").</summary>
        public bool mark;
    }
}
