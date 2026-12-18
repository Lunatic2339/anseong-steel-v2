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
        FoundryFireworks fireworks;
        readonly Transform[] cuffs=new Transform[2], halos=new Transform[2], trails=new Transform[2];
        readonly Transform[] knuckles=new Transform[2];
        readonly Light[] fistLight=new Light[2];
        readonly Vector3[] releaseFrom=new Vector3[2], contactAt=new Vector3[2];
        readonly Transform strike,counterFlash;
        readonly Material hitTone;
        readonly FoundryRefraction refraction;
        readonly FoundryPressure pressure;
        readonly Mesh ribbon;
        readonly MeshRenderer bladeRenderer;
        readonly FoundryLight slice = new FoundryLight();
        readonly MeshRenderer cutRenderer;
        Vector3 swing;
        Vector2 cutAxis;
        bool finalBurst;
        const int Samples=56;
        readonly Vector3[] points=new Vector3[Samples*2];
        readonly Vector2[] uv=new Vector2[Samples*2];
        readonly float[] stamps=new float[Samples];
        int count;
        float cutAt=-100;
        float glintAt=-100;

        public void Blade(bool visible,Vector3 grip,Vector3 axis,float now,bool hit,bool glanced)
        {
            if(hit)cutAt=now;
            if(!visible)swing=Vector3.zero;
            if(!visible)
            {
                count=0;
                bladeRenderer.enabled=false;
                return;
            }
            var tip=root.InverseTransformPoint(grip+axis*14.5f);
            var inner=root.InverseTransformPoint(grip+axis*2.4f);
            float dt=now-stamps[0];
            if(dt<=0 || dt>.1f || (points[1]-tip).sqrMagnitude>225f)count=0;
            count=Math.Min(count+1,Samples);
            Array.Copy(points,0,points,2,2*(count-1));
            Array.Copy(stamps,0,stamps,1,count-1);
            stamps[0]=now;
            points[0]=inner;
            points[1]=tip;
            float flash=Mathf.Clamp01(1-(now-cutAt)/.32f);
            float life=.24f+.14f*flash;
            if(hit || glanced) swing=count>1 ? root.TransformVector(tip-points[2*Math.Min(4,count-1)+1]) : Vector3.zero;
            while(count>1 && now-stamps[count-1]>life)count--;
            float reach=0;
            for(int i=1;i<count;i++)reach=Mathf.Max(reach,(points[i*2+1]-tip).magnitude);
            float power=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.3f,5f,reach))+flash;
            bladeRenderer.enabled=count>1 && power>0;
            if(!bladeRenderer.enabled)return;
            for(int i=0;i<Samples;i++)
            {
                float fade=i<count ? Mathf.Clamp01(1-(now-stamps[i])/life) : 0;
                if(i>=count)
                {
                    points[i*2]=points[count*2-2];
                    points[i*2+1]=points[count*2-1];
                }
                uv[i*2]=new Vector2(0,fade*(.46f+.74f*fade)*power);
                uv[i*2+1]=new Vector2(1,fade*(.46f+.74f*fade)*power);
            }
            ribbon.vertices=points;
            ribbon.uv=uv;
            ribbon.RecalculateBounds();
        }
        bool lightContact;
        readonly Material cuffTone, haloTone, wakeTone, strikeTone;
        bool closing, touched;
        Vector3 hitCentre, hitChest;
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
        float burst, fracture, burstPace=1f;
        bool fired, deflected, missed, fractured, crashed;
        int grind;
        Vector3 shardStart;
        Quaternion shardFacing;
        public FoundryEffects(Transform arena,Shader shader,Shader exhaust)
        {
            this.arena=arena;
            root=new GameObject("Foundry sparks").transform;
            root.SetParent(arena,false);
            ribbon=new Mesh { name="Blade sweep" };
            ribbon.MarkDynamic();
            ribbon.vertices=points;
            var indices=new int[6*(Samples-1)];
            for(int i=0;i<Samples-1;i++)
            {
                int j=i*6,k=i*2;
                indices[j]=k; indices[j+1]=k+1; indices[j+2]=k+2;
                indices[j+3]=k+2; indices[j+4]=k+1; indices[j+5]=k+3;
            }
            ribbon.triangles=indices;
            var blade=new GameObject("Blade light");
            blade.transform.SetParent(root,false);
            blade.AddComponent<MeshFilter>().sharedMesh=ribbon;
            bladeRenderer=blade.AddComponent<MeshRenderer>();
            bladeRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            bladeRenderer.enabled=false;
            var lightTrail=new Material(Resources.Load<Shader>("FoundryBlade"));
            materials.Add(lightTrail);
            bladeRenderer.sharedMaterial=lightTrail;
            var mark=new GameObject("Blade cut");
            mark.transform.SetParent(root,false);
            mark.AddComponent<MeshFilter>().sharedMesh=slice.mesh;
            cutRenderer=mark.AddComponent<MeshRenderer>();
            cutRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            cutRenderer.sharedMaterial=slice.material;
            cutRenderer.enabled=false;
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
            cuffTone=Layer(9);
            haloTone=Layer(10);
            wakeTone=Layer(7);
            for(int i=0;i<2;i++)
            {
                cuffs[i]=Part("Induction sleeve",cuffTone,PrimitiveType.Cylinder);
                halos[i]=Part("Knuckle corona",haloTone,PrimitiveType.Quad);
                trails[i]=Part("Punch wake",wakeTone,PrimitiveType.Quad);
                var lamp=new GameObject("Sleeve light").AddComponent<Light>();
                lamp.transform.SetParent(root,false);
                lamp.type=LightType.Point;
                lamp.color=new Color(.082f,.6f,1f);
                lamp.range=7.5f;
                lamp.intensity=0;
                fistLight[i]=lamp;
            }
            pressure=new FoundryPressure(root);
            refraction=new FoundryRefraction(root);
            for(int i=0;i<plates.Length;i++)plates[i]=Part("Armour chip",i%3==0?slate:silver,PrimitiveType.Cube);
            counterFlash=Part("Counter core",hitTone=Layer(12),PrimitiveType.Quad);
            strike=Part("Shared strike",strikeTone=Layer(12),PrimitiveType.Quad);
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
            fireworks?.Hide();
            burst=fracture=glintAt=cutAt=-100;
            count=0;
            bladeRenderer.enabled=false;
            cutRenderer.enabled=false;
            refraction.Clear();
            pressure.Clear();
            marked=scattered=-100;
            foreach(var plate in plates)plate.gameObject.SetActive(false);
            counterFlash.gameObject.SetActive(false);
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

        // The initial glint cuts across the armour. After the flash, keep the seam in torso space.
        Vector3 localCut;
        Quaternion localFace;
        float marked=-100;
        bool shallow;

        void DrawCut(FoundryDuel duel,FoundryRig rig,Vector3 contact,Quaternion facing,float now)
        {
            if(duel.SwordCounter || duel.Glanced)
            {
                marked=now;
                shallow=duel.Glanced;
                var inverse=Quaternion.Inverse(rig.ChestRotation);
                localCut=inverse*(contact-rig.Chest-facing*Vector3.forward*.68f);
                localFace=inverse*facing;
                cutAxis=Quaternion.Inverse(facing)*swing;
                if(cutAxis.sqrMagnitude<.0001f)cutAxis=new Vector2(-.8f,-.6f);
                cutAxis.Normalize();
            }
            float age=now-marked;
            cutRenderer.enabled=age>=0 && age<(shallow?.24f:2.45f);
            if(!cutRenderer.enabled)return;
            cutRenderer.transform.SetPositionAndRotation(rig.Chest+rig.ChestRotation*localCut,rig.ChestRotation*localFace);
            slice.Begin();
            if(age<FoundryLight.CutLife)
                slice.Cut(Vector3.zero,cutAxis,shallow?4.2f:14f,shallow?age*2.3f:age);
            if(!shallow)
            {
                float heat=1-Mathf.SmoothStep(0,1,age/2.45f);
                Color orange=new Color(1,.085f+.25f*heat,.008f,heat);
                Vector3 along=cutAxis,side=new Vector3(-along.y,along.x,0);
                Vector3 last=-along*5.4f;
                for(int i=1;i<=16;i++)
                {
                    var point=along*((i-8)*.675f)+side*(.13f*Mathf.Sin(19.73f*i));
                    float hot=.48f+.52f*Mathf.Sin(Mathf.PI*i/17);
                    slice.Line(last,point,1.16f,orange*(.69f*hot));
                    slice.Line(last,point,.17f,orange*(1.68f*hot));
                    if(i%3==1)
                    {
                        var crack=point+side*Mathf.Sin(3.91f*i)*1.46f+along*.53f;
                        slice.Line(point,crack,.085f,orange,true);
                    }
                    last=point;
                }
            }
            slice.End();
        }

        // Short ballistic arcs. Reuse the same pieces between hits, independent of the moving torso.
        readonly Transform[] plates=new Transform[16];
        Vector3 source;
        Quaternion basis;
        float scattered=-100;
        bool split,detonation;

        void Debris(FoundryDuel duel,float now,Vector3 contact,Quaternion facing)
        {
            if(duel.Countered && (duel.SwordCounter || duel.PunchCount==3 || duel.Clip=="fall"))
            {
                split=duel.SwordCounter;
                detonation=duel.Clip=="fall";
                scattered=now+(detonation?FoundryDuel.FinishStop:0);
                source=contact;
                basis=split ? facing*Quaternion.Euler(0,0,Mathf.Atan2(cutAxis.y,cutAxis.x)*Mathf.Rad2Deg) : facing;
            }
            float age=now-scattered;
            if(age<0 || age>2.48f)return;
            float fly=split||detonation?age:Mathf.Min(.12f,age)+Mathf.Clamp(age-.12f,0,1.32f)*.05f+Mathf.Max(0,age-1.44f);
            for(int i=0;i<plates.Length;i++)
            {
                float angle=i*2.4f;
                var v=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle)+.34f,.52f*Mathf.Cos(4.23f*i));
                if(split)v=new Vector3(v.x,v.y*.48f,-.29f+v.z*.55f);
                v=basis*v*((detonation?28f:split?10f:16f)+i%7);
                float size=(detonation?.49f:split?.19f:.27f)*(1+(i%4)*.28f);
                var pos=source+v*fly+Vector3.down*(17*fly*fly);
                var piece=plates[i];
                bool live=pos.y>arena.position.y && fly<(split?.86f:1.12f);
                piece.gameObject.SetActive(live);
                if(!live)continue;
                piece.SetPositionAndRotation(pos,basis*Quaternion.Euler(172*i+450*fly,621*fly,111*i+347*fly));
                piece.localScale=new Vector3(size*.56f,size*1.65f,size*.28f);
            }
        }

        public void Show(FoundryDuel d,FoundryRig rig,Vector3 eye,float time,float wallAge,Vector3? site,Vector3 bindPoint,Vector3 skid,Vector3 contactPoint,Transform left,Transform right)
        {
            float t=d.Time;
            var cam=Quaternion.LookRotation(Vector3.ProjectOnPlane(rig.Head-eye,Vector3.up));
            if(d.Extended && d.Clip=="fall")
            {
                float finale=t-rig.Timing(d.Take).duration+FoundryFireworks.Duration;
                if(fireworks==null && finale>=0)
                {
                    var shader=Resources.Load<Shader>("FoundryCelebration");
                    if(shader && shader.isSupported)fireworks=new FoundryFireworks(root,shader);
                }
                fireworks?.Draw(finale,eye,cam);
            }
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
                power=Mathf.Max(d.ReturnThrust,Mathf.Sin(Mathf.PI*Mathf.InverseLerp(start,timing.clash,t)));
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
                Vector3 jet=(outside*.88f+Vector3.down*.83f-travel*(d.LowBoost?1.18f:.38f)).normalized;
                float span=(d.LowBoost?16f:boost||leap?24f:16f+6f*d.ReturnThrust)*Mathf.Sqrt(power);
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
            float blast=d.FinishTime-FoundryDuel.FinishImpact-FoundryDuel.FinishStop;
            if(d.Clip=="fall" && blast>=0 && blast<1.9f)
            {
                float u=blast/1.9f;
                var center=source;
                center.y=ground.y;
                dust.gameObject.SetActive(true);
                dust.position=center;
                dust.localScale=new Vector3(94,94,1);
                dustTone.SetFloat(Clock,1-(1-u)*(1-u));
                dustTone.SetFloat(Power,1.55f*(1-u*u));
            }
            else dust.localScale=new Vector3(46,46,1);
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
            DrawCut(d,rig,contactPoint,cam,time);
            Debris(d,time,contactPoint,cam);
            refraction.Tick(d,time,contactPoint,cam*(Vector3)cutAxis);
            pressure.Show(d,time,contactPoint,cam,left,right);
            if(d.SwordCounter || (d.Countered && d.PunchCount==3))glintAt=time;
            float glint=Mathf.Clamp01((time-glintAt)/.15f);
            if(crash || snap || d.Blocked || (d.Countered && d.Clip!="fall") || d.Struck || contact || d.Glanced)
            {
                burst=time;
                // 내가 때린 불꽃은 천천히 흩어진다(상대가 서고 느려지는 동안 같이 늘어진다).
                finalBurst=d.Countered && d.Clip!="fall" && d.PunchCount==3;
                burstPace=d.Countered && d.Clip!="fall" ? .5f : 1f;
                lightContact=d.Glanced && !d.Blocked && !d.Struck;
                impact=d.Countered||lightContact?contactPoint:
                    d.Clip=="ranged"?target:crash?site.Value:snap?shardStart:breaking?bindPoint:
                    eye+cam*new Vector3(-2.4f,-3.3f,7);
            }
            float age=time-burst;
            Pulse(counterFlash,hitTone,impact,6f,glint,.38f*(1-glint));
            if(lightContact && age<.1f && glint>=1f)
                Pulse(counterFlash,hitTone,impact,5f,age*10f,.68f*(1f-age*10f));
            for(int i=0;i<sparks.Length;i++)
            {
                float fly=finalBurst ? Mathf.Min(age,.09f)+Mathf.Clamp(age-.09f,0,1.35f)*.044f+
                    Mathf.Max(0,age-1.44f)*.55f : age*burstPace;
                float u=lightContact?(i>=9?1f:fly/.16f):fly/(.32f+.28f*(i%11)/10);
                if(u>=1){sparks[i].gameObject.SetActive(false);continue;}
                var v=new Vector3(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f)+.25f,Mathf.Cos(i*.71f)*.4f);
                Stretch(sparks[i],impact+v*(fly*(9+i%17))+Vector3.down*13*fly*fly,v,.056f*(1-u),.78f*(1-u));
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
                glow.intensity=Mathf.Max(0,1-age*5)*(lightContact?2f:9f)+friction*6;
            }
        }
        // Follow both solved arms. Pin the impact in the world while the boss
        // separates from the fists, independent of the active camera.
        public void Finish(float clock,Transform left,Transform right,Vector3 chest)
        {
            if(clock<0 || clock>=3.6f || !left || !right)
            {
                if(!closing)return;
                for(int i=0;i<2;i++)
                {
                    cuffs[i].gameObject.SetActive(false);
                    halos[i].gameObject.SetActive(false);
                    trails[i].gameObject.SetActive(false);
                    fistLight[i].intensity=0;
                }
                strike.gameObject.SetActive(false);
                closing=touched=false;
                return;
            }

            float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,clock));
            float heat=Ramp(0,1.56f)*(1-Ramp(2.04f,2.6f));
            float age=clock-FoundryDuel.FinishImpact;
            float blast=age-FoundryDuel.FinishStop;
            bool contact=age>=0;
            bool first=contact&&!touched;
            cuffTone.SetFloat(Clock,clock);
            cuffTone.SetFloat(Power,Ramp(0,.57f)*(.34f+.66f*heat)*(1-Ramp(2.02f,2.67f)));
            for(int i=0;i<2;i++)
            {
                var wrist=i==0?left:right;
                if(!closing)knuckles[i]=wrist.Find(i==0?"mixamorig:LeftHandMiddle1":"mixamorig:RightHandMiddle1");
                var fore=wrist.position-wrist.parent.position;
                float length=fore.magnitude;
                Vector3 fist=knuckles[i]?knuckles[i].position:wrist.position+fore*.26f;
                // The cylindrical coils follow the forearm. Keep the end of the fist clear.
                float diameter=Mathf.Clamp(length*.59f,3.75f,5.45f);
                cuffs[i].gameObject.SetActive(clock<2.67f);
                cuffs[i].SetPositionAndRotation(wrist.position-fore*.21f,
                    Quaternion.FromToRotation(Vector3.up,fore.normalized));
                cuffs[i].localScale=new Vector3(diameter,length*.38f,diameter);
                Pulse(halos[i],haloTone,fist,diameter*1.8f,clock,heat*.86f);
                fistLight[i].transform.position=fist+fore*.13f;
                fistLight[i].intensity=heat*(3.9f+.39f*Mathf.Sin(clock*21));
                if(!closing || clock<=1.7f)releaseFrom[i]=fist;
                if(first)contactAt[i]=fist;

                // During separation the trail leaves each fist along the chest's actual path.
                Vector3 a=blast<0?fist:contactAt[i]+chest-hitChest;
                Vector3 b=blast<0?releaseFrom[i]:contactAt[i];
                float amount=blast<0?Ramp(1.7f,1.95f)*(1-Ramp(2,2.26f)) :
                    Ramp(2.55f,2.76f)*(1-Ramp(2.91f,3.59f));
                var tail=Vector3.ClampMagnitude(b-a,13);
                bool on=tail.sqrMagnitude>.016f && amount>.001f;
                trails[i].gameObject.SetActive(on);
                if(on)
                {
                    wakeTone.SetFloat(Clock,clock);
                    wakeTone.SetFloat(Power,amount*.56f);
                    trails[i].SetPositionAndRotation(a+tail*.5f,Quaternion.FromToRotation(Vector3.up,tail.normalized));
                    trails[i].localScale=new Vector3(3.1f,tail.magnitude,1);
                }
            }
            closing=true;
            if(!contact)return;
            if(first)
            {
                touched=true;
                hitChest=chest;
                hitCentre=(contactAt[0]+contactAt[1])*.5f;
            }

            float flash=blast<0 ? .64f*(1-Ramp(2.01f,2.13f)) : 1-Ramp(2.59f,2.93f);
            Pulse(strike,strikeTone,hitCentre,blast<0?8:22,Mathf.Max(0,blast),flash);
            glow.transform.position=hitCentre;
            glow.color=blast<0?new Color(.22f,.7f,1):new Color(1,.58f,.18f);
            glow.range=blast<0?15:29;
            glow.intensity=blast<0?4+4*flash:15*(1-Ramp(2.58f,3.52f));
            if(blast<0)return;
            var side=(contactAt[1]-contactAt[0]).normalized;
            var normal=Vector3.Cross(side,Vector3.up).normalized;
            for(int i=0;i<sparks.Length;i++)
            {
                float u=blast/(.51f+.45f*(i%9)/8);
                if(u>=1)continue;
                var axis=side*Mathf.Cos(i*2.4f)+Vector3.up*Mathf.Sin(i*2.4f)+normal*(.55f*Mathf.Cos(i*4.1f));
                Stretch(sparks[i],hitCentre+axis*(blast*(24+i%25))-Vector3.up*(12*blast*blast),
                    axis-Vector3.up*blast,.118f*(1-u),2.6f*(1-u));
            }
        }

        public void Dispose()
        {
            slice.Dispose();
            refraction.Dispose();
            pressure.Dispose();
            if(Application.isPlaying)Object.Destroy(ribbon);else Object.DestroyImmediate(ribbon);
            fireworks?.Dispose();
            foreach(var m in materials)if(Application.isPlaying)Object.Destroy(m);else Object.DestroyImmediate(m);
            if(root) { if(Application.isPlaying)Object.Destroy(root.gameObject);else Object.DestroyImmediate(root.gameObject); }
        }
    }
}
