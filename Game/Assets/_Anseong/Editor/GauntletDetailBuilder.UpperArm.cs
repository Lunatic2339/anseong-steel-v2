using System;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class GauntletDetailBuilder
    {
        sealed partial class Shell
        {
            // v066 상완은 어깨 덮개와 안쪽 구조가 같은 본에 묶여 있다.
            // 정면은 팔의 바깥쪽, wing은 앞/뒤로 벌어진 덮개 두 면이다.
            bool upper;
            int wing;
            Vector3 UpperPoint(Vector2 p, float depth)
            {
                float y = (wing==0 ? 88 : 85) - p.x/Units;
                return Mirror(wing==0 ? new Vector3(depth,y,-4.5f-p.y/Units) :
                    new Vector3(18+wing*p.y/Units,y,-4.5f+wing*depth));
            }

            Vector4 UpperUV(Vector3 p)
            {
                var t=Mirror(p);
                float v=wing==0 ? -4.5f-t.z : t.x-18;
                // 마모 지도에서 다른 장갑판의 윤곽이 없는 부분을 부위별로 재사용한다.
                float center=wing!=0 ? 79.74f : t.y>79 ? 83.5f : t.y>74 ? 76.5f : 71;
                return new Vector4(.415f+(center-t.y)*.034f,.182f+v*.046f,0,0);
            }

            // 두 면이 마주볼 때 폴리곤의 순서도 같이 바꾼다.
            static Vector2[] Outline(int side, params float[] coords)
            {
                var p=Shape(coords);
                for (int i=0; i<p.Length; i++) p[i]=new Vector2(p[i].x,side*p[i].y)*Units;
                if (side<0) Array.Reverse(p,1,p.Length-1);
                return p;
            }

            void UpperArm()
            {
                upper=true;
                // 어깨의 기존 중앙 이음새 위에 통풍구와 네 개의 경사 날개를 놓는다.
                float Crown(Vector2 p) => 24.47f+.398f*p.x/Units;
                ShellPlate(Crown,Outline(1, .75f,-.54f, 1.2f,-1, 7.65f,-1, 8.5f,-.55f,
                    8.5f,.55f, 7.65f,1, 1.2f,1, .75f,.54f),Steel);
                Plate(Crown,Outline(1, 1.69f,-.4f, 2,-.67f, 6.58f,-.67f, 6.88f,-.4f,
                    6.88f,.4f, 6.58f,.67f, 2,.67f, 1.69f,.4f),1,2,1.55f,Recess,Inlay,Seal);
                for (int i=0;i<4;i++)
                {
                    float u=2.24f+i*1.10f;
                    Plate(Crown,Outline(1, u+.14f,0, u,-.55f, u+.52f,-.55f,
                        u+.68f,0, u+.52f,.55f, u,.55f),3.1f,3,1.45f,Steel,Edge,Inlay);
                }
                Bolt(Crown,7.58f*Units,0,5.3f);
                for (int side=-1;side<=1;side+=2)
                {
                    float Brow(Vector2 p) => 24.25f+.47f*p.x/Units-.563f*(side*p.y/Units-1.04f);
                    ShellPlate(Brow,Outline(side, 1.5f,1.12f, 7.58f,1.12f, 8.09f,1.46f, 7.31f,2.73f,
                        6.82f,3.08f, 3.56f,3.08f, 2.13f,2.51f, 1.5f,1.72f),Enamel);
                    Bolt(Brow,2.81f*Units,side*1.85f*Units,4.25f);
                    Bolt(Brow,6.99f*Units,side*2.04f*Units,4.25f);
                    Plate(Brow,Outline(side, 3.86f,2.52f, 6.21f,2.52f, 6.03f,2.68f, 4,2.68f),
                        .68f,1.2f,.55f,Inlay,Steel,Seal);

                    // 상완 하단은 원래 점등부 양옆에서 끝낸다.
                    float Cuff(Vector2 p) => (side>0 ? 22.73f : 22.5f)+.24f*(p.x/Units-17)-.32f*(side*p.y/Units-2);
                    ShellPlate(Cuff,Outline(side, 15.91f,1.6f, 16.47f,1.05f, 17.88f,1.05f, 18.32f,1.50f,
                        18.32f,2.88f, 17.9f,3.46f, 16.75f,3.24f, 15.91f,2.64f),Glove);
                    Bolt(Cuff,17.75f*Units,side*2.73f*Units,4.3f);
                    for (int j=0; j<2; j++)
                    {
                        float u=16.35f+.45f*j;
                        Plate(Cuff,Outline(side, u,1.38f, u+.22f,1.38f, u+.52f,2.54f, u+.30f,2.54f),
                            .9f,1.4f,.65f,Seal,Inlay,Seal);
                    }
                }

                // 어깨와 상완 사이의 어두운 공간에 금속 레일과 양 끝의 받침을 넣는다.
                float Rail(Vector2 p) => 23.29f+.55f*(p.x/Units-10);
                Plate(Rail,Outline(1, 9.73f,-.78f, 13.19f,-.78f, 13.19f,.78f, 9.73f,.78f),
                    0,18,2,Recess,Inlay,Seal);
                for (int side=-1;side<=1;side+=2)
                    Plate(Rail,Outline(side, 10,.16f, 12.92f,.16f, 12.92f,.57f, 10,.57f),
                        3.5f,4,3.4f,Glove,Edge,Steel);
                foreach(float u in new[]{9.64f,12.67f})
                {
                    Plate(Rail,Outline(1, u,-.74f, u+.13f,-.91f, u+.38f,-.91f, u+.53f,-.74f,
                        u+.53f,.74f, u+.38f,.91f, u+.13f,.91f, u,.74f),5.2f,14,2.6f,Steel,Glove,Inlay);
                    float PinSeat(Vector2 p) => Rail(p)+5.2f/Units;
                    Bolt(PinSeat,(u+.265f)*Units,-.49f*Units,3.2f);
                    Bolt(PinSeat,(u+.265f)*Units, .49f*Units,3.2f);
                }

                ShoulderWing(1);
                ShoulderWing(-1);
            }

            void ShoulderWing(int side)
            {
                wing=side;
                float PlateFace(Vector2 p) => 8.53f-(.084f*p.x+.042f*side*p.y)/Units;
                ShellPlate(PlateFace,Outline(side, 5.14f,2.96f, 2.63f,2.03f, 1.17f,.85f, .94f,-3.11f,
                    1.35f,-3.49f, 4.16f,-2.54f, 4.88f,-1.83f, 5.65f,-.35f, 8.66f,.70f, 9.58f,2.39f,
                    9.25f,2.89f),Enamel);
                Bolt(PlateFace,1.82f*Units,-2.55f*Units*side,5.3f);
                Bolt(PlateFace,8.52f*Units,2.04f*Units*side,5.3f);
                Bolt(PlateFace,2.3f*Units,.97f*Units*side,4.6f);
                Plate(PlateFace,Outline(side, 4.02f,.94f, 3.65f,.62f, 2.21f,-1.69f,
                    2.69f,-1.88f, 4.48f,.20f, 7.55f,1.34f, 7.85f,1.96f, 7.49f,2.33f),
                    .84f,1.52f,1.26f,Inlay,Steel,Seal);
                Plate(PlateFace,Outline(side, 4.67f,.69f, 6.92f,1.55f, 7.02f,1.83f, 4.76f,.99f),
                    1.64f,1.24f,.52f,Strip,Inlay,Seal);
            }
        }
    }
}
