using System;
using System.Collections.Generic;
using Anseong.Pilot;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스의 온몸 동작(받은 사람형 동작 파일)을 싸움 상태에 맞춰 튼다. 규칙에는 관여하지 않는다.
    /// 동작을 그냥 재생하지 않고, 지금 단계와 남은 시간에 맞는 지점으로 직접 옮긴다(예고가 끝나는 순간과 칼이 닿는 순간이 규칙과 어긋나지 않게).
    /// 위치는 규칙이 정하므로 동작의 앞뒤 이동은 쓰지 않는다(제자리에서 걷는다).
    /// 대검은 오른손에 붙인다. 동작이 꽂히지 않은 공격은 몸만 서 있기를 틀고 팔과 대검은 <see cref="BossPuppet"/>이 잡는다.
    /// 속임 베기는 예고 동안 대검을 몸 앞에 세우는 동작을 틀고, 베는 순간부터는 그쪽(왼쪽 = 내려베기, 오른쪽 = 가로 베기)의 동작으로 넘어간다.
    /// 동작 파일이 없으면(장면을 만든 PC에 Art/BossMecha/Motions가 없었으면) 아무것도 하지 않고 예전처럼 BossPuppet만 쓴다.
    /// </summary>
    /// <summary>발 하나가 떴다가 내려오는 순간을 센다. 높이는 땅에서 잰 발뼈의 높이(m).</summary>
    public struct FootfallCounter
    {
        float lowest; bool known, up;
        /// <summary>이번에 발을 디뎠으면 true.</summary>
        public bool Landed(float height, float lift)
        {
            if (!known || height < lowest) { lowest = height; known = true; }
            if (!up) { if (height > lowest + lift) up = true; return false; }
            if (height > lowest + lift * 0.5f) return false;
            up = false;
            return true;
        }
    }

    public class BossMotion : MonoBehaviour
    {
        [Serializable]
        public class Move
        {
            public AnimationClip clip;
            [Range(0f, 1f), Tooltip("이 공격이 동작의 어디에서 시작하는가(동작 길이에 대한 비율). 긴 동작의 가운데 한 토막만 쓸 때.")] public float start;
            [Range(0f, 1f), Tooltip("예고 자세가 다 잡힌 지점(동작 길이에 대한 비율). 예고가 끝날 때까지 여기서 멈춘다.")] public float ready = 0.3f;
            [Range(0f, 1f), Tooltip("칼이 닿는 지점. 내려치는 구간이 끝나는 순간에 여기에 온다.")] public float hit = 0.5f;
            [Range(0f, 1f), Tooltip("예고 동안 ready에서 여기까지 천천히 이어 튼다(동작 파일에 들어 있는 버티는 구간). ready 이하면 예고 내내 한 자세로 멈춰 있다.")] public float holdUntil;
            [Range(0.05f, 1f), Tooltip("버티는 구간을 트는 빠르기(1 = 원래 빠르기).")] public float holdSpeed = 0.4f;
            [Range(0f, 1f), Tooltip("이 공격이 동작의 어디에서 끝나는가. 뒤에 다른 공격이 붙어 있는 동작의 앞 토막만 쓸 때. 거두는 단계가 여기까지만 튼다. 1 = 끝까지.")] public float end = 1f;
            [Tooltip("버티는 구간(ready → holdUntil)을 버티는 단계의 길이에 맞춰 늘여 튼다: 버티는 단계가 끝날 때 holdUntil에 와 있다(줄 파일). 끄면 holdSpeed로 틀다가 거기서 멈춘다.")] public bool holdFills;
            [Tooltip("내려치는 구간을 고르게 튼다(끄면 점점 빨라지게 k²). 동작 속에 이미 빨라지는 움직임이 있는 것(뛰어 내려찍기의 뜨고 떨어지기)에 켠다.")] public bool even;
            public bool Has => clip != null;
        }

        [SerializeField] Animator animator;
        [SerializeField, Tooltip("대검을 쥔 손.")] Transform hand;
        [SerializeField, Tooltip("손 기준으로 칼날이 뻗는 방향과 날이 서는 방향.")] Vector3 bladeAxis = Vector3.forward, edgeAxis = Vector3.up;
        [SerializeField] Transform sword;
        [SerializeField, Min(0f)] float swordLength = 20f;
        [SerializeField, Min(0.01f), Tooltip("동작이 바뀔 때 섞이는 시간(초).")] float blend = 0.2f;
        [SerializeField, Min(0.01f), Tooltip("맞아서 튕겨나는 동작으로 넘어가는 시간(초). 짧아야 맞은 것 같다.")] float blendHit = 0.1f;
        [SerializeField, Min(0.01f), Tooltip("튕겨나 주저앉았다가 다음 동작으로 일어서는 시간(초). 길어야 무겁다.")] float blendRise = 0.6f;
        [SerializeField, Min(0.01f), Tooltip("서 있기와 걷기 사이, 공격을 마치고 서는 데 걸리는 시간(초).")] float blendCalm = 0.4f;
        [Min(0.01f), Tooltip("줄의 시작 자세(낮은 자세, 높이 든 자세, 몸 틀기)에서 첫 일격을 들기 시작하는 데로 넘어가는 시간(초). " +
                             "두 자세의 대검 방향이 크게 달라서 기본값(0.2초)으로 섞으면 대검이 한 틱에 30~66도 홱 돈다(2026-12-11 패턴 4~6. 0.5초에도 몸 틀기에서는 41도).")]
        public float blendStance = 0.7f;
        [Min(0.01f), Tooltip("몸을 트는 시작 자세(GS_blocking_1, 대검을 가로로 들어 막는 자세)에서 첫 일격으로 넘어가는 시간(초). 두 자세의 대검이 반대쪽이라 0.7초로 섞으면 칼이 옆으로 한 바퀴 넘게(435도) 감기며 칼끝이 663m/s까지 빨라졌다(패턴 5, 2026-12-11).")]
        public float blendStanceTwist = 1f;
        float[] eased;
        GruntStep shownStep;
        float flurryArc, flurryPeak;

        [Header("동작")]
        public AnimationClip idle;
        public AnimationClip walk, walkBack, stagger, death;
        [Tooltip("틈 밖에서 맞았을 때 대검으로 막아 내는 동작(끝 자세에서 멈춘다).")] public AnimationClip block;

        [Header("줄의 시작 자세 (기획 5절: 시작 자세로 어느 줄인지 알아본다)")]
        [Tooltip("하단(방패 깨기), 상단(난무), 몸을 틂(쓸어 마무리). 줄을 고른 뒤 첫 일격을 들기 전, 서 있는 동안 튼다. " +
                 "처음부터 ready까지 제 빠르기로 자세를 잡고, holdUntil까지 holdSpeed로 이어 튼 뒤 그 자리에 머문다. 비어 있으면 서 있기.")]
        public Move stanceLow = new Move(), stanceHigh = new Move(), stanceTwist = new Move();
        [Min(0f), Tooltip("시작 자세를 틀기 전에 그 동작의 첫 장(대기 자세)으로 먼저 옮겨 가는 시간(초). 시작 자세 동작은 대기 자세에서 시작하는데, " +
                          "앞 패턴이 끝난 자세에서 바로 섞으며 틀었더니 첫 0.2초에 대검이 몸과 다리를 뚫고 홱 넘어갔다(패턴 5·6, 2026-12-11). 0.4초로는 칼이 320도 휙 돌아 0.6초로 늘렸다.")]
        public float stanceSettle = 0.6f;
        [Min(0f), Tooltip("시작 자세가 잡히는 데 적어도 이만큼(초) 쓴다. GS_blocking_1(몸을 틂)은 원래 0.47초 만에 대검을 홱 넘겨 막는 동작이다.")]
        public float stanceEnterMin = 0.85f;
        [Range(1f, 3f), Tooltip("서 있을 시간이 모자라면 시작 자세를 이만큼까지 빨리 튼다. 그래도 모자라면 자세를 잡지 않고 서 있는다: " +
                                "반쯤 틀다 끊고 첫 일격으로 섞으면 몸이 돌다 만 채 되돌아오고 발이 떴다(패턴 4, 2026-12-11).")]
        public float stanceMaxRate = 1.6f;
        [Min(0f), Tooltip("시작 자세가 잡힌 뒤 첫 일격을 들기 전까지 적어도 버티는 시간(초).")] public float stanceHoldMin = 0.25f;
        float stanceTime, stanceRate = 1f, stanceSettleLeft, stanceLeaving;
        bool stanceSkip;
        AnimationClip stanceClip;

        [Header("헛침 (기획 9절: 큰 공격을 헛치면 대검이 땅에 박히고, 뽑는 동안이 틈)")]
        [Tooltip("헛쳐서 열린 틈(회전 베기, 뛰어 내려찍기) 동안 트는 동작. start = 대검이 땅에 박힌 자리, ready = 가장 깊이 주저앉은 자리, holdUntil = 뽑기 시작, end = 다 일어선 자리. " +
                 "틈의 앞 15%에 박힌 채 주저앉고, 다음 45%에 버티며 당기고, 나머지에 뽑아 일어선다.")]
        public Move whiffStuck = new Move();
        bool whiffed;
        /// <summary>헛쳐서 틈이 났다(교전 규칙의 Whiffed 사건). 다음 예고까지 유효하다.</summary>
        public void Whiffed() => whiffed = true;

        [Tooltip("모아 돌진의 모으기(기획 7절 10번: 물러나 몸을 낮추고 추진기를 모은다). 드는 동안 처음부터 ready까지(웅크림), 버티는 동안 holdUntil까지 holdSpeed로 튼다. " +
                 "내지르는 순간부터는 돌진 동작(rush)으로 넘어간다. 비어 있으면 돌진 동작의 앞부분을 느리게 튼다.")]
        public Move rushCharge = new Move();

        [Header("자세 무너짐 (대검을 짚고 무릎 꿇기 → 버티기 → 일어서기)")]
        public AnimationClip kneel, kneelHold, kneelRise;
        [Min(0.05f), Tooltip("무릎 꿇기와 일어서기를 트는 빠르기(1 = 원래 빠르기). 몸이 커서 사람보다 느리다.")] public float kneelSpeed = 0.6f, kneelRiseSpeed = 0.6f;
        [Min(0.05f), Tooltip("꿇은 채 버티는 동작을 트는 빠르기.")] public float kneelHoldSpeed = 0.6f;
        [Min(0.01f), Tooltip("무릎을 꿇기 시작할 때 앞 자세에서 넘어가는 시간(초). 튕겨날 때(blendHit)보다 길어야 내려앉는 것이 보인다.")] public float blendKneel = 0.3f;
        [Min(0.01f), Tooltip("마무리의 일격을 맞고 쓰러지는 동작으로 넘어가는 시간(초). 대검이 땅에서 머리 위로 치켜들리는 것이 보일 만큼.")] public float blendBlow = 0.35f;
        [Range(0f, 0.05f), Tooltip("마무리에서 방패에 대검을 누르는 동안 내려친 자리에서 되돌렸다가 다시 누르는 폭(동작 길이의 비율)과 한 번의 시간(초).")] public float finaleStrain = 0.004f;
        [Min(0.2f)] public float finaleStrainPeriod = 1.3f;
        float strainTime;

        [Header("왼팔 포의 과부하 (열이 쌓이면 포신이 검붉게 달아오르고, 터지면 휘청이고, 막 전환에서 떨쳐 내던진다)")]
        [Tooltip("포가 터져 휘청일 때의 동작.")] public AnimationClip burstHit;
        [Min(0.05f)] public float burstHitSpeed = 0.5f;
        [Range(0f, 1f), Tooltip("휘청임 동작을 burstHitSpeed로 트는 몫. 그 뒤(다시 서는 몫)는 휘청이는 단계가 끝날 때 다 서도록 늦춘다. " +
                                "끝까지 0.5배로 틀었더니 4초 휘청임의 마지막 1.2초를 끝 자세로 굳어 있었다(2026-12-13).")] public float burstHitFast = 0.5f;
        [Min(0.01f), Tooltip("포가 터져 휘청이는 동작으로 넘어가는 시간(초). 맞을 때(blendHit 0.1초)로는 겨누던 포가 한 틱에 5m 튀었다(2026-12-13).")] public float blendBurst = 0.25f;
        [Tooltip("막 전환: 망가진 포를 왼팔로 떨쳐 내던지는 동작(던지기 동작의 한 토막).")] public AnimationClip shed;
        [Range(0f, 1f), Tooltip("떨쳐 내던지기: 시작, 포가 팔을 떠나는 지점, 던지기 끝(동작 길이에 대한 비율).")] public float shedFrom = 0.35f, shedRelease = 0.55f, shedTo = 0.62f;
        [Range(0f, 1f), Tooltip("던진 뒤 몸을 정면으로 되돌리는 끝(비율). 던지기 끝(0.62)은 골반이 96도 돌아간 자세라, 거기서 1초 굳었다가 큰 내려베기로 0.4초 만에 정면으로 돌았다(2026-12-13). " +
                                "동작 속에서 0.95까지 가면 골반이 17도로 돌아온다.")] public float shedEnd = 0.95f;
        [Min(0.05f), Tooltip("던지기를 트는 빠르기와, 던진 뒤 되돌리는 몫의 빠르기(떨쳐 내던지는 단계 3초에 맞춘 값).")] public float shedSpeed = 0.65f, shedRecoverSpeed = 1.35f;
        float shedAt, shedRate, burstRate;
        bool shedPlaying;
        [Tooltip("다 달아올랐을 때 포신의 빛(열).")] public Color heatColor = new Color(1f, 0.28f, 0.06f);
        [Min(0f)] public float heatGlow = 6f;
        float burstTime;
        bool burstHitting, lastCannonBroken, cannonLoose, cannonLanded;
        Transform cannonHome;
        Vector3 cannonLocalPos, cannonLocalScale, lastShedPoint, shedSweep;
        bool hasShedPoint;
        ShedMotion shedMotion;
        float shedElapsed;
        public Vector3? ShedImpact { get; private set; }
        public Vector3? ShedScrape => ShedImpact.HasValue && !cannonLanded
            ? new Vector3(cannonMount.position.x, ShedImpact.Value.y, cannonMount.position.z) : (Vector3?)null;
        Quaternion cannonLocalRot;
        Material[] cannonMats;
        Color[] cannonBase;

        /// <summary>포 모델의 재질을 이 보스만의 것으로 복사해 둔다(달아오름과 그을림을 칠하려고. 원본 재질은 건드리지 않는다).</summary>
        void CannonMaterials()
        {
            if (cannonMats != null || cannonMount == null) return;
            var list = new List<Material>(); var colors = new List<Color>();
            foreach (var r in cannonMount.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var m = new Material(mats[i]);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mats[i] = m; list.Add(m);
                    colors.Add(m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white);
                }
                r.sharedMaterials = mats;
            }
            cannonMats = list.ToArray(); cannonBase = colors.ToArray();
        }

        /// <summary>포신을 열만큼 검붉게 달아오르게 하고, 망가졌으면 그을려 어둡게 한다.</summary>
        void PaintCannon(float heat, bool broken)
        {
            CannonMaterials();
            if (cannonMats == null) return;
            float glow = broken ? 0.15f + 0.1f * Mathf.Sin(loopTime * 9f) : heat * heat * heatGlow;
            for (int i = 0; i < cannonMats.Length; i++)
            {
                var m = cannonMats[i];
                var c = broken ? cannonBase[i] * 0.3f : Color.Lerp(cannonBase[i], cannonBase[i] * 0.35f + heatColor * 0.65f, heat * heat);
                c.a = cannonBase[i].a;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", heatColor * glow);
            }
        }

        // 팔 보정까지 끝난 실제 두 화면 사이의 움직임을 읽는다. 에디터 촬영과 플레이 모두 같은 순서다.
        void TrackShed(float dt)
        {
            if (!shedPlaying || cannonLoose || cannonMount == null || dt <= 0f)
            {
                hasShedPoint = false;
                return;
            }
            Vector3 point = cannonMount.position;
            shedSweep = hasShedPoint ? Vector3.Lerp(shedSweep, (point - lastShedPoint) / dt, 1f - Mathf.Exp(-dt / 0.022f)) : Vector3.zero;
            lastShedPoint = point;
            hasShedPoint = true;
        }

        void DetachCannon()
        {
            cannonHome = cannonMount.parent;
            cannonLocalPos = cannonMount.localPosition; cannonLocalRot = cannonMount.localRotation;
            cannonLocalScale = cannonMount.localScale;
            cannonMount.SetParent(transform.parent, true);
            cannonLoose = true; cannonLanded = false;
            ShedImpact = null;
        }

        void ReleaseCannon(float dt)
        {
            DetachCannon();
            var pose = new Pose(cannonMount.position, cannonMount.rotation);
            shedMotion = new ShedMotion(pose, hasShedPoint ? shedSweep : Vector3.zero, transform.right, transform.position.y, cannonHalfLength);
            shedElapsed = 0f;
            FlyCannon(dt); // 현재 붙어 있는 자세는 지난 프레임의 것. 분리 틱부터 이동한다.
        }

        void FlyCannon(float dt)
        {
            if (!cannonLoose || cannonLanded || dt <= 0f) return;
            shedElapsed += dt;
            var pose = shedMotion.At(shedElapsed);
            cannonMount.SetPositionAndRotation(pose.position, pose.rotation);
            if (shedElapsed >= shedMotion.ContactTime) ShedImpact = shedMotion.ContactPoint;
            cannonLanded = shedElapsed >= shedMotion.StopTime;
        }

        /// <summary>
        /// 막 전환을 거치지 않고 마무리로 건너뛰었을 때(찍기 도구가 마무리만 찍을 때): 포를 떨쳐 낸 것으로 보고 보스 왼쪽 땅에 눕혀 둔다.
        /// 규칙의 포도 망가진 것이어야 한다(GruntDuel.BreakCannon). 아니면 다음 틱에 다시 붙는다.
        /// </summary>
        public void DropCannon()
        {
            if (!cannonLooked)
            {
                cannonLooked = true;
                foreach (var t in animator.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") cannonMount = t;
                leftUpperArm = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            }
            if (cannonMount == null) return;
            if (!cannonLoose) DetachCannon();
            ShedImpact = null;
            var p = transform.position - transform.right * 14f - transform.forward * 4f;
            p.y = transform.position.y + cannonHalfLength * 0.35f;
            cannonMount.position = p;
            var along = Vector3.ProjectOnPlane(cannonMount.forward, Vector3.up);
            if (along.sqrMagnitude < 1e-4f) along = transform.right;
            cannonMount.rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
            cannonLanded = true;
        }

        /// <summary>새 판: 떨어져 나간 포를 왼팔에 다시 붙인다.</summary>
        void ReattachCannon()
        {
            if (!cannonLoose || cannonMount == null || cannonHome == null) return;
            cannonMount.SetParent(cannonHome, false);
            cannonMount.localPosition = cannonLocalPos; cannonMount.localRotation = cannonLocalRot;
            cannonMount.localScale = cannonLocalScale;
            ShedImpact = null;
            hasShedPoint = false;
            cannonLoose = cannonLanded = false;
        }

        [Header("막 전환 (물러나기·달려오기는 발 동작, 내리찍기는 큰 내려베기가 한다)")]
        [Tooltip("포효. 물러난 뒤 제자리에서.")] public AnimationClip roar;
        [Tooltip("힘겨루기: 대검을 방패에 대고 민다. 끝에 로봇의 검이 부러진다.")] public AnimationClip clash;
        [Min(0f), Tooltip("포효 동작을 어디서부터 트는가(초). 앞의 서 있는 부분을 건너뛴다.")] public float roarFrom = 0.4f;
        [Min(0.05f)] public float roarSpeed = 1f, clashSpeed = 0.6f;
        [Min(0.01f), Tooltip("포효와 힘겨루기로 넘어가는 시간(초).")] public float blendBreaker = 0.35f;
        float roarTime, clashTime;
        bool afterClash;
        float breakTime, breakRamp;
        [Range(0f, 1f), Tooltip("막 전환의 두 손 내리찍기가 로봇의 검에 걸리지 않았을 때 멈추는 지점(큰 내려베기 안). " +
                                "내려오는 대검이 로봇의 검을 지나는 순간이 있으면 그 순간에 걸려 멈춘다. 멈춘 자리에서 맞대고 누르다가 그대로 이어 끝까지 내리친다.")]
        public float bindAt = 0.5f;
        [Min(0f), Tooltip("맞댄 채 힘으로 눌러 대검이 조금씩 내려가는 빠르기(동작 길이의 비율/초)와 그 한도. 큰 내려베기는 이 지점에서 대검이 빨리 돌아 0.01만 내려도 상체를 13도 젖혀야 닿아 있어서(2026-12-06 기록) 0으로 둔다.")] public float bindCreepSpeed = 0f, bindCreep = 0f;
        [Min(0.05f)] public float breakSpeed = 0.8f;
        [Min(0.01f), Tooltip("맞댄 자세에서 끝까지 내리치기 시작할 때 제 빠르기에 이르는 시간(초). 멈춰 있던 대검이 무게로 밀려 내려가기 시작한다.")] public float breakRampSeconds = 0.35f;
        [Min(0f), Tooltip("끝까지 내리친 대검의 칼끝이 땅에 박히는 깊이(m).")] public float breakGroundDepth = 1.5f;
        [Range(0f, 60f), Tooltip("끝까지 내리칠 때 칼끝을 땅에 박으려고 상체를 앞으로 숙이는 한도(도).")] public float breakDownLimit = 35f;
        [Range(0f, 60f), Tooltip("끝까지 내리칠 때 상체를 뒤로 젖히는 한도(도). 크면 몸을 피하려고 대검을 도로 치켜들었다가 내리쳐(2026-12-06 기록, 26도) 다시 베는 것처럼 보인다. 옆으로 틀어 피한다.")] public float breakUpLimit = 6f;
        // 걸림: 내려찍는 동안 보여 준 동작 지점(비율)과 두 날 사이의 방향. 방향이 뒤집히면(날이 날을 지나면) 그 사이에서 걸린 것이다.
        float bindHeld = -1f, bindShown, bindPrevShown, bindLast;
        bool bindWatch, bindCaught, bindPrevValid;
        Vector3 bindPrevHilt, bindPrevTip;
        // 두 날이 한 프레임 사이에서 만났으면 그 프레임부터 양손과 몸통도 닿은 자세에 멈춘다.
        static readonly HumanBodyBones[] bindBones = {
            HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand
        };
        readonly Quaternion[] bindRotations = new Quaternion[bindBones.Length];
        void BindPose(float fraction)
        {
            if (!animator.isHuman) return;
            for (int i = 0; i < bindBones.Length; ++i)
            {
                var bone = animator.GetBoneTransform(bindBones[i]);
                if (bone == null) continue;
                if (fraction < 1f) bone.localRotation = Quaternion.Slerp(bindRotations[i], bone.localRotation, fraction);
                else bindRotations[i] = bone.localRotation;
            }
        }
        Vector3 passPrevHilt, passPrevTip; bool passPrevValid;
        [Min(0.01f), Tooltip("맞댄 자세에서 끝까지 내리치는 데로 넘어가는 시간(초). 짧으면 몸이 뚝 떨어진다. 무게로 눌러 내리는 것이 보이게 길게.")] public float blendBreak = 0.45f;
        float clashRiseLeft;
        BreakerStage lastBreaker;

        [Header("칼끼리 맞대기 (힘겨루기 동안 대검을 로봇의 검에 대고, 끝까지 내리칠 때는 로봇의 몸 옆으로 지나가게 상체를 튼다)")]
        [Tooltip("로봇 오른손의 검. 화면이 넣어 준다. 없거나 부러졌으면 로봇의 몸 앞에 댄다.")] public Renderer playerBlade;
        [Tooltip("로봇의 검을 쥔 손. 검의 어느 끝이 손잡이인지 가린다.")] public Transform playerBladeHand;
        [Range(0f, 60f), Tooltip("대검을 맞추려고 상체(허리와 가슴)를 옆으로 트는 한도(도).")] public float meetYawLimit = 35f;
        [Range(0f, 60f), Tooltip("대검을 맞추려고 상체를 뒤로 젖히는(칼끝을 드는) 한도와 앞으로 숙이는 한도(도).")] public float meetUpLimit = 30f, meetDownLimit = 20f;
        [Min(0f), Tooltip("두 날의 가운데 줄이 이만큼 가까우면 닿은 것으로 본다(m). 두 날 두께의 반을 합친 것.")] public float meetGap = 1.2f;
        [Range(0.3f, 1f), Tooltip("대검의 어디(손 0, 칼끝 1)로 로봇의 검에 대는가. 칼끝으로 대면 네모난 칼끝이 로봇의 손과 얼굴을 찌르는 것처럼 보여서(2026-12-06) 칼끝 조금 안쪽으로 대 두 날이 X자로 엇갈리게 한다.")] public float meetAlong = 0.8f;
        [Tooltip("로봇 몸의 높이마다의 단면(x = 아래 높이, y = 위 높이, z = 옆 반지름, w = 앞뒤 반지름, m). 옆으로 넓고 앞뒤로 얇은 타원 기둥이다. 대검이 이 안으로 들어가지 않게 한다. " +
                 "2026-12-06 부품 경계로 잰 값(다리, 허리, 가슴과 위팔, 어깨 갑옷, 머리)에서 조금 줄였다. 앞뒤는 앞으로 뻗은 팔을 빼고 몸통만.")]
        public Vector4[] playerBody = { new Vector4(0f, 12f, 6f, 4.5f), new Vector4(12f, 20f, 6.5f, 4f), new Vector4(20f, 25f, 9f, 5f), new Vector4(25f, 35f, 11f, 5f), new Vector4(35f, 40f, 5f, 4.5f) };
        [Min(0f), Tooltip("검이 없을 때 대검을 대는 로봇 가슴 높이(m).")] public float playerChest = 20f;
        [Min(1f), Tooltip("상체를 트는 빠르기(도/초).")] public float meetTurnSpeed = 120f;
        /// <summary>보스의 대검과 로봇의 검이 닿아 있다(가운데 줄 사이가 meetGap 안). 불꽃, 쇳소리, 진동, 버티기 판정이 쓸 수 있다.</summary>
        public bool BladesTouching { get; private set; }
        /// <summary>두 날이 가장 가까운 자리(닿았으면 닿은 자리).</summary>
        public Vector3 BladeContact { get; private set; }
        /// <summary>보스의 대검이 로봇의 몸(playerBody의 기둥들)에 들어가 있는 깊이(m). 0이면 안 뚫음.</summary>
        public float BladeIntoBody { get; private set; }
        Transform spineBone, chestBone;
        bool meetOn, passOn, meetBonesLooked;
        float meetNow, passNow, meetYaw, meetPitch, passYaw, passPitch;
        Vector3 playerAt;

        /// <summary>화면이 로봇의 검과 그 검을 쥔 손을 알려 준다.</summary>
        public void SetPlayerBlade(Renderer blade, Transform bladeHand) { playerBlade = blade; playerBladeHand = bladeHand; }

        // ── 판정 상자(2026-12-06): 보스와 로봇의 실제 모양대로 닿았는지 잰다 ──
        HitBody bossHits, robotHits;
        HitBody.Part bossBlade, robotBlade, cannonPart;
        // 대검의 날과 자루(자루 치기도 닿는다), 발차기에 닿는 종아리와 발.
        readonly List<HitBody.Part> bossBladeParts = new List<HitBody.Part>(), legParts = new List<HitBody.Part>();
        Vector3[] legPrevPos = new Vector3[0]; Quaternion[] legPrevRot = new Quaternion[0];
        bool legPrevValid;
        SkirmishMechArms hitArms;
        bool bossHitsLooked, bladePrevValid, robotBladePrevValid;
        Vector3 bladePrevPos, robotBladePrevPos; Quaternion bladePrevRot, robotBladePrevRot;
        string lastTouched, lastStruck;
        BossTouch touchPending;
        /// <summary>보스와 로봇의 판정 상자가 다 있다. 이때만 규칙이 닿음으로 맞음과 막힘을 정한다.</summary>
        public bool HitsReady => bossBlade != null && robotHits != null && hitArms != null;
        /// <summary>이번 틱에 보스의 종아리나 발이 로봇에 닿았나(발차기).</summary>
        public bool LegHit { get; private set; }
        public HitQuery.Contact LegHitContact { get; private set; }
        /// <summary>앞에서 가져간 뒤로 보스의 대검과 발이 로봇의 무엇에 처음 닿았나. 가져가면 비운다(규칙이 1초에 50번 가져간다).</summary>
        public BossTouch TakeTouch() { var t = touchPending; touchPending = default; return t; }
        static TouchKind Touched(HitBody.Kind kind) => kind == HitBody.Kind.Shield ? TouchKind.Shield : kind == HitBody.Kind.Blade ? TouchKind.Sword : TouchKind.Body;

        /// <summary>
        /// 닿은 부위를 판정 종류로. 방패를 펴 들고 있으면 방패를 든 팔(아래팔과 손)에 닿은 것도 방패로 막은 것이다(2026-12-09):
        /// 판정을 모델의 겉모양으로 하자, 비스듬히 들어오는 칼이 방패 판보다 방패를 든 팔에 먼저 닿는 일이 많았다(상자로 잴 때는 방패 상자가 팔을 덮었다).
        /// </summary>
        TouchKind TouchedPart(HitBody.Part part)
        {
            if (part == null) return TouchKind.None;
            if (part.kind == HitBody.Kind.Body && guardArm.Contains(part) && hitArms != null && hitArms.ShieldUp) return TouchKind.Shield;
#if UNITY_EDITOR
            if (ForceGuard && part.kind == HitBody.Kind.Body && hitArms != null && hitArms.ShieldUp) return TouchKind.Shield;
#endif
            return Touched(part.kind);
        }
        readonly HashSet<HitBody.Part> guardArm = new HashSet<HitBody.Part>();
        /// <summary>보스의 판정 상자(몸, 포, 대검). 아직 안 만들었으면 null.</summary>
        public HitBody BossHits => bossHits;
        /// <summary>로봇의 판정 상자(몸, 검, 방패).</summary>
        public HitBody RobotHits => robotHits;
        /// <summary>이번 틱에 보스의 대검이 로봇에 닿았나, 닿았으면 어디에 처음 닿았나. 로봇의 검은 빼고 잰다(방패와 몸).</summary>
        public bool BladeHit { get; private set; }
        /// <summary>이번 틱에 보스의 대검이나 발이 로봇의 검에 새로 닿았나(검으로는 막지 못한다. 보스가 밀고 들어온다).</summary>
        public bool SwordPushed { get; private set; }
        public HitQuery.Contact SwordPushedContact { get; private set; }
        static bool IsSword(HitBody.Part part) => part.kind == HitBody.Kind.Blade;
        static bool NotSword(HitBody.Part part) => part.kind != HitBody.Kind.Blade;
        /// <summary>막는 데 쓰는 부분: 펴 든 방패와, 방패를 펴 들고 있을 때 그 팔(아래팔과 손).</summary>
        bool IsGuard(HitBody.Part part) => part.kind == HitBody.Kind.Shield || part.kind == HitBody.Kind.Body && guardArm.Contains(part) && hitArms != null && hitArms.ShieldUp;
        public HitQuery.Contact BladeHitContact { get; private set; }
        /// <summary>이번 틱에 로봇의 검이 보스에 닿았나, 닿았으면 어디에 처음 닿았나.</summary>
        public bool RobotBladeHit { get; private set; }
        public HitQuery.Contact RobotBladeHitContact { get; private set; }

        /// <summary>화면이 로봇(팔 컴포넌트가 붙은 모델 뿌리)을 알려 준다. 처음 한 번 로봇의 판정 상자를 만든다.</summary>
        bool shieldShaped;

        public void SetPlayer(SkirmishMechArms arms)
        {
            if (arms == null) return;
            SetPlayerBlade(arms.Sword, arms.SwordHand);
            if (hitArms == arms) return;
            hitArms = arms;
            shieldShaped = false;
            robotHits = HitBody.On(arms.gameObject);
            var skip = new List<Transform>();
            var shields = new List<Renderer>();
            if (arms.Sword != null)
            {
                var holder = arms.Sword.transform;
                while (holder.parent != null && holder.parent != arms.SwordHand) holder = holder.parent;
                skip.Add(holder);
            }
            foreach (var r in arms.GetComponentsInChildren<Renderer>(false))
                if (r.enabled && r.name.Contains("Shield")) { skip.Add(r.transform); shields.Add(r); }
            int body = robotHits.BuildBody(arms.GetComponentInChildren<Animator>(), skip, null);
            robotBlade = robotHits.AddBlade(arms.Sword, "로봇 검", arms.SwordHand);
            foreach (var r in shields) robotHits.AddBounds(r, "방패 " + r.name, HitBody.Kind.Shield);
            // 방패를 든 팔: 방패(피부 렌더러면 그 뼈)가 달린 쪽의 아래팔과 손. 못 찾으면 왼팔.
            string side = null;
            foreach (var r in shields)
            {
                var start = r is SkinnedMeshRenderer skin && skin.rootBone != null ? skin.rootBone : r.transform;
                for (var t = start; t != null && side == null; t = t.parent)
                    if (t.name.EndsWith("LeftForeArm") || t.name.EndsWith("LeftHand")) side = "Left";
                    else if (t.name.EndsWith("RightForeArm") || t.name.EndsWith("RightHand")) side = "Right";
            }
            side = side ?? "Left";
            guardArm.Clear();
            foreach (var p in robotHits.Parts)
                if (p.kind == HitBody.Kind.Body && p.bone != null && (p.bone.name.EndsWith(side + "ForeArm") || p.bone.name.EndsWith(side + "Hand"))) guardArm.Add(p);
            Debug.Log($"[HitBody] 로봇: 몸 상자 {body}개, 모두 {robotHits.Parts.Count}개, 겉모양 {robotHits.HullCount}개(지금까지 만드는 데 {HitBody.HullMs:0}ms), 방패 든 팔 {side} {guardArm.Count}개");
        }

        void BuildBossHits()
        {
            bossHitsLooked = true;
            if (animator == null) return;
            bossHits = HitBody.On(gameObject);
            Transform cannonRoot = null;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") cannonRoot = t;
            var skip = new List<Transform>();
            if (sword != null) skip.Add(sword);
            var attach = new List<Transform>();
            if (cannonRoot != null) attach.Add(cannonRoot);
            int body = bossHits.BuildBody(animator, skip, attach);
            if (cannonRoot != null) foreach (var p in bossHits.Parts) if (p.bone == cannonRoot) cannonPart = p;
            if (sword != null) bossBlade = bossHits.AddBlade(sword.GetComponentInChildren<Renderer>(), "대검", hand);
            bossBladeParts.Clear(); legParts.Clear();
            foreach (var p in bossHits.Parts) if (p.kind == HitBody.Kind.Blade) bossBladeParts.Add(p);
            if (animator.isHuman)
                foreach (var bone in new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
                {
                    var t = animator.GetBoneTransform(bone);
                    if (t != null) foreach (var p in bossHits.Parts) if (p.bone == t && p.kind == HitBody.Kind.Body) legParts.Add(p);
                }
            legPrevPos = new Vector3[legParts.Count]; legPrevRot = new Quaternion[legParts.Count];
            Debug.Log($"[HitBody] 보스: 몸 상자 {body}개, 모두 {bossHits.Parts.Count}개, 겉모양 {bossHits.HullCount}개, 대검 {(bossBlade != null ? "있음" : "없음")}, 다리 {legParts.Count}개(겉모양을 만드는 데 모두 {HitBody.HullMs:0}ms)");
        }

        /// <summary>
        /// 보스의 대검(날, 자루)과 다리가 앞 틱에서 이번 틱 사이에 로봇의 어디에 처음 닿았나. 닿은 것은 규칙이 가져갈 때까지 모아 둔다(TakeTouch).
        /// 규칙이 근접 공격의 맞음과 막힘을 이것으로 정한다(GruntDuel.ContactRules).
        /// </summary>
        void TraceHits()
        {
            BladeHit = false; LegHit = false;
            if (!bossHitsLooked) BuildBossHits();
            if (bossBlade == null || robotHits == null || hand == null) return;
            bossHits.Sync(); robotHits.Sync();
            if (hitArms != null) robotHits.SetKind(HitBody.Kind.Shield, hitArms.ShieldUp);
            // 방패의 겉모양은 처음 다 펴졌을 때 그 모양으로 만든다(블렌드 셰이프로 펴서 처음 모양은 접힌 것이다. 그 전에는 상자로 판정한다).
            if (!shieldShaped && hitArms != null && hitArms.ShieldUp && hitArms.ShieldReady)
            {
                foreach (var p in robotHits.Parts) if (p.kind == HitBody.Kind.Shield && HitBody.NeedsShape(p)) robotHits.BakeShape(p);
                shieldShaped = true;
                Debug.Log($"[HitBody] 로봇 방패: 다 펴진 모양으로 겉모양을 만듦(겉모양 모두 {robotHits.HullCount}개, 만드는 데 지금까지 {HitBody.HullMs:0}ms)");
            }
            // 떨쳐 낸 포는 땅에 굴러도 보스의 몸이 아니다.
            bossHits.SetActive(cannonPart, !cannonLoose);
            Physics.SyncTransforms();
            // 판정은 로봇의 방패와 몸으로만 한다. 로봇의 검에 닿은 것은 따로 적는다(검으로는 막지 못하고 보스가 밀고 들어온다, 2026-12-09).
            SwordPushed = false;
            if (bladePrevValid)
                foreach (var part in bossBladeParts)
                {
                    if (!part.box.enabled) continue;
                    if (HitQuery.First(part, bladePrevPos, bladePrevRot, robotHits, out var contact, NotSword) && (!BladeHit || contact.at < BladeHitContact.at))
                    {
                        BladeHit = true;
                        BladeHitContact = contact;
                    }
                    if (HitQuery.First(part, bladePrevPos, bladePrevRot, robotHits, out var pushed, IsSword) && (!SwordPushed || pushed.at < SwordPushedContact.at))
                    {
                        SwordPushed = true;
                        SwordPushedContact = pushed;
                    }
                }
            // 내려치기 전부터 방패(펴 든 방패, 방패를 든 팔)에 걸쳐 있던 대검: 새로 닿은 것이 아니라 First가 보지 않는다. 내려치는 동안 걸쳐 있으면 방패로 받은 것이다(2026-12-09).
            if (!BladeHit && lastStep == GruntStep.Strike)
                foreach (var part in bossBladeParts)
                    if (part.box.enabled && HitQuery.Resting(part, robotHits, IsGuard, out var resting)) { BladeHit = true; BladeHitContact = resting; break; }
            // 내려치는 동안 대검 끝이 몸에 대해 움직인 쪽(보스 기준. 미끄러져 들어오는 몸의 이동은 뺀다). 닿은 뒤에는 온 길로 튕기므로 닿은 틱까지만 적는다.
            if (animator != null)
            {
                var tipHere = animator.transform.InverseTransformPoint(hand.position + hand.TransformDirection(bladeAxis).normalized * swordLength);
                if (sweepPrevValid && lastStep == GruntStep.Strike && strikeTouch == TouchKind.None && (tipHere - sweepPrev).sqrMagnitude > 1e-8f) strikeSweep = tipHere - sweepPrev;
                sweepPrev = tipHere; sweepPrevValid = true;
            }
            bladePrevPos = hand.position; bladePrevRot = hand.rotation; bladePrevValid = true;
            for (int i = 0; i < legParts.Count; i++)
            {
                var leg = legParts[i];
                if (legPrevValid && HitQuery.First(leg, legPrevPos[i], legPrevRot[i], robotHits, out var kick, NotSword) && (!LegHit || kick.at < LegHitContact.at))
                {
                    LegHit = true;
                    LegHitContact = kick;
                }
                if (legPrevValid && HitQuery.First(leg, legPrevPos[i], legPrevRot[i], robotHits, out var kickPushed, IsSword) && (!SwordPushed || kickPushed.at < SwordPushedContact.at))
                {
                    SwordPushed = true;
                    SwordPushedContact = kickPushed;
                }
                legPrevPos[i] = leg.anchor.position; legPrevRot[i] = leg.anchor.rotation;
            }
            legPrevValid = legParts.Count > 0;
            if (BladeHit && touchPending.blade == TouchKind.None) { touchPending.blade = TouchedPart(BladeHitContact.part); touchPending.bladePart = BladeHitContact.part.name; touchPending.bladePoint = BladeHitContact.point; }
            if (LegHit && touchPending.leg == TouchKind.None) { touchPending.leg = TouchedPart(LegHitContact.part); touchPending.legPart = LegHitContact.part.name; touchPending.legPoint = LegHitContact.point; }
            if (SwordPushed && !touchPending.sword) { touchPending.sword = true; touchPending.swordPoint = SwordPushedContact.point; }
            // 내려치는 동안 처음 닿은 자리를 동작 시간으로 적어 둔다(앞 프레임과 이번 프레임 사이 어디서 닿았는지까지). 판정이 나면 거기서 튕긴다.
            if (lastStep == GruntStep.Strike && strikeJudged && strikeTouch == TouchKind.None && strikeShown >= 0f)
            {
                bool kick = strikeAttack == GruntAttack.Kick;
                if (kick ? LegHit : BladeHit)
                {
                    var c = kick ? LegHitContact : BladeHitContact;
                    strikeTouch = TouchedPart(c.part);
                    strikeTouchAt = Mathf.Lerp(strikePrevShown, strikeShown, c.at);
                }
            }
            RobotBladeHit = false;
            if (robotBlade != null && robotBlade.box.enabled && robotBlade.anchor != null)
            {
                if (robotBladePrevValid && HitQuery.First(robotBlade, robotBladePrevPos, robotBladePrevRot, bossHits, out var struck))
                {
                    RobotBladeHit = true;
                    RobotBladeHitContact = struck;
                }
                robotBladePrevPos = robotBlade.anchor.position; robotBladePrevRot = robotBlade.anchor.rotation; robotBladePrevValid = true;
            }
            else robotBladePrevValid = false;
#if UNITY_EDITOR
            string touched = BladeHit ? BladeHitContact.part.name : null;
            if (HitLog != null && touched != lastTouched)
                HitLog.Add(BladeHit
                    ? $"{loopTime:0.00}	대검 → {touched} ({BladeHitContact.part.kind})	깊이 {BladeHitContact.depth:0.0}m	자리 {BladeHitContact.point - playerAt:F1}	틱 사이 {BladeHitContact.at:0.00}"
                    : $"{loopTime:0.00}	떨어짐");
            lastTouched = touched;
            string struckName = RobotBladeHit ? RobotBladeHitContact.part.name : null;
            if (HitLog != null && struckName != lastStruck)
                HitLog.Add(RobotBladeHit
                    ? $"{loopTime:0.00}	로봇 검 → {struckName} ({RobotBladeHitContact.part.kind})	깊이 {RobotBladeHitContact.depth:0.0}m	자리 {RobotBladeHitContact.point - playerAt:F1}"
                    : $"{loopTime:0.00}	로봇 검 떨어짐");
            lastStruck = struckName;
#endif
        }
#if UNITY_EDITOR
        /// <summary>찍는 도구가 켜면 보스의 대검이 로봇의 무엇에 닿고 떨어지는지 적는다.</summary>
        public static List<string> HitLog;
        /// <summary>찍는 도구가 켜면 방패를 들고 있을 때 몸에 닿은 것도 방패로 막은 것으로 친다(막혔을 때의 보스 동작을 보려고. 자동 조작의 방패 자세로는 위·오른쪽 공격이 방패에 닿지 않는다).</summary>
        public static bool ForceGuard;
        /// <summary>찍는 도구가 정하면 쳐내졌을 때 이름에 이것이 든 튕겨나는 동작을 쓴다(방향과 상관없이 그 동작을 보려고).</summary>
        public static string ForceParry;
#endif

        void BossBlade(out Vector3 hilt, out Vector3 tip)
        {
            hilt = hand.position;
            tip = hilt + hand.TransformDirection(bladeAxis).normalized * swordLength;
        }

        /// <summary>확인용(찍는 도구가 궤적을 적는다): 지금 대검의 손잡이와 끝(월드), 포가 달린 자리.</summary>
        public bool BladeNow(out Vector3 hilt, out Vector3 tip)
        {
            hilt = tip = Vector3.zero;
            if (hand == null) return false;
            BossBlade(out hilt, out tip);
            return true;
        }
        public Transform CannonMount => cannonMount;

        /// <summary>로봇의 검(손잡이 → 끝). 검 모델의 가장 긴 축을 날로 본다.</summary>
        bool PlayerBladeLine(out Vector3 hilt, out Vector3 tip)
        {
            hilt = tip = Vector3.zero;
            if (playerBlade == null || !playerBlade.enabled || !playerBlade.gameObject.activeInHierarchy) return false;
            var tr = playerBlade.transform;
            var lb = playerBlade.localBounds;
            var e = lb.extents;
            var axis = e.x >= e.y && e.x >= e.z ? new Vector3(e.x, 0f, 0f) : e.y >= e.z ? new Vector3(0f, e.y, 0f) : new Vector3(0f, 0f, e.z);
            var p0 = tr.TransformPoint(lb.center - axis);
            var p1 = tr.TransformPoint(lb.center + axis);
            bool flip = playerBladeHand != null && (p1 - playerBladeHand.position).sqrMagnitude < (p0 - playerBladeHand.position).sqrMagnitude;
            hilt = flip ? p1 : p0; tip = flip ? p0 : p1;
            return true;
        }

        /// <summary>점 p가 선분 a→b의 어디쯤인가(0 = a, 1 = b).</summary>
        static float Along(Vector3 a, Vector3 b, Vector3 p)
        {
            var d = b - a;
            return d.sqrMagnitude > 1e-6f ? Vector3.Dot(p - a, d) / d.sqrMagnitude : 0f;
        }

        /// <summary>두 선분 사이의 가장 가까운 두 점.</summary>
        static void Closest(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out Vector3 onA, out Vector3 onB)
        {
            var d1 = a1 - a0; var d2 = b1 - b0; var r = a0 - b0;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-6f && e <= 1e-6f) { onA = a0; onB = b0; return; }
            if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                    s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            onA = a0 + d1 * s; onB = b0 + d2 * t;
        }

        Vector3 bodyToward = Vector3.forward, bodySide = Vector3.right;

        /// <summary>대검이 로봇의 몸 기둥들에 들어간 깊이(m, 옆 반지름 기준). 가장 깊은 것.</summary>
        float IntoBody(Vector3 hilt, Vector3 tip)
        {
            float deepest = 0f;
            if (playerBody == null) return 0f;
            var h = hilt - playerAt; var t = tip - playerAt;
            float hx = Vector3.Dot(h, bodySide), hz = Vector3.Dot(h, bodyToward), tx = Vector3.Dot(t, bodySide), tz = Vector3.Dot(t, bodyToward);
            foreach (var band in playerBody)
            {
                // 앞뒤를 옆 반지름만큼 늘려 타원을 원으로 펴고 잰다.
                float stretch = band.w > 0.01f ? band.z / band.w : 1f;
                Closest(new Vector3(hx, h.y, hz * stretch), new Vector3(tx, t.y, tz * stretch), new Vector3(0f, band.x, 0f), new Vector3(0f, band.y, 0f), out var onBlade, out var onBody);
                deepest = Mathf.Max(deepest, band.z - (onBlade - onBody).magnitude);
            }
            return deepest;
        }

        /// <summary>그 높이에서 로봇 몸의 앞뒤 반지름.</summary>
        float BodyFront(float height)
        {
            if (playerBody != null) foreach (var band in playerBody) if (height >= band.x && height < band.y) return band.w;
            return 5f;
        }

        /// <summary>상체를 (옆으로 yaw, 뒤로 젖힘 pitch)만큼 틀면 대검이 어디로 가는지. 허리가 4할, 가슴이 6할을 돈다.</summary>
        void TurnedBlade(float yaw, float pitch, Vector3 hilt, Vector3 tip, out Vector3 h2, out Vector3 t2)
        {
            var full = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, transform.right);
            var rs = Quaternion.Slerp(Quaternion.identity, full, spineBone != null ? 0.4f : 0f);
            var rc = Quaternion.Slerp(Quaternion.identity, full, spineBone != null ? 0.6f : 1f);
            var sp = spineBone != null ? spineBone.position : chestBone.position;
            var c1 = sp + rs * (chestBone.position - sp);
            var h1 = sp + rs * (hilt - sp); var t1 = sp + rs * (tip - sp);
            h2 = c1 + rc * (h1 - c1); t2 = c1 + rc * (t1 - c1);
        }

        void TurnBody(float yaw, float pitch)
        {
            if (Mathf.Abs(yaw) < 0.01f && Mathf.Abs(pitch) < 0.01f) return;
            var full = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, transform.right);
            if (spineBone != null) spineBone.rotation = Quaternion.Slerp(Quaternion.identity, full, 0.4f) * spineBone.rotation;
            chestBone.rotation = Quaternion.Slerp(Quaternion.identity, full, spineBone != null ? 0.6f : 1f) * chestBone.rotation;
        }

        // 진입은 옆으로 길게 내미는 가로 베기보다 살짝 위에서 내려온다.
        // 막기와 쳐내기 때 손목이 방패 밑으로 지나지 않도록 원래 동작에 각도를 더하고 거두며 푼다.
        void ArcEntry()
        {
            if (strikeAttack != GruntAttack.Slide || !slide.Has || slide.clip != swing.clip || hand == null) return;
            int slot = SlotOf(slide.clip);
            if (slot < 0 || eased[slot] <= 0f) return;
            float u = times[slot] / Mathf.Max(0.01f, slide.clip.length);
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.52f, u))
                         * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.64f, 0.56f, u));
            var axis = Vector3.Cross(hand.TransformDirection(bladeAxis), Vector3.up);
            if (axis.sqrMagnitude > 0.01f)
                hand.rotation = Quaternion.AngleAxis(25f * amount * eased[slot], axis) * hand.rotation;
        }

        /// <summary>
        /// 칼끼리 맞대기. 동작이 뼈를 다 옮긴 뒤(LateUpdate) 부른다. 팔은 그대로 두고 상체(허리, 가슴)만 한도 안에서 튼다.
        /// 힘겨루기: 대검이 로봇의 검 바깥쪽에 닿고, 맞댄 자리를 넘어간 칼끝이 로봇의 몸을 뚫지 않는 각도를 매번 고른다.
        /// 끝까지 내리치기: 대검이 로봇의 몸 옆으로 지나가 땅에 박히게 옆으로만 튼다.
        /// </summary>
        void MeetBlade(float dt)
        {
            BladesTouching = false; BladeIntoBody = 0f;
            if (!DrivesArms || hand == null || swordLength <= 0f || animator == null) return;
            if (!meetBonesLooked)
            {
                meetBonesLooked = true;
                if (animator.isHuman)
                {
                    spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
                    chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                    if (chestBone == null) chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
                }
            }
            float k = dt > 0f ? dt : 1f;
            bodyToward = Vector3.ProjectOnPlane(transform.position - playerAt, Vector3.up);
            bodyToward = bodyToward.sqrMagnitude > 1e-4f ? bodyToward.normalized : -transform.forward;
            bodySide = Vector3.Cross(Vector3.up, bodyToward);
            // 힘겨루기에서 끝까지 내리치기로: 상체를 튼 각도를 그대로 넘겨받아 한 번에 바꾼다. 천천히 섞으면 옆으로 트는 것이 늦어 대검이 로봇의 가슴을 지나갔다(2026-12-06 기록, 10m).
            if (passOn && !meetOn && passNow <= 0.001f && meetNow > 0.001f) { passYaw = meetYaw * meetNow; passPitch = meetPitch * meetNow; passNow = 1f; meetNow = 0f; }
            meetNow = Mathf.MoveTowards(meetNow, meetOn ? 1f : 0f, k / 0.35f);
            passNow = Mathf.MoveTowards(passNow, passOn ? 1f : 0f, k / (passOn ? 0.3f : blendRise));
            bool haveBlade = PlayerBladeLine(out var pa, out var pb);
            float turn = dt > 0f ? meetTurnSpeed * dt : 360f;
            if (chestBone != null && (meetNow > 0.001f || passNow > 0.001f))
            {
                BossBlade(out var h, out var t);
                var towardBoss = bodyToward;
                var outer = Vector3.Lerp(pa, pb, 0.35f);
                // 로봇의 검이 몸 앞에 있으면 그 검에 댄다. 아니면 몸 앞(가슴)에 댄다.
                bool onBlade = haveBlade && Vector3.Dot(Vector3.Lerp(outer, pb, 0.5f) - playerAt, towardBoss) > BodyFront(playerChest) * 0.5f;
                var chestFront = playerAt + Vector3.up * playerChest + towardBoss * (BodyFront(playerChest) + meetGap);
                var pressSide = (towardBoss + Vector3.up).normalized;
                if (meetOn)
                {
                    float bestYaw = meetYaw, bestPitch = meetPitch, best = float.MaxValue;
                    for (float yaw = -meetYawLimit; yaw <= meetYawLimit + 0.01f; yaw += 3f)
                        for (float pitch = -meetDownLimit; pitch <= meetUpLimit + 0.01f; pitch += 3f)
                        {
                            TurnedBlade(yaw, pitch, h, t, out var h2, out var t2);
                            float cost = 10f * IntoBody(h2, t2);
                            if (onBlade)
                            {
                                Closest(h2, t2, outer, pb, out var onBoss, out var onPlayer);
                                var gap = onBoss - onPlayer;
                                cost += 2f * Mathf.Abs(gap.magnitude - meetGap * 0.6f);
                                cost += 12f * Mathf.Abs(Along(h2, t2, onBoss) - meetAlong);
                                // 대검은 로봇의 검 앞·위에서 누른다(검을 뚫고 반대쪽으로 넘어가지 않는다).
                                cost += 3f * Mathf.Max(0f, -Vector3.Dot(gap, pressSide));
                            }
                            else
                            {
                                Closest(h2, t2, chestFront, chestFront, out var onBoss, out _);
                                cost += 2f * (onBoss - chestFront).magnitude;
                            }
                            // 덜 틀수록, 지금 각도에서 덜 바꿀수록 좋다(좌우로 뒤집히며 몸을 지나가지 않게).
                            cost += 0.03f * (Mathf.Abs(yaw) + Mathf.Abs(pitch)) + 0.08f * (Mathf.Abs(yaw - meetYaw) + Mathf.Abs(pitch - meetPitch));
                            if (cost < best) { best = cost; bestYaw = yaw; bestPitch = pitch; }
                        }
                    meetYaw = Mathf.MoveTowards(meetYaw, bestYaw, turn);
                    meetPitch = Mathf.MoveTowards(meetPitch, bestPitch, turn);
                }
                if (passOn)
                {
                    // 칼끝이 낮게 내려오면(동작대로면 무릎 높이에서 수평으로 멈춘다) 상체를 숙여 칼끝을 로봇 옆 땅에 박는다.
                    float groundY = playerAt.y - breakGroundDepth;
                    float plant = Mathf.Clamp01((12f - (t.y - playerAt.y)) / 8f);
                    // 대검이 가는 쪽을 몇 틱 앞까지 본다(동작대로 내려오는 빠르기로). 지금 자리만 보면 몸 앞에서 늦게 튼다.
                    var hAhead = passPrevValid ? h + (h - passPrevHilt) * 4f : h;
                    var tAhead = passPrevValid ? t + (t - passPrevTip) * 4f : t;
                    passPrevHilt = h; passPrevTip = t; passPrevValid = true;
                    float bestYaw = passYaw, bestPitch = passPitch, best = float.MaxValue;
                    for (float yaw = -meetYawLimit; yaw <= meetYawLimit + 0.01f; yaw += 2f)
                        for (float pitch = -breakDownLimit; pitch <= breakUpLimit + 0.01f; pitch += 3f)
                        {
                            TurnedBlade(yaw, pitch, h, t, out var h2, out var t2);
                            TurnedBlade(yaw, pitch, hAhead, tAhead, out var h3, out var t3);
                            float cost = 10f * Mathf.Max(IntoBody(h2, t2), IntoBody(h3, t3)) + plant * 0.6f * Mathf.Abs(t2.y - groundY)
                                         + 0.03f * (Mathf.Abs(yaw) + Mathf.Abs(pitch)) + 0.05f * (Mathf.Abs(yaw - passYaw) + Mathf.Abs(pitch - passPitch));
                            if (cost < best) { best = cost; bestYaw = yaw; bestPitch = pitch; }
                        }
                    passYaw = Mathf.MoveTowards(passYaw, bestYaw, turn * 1.5f);
                    passPitch = Mathf.MoveTowards(passPitch, bestPitch, turn * 1.5f);
                }
                TurnBody(meetYaw * meetNow + passYaw * passNow, meetPitch * meetNow + passPitch * passNow);
            }
            if (meetNow <= 0.001f) { meetYaw = 0f; meetPitch = 0f; }
            if (passNow <= 0.001f) { passYaw = 0f; passPitch = 0f; }
            if (!passOn) passPrevValid = false;
            BossBlade(out var hilt, out var tip);
            // 걸림: 내려찍는 동안 대검이 로봇의 검(코등이 위의 날)을 지났으면 지난 순간의 동작 지점을 적어 두고, 그 틱부터 그 지점에서 멈춘다.
            // 한 틱에 반 바퀴 가까이 도는 빠른 내리찍기라 틱마다 "닿았나"만 보면 건너뛴다. 앞 틱의 대검에서 이번 틱의 대검까지를 12등분해(손은 곧게, 날의 방향은 돌려)
            // 두 날 사이의 방향이 뒤집히는(날이 날을 지나는) 곳을 찾는다.
            if (bindWatch && haveBlade && !bindCaught)
            {
                if (bindPrevValid)
                {
                    var d0 = bindPrevTip - bindPrevHilt; var d1 = tip - hilt;
                    float len = d1.magnitude;
                    var lastGap = Vector3.zero; bool lastIn = false;
                    for (int i = 0; i <= 12; i++)
                    {
                        float u = i / 12f;
                        var hu = Vector3.Lerp(bindPrevHilt, hilt, u);
                        var tu = hu + Vector3.Slerp(d0, d1, u).normalized * len;
                        Closest(hu, tu, pa, pb, out var ob, out var op);
                        var g = ob - op;
                        float onBossAt = Along(hu, tu, ob), onPlayerAt = Along(pa, pb, op);
                        bool inside = onBossAt > 0.02f && onBossAt < 0.98f && onPlayerAt > 0.25f && onPlayerAt < 0.98f;
                        if (i > 0 && inside && lastIn && Vector3.Dot(g, lastGap) < 0f)
                        {
                            float a = lastGap.magnitude, b = g.magnitude;
                            float crossed = (i - 1 + (a + b > 1e-4f ? a / (a + b) : 1f)) / 12f;
                            bindHeld = Mathf.Lerp(bindPrevShown, bindShown, crossed);
                            bindCaught = true;
                            BindPose(crossed);
                            BossBlade(out hilt, out tip);
                            break;
                        }
                        lastGap = g; lastIn = inside;
                    }
                }
                if (!bindCaught) BindPose(1f);
                bindPrevHilt = hilt; bindPrevTip = tip; bindPrevShown = bindShown; bindPrevValid = true;
            }
            BladeIntoBody = IntoBody(hilt, tip);
            if (haveBlade)
            {
                Closest(hilt, tip, pa, pb, out var onBoss, out var onPlayer);
                BladeContact = (onBoss + onPlayer) * 0.5f;
                BladesTouching = (onBoss - onPlayer).magnitude <= meetGap;
            }
#if UNITY_EDITOR
            if (MeetLog != null && (meetOn || passOn || bindWatch))
                MeetLog.Add($"{loopTime:0.00}	meet {meetNow:0.00} yaw {meetYaw:0} pitch {meetPitch:0}	pass {passNow:0.00} yaw {passYaw:0} pitch {passPitch:0}	걸림 {(bindCaught ? bindHeld.ToString("0.000") : "-")} 지점 {bindLast:0.000}	닿음 {BladesTouching}	몸에 {BladeIntoBody:0.0}m	검 {haveBlade}	보스 손 {hilt - playerAt:F1} 끝 {tip - playerAt:F1}	로봇 검 {pa - playerAt:F1}→{pb - playerAt:F1}");
#endif
        }
#if UNITY_EDITOR
        /// <summary>찍는 도구가 켜면 맞대기의 각도와 닿음을 매 틱 적는다.</summary>
        public static List<string> MeetLog;
#endif

        /// <summary>쳐내졌을 때의 튕겨나는 동작 하나. 대검이 어느 쪽으로 튕겨 나가는지와, 동작의 어디를 쓰는지(동작 길이에 대한 비율).</summary>
        [System.Serializable]
        public class Parry
        {
            public AnimationClip clip;
            [Tooltip("이 동작에서 대검 끝이 튕겨 나가는 쪽(보스 기준 x = 오른쪽, y = 위). 들어오던 대검의 반대쪽에 가장 가까운 것을 고른다.")] public Vector2 toward;
            [Range(0f, 1f), Tooltip("튕기기 직전(동작 속 대검이 막히는 자리). 여기서 시작한다.")] public float from;
            [Range(0f, 1f), Tooltip("다 튕겨 나간 자리. 여기까지는 제 빠르기로 튼다.")] public float open;
            [Range(0f, 1f), Tooltip("벌어진 채 버티다가 되돌아오기 시작하는 자리. open에서 여기까지를 틈이 열린 동안 늘여 튼다.")] public float back;
            [Range(0f, 1f), Tooltip("다 되돌아온 자리. 틈이 끝나는 때에 맞춰 여기에 닿는다. back과 같으면 되돌아오는 부분 없이 다음 동작으로 넘어간다.")] public float end;
            [Tooltip("튕겨 나간 뒤(open) 버티고 되돌아오는 것을 다른 튕겨나는 동작(parries의 번호)으로 잇는다. -1이면 이 동작 안에서 한다. " +
                     "위로 튕기는 동작(MS_parried_up)은 튕긴 뒤가 뒷걸음이라 앞 토막만 써서 틈 내내 한 자세로 굳어 있었다(2026-12-12).")]
            public int then = -1;
        }

        [Header("쳐내짐 (딱 맞춰 막았을 때 대검이 들어오던 쪽의 반대로 튕겨 나간다)")]
        [Tooltip("방향마다의 튕겨나는 동작. 닿는 순간 대검 끝이 움직이던 쪽의 반대에 가장 가까운 것을 쓴다. 비어 있으면 막혔을 때와 같은 반응(stagger)을 크게 튼다.")]
        public Parry[] parries = new Parry[0];
        [SerializeField, Range(0.02f, 0.4f), Tooltip("튕겨나는 동작이 있을 때, 닿은 자리에서 칼이 온 길로 튕기는 시간(초). 큰 튕김은 그 동작이 한다.")] float parryLead = 0.08f;
        [SerializeField, Min(0.01f), Tooltip("튕긴 뒤 튕겨나는 동작으로 넘어가는 시간(초).")] float parryBlend = 0.2f;
        [SerializeField, Min(0.01f), Tooltip("튕겨 나간 동작에서 버티고 되돌아오는 동작(Parry.then)으로 넘어가는 시간(초).")] float parryHandOver = 0.45f;
        [SerializeField, Range(0f, 1f), Tooltip("가장 맞는 튕겨나는 동작과 들어맞는 정도(코사인)가 이만큼 안으로 비슷한 것들은 번갈아 쓴다. " +
            "내려치기를 쳐내면 늘 위로 튕기는 것 하나만 나왔다(2026-12-12). 0이면 늘 가장 맞는 것.")] float parryNear = 0.15f;
        int parryCount;

        /// <summary>줄 파일 속 일격 하나의 토막(동작 길이에 대한 비율). 프레임 표의 "다 든 순간"과 "닿는 순간"에서 온다.</summary>
        [System.Serializable]
        public class ChainBeat
        {
            [Tooltip("이 일격에 게임이 내는 공격. 줄이 갈려(2막) 다른 공격이 오면 이 일격은 낱 동작으로 튼다.")] public GruntAttack attack;
            [Range(0f, 1f), Tooltip("이 일격의 토막이 시작하는 자리(앞 일격을 거두는 움직임이 이 일격을 드는 움직임으로 넘어가는 곳).")] public float start;
            [Range(0f, 1f), Tooltip("다 든 순간.")] public float ready = 0.3f;
            [Range(0f, 1f), Tooltip("닿는 순간.")] public float hit = 0.5f;
            [Range(0f, 1f), Tooltip("토막이 끝나는 자리. 다음 일격의 start와 같다. 마지막 일격은 줄 파일의 끝(서 있기).")] public float end = 1f;
            [Range(0f, 1f), Tooltip("든 채 버티는 구간의 끝(줄 파일 속 '…'의 멈춤, 모아 베기의 버팀). ready 이하면 버티는 동안 한 자세로 멈춰 있다.")] public float holdUntil;
            [Range(0.05f, 1f)] public float holdSpeed = 0.4f;
            [Tooltip("막아야 하는 쪽을 이 동작에 맞춘다(프레임 표의 오는 방향에 '로봇 왼쪽'·'로봇 오른쪽'). 0 = 공격 종류의 규칙대로, 1 = 왼쪽, 2 = 오른쪽.")] public byte side;
        }

        /// <summary>줄 파일 하나(팀원이 낱 동작을 이어 만든 ST_n). 일격 사이에 서 있기로 돌아가지 않는다.</summary>
        [System.Serializable]
        public class Chain
        {
            public BossLine line;
            public AnimationClip clip;
            public ChainBeat[] beats = new ChainBeat[0];
        }

        [Header("줄 파일 (기획 문서 7절의 줄 1~6을 한 동작으로 이은 것. 일격마다 그 토막을 짚어 튼다)")]
        [Tooltip("줄마다 하나. 비어 있거나 지금 일격이 표와 다르면 낱 동작(slam, swing …)을 쓴다.")]
        public Chain[] chains = new Chain[0];
        [SerializeField, Range(0.1f, 1.5f), Tooltip("일격 사이(서 있는 단계)에 줄 파일을 이어 트는 빠르기(1 = 원래 빠르기). 거두는 움직임이 그대로 다음 일격을 드는 움직임이 된다.")]
        float chainFlow = 0.7f;
        [SerializeField, Min(0f), Tooltip("일격 사이 서 있는 시간이 이보다(초) 길게 남으면 다음 일격을 미리 들지 않고 서 있기로 돌아간다(다음 공격이 갈릴 수 있다).")]
        float flowRelaxSeconds = 0.6f;
        [SerializeField, Min(0.01f), Tooltip("막혀 되돌아간 자세에서 다음 일격의 토막 시작으로 섞여 넘어가는 시간(초). 0.3초면 몸통이 틱마다 20~28°씩 돌았다(시험 줄 파일, 12-09).")]
        float chainRejoinBlend = 0.45f;
        // 줄 파일마다 같은 동작을 한 칸 더 건다. 닿아서 온 길로 되돌아간 뒤 다음 일격으로 가려면 방금 친 일격을 다시 지나가야 한다: 그때는 다른 칸으로 넘기며 섞는다.
        int[] chainAlt;
        Move[][] chainMoves;
        AnimationClip flippedClip;
        int flippedSlot = -1;
        // 일격 사이에 이어 틀 줄과 방금 친 일격(0부터). 없으면 -1.
        int flowChain = -1, flowBeat = -1;

        /// <summary>그 줄의 b째 일격(1부터)이 attack이면 줄 파일과 그 일격의 번호(0부터)를 돌려준다. 줄이 아니거나, 줄 파일이 없거나, 갈린 일격이면 false.</summary>
        public static bool PickChainBeat(Chain[] chains, BossLine line, int beat, GruntAttack attack, out int chain, out int index)
        {
            chain = -1; index = -1;
            if (chains == null || line == BossLine.None || beat < 1) return false;
            for (int c = 0; c < chains.Length; c++)
            {
                var ch = chains[c];
                if (ch == null || ch.clip == null || ch.line != line || ch.beats == null || beat > ch.beats.Length) continue;
                var b = ch.beats[beat - 1];
                if (b == null || b.attack != attack) continue;
                chain = c; index = beat - 1;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 일격 사이에 줄 파일을 어디서부터 이어 틀지(비율): 지금 자리가 방금 친 일격의 닿는 지점보다 앞이면(닿아서 온 길로 되돌아갔으면) 다음 토막의 시작으로 건너가야 한다(-1이 아닌 값).
        /// 다음 일격을 다 든 자리를 지났어도 그렇다. 이어 틀 수 있으면 -1.
        /// </summary>
        public static float ChainRejoin(ChainBeat passed, ChainBeat next, float now)
        {
            const float slack = 0.004f;
            if (passed != null && now < passed.hit - slack) return Mathf.Max(next.start, passed.hit);
            if (now > next.ready + slack) return next.start;
            return -1f;
        }

        [Header("틈에 맞기 (튕겨나 있거나 무릎 꿇은 동안 검·주먹이 들어갈 때)")]
        [Tooltip("서서 맞는 동작. 맞을 때마다 차례로 쓴다.")] public AnimationClip[] hitStand = new AnimationClip[0];
        [Tooltip("무릎 꿇은 채 맞는 동작.")] public AnimationClip hitKneel;
        [Min(0.05f), Tooltip("맞는 동작을 트는 빠르기.")] public float hitSpeed = 0.75f;
        [Min(0f), Tooltip("서서 맞는 동작을 새로 트는 간격(초). 이보다 빨리 또 맞으면 하던 것을 이어 간다(2026-12-12: 0.6초마다 처음부터 다시 틀어 골반이 한 틱 0.3~0.4m 튀었다).")]
        public float hitRestart = 0.9f;
        [Min(0.01f), Tooltip("서서 맞는 동작으로 넘어가는 시간(초).")] public float hitBlend = 0.3f;
        [Min(0f), Tooltip("쳐내져 튕겨 나가는 동안(틈이 열리고 이만큼 초)은 맞아도 튕겨 나가는 것을 끊지 않는다(첫 타격에 쳐내진 자세가 0.2초 만에 덮였다).")]
        public float parryKeep = 0.7f;
        [Min(0f), Tooltip("무릎 꿇은 채 맞으면 꿇기 동작의 끝을 이만큼(초) 거꾸로 틀어 몸이 들렸다가 다시 내려앉는다. 다른 꿇은 자세의 동작(GS_impact_4)을 섞었더니 " +
            "다리가 6m 엇갈리고 칼끝이 한 틱 43m 건너뛰었다(2026-12-12). hitKneel이 있으면 그것을 쓴다.")]
        public float kneelFlinch = 0.85f;
        [Min(0.1f)] public float kneelFlinchSeconds = 0.9f;
        [Min(0.01f), Tooltip("헛쳐 대검이 땅에 박힌 자세로 넘어가는 시간(초). 0.1초로는 칼끝이 한 틱 35m 건너뛰었다(2026-12-12).")] public float whiffBlend = 0.35f;
        [Min(0f), Tooltip("회전 베기를 헛치면 칼이 돌던 힘으로 더 돌아가는 시간(초). 그 뒤 whiffSweepBlend초에 걸쳐 박으며 주저앉는다.")] public float whiffFollow = 0.4f;
        [Min(0.01f)] public float whiffSweepBlend = 0.5f;
        [Min(0.05f), Tooltip("틈 밖에서 맞아 대검으로 막아 내는 동작을 트는 빠르기. 몸을 63도 트는 동작이라 제 빠르기로는 0.2초에 홱 돌았다(2026-12-12).")] public float blockSpeed = 0.4f;
        [Range(0.1f, 1f), Tooltip("막아 내는 동작을 어디까지(비율) 트는가. 0.6에 몸을 다 튼다(63도). 반쯤만 틀어 받는다.")] public float blockUntil = 0.5f;
        [Min(0.01f), Tooltip("막아 내는 자세로 들어가고 나오는 시간(초).")] public float blockBlend = 0.45f;
        [Min(0.5f), Tooltip("쳐내지거나 막혀 밀려나는 동안 발이 제자리에서 이만큼(m) 벗어나면 옮겨 디딘다(서 있을 때는 발 고정의 strayDistance).")] public float pushedStray = 3f;

        [Header("달리기 (빠르게 다가오거나 크게 물러날 때)")]
        [Tooltip("앞으로 달리기와 보는 방향 그대로 빠르게 뒷걸음.")] public AnimationClip run, runBack;
        [Tooltip("동작 파일이 원래 가는 빠르기(사람 크기 기준 m/s). BossMotionCheck로 잰 값.")] public float runSpeed = 3.7f, runBackSpeed = 2.2f;
        [Min(0f), Tooltip("보스가 이보다 빠르게(m/s) 앞뒤로 움직이면 달린다. 키 35m의 몸이 걸음에서 달음으로 바뀌는 빠르기(사람의 3m/s를 몸 크기에 맞춘 값)쯤이다.")] public float runFrom = 12.5f;

        [Header("제자리 돌기 (서 있는 보스가 로봇 쪽으로 돌 때)")]
        public AnimationClip turnLeft, turnRight;
        [Tooltip("동작 파일이 원래 도는 빠르기(도/초).")] public float turnLeftRate = 120f, turnRightRate = 120f;
        [Min(0f), Tooltip("서 있는 보스가 이보다 빠르게(도/초) 돌면 돌기 동작을 튼다.")] public float turnFrom = 20f;

        [Header("발 (보스가 실제로 움직이는 방향과 빠르기에 맞춰 튼다)")]
        public AnimationClip strafeLeft;
        public AnimationClip strafeRight;
        [Tooltip("동작 파일이 원래 가는 빠르기(사람 크기 기준 m/s). 앞으로 걷기, 뒤로 걷기, 왼쪽 옆걸음, 오른쪽 옆걸음. BossMotionCheck로 잰 값.")]
        public float walkSpeed = 1f, walkBackSpeed = 1f, strafeLeftSpeed = 1.2f, strafeRightSpeed = 1.3f;
        [Min(1f), Tooltip("보스가 사람보다 몇 배 큰가(보스 키 ÷ 동작 파일 속 사람의 키). 발이 땅에서 미끄러지지 않으려면 동작을 (보스의 빠르기 ÷ (동작의 빠르기 × 이 값)) 배로 틀어야 한다.")]
        public float humanScale = 19.4f;
        [Min(0f), Tooltip("보스가 이보다 느리게 움직이면 서 있는 동작을 쓴다(m/s).")] public float moveThreshold = 1f;
        [Min(0f), Tooltip("서 있다가 이만큼(초) 넘게 움직여야 걷기 동작을 튼다(짧게 자리를 맞추는 것은 걸음이 아니다). walkStartSpeed보다 빠르면 바로.")] public float walkStartSeconds = 0.25f;
        [Min(0f), Tooltip("이보다 빠르게(m/s) 움직이기 시작하면 기다리지 않고 바로 걷는다. 15였을 때 포를 쏘러 초당 14m로 물러나기 시작하는 0.25초 동안 발이 묶인 채 몸만 3.5m 가서 다리가 끌렸다(2026-12-13, 패턴 9).")]
        public float walkStartSpeed = 10f;
        [Tooltip("걷고 돌고 달리는 동안에도 발을 묶는다(2026-12-13): 땅을 딛는 발은 박아 두고, 동작이 드는 발만 동작 자리 그대로 따라 옮겨 디딘다. " +
                 "끄면 예전처럼 걷는 동안 발을 풀어 둔다(땅을 딛는 발이 초당 2~5m, 옆걸음은 14~20m 미끄러졌고 걷기 시작할 때 디딘 발이 3m 끌렸다).")]
        public bool lockWhileWalking = true;
        // 동작마다 Foot IK를 켰나(걸음을 넣은 동작), 지금 섞인 것 가운데 켠 것이 있나.
        bool[] footIk;
        bool footIkOn;
        public Move slam = new Move(), swing = new Move(), bigSlam = new Move(), thrust = new Move();
        [Tooltip("속임 베기의 예고(대검을 몸 앞에 세움), 헬기를 노림(앞으로 가리킴), 자폭 떼 부르기(들었다가 땅으로 내리침). 받은 동작 파일에서 고른 것이다.")]
        public Move feint = new Move(), aimHeli = new Move(), callSwarm = new Move();
        [Tooltip("1인 보스의 공격: 발차기, 회전 베기, 뛰어 내려찍기, 미끄러져 들어오며 베기. 지점은 BossMotionBlade로 잰 값이다.")]
        public Move kick = new Move(), sweep = new Move(), jumpSlam = new Move(), slide = new Move();
        [Tooltip("모아 돌진: 대검을 어깨 위로 당겨 버티다가(ready) 길게 내디디며 앞으로 내뻗는다(hit). 몸은 규칙이 옮긴다. 없으면 찌르며 돌진의 동작을 쓴다.")]
        public Move rush = new Move();
        [Tooltip("낮은 자세 베기, 반대쪽 가로 베기, 돌아서며 가로 베기(기획 문서 7절). 비어 있으면 가로 베기·내려치기 동작을 쓴다.")]
        public Move lowCut = new Move(), backhand = new Move(), turnCut = new Move();
        [Tooltip("땅 울림(발을 들었다 내리밟는다: ready = 발을 다 든 지점, hit = 디디는 지점)과 구조물 던지기(ready = 머리 위로 다 든 지점, hit = 손을 떠나는 지점).")]
        public Move quake = new Move(), hurl = new Move();
        [Header("왼팔 포 (Meshy의 글→동작으로 만든 동작 하나를 나눠 쓴다. 지점은 BossMotionBlade로 잰 값이다)")]
        [Tooltip("팔을 들어 겨눈다(start → ready). 쏜 순간부터 반동을 받고(recoilFrom → recoilUntil) 다시 겨눈 채 선다(recoilUntil).")]
        public Move cannon = new Move();
        [Range(0f, 1f)] public float recoilFrom = 0.25f, recoilUntil = 0.85f;
        [Min(0.1f), Tooltip("반동을 트는 빠르기(1 = 원래 빠르기). 모아 쏜 것은 이보다 느리게 튼다.")] public float recoilSpeed = 1.3f;
        [Tooltip("모아 쏘기 전용 동작(비면 한 발과 같은 동작). 겨누고(start → ready), 모으는 동안 holdUntil까지 holdSpeed로 이어 틀고, 쏜 순간부터 큰 반동(chargedRecoilFrom → chargedRecoilUntil).")]
        public Move chargedCannon = new Move();
        [Range(0f, 1f)] public float chargedRecoilFrom = 0.275f, chargedRecoilUntil = 0.70f;
        AnimationClip cannonClipNow;
        [Range(0f, 60f), Tooltip("포가 조준선이 가리키는 자리를 향하도록 왼팔 윗마디를 돌려 맞추는 한도(도). 동작이 겨눈 방향에서 이만큼까지만 고친다.")]
        public float aimLimit = 35f;
        [Min(0f), Tooltip("포의 가운데에서 포구까지(m).")] public float cannonHalfLength = 5.5f;
        Transform cannonMount, leftUpperArm;
        bool cannonLooked, cannonWasUp, cannonFired;
        // 포는 같은 동작을 두 벌 건다. 이어 쏠 때마다 다시 겨눈 자리(recoilUntil)에서 반동의 처음(recoilFrom)으로 돌아가야 하는데,
        // 한 벌 안에서 시간을 뒤로 뛰면 섞이지 않아 몸과 대검이 한 틱에 31도 튀었다(2026-12-05 기록). 쏠 때마다 다른 벌로 넘기며 섞는다.
        int cannonMain = -1, cannonAlt = -1, cannonSlot = -1;
        // 힘겨루기 끝에 끝까지 내리치는 동작은 큰 내려베기의 둘째 칸에서 튼다: 다음 공격이 같은 내려베기여도 한 칸에서 시간이 튀지 않고 섞여 넘어간다.
        int breakSlot = -1;
        float blendOverride;
        [SerializeField, Min(0.01f), Tooltip("포를 쏘는 순간 반동의 처음으로 넘어가는 시간(초). 이어 쏠 때 다시 겨눈 자세(recoilUntil)에서 반동의 처음으로 건너간다. " +
            "0.1초로는 몸이 한 틱에 홱 돌아 대검 끝이 한 틱 4.4m 튀었다(2026-12-12, 대검 든 팔은 이제 서 있기에서 빌린다).")] float blendShot = 0.2f;
        float cannonTime, cannonRaise, cannonRaiseSeconds = 1f, aimWeight, aimWant;
        bool cannonCatch;
        float strikeStartAt;
        [Range(0f, 0.9f), Tooltip("모아 돌진의 내지르기에서 앞으로 달리는 몫(나머지 몫에 찌른다). 0이면 처음부터 찌르기 동작으로 미끄러져 온다(2026-12-12).")]
        public float rushRunShare = 0.6f;
        [SerializeField, Min(1f), Tooltip("모아 쏘기를 쏜 순간 모으는 자세가 반동의 처음에 못 미쳤으면 그 사이를 이 배의 빠르기로 이어 간다(2026-12-12).")] float chargedCatchUp = 3f;
        Vector3 aimAt;
        /// <summary>포구의 자리(포 모델이 달려 있을 때).</summary>
        public Vector3? CannonMuzzle => cannonMount != null ? cannonMount.position + cannonMount.forward * cannonHalfLength : (Vector3?)null;

        /// <summary>포가 조준선이 가리키는 자리를 향하게 왼팔 윗마디를 조금 돌린다(겨누는 방향은 입력이다. 자세는 동작 그대로다).</summary>
        void AimCannon(float dt)
        {
            aimWeight = Mathf.MoveTowards(aimWeight, aimWant, dt / 0.25f);
            if (aimWeight <= 0.001f || cannonMount == null || leftUpperArm == null || cannonLoose) return;
            var want = aimAt - cannonMount.position;
            if (want.sqrMagnitude < 1f) return;
            Quaternion.FromToRotation(cannonMount.forward, want.normalized).ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            angle = Mathf.Clamp(angle, -aimLimit, aimLimit) * aimWeight;
            leftUpperArm.rotation = Quaternion.AngleAxis(angle, axis) * leftUpperArm.rotation;
        }

        [Min(0f), Tooltip("1인 게임의 속임 베기: 닿기 이만큼(초) 전까지는 반대쪽 베기의 드는 동작을 보여 주고, 그때부터 진짜 쪽으로 대검을 넘긴다. P1이 칼이 넘어가는 것을 보고 막는다.")]
        public float feintSwitch = 0.9f;
        [Range(0f, 1f), Tooltip("튕겨난 동안 멈춰 있는 지점(비틀거림 동작 길이에 대한 비율).")] public float staggerHold = 0.4f;
        [Range(0f, 1f), Tooltip("마무리의 일격을 맞고 넘어가기 시작해 멈춰 있는 지점(쓰러짐 동작 길이에 대한 비율). 무릎 꿇기 동작이 없을 때만 쓴다.")] public float blowHold = 0.3f;
        [Header("쓰러짐 (마무리: 일격을 맞으면 대검을 짚고 주저앉았다가, 쓰러질 때 무릎 꿇은 자세에서 앞으로 엎어진다)")]
        [Range(0f, 1f), Tooltip("쓰러짐 동작을 어디서부터 트는가(비율). 무릎 꿇고 대검을 짚은 자세가 있는 지점.")] public float deathFrom;
        [Min(0.05f), Tooltip("쓰러짐 동작을 트는 빠르기. 키 35m의 몸은 사람보다 느리게 넘어간다.")] public float deathSpeed = 1f;
        [Min(0.01f), Tooltip("무릎 꿇은 자세에서 쓰러짐으로 넘어가는 시간(초).")] public float blendFall = 0.5f;
        [Min(0.1f), Tooltip("마무리: 받아낸 대검을 방패 위로 내리찍는 시간(초, 실제 시간).")] public float finaleSlam = 1f;
        [Tooltip("마무리의 일격을 맞는 순간부터 쓰러짐 동작을 튼다(맞고 뒤로 밀려 비틀비틀 물러나다 쓰러지는 동작 하나). 끄면 대검을 짚고 주저앉았다가 쓰러진다.")]
        public bool deathOnBlow;
        [Range(0f, 1f), Tooltip("쓰러짐 동작에서 대검 든 팔을 다리에서 비키는 구간(비율): 맞고 물러나는 동안. 땅에 등이 닿은 뒤에는 동작 그대로.")]
        public float deathClearFrom = 0.1f, deathClearUntil = 0.66f;
        [Tooltip("쓰러짐 동작이 뒤로 물러나는 거리(사람 크기 m, 동작 시간에 따라. 동작의 루트 이동 RootT.z). 게임은 동작의 이동을 쓰지 않으므로 몸을 이만큼 옮겨 발걸음과 맞춘다.")]
        public AnimationCurve deathTravel = new AnimationCurve();
        /// <summary>쓰러지는 동안 몸을 동작의 이동만큼 옮긴다(화면 쪽은 그동안 보스 자리를 옮기지 않는다).</summary>
        public bool TravelsOnDeath => Ready && deathTravel != null && deathTravel.length > 1 && death != null;
        Vector3 bodyBase;
        bool travelling;

        /// <summary>쓰러지는 동안 모델을 쓰러짐 동작이 물러나는 만큼 뒤로 옮긴다. 그 밖에는 제자리.</summary>
        void ApplyTravel(bool on)
        {
            var body = animator.transform;
            if (body == transform) return;
            if (!travelling) bodyBase = body.localPosition;
            travelling = on && TravelsOnDeath;
            if (travelling)
            {
                float t = Mathf.Clamp(deathTime, 0f, death.length);
                float metres = (deathTravel.Evaluate(t) - deathTravel.Evaluate(0f)) * humanScale;
                body.localPosition = bodyBase + new Vector3(0f, 0f, metres);
            }
            else body.localPosition = bodyBase;
        }

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly List<AnimationClip> clips = new List<AnimationClip>();
        readonly List<AnimationClipPlayable> players = new List<AnimationClipPlayable>();
        float[] weights, times;
        int current = -1;
        float loopTime, deathTime, staggerTime, recoverTime, holdTime, heldAt, blockTime, lastBlock;
        float strikeTime, strikeTotal, riseTime, riseFrom, blendNow, blendLeft, raiseSeconds;
        // 내려치는 동안 마지막으로 보인 자리(동작 길이 대비)와 그 동작. 닿아서 일찍 판정이 나면 회복이 여기서 이어 간다.
        float strikeShown = -1f; AnimationClip strikeClip;
        // 닿음(2026-12-08): 내려치다 로봇에 닿은 동작 자리. 닿은 뒤에는 칼이 몸을 지나가지 않고 온 길로 튕겨 돌아간다(막혔으면 그 뒤 반응 동작, 맞혔으면 거둬들임).
        TouchKind strikeTouch;
        float strikeTouchAt = -1f, strikePrevShown = -1f, strikeFrom, recoverTotal = 1f;
        GruntAttack strikeAttack;
        bool strikeJudged;
        [SerializeField, Range(0.05f, 0.5f), Tooltip("닿은 칼이 온 길로 튕겨 돌아가는 시간(초). 그동안 동작을 거꾸로 튼다.")] float bounceSeconds = 0.22f;
        [SerializeField, Range(0f, 1f), Tooltip("튕겨 돌아가는 양: 닿은 자리에서 내려치기를 시작한 자리까지의 몫.")] float bounceShare = 0.2f;
        [SerializeField, Range(0.2f, 1f), Tooltip("방패에 막혀 거두는 단계에서 튕김이 쓰는 몫(나머지는 든 자리로 돌아가는 데 쓴다).")] float bounceRoom = 0.45f;
        [SerializeField, Min(0.5f), Tooltip("방패에 막혀 튕긴 뒤 든 자리로 돌아가는 빠르기의 한도(동작의 원래 빠르기의 몇 배).")] float bounceReturnRate = 1.5f;
        [SerializeField, Min(0f), Tooltip("회전 베기가 막혔을 때 튕겨 되돌아가는 양(동작 시간, 초). 온 길로 튕기면 몸이 거꾸로 돈다: 패턴 5 셋째가 방패에 닿은 뒤 0.9초 만에 300도를 되감았다(2026-12-11 선우: 빙글빙글 돈다). " +
                 "0.08초 분량은 몸이 30도쯤 되돌아가는 것이다. 튕긴 뒤에는 그 자리에서 이어 거둔다(몸에 맞았을 때와 같은 길).")]
        float spinBounceSeconds = 0.08f;
        [SerializeField, Min(1f), Tooltip("줄의 마지막 일격과 낱 동작을 거두는 빠르기의 한도(원래 빠르기의 몇 배). 넘는 만큼은 이어지는 서 있는 단계에서 제 빠르기로 마저 튼다.")] float recoverMaxRate = 1.3f;
        // 거두다 만 동작: 서 있는 단계에서 이 칸을 finishUntil(초)까지 제 빠르기로 마저 튼다. 없으면 -1.
        [SerializeField, Min(0f), Tooltip("거두다 만 동작을 서 있는 단계에서 마저 트는 가장 긴 시간(초). 모아 베기는 일어서기까지 이 안에 끝난다. " +
                                          "동작 끝(팀원 B 파일은 일어선 뒤 1.5초를 더 서 있다)까지 틀었더니 다음 줄의 시작 자세를 잡을 시간이 없었다(2026-12-11).")] float finishMaxSeconds = 0.8f;
        int finishSlot = -1;
        float finishUntil, finishLeft;
        [SerializeField, Range(0.05f, 0.8f), Tooltip("쳐내졌을 때 튕겨 돌아가는 시간(초). 그냥 막혔을 때보다 크게 튕긴다.")] float parriedBounceSeconds = 0.32f;
        [SerializeField, Range(0f, 1f), Tooltip("쳐내졌을 때 튕겨 돌아가는 양.")] float parriedBounceShare = 0.45f;
        [SerializeField, Min(0.01f), Tooltip("튕긴 뒤 튕겨나는 동작으로 넘어가는 시간(초). 튕김이 이미 펑 하고 났으므로 짧지 않아도 된다(0.1초면 대검이 휙 돈다, 12-08).")] float blendAfterBounce = 0.3f;
        bool parried;
        /// <summary>화면이 알려 준다: 방금 일격이 쳐내졌다(딱 맞춰 막음). 더 크게 튕긴다.</summary>
        public void Parried() => parried = true;
        // 쳐내졌을 때 고른 튕겨나는 동작(없으면 null). 튕겨난 동안의 길이(틈이 끝나는 때에 되돌아오기를 맞춘다).
        Parry parry;
        float staggerTotal = 1f;
        // 내려치는 동안 대검 끝이 마지막으로 움직인 쪽(보스 기준). 닿으면 거기서 멈춘다. 쳐내졌을 때 튕겨 나갈 쪽을 이것의 반대로 고른다.
        Vector3 strikeSweep, sweepPrev;
        bool sweepPrevValid;
        // 쳐내졌을 때 0.08초 안에 칼끝이 한 틱에 12m씩 되돌아갔다. 반동의 첫 구간에 0.14초를 준다.
        float BounceTime => parry != null ? Mathf.Max(parryLead, 0.14f) : parried ? parriedBounceSeconds : bounceSeconds;
        /// <summary>마지막 일격이 로봇의 무엇에 닿았나(화면이 잰 것). 내려치기를 새로 들면 비운다.</summary>
        public TouchKind StrikeTouch => strikeTouch;
        /// <summary>지금 튼 튕겨나는 동작(쳐내졌을 때만, 확인용).</summary>
        public AnimationClip ParryClip => parry != null ? parry.clip : null;
        /// <summary>마지막 일격에서 닿을 때까지 대검 끝이 움직인 쪽(보스 기준, 확인용).</summary>
        public Vector3 StrikeSweep => strikeSweep;
        /// <summary>대검의 렌더러(확인용: 닿을 때 모델끼리 실제로 얼마나 떨어져 있는지 잴 때).</summary>
        public Renderer SwordRenderer => sword != null ? sword.GetComponentInChildren<Renderer>() : null;
        /// <summary>지금 트는 동작, 칸, 자리(동작 길이에 대한 비율). 확인용.</summary>
        public string Shown => current >= 0 && current < clips.Count && clips[current] != null ? $"{clips[current].name}#{current}@{times[current] / Mathf.Max(0.01f, clips[current].length):0.000}" : "";
        /// <summary>지금 트는 동작(확인용).</summary>
        public AnimationClip ShownClip => current >= 0 && current < clips.Count ? clips[current] : null;
        /// <summary>지금 트는 자리(동작 길이에 대한 비율, 확인용).</summary>
        public float ShownAt => current >= 0 && current < clips.Count && clips[current] != null ? times[current] / Mathf.Max(0.01f, clips[current].length) : -1f;

        /// <summary>
        /// 들어오던 대검의 반대쪽으로 튕겨 나가는 동작을 고른다. 대검 끝이 움직이던 쪽에서 앞뒤(로봇 쪽으로 들어가는 것)는 빼고 좌우·위아래만 본다.
        /// 거의 앞으로만 들어왔으면(찌르기) 첫째 것을 쓴다.
        /// </summary>
        public static Parry PickParry(Parry[] parries, Vector3 strikeSweep) => PickParry(parries, strikeSweep, 0, 0f);

        /// <summary>
        /// 가장 맞는 것과 들어맞는 정도가 near 안으로 비슷한 것들 가운데 turn번째(가장 맞는 것부터)를 고른다. turn이 0이거나 near가 0이면 가장 맞는 것.
        /// 내려치기는 닿는 순간 칼끝이 아래로 내려와 반대쪽이 위라서 늘 위로 튕기는 것 하나만 나왔다(2026-12-12): 오른쪽 위로 튕기는 것과 번갈아 쓴다.
        /// </summary>
        public static Parry PickParry(Parry[] parries, Vector3 strikeSweep, int turn, float near)
        {
            if (parries == null) return null;
            Parry first = null;
            var across = new Vector2(strikeSweep.x, strikeSweep.y);
            bool sideways = across.sqrMagnitude > 0.09f * strikeSweep.sqrMagnitude && across.sqrMagnitude > 1e-6f;
            var scored = new List<(Parry p, float score)>();
            foreach (var p in parries)
            {
                if (p == null || p.clip == null) continue;
                if (first == null) first = p;
                if (!sideways || p.toward.sqrMagnitude < 1e-6f) continue;
                scored.Add((p, Vector2.Dot(p.toward.normalized, -across.normalized)));
            }
            if (scored.Count == 0) return first;
            scored.Sort((a, b) => b.score.CompareTo(a.score));
            int close = 1;
            // 둘 다 잘 들어맞을 때만(코사인 0.8 넘게) 번갈아 쓴다. 덜 맞는 것끼리(가로 베기의 왼쪽과 왼쪽 아래) 섞이면 엉뚱한 쪽으로 튕긴다.
            while (close < scored.Count && scored[0].score - scored[close].score <= near && scored[close].score >= 0.8f) close++;
            return scored[Mathf.Abs(turn) % close].p;
        }

        /// <summary>
        /// 다른 동작이 튕겨 나간 뒤를 이어 받을 때(Parry.then): 벌어진 자리(open)에서 t초의 자리. 벌어진 채 늘여 버티다가 틈이 끝날 때 되돌아온다(튕겨 나가는 부분은 앞 동작이 했다).
        /// </summary>
        public static float ParryTailAt(Parry p, float t, float total)
        {
            float len = Mathf.Max(0.01f, p.clip.length);
            float home = Mathf.Max(0f, p.end - p.back) * len;
            if (total <= home + 0.1f) return Mathf.Lerp(p.open, p.end, Mathf.Clamp01(t / Mathf.Max(0.05f, total)));
            float homeAt = total - home;
            if (t < homeAt) return Mathf.Lerp(p.open, p.back, Mathf.Clamp01(t / homeAt));
            return Mathf.Min(p.end, p.back + (t - homeAt) / len);
        }

        /// <summary>쳐내진 뒤 t초의 튕겨나는 동작 자리(비율): 제 빠르기로 튕겨 나가고, 벌어진 채 늘여 버티다가, 틈이 끝날 때 되돌아온다. 틈이 짧으면 통째로 줄인다.</summary>
        public static float ParryAt(Parry p, float t, float total)
        {
            float len = Mathf.Max(0.01f, p.clip.length);
            float go = Mathf.Max(0f, p.open - p.from) * len, home = Mathf.Max(0f, p.end - p.back) * len;
            if (total <= go + home + 0.1f) return Mathf.Lerp(p.from, p.end, Mathf.Clamp01(t / Mathf.Max(0.05f, total)));
            if (t < go) return p.from + t / len;
            float homeAt = total - home;
            if (t < homeAt) return Mathf.Lerp(p.open, p.back, (t - go) / (homeAt - go));
            return Mathf.Min(p.end, p.back + (t - homeAt) / len);
        }

        /// <summary>닿은 뒤 t초의 동작 자리: total초 동안 닿은 자리에서 온 길로 튕겼다가(bounceSeconds) 내려치기를 시작한 자리까지 거둬들인다.</summary>
        float Bounced(float t, float total, bool roomToReturn = false)
        {
            float c = strikeTouchAt, r = Mathf.Min(strikeFrom, c);
            float b = c - (c - r) * (parry != null ? bounceShare : parried ? parriedBounceShare : bounceShare);
            // 회전 베기는 칼만 조금 되튕긴다(spinBounceSeconds). 온 길로 많이 돌아가면 몸이 거꾸로 돈다.
            if (strikeAttack == GruntAttack.Sweep && strikeClip != null) { b = Mathf.Max(b, c - spinBounceSeconds / Mathf.Max(0.01f, strikeClip.length)); r = Mathf.Max(r, b); }
            float bounce = BounceTime;
            // 거두는 단계(roomToReturn): 튕긴 뒤 든 자리로 돌아갈 시간을 남기고, 돌아가는 빠르기도 동작의 원래 빠르기의 bounceReturnRate배까지로 둔다.
            // 줄 파일의 거두는 단계는 0.26초쯤이라 튕김(0.22초)이 거의 다 쓰고, 남은 0.04초에 든 자리까지 돌아가느라 손이 한 틱에 6.5m 홱 돌았다(패턴 4~6 막힘, 2026-12-11).
            // 다 못 돌아가면 그 자리에서 다음 일격을 들 때 섞여 넘어간다(chainRejoinBlend).
            if (roomToReturn)
            {
                bounce = Mathf.Min(bounce, total * bounceRoom);
                if (strikeClip != null) r = Mathf.Max(r, b - Mathf.Max(0f, total - bounce) * bounceReturnRate / Mathf.Max(0.01f, strikeClip.length));
            }
            if (t < bounce)
            {
                // 칼이 방패에 멈췄다가 튕겨 나간다(처음 빠르기 0). 예전에는 닿은 자리에서 가장 빠르게 거꾸로 출발해, 앞으로 휘두르던 칼끝이 한 틱 만에
                // 10~16m 거꾸로 꺾였다(패턴 1·3·5·6 막힘, 2026-12-13 선우: 팔이 짧은 시간에 양옆으로 막 튄다). 닿은 지점을 지나 있으면 지금 자리에서 출발한다
                // (닿은 지점으로 한 틱에 되돌리면 그것도 튄다).
                float u = t / bounce;
                float from = strikeShown >= 0f ? Mathf.Max(c, strikeShown) : c;
                return Mathf.Lerp(from, b, u * u * (3f - 2f * u));
            }
            float v = Mathf.Clamp01((t - bounce) / Mathf.Max(0.05f, total - bounce));
            return Mathf.Lerp(b, r, v * v * (3f - 2f * v));
        }
        [SerializeField, Range(0.2f, 1f), Tooltip("예고(드는 단계 + 버티는 단계) 가운데 대검을 드는 데 쓰는 몫. 클수록 천천히 무겁게 든다.")] float raiseShare = 0.7f;
        int riseClip = -1, shown = -1;
        Vector3 lastPosition, velocity;
        bool hasLastPosition;
        bool rushRunning;
        float movePhase, lastYaw, yawRate, lastHp, hitTime, kneelTime, hitAge, flinchAge = -1f, flinchFrom, flinchNow, rawSpeed, moveFor;
        bool moving;
        bool hasLastYaw, running, kneeling;
        int hitCount;
        AnimationClip hitClip;
        /// <summary>지금 발 동작을 얼마나 빠르게 틀고 있나(1 = 원래 빠르기). 0이면 발 동작이 아니다. 확인용.</summary>
        public float MoveRate { get; private set; }
        /// <summary>보스가 발을 바꿔 디딘 횟수(발소리용). 걷는 동작이든 공격하며 내딛는 발이든 센다.</summary>
        public int Footfalls { get; private set; }
        [Min(0.1f), Tooltip("발이 가장 낮았던 높이보다 이만큼(m) 넘게 떴다가 그 절반 아래로 내려오면 디딘 것으로 친다. 서서 몸을 흔드는 정도는 넘지 않게.")]
        public float footLift = 1.2f;
        Transform leftFoot, rightFoot;
        FootfallCounter leftStep, rightStep;

        void TrackFeet()
        {
            if (leftFoot == null || rightFoot == null)
            {
                if (animator == null || !animator.isHuman) return;
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                if (leftFoot == null || rightFoot == null) return;
            }
            float ground = transform.position.y;
            // 걷는 동작을 틀고 있을 때만 센다. 서 있는 동작과 공격 동작에서도 발이 조금씩 들리는데(재 보니 서 있기 한 바퀴에 세 번), 그때마다 쿵 소리가 나면 안 된다.
            bool walking = MoveRate > 0f;
            if (leftStep.Landed(leftFoot.position.y - ground, footLift) && walking) Footfalls++;
            if (rightStep.Landed(rightFoot.position.y - ground, footLift) && walking) Footfalls++;
        }
        GruntStep lastStep;
        FinaleStep lastFinale;

        /// <summary>창 없이 싸움을 돌려 찍는 도구가 게임처럼 동작 사이를 섞어 찍을 때 켠다. 꺼 두면(기본) 에디터에서 멈춰 있을 때는 섞지 않고 바로 바꾼다.</summary>
        public static bool BlendOutsidePlay;
        /// <summary>동작 파일이 꽂혀 있어 온몸 동작을 틀 수 있다.</summary>
        public bool Ready => animator != null && idle != null;
        /// <summary>지금 팔과 대검까지 동작이 잡고 있다. false면 BossPuppet이 팔과 대검을 잡는다.</summary>
        public bool DrivesArms { get; private set; }

        public void Bind(Animator bossAnimator, Transform swordHand, Vector3 blade, Vector3 edge, Transform swordRoot, float length)
        {
            animator = bossAnimator; hand = swordHand; bladeAxis = blade; edgeAxis = edge; sword = swordRoot; swordLength = length;
        }

        [Header("발 고정 (공격하는 동안 두 발바닥을 디딘 자리에 묶고 몸으로 움직인다)")]
        public BossFootLock feet = new BossFootLock();
        /// <summary>동작에 넣은 걸음의 구간: 이 동작의 from~to(비율)를 트는 동안 그 발은 발 고정이 동작의 걸음을 따른다.</summary>
        [Serializable]
        public class StepWindow
        {
            public AnimationClip clip;
            [Range(0f, 1f)] public float from, to = 1f;
            [Tooltip("그 발이 걸음을 따르는 방법. 반걸음은 옮긴 만큼(Relative), 차는 발은 동작 자리 그대로(Absolute).")]
            public BossFootLock.Follow left, right;
            [Tooltip("몸을 한 바퀴 돌리는 동작에 넣은 걸음(회전 베기): 도는 동안에도 발을 풀지 않고, 디딘 발은 박힌 채 발 방향만 돌며(축발), 발 고정이 스스로 옮겨 디디지 않는다.")]
            public bool pivot;
        }
        [Tooltip("걸음을 넣은 구간(반걸음 내디디는 발차기, 오른발을 물려 받치는 내려치기, 차는 발). 그동안 그 발은 동작이 들면 따르고 내려놓은 자리에 평평하게 다시 묶인다. " +
                 "구간 밖에서는 예전처럼 디딘 자리에 묶어 둔다(팀원 동작 속 걸음은 게임이 이동을 버려 미끄러지므로 따르지 않는다).")]
        public List<StepWindow> stepWindows = new List<StepWindow>();
        int feetSteps;

        bool HasSteps(AnimationClip clip)
        {
            if (clip == null) return false;
            foreach (var w in stepWindows) if (w != null && w.clip == clip) return true;
            return false;
        }

        void FollowSteps(bool held = true)
        {
            var left = BossFootLock.Follow.None; var right = BossFootLock.Follow.None;
            bool pivot = false;
            var clip = ShownClip;
            if (clip != null)
            {
                float u = times[current] / Mathf.Max(0.01f, clip.length);
                foreach (var w in stepWindows)
                    if (w != null && w.clip == clip && u >= w.from && u <= w.to)
                    {
                        if (w.left != BossFootLock.Follow.None) left = w.left;
                        if (w.right != BossFootLock.Follow.None) right = w.right;
                        pivot |= w.pivot;
                    }
            }
            // 걷기·옆걸음·달리기·제자리 돌기: 두 발 다 동작 자리 그대로 따른다(땅을 딛는 동안은 묶여 있고, 동작이 들면 따라가 동작이 놓은 자리에 디딘다).
            // 걷기 시작을 기다리는 동안(StepInPlace)도 같은 걷기 동작이라 같다. 돌기는 걸음이 낮아 들리지 않으면 발 고정이 옮겨 디딘다(walking을 켜지 않는다).
            // 발을 풀어 두는 동안(돌진의 달리는 몫, 쓰러짐)은 따르지 않는다: 들린 발이 걷기의 빠른 섞기로 한 틱에 2.8m 튀었다(패턴 8 돌진 시작).
            bool gait = held && lockWhileWalking && clip != null && (clip == walk || clip == walkBack || clip == strafeLeft || clip == strafeRight || clip == run || clip == runBack);
            bool turning = held && lockWhileWalking && clip != null && (clip == turnLeft || clip == turnRight);
            if ((gait || turning) && left == BossFootLock.Follow.None && right == BossFootLock.Follow.None)
                left = right = BossFootLock.Follow.Absolute;
            feet.followLeft = left; feet.followRight = right; feet.pivot = pivot;
            feet.walking = gait;
        }

        // 뒤로 쓰러질 때 사람의 등과 보스의 등판 두께가 다르다. 장갑의 바깥 면을 기준으로
        // 허벅지, 등판 순으로 체중을 받는다. 넘어지는 거리와 게임상의 위치는 바꾸지 않는다.
        static readonly AnimationCurve FallLift = new AnimationCurve(
            Pace(0.525f, 0f, 0f), Pace(0.55f, 0.24f, 6f), Pace(0.567f, 0.89f, 88f),
            Pace(0.588f, 2.56f, 0f), Pace(0.608f, 2.58f, 4f), Pace(0.63f, 2.98f, 0f),
            Pace(0.65f, 2.52f, -26f), Pace(0.68f, 1.68f, 0f), Pace(0.73f, 2.09f, 0f),
            Pace(0.76f, 2.11f, 0f), Pace(0.81f, 1.75f, 0f), Pace(0.865f, 2.1f, 0f), Pace(0.94f, 2.19f, 0f));

        void SettleFall()
        {
            if (!deathOnBlow || death == null || ShownClip != death || !animator.isHuman) return;
            float u = ShownAt;
            if (u < 0.525f) return;
            var pelvis = animator.GetBoneTransform(HumanBodyBones.Hips);
            var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (pelvis == null || spine == null || head == null) return;
            float scale = humanScale / 19.4f;
            pelvis.position += Vector3.up * (FallLift.Evaluate(u) * scale);
            var axis = Vector3.Cross(head.position - spine.position, Vector3.up);
            float tilt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.605f, 0.695f, u));
            spine.rotation = Quaternion.AngleAxis(16f * tilt, axis) * spine.rotation;

            // 등판이 먼저 받치고 팔은 차례로 떨어진다. 어깨와 팔꿈치를 돌려 뼈 길이를 유지한다.
            if (u < 0.65f) return;
            float ground = transform.position.y;
            void RestArm(HumanBodyBones arm, HumanBodyBones elbow, HumanBodyBones wrist, float start, float end)
            {
                var a = animator.GetBoneTransform(arm);
                var b = animator.GetBoneTransform(elbow);
                var c = animator.GetBoneTransform(wrist);
                if (a == null || b == null || c == null) return;
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, u));
                float clearance = elbow == HumanBodyBones.LeftLowerArm ? 3.05f : 2.8f;
                SetHeight(a, b, ground + clearance * scale, weight);
                float wristHeight = wrist == HumanBodyBones.LeftHand ? 2.76f : 2.55f;
                SetHeight(b, c, ground + wristHeight * scale, weight);
            }
            RestArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.69f, 0.79f);
            RestArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.65f, 0.745f);

            // 누운 뒤에는 발바닥 대신 뒤꿈치 모서리가 닿는다.
            void RestHeel(BossFootLock.Foot f, float height)
            {
                if (!f.Bound) return;
                float y = ground + height * scale;
                if (f.foot.position.y < y) SetHeight(f.upper, f.foot, y, Mathf.InverseLerp(0.72f, 0.76f, u));
            }
            RestHeel(feet.left, Mathf.Lerp(5.53f, 4.92f, Mathf.InverseLerp(0.78f, 0.86f, u)));
            RestHeel(feet.right, Mathf.Lerp(5.5f, 5.12f, Mathf.InverseLerp(0.9f, 0.98f, u)));

            // 팔이 내려앉은 뒤에도 쥔 손이 하늘을 향해 버티지 않도록 아래팔부터 바깥으로 눕힌다.
            var forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (hand == null || forearm == null || u <= 0.71f) return;
            float relax = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.71f, 0.85f, u));
            var rest = transform.TransformDirection(new Vector3(-1f, -0.022f, -0.1f));
            var turn = Quaternion.FromToRotation(hand.TransformDirection(bladeAxis), rest);
            var delta = Quaternion.Slerp(Quaternion.identity, turn, relax);
            var target = delta * hand.rotation;
            delta.ToAngleAxis(out float angle, out Vector3 direction);
            var roll = (hand.position - forearm.position).normalized;
            forearm.rotation = Quaternion.AngleAxis(angle * Vector3.Dot(direction, roll), roll) * forearm.rotation;
            hand.rotation = target;
        }

        static void SetHeight(Transform parent, Transform end, float y, float weight)
        {
            if (weight <= 0f) return;
            Vector3 segment = end.position - parent.position;
            Vector3 along = Vector3.ProjectOnPlane(segment, Vector3.up);
            if (along.sqrMagnitude < 0.0001f) return;
            float length = segment.magnitude;
            float height = Mathf.Clamp(y - parent.position.y, -0.97f * length, 0.97f * length);
            var target = along.normalized * Mathf.Sqrt(length * length - height * height) + Vector3.up * height;
            var rotation = end.rotation;
            parent.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(segment, target), weight) * parent.rotation;
            end.rotation = rotation;
        }

        void LockFeet(float dt)
        {
            feet.falling = deathOnBlow && death != null && ShownClip == death ? Mathf.InverseLerp(0.53f, 0.49f, ShownAt) : 0f;
            feet.Apply(transform, dt);
            SettleFall();
            // 옮겨 디딘 발도 발소리와 먼지를 낸다.
            if (feet.Steps != feetSteps) { Footfalls += feet.Steps - feetSteps; feetSteps = feet.Steps; }
        }

        [Header("목 (받은 동작은 사람의 목 움직임을 담고 있다. 목이 짧은 보스가 그대로 따라 하면 머리가 몸통 안으로 파묻힌다)")]
        [SerializeField] Transform neck;
        [SerializeField] Transform head;
        [SerializeField] Quaternion neckRest = Quaternion.identity, headRest = Quaternion.identity;
        [SerializeField, Range(0f, 1f), Tooltip("목과 머리가 동작을 얼마나 따라가는가. 0이면 모델의 처음 자세로 고정, 1이면 동작 그대로.")]
        float neckFreedom = 0.15f;

        /// <summary>목과 머리 뼈를 알려 준다. 부르는 순간의 자세(모델의 처음 자세)를 기준으로 삼는다.</summary>
        public void BindNeck(Transform neckBone, Transform headBone)
        {
            neck = neckBone; head = headBone;
            if (neck != null) neckRest = neck.localRotation;
            if (head != null) headRest = head.localRotation;
            // 처음 자세에서 머리가 보는 쪽(보스의 정면)을 머리뼈 기준으로 적어 둔다.
            if (head != null) { headForward = Quaternion.Inverse(head.rotation) * transform.forward; headForwardKnown = true; }
        }

        /// <summary>동작이 돌린 목과 머리를 처음 자세 쪽으로 되돌린다. 동작이 뼈를 다 옮긴 뒤(LateUpdate)에 부른다.</summary>
        void HoldNeck()
        {
            if (neckFreedom < 1f)
            {
                if (neck != null) neck.localRotation = Quaternion.Slerp(neckRest, neck.localRotation, neckFreedom);
                if (head != null) head.localRotation = Quaternion.Slerp(headRest, head.localRotation, neckFreedom);
            }
            LookAtRobot();
            // 한 바퀴 돌 때 시선 목표가 등 뒤를 지나면 좌우 제한이 단번에 바뀐다.
            // 현재 몸 기준으로 직전과 이번 시선을 이어 머리만 순간적으로 꺾이지 않게 한다.
            if (head == null) return;
            float dt = Application.isPlaying ? Time.deltaTime : showDt;
            var target = Quaternion.Inverse(transform.rotation) * head.rotation;
            if (hasGaze && dt > 0f) target = Quaternion.RotateTowards(previousGaze, target, 640f * dt);
            previousGaze = target;
            hasGaze = true;
            head.rotation = transform.rotation * target;
        }
        Quaternion previousGaze;
        bool hasGaze;

        [Header("시선 (머리가 로봇의 조종석을 본다)")]
        [Range(0f, 1f), Tooltip("머리를 로봇 쪽으로 돌리는 정도. 목을 처음 자세에 묶어 두면 상체를 숙이는 동작마다 땅을 봤다(2026-12-05 선우).")] public float lookWeight = 0.85f;
        [Range(0f, 90f), Tooltip("머리를 돌리는 한도(도).")] public float lookLimit = 50f;
        [Min(0f), Tooltip("로봇의 조종석 높이(m, 로봇 자리에서).")] public float lookHeight = 28f;
        [SerializeField] Vector3 headForward = Vector3.forward;
        [SerializeField] bool headForwardKnown;
        Vector3 lookTarget;
        float lookNow, showDt;
        bool lookOn;

        /// <summary>머리를 로봇의 조종석 쪽으로 돌린다(한도 안에서). 쓰러지거나 무릎 꿇을 때는 서서히 풀어 동작대로 둔다.</summary>
        void LookAtRobot()
        {
            if (head == null || !headForwardKnown) return;
            // 에디터에서 찍을 때는 Time.deltaTime이 0이라 한 번에 풀려 무릎 꿇는 순간 머리가 한 틱에 43도 돌았다(2026-12-12). 찍기의 틱 길이로 게임처럼 푼다.
            float lookDt = Application.isPlaying ? Time.deltaTime : showDt;
            lookNow = Mathf.MoveTowards(lookNow, lookOn ? lookWeight : 0f, lookDt > 0f ? lookDt * 2f : 1f);
            if (lookNow <= 0.001f) return;
            var current = head.rotation * headForward;
            var want = lookTarget - head.position;
            if (want.sqrMagnitude < 1f) return;
            Quaternion.FromToRotation(current, want.normalized).ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            angle = Mathf.Clamp(angle, -lookLimit, lookLimit) * lookNow;
            head.rotation = Quaternion.AngleAxis(angle, axis) * head.rotation;
        }

        Move For(GruntAttack attack, GruntStep step, PilotSide side, float impactIn, bool single)
        {
            switch (attack)
            {
                case GruntAttack.Feint:
                    if (single && slam.Has && swing.Has)
                    {
                        // 1인 게임: 등 뒤의 불을 봐 줄 사람이 없다. 반대쪽으로 드는 척하다가 진짜 쪽으로 대검을 넘긴다.
                        bool real = step == GruntStep.Strike || step == GruntStep.Recover || impactIn <= feintSwitch;
                        bool slamSide = side == GruntDuel.IncomingSide(GruntAttack.Slam);
                        return slamSide == real ? slam : swing;
                    }
                    if (!feint.Has) return null;
                    // 예고는 세운 자세, 베는 순간부터는 실제로 오는 쪽의 베기.
                    return step == GruntStep.Strike || step == GruntStep.Recover ? (side == GruntDuel.IncomingSide(GruntAttack.Slam) ? slam : swing) : feint;
                case GruntAttack.AimHeli: return aimHeli;
                case GruntAttack.CallSwarm: return callSwarm;
                case GruntAttack.Slam: return slam;
                case GruntAttack.Swing: return swing;
                case GruntAttack.BigSlam: return bigSlam.Has ? bigSlam : slam;
                case GruntAttack.Thrust: return thrust;
                case GruntAttack.Rush: return (step == GruntStep.Rise || step == GruntStep.Hold) && rushCharge.Has ? rushCharge : rush.Has ? rush : thrust;
                case GruntAttack.Quake: return quake.Has ? quake : kick;
                case GruntAttack.Throw: return hurl.Has ? hurl : callSwarm;
                case GruntAttack.Kick: return kick;
                case GruntAttack.Sweep: return sweep.Has ? sweep : swing;
                case GruntAttack.JumpSlam: return jumpSlam.Has ? jumpSlam : bigSlam.Has ? bigSlam : slam;
                case GruntAttack.Slide: return slide.Has ? slide : swing;
                // 기획 문서 7절의 낱 동작(2026-12-05). 전용 동작이 없으면 있는 것을 임시로 쓴다.
                case GruntAttack.LowCut: return lowCut.Has ? lowCut : swing;
                case GruntAttack.Backhand: return backhand.Has ? backhand : slam;
                case GruntAttack.TurnCut: return turnCut.Has ? turnCut : swing;
                case GruntAttack.Shot: return cannon;
                case GruntAttack.ChargedShot: return chargedCannon.Has ? chargedCannon : cannon;
                default: return null;
            }
        }

        // 진입은 거리만큼 게임이 움직인다. 어깨를 감는 부분은 예고에 쓰고 휘두르기는 원래 박자를 따른다.
        public static Move EntryCut(Move source)
        {
            float ready = Mathf.Max(source.start, source.ready - 0.065f);
            return new Move { clip = source.clip, start = source.start, ready = ready, holdUntil = source.ready,
                holdFills = true, hit = source.hit, end = Mathf.Min(source.end, source.hit + 0.22f), even = true };
        }

        void Build()
        {
            if (graph.IsValid()) return;
            // 기존 장면에 저장된 옛 슬라이드도 같은 동작으로 바꾼다. 따로 배정한 동작은 유지한다.
            if (slide.Has && slide.clip.name == "GS_slide_attack_1" && swing.Has) slide = EntryCut(swing);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            clips.Clear(); players.Clear();
            var all = new List<AnimationClip> { idle, walk, walkBack, strafeLeft, strafeRight, stagger, death, block, slam.clip, swing.clip, bigSlam.clip, thrust.clip, feint.clip, aimHeli.clip, callSwarm.clip, kick.clip, sweep.clip, jumpSlam.clip, slide.clip, cannon.clip, rush.clip, quake.clip, hurl.clip,
                lowCut.clip, backhand.clip, turnCut.clip, kneel, kneelHold, kneelRise, hitKneel, run, runBack, turnLeft, turnRight, roar, clash, burstHit, shed,
                stanceLow.clip, stanceHigh.clip, stanceTwist.clip, chargedCannon.clip, whiffStuck.clip, rushCharge.clip };
            if (hitStand != null) all.AddRange(hitStand);
            if (parries != null) foreach (var p in parries) if (p != null) all.Add(p.clip);
            if (chains != null) foreach (var c in chains) if (c != null) all.Add(c.clip);
            foreach (var clip in all)
                if (clip != null && !clips.Contains(clip)) clips.Add(clip);
            cannonMain = cannon.Has ? clips.IndexOf(cannon.clip) : -1;
            cannonAlt = -1;
            if (cannon.Has) { cannonAlt = clips.Count; clips.Add(cannon.clip); }
            var breakMove = bigSlam.Has ? bigSlam : slam;
            breakSlot = -1;
            if (breakMove.Has) { breakSlot = clips.Count; clips.Add(breakMove.clip); }
            // 줄 파일: 일격마다의 토막을 Move로 만들어 두고(규칙의 단계에 맞춰 트는 것은 낱 동작과 같다), 같은 동작을 한 칸 더 건다.
            int chainCount = chains != null ? chains.Length : 0;
            chainAlt = new int[chainCount];
            chainMoves = new Move[chainCount][];
            flippedClip = null; flippedSlot = -1; flowChain = -1; flowBeat = -1;
            for (int c = 0; c < chainCount; c++)
            {
                var ch = chains[c];
                chainAlt[c] = -1;
                chainMoves[c] = new Move[ch != null && ch.beats != null ? ch.beats.Length : 0];
                if (ch == null || ch.clip == null) continue;
                int same = Array.FindIndex(chains, 0, c, o => o != null && o.clip == ch.clip);
                if (same >= 0) chainAlt[c] = chainAlt[same];
                else { chainAlt[c] = clips.Count; clips.Add(ch.clip); }
                for (int b = 0; b < chainMoves[c].Length; b++)
                {
                    var beat = ch.beats[b];
                    if (beat == null) continue;
                    chainMoves[c][b] = new Move { clip = ch.clip, start = beat.start, ready = beat.ready, hit = beat.hit, end = beat.end, holdUntil = beat.holdUntil, holdSpeed = beat.holdSpeed, holdFills = true };
                }
            }
            graph = PlayableGraph.Create("Boss motion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                var player = AnimationClipPlayable.Create(graph, clips[i]);
                // 시간은 매번 직접 정한다.
                player.SetSpeed(0);
                // 걸음을 넣은 동작은 발을 동작 파일에 적힌 자리에 둔다(Foot IK). 보스 뼈대는 동작을 만든 뼈대(Mixamo)와 다리 비율이 달라서
                // 관절 각도만 옮기면 Blender에서 땅에 놓은 발이 게임에서는 1.9m 떠 있고 반걸음이 3.8m 대신 6.3m가 되었다(2026-12-11).
                player.SetApplyFootIK(HasSteps(clips[i]));
                graph.Connect(player, 0, mixer, i);
                players.Add(player);
            }
            footIk = new bool[clips.Count];
            for (int i = 0; i < clips.Count; i++) footIk[i] = HasSteps(clips[i]);
            var output = AnimationPlayableOutput.Create(graph, "Boss", animator);
            // 한 손 판: 왼팔(어깨뼈부터 손가락까지)만 다른 동작에서 빌려 오는 층을 위에 얹는다. 무게는 Show에서 정한다(끄면 0).
            hasFreeArm = freeArm != null;
            if (hasFreeArm)
            {
                armLayers = AnimationLayerMixerPlayable.Create(graph, 3);
                graph.Connect(mixer, 0, armLayers, 0);
                // 빌린 왼팔: 대기, 앞으로 내밂, 가슴 옆으로 접음, 엉덩이 뒤로 당김을 섞는다(무게는 박자의 단계로, CounterArm).
                var poses = new[] { freeArm, armReach.clip, armTuck.clip, armPull.clip };
                armPoseMixer = AnimationMixerPlayable.Create(graph, poses.Length);
                armPosePlayers = new AnimationClipPlayable[poses.Length];
                for (int i = 0; i < poses.Length; i++)
                {
                    var p = AnimationClipPlayable.Create(graph, poses[i] != null ? poses[i] : freeArm);
                    p.SetSpeed(0);
                    p.SetApplyFootIK(false);
                    graph.Connect(p, 0, armPoseMixer, i);
                    armPoseMixer.SetInputWeight(i, i == 0 ? 1f : 0f);
                    armPosePlayers[i] = p;
                }
                armReachW = armTuckW = armPullW = armStrikeHeld = 0f;
                graph.Connect(armPoseMixer, 0, armLayers, 1);
                armLayers.SetInputWeight(0, 1f);
                armLayers.SetInputWeight(1, 0f);
                var leftArm = new AvatarMask();
                for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                    leftArm.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.LeftFingers);
                armLayers.SetLayerMaskFromAvatarMask(1, leftArm);
                // 대검 든 오른팔(2026-12-12): 왼팔이 포를 쏘거나 던지는 동안 오른팔은 서 있기 동작의 오른팔(대검을 든 채)을 튼다.
                swordArmPlayer = AnimationClipPlayable.Create(graph, idle != null ? idle : freeArm);
                swordArmPlayer.SetSpeed(0);
                swordArmPlayer.SetApplyFootIK(false);
                graph.Connect(swordArmPlayer, 0, armLayers, 2);
                armLayers.SetInputWeight(2, 0f);
                var rightArm = new AvatarMask();
                for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                    rightArm.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.RightArm || part == AvatarMaskBodyPart.RightFingers);
                armLayers.SetLayerMaskFromAvatarMask(2, rightArm);
                swordArmWeight = 0f;
                output.SetSourcePlayable(armLayers);
            }
            else output.SetSourcePlayable(mixer);
            weights = new float[clips.Count];
            eased = new float[clips.Count];
            poseNames = clips.ConvertAll(c => c.name).ToArray();
            times = new float[clips.Count];
            if (Application.isPlaying) graph.Play();
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        void Set(AnimationClip clip, float seconds, bool loop)
        {
            int i = SlotOf(clip);
            if (i < 0) i = clips.IndexOf(idle);
            SetAt(i, seconds, loop);
        }

        /// <summary>그 동작을 지금 트는 칸. 줄 파일은 다른 칸으로 넘어가 있을 수 있다.</summary>
        int SlotOf(AnimationClip clip)
        {
            if (clip == null) return -1;
            if (flippedClip != null && clip == flippedClip) return flippedSlot;
            return clips.IndexOf(clip);
        }

        /// <summary>줄 파일을 다른 칸으로 넘겨 at(비율)에서 시작한다. 지금 자세에서 그 자리로 섞여 넘어간다.</summary>
        void Rejoin(int chain, float at)
        {
            var clip = chains[chain].clip;
            int now = SlotOf(clip), main = clips.IndexOf(clip), alt = chainAlt[chain];
            if (alt < 0) return;
            int other = now == alt ? main : alt;
            flippedClip = other == alt ? clip : null;
            flippedSlot = other == alt ? alt : -1;
            SetAt(other, clip.length * at, false);
            blendOverride = chainRejoinBlend;
        }

        /// <summary>줄의 마지막 일격(또는 낱 동작)을 거두다 만 채 서 있는 단계가 되면, 걷지 않는 동안 그 동작을 제 빠르기로 끝까지 튼 뒤 서 있기로 섞는다.</summary>
        bool FinishSwing(SkirmishState st, float dt)
        {
            if (finishSlot < 0) return false;
            var local = Quaternion.Inverse(transform.rotation) * velocity;
            finishLeft -= dt;
            // 다음 줄에 시작 자세가 있으면 그 자세를 잡을 시간(옮겨 가기, 자세 잡기, 버티기)을 남기고 멈춘다. 다 틀었더니 패턴 4 다음 패턴 5의 시작 자세가 빠졌다(12-11).
            if (st.gruntBeat == 0 && GruntDuel.StanceOf(st.gruntLine) != BossStance.Mid && st.gruntTimer < stanceSettle + stanceEnterMin + stanceHoldMin) finishLeft = 0f;
            if (finishSlot != current || finishLeft <= 0f || new Vector2(local.x, local.z).magnitude >= moveThreshold || times[current] >= finishUntil - 0.01f) { finishSlot = -1; return false; }
            SetAt(current, Mathf.MoveTowards(times[current], finishUntil, dt), false);
            return true;
        }

        /// <summary>
        /// 일격 사이(서 있는 단계): 방금 친 일격이 줄 파일에서 왔고 다음 일격이 그 줄에 있으면, 서 있기로 돌아가지 않고 줄 파일을 다음 일격을 다 든 자리 쪽으로 이어 튼다.
        /// 다음 일격이 갈려 다른 공격이 오면 그 일격의 드는 단계에서 낱 동작으로 섞여 넘어간다.
        /// </summary>
        bool FlowChain(SkirmishState st, float dt)
        {
            if (flowChain < 0 || chainMoves == null || flowChain >= chains.Length) { flowChain = -1; return false; }
            var ch = chains[flowChain];
            if (ch == null || ch.clip == null || st.gruntLine != ch.line || st.gruntBeat != flowBeat + 1 || flowBeat + 1 >= ch.beats.Length) { flowChain = -1; return false; }
            // 자리를 잡으려고 걷고 있으면 걷는다(다음 일격의 드는 단계에서 줄 파일로 섞여 돌아온다).
            var local = Quaternion.Inverse(transform.rotation) * velocity;
            if (new Vector2(local.x, local.z).magnitude >= moveThreshold) { flowChain = -1; return false; }
            int i = SlotOf(ch.clip);
            if (current != i) { flowChain = -1; return false; }
            float length = Mathf.Max(0.01f, ch.clip.length);
            var next = ch.beats[flowBeat + 1];
            // 거두는 움직임을 다 틀었는데(다음 일격의 드는 자리) 서 있을 시간이 길게 남았으면 서 있기로 돌아간다. 박자를 쉬는 자리나 끝이 갈리는 자리라
            // 다음 공격이 줄 파일의 것이 아닐 수 있다: 난무의 넷째 뒤 1.1초 동안 모아 베기를 들다가 회전 베기로 바뀌었고, 그 사이 아래팔이 한 틱에 150도 뒤집혔다(2026-12-11).
            // 서 있기로는 시작 자세에서 첫 일격으로 갈 때처럼 천천히 옮긴다(0.4초로는 팔꿈치가 거꾸로 꺾이고 대검이 정강이를 지나갔다).
            if (times[i] >= length * next.start - 0.02f && st.gruntTimer > flowRelaxSeconds) { flowChain = -1; blendOverride = blendStance; return false; }
            float rejoin = ChainRejoin(ch.beats[flowBeat], next, times[i] / length);
            if (rejoin >= 0f) { Rejoin(flowChain, rejoin); i = SlotOf(ch.clip); }
            SetAt(i, Mathf.MoveTowards(times[i], length * next.ready, dt * chainFlow), false);
            return true;
        }

        void SetAt(int i, float seconds, bool loop)
        {
            current = i;
            float length = Mathf.Max(0.01f, clips[i].length);
            times[i] = loop ? Mathf.Repeat(seconds, length) : Mathf.Clamp(seconds, 0f, length - 0.001f);
        }

        /// <summary>이번 프레임의 싸움 상태를 동작으로 옮긴다. 화면을 그리는 쪽이 매번 부른다.</summary>
        public void Show(SkirmishState st, SkirmishSettings s, float dt)
        {
            if (!Ready) return;
            Build();
            var step = st.gruntStep;
            bool dead = step == GruntStep.Dead;
            bool finale = !dead && st.finale != FinaleStep.None;
            loopTime += dt;
            showDt = dt;
            // 보스가 실제로 움직이는 빠르기(몸 기준: z = 앞, x = 오른쪽).
            TrackFeet();
            bool resetMotion = hasLastPosition && (st.gruntPosition - lastPosition).sqrMagnitude > feet.jumpDistance * feet.jumpDistance;
            if (hasLastPosition && dt > 0f)
            {
                var now = (st.gruntPosition - lastPosition) / dt;
                // 장면이 바뀌며 순간 이동한 것은 걸음이 아니다.
                if (now.sqrMagnitude > 60f * 60f) { now = Vector3.zero; velocity = Vector3.zero; }
                rawSpeed = new Vector2(now.x, now.z).magnitude;
                velocity = Vector3.Lerp(velocity, now, Mathf.Clamp01(dt * 12f));
            }
            lastPosition = st.gruntPosition; hasLastPosition = true;
            // 몸이 도는 빠르기(도/초, 오른쪽이 +). 화면 쪽이 이 함수를 부르기 전에 보스를 로봇 쪽으로 돌려 둔다.
            float yaw = transform.eulerAngles.y;
            if (hasLastYaw && dt > 0f) yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, Mathf.Clamp01(dt * 8f));
            lastYaw = yaw; hasLastYaw = true;
            // 틈에 맞았는지: 튕겨난 동안에는 들어간 피해가 체력에 바로 보인다.
            bool struck = lastHp > 0f && st.gruntHp < lastHp - 0.01f;
            lastHp = st.gruntHp;
            MoveRate = 0f;
            rushRunning = false;
            if (step != lastStep) { if (step == GruntStep.Stagger) { staggerTime = 0f; hitClip = null; hitAge = 0f; flinchAge = -1f; kneelTime = 0f; parry = null; staggerTotal = Mathf.Max(0.1f, st.gruntTimer); } if (step == GruntStep.Recover) { recoverTime = 0f; recoverTotal = Mathf.Max(0.1f, st.gruntTimer); } if (step == GruntStep.Hold) holdTime = 0f; if (step == GruntStep.Rise) { strikeShown = -1f; strikeTouch = TouchKind.None; strikeTouchAt = -1f; parried = false; whiffed = false; parry = null; strikeSweep = Vector3.zero; } }
            kneeling = step == GruntStep.Stagger && st.gruntBroken && kneel != null && !dead;
            var breaker = (BreakerStage)st.gruntBreaker;
            lookTarget = st.mech + Vector3.up * lookHeight;
            lookOn = !dead && !kneeling && !(finale && st.finale == FinaleStep.Blow);
            // 힘겨루기가 끝나면(검이 부러지는 때) 맞댄 대검을 끝까지 내리친다.
            if (lastBreaker == BreakerStage.Clash && breaker == BreakerStage.None) { afterClash = true; breakTime = 0f; breakRamp = 0f; }
            // 땅에 박은 대검을 뽑아 일어서는 동안(서 있기를 거쳐 다음 공격으로 가도)은 넘어가기를 천천히 한다.
            if (step != GruntStep.Recover && afterClash) { afterClash = false; clashRiseLeft = blendRise; }
            clashRiseLeft = Mathf.Max(0f, clashRiseLeft - dt);
            playerAt = st.mech;
            meetOn = breaker == BreakerStage.Clash && !dead;
            passOn = afterClash && step == GruntStep.Recover;
            bindWatch = breaker == BreakerStage.Slam && step == GruntStep.Strike && breakSlot >= 0 && !dead;
            // 왼팔 포: 열만큼 달아오르고, 터지면 휘청이고, 새 판이면 다시 붙인다.
            if (!cannonLooked)
            {
                cannonLooked = true;
                foreach (var t in animator.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") cannonMount = t;
                leftUpperArm = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            }
            if (!st.gruntCannonBroken && cannonLoose) ReattachCannon();
            if (st.gruntCannonBroken && !lastCannonBroken && step == GruntStep.Stagger) { burstHitting = true; burstTime = 0f; burstRate = burstHitSpeed; }
            if (step != GruntStep.Stagger) burstHitting = false;
            PaintCannon(st.gruntCannonHeat, st.gruntCannonBroken);
            FlyCannon(dt);
            lastCannonBroken = st.gruntCannonBroken;
            if (!dead && st.finale != FinaleStep.Blow) deathTime = 0f;
            if (dt <= 0f || resetMotion) { hasGaze = hasCollarGaze = false; armHistory = false; swordArmTime = loopTime - dt; }
            DrivesArms = true;
            bool rising = step == GruntStep.Rise || step == GruntStep.Hold || (!dead && st.finale != FinaleStep.None);
            if (!rising) riseClip = -1;

            var move = For(st.gruntAttack, step, st.gruntSide, st.gruntImpactIn, s.singlePlayer);
            // 줄 파일: 지금 일격이 그 줄의 표와 같으면 줄 파일의 토막을 튼다(규칙의 단계에 맞춰 트는 것은 낱 동작과 같다).
            int chainAt = -1, chainBeat = -1;
            bool striking = step == GruntStep.Rise || step == GruntStep.Hold || step == GruntStep.Strike || step == GruntStep.Recover;
            if (striking && !dead && !finale && breaker == BreakerStage.None && chainMoves != null
                && PickChainBeat(chains, st.gruntLine, st.gruntBeat, st.gruntAttack, out chainAt, out chainBeat) && chainMoves[chainAt][chainBeat] != null)
                move = chainMoves[chainAt][chainBeat];
            else chainAt = -1;
            // 팔을 맞대는 동안이나 타격 중에는 원래 궤적을 보존한다.
            // 쓰러질 때는 비틀거리는 앞부분만 늦춘다. 넘어지면서 손이 바닥에 닿을 때는 원본을 따른다.
            float desiredLag = (dead || finale && st.finale == FinaleStep.Blow) && death != null && deathTime < death.length * 0.23f ? 0.075f
                : step == GruntStep.Recover && (st.gruntAttack == GruntAttack.BigSlam ||
                    st.gruntAttack == GruntAttack.Sweep || st.gruntAttack == GruntAttack.Slide || st.gruntAttack == GruntAttack.Rush) ? 0.055f : 0f;
            // 거두기에서 대기로 바뀔 때 남은 각도를 한 장에 따라잡지 않는다.
            armLag = !armHistory || step == GruntStep.Strike ? desiredLag : Mathf.Max(desiredLag, armLag - dt * 0.25f);
            if ((!striking && step != GruntStep.Idle) || dead || finale || breaker != BreakerStage.None) flowChain = -1;
            // 막 전환의 큰 내려베기: 예고(드는 단계 + 버티는 단계, 1.4초쯤)가 길어 그동안 머리 위에 버티는 구간의 끝(holdUntil)까지 들어 둔다.
            // 다 든 자리(ready)에서 멈춰 두었더니 남은 0.35를 내려치는 0.9초에 k²로 몰아 끝에서 원래 빠르기의 3.7배가 되어 칼끝이 한 틱에 25m 튀었다(2026-12-13).
            bool breakSlamming = breaker == BreakerStage.Slam && breakSlot >= 0 && !dead && move != null && move.Has && move.holdUntil > move.ready;
            float raiseTo = move != null ? (breakSlamming ? move.holdUntil : move.ready) : 0f;
            // 왼팔 포: 드는 동안, 쏜 뒤, 다음 발 사이까지 한 동작으로 이어 간다(공격 하나하나의 단계로 끊으면 발마다 팔이 내려갔다 올라온다).
            if (!cannonLooked)
            {
                cannonLooked = true;
                foreach (var t in animator.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") cannonMount = t;
                leftUpperArm = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            }
            bool telegraphing = step == GruntStep.Rise || step == GruntStep.Hold || step == GruntStep.Strike;
            bool cannonUp = !dead && !finale && st.gruntAiming && GruntDuel.IsShot(st.gruntAttack) && cannon.Has;
            if (cannonUp)
            {
                // 모아 쏘기는 전용 동작이 있으면 그것으로(2026-12-10, MS_cannon_charged3). 한 발에서 모아 쏘기로 넘어가면 다시 겨눈다.
                bool charged = st.gruntAttack == GruntAttack.ChargedShot && chargedCannon.Has;
                var gun = charged ? chargedCannon : cannon;
                float length = gun.clip.length;
                if (!cannonWasUp || gun.clip != cannonClipNow)
                {
                    cannonTime = length * gun.start; cannonRaise = 0f; cannonFired = false; cannonCatch = false; cannonSlot = charged ? -1 : cannonMain;
                    cannonRaiseSeconds = Mathf.Max(0.4f, (st.gruntImpactIn - s.grunt.strikeSeconds) * (charged ? 0.6f : 0.82f));
                    cannonClipNow = gun.clip;
                }
                // 쏜 순간(내려치는 단계가 끝남): 반동의 처음으로 간다.
                // 모아 쏘기는 한 벌에서 튼다(섞을 다른 벌이 없다): 모으는 동안 반동의 처음에 못 미쳤으면 건너뛰지 않고 남은 구간을 chargedCatchUp배로 빨리 이어 간다.
                // 건너뛰었더니 0.234에서 쏘아 0.275로 한 틱에 넘어가 칼끝이 한 틱 8.7m 튀었다(2026-12-12, 패턴 7). 모으는 시간을 규칙의 남은 시간에 맞추려 했으나
                // 쏘는 단계의 남은 시간이 실제보다 길게(1.5초쯤) 나와 마지막 틱에 몰렸다.
                float recoilStart = length * (charged ? chargedRecoilFrom : recoilFrom);
                if (lastStep == GruntStep.Strike && step != GruntStep.Strike)
                {
                    cannonCatch = charged && cannonTime < recoilStart - 0.01f;
                    if (!cannonCatch) cannonTime = recoilStart;
                    cannonFired = true;
                    if (!charged && cannonAlt >= 0) { cannonSlot = cannonSlot == cannonMain ? cannonAlt : cannonMain; blendOverride = blendShot; }
                }
                if (cannonFired && cannonCatch)
                {
                    cannonTime += dt * chargedCatchUp;
                    if (cannonTime >= recoilStart) { cannonTime = recoilStart; cannonCatch = false; }
                }
                else if (cannonFired)
                    cannonTime = charged ? Mathf.Min(cannonTime + dt, length * chargedRecoilUntil)
                        : Mathf.Min(cannonTime + dt * recoilSpeed * (st.gruntAttack == GruntAttack.ChargedShot ? 0.7f : 1f), length * recoilUntil);
                else
                {
                    cannonRaise += dt;
                    float p = Mathf.Clamp01(cannonRaise / cannonRaiseSeconds);
                    p = p * p * (3f - 2f * p);
                    cannonTime = Mathf.Lerp(length * gun.start, length * gun.ready, p);
                    // 모으는 동안: 다 겨눈 뒤 holdUntil까지 천천히 이어 튼다(겨눈 채 굳지 않게).
                    if (p >= 1f && gun.holdUntil > gun.ready)
                        cannonTime = Mathf.Min(length * gun.ready + (cannonRaise - cannonRaiseSeconds) * gun.holdSpeed, length * gun.holdUntil);
                }
                aimAt = st.gruntAim;
            }
            // 겨누는 동안에는 조준선을 온전히 따라가고, 쏜 뒤의 반동은 동작에 맡긴다.
            aimWant = !cannonUp ? 0f : telegraphing ? 1f : 0.3f;
            cannonWasUp = cannonUp;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            traceAttack = st.gruntAttack;
#endif
            shedPlaying = !dead && !cannonUp && breaker == BreakerStage.Roar && shed != null && cannonMount != null;
            if (dead)
            {
                // 쓰러지는 순간: 무릎 꿇기에서 왔으면 쓰러짐 동작의 무릎 꿇은 지점부터 간다.
                if (lastStep != GruntStep.Dead && death != null) deathTime = Mathf.Max(deathTime, death.length * deathFrom);
                deathTime += dt * deathSpeed;
                Set(death, deathTime, false);
            }
            else if (cannonUp) { if (cannonSlot >= 0) SetAt(cannonSlot, cannonTime, false); else Set(cannonClipNow != null ? cannonClipNow : cannon.clip, cannonTime, false); }
            else if (shedPlaying)
            {
                // 막 전환: 망가진 포를 왼팔로 떨쳐 내던진다(로봇은 포효하지 않는다, 2026-12-05 선우).
                // 던진 뒤에는 동작 속에서 몸을 정면으로 되돌린다(빠르기를 천천히 바꿔 넘어간다).
                if (lastBreaker != BreakerStage.Roar) { shedAt = shed.length * shedFrom; shedRate = shedSpeed; }
                float wantRate = shedAt < shed.length * shedTo ? shedSpeed : shedRecoverSpeed;
                shedRate = Mathf.MoveTowards(shedRate, wantRate, dt * 2f);
                shedAt = Mathf.Min(shedAt + dt * shedRate, shed.length * Mathf.Max(shedTo, shedEnd));
                if (!cannonLoose && shedAt >= shed.length * shedRelease) ReleaseCannon(dt);
                Set(shed, shedAt, false);
            }
            else if (breaker == BreakerStage.Roar && roar != null)
            {
                // 막 전환: 물러난 자리에서 포효한다.
                if (lastBreaker != BreakerStage.Roar) roarTime = 0f;
                roarTime += dt * roarSpeed;
                Set(roar, roarFrom + roarTime, false);
            }
            else if (breaker == BreakerStage.Clash && breakSlot >= 0)
            {
                // 칼끼리 맞대기(2026-12-06): 내려오던 대검이 로봇의 검에 걸린 자리에서 큰 내려베기를 멈추고, 힘으로 눌러 조금씩 내린다.
                // 예전에는 다른 동작(대검을 앞에 대고 미는 것)으로 바꿔 대검이 수평으로 로봇의 손을 찌르는 모양이 되었다.
                if (lastBreaker != BreakerStage.Clash) clashTime = 0f;
                clashTime += dt;
                var m = bigSlam.Has ? bigSlam : slam;
                if (bindHeld < 0f) bindHeld = Mathf.Min(bindAt, m.hit);
                bindLast = bindHeld + Mathf.Min(clashTime * bindCreepSpeed, bindCreep);
                SetAt(breakSlot, m.clip.length * bindLast, false);
            }
            else if (breaker == BreakerStage.Clash && clash != null)
            {
                // 막 전환: 내리찍은 대검을 방패에 대고 민다(큰 내려베기가 없을 때).
                if (lastBreaker != BreakerStage.Clash) clashTime = 0f;
                clashTime += dt * clashSpeed;
                Set(clash, clashTime, true);
            }
            else if (afterClash && step == GruntStep.Recover)
            {
                // 칼끼리 맞대고 밀어붙이다가(2026-12-06 선우) 보스가 힘으로 눌러 이긴다: 맞댄 대검을 그대로 끝까지 내리쳐 땅에 박는다. 그 순간 로봇의 검이 부러진다.
                var m = bigSlam.Has ? bigSlam : slam;
                if (m.Has && breakSlot >= 0)
                {
                    breakRamp = Mathf.MoveTowards(breakRamp, 1f, dt / breakRampSeconds);
                    breakTime += dt * breakSpeed * breakRamp;
                    SetAt(breakSlot, m.clip.length * (bindLast > 0f ? bindLast : Mathf.Min(bindAt, m.hit)) + breakTime, false);
                }
                else Set(idle, loopTime, true);
            }
            else if (finale)
            {
                // 마무리: 대검을 들고(Raise, Catch), 받혀 내려온 채 멈추고(Open), 가슴이 터져 비틀거리고(Together), 일격에 넘어가기 시작한다(Blow).
                // 맞고 물러나며 쓰러질 때(deathOnBlow)는 선 채로 내려치는 동작으로 대검을 방패에 누른다. 큰 내려베기는 땅까지 내리찍고 깊게 웅크려서(엉덩이 12m)
                // 선 자세에서 시작하는 쓰러짐(엉덩이 24m)으로 넘어가는 순간 벌떡 일어섰다(2026-12-05 선우). 방패에 막혔으면 대검은 방패 높이에서 멈추는 것이 맞기도 하다.
                var m = deathOnBlow && slam.Has ? slam : bigSlam.Has ? bigSlam : slam;
                switch (st.finale)
                {
                    case FinaleStep.Raise:
                        Toward(m, m.ready, dt, Mathf.Max(0.1f, s.finaleRaiseSeconds));
                        break;
                    case FinaleStep.Catch:
                        if (s.Exhibition)
                        {
                            Toward(m, m.hit, dt, .95f);
                            break;
                        }
                        // 로봇이 방패를 들 때까지: 머리 위에 든 채 내리치기 직전(버티는 구간의 끝)까지 천천히 끌어 둔다.
                        Toward(m, m.holdUntil > m.ready ? m.holdUntil : m.ready, dt, finaleSlam);
                        break;
                    case FinaleStep.Open:
                        // 방패 위로 내리찍는다. 예전에는 0.25초에 내려와 팔과 대검이 한 틱에 84도 돌았다(2026-12-05 기록). 원래 동작과 비슷한 빠르기로.
                        Toward(m, m.hit, dt, finaleSlam);
                        FinaleStrain(m, dt);
                        break;
                    case FinaleStep.Charge:
                    case FinaleStep.Armed:
                        // 충전을 다시 해도 일어나지 않는다. 방어가 성공한 순간부터 무릎을 꿇고 대기한다.
                        if (lastFinale != FinaleStep.Charge && lastFinale != FinaleStep.Armed) kneelTime = 0f;
                        kneelTime += dt;
                        if (kneel != null)
                        {
                            // 끝까지 주저앉으면 조종석 턱이 가슴을 가린다. 검에 무게를 싣기 시작할 때 버틴다.
                            float braceAt = Mathf.Min(kneel.length, .48f);
                            float age = kneelTime * kneelSpeed;
                            float sample = age < braceAt ? age : braceAt - .012f * (1f - Mathf.Cos((age-braceAt)*4.3f));
                            Set(kneel, Mathf.Max(0f, sample), false);
                        }
                        else Set(stagger, Mathf.Min(kneelTime, (stagger != null ? stagger.length : 1f) * staggerHold), false);
                        break;
                    case FinaleStep.Together:
                        // 로봇이 방패로 대검을 붙들고 있다: 대검이 방패에 눌린 자세를 그대로 둔다(튕겨나는 자세로 바꾸면 땅에 박힌 대검이 한순간에 머리 위로 튀었다).
                        // 그대로 두면 1.3초 동안 아무것도 움직이지 않았다(2026-12-13): 힘을 주어 누르듯 내려친 자리에서 조금 되돌렸다가 다시 누른다(동작 속 자세 사이만 오간다).
                        if (kneel != null)
                        {
                            Toward(m, m.hit, dt, finaleSlam);
                            FinaleStrain(m, dt);
                            break;
                        }
                        staggerTime = st.finale != lastFinale ? 0f : staggerTime + dt;
                        Set(stagger, Mathf.Min(staggerTime, (stagger != null ? stagger.length : 1f) * staggerHold), false);
                        break;
                    default:
                        // 일격: 맞는 순간부터 쓰러짐 동작(맞고 밀려 비틀비틀 물러나다 뒤로 쓰러짐)을 튼다. 쓰러지는 순간(Dead)에도 끊지 않고 이어 간다.
                        if (deathOnBlow && death != null)
                        {
                            deathTime += dt * deathSpeed;
                            Set(death, deathTime, false);
                            break;
                        }
                        // 일격: 대검을 땅에 짚고 주저앉아 버틴다. 쓰러지는 순간(Dead)부터 쓰러짐 동작이 무릎 꿇은 자세에서 이어 간다.
                        if (kneel != null)
                        {
                            if (st.finale != lastFinale) kneelTime = 0f;
                            kneelTime += dt;
                            float down = kneel.length / kneelSpeed;
                            if (kneelTime < down || kneelHold == null) Set(kneel, Mathf.Min(kneelTime * kneelSpeed, kneel.length), false);
                            else Set(kneelHold, (kneelTime - down) * kneelHoldSpeed, true);
                            break;
                        }
                        // 무릎 꿇기 동작이 없으면: 느린 시간이라 천천히 넘어가다가 멈춰 있고, 쓰러지는 순간부터 끝까지 간다.
                        deathTime = Mathf.Min(deathTime + dt * 0.4f, (death != null ? death.length : 1f) * blowHold);
                        Set(death, deathTime, false);
                        break;
                }
            }
            else switch (step)
            {
                case GruntStep.Approach:
                    if (!Feet(dt)) StepInPlace(walk, dt);
                    break;
                case GruntStep.Regroup:
                    if (!Feet(dt)) StepInPlace(walkBack != null ? walkBack : walk, dt);
                    break;
                case GruntStep.Rise:
                    if (move == null || !move.Has) { Arms(); break; }
                    // 대검을 드는 데 걸리는 시간: 규칙의 "드는 단계"(0.4초쯤)가 아니라 예고 전체의 대부분을 쓴다.
                    // 0.4초에 들어 올리고 굳어 있으면 26m짜리 쇳덩이가 깃털처럼 보인다(2026-12-02 기록: 드는 동안 관절이 초당 2000도로 돌았다).
                    if (lastStep != GruntStep.Rise)
                    {
                        // 줄 파일의 일격: 규칙의 드는 단계가 줄 파일 속 드는 움직임의 길이다(GruntSpec.chainTimes). 그 시간에 다 들어 원래 빠르기로 튼다.
                        raiseSeconds = chainAt >= 0 ? Mathf.Max(s.grunt.riseSeconds, st.gruntTimer + dt)
                            : Mathf.Max(s.grunt.riseSeconds, (st.gruntImpactIn - s.grunt.strikeSeconds) * raiseShare);
                        // 처음 보는 패턴은 예고가 길다. 별도 버팀 동작이 없을 때만 남는 시간을
                        // 들어 올리기에 쓴다. 내리치는 박자는 건드리지 않고 끝에 짧게 멈춘다.
                        if (chainAt >= 0 && move.holdUntil <= move.ready)
                        {
                            var beats = chains[chainAt].beats;
                            float liftStart = chainBeat > 0 && beats[chainBeat - 1] != null ? beats[chainBeat - 1].end : move.start;
                            float span = move.ready - liftStart;
                            if (span > 0.001f)
                            {
                                // 들기와 치기는 같은 배율로 재생되므로 현재 막의 속도를 따로 복제하지 않는다.
                                float strike = (move.hit - move.ready) * (st.gruntTimer + dt) / span;
                                float extra = st.gruntImpactIn - st.gruntTimer - strike;
                                if (extra > 0.12f) raiseSeconds += extra - Mathf.Min(0.38f, extra * 0.28f);
                            }
                        }
                        else if (move == hurl)
                            raiseSeconds = Mathf.Max(raiseSeconds, (st.gruntImpactIn - s.grunt.strikeSeconds) * 0.87f);
                        // 회전 베기: 드는 것은 원래 빠르기에 가깝게 하고 남은 예고를 도는 데 쓴다. 예고에 맞춰 천천히 들었더니 도는 구간이 버티는 단계에 다 들지 못해
                        // 남은 한 바퀴(0.9초 분량)를 내려치는 0.32초에 몰아 틀었다(칼끝 한 틱 45m, 골반 한 틱 1m, 2026-12-11).
                        // 드는 단계 안에 다 든다(AN_spin 1~19장은 대검을 든 채 서 있는 장이라 빨리 틀어도 보이지 않는다). 드는 것이 버티는 단계로 넘어가면 한 바퀴를
                        // 0.7초에 몰아 돌아(원래 빠르기의 1.5배) 넣은 걸음이 종종걸음이 됐다(2026-12-11 선우: 돌 때 발이 안 움직이고 빙글빙글 돈다). 버티는 단계(1.1초)를 다 도는 데 쓴다.
                        if (chainAt < 0 && move == sweep && move.holdUntil > move.ready)
                            raiseSeconds = Mathf.Min(raiseSeconds, Mathf.Max(0.05f, st.gruntTimer + dt));
                        // 줄 파일에서 이어 드는데 지금 자리가 앞 일격의 닿는 지점보다 앞이면(닿아서 되돌아갔으면) 이 일격의 토막 시작으로 섞여 건너간다.
                        if (chainAt >= 0 && current == SlotOf(move.clip))
                        {
                            var ch = chains[chainAt];
                            float rejoin = ChainRejoin(chainBeat > 0 ? ch.beats[chainBeat - 1] : null, ch.beats[chainBeat], times[current] / Mathf.Max(0.01f, move.clip.length));
                            if (rejoin >= 0f) Rejoin(chainAt, rejoin);
                        }
                    }
                    Toward(move, raiseTo, dt, Mathf.Max(0.05f, raiseSeconds), chainAt >= 0);
                    heldAt = raiseTo;
                    break;
                case GruntStep.Hold:
                    if (move == null || !move.Has) { Arms(); break; }
                    // 아직 다 들지 못했으면 이어서 든다.
                    if (riseClip == SlotOf(move.clip) && riseTime < raiseSeconds)
                    {
                        Toward(move, raiseTo, dt, Mathf.Max(0.05f, raiseSeconds), chainAt >= 0);
                        heldAt = raiseTo;
                        holdTime = 0f;
                        break;
                    }
                    // 예고가 길면 한 자세로 굳어 보인다. 동작 파일에 버티는 구간이 있으면 그 구간을 천천히 이어 튼다.
                    holdTime += dt;
                    if (move.holdFills && move.holdUntil > move.ready)
                    {
                        // 줄 파일: 동작 속 버티는 구간을 버티는 단계에 맞춰 늘인다. 내려치기는 동작 속 치기 시작하는 자리에서 시작한다.
                        float u = Mathf.Clamp01(holdTime / Mathf.Max(0.05f, holdTime + st.gruntTimer));
                        heldAt = Mathf.Lerp(move.ready, move.holdUntil, u * u * (3f - 2f * u));
                    }
                    else heldAt = move.holdUntil > move.ready
                        ? Mathf.Min(move.ready + holdTime * move.holdSpeed / move.clip.length, move.holdUntil)
                        : move.ready;
                    // 회전 베기: 도는 구간을 버티는 단계가 끝날 때 다 돌게 한다(모자라면 그만큼 빨리 돈다). 남은 것은 마지막 휘두름뿐이라 내려치는 시간에 제 빠르기로 들어간다.
                    if (move == sweep && move.holdUntil > move.ready)
                        heldAt = Mathf.Min(Mathf.Max(heldAt, Mathf.Lerp(move.ready, move.holdUntil, holdTime / Mathf.Max(0.05f, holdTime + st.gruntTimer))), move.holdUntil);
                    // 막 전환의 큰 내려베기는 드는 동안 이미 버티는 구간 끝까지 들었다: 도로 내려오지 않는다.
                    if (breakSlamming) heldAt = Mathf.Max(heldAt, raiseTo);
                    Set(move.clip, move.clip.length * heldAt, false);
                    break;
                case GruntStep.Strike:
                {
                    if (move == null || !move.Has) { Arms(); break; }
                    // 내려치는 구간은 남은 시간으로 직접 잇는다(끝나는 순간이 막기 판정이다).
                    // 규칙의 남은 시간은 1초에 50번만 바뀌고 화면은 60~90번 그려서, 그 값으로 바로 틀면 어떤 프레임은 멈추고 어떤 프레임은 두 배로 간다
                    // (2026-12-02 기록: 내려치는 동안 뼈의 빠르기가 프레임 사이에 초당 4400도씩 튀었다). 화면 프레임의 시간으로 이어 가고, 규칙의 시간에는 조금씩만 맞춘다.
                    // 버티던 지점에서 이어 간다(속임 베기처럼 예고와 베기의 동작이 다르면 그 동작의 예고 지점에서). 내려치기를 시작할 때 한 번만 정한다:
                    // 틱마다 다시 정했더니 모아 돌진에서 모으기 동작(GS_crouching_1)의 버팀 지점 0.999가 찌르기 동작으로 넘어가 둘째 틱부터 다 내뻗은 자리(0.40)에 붙어,
                    // 0.9초 동안 그 자세로 굳어 30m를 미끄러져 갔다(2026-12-12, 패턴 8·10).
                    if (lastStep != GruntStep.Strike)
                    {
                        strikeTotal = Mathf.Max(0.02f, st.gruntTimer); strikeTime = 0f;
                        strikeStartAt = SlotOf(move.clip) == current ? Mathf.Clamp(heldAt, move.ready, move.hit) : move.ready;
                    }
                    else strikeTime += dt;
                    float byRule = strikeTotal - st.gruntTimer;
                    if (Application.isPlaying) strikeTime = Mathf.Lerp(strikeTime, byRule, 0.08f); else strikeTime = byRule;
                    // 첫 틱부터 한 틱만큼 나아간다(시간을 한 틱 당겨 잰다): 0에서 시작하면 버티는 단계의 마지막 자리에 한 틱 멈췄다가 갔다(패턴 1·6, 2026-12-13 멈칫).
                    float k = Mathf.Clamp01((strikeTime + dt) / (strikeTotal + dt));
                    float from = Mathf.Clamp(strikeStartAt, move.ready, move.hit);
                    // 모아 돌진(2026-12-12 선우: 발도 안 움직이고 칼 쥐는 것도 어색하다): 나아가는 앞 몫(rushRunShare)은 앞으로 달리기를 몸이 가는 빠르기에 맞춰 틀고
                    // (대검은 달리기 동작이 든 대로), 남은 몫에 찌르기 동작의 내디디기(holdUntil)부터 다 내뻗기(hit)까지를 튼다.
                    if (move == rush && rushRunShare > 0f && run != null && chainAt < 0)
                    {
                        if (k < rushRunShare)
                        {
                            rushRunning = true;
                            var flat = velocity; flat.y = 0f;
                            MoveRate = Mathf.Clamp(flat.magnitude / Mathf.Max(0.01f, runSpeed * humanScale), 0.25f, 1.6f);
                            movePhase += dt * MoveRate / Mathf.Max(0.01f, run.length);
                            // 낮게 웅크린 자세에서 박차고 일어서며 달리기로 넘어가는 섞기는 길게(기본 섞기로는 골반이 한 틱에 1.4m 솟았다).
                            if (ShownClip == rushCharge.clip) blendOverride = 0.4f;
                            Set(run, Mathf.Repeat(movePhase, 1f) * run.length, true);
                            strikeClip = null;
                            break;
                        }
                        from = Mathf.Max(from, move.holdUntil);
                        k = Mathf.Clamp01((k - rushRunShare) / Mathf.Max(0.01f, 1f - rushRunShare));
                        // 달리던 자세에서 찌르기로 넘어가는 섞기는 조금 길게(달리던 다리가 내디디기로 이어지게).
                        if (ShownClip == run) blendOverride = 0.25f;
                    }
                    // 줄 파일의 일격이면 그 뒤 서 있는 단계에서 다음 일격으로 이어 튼다.
                    if (chainAt >= 0) { flowChain = chainAt; flowBeat = chainBeat; } else flowChain = -1;
                    // 낱 동작은 점점 빨라지게(k²), 줄 파일은 그 속에 빨라지는 움직임이 이미 있으므로 고르게 튼다.
                    // 회전 베기(낱 동작)는 고르게: 동작 파일이 이미 빨라지며 돌고(2026-12-11), 버티는 단계 끝의 빠르기를 이어 받는다. k²로 틀면 0에서 다시 출발해 멈칫한다.
                    // 땅 울림(발 구르기)도 고르게: 동작 속 발이 이미 빨라지며 내리밟는다. k²로 틀었더니 빠른 둘째 발 구르기에서 디디기 직전 한 틱에 발이 9m, 골반이 1.7m 튀었다(2026-12-12).
                    // 뛰어 내려찍기(뛰기 + 내려치기를 이은 동작, 2026-12-12)도 고르게: 뜨고 떨어지는 빠르기가 동작에 들어 있다.
                    // 모아 돌진의 찌르기(달린 뒤 남은 몫)도 고르게: 남은 0.36초에 0.68초 분량을 k²로 몰았더니 끝에서 골반이 한 틱에 1.4m 내려앉았다(2026-12-12).
                    float at = Mathf.Lerp(from, move.hit, chainAt >= 0 || move == sweep && move.holdUntil > move.ready || move == quake || move.even || move == rush && rushRunShare > 0f && run != null ? k : k * k);
                    // 막 전환의 두 손 내리찍기: 로봇의 검에 걸리면 그 자리에서, 아니면 bindAt에서 멈춘다(그 뒤 힘겨루기).
                    if (bindWatch)
                    {
                        if (lastStep != GruntStep.Strike) { bindCaught = false; bindPrevValid = false; bindHeld = -1f; }
                        // 버티는 구간 끝에서 내려치므로 거의 고르게(처음 0.7배, 끝 1.3배): 동작 속 내리찍기가 이미 빨라지며 내려온다.
                        at = Mathf.Lerp(from, Mathf.Max(from, Mathf.Min(move.hit, bindAt)), breakSlamming ? k * (0.7f + 0.3f * k) : k * k);
                        if (bindCaught) at = Mathf.Min(at, bindHeld);
                        bindHeld = at;
                        bindShown = at;
                    }
                    Set(move.clip, move.clip.length * at, false);
                    strikePrevShown = lastStep == GruntStep.Strike && strikeShown >= 0f ? strikeShown : from;
                    strikeShown = at; strikeClip = move.clip; strikeFrom = from; strikeAttack = st.gruntAttack;
                    // 닿음 판정으로 정하는 일격만 닿은 뒤에 튕긴다(막 전환의 두 손 내리찍기는 힘겨루기로 따로 간다).
                    strikeJudged = s.contactRules && GruntDuel.ByContact(st.gruntAttack) && !bindWatch;
                    break;
                }
                case GruntStep.Recover:
                    if (move == null || !move.Has) { Arms(); break; }
                    recoverTime += dt;
                    // 회복이 끝날 때 동작도 끝에 와 있게 한다(남은 구간이 길면 그만큼 빨리 튼다). 주저앉은 채 서 있기로 튀지 않게.
                    // 방패에 막혔다(틈 없이 이어 간다): 칼이 방패를 지나가지 않고 온 길로 튕겼다가 거둬들인다.
                    // 몸에 맞았으면 튕기지 않고 끝까지 휘두른다(2026-12-09 선우: 고심해서 만든 때리는 동작이 칼 하나에 막혀 안 보인다. 적어도 맞을 때는 끝까지 보여야 한다).
                    bool shielded = strikeTouch == TouchKind.Shield && strikeTouchAt >= 0f && strikeClip == move.clip;
                    // 회전 베기는 온 길로 튕겨 든 자리까지 돌아가면 한 바퀴를 거꾸로 되감는다(패턴 5 셋째가 방패에 닿은 뒤 0.9초에 300도, 2026-12-11).
                    // 조금만 되튕긴 뒤(Bounced가 spinBounceSeconds까지만) 그 자리에서 이어 거둔다: 아래 몸에 맞았을 때의 길로 간다.
                    bool spinBack = shielded && strikeAttack == GruntAttack.Sweep;
                    if (shielded && !spinBack)
                    {
                        Set(move.clip, move.clip.length * Bounced(recoverTime, recoverTotal, true), false);
                        break;
                    }
                    float until = Mathf.Max(move.hit, move.end);
                    // 칼이 다 내려오기 전에 로봇에 닿아 판정이 났으면(닿음 판정) 내려오던 자리에서 이어 간다. 치는 자세로 건너뛰지 않는다.
                    float start = strikeClip == move.clip && strikeShown >= 0f ? Mathf.Min(strikeShown, move.hit) : move.hit;
                    float elapsed = recoverTime, recoverLeft = recoverTotal;
                    if (spinBack)
                    {
                        float bounceFor = Mathf.Min(BounceTime, recoverTotal * bounceRoom);
                        if (recoverTime < bounceFor)
                        {
                            Set(move.clip, move.clip.length * Bounced(recoverTime, bounceFor), false);
                            break;
                        }
                        // 튕긴 자리에서 버틴다(다음 일격이나 서 있기로 섞여 넘어간다). 예전에는 그 자리에서 이어 앞으로 휘둘러, 칼이 0.2초 뒤로 갔다가
                        // 서고 다시 한 틱에 4m씩 같은 자리(방패)를 지나 앞으로 갔다(패턴 5 셋째, 2026-12-13 선우: 양옆으로 막 튄다).
                        Set(move.clip, move.clip.length * Bounced(bounceFor, bounceFor), false);
                        break;
                    }
                    float rest = move.clip.length * (until - start);
                    // 줄 파일의 일격: 규칙의 거두는 단계가 줄 파일 속 거두는 움직임의 길이라, 그 시간에 딱 맞춰 튼다(끝이 곧 다음 일격을 드는 움직임의 시작).
                    // 몸에 맞아 판정이 일찍 났으면 남은 내려치기도 거두는 단계에 들어 있다(규칙이 그만큼 늘인다): 그 시간에 맞춰 끝까지 휘두른다.
                    // 막힌 회전 베기는 되튕긴 뒤 제 빠르기보다 느리게 틀지 않는다(남은 것이 짧으면 끝 자세에서 선다).
                    float quick = spinBack ? Mathf.Max(1f, rest / recoverLeft)
                        : chainAt >= 0 || strikeTouch == TouchKind.Body ? rest / Mathf.Max(0.05f, recoverLeft)
                        : s.grunt.recoverSeconds > 0.01f ? Mathf.Max(1f, rest / s.grunt.recoverSeconds) : 1f;
                    // 줄의 마지막 일격과 낱 동작: 거두는 움직임이 길면(팀원 B의 모아 베기는 닿은 뒤 2.1초 동안 깊이 웅크렸다 일어선다) 거두는 단계(1초쯤)에 몰아 틀지 않는다.
                    // 몰아 틀었더니 남은 내려치기가 0.06초, 일어서기가 0.1초에 끝났다(패턴 4, 2026-12-11). recoverMaxRate배까지만 빨리 틀고, 남은 것은 이어지는 서 있는 단계에서 제 빠르기로 마저 튼다.
                    bool lastBeat = chainAt < 0 || chainBeat >= chains[chainAt].beats.Length - 1;
                    if (lastBeat && quick > recoverMaxRate) { quick = recoverMaxRate; finishSlot = SlotOf(move.clip); finishUntil = move.clip.length * until; finishLeft = finishMaxSeconds; }
                    Set(move.clip, Mathf.Min(move.clip.length * start + elapsed * quick, move.clip.length * until), false);
                    break;
                case GruntStep.Stagger:
                    staggerTime += dt;
                    if (kneeling) { Kneel(st, dt, struck); break; }
                    // 포가 터져 휘청인다: 몸을 꺾고 비틀거리다 다시 선다.
                    if (burstHitting && burstHit != null)
                    {
                        // 꺾이고 비틀거리는 몫은 burstHitSpeed로, 다시 서는 몫은 휘청임이 끝날 때 다 서도록(빠르기를 천천히 바꾼다).
                        float left = Mathf.Max(0.05f, staggerTotal - staggerTime);
                        float want = burstTime < burstHit.length * burstHitFast ? burstHitSpeed : Mathf.Clamp((burstHit.length - burstTime) / left, 0.15f, burstHitSpeed);
                        burstRate = Mathf.MoveTowards(burstRate, want, dt * 0.6f);
                        burstTime = Mathf.Min(burstTime + dt * burstRate, burstHit.length);
                        Set(burstHit, burstTime, false);
                        break;
                    }
                    // 헛쳐서 열린 틈: 대검이 땅에 박힌 채 주저앉았다가, 버티며 당기고, 뽑아 일어선다. 맞아도 박힌 대검을 뽑는 동작을 이어 간다.
                    if (whiffed && whiffStuck.Has)
                    {
                        // 회전 베기를 헛치면 돌던 힘으로 칼이 whiffFollow초 더 돌아간 뒤에 박으며 주저앉는다. 앞을 가로지르는 순간 0.35초 만에 주저앉았더니
                        // 칼이 아래로 꺾여 몸 뒤로 넘어가며 털썩 무너지는 것처럼 보였다(2026-12-12 선우: 돌아치다 잠깐 쓰러질 때 어색하다).
                        float follow = strikeAttack == GruntAttack.Sweep && strikeClip != null && strikeShown >= 0f ? Mathf.Min(whiffFollow, staggerTotal * 0.3f) : 0f;
                        if (staggerTime < follow)
                        {
                            Set(strikeClip, Mathf.Min(strikeClip.length, strikeClip.length * strikeShown + staggerTime), false);
                            break;
                        }
                        float u = Mathf.Clamp01((staggerTime - follow) / Mathf.Max(0.1f, staggerTotal - follow));
                        float pull = Mathf.Max(whiffStuck.ready, whiffStuck.holdUntil);
                        // 뽑아 일어서며 손목이 뒤집히기 전까지만 쓰고 이후는 다음 동작과 섞는다.
                        float release = Mathf.Max(pull, Mathf.Min(whiffStuck.end, 0.73f));
                        // 뛰어 내려찍기는 이미 칼이 내려와 있다. 앞쪽의 다시 들어 올리는 구간을 건너뛴다.
                        float catchAt = strikeAttack == GruntAttack.JumpSlam ? whiffStuck.ready : whiffStuck.start;
                        float at = u < 0.15f ? Mathf.Lerp(catchAt, whiffStuck.ready, u / 0.15f)
                            : u < 0.6f ? Mathf.Lerp(whiffStuck.ready, pull, (u - 0.15f) / 0.45f)
                            : Mathf.Lerp(pull, release, Ease((u - 0.6f) / 0.4f));
                        Set(whiffStuck.clip, whiffStuck.clip.length * at, false);
                        blendOverride = follow > 0f ? whiffSweepBlend : whiffBlend;
                        break;
                    }
                    // 튕겨나 있는 동안 검·주먹이 들어가면 서서 맞는 동작을 튼다. 다 틀면 그 끝 자세(선 자세)로 남는다.
                    // 쳐내져 튕겨 나가는 동안(parryKeep)은 끊지 않고, 하던 맞는 동작은 hitRestart초 넘게 튼 뒤에만 새로 튼다(2026-12-12).
                    hitAge += dt;
                    bool parryOpening = parried && staggerTime < parryKeep;
                    if (struck && hitStand != null && hitStand.Length > 0 && !parryOpening && (hitClip == null || hitAge >= hitRestart))
                    {
                        var next = hitStand[hitCount++ % hitStand.Length];
                        if (next != null) { hitClip = next; hitTime = 0f; hitAge = 0f; }
                    }
                    if (hitClip != null)
                    {
                        hitTime += dt * ReactionSpeed(st);
                        Set(hitClip, hitTime, false);
                        blendOverride = hitBlend;
                        break;
                    }
                    // 막혔다·쳐내졌다: 닿은 자리에서 칼이 온 길로 튕긴 뒤에 튕겨나는 동작으로 넘어간다(넘어가는 동안 칼이 방패를 지나가지 않게).
                    // 쳐내졌으면 들어오던 대검의 반대쪽으로 튕겨 나가는 동작을 고른다(큰 튕김은 그 동작이 하고, 온 길로 튕기는 것은 짧게).
                    if (parried && parry == null && strikeClip != null)
                    {
                        parry = PickParry(parries, strikeSweep, parryCount++, parryNear);
#if UNITY_EDITOR
                        if (!string.IsNullOrEmpty(ForceParry) && parries != null)
                            foreach (var p in parries) if (p != null && p.clip != null && p.clip.name.Contains(ForceParry)) parry = p;
#endif
                    }
                    float bounced = strikeTouch != TouchKind.None && strikeTouchAt >= 0f && strikeClip != null ? BounceTime : 0f;
                    if (staggerTime < bounced)
                    {
                        Set(strikeClip, strikeClip.length * Bounced(staggerTime, bounced), false);
                        break;
                    }
                    if (parry != null)
                    {
                        if (bounced > 0f) blendOverride = parryBlend;
                        float pt = staggerTime - bounced, ptotal = staggerTotal - bounced;
                        // 튕겨 나간 뒤를 다른 동작이 이어 받는다(위로 튕긴 뒤 → 오른쪽 위로 벌어진 채 버티다 되돌아온다).
                        var tail = parry.then >= 0 && parries != null && parry.then < parries.Length ? parries[parry.then] : null;
                        float go = Mathf.Max(0f, parry.open - parry.from) * parry.clip.length;
                        if (tail != null && tail.clip != null && pt >= go && ptotal > go + 0.3f)
                        {
                            blendOverride = parryHandOver;
                            Set(tail.clip, tail.clip.length * ParryTailAt(tail, pt - go, ptotal - go), false);
                            break;
                        }
                        Set(parry.clip, parry.clip.length * ParryAt(parry, pt, ptotal), false);
                        break;
                    }
                    // 방패에 막혀 튕겨났다(쳐내지 않았다): 다른 동작으로 바꾸지 않고, 칼이 온 길로 튕긴 뒤 내려치기를 시작한 자리 쪽으로 천천히 거둔다
                    // (줄 가운데에서 막혔을 때와 같은 길). 튕겨나는 비틀거림(GS_impact_5)을 틀었더니 1.6초 동안 대검이 제 머리와 몸통을 지나가고
                    // 포가 왼허벅지에 박혔다(2026-12-12). 틈이 끝나면 서 있기로 천천히 일어선다(blendRise).
                    if (!parried && strikeTouch == TouchKind.Shield && strikeTouchAt >= 0f && strikeClip != null)
                    {
                        Set(strikeClip, strikeClip.length * Bounced(staggerTime, staggerTotal, true), false);
                        break;
                    }
                    if (bounced > 0f) blendOverride = blendAfterBounce;
                    Set(stagger, Mathf.Min(staggerTime - bounced, (stagger != null ? stagger.length : 1f) * staggerHold), false);
                    break;
                default:
                    // 서 있다가 맞으면 대검으로 막아 낸다. 다시 맞으면 막는 자세를 이어 간다. 들어가고 나오는 것은 천천히(blockBlend, 2026-12-12).
                    if (block != null && lastBlock > 0f && st.gruntBlock <= 0f) blendOverride = blockBlend;
                    if (block != null && st.gruntBlock > 0f)
                    {
                        blockTime = lastBlock <= 0f ? 0f : blockTime + dt * blockSpeed;
                        Set(block, Mathf.Min(blockTime, block.length * blockUntil), false);
                        blendOverride = blockBlend;
                    }
                    else if (step == GruntStep.Idle && FinishSwing(st, dt)) { }
                    else if (step == GruntStep.Idle && FlowChain(st, dt)) { }
                    else if (step == GruntStep.Idle && Stance(st, dt)) { }
                    else if (!Feet(dt)) Set(idle, loopTime, true);
                    break;
            }
            // 시작 자세는 줄을 고른 뒤 서 있는 동안만이다. 줄 안에서는 서 있는 단계가 없을 수 있어 여기서 비운다(같은 자세의 줄이 이어 오면 처음부터 다시 잡는다).
            if (step != GruntStep.Idle) { stanceClip = null; stanceSkip = false; }
            if (step != GruntStep.Idle && step != GruntStep.Recover) finishSlot = -1;
            ApplyTravel(dead || (finale && st.finale == FinaleStep.Blow && deathOnBlow));
            // 발 고정: 걷는 동안, 몸이 뜨는 공격과 찌르기, 쓰러질 때는 풀어 둔다. 발차기는 차는 발만 푼다.
            bool attacking = telegraphing || step == GruntStep.Recover;
            // 뛰기 전에는 양발로 몸을 받치고 공중에서만 푼다. 착지할 때는 먼저 내려온 발부터 디딘다.
            bool jump = attacking && st.gruntAttack == GruntAttack.JumpSlam;
            bool travels = jump && step == GruntStep.Strike || attacking && st.gruntAttack == GruntAttack.Thrust
                           || st.gruntAttack == GruntAttack.Rush && step == GruntStep.Stagger;
            // 마무리의 일격: 쓰러짐 동작으로 섞이는 동안(blendBlow)은 발을 묶어 둔다. 방패에 누르던 내려치기(AN_slam)는 발 IK를 켠 동작이라 섞기가 끝나는 틱에
            // 발 IK가 한 번에 꺼지며 두 발이 한 틱에 6.6m 튀었다(2026-12-13, 일격 순간에 바로 풀어 둔 탓에 보였다). 섞인 뒤에 풀면 그 사이는 발 고정이 잇는다.
            bool blowLoose = finale && st.finale == FinaleStep.Blow && (!deathOnBlow || death == null || deathTime > deathSpeed * blendBlow);
            // 걷는 동안(lockWhileWalking)은 풀지 않는다: 발 고정이 걷기 동작의 걸음을 따른다(FollowSteps).
            bool loose = dead || !lockWhileWalking && (MoveRate > 0f || step == GruntStep.Approach || step == GruntStep.Regroup) || travels || blowLoose;
            // 발차기는 차는 발만 푼다. 걸음을 따르는 구간이 있으면 풀지 않는다: 땅에 있는 동안은 묶어 두고 들릴 때만 따른다
            // (통째로 풀면 서 있기와 동작의 발 너비가 달라 차기 전에 발이 땅을 3.7m 미끄러졌다, 2026-12-11).
            FollowSteps(!loose);
            bool kickFree = attacking && (st.gruntAttack == GruntAttack.Kick || st.gruntAttack == GruntAttack.Quake) && feet.followRight == BossFootLock.Follow.None;
            feet.Want(!loose, !loose && !kickFree);
            // 서 있는 단계(시작 자세를 잡고 버티는 동안, 일격 사이에 서 있기로 돌아가는 동안)와 시작 자세에서 첫 일격으로 넘어가는 동안은
            // 몸을 크게 틀어도(몸을 트는 자세 63도, 줄 파일에서 서 있기로 돌아갈 때 85도) 도는 공격으로 보지 않고 발을 묶어 둔다.
            // 풀었더니 발이 뜨고, 20~30도 기울어 발끝이 땅에 묻힌 채 끌렸다(패턴 4·5·6, 2026-12-11). 많이 틀면 발 고정이 한 발씩 옮겨 디딘다. 걷거나 도는 동안(MoveRate)은 예전대로.
            stanceLeaving = Mathf.Max(0f, stanceLeaving - dt);
            feet.noSpin = (step == GruntStep.Idle && MoveRate <= 0f) || stanceLeaving > 0f;
            // 쳐내지거나 막혀 규칙에 밀려나는 동안(튕겨남)도 발이 몸에서 너무 멀어지면 옮겨 디딘다. 발은 박힌 채 몸만 6m 뒤로 미끄러졌다(2026-12-12).
            // 무릎 꿇기·헛침(대검이 박혀 주저앉음)·포가 터져 휘청임은 동작이 발을 둔다.
            bool pushedBack = step == GruntStep.Stagger && !kneeling && !whiffed && !burstHitting && !dead && !finale;
            feet.tidy = step == GruntStep.Idle && MoveRate <= 0f || pushedBack;
            feet.stray = pushedBack ? pushedStray : 0f;
            // 돌진의 달리기와 찌르기 사이에도 지지발은 땅에 남는다. 돌아서며 벨 때는 발도 함께 돈다.
            feet.charging = st.gruntAttack == GruntAttack.Rush && (step == GruntStep.Strike || step == GruntStep.Recover);
            // 골반을 빠르게 틀었다가 되돌리는 베기는 제자리 회전이 아니다. 잠깐 고정을 풀면
            // 지지발이 동작 속 위치까지 미끄러졌다가 같은 자리에 되돌아온다.
            if (attacking && (st.gruntAttack == GruntAttack.Throw || st.gruntAttack == GruntAttack.Swing ||
                st.gruntAttack == GruntAttack.LowCut || st.gruntAttack == GruntAttack.Backhand || jump)) feet.noSpin = true;
            feet.takingOff = jump && step == GruntStep.Strike;
            feet.landing = jump && step == GruntStep.Recover ||
                whiffed && strikeAttack == GruntAttack.JumpSlam && step == GruntStep.Stagger;
            feet.entering = st.gruntAttack == GruntAttack.Slide && step == GruntStep.Strike && rawSpeed > 0.5f;
            // 돌진에서 들고 있던 왼발을 회전할 때 디딜 위치로 옮긴다. 실제로 디딘 뒤에는 옮기지 않는다.
            feet.turnPlant = st.gruntAttack == GruntAttack.TurnCut && step == GruntStep.Rise && turnCut.Has && ShownClip == turnCut.clip
                ? Mathf.SmoothStep(0f, 1f, Mathf.Sqrt(Mathf.Clamp01(ShownAt / 0.04f))) : 0f;
            if (feet.charging || feet.entering || st.gruntAttack == GruntAttack.TurnCut && attacking)
            {
                feet.followLeft = feet.followRight = BossFootLock.Follow.Absolute;
                feet.walking = true;
                feet.noSpin = true;
                feet.pivot = st.gruntAttack == GruntAttack.TurnCut;
            }
            lastBlock = st.gruntBlock;
            lastStep = step;
            lastFinale = st.finale;

            // 지금 동작으로 부드럽게 넘어간다.
            if (current != shown)
            {
                // 난무의 두 전환에서 두 자세를 곧장 섞으면 팔뚝 장갑이 얼굴을 지나간다.
                // 힘을 싣기 전과 넷째를 거둔 뒤에만 어깨를 돌아가게 한다.
                bool flurry = freeLeftArm && st.gruntLine == BossLine.Flurry && !dead && !finale && breaker == BreakerStage.None;
                bool fromHigh = flurry && chainBeat == 0 && step == GruntStep.Rise && shown >= 0 && clips[shown] == stanceHigh.clip;
                bool toIdle = flurry && st.gruntBeat == 4 && step == GruntStep.Idle && ShownClip == idle && shown >= 0 &&
                    chains != null && Array.Exists(chains, c => c != null && c.line == BossLine.Flurry && c.clip == clips[shown]);
                flurryPeak = fromHigh ? 59f : toIdle ? 70f : 0f;
                // 맞아서 튕겨날 때는 빨리, 주저앉았다가 일어설 때는 천천히, 서 있기와 걷기 사이도 천천히. 그 밖에는 기본값.
                bool intoStagger = step == GruntStep.Stagger && shownStep != GruntStep.Stagger;
                bool outOfStagger = shownStep == GruntStep.Stagger && step != GruntStep.Stagger;
                bool calm = (step == GruntStep.Idle || step == GruntStep.Approach || step == GruntStep.Regroup) && !outOfStagger;
                // 무릎 꿇기는 앞 자세에서 천천히 내려앉는다. 꿇기 → 버티기 → 일어서기와 맞기는 같은 몸 안의 일이라 짧게 잇는다.
                bool kneelInside = kneeling && step == shownStep;
                blendNow = intoStagger ? (kneeling ? blendKneel : blendHit) : kneelInside ? blendHit : outOfStagger ? blendRise : calm ? blendCalm : blend;
                // 일격을 맞는 순간은 빨리(펑), 주저앉는 것은 천천히.
                // 맞고 쓰러지는 동작은 대검을 땅에서 머리 위로 치켜드는 데서 시작해 blendHit(0.1초)으로는 칼끝이 한 틱에 25m 튀었다(2026-12-13): blendBlow로.
                if (finale && st.finale == FinaleStep.Blow) blendNow = deathOnBlow ? blendBlow : kneel != null ? blendKneel : blendNow;
                if (intoStagger && burstHitting) blendNow = blendBurst;
                if (dead && shownStep != GruntStep.Dead) blendNow = blendFall;
                if (breaker != lastBreaker && (breaker == BreakerStage.Roar || breaker == BreakerStage.Clash)) blendNow = blendBreaker;
                // 끝까지 내리치는 것은 무게로 눌러 내리고, 땅에 박은 대검을 뽑아 다음 공격으로 갈 때는 일어서듯 천천히.
                if (afterClash) blendNow = blendBreak;
                else if (clashRiseLeft > 0f) blendNow = Mathf.Max(blendNow, blendRise);
                // 달려와 멈추며 대검을 드는 것은 천천히 넘어간다(달리던 발이 한 번에 서면 튄다).
                if (step == GruntStep.Rise && shownStep == GruntStep.Approach) blendNow = blendCalm;
                // 시작 자세에서 첫 일격으로: 대검을 땅에 끌거나 머리 위로 세운 자세에서 줄의 처음 자세로 천천히 옮긴다.
                if (step == GruntStep.Rise && shown >= 0 && shown < clips.Count && IsStanceClip(clips[shown])) { blendNow = Mathf.Max(blendNow, clips[shown] == stanceTwist.clip ? blendStanceTwist : blendStance); stanceLeaving = blendNow; }
                // 줄의 첫 일격은 앞 자세가 무엇이든(시작 자세를 못 잡았거나 앞 줄을 거두던 자세) 같은 시간으로 천천히 옮긴다.
                // 0.2초로 섞었더니 앞 줄의 모아 베기 끝 자세에서 첫 가로 베기를 들 때 팔꿈치가 거꾸로 꺾이고 대검이 머리를 지나갔다(패턴 4 → 5, 2026-12-11).
                else if (step == GruntStep.Rise && chainAt >= 0 && chainBeat == 0) blendNow = Mathf.Max(blendNow, blendStance);
                if (blendOverride > 0f) blendNow = blendOverride;
                // 막아 내는 자세(몸을 옆으로 63도 튼다)에서 나올 때는 어디로 가든 천천히(막아 내다 바로 무너질 때 0.2초에 61도 돌았다, 2026-12-12).
                if (block != null && shown >= 0 && shown < clips.Count && clips[shown] == block) blendNow = Mathf.Max(blendNow, blockBlend);
                shown = current;
            }
            // 이전 단계를 비교한 다음 기록해야 포를 떨쳐 내는 첫 장에도 blendBreaker가 적용된다.
            lastBreaker = breaker;
            shownStep = step;
            blendOverride = 0f;
            float rate = Application.isPlaying || BlendOutsidePlay ? dt / Mathf.Max(0.01f, blendNow) : 1f;
            float total = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == current ? 1f : 0f, rate);
                // 섞는 양은 천천히 시작해서 천천히 끝난다.
                eased[i] = weights[i] * weights[i] * (3f - 2f * weights[i]);
                total += eased[i];
            }
            // 섞기가 시작하고 끝날 때는 각도와 각속도가 모두 0이다. 도중에 끊겨도 한꺼번에 풀지 않는다.
            float arc = flurryPeak > 0f && current >= 0 ? Mathf.Sin(Mathf.PI * weights[current]) : 0f;
            flurryArc = Mathf.MoveTowards(flurryArc, flurryPeak * arc * arc, dt > 0f ? 360f * dt : 360f);
            leanBack = clearLeft = clearRight = Vector3.zero;
            kneeOpen = leftKneeOpen = 0f;
            waistBalance = braceHead = 0f;
            bool ikNow = false;
            for (int i = 0; i < weights.Length; i++)
            {
                float mixWeight = total > 0f ? eased[i] / total : (i == current ? 1f : 0f);
                if (mixWeight > 0f) AddClearance(i, mixWeight);
                mixer.SetInputWeight(i, mixWeight);
                players[i].SetTime(times[i]);
                if (mixWeight > 0f && footIk != null && i < footIk.Length && footIk[i]) ikNow = true;
            }
            // Foot IK는 섞인 동작 가운데 하나라도 켜져 있으면 한 번에 켜지고, 다 빠지면 한 번에 꺼진다. 그 틱에 들린 발이 건너뛰지 않게 발 고정에 알린다(2026-12-13).
            if (ikNow != footIkOn) feet.Rebase();
            footIkOn = ikNow;
            if (hasFreeArm)
            {
                // 한 손 판: 왼팔이 다른 일을 하지 않는 동안만 빌린 왼팔을 튼다.
                // 막 전환의 물러나기와 달려오기(걷는 동작)도: 빌리지 않으면 걷기 동작의 두 손 자세라 망가진 포가 4초 동안 가슴에 박혀 있었다(2026-12-13).
                bool walkingStage = breaker == BreakerStage.None || breaker == BreakerStage.Retreat || breaker == BreakerStage.Charge;
                // 던진 뒤 원본 팔은 몸을 가로질러 양쪽 허벅지 사이로 파고든다.
                // 포가 손을 떠난 순간부터 나머지 몸은 원본을 따르고 왼팔만 편 자세로 거둔다.
                bool released = shedPlaying && cannonLoose && shedAt >= shed.length * shedRelease;
                bool free = freeLeftArm && !dead && !finale && (released || walkingStage && !LeftArmBusy()) && (death == null || ShownClip != death);
                freeArmWeight = Mathf.MoveTowards(freeArmWeight, free ? 1f : 0f, Application.isPlaying || BlendOutsidePlay ? dt / freeArmBlend : 1f);
                armLayers.SetInputWeight(1, freeArmWeight * freeArmWeight * (3f - 2f * freeArmWeight));
                float from = freeArm.length * freeArmFrom, to = freeArm.length * Mathf.Max(freeArmFrom, freeArmTo);
                armPosePlayers[0].SetTime(to - from > 0.01f ? from + Mathf.PingPong(loopTime, to - from) : from);
                CounterArm(step, move, st.gruntAttack, dt);
                // 포 쏘기·모아 쏘기·구조물 던지기는 맨손으로 만든 동작이라 오른팔이 대검을 엉뚱하게 끌고 다녔다(2026-12-12: 쏘는 동안 칼이 몸 옆으로 날개처럼 뻗고,
                // 연사마다 0.1초에 17m 휘둘리고, 집어 들 때 424도 돎). 그동안은 서 있기의 오른팔을 빌린다. 몸통의 반동은 그대로 받고 팔은 관성으로 늦게 따른다(SwayArms).
                // 모아 돌진의 달리는 몫도: 달리기 동작(GS_run_2)은 대검을 어깨에 걸치고 달려 칼날이 머리 옆을 0.5초 지나갔다(2026-12-12).
                bool holdSword = swordArmHold && !dead && !finale &&
                    (shedPlaying || breaker == BreakerStage.None && (RangedLeftArm() || rushRunning));
                // 돌진에서 찌르기로 넘어갈 때는 빨리 돌려준다(찌르기가 0.36초라 0.5초에 걸쳐 돌려주면 덜 뻗는다).
                if (rushRunning) rushArmHeld = true; else if (swordArmWeight <= 0.001f) rushArmHeld = false;
                float armBlendNow = rushArmHeld && !holdSword ? rushArmBlend : swordArmBlend;
                swordArmWeight = Mathf.MoveTowards(swordArmWeight, holdSword ? 1f : 0f, Application.isPlaying || BlendOutsidePlay ? dt / armBlendNow : 1f);
                armLayers.SetInputWeight(2, swordArmWeight * swordArmWeight * (3f - 2f * swordArmWeight));
                // 겨누는 동안에도 서 있기 동작을 그대로 반복하면 긴 칼끝만 크게 흔들린다.
                if (idle != null)
                {
                    swordArmTime += dt * (holdSword && !rushRunning ? 0.35f : 1f);
                    swordArmPlayer.SetTime(Mathf.Repeat(swordArmTime, idle.length));
                }
            }
            if (!Application.isPlaying)
            {
                graph.Evaluate(0f);
                LockFeet(dt);
                UnrollArms(dt);
                SettleArm(dt);
                SwayArm(dt);
                SwaySwordArm(dt);
                GripHands(dt);
                ClearLeftArm(dt);
                ClearSwordArm(dt);
                ArcEntry();
                MeetBlade(dt);
                HoldNeck();
                ApplyClearance();
                AimCannon(dt);
                TrackShed(dt);
                PlaceSword();
                TraceHits();
            }
        }

        /// <summary>
        /// 보스가 움직이고 있으면 그 방향의 발 동작(앞, 뒤, 왼쪽, 오른쪽)을, 발이 땅에서 미끄러지지 않는 빠르기로 튼다.
        /// 움직이지 않으면 false(서 있는 동작을 쓴다).
        /// </summary>
        /// <summary>
        /// 줄의 시작 자세(<see cref="GruntDuel.StanceOf"/>): 줄을 고른 뒤 첫 일격을 들기 전(gruntBeat 0) 서 있는 동안 그 자세를 잡는다.
        /// 걷거나 돌고 있으면 발 동작이 먼저다(false). 자세 동작이 없는 줄(중단)도 false.
        /// </summary>
        bool IsStanceClip(AnimationClip clip) =>
            clip != null && (clip == stanceLow.clip || clip == stanceHigh.clip || clip == stanceTwist.clip);

        // 준비 시간과 다음 일격 시점은 그대로 두고 동작 안에서 빠르기만 나눈다.
        // x는 경과 시간, y는 클립에서 보여 줄 지점(각 0~1), 기울기는 그 지점의 상대 배속.
        static Keyframe Pace(float x, float y, float rate) => new Keyframe(x, y, rate, rate);

        // AC_stance_high의 손목이 뒤집히는 구간은 길게, 자세를 잡은 뒤 버티는 구간은 짧게.
        static readonly AnimationCurve HighTiming = new AnimationCurve(
            Pace(0f, 0f, 0.55f), Pace(0.128f, 0.135f, 0.94f), Pace(0.262f, 0.236f, 0.68f),
            Pace(0.344f, 0.31f, 0.72f), Pace(0.415f, 0.345f, 0.32f), Pace(0.507f, 0.38f, 0.354f),
            Pace(0.566f, 0.414f, 0.94f), Pace(0.77f, 0.684f, 1.56f), Pace(0.91f, 0.89f, 1.42f), Pace(1f, 1f, 0.4f));

        // AN_break_rise는 골반이 초반에 거의 다 올라간다. 체중을 받으며 무릎을 펴는 데 시간을 더 쓴다.
        static readonly AnimationCurve RiseTiming = new AnimationCurve(
            Pace(0f, 0f, 0.25f), Pace(0.055f, 0.049f, 1.43f), Pace(0.12f, 0.152f, 1f), Pace(0.2f, 0.218f, 0.58f),
            Pace(0.45f, 0.34f, 0.52f), Pace(0.60f, 0.443f, 0.84f), Pace(0.84f, 0.79f, 1.9f), Pace(1f, 1f, 0.25f));

        bool Stance(SkirmishState st, float dt)
        {
            var stance = GruntDuel.StanceOf(st.gruntLine);
            var m = st.gruntBeat != 0 ? null : stance == BossStance.Low ? stanceLow : stance == BossStance.High ? stanceHigh : stance == BossStance.Twist ? stanceTwist : null;
            var local = Quaternion.Inverse(transform.rotation) * velocity;
            if (m == null || !m.Has || new Vector2(local.z, local.x).magnitude >= moveThreshold) { stanceTime = 0f; stanceClip = null; stanceSkip = false; return false; }
            if (stanceSkip) return false;
            // m.start부터 튼다: 시작 자세 동작의 앞부분(칼을 크게 휘두르는 것)을 덜 튼다(2026-12-11 선우: 패턴 초반에 칼을 현란하게 휘두르는 것을 살짝 줄인다).
            float length = m.clip.length, from = length * Mathf.Clamp01(m.start), enter = Mathf.Max(from, length * m.ready);
            if (stanceClip != m.clip)
            {
                // 남은 서 있는 시간에 맞춰 자세를 잡는 빠르기를 정한다: 먼저 첫 장으로 옮겨 가고(stanceSettle), 자세를 잡고, 적어도 stanceHoldMin 버틴다.
                // 옮겨 가는 시간도 남은 시간에 맞춘다(모자라면 0.3초까지 줄인다).
                float settle = Mathf.Clamp((st.gruntTimer - stanceHoldMin) * 0.35f, Mathf.Min(0.3f, stanceSettle), stanceSettle);
                float left = st.gruntTimer - settle - stanceHoldMin, entry = Mathf.Max(0.01f, enter - from), want = Mathf.Max(entry, stanceEnterMin);
                stanceRate = left >= want ? entry / want : entry / Mathf.Max(0.01f, left);
                if (left < want && (left <= 0.01f || stanceRate > stanceMaxRate)) { stanceSkip = true; return false; }
                stanceClip = m.clip; stanceTime = from; stanceSettleLeft = settle;
                // 첫 장으로 옮겨 가는 섞기도 그 시간에 맞춘다(서 있기의 0.4초로 섞었더니 앞 패턴 끝 자세에서 칼이 0.4초에 320도 휙 돌았다, 패턴 6).
                blendOverride = settle;
            }
            if (stanceSettleLeft > 0f) { stanceSettleLeft -= dt; Set(m.clip, from, false); return true; }
            stanceTime = Mathf.Min(stanceTime + dt * (stanceTime < enter ? stanceRate : m.holdSpeed), length * Mathf.Max(m.ready, m.holdUntil));
            float pose = stanceTime;
            if (m == stanceHigh && stanceTime < enter)
                pose = Mathf.Lerp(from, enter, HighTiming.Evaluate(Mathf.InverseLerp(from, enter, stanceTime)));
            Set(m.clip, pose, false);
            return true;
        }

        bool Feet(float dt)
        {
            var local = Quaternion.Inverse(transform.rotation) * velocity;
            float forward = local.z, side = local.x;
            float speed = new Vector2(forward, side).magnitude;
            if (speed < moveThreshold || rawSpeed < moveThreshold * 0.5f && !moving) { running = false; moving = false; moveFor = 0f; return Turn(dt); }
            // 서 있다가 걷기 시작하는 것은 실제로 walkStartSeconds 넘게 움직일 때만이다. 규칙이 거리를 맞추느라 0.14초에 1.2m 당긴 것에도
            // 걷기를 0.3초 틀었다가 서서 발이 한 번 들썩였다(자세 무너짐에서 일어선 직후, 2026-12-12). 빠르게 움직이면 바로 걷는다.
            if (!moving)
            {
                moveFor += dt;
                if (moveFor < walkStartSeconds && speed < walkStartSpeed) return Turn(dt);
                moving = true;
            }
            AnimationClip clip; float natural;
            float slowest = 0.25f;
            if (Mathf.Abs(forward) >= Mathf.Abs(side))
            {
                bool ahead = forward >= 0f;
                clip = ahead ? walk : walkBack; natural = ahead ? walkSpeed : walkBackSpeed;
                // 빠르면 달린다. 키 35m의 몸은 사람의 달리기를 0.2배쯤으로 틀어야 발이 땅에 맞는다(몸이 크면 같은 중력에서 느리게 움직인다).
                // 걸음과 달음 사이에서 깜빡이지 않게 바꾸는 빠르기에 틈을 둔다.
                var fast = ahead ? run : runBack;
                // 뒤로는 뒤로 걷기가 제 빠르기(키 35m에서 초당 18m쯤)를 넘을 때만 달린다. 포를 쏘러 물러날 때(초당 14m) 빠른 뒷걸음을 0.33배로 틀었더니
                // 두 발이 함께 3m씩 뜨는 느린 뜀이 되어 가벼워 보이고 대검이 머리를 뚫었다(2026-12-12, 패턴 7~10).
                float runAt = ahead ? runFrom : Mathf.Max(runFrom, walkBackSpeed * humanScale * 1.15f);
                running = fast != null && Mathf.Abs(forward) > (running ? runAt - 1.5f : runAt);
                if (running) { clip = fast; natural = ahead ? runSpeed : runBackSpeed; slowest = 0.15f; }
            }
            else { running = false; clip = side >= 0f ? strafeRight : strafeLeft; natural = side >= 0f ? strafeRightSpeed : strafeLeftSpeed; }
            if (clip == null) { clip = walk; natural = walkSpeed; }
            if (clip == null) return false;
            MoveRate = Mathf.Clamp(speed / Mathf.Max(0.01f, natural * humanScale), slowest, 1.6f);
            // 발의 박자는 동작 길이에 대한 비율로 이어 간다. 걷기에서 달리기로 바뀌어도 디딘 발이 이어진다.
            movePhase += dt * MoveRate / Mathf.Max(0.01f, clip.length);
            Set(clip, Mathf.Repeat(movePhase, 1f) * clip.length, true);
            return true;
        }

        /// <summary>
        /// 걷는 단계인데 아직 걷지 않을 때(걷기 시작을 기다리는 동안, 아주 느릴 때): 걷기 동작을 발의 박자(movePhase)로 가장 느린 빠르기에 이어 튼다.
        /// 예전에는 loopTime으로 틀어, 걷기 시작하는 틱에 같은 칸의 박자가 발의 박자로 건너뛰었다(같은 칸이라 섞이지도 않는다. 막 전환에서 물러나기 시작할 때
        /// 두 발이 한 틱에 7m 튀었다, 2026-12-13).
        /// </summary>
        void StepInPlace(AnimationClip clip, float dt)
        {
            if (clip == null) { Set(idle, loopTime, true); return; }
            movePhase += dt * 0.25f / Mathf.Max(0.01f, clip.length);
            Set(clip, Mathf.Repeat(movePhase, 1f) * clip.length, true);
        }

        /// <summary>
        /// 마무리에서 방패에 대검을 누르는 동안(내려찍어 닿은 뒤부터 일격 전까지): 내려친 자리에서 조금 되돌렸다가 다시 누른다. Toward로 내려친 자리에 다 온 뒤에만.
        /// 같은 자리에 두면 0.9~1.3초 동안 아무것도 움직이지 않았다(2026-12-13). 동작 속 자세 사이만 오간다.
        /// </summary>
        void FinaleStrain(Move m, float dt)
        {
            if (riseTime < finaleSlam) { strainTime = 0f; return; }
            strainTime += dt;
            int slot = SlotOf(m.clip);
            float strain = finaleStrain * 0.5f * (1f - Mathf.Cos(strainTime * Mathf.PI * 2f / Mathf.Max(0.2f, finaleStrainPeriod)));
            if (slot >= 0 && strain > 0f) Set(m.clip, Mathf.Max(0f, times[slot] - m.clip.length * strain), false);
        }

        /// <summary>서 있는 보스가 로봇 쪽으로 빠르게 돌고 있으면 그쪽의 돌기 동작을 돈 빠르기에 맞춰 튼다. 아니면 false.</summary>
        bool Turn(float dt)
        {
            if (Mathf.Abs(yawRate) < turnFrom) return false;
            bool right = yawRate > 0f;
            var clip = right ? turnRight : turnLeft;
            if (clip == null) return false;
            float natural = right ? turnRightRate : turnLeftRate;
            MoveRate = Mathf.Clamp(Mathf.Abs(yawRate) / Mathf.Max(1f, natural), 0.15f, 1.6f);
            movePhase += dt * MoveRate / Mathf.Max(0.01f, clip.length);
            Set(clip, Mathf.Repeat(movePhase, 1f) * clip.length, true);
            return true;
        }

        // 잽은 짧게 받아 다음 타격으로 연결하고, 강타는 반동의 뒷부분을 오래 보여 준다.
        float ReactionSpeed(SkirmishState st) => hitSpeed * (st.heavyHit ? 0.85f : st.fistChain > 1 ? 1.18f : 1f);

        /// <summary>
        /// 자세가 무너진 틈: 대검을 짚고 무릎을 꿇고, 꿇은 채 버티다가, 틈이 끝날 때 맞춰 일어선다(일어서기를 다 틀면 틈이 끝난다).
        /// 꿇은 동안 맞으면 꿇은 채 맞는 동작을 틀고 다시 버틴다.
        /// </summary>
        void Kneel(SkirmishState st, float dt, bool struck)
        {
            kneelTime += dt;
            float down = kneel.length / kneelSpeed;
            float up = kneelRise != null ? kneelRise.length / kneelRiseSpeed : 0f;
            float left = st.gruntTimer;
            if (kneelRise != null && left <= up && kneelTime > down * 0.5f)
            {
                float progress = Mathf.InverseLerp(up, 0f, left);
                if (kneelHold == null) progress = RiseTiming.Evaluate(progress);
                Set(kneelRise, progress * kneelRise.length, false);
                return;
            }
            if (kneelTime < down) { Set(kneel, kneelTime * kneelSpeed, false); return; }
            if (struck && hitKneel != null) { hitClip = hitKneel; hitTime = 0f; }
            // 꿇기 동작의 끝을 거꾸로 틀었다 다시 틀어 맞은 몸이 들렸다가 내려앉는다(빨리 들리고 천천히 내려앉는다). 같은 동작 안이라 자세가 튀지 않는다.
            // 들렸다 내려앉는 도중에 또 맞으면 지금 들린 만큼에서 다시 들린다(처음부터 다시 틀면 자세가 튄다).
            else if (struck && kneelFlinch > 0f) { flinchFrom = flinchAge >= 0f ? flinchNow : 0f; flinchAge = 0f; }
            if (flinchAge >= 0f)
            {
                flinchAge += dt;
                float u = flinchAge / kneelFlinchSeconds;
                if (u < 1f)
                {
                    // 끝의 정지 자세를 빨리 지나고 몸이 들리는 곳에서 감속한다. 연타는 직전 진행률을 잇는다.
                    flinchNow = u < 0.28f ? Mathf.Lerp(flinchFrom, 1f, Ease(u / 0.28f)) : 1f - Ease((u - 0.28f) / 0.72f);
                    float amount = flinchNow * (2f - flinchNow);
                    Set(kneel, Mathf.Max(0f, kneel.length - kneelFlinch * amount), false);
                    return;
                }
                flinchAge = -1f; flinchNow = 0f;
            }
            if (hitClip != null && hitClip == hitKneel && hitTime < hitClip.length)
            {
                hitTime += dt * ReactionSpeed(st);
                Set(hitClip, hitTime, false);
                return;
            }
            hitClip = null;
            if (kneelHold != null) Set(kneelHold, (kneelTime - down) * kneelHoldSpeed, true);
            else Set(kneel, kneel.length, false);
        }

        /// <summary>이 공격은 온몸 동작이 없다: 몸은 서 있기, 팔과 대검은 BossPuppet.</summary>
        void Arms()
        {
            Set(idle, loopTime, true);
            DrivesArms = false;
        }

        /// <summary>그 동작의 지금 지점에서 target(비율)까지 seconds에 걸쳐 간다. 다른 동작에서 넘어왔으면 처음부터 간다.</summary>
        void Toward(Move move, float target, float dt, float seconds, bool flowing = false)
        {
            int i = SlotOf(move.clip);
            float length = move.clip.length;
            // 새로 드는 것이면(동작이 바뀌었거나 목표가 바뀌었으면) 지금 자리에서 다시 잰다.
            if (riseClip != i || !Mathf.Approximately(riseTarget, target))
            {
                riseClip = i; riseTarget = target; riseTime = 0f;
                riseFrom = current == i ? times[i] : length * move.start;
                riseGoing = flowing && current == i;
                riseLinear = flowing;
            }
            riseTime += dt;
            // 천천히 시작해서 천천히 선다(무거운 몸). 일정한 빠르기로 가다가 뚝 서면 그 순간이 튄다.
            // 줄 파일은 그 속에 천천히 들고 천천히 서는 움직임이 이미 있으므로 고르게 튼다(규칙의 드는 시간이 줄 파일 속 드는 움직임의 길이라 원래 빠르기가 된다).
            float p = Mathf.Clamp01(riseTime / Mathf.Max(0.05f, seconds));
            p = riseLinear ? p : riseGoing ? 1f - (1f - p) * (1f - p) * (1f - p) : p * p * p * (p * (p * 6f - 15f) + 10f);
            Set(move.clip, Mathf.Lerp(riseFrom, length * target, p), false);
        }
        float riseTarget = -1f;
        bool riseGoing, riseLinear;

        void LateUpdate()
        {
            LockFeet(Time.deltaTime);
            // 두 손 쥐기는 칼 맞대기보다 먼저 건다: 맞대기가 상체를 틀면 두 팔과 대검이 함께 돌아 쥔 손이 그대로 남는다.
            UnrollArms(Time.deltaTime);
            SettleArm(Time.deltaTime);
            SwayArm(Time.deltaTime);
            SwaySwordArm(Time.deltaTime);
            GripHands(Time.deltaTime);
            ClearLeftArm(Time.deltaTime);
            ClearSwordArm(Time.deltaTime);
            ArcEntry();
            MeetBlade(Time.deltaTime);
            HoldNeck();
            ApplyClearance();
            AimCannon(Time.deltaTime);
            TrackShed(Time.deltaTime);
            PlaceSword();
            TraceHits();
            Trace();
        }

        [Header("두 손 쥐기 (검도처럼 오른손은 날밑 쪽, 왼손은 자루 끝 쪽. 대검을 가슴 위로 들었을 때만, 2026-12-10 선우)")]
        [Tooltip("대검을 가슴 위로 들었을 때 두 손으로 쥔다. 보스는 어깨가 사람의 두 배로 넓고 가슴이 어깨 관절보다 앞으로 크게 나와 있어, 팔(11.3m)로는 허리 높이에서 두 손을 몸 앞에 모을 수 없다(2026-12-10 BossMotionGrip으로 잼: 왼손을 자루로 끌어오면 왼팔이 곧게 펴져 가슴을 뚫었다). 그래서 자루를 몸 한가운데로 옮겨 두 팔을 함께 맞추되, 두 팔과 포가 동작 그대로일 때보다 몸에 더 들어가지 않는 만큼만 쥔다. 그 밖에는 한 손(동작 그대로).")]
        public bool twoHanded = true;

        [Header("한 손 (2026-12-10 선우: 두 손이 애매하니 한 손 판도 본다)")]
        [Tooltip("켜면 대검은 오른손만 쥐고(두 손 쥐기를 하지 않는다), 왼팔은 동작 파일 대신 freeArm 동작의 왼팔(옆으로 편하게 늘어뜨린 팔)을 튼다. 근접 동작 파일들은 원본이 두 손으로 쥐는 Mixamo 대검 동작이라 그대로 두면 왼손이 자루 근처를 맴돈다. 왼팔이 다른 일(포 겨누기와 쏘기, 던지기, 포 떨쳐 내기, 포 과부하, 포효)을 할 때와 막 전환, 마무리, 쓰러질 때는 동작 그대로.")]
        public bool freeLeftArm;
        [Tooltip("왼팔을 빌려 올 동작. 자세를 짓지 않고 있는 동작의 왼팔만 덮어 튼다.")] public AnimationClip freeArm;
        [Range(0f, 1f), Tooltip("빌려 오는 구간(비율). 이 사이를 오가고, 둘이 같으면 그 자세에 둔다. MS_pommel의 10장(0.15)은 팔꿈치를 80도쯤 굽혀 손이 허리 앞에 있고 포구가 앞을 약간 아래로 보는 자세다. " +
                 "GS_idle_5의 33장(팔꿈치 19도, 포구가 바로 아래)에 두었던 판은 처음부터 끝까지 팔이 축 늘어져 보였다(2026-12-11 선우). 33~177장을 오가던 첫 판은 왼손이 엉덩이보다 4~6m 뒤로 갔다(2026-12-10 선우).")]
        public float freeArmFrom = 0.15f, freeArmTo = 0.15f;
        [Min(0.01f), Tooltip("왼팔이 원본과 빌린 팔 사이를 오가는 데 걸리는 시간(초).")] public float freeArmBlend = 0.4f;
        [Tooltip("왼팔이 포를 쏘거나 던지는 동안(맨손으로 만든 동작) 대검 든 오른팔은 서 있기 동작(idle)의 오른팔을 튼다(2026-12-12). 한 손 판(freeArm)이 있을 때만.")]
        public bool swordArmHold = true;
        [Min(0.01f), Tooltip("오른팔이 원본과 서 있기의 팔 사이를 오가는 데 걸리는 시간(초).")] public float swordArmBlend = 0.5f;
        [Min(0.01f), Tooltip("모아 돌진에서 달리다 찌르기로 넘어갈 때 오른팔을 원본으로 돌려주는 시간(초).")] public float rushArmBlend = 0.2f;
        bool rushArmHeld;
        AnimationClipPlayable swordArmPlayer;
        float swordArmTime;
        float swordArmWeight;
        /// <summary>오른팔을 서 있기에서 빌려 온 정도(0~1, 확인용).</summary>
        public float SwordArmWeight => swordArmWeight;

        /// <summary>한 손 판의 왼팔이 박자의 한 단계에서 빌려 오는 자세.</summary>
        [Serializable]
        public class ArmPose
        {
            [Tooltip("왼팔을 빌려 올 동작.")] public AnimationClip clip;
            [Range(0f, 1f), Tooltip("빌려 오는 구간(비율). 그 단계가 나아가는 만큼 from에서 to로 튼다.")] public float from, to;
            [Range(0f, 1f), Tooltip("얼마나 그 자세로 가는가(1 = 다, 나머지는 대기 자세). 포가 무거우니 사람보다 덜.")] public float weight = 1f;
            public bool Has => clip != null;
        }

        /// <summary>일격이 나갈 때 왼팔이 하는 일.</summary>
        public enum ArmCounter : byte { None, Reach, Tuck, Pull }

        [Tooltip("한 손 판의 왼팔을 박자마다 검과 반대로 움직인다(2026-12-11 선우와 정함). 한 손으로 검을 쓸 때 다른 팔은 늘어뜨리지 않고 균형을 잡는다: " +
                 "검을 들거나 뒤로 뺄 때는 앞으로 내밀고(armReach), 가로 베기가 나갈 때는 칼이 지나갈 가슴 앞을 비켜 가슴 옆으로 접어 당기고(armTuck), " +
                 "내려치기·반대쪽 가로 베기·찌르기가 나갈 때는 엉덩이 옆·뒤로 당겨 내리고(armPull), 거두는 동안 대기 자세(freeArm)로 돌아온다. 자세는 짓지 않고 있는 동작의 왼팔을 빌린다.")]
        public bool armCounter = true;
        [Tooltip("검을 들거나 뒤로 뺄 때, 발차기 때 왼팔을 앞으로 내미는 자세.")] public ArmPose armReach = new ArmPose();
        [Tooltip("가로 베기가 나갈 때 가슴 옆으로 접어 당기는 자세.")] public ArmPose armTuck = new ArmPose();
        [Tooltip("내려치기, 반대쪽 가로 베기, 찌르기가 나갈 때 엉덩이 옆·뒤로 당겨 내리는 자세.")] public ArmPose armPull = new ArmPose();
        [Range(0f, 1f), Tooltip("검을 드는 동안 앞으로 내미는 정도(armReach의 몇 할). 발차기는 다 내민다.")] public float armWindup = 0.5f;
        [Min(0.1f), Tooltip("왼팔 자세의 무게가 바뀌는 가장 큰 빠르기(1/초). 줄 파일이 다음 토막으로 건너뛸 때 팔이 튀지 않게.")] public float armPoseRate = 6f;
        AnimationMixerPlayable armPoseMixer;
        AnimationClipPlayable[] armPosePlayers;
        float armReachW, armTuckW, armPullW, armStrikeHeld, armStrikeAtHeld;
        /// <summary>그 틱에 빌린 자세의 무게(내밂, 접음, 당김). 찍기 도구가 적는다.</summary>
        public float ArmReachWeight => armReachW;
        public float ArmTuckWeight => armTuckW;
        public float ArmPullWeight => armPullW;

        /// <summary>일격이 나갈 때 왼팔이 하는 일. 앞손으로 크게 휘두르는 가로 베기(로봇의 왼쪽에서 오는 것)는 접고, 위에서 내려오거나 반대쪽에서 오거나 찌르는 것은 당기고, 발차기는 내민다.</summary>
        public static ArmCounter CounterOf(GruntAttack attack)
        {
            switch (attack)
            {
                case GruntAttack.Swing: case GruntAttack.Sweep: case GruntAttack.Slide: case GruntAttack.LowCut: case GruntAttack.Feint:
                    return ArmCounter.Tuck;
                case GruntAttack.Slam: case GruntAttack.BigSlam: case GruntAttack.JumpSlam: case GruntAttack.Thrust: case GruntAttack.Rush:
                case GruntAttack.Backhand: case GruntAttack.TurnCut:
                    return ArmCounter.Pull;
                case GruntAttack.Kick:
                    return ArmCounter.Reach;
                default:
                    return ArmCounter.None;
            }
        }

        /// <summary>
        /// 일격의 토막 안 자리(u, 동작 길이에 대한 비율)에서 왼팔의 단계: 드는 동안(start → ready) 앞으로 내밀어 가고(windup), 든 채 버티는 동안은 그대로,
        /// 나가는 동안(strikeFrom → hit) 내민 팔을 거두며 접거나 당기고(strike), 거두는 동안(hit → end) 대기 자세로 풀린다. 넘어가는 양은 천천히 시작해서 천천히 끝난다.
        /// windupProgress, strikeProgress는 빌린 구간을 어디까지 틀지(0~1).
        /// </summary>
        public static void CounterPhase(float u, float start, float ready, float strikeFrom, float hit, float end,
            out float windup, out float strike, out float windupProgress, out float strikeProgress)
        {
            windup = strike = windupProgress = strikeProgress = 0f;
            strikeFrom = Mathf.Clamp(strikeFrom, ready, hit);
            if (u < start) return;
            if (u < ready) { windup = windupProgress = Smooth01((u - start) / Mathf.Max(1e-4f, ready - start)); return; }
            windupProgress = 1f;
            if (u < strikeFrom) { windup = 1f; return; }
            if (u < hit)
            {
                float p = Smooth01((u - strikeFrom) / Mathf.Max(1e-4f, hit - strikeFrom));
                windup = 1f - p; strike = strikeProgress = p;
                return;
            }
            strikeProgress = 1f;
            strike = 1f - Smooth01((u - hit) / Mathf.Max(1e-4f, end - hit));
        }

        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        [Tooltip("빌린 왼팔에 관성을 준다(선우: 총 있는 손이 자연스러운 반동으로). 자세를 짓지 않는다: 어깨에 매달린 위팔이 몸통이 돌거나 어깨가 흔들릴 때 조금 늦게 따라가고, 한 번 넘쳤다가 동작의 자리로 돌아온다(용수철과 마찰).")]
        public bool armSway = true;
        [Min(0.1f), Tooltip("되돌아오는 세기(1/초²). 클수록 빨리 따라간다. 50이면 한 번 흔들리는 데 0.9초쯤.")] public float armSwayStiffness = 50f;
        [Min(0f), Tooltip("마찰(1/초). 몸통에 대한 팔의 빠르기에 걸린다(관절의 마찰): 몸통이 일정하게 돌면 팔도 같이 돌고, 돌기 시작하거나 멈출 때만 늦거나 넘친다. 8이면 한 번쯤 넘쳤다가 선다. 마찰을 땅에 대한 빠르기에 걸었던 첫 판은 대검을 들고 휘두르는 내내(팔 방향이 초당 100~270도로 돎) 팔이 한도까지 처져 있었다(2026-12-10 찍기).")] public float armSwayDamping = 8f;
        [Range(0f, 2f), Tooltip("어깨가 움직일 때(몸이 흔들리거나 대검이 막혀 멈출 때) 팔이 남는 정도. 0이면 몸통이 도는 것에만 늦는다.")] public float armSwayCarry = 0.4f;
        [Range(0f, 60f), Tooltip("동작의 자리에서 벗어날 수 있는 가장 큰 각도(도). 팔이 몸이나 다리로 들어가지 않게.")] public float armSwayMax = 25f;
        Vector3 swayDir, swayVel, swayShoulder, swayShoulderVel, swayTarget;
        bool swayReady;
        /// <summary>왼팔이 관성으로 동작의 자리에서 벗어난 각도(도, 그 틱). 찍기 도구가 잰다.</summary>
        public float ArmSwayAngle { get; private set; }
        /// <summary>그 틱에 팔을 민 것: 어깨 가속에서 온 몫과 용수철이 당긴 몫(1/초², 찍기 도구의 기록용).</summary>
        public float ArmSwayCarryPush { get; private set; }
        public float ArmSwayTargetTurn { get; private set; }
        AnimationLayerMixerPlayable armLayers;
        bool hasFreeArm;
        float freeArmWeight;
        [Min(0f), Tooltip("오른손에서 자루 끝 쪽으로 왼손까지의 거리(m). 동작 파일에서 잰 두 손 사이(날 방향으로 2.9m, 키 35m 기준).")]
        public float gripGap = 2.9f;
        [Min(0.01f), Tooltip("두 손으로 쥐어 가는 데 걸리는 시간(초). 왼팔이 다른 일(포 겨누기와 쏘기, 던지기, 포를 떨쳐 내기, 포효)을 마치고 다시 쥘 때도.")]
        public float gripBlend = 0.3f;
        [Min(0.01f), Tooltip("자세 때문에 놓을 때 다 놓는 데 걸리는 시간(초). 바로 놓으면 내려치는 중에 팔이 한 틱에 80도씩 튀었다(2026-12-10 찍기). 길면 그동안 팔이 몸에 조금 들어간다.")]
        public float gripRelease = 0.12f;
        [Min(0f), Tooltip("두 손목이 몸통 앞면보다 적어도 이만큼(m) 앞에 있어야 쥔다(주먹의 두께).")]
        public float gripClear = 1.5f;
        [Min(0f), Tooltip("팔을 끝까지 펴지 않게 남기는 길이(m).")]
        public float gripSlack = 0.4f;
        [Min(0f), Tooltip("대검을 머리 위로 높이 들어 몸 한가운데에서 손이 닿지 않으면, 두 손목이 닿는 높이까지 자루를 이만큼(m)까지 내려 쥔다.")]
        public float gripLower = 4f;
        [Range(0f, 1f), Tooltip("자루를 앞으로 얼마나 내미는가: 0이면 동작 그대로의 앞뒤(몸통 앞면과 팔이 닿는 거리 사이로 자름), 1이면 팔이 닿는 가장 앞. 내밀수록 아래팔이 가슴에서 떨어진다.")]
        public float gripForward = 0.5f;
        [Min(0f), Tooltip("팔(위팔, 아래팔, 손목)의 굵기 반(m). 이만큼 몸통에서 떨어져야 몸에 안 들어간 것으로 본다.")]
        public float gripArmRadius = 1f;
        [Min(0f), Tooltip("두 손으로 쥔 자세가 동작 그대로일 때보다 몸에 이만큼(m)까지는 더 들어가도 된다.")]
        public float gripTolerance = 0.25f;
        [Min(0.01f), Tooltip("쥘 수 있는 여유(m)가 0에서 이만큼이 될 때까지 한 손에서 두 손으로 넘어간다. 자세가 바뀌며 손이 갑자기 붙거나 떨어지지 않게.")]
        public float gripFade = 1.5f;

        [Header("팔 비틀림 이어 붙이기 (2026-12-10)")]
        [Tooltip("동작 속 위팔·아래팔이 제 축으로 한 장에 반 바퀴 가까이 도는 것(뼈 방향과 팔꿈치 자리는 그대로)을 이어 붙인다. " +
                 "팀원 B가 보스 모델 뼈대로 낸 동작(회전 베기, 모아 베기, 패턴 4~6)은 손목 비틀림이 180도를 넘는 장에서 사람형 근육 값이 뒤집혀 " +
                 "아래팔과 손이 한 틱에 170도씩 돌았다(손의 방향과 자리는 그대로). 뒤집힌 만큼 거꾸로 돌려 두고, armUnrollDecay로 천천히 동작 쪽으로 돌려보낸다.")]
        public bool armUnroll = true;
        [Min(100f), Tooltip("제 축으로 이 빠르기(도/초)보다 빨리 돌면 뒤집힌 것으로 본다. 동작 속 아래팔이 실제로 도는 것은 가장 빨라야 초당 1000도 남짓이다.")]
        public float armUnrollRate = 2500f;
        [Min(0f), Tooltip("이어 붙인 비틀림을 동작 쪽으로 돌려보내는 빠르기(도/초). 반 바퀴를 0.5초에.")]
        public float armUnrollDecay = 360f;
        readonly Quaternion[] unrollPrev = new Quaternion[4];
        readonly Vector3[] unrollPrevAxis = new Vector3[4];
        readonly float[] unrollOffset = new float[4];
        readonly bool[] unrollHas = new bool[4];

        /// <summary>두 팔(위팔, 아래팔)의 비틀림 뒤집힘을 이어 붙인다. 동작이 자세를 쓴 직후, 다른 보정(두 손 쥐기 등)보다 먼저 부른다.</summary>
        void UnrollArms(float dt)
        {
            if (!armUnroll || animator == null || !animator.isHuman || dt <= 0f) return;
            UnrollArm(0, animator.GetBoneTransform(HumanBodyBones.RightUpperArm), animator.GetBoneTransform(HumanBodyBones.RightLowerArm), animator.GetBoneTransform(HumanBodyBones.RightHand), dt);
            UnrollArm(2, animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), animator.GetBoneTransform(HumanBodyBones.LeftHand), dt);
        }

        // 팔꿈치가 펴졌다가 꺾이는 지점의 급격한 비틀림을 앞 장과 섞는다.
        // 세 마디 모두 몸 기준으로 먼저 읽는다. 부모 보정이 손목에 중복되지 않는다.
        float armLag;
        bool armHistory;
        Quaternion previousUpper, previousLower, previousWrist;

        // 사람 동작을 넓은 어깨와 두꺼운 장갑에 옮길 때 필요한 보정. 클립마다 개별 재생 시간을
        // 사용하고 실제 섞는 비율을 곱해 연타가 끊겨도 이전 자세가 서서히 빠지게 한다.
        string[] poseNames;
        Vector3 leanBack, clearRight, clearLeft;
        float kneeOpen, leftKneeOpen, waistBalance, braceHead;

        static float Window(float u, float start, float full, float release, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, full, u)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(end, release, u));

        void AddClearance(int i, float weight)
        {
            float u = times[i] / Mathf.Max(0.01f, clips[i].length);
            float Span(float a, float b, float c, float d) => weight * Window(u, a, b, c, d);
            // 맞닿는 동안에는 원래 상체 궤적을 유지하고 이동과 대기 중에 허리를 편다.
            switch (poseNames[i])
            {
                case "GS_walk_1": case "GS_walk_2": case "GS_idle_1":
                case "GS_strafe_1": case "GS_strafe_2": case "GS_blocking_1":
                case "MS_cannon_charged3": case "MS_cannon_fire":
                case "GS_crouching_1": case "AN_break_rise":
                case "MS_throw": case "MX_big_stomach_hit":
                    waistBalance += weight;
                    break;
                case "ST_2":
                    waistBalance += Span(0.03f, 0.115f, 0.35f, 0.51f);
                    break;
            }
            switch (poseNames[i])
            {
                // 내려찍은 뒤에는 오른팔이 가슴 앞을 돌아 나가며 다음 동작으로 이어진다.
                case "ST_1":
                    clearRight += new Vector3(0f, 14f, 13f) * Span(0.364f, 0.397f, 0.498f, 0.574f);
                    clearLeft.z -= 12f * Span(0.45f, 0.5f, 0.54f, 0.61f);
                    float open = Span(0.022f, 0.074f, 0.134f, 0.23f) + Span(0.41f, 0.467f, 0.51f, 0.565f);
                    leftKneeOpen += open;
                    kneeOpen += open;
                    clearRight.y += 14f * Span(0.83f, 0.89f, 0.95f, 1f);
                    break;
                case "ST_3":
                    clearRight += new Vector3(0f, 14f, 13f) * (Span(0.304f, 0.32f, 0.377f, 0.419f)
                        + Span(0.824f, 0.847f, 0.918f, 0.967f));
                    break;
                case "AN_jumpslam":
                    clearRight += new Vector3(0f, 14f, 13f) * Span(0.545f, 0.576f, 0.785f, 0.89f);
                    break;
                case "ST_2":
                    // 오른 무릎이 오를 때 허리를 뒤로 젖히고 지지발 쪽으로 기댄다. 발차기 궤적은 유지한다.
                    leanBack += new Vector3(-43f, 15f, 20f) * Span(0.045f, 0.142f, 0.246f, 0.34f);
                    kneeOpen += Span(0.056f, 0.113f, 0.291f, 0.338f);
                    clearRight += new Vector3(0f, 16f, 17f) * Span(0.078f, 0.142f, 0.289f, 0.35f);
                    clearRight.z += 16f * Span(0.778f, 0.803f, 0.86f, 0.95f);
                    break;
                case "ST_4":
                    clearLeft.z -= 16f * Span(0.13f, 0.19f, 0.33f, 0.4f);
                    kneeOpen += Span(0.54f, 0.646f, 0.78f, 0.88f);
                    clearRight.y += 17f * Span(0.323f, 0.344f, 0.411f, 0.49f);
                    break;
                case "ST_5":
                    kneeOpen += Span(0.655f, 0.705f, 0.728f, 0.76f);
                    clearLeft.x += 18f * Span(0.269f, 0.311f, 0.344f, 0.39f);
                    clearLeft.y -= 17f * Span(0.74f, 0.776f, 0.807f, 0.85f);
                    clearRight += new Vector3(12f, 17f, -16f) * Span(0.647f, 0.703f, 0.741f, 0.762f);
                    break;
                case "ST_6":
                    clearLeft += new Vector3(18f, 0f, -15f) * Span(0.38f, 0.415f, 0.438f, 0.472f);
                    braceHead -= 0.8f * (Span(0.08f, 0.112f, 0.138f, 0.16f) + Span(0.245f, 0.272f, 0.288f, 0.31f));
                    break;
                case "AN_spin":
                    kneeOpen += Span(0.41f, 0.51f, 0.587f, 0.675f);
                    clearRight += new Vector3(0f, 17f, -18f) * Span(0.34f, 0.495f, 0.625f, 0.77f);
                    break;
                case "GS_slash_4":
                    clearRight += new Vector3(10f, 23f, -12f) * Span(0.12f, 0.241f, 0.33f, 0.412f);
                    clearRight.y += 13f * Span(0.443f, 0.46f, 0.492f, 0.54f);
                    break;
                case "GS_blocking_1":
                    clearRight.y += 13f * Span(0.63f, 0.84f, 1f, 1.1f);
                    break;
                case "MS_stance_low":
                    clearLeft += new Vector3(-16f, 0f, -16f) * Span(0.08f, 0.18f, 1f, 1.1f);
                    break;
                case "AC_stance_high":
                    clearLeft.z -= 16f * Span(0.16f, 0.225f, 0.55f, 0.65f);
                    break;
                case "GS_casting_1":
                    braceHead += Span(0.035f, 0.113f, 0.372f, 0.448f);
                    clearLeft.z -= 20f * Span(-0.1f, 0f, 0.08f, 0.19f);
                    break;
                case "GS_idle_1":
                    clearLeft.z -= 18f * weight;
                    break;
                case "AN_swing":
                    clearRight.y += 14f * Span(0.59f, 0.66f, 0.78f, 0.92f);
                    break;
                case "AN_break":
                    clearRight += new Vector3(14f, 33f, -9f) * Span(0.10f, 0.32f, 0.566f, 0.82f);
                    clearLeft.z -= 16f * Span(0.26f, 0.41f, 1f, 1.1f);
                    break;
                case "AN_break_rise":
                    clearRight += new Vector3(0f, 32f, 0f) * Span(0.005f, 0.16f, 0.39f, 0.53f);
                    clearLeft.z -= 16f * Span(-0.1f, 0f, 0.05f, 0.24f);
                    break;
                case "MS_cannon_fire":
                case "MS_cannon_charged3":
                case "GS_turn_1":
                case "GS_walk_1":
                    clearRight.z += 11f * weight;
                    break;
                case "GS_walk_2":
                    clearRight += new Vector3(-13f, 0f, 12f) * weight;
                    clearLeft.z -= 9f * weight;
                    break;
                case "MS_throw":
                    clearRight.z += 26f * weight;
                    clearRight.x -= 17f * Span(0.20f, 0.295f, 0.375f, 0.47f);
                    clearLeft.z -= 21f * Span(-0.1f, 0f, 0.035f, 0.095f);
                    if (cannonLoose) clearLeft += new Vector3(-17f, 0f, -21f) * Span(0.545f, 0.601f, 0.765f, 0.865f);
                    break;
                case "MX_react_death_backward":
                    clearLeft.z -= 21f * Span(0.135f, 0.217f, 0.269f, 0.334f);
                    break;
                case "AN_slam":
                    if (lastFinale == FinaleStep.None)
                    {
                        clearRight += new Vector3(0f, 14f, 13f) * Span(0.545f, 0.59f, 0.795f, 0.91f);
                        break;
                    }
                    clearRight += new Vector3(0f, 12f, 11f) * Span(0.48f, 0.55f, 0.7f, 0.88f);
                    clearLeft.z += 18f * (Span(0.17f, 0.295f, 0.49f, 0.62f) - Span(0f, 0.05f, 0.10f, 0.17f));
                    break;
            }
        }

        void ApplyClearance()
        {
            if (!armClearLegs || animator == null || !animator.isHuman) return;
            void Turn(HumanBodyBones id, Vector3 degrees, Transform keep)
            {
                if (degrees.sqrMagnitude < 0.0001f) return;
                var pivot = animator.GetBoneTransform(id);
                if (pivot == null) return;
                var rotation = keep != null ? keep.rotation : Quaternion.identity;
                pivot.rotation = Quaternion.AngleAxis(degrees.magnitude, transform.TransformDirection(degrees.normalized)) * pivot.rotation;
                if (keep != null) keep.rotation = rotation;
            }
            // 시선과 손목 방향을 따로 보존해 얼굴이 하늘을 보거나 손끝이 함께 휘지 않게 한다.
            Turn(HumanBodyBones.Spine, leanBack, head);
            Turn(HumanBodyBones.LeftUpperArm, clearLeft, null);
            Turn(HumanBodyBones.RightUpperArm, clearRight, hand);

            // 발을 들어 올릴 때 손목의 기울기를 일부 되돌려 손끝이 머리 옆을 지나게 한다.
            if (hand != null && head != null && leanBack.sqrMagnitude > 0.01f)
            {
                var along = hand.TransformDirection(bladeAxis);
                var away = Vector3.ProjectOnPlane(hand.position - head.position, along);
                if (away.sqrMagnitude > 0.001f)
                    hand.rotation = Quaternion.AngleAxis(leanBack.magnitude * 0.23f, Vector3.Cross(along, away)) * hand.rotation;
            }

            // 어깨 장갑은 쇄골 축으로만 돌리고 팔의 월드 회전은 복원한다. 팔 길이와 접촉점은 유지한다.
            void RollShoulder(HumanBodyBones shoulderId, HumanBodyBones armId, float angle)
            {
                var shoulder = animator.GetBoneTransform(shoulderId);
                var arm = animator.GetBoneTransform(armId);
                if (shoulder == null || arm == null) return;
                var keep = arm.rotation;
                shoulder.rotation = Quaternion.AngleAxis(angle, arm.position - shoulder.position) * shoulder.rotation;
                arm.rotation = keep;
            }
            RollShoulder(HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, -18f);
            RollShoulder(HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, 16f);
            ClearCollarAndWaist();
            // 고관절과 발목을 잇는 축을 중심으로 무릎만 바깥으로 보낸다.
            void OpenKnee(HumanBodyBones leg, HumanBodyBones foot, float degrees)
            {
                if (Mathf.Abs(degrees) < 0.001f) return;
                var thigh = animator.GetBoneTransform(leg);
                var ankle = animator.GetBoneTransform(foot);
                if (thigh == null || ankle == null) return;
                var rotation = ankle.rotation;
                thigh.rotation = Quaternion.AngleAxis(degrees, ankle.position - thigh.position) * thigh.rotation;
                ankle.rotation = rotation;
            }
            OpenKnee(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot, -14f * kneeOpen);
            OpenKnee(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot, 14f * leftKneeOpen);
        }

        Quaternion collarGaze;
        bool hasCollarGaze;

        void ClearCollarAndWaist()
        {
            var left = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            var right = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (left == null || right == null || chest == null || spine == null || neck == null || head == null) return;
            var across = (right.position - left.position).normalized;
            var forward = Vector3.Cross(across, neck.position - chest.position).normalized;
            if (forward.sqrMagnitude < 0.5f) return;
            var up = Vector3.Cross(forward, across);
            // 허리 굽힘을 여러 마디에 나눠 등판 하단이 골반을 누르지 않게 한다.
            var facing = chest.rotation;
            spine.rotation = Quaternion.AngleAxis(-10f * waistBalance, across) * spine.rotation;
            chest.rotation = facing;

            // 머리뼈 앞에 길게 튀어나온 얼굴은 어깨가 앞으로 올라올수록 덜 돌아간다.
            var gaze = head.rotation * headForward;
            float yaw = Mathf.Atan2(Vector3.Dot(gaze, across), Vector3.Dot(gaze, forward)) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(Vector3.Dot(gaze, up), -1f, 1f)) * Mathf.Rad2Deg;
            float lift = Mathf.Clamp(-15f - pitch, 0f, 24f);
            pitch += lift;
            float Limit(Transform collar, HumanBodyBones upper)
            {
                var arm = animator.GetBoneTransform(upper);
                if (arm == null) return 45f;
                var axis = (arm.position - collar.position).normalized;
                return Mathf.Clamp(10f - 37f * Vector3.Dot(axis, forward) - 19f * Vector3.Dot(axis, up)
                    + 0.18f * pitch, -23f, 48f);
            }
            float low = -Limit(left, HumanBodyBones.LeftUpperArm);
            float high = Limit(right, HumanBodyBones.RightUpperArm);
            float aim = low < high ? Mathf.Clamp(yaw, low, high) : (low + high) * 0.5f;
            // 양어깨가 함께 올라오는 힘겨루기에서는 턱을 당기고, 누울 때는 고개를 살짝 옆으로 둔다.
            float resting = death != null && ShownClip == death ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.76f, ShownAt)) : 0f;
            aim = Mathf.Lerp(aim, -5f, resting);
            var level = Quaternion.AngleAxis(20f * braceHead - lift + 10f * resting, Vector3.Cross(up, gaze));
            var target = Quaternion.Inverse(transform.rotation) * Quaternion.AngleAxis(aim - yaw, up) * level * head.rotation;
            float dt = Application.isPlaying ? Time.deltaTime : showDt;
            if (hasCollarGaze && dt > 0f) target = Quaternion.RotateTowards(collarGaze, target, 610f * dt);
            collarGaze = target;
            hasCollarGaze = true;
            head.rotation = transform.rotation * target;
        }

        void SettleArm(float dt)
        {
            if (animator == null || !animator.isHuman) return;
            var upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (upper == null || lower == null || wrist == null) return;
            var root = transform.rotation;
            var inv = Quaternion.Inverse(root);
            float t = armHistory && armLag > 0f && dt > 0f ? 1f - Mathf.Exp(-dt / armLag) : 1f;
            previousUpper = t < 1f ? Quaternion.Slerp(previousUpper, inv * upper.rotation, t) : inv * upper.rotation;
            previousLower = t < 1f ? Quaternion.Slerp(previousLower, inv * lower.rotation, t) : inv * lower.rotation;
            // 뛰어 내려찍고 헛쳤을 때 두 동작을 섞는 중간에만 손목이 등 뒤로 뒤집힌다.
            // 닿기 직전 손목 방향을 잠시 유지한 뒤 박힌 동작의 손목으로 이어 간다.
            bool catchWrist = armHistory && dt > 0f && whiffed && strikeAttack == GruntAttack.JumpSlam && shownStep == GruntStep.Stagger
                && whiffStuck.Has && ShownClip == whiffStuck.clip && staggerTime < whiffBlend + 0.18f;
            float remaining = whiffBlend + 0.18f - staggerTime;
            float wristT = catchWrist ? (staggerTime < whiffBlend * 0.8f ? 0f : dt / Mathf.Max(dt, remaining + dt)) : t;
            previousWrist = wristT < 1f ? Quaternion.Slerp(previousWrist, inv * wrist.rotation, wristT) : inv * wrist.rotation;
            armHistory = true;
            if (t >= 1f && !catchWrist) return;
            upper.rotation = root * previousUpper;
            lower.rotation = root * previousLower;
            wrist.rotation = root * previousWrist;
        }

        void UnrollArm(int slot, Transform upper, Transform lower, Transform wrist, float dt)
        {
            if (upper == null || lower == null || wrist == null) return;
            // 동작이 쓴 그대로의 방향(위에서부터 고치면 아래 뼈의 방향이 바뀌므로 먼저 적어 둔다).
            Quaternion upperAnim = upper.rotation, lowerAnim = lower.rotation, wristAnim = wrist.rotation;
            float Fix(int i, Transform bone, Quaternion anim, Vector3 axis)
            {
                if (axis.sqrMagnitude < 1e-8f) { unrollHas[i] = false; return 0f; }
                axis.Normalize();
                if (unrollHas[i] && Vector3.Angle(unrollPrevAxis[i], axis) < 45f)
                {
                    // 앞 장의 방향을 이번 뼈 방향으로 맞춘 뒤 남는 것이 제 축으로 돈 만큼이다.
                    var aligned = Quaternion.FromToRotation(unrollPrevAxis[i], axis) * unrollPrev[i];
                    (anim * Quaternion.Inverse(aligned)).ToAngleAxis(out float angle, out var around);
                    if (angle > 180f) angle -= 360f;
                    float roll = angle * Vector3.Dot(around.normalized, axis);
                    if (Mathf.Abs(roll) / dt > armUnrollRate) unrollOffset[i] = Mathf.DeltaAngle(0f, unrollOffset[i] - roll);
                }
                unrollOffset[i] = Mathf.MoveTowards(unrollOffset[i], 0f, armUnrollDecay * dt);
                unrollPrev[i] = anim; unrollPrevAxis[i] = axis; unrollHas[i] = true;
                return unrollOffset[i];
            }
            float upperRoll = Fix(slot, upper, upperAnim, lower.position - upper.position);
            float lowerRoll = Fix(slot + 1, lower, lowerAnim, wrist.position - lower.position);
            if (Mathf.Abs(upperRoll) < 0.01f && Mathf.Abs(lowerRoll) < 0.01f) return;
            // 제 축으로만 돌리므로 팔꿈치와 손목의 자리는 그대로다. 아래 뼈들은 동작이 쓴 방향으로 되돌린다.
            upper.rotation = Quaternion.AngleAxis(upperRoll, (lower.position - upper.position).normalized) * upperAnim;
            lower.rotation = Quaternion.AngleAxis(lowerRoll, (wrist.position - lower.position).normalized) * lowerAnim;
            wrist.rotation = wristAnim;
        }

        /// <summary>지금 두 손으로 쥔 몫(0 = 한 손, 1 = 두 손). 확인용.</summary>
        public float GripWeight { get; private set; }
        /// <summary>마지막으로 쥘 자리를 정할 때의 값: 자루 가운데 높이, 몸통 앞면 조건(need), 팔이 닿는 끝(top), 팔이 닿는 폭. 어깨 틀, m. 확인용.</summary>
        public Vector4 GripLast { get; private set; }
        float gripHold, gripCap;
        Transform gripChest, gripLUpper, gripLLower, gripLHand, gripRUpper, gripRLower, gripCannon;
        bool gripLooked, gripReady;
        // 어깨 틀(가슴 뼈 기준으로 적음, 바인드 자세에서 잼): 원점은 두 어깨 관절의 가운데, x는 보스의 오른쪽, y는 위, z는 앞.
        Vector3 gripOrigin, gripX, gripY, gripZ;
        // 몸통 기둥: 어깨 틀의 1m 칸(x, y)마다 몸통(골반부터 머리까지, 팔과 다리는 뺌)이 차지하는 z의 가장 앞과 가장 뒤. 몸통이 없는 칸은 앞 -무한.
        const float GripLowX = -14f, GripLowY = -22f;
        const int GripCellsX = 28, GripCellsY = 40;
        float[,] gripFrontZ, gripBackZ;
        // 왼팔뚝의 포: 포 자리(Boss cannon) 좌표의 가운데, 긴 축의 반, 굵기의 반.
        Vector3 gripCannonCenter, gripCannonAxis;
        float gripCannonRadius;
        // 이번 장의 쥘 자리(GripAllowed가 정하고 GripPut이 쓴다).
        Vector3 gripRightAt, gripLeftAt;
        float gripHintUp;

        /// <summary>
        /// 한 손 판의 왼팔(2026-12-11): 보이는 동작의 시간으로 박자의 단계를 보고 빌린 자세(내밂, 접음, 당김)의 무게를 정한다.
        /// 방패에 막혀 온 길로 되돌아가는 동안은 동작의 시간이 거꾸로 가므로 거두는 시간으로 푼다(되감듯 팔이 다시 앞으로 나오지 않게).
        /// 그 위에 관성(SwayArm)이 붙는다: 팔이 빨리 접히거나 멈출 때 늦게 따라가고 한 번 넘친다.
        /// </summary>
        void CounterArm(GruntStep step, Move move, GruntAttack attack, float dt)
        {
            float reach = 0f, tuck = 0f, pull = 0f;
            var clip = ShownClip;
            if (armCounter && clip != null && current >= 0 && current < times.Length
                && CounterBeat(clip, times[current] / Mathf.Max(0.01f, clip.length), step, move, attack, out var kind, out float windup, out float strike, out float windupAt, out float strikeAt))
            {
                // 방패에 막혀 되돌아가거나(거두는 단계) 쳐내져 튕겨날 때(같은 동작을 거꾸로 트는 휘청임)는 동작의 시간이 거꾸로 간다.
                bool bounced = strikeClip == clip && ((step == GruntStep.Recover && strikeTouch == TouchKind.Shield && strikeTouchAt >= 0f) || step == GruntStep.Stagger);
                if (bounced)
                {
                    float back = step == GruntStep.Stagger ? staggerTime / Mathf.Max(0.05f, staggerTotal) : recoverTime / Mathf.Max(0.05f, recoverTotal);
                    windup = 0f;
                    strike = armStrikeHeld * (1f - Smooth01(back));
                    strikeAt = armStrikeAtHeld;
                }
                else { armStrikeHeld = strike; armStrikeAtHeld = strikeAt; }
                if (kind == ArmCounter.Reach)
                {
                    reach = (windup * armWindup + strike) * armReach.weight;
                    armReachAt = Mathf.Max(windupAt, strikeAt);
                }
                else
                {
                    reach = windup * armWindup * armReach.weight;
                    if (windup > 0f) armReachAt = windupAt;
                    if (kind == ArmCounter.Tuck) { tuck = strike * armTuck.weight; armTuckAt = strikeAt; }
                    else { pull = strike * armPull.weight; armPullAt = strikeAt; }
                }
            }
            float rate = Application.isPlaying || BlendOutsidePlay ? armPoseRate * dt : 1f;
            armReachW = Mathf.MoveTowards(armReachW, armReach.Has ? reach : 0f, rate);
            armTuckW = Mathf.MoveTowards(armTuckW, armTuck.Has ? tuck : 0f, rate);
            armPullW = Mathf.MoveTowards(armPullW, armPull.Has ? pull : 0f, rate);
            float sum = armReachW + armTuckW + armPullW, k = sum > 1f ? 1f / sum : 1f;
            armPoseMixer.SetInputWeight(0, Mathf.Max(0f, 1f - sum * k));
            armPoseMixer.SetInputWeight(1, armReachW * k);
            armPoseMixer.SetInputWeight(2, armTuckW * k);
            armPoseMixer.SetInputWeight(3, armPullW * k);
            // 빌린 구간은 그 단계가 나아간 만큼 튼다. 단계가 없을 때(서 있기)는 마지막 자리에 둔 채 무게만 빠진다(자세가 한 틱에 튀지 않게).
            if (armReach.Has) armPosePlayers[1].SetTime(armReach.clip.length * Mathf.Lerp(armReach.from, armReach.to, armReachAt));
            if (armTuck.Has) armPosePlayers[2].SetTime(armTuck.clip.length * Mathf.Lerp(armTuck.from, armTuck.to, armTuckAt));
            if (armPull.Has) armPosePlayers[3].SetTime(armPull.clip.length * Mathf.Lerp(armPull.from, armPull.to, armPullAt));
        }

        float armReachAt, armTuckAt, armPullAt;

        /// <summary>
        /// 보이는 동작(clip)의 자리 u가 어느 일격의 토막인지와 그 단계. 줄 파일이면 u가 든 일격(그 일격의 공격), 낱 동작이면 지금 공격.
        /// 내려치는 단계에서는 실제로 내려치기 시작한 자리(strikeFrom)부터 센다. 왼팔이 할 일이 없는 공격이면 false.
        /// </summary>
        bool CounterBeat(AnimationClip clip, float u, GruntStep step, Move move, GruntAttack attack,
            out ArmCounter kind, out float windup, out float strike, out float windupAt, out float strikeAt)
        {
            kind = ArmCounter.None; windup = strike = windupAt = strikeAt = 0f;
            float start = 0f, ready = 0f, hold = 0f, hit = 0f, end = 1f;
            GruntAttack beatAttack = attack;
            byte beatSide = 0;
            bool found = false, chainClip = false;
            if (chains != null)
                for (int c = 0; c < chains.Length && !found && !chainClip; c++)
                {
                    var ch = chains[c];
                    if (ch == null || ch.clip != clip || ch.beats == null) continue;
                    chainClip = true;
                    for (int b = 0; b < ch.beats.Length; b++)
                    {
                        var beat = ch.beats[b];
                        if (beat == null || u < beat.start - 0.002f || (u >= beat.end && b < ch.beats.Length - 1)) continue;
                        start = beat.start; ready = beat.ready; hold = beat.holdUntil; hit = beat.hit; end = Mathf.Max(beat.hit, beat.end);
                        beatAttack = beat.attack; beatSide = beat.side; found = true;
                        break;
                    }
                }
            if (!found && !chainClip && move != null && move.Has && move.clip == clip)
            {
                start = move.start; ready = move.ready; hold = move.holdUntil; hit = move.hit; end = Mathf.Max(move.hit, move.end);
                found = true;
            }
            if (!found) return false;
            kind = CounterOf(beatAttack);
            // 줄 파일에서 가로 베기 자리에 반대쪽 가로 베기가 든 일격(프레임 표의 오는 방향이 '로봇 오른쪽', 패턴 6 넷째)은 칼이 가슴 앞을 왼쪽에서 오른쪽으로 지나므로
            // 반대쪽 가로 베기처럼 엉덩이 뒤로 당긴다(가슴 옆으로 접으면 칼이 지나가는 자리에 팔이 있다).
            if (beatAttack == GruntAttack.Swing && beatSide == 2) kind = ArmCounter.Pull;
            if (kind == ArmCounter.None) return false;
            float strikeStart = step == GruntStep.Strike && strikeClip == clip ? strikeFrom : Mathf.Max(ready, hold);
            CounterPhase(u, start, ready, strikeStart, hit, end, out windup, out strike, out windupAt, out strikeAt);
            return true;
        }

        /// <summary>왼팔이 대검이 아닌 다른 일을 하는 동작인가(그동안은 두 손으로 쥐지 않는다).</summary>
        /// <summary>왼팔이 원거리 공격(포 한 발, 모아 쏘기, 구조물 던지기)을 하는 동작을 틀고 있나.</summary>
        bool RangedLeftArm()
        {
            var shown = ShownClip;
            return shown != null && (shown == cannon.clip || (chargedCannon.Has && shown == chargedCannon.clip) || (hurl.Has && shown == hurl.clip));
        }

        bool LeftArmBusy()
        {
            if (aimWant > 0f || aimWeight > 0.001f) return true;
            var shown = ShownClip;
            if (shown == null) return false;
            return shown == cannon.clip || (chargedCannon.Has && shown == chargedCannon.clip) || shown == hurl.clip || shown == shed || shown == burstHit || shown == roar;
        }

        /// <summary>
        /// 한 손 판의 왼팔에 관성을 준다(2026-12-10). 위팔의 방향(어깨 → 팔꿈치)을 용수철로 동작의 방향에 끌어당겨, 몸통이 돌거나 어깨가 흔들리면
        /// 팔이 조금 늦게 따라가고 한 번 넘쳤다가 돌아온다. 아래팔과 손은 위팔을 따라간다. 빌린 왼팔을 틀 때만, 그 무게만큼.
        /// </summary>
        void SwayArm(float dt)
        {
            ArmSwayAngle = 0f;
            if (!armSway || !hasFreeArm || animator == null || !animator.isHuman || freeArmWeight < 0.001f || dt <= 0f) { swayReady = false; return; }
            var upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            if (upper == null || lower == null) return;
            var target = lower.position - upper.position;
            float length = target.magnitude;
            if (length < 1e-4f) return;
            target /= length;
            ArmSwayTargetTurn = swayReady ? Vector3.Angle(swayTarget, target) / dt : 0f;
            var shoulder = upper.position;
            if (!swayReady)
            {
                swayDir = target; swayVel = Vector3.zero; swayShoulder = shoulder; swayShoulderVel = Vector3.zero; swayTarget = target; swayReady = true;
                return;
            }
            // 어깨의 가속: 매달린 팔은 어깨가 가속하는 쪽의 반대로 남는다. 발 고정이 어깨를 한 틱씩 조금 떨게 하므로 빠르기를 0.15초쯤으로 고르고
            // 가속도 크기를 자른다(고르지 않고 받았더니 떨림만으로 팔이 늘 한도까지 밀렸다, 2026-12-10).
            var shoulderVel = Vector3.Lerp(swayShoulderVel, (shoulder - swayShoulder) / dt, Mathf.Clamp01(dt * 7f));
            var shoulderAcc = Vector3.ClampMagnitude((shoulderVel - swayShoulderVel) / dt, 40f);
            swayShoulder = shoulder; swayShoulderVel = shoulderVel;
            var carry = -(shoulderAcc - Vector3.Dot(shoulderAcc, swayDir) * swayDir) / length * armSwayCarry;
            var targetVel = (target - swayTarget) / dt;
            var acc = (target - swayDir) * armSwayStiffness - (swayVel - targetVel) * armSwayDamping + carry;
            ArmSwayCarryPush = carry.magnitude;
            swayTarget = target;
            swayVel += acc * dt;
            swayDir = (swayDir + swayVel * dt).normalized;
            float off = Vector3.Angle(target, swayDir);
            if (off > armSwayMax)
            {
                swayDir = Vector3.Slerp(target, swayDir, armSwayMax / off);
                swayVel *= 0.5f;
            }
            float w = freeArmWeight * freeArmWeight * (3f - 2f * freeArmWeight);
            ArmSwayAngle = Vector3.Angle(target, swayDir) * w;
            upper.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(target, swayDir), w) * upper.rotation;
        }

        Vector3 swordSwayDir, swordSwayVel, swordSwayShoulder, swordSwayShoulderVel, swordSwayTarget;
        bool swordSwayReady;
        /// <summary>빌린 오른팔이 동작의 자리에서 관성으로 벗어난 각도(도, 확인용).</summary>
        public float SwordSwayAngle { get; private set; }

        /// <summary>
        /// 서 있기에서 빌린 오른팔(대검)에 관성을 준다(2026-12-12): 왼팔의 관성(SwayArm)과 같은 용수철로, 포의 반동이나 던지는 몸통의 흔들림에
        /// 대검 든 팔이 조금 늦게 따라가고 한 번 넘쳤다가 돌아온다. 빌린 오른팔을 틀 때만, 그 무게만큼.
        /// </summary>
        void SwaySwordArm(float dt)
        {
            SwordSwayAngle = 0f;
            if (!armSway || !hasFreeArm || animator == null || !animator.isHuman || swordArmWeight < 0.001f || dt <= 0f) { swordSwayReady = false; return; }
            var upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (upper == null || lower == null) return;
            var target = lower.position - upper.position;
            float length = target.magnitude;
            if (length < 1e-4f) return;
            target /= length;
            var shoulder = upper.position;
            if (!swordSwayReady)
            {
                swordSwayDir = target; swordSwayVel = Vector3.zero; swordSwayShoulder = shoulder; swordSwayShoulderVel = Vector3.zero; swordSwayTarget = target; swordSwayReady = true;
                return;
            }
            var shoulderVel = Vector3.Lerp(swordSwayShoulderVel, (shoulder - swordSwayShoulder) / dt, Mathf.Clamp01(dt * 7f));
            var shoulderAcc = Vector3.ClampMagnitude((shoulderVel - swordSwayShoulderVel) / dt, 40f);
            swordSwayShoulder = shoulder; swordSwayShoulderVel = shoulderVel;
            var carry = -(shoulderAcc - Vector3.Dot(shoulderAcc, swordSwayDir) * swordSwayDir) / length * armSwayCarry;
            var targetVel = (target - swordSwayTarget) / dt;
            var acc = (target - swordSwayDir) * armSwayStiffness - (swordSwayVel - targetVel) * armSwayDamping + carry;
            swordSwayTarget = target;
            swordSwayVel += acc * dt;
            swordSwayDir = (swordSwayDir + swordSwayVel * dt).normalized;
            float off = Vector3.Angle(target, swordSwayDir);
            if (off > armSwayMax)
            {
                swordSwayDir = Vector3.Slerp(target, swordSwayDir, armSwayMax / off);
                swordSwayVel *= 0.5f;
            }
            float w = swordArmWeight * swordArmWeight * (3f - 2f * swordArmWeight);
            SwordSwayAngle = Vector3.Angle(target, swordSwayDir) * w;
            upper.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(target, swordSwayDir), w) * upper.rotation;
        }

        [Header("왼팔이 다리에 들어가지 않게 (2026-12-11)")]
        [Tooltip("한 손 판의 왼팔(빌린 대기 자세는 손이 허리 앞)이 몸을 낮게 웅크릴 때 왼허벅지 속으로 들어갔다(패턴 4 낮은 자세 베기 3.8m, 패턴 5 둘째·패턴 6 넷째를 거둘 때). " +
                 "아래팔·포가 허벅지·무릎에 너무 가까우면 위팔을 어깨에서 다리 반대쪽으로 벌려 비킨다. 자세를 짓지 않고 있는 팔을 벌리기만 한다.")]
        public bool armClearLegs = true;
        [Min(0f), Tooltip("아래팔 선과 허벅지 선이 이보다(m) 가까우면 비킨다(두 마디 겉모양 굵기 70%째의 합 4.8m에서 0.5m 겹침까지 봐준다, 12-11 BOSS_LIMB_LOG로 잼).")]
        public float armLegGap = 4.3f;
        [Min(0f), Tooltip("포 선과 허벅지 선이 이보다(m) 가까우면 비킨다.")] public float cannonLegGap = 3.4f;
        [Min(0f), Tooltip("포 선이 머리 가운데에서 이보다(m) 가까우면 비킨다(머리 굵기 5.9m와 포 1.5m의 합에서 0.5m 겹침까지 봐준다, 2026-12-13).")] public float cannonHeadGap = 6.9f;
        [Min(1f), Tooltip("헛쳐 박힌 대검을 쥐고 주저앉은 동안 오른팔을 비키는 거리의 배(armLegGap에 곱한다).")] public float stuckClearScale = 1.3f;
        [Min(0f), Tooltip("땅에 박거나 짚은 대검(헛침, 무릎 꿇기)의 칼날 선이 다리(허벅지, 정강이)에서 이보다(m) 가까우면 비킨다.")] public float bladeLegGap = 4.2f;
        [Min(1f), Tooltip("비키는 각도가 바뀌는 가장 큰 빠르기(도/초). 팔이 튀지 않게.")] public float armClearRate = 150f;
        float armClearAngle;
        Vector3 armClearAxis = Vector3.forward;
        /// <summary>왼팔을 다리에서 비킨 각도(도, 확인용).</summary>
        public float ArmClearAngle => armClearAngle;

        internal static void ClosestOnSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s1, t1;
            if (a <= 1e-6f && e <= 1e-6f) { s1 = t1 = 0f; }
            else if (a <= 1e-6f) { s1 = 0f; t1 = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f) { t1 = 0f; s1 = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                    s1 = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t1 = (b * s1 + f) / e;
                    if (t1 < 0f) { t1 = 0f; s1 = Mathf.Clamp01(-c / a); }
                    else if (t1 > 1f) { t1 = 1f; s1 = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s1; c2 = p2 + d2 * t1;
        }

        void ClearLeftArm(float dt)
        {
            float want = 0f;
            var upper = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            // 구조물 던지기의 집기(몸을 숙여 왼손을 땅에)도 비킨다: 포가 왼허벅지 속으로 3.8m 들어갔다(2026-12-12, 패턴 8).
            bool throwing = hurl.Has && ShownClip == hurl.clip;
            // 포가 터져 몸을 꺾는 동안(MX_big_stomach_hit)도: 포가 왼허벅지에 0.4초 1.2m 들어갔다(2026-12-13).
            throwing |= burstHitting && burstHit != null && ShownClip == burstHit;
            // 막 전환에서 포를 떨쳐 낸 뒤 휘두른 왼팔이 오른허벅지 앞을 지나간다(던지기의 마무리): 허벅지 속으로 0.3초 4.5m 들어갔다(2026-12-13). 포는 이미 떠났다.
            // 구조물 던지기(패턴 8)도 같은 던지기 동작이라 막 전환 단계일 때만 본다(같이 걸었더니 패턴 8에서 포가 왼허벅지에 더 들어갔다).
            bool shedding = shedPlaying && shed != null && ShownClip == shed;
            throwing |= shedding;
            float clearWeight = throwing ? 1f : freeArmWeight;
            bool weaving = burstHitting || shedding || ShownClip == turnCut.clip || ShownClip == stanceLow.clip;
            bool active = armClearLegs && upper != null && (hasFreeArm && freeArmWeight > 0.001f || throwing) && (!cannonLoose || shedding) && aimWeight < 0.5f && dt > 0f;
            if (active)
            {
                var lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (lower != null && hand != null)
                {
                    float worst = 0f; Vector3 armAt = Vector3.zero, push = Vector3.zero;
                    void Check(Vector3 a0, Vector3 a1, float gap)
                    {
                        foreach (var leg in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
                        {
                            var thigh = animator.GetBoneTransform(leg);
                            var knee = animator.GetBoneTransform(leg == HumanBodyBones.LeftUpperLeg ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                            if (thigh == null || knee == null) continue;
                            // 허벅지는 엉덩이 관절에서 조금 내려온 데부터 무릎까지(엉덩이 관절 둘레는 팔이 지나가도 된다).
                            ClosestOnSegments(a0, a1, Vector3.Lerp(thigh.position, knee.position, 0.3f), knee.position, out var onArm, out var onLeg);
                            float deficit = gap - Vector3.Distance(onArm, onLeg);
                            if (deficit > worst) { worst = deficit; armAt = onArm; push = onArm - onLeg; }
                        }
                    }
                    bool brace = feet.charging || ShownClip == rushCharge.clip || ShownClip == whiffStuck.clip;
                    Check(lower.position, hand.position, shedding || brace ? armLegGap + 1.5f : armLegGap);
                    if (cannonMount != null && !cannonLoose) Check(cannonMount.position - cannonMount.forward * cannonHalfLength, cannonMount.position + cannonMount.forward * cannonHalfLength, brace ? cannonLegGap + 3.4f : weaving ? cannonLegGap + 0.9f : cannonLegGap);
                    // 머리: 가로 베기·회전 베기를 휘두르는 순간 몸통이 왼쪽으로 돌며 가슴 옆에 접은 왼팔의 포가 머리 옆에 0.7~1.6m 들어갔다(패턴 1·3·5·6·12, 2026-12-13).
                    var head = animator.GetBoneTransform(HumanBodyBones.Head);
                    if (head != null && cannonMount != null && !cannonLoose && !throwing)
                    {
                        ClosestOnSegments(cannonMount.position - cannonMount.forward * cannonHalfLength, cannonMount.position + cannonMount.forward * cannonHalfLength, head.position, head.position, out var onCannon, out var onHead);
                        // 머리 바로 옆까지 오기 전에 어깨부터 비켜 짧은 가로 베기에서도 각도 한도를 지킨다.
                        float deficit = cannonHeadGap + 0.85f - Vector3.Distance(onCannon, onHead);
                        if (deficit > worst) { worst = deficit; armAt = onCannon; push = onCannon - onHead; }
                    }
                    var lever = armAt - upper.position;
                    if (worst > 0f && lever.sqrMagnitude > 1f)
                    {
                        // 비키는 쪽: 허벅지에서 떨어지는 수평 쪽에 몸 바깥(보스의 왼쪽)을 섞는다. 축은 천천히 바꾼다.
                        // 겹친 곳(아래팔·포, 왼·오른 허벅지)마다 쪽을 새로 정해 바로 썼더니 바뀌는 틱에 팔이 65도 홱 돌았다(12-11).
                        push.y = 0f;
                        push = (push.sqrMagnitude > 1e-4f ? push.normalized : Vector3.zero) - transform.right * 0.6f;
                        // 떨쳐 낸 뒤 몸 앞을 가로지르는 왼팔은 허벅지 앞으로(덜 휘두르게 뒤로 당기면 던지는 맛이 죽는다).
                        if (shedding) push = transform.forward - transform.right * 0.3f;
                        else if (brace)
                            push = -transform.right + transform.forward * (ShownClip == whiffStuck.clip ? 0.20f : 0.85f);
                        var axis = Vector3.Cross(lever, push);
                        if (axis.sqrMagnitude > 1e-6f)
                        {
                            armClearAxis = armClearAngle < 0.1f ? axis.normalized
                                : Vector3.Slerp(armClearAxis, axis.normalized, Mathf.Clamp01(dt * 8f)).normalized;
                            want = Mathf.Min(45f, worst / lever.magnitude * Mathf.Rad2Deg) * clearWeight;
                        }
                    }
                }
            }
            armClearAngle = Mathf.MoveTowards(armClearAngle, want, armClearRate * Mathf.Max(dt, 0.0001f));
            if (upper != null && armClearAngle > 0.01f) upper.rotation = Quaternion.AngleAxis(armClearAngle, armClearAxis) * upper.rotation;
            // 패턴 8에서 집으러 숙일 때 양쪽 어깨를 먼저 벌린다. 포를 떨쳐 내는 장면과 동작 파일을 공유한다.
            if (upper != null && armClearLegs)
                upper.rotation = Quaternion.AngleAxis(-17f * PickUpWeight(0.36f, 0.43f), transform.forward) * upper.rotation;
        }

        float PickUpWeight(float release, float end)
        {
            if (shedPlaying || !hurl.Has || ShownClip != hurl.clip) return 0f;
            int slot = SlotOf(hurl.clip);
            if (slot < 0) return 0f;
            float u = times[slot] / Mathf.Max(0.01f, hurl.clip.length);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.005f, 0.081f, u))
                 * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(end, release, u)) * eased[slot];
        }

        float swordClearAngle;
        /// <summary>확인용(찍기의 궤적 기록): 팔을 고치는 보정들의 지금 값. 떨림이 어느 보정에서 오는지 가린다(2026-12-13).</summary>
        public float SwordClearNow => swordClearAngle;
        public float ArmClearNow => armClearAngle;
        public float FreeArmNow => freeArmWeight;
        public float SwordArmNow => swordArmWeight;
        /// <summary>오른팔 비키기의 마지막 값(확인용, 찍기의 BOSS_CLEAR_LOG).</summary>
        public string ClearDebug { get; private set; } = "";
        /// <summary>켜면 ClearDebug를 적는다(찍기에서만. 게임에서는 틱마다 글자를 만들지 않는다).</summary>
        public static bool ClearLog;
        Vector3 swordClearAxis = -Vector3.forward;

        /// <summary>
        /// 서 있기에서 빌린 오른팔(대검)도 다리에서 비킨다(2026-12-12): 구조물 던지기에서 몸을 숙여 집는 동안 빌린 오른팔이 오른허벅지 속으로 4.6m 들어갔다.
        /// 왼팔(ClearLeftArm)과 같이, 아래팔이 허벅지에 너무 가까우면 위팔을 어깨에서 다리 반대쪽(보스의 오른쪽 바깥)으로 벌리기만 한다.
        /// </summary>
        void ClearSwordArm(float dt)
        {
            float want = 0f;
            var upper = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
            if (upper != null && flurryArc > 0.001f)
                upper.rotation = Quaternion.AngleAxis(flurryArc, transform.up + transform.right * 0.5f) * upper.rotation;
            // 헛쳐 박힌 대검을 쥐고 주저앉은 동안(MS_ground_strike)도 비킨다: 오른팔뚝이 오른허벅지 속으로 4m 들어간 채 2.8초 있었다(2026-12-12).
            bool stuck = whiffStuck.Has && ShownClip == whiffStuck.clip;
            // 자세가 무너져 대검을 땅에 짚고 꿇은 동안(AN_break, AN_break_rise)도: 짚은 칼날이 오른정강이에 붙어 2.5초 있었다(2026-12-12).
            bool kneelArm = kneeling && kneel != null && (ShownClip == kneel || ShownClip == kneelRise);
            // 마무리의 일격을 맞고 비틀비틀 물러나는 동안(쓰러짐 동작의 앞부분)도: 대검이 오른허리에서 두 다리 앞을 가로질러 땅 가까이 늘어져
            // 2.7초 동안 허벅지와 정강이를 지나갔다(2026-12-13). 땅에 등이 닿기 전까지만.
            bool dyingArm = death != null && ShownClip == death && deathTime > death.length * deathClearFrom && deathTime < death.length * deathClearUntil;
            bool bladeCheck = stuck || kneelArm || dyingArm;
            // 포가 터져 몸을 꺾는 동안: 대검 든 오른아래팔이 오른허벅지에 0.4초 붙었다(Blender로 팔을 앞으로 내민 뒤에도 1.8m, 2026-12-13). 팔뚝만 본다.
            bool deflectArm = (burstHitting && burstHit != null && ShownClip == burstHit) || afterClash || clashRiseLeft > 0f;
            float clearWeight = bladeCheck || deflectArm ? 1f : swordArmWeight;
            if (armClearLegs && upper != null && (hasFreeArm && swordArmWeight > 0.001f || bladeCheck || deflectArm) && dt > 0f)
            {
                var lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (lower != null && hand != null)
                {
                    float worst = 0f; Vector3 armAt = Vector3.zero, push = Vector3.zero;
                    bool bladeWorst = false;
                    void Check(Vector3 a0, Vector3 a1, float gap, bool shins)
                    {
                        foreach (var leg in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
                        {
                            var thigh = animator.GetBoneTransform(leg);
                            var knee = animator.GetBoneTransform(leg == HumanBodyBones.LeftUpperLeg ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                            var foot = animator.GetBoneTransform(leg == HumanBodyBones.LeftUpperLeg ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                            if (thigh == null || knee == null) continue;
                            ClosestOnSegments(a0, a1, Vector3.Lerp(thigh.position, knee.position, 0.3f), knee.position, out var onArm, out var onLeg);
                            float deficit = gap - Vector3.Distance(onArm, onLeg);
                            if (deficit > worst) { worst = deficit; armAt = onArm; push = onArm - onLeg; bladeWorst = shins; }
                            if (!shins || foot == null) continue;
                            ClosestOnSegments(a0, a1, knee.position, foot.position, out onArm, out onLeg);
                            deficit = gap - Vector3.Distance(onArm, onLeg);
                            if (deficit > worst) { worst = deficit; armAt = onArm; push = onArm - onLeg; bladeWorst = true; }
                        }
                    }
                    // 박힌 대검을 쥔 동안은 더 넓게 비킨다(따라 도는 보정이라 목표에 다 못 미친다). 대검 선까지 보게 했더니 회전 베기를 헛친 뒤에는
                    // 팔이 허벅지 뒤쪽이라 팔을 뒤로 밀어 박힌 칼이 몸 뒤로 넘어갔다(2026-12-12). 팔뚝만 본다.
                    Check(lower.position, hand.position, stuck ? armLegGap * stuckClearScale : armLegGap, false);
                    // 땅에 박거나 짚은 대검은 칼날 선도 다리(허벅지, 정강이)에서 비킨다. 미는 쪽은 아래에서 정해 둔다(다리에서 먼 쪽으로 밀면 무릎을 피해 팔이 뒤로 돌아갔다).
                    // 칼날 방향(bladeAxis)은 대검을 쥔 손(this.hand) 기준이다. 사람형 오른손 뼈 기준으로 그렸더니 칼 선이 엉뚱한 데를 가리켜 다리에 걸린 칼을 못 찾았다.
                    if (bladeCheck && this.hand != null)
                        Check(this.hand.position, this.hand.position + this.hand.TransformDirection(bladeAxis).normalized * swordLength, bladeLegGap, true);
                    var lever = armAt - upper.position;
                    if (worst > 0f && lever.sqrMagnitude > 1f)
                    {
                        push.y = 0f;
                        push = (push.sqrMagnitude > 1e-4f ? push.normalized : Vector3.zero) + transform.right * 0.6f;
                        // 박힌 칼을 쥔 동안은 늘 앞(조금 바깥)으로 민다. 회전 베기를 헛친 뒤에는 오른발이 앞에 디뎌 무릎이 팔 앞에 올라와 있어,
                        // 다리에서 먼 쪽으로 밀었더니 팔이 뒤로 돌아가 박힌 칼이 몸 뒤로 넘어갔다(2026-12-12). 뛰어 내려찍기를 헛쳤을 때처럼 칼이 몸 앞 땅에 박힌다.
                        // 칼날이 걸렸으면 바깥으로 조금 앞으로: 뽑아 일어서며 칼이 오른다리를 따라 뒤로 누울 때는 앞으로 밀어도 다리를 못 벗어났다.
                        if (stuck) push = bladeWorst ? transform.right + transform.forward * 0.8f : transform.forward + transform.right * 0.3f;
                        // 꿇고 짚은 칼은 바깥(오른쪽)으로 조금 앞으로 민다.
                        if (kneelArm) push = transform.right + transform.forward * 0.3f;
                        // 물러나며 늘어진 대검은 몸 앞으로(조금 바깥) 밀어 다리 앞을 지나게 한다.
                        if (dyingArm || afterClash || clashRiseLeft > 0f) push = transform.forward + transform.right * 0.3f;
                        var axis = Vector3.Cross(lever, push);
                        if (axis.sqrMagnitude > 1e-6f)
                        {
                            swordClearAxis = Vector3.Slerp(swordClearAxis, axis.normalized, Mathf.Clamp01(dt * 8f)).normalized;
                            // 헛친 뒤 깊이 숙인 동안 45도 한도에서 막히면 긴 칼날이 발을 가로지른다.
                            float turn = worst / lever.magnitude * Mathf.Rad2Deg;
                            want = (stuck ? Mathf.Min(62f, turn * 1.45f) : Mathf.Min(45f, turn)) * clearWeight;
                        }
                    }
                }
            }
            // 손이 무릎을 지나며 가장 가까운 방향이 뒤집혀도 바깥으로 비키는 축은 유지한다.
            float pickup = armClearLegs ? PickUpWeight(0.205f, 0.32f) : 0f;
            if (pickup > 0f)
            {
                swordClearAxis = Vector3.Slerp(swordClearAxis, transform.forward, pickup).normalized;
                want = Mathf.Lerp(want, 54f, pickup);
            }
            swordClearAngle = Mathf.MoveTowards(swordClearAngle, want, armClearRate * Mathf.Max(dt, 0.0001f));
            if (ClearLog) ClearDebug = $"박힘 {(stuck ? 1 : 0)} 꿇음 {(kneelArm ? 1 : 0)} 쓰러짐 {(dyingArm ? 1 : 0)} 목표 {want:0.0}° 지금 {swordClearAngle:0.0}°";
            if (upper != null && swordClearAngle > 0.01f) upper.rotation = Quaternion.AngleAxis(swordClearAngle, swordClearAxis) * upper.rotation;
            // 몸을 숙이면서 같이 기운 칼끝이 두 번째 집기에서 앞에 내민 무릎 쪽으로 돌아오지 않게 한다.
            if (pickup > 0f && hand != null)
            {
                var wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (wrist != null)
                    wrist.rotation = Quaternion.AngleAxis(-15f * pickup, transform.right)
                                   * Quaternion.AngleAxis(43f * pickup, transform.up) * wrist.rotation;
            }

            // 위팔만으로 피하면 깊게 숙인 채 손잡이는 비켜도 칼끝은 발뒤꿈치 쪽으로 넘어간다.
            // 실제 궤적에서 잰 아래팔 회전 보정을 원본 구간과 섞어 칼날이 정강이 앞을 지나게 한다.
            if (!armClearLegs || upper == null) return;
            int stuckSlot = whiffStuck.Has ? SlotOf(whiffStuck.clip) : -1;
            bool stillPulling = stuckSlot >= 0 && eased[stuckSlot] > 0f;
            if (!stillPulling && !(deathOnBlow && death != null && ShownClip == death)) return;
            var forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (forearm == null) return;
            float u = stillPulling ? times[stuckSlot] / Mathf.Max(0.01f, whiffStuck.clip.length)
                                   : deathTime / Mathf.Max(0.01f, death.length);
            float amount = stillPulling ? Mathf.InverseLerp(0.42f, 0.54f, u)
                : Mathf.InverseLerp(0.15f, 0.27f, u) * Mathf.InverseLerp(0.73f, 0.655f, u);
            if (stillPulling) amount *= eased[stuckSlot];
            Vector3 rotation = stillPulling ? new Vector3(-30f, 0f, 0f) : new Vector3(-31f, 0f, -31f);
            var correction = Quaternion.AngleAxis(rotation.magnitude * Mathf.SmoothStep(0f, 1f, amount), transform.TransformDirection(rotation.normalized));
            forearm.rotation = correction * forearm.rotation;
        }

        void GripHands(float dt)
        {
            GripWeight = 0f;
            if (!Ready || !DrivesArms || hand == null || animator == null || !animator.isHuman) { gripHold = 0f; gripCap = 0f; return; }
            // 쓰러지는 동안에는 쥐지 않는다(넘어지며 팔을 휘젓는 자세마다 두 손이 붙었다 떨어진다).
            bool holds = twoHanded && !freeLeftArm && sword != null && sword.gameObject.activeInHierarchy && !LeftArmBusy() && (death == null || ShownClip != death);
            float rate = dt > 0f ? dt / gripBlend : 1f;
            gripHold = Mathf.MoveTowards(gripHold, holds ? 1f : 0f, rate);
            // 자세가 허락하는 몫: 줄 때는 빨리(gripRelease, 몸에 들어가지 않게), 늘 때는 천천히(gripBlend, 손이 휙 붙지 않게).
            float cap = gripHold > 0.001f ? GripAllowed(gripHold) : 0f;
            gripCap = Mathf.MoveTowards(gripCap, cap, cap < gripCap ? (dt > 0f ? dt / gripRelease : 1f) : rate);
            GripPut(gripCap);
        }

        /// <summary>
        /// 지금 자세(동작 그대로)에 두 손 쥐기를 건다(시간에 따라 섞지 않고 바로). weight는 쥐려는 몫이고, 실제로 쥐는 몫은 자세가 허락하는 만큼으로 줄어든다.
        /// 찍는 도구(BossMotionGrip)가 부른다. 돌려주는 값은 실제로 쥔 몫.
        /// </summary>
        public float PoseGrip(float weight)
        {
            GripPut(GripAllowed(weight));
            return GripWeight;
        }

        /// <summary>
        /// 이번 장에 쥘 수 있는 가장 큰 몫(0~weight)을 찾는다. 쥘 자리(GripSolve)로 두 팔을 옮겨 보고, 두 팔과 포가 동작 그대로일 때보다
        /// gripTolerance 넘게 몸통에 들어가면 몫을 반씩 줄여 다시 본다. 뼈는 찾기 전 그대로 돌려놓는다.
        /// </summary>
        float GripAllowed(float weight)
        {
            if (!gripLooked) GripLook();
            if (!gripReady || hand == null) return 0f;
            float most = Mathf.Min(Mathf.Clamp01(weight), GripSolve(out gripRightAt, out gripLeftAt, out gripHintUp));
            if (most <= 0.001f) return 0f;
            var saved = GripSave();
            // 점마다 따로 견준다: 어깨 옆 위팔처럼 동작 그대로도 몸에 붙어 있는 점이 있어, 가장 깊은 값 하나로 견주면 새로 박힌 아래팔을 놓친다.
            GripInside(gripBase);
            for (int k = 0; k < gripBase.Length; k++) gripBase[k] += gripTolerance;
            bool Fits(float share)
            {
                GripApply(Ease(share));
                GripInside(gripNow);
                GripRestore(saved);
                for (int k = 0; k < gripNow.Length; k++) if (gripNow[k] > gripBase[k]) return false;
                return true;
            }
            if (Fits(most)) return most;
            float lo = 0f, hi = most;
            for (int i = 0; i < 5; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Fits(mid)) lo = mid; else hi = mid;
            }
            return lo;
        }

        readonly float[] gripBase = new float[GripPoints], gripNow = new float[GripPoints];
        const int GripPoints = 13;

        static float Ease(float s) => s * s * (3f - 2f * s);

        void GripPut(float share)
        {
            GripWeight = 0f;
            if (share <= 0.001f || !gripReady) return;
            float w = Ease(Mathf.Clamp01(share));
            GripApply(w);
            GripWeight = w;
        }

        /// <summary>두 손목을 쥘 자리 쪽으로 w만큼 옮긴다. 위팔과 아래팔만 돌리고, 두 손의 방향은 동작 그대로 둔다(오른손 방향 = 대검 방향). 자세를 지어내지 않고 손의 자리만 정한다(발 고정과 같다).</summary>
        void GripApply(float w)
        {
            var m = gripChest.localToWorldMatrix;
            var x = m.MultiplyVector(gripX).normalized;
            var y = m.MultiplyVector(gripY).normalized;
            var rightRotation = hand.rotation;
            var leftRotation = gripLHand.rotation;
            // 팔꿈치는 몸 바깥쪽으로, 손이 높을수록 위로(손을 머리 위로 들면 팔꿈치도 든다).
            Reach(gripRUpper, gripRLower, hand, Vector3.Lerp(hand.position, gripRightAt, w), x + y * gripHintUp, w);
            hand.rotation = rightRotation;
            Reach(gripLUpper, gripLLower, gripLHand, Vector3.Lerp(gripLHand.position, gripLeftAt, w), -x + y * gripHintUp, w);
            gripLHand.rotation = leftRotation;
        }

        Quaternion[] GripSave() => new[] { gripRUpper.localRotation, gripRLower.localRotation, hand.localRotation, gripLUpper.localRotation, gripLLower.localRotation, gripLHand.localRotation };

        void GripRestore(Quaternion[] q)
        {
            gripRUpper.localRotation = q[0]; gripRLower.localRotation = q[1]; hand.localRotation = q[2];
            gripLUpper.localRotation = q[3]; gripLLower.localRotation = q[4]; gripLHand.localRotation = q[5];
        }

        /// <summary>
        /// 두 손으로 쥘 자리: 자루 가운데를 몸 한가운데(어깨 틀의 x = 0)로 옮기고, 대검 방향은 동작 그대로 둔다. 높이도 동작 그대로이되, 너무 높아 손이 닿지 않으면 gripLower까지 내린다.
        /// 앞뒤는 두 손목이 몸통 앞면보다 gripClear 앞이면서 두 팔이 닿는 범위 안에서, gripForward만큼 앞으로.
        /// 돌려주는 값은 들어맞음(0 = 손목이 닿지 않거나 몸 앞에 놓일 수 없음, 1 = 여유가 gripFade 이상). hintUp: 팔꿈치를 위로 드는 몫.
        /// </summary>
        float GripSolve(out Vector3 rightAt, out Vector3 leftAt, out float hintUp)
        {
            rightAt = hand.position; leftAt = gripLHand.position; hintUp = 0f;
            GripFrame(out var o, out var x, out var y, out var z);
            Vector3 Local(Vector3 w) { var d = w - o; return new Vector3(Vector3.Dot(d, x), Vector3.Dot(d, y), Vector3.Dot(d, z)); }
            Vector3 World(Vector3 l) => o + x * l.x + y * l.y + z * l.z;
            var along = hand.TransformDirection(bladeAxis).normalized;
            // 자루 가운데에서 오른손목까지(어깨 틀). 왼손목은 그 반대.
            var half = new Vector3(Vector3.Dot(along, x), Vector3.Dot(along, y), Vector3.Dot(along, z)) * (gripGap * 0.5f);
            var mid = Local(hand.position) - half;
            float reachR = (gripRLower.position - gripRUpper.position).magnitude + (hand.position - gripRLower.position).magnitude - gripSlack;
            float reachL = (gripLLower.position - gripLUpper.position).magnitude + (gripLHand.position - gripLLower.position).magnitude - gripSlack;
            var shoulderR = Local(gripRUpper.position);
            var shoulderL = Local(gripLUpper.position);
            // 머리 위로 높이 들었으면 몸 한가운데에서는 손이 닿지 않는다(내려치기를 다 든 자세: 오른손목이 어깨보다 9.7m 위, 닿는 높이는 8m 남짓).
            // 두 손목이 앞뒤로 gripFade만큼 여유를 두고 닿는 높이까지 자루를 내리되, gripLower까지만.
            float capY = mid.y;
            void Cap(Vector3 off, Vector3 shoulder, float reach)
            {
                float h2 = reach * reach - (off.x - shoulder.x) * (off.x - shoulder.x) - gripFade * gripFade;
                if (h2 > 0f) capY = Mathf.Min(capY, shoulder.y + Mathf.Sqrt(h2) - off.y);
            }
            Cap(half, shoulderR, reachR);
            Cap(-half, shoulderL, reachL);
            mid.y = Mathf.Max(capY, mid.y - gripLower);
            float need = float.NegativeInfinity, top = float.PositiveInfinity, reachRoom = float.PositiveInfinity;
            // 손목(자루 가운데 + off) 하나: 몸통 앞면보다 앞이어야 하고(need), 어깨에서 팔이 닿아야 한다(top). 둘 다 자루 가운데의 z로 적는다.
            // 앞뒤로 어디에 두어도 닿지 않으면(r2 < 0) top을 그만큼 뒤로 보내, 쥘 몫이 자세에 따라 끊기지 않고 줄게 한다.
            void Wrist(Vector3 off, Vector3 shoulder, float reach)
            {
                float wy = mid.y + off.y;
                need = Mathf.Max(need, GripFront(off.x, wy) + gripClear - off.z);
                float r2 = reach * reach - (off.x - shoulder.x) * (off.x - shoulder.x) - (wy - shoulder.y) * (wy - shoulder.y);
                float ahead = Mathf.Sign(r2) * Mathf.Sqrt(Mathf.Abs(r2));
                top = Mathf.Min(top, shoulder.z + ahead - off.z);
                // 그 높이와 옆자리에서 팔이 앞뒤로 움직일 수 있는 폭(반). 0 아래면 어디에 두어도 닿지 않는다.
                reachRoom = Mathf.Min(reachRoom, ahead);
            }
            Wrist(half, shoulderR, reachR);
            Wrist(-half, shoulderL, reachL);
            // 여유: 몸통 앞면과 팔이 닿는 끝 사이, 그리고 팔이 닿는 폭. 머리 위처럼 몸통이 없는 높이에서는 팔이 닿는 폭만 본다.
            float room = Mathf.Min(top - need, reachRoom);
            GripLast = new Vector4(mid.y, need, top, reachRoom);
            if (room <= 0f) return 0f;
            float at = Mathf.Lerp(Mathf.Clamp(mid.z, need, top), top, gripForward);
            var c = new Vector3(0f, mid.y, at);
            rightAt = World(c + half);
            leftAt = World(c - half);
            hintUp = Mathf.Clamp((mid.y - 2f) / 6f, -0.6f, 0.8f);
            return Mathf.Clamp01(room / gripFade);
        }

        void GripFrame(out Vector3 o, out Vector3 x, out Vector3 y, out Vector3 z)
        {
            var m = gripChest.localToWorldMatrix;
            o = m.MultiplyPoint3x4(gripOrigin);
            x = m.MultiplyVector(gripX).normalized;
            y = m.MultiplyVector(gripY).normalized;
            z = m.MultiplyVector(gripZ).normalized;
        }

        /// <summary>어깨 틀의 (x, y) 둘레 ±1칸에서 몸통이 가장 앞으로 나온 z. 몸통이 없으면 -무한.</summary>
        float GripFront(float px, float py)
        {
            int cx = Mathf.FloorToInt(px - GripLowX), cy = Mathf.FloorToInt(py - GripLowY);
            float best = float.NegativeInfinity;
            for (int i = cx - 1; i <= cx + 1; i++)
                for (int j = cy - 1; j <= cy + 1; j++)
                    if (i >= 0 && i < GripCellsX && j >= 0 && j < GripCellsY) best = Mathf.Max(best, gripFrontZ[i, j]);
            return best;
        }

        /// <summary>어깨 틀의 점 p(굵기 반 r)가 몸통 기둥 안으로 들어간 깊이(m). 둘레 ±1칸의 가장 앞과 가장 뒤 사이면 들어간 것.</summary>
        float GripDepth(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x - GripLowX), cy = Mathf.FloorToInt(p.y - GripLowY);
            float front = float.NegativeInfinity, back = float.PositiveInfinity;
            for (int i = cx - 1; i <= cx + 1; i++)
                for (int j = cy - 1; j <= cy + 1; j++)
                    if (i >= 0 && i < GripCellsX && j >= 0 && j < GripCellsY && gripFrontZ[i, j] > float.NegativeInfinity)
                    {
                        front = Mathf.Max(front, gripFrontZ[i, j]);
                        back = Mathf.Min(back, gripBackZ[i, j]);
                    }
            if (front == float.NegativeInfinity) return 0f;
            return Mathf.Max(0f, Mathf.Min(front + r - p.z, p.z - (back - r)));
        }

        /// <summary>지금 뼈 자리에서 두 팔(위팔 끝쪽, 팔꿈치, 아래팔 둘, 손목)과 왼팔뚝의 포(셋)가 몸통 기둥 안으로 들어간 깊이(m)를 점마다 depth에 적는다.</summary>
        void GripInside(float[] depth)
        {
            GripFrame(out var o, out var x, out var y, out var z);
            Vector3 Local(Vector3 w) { var d = w - o; return new Vector3(Vector3.Dot(d, x), Vector3.Dot(d, y), Vector3.Dot(d, z)); }
            int n = 0;
            void Arm(Transform upper, Transform lower, Transform wrist)
            {
                Vector3 s = upper.position, e = lower.position, w = wrist.position;
                depth[n++] = GripDepth(Local(Vector3.Lerp(s, e, 0.6f)), gripArmRadius);
                depth[n++] = GripDepth(Local(e), gripArmRadius);
                depth[n++] = GripDepth(Local(Vector3.Lerp(e, w, 0.35f)), gripArmRadius);
                depth[n++] = GripDepth(Local(Vector3.Lerp(e, w, 0.7f)), gripArmRadius);
                depth[n++] = GripDepth(Local(w), gripArmRadius);
            }
            Arm(gripRUpper, gripRLower, hand);
            Arm(gripLUpper, gripLLower, gripLHand);
            // 포는 왼팔뚝에 달려 있을 때만(막 전환에서 떨쳐 낸 뒤에는 뺀다).
            bool cannonOn = gripCannon != null && gripCannon.gameObject.activeInHierarchy && gripCannon.IsChildOf(gripLLower);
            for (int k = -1; k <= 1; k++)
                depth[n++] = cannonOn ? GripDepth(Local(gripCannon.TransformPoint(gripCannonCenter + gripCannonAxis * k)), gripCannonRadius) : 0f;
        }

        /// <summary>두 손 쥐기에 쓰는 뼈를 찾고, 몸통 기둥과 포의 크기를 한 번 잰다. 몸통은 피부의 바인드 자세(모델의 처음 자세)에서 잰다: 동작과 상관없이 같은 값.</summary>
        void GripLook()
        {
            gripLooked = true;
            if (animator == null || !animator.isHuman) return;
            Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);
            gripChest = Bone(HumanBodyBones.UpperChest);
            if (gripChest == null) gripChest = Bone(HumanBodyBones.Chest);
            gripLUpper = Bone(HumanBodyBones.LeftUpperArm); gripLLower = Bone(HumanBodyBones.LeftLowerArm); gripLHand = Bone(HumanBodyBones.LeftHand);
            gripRUpper = Bone(HumanBodyBones.RightUpperArm); gripRLower = Bone(HumanBodyBones.RightLowerArm);
            var hips = Bone(HumanBodyBones.Hips);
            if (gripChest == null || gripLUpper == null || gripLLower == null || gripLHand == null || gripRUpper == null || gripRLower == null || hips == null) return;
            // 가슴 뼈와 두 어깨 관절의 바인드 자리(월드): 그 뼈가 든 피부의 바인드 자세에서. 보스의 몸은 피부 여러 조각이다.
            var skins = new List<SkinnedMeshRenderer>();
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (skin.enabled && skin.sharedMesh != null) skins.Add(skin);
            Matrix4x4 chestBind = Matrix4x4.zero;
            bool haveChest = false, haveLeft = false, haveRight = false;
            Vector3 left = Vector3.zero, right = Vector3.zero;
            foreach (var skin in skins)
            {
                var bones = skin.bones;
                var binds = skin.sharedMesh.bindposes;
                var toWorld = skin.transform.localToWorldMatrix;
                for (int i = 0; i < bones.Length && i < binds.Length; i++)
                {
                    if (bones[i] == gripChest && !haveChest) { chestBind = toWorld * binds[i].inverse; haveChest = true; }
                    if (bones[i] == gripLUpper && !haveLeft) { left = (toWorld * binds[i].inverse).MultiplyPoint3x4(Vector3.zero); haveLeft = true; }
                    if (bones[i] == gripRUpper && !haveRight) { right = (toWorld * binds[i].inverse).MultiplyPoint3x4(Vector3.zero); haveRight = true; }
                }
            }
            if (!haveChest) return;
            // 바인드 자세의 가슴 뼈 기준으로 지금 자리를 옮긴다(피부에 없는 뼈, 뼈에 붙은 메시).
            var nowToBind = chestBind * gripChest.worldToLocalMatrix;
            if (!haveLeft) left = nowToBind.MultiplyPoint3x4(gripLUpper.position);
            if (!haveRight) right = nowToBind.MultiplyPoint3x4(gripRUpper.position);
            var origin = (left + right) * 0.5f;
            var x = Vector3.ProjectOnPlane(right - left, Vector3.up).normalized;
            var y = Vector3.up;
            var z = Vector3.Cross(x, y);
            // 가슴 뼈 기준으로 적어 둔다: 상체를 숙이거나 틀면 틀도 같이 돈다.
            var chestFromWorld = chestBind.inverse;
            gripOrigin = chestFromWorld.MultiplyPoint3x4(origin);
            gripX = chestFromWorld.MultiplyVector(x); gripY = chestFromWorld.MultiplyVector(y); gripZ = chestFromWorld.MultiplyVector(z);
            // 몸통: 골반 아래의 뼈 가운데 어깨(쇄골)부터 팔, 넓적다리부터 다리를 뺀 것. 목과 머리는 넣는다(팔이 머리를 지나가지 않게).
            Transform Or(Transform first, Transform other) => first != null ? first : other;
            var cut = new List<Transform> { Or(Bone(HumanBodyBones.LeftShoulder), gripLUpper), Or(Bone(HumanBodyBones.RightShoulder), gripRUpper), Bone(HumanBodyBones.LeftUpperLeg), Bone(HumanBodyBones.RightUpperLeg) };
            bool Torso(Transform t)
            {
                if (t == null || !t.IsChildOf(hips)) return false;
                foreach (var c in cut) if (c != null && t.IsChildOf(c)) return false;
                return true;
            }
            gripFrontZ = new float[GripCellsX, GripCellsY];
            gripBackZ = new float[GripCellsX, GripCellsY];
            for (int i = 0; i < GripCellsX; i++)
                for (int j = 0; j < GripCellsY; j++) { gripFrontZ[i, j] = float.NegativeInfinity; gripBackZ[i, j] = float.PositiveInfinity; }
            void Add(Vector3 bindWorld)
            {
                var p = bindWorld - origin;
                int i = Mathf.FloorToInt(Vector3.Dot(p, x) - GripLowX), j = Mathf.FloorToInt(Vector3.Dot(p, y) - GripLowY);
                if (i < 0 || i >= GripCellsX || j < 0 || j >= GripCellsY) return;
                float pz = Vector3.Dot(p, z);
                gripFrontZ[i, j] = Mathf.Max(gripFrontZ[i, j], pz);
                gripBackZ[i, j] = Mathf.Min(gripBackZ[i, j], pz);
            }
            // 꼭짓점만 넣으면 넓은 장갑판(꼭짓점이 몇 개뿐인 큰 삼각형) 자리가 비어 팔이 그 칸으로 지나간다. 삼각형 면 위의 점까지 0.7m 간격으로 넣는다.
            void Fill(Vector3[] at, bool[] keep, int[] tris)
            {
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (!keep[a] || !keep[b] || !keep[c]) continue;
                    Vector3 pa = at[a], pb = at[b], pc = at[c];
                    float edge = Mathf.Max((pb - pa).magnitude, (pc - pb).magnitude, (pa - pc).magnitude);
                    int n = Mathf.Clamp(Mathf.CeilToInt(edge / 0.7f), 1, 40);
                    for (int i = 0; i <= n; i++)
                        for (int j = 0; i + j <= n; j++)
                            Add(pa + (pb - pa) * (i / (float)n) + (pc - pa) * (j / (float)n));
                }
            }
            foreach (var skin in skins)
            {
                var mesh = skin.sharedMesh;
                if (!mesh.isReadable) continue;
                var bones = skin.bones;
                var toWorld = skin.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                var weights = mesh.boneWeights;
                var at = new Vector3[verts.Length];
                var keep = new bool[verts.Length];
                bool whole = weights.Length != verts.Length && Torso(skin.rootBone);
                var torso = new bool[bones.Length];
                for (int b = 0; b < bones.Length; b++) torso[b] = Torso(bones[b]);
                for (int v = 0; v < verts.Length; v++)
                {
                    // 뼈 무게가 없는 피부는 뿌리 뼈 하나를 따른다.
                    int b = v < weights.Length ? weights[v].boneIndex0 : -1;
                    keep[v] = whole || (b >= 0 && b < torso.Length && torso[b]);
                    if (keep[v]) { at[v] = toWorld.MultiplyPoint3x4(verts[v]); Add(at[v]); }
                }
                Fill(at, keep, mesh.triangles);
            }
            foreach (var filter in animator.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = filter.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled || filter.sharedMesh == null || !filter.sharedMesh.isReadable || !Torso(filter.transform)) continue;
                var toBind = nowToBind * filter.transform.localToWorldMatrix;
                var verts = filter.sharedMesh.vertices;
                var at = new Vector3[verts.Length];
                var keep = new bool[verts.Length];
                for (int v = 0; v < verts.Length; v++) { at[v] = toBind.MultiplyPoint3x4(verts[v]); keep[v] = true; Add(at[v]); }
                Fill(at, keep, filter.sharedMesh.triangles);
            }
            // 왼팔뚝의 포: 자리 좌표에서 메시들의 범위. 가장 긴 축을 따라 세 점, 굵기는 둘째로 긴 쪽의 반.
            foreach (var t in animator.GetComponentsInChildren<Transform>(true)) if (t.name == "Boss cannon") gripCannon = t;
            if (gripCannon != null)
            {
                var bounds = new Bounds();
                bool any = false;
                foreach (var filter in gripCannon.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    var mb = filter.sharedMesh.bounds;
                    var toMount = gripCannon.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = toMount.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                        if (!any) { bounds = new Bounds(corner, Vector3.zero); any = true; } else bounds.Encapsulate(corner);
                    }
                }
                if (any)
                {
                    var e = bounds.extents;
                    int longest = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
                    gripCannonCenter = bounds.center;
                    gripCannonAxis = Vector3.zero; gripCannonAxis[longest] = e[longest];
                    float a = longest == 0 ? e.y : e.x, b2 = longest == 2 ? e.y : e.z;
                    gripCannonRadius = Mathf.Max(a, b2);
                }
                else gripCannon = null;
            }
            gripReady = true;
        }

        /// <summary>
        /// a(위팔) → b(아래팔) → c(손목)를 돌려 c를 target에 놓는다. 팔꿈치는 동작이 굽힌 축(경첩)으로만 접고 편다. 닿지 않으면 그쪽으로 다 편다.
        /// 그다음 팔 전체를 어깨→target 축으로 돌려 팔꿈치가 hint 쪽을 보게 한다(twist 몫만큼. 손목 자리는 그대로).
        /// </summary>
        static void Reach(Transform a, Transform b, Transform c, Vector3 target, Vector3 hint, float twist)
        {
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float ab = (pb - pa).magnitude, bc = (pc - pb).magnitude;
            if (ab < 1e-4f || bc < 1e-4f) return;
            float want = Mathf.Clamp((target - pa).magnitude, Mathf.Abs(ab - bc) + 1e-3f, ab + bc - 1e-3f);
            // 1) 팔꿈치를 경첩대로 접거나 편다(경첩 축은 지금 굽은 면에 수직. 곧게 펴져 있으면 hint 쪽으로 접는 면).
            var hinge = Vector3.Cross(pb - pa, pc - pb);
            if (hinge.sqrMagnitude < 1e-6f) hinge = Vector3.Cross(pb - pa, hint);
            if (hinge.sqrMagnitude > 1e-8f)
            {
                hinge.Normalize();
                float now = Vector3.Angle(pa - pb, pc - pb);
                float goal = Mathf.Acos(Mathf.Clamp((ab * ab + bc * bc - want * want) / (2f * ab * bc), -1f, 1f)) * Mathf.Rad2Deg;
                b.rotation = Quaternion.AngleAxis(now - goal, hinge) * b.rotation;
            }
            // 2) 어깨에서 팔 전체를 target 쪽으로.
            a.rotation = Quaternion.FromToRotation(c.position - pa, target - pa) * a.rotation;
            // 3) 어깨→target 축으로 팔 전체를 돌려 팔꿈치가 hint 쪽을 보게.
            var axis = target - pa;
            if (twist > 0f && axis.sqrMagnitude > 1e-6f)
            {
                var elbow = Vector3.ProjectOnPlane(b.position - pa, axis);
                var toward = Vector3.ProjectOnPlane(hint, axis);
                if (elbow.sqrMagnitude > 1e-6f && toward.sqrMagnitude > 1e-6f)
                {
                    // 팔꿈치가 hint의 거의 반대쪽이면 도는 방향이 장마다 뒤집혀 팔이 튄다. 135도부터 180도까지 도는 몫을 0으로 줄인다.
                    float angle = Vector3.SignedAngle(elbow, toward, axis);
                    float keep = Mathf.Clamp01((180f - Mathf.Abs(angle)) / 45f);
                    a.rotation = Quaternion.AngleAxis(angle * twist * keep, axis) * a.rotation;
                }
            }
        }

        // ── 움직임 기록(개발 빌드·에디터 전용) ──
        // 실행 인자 -bossTrace <파일>: 실제로 도는 게임에서 프레임마다 보스의 뼈가 얼마나 빨리 도는지, 그 빠르기가 앞 프레임에서 얼마나 갑자기 바뀌었는지를 적는다.
        // 동작이 튀는(멈칫거리는) 곳을 눈대중이 아니라 숫자로 찾으려는 것이다. 칸: 시간, 단계, 공격, 튼 동작, 가장 빠른 뼈의 빠르기(도/초)와 이름, 빠르기가 가장 크게 바뀐 양(도/초)과 이름.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string tracePath;
        bool traceAsked;
        Transform[] traceBones;
        Quaternion[] traceLast;
        float[] traceSpeed;
        GruntAttack traceAttack;
        readonly List<string> traceLines = new List<string>();

        void Trace()
        {
            if (!traceAsked)
            {
                traceAsked = true;
                var args = System.Environment.GetCommandLineArgs();
                int at = System.Array.IndexOf(args, "-bossTrace");
                if (at >= 0 && at + 1 < args.Length) tracePath = args[at + 1];
            }
            if (tracePath == null || !Ready || !graph.IsValid() || Time.deltaTime <= 0f) return;
            if (traceBones == null)
            {
                var list = new List<Transform>();
                if (animator.isHuman)
                    for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                    {
                        // 손가락은 뺀다.
                        if (i >= (int)HumanBodyBones.LeftThumbProximal && i <= (int)HumanBodyBones.RightLittleDistal) continue;
                        var bone = animator.GetBoneTransform((HumanBodyBones)i);
                        if (bone != null) list.Add(bone);
                    }
                traceBones = list.ToArray();
                traceLast = new Quaternion[traceBones.Length];
                traceSpeed = new float[traceBones.Length];
                for (int i = 0; i < traceBones.Length; i++) traceLast[i] = traceBones[i].localRotation;
                traceLines.Add("time	step	attack	clip	fastest	fastest_bone	jump	jump_bone");
                return;
            }
            float fastest = 0f, jump = 0f; string fastestBone = "", jumpBone = "";
            for (int i = 0; i < traceBones.Length; i++)
            {
                var now = traceBones[i].localRotation;
                float speed = Quaternion.Angle(traceLast[i], now) / Time.deltaTime;
                float change = Mathf.Abs(speed - traceSpeed[i]);
                if (speed > fastest) { fastest = speed; fastestBone = traceBones[i].name; }
                if (change > jump) { jump = change; jumpBone = traceBones[i].name; }
                traceLast[i] = now; traceSpeed[i] = speed;
            }
            string clip = current >= 0 && current < clips.Count ? clips[current].name : "";
            traceLines.Add($"{Time.time:0.000}	{lastStep}	{traceAttack}	{clip}	{fastest:0}	{fastestBone}	{jump:0}	{jumpBone}");
        }

        void OnApplicationQuit()
        {
            if (tracePath != null && traceLines.Count > 0) System.IO.File.WriteAllLines(tracePath, traceLines);
        }
#else
        void Trace() { }
#endif

        void PlaceSword()
        {
            if (!Ready || !DrivesArms || sword == null || hand == null) return;
            var along = hand.TransformDirection(bladeAxis).normalized;
            var edge = hand.TransformDirection(edgeAxis);
            sword.SetPositionAndRotation(hand.position + along * (swordLength * 0.5f), Quaternion.LookRotation(along, edge));
        }
    }
}
