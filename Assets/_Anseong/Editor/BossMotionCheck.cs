using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 동작 파일마다 길이, 도는 동작인지, 몸이 어느 쪽으로 얼마나 빨리 가는 동작인지를 적는다(읽기만 한다).
    /// 걷기·뛰기·옆걸음을 보스가 실제로 움직이는 방향과 빠르기에 맞춰 틀려면 이 값이 있어야 한다(발이 땅에서 미끄러지지 않게).
    /// 빠르기는 사람 크기 기준(m/s)이다. x가 오른쪽, z가 앞.
    /// 발: 보스 모델에 동작을 입혀 두 발의 높이 차이(키 35m 기준, m)와, BossMotion이 발소리를 내는 기준으로 한 바퀴에 발이 몇 번 바뀌는지도 적는다.
    /// -executeMethod Anseong.EditorTools.BossMotionCheck.Run  →  Logs/boss-motion-speeds.txt
    /// </summary>
    public static class BossMotionCheck
    {
        const float FootLift = 1.2f;

        public static void Run()
        {
            try
            {
                const string Tab = "\t";
                var lines = new List<string> { string.Join(Tab, "clip", "seconds", "loop", "speed_x", "speed_z", "speed", "foot_gap_max_m", "foot_swaps") };
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx"));
                var animator = model.GetComponent<Animator>();
                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot), rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot), head = animator.GetBoneTransform(HumanBodyBones.Head);
                // 모델 단위를 키 35m 기준의 m로 바꾸는 값(머리뼈는 정수리보다 조금 낮다).
                float perMetre = 0f;
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                {
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                    {
                        if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview")) continue;
                        var v = clip.averageSpeed;
                        float gapMax = 0f; int swaps = 0;
                        var left = new Anseong.Skirmish.FootfallCounter(); var right = new Anseong.Skirmish.FootfallCounter();
                        // 두 바퀴를 돌린다: 첫 바퀴에서 가장 낮은 높이를 익히고, 둘째 바퀴에서 센다.
                        for (int i = 0; i <= 240; i++)
                        {
                            clip.SampleAnimation(model, clip.length * (i % 120) / 120f);
                            if (perMetre <= 0f) perMetre = 35f * 0.93f / Mathf.Max(0.01f, head.position.y - Mathf.Min(leftFoot.position.y, rightFoot.position.y));
                            float l = leftFoot.position.y * perMetre, r = rightFoot.position.y * perMetre;
                            gapMax = Mathf.Max(gapMax, Mathf.Abs(l - r));
                            bool a = left.Landed(l, FootLift), b = right.Landed(r, FootLift);
                            if (i > 120) swaps += (a ? 1 : 0) + (b ? 1 : 0);
                        }
                        lines.Add(string.Join(Tab, clip.name, clip.length.ToString("0.00"), clip.isLooping ? "1" : "0", v.x.ToString("0.00"), v.z.ToString("0.00"),
                            new Vector2(v.x, v.z).magnitude.ToString("0.00"), gapMax.ToString("0.0"), swaps.ToString()));
                    }
                }
                Object.DestroyImmediate(model);
                Directory.CreateDirectory("Logs");
                File.WriteAllLines("Logs/boss-motion-speeds.txt", lines);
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
