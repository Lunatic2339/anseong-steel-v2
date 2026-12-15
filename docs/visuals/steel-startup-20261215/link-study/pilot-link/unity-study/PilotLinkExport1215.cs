using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Anseong.Skirmish;
using Object = UnityEngine.Object;
namespace Anseong.EditorTools
{
    public static class PilotLinkExport1215
    {
        const string Dir = "Logs/PilotLink1215/";
        static void Put(BinaryWriter w, Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        public static void Run()
        {
            EditorSceneManager.OpenScene(SkirmishSandboxMenu.MapBossAct1ScenePath);
            var arm = Object.FindAnyObjectByType<SkirmishMechArms>();
            if(!arm) throw new Exception("Pilot not found");
            var obj = new SerializedObject(arm);
            var skins = arm.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Debug.Log("PILOT_LINK "+PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(arm.gameObject));
            var info=new System.Text.StringBuilder();
            int n=0;
            using(var w = new BinaryWriter(File.Create(Dir+"arms.bin")))
            foreach(var side in new[]{"Left","Right"})
            {
                var a = obj.FindProperty(side.ToLowerInvariant());
                var hand = (Transform)a.FindPropertyRelative("hand").objectReferenceValue;
                var fore = (Transform)a.FindPropertyRelative("fore").objectReferenceValue;
                Transform Bone(string suffix) => hand.GetComponentsInChildren<Transform>(true).First(t=>t.name.EndsWith("Hand"+suffix));
                var axis=(hand.position-fore.position).normalized;
                var up=Vector3.ProjectOnPlane(Bone("Index1").position-Bone("Pinky1").position, axis).normalized;
                var frame=Quaternion.Inverse(Quaternion.LookRotation(axis,up));
                float length=Vector3.Distance(hand.position,fore.position);
                Vector3 Local(Vector3 world) => frame*(world-hand.position)*(.268f/length);
                info.AppendLine($"{side} forearm={length} hand={hand.name}, idx1={Local(Bone("Index1").position):F4} thumb3={Local(Bone("Thumb3").position):F4}");
                foreach(var skin in skins.OrderBy(s=>s.name))
                {
                    string root="v066_mixamorig_"+side;
                    if(!skin.name.StartsWith(root+"Hand") && skin.name!=root+"ForeArm") continue;
                    var m=Object.Instantiate(skin.sharedMesh);
                    var bones=skin.bones;
                    var matrices=m.bindposes.Select((bind,i)=>bones[i].localToWorldMatrix*bind).ToArray();
                    var weights=m.boneWeights;
                    var xyz=m.vertices;var nm=m.normals;var uv=m.uv;var tris=m.triangles;
                    var box=new Bounds();
                    var mat=skin.sharedMaterial;
                    var texture=mat.mainTexture;
                    if(n==0 && texture){
                        var old = RenderTexture.active;
                        var rt = RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                        Graphics.Blit(texture,rt);RenderTexture.active=rt;
                        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                        image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                        image.Apply();
                        File.WriteAllBytes(Dir+"albedo.png",image.EncodeToPNG());
                        RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(image);
                        info.AppendLine($"image={AssetDatabase.GetAssetPath(texture)} {texture.width}x{texture.height}");
                    }
                    w.Write(skin.name);
                    w.Write(xyz.Length);w.Write(tris.Length);
                    for(int j=0;j<xyz.Length;j++){
                        var bw=weights[j];
                        Vector3 p=Vector3.zero,nn=Vector3.zero;
                        void Blend(int i,float w){if(w>0){var matrix=matrices[i];p+=matrix.MultiplyPoint3x4(xyz[j])*w;nn+=matrix.inverse.transpose.MultiplyVector(nm[j])*w;}}
                        Blend(bw.boneIndex0,bw.weight0);Blend(bw.boneIndex1,bw.weight1);Blend(bw.boneIndex2,bw.weight2);Blend(bw.boneIndex3,bw.weight3);
                        var pt=Local(p);
                        var normal=(frame*nn).normalized;
                        if(j==0)box=new Bounds(pt,Vector3.zero);
                        box.Encapsulate(pt);Put(w,pt);Put(w,normal);
                        w.Write(uv[j].x);w.Write(uv[j].y);
                    }
                    foreach(var idx in tris) w.Write(idx);
                    info.AppendLine($"{skin.name} {xyz.Length} v {tris.Length/3} f {box.center:F4} {box.size:F4} {mat.name} {skin.enabled} {skin.gameObject.activeInHierarchy}");
                    Object.DestroyImmediate(m);n++;
                }
            }
            File.WriteAllText(Dir+"manifest.txt",info.ToString());
            if(n!=34) throw new Exception("Unexpected number of skinned parts: "+n);
            Debug.Log("PILOT_LINK_OK "+n);
        }
    }
}
