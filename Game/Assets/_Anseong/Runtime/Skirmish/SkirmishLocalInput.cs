using Anseong.Core;
using Anseong.Haptics;
using Anseong.Pilot;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Anseong.Skirmish
{
    /// <summary>대기 화면에 들어오기 전부터 쥔 버튼과 두 단계 사이에 놓지 않은 트리거는 새 입력이 아니다.</summary>
    public sealed class ExhibitionButtons
    {
        int previous = -1;
        bool released;

        // 추적이 없는 쪽은 모든 비트를 막는다. 다른 손이나 이미 쥔 그립과 독립적으로 새 입력을 받는다.
        public bool StartPressed(int held, int available, int aimed)
        {
            bool pressed = (held & available & aimed & ~previous) != 0;
            previous = held | ~available;
            return pressed;
        }

        public void RequireRelease() => released = false;
        public bool WaitingForRelease => !released;

        public bool ConfirmPose(bool available, bool left, bool right, bool aligned = true)
        {
            if (!available) released = false;
            else if (!left && !right) released = true;
            if (!released || !left || !right || !aligned) return false;
            released = false;
            return true;
        }
    }

    /// <summary>
    /// 이 PC 한 사람의 입력을 교전 입력으로 바꾼다. 헤드셋이 켜져 있으면 컨트롤러, 아니면 키보드·마우스(개발 확인용, VR 검증 아님).
    /// 자리에 맞춰 XR Origin을 메카 눈높이 또는 공중포대 조종석에 놓고, 처음 추적될 때 "정면 = 북쪽"으로 맞춘다.
    /// <list type="bullet">
    /// <item>메카(P1): 왼 스틱 이동, 전시판은 왼 그립(그 밖에는 왼 트리거) + 왼팔 방향 = 가드(왼손이 얼굴 가운데보다 왼쪽이면 왼쪽을 막음),
    /// 오른 트리거를 쥔 채 오른손을 앞으로 뻗으면 주먹. 포가 켜진 장면에서는 오른 트리거 + 오른팔 방향 = 포.
    /// 키보드·마우스: 오른쪽 버튼 또는 Q = 왼쪽 막기, E = 오른쪽 막기, 왼쪽 버튼 = 주먹.
    /// 막기와 주먹은 임시 판정이다. 실제 로봇이 들어오면 기존 팔 조종의 판정으로 바꾼다.</item>
    /// <item>공중포대(P2): 오른손 방향 + 오른 트리거 = 기관포, 왼손으로 가리키고 왼 트리거 유지 → 놓기 = 미사일, 왼손 X 또는 오른손 B = 잠금 취소.</item>
    /// </list>
    /// 씬 구성은 메뉴 'Anseong → Sandbox → Build Z2 Skirmish'가 한다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SkirmishLocalInput : MonoBehaviour, ITunable
    {
        [SerializeField, Tooltip("조절 메뉴. 열려 있는 동안에는 스틱·트리거를 게임에 넘기지 않는다.")] Anseong.UI.TuningMenu menu;

        [SerializeField, Tooltip("XR Origin 루트. 자리에 맞춰 옮긴다.")] Transform rig;
        [SerializeField, Tooltip("컨트롤러 좌표의 기준(XR Origin의 Camera Offset).")] Transform trackingSpace;
        [SerializeField, Tooltip("머리(카메라).")] Transform head;
        [SerializeField, Tooltip("손 위치 표시(비면 안 그림).")] Transform leftHandMarker;
        [SerializeField] Transform rightHandMarker;
        [SerializeField, Tooltip("오른손 조준선.")] LineRenderer aimLine;
        [SerializeField, Tooltip("왼손 지시선(가드 방향 / 미사일 지시).")] LineRenderer pointerLine;

        [SerializeField, Tooltip("메카 발밑에서 조종사 눈까지(m).")] Vector3 mechEye = new Vector3(0f, 30f, 0f);
        [SerializeField, Tooltip("실제 로봇 모델의 팔(있으면 헤드셋의 두 손을 넘긴다).")] SkirmishMechArms mechArms;
        [SerializeField, Range(0.05f, 0.95f), Tooltip("트리거를 이만큼 당기면 누른 것으로 본다.")] float triggerPress = 0.5f;
        [SerializeField, Min(10f), Tooltip("조준선 길이(m).")] float lineLength = 250f;
        [SerializeField, Range(0.02f, 0.5f)] float mouseSensitivity = 0.12f;
        [SerializeField, Tooltip("이 자리를 자동 조작이 대신한다(혼자 구경·자동 시험용).")] bool useBot;
        [SerializeField, Min(0.1f), Tooltip("손이 앞으로 이 속도(m/s)보다 빠르게 나가면 주먹.")] float punchSpeed = 1.5f;
        [SerializeField, Min(0.05f), Tooltip("P2 숨기: 머리를 이만큼(m) 넘게 숙이면 숨은 것으로 본다.")] float hideDuck = 0.25f;
        [SerializeField, Min(0.05f), Tooltip("P2 숨기: 머리를 옆으로 이만큼(m) 넘게 비키면 숨은 것으로 본다.")] float hideSide = 0.4f;
        [SerializeField, Min(0.05f), Tooltip("주먹과 주먹 사이 최소 간격(초).")] float punchInterval = 0.35f;
        [SerializeField, Tooltip("헤드셋: 주먹이나 검이 적의 몸에 실제로 닿아야 맞은 것으로 친다. 끄면 손을 빠르게 내밀기만 해도 맞는다.")] bool contactHit = true;
        [SerializeField, Min(0f), Tooltip("적 몸통 둘레에 더하는 여유(m). 팔 길이 어림이 사람마다 달라서 조금 넉넉하게 둔다.")] float contactMargin = 3f;
        [SerializeField, Min(0.1f), Tooltip("휘두르기 한 번의 최대 길이(초).")] float swingSeconds = 0.6f;
        [SerializeField, Min(0f), Tooltip("가장 세게 휘둘렀을 때 피해가 늘어나는 폭. 0.25면 약하게 0.75배, 세게 1.25배.")] float powerSpread = 0.25f;
        [SerializeField, Min(0f), Tooltip("주먹 한 대의 피해(잽).")] float punchDamage = 25f;
        [SerializeField, Tooltip("P1 조종석(사람 크기, 원점 = 조종사 발밑). P1일 때만 보인다.")] Transform cockpit;
        [SerializeField, Tooltip("P1 화면에서 안 그릴 것(그림자는 남김). 눈이 들어가 있는 자기 로봇 머리.")] Renderer[] hideForPilot = new Renderer[0];
        [SerializeField, Tooltip("P1 카메라가 걸음·충격에 반응하는 정도.")] CameraFeelSettings cameraFeel = new CameraFeelSettings();
        [SerializeField, Range(0f, 1f), Tooltip("발을 디딜 때 두 컨트롤러 진동 세기. 0 = 끔.")] float stepHaptic = 0.45f;
        [SerializeField, Range(0f, 1f), Tooltip("맞았을 때 진동 세기.")] float hitHaptic = 0.9f;
        [SerializeField, Range(0f, 1f), Tooltip("막았을 때 진동 세기.")] float blockHaptic = 0.5f;
        [SerializeField, Tooltip("포스피드백 장치의 세기와 시간(임시값. 실물로 잰 뒤에 고친다).")] ExoCueSettings exoCues = new ExoCueSettings();
        [SerializeField, Tooltip("포스피드백 장치를 지키는 한도(임시값. 발열 한도는 아직 재지 않았다).")] ExoSafetySettings exoSafety = new ExoSafetySettings();
        [SerializeField, Min(1f), Tooltip("팔 보정 때 포스피드백 장치가 줄을 다 맞출 때까지 기다리는 한도(초). 넘으면 그 장치 없이 넘어간다.")] float exoCalibrationWait = 8f;
        [SerializeField, Tooltip("P1 화면에 두 손의 지시선을 그린다. 보스전의 P1은 겨눌 것이 없어서 끈다(포를 쓰는 장면에서만 켠다).")] bool mechLines;

        ExoOutput exo;
        internal AtlasFeedback Feedback { get; private set; }
        readonly SkirmishExoRules.BuildingFeedback buildingFeedback = new SkirmishExoRules.BuildingFeedback();
        /// <summary>포스피드백 장치로 나가는 길(기록 포함). 헤드셋이 없어도 있다.</summary>
        public ExoOutput Exo => exo;
        public bool ExoPlay { get; set; }

        /// <summary>
        /// 방패가 향한 수평 방향(순수). 조종사가 보고 있는 쪽이다.
        /// 컨트롤러가 가리키는 방향은 쓰지 않는다: 팔을 들어 막으면 컨트롤러는 위나 옆을 봐서, 포탄을 보고 방패를 들어도 안 막힌다.
        /// 고개를 바닥이나 하늘로 거의 곧게 향하고 있으면 머리 윗면이 향한 쪽으로 대신한다.
        /// </summary>
        public static Vector3 GuardFacing(Vector3 headForward, Vector3 headUp)
        {
            var flat = new Vector3(headForward.x, 0f, headForward.z);
            if (flat.sqrMagnitude >= 0.03f) return flat.normalized;
            var up = new Vector3(headUp.x, 0f, headUp.z) * (headForward.y < 0f ? 1f : -1f);
            return up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.forward;
        }

        InputAction rightRotation, rightPointer, rightPosition, rightTrigger, rightSecondary;
        InputAction rightPrimary, leftSecondary, rightGrip, leftClick, rightClick, leftMenu, rightMenu;
        InputAction leftRotation, leftPointer, leftPosition, leftTrigger, leftPrimary, leftStick, headPosition, headRotation, leftGrip;
        InputAction headTracking, rightTracking, leftTracking;
        readonly ExhibitionButtons buttons = new ExhibitionButtons();
        XRManagerSettings startedXR;
        bool xrStarting;
        // Foundry waits for a tracked headset and both grips. No monitor fallback.
        internal bool FoundryVR { get; set; }
        static bool LivePose(InputAction state, InputAction position, InputAction rotation) =>
            state != null && state.controls.Count > 0 && Tracked(state)
            && position.controls.Count > 0 && rotation.controls.Count > 0
            && ArmCalibration.Finite(position.ReadValue<Vector3>()) && ArmCalibration.ValidRotation(rotation.ReadValue<Quaternion>());
        internal bool HeadTracked => LivePose(headTracking, headPosition, headRotation);
        internal bool HandsTracked => LivePose(leftTracking, leftPosition, leftRotation)
            && LivePose(rightTracking, rightPosition, rightRotation)
            && leftPosition.ReadValue<Vector3>().sqrMagnitude > .0001f && rightPosition.ReadValue<Vector3>().sqrMagnitude > .0001f;
        public bool MonitorStartAllowed => !xrStarting && startedXR == null && !VrActive && !XRSettings.isDeviceActive;

        // 공용 프로젝트의 XR 자동 시작은 꺼져 있다. 전시판에서 직접 연 로더만 종료한다.
        public System.Collections.IEnumerator StartExhibitionXR()
        {
            xrStarting = true;
            yield return null; // 그래픽 초기화와 자동 시연 옵션 처리가 끝난 뒤에 연다.
            xrStarting = false;
            if (useBot || !isActiveAndEnabled || Application.isBatchMode) yield break;
            var manager = XRGeneralSettings.Instance?.Manager;
            if (manager == null || manager.activeLoader != null) yield break;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // 전시판은 로더가 눈별 출력 대상을 만들기 전에 설정한다. 에디터의 공용 XR 자산은 바꾸지 않는다.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-vrSinglePass") < 0)
                UnityEngine.XR.OpenXR.OpenXRSettings.Instance.renderMode = UnityEngine.XR.OpenXR.OpenXRSettings.RenderMode.MultiPass;
#endif
            xrStarting = true;
            yield return manager.InitializeLoader();
            xrStarting = false;
            if (manager.activeLoader == null)
            {
                Debug.LogWarning(FoundryVR ? "[Foundry VR] OpenXR unavailable. Connect PC Link and relaunch."
                    : "[Skirmish] OpenXR 연결 실패. PC 입력을 사용합니다. PC Link 연결 후 다시 실행하세요.");
                yield break;
            }
            if (!isActiveAndEnabled) { manager.DeinitializeLoader(); yield break; }
            startedXR = manager;
            manager.StartSubsystems();
            Debug.Log($"[Skirmish] 전시판 XR 시작 {manager.activeLoader.name} · {XRSettings.stereoRenderingMode} · {SystemInfo.graphicsDeviceType}");
        }

        static bool Tracked(InputAction state) => state.controls.Count == 0 || TrackingStateRules.IsPoseTracked(state.ReadValue<int>());

        public bool StartPressed(TitleHangar title, bool waiting)
        {
            if (title) title.ClearPointers();
            if (!waiting || !title || !title.Presented || !VrActive || MenuOpen || useBot ||
                Seat != SkirmishSeat.Mech || !HeadTracked || !recentered)
                return buttons.StartPressed(0, 0, 0);

            var space = trackingSpace ? trackingSpace : rig;
            var frame = Quaternion.Euler(0, -SeatYaw, 0);
            int held = 0, available = 0, aimed = 0;
            // 손마다 여섯 비트를 따로 기록해서 그립을 쥐고 있어도 다른 버튼을 누를 수 있다.
            void Hand(bool left, InputAction tracking, InputAction position, InputAction rotation,
                InputAction pointer, InputAction primary, InputAction secondary, InputAction trigger,
                InputAction grip, InputAction click, InputAction menu)
            {
                if (!LivePose(tracking, position, rotation)) return;
                var pos = position.ReadValue<Vector3>();
                if (pos.sqrMagnitude < .0001f) return;
                int shift = left ? 0 : 6;
                int handMask = 0b111111 << shift;
                available |= handMask;
                held |= ((primary.IsPressed() ? 1 : 0) | (secondary.IsPressed() ? 2 : 0) |
                         (trigger.ReadValue<float>() >= triggerPress ? 4 : 0) |
                         (grip.ReadValue<float>() >= triggerPress ? 8 : 0) |
                         (click.IsPressed() ? 16 : 0) | (menu.IsPressed() ? 32 : 0)) << shift;
                var origin = frame * space.TransformVector(pos - centeredHead);
                var direction = frame * space.rotation * Rotation(pointer, rotation) * Vector3.forward;
                if (title.Point(left, origin, direction)) aimed |= handMask;
            }
            Hand(true, leftTracking, leftPosition, leftRotation, leftPointer,
                leftPrimary, leftSecondary, leftTrigger, leftGrip, leftClick, leftMenu);
            Hand(false, rightTracking, rightPosition, rightRotation, rightPointer,
                rightPrimary, rightSecondary, rightTrigger, rightGrip, rightClick, rightMenu);
            return buttons.StartPressed(held, available, aimed);
        }
        float yaw, pitch;
        public float MonitorPitch => pitch;
        bool recentered;
        Vector3 centeredHead;
        Vector3 rigOffset;
        int punchSeq;
        float nextPunchAt;
        readonly PunchSwing rightSwing = new PunchSwing(), leftSwing = new PunchSwing();
        readonly LeftPunchGate leftGate = new LeftPunchGate();
        readonly FoundrySlash slash = new FoundrySlash();
        bool FoundryFists => FoundryVR && TwoFists;
        float FistSpeed => FoundryFists ? punchSpeed * (FoundryDuel.PunchSpeed / 1.5f) : punchSpeed;
        bool lastPunchLeft;
        public bool TwoFists { get; set; }
        public bool ExhibitionControls { get; set; }
        public FinaleStep FinishStep { get; set; }
        public float ChargeLevel { get; set; }
        float nextPulse;
        bool swordFight, compareLocked;
        [SerializeField, Tooltip("1막 검을 팔 뻗기 때 잰 오른손 회전으로 조종하고 옆·위아래 움직임도 받는다. 끄면 손목 고정과 전방 속도만 쓴다.")]
        bool trackSword = true;
        public bool SwordFight
        {
            get => swordFight;
            set
            {
                if (swordFight == value) return;
                swordFight = value;
                ResetRightSwing();
                compareLocked = false;
            }
        }
        public bool CompareSwordPressed => VrActive && leftPrimary.WasPressedThisFrame();
        public string SwordModeLabel => trackSword ? "검  ·  손목 회전" : "기존  ·  손목 고정";

        void ResetRightSwing()
        {
            previousBlade = false;
            hasLastRight = false;
            rightSwing.Reset();
            slash.Reset();
            rightPeak = 0f;
        }

        public void ToggleSwordControl()
        {
            trackSword = !trackSword;
            ResetRightSwing();
            compareLocked = true;
        }

        // 개인 보정: 0 = 팔 뻗기를 기다림, 1 = 가드 자세를 기다림, 2 = 끝났거나 하지 않음.
        int calibrationStep = 2;
        /// <summary>이 PC의 조종사가 지금 해야 하는 보정 단계(화면 안내가 읽는다). 2 = 할 것 없음.</summary>
        public static int CalibrationStep { get; private set; } = 2;
        internal PilotDock Dock { get; set; }
        /// <summary>방금 보정 자세가 맞지 않아 다시 해야 한다.</summary>
        public static bool CalibrationRetry { get; private set; }
        public static bool CalibrationRelease { get; private set; }
        /// <summary>포스피드백 장치가 같은 보정 자세에서 줄을 감아 맞추는 중이다. 조종사는 자세를 그대로 둔다(화면 안내가 읽는다).</summary>
        public static bool CalibrationDeviceWait { get; private set; }
        bool exoCalibrating;
        double exoCalibrationUntil;

        /// <summary>새 판의 준비 장면이 시작될 때: 앞사람의 보정을 지우고 처음부터 받는다. 장치도 다 끄고 새로 보정한다.</summary>
        public void BeginCalibration()
        {
            // 보정 도중 추적이 끊겨도 완료로 처리하지 않는다. PC 시연은 처음부터 보정이 없다.
            calibrationStep = VrActive && Seat == SkirmishSeat.Mech && mechArms != null && !useBot ? 0 : 2;
            CalibrationStep = calibrationStep; CalibrationDeviceWait = false;
            buttons.RequireRelease(); CalibrationRelease = CalibrationRetry = false; exoCalibrating = false;
            ResetRightSwing(); leftSwing.Reset(); leftGate.Reset();
            if (mechArms != null) mechArms.ClearCalibration();
            exo?.StopAll(Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>건너뛴 판은 장치 없이 진행한다. 이전 착용자의 범위를 재사용하지 않는다.</summary>
        public void SkipCalibration()
        {
            Feedback?.Disable();
            if (Dock) { Dock.Fit=null; Dock.Training.Skip(); }
            CalibrationStep = calibrationStep = 2; CalibrationDeviceWait = false; CalibrationRelease = CalibrationRetry = false; exoCalibrating = false;
            exo?.StopAll(Time.realtimeSinceStartupAsDouble);
        }

        // 보정 뒤 영상 동안은 출력을 풀어 두고 실제 전투의 첫 팔 위치와 함께 자동을 켠다.
        void NextCalibrationStep() => calibrationStep++;
        float rightPeak, leftPeak, punchPower = 1f;
        bool hasTarget, requireContact;
        Vector3 targetBottom, targetTop;
        float targetRadius, targetReach;
        bool previousBlade;
        bool glanceOnly;
        Vector3 previousGrip, previousTip;

        /// <summary>
        /// 칠 수 있는 적의 몸통(아래 끝, 위 끝, 반지름)과 주먹 앞으로 더 닿는 길이(검이면 검 길이). 매 프레임 진행 쪽이 넣는다.
        /// 적이 없으면 has = false.
        /// </summary>
        public void SetStrikeTarget(bool has, Vector3 bottom, Vector3 top, float radius, float reach,
            bool requireContact = false, bool glanceOnly = false)
        {
            if(this.glanceOnly!=glanceOnly)
            {
                slash.ChangeWindow();
                previousBlade=false;
                this.glanceOnly=glanceOnly;
            }
            hasTarget = has; targetBottom = bottom; targetTop = top; targetRadius = radius; targetReach = reach;
            this.requireContact = requireContact;
        }

        bool FoundryCounter(bool held, Vector3 delta, Vector3 ahead, float dt)
        {
            bool active = held && hasTarget;
            bool crossing = false;
            if (active && mechArms != null && mechArms.RightFist(out var fist, out var axis, out _, out _))
            {
                var grip = fist - targetBottom;
                var tip = grip + axis * targetReach;
                crossing = PunchContact.Touches(fist, axis, targetReach, targetBottom, targetTop, targetRadius, out _)
                    || (previousBlade && PunchContact.SweptBlade(previousGrip, previousTip, grip, tip, targetTop - targetBottom, targetRadius));
                previousGrip = grip;
                previousTip = tip;
                previousBlade = true;
            }
            else previousBlade = false;
            return slash.Tick(active, delta, ahead, dt, crossing);
        }

        /// <summary>
        /// 보스전에서는 멀어도 휘두르기를 추적한다. 날아온 구조물은 쳐도 보스 몸에 닿지 않으면 명중하지 않는다.
        /// 마무리 등 동작 입력을 받는 장면은 종전의 거리 보조를 유지한다.
        /// </summary>
        bool Swing(bool left, bool held, float speed, float dt, ref float peak)
        {
            Vector3 fist = default, forward = default, shoulder = default; float arm = 0f;
            var swing = left ? leftSwing : rightSwing;
            bool byContact = contactHit && hasTarget && mechArms != null && mechArms.Fist(left, out fist, out forward, out shoulder, out arm);
            bool blade = !left && SwordFight && trackSword;
            if (blade && (!held || !byContact)) previousBlade = false;
            if ((left || blade) && requireContact && !byContact) { swing.Reset(); return false; }
            float radius = targetRadius + contactMargin;
            if (byContact && !requireContact)
            {
                float gap = PunchContact.Distance(shoulder, shoulder, targetBottom, targetTop, out _) - radius;
                byContact = gap <= arm + targetReach;
            }
            if (!byContact)
            {
                // 왼손은 8cm를 확인하므로 양손을 번갈아 뻗으면 판정 시각이 조금 어긋난다.
                // 간격이 거의 끝났을 때 새 동작을 소모하지 않는다. 다음 프레임에도
                // 속도가 충분해야 하며, 이미 적중한 오른손은 계속 감속을 확인한다.
                if (FoundryFists && (left || !swing.Swinging))
                {
                    float remaining = nextPunchAt - Time.unscaledTime;
                    if (remaining > 0f && remaining <= .065f) return false;
                }
                // The Foundry uses the duel's range test. A sustained reach
                // can score only once, until this hand slows or retracts.
                if (FoundryFists && !left)
                    return swing.Tick(held, speed, FistSpeed, true, dt, float.PositiveInfinity) == SwingEvent.Hit;
                swing.Reset();
                if (!held || speed < FistSpeed) return false;
                punchPower = Power(speed);
                return true;
            }
            bool touching = PunchContact.Touches(fist, forward, targetReach, targetBottom, targetTop, radius, out _);
            if (blade && held)
            {
                var grip = fist - targetBottom;
                var tip = grip + forward * targetReach;
                if (!touching && previousBlade && (swing.Swinging || speed >= punchSpeed))
                    touching = PunchContact.SweptBlade(previousGrip, previousTip, grip, tip, targetTop - targetBottom, radius);
                previousGrip = grip; previousTip = tip; previousBlade = true;
            }
            if (!swing.Swinging) peak = 0f;
            peak = Mathf.Max(peak, speed);
            var swung = swing.Tick(held, speed, punchSpeed, touching, dt, swingSeconds);
            if (swung != SwingEvent.Hit) return false;
            punchPower = Power(peak);
            return true;
        }

        /// <summary>휘두른 빠르기에 따른 피해 배수. 겨우 넘긴 빠르기면 약하게, 그 세 배면 가장 세게.</summary>
        float Power(float speed) => 1f + powerSpread * (2f * Mathf.InverseLerp(punchSpeed, punchSpeed * 3f, speed) - 1f);
        Vector3 lastRightLocal, lastLeftRelative;
        bool hasLastRight, hasLastLeft;
        readonly MechCameraFeel feel = new MechCameraFeel();
        const float FilmEyeHeight = 1.6f;
        float eyeHeight = FilmEyeHeight;     // 조종사 눈높이(m). 헤드셋이면 정면을 맞출 때 잰다.
        bool pilotView, pilotViewSet;

        public MechCameraFeel Feel => feel;

        public SkirmishSeat Seat { get; private set; }
        public MechInput Mech { get; private set; }
        public GunnerInput Gunner { get; private set; }
        public bool UseBot { get => useBot; set => useBot = value; }
        /// <summary>차폐판이 부서졌다(서버 상태). 부서진 뒤에는 차폐판이 펴졌는지와 상관없이 맨팔로 막는다.</summary>
        public bool ShieldBroken { get; set; }
        /// <summary>헤드셋이 켜져 있어 컨트롤러 입력을 쓰는 중.</summary>
        public bool VrActive { get; private set; }

        public void Bind(Transform rigRoot, Transform tracking, Transform headTransform, Transform leftMarker, Transform rightMarker,
            LineRenderer aim, LineRenderer pointer)
        {
            rig = rigRoot; trackingSpace = tracking; head = headTransform;
            leftHandMarker = leftMarker; rightHandMarker = rightMarker; aimLine = aim; pointerLine = pointer;
        }

        public void BindMech(SkirmishMechArms arms, Vector3 eye)
        {
            mechArms = arms; mechEye = eye;
        }

        public void BindMenu(Anseong.UI.TuningMenu tuningMenu) => menu = tuningMenu;

        /// <summary>조절 메뉴가 열려 있다. 그동안 조종석과 계기는 숨긴다(메뉴 글자를 가린다).</summary>
        public bool MenuOpen => menu != null && menu.IsOpen;

        public void AddTuning(TuningList list)
        {
            const string Fist = "교전: 주먹·막기", Cam = "교전: 카메라";
            list.Describe(Fist, "전시판은 왼손 그립으로 방어한다. 검이 부러지면 공격할 손의 트리거를 쥐고 뻗는다.\n한 번 뻗으면 한 대만 나가는지, 예고를 보고 막을 시간이 되는지 본다.");
            list.AddFloat(Fist, "sk.punchSpeed", "주먹으로 치는 손 속도(m/s)", () => punchSpeed, v => punchSpeed = v, 0.5f, 4f, 0.1f, 1);
            list.AddFloat(Fist, "sk.punchInterval", "주먹 사이 최소 간격(초)", () => punchInterval, v => punchInterval = v, 0.1f, 1f, 0.05f);
            list.AddFloat(Fist, "sk.triggerPress", "트리거를 누른 것으로 보는 깊이", () => triggerPress, v => triggerPress = v, 0.1f, 0.9f, 0.05f);
            list.AddCheck(Fist, "sk.punchOnce", "한 번 뻗으면 주먹이 한 대만 나간다");
            list.AddCheck(Fist, "sk.guardSide", "왼손을 둔 쪽(왼쪽·오른쪽)이 막힌다");
            list.AddCheck(Fist, "sk.guardTime", "예고를 보고 막을 시간이 충분하다");

            list.Describe(Cam, "스틱으로 걷고, 한 대 맞아 보고, 한 번 막아 본다.\n어지러우면 걸음·충격 반응을 줄이거나 끈다.");
            list.AddToggle(Cam, "sk.cam.shakes", "조종석 잔진동", () => cameraFeel.shakes, v => cameraFeel.shakes = v);
            list.AddFloat(Cam, "sk.cam.weight", "조종석 반응 최대 거리 (0은 고정)", () => cameraFeel.maxOffset, v => cameraFeel.maxOffset = v, 0f, 0.12f, 0.005f, 3);
            list.AddToggle(Cam, "sk.cam.steps", "걸음마다 내려앉기", () => cameraFeel.steps, v => cameraFeel.steps = v);
            list.AddFloat(Cam, "sk.cam.stepDip", "걸음에 내려앉는 깊이(m)", () => cameraFeel.stepDip, v => cameraFeel.stepDip = v, 0f, 0.08f, 0.005f, 3);
            list.AddToggle(Cam, "sk.cam.impacts", "맞거나 막을 때 밀림", () => cameraFeel.impacts, v => cameraFeel.impacts = v);
            list.AddFloat(Cam, "sk.cam.hitPush", "맞았을 때 밀리는 거리(m)", () => cameraFeel.hitPush, v => cameraFeel.hitPush = v, 0f, 0.2f, 0.01f);
            list.AddFloat(Cam, "sk.cam.blockPush", "막았을 때 밀리는 거리(m)", () => cameraFeel.blockPush, v => cameraFeel.blockPush = v, 0f, 0.2f, 0.01f);
            list.AddFloat(Cam, "sk.hap.step", "걸음 진동", () => stepHaptic, v => stepHaptic = v, 0f, 1f, 0.05f);
            list.AddFloat(Cam, "sk.hap.hit", "맞았을 때 진동", () => hitHaptic, v => hitHaptic = v, 0f, 1f, 0.05f);
            list.AddFloat(Cam, "sk.hap.block", "막았을 때 진동", () => blockHaptic, v => blockHaptic = v, 0f, 1f, 0.05f);
            list.AddCheck(Cam, "sk.walkComfort", "걷고 멈출 때 어지럽지 않다");
            list.AddCheck(Cam, "sk.hitComfort", "맞았을 때 밀림이 불쾌하지 않다");
            list.AddCheck(Cam, "sk.eyeHeight", "눈높이가 로봇 머리 높이로 느껴진다");

            const string Hud = "교전: 계기";
            list.AddCheck(Hud, "sk.cockpitView", "조종석 틀이 적과 앞을 가리지 않는다");
        }

        public Transform CockpitRoot => cockpit;
        public void BindCockpit(Transform cockpitRoot, Renderer[] hidden)
        {
            cockpit = cockpitRoot; hideForPilot = hidden ?? new Renderer[0];
        }

        /// <summary>조종석을 눈 아래 발밑 자리에 놓는다. P1이 아니면 숨긴다(P2 화면에는 조종석이 안 보인다).</summary>
        public void PlaceCockpit(Vector3 eye, bool asPilot)
        {
            if (cockpit != null)
            {
                if (cockpit.gameObject.activeSelf != asPilot) cockpit.gameObject.SetActive(asPilot);
                if (asPilot) cockpit.SetPositionAndRotation(eye + Vector3.down * eyeHeight, Quaternion.Euler(0f, mechYaw + shownTurn, 0f));
            }
            if (pilotViewSet && pilotView == asPilot) return;
            pilotView = asPilot; pilotViewSet = true;
            foreach (var r in hideForPilot)
                if (r != null) r.shadowCastingMode = asPilot ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        /// <summary>자리가 바뀌면 다음 프레임에 정면을 다시 맞춘다.</summary>
        public void SetSeat(SkirmishSeat seat)
        {
            if (Mathf.Approximately(cameraFeel.shakeRate, 19f)) cameraFeel.shakeRate = 11f;
            if (seat == Seat && recentered) return;
            Seat = seat;
            recentered = false;
            // 유리 계기는 정면이 기준이다. 이 초기 각도는 마우스로 보는 모니터에만 쓴다.
            bool glass = seat == SkirmishSeat.Mech && TryGetComponent<BossFightHud>(out var hud) && hud.UsesGlass;
            pitch = seat == SkirmishSeat.Gunner ? 25f : glass ? 0f : 5f;
            yaw = 0f;
        }

        /// <summary>P2 자리에서 정면으로 삼는 방향(°, 0 = 북쪽). 장면 수치에서 온다.</summary>
        public float GunnerYaw { get; set; }
        /// <summary>로봇이 바라보는 방향(°). 조종석과 P1의 정면이 이쪽을 본다. 장면 수치에서 온다.</summary>
        public float MechYaw { get => mechYaw; set => mechYaw = value; }
        /// <summary>
        /// 로봇의 몸이 처음 방향에서 돌아가 있는 각도(교전 상태에서 온다). 조종석 틀과 로봇의 팔이 이만큼 돈다.
        /// 헤드셋의 시야와 눈 위치는 돌리지 않는다(게임이 방향을 돌리지 않는다). 모니터에서는 고개가 없으니 화면도 같이 돈다.
        /// </summary>
        public float MechTurn { get; set; }
        float shownTurn;
        [SerializeField, HideInInspector] float mechYaw;
        float SeatYaw => Seat == SkirmishSeat.Gunner ? GunnerYaw : mechYaw;
        /// <summary>로봇 발밑에서 조종사 눈까지(로봇 방향을 반영한 월드 벡터).</summary>
        public Vector3 MechEyeWorld => Quaternion.Euler(0f, mechYaw, 0f) * mechEye;

        /// <summary>운영자가 착용자 정면을 다시 맞출 때.</summary>
        public void Recenter() => recentered = false;

        // XROrigin은 추적 기준에 따라 Camera Offset을 옮길 수 있다. 손과 머리를 같은 좌표계에서 계산한다.
        public static Vector3 SeatOffset(Transform root, Transform space, Vector3 neutralHead)
            => root.position - space.TransformPoint(neutralHead);

        static InputAction Action(string binding)
        {
            var action = new InputAction(type: InputActionType.Value, binding: binding);
            action.Enable();
            return action;
        }

        void OnEnable()
        {
            const string R = "<XRController>{RightHand}/", L = "<XRController>{LeftHand}/";
            rightRotation = Action(R + "deviceRotation"); rightPointer = Action(R + "pointerRotation");
            rightPosition = Action(R + "devicePosition"); rightTrigger = Action(R + "trigger"); rightSecondary = Action(R + "secondaryButton");
            rightPrimary = Action(R + "primaryButton"); leftSecondary = Action(L + "secondaryButton");
            rightGrip = Action(R + "grip"); leftMenu = Action(L + "menu"); rightMenu = Action(R + "menu");
            leftClick = Action(L + "thumbstickClicked"); rightClick = Action(R + "thumbstickClicked");
            headTracking = Action("<XRHMD>/trackingState");
            rightTracking = Action(R + "trackingState"); leftTracking = Action(L + "trackingState");
            leftRotation = Action(L + "deviceRotation"); leftPointer = Action(L + "pointerRotation");
            leftPosition = Action(L + "devicePosition"); leftTrigger = Action(L + "trigger"); leftPrimary = Action(L + "primaryButton");
            leftStick = Action(L + "thumbstick");
            leftGrip = Action(L + "grip");
            headPosition = Action("<XRHMD>/centerEyePosition"); headRotation = Action("<XRHMD>/centerEyeRotation");
            // 포스피드백 장치: 포트는 -exoLeft COM3 / -exoRight COM4. -exoLog <파일>을 주면 장치가 없어도 나가는 명령을 전부 적는다.
            if (IntroReview.Requested) return;
            var args = System.Environment.GetCommandLineArgs();
            // The ATLAS transport and the legacy motor transport are mutually exclusive.
            if (System.Array.IndexOf(args, "-atlasMonitor") >= 0)
            {
                Feedback = AtlasFeedback.Open();
                return;
            }
            bool r7 = System.Array.IndexOf(args, "-exoR7") >= 0;
            exo = new ExoOutput(ExoArmLink.PortFromCommandLine(args, "-exoLeft") ?? (r7 ? ExoTcpLink.Left : null),
                ExoArmLink.PortFromCommandLine(args, "-exoRight") ?? (r7 ? ExoTcpLink.Right : null),
                exoSafety, ExoArmLink.PortFromCommandLine(args, "-exoLog"));
        }

        void OnDisable()
        {
            Feedback?.Dispose();
            Feedback = null;
            exo?.Dispose();
            exo = null;
            if (startedXR != null && startedXR.activeLoader != null) startedXR.DeinitializeLoader();
            startedXR = null;
            foreach (var action in new[] { rightRotation, rightPointer, rightPosition, rightTrigger, rightSecondary,
                         rightPrimary, leftSecondary, rightGrip, leftMenu, rightMenu, leftClick, rightClick,
                         headTracking, rightTracking, leftTracking,
                         leftRotation, leftPointer, leftPosition, leftTrigger, leftPrimary, leftStick, headPosition, headRotation, leftGrip })
                action?.Dispose();
        }

        /// <summary>조준 자세(pointer)가 있으면 그것을, 없으면 쥔 자세를 쓴다.</summary>
        static Quaternion Rotation(InputAction pointer, InputAction device)
        {
            var q = pointer.controls.Count > 0 ? pointer.ReadValue<Quaternion>() : device.ReadValue<Quaternion>();
            return q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f ? Quaternion.identity : q;
        }

        /// <param name="anchor">이 자리의 눈 위치(메카 눈 또는 공중포대 조종석).</param>
        public void Read(Vector3 mechPosition, Vector3 gunnerPost)
        {
            if (Feedback!=null && Feedback.Unloaded && Keyboard.current!=null && Keyboard.current.f8Key.isPressed)
                Feedback.Disable();
            bool active = XRSettings.isDeviceActive && headRotation.controls.Count > 0;
            if (FoundryVR && !active)
            {
                if (Dock && Dock.Active) { Dock.Lost(); buttons.RequireRelease(); }
                if (Feedback?.Fit?.Active==true || (Feedback?.AutoSetup==true && calibrationStep==1)) Feedback.Disable();
                VrActive = false; Mech = default; return;
            }
            ReadInput(mechPosition, gunnerPost, active, Time.deltaTime);
        }

        internal void ReadTracked(Vector3 mechPosition, float dt) => ReadInput(mechPosition, default, true, dt);

        internal void ReadDispatch(DispatchSequence sequence, float seconds, float dt, Vector3 eyeAnchor)
        {
            var space = trackingSpace != null ? trackingSpace : rig;
            var frame = Quaternion.Euler(0,-SeatYaw,0);
            Vector3? Point(InputAction track, InputAction pos, InputAction rotation)
            {
                if (!HeadTracked || !LivePose(track,pos,rotation)) return null;
                var p=pos.ReadValue<Vector3>();
                if (p.sqrMagnitude < .0001f) return null;
                return frame*(space.TransformPoint(p)-eyeAnchor);
            }
            var l=Point(leftTracking,leftPosition,leftRotation);
            var r=Point(rightTracking,rightPosition,rightRotation);
            bool next=r.HasValue && rightPrimary.IsPressed();
            bool trigger=(r.HasValue && rightTrigger.ReadValue<float>()>=triggerPress) ||
                         (l.HasValue && leftTrigger.ReadValue<float>()>=triggerPress);
            if (sequence.Tick(seconds,dt,l,r,next,trigger))
            {
                float amplitude=sequence.Approved ? .52f : .19f;
                foreach (var node in new[]{XRNode.LeftHand,XRNode.RightHand})
                    UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0,amplitude,sequence.Approved ? .11f : .04f);
            }
        }

        void ReadInput(Vector3 mechPosition, Vector3 gunnerPost, bool active, float dt)
        {
            if (rig == null || head == null) return;
            exo?.Tick(Time.realtimeSinceStartupAsDouble);
            var anchor = Seat == SkirmishSeat.Mech ? mechPosition + MechEyeWorld : gunnerPost;
            bool wasVr = VrActive;
            VrActive = active;
            bool exoAllowed = VrActive && !useBot && Seat == SkirmishSeat.Mech && !MenuOpen && Time.timeScale > 0f;
            if (!exoAllowed && exo != null && exo.InUse) exo.StopAll(Time.realtimeSinceStartupAsDouble);
            if (VrActive && !wasVr) Recenter();
            shownTurn = Seat == SkirmishSeat.Mech ? Mathf.MoveTowardsAngle(shownTurn, MechTurn, 45f * dt) : 0f;
            var bodyTurn = Quaternion.Euler(0f, shownTurn, 0f);

            Vector3 rightDirection, leftDirection, move;
            bool rightHeld, leftHeld, cancel, guardHeld, punched = false, hide, mark = false, dash = false;
            var guardSide = PilotSide.Left;
            bool punchedLeft = false;
            var pose = FinishPose.Lost;
            bool charging = FinishStep == FinaleStep.Charge || FinishStep == FinaleStep.Armed;
            if (VrActive)
            {
                var space = trackingSpace != null ? trackingSpace : rig;
                var headLocal = headPosition.ReadValue<Vector3>();
                var orientation = headRotation.ReadValue<Quaternion>();
                if (!recentered && Tracked(headTracking) && ArmCalibration.Finite(headLocal) && ArmCalibration.ValidRotation(orientation))
                {
                    // 지금 보는 쪽을 자리의 정면(P1은 북쪽 +Z)으로, 지금 머리 위치를 자리의 눈 위치로.
                    float headYaw = orientation.eulerAngles.y;
                    rig.rotation = Quaternion.Euler(0f, SeatYaw - headYaw, 0f);
                    centeredHead = headLocal;
                    eyeHeight = Mathf.Clamp(-SeatOffset(rig, space, centeredHead).y, 1f, 2.1f);
                    recentered = true;
                }
                if (recentered) rigOffset = SeatOffset(rig, space, centeredHead);
                rig.position = anchor + rigOffset;
                // 숨기(P2): 정면을 맞췄을 때의 머리 자리에서 아래로 숙였거나 옆으로 비켰는가.
                var lean = space.TransformVector(headLocal - centeredHead);
                hide = lean.y < -hideDuck || Mathf.Abs(Vector3.Dot(lean, Quaternion.Euler(0f, SeatYaw, 0f) * Vector3.right)) > hideSide;
                rightDirection = space.rotation * (Rotation(rightPointer, rightRotation) * Vector3.forward);
                leftDirection = space.rotation * (Rotation(leftPointer, leftRotation) * Vector3.forward);
                rightHeld = rightTrigger.ReadValue<float>() >= triggerPress;
                leftHeld = leftTrigger.ReadValue<float>() >= triggerPress;
                cancel = leftPrimary.ReadValue<float>() > 0.5f || rightSecondary.ReadValue<float>() > 0.5f;
                if (Feedback!=null && (Feedback.Fit!=null || calibrationStep==1) && leftPrimary.IsPressed()) Feedback.Disable();
                // P2: 왼손 옆 버튼(그립)을 쥐면 왼손이 가리키는 땅을 P1에게 짚어 준다.
                mark = leftGrip.ReadValue<float>() > 0.5f;
                // P1: 오른손 위쪽 버튼(B)으로 확 빠진다.
                dash = rightSecondary.ReadValue<float>() > 0.5f;
                var stick = leftStick.ReadValue<Vector2>();
                // 스틱은 지금 바라보는 쪽 기준이다. 방향은 사람이 몸을 돌려 정하고, 게임은 시야를 돌리지 않는다(선우 2026-12-01).
                move = Quaternion.Euler(0f, head.eulerAngles.y, 0f) * new Vector3(stick.x, 0f, stick.y);
                var rightLocal = rightPosition.ReadValue<Vector3>();
                var leftLocal = leftPosition.ReadValue<Vector3>();
                var leftRelative = leftLocal - headLocal;
                var rightSample = FoundryVR && SwordFight ? rightLocal - headLocal : rightLocal;
                var leftWorld = space.TransformPoint(leftLocal);
                var rightWorld = space.TransformPoint(rightLocal);
                var rightGripWorld = space.rotation * rightRotation.ReadValue<Quaternion>();
                bool rightValid = rightPosition.controls.Count > 0 && Tracked(rightTracking) && Tracked(headTracking)
                    && ArmCalibration.Finite(rightLocal) && ArmCalibration.ValidRotation(rightGripWorld);
                if (Seat == SkirmishSeat.Mech && mechArms != null && !mechLines)
                {
                    Hide(rightHandMarker); Hide(leftHandMarker);
                }
                else
                {
                    Place(rightHandMarker, rightWorld, rightDirection);
                    Place(leftHandMarker, leftWorld, leftDirection);
                }
                guardHeld = DualStrike.Guard(ExhibitionControls, leftHeld, leftGrip.ReadValue<float>() >= triggerPress);
                // 왼손이 얼굴 가운데보다 왼쪽이면 왼쪽을, 오른쪽이면 오른쪽을 막는다.
                guardSide = Vector3.Dot(leftWorld - head.position, head.right) < 0f ? PilotSide.Left : PilotSide.Right;
                // 양손의 휘두르기는 따로 추적하고, 실제 타격 번호와 최소 간격은 공유한다.
                if (!rightHeld) compareLocked = false;
                bool guiding = Dock && Dock.Active;
                bool canStrike = !guiding && FinishStep == FinaleStep.None && !MenuOpen && !useBot && calibrationStep >= 2 && dt > 0f;
                var ahead = SkirmishMath.Flat(head.forward);
                if (canStrike && rightValid && hasLastRight && !compareLocked)
                {
                    var delta = space.TransformDirection(rightSample - lastRightLocal);
                    var velocity = delta / dt;
                    float speed = Vector3.Dot(velocity, ahead);
                    if (FoundryVR && SwordFight)
                        punched = FoundryCounter(rightHeld, delta, ahead, dt);
                    else if (SwordFight && trackSword && !PunchContact.TrySwordSpeed(velocity, ahead, dt, out speed))
                        ResetRightSwing();
                    else punched = Swing(false, rightHeld, speed, dt, ref rightPeak);
                }
                else ResetRightSwing();
                bool leftValid = leftPosition.controls.Count > 0 && Tracked(leftTracking) && leftLocal.sqrMagnitude > 0.0001f;
                if (ExhibitionControls) guardHeld &= leftValid && Tracked(headTracking);
                if (canStrike && leftValid && hasLastLeft)
                {
                    var delta = space.TransformDirection(leftRelative - lastLeftRelative);
                    // 가드가 풀리고 손이 멈춘 때부터 대기한다. 검지를 당기며 뻗어도 첫 펀치를 놓치지 않는다.
                    bool extend = leftGate.Tick(TwoFists && !guardHeld, delta, ahead, dt, FistSpeed, FoundryFists)
                        && DualStrike.LeftStrike(TwoFists, leftHeld, guardHeld);
                    if (extend && !punched)
                    {
                        punchedLeft = Swing(true, true, Vector3.Dot(delta, ahead) / dt, dt, ref leftPeak);
                        if (punchedLeft) { punched = true; leftGate.Reset(); }
                    }
                    else leftSwing.Reset();
                }
                else { leftSwing.Reset(); leftGate.Reset(); }
                lastLeftRelative = leftRelative;
                hasLastLeft = canStrike && leftValid;
                lastRightLocal = rightSample;
                hasLastRight = canStrike && rightValid;
                // 포인터가 아닌 컨트롤러 그립을 그린다. 표시와 저장이 같은 프레임의 자세를 쓴다.
                // 리센터할 때 rig에는 실제 방에서의 머리 회전 보정값도 들어간다.
                // 전시판의 표시·기록·보정 뒤 매핑은 모두 같은 조종석 정면을 쓴다.
                var pilotFacing = (FoundryVR || Dock) && Seat == SkirmishSeat.Mech ? Quaternion.Euler(0,SeatYaw,0) : rig.rotation;
                if (exo != null && exo.InUse)
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (!leftValid || !Tracked(headTracking)) exo.TrackingLost(PilotSide.Left, now);
                    if (!rightValid || rightLocal.sqrMagnitude < 0.0001f) exo.TrackingLost(PilotSide.Right, now);
                    if (exoCalibrating && mechArms != null)
                    {
                        exo.CheckPose(PilotSide.Left, mechArms.ShoulderToHand(PilotSide.Left, head.position, pilotFacing, leftWorld), now);
                        exo.CheckPose(PilotSide.Right, mechArms.ShoulderToHand(PilotSide.Right, head.position, pilotFacing, rightWorld), now);
                    }
                }
                if (guiding)
                {
                    var leftGripWorld = space.rotation * leftRotation.ReadValue<Quaternion>();
                    Dock.Track(calibrationStep, head.position, pilotFacing,
                        leftValid && Tracked(headTracking), new Pose(leftWorld, leftGripWorld),
                        rightValid, new Pose(rightWorld, rightGripWorld));
                    if (calibrationStep>=2 && rightValid && mechArms)
                    {
                        Dock.SwordWrist=mechArms.PracticeWrist(Quaternion.Inverse(pilotFacing)*rightGripWorld);
                        Dock.SwordTilt=mechArms.PracticeTilt;
                    }
                    Dock.Follow=FoundryVR && Feedback?.AutoSetup==true;
                    if (Dock.Follow && calibrationStep==1 && mechArms!=null)
                        Feedback.Calibrating(
                            mechArms.ShoulderToHand(PilotSide.Left,head.position,pilotFacing,leftWorld),
                            mechArms.ShoulderToHand(PilotSide.Right,head.position,pilotFacing,rightWorld),
                            exoAllowed && HeadTracked && HandsTracked && Dock.Tracked && dt>0 && Time.unscaledDeltaTime<=.055f,
                            leftHeld,rightHeld,dash);
                    if (FoundryVR && Feedback!=null && Feedback.Unloaded && calibrationStep>=2)
                    {
                        Dock.Fit=Feedback.Fit;
                        if (Dock.Fit?.Active==true && !Dock.Training.Done)
                        {
                            bool live=exoAllowed && Dock.Tracked && HeadTracked && dt>0 && Time.unscaledDeltaTime<=.055f;
                            Feedback.CheckFit(live,
                                mechArms.ShoulderToHand(PilotSide.Left,head.position,pilotFacing,leftWorld),
                                mechArms.ShoulderToHand(PilotSide.Right,head.position,pilotFacing,rightWorld),
                                leftHeld,rightHeld,rightPrimary.IsPressed(),dash);
                        }
                    }
                    if (FoundryVR && Feedback?.Unloaded==true && mechArms!=null)
                        Feedback.Record(
                            mechArms.ShoulderToHand(PilotSide.Left,head.position,pilotFacing,leftWorld),
                            mechArms.ShoulderToHand(PilotSide.Right,head.position,pilotFacing,rightWorld),
                            exoAllowed && Dock.Tracked && HeadTracked,leftHeld,rightHeld,
                            calibrationStep==0?"SetupReach":calibrationStep==1?"SetupGuard":
                                Dock.Fit?.Active==true?"Direction":"Practice");
                    Dock.Input(calibrationStep, dt, exoAllowed, guardHeld, leftHeld, rightHeld, rightPrimary.IsPressed());
                    if (FoundryVR)
                    {
                        move = Vector3.zero;
                        dash = guardHeld = false;
                        if (calibrationStep >= 2) leftHeld = rightHeld = false;
                    }
                }
                // 개인 보정(P1): 양손 트리거를 같이 당긴 순간의 자세를 받는다. 끝나기 전에는 트리거를 게임에 넘기지 않는다.
                // 포스피드백 장치도 같은 자세에서 보정한다: 그 팔의 어깨→손 거리를 보내고, 장치가 줄을 감아 팽팽해지는 각도를 잴 때까지 기다린다.
                if (calibrationStep < 2 && Seat == SkirmishSeat.Mech && mechArms != null && !useBot)
                {
                    bool tracked = exoAllowed && rightValid && leftValid && (!guiding || Dock.Tracked);
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (exoCalibrating)
                    {
                        // 착용판(와이파이 보드)도 두 팔이 줄을 다 감을 때까지 이 자세에서 기다린다(12-18 선우).
                        bool atlasBusy = FoundryVR && Feedback != null && Feedback.CalibrationBusy();
                        if ((!atlasBusy && (exo == null || !exo.CalibrationRunning)) || now >= exoCalibrationUntil)
                        {
                            if (exo != null && exo.CalibrationRunning) exo.GiveUpCalibration(now);
                            exoCalibrating = false;
                            NextCalibrationStep();
                        }
                    }
                    else if (buttons.ConfirmPose(tracked, leftHeld, rightHeld, !guiding || Dock.Stable))
                    {
                        bool ok = calibrationStep == 0
                            ? mechArms.CalibrateReach(head.position, pilotFacing, leftWorld, rightWorld, rightGripWorld)
                            : mechArms.CalibrateGuard(head.position, pilotFacing, leftWorld, rightWorld);
                        CalibrationRetry = !ok;
                        if (ok)
                        {
                            float leftArm = mechArms.ShoulderToHand(PilotSide.Left, head.position, pilotFacing, leftWorld);
                            float rightArm = mechArms.ShoulderToHand(PilotSide.Right, head.position, pilotFacing, rightWorld);
                            if (FoundryVR) Feedback?.Calibration(calibrationStep, leftArm, rightArm);
                            if (guiding && FoundryVR && Feedback!=null) Dock.Fit=Feedback.Fit;
                            if (exo != null && exo.Calibrate(calibrationStep + 1, leftArm, rightArm, now))
                            {
                                exoCalibrating = true;
                                exoCalibrationUntil = now + exoCalibrationWait;
                            }
                            else if (FoundryVR && Feedback != null && Feedback.CalibrationBusy())
                            {
                                // 왼쪽이 팽팽해질 때까지 3초쯤, 엔코더 없는 팔은 그 뒤에 2초쯤 더 감는다.
                                // 보드가 끊겨 끝났다는 답이 안 와도 12초 뒤에는 넘어간다.
                                exoCalibrating = true;
                                exoCalibrationUntil = now + 12.0;
                            }
                            else NextCalibrationStep();
                        }
                    }
                    CalibrationRelease = calibrationStep < 2 && buttons.WaitingForRelease && (leftHeld || rightHeld);
                    rightHeld = leftHeld = guardHeld = punched = false;
                }
                if (mechArms != null && Seat == SkirmishSeat.Mech && !useBot)
                {
                    // 몸이 돌아가 있으면 그만큼 돌린 틀에서 손을 본다: 사람이 보스 쪽으로 뻗은 손이 로봇에서도 보스 쪽으로 간다.
                    var facing = pilotFacing * bodyTurn;
                    mechArms.SetHands(head.position, facing, leftWorld, rightWorld,
                        SwordFight && trackSword && rightValid ? rightGripWorld : default);
                    if (charging && leftValid && rightValid && Tracked(headTracking) && !MenuOpen)
                    {
                        pose = mechArms.ReadFinishPose(leftHeld && rightHeld, facing, head.forward);
                        if (FinishStep == FinaleStep.Charge && ChargeLevel > 0f && Time.unscaledTime >= nextPulse)
                        {
                            nextPulse = Time.unscaledTime + Mathf.Lerp(.2f, .07f, ChargeLevel);
                            Rumble(Mathf.Lerp(.07f, .36f, ChargeLevel), .045f);
                        }
                    }
                    // 포스피드백 장치: 보정을 마친 뒤 두 팔의 어깨→손 거리를 보낸다. 장치가 팔을 펴기 시작하면 미리 풀고, 굽히면 늘어진 만큼 빨리 감는다.
                    if (Feedback != null && FoundryVR && calibrationStep >= 2)
                    {
                        if (exoAllowed && leftValid && rightValid && HeadTracked && dt > 0)
                        {
                            Feedback.Pose(mechArms.ShoulderToHand(PilotSide.Left, head.position, pilotFacing, leftWorld),
                                mechArms.ShoulderToHand(PilotSide.Right, head.position, pilotFacing, rightWorld));
                            Feedback.Track(Time.frameCount);
                        }
                        else Feedback.Pause();
                    }
                    if (exo != null && exoAllowed && ExoPlay && calibrationStep >= 2 && exo.InUse)
                    {
                        double now = Time.realtimeSinceStartupAsDouble;
                        exo.StartAuto(now);
                        // 장치의 줄 길이는 보정한 사람 기준이다. 로봇이 보스를 향해 도는 각도는 빼야 한다.
                        if (leftValid) exo.SendArm(PilotSide.Left, mechArms.ShoulderToHand(PilotSide.Left, head.position, pilotFacing, leftWorld), now);
                        if (rightValid) exo.SendArm(PilotSide.Right, mechArms.ShoulderToHand(PilotSide.Right, head.position, pilotFacing, rightWorld), now);
                    }
                }
                else if (mechArms != null) mechArms.ClearHands();
            }
            else
            {
                if (Dock && Dock.Active) Dock.Lost();
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                rig.SetPositionAndRotation(anchor, Quaternion.Euler(0f, SeatYaw + shownTurn, 0f));
                recentered = true;
                if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                {
                    var delta = mouse.delta.ReadValue() * mouseSensitivity;
                    yaw = Mathf.Clamp(yaw + delta.x, -110f, 110f);
                    pitch = Mathf.Clamp(pitch - delta.y, -40f, 75f);
                }
                if (mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
                head.localPosition = Vector3.zero;
                head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                rightDirection = leftDirection = head.forward;
                rightHeld = mouse != null && mouse.leftButton.isPressed;
                leftHeld = mouse != null && mouse.rightButton.isPressed;
                cancel = keyboard != null && keyboard.cKey.isPressed;
                mark = mouse != null && mouse.middleButton.isPressed;
                dash = keyboard != null && keyboard.spaceKey.isPressed;
                hide = keyboard != null && keyboard.leftCtrlKey.isPressed;
                bool right = keyboard != null && keyboard.eKey.isPressed;
                guardHeld = leftHeld || right || (keyboard != null && keyboard.qKey.isPressed);
                guardSide = right ? PilotSide.Right : PilotSide.Left;
                punched = mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked;
                punchedLeft = TwoFists && !guardHeld && !punched && keyboard != null && keyboard.fKey.wasPressedThisFrame;
                punched |= punchedLeft;
                if (charging && keyboard != null)
                {
                    // 모니터 대체 입력도 충전과 발사를 분리한다. 미리 누른 스페이스는 충전이 안 된다.
                    pose = rightHeld && keyboard.fKey.isPressed
                        ? (dash ? FinishPose.Extended : FinishPose.Ready) : FinishPose.Tracking;
                    dash = false;
                }
                punchPower = 1f;
                hasLastLeft = false;
                leftGate.Reset(); leftSwing.Reset(); ResetRightSwing();
                buttons.RequireRelease();
                move = keyboard == null ? Vector3.zero : Quaternion.Euler(0f, SeatYaw + shownTurn + yaw, 0f) * new Vector3(
                    (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0), 0f,
                    (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                Hide(rightHandMarker); Hide(leftHandMarker);
                if (mechArms != null) mechArms.ClearHands();
            }
            CalibrationStep = calibrationStep;
            CalibrationDeviceWait = CalibrationStep < 2 && exoCalibrating;
            // 조절 메뉴가 열려 있으면 스틱과 버튼은 메뉴 것이다.
            bool menuOpen = MenuOpen;
            if (menuOpen)
            {
                move = Vector3.zero;
                rightHeld = leftHeld = guardHeld = cancel = punched = false;
            }
            if (mechArms != null)
            {
                mechArms.SetMenuOpen(menuOpen);
                mechArms.SetLocalPilot(Seat == SkirmishSeat.Mech && !useBot);
                mechArms.SetPilotView(Seat == SkirmishSeat.Mech);
                // 차폐판을 버튼으로 펴는 방식에서는 다 펴진 동안에만 막을 수 있다.
                // Foundry deploys on grip, then checks ShieldReady at the actual hit.
                guardHeld &= FoundryVR || TwoFists || FinishStep != FinaleStep.None || ShieldBroken || mechArms.ShieldReady;
            }

            PlaceCockpit(anchor, Seat == SkirmishSeat.Mech && !menuOpen);

            if (punched && Time.unscaledTime >= nextPunchAt)
            {
                punchSeq++;
                lastPunchLeft = punchedLeft;
                nextPunchAt = Time.unscaledTime + (FoundryVR && SwordFight && glanceOnly ? .16f : FoundryFists ?
                    Mathf.Min(punchInterval, FoundryDuel.PunchInterval) : punchInterval);
            }
            Mech = new MechInput
            {
                // 방패는 보고 있는 쪽을 덮는다(왼손 컨트롤러가 가리키는 방향이 아니다).
                move = move, guard = guardHeld, guardDirection = GuardFacing(head.forward, head.up), fire = rightHeld, aim = rightDirection,
                finishPose = menuOpen ? FinishPose.Lost : pose,
                guardSide = guardSide, punchSeq = punchSeq, leftPunch = lastPunchLeft, punchDamage = punchDamage, punchPower = punchPower,
                shieldFolded = mechArms != null && mechArms.FoldedByPilot,
                swinging = rightSwing.Swinging || leftSwing.Swinging,
                dash = dash,
            };
            Gunner = new GunnerInput { aim = rightDirection, fire = rightHeld, pointer = leftDirection, lockHeld = leftHeld, cancel = cancel, hide = hide, mark = mark };

            bool lines = VrActive && (Seat == SkirmishSeat.Gunner || mechLines);
            Line(aimLine, rightHandMarker, rightDirection, lines);
            Line(pointerLine, leftHandMarker, leftDirection, lines);
        }

        /// <summary>
        /// 이번 프레임의 로봇 위치(틱 사이를 이은 값)로 P1의 눈을 다시 놓는다. 규칙을 돌린 뒤, 화면을 그리기 전에 부른다.
        /// 걸음·충격 반응은 여기서만 더한다(위치만, 회전 없음). 헤드셋에서는 눈이 아니라 조종석 틀에만 더한다.
        /// </summary>
        public void FollowMech(Vector3 mechPosition, float dt, bool sliding = false, float filmMatch = 0f)
        {
            if (rig == null || Seat != SkirmishSeat.Mech) { feel.Reset(); return; }
            bool headset = VrActive || XRSettings.isDeviceActive;
            feel.Tick(mechPosition, dt, cameraFeel, sliding, headset);
            var eye = mechPosition + MechEyeWorld;
            var anchor = eye + feel.Offset;
            // 헤드셋: 시야는 게임이 움직이지 않는다(멀미, 선우 2026-11-27). 걸음·충격에는 조종석 틀만 움직인다.
            // 모니터: 고개가 없으니 눈과 조종석이 같이 움직인다.
            rig.position = headset ? eye + rigOffset : anchor;
            // 촬영 때와 같은 높이에서 시작해 실제 착용자의 눈높이로 되돌린다. 머리 추적은 그대로 둔다.
            PlaceCockpit(anchor + Vector3.up * ((eyeHeight - FilmEyeHeight) * filmMatch), !MenuOpen);
            // 발을 디딜 때마다 두 손에 묵직한 진동(짧은 떨림이 아니라 0.12초).
            if (feel.Stepped) Rumble(stepHaptic * feel.LastStepStrength, 0.12f);
        }

        /// <summary>파괴 키트의 직접 접촉만 받는다. 전투와 같은 장치 한도와 자동 조작 기록 규칙을 쓴다.</summary>
        public void ReactToBuilding(SkirmishMechArms robot, PilotSide arm, SkirmishState state)
        {
            if (exo == null || robot == null || robot != mechArms || Seat != SkirmishSeat.Mech || MenuOpen ||
                exo.CalibrationRunning || (!useBot && VrActive && calibrationStep < 2)) return;
            double now = Time.realtimeSinceStartupAsDouble;
            string command = buildingFeedback.OnBreak(arm, state, exoCues, now);
            if (command != null) exo.Send(arm, command, "BuildingBroken", now, !useBot);
        }

        /// <summary>이번에 일어난 일 가운데 P1 몸에 닿은 것을 카메라와 진동으로 옮긴다.</summary>
        public void React(System.Collections.Generic.IReadOnlyList<SkirmishEvent> events)
        {
            if (Seat != SkirmishSeat.Mech || events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                // 포스피드백 장치: 사건마다 두 팔에 보낼 것을 정한다. 자동 조작이 대신 싸우는 동안에는 사람 팔을 당기지 않고 기록만 한다.
                if (exo != null)
                    for (int arm = 0; arm < 2; arm++)
                    {
                        var side = (PilotSide)arm;
                        string command = SkirmishExoRules.CommandFor(e.Kind, side, exoCues, e.LeftPunch, ExhibitionControls);
                        if (command == null) continue;
                        double now = Time.realtimeSinceStartupAsDouble;
                        buildingFeedback.PrioritizeCombat(side, command, now);
                        exo.Send(side, command, e.Kind.ToString(), now, ExoPlay && !useBot && !MenuOpen);
                    }
                bool hit = e.Kind == SkirmishEventKind.MechHit;
                bool blocked = e.Kind == SkirmishEventKind.GruntBlocked || e.Kind == SkirmishEventKind.GruntPerfectBlock || e.Kind == SkirmishEventKind.ShellBlocked
                               || e.Kind == SkirmishEventKind.FinaleCaught || e.Kind == SkirmishEventKind.FinaleBlow;
                // 확 빠졌다가 멈춰 설 때: 쿵 하고 내려앉는다.
                if (e.Kind == SkirmishEventKind.MechLanded) { feel.Impact(Vector3.down + Vector3.forward * 0.01f, 0f); Rumble(hitHaptic * 0.8f, 0.14f); continue; }
                if (!useBot && e.Kind == SkirmishEventKind.DualChargeReady) Rumble(.45f, .12f);
                if (!useBot && e.Kind == SkirmishEventKind.FinaleBlow && ExhibitionControls) Rumble(.85f, .17f);
                if (e.Kind == SkirmishEventKind.MechDashed) { Rumble(blockHaptic, 0.2f); continue; }
                if (e.Kind == SkirmishEventKind.PunchHit)
                {
                    // 실제로 맞힌 팔의 방향으로 반동이 온다.
                    feel.Impact(e.From - e.To + Vector3.Cross(Vector3.up, e.To - e.From) * (e.LeftPunch ? -0.25f : 0.25f), cameraFeel.blockPush * 0.6f);
                    continue;
                }
                if (!hit && !blocked) continue;
                float shove = hit ? cameraFeel.hitPush : cameraFeel.blockPush;
                if (e.Kind == SkirmishEventKind.GruntPerfectBlock) shove *= 0.35f;
                else if (e.Kind == SkirmishEventKind.GruntBlocked && MechSlide.Metres((GruntAttack)e.Id, true) > 0f) shove *= 1.6f;
                feel.Impact(e.To - e.From, shove);
                Rumble(hit ? hitHaptic : blockHaptic, hit ? 0.15f : 0.08f);
            }
        }

        void Rumble(float amplitude, float seconds)
        {
            if (!VrActive || amplitude <= 0f) return;
            InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).SendHapticImpulse(0, amplitude, seconds);
            InputDevices.GetDeviceAtXRNode(XRNode.RightHand).SendHapticImpulse(0, amplitude, seconds);
        }

        static void Place(Transform marker, Vector3 position, Vector3 direction)
        {
            if (marker == null) return;
            if (!marker.gameObject.activeSelf) marker.gameObject.SetActive(true);
            marker.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        }

        static void Hide(Transform marker)
        {
            if (marker != null && marker.gameObject.activeSelf) marker.gameObject.SetActive(false);
        }

        void Line(LineRenderer line, Transform from, Vector3 direction, bool on)
        {
            if (line == null) return;
            line.enabled = on && from != null;
            if (!line.enabled) return;
            line.SetPosition(0, from.position);
            line.SetPosition(1, from.position + direction * lineLength);
        }
    }
}
