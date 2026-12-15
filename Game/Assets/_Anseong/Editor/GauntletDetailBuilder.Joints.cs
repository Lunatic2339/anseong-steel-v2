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
                }

                // v066의 굽혀진 각 마디가 뻗는 방향. 폭과 판의 안착 높이는 원본 표면에서 구한다.
                Cap("Thumb1", -.16f, -.95f, .25f);
                Cap("Thumb2", -.49f, -.83f, .28f);
                Cap("Thumb3", -.22f, -.98f, .02f);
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
                var outside = thumb ? new Vector3(-.35f,0,1) : new Vector3(1,-.4f,0);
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
                float length = bounds.size.x * (thumb ? .29f : .345f);
                float width = Mathf.Min(.78f,bounds.size.y * (segment=='3' ? .32f : .365f));
                Vector3 At(Vector2 p, float z) => Mirror(center + u*(p.x*length) + v*(p.y*width) + n*z);

                // 탄성 받침, 어두운 옆면, 빛을 받는 경사면, 손끝 쪽으로 좁아지는 금속판.
                var outline = Shape(-1,-.61f, -.78f,-1, .60f,-.94f, 1,-.55f, 1,.55f, .60f,.94f, -.78f,1, -1,.61f);
                var paint = segment=='1' ? Glove : segment=='2' ? Steel : Inlay;
                for (int i=0; i<outline.Length; i++)
                {
                    var a = outline[i];
                    var b = outline[(i+1)%outline.Length];
                    Face(At(a,-.56f), At(b,-.56f), At(b,-.11f), Seal, At(a,-.11f));
                    Face(At(a,-.11f), At(b,-.11f), At(b*.91f,.04f), Inlay, At(a*.91f,.04f));
                    Face(At(a*.91f,.04f), At(b*.91f,.04f), At(b*.72f,.15f), segment=='3' ? Steel : Edge, At(a*.72f,.15f));
                    Face(At(a*.72f,.15f), At(b*.72f,.15f), At(Vector2.zero,.15f), paint);
                }
                if (segment=='3') return;
                Face(At(new Vector2(-.42f,-.46f),.158f), At(new Vector2(-.26f,-.46f),.158f),
                    At(new Vector2(-.26f,.46f),.158f), Seal, At(new Vector2(-.42f,.46f),.158f));
            }

            void ElbowBearing()
            {
                fitting = true;
                var center = new Vector3(23.47f,66.6f,-4.89f);
                var axis = new Vector3(1,.4f,0).normalized;
                var u = Vector3.Cross(Vector3.forward,axis);
                var v = Vector3.forward;
                // 축 둘레를 따라 바깥 테두리에서 안쪽 홈까지 한 단면을 돌린다.
                void Turn(Vector3 origin, int count, params (float r,float z,Color32 color)[] profile)
                {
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
                Turn(center, 32, (1.94f,-.65f,Seal), (1.94f,.04f,Seal), (1.81f,.19f,Steel),
                    (1.69f,.19f,Inlay), (1.58f,.32f,Edge), (1.21f,.32f,Steel),
                    (1.13f,.23f,Inlay), (1.13f,.10f,Seal), (.92f,.10f,Recess),
                    (.87f,.22f,Steel), (.76f,.29f,Edge), (0,.29f,Inlay));
                Turn(center, 6, (.66f,.28f,Seal), (.56f,.42f,Edge), (.30f,.42f,Glove),
                    (.25f,.36f,Steel), (0,.36f,Recess));
                foreach (var p in Disc(0,0,1.4f,6))
                    Turn(center+u*p.x+v*p.y, 8, (.119f,.316f,Seal), (.09f,.346f,Inlay), (0,.346f,Recess));
            }
        }
    }
}
