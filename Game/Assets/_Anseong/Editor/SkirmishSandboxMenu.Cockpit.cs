using System.Collections.Generic;
using System.IO;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        /// <summary>
        /// 조종석 확인용 사진: 보스전 1막을 만들어(장면 파일은 저장하지 않는다) 보스가 처음 설 때 P1 눈에서 일곱(앞, 왼쪽, 오른쪽, 아래, 뒤, 위, 왼쪽 아래)을 찍어
        /// Logs/CockpitCapture에 둔다. 앞은 보스전 사진 메뉴의 "1-stance-p1"과 같은 방향이다. 환경 변수 COCKPIT_MAP=0이면 맵 없이 찍는다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureCockpit
        /// </summary>
        public static void CaptureCockpit()
        {
            try
            {
                bool onMap = System.Environment.GetEnvironmentVariable("COCKPIT_MAP") != "0";
                bool hudVr = System.Environment.GetEnvironmentVariable("COCKPIT_HUD_VR") == "1";
                var settings = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
                Build(settings, onMap, out var view, out var camera);
                if (onMap) OpenMapForCapture(camera);
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                var facing = Quaternion.Euler(0f, settings.mechYaw, 0f);
                const string folder = "Logs/CockpitCapture";
                Directory.CreateDirectory(folder);
                const int W = 1600, H = 1000;
                var target = new RenderTexture(W, H, 24) { antiAliasing = 4 };
                var image = new Texture2D(W, H, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                var localInput = Object.FindAnyObjectByType<SkirmishLocalInput>();
                var bossHud = Object.FindAnyObjectByType<BossFightHud>();
                var mechArms = Object.FindAnyObjectByType<SkirmishMechArms>();
                var skins = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

                // 보스가 처음 설 때까지 자동 조작으로 막기만 하며 돌린다.
                var aim = Vector3.forward;
                void Tick()
                {
                    var mech = SkirmishBots.Mech(session.State, settings);
                    mech.punchDamage = 0f;
                    if (SkirmishMath.Direction(ref mech.aim)) aim = mech.aim;
                    session.SetMech(mech);
                    session.SetGunner(default);
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                }
                for (int i = 0; i < 6000 && session.State.gruntStep != GruntStep.Idle; i++) Tick();

                var eye = session.State.mech + facing * LastMechEye;
                localInput.PlaceCockpit(eye, true);
                // 조종사 자신의 화면처럼 찍는다(든 방패가 비친다).
                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                var center = SkirmishSession.GruntCenter(session.State, settings);
                // 조종석 안으로 들어온 자기 로봇 부품을 적는다(조종사 화면에 그려지는 것만). 조종석 상자(뒷벽 앞, 앞 유리 뒤) 안에 든 꼭짓점 수.
                var cockpitRoot = LastCockpit;
                if (cockpitRoot != null)
                    foreach (var skin in skins)
                    {
                        if (skin == null || !skin.enabled || skin.sharedMesh == null || skin.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                        var baked = new Mesh();
                        skin.BakeMesh(baked, true);
                        int inside = 0;
                        Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
                        foreach (var v in baked.vertices)
                        {
                            var p = cockpitRoot.InverseTransformPoint(skin.transform.TransformPoint(v));
                            if (Mathf.Abs(p.x) < 1.0f && p.y > 0.05f && p.y < 2.35f && p.z > -0.48f && p.z < 1.1f)
                            {
                                inside++;
                                low = Vector3.Min(low, p); high = Vector3.Max(high, p);
                            }
                        }
                        Object.DestroyImmediate(baked);
                        if (inside > 0) Debug.Log($"{LogPrefix} COCKPIT_INTRUDE {skin.name}: {inside}, 조종석 기준 {low} ~ {high}");
                    }
                void Shot(string name, Vector3 lookAt)
                {
                    camera.fieldOfView = 90f;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    // 보스전 화면 표시는 카메라가 보는 쪽을 기준으로 놓이므로 돌린 뒤에 부른다.
                    // 환경 변수 COCKPIT_HUD_VR=1: 화면 표시를 헤드셋처럼 놓는다(조종석에 붙은 판, 눈앞 2.5m). 아니면 모니터처럼 머리 앞 1m.
                    if (bossHud != null) { bossHud.Aim = center - settings.gunnerPost; bossHud.Show(session.State, settings, SkirmishSeat.Mech, hudVr, false, "", 0.02f); }
                    // 창 없는 Unity에서는 스킨이 다시 계산되지 않는다. 찍는 동안만 지금 자세를 굳은 메시로 바꿔 그린다.
                    var frozen = new List<GameObject>();
                    foreach (var skin in skins)
                    {
                        if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
                        var mesh = new Mesh();
                        skin.BakeMesh(mesh, true);
                        var copy = new GameObject("Frozen");
                        copy.transform.SetParent(skin.transform, false);
                        copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var copyRenderer = copy.AddComponent<MeshRenderer>();
                        copyRenderer.sharedMaterials = skin.sharedMaterials;
                        // 조종사 화면에서 그림자만 남긴 자기 로봇 머리를 그대로 안 그리게 한다(게임과 같게).
                        copyRenderer.shadowCastingMode = skin.shadowCastingMode;
                        skin.enabled = false;
                        frozen.Add(copy);
                    }
                    camera.Render();
                    foreach (var copy in frozen)
                    {
                        copy.transform.parent.GetComponent<SkinnedMeshRenderer>().enabled = true;
                        Object.DestroyImmediate(copy.GetComponent<MeshFilter>().sharedMesh);
                        Object.DestroyImmediate(copy);
                    }
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                    image.Apply();
                    File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                }
                Shot("1-front", center + Vector3.up * 6f);
                Shot("2-left", eye + facing * new Vector3(-1f, -0.1f, 0.6f));
                Shot("3-right", eye + facing * new Vector3(1f, -0.1f, 0.6f));
                Shot("4-down", eye + facing * new Vector3(0f, -1f, 0.8f));
                Shot("5-back", eye + facing * new Vector3(0.15f, -0.25f, -1f));
                Shot("6-up", eye + facing * new Vector3(0f, 1f, 0.35f));
                Shot("7-down-side", eye + facing * new Vector3(-0.8f, -1f, -0.2f));

                // 예고 순간: 1막의 좌우 베기에서 보스가 칼을 들고 멈춘 때. 막을 쪽 기둥이 붉게 빛나는지 본다.
                // 뒤로 빠지기 준비등은 다시 차는 중(반)으로 놓고 찍는다.
                bool Winding(SkirmishState now) => now.act == 0 && now.gruntStep == GruntStep.Hold && (now.gruntAttack == GruntAttack.Slam || now.gruntAttack == GruntAttack.Swing);
                for (int i = 0; i < 6000 && !Winding(session.State); i++) Tick();
                if (Winding(session.State))
                {
                    eye = session.State.mech + facing * LastMechEye;
                    localInput.PlaceCockpit(eye, true);
                    if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                    center = SkirmishSession.GruntCenter(session.State, settings);
                    session.State.dashCool = settings.dashCooldown * 0.5f;
                    // 자막 자리도 보려고 이 공격에 붙은 기존 대사(BossFightHud.Lines의 첫 막기 대사)를 띄운다.
                    if (bossHud != null) bossHud.Say("기체, 막아라. 칼이 올라가는 쪽이다. 왼쪽, 오른쪽.");
                    Shot("8-telegraph", center + Vector3.up * 6f);
                    Shot("9-telegraph-down", eye + facing * new Vector3(0f, -1f, 0.8f));
                    Debug.Log($"{LogPrefix} COCKPIT_TELEGRAPH {session.State.gruntAttack} 쪽 {GruntDuel.IncomingSide(session.State.gruntAttack)}");
                }
                else Debug.LogWarning($"{LogPrefix} COCKPIT_TELEGRAPH 좌우 베기 예고에 닿지 못함");

                RenderTexture.active = null;
                camera.targetTexture = null;
                Debug.Log($"{LogPrefix} COCKPIT_CAPTURE_OK {folder} (맵 {onMap})");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
