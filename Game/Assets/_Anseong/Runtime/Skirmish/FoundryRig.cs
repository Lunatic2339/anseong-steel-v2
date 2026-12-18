using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Anseong.Skirmish
{
    // The new performance uses samples of the project's original 145-bone model.
    // Apply parents first. The FBX compensation nodes stay in their bind pose.
    public sealed class FoundryRig
    {
        readonly Transform root, blade, barrel;
        const float BladePivotOffset = 13f;
        const int RightWrist = 42; // hand_r_041 in AS02
        readonly Transform[] bones;
        readonly Quaternion[] bind;
        readonly Dictionary<string, Take> clips = new Dictionary<string, Take>();
        readonly Joint[] shown, previous;
        const float scale = 35f / 2.537f;
        // Same right palm contact as Tools/boss_motion/bake.py, in Unity blade axes.
        internal static readonly Vector3 PalmOffset = new Vector3(.073f,.16f,0f)*scale;
        int serial = -1;
        bool hasPose;
        float blendLength;
        bool backwards;
        readonly int[] thighs=new int[2];
        readonly Vector3[] startFeet=new Vector3[2];
        public void Reset() { hasPose=false; serial=-1; }

        // Seed the first blend with the live, already posed character in the last
        // cockpit frame. Use the same basis and sole offset as Apply below.
        public void FromOpening(Quaternion facing)
        {
            Quaternion inverse=Quaternion.Inverse(facing);
            for(int n=0;n<shown.Length;n++)
            {
                Transform part=n<bones.Length?bones[n]:n==bones.Length?blade:barrel;
                // The model pivot is halfway along the blade. The pose library
                // stores the grip, so undo the pivot translation applied by Apply.
                var anchor=part==blade ? Grip : part.position;
                shown[n]=new Joint(inverse*(anchor-root.position)/scale-Vector3.up*.024f,
                                   inverse*part.rotation);
            }
            hasPose=true;
        }

        struct Joint
        {
            public Vector3 p;
            public Quaternion q;
            public Joint(Vector3 p, Quaternion q) { this.p = p; this.q = q; }
            public static Joint Mix(Joint a, Joint b, float t) =>
                new Joint(Vector3.Lerp(a.p,b.p,t),Quaternion.Slerp(a.q,b.q,t));
        }

        sealed class Take
        {
            public FoundryDuel.Timing timing;
            public float drop;
            public Joint[][] frames;
            public Joint Sample(float t, int n)
            {
                float f = Mathf.Clamp(t*60,0,frames.Length-1);
                int i = (int)f;
                return i == frames.Length-1 ? frames[i][n] :
                    Joint.Mix(frames[i][n],frames[i+1][n],f-i);
            }
        }

        public FoundryDuel.Timing Timing(string name) => clips[name].timing;
        static Vector3 ReadVector(BinaryReader r, float divisor)
        {
            float x = r.ReadInt16()/divisor, y = r.ReadInt16()/divisor, z = r.ReadInt16()/divisor;
            return new Vector3(-x, z, -y);
        }

        public FoundryRig(TextAsset library, Transform model, Transform reference)
        {
            root = model;
            var hierarchy = model.GetComponentsInChildren<Transform>(true).GroupBy(x=>x.name).ToDictionary(x=>x.Key,x=>x.First());
            var rest = reference.GetComponentsInChildren<Transform>(true).GroupBy(x=>x.name).ToDictionary(x=>x.Key,x=>x.First());
            blade = hierarchy["Boss sword"];
            barrel = hierarchy["Boss cannon"];
            root.gameObject.SetActive(true);
            blade.gameObject.SetActive(true);
            barrel.gameObject.SetActive(true);
            var animator = root.GetComponentInChildren<Animator>(true);
            animator.enabled = false;
            foreach(var part in new[] { blade,barrel,animator.transform })
                foreach(var renderer in part.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.enabled = true;
                    if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
                }
            using var file = new MemoryStream(library.bytes);
            using var r = new BinaryReader(file);
            if (new string(r.ReadChars(4)) != "AS02") throw new InvalidDataException("Foundry motion library version");
            int count = r.ReadInt32(), joints = r.ReadInt32();
            bones = new Transform[joints];
            bind = new Quaternion[joints];
            shown = new Joint[joints+2];
            previous = new Joint[shown.Length];
            for (int i=0;i<joints;i++)
            {
                string id = r.ReadString();
                if(id.StartsWith("thigh_stretch_l_",StringComparison.Ordinal))thighs[0]=i;
                if(id.StartsWith("thigh_stretch_r_",StringComparison.Ordinal))thighs[1]=i;
                bones[i] = hierarchy[id];
                bind[i] = rest[id].rotation;
            }
            for (int c=0;c<count;c++)
            {
                string name = r.ReadString();
                int frames = r.ReadInt32(), hits = r.ReadInt32();
                var take = new Take { frames = new Joint[frames][] };
                take.timing.duration = (frames-1)/60f;
                take.timing.hits = new float[hits];
                for(int j=0;j<hits;j++) take.timing.hits[j]=r.ReadSingle();
                take.timing.open=r.ReadSingle();
                take.timing.recover=r.ReadSingle();
                take.timing.wall=r.ReadSingle();
                take.timing.clash=r.ReadSingle();
                take.timing.snap=r.ReadSingle();
                take.drop=r.ReadSingle();
                for(int f=0;f<frames;f++)
                {
                    Joint[] frame = take.frames[f] = new Joint[joints+2];
                    for(int n=0;n<joints;n++)
                    {
                        var p = ReadVector(r,9000f);
                        var a = -ReadVector(r,32760f);
                        frame[n] = new Joint(p,new Quaternion(a.x,a.y,a.z,r.ReadInt16()/32760f).normalized * bind[n]);
                    }
                    for(int n=joints;n<joints+2;n++)
                    {
                        var p = ReadVector(r,9000f);
                        frame[n] = new Joint(p,Quaternion.LookRotation(ReadVector(r,32760f), ReadVector(r,32760f)));
                    }
                }
                clips.Add(name,take);
            }
            if (file.Position != file.Length) throw new InvalidDataException("Trailing pose data");
        }

        public Vector3 Muzzle => barrel.position + barrel.forward*5.3f;
        public Vector3 Origin => root.position;
        public Vector3 Chest => bones[8].position;
        public Quaternion ChestRotation => bones[8].rotation;
        public Vector3 Head => bones[11].position;
        public Vector3 Grip => blade.position - blade.forward*BladePivotOffset;
        public Vector3 Exhaust(int sign)
        {
            var torso=bones[8].rotation*Quaternion.Inverse(bind[8]);
            return Chest+torso*new Vector3(sign*5.05f,3.6f,-5.24f);
        }
        public Vector3 Right => root.right;
        public Vector3 Forward => root.forward;
        public Vector3 Tip => blade.position + blade.forward*12;

        // Outer ridge of this model, sampled between 14 and 17 along the mesh.
        // Follow the animated roll as well as the translation of the prop.
        public Vector3 BindEdge(float crush) => Grip + blade.forward*Mathf.Lerp(17f,14.5f,crush)
            + blade.right*.55f - blade.up*2.36f;

        // Keep the supporting boot fixed as the root turns and advances. The
        // baked bend plane determines which way the knee flexes; rotate both
        // twist helpers with each segment so the armour follows the solved leg.
        void Land(int leg, Vector3 target)
        {
            int i=thighs[leg];
            Vector3 hip=shown[i].p, knee=shown[i+1].p, foot=shown[i+2].p;
            float upper=(knee-hip).magnitude, lower=(foot-knee).magnitude;
            Vector3 line=target-hip;
            float length=line.magnitude;
            if(length<.01f||length>upper+lower-.001f)return;
            Vector3 axis=line/length;
            Vector3 pole=Vector3.ProjectOnPlane(knee-hip,(foot-hip).normalized);
            float along=(upper*upper-lower*lower+length*length)/(2*length);
            Vector3 bend=hip+axis*along+Vector3.ProjectOnPlane(pole,axis).normalized*
                Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            var a=Quaternion.FromToRotation(knee-hip,bend-hip);
            var b=Quaternion.FromToRotation(foot-knee,target-bend);
            void Move(int index,Vector3 src,Vector3 dst,Quaternion turn)
            {
                var joint=shown[index];
                shown[index]=new Joint(dst+turn*(joint.p-src),turn*joint.q);
            }
            Move(i,hip,hip,a);
            Move(i+1,knee,bend,b);
            Move(i+2,foot,target,Quaternion.identity);
            Move(i+3,foot,target,Quaternion.identity);
            Move(i+4,knee,bend,b);
            Move(i+5,knee,bend,b);
            Move(i+6,hip,hip,a);
            Move(i+7,hip,hip,a);
        }

        // A missed guard keeps the last strike's compression, then feeds into
        // the moving reset after the opening. Both sample clocks run forward.
        readonly struct FollowThrough
        {
            public readonly float pressure, reset, transfer, foot;

            public FollowThrough(string id, FoundryDuel.Timing timing, float hit, float time)
            {
                float age=time-hit;
                // Last authored contact keys before recoil, in the 30 Hz source.
                pressure=Mathf.Min(time,hit+(id=="cross"?2f:3f)/30f);
                float start=timing.recover+.16f;
                reset=Mathf.Lerp(start,timing.duration,Mathf.InverseLerp(hit,timing.duration,time));
                transfer=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.06f,1.24f,age));
                // Each step, including the landing, is complete by the opening.
                foot=Mathf.Lerp(hit,timing.open,Mathf.InverseLerp(.15f,1.16f,age));
            }
        }

        Joint Release(Take take, FollowThrough path, int n)
        {
            if(path.transfer>=1) return take.Sample(path.reset,n);
            var a=take.Sample(path.pressure,n);
            if(path.transfer<=0) return a;
            var b=take.Sample(path.reset,n);
            var joint=Joint.Mix(a,b,path.transfer);
            // Packed transforms are absolute. Rebuild each moving arm in parent
            // space so the elbow arc doesn't shorten the forearm or fold the glove.
            // Each segment is followed by two twist joints, then the next segment.
            const int leftArm=13, rightArm=36;
            if((n>leftArm && n<rightArm-1) || (n>rightArm && n<thighs[0]))
            {
                int arm=n<rightArm?leftArm:rightArm;
                int parent=arm+(n<=arm+3?0:n<=arm+6?3:6);
                var p=take.Sample(path.pressure,parent);
                var q=take.Sample(path.reset,parent);
                Vector3 local=Vector3.Lerp(Quaternion.Inverse(p.q)*(a.p-p.p),
                    Quaternion.Inverse(q.q)*(b.p-q.p),path.transfer);
                joint.p=shown[parent].p+shown[parent].q*local;
            }
            if(n>=bones.Length)
            {
                int wrist=(n==bones.Length?rightArm:leftArm)+6;
                Vector3 first=Quaternion.Inverse(a.q)*(a.p-take.Sample(path.pressure,wrist).p);
                Vector3 last=Quaternion.Inverse(b.q)*(b.p-take.Sample(path.reset,wrist).p);
                joint.p=shown[wrist].p+joint.q*Vector3.Lerp(first,last,path.transfer);
            }
            return joint;
        }

        public void Apply(FoundryDuel d, Transform arena, Vector3 pursuitOffset, Vector3 player)
        {
            string id=d.Take;
            if (serial!=d.Serial)
            {
                Array.Copy(shown,previous,shown.Length);
                serial=d.Serial;
                blendLength=d.Clip=="arrival" && hasPose?.78f:d.Countered?.12f:id=="walk"?.24f:id=="ready"?.36f:.28f;
                backwards=Vector2.Dot(d.Facing,d.WalkDirection)<0;
                if(id=="walk" && hasPose)
                {
                    for(int i=0;i<2;i++)startFeet[i]=root.position+root.rotation*previous[thighs[i]+2].p*scale;
                }
            }
            float t=d.Time;
            var take=clips[id];
            if(d.Finishing)
            {
                // Carry the opening into the forward slump while the pilot winds up.
                float u=Mathf.SmoothStep(0,1,Mathf.Clamp01(d.FinishTime/FoundryDuel.FinishCharge));
                t=Mathf.Lerp(t,134f/30f,u);
            }
            Take lateral=null;
            float sideways=0;
            float lift=d.FlightHeight;
            float landing=0,steps=0;
            var facing=d.Facing;
            if(id=="walk")
            {
                var local=d.WalkDirection;
                var towards=backwards?-local:local;
                float turn=Mathf.SmoothStep(0,1,Mathf.Min(d.Time,d.WalkRemaining)/.36f);
                facing=Vector2.Lerp(facing,towards,.73f*turn).normalized;
                var forward=Vector2.Dot(local,facing);
                float right=local.x*(-facing.y)+local.y*facing.x;
                sideways=Mathf.Abs(right)/(Mathf.Abs(forward)+Mathf.Abs(right)+.0001f);
                take=clips[forward>=0?"walk":"back"];
                lateral=clips[right>=0?"right":"left"];
                // End on double support, even when the player changes the approach distance.
                steps=d.WalkCycles;
                t=Mathf.Repeat(steps+(backwards?.5f:0),1)*take.timing.duration;
            }
            if(d.Inbound)landing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.05f,1.72f,t));
            var position=arena.TransformPoint(d.Boss.x,lift,d.Boss.y)+pursuitOffset;
            var rotation=arena.rotation*Quaternion.LookRotation(new Vector3(facing.x,0,facing.y));
            if(pursuitOffset.sqrMagnitude>.001f)
                rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(player-position, Vector3.up));
            if(d.Clip=="break")
            {
                // Bring the flat across the pilot's left side. The point clears
                // the shoulder while the middle of the two blades stays in view.
                float meet=Mathf.SmoothStep(0,1,Mathf.InverseLerp(take.timing.clash-.91f,take.timing.clash,t));
                float leave=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.95f,d.ReleaseAge));
                rotation*=Quaternion.Euler(0,(8.5f+3*d.Crush)*meet*(1-leave),0);
            }
            root.SetPositionAndRotation(position,rotation);
            // A failed sequence keeps its follow-through and skips the deflected arc and the opening.
            var hits=take.timing.hits;
            bool through=d.GuardFailed && hits.Length>0 && t>=hits[hits.Length-1];
            var path=through?new FollowThrough(id,take.timing,hits[hits.Length-1],t):default;
            float blend=hasPose?Mathf.SmoothStep(0,1,d.Time/blendLength):1;
            // 재돌진 중에는 발을 번갈아 딛지 않고, 검이 맞물리기 직전에 두 발을 내린다.
            float thrust=d.ReturnThrust;
            Vector3 targetWrist=default;
            for(int n=0;n<shown.Length;n++)
            {
                Joint sample=through?Release(take,path,n):take.Sample(t,n);
                if(lateral!=null) sample=Joint.Mix(sample,lateral.Sample(t,n),sideways);
                if(thrust>0 && n>=thighs[0] && n<bones.Length)
                    sample=Joint.Mix(sample,take.Sample(FoundryDuel.ReturnStart,n),thrust);
                if(landing>0 && n>=thighs[0] && n<bones.Length)
                    sample=Joint.Mix(sample,clips["walk"].frames[0][n],landing);
                if(blend<1)
                {
                    if(n==RightWrist)targetWrist=sample.p;
                    var mixed=Joint.Mix(previous[n],sample,blend);
                    if(n==bones.Length)
                    {
                        // A rotating fist carries the grip along an arc. Mix the
                        // two palm offsets in blade space, including the opening
                        // pose where the original rig anchors it at the wrist.
                        var from=Quaternion.Inverse(previous[n].q)*(previous[n].p-previous[RightWrist].p);
                        var to=Quaternion.Inverse(sample.q)*(sample.p-targetWrist);
                        mixed.p=shown[RightWrist].p+mixed.q*Vector3.Lerp(from,to,blend);
                    }
                    sample=mixed;
                }
                shown[n]=sample;
            }
            // Add a short recoil to the sampled upper body, including both
            // held props. Never restart the take or move the planted feet.
            if(d.PunchCount>1 && d.PunchAge<.22f)
            {
                float kick=Mathf.Sin(Mathf.PI*d.PunchAge/.22f);
                var recoil=Quaternion.Euler((d.PunchCount==3?-8:-5)*kick,0,0);
                var pivot=shown[6].p;
                for(int n=7;n<shown.Length;n++)
                {
                    if(n>=thighs[0] && n<bones.Length)continue;
                    shown[n].p=pivot+recoil*(shown[n].p-pivot);
                    shown[n].q=recoil*shown[n].q;
                }
            }
            if(through && path.transfer>0 && path.transfer<1 && id!="lunge")
                Land(0,take.Sample(path.foot,thighs[0]+2).p);
            if(hasPose && id=="walk" && d.WalkLength>=6f && d.WalkLength<=15f)
            {
                Vector2 end=d.Boss+d.WalkDirection*(d.WalkLength-d.WalkDistance);
                var goal=arena.TransformPoint(end.x,0,end.y);
                var finalYaw=arena.rotation*Quaternion.LookRotation(new Vector3(d.Facing.x,0,d.Facing.y));
                for(int i=0;i<2;i++)
                {
                    int ankle=thighs[i]+2;
                    float swing=Mathf.SmoothStep(0,1,2*steps-((i==0)^backwards?1:0));
                    Vector3 dst=goal+finalYaw*clips["ready"].frames[0][ankle].p*scale;
                    Vector3 p=Quaternion.Inverse(rotation)*(Vector3.Lerp(startFeet[i],dst,swing)-position)/scale;
                    p.y=shown[ankle].p.y;
                    Land(i,p);
                }
            }
            for(int n=0;n<shown.Length;n++)
            {
                Joint sample=shown[n];
                var world=position+rotation*(sample.p+Vector3.up*.024f)*scale;
                var q=rotation*sample.q;
                if(n<bones.Length) bones[n].SetPositionAndRotation(world,q);
                else if(n==bones.Length)
                {
                    if(d.Clip=="fall" && t>take.drop)
                    {
                        var old=take.Sample(take.drop,n);
                        float age=t-take.drop;
                        float land=Mathf.Clamp01(age/.86f);
                        var flat=Vector3.ProjectOnPlane(old.q*Vector3.forward,Vector3.up).normalized;
                        var target=Quaternion.LookRotation(flat,Vector3.down);
                        float rock=age<.86f?0:Mathf.Sin((age-.86f)*11)*Mathf.Exp(-(age-.86f)*6);
                        q=rotation*Quaternion.Slerp(old.q,target,Mathf.SmoothStep(0,1,land));
                        var p=old.p*scale+Vector3.up*(.024f*scale);
                        p.y=Mathf.Lerp(p.y,1.42f,land*land)+Mathf.Abs(rock)*1.6f;
                        world=position+rotation*(p+flat*land*1.5f);
                    }
                    blade.SetPositionAndRotation(world+q*Vector3.forward*BladePivotOffset,q);
                }
                else barrel.SetPositionAndRotation(world,q);
            }
            if(!hasPose) Array.Copy(shown,previous,shown.Length);
            hasPose=true;
        }
    }
}
