using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 동작 파일마다 발이 땅에 붙어 있는지를 잰다(읽기만 한다). 기준은 "발바닥 전체가 땅에 붙어 있고 몸으로 움직인다"(2026-12-05 선우).
    /// 발목 뼈가 아니라 발바닥을 본다: 보스 모델의 발바닥에서 뒤꿈치 쪽 점과 발끝 쪽 점을 하나씩 잡아, 둘 다 땅 높이에 있을 때만 "붙었다"고 친다.
    /// 뒤꿈치만 들린 것(발끝으로 섬), 발끝만 들린 것, 발이 통째로 뜬 것을 따로 센다.
    /// 게임은 동작의 앞뒤 이동을 버리고 제자리에서 틀기 때문에, 그렇게 튼 자세에서 잰다. 땅 높이는 서 있기(GS_idle_1)에서의 높이다.
    /// 값은 키 35m 기준의 m. 칸: 길이(초), 두 발이 다 붙어 있던 시간의 비율, 왼발·오른발 각각 붙어 있던 비율,
    /// 뒤꿈치만 들린 비율(왼, 오른), 통째로 뜬 비율(왼, 오른), 붙어 있는 동안 발이 움직인 범위(왼, 오른: 크면 미끄러진 것), 몸통이 원래 나가는 거리.
    /// 환경 변수 BOSS_MOTION_FILTER(쉼표로 여러 개)로 동작을 고른다.
    /// -executeMethod Anseong.EditorTools.BossMotionFeet.Run  →  Logs/boss-feet.tsv (환경 변수 BOSS_MOTION_OUT으로 바꿈)
    /// </summary>
    public static class BossMotionFeet
    {
        const int Samples = 60;
        /// <summary>발바닥의 점이 땅 높이에서 이만큼(m) 안에 있으면 닿아 있는 것으로 본다(사람으로 치면 2.5cm쯤).</summary>
        const float Touch = 0.5f;

        struct Sole { public Transform heelBone, toeBone; public Vector3 heel, toe; }

        /// <summary>그 발의 발바닥에서 뒤꿈치 쪽 점과 발끝 쪽 점을 잡는다(모델의 처음 자세에서, 발과 발가락 뼈에 붙은 꼭짓점 가운데 가장 낮은 것들).</summary>
        static Sole FindSole(GameObject model, Animator animator, bool left)
        {
            var foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var toes = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            var under = new HashSet<Transform>(foot.GetComponentsInChildren<Transform>(true));
            var points = new List<(Vector3 at, Transform bone)>();
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null) continue;
                var vertices = mesh.vertices; var weights = mesh.boneWeights; var poses = mesh.bindposes; var bones = skin.bones;
                for (int i = 0; i < vertices.Length && i < weights.Length; i++)
                {
                    int b = weights[i].boneIndex0;
                    if (b < 0 || b >= bones.Length || bones[b] == null || !under.Contains(bones[b])) continue;
                    points.Add(((bones[b].localToWorldMatrix * poses[b]).MultiplyPoint3x4(vertices[i]), bones[b]));
                }
            }
            if (points.Count == 0) throw new System.Exception("발에 붙은 꼭짓점이 없음");
            float lowest = points.Min(p => p.at.y), highest = points.Max(p => p.at.y);
            var sole = points.Where(p => p.at.y < lowest + (highest - lowest) * 0.15f).ToList();
            // 앞뒤는 모델이 보는 쪽(+Z)으로 잰다.
            var forward = model.transform.forward;
            float back = sole.Min(p => Vector3.Dot(p.at, forward)), front = sole.Max(p => Vector3.Dot(p.at, forward));
            Vector3 Average(IEnumerable<(Vector3 at, Transform bone)> list) { var l = list.ToList(); return l.Aggregate(Vector3.zero, (s, p) => s + p.at) / l.Count; }
            var heel = Average(sole.Where(p => Vector3.Dot(p.at, forward) < back + (front - back) * 0.2f));
            var toe = Average(sole.Where(p => Vector3.Dot(p.at, forward) > front - (front - back) * 0.2f));
            var toeBone = toes != null ? toes : foot;
            return new Sole { heelBone = foot, heel = foot.InverseTransformPoint(heel), toeBone = toeBone, toe = toeBone.InverseTransformPoint(toe) };
        }

        public static void Run()
        {
            try
            {
                const string Tab = "\t";
                var lines = new List<string> { string.Join(Tab, "clip", "seconds", "both_flat", "flat_l", "flat_r", "heelup_l", "heelup_r", "off_l", "off_r", "spread_l", "spread_r", "travel") };
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx"));
                var animator = model.GetComponent<Animator>();
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot), rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                float perMetre = 35f * 0.93f / Mathf.Max(0.01f, head.position.y - Mathf.Min(leftFoot.position.y, rightFoot.position.y));
                var soles = new[] { FindSole(model, animator, true), FindSole(model, animator, false) };
                Vector3 Heel(int f) => model.transform.InverseTransformPoint(soles[f].heelBone.TransformPoint(soles[f].heel)) * perMetre;
                Vector3 Toe(int f) => model.transform.InverseTransformPoint(soles[f].toeBone.TransformPoint(soles[f].toe)) * perMetre;
                lines.Add($"# 발 길이(뒤꿈치 점에서 발끝 점까지): 왼 {Vector3.Distance(Heel(0), Toe(0)):0.0}m, 오른 {Vector3.Distance(Heel(1), Toe(1)):0.0}m. 발가락 뼈: {(animator.GetBoneTransform(HumanBodyBones.LeftToes) != null ? "있음" : "없음")}");

                // 땅 높이: 서 있기에서의 뒤꿈치와 발끝 높이.
                var idle = AssetDatabase.LoadAllAssetsAtPath(BossMotionImport.Folder + "GS_idle_1.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                if (idle == null) throw new System.Exception("GS_idle_1이 없음");
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                idle.SampleAnimation(model, 0f);
                var heelGround = new[] { Heel(0).y, Heel(1).y }; var toeGround = new[] { Toe(0).y, Toe(1).y };

                string only = System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER");
                var words = string.IsNullOrEmpty(only) ? new string[0] : only.Split(',');
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                {
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                    {
                        if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview")) continue;
                        if (words.Length > 0 && !words.Any(w => clip.name.Contains(w))) continue;
                        var flat = new float[2]; var heelUp = new float[2]; var off = new float[2]; var spread = new float[2];
                        var min = new[] { Vector3.positiveInfinity, Vector3.positiveInfinity }; var max = new[] { Vector3.negativeInfinity, Vector3.negativeInfinity };
                        float both = 0f, each = 1f / (Samples + 1);
                        Vector3 start = Vector3.zero, end = Vector3.zero;
                        for (int i = 0; i <= Samples; i++)
                        {
                            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                            clip.SampleAnimation(model, clip.length * Mathf.Min(i / (float)Samples, 0.999f));
                            if (i == 0) start = model.transform.position * perMetre;
                            end = model.transform.position * perMetre;
                            bool all = true;
                            for (int f = 0; f < 2; f++)
                            {
                                Vector3 heel = Heel(f), toe = Toe(f);
                                bool heelDown = heel.y - heelGround[f] < Touch, toeDown = toe.y - toeGround[f] < Touch;
                                if (heelDown && toeDown)
                                {
                                    flat[f] += each;
                                    var middle = (heel + toe) * 0.5f;
                                    min[f] = Vector3.Min(min[f], middle); max[f] = Vector3.Max(max[f], middle);
                                }
                                else
                                {
                                    all = false;
                                    if (toeDown) heelUp[f] += each; else if (!heelDown) off[f] += each;
                                }
                            }
                            if (all) both += each;
                        }
                        for (int f = 0; f < 2; f++)
                            if (max[f].x >= min[f].x) { var d = max[f] - min[f]; d.y = 0f; spread[f] = d.magnitude; }
                        var travel = end - start; travel.y = 0f;
                        lines.Add(string.Join(Tab, clip.name, clip.length.ToString("0.00"), both.ToString("0.00"), flat[0].ToString("0.00"), flat[1].ToString("0.00"),
                            heelUp[0].ToString("0.00"), heelUp[1].ToString("0.00"), off[0].ToString("0.00"), off[1].ToString("0.00"),
                            spread[0].ToString("0.0"), spread[1].ToString("0.0"), travel.magnitude.ToString("0.0")));
                    }
                }
                Object.DestroyImmediate(model);
                Directory.CreateDirectory("Logs");
                // 두 세션이 같이 잴 때 서로의 결과를 덮지 않도록 BOSS_MOTION_OUT으로 결과 파일을 바꿀 수 있다.
                string outPath = System.Environment.GetEnvironmentVariable("BOSS_MOTION_OUT");
                File.WriteAllLines(string.IsNullOrEmpty(outPath) ? "Logs/boss-feet.tsv" : outPath, lines);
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
