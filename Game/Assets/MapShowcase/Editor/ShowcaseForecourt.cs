using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Anseong.MapShowcase.Editor
{
    /// The blast furnace forecourt is the only place the game uses (plan of 2026-11-26): the player robot and the boss stand on the road
    /// south of the furnace and the helicopter gunner hovers south of them. Everything else is backdrop.
    /// Check() reports what stands where without changing anything. Apply() re-does only this pass on the saved showcase scene,
    /// so the forecourt can be tuned without rebuilding the whole map.
    public static class ShowcaseForecourt
    {
        public static readonly Vector3 Robot = new Vector3(100, 0, 632);    // faces east
        public static readonly Vector3 Boss = new Vector3(122, 0, 632);     // faces west
        public static readonly Vector3 Heli = new Vector3(111, 40, 595);    // gunner's eyes, faces north
        public const float ClearRadius = 25f;      // around the robot and around the boss
        public const float RoadEast = 100f;        // the road east of the boss the intro film walks along
        public const float RoadHalfWidth = 8f;
        public const float EyeHeight = 30f;        // the 35 m robot's cockpit

        /// Distance from (x,z) to the area that has to stay empty; 0 or less means inside it.
        public static float ClearDistance(float x, float z)
        {
            var p = new Vector2(x, z);
            float d = Mathf.Min((p - new Vector2(Robot.x, Robot.z)).magnitude, (p - new Vector2(Boss.x, Boss.z)).magnitude) - ClearRadius;
            float dx = Mathf.Max(Boss.x - x, 0, x - (Boss.x + RoadEast)), dz = Mathf.Max(Mathf.Abs(z - Boss.z) - RoadHalfWidth, 0);
            return Mathf.Min(Mathf.Min(d, Mathf.Sqrt(dx * dx + dz * dz)), SortieClearDistance(x, z));
        }

        /// The sortie hangar (door at X -20, facing east) and the lane the player walks from it to the robot's place: distance to that area.
        public static float SortieClearDistance(float x, float z)
        {
            const float door = -20f, west = -90f, hangarHalf = 36f, laneHalf = 15f;
            float half = x < door ? hangarHalf : laneHalf;
            float dx = Mathf.Max(west - x, 0, x - Robot.x), dz = Mathf.Max(Mathf.Abs(z - Robot.z) - half, 0);
            return Mathf.Sqrt(dx * dx + dz * dz) - (dx <= 0 && dz <= 0 ? Mathf.Min(half - Mathf.Abs(z - Robot.z), Mathf.Min(x - west, Robot.x - x)) : 0);
        }

        static float ClearDistance(Bounds b)
        {
            // nearest of the footprint's centre, corners and edge midpoints
            float best = float.MaxValue;
            for (int i = -1; i <= 1; i++) for (int k = -1; k <= 1; k++) best = Mathf.Min(best, ClearDistance(b.center.x + i * b.extents.x, b.center.z + k * b.extents.z));
            return best;
        }

        static string Path(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

        /// The object a renderer belongs to for the purpose of this pass: the prop instance (child of a holder such as SC_Props), else the renderer itself.
        static Transform Owner(Renderer r)
        {
            var t = r.transform; var lg = r.GetComponentInParent<LODGroup>(); if (lg != null) return lg.transform;
            while (t.parent != null && t.parent.parent != null) t = t.parent;
            return t;
        }

        static IEnumerable<Renderer> Solid()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r.name == "SC_ContactShadow") continue;
                if (r.bounds.size.y < 0.4f && r.bounds.max.y < 0.6f) continue;   // ground, markings
                yield return r;
            }
        }

        static void Box(StringBuilder sb, string title, float x0, float x1, float z0, float z1, float minTop)
        {
            sb.AppendLine("== " + title + "  (X " + x0 + ".." + x1 + ", Z " + z0 + ".." + z1 + ")");
            var box = new Bounds(new Vector3((x0 + x1) / 2, 500, (z0 + z1) / 2), new Vector3(x1 - x0, 2000, z1 - z0));
            var groups = new Dictionary<Transform, Bounds>();
            foreach (var r in Solid())
            {
                if (!box.Intersects(r.bounds) || r.bounds.max.y < minTop) continue;
                var o = Owner(r); if (groups.TryGetValue(o, out var b)) { b.Encapsulate(r.bounds); groups[o] = b; } else groups[o] = r.bounds;
            }
            foreach (var kv in groups.OrderByDescending(e => e.Value.max.y).Take(14))
                sb.AppendLine("   top " + kv.Value.max.y.ToString("F1") + "  bottom " + kv.Value.min.y.ToString("F1") + "  X " + kv.Value.min.x.ToString("F0") + ".." + kv.Value.max.x.ToString("F0") + "  Z " + kv.Value.min.z.ToString("F0") + ".." + kv.Value.max.z.ToString("F0") + "  " + Path(kv.Key));
            if (groups.Count == 0) sb.AppendLine("   nothing");
        }

        /// Lowest and highest mesh point of everything inside a box, read from the vertices (bounds of a big model say nothing about a gap under its girder).
        static void Vertices(StringBuilder sb, string title, Vector3 min, Vector3 max)
        {
            var box = new Bounds((min + max) / 2, max - min); int n = 0; var who = new Dictionary<string, Vector3>();
            foreach (var r in Solid())
            {
                if (!box.Intersects(r.bounds)) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) { if (mf != null) sb.AppendLine("   (unreadable mesh " + Path(r.transform) + ")"); continue; }
                var l2w = r.transform.localToWorldMatrix; int mine = 0; float lo = float.MaxValue, hi = float.MinValue;
                foreach (var v in mf.sharedMesh.vertices) { var w = l2w.MultiplyPoint3x4(v); if (!box.Contains(w)) continue; mine++; lo = Mathf.Min(lo, w.y); hi = Mathf.Max(hi, w.y); }
                if (mine > 0) { n += mine; var k = Path(Owner(r)); var was = who.TryGetValue(k, out var w0) ? w0 : new Vector3(0, float.MaxValue, float.MinValue); who[k] = new Vector3(was.x + mine, Mathf.Min(was.y, lo), Mathf.Max(was.z, hi)); }
            }
            sb.AppendLine("== " + title + "  box " + min + " .. " + max);
            if (n == 0) sb.AppendLine("   no mesh points inside");
            foreach (var e in who.OrderByDescending(e => e.Value.x).Take(6)) sb.AppendLine("   " + e.Key + "  points " + e.Value.x + "  lowest " + e.Value.y.ToString("F1") + "  highest " + e.Value.z.ToString("F1"));
        }

        public static string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("robot " + Robot + "  boss " + Boss + "  heli " + Heli);
            sb.AppendLine("== inside the area that has to stay empty (radius " + ClearRadius + " around robot and boss, road " + RoadEast + " east of the boss, half width " + RoadHalfWidth + ")");
            var inside = new Dictionary<Transform, Bounds>();
            foreach (var r in Solid())
            {
                if (ClearDistance(r.bounds) > 0 || r.bounds.size.x > 60 || r.bounds.size.z > 60) continue;   // the big ones are buildings and landscape, listed below
                var o = Owner(r); if (inside.TryGetValue(o, out var b)) { b.Encapsulate(r.bounds); inside[o] = b; } else inside[o] = r.bounds;
            }
            foreach (var kv in inside.OrderBy(e => e.Value.center.x))
                sb.AppendLine("   " + Path(kv.Key) + "  c " + kv.Value.center.ToString("F0") + " s " + kv.Value.size.ToString("F1") + "  robot " + Vector3.Distance(new Vector3(kv.Value.center.x, 0, kv.Value.center.z), Robot).ToString("F0") + " boss " + Vector3.Distance(new Vector3(kv.Value.center.x, 0, kv.Value.center.z), Boss).ToString("F0"));
            if (inside.Count == 0) sb.AppendLine("   nothing");
            sb.AppendLine("   lights inside: " + string.Join(", ", Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(l => l.enabled && l.type != LightType.Directional && ClearDistance(l.transform.position.x, l.transform.position.z) < 40).Select(l => Path(l.transform) + " " + l.transform.position.ToString("F0") + " range " + l.range + " int " + l.intensity)));
            Box(sb, "furnace south wall", 40, 160, 660, 700, 20);
            Box(sb, "red brick building the boss walks out from behind", 255, 330, 620, 700, 3);
            Box(sb, "long north-south line at X 245", 236, 254, 560, 700, 1);
            Box(sb, "anything else on the road east of the boss", 147, 330, 620, 644, 1);
            // helicopter: eyes at Heli, rotor radius 6.5 above, tail 14 behind (south)
            Vertices(sb, "helicopter volume (rotor disc and tail)", new Vector3(Heli.x - 8, Heli.y - 6, Heli.z - 16), new Vector3(Heli.x + 8, Heli.y + 8, Heli.z + 8));
            Vertices(sb, "column above and below the helicopter", new Vector3(Heli.x - 8, 1, Heli.z - 16), new Vector3(Heli.x + 8, 120, Heli.z + 8));
            Box(sb, "east sky: tall things east of the boss the drones fly over", 147, 700, 500, 760, 25);
            sb.AppendLine("== everything standing within 75 of the fight (not buildings)");
            var near = new Dictionary<Transform, Bounds>(); var mid = (Robot + Boss) / 2;
            foreach (var r in Solid())
            {
                var c = r.bounds.center; c.y = 0; if (Vector3.Distance(c, mid) > 75 || r.bounds.size.x > 60 || r.bounds.size.z > 60) continue;
                var o = Owner(r); if (near.TryGetValue(o, out var b)) { b.Encapsulate(r.bounds); near[o] = b; } else near[o] = r.bounds;
            }
            foreach (var kv in near.OrderBy(e => ClearDistance(e.Value)))
            {
                var r0 = kv.Key.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.enabled && r.name != "SC_ContactShadow");
                sb.AppendLine("   gap " + ClearDistance(kv.Value).ToString("F0") + "  c " + kv.Value.center.ToString("F0") + " s " + kv.Value.size.ToString("F1") + "  " + Path(kv.Key) + "  mat " + (r0 && r0.sharedMaterial ? r0.sharedMaterial.name : "-"));
            }
            return sb.ToString();
        }

        /// Top-level objects of the map scene the game switches off when it loads the map (review cameras, labels, route lines, rehearsal stand-ins).
        /// Same list as SkirmishSandboxMenu.MapReviewRoots; stills are taken with them hidden so they show what the players see.
        public static readonly string[] ReviewRoots = { "Map35 review controls", "04 Scale proxies", "05 Routes", "06 Labels", "07 Reserved volumes", "08 Review cameras", "09 Control view frusta", "13 Scenario spatial rehearsal" };

        /// Hides the review objects for the stills and returns them so the caller can put them back before the scene is saved.
        public static List<GameObject> HideReviewRoots()
        {
            var hidden = new List<GameObject>();
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.activeSelf && ReviewRoots.Any(n => root.name.StartsWith(n))) { root.SetActive(false); hidden.Add(root); }
            return hidden;
        }

        const string Holder = "SC_Forecourt";

        /// The pass itself, on whatever scene is open. Safe to run again: it first undoes what the last run did.
        public static void ApplyOpen()
        {
            var old = GameObject.Find(Holder); if (old != null) Object.DestroyImmediate(old);
            var props = GameObject.Find("SC_Props"); int back = 0, off = 0;
            if (props != null) foreach (Transform t in props.transform) if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); back++; }
            var root = new GameObject(Holder);

            // 1. nothing stands where the robot and the boss fight, or on the road the boss comes down
            if (props != null)
                foreach (Transform t in props.transform)
                {
                    var rs = t.GetComponentsInChildren<Renderer>().Where(r => r.name != "SC_ContactShadow").ToArray(); if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    if (ClearDistance(b) > 0) continue;
                    t.gameObject.SetActive(false); off++; Debug.Log("SHOWCASE forecourt cleared " + t.name + " at " + b.center.ToString("F0"));
                }

            // 1b. flat black blockout boxes of the earlier plan in front of the furnace (a "last defensive line" of barriers, four "reserve power" cubes)
            int boxes = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name.StartsWith("Z3C reserve power") || t.name.StartsWith("Z3C last defensive line")) { t.gameObject.SetActive(false); boxes++; }
            Debug.Log("SHOWCASE forecourt blockout boxes hidden " + boxes);

            // 1c. the red brick hall at the east end of the road. In the intro film the boss arrives as a missile that blows the hall's
            //     west gable open, then bursts out of it towards the robot. So the map shows the hall after the hit: full model (the film
            //     looks at it from close by), tall enough to hide the 35 m boss, a ragged hole in the west gable, a dark inside, rubble, fire.
            BlownHall(root.transform);

            // 2. floodlights on the furnace's south wall, so it is the brightest thing in the robot pilot's left view under the overcast sky
            //    (aimed north and up from the foot of the wall: they do not reach the fighters on the road)
            float wallZ = 679f, wash = F("-wash", 1.5f);
            foreach (var x in new[] { 68f, 99f, 130f })
            {
                var go = new GameObject("Furnace wall floodlight " + x); go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(x, 3f, wallZ - 34f); go.transform.rotation = Quaternion.LookRotation(new Vector3(x, 50f, wallZ + 6f) - go.transform.position);
                var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 105f; l.innerSpotAngle = 70f; l.range = 120f; l.intensity = wash; l.color = new Color(1f, .91f, .76f);
                l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
            }
            Debug.Log("SHOWCASE forecourt: props back " + back + " cleared " + off + " wall light " + wash);
        }

        static void BlownHall(Transform holder)
        {
            const string R = "Assets/MapShowcase";
            float top = F("-brick", 55f);   /* tall enough for the 35 m boss to stand up inside; also the proportions of the film storyboard */ var bg = GameObject.Find("SC_BackgroundBuildings"); Transform old = null; var ob = new Bounds();
            if (bg != null)
                foreach (Transform t in bg.transform)
                {
                    var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => r.name != "SC_ContactShadow").ToArray(); if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    if (b.center.x < 255 || b.center.x > 330 || b.center.z < 620 || b.center.z > 700 || b.size.y < 5) continue;
                    old = t; ob = b;
                }
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(R + "/Prefabs/B04_SteelHall.prefab");
            if (old == null || pf == null) { Debug.LogWarning("SHOWCASE forecourt: brick hall or its full model not found"); return; }
            old.gameObject.SetActive(false);   // the light stand-in copy
            var hall = (GameObject)PrefabUtility.InstantiatePrefab(pf, holder); hall.name = "Brick hall (blown open)";
            // same footprint as the stand-in, turned so the gable with the two big doors faces west, towards the robot (as in the film's storyboard)
            Bounds HB() { var rs = hall.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
            float yaw = F("-hallYaw", 0f); hall.transform.localScale = Vector3.one; hall.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            var hb = HB(); bool swap = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) > 0.7f; float sx = ob.size.x / hb.size.x, sz = ob.size.z / hb.size.z, sy = (top + 0.3f) / hb.size.y;
            hall.transform.localScale = swap ? new Vector3(sz, sy, sx) : new Vector3(sx, sy, sz);
            hb = HB(); hall.transform.position += new Vector3(ob.center.x - hb.center.x, -0.3f - hb.min.y, ob.center.z - hb.center.z); hb = HB();
            float west = hb.min.x, cz = hb.center.z;

            // the hole: drop the triangles of the west gable inside a ragged outline about 30 wide and 31 tall
            int removed = 0, n = 0;
            foreach (var mf in hall.GetComponentsInChildren<MeshFilter>())
            {
                var src = mf.sharedMesh; var m = Object.Instantiate(src); m.name = "SC_BrickHall_Blown" + (n == 0 ? "" : n.ToString());
                var v = src.vertices; var l2w = mf.transform.localToWorldMatrix;
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    var t = src.GetTriangles(sub); var keep = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var c = l2w.MultiplyPoint3x4((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f);
                        float ragged = 2.2f * Mathf.Sin(c.y * 0.9f) + 1.6f * Mathf.Sin(c.z * 1.7f + c.y * 0.4f);
                        // tall enough for the 35 m boss to stand up inside and walk out: 30 wide at the ground, narrowing above 24, up to about 36
                        bool hole = c.x < west + 2.5f && Mathf.Abs(c.z - cz) < 15f + ragged - Mathf.Max(0f, c.y - 26f) * 1.0f && c.y < 38f + ragged;
                        if (hole) { removed++; continue; }
                        keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
                    }
                    m.SetTriangles(keep, sub);
                }
                m.RecalculateBounds(); var mp = R + "/Meshes/" + m.name + ".asset"; AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(m, mp); mf.sharedMesh = m; n++;
            }

            // a dark room behind the hole, so the opening does not show the sky through the far wall
            var darkPath = R + "/Materials/SC_BlownInterior.mat"; var dark = AssetDatabase.LoadAssetAtPath<Material>(darkPath);
            if (dark == null) { dark = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(dark, darkPath); }
            dark.color = new Color(.035f, .03f, .03f); dark.SetFloat("_Glossiness", 0f); dark.SetFloat("_Metallic", 0f); dark.SetFloat("_SpecularHighlights", 0f); dark.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); EditorUtility.SetDirty(dark);
            void Slab(string name, Vector3 centre, Vector3 size)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(g.GetComponent<Collider>()); g.name = name; g.transform.SetParent(hall.transform.parent, false);
                g.transform.position = centre; g.transform.localScale = size; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = dark; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            float deep = 34f, half = 16f, high = 30f, ridge = 39.5f, ridgeHalf = 6f;   // the dark room follows the roof: lower at the sides, higher under the ridge
            Slab("Blown hall inside ridge", new Vector3(west + deep / 2 + 2, ridge, cz), new Vector3(deep, 1, ridgeHalf * 2));
            Slab("Blown hall inside ridge north", new Vector3(west + deep / 2 + 2, (high + ridge) / 2, cz + ridgeHalf), new Vector3(deep, ridge - high, 1));
            Slab("Blown hall inside ridge south", new Vector3(west + deep / 2 + 2, (high + ridge) / 2, cz - ridgeHalf), new Vector3(deep, ridge - high, 1));
            Slab("Blown hall inside back", new Vector3(west + deep, high / 2, cz), new Vector3(1, high, half * 2));
            Slab("Blown hall inside roof north", new Vector3(west + deep / 2 + 2, high, cz + (half + ridgeHalf) / 2), new Vector3(deep, 1, half - ridgeHalf));
            Slab("Blown hall inside roof south", new Vector3(west + deep / 2 + 2, high, cz - (half + ridgeHalf) / 2), new Vector3(deep, 1, half - ridgeHalf));
            Slab("Blown hall inside back top", new Vector3(west + deep, (high + ridge) / 2, cz), new Vector3(1, ridge - high, ridgeHalf * 2));
            Slab("Blown hall inside north", new Vector3(west + deep / 2 + 2, high / 2, cz + half), new Vector3(deep, high, 1));
            Slab("Blown hall inside south", new Vector3(west + deep / 2 + 2, high / 2, cz - half), new Vector3(deep, high, 1));

            // rubble spilling out of the hole, and what still burns
            var wreck = AssetDatabase.LoadAssetAtPath<GameObject>(R + "/Prefabs/Prop_Wreckage.prefab"); var wreckLow = AssetDatabase.LoadAssetAtPath<GameObject>(R + "/Prefabs/Prop_Wreckage_Low.prefab");
            if (wreck != null)
                foreach (var w in new[] { new Vector4(-7, 0, 15, 1.5f), new Vector4(-15, 8, 140, 1.25f), new Vector4(-13, -9, 250, 1.3f), new Vector4(4, 1, 75, 1.4f), new Vector4(-3, -11, 320, 1.0f), new Vector4(-4, 12, 200, 0.9f) })
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(wreck, holder); go.name = "Blown hall rubble";
                    go.transform.position = new Vector3(west + w.x, -0.3f, cz + w.y); go.transform.rotation = Quaternion.Euler(0, w.z, 0); go.transform.localScale = Vector3.one * w.w;
                    var lg = go.AddComponent<LODGroup>(); var full = go.GetComponentsInChildren<Renderer>();
                    if (wreckLow != null)
                    {
                        var low = (GameObject)PrefabUtility.InstantiatePrefab(wreckLow, go.transform); low.transform.localPosition = Vector3.zero; low.transform.localRotation = Quaternion.identity; low.transform.localScale = Vector3.one;
                        lg.SetLODs(new[] { new LOD(0.10f, full), new LOD(0.008f, low.GetComponentsInChildren<Renderer>()) });
                    }
                    else lg.SetLODs(new[] { new LOD(0.008f, full) });
                    lg.RecalculateBounds();
                }
            // the hall itself burns; the fire next to it is switched off (the film was laid out with nothing else burning here). "-hallFire 0" leaves the hall without fire
            var fires = GameObject.Find("SC_Fires"); int firesOff = 0;
            if (fires != null)
                foreach (Transform t in fires.transform)
                {
                    bool near = Vector3.Distance(new Vector3(t.position.x, 0, t.position.z), new Vector3(ob.center.x, 0, ob.center.z)) < 230f;
                    t.gameObject.SetActive(!near); if (near) firesOff++;
                }
            Debug.Log("SHOWCASE forecourt fires near the brick hall switched off " + firesOff);
            var fire = AssetDatabase.LoadAssetAtPath<GameObject>(R + "/Prefabs/SC_FX_Fire.prefab");
            if (fire != null && F("-hallFire", 1f) > 0.5f)
                foreach (var f in new[] { new Vector4(5, 5, 0.75f, 0), new Vector4(-9, -6, 0.45f, 0) })
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(fire, holder); go.name = "Blown hall fire";
                    go.transform.position = new Vector3(west + f.x, 0.5f, cz + f.y); go.transform.localScale = Vector3.one * f.z;
                }
            Debug.Log("SHOWCASE forecourt brick hall blown open: top " + ob.max.y.ToString("F1") + " -> " + top + ", west wall X " + west.ToString("F1") + ", centre Z " + cz.ToString("F1") + ", hole triangles " + removed);
        }

        static float F(string key, float def) { return float.Parse(ShowcaseCapture.Arg(key, def.ToString(System.Globalization.CultureInfo.InvariantCulture)), System.Globalization.CultureInfo.InvariantCulture); }

        /// Re-does only this pass on the saved showcase scene and saves it. Stills go to docs/validation/map-showcase/<label>.
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ShowcaseCapture.WorkScene);
            ApplyOpen();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            var label = ShowcaseCapture.Arg("-label", "forecourt-after");
            Directory.CreateDirectory(ShowcaseCapture.OutRoot + "/" + label); File.WriteAllText(ShowcaseCapture.OutRoot + "/" + label + "/report.txt", Report());
            ShowcaseCapture.CaptureOpen(label);
        }

        public static void Check()
        {
            EditorSceneManager.OpenScene(ShowcaseCapture.WorkScene);
            var txt = Report(); var label = ShowcaseCapture.Arg("-label", "forecourt-before");
            Directory.CreateDirectory(ShowcaseCapture.OutRoot + "/" + label); File.WriteAllText(ShowcaseCapture.OutRoot + "/" + label + "/report.txt", txt);
            Debug.Log("SHOWCASE forecourt report\n" + txt);
            ShowcaseCapture.CaptureOpen(label);
        }
    }
}
