using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>v066의 원본 네 조각에서 손등과 전완 외장만 다시 만든다. 기존 본, UV, 재질 슬롯을 그대로 쓴다.</summary>
    public static class GauntletDetailBuilder
    {
        const string Model = "Assets/RobotDelivery_v066/Prefabs/Robot_v066_Shield_35m.prefab";
        const string Original = "Assets/LocalTests/HandFixV066/Meshes/";
        const string Folder = "Assets/_Anseong/Art/Gauntlets";
        static readonly string[] Parts = { "RightHand", "LeftHand", "RightForeArm", "LeftForeArm" };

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
                foreach (var part in Parts)
                {
                    var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == Name(part));
                    var raw = Read(part, false);
                    var path = Folder + "/" + raw.name + ".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (skin.sharedMesh != raw && skin.sharedMesh != saved)
                        throw new InvalidOperationException("Unexpected model source on " + part);
                    var mesh = new Shell(raw, part.StartsWith("Left")).Build(part.EndsWith("Hand"));
                    if (saved == null)
                    {
                        AssetDatabase.CreateAsset(mesh, path);
                        saved = mesh;
                    }
                    else
                    {
                        EditorUtility.CopySerialized(mesh, saved);
                        EditorUtility.SetDirty(saved);
                        AssetDatabase.SaveAssetIfDirty(saved);
                        UnityEngine.Object.DestroyImmediate(mesh);
                    }
                    if (skin.sharedMesh != saved)
                    {
                        modified = true;
                        skin.sharedMesh = saved;
                    }
                    Debug.Log($"Gauntlet {part} +{(saved.triangles.Length - raw.triangles.Length) / 3} triangles");
                }
                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, Model, out bool ok);
                    if (!ok) throw new InvalidOperationException("Could not save v066 mesh links");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        sealed class Shell
        {
            // 도면은 정면으로 본 오른손 외측. 가로축은 팔꿈치에서 손끝, 세로축은 엄지에서 새끼손가락.
            // 왼쪽은 외측 축과 삼각형 순서를 함께 뒤집는다. 단위는 원본 로컬 좌표 한 칸당 26.35.
            const float Units = 26.35f;
            readonly bool left;
            readonly Mesh source;
            readonly List<Vector3> points, normals;
            readonly List<Vector4> tangents, uv = new List<Vector4>();
            readonly List<int> indices;
            readonly List<Color32> colors;
            readonly List<BoneWeight> weights;
            readonly BoneWeight joint;

            // MechArmor의 정점 알파는 바탕, 금속, 표시등을 구분한다.
            static readonly Color32 Seal = new Color32(32, 38, 44, 60);
            static readonly Color32 Recess = new Color32(12, 18, 21, 60);
            static readonly Color32 Steel = new Color32(102, 117, 129, 135);
            static readonly Color32 Edge = new Color32(173, 184, 193, 135);
            static readonly Color32 Glove = new Color32(142, 158, 171, 135);
            static readonly Color32 Enamel = new Color32(197, 204, 209, 60);
            static readonly Color32 Inlay = new Color32(58, 73, 81, 135);
            static readonly Color32 Strip = new Color32(53, 148, 148, 215);

            public Shell(Mesh mesh, bool mirror)
            {
                source = mesh;
                left = mirror;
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

            public Mesh Build(bool hand)
            {
                if (hand) Knuckles();
                else Forearm();
                var mesh = new Mesh { name = source.name, indexFormat = source.indexFormat };
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetTangents(tangents);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.bindposes = source.bindposes;
                mesh.boneWeights = weights.ToArray();
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                return mesh;
            }

            Vector3 Vertex(Vector2 p, float depth) =>
                new Vector3(left ? -depth : depth, 55 - (p.x - 407.5f) / Units, -1 - (p.y - 229.2f) / Units);

            void Face(Vector3 a, Vector3 b, Vector3 c, Color32 color, Vector3? d = null)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized * (left ? -1 : 1);
                if (normal.sqrMagnitude < .9f) throw new InvalidOperationException("Degenerate trim face");
                var dir = (b - a).normalized;
                var tangent = new Vector4(dir.x, dir.y, dir.z, left ? -1 : 1);
                void Add(Vector3 v)
                {
                    points.Add(v); normals.Add(normal); tangents.Add(tangent); uv.Add(Vector4.zero);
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
                Plate(plane, p, -3.3f, 26, 1.75f, Seal, Inlay, Seal);
                Plate(plane, Inset(p,2.5f), 0, 4, 2.6f, paint, Edge, Inlay);
            }
            void Forearm()
            {
                // 전완의 두 면 기울기가 다르다. 방패 쪽은 검은 결합판 안쪽에 낮게 맞춘다.
                float Front(Vector2 p) => left ? 26.95f + .0095f*(p.x-365) + .0052f*(p.y-225)
                                                : 29.43f - .0029f*(p.x-330) - .0025f*(p.y-225);
                var face = Shape(311,235, 343,200, 444,175, 456,182, 469,232, 455,246, 332,286, 316,279);
                ShellPlate(Front, face, left ? Steel : Enamel);
                Bolt(Front, 329,241,5);
                Bolt(Front, 450,231,5);
                var slot = Shape(347,218, 428,196, 434,200, 435,207, 354,230, 347,226);
                Plate(Front, slot, .88f, 1.5f, .85f, Seal, Steel, Recess);
                Plate(Front, Shape(357,219, 406,205.5f, 407,210, 358,223.5f), 1.51f, 1, .6f, Strip, Inlay, Seal);
                Plate(Front, Shape(412,204, 420,201.8f, 421,206.3f, 413,208.5f), 1.51f, 1, .55f, Edge, Steel, Seal);

                float Rear(Vector2 p) => left ? 25.94f + .0103f*(p.x-231) + .0058f*(p.y-264)
                                               : 28.78f + .0133f*(p.x-231) + .0014f*(p.y-264);
                var seat = Shape(176,249, 249,224, 260,230, 277,301, 266,312, 202,333, 191,324);
                ShellPlate(Rear, seat, left ? Inlay : Glove);
                Plate(Rear, Shape(191,257, 246,238, 261,296, 207,314), .69f, 1.4f, 1, Recess, Steel, Seal);
                for (int i=0; i<3; i++)
                {
                    float x=196+4*i, y=261+16*i;
                    Plate(Rear, Shape(x,y, x+48,y-16, x+50,y-9, x+2,y+7), 3, 3.1f, 1.55f, Steel, Edge, Inlay);
                }
                Bolt(Rear, 204,319,3.8f);
                Bolt(Rear, 243,235,3.8f);
            }

            void Knuckles()
            {
                // 손등은 손가락 관절선 안에서 끝낸다. 손목이 꺾이는 검은 틈은 열어 둔다.
                float Cap(Vector2 p) => 29.27f + .001f*(p.x-666) + .001f*(p.y-160);
                ShellPlate(Cap, Shape(620,142, 630,128, 699,114, 710,125, 717,175, 704,187, 631,202, 622,195), Glove);
                Bolt(Cap, 635,147,5.1f);
                Bolt(Cap, 700,170,5.1f);
                Plate(Cap, Shape(647,154, 686,146, 689,158, 650,166), .95f, 1.3f, 1, Recess, Steel, Seal);
                Plate(Cap, Shape(653,157, 681,151, 682,155, 654,161), 1.67f, 1.2f, .43f, Strip, Inlay, Seal);
                float Crest(Vector2 p) => 27.71f + .0081f*(p.x-628) + .0272f*(p.y-96);
                ShellPlate(Crest, Shape(579,93, 674,62, 690,68, 701,99, 689,106, 593,127, 581,120), Glove);
                Bolt(Crest, 593,108,5.1f);
                float Heel(Vector2 p) => 28.82f - .0024f*(p.x-632) - .018f*(p.y-214);
                ShellPlate(Heel, Shape(607,220, 701,198, 714,205, 710,234, 697,243, 622,247, 609,240), Steel);
                Bolt(Heel, 622,231,4.7f);
            }
        }
    }
}
