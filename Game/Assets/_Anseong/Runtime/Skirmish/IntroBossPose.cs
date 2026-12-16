using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>58초 조종석 컷 전용. 동작 적용 후 양발을 디딘 채 상체와 팔을 맞춘다.</summary>
    [DefaultExecutionOrder(900)]
    public sealed class IntroBossPose : MonoBehaviour
    {
        Transform hips, thighL, kneeL, footL, thighR, kneeR, footR;
        Transform shoulderL, shoulderR, chest, head, upperR, foreR, handR, upperL, foreL, handL, prop;
        Quaternion facing;
        float weight;
        bool joinsFoundry;

        public void Bind(BossMotion motion)
        {
            var rig = motion.GetComponentInChildren<Animator>();
            if (!rig || !rig.isHuman) return;
            var stage = FindAnyObjectByType<FoundryStage>();
            joinsFoundry = stage && stage.boss == motion.transform;
            shoulderL = rig.GetBoneTransform(HumanBodyBones.LeftShoulder);
            shoulderR = rig.GetBoneTransform(HumanBodyBones.RightShoulder);
            hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            thighL = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            kneeL = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            footL = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            thighR = rig.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            kneeR = rig.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            footR = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            chest = rig.GetBoneTransform(HumanBodyBones.UpperChest);
            head = rig.GetBoneTransform(HumanBodyBones.Head);
            upperR = rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            foreR = rig.GetBoneTransform(HumanBodyBones.RightLowerArm);
            handR = rig.GetBoneTransform(HumanBodyBones.RightHand);
            upperL = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            foreL = rig.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            handL = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            var mesh = motion.SwordRenderer;
            if (mesh == null) return;
            prop = mesh.transform;
            while (prop.parent && prop.parent != motion.transform) prop = prop.parent;
            if (prop.parent != motion.transform) prop = null;
        }

        public void Set(float yaw, float blend)
        {
            facing = Quaternion.Euler(0, yaw, 0);
            weight = blend;
            if (!Application.isPlaying) LateUpdate();
        }

        void Aim(Transform bone, Transform child, Vector3 direction)
        {
            var turn = Quaternion.FromToRotation(child.position - bone.position, facing * direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * bone.rotation;
        }

        // 허리를 조금 펴면서 발바닥의 위치와 각도는 유지한다. 무릎은 두 뼈 길이로 푼다.
        void Plant(Transform thigh, Transform knee, Transform foot, Vector3 lift, float inward)
        {
            var target = foot.position - lift;
            var rotation = foot.rotation;
            var axis = target - thigh.position;
            float d = Mathf.Max(axis.magnitude, 0.001f);
            axis /= d;
            var upper = knee.position - thigh.position;
            float along = (upper.sqrMagnitude - (foot.position - knee.position).sqrMagnitude + d * d) / (2f * d);
            var pole = Vector3.ProjectOnPlane(upper + facing * Vector3.right * (inward * weight), axis).normalized;
            var bend = axis * along + pole * Mathf.Sqrt(Mathf.Max(0f, upper.sqrMagnitude - along * along));
            thigh.rotation = Quaternion.FromToRotation(upper, bend) * thigh.rotation;
            knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, target - knee.position) * knee.rotation;
            foot.rotation = rotation;
        }

        void LateUpdate()
        {
            if (weight <= 0 || !chest || !head || !upperR || !foreR || !handR || !upperL || !foreL || !handL || !prop) return;
            if (hips && thighL && kneeL && footL && thighR && kneeR && footR)
            {
                var lift = Vector3.up * (1.30f * weight);
                hips.position += lift;
                Plant(thighL, kneeL, footL, lift, -4.6f);
                Plant(thighR, kneeR, footR, lift, 0.6f);
            }
            var offset = Quaternion.Inverse(handR.rotation) * (prop.position - handR.position);
            var grip = Quaternion.Inverse(handR.rotation) * prop.rotation;
            chest.rotation = Quaternion.Slerp(chest.rotation, facing * Quaternion.Euler(36f, 180f, 5.6f), weight);
            head.rotation = Quaternion.Slerp(head.rotation, facing * Quaternion.Euler(-5f, 180f, 0f), weight);
            if (shoulderR) Aim(shoulderR, upperR, new Vector3(-5.5f, 2.5f, 1.5f));
            if (shoulderL) Aim(shoulderL, upperL, new Vector3(5.45f, 2.35f, 1.1f));
            Aim(upperR, foreR, new Vector3(1.77f, -4.25f, -2.98f));
            Aim(foreR, handR, new Vector3(2.82f, -3.5f, -4.3f));
            Aim(upperL, foreL, new Vector3(1.38f, -4.7f, 2.1f));
            upperL.rotation = Quaternion.AngleAxis(-18f * weight, foreL.position - upperL.position) * upperL.rotation;
            Aim(foreL, handL, new Vector3(0.48f, -2.38f, -5.48f));
            foreL.rotation = Quaternion.AngleAxis(-20f * weight, handL.position - foreL.position) * foreL.rotation;
            var held = facing * Quaternion.LookRotation(new Vector3(0.47f, -0.6f, -0.65f), Vector3.right);
            handR.rotation = Quaternion.Slerp(handR.rotation, held * Quaternion.Inverse(grip), weight);
            // Keep the original film match. As the arm lowers, settle the hilt
            // into the curled fingers before the first combat sample.
            var orientation = handR.rotation * grip;
            var at = handR.position + handR.rotation * offset;
            if (joinsFoundry) at += orientation * FoundryRig.PalmOffset * (1f - weight);
            prop.SetPositionAndRotation(at, orientation);
        }
    }
}
