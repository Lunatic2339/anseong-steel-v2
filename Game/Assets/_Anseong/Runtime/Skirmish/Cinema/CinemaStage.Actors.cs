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
        Limb[] legs, arms, bossLegs;
        readonly Quaternion[] planted=new Quaternion[2];
        Quaternion neutralGrip;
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
            public void Plant(Vector3 point,Vector3 pole,Quaternion flat,float blend)
            {
                // Some rigs have extra transforms between the knee and foot.
                // Blend the same bones we solve, including the upper thigh.
                Quaternion beforeUpper=upper.localRotation,beforeLower=lower.localRotation,at=end.rotation;
                Solve(point,pole,.88f);
                upper.localRotation=Quaternion.Slerp(beforeUpper,upper.localRotation,blend);
                lower.localRotation=Quaternion.Slerp(beforeLower,lower.localRotation,blend);
                end.rotation=Quaternion.Slerp(at,flat,blend);
            }
            public void Solve(Vector3 target, Vector3 pole,float soft=.55f)
            {
                upper.localRotation=u;lower.localRotation=l;end.localRotation=e;
                Quaternion endBind=end.rotation;
                Vector3 line=target-upper.position;
                float distance=Mathf.Max(line.magnitude,Mathf.Abs(a-b)+.015f);
                float reach=a+b-.012f;
                if(distance>reach-soft)
                    distance=reach-soft*Mathf.Exp(-(distance-reach+soft)/soft);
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
            neutralGrip=Quaternion.Inverse(giant.rotation)*wrist.rotation;
            bossLegs=new[]{
                new Limb(Bone(HumanBodyBones.LeftUpperLeg),Bone(HumanBodyBones.LeftLowerLeg),lf),
                new Limb(Bone(HumanBodyBones.RightUpperLeg),Bone(HumanBodyBones.RightLowerLeg),rf)};
            planted[0]=Quaternion.Inverse(giant.rotation)*lf.rotation;
            planted[1]=Quaternion.Inverse(giant.rotation)*rf.rotation;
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
            if(t<10.72f)Sample(0,S(7.3f,10.28f,t),1,Loop(walk),S(9.65f,10.72f,t));
            else if(t<14.13f)Sample(1,Loop(walk),2,run,S(13.25f,14.13f,t));
            else if(t<18.32f)Sample(2,run,3,idle,S(17.23f,18.32f,t));
            else if(t<21.55f)Sample(3,idle);
            else if(t<28.25f)
            {
                float mix=S(21.55f,22.4f,t)*(1-S(26.4f,28.25f,t));
                Sample(3,idle,4,Mathf.InverseLerp(21.5f,28.15f,t),.62f*mix);
            }
            else if(t<49)Sample(3,idle);
            else Sample(3,idle,5,.12f+.56f*Mathf.InverseLerp(49.15f,54.8f,t),S(49.1f,50.65f,t)*(1-S(53.46f,54.65f,t)));
            if(t<49)
            {
                float step=(Ramp(t-10.18f,.45f)-Ramp(t-13.76f,.42f))/3.58f;
                float rush=Mathf.Clamp01(Ramp(t-13.76f,.42f)/4.52f);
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
            float height=hip.position.y+sole-floor;
            target.y=BodyHeight(t,height)-hip.position.y;
            body.position+=target;
            GroundLegs(t);
            float roar=S(21.6f,22.85f,t)*(1-S(24.8f,27.4f,t));
            float recoil=S(53.36f,53.93f,t)*(1-S(53.93f,55.6f,t));
            chest.rotation=Quaternion.AngleAxis(-9*roar-16*recoil,giant.right)*chest.rotation;
            head.rotation=Quaternion.AngleAxis(-12*roar+2*Mathf.Sin(t*4),giant.right)*head.rotation;
            // The roar clip was recorded empty-handed. Keep the loaded wrist
            // close to its resting orientation while the shoulders open.
            float brace=S(21.13f,22.22f,t)*(1-S(26.5f,28.4f,t));
            wrist.rotation=Quaternion.Slerp(wrist.rotation,giant.rotation*neutralGrip,.93f*brace);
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

        // Integral of a linear speed ramp, continuous at both ends.
        static float Ramp(float t,float half)
        {
            if(t<=-half)return 0;
            return t>=half?t:(t+half)*(t+half)/(4*half);
        }

        static float BodyHeight(float t,float raw)
        {
            if(t<9.2f || t>=28.4f || (t>=19f && t<=21.3f))return raw;
            // Do not snap the entire torso to the lower ankle when support changes.
            float walk=19.92f+.31f*Mathf.Cos(3.51f*(t-10.39f))
                +1.08f*S(10.25f,11.38f,t)*(1-S(11.8f,12.88f,t));
            float run=19.16f-.44f*Mathf.Cos(8.85f*(t-14.24f));
            float h=Mathf.Lerp(walk,run,S(13,13.95f,t));
            h=Mathf.Lerp(h,20.73f,S(17.2f,18.37f,t));
            if(t>21.3f)
            {
                float roar=20.73f-1.56f*S(21.6f,22.32f,t)+1.08f*S(22.32f,23.05f,t)
                    -2.04f*S(23.03f,23.82f,t)+2.52f*S(25.75f,28.17f,t);
                return Mathf.Lerp(raw,roar,S(21.3f,21.7f,t)*(1-S(27.9f,28.4f,t)));
            }
            return Mathf.Lerp(raw,h,S(9.2f,10.13f,t)*(1-S(18.37f,19,t)));
        }

        readonly struct Step
        {
            public readonly float lift,land,arc;
            public readonly Vector3 mark;
            public Step(float lift,float land,float x,float z,float arc,float rise=0)
            {this.lift=lift;this.land=land;this.arc=arc;mark=V(x,rise,z);}
        }
        // Planted feet stay in yard coordinates even when the torso decelerates.
        static readonly Step[] LeftMarks={
            new Step(0,0,275.5f,655,0),new Step(9.96f,11.18f,264,653.6f,2.65f,1.3f),
            new Step(12.53f,13.73f,247.1f,651,3.1f),
            new Step(14.09f,14.9f,209,644,5.5f),new Step(15.51f,16.32f,175,637,5.3f),
            new Step(16.93f,17.76f,156.1f,632.2f,4),
            new Step(22.24f,23.59f,151.65f,632,5.44f),new Step(26.48f,27.94f,156.1f,632.2f,1.8f)};
        static readonly Step[] RightMarks={
            new Step(0,0,285.7f,662,0),new Step(11.32f,12.92f,251.6f,661.8f,4.12f),
            new Step(13.37f,14.19f,230.4f,657.4f,5.1f),new Step(14.8f,15.61f,190.4f,650,5.6f),
            new Step(16.22f,17.03f,163.4f,645.5f,5.1f),new Step(17.7f,18.32f,162.2f,645.8f,1.13f)};
        static readonly Step[] ClashLeft={
            new Step(0,0,125.8f,626,0),new Step(49.16f,50.06f,117.9f,624.3f,1.8f),
            new Step(53.81f,54.51f,124.65f,626,1.35f)};
        static readonly Step[] ClashRight={
            new Step(0,0,134.45f,638.3f,0),new Step(49.89f,50.61f,128.3f,639.8f,1.52f),
            new Step(53.37f,53.89f,133.4f,638.3f,1.25f)};

        static float Arch(float u)=>16*u*u*(1-u)*(1-u);
        void GroundLegs(float t)
        {
            bool clash=t>=49.15f;
            float blend=clash?1:S(9.59f,10.35f,t)*(1-S(27.95f,28.52f,t));
            if(blend<=0)return;
            for(int i=0;i<2;i++)
            {
                var marks=clash?(i==0?ClashLeft:ClashRight):(i==0?LeftMarks:RightMarks);
                var point=marks[0].mark;
                for(int j=1;j<marks.Length;j++)
                {
                    var step=marks[j];
                    if(t<step.lift)break;
                    float u=Mathf.InverseLerp(step.lift,step.land,t);
                    point=Vector3.Lerp(point,step.mark,S(0,1,u))+Vector3.up*(step.arc*Arch(u));
                }
                point.y+=sole;
                bossLegs[i].Plant(point,giant.forward+giant.right*((2*i-1)*.22f),giant.rotation*planted[i],blend);
            }
        }

        void PlayerPose(float t)
        {
            bool clash=t>=49.15f;
            float gait=(Ramp(t-43.61f,.32f)-Ramp(t-48.84f,.29f))*3/5.23f;
            float bind=S(49.8f,50.68f,t)*(1-S(53.36f,53.86f,t));
            float back=S(53.36f,54.18f,t);
            float angle=Mathf.PI*gait;
            float load=bind*(.38f*Mathf.Sin(4.2f*t)+.11f*Mathf.Sin(7.3f*t));
            float stride=6.1f;
            float forward=clash?89+6*S(49.18f,50.68f,t)-6*back+load*.64f:0;
            float phase=clash?0:Mathf.Sin(angle);
            pilot.SetPositionAndRotation(clash?V(forward,0,632):V(0,0,-11+gait*stride),Quaternion.Euler(0,clash?90:0,0));
            waist.position=pilot.TransformPoint(waistOffset+V(.56f*phase,-1.1f+.49f*phase*phase-bind*.55f,.55f*bind));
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
                float up=clash?0:Mathf.Pow(Mathf.Max(0,-side*phase),2)*3.1f;
                if(clash)
                {
                    float front=Mathf.InverseLerp(i==0?49.77f:49.18f,i==0?50.64f:49.97f,t);
                    float retreat=Mathf.InverseLerp(i==0?53.30f:53.7f,i==0?53.78f:54.24f,t);
                    start+=89+6*(S(0,1,front)-S(0,1,retreat))-forward;
                    up=1.16f*(Arch(front)+Arch(retreat));
                }
                legs[i].Solve(pilot.TransformPoint(V(side*4.8f,4.9f+up,-2.38f+start)),pilot.forward+pilot.right*side*.12f,1.42f);
            }
            Vector3 hand=V(5.1f,22.6f+.65f*phase,5.65f);
            if(clash)hand=Vector3.Lerp(V(6,21,5.2f),V(3,24+load,7.8f),bind)+V(.5f,2.2f,2.25f)*back;
            arms[1].Solve(pilot.TransformPoint(hand),pilot.right-pilot.up);
            arms[0].Solve(pilot.TransformPoint(V(-7+2*bind,19.9f+3.8f*bind,2-2*phase+3*bind)),-pilot.right-pilot.up);
            Vector3 to=pilot.TransformDirection(V(-.25f,.87f,.41f));
            if(clash)to=Vector3.Slerp(pilot.TransformDirection(V(-.21f,-.28f,1)),(Strike-pilotHand.TransformPoint(pilotGrip)).normalized,bind);
            if(clash)to=Vector3.Slerp(to,pilot.TransformDirection(V(-.18f,1,.09f)),back);
            pilotHand.rotation=Quaternion.FromToRotation(pilotHand.TransformDirection(pilotAxis),to)*pilotHand.rotation;
            if(bind>0)
            {
                Vector3 toward=Strike-pilotHand.TransformPoint(pilotGrip);
                var correction=Quaternion.FromToRotation(pilotHand.TransformDirection(pilotAxis),toward);
                pilotHand.rotation=Quaternion.Slerp(Quaternion.identity,correction,bind*bind)*pilotHand.rotation;
            }
        }
    }
}
