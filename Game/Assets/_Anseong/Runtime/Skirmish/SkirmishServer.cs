using System.Collections.Generic;
using System.Linq;
using Anseong.Core;
using Anseong.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Anseong.Skirmish
{
    /// <summary>
    /// Z2 교전을 두 PC에 맞춰 돌린다. 규칙(<see cref="SkirmishSession"/>)은 서버(호스트)에서만 돌고, 상태는 1초에 30번 모든 PC에 보낸다.
    /// 호스트 = 메카(P1), 접속한 PC = 공중포대(P2). 사수 입력은 접속한 PC가 서버에 보낸다(비신뢰, 늦게 온 것은 덮어씀).
    /// 1인 장면은 예전 접속 인자가 있어도 로컬에서만 연다. 세션을 여는 것과 타이틀에서 게임을 시작하는 것은 별개다.
    /// 1인 전시 흐름은 대기 → 컨트롤러 버튼(PC는 Enter) → 팔 보정 → VR 조작 연습 → 영상 → 전투 → 결과 → 대기 순이다.
    /// 운영자 키(모니터 앞 키보드): Enter 시작(결과 화면에서는 대기 화면으로), N 지금 장면 넘기기, R 처음(대기 화면)으로, P 잠시 멈춤,
    /// C 착용자 정면 다시 맞추기, V 팔 보정 건너뛰기, F1 모니터의 안내 줄 켜고 끄기.
    /// 확인용: B 빈 자리 자동 켜고 끄기, G 혼자일 때 자리 바꾸기, K 차폐판 부수기.
    /// 메뉴 'Anseong → Sandbox → Build Z2 Skirmish'가 NetworkObject와 함께 씬에 놓는다.
    /// </summary>
    public class SkirmishServer : NetworkBehaviour, ITunable
    {
        [SerializeField] SkirmishSettings settings = new SkirmishSettings();
        [SerializeField] SkirmishView view;
        [SerializeField] SkirmishLocalInput local;
        [SerializeField] SkirmishHud hud;
        [SerializeField, Tooltip("소리. 없으면 소리 없이 돈다.")] SkirmishSound sound;
        [SerializeField, Tooltip("사수가 없으면 자동 조작이 공중포대를 맡는다.")] bool botFillsEmptySeat = true;
        [SerializeField, Range(10, 60), Tooltip("상태·입력을 보내는 횟수(초당).")] int sendRate = 30;
        [SerializeField, Min(0f), Tooltip("싸움이 끝난 뒤 이 시간(초)이 지나면 처음(운영자가 시작하기를 기다리는 화면)으로 돌아간다. 정적 3초 + 결과 화면. 운영자가 Enter를 누르면 바로 돌아간다. 0 = 돌아가지 않는다.")] float resultSeconds = 30f;
        [SerializeField, Tooltip("헤드셋을 벗으면(헤드셋이 착용 여부를 알려 줄 때만) 싸움을 멈추고, 다시 쓰면 잇는다.")] bool pauseWhenHeadsetOff = true;
        [SerializeField, Min(0.5f), Tooltip("헤드셋을 벗은 지 이만큼 지나면 멈춘다(초). 잠깐 고쳐 쓰는 것은 넘어간다.")] float headsetOffSeconds = 2f;
        [SerializeField, Min(0f), Tooltip("판이 끝나고 대기 화면으로 돌아온 뒤 '헤드셋을 벗어 주세요'를 띄워 두는 시간(초). 헤드셋을 벗은 것이 보이면 바로 지운다.")] float afterGameNoticeSeconds = 25f;
        float endedFor;
        bool waitForOperator;
        // 운영: 멈춤(운영자의 P, 헤드셋을 벗음), 판이 끝난 뒤의 안내, 모니터의 안내 줄.
        bool pausedByKey, pausedByHeadset, headsetIgnored, showOperatorLine;
        float headsetOffFor, afterGameFor = -1f;
        Font operatorFont;
        GUIStyle operatorStyle;

        /// <summary>싸움이 멈춰 있다(운영자가 멈췄거나 체험자가 헤드셋을 벗었다).</summary>
        public bool Paused => pausedByKey || pausedByHeadset;

        /// <summary>
        /// 전시용 판은 켜자마자, R로 되돌린 뒤, 결과 뒤 모두 새 시작 입력을 기다린다.
        /// 자동 확인은 기다리지 않는다.
        /// </summary>
        bool NeedsStartPress => waitForOperator || settings.intro && settings.singlePlayer && !AutoRunning;
        float swordNoticeUntil;
        [SerializeField, Range(0.2f, 3f), Tooltip("이 시간(초) 동안 사수 입력이 안 오면 끊긴 것으로 보고 포를 멈춘다.")] float gunnerStaleSeconds = 0.75f;

        const float Step = 0.02f;

        SkirmishSession session;                                    // 서버만
        readonly SkirmishState shown = new SkirmishState();         // 클라이언트: 마지막으로 받은 상태
        readonly List<SkirmishEvent> pending = new List<SkirmishEvent>(32);
        // 자동 확인의 결과에 적는다(이 PC가 규칙을 돌릴 때만 센다).
        int countShaken, countStrongHits;
        SessionBootstrap bootstrap;
        GunnerInput remoteGunner;
        float remoteGunnerAt = -100f, accumulator, nextSend;
        bool gunnerConnected, forcedStart, soloAsGunner, watching;
        bool autoIntro;     // 자동 확인이 보스전 앞 장면도 그대로 돈다(-autoIntro)
        SceneStage stageBefore = SceneStage.None;
        Vector3 mechAim = Vector3.forward, gunnerAim = Vector3.forward;
        Vector3 mechBefore;     // 직전 틱의 메카 위치(틱 사이를 잇는 데 쓴다)

        /// <summary>클라이언트가 받은 상태 수 / 서버가 받은 사수 입력 수(연결 확인용).</summary>
        public int StatesReceived { get; private set; }
        public int GunnerInputsReceived { get; private set; }
        public SkirmishState CurrentState => IsSpawned && IsServer ? session.State : shown;
        internal bool TitlePresented => title && title.Presented;

        // 전투 중에는 이 컴포넌트의 Update가 꺼져 있다. 믹서는 FoundryStage가 매 프레임 갱신한다.
        internal void PlayFoundry(FoundrySoundFrame frame, float dt)
        {
            if (!sound) return;
            sound.Show(frame.State, settings, frame.Events, SkirmishSeat.Mech, dt, foundry: true);
            if (frame.Ignition) sound.FoundryBoost(frame.State.gruntPosition+Vector3.up*24f);
        }

        // Only the dedicated VR scene calls this, after the original intro has closed.
        internal void FoundryControl(bool enter)
        {
            if (enter)
            {
                if (title) title.Hide();
                if (intro) intro.Close();
                if (hud)
                {
                    hud.HideForMenu = true;
                    hud.Show(session.State, settings, null, SkirmishSeat.Mech, local.VrActive, "");
                }
                enabled = false;
                return;
            }
            if (sound) sound.StopCombat();
            ResetSession();
            afterGameFor = -1f;
            accumulator = endedFor = 0f;
            enabled = true;
        }

        /// <summary>씬을 만드는 에디터 메뉴가 장면별 수치를 넣는다.</summary>
        public void Configure(SkirmishSettings value) => settings = value;

        public void AddTuning(TuningList list) => settings.AddTuning(list);

        public void Bind(SkirmishView skirmishView, SkirmishLocalInput input, SkirmishHud skirmishHud)
        {
            view = skirmishView; local = input; hud = skirmishHud;
        }

        public void BindSound(SkirmishSound value) => sound = value;
        [SerializeField, Tooltip("불꽃, 연기, 먼지. 없으면 효과 없이 돈다.")] SkirmishEffects effects;
        public void BindEffects(SkirmishEffects value) => effects = value;
        IntroScreen intro;      // 등장 영상 화면(영상 파일이 있을 때만)
        IntroReview review;

        TitleHangar title;
        float videoWait;

        void Awake()
        {
            // 두 번째 창이 뒤에 있어도 멈추지 않게(한 PC에서 두 개를 띄워 확인할 때).
            Application.runInBackground = true;
            NetSkirmishState.From(new SkirmishSession(settings).State, Vector3.forward, Vector3.forward).CopyTo(shown);
            if (settings.singlePlayer)
            {
                var network = FindAnyObjectByType<SessionBootstrap>();
                if (network) network.SoloOnly = true;
            }
            // 등장 영상: 파일이 있으면 미리 열어 둔다(길이를 알면 등장 장면이 영상으로 바뀐다).
            if (settings.Exhibition && IntroReview.Requested)
            {
                intro = IntroScreen.BuildForPreview(settings);
                if (intro && local) intro.BindCockpit(local.CockpitRoot);
                review = gameObject.AddComponent<IntroReview>();
                review.Bind(intro);
                return;
            }
            if (settings.Exhibition)
            {
                title = TitleHangar.Create(transform);
                if (local) local.Dock = PilotDock.Create(transform);
            }
            intro = IntroScreen.Begin(settings);
            if (intro && local) intro.BindCockpit(local.CockpitRoot);
        }

        /// <summary>
        /// 실행 인자 -bossOnly Shot,ChargedShot: 보스가 그 공격만 쓴다(패턴 하나만 따로 볼 때). 포는 처음부터 쓰고 쉬지 않는다.
        /// 실행 인자 -bossLine Shot,Shot,Slide,Slam [-bossLineRange 36]: 고르지 않고 그 줄만 되풀이한다(줄 하나를 따로 볼 때).
        /// </summary>
        void ApplyBossOnly()
        {
            if (settings.grunts == null) return;
            var args = System.Environment.GetCommandLineArgs();
            List<GruntAttack> Parse(string words)
            {
                var found = new List<GruntAttack>();
                if (!string.IsNullOrEmpty(words))
                    foreach (var word in words.Split(',')) if (System.Enum.TryParse(word.Trim(), true, out GruntAttack attack)) found.Add(attack);
                return found;
            }
            var line = Parse(SessionRules.ArgValue(args, "-bossLine"));
            if (line.Count > 0)
            {
                float.TryParse(SessionRules.ArgValue(args, "-bossLineRange"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float range);
                foreach (var wave in settings.grunts) { wave.spec.onlyLine = line.ToArray(); wave.spec.onlyLineRange = range; }
            }
            // -bossDoc 9: 기획 문서 7절의 그 번호의 줄만 되풀이한다(11 쏘고 들어오기, 12 베고 빠지며 쏘기, 13 포로 몰아넣고 돌진).
            if (int.TryParse(SessionRules.ArgValue(args, "-bossDoc"), out int doc) && doc > 0)
                foreach (var wave in settings.grunts) wave.spec.onlyDoc = (BossLine)doc;
            var list = Parse(SessionRules.ArgValue(args, "-bossOnly"));
            if (list.Count == 0) return;
            foreach (var wave in settings.grunts)
            {
                wave.spec.attacks = list.ToArray();
                // 줄(기획 문서 7절)을 쓰지 않고 이 공격들에서만 고른다.
                wave.spec.lines = null;
                wave.spec.shotAfterPatterns = 0; wave.spec.shotRest = 0;
                if (wave.acts != null) foreach (var act in wave.acts) act.attacks = list.ToArray();
            }
        }

        public override void OnNetworkSpawn()
        {
            bootstrap = FindAnyObjectByType<SessionBootstrap>();
            pending.Clear();
            StatesReceived = GunnerInputsReceived = 0;
            if (IsServer)
            {
                if (settings.Exhibition) StartCoroutine(local.StartExhibitionXR());
                ApplyBossOnly();
                session = new SkirmishSession(settings);
                mechBefore = session.State.mech;
                gunnerConnected = forcedStart = soloAsGunner = false;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                ArenaWreck.BuildingBroken += OnBuildingBroken;
                watching = true;
            }
            local.SetSeat(IsServer ? SkirmishSeat.Mech : SkirmishSeat.Gunner);
        }

        public override void OnNetworkDespawn()
        {
            ArenaWreck.BuildingBroken -= OnBuildingBroken;
            if (watching && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            if (title) title.Hide();
            if (local && local.Dock) local.Dock.Hide();
            watching = false;
            session = null;
        }

        void OnBuildingBroken(SkirmishMechArms robot, Anseong.Pilot.PilotSide arm)
        {
            if (isActiveAndEnabled && !Paused && session != null && local != null)
                local.ReactToBuilding(robot, arm, session.State);
        }

        void OnClientConnected(ulong clientId)
        {
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId) return;
            gunnerConnected = true;
            Debug.Log($"[Skirmish] 공중포대 사수 접속(클라이언트 {clientId})", this);
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId) return;
            gunnerConnected = false;
            Debug.LogWarning($"[Skirmish] 공중포대 사수 나감(클라이언트 {clientId})", this);
        }

        bool Solo => settings.singlePlayer || bootstrap == null || bootstrap.Mode == SessionMode.SoloBothArms;

        void Update()
        {
            if (view == null || local == null) return;
            local.GunnerYaw = settings.gunnerYaw;
            local.MechYaw = settings.mechYaw;
            local.MechTurn = CurrentState.mechTurn;
            if (review)
            {
                if (IsSpawned && IsServer) review.Show(session, local, view, hud);
                return;
            }
            if (!IsSpawned)
            {
                // 운영자가 시작 화면에서 고르기 전: 처음 상태만 보여 준다.
                local.Read(shown.mech, SkirmishSession.GunnerAt(shown, settings));
                view.Show(shown, settings, null, mechAim, Vector3.zero, Time.time);
                if (hud != null) hud.Show(shown, settings, null, local.Seat, local.VrActive, "운영자가 시작하기를 기다리는 중");
                AutoCheck();
                return;
            }
            if (IsServer) ServerUpdate(); else ClientUpdate();
            AutoCheck();
        }

        // ── 서버(호스트 = 메카) ──

        void ServerUpdate()
        {
            var st = session.State;
            var keyboard = local.FoundryVR ? null : Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.rKey.wasPressedThisFrame) { ResetSession(); afterGameFor = -1f; }
                bool enter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
                bool finished = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed;
                // 결과 화면에서의 Enter는 대기 화면으로 돌아가는 것이다(다음 사람이 앉으면 한 번 더 눌러 시작한다).
                if (keyboard.tKey.wasPressedThisFrame && finished && settings.Exhibition)
                {
                    session.RetryFight();
                    pending.Clear();
                    mechBefore = session.State.mech;
                    endedFor = 0f;
                    accumulator = 0f;
                    afterGameFor = -1f;
                }
                else if (enter && finished) BackToTitle();
                // 앱을 연 Enter가 같은 프레임에 전시판까지 시작하지 않게 한다.
                else if (enter && st.phase == SkirmishPhase.Waiting &&
                         (!settings.Exhibition || (afterGameFor < 0f && local.MonitorStartAllowed && (!title || title.Presented))))
                    forcedStart = true;
                if (keyboard.pKey.wasPressedThisFrame) TogglePause(st);
                if (keyboard.f1Key.wasPressedThisFrame) showOperatorLine = !showOperatorLine;
                if (keyboard.bKey.wasPressedThisFrame) botFillsEmptySeat = !botFillsEmptySeat;
                if (keyboard.cKey.wasPressedThisFrame && local.VrActive) { local.Recenter(); if (hud != null) hud.Replace(); }
                if (keyboard.gKey.wasPressedThisFrame && Solo && !settings.singlePlayer) soloAsGunner = !soloAsGunner;
                if (keyboard.kKey.wasPressedThisFrame) session.BreakShield();
                // 운영자가 지금 장면을 넘긴다(준비, 등장 영상, 각 막).
                if (keyboard.nKey.wasPressedThisFrame)
                {
                    if (settings.Exhibition && st.stage == SceneStage.Setup) local.SkipCalibration();
                    session.SkipStage();
                }
                // 운영자가 P1의 팔 보정을 건너뛴다.
                if (keyboard.vKey.wasPressedThisFrame) local.SkipCalibration();
            }
            st = session.State;
            var seat = Solo && soloAsGunner ? SkirmishSeat.Gunner : SkirmishSeat.Mech;
            local.SetSeat(seat);
            // 새 판의 준비 장면에 들어서면 P1의 팔 보정부터 받는다(앞사람의 보정은 지운다).
            if (!settings.Exhibition && st.stage == SceneStage.Setup && stageBefore != SceneStage.Setup) local.BeginCalibration();
            stageBefore = st.stage;
            local.ShieldBroken = st.shieldBroken;
            local.ExhibitionControls = settings.Exhibition;
            local.ExoPlay = !Paused && st.phase == SkirmishPhase.Fighting &&
                (st.stage == SceneStage.Fight || st.stage == SceneStage.None);
            local.FinishStep = settings.Exhibition ? st.finale : FinaleStep.None;
            local.ChargeLevel = st.finaleProgress;
            local.TwoFists = settings.Exhibition && st.swordBroken && st.phase == SkirmishPhase.Fighting && st.finale == FinaleStep.None;
            local.SwordFight = settings.Exhibition && !st.swordBroken && settings.swordDamage > 0f
                && st.phase == SkirmishPhase.Fighting && st.stage == SceneStage.Fight && st.finale == FinaleStep.None;
            if (local.SwordFight && !local.MenuOpen && !local.UseBot &&
                (local.CompareSwordPressed || keyboard != null && keyboard.f2Key.wasPressedThisFrame))
            {
                local.ToggleSwordControl();
                swordNoticeUntil = Time.unscaledTime + 1.5f;
            }
            // 주먹이나 검이 실제로 닿았는지 보려면 입력 쪽이 보스의 몸통을 알아야 한다. 검이 있으면 검 길이만큼 더 닿는다.
            local.SetStrikeTarget(st.gruntIndex >= 0 && st.gruntHp > 0f, st.gruntPosition, st.gruntPosition + Vector3.up * settings.gruntHeight,
                settings.gruntRadius, settings.swordDamage > 0f && !st.swordBroken ? settings.swordReach : settings.fistReach,
                requireContact: settings.singlePlayer && st.finale == FinaleStep.None && SkirmishSettings.IsBoss(settings, st.gruntIndex));
            local.Read(st.mech, SkirmishSession.GunnerAt(st, settings));

            // 결과에서 넘어오는 프레임이나 헤드셋을 벗는 중에 쥔 버튼으로 다음 판을 시작하지 않는다.
            if (settings.Exhibition && local.StartPressed(title, st.phase == SkirmishPhase.Waiting && afterGameFor < 0f))
            {
                Debug.Log("[Title] 게임 시작 버튼을 조준하고 컨트롤러 버튼으로 시작했습니다.");
                if (hud != null) hud.Replace();
                forcedStart = true;
            }
            bool over = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed;
            endedFor = over ? endedFor + Time.unscaledDeltaTime : 0f;
            if (over && resultSeconds > 0f && endedFor >= resultSeconds && !AutoRunning) BackToTitle();
            st = session.State;
            if (st.phase == SkirmishPhase.Waiting && (NeedsStartPress ? forcedStart : Solo || gunnerConnected || forcedStart))
            {
                waitForOperator = false;
                forcedStart = false;
                afterGameFor = -1f;
                headsetIgnored = false;
                if (settings.Exhibition)
                {
                    if (title) title.Hide();
                    if (intro) intro.PrepareMovie();
                    local.BeginCalibration();
                    if (local.Dock && SkirmishLocalInput.CalibrationStep < 2) local.Dock.Begin(local.FoundryVR);
                    videoWait = 0f;
                }
                session.SetReady(true, true);
            }
            UpdatePause(session.State);
            // 첫 틱에서 Setup에 들어간 뒤, 새 착용자의 입력을 실제로 읽은 프레임부터 진행한다.
            if (settings.Exhibition && st.stage == SceneStage.Setup && !Paused &&
                (AutoRunning || (SkirmishLocalInput.CalibrationStep >= 2 &&
                    (!local.Dock || !local.Dock.Active || local.Dock.Training.Done))))
            {
                videoWait += Time.unscaledDeltaTime;
                if (!intro || !intro.Preparing || videoWait >= 8f) session.CompleteCalibration();
            }
            // 자동 확인은 보스전부터 잰다(-autoIntro를 주면 준비 장면부터 그대로 돈다).
            if (AutoRunning && !autoIntro) while (session.State.phase == SkirmishPhase.Fighting && session.State.stage != SceneStage.None && session.State.stage != SceneStage.Fight) session.SkipStage();

            bool localIsMech = seat == SkirmishSeat.Mech;
            var mechInput = localIsMech && !local.UseBot ? local.Mech : SkirmishBots.Mech(st, settings);
            GunnerInput gunnerInput;
            if (!localIsMech) gunnerInput = local.UseBot ? SkirmishBots.Gunner(st, settings) : local.Gunner;
            else if (gunnerConnected) gunnerInput = Time.unscaledTime - remoteGunnerAt < gunnerStaleSeconds ? remoteGunner : default;
            else gunnerInput = botFillsEmptySeat && !settings.singlePlayer ? SkirmishBots.Gunner(st, settings) : default;
            if (SkirmishMath.Direction(ref mechInput.aim)) mechAim = mechInput.aim;
            if (SkirmishMath.Direction(ref gunnerInput.aim)) gunnerAim = gunnerInput.aim;
            // 포가 없는 장면에서는 오른팔을 맞붙은 돌격형 쪽으로 보여 준다.
            if (!settings.mechGun && st.GruntAlive) mechAim = (SkirmishSession.GruntCenter(st, settings) - SkirmishSession.Gun(st, settings)).normalized;
            // 가드를 열어 줄 사람도 자동 조작도 없으면 가드가 스스로 더 빨리 풀린다.
            session.Solo = Solo || (localIsMech && !gunnerConnected && !botFillsEmptySeat);

            session.Headset = local.VrActive || UnityEngine.XR.XRSettings.isDeviceActive;
            session.SetMech(mechInput);
            session.SetGunner(gunnerInput);
            // 보스의 대검과 발이 로봇의 무엇에 닿았는지는 화면의 판정 상자가 잰다. 근접 공격의 맞음과 막힘을 이것으로 정한다.
            var bossMotion = view.BossMotion;
            session.ContactRules = settings.contactRules && bossMotion != null && bossMotion.HitsReady;
            if (bossMotion != null) { var touch = bossMotion.TakeTouch(); if (session.ContactRules) session.SetBossTouch(touch); }
            // 승인 대기 중에도 추적과 양안 렌더링은 진행한다. 도입부 시계에 대기 시간을 누적하지 않는다.
            bool waitForLaunch=false;
            if (local.FoundryVR && !AutoRunning && st.stage==SceneStage.Entrance && CinemaStage.Live)
            {
                var desk=CinemaStage.Live.Dispatch;
                float seconds=st.stageTimer+accumulator-SkirmishSettings.IntroLead;
                if (seconds>=DispatchSequence.Start && seconds<DispatchSequence.End)
                    local.ReadDispatch(desk,intro ? intro.DispatchClock(seconds) : seconds,
                        Paused ? 0f : Time.deltaTime,st.mech+local.MechEyeWorld);
                waitForLaunch=desk.Waiting;
            }
            if (!waitForLaunch) accumulator = Mathf.Min(accumulator + Time.deltaTime, 0.25f);
            while (accumulator >= Step)
            {
                accumulator -= Step;
                mechBefore = session.State.mech;
                session.Tick(Step);
                foreach (var e in session.Events)
                {
                    pending.Add(e);
                    if (e.Kind == SkirmishEventKind.GruntShaken) countShaken++;
                    else if (e.Kind == SkirmishEventKind.MissileHit && e.Id == SkirmishSession.GruntTarget) countStrongHits++;
                    if (e.Kind == SkirmishEventKind.CannonShot || e.Kind == SkirmishEventKind.MechGunShot)
                        ShotRpc((byte)e.Kind, e.Id, e.From, e.To);
                    else EventRpc((byte)e.Kind, e.Id, e.From, e.To, e.LeftPunch);
                }
            }

            // 규칙은 1초에 50번, 화면은 72~90번이라 틱 위치를 그대로 쓰면 달릴 때 화면이 떨린다. 두 틱 사이를 이어서 보여 준다.
            var smooth = Vector3.Lerp(mechBefore, session.State.mech, accumulator / Step);
            view.MechPosition = smooth;
            local.React(pending);
            if (local.Exo != null && local.Exo.InUse && (Paused || session.State.phase != SkirmishPhase.Fighting))
                local.Exo.StopAll(Time.realtimeSinceStartupAsDouble);
            float filmMatch = intro && session.State.stage == SceneStage.Entrance && settings.IntroHandoff > 0f
                ? IntroScreen.MatchWeight(session.State.stageTimer + accumulator - settings.IntroHandoff) : 0f;
            local.FollowMech(smooth, Time.deltaTime, session.State.sliding, filmMatch);
            Present(session.State, seat, WaitingText());
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + 1f / Mathf.Max(1, sendRate);
            StateRpc(NetSkirmishState.From(session.State, mechAim, gunnerAim));
        }

        string WaitingText()
        {
            var st = session.State;
            if (Paused && st.phase != SkirmishPhase.Waiting) return pausedByHeadset ? "잠시 멈춤  ·  헤드셋을 쓰면 이어집니다" : "잠시 멈춤";
            if (local.SwordFight && Time.unscaledTime < swordNoticeUntil) return local.SwordModeLabel;
            if (st.phase == SkirmishPhase.Waiting && afterGameFor >= 0f) return "체험이 끝났습니다  ·  헤드셋을 벗어 주세요";
            if (st.phase != SkirmishPhase.Waiting) return "";
            return Solo ? "" : gunnerConnected ? "" : "공중포대 사수 접속을 기다리는 중 (Enter: 사수 없이 시작)";
        }

        /// <summary>결과를 다 보여 줬거나 운영자가 넘겼을 때: 대기 화면으로 돌아가 다음 사람을 기다린다.</summary>
        void BackToTitle()
        {
            ResetSession();
            waitForOperator = true;
            afterGameFor = 0f;
        }

        void TogglePause(SkirmishState st)
        {
            if (pausedByHeadset)
            {
                // 헤드셋이 벗은 것으로 잘못 읽힐 때: 운영자가 풀면 이 판에서는 헤드셋 착용 여부를 더 보지 않는다.
                pausedByHeadset = false;
                headsetIgnored = true;
                return;
            }
            bool playing = st.phase == SkirmishPhase.Fighting || st.phase == SkirmishPhase.Rebooting;
            pausedByKey = !pausedByKey && playing;
        }

        /// <summary>헤드셋이 착용 여부를 알려 주면 그 값. 알려 주지 않으면(헤드셋 없음, 지원하지 않는 기기) known이 false다.</summary>
        static bool HeadsetWorn(out bool known)
        {
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            bool worn = true;
            known = device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence, out worn);
            return !known || worn;
        }

        /// <summary>
        /// 멈춤: 싸우는 중에만 선다. 규칙과 동작, 소리가 모두 서고(Time.timeScale 0), 풀면 그 자리에서 이어진다.
        /// 대기 화면과 결과 화면에서는 멈출 것이 없다. 헤드셋을 벗은 것이 보이면 대기 화면의 '벗어 주세요'도 지운다.
        /// </summary>
        void UpdatePause(SkirmishState st)
        {
            bool playing = st.phase == SkirmishPhase.Fighting || st.phase == SkirmishPhase.Rebooting;
            bool worn = HeadsetWorn(out bool known);
            headsetOffFor = known && !worn ? headsetOffFor + Time.unscaledDeltaTime : 0f;
            bool off = headsetOffFor >= headsetOffSeconds;
            if (!playing) pausedByKey = pausedByHeadset = false;
            else if (pauseWhenHeadsetOff && !headsetIgnored && local.VrActive && !AutoRunning) pausedByHeadset = off;
            else pausedByHeadset = false;
            if (afterGameFor >= 0f)
            {
                afterGameFor += Time.unscaledDeltaTime;
                if (off || afterGameFor >= afterGameNoticeSeconds) afterGameFor = -1f;
            }
            float scale = Paused ? 0f : 1f;
            if (Time.timeScale != scale) Time.timeScale = scale;
            if (AudioListener.pause != Paused) AudioListener.pause = Paused;
        }

        void OnDisable()
        {
            if (title) title.Hide();
            if (local && local.Dock) local.Dock.Hide();
            // 멈춘 채로 장면이 닫혀도 다음 장면까지 멈춰 있지 않게.
            if (Time.timeScale == 0f) Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        /// <summary>
        /// 모니터에만 보이는 운영자 안내 줄(헤드셋 안에는 그려지지 않는다). 지금 장면과 쓸 수 있는 키를 보여 준다. F1로 켜고 끈다.
        /// </summary>
        void OnGUI()
        {
            if (review || !showOperatorLine || session == null || !IsSpawned || !IsServer || !settings.singlePlayer || local.FoundryVR) return;
            if (AutoRunning && !autoIntro) return;
            if (operatorStyle == null)
            {
                operatorFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, 18);
                operatorStyle = new GUIStyle(GUI.skin.label) { font = operatorFont, fontSize = 18, richText = false };
                operatorStyle.normal.textColor = Color.white;
            }
            string text = OperatorLine(session.State);
            var size = operatorStyle.CalcSize(new GUIContent(text));
            var box = new Rect(12f, 64f, size.x + 20f, size.y + 10f);
            var before = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = before;
            GUI.Label(new Rect(box.x + 10f, box.y + 5f, size.x, size.y), text, operatorStyle);
        }

        /// <summary>운영자 안내 줄의 글: 첫 줄은 지금 무엇을 하는 중인지, 둘째 줄은 지금 쓸 수 있는 키.</summary>
        string OperatorLine(SkirmishState st)
        {
            const string always = "R 처음으로  ·  C 정면 맞추기  ·  F1 안내 숨기기";
            if (st.phase == SkirmishPhase.Waiting)
                return (afterGameFor >= 0f ? "대기 화면 (앞사람이 헤드셋을 벗는 중)" :
                    local.VrActive && settings.Exhibition ? "대기 화면  ·  게임 시작 버튼 조준 후 아무 버튼" : "대기 화면  ·  PC")
                    + (settings.Exhibition && !local.MonitorStartAllowed ? "\n" : "\nEnter 시작  ·  ")
                    + "C 정면 맞추기  ·  F1 안내 숨기기";
            if (st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(resultSeconds - endedFor));
                return (st.phase == SkirmishPhase.Cleared ? "결과: 격파" : "결과: 패배") + $"  ·  {left}초 뒤 대기 화면으로\n"
                    + (settings.Exhibition ? "T 같은 사람 재도전  ·  " : "") + "Enter 대기 화면  ·  " + always;
            }
            if (Paused)
                return (pausedByHeadset ? "잠시 멈춤 (헤드셋을 벗음. 다시 쓰면 이어짐)" : "잠시 멈춤") + "\nP 이어 하기  ·  " + always;
            string where;
            if (st.phase == SkirmishPhase.Rebooting) where = "기체 재기동 중";
            else if (st.stage == SceneStage.Setup)
                where = SkirmishLocalInput.CalibrationStep < 2 ? $"팔 보정 {SkirmishLocalInput.CalibrationStep + 1}/2 (V 건너뛰기)" :
                    local.Dock && local.Dock.Active && !local.Dock.Training.Done ?
                    $"조작 연습 {local.Dock.Training.Stage}/3 (A 길게 건너뛰기)" :
                    settings.Exhibition ? "등장 영상 준비 중" : "조작을 한 번씩 해 보는 중";
            else if (st.stage == SceneStage.Drones) where = "자폭 드론 (막기 연습)";
            else if (st.stage == SceneStage.Entrance) where = "보스 등장";
            else if (st.finale != FinaleStep.None)
                where = "마무리: " + (st.finale == FinaleStep.Catch || st.finale == FinaleStep.Raise ? "막아서 받아내기" : st.finale == FinaleStep.Open ? "가슴 치기"
                    : st.finale == FinaleStep.Charge ? "양팔 충전" : st.finale == FinaleStep.Armed ? "양팔 동시 타격"
                    : st.finale == FinaleStep.Together ? "왼팔로 붙들고 오른 주먹" : "쓰러지는 중");
            else where = $"보스전 {st.act + 1}막  ·  보스 체력 {Mathf.CeilToInt(st.gruntHp)}  ·  기체 내구도 {Mathf.CeilToInt(st.hull)}";
            if (local.SwordFight && local.VrActive) where += "  ·  " + local.SwordModeLabel + "  (X / F2 전환)";
            return where + "\nN 넘기기  ·  P 잠시 멈춤  ·  " + always;
        }

        /// <summary>자동 접속 확인으로 돌고 있다(개발 빌드·에디터에서만 true가 될 수 있다).</summary>
        bool AutoRunning
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return autoResultPath != null;
#else
                return false;
#endif
            }
        }

        void ResetSession()
        {
            local.Exo?.StopAll(Time.realtimeSinceStartupAsDouble);
            swordNoticeUntil = 0f;
            session.Reset();
            if (local.Dock) local.Dock.Hide();
            if (settings.Exhibition && intro) intro.ReturnToTitle();
            stageBefore = SceneStage.None;
            mechBefore = session.State.mech;
            forcedStart = false;
            pausedByKey = pausedByHeadset = false;
            pending.Clear();
            Debug.Log("[Skirmish] 교전 재시작", this);
        }

        // ── 클라이언트(공중포대) ──

        void ClientUpdate()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.rKey.wasPressedThisFrame) ResetRpc();
                if (keyboard.cKey.wasPressedThisFrame && local.VrActive) local.Recenter();
            }
            local.Read(shown.mech, SkirmishSession.GunnerAt(shown, settings));
            var input = local.UseBot ? (StatesReceived > 0 ? SkirmishBots.Gunner(shown, settings) : default) : local.Gunner;
            if (SkirmishMath.Direction(ref input.aim)) gunnerAim = input.aim;

            if (Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + 1f / Mathf.Max(1, sendRate);
                byte flags = (byte)((input.fire ? 1 : 0) | (input.lockHeld ? 2 : 0) | (input.cancel ? 4 : 0) | (input.hide ? 8 : 0) | (input.mark ? 16 : 0));
                GunnerInputRpc(input.aim, input.pointer, flags);
            }
            // 상태는 1초에 30번 오므로 그 사이 탄은 속도대로 미리 움직여 둔다(느린 시간 동안에는 느리게).
            float pace = shown.slowMotion > 0f ? settings.perfectSlowScale : 1f;
            foreach (var shell in shown.shells) shell.position += shell.velocity * (Time.deltaTime * pace);
            Present(shown, SkirmishSeat.Gunner, StatesReceived == 0 ? "호스트 상태를 기다리는 중" : shown.phase == SkirmishPhase.Waiting ? "메카 조종사를 기다리는 중" : "");
        }

        void Present(SkirmishState st, SkirmishSeat seat, string waiting)
        {
            // 헬기가 싸움을 따라 옮긴 자리를 이 PC의 설정에도 맞춘다(접속한 쪽은 상태로만 받는다).
            if (st.heliMoved) settings.gunnerPost = st.heliPost;
            view.Show(st, settings, pending, mechAim, gunnerAim, Time.time);
            if (effects != null) effects.Show(st, settings, pending, Time.deltaTime, view.MechArms);
            if (local.Dock && local.Dock.Active)
                local.Dock.Present(Camera.main, st, st.mech + local.MechEyeWorld, settings.mechYaw, Paused);
            if (intro != null)
            {
                var eye = Camera.main != null ? Camera.main.transform.position : st.mech;
                intro.Show(st, settings, eye, seat == SkirmishSeat.Mech, Paused, accumulator);
            }
            bool titleVisible = title && seat == SkirmishSeat.Mech && st.phase == SkirmishPhase.Waiting && !local.MenuOpen;
            if (titleVisible) title.Show(Camera.main, st.mech + local.MechEyeWorld, settings.mechYaw, afterGameFor >= 0f, local.VrActive);
            else if (title) title.Hide();
            if (hud != null)
            {
                hud.HideForMenu = local.MenuOpen;
                hud.GunnerAim = local.Gunner.aim;
                hud.Show(st, settings, pending, seat, local.VrActive, waiting);
            }
            if (sound != null)
            {
                sound.SetPilotFeel(seat == SkirmishSeat.Mech && local != null ? local.Feel : null);
                sound.Show(st, settings, pending, seat, Time.deltaTime);
                sound.Practice(local != null && local.Dock && local.Dock.Active ? local.Dock.Training : null);
            }
            // 부서지는 건물(맵이 있을 때만 듣는 쪽이 있다): 빗나간 포탄에 부서지고, 새 판에 되돌린다.
            ArenaWreck.Present(st, pending);
            pending.Clear();
        }

        // ── 네트워크 ──

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        void GunnerInputRpc(Vector3 aim, Vector3 pointer, byte flags, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId == Unity.Netcode.NetworkManager.ServerClientId) return;
            remoteGunner = new GunnerInput
            {
                aim = aim, pointer = pointer,
                fire = (flags & 1) != 0, lockHeld = (flags & 2) != 0, cancel = (flags & 4) != 0, hide = (flags & 8) != 0, mark = (flags & 16) != 0,
            };
            remoteGunnerAt = Time.unscaledTime;
            GunnerInputsReceived++;
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        void StateRpc(NetSkirmishState state)
        {
            state.CopyTo(shown);
            if (state.MechAim.sqrMagnitude > 1e-6f) mechAim = state.MechAim;
            StatesReceived++;
        }

        [Rpc(SendTo.NotServer)]
        void EventRpc(byte kind, int id, Vector3 from, Vector3 to, bool leftPunch) =>
            pending.Add(new SkirmishEvent { Kind = (SkirmishEventKind)kind, Id = id, From = from, To = to, LeftPunch = leftPunch });

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        void ShotRpc(byte kind, int id, Vector3 from, Vector3 to) =>
            pending.Add(new SkirmishEvent { Kind = (SkirmishEventKind)kind, Id = id, From = from, To = to });

        [Rpc(SendTo.Server)]
        void ResetRpc()
        {
            if (session != null) ResetSession();
        }

        // ── 자동 접속 확인(개발 빌드·에디터 전용) ──
        // 실행 인자 -skirmishAuto <결과 파일>: 이 PC 자리를 자동 조작에 맡기고, 교전이 끝나면 결과를 파일에 쓰고 종료한다.

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string autoResultPath;
        string autoShots;
        float mechFarthest, bossFarthest, audioPeak;
        int audioPlayingMost;
        readonly float[] audioBuffer = new float[256];
        Texture2D shotTexture;

        /// <summary>이번 프레임이 다 그려진 뒤의 화면을 그림 파일로 남긴다.</summary>
        System.Collections.IEnumerator SaveShot(string path)
        {
            yield return new WaitForEndOfFrame();
            if (shotTexture == null || shotTexture.width != Screen.width || shotTexture.height != Screen.height)
                shotTexture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            shotTexture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            shotTexture.Apply();
            System.IO.File.WriteAllBytes(path, shotTexture.EncodeToJPG(85));
        }
        float nextShotAt, shotEvery = 0.2f, autoLinger = -1f, autoTimeout = 300f;
        int shotCount;

        /// <summary>사진 이름에 붙는 장면 이름: 보스전 앞 장면, 마무리의 단계, 결과, 그 밖에는 보스의 동작.</summary>
        static string ShotLabel(SkirmishState st)
        {
            if (st.phase == SkirmishPhase.Waiting) return "Waiting";
            if (st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed) return "Result";
            if (st.phase == SkirmishPhase.Rebooting) return "Reboot";
            if (st.stage != SceneStage.None && st.stage != SceneStage.Fight) return st.stage.ToString();
            if (st.finale != FinaleStep.None) return "Finale" + st.finale;
            return st.gruntStep.ToString();
        }
        float autoStarted = -1f, autoEndedAt = -1f;
        bool autoWasServer;

        [System.Serializable]
        class AutoResult
        {
            public string role, phase;
            public float hull, elapsed;
            public int furnace, statesReceived, gunnerInputsReceived;
            public bool g3Alive, g4Alive;
            public int gruntsDown;
            public float gruntHp;
            public int missiles;
            // 싸움이 싸움터를 얼마나 옮겨 다녔나: 로봇과 보스가 처음 자리에서 가장 멀리 간 거리(m). 자동 조작의 솜씨, 재기동이 남은 횟수.
            public float mechFarthest, bossFarthest, skill;
            // 소리 진단: 게임이 내보낸 소리 신호의 가장 큰 값(0이면 아무 소리도 안 나갔다), 동시에 재생된 음원의 최대 수, 켜진 귀(AudioListener)의 수, 전체 음량, 출력 방식.
            public float audioPeak, listenerVolume;
            public int audioPlayingMost, listeners;
            public string audioOutput;
            public int rebootsLeft;
            // 둘이 주고받은 것: P2가 예고를 흔든 횟수, 강한 탄이 꽂힌 횟수.
            public int shaken, strongHits;
            // 화면 그리는 시간(교전 중, 맵이 다 불러와진 뒤). 헤드셋은 한 장에 13.9ms(72Hz) 안쪽이어야 한다.
            public bool mapLoaded;
            public int frames, screenWidth, screenHeight;
            // 결과 화면의 기록(보스전만 센다)과 등급.
            public float fightSeconds, taken;
            public int blocks, perfect, hits, reboots;
            public string grade;
            public float averageMs, p95Ms, worstMs;
        }

        readonly List<float> frameMs = new List<float>(8192);
        SkirmishMapLoader mapLoader;
        float measureFrom = -1f;

        void Start()
        {
            autoResultPath = SessionRules.ArgValue(System.Environment.GetCommandLineArgs(), "-skirmishAuto");
            if (autoResultPath != null && local != null) local.UseBot = true;
            // -autoSkill 0.6: 자동 조작이 사람처럼 실수한다(한 판의 길이를 어림할 때).
            var skill = SessionRules.ArgValue(System.Environment.GetCommandLineArgs(), "-autoSkill");
            if (skill != null && float.TryParse(skill, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float skillValue))
                SkirmishBots.Skill = Mathf.Clamp01(skillValue);
            if (autoResultPath == null) return;
            // -autoIntro: 준비 장면과 등장 영상을 넘기지 않고 처음부터 돈다(한 판 전체를 볼 때).
            // -autoShotEvery 1: 사진 간격(초). -autoLinger 12: 끝난 뒤 이만큼 더 돌려 결과 화면까지 찍는다. -autoTimeout 600: 기다리는 한도(초).
            var args = System.Environment.GetCommandLineArgs();
            autoIntro = System.Array.IndexOf(args, "-autoIntro") >= 0;
            float Number(string name, float fallback) =>
                float.TryParse(SessionRules.ArgValue(args, name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value) ? value : fallback;
            shotEvery = Mathf.Max(0.05f, Number("-autoShotEvery", shotEvery));
            autoLinger = Number("-autoLinger", autoLinger);
            autoTimeout = Number("-autoTimeout", autoTimeout);
            mapLoader = FindAnyObjectByType<SkirmishMapLoader>();
            // 그리는 시간을 재려면 화면 주사율에 묶이지 않아야 한다.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        void AutoCheck()
        {
            if (autoResultPath == null) return;
            if (autoStarted < 0f) autoStarted = Time.unscaledTime;
            // -autoNoWait: 사수 접속을 기다리지 않고 시작한다. 빈 자리는 자동 조작이 맡으므로 둘이 하는 규칙이 그대로 돈다(PC 한 대로 확인할 때).
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autoNoWait") >= 0) forcedStart = true;
            if (IsSpawned) autoWasServer = IsServer;
            var st = CurrentState;
            // 소리 진단: 지금 나가는 소리 신호의 크기와 재생 중인 음원의 수.
            AudioListener.GetOutputData(audioBuffer, 0);
            for (int i = 0; i < audioBuffer.Length; i++) audioPeak = Mathf.Max(audioPeak, Mathf.Abs(audioBuffer[i]));
            if (Time.frameCount % 15 == 0)
            {
                int playing = 0;
                foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (source.isPlaying && source.volume > 0.01f) playing++;
                audioPlayingMost = Mathf.Max(audioPlayingMost, playing);
            }
            if (st.phase == SkirmishPhase.Fighting && st.GruntAlive)
            {
                mechFarthest = Mathf.Max(mechFarthest, Vector3.Distance(st.mech, settings.mechStart));
                if (settings.grunts != null && settings.grunts.Length > 0) bossFarthest = Mathf.Max(bossFarthest, Vector3.Distance(st.gruntPosition, settings.grunts[0].start));
            }
            // -autoShots <폴더>: 실제로 도는 게임 화면을 0.2초마다 그림으로 남긴다(창을 띄워서 돌릴 때만. -batchmode에서는 화면을 그리지 않는다).
            // 에디터의 사진 찍기와 달리 동작 사이의 이음과 입자 효과가 게임에서 보이는 그대로 찍힌다. -autoAsGunner를 같이 주면 혼자 하는 판을 P2 눈으로 본다.
            if (autoShots == null) autoShots = SessionRules.ArgValue(System.Environment.GetCommandLineArgs(), "-autoShots") ?? "";
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autoAsGunner") >= 0) soloAsGunner = true;
            // 끝난 뒤를 더 돌릴 때(-autoLinger)는 결과 화면도 찍는다.
            bool shootNow = st.phase == SkirmishPhase.Fighting || autoLinger > 0f && st.phase != SkirmishPhase.Waiting;
            if (autoShots.Length > 0 && shootNow && Time.unscaledTime >= nextShotAt)
            {
                nextShotAt = Time.unscaledTime + shotEvery;
                System.IO.Directory.CreateDirectory(autoShots);
                StartCoroutine(SaveShot(System.IO.Path.Combine(autoShots, $"shot-{shotCount++:0000}-{ShotLabel(st)}.jpg")));
            }
            // 맵이 있으면 다 불러와지고 2초 뒤부터, 교전 중인 동안만 잰다.
            bool mapReady = mapLoader == null || mapLoader.Loaded;
            if (mapReady && st.phase == SkirmishPhase.Fighting)
            {
                if (measureFrom < 0f) measureFrom = Time.unscaledTime + 2f;
                else if (Time.unscaledTime >= measureFrom) frameMs.Add(Time.unscaledDeltaTime * 1000f);
            }
            bool ended = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed;
            if (ended && autoEndedAt < 0f) autoEndedAt = Time.unscaledTime;
            // 1인 보스전은 서툰 조작으로 3분을 넘긴다(2026-12-04 측정). 5분까지 기다린다.
            bool timedOut = Time.unscaledTime - autoStarted > autoTimeout;
            // 호스트는 끝난 뒤 2초 더 돌려 마지막 상태가 상대 PC에 닿게 한다. 받는 쪽은 바로 기록한다.
            float linger = autoLinger > 0f ? autoLinger : IsSpawned && IsServer ? 2f : 0.3f;
            if (!timedOut && (autoEndedAt < 0f || Time.unscaledTime - autoEndedAt < linger)) return;
            var result = new AutoResult
            {
                role = autoWasServer ? "host-mech" : "client-gunner", phase = st.phase.ToString(),
                hull = st.hull, elapsed = st.elapsed, furnace = st.furnace,
                statesReceived = StatesReceived, gunnerInputsReceived = GunnerInputsReceived,
                g3Alive = st.enemies[0].Alive, g4Alive = st.enemies[1].Alive, gruntsDown = st.gruntsDown,
                gruntHp = st.gruntHp, missiles = st.missiles, shaken = countShaken, strongHits = countStrongHits,
                mechFarthest = mechFarthest, bossFarthest = bossFarthest, skill = SkirmishBots.Skill, rebootsLeft = st.rebootsLeft,
                audioPeak = audioPeak, audioPlayingMost = audioPlayingMost, listenerVolume = AudioListener.volume,
                listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.enabled),
                audioOutput = AudioSettings.GetConfiguration().speakerMode + " " + AudioSettings.outputSampleRate + "Hz" + (AudioListener.pause ? " paused" : ""),
                mapLoaded = mapLoader != null && mapLoader.Loaded, frames = frameMs.Count,
                fightSeconds = st.statSeconds, taken = st.statTaken, blocks = st.statBlocks, perfect = st.statPerfect,
                hits = st.statHits, reboots = st.statReboots, grade = BossFightHud.Grade(st),
                screenWidth = Screen.width, screenHeight = Screen.height,
            };
            if (frameMs.Count > 0)
            {
                frameMs.Sort();
                float sum = 0f;
                foreach (float ms in frameMs) sum += ms;
                result.averageMs = sum / frameMs.Count;
                result.p95Ms = frameMs[Mathf.Min(frameMs.Count - 1, Mathf.FloorToInt(frameMs.Count * 0.95f))];
                result.worstMs = frameMs[frameMs.Count - 1];
            }
            System.IO.File.WriteAllText(autoResultPath, JsonUtility.ToJson(result, true));
            Debug.Log($"[Skirmish] SKIRMISH_AUTO {result.role} {result.phase} states={result.statesReceived} inputs={result.gunnerInputsReceived}");
            autoResultPath = null;
            Application.Quit(st.phase == SkirmishPhase.Cleared ? 0 : 3);
        }
#else
        void AutoCheck() { }
#endif
    }
}
