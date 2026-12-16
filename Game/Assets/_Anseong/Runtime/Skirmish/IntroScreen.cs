using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Video;

namespace Anseong.Skirmish
{
    /// <summary>한 번의 전진 동작으로 영상에서 양안 장면으로 이어가며 창을 연다.</summary>
    public class IntroScreen : MonoBehaviour
    {
        const float FadeIn = 0.5f, Leave = 0.5f, Sync = 0.5f;
        CameraEvent overlayPass;
        static readonly int MainTexId = Shader.PropertyToID("_MainTex"), FwdId = Shader.PropertyToID("_Fwd"),
            RightId = Shader.PropertyToID("_Right"), UpId = Shader.PropertyToID("_Up"),
            ScreenId = Shader.PropertyToID("_Screen"), HoleId = Shader.PropertyToID("_Hole");

        SkirmishSettings settings;
        VideoPlayer player;
        AudioSource sound;
        AudioSource carriage;
        SeatCue seatCue;
        Material material;
        Mesh sphere;
        Texture2D still;
        CommandBuffer overlay;
        readonly IntroWindow window = new IntroWindow();
        Camera attached;
        bool prepared, played, running, ended, cutSeen, ducked;
        bool cutOnBlack;
        float aspect = 9f / 16f, leaving;
        Vector4 shownScreen, shownHole;
        Vector3 fwd, right, up;

        public bool Ready => prepared;
        public bool Preparing { get; private set; }
        public bool Opened => running && cutSeen;

        public static string PathOf(SkirmishSettings s) => Path.Combine(Application.streamingAssetsPath, s.introVideo);

        /// <summary>게임: 앞 장면이 켜진 판이고 영상 파일이 있으면 화면을 만든다. 전시판은 시작할 때 영상을 열고 그 외에는 미리 연다. 다 열리면 settings.introVideoSeconds를 채운다.</summary>
        public static IntroScreen Begin(SkirmishSettings s)
        {
            if (s == null || !s.intro || string.IsNullOrEmpty(s.introVideo)) return null;
            string path = PathOf(s);
            if (!File.Exists(path))
            {
                Debug.Log($"[Intro] 등장 영상이 없다({path}). 보스가 걸어오는 등장으로 한다.");
                return null;
            }
            var intro = Build(s);
            if (intro != null) intro.OpenVideo(path);
            return intro;
        }

        /// <summary>사진 찍기: 영상 없이 화면만 만든다. 그림은 Preview로 넣는다.</summary>
        public static IntroScreen BuildForPreview(SkirmishSettings s) => Build(s);

        static IntroScreen Build(SkirmishSettings s)
        {
            var shader = Resources.Load<Shader>("AnseongIntroScreen");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[Intro] 화면 셰이더(Anseong/IntroScreen)를 쓸 수 없다. 영상 없이 보스가 걸어오는 등장으로 한다.");
                return null;
            }
            var root = new GameObject("Intro screen");
            var intro = root.AddComponent<IntroScreen>();
            intro.settings = s;
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            primitive.SetActive(false);
            intro.sphere = primitive.GetComponent<MeshFilter>().sharedMesh;
            Gone(primitive);
            intro.material = new Material(shader) { name = "Intro screen", hideFlags = HideFlags.DontSave };
            intro.overlay = new CommandBuffer { name = "Intro after grading" };
            // 비교 실행만 1인칭 촬영 컷 직전의 암전에서 넘긴다. 외부 영상이나 사용자 지정 컷은 그대로 둔다.
            intro.cutOnBlack = s.Exhibition && s.introVideo == "intro.mp4" && Mathf.Approximately(s.introVideoCut, 58f)
                && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-vrCutOnBlack") >= 0;
            if (intro.cutOnBlack) s.introVideoCut = 55.70f;
            // 디코더가 마지막 장을 건너뛰어도 움직이는 창의 전환 기준은 정확히 58.000초다.
            var path = Path.ChangeExtension(PathOf(s), "58.png");
            if (Mathf.Approximately(s.introVideoCut, 58f) && File.Exists(path))
            {
                intro.still = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
                if (!intro.still.LoadImage(File.ReadAllBytes(path), true))
                {
                    Gone(intro.still);
                    intro.still = null;
                }
            }
            return intro;
        }

        static void Gone(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void OpenVideo(string path)
        {
            // 영상 소리는 게임 소리를 줄이는 동안에도 그대로 난다(AudioListener.volume을 따르지 않는다). 멈춤(AudioListener.pause)은 따른다.
            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
            sound.ignoreListenerVolume = true;
            sound.priority = 0;
            if (settings.Exhibition && settings.introVideo == "intro.mp4")
            {
                // The film source pauses at the cut. Keep the stereo seat sound independent
                // of both that source and the factory ambience fade, but honour headset pause.
                var clip = Resources.Load<AudioClip>("AnseongSeatLock");
                if (clip)
                {
                    carriage = gameObject.AddComponent<AudioSource>();
                    carriage.playOnAwake = false;
                    carriage.clip = clip;
                    carriage.spatialBlend = 0f;
                    carriage.ignoreListenerVolume = true;
                    carriage.ignoreListenerPause = false;
                    carriage.priority = 1;
                    carriage.volume = .84f;
                }
                else Debug.LogWarning("[Intro] Missing AnseongSeatLock");
            }
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.source = VideoSource.Url;
            player.url = path;
            player.renderMode = VideoRenderMode.APIOnly;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, sound);
            player.prepareCompleted += OnPrepared;
            player.errorReceived += OnError;
            player.loopPointReached += _ => ended = true;
            if (!settings.Exhibition) PrepareMovie();
        }

        // 두 4K 영상이 동시에 디코더를 차지하지 않게 대기 영상을 끈 뒤 준비한다.
        public void PrepareMovie()
        {
            if (!player || prepared || Preparing) return;
            if (CinemaStage.Live)
            {
                sound.clip = CinemaStage.Live.score;
                settings.introVideoSeconds = sound.clip.length;
                prepared = true;
                return;
            }
            Preparing = true;
            player.Prepare();
        }

        void OnPrepared(VideoPlayer p)
        {
            Preparing = false;
            prepared = true;
            float frameRate = p.frameRate > 0f ? p.frameRate : 24f;
            if (p.width > 0 && p.height > 0) aspect = (float)p.height / p.width;
            double length = p.length > 0.0 ? p.length : p.frameCount / (double)frameRate;
            if (settings.introVideoSeconds <= 0f)
            {
                settings.introVideoSeconds = (float)length;
                Debug.Log($"[Intro] 등장 영상을 열었다: {p.width}x{p.height}, {frameRate:F2}fps, {length:F2}초. 마지막 컷 {settings.introVideoCut:F3}초에서 실제 세상으로 연다.");
                if (settings.introVideoCut > length + 0.001) Debug.LogWarning($"[Intro] 마지막 컷({settings.introVideoCut:F3}초)이 영상 길이({length:F2}초)보다 뒤다. 영상이 끝날 때 연다.");
            }
        }

        void OnError(VideoPlayer p, string message)
        {
            Preparing = false;
            Debug.LogWarning($"[Intro] 등장 영상을 틀지 못했다: {message}");
            // 아직 등장 장면이 시작되지 않았으면 보스가 걸어오는 등장으로 돌린다.
            if (!running) settings.introVideoSeconds = 0f;
        }

        /// <summary>
        /// 매 화면마다 부른다(SkirmishServer.Present). eye는 지금 눈(카메라)의 자리. 조종사 자리(P1)에서만 보인다.
        /// 등장 장면의 시간(stageTimer)을 따라 영상을 틀고 화면을 그린다. 멈춘 동안(paused)에는 영상도 멈춘다.
        /// </summary>
        public void Show(SkirmishState st, SkirmishSettings s, Vector3 eye, bool pilot, bool paused, float subframe)
        {
            settings = s;
            bool active = pilot && st.phase == SkirmishPhase.Fighting && st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f;
            if (!active) { Finish(eye, Time.unscaledDeltaTime); return; }
            if (!running) Run(s);
            // 50 Hz 규칙 틱 사이의 남은 시간까지 더한다. 양안 화면에서 같은 배율이 두 프레임씩 반복되지 않게 한다.
            float clock = st.stageTimer + subframe;
            if (carriage && !paused && seatCue.TryStart(clock - s.IntroHandoff, carriage.clip, out int sample))
            {
                carriage.timeSamples = sample;
                carriage.Play();
                Debug.Log($"[Intro] 좌석 이동 · 전환 기준 {clock - s.IntroHandoff:F3}초 · sample {sample}");
            }
            float want = clock - SkirmishSettings.IntroLead;
            if (CinemaStage.Live)
            {
                var cinema = CinemaStage.Live;
                cinema.Present(want, st.mech + cinema.stage.seat.MechEyeWorld);
                if (want >= 0f && !played && !paused && sound.clip)
                {
                    sound.time = Mathf.Min(want, sound.clip.length - .01f);
                    sound.Play();
                    played = true;
                }
                if (paused || cinema.Dispatch.Waiting) sound.Pause();
                else if (played && !cutSeen) sound.UnPause();
                cutSeen = clock >= s.IntroHandoff;
                if (cutSeen && sound.isPlaying) sound.Stop();
                float dark = CinemaStage.Blackout(want);
                Apply(cinema.TransformEye(eye), Texture2D.blackTexture, Vector4.zero, new Vector4(-1f, -1f, 0f, dark));
                Listen(Smooth((clock - s.IntroHandoff) / SkirmishSettings.IntroOpen));
                return;
            }
            if (player != null && prepared && !ended && !cutSeen)
            {
                if (paused || clock >= s.IntroHandoff)
                {
                    if (player.isPlaying) player.Pause();
                }
                else if (want >= 0f)
                {
                    // 4K에서는 탐색 완료 전에 매 프레임 새 탐색을 예약하면 같은 장에 멈춘다.
                    // 전시판은 처음부터 한 번 재생하고 디코더의 skipOnDrop에 맡긴다.
                    if (!s.Exhibition && Mathf.Abs((float)player.time - want) > Sync) player.time = want;
                    if (!player.isPlaying) player.Play();
                    if (!played) Debug.Log($"[Intro] 재생 시작 · {overlayPass}");
                    played = true;
                }
            }
            Texture frame = played && player != null && player.isPrepared ? player.texture : null;
            Draw(clock, frame, eye);
            if (cutSeen && sound != null) sound.volume = 0f;
        }

        public void Preview(SkirmishSettings s, Vector3 eye, float videoTime, Texture frame, Camera camera, bool compareLive = false)
        {
            settings = s;
            if (!running) Run(s);
            if (videoTime < s.IntroHandoff - SkirmishSettings.IntroLead) cutSeen = false;
            if (frame != null && frame.width > 0) aspect = (float)frame.height / frame.width;
            Draw(SkirmishSettings.IntroLead + videoTime, frame, eye, camera, compareLive);
        }

        /// <summary>등장 장면이 시작될 때: 화면을 보스 쪽(스토리보드 15번 카메라가 본 곳)에 세운다.</summary>
        // VR 프레임 시계와 오디오 재생 위치는 긴 프레임에서 달라질 수 있다.
        // 실제 음원 위치에서 교신을 멈추고, 일시 정지 중에는 그 위치를 유지한다.
        public float DispatchClock(float fallback)
        {
            if (!played || !sound || !sound.clip || cutSeen) return fallback;
            float t = sound.timeSamples / (float)sound.clip.frequency;
            return t >= DispatchSequence.Start - 1f && t < DispatchSequence.End
                ? Mathf.Max(DispatchSequence.Start,t) : fallback;
        }

        void Run(SkirmishSettings s)
        {
            seatCue = default;
            running = true; ended = false; played = false; cutSeen = false; leaving = 0f;
            fwd = s.IntroDirection;
            right = Vector3.Cross(Vector3.up, fwd).normalized;
            up = Vector3.Cross(fwd, right);
        }

        // 원본의 창틀은 마지막 반 초 동안 거의 정지한다. 컷 양쪽을 한 번의 가속으로 잇고
        // 실제 양안 투영에 도달하기 직전에만 감속한다. 헤드셋 렌즈와 머리 추적은 유지한다.
        const float PushStart = -.48f, Peak = 1.02f, HandoffSeconds = .10f;
        internal const float FullScale = 1.30f;
        public struct SeatCue
        {
            bool started;

            // Use the same clock as the aperture, including a late first rendered frame.
            public bool TryStart(float elapsed, AudioClip clip, out int sample)
            {
                sample = 0;
                if (started || elapsed < PushStart || !clip) return false;
                started = true;
                sample = Mathf.RoundToInt((elapsed - PushStart) * clip.frequency);
                return sample < clip.samples;
            }
        }

        public static float MatchWeight(float elapsed)
        {
            // 삼각형 속도 곡선을 적분한다. Peak에서 양쪽의 위치와 속도가 같다.
            const float duration = FullScale - PushStart;
            float t = Mathf.Clamp(elapsed, PushStart, FullScale);
            if (t < Peak)
                return 1f - (t - PushStart) * (t - PushStart) / ((Peak - PushStart) * duration);
            return (FullScale - t) * (FullScale - t) / ((FullScale - Peak) * duration);
        }

        public static float WorldScale(SkirmishSettings s, float aspect, float elapsed)
        {
            float film = Mathf.Tan(s.introScreenDegrees * .5f * Mathf.Deg2Rad) * aspect;
            float shot = Mathf.Tan(s.introVideoFov * .5f * Mathf.Deg2Rad);
            return Mathf.Lerp(1f, Mathf.Clamp01(film / shot), MatchWeight(elapsed));
        }

        public static void Aperture(SkirmishSettings s, float aspect, float elapsed, out Vector4 screen, out Vector4 hole)
        {
            float start = Mathf.Tan(s.introScreenDegrees * .5f * Mathf.Deg2Rad) * aspect;
            float wide = Mathf.Max(start, Mathf.Tan(s.introVideoFov * .5f * Mathf.Deg2Rad));
            // 영상과 3D 화면이 동시에 보이는 모든 프레임에서 창틀의 투영 크기를 일치시킨다.
            float height = Mathf.Lerp(wide, start, MatchWeight(elapsed));
            float width = height / aspect;
            screen = new Vector4(width, height, 1f - Smooth(elapsed / HandoffSeconds), 0f);
            hole = new Vector4(width, height, 0f, 1f);
            if (elapsed <= HandoffSeconds) return;

            float open = Smooth(Mathf.InverseLerp(HandoffSeconds, FullScale, elapsed));
            float rim = Smooth(Mathf.InverseLerp(FullScale, SkirmishSettings.IntroOpen, elapsed));
            float end = Mathf.Max(Mathf.Tan(72f * Mathf.Deg2Rad), wide * 1.1f / aspect);
            hole.x = Mathf.Lerp(width * (1f + .07f * open), end, rim);
            hole.y = Mathf.Lerp(height * (1f + .28f * open), end, rim);
            hole.z = .12f * Smooth((elapsed - HandoffSeconds) / .50f);
            hole.w = 1f - rim;
        }

        Renderer[] cockpit;
        MaterialPropertyBlock props;
        static readonly int Paint = Shader.PropertyToID("_Color");
        public void BindCockpit(Transform root)
        {
            if (root != null) cockpit = root.GetComponentsInChildren<MeshRenderer>(true);
        }

        void ShadeCockpit(float amount)
        {
            if (cockpit == null) return;
            props ??= new MaterialPropertyBlock();
            var shade = Color.Lerp(Color.white, new Color(1.018f, 1.02f, 1.026f), amount);
            foreach (var part in cockpit)
            {
                if (!part || !part.sharedMaterial || !part.sharedMaterial.HasProperty(Paint)) continue;
                part.GetPropertyBlock(props);
                props.SetColor(Paint, part.sharedMaterial.GetColor(Paint) * shade);
                part.SetPropertyBlock(props);
            }
        }

        // 맵 자산을 바꾸지 않고 이 장면의 하늘과 주변광만 보정한다.
        Light fill;
        Light key;
        Material sky, filmSky;
        Color ambientSky, ambientSide, ambientFloor;
        float fog;
        bool lighting;
        float lastWeight;
        static readonly int Tint = Shader.PropertyToID("_Tint");

        void LightScene(float weight)
        {
            if (weight == lastWeight || (!lighting && weight <= 0f)) return;
            lastWeight = weight;
            if (!lighting)
            {
                lighting = true;
                fill = gameObject.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.shadows = LightShadows.None;
                fill.color = new Color(1f, 0.987f, 1f);
                fill.transform.rotation = Quaternion.Euler(68f, settings.mechYaw, 0f);
                key = new GameObject("Intro soft light").AddComponent<Light>();
                key.transform.SetParent(transform, false);
                key.transform.position = settings.IntroSeat + Quaternion.Euler(0f, settings.mechYaw, 0f)
                    * new Vector3(2f, 33f, SkirmishSettings.IntroBossDistance - 14f);
                key.range = 34f;
                key.color = new Color(1f, 0.97f, 0.95f);
                key.shadows = LightShadows.None;
                ambientSky = RenderSettings.ambientSkyColor;
                ambientSide = RenderSettings.ambientEquatorColor;
                ambientFloor = RenderSettings.ambientGroundColor;
                fog = RenderSettings.fogDensity;
                sky = RenderSettings.skybox;
                if (sky && sky.HasProperty(Tint))
                {
                    filmSky = new Material(sky) { hideFlags = HideFlags.DontSave };
                    RenderSettings.skybox = filmSky;
                }
            }
            ShadeCockpit(weight);
            fill.intensity = .032f * weight;
            key.intensity = .15f * weight;
            if (filmSky)
            {
                Color tint = sky.GetColor(Tint);
                filmSky.SetColor(Tint, Color.Lerp(tint, tint * new Color(0.975f, 0.975f, 0.999f), weight));
            }
            RenderSettings.ambientSkyColor = Color.Lerp(ambientSky, ambientSky * new Color(1.10f, 1.07f, 1.08f), weight);
            RenderSettings.ambientEquatorColor = Color.Lerp(ambientSide, ambientSide * new Color(.90f, .89f, .92f), weight);
            RenderSettings.ambientGroundColor = Color.Lerp(ambientFloor, ambientFloor * new Color(.58f, .56f, .60f), weight);
            RenderSettings.fogDensity = Mathf.Lerp(fog, fog * 1.18f, weight);
            if (weight <= 0f)
            {
                if (filmSky && RenderSettings.skybox == filmSky) RenderSettings.skybox = sky;
                if (filmSky) Gone(filmSky);
                Gone(fill);
                Gone(key.gameObject);
                filmSky = sky = null;
                lighting = false;
            }
        }

        void Draw(float clock, Texture frame, Vector3 eye, Camera camera = null, bool compareLive = false)
        {
            float elapsed = clock - settings.IntroHandoff;
            window.Prepare(camera ? camera : Camera.main, material, settings, aspect, elapsed);
            LightScene(Smooth(elapsed + 1f) * (1f - Smooth(Mathf.InverseLerp(.35f, SkirmishSettings.IntroOpen, elapsed))));
            Aperture(settings, aspect, elapsed, out var screen, out var hole);
            if (elapsed < 0f && !cutSeen)
            {
                float dark = Smooth(clock / SkirmishSettings.IntroLead);
                screen.z = frame == null ? 0f : Smooth((clock - SkirmishSettings.IntroLead) / FadeIn);
                Apply(eye, frame, screen, new Vector4(-1f, -1f, 0f, dark), camera);
                Listen(1f - dark);
                return;
            }
            if (!cutSeen && still == null && frame == null) frame = material.GetTexture(MainTexId);
            if (cutOnBlack && settings.introVideoSeconds >= settings.introVideoCut) frame = Texture2D.blackTexture;
            else if (cutSeen) frame = material.GetTexture(MainTexId);
            else if (still != null && settings.introVideoSeconds >= settings.introVideoCut) frame = still;
            cutSeen = true;
            if (frame == null || compareLive) screen.z = 0f;
            Apply(eye, frame, screen, hole, camera);
            Listen(Smooth(elapsed / SkirmishSettings.IntroOpen));
        }

        /// <summary>등장 장면이 아닐 때: 하던 중이었으면 남은 어둠과 화면을 걷고 영상을 멈춘다.</summary>
        void Finish(Vector3 eye, float dt)
        {
            if (running && CinemaStage.Live) { CinemaStage.Live.End(); sound.Stop(); }
            window.Close();
            LightScene(0f);
            if (running)
            {
                if (carriage) carriage.Stop();
                running = false;
                leaving = Mathf.Max(shownScreen.z, shownHole.w);
                if (settings.Exhibition && UnityEngine.XR.XRSettings.isDeviceActive)
                    StartCoroutine(LogWorldView());
            }
            if (leaving > 0f)
            {
                leaving = Mathf.Max(0f, leaving - dt / Leave);
                if (sound != null) sound.volume = cutSeen ? 0f : leaving;
                var screen = shownScreen; screen.z = Mathf.Min(screen.z, leaving);
                var hole = shownHole; hole.w = Mathf.Min(hole.w, leaving);
                Apply(eye, material.GetTexture(MainTexId), screen, hole);
                Listen(1f - leaving);
                if (leaving > 0f) return;
            }
            if (player != null && (played || ended))
            {
                player.Stop();
                played = ended = prepared = false;
                if (!settings.Exhibition) PrepareMovie();
            }
            if (sound != null) sound.volume = 1f;
            Detach();
            shownScreen = shownHole = Vector4.zero;
            Listen(1f);
        }

        // 영상이 걷힌 뒤 한 번만 기록한다. isVisible은 그리기 대상에 들어갔다는 뜻이며 눈별 출력 확인은 별도다.
        System.Collections.IEnumerator LogWorldView()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForEndOfFrame();
            if (running) yield break;
            var cam = Camera.main;
            if (!cam) { Debug.LogWarning("[VRWorld] 전환 뒤 주 카메라 없음"); yield break; }
            int active = 0, visible = 0;
            if (cockpit != null)
                foreach (var r in cockpit)
                    if (r && r.enabled && r.gameObject.activeInHierarchy)
                    {
                        active++;
                        if (r.isVisible) visible++;
                    }
            Debug.Log($"[VRWorld] mode={UnityEngine.XR.XRSettings.stereoRenderingMode} stereo={cam.stereoEnabled} " +
                $"eye={cam.transform.position} forward={cam.transform.forward} mask={cam.cullingMask} " +
                $"cockpit={visible}/{active} introAttached={attached != null} cameras={Camera.allCamerasCount}");
        }

        public void ReturnToTitle()
        {
            if (CinemaStage.Live) { CinemaStage.Live.End(); sound.Stop(); }
            if (carriage) carriage.Stop();
            if (player && (prepared || Preparing || played)) player.Stop();
            played = ended = prepared = Preparing = false;
            settings.introVideoSeconds = 0f;
        }

        public void Detach()
        {
            if (attached != null) attached.RemoveCommandBuffer(overlayPass, overlay);
            attached = null;
        }

        void Apply(Vector3 eye, Texture frame, Vector4 screen, Vector4 hole, Camera camera = null)
        {
            shownScreen = screen;
            shownHole = hole;
            if (screen.z <= 0f && hole.w <= 0f) { Detach(); return; }
            if (camera == null) camera = attached != null ? attached : Camera.main;
            if (camera == null) return;
            var next = PilotScreen.Pass(camera);
            if (camera != attached || overlayPass != next)
            {
                Detach();
                attached = camera;
                overlayPass = next;
                attached.AddCommandBuffer(overlayPass, overlay);
            }
            material.SetTexture(MainTexId, frame);
            material.SetVector(FwdId, fwd);
            material.SetVector(RightId, right);
            material.SetVector(UpId, up);
            material.SetVector(ScreenId, screen);
            material.SetVector(HoleId, hole);
            overlay.Clear();
            overlay.DrawMesh(sphere, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * 32f), material, 0, 0);
        }

        /// <summary>게임 소리의 크기(영상 소리는 따로). 영상을 보는 동안 줄인다.</summary>
        void Listen(float volume)
        {
            if (!Application.isPlaying || !player) return;
            volume = Mathf.Clamp01(volume);
            if (!ducked && volume >= 1f) return;
            AudioListener.volume = volume;
            ducked = volume < 1f;
        }

        static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

        public void Close()
        {
            if (CinemaStage.Live) { CinemaStage.Live.End(); if (sound) sound.Stop(); }
            if (carriage) carriage.Stop();
            window.Close();
            LightScene(0f);
            Detach();
            if (ducked) { AudioListener.volume = 1f; ducked = false; }
        }

        void OnDisable() => Close();

        void OnDestroy()
        {
            if (material != null) Gone(material);
            overlay?.Release();
            if (still != null) Gone(still);
        }
    }
}
