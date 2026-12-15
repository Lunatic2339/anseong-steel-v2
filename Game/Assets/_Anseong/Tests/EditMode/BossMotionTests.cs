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

        [TestCase(270f, 1f, 50)]
        [TestCase(35f, -1f, 90)]
        [TestCase(0f, 1f, 30)]
        public void ShedFollowsTheSweepUntilOneEndHitsThenSlidesToRest(float yaw, float sign, int fps)
        {
            // 실제 촬영의 분리 직전 위치와 속도. 다른 방위와 반대쪽으로 쓸 때도 확인한다.
            var facing = Quaternion.Euler(0f, yaw, 0f);
            var side = facing * Vector3.right * sign;
            var start = new Pose(new Vector3(30f, 30.16f, 40f), facing * Quaternion.Euler(0f, 34f, 12f));
            var velocity = facing * new Vector3(sign * 33f, -73f, -2f);
            const float ground = 4f, half = 5.5f;
            var path = new ShedMotion(start, velocity, facing * Vector3.right, ground, half);
            Assert.That(path.At(0f).position, Is.EqualTo(start.position));
            Assert.That(Quaternion.Angle(path.At(0f).rotation, start.rotation), Is.LessThan(0.1f));
            Assert.That(path.ContactTime, Is.InRange(0.35f, 0.85f));
            var previous = start.position;
            for (int tick = 1; tick < path.StopTime * fps; tick++)
            {
                var p = path.At((float)tick / fps).position;
                Assert.That(Vector3.Dot(p - previous, side), Is.GreaterThanOrEqualTo(-0.0001f));
                Assert.That(p.y, Is.LessThanOrEqualTo(previous.y + 0.0001f));
                if (tick == 1) Assert.That(Vector3.Angle(p - previous, velocity), Is.LessThan(20f));
                previous = p;
            }
            var hit = path.At(path.ContactTime);
            Assert.That(path.ContactPoint.y, Is.EqualTo(ground));
            Assert.That((hit.rotation * Vector3.forward).y, Is.LessThan(-0.5f));
            Assert.That(Vector3.Distance(hit.position, path.At(path.ContactTime - 0.0001f).position), Is.LessThan(0.01f));
            var rest = path.At(path.StopTime);
            Assert.That(Vector3.Dot(rest.position - hit.position, side), Is.InRange(4f, 10f));
            Assert.That((rest.rotation * Vector3.forward).y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rest.position.y, Is.EqualTo(ground + half * 0.35f).Within(0.001f));
            Assert.That(Vector3.Distance(path.At(10f).position, rest.position), Is.LessThan(0.001f));
        }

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
        public void KickLeansAwayFromTheKneeWithoutMovingTheStrikingFoot()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "BossMecha.fbx");
            var clip = AssetDatabase.LoadAllAssetsAtPath(Folder + "Motions/ST_2.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            if (asset == null || clip == null) Assert.Ignore("보스 또는 발차기 동작이 없는 프로젝트");
            var settings = SkirmishSettings.BossAct1();
            var state = new SkirmishState { gruntHp = 100f, gruntStep = GruntStep.Idle };
            (Vector3 foot, float distance) Sample(bool adjust)
            {
                var model = Object.Instantiate(asset);
                try
                {
                    var animator = model.GetComponent<Animator>();
                    var motion = model.AddComponent<BossMotion>();
                    Transform Bone(HumanBodyBones id) => animator.GetBoneTransform(id);
                    motion.Bind(animator, null, Vector3.forward, Vector3.up, null, 20f);
                    motion.BindNeck(Bone(HumanBodyBones.Neck), Bone(HumanBodyBones.Head));
                    // 대기 슬롯으로 같은 클립의 정확히 같은 시점을 비교한다.
                    motion.idle = clip;
                    motion.armClearLegs = adjust;
                    motion.Show(state, settings, clip.length * 0.19f);
                    Assert.That(motion.ShownAt, Is.EqualTo(0.19f).Within(0.001f));
                    var knee = Bone(HumanBodyBones.RightLowerLeg);
                    var head = Bone(HumanBodyBones.Head);
                    return (Bone(HumanBodyBones.RightFoot).position, Vector3.Distance(knee.position, head.position));
                }
                finally { Object.DestroyImmediate(model); }
            }
            var raw = Sample(false);
            var pose = Sample(true);
            Assert.Less(Vector3.Distance(raw.foot, pose.foot), 0.001f);
            Assert.Greater(pose.distance, raw.distance);
        }

        [Test]
        public void FullyExtendedSupportLegLiftsBeforeSliding()
        {
            WithFeet((feet, root) =>
            {
                feet.pull = 0f;
                var f = feet.left;
                var hip = f.upper.position;
                float length = Vector3.Distance(hip, f.lower.position) + Vector3.Distance(f.lower.position, f.foot.position);
                float height = hip.y - f.at.y;
                float reach = length + 0.1f;
                f.at = hip - Vector3.up * height + root.forward * Mathf.Sqrt(reach * reach - height * height);
                var target = f.at;
                feet.Apply(root, 0.02f);
                var offset = f.foot.position - target;
                Assert.Greater(offset.y, 0.05f);
                Assert.Less(Vector3.ProjectOnPlane(offset, Vector3.up).magnitude, 0.01f);
            });
        }

        [Test]
        public void PlantBlendClearsTheSoleBeforeTheAnkleIsFullyLocked()
        {
            WithFeet((feet, root) =>
            {
                feet.blendSeconds = 0.3f;
                foreach (var f in new[] { feet.left, feet.right })
                {
                    f.weight = 0f;
                    f.foot.rotation = Quaternion.AngleAxis(30f, root.right) * f.foot.rotation;
                }
                feet.Apply(root, 0.02f);
                foreach (var f in new[] { feet.left, feet.right })
                {
                    Assert.Less(f.weight, 1f);
                    Assert.That(feet.IsFlat(f, root), Is.True);
                    Assert.Greater(f.foot.position.y - root.position.y, f.ankleHeight * 1.03f);
                }
            });
        }

        [Test]
        public void StumblingFootLevelsWhileLoadedAndReleasesForTheFall()
        {
            WithFeet((feet, root) =>
            {
                feet.falling = 1f;
                var f = feet.left;
                float ground = root.position.y + f.ankleHeight;
                feet.Apply(root, 0.02f);
                Assert.GreaterOrEqual(f.foot.position.y - ground, 0.054f);
                feet.Want(false, false);
                var tipped = Quaternion.AngleAxis(35f, root.right) * f.foot.rotation;
                f.foot.rotation = tipped;
                feet.Apply(root, 0.02f);
                Assert.IsTrue(feet.IsFlat(f, root));
                Assert.GreaterOrEqual(f.foot.position.y - ground, 0.054f);
                feet.falling = 0f;
                f.foot.rotation = tipped;
                feet.Apply(root, 0.02f);
                Assert.Less(Quaternion.Angle(f.foot.rotation, tipped), 0.1f);
            });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WindupAndRecoveryProgressWithoutRewindingAndFinishOnTime(bool windup)
        {
            var go = new GameObject("Boss timing");
            var idle = new AnimationClip();
            var action = new AnimationClip { name = windup ? "AC_stance_high" : "AN_break_rise" };
            try
            {
                foreach (var clip in new[] { idle, action })
                    clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 2f, 0f));
                var motion = go.AddComponent<BossMotion>();
                motion.Bind(go.AddComponent<Animator>(), null, Vector3.forward, Vector3.up, null, 20f);
                motion.idle = motion.kneel = idle;
                motion.kneelSpeed = motion.kneelRiseSpeed = 1f;
                motion.kneelRise = action;
                motion.stanceHigh = new BossMotion.Move { clip = action, start = 0.15f, ready = 0.5f, holdUntil = 0.5f };
                var settings = SkirmishSettings.BossAct1();
                var state = new SkirmishState { gruntHp = 100f, gruntStep = windup ? GruntStep.Idle : GruntStep.Stagger,
                    gruntLine = BossLine.Flurry, gruntBroken = !windup };
                int frames = windup ? 125 : 250;
                float previous = -1f;
                for (int frame = 0; frame <= frames; frame++)
                {
                    state.gruntTimer = (frames - frame) * 0.02f;
                    motion.Show(state, settings, 0.02f);
                    if (motion.ShownClip != action) continue;
                    Assert.GreaterOrEqual(motion.ShownAt, previous);
                    if (previous >= 0f) Assert.Less(motion.ShownAt - previous, 0.025f);
                    previous = motion.ShownAt;
                    if (!windup && frame == frames - 50) Assert.That(previous, Is.InRange(0.34f, 0.43f));
                }
                Assert.That(previous, Is.EqualTo(windup ? 0.5f : 1f).Within(0.002f));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(action); Object.DestroyImmediate(idle); }
        }

        [Test]
        public void TurnCutKeepsSlowFeetBetweenWalkAndPivotThresholdsPlanted()
        {
            WithFeet((feet, root) =>
            {
                feet.walking = feet.pivot = true;
                feet.followLeft = feet.followRight = BossFootLock.Follow.Absolute;
                var at = feet.left.at;
                for (int i = 0; i < 12; i++)
                {
                    feet.left.foot.position = at + Vector3.up * ((feet.walkLiftOff + feet.liftOff) * 0.5f);
                    feet.Apply(root, 0.02f);
                    Assert.IsFalse(feet.left.lifted);
                    Assert.IsFalse(feet.right.lifted);
                }
                feet.left.foot.position = at + Vector3.up * (feet.liftOff + 0.2f);
                feet.Apply(root, 0.02f);
                Assert.IsTrue(feet.left.lifted);
            });
        }

        [Test]
        public void TurnCutRedirectsOnlyTheAirborneFoot()
        {
            WithFeet((feet, root) =>
            {
                feet.walking = feet.pivot = true;
                feet.followLeft = feet.followRight = BossFootLock.Follow.Absolute;
                feet.turnPlant = 1f;
                var support = feet.right.at;
                var plant = feet.left.at;
                feet.Apply(root, 0.02f);
                Assert.AreEqual(plant, feet.left.at);
                feet.left.lifted = true;
                feet.left.free = 1f;
                feet.left.foot.position = plant;
                feet.Apply(root, 0.02f);
                Assert.IsFalse(feet.left.lifted);
                Assert.Greater(Vector3.Dot(feet.left.at - root.position, root.right), 0f);
                Assert.AreEqual(support, feet.right.at);
            });
        }

        [Test]
        public void RepositionStepLeavesRoomForTheSupportLeg()
        {
            WithFeet((feet, root) =>
            {
                var support = feet.left.at;
                var foot = feet.right;
                foot.stepTime = 0.99f;
                foot.stepFrom = foot.at;
                foot.stepFromRotation = foot.rotation;
                foot.stepToRotation = Quaternion.AngleAxis(180f, Vector3.up) * foot.rotation;
                foot.stepTo = support;
                feet.Apply(root, 0.02f);
                Assert.AreEqual(support, feet.left.at);
                Assert.Greater(Vector3.Distance(foot.at, support), Vector3.Distance(feet.left.upper.position, feet.right.upper.position));
            });
        }

        static void WithFeet(System.Action<BossFootLock, Transform> check)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "BossMecha.fbx");
            if (asset == null) Assert.Ignore("보스 모델이 없는 프로젝트");
            var model = Object.Instantiate(asset);
            try
            {
                var feet = new BossFootLock { blendSeconds = 0.02f };
                model.transform.localScale = Vector3.one * 14f;
                feet.Bind(model.GetComponent<Animator>(), model.transform);
                feet.Want(true, true);
                feet.Apply(model.transform, 0.02f);
                check(feet, model.transform);
            }
            finally { Object.DestroyImmediate(model); }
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
