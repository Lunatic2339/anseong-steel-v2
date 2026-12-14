using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Anseong.Haptics;
using Anseong.Pilot;
using Anseong.Skirmish;
using MechIndustrial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 부서지는 건물 맞추기와 확인(Play 없이 편집 중에). 맵 장면은 저장하지 않는다.
    /// ① 맞추기: 맵 건물과 키트 판의 꼭짓점을 위에서 본 높이 지도로 견줘, 키트 판을 얼마나 돌려야 맞는지(0·90·180·270도) 찾아 Resources/ArenaWreckageSet에 적는다.
    /// ② 찍기: 조종석 높이(30m)에서 건물마다 맵의 원래 건물, 갈아 끼운 판, 빗나간 포탄 두 발에 부서지는 3.5초(25장/초), 되돌린 모습.
    /// 결과: Logs/Wreckage/&lt;건물&gt;/ 와 report.txt. 영상은 ffmpeg로 따로 묶는다.
    /// 쓰는 법: cd Game &amp;&amp; bash ../Tools/unity-turn.sh -batchmode -quit -projectPath . -executeMethod Anseong.EditorTools.WreckageCheck.Run -logFile Logs/wreckage.log
    /// </summary>
    public static class WreckageCheck
    {
        const string MapPath = "Assets/MapShowcase/Scenes/Steelworks35m_Showcase.unity";
        const int W = 1280, H = 720, Cells = 24;

        struct Shot
        {
            public string name;
            public Vector3 eye, look, fire;
        }

        // 싸움터(동쪽 통로 x 45~255·z 600~666, 서쪽 마당 x -150~45·z 600~655) 안, 조종석 높이에서 건물을 본다. 포탄은 싸움터의 fire에서 가까운 조각으로.
        static readonly Shot[] Shots =
        {
            new Shot { name = "B08_BlastFurnace", eye = new Vector3(96f, 30f, 640f), look = new Vector3(99f, 22f, 714f), fire = new Vector3(99f, 24f, 650f) },
            new Shot { name = "B07_GantryCrane", eye = new Vector3(92f, 30f, 615f), look = new Vector3(90f, 16f, 555f), fire = new Vector3(84f, 24f, 615f) },
            new Shot { name = "B09_GasCleaning", eye = new Vector3(-100f, 30f, 625f), look = new Vector3(-110f, 11f, 556f), fire = new Vector3(-110f, 18f, 620f) },
        };

        static readonly MethodInfo AwakeMethod = typeof(IndustrialDestruction).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo FixedMethod = typeof(IndustrialDestruction).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>배치 시험 전용. 실제 로봇의 판정 상자를 건물에 통과시킨다. 포트를 열지 않고 기록만 한다.</summary>
        public static void CheckFeedback()
        {
            if (!Application.isBatchMode || Application.isPlaying) throw new System.InvalidOperationException("Edit mode batch only");
            var scene = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
            EditorSceneManager.OpenScene("Assets/_Anseong/Scenes/Sandbox/BossAct1_OnMap.unity", OpenSceneMode.Additive);
            var robot = Object.FindFirstObjectByType<SkirmishMechArms>(FindObjectsInactive.Include);
            robot.gameObject.SetActive(true);
            Object.FindFirstObjectByType<BossMotion>(FindObjectsInactive.Include).SetPlayer(robot);
            var parts = robot.GetComponent<HitBody>().Parts;
            var blade = parts.First(p => p.kind == HitBody.Kind.Blade);
            var shield = parts.First(p => p.kind == HitBody.Kind.Shield);
            var fist = parts.First(p => p.bone == robot.SwordHand);
            var torso = parts.First(p => p.kind == HitBody.Kind.Body && p.bone.name.Contains("Spine"));
            var arena = ArenaWreckage.Build(scene);
            foreach (var b in arena.Buildings) AwakeMethod.Invoke(b, null);
            arena.AttachContacts();
            Physics.SyncTransforms();
            var state = new SkirmishState { phase = SkirmishPhase.Fighting, stage = SceneStage.Fight };
            foreach (var shot in Shots)
            {
                var building = arena.Buildings.First(b => b.name.StartsWith(shot.name.Substring(0, 3)));
                var point = Nearest(building, shot.fire, null).Value;
                var axis = (point - shot.fire).normalized;
                using var output = new ExoOutput(null, null, new ExoSafetySettings(), $"Logs/{shot.name}-exo.csv");
                var input = new GameObject("Portless pilot").AddComponent<SkirmishLocalInput>();
                input.BindMech(robot, Vector3.zero);
                input.SetSeat(SkirmishSeat.Mech);
                input.UseBot = true;
                typeof(SkirmishLocalInput).GetField("exo", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(input, output);
                var signals = new List<PilotSide>();
                void Record(SkirmishMechArms owner, PilotSide side)
                {
                    signals.Add(side);
                    input.ReactToBuilding(owner, side, state);
                }
                void Strike(HitBody.Part part, PilotSide? expected)
                {
                    arena.RestoreAll();
                    signals.Clear();
                    var contact = part.box.GetComponent<IndustrialContact>();
                    var start = contact.transform.position;
                    contact.transform.position = point - axis * 6f;
                    contact.Rebase();
                    contact.transform.position = point + axis * 2f;
                    contact.Sweep(0.05f);
                    contact.transform.position = start;
                    Debug.Log($"[WreckExo] {shot.name} {part.name}: broken={building.FailedCount} signals={string.Join(",", signals)}");
                    if (building.FailedCount == 0 || signals.Count != (expected.HasValue ? 1 : 0) || (expected.HasValue && signals[0] != expected))
                        throw new System.InvalidOperationException($"{shot.name} {part.name}");
                }
                ArenaWreck.BuildingBroken += Record;
                try
                {
                    arena.ShellHit(point, axis);
                    if (building.FailedCount == 0 || signals.Count != 0) throw new System.InvalidOperationException("Shell");
                    Strike(torso, null);
                    Strike(shield, PilotSide.Left);
                    Strike(blade, PilotSide.Right);
                    if (output.Sent != 2) throw new System.InvalidOperationException("Expected both arms");
                    Strike(fist, PilotSide.Right);
                }
                finally
                {
                    ArenaWreck.BuildingBroken -= Record;
                    Object.DestroyImmediate(input.gameObject);
                    arena.RestoreAll();
                }
            }
        }

        // 기존 고로 쪽으로 밀었을 때와 원래 출발점에서의 두 경로를 비교한다. 맵, 자산, 원래 파괴 시험의 출력은 저장하거나 덮어쓰지 않는다.
        public static void CheckWeight()
        {
            if (!Application.isBatchMode || Application.isPlaying) throw new System.InvalidOperationException("Edit mode batch only");
            var scene = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
            var arena = ArenaWreckage.Build(scene);
            typeof(ArenaWreckage).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(arena, null);
            // 저장된 시연 씬의 설정을 읽되, 시험용 카메라에는 조종석이 겹치지 않게 내린다.
            var play = EditorSceneManager.OpenScene("Assets/_Anseong/Scenes/Sandbox/BossAct1_OnMap.unity", OpenSceneMode.Additive);
            var server = Object.FindFirstObjectByType<SkirmishServer>(FindObjectsInactive.Include);
            var settings = (SkirmishSettings)typeof(SkirmishServer).GetField("settings", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(server);
            EditorSceneManager.CloseScene(play, true);
            if (!settings.Exhibition || settings.demoBossHealth <= 0f || settings.demoDamageTaken <= 0f)
                throw new System.Exception("1인 시연 설정 누락");
            var camera = new GameObject("Weight check").AddComponent<Camera>();
            camera.fieldOfView = 70f;
            camera.farClipPlane = 4000f;
            var target = new RenderTexture(W, H, 24);
            var image = new Texture2D(W, H, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            void Save(string name)
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                image.Apply();
                File.WriteAllBytes($"Logs/Weight-{name}.png", image.EncodeToPNG());
                RenderTexture.active = null;
            }
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var start = settings.mechStart;
                var yaw = settings.mechYaw;
                var boss = settings.grunts[0].start;
                foreach (string route in new[] { "furnace", "stationary", "pursuit" })
                {
                    // 첫 경우만 고로를 보는 위치에서 시작하는 시험이다. 실제 게임의 출발 위치와 건물은 손대지 않는다.
                    bool follow = route == "pursuit";
                    bool furnace = route == "furnace";
                    settings.mechStart = furnace ? new Vector3(99f, 0f, 640f) : start;
                    settings.mechYaw = furnace ? 0f : yaw;
                    settings.grunts[0].start = furnace ? settings.mechStart + Vector3.forward * 22f : boss;
                    var session = new SkirmishSession(settings) { Solo = true, Headset = true };
                    session.SetReady(true, true);
                    session.Tick(0.02f);
                    var st = session.State;
                    ArenaWreck.Present(st, null);
                    session.SkipStage();
                    ArenaWreck.Present(st, null);
                    if (furnace) foreach (var b in arena.Buildings) AwakeMethod.Invoke(b, null);
                    Physics.SyncTransforms();
                    if (arena.Buildings.Count != Shots.Length || arena.GetComponentsInChildren<IndustrialDestruction>(true).Length != Shots.Length ||
                        arena.Buildings.Any(b => b.FailedCount != 0))
                        throw new System.Exception("기존 맵 외 구조물이 생겼거나 새 판 복구 실패");
                    session.SkipStage();
                    session.Tick(0.02f);
                    if (furnace)
                    {
                        for (int j = 0; j < 150 && st.gruntStep == GruntStep.Approach; j++) session.Tick(0.02f);
                        session.SkipStage();
                    }
                    int seq = 0;
                    float wait = 0f;
                    bool collided = false, braced = false;
                    for (int i = 0; i < 15000 && st.phase == SkirmishPhase.Fighting; i++)
                    {
                        bool opening = st.gruntStep == GruntStep.Stagger && !st.bossDriven;
                        if (!opening) wait = 0f;
                        else if ((wait += 0.02f) > 0.68f) { seq++; wait = 0f; }
                        var to = st.gruntPosition - st.mech;
                        session.SetMech(new MechInput { guard = !opening, guardSide = st.gruntSide, guardDirection = to,
                            move = follow && st.pursuit != 0 ? to.normalized : Vector3.zero, punchSeq = seq, punchDamage = 25f });
                        session.Tick(0.02f);
                        foreach (var e in session.Events)
                        {
                            if (e.Kind != SkirmishEventKind.BossBraced) continue;
                            braced = true;
                            Debug.Log($"[Weight] {route}, 기체 {st.mech}, 충돌 {e.Id}, {e.From} → {e.To}");
                            if (e.Id == 0) continue;
                            camera.transform.position = st.mech + Vector3.up * 30f;
                            camera.transform.LookAt(e.To);
                            Save($"{route}-before");
                            collided = true;
                        }
                        int before = arena.Buildings.Sum(b => b.FailedCount);
                        ArenaWreck.Present(st, session.Events);
                        if (!collided) continue;
                        if (arena.Buildings.Sum(b => b.FailedCount) <= before) throw new System.Exception("몸통 충돌에 떨어진 조각 없음");
                        for (int frame = 0; frame < 72; frame++)
                        {
                            foreach (var b in arena.Buildings) if (b.FailedCount > 0) FixedMethod.Invoke(b, null);
                            Physics.Simulate(Time.fixedDeltaTime);
                        }
                        Save($"{route}-after");
                        break;
                    }
                    if (!braced || (furnace && !collided)) throw new System.Exception($"{route} 강타 검증 실패");
                }
                Debug.Log("[Weight] PASS");
            }
            finally
            {
                Physics.simulationMode = mode;
                camera.targetTexture = null;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        [MenuItem("Anseong/Wreckage/Check destructible buildings")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
            var report = new List<string>();
            Fit(scene, report);

            var cameraObject = new GameObject("Wreckage check camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 4000f;
            var target = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var image = new Texture2D(W, H, TextureFormat.RGB24, false);
            camera.targetTexture = target;

            void Save(string path)
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            void Look(Shot shot) => camera.transform.SetPositionAndRotation(shot.eye, Quaternion.LookRotation(shot.look - shot.eye));

            string root = "Logs/Wreckage";
            if (Directory.Exists(root)) Directory.Delete(root, true);
            foreach (var shot in Shots)
            {
                Directory.CreateDirectory($"{root}/{shot.name}");
                Look(shot);
                Save($"{root}/{shot.name}/1_map.png");
            }

            var wreckage = ArenaWreckage.Build(scene);
            if (wreckage == null) { Debug.LogError("[WreckageCheck] 건물을 갈아 끼우지 못했다(Resources/ArenaWreckageSet?)."); return; }
            foreach (var b in wreckage.Buildings) AwakeMethod.Invoke(b, null);
            ArenaWreck.Ray = ArenaWreckage.CastRay;
            var mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            var systems = wreckage.GetComponentsInChildren<ParticleSystem>(true);
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;

            try
            {
                foreach (var shot in Shots)
                {
                    IndustrialDestruction building = null;
                    foreach (var b in wreckage.Buildings) if (b.name.StartsWith(shot.name.Substring(0, 3))) building = b;
                    if (building == null) { report.Add($"{shot.name}: 갈아 끼운 판이 없다"); continue; }
                    Look(shot);
                    Save($"{root}/{shot.name}/2_destructible.png");

                    // 포탄 두 발(0초, 1.5초): 싸움터의 fire에서 가슴 높이 언저리의 가까운 조각을 겨눈다. 건물까지의 거리는 게임과 같이 ArenaWreck이 잰다.
                    var first = Nearest(building, shot.fire, null);
                    int frame = 0;
                    for (int step = 0; step < 175; step++)
                    {
                        if (step == 0 || step == 75)
                        {
                            var aim = step == 0 ? first : Nearest(building, shot.fire, first);
                            string which = step == 0 ? "첫" : "둘째";
                            if (aim == null) { report.Add($"{shot.name}: {which} 포탄이 겨눌 조각이 없다"); continue; }
                            var direction = (aim.Value - shot.fire).normalized;
                            float wall = ArenaWreck.Distance(shot.fire, direction, ArenaWreck.ShellReach);
                            if (wall < 0f) { report.Add($"{shot.name}: {which} 포탄이 건물을 못 찾음"); continue; }
                            var point = shot.fire + direction * wall;
                            int before = building.FailedCount;
                            wreckage.ShellHit(point, direction);
                            report.Add($"{shot.name}: {which} 포탄 {wall:0.0}m 앞 {point.y:0}m 높이에 닿음 → 새로 떨어진 조각 {building.FailedCount - before}");
                        }
                        foreach (var b in wreckage.Buildings) FixedMethod.Invoke(b, null);
                        Physics.Simulate(dt);
                        foreach (var ps in systems) if (ps.particleCount > 0 || ps.isPlaying) ps.Simulate(dt, false, false, false);
                        if (step % 2 == 0) Save($"{root}/{shot.name}/f{frame++:0000}.png");
                    }
                    Save($"{root}/{shot.name}/3_after.png");
                    report.Add($"{shot.name}: 3.5초 뒤 떨어진 조각 {building.FailedCount}/{building.TotalCount}, 아직 움직이는 조각 {building.ActiveBodies}");
                }

                wreckage.RestoreAll();
                foreach (var shot in Shots)
                {
                    Look(shot);
                    Save($"{root}/{shot.name}/4_restored.png");
                }
                foreach (var b in wreckage.Buildings) report.Add($"되돌린 뒤 {b.name}: 떨어진 조각 {b.FailedCount}, 움직이는 조각 {b.ActiveBodies}");
            }
            finally
            {
                Physics.simulationMode = mode;
                ArenaWreck.Ray = null;
                RenderTexture.active = null;
            }
            File.WriteAllLines($"{root}/report.txt", report);
            foreach (var line in report) Debug.Log("[WreckageCheck] " + line);
        }

        /// <summary>fire에서 가까운, 높이 12~34m에 가운데가 있는 조각의 가운데. not이 있으면 그것에서 10~30m 떨어진 것 중에서.</summary>
        static Vector3? Nearest(IndustrialDestruction building, Vector3 fire, Vector3? not)
        {
            Vector3? best = null; float bestDistance = float.MaxValue;
            foreach (var piece in building.pieces)
            {
                if (piece == null || piece.box == null || !piece.box.enabled) continue;
                var c = piece.box.bounds.center;
                if (c.y < 12f || c.y > 34f) continue;
                if (not != null) { float apart = Vector3.Distance(c, not.Value); if (apart < 10f || apart > 30f) continue; }
                float d = Vector3.Distance(c, fire);
                if (d < bestDistance) { bestDistance = d; best = c; }
            }
            return best;
        }

        // ── 맞추기: 키트 판을 얼마나 돌려야 맵 건물과 맞는가 ──

        static void Fit(Scene scene, List<string> report)
        {
            var set = Resources.Load<ArenaWreckageSet>("ArenaWreckageSet");
            if (set == null) return;
            var roots = scene.GetRootGameObjects();
            bool changed = false;
            for (int s = 0; s < set.sites.Length; s++)
            {
                var site = set.sites[s];
                GameObject original = null;
                foreach (var r in roots) if (r.name == site.mapName && r.activeSelf) original = r;
                var kit = site.prefab != null ? site.prefab.GetComponent<IndustrialDestruction>() : null;
                if (original == null || kit == null || kit.intact == null) continue;
                var frame = Matrix4x4.TRS(original.transform.position, original.transform.rotation, Vector3.one).inverse;
                var have = Points(original.GetComponentsInChildren<MeshFilter>(), frame);
                var kitPoints = Points(new[] { kit.intact.GetComponent<MeshFilter>() }, site.prefab.transform.worldToLocalMatrix);
                if (have.Count == 0 || kitPoints.Count == 0) { report.Add($"맞추기 {site.mapName}: 꼭짓점을 못 읽음(맵 {have.Count}, 키트 {kitPoints.Count})"); continue; }
                var want = Grid(have, out var haveSize);
                float bestScore = float.MaxValue; int bestYaw = 0; bool bestMirror = false;
                var line = new System.Text.StringBuilder($"맞추기 {site.mapName}:");
                foreach (bool mirror in new[] { false, true })
                    for (int yaw = 0; yaw < 360; yaw += 90)
                    {
                        var turn = Matrix4x4.Rotate(Quaternion.Euler(0f, yaw, 0f)) * Matrix4x4.Scale(new Vector3(mirror ? -1f : 1f, 1f, 1f));
                        var turned = new List<Vector3>(kitPoints.Count);
                        foreach (var p in kitPoints) turned.Add(turn.MultiplyPoint3x4(p));
                        var got = Grid(turned, out var gotSize);
                        float score = 0f;
                        for (int i = 0; i < want.Length; i++) score += Mathf.Abs(want[i] - got[i]);
                        score /= want.Length;
                        // 가로세로 비가 다르면(90도 돌림) 벌점.
                        score += 0.2f * Mathf.Abs(Mathf.Log((haveSize.x / haveSize.z) / (gotSize.x / gotSize.z)));
                        line.Append($" {(mirror ? "거울" : "")}{yaw}={score:0.000}");
                        if (score < bestScore) { bestScore = score; bestYaw = yaw; bestMirror = mirror; }
                    }
                line.Append($" → {(bestMirror ? "거울 " : "")}{bestYaw}도");
                report.Add(line.ToString());
                if (bestMirror) { report.Add($"맞추기 {site.mapName}: 거울에 비친 것이 가장 맞다. 돌림으로는 못 맞춘다(그대로 둔다)."); continue; }
                if (!Mathf.Approximately(site.yaw, bestYaw)) { site.yaw = bestYaw; set.sites[s] = site; changed = true; }
            }
            if (changed)
            {
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssets();
                report.Add("맞추기: Resources/ArenaWreckageSet의 돌림을 고쳐 저장함");
            }
        }

        static List<Vector3> Points(IEnumerable<MeshFilter> filters, Matrix4x4 toFrame)
        {
            var points = new List<Vector3>();
            var buffer = new List<Vector3>();
            foreach (var filter in filters)
            {
                if (filter == null || filter.sharedMesh == null) continue;
                try { filter.sharedMesh.GetVertices(buffer); }
                catch (System.Exception e) { Debug.LogWarning($"[WreckageCheck] {filter.name}의 꼭짓점을 못 읽음: {e.Message}"); continue; }
                var m = toFrame * filter.transform.localToWorldMatrix;
                int stride = Mathf.Max(1, buffer.Count / 120000);
                for (int i = 0; i < buffer.Count; i += stride) points.Add(m.MultiplyPoint3x4(buffer[i]));
            }
            return points;
        }

        /// <summary>위에서 본 높이 지도(칸마다 가장 높은 꼭짓점, 범위로 0~1에 맞춤).</summary>
        static float[] Grid(List<Vector3> points, out Vector3 size)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) bounds.Encapsulate(p);
            size = Vector3.Max(bounds.size, Vector3.one * 0.001f);
            var grid = new float[Cells * Cells];
            foreach (var p in points)
            {
                int i = Mathf.Clamp((int)((p.x - bounds.min.x) / size.x * Cells), 0, Cells - 1);
                int j = Mathf.Clamp((int)((p.z - bounds.min.z) / size.z * Cells), 0, Cells - 1);
                float h = (p.y - bounds.min.y) / size.y;
                if (h > grid[j * Cells + i]) grid[j * Cells + i] = h;
            }
            return grid;
        }
    }
}
