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
            BakeTrainingSweep(c);
            Debug.Log("[Cinema] staged "+c.moves.Length+" motions, "+c.score.length+"s");
            return c;
        }

        // Sample actual rig transforms on a uniform clock. Keep cuts separate
        // from pose discontinuities when inspecting successive poses.
        static void MeasureOpening(CinemaStage c,string folder)
        {
            c.Draw(0,true);
            var rig=c.giant.GetComponentInChildren<Animator>(true);
            Transform B(HumanBodyBones id)=>rig.GetBoneTransform(id);
            var pilotParts=c.pilot.GetComponentsInChildren<Transform>(true);
            Transform P(string id)=>pilotParts.First(p=>p.name=="mixamorig:"+id);
            var joints=new[]{B(HumanBodyBones.Hips),B(HumanBodyBones.Head),B(HumanBodyBones.LeftFoot),
                B(HumanBodyBones.RightFoot),B(HumanBodyBones.RightHand),c.blade,P("Hips"),P("Head"),
                P("LeftFoot"),P("RightFoot"),P("LeftHand"),c.pilotHand,P("LeftLeg"),P("RightLeg")};
            using(var csv=new StreamWriter(Path.Combine(folder,"poses.csv")))
            {
                var columns="hip head lf rf hand blade waist helmet lp rp left right lk rk camera".Split(' ');
                csv.WriteLine("time,"+string.Join(",",columns.SelectMany(name=>
                    new[]{"x","y","z","qx","qy","qz","qw"}.Select(axis=>name+"_"+axis))));
                for(int frame=0;frame<CinemaStage.Inside*60;frame++)
                {
                    float t=frame/60f;
                    c.Draw(t,true);
                    csv.Write(FormattableString.Invariant($"{t:F5}"));
                    void Record(Vector3 p,Quaternion q)=>csv.Write(FormattableString.Invariant($",{p.x:F5},{p.y:F5},{p.z:F5},{q.x:F6},{q.y:F6},{q.z:F6},{q.w:F6}"));
                    foreach(var j in joints)Record(j.position,j.rotation);
                    Record(c.Viewpoint,c.Look);csv.WriteLine();
                }
            }
            foreach(var clip in c.moves)Debug.Log($"[Cinema] {clip.name} duration {clip.length} loop {clip.isLooping} speed {clip.averageSpeed}");
            Debug.Log("[Cinema] pilot "+c.pilot.position+" head "+P("Head").position+" axis "+P("Head").forward+" player eye "+c.stage.eyeOffset);
            c.End();
            c.ReleaseGraph();
        }

        public static void CinemaPreview()
        {
            var folder=Path.Combine(Environment.GetEnvironmentVariable("CINEMA_DIR"),Environment.GetEnvironmentVariable("CINEMA_VIEW"));
            Directory.CreateDirectory(folder);
            var stage=PrepareFoundry(true);
            var c=AttachCinema(stage);
            if(Environment.GetEnvironmentVariable("CINEMA_AUDIT")=="1"){MeasureOpening(c,folder);return;}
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
            int fps=Environment.GetEnvironmentVariable("CINEMA_FPS")=="60"?60:24;
            bool boarding=Environment.GetEnvironmentVariable("CINEMA_SEAT")=="1";
            if(boarding)times=new[]{53.98f,54.08f,54.21f,54.35f,54.48f,54.64f,54.76f,54.88f,54.96f,55.04f,
                55.12f,55.18f,55.23f,55.28f,55.33f,55.38f,55.43f,55.48f,55.53f,55.57f,55.6f,55.63f,55.66f,55.68f,55.71f,55.76f,55.83f,55.98f,56.2f,57.83f};
            int w=movie?1280:848,h=w*9/16;
            int frames=movie?60*fps:times.Length;
            int first=0;
            if(movie && Environment.GetEnvironmentVariable("CINEMA_YARD_ONLY")=="1")
                frames=41*fps;
            if(movie && Environment.GetEnvironmentVariable("CINEMA_BOOTH_ONLY")=="1")
            {
                first=28*fps;
                frames=41*fps;
            }
            bool dispatch=movie && Environment.GetEnvironmentVariable("CINEMA_DISPATCH")=="1";
            if(dispatch){first=0;frames=15*fps;}
            bool inspect=!movie && Environment.GetEnvironmentVariable("CINEMA_EYES")=="1";
            // Approximate both eye views including head turns. No headset or XR runtime required.
            var angles=new (float seconds,float yaw,float pitch)[]{
                (.7f,0,16),(10,0,-6),(25,0,0),(28.65f,0,0),(29.25f,0,0),
                (31,0,0),(31,-46,12),(31,46,12),(31,0,37),(33.5f,0,0),
                (38.2f,0,0),(43.7f,0,0),(47,0,-12),(52,0,0),(55.2f,0,0)};
            if(inspect && boarding)angles=times.Select(t=>(t,0f,0f)).ToArray();
            if(inspect){w=h=896;frames=angles.Length*2;}
            var target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);
            target.Create();
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);
            eye.targetTexture=target;
            eye.aspect=w/(float)h;
            bool initialiseSeat=true;
            float consoleTime=28.25f, waitingTime=0;
            for(int i=first;i<frames;i++)
            {
                float t=inspect?angles[i/2].seconds:movie?i/(float)fps:times[i];
                if(dispatch)
                {
                    // Exercise three distinct strokes and deliberately wait before pushing.
                    waitingTime=c.Dispatch.Waiting ? waitingTime+1f/fps : 0;
                    float stroke=waitingTime-.25f;
                    float x=.22f-.29f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.37f,stroke))+
                            .29f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.7f,1.35f,stroke));
                    Vector3 hand=new Vector3(x,-.18f,.36f);
                    hand=Vector3.Lerp(hand,DispatchSequence.Button+Vector3.back*.15f,
                        Mathf.SmoothStep(0,1,c.Dispatch.Page==3 ? 1 : 0));
                    hand=Vector3.Lerp(hand,DispatchSequence.Button,
                        Mathf.SmoothStep(0,1,c.Dispatch.CanLaunch ? Mathf.InverseLerp(.3f,.65f,waitingTime) : 0f));
                    bool waiting=c.Dispatch.Waiting;
                    c.Dispatch.Tick(consoleTime,1f/fps,null,hand,false,false);
                    if(waiting!=c.Dispatch.Waiting)
                        Debug.Log($"[Dispatch] frame={i} time={consoleTime:F3} page={c.Dispatch.Page} wait={c.Dispatch.Waiting} approved={c.Dispatch.Approved}");
                    if(!c.Dispatch.Waiting)consoleTime+=1f/fps;
                    t=consoleTime;
                }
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
                    bool prime=initialiseSeat;
                    state.stageTimer=t+SkirmishSettings.IntroLead;
                    state.gruntIndex=0;
                    state.gruntPosition=settings.IntroSeat+face*Vector3.forward*CinemaStage.CockpitDistance(t);
                    // The live game drives the hidden encounter all through the
                    // prologue. Prime its rig here before the first cockpit frame.
                    if(initialiseSeat)
                    {
                        state.gruntStep=GruntStep.Idle;
                        state.gruntLine=BossLine.ShieldBreak;
                        state.gruntTimer=5;
                        for(int pass=0;pass<4;pass++)view.Show(session,face*Vector3.forward,0);
                        initialiseSeat=false;
                    }
                    view.Show(session,face*Vector3.forward,0);
                    stage.seat.MechYaw=settings.mechYaw;
                    var origin=settings.IntroSeat+face*stage.eyeOffset;
                    stage.seat.PlaceCockpit(origin,true);
                    stage.arms.Apply(.02f,true);
                    origin+=face*Vector3.forward*CinemaStage.SeatTravel(t);
                    if(inspect)origin+=face*Vector3.right*((i%2==0?-.5f:.5f)*.064f);
                    eye.transform.SetPositionAndRotation(origin,inspect?face:Quaternion.LookRotation(settings.IntroDirection));
                    eye.fieldOfView=inspect?91:75.2f;
                    if(prime)
                    {
                        // Rebuild Unity's evaluated skin matrices on the first
                        // editor render after changing the active actor set.
                        eye.Render();
                        view.Show(session,face*Vector3.forward,0);
                    }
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
                c.RenderFeed();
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
