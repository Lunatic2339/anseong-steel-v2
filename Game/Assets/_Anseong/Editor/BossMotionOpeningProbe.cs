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
            CheckOpeningGrip(stage,settings,rig.GetBoneTransform(HumanBodyBones.RightHand));
        }

        static void CheckOpeningGrip(FoundryStage stage, SkirmishSettings settings, Transform wrist)
        {
            var blade=stage.boss.GetComponentsInChildren<Transform>(true).Single(x=>x.name=="Boss sword");
            stage.transform.SetPositionAndRotation(settings.IntroSeat,Quaternion.Euler(0,settings.mechYaw,0));
            var combat=new FoundryRig(stage.library,stage.boss,stage.reference);
            var local=stage.transform.InverseTransformPoint(stage.boss.position);
            var duel=new FoundryDuel(combat.Timing,true);
            duel.StartFromIntro(new Vector2(local.x,local.z));
            combat.FromOpening(stage.transform.rotation*Quaternion.LookRotation(new Vector3(duel.Facing.x,0,duel.Facing.y)));

            // The first sample must reproduce the last film frame exactly. Then
            // follow the wrist through the complete 0.78 s opening blend.
            Vector3 Offset() => Quaternion.Inverse(blade.rotation)*(combat.Grip-wrist.position);
            var last=Offset();
            var before=combat.Grip;
            var axis=Quaternion.Inverse(wrist.rotation)*blade.rotation;
            float jump=0, slide=0, step=0, turn=0, drift=0;
            var initial=last;
            for(int i=0;i<=60;i++)
            {
                if(i>0)duel.Tick(1f/60f,Vector2.zero,false,false);
                combat.Apply(duel,stage.transform,Vector3.zero,stage.transform.position);
                if(i==0)jump=Vector3.Distance(before,combat.Grip);
                var offset=Offset();
                slide=Mathf.Max(slide,Mathf.Abs(offset.z));
                step=Mathf.Max(step,Vector3.Distance(last,offset));
                drift=Mathf.Max(drift,Vector3.Distance(initial,offset));
                turn=Mathf.Max(turn,Quaternion.Angle(axis,Quaternion.Inverse(wrist.rotation)*blade.rotation));
                last=offset;
            }
            Debug.Log($"[GripTest] jump={jump:F5}m slide={slide:F5}m step={step:F5}m drift={drift:F5}m turn={turn:F3}deg");
            if(!(jump<.005f && slide<.01f && step<.01f && drift<.01f && turn<.5f))
                throw new InvalidOperationException("The boss sword moved out of the right hand during the cockpit transition.");
        }
    }
}
