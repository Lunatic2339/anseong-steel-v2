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
        readonly Transform[] bones;
        readonly Quaternion[] bind;
        readonly Dictionary<string, Take> clips = new Dictionary<string, Take>();
        readonly Joint[] shown, previous;
        readonly float scale = 35f / 2.537f;
        int serial = -1;
        bool hasPose;
        float blendLength;
        bool approaching, backwards;
        readonly int[] thighs=new int[2];
        readonly Vector3[] startFeet=new Vector3[2];
        public void Reset() { hasPose=false; serial=-1; }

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
        public Vector3 Chest => bones[8].position;
        public Vector3 Head => bones[11].position;
        public Vector3 Grip => blade.position - blade.forward*13;
        public Vector3 Back => Chest - root.forward*3.6f;
        public Vector3 Tip => blade.position + blade.forward*12;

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

        public void Apply(FoundryDuel d, Transform arena)
        {
            string id=d.Take;
            if (serial!=d.Serial)
            {
                Array.Copy(shown,previous,shown.Length);
                serial=d.Serial;
                blendLength=d.Countered?.12f:id=="walk"?.24f:id=="ready"?.36f:.28f;
                approaching=id=="boost" && Vector2.Dot(d.Facing,d.WalkDirection)>.64f;
                backwards=Vector2.Dot(d.Facing,d.WalkDirection)<0;
                if(id=="walk" && hasPose)
                {
                    for(int i=0;i<2;i++)startFeet[i]=root.position+root.rotation*previous[thighs[i]+2].p*scale;
                }
            }
            float t=d.Time;
            var take=clips[id];
            Take lateral=null;
            float sideways=0;
            float lift=0;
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
            if(id=="jump")
            {
                float u=Mathf.InverseLerp(1.5f,take.timing.hits[0],t);
                lift=24*u*(1-u);
            }
            if(id=="boost")
            {
                lift=1.9f*Mathf.Sin(Mathf.PI*Mathf.InverseLerp(.36f,1.74f,t));
                if(approaching)landing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.05f,1.72f,t));
            }
            var position=arena.TransformPoint(d.Boss.x,lift,d.Boss.y);
            var rotation=arena.rotation*Quaternion.LookRotation(new Vector3(facing.x,0,facing.y));
            root.SetPositionAndRotation(position,rotation);
            // A failed sequence keeps its follow-through and skips the deflected arc and the opening.
            var hits=take.timing.hits;
            bool through=d.GuardFailed && hits.Length>0 && t>=hits[hits.Length-1] && t<take.timing.recover;
            float blend=hasPose?Mathf.SmoothStep(0,1,d.Time/blendLength):1;
            for(int n=0;n<shown.Length;n++)
            {
                Joint sample=take.Sample(t,n);
                if(lateral!=null) sample=Joint.Mix(sample,lateral.Sample(t,n),sideways);
                if(landing>0 && n>=thighs[0] && n<bones.Length)
                    sample=Joint.Mix(sample,clips["walk"].frames[0][n],landing);
                if(through)
                {
                    float at=hits[hits.Length-1];
                    float v=Mathf.InverseLerp(at,take.timing.recover,t);
                    // Carry momentum through the contact rather than reversing the clip.
                    float coast=Mathf.Clamp01(1-(1-v)*(1-v));
                    sample=Joint.Mix(take.Sample(at,n),take.Sample(take.timing.recover,n),coast);
                }
                if(blend<1) sample=Joint.Mix(previous[n],sample,blend);
                shown[n]=sample;
            }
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
                    blade.SetPositionAndRotation(world+q*Vector3.forward*13f,q);
                }
                else barrel.SetPositionAndRotation(world,q);
            }
            if(!hasPose) Array.Copy(shown,previous,shown.Length);
            hasPose=true;
        }
    }
}
