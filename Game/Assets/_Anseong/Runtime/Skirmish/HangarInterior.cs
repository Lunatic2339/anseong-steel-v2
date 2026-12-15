using UnityEngine;

namespace Anseong.Skirmish
{
    // 한 번만 만들어 기존 격납고 메시로 묶는다. 치수는 좌석 기준 m.
    internal sealed class HangarInterior
    {
        // 0~7은 TitleHangar의 영상, 골조, 글자다. 그 뒤의 면 번호는 HangarInterior.cginc와 맞춘다.
        const int Door = 8, Circuit = 9, Plate = 10, Vent = 11;
        const int Frame = 12, Alloy = 13, Paint = 14, Rubber = 15;
        const int Amber = 16, White = 17, Stripe = 18, Monitor = 19, Fan = 20, Led = 21, Meter = 22;
        const int Bay = 24, Air = 25, Service = 26, Logo = 27, Clear = 28, Danger = 29, Coolant = 30, Pump = 31;
        internal delegate void Surface(Vector3 center, Vector3 width, Vector3 height, int layer, float curve = 0);
        readonly Surface face;
        Vector3 origin, right, up, inward;

        internal HangarInterior(Surface panel) => face = panel;

        // 각 벽을 바라보았을 때의 오른쪽, 위쪽, 실내 쪽.
        void Wall(Vector3 center, Vector3 horizontal, Vector3 vertical)
        {
            origin = center;
            right = horizontal;
            up = vertical;
            inward = Vector3.Cross(up, right);
        }
        Vector3 Point(float x, float y, float d) => origin + right*x + up*y + inward*d;

        void Panel(float x, float y, float d, float w, float h, int surface)
            => face(Point(x,y,d),right*w,up*h,surface);

        void Box(float x, float y, float d, float w, float h, float depth, int front, int edge = Frame)
        {
            Vector3 c = Point(x,y,d-depth*.5f), a = right*w, b = up*h, k = inward*depth;
            face(c + k*.5f, a, b, front);
            for (int s=-1; s<=1; s+=2)
            {
                face(c + s*a*.5f, k, b, edge);
                face(c + s*b*.5f, a, k, edge);
            }
        }

        // 배관의 끝은 고정구, 바닥 또는 덮개 속에 둔다.
        void Pipe(Vector3 a, Vector3 b, float radius, int surface, int divisions = 12)
        {
            Vector3 span = b-a;
            var v = Vector3.Cross(span, inward).normalized * radius;
            var w = Vector3.Cross(span.normalized, v);
            var prev = v;
            float curve = Mathf.Tan(Mathf.PI/divisions);
            for (int j=1;j<=divisions;j++)
            {
                float angle = j * 2*Mathf.PI/divisions;
                var next = Mathf.Cos(angle)*v + Mathf.Sin(angle)*w;
                face((a+b+prev+next)*.5f,next-prev,span,surface,curve);
                prev = next;
            }
        }

        void Bar(float x0, float y0, float x1, float y1, float d, float radius, int surface)
            => Pipe(Point(x0,y0,d),Point(x1,y1,d),radius,surface,8);

        void Lamp(float x, float y, float d, float w, bool warm = false)
        {
            Box(x,y,d,w,.125f,.094f,Plate);
            Box(x,y,d+.014f,w-.082f,.076f,.021f,Rubber);
            Panel(x,y,d+.017f,w-.12f,.044f,warm ? Amber : White);
            for (int s=-1;s<=1;s+=2)
                Box(x+s*(w*.5f-.093f),y,d+.023f,.022f,.086f,.013f,Frame);
        }

        void Conduit(float start, float length, float height, float sag, float depth, float radius)
        {
            var p = Point(start,height,depth);
            for (int step=1;step<=18;step++)
            {
                float t=step/18f;
                var q=Point(start+t*length, height-4*sag*t*(1-t), depth+.055f*Mathf.Sin(t*Mathf.PI));
                var overlap=(q-p).normalized*.009f;
                Pipe(p-overlap,q+overlap,radius,Rubber,6);
                p=q;
            }
        }

        void ServiceBay(float x, bool live)
        {
            Box(x,.08f,.11f,1.69f,2.11f,.10f,Frame);
            Box(x,.16f,.129f,1.50f,1.61f,.028f,Circuit);
            Box(x,-1.11f,.18f,1.51f,.64f,.10f,Vent);
            Box(x,.993f,.18f,1.60f,.135f,.09f,Plate);
            Lamp(x,1.015f,.241f,.92f);
            Box(x,-.49f,.29f,.95f,.405f,.20f,Plate);
            Panel(x,-.455f,.295f,.78f,.20f,live ? Service : Pump);
            for(int j=0;j<7;j++)
                Panel(x-.33f+j*.11f,-.626f,.294f,.071f,.021f,live || j%3==0 ? Led : Rubber);
            for(int s=-1;s<=1;s+=2)
            {
                Box(x+s*.79f,.08f,.19f,.056f,1.86f,.11f,Alloy);
                Box(x+s*.79f,-.48f,.197f,.06f,.22f,.024f,Paint);
                Bar(x+s*.646f,-.77f,x+s*.646f,.26f,.20f,.038f,Rubber);
                Bar(x+s*.646f,.26f,x+s*.44f,.5f,.20f,.038f,Rubber);
                Bar(x+s*.44f,.5f,x+s*.44f,.94f,.20f,.038f,Rubber);
            }
        }

        void Riser(float x)
        {
            Box(x,0,.08f,1.62f,2.85f,.073f,Vent);
            for(int i=-2;i<=2;i++)
            {
                float a=x+.285f*i;
                float radius=i==0 ? .119f : (i==-1 ? .099f : .073f);
                int paint=i==1 ? Paint : (i<0 ? Alloy : Frame);
                Bar(a,-1.58f,a,1.28f,.26f,radius,paint);
                for(int j=0;j<4;j++)
                {
                    float y=-1.18f+j*.7f+(i%2)*.13f;
                    Bar(a,y-.05f,a,y+.05f,.26f,radius+.024f,Frame);
                    Bar(a,y-.023f,a,y+.023f,.26f,radius+.027f,Alloy);
                }
            }
            Box(x,1.22f,.415f,1.66f,.23f,.4f,Plate);
            Box(x,-1.485f,.44f,1.72f,.25f,.4f,Plate);
            Panel(x,-1.46f,.445f,1.5f,.072f,Stripe);
            Box(x,.11f,.445f,1.32f,.575f,.265f,Frame);
            Panel(x,.108f,.449f,1.25f,.52f,Plate);
            for(int i=-1;i<=1;i++) Panel(x+.36f*i,.16f,.455f,.298f,.298f,Meter);
            Panel(x,-.067f,.455f,.60f,.144f,Coolant);
        }

        void Diagnostics()
        {
            Box(0,0,.122f,1.82f,2.37f,.114f,Plate);
            Box(0,-.022f,.25f,1.766f,.988f,.16f,Plate);
            Box(0,-.022f,.263f,1.635f,.859f,.02f,Rubber);
            Panel(0,-.022f,.267f,1.574f,.787f,Monitor);
            Lamp(0,.73f,.224f,1.19f);
            Panel(0,.968f,.128f,.88f,.208f,Logo);
            Box(0,-.941f,.28f,1.656f,.59f,.24f,Vent);
            Box(0,-.624f,.62f,1.72f,.115f,.517f,Plate);
            for (int j=-1;j<=1;j++)
            {
                float x=j*.535f;
                face(Point(x,-.519f,.46f),right*.51f,(up*.127f-inward*.312f),j==0 ? Vent : Circuit);
                Panel(x,-.612f,.623f,.29f,.028f,j==0 ? Amber : Frame);
            }
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.79f,-1.13f,.565f,.097f,.89f,.26f,Plate);
                Box(s*.79f,-1.45f,.601f,.143f,.273f,.312f,Frame);
                Box(s*.79f,-1.39f,.61f,.145f,.081f,.036f,Paint);
            }
        }

        void Ventilation()
        {
            Box(0,-.06f,.095f,1.773f,2.63f,.085f,Plate);
            Box(0,.01f,.16f,1.68f,1.68f,.082f,Rubber);
            Panel(0,.01f,.17f,1.65f,1.65f,Fan);
            Panel(0,1.004f,.098f,.973f,.24f,Air);
            Box(0,-1.11f,.21f,1.69f,.47f,.17f,Vent);
            Lamp(0,-.87f,.254f,.765f,true);
            // 보호망을 회전자와 떼어 두어 시점을 옆으로 옮길 때도 깊이가 남는다.
            for(int r=0;r<3;r++)
            {
                float radius=.752f-r*.046f;
                for(int i=0;i<48;i++)
                {
                    float a=(i+.5f)*Mathf.PI/24;
                    var x=right*Mathf.Cos(a)+up*Mathf.Sin(a);
                    var y=up*Mathf.Cos(a)-right*Mathf.Sin(a);
                    face(Point(0,.01f,.213f)+x*radius,y*(radius*.132f),x*(r==0?.044f:.015f),r==0?Alloy:Rubber);
                }
            }
            for(int j=0;j<6;j++)
            {
                float angle=(j+.5f)*Mathf.PI/3;
                float x=Mathf.Cos(angle),y=Mathf.Sin(angle);
                Bar(x*.127f,.01f+y*.127f,x*.758f,.01f+y*.758f,.217f,.015f,Frame);
            }
            for(int s=-1;s<=1;s+=2)
                for(int t=-1;t<=1;t+=2)
                {
                    Box(s*.696f,t*.702f,.241f,.275f,.183f,.11f,Plate);
                    Panel(s*.696f,t*.702f,.246f,.185f,.039f,Stripe);
                }
        }

        void Sides(int side)
        {
            Wall(new Vector3(side*3.376f,0,-.58f),-side*Vector3.forward,Vector3.up);
            if(side<0) Diagnostics(); else Ventilation();
            ServiceBay(-side*2.14f,side<0);
            Riser(side*2.14f);
            // 천장을 따라가는 관 및 그 아래의 손잡이
            for(int j=0;j<3;j++)
            {
                float y=1.268f+j*.117f;
                Bar(-3.21f,y,3.21f,y,.385f,.05f,j==0?Paint:Alloy);
            }
            float start=side>0 ? -3.13f : 1.015f;
            Conduit(start,2.12f,1.42f,.454f,.478f,.025f);
            Conduit(start,2.12f,1.43f,.331f,.50f,.016f);
            Conduit(start,1.57f,1.42f,.288f,.442f,.012f);
            for (int i=-1;i<=2;i++)
                Box(2.14f*i-1.07f,1.381f,.536f,.155f,.351f,.31f,Plate);
            for(int i=-1;i<=1;i++)
            {
                float x=i*2.14f;
                if(side<0 && i==0) continue;
                Bar(x-.775f,-.704f,x+.775f,-.704f,.542f,.035f,Paint);
                for (int s=-1;s<=1;s+=2)
                {
                    Bar(x+s*.775f,-1.55f,x+s*.775f,-.704f,.542f,.032f,Alloy);
                    Box(x+s*.775f,-.705f,.587f,.102f,.097f,.098f,Frame);
                    Box(x+s*.775f,-1.473f,.604f,.164f,.26f,.16f,Plate);
                }
            }
        }

        void Rear()
        {
            Wall(new Vector3(0,0,-3.985f),Vector3.left,Vector3.up);
            Box(0,-.224f,.154f,3.24f,2.79f,.144f,Door);
            Box(0,1.29f,.25f,3.27f,.30f,.243f,Plate);
            Panel(0,1.294f,.254f,1.07f,.262f,Bay);
            Box(0,1.507f,.34f,4.33f,.169f,.318f,Frame);
            Lamp(0,1.505f,.36f,1.37f);
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.054f,-.18f,.202f,.087f,.45f,.062f,Plate);
                for(int j=-1;j<=1;j++)
                    Panel(s*.055f,-.18f+.066f*j,.205f,.039f,.027f,Amber);
            }
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*1.73f,-.06f,.332f,.226f,3.113f,.33f,Plate);
                Box(s*1.73f,-.088f,.36f,.126f,2.67f,.08f,Frame);
                for(int j=-1;j<=1;j++)
                {
                    Box(s*1.73f,j*.87f-.04f,.378f,.063f,.579f,.042f,Amber);
                    Box(s*1.73f,j*.87f+.362f,.402f,.182f,.103f,.062f,Alloy);
                }
                Box(s*2.474f,-.32f,.113f,.762f,2.57f,.1f,Vent);
                for(int j=0;j<3;j++)
                {
                    float x=s*(2.279f+j*.213f);
                    Bar(x,-1.52f,x,1.23f,.239f,.076f,j==1?Paint:Frame);
                }
                Box(s*2.476f,.12f,.344f,.791f,.95f,.256f,Circuit);
                Box(s*2.476f,-1.36f,.41f,.886f,.49f,.35f,Plate);
                Box(s*2.476f,1.191f,.352f,.86f,.269f,.35f,Frame);
                Panel(s*2.476f,1.191f,.356f,.691f,.175f,Danger);
                Lamp(s*1.19f,1.29f,.295f,.686f,true);
                Box(s*1.952f,-.166f,.36f,.178f,.46f,.312f,Frame);
                for(int j=-2;j<=2;j++) Panel(s*1.952f,-.166f+j*.057f,.363f,.094f,.02f,j==2?Led:Alloy);
            }
        }

        void Canopy()
        {
            Wall(new Vector3(0,1.975f,-.58f),Vector3.right,Vector3.back);
            for(int j=-1;j<=1;j++)
            {
                float y=j*2.14f;
                Box(0,y,.064f,1.555f,1.85f,.06f,Plate);
                Box(0,y,.099f,1.336f,1.529f,.041f,Vent);
                for(int s=-1;s<=1;s+=2)
                {
                    Box(s*1.85f,y,.08f,1.816f,1.85f,.07f,Plate);
                    Box(s*1.684f,y,.201f,.405f,1.668f,.145f,Plate);
                    Box(s*1.684f,y,.214f,.263f,1.533f,.06f,Rubber);
                    for(int i=-1;i<=1;i+=2)
                        Panel(s*1.684f+i*.052f,y,.218f,.064f,1.419f,White);
                    for(int k=-1;k<=1;k+=2)
                        Box(s*1.684f,y+.47f*k,.23f,.305f,.033f,.056f,Frame);
                }
            }
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=0;j<3;j++)
                {
                    float x=s*(.93f+.149f*j);
                    Bar(x,-3.25f,x,3.35f,.348f,.062f,j==0 ? Frame : (j==1 ? Alloy : Paint));
                }
                for(int i=-1;i<=2;i++)
                    Box(s*1.08f,-1.07f+i*2.14f,.435f,.529f,.137f,.239f,Plate);
                Box(s*1.08f,-3.08f,.44f,.566f,.215f,.469f,Frame);
                Box(s*1.08f,3.26f,.44f,.566f,.325f,.469f,Frame);
            }
            Wall(new Vector3(0,0,2.49f),Vector3.right,Vector3.up);
            Box(0,1.792f,.16f,5.605f,.286f,.166f,Plate);
            for(int s=-1;s<=1;s+=2)
            {
                Panel(s*2.018f,1.76f,.163f,1.044f,.067f,Stripe);
                Lamp(s*1.032f,1.784f,.218f,.734f,true);
                Box(s*2.951f,-1.168f,.209f,.406f,.677f,.282f,Plate);
                Panel(s*2.95f,-.922f,.212f,.349f,.082f,Stripe);
            }
            Panel(0,1.795f,.166f,.998f,.246f,Bay);
        }

        void Deck()
        {
            Wall(new Vector3(0,-1.615f,-.58f),Vector3.right,Vector3.forward);
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=-3;j<=3;j++)
                {
                    float y=j*.9f;
                    Box(s*2.24f,y,.007f,.246f,.863f,.01f,Vent);
                    Box(s*2.012f,y,.013f,.102f,.407f,.016f,Frame);
                    Panel(s*2.012f,y,.016f,.045f,.33f,Amber);
                }
            }
            Panel(0,-2.884f,.003f,3.391f,.138f,Stripe);
            // 뒤를 돌아보는 조종사 쪽을 향한다.
            Panel(0,-2.515f,.003f,-1.368f,-.312f,Clear);
            for (int s=-1;s<=1;s+=2)
                Panel(s*1.348f,3.048f,.003f,1.151f,.079f,Stripe);
        }

        internal void Build()
        {
            Sides(-1);
            Sides(1);
            Rear();
            Canopy();
            Deck();
        }
    }
}
