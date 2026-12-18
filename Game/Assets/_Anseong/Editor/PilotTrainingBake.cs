using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anseong.Skirmish;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        // 같은 리그·동작에서 첫 가로베기 한 번만 뽑는다. 두 번째 내려치기 전에 끝낸다.
        // 실전 리그와 영상 배우를 움직이지 않도록 임시 복제본에서만 샘플링한다.
        static void BakeTrainingSweep(CinemaStage cinema)
        {
            var stage=cinema.stage;
            var arena=new GameObject("Training motion capture").transform;
            var actor=Object.Instantiate(cinema.giant,arena,true);
            try
            {
                var rig=new FoundryRig(stage.library,actor,stage.reference);
                var duel=new FoundryDuel(rig.Timing,true);
                duel.StartFromIntro(Vector2.up*31.5f);
                const float dt=1f/60;
                for(int i=0;i<1800 && duel.Take!="cross";i++)duel.Tick(dt,default,true,false);
                if(duel.Take!="cross")throw new InvalidDataException("First swing missing");

                var skins=actor.GetComponentInChildren<Animator>(true).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var joints=new List<Transform>();
                var offsets=new List<Matrix4x4>();
                var positions=new List<Vector3>();
                var normals=new List<Vector3>();
                var indices=new List<Vector4>();
                var weights=new List<Vector4>();
                var edges=new List<Vector3>();

                // 삼각형의 세 변까지의 거리로 화면상 일정한 굵기의 와이어를 그린다.
                void Append(Mesh source,int[] remap,int rigid=-1)
                {
                    var p=source.vertices;
                    var n=source.normals;
                    var w=source.boneWeights;
                    var tris=source.triangles;
                    for(int k=0;k<tris.Length;k++)
                    {
                        int v=tris[k];
                        positions.Add(p[v]);
                        normals.Add(n[v]);
                        var bone=rigid>=0 ? new BoneWeight { boneIndex0=rigid,weight0=1 } : w[v];
                        indices.Add(rigid>=0 ? new Vector4(rigid,0,0,0) : new Vector4(remap[bone.boneIndex0],
                            remap[bone.boneIndex1],remap[bone.boneIndex2],remap[bone.boneIndex3]));
                        weights.Add(new Vector4(bone.weight0,bone.weight1,bone.weight2,bone.weight3));
                        edges.Add(new Vector3(k%3==0?1:0,k%3==1?1:0,rigid>=0?1:0));
                    }
                }
                foreach(var skin in skins)
                {
                    if(!skin.enabled || !skin.sharedMesh)continue;
                    var bones=skin.bones;
                    var rest=skin.sharedMesh.bindposes;
                    var remap=new int[bones.Length];
                    var used=new bool[bones.Length];
                    foreach(var k in skin.sharedMesh.boneWeights)
                    {
                        if(k.weight0>0)used[k.boneIndex0]=true;
                        if(k.weight1>0)used[k.boneIndex1]=true;
                        if(k.weight2>0)used[k.boneIndex2]=true;
                        if(k.weight3>0)used[k.boneIndex3]=true;
                    }
                    for(int slot=0;slot<used.Length;slot++)
                    {
                        if(!used[slot])continue;
                        int j=0;
                        while(j<joints.Count && (joints[j]!=bones[slot] || offsets[j]!=rest[slot]))j++;
                        if(j==joints.Count)
                        {
                            joints.Add(bones[slot]);
                            offsets.Add(rest[slot]);
                        }
                        remap[slot]=j;
                    }
                    Append(skin.sharedMesh,remap);
                }
                int bodyJoints=joints.Count;
                Debug.Log($"[Training] skins={skins.Length}, bodyJoints={bodyJoints}");
                foreach(var part in actor.Find("Boss sword").GetComponentsInChildren<MeshFilter>(true))
                {
                    if(!part.sharedMesh)continue;
                    Append(part.sharedMesh,null,joints.Count);
                    joints.Add(part.transform);
                    offsets.Add(Matrix4x4.identity);
                }
                if(joints.Count>256 || joints.Count==bodyJoints)
                    throw new InvalidDataException("Invalid training rig or missing sword");
                var mesh=new Mesh { name="Training boss",indexFormat=IndexFormat.UInt32 };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,edges);
                mesh.SetUVs(1,indices);
                mesh.SetUVs(2,weights);
                mesh.SetTriangles(Enumerable.Range(0,positions.Count).ToArray(),0);
                mesh.bounds=new Bounds(Vector3.zero,Vector3.one*5);
                cinema.trainingBoss=mesh;
                cinema.trainingJoints=joints.Count;

                // 보스만 와이어로 투영한다. 내 검은 실전의 UV와 재질을 그대로 쓰고 손잡이 기준으로 정렬한다.
                var sword=Object.Instantiate(stage.arms.Sword.GetComponent<MeshFilter>().sharedMesh);
                sword.name="Training sword";
                var points=sword.vertices;
                if(!SwordShape.Measure(points,.15f,out var grip,out var along,out var edge,out float length))
                    throw new InvalidDataException("Training sword grip missing");
                var basis=Quaternion.Inverse(Quaternion.LookRotation(along,edge));
                var surface=sword.normals;
                for(int i=0;i<points.Length;i++)
                {
                    var p=basis*(points[i]-grip)/(length*.85f);
                    // 뒤로 튀어나온 손잡이가 눈 가까이 들어오지 않게 한다.
                    if(p.z<0)p.z*=.48f;
                    points[i]=p;
                    surface[i]=basis*surface[i];
                }
                sword.vertices=points;
                sword.normals=surface;
                sword.RecalculateTangents();
                sword.RecalculateBounds();
                cinema.trainingSword=sword;
                var lighting=AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Anseong/Art/Shaders/PilotSword.shader");
                if(!lighting)throw new FileNotFoundException("Pilot sword shader missing");
                cinema.trainingSwordMaterial=new Material(stage.arms.Sword.sharedMaterial)
                    { name="Training sword steel",shader=lighting };

                var frames=new List<Matrix4x4>();
                int contact=-1;
                for(int frame=0;frame<360;frame++)
                {
                    rig.Apply(duel,arena,default,Vector3.zero);
                    if(duel.HitIndex==1 && contact<0)contact=frame;
                    var pose=Matrix4x4.Scale(Vector3.one/35)*Matrix4x4.Translate(-actor.position);
                    for(int i=0;i<joints.Count;i++)
                        frames.Add(pose*joints[i].localToWorldMatrix*offsets[i]);
                    if(frame==0 || frame==contact)
                        Debug.Log($"[Training] frame={frame} chest={pose.MultiplyPoint(rig.Chest)} grip={pose.MultiplyPoint(rig.Grip)} tip={pose.MultiplyPoint(rig.Grip+actor.Find("Boss sword").forward*26)}");
                    if(contact>0 && frame>=contact+24)break;
                    duel.Tick(dt,default,true,false);
                }
                if(contact<=0 || duel.HitIndex!=1)throw new InvalidDataException("Invalid sweep timing");
                cinema.trainingContact=contact;
                cinema.trainingPoses=frames.ToArray();
                Debug.Log($"[Training] boss {cinema.trainingBoss.vertexCount}, sword {cinema.trainingSword.vertexCount} vertices, {joints.Count} joints, contact {contact}");
            }
            finally { Object.DestroyImmediate(arena.gameObject); }
        }
    }
}
