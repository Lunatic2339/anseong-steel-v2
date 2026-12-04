using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 동작 파일마다 발이 땅에 붙어 있는지를 잰다(읽기만 한다). 기준은 "발은 땅에 붙이고 몸으로 움직인다"(2026-12-05 선우).
    /// 게임은 동작의 앞뒤 이동을 버리고 제자리에서 틀기 때문에, 걸음이 든 동작은 디딘 발이 땅 위를 미끄러진다. 그 거리를 잰다.
    /// 값은 키 35m 기준의 m. 칸: 길이(초), 발이 뜬 시간의 비율(왼, 오른), 가장 높이 뜬 높이(왼, 오른),
    /// 디딘 채 움직인 범위(왼, 오른: 디디고 있던 자리들이 퍼진 너비. 발을 한 번도 안 뗐는데 이 값이 크면 미끄러진 것이다), 발을 뗀 횟수, 몸통이 원래 나가는 거리.
    /// 땅 높이는 서 있기(GS_idle_1)의 발 높이로 잡는다.
    /// 환경 변수 BOSS_MOTION_FILTER(쉼표로 여러 개)로 동작을 고른다.
    /// -executeMethod Anseong.EditorTools.BossMotionFeet.Run  →  Logs/boss-feet.tsv
    /// </summary>
    public static class BossMotionFeet
    {
        const int Samples = 60;
        /// <summary>발이 가장 낮았던 높이보다 이만큼(m) 넘게 뜨면 뗀 것으로 본다. 그 절반 아래면 디딘 것이다.</summary>
        const float Lift = 1.2f;

        public static void Run()
        {
            try
            {
                const string Tab = "\t";
                var lines = new List<string> { string.Join(Tab, "clip", "seconds", "up_l", "up_r", "high_l", "high_r", "spread_l", "spread_r", "lifts", "travel") };
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx"));
                var animator = model.GetComponent<Animator>();
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot), rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                float perMetre = 35f * 0.93f / Mathf.Max(0.01f, head.position.y - Mathf.Min(leftFoot.position.y, rightFoot.position.y));

                // 땅 높이: 서 있기에서의 발 높이.
                var ground = new float[2];
                var idle = AssetDatabase.LoadAllAssetsAtPath(BossMotionImport.Folder + "GS_idle_1.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                if (idle != null)
                {
                    model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    idle.SampleAnimation(model, 0f);
                    ground[0] = model.transform.InverseTransformPoint(leftFoot.position).y * perMetre;
                    ground[1] = model.transform.InverseTransformPoint(rightFoot.position).y * perMetre;
                }
                string only = System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER");
                var words = string.IsNullOrEmpty(only) ? new string[0] : only.Split(',');
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                {
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                    {
                        if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview")) continue;
                        if (words.Length > 0 && !words.Any(w => clip.name.Contains(w))) continue;
                        var feet = new[] { leftFoot, rightFoot };
                        var at = new Vector3[2][];
                        for (int f = 0; f < 2; f++) at[f] = new Vector3[Samples + 1];
                        Vector3 start = Vector3.zero, end = Vector3.zero;
                        for (int i = 0; i <= Samples; i++)
                        {
                            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                            clip.SampleAnimation(model, clip.length * Mathf.Min(i / (float)Samples, 0.999f));
                            // 게임처럼 제자리에서 튼 자세: 모델이 옮겨 간 것은 빼고 본다.
                            for (int f = 0; f < 2; f++) at[f][i] = model.transform.InverseTransformPoint(feet[f].position) * perMetre;
                            if (i == 0) start = model.transform.position * perMetre;
                            end = model.transform.position * perMetre;
                        }
                        var up = new float[2]; var high = new float[2]; var slide = new float[2];
                        int lifts = 0;
                        for (int f = 0; f < 2; f++)
                        {
                            float low = idle != null ? ground[f] : at[f].Min(p => p.y);
                            bool lifted = false;
                            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                            for (int i = 0; i <= Samples; i++)
                            {
                                float h = at[f][i].y - low;
                                high[f] = Mathf.Max(high[f], h);
                                if (h > Lift) { up[f] += 1f / (Samples + 1); if (!lifted) { lifted = true; lifts++; } }
                                else if (h < Lift * 0.5f) lifted = false;
                                // 디디고 있는(낮게 있는) 동안의 자리들.
                                if (h < Lift * 0.5f) { min = Vector3.Min(min, at[f][i]); max = Vector3.Max(max, at[f][i]); }
                            }
                            if (max.x >= min.x) { var d = max - min; d.y = 0f; slide[f] = d.magnitude; }
                        }
                        var travel = end - start; travel.y = 0f;
                        lines.Add(string.Join(Tab, clip.name, clip.length.ToString("0.00"), up[0].ToString("0.00"), up[1].ToString("0.00"),
                            high[0].ToString("0.0"), high[1].ToString("0.0"), slide[0].ToString("0.0"), slide[1].ToString("0.0"), lifts.ToString(), travel.magnitude.ToString("0.0")));
                    }
                }
                Object.DestroyImmediate(model);
                Directory.CreateDirectory("Logs");
                File.WriteAllLines("Logs/boss-feet.tsv", lines);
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
