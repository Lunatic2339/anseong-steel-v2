using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 동작 파일을 보스 모델에 입혀, 동작의 비율(0~1)마다 대검 끝이 어디에 있고 얼마나 빨리 움직이는지를 적는다(읽기만 한다).
    /// 새 공격에 동작을 배정할 때 "다 든 지점(ready)"과 "닿는 지점(hit)"을 눈대중이 아니라 숫자로 정하려는 것이다.
    /// 값은 키 35m 기준의 m. x = 보스의 오른쪽, y = 높이, z = 앞. 발은 오른발 끝(발차기용).
    /// 끝의 세 칸(cannon_x, y, z)은 왼팔뚝이 가리키는 방향이다(왼팔 포의 방향. z가 1에 가까우면 앞을 겨눈 것).
    /// 환경 변수 BOSS_MOTION_FILTER(쉼표로 여러 개)로 동작을 고른다. BOSS_MOTION_PER_FRAME=1이면 프레임마다 잰다(닿는 순간을 프레임으로 정할 때).
    /// -executeMethod Anseong.EditorTools.BossMotionBlade.Run  →  Logs/boss-blade.txt (환경 변수 BOSS_MOTION_OUT으로 바꿈)
    /// </summary>
    public static class BossMotionBlade
    {
        const int Samples = 40;
        const float SwordLength = 20f;

        /// <summary>
        /// 사람형 동작의 팔·손 근육 값을 프레임마다 적는다(읽기만 한다). BOSS_MOTION_FILTER로 동작을 고른다.
        /// -executeMethod Anseong.EditorTools.BossMotionBlade.Muscles  →  Logs/boss-muscles.txt
        /// </summary>
        public static void Muscles()
        {
            try
            {
                var lines = new List<string>();
                var words = (System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER") ?? "").Split(',').Where(w => w.Length > 0).ToArray();
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                    {
                        if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview")) continue;
                        if (words.Length > 0 && !words.Any(w => clip.name == w)) continue;
                        var bindings = AnimationUtility.GetCurveBindings(clip).Where(b => b.propertyName.Contains("Arm") || b.propertyName.Contains("Hand") || b.propertyName.Contains("Forearm")).OrderBy(b => b.propertyName).ToArray();
                        var curves = bindings.Select(b => AnimationUtility.GetEditorCurve(clip, b)).ToArray();
                        lines.Add($"# {clip.name}");
                        lines.Add("frame\t" + string.Join("\t", bindings.Select(b => b.propertyName.Replace(" ", "_"))));
                        int frames = Mathf.RoundToInt(clip.length * clip.frameRate);
                        for (int i = 0; i <= frames; i++)
                        {
                            float t = i / clip.frameRate;
                            lines.Add((i + 1) + "\t" + string.Join("\t", curves.Select(c => c.Evaluate(t).ToString("0.000"))));
                        }
                    }
                Directory.CreateDirectory("Logs");
                File.WriteAllLines("Logs/boss-muscles.txt", lines);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 보스 모델의 사람형 연결(사람 뼈 → 모델 뼈)과 오른팔 뼈의 계층 경로를 적는다(읽기만 한다).
        /// -executeMethod Anseong.EditorTools.BossMotionBlade.Rig  →  Logs/boss-rig-map.txt
        /// </summary>
        public static void Rig()
        {
            try
            {
                var lines = new List<string>();
                const string Model = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";
                var avatar = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().First();
                foreach (var h in avatar.humanDescription.human) lines.Add($"{h.humanName}\t{h.boneName}");
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
                foreach (var t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (!(t.name.Contains("_r_0") && (t.name.Contains("arm") || t.name.Contains("hand") || t.name.Contains("elbow") || t.name.Contains("wrist")))) continue;
                    var path = t.name;
                    for (var p = t.parent; p != null && p != model.transform; p = p.parent) path = p.name + "/" + path;
                    lines.Add($"# {path}\tlocal euler {t.localEulerAngles}");
                }
                Directory.CreateDirectory("Logs");
                File.WriteAllLines("Logs/boss-rig-map.txt", lines);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Run()
        {
            try
            {
                const string Tab = "\t";
                var lines = new List<string>();
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Anseong/Art/BossMecha/BossMecha.fbx"));
                var animator = model.GetComponent<Animator>();
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand), head = animator.GetBoneTransform(HumanBodyBones.Head);
                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot), rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest) ?? hips;
                Transform leftElbow = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform Find(string n) => model.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
                // 날은 주먹의 엄지 쪽으로 나간다(새끼손가락 뿌리에서 가운뎃손가락 뿌리 쪽). BossMotionPreview와 같은 기준.
                var axis = hand.InverseTransformDirection(Find("middle1_base_r_042").position - Find("pinky1_base_r_046").position).normalized;
                // 날이 서는 쪽: 손목에서 가운뎃손가락 뿌리 쪽(주먹의 손등 마디 쪽). 게임이 대검을 놓는 기준과 같다(SkirmishSandboxMenu.Boss의 edge).
                var edgeLocal = hand.InverseTransformDirection(Find("middle1_base_r_042").position - hand.position).normalized;
                float perMetre = 35f * 0.93f / Mathf.Max(0.01f, head.position.y - Mathf.Min(leftFoot.position.y, rightFoot.position.y));

                string only = System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER");
                var words = string.IsNullOrEmpty(only) ? new string[0] : only.Split(',');
                bool perFrame = System.Environment.GetEnvironmentVariable("BOSS_MOTION_PER_FRAME") == "1";
                foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
                {
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/')))
                    {
                        if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview")) continue;
                        if (words.Length > 0 && !words.Any(w => clip.name.Contains(w))) continue;
                        lines.Add($"# {clip.name}{Tab}{clip.length:0.00}s{Tab}root speed z {clip.averageSpeed.z:0.00}");
                        // 환경 변수 BOSS_MOTION_PER_FRAME=1: 40칸이 아니라 프레임마다 잰다. 첫 칸 frame은 팀원 표의 번호(1부터)다.
                        int frames = Mathf.RoundToInt(clip.length * clip.frameRate);
                        int samples = perFrame ? Mathf.Max(1, frames) : Samples;
                        lines.Add(string.Join(Tab, "frame", "at", "tip_x", "tip_y", "tip_z", "tip_speed", "hips_z", "hips_y", "foot_r_y", "foot_r_z", "foot_l_y", "cannon_x", "cannon_y", "cannon_z", "hand_r_turn", "hand_l_turn", "forearm_r_local", "hand_r_local", "elbow_r_move", "upper_r_axis", "fore_r_axis", "hand_y", "mid_y", "blade_pitch", "chest_y", "head_y", "shoulder_r_y", "arm_r_pitch", "hand_r_side", "hand_l_x", "hand_l_y", "hand_l_z", "hands_apart", "elbow_l_bend",
                            "hand_z", "blade_x", "blade_y", "blade_z", "edge_lead", "wrist_r_bend", "edge_x", "edge_y", "edge_z", "shoulder_r_x", "shoulder_r_z", "chest_yaw", "chest_pitch"));
                        Vector3 last = Vector3.zero;
                        Quaternion lastR = Quaternion.identity, lastL = Quaternion.identity;
                        Quaternion lastFL = Quaternion.identity, lastHL = Quaternion.identity;
                        var foreR = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                        var upperR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                        Vector3 lastElbow = Vector3.zero, lastUpperAxis = Vector3.zero, lastForeAxis = Vector3.zero;
                        for (int i = 0; i <= samples; i++)
                        {
                            float at = i / (float)samples;
                            clip.SampleAnimation(model, clip.length * Mathf.Min(at, 0.999f));
                            var tip = (hand.position + hand.TransformDirection(axis).normalized * (SwordLength / perMetre)) * perMetre;
                            float speed = i == 0 ? 0f : (tip - last).magnitude / (clip.length / samples);
                            var bladeDir = hand.TransformDirection(axis).normalized;
                            var tipMove = i == 0 ? Vector3.zero : tip - last;
                            var edgeDir = Vector3.ProjectOnPlane(hand.TransformDirection(edgeLocal), bladeDir).normalized;
                            last = tip;
                            var cannon = (leftHand.position - leftElbow.position).normalized;
                            lines.Add(string.Join(Tab, (at * frames + 1f).ToString("0.0"), at.ToString("0.000"), tip.x.ToString("0.0"), tip.y.ToString("0.0"), tip.z.ToString("0.0"), speed.ToString("0"),
                                (hips.position.z * perMetre).ToString("0.0"), (hips.position.y * perMetre).ToString("0.0"),
                                (rightFoot.position.y * perMetre).ToString("0.0"), (rightFoot.position.z * perMetre).ToString("0.0"), (leftFoot.position.y * perMetre).ToString("0.0"),
                                cannon.x.ToString("0.00"), cannon.y.ToString("0.00"), cannon.z.ToString("0.00"),
                                // 손이 앞 칸에서 몇 도 돌았나(동작 파일 자체의 손 뒤집힘을 게임의 보정과 가르려고).
                                (i == 0 ? 0f : Quaternion.Angle(lastR, hand.rotation)).ToString("0"), (i == 0 ? 0f : Quaternion.Angle(lastL, leftHand.rotation)).ToString("0"),
                                // 아래팔과 손의 제 자리 회전(부모 기준)이 앞 칸에서 몇 도 돌았나: 손 방향은 이어져도 비틀림이 아래팔과 손 사이에서 뒤집히면 여기서 보인다.
                                (i == 0 ? 0f : Quaternion.Angle(lastFL, foreR.localRotation)).ToString("0"), (i == 0 ? 0f : Quaternion.Angle(lastHL, hand.localRotation)).ToString("0"),
                                // 팔꿈치 자리가 움직인 거리(m, 키 35m 기준)와 위팔·아래팔의 뼈 방향이 돈 각도: 이것이 작은데 근육 값이 뒤집히면 뼈가 제 축으로만 돈 것이다.
                                (i == 0 ? 0f : (foreR.position - lastElbow).magnitude * perMetre).ToString("0.0"),
                                (i == 0 ? 0f : Vector3.Angle(lastUpperAxis, foreR.position - upperR.position)).ToString("0"),
                                (i == 0 ? 0f : Vector3.Angle(lastForeAxis, hand.position - foreR.position)).ToString("0"),
                                // 높이(2026-12-10, 가로 베기를 가슴 높이로 낮출 때): 손, 날 가운데(손에서 10m), 날이 수평에서 기운 각(+는 끝이 위), 가슴, 머리.
                                (hand.position.y * perMetre).ToString("0.0"),
                                ((hand.position.y + hand.TransformDirection(axis).normalized.y * (SwordLength * 0.5f / perMetre)) * perMetre).ToString("0.0"),
                                (Mathf.Asin(Mathf.Clamp(hand.TransformDirection(axis).normalized.y, -1f, 1f)) * Mathf.Rad2Deg).ToString("0"),
                                (chest.position.y * perMetre).ToString("0.0"), (head.position.y * perMetre).ToString("0.0"),
                                // 오른 어깨 관절 높이, 어깨에서 손으로 가는 팔이 수평에서 든 각(+는 위), 손의 옆 자리(x, 보스 오른쪽이 +).
                                (upperR.position.y * perMetre).ToString("0.0"),
                                (Mathf.Asin(Mathf.Clamp((hand.position - upperR.position).normalized.y, -1f, 1f)) * Mathf.Rad2Deg).ToString("0"),
                                (hand.position.x * perMetre).ToString("0.0"),
                                // 왼손(2026-12-10, 한 손 판의 왼팔을 고를 때): 자리(x는 보스 오른쪽이 +), 두 손 사이, 왼팔꿈치가 굽은 각(0이면 곧게 폄).
                                (leftHand.position.x * perMetre).ToString("0.0"), (leftHand.position.y * perMetre).ToString("0.0"), (leftHand.position.z * perMetre).ToString("0.0"),
                                ((leftHand.position - hand.position).magnitude * perMetre).ToString("0.0"),
                                Vector3.Angle(leftElbow.position - leftUpper.position, leftHand.position - leftElbow.position).ToString("0"),
                                // 날의 각도와 궤적(2026-12-11, 내려치기를 판단할 때): 손의 앞뒤 자리, 날 방향(손 → 끝, 단위 벡터), 날이 앞서는가(끝이 움직이는 방향과 날이 선 쪽 사이의 각.
                                // 둘 다 날에 수직인 성분으로. 0 = 날이 앞장서 벤다, 90 = 넓은 면으로 친다, 180 = 등으로 친다. 끝이 거의 안 움직이면 -1), 손목이 꺾인 각(아래팔 방향과 날 방향 사이, 0 = 일직선).
                                (hand.position.z * perMetre).ToString("0.0"),
                                bladeDir.x.ToString("0.00"), bladeDir.y.ToString("0.00"), bladeDir.z.ToString("0.00"),
                                EdgeLead(bladeDir, hand.TransformDirection(edgeLocal), tipMove).ToString("0"),
                                Vector3.Angle(hand.position - foreR.position, bladeDir).ToString("0"),
                                // 날이 서는 쪽(날에 수직인 단위 벡터, x는 보스 오른쪽이 +): 오른손의 날이 바깥(+x)을 보나 안쪽을 보나.
                                edgeDir.x.ToString("0.00"), edgeDir.y.ToString("0.00"), edgeDir.z.ToString("0.00"),
                                // 어깨와 몸통(2026-12-11, 들 때 어깨가 뒤로 빠지는가): 오른 어깨 관절의 옆·앞뒤 자리, 두 어깨를 잇는 선이 위에서 볼 때 돈 각(+는 오른 어깨가 뒤로),
                                // 가슴이 앞으로 숙인 각(+는 앞으로, 엉덩이에서 가슴 뼈로 가는 방향).
                                (upperR.position.x * perMetre).ToString("0.0"), (upperR.position.z * perMetre).ToString("0.0"),
                                (Mathf.Atan2(-(upperR.position.z - leftUpper.position.z), upperR.position.x - leftUpper.position.x) * Mathf.Rad2Deg).ToString("0"),
                                (Mathf.Atan2(chest.position.z - hips.position.z, chest.position.y - hips.position.y) * Mathf.Rad2Deg).ToString("0")));
                            lastElbow = foreR.position; lastUpperAxis = foreR.position - upperR.position; lastForeAxis = hand.position - foreR.position;
                            lastR = hand.rotation; lastL = leftHand.rotation; lastFL = foreR.localRotation; lastHL = hand.localRotation;
                        }
                    }
                }
                Object.DestroyImmediate(model);
                Directory.CreateDirectory("Logs");
                // 두 세션이 같이 잴 때 서로의 결과를 덮지 않도록 BOSS_MOTION_OUT으로 결과 파일을 바꿀 수 있다.
                string outPath = System.Environment.GetEnvironmentVariable("BOSS_MOTION_OUT");
                File.WriteAllLines(string.IsNullOrEmpty(outPath) ? "Logs/boss-blade.txt" : outPath, lines);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>끝이 움직이는 방향과 날이 선 쪽 사이의 각(도, 둘 다 날에 수직인 성분). 끝이 0.3m보다 덜 움직였으면 -1.</summary>
        static float EdgeLead(Vector3 blade, Vector3 edge, Vector3 tipMove)
        {
            var move = Vector3.ProjectOnPlane(tipMove, blade);
            var e = Vector3.ProjectOnPlane(edge, blade);
            if (move.magnitude < 0.3f || e.sqrMagnitude < 1e-6f) return -1f;
            return Vector3.Angle(move, e);
        }
    }
}
