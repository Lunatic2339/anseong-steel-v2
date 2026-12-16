using UnityEngine;

namespace Anseong.Skirmish
{
    internal sealed partial class PilotPrompt
    {
        const string DiagramLetters = "조작 연습A 길게 눌러 건너뛰기ABXY왼손오른손양손검지중지엄지스틱그립트리거옆면앞쪽버튼준비자세시범";
        static readonly Color Ice = new Color(.08f,.8f,1f);
        static readonly Color Edge = new Color(.21f,.31f,.40f);
        static readonly Color Shell = new Color(.83f,.89f,.95f);
        static readonly Color Rubber = new Color(.018f,.028f,.045f);

        void Diagram(int control, int pressed, bool success, float clock)
        {
            bool setup = control < 0;
            bool left = control == 1 || control == 3 || (control == 5 && (pressed & 3) == 1);
            bool held = control == 3 ? (pressed & 4) > 0 : control == 4 ? (pressed & 2) > 0 :
                        control == 5 || setup ? (pressed & 3) != 0 : success;
            Color key = held ? Mint : Gold;
            Box(0,-252,650,286,Ink);
            Box(0,-395,650,2,Edge);
            Box(43,-252,2,246,Edge);
            Handset(control,left,key);
            string finger = control == 1 || control == 2 ? "엄지" : control == 3 ? "중지" : "검지";
            string button = control == 1 ? "스틱" : control == 2 ? "B 버튼" : control == 3 ? "옆면 그립" : "앞쪽 트리거";
            Label(setup ? "양손" : left ? "왼손" : "오른손",-62,-150,26,150,Pale);
            Label(finger,-62,-204,29,148,Color.white);
            Label(button,-62,-244,30,157,key);
            if (setup || control == 5)
            {
                Label("왼손",-101,-348,24,68,(pressed & 1) != 0 ? Mint : Pale);
                Label("오른손",-21,-348,24,73,(pressed & 2) != 0 ? Mint : Pale);
                Box(-101,-374,65,5,(pressed & 1) != 0 ? Mint : Edge);
                Box(-21,-374,73,5,(pressed & 2) != 0 ? Mint : Edge);
            }
            Label(setup || control < 3 ? "준비 자세" : "자세 시범",182,-139,24,209,Ice);
            ExamplePilot(control,clock);
        }

        // 세워 쥔 상태에서 손잡이 안쪽까지 보이는 사선도. 검지 레버와 중지 패들을 따로 그린다.
        void Handset(int control, bool left, Color key)
        {
            const float x = -233;
            // 착용자가 내려다보는 기준. 스틱은 바깥쪽, 버튼과 그립은 안쪽이다.
            float sideSign = left ? -1f : 1f;
            float X(float offset) => x + sideSign * offset;
            var side = new Color(.27f,.37f,.48f);
            var rim = new Color(.50f,.64f,.78f);
            var black = new Color(.003f,.005f,.009f);
            // 손잡이 곡면
            for (int i=0;i<22;i++)
            {
                Vector2 Row(int k)
                {
                    float u = k/22f;
                    return new Vector2(X(11*u+15*u*u),-200-163*u);
                }
                float Radius(int k) => 52-24*Mathf.Sin(k/22f*1.99f);
                Vector2 a = Row(i), b = Row(i+1);
                void Strip(float from, float to, Color c, Color d) => Face(
                    a+Vector2.right*(Radius(i)*from),a+Vector2.right*(Radius(i)*to),
                    b+Vector2.right*(Radius(i+1)*to),b+Vector2.right*(Radius(i+1)*from),c,d);
                Strip(-1,-.45f,side,Shell);
                Strip(-.45f,.58f,Shell,rim);
                Strip(.58f,1,rim,side);
            }
            Oval(X(26),-363,30,14,side,Edge);
            Oval(X(26),-362,30,11,Shell,side);
            Oval(X(26),-365,8,3,Edge,Rubber);
            // 검지 받침
            Color trigger = control == 4 || control == 5 || control < 0 ? key : Edge;
            Bar(X(42),-198,X(43),-232,30,black);
            Bar(X(46),-197,X(49),-230,24,trigger);
            Bar(X(50),-201,X(53),-228,4,Color.Lerp(trigger,Color.white,.43f));
            Oval(x,-191,67,43,rim,side);
            Oval(x,-183,67,43,Shell,rim);
            Oval(x,-180,64,41,black,side);
            Oval(x,-181,60,37,Rubber,black);
            // 윗면 버튼
            float sx = X(24);
            Oval(sx,-180,23,17,black,Edge);
            Oval(sx,-178,20,15,Rubber,black);
            Oval(sx,-171,15,13,Edge,black);
            Oval(sx,-165,18,13,control == 1 ? key : rim,Edge);
            Oval(sx,-164,14,10,control == 1 ? key : Rubber,Rubber);
            float bx = X(-24);
            void Key(float px, float py, string name, bool on)
            {
                Oval(px,py-3,14,12,black,Edge);
                Oval(px,py,13,11,on ? key : Edge,on ? key : Rubber);
                Label(name,px,py,18,22,on ? Rubber : Color.white);
            }
            Key(bx,-165,left ? "Y" : "B",control == 2);
            Key(bx+6*sideSign,-193,left ? "X" : "A",false);
            Oval(X(13),-202,6,4,Edge,Rubber);
            // 손잡이 중앙의 길쭉한 그립 버튼
            Bar(X(-11),-245,X(-5),-278,31,side);
            Bar(X(-11),-244,X(-5),-276,24,control == 3 ? key : Rubber);
            Bar(X(-18),-244,X(-12),-274,3,control == 3 ? Color.white : rim);
            float tx = control == 1 ? sx : control == 2 ? bx : control == 3 ? X(-8) : X(48);
            float ty = control == 1 || control == 2 ? -165 : control == 3 ? -263 : -227;
            float rad = control == 1 ? 25 : control == 2 ? 20 : control == 3 ? 29 : 19;
            Ring(tx,ty,rad,2.5f,key);
            Bar(tx+rad,ty,-146,-285,3,key);
            Bar(-146,-285,-27,-285,3,key);
            Oval(-27,-285,5,5,key,key);
        }

        void ExamplePilot(int control, float clock)
        {
            // 같은 손 궤적을 옆에서 한 번 더 보여 준다. 팔꿈치는 어깨와 손 사이의 아래쪽에 둔다.
            var joint = new Vector2(114,-255);
            var grip = control == -1 ? new Vector3(.2f,-.16f,.60f) :
                       control == -2 ? new Vector3(.15f,-.10f,.24f) :
                       control < 3 ? new Vector3(.2f,-.32f,.39f) :
                       PilotTraining.Example((PilotTraining.Lesson)(control-1),clock,control == 3);
            var hand = new Vector2(joint.x+grip.z*265,-209+grip.y*265);
            if(control == 4) hand.x += (.31f-grip.x)*88;
            Vector2 d = hand-joint;
            var elbow = (hand+joint)*.5f + new Vector2(d.y,-d.x).normalized*
                        Mathf.Sqrt(Mathf.Max(0,81*81-d.sqrMagnitude*.25f));
            var suit = new Color(.13f,.23f,.32f);
            var jointTint = new Color(.06f,.11f,.18f);
            // 반대쪽 팔과 몸체, 헤드셋
            var farHand = control < 0 ? hand+new Vector2(20,7) : new Vector2(218,-299);
            var farElbow = control < 0 ? elbow+new Vector2(20,7) : new Vector2(165,-354);
            Bar(147,-252,farElbow.x,farElbow.y,30,Edge);
            Bar(farElbow.x,farElbow.y,farHand.x,farHand.y,24,Edge);
            Oval(farHand.x,farHand.y,14,17,Edge,suit);
            Bar(117,-221,117,-255,28,Edge);
            Bar(123,-264,121,-344,72,suit);
            Bar(143,-266,143,-316,31,Edge);
            Box(120,-363,64,30,suit);
            Box(120,-377,68,5,Edge);
            Oval(121,-204,34,36,Shell,Edge);
            Oval(126,-218,27,22,Shell,Edge);
            Bar(92,-200,127,-200,11,Rubber);
            Bar(127,-202,150,-202,32,Rubber);
            Bar(130,-202,150,-202,23,Ice);
            Bar(132,-198,150,-198,3,Color.white);
            Oval(100,-209,10,11,Edge,suit);
            if (control >= 3)
            {
                for (int i=0;i<8;i++)
                {
                    var g=PilotTraining.Example((PilotTraining.Lesson)(control-1),.46f+i*(control==5?.04f:.057f),control==3);
                    Oval(joint.x+265*g.z+(control==4?(.31f-g.x)*88:0),-209+265*g.y,3,3,Ice,Ice);
                }
            }
            // 가까운 팔
            Bar(joint.x,joint.y,elbow.x,elbow.y,42,Rubber);
            Bar(joint.x,joint.y,elbow.x,elbow.y,34,Pale);
            Bar(elbow.x,elbow.y,hand.x,hand.y,33,Rubber);
            Bar(elbow.x,elbow.y,hand.x,hand.y,26,Ice);
            Oval(joint.x,joint.y,25,26,Shell,Edge);
            Oval(joint.x,joint.y,15,16,suit,Rubber);
            Oval(elbow.x,elbow.y,16,16,Edge,Rubber);
            Oval(elbow.x,elbow.y,8,8,Ice,Ice);
            Bar(hand.x,hand.y-7,hand.x+3,hand.y+11,31,Rubber);
            Bar(hand.x,hand.y-7,hand.x+3,hand.y+11,25,Ice);
            Bar(hand.x+9,hand.y+8,hand.x+12,hand.y-3,12,Color.white);
        }

        void Face(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color from,Color to)
        {
            int n=points.Count;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            colors.Add(from); colors.Add(to); colors.Add(to); colors.Add(from);
            for(int i=0;i<4;i++)uv.Add(Vector2.left);
            triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
            triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
        }

        void Oval(float x,float y,float rx,float ry,Color shade,Color light)
        {
            int n=points.Count;
            for(int i=0;i<28;i++)
            {
                float a=i*(2*Mathf.PI/28);
                var v=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                points.Add(new Vector2(x+v.x*rx,y+v.y*ry));
                colors.Add(Color.Lerp(shade,light,.5f+.28f*v.x-.4f*v.y));
                uv.Add(Vector2.left);
                if(i<2)continue;
                triangles.Add(n);triangles.Add(n+i);triangles.Add(n+i-1);
            }
        }

        void Bar(float x,float y,float u,float v,float width,Color color)
        {
            var a=new Vector2(x,y);
            var b=new Vector2(u,v);
            float r=width*.5f;
            var p=Vector2.Perpendicular(b-a).normalized*r;
            Face(a-p,a+p,b+p,b-p,color,color);
            Oval(x,y,r,r,color,color);
            Oval(u,v,r,r,color,color);
        }

        void Ring(float x,float y,float radius,float width,Color color)
        {
            var center=new Vector2(x,y);
            Vector2 a=Vector2.right;
            for(int i=1;i<=36;i++)
            {
                float t=i*Mathf.PI/18;
                var b=new Vector2(Mathf.Cos(t),Mathf.Sin(t));
                Face(center+a*radius,center+a*(radius+width),center+b*(radius+width),center+b*radius,color,color);
                a=b;
            }
        }
    }
}
