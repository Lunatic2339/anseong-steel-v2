using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 모델의 리깅이 얼마나 "부드러운지"를 잰다(읽기만 한다. 모델은 고치지 않는다).
    /// 장갑판 하나하나는 서로 이어지지 않은 면 덩어리다. 덩어리마다 꼭짓점들이 어느 뼈를 얼마나 따르는지를 보면,
    /// 판이 통째로 한 뼈를 따르는지(단단함) 여러 뼈에 걸쳐 휘는지(부드러움)를 알 수 있다.
    /// -executeMethod Anseong.EditorTools.BossRigCheck.Run  →  Logs/boss-rig-check.json
    /// </summary>
    public static class BossRigCheck
    {
        const string Model = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";

        public static void Run()
        {
            try
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
                var lines = new List<string>();
                int allVerts = 0, softVerts = 0, allIslands = 0, mixedIslands = 0, mixedVerts = 0;
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = skin.sharedMesh;
                    var positions = mesh.vertices;
                    var weights = mesh.boneWeights;
                    var bones = skin.bones;
                    int n = positions.Length;

                    // 같은 자리의 꼭짓점은 하나로 본다(이음새에서 갈라진 것).
                    var parent = new int[n];
                    for (int i = 0; i < n; i++) parent[i] = i;
                    int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                    void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
                    var seen = new Dictionary<Vector3Int, int>();
                    for (int i = 0; i < n; i++)
                    {
                        var key = Vector3Int.RoundToInt(positions[i] * 20000f);
                        if (seen.TryGetValue(key, out int other)) Union(i, other); else seen[key] = i;
                    }
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        var tris = mesh.GetTriangles(sub);
                        for (int t = 0; t < tris.Length; t += 3) { Union(tris[t], tris[t + 1]); Union(tris[t], tris[t + 2]); }
                    }

                    // 꼭짓점: 가장 많이 따르는 뼈와 그 비율.
                    var dominant = new int[n];
                    var share = new float[n];
                    int soft = 0;
                    for (int i = 0; i < n; i++)
                    {
                        var w = weights[i];
                        dominant[i] = w.boneIndex0; share[i] = w.weight0;
                        if (w.weight1 > share[i]) { dominant[i] = w.boneIndex1; share[i] = w.weight1; }
                        if (w.weight2 > share[i]) { dominant[i] = w.boneIndex2; share[i] = w.weight2; }
                        if (w.weight3 > share[i]) { dominant[i] = w.boneIndex3; share[i] = w.weight3; }
                        if (share[i] < 0.95f) soft++;
                    }

                    // 덩어리: 한 뼈만 따르는가, 여러 뼈에 걸쳐 있는가.
                    var islands = new Dictionary<int, List<int>>();
                    for (int i = 0; i < n; i++)
                    {
                        int r = Find(i);
                        if (!islands.TryGetValue(r, out var list)) islands[r] = list = new List<int>();
                        list.Add(i);
                    }
                    int mixed = 0, mixedV = 0;
                    var worst = new List<(int size, string text)>();
                    foreach (var island in islands.Values)
                    {
                        var byBone = island.GroupBy(i => dominant[i]).OrderByDescending(g => g.Count()).ToList();
                        float top = byBone[0].Count() / (float)island.Count;
                        bool isMixed = top < 0.98f || island.Any(i => share[i] < 0.95f);
                        if (!isMixed) continue;
                        mixed++; mixedV += island.Count;
                        worst.Add((island.Count, $"{island.Count}v " + string.Join(", ", byBone.Take(4).Select(g => $"{(bones[g.Key] != null ? bones[g.Key].name : "?")} {g.Count() * 100 / island.Count}%"))));
                    }
                    lines.Add($"{{\"mesh\":\"{skin.name}\",\"verts\":{n},\"softVerts\":{soft},\"islands\":{islands.Count},\"mixedIslands\":{mixed},\"mixedVerts\":{mixedV},\"bones\":{bones.Length},\"biggestMixed\":[{string.Join(",", worst.OrderByDescending(x => x.size).Take(8).Select(x => "\"" + x.text + "\""))}]}}");
                    allVerts += n; softVerts += soft; allIslands += islands.Count; mixedIslands += mixed; mixedVerts += mixedV;
                }
                Directory.CreateDirectory("Logs");
                File.WriteAllText("Logs/boss-rig-check.json",
                    $"{{\"verts\":{allVerts},\"softVerts\":{softVerts},\"islands\":{allIslands},\"mixedIslands\":{mixedIslands},\"mixedVerts\":{mixedVerts},\"meshes\":[\n{string.Join(",\n", lines)}\n]}}");
                Debug.Log($"[BossRigCheck] verts {allVerts}, soft {softVerts}, islands {allIslands}, mixed {mixedIslands} ({mixedVerts}v)");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
