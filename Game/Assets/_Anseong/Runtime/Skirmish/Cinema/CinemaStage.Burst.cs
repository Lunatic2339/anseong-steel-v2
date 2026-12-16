using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    public sealed partial class CinemaStage
    {
        struct Fragment
        {
            public Transform part;
            public Vector3 start, velocity, spin;
            public float delay, landing;
        }
        readonly Fragment[] chips=new Fragment[86];
        Mesh mist;
        const int Capacity=550;
        readonly Vector3[] vertices=new Vector3[4*Capacity];
        readonly Color[] tint=new Color[4*Capacity];
        readonly Vector2[] uv=new Vector2[4*Capacity];
        readonly int[] indices=new int[6*Capacity];
        int count;
        static float N(int i)=>Mathf.Repeat(Mathf.Sin(i*127.61f+43.11f)*7241.93f,1);

        void BuildBurst()
        {
            var brick=Mat(steelShader,new Color(.32f,.124f,.068f));
            var iron=Mat(steelShader,new Color(.16f,.18f,.18f));
            for(int i=0;i<chips.Length;i++)
            {
                var dir=V(-6-N(30+i)*27,4+N(i*13)*20,(N(i*7)-.5f)*36);
                float h=3+N(i*3)*22;
                float radius=.2f+N(i)*1.8f;
                chips[i]=new Fragment{
                    part=Piece(set.transform,Vector3.zero,V(.24f+radius*.22f,radius*(i%7==0?4.4f:1.23f),radius),i%5==0?iron:brick),
                    start=V(271,h,649+N(i*11)*22),velocity=dir,
                    spin=V(N(i),N(i+42),N(i+11))*380,
                    delay=N(i)*.3f,landing=(dir.y+Mathf.Sqrt(dir.y*dir.y+2*26*h))/26
                };
            }
            mist=new Mesh{name="Opening · plume and spark ribbons"};
            created.Add(mist);
            mist.MarkDynamic();
            var cloud=Group("Airborne dust",set.transform,Vector3.zero);
            cloud.gameObject.AddComponent<MeshFilter>().sharedMesh=mist;
            var renderer=cloud.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=Mat(cloudShader,Color.white);
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            for(int i=0;i<Capacity;i++)
            {
                int n=4*i,j=6*i;
                uv[n]=V(-1,-1,0);uv[n+1]=V(1,-1,0);uv[n+2]=V(1,1,0);uv[n+3]=V(-1,1,0);
                indices[j]=n;indices[j+1]=n+1;indices[j+2]=n+2;
                indices[j+3]=n;indices[j+4]=n+2;indices[j+5]=n+3;
            }
            mist.vertices=vertices;mist.uv=uv;
            mist.colors=tint;
            mist.triangles=indices;
        }
        void Puff(Vector3 center,float radius,Color color,Vector3 streak=default)
        {
            if(count>=Capacity || color.a<.002f)return;
            int k=4*count++;
            var to=Viewpoint-center;
            bool line=streak.sqrMagnitude>.0001f;
            var across=Vector3.Cross(to,line?streak:Vector3.up).normalized*radius;
            var along=line?streak:Vector3.Cross(across,to).normalized*radius;
            vertices[k]=center-across-along;vertices[k+1]=center+across-along;
            vertices[k+2]=center+across+along;vertices[k+3]=center-across+along;
            for(int j=0;j<4;j++)tint[k+j]=color;
        }

        void Shadow(Vector3 at,float r,float alpha)
        {
            int index=4*count;
            Puff(at,r,new Color(.002f,.004f,.009f,alpha));
            if(count*4==index)return;
            at.y=.065f;
            vertices[index]=at+V(-r,0,-r);
            vertices[index+1]=at+V(r,0,-r);
            vertices[index+2]=at+V(r,0,r);
            vertices[index+3]=at+V(-r,0,r);
        }

        void Burst(float t)
        {
            count=0;
            float age=t-1.94f;
            if((t>13.2f && t<40.6f)||t>=49.15f)
            {
                Shadow(giant.position,16,.45f);
                Shadow(lf.position+giant.forward*1.4f,7,.72f);
                Shadow(rf.position+giant.forward*1.4f,7,.72f);
            }
            if(t>=40.6f)
            {
                Shadow(pilot.position,16,.44f);
                foreach(var leg in legs)Shadow(leg.Sole+pilot.forward*2.4f,8,.69f);
            }
            foreach(var p in chips)
            {
                float u=age-p.delay;
                bool visible=u>=0 && u<p.landing+.37f;
                if(p.part.gameObject.activeSelf!=visible)p.part.gameObject.SetActive(visible);
                if(!visible)continue;
                float k=Mathf.Min(p.landing,u);
                var pos=p.start+p.velocity*k-Vector3.up*(13*k*k);
                p.part.SetPositionAndRotation(pos,Quaternion.Euler(p.spin*k));
                if(u>p.landing)p.part.position+=Vector3.down*(7*(u-p.landing));
            }
            if(t>1.55f&&age<.05f)
            {
                var tip=Vector3.Lerp(V(-31,197,596),V(272,15,660),Mathf.InverseLerp(1.55f,1.94f,t));
                Puff(tip,3.6f,new Color(10,4,1,.96f));
                Puff(tip+V(-22,13,-5),1,new Color(9,4,1,.84f),V(-25,15,-5));
            }
            if(age>0&&age<38.65f)
            {
                if(age<2)Puff(V(266,13,659),38+age*44,new Color(7,2,.38f,Mathf.Exp(-age*3.8f)));
                for(int i=0;i<96;i++)
                {
                    float u=age-i*.115f;
                    if(u<0)break;
                    u=Mathf.Repeat(u,11.04f);
                    var at=V(267+N(i+9)*12+u*2.6f,6+u*9,653+N(i*13)*12-u*.9f+2*Mathf.Sin(2*u+i));
                    float c=.018f+N(41+i)*.052f;
                    Puff(at,4+N(i)*5+u*1.3f,new Color(c,c,c*1.1f,.64f*(1-S(5,11,u))));
                }
                for(int i=0;i<60;i++)
                {
                    float u=Mathf.Repeat(age*1.02f+i*.134f,1);
                    var at=V(258+N(i)*14,1+u*12,650+N(i+55)*19);
                    Puff(at,(1-u)*3.6f+.35f,new Color(3.6f,.92f,.07f,.35f*(1-u)));
                }
                if(age<5)
                    for(int i=0;i<70;i++)
                    {
                        float radius=(1-Mathf.Exp(-age*1.6f))*(6+N(i)*36);
                        var q=V(269-Mathf.Abs(Mathf.Cos(i))*radius,.7f+N(i+2)*age*3,660+Mathf.Sin(i)*radius);
                        Puff(q,5+age*3,new Color(.26f,.205f,.156f,.47f*(1-S(.35f,4.8f,age))));
                    }
                for(int i=0;i<120;i++)
                {
                    float u=Mathf.Repeat(age*.75f+N(i*4),1);
                    Puff(V(256+N(i+20)*16-u*6,2+u*13,647+N(i+4)*23),.09f,new Color(13,3,.05f,1-u),V(-.05f,.27f,0));
                }
            }
            if(t>44.5f&&t<49.14f)
                for(int i=0;i<55;i++)
                {
                    float u=Mathf.Repeat(.61f*t+N(i),1);
                    Puff(V((N(21+i)-.5f)*(9+u*17),.1f+u*1.4f,pilot.position.z-2-3*u+N(i+40)*4),
                        .55f+u*1.7f,new Color(.32f,.33f,.34f,.16f*(1-u)));
                }
            if(t>50.54f&&t<54.25f)
            {
                float size=S(50.54f,50.66f,t)*(1-S(53.29f,53.55f,t));
                var at=Strike+V(0,-1.1f+.18f*Mathf.Sin(t*26),-3.75f);
                Puff(at,5.35f,new Color(3.1f,1.24f,.25f,(.28f+.11f*Mathf.Sin(t*44))*size));
                Puff(at,1.26f,new Color(12,6,2,size));
                for(int i=0;i<127;i++)
                {
                    float u=Mathf.Repeat((t-50.54f)*1.63f+N(i*7),1);
                    float start=t-u/1.63f;
                    if(start<50.54f||start>53.46f)continue;
                    var v=V((N(i+14)-.5f)*36,(N(i+55)-.47f)*21,-3-N(i)*6);
                    Puff(at+v*u-Vector3.up*(7*u*u),.108f,new Color(12,3.3f,.32f,1-u),v*.037f);
                }
            }
            mist.vertices=vertices;mist.colors=tint;
            mist.SetTriangles(indices,0,6*count,0,false);
            mist.bounds=new Bounds(t<40.6f?V(207,30,660):t<49.15f?V(0,16,0):Strike,Vector3.one*235);
        }
    }
}
