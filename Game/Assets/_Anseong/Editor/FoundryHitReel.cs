using System;
using System.IO;
using System.Collections.Generic;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        // 2026-12-17 선우: 검이나 주먹이 맞는 순간만 영상으로.
        // 조종석 시야에서 헤드셋 규칙(맞는 순간의 멈춤과 느림, 주먹 연타)으로 돌리고,
        // 반격 틈이 열린 때부터 맞고 난 뒤까지만 1초에 60장으로 찍는다. 팔은 헤드셋이 없어 자동 자세다.
        // 찍는 것: 1막 검 일격 두 번, 2막 주먹 연타 한 번. 결과는 Logs/Foundry/hits.
        public static void FoundryHitReel()
        {
            var mode=Physics.simulationMode;
            try
            {
                Physics.simulationMode=SimulationMode.Script;
                string dir=FoundryLog+"hits";
                if(Directory.Exists(dir))Directory.Delete(dir,true);
                Directory.CreateDirectory(dir);
                var stage=PrepareFoundry(true);
                var simulate=CaptureFoundryMap();
                stage.extended=true;
                stage.Begin();
                stage.Automatic=false;
                const int w=1440,h=900;
                var rt=new RenderTexture(w,h,24){antiAliasing=2};
                var image=new Texture2D(w,h,TextureFormat.RGB24,false);
                Camera camera=stage.eye;
                camera.targetTexture=rt;
                camera.aspect=(float)w/h;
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
                // FOUNDRY_WIDE=1: 구경하는 PC 창에 올리는 넓은 화면(FoundryMonitor)도 20장에 한 장씩 같이 찍는다.
                var monitor=Environment.GetEnvironmentVariable("FOUNDRY_WIDE")=="1" ? FoundryMonitor.Open(camera,true) : null;
                int wideAt=0;
                bool warm=false;
                void Render(string name)
                {
                    foreach(var (original,copy,mesh) in frozen)
                    {
                        if(!original.enabled||!original.gameObject.activeInHierarchy) continue;
                        original.BakeMesh(mesh,true);
                        copy.sharedMaterials=original.sharedMaterials;
                        copy.shadowCastingMode=original.shadowCastingMode;
                        copy.enabled=true;
                        original.enabled=false;
                    }
                    if(!warm){for(int i=0;i<5;i++)camera.Render();warm=true;}
                    camera.Render();
                    RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                    File.WriteAllBytes(Path.Combine(dir,name),image.EncodeToJPG(93));
                    RenderTexture.active=null;
                    if(monitor && wideAt++%20==0)
                    {
                        camera.targetTexture=null;
                        if(monitor.Render() && monitor.Picture is RenderTexture wide)
                        {
                            RenderTexture.active=wide;
                            image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                            File.WriteAllBytes(Path.Combine(dir,"wide_"+name),image.EncodeToJPG(93));
                            RenderTexture.active=null;
                        }
                        camera.targetTexture=rt;
                    }
                    foreach(var (original,copy,mesh) in frozen)
                        if(copy.enabled){original.enabled=true;copy.enabled=false;}
                }
                var shield=new SerializedObject(stage.arms).FindProperty("shield").objectReferenceValue;
                var advance=shield?shield.GetType().GetMethod("Advance"):null;
                using var log=new StreamWriter(dir+".tsv");
                log.WriteLine("part\tframe\tclock\tclip\ttime\tact\thealth\tcountered\tpunches");
                const float dt=1f/60f, tail=1.9f;
                float clock=0, opened=0, lastHit=-100, began=0;
                int swords=0, chains=0, part=0, shot=0, total=0;
                bool filming=false, hitInPart=false;
                string label="";
                for(int step=0;step<60*240 && total<760;step++)
                {
                    var d=stage.Duel;
                    if(d.Finished || d.Finishing)break;
                    d.SetVRPose(FinishPose.Tracking);
                    if(d.CounterWindow)opened+=dt; else opened=0;
                    Vector2 steer=Vector2.zero;
                    bool evade=d.Clip=="ranged" && d.Act==1;
                    if(evade && d.Time>FoundryDuel.AimLock && d.Time<2.43f)steer=Vector2.left;
                    if(d.ApproachNeeded)steer=Vector2.up;
                    bool guard=!evade && d.NextHit<.46f;
                    bool counter=d.CounterOpen && opened>.64f;
                    // 연타: 틈이 열려 있는 동안 0.44초마다 주먹을 한 번 더 뻗는다.
                    if(d.ComboOpen)counter=Mathf.Repeat(clock,.44f)<.22f;
                    bool wanted=d.Act==1 ? swords<2 : chains<1;
                    if(!filming && wanted && d.CounterWindow && d.Health>(d.Act==1?55f:0f))
                    {
                        filming=true;hitInPart=false;began=clock;shot=0;part++;
                        label=d.Act==1?"sword"+(swords+1):"punch"+(chains+1);
                        Debug.Log(MethodTag+"hit reel "+label+" starts at "+clock.ToString("F2")+" hp "+d.Health);
                    }
                    stage.Step(dt,steer,guard,counter,false);
                    if(stage.Duel.Health<=40f)simulate?.Invoke(dt);
                    advance?.Invoke(shield,new object[]{.13f});
                    clock+=dt;
                    d=stage.Duel;
                    if(d.Countered)
                    {
                        lastHit=clock;
                        if(filming)hitInPart=true;
                        Debug.Log(MethodTag+"hit at "+clock.ToString("F2")+" act "+d.Act+" punches "+d.PunchCount+" hp "+d.Health+" clip "+d.Clip);
                    }
                    if(!filming)continue;
                    Render($"{label}_{shot:D4}.jpg");
                    log.WriteLine(FormattableString.Invariant(
                        $"{label}\t{shot}\t{clock:F3}\t{d.Clip}\t{d.Time:F4}\t{d.Act}\t{d.Health}\t{(d.Countered?1:0)}\t{d.PunchCount}"));
                    shot++;total++;
                    bool done=hitInPart ? clock-lastHit>tail && !d.ComboOpen : clock-began>4f;
                    if(!done)continue;
                    filming=false;
                    if(hitInPart){ if(label.StartsWith("sword"))swords++; else chains++; }
                    Debug.Log(MethodTag+"hit reel "+label+" ends, frames "+shot+(hitInPart?"":" (no hit)"));
                    if(chains>=1)break;
                }
                if(monitor)monitor.Close();
                camera.targetTexture=null;rt.Release();
                Debug.Log(MethodTag+"hit reel complete, parts "+part+" frames "+total+" swords "+swords+" chains "+chains);
            }
            finally
            {
                Physics.simulationMode=mode;
            }
        }
    }
}
