using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 보스 모델의 스킨과 손바닥 변형을 전 동작에서 검사한다. Run은 읽기 전용이다.
    /// 모델을 교체해 Unity가 손가락 대신 손등과 보정 마디를 잡았을 때만 RemapFingers를 실행한다.
    /// </summary>
    public static class BossMotionRig
    {
        const string Model = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";
        const string Dir = "Logs/BossMotionRig/";

        static HumanDescription Fingers(Animator animator)
        {
            var desc = animator.avatar.humanDescription;
            var bones = animator.GetComponentsInChildren<Transform>(true);
            foreach (string side in new[] { "Left", "Right" })
            foreach (var (part, stem) in new[] { ("Thumb", "thumb"), ("Middle", "middle"), ("Ring", "ring"), ("Little", "pinky") })
            {
                int joint = 0;
                Transform previous = animator.GetBoneTransform(side == "Left" ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                foreach (string slot in new[] { "Proximal", "Intermediate", "Distal" })
                {
                    string prefix = stem + (++joint) + (side == "Left" ? "_l_" : "_r_");
                    var bone = bones.Single(b => b.name.StartsWith(prefix, StringComparison.Ordinal) && !b.name.EndsWith("_scaleCompensation"));
                    if (!bone.IsChildOf(previous)) throw new InvalidOperationException(bone.name);
                    string name = side + " " + part + " " + slot;
                    int i = Array.FindIndex(desc.human, h => h.humanName == name);
                    if (i < 0) throw new InvalidOperationException("사람형 연결 누락 " + name);
                    desc.human[i].boneName = bone.name;
                    previous = bone;
                }
            }
            return desc;
        }

        public static void RemapFingers()
        {
            Directory.CreateDirectory(Dir);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var animator = root.GetComponent<Animator>();
            var setup = Fingers(animator);
            if (animator.avatar.humanDescription.human.Select(h => h.boneName).SequenceEqual(setup.human.Select(h => h.boneName))) return;
            Audit(root, "before");
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.humanDescription = setup;
            importer.SaveAndReimport();
            root = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var after = root.GetComponent<Animator>().avatar;
            if (!after.isValid || !after.isHuman || !after.humanDescription.human.Select(h => h.boneName).SequenceEqual(setup.human.Select(h => h.boneName)))
                throw new InvalidOperationException("Boss finger mapping");
            Audit(root, "after");
        }

        public static void Run()
        {
            Directory.CreateDirectory(Dir);
            Audit(AssetDatabase.LoadAssetAtPath<GameObject>(Model), "current");
        }

        static void Audit(GameObject root, string label)
        {
            var instance = Object.Instantiate(root);
            try { Measure(instance, label); }
            finally { Object.DestroyImmediate(instance); }
        }

        static void Measure(GameObject instance, string label)
        {
            var animator = instance.GetComponent<Animator>();
            animator.Rebind();
            var all = instance.GetComponentsInChildren<Transform>(true);
            var bones = animator.avatar.humanDescription.human;
            File.WriteAllLines(Dir + label + "-bones.txt", bones.Select(b => b.humanName + "\t" + b.boneName));
            var anchors = new List<Transform>();
            foreach (string side in new[] { "l", "r" })
                foreach (string stem in new[] { "middle", "ring", "pinky" })
                    anchors.Add(all.Single(t => t.name.StartsWith(stem + "1_" + side + "_") && !t.name.Contains("scaleCompensation")));
            var skinInfo = new List<string>();
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = skin.sharedMesh;
                var weights = mesh.boneWeights;
                var links = skin.bones;
                if (mesh.bindposes.Length != links.Length || weights.Length != mesh.vertexCount) throw new InvalidOperationException(skin.name);
                foreach (var w in weights)
                {
                    void Validate(float value, int index)
                    {
                        if (!(value >= 0 && value <= 1.0001f) || (value > 0 && links[index] == null))
                            throw new InvalidOperationException(skin.name + " weight");
                    }
                    Validate(w.weight0, w.boneIndex0);
                    Validate(w.weight1, w.boneIndex1);
                    Validate(w.weight2, w.boneIndex2);
                    Validate(w.weight3, w.boneIndex3);
                    if (Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) > 0.001f)
                        throw new InvalidOperationException(skin.name + " sum");
                }
                skinInfo.Add($"{skin.name} {weights.Length} {links.Length}");
            }
            File.WriteAllLines(Dir + label + "-skin.txt", skinInfo);
            var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var right = animator.GetBoneTransform(HumanBodyBones.RightHand);
            // 손목 좌표계에서 손등 끝 세 마디의 기본 위치를 잰다. 손가락을 굽혀도 이 점은 거의 움직이지 않아야 한다.
            var refPoints = anchors.Select((t, i) => (i < 3 ? left : right).InverseTransformPoint(t.position)).ToArray();
            if (refPoints.Any(v => v.sqrMagnitude < 1e-8f)) throw new InvalidOperationException("손등 마디의 길이가 0이다");
            var rows = new List<string> { "clip,t,leftPalm,rightPalm,leftWristX,leftWristY,leftWristZ,rightWristX,rightWristY,rightWristZ" };
            foreach (var path in Directory.GetFiles(BossMotionImport.Folder, "*.fbx").OrderBy(p => p))
            {
                var clip = AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\','/')).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview"));
                if (clip == null || !clip.isHumanMotion || clip.length <= 0f)
                {
                    Debug.LogWarning("Skip " + path);
                    continue;
                }
                for (int sample = 0; sample <= 20; sample++)
                {
                    float t = Mathf.Min(sample / 20f, 0.999f);
                    clip.SampleAnimation(instance, clip.length * t);
                    float Palm(Transform wrist, int offset)
                    {
                        float max = 0f;
                        for (int i = offset; i < offset + 3; i++)
                            max = Mathf.Max(max, Vector3.Distance(refPoints[i], wrist.InverseTransformPoint(anchors[i].position)) / refPoints[i].magnitude);
                        return max;
                    }
                    var l = left.position;
                    var r = right.position;
                    rows.Add(FormattableString.Invariant($"{Path.GetFileNameWithoutExtension(path)},{t},{Palm(left,0)},{Palm(right,3)},{l.x},{l.y},{l.z},{r.x},{r.y},{r.z}"));
                }
            }
            File.WriteAllLines(Dir + label + ".csv", rows);
            Debug.Log($"[BossMotionRig] {skinInfo.Count} meshes, {rows.Count - 1} samples. {Dir}{label}.csv");
        }
    }
}
