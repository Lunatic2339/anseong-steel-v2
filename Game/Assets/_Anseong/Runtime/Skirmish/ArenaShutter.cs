using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 출격 격납고의 말아 올리는 셔터. 게임은 <see cref="Open"/> 하나만 바꾼다(0 다 닫힘, 1 다 열림).
    /// 판은 아래 끝이 올라가고 위쪽이 통 안으로 말려 들어가는 것처럼 보이도록, 값이 바뀔 때마다 보이는 부분만 다시 만든다.
    /// 문틈으로 들어오는 빛(바깥에서 안으로 비추는 등)의 세기도 같이 바뀐다.
    /// 이 물건의 앞(+z)이 문 바깥이다.
    /// </summary>
    [ExecuteAlways]
    public class ArenaShutter : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float open;
        [SerializeField] float width = 25f, height = 37.5f;
        [SerializeField, Tooltip("셔터 그림 한 장이 덮는 높이.")] float panel = 12.5f;
        [SerializeField, Tooltip("그림에서 셔터가 차지하는 세로 범위.")] Vector2 pictureBand = new Vector2(0.012f, 0.572f);
        [SerializeField] MeshFilter curtain;
        [SerializeField, Tooltip("문으로 들어오는 빛. 다 열렸을 때의 세기는 fullLight.")] Light[] daylight = new Light[0];
        [SerializeField] float fullLight = 2f;

        Mesh mesh;

        /// <summary>0 다 닫힘, 1 다 열림.</summary>
        public float Open
        {
            get => open;
            set { open = Mathf.Clamp01(value); Rebuild(); }
        }

        /// <summary>셔터 아래 끝의 높이(땅에서). 로봇이 지나갈 수 있는지 볼 때 쓴다.</summary>
        public float GapHeight => height * open;

        public void Bind(MeshFilter sheet, Light[] lights, float lightAtFull, float doorWidth, float doorHeight)
        {
            curtain = sheet; daylight = lights; fullLight = lightAtFull; width = doorWidth; height = doorHeight;
            Rebuild();
        }

        void OnEnable() { Rebuild(); }
        void OnValidate() { if (isActiveAndEnabled) Rebuild(); }
        void OnDestroy() { if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); } }

        void Rebuild()
        {
            foreach (var light in daylight) if (light != null) { light.intensity = fullLight * open; light.enabled = open > 0.001f; }
            if (curtain == null) return;
            if (mesh == null) { mesh = new Mesh { name = "Arena shutter curtain", hideFlags = HideFlags.DontSave }; mesh.MarkDynamic(); }
            var vertices = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>(); var inner = new List<int>();
            float bottom = height * open;
            for (float y = bottom; y < height - 0.001f; y += panel)
            {
                float top = Mathf.Min(y + panel, height);
                float vEnd = Mathf.Lerp(pictureBand.x, pictureBand.y, (top - y) / panel);
                for (int half = 0; half < 2; half++)
                {
                    float x0 = -width * 0.5f + half * width * 0.5f, x1 = x0 + width * 0.5f;
                    // 바깥 면(+z에서 보임)과 안쪽 면(-z에서 보임)
                    for (int side = 0; side < 2; side++)
                    {
                        float z = side == 0 ? 0.05f : -0.05f;
                        int i = vertices.Count;
                        vertices.Add(new Vector3(x0, y, z)); vertices.Add(new Vector3(x1, y, z)); vertices.Add(new Vector3(x1, top, z)); vertices.Add(new Vector3(x0, top, z));
                        float u0 = side == 0 ? 1f : 0f, u1 = 1f - u0;
                        uvs.Add(new Vector2(u0, pictureBand.x)); uvs.Add(new Vector2(u1, pictureBand.x)); uvs.Add(new Vector2(u1, vEnd)); uvs.Add(new Vector2(u0, vEnd));
                        if (side == 0) triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                        else inner.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                    }
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs);
            // 바깥 면과 안쪽 면은 재질이 다르다(안쪽은 어둡다)
            mesh.subMeshCount = 2; mesh.SetTriangles(triangles, 0); mesh.SetTriangles(inner, 1);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            curtain.sharedMesh = mesh;
            var shown = curtain.GetComponent<Renderer>();
            if (shown != null) shown.enabled = triangles.Count > 0;
        }
    }
}
