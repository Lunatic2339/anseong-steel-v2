using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    /// <summary>Fixed pools. The presentation follows the same clock as the attack and replay.</summary>
    internal sealed class FoundryEffects : IDisposable
    {
        readonly Transform arena, root, shot, charge, tracer, dust, shadow;
        readonly Transform[] jets=new Transform[2];
        readonly Material[] fire=new Material[2];
        readonly Material dustTone, shadowTone;
        readonly Light[] wash=new Light[2];
        static readonly int Power=Shader.PropertyToID("_Power"), Clock=Shader.PropertyToID("_Clock");
        Vector3 takeoff, touchdown;
        float ringStart=-10;
        int launched=-1, landed=-1;
        readonly Transform[] sparks=new Transform[46], chips=new Transform[11];
        readonly List<Material> materials=new List<Material>();
        readonly Light glow;
        Vector3 launch, target, impact;
        float burst, fracture;
        bool fired, fractured, crashed;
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
            shot=Part("Pulse",white);charge=Part("Chamber",ember);
            tracer=Part("Wake",ember,PrimitiveType.Capsule);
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
            dustTone=Layer(2);
            shadowTone=Layer(3);
            dust=Part("Air wash",dustTone,PrimitiveType.Quad);
            shadow=Part("Airborne shadow",shadowTone,PrimitiveType.Quad);
            dust.rotation=shadow.rotation=Quaternion.Euler(90,0,0);
            dust.localScale=new Vector3(46,46,1);
            shadow.localScale=new Vector3(28,24,1);
            for(int i=0;i<sparks.Length;i++)sparks[i]=Part("Spark",i%4==0?white:ember,PrimitiveType.Cube);
            for(int i=0;i<chips.Length;i++)chips[i]=Part("Fragment",i%2==0?slate:silver,PrimitiveType.Cube);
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
            fired=fractured=crashed=false;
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
        public void Show(FoundryDuel d,FoundryRig rig,Vector3 eye,float time,float wallAge,Vector3? site)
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
            Vector3 ground=arena.TransformPoint(d.Boss.x,.085f,d.Boss.y);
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
            bool ranged=d.Clip=="ranged";
            float build=ranged && t<FoundryDuel.ShotStart ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1.58f,t)):0;
            Stretch(charge,rig.Muzzle,Vector3.up,2.58f*build,2.58f*build);
            if(d.Flying && !fired)
            {
                launch=rig.Muzzle;
                target=arena.TransformPoint(d.Aim.x,25,d.Aim.y);
            }
            fired=d.Flying;
            float f=Mathf.InverseLerp(FoundryDuel.ShotStart,FoundryDuel.ShotEnd,t);
            Vector3 p=Vector3.Lerp(launch,target,f);
            Vector3 tail=(launch-target).normalized;
            Stretch(shot,p,Vector3.up,1.85f,d.Flying?1.85f:0);
            Stretch(tracer,p+tail*2.2f,tail,.71f,d.Flying?1.97f:0);
            bool crash=!crashed && wallAge>=0 && site.HasValue;
            if(crash)crashed=true;
            bool snap=breaking && !fractured && t>=timing.snap;
            if(snap)
            {
                fractured=true;fracture=time;
                shardStart=rig.Tip;
                shardFacing=cam;
            }
            // Emit once even when a long frame crosses a contact marker.
            int beat=breaking && t>=timing.clash && t<timing.snap
                ? (d.Extended && t>=11.35f?3:d.Extended && t>=9.67f?2:1) : 0;
            bool contact=beat>grind;
            if(contact)grind=beat;
            if(crash || snap || d.Blocked || d.Countered || d.Struck || contact)
            {
                burst=time;
                impact=crash?site.Value:snap?shardStart:d.Countered?rig.Chest-cam*Vector3.forward*3:breaking?rig.Tip:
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
                var v=new Vector3(i*.59f-3,3+i*.31f,2+.25f*i);
                Stretch(chips[i],shardStart+shardFacing*(v*a+Vector3.down*21*a*a),shardFacing*new Vector3(Mathf.Sin(i*4+a*11),.38f,Mathf.Cos(i*7+a*15)),.101f,.46f+.146f*(i%5));
            }
            glow.transform.position=d.Flying?p:build>0?rig.Muzzle:impact;
            glow.intensity=d.Flying?8:build>0?build*12:Mathf.Max(0,1-age*5)*9;
        }
        public void Dispose()
        {
            foreach(var m in materials)if(Application.isPlaying)Object.Destroy(m);else Object.DestroyImmediate(m);
            if(root) { if(Application.isPlaying)Object.Destroy(root.gameObject);else Object.DestroyImmediate(root.gameObject); }
        }
    }
}
