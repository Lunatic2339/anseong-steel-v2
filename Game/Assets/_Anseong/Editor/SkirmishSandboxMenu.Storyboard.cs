using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 등장 영상의 장면별 기준 사진을 맵 위에서 찍는다(팀원의 스토리보드 구도대로, 보스와 로봇이 자세를 잡은 채로).
    /// 무엇을 어디서 찍을지는 글 파일 한 줄에 하나씩 적는다. 코드를 다시 컴파일하지 않고 구도와 자세를 고칠 수 있다.
    ///   boss X Z 방향 동작이름 지점(0~1) [띄울 높이]   보스를 세우고 동작의 한 순간을 입힌다.  boss off 는 숨김
    ///   walk 동작이름 지점                              보스 자세를 바꾸되 땅을 딛은 발은 앞 사진의 자리에 둔다(연속 사진에서 발이 밀리지 않게). 지점은 1을 넘어도 된다
    ///   robot X Z 방향                               우리 로봇을 세운다.                      robot off 는 숨김
    ///   cockpit on|off                               조종석 틀과 계기를 로봇 눈 자리에 놓는다(조종석 안에서 찍을 때)
    ///   hall intact|blown                            벽돌 건물을 터지기 전 / 터진 뒤 모습으로
    ///   light X Y Z 범위 세기 | light off             사진에만 쓰는 불 하나(어두운 건물 안)
    ///   shutter 0~1                                  격납고 셔터(0 닫힘, 1 다 열림)
    ///   shothead 이름 dX dY dZ 화각                    보스 머리를 보고 한 장. 눈 자리는 머리에서 잰 거리
    ///   shot 이름 눈X 눈Y 눈Z 볼곳X 볼곳Y 볼곳Z 화각     지금 상태로 한 장(가로 1920×1080)
    ///   size 가로 세로                                 이 뒤로 찍는 사진의 크기
    ///   fog on|off                                   안개(지도처럼 아주 높이서 찍을 때 끈다)
    ///   backdrop R G B                               누끼용: 두 로봇(쥔 검과 방패 포함)만 남기고 맵을 끄고, 배경을 단색(0~255)으로.
    ///                                                이 뒤의 shot은 배경이 투명한 판도 함께 저장한다(저장폴더/투명/)
    ///   hide 글자 | unhide                              이름 경로에 그 글자가 든 것(또는 그 종류, 예: ParticleSystemRenderer)을 끈다 / 되돌린다
    ///   probe 눈X 눈Y 눈Z 볼곳X 볼곳Y 볼곳Z 화각 x y    그 구도의 사진(1920×1080)에서 화소 (x, y, 왼쪽 위가 0)에 걸린 물건을 가까운 순서로 기록에 적는다
    /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureStoryboard -shots 글파일 -out 저장폴더
    /// 맵은 저장하지 않는다. 성능 때문에 꺼 둔 물건과 가벼운 모델로 바꾼 건물은 사진을 찍는 동안만 원래대로 돌린다.
    /// </summary>
    public static partial class SkirmishSandboxMenu
    {
        static string StoryArg(string key, string fallback)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == key) return a[i + 1];
            return fallback;
        }

        /// <summary>앞마당에서 안 보인다고 꺼 둔 것과 멀다고 가벼운 모델로 바꾼 건물을, 사진을 찍는 동안만 되돌린다.</summary>
        static void RestoreMapForFilm()
        {
            const string list = "Assets/MapShowcase/Lighting/SC_CulledRenderers.txt";
            int on = 0, full = 0;
            if (File.Exists(list))
            {
                var lines = File.ReadAllLines(list).Where(l => l.Length > 0).ToArray();
                var ids = new GlobalObjectId[lines.Length];
                for (int i = 0; i < lines.Length; i++) GlobalObjectId.TryParse(lines[i], out ids[i]);
                var found = new Object[lines.Length];
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
                foreach (var o in found) if (o is Renderer r && !r.enabled) { r.enabled = true; on++; }
            }
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !(mesh.name.EndsWith("_Far") || mesh.name.EndsWith("_Mid"))) continue;
                var top = filter.transform.root;
                if (!top.name.StartsWith("B0")) continue;
                string baseName = mesh.name.Substring(0, mesh.name.Length - 4);
                string meshPath, materialPath;
                if (baseName == "B03_Meshy_Mesh0")
                {
                    meshPath = "Assets/Map35/ExternalReferenceCandidate/Meshy/Generated/Meshes/part_000.asset";
                    materialPath = "Assets/Map35/ExternalReferenceCandidate/Meshy/Generated/Materials/Meshy_0.mat";
                }
                else
                {
                    meshPath = "Assets/MapShowcase/Meshes/" + (baseName == "B01_Hangar_Mesh0" ? "B01_Hangar_Shell" : baseName) + ".asset";
                    materialPath = $"Assets/MapShowcase/Buildings/{top.name}/{top.name}.mat";
                }
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (original == null || material == null) { Debug.LogWarning($"{LogPrefix} 원래 모델을 찾지 못했습니다: {top.name} ({meshPath})"); continue; }
                filter.sharedMesh = original;
                var renderer = filter.GetComponent<Renderer>();
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                full++;
            }
            Debug.Log($"{LogPrefix} STORYBOARD map restored for stills: renderers on {on}, full buildings {full}");
        }

        /// <summary>대검을 지금 손 자세에 맞춰 쥐여 준다(실행 중에는 BossMotion이 매 프레임 하는 일).</summary>
        static void PlaceBossSword(Transform bossRoot)
        {
            var motion = bossRoot.GetComponent<BossMotion>();
            if (motion == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Get<T>(string name) { var f = typeof(BossMotion).GetField(name, flags); return f != null ? (T)f.GetValue(motion) : default; }
            var hand = Get<Transform>("hand"); var sword = Get<Transform>("sword");
            if (hand == null || sword == null) return;
            var along = hand.TransformDirection(Get<Vector3>("bladeAxis")).normalized;
            var edge = hand.TransformDirection(Get<Vector3>("edgeAxis"));
            sword.SetPositionAndRotation(hand.position + along * (Get<float>("swordLength") * 0.5f), Quaternion.LookRotation(along, edge));
        }

        /// <summary>
        /// 격납고 문(폭 24, 높이 37.5, 북쪽 면)에 말아 올리는 셔터를 단다. open 0은 다 닫힘, 1은 다 열림.
        /// 판은 받아 둔 차고 셔터 재질(modular_factory_facade의 garage, 색·요철·금속성 그림 포함)을 쓴다. 그림에서 셔터가 있는 아래쪽 띠만
        /// 잘라 가로 둘, 세로로 12.5m씩 쌓는다(가로 살과 판 사이 이음매, 맨 아래 바닥대가 그대로 나온다). 열리면 아래쪽부터 위로 말려 올라간다.
        /// 양옆에는 셔터가 타고 오르는 홈대, 위에는 말린 셔터가 들어가는 통을 단다.
        /// </summary>
        static void HangarShutter(float open)
        {
            var old = GameObject.Find("Storyboard shutter");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Storyboard shutter");
            const float height = 37.5f, width = 25f, z = 3.3f, panel = 12.5f;
            const float vBottom = 0.012f, vTop = 0.572f;   // 그림에서 셔터가 차지하는 세로 범위
            var steel = new Material(Shader.Find("Standard")) { color = new Color(0.16f, 0.17f, 0.18f) };
            steel.SetFloat("_Metallic", 0.7f); steel.SetFloat("_Glossiness", 0.4f);
            void Bar(string name, Vector3 centre, Vector3 size)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.name = name;
                piece.transform.SetParent(root.transform, false);
                piece.transform.position = centre; piece.transform.localScale = size;
                piece.GetComponent<Renderer>().sharedMaterial = steel;
            }
            Bar("Guide rail west", new Vector3(-width * 0.5f - 0.3f, height * 0.5f, z), new Vector3(0.9f, height, 1.1f));
            Bar("Guide rail east", new Vector3(width * 0.5f + 0.3f, height * 0.5f, z), new Vector3(0.9f, height, 1.1f));
            Bar("Roll housing", new Vector3(0f, height + 1.1f, z), new Vector3(width + 2.4f, 2.6f, 2.6f));
            if (open >= 0.999f) return;

            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/ExternalReferenceCandidate/Materials/SOURCE_modular_factory_facade__modular_factory_facade_garage.mat");
            if (material == null) { Debug.LogWarning($"{LogPrefix} 셔터 재질을 찾지 못했습니다"); material = steel; }
            else
            {
                // 금속성이 높으면 흐린 하늘 아래에서 거의 검게 나온다(보스와 같은 문제). 사진용 사본에서 낮춘다.
                material = new Material(material);
                material.SetTexture("_MetallicGlossMap", null); material.DisableKeyword("_METALLICGLOSSMAP");
                material.SetFloat("_Metallic", 0.1f); material.SetFloat("_Glossiness", 0.3f);
            }
            float bottom = height * open;
            var vertices = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
            // 문은 +z(북쪽)를 본다. 그쪽에서 보이게 감는다.
            for (float y = bottom; y < height - 0.001f; y += panel)
            {
                float top = Mathf.Min(y + panel, height);
                float vEnd = Mathf.Lerp(vBottom, vTop, (top - y) / panel);
                for (int half = 0; half < 2; half++)
                {
                    float x0 = -width * 0.5f + half * width * 0.5f, x1 = x0 + width * 0.5f;
                    int i = vertices.Count;
                    vertices.Add(new Vector3(x0, y, z)); vertices.Add(new Vector3(x1, y, z)); vertices.Add(new Vector3(x1, top, z)); vertices.Add(new Vector3(x0, top, z));
                    // 바깥(+z)에서 보면 x가 뒤집혀 보이므로 그림도 뒤집어 붙인다.
                    uvs.Add(new Vector2(1f, vBottom)); uvs.Add(new Vector2(0f, vBottom)); uvs.Add(new Vector2(0f, vEnd)); uvs.Add(new Vector2(1f, vEnd));
                    triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                }
            }
            var mesh = new Mesh { name = "Storyboard shutter" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var sheet = new GameObject("Shutter curtain");
            sheet.transform.SetParent(root.transform, false);
            sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sheetRenderer = sheet.AddComponent<MeshRenderer>();
            sheetRenderer.sharedMaterial = material;
            // 판은 한 겹이라 뒤에서도 막히게 안쪽에 어두운 판을 댄다.
            Bar("Shutter back", new Vector3(0f, (bottom + height) * 0.5f, z - 0.2f), new Vector3(width, height - bottom, 0.1f));
        }

        /// <summary>
        /// 배경이 투명한 사진. 검은 배경과 흰 배경으로 한 번씩 찍어, 두 장의 차이로 불투명도를 구한다(차이가 없으면 로봇, 배경색만큼 차이 나면 빈 곳).
        /// 보스가 초록색이라 초록 배경을 빼면 보스 몸도 빠지므로, 색을 빼지 않고 바로 쓸 수 있는 판을 따로 둔다.
        /// </summary>
        static void MatteShot(Camera camera, string path, int width, int height, Vector3 eye, Vector3 lookAt, float fov)
        {
            var background = camera.backgroundColor;
            string onBlack = path + ".black.png", onWhite = path + ".white.png";
            camera.backgroundColor = Color.black;
            CinematicShot(camera, onBlack, width, height, eye, lookAt, fov);
            camera.backgroundColor = Color.white;
            CinematicShot(camera, onWhite, width, height, eye, lookAt, fov);
            camera.backgroundColor = background;
            var black = new Texture2D(2, 2); black.LoadImage(File.ReadAllBytes(onBlack));
            var white = new Texture2D(2, 2); white.LoadImage(File.ReadAllBytes(onWhite));
            var k = black.GetPixels32(); var w = white.GetPixels32();
            var result = new Color32[k.Length];
            for (int i = 0; i < k.Length; i++)
            {
                int spread = ((w[i].r - k[i].r) + (w[i].g - k[i].g) + (w[i].b - k[i].b)) / 3;
                int alpha = Mathf.Clamp(255 - spread, 0, 255);
                if (alpha == 0) { result[i] = new Color32(0, 0, 0, 0); continue; }
                // 검은 배경 위의 색은 불투명도만큼 어두워져 있다. 되돌린다.
                byte Un(byte c) => (byte)Mathf.Min(255, c * 255 / alpha);
                result[i] = new Color32(Un(k[i].r), Un(k[i].g), Un(k[i].b), (byte)alpha);
            }
            var image = new Texture2D(black.width, black.height, TextureFormat.RGBA32, false);
            image.SetPixels32(result);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.DestroyImmediate(black); Object.DestroyImmediate(white); Object.DestroyImmediate(image);
            File.Delete(onBlack); File.Delete(onWhite);
        }

        /// <summary>보스의 두 발 가운데 더 낮은 것(땅을 딛고 있는 발).</summary>
        static HumanBodyBones LowerFoot(Transform bossRoot)
        {
            var animator = bossRoot.GetComponentInChildren<Animator>();
            return animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y <= animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y
                ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
        }

        static Vector3 FootAt(Transform bossRoot, HumanBodyBones foot) => bossRoot.GetComponentInChildren<Animator>().GetBoneTransform(foot).position;

        /// <summary>맵의 평평한 바닥 높이(부지 바닥 판의 윗면).</summary>
        const float SurfaceGround = -0.2f;
        static List<Collider> surfaceColliders;

        /// <summary>
        /// (x, z)에서 위에서 내려다본 가장 높은 겉면: 건물 앞 패인 자리(SC_Crater)와 그 안의 잔해 더미, 쇳덩이. 그 밖은 평평한 바닥.
        /// 맵 물건에는 충돌체가 없으므로 처음 부를 때 이것들에만 사진용 충돌체를 붙인다(장면은 저장하지 않는다).
        /// </summary>
        static float SurfaceAt(float x, float z)
        {
            if (surfaceColliders == null)
            {
                surfaceColliders = new List<Collider>();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    bool isCrater = r.transform.root.name == "SC_Crater" && !r.name.Contains("soot");
                    bool isRubble = false;
                    for (var t = r.transform; t != null; t = t.parent) if (t.name == "Blown hall rubble" || t.name.StartsWith("Throw chunk")) isRubble = true;
                    var filter = r.GetComponent<MeshFilter>();
                    if ((!isCrater && !isRubble) || filter == null || filter.sharedMesh == null) continue;
                    // 잔해는 멀리서 쓰는 가벼운 모델(LOD) 말고 가까이서 보이는 것만
                    if (isRubble && filter.sharedMesh.name.EndsWith("_Low")) continue;
                    var collider = r.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh;
                    surfaceColliders.Add(collider);
                }
                Physics.SyncTransforms();
            }
            // 구덩이 겉면과 잔해 꼭대기를 따로 잰다. 잔해는 구덩이가 파인 곳(겉면이 바닥보다 0.3 넘게 낮은 곳)을 메운 것만 발판으로 친다.
            // 그 밖의 잔해 더미(건물 안 등)는 예전처럼 발이 묻힌 채 둔다(더미 꼭대기에 올라서면 보스가 뜬다)
            float crater = float.NegativeInfinity, rubble = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(new Vector3(x, 80f, z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!surfaceColliders.Contains(hit.collider)) continue;
                if (hit.collider.transform.root.name == "SC_Crater") crater = Mathf.Max(crater, hit.point.y);
                else rubble = Mathf.Max(rubble, hit.point.y);
            }
            if (float.IsNegativeInfinity(crater)) return SurfaceGround;
            return crater < SurfaceGround - 0.3f ? Mathf.Max(crater, rubble) : crater;
        }

        public static void CaptureStoryboard()
        {
            try
            {
                string shots = StoryArg("-shots", null), folder = StoryArg("-out", null);
                if (shots == null || folder == null || !File.Exists(shots)) throw new System.Exception("-shots 글파일과 -out 저장폴더를 주어야 합니다");
                Directory.CreateDirectory(folder);
                bool heli = UseHelicopter;
                UseHelicopter = false;
                var settings = SkirmishSettings.BossAct1OnMap();
                Build(settings, true, out var view, out var camera);
                UseHelicopter = heli;
                OpenMapForCapture(camera);
                RestoreMapForFilm();
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                for (int i = 0; i < 10; i++) { session.SetMech(default); session.SetGunner(default); session.Tick(0.02f); }
                view.TelegraphGlow = false;
                view.Show(session, Vector3.right, 0f);

                // 조종석, 계기, 손 표시는 사진에 넣지 않는다.
                var input = Object.FindAnyObjectByType<SkirmishLocalInput>();
                input.PlaceCockpit(Vector3.zero, false);
                if (view.GunnerRig != null) view.GunnerRig.gameObject.SetActive(false);
                var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.gameObject.activeSelf).Select(c => c.gameObject).ToArray();
                foreach (var canvas in canvases) canvas.SetActive(false);
                foreach (var line in Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) line.enabled = false;
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (t != null && (t.name.EndsWith("hand marker") || t.name == "Charger telegraph glow" || t.name == "Charger guard plate")) t.gameObject.SetActive(false);
                // 불과 연기는 창 없는 Unity에서 돌지 않으므로 앞으로 돌려 놓는다.
                foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);

                var mech = view.Mech;
                OpenShield(mech);
                var boss = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "Boss (보스)");
                camera.farClipPlane = 9000f;
                var inv = CultureInfo.InvariantCulture;
                float F(string s) => float.Parse(s, inv);
                int taken = 0, shotW = 1920, shotH = 1080;
                bool matte = false;
                var hidden = new List<Renderer>();
                // walk 줄이 쓰는 것: 앞 보스 자세의 동작과 시점, 땅을 딛고 있는 발과 그 발의 자리.
                string walkClip = null; float walkTime = 0f;
                var walkFoot = HumanBodyBones.LeftFoot; var walkAnchor = Vector3.zero;
                var log = new List<string>();
                foreach (var raw in File.ReadAllLines(shots))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    var w = line.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                    switch (w[0])
                    {
                        case "boss":
                            if (w[1] == "off") { boss.gameObject.SetActive(false); break; }
                            boss.gameObject.SetActive(true);
                            boss.SetPositionAndRotation(new Vector3(F(w[1]), 0f, F(w[2])), Quaternion.Euler(0f, F(w[3]), 0f));
                            bool posed = PoseBoss(boss, BossMotionImport.Folder + w[4] + ".fbx", F(w[5]));
                            if (w.Length > 6) boss.GetComponentInChildren<Animator>().transform.position += Vector3.up * F(w[6]);
                            PlaceBossSword(boss);
                            log.Add($"boss {w[4]} @ {w[5]} posed={posed}");
                            walkClip = w[4]; walkTime = F(w[5]);
                            walkFoot = LowerFoot(boss); walkAnchor = FootAt(boss, walkFoot);
                            // 디딘 발 밑의 겉면에 맞춘다(walk 줄과 같은 규칙). 띄울 높이를 준 줄은 그대로 둔다
                            if (w.Length <= 6) { boss.position += Vector3.up * (SurfaceAt(walkAnchor.x, walkAnchor.z) - SurfaceGround); walkAnchor = FootAt(boss, walkFoot); PlaceBossSword(boss); }
                            break;
                        case "walk":
                        {
                            // 보스를 그 동작의 그 순간으로 바꾸되, 앞 사진에서 땅을 딛고 있던 발이 그 자리에 그대로 있게 보스를 옮긴다.
                            // 같은 동작에서 시간이 앞으로 가면 그 사이를 잘게 나눠 걸음을 이어 간다(딛는 발이 바뀌면 새로 디딘 발을 붙잡는다).
                            // 지점은 1을 넘어도 된다(1.35는 두 번째 걸음 주기의 0.35). 방향은 앞 줄의 것을 쓴다.
                            string clip = w[1]; float to = F(w[2]);
                            string file = BossMotionImport.Folder + clip + ".fbx";
                            void Hold()
                            {
                                var now = FootAt(boss, walkFoot);
                                boss.position += new Vector3(walkAnchor.x - now.x, 0f, walkAnchor.z - now.z);
                                // 디딘 발 밑의 겉면(건물 앞 패인 자리나 그 안의 잔해)에 발이 닿게 높이를 맞춘다. 평평한 바닥(-0.2)에서는 예전처럼 0
                                float surface = SurfaceAt(walkAnchor.x, walkAnchor.z);
                                boss.position = new Vector3(boss.position.x, surface - SurfaceGround, boss.position.z);
                            }
                            if (clip == walkClip && to > walkTime)
                            {
                                int steps = Mathf.CeilToInt((to - walkTime) * 90f);
                                for (int i = 1; i <= steps; i++)
                                {
                                    float at = Mathf.Lerp(walkTime, to, i / (float)steps);
                                    PoseBoss(boss, file, at - Mathf.Floor(at));
                                    Hold();
                                    // 더 낮은 발이 바뀌면(다른 발이 땅에 닿으면) 그 발을 붙잡는다.
                                    var lower = LowerFoot(boss);
                                    if (lower != walkFoot && FootAt(boss, lower).y < FootAt(boss, walkFoot).y - 0.15f) { walkFoot = lower; walkAnchor = FootAt(boss, lower); Hold(); }
                                }
                            }
                            else
                            {
                                // 다른 동작으로 넘어갈 때는 딛고 있던 발을 그대로 두고 새 자세를 입힌다.
                                PoseBoss(boss, file, to - Mathf.Floor(to));
                                Hold();
                                var lower = LowerFoot(boss);
                                if (lower != walkFoot && FootAt(boss, lower).y < FootAt(boss, walkFoot).y - 0.15f) { walkFoot = lower; walkAnchor = FootAt(boss, lower); Hold(); }
                            }
                            PlaceBossSword(boss);
                            walkClip = clip; walkTime = to;
                            log.Add($"walk {clip} @ {to:F2} -> boss ({boss.position.x:F1}, {boss.position.y:F2}, {boss.position.z:F1}), 딛은 발 {walkFoot} ({walkAnchor.x:F1}, {walkAnchor.z:F1})");
                            break;
                        }
                        case "robot":
                            if (w[1] == "off") { mech.gameObject.SetActive(false); break; }
                            mech.gameObject.SetActive(true);
                            mech.SetPositionAndRotation(new Vector3(F(w[1]), 0f, F(w[2])), Quaternion.Euler(0f, F(w[3]), 0f));
                            break;
                        case "cockpit":
                            // 조종석 틀과 계기를 로봇의 눈 자리에 놓는다(on). off 는 다시 치운다.
                            bool on = w[1] == "on";
                            foreach (var canvas in canvases) canvas.SetActive(on);
                            input.PlaceCockpit(on ? mech.position + mech.rotation * LastMechEye : Vector3.zero, on);
                            break;
                        case "hall":
                        {
                            // 벽돌 건물을 터지기 전(intact)이나 터진 뒤(blown)로 바꾼다. 맵에는 터진 모습이 들어 있다.
                            bool intact = w[1] == "intact";
                            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/MapShowcase/Meshes/" + (intact ? "B04_SteelHall_Mesh0" : "SC_BrickHall_Blown") + ".asset");
                            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                            {
                                if (t.name == "Brick hall (blown open)" && mesh != null)
                                    foreach (var filter in t.GetComponentsInChildren<MeshFilter>()) filter.sharedMesh = mesh;
                                else if (t.name == "Blown hall rubble" || t.name == "Blown hall fire" || t.name.StartsWith("Blown hall inside") || t.name.StartsWith("Throw chunk")) t.gameObject.SetActive(!intact);
                            }
                            // 껐다 켠 불은 처음부터 다시 타기 시작한다. 앞으로 돌려 놓는다.
                            if (!intact)
                                foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                                    if (ps.transform.parent != null && ps.transform.parent.name == "Blown hall fire") ps.Simulate(26f, true, true);
                            log.Add($"hall {(intact ? "intact" : "blown")} mesh={(mesh != null)}");
                            break;
                        }
                        case "light":
                        {
                            // 사진에만 쓰는 불 하나(맵에는 없다). 어두운 건물 안의 보스가 보이게. light off 는 끈다.
                            var had = GameObject.Find("Storyboard light");
                            if (had != null) Object.DestroyImmediate(had);
                            if (w[1] == "off") break;
                            var lamp = new GameObject("Storyboard light").AddComponent<Light>();
                            lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.color = new Color(1f, 0.95f, 0.88f);
                            lamp.transform.position = new Vector3(F(w[1]), F(w[2]), F(w[3])); lamp.range = F(w[4]); lamp.intensity = F(w[5]);
                            // 바닥 판과 건물 앞 패인 자리(MapGround 층)는 비추지 않는다. 바닥에는 꼭짓점 단위로만 닿아 네모난 얼룩이 생긴다
                            int groundLayer = LayerMask.NameToLayer("MapGround");
                            if (groundLayer >= 0) lamp.cullingMask = ~(1 << groundLayer);
                            break;
                        }
                        case "shutter":
                            HangarShutter(F(w[1]));
                            break;
                        case "size":
                            shotW = int.Parse(w[1], inv); shotH = int.Parse(w[2], inv);
                            break;
                        case "fog":
                            // 위에서 내려다보는 지도처럼 멀리서 찍을 때는 안개를 끈다(fog off). fog on 은 되돌린다
                            RenderSettings.fog = w[1] == "on";
                            break;
                        case "hide":
                        {
                            // 사진에 찍힌 것을 찾을 때: 이름 경로에 그 글자가 든 것(또는 그 종류의 그리는 것)을 끈다. unhide 로 되돌린다.
                            string part = string.Join(" ", w, 1, w.Length - 1);
                            int count = 0;
                            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                            {
                                if (!r.enabled) continue;
                                var t = r.transform; var path = t.name; while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
                                if (r.GetType().Name != part && !path.Contains(part)) continue;
                                r.enabled = false; hidden.Add(r); count++;
                            }
                            log.Add($"hide {part}: {count}");
                            break;
                        }
                        case "unhide":
                            foreach (var r in hidden) if (r != null) r.enabled = true;
                            hidden.Clear();
                            break;
                        case "backdrop":
                        {
                            // 누끼용. 보스와 우리 로봇(쥔 검과 방패 포함)만 남기고 맵의 모델, 땅, 불과 연기를 끈다.
                            // 배경은 단색으로 칠한다. 안개와 후처리(색 보정, 가장자리 어둡게)는 배경색을 고르지 않게 하므로 끈다.
                            // 해와 주변광은 맵 것을 그대로 쓴다(로봇이 게임에서와 같은 빛을 받는다).
                            int off = 0;
                            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                            {
                                var t = r.transform;
                                bool keep = t.IsChildOf(boss) || t.IsChildOf(mech) || t.root.name.StartsWith("Robot sword") || t.root.name.StartsWith("Boss sword");
                                if (!keep && r.enabled) { r.enabled = false; off++; }
                            }
                            foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None)) terrain.enabled = false;
                            RenderSettings.fog = false;
                            camera.clearFlags = CameraClearFlags.SolidColor;
                            camera.backgroundColor = new Color32((byte)int.Parse(w[1], inv), (byte)int.Parse(w[2], inv), (byte)int.Parse(w[3], inv), 255);
                            foreach (var c in camera.GetComponents<Behaviour>()) if (c.GetType().Name == "PostProcessLayer") c.enabled = false;
                            log.Add($"backdrop {w[1]} {w[2]} {w[3]} renderers off {off}");
                            matte = true;
                            Directory.CreateDirectory($"{folder}/투명");
                            break;
                        }
                        case "probe":
                        {
                            // 사진에 찍힌 것이 맵의 무엇인지 찾는다. 맵 물건에는 충돌체가 없어서, 화소를 지나는 빛줄기가 겉모양에 실제로 닿는지를 삼각형으로 잰다.
                            var eye = new Vector3(F(w[1]), F(w[2]), F(w[3]));
                            var look = Quaternion.LookRotation(new Vector3(F(w[4]), F(w[5]), F(w[6])) - eye);
                            float tan = Mathf.Tan(F(w[7]) * 0.5f * Mathf.Deg2Rad);
                            float sx = (F(w[8]) / 1920f * 2f - 1f) * tan * (1920f / 1080f), sy = (1f - F(w[9]) / 1080f * 2f) * tan;
                            var ray = new Ray(eye, look * new Vector3(sx, sy, 1f).normalized);
                            var hits = new List<(float d, string what)>();
                            // 끝에 각도(도)를 더 주면, 빛줄기에서 그 각도 안에 드는 작은 물건(가장 긴 변 60 미만)도 적는다. 아주 멀리 있는 가는 것을 찾을 때.
                            float near = w.Length > 10 ? Mathf.Tan(F(w[10]) * Mathf.Deg2Rad) : 0f;
                            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                            {
                                if (!r.enabled) continue;
                                if (near > 0f && r.bounds.size.magnitude < 60f)
                                {
                                    var toward = r.bounds.center - ray.origin; float along = Vector3.Dot(toward, ray.direction);
                                    float off = (toward - ray.direction * along).magnitude - r.bounds.extents.magnitude;
                                    if (along > 0f && off < along * near) hits.Add((along, $"[{off / along * Mathf.Rad2Deg:F2}도 옆] {r.GetType().Name} " + Path_(r.transform) + " size " + r.bounds.size.ToString("F1") + " at " + r.bounds.center.ToString("F0")));
                                }
                                if (!r.bounds.IntersectRay(ray, out float boxAt)) continue;
                                // 입자, 줄, 뼈대 모델처럼 모양을 삼각형으로 잴 수 없는 것은 상자로 적는다.
                                if (!(r is MeshRenderer)) { hits.Add((boxAt, $"[{r.GetType().Name}] " + Path_(r.transform) + " size " + r.bounds.size.ToString("F1"))); continue; }
                                // 멀리 있는 아주 가는 것은 화소 한가운데를 지나는 빛줄기가 비껴갈 수 있다. 가는 상자에 걸리면 적어 둔다.
                                var size = r.bounds.size;
                                if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 3f) hits.Add((boxAt, "[가는 상자] " + Path_(r.transform) + " size " + size.ToString("F1")));
                                var filter = r.GetComponent<MeshFilter>();
                                var mesh = filter != null ? filter.sharedMesh : null;
                                // 에디터에서는 읽기 끈 모델도 꼭짓점을 읽을 수 있다. 없으면 상자로만 잰다.
                                var v = mesh != null ? mesh.vertices : null;
                                if (v == null || v.Length == 0) { if (r.bounds.IntersectRay(ray, out float bd)) hits.Add((bd, "[상자만] " + Path_(r.transform) + " mesh=" + (mesh != null ? mesh.name : "-"))); continue; } var tris = mesh.triangles; var m = r.transform.localToWorldMatrix;
                                float best = float.MaxValue;
                                for (int i = 0; i < tris.Length; i += 3)
                                {
                                    var a = m.MultiplyPoint3x4(v[tris[i]]); var b = m.MultiplyPoint3x4(v[tris[i + 1]]); var c = m.MultiplyPoint3x4(v[tris[i + 2]]);
                                    var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(ray.direction, e2); float det = Vector3.Dot(e1, p);
                                    if (Mathf.Abs(det) < 1e-7f) continue;
                                    var s = ray.origin - a; float u = Vector3.Dot(s, p) / det; if (u < 0f || u > 1f) continue;
                                    var q = Vector3.Cross(s, e1); float vv = Vector3.Dot(ray.direction, q) / det; if (vv < 0f || u + vv > 1f) continue;
                                    float t = Vector3.Dot(e2, q) / det; if (t > 0f && t < best) best = t;
                                }
                                if (best < float.MaxValue) hits.Add((best, Path_(r.transform) + " mesh=" + mesh.name + " at " + ray.GetPoint(best).ToString("F1")));
                            }
                            static string Path_(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
                            log.Add($"probe {w[8]},{w[9]} of {string.Join(" ", w, 1, 7)}");
                            foreach (var (d, what) in hits.OrderBy(h => h.d).Take(12)) log.Add($"  {d,7:F1}  {what}");
                            break;
                        }
                        case "shot":
                            CinematicShot(camera, $"{folder}/{w[1]}.png", shotW, shotH, new Vector3(F(w[2]), F(w[3]), F(w[4])), new Vector3(F(w[5]), F(w[6]), F(w[7])), F(w[8]));
                            if (matte) MatteShot(camera, $"{folder}/투명/{w[1]}.png", shotW, shotH, new Vector3(F(w[2]), F(w[3]), F(w[4])), new Vector3(F(w[5]), F(w[6]), F(w[7])), F(w[8]));
                            taken++;
                            break;
                        case "shothead":
                        {
                            // 보스의 머리를 보고 찍는다. 눈 자리는 머리에서 잰 거리로 적는다(자세가 바뀌어도 얼굴이 가운데에 온다).
                            var head = boss.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position;
                            CinematicShot(camera, $"{folder}/{w[1]}.png", shotW, shotH, head + new Vector3(F(w[2]), F(w[3]), F(w[4])), head, F(w[5]));
                            taken++;
                            break;
                        }
                        default:
                            Debug.LogWarning($"{LogPrefix} STORYBOARD 모르는 줄: {line}");
                            break;
                    }
                }
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                File.WriteAllLines($"{folder}/찍은-기록.txt", log);
                Debug.Log($"{LogPrefix} STORYBOARD_OK shots={taken} {folder}");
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
