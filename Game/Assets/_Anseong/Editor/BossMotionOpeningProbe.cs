using System;
using System.Linq;
using Anseong.Skirmish;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        // Replay the film cut using the capture rig as configured. Do not enable
        // its Animator here: that would mask the very failure we want to catch.
        public static void CheckIntroArms()
        {
            var stage=PrepareFoundry(false);
            var view=Object.FindAnyObjectByType<SkirmishView>(FindObjectsInactive.Include);
            var rig=stage.boss.GetComponentInChildren<Animator>(true);
            var joints=new[] {
                HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand
            };
            var parts=joints.Select(rig.GetBoneTransform).ToArray();
            var previous=new Quaternion[parts.Length];
            var travel=new float[parts.Length];
            var peak=new float[parts.Length];
            var settings=SkirmishSettings.BossAct1OnMap();
            settings.singlePlayer=settings.intro=true;
            settings.introVideoSeconds=settings.introVideoCut+1f;
            var session=new SkirmishSession(settings){Solo=true};
            session.SetReady(true,true);
            const float dt=.02f;
            session.Tick(dt);
            for(int i=0;i<4 && session.State.stage!=SceneStage.Entrance;i++)session.SkipStage();
            var aim=new MechInput{aim=Quaternion.Euler(0,settings.mechYaw,0)*Vector3.forward};
            int samples=0;
            for(int i=0;i<settings.IntroVideoTotal/dt+2 && session.State.stage==SceneStage.Entrance;i++)
            {
                session.SetMech(aim);
                session.Tick(dt);
                if(session.State.stage!=SceneStage.Entrance)break;
                float t=session.State.stageTimer-settings.IntroHandoff;
                if(t< -1.4f)continue;
                view.Show(session,Vector3.forward,0f);
                for(int k=0;k<parts.Length;k++)
                {
                    var current=parts[k].rotation;
                    if(t>=0)
                    {
                        float angle=Quaternion.Angle(previous[k],current);
                        travel[k]+=angle;
                        peak[k]=Mathf.Max(peak[k],angle);
                    }
                    previous[k]=current;
                }
                if(t>=0)samples++;
            }
            if(samples<Mathf.FloorToInt((settings.IntroVideoTotal-settings.IntroHandoff)/dt)-1)
                throw new InvalidOperationException("Incomplete cockpit transition");
            for(int k=0;k<parts.Length;k++)
            {
                Debug.Log($"[ArmTest] {joints[k]} samples={samples} total={travel[k]:F1} peak={peak[k]:F1}");
                // The entrance is a held pose followed by a slow release to guard.
                if(!(travel[k]<180f && peak[k]<10f))
                    throw new InvalidOperationException($"Unexpected cockpit rotation on {joints[k]}");
            }
        }
    }
}
