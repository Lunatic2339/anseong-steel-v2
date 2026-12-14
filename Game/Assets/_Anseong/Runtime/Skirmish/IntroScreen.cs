using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 등장 영상(윤주, 2026-12-14)을 헤드셋 안에서 보여 주고, 영상의 마지막 컷에서 그 화면을 실제 세상으로 연다.
    ///
    /// 보는 사람이 겪는 차례(등장 장면의 시간. 1차 영상 64초 기준):
    /// 1. 0~1초(IntroLead): 세상이 어두워지고 게임 소리가 줄어든다.
    /// 2. 1초~: 어둠 속 정면(보스 쪽, 조금 아래)에 큰 화면(가로 introScreenDegrees)이 켜지고 영상이 나온다. 소리는 영상 소리만 난다.
    /// 3. 넘기는 시각(introVideoCut, 1차 58초): 영상이 조종석 창틀 너머로 보스가 걸어오는 장면(우리 조종석 시안 C, 가로 약 110도)일 때다.
    ///    0.25초에 걸쳐 화면이 영상에서 지금 게임을 같은 구도로 그린 그림(눈 자리에서 세로 introVideoFov, 조종석 포함)으로 바뀐다.
    ///    보스도 영상처럼 멀리서 걸어오고 있다(SkirmishSession.Intro가 보이는 자리를 정한다). 영상 장면에 없는 우리 팔(HideInView, 그림자는 남긴다)과 화면 표시는 그리지 않는다.
    ///    이 뒤의 영상은 보여 주지 않고, 영상 소리는 1.5초에 걸쳐 줄여 끝낸다.
    /// 4. 0.3초 뒤 화면이 1.5초에 걸쳐 다가와 커진다. 다 커지면 화면의 시야가 그림의 시야와 같아져, 화면 속 조종석·보스·맵이 뒤의 실제 세상과 정확히 겹친다.
    /// 5. 그때 화면이 0.5초에 걸쳐 녹아 실제 세상(두 눈, 팔)이 드러나고, 둘레의 어둠이 넓어지며 걷힌다. 게임 소리가 돌아온다.
    /// 6. 넘기고 4.5초 뒤(IntroOpen + IntroTail) 보스전이 시작된다. 보스는 그 조금 전에 보스전 자리에 서 있다(규칙은 SkirmishSession.Intro).
    ///
    /// 화면과 창과 어둠은 머리를 둘러싼 공 하나의 안쪽 면에 셰이더(Anseong/IntroScreen)로 그린다. 방향만으로 정하므로 머리를 돌려도 화면은 세상에 붙어 있고,
    /// 게임이 시야를 돌리지 않는다. 깊이를 보지 않고 모든 것 위에 그린다(조종석, 팔, 화면 표시도 가린다).
    /// 영상 파일은 StreamingAssets/(introVideo). 파일이 없거나 열지 못하면 settings.introVideoSeconds가 0으로 남아 예전처럼 보스가 걸어온다.
    /// </summary>
    public class IntroScreen : MonoBehaviour
    {
        const float Radius = 16f;          // 공의 반지름(m). 보스(22m)보다 가깝게 두어, 창 속의 보스가 창틀보다 뒤에 보이게 한다.
        const float LookHeight = 25f;      // 화면 가운데가 보는 보스의 높이(m). 스토리보드 15번 카메라가 본 높이(Tools/storyboard-shots.txt).
        const float FadeIn = 0.5f;         // 영상 화면이 켜지는 시간(초)
        const float Cross = 0.25f;         // 넘길 때 영상에서 게임 그림으로 바뀌는 시간
        const float SoundOut = 1.5f;       // 넘긴 뒤 영상 소리를 줄여 끝내는 시간
        const float Hold = 0.55f;          // 넘긴 뒤 화면이 그 크기 그대로인 시간(바뀌는 시간 포함)
        const float Zoom = 1.5f;           // 화면이 다가와 그림과 세상이 겹치는 크기가 되기까지
        const float Melt = 0.5f;           // 겹친 뒤 화면이 녹아 실제 세상이 드러나는 시간
        const float OpenFrom = 0.2f;       // 겹치고 이만큼 뒤부터 둘레의 창이 넓어진다
        const float Open = 1.6f;           // 창이 넓어지는 시간
        const float Grow = 4f;             // 창이 넓어지는 배수(탄젠트)
        const float ClearFrom = 0.7f;      // 겹치고 이만큼 뒤부터 둘레의 어둠이 걷힌다
        const float Clear = 1.2f;          // 어둠이 걷히는 시간
        const float Leave = 0.5f;          // 등장 장면이 중간에 끝났을 때(운영자가 넘김, 다시 시작) 어둠이 걷히는 시간
        const float Sync = 0.5f;           // 영상이 등장 장면의 시간과 이만큼(초) 어긋나면 맞춘다

        static readonly int MainTexId = Shader.PropertyToID("_MainTex"), FwdId = Shader.PropertyToID("_Fwd"),
            RightId = Shader.PropertyToID("_Right"), UpId = Shader.PropertyToID("_Up"),
            ScreenId = Shader.PropertyToID("_Screen"), HoleId = Shader.PropertyToID("_Hole"), LiveTexId = Shader.PropertyToID("_LiveTex");

        SkirmishSettings settings;
        VideoPlayer player;
        AudioSource sound;
        MeshRenderer sphere;
        Material material;
        Camera view;                // 마지막 컷부터 화면에 그릴 그림을 찍는 카메라(직접 부를 때만 그린다)
        RenderTexture viewImage;
        bool wantView;
        Transform[] hideRoots;      // 마지막 컷의 그림에서 뺄 것(우리 로봇)
        readonly List<Renderer> hiding = new List<Renderer>();
        readonly List<UnityEngine.Rendering.ShadowCastingMode> hidingModes = new List<UnityEngine.Rendering.ShadowCastingMode>();
        bool prepared, played, running, ended, cutSeen, ducked;
        float cutAt, aspect = 9f / 16f, frameRate = 24f, leaving;
        Vector4 shownScreen, shownHole;     // 마지막으로 그린 화면과 창(중간에 끝날 때 여기서부터 걷는다)
        Vector3 fwd = Vector3.forward, right = Vector3.right, up = Vector3.up;

        /// <summary>영상이 열려 있다(길이를 안다).</summary>
        public bool Ready => prepared;
        /// <summary>마지막 컷을 지나 화면에 지금 게임을 그리고 있다.</summary>
        public bool Opened => running && cutSeen;
        /// <summary>이번 화면에 게임 그림이 필요하다(RenderView를 불러야 한다).</summary>
        public bool WantsView => wantView;
        /// <summary>넘길 때부터 화면에 띄우는 게임 그림(확인용).</summary>
        public RenderTexture ViewImage => viewImage;

        public static string PathOf(SkirmishSettings s) => Path.Combine(Application.streamingAssetsPath, s.introVideo);

        /// <summary>게임: 앞 장면이 켜진 판이고 영상 파일이 있으면 화면을 만들고 영상을 미리 연다. 다 열리면 settings.introVideoSeconds를 채운다.</summary>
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
            // 공 모양만 빌려 온다(충돌체는 없다). 크기는 공에만 준다(아래 카메라는 크기를 받지 않게 따로 둔다).
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var ball = new GameObject("Sphere");
            ball.transform.SetParent(root.transform, false);
            ball.transform.localScale = Vector3.one * (Radius * 2f);
            ball.AddComponent<MeshFilter>().sharedMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            Gone(primitive);
            intro.material = new Material(shader) { name = "Intro screen", hideFlags = HideFlags.DontSave };
            intro.sphere = ball.AddComponent<MeshRenderer>();
            intro.sphere.sharedMaterial = intro.material;
            intro.sphere.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            intro.sphere.receiveShadows = false;
            intro.sphere.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            intro.sphere.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            intro.sphere.allowOcclusionWhenDynamic = false;
            intro.sphere.enabled = false;
            // 마지막 컷의 그림: 영상과 같은 16:9. 스스로 그리지 않고 RenderView에서만 그린다.
            intro.viewImage = new RenderTexture(2048, 1152, 24) { name = "Intro view", antiAliasing = 2, hideFlags = HideFlags.DontSave };
            var eye = new GameObject("Intro view");
            eye.transform.SetParent(root.transform, false);
            intro.view = eye.AddComponent<Camera>();
            intro.view.enabled = false;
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
            player.Prepare();
        }

        void OnPrepared(VideoPlayer p)
        {
            prepared = true;
            frameRate = p.frameRate > 0f ? p.frameRate : 24f;
            if (p.width > 0 && p.height > 0) aspect = (float)p.height / p.width;
            double length = p.length > 0.0 ? p.length : p.frameCount / (double)frameRate;
            if (settings.introVideoSeconds <= 0f)
            {
                settings.introVideoSeconds = (float)length;
                Debug.Log($"[Intro] 등장 영상을 열었다: {p.width}x{p.height}, {frameRate:F2}fps, {length:F2}초. 마지막 컷 {settings.introVideoCut:F3}초에서 실제 세상으로 연다.");
                if (settings.introVideoCut >= length) Debug.LogWarning($"[Intro] 마지막 컷({settings.introVideoCut:F3}초)이 영상 길이({length:F2}초)보다 뒤다. 영상이 끝날 때 연다.");
            }
        }

        void OnError(VideoPlayer p, string message)
        {
            Debug.LogWarning($"[Intro] 등장 영상을 틀지 못했다: {message}");
            // 아직 등장 장면이 시작되지 않았으면 보스가 걸어오는 등장으로 돌린다.
            if (!running) settings.introVideoSeconds = 0f;
        }

        /// <summary>
        /// 매 화면마다 부른다(SkirmishServer.Present). eye는 지금 눈(카메라)의 자리. 조종사 자리(P1)에서만 보인다.
        /// 등장 장면의 시간(stageTimer)을 따라 영상을 틀고 화면을 그린다. 멈춘 동안(paused)에는 영상도 멈춘다.
        /// </summary>
        public void Show(SkirmishState st, SkirmishSettings s, Vector3 eye, bool pilot, bool paused)
        {
            settings = s;
            bool active = pilot && st.phase == SkirmishPhase.Fighting && st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f;
            if (!active) { Finish(eye, Time.unscaledDeltaTime); return; }
            if (!running) Run(s, eye);
            float clock = st.stageTimer;
            float want = clock - SkirmishSettings.IntroLead;
            if (player != null && prepared && !ended)
            {
                if (paused) { if (player.isPlaying) player.Pause(); }
                else if (want >= 0f && !player.isPlaying)
                {
                    if (Mathf.Abs((float)player.time - want) > Sync) player.time = want;
                    player.Play();
                    played = true;
                }
                else if (player.isPlaying && !cutSeen && Mathf.Abs((float)player.time - want) > Sync) player.time = want;
            }
            bool rolling = player != null && played && !ended;
            float videoTime = rolling ? (float)player.time : want;
            Texture frame = player != null && player.isPrepared && rolling ? player.texture : null;
            Draw(clock, videoTime, frame, eye);
            // 넘긴 뒤의 영상은 보여 주지 않는다: 소리를 줄여 끝내고 멈춘다(바뀌는 동안의 장면만 쓴다).
            if (cutSeen && player != null && played && !ended)
            {
                float fade = 1f - Smooth((clock - cutAt) / SoundOut);
                if (sound != null) sound.volume = fade;
                if (fade <= 0f && player.isPlaying) player.Pause();
            }
            if (wantView) RenderView(Camera.main, eye);
        }

        /// <summary>사진 찍기: 영상 대신 그림 한 장(frame)을 그 영상 시각(videoTime)의 화면으로 놓는다. 마지막 컷 뒤면(WantsView) RenderView도 부른다.</summary>
        public void Preview(SkirmishSettings s, Vector3 eye, float videoTime, Texture frame)
        {
            settings = s;
            if (!running) Run(s, eye);
            if (frame != null && frame.width > 0) aspect = (float)frame.height / frame.width;
            Draw(SkirmishSettings.IntroLead + videoTime, videoTime, frame, eye);
        }

        /// <summary>등장 장면이 시작될 때: 화면을 보스 쪽(스토리보드 15번 카메라가 본 곳)에 세운다.</summary>
        void Run(SkirmishSettings s, Vector3 eye)
        {
            running = true; ended = false; played = false; cutSeen = false; leaving = 0f;
            var target = s.grunts != null && s.grunts.Length > 0
                ? s.grunts[0].start + Vector3.up * LookHeight
                : eye + Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.forward;
            fwd = (target - eye).normalized;
            right = Vector3.Cross(Vector3.up, fwd).normalized;
            up = Vector3.Cross(fwd, right);
        }

        void Draw(float clock, float videoTime, Texture frame, Vector3 eye)
        {
            float cut = settings.introVideoCut;
            // 마지막 컷: 지금 나온 영상 장면이 컷 뒤의 것이면 연다. 영상이 끝났거나 멈춰 늦어지면 그때 연다.
            if (!cutSeen && (videoTime >= cut - 0.5f / frameRate || ended || clock - SkirmishSettings.IntroLead >= cut + 1f))
            {
                cutSeen = true;
                cutAt = clock;
            }
            float halfW = Mathf.Tan(settings.introScreenDegrees * 0.5f * Mathf.Deg2Rad), halfH = halfW * aspect;
            float dark, screenAlpha, listen, mix = 0f;
            var hole = new Vector4(-1f, -1f, 0f, 0f);
            wantView = false;
            if (!cutSeen)
            {
                dark = Smooth(clock / SkirmishSettings.IntroLead);
                screenAlpha = frame != null && videoTime > 0f ? Smooth(videoTime / FadeIn) : 0f;
                listen = 1f - dark;
            }
            else
            {
                // 화면에는 지금 게임을 넘기는 장면과 같은 구도로 그린 그림. 화면이 그 그림의 시야(세로 introVideoFov) 크기까지 커지면 세상과 겹친다.
                float u = clock - cutAt;
                mix = Smooth(u / Cross);
                float fitH = Mathf.Tan(settings.introVideoFov * 0.5f * Mathf.Deg2Rad), fitW = fitH * viewImage.width / viewImage.height;
                float z = Smooth((u - Hold) / Zoom);
                halfW = Mathf.Lerp(halfW, fitW, z);
                halfH = Mathf.Lerp(halfH, fitH, z);
                float since = u - Hold - Zoom;      // 겹친 뒤
                screenAlpha = 1f - Smooth(since / Melt);
                if (mix >= 1f) frame = null;
                wantView = screenAlpha > 0f;
                if (since >= 0f)
                {
                    float g = Smooth((since - OpenFrom) / Open);
                    float scale = Mathf.Lerp(1f, Grow, g);
                    hole = new Vector4(fitW * scale, fitH * scale, fitW * 0.3f * g, 0f);
                }
                dark = 1f - Smooth((since - ClearFrom) / Clear);
                listen = Smooth(since / (ClearFrom + Clear));
            }
            hole.w = dark;
            material.SetTexture(LiveTexId, cutSeen ? viewImage : null);
            Apply(eye, frame, new Vector4(halfW, halfH, screenAlpha, mix), hole);
            Listen(listen);
        }

        /// <summary>넘기는 그림에서 뺄 것(우리 로봇의 팔). 그 아래 그림은 그림자만 남긴다.</summary>
        public void HideInView(params Transform[] roots) => hideRoots = roots;

        /// <summary>
        /// 넘길 때부터 화면에 띄울 그림을 그린다: 지금 눈 자리에서 화면 가운데를 보고, 넘기는 장면과 같은 세로 시야로.
        /// like는 게임 카메라(하늘, 안개, 보이는 층, 후처리를 그대로 따른다). 조종석은 그리고, 우리 팔(HideInView)과 이 화면 자체는 그리지 않는다.
        /// </summary>
        public void RenderView(Camera like, Vector3 eye)
        {
            if (view == null || viewImage == null) return;
            if (like != null) view.CopyFrom(like);
            view.enabled = false;
            // 게임 카메라와 같은 후처리(맵의 색 보정)를 붙인다. 화면 속 그림과 녹은 뒤의 세상이 같은 색이 된다.
            SkirmishMapLoader.CopyPost(like, view);
            view.targetTexture = viewImage;
            view.stereoTargetEye = StereoTargetEyeMask.None;
            view.fieldOfView = settings.introVideoFov;
            view.aspect = (float)viewImage.width / viewImage.height;
            view.nearClipPlane = like != null ? like.nearClipPlane : 0.05f;
            view.farClipPlane = Mathf.Max(like != null ? like.farClipPlane : 0f, 3000f);
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(fwd, up));
            bool shown = sphere.enabled;
            sphere.enabled = false;
            hiding.Clear(); hidingModes.Clear();
            if (hideRoots != null)
                foreach (var root in hideRoots)
                {
                    if (root == null) continue;
                    foreach (var r in root.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled || hiding.Contains(r)) continue;
                        hiding.Add(r); hidingModes.Add(r.shadowCastingMode);
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    }
                }
            view.Render();
            for (int i = 0; i < hiding.Count; i++) if (hiding[i] != null) hiding[i].shadowCastingMode = hidingModes[i];
            sphere.enabled = shown;
        }

        /// <summary>등장 장면이 아닐 때: 하던 중이었으면 남은 어둠과 화면을 걷고 영상을 멈춘다.</summary>
        void Finish(Vector3 eye, float dt)
        {
            if (running)
            {
                running = false;
                leaving = Mathf.Max(shownScreen.z, shownHole.w);
            }
            if (leaving > 0f)
            {
                leaving = Mathf.Max(0f, leaving - dt / Leave);
                if (sound != null) sound.volume = leaving;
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
                // 다음 판을 위해 처음으로 되감아 다시 열어 둔다.
                player.Prepare();
            }
            if (sound != null) sound.volume = 1f;
            wantView = false;
            if (sphere != null && sphere.enabled) sphere.enabled = false;
            shownScreen = shownHole = Vector4.zero;
            Listen(1f);
        }

        void Apply(Vector3 eye, Texture frame, Vector4 screen, Vector4 hole)
        {
            transform.SetPositionAndRotation(eye, Quaternion.identity);
            material.SetTexture(MainTexId, frame);
            material.SetVector(FwdId, fwd);
            material.SetVector(RightId, right);
            material.SetVector(UpId, up);
            material.SetVector(ScreenId, screen);
            material.SetVector(HoleId, hole);
            shownScreen = screen;
            shownHole = hole;
            bool visible = screen.z > 0.001f || hole.w > 0.001f;
            if (sphere.enabled != visible) sphere.enabled = visible;
        }

        /// <summary>게임 소리의 크기(영상 소리는 따로). 영상을 보는 동안 줄인다.</summary>
        void Listen(float volume)
        {
            if (!Application.isPlaying) return;
            volume = Mathf.Clamp01(volume);
            if (!ducked && volume >= 1f) return;
            AudioListener.volume = volume;
            ducked = volume < 1f;
        }

        static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

        void OnDisable()
        {
            if (ducked) { AudioListener.volume = 1f; ducked = false; }
        }

        void OnDestroy()
        {
            if (material != null) Gone(material);
            if (viewImage != null) { viewImage.Release(); Gone(viewImage); }
        }
    }
}
