using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Anseong.EditorTools
{
    // Temporary isolated material review. No production prefab or scene is saved.
    public static class PilotLinkReview1215
    {
        const string Dir = "Logs/PilotLink1215/";
        const int W=1600, H=900;
        static Texture2D Load(string file) {
            var tex=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!tex.LoadImage(File.ReadAllBytes(Dir+file)))throw new Exception(file);
            tex.wrapMode=TextureWrapMode.Clamp;return tex;
        }
        static Material Plate(Camera cam,float z,string file,bool overlay) {
            var go=GameObject.CreatePrimitive(PrimitiveType.Quad);
            var mat=new Material(Shader.Find(overlay ? "Unlit/Transparent" : "Unlit/Texture"));
            mat.mainTexture=Load(file);mat.renderQueue=overlay?3900:1990;
            go.GetComponent<Renderer>().sharedMaterial=mat;
            go.transform.SetParent(cam.transform,false);go.transform.localPosition=Vector3.forward*z;
            float size=2*z*Mathf.Tan(39*Mathf.Deg2Rad);
            go.transform.localScale=new Vector3(size*W/H,size,1);
            return mat;
        }
        static Vector3 Read3(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Transform[] Build(Material[] mats){
            var meshes=Enumerable.Range(0,4).Select(i=>new List<CombineInstance>()).ToArray();
            using(var br=new BinaryReader(File.OpenRead(Dir+"arms.bin")))
            for(int i=0;i<34;i++){
                var name=br.ReadString();int nv=br.ReadInt32(),nt=br.ReadInt32();
                var p=new Vector3[nv]; var n=new Vector3[nv];var uv=new Vector2[nv];
                for(int j=0;j<nv;j++){
                    p[j]=.82f*Read3(br);n[j]=Read3(br);uv[j]=new Vector2(br.ReadSingle(),br.ReadSingle());
                }
                var idx=Enumerable.Range(0,nt).Select(k=>br.ReadInt32()).ToArray();
                var m=new Mesh(){name=name};
                m.vertices=idx.Select(k=>p[k]).ToArray();m.normals=idx.Select(k=>n[k]).ToArray();
                m.uv=idx.Select(k=>uv[k]).ToArray();
                m.SetUVs(1,Enumerable.Range(0,nt).Select(k=>k%3==0?Vector3.right:k%3==1?Vector3.up:Vector3.forward).ToList());
                m.triangles=Enumerable.Range(0,nt).ToArray();
                int group=(name.Contains("Right")?2:0)+(name.EndsWith("ForeArm")?1:0);
                meshes[group].Add(new CombineInstance(){mesh=m});
            }
            return meshes.Select((parts,j)=>{
                var go=new GameObject((j<2?"Left ":"Right ")+(j%2==0?"Fist":"Forearm"));
                var combined=new Mesh();combined.CombineMeshes(parts.ToArray(),true,false);
                go.AddComponent<MeshFilter>().sharedMesh=combined;
                go.AddComponent<MeshRenderer>().sharedMaterial=mats[j/2];
                return go.transform;
            }).ToArray();
        }
        static void Capture(Camera cam,string name) {
            cam.Render();
            var prev=RenderTexture.active;RenderTexture.active=cam.targetTexture;
            var tex=new Texture2D(W,H,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,W,H),0,0);tex.Apply();
            File.WriteAllBytes(Dir+name+".png",tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);RenderTexture.active=prev;
            Debug.Log("PILOT_REVIEW "+name);
        }
        public static void Run(){
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var cam=new GameObject("Pilot").AddComponent<Camera>();
            cam.transform.rotation=Quaternion.Euler(14,0,0);cam.fieldOfView=78;cam.aspect=(float)W/H;
            cam.nearClipPlane=.017f;cam.farClipPlane=12;cam.clearFlags=CameraClearFlags.SolidColor;
            cam.allowHDR=false;cam.allowMSAA=true;
            cam.targetTexture=new RenderTexture(W,H,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};
            Plate(cam,4,"world.png",false);
            var ui=Plate(cam,.022f,"ui0.png",true);
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Anseong/Editor/PilotLinkReview1215.shader");
            if(!shader||!shader.isSupported||ShaderUtil.ShaderHasError(shader))throw new Exception("Pilot shader not available");
            var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/LocalTests/ShieldV059/Textures/Robot_v059_BaseColor.png");
            if(!atlas)throw new Exception("Missing v066 color map");
            var mats=new[]{new Material(shader),new Material(shader)};
            foreach(var m in mats)m.mainTexture=atlas;
            var arms=Build(mats);
            for(int j=0;j<4;j++){
                var a=File.ReadAllText(Dir+"pose"+j+".txt").Split(' ').Select(v=>float.Parse(v,CultureInfo.InvariantCulture)).ToArray();
                ui.mainTexture=Load("ui"+j+".png");
                int k=1;
                for(int h=0;h<2;h++){
                    mats[h].SetFloat("_ScanTime",a[0]);mats[h].SetFloat("_Link",a[k++]);mats[h].SetFloat("_Solid",0);
                    for(int p=0;p<2;p++){
                        var part=arms[h*2+p];
                        part.position=new Vector3(a[k++],a[k++],-a[k++]);
                        part.rotation=new Quaternion(-a[k++],-a[k++],a[k++],a[k++]);
                        part.localScale=new Vector3(1,1,a[k++]);
                    }
                }
                string frame=new[]{"adjust","reach","guard","linked"}[j];
                Capture(cam,"unity-"+frame);
                if(j!=0){
                    foreach(var m in mats)m.SetFloat("_Solid",1);
                    Capture(cam,"unity-"+frame+"-armor");
                }
            }
            if(ShaderUtil.ShaderHasError(shader))throw new Exception("Pilot shader failed");
        }
    }
}
