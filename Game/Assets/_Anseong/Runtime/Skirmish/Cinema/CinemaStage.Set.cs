using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        static readonly Vector3 boothPoint=V(107,19.5f,630);
        static readonly Quaternion boothRotation=Quaternion.LookRotation(V(53,0,9));
        Transform booth, console, shutter;
        readonly Transform[] displays=new Transform[4];
        Material fleet, security;
        public Mesh bayShell;
        public Material bayFinish;
        MeshFilter bayFilter;
        Mesh previousShell;
        Material[] previousFinish;
        bool fullBay;
        void SetBay(bool full)
        {
            if(!bayFilter||full==fullBay)return;
            fullBay=full;
            var r=bayFilter.GetComponent<Renderer>();
            bayFilter.sharedMesh=full?bayShell:previousShell;
            r.sharedMaterials=full?new[]{bayFinish}:previousFinish;
        }
        Light warm, blue, impact, alert, furnace;
        readonly List<GameObject> ruin=new List<GameObject>();
        readonly List<MeshFilter> facade=new List<MeshFilter>();
        readonly List<Mesh> torn=new List<Mesh>();
        ParticleSystem[] systems;
        float lastSimulation=-1f;
        bool closed;
        Material Mat(Shader shader,Color color,Texture texture=null)
        {
            var mat=new Material(shader);
            created.Add(mat);
            mat.color=color;
            if(texture)mat.mainTexture=texture;
            return mat;
        }

        Transform Group(string name,Transform parent,Vector3 p)
        {
            Transform g=new GameObject(name).transform;
            g.SetParent(parent,false);
            g.localPosition=p;
            return g;
        }

        Transform Piece(Transform parent,Vector3 p,Vector3 size,Material mat,bool panel=false)
        {
            var g=GameObject.CreatePrimitive(panel?PrimitiveType.Quad:PrimitiveType.Cube);
            g.name=panel?"Display":"Panel";
            var collider=g.GetComponent<Collider>();
            collider.enabled=false;
            if(Application.isPlaying)Destroy(collider);else DestroyImmediate(collider);
            var t=g.transform;
            t.SetParent(parent,false);t.localPosition=p;t.localScale=size;
            var r=g.GetComponent<Renderer>();
            r.sharedMaterial=mat;
            r.shadowCastingMode=ShadowCastingMode.Off;
            return t;
        }

        Light Lamp(Vector3 pos, Color c,float range)
        {
            var l=Group("Practical",set.transform,pos).gameObject.AddComponent<Light>();
            l.color=c;l.range=range;l.type=LightType.Point;l.shadows=LightShadows.None;
            l.renderMode=LightRenderMode.ForcePixel;l.intensity=0;
            return l;
        }

        void BuildSet()
        {
            var map=SceneManager.GetSceneByName("Steelworks35m_Showcase");
            var list=new List<ParticleSystem>();
            foreach(var root in map.GetRootGameObjects())
            {
                if(root.name=="B01_Hangar")
                {
                    foreach(var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if(!mf.sharedMesh || !mf.sharedMesh.name.StartsWith("B01_Hangar_Mesh0"))continue;
                        bayFilter=mf;previousShell=mf.sharedMesh;
                        previousFinish=mf.GetComponent<Renderer>().sharedMaterials;
                        break;
                    }
                }
                if(root.name=="SC_Crater")
                    foreach(Transform item in root.transform)
                        if(item.name!="Blast crater bowl" && item.gameObject.activeSelf)ruin.Add(item.gameObject);
                if(!root.name.StartsWith("SC_"))continue;
                foreach(var node in root.GetComponentsInChildren<Transform>(true))
                {
                    if(node.name=="Brick hall (blown open)")
                    {
                        foreach(var mf in node.GetComponentsInChildren<MeshFilter>())
                            if(mf.sharedMesh && mf.sharedMesh.name.StartsWith("SC_BrickHall_Blown"))
                            {facade.Add(mf);torn.Add(mf.sharedMesh);}
                    }
                    else if(node.name=="Blown hall rubble"||node.name=="Blown hall fire"||
                            node.name.StartsWith("Blown hall inside")||node.name.StartsWith("Throw chunk"))
                    {
                        if(node.gameObject.activeSelf)ruin.Add(node.gameObject);
                        if(node.name=="Blown hall fire")list.AddRange(node.GetComponentsInChildren<ParticleSystem>(true));
                    }
                }
            }
            systems=list.ToArray();
            Debug.Log("[Cinema] facade "+facade.Count+" wreckage "+ruin.Count+" particles "+systems.Length);
            warm=Lamp(V(262,18,660),new Color(1,.53f,.18f),59);
            furnace=Lamp(V(264,10,655),new Color(1,.36f,.07f),140);
            alert=Lamp(V(0,24,1),new Color(1,.18f,.035f),41);
            blue=Lamp(V(0,20,9),new Color(.81f,.89f,1),58);
            impact=Lamp(Strike+Vector3.back*4,new Color(1,.66f,.28f),39);
            var steel=Mat(steelShader,new Color(.15f,.19f,.23f));
            steel.SetFloat("_Metallic",.59f);
            var lift=new Material(shutterMaterial);
            created.Add(lift);
            lift.SetFloat("_Metallic",.12f);
            lift.DisableKeyword("_METALLICGLOSSMAP");
            lift.mainTextureScale=new Vector2(1,.56f);
            lift.mainTextureOffset=new Vector2(0,.012f);
            shutter=Group("Fabrication bay · north shutter",set.transform,V(0,0,3.4f));
            for(int y=0;y<3;y++)for(int side=-1;side<=1;side+=2)
            {
                var sheet=Piece(shutter,V(side*6.25f,6.25f+12.5f*y,0),V(12.5f,12.5f,1),lift,true);
                sheet.localRotation=Quaternion.Euler(0,180,0);
            }
            Piece(shutter,V(0,.22f,.03f),V(25,.48f,.44f),steel);
            foreach(int side in new[]{-1,1})Piece(set.transform,V(side*12.72f,18.75f,3.55f),V(.94f,37.5f,.94f),steel);
            Piece(set.transform,V(0,38.7f,3.7f),V(27,2.85f,2.95f),steel);
            BuildRoom(steel);
            BuildBurst();
        }

        void Hall(bool intactNow)
        {
            if(closed==intactNow)return;
            closed=intactNow;
            for(int i=0;i<facade.Count;i++)if(facade[i])facade[i].sharedMesh=closed?intact:torn[i];
            foreach(var go in ruin)if(go)go.SetActive(!closed);
        }

        // The security feed is an open portal onto the actual yard. The binocular
        // image stays in place while the control booth is revealed around it.
        void BuildRoom(Material steel)
        {
            booth=Group("Dispatch · live observation bay",set.transform,boothPoint);
            booth.rotation=boothRotation;
            console=Group("Console",booth,Vector3.zero);
            var dark=Mat(steelShader,new Color(.032f,.055f,.082f));
            var trim=Mat(steelShader,new Color(.085f,.11f,.14f));
            var ice=Mat(panelShader,new Color(.14f,.65f,1.25f));
            var amber=Mat(panelShader,new Color(1.28f,.47f,.08f));
            var white=Mat(panelShader,new Color(.6f,.86f,1.1f));
            var black=Mat(panelShader,new Color(.009f,.02f,.03f));
            security=Mat(panelShader,Color.white,panels[0]);security.SetFloat("_Mode",1);
            fleet=Mat(panelShader,Color.white,panels[3]);
            const float width=4.88f, height=2.745f, depth=3.42f;
            for(int i=0;i<4;i++)
            {
                var slot=displays[i]=Group("Channel "+i,booth,V(i*5,0,depth));
                var mat=i==0?security:i==3?fleet:Mat(panelShader,Color.white,panels[i]);
                if(i!=0)Piece(slot,V(0,0,.056f),V(width+.1f,height+.15f,.1f),black);
                Piece(slot,V(0,0,-.01f),V(width,height,1),mat,true);
                foreach(float side in new[]{-1f,1f})
                {
                    Piece(slot,V(0,side*1.41f,0),V(5,.09f,.13f),trim);
                    Piece(slot,V(side*2.48f,0,0),V(.08f,2.79f,.13f),steel);
                    Piece(slot,V(side*1.7f,1.413f,-.07f),V(1.15f,.012f,.01f),ice);
                }
            }
            foreach(float side in new[]{-1f,1f})
            {
                Piece(console,V(0,side*2.65f,3.59f),V(24,2.45f,.25f),dark);
                Piece(console,V(side*7.57f,0,3.7f),V(9.8f,4,.27f),dark);
                Piece(console,V(side*4.9f,0,-.15f),V(.23f,7,8),trim);
                Piece(console,V(0,side*2.36f,-.4f),V(12,.21f,9),dark);
                Piece(console,V(side*2.46f,.06f,3.12f),V(.22f,5,.34f),steel);
                Piece(console,V(side*2.46f,.06f,2.93f),V(.024f,4.6f,.02f),ice);
                var flanking=Group("Auxiliary",console,V(side*3.44f,0,2.23f));
                flanking.localRotation=Quaternion.Euler(0,side*48,0);
                for(int i=0;i<3;i++)
                {
                    var p=V(0,(i-1)*1.16f,0);
                    Piece(flanking,p,V(2.05f,1.15f,.16f),black);
                    Piece(flanking,p-V(0,0,.09f),V(1.94f,1.09f,1),Mat(panelShader,new Color(.46f,.64f,.82f),panels[1+(i+(side>0?0:1))%3]),true);
                }
                for(int i=0;i<4;i++)
                {
                    Piece(console,V(side*1.8f,2.22f,2.3f-i*1.68f),V(2.73f,.06f,.07f),i==0?white:ice);
                    Piece(console,V(side*3.47f,.32f,-1.2f-i*.68f),V(.08f,2.35f,.03f),ice);
                }
            }
            Piece(console,V(0,.3f,-4.35f),V(12,7,.32f),dark);
            var desk=Group("Operations desk",console,V(0,-1.18f,1.79f));
            desk.localRotation=Quaternion.Euler(-23,0,0);
            Piece(desk,Vector3.zero,V(7,.25f,1.67f),trim);
            Piece(desk,V(0,.13f,.79f),V(6.8f,.03f,.027f),ice);
            for(int i=-3;i<=3;i++)
            {
                var p=V(i*.93f,.15f,0);
                Piece(desk,p,V(.9f,.055f,1.28f),dark);
                if(i%2==0)
                {
                    var m=Piece(desk,p+V(0,.04f,.22f),V(.83f,.47f,1),Mat(panelShader,Color.white,panels[1+Mathf.Abs(i)]),true);
                    m.localRotation=Quaternion.Euler(90,0,0);
                }
                for(int j=0;j<24;j++)
                {
                    var q=p+V((j%8-3.5f)*.096f,.053f,(j/8)*.118f-.5f);
                    Piece(desk,q,V(.071f,.042f,.074f),j%11==0?amber:(j+i)%4==0?ice:steel);
                }
            }
            var glow=Lamp(boothPoint+boothRotation*V(0,.68f,1.1f),new Color(.23f,.63f,1),6.6f);
            glow.transform.SetParent(console,true);
            glow.intensity=2.4f;
        }

        void SetTime(float t)
        {
            Hall(t<1.94f);
            if(!Application.isPlaying)
            {
                // Restarting with an automatic seed every frame makes the smoke
                // flicker. Advance the same plume on the edit-mode movie clock.
                if(closed || t>=40.6f)lastSimulation=-1f;
                else
                {
                    float age=t-1.94f;
                    bool restart=lastSimulation<0 || age<lastSimulation;
                    float dt=restart?age:age-lastSimulation;
                    for(int i=0;i<systems.Length;i++)
                    {
                        var ps=systems[i];
                        if(restart)
                        {
                            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                            ps.useAutoRandomSeed=false;
                            ps.randomSeed=(uint)(371+i);
                        }
                        if(dt>0 || restart)ps.Simulate(dt,false,restart,dt>.09f);
                    }
                    lastSimulation=age;
                }
            }
            bool dispatch=t>=28.12f && t<40.6f;
            booth.gameObject.SetActive(dispatch);
            if(dispatch)
            {
                // Start the console below the headset's peripheral field. The
                // yard, actor, camera and stereo baseline stay fixed throughout.
                float show=S(28.12f,30.72f,t);
                float span=1.07f+5.93f*(1-show)*(1-show);
                booth.localScale=V(span,span,1);
                console.localPosition=V(0,0,.34f*(1-show));
                float scroll=S(32.1f,32.94f,t)+S(34,34.64f,t)+S(35.58f,36.33f,t);
                for(int i=0;i<4;i++)displays[i].localPosition=V(5*(i-scroll),0,3.42f);
                fleet.mainTexture=panels[t>=37.71f?4:3];
                security.SetFloat("_Signal",show);
            }
            float roll=S(41.28f,43.28f,t);
            shutter.localScale=V(1,1-roll,1);
            shutter.position=V(0,37.5f*roll,3.4f);
            shutter.gameObject.SetActive(roll<.998f);
            float heat=(t>1.93f && t<28.6f)?1f:0f;
            warm.intensity=heat*(1.8f+.18f*Mathf.Sin(t*18));
            furnace.intensity=heat*(.65f+16*Mathf.Exp(-Mathf.Max(0,t-1.94f)*5.6f));
            bool bay=t>=40.6f&&t<49.15f;
            SetBay(bay);
            alert.intensity=bay?2.2f*Mathf.Pow(.5f+.5f*Mathf.Sin(t*7),3):0;
            blue.intensity=bay?.13f+.68f*roll:0;
            impact.intensity=2.55f*S(50.54f,50.66f,t)*(1-S(53.27f,53.58f,t))*(.81f+.19f*Mathf.Sin(t*39));
            Burst(t);
        }
    }
}
