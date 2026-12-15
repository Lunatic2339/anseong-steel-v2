using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Anseong.Skirmish;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>v066의 원본에서 손과 전완 외장을 다시 만든다. 기존 본, UV, 재질 슬롯을 그대로 쓴다.</summary>
    public static partial class GauntletDetailBuilder
    {
        const string Model = "Assets/RobotDelivery_v066/Prefabs/Robot_v066_Shield_35m.prefab";
        const string Original = "Assets/LocalTests/HandFixV066/Meshes/";
        const string Folder = "Assets/_Anseong/Art/Gauntlets";
        static readonly string[] Parts = { "RightHand", "LeftHand", "RightForeArm", "LeftForeArm", "RightArm", "LeftArm" };

        static string Name(string part) => "v066_mixamorig_" + part;
        internal static Mesh Read(string part, bool detailed)
        {
            var path = (detailed ? Folder + "/" : Original) + Name(part) + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) throw new InvalidOperationException("Missing mesh " + path);
            return mesh;
        }

        public static void Rebuild()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Anseong/Art", "Gauntlets");
            var root = PrefabUtility.LoadPrefabContents(Model);
            try
            {
                bool modified = false;
                var wear = new Patina();
                foreach (var part in Parts)
                {
                    var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == Name(part));
                    var raw = Read(part, false);
                    var path = Folder + "/" + raw.name + ".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (skin.sharedMesh != raw && skin.sharedMesh != saved)
                        throw new InvalidOperationException("Unexpected model source on " + part);
                    var shell = new Shell(raw, part.StartsWith("Left"), wear);
                    var mesh = shell.Build(skin, saved);
                    if (saved == null)
                    {
                        AssetDatabase.CreateAsset(mesh, path);
                        saved = mesh;
                    }
                    else
                    {
                        EditorUtility.SetDirty(saved);
                        AssetDatabase.SaveAssetIfDirty(saved);
                    }
                    if (saved.triangles.Any(i => i >= saved.vertexCount))
                        throw new InvalidOperationException("Index outside mesh " + part);
                    if (skin.sharedMesh != saved)
                    {
                        modified = true;
                        skin.sharedMesh = saved;
                    }
                    if (!skin.TryGetComponent<HitMeshSource>(out var contact))
                        contact = skin.gameObject.AddComponent<HitMeshSource>();
                    if (contact.ForBody(saved) != raw)
                    {
                        contact.Bind(saved, raw);
                        modified = true;
                    }
                    Debug.Log($"Gauntlet {part} +{(saved.triangles.Length - raw.triangles.Length) / 3} triangles");
                }
                wear.Save();
                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, Model, out bool ok);
                    if (!ok) throw new InvalidOperationException("Could not save v066 mesh links");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // v066 양쪽 팔의 원래 판을 따라 두 경계까지의 거리를 기록한다.
        // 장갑을 추가할 때 만든 정점은 마모 지도와 정점색을 그대로 사용한다.
        internal static void FinishSleeve(Mesh mesh, Mesh source)
        {
            bool hand = source.name.EndsWith("Hand", StringComparison.Ordinal);
            bool upper = !hand && !source.name.EndsWith("ForeArm", StringComparison.Ordinal);
            var points = source.vertices;
            var colors = mesh.colors32;
            var uv = new Vector2[mesh.vertexCount];
            if (source.uv2.Length != 0 || colors.Length != mesh.vertexCount)
                throw new InvalidOperationException("Unexpected v066 sleeve attributes");

            // 손등, 손목, 전완 덮개는 한 메시 안에서 서로 분리되어 있다.
            // 같은 위치의 UV 이음새를 함께 묶되 다른 부품을 가로질러 색이 번지지 않게 한다.
            var groups = new Dictionary<Vector3,int>();
            int[] parent = new int[points.Length];
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i];
                return i;
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (!groups.TryGetValue(points[i], out int id)) groups[points[i]] = id = i;
                parent[i] = id;
            }
            var triangles = source.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = Find(triangles[i]);
                parent[Find(triangles[i+1])] = root;
                parent[Find(triangles[i+2])] = root;
            }
            float min = points.Min(p => Mathf.Abs(p.x)), max = points.Max(p => Mathf.Abs(p.x));
            int outer = Find(Array.FindIndex(points,p => Mathf.Abs(p.x) == max));
            int inner = Find(Array.FindIndex(points,p => Mathf.Abs(p.x) == min));
            bool cover = source.name.EndsWith("RightForeArm", StringComparison.Ordinal);
            if (outer == inner && (hand || cover))
                throw new InvalidOperationException("Expected separate v066 armor pieces: " + source.name);
            // 어깨 덮개 아래에 있는 상완과 팔꿈치 축은 같은 본을 사용한다.
            int bicep = -1;
            if (upper)
            {
                int anchor = Array.FindIndex(points, p => p.y < 73 && p.z < -9);
                if (anchor < 0) throw new InvalidOperationException("No upper arm on " + source.name);
                bicep = Find(anchor);
            }
            for (int i = 0; i < points.Length; i++)
            {
                int piece = Find(i);
                var p = points[i];
                float x = Mathf.Abs(p.x), y = p.y, z = p.z;
                float length = y - .19f*(x - 25) - .25f*(z + 1);
                void Coat(float seam, float edge, byte first, byte second, float strength)
                {
                    uv[i] = new Vector2(seam, edge);
                    colors[i] = new Color32(first, second, (byte)Mathf.RoundToInt(255*strength), 13);
                }
                if (upper)
                {
                    if (piece != bicep) continue;
                    float height = y + .27f*(x - 20);
                    float amount = Mathf.InverseLerp(77.3f, 73.8f, y)*Mathf.InverseLerp(15, 17.5f, x);
                    // 팔꿈치 위 점등부와 그 주변의 원래 음영을 남긴다.
                    if (x > 19) amount *= Mathf.InverseLerp(.85f, 2.2f, Mathf.Abs(z + 4.5f));
                    Coat(height - 71.18f, height - 67.95f, 116, 163, .89f*amount);
                }
                else if (hand && piece == outer)
                {
                    // 손등과 손가락 사이의 검은 고무 부분은 열어 둔다.
                    float h = x - 25.05f + .12f*(y - 45) + .13f*(z - 1);
                    Coat(h, y - 42.86f - .13f*(z - 1), 63, 151, .94f);
                }
                else if (hand && piece == inner)
                {
                    // 회전부의 가공된 띠는 손목 축에 수직이다.
                    Coat(length - 50.28f, 52.10f - length, 52, 162, .94f);
                }
                else if (!hand && piece == inner)
                {
                    // 손목에서 팔꿈치로 이어지는 기존 두 면의 접합선.
                    float seam = y - .29f*(x - 23) - .22f*(z - 1) - 58.24f;
                    float reach = Mathf.InverseLerp(18, 21, x + .26f*(y - 55))*Mathf.InverseLerp(65, 62, y);
                    reach *= Mathf.InverseLerp(66.5f, 63.8f, length);
                    uv[i] = new Vector2(seam, length - 52.68f);
                    // 뒷면의 기존 청록색 표시등을 기준으로 한 가로 및 깊이 좌표.
                    byte Pack(float pos) => (byte)Mathf.RoundToInt(Mathf.Clamp01(.5f + pos/20)*255);
                    colors[i] = new Color32(Pack(x+.33f*(y - 54.36f) - 21.54f),
                        Pack(z+.29f*(y - 55)), (byte)Mathf.RoundToInt(248*reach), 18);
                }
                else if (cover && piece == outer)
                {
                    float seam = z + .29f*(y - 55) - .27f;
                    Coat(seam, length - 50.17f, 155, 111, .94f);
                }
            }
            mesh.uv2 = uv;
            mesh.colors32 = colors;
        }

        // 두 팔이 공유하는 단일 채널 마모 지도. 판 경계와 고정구는 실제 형상과 같은 좌표에서 그린다.
        sealed class Patina
        {
            const int W = 1024, H = 512;
            const float Density = 1.68f;
            readonly float[] tone = new float[W*H];
            public static Vector4 Texcoord(Vector3 v, bool ridge) => ridge ?
                new Vector4((225 + (61.05f-v.y)*Shell.Units-133)*Density/W, (82 + (v.x-25.78f)*Shell.Units-39)*Density/H, 0, 0) :
                new Vector4((407.5f + (55-v.y)*Shell.Units - 133) * Density/W, (229.2f - (v.z+1)*Shell.Units - 39) * Density/H, 0, 0);

            static float Noise(float x, float y) => Mathf.PerlinNoise(x+37.12f, y+54.21f);
            public Patina()
            {
                for (int y=0; y<H; y++)
                for (int x=0; x<W; x++)
                {
                    float cloud = Noise(x*.018f,y*.021f) - .5f;
                    float brushed = Noise(x*.051f,(y+x*.265f)*.73f) - .5f;
                    float grain = Noise(x*.65f,y*.63f) - .5f;
                    tone[y*W+x] = .49f + cloud*.34f + brushed*.14f + grain*.19f;
                }
                var random = new System.Random(35);
                for (int i=0; i<630; i++)
                {
                    float x = random.Next(W), y = random.Next(H);
                    int length = random.Next(3,35);
                    float slope = -.3f + ((float)random.NextDouble()-.5f)*1.3f;
                    for (int j=0; j<length && x<W; j++,x++,y+=slope)
                    {
                        if (y<1 || y>=H-1) break;
                        int k = (int)y*W+(int)x;
                        float scratch = Mathf.Sin(j*Mathf.PI/length)*.12f;
                        tone[k] += scratch; tone[k+W] -= scratch*.7f;
                    }
                }
            }

            // 큰 판의 모서리를 마모시키고 작은 부품과 판이 맞닿은 곳은 어둡게 한다.
            public void Stamp(Vector2[] p, bool plate)
            {
                int x0=Mathf.Max(0,Mathf.FloorToInt((p.Min(q=>q.x)-139)*Density));
                int x1=Mathf.Min(W-1,Mathf.CeilToInt((p.Max(q=>q.x)-127)*Density));
                int y0=Mathf.Max(0,Mathf.FloorToInt((p.Min(q=>q.y)-45)*Density));
                int y1=Mathf.Min(H-1,Mathf.CeilToInt((p.Max(q=>q.y)-33)*Density));
                for (int y=y0; y<=y1; y++)
                for (int x=x0; x<=x1; x++)
                {
                    var v = new Vector2(133+(x+.5f)/Density,39+(y+.5f)/Density);
                    float dist = float.PositiveInfinity;
                    for (int i=0; i<p.Length; i++)
                    {
                        var edge = p[(i+1)%p.Length]-p[i];
                        dist = Mathf.Min(dist, Vector2.Dot(v-p[i], Vector2.Perpendicular(edge.normalized)));
                    }
                    int k = y*W+x;
                    if (plate && dist>0)
                    {
                        float n = Noise(x*.19f,y*.21f)*.65f + Noise(x*.72f,y*.74f)*.35f;
                        float scuff = Mathf.Clamp01(1-Mathf.Abs(dist-3.7f)/3.3f);
                        tone[k] += scuff * (.08f + Mathf.Clamp01((n-.52f)*7)*.46f);
                        tone[k] -= Mathf.Clamp01(1 - Mathf.Abs(dist-6)/7)*.092f;
                    }
                    else if (!plate && dist<.7f) tone[k] -= Mathf.Clamp01(1-Mathf.Abs(dist)/4.2f)*.22f;
                }
            }

            public void Save()
            {
                const string path = Folder + "/GauntletWear.asset";
                var tex = new Texture2D(W,H,TextureFormat.R8,true,true)
                {
                    name = "GauntletWear", anisoLevel = 4, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                var pixels = new byte[W*H];
                for (int i=0;i<pixels.Length;i++) pixels[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(tone[i])*255);
                tex.SetPixelData(pixels,0);
                tex.Apply();
                EditorUtility.CompressTexture(tex, TextureFormat.BC4, TextureCompressionQuality.Best);
                var saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (!saved)
                {
                    AssetDatabase.CreateAsset(tex,path);
                    saved = tex;
                }
                else
                {
                    saved.LoadRawTextureData(tex.GetRawTextureData());
                    saved.Apply(false);
                    EditorUtility.SetDirty(saved);
                    AssetDatabase.SaveAssetIfDirty(saved);
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Anseong/Art/BuiltIn/Robot_v059_BuiltIn.mat");
                if (!mat || !mat.HasProperty("_DetailAlbedoMap")) throw new InvalidOperationException("Expected MechArmor");
                mat.SetTexture("_DetailAlbedoMap",saved);
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssetIfDirty(mat);
                if (mat.GetTexture("_DetailAlbedoMap") != saved) throw new InvalidOperationException("Wear binding failed");
            }
        }

        sealed partial class Shell
        {
            // 도면은 정면으로 본 오른손 외측. 가로축은 팔꿈치에서 손끝, 세로축은 엄지에서 새끼손가락.
            // 왼쪽은 외측 축과 삼각형 순서를 함께 뒤집는다. 단위는 원본 로컬 좌표 한 칸당 26.35.
            public const float Units = 26.35f;
            readonly Patina wear;
            readonly bool left;
            readonly Mesh source;
            bool ridge;
            readonly List<Vector3> points, normals;
            readonly List<Vector4> tangents, uv = new List<Vector4>();
            readonly List<int> indices;
            readonly List<Color32> colors;
            readonly List<BoneWeight> weights;
            BoneWeight joint;

            // MechArmor의 정점 알파는 바탕, 금속, 표시등을 구분한다.
            static readonly Color32 Seal = new Color32(44, 49, 54, 60);
            static readonly Color32 Recess = new Color32(12, 18, 21, 60);
            static readonly Color32 Steel = new Color32(97, 105, 111, 135);
            static readonly Color32 Edge = new Color32(158, 166, 172, 135);
            static readonly Color32 Glove = new Color32(119, 132, 143, 135);
            static readonly Color32 Enamel = new Color32(157, 163, 169, 60);
            static readonly Color32 Inlay = new Color32(53, 63, 68, 135);
            static readonly Color32 Strip = new Color32(53, 148, 148, 215);

            public Shell(Mesh mesh, bool mirror, Patina map)
            {
                source = mesh;
                left = mirror;
                wear = mirror ? null : map;
                points = mesh.vertices.ToList();
                normals = mesh.normals.ToList();
                tangents = mesh.tangents.ToList();
                weights = mesh.boneWeights.ToList();
                joint = weights[0];
                mesh.GetUVs(0, uv);
                indices = mesh.triangles.ToList();
                colors = Enumerable.Repeat(new Color32(255,255,255,255), points.Count).ToList();
                if (mesh.subMeshCount != 1 || mesh.blendShapeCount != 0 || mesh.colors32.Length != 0 ||
                    uv.Count != points.Count || normals.Count != points.Count || tangents.Count != points.Count ||
                    weights.Any(w => w.boneIndex0 != joint.boneIndex0 || w.weight0 != 1))
                    throw new InvalidOperationException("Expected one rigid v066 part " + mesh.name);
            }

            public Mesh Build(SkinnedMeshRenderer skin, Mesh existing)
            {
                if (skin.name.EndsWith("Hand"))
                {
                    Knuckles();
                    FingerPlates(skin);
                }
                else if (skin.name.EndsWith("ForeArm"))
                {
                    Forearm();
                    ElbowBearing();
                }
                else UpperArm();
                // 메시 자체를 갱신해야 인덱스와 스키닝된 정점 버퍼가 함께 저장된다.
                var mesh = existing ? existing : new Mesh();
                mesh.Clear(false);
                mesh.name = source.name;
                mesh.indexFormat = source.indexFormat;
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetTangents(tangents);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.bindposes = source.bindposes;
                mesh.boneWeights = weights.ToArray();
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                FinishSleeve(mesh, source);
                return mesh;
            }

            Vector3 Vertex(Vector2 p, float depth)
            {
                if (upper) return UpperPoint(p,depth);
                if (ridge) return new Vector3(25.78f + (p.y-82)/Units, 61.05f - (p.x-225)/Units, depth);
                return new Vector3(left ? -depth : depth, 55 - (p.x - 407.5f) / Units, -1 - (p.y - 229.2f) / Units);
            }

            void Face(Vector3 a, Vector3 b, Vector3 c, Color32 color, Vector3? d = null)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized * (left ? -1 : 1);
                if (normal.sqrMagnitude < .9f) throw new InvalidOperationException("Degenerate trim face");
                var dir = (b - a).normalized;
                var tangent = new Vector4(dir.x, dir.y, dir.z, left ? -1 : 1);
                void Add(Vector3 v)
                {
                    points.Add(v); normals.Add(normal); tangents.Add(tangent); uv.Add(upper ? UpperUV(v) : fitting ? JointUV(v) : Patina.Texcoord(v, ridge));
                    colors.Add(color); weights.Add(joint);
                }
                int i = points.Count;
                Add(a); Add(b); Add(c);
                indices.Add(i); indices.Add(i + (left ? 2 : 1)); indices.Add(i + (left ? 1 : 2));
                if (d.HasValue)
                {
                    Add(d.Value);
                    indices.Add(i); indices.Add(i + (left ? 3 : 2)); indices.Add(i + (left ? 2 : 3));
                }
            }

            static Vector2[] Shape(params float[] pairs)
            {
                var p = new Vector2[pairs.Length / 2];
                for (int i = 0; i < p.Length; i++) p[i] = new Vector2(pairs[2*i], pairs[2*i+1]);
                return p;
            }

            static Vector2[] Inset(Vector2[] p, float size)
            {
                var result = new Vector2[p.Length];
                for (int i = 0; i < p.Length; i++)
                {
                    var a = Vector2.Perpendicular(p[i] - p[(i+p.Length-1)%p.Length]).normalized;
                    var b = Vector2.Perpendicular(p[(i+1)%p.Length] - p[i]).normalized;
                    result[i] = p[i] + (a + b) * (size / (1 + Vector2.Dot(a, b)));
                }
                return result;
            }

            // 정면과 옆면 사이에 실제 빛을 받는 짧은 경사면을 남긴다.
            void Plate(Func<Vector2, float> surface, Vector2[] p, float top, float depth, float bevel,
                Color32 paint, Color32 rim, Color32 side)
            {
                if (!upper && (depth > 20 || (top < 1 && depth > 1))) wear?.Stamp(p, depth > 20);
                var inset = Inset(p, bevel);
                Vector3 At(Vector2 v, float z) => Vertex(v, surface(v) + z / Units);
                for (int i = 0; i < p.Length; i++)
                {
                    int j = (i + 1) % p.Length;
                    float shoulder = top - bevel * .72f;
                    Face(At(p[i],top-depth), At(p[j],top-depth), At(p[j],shoulder), side, At(p[i],shoulder));
                    Face(At(p[i],shoulder), At(p[j],shoulder), At(inset[j],top), rim, At(inset[i],top));
                    if (i > 0 && j != 0) Face(At(inset[0],top), At(inset[i],top), At(inset[j],top), paint);
                }
            }

            static Vector2[] Disc(float u, float v, float radius, int n)
            {
                var p = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.PI * 2 * i / n;
                    p[i] = new Vector2(u + radius * Mathf.Cos(a), v + radius * Mathf.Sin(a));
                }
                return p;
            }

            void Bolt(Func<Vector2, float> plane, float u, float v, float r)
            {
                Plate(plane, Disc(u,v,r,10), .52f, 1.4f, .52f, Recess, Steel, Seal);
                Plate(plane, Disc(u,v,r*.68f,6), 1.27f, 1.4f, .52f, Steel, Edge, Inlay);
                Plate(plane, Disc(u,v,r*.31f,6), 1.51f, .5f, .18f, Seal, Inlay, Steel);
            }

            void ShellPlate(Func<Vector2, float> plane, Vector2[] p, Color32 paint)
            {
                Plate(plane, p, -3.5f, 26, .85f, Seal, Inlay, Seal);
                Plate(plane, Inset(p,1.45f), 0, 4.5f, 4.5f, paint, Edge, Inlay);
            }
            void Forearm()
            {
                // 전완의 두 면 기울기가 다르다. 방패 쪽은 검은 결합판 안쪽에 낮게 맞춘다.
                float Front(Vector2 p) => left ? 26.88f + .0095f*(p.x-365) + .0052f*(p.y-225)
                                                : 29.39f - .00145f*(p.x-330) + .0015f*(p.y-225);
                var face = Shape(305,232, 338,196, 448,167, 461,177, 474,235, 459,247, 333,291, 315,282);
                ShellPlate(Front, face, left ? Steel : Enamel);
                Bolt(Front, 325,240,5);
                Bolt(Front, 454,232,5);
                var slot = Shape(342,216, 426,193, 434,197, 436,208, 352,232, 342,227);
                Plate(Front, slot, .88f, 1.5f, .85f, Seal, Steel, Recess);
                Plate(Front, Shape(355,219, 402,205.5f, 403,210, 356,223.5f), 1.51f, 1, .6f, Strip, Inlay, Seal);
                Plate(Front, Shape(409,203, 418,200.5f, 419,205, 410,207.5f), 1.51f, 1, .55f, Edge, Steel, Seal);

                float Rear(Vector2 p) => left ? 25.86f + .0103f*(p.x-231) + .0058f*(p.y-264)
                                               : 28.73f + .0130f*(p.x-231) + .0014f*(p.y-264);
                var seat = Shape(158,257, 174,240, 241,218, 262,230, 276,303, 263,316, 201,337, 181,324);
                ShellPlate(Rear, seat, left ? Inlay : Enamel);
                Plate(Rear, Shape(180,259, 236,240, 247,244, 260,292, 210,311, 193,306), .69f, 1.4f, 1, Recess, Steel, Seal);
                for (int i=0; i<3; i++)
                {
                    float x=187+4*i, y=263+15*i;
                    Plate(Rear, Shape(x,y, x+53,y-17, x+55,y-10, x+2,y+7), 3, 3.1f, 1.55f, Steel, Edge, Inlay);
                }
                Bolt(Rear, 201,320,4.5f);
                Bolt(Rear, 242,233,4.5f);
                if (left) return;

                // 주먹을 뻗으면 조종사에게 보이는 엄지 쪽 능선. 왼쪽은 방패 결합부라 비워 둔다.
                ridge = true;
                float Rail(Vector2 p) => 2.58f + (.33f*(p.x-225) - .18f*(p.y-82))/Units;
                ShellPlate(Rail, Shape(173,69, 181,61, 255,61, 273,74, 270,95, 263,102, 196,102, 173,82), Steel);
                Plate(Rail, Shape(192,73, 247,73, 251,78, 251,88, 202,88, 192,82), .96f, 1.45f, 1.5f, Seal, Inlay, Recess);
                Plate(Rail, Shape(202,78, 235,78, 239,83, 206,83), 1.53f, 1.1f, .68f, Strip, Inlay, Seal);
                Bolt(Rail, 260,85,4.5f);
                Bolt(Rail, 184,73,3.7f);
                ridge = false;
            }

            void Knuckles()
            {
                // 손등은 손가락 관절선 안에서 끝낸다. 손목이 꺾이는 검은 틈은 열어 둔다.
                float Cap(Vector2 p) => 29.18f + .001f*(p.x-666) + .001f*(p.y-160);
                ShellPlate(Cap, Shape(615,144, 627,126, 696,111, 714,122, 722,174, 704,189, 632,205, 616,198), Glove);
                Bolt(Cap, 631,145,5.5f);
                Bolt(Cap, 702,170,5.5f);
                // 손등의 짧은 평행 홈은 발광 없이 경사면의 반사로만 보인다.
                for (int i = 0; i < 3; ++i)
                {
                    float x = 652 + i*10, y = 148 - i*2;
                    Plate(Cap, Shape(x,y, x+4,y-1, x+1,y+20, x-3,y+21), .76f, 1.2f, .88f, Inlay, Steel, Seal);
                }
                float Crest(Vector2 p) => 27.65f + .0081f*(p.x-628) + .0272f*(p.y-96);
                ShellPlate(Crest, Shape(571,91, 672,57, 693,65, 701,97, 690,103, 588,129, 575,121), Glove);
                Bolt(Crest, 591,108,5.2f);
                float Heel(Vector2 p) => 28.88f - .0030f*(p.x-632) - .020f*(p.y-214);
                ShellPlate(Heel, Shape(596,220, 705,196, 717,202, 714,235, 701,248, 622,248, 598,238), Steel);
                Bolt(Heel, 618,231,4.9f);
            }
        }
    }
}
