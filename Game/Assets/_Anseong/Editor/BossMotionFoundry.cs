using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Anseong.Skirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        const string FoundryData="Assets/_Anseong/Art/BossMecha/Foundry.bytes";
        const string FoundryLog="Logs/Foundry/";
        const string MethodTag="[New boss] ";

        // Build and capture in a disposable copy of the existing cockpit scene.
        static FoundryStage PrepareFoundry(bool withMap)
        {
            var scene=EditorSceneManager.OpenScene(MapBossAct1ScenePath,OpenSceneMode.Single);
            var camera=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Camera>(true)).First(x=>x.name=="Main Camera");
            var view=Object.FindAnyObjectByType<SkirmishView>(FindObjectsInactive.Include);
            var input=Object.FindAnyObjectByType<SkirmishLocalInput>(FindObjectsInactive.Include);
            var arms=Object.FindAnyObjectByType<SkirmishMechArms>(FindObjectsInactive.Include);
            var motion=Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
            var loader=Object.FindAnyObjectByType<SkirmishMapLoader>(FindObjectsInactive.Include);
            var settings=SkirmishSettings.BossAct1OnMap();
            var facing=Quaternion.Euler(0,settings.mechYaw,0);
            var session=new SkirmishSession(settings);
            session.SetReady(true,true);
            for(int i=0;i<300;i++)
            {
                session.SetMech(SkirmishBots.Mech(session.State,settings));
                session.Tick(.02f);
                view.Show(session,facing*Vector3.forward,0);
                if(session.State.gruntIndex>=0&&session.State.gruntStep==GruntStep.Idle)break;
            }
            foreach(var hud in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                hud.enabled=false;
            foreach(var behaviour in scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<MonoBehaviour>(true)).ToArray())
            {
                if(!behaviour || behaviour==loader)continue;
                string type=behaviour.GetType().Name;
                if(type=="ShieldController"||type=="PostProcessLayer")continue;
                if(behaviour is SkirmishServer)Object.DestroyImmediate(behaviour);
                else behaviour.enabled=false;
            }
            // As in VR, BossMotion must sample a fresh pose on each intro tick.
            // FoundryRig disables this animator when it takes over at combat start.
            var openingRig=motion.GetComponentInChildren<Animator>(true);
            foreach(var anim in scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Animator>(true)))
                if(anim!=openingRig)anim.enabled=false;
            camera.enabled=true;
            motion.gameObject.SetActive(true);
            if(!loader)
            {
                loader=new GameObject("Foundry map").AddComponent<SkirmishMapLoader>();
                loader.Bind(MapScenePath,MapReviewRoots);
            }
            loader.gameObject.SetActive(true);
            loader.enabled=true;
            var stage=ConfigureFoundry(camera,view,input,arms,motion,loader);
            stage.transform.SetPositionAndRotation(session.State.mech,facing);
            if(withMap)OpenMapForCapture(camera);
            return stage;
        }

        static FoundryStage ConfigureFoundry(Camera camera, SkirmishView view, SkirmishLocalInput input,
            SkirmishMechArms arms, BossMotion motion, SkirmishMapLoader loader)
        {
            var stage=new GameObject("Foundry stage").AddComponent<FoundryStage>();
            stage.eye=camera;stage.robot=view.Mech;stage.boss=motion.transform;
            var openingRig=stage.boss.GetComponentInChildren<Animator>(true);
            if(!openingRig || !openingRig.enabled || !openingRig.isHuman)
                throw new InvalidDataException("The cockpit opening needs the boss animator to reset arm rotations each frame.");
            stage.reference=AssetDatabase.LoadAssetAtPath<GameObject>(BossModel).transform;
            stage.seat=input;stage.arms=arms;stage.loader=loader;
            stage.eyeOffset=new SerializedObject(input).FindProperty("mechEye").vector3Value;
            var controls=new SerializedObject(arms);
            stage.shoulder=controls.FindProperty("eyeToShoulder").vector3Value;
            stage.reach=controls.FindProperty("humanReach").floatValue;
            stage.library=AssetDatabase.LoadAssetAtPath<TextAsset>(FoundryData);
            stage.unlit=Shader.Find("Unlit/Color");
            stage.exhaust=AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Anseong/Art/Shaders/FoundryExhaust.shader");
            stage.fracture=AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Anseong/Art/Shaders/FoundryFracture.shader");
            if(!stage.library||!stage.unlit||!stage.exhaust||!stage.fracture)throw new InvalidDataException("Missing foundry asset");
            return stage;
        }

        public static void FoundryVR()
        {
            string copy=null;
            try
            {
                // Retain the whole exhibition scene, including the opening players,
                // calibration and original film-to-cockpit transition. Only add the fight.
                var scene=EditorSceneManager.OpenScene(MapBossAct1ScenePath,OpenSceneMode.Single);
                T Find<T>() where T:Component => scene.GetRootGameObjects()
                    .SelectMany(x=>x.GetComponentsInChildren<T>(true)).Single();
                var stage=ConfigureFoundry(Camera.main, Find<SkirmishView>(), Find<SkirmishLocalInput>(),
                    Find<SkirmishMechArms>(), Find<BossMotion>(), Find<SkirmishMapLoader>());
                stage.opening=Find<SkirmishServer>();
                if(!stage.opening.isActiveAndEnabled || !stage.seat.isActiveAndEnabled)
                    throw new InvalidDataException("Opening server or seat disabled");
                foreach(var name in new[]{"title.mp4","intro.mp4","intro.58.png"})
                    if(!File.Exists(Path.Combine(Application.streamingAssetsPath,name)))
                        throw new FileNotFoundException(name);
                // Keep the original tracked camera and its two eye targets in the disposable scene.
                var origin=stage.eye.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>(true);
                var driver=stage.eye.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                if(!origin || origin.Camera!=stage.eye || !driver || !stage.seat.gameObject.activeInHierarchy)
                    throw new InvalidDataException("Foundry VR requires the original tracked cockpit");
                if(!origin.enabled || !driver.enabled || stage.eye.stereoTargetEye!=StereoTargetEyeMask.Both)
                    throw new InvalidDataException("Tracked stereo rig required");
                stage.extended=true;
                if(Environment.GetEnvironmentVariable("ANSEONG_CINEMA")=="1")AttachCinema(stage);
                Debug.Log("[Foundry VR] Original title + dock + intro + tracked cockpit + Foundry, stereo="+stage.eye.stereoTargetEye);
                copy=AssetDatabase.GenerateUniqueAssetPath("Assets/FoundryRehearsal.unity");
                if(!EditorSceneManager.SaveScene(stage.gameObject.scene,copy,true))throw new IOException(copy);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                string folder=Environment.GetEnvironmentVariable("ANSEONG_FOUNDRY_OUT");
                if(string.IsNullOrWhiteSpace(folder))folder="D:/AnseongBuilds/VR-Foundry";
                if(!Path.IsPathRooted(folder))throw new ArgumentException("ANSEONG_FOUNDRY_OUT must be an absolute path");
                string path=Path.Combine(folder,"Anseong.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes=new[]{copy,MapScenePath},locationPathName=path,target=BuildTarget.StandaloneWindows64,
                    options=BuildOptions.CompressWithLz4,
                    extraScriptingDefines=new[]{"USE_STICK_CONTROL_THUMBSTICKS"}
                });
                if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Foundry build "+report.summary.result);
                Debug.Log(MethodTag+"Built "+report.summary.totalSize+" bytes "+path);
            }
            finally
            {
                if(!string.IsNullOrEmpty(copy)&&File.Exists(copy))AssetDatabase.DeleteAsset(copy);
            }
        }

        // In play mode the map's existing destruction system boots on sceneLoaded.
        // In Edit Mode mirror WreckageCheck without referencing Assembly-CSharp from the asmdef.
        static Action<float> CaptureFoundryMap()
        {
            var type=Type.GetType("Anseong.Skirmish.ArenaWreckage, Assembly-CSharp");
            var map=SceneManager.GetSceneByPath(MapScenePath);
            var kit=type?.GetMethod("Build")?.Invoke(null,new object[]{map}) as Component;
            if(!kit)return null;
            const System.Reflection.BindingFlags local=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var bodies=kit.GetComponentsInChildren<MonoBehaviour>(true).Where(b=>b && b.GetType().Name=="IndustrialDestruction").ToArray();
            foreach(var b in bodies)b.GetType().GetMethod("Awake",local).Invoke(b,null);
            type.GetMethod("OnEnable",local).Invoke(kit,null);
            var systems=kit.GetComponentsInChildren<ParticleSystem>(true);
            var updates=bodies.Select(b=>(Action)Delegate.CreateDelegate(typeof(Action),b,b.GetType().GetMethod("FixedUpdate",local))).ToArray();
            Physics.SyncTransforms();
            return dt=>{
                foreach(var tick in updates)tick();
                Physics.Simulate(dt);
                foreach(var ps in systems)if(ps && (ps.particleCount>0||ps.isPlaying))ps.Simulate(dt,false,false,false);
            };
        }

        public static void FoundryReview()
        {
            var mode=Physics.simulationMode;
            try
            {
                Physics.simulationMode=SimulationMode.Script;
                RecordFoundry();
            }
            finally
            {
                Physics.simulationMode=mode;
            }
        }

        static void RecordFoundry()
        {
            bool film=Environment.GetEnvironmentVariable("FOUNDRY_FILM")=="yes";
            bool wide=Environment.GetEnvironmentVariable("FOUNDRY_WIDE")=="yes";
            bool extended=Environment.GetEnvironmentVariable("FOUNDRY_QUICK")!="yes";
            bool stride=film && extended && Environment.GetEnvironmentVariable("FOUNDRY_STRIDE")=="yes";
            bool finish=film && Environment.GetEnvironmentVariable("FOUNDRY_FINISH")=="yes";
            string dir=FoundryLog+(extended?"long/":"")+(finish?"finish":stride?"stride":film?wide?"body":"eye":"probe");
            Directory.CreateDirectory(dir);
            // Re-simulate every tick, including the prefix of an interrupted recording.
            int start=0;
            if(film && int.TryParse(Environment.GetEnvironmentVariable("FOUNDRY_FROM"),out int resume))
            {
                for(;start<resume;start++)
                    if(!File.Exists(Path.Combine(dir,$"f{start:D4}.jpg")))break;
            }
            var stage=PrepareFoundry(true);
            var simulate=CaptureFoundryMap();
            stage.extended=extended;
            stage.Begin();
            stage.Automatic=true;
            int w=film?1440:928,h=w*5/8;
            var rt=new RenderTexture(w,h,24){antiAliasing=2};
            var image=new Texture2D(w,h,TextureFormat.RGB24,false);
            Camera camera=stage.eye;
            camera.targetTexture=rt;
            camera.aspect=(float)w/h;
            // The editor does not update the live skin buffers in a batch tick. Bake into pooled meshes.
            var frozen=new List<(SkinnedMeshRenderer original, MeshRenderer copy, Mesh mesh)>();
            foreach(var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(!skin.sharedMesh)continue;
                var copy=new GameObject("Pose");
                copy.transform.SetParent(skin.transform,false);
                var mesh=new Mesh();
                mesh.MarkDynamic();
                copy.AddComponent<MeshFilter>().sharedMesh=mesh;
                var rdr=copy.AddComponent<MeshRenderer>();
                rdr.enabled=false;
                frozen.Add((skin,rdr,mesh));
            }
            void Render(int frame)
            {
                if(stride)
                {
                    // Pan from the open yard so the landing and departure stay in view.
                    foreach(var part in stage.robot.GetComponentsInChildren<Renderer>(true))part.enabled=false;
                    var target=stage.boss.position;
                    target.y=stage.transform.position.y+24.5f;
                    var from=stage.transform.TransformPoint(-35,19,-15);
                    camera.fieldOfView=67;
                    camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
                }
                foreach(var (original,copy,mesh) in frozen)
                {
                    if(!original.enabled||!original.gameObject.activeInHierarchy) continue;
                    original.BakeMesh(mesh,true);
                    copy.sharedMaterials=original.sharedMaterials;
                    copy.shadowCastingMode=original.shadowCastingMode;
                    copy.enabled=true;
                    original.enabled=false;
                }
                if(frame==start)for(int i=0;i<5;i++)camera.Render();
                camera.Render();
                RenderTexture.active=rt;
                // JPEG compression reads CPU pixels. Avoid uploading a new texture per frame.
                image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                File.WriteAllBytes(Path.Combine(dir,$"f{frame:D4}.jpg"),image.EncodeToJPG(95));
                RenderTexture.active=null;
                foreach(var (original,copy,mesh) in frozen)
                    if(copy.enabled){original.enabled=true;copy.enabled=false;}
            }
            var shield=new SerializedObject(stage.arms).FindProperty("shield").objectReferenceValue;
            var advance=shield?shield.GetType().GetMethod("Advance"):null;
            using var timings=new StreamWriter(dir+".tsv");
            int last=-1,frames=0,ending=0;
            int frameLimit=stride?636:extended?30*260:2450;
            for(int f=0;f<frameLimit;f++)
            {
                bool third=wide||(!extended&&!film&&f%24==0);
                for(int sub=0;sub<2;sub++)
                {
                    stage.Step(1f/60,Vector2.zero,false,false,third);
                    if(stage.Duel.Health<=40f)simulate?.Invoke(1f/60f);
                    advance?.Invoke(shield,new object[]{.13f});
                }
                var d=stage.Duel;
                if(last!=d.Serial){Debug.Log(MethodTag+f+" "+d.Clip+" "+d.Boss+" hp "+d.Health);last=d.Serial;}
                timings.WriteLine(FormattableString.Invariant($"{f}\t{d.Clip}\t{d.Time:F4}\t{d.Act}\t{d.Health}\t{d.Boss.x:F3}\t{d.Boss.y:F3}\t{stage.Pilot.x:F3}\t{stage.Pilot.y:F3}\t{stage.Cue}\t{d.HitIndex}\t{d.GuardFailed}\t{d.Intro}\t{d.Round}\t{d.Take}"));
                if(f>=start && (!finish || d.FinishTime>=0 || (d.Clip=="jump" && d.Round==(extended?4:2))) &&
                    (film || f%(extended&&!d.Forced?45:12)==0 || d.Blocked || d.Countered)) Render(f);
                frames=f+1;
                if(d.Finished && ++ending>=28)break;
            }
            camera.targetTexture=null;rt.Release();
            if(!stride&&!stage.Duel.Finished)throw new Exception("Showcase did not finish");
            Debug.Log(MethodTag+"complete "+frames);
        }
    }
}
