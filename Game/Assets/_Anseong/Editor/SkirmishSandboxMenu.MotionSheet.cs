using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        /// <summary>
        /// 받아 둔 보스 동작을 전부, 게임에서 쓰는 보스 모델(제 재질, 키 35, 대검 모델)에 입혀 동작마다 여덟 장면씩 찍는다.
        /// 어떤 동작이 있고 각 동작이 실제로 어떤 모양인지 한눈에 보려는 것이다(읽기만 한다. 장면과 설정은 바꾸지 않는다).
        /// 몸이 앞으로 가는 동작은 카메라가 따라가서 늘 가운데에 보인다.
        /// 환경 변수 BOSS_MOTION_FILTER(쉼표로 여러 개)로 동작을 고를 수 있다.
        /// BOSS_FOOT_LOCK=1 이면 게임에서 보이는 대로 찍는다: 몸통을 제자리에 두고(게임은 동작의 이동을 쓰지 않는다) 발 고정(BossFootLock)을 켠다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureBossMotionSheets  →  Logs/BossMotions/clips/동작이름.png
        /// </summary>
        public static void CaptureBossMotionSheets() => BossMotionShots(false);

        /// <summary>
        /// 같은 것을 영상용으로: 동작마다 1초에 24장씩, 앞에서 본 것(왼쪽)과 옆에서 본 것(오른쪽)을 한 장에 붙여 찍는다.
        /// 영상으로 묶는 것은 Tools/boss-motion-video.py 가 한다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureBossMotionVideo  →  Logs/BossMotions/frames/동작이름/0000.jpg
        /// </summary>
        public static void CaptureBossMotionVideo() => BossMotionShots(true);

        static void BossMotionShots(bool video)
        {
            const float Height = 35f, Rate = 24f;
            int cell = video ? 480 : 320;
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f);

                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(BossModel);
                var boss = Object.Instantiate(asset);
                UseBuiltInMaterials(boss);
                if (!MeasureHeight(boss, out float min, out float max)) throw new System.Exception("보스 모델의 높이를 잴 수 없음");
                float scale = Height / (max - min);
                boss.transform.localScale = Vector3.one * scale;
                boss.transform.position = new Vector3(0f, -min * scale, 0f);
                var home = boss.transform.position;
                // 게임처럼 찍기: 발 고정은 모델의 처음 자세에서 뼈를 익혀야 해서, 동작마다 처음 자세로 되돌린 뒤 새로 묶는다.
                bool footLock = System.Environment.GetEnvironmentVariable("BOSS_FOOT_LOCK") == "1";
                var rest = boss.GetComponentsInChildren<Transform>(true).Select(t => (t, t.localPosition, t.localRotation)).ToArray();

                var all = boss.GetComponentsInChildren<Transform>(true);
                var animator = boss.GetComponent<Animator>();
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                // 목과 머리: 게임(BossMotion)과 같이 처음 자세에 거의 고정한다. 환경 변수 BOSS_NECK_FREE=1 이면 동작 그대로 둔다.
                var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var neckRest = neck != null ? neck.localRotation : Quaternion.identity;
                var headRest = head != null ? head.localRotation : Quaternion.identity;
                float neckFree = float.TryParse(System.Environment.GetEnvironmentVariable("BOSS_NECK_FREE"), out float free) ? free : 0.15f;
                Debug.Log($"{LogPrefix} BOSS_NECK 목 {(neck != null ? neck.name : "없음")}, 머리 {(head != null ? head.name : "없음")}, 따라가는 정도 {neckFree}");
                var pinky = BossBone(all, "pinky1_base_r");
                var middle = BossBone(all, "middle1_base_r");
                var blade = hand.InverseTransformDirection(middle.position - pinky.position).normalized;
                var edge = hand.InverseTransformDirection(middle.position - hand.position).normalized;

                var sword = new GameObject("Boss sword").transform;
                if (!BossSwordModel(sword))
                {
                    var plank = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    plank.SetParent(sword, false);
                    plank.localScale = new Vector3(0.6f, 3.4f, BossSwordLength);
                }

                // 왼팔 포(모델이 있을 때만). 환경 변수 BOSS_NO_CANNON=1 이면 붙이지 않는다.
                if (System.Environment.GetEnvironmentVariable("BOSS_NO_CANNON") != "1") BossCannon(boss);

                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = Vector3.one * 200f;
                ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = new Color(0.32f, 0.33f, 0.35f) };

                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(40f, 150f, 0f);

                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 36f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.62f, 0.67f, 0.72f);
                camera.nearClipPlane = 1f;
                camera.farClipPlane = 800f;
                // 보스는 +z를 보고 있다. 앞: 정면에서 조금 옆, 조금 위. 옆: 보스의 오른쪽에서(화면에서 보스가 왼쪽을 본다).
                var look = new Vector3(0f, 27f, 0f);
                // 가까이 보기: 환경 변수 BOSS_CAMERA="화면 반높이(m),보는 높이(m)" (예: "14,30").
                var close = (System.Environment.GetEnvironmentVariable("BOSS_CAMERA") ?? "").Split(',');
                if (close.Length == 2 && float.TryParse(close[0], out float half) && float.TryParse(close[1], out float lookY)) { camera.orthographicSize = half; look = new Vector3(0f, lookY, 0f); }
                var views = video
                    ? new[] { Quaternion.Euler(0f, 35f, 0f) * new Vector3(0f, 12f, 200f), new Vector3(200f, 6f, 0f) }
                    : new[] { Quaternion.Euler(0f, 35f, 0f) * new Vector3(0f, 12f, 200f) };

                var clips = new List<AnimationClip>();
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                        if (o is AnimationClip c && !c.name.StartsWith("__preview")) clips.Add(c);
                string only = System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER");
                if (!string.IsNullOrEmpty(only))
                {
                    var words = only.Split(',');
                    clips = clips.Where(c => words.Any(w => c.name.Contains(w))).ToList();
                }

                string folder = video ? "Logs/BossMotions/frames" : "Logs/BossMotions/clips";
                if (video && string.IsNullOrEmpty(only) && Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                if (!video) foreach (var old in Directory.GetFiles(folder, "*.png")) File.Delete(old);
                var rt = new RenderTexture(cell, cell, 24, RenderTextureFormat.ARGB32);
                rt.antiAliasing = 4;
                camera.targetTexture = rt;
                var index = new List<string> { "clip\tseconds\tloop\tforward_m_per_s\tframes\thead_move_free_m\thead_move_held_m" };
                // 머리가 가슴에 대해 얼마나 움직이는가(m): 목을 동작 그대로 둘 때와 고정할 때.
                var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                foreach (var clip in clips)
                {
                    int frames = video ? Mathf.Max(2, Mathf.RoundToInt(clip.length * Rate) + 1) : 8;
                    Texture2D shot = null;
                    var freeBox = new Bounds(); var heldBox = new Bounds(); bool boxed = false;
                    if (video) Directory.CreateDirectory($"{folder}/{clip.name}");
                    Anseong.Skirmish.BossFootLock feet = null;
                    if (footLock)
                    {
                        boss.transform.SetPositionAndRotation(home, Quaternion.identity);
                        foreach (var (t, p, r) in rest) if (t != boss.transform) { t.localPosition = p; t.localRotation = r; }
                        feet = new Anseong.Skirmish.BossFootLock();
                        feet.Bind(animator, boss.transform);
                        feet.Want(true, true);
                    }
                    if (!video) shot = new Texture2D(cell * frames, cell, TextureFormat.RGB24, false);
                    for (int f = 0; f < frames; f++)
                    {
                        float time = video ? Mathf.Min(f / Rate, clip.length * 0.999f) : clip.length * f / (frames - 1) * 0.999f;
                        boss.transform.SetPositionAndRotation(home, Quaternion.identity);
                        clip.SampleAnimation(boss, time);
                        if (footLock) boss.transform.SetPositionAndRotation(home, Quaternion.identity);
                        // 머리 꼭대기쯤(머리뼈에서 위로 3m)이 가슴 기준으로 어디에 있는가.
                        Vector3 Top() => chest.InverseTransformPoint(head.position + head.up * 3f) * chest.lossyScale.x;
                        var freeAt = head != null && chest != null ? Top() : Vector3.zero;
                        if (neck != null) neck.localRotation = Quaternion.Slerp(neckRest, neck.localRotation, neckFree);
                        if (head != null) head.localRotation = Quaternion.Slerp(headRest, head.localRotation, neckFree);
                        var heldAt = head != null && chest != null ? Top() : Vector3.zero;
                        if (!boxed) { freeBox = new Bounds(freeAt, Vector3.zero); heldBox = new Bounds(heldAt, Vector3.zero); boxed = true; }
                        else { freeBox.Encapsulate(freeAt); heldBox.Encapsulate(heldAt); }
                        // 첫 장은 바로 묶고(dt = 0), 그 뒤로는 찍는 간격만큼 흐른 것으로 친다.
                        if (feet != null) feet.Apply(boss.transform, f == 0 ? 0f : (video ? 1f / Rate : clip.length / (frames - 1)));
                        var along = hand.TransformDirection(blade).normalized;
                        sword.SetPositionAndRotation(hand.position + along * (BossSwordLength * 0.5f), Quaternion.LookRotation(along, hand.TransformDirection(edge)));
                        // 창 없는 Unity에서는 뼈를 돌려도 스킨이 다시 계산되지 않는다. 지금 자세를 굳은 메시로 바꿔 그린다.
                        var frozen = new List<GameObject>();
                        foreach (var skin in boss.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            var mesh = new Mesh();
                            skin.BakeMesh(mesh, true);
                            var copy = new GameObject("Frozen");
                            copy.transform.SetParent(skin.transform, false);
                            copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                            copy.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                            skin.enabled = false;
                            frozen.Add(copy);
                        }
                        if (video) shot = new Texture2D(cell * views.Length, cell, TextureFormat.RGB24, false);
                        // 몸이 간 만큼 카메라가 따라간다.
                        var centre = new Vector3(hips.position.x, 0f, hips.position.z);
                        for (int v = 0; v < views.Length; v++)
                        {
                            camera.transform.position = centre + look + views[v];
                            camera.transform.rotation = Quaternion.LookRotation(-views[v]);
                            camera.Render();
                            RenderTexture.active = rt;
                            shot.ReadPixels(new Rect(0, 0, cell, cell), (video ? v : f) * cell, 0);
                        }
                        foreach (var copy in frozen) { Object.DestroyImmediate(copy.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(copy); }
                        if (video)
                        {
                            shot.Apply();
                            File.WriteAllBytes($"{folder}/{clip.name}/{f:0000}.jpg", shot.EncodeToJPG(88));
                            Object.DestroyImmediate(shot);
                        }
                    }
                    RenderTexture.active = null;
                    if (!video)
                    {
                        shot.Apply();
                        File.WriteAllBytes($"{folder}/{clip.name}.png", shot.EncodeToPNG());
                        Object.DestroyImmediate(shot);
                    }
                    index.Add($"{clip.name}\t{clip.length:0.00}\t{(clip.isLooping ? 1 : 0)}\t{clip.averageSpeed.z * Height / 1.8f:0.0}\t{frames}\t{freeBox.size.magnitude:0.0}\t{heldBox.size.magnitude:0.0}");
                }
                File.WriteAllLines($"{folder}/index.tsv", index);
                camera.targetTexture = null;
                Debug.Log($"{LogPrefix} BOSS_MOTION_SHEETS {clips.Count}개 ({(video ? "영상용" : "사진판")})");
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
