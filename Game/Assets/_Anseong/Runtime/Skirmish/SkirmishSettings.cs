using System;
using Anseong.Core;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// Z2 교전 수치. 전부 처음 시험용 후보값이고 헤드셋에서 해 보고 고친다.
    /// 좌표는 확대 맵 기준(m, x 동서 / y 높이 / z 남북).
    /// </summary>
    [Serializable]
    public partial class SkirmishSettings
    {
        [Header("메카 (P1)")]
        public Vector3 mechStart = new Vector3(0f, 0f, 205f);
        [Tooltip("메카가 움직일 수 있는 범위(x 최소, z 최소, x 최대, z 최대).")]
        public Vector4 mechArea = new Vector4(-25f, 180f, 25f, 215f);
        [Tooltip("범위가 여러 칸일 때(길 + 마당). 비어 있지 않으면 mechArea 대신 이것들을 합친 곳을 쓴다.")]
        public Vector4[] mechZones = new Vector4[0];
        [Tooltip("싸움터의 벽(x 최소, z 최소, x 최대, z 최대 여러 칸). 보스가 이 밖으로 나가지 않는다(건물을 뚫지 않게). 비어 있으면 보스는 어디든 간다. 로봇이 걷는 범위(mechArea, mechZones)와는 따로다: 그것은 로봇의 범위일 뿐 벽이 아닐 수 있다.")]
        public Vector4[] arenaZones = new Vector4[0];
        [Tooltip("재기동 뒤에 로봇이 다시 서는 자리를 따로 정한다. 끄면 mechStart.")]
        public bool restartElsewhere;
        public Vector3 mechRestart;
        [Min(0), Tooltip("내구도가 0이 되었을 때 그 장면을 다시 하는 횟수(명세: 한 판에 한 번). 0이면 바로 실패.")]
        public int reboots;
        [Min(0f), Tooltip("\"기체 재기동\" 시간(초).")]
        public float rebootSeconds = 3f;
        [Min(0.5f)] public float mechSpeed = 4f;
        [Header("몸 돌리기 (P1의 로봇)")]
        [Min(0f), Tooltip("로봇의 몸이 보스 쪽으로 도는 빠르기(도/초). 0이면 처음 방향에서 돌지 않는다. 헤드셋의 시야는 돌리지 않는다: 몸과 조종석 틀만 돈다.")] public float mechTurnSpeed = 0f;
        [Min(0f), Tooltip("보스가 정면에서 이만큼(도) 넘게 벗어나야 돌기 시작한다(조금씩 계속 떨지 않게).")] public float mechTurnDeadzone = 7f;
        [Header("뒤로 빠지기 (P1)")]
        [Min(0f), Tooltip("버튼을 누르면 이만큼(m) 확 빠진다. 스틱을 밀고 있으면 그쪽으로, 아니면 보스에게서 멀어지는 쪽으로. 0이면 없다.")] public float dashDistance = 0f;
        [Min(0.05f), Tooltip("빠지는 데 걸리는 시간(초). 처음에 빠르고 끝에 느려진다.")] public float dashSeconds = 0.45f;
        [Min(0f), Tooltip("한 번 쓴 뒤 다시 쓸 수 있을 때까지(초).")] public float dashCooldown = 3f;
        [Min(0f), Tooltip("서 있다가 전속력이 되는 시간(초). 0 = 바로. 헤드셋에서 갑자기 출발하면 멀미가 난다.")]
        public float mechAccelSeconds = 0.4f;
        [Min(0f), Tooltip("전속력에서 멈추는 시간(초). 0 = 바로.")]
        public float mechStopSeconds = 0.3f;
        [Min(1f)] public float mechHull = 100f;
        [Range(0f, 1f), Tooltip("막이 바뀔 때 깎인 내구도 가운데 이만큼을 채운다. 1이면 가득 찬다.")] public float actRefill = 1f;
        [Tooltip("메카 가슴 높이(m). 큰 탄이 여기로 온다.")]
        public float mechChestHeight = 24f;
        [Tooltip("오른팔 포 높이(m).")]
        public float mechGunHeight = 26f;
        [Min(0.05f)] public float mechGunInterval = 0.5f;
        [Min(0f)] public float mechGunDamage = 10f;
        [Tooltip("가드한 팔 방향과 탄이 오는 방향이 이 각도(°) 안이면 막는다.")]
        [Range(10f, 120f)] public float guardDegrees = 50f;
        [Min(0f), Tooltip("딱 맞춰 막으면 이 시간(실제 초) 동안 시간이 느려진다. 두 사람 화면에 같이 적용된다. 0 = 끔.")]
        public float perfectSlowSeconds = 0.15f;
        [Range(0.05f, 1f), Tooltip("느려지는 동안의 빠르기(1 = 평소). 로봇의 이동은 느려지지 않는다(멀미).")]
        public float perfectSlowScale = 0.3f;

        [Header("공중포대 (P2)")]
        [Tooltip("메카 오른쪽 뒤 위.")]
        public Vector3 gunnerPost = new Vector3(20f, 50f, 180f);
        [Min(0f), Tooltip("헬기가 싸움(로봇과 보스의 가운데)을 따라 움직이는 빠르기(m/s). 0이면 제자리에 떠 있다. 방향은 돌리지 않고 자리만 옮긴다.")]
        public float heliFollowSpeed = 0f;
        /// <summary>헬기의 처음 자리(판을 다시 시작할 때 돌아갈 곳). 교전 규칙이 처음에 한 번 적어 둔다.</summary>
        [System.NonSerialized] public Vector3 gunnerHome;
        [System.NonSerialized] public bool gunnerHomeSet;
        [Min(0.02f)] public float cannonInterval = 0.125f;
        [Min(0f)] public float cannonDamage = 4f;
        [Tooltip("한 발에 오르는 열(1에서 과열).")]
        [Range(0f, 0.5f)] public float cannonHeatPerShot = 0.03f;
        [Tooltip("초당 식는 양.")]
        [Min(0f)] public float cannonCooling = 0.2f;
        [Tooltip("과열 뒤 이 값까지 식어야 다시 쏜다.")]
        [Range(0f, 0.9f)] public float cannonResumeHeat = 0.4f;
        [Min(0)] public int missiles = 2;
        [Min(0f), Tooltip("검을 들었을 때 주먹 앞으로 더 닿는 길이(m). 검 모델의 길이와 같게 둔다.")]
        public float swordReach = 14.5f;
        [Min(0f), Tooltip("맨주먹이 주먹 뼈 앞으로 더 닿는 길이(m).")]
        public float fistReach = 2f;
        [Min(0f), Tooltip("검이 부러진 뒤 근접 공격을 쳐냈을 때 보스가 앞으로 쏠려 멈출 거리(m). 0은 기존 반동.")]
        public float fistCounterDistance = 18f;
        [Min(0f), Tooltip("강한 탄 한 발이 다시 차는 시간(초). 0 = 다시 차지 않는다(한 판에 missiles발뿐).")]
        public float missileRecharge;
        [Tooltip("미사일 잠금에 걸리는 시간(초).")]
        [Min(0.1f)] public float lockSeconds = 1f;
        [Min(1f)] public float missileSpeed = 70f;
        [Min(0f)] public float missileDamage = 90f;

        [Header("일반병 공통 (24m 2족)")]
        public float enemyHeight = 24f;
        [Tooltip("조준 판정 반지름(m). 몸 전체를 표적으로 삼는다.")]
        public float enemyRadius = 5.5f;
        public float enemyMuzzleHeight = 18f;
        [Min(0.1f)] public float staggerSeconds = 2f;
        [Tooltip("멈칫한 뒤 이 시간(초) 동안은 다시 멈칫하지 않는다.")]
        [Min(0f)] public float staggerImmunity = 4f;

        [Header("G3 — 메카 정면 압박 (메카 몸에 가리지 않게 정면 오른쪽 43m)")]
        public Vector3 g3Start = new Vector3(17f, 0f, 256f);
        public Vector3 g3Post = new Vector3(15f, 0f, 245f);
        [Min(0.1f)] public float g3Speed = 3f;
        [Min(1f)] public float g3Hp = 260f;
        [Tooltip("큰 탄 발사 예고(초).")]
        [Min(0.1f)] public float g3Windup = 2f;
        [Min(0.1f)] public float g3Recover = 4f;
        [Tooltip("예고 중 이만큼 맞으면 발사가 끊긴다. 메카 혼자서는 못 넘고 둘이 같이 쏘면 넘는다.")]
        [Min(1f)] public float g3InterruptDamage = 60f;
        [Min(1f)] public float bigShellSpeed = 16f;
        [Min(0f), Tooltip("자폭 드론이 로봇을 따라 방향을 트는 빠르기(도/초). 0이면 쏜 방향 그대로 간다.")] public float bigShellTurn = 0f;
        [Tooltip("요격 판정 반지름(m).")]
        public float bigShellRadius = 3.5f;
        [Tooltip("요격에 필요한 기관포 명중 수.")]
        [Min(1)] public int bigShellHits = 2;
        [Min(0f)] public float bigShellDamage = 25f;
        [Header("보스의 왼팔 포 (2026-12-05)")]
        [Min(1f), Tooltip("포탄의 빠르기(m/s). 보통 탄, 모아 쏜 탄.")] public float bossShellSpeed = 90f;
        [Min(1f)] public float bossChargedSpeed = 130f;
        [Min(0f), Tooltip("포탄에 맞았을 때의 피해. 모아 쏜 탄은 막아도 절반이 들어온다.")] public float bossShellDamage = 12f;
        [Min(0f)] public float bossChargedDamage = 40f;
        [Min(0.1f), Tooltip("포탄이 로봇의 가슴에서 이 거리(m) 안으로 지나가면 닿은 것이다. 보통 탄, 모아 쏜 탄.")] public float bossShellContact = 4.5f;
        [Min(0.1f)] public float bossChargedContact = 6.5f;
        [Min(0f), Tooltip("받아친 포탄이 보스에게 주는 피해.")] public float bossReflectDamage = 120f;
        [Tooltip("탄이 메카 가슴에서 이 거리(m) 안에 오면 맞거나 막힌다.")]
        public float bigShellContact = 4f;

        [Header("G4 — 고로 포격")]
        public Vector3 g4Start = new Vector3(110f, 0f, 300f);
        public Vector3 g4Post = new Vector3(90f, 0f, 250f);
        [Min(0.1f)] public float g4Speed = 4f;
        [Min(1f)] public float g4Hp = 160f;
        [Tooltip("고로 포격 충전(초).")]
        [Min(0.1f)] public float g4Charge = 5f;
        [Min(0.1f)] public float g4Recover = 4f;
        [Min(1f)] public float g4InterruptDamage = 50f;
        [Min(1f)] public float furnaceShellSpeed = 60f;

        [Header("돌격형 (장면 1부터)")]
        [Tooltip("멀리서 쏘는 적(G3, G4)을 내보낸다. 끄면 돌격형만 나온다.")]
        public bool rangedEnemies = true;
        [Tooltip("P1의 오른팔 포. 주먹으로 싸우는 장면에서는 끈다.")]
        public bool mechGun = true;
        public GruntSettings grunt = new GruntSettings();
        [Tooltip("차례로 나오는 돌격형. 비어 있으면 돌격형이 없다.")]
        public GruntWave[] grunts = new GruntWave[0];
        [Tooltip("앞의 돌격형이 쓰러지고 다음이 나올 때까지(초).")]
        [Min(0f)] public float gruntGap = 2f;
        [Tooltip("맞붙던 적이 쓰러지고 기다리던 적이 들어올 때까지(초).")]
        [Min(0f)] public float gruntSwapSeconds = 3f;
        public float gruntHeight = 30f;
        [Tooltip("포 조준 판정 반지름(m).")]
        public float gruntRadius = 6.5f;

        [Header("보스전 (기획안 2026-11-26)")]
        [Tooltip("로봇이 바라보는 방향(°, 0 = 북쪽 +Z, 90 = 동쪽 +X). 로봇 모델, 조종석, P1의 정면이 같이 돈다.")]
        public float mechYaw;
        [Tooltip("P2가 자리에서 바라보는 방향(°, 0 = 북쪽). 싸움을 옆에서 볼 때 쓴다.")]
        public float gunnerYaw;
        [Range(0f, 45f), Tooltip("P2가 탄 헬기가 기수를 숙인 각도(°). 싸움을 가파르게 내려다보는 자리에서 계기판이 싸움을 가리지 않게 한다. P2의 머리(화면)는 기울지 않는다.")]
        public float gunnerPitch;
        [Min(0f), Tooltip("P1이 오른팔 검을 들고 있을 때 한 번 베는 피해. 0이면 주먹(입력에 실린 잽 25, 훅 35)을 쓴다.")]
        public float swordDamage;
        [Min(0.1f), Tooltip("스캔: 버튼을 누른 채 조준이 보스 위에 이만큼 머물면 약점이 뜬다(초).")]
        public float scanSeconds = 2f;
        [Min(1f), Tooltip("P1이 틈을 열어 보스가 튕겨나 있는 동안에는 스캔이 이만큼 배로 빨리 끝난다.")] public float openScanSpeed = 4f;
        [Min(1f), Tooltip("튕겨나 있는 보스에게 꽂은 강한 탄은 피해가 이만큼 배다.")] public float openMissileBonus = 1.5f;
        [Min(0.1f), Tooltip("약점 표시가 떠 있는 시간(초). 이 동안 버튼을 놓으면 강한 탄이 나간다.")]
        public float weakPointSeconds = 4f;
        [Min(0.1f), Tooltip("약점 판정 반지름(m). 놓는 순간 조준이 이 안이어야 맞는다.")]
        public float weakPointRadius = 3f;
        [Min(0.1f), Tooltip("약점에 강한 탄이 맞았을 때 보스가 튕겨나는 시간(초).")]
        public float weakPointStagger = 4f;
        [Min(0f), Tooltip("로봇 내구도가 이 값 아래면 적의 예고가 길어진다. 0 = 끔.")]
        public float lowHullBelow;
        [Min(1f), Tooltip("내구도가 낮을 때 예고에 곱하는 값.")]
        public float lowHullTelegraphScale = 1.3f;
        [Min(0f), Tooltip("맞붙은 동안 자폭 드론이 하나씩 오는 간격(초). 0 = 안 온다. 혼자 할 때는 두 배로 뜸하다. 큰 탄의 속도·요격·피해를 그대로 쓴다.")]
        public float droneEvery;
        [Tooltip("자폭 드론이 뜨는 곳.")]
        public Vector3 droneFrom;
        [Min(0f), Tooltip("P1이 스틱을 옆으로 튕기면 비키는 거리(m). 0 = 옆으로 한 걸음 없음.")]
        public float sideStepDistance;
        [Min(0.05f), Tooltip("비키는 데(돌아오는 데) 걸리는 시간(초).")]
        public float sideStepSeconds = 0.4f;
        [Min(0f), Tooltip("비킨 자리에 머무는 시간(초). 그 뒤 제자리로 돌아온다.")]
        public float sideStepHold = 1.5f;
        [Min(0f), Tooltip("보스가 헬기를 노린 일격에 맞으면 P2의 포가 멈추는 시간(초).")]
        public float heliJamSeconds = 5f;
        [Min(1), Tooltip("자폭 떼 부르기에 한꺼번에 오는 드론 수. 혼자 할 때는 절반.")]
        public int swarmCount = 4;
        [Min(0f), Tooltip("막이 바뀔 때 보스가 물러서서 자세를 다시 잡는 시간(초). 그동안 서로 피해가 없다.")]
        public float actBreakSeconds = 2f;
        [Min(0f), Tooltip("검과 방패가 부서지는 순간 시간이 느려지는 길이(실제 초). 빠르기는 perfectSlowScale. 0 = 끔.")]
        public float breakSlowSeconds = 0.4f;

        [Header("보스전 앞 장면 (기획안 5절의 장면 0, 1, 2. 모두 실제 초)")]
        [Tooltip("켜면 보스가 나오기 전에 준비, 자폭 드론 여섯, 등장 영상 자리를 거친다. 운영자가 N으로 넘길 수 있다.")]
        public bool intro;
        [Tooltip("1인 게임(2026-12-04 선우): 헬기와 P2가 없다. 규칙은 혼자 하는 갈래로 돌고, 헬기의 모습과 소리, P2에게 하는 말을 끈다.")]
        public bool singlePlayer;
        // 실제 시연 장면은 Build에서 intro를 켠다. 연습을 넘기거나 즉시 재도전해도 같은 규칙을 쓴다.
        public bool Exhibition => singlePlayer && intro && IsBoss(this, 0);
        [Range(0.1f, 1f)] public float demoBossHealth = 0.4f;
        [Range(0f, 1f), Tooltip("피격과 방어 때 실제로 밀리는 거리. 0이면 발을 고정한다.")] public float pushScale = 1f;
        [Range(0.1f, 1f)] public float demoDamageTaken = 0.28f;
        [Range(0f, 1f)] public float guardCost = 0.25f;
        [Min(0f)] public float guardRecovery = 0.55f;
        [Min(1f)] public float swordCounterBonus = 1.5f;
        [Min(0.5f)] public float punchChainSeconds = 1.5f;
        public static float FistBonus(int hit) => hit == 2 ? 1.2f : hit == 3 ? 1.6f : hit == 4 ? 2.4f : 1f;
        [Tooltip("닿음 판정(2026-12-06): 보스 근접 공격의 맞음과 막힘을 대검이나 발이 실제로 로봇의 무엇(방패, 검, 몸)에 닿았는지로 정한다. 끄면 예전처럼 내려치기가 끝나는 시간과 막는 쪽으로 정한다.")]
        public bool contactRules = true;
        [Tooltip("P2의 헬기가 떠오르기 시작하는 자리(로봇 오른발 옆).")]
        public Vector3 gunnerStart;
        [Min(0f), Tooltip("떠오르는 데 걸리는 시간. 0이면 처음부터 제자리에 있다(멀미가 나면 0으로).")]
        public float liftSeconds = 15f;
        [Min(0f), Tooltip("준비 장면의 최대 길이. 둘 다 해 볼 것을 다 해 보면 먼저 넘어간다. 0 = 다 해 볼 때까지 기다린다(운영자가 N으로 넘길 수 있다).")]
        public float setupSeconds = 45f;
        [Tooltip("준비 장면에서 P2가 쏴 보는 폐차 셋의 자리.")]
        public Vector3[] wrecks = new Vector3[0];
        [Min(0.5f), Tooltip("폐차를 맞힌 것으로 보는 반지름.")]
        public float wreckRadius = 5f;
        [Min(0), Tooltip("장면 1에 오는 자폭 드론 수.")]
        public int introDrones = 6;
        [Min(0.5f), Tooltip("장면 1의 자폭 드론 간격.")]
        public float introDroneGap = 5f;
        [Min(0), Tooltip("일부러 P2가 잡기 어렵게 빨리 오는 드론의 차례(1부터). 0이면 없다.")]
        public int introFastDrone = 4;
        [Min(1f), Tooltip("빨리 오는 드론의 빠르기(보통의 몇 배).")]
        public float introFastSpeed = 2.2f;
        [Min(0f), Tooltip("보스가 걸어 나오지 않는 장면에서 등장 장면의 길이(초).")]
        public float entranceSeconds = 20f;
        [Tooltip("등장 장면: 보스가 entranceFrom에서 나타나 로봇 앞까지 걸어온다. 조종석에 앉은 채로 본다(시야를 옮기지 않는다). 다 오면 보스전이 시작된다.")]
        public bool entranceWalk;
        [Tooltip("등장 장면에서 보스가 나타나는 자리(맵에서는 불타는 벽돌 건물 안).")]
        public Vector3 entranceFrom;
        [Tooltip("등장 영상(윤주, 2026-12-14). StreamingAssets 안의 파일 이름. 있으면 등장 장면에서 보스가 걸어오는 대신, 어두운 곳의 큰 화면으로 영상을 보고 " +
                 "영상의 마지막 컷에서 화면 속이 실제 세상이 되어 넓어진다(IntroScreen). 보스는 그동안 보스전 자리에 서 있다. 비우거나 파일이 없으면 걸어오는 등장.")]
        public string introVideo = "intro.mp4";
        [Min(0f), Tooltip("화면과 소리를 멈추는 시각(초). 58초에서 intro.58.png를 고정하고 조종석을 연다.")]
        public float introVideoCut = 58f;
        [Range(30f, 100f), Tooltip("영상 화면의 가로 크기(도).")]
        public float introScreenDegrees = 64f;
        [Range(30f, 100f), Tooltip("영상 속 앞유리와 실제 조종석의 크기가 겹치는 세로 화각(도). 헤드셋의 투영은 바꾸지 않는다.")]
        public float introVideoFov = 76.1f;
        /// <summary>등장 영상의 길이(초). 실행 중에 IntroScreen이 영상을 열어 채운다. 0이면 영상이 없다(걸어오는 등장).</summary>
        [System.NonSerialized] public float introVideoSeconds;
        /// <summary>등장 영상 앞에 세상이 어두워지는 시간, 넘긴 뒤 화면이 세상으로 열리기까지, 열린 뒤 보스전까지 기다리는 시간(초).</summary>
        public const float IntroLead = 1f, IntroOpen = 4f, IntroTail = 0.5f;
        /// <summary>영상으로 하는 등장에서 보스가 서 있는 거리(m). 1차 영상 58초 장면의 보스 크기에서 잰 값. 보스전이 시작되면 보스전 자리(22)까지 달려든다.</summary>
        public const float IntroBossDistance = 32f;
        // 사진에서 오른쪽 기둥의 밑면과 왼쪽 창고 벽이 보이는 지점. 맵 위의 영상 등장에만 쓴다.
        [Min(0f), Tooltip("영상의 창고와 크레인 위치를 맞추기 위해 어두워진 뒤 두 기체가 물러날 거리(m).")]
        public float introSetback = 10f;
        public Vector3 IntroSeat => mechZones != null && mechZones.Length > 0
            ? mechStart + Quaternion.Euler(0f, mechYaw, 0f) * Vector3.back * introSetback : mechStart;
        public Vector3 IntroDirection => Quaternion.Euler(15.32f, mechYaw, 0f) * Vector3.forward;
        /// <summary>등장 장면에서 영상을 게임으로 넘기는 시각(등장 장면의 초). 영상이 없으면 0.</summary>
        public float IntroHandoff => introVideoSeconds > 0f ? IntroLead + Mathf.Min(introVideoCut, introVideoSeconds) : 0f;
        /// <summary>영상으로 하는 등장 장면의 전체 길이(초). 영상이 없으면 0.</summary>
        public float IntroVideoTotal => introVideoSeconds > 0f ? IntroHandoff + IntroOpen + IntroTail : 0f;
        [Min(0f), Tooltip("준비 장면에서 해 볼 것을 다 한 뒤 다음 장면으로 넘어가기까지의 숨 고르기(초).")]
        public float setupDoneHold = 1.5f;

        [Header("마무리 (보스 체력이 끝 선까지 내려간 뒤. 모두 실제 초)")]
        [Min(0f), Tooltip("보스가 대검을 드는 시간. 이 뒤에 P1의 지시가 뜬다.")]
        public float finaleRaiseSeconds = 1.2f;
        [Min(0.05f), Tooltip("P1이 이만큼 막고 있으면 받아 낸 것으로 본다.")]
        public float finaleCatchHold = 0.3f;
        [Min(0.1f), Tooltip("P2가 가슴의 표시를 이만큼 맞히면 터진다.")]
        public float finaleOpenSeconds = 1.5f;
        [Min(1), Tooltip("1인 시연은 마무리 일격까지 포함한 횟수(최소 두 번). 그 외에는 가슴을 여는 데 필요한 횟수.")]
        public int finaleOpenPunches = 3;
        public int FinaleOpenHits => Mathf.Max(1, finaleOpenPunches - (Exhibition ? 1 : 0));
        [Min(0f), Tooltip("1인 게임: 마무리는 보스에게 이만큼(서는 거리에 더한 값) 안으로 다가가야 할 수 있다. 멀리서 시작됐으면 걸어 들어간다.")]
        public float finaleNear = 10f;
        [Range(1f, 30f), Tooltip("가슴의 표시에서 이 각도 안을 겨누고 쏘면 맞은 것으로 본다.")]
        public float finaleAimDegrees = 7f;
        [Min(0.1f), Tooltip("P1이 주먹을 낸 뒤 이만큼은 P2를 기다려 준다.")]
        public float finaleWindSeconds = 1.5f;
        [Min(0f), Tooltip("마지막 일격이 들어간 뒤 보스가 쓰러질 때까지.")]
        public float finaleBlowSeconds = 2f;
        [Min(0f), Tooltip("한 단계에서 이만큼 아무도 못 하면 저절로 넘어간다(전시에서 멈춰 있지 않게). 0 = 끝까지 기다린다.")]
        public float finaleAutoSeconds = 15f;
        [Min(0f), Tooltip("보스와 맞붙은 지 이만큼 지나면 체력과 상관없이 마무리로 넘어간다. 0 = 끔.")]
        public float finaleAfterSeconds = 210f;
        [Range(0.3f, 0.9f), Tooltip("가슴의 표시 높이(보스 키에 대한 비율).")]
        public float finaleChestHeight = 0.74f;

        [Header("고로 (B08)")]
        public Vector3 furnacePoint = new Vector3(100f, 45f, 715f);
        [Tooltip("고로가 버티는 피격 수.")]
        [Min(1)] public int furnaceHits = 3;

        /// <summary>규칙 수치는 호스트(P1) PC에서 바꾼 것만 판정에 쓰인다. P2 PC에서는 화면 표시에만 쓰인다.</summary>
        public void AddTuning(TuningList list)
        {
            const string Group = "교전: 규칙·연출", Team = "교전: 공중포대·성능";
            var s = this;
            list.Describe(Group, "호스트(P1) PC에서 바꾼 값만 판정에 쓰인다. 적을 때리고, 딱 맞춰 막아 본다.\n팔이 잠깐 서는 것과 시간이 느려지는 것이 어색하거나 어지럽지 않은지 본다.");
            if (Exhibition) list.AddFloat(Group, "sk.slide", "충격에 기체가 밀리는 정도 (0은 고정)", () => s.pushScale, v => s.pushScale = v, 0f, 1f, 0.1f, 1);
            list.AddFloat(Group, "sk.mechSpeed", "로봇 속도(m/s)", () => s.mechSpeed, v => s.mechSpeed = v, 4f, 16f, 0.5f, 1);
            list.AddFloat(Group, "sk.mechAccel", "전속력까지 걸리는 시간(초)", () => s.mechAccelSeconds, v => s.mechAccelSeconds = v, 0f, 1.5f, 0.05f);
            list.AddFloat(Group, "sk.mechStop", "멈추는 데 걸리는 시간(초)", () => s.mechStopSeconds, v => s.mechStopSeconds = v, 0f, 1.5f, 0.05f);
            list.AddFloat(Group, "sk.hitStop", "타격 멈춤(초)", () => s.grunt.hitStopSeconds, v => s.grunt.hitStopSeconds = v, 0f, 0.15f, 0.01f);
            list.AddFloat(Group, "sk.finishStop", "마무리 한 방 멈춤(초)", () => s.grunt.finishStopSeconds, v => s.grunt.finishStopSeconds = v, 0f, 0.3f, 0.01f);
            list.AddFloat(Group, "sk.slowSeconds", "딱 맞춰 막기: 느린 시간(초)", () => s.perfectSlowSeconds, v => s.perfectSlowSeconds = v, 0f, 0.4f, 0.01f);
            list.AddFloat(Group, "sk.slowScale", "딱 맞춰 막기: 느린 동안 빠르기", () => s.perfectSlowScale, v => s.perfectSlowScale = v, 0.1f, 1f, 0.05f);
            list.AddFloat(Group, "sk.perfectWindow", "딱 맞춰 막기로 쳐 주는 시간(초)", () => s.grunt.perfectWindow, v => s.grunt.perfectWindow = v, 0.1f, 0.6f, 0.05f);
            list.AddFloat(Group, "sk.engage", "적이 서는 거리(m)", () => s.grunt.engageDistance, v => s.grunt.engageDistance = v, 15f, 30f, 0.5f, 1);
            list.AddCheck(Group, "sk.hitStopFeel", "타격 순간 팔이 서는 것이 어색하지 않다");
            list.AddCheck(Group, "sk.slowFeel", "딱 맞춰 막을 때 느려짐이 어지럽지 않다");
            list.AddCheck(Group, "sk.enemySize", "맞붙은 적의 크기와 거리가 알맞다");

            list.Describe(Team, "두 PC를 접속해 P2 자리에서 본다. 고개를 빠르게 돌려 화면이 끊기는지 본다.");
            list.AddCheck(Team, "sk.p2View", "P2 자리에서 로봇과 적이 한눈에 보인다");
            list.AddCheck(Team, "sk.p2Aim", "P2의 포가 손이 가리키는 곳으로 나간다");
            list.AddCheck(Team, "sk.p2Shield", "P2 화면의 로봇도 차폐판을 펴고 접는다");
            list.AddCheck(Team, "sk.smooth", "고개를 돌려도 화면이 끊기지 않는다");
        }

        /// <summary>장면 1 "첫 상대": 정비고 앞 마당에서 돌격형 둘과 차례로 싸운다(제작 명세).</summary>
        public static SkirmishSettings Scene1() => new SkirmishSettings
        {
            mechStart = new Vector3(0f, 0f, 65f),
            mechArea = new Vector4(-40f, 40f, 40f, 100f),
            mechSpeed = 10f,
            gunnerPost = new Vector3(20f, 50f, 40f),
            missiles = 3,
            rangedEnemies = false,
            mechGun = false,
            reboots = 1,
            restartElsewhere = true,
            mechRestart = new Vector3(0f, 0f, 40f),
            grunts = new[]
            {
                // 돌격형 1: 내려치기만, 가드를 굳히지 않음, 첫 적이라 예고가 길다.
                new GruntWave { start = new Vector3(0f, 0f, 130f), spec = new GruntSpec { holdSeconds = 1.2f, guardEveryDamage = 0f } },
                // 돌격형 2: 한 대 맞으면 가드를 굳힌다. P2가 열어 줘야 한다.
                new GruntWave { start = new Vector3(15f, 0f, 135f), spec = new GruntSpec { firstGuardDamage = 25f, guardEveryDamage = 60f } },
            },
        };
    }

    public partial class SkirmishSettings
    {
        /// <summary>
        /// 장면 2 "적치장"의 돌격형 쪽(제작 명세): 제강동 옆 길을 달려 서 있는 돌격형 3과 맞붙고, 이어서 돌격형 4와 5가 같이 온다.
        /// 포격형 B·C와 고로 포격, 작업대 옮기기, 드론은 여기 넣지 않았다(P2 담당 몫).
        /// </summary>
        public static SkirmishSettings Scene2() => new SkirmishSettings
        {
            mechStart = new Vector3(0f, 0f, 65f),
            // 길(폭 28)과 적치장 마당.
            mechZones = new[] { new Vector4(-14f, 40f, 14f, 185f), new Vector4(-60f, 185f, 60f, 260f) },
            mechSpeed = 10f,
            gunnerPost = new Vector3(20f, 50f, 180f),
            missiles = 3,
            rangedEnemies = false,
            mechGun = false,
            reboots = 1,
            restartElsewhere = true,
            mechRestart = new Vector3(0f, 0f, 70f),
            grunts = new[]
            {
                // 돌격형 3: 제자리에서 큰 탄을 한 번 쏘고 기다린다. 내려치기와 휘두르기를 번갈아.
                new GruntWave
                {
                    start = new Vector3(0f, 0f, 222f), shellWhenRobotPassesZ = 90f,
                    spec = new GruntSpec { standStill = true, attacks = new[] { GruntAttack.Slam, GruntAttack.Swing } },
                },
                // 돌격형 4: 먼저 맞붙는다.
                new GruntWave
                {
                    start = new Vector3(-25f, 0f, 275f),
                    spec = new GruntSpec { attacks = new[] { GruntAttack.Slam, GruntAttack.Slam, GruntAttack.Swing } },
                },
                // 돌격형 5: 4와 같이 출발해 35 거리에서 기다리며 큰 탄을 쏜다.
                new GruntWave
                {
                    start = new Vector3(25f, 0f, 280f), withPrevious = true,
                    spec = new GruntSpec { attacks = new[] { GruntAttack.Swing, GruntAttack.Slam } },
                },
            },
        };
    }

    public partial class SkirmishSettings
    {
        /// <summary>
        /// 보스전(기획안 2026-11-26): 보스가 22 앞에 서서 대검으로 왼쪽 베기(내려베기)와 오른쪽 베기를 한다. 방패는 없다. 튕겨난 동안에만 피해가 들어간다.
        /// 체력 800에서 2막(속임 베기, 헬기를 노림, 자폭 떼), 400에서 3막(검과 방패를 잃고 큰 내려베기와 찌르며 돌진이 더해진다), 60에서 끝난다. 마지막 일격은 아직 없다(이름의 Act1은 1막만 있던 때의 것).
        /// 회색 상자 장면용 자리다. 로봇이 북쪽(+Z)을 본다.
        /// </summary>
        public static SkirmishSettings BossAct1() => BossAct1At(new Vector3(-350f, 0f, 450f), 0f);

        /// <summary>
        /// 같은 1막을 맵 위 고로 앞에 놓는다(기획안 2절): 로봇 (100, 0, 632)이 동쪽을 보고, 보스는 (122, 0, 632), P2는 (111, 40, 595)에서 북쪽을 본다.
        /// </summary>
        public static SkirmishSettings BossAct1OnMap()
        {
            var s = BossAct1At(new Vector3(100f, 0f, 632f), 90f);
            // 싸움터를 넓게 쓴다(2026-12-02 선우). 맵에서 빈 땅을 재 보니(MapOpenGround) 싸움터는 남쪽 크레인과 북쪽 건물 사이의
            // 동서 통로 한가운데였고, 이 통로가 동서로 400m쯤 뚫려 있다. 건물에서 10m쯤 띄워 두 칸으로 잡는다.
            s.mechZones = new[]
            {
                new Vector4(45f, 600f, 255f, 666f),     // 동쪽 통로(처음 자리 포함): 폭 66
                new Vector4(-150f, 600f, 45f, 655f),    // 서쪽 마당: 폭 55(북쪽에 배관 다리가 있다)
            };
            // 보스도 같은 통로 안에만 선다.
            s.arenaZones = s.mechZones;
            // 등장: 정면 165m의 불타는 벽돌 건물 안(서쪽 벽의 구멍 뒤)에서 나타나 걸어온다.
            s.entranceFrom = new Vector3(284f, 0f, 660f);
            return s;
        }

        /// <summary>
        /// 로봇의 자리와 방향을 받아 나머지 자리를 로봇 기준으로 놓는다: 보스는 앞 22, P2는 오른쪽 37·앞 11·높이 40에서 싸움을 옆으로 본다.
        /// </summary>
        /// <summary>그 번호의 적이 보스인가(튕겨난 동안에만 피해가 들어가는 적).</summary>
        public static bool IsBoss(SkirmishSettings s, int index) =>
            s.grunts != null && index >= 0 && index < s.grunts.Length && s.grunts[index].spec.openOnlyWhenStaggered;

        /// <summary>로봇이 걸을 수 있는 네모(월드 축에 맞춘 것). center에서 facing 기준 좌우 side, 뒤로 back, 앞으로 front.</summary>
        static Vector4 Area(Vector3 center, Quaternion facing, float left, float right, float back, float front)
        {
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (var corner in new[] { new Vector3(-left, 0f, -back), new Vector3(right, 0f, -back), new Vector3(-left, 0f, front), new Vector3(right, 0f, front) })
            {
                var p = center + facing * corner;
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            return new Vector4(minX, minZ, maxX, maxZ);
        }

        public static SkirmishSettings BossAct1At(Vector3 mech, float yaw)
        {
            var facing = Quaternion.Euler(0f, yaw, 0f);
            return new SkirmishSettings
            {
                mechStart = mech,
                mechYaw = yaw,
                singlePlayer = true,
                // 로봇이 걷는다(2026-12-01 선우): 앞뒤와 옆으로 스틱 이동. 방향은 사람이 몸을 돌려 정한다. 옆으로 튕겨 비키는 한 걸음은 뺀다.
                // 마당: 로봇의 처음 자리에서 왼쪽 18, 오른쪽 6, 뒤로 14, 앞으로 10.
                // 오른쪽(헬기 쪽)이 좁은 까닭: 헬기 바로 밑으로 들어가면 P2의 눈에서 기수에 가려 로봇도 보스도 안 보인다(2026-12-02 P2 화면에서 확인).
                sideStepDistance = 0f,
                mechSpeed = 8f,
                // 무거운 몸: 전속력까지 0.7초, 멈추는 데 0.45초(약 1.8 밀리며 선다).
                mechAccelSeconds = 0.7f, mechStopSeconds = 0.45f,
                // 헬기가 싸움을 따라온다: 싸움터가 넓어지면 제자리 헬기에서는 싸움이 눈 밖으로 나간다.
                heliFollowSpeed = 7f,
                // 몸 돌리기(2026-12-03): 보스가 옆으로 돌거나 멀리 끌고 가도 로봇의 몸이 느릿하게 따라 돈다. 1초에 22도.
                mechTurnSpeed = 22f, mechTurnDeadzone = 7f,
                // 막이 바뀔 때 내구도를 다 채우지 않고 깎인 것의 절반만 채운다. 앞 막에서 맞은 것이 뒤까지 남는다.
                actRefill = 0.5f,
                // 뒤로 빠지기(2026-12-02 선우): 0.45초에 10을 물러난다. 3초에 한 번. 물러나면 대검이 닿지 않는 규칙과 맞물려 '피하기'가 된다.
                dashDistance = 10f, dashSeconds = 0.45f, dashCooldown = 3f,
                bigShellTurn = 45f,
                mechArea = Area(mech, facing, 18f, 6f, 14f, 10f),
                gunnerPost = mech + facing * new Vector3(37f, 40f, 11f),
                gunnerYaw = yaw - 90f,
                gunnerStart = mech + facing * new Vector3(14f, 2f, 0f),
                wrecks = new[] { mech + facing * new Vector3(-8f, 0f, 30f), mech + facing * new Vector3(4f, 0f, 38f), mech + facing * new Vector3(14f, 0f, 30f) },
                // 2026-11-27 선우 확정: 높이 40, 기수 15° 숙임. 수평이면 계기판과 기수가 싸움을 가린다.
                gunnerPitch = 15f,
                // 우리 로봇은 왼팔 방패와 오른팔 검으로 시작한다. 3막에 들어갈 때 둘 다 잃는다.
                swordDamage = 40f,
                missiles = 3,
                // 강한 탄은 셋까지 쥐고, 쓰면 한 발씩 다시 찬다.
                missileRecharge = 20f,
                // 시간으로 끊지 않는다(2026-12-01 선우): 준비 장면은 다 해 볼 때까지, 보스전과 마무리는 끝날 때까지. 막히면 운영자가 N으로 넘긴다.
                setupSeconds = 0f,
                // 1인 시연은 방패와 검 연습에서 바로 등장 영상으로 이어진다.
                introDrones = 0,
                // 등장: 보스가 앞 150에서 나타나 걸어온다(맵에서는 불타는 건물 안에서).
                entranceWalk = true, entranceFrom = mech + facing * new Vector3(0f, 0f, 150f),
                finaleAutoSeconds = 0f,
                finaleAfterSeconds = 0f,
                rangedEnemies = false,
                mechGun = false,
                reboots = 1,
                gruntHeight = 35f,
                gruntRadius = 8f,
                lowHullBelow = 30f,
                // 1인 게임에는 자폭 드론이 없다.
                droneEvery = 0f,
                droneFrom = mech + facing * new Vector3(-25f, 45f, 170f),
                grunts = new[]
                {
                    new GruntWave
                    {
                        start = mech + facing * new Vector3(0f, 0f, 22f), endAtHp = 60f, finale = true,
                        // 막은 둘이다(기획 문서 2절): 1막은 체력 100~40%, 40%가 되는 순간 검이 부러지고 2막. 방패는 끝까지 있다.
                        // 2막은 짧고 세다: 템포가 빠르고(1.15), 줄의 끝이 갈리고, 땅 울림·구조물 던지기·난무가 더해진다(아래 lines).
                        acts = new[]
                        {
                            new GruntAct { belowHp = 480f, tempo = 1.15f, breakWeapons = true },
                        },
                        spec = new GruntSpec
                        {
                            hp = 1200f, soloHp = 900f,
                            // 왼팔 포의 과부하(2026-12-05 선우): 포격(6발 + 모아 쏘기) 두세 번이면 모아 쏘기에서 터진다. 포 줄이 80%부터 나오니 1막 후반쯤이다.
                            cannonHeatLimit = 14f, cannonHeatShot = 1f, cannonHeatCharged = 3f, cannonBurstStagger = 4f,
                            // 막 전환: 32m에서 멈춰 내리찍고 칼끼리 맞댄다(2026-12-06). 평소 거리(22m)에서는 대검 끝이 로봇 몸을 지나간다.
                            breakerSlamDistance = 32f,
                            // 예고 1.2초 = 올림 0.4 + 멈춤 0.5 + 내려침 0.3.
                            holdSeconds = 0.5f, guardEveryDamage = 0f,
                            // 줄(기획 문서 7절 "어느 줄이 언제 나오나"): 보스 체력이 깎일 때마다 새 줄이 풀린다. 숫자는 사람이 해 보고 고칠 값이다.
                            // 1막(가르치는 막): 100~80% 좌우 베기·밀어내고 베기, 80~60% 엇박 베기·쓸어 마무리·포격, 60~40% 방패 깨기·모아 돌진. 줄의 끝은 갈리지 않는다.
                            // 2막(시험하는 막, 40%부터): 땅 울림(전환 뒤의 첫 줄)·구조물 던지기·난무(20%와 9%에서 한 번씩). 1막의 줄이 다시 나오되 끝이 갈린다.
                            // 포를 근접과 엮은 줄: 쏘고 들어오기와 베고 빠지며 쏘기는 포격을 본 뒤(70%)부터, 포로 몰아넣고 돌진은 2막부터.
                            lines = new[]
                            {
                                new LineGate { line = BossLine.LeftRight, at = 1f }, new LineGate { line = BossLine.PushCut, at = 1f },
                                new LineGate { line = BossLine.Offbeat, at = 0.8f }, new LineGate { line = BossLine.SweepEnd, at = 0.8f }, new LineGate { line = BossLine.Barrage, at = 0.8f },
                                new LineGate { line = BossLine.ShootIn, at = 0.7f }, new LineGate { line = BossLine.CutShoot, at = 0.7f },
                                new LineGate { line = BossLine.ShieldBreak, at = 0.6f }, new LineGate { line = BossLine.Rush, at = 0.6f },
                                new LineGate { line = BossLine.Quake, at = 0.4f }, new LineGate { line = BossLine.Wreck, at = 0.4f }, new LineGate { line = BossLine.ShootRush, at = 0.4f },
                                new LineGate { line = BossLine.Flurry, at = 0.2f },
                            },
                            variantsAt = 0.4f, flurryAt = new[] { 0.2f, 0.09f },
                            // 줄에 쓰이는 낱 동작 전부(줄로 싸울 때는 위의 lines가 정한다. 이 목록은 줄을 쓰지 않는 확인용 실행에서만 본다).
                            attacks = new[]
                            {
                                GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Kick, GruntAttack.Sweep, GruntAttack.Slide, GruntAttack.BigSlam, GruntAttack.JumpSlam,
                                GruntAttack.Shot, GruntAttack.ChargedShot, GruntAttack.Rush, GruntAttack.Quake, GruntAttack.Throw,
                            },
                            // 연속기: 가운데 일격은 막아도 끊기지 않고, 마지막을 막거나 딱 맞춰 막아야 틈이 난다.
                            comboFlow = true,
                            // 맞고 나서 2.5초 안에 또 맞은 것은 절반만 들어온다(2026-12-04 측정: 없으면 솜씨 30%인 자동 조작이 보스를 한 번도 못 깎고 쓰러졌다).
                            comboMercy = 2.5f,
                            openOnlyWhenStaggered = true, firstTimeScale = 1.5f, strongShotTarget = true, specialsOnce = false,
                            // 틈 밖에서도 칠 수 있다: 보스가 대검으로 막아 내고(피해 15%), 막아 낸 피해가 240 쌓이면 자세가 무너져 5초 틈이 열린다(2026-12-09: 팀원의 무너짐 1.8초 + 꿇은 채 1초 + 일어서기 2초).
                            // 검 한 번이 40이라 여섯 번, P2의 포가 같이 쏘면 더 빨리. 공격을 마치고 서 있을 때만 무너지므로 보스의 공격은 그대로 막아야 한다.
                            postureBreak = 240f, postureChip = 0.15f, postureCannon = 3f, postureStagger = 5f, postureRest = 5f,
                            // 돌진은 걸어서 피한다: 예고 동안 옆으로 4 넘게 걸어 나가면 빗나간다.
                            dodgeByWalking = true, dodgeDistance = 4f,
                            // 발놀림: 공격하는 동안에는 발을 붙이고, 공격 사이에 걸어서(초속 9) 자리를 잡는다. 공격을 마칠 때마다 로봇 둘레를 10씩(반걸음쯤, 한 발을 옮겨 디딘다) 번갈아 돈다.
                            // 7 넘게 물러나 있으면 대검이 닿지 않는다.
                            plantFeet = true, footSpeed = 9f, circle = 10f, reachMiss = 7f,
                            // P2가 예고를 흔든다: 대검을 든 동안 포 10발(쉬지 않고 1.25초)을 맞히면 그 일격은 막기 쉽고 약해진다.
                            shakeHits = 10,
                            // 판단: 공격 목록을 순서대로 돌지 않고, 상황을 보고 묶음을 고른다(2026-12-02 선우). 목록은 그 막에서 쓸 수 있는 공격이다.
                            brain = true,
                            // 대비: P1이 휘두르기 시작하면 절반쯤은 옆으로 8 빠져 피하고 되받아친다(자세가 쌓일수록 못 피한다).
                            // P2의 포가 잇달아 12발(1.5초) 맞으면 대검을 세워 1.6초 가린다. 그동안은 P1의 검이 자세를 두 배로 흔든다.
                            evade = 0.5f, evadeDistance = 8f, evadeCooldown = 5f, coverHits = 12, coverSeconds = 1.6f,
                            // 유인(30 떨어진 곳으로 걸어가 기다리기)은 줄로 싸울 때는 쓰지 않는다. 거리는 원거리 줄이 바꾼다(기획 문서 8절).
                            lure = 30f, lureWait = 4f,
                            // 템포와 맷집(2026-12-02 측정): 그대로 두면 서툰 자동 조작(솜씨 50%)도 43초에 끝낸다. 대검을 들어 닿기까지 1.2초라 키 35m에 비해 빠르기도 했다.
                            // 예고·회복·서 있는 시간을 1.35배로 늘리고(닿기까지 1.6초), 받는 피해를 2.5로 나눈다.
                            // 1인 게임(2026-12-04 측정): P2의 포와 강한 탄이 없으니 맷집을 2.5에서 1.5로 내린다.
                            tempo = 1.35f, toughness = 1.5f,
                            // 아픔(2026-12-03 측정): 솜씨 60%인 자동 조작이 내구도 100으로 끝냈다. 맞는 피해를 1.6배로(일격 24, 큰 내려베기 64, 돌진 48).
                            // 1인 게임(2026-12-04 측정): 연속기가 생겨 한 번 틀리면 두세 대를 잇달아 맞는다. 1.6배 그대로면 솜씨 60%인 자동 조작이 37초에 쓰러졌다. 1배로 되돌린다(일격 15, 큰 내려베기 40, 돌진 30).
                            damageScale = 1f,
                            // 튕겨나면 뒤로 6 밀려난다. 조종석 앞으로 고꾸라져 대검이 눈앞을 가로지르던 것을 없애고, 틈이 난 몸이 P2에게 보이게.
                            recoil = 6f, recoilSeconds = 0.6f,
                        },
                    },
                },
            };
        }
    }

    /// <summary>보스전의 둘째 막부터, 막 하나의 설정.</summary>
    [Serializable]
    public class GruntAct
    {
        [Min(1f), Tooltip("체력이 이 값까지 내려가면 이 막이 시작된다. 한 방에 넘겨도 체력은 여기서 멈춘다. 혼자 할 때는 체력 비율만큼 낮아진다.")]
        public float belowHp = 1f;
        [Min(0f), Tooltip("이 막에서 자폭 드론이 오는 간격(초). 0이면 droneEvery 그대로.")]
        public float droneEvery;
        [Min(0f), Tooltip("이 막의 템포(1보다 크면 느리다). 0이면 처음 값 그대로.")]
        public float tempo;
        [Tooltip("이 막의 공격 순서. 비어 있으면 앞의 것을 그대로 쓴다.")]
        public GruntAttack[] attacks = new GruntAttack[0];
        [Tooltip("이 막에 들어갈 때 물러서는 대신 한 번 크게 내려쳐 로봇의 검을 부러뜨린다(피해 없음). 방패는 남는다.")]
        public bool breakWeapons;
    }

    [Serializable]
    public class GruntWave
    {
        [Tooltip("둘째 막부터 차례로. 비어 있으면 막이 하나다.")]
        public GruntAct[] acts = new GruntAct[0];
        [Min(0f), Tooltip("체력이 이 값까지 내려가면 이 적과의 싸움을 끝낸다(보스전의 한 막). 0이면 쓰러질 때까지. 혼자 할 때는 체력 비율만큼 낮아진다.")]
        public float endAtHp;
        [Tooltip("endAtHp에서 그냥 끝내지 않고 두 사람이 같이 넣는 마무리를 거친다(보스).")]
        public bool finale;
        public Vector3 start;
        public GruntSpec spec = new GruntSpec();
        [Tooltip("앞 번호의 돌격형과 동시에 출발해 35 거리에서 기다린다. 혼자 할 때는 앞의 적이 쓰러진 뒤에 출발한다.")]
        public bool withPrevious;
        [Tooltip("로봇이 이 남북 좌표를 지나면 큰 탄을 한 번 겨눈다. 0이면 안 쏜다.")]
        public float shellWhenRobotPassesZ;
    }
}
