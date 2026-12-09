using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 두 모델의 겉면(삼각형) 사이 실제 거리(확인용, 2026-12-09). 판정이 "닿았다"고 할 때 화면의 모델끼리 얼마나 떨어져 있는지 잰다.
    /// 피부 렌더러는 지금 자세로 구워서 잰다. 겹쳐 있으면(한쪽의 모서리가 다른 쪽의 삼각형을 뚫으면) 0.
    /// </summary>
    public static class MeshGap
    {
        /// <summary>렌더러들의 삼각형 가운데 near에서 radius 안에 걸친 것(월드 좌표, 삼각형마다 점 셋).</summary>
        public static List<Vector3> Triangles(IEnumerable<Renderer> renderers, Vector3 near, float radius)
        {
            var list = new List<Vector3>();
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.name.StartsWith("[hit]")) continue;
                if (!r.bounds.Intersects(new Bounds(near, Vector3.one * radius * 2f))) continue;
                Mesh mesh = null; Matrix4x4 m; bool baked = false;
                if (r is SkinnedMeshRenderer skin)
                {
                    if (skin.sharedMesh == null || !skin.sharedMesh.isReadable) continue;
                    mesh = new Mesh(); baked = true;
                    skin.BakeMesh(mesh, true);
                    m = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                }
                else
                {
                    var filter = r.GetComponent<MeshFilter>();
                    mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null || !mesh.isReadable) continue;
                    m = r.transform.localToWorldMatrix;
                }
                var v = mesh.vertices;
                var t = mesh.triangles;
                var w = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
                float r2 = radius * radius;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = w[t[i]], b = w[t[i + 1]], c = w[t[i + 2]];
                    if ((a - near).sqrMagnitude > r2 && (b - near).sqrMagnitude > r2 && (c - near).sqrMagnitude > r2) continue;
                    list.Add(a); list.Add(b); list.Add(c);
                }
                if (baked) { if (Application.isPlaying) Object.Destroy(mesh); else Object.DestroyImmediate(mesh); }
            }
            return list;
        }

        /// <summary>
        /// 두 삼각형 묶음 사이 가장 가까운 거리(m). 모서리가 삼각형을 뚫으면 0. 비었으면 -1, 3m 안에 아무것도 없으면 3보다 큰 값.
        /// 삼각형을 0.75m 칸에 나눠 담고 점마다 둘레의 칸만 본다(로봇 모델은 삼각형이 많아 다 맞대 보면 한 번에 몇 분이 걸렸다).
        /// </summary>
        public static float Distance(List<Vector3> a, List<Vector3> b)
        {
            if (a.Count < 3 || b.Count < 3) return -1f;
            float best = Far * Far;
            Side(a, b, ref best);
            if (best > 0f) Side(b, a, ref best);
            return Mathf.Sqrt(best);
        }

        const float Cell = 0.75f, Far = 3.1f;
        const int Reach = 4;

        static Vector3Int CellOf(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        static void Side(List<Vector3> points, List<Vector3> tris, ref float best)
        {
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int j = 0; j + 2 < tris.Count; j += 3)
            {
                var lo = CellOf(Vector3.Min(tris[j], Vector3.Min(tris[j + 1], tris[j + 2])));
                var hi = CellOf(Vector3.Max(tris[j], Vector3.Max(tris[j + 1], tris[j + 2])));
                for (int x = lo.x; x <= hi.x && x <= lo.x + 12; x++)
                    for (int y = lo.y; y <= hi.y && y <= lo.y + 12; y++)
                        for (int z = lo.z; z <= hi.z && z <= lo.z + 12; z++)
                        {
                            var key = new Vector3Int(x, y, z);
                            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                            list.Add(j);
                        }
            }
            var seen = new HashSet<int>();
            for (int i = 0; i + 2 < points.Count; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    var p = points[i + k];
                    var q = points[i + (k + 1) % 3];
                    var c = CellOf(p);
                    int r = Mathf.Min(Reach, Mathf.CeilToInt(Mathf.Sqrt(best) / Cell));
                    seen.Clear();
                    for (int x = -r; x <= r; x++)
                        for (int y = -r; y <= r; y++)
                            for (int z = -r; z <= r; z++)
                            {
                                if (!grid.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out var list)) continue;
                                foreach (int j in list)
                                {
                                    if (!seen.Add(j)) continue;
                                    Vector3 a = tris[j], b = tris[j + 1], cc = tris[j + 2];
                                    float d = (Closest(p, a, b, cc) - p).sqrMagnitude;
                                    if (d < best) best = d;
                                    if (Crosses(p, q, a, b, cc)) { best = 0f; return; }
                                }
                            }
                }
            }
        }

        /// <summary>선분 pq가 삼각형 abc를 뚫는가.</summary>
        public static bool Crosses(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
        {
            var dir = q - p;
            var e1 = b - a; var e2 = c - a;
            var h = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float f = 1f / det;
            var s = p - a;
            float u = f * Vector3.Dot(s, h);
            if (u < 0f || u > 1f) return false;
            var qv = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(dir, qv);
            if (v < 0f || u + v > 1f) return false;
            float t = f * Vector3.Dot(e2, qv);
            return t >= 0f && t <= 1f;
        }

        /// <summary>삼각형 abc에서 p에 가장 가까운 점(Ericson, Real-Time Collision Detection 5.1.5).</summary>
        public static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }
    }
}
