using System;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스의 발을 땅에 묶는다(2026-12-05 선우: "발바닥 전체가 바닥에 딱 붙고 몸 위주로 움직여야 한다").
    /// 받은 동작은 사람의 검술이라 벨 때마다 발을 떼고 옮긴다. 여기서는 동작을 다 입힌 뒤에, 묶인 발의 발바닥을 디딘 자리에 평평하게 놓고
    /// 다리(윗마디, 아랫마디)를 그 자리에 맞춰 굽힌다. 몸통과 팔은 동작 그대로다. 자세를 새로 짓지 않는다: 발의 자리만 정한다.
    /// 묶인 채로는 다리가 닿지 않거나(몸이 밀려났다) 몸이 발에서 너무 돌아갔을 때만 한 발씩 옮겨 디딘다(무겁게, 낮게).
    /// 몸을 한 바퀴 돌리며 베는 동작처럼 골반이 빠르게 도는 동안은 묶을 수 없어서 풀어 준다. 다만 그 동작에 걸음을 넣은 구간(<see cref="pivot"/>, 회전 베기)은
    /// 풀지 않고 걸음을 따른다: 축발은 박힌 채 발 방향만 돌고, 다른 발이 들려 돌아가 디딘다.
    /// <see cref="BossMotion"/>이 어느 발을 묶을지 정하고(<see cref="Want"/>), 뼈가 다 움직인 뒤(LateUpdate)에 <see cref="Apply"/>를 부른다.
    /// </summary>
    [Serializable]
    public class BossFootLock
    {
        [Tooltip("끄면 동작 그대로 둔다.")] public bool enabled = true;
        [Min(0.05f), Tooltip("묶고 푸는 데 걸리는 시간(초).")] public float blendSeconds = 0.3f;
        [Range(0.8f, 1f), Tooltip("골반에서 디딘 자리까지가 다리 길이의 이 비율을 넘으면 골반을 그쪽으로 당긴다(다리가 펴져 늘어나지 않게).")] public float reach = 0.96f;
        [Min(0f), Tooltip("골반을 당길 수 있는 한도(m). 이보다 더 멀면 발을 옮겨 디딘다.")] public float pull = 2.5f;
        [Min(1f), Tooltip("골반을 당기는 거리가 바뀌는 빠르기의 한도(m/초).")] public float pullRate = 10f;
        Vector3 lastShift;
        [Range(10f, 180f), Tooltip("발끝이 몸의 정면에서 이만큼(도) 넘게 돌아가 있으면 옮겨 디딘다.")] public float twist = 70f;
        [Min(0.05f), Tooltip("옮겨 디디는 데 걸리는 시간(초)과 그때 발이 뜨는 높이(m).")] public float stepSeconds = 0.5f;
        [Min(0f)] public float stepHeight = 1.4f;
        [Min(10f), Tooltip("골반이 이보다 빨리(도/초) 돌면(몸을 돌리며 베는 동작) 그동안은 발을 풀어 준다. 옮겨 디디는 것으로는 따라가지 못해 다리가 꼬인다. 절반 아래로 느려지면 다시 묶는다.")]
        public float spinRate = 170f;
        [Tooltip("동작이 넣은 걸음을 따를 때: 동작 속 발목이 서 있을 때보다 이만큼(m) 넘게 들리면 들린 것으로 보고, touchDown(m) 아래로 내려오면 그 자리에 평평하게 다시 묶는다. 들고 내리는 데 freeSeconds(초).")]
        public float liftOff = 0.8f;
        public float touchDown = 0.3f;
        [Min(0.5f), Tooltip("들린 발이 들린 높이(liftOff) 아래에서 이보다 느리면(m/초) 디딘 것으로 본다. 도는 걸음 구간과, 걸음 구간이 끝난 뒤에만. "
                 + "동작 속 디딘 발이 사람형으로 옮기며 게임의 땅보다 0.4m쯤 떠 있어 touchDown 아래로 내려오지 않고 끝까지 떠 있던 발이 있었다(회전 베기, 2026-12-11).")]
        public float restSpeed = 10f;
        [Min(0.02f)] public float freeSeconds = 0.15f;
        [Min(0.02f), Tooltip("차는 발(동작 자리 그대로)이 디딘 자리에서 동작 자리로 넘어가는 시간(초). 서 있기와 동작의 발 자리가 몇 m 달라서 짧으면 다리가 확 튄다.")]
        public float kickBlendSeconds = 0.45f;

        /// <summary>동작이 넣은 걸음을 따르는 방법.</summary>
        public enum Follow : byte
        {
            /// <summary>따르지 않는다(디딘 자리에 묶어 둔다).</summary>
            None,
            /// <summary>
            /// 옮긴 만큼(반걸음): 지금 디딘 자리에서, 동작 속 발이 들린 뒤 옮겨 간 만큼 옮겨 디딘다. 서 있기와 공격 동작은 발 너비가 달라서(서 있기의 오른발이 4m 더 뒤)
            /// 동작 속 자리를 그대로 따르면 물러서는 걸음이 제자리걸음이 되거나 발이 건너뛴다.
            /// </summary>
            Relative,
            /// <summary>동작 자리 그대로(차는 발): 들려 있는 동안은 묶음을 풀어 동작이 놓은 자리에 둔다. 닿는 거리가 동작대로 나온다.</summary>
            Absolute,
        }
        /// <summary>
        /// 지금 동작의 이 구간에 그 발의 걸음이 들어 있다(반걸음 내디디는 발차기, 오른발을 물려 받치는 내려치기, 차는 발). <see cref="BossMotion"/>이 정한다.
        /// 2026-12-11 선우: 발을 붙이라는 것은 발바닥이 땅과 수평이라는 뜻이지 못 움직이게 하라는 것이 아니다. 큰 동작은 발을 옮겨 몸을 받친다.
        /// 동작이 발을 들면 따르고, 내려놓으면 그 자리에 다시 묶는다. 땅에 있는 동안은 묶여 있어 미끄러지지 않는다.
        /// </summary>
        [NonSerialized] public Follow followLeft, followRight;
        /// <summary>몸을 크게 틀어도 도는 공격으로 보지 않는다(발을 풀지 않는다). 시작 자세를 잡는 동안 <see cref="BossMotion"/>이 켠다(2026-12-11).</summary>
        [NonSerialized] public bool noSpin;
        /// <summary>서 있는 동안: 제자리에서 너무 벗어난 발을 옮겨 디딘다(<see cref="strayDistance"/>). <see cref="BossMotion"/>이 켠다(2026-12-11).</summary>
        [NonSerialized] public bool tidy;
        [Min(1f), Tooltip("서 있는 동안 발이 제자리(골반 아래, 처음 자세의 발 너비)에서 이만큼(m) 넘게 벗어나 있으면 옮겨 디딘다.")] public float strayDistance = 5f;
        /// <summary>0보다 크면 strayDistance 대신 쓴다. 쳐내지거나 막혀 밀려나는 동안 <see cref="BossMotion"/>이 줄인다(2026-12-12).</summary>
        [NonSerialized] public float stray;
        /// <summary>
        /// 몸을 한 바퀴 돌리는 동작에 넣은 걸음을 따르는 중(<see cref="BossMotion"/>이 걸음 구간의 pivot으로 켠다, 2026-12-11).
        /// 도는 동안에도 발을 풀지 않는다. 디딘 발은 자리는 박힌 채 발 방향만 동작을 따라 돈다(축발로 돌기). 발 고정이 스스로 옮겨 디디지 않는다(동작의 걸음이 이끈다).
        /// </summary>
        [NonSerialized] public bool pivot;
        // 돌진에서 돌아 베기로 넘어가며 들려 있던 왼발을 다음 축발 자리로 가져가는 정도.
        [NonSerialized] public float turnPlant;
        [NonSerialized] public float falling;
        [Min(30f), Tooltip("축발로 돌 때 발 방향이 동작을 따라 도는 빠르기의 한도(도/초). 몸은 한 바퀴를 1.1초에 돈다(초당 330도).")] public float pivotTurnRate = 720f;
        /// <summary>
        /// 걷기·옆걸음·달리기 동작을 트는 중(<see cref="BossMotion"/>이 켠다, 2026-12-13). 두 발 다 동작 자리 그대로 따르되(<see cref="Follow.Absolute"/>)
        /// 땅을 딛는 동안은 묶여 있다. 들고 내리는 것은 <see cref="walkBlendSeconds"/>로 빠르게 하고, 발 고정이 스스로 옮겨 디디지 않는다(동작의 걸음이 이끈다).
        /// 예전에는 걷는 동안 발을 통째로 풀어, 땅을 딛는 발이 초당 2~5m(옆걸음은 14~20m) 미끄러지고 걷기 시작할 때 디딘 발이 3m 끌렸다.
        /// </summary>
        [NonSerialized] public bool walking;
        [NonSerialized] public bool charging, entering, takingOff, landing;
        [Min(0.1f), Tooltip("점프 중 이 높이(m) 아래에서 발목과 발끝을 지면과 나란히 맞추기 시작한다.")]
        public float jumpLevelHeight = 11f;
        [Min(0.02f), Tooltip("걸을 때 들린 발이 묶인 자리에서 동작 자리로 넘어가는 시간(초). 한 걸음이 1초 안팎이라 차는 발(kickBlendSeconds)처럼 느리면 다 넘어가기 전에 디딘다.")]
        public float walkBlendSeconds = 0.12f;
        [Min(0.05f), Tooltip("걸을 때는 동작 속 발목이 이만큼(m) 들리면 놓는다(liftOff 대신, touchDown보다 커야 한다). 뒤꿈치가 들리는 동안 0.8m까지 땅 높이에 붙들었더니 " +
                 "다리가 모자라 골반이 0.4초에 1.9m 끌려 내려갔다가 놓는 틱에 한 번에 솟았다(2026-12-13).")]
        public float walkLiftOff = 0.45f;
        [Min(0.5f), Tooltip("걷는 동안 동작 속 디딘 발(땅에 있다)이 묶인 자리에서 이만큼(m) 넘게 떨어지면 그 자리로 한 걸음 옮겨 딛는다(다른 발이 땅에 있을 때만). " +
                 "서 있다 걷기 시작할 때 섞이는 0.4초 동안 동작 속 오른발이 땅에 붙은 채 13m 옮겨 갔는데, 묶인 발은 옛 자리에 남아 다리가 펴진 채 3초 끌렸다(2026-12-13).")]
        public float walkStray = 3f;

        [Serializable]
        public class Foot
        {
            public Transform upper, lower, foot, toes;
            [Tooltip("모델의 처음 자세(발바닥이 평평하다)에서 보스 기준 발의 방향, 발가락의 자세, 발목의 높이(m), 발의 자리.")]
            public Quaternion restInRoot = Quaternion.identity, toesRest = Quaternion.identity;
            public float ankleHeight;
            public Vector3 home;
            [NonSerialized] public float weight, want;
            [NonSerialized] public bool planted;
            [NonSerialized] public Vector3 at, stepFrom, stepTo;
            [NonSerialized] public Quaternion rotation = Quaternion.identity, stepFromRotation = Quaternion.identity, stepToRotation = Quaternion.identity;
            [NonSerialized] public float stepTime = -1f;
            // 제자리에서 벗어나 옮겨 디디는 걸음(서 있는 동안, 밀려나는 동안): 디딜 자리를 틱마다 다시 잡는다(몸이 걸음 사이에도 움직인다).
            [NonSerialized] public bool homing;
            // 동작의 걸음을 따라 들려 있다(followLeft·followRight). relative면 옮긴 만큼, 아니면 동작 자리 그대로.
            // free: 들린 정도(0~1, 들고 내릴 때 부드럽게). liftAnim·liftAt: 들린 순간 동작 속 발의 자리와 디뎌 있던 자리.
            [NonSerialized] public bool lifted, relative;
            [NonSerialized] public float free;
            [NonSerialized] public Vector3 liftAnim, liftAt;
            // 지난 틱의 동작 속 발 자리, 골반 기준(들린 발이 멈췄는지 보려고).
            [NonSerialized] public Vector3 lastAnim;
            [NonSerialized] public bool hasLastAnim;
            // 지난 틱에 맞춘 무릎이 굽는 쪽(빠르기 한도를 두려고).
            [NonSerialized] public Vector3 lastPole;
            [NonSerialized] public bool hasPole;
            // 지난 두 틱의 동작 속 발 자리(보스 기준, 다리를 맞추기 전)와, Foot IK가 켜지거나 꺼지며 동작 속 발이 건너뛴 만큼(보스 기준, 거두는 중).
            [NonSerialized] public Vector3 anim1, anim2, rebase;
            // 이번 틱의 동작 속 발 자리(땅 좌표)와 높이, 걷는 동안 동작 속 디딘 발을 따라 옮겨 딛는 중인가.
            [NonSerialized] public Vector3 animAt;
            [NonSerialized] public float animHeight;
            [NonSerialized] public bool chasing;
            [NonSerialized] public int animSeen;
            [NonSerialized] public float rebaseLeft;
            [NonSerialized] public float releaseTime, softness;
            /// <summary>묶음이 풀린 정도: 동작 자리 그대로 따를 때만 푼다(옮긴 만큼 따를 때는 묶인 자리를 옮긴다).</summary>
            public float Loose => relative ? 0f : free;
            public bool Stepping => stepTime >= 0f;
            public bool Bound => upper != null && lower != null && foot != null;
        }

        public Foot left = new Foot(), right = new Foot();
        [SerializeField] Transform hips;
        float spinFade = 1f, spinSpeed;
        Vector3 lastHipForward;
        bool spinning;
        [Min(1f), Tooltip("보스의 자리가 한 틱에 이보다(m) 많이 옮겨지면(규칙이 자리를 바로잡았다) 묶인 발을 지금 동작의 자리에 새로 디딘다. " +
                 "패턴 7(포격)이 끝나 다가오기에서 서 있기로 넘어갈 때 보스가 한 틱에 17m 옮겨졌는데 발은 옛 자리에 묶여 두 발이 한 틱에 18~21m 건너뛰었다(2026-12-12). " +
                 "뛰어 내려찍기·돌진은 한 틱에 3m 안쪽으로 간다.")]
        public float jumpDistance = 6f;
        Vector3 lastRoot;
        bool hasLastRoot;
        [Tooltip("묶지 않은 발도 땅 아래로 내려가지 않게 다리를 굽혀 받친다(2026-12-12). 사람형으로 옮긴 동작 속 발이 게임 땅보다 0.8m 낮은 동작이 많아, " +
                 "묶음이 풀리는 틱에 발이 0.8m 떨어지고 다시 묶이는 틱에 0.8m 튀어 올랐다(던지기 끝, 돌진 시작, 걷기 전후).")]
        public bool keepAboveGround = true;
        [Min(30f), Tooltip("무릎이 굽는 쪽이 바뀌는 빠르기의 한도(도/초). 동작 속 다리가 거의 펴지거나 비틀릴 때 무릎이 한 틱에 옆으로 3.6m 넘어갔다(패턴 7 모아 쏘기, 2026-12-12).")]
        public float kneeTurnRate = 360f;
        /// <summary>확인용(찍기의 궤적 기록, 2026-12-13): 이번 틱에 골반을 당긴 거리(m), 발마다 다리를 묶인 자리에 맞춘 정도(0~1).</summary>
        public float HipShift { get; private set; }
        public float LockOf(Foot f) => f.planted ? f.weight * spinFade * (1f - f.Loose) : 0f;
        /// <summary>옮겨 디딘 횟수(발소리와 먼지).</summary>
        public int Steps { get; private set; }
        /// <summary>지금 발이 묶여 있는 정도(0~1, 두 발 가운데 큰 쪽). 확인용.</summary>
        public float Weight => Mathf.Max(left.weight, right.weight) * spinFade;

        /// <summary>
        /// 그 발의 발바닥 전체가 지금 땅에 닿아 있나(확인용. 발 고정을 꺼도 잴 수 있다):
        /// 발목이 서 있을 때의 높이에서 tolerance(m) 안이고, 발바닥이 4도 넘게 기울지 않았고, 발가락이 꺾이지 않았다.
        /// </summary>
        public bool IsFlat(Foot f, Transform root, float tolerance = 0.5f)
        {
            if (!f.Bound || root == null) return false;
            if (Mathf.Abs(f.foot.position.y - (root.position.y + f.ankleHeight)) > tolerance) return false;
            if (Vector3.Angle(f.foot.rotation * (Quaternion.Inverse(f.restInRoot) * Vector3.up), Vector3.up) > 4f) return false;
            return f.toes == null || Quaternion.Angle(f.toes.localRotation, f.toesRest) < 8f;
        }

        /// <summary>뼈를 알려 준다. 부르는 순간의 자세(모델의 처음 자세: 발바닥이 평평하게 땅에 있다)를 기준으로 삼는다. root는 보스의 발밑(땅 높이, 보스가 보는 방향).</summary>
        public void Bind(Animator animator, Transform root)
        {
            if (animator == null || !animator.isHuman || root == null) return;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            BindFoot(left, animator, root, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            BindFoot(right, animator, root, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
        }

        static void BindFoot(Foot f, Animator animator, Transform root, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, HumanBodyBones toes)
        {
            f.upper = animator.GetBoneTransform(upper); f.lower = animator.GetBoneTransform(lower);
            f.foot = animator.GetBoneTransform(foot); f.toes = animator.GetBoneTransform(toes);
            if (!f.Bound) return;
            f.restInRoot = Quaternion.Inverse(root.rotation) * f.foot.rotation;
            if (f.toes != null) f.toesRest = f.toes.localRotation;
            f.ankleHeight = f.foot.position.y - root.position.y;
            f.home = Quaternion.Inverse(root.rotation) * (f.foot.position - root.position);
        }

        [Min(0.05f), Tooltip("Foot IK가 켜지거나 꺼지는 틱에 동작 속 발이 건너뛴 만큼을 거두는 시간(초).")] public float rebaseSeconds = 0.3f;
        [NonSerialized] bool rebaseNext;
        /// <summary>
        /// 이번 틱에 Foot IK가 켜지거나 꺼졌다(<see cref="BossMotion"/>이 부른다, 2026-12-13). 동작마다 Foot IK를 켜고 끄는데, 섞이기 시작하거나 다 섞인 틱에
        /// 한 번에 바뀌어서 묶이지 않은 발(들린 발)이 한 틱에 3~4m 건너뛰었다(옆걸음 → 패턴 1 첫 내려치기). 그 틱의 건너뜀을 잡아 두고 rebaseSeconds에 걸쳐 거둔다.
        /// </summary>
        public void Rebase() => rebaseNext = true;

        /// <summary>이번 프레임에 묶을 발. 걷는 동안, 뛰거나 미끄러져 들어오는 공격, 쓰러질 때는 풀어 둔다.</summary>
        public void Want(bool leftFoot, bool rightFoot)
        {
            left.want = leftFoot ? 1f : 0f;
            right.want = rightFoot ? 1f : 0f;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>골반이 보는 쪽(두 다리가 붙은 자리를 잇는 선에 수직).</summary>
        Vector3 HipForward(Transform root)
        {
            var across = Flat(right.upper.position - left.upper.position);
            var forward = Vector3.Cross(across, Vector3.up);
            return forward.sqrMagnitude > 1e-6f ? forward.normalized : root.forward;
        }

        /// <summary>발이 지금 가리키는 쪽(땅에 눕힌 것).</summary>
        static Vector3 FootForward(Foot f, Transform root)
        {
            // 처음 자세에서 보스의 정면을 가리키던 발 기준의 방향.
            var local = Quaternion.Inverse(f.restInRoot) * Vector3.forward;
            var forward = Flat(f.foot.rotation * local);
            return forward.sqrMagnitude > 1e-6f ? forward.normalized : root.forward;
        }

        static Quaternion FlatRotation(Foot f, Vector3 forward) => Quaternion.LookRotation(forward, Vector3.up) * f.restInRoot;

        /// <summary>지금 동작이 발을 둔 자리에 그대로 묶는다(발바닥은 평평하게, 높이는 땅).</summary>
        static void PlantHere(Foot f, Transform root)
        {
            var p = f.foot.position;
            f.at = new Vector3(p.x, root.position.y + f.ankleHeight, p.z);
            f.rotation = FlatRotation(f, FootForward(f, root));
            f.planted = true;
            f.stepTime = -1f;
            f.chasing = false;
        }

        /// <summary>뼈가 다 움직인 뒤에 부른다.</summary>
        public void Apply(Transform root, float dt)
        {
            if (!enabled || hips == null || !left.Bound || !right.Bound || root == null) return;
            // Foot IK가 바뀐 틱: 동작 속 발(보스 기준)이 지난 두 틱의 움직임으로 짐작한 자리에서 건너뛴 만큼을 잡아 두고,
            // 거두는 동안 동작 속 발을 그만큼 옮겨 둔다(아래는 옮긴 발을 동작으로 본다). 자리가 크게 옮겨진 틱은 짐작이 맞지 않아 건너뛴다.
            bool jumped = hasLastRoot && dt > 0f && (root.position - lastRoot).sqrMagnitude > jumpDistance * jumpDistance;
            foreach (var f in new[] { left, right })
            {
                var now = root.InverseTransformPoint(f.foot.position);
                if (rebaseNext && !jumped && f.animSeen >= 2)
                {
                    var gap = (2f * f.anim1 - f.anim2) - now;
                    if (root.TransformVector(gap).sqrMagnitude > 0.04f) { f.rebase = gap; f.rebaseLeft = 1f; }
                }
                f.anim2 = f.anim1; f.anim1 = now; f.animSeen = Mathf.Min(f.animSeen + 1, 2);
                if (f.rebaseLeft <= 0f) continue;
                f.rebaseLeft = Mathf.Max(0f, f.rebaseLeft - (dt > 0f ? dt / rebaseSeconds : 1f));
                float k = f.rebaseLeft * f.rebaseLeft * (3f - 2f * f.rebaseLeft);
                if (k > 0f) Solve(f, f.foot.position + root.TransformVector(f.rebase) * k, f.foot.rotation, 1f, root, HipForward(root), kneeTurnRate * dt, false);
            }
            rebaseNext = false;
            ApplyFeet(root, dt);
            if (falling <= 0f && !pivot && !charging && !takingOff && !landing)
            {
                SeparateStep(left, right, root, dt);
                SeparateStep(right, left, root, dt);
            }
            LevelForGround(left, root);
            LevelForGround(right, root);
            ProtectSole(left, root);
            ProtectSole(right, root);
        }

        // 발목을 잇는 거리만으로는 긴 앞코가 반대 발의 뒤꿈치를 밟는지 알 수 없다.
        // 뒤꿈치와 앞코 사이에서 가장 가까운 곳을 찾아 들린 발의 경로만 비킨다.
        void SeparateStep(Foot f, Foot other, Transform root, float dt)
        {
            if ((!f.lifted && !f.Stepping) || !other.planted) return;
            var at = f.foot.position;
            float height = at.y - GroundHeight(f, root);
            float range = f.ankleHeight;
            if (height < 0.01f || height > range * 2f) return;
            var forward = FootForward(f, root);
            var support = FootForward(other, root);
            var a = Flat(at);
            var b = Flat(other.foot.position);
            BossMotion.ClosestOnSegments(a - forward * range * 0.46f, a + forward * range * 1.34f,
                b - support * range * 0.46f, b + support * range * 1.34f, out var x, out var y);
            float overlap = 2.62f * range - (x - y).magnitude;
            if (overlap <= 0f) return;
            float weight = Mathf.SmoothStep(0f, 1f, height / 0.58f) *
                Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(range, 2f * range, height));
            var away = (x - y + (a - b) * 0.15f).normalized;
            Solve(f, at + away * (Mathf.Min(range, overlap) * weight), f.foot.rotation, 1f, root,
                HipForward(root), kneeTurnRate * dt, false);
        }

        // 발 고정이 섞이는 중에는 발목은 땅 위에 있어도 앞코나 뒤꿈치가 먼저 파고든다.
        // 발목에서 장갑 모서리까지의 길이로 현재 높이에서 가능한 기울기를 제한한다.
        void ProtectSole(Foot f, Transform root)
        {
            if (!keepAboveGround || falling > 0f || (!charging && !takingOff && !landing && f.want <= 0f && f.weight <= 0f)) return;
            float height = Mathf.Max(0f, f.foot.position.y - GroundHeight(f, root));
            float radius = 2.45f * f.ankleHeight;
            if (height >= radius || radius < 0.01f) return;
            float angle = Mathf.Asin(height / radius) * Mathf.Rad2Deg;
            var flat = FlatRotation(f, FootForward(f, root));
            f.foot.rotation = Quaternion.RotateTowards(flat, f.foot.rotation, angle);
            if (f.toes != null)
                f.toes.localRotation = Quaternion.RotateTowards(f.toesRest, f.toes.localRotation, angle * 0.25f);
        }

        // 착지 틱에 발목을 한 번에 25도 꺾지 않도록 공중에서부터 발바닥을 편다.
        // 동작이 정한 발끝의 수평 방향과 무릎의 궤적은 그대로 둔다.
        void LevelForGround(Foot f, Transform root)
        {
            bool jumping = takingOff || landing;
            if (!jumping && falling <= 0f && !(f.lifted && f.releaseTime > 0f)) return;
            float start = jumping ? jumpLevelHeight : f.ankleHeight + touchDown;
            float height = f.foot.position.y - root.position.y - f.ankleHeight;
            if (jumping && height >= start) return;
            float k = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(touchDown, start, height));
            var flat = FlatRotation(f, FootForward(f, root));
            // 뒤로 물러설 때 발목만 지면 위에 있으면 장갑 앞코가 땅을 뚫는다. 넘어지면 발끝도 함께 들린다.
            if (falling > 0f)
            {
                k = falling * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0f, 5f, height));
                f.foot.rotation = Quaternion.Slerp(f.foot.rotation, flat, k);
            }
            else if (jumping) f.foot.rotation = Quaternion.Slerp(f.foot.rotation, flat, k);
            else
            {
                // 걸을 때는 발을 드는 높이에 맞춰 발끝이 땅을 파고들지 않는 각도까지만 기울인다.
                // 걸음 초반 발목이 빠르게 솟아도 보정이 갑자기 풀리지 않는다.
                float length = f.toes != null ? Vector3.Distance(f.foot.position, f.toes.position) : f.ankleHeight;
                float tilt = Mathf.Atan2(Mathf.Max(0f, height), Mathf.Max(0.01f, length)) * Mathf.Rad2Deg;
                f.foot.rotation = Quaternion.RotateTowards(flat, f.foot.rotation, tilt);
            }
            if (f.toes != null) f.toes.localRotation = Quaternion.Slerp(f.toes.localRotation, f.toesRest, k);
        }

        float ReleaseTime(Vector3 target, Vector3 from) =>
            Mathf.Clamp(Flat(target - from).magnitude / 48f, walkBlendSeconds, 0.32f);

        void ApplyFeet(Transform root, float dt)
        {
            // 자리가 한 틱에 크게 옮겨졌으면 옛 자리에 묶인 발을 버리고 지금 동작이 둔 자리에 새로 디딘다.
            if (hasLastRoot && dt > 0f && (root.position - lastRoot).sqrMagnitude > jumpDistance * jumpDistance)
                foreach (var f in new[] { left, right })
                {
                    f.lifted = false; f.free = 0f; f.hasLastAnim = false;
                    f.softness = 0f;
                    if (f.planted) PlantHere(f, root);
                }
            lastRoot = root.position; hasLastRoot = true;
            float rate = dt / Mathf.Max(0.01f, blendSeconds);
            var hipForward = HipForward(root);
            // 골반이 빠르게 도는 동안(돌면서 베는 동작)은 묶지 않는다. 다리가 꼬인다. 천천히 트는 것은 묶은 채로 한 발씩 옮겨 디뎌 따라간다.
            if (dt > 0f && lastHipForward != Vector3.zero)
                spinSpeed = Mathf.Lerp(spinSpeed, Vector3.Angle(lastHipForward, hipForward) / dt, Mathf.Clamp01(dt * 15f));
            lastHipForward = hipForward;
            // 빠르게 돌아도 조금만 도는 것(가로 베기의 허리, 포의 반동)은 묶은 채로 받는다. 묶인 발에서 많이 돌아갔을 때만 푼다.
            float offFeet = 0f;
            foreach (var f in new[] { left, right })
                if (f.planted) offFeet = Mathf.Max(offFeet, Vector3.Angle(Flat(f.rotation * (Quaternion.Inverse(f.restInRoot) * Vector3.forward)), hipForward));
            if (spinSpeed > spinRate && offFeet > twist * 0.8f) spinning = true; else if (spinSpeed < spinRate * 0.5f) spinning = false;
            // 도는 동작에 걸음이 들어 있으면 풀지 않고 그 걸음을 따른다(축발은 박혀 돌고 다른 발이 돌아가 디딘다).
            // 걷기 시작에 상체가 빠르게 돌아도 걷는 동작이 어느 발을 들지 정한다.
            if (noSpin || pivot || walking) spinning = false;
            // 시간이 멈춰 있으면(dt = 0) 실행 중에는 그대로 두고, 에디터에서 사진을 찍을 때만 바로 맞춘다.
            float jump = Application.isPlaying ? 0f : 1f;
            spinFade = Mathf.MoveTowards(spinFade, spinning ? 0f : 1f, dt > 0f ? rate * 1.5f : jump);
            foreach (var f in new[] { left, right })
            {
                // 점프가 끝나기 전에 공격이 닿을 수도 있다. 아직 공중인 발을 그 아래 땅으로
                // 끌어내리거나, 착지 전의 수평 좌표에 묶지 않는다.
                float height = f.foot.position.y - root.position.y - f.ankleHeight;
                bool airborne = landing && !f.planted && height > touchDown;
                // 도약할 때도 동작이 발을 들기 전까지는 지지발이다. 두 발을 동시에 풀면
                // 두 번째 점프의 왼발이 땅에 닿은 채 4m 끌린다.
                bool supported = takingOff && f.planted && f.weight >= 1f && height < walkLiftOff;
                float change = takingOff ? dt / Mathf.Max(0.02f, freeSeconds) : rate;
                float desired = supported ? 1f : airborne ? 0f : f.want;
                f.weight = Mathf.MoveTowards(f.weight, desired, dt > 0f ? change : jump);
                if ((f.weight <= 0f && f.want <= 0f) || spinFade <= 0f) f.planted = false;
                else if (!airborne && f.want > 0f && !f.planted && spinFade > 0f) PlantHere(f, root);
            }
            // 동작이 넣은 걸음을 따른다: 동작 속 발이 들리면 따르고, 내려오면 내려놓은 자리에 평평하게 다시 묶는다.
            // 지금 발의 자리는 동작이 막 입힌 것이다(아래에서 다리를 굽히기 전). 들린 채 구간이 끝나도(공격이 막혀 다음 일격으로 건너뛰었다) 내려올 때까지 따른다:
            // 공중에서 묶으면 발이 그 아래 땅으로 끌려 내려간다.
            foreach (var f in new[] { left, right })
            {
                var follow = f == left ? followLeft : followRight;
                var support = f == left ? right : left;
                // 뒷걸음이나 축을 바꾸는 도중에는 다른 발을 먼저 디딘다. 달릴 때만 두 발이 같이 뜬다.
                bool supported = !walking || charging || !support.Stepping && !support.lifted;
                var anim = f.foot.position;
                // GS_slash_4는 보스가 전진하며 등을 보일 때 오른발이 왼쪽으로 돌아 나간다.
                // 돌진에서 들린 왼발을 그대로 내리면 오른쪽 정강이가 그 발목을 통과한다.
                // 디디기 전 공중에서만, 돌아선 뒤의 왼쪽 고관절 아래를 향해 발을 옮긴다.
                if (f == left && turnPlant > 0f && f.lifted && !f.relative)
                {
                    float halfWidth = Flat(right.upper.position - left.upper.position).magnitude * 0.5f;
                    float across = Vector3.Dot(anim - root.position, root.right);
                    anim += root.right * (Mathf.Max(0f, halfWidth - across) * turnPlant);
                }
                // 옆걸음을 마치고 전후진으로 바꿀 때 디딘 발 앞코를 밟지 않도록 옮기는 발의 궤적만 벌린다.
                if (walking && !pivot && !charging && !entering && f.lifted && support.planted && !support.lifted && !support.Stepping)
                {
                    var along = support.rotation * (Quaternion.Inverse(support.restInRoot) * Vector3.forward);
                    var outward = f == left ? -root.right : root.right;
                    var heel = Flat(anim);
                    var other = Flat(support.at);
                    var toe = FootForward(f, root) * f.ankleHeight * 1.45f;
                    var otherToe = Flat(along) * support.ankleHeight * 1.45f;
                    BossMotion.ClosestOnSegments(heel, heel + toe, other, other + otherToe, out var a, out var b);
                    float need = 1.9f * f.ankleHeight - (a - b).magnitude;
                    if (need > 0f)
                    {
                        var away = ((a - b).normalized + outward).normalized;
                        anim += away * Mathf.Min(need * 1.1f, 2.6f);
                    }
                }
                float height = anim.y - (root.position.y + f.ankleHeight);
                // 골반 기준으로 잰다: 게임은 무게 중심을 제자리에 두므로 도는 동안 골반이 초당 15m로 맴돌아, 동작 속에서 디딘 발도 땅 위로는 그만큼 움직인다.
                f.animAt = anim; f.animHeight = height;
                // 헛친 점프에서 먼저 내려온 발은 내려온 자리에서 받친다. 반대쪽 무릎은 원래 속도로 굽힌다.
                if (landing && f.planted && f.want > 0f && height <= touchDown) f.weight = 1f;
                var animRel = anim - hips.position;
                float animSpeed = dt > 0f && f.hasLastAnim ? Flat(animRel - f.lastAnim).magnitude / dt : float.MaxValue;
                f.lastAnim = animRel; f.hasLastAnim = true;
                bool down = height < touchDown || (pivot || follow == Follow.None) && height < liftOff && animSpeed < restSpeed;
                if (f.lifted && (!f.planted || down))
                {
                    f.lifted = false;
                    if (f.planted)
                    {
                        if (f.relative) { var to = f.liftAt + Flat(anim - f.liftAnim); f.at = new Vector3(to.x, root.position.y + f.ankleHeight, to.z); f.stepTime = -1f; }
                        else
                        {
                            // 다 풀리기 전에(free < 1) 다시 디디면 지금 보이는 자리(묶인 자리와 동작 자리 사이)에 디딘다. 동작 자리에 바로 디뎠더니
                            // 덜 풀린 만큼 발이 한 틱에 7.7m 건너뛰었다(패턴 9 물러나기 시작, 2026-12-13). 다 풀렸으면 동작 자리 그대로다.
                            float held = f.weight * spinFade * (1f - f.free);
                            held = held * held * (3f - 2f * held);
                            var shownAt = Vector3.Lerp(anim, f.at, held);
                            PlantHere(f, root);
                            f.at = new Vector3(shownAt.x, root.position.y + f.ankleHeight, shownAt.z);
                            // 발이 닿은 뒤에도 free만큼 원본을 섞으면 몇 틱 동안 놓은 발이 다시 끌린다.
                            if (f.releaseTime > 0f) { f.free = 0f; f.releaseTime = 0f; }
                        }
                    }
                }
                // 축발은 느릴 때 liftOff 아래에서 디딘다. 그보다 낮은 walkLiftOff로 떼면
                // 두 높이 사이에서 매 틱 디뎠다 떼기를 반복해 골반까지 떨린다.
                else if (!f.lifted && supported && follow != Follow.None && f.planted && !f.Stepping && height > (walking && !pivot ? walkLiftOff : liftOff))
                {
                    // 걷기로 넘어갈 때 이미 디딘 발과 동작 속 발이 멀리 떨어져 있으면
                    // 발을 한꺼번에 풀지 않는다. 다음 공격을 들어도 이 걸음은 같은 속도로 끝낸다.
                    f.releaseTime = walking ? ReleaseTime(anim, f.at) : 0f;
                    f.lifted = true; f.relative = follow == Follow.Relative;
                    f.liftAnim = anim; f.liftAt = new Vector3(f.at.x, root.position.y + f.ankleHeight, f.at.z);
                }
                // 도는 걸음(pivot)은 한 걸음이 0.3~0.4초라 차는 발처럼 천천히 넘어가면 다 넘어가기 전에 디뎌서, 디디는 순간 발이 동작 자리로 튄다.
                float blendTime = f.lifted && !f.relative && !pivot ? (walking ? walkBlendSeconds : kickBlendSeconds) : freeSeconds;
                if (f.lifted && f.releaseTime > 0f && !pivot) blendTime = f.releaseTime;
                f.free = Mathf.MoveTowards(f.free, f.lifted ? 1f : 0f, dt > 0f ? dt / blendTime : jump);
                // 옮긴 만큼: 디뎌 있던 자리에서 동작 속 발이 옮겨 간 만큼 옮기고, 동작만큼 든다(들고 내리는 순간은 부드럽게).
                if (f.lifted && f.relative)
                    f.at = f.liftAt + Flat(anim - f.liftAnim) + Vector3.up * (Mathf.Max(0f, height) * f.free);
                // 축발로 돌기: 디딘 자리는 그대로, 발의 방향만 동작의 발을 따라 돈다(발바닥은 평평하게). 몸이 150도 넘게 도는 동안 발이 그대로면 다리가 꼬인다.
                // 초당 pivotTurnRate도까지만 돈다: 걸음 구간에 들어서는 순간 서 있던 발 방향에서 동작의 발 방향으로 한 틱에 30도 홱 돌았다.
                if (pivot && f.planted && !f.lifted && !f.Stepping)
                    f.rotation = dt > 0f ? Quaternion.RotateTowards(f.rotation, FlatRotation(f, FootForward(f, root)), pivotTurnRate * dt) : FlatRotation(f, FootForward(f, root));
            }
            HipShift = 0f;
            if (!left.planted && !right.planted)
            {
                // 당기던 골반도 바뀌는 빠르기 한도 안에서 놓는다(아래 pullRate).
                lastShift = dt > 0f ? Vector3.MoveTowards(lastShift, Vector3.zero, pullRate * dt) : Vector3.zero;
                if (lastShift.sqrMagnitude > 1e-8f) hips.position += lastShift;
                HipShift = lastShift.magnitude;
                foreach (var f in new[] { left, right }) AboveGround(f, root, hipForward, dt);
                return;
            }

            // 다리가 닿지 않으면 골반을 디딘 자리 쪽으로 당긴다.
            var shift = Vector3.zero;
            foreach (var f in new[] { left, right })
            {
                // 걸음을 따라 들린 발은 골반을 당기지 않는다(몸이 걸음을 이끈다). 들리는 만큼(free) 천천히 놓는다: 들리는 틱에 한 번에 놓으면
                // 그동안 당겨져 있던 골반이 한 틱에 솟는다(걷기에서 1.9m, 2026-12-13).
                // 발을 뗀 뒤에는 떠오른 몸을 방금 디뎠던 자리로 끌어내리지 않는다.
                if (!f.planted || takingOff && f.weight < 1f) continue;
                float leg = Vector3.Distance(f.upper.position, f.lower.position) + Vector3.Distance(f.lower.position, f.foot.position);
                var to = f.at - f.upper.position;
                float over = to.magnitude - leg * reach;
                if (over > 0f) shift += to.normalized * over * f.weight * spinFade * (1f - f.free);
            }
            shift = Vector3.ClampMagnitude(shift, pull);
            // 당기는 거리는 초당 pullRate(m)까지만 바뀐다: 당기던 발이 들리거나 옮겨 디뎌 당김이 0.1초에 2.5m 풀리면 골반이 한 번에 솟았다(패턴 10 물러나기 시작, 2026-12-13).
            if (dt > 0f) shift = Vector3.MoveTowards(lastShift, shift, pullRate * dt);
            lastShift = shift;
            if (shift.sqrMagnitude > 1e-8f) hips.position += shift;
            HipShift = shift.magnitude;

            // 그래도 닿지 않거나 몸이 발에서 너무 돌아갔으면 한 발씩 옮겨 디딘다.
            // 옮겨 디딜 자리: 지금 골반 아래, 처음 자세의 발 너비로, 몸이 보는 쪽을 향해.
            var facing = Quaternion.LookRotation(hipForward, Vector3.up);
            var under = Flat((left.upper.position + right.upper.position) * 0.5f);
            Vector3 Home(Foot f) => under + facing * new Vector3(f.home.x, 0f, f.home.z - (left.home.z + right.home.z) * 0.5f);
            foreach (var f in new[] { left, right })
            {
                var other = f == left ? right : left;
                if (!f.planted) continue;
                if (f.Stepping)
                {
                    // 밀려나는 동안 뗀 걸음은 디딜 자리를 몸을 따라 다시 잡는다. 뗄 때 한 번만 정했더니 걸음 사이 몸이 3m 더 밀려나
                    // 제자리에 다시 디디고 한 번 더 걸었다(쳐내져 밀려날 때, 2026-12-12).
                    if (f.homing && tidy)
                    {
                        var to = Home(f);
                        f.stepTo = new Vector3(to.x, root.position.y + f.ankleHeight, to.z);
                        f.stepToRotation = FlatRotation(f, hipForward);
                    }
                    // 걷는 동안 동작 속 디딘 발을 따라 옮겨 딛는 걸음은 디딜 자리를 동작 속 발 자리로 틱마다 다시 잡는다(섞이는 동안 그 발이 아직 움직인다).
                    // 그사이 동작이 그 발을 들면 옮겨 딛기를 그만두고 동작의 걸음을 따른다(끝까지 땅 쪽 자리를 쫓았더니 다른 발과 엇갈려 골반이 0.3초에 2m 출렁였다, 옆걸음 시작).
                    if (f.chasing && walking && f.animHeight > walkLiftOff && (charging || !other.lifted))
                    {
                        f.stepTime = -1f; f.chasing = false;
                        f.releaseTime = ReleaseTime(f.animAt, f.at);
                        f.lifted = true; f.relative = false; f.liftAnim = f.animAt; f.liftAt = f.at;
                        continue;
                    }
                    if (f.chasing) f.stepTo = new Vector3(f.animAt.x, root.position.y + f.ankleHeight, f.animAt.z);
                    float duration = f.chasing && (entering || charging) ? Mathf.Min(stepSeconds, 0.28f) : stepSeconds;
                    f.stepTime += dt / Mathf.Max(0.05f, duration);
                    float k = Mathf.Clamp01(f.stepTime);
                    float ease = k * k * (3f - 2f * k);
                    // 제자리에서 자세를 바꿀 때 디딜 곳이 축발과 겹치면 들린 발만 바깥으로 보낸다.
                    // 2막 전환에서 몸을 돌리는 동안 양쪽 정강이 장갑이 서로 들어갔다.
                    var target = f.stepTo;
                    if (!f.chasing && other.planted && !other.lifted)
                    {
                        var gap = Flat(target - other.at);
                        // 발끝이 반대쪽을 보면 두 뒤꿈치가 마주 온다. 한 방향일 때보다 그만큼 더 벌린다.
                        var stepToe = f.stepToRotation * (Quaternion.Inverse(f.restInRoot) * Vector3.forward);
                        var supportToe = other.rotation * (Quaternion.Inverse(other.restInRoot) * Vector3.forward);
                        float heels = Flat(stepToe * f.ankleHeight - supportToe * other.ankleHeight).magnitude;
                        float shortfall = Flat(right.upper.position - left.upper.position).magnitude + heels - gap.magnitude;
                        if (shortfall > 0f)
                        {
                            var away = Flat(f.stepFrom - other.at).normalized;
                            var outward = (gap.normalized + away * 0.8f).normalized;
                            target += outward * shortfall;
                        }
                    }
                    f.at = Vector3.Lerp(f.stepFrom, target, ease) + Vector3.up * (stepHeight * Mathf.Sin(Mathf.PI * k));
                    f.rotation = Quaternion.Slerp(f.stepFromRotation, f.stepToRotation, ease);
                    if (k >= 1f) { f.stepTime = -1f; f.chasing = false; Steps++; }
                    continue;
                }
                // 걷는 동안: 발 고정이 스스로 옮겨 딛지 않고 동작의 걸음을 따른다. 다만 동작 속 디딘 발이 땅 위로 묶인 자리에서 멀어지면(서기 → 걷기로 섞이는 동안)
                // 다른 발이 땅에 있을 때 그 자리로 한 걸음 옮겨 딛는다.
                if (walking)
                {
                    if (f == left && turnPlant > 0f) continue;
                    if (f.weight < 0.99f || f.lifted || f.free > 0f || other.Stepping || other.lifted || other.free > 0f || f.animHeight > touchDown) continue;
                    if (Vector3.Distance(Flat(f.at), Flat(f.animAt)) < (entering ? walkStray * 0.45f : walkStray)) continue;
                    f.stepFrom = f.at; f.stepFromRotation = f.rotation;
                    f.homing = false; f.chasing = true;
                    f.stepTo = new Vector3(f.animAt.x, root.position.y + f.ankleHeight, f.animAt.z);
                    f.stepToRotation = FlatRotation(f, FootForward(f, root));
                    f.stepTime = 0f;
                    continue;
                }
                // 동작의 걸음을 따르는 동안은 스스로 옮겨 디디지 않는다(두 발이 함께 뜬다). 도는 걸음 구간(pivot)은 끝까지 동작이 이끈다.
                if (pivot || walking || f.weight < 0.99f || other.Stepping || f.lifted || other.lifted || f.free > 0f || other.free > 0f) continue;
                float leg = Vector3.Distance(f.upper.position, f.lower.position) + Vector3.Distance(f.lower.position, f.foot.position);
                bool far = Vector3.Distance(f.upper.position, f.at) > leg * Mathf.Lerp(reach, 1f, 0.5f);
                var toes = f.rotation * (Quaternion.Inverse(f.restInRoot) * Vector3.forward);
                bool turned = Vector3.Angle(Flat(toes), hipForward) > twist;
                var home = Home(f);
                // 서 있는 동안(tidy) 발이 제자리에서 strayDistance 넘게 벗어나 있으면 옮겨 디딘다. 회전 베기 뒤 두 발이 16m 벌어진 채 남아
                // 다음 패턴의 첫 내려치기에서 받치는 걸음이 시작될 때 골반이 한 틱에 1.3m 튀었다(2026-12-11).
                bool strayed = tidy && Vector3.Distance(Flat(f.at), home) > (stray > 0f ? stray : strayDistance);
                if (!far && !turned && !strayed) continue;
                f.stepFrom = f.at; f.stepFromRotation = f.rotation;
                f.homing = strayed && !far && !turned; f.chasing = false;
                f.stepTo = new Vector3(home.x, root.position.y + f.ankleHeight, home.z);
                f.stepToRotation = FlatRotation(f, hipForward);
                f.stepTime = 0f;
            }

            foreach (var f in new[] { left, right })
            {
                float w = f.planted ? f.weight * spinFade * (1f - f.Loose) : 0f;
                // 풀고 묶는 순간에 다리 길이 보정이 한 틱에 켜지거나 사라지지 않게 한다.
                f.softness = Mathf.MoveTowards(f.softness, walking && (f.Stepping || f.lifted || f.free > 0f) ? 1f : 0f,
                    dt > 0f ? dt * 9f : 1f);
                // 골반을 지지발 쪽으로 낮춰도 옮기는 발은 원래 궤적을 따른다.
                // 골반을 따라 같이 내려갔다가 디디는 순간 5m 이상 되돌아오는 일을 막는다.
                if (f.planted && f.lifted && f.releaseTime > 0f)
                {
                    float release = Mathf.SmoothStep(0f, 1f, f.free);
                    Vector3 goal = Vector3.Lerp(f.at, f.animAt, release);
                    goal.y = Mathf.Max(goal.y, root.position.y + f.ankleHeight + stepHeight * Mathf.Sin(Mathf.PI * f.free));
                    // 땅에 닿기 전에 발바닥부터 평평하게 돌린다. 달리기에서 찌르기로 넘어가며
                    // 발끝이 뒤로 젖혀지는 동작은 발목의 원래 방향과 섞어 뒤집힘을 막는다.
                    float floatWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(touchDown, stepHeight + touchDown, f.animHeight));
                    var airborne = charging ? Quaternion.Slerp(FlatRotation(f, root.forward), f.foot.rotation, 0.45f) : f.foot.rotation;
                    var roll = Quaternion.Slerp(FlatRotation(f, FootForward(f, root)), airborne, floatWeight);
                    var direction = Quaternion.Slerp(f.rotation, roll, release);
                    Solve(f, goal, direction, 1f, root, hipForward,
                        kneeTurnRate * dt, false, f.softness * (1f - release), true);
                    continue;
                }
                if (w <= 0.001f) { AboveGround(f, root, hipForward, dt); continue; }
                Solve(f, f.at, f.rotation, w * w * (3f - 2f * w), root, hipForward, kneeTurnRate * dt, true,
                    f.softness * Mathf.Clamp01(w * 4f));
            }
        }

        // 서서 잰 발목 기준보다 발바닥 장갑이 아래에 있다. 발을 뗄 때에도 같은 높이를 쓴다.
        float GroundHeight(Foot f, Transform root) =>
            root.position.y + f.ankleHeight * (1.035f - 0.011f * falling);

        /// <summary>묶지 않은 발: 동작 속 발이 땅 아래로 내려가 있으면 그 자리 위 땅 높이로 받친다(발 방향과 발가락은 동작 그대로). 묶인 발을 맞출 때도 땅 아래로는 내리지 않으므로
        /// 묶고 푸는 동안 높이가 이어진다. 땅 위에 있으면 동작 그대로 둔다.</summary>
        void AboveGround(Foot f, Transform root, Vector3 hipForward, float dt)
        {
            float ground = GroundHeight(f, root);
            var c = f.foot.position;
            // 달리면서 두 동작이 섞일 때 공중에 있는 무릎도 같은 방향 제한을 받는다.
            if (charging && dt > 0f)
            {
                Solve(f, c, f.foot.rotation, 1f, root, hipForward, kneeTurnRate * dt, false);
                return;
            }
            if (!keepAboveGround || c.y >= ground - 0.01f) { f.hasPole = false; return; }
            Solve(f, new Vector3(c.x, ground, c.z), f.foot.rotation, 1f, root, hipForward, kneeTurnRate * dt, false);
        }

        /// <summary>
        /// from 방향을 to 방향으로 돌리는 회전. 보통은 가장 작은 회전(FromToRotation과 같다)이다.
        /// 두 방향이 거의 정반대이면 가장 작은 회전의 축이 정해지지 않아 프레임마다 아무 쪽으로나 돌고, 다리가 한 틱에 170도 넘게 비틀렸다
        /// (2026-12-05 땅 울림: 구른 발이 높이 들려 있다가 다시 땅에 묶이는 순간). 그때는 무릎이 굽는 면에 수직인 축(hinge)으로 돈다.
        /// </summary>
        static Quaternion Aim(Vector3 from, Vector3 to, Vector3 hinge)
        {
            if (from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return Quaternion.identity;
            from.Normalize(); to.Normalize();
            var axis = Vector3.Cross(from, to);
            if (axis.sqrMagnitude > 0.04f || Vector3.Dot(from, to) > 0f) return Quaternion.FromToRotation(from, to);
            // 거의 정반대: 굽는 면의 축을 from에 수직으로 맞춰 그 축으로 돈다.
            hinge -= Vector3.Project(hinge, from);
            if (hinge.sqrMagnitude < 1e-8f) return Quaternion.FromToRotation(from, to);
            hinge.Normalize();
            float angle = Vector3.SignedAngle(from, to - Vector3.Project(to, hinge), hinge);
            return Quaternion.AngleAxis(angle, hinge);
        }

        /// <summary>다리 두 마디를 굽혀 발목을 target에 놓고 발을 rotation으로 돌린다. 무릎이 굽는 쪽은 동작의 것을 따른다.</summary>
        void Solve(Foot f, Vector3 target, Quaternion rotation, float w, Transform root, Vector3 hipForward, float maxKneeTurn, bool flattenToes, float softReach = 0f, bool guideKnee = false)
        {
            Vector3 a = f.upper.position, b = f.lower.position, c = f.foot.position;
            var animated = f.foot.rotation;
            var goal = Vector3.Lerp(c, target, w);
            // 묶인 발은 땅 아래로 내려가지 않는다(동작끼리 섞이는 동안 발이 땅에 1m 묻혔다, 2026-12-11).
            goal.y = Mathf.Max(goal.y, GroundHeight(f, root));
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c);
            var reachTo = goal - a;
            float d = Mathf.Clamp(reachTo.magnitude, Mathf.Abs(ab - bc) + 0.01f, ab + bc - 0.01f);
            // 옮기는 발에만 적용한다. 다리가 완전히 펴지는 곳에서 무릎 변위의 기울기가
            // 무한대로 커지므로, 마지막 8%부터 다리 길이에 서서히 가까워지게 한다.
            if (softReach > 0f)
            {
                float limit = ab + bc - 0.01f, zone = 0.08f * limit;
                float excess = reachTo.magnitude - (limit - zone);
                if (excess > 0f && zone > 0f)
                    d = Mathf.Lerp(d, limit - zone * Mathf.Exp(-excess / zone), softReach * softReach);
            }
            var direction = reachTo.sqrMagnitude > 1e-8f ? reachTo.normalized : Vector3.down;
            // 완전히 디딘 발이 다리 길이의 한계에 닿으면 먼저 수직으로 뗀다.
            // 옆으로 끌지 않고, 발이 들린 뒤에는 원래 방향으로 부드럽게 이어 간다.
            float over = reachTo.magnitude - d;
            if (flattenToes && over > 0f && over < 1.1f && direction.y < -0.45f)
            {
                var horizontal = Flat(reachTo);
                float depth = d * d - horizontal.sqrMagnitude;
                if (depth > 0f)
                {
                    var vertical = (horizontal - Vector3.up * Mathf.Sqrt(depth)) / d;
                    float pin = Mathf.SmoothStep(1f, 0f, over / 1.1f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.45f, -0.65f, direction.y));
                    direction = Vector3.Slerp(direction, vertical, pin);
                }
            }
            var leg = c - a;
            var legDirection = leg.sqrMagnitude > 1e-8f ? leg.normalized : Vector3.down;
            var pole = (b - a) - Vector3.Project(b - a, legDirection);
            // 동작에서 다리가 거의 펴져 있으면 무릎이 굽는 쪽이 뚜렷하지 않아 프레임마다 뒤집힐 수 있다. 그럴수록 "몸이 보는 쪽"을 따른다.
            float trust = Mathf.Clamp01(pole.magnitude / Mathf.Max(0.01f, ab * 0.2f));
            // 옮기는 발의 발끝과 무릎이 서로 반대로 돌아가지 않도록 뼈의 원래 굽힘과 섞는다.
            if (guideKnee)
            {
                Vector3 forward = Flat(rotation * (Quaternion.Inverse(f.restInRoot) * Vector3.forward));
                if (forward.sqrMagnitude > 0.1f)
                {
                    hipForward = Vector3.Slerp(hipForward, forward.normalized, 0.5f);
                    trust *= 0.65f;
                }
            }
            var steady = hipForward - Vector3.Project(hipForward, direction);
            steady = steady.sqrMagnitude > 1e-6f ? steady.normalized : root.forward;
            if (pole.sqrMagnitude < 1e-6f) pole = steady;
            pole = Quaternion.FromToRotation(legDirection, direction) * pole.normalized;
            pole -= Vector3.Project(pole, direction);
            pole = pole.sqrMagnitude > 1e-8f ? pole.normalized : steady;
            pole = (pole * trust + steady * (1f - trust)).normalized;
            // 무릎은 몸의 뒤쪽으로 굽지 않는다.
            float behind = 0.1f - Vector3.Dot(pole, steady);
            if (behind > 0f) pole = (pole + steady * (behind * 2f)).normalized;
            // 무릎이 굽는 쪽은 한 틱에 maxKneeTurn도까지만 바뀐다(동작 속 다리가 거의 펴졌다 굽을 때 한 틱에 뒤집히지 않게).
            if (f.hasPole && maxKneeTurn > 0f)
            {
                var limited = Vector3.RotateTowards(f.lastPole, pole, maxKneeTurn * Mathf.Deg2Rad, 0f);
                limited -= Vector3.Project(limited, direction);
                if (limited.sqrMagnitude > 1e-8f) pole = limited.normalized;
            }
            f.lastPole = pole; f.hasPole = true;
            float along = (ab * ab - bc * bc + d * d) / (2f * d);
            float side = Mathf.Sqrt(Mathf.Max(0f, ab * ab - along * along));
            var knee = a + direction * along + pole * side;
            // 무릎이 굽는 면에 수직인 축. 돌릴 두 방향이 거의 정반대일 때 이 축으로 돈다(아래 Aim).
            var hinge = Vector3.Cross(direction, pole);
            f.upper.rotation = Aim(b - a, knee - a, hinge) * f.upper.rotation;
            f.lower.rotation = Aim(f.foot.position - f.lower.position, a + direction * d - f.lower.position, hinge) * f.lower.rotation;
            f.foot.rotation = Quaternion.Slerp(animated, rotation, w);
            if (flattenToes && f.toes != null) f.toes.localRotation = Quaternion.Slerp(f.toes.localRotation, f.toesRest, w);
        }
    }
}
