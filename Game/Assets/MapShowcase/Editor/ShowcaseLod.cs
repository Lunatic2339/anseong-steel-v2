using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Anseong.MapShowcase.Editor
{
    /// Light copies of the generated models for things seen from far away.
    /// The meshes are simplified outside Unity (Blender "Decimate / collapse", which keeps the texture coordinates):
    ///   1. ShowcaseLod.Export writes every generated mesh as OBJ into SourceAssets/ShowcaseLod (not in version control)
    ///   2. SourceAssets/ShowcaseLod/decimate.py (run with blender -b) writes <mesh>_<Level>.obj next to them
    ///   3. the next ShowcaseBuild.BuildAll picks those up through Light() and stores them as mesh assets in the project
    public static class ShowcaseLod
    {
        const string Root = "Assets/MapShowcase";
        public const string Work = "../SourceAssets/ShowcaseLod";
        /// Where the OBJ files are. "-lodWork <folder>" points a second checkout (a git worktree) at the one folder that has them.
        public static string WorkDir { get { return ShowcaseCapture.Arg("-lodWork", Work); } }

        public static void Export()
        {
            Directory.CreateDirectory(Work); int n = 0; var inv = CultureInfo.InvariantCulture;
            foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { Root + "/Meshes" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid); var name = Path.GetFileNameWithoutExtension(path);
                if (!name.Contains("_Mesh")) continue;
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (m == null || !m.isReadable) { Debug.LogWarning("SHOWCASE lod export skipped " + name); continue; }
                var v = m.vertices; var uv = m.uv; var nr = m.normals; var sb = new StringBuilder(v.Length * 60);
                foreach (var p in v) sb.Append("v ").Append(p.x.ToString("R", inv)).Append(' ').Append(p.y.ToString("R", inv)).Append(' ').Append(p.z.ToString("R", inv)).Append('\n');
                foreach (var t in uv) sb.Append("vt ").Append(t.x.ToString("R", inv)).Append(' ').Append(t.y.ToString("R", inv)).Append('\n');
                foreach (var p in nr) sb.Append("vn ").Append(p.x.ToString("R", inv)).Append(' ').Append(p.y.ToString("R", inv)).Append(' ').Append(p.z.ToString("R", inv)).Append('\n');
                var tr = m.triangles;
                for (int i = 0; i < tr.Length; i += 3)
                {
                    sb.Append("f");
                    for (int k = 0; k < 3; k++) { int a = tr[i + k] + 1; sb.Append(' ').Append(a).Append('/').Append(a).Append('/').Append(a); }
                    sb.Append('\n');
                }
                File.WriteAllText(Work + "/" + name + ".obj", sb.ToString()); n++;
            }
            Debug.Log("SHOWCASE lod exported " + n);
        }

        static Mesh ReadObj(string file, string assetPath)
        {
            var m = ParseObj(file); m.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.DeleteAsset(assetPath); AssetDatabase.CreateAsset(m, assetPath);
            return m;
        }

        static Mesh ParseObj(string file)
        {
            var inv = CultureInfo.InvariantCulture; var pv = new List<Vector3>(); var pt = new List<Vector2>(); var pn = new List<Vector3>();
            var map = new Dictionary<string, int>(); var ov = new List<Vector3>(); var ot = new List<Vector2>(); var on = new List<Vector3>(); var tri = new List<int>();
            foreach (var line in File.ReadLines(file))
            {
                if (line.Length < 3) continue;
                if (line[0] == 'v' && line[1] == ' ') { var s = line.Split(' '); pv.Add(new Vector3(float.Parse(s[1], inv), float.Parse(s[2], inv), float.Parse(s[3], inv))); }
                else if (line[0] == 'v' && line[1] == 't') { var s = line.Split(' '); pt.Add(new Vector2(float.Parse(s[1], inv), float.Parse(s[2], inv))); }
                else if (line[0] == 'v' && line[1] == 'n') { var s = line.Split(' '); pn.Add(new Vector3(float.Parse(s[1], inv), float.Parse(s[2], inv), float.Parse(s[3], inv))); }
                else if (line[0] == 'f' && line[1] == ' ')
                {
                    var s = line.Split(' '); var idx = new List<int>();
                    for (int k = 1; k < s.Length; k++)
                    {
                        if (s[k].Length == 0) continue;
                        if (!map.TryGetValue(s[k], out int id))
                        {
                            var c = s[k].Split('/'); id = ov.Count; map[s[k]] = id;
                            ov.Add(pv[int.Parse(c[0]) - 1]);
                            ot.Add(c.Length > 1 && c[1].Length > 0 ? pt[int.Parse(c[1]) - 1] : Vector2.zero);
                            on.Add(c.Length > 2 && c[2].Length > 0 ? pn[int.Parse(c[2]) - 1] : Vector3.up);
                        }
                        idx.Add(id);
                    }
                    for (int k = 2; k < idx.Count; k++) { tri.Add(idx[0]); tri.Add(idx[k - 1]); tri.Add(idx[k]); }
                }
            }
            var m = new Mesh { name = Path.GetFileNameWithoutExtension(file) };
            m.indexFormat = ov.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(ov); m.SetUVs(0, ot); m.SetNormals(on); m.SetTriangles(tri, 0); m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        /// The simplified mesh of a level as an asset, read from its OBJ if the project does not have it yet. Null when there is no OBJ.
        public static Mesh ImportLevel(string meshName, string level)
        {
            var ap = Root + "/Meshes/" + meshName + "_" + level + ".asset"; var have = AssetDatabase.LoadAssetAtPath<Mesh>(ap); if (have != null) return have;
            var file = WorkDir + "/" + meshName + "_" + level + ".obj"; return File.Exists(file) ? ReadObj(file, ap) : null;
        }

        /// The material that goes with a simplified mesh: its own re-baked colour texture, matt.
        public static Material LevelMaterial(string meshName, string level)
        {
            var png = WorkDir + "/" + meshName + "_" + level + ".png"; var tp = Root + "/Lod/" + meshName + "_" + level + ".png";
            if (File.Exists(png)) { Directory.CreateDirectory(Root + "/Lod"); File.Copy(png, tp, true); AssetDatabase.ImportAsset(tp); }
            if (!File.Exists(tp)) return null;
            var imp = (TextureImporter)AssetImporter.GetAtPath(tp); imp.sRGBTexture = true; imp.mipmapEnabled = true; imp.anisoLevel = 4; imp.textureCompression = TextureImporterCompression.Compressed; imp.SaveAndReimport();
            var mp = Root + "/Lod/" + meshName + "_" + level + ".mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, mp); }
            mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); mat.color = Color.white; mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Glossiness", 0.12f);
            mat.SetFloat("_SpecularHighlights", 0f); mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); mat.enableInstancing = true; EditorUtility.SetDirty(mat);
            return mat;
        }

        /// Replaces the contents of a simplified mesh asset (and its texture) with a newly made OBJ, keeping the asset itself,
        /// so every prefab and scene that already uses it picks up the new shape without being rebuilt.
        public static bool UpdateInPlace(string meshName, string level)
        {
            var file = WorkDir + "/" + meshName + "_" + level + ".obj"; var ap = Root + "/Meshes/" + meshName + "_" + level + ".asset";
            var dst = AssetDatabase.LoadAssetAtPath<Mesh>(ap); if (!File.Exists(file) || dst == null) { Debug.LogWarning("SHOWCASE lod update: missing " + file + " or " + ap); return false; }
            long before = dst.GetIndexCount(0) / 3; var src = ParseObj(file); var keep = dst.name;
            EditorUtility.CopySerialized(src, dst); dst.name = keep; EditorUtility.SetDirty(dst); Object.DestroyImmediate(src);
            LevelMaterial(meshName, level);
            Debug.Log("SHOWCASE lod update " + meshName + "_" + level + " tris " + before + " -> " + dst.GetIndexCount(0) / 3);
            return true;
        }

        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();

        /// A copy of a generated prefab that uses the simplified meshes of the given level ("Mid", "Far" or "Low").
        /// Returns null when no simplified mesh has been produced for it, so callers fall back to the full model.
        public static GameObject Light(GameObject pf, int unused, string level)
        {
            if (pf == null) return null; var name = pf.name + "_" + level; if (cache.TryGetValue(name, out var done) && done != null) return done;
            var go = Object.Instantiate(pf); go.name = name; int k = 0; long before = 0, after = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var src = mf.sharedMesh; if (src == null) continue;
                var file = WorkDir + "/" + src.name + "_" + level + ".obj"; if (!File.Exists(file)) continue;
                before += src.GetIndexCount(0) / 3; mf.sharedMesh = ReadObj(file, Root + "/Meshes/" + src.name + "_" + level + ".asset"); after += mf.sharedMesh.GetIndexCount(0) / 3; k++;
                // the simplified mesh has its own UV layout and a colour texture baked for it
                var png = WorkDir + "/" + src.name + "_" + level + ".png";
                if (File.Exists(png))
                {
                    Directory.CreateDirectory(Root + "/Lod"); var tp = Root + "/Lod/" + src.name + "_" + level + ".png"; File.Copy(png, tp, true); AssetDatabase.ImportAsset(tp);
                    var imp = (TextureImporter)AssetImporter.GetAtPath(tp); imp.sRGBTexture = true; imp.mipmapEnabled = true; imp.anisoLevel = 4; imp.textureCompression = TextureImporterCompression.Compressed; imp.SaveAndReimport();
                    var mp = Root + "/Lod/" + src.name + "_" + level + ".mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, mp); }
                    mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); mat.color = Color.white; mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Glossiness", 0.12f);
                    mat.SetFloat("_SpecularHighlights", 0f); mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); mat.enableInstancing = true; EditorUtility.SetDirty(mat);
                    var r = mf.GetComponent<Renderer>(); var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = mat; r.sharedMaterials = ms;
                }
            }
            if (k == 0) { Object.DestroyImmediate(go); Debug.LogWarning("SHOWCASE light: no simplified mesh for " + name); return null; }
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var t in go.GetComponentsInChildren<Transform>()) if (t && t.name == "SC_ContactShadow") Object.DestroyImmediate(t.gameObject);
            var path = Root + "/Prefabs/" + name + ".prefab"; AssetDatabase.DeleteAsset(path); var saved = PrefabUtility.SaveAsPrefabAsset(go, path); Object.DestroyImmediate(go);
            Debug.Log("SHOWCASE light " + name + " tris " + before + " -> " + after); cache[name] = saved; return saved;
        }
    }
}
