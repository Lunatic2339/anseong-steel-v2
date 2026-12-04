using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Anseong.Skirmish;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 등장 영상의 장면별 기준 사진을 맵 위에서 찍는다(팀원의 스토리보드 구도대로, 보스와 로봇이 자세를 잡은 채로).
    /// 무엇을 어디서 찍을지는 글 파일 한 줄에 하나씩 적는다. 코드를 다시 컴파일하지 않고 구도와 자세를 고칠 수 있다.
    ///   boss X Z 방향 동작이름 지점(0~1) [띄울 높이]   보스를 세우고 동작의 한 순간을 입힌다.  boss off 는 숨김
    ///   robot X Z 방향                               우리 로봇을 세운다.                      robot off 는 숨김
    ///   cockpit on|off                               조종석 틀과 계기를 로봇 눈 자리에 놓는다(조종석 안에서 찍을 때)
    ///   shutter 0~1                                  격납고 셔터(0 닫힘, 1 다 열림)
    ///   shothead 이름 dX dY dZ 화각                    보스 머리를 보고 한 장. 눈 자리는 머리에서 잰 거리
    ///   shot 이름 눈X 눈Y 눈Z 볼곳X 볼곳Y 볼곳Z 화각     지금 상태로 한 장(가로 1920×1080)
    /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureStoryboard -shots 글파일 -out 저장폴더
    /// 맵은 저장하지 않는다. 성능 때문에 꺼 둔 물건과 가벼운 모델로 바꾼 건물은 사진을 찍는 동안만 원래대로 돌린다.
    /// </summary>
    public static partial class SkirmishSandboxMenu
    {
        static string StoryArg(string key, string fallback)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == key) return a[i + 1];
            return fallback;
        }

        /// <summary>앞마당에서 안 보인다고 꺼 둔 것과 멀다고 가벼운 모델로 바꾼 건물을, 사진을 찍는 동안만 되돌린다.</summary>
        static void RestoreMapForFilm()
        {
            const string list = "Assets/MapShowcase/Lighting/SC_CulledRenderers.txt";
            int on = 0, full = 0;
            if (File.Exists(list))
            {
                var lines = File.ReadAllLines(list).Where(l => l.Length > 0).ToArray();
                var ids = new GlobalObjectId[lines.Length];
                for (int i = 0; i < lines.Length; i++) GlobalObjectId.TryParse(lines[i], out ids[i]);
                var found = new Object[lines.Length];
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
                foreach (var o in found) if (o is Renderer r && !r.enabled) { r.enabled = true; on++; }
            }
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !(mesh.name.EndsWith("_Far") || mesh.name.EndsWith("_Mid"))) continue;
                var top = filter.transform.root;
                if (!top.name.StartsWith("B0")) continue;
                string baseName = mesh.name.Substring(0, mesh.name.Length - 4);
                string meshPath, materialPath;
                if (baseName == "B03_Meshy_Mesh0")
                {
                    meshPath = "Assets/Map35/ExternalReferenceCandidate/Meshy/Generated/Meshes/part_000.asset";
                    materialPath = "Assets/Map35/ExternalReferenceCandidate/Meshy/Generated/Materials/Meshy_0.mat";
                }
                else
                {
                    meshPath = "Assets/MapShowcase/Meshes/" + (baseName == "B01_Hangar_Mesh0" ? "B01_Hangar_Shell" : baseName) + ".asset";
                    materialPath = $"Assets/MapShowcase/Buildings/{top.name}/{top.name}.mat";
                }
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (original == null || material == null) { Debug.LogWarning($"{LogPrefix} 원래 모델을 찾지 못했습니다: {top.name} ({meshPath})"); continue; }
                filter.sharedMesh = original;
                var renderer = filter.GetComponent<Renderer>();
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                full++;
            }
            Debug.Log($"{LogPrefix} STORYBOARD map restored for stills: renderers on {on}, full buildings {full}");
        }

        /// <summary>대검을 지금 손 자세에 맞춰 쥐여 준다(실행 중에는 BossMotion이 매 프레임 하는 일).</summary>
        static void PlaceBossSword(Transform bossRoot)
        {
            var motion = bossRoot.GetComponent<BossMotion>();
            if (motion == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Get<T>(string name) { var f = typeof(BossMotion).GetField(name, flags); return f != null ? (T)f.GetValue(motion) : default; }
            var hand = Get<Transform>("hand"); var sword = Get<Transform>("sword");
            if (hand == null || sword == null) return;
            var along = hand.TransformDirection(Get<Vector3>("bladeAxis")).normalized;
            var edge = hand.TransformDirection(Get<Vector3>("edgeAxis"));
            sword.SetPositionAndRotation(hand.position + along * (Get<float>("swordLength") * 0.5f), Quaternion.LookRotation(along, edge));
        }

        /// <summary>격납고 문(폭 24, 높이 37.5, 북쪽 면)에 셔터를 단다. open 0은 다 닫힘, 1은 다 열림.</summary>
        static void HangarShutter(float open)
        {
            var old = GameObject.Find("Storyboard shutter");
            if (old != null) Object.DestroyImmediate(old);
            if (open >= 0.999f) return;
            var root = new GameObject("Storyboard shutter");
            var light = new Material(Shader.Find("Standard")) { color = new Color(0.42f, 0.44f, 0.45f) };
            var dark = new Material(Shader.Find("Standard")) { color = new Color(0.30f, 0.31f, 0.33f) };
            foreach (var m in new[] { light, dark }) { m.SetFloat("_Metallic", 0.5f); m.SetFloat("_Glossiness", 0.35f); }
            const float height = 37.5f, width = 25f, slat = 1.25f, z = 1.6f;
            float bottom = height * open;
            int n = 0;
            for (float y = bottom; y < height; y += slat, n++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.transform.SetParent(root.transform, false);
                piece.transform.position = new Vector3(0f, y + slat * 0.5f, z + (n % 2 == 0 ? 0f : 0.12f));
                piece.transform.localScale = new Vector3(width, slat, 0.35f);
                piece.GetComponent<Renderer>().sharedMaterial = n % 2 == 0 ? light : dark;
            }
        }

        public static void CaptureStoryboard()
        {
            try
            {
                string shots = StoryArg("-shots", null), folder = StoryArg("-out", null);
                if (shots == null || folder == null || !File.Exists(shots)) throw new System.Exception("-shots 글파일과 -out 저장폴더를 주어야 합니다");
                Directory.CreateDirectory(folder);
                bool heli = UseHelicopter;
                UseHelicopter = false;
                var settings = SkirmishSettings.BossAct1OnMap();
                Build(settings, true, out var view, out var camera);
                UseHelicopter = heli;
                OpenMapForCapture(camera);
                RestoreMapForFilm();
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                for (int i = 0; i < 10; i++) { session.SetMech(default); session.SetGunner(default); session.Tick(0.02f); }
                view.TelegraphGlow = false;
                view.Show(session, Vector3.right, 0f);

                // 조종석, 계기, 손 표시는 사진에 넣지 않는다.
                var input = Object.FindAnyObjectByType<SkirmishLocalInput>();
                input.PlaceCockpit(Vector3.zero, false);
                if (view.GunnerRig != null) view.GunnerRig.gameObject.SetActive(false);
                var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.gameObject.activeSelf).Select(c => c.gameObject).ToArray();
                foreach (var canvas in canvases) canvas.SetActive(false);
                foreach (var line in Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) line.enabled = false;
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (t != null && (t.name.EndsWith("hand marker") || t.name == "Charger telegraph glow" || t.name == "Charger guard plate")) t.gameObject.SetActive(false);
                // 불과 연기는 창 없는 Unity에서 돌지 않으므로 앞으로 돌려 놓는다.
                foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (ps.transform.parent == null || ps.transform.parent.GetComponent<ParticleSystem>() == null) ps.Simulate(26f, true, true);

                var mech = view.Mech;
                OpenShield(mech);
                var boss = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(t => t.name == "Boss (보스)");
                camera.farClipPlane = 9000f;
                var inv = CultureInfo.InvariantCulture;
                float F(string s) => float.Parse(s, inv);
                int taken = 0;
                var log = new List<string>();
                foreach (var raw in File.ReadAllLines(shots))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    var w = line.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                    switch (w[0])
                    {
                        case "boss":
                            if (w[1] == "off") { boss.gameObject.SetActive(false); break; }
                            boss.gameObject.SetActive(true);
                            boss.SetPositionAndRotation(new Vector3(F(w[1]), 0f, F(w[2])), Quaternion.Euler(0f, F(w[3]), 0f));
                            bool posed = PoseBoss(boss, BossMotionImport.Folder + w[4] + ".fbx", F(w[5]));
                            if (w.Length > 6) boss.GetComponentInChildren<Animator>().transform.position += Vector3.up * F(w[6]);
                            PlaceBossSword(boss);
                            log.Add($"boss {w[4]} @ {w[5]} posed={posed}");
                            break;
                        case "robot":
                            if (w[1] == "off") { mech.gameObject.SetActive(false); break; }
                            mech.gameObject.SetActive(true);
                            mech.SetPositionAndRotation(new Vector3(F(w[1]), 0f, F(w[2])), Quaternion.Euler(0f, F(w[3]), 0f));
                            break;
                        case "cockpit":
                            // 조종석 틀과 계기를 로봇의 눈 자리에 놓는다(on). off 는 다시 치운다.
                            bool on = w[1] == "on";
                            foreach (var canvas in canvases) canvas.SetActive(on);
                            input.PlaceCockpit(on ? mech.position + mech.rotation * LastMechEye : Vector3.zero, on);
                            break;
                        case "shutter":
                            HangarShutter(F(w[1]));
                            break;
                        case "shot":
                            CinematicShot(camera, $"{folder}/{w[1]}.png", 1920, 1080, new Vector3(F(w[2]), F(w[3]), F(w[4])), new Vector3(F(w[5]), F(w[6]), F(w[7])), F(w[8]));
                            taken++;
                            break;
                        case "shothead":
                        {
                            // 보스의 머리를 보고 찍는다. 눈 자리는 머리에서 잰 거리로 적는다(자세가 바뀌어도 얼굴이 가운데에 온다).
                            var head = boss.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position;
                            CinematicShot(camera, $"{folder}/{w[1]}.png", 1920, 1080, head + new Vector3(F(w[2]), F(w[3]), F(w[4])), head, F(w[5]));
                            taken++;
                            break;
                        }
                        default:
                            Debug.LogWarning($"{LogPrefix} STORYBOARD 모르는 줄: {line}");
                            break;
                    }
                }
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                File.WriteAllLines($"{folder}/찍은-기록.txt", log);
                Debug.Log($"{LogPrefix} STORYBOARD_OK shots={taken} {folder}");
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
