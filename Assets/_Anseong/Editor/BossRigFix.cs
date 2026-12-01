using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 모델을 들여올 때 가슴의 묶임을 고친다(원본 파일은 건드리지 않는다. 이 파일을 지우고 모델을 다시 들여오면 원래대로다).
    /// <para>
    /// 문제(선우 2026-12-01): 팔을 들거나 벌리면 가슴이 옆으로 넓어진다. 재 보니(BossRigCheck) 가슴 덩어리의 꼭짓점이
    /// 가슴뼈가 아니라 양쪽 어깨뼈를 40%씩 따르고 있었다. 어깨뼈는 팔을 따라 움직이므로 가슴이 양옆으로 끌려간다.
    /// </para>
    /// 고침: 왼쪽과 오른쪽 어깨뼈를 둘 다 따르는 덩어리(= 몸 가운데에 걸친 가슴과 등)에서, 어깨뼈가 갖던 몫을 어깨뼈의 부모(가슴뼈)에게 넘긴다.
    /// 한쪽 어깨뼈만 따르는 덩어리(어깨 장갑, 팔)는 그대로 둔다.
    /// </summary>
    public class BossRigFix : AssetPostprocessor
    {
        const string Model = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";
        /// <summary>끄면 고치지 않는다(전후 비교용). 바꾼 뒤에는 모델을 다시 들여와야 한다.</summary>
        public static bool Enabled = !System.Environment.GetCommandLineArgs().Contains("-bossRigOriginal");
        const float BothSides = 0.08f;   // 덩어리 전체에서 양쪽 어깨뼈가 각각 이만큼 넘게 차지하면 가슴으로 본다
        const int MinVertices = 300;

        public override uint GetVersion() => 5;

        void OnPostprocessModel(GameObject root)
        {
            if (assetPath != Model || !Enabled) return;
            int moved = 0, islandsFixed = 0;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                var bones = skin.bones;
                var positions = mesh.vertices;
                var weights = mesh.boneWeights;
                // 이름이 같은 글자로 시작하는 마디가 여럿이다(크기 보정용 빈 마디 등). 실제로 꼭짓점이 따르는 것을 고른다.
                var followed = new float[bones.Length];
                foreach (var w in weights)
                {
                    followed[w.boneIndex0] += w.weight0; followed[w.boneIndex1] += w.weight1; followed[w.boneIndex2] += w.weight2; followed[w.boneIndex3] += w.weight3;
                }
                int Pick(string prefix)
                {
                    int best = -1;
                    for (int i = 0; i < bones.Length; i++)
                        if (bones[i] != null && bones[i].name.StartsWith(prefix) && followed[i] > 0f && (best < 0 || followed[i] > followed[best])) best = i;
                    return best;
                }
                int left = Pick("shoulder_l"), right = Pick("shoulder_r");
                if (left < 0 || right < 0) continue;
                // 어깨뼈의 부모 가운데 이 메시의 꼭짓점이 실제로 따르는 첫 뼈가 가슴뼈다.
                int chest = -1;
                for (var up = bones[left].parent; up != null && chest < 0; up = up.parent)
                {
                    int index = System.Array.IndexOf(bones, up);
                    if (index >= 0 && followed[index] > 0f) chest = index;
                }
                if (chest < 0)
                    for (var up = bones[left].parent; up != null && chest < 0; up = up.parent) chest = System.Array.IndexOf(bones, up);
                if (chest < 0) continue;
                Debug.Log($"[BossRigFix] mesh {skin.name}: left {bones[left].name}, right {bones[right].name}, chest {bones[chest].name}");
                int n = positions.Length;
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
                var islands = new Dictionary<int, List<int>>();
                for (int i = 0; i < n; i++)
                {
                    int r = Find(i);
                    if (!islands.TryGetValue(r, out var list)) islands[r] = list = new List<int>();
                    list.Add(i);
                }

                float Share(BoneWeight w, int bone) =>
                    (w.boneIndex0 == bone ? w.weight0 : 0f) + (w.boneIndex1 == bone ? w.weight1 : 0f) + (w.boneIndex2 == bone ? w.weight2 : 0f) + (w.boneIndex3 == bone ? w.weight3 : 0f);

                bool changed = false;
                foreach (var island in islands.Values)
                {
                    if (island.Count < MinVertices) continue;
                    float l = island.Sum(i => Share(weights[i], left)) / island.Count;
                    float r = island.Sum(i => Share(weights[i], right)) / island.Count;
                    if (l < BothSides || r < BothSides) continue;
                    islandsFixed++;
                    foreach (int i in island)
                    {
                        var w = weights[i];
                        var sum = new Dictionary<int, float>();
                        void Add(int bone, float weight)
                        {
                            if (weight <= 0f) return;
                            if (bone == left || bone == right) bone = chest;
                            sum[bone] = sum.TryGetValue(bone, out float had) ? had + weight : weight;
                        }
                        Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                        var top = sum.OrderByDescending(p => p.Value).Take(4).ToList();
                        float total = top.Sum(p => p.Value);
                        if (total <= 0f) continue;
                        var fixedWeight = new BoneWeight();
                        if (top.Count > 0) { fixedWeight.boneIndex0 = top[0].Key; fixedWeight.weight0 = top[0].Value / total; }
                        if (top.Count > 1) { fixedWeight.boneIndex1 = top[1].Key; fixedWeight.weight1 = top[1].Value / total; }
                        if (top.Count > 2) { fixedWeight.boneIndex2 = top[2].Key; fixedWeight.weight2 = top[2].Value / total; }
                        if (top.Count > 3) { fixedWeight.boneIndex3 = top[3].Key; fixedWeight.weight3 = top[3].Value / total; }
                        weights[i] = fixedWeight;
                        moved++;
                    }
                    changed = true;
                }
                if (changed) mesh.boneWeights = weights;
            }
            Debug.Log($"[BossRigFix] chest islands {islandsFixed}, vertices {moved} moved from shoulder bones to the chest bone");
        }
    }
}
