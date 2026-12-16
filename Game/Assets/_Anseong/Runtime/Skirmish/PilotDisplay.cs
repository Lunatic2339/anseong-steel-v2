using System.Collections.Generic;
using UnityEngine;
using Hint = Anseong.Skirmish.PilotHandGuide.Hint;

namespace Anseong.Skirmish
{
    // 1672 x 940.5 시안의 각도를 유지한다. 프레임은 조종석 앞에, 두 링은 각 손의 실제 깊이에 놓는다.
    internal sealed class PilotDisplay
    {
        const float X = 836f, Y = 470.25f, Depth = 1.05f;
        static readonly float Lens = Y / Mathf.Tan(39f * Mathf.Deg2Rad);
        static readonly Quaternion Tilt = Quaternion.Euler(14,0,0);
        static readonly Quaternion Inverse = Quaternion.Inverse(Tilt);
        readonly List<Vector3> points = new List<Vector3>(96);
        readonly List<Vector2> uvs = new List<Vector2>(96);
        readonly List<Vector4> dials = new List<Vector4>(96);
        readonly List<int> triangles = new List<int>(144);
        internal readonly Mesh mesh = new Mesh { name = "Pilot | stereo guide" };

        internal PilotDisplay() => mesh.MarkDynamic();

        // 4096 x 2048 투명 아틀라스. 한 메시로 그리되 깊이가 다른 좌우 안내가 같은 평면에 붙지 않게 한다.
        void Panel(float u, float v, float w, float h, float x, float y, float z,
            float width, float height, float angle = 0f, Vector4 dial = default)
        {
            int j = points.Count;
            var c = new Vector3(x-X,Y-y,Lens);
            var a = new Vector3(Mathf.Cos(angle),-Mathf.Sin(angle),0) * (.5f*width);
            var b = new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0) * (.5f*height);
            float factor = z / Lens;
            points.Add(Tilt * ((c-a-b)*factor)); points.Add(Tilt * ((c+a-b)*factor));
            points.Add(Tilt * ((c+a+b)*factor)); points.Add(Tilt * ((c-a+b)*factor));
            float l=(u+.5f)/4096, r=(u+w-.5f)/4096, bottom=1-(v+h-.5f)/2048, top=1-(v+.5f)/2048;
            uvs.Add(new Vector2(l,bottom)); uvs.Add(new Vector2(r,bottom));
            uvs.Add(new Vector2(r,top)); uvs.Add(new Vector2(l,top));
            for(int n=0;n<4;n++) dials.Add(dial);
            triangles.Add(j); triangles.Add(j+2); triangles.Add(j+1);
            triangles.Add(j); triangles.Add(j+3); triangles.Add(j+2);
        }

        static Vector3 Project(Vector3 local)
        {
            var p = Inverse*local;
            float d = Mathf.Max(.04f,p.z);
            return new Vector3(X+Lens*p.x/d,Y-Lens*p.y/d,d);
        }

        // r은 위치에 따라 달라지지만 눈금과 선 두께는 시야각 기준으로 유지한다.
        void Ring(Vector3 p, float r, float angle, float locked, bool linked)
        {
            float size=2*(r+46);
            Panel(0,0,4096,2048,p.x,p.y,p.z,size,size,0,new Vector4(r,angle,locked,linked?1:0));
        }

        void Hand(PilotHandGuide g, int step, bool deviceWait)
        {
            bool linked = step==2, ready = g.Ready || linked || deviceWait;
            var target = Project(g.goal);
            var hand = Project(g.grip);
            float r = Mathf.Clamp(Lens*.1f/target.z,87,step==0 ? 151 : 184);
            float angle = Time.unscaledTime*.65f;
            if (ready && g.Tracked)
            {
                r = Mathf.Clamp(Lens*.106f/hand.z,r*.84f,r*1.12f);
                float settled = Mathf.SmoothStep(0,1,(Time.unscaledTime-g.since)/.38f);
                float locked = linked || deviceWait ? 1 : step==0 ? settled : settled*.16f;
                Ring(hand,r,angle*g.side,locked,linked);
            }
            else
            {
                Ring(target,r,angle,-1,false);
                if (g.Tracked)
                {
                    bool outside = hand.x<50 || hand.x>1622 || hand.y<52 || hand.y>880 || hand.z<.075f;
                    hand.x = Mathf.Clamp(hand.x,110,1562);
                    hand.y = Mathf.Clamp(hand.y,108,815);
                    hand.z = Mathf.Max(hand.z,.2f);
                    float size = (outside ? 27 : Mathf.Clamp(Lens*.075f/hand.z,55,139))*512/(110*1.68f);
                    Panel(3552,1024,512,512,hand.x,hand.y,hand.z,size,size);
                    Vector2 d = target - hand;
                    if (d.magnitude>46)
                    {
                        float axis = Mathf.Atan2(d.y,d.x);
                        var mid = (target+hand)*.5f;
                        Panel(3040,1664,512,64,mid.x,mid.y,mid.z,d.magnitude-24,56,axis);
                        var dot = Vector3.Lerp(hand,target,.1f+.8f*Mathf.Repeat(Time.unscaledTime*.76f,1));
                        Panel(3040,1552,256,96,dot.x,dot.y,dot.z,256,96,axis);
                    }
                }
            }
            Hint label = linked ? Hint.Linked : deviceWait ? Hint.Hold : g.tip;
            int tile = (int)label*2+(g.side>0?1:0);
            Panel(1100+tile%6*304,960+tile/6*180,304,180,X+g.side*(step==0?445:556),425,Depth,304,180);
        }

        internal void Build(int step, PilotHandGuide left, PilotHandGuide right, bool paused, bool assist = false)
        {
            points.Clear(); uvs.Clear(); triangles.Clear(); dials.Clear();
            Panel(0,0,1672,942,X,Y,Depth,1672,942);
            if (!assist) Panel(1728,step*320,1232,320,X,195,Depth,1232,320);
            bool wait = SkirmishLocalInput.CalibrationDeviceWait;
            Hand(left,step,wait);
            Hand(right,step,wait);
            int note = paused ? 8 : step==2 ? 3 : wait ? 6 :
                !left.Tracked || !right.Tracked ? 4 : SkirmishLocalInput.CalibrationRelease ? 5 :
                left.Ready && right.Ready ? step+1 : SkirmishLocalInput.CalibrationRetry ? 7 : 0;
            if (!assist) Panel(0,960+note*120,1080,120,X,804,Depth,1080,120);
            mesh.Clear(false);
            mesh.SetVertices(points); mesh.SetUVs(0,uvs); mesh.SetUVs(1,dials);
            mesh.SetTriangles(triangles,0,false);
            mesh.bounds = new Bounds(Vector3.zero,Vector3.one*12f);
        }
    }
}
