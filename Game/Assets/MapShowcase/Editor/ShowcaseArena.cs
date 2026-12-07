using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Anseong.Skirmish;

namespace Anseong.MapShowcase.Editor
{
    /// <summary>
    /// 싸움터(고로 앞 동서 통로)에서 게임이 쓰는 것들: 출격 격납고와 셔터, 던질 파이프와 쇳덩이, 쓰러지는 크레인, 땅 자국.
    /// </summary>
    public static class ShowcaseArena
    {
        const string ScenePath = "Assets/MapShowcase/Scenes/Steelworks35m_Showcase.unity";

        static float F(string key, float def) { return float.Parse(ShowcaseCapture.Arg(key, def.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture); }

        static Transform Owner(Transform t)
        {
            while (t.parent != null && t.parent.parent != null) t = t.parent;
            return t;
        }

        static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

        /// <summary>위에서 내려다본 그림 한 장(정사영). 가운데와 세로 절반 길이를 준다.</summary>
        public static void TopView(string file, float cx, float cz, float half, int width = 2400, int height = 1350)
        {
            var go = new GameObject("Arena top camera");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = half;
            cam.transform.position = new Vector3(cx, 500f, cz);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 1f; cam.farClipPlane = 700f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        }

        public static void Shot(string file, Vector3 eye, Vector3 look, float fov)
        {
            var go = new GameObject("Arena shot camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.5f; cam.farClipPlane = 6000f;
            cam.transform.position = eye; cam.transform.rotation = Quaternion.LookRotation(look - eye, Vector3.up);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(file, tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        }

        /// <summary>통로와 그 둘레에 무엇이 어디에 있는지 적고, 위에서 본 그림을 찍는다. -out 폴더</summary>
        public static void Survey()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ShowcaseForecourt.HideReviewRoots();
            string folder = ShowcaseCapture.Arg("-out", "Logs/arena");
            Directory.CreateDirectory(folder);
            var groups = new Dictionary<Transform, Bounds>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer) continue;
                var o = Owner(r.transform);
                if (groups.TryGetValue(o, out var b)) { b.Encapsulate(r.bounds); groups[o] = b; } else groups[o] = r.bounds;
            }
            var sb = new StringBuilder();
            float x0 = F("-x0", -330f), x1 = F("-x1", 380f), z0 = F("-z0", 470f), z1 = F("-z1", 790f);
            sb.AppendLine($"# 둘레 X {x0}~{x1}, Z {z0}~{z1} 에 걸친 것 (작은 것 빼고). 통로는 X -150~255, Z 600~666");
            foreach (var kv in groups.OrderBy(k => k.Value.center.x))
            {
                var b = kv.Value;
                bool near = b.max.x > x0 && b.min.x < x1 && b.max.z > z0 && b.min.z < z1;
                string n = kv.Key.name.ToLowerInvariant();
                bool named = n.Contains("hangar") || n.Contains("b01") || n.Contains("crane") || n.Contains("pipe");
                if (!near && !named) continue;
                if (b.size.x > 1500f || b.size.z > 1500f) continue;
                if (!named && b.size.magnitude < 6f) continue;
                bool inLane = b.max.x > -150f && b.min.x < 255f && b.max.z > 600f && b.min.z < 666f && b.min.y < 30f;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}{1} | X {2:0}~{3:0} Z {4:0}~{5:0} Y {6:0.0}~{7:0.0} | rotY {8:0}",
                    inLane ? "[통로] " : "", Path(kv.Key), b.min.x, b.max.x, b.min.z, b.max.z, b.min.y, b.max.y, kv.Key.eulerAngles.y));
            }
            File.WriteAllText(folder + "/survey.txt", sb.ToString());
            TopView(folder + "/top-arena.png", 25f, 630f, 200f);
            TopView(folder + "/top-wide.png", 60f, 330f, 480f);
            Debug.Log("[Arena] SURVEY DONE " + folder);
        }

        /// <summary>진짜 모델이 아닌 것(기본 도형이나 코드로 만든 덩어리)이 얼마나 남았는지 센다. -out 폴더</summary>
        public static void Lumps()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ShowcaseForecourt.HideReviewRoots();
            string folder = ShowcaseCapture.Arg("-out", "Logs/arena");
            Directory.CreateDirectory(folder);
            var rows = new Dictionary<string, (int n, int near, float big, string sample)>();
            var list = new List<string>(); var farBig = new List<string>();
            int total = 0, real = 0, off = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                if (r.name == "SC_ContactShadow" || r.name == "SC_Shadow") continue;
                if (!r.enabled) { off++; continue; }
                total++;
                string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
                string kind;
                if (path.StartsWith("Library/") || path.StartsWith("Resources/")) kind = "기본 도형(" + mf.sharedMesh.name + ")";
                else if (path == "") kind = "장면에 든 코드 메쉬";
                else if (path.StartsWith("Assets/Map35/Meshes")) kind = "코드로 만든 메쉬(Map35/Meshes)";
                else if (path.StartsWith("Assets/LegacySteelworks")) kind = "코드로 만든 메쉬(Legacy)";
                else { real++; continue; }
                var m = r.sharedMaterial; bool tex = m != null && m.HasProperty("_MainTex") && m.mainTexture != null;
                var b = r.bounds; bool flat = b.size.y < 0.6f && b.max.y < 1f;
                bool near = b.max.x > -230f && b.min.x < 340f && b.max.z > 480f && b.min.z < 800f;
                var o = Owner(r.transform);
                string key = (o.parent ? o.parent.name : o.name) + " | " + kind + (flat ? " | 바닥" : " | 서 있음") + (tex ? " | 그림 있음" : " | 단색");
                rows.TryGetValue(key, out var v);
                float size = b.size.magnitude;
                if (near && size > v.big) { v.big = size; v.sample = Path(r.transform) + string.Format(CultureInfo.InvariantCulture, " X {0:0}~{1:0} Z {2:0}~{3:0} 높이 {4:0.0}", b.min.x, b.max.x, b.min.z, b.max.z, b.max.y); }
                v.n++; if (near) v.near++;
                string line = string.Format(CultureInfo.InvariantCulture, "{0} | X {1:0}~{2:0} Z {3:0}~{4:0} 높이 {5:0.0}~{6:0.0} | {7} | {8}", Path(r.transform), b.min.x, b.max.x, b.min.z, b.max.z, b.min.y, b.max.y, mf.sharedMesh.name, tex ? "그림" : "단색");
                if (near && !flat) list.Add(line);
                if (!near && !flat && size > 25f) farBig.Add(line);
                rows[key] = v;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"켜진 모델 {total}, 그중 받아 온 진짜 모델 {real}, 덩어리 {total - real}. 꺼 둔 것 {off}");
            sb.AppendLine("무리 | 종류 | 모양 | 재질 | 개수 | 싸움터 둘레(X -230~340, Z 480~800) 안 | 그 안에서 가장 큰 것");
            foreach (var kv in rows.OrderByDescending(k => k.Value.near))
                sb.AppendLine($"{kv.Key} | {kv.Value.n} | {kv.Value.near} | {kv.Value.sample}");
            sb.AppendLine("\n# 싸움터 둘레에 서 있는 덩어리 전부"); foreach (var l in list.OrderBy(x => x)) sb.AppendLine(l);
            sb.AppendLine("\n# 먼 곳의 큰 덩어리(대각선 25 넘는 것)"); foreach (var l in farBig.OrderBy(x => x)) sb.AppendLine(l);
            File.WriteAllText(folder + "/lumps.txt", sb.ToString());
            Shot(folder + "/lump-pipes-east.png", new Vector3(215, 14, 600), new Vector3(246, 7, 640), 60);
            Shot(folder + "/lump-pipes-west.png", new Vector3(-170, 14, 600), new Vector3(-210, 6, 650), 60);
            Shot(folder + "/lump-crane.png", new Vector3(100, 30, 632), new Vector3(92, 45, 555), 75);
            Shot(folder + "/lump-truck.png", new Vector3(30, 8, 650), new Vector3(12, 2, 635), 50);
            Shot(folder + "/lump-fallen-steel.png", new Vector3(235, 8, 500), new Vector3(254, 1, 484), 50);
            Shot(folder + "/lump-lamps.png", new Vector3(300, 12, 600), new Vector3(333, 6, 580), 50);
            Shot(folder + "/lump-robot-east.png", new Vector3(100, 30, 632), new Vector3(260, 20, 640), 75);
            Shot(folder + "/lump-robot-west.png", new Vector3(100, 30, 632), new Vector3(-100, 15, 632), 75);
            Debug.Log("[Arena] LUMPS DONE");
        }

        // ---------- 덩어리로 남아 있던 것을 받아 둔 모델로 바꾼다

        const string HiddenList = "Assets/MapShowcase/Lighting/SC_ArenaHidden.txt";
        const string ReplacedHolder = "SC_Replaced";
        /// 이보다 동쪽은 등장 영상의 기준 사진(스토리보드)에 찍히는 곳이다. 거기 있는 것은 사진과 달라지지 않게 그대로 둔다.
        public const float StoryEast = 150f;

        static GameObject CloneProp(string name, Transform holder, Vector3 position, float yaw, bool solid)
        {
            var props = GameObject.Find("SC_Props");
            Transform source = null;
            if (props != null) foreach (Transform t in props.transform) if (t.name == name) { source = t; break; }
            if (source == null) { Debug.LogWarning("[Arena] 소품이 없습니다: " + name); return null; }
            var go = Object.Instantiate(source.gameObject, holder);
            go.name = name; go.SetActive(true);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            if (!solid) foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return go;
        }

        /// <summary>
        /// 싸움터 둘레에 덩어리로 남아 있던 것을 치우고 받아 둔 모델을 놓는다: 도로 위 트럭, 가로등, 쓰러진 철골, 가는 배관 줄.
        /// 배관 줄은 한 덩어리 모델이 맵 전체를 도는 것이라 통째로 끄고, 싸움터에서 보이는 구간(서쪽 X -210, 동쪽 X 245, 북쪽 Z 800)에만
        /// 배관 다리 모델을 30 간격으로 잇는다. 벽돌 건물 앞(Z 590~700)과 서쪽 도로 위는 비워 둔다(보스가 나오는 길, 통로 안에 새로 걸리는 것 없음).
        /// 다시 돌려도 된다: 먼저 지난번에 끈 것을 켜고 놓은 것을 지운다.
        /// </summary>
        public static void ReplaceLumpsOpen()
        {
            var old = GameObject.Find(ReplacedHolder); if (old != null) Object.DestroyImmediate(old);
            if (File.Exists(HiddenList))
            {
                var lines = File.ReadAllLines(HiddenList).Where(l => l.Length > 0).ToArray();
                var ids = new GlobalObjectId[lines.Length];
                for (int i = 0; i < lines.Length; i++) GlobalObjectId.TryParse(lines[i], out ids[i]);
                var found = new Object[lines.Length];
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
                foreach (var o in found) if (o is GameObject g) g.SetActive(true);
            }
            var holder = new GameObject(ReplacedHolder).transform;
            var hidden = new List<string>();
            var lamps = new List<Vector3>(); var loops = new List<Transform>();
            string[] pipeNames = { "Integration western process return", "Integration eastern process supply", "Integration utility trestle", "Integration branch saddle",
                "Integration plant utility branch", "Integration isolated process pipe end" };
            int nPipe = 0, nSteel = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                string n = t.name; bool hide = false;
                if (n == "Z3C burned supply truck") hide = true;
                else if (n.StartsWith("broken service lamp")) { var r = t.GetComponentInChildren<Renderer>(); if (r != null && r.bounds.center.x < StoryEast) { hide = true; lamps.Add(new Vector3(r.bounds.center.x, 0f, r.bounds.center.z)); } }
                else if (n.StartsWith("fallen buckled steel")) { hide = true; nSteel++; }
                else if (pipeNames.Any(k => n.StartsWith(k)))
                {
                    var r = t.GetComponent<Renderer>(); if (r == null) continue;
                    // 맵을 한 바퀴 도는 한 덩어리 배관은 끄고, 영상 구도에 찍히는 동쪽 부분만 잘라 그대로 남긴다
                    if (n.StartsWith("Integration western process return")) { hide = true; loops.Add(t); }
                    else if (r.bounds.center.x < StoryEast) hide = true;
                    if (hide) nPipe++;
                }
                if (!hide) continue;
                hidden.Add(GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString());
            }
            int kept = 0;
            foreach (var loop in loops)
            {
                var mf = loop.GetComponent<MeshFilter>(); var src = mf != null ? mf.sharedMesh : null;
                if (src == null || !src.isReadable) { Debug.LogWarning("[Arena] 배관 메쉬를 읽을 수 없습니다: " + loop.name); continue; }
                var l2w = loop.localToWorldMatrix; var vs = src.vertices; var east = new bool[vs.Length];
                for (int i = 0; i < vs.Length; i++) east[i] = l2w.MultiplyPoint3x4(vs[i]).x > StoryEast;
                var cut = Object.Instantiate(src);
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    var tri = src.GetTriangles(sub); var keep = new List<int>();
                    for (int i = 0; i < tri.Length; i += 3) if (east[tri[i]] && east[tri[i + 1]] && east[tri[i + 2]]) { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                    cut.SetTriangles(keep, sub);
                }
                cut.RecalculateBounds();
                var piece = Piece("Thin pipe east " + kept, holder, SavedMesh("SC_ThinPipeEast_" + kept, cut), null);
                piece.GetComponent<MeshRenderer>().sharedMaterials = loop.GetComponent<Renderer>().sharedMaterials;
                piece.transform.SetPositionAndRotation(loop.position, loop.rotation); piece.transform.localScale = loop.lossyScale;
                kept++;
            }
            // 끄는 것은 다 모은 뒤에(찾는 도중에 끄면 자식이 빠진다)
            {
                var ids = new GlobalObjectId[hidden.Count];
                for (int i = 0; i < hidden.Count; i++) GlobalObjectId.TryParse(hidden[i], out ids[i]);
                var found = new Object[hidden.Count];
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
                foreach (var o in found) if (o is GameObject g) g.SetActive(false);
            }
            File.WriteAllLines(HiddenList, hidden); AssetDatabase.ImportAsset(HiddenList);

            // 도로 한가운데 있던 트럭은 걸어 나오는 길 밖(도로 북쪽 가장자리)에 덤프트럭으로
            CloneProp("Prop_DumpTruck", holder, new Vector3(30f, 0.02f, 656f), 80f, true);
            foreach (var at in lamps) CloneProp("Prop_LightMast", holder, at, 90f, true);
            int bridges = 0;
            // 배관 다리는 영상 구도에 안 찍히는 서쪽에만: 서쪽 줄은 끊김 없이, 북쪽 줄은 X 135까지(그 동쪽은 원래의 가는 배관)
            for (float z = 495f; z <= 796f; z += 30f) { CloneProp("Prop_PipeBridge", holder, new Vector3(-210f, 0.02f, z), 0f, false); bridges++; }
            for (float x = -195f; x <= 136f; x += 30f) { CloneProp("Prop_PipeBridge", holder, new Vector3(x, 0.02f, 800f), 90f, false); bridges++; }
            Debug.Log($"[Arena] REPLACED lumps: pipe pieces off {nPipe}, steel off {nSteel}, lamps {lamps.Count}, pipe bridges {bridges}, hidden {hidden.Count}");
        }

        public static void ReplaceLumps()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            ReplaceLumpsOpen();
            ShowcasePerf.ApplyOpen();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("[Arena] REPLACE SAVED");
        }

        /// <summary>바꾼 자리를 같은 눈 자리에서 찍는다. -out 폴더 -tag 이름</summary>
        public static void LumpShots()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ShowcaseForecourt.HideReviewRoots();
            string folder = ShowcaseCapture.Arg("-out", "Logs/arena"), tag = ShowcaseCapture.Arg("-tag", "after");
            Directory.CreateDirectory(folder);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);
            Shot($"{folder}/{tag}-1-pipes-east.jpg", new Vector3(215, 14, 600), new Vector3(246, 7, 640), 60);
            Shot($"{folder}/{tag}-2-pipes-west.jpg", new Vector3(-170, 14, 600), new Vector3(-210, 6, 650), 60);
            Shot($"{folder}/{tag}-3-truck.jpg", new Vector3(40, 8, 625), new Vector3(22, 2, 642), 60);
            Shot($"{folder}/{tag}-4-lamps.jpg", new Vector3(300, 12, 600), new Vector3(333, 6, 580), 50);
            Shot($"{folder}/{tag}-5-robot-east.jpg", new Vector3(100, 30, 632), new Vector3(260, 20, 645), 75);
            Shot($"{folder}/{tag}-6-robot-northwest.jpg", new Vector3(100, 30, 632), new Vector3(-80, 15, 760), 75);
            Shot($"{folder}/{tag}-7-robot-west.jpg", new Vector3(100, 30, 632), new Vector3(-100, 15, 632), 75);
            Shot($"{folder}/{tag}-8-boss-exit.jpg", new Vector3(218, 10, 660), new Vector3(276, 22, 660), 60);
            Debug.Log("[Arena] LUMP SHOTS DONE");
        }

        // ---------- 출격 격납고, 셔터, 걸어 나오는 길

        const string ArenaHolder = "SC_Arena";
        const string ClearedList = "Assets/MapShowcase/Lighting/SC_ArenaCleared.txt";
        const string R = "Assets/MapShowcase";
        public const float DoorX = -20f;            // 셔터가 있는 자리. 문은 동쪽(+X)을 본다
        public const float StartBehindDoor = 14f;   // 로봇이 셔터에서 이만큼 안쪽에 서서 시작한다

        static void RestoreHidden(string file)
        {
            if (!File.Exists(file)) return;
            var lines = File.ReadAllLines(file).Where(l => l.Length > 0).ToArray();
            var ids = new GlobalObjectId[lines.Length];
            for (int i = 0; i < lines.Length; i++) GlobalObjectId.TryParse(lines[i], out ids[i]);
            var found = new Object[lines.Length];
            GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
            foreach (var o in found) if (o is GameObject g) g.SetActive(true);
        }

        static void Hide(string file, IEnumerable<GameObject> things)
        {
            var list = things.Distinct().ToList();
            var ids = list.Select(g => GlobalObjectId.GetGlobalObjectIdSlow(g).ToString()).ToList();
            foreach (var g in list) g.SetActive(false);
            File.WriteAllLines(file, ids); AssetDatabase.ImportAsset(file);
        }

        static Material SavedMaterial(string name, Material made)
        {
            string path = $"{R}/Materials/{name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = made.shader; old.CopyPropertiesFromMaterial(made); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(made, path); return made;
        }

        static Mesh SavedMesh(string name, Mesh made)
        {
            string path = $"{R}/Meshes/{name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { old.Clear(); EditorUtility.CopySerialized(made, old); old.name = name; EditorUtility.SetDirty(old); return old; }
            made.name = name; AssetDatabase.CreateAsset(made, path); return made;
        }

        class Quads
        {
            public List<Vector3> v = new List<Vector3>(); public List<Vector2> uv = new List<Vector2>(); public List<int> t = new List<int>();
            /// 네 점을 a→b→c→d로 주면 그 차례가 시계 방향으로 보이는 쪽이 앞이다. 그림은 tile 미터에 한 장.
            public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float tile)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                float w = (b - a).magnitude / tile, h = (d - a).magnitude / tile;
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(w, 0)); uv.Add(new Vector2(w, h)); uv.Add(new Vector2(0, h));
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            public Mesh Build()
            {
                var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); return m;
            }
        }

        static GameObject Piece(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>
        /// 출격 격납고. 영상용 격납고(남쪽, B01)와 같은 모델을 통로 서쪽 도로 위에 문이 동쪽을 보게 하나 더 세운다.
        /// 겉은 받아 둔 격납고 모델의 껍데기, 안은 받아 둔 공장 벽돌 재질을 어둡게 입힌 벽과 천장, 문에는 값 하나로 오르내리는 셔터.
        /// 틀(Sortie hangar)의 원점은 셔터 한가운데의 땅이고 +z가 문 밖이다.
        /// </summary>
        static void SortieHangar(Transform holder, ArenaParts parts)
        {
            var frame = new GameObject("Sortie hangar").transform; frame.SetParent(holder, false);
            frame.SetPositionAndRotation(new Vector3(DoorX, 0f, ShowcaseForecourt.Robot.z), Quaternion.Euler(0f, 90f, 0f));

            // 겉: 남쪽 격납고의 모델 자리(셔터 기준)를 그대로 옮긴다
            var source = GameObject.Find("B01_Hangar");
            var model = source != null ? source.transform.Find("model") : null;
            var shellMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{R}/Meshes/B01_Hangar_Shell.asset");
            var shellMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{R}/Buildings/B01_Hangar/B01_Hangar.mat");
            if (model == null || shellMesh == null || shellMaterial == null) { Debug.LogError("[Arena] 격납고 모델을 찾지 못했습니다"); return; }
            var oldDoor = new Vector3(0f, 0f, 3.3f);
            var shell = Piece("Sortie hangar shell", frame, shellMesh, shellMaterial);
            shell.transform.localPosition = model.position - oldDoor; shell.transform.localRotation = model.rotation; shell.transform.localScale = model.lossyScale;

            // 안: 안쪽을 보는 벽·천장·문틀. 안쪽 치수는 남쪽 격납고의 안(폭 60, 깊이 56, 높이 48)과 같다
            const float half = 29.6f, front = -2.3f, back = -58f, top = 47.5f, doorHalf = 12.5f, doorTop = 37.5f, tile = 9f;
            var brick = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/ExternalReferenceCandidate/Materials/SOURCE_modular_factory_facade__modular_factory_facade_brick.mat");
            var trim = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/ExternalReferenceCandidate/Materials/SOURCE_modular_factory_facade__modular_factory_facade_trim_01.mat");
            float dim = F("-hangarDim", 0.42f);
            Material Dark(string name, Material from, float k)
            {
                var m = new Material(from != null ? from : new Material(Shader.Find("Standard")));
                m.color = new Color(k, k, k); m.SetFloat("_Glossiness", 0.15f);
                if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 0.2f);
                return SavedMaterial(name, m);
            }
            var wallMaterial = Dark("SC_HangarInsideWall", brick, dim);
            var roofMaterial = Dark("SC_HangarInsideRoof", trim, dim * 0.7f);
            var walls = new Quads();
            // 뒤벽, 왼벽(-x), 오른벽(+x): 안에서 보이게
            walls.Add(new Vector3(-half, 0, back), new Vector3(half, 0, back), new Vector3(half, top, back), new Vector3(-half, top, back), tile);
            walls.Add(new Vector3(-half, 0, front), new Vector3(-half, 0, back), new Vector3(-half, top, back), new Vector3(-half, top, front), tile);
            walls.Add(new Vector3(half, 0, back), new Vector3(half, 0, front), new Vector3(half, top, front), new Vector3(half, top, back), tile);
            // 앞벽(문 양옆과 문 위)
            walls.Add(new Vector3(half, 0, front), new Vector3(doorHalf, 0, front), new Vector3(doorHalf, top, front), new Vector3(half, top, front), tile);
            walls.Add(new Vector3(-doorHalf, 0, front), new Vector3(-half, 0, front), new Vector3(-half, top, front), new Vector3(-doorHalf, top, front), tile);
            walls.Add(new Vector3(doorHalf, doorTop, front), new Vector3(-doorHalf, doorTop, front), new Vector3(-doorHalf, top, front), new Vector3(doorHalf, top, front), tile);
            // 문틀의 안쪽 면(벽 두께 2.3)
            walls.Add(new Vector3(doorHalf, 0, front), new Vector3(doorHalf, 0, 0.6f), new Vector3(doorHalf, doorTop, 0.6f), new Vector3(doorHalf, doorTop, front), tile);
            walls.Add(new Vector3(-doorHalf, 0, 0.6f), new Vector3(-doorHalf, 0, front), new Vector3(-doorHalf, doorTop, front), new Vector3(-doorHalf, doorTop, 0.6f), tile);
            walls.Add(new Vector3(-doorHalf, doorTop, front), new Vector3(doorHalf, doorTop, front), new Vector3(doorHalf, doorTop, 0.6f), new Vector3(-doorHalf, doorTop, 0.6f), tile);
            Piece("Sortie hangar inside walls", frame, SavedMesh("SC_SortieHangar_Walls", walls.Build()), wallMaterial);
            var roof = new Quads();
            roof.Add(new Vector3(-half, top, front), new Vector3(-half, top, back), new Vector3(half, top, back), new Vector3(half, top, front), tile);
            Piece("Sortie hangar inside roof", frame, SavedMesh("SC_SortieHangar_Roof", roof.Build()), roofMaterial);

            // 셔터
            var shutter = new GameObject("Arena shutter").transform; shutter.SetParent(frame, false);
            var steel = new Material(Shader.Find("Standard")) { color = new Color(0.16f, 0.17f, 0.18f) };
            steel.SetFloat("_Metallic", 0.7f); steel.SetFloat("_Glossiness", 0.4f);
            steel = SavedMaterial("SC_ShutterSteel", steel);
            void Bar(string name, Vector3 centre, Vector3 size)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.name = name; bar.transform.SetParent(shutter, false); bar.transform.localPosition = centre; bar.transform.localScale = size;
                bar.GetComponent<Renderer>().sharedMaterial = steel;
            }
            const float width = 25f;
            Bar("Guide rail left", new Vector3(-width * 0.5f - 0.3f, doorTop * 0.5f, 0f), new Vector3(0.9f, doorTop, 1.1f));
            Bar("Guide rail right", new Vector3(width * 0.5f + 0.3f, doorTop * 0.5f, 0f), new Vector3(0.9f, doorTop, 1.1f));
            Bar("Roll housing", new Vector3(0f, doorTop + 1.1f, 0f), new Vector3(width + 2.4f, 2.6f, 2.6f));
            var garage = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/ExternalReferenceCandidate/Materials/SOURCE_modular_factory_facade__modular_factory_facade_garage.mat");
            var sheetMaterial = new Material(garage != null ? garage : steel);
            // 금속성이 높으면 흐린 하늘 아래에서 거의 검게 나온다
            sheetMaterial.SetTexture("_MetallicGlossMap", null); sheetMaterial.DisableKeyword("_METALLICGLOSSMAP");
            sheetMaterial.SetFloat("_Metallic", 0.1f); sheetMaterial.SetFloat("_Glossiness", 0.3f);
            sheetMaterial = SavedMaterial("SC_Shutter", sheetMaterial);
            var curtain = new GameObject("Shutter curtain"); curtain.transform.SetParent(shutter, false);
            var sheetInside = new Material(sheetMaterial); sheetInside.color = new Color(dim * 0.8f, dim * 0.8f, dim * 0.8f);
            sheetInside = SavedMaterial("SC_ShutterInside", sheetInside);
            var curtainFilter = curtain.AddComponent<MeshFilter>(); curtain.AddComponent<MeshRenderer>().sharedMaterials = new[] { sheetMaterial, sheetInside };
            // 문으로 들어오는 빛: 문 위 안쪽에서 격납고 바닥과 로봇 앞을 비춘다. 셔터가 열린 만큼 밝아진다
            var lampObject = new GameObject("Door daylight"); lampObject.transform.SetParent(shutter, false);
            lampObject.transform.localPosition = new Vector3(0f, doorTop - 2f, -1f);
            lampObject.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -doorTop + 6f, -30f));
            var lamp = lampObject.AddComponent<Light>(); lamp.type = LightType.Spot; lamp.spotAngle = 110f; lamp.innerSpotAngle = 60f; lamp.range = 90f;
            lamp.color = new Color(0.86f, 0.9f, 1f); lamp.shadows = LightShadows.None; lamp.renderMode = LightRenderMode.ForcePixel;
            var control = shutter.gameObject.AddComponent<ArenaShutter>();
            control.Bind(curtainFilter, new[] { lamp }, F("-doorLight", 1.6f), width, doorTop);
            control.Open = 0f;

            var start = new GameObject("Robot start").transform; start.SetParent(frame, false); start.localPosition = new Vector3(0f, 0f, -StartBehindDoor);
            var door = new GameObject("Hangar door").transform; door.SetParent(frame, false);
            parts.robotStart = start; parts.hangarDoor = door; parts.shutter = control;
            var b = shell.GetComponent<Renderer>().bounds;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] sortie hangar X {0:0.0}~{1:0.0} Z {2:0.0}~{3:0.0} top {4:0.0}; door X {5}; robot start {6} faces +X; walk to robot place {7:0.0}",
                b.min.x, b.max.x, b.min.z, b.max.z, b.max.y, DoorX, start.position, ShowcaseForecourt.Robot.x - start.position.x));
        }

        /// <summary>격납고 자리와 걸어 나오는 길(문에서 로봇 자리까지, 폭 30)에 서 있는 것을 끈다. 끈 것의 이름을 적는다.</summary>
        static Rect clearExtra;

        static void ClearSortieLane()
        {
            var off = new List<GameObject>();
            bool Inside(Vector3 c) { return ShowcaseForecourt.SortieClearDistance(c.x, c.z) <= 0f; }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer) continue;
                var root = r.transform.root.name;
                if (root == ArenaHolder || root == ReplacedHolder || root == "SC_Ground" || root == "SC_Forecourt") continue;
                var b = r.bounds;
                if (b.max.y < 0.6f || b.size.x > 60f || b.size.z > 60f) continue;
                bool underChimney = clearExtra.Contains(new Vector2(b.center.x, b.center.z));
                if (!Inside(b.center) && !underChimney) continue;
                var lod = r.GetComponentInParent<LODGroup>();
                if (!underChimney && b.center.x > 50f && b.max.y < 2f) continue;   // 영상 구도에 찍히는 도로 위 승용차는 둔다(로봇이 넘어 다닌다)
                var thing = lod != null ? lod.gameObject : r.gameObject;
                if (!off.Contains(thing)) { off.Add(thing); Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] cleared {0} at X {1:0} Z {2:0}", Path(thing.transform), b.center.x, b.center.z)); }
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional || l.transform.root.name == ArenaHolder) continue;
                var p = l.transform.position;
                if (p.x > DoorX - 70f && p.x < DoorX + 2f && Mathf.Abs(p.z - ShowcaseForecourt.Robot.z) < 36f && !off.Contains(l.gameObject)) { off.Add(l.gameObject); Debug.Log("[Arena] light off " + Path(l.transform)); }
            }
            // 같은 모양의 연기 기둥이 남서쪽에 나란히 서 있어 복사한 티가 났다. 영상 구도에 안 찍히는 둘을 끈다
            var fires = GameObject.Find("SC_Fires");
            if (fires != null) foreach (Transform f in fires.transform)
                foreach (var at in new[] { new Vector2(-280f, 400f), new Vector2(-150f, 190f) })
                    if (f.gameObject.activeSelf && Vector2.Distance(new Vector2(f.position.x, f.position.z), at) < 5f) { off.Add(f.gameObject); Debug.Log("[Arena] fire off at " + at); }
            Hide(ClearedList, off);
        }

        /// <summary>싸움터에서 게임이 쓰는 것들을 다시 만든다(지난번 것을 지우고). 열려 있는 장면에.</summary>
        public static void ArenaOpen()
        {
            var old = GameObject.Find(ArenaHolder); if (old != null) Object.DestroyImmediate(old);
            RestoreHidden(ClearedList);
            var holder = new GameObject(ArenaHolder);
            var parts = holder.AddComponent<ArenaParts>();
            SortieHangar(holder.transform, parts);
            FallingCrane(holder.transform, parts);
            ClearSortieLane();
            ThrowPipes(holder.transform, parts);
            ThrowChunks(holder.transform, parts);
            SwordScar(holder.transform, parts);
            var fires = GameObject.Find("SC_Fires");
            if (fires != null) foreach (Transform f in fires.transform) Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] fire {0} active {1} at {2} scale {3}", f.name, f.gameObject.activeSelf, f.position.ToString("F0"), f.localScale.ToString("F1")));
        }

        public static void Arena()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            ReplaceLumpsOpen();
            ArenaOpen();
            ShowcasePerf.ApplyOpen();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("[Arena] ARENA SAVED");
        }

        /// <summary>조종석 눈높이에서 출격 장면을 찍는다. -out 폴더</summary>
        public static void ArenaShots()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ShowcaseForecourt.HideReviewRoots();
            string folder = ShowcaseCapture.Arg("-out", "Logs/arena");
            Directory.CreateDirectory(folder);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);
            var parts = Object.FindAnyObjectByType<ArenaParts>();
            var start = parts.robotStart.position; var eye = start + Vector3.up * ShowcaseForecourt.EyeHeight; var ahead = eye + new Vector3(200f, -8f, 0f);
            foreach (var open in new[] { 0f, 0.15f, 0.4f, 0.7f, 1f })
            {
                parts.shutter.Open = open;
                Shot($"{folder}/sortie-1-cockpit-open{Mathf.RoundToInt(open * 100):000}.jpg", eye, ahead, 80);
            }
            Shot($"{folder}/sortie-2-cockpit-left.jpg", eye, eye + new Vector3(30f, -5f, 60f), 80);
            Shot($"{folder}/sortie-3-at-door.jpg", new Vector3(DoorX + 2f, 30f, start.z), new Vector3(DoorX + 200f, 22f, start.z), 80);
            Shot($"{folder}/sortie-4-halfway.jpg", new Vector3(40f, 30f, start.z), new Vector3(240f, 22f, start.z + 6f), 80);
            Shot($"{folder}/sortie-5-arrived.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(280f, 20f, 640f), 80);
            Shot($"{folder}/sortie-6-look-back.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(DoorX - 20f, 20f, start.z), 60);
            parts.shutter.Open = 0.5f;
            Shot($"{folder}/sortie-7-outside-half.jpg", new Vector3(45f, 14f, 600f), new Vector3(DoorX, 20f, start.z), 60);
            parts.shutter.Open = 0f;
            Shot($"{folder}/sortie-8-outside-closed.jpg", new Vector3(60f, 40f, 560f), new Vector3(DoorX - 20f, 15f, start.z), 60);
            Shot($"{folder}/sortie-8b-north-side.jpg", new Vector3(20f, 30f, 720f), new Vector3(DoorX - 30f, 20f, start.z), 60);
            TopView(folder + "/sortie-9-top.png", 25f, 630f, 200f);
            // 보스가 쓰는 것
            Shot($"{folder}/parts-1-pipes-from-robot.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(20f, 10f, 676f), 60);
            Shot($"{folder}/parts-2-pipes-close.jpg", new Vector3(20f, 22f, 640f), new Vector3(20f, 10f, 676f), 60);
            Shot($"{folder}/parts-3-chunks.jpg", new Vector3(215f, 14f, 640f), new Vector3(250f, 4f, 662f), 60);
            Shot($"{folder}/parts-4-crane-standing.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(12f, 20f, 595f), 70);
            foreach (var f in new[] { 0.35f, 0.7f, 1f })
            {
                parts.crane.Fallen = f;
                Shot($"{folder}/parts-5-crane-fallen{Mathf.RoundToInt(f * 100):000}.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(12f, 14f, 605f), 70);
            }
            Shot($"{folder}/parts-6-crane-fallen-from-east.jpg", new Vector3(-18f, 30f, 632f), new Vector3(30f, 8f, 612f), 80);
            Shot($"{folder}/parts-6b-crane-fallen-high.jpg", new Vector3(12f, 120f, 520f), new Vector3(12f, 0f, 625f), 60);
            parts.crane.Fallen = 0f;
            parts.PlaceScar(new Vector3(118f, 0f, 640f), new Vector3(1f, 0f, 0.4f));
            parts.PlaceScar(new Vector3(135f, 0f, 622f), new Vector3(0.3f, 0f, 1f), 28f);
            Shot($"{folder}/parts-7-scar-from-robot.jpg", ShowcaseForecourt.Robot + Vector3.up * 30f, new Vector3(126f, 0f, 632f), 60);
            Shot($"{folder}/parts-8-scar-close.jpg", new Vector3(104f, 9f, 630f), new Vector3(120f, 0f, 641f), 55);
            Debug.Log("[Arena] ARENA SHOTS DONE");
        }

        // ---------- 보스가 쓰는 것

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>().Where(r => r.name != "SC_ContactShadow").ToArray();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        /// <summary>mesh를 길이 방향이 z가 되게 눕히고 size에 맞춰 늘려, 가운데가 원점인 물건으로 만든다.</summary>
        static GameObject Fitted(string name, Transform parent, Mesh mesh, Material[] materials, Vector3 size, bool longestToZ)
        {
            var wrap = new GameObject(name); wrap.transform.SetParent(parent, false);
            var body = new GameObject("model"); body.transform.SetParent(wrap.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = mesh; body.AddComponent<MeshRenderer>().sharedMaterials = materials;
            var b = mesh.bounds; var rot = Quaternion.identity;
            if (longestToZ)
            {
                if (b.size.x >= b.size.y && b.size.x >= b.size.z) rot = Quaternion.Euler(0f, -90f, 0f);
                else if (b.size.y >= b.size.x && b.size.y >= b.size.z) rot = Quaternion.Euler(90f, 0f, 0f);
            }
            // 돌린 뒤의 크기: 축이 바뀐다
            var turned = rot * b.size; turned = new Vector3(Mathf.Abs(turned.x), Mathf.Abs(turned.y), Mathf.Abs(turned.z));
            var want = new Vector3(size.x / turned.x, size.y / turned.y, size.z / turned.z);
            // body의 축척은 mesh의 축 기준이므로 되돌려 넣는다
            var inMesh = Quaternion.Inverse(rot) * want; inMesh = new Vector3(Mathf.Abs(inMesh.x), Mathf.Abs(inMesh.y), Mathf.Abs(inMesh.z));
            body.transform.localRotation = rot; body.transform.localScale = inMesh;
            body.transform.localPosition = -(rot * Vector3.Scale(b.center, inMesh));
            return wrap;
        }

        /// <summary>
        /// 서쪽 마당 북쪽 가장자리(통로 바로 밖, Z 672~680)에 배관 다리 두 칸을 세우고, 그 위에 뜯어 던질 파이프 다섯을 따로 얹는다.
        /// 파이프는 받아 둔 공장 배관 모델(곧은 조각)을 길이 18, 굵기 1.6으로 늘린 것이다. 축은 z, 원점은 가운데.
        /// </summary>
        static void ThrowPipes(Transform holder, ArenaParts parts)
        {
            const float z = 676f;
            float top = 11f;
            // 영상의 "끝-마주-섬" 구도(111, 570에서 북쪽을 봄)는 이 줄에서 X 14보다 동쪽을 찍는다. 그 밖(서쪽)에 둔다
            foreach (float x in new[] { -40f, -10f })
            {
                var bridge = CloneProp("Prop_PipeBridge", holder, new Vector3(x, 0.02f, z), 90f, false);
                if (bridge != null) { bridge.name = "Pipe bridge (west yard)"; top = BoundsOf(bridge).max.y; }
            }
            Mesh best = null; Material[] materials = null; float bestRatio = 0f; string bestName = "";
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/ThirdParty/AcquiredModels/modular_industrial_pipes_01" }))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
                {
                    var sz = mf.sharedMesh.bounds.size; float longest = Mathf.Max(sz.x, sz.y, sz.z), second = sz.x + sz.y + sz.z - longest - Mathf.Min(sz.x, sz.y, sz.z);
                    float ratio = longest / Mathf.Max(second, 0.001f);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] pipe model {0} size {1} ratio {2:0.0}", model.name, sz.ToString("F2"), ratio));
                    if (ratio > bestRatio) { bestRatio = ratio; best = mf.sharedMesh; materials = mf.GetComponent<Renderer>().sharedMaterials; bestName = model.name; }
                }
            }
            if (best == null) { Debug.LogError("[Arena] 배관 모델을 찾지 못했습니다"); return; }
            var library = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/Materials/Acquired_modular_industrial_pipes_01_group01.mat");
            if (library != null) materials = materials.Select(_ => library).ToArray();
            const float length = 18f, thick = 1.6f;
            var list = new List<Transform>();
            var places = new[] { new Vector3(-48f, 0f, z - 1.6f), new Vector3(-26f, 0f, z - 1.6f), new Vector3(-4f, 0f, z - 1.6f), new Vector3(-37f, 0f, z + 1.6f), new Vector3(-14f, 0f, z + 1.6f) };
            for (int i = 0; i < places.Length; i++)
            {
                var pipe = Fitted("Throw pipe " + (i + 1), holder, best, materials, new Vector3(thick, thick, length), true);
                pipe.transform.SetPositionAndRotation(new Vector3(places[i].x, top + thick * 0.5f, places[i].z), Quaternion.Euler(0f, 90f, 0f));
                list.Add(pipe.transform);
            }
            parts.pipes = list.ToArray();
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] pipes {0} from {1} on bridge top {2:0.0}: {3}", list.Count, bestName, top, string.Join(" ", list.Select(t => t.position.ToString("F1")))));
        }

        /// <summary>벽돌 건물 앞 잔해 위에 집어 던질 쇳덩이 넷. 받아 둔 잔해 더미 모델(가벼운 것)을 지름 7쯤의 덩어리로 뭉친 것. 원점은 가운데.</summary>
        static void ThrowChunks(Transform holder, ArenaParts parts)
        {
            var low = AssetDatabase.LoadAssetAtPath<GameObject>($"{R}/Prefabs/Prop_Wreckage_Low.prefab");
            var mf = low != null ? low.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null) { Debug.LogError("[Arena] 잔해 모델을 찾지 못했습니다"); return; }
            var materials = mf.GetComponent<Renderer>().sharedMaterials;
            // 잔해 더미 속에 거의 묻어 둔다(영상 기준 사진의 건물 앞 모습이 달라지지 않게). 게임이 집어 올리면 드러난다
            var places = new[] { new Vector3(250.5f, 0.6f, 668f), new Vector3(253f, 0.6f, 651f), new Vector3(259f, 1.0f, 660f), new Vector3(267f, 0.8f, 661f) };
            var sizes = new[] { new Vector3(7.5f, 5.6f, 6.6f), new Vector3(6.4f, 6.2f, 7.2f), new Vector3(7f, 5f, 6f), new Vector3(6f, 5.4f, 6.8f) };
            var list = new List<Transform>();
            for (int i = 0; i < places.Length; i++)
            {
                var chunk = Fitted("Throw chunk " + (i + 1), holder, mf.sharedMesh, materials, sizes[i], false);
                chunk.transform.SetPositionAndRotation(places[i], Quaternion.Euler(i * 23f - 20f, i * 77f, i * 31f - 30f));
                list.Add(chunk.transform);
            }
            parts.chunks = list.ToArray();
            Debug.Log("[Arena] chunks " + string.Join(" ", list.Select(t => t.position.ToString("F1"))));
        }

        /// <summary>
        /// 통로 남쪽에 쓰러지는 굴뚝 하나(게임에서는 crane 칸). 제철소 굴뚝 모델을 높이 45로 줄여 출격 격납고 동남쪽에 세운다.
        /// 항만 크레인은 부두에서 먼 마당에 어울리지 않았고 영상 기준 사진에도 찍혔다. 굴뚝은 사진에 안 찍히는 서쪽에 선다.
        /// 북쪽 밑동을 축으로 통로 쪽(북)으로 눕는다.
        /// </summary>
        static void FallingCrane(Transform holder, ArenaParts parts)
        {
            float cx = F("-craneX", 12f), north = F("-craneNorth", 590f), tall = F("-craneTall", 45f);
            var pivot = new GameObject("Arena chimney (falls)").transform; pivot.SetParent(holder, false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{R}/Prefabs/Prop_Chimney.prefab");
            if (prefab == null) { Debug.LogError("[Arena] 굴뚝 모델을 찾지 못했습니다"); return; }
            var stack = Object.Instantiate(prefab); stack.name = "Chimney";
            foreach (var c in stack.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            stack.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var b = BoundsOf(stack);
            stack.transform.localScale *= tall / b.size.y;
            b = BoundsOf(stack);
            stack.transform.position += new Vector3(cx - b.center.x, 0.02f - b.min.y, north - b.max.z);
            b = BoundsOf(stack);
            pivot.position = new Vector3(cx, 0f, north); stack.transform.SetParent(pivot, true);
            var toppler = pivot.gameObject.AddComponent<ArenaToppler>();
            var footprint = Rect.MinMaxRect(b.min.x, north, b.max.x, north + b.max.y);
            toppler.Bind(Quaternion.identity, new Vector3(F("-craneLie", 90f), 0f, 0f), footprint, new GameObject[0]);
            toppler.Fallen = 1f; var lying = BoundsOf(stack); toppler.Fallen = 0f;
            parts.crane = toppler;
            // 서 있는 자리와 쓰러질 자리의 소품은 치운다(깔려서 뚫고 나오지 않게)
            clearExtra = Rect.MinMaxRect(b.min.x - 3f, b.min.z - 3f, b.max.x + 3f, lying.max.z + 3f);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Arena] chimney standing X {0:0.0}~{1:0.0} Z {2:0.0}~{3:0.0} top {4:0.0}; fallen X {5:0.0}~{6:0.0} Z {7:0.0}~{8:0.0} top {9:0.0}; lane left north of it {10:0.0} (of 66)",
                b.min.x, b.max.x, b.min.z, b.max.z, b.max.y, lying.min.x, lying.max.x, lying.min.z, lying.max.z, lying.max.y, 666f - lying.max.z));
        }

        /// <summary>
        /// 대검이 가른 땅 자국의 본(길이 20, 축은 z). 어두운 골과 양옆으로 들린 깨진 바닥 조각. 조각은 받아 둔 바위 모델을 납작하게 눌러
        /// 바닥 재질을 입힌 것이고 한 메쉬로 합쳐 둔다. 꺼 둔 채로 두고 게임이 ArenaParts.PlaceScar로 복사해 놓는다.
        /// </summary>
        static void SwordScar(Transform holder, ArenaParts parts)
        {
            var scar = new GameObject("Sword scar template"); scar.transform.SetParent(holder, false);
            var rng = new System.Random(20261208);
            float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
            // 골: 가운데가 넓고 양끝이 뾰족한 들쭉날쭉한 띠
            const int steps = 16; const float length = 20f;
            var gouge = new Quads(); var core = new Quads();
            var left = new float[steps + 1]; var right = new float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, wide = Mathf.Sin(t * Mathf.PI);
                left[i] = -(0.25f + 1.7f * wide) * Rand(0.75f, 1.25f); right[i] = (0.25f + 1.7f * wide) * Rand(0.75f, 1.25f);
            }
            for (int i = 0; i < steps; i++)
            {
                float z0 = -length * 0.5f + length * i / steps, z1 = -length * 0.5f + length * (i + 1) / steps;
                gouge.Add(new Vector3(left[i], 0.07f, z0), new Vector3(left[i + 1], 0.07f, z1), new Vector3(right[i + 1], 0.07f, z1), new Vector3(right[i], 0.07f, z0), 4f);
                core.Add(new Vector3(left[i] * 0.4f, 0.09f, z0), new Vector3(left[i + 1] * 0.4f, 0.09f, z1), new Vector3(right[i + 1] * 0.4f, 0.09f, z1), new Vector3(right[i] * 0.4f, 0.09f, z0), 4f);
            }
            var scorch = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/Materials/local_scorch.mat");
            var black = new Material(Shader.Find("Standard")) { color = new Color(0.03f, 0.03f, 0.035f) }; black.SetFloat("_Glossiness", 0.05f);
            black = SavedMaterial("SC_ScarCore", black);
            Piece("Scar scorch", scar.transform, SavedMesh("SC_SwordScar_Scorch", gouge.Build()), scorch != null ? scorch : black);
            Piece("Scar gouge", scar.transform, SavedMesh("SC_SwordScar_Gouge", core.Build()), black);
            // 들린 조각: 깨진 포장 판. 다각형 판을 골 양옆에 바깥으로 기울여 놓고 한 메쉬로 합친다
            var sv = new List<Vector3>(); var suv = new List<Vector2>(); var st = new List<int>();
            const int slabs = 26;
            for (int i = 0; i < slabs; i++)
            {
                float t = Rand(0.05f, 0.95f), wide = Mathf.Sin(t * Mathf.PI), side = i % 2 == 0 ? -1f : 1f;
                int corners = rng.Next(4, 7); float radius = Rand(0.9f, 2.1f) * (0.6f + 0.4f * wide), thick = Rand(0.3f, 0.55f);
                var at = new Vector3(side * (0.5f + 1.7f * wide + radius * Rand(0.5f, 1.1f)), thick * 0.4f + radius * 0.12f, -length * 0.5f + length * t);
                var turn = Quaternion.Euler(Rand(-10f, 10f), Rand(0f, 360f), 0f);
                turn = Quaternion.AngleAxis(-side * Rand(8f, 32f), Vector3.forward) * turn;   // 골 쪽이 들린다
                var ring = new Vector3[corners];
                for (int k = 0; k < corners; k++) { float a = (k + Rand(-0.25f, 0.25f)) / corners * Mathf.PI * 2f, r = radius * Rand(0.7f, 1.1f); ring[k] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); }
                Vector3 P(Vector3 local) { return at + turn * local; }
                Vector2 UV(Vector3 w) { return new Vector2(w.x + w.y * 0.6f, w.z + w.y * 0.6f) / 6f; }
                void Tri(Vector3 a, Vector3 b, Vector3 c) { int n = sv.Count; sv.Add(a); sv.Add(b); sv.Add(c); suv.Add(UV(a)); suv.Add(UV(b)); suv.Add(UV(c)); st.Add(n); st.Add(n + 1); st.Add(n + 2); }
                var up = Vector3.up * thick * 0.5f;
                for (int k = 0; k < corners; k++)
                {
                    var p0 = ring[k]; var p1 = ring[(k + 1) % corners];
                    Tri(P(up), P(p1 + up), P(p0 + up));                    // 윗면
                    Tri(P(-up), P(p0 - up), P(p1 - up));                   // 아랫면
                    Tri(P(p0 + up), P(p1 + up), P(p1 - up)); Tri(P(p0 + up), P(p1 - up), P(p0 - up));   // 옆면
                }
            }
            {
                var all = new Mesh(); all.SetVertices(sv); all.SetUVs(0, suv); all.SetTriangles(st, 0);
                all.RecalculateNormals(); all.RecalculateTangents(); all.RecalculateBounds();
                var slab = AssetDatabase.LoadAssetAtPath<Material>($"{R}/Materials/SC_Ground_Asphalt.mat");
                var broken = new Material(slab != null ? slab : black); broken.color = new Color(0.6f, 0.58f, 0.56f);
                broken = SavedMaterial("SC_ScarSlab", broken);
                Piece("Scar slabs", scar.transform, SavedMesh("SC_SwordScar_Slabs", all), broken);
                Debug.Log($"[Arena] scar template: slabs {slabs}, triangles {st.Count / 3}");
            }
            scar.SetActive(false);
            parts.scarTemplate = scar;
        }

        /// <summary>플레이어가 서는 자리마다 사방 여섯 방향을 찍는다(어색한 것을 찾는 점검용). -out 폴더</summary>
        public static void Audit()
        {
            EditorSceneManager.OpenScene(ScenePath);
            ShowcaseForecourt.HideReviewRoots();
            string folder = ShowcaseCapture.Arg("-out", "Logs/audit");
            Directory.CreateDirectory(folder);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);
            var parts = Object.FindAnyObjectByType<ArenaParts>(); if (parts != null) parts.shutter.Open = 1f;
            var spots = new (string name, Vector3 at)[] { ("a-door", new Vector3(-14, 30, 632)), ("b-walk", new Vector3(40, 30, 632)), ("c-robot", new Vector3(100, 30, 632)),
                ("d-east", new Vector3(175, 30, 632)), ("e-hall", new Vector3(232, 30, 645)), ("f-westyard", new Vector3(20, 30, 655)) };
            foreach (var spot in spots)
                for (int i = 0; i < 6; i++)
                {
                    float yaw = i * 60f;   // 0 북, 90 동
                    var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    Shot($"{folder}/{spot.name}-{yaw:000}.jpg", spot.at, spot.at + dir * 100f + Vector3.down * 12f, 75);
                }
            // 땅 가까이에서 본 것(로봇 발치의 소품이 어떻게 보이는지)
            Shot($"{folder}/g-low-robot-east.jpg", new Vector3(100, 6, 632), new Vector3(200, 6, 625), 70);
            Shot($"{folder}/g-low-robot-south.jpg", new Vector3(100, 6, 632), new Vector3(110, 8, 560), 70);
            Shot($"{folder}/g-low-east-props.jpg", new Vector3(150, 10, 632), new Vector3(170, 2, 600), 60);
            Shot($"{folder}/g-low-furnace.jpg", new Vector3(100, 10, 640), new Vector3(100, 30, 700), 75);
            TopView(folder + "/top.png", 60f, 630f, 150f);
            Debug.Log("[Arena] AUDIT DONE");
        }
    }
}
