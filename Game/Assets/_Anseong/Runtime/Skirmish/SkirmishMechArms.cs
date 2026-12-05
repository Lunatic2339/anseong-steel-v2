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
    /// 개인 보정 없이 팔 길이를 어림값으로 쓴다. 본 게임에서는 보정을 거치는 <see cref="RobotArmDriver"/>로 바꾼다.
    /// 손목은 건드리지 않는다(성재 11/24: 손목이 움직이면 손이 차폐판을 뚫고 나온다, 고정하면 괜찮다).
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
        [SerializeField, Tooltip("왼팔: 왼쪽에서 오는 공격을 막는 자리.")] Vector3 guardLeftPose = new Vector3(-0.1f, 0.15f, 0.75f);
        [SerializeField, Tooltip("왼팔: 오른쪽에서 오는 공격을 막는 자리.")] Vector3 guardRightPose = new Vector3(0.55f, 0.1f, 0.65f);
        [SerializeField, Tooltip("오른팔: 주먹을 뻗은 자리.")] Vector3 punchPose = new Vector3(0.2f, 0.05f, 0.97f);
        [SerializeField, Min(0.1f), Tooltip("자세가 바뀌는 빠르기(팔 길이/초).")] float poseSpeed = 5f;

        [Header("차폐판")]
        [SerializeField] ShieldMode shieldMode = ShieldMode.AlwaysOpen;
        [SerializeField, Tooltip("성재 전달본의 ShieldController. 다른 어셈블리라 이름으로 찾는다.")] Component shield;

        readonly ArmSolverSettings settings = new ArmSolverSettings();
        bool handsTracked, guarding, punching, localPilot;
        bool shieldOpen = true, shieldBroken, menuOpen;
        FieldInfo shieldInputBlocked;
        float holdRightUntil;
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
        MethodInfo shieldSetDeployed;

        public ShieldMode ShieldMode { get => shieldMode; set => shieldMode = value; }

        /// <summary>차폐판으로 막을 수 있는 상태(다 펴짐). 차폐판이 없는 로봇이면 늘 참.</summary>
        public bool ShieldReady => shield == null || shieldProgress == null || (float)shieldProgress.GetValue(shield) >= 0.99f;

        public void Bind(Transform bodyRoot, Arm leftArm, Arm rightArm, Component shieldController)
        {
            body = bodyRoot; left = leftArm; right = rightArm; shield = shieldController;
        }

        /// <summary>이 PC의 사람이 P1으로 직접 조종하는지. 아니면 차폐판 버튼을 받지 않고 펴 둔다.</summary>
        public void SetLocalPilot(bool value) => localPilot = value;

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
        public void SetShield(bool open, bool broken)
        {
            shieldOpen = open; shieldBroken = broken;
        }

        [SerializeField, Tooltip("오른손에 든 검(있으면). 부러지면 숨긴다.")] Renderer sword;

        /// <summary>장면을 만드는 에디터 메뉴가 오른손의 검을 넣는다.</summary>
        public void BindSword(Renderer blade) => sword = blade;
        /// <summary>오른손의 검과 그 손(보스가 칼끼리 맞댈 때 검이 어디 있는지 본다).</summary>
        public Renderer Sword => sword;
        public Transform SwordHand => right != null ? right.hand : null;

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

        /// <summary>헤드셋의 두 손(월드)과 눈 위치, 몸 정면(XR Origin 회전).</summary>
        public void SetHands(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand)
        {
            var inverse = Quaternion.Inverse(facing);
            leftEyeLocal = inverse * (leftHand - eye);
            rightEyeLocal = inverse * (rightHand - eye);
            leftHandLocal = leftEyeLocal - new Vector3(-eyeToShoulder.x, eyeToShoulder.y, eyeToShoulder.z);
            rightHandLocal = rightEyeLocal - eyeToShoulder;
            handsTracked = true;
        }

        public void ClearHands() => handsTracked = false;

        // ── 개인 보정(팔 길이와 가드 자세). 선우가 만든 ArmCalibration의 2단계(정면 뻗기 → 가드)를 그대로 쓴다. ──
        // 모든 값은 "눈 기준, 자리 정면 = +Z" 좌표다. 눈을 기준으로 하므로 몸이 방 안에서 옮겨 가도 어깨가 따라온다.
        static readonly Vector3 EyeToNeck = new Vector3(0f, -0.1f, -0.09f);
        readonly ArmCalibration leftCalibration = new ArmCalibration(), rightCalibration = new ArmCalibration();
        Vector3 leftEyeLocal, rightEyeLocal;

        /// <summary>두 팔의 보정이 끝났다. 끝나기 전에는 팔 길이를 어림값(humanReach)으로 쓴다.</summary>
        public bool Calibrated => leftCalibration.IsComplete && rightCalibration.IsComplete;

        public void ClearCalibration() { leftCalibration.Reset(); rightCalibration.Reset(); }

        /// <summary>보정 1/2: 두 팔을 어깨 높이로 앞으로 끝까지 뻗은 순간. 한 팔이라도 자세가 아니면 둘 다 버리고 false.</summary>
        public bool CalibrateReach(Vector3 eye, Quaternion facing, Vector3 leftHand, Vector3 rightHand)
        {
            var inverse = Quaternion.Inverse(facing);
            var a = leftCalibration.CaptureForward(EyeToNeck, 0f, inverse * (leftHand - eye), Quaternion.identity, false);
            var b = rightCalibration.CaptureForward(EyeToNeck, 0f, inverse * (rightHand - eye), Quaternion.identity, true);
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

        /// <summary>오른 주먹의 자리와 정면(월드), 오른 어깨, 팔 길이. 주먹이나 검이 적에게 실제로 닿았는지 볼 때 쓴다.</summary>
        public bool RightFist(out Vector3 fist, out Vector3 forward, out Vector3 shoulder, out float armLength)
        {
            fist = forward = shoulder = default; armLength = 0f;
            if (right.hand == null || right.upper == null || right.solver == null) return false;
            fist = right.hand.position;
            forward = right.hand.TransformDirection(right.fistForwardLocal).normalized;
            shoulder = right.upper.position;
            armLength = right.solver.Bind.Total;
            return true;
        }

        /// <summary>교전 상태에서 온 자세.</summary>
        public void SetPose(bool isGuarding, PilotSide side, bool isPunching)
        {
            guarding = isGuarding; guardSide = side; punching = isPunching;
        }

        void Awake() => Prepare();

        void Prepare()
        {
            if (left.solver != null || body == null) return;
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
        }

        void Prepare(Arm arm, PilotSide side)
        {
            if (arm.upper == null || arm.fore == null || arm.hand == null) return;
            var bind = ArmBind.FromPose(arm.upper.position, arm.fore.position, arm.hand.position,
                arm.upper.rotation, arm.fore.rotation, arm.hand.rotation, arm.fistForwardLocal, arm.fistBackLocal, side, body.rotation);
            if (bind.IsValid) arm.solver = new TwoBoneArmSolver(bind, settings);
        }

        void LateUpdate() => Apply(Time.deltaTime, false);

        /// <param name="snap">자세를 바로 잡는다(에디터에서 화면을 찍을 때).</param>
        public void Apply(float dt, bool snap)
        {
            Prepare();
            if (shield != null)
            {
                bool byButton = shieldMode == ShieldMode.Button && localPilot && !shieldBroken;
                shieldLocalInput?.SetValue(shield, byButton);
                shieldInputBlocked?.SetValue(shield, menuOpen);
                if (!byButton) shieldSetDeployed?.Invoke(shield, new object[] { shieldOpen && !shieldBroken });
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
            Solve(left, -1f, handsTracked ? leftHandLocal : default,
                guarding ? (guardSide == PilotSide.Left ? guardLeftPose : guardRightPose) : readyPose, dt, snap);
            if (snap || !right.started || Time.time >= holdRightUntil)
                Solve(right, 1f, handsTracked ? rightHandLocal : default, punching ? punchPose : readyPose, dt, snap);
        }

        void Solve(Arm arm, float sideSign, Vector3 handLocal, Vector3 pose, float dt, bool snap)
        {
            if (arm.solver == null) return;
            float length = arm.solver.Bind.Total;
            Vector3 target;
            var calibration = sideSign < 0f ? leftCalibration : rightCalibration;
            if (handsTracked && calibration.IsComplete)
            {
                // 보정한 사람: 그 사람의 가드 자세가 로봇의 대기 자세로, 끝까지 뻗은 팔이 로봇의 다 뻗은 팔로 간다.
                var modelGuard = new Vector3(-sideSign * readyPose.x, readyPose.y, readyPose.z) * length;
                target = calibration.Map(sideSign < 0f ? leftEyeLocal : rightEyeLocal, Vector3.zero, modelGuard, length);
            }
            else if (handsTracked) target = handLocal * (length / humanReach);
            else
            {
                // 자세의 X는 몸 안쪽이 +이므로 왼팔은 +X, 오른팔은 −X가 안쪽이다.
                var goal = new Vector3(-sideSign * pose.x, pose.y, pose.z) * length;
                target = arm.started && !snap ? Vector3.MoveTowards(arm.local, goal, poseSpeed * length * dt) : goal;
            }
            if (snap || !arm.started) arm.solver.Reset();
            arm.local = target;
            arm.started = true;

            var facing = body.rotation;
            var fist = facing * Quaternion.LookRotation(target.sqrMagnitude > 1e-6f ? target.normalized : Vector3.forward, Vector3.up);
            var solved = arm.solver.Solve(arm.upper.position, arm.upper.position + facing * target, fist, facing, 1f, 0f, snap ? 1f : dt);
            arm.upper.rotation = solved.Upper;
            arm.fore.rotation = solved.Lower;
            // 손 뼈는 그대로 둔다(손목 고정).
        }
    }
}
