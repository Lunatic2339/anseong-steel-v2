using Anseong.Skirmish;
using NUnit.Framework;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.Tests
{
    public class BossMotionTests
    {
        const string Folder = "Assets/_Anseong/Art/BossMecha/";

        [Test]
        public void FingerCurlUsesThreeDistinctJointsAndLeavesThePalmRigid()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "BossMecha.fbx");
            if (asset == null) Assert.Ignore("보스 모델이 없는 프로젝트");
            var model = Object.Instantiate(asset);
            try
            {
                var animator = model.GetComponent<Animator>();
                Assert.That(animator.isHuman && animator.avatar.isValid);
                var fingers = animator.avatar.humanDescription.human.Where(h =>
                    h.humanName.EndsWith(" Proximal") || h.humanName.EndsWith(" Intermediate") || h.humanName.EndsWith(" Distal")).ToArray();
                // 이 모델은 양손에 각각 엄지와 세 손가락이 있다. 손바닥 뿌리와 보정 마디는 손가락 관절이 아니다.
                Assert.That(fingers.Select(h => h.boneName).Distinct().Count(), Is.EqualTo(24));
                foreach (var h in fingers)
                {
                    StringAssert.DoesNotContain("_base_", h.boneName);
                    StringAssert.DoesNotContain("_scaleCompensation", h.boneName);
                }
                var knuckles = new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal,
                    HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };
                Vector3[] Palm() => knuckles.Select((bone, i) =>
                    animator.GetBoneTransform(i < 3 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)
                        .InverseTransformPoint(animator.GetBoneTransform(bone).position)).ToArray();
                Vector3[] reference = null;
                foreach (var clipName in new[] { "GS_idle_1", "ST_1", "MS_throw" })
                {
                    var clip = AssetDatabase.LoadAllAssetsAtPath(Folder + "Motions/" + clipName + ".fbx")
                        .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                    if (clip == null) Assert.Ignore("동작 파일 없음 " + clipName);
                    clip.SampleAnimation(model, clip.length * 0.3f);
                    var current = Palm();
                    if (reference == null) reference = current;
                    for (int i = 0; i < current.Length; i++)
                        Assert.That(Vector3.Distance(current[i], reference[i]), Is.LessThan(0.001f), clipName + " " + knuckles[i]);
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void JumpPlantsOnlyTheFootThatHasLanded()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "BossMecha.fbx");
            if (asset == null) Assert.Ignore("보스 모델이 없는 프로젝트");
            var model = Object.Instantiate(asset);
            try
            {
                var feet = new BossFootLock { landing = true };
                model.transform.localScale = Vector3.one * 14f;
                feet.Bind(model.GetComponent<Animator>(), model.transform);
                feet.Want(true, true);
                var left = feet.left.foot;
                var right = feet.right.foot;
                var ground = left.position;
                left.position += Vector3.up * 2f;
                right.rotation = Quaternion.AngleAxis(20f, Vector3.right) * right.rotation;
                feet.Apply(model.transform, 0.02f);
                Assert.That(feet.left.planted, Is.False);
                Assert.That(feet.right.planted, Is.True);
                Assert.That(feet.IsFlat(feet.right, model.transform), Is.True);
                left.position = ground + Vector3.forward;
                feet.Apply(model.transform, 0.02f);
                Assert.That(feet.left.planted, Is.True);
                Assert.That(Vector3.Distance(feet.left.at, ground + Vector3.forward), Is.LessThan(0.001f));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(GruntAttack.Swing, GruntStep.Strike)]
        [TestCase(GruntAttack.LowCut, GruntStep.Recover)]
        [TestCase(GruntAttack.Backhand, GruntStep.Rise)]
        [TestCase(GruntAttack.JumpSlam, GruntStep.Hold)]
        [TestCase(GruntAttack.JumpSlam, GruntStep.Strike)]
        [TestCase(GruntAttack.JumpSlam, GruntStep.Recover)]
        [TestCase(GruntAttack.Sweep, GruntStep.Strike)]
        public void GroundSupportMatchesTheMotionPhase(GruntAttack attack, GruntStep step)
        {
            var go = new GameObject("Boss support");
            var clip = new AnimationClip();
            try
            {
                clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 0f));
                var motion = go.AddComponent<BossMotion>();
                motion.Bind(go.AddComponent<Animator>(), null, Vector3.forward, Vector3.up, null, 20f);
                motion.idle = clip;
                motion.slam.clip = clip;
                var state = new SkirmishState { gruntHp = 100f, gruntAttack = attack, gruntStep = step, gruntTimer = 0.5f };
                motion.Show(state, SkirmishSettings.BossAct1(), 0.02f);
                bool jump = attack == GruntAttack.JumpSlam;
                bool airborne = jump && step == GruntStep.Strike;
                Assert.That(motion.feet.noSpin, Is.EqualTo(attack != GruntAttack.Sweep));
                Assert.That(motion.feet.left.want, Is.EqualTo(airborne ? 0f : 1f));
                Assert.That(motion.feet.right.want, Is.EqualTo(motion.feet.left.want));
                Assert.That(motion.feet.takingOff, Is.EqualTo(airborne));
                Assert.That(motion.feet.landing, Is.EqualTo(jump && step == GruntStep.Recover));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(clip); }
        }

        [Test]
        public void WithoutClipsItDoesNothingAndLeavesArmsToThePuppet()
        {
            var go = new GameObject("Boss motion test");
            try
            {
                var motion = go.AddComponent<BossMotion>();
                var settings = SkirmishSettings.BossAct1();
                var session = new SkirmishSession(settings);
                Assert.IsFalse(motion.Ready);
                Assert.DoesNotThrow(() => motion.Show(session.State, settings, 0.02f));
                Assert.IsFalse(motion.DrivesArms);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
