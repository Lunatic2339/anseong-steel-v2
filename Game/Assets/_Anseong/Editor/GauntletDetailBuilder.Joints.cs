using System;
using System.Linq;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class GauntletDetailBuilder
    {
        sealed partial class Shell
        {
            // 오른손 바인드 자세에서 도면을 잡고 마지막에만 좌우를 뒤집는다.
            bool fitting;
            Vector3 Mirror(Vector3 p) => left ? new Vector3(-p.x,p.y,p.z) : p;

            // 전완 도면의 각인 바깥, 기존 마모 지도의 결만 있는 부분을 사용한다.
            Vector4 JointUV(Vector3 p) => new Vector4(
                .36f + (p.y > 55 ? p.y-67 : p.y-43) * .013f,
                .18f + (p.z + .4f*(Mathf.Abs(p.x)-24)) * .015f, 0, 0);

            void FingerPlates(SkinnedMeshRenderer hand)
            {
                fitting = true;
                var bones = hand.bones;
                var bind = source.bindposes;
                var skins = hand.transform.root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                // 마디 경계에 이웃 뼈를 따르는 정점도 있다. 덧판은 주된 뼈 하나에만 고정한다.
                void Cap(string part, float x, float y, float z)
                {
                    var skin = skins.Single(s => s.name == hand.name + part);
                    var mesh = skin.sharedMesh;
                    if (!skin.bones.SequenceEqual(bones) || !mesh.bindposes.SequenceEqual(bind))
                        throw new InvalidOperationException("Finger bind mismatch " + skin.name);
                    var bone = mesh.boneWeights.GroupBy(w=>w.boneIndex0).OrderByDescending(g=>g.Count()).First();
                    if (bone.Count() <= mesh.vertexCount/2 || !bones[bone.Key])
                        throw new InvalidOperationException("No dominant joint " + skin.name);
                    joint = new BoneWeight { boneIndex0=bone.Key, weight0=1 };
                    FingerCap(mesh, new Vector3(x,y,z).normalized, part.StartsWith("Thumb"), part[part.Length-1]);
                    if (part=="Thumb1") ThumbPivot();
                }

                // v066의 굽혀진 각 마디가 뻗는 방향. 폭과 판의 안착 높이는 원본 표면에서 구한다.
                Cap("Thumb1", -.49f, -.86f, .15f);
                Cap("Thumb2", -.63f, -.74f, .24f);
                Cap("Thumb3", -.13f, -.99f, -.07f);
                Cap("Index1", -.24f, -.93f, .29f);
                Cap("Index2", -.67f, -.74f, .08f);
                Cap("Index3", -.83f, -.55f, -.12f);
                Cap("Middle1", -.23f, -.94f, .26f);
                Cap("Middle2", -.83f, -.55f, -.09f);
                Cap("Middle3", -.92f, -.32f, -.24f);
                Cap("Ring1", -.23f, -.97f, .06f);
                Cap("Ring2", -.74f, -.67f, -.01f);
                Cap("Ring3", -.88f, -.46f, -.07f);
                Cap("Pinky1", -.30f, -.95f, .07f);
                Cap("Pinky2", -.77f, -.63f, .01f);
                Cap("Pinky3", -.91f, -.42f, .01f);
            }

            void FingerCap(Mesh mesh, Vector3 u, bool thumb, char segment)
            {
                var outside = thumb ? new Vector3(-.11f,0,1) : new Vector3(1,-.4f,0);
                var v = Vector3.Cross(outside,u).normalized;
                var n = Vector3.Cross(u,v);
                var bounds = new Bounds();
                bool first = true;
                foreach (var raw in mesh.vertices)
                {
                    var p = Mirror(raw);
                    var projected = new Vector3(Vector3.Dot(p,u),Vector3.Dot(p,v),Vector3.Dot(p,n));
                    if (first) bounds = new Bounds(projected, Vector3.zero);
                    else bounds.Encapsulate(projected);
                    first = false;
                }
                var center = u*bounds.center.x + v*bounds.center.y + n*bounds.max.z;
                float length = bounds.size.x * (segment=='2' ? .33f : .36f);
                float width = bounds.size.y * (segment=='3' ? .35f : .40f);
                if (thumb)
                {
                    // 엄지의 회전구가 인접 마디와 겹친다. 구를 제외한 평평한 부분에만 올린다.
                    center = segment=='1' ? new Vector3(23.25f,47.11f,5.07f) :
                             segment=='2' ? new Vector3(21.84f,45.94f,5.88f) : new Vector3(20.24f,42.43f,6.18f);
                    length = segment=='1' ? .76f : segment=='2' ? .98f : 1.02f;
                    width = segment=='1' ? .61f : .73f;
                }
                Vector3 At(Vector2 p, float z) => Mirror(center + u*(p.x*length) + v*(p.y*width) + n*z);

                // 탄성 받침, 어두운 옆면, 빛을 받는 경사면, 손끝 쪽으로 좁아지는 금속판.
                var outline = segment=='1' ?
                    Shape(-1,-.76f, -.83f,-1, .64f,-.92f, 1,-.48f, 1,.48f, .64f,.92f, -.83f,1, -1,.76f) :
                    Shape(-1,-.46f, -.58f,-1, .72f,-.79f, 1,-.44f, 1,.44f, .72f,.79f, -.58f,1, -1,.46f);
                var paint = segment=='1' ? Glove : segment=='2' ? Steel : Inlay;
                for (int i=0; i<outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i+1)%outline.Length];
                    var rim = segment=='3' ? Steel : i==1 || i==5 ? Glove : Edge;
                    Face(At(a,-.57f), At(b,-.57f), At(b,-.22f), Seal, At(a,-.22f));
                    Face(At(a,-.22f), At(b,-.22f), At(b*.89f,.04f), Inlay, At(a*.89f,.04f));
                    Face(At(a*.89f,.04f), At(b*.89f,.04f), At(b*.79f,.115f), rim, At(a*.79f,.115f));
                    Face(At(a*.79f,.115f), At(b*.79f,.115f), At(Vector2.zero,.146f), paint);
                }
                if (segment!='1' || thumb) return;
                // 첫 마디만 손등의 평행 홈을 이어받는다.
                for (int j=0; j<2; j++)
                {
                    float x = -.56f + .21f*j;
                    Face(At(new Vector2(x,-.43f),.152f), At(new Vector2(x+.09f,-.43f),.152f),
                        At(new Vector2(x+.21f,.43f),.152f), Inlay, At(new Vector2(x+.12f,.43f),.152f));
                }
            }

            // 축 둘레를 따라 바깥 테두리에서 안쪽 홈까지 한 단면을 돌린다.
            void Turn(Vector3 axis, Vector3 origin, int count, params (float r,float z,Color32 color)[] profile)
            {
                var u = Vector3.Cross(Vector3.forward,axis);
                var v = Vector3.forward;
                var ring = Disc(0,0,1,count);
                Vector3 At(int i, int k) => Mirror(origin + (u*ring[i].x + v*ring[i].y)*profile[k].r + axis*profile[k].z);
                for (int i=0; i<count; i++)
                {
                    int j = (i+1)%count;
                    for (int k=1; k<profile.Length; k++)
                    {
                        Vector3? last = profile[k].r == 0 ? (Vector3?)null : At(i,k);
                        Face(At(i,k-1),At(j,k-1),At(j,k),profile[k].color,last);
                    }
                }
            }

            void ThumbPivot()
            {
                // 주먹을 뻗었을 때 조종석을 향하는 엄지 뿌리의 둥근 옆면.
                var center = new Vector3(22.09f,48.01f,3.24f);
                var axis = new Vector3(-.76f,.65f,0).normalized;
                Turn(axis, center, 16, (.8f,-.6f,Seal), (.8f,-.03f,Inlay), (.69f,.08f,Edge),
                    (.50f,.08f,Glove), (.44f,.02f,Steel), (0,.02f,Recess));
                Turn(axis, center, 6, (.35f,.015f,Inlay), (.28f,.11f,Steel), (0,.11f,Glove));
            }

            void ElbowBearing()
            {
                fitting = true;
                var center = new Vector3(23.47f,66.6f,-4.89f);
                var axis = new Vector3(1,.4f,0).normalized;
                var u = Vector3.Cross(Vector3.forward,axis);
                var v = Vector3.forward;
                Turn(axis, center, 32, (1.94f,-.65f,Seal), (1.94f,.04f,Seal), (1.81f,.19f,Steel),
                    (1.69f,.19f,Inlay), (1.58f,.32f,Edge), (1.21f,.32f,Steel),
                    (1.13f,.23f,Inlay), (1.13f,.10f,Seal), (.92f,.10f,Recess),
                    (.87f,.22f,Steel), (.76f,.29f,Edge), (0,.29f,Inlay));
                Turn(axis, center, 6, (.66f,.28f,Seal), (.56f,.42f,Edge), (.30f,.42f,Glove),
                    (.25f,.36f,Steel), (0,.36f,Recess));
                foreach (var p in Disc(0,0,1.4f,6))
                    Turn(axis, center+u*p.x+v*p.y, 8, (.119f,.316f,Seal), (.09f,.346f,Inlay), (0,.346f,Recess));
            }
        }
    }
}
