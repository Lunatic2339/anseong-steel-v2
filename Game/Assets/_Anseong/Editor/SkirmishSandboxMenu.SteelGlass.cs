using System.Collections.Generic;
using System.IO;
using Anseong.Skirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        // 기존 4K 빌드와 팀원의 씬을 덮어쓰지 않고 저장된 씬으로 별도 실행본을 만든다.
        public static void BuildSteelGlass()
        {
            const string dir = "Builds/SteelGlass";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MapBossAct1ScenePath, MapScenePath },
                locationPathName = dir + "/Anseong.exe",
                target = BuildTarget.StandaloneWindows64,
                // HangarPlayCheck.BuildSaved와 같은 전시판 설정. MatchFlow가 개발용 CsvLog를 사용한다.
                options = BuildOptions.Development
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.Exception("SteelGlass build failed: " + report.summary.result);
            File.WriteAllText(dir + "/solo.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo\r\n");
            Debug.Log("STEEL_GLASS_BUILD_OK " + report.summary.totalSize);
        }

        // 저장된 보스전과 맵을 열어 전투 HUD를 실제 렌더링한다. 장면은 저장하지 않는다.
        public static void CaptureSteelGlass()
        {
            EditorSceneManager.OpenScene(MapBossAct1ScenePath);
            var local = Object.FindAnyObjectByType<SkirmishLocalInput>();
            var view = Object.FindAnyObjectByType<SkirmishView>();
            var hud = Object.FindAnyObjectByType<BossFightHud>();
            var camera = Camera.main;
            var arms = Object.FindAnyObjectByType<SkirmishMechArms>();
            var settings = (SkirmishSettings)new SerializedObject(Object.FindAnyObjectByType<SkirmishServer>()).FindProperty("settings").boxedValue;
            OpenMapForCapture(camera);
            var session = new SkirmishSession(settings);
            session.SetReady(true, true);
            session.Tick(.02f);
            var st = session.State;
            const string surfaceName = "Steel glass | instruments";
            hud.Show(st, settings, SkirmishSeat.Mech, true, false, "", .02f);
            if (local.CockpitRoot.Find(surfaceName)) throw new System.Exception("HUD leaked into setup");
            for (int n = 0; n < 4 && st.stage != SceneStage.Fight; n++) session.SkipStage();
            var facing = Quaternion.Euler(0, settings.mechYaw, 0);
            var aim = facing * Vector3.forward;
            void Tick()
            {
                var mech = SkirmishBots.Mech(st, settings);
                mech.punchDamage = 0;
                session.SetMech(mech);
                session.Tick(.02f);
                view.Show(session, aim, st.elapsed);
                if (arms) { arms.SetPilotView(true); arms.Apply(.02f, true); }
                local.PlaceCockpit(st.mech + local.MechEyeWorld, true);
            }
            for (int i = 0; i < 2000; i++)
            {
                Tick();
                if (st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle) break;
            }
            if (st.gruntIndex < 0) throw new System.Exception("보스가 나타나지 않음");
            const int W = 1600, H = 1000;
            const string output = "Logs/SteelGlass";
            Directory.CreateDirectory(output);
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            var image = new Texture2D(W, H, TextureFormat.RGB24, false);
            camera.targetTexture = rt;
            var skins = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None);
            var frozen = new List<(SkinnedMeshRenderer skin, Mesh mesh, GameObject copy)>();
            foreach (var skin in skins)
            {
                if (!skin.enabled || !skin.sharedMesh) continue;
                var copy = new GameObject("Steel glass capture skin");
                copy.transform.SetParent(skin.transform, false);
                var baked = new Mesh();
                copy.AddComponent<MeshFilter>().sharedMesh = baked;
                var render = copy.AddComponent<MeshRenderer>();
                render.sharedMaterials = skin.sharedMaterials;
                render.shadowCastingMode = skin.shadowCastingMode;
                skin.enabled = false;
                frozen.Add((skin, baked, copy));
            }
            void Shot(string name, float pitch, float yaw, bool vr, float dt, bool video = false)
            {
                camera.transform.SetPositionAndRotation(st.mech + local.MechEyeWorld, facing * Quaternion.Euler(pitch, yaw, 0));
                if (vr) camera.fieldOfView = 90;
                hud.Show(st, settings, SkirmishSeat.Mech, vr, false, "", dt);
                var display = local.CockpitRoot.Find(surfaceName);
                if (!display || !display.gameObject.activeInHierarchy)
                    throw new System.Exception("HUD missing " + st.stage + " " + st.phase);
                foreach (var f in frozen)
                {
                    f.skin.BakeMesh(f.mesh, true);
                    f.copy.GetComponent<Renderer>().sharedMaterials = f.skin.sharedMaterials;
                }
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                File.WriteAllBytes(output + "/" + name + (video ? ".jpg" : ".png"),
                    video ? image.EncodeToJPG(97) : image.EncodeToPNG());
                RenderTexture.active = null;
            }
            Shot("warmup", 0, 0, true, .02f);
            Shot("front", 0, 0, true, .02f);
            var surface = local.CockpitRoot.Find(surfaceName);
            var mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            var still = mesh.vertices;
            hud.Show(st, settings, SkirmishSeat.Mech, true, false, "", 0);
            if (!System.Linq.Enumerable.SequenceEqual(still, mesh.vertices))
                throw new System.Exception("HUD advanced while paused");
            Shot("left", 0, -42, true, .65f);
            if (System.Linq.Enumerable.SequenceEqual(still, mesh.vertices) || surface.parent != local.CockpitRoot)
                throw new System.Exception("HUD idle or cockpit attachment failed");
            Shot("roof", -32, 0, true, .4f);
            bool movie = System.Environment.GetEnvironmentVariable("STEEL_MOVIE") == "1";
            if (movie)
            {
                // 같은 자세를 유지한 상태에서도 움직이는 표시를 확인한다.
                for (int i = 0; i < 150; i++)
                    Shot($"idle-{i:000}", 0, 0, true, 1f / 30f, true);
            }
            camera.fieldOfView = 70;
            local.SetSeat(SkirmishSeat.Mech);
            Shot("desktop", local.MonitorPitch, 0, false, .2f);
            if (Mathf.Abs(local.MonitorPitch) > .01f || Mathf.Abs(camera.fieldOfView - 90) > .01f)
                throw new System.Exception("Desktop glass framing changed");
            hud.Show(st, settings, SkirmishSeat.Mech, false, true, "", 0);
            if (surface.gameObject.activeSelf || Mathf.Abs(camera.fieldOfView - 70) > .01f)
                throw new System.Exception("HUD or FOV leaked into menu");
            hud.Show(st, settings, SkirmishSeat.Gunner, false, false, "", 0);
            if (surface.gameObject.activeSelf) throw new System.Exception("HUD leaked into gunner seat");
            camera.fieldOfView = 90;
            bool guard = false, open = false;
            for (int i = 0; i < 1600 && (!(guard && open) || (movie && i < 250)); i++)
            {
                Tick();
                hud.Show(st, settings, SkirmishSeat.Mech, true, false, "", .02f);
                if (movie && i < 250 && i % 2 == 0) Shot($"fight-{i/2:000}", 0, 0, true, 0, true);
                if (!guard && st.gruntStep == GruntStep.Hold && GruntDuel.DirectionalCut(st.gruntAttack))
                {
                    Shot("guard", -9, 0, true, 0);
                    guard = true;
                }
                if (!open && st.gruntStep == GruntStep.Stagger && st.gruntTimer > 0f)
                {
                    Shot("opening", 0, 0, true, 0);
                    open = true;
                }
            }
            camera.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(rt);
            foreach (var f in frozen)
            {
                f.skin.enabled = true;
                Object.DestroyImmediate(f.copy);
                Object.DestroyImmediate(f.mesh);
            }
            Debug.Log($"STEEL_GLASS_OK guard={guard} opening={open}");
        }
    }
}
