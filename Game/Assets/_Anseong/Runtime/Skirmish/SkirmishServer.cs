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
    /// 접속·시작 화면은 기존 <see cref="SessionBootstrap"/>을 그대로 쓴다: 1인 = 혼자(빈 자리는 자동 조작), 호스트 = 메카, 클라이언트 = 공중포대.
    /// 운영자 키(모니터 앞 키보드): R 재시작, Enter 사수 없이 시작, B 빈 자리 자동 켜고 끄기, C 착용자 정면 다시 맞추기, G 혼자일 때 자리 바꾸기,
    /// K 차폐판 부수기(장면 6이 들어오기 전까지의 확인용).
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
        [SerializeField, Min(0f), Tooltip("싸움이 끝난 뒤 이 시간(초)이 지나면 처음(운영자가 시작하기를 기다리는 화면)으로 돌아간다. 정적 3초 + 결과 화면 15초. 0 = 돌아가지 않는다.")] float resultSeconds = 18f;
        float endedFor;
        bool waitForOperator;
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
        SceneStage stageBefore = SceneStage.None;
        Vector3 mechAim = Vector3.forward, gunnerAim = Vector3.forward;
        Vector3 mechBefore;     // 직전 틱의 메카 위치(틱 사이를 잇는 데 쓴다)

        /// <summary>클라이언트가 받은 상태 수 / 서버가 받은 사수 입력 수(연결 확인용).</summary>
        public int StatesReceived { get; private set; }
        public int GunnerInputsReceived { get; private set; }
        public SkirmishState CurrentState => IsSpawned && IsServer ? session.State : shown;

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

        void Awake()
        {
            // 두 번째 창이 뒤에 있어도 멈추지 않게(한 PC에서 두 개를 띄워 확인할 때).
            Application.runInBackground = true;
            NetSkirmishState.From(new SkirmishSession(settings).State, Vector3.forward, Vector3.forward).CopyTo(shown);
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
            var list = Parse(SessionRules.ArgValue(args, "-bossOnly"));
            if (list.Count == 0) return;
            foreach (var wave in settings.grunts)
            {
                wave.spec.attacks = list.ToArray();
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
                ApplyBossOnly();
                session = new SkirmishSession(settings);
                mechBefore = session.State.mech;
                gunnerConnected = forcedStart = soloAsGunner = false;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                watching = true;
            }
            local.SetSeat(IsServer ? SkirmishSeat.Mech : SkirmishSeat.Gunner);
        }

        public override void OnNetworkDespawn()
        {
            if (watching && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            watching = false;
            session = null;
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
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.rKey.wasPressedThisFrame) ResetSession();
                if (keyboard.enterKey.wasPressedThisFrame) forcedStart = true;
                if (keyboard.bKey.wasPressedThisFrame) botFillsEmptySeat = !botFillsEmptySeat;
                if (keyboard.cKey.wasPressedThisFrame && local.VrActive) { local.Recenter(); if (hud != null) hud.Replace(); }
                if (keyboard.gKey.wasPressedThisFrame && Solo) soloAsGunner = !soloAsGunner;
                if (keyboard.kKey.wasPressedThisFrame) session.BreakShield();
                // 운영자가 지금 장면을 넘긴다(준비, 자폭 드론, 등장 영상).
                if (keyboard.nKey.wasPressedThisFrame) session.SkipStage();
                // 운영자가 P1의 팔 보정을 건너뛴다.
                if (keyboard.vKey.wasPressedThisFrame) local.SkipCalibration();
            }
            st = session.State;
            var seat = Solo && soloAsGunner ? SkirmishSeat.Gunner : SkirmishSeat.Mech;
            local.SetSeat(seat);
            // 새 판의 준비 장면에 들어서면 P1의 팔 보정부터 받는다(앞사람의 보정은 지운다).
            if (st.stage == SceneStage.Setup && stageBefore != SceneStage.Setup) local.BeginCalibration();
            stageBefore = st.stage;
            local.ShieldBroken = st.shieldBroken;
            // 주먹이나 검이 실제로 닿았는지 보려면 입력 쪽이 보스의 몸통을 알아야 한다. 검이 있으면 검 길이만큼 더 닿는다.
            local.SetStrikeTarget(st.gruntIndex >= 0 && st.gruntHp > 0f, st.gruntPosition, st.gruntPosition + Vector3.up * settings.gruntHeight,
                settings.gruntRadius, settings.swordDamage > 0f && !st.swordBroken ? settings.swordReach : settings.fistReach);
            local.Read(st.mech, SkirmishSession.GunnerAt(st, settings));

            // 결과를 다 보여 줬으면 처음으로 돌아가 다음 사람을 기다린다. 이때는 운영자가 Enter를 눌러야 시작한다.
            bool over = st.phase == SkirmishPhase.Cleared || st.phase == SkirmishPhase.Failed;
            endedFor = over ? endedFor + Time.unscaledDeltaTime : 0f;
            if (over && resultSeconds > 0f && endedFor >= resultSeconds && !AutoRunning)
            {
                ResetSession();
                waitForOperator = true;
                st = session.State;
            }
            if (st.phase == SkirmishPhase.Waiting && (waitForOperator ? forcedStart : Solo || gunnerConnected || forcedStart))
            {
                waitForOperator = false;
                session.SetReady(true, true);
            }
            // 자동 확인은 보스전부터 잰다.
            if (AutoRunning) while (session.State.phase == SkirmishPhase.Fighting && session.State.stage != SceneStage.None && session.State.stage != SceneStage.Fight) session.SkipStage();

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

            session.SetMech(mechInput);
            session.SetGunner(gunnerInput);
            accumulator = Mathf.Min(accumulator + Time.deltaTime, 0.25f);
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
                    else EventRpc((byte)e.Kind, e.Id, e.From, e.To);
                }
            }

            // 규칙은 1초에 50번, 화면은 72~90번이라 틱 위치를 그대로 쓰면 달릴 때 화면이 떨린다. 두 틱 사이를 이어서 보여 준다.
            var smooth = Vector3.Lerp(mechBefore, session.State.mech, accumulator / Step);
            view.MechPosition = smooth;
            local.React(pending);
            local.FollowMech(smooth, Time.deltaTime);
            Present(session.State, seat, WaitingText());
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + 1f / Mathf.Max(1, sendRate);
            StateRpc(NetSkirmishState.From(session.State, mechAim, gunnerAim));
        }

        string WaitingText() => Solo ? "" : gunnerConnected ? "" : "공중포대 사수 접속을 기다리는 중 (Enter: 사수 없이 시작)";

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
            session.Reset();
            mechBefore = session.State.mech;
            forcedStart = false;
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
            Present(shown, SkirmishSeat.Gunner, StatesReceived == 0 ? "호스트 상태를 기다리는 중" : "메카 조종사를 기다리는 중");
        }

        void Present(SkirmishState st, SkirmishSeat seat, string waiting)
        {
            // 헬기가 싸움을 따라 옮긴 자리를 이 PC의 설정에도 맞춘다(접속한 쪽은 상태로만 받는다).
            if (st.heliMoved) settings.gunnerPost = st.heliPost;
            view.Show(st, settings, pending, mechAim, gunnerAim, Time.time);
            if (effects != null) effects.Show(st, settings, pending, Time.deltaTime);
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
            }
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
        void EventRpc(byte kind, int id, Vector3 from, Vector3 to) =>
            pending.Add(new SkirmishEvent { Kind = (SkirmishEventKind)kind, Id = id, From = from, To = to });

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
        float nextShotAt;
        int shotCount;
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
            if (autoShots.Length > 0 && st.phase == SkirmishPhase.Fighting && Time.unscaledTime >= nextShotAt)
            {
                nextShotAt = Time.unscaledTime + 0.2f;
                System.IO.Directory.CreateDirectory(autoShots);
                StartCoroutine(SaveShot(System.IO.Path.Combine(autoShots, $"shot-{shotCount++:0000}-{st.gruntStep}.jpg")));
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
            bool timedOut = Time.unscaledTime - autoStarted > 300f;
            // 호스트는 끝난 뒤 2초 더 돌려 마지막 상태가 상대 PC에 닿게 한다. 받는 쪽은 바로 기록한다.
            float linger = IsSpawned && IsServer ? 2f : 0.3f;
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
