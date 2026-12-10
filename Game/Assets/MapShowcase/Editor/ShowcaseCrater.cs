using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Anseong.Skirmish;

namespace Anseong.MapShowcase.Editor
{
    /// <summary>
    /// 벽돌 건물 서쪽 벽(터진 구멍) 앞에 패인 자리. 보스가 미사일로 꽂혀 벽을 터뜨린 자리라, 건물 밖으로 처음 내딛는 발이 여기에 닿는다.
    ///  - 바닥: 부지 바닥 판(SC_Ground_Site)의 윗면은 930×1100짜리 삼각형 둘이다. 그 둘을 빼고 같은 사각형을 둥근 구멍이 난 판으로 다시 짠다.
    ///    원래 모델(SC_Ground_Site.asset)은 그대로 두고 사본(SC_Ground_Site_Crater.asset)을 쓴다.
    ///  - 구덩이: 구멍에 맞춰 끼우는 우묵한 그릇. 가장자리는 바닥보다 조금 솟고(터져 밀려난 흙), 바깥으로 갈수록 바닥 높이로 내려와 맞닿는다.
    ///    바닥과 같은 재질에 같은 그림 좌표(세계 미터)라 이음매가 안 보인다. 위에 그을음을 덮는다.
    ///  - 깨진 바닥 판: 가장자리에 바깥으로 들린 깨진 판(대검 땅 자국과 같은 재질).
    ///  - 건물 앞 잔해 더미, 불, 게임이 던지는 쇳덩이(ArenaParts.chunks)는 놓인 자리의 구덩이 깊이만큼 내린다.
    /// 다시 돌려도 된다: 지난번 것을 지우고, 잔해·불·쇳덩이는 처음 높이를 적어 둔 값에서 다시 내린다.
    /// 앞마당(ShowcaseForecourt)이나 싸움터(ShowcaseArena)를 다시 만들면 그 뒤에 이것도 다시 돌린다.
    /// -executeMethod Anseong.MapShowcase.Editor.ShowcaseCrater.Crater
    /// </summary>
    public static class ShowcaseCrater
    {
        const string ScenePath = "Assets/MapShowcase/Scenes/Steelworks35m_Showcase.unity";
        const string R = "Assets/MapShowcase";
        const string Holder = "SC_Crater";
        /// <summary>바닥 판과 구덩이가 있는 층(ProjectSettings의 30번). 가까운 불빛과 사진용 조명은 이 층을 비추지 않는다.</summary>
        public const string GroundLayerName = "MapGround";

        // 구덩이: 가운데, 구멍 반지름(그릇이 바닥 판과 만나는 곳), 바깥 끝, 깊이, 둘레를 나눈 수
        public static readonly Vector2 Centre = new Vector2(255f, 659f);
        public const float Hole = 15f, Outer = 22f, Depth = 3.2f, Ground = -0.2f;
        // 잔해 더미는 구덩이 안에서 겉면보다 이만큼 더 묻는다(솟은 더미가 아니라 파인 자리에 깔린 잔해로 보이게)
        const float Bury = 1.2f;
        const int Around = 64, InnerRings = 18, OuterRings = 10;

        static float F(string key, float def) { return float.Parse(ShowcaseCapture.Arg(key, def.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture); }

        /// <summary>구덩이 겉면의 높이(세계 좌표). 구덩이 밖은 바닥 높이.</summary>
        public static float HeightAt(float x, float z)
        {
            float dx = x - Centre.x, dz = z - Centre.y, r = Mathf.Sqrt(dx * dx + dz * dz);
            if (r >= Outer) return Ground;
            float a = Mathf.Atan2(dz, dx);
            return Profile(r, a, x, z);
        }

        /// 가운데는 평평하게 깊고, 구멍 둘레에서 가장자리 둔덕(바닥보다 0.7 솟음)으로 오른 뒤 바깥 끝에서 바닥 높이로 내려온다.
        static float Profile(float r, float angle, float x, float z)
        {
            // 가장자리가 동그랗지 않게: 방향마다 둔덕 자리와 높이가 조금씩 다르다
            float wobble = 0.08f * Mathf.Sin(angle * 3f + 0.7f) + 0.05f * Mathf.Sin(angle * 7f + 2.1f);
            float rim = Hole * (1.02f + wobble);
            float lip = 0.7f + 0.35f * Mathf.Sin(angle * 5f + 1.3f);
            float noise = Mathf.PerlinNoise(x * 0.18f + 31f, z * 0.18f + 7f) - 0.5f;
            float y;
            if (r <= rim)
            {
                float s = r / rim;
                float bowl = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, s));   // 1 = 바닥 가운데, 0 = 둔덕 꼭대기
                y = Ground + lip * (1f - bowl) - Depth * bowl + noise * 0.5f * bowl;
            }
            else
            {
                float s = Mathf.InverseLerp(rim, Outer, r);
                y = Ground + lip * (1f - Mathf.SmoothStep(0f, 1f, s)) + noise * 0.3f * (1f - s);
            }
            // 구멍 밖(바닥 판이 남아 있는 곳)은 바닥보다 낮아지면 바닥이 뚫고 나오므로 바닥 바로 위(2cm)보다 내려가지 않는다
            if (r >= Hole) y = Mathf.Max(y, Ground + 0.02f);
            // 바깥 끝은 바닥 바로 위로 모은다
            float edge = Mathf.InverseLerp(Outer - 1.5f, Outer, r);
            return Mathf.Lerp(y, Ground + 0.02f, edge);
        }

        public static void Crater()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            CraterOpen();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("[Crater] CRATER SAVED");
        }

        /// <summary>열려 있는 장면에 패인 자리를 다시 만든다.</summary>
        public static void CraterOpen()
        {
            var old = GameObject.Find(Holder); if (old != null) Object.DestroyImmediate(old);
            var holder = new GameObject(Holder);
            var site = GameObject.Find("SC_Ground_Site");
            if (site == null) { Debug.LogError("[Crater] SC_Ground_Site 를 찾지 못했습니다"); return; }
            var siteFilter = site.GetComponent<MeshFilter>(); var siteRenderer = site.GetComponent<MeshRenderer>();
            var original = AssetDatabase.LoadAssetAtPath<Mesh>($"{R}/Meshes/SC_Ground_Site.asset");
            siteFilter.sharedMesh = SavedMesh("SC_Ground_Site_Crater", HoledGround(original));

            // 구덩이 그릇과 둔덕: 둘레 Around, 반지름 Rings 칸. 구멍 반지름에 고리 하나를 정확히 둔다(바닥 판의 구멍과 맞물린다)
            var radii = new List<float>();
            for (int i = 0; i <= InnerRings; i++) radii.Add(Hole * i / InnerRings);
            for (int i = 1; i <= OuterRings; i++) radii.Add(Hole + (Outer - Hole) * i / OuterRings);
            var bowl = Disc(radii, (x, z) => HeightAt(x, z), 0f, null);
            var bowlObject = Piece("Blast crater bowl", holder.transform, SavedMesh("SC_Crater_Bowl", bowl), siteRenderer.sharedMaterial);
            // 바닥 판과 같은 빛을 받게(라이트 프로브를 끄고 바닥 판의 설정을 그대로). 다르면 불 둘레에서 구덩이만 주황색으로 떠 보인다
            var bowlRenderer = bowlObject.GetComponent<MeshRenderer>();
            bowlRenderer.lightProbeUsage = siteRenderer.lightProbeUsage; bowlRenderer.reflectionProbeUsage = siteRenderer.reflectionProbeUsage;
            bowlRenderer.receiveGI = siteRenderer.receiveGI; bowlRenderer.receiveShadows = siteRenderer.receiveShadows;
            // 바닥 판과 구덩이는 MapGround 층에 두고, 건물 불빛은 이 층을 비추지 않는다.
            // 넓은 바닥 판은 꼭짓점이 수백 m 밖이라 불빛을 받아도 티가 안 났다. 구덩이(꼭짓점이 촘촘하다)만 붉게 떠 보이지 않게 둘 다 빼서 맞춘다.
            int groundLayer = LayerMask.NameToLayer(GroundLayerName);
            if (groundLayer < 0) Debug.LogError("[Crater] MapGround 층이 없습니다(ProjectSettings/TagManager)");
            else
            {
                var groundRoot = GameObject.Find("SC_Ground");
                if (groundRoot != null) foreach (var r in groundRoot.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = groundLayer;
                bowlObject.layer = groundLayer;
                int lights = 0;
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (t.name == "Blown hall fire")
                        foreach (var l in t.GetComponentsInChildren<Light>(true)) { l.cullingMask &= ~(1 << groundLayer); lights++; }
                Debug.Log("[Crater] ground layer " + groundLayer + ", hall fire lights not lighting it " + lights);
            }

            // 그을음: 그릇 겉면을 따라 조금 띄워 덮는다. 그림은 가운데가 진한 얼룩 한 장
            var sootBase = AssetDatabase.LoadAssetAtPath<Material>("Assets/Map35/Materials/local_scorch.mat");
            Material soot = null;
            if (sootBase != null)
            {
                // 땅 자국의 그을음보다 진하게(터진 자리)
                soot = new Material(sootBase) { name = "SC_CraterSoot" };
                soot.SetColor("_Color", new Color(0.07f, 0.06f, 0.05f, 0.95f));
                soot = SavedMaterial("SC_CraterSoot", soot);
            }
            float sootR = Hole * 1.45f;
            var sootRadii = radii.Where(r => r <= sootR).ToList(); sootRadii.Add(sootR);
            var sootMesh = Disc(sootRadii, (x, z) => HeightAt(x, z), 0.05f, sootR);
            if (soot != null) Piece("Blast crater soot", holder.transform, SavedMesh("SC_Crater_Soot", sootMesh), soot);

            // 가장자리에 바깥으로 들린 깨진 바닥 판, 안쪽 비탈에 흩어진 판
            // 깨진 판은 주변 바닥과 같은 콘크리트(그림 좌표도 세계 미터라 바닥 무늬가 이어진다)
            Piece("Blast crater slabs", holder.transform, SavedMesh("SC_Crater_Slabs", Slabs()), siteRenderer.sharedMaterial);

            // 잔해 더미, 불, 던질 쇳덩이를 구덩이 겉면으로 내린다(처음 높이는 이름표 칸에 적어 둔 값)
            int sunk = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool rubble = t.name == "Blown hall rubble" || t.name == "Blown hall fire";
                bool chunk = t.name.StartsWith("Throw chunk");
                if (!rubble && !chunk) continue;
                var p = t.position;
                float baseY = BaseHeight(t, p.y);
                float drop = HeightAt(p.x, p.z) - Ground;
                float r = Vector2.Distance(new Vector2(p.x, p.z), Centre);
                if (t.name == "Blown hall rubble" && r < Hole) drop -= Bury * (1f - r / Hole);
                t.position = new Vector3(p.x, baseY + drop, p.z);
                if (Mathf.Abs(drop) > 0.01f) sunk++;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Crater] {0} at ({1:0.0}, {2:0.0}) y {3:0.00} -> {4:0.00}", t.name, p.x, p.z, baseY, t.position.y));
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Crater] centre {0} hole {1} outer {2} depth {3}; moved down {4}", Centre, Hole, Outer, Depth, sunk));
        }

        /// 잔해·불·쇳덩이의 처음 높이. 처음 돌릴 때 그 물건에 빈 자식("crater base y=…")으로 적어 두고, 다시 돌릴 때는 그 값을 쓴다.
        static float BaseHeight(Transform t, float now)
        {
            foreach (Transform c in t)
                if (c.name.StartsWith("crater base y="))
                    return float.Parse(c.name.Substring("crater base y=".Length), CultureInfo.InvariantCulture);
            var note = new GameObject("crater base y=" + now.ToString("0.###", CultureInfo.InvariantCulture));
            note.transform.SetParent(t, false);
            return now;
        }

        /// <summary>
        /// 바닥 판에서 구덩이 가운데를 덮는 큰 윗면 삼각형을 빼고, 같은 사각형을 둥근 구멍(반지름 Hole, 둘레 Around)이 난 판으로 다시 짠다.
        /// 구멍 둘레의 점은 그릇의 고리와 같은 자리라 틈이 없다.
        /// </summary>
        static Mesh HoledGround(Mesh source)
        {
            var v = source.vertices; var n = source.normals; var tg = source.tangents; var col = source.colors; var uv = source.uv;
            var tris = source.triangles;
            var c = new Vector3(Centre.x, 0f, Centre.y);
            bool Top(int i) { Vector3 a = v[tris[i]], b = v[tris[i + 1]], d = v[tris[i + 2]]; return Vector3.Cross(b - a, d - a).y > 0f && Mathf.Abs(a.y - Ground) < 0.05f && Mathf.Abs(b.y - Ground) < 0.05f && Mathf.Abs(d.y - Ground) < 0.05f; }
            // 구덩이 가운데를 덮는 윗면 삼각형. 그 삼각형의 사각형(축에 나란한 판)을 구한다
            int hit = -1;
            for (int i = 0; i < tris.Length; i += 3) if (Top(i) && Inside(c, v[tris[i]], v[tris[i + 1]], v[tris[i + 2]])) { hit = i; break; }
            if (hit < 0) { Debug.LogError("[Crater] 구덩이 자리를 덮는 바닥 삼각형이 없습니다"); return Object.Instantiate(source); }
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; int sample = tris[hit];
            for (int k = 0; k < 3; k++) { var p = v[tris[hit + k]]; x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
            // 같은 사각형을 이루는 윗면 삼각형(꼭짓점이 모두 사각형의 모서리)을 다 뺀다
            bool Corner(Vector3 p) => (Mathf.Abs(p.x - x0) < 0.01f || Mathf.Abs(p.x - x1) < 0.01f) && (Mathf.Abs(p.z - z0) < 0.01f || Mathf.Abs(p.z - z1) < 0.01f);
            var keep = new List<int>(tris.Length);
            var removed = new List<int>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                if (Top(i) && Corner(v[tris[i]]) && Corner(v[tris[i + 1]]) && Corner(v[tris[i + 2]])) { removed.Add(i); continue; }
                keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
            }
            // 사각형을 다시 짠다: 구덩이 둘레의 네모 창(반 변 W) 밖은 네 띠, 창 안은 구멍 둘레와 창 테두리 사이의 고리
            var nv = new List<Vector3>(v); var nn = new List<Vector3>(n); var nt = new List<Vector4>(tg);
            var nc = col.Length == v.Length ? new List<Color>(col) : null; var nuv = new List<Vector2>(uv);
            int Add(float x, float z)
            {
                nv.Add(new Vector3(x, Ground, z)); nn.Add(Vector3.up); nt.Add(tg.Length > sample ? tg[sample] : new Vector4(1, 0, 0, -1));
                if (nc != null) nc.Add(col[sample]);
                nuv.Add(new Vector2(x, z));
                return nv.Count - 1;
            }
            void Quad(int a, int b, int cc, int d) { keep.Add(a); keep.Add(b); keep.Add(cc); keep.Add(a); keep.Add(cc); keep.Add(d); }
            // 위에서 볼 때 앞면: (x0,z0)->(x0,z1)->(x1,z1)->(x1,z0) 차례가 시계 방향
            void Rect(float ax, float az, float bx, float bz)
            {
                if (bx - ax < 0.01f || bz - az < 0.01f) return;
                Quad(Add(ax, az), Add(ax, bz), Add(bx, bz), Add(bx, az));
            }
            float W = Hole + 6f, wx0 = Centre.x - W, wx1 = Centre.x + W, wz0 = Centre.y - W, wz1 = Centre.y + W;
            Rect(x0, z0, wx0, z1);          // 서쪽 띠
            Rect(wx1, z0, x1, z1);          // 동쪽 띠
            Rect(wx0, z0, wx1, wz0);        // 남쪽 띠
            Rect(wx0, wz1, wx1, z1);        // 북쪽 띠
            // 고리: 구멍 둘레의 점과, 같은 방향으로 네모 창 테두리에 닿는 점
            var inner = new int[Around]; var outer = new int[Around];
            for (int k = 0; k < Around; k++)
            {
                float a = k * Mathf.PI * 2f / Around, cx = Mathf.Cos(a), sz = Mathf.Sin(a);
                inner[k] = Add(Centre.x + cx * Hole, Centre.y + sz * Hole);
                float reach = W / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(sz));
                outer[k] = Add(Centre.x + cx * reach, Centre.y + sz * reach);
            }
            // 모서리 넷은 고리 점이 안 닿으므로 따로 메운다: 각 고리 칸이 모서리를 지나면 그 모서리 점을 끼운다
            var corners = new[] { new Vector2(wx1, wz1), new Vector2(wx0, wz1), new Vector2(wx0, wz0), new Vector2(wx1, wz0) };
            var cornerIndex = corners.Select(p => Add(p.x, p.y)).ToArray();
            float AngleOf(Vector2 p) { float a = Mathf.Atan2(p.y - Centre.y, p.x - Centre.x); return a < 0 ? a + Mathf.PI * 2f : a; }
            for (int k = 0; k < Around; k++)
            {
                int k2 = (k + 1) % Around;
                float a0 = k * Mathf.PI * 2f / Around, a1 = (k + 1) * Mathf.PI * 2f / Around;
                // 반시계(각도가 느는 쪽)로 돈다. 위에서 볼 때 시계 방향이 되게 차례를 잡는다
                int corner = -1;
                for (int q = 0; q < 4; q++) { float ca = AngleOf(corners[q]); if (ca > a0 && ca < a1) corner = cornerIndex[q]; }
                if (corner < 0) Quad(inner[k], inner[k2], outer[k2], outer[k]);
                else
                {
                    keep.Add(inner[k]); keep.Add(inner[k2]); keep.Add(corner);
                    keep.Add(inner[k]); keep.Add(corner); keep.Add(outer[k]);
                    keep.Add(inner[k2]); keep.Add(outer[k2]); keep.Add(corner);
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(nv); m.SetNormals(nn); m.SetTangents(nt); if (nc != null) m.SetColors(nc); m.SetUVs(0, nuv);
            m.SetTriangles(keep, 0); m.RecalculateBounds();
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Crater] ground: removed {0} top triangles of X {1}~{2} Z {3}~{4}, now {5} triangles", removed.Count, x0, x1, z0, z1, keep.Count / 3));
            return m;
        }

        static bool Inside(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float S(Vector3 p1, Vector3 p2, Vector3 p3) { return (p1.x - p3.x) * (p2.z - p3.z) - (p2.x - p3.x) * (p1.z - p3.z); }
            float d1 = S(p, a, b), d2 = S(p, b, c), d3 = S(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        /// <summary>
        /// 가운데에서 바깥으로 고리를 둔 둥근 판. 높이는 height(x, z)에 lift를 더한 것.
        /// 그림 좌표는 radial이 없으면 세계 미터(바닥과 이어진다), 있으면 그 반지름에 한 장(그을음 얼룩).
        /// </summary>
        static Mesh Disc(List<float> radii, System.Func<float, float, float> height, float lift, float? radial)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector2 UV(float x, float z) => radial.HasValue ? new Vector2((x - Centre.x) / (2f * radial.Value) + 0.5f, (z - Centre.y) / (2f * radial.Value) + 0.5f) : new Vector2(x, z);
            v.Add(new Vector3(Centre.x, height(Centre.x, Centre.y) + lift, Centre.y)); uv.Add(UV(Centre.x, Centre.y));
            for (int i = 1; i < radii.Count; i++)
                for (int k = 0; k < Around; k++)
                {
                    float a = k * Mathf.PI * 2f / Around, x = Centre.x + Mathf.Cos(a) * radii[i], z = Centre.y + Mathf.Sin(a) * radii[i];
                    v.Add(new Vector3(x, height(x, z) + lift, z)); uv.Add(UV(x, z));
                }
            int Ring(int i, int k) => 1 + (i - 1) * Around + (k % Around);
            // 각도가 느는 쪽으로 돌 때 위에서 시계 방향이 되게: 가운데 -> 다음 점 -> 이 점
            for (int k = 0; k < Around; k++) { t.Add(0); t.Add(Ring(1, k + 1)); t.Add(Ring(1, k)); }
            for (int i = 1; i < radii.Count - 1; i++)
                for (int k = 0; k < Around; k++)
                {
                    int a = Ring(i, k), b = Ring(i, k + 1), c = Ring(i + 1, k + 1), d = Ring(i + 1, k);
                    t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d);
                }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>깨진 바닥 판: 둔덕 둘레에 바깥으로 들린 큰 판, 안쪽 비탈과 바닥에 흩어진 작은 판. 한 메쉬.</summary>
        static Mesh Slabs()
        {
            var rng = new System.Random(20261211);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var sv = new List<Vector3>(); var suv = new List<Vector2>(); var st = new List<int>();
            void Slab(Vector3 at, Quaternion turn, float radius, float thick, int corners)
            {
                var ring = new Vector3[corners];
                for (int k = 0; k < corners; k++) { float a = (k + Rand(-0.25f, 0.25f)) / corners * Mathf.PI * 2f, r = radius * Rand(0.65f, 1.1f); ring[k] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); }
                Vector3 P(Vector3 local) => at + turn * local;
                Vector2 UV(Vector3 w) => new Vector2(w.x + w.y * 0.6f, w.z + w.y * 0.6f);
                void Tri(Vector3 a, Vector3 b, Vector3 c) { int n = sv.Count; sv.Add(a); sv.Add(b); sv.Add(c); suv.Add(UV(a)); suv.Add(UV(b)); suv.Add(UV(c)); st.Add(n); st.Add(n + 1); st.Add(n + 2); }
                var up = Vector3.up * thick * 0.5f;
                for (int k = 0; k < corners; k++)
                {
                    var p0 = ring[k]; var p1 = ring[(k + 1) % corners];
                    Tri(P(up), P(p1 + up), P(p0 + up));
                    Tri(P(-up), P(p0 - up), P(p1 - up));
                    Tri(P(p0 + up), P(p1 + up), P(p1 - up)); Tri(P(p0 + up), P(p1 - up), P(p0 - up));
                }
            }
            // 둔덕 위: 바깥으로 들린 판(터진 쪽, 가운데 쪽 모서리가 들린다)
            for (int i = 0; i < 34; i++)
            {
                float a = Rand(0f, Mathf.PI * 2f), r = Hole * Rand(0.92f, 1.25f);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float x = Centre.x + dir.x * r, z = Centre.y + dir.z * r;
                float radius = Rand(1.4f, 3.2f), thick = Rand(0.35f, 0.6f);
                var tilt = Quaternion.AngleAxis(Rand(14f, 38f), Vector3.Cross(Vector3.up, dir));   // 안쪽 모서리가 들린다
                var turn = tilt * Quaternion.Euler(0f, Rand(0f, 360f), 0f);
                Slab(new Vector3(x, HeightAt(x, z) + thick * 0.3f + radius * 0.15f, z), turn, radius, thick, rng.Next(4, 7));
            }
            // 안쪽 비탈과 바닥: 작은 판이 흩어져 있다
            for (int i = 0; i < 40; i++)
            {
                float a = Rand(0f, Mathf.PI * 2f), r = Hole * Mathf.Sqrt(Rand(0.02f, 0.85f));
                float x = Centre.x + Mathf.Cos(a) * r, z = Centre.y + Mathf.Sin(a) * r;
                float radius = Rand(0.6f, 1.6f), thick = Rand(0.25f, 0.45f);
                var turn = Quaternion.Euler(Rand(-25f, 25f), Rand(0f, 360f), Rand(-25f, 25f));
                Slab(new Vector3(x, HeightAt(x, z) + thick * 0.2f, z), turn, radius, thick, rng.Next(4, 7));
            }
            var m = new Mesh(); m.SetVertices(sv); m.SetUVs(0, suv); m.SetTriangles(st, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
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

        static GameObject Piece(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}
