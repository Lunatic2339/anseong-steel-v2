using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Anseong.Skirmish
{
    /// <summary>0초는 영상에서 실제 양안 화면으로 넘어가는 순간이다. 플레이 시간과 헤드 트래킹은 건드리지 않는다.</summary>
    public sealed class IntroReviewClock
    {
        public const float Start = -1.5f;
        public const float End = SkirmishSettings.IntroOpen + SkirmishSettings.IntroTail;
        public const int FilmRate = 60;
        public const int Frames = (int)(-Start * FilmRate);
        static readonly float[] Speeds = { .25f, .1f, .5f, 1f };
        int rate;
        public float Speed => Speeds[rate];
        public float Seconds { get; private set; } = Start;
        public bool Paused { get; private set; }
        public bool CompareLive { get; private set; }
        public int FilmFrame => Mathf.Clamp(Mathf.FloorToInt(Seconds * FilmRate + .0001f) + Frames, 0, Frames - 1);

        public void Toggle() { CompareLive = false; Paused = !Paused; }
        public void ChangeSpeed() => rate = (rate + 1) % Speeds.Length;
        public void Restart() { Seconds = Start; Paused = CompareLive = false; }
        public void Compare()
        {
            // 같은 크기의 창 안에서 마지막 영상과 완전히 전환된 VR을 번갈아 본다.
            CompareLive = Paused && Seconds == 0f && !CompareLive;
            Seconds = 0f;
            Paused = true;
        }

        public void Step(int direction)
        {
            CompareLive = false;
            Paused = true;
            float frame = Seconds * FilmRate;
            float next = direction < 0 ? Mathf.Ceil(frame - .0001f) - 1 : Mathf.Floor(frame + .0001f) + 1;
            Seconds = Mathf.Clamp(next / FilmRate, Start, End);
        }

        public void Advance(float realSeconds)
        {
            if (Paused) return;
            Seconds += Mathf.Max(0f, realSeconds) * Speed;
            if (Seconds >= End) Restart();
        }

        public static void PrepareScene(SkirmishSession session)
        {
            var s = session.Settings;
            s.introVideoSeconds = s.introVideoCut;
            session.Solo = true;
            session.SetReady(true, true);
            session.Tick(.02f);
            if (session.State.stage == SceneStage.Setup) session.SkipStage();
            if (session.State.stage != SceneStage.Entrance)
                throw new System.InvalidOperationException("1인 등장 장면에 들어갈 수 없습니다.");
            session.State.stageTimer = s.IntroHandoff + Start;
            session.Tick(.02f); // 실제 등장 장면의 좌석과 보스 자세를 준비하고 전투 규칙은 더 진행하지 않는다.
        }
    }

    /// <summary>전환 검토판. 직전 영상만 미리 읽고 이후에는 본편 IntroScreen과 조종석, 보스, 맵을 그대로 그린다.</summary>
    public sealed class IntroReview : MonoBehaviour
    {
#if ANSEONG_INTRO_REVIEW
        public static bool Requested => true;
#else
        public static bool Requested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-introReview") >= 0;
#endif
        readonly IntroReviewClock clock = new IntroReviewClock();
        readonly Texture2D[] film = new Texture2D[IntroReviewClock.Frames];
        SkirmishMapLoader map;
        IntroScreen intro;
        InputAction pause, restart, speed, compare, stick, center;
        bool ready, showMonitor = true;
        float nextStep;
        int held;
        GUIStyle label;

        public void Bind(IntroScreen screen)
        {
            intro = screen;
            map = FindAnyObjectByType<SkirmishMapLoader>();
            AudioListener.pause = true;
            const string L = "<XRController>{LeftHand}/", R = "<XRController>{RightHand}/";
            InputAction BindAction(string binding, InputActionType type = InputActionType.Button)
            {
                var action = new InputAction(type: type, binding: binding);
                action.Enable();
                return action;
            }
            pause = BindAction(R + "primaryButton");
            restart = BindAction(R + "secondaryButton");
            speed = BindAction(L + "primaryButton");
            compare = BindAction(L + "secondaryButton");
            stick = BindAction(L + "thumbstick", InputActionType.Value);
            center = BindAction(R + "thumbstickClicked");

            // 메인 영상의 임의 탐색은 디코더가 늦게 따라온다. 역방향도 바로 표시하도록 짧은 구간만 보관한다.
            string folder = Path.Combine(Application.streamingAssetsPath, "ReviewFrames",
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-vrCutOnBlack") >= 0 ? "Black" : "Main");
            for (int i = 0; i < film.Length; i++)
            {
                var path = Path.Combine(folder, $"{i:00}.jpg");
                if (!File.Exists(path)) break;
                film[i] = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
                if (!film[i].LoadImage(File.ReadAllBytes(path), true)) break;
            }
            if (!film[film.Length - 1])
            {
                Debug.LogWarning("[IntroReview] 직전 프레임이 없어 마지막 정지 화면으로 시작합니다.");
                clock.Compare();
            }
        }

        void Controls(SkirmishLocalInput local)
        {
            var key = Keyboard.current;
            if (key != null && key.escapeKey.wasPressedThisFrame) Application.Quit();
            if (key != null && key.hKey.wasPressedThisFrame) showMonitor = !showMonitor;
            if (center.WasPressedThisFrame() || key != null && key.cKey.wasPressedThisFrame) local.Recenter();
            if (speed.WasPressedThisFrame() || key != null && key.sKey.wasPressedThisFrame) clock.ChangeSpeed();
            if (compare.WasPressedThisFrame() || key != null && key.tabKey.wasPressedThisFrame) clock.Compare();
            else if (restart.WasPressedThisFrame() || key != null && key.rKey.wasPressedThisFrame) clock.Restart();
            else if (pause.WasPressedThisFrame() || key != null && key.spaceKey.wasPressedThisFrame) clock.Toggle();

            float x = stick.ReadValue<Vector2>().x;
            if (key != null && key.leftArrowKey.isPressed) x = -1;
            if (key != null && key.rightArrowKey.isPressed) x = 1;
            int direction = Mathf.Abs(x) < .55f ? 0 : x > 0f ? 1 : -1;
            if (direction != 0 && (held != direction || Time.unscaledTime >= nextStep))
            {
                clock.Step(direction);
                nextStep = Time.unscaledTime + (held == direction ? .07f : .4f);
            }
            held = direction;
        }

        public void Show(SkirmishSession session, SkirmishLocalInput local, SkirmishView view, SkirmishHud hud)
        {
            var s = session.Settings;
            var st = session.State;
            if (!ready)
            {
                if (map && !map.Loaded) return;
                IntroReviewClock.PrepareScene(session);
                ready = true;
                Debug.Log($"[IntroReview] cut={s.introVideoCut:F2} frames={film.Length} loaded={film[film.Length-1] != null} stage={st.stage} seat={st.mech} muted={AudioListener.pause}");
            }
            Controls(local);
            local.ExhibitionControls = true;
            local.Read(st.mech, SkirmishSession.GunnerAt(st, s));
            var camera = Camera.main;
            if (!camera || !intro) return;
            if (local.MonitorStartAllowed || local.VrActive)
            {
                float previous = clock.Seconds;
                clock.Advance(Mathf.Min(.1f, Time.unscaledDeltaTime));
                if (previous < 0f && clock.Seconds >= 0f || clock.Seconds < previous)
                    Debug.Log($"[IntroReview] t={clock.Seconds:F3} stage={st.stage} stereo={camera.stereoEnabled} eye={camera.transform.position}");
            }
            local.FollowMech(st.mech, Time.deltaTime, filmMatch: IntroScreen.MatchWeight(clock.Seconds));
            st.stageTimer = s.IntroHandoff + clock.Seconds;
            st.gruntTimer = Mathf.Max(3f, s.IntroVideoTotal - st.stageTimer + 3f);
            view.MechPosition = st.mech;
            view.Show(st, s, null, camera.transform.forward, Vector3.zero, Time.time);
            intro.Preview(s, camera.transform.position, s.introVideoCut + clock.Seconds, film[clock.FilmFrame], camera, clock.CompareLive);
            if (hud) hud.Show(st, s, null, SkirmishSeat.Mech, local.VrActive, "");
        }

        void OnGUI()
        {
            if (!showMonitor || !ready) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 17, richText = false };
                label.font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 17);
                label.normal.textColor = Color.white;
            }
            GUI.Box(new Rect(10, 10, 640, 64), GUIContent.none);
            GUI.Label(new Rect(21, 14, 620, 58),
                $"전환 검토    {clock.Seconds:+0.000;-0.000;0.000}초    {clock.Speed:0.##}×    {(clock.Paused ? "일시정지" : "반복 재생")}    H 안내 숨기기\n" +
                "A / Space 정지·재생   B / R 다시   X / S 속도   Y / Tab 비교   왼쪽 스틱 / ← → 이동", label);
        }

        void OnDestroy()
        {
            foreach (var action in new[] { pause, restart, speed, compare, stick, center }) action?.Dispose();
            foreach (var frame in film) if (frame) Destroy(frame);
            if (label?.font) Destroy(label.font);
            if (intro) intro.Close();
        }
    }
}
