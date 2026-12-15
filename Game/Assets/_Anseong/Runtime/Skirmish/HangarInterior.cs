using UnityEngine;

namespace Anseong.Skirmish
{
    // 한 번만 만들어 기존 격납고 메시로 묶는다. 치수는 좌석 기준 m.
    internal sealed class HangarInterior
    {
        // 면 번호는 HangarInterior.cginc에서 사용한다. 0은 정면 영상, 7은 제목 전용이다.
        const int Floor = 1, Brick = 2, Roof = 3, Shutter = 4, Glass = 5, Door = 6;
        const int Steel = 8, Ochre = 9, Rubber = 10, Enamel = 11, Electric = 12, Fan = 13;
        const int Bulb = 14, Gap = 15, Signal = 16, Drawing = 17, Safety = 18, Concrete = 19, Red = 20;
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

        void Box(float x, float y, float d, float w, float h, float depth, int front, int edge = Steel)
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


        // 형강 기둥. 모서리만 살짝 빛을 받도록 플랜지를 분리한다.
        void Column(float x)
        {
            Box(x,.49f,.075f,.21f,4.30f,.073f,Steel,Steel);
            Box(x,.49f,.204f,.065f,4.30f,.155f,Steel,Steel);
            Box(x,.49f,.230f,.196f,4.30f,.041f,Steel,Steel);
            Box(x,-1.392f,.298f,.374f,.456f,.298f,Concrete,Concrete);
            Box(x,-1.146f,.263f,.292f,.054f,.264f,Steel,Steel);
            for(int s=-1;s<=1;s+=2)
                Box(x+s*.077f,-1.032f,.239f,.013f,.135f,.147f,Steel,Steel);
        }

        void Lamp(float x, float y, float d)
        {
            Vector3 c=Point(x,y,d);
            Pipe(c+up*.064f,c+up*.409f,.011f,Rubber,8);
            Box(x,y+.409f,d+.026f,.049f,.039f,d+.04f,Steel,Steel);
            Pipe(c+up*.034f,c+up*.119f,.044f,Steel);
            Pipe(c-up*.073f,c+up*.024f,.035f,Bulb);
            // 프레스 갓과 철망의 그림자가 전구 앞을 가로지른다.
            const int count=20;
            for(int j=0;j<count;j++)
            {
                float a=j*2*Mathf.PI/count;
                Vector3 radial=right*Mathf.Cos(a)+inward*Mathf.Sin(a);
                Vector3 tangent=inward*Mathf.Cos(a)-right*Mathf.Sin(a);
                for(int k=0;k<4;k++)
                {
                    float r=.052f+.022f*k, h=.066f-.015f*k;
                    face(c+radial*r+up*h,tangent*(r+.012f)*.32f,radial*.022f-up*.015f,Enamel);
                }
                face(c+radial*.129f,tangent*.041f,up*.029f,Steel);
                face(c+radial*.056f-up*.062f,tangent*.018f,up*.009f,Steel);
                if(j%4==0)face(c+radial*.055f-up*.023f,tangent*.006f,up*.117f,Steel);
            }
        }

        void Side(int side)
        {
            Wall(new Vector3(3.4f*side,0,0),-Vector3.forward*side,Vector3.up);
            float mid=.60f*side;
            Panel(mid,.48f,0,6.84f,4.30f,Brick);
            Box(mid,-1.326f,.021f,6.84f,.59f,.038f,Concrete,Concrete);
            Box(mid,-1.024f,.065f,6.84f,.046f,.08f,Steel);
            Box(mid,1.55f,.047f,6.8f,.95f,.052f,Glass);
            for(int s=-1;s<=1;s+=2)
                Box(mid,1.55f+s*.495f,.118f,6.8f,.076f,.119f,Steel,Steel);
            Box(mid,1.55f,.07f,6.8f,.033f,.041f,Steel,Steel);
            for(int j=-6;j<=6;j++)
                Box(mid+j*.523f,1.55f,.083f,.022f,.94f,.058f,Steel);
            for(int i=0;i<4;i++) Column((2.62f-i*2.14f)*-side);
            Bar(mid-3.3f,.955f,mid+3.3f,.955f,.299f,.023f,Rubber);
            Conduit(mid-3.20f,2.1f,.956f,.317f,.312f,.016f);
            Conduit(mid+1.07f,2.14f,.956f,.193f,.312f,.013f);
            if(side<0) Workshop(); else Cooling();
        }

        // 정비대 위에는 실제 기체 외형도를 종이로 걸어 둔다.
        void Workshop()
        {
            Lamp(.08f,.81f,.54f);
            Box(-.352f,-.061f,.089f,1.46f,.936f,.082f,Enamel);
            Box(-.352f,-.061f,.096f,1.414f,.892f,.011f,Steel);
            Panel(-.49f,-.046f,.102f,.538f,.754f,Drawing);
            for(int s=-1;s<=1;s+=2)
                Box(-.49f+.22f*s,.305f,.108f,.033f,.027f,.01f,Rubber);
            Box(.067f,-.075f,.142f,.422f,.685f,.036f,Electric,Steel);
            Box(-.264f,-.698f,.734f,2.489f,.094f,.702f,Steel,Steel);
            for(int s=-1;s<=1;s+=2)
            {
                Box(-.26f+s*1.098f,-1.161f,.647f,.074f,.907f,.075f,Enamel,Steel);
                Box(-.26f+s*1.098f,-1.161f,.23f,.074f,.907f,.075f,Enamel,Steel);
            }
            Box(-.979f,-1.135f,.615f,.744f,.763f,.55f,Enamel,Steel);
            for(int i=0;i<4;i++)
            {
                Box(-.98f,-.866f-i*.172f,.626f,.676f,.142f,.022f,Enamel);
                Box(-.98f,-.854f-i*.172f,.662f,.216f,.028f,.046f,Rubber);
            }
            Box(.449f,-.557f,.541f,.46f,.192f,.262f,Red);
            Box(.449f,-.497f,.561f,.475f,.032f,.301f,Steel);
            Box(.449f,-.453f,.497f,.132f,.016f,.018f,Rubber);
            for(int s=-1;s<=1;s+=2)
            {
                Box(.449f+s*.057f,-.469f,.497f,.016f,.032f,.018f,Steel);
                Box(.449f+s*.15f,-.529f,.567f,.031f,.041f,.009f,Steel);
            }
            // 작업대에 남은 짧은 강관들
            for(int j=0;j<3;j++)
            {
                float d=.41f+j*.089f;
                Bar(-.72f,-.607f,-.15f+j*.046f,-.607f,d,.042f,Steel);
            }
            for(int j=0;j<3;j++)
                Box(-1.172f,-.624f+j*.041f,.442f,.379f,.039f,.28f,Steel);
            // 배전반과 바닥으로 내려가는 전선관
            Box(-2.70f,-.014f,.233f,.82f,1.37f,.214f,Enamel,Steel);
            Box(-2.70f,-.04f,.255f,.746f,1.204f,.033f,Enamel);
            for(int i=-1;i<=1;i++)
            {
                Box(-2.70f+i*.154f,.355f,.263f,.085f,.078f,.012f,Rubber);
                Box(-2.70f+i*.154f,.356f,.269f,.041f,.037f,.009f,i==0 ? Signal : Red);
                Bar(-2.70f+i*.13f,-1.602f,-2.70f+i*.13f,-.608f,.12f,.035f,Steel);
            }
            for(int i=0;i<5;i++) Box(-2.69f,-.50f+i*.043f,.263f,.42f,.013f,.018f,Rubber);
            Box(-2.389f,-.046f,.284f,.028f,.188f,.039f,Steel);
            Bar(1.823f,-1.591f,1.823f,1.026f,.172f,.085f,Steel);
            Bar(2.103f,-1.591f,2.103f,1.026f,.172f,.049f,Red);
        }

        void Cooling()
        {
            Box(-1.36f,.267f,.071f,1.362f,.307f,.061f,Safety);
            // 차광망 뒤에 있는 배기팬은 실내 설비와 같은 저채도 철제 외함을 쓴다.
            Box(.702f,.246f,.118f,1.29f,1.327f,.109f,Steel);
            Panel(.702f,.246f,.129f,1.207f,1.207f,Fan);
            for(int i=-4;i<=4;i++)
            {
                Box(.702f+i*.132f,.246f,.154f,.009f,1.201f,.011f,Rubber);
                Box(.702f,.246f+i*.132f,.165f,1.201f,.009f,.011f,Rubber);
            }
            for(int j=0;j<3;j++)
            {
                float y=-.684f-j*.323f;
                float r=j==1 ? .143f : .108f;
                int paint=j==2?Ochre:Steel;
                Bar(-2.617f,y,3.822f,y,.373f,r,paint);
                for(int k=0;k<4;k++)
                {
                    float x=-2.17f+1.82f*k+.16f*j;
                    Bar(x-.045f,y,x+.045f,y,.373f,r+.031f,Steel);
                    Bar(x-.011f,y,x+.011f,y,.373f,r+.034f,Rubber);
                }
            }
            for(int j=0;j<3;j++) Box(-1.67f+j*2.14f,-1.091f,.578f,.072f,1.089f,.056f,Steel);
            for(int j=0;j<4;j++) {
                float y=.39f+.141f*j;
                Bar(1.681f,y,3.855f,y,.19f,.041f,Steel);
            }
            for(int s=-1;s<=1;s+=2)
                Bar(2.644f+.469f*s,-.45f,2.644f+.469f*s,1.14f,.277f,.023f,Steel);
            for(int j=0;j<6;j++) Bar(2.175f,-.432f+.282f*j,3.113f,-.432f+.282f*j,.277f,.017f,Steel);
        }

        void LoadingDoor()
        {
            Wall(new Vector3(0,0,-4),Vector3.left,Vector3.up);
            Panel(0,.47f,0,6.81f,4.27f,Brick);
            const float doorX=-.48f;
            Box(doorX,-.17f,.06f,3.225f,2.82f,.055f,Shutter);
            Panel(doorX,-1.59f,.073f,3.19f,.063f,Gap);
            Box(doorX,-1.53f,.116f,3.216f,.08f,.095f,Steel);
            Box(doorX,1.317f,.359f,3.57f,.295f,.343f,Steel,Steel);
            Lamp(doorX,1.58f,.42f);
            for(int s=-1;s<=1;s+=2)
            {
                float edge=doorX+s*1.67f;
                Box(edge,-.207f,.157f,.161f,2.83f,.154f,Steel);
                Box(edge,-.207f,.206f,.055f,2.83f,.056f,Rubber);
                Box(edge+s*.09f,-1.261f,.32f,.185f,.716f,.302f,Concrete,Concrete);
                Box(edge+s*.09f,-1.033f,.321f,.19f,.223f,.305f,Ochre,Ochre);
            }
            Box(2.12f,-.568f,.079f,1.014f,2.11f,.067f,Door);
            for(int s=-1;s<=1;s+=2)
                Box(2.12f+s*.524f,-.564f,.117f,.047f,2.115f,.127f,Steel);
            Box(2.12f,.51f,.128f,1.127f,.068f,.122f,Steel);
            Box(1.736f,-.58f,.127f,.137f,.023f,.049f,Steel);
            Lamp(2.12f,.77f,.30f);
            Box(1.414f,-.216f,.116f,.14f,.256f,.092f,Enamel);
            Panel(1.414f,-.169f,.118f,.052f,.043f,Signal);
            for(int j=0;j<2;j++) Bar(-2.72f-j*.263f,-1.57f,-2.72f-j*.263f,2.59f,.169f,.078f,Steel);
            Box(-2.46f,-.077f,.186f,.383f,.57f,.141f,Electric);
            Conduit(-2.68f,2.22f,2.33f,.487f,.39f,.024f);
        }

        void Rafters()
        {
            Wall(new Vector3(0,2.6f,0),Vector3.right,Vector3.back);
            Panel(0,.61f,0,6.84f,6.85f,Roof);
            for(int j=-4;j<=4;j++) Box(j*.736f,.61f,.139f,.081f,6.69f,.139f,Steel);
            // 수평 하현재와 가새. 크레인 레일과 낡은 전선만 머리 위에 남긴다.
            for(int j=0;j<4;j++)
            {
                float z=2.62f-j*2.14f;
                Wall(new Vector3(0,0,z),Vector3.right,Vector3.up);
                Box(0,1.871f,.098f,6.78f,.135f,.20f,Steel);
                Box(0,1.811f,.134f,6.78f,.031f,.274f,Steel);
                Box(0,2.435f,.096f,6.8f,.122f,.18f,Steel);
                for(int i=0;i<10;i++) {
                    float x=-3.19f+.638f*i;
                    Bar(x,1.92f+.45f*(i%2),x+.638f,2.37f-.45f*(i%2),.043f,.044f,Steel);
                }
                for(int s=-1;s<=1;s+=2)
                    Bar(s*2.69f,1.84f,s*3.188f,1.123f,.082f,.069f,Steel);
            }
            Wall(new Vector3(0,0,.786f),Vector3.right,Vector3.up);
            Box(0,1.962f,.239f,6.74f,.259f,.086f,Ochre);
            for(int s=-1;s<=1;s+=2)
                Box(0,1.96f+.142f*s,.328f,6.74f,.048f,.323f,Steel);
            Conduit(-3.04f,2.39f,1.971f,.508f,.344f,.021f);
            Conduit(-3.04f,1.78f,1.971f,.379f,.326f,.012f);
        }

        void Opening()
        {
            Wall(new Vector3(0,0,2.776f),Vector3.right,Vector3.up);
            Box(0,2.14f,.134f,6.82f,1.028f,.14f,Brick);
            Box(0,1.662f,.213f,6.79f,.162f,.263f,Steel);
            Box(0,1.588f,.279f,6.81f,.034f,.314f,Steel);
            Box(0,-1.604f,.117f,6.81f,.033f,.167f,Steel);
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*3.17f,.129f,.134f,.491f,3.521f,.139f,Brick);
                Box(s*2.975f,0,.225f,.155f,3.22f,.229f,Steel);
                Box(s*2.92f,0,.286f,.055f,3.22f,.111f,Steel);
                Box(s*3.08f,-1.225f,.341f,.409f,.79f,.334f,Concrete,Concrete);
                Box(s*2.921f,-1.25f,.379f,.086f,.733f,.109f,Ochre);
            }
            Conduit(1.52f,1.49f,1.644f,.265f,.309f,.012f);
            Conduit(1.88f,1.235f,1.615f,.328f,.311f,.022f);
        }

        internal void Build()
        {
            face(new Vector3(0,-1.62f,-.61f),Vector3.right*6.84f,Vector3.forward*6.83f,Floor);
            Side(-1); Side(1);
            LoadingDoor();
            Rafters();
            Opening();
        }
    }
}
