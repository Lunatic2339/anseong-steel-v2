using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        public Transform giant, pilot, blade, pilotHand;
        public Vector3 bladeAxis, bladeEdge, pilotAxis, pilotGrip;
        public AnimationClip[] moves;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] tracks;
        Animator giantRig;
        Transform hip, head, chest, lf, rf, wrist;
        Transform waist, spine, helmet;
        Quaternion waistBind, spineBind;
        Vector3 waistOffset;
        Limb[] legs, arms;
        public float sole;

        // The player model has no humanoid avatar. Keep the original link lengths and
        // solve its four articulated chains from authored world-space targets.
        sealed class Limb
        {
            readonly Transform upper, lower, end;
            readonly float a, b;
            readonly Quaternion u, l, e;
            public Limb(Transform first, Transform second, Transform last)
            {
                upper=first;lower=second;end=last;
                a=(second.position-first.position).magnitude;
                b=(last.position-second.position).magnitude;
                u=first.localRotation;l=second.localRotation;e=last.localRotation;
            }
            public Vector3 Sole=>end.position;
            public void Solve(Vector3 target, Vector3 pole)
            {
                upper.localRotation=u;lower.localRotation=l;end.localRotation=e;
                Quaternion endBind=end.rotation;
                Vector3 line=target-upper.position;
                float distance=Mathf.Clamp(line.magnitude,Mathf.Abs(a-b)+.015f,a+b-.012f);
                var dir=line.normalized;
                float x=(a*a+distance*distance-b*b)/(2*distance);
                var joint=dir*x+Vector3.ProjectOnPlane(pole,dir).normalized*Mathf.Sqrt(Mathf.Max(0,a*a-x*x));
                upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,joint)*upper.rotation;
                lower.rotation=Quaternion.FromToRotation(end.position-lower.position,dir*distance-joint)*lower.rotation;
                end.rotation=endBind;
            }
        }

        void Rig()
        {
            giant.gameObject.SetActive(true);
            pilot.gameObject.SetActive(true);
            giantRig=giant.GetComponentInChildren<Animator>(true);
            giantRig.enabled=true;
            giantRig.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            giantRig.applyRootMotion=false;
            graph=PlayableGraph.Create("Opening · manual motion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer=AnimationMixerPlayable.Create(graph,moves.Length);
            var output=AnimationPlayableOutput.Create(graph,"Body",giantRig);
            output.SetSourcePlayable(mixer);
            tracks=new AnimationClipPlayable[moves.Length];
            for(int i=0;i<moves.Length;i++)
            {
                tracks[i]=AnimationClipPlayable.Create(graph,moves[i]);
                tracks[i].SetApplyFootIK(false);
                tracks[i].SetSpeed(0);
                graph.Connect(tracks[i],0,mixer,i);
            }
            graph.Play();
            Transform Bone(HumanBodyBones id)=>giantRig.GetBoneTransform(id);
            hip=Bone(HumanBodyBones.Hips);head=Bone(HumanBodyBones.Head);
            chest=Bone(HumanBodyBones.Chest);
            lf=Bone(HumanBodyBones.LeftFoot);rf=Bone(HumanBodyBones.RightFoot);
            wrist=Bone(HumanBodyBones.RightHand);
            Sample(3,.25f);
            if(sole<=0f)sole=Mathf.Min(lf.position.y,rf.position.y)-giant.position.y;
            var parts=pilot.GetComponentsInChildren<Transform>(true);
            Transform Part(string name)=>System.Array.Find(parts,p=>p.name=="mixamorig:"+name);
            waist=Part("Hips");spine=Part("Spine");helmet=Part("Head");
            waistOffset=pilot.InverseTransformPoint(waist.position);
            spineBind=spine.localRotation;waistBind=waist.localRotation;
            arms=new Limb[2];legs=new Limb[2];
            for(int i=0;i<2;i++)
            {
                string side=i==0?"Left":"Right";
                legs[i]=new Limb(Part(side+"UpLeg"),Part(side+"Leg"),Part(side+"Foot"));
                arms[i]=new Limb(Part(side+"Arm"),Part(side+"ForeArm"),Part(side+"Hand"));
            }
        }

        void Sample(int a,float t,int b=-1,float v=0,float mix=0)
        {
            for(int i=0;i<moves.Length;i++)mixer.SetInputWeight(i,i==a?1-mix:i==b?mix:0);
            tracks[a].SetTime(Mathf.Clamp01(t)*moves[a].length);
            if(b>=0)tracks[b].SetTime(Mathf.Clamp01(v)*moves[b].length);
            graph.Evaluate(0);
        }

        static float Loop(float t)=>Mathf.Repeat(t,1);
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static float S(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        static readonly Vector3 Strike=V(108,26,632);
        Vector3 BossPose(float t)
        {
            float x=284, z=657, yaw=270;
            float walk=Mathf.Max(0,(t-10.18f)/3.58f);
            float run=Loop((t-13.55f)/1.42f+.2f);
            float idle=Loop(.28f+(t-18.25f)/4.5f);
            if(t<10.18f)Sample(0,Mathf.InverseLerp(7.4f,10.18f,t));
            else if(t<13.92f)Sample(1,Loop(walk),2,run,S(13.42f,13.92f,t));
            else if(t<18.32f)Sample(2,run,3,idle,S(17.44f,18.32f,t));
            else if(t<21.55f)Sample(3,idle);
            else if(t<28.25f)
            {
                float mix=S(21.55f,22.4f,t)*(1-S(26.4f,28.25f,t));
                Sample(3,idle,4,Mathf.InverseLerp(21.5f,28.15f,t),mix);
            }
            else if(t<49)Sample(3,idle);
            else Sample(3,idle,5,.12f+.56f*Mathf.InverseLerp(49.15f,54.8f,t),S(49.1f,50.65f,t)*(1-S(53.46f,54.65f,t)));
            if(t<49)
            {
                float step=Mathf.Clamp01(walk);
                float rush=Mathf.Clamp01((t-13.76f)/4.52f);
                float advance=1.5f*rush-.5f*rush*rush*rush;
                x-=33*step+91*advance; z-=18*advance;
                yaw-=11*S(12.7f,14.3f,t);
            }
            else
            {
                x=131-7*S(49.1f,50.7f,t)+6*S(53.35f,54.35f,t);
                z=632;
            }
            giant.SetPositionAndRotation(V(x,0,z),Quaternion.Euler(0,yaw,0));
            var body=giantRig.transform;
            var floor=Mathf.Min(lf.position.y,rf.position.y);
            var target=giant.position-hip.position;
            target.y=sole-floor+2.15f*S(10.2f,11.55f,t)*(1-S(11.6f,12.8f,t));
            body.position+=target;
            float roar=S(21.6f,22.85f,t)*(1-S(24.8f,27.4f,t));
            float recoil=S(53.36f,53.93f,t)*(1-S(53.93f,55.6f,t));
            chest.rotation=Quaternion.AngleAxis(-9*roar-16*recoil,giant.right)*chest.rotation;
            head.rotation=Quaternion.AngleAxis(-12*roar+2*Mathf.Sin(t*4),giant.right)*head.rotation;
            float bind=S(49.93f,50.68f,t)*(1-S(53.36f,53.85f,t));
            Vector3 axis=wrist.TransformDirection(bladeAxis).normalized;
            if(t>=49)
            {
                Vector3 aim=V(-.23f,1,.12f);
                aim=Vector3.Slerp(aim,(Strike-wrist.position).normalized,bind);
                aim=Vector3.Slerp(aim,V(.38f,1,.22f),recoil);
                axis=aim.normalized;
            }
            blade.SetPositionAndRotation(wrist.position+axis*13,Quaternion.LookRotation(axis,wrist.TransformDirection(bladeEdge)));
            return head.position;
        }

        void PlayerPose(float t)
        {
            bool clash=t>=49.15f;
            float gait=Mathf.Clamp01((t-43.48f)/5.65f)*3;
            float bind=S(49.8f,50.68f,t)*(1-S(53.36f,53.86f,t));
            float back=S(53.36f,54.18f,t);
            float angle=Mathf.PI*gait;
            float load=bind*(.6f*Mathf.Sin(6.2f*t)+.13f*Mathf.Sin(41*t));
            float stride=6.6f;
            float forward=clash?89+6*S(49.18f,50.68f,t)-6*back+load*.64f:0;
            float phase=clash?0:Mathf.Sin(angle);
            pilot.SetPositionAndRotation(clash?V(forward,0,632):V(0,0,-11+gait*stride),Quaternion.Euler(0,clash?90:0,0));
            waist.position=pilot.TransformPoint(waistOffset+V(.7f*phase,-1.1f+.75f*Mathf.Abs(phase)-bind*.55f,.55f*bind));
            waist.localRotation=waistBind;spine.localRotation=spineBind;
            waist.rotation=Quaternion.AngleAxis(4*phase-7*bind,pilot.up)*waist.rotation;
            spine.rotation=Quaternion.AngleAxis(7*bind-8*back+2*phase,pilot.right)*spine.rotation;
            for(int i=0;i<2;i++)
            {
                float side=i*2-1;
                float step=gait;
                if(!clash)
                    for(int n=0;n<3;n++)
                    {
                        float a=Mathf.Clamp01(gait-n);
                        if(n%2==i)step-=(a-S(0,1,a)*(n==0?1:2));
                        else step-=a;
                    }
                float start=clash?side*3.5f:stride*(step-gait);
                float up=clash?0:Mathf.Max(0,-side*phase)*3.9f;
                legs[i].Solve(pilot.TransformPoint(V(side*4.8f,4.9f+up,-2.38f+start)),pilot.forward+pilot.right*side*.12f);
            }
            Vector3 hand=V(5.1f,22.6f+.65f*phase,5.65f);
            if(clash)hand=Vector3.Lerp(V(6,21,5.2f),V(3,24+load,7.8f),bind)+V(3,5,-3)*back;
            arms[1].Solve(pilot.TransformPoint(hand),pilot.right-pilot.up);
            arms[0].Solve(pilot.TransformPoint(V(-7+2*bind,19.9f+3.8f*bind,2-2*phase+3*bind)),-pilot.right-pilot.up);
            Vector3 to=pilot.TransformDirection(V(-.25f,.87f,.41f));
            if(clash)to=Vector3.Slerp(pilot.TransformDirection(V(-.21f,-.28f,1)),(Strike-pilotHand.TransformPoint(pilotGrip)).normalized,bind);
            if(clash)to=Vector3.Slerp(to,pilot.TransformDirection(V(-.33f,1,-.58f)),back);
            pilotHand.rotation=Quaternion.FromToRotation(pilotHand.TransformDirection(pilotAxis),to)*pilotHand.rotation;
            if(bind>=.999f)
            {
                Vector3 toward=Strike-pilotHand.TransformPoint(pilotGrip);
                pilotHand.rotation=Quaternion.FromToRotation(pilotHand.TransformDirection(pilotAxis),toward)*pilotHand.rotation;
            }
        }
    }
}
