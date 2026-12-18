using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    // 한 메시 안에 빛의 중심과 가장자리를 그린다. 훈련과 실전의 절단면은 같은 효과다.
    internal sealed class FoundryLight : System.IDisposable
    {
        internal readonly Mesh mesh = new Mesh { name="Light strokes" };
        internal readonly Material material = new Material(Resources.Load<Shader>("FoundryLight"));
        readonly List<Vector3> vertices = new List<Vector3>(2048);
        readonly List<Color> colors = new List<Color>(2048);
        readonly List<int> indices = new List<int>(4096);
        internal FoundryLight() => mesh.MarkDynamic();
        internal void Begin()
        {
            vertices.Clear();
            colors.Clear();
            indices.Clear();
        }

        void Pair(Vector3 a, Vector3 b, Color c)
        {
            vertices.Add(a); vertices.Add(b);
            colors.Add(c); colors.Add(c);
        }

        internal void Line(Vector3 a, Vector3 b, float width, Color color, bool taper=false)
        {
            Vector3 side = Vector3.Cross(b-a,Vector3.forward).normalized*width;
            Vector3 tip = taper ? Vector3.zero : side;
            int start=vertices.Count;
            Pair(a-tip,b-tip,Color.clear);
            Pair(a,b,color);
            Pair(a+tip,b+tip,Color.clear);
            if (taper)
            {
                Vector3 middle=(a+b)*.5f;
                vertices[start]=middle-side;
                vertices[start+4]=middle+side;
            }
            Connect(start);
        }

        void Connect(int start)
        {
            for(int i=start;i<=start+2;i+=2)
            {
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
                indices.Add(i+1); indices.Add(i+3); indices.Add(i+2);
            }
        }

        internal void Circle(Vector3 at,float radius,float width,Color color,int sides=48,float gap=0)
        {
            Vector3 Radial(float n)
            {
                float angle=2*Mathf.PI*n/sides;
                return new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            }
            for(int i=0;i<sides;i++)
            {
                Vector3 a=Radial(i), b=Radial(i+1-gap);
                int start=vertices.Count;
                float inner=Mathf.Max(0,radius-width);
                Pair(at+a*inner,at+b*inner,Color.clear);
                Pair(at+a*radius,at+b*radius,color);
                Pair(at+a*(radius+width),at+b*(radius+width),Color.clear);
                Connect(start);
            }
        }

        // A pressure front has a sharp lip and a broad, turbulent wake.
        internal void Front(Vector3 center,float radius,float width,float phase,Color hue)
        {
            const int count=112;
            Vector3 inside=default,edge=default,outside=default;
            for(int i=0;i<=count;i++)
            {
                float a=i*(2*Mathf.PI/count);
                Vector3 ray=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                float curl=Mathf.Sin(7*a+phase*5)+.47f*Mathf.Sin(13*a-phase*8)+.23f*Mathf.Cos(29*a+phase*7);
                float r=radius*(1+.027f*curl);
                var lip=center+ray*r;
                var wake=lip-ray*width*(1.25f+.46f*curl);
                var front=lip+ray*width*(.36f+.16f*curl);
                if(i>0)
                {
                    int first=vertices.Count;
                    Pair(inside,wake,Color.clear);
                    Pair(edge,lip,hue*(.78f+.26f*curl));
                    Pair(outside,front,Color.clear);
                    Connect(first);
                }
                inside=wake; edge=lip; outside=front;
            }
        }

        internal const float CutLife=.55f;
        internal void Cut(Vector3 center, Vector2 swing, float size, float age)
        {
            float t=Mathf.Clamp01(age/CutLife);
            float reach=size*(.52f+.55f*Mathf.SmoothStep(0,1,t*5));
            float fade=(1-t)*(1-t);
            Vector3 axis=swing.sqrMagnitude<.001f ? new Vector3(-.8f,-.6f,0) : (Vector3)swing.normalized;
            Vector3 normal=new Vector3(-axis.y,axis.x,0);
            Color cyan=new Color(.025f,.57f,1,fade);
            Vector3 end=center+axis*reach;
            Vector3 start=center-axis*reach*.8f;
            Line(start,end,size*.105f,cyan,true);
            Line(start,end,size*.021f,new Color(1,1,1,fade*2),true);
            for(int i=-1;i<=1;i+=2)
            {
                Vector3 split=normal*(i*size*(.017f+.07f*t));
                Line(start+split,center+axis*(reach*.64f)+split,size*.011f,cyan,true);
            }
            for(int i=0;i<14;i++)
            {
                Vector3 dir=(i%2==0?1:-1)*axis+normal*Mathf.Sin(7.2f*i)*.68f;
                Vector3 head=center+dir*(size*(t+.07f)*(1+i%5*.36f));
                Line(head-dir*size*.17f,head,size*.009f,new Color(.6f,.95f,1,fade),true);
            }
        }

        internal void End()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
        }

        public void Dispose()
        {
            if(Application.isPlaying) { Object.Destroy(material); Object.Destroy(mesh); }
            else { Object.DestroyImmediate(material); Object.DestroyImmediate(mesh); }
        }
    }
}
