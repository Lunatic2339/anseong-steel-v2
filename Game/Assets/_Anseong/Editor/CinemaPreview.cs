using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using Anseong.Skirmish;
using Object=UnityEngine.Object;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        static CinemaStage AttachCinema(FoundryStage stage)
        {
            const string art="Assets/_Anseong/Art/CinemaPanels/";
            T Load<T>(string path)where T:Object
            {
                var item=AssetDatabase.LoadAssetAtPath<T>(path);
                if(!item)throw new FileNotFoundException(path);
                return item;
            }
            var c=stage.gameObject.AddComponent<CinemaStage>();
            c.stage=stage;
            c.score=Load<AudioClip>(art+"Overture.ogg");
            c.intact=Load<Mesh>("Assets/MapShowcase/Meshes/B04_SteelHall_Mesh0.asset");
            c.shutterMaterial=Load<Material>("Assets/Map35/ExternalReferenceCandidate/Materials/SOURCE_modular_factory_facade__modular_factory_facade_garage.mat");
            c.bayShell=Load<Mesh>("Assets/MapShowcase/Meshes/B01_Hangar_Shell.asset");
            c.bayFinish=Load<Material>("Assets/MapShowcase/Buildings/B01_Hangar/B01_Hangar.mat");
            c.steelShader=Shader.Find("Standard");
            c.panelShader=Load<Shader>(art+"CinemaConsole.shader");
            c.cloudShader=Load<Shader>(art+"CinemaAir.shader");
            c.panels=new[]{"Security","Orbit","Harbour","Fleet","Clearance"}.Select(n=>Load<Texture2D>(art+n+".jpg")).ToArray();
            c.moves=new[]{"GS_crouching_2","GS_walk_1","GS_run_2","GS_idle_1","MX_roar","MS_clash_press"}.Select(n=>
                AssetDatabase.LoadAllAssetsAtPath("Assets/_Anseong/Art/BossMecha/Motions/"+n+".fbx")
                    .OfType<AnimationClip>().First(clip=>!clip.name.StartsWith("__preview__"))).ToArray();
            // Actors are copies in the disposable scene. Never drive the live pilot's IK or the duel's animator.
            c.giant=Object.Instantiate(stage.boss,stage.transform,true);
            c.pilot=Object.Instantiate(stage.robot,stage.transform,true);
            c.giant.gameObject.SetActive(true);c.pilot.gameObject.SetActive(true);
            var body=c.giant.GetComponentInChildren<Animator>();
            if(MeasureHeight(body.gameObject,out float minY,out _))
            {
                c.sole=Mathf.Min(body.GetBoneTransform(HumanBodyBones.LeftFoot).position.y,
                                body.GetBoneTransform(HumanBodyBones.RightFoot).position.y)-minY-.16f;
                Debug.Log("[Cinema] heel "+c.sole);
            }
            var motion=new SerializedObject(stage.boss.GetComponent<BossMotion>());
            c.bladeAxis=motion.FindProperty("bladeAxis").vector3Value;
            c.bladeEdge=motion.FindProperty("edgeAxis").vector3Value;
            c.blade=c.giant.Find("Boss sword");
            c.blade.gameObject.SetActive(true);
            foreach(Transform node in c.giant)if(node!=c.blade && !node.GetComponent<Animator>())node.gameObject.SetActive(false);
            var arms=c.pilot.GetComponentInChildren<SkirmishMechArms>(true);
            arms.SetLocalPilot(false);
            arms.SetPilotView(false);
            arms.SetSword(true);
            arms.Apply(.02f,true);
            c.pilotHand=arms.SwordHand;
            if(!arms.RightFist(out var grip,out var axis,out _,out _))throw new InvalidDataException("Missing player grip");
            c.pilotGrip=c.pilotHand.InverseTransformPoint(grip);
            c.pilotAxis=c.pilotHand.InverseTransformDirection(axis);
            foreach(var actor in new[]{c.giant,c.pilot})
            {
                foreach(var script in actor.GetComponentsInChildren<MonoBehaviour>(true))
                    if(script)Object.DestroyImmediate(script);
                foreach(var col in actor.GetComponentsInChildren<Collider>(true))if(col)Object.DestroyImmediate(col);
                foreach(var rigid in actor.GetComponentsInChildren<Rigidbody>(true))if(rigid)Object.DestroyImmediate(rigid);
                foreach(var renderer in actor.GetComponentsInChildren<Renderer>(true))
                {
                    if(!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)){renderer.enabled=false;continue;}
                    if(renderer.transform.IsChildOf(c.blade))renderer.enabled=true;
                    if(renderer is SkinnedMeshRenderer skin)skin.updateWhenOffscreen=true;
                    renderer.shadowCastingMode=ShadowCastingMode.On;
                    renderer.gameObject.layer=0;
                }
                foreach(var animator in actor.GetComponentsInChildren<Animator>(true))animator.enabled=false;
                actor.gameObject.SetActive(false);
            }
            Debug.Log("[Cinema] staged "+c.moves.Length+" motions, "+c.score.length+"s");
            return c;
        }

        public static void CinemaPreview()
        {
            var folder=Path.Combine(Environment.GetEnvironmentVariable("CINEMA_DIR"),Environment.GetEnvironmentVariable("CINEMA_VIEW"));
            Directory.CreateDirectory(folder);
            var stage=PrepareFoundry(true);
            var c=AttachCinema(stage);
            var map=UnityEngine.SceneManagement.SceneManager.GetSceneByPath(MapScenePath);
            typeof(SkirmishMapLoader).GetMethod("FixParticleCurves",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)
                .Invoke(null,new object[]{map});
            // EditMode Camera.Render does not refresh skinning between manual graph samples.
            var skins=new[]{c.giant,c.pilot,stage.boss,stage.robot}.SelectMany(root=>root.GetComponentsInChildren<SkinnedMeshRenderer>(true)).Distinct().Select(s=>{
                var node=new GameObject("Sampled pose");
                node.transform.SetParent(s.transform,false);
                var mesh=new Mesh();
                mesh.MarkDynamic();
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=node.AddComponent<MeshRenderer>();
                r.sharedMaterials=s.sharedMaterials;
                return (skin:s,mesh:mesh,copy:r);
            }).ToArray();
            var eye=stage.eye;
            eye.stereoTargetEye=StereoTargetEyeMask.None;
            eye.useOcclusionCulling=false;
            eye.nearClipPlane=.14f;eye.farClipPlane=2300;
            var view=Object.FindAnyObjectByType<SkirmishView>(FindObjectsInactive.Include);
            var settings=SkirmishSettings.BossAct1OnMap();
            settings.singlePlayer=settings.intro=true;
            settings.introVideoSeconds=63.8167f;
            var session=new SkirmishSession(settings);
            session.SetReady(true,true);session.CompleteCalibration();
            var state=session.State;
            state.phase=SkirmishPhase.Fighting;state.stage=SceneStage.Entrance;
            state.mech=settings.IntroSeat;
            var face=Quaternion.Euler(0,settings.mechYaw,0);
            bool movie=Environment.GetEnvironmentVariable("CINEMA_MOVIE")=="1";
            var times=new[]{.6f,2.09f,2.63f,5.3f,8.3f,9.7f,11f,12.7f,14.65f,16.4f,18.9f,21f,22.5f,23.8f,25.7f,28.51f,28.9f,31.55f,33.4f,35.16f,37f,38.8f,41.12f,42.15f,43.65f,44.8f,46.4f,48.8f,49.6f,50.9f,52.65f,54.1f,55.28f,56f,57.98f};
            int fps=24;
            int w=movie?1280:848,h=w*9/16;
            int frames=movie?60*fps:times.Length;
            int first=0;
            if(movie && Environment.GetEnvironmentVariable("CINEMA_BOOTH_ONLY")=="1")
            {
                first=28*fps;
                frames=41*fps;
            }
            bool inspect=!movie && Environment.GetEnvironmentVariable("CINEMA_EYES")=="1";
            // Approximate both eye views including head turns. No headset or XR runtime required.
            var angles=new (float seconds,float yaw,float pitch)[]{
                (.7f,0,16),(10,0,-6),(25,0,0),(28.65f,0,0),(29.25f,0,0),
                (31,0,0),(31,-46,12),(31,46,12),(31,0,37),(33.5f,0,0),
                (38.2f,0,0),(43.7f,0,0),(47,0,-12),(52,0,0),(55.2f,0,0)};
            if(inspect){w=h=896;frames=angles.Length*2;}
            var target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);
            target.Create();
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);
            eye.targetTexture=target;
            eye.aspect=w/(float)h;
            for(int i=first;i<frames;i++)
            {
                float t=inspect?angles[i/2].seconds:movie?i/(float)fps:times[i];
                if(t<CinemaStage.Inside)
                {
                    c.Draw(t);
                    eye.transform.SetPositionAndRotation(c.Viewpoint,c.Look);
                    eye.fieldOfView=c.Fov;
                    if(inspect)
                    {
                        var pose=angles[i/2];
                        var look=Quaternion.Euler(pose.pitch,c.Look.eulerAngles.y+pose.yaw,0);
                        var shift=look*Vector3.right*((i%2==0?-.5f:.5f)*.064f);
                        eye.transform.SetPositionAndRotation(c.TrackingPosition+shift,look);
                        eye.fieldOfView=91;
                    }
                }
                else
                {
                    c.End();
                    state.stageTimer=t+SkirmishSettings.IntroLead;
                    state.gruntIndex=0;
                    state.gruntPosition=settings.IntroSeat+face*Vector3.forward*CinemaStage.CockpitDistance(t);
                    view.Show(session,face*Vector3.forward,0);
                    stage.seat.MechYaw=settings.mechYaw;
                    var origin=settings.IntroSeat+face*stage.eyeOffset;
                    stage.seat.PlaceCockpit(origin,true);
                    stage.arms.Apply(.02f,true);
                    eye.transform.SetPositionAndRotation(origin,Quaternion.LookRotation(settings.IntroDirection));
                    eye.fieldOfView=75.2f;
                }
                foreach(var item in skins)
                {
                    var skin=item.skin;
                    bool visible=skin.enabled&&skin.gameObject.activeInHierarchy&&!skin.forceRenderingOff&&skin.sharedMesh!=null;
                    item.copy.enabled=visible;
                    if(!visible)continue;
                    skin.BakeMesh(item.mesh,true);
                    item.copy.shadowCastingMode=skin.shadowCastingMode;
                    skin.enabled=false;
                }
                eye.Render();
                foreach(var item in skins)if(item.copy.enabled)item.skin.enabled=true;
                RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,w,h),0,0,false);
                RenderTexture.active=null;
                File.WriteAllBytes(Path.Combine(folder,i.ToString("D4")+".jpg"),pixels.EncodeToJPG(95));
                if(!movie || i%120==0)Debug.Log("[Cinema] frame "+i+" @"+t+" boss "+c.giant.position+" pilot "+c.pilot.position);
            }
            c.End();
            c.ReleaseGraph();
            eye.targetTexture=null;
            target.Release();
            Debug.Log("[Cinema] recorded "+(frames-first));
        }
    }
}
