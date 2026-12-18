using System;
using System.Reflection;
using Anseong.Core;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>차폐판을 어떻게 쓸지. 헤드셋으로 둘 다 해 보고 정한다.</summary>
    public enum ShieldMode
    {
        /// <summary>늘 펴 둔다. 왼 트리거만 쥐면 막는다.</summary>
        AlwaysOpen,
        /// <summary>오른손 A(키보드 F8)로 펴고 접는다. 다 펴진 동안에만 막을 수 있다.</summary>
        Button,
    }

    /// <summary>
    /// 교전 시험 장면의 로봇 팔(임시 연결). 헤드셋을 쓴 P1의 PC에서는 두 손을 따라가고,
    /// 그 밖(키보드, 자동 조작, P2의 PC)에서는 교전 상태에 맞는 자세(대기 / 막기 / 주먹)를 잡는다.
    /// 왼손은 방패를 뚫지 않도록 고정한다. 오른손은 1막에서 검을 직접 조종할 때만 보정한 회전을 따른다.
    /// 뼈 참조는 메뉴 'Anseong → Sandbox → Build Scene 1 Duel'이 채운다.
    /// </summary>
    [DefaultExecutionOrder(RobotArmDriver.ExecutionOrder)]
    public class SkirmishMechArms : MonoBehaviour, ITunable
    {
        [Serializable]
        public class Arm
        {
            public Transform upper, fore, hand;
            [Tooltip("손 뼈 로컬 기준 주먹 정면·손등. 메뉴가 손가락 위치로 잰다.")]
            public Vector3 fistForwardLocal = Vector3.up, fistBackLocal = Vector3.forward;
            [NonSerialized] public TwoBoneArmSolver solver;
            [NonSerialized] public Vector3 local;
            [NonSerialized] public bool started;
        }

        [SerializeField, Tooltip("로봇 정면 기준(정면 = +Z).")] Transform body;
        [SerializeField] Arm left = new Arm(), right = new Arm();

        [Header("손 따라가기(헤드셋)")]
        [SerializeField, Min(0.3f), Tooltip("사람 팔 길이 어림값(m). 보정이 없어서 모두에게 같은 값을 쓴다.")] float humanReach = 0.6f;
        [SerializeField, Tooltip("눈에서 어깨까지(m, 몸 정면 기준). X는 바깥쪽.")] Vector3 eyeToShoulder = new Vector3(0.18f, -0.22f, -0.05f);

        [Header("자세(헤드셋 없이 볼 때). 어깨 기준, 팔 길이 배수. X = 몸 안쪽(+), Y = 위, Z = 앞")]
        [SerializeField] Vector3 readyPose = new Vector3(0.05f, -0.35f, 0.6f);
        [SerializeField, Tooltip("왼팔: 왼쪽에서 오는 공격을 막는 자리.")] Vector3 guardLeftPose = UprightLeftPose;
        static readonly Vector3 UprightLeftPose = new Vector3(-0.1f, -0.12f, 0.75f);
        [SerializeField, Tooltip("왼팔: 오른쪽에서 오는 공격을 막는 자리.")] Vector3 guardRightPose = new Vector3(0.55f, 0.1f, 0.65f);
        [SerializeField, Tooltip("오른팔: 주먹을 뻗은 자리.")] Vector3 punchPose = new Vector3(0.2f, 0.05f, 0.97f);
        [SerializeField, Min(0.1f), Tooltip("자세가 바뀌는 빠르기(팔 길이/초).")] float poseSpeed = 5f;

        [Header("차폐판")]
        [SerializeField] ShieldMode shieldMode = ShieldMode.AlwaysOpen;
        [SerializeField, Tooltip("성재 전달본의 ShieldController. 다른 어셈블리라 이름으로 찾는다.")] Component shield;

        readonly ArmSolverSettings settings = new ArmSolverSettings();
        bool handsTracked, scriptedHands, guarding, punching, localPilot;
        bool shieldOpen = true, shieldBroken, menuOpen;
        FieldInfo shieldInputBlocked;
        float holdRightUntil, holdLeftUntil;
        bool leftPunching, guardShield;
        Renderer shieldRenderer;
        [SerializeField, Tooltip("이 PC의 조종사가 방패를 들고 있는 동안 조종사 화면에서만 방패에 입히는 비치는 재질. 방패가 보스를 가리지 않게 한다. 비면 그대로 둔다.")]
        Material shieldGhost;
        [SerializeField, Tooltip("비치게 할 부품: 이름에 이 글자가 들어간 렌더러. 방패의 두 부품과 방패를 든 왼팔(위팔, 아래팔, 손).")]
        string[] ghostParts = { "Shield_", "_LeftArm", "_LeftForeArm", "_LeftHand" };
        Renderer[] ghostRenderers;
        Material[][] ghostSolid;
        bool shieldGhosted;

        /// <summary>장면을 만드는 에디터 메뉴가 비치는 방패 재질을 넣는다.</summary>
        public void BindShieldGhost(Material ghost) => shieldGhost = ghost;
        PropertyInfo shieldDeployed;
        PilotSide guardSide;
        Vector3 leftHandLocal, rightHandLocal;
        FieldInfo shieldLocalInput;
        PropertyInfo shieldProgress;
        MethodInfo shieldSetDeployed, shieldAdvance;

        public ShieldMode ShieldMode { get => shieldMode; set => shieldMode = value; }

        /// <summary>차폐판으로 막을 수 있는 상태(다 펴짐). 차폐판이 없는 로봇이면 늘 참.</summary>
        public bool ShieldReady => ShieldDeployment >= .99f;
        internal float ShieldDeployment => shield == null || shieldProgress == null ? 1f : (float)shieldProgress.GetValue(shield);

        // 유리창 양옆의 도식에는 물리 판정점 대신 실제로 보이는 두 뼈의 방향을 쓴다.
        internal bool ReadArmPose(bool isRight, out Vector3 upper, out Vector3 fore)
        {
            var arm = isRight ? right : left;
            upper = fore = Vector3.down;
            if (arm == null || !arm.upper || !arm.fore || !arm.hand) return false;
            upper = (arm.fore.position - arm.upper.position).normalized;
            fore = (arm.hand.position - arm.fore.position).normalized;
            return true;
        }
        /// <summary>방패가 반 넘게 펴져 있고 부서지지 않았다(판정 상자를 켤 때). 방패는 블렌드 셰이프로 펴고 접어서 렌더러 범위로는 알 수 없다.</summary>
        public bool ShieldUp => shield != null && !shieldBroken && (!guardShield || shieldOpen) && (shieldRenderer == null || shieldRenderer.enabled)
                                && (shieldProgress == null || (float)shieldProgress.GetValue(shield) >= 0.5f);

        public void Bind(Transform bodyRoot, Arm leftArm, Arm rightArm, Component shieldController)
        {
            body = bodyRoot; left = leftArm; right = rightArm; shield = shieldController;
        }

        /// <summary>이 PC의 사람이 P1으로 직접 조종하는지. 아니면 차폐판 버튼을 받지 않고 펴 둔다.</summary>
        public void SetLocalPilot(bool value) => localPilot = value;
        public float IntroLower { get; set; }

        bool pilotView;
        /// <summary>
        /// 이 PC의 화면이 P1의 눈이다(사람이 조종하든 자동 조작이 대신하든). 방패를 든 동안 방패와 왼팔을 비치게 그린다.
        /// 자동 조작으로 찍은 사진에도 사람이 보게 될 화면이 그대로 나오게 하려고 <see cref="SetLocalPilot"/>과 따로 둔다.
        /// </summary>
        public void SetPilotView(bool value) => pilotView = value;

        /// <summary>조절 메뉴가 열려 있는 동안에는 A 버튼이 메뉴 것이라 차폐판을 펴고 접지 않는다.</summary>
        public void SetMenuOpen(bool value) => menuOpen = value;

        public void AddTuning(TuningList list)
        {
            const string Group = "교전: 팔";
            list.Describe(Group, "두 손을 앞·옆·위로 끝까지 뻗어 본다. 로봇 팔이 같은 방향으로 끝까지 가는지,\n꺾이거나 몸을 뚫지 않는지 본다. 팔이 덜 뻗으면 팔 길이를 줄인다.");
            list.AddFloat(Group, "sk.arm.reach", "사람 팔 길이(m)", () => humanReach, v => humanReach = v, 0.4f, 0.9f, 0.01f);
            list.AddFloat(Group, "sk.arm.shoulderOut", "눈에서 어깨: 바깥쪽(m)", () => eyeToShoulder.x, v => eyeToShoulder.x = v, 0f, 0.35f, 0.01f);
            list.AddFloat(Group, "sk.arm.shoulderDown", "눈에서 어깨: 아래(m)", () => -eyeToShoulder.y, v => eyeToShoulder.y = -v, 0f, 0.45f, 0.01f);
            list.AddFloat(Group, "sk.arm.shoulderBack", "눈에서 어깨: 뒤(m)", () => -eyeToShoulder.z, v => eyeToShoulder.z = -v, -0.15f, 0.25f, 0.01f);
            list.AddChoice(Group, "sk.arm.shieldMode", "차폐판 쓰는 방식", () => (int)shieldMode, v => shieldMode = (ShieldMode)v, new[] { "늘 펴 둠", "A 버튼으로 폄" });
            list.AddCheck(Group, "sk.armFollow", "팔이 내 손 방향으로 끝까지 뻗는다");
            list.AddCheck(Group, "sk.armClean", "팔이 꺾이거나 몸·조종석을 뚫지 않는다");
            list.AddCheck(Group, "sk.shieldButton", "차폐판이 A 버튼으로 펴지고 접힌다");
            list.AddCheck(Group, "sk.shieldHand", "손이 차폐판을 뚫고 나오지 않는다");
        }

        /// <summary>이 PC의 조종사가 버튼으로 차폐판을 접어 둔 상태. 서버를 거쳐 P2 화면의 로봇에도 전해진다.</summary>
        public bool FoldedByPilot => shield != null && shieldMode == ShieldMode.Button && localPilot && !shieldBroken
                                     && shieldDeployed != null && !(bool)shieldDeployed.GetValue(shield);

        /// <summary>교전 상태에서 온 차폐판 상태. 조종사가 버튼으로 직접 다루는 PC가 아니면 이 값대로 펴고 접는다. 부서지면 숨긴다.</summary>
        public void SetShield(bool open, bool broken, bool onGuard = false)
        {
            shieldOpen = open; shieldBroken = broken; guardShield = onGuard;
        }

        [SerializeField, Tooltip("오른손에 든 검(있으면). 부러지면 숨긴다.")] Renderer sword;

        /// <summary>장면을 만드는 에디터 메뉴가 오른손의 검을 넣는다.</summary>
        public void BindSword(Renderer blade) => sword = blade;
        /// <summary>오른손의 검과 그 손(보스가 칼끼리 맞댈 때 검이 어디 있는지 본다).</summary>
        public Renderer Sword => sword;
        public Transform SwordHand => right != null ? right.hand : null;

        /// <summary>건물에 직접 닿은 팔. 몸통과 다리의 충돌은 팔에 전달하지 않는다.</summary>
        public PilotSide? ContactArm(HitBody.Part part)
        {
            if (part.kind == HitBody.Kind.Blade) return PilotSide.Right;
            if (part.kind == HitBody.Kind.Shield) return PilotSide.Left;
            if (part.bone == null) return null;
            if (part.bone == left.hand || part.bone == left.fore) return PilotSide.Left;
            if (part.bone == right.hand || part.bone == right.fore) return PilotSide.Right;
            return null;
        }

        [Header("검 쥐기")]
        [SerializeField, Range(0f, 45f), Tooltip("날이 엄지 쪽에서 손가락 마디 쪽으로 기우는 각도(도). 손잡이가 손바닥을 비스듬히 지나기 때문이다.")] float gripTilt = 20f;
        [SerializeField, Range(0f, 2f), Tooltip("손잡이가 지나는 자리(접은 손가락 안의 구멍): 손가락 뿌리 관절에서 손바닥 쪽으로 손가락 첫 마디 길이의 이만큼, 손목 쪽으로 이만큼. " +
                                               "2026-12-06에 잰 로봇 손(첫 마디 1.18m): 첫 마디는 손바닥 쪽으로 거의 곧게 접히고(1.05m) 둘째 마디는 손목 쪽으로 돌아온다. 그 사이 구멍의 가운데가 손바닥 쪽 0.55m, 손목 쪽 0.4m다.")] float gripPalmward = 0.47f, gripWristward = 0.34f;
        [SerializeField, Range(0f, 1f), Tooltip("검을 쥔 오른 주먹의 손등이 위를 보는 정도. 0이면 손등이 바깥(엄지가 위), 1이면 바깥과 위의 가운데.")] float swordBackUp = 0.35f;
        [SerializeField, Range(0.05f, 0.3f), Tooltip("손잡이 가운데가 자루 끝에서 검 전체 길이의 얼마쯤에 있는가.")] float swordGripShare = 0.15f;
        bool swordSeated, swordGripKnown;
        Vector3 swordGripLocal, swordAlongLocal;
        Quaternion rightGripLocal, fixedHandLocal;
        bool wristDriven;
        const string SeatedMark = " (쥠)";

        /// <summary>
        /// 검을 주먹에 제대로 쥐인다(2026-12-06 선우: 검이 손가락 마디 쪽, 주먹을 내지르는 쪽으로 튀어나와 있었고, 칼끝 쪽을 쥐고 있었다).
        /// 손잡이는 접은 손가락 안을 지나고, 날은 엄지·검지 쪽으로 나와 손가락 마디 쪽으로 조금 기운다. 날은 손가락 마디 쪽을 본다.
        /// 손잡이 끝과 날 쪽은 검 모델의 꼭짓점에서 다시 잰다(<see cref="SwordShape"/>). 예전 메뉴는 자루 끝 마개를 칼끝으로 잘못 알아
        /// 칼끝 쪽을 손목에 두었기 때문이다. 이미 만든 장면(전투 장면)도 고치려고 처음 한 번 여기서 고쳐 쥔다.
        /// 고쳐 쥔 검은 이름 끝에 표시를 붙여 두 번 옮기지 않는다.
        /// </summary>
        void SeatSword()
        {
            swordSeated = true;
            if (sword == null || right.hand == null) return;
            var hand = right.hand;
            var holder = sword.transform;
            while (holder.parent != null && holder.parent != hand) holder = holder.parent;
            if (holder.parent != hand) return;
            // 검 기준(holder) 좌표에서 손잡이 가운데와 날 끝 쪽, 날 쪽.
            var filter = sword.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : null;
            Vector3 hiltLocal, tipLocal, edgeLocal;
            if (mesh != null && mesh.isReadable)
            {
                var toHolder = holder.worldToLocalMatrix * sword.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = toHolder.MultiplyPoint3x4(vertices[i]);
                if (!SwordShape.Measure(vertices, swordGripShare, out hiltLocal, out tipLocal, out edgeLocal, out _)) return;
            }
            else
            {
                // 꼭짓점을 못 읽으면 메뉴가 놓은 대로 믿는다: 손목에 손잡이, 날 끝은 +Z, 날은 +Y.
                Debug.LogWarning("[MechArms] 검 모델의 꼭짓점을 읽을 수 없어 손잡이 끝을 다시 재지 못했습니다(가져오기 설정의 Read/Write).");
                hiltLocal = holder.InverseTransformPoint(hand.position); tipLocal = Vector3.forward; edgeLocal = Vector3.up;
            }
            if (!holder.name.EndsWith(SeatedMark))
            {
                Transform index = null, middle = null, middle2 = null, ring = null, pinky = null;
                foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.EndsWith("HandIndex1")) index = t;
                    else if (t.name.EndsWith("HandMiddle1")) middle = t;
                    else if (t.name.EndsWith("HandMiddle2")) middle2 = t;
                    else if (t.name.EndsWith("HandRing1")) ring = t;
                    else if (t.name.EndsWith("HandPinky1")) pinky = t;
                }
                if (index == null || middle == null || pinky == null) return;
                var knuckles = hand.TransformDirection(right.fistForwardLocal).normalized;
                var palm = -hand.TransformDirection(right.fistBackLocal).normalized;
                var thumbSide = Vector3.ProjectOnPlane(index.position - pinky.position, knuckles).normalized;
                var roots = ring != null ? (index.position + middle.position + ring.position + pinky.position) / 4f : (index.position + middle.position + pinky.position) / 3f;
                // 손가락 첫 마디 길이: 접힌 정도와 상관없이 같다.
                float phalanx = middle2 != null ? Vector3.Distance(middle.position, middle2.position) : Vector3.Distance(hand.position, middle.position) * 0.45f;
                var grip = roots + palm * (phalanx * gripPalmward) - knuckles * (phalanx * gripWristward);
#if UNITY_EDITOR
                {
                    string At(Vector3 w) { var d = w - roots; return $"({Vector3.Dot(d, knuckles):0.00},{Vector3.Dot(d, palm):0.00},{Vector3.Dot(d, thumbSide):0.00})"; }
                    var line = new System.Text.StringBuilder($"[MechArms] 검 쥐기(손가락 뿌리 기준, 마디 쪽·손바닥 쪽·엄지 쪽 m): 첫 마디 {phalanx:0.00} 주먹 폭 {Vector3.Distance(index.position, pinky.position):0.00} 손목 {At(hand.position)} 쥐는 자리 {At(grip)}");
                    foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                        foreach (var f in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
                            for (int j = 1; j <= 3; j++)
                                if (t.name.EndsWith("Hand" + f + j)) line.Append($" {f}{j} {At(t.position)}");
                    Debug.Log(line.ToString());
                }
#endif
                float tilt = gripTilt * Mathf.Deg2Rad;
                var along = (thumbSide * Mathf.Cos(tilt) + knuckles * Mathf.Sin(tilt)).normalized;
                var edge = Vector3.ProjectOnPlane(knuckles, along).normalized;
                // 검의 (날 끝 쪽, 날 쪽)을 (along, edge)로 돌리고, 손잡이 가운데를 주먹 안으로 옮긴다.
                holder.rotation = Quaternion.LookRotation(along, edge) * Quaternion.Inverse(Quaternion.LookRotation(tipLocal, edgeLocal));
                holder.position += grip - holder.TransformPoint(hiltLocal);
                holder.name += SeatedMark;
            }
            swordGripLocal = hand.InverseTransformPoint(holder.TransformPoint(hiltLocal));
            swordAlongLocal = hand.InverseTransformDirection(holder.TransformDirection(tipLocal)).normalized;
            swordGripKnown = true;
        }

        /// <summary>검이 부러지지 않고 오른손에 있다.</summary>
        bool HoldingSword => sword != null && sword.enabled;

        /// <summary>교전 상태에서 온 검 상태. 부러졌으면 숨긴다.</summary>
        public void SetSword(bool whole)
        {
            if (sword != null && sword.enabled != whole) sword.enabled = whole;
        }

        /// <summary>주먹이 꽂힌 순간 오른팔을 그 자리에 잠깐 세운다(타격 멈춤).</summary>
        public void HoldRight(float seconds)
        {
            if (seconds > 0f) holdRightUntil = Mathf.Max(holdRightUntil, Time.time + seconds);
        }

        public void HoldLeft(float seconds) => holdLeftUntil = Mathf.Max(holdLeftUntil, Time.time + seconds);

        /// <summary>헤드셋의 두 손(월드)과 눈 위치, 몸 정면(XR Origin 회전).</summary>
        public void SetHands(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand,
            Quaternion swordGrip = default, bool scripted = false)
        {
            scriptedHands = scripted;
            var inverse = Quaternion.Inverse(facing);
            rightGripLocal = inverse * swordGrip;
            leftEyeLocal = inverse * (leftHand - eye);
            rightEyeLocal = inverse * (rightHand - eye);
            leftHandLocal = leftEyeLocal - new Vector3(-eyeToShoulder.x, eyeToShoulder.y, eyeToShoulder.z);
            rightHandLocal = rightEyeLocal - eyeToShoulder;
            handsTracked = true;
        }

        public void ClearHands() => handsTracked = false;

        public FinishPose ReadFinishPose(bool bothHeld, Quaternion bodyFacing, Vector3 gaze)
        {
            if (!handsTracked || !ArmCalibration.Finite(leftEyeLocal) || !ArmCalibration.Finite(rightEyeLocal)) return FinishPose.Lost;
            // 기체가 보스를 따라 돌아도 체험자가 보는 정면에 뻗은 두 팔은 같은 거리다.
            var forward = SkirmishMath.Flat(gaze);
            var turn = forward == Vector3.zero ? Quaternion.identity : Quaternion.Inverse(Quaternion.LookRotation(forward)) * bodyFacing;
            return FinishPose.Tracking | (bothHeld ? FinishPose.Held : 0)
                | DualStrike.Hand(true, turn * leftEyeLocal, leftCalibration)
                | DualStrike.Hand(false, turn * rightEyeLocal, rightCalibration);
        }

        // ── 개인 보정(팔 길이와 가드 자세). 선우가 만든 ArmCalibration의 2단계(정면 뻗기 → 가드)를 그대로 쓴다. ──
        // 모든 값은 "눈 기준, 자리 정면 = +Z" 좌표다. 눈을 기준으로 하므로 몸이 방 안에서 옮겨 가도 어깨가 따라온다.
        static readonly Vector3 EyeToNeck = new Vector3(0f, -0.1f, -0.09f);
        readonly ArmCalibration leftCalibration = new ArmCalibration(), rightCalibration = new ArmCalibration();
        Vector3 leftEyeLocal, rightEyeLocal;

        /// <summary>두 팔의 보정이 끝났다. 끝나기 전에는 팔 길이를 어림값(humanReach)으로 쓴다.</summary>
        // 연습용 장갑도 실전과 같은 정면 보정값과 손등 기울기를 사용한다.
        internal Quaternion PracticeWrist(Quaternion localGrip) =>
            localGrip * Quaternion.Inverse(rightCalibration.ReachRotation) *
            Quaternion.AngleAxis(Mathf.Atan(swordBackUp) * Mathf.Rad2Deg, Vector3.forward);
        internal float PracticeTilt => gripTilt;

        public bool Calibrated => leftCalibration.IsComplete && rightCalibration.IsComplete;

        public void ClearCalibration() { leftCalibration.Reset(); rightCalibration.Reset(); rightGripLocal = default; }

        /// <summary>보정 1/2: 두 팔을 어깨 높이로 앞으로 끝까지 뻗은 순간. 한 팔이라도 자세가 아니면 둘 다 버리고 false.</summary>
        public bool CalibrateReach(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand)
            => CalibrateReach(eye, facing, leftHand, rightHand, facing);

        public bool CalibrateReach(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand, Quaternion rightGrip)
        {
            var inverse = Quaternion.Inverse(facing);
            var a = leftCalibration.CaptureForward(EyeToNeck, 0f, inverse * (leftHand - eye), Quaternion.identity, false);
            var b = rightCalibration.CaptureForward(EyeToNeck, 0f, inverse * (rightHand - eye), inverse * rightGrip, true);
            if (a == CalibrationError.None && b == CalibrationError.None) return true;
            ClearCalibration();
            return false;
        }

        /// <summary>보정 2/2: 싸우는 자세로 두 손을 얼굴 앞에 모은 순간. 둘 다 되면 보정이 끝난다.</summary>
        public bool CalibrateGuard(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand)
        {
            var inverse = Quaternion.Inverse(facing);
            var a = leftCalibration.CaptureGuardAfterReach(inverse * (leftHand - eye), Quaternion.identity);
            var b = rightCalibration.CaptureGuardAfterReach(inverse * (rightHand - eye), Quaternion.identity);
            return a == CalibrationError.None && b == CalibrationError.None;
        }

        /// <summary>
        /// 보정한 그 팔의 어깨(사람)에서 손까지 거리(m). 어깨를 아직 안 쟀으면 -1. 눈·손은 월드, facing은 몸 정면.
        /// 포스피드백 장치가 줄 길이를 맞추는 데 쓴다(어깨는 헤드셋으로 짐작한 것이라 몸을 돌리면 몇 cm 틀린다).
        /// </summary>
        public float ShoulderToHand(PilotSide side, Vector3 eye, Quaternion facing, Vector3 hand)
        {
            var calibration = side == PilotSide.Left ? leftCalibration : rightCalibration;
            if (!calibration.HasShoulder) return -1f;
            return Vector3.Distance(Quaternion.Inverse(facing) * (hand - eye), calibration.Shoulder);
        }

        /// <summary>오른 주먹의 자리와 정면(월드), 오른 어깨, 팔 길이. 주먹이나 검이 적에게 실제로 닿았는지 볼 때 쓴다.</summary>
        public bool RightFist(out Vector3 fist, out Vector3 forward, out Vector3 shoulder, out float armLength)
            => Fist(false, out fist, out forward, out shoulder, out armLength);

        public bool Fist(bool isLeft, out Vector3 fist, out Vector3 forward, out Vector3 shoulder, out float armLength)
        {
            fist = forward = shoulder = default; armLength = 0f;
            var arm = isLeft ? left : right;
            if (arm == null || arm.hand == null || arm.upper == null || arm.solver == null) return false;
            fist = arm.hand.position;
            forward = arm.hand.TransformDirection(arm.fistForwardLocal).normalized;
            // 검을 쥐고 있으면 손잡이 자리에서 날이 뻗은 쪽을 준다(주먹 정면이 아니다).
            if (!isLeft && HoldingSword && swordGripKnown)
            {
                fist = right.hand.TransformPoint(swordGripLocal);
                forward = right.hand.TransformDirection(swordAlongLocal).normalized;
            }
            shoulder = arm.upper.position;
            armLength = arm.solver.Bind.Total;
            return true;
        }

        GruntAttack? incomingCut;
        // 자동 조작이 쉬고 있을 때 펴진 판이 가로 베기를 대신 받지 않도록 왼팔을 옆으로 내린다.
        static readonly Vector3 IdleShield = new Vector3(0.16f, -0.74f, 0.04f);
        bool restShield;

        public void SetPose(bool isGuarding, PilotSide side, bool isPunching, GruntAttack? incoming = null, bool lowerShield = false, bool leftPunch = false)
        {
            guarding = isGuarding; guardSide = side; punching = isPunching;
            incomingCut = isGuarding && incoming.HasValue && GruntDuel.DirectionalCut(incoming.Value) ? incoming : null;
            restShield = lowerShield;
            leftPunching = leftPunch;
        }

        // 같은 오른쪽에서도 내려치기는 머리 위에서, 반대쪽 가로 베기는 오른팔 아래에서 들어온다.
        // 방패가 대검을 먼저 받는 자세를 쓴다. 명중 판정 자체는 실제 접촉이 정한다.
        public static Vector3 GuardTarget(GruntAttack? attack, PilotSide side, Vector3 fallback)
        {
            if (side != PilotSide.Right) return fallback;
            switch (attack)
            {
                case GruntAttack.Slam: return new Vector3(0.48f, 0.36f, 0.75f);
                case GruntAttack.Backhand: return new Vector3(0.68f, -0.42f, 0.55f);
                case GruntAttack.TurnCut: return new Vector3(0.68f, 0f, 0.55f);
                default: return fallback;
            }
        }

        void Awake() => Prepare();

        void Prepare()
        {
            if (left.solver != null || body == null) return;
            // 기존 장면도 왼쪽 가로 베기를 가슴 높이에서 받는다. 별도로 지정한 자세와 추적 중인 손은 그대로 쓴다.
            if (guardLeftPose == new Vector3(-0.1f, 0.15f, 0.75f)) guardLeftPose = UprightLeftPose;
            Prepare(left, PilotSide.Left);
            Prepare(right, PilotSide.Right);
            if (shield == null) return;
            var type = shield.GetType();
            shieldLocalInput = type.GetField("enableLocalInput");
            shieldProgress = type.GetProperty("Progress");
            shieldDeployed = type.GetProperty("Deployed");
            shieldInputBlocked = type.GetField("inputBlocked");
            shieldRenderer = type.GetField("shield")?.GetValue(shield) as Renderer;
            shieldSetDeployed = type.GetMethod("SetDeployed");
            shieldAdvance = type.GetMethod("Advance");
        }

        void Prepare(Arm arm, PilotSide side)
        {
            if (arm.upper == null || arm.fore == null || arm.hand == null) return;
            var bind = ArmBind.FromPose(arm.upper.position, arm.fore.position, arm.hand.position,
                arm.upper.rotation, arm.fore.rotation, arm.hand.rotation, arm.fistForwardLocal, arm.fistBackLocal, side, body.rotation);
            if (bind.IsValid) arm.solver = new TwoBoneArmSolver(bind, settings);
        }

        PowerSleeves sleeves;
        float dualLift, dualHeat;
        bool finishHold;
        public void DualPose(bool charge, bool strike, float level)
        {
            finishHold = charge || strike;
            dualHeat = strike ? 1f : charge ? level : 0f;
            if (charge && sleeves == null && Application.isPlaying) sleeves = new PowerSleeves(transform);
        }

        void OnDestroy() => sleeves?.Dispose();

        void LateUpdate() => Apply(Time.deltaTime, false);

        /// <param name="snap">자세를 바로 잡는다(에디터에서 화면을 찍을 때).</param>
        public void Apply(float dt, bool snap)
        {
            Prepare();
            if (!swordSeated) SeatSword();
            if (shield != null)
            {
                bool byButton = !guardShield && shieldMode == ShieldMode.Button && localPilot && !shieldBroken;
                shieldLocalInput?.SetValue(shield, byButton);
                shieldInputBlocked?.SetValue(shield, menuOpen);
                if (!byButton) shieldSetDeployed?.Invoke(shield, new object[] { shieldOpen && !shieldBroken });
                // 기본 전개 시간 1.33초를 주먹 전투 중에는 약 0.13초로 줄인다. Update에서 이미 1배 진행한다.
                if (guardShield && Application.isPlaying && (shieldOpen ? !ShieldReady : shieldProgress != null && (float)shieldProgress.GetValue(shield) > 0f))
                    shieldAdvance?.Invoke(shield, new object[] { 9f * dt });
                // 에디터에서 찍을 때는 방패의 Update가 돌지 않아 접힌 채로 남는다(판정 상자도 꺼진다). 펴고 접기를 바로 끝낸다.
                if (snap && !Application.isPlaying) shieldAdvance?.Invoke(shield, new object[] { 10f });
                if (shieldRenderer != null && shieldRenderer.enabled == shieldBroken) shieldRenderer.enabled = !shieldBroken;
                // 방패를 들면 시야를 거의 다 덮어 보스의 예고가 안 보인다. 들고 있는 동안, 든 사람의 화면에서만 비치게 한다.
                // 가리는 것은 방패만이 아니다. 방패의 가운데 판과, 방패를 든 왼팔 전체가 얼굴 앞을 지나간다.
                bool ghost = shieldGhost != null && (localPilot || pilotView) && guarding;
                if (ghost != shieldGhosted)
                {
                    if (ghostRenderers == null)
                    {
                        var found = new System.Collections.Generic.List<Renderer>();
                        foreach (var r in GetComponentsInChildren<Renderer>(true))
                            foreach (var part in ghostParts)
                                if (r.name.Contains(part)) { found.Add(r); break; }
                        ghostRenderers = found.ToArray();
                        ghostSolid = new Material[ghostRenderers.Length][];
                    }
                    for (int n = 0; n < ghostRenderers.Length; n++)
                    {
                        var r = ghostRenderers[n];
                        if (r == null) continue;
                        if (ghost)
                        {
                            ghostSolid[n] = r.sharedMaterials;
                            var see = new Material[ghostSolid[n].Length];
                            for (int i = 0; i < see.Length; i++) see[i] = shieldGhost;
                            r.sharedMaterials = see;
                        }
                        else if (ghostSolid[n] != null) r.sharedMaterials = ghostSolid[n];
                    }
                    shieldGhosted = ghost;
                }
            }
            dualLift = Mathf.MoveTowards(dualLift, finishHold ? 1f : 0f, 3.8f * dt);
            bool liftGuard=AssistTrackedGuard && guarding && guardShield && shieldOpen && !shieldBroken
                           && handsTracked && !scriptedHands && leftCalibration.IsComplete;
            guardLift=snap || !AssistTrackedGuard ? (liftGuard?1f:0f)
                : Mathf.MoveTowards(guardLift,liftGuard?1f:0f,Mathf.Max(0,dt)*9f);
            var guard = guardSide == PilotSide.Left ? guardLeftPose : guardRightPose;
            if (snap || guarding || !left.started || Time.time >= holdLeftUntil)
                Solve(left, -1f, handsTracked ? leftHandLocal : default,
                    guarding ? GuardTarget(incomingCut, guardSide, guard) : leftPunching ? punchPose : restShield ? IdleShield : readyPose, dt, snap);
            RollShield(dt, snap);
            if (snap || !right.started || Time.time >= holdRightUntil)
                Solve(right, 1f, handsTracked ? rightHandLocal : default, punching ? punchPose : readyPose, dt, snap);
            sleeves?.Update(left, right, dualLift, dualHeat);
        }

        internal bool AssistTrackedGuard { get; set; }
        float guardRoll, guardLift;
        internal static Vector3 RaisedGuard(Vector3 target, float length, float weight)
        {
            // 보정한 턱 앞 자세가 방패 윗부분까지 올라오도록 한다. 이미 높은 손은 더 들지 않는다.
            if(length<=0 || weight<=0)return target;
            float lift = Mathf.Clamp(.065f - target.y/length,0f,.415f);
            target.y += length * lift * weight;
            return target;
        }

        // 방패의 얇은 축은 로컬 Y, 바깥 면은 -Y. 팔꿈치와 손의 위치는 그대로 두고 둘을 잇는 축으로만 돌린다.
        // 장착 각도가 직각에서 조금 벗어나 있어 전완 방향으로 남는 성분까지 포함해 수직을 맞춘다.
        float UprightRoll(Vector3 axis, Vector3 normal)
        {
            var side = Vector3.Cross(axis, Vector3.up);
            float horizontal = side.magnitude;
            // 전완 자체가 수직이면 어느 쪽으로 돌려도 방패는 서 있다. 이전 각도를 유지해 뒤집힘을 막는다.
            if (horizontal < 0.08f) return guardRoll;
            side /= horizontal;
            var up = Vector3.Cross(side, axis);
            float along = Vector3.Dot(axis, normal);
            var radial = normal - axis * along;
            float radius = radial.magnitude;
            if (radius < 0.001f) return 0f;
            float height = Mathf.Clamp(-along * axis.y / horizontal, -radius, radius);
            var target = side * Mathf.Sqrt(Mathf.Max(0f, radius * radius - height * height)) + up * height;
            return Mathf.Clamp(Vector3.SignedAngle(radial, target, axis), -115f, 115f);
        }

        void RollShield(float dt, bool snap)
        {
            if (left.solver == null || shieldRenderer == null || !shieldRenderer.transform.IsChildOf(left.fore)) return;
            if (!guarding && guardRoll == 0f) return;
            var axis = (left.hand.position - left.fore.position).normalized;
            float target = guarding && shieldOpen && !shieldBroken && IntroLower <= 0f
                ? UprightRoll(axis, -shieldRenderer.transform.up) : 0f;
            guardRoll = snap ? target : Mathf.MoveTowards(guardRoll, target, 600f * Mathf.Max(0f, dt));
            if (Mathf.Abs(guardRoll) > 0.001f)
                left.fore.rotation = Quaternion.AngleAxis(guardRoll, axis) * left.fore.rotation;
        }

        void Solve(Arm arm, float sideSign, Vector3 handLocal, Vector3 pose, float dt, bool snap)
        {
            if (arm.solver == null) return;
            float length = arm.solver.Bind.Total;
            Vector3 target;
            var calibration = sideSign < 0f ? leftCalibration : rightCalibration;
            if (handsTracked && !scriptedHands && calibration.IsComplete)
            {
                // 보정한 사람: 그 사람의 가드 자세가 로봇의 대기 자세로, 끝까지 뻗은 팔이 로봇의 다 뻗은 팔로 간다.
                var modelGuard = new Vector3(-sideSign * readyPose.x, readyPose.y, readyPose.z) * length;
                target = calibration.Map(sideSign < 0f ? leftEyeLocal : rightEyeLocal, Vector3.zero, modelGuard, length);
                if(sideSign<0 && !leftPunching) target=RaisedGuard(target,length,guardLift);
            }
            else if (handsTracked) target = handLocal * (length / humanReach);
            else
            {
                // 자세의 X는 몸 안쪽이 +이므로 왼팔은 +X, 오른팔은 −X가 안쪽이다.
                var goal = new Vector3(-sideSign * pose.x, pose.y, pose.z) * length;
                // 내려치기는 옆구리에서 머리 위까지 올린다. 닿기 0.25초 전부터 들어도 늦지 않게 한다.
                float speed = sideSign < 0f && incomingCut == GruntAttack.Slam ? Mathf.Max(13f, poseSpeed) : poseSpeed;
                target = arm.started && !snap ? Vector3.MoveTowards(arm.local, goal, speed * length * dt) : goal;
            }
            if (handsTracked && sideSign < 0f && incomingCut.HasValue && shieldOpen && !shieldBroken)
            {
                // 추적 손은 맞는 방향으로 방패를 들었을 때만, 이미 가까운 자세를 조금 보정한다.
                float error = Vector3.Distance(target, pose * length) / length;
                float assist = 0.18f * Mathf.InverseLerp(0.55f, 0.30f, error);
                target = Vector3.MoveTowards(target, pose * length, assist * length);
            }
            if (dualLift > 0f)
            {
                // 충전 때 주먹이 창틀 밑에 숨지 않게 한다. 양손의 실제 전진량은 각각 유지한다.
                float extend = handsTracked ? Mathf.InverseLerp(.6f, .96f, target.z / length)
                    : (sideSign < 0 ? leftPunching : punching) ? 1f : 0f;
                var chamber = new Vector3(sideSign * .115f, -.025f, .73f);
                var contact = new Vector3(-sideSign * .20f, -.10f, .945f);
                var goal = Vector3.Lerp(chamber, contact, extend);
                if (handsTracked)
                {
                    goal.x += Mathf.Clamp(target.x / length, -.18f, .18f) * .43f;
                    goal.y += Mathf.Clamp(target.y / length + .35f - extend * .35f, -.12f, .12f) * .48f;
                }
                target = Vector3.Lerp(target, goal * length, dualLift);
            }
            if (IntroLower > 0f)
                target = Vector3.Lerp(target, new Vector3(sideSign * 0.35f, -0.9f, 0.12f) * length, IntroLower);
            if (snap || !arm.started) arm.solver.Reset();
            arm.local = target;
            arm.started = true;

            var facing = body.rotation;
            // 검을 쥔 오른 주먹은 엄지가 위로 오게 세운다(손등이 바깥과 조금 위를 본다). 그래야 엄지 쪽으로 나온 날이 위·앞으로 선다.
            // 검이 부러진 뒤 주먹으로 칠 때는 손등이 위.
            bool swordArm = sideSign > 0f && HoldingSword;
            bool driveWrist = swordArm && handsTracked && Calibrated && ArmCalibration.ValidRotation(rightGripLocal);
            var back = swordArm ? new Vector3(1f, swordBackUp, 0f) : Vector3.up;
            var fist = facing * Quaternion.LookRotation(target.sqrMagnitude > 1e-6f ? target.normalized : Vector3.forward, back);
            if (driveWrist)
            {
                // 팔을 뻗었을 때의 쥔 각도가 중립이다. 조준선 회전이나 트리거 깊이는 섞지 않는다.
                var delta = rightGripLocal.normalized * Quaternion.Inverse(rightCalibration.ReachRotation);
                fist = facing * delta * Quaternion.LookRotation(Vector3.forward, back);
            }
            var solved = arm.solver.Solve(arm.upper.position, arm.upper.position + facing * target, fist, facing,
                driveWrist ? 0f : 1f, 0f, snap ? 1f : dt);
            arm.upper.rotation = solved.Upper;
            arm.fore.rotation = solved.Lower;
            if (driveWrist)
            {
                if (!wristDriven) fixedHandLocal = arm.hand.localRotation;
                wristDriven = true;
                arm.hand.rotation = solved.Hand;
            }
            else if (sideSign > 0f && wristDriven)
            {
                arm.hand.localRotation = fixedHandLocal;
                wristDriven = false;
            }
        }
    }
}
