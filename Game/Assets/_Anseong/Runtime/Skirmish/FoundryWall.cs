using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 시연 전장에만 있는 조립동. 외벽의 일부와 처마가 충격점부터 무너진다.
    /// 같은 시각은 항상 같은 자세다. 물리 시간이나 프레임 순서에 의존하지 않는다.
    /// </summary>
    public sealed class FoundryWall : IDisposable
    {
        enum Surface { Brick, Soot, Rust, Steel, Glass, Zinc, Cement, Ochre }
        static readonly Color32[] Colors =
        {
            new Color32(143, 77, 56, 255), new Color32(113, 64, 47, 255),
            new Color32(112, 62, 38, 255), new Color32(59, 64, 66, 255),
            new Color32(49, 73, 89, 255), new Color32(122, 132, 134, 255),
            new Color32(138, 132, 117, 255), new Color32(191, 133, 54, 255)
        };

        const int Tile = 128;
        const float Gravity = 13f;
        static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
        readonly System.Random random = new System.Random(147);
        readonly GameObject building;
        readonly Mesh mesh;
        readonly Material material;
        readonly Texture2D sheet;
        readonly List<Vector3> original = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        readonly List<Part> parts = new List<Part>();
        readonly Vector3[] deformed;
        float lastSample = -1f;

        struct Part
        {
            public int start, end;
            public float delay, speed, flight, bounce;
            public Vector3 center, drift, rotation;
        }

        public FoundryWall(Transform arena, Material lit)
        {
            building = new GameObject("Foundry • assembly hall");
            building.transform.SetParent(arena, false);
            Vector2 anchor = FoundryDuel.WallPoint;
            building.transform.localPosition = new Vector3(anchor.x, 0f, anchor.y);
            sheet = MakeSheet();
            material = new Material(lit)
            {
                name = "Foundry • weathered cladding", mainTexture = sheet,
                mainTextureScale = Vector2.one, mainTextureOffset = Vector2.zero, color = Color.white
            };
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", .17f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", .08f);
            BuildFrame();
            BuildFacade();
            mesh = new Mesh { name = "Foundry • impact bay" };
            mesh.MarkDynamic();
            mesh.SetVertices(original);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            deformed = original.ToArray();
            building.AddComponent<MeshFilter>().sharedMesh = mesh;
            building.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void Release(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }

        public void Dispose()
        {
            Release(building);
            Release(mesh);
            Release(material);
            Release(sheet);
        }

        float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());

        // 한 장의 재질을 공유해 창틀과 작은 파편까지 한 번에 그린다.
        Texture2D MakeSheet()
        {
            var atlas = new Texture2D(Tile * 4, Tile * 2, TextureFormat.RGB24, true)
            {
                name = "Foundry • masonry and metal", wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[atlas.width * atlas.height];
            for (int k = 0; k < Colors.Length; k++)
            {
                var s = (Surface)k;
                for (int x = 0; x < Tile; x++)
                {
                    float streak = Range(-.24f, .04f);
                    for (int y = 0; y < Tile; y++)
                    {
                        float h = y / (float)Tile;
                        float tone = 1f + Range(-.12f, .12f) + streak * h * h;
                        if (s == Surface.Brick || s == Surface.Soot)
                        {
                            int course = y / 8;
                            int u = x + (course % 2) * 8;
                            tone += Mathf.Sin((u / 16 + course * 31) * 5.26f) * .16f;
                            if (y % 8 == 0 || u % 16 == 0) tone *= .47f;
                            if (y % 8 == 1) tone += .09f;
                        }
                        else if (s == Surface.Glass)
                        {
                            tone = .48f + h * .62f + (x > y * .72f ? 0f : .12f) + Range(-.04f, .04f);
                            if (x % 32 < 2 || y % 32 < 2) tone *= .32f;
                        }
                        else if (s == Surface.Zinc)
                            tone *= .87f + Mathf.Cos(x * Mathf.PI / 4f) * .24f;
                        else if (s == Surface.Rust)
                            tone += Mathf.Sin((x + y * .04f) * .22f) * .13f;
                        Color32 c = Colors[k];
                        int at = (k / 4 * Tile + y) * atlas.width + k % 4 * Tile + x;
                        pixels[at] = new Color32((byte)(c.r * tone), (byte)(c.g * tone), (byte)(c.b * tone), 255);
                    }
                }
            }
            atlas.SetPixels32(pixels);
            atlas.Apply(true, true);
            return atlas;
        }

        void Face(Surface type, Vector3 center, Vector3 u, Vector3 v)
        {
            int start = original.Count;
            original.Add(center - u - v);
            original.Add(center + u - v);
            original.Add(center + u + v);
            original.Add(center - u + v);
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
            float x = (int)type % 4, y = (int)type / 4;
            const float inset = .012f;
            uv.Add(new Vector2((x + inset) / 4f, (y + inset) / 2f));
            uv.Add(new Vector2((x + 1f - inset) / 4f, (y + inset) / 2f));
            uv.Add(new Vector2((x + 1f - inset) / 4f, (y + 1f - inset) / 2f));
            uv.Add(new Vector2((x + inset) / 4f, (y + 1f - inset) / 2f));
        }

        void Box(Surface s, float x, float y, float z, float width, float height, float depth, float angle = 0f)
        {
            var p = new Vector3(x, y, z);
            Quaternion r = Quaternion.AngleAxis(angle, Z);
            Vector3 a = r * X * (width * .5f), b = r * Y * (height * .5f), c = Z * (depth * .5f);
            Face(s, p + a, -c, b); Face(s, p - a, c, b);
            Face(s, p + b, a, -c); Face(s, p - b, a, c);
            Face(s, p + c, a, b); Face(s, p - c, -a, b);
        }

        void BuildFrame()
        {
            // 앞면은 8칸 너비, 높이 8단이다. 깊은 내부 철골과 2층 작업 발판을 남긴다.
            Box(Surface.Cement, 0f, .45f, 7.3f, 27.6f, .9f, 16.4f);
            Box(Surface.Steel, 0f, 12f, 14.8f, 26f, 24f, .6f);
            Box(Surface.Steel, 0f, 24f, 10.1f, 27f, .6f, 10.6f);
            Box(Surface.Zinc, 0f, 24.4f, 10.1f, 27.3f, .21f, 10.9f);
            Box(Surface.Rust, 0f, 23.15f, 5.5f, 26f, .7f, .4f);
            Box(Surface.Steel, 0f, 7.65f, 11.85f, 26f, .35f, 6.1f);
            Box(Surface.Ochre, 0f, 9f, 8.95f, 26f, .12f, .18f);
            for (int i = -6; i <= 6; i++)
                Box(Surface.Ochre, i * 2f, 8.3f, 8.95f, .11f, 1.34f, .12f);
            for (int i = -2; i <= 2; i++)
            {
                float x = i * 6.5f;
                Box(Surface.Steel, x, 12f, 6.4f, .55f, 24f, .7f);
                Box(Surface.Rust, x, 12f, 6f, .78f, 24f, .18f);
                Box(Surface.Steel, x, 19f, 12f, .7f, 10f, .7f);
                Box(Surface.Zinc, x, 15f, 13.4f, 5f, 3.1f, .45f);
                if (i == 2) continue;
                Box(Surface.Rust, x + 3.25f, 18.6f, 6.7f, .35f, 10.5f, .32f, 36f);
                Box(Surface.Steel, x + 3.25f, 18.6f, 7f, .33f, 10.5f, .32f, -36f);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side * 13f;
                for (int col = 0; col < 5; col++)
                {
                    float z = 1.5f + 3f * col;
                    for (int row = 0; row < 8; row++)
                        Box(row == 5 || row == 6 ? Surface.Glass : Surface.Soot,
                            edge, 1.5f + row * 3f, z, .42f, 3f, 3f);
                    Box(Surface.Steel, edge, 12f, z - 1.5f, .82f, 24f, .29f);
                }
                Box(Surface.Steel, edge, 12f, .08f, .9f, 24f, .92f);
                Box(Surface.Rust, edge, 12f, -.43f, 1.05f, 24f, .17f);
                Box(Surface.Cement, edge, 1.8f, .1f, 1.38f, 3.6f, 1.5f);
                Box(Surface.Rust, edge, 21.2f, 7.5f, .95f, .42f, 15f);
                Box(Surface.Rust, edge, 14.8f, 7.5f, .95f, .42f, 15f);
                // 측벽 처마와 옥상 환기 설비
                Box(Surface.Zinc, edge * .86f, 24.25f, 2f, 4.5f, .6f, 6f);
                Box(Surface.Steel, edge * .86f, 23.6f, -.95f, 4.6f, .48f, .18f);
                Box(Surface.Rust, edge * .86f, 12f, -.38f, .33f, 23.5f, .32f);
                for (int k = 0; k < 7; k++)
                    Box(Surface.Zinc, edge * .86f, 1f + k * 3.5f, -.38f, .46f, .13f, .48f);
                Box(Surface.Steel, edge * .67f, 24.8f, 10f, 4.2f, .7f, 5.2f);
                Box(Surface.Zinc, edge * .67f, 26.35f, 10f, 3.7f, 2.5f, 4.6f);
                for (int k = 0; k < 6; k++)
                    Box(Surface.Steel, edge * .67f, 25.46f + .32f * k, 7.62f, 3.42f, .17f, .27f);
                Box(Surface.Rust, edge * .67f, 27.63f, 10f, 4.02f, .17f, 4.96f);
            }
        }

        void BuildFacade()
        {
            for (int col = 0; col < 8; col++)
            {
                float x = (col - 3.5f) * 3.25f;
                for (int row = 0; row < 8; row++)
                {
                    float y = row * 3f + 1.5f;
                    int start = original.Count;
                    bool glass = row == 5 || row == 6;
                    var finish = row == 0 ? Surface.Cement : glass ? Surface.Glass
                        : Range(0f, 1f) < .7f ? Surface.Brick : Surface.Soot;
                    Box(finish, x, y, .25f, 3.25f, 3f, .5f);
                    if (glass)
                    {
                        Box(Surface.Steel, x, y, -.11f, 3.25f, .13f, .22f);
                        Box(Surface.Steel, x, y, -.11f, .14f, 3f, .22f);
                    }
                    if (row == 0 || row == 4 || row == 6 || row == 7)
                        Box(Surface.Rust, x, y + 1.38f, -.11f, 3.25f, .29f, .36f);
                    Box(Surface.Steel, x - 1.59f, y, -.1f, .2f, 3f, .36f);
                    if (col == 0 || col == 7 || row < 1 || (row <= 2 && (col == 1 || col == 6))) continue;
                    PartAt(start, new Vector3(x, y, .22f), false);
                }
                if (col == 0 || col == 7) continue;
                int top = original.Count;
                Box(Surface.Zinc, x, 24.25f, 1.92f, 3.25f, .28f, 5.6f);
                Box(Surface.Steel, x, 23.96f, -.85f, 3.25f, .43f, .18f);
                PartAt(top, new Vector3(x, 24f, 1.92f), false);
            }
            // 외벽 내부에서 떨어져 나가는 작은 벽돌 조각들.
            for (int i = 0; i < 105; i++)
            {
                var c = new Vector3(Range(-8.7f, 8.7f), Range(7f, 23f), .24f);
                int start = original.Count;
                Box(i % 3 == 0 ? Surface.Cement : Surface.Brick, c.x, c.y, c.z,
                    Range(.29f, .99f), Range(.19f, .58f), Range(.23f, .41f), Range(-64f, 64f));
                PartAt(start, c, true);
            }
        }

        void PartAt(int start, Vector3 center, bool chip)
        {
            float distance = (center - new Vector3(0f, 15f, 0f)).magnitude;
            float speed = chip ? Range(4.6f, 12.4f) : Range(.2f, 2.8f);
            float bank = Range(-13f, 13f) + (Range(0f, 1f) > .5f ? 90f : -90f);
            Vector3 rotation = chip
                ? new Vector3(Range(-380f, 380f), Range(-290f, 290f), Range(-280f, 280f))
                : new Vector3(bank, Range(-25f, 25f), Range(-7f, 7f));
            if (center.y > 23f) rotation.x = Range(-23f, 23f);
            var landing = Quaternion.Euler(rotation);
            float floor = 0f;
            for (int i = start; i < original.Count; i++)
                floor = Mathf.Max(floor, -(landing * (original[i] - center)).y);
            // 두께와 회전까지 고려해 바닥과 잔해 위로 내려앉힌다.
            floor += chip ? .04f : .91f + Range(0f, .86f);
            float flight = (speed + Mathf.Sqrt(speed * speed + 2f * Gravity * (center.y - floor))) / Gravity;
            float spread = chip ? 15.6f : 4.1f;
            float dx = Mathf.Sign(center.x) * Range(-.7f, spread);
            float dz = Mathf.Abs(center.x) > 6f ? Range(-3.4f, 4.6f) : Range(1.7f, 7.8f);
            if (chip) dz += Range(-11f, 1.8f);
            parts.Add(new Part
            {
                start = start, end = original.Count, center = center, rotation = rotation,
                delay = Mathf.Max(0f, (distance - 2f) * .022f) + Range(0f, .045f),
                speed = speed, flight = flight, bounce = chip ? .38f : .15f,
                drift = new Vector3(dx, floor - center.y, dz)
            });
        }

        public void Sample(float seconds)
        {
            float t = Mathf.Clamp(seconds, -1f, 4f);
            if (lastSample == t || (t < 0f && lastSample < 0f)) return;
            lastSample = t;
            foreach (var part in parts)
            {
                float age = Mathf.Max(0f, t - part.delay);
                float u = Mathf.Clamp01(age / part.flight);
                float bounce = Mathf.Clamp01((age - part.flight) / .34f);
                Vector3 p = part.center + part.drift * (.94f * u + .06f * bounce);
                float height = u < 1f ? age * (part.speed - .5f * Gravity * age)
                    : part.drift.y + 4f * part.bounce * bounce * (1f - bounce);
                var rotation = Quaternion.Euler(part.rotation * u);
                p.y = part.center.y + height;
                for (int i = part.start; i < part.end; i++)
                    deformed[i] = p + rotation * (original[i] - part.center);
            }
            mesh.vertices = deformed;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
