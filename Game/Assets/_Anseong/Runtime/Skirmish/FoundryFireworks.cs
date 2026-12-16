using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    // Final salute over the yard. A single stereo draw, sampled on the collapse animation clock.
    internal sealed class FoundryFireworks
    {
        const int Count=84;
        public const float Duration=6.6f;
        static readonly Color Gold=new Color(1,.31f,.018f);
        static readonly Color Cyan=new Color(.005f,.45f,1);
        static readonly Color Pearl=new Color(1,.86f,.49f);
        static readonly (float delay, Vector3 center, float speed, Color color)[] Blooms={
            (.86f,new Vector3(-29,23,83),27,Gold),
            (1.36f,new Vector3(28,26,86),28,Cyan),
            (2.15f,new Vector3(-5,32,94),34,Pearl),
            (3.1f,new Vector3(-44,21,90),23,Cyan),
            (3.34f,new Vector3(45,20,87),24,Gold),
            (4.02f,new Vector3(-21,27,78),29,Gold),
            (4.21f,new Vector3(21,30,80),29,Cyan),
            (4.58f,new Vector3(0,19,84),20,Pearl)
        };
        readonly Transform root;
        readonly Mesh mesh;
        readonly Material material;
        readonly List<Vector3> positions=new List<Vector3>(16384);
        readonly List<Color> colors=new List<Color>(16384);
        readonly List<Vector2> uv=new List<Vector2>(16384);
        readonly List<int> indices=new List<int>(24576);
        readonly Vector3[] directions=new Vector3[Count];

        public FoundryFireworks(Transform parent,Shader shader)
        {
            var obj=new GameObject("Victory | yard lights");
            root=obj.transform;
            root.SetParent(parent,false);
            mesh=new Mesh { name="Salute" };
            mesh.MarkDynamic();
            material=new Material(shader);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            for(int i=0;i<Count;i++)
            {
                float y=1-2*(i+.5f)/Count;
                float r=Mathf.Sqrt(1-y*y);
                directions[i]=new Vector3(r*Mathf.Cos(2.4f*i),y,r*Mathf.Sin(2.4f*i))*(.66f+.34f*Mathf.Repeat(i*.381f,1));
            }
            Hide();
        }

        public void Hide() => root.gameObject.SetActive(false);
        public void Dispose()
        {
            if (Application.isPlaying) { Object.Destroy(mesh); Object.Destroy(material); }
            else { Object.DestroyImmediate(mesh); Object.DestroyImmediate(material); }
        }

        void Strip(Vector3 a,Vector3 b,Vector3 offset,Color tint,float power,float tail,bool spot)
        {
            int first=positions.Count;
            positions.Add(a-offset);positions.Add(a+offset);positions.Add(b+offset);positions.Add(b-offset);
            float y=spot?1:0;
            uv.Add(new Vector2(-1,y));uv.Add(new Vector2(1,y));uv.Add(new Vector2(1,-y));uv.Add(new Vector2(-1,-y));
            tint.a=power;colors.Add(tint);colors.Add(tint);
            tint.a=tail;colors.Add(tint);colors.Add(tint);
            indices.Add(first);indices.Add(first+1);indices.Add(first+2);
            indices.Add(first);indices.Add(first+2);indices.Add(first+3);
        }
        void Star(Vector3 pos,float size,Color tint,float strength)
        {
            Strip(pos+Vector3.up*size,pos-Vector3.up*size,Vector3.right*size,tint,strength,strength,true);
        }
        void Streak(Vector3 a,Vector3 b,float size,Color color,float power,float tail)
        {
            var d=b-a;
            var normal=new Vector3(-d.y,d.x,0).normalized;
            Strip(a,b,normal*size,color,power,tail,false);
        }
        static Vector3 Drift(Vector3 start,Vector3 velocity,float t) =>
            start+velocity*((1-Mathf.Exp(-1.25f*t))*.8f)+Vector3.down*(3.7f*t*t);

        public void Draw(float time,Vector3 eye,Quaternion body)
        {
            if (time<0 || time>=Duration) { Hide(); return; }
            if (!root.gameObject.activeSelf)
            {
                root.SetPositionAndRotation(eye,body);
                root.gameObject.SetActive(true);
            }
            positions.Clear();colors.Clear();uv.Clear();indices.Clear();
            foreach(var bloom in Blooms)
            {
                float t=time-bloom.delay;
                if (t<-.83f || t>=1.85f) continue;
                Vector3 center=bloom.center;
                if (t<0)
                {
                    float u=-t/.83f;
                    Vector3 start=new Vector3(center.x*.85f,-17,center.z);
                    Vector3 top=Vector3.Lerp(center,start,u*(.32f+.68f*u));
                    Streak(top,Vector3.Lerp(top,start,.42f),.25f,Pearl,.84f,0);
                    Star(top,.78f,Gold,1);
                    continue;
                }
                Star(center,5+t*26,bloom.color,.52f*(1-Mathf.SmoothStep(0,1,t/.34f)));
                for(int i=0;i<Count;i++)
                {
                    float life=1.16f+.69f*Mathf.Repeat(i*.719f,1);
                    if(t>=life)continue;
                    Vector3 speed=directions[i]*bloom.speed;
                    float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,life,t));
                    float energy=fade*(.83f+.17f*Mathf.Sin(i*29+t*17));
                    Color tint=i%6==0 ? Pearl : bloom.color;
                    Vector3 tip=Drift(center,speed,t);
                    Star(tip,.67f,tint,energy);
                    var a=tip;
                    const int segments=5;
                    for(int j=0;j<segments;j++)
                    {
                        float trail=Mathf.Min(.46f,t)/segments;
                        var b=Drift(center,speed,t-trail*(j+1));
                        Streak(a,b,.38f-.035f*j,tint,energy*(1-.2f*j),energy*(.8f-.2f*j));
                        a=b;
                    }
                }
            }
            mesh.Clear(false);
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
        }
    }
}
