using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        /// <summary>
        /// 등장 영상에서 게임으로 넘어가는 순간을 조종사 눈(헤드셋처럼 넓게)으로 찍는다. 맵 위 보스전을 앞 장면을 켠 채 만들고(장면 파일은 저장하지 않는다),
        /// 등장 장면을 영상 시각 INTRO_FROM초부터 끝까지 1초 24장으로 찍어 Logs/IntroCapture/frames에 둔다.
        /// 영상은 틀 수 없으니 ffmpeg로 뽑은 장면 그림을 화면에 넣는다: INTRO_FRAMES 폴더의 f_0001.png부터(INTRO_FROM초부터 1초 24장).
        /// INTRO_LENGTH는 영상 길이(초). INTRO_STILL에 그림 하나와 INTRO_STILL_TIME을 주면 영상을 보는 중의 사진(still.png)도 찍는다.
        /// 넘기는 순간 화면에 띄운 게임 그림을 match-game.png로 남긴다(영상의 같은 시각 장면과 견줘 본다).
        /// INTRO_STEREO=1이면 렌즈 두 개를 나란히 찍는다. 실제 기기 보정과 별개인 검토용 영상이다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureIntroTransition
        /// </summary>
        public static void CaptureIntroTransition()
        {
            try
            {
                float Env(string name, float fallback) =>
                    float.TryParse(System.Environment.GetEnvironmentVariable(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
                string framesDir = System.Environment.GetEnvironmentVariable("INTRO_FRAMES");
                float from = Env("INTRO_FROM", 56f), length = Env("INTRO_LENGTH", 1393f / 24f), fps = 24f, after = Env("INTRO_AFTER", 2.5f);
                string stillPath = System.Environment.GetEnvironmentVariable("INTRO_STILL");
                float stillTime = Env("INTRO_STILL_TIME", 30f);

                var settings = SkirmishSettings.BossAct1OnMap();
                settings.intro = true;
                settings.singlePlayer = true;
                settings.introVideoSeconds = length;
                Build(settings, true, out var view, out var camera);
                OpenMapForCapture(camera);
                var session = new SkirmishSession(settings) { Solo = true };
                session.SetReady(true, true);
                var facing = Quaternion.Euler(0f, settings.mechYaw, 0f);
                string folder = System.Environment.GetEnvironmentVariable("INTRO_OUTPUT") == null
                    ? "Logs/IntroCapture" : "Logs/Match58/" + Path.GetFileName(System.Environment.GetEnvironmentVariable("INTRO_OUTPUT"));
                string frameFolder = $"{folder}/frames";
                Directory.CreateDirectory(frameFolder);
                bool stereo = System.Environment.GetEnvironmentVariable("INTRO_STEREO") == "1";
                const int lensSize = 960;
                int W = stereo ? 1440 : 1280, H = stereo ? 1440 : 720;
                var target = new RenderTexture(W, H, 24) { antiAliasing = 4 };
                var image = new Texture2D(stereo ? lensSize * 2 : W, stereo ? lensSize : H, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                Material lens = null;
                RenderTexture warped = null;
                if (stereo)
                {
                    camera.aspect = 1f;
                    lens = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Anseong/Editor/IntroLensPreview.shader"));
                    warped = new RenderTexture(lensSize, lensSize, 0);
                }
                var localInput = Object.FindAnyObjectByType<SkirmishLocalInput>();
                var bossHud = Object.FindAnyObjectByType<BossFightHud>();
                var mechArms = Object.FindAnyObjectByType<SkirmishMechArms>();
                var skins = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var intro = IntroScreen.BuildForPreview(settings);
                if (intro == null) throw new System.Exception("화면 셰이더를 찾지 못함");
                bool matched = false;
                intro.BindCockpit(localInput.CockpitRoot);

                var aim = Vector3.forward;
                void Tick()
                {
                    var mech = default(MechInput);
                    mech.aim = facing * Vector3.forward;
                    session.SetMech(mech);
                    session.SetGunner(default);
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                }
                Vector3 Eye() => session.State.mech + facing * LastMechEye;
                void Render(string path, Vector3 eye, Vector3 lookAt, float fov, bool filmOnly = false)
                {
                    localInput.PlaceCockpit(Eye(), true);
                    if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                    camera.fieldOfView = fov;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    if (bossHud != null) { bossHud.Aim = lookAt - eye; bossHud.Show(session.State, settings, SkirmishSeat.Mech, true, false, "", 1f / fps); }
                    // 창 없는 Unity에서는 스킨이 다시 계산되지 않는다. 찍는 동안만 지금 자세를 굳은 메시로 바꿔 그린다.
                    var frozen = new List<GameObject>();
                    foreach (var skin in skins)
                    {
                        if (filmOnly) break;
                        if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
                        var mesh = new Mesh();
                        skin.BakeMesh(mesh, true);
                        var copy = new GameObject("Frozen");
                        copy.transform.SetParent(skin.transform, false);
                        copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var copyRenderer = copy.AddComponent<MeshRenderer>();
                        copyRenderer.sharedMaterials = skin.sharedMaterials;
                        copyRenderer.shadowCastingMode = skin.shadowCastingMode;
                        skin.enabled = false;
                        frozen.Add(copy);
                    }
                    // 실제 게임 카메라에서 영상과 검은 여백을 뺀 순수 3D 결과를 따로 남긴다.
                    if (!stereo && !matched && intro.Opened)
                    {
                        intro.Detach();
                        camera.fieldOfView = settings.introVideoFov;
                        camera.Render();
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                        image.Apply();
                        File.WriteAllBytes($"{folder}/match-game.png", image.EncodeToPNG());
                        camera.fieldOfView = fov;
                        intro.Preview(settings, Eye(), settings.introVideoCut, null, camera);
                    }
                    int originalMask = camera.cullingMask;
                    // 영상만 보이는 동안은 두 눈의 방향이 같아 한 번만 그린다. 창이 열리기 전부터 양안 시점을 분리한다.
                    if (filmOnly) camera.cullingMask = 0;
                    for (int side = 0; side < (stereo ? 2 : 1); side++)
                    {
                        if (side == 0 || !filmOnly)
                        {
                            if (stereo && !filmOnly)
                                camera.transform.position = eye + camera.transform.right * (side == 0 ? -0.032f : 0.032f);
                            camera.Render();
                            if (stereo)
                            {
                                bool previous = GL.sRGBWrite;
                                GL.sRGBWrite = warped.sRGB;
                                Graphics.Blit(target, warped, lens);
                                GL.sRGBWrite = previous;
                            }
                        }
                        RenderTexture.active = stereo ? warped : target;
                        image.ReadPixels(new Rect(0, 0, RenderTexture.active.width, RenderTexture.active.height), side * lensSize, 0, false);
                    }
                    camera.transform.position = eye;
                    camera.cullingMask = originalMask;
                    foreach (var copy in frozen)
                    {
                        copy.transform.parent.GetComponent<SkinnedMeshRenderer>().enabled = true;
                        Object.DestroyImmediate(copy.GetComponent<MeshFilter>().sharedMesh);
                        Object.DestroyImmediate(copy);
                    }
                    File.WriteAllBytes(path, image.EncodeToPNG());
                }
                Texture2D Load(string path)
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                    var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    t.LoadImage(File.ReadAllBytes(path));
                    return t;
                }

                // 준비와 자폭 드론은 넘기고 등장 장면으로 간다.
                session.Tick(0.02f);
                for (int i = 0; i < 4 && session.State.stage != SceneStage.Entrance; i++) session.SkipStage();
                if (session.State.stage != SceneStage.Entrance) throw new System.Exception($"등장 장면에 닿지 못함: {session.State.stage}");

                // 원본 영상 바깥까지 보이도록 넓게 찍고 비교용 한 장만 촬영 화각으로 남긴다.
                float Wide = Env("INTRO_WIDE", stereo ? 116f : 100f);
                var still = Load(stillPath);
                float lead = SkirmishSettings.IntroLead;
                if (still != null)
                {
                    while (session.State.stageTimer < lead + stillTime && session.State.stage == SceneStage.Entrance) Tick();
                    intro.Preview(settings, Eye(), stillTime, still, camera);
                    Render($"{folder}/still.png", Eye(), Eye() + settings.IntroDirection * 1000f, Wide);
                }
                // 게임처럼 화면 표시도 매 틱 돌린다(등장 장면 첫머리의 자막이 제때 사라지게).
                while (session.State.stageTimer < lead + from && session.State.stage == SceneStage.Entrance)
                {
                    Tick();
                    if (bossHud != null) bossHud.Show(session.State, settings, SkirmishSeat.Mech, true, false, "", 0.02f);
                }

                // 영상 시각 from부터 끝(+보스전이 시작된 뒤 조금)까지 1초 24장.
                float end = settings.IntroHandoff - lead + SkirmishSettings.IntroOpen + SkirmishSettings.IntroTail + after;
                int count = Mathf.CeilToInt((end - from) * fps);
                Texture2D frameTex = null;
                int loaded = -1, written = 0;
                bool fightLogged = false;
                for (int k = 0; k < count; k++)
                {
                    float videoTime = from + k / fps;
                    float clock = lead + videoTime;
                    while (session.State.stageTimer < clock && session.State.stage == SceneStage.Entrance) Tick();
                    if (session.State.stage != SceneStage.Entrance)
                    {
                        if (!fightLogged) { Debug.Log($"{LogPrefix} INTRO_FIGHT 보스전 시작: 영상 {videoTime:F2}초, 보스 {session.State.gruntStep} @ {session.State.gruntPosition}"); fightLogged = true; }
                        Tick(); Tick();
                    }
                    int index = Mathf.FloorToInt((videoTime - from) * fps + 0.001f) + 1;
                    if (index != loaded && framesDir != null)
                    {
                        var next = Load($"{framesDir}/f_{index:0000}.png");
                        if (next != null) { if (frameTex != null) Object.DestroyImmediate(frameTex); frameTex = next; loaded = index; }
                    }
                    if (session.State.stage == SceneStage.Entrance) intro.Preview(settings, Eye(), videoTime, videoTime < length ? frameTex : null, camera);
                    else intro.gameObject.SetActive(false);
                    Render($"{frameFolder}/f_{k + 1:0000}.png", Eye(), Eye() + settings.IntroDirection * 1000f, Wide,
                        stereo && videoTime < settings.introVideoCut);
                    written++;
                    // 넘기는 순간: 화면에 띄운 게임 그림을 남긴다.
                    if (!matched && intro.Opened)
                    {
                        var motion = Object.FindAnyObjectByType<BossMotion>();
                        var rig = motion != null ? motion.GetComponentInChildren<Animator>() : null;
                        if (rig != null && rig.isHuman)
                        {
                            var inverse = Quaternion.Inverse(facing);
                            Vector3 Relative(Vector3 p) => inverse * (p - session.State.gruntPosition);
                            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                            {
                                if (i >= (int)HumanBodyBones.LeftThumbProximal && i <= (int)HumanBodyBones.RightLittleDistal) continue;
                                var bone = rig.GetBoneTransform((HumanBodyBones)i);
                                if (!bone) continue;
                                Debug.Log($"CUT58 {(HumanBodyBones)i} {Relative(bone.position):F3} rot {(inverse * bone.rotation):F4} screen {camera.WorldToViewportPoint(bone.position):F4}");
                            }
                            motion.BladeNow(out var hilt, out var tip);
                            Debug.Log($"CUT58 eye {Relative(Eye())} sword {Relative(hilt)} -> {Relative(tip)}");
                        }
                        Debug.Log($"{LogPrefix} INTRO_MATCH 넘김 {videoTime:F3}초 보스 {session.State.gruntStep} 보이는 거리 {Vector3.Distance(session.State.gruntPosition, session.State.mech):F1} 동작 {(motion != null ? motion.Shown : "?")}");
                        matched = true;
                    }
                }
                intro.Close();
                Object.DestroyImmediate(intro.gameObject);
                Debug.Log($"{LogPrefix} INTRO_FRAMES {written}장 영상 {from:F2}초부터, 보스 {session.State.gruntStep} 단계 {session.State.stage}");

                RenderTexture.active = null;
                camera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);
                if (warped != null) { warped.Release(); Object.DestroyImmediate(warped); }
                if (lens != null) Object.DestroyImmediate(lens);
                if (frameTex != null) Object.DestroyImmediate(frameTex);
                Object.DestroyImmediate(image);
                Debug.Log($"{LogPrefix} INTRO_CAPTURE_OK {folder}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 넘기는 장면(영상 58초, 조종석 창틀 너머의 보스)과 견줄 보스 자세 후보를 같은 카메라(조종사 눈, 세로 77.5도, 보스 가슴 쪽)로 한 장씩 찍는다.
        /// 보스는 INTRO_POSE_DISTANCE(기본 32m) 앞에서 로봇을 본다. 우리 로봇은 그림자만, 조종석은 그린다. Logs/IntroCapture/poses/NN-동작-시점.png
        /// INTRO_POSES에 "동작@시점,동작@시점"을 주면 그것만 찍는다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureIntroPoses
        /// </summary>
        public static void CaptureIntroPoses()
        {
            try
            {
                var inv = CultureInfo.InvariantCulture;
                float distance = float.TryParse(System.Environment.GetEnvironmentVariable("INTRO_POSE_DISTANCE"), NumberStyles.Float, inv, out var dd) ? dd : 32f;
                string list = System.Environment.GetEnvironmentVariable("INTRO_POSES");
                if (string.IsNullOrEmpty(list))
                    list = "MS_stance_low@0.225,MS_stance_low@0.4,MS_stance_low@0.6,AC_stance_high@0.5,GS_blocking_1@0.95," +
                           "GS_walk_1@0.25,GS_walk_1@0.75,GS_walk_2@0.25,GS_walk_2@0.75,KM_walk_heavy@0.25," +
                           "KM_walk_heavy@0.75,GS_idle_2@0.3,GS_idle_3@0.3,GS_idle_4@0.3,GS_idle_5@0.3," +
                           "GS_strafe_1@0.3,GS_crouching_1@0.5,GS_run_1@0.3,ST_1@0.05,ST_4@0.05";
                var settings = SkirmishSettings.BossAct1OnMap();
                Build(settings, true, out var view, out var camera);
                OpenMapForCapture(camera);
                var session = new SkirmishSession(settings) { Solo = true };
                session.SetReady(true, true);
                for (int i = 0; i < 200 && session.State.gruntIndex < 0; i++) { session.Tick(0.02f); view.Show(session, Vector3.forward, 0f); }
                view.Show(session, Vector3.forward, 0f);
                var facing = Quaternion.Euler(0f, settings.mechYaw, 0f);
                var eye = session.State.mech + facing * LastMechEye;
                Object.FindAnyObjectByType<SkirmishLocalInput>().PlaceCockpit(eye, true);
                // 우리 로봇은 그림자만 남긴다(넘기는 장면에는 팔이 없다). 화면 표시는 끈다.
                foreach (var r in view.Mech.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                var arms = Object.FindAnyObjectByType<SkirmishMechArms>();
                if (arms != null) foreach (var r in arms.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                var hud = Object.FindAnyObjectByType<BossFightHud>();
                if (hud != null) foreach (var c in hud.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
                var boss = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "Boss (보스)");
                var at = session.State.mech + facing * new Vector3(0f, 0f, distance);
                var screenAt = settings.grunts[0].start + Vector3.up * 25f;
                string folder = "Logs/IntroCapture/poses";
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                int n = 0;
                foreach (var item in list.Split(','))
                {
                    var parts = item.Trim().Split('@');
                    string clip = parts[0];
                    float t = parts.Length > 1 ? float.Parse(parts[1], inv) : 0.3f;
                    boss.SetPositionAndRotation(at, Quaternion.Euler(0f, settings.mechYaw + 180f, 0f));
                    bool posed = PoseBoss(boss, BossMotionImport.Folder + clip + ".fbx", t);
                    PlaceBossSword(boss);
                    n++;
                    CinematicShot(camera, $"{folder}/{n:00}-{clip}-{t:0.00}.png", 960, 540, eye, screenAt, 77.5f);
                    Debug.Log($"{LogPrefix} INTRO_POSE {n:00} {clip}@{t:0.00} posed={posed}");
                }
                Debug.Log($"{LogPrefix} INTRO_POSES_OK {n}장 {distance}m");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
