using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    /// <summary>Fixed pools. The presentation follows the same clock as the attack and replay.</summary>
    internal sealed class FoundryEffects : IDisposable
    {
        readonly Transform arena, root, shot, charge, tracer, muzzleFlash, shock, dust, shadow;
        readonly Transform[] jets=new Transform[2];
        readonly Material[] fire=new Material[2];
        readonly Material dustTone, shadowTone;
        readonly Material coreTone, chargeTone, trailTone, flashTone, shockTone;
        readonly Light[] wash=new Light[2];
        static readonly int Power=Shader.PropertyToID("_Power"), Clock=Shader.PropertyToID("_Clock");
        Vector3 takeoff, touchdown;
        float ringStart=-10;
        int launched=-1, landed=-1;
        readonly Transform[] sparks=new Transform[46], chips=new Transform[7];
        readonly Transform[] shavings=new Transform[32];
        const int Plumes=14, Flecks=5;
        const float Interval=.05f;
        readonly Transform[] grit=new Transform[Plumes], filings=new Transform[Plumes*Flecks];
        readonly Material[] gritTone=new Material[Plumes];
        readonly Vector3[] scrapeAt=new Vector3[Plumes], scrapeDir=new Vector3[Plumes];
        readonly float[] scrapePower=new float[Plumes];
        Vector3 previousFoot;
        float previousAge;
        int lastScrape=-1;
        readonly List<Material> materials=new List<Material>();
        readonly Light glow;
        Vector3 launch, target, impact;
        float burst, fracture;
        bool fired, deflected, missed, fractured, crashed;
        int grind;
        Vector3 shardStart;
        Quaternion shardFacing;
        public FoundryEffects(Transform arena,Shader shader,Shader exhaust)
        {
            this.arena=arena;
            root=new GameObject("Foundry sparks").transform;
            root.SetParent(arena,false);
            Material Tone(Color c)
            {
                var m=new Material(shader) { color=c };
                materials.Add(m);
                return m;
            }
            Transform Part(string name,Material m,PrimitiveType type=PrimitiveType.Sphere)
            {
                var obj=GameObject.CreatePrimitive(type);
                obj.name=name;
                obj.transform.SetParent(root,false);
                obj.GetComponent<Collider>().enabled=false;
                var r=obj.GetComponent<Renderer>();
                r.sharedMaterial=m;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                obj.SetActive(false);
                return obj.transform;
            }
            var white=Tone(new Color(3f,2.2f,.94f));
            var ember=Tone(new Color(2f,.38f,.046f));
            var slate=Tone(new Color(.21f,.285f,.31f));
            var silver=Tone(new Color(.64f,.77f,.8f));
            Material Layer(int mode)
            {
                var m=new Material(exhaust);
                m.SetFloat("_Mode",mode);
                materials.Add(m);
                return m;
            }
            for(int i=0;i<2;i++)
            {
                fire[i]=Layer(i);
                jets[i]=Part("Booster plume",fire[i],PrimitiveType.Quad);
                var light=new GameObject("Engine light").AddComponent<Light>();
                light.transform.SetParent(root,false);
                light.type=LightType.Point;
                light.color=new Color(1,.43f,.13f);
                light.range=12;
                light.intensity=0;
                wash[i]=light;
            }
            charge=Part("Induction",chargeTone=Layer(4),PrimitiveType.Quad);
            shot=Part("Ion pulse",coreTone=Layer(5),PrimitiveType.Quad);
            muzzleFlash=Part("Launch wave",flashTone=Layer(6),PrimitiveType.Quad);
            shock=Part("Impact wave",shockTone=Layer(6),PrimitiveType.Quad);
            tracer=Part("Ion wake",trailTone=Layer(7),PrimitiveType.Quad);
            dustTone=Layer(2);
            shadowTone=Layer(3);
            dust=Part("Air wash",dustTone,PrimitiveType.Quad);
            shadow=Part("Airborne shadow",shadowTone,PrimitiveType.Quad);
            dust.rotation=shadow.rotation=Quaternion.Euler(90,0,0);
            dust.localScale=new Vector3(46,46,1);
            shadow.localScale=new Vector3(28,24,1);
            for(int i=0;i<sparks.Length;i++)sparks[i]=Part("Spark",i%4==0?white:ember,PrimitiveType.Cube);
            for(int i=0;i<shavings.Length;i++)shavings[i]=Part("Friction",i%3==0?white:ember,PrimitiveType.Cube);
            for(int i=0;i<chips.Length;i++)chips[i]=Part("Fragment",i%2==0?slate:silver,PrimitiveType.Cube);
            for(int i=0;i<Plumes;i++)
                grit[i]=Part("Skid dust",gritTone[i]=Layer(2),PrimitiveType.Quad);
            for(int i=0;i<filings.Length;i++)
                filings[i]=Part("Skid spark",i%Flecks==0?white:ember,PrimitiveType.Cube);
            glow=new GameObject("Reflected light").AddComponent<Light>();
            glow.transform.SetParent(root,false);
            glow.type=LightType.Point;
            glow.color=new Color(1,.49f,.18f);
            glow.range=15;
        }
        public void Clear()
        {
            burst=fracture=-100;
            ringStart=-10;
            launched=landed=-1;
            fired=deflected=missed=fractured=crashed=false;
            grind=0;
        }
        static void Stretch(Transform obj,Vector3 pos,Vector3 axis,float width,float length)
        {
            obj.gameObject.SetActive(length>.001f);
            if(length<=.001f)return;
            obj.position=pos;
            obj.rotation=Quaternion.FromToRotation(Vector3.up,axis.normalized);
            obj.localScale=new Vector3(width,length,width);
        }
        static void Pulse(Transform quad,Material mat,Vector3 position,float size,float clock,float power)
        {
            bool visible=power>.001f && size>.001f;
            quad.gameObject.SetActive(visible);
            if(!visible)return;
            quad.position=position;
            quad.localScale=new Vector3(size,size,1);
            mat.SetFloat(Clock,clock);
            mat.SetFloat(Power,power);
        }

        // A short, bright core travels on the locked line. Only the visual aftermath
        // depends on the result. The gameplay clock owns release and contact.
        void ShowPulse(FoundryDuel d,FoundryRig rig,Vector3 eye,float t)
        {
            bool ranged=d.Clip=="ranged";
            float release=t-FoundryDuel.ShotStart;
            float age=t-FoundryDuel.ShotEnd;
            float build=ranged && release<0 ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.56f,1.54f,t)) : 0;
            Pulse(charge,chargeTone,rig.Muzzle,4.6f+build*4.8f,t,build);

            if(d.Flying && !fired)
            {
                launch=rig.Muzzle;
                // Meet the shield in front of the cockpit at the locked aim point.
                target=arena.TransformPoint(d.Aim.x,28.4f,d.Aim.y)-rig.Forward*6.5f;
                missed=deflected=false;
            }
            fired=d.Flying;
            if(ranged && (d.Blocked || d.Struck || d.Whiffed))
            {
                missed=d.Whiffed;
                deflected=d.Blocked;
                shockTone.SetFloat("_Mode",deflected?6:8);
            }
            float flash=ranged && release>=0 ? Mathf.Clamp01(1-release/.34f) : 0;
            Pulse(muzzleFlash,flashTone,launch,11.5f,1-flash,flash);

            float duration=FoundryDuel.ShotEnd-FoundryDuel.ShotStart;
            float f=Mathf.Clamp01(release/duration);
            Vector3 line=target-launch;
            Vector3 dir=line.normalized;
            float distance=line.magnitude*f*(.64f+.36f*f);
            if(missed && age>0)distance+=age*Mathf.Max(34f,1.36f*line.magnitude/duration);
            Vector3 p=launch+dir*distance;
            float flight=d.Flying?1:ranged && missed && age>=0?Mathf.Clamp01(1-age/.43f):0;
            // Bound the near-field halo when the pulse passes the side window.
            float span=Mathf.Min(8.2f,Vector3.Distance(p,eye)*1.27f);
            Pulse(shot,coreTone,p,span,t,flight);
            float length=Mathf.Min(distance,11.5f);
            bool wake=flight>0 && length>.02f;
            tracer.gameObject.SetActive(wake);
            if(wake)
            {
                trailTone.SetFloat(Clock,t);
                trailTone.SetFloat(Power,flight);
                tracer.SetPositionAndRotation(p-dir*(length*.5f),Quaternion.FromToRotation(Vector3.up,-dir));
                tracer.localScale=new Vector3(3.8f,length,1);
            }

            float hit=ranged && age>=0 && !missed ? Mathf.Clamp01(1-age/.54f) : 0;
            Pulse(shock,shockTone,target,deflected?13.8f:10.2f,1-hit,hit);
            if(!ranged)return;
            glow.transform.position=flight>0?p:release<0?rig.Muzzle:target;
            glow.color=hit>0 && !deflected?new Color(1,.28f,.052f):new Color(.075f,.56f,1f);
            glow.range=11.5f;
            glow.intensity=7*build+4.6f*flight+6*flash+hit*hit*9;
        }

        // Anchor every emission on the road. Existing dust lingers as the
        // pilot slides away, and a missed frame samples the intervening path.
        void Skid(Vector3 foot,float age,float duration)
        {
            if(age<0 || age>=duration)
            {
                if(lastScrape>=0)
                {
                    foreach(var puff in grit)puff.gameObject.SetActive(false);
                    foreach(var spark in filings)spark.gameObject.SetActive(false);
                    lastScrape=-1;
                }
                previousFoot=foot;
                previousAge=age;
                return;
            }
            var delta=Vector3.ProjectOnPlane(foot-previousFoot,Vector3.up);
            var direction=delta.normalized;
            float dt=Mathf.Max(.0001f,age-previousAge);
            int tick=Mathf.FloorToInt(age/Interval);
            for(int j=Mathf.Max(lastScrape+1,tick-Plumes+1);j<=tick;j++)
            {
                int slot=j%Plumes;
                var side=Vector3.Cross(Vector3.up,direction)*(j%2==0?1:-1);
                var origin=Vector3.Lerp(foot,previousFoot,(age-j*Interval)/dt);
                scrapeAt[slot]=origin+side*(4.65f+.7f*Mathf.Sin(j*2.13f))+direction*1.1f+Vector3.up*.16f;
                scrapeDir[slot]=direction;
                scrapePower[slot]=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.3f,9,delta.magnitude/dt));
            }
            lastScrape=tick;
            previousAge=age;
            previousFoot=foot;
            float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.23f,duration-age));
            for(int j=Mathf.Max(0,tick-Plumes+1);j<=tick;j++)
            {
                int slot=j%Plumes;
                float life=age-j*Interval;
                float u=Mathf.Clamp01(life/(Plumes*Interval));
                float force=scrapePower[slot]*fade;
                var along=scrapeDir[slot];
                var side=Vector3.Cross(Vector3.up,along)*(j%2==0?1:-1);
                var centre=scrapeAt[slot];
                var puff=grit[slot];
                bool visible=force>.01f;
                puff.gameObject.SetActive(visible);
                if(visible)
                {
                    // Stagger low scuffs and rising fans to keep a rough edge in profile.
                    float pitch=j%3==0?82f:18f;
                    var facing=Quaternion.LookRotation(side,Vector3.up)*Quaternion.Euler(pitch,24*Mathf.Sin(j*3.7f),0);
                    var drift=side*2.4f-along*1.2f+Vector3.up*(j%3==0?.15f:3.7f);
                    puff.SetPositionAndRotation(centre+drift*u,facing);
                    puff.localScale=new Vector3(14+17*u,8+16*u,1);
                    gritTone[slot].SetFloat(Clock,-.08f+.28f*u);
                    gritTone[slot].SetFloat(Power,force*(1-u*u)*1.22f);
                }
                for(int k=0;k<Flecks;k++)
                {
                    var spark=filings[slot*Flecks+k];
                    float seed=j*5.21f+k*2.4f;
                    float length=.21f+.16f*(.5f+.5f*Mathf.Sin(seed));
                    float q=life/length;
                    if(!visible || q>=1){spark.gameObject.SetActive(false);continue;}
                    var v=side*(6+7*Mathf.Cos(seed*4))-along*(11+9*Mathf.Sin(seed*3));
                    float rise=3.8f+3.1f*Mathf.Cos(seed);
                    var point=centre+life*(v+Vector3.up*(rise*(1-q)));
                    var tangent=v+Vector3.up*(rise*(1-2*q));
                    Stretch(spark,point,tangent,.092f*force*(1-q*q),(.71f+.41f*Mathf.Sin(seed))*force*(1-q));
                }
            }
        }

        public void Show(FoundryDuel d,FoundryRig rig,Vector3 eye,float time,float wallAge,Vector3? site,Vector3 bindPoint,Vector3 skid)
        {
            float t=d.Time;
            var cam=Quaternion.LookRotation(Vector3.ProjectOnPlane(rig.Head-eye,Vector3.up));
            bool breaking=d.Clip=="break";
            var timing=rig.Timing(d.Extended?"clash":"break");
            float power=0;
            bool boost=d.Clip=="boost", leap=d.Clip=="jump";
            if(boost)power=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.43f,t))
                *(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.54f,1.93f,t)));
            else if(d.Clip=="lunge")power=Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.99f)/1.34f));
            else if(d.Clip=="jump")power=Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-1.26f)/1.29f));
            else if(breaking)
            {
                float start=d.Extended?5.46f:2.94f;
                power=Mathf.Sin(Mathf.PI*Mathf.InverseLerp(start,timing.clash,t));
            }
            else if(d.Extended && d.Clip=="fall")
            {
                float flame=Mathf.Sin(Mathf.PI*Mathf.InverseLerp(5.87f,6.40f,t));
                power=Mathf.Max(0,flame)*(.4f+.25f*Mathf.Cos(46*t));
            }
            power=Mathf.Max(0,power)*(.96f+.04f*Mathf.Sin(68*time));
            Vector3 travel=boost ? arena.TransformDirection(d.WalkDirection.x,0,d.WalkDirection.y) : rig.Forward;
            for(int i=0;i<2;i++)
            {
                int sign=i==0?-1:1;
                Vector3 socket=rig.Exhaust(sign);
                Vector3 outside=rig.Right*sign;
                Vector3 jet=(outside*.88f+Vector3.down*.83f-travel*.38f).normalized;
                float span=(boost||leap?24f:16f)*Mathf.Sqrt(power);
                jets[i].gameObject.SetActive(span>.01f);
                wash[i].intensity=power*8;
                if(span<=.01f)continue;
                fire[i].SetFloat(Clock,time);
                fire[i].SetFloat(Power,power);
                jets[i].SetPositionAndRotation(socket+jet*(span*.5f),Quaternion.FromToRotation(Vector3.up,jet));
                jets[i].localScale=new Vector3(10*power,span,1);
                wash[i].transform.position=socket+outside*4-jet*1.2f;
            }
            Vector3 ground=rig.Origin;
            ground.y=arena.position.y+.085f;
            Skid(skid,breaking?t-timing.snap-.13f:-1f,d.Extended?3.27f:2.39f);
            shadow.gameObject.SetActive(d.FlightHeight>.01f);
            shadow.position=ground;
            shadowTone.SetFloat(Power,Mathf.Clamp01(d.FlightHeight*.45f));
            if(boost||leap)
            {
                if(launched!=d.Serial && t>=(boost?.32f:1.44f))
                {
                    launched=d.Serial;
                    ringStart=time;
                    takeoff=ground;
                }
                if(landed!=d.Serial && t>=(boost?1.74f:rig.Timing("jump").hits[0]))
                {
                    landed=d.Serial;
                    ringStart=time;
                    touchdown=ground;
                }
            }
            float phase=Mathf.Clamp01((time-ringStart)/.74f);
            dust.gameObject.SetActive(phase<1);
            dust.position=landed==launched?touchdown:takeoff;
            dustTone.SetFloat(Clock,1-(1-phase)*(1-phase));
            dustTone.SetFloat(Power,1-phase*phase);
            ShowPulse(d,rig,eye,t);
            bool crash=!crashed && wallAge>=0 && site.HasValue;
            if(crash)crashed=true;
            bool snap=breaking && !fractured && t>=timing.snap;
            if(snap)
            {
                fractured=true;fracture=time;
                shardStart=bindPoint;
                shardFacing=cam;
            }
            // Emit once even when a long frame crosses a contact marker.
            int beat=breaking && t>=timing.clash && t<timing.snap
                ? (d.Extended && t>=11.35f?3:d.Extended && t>=9.67f?2:1) : 0;
            bool contact=beat>grind;
            if(contact)grind=beat;
            // Keep a changing fan of filings at the moving intersection, in
            // addition to the three larger bursts when leverage changes.
            float friction=beat>0?.44f+.2f*Mathf.Sin(15*t)+.33f*d.Crush:0;
            for(int i=0;i<shavings.Length;i++)
            {
                var s=shavings[i];
                if(beat==0){s.gameObject.SetActive(false);continue;}
                float clock=(t-timing.clash)*(1.9f+i%5*.54f)+.74f*i;
                float u=Mathf.Repeat(clock,1);
                float seed=i*2.4f+Mathf.Floor(clock)*4.56f;
                var v=cam*new Vector3(.43f+.44f*Mathf.Cos(seed),Mathf.Sin(seed)*.76f-.1f,Mathf.Cos(seed*2));
                var point=bindPoint+v*(u*(4+3*friction))-Vector3.up*3*u*u;
                Stretch(s,point,v-Vector3.up*u,.053f*(1-u),(.43f+friction*.84f)*(1-u));
            }
            if(crash || snap || d.Blocked || d.Countered || d.Struck || contact)
            {
                burst=time;
                impact=d.Clip=="ranged"?target:crash?site.Value:snap?shardStart:d.Countered?rig.Chest-cam*Vector3.forward*3:breaking?bindPoint:
                    eye+cam*new Vector3(-2.4f,-3.3f,7);
            }
            float age=time-burst;
            for(int i=0;i<sparks.Length;i++)
            {
                float u=age/(.32f+.28f*(i%11)/10);
                if(u>=1){sparks[i].gameObject.SetActive(false);continue;}
                var v=new Vector3(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f)+.25f,Mathf.Cos(i*.71f)*.4f);
                Stretch(sparks[i],impact+v*(age*(9+i%17))+Vector3.down*13*age*age,v,.056f*(1-u),.78f*(1-u));
            }
            float a=time-fracture;
            for(int i=0;i<chips.Length;i++)
            {
                if(a>1){chips[i].gameObject.SetActive(false);continue;}
                var v=new Vector3(i*.84f-2.52f,3+i*.37f,2+.25f*i);
                Stretch(chips[i],shardStart+shardFacing*(v*a+Vector3.down*21*a*a),shardFacing*new Vector3(Mathf.Sin(i*4+a*11),.38f,Mathf.Cos(i*7+a*15)),.082f,.29f+.104f*(i%5));
            }
            if(d.Clip!="ranged")
            {
                glow.transform.position=beat>0?bindPoint:impact;
                glow.color=new Color(1,.49f,.18f);
                glow.range=15;
                glow.intensity=Mathf.Max(0,1-age*5)*9+friction*6;
            }
        }
        public void Dispose()
        {
            foreach(var m in materials)if(Application.isPlaying)Object.Destroy(m);else Object.DestroyImmediate(m);
            if(root) { if(Application.isPlaying)Object.Destroy(root.gameObject);else Object.DestroyImmediate(root.gameObject); }
        }
    }
}
