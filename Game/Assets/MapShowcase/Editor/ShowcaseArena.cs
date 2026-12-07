using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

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
            var lamps = new List<Vector3>();
            string[] pipeNames = { "Integration western process return", "Integration eastern process supply", "Integration utility trestle", "Integration branch saddle",
                "Integration plant utility branch", "Integration isolated process pipe end" };
            int nPipe = 0, nSteel = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                string n = t.name; bool hide = false;
                if (n == "Z3C burned supply truck") hide = true;
                else if (n.StartsWith("broken service lamp")) { hide = true; var r = t.GetComponentInChildren<Renderer>(); if (r != null) lamps.Add(new Vector3(r.bounds.center.x, 0f, r.bounds.center.z)); }
                else if (n.StartsWith("fallen buckled steel")) { hide = true; nSteel++; }
                else if (pipeNames.Any(k => n.StartsWith(k))) { hide = true; nPipe++; }
                if (!hide) continue;
                hidden.Add(GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString());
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
            CloneProp("Prop_DumpTruck", holder, new Vector3(30f, 0.02f, 651f), 75f, true);
            foreach (var at in lamps) CloneProp("Prop_LightMast", holder, at, 90f, true);
            int bridges = 0;
            foreach (float z in new[] { 540f, 570f, 715f, 745f, 775f }) { CloneProp("Prop_PipeBridge", holder, new Vector3(245f, 0.02f, z), 0f, false); bridges++; }
            foreach (float z in new[] { 495f, 525f, 555f, 585f, 675f, 705f, 735f, 765f }) { CloneProp("Prop_PipeBridge", holder, new Vector3(-210f, 0.02f, z), 0f, false); bridges++; }
            for (float x = -195f; x <= 231f; x += 30f) { CloneProp("Prop_PipeBridge", holder, new Vector3(x, 0.02f, 800f), 90f, false); bridges++; }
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
    }
}
