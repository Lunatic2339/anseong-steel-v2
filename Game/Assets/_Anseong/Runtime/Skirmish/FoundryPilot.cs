using System.Linq;
using UnityEngine;

namespace Anseong.Skirmish
{
    // The cockpit is normally driven by the pilot's hands. Only the forced
    // shots take over the full body. All offsets are relative to the saved pose.
    sealed class FoundryPilot
    {
        readonly Transform robot, hips, spine, head;
        readonly Transform[] joints;
        readonly Quaternion[] rest;
        readonly Vector3 pelvis;
        readonly SkirmishMechArms arms;
        public Transform LeftHand { get; }
        public Transform RightHand => arms.SwordHand;
        readonly Vector3 shoulder;
        readonly float reach;
        Quaternion wrist;
        bool braced, posed;
        Vector3 cutDirection;

        public FoundryPilot(Transform robot,SkirmishMechArms arms,Vector3 shoulder,float reach)
        {
            this.robot=robot;
            this.arms=arms;
            this.shoulder=shoulder;
            this.reach=reach;
            var bones=robot.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name)=>bones.First(x=>x.name=="mixamorig:"+name);
            hips=Bone("Hips"); spine=Bone("Spine"); head=Bone("Head");
            LeftHand=Bone("LeftHand");
            joints=new[]{spine,head,Bone("LeftUpLeg"),Bone("LeftLeg"),Bone("LeftFoot"),
                                   Bone("RightUpLeg"),Bone("RightLeg"),Bone("RightFoot")};
            rest=joints.Select(x=>x.localRotation).ToArray();
            pelvis=hips.localPosition;
        }

        public void Restore()
        {
            if(braced)arms.SwordHand.localRotation=wrist;
            braced=false;
            if(!posed)return;
            for(int i=0;i<joints.Length;i++)joints[i].localRotation=rest[i];
            hips.localPosition=pelvis;
            arms.ClearHands();
            posed=false;
        }

        // Aim each knee forward with the sole fixed and preserve both segment lengths.
        void Plant(int i,Vector3 shift,Vector3 step)
        {
            Transform upper=joints[i],lower=joints[i+1],foot=joints[i+2];
            Vector3 a=upper.position,b=lower.position,c=foot.position;
            var rotation=foot.rotation;
            var target=c-shift+step;
            float l1=(a-b).magnitude,l2=(b-c).magnitude;
            var line=target-a;
            float d=Mathf.Clamp(line.magnitude,Mathf.Abs(l1-l2)+.001f,l1+l2-.001f);
            var axis=line.normalized;
            float run=(l1*l1-l2*l2+d*d)/(2*d);
            var pole=Vector3.ProjectOnPlane(robot.forward+robot.right*(i==2?-.22f:.22f),axis).normalized;
            Vector3 knee=a+axis*run+pole*Mathf.Sqrt(Mathf.Max(0,l1*l1-run*run));
            upper.rotation=Quaternion.FromToRotation(b-a,knee-a)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(foot.position-lower.position,target-lower.position)*lower.rotation;
            foot.rotation=rotation;
        }

        // Carry both elbows back together, then drive the hips just ahead of
        // the fists. Keep the two wrists on one clock through contact and recoil.
        void Finish(FoundryDuel duel)
        {
            float clock=duel.FinishTime;
            float fall=duel.Clip=="fall"?duel.Time:0;
            float Ramp(float t,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float lift=Ramp(clock,0,.43f);
            float load=Ramp(clock,.43f,FoundryDuel.FinishCharge);
            float drive=Ramp(clock,FoundryDuel.FinishCharge-.09f,FoundryDuel.FinishImpact);
            float extend=Ramp(clock,FoundryDuel.FinishCharge,FoundryDuel.FinishImpact);
            float give=Ramp(fall,.03f,.19f);
            float recover=Ramp(fall,.32f,1.41f);
            float lower=Ramp(fall,1.35f,duel.Extended?4.5f:2.45f);
            float down=Ramp(fall,duel.Extended?6:1.4f,duel.Extended?10.7f:4.3f);
            float lean=4*lift-8*load+21*drive-4*give-4*recover+6*down;
            float sink=.54f*lift+.8f*load-.41f*drive-.38f*recover+.34f*down;
            var shift=robot.rotation*new Vector3(0,-sink,-.75f*load+1.54f*drive-.79f*recover);
            hips.position+=shift;
            Plant(2,shift,robot.rotation*new Vector3(-.49f,0,2.7f)*lift);
            Plant(5,shift,robot.rotation*new Vector3(.68f,0,-1.4f)*lift);
            spine.rotation=Quaternion.AngleAxis(lean,robot.right)*
                Quaternion.AngleAxis(-8.5f*drive*(1-recover),robot.up)*spine.rotation;
            head.rotation=Quaternion.AngleAxis(-lean*.61f+down*22,robot.right)*head.rotation;
            var chamber=Vector3.Lerp(new Vector3(.145f,.015f,.79f),new Vector3(.055f,.025f,.65f),load);
            var fist=Vector3.Lerp(chamber,new Vector3(.187f,-.14f,.95f),extend);
            fist+=new Vector3(-.025f,.04f,-.066f)*give;
            fist=Vector3.Lerp(fist,new Vector3(.11f,-.21f,.64f),recover);
            var left=Vector3.Lerp(new Vector3(.16f,-.74f,.04f),fist,lift);
            var right=Vector3.Lerp(new Vector3(-.05f,-.35f,.6f),new Vector3(-fist.x,fist.y,fist.z),lift);
            left=Vector3.Lerp(left,new Vector3(.13f,-.67f-down*.15f,.18f),lower);
            right=Vector3.Lerp(right,new Vector3(.08f,-.82f,.14f),lower);
            Hands(left,right);
        }

        public void Pose(FoundryDuel duel,FoundryDuel.Timing beats)
        {
            posed=true;
            if(duel.FinishTime>=0){Finish(duel);return;}
            float t=duel.Time,age=duel.ReleaseAge;
            float Smooth(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float After(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,age));
            float lockIn=Smooth(beats.clash-1.54f,beats.clash-.06f);
            float strain=Smooth(beats.clash,beats.clash+.18f)*
                (.6f+.24f*Mathf.Cos((t-beats.clash)*4.4f)+.18f*duel.Crush);
            float recoil=After(0,.18f)*(1-After(.18f,.81f));
            float recoverAt=duel.ReleaseDuration;
            float skid=After(.19f,.78f)*(1-After(recoverAt-.95f,recoverAt-.03f));
            float release=After(0,.34f);
            float hold=lockIn*(1-release);
            float sink=.55f+hold*(.96f+strain)+2.18f*skid;
            float lean=6+hold*(6+6*strain)-20*recoil+13*skid;
            var shift=robot.rotation*new Vector3(-.54f*hold,-sink,-.46f*hold-1.12f*skid);
            hips.position+=shift;
            float step=Mathf.Clamp01(.35f+.65f*(hold+skid));
            Plant(2,shift,robot.rotation*new Vector3(-.49f,0,2.7f)*step);
            Plant(5,shift,robot.rotation*new Vector3(.68f,0,-1.4f)*step);
            spine.rotation=Quaternion.AngleAxis(lean,robot.right)*Quaternion.AngleAxis(-10*hold+15*recoil,robot.up)*spine.rotation;
            head.rotation=Quaternion.AngleAxis(-lean*.61f+skid*8,robot.right)*head.rotation;

            var left=new Vector3(.13f,-.67f,.18f);
            var right=new Vector3(-.10f,-.36f,.55f);
            // Close the elbows on the bind. The shield arm braces the sword wrist.
            left=Vector3.Lerp(left,new Vector3(.52f,-.16f-.11f*strain,.68f),lockIn);
            right=Vector3.Lerp(right,new Vector3(-.21f,-.18f-.13f*strain,.71f),lockIn);
            right=Vector3.Lerp(right,new Vector3(.37f,.36f,.64f),recoil);
            left=Vector3.Lerp(left,new Vector3(-.33f,.10f,.62f),recoil);
            var recover=After(.22f,.77f);
            left=Vector3.Lerp(left,new Vector3(.28f,-.21f,.67f),recover);
            right=Vector3.Lerp(right,new Vector3(.21f,-.58f,.27f),recover);
            right=Vector3.Lerp(right,new Vector3(-.17f,-.13f,.54f),After(1.64f,recoverAt-.16f));
            Hands(left,right);
        }

        void Hands(Vector3 left,Vector3 right)
        {
            // Authored arm lengths are already in the model's frame. Keep the
            // pilot's calibration for the next live sample, without remapping this pose.
            arms.SetHands(Vector3.zero,Quaternion.identity,
                new Vector3(-shoulder.x,shoulder.y,shoulder.z)+left*reach,shoulder+right*reach,scripted:true);
        }

        // 벽으로 밀려나는 보스와 검이 시야 한가운데서 겹치지 않게 한 뒤 맞대기 전에 복귀한다.
        public void ClearFlightView(float t,float clash)
        {
            float lower=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.37f,t))
                       * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(clash-2.1f,clash-1.15f,t)));
            if(lower<=0 || !arms.RightFist(out _,out var axis,out _,out _))return;
            var hand=arms.SwordHand;
            wrist=hand.localRotation;
            braced=true;
            var clear=robot.rotation * new Vector3(.73f,-.55f,.53f);
            hand.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(axis,clear),lower)*hand.rotation;
        }

        public Vector3 Bind(FoundryDuel duel,FoundryDuel.Timing beats,FoundryRig rig,out Vector3 direction)
        {
            float age=duel.ReleaseAge;
            float brace=Mathf.SmoothStep(0,1,Mathf.InverseLerp(beats.clash-1.05f,beats.clash-.03f,duel.Time));
            float leave=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.68f,age));
            var contact=rig.BindEdge(duel.Crush);
            direction=robot.forward;
            if(brace<=0 || leave>=1 || !arms.RightFist(out var grip,out var axis,out _,out _))return contact;
            var hand=arms.SwordHand;
            wrist=hand.localRotation;
            braced=true;
            Quaternion start=hand.rotation;
            if(age<=0 || cutDirection.sqrMagnitude<.1f)
            {
                // Keep the white mesh on the cockpit side of the ridge. Offset
                // its centreline by the measured half-width along the common
                // normal. Sparks still originate on the surface, not the axis.
                var lead=robot.position+robot.rotation*new Vector3(.3f,33,12);
                float meet=Mathf.SmoothStep(0,1,Mathf.InverseLerp(beats.clash-.10f,beats.clash,duel.Time));
                float clearance=Mathf.Lerp(.71f,.65f,duel.Crush);
                for(int k=0;k<5;k++)
                {
                    var normal=Vector3.Cross(rig.Tip-rig.Grip,contact-grip).normalized;
                    var target=Vector3.Lerp(lead,contact+normal*clearance,meet);
                    hand.rotation=Quaternion.FromToRotation(axis,target-grip)*hand.rotation;
                    arms.RightFist(out grip,out axis,out _,out _);
                }
                cutDirection=Quaternion.Inverse(robot.rotation)*axis;
            }
            else
            {
                var kick=Quaternion.AngleAxis(-42*Mathf.Clamp01(age/.2f),robot.right);
                hand.rotation=Quaternion.FromToRotation(axis,kick*robot.rotation*cutDirection)*hand.rotation;
            }
            hand.rotation=Quaternion.Slerp(start,hand.rotation,brace*(1-leave));
            arms.RightFist(out _,out direction,out _,out _);
            return contact;
        }
    }
}
