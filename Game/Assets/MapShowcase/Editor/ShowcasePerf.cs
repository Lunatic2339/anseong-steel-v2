using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Anseong.MapShowcase.Editor
{
    /// Makes the map cheaper to draw from the only two places the players are (plan of 2026-11-26): the robot's cockpit on the furnace
    /// forecourt and the helicopter gunner's seat. Nothing here changes what those two see up close.
    ///   Measure  counts what each seat has to draw in every direction and times a render (no change to the scene)
    ///   Apply    re-does the pass on the saved showcase scene: far buildings become their light copies, and whatever can not be seen
    ///            from any seat position is switched off. Safe to run again; "-cull 0" / "-far 0" leave a part out.
    public static class ShowcasePerf
    {
        const string Root = "Assets/MapShowcase";
        const string CulledList = Root + "/Lighting/SC_CulledRenderers.txt";   // what the last run switched off, so the next run can put it back first

        // ---------- seats

        /// Every place a player's eyes can be: the cockpit (the robot side-steps 8), and the helicopter from take-off beside the robot up to its seat.
        public static List<Vector3> EyePoints()
        {
            var pts = new List<Vector3>(); var r = ShowcaseForecourt.Robot; var h = ShowcaseForecourt.Heli;
            foreach (var dx in new[] { -9f, 0f, 9f }) foreach (var dz in new[] { -9f, 0f, 9f }) foreach (var y in new[] { 26f, 33f }) pts.Add(new Vector3(r.x + dx, y, r.z + dz));
            var ground = new Vector3(r.x, 3f, r.z - 14f);   // take-off beside the robot's foot
            for (int i = 0; i <= 8; i++) pts.Add(Vector3.Lerp(ground, h, i / 8f));
            foreach (var d in new[] { new Vector3(4, 0, 0), new Vector3(-4, 0, 0), new Vector3(0, 4, 0), new Vector3(0, -4, 0), new Vector3(0, 0, 4), new Vector3(0, 0, -4) }) pts.Add(h + d);
            // the walk out of the sortie hangar and the rest of the lane the fight moves along (1-player plan of 2026-12-05)
            for (float x = ShowcaseArena.DoorX - ShowcaseArena.StartBehindDoor; x <= 250f; x += 14f) foreach (var dz in new[] { -8f, 8f }) pts.Add(new Vector3(x, 30f, r.z + dz));
            for (float x = -10f; x <= 250f; x += 40f) foreach (var z in new[] { 606f, 660f }) pts.Add(new Vector3(x, 30f, z));
            return pts;
        }

        // ---------- measure

        static void Load(Camera cam, out int rend, out long tris, out int mats)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam); tris = 0; rend = 0; var set = new HashSet<Material>(); float k = 2f * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var lg = r.GetComponentInParent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs(); float ws = lg.size * lg.transform.lossyScale.y, d = Vector3.Distance(cam.transform.position, lg.transform.TransformPoint(lg.localReferencePoint)); float rel = ws / (d * k) * QualitySettings.lodBias;
                    if (lods.Length > 0 && rel < lods[lods.Length - 1].screenRelativeTransitionHeight) continue;
                    int level = 0; while (level < lods.Length - 1 && rel < lods[level].screenRelativeTransitionHeight) level++;
                    if (lods.Length > 1 && System.Array.IndexOf(lods[level].renderers, r) < 0) continue;
                }
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                for (int si = 0; si < mf.sharedMesh.subMeshCount; si++) tris += mf.sharedMesh.GetIndexCount(si) / 3; rend++;
                foreach (var m in r.sharedMaterials) if (m) set.Add(m);
            }
            mats = set.Count;
        }

        public static string MeasureOpen()
        {
            var sb = new StringBuilder(); var hidden = ShowcaseForecourt.HideReviewRoots();
            var go = new GameObject("perf cam") { hideFlags = HideFlags.HideAndDontSave }; var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 90; cam.nearClipPlane = 0.3f; cam.farClipPlane = 6000; cam.allowHDR = true; cam.enabled = false;
            // one eye of a headset, roughly: the time is only good for comparing before and after on this PC, it is not a headset frame time
            var rt = new RenderTexture(2064, 2208, 24, RenderTextureFormat.ARGB32); var px = new Texture2D(1, 1, TextureFormat.RGB24, false); cam.targetTexture = rt; cam.aspect = 2064f / 2208f;
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);
            var seats = new[] { ("P1 cockpit", ShowcaseForecourt.Robot + Vector3.up * ShowcaseForecourt.EyeHeight), ("P2 helicopter", ShowcaseForecourt.Heli) };
            sb.AppendLine("lights (not directional) on: " + Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(l => l.enabled && l.type != LightType.Directional)
                + "   particle systems on: " + Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length
                + "   mesh renderers on: " + Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(r => r.enabled));
            sb.AppendLine("seat            looking   renderers   triangles   materials   ms per eye");
            foreach (var (name, pos) in seats)
            {
                long worstTris = 0; int worstRend = 0; double worstMs = 0, sumMs = 0;
                for (int yaw = 0; yaw < 360; yaw += 45)
                {
                    go.transform.position = pos; go.transform.rotation = Quaternion.Euler(name[1] == '2' ? 15 : 5, yaw, 0);
                    Load(cam, out int rend, out long tris, out int mats);
                    for (int i = 0; i < 4; i++) cam.Render();
                    var sw = Stopwatch.StartNew(); const int N = 12;
                    for (int i = 0; i < N; i++) { cam.Render(); RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null; }   // the read-back waits for the graphics card
                    double ms = sw.Elapsed.TotalMilliseconds / N; sumMs += ms;
                    string dir = new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }[yaw / 45];
                    sb.AppendLine(name.PadRight(16) + dir.PadRight(12) + rend.ToString().PadLeft(7) + tris.ToString("N0").PadLeft(12) + mats.ToString().PadLeft(10) + ms.ToString("F1").PadLeft(12));
                    worstTris = System.Math.Max(worstTris, tris); worstRend = Mathf.Max(worstRend, rend); worstMs = System.Math.Max(worstMs, ms);
                }
                sb.AppendLine(name.PadRight(16) + "WORST".PadRight(12) + worstRend.ToString().PadLeft(7) + worstTris.ToString("N0").PadLeft(12) + "".PadLeft(10) + worstMs.ToString("F1").PadLeft(12) + "   average ms " + (sumMs / 8).ToString("F1"));
            }
            cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release(); foreach (var h in hidden) h.SetActive(true);
            return sb.ToString();
        }

        public static void Measure()
        {
            EditorSceneManager.OpenScene(ShowcaseCapture.WorkScene);
            var label = ShowcaseCapture.Arg("-label", "forecourt-perf"); var txt = MeasureOpen();
            Directory.CreateDirectory(ShowcaseCapture.OutRoot + "/" + label); File.WriteAllText(ShowcaseCapture.OutRoot + "/" + label + "/perf.txt", txt);
            Debug.Log("SHOWCASE perf\n" + txt);
        }

        // ---------- far buildings: the full generated model is only worth drawing next to the players

        static int FarBuildings()
        {
            int n = 0; var mid = (ShowcaseForecourt.Robot + ShowcaseForecourt.Boss) / 2;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (!root.name.StartsWith("B0")) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (mesh == null || r == null) continue;
                    var c = r.bounds.ClosestPoint(mid); c.y = 0; float dist = Vector3.Distance(c, new Vector3(mid.x, 0, mid.z)); if (dist < 180f) continue;   // furnace and crane stay as they are
                    string baseName = mesh.name.Replace("_Shell", "_Mesh0"); if (root.name.StartsWith("B03")) baseName = "B03_Meshy_Mesh0";   /* the earlier generated model keeps its mesh under another name */ foreach (var suf in new[] { "_Mid", "_Far" }) if (baseName.EndsWith(suf)) baseName = baseName.Substring(0, baseName.Length - 4);
                    string level = dist > 420f ? "Far" : "Mid";
                    var light = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/Meshes/" + baseName + "_" + level + ".asset") ?? ShowcaseLod.ImportLevel(baseName, level);
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Lod/" + baseName + "_" + level + ".mat") ?? ShowcaseLod.LevelMaterial(baseName, level);
                    if (light == null || mat == null) { Debug.LogWarning("SHOWCASE perf: no light copy of " + baseName + " (" + level + ") for " + root.name + ", " + (mesh.GetIndexCount(0) / 3) + " tris at " + dist.ToString("F0") + " m"); continue; }
                    long before = 0; for (int s = 0; s < mesh.subMeshCount; s++) before += mesh.GetIndexCount(s) / 3;
                    mf.sharedMesh = light; r.sharedMaterials = r.sharedMaterials.Select(_ => mat).ToArray(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; n++;
                    Debug.Log("SHOWCASE perf far building " + root.name + " " + dist.ToString("F0") + " m -> " + level + "  tris " + before + " -> " + light.GetIndexCount(0) / 3);
                }
            }
            return n;
        }

        // ---------- visibility: draw every object in its own flat colour from every eye point and see which colours turn up

        static HashSet<Renderer> Seen(List<MeshRenderer> cands)
        {
            var shader = Shader.Find("Unlit/Color"); var seen = new HashSet<Renderer>();
            // only the candidates are drawn: see-through things (smoke, soft shadows, water, glass) must not hide what is behind them
            var off = new List<Renderer>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (r.enabled && !(r is MeshRenderer mr && cands.Contains(mr))) { r.enabled = false; off.Add(r); }
            var groups = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None); foreach (var g in groups) g.ForceLOD(0);
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < cands.Count; i++) { int id = i + 1; mpb.SetVector("_Color", new Vector4((id & 255) / 255f, ((id >> 8) & 255) / 255f, ((id >> 16) & 255) / 255f, 1)); cands[i].SetPropertyBlock(mpb); }
            bool fog = RenderSettings.fog; RenderSettings.fog = false;
            var go = new GameObject("visibility cam") { hideFlags = HideFlags.HideAndDontSave }; var cam = go.AddComponent<Camera>();
            const int S = 1536; var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point }; var tex = new Texture2D(S, S, TextureFormat.RGBA32, false, true);
            cam.fieldOfView = 90; cam.aspect = 1; cam.nearClipPlane = 0.3f; cam.farClipPlane = 6000; cam.allowHDR = false; cam.allowMSAA = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.enabled = false; cam.targetTexture = rt; cam.SetReplacementShader(shader, "");
            var dirs = new[] { Quaternion.identity, Quaternion.Euler(0, 90, 0), Quaternion.Euler(0, 180, 0), Quaternion.Euler(0, 270, 0), Quaternion.Euler(-90, 0, 0), Quaternion.Euler(90, 0, 0) };
            foreach (var p in EyePoints())
                foreach (var q in dirs)
                {
                    go.transform.SetPositionAndRotation(p, q); cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); RenderTexture.active = null;
                    var data = tex.GetRawTextureData<Color32>(); int last = 0;
                    for (int i = 0; i < data.Length; i++) { var c = data[i]; int id = c.r | (c.g << 8) | (c.b << 16); if (id == last || id == 0) continue; last = id; if (id <= cands.Count) seen.Add(cands[id - 1]); }
                }
            cam.ResetReplacementShader(); cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release();
            RenderSettings.fog = fog; foreach (var r in cands) r.SetPropertyBlock(null); foreach (var g in groups) g.ForceLOD(-1); foreach (var r in off) r.enabled = true;
            return seen;
        }

        static int CullUnseen()
        {
            var cands = new List<MeshRenderer>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name == "SC_ContactShadow" || r.GetComponent<MeshFilter>() == null || r.GetComponent<MeshFilter>().sharedMesh == null) continue;
                if (r.sharedMaterials.Any(m => m == null || m.renderQueue >= 2450)) continue;   // cut-out and see-through surfaces are left alone
                if (r.transform.root.name == "SC_Arena") continue;   // the game moves these (shutter, thrown pipes and chunks, the crane that falls)
                cands.Add(r);
            }
            var seen = Seen(cands);
            // a prop with light copies counts as one thing: seen if any of its models was
            var keepGroups = new HashSet<LODGroup>(); foreach (var r in seen) { var g = r.GetComponentInParent<LODGroup>(); if (g != null) keepGroups.Add(g); }
            var ids = new List<string>(); long tris = 0; var by = new Dictionary<string, int>();
            foreach (var r in cands)
            {
                if (seen.Contains(r)) continue; var g = r.GetComponentInParent<LODGroup>(); if (g != null && keepGroups.Contains(g)) continue;
                r.enabled = false; ids.Add(GlobalObjectId.GetGlobalObjectIdSlow(r).ToString());
                var m = r.GetComponent<MeshFilter>().sharedMesh; for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3;
                var t = r.transform; while (t.parent != null && t.parent.parent != null) t = t.parent; var key = (t.parent ? t.parent.name + "/" : "") + t.name; by[key] = (by.TryGetValue(key, out var was) ? was : 0) + 1;
            }
            // the soft shadow under a prop that is no longer drawn
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name != "SC_ContactShadow") continue; var owner = r.transform.parent != null ? r.transform.parent.parent : null; if (owner == null || owner.GetComponent<LODGroup>() == null) continue;
                if (owner.GetComponentsInChildren<MeshRenderer>().Any(x => x.enabled && x.name != "SC_ContactShadow")) continue;
                r.enabled = false; ids.Add(GlobalObjectId.GetGlobalObjectIdSlow(r).ToString());
            }
            File.WriteAllLines(CulledList, ids); AssetDatabase.ImportAsset(CulledList);
            Debug.Log("SHOWCASE perf unseen: candidates " + cands.Count + " seen " + seen.Count + " switched off " + ids.Count + " triangles " + tris);
            Debug.Log("SHOWCASE perf unseen by group: " + string.Join(" ; ", by.OrderByDescending(e => e.Value).Take(25).Select(e => e.Key + "=" + e.Value)));
            return ids.Count;
        }

        static int RestoreCulled()
        {
            if (!File.Exists(CulledList)) return 0; int n = 0;
            var lines = File.ReadAllLines(CulledList).Where(l => l.Length > 0).ToArray(); var gids = new GlobalObjectId[lines.Length];
            for (int i = 0; i < lines.Length; i++) GlobalObjectId.TryParse(lines[i], out gids[i]);
            var objs = new Object[lines.Length]; GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(gids, objs);
            foreach (var o in objs) if (o is Renderer r && !r.enabled) { r.enabled = true; n++; }
            return n;
        }

        // ---------- the pass

        public static void ApplyOpen()
        {
            int back = RestoreCulled();
            int far = ShowcaseCapture.Arg("-far", "1") == "1" ? FarBuildings() : 0;
            int cut = ShowcaseCapture.Arg("-cull", "1") == "1" ? CullUnseen() : 0;
            if (cut == 0 && File.Exists(CulledList)) { File.WriteAllText(CulledList, ""); AssetDatabase.ImportAsset(CulledList); }
            Debug.Log("SHOWCASE perf: put back " + back + ", far buildings " + far + ", unseen switched off " + cut);
        }

        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ShowcaseCapture.WorkScene);
            ApplyOpen();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            var label = ShowcaseCapture.Arg("-label", "forecourt-perf-after"); var txt = MeasureOpen();
            Directory.CreateDirectory(ShowcaseCapture.OutRoot + "/" + label); File.WriteAllText(ShowcaseCapture.OutRoot + "/" + label + "/perf.txt", txt);
            Debug.Log("SHOWCASE perf\n" + txt);
            ShowcaseCapture.CaptureOpen(label);
        }

        /// Writes one mesh asset as OBJ into the simplifier's folder ("-asset Assets/....asset -as Name_Mesh0"), for models that are not under MapShowcase/Meshes.
        public static void ExportMesh()
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(ShowcaseCapture.Arg("-asset", "")); var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (m == null || !m.isReadable) { Debug.LogError("SHOWCASE perf export: mesh missing or not readable"); return; }
            var v = m.vertices; var uv = m.uv; var nr = m.normals; var sb = new StringBuilder(v.Length * 60);
            foreach (var p in v) sb.Append("v ").Append(p.x.ToString("R", inv)).Append(' ').Append(p.y.ToString("R", inv)).Append(' ').Append(p.z.ToString("R", inv)).Append('\n');
            foreach (var t in uv) sb.Append("vt ").Append(t.x.ToString("R", inv)).Append(' ').Append(t.y.ToString("R", inv)).Append('\n');
            foreach (var p in nr) sb.Append("vn ").Append(p.x.ToString("R", inv)).Append(' ').Append(p.y.ToString("R", inv)).Append(' ').Append(p.z.ToString("R", inv)).Append('\n');
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tr = m.GetTriangles(s);
                for (int i = 0; i < tr.Length; i += 3) { sb.Append("f"); for (int k = 0; k < 3; k++) { int a = tr[i + k] + 1; sb.Append(' ').Append(a).Append('/').Append(a).Append('/').Append(a); } sb.Append('\n'); }
            }
            Directory.CreateDirectory(ShowcaseLod.WorkDir); var file = ShowcaseLod.WorkDir + "/" + ShowcaseCapture.Arg("-as", m.name) + ".obj"; File.WriteAllText(file, sb.ToString());
            Debug.Log("SHOWCASE perf exported " + file + " verts " + v.Length + " uv " + uv.Length + " submeshes " + m.subMeshCount);
        }

        /// Re-reads simplified models that were made again outside Unity ("-meshes A_Low,B_Mid") into the mesh assets the scene already uses.
        public static void UpdateMeshes()
        {
            foreach (var item in ShowcaseCapture.Arg("-meshes", "").Split(','))
            {
                int k = item.LastIndexOf('_'); if (k < 0) continue;
                Debug.Log("SHOWCASE perf update " + item + " " + (ShowcaseLod.UpdateInPlace(item.Substring(0, k), item.Substring(k + 1)) ? "ok" : "FAILED"));
            }
            AssetDatabase.SaveAssets();
        }
    }
}
