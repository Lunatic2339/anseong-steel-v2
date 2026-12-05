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
        /// <summary>
        /// 효과만 따로 찍어 본다(1분쯤). 회색 땅 위에 35m 기둥 둘(로봇과 보스 자리)을 세우고, 효과마다 터뜨린 뒤 0.06초, 0.3초, 1.0초 뒤를 찍는다.
        /// 효과마다 두 장면: P1의 눈(로봇 기둥 위 30m에서 보스를 본다. 이것이 먼저다)과 옆에서 본 것.
        /// 전체 장면을 찍는 것(8분)보다 훨씬 빨라서 크기와 색을 맞출 때 쓴다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureEffectPreview  →  Logs/EffectPreview/eye-*.png, side-*.png
        /// </summary>
        public static void CaptureEffectPreview()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = Vector3.one * 40f;
                var concrete = new Material(Shader.Find("Standard")) { color = new Color(0.42f, 0.41f, 0.39f) };
                ground.GetComponent<Renderer>().sharedMaterial = concrete;
                // 보통 맞붙는 거리(22m)와 포를 쏘는 거리(90m).
                Vector3 mech = Vector3.zero, boss = new Vector3(0f, 0f, 22f), farBoss = new Vector3(0f, 0f, 90f);
                Transform bossPillar = null;
                foreach (var at in new[] { mech, boss })
                {
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.transform.position = at + Vector3.up * 17.5f;
                    pillar.transform.localScale = new Vector3(9f, 35f, 7f);
                    pillar.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = at == mech ? new Color(0.75f, 0.76f, 0.78f) : new Color(0.15f, 0.35f, 0.2f) };
                    if (at == boss) bossPillar = pillar.transform;
                }
                var root = new GameObject("Effects");
                var effects = Effects(root);
                var camera = Camera.main != null ? Camera.main : new GameObject("Camera").AddComponent<Camera>();
                camera.farClipPlane = 2000f;
                camera.nearClipPlane = 0.3f;
                var eye = mech + new Vector3(0f, 30f, 3.6f);
                effects.Eye = eye;

                var settings = new SkirmishSettings();
                var st = new SkirmishState { mech = mech, gruntPosition = boss, gruntIndex = 0 };
                Vector3 chest = mech + Vector3.up * settings.mechChestHeight;
                Vector3 Center(Vector3 at) => at + Vector3.up * 17.5f + Vector3.back * 3.7f;
                SkirmishEvent E(SkirmishEventKind kind, Vector3 from, Vector3 to, int id = 0) => new SkirmishEvent { Kind = kind, Id = id, From = from, To = to };
                var cases = new (string name, Vector3 bossAt, SkirmishEvent[] events)[]
                {
                    ("block", boss, new[] { E(SkirmishEventKind.GruntBlocked, Center(boss), chest) }),
                    ("block-big", boss, new[] { E(SkirmishEventKind.GruntBlocked, Center(boss), chest, (int)GruntAttack.BigSlam) }),
                    ("perfect-block", boss, new[] { E(SkirmishEventKind.GruntPerfectBlock, Center(boss), chest) }),
                    ("mech-hit", boss, new[] { E(SkirmishEventKind.MechHit, Center(boss), chest) }),
                    ("sword-hit", boss, new[] { E(SkirmishEventKind.PunchHit, chest, Center(boss) + Vector3.up * 6f) }),
                    ("whiff-ground", boss, new[] { E(SkirmishEventKind.GruntWhiffed, Center(boss), new Vector3(5f, 0f, 11f)) }),
                    ("cannon", farBoss, new[] { E(SkirmishEventKind.BossCannonFired, farBoss + new Vector3(-5f, 22f, -6f), chest) }),
                    ("cannon-charged", farBoss, new[] { E(SkirmishEventKind.BossCannonFired, farBoss + new Vector3(-5f, 22f, -6f), chest, 1) }),
                    ("shell-blocked", farBoss, new[] { E(SkirmishEventKind.ShellBlocked, chest + new Vector3(0f, 0f, 5f), chest) }),
                    ("shell-missed", farBoss, new[] { E(SkirmishEventKind.ShellMissed, new Vector3(-14f, 2f, 20f), new Vector3(-14f, 2f, 20f)) }),
                    ("reflect", farBoss, new[] { E(SkirmishEventKind.GruntPerfectBlock, Center(farBoss), chest, (int)GruntAttack.ChargedShot), E(SkirmishEventKind.ShellReflected, chest + new Vector3(0f, 0f, 5f), Center(farBoss)) }),
                    ("reflected-hit", farBoss, new[] { E(SkirmishEventKind.ReflectedHit, chest, Center(farBoss) + Vector3.up * 6f) }),
                    ("act-change", boss, new[] { E(SkirmishEventKind.ActChanged, Center(boss), chest, 1) }),
                    ("weapons-broken", boss, new[] { E(SkirmishEventKind.ShieldBroken, Center(boss), chest), E(SkirmishEventKind.SwordBroken, Center(boss), mech + new Vector3(4f, 22f, 4f)) }),
                    ("boss-down", boss, new[] { E(SkirmishEventKind.GruntDown, Center(boss), boss + new Vector3(6f, 0f, 0f)) }),
                };
                Directory.CreateDirectory("Logs/EffectPreview");
                foreach (var old in Directory.GetFiles("Logs/EffectPreview", "*.png")) File.Delete(old);
                var target = new RenderTexture(960, 600, 24);
                var read = new Texture2D(960, 600, TextureFormat.RGB24, false);
                var none = new List<SkirmishEvent>();
                int epoch = 1;
                void Shot(string file)
                {
                    camera.targetTexture = target;
                    camera.Render();
                    RenderTexture.active = target;
                    read.ReadPixels(new Rect(0, 0, 960, 600), 0, 0);
                    read.Apply();
                    RenderTexture.active = null;
                    camera.targetTexture = null;
                    File.WriteAllBytes(file, read.EncodeToPNG());
                }
                foreach (var (name, bossAt, events) in cases)
                {
                    bossPillar.position = bossAt + Vector3.up * 17.5f;
                    st.gruntPosition = bossAt;
                    // 새 판으로 쳐서 앞의 효과를 지운다.
                    st.epoch = ++epoch;
                    effects.Show(st, settings, none, 0f);
                    effects.Show(st, settings, new List<SkirmishEvent>(events), 0f);
                    float now = 0f;
                    foreach (float at in new[] { 0.06f, 0.3f, 1f })
                    {
                        while (now < at - 1e-4f) { effects.Show(st, settings, none, 0.02f); now += 0.02f; }
                        string tag = $"{name}-{Mathf.RoundToInt(at * 100f):000}";
                        Debug.Log($"[EffectPreview] {tag}: {effects.Alive} | {effects.AliveByLayer()}");
                        // P1의 눈: 보스의 가슴을 본다. 헤드셋의 시야에 가깝게 넓게.
                        camera.fieldOfView = 80f;
                        camera.transform.position = eye;
                        camera.transform.LookAt(bossAt + Vector3.up * 20f);
                        Shot($"Logs/EffectPreview/eye-{tag}.png");
                        // 옆에서: 둘 사이의 가운데를 본다.
                        float middle = bossAt.z * 0.5f;
                        camera.fieldOfView = 50f;
                        camera.transform.position = new Vector3(60f + middle * 0.9f, 22f, middle);
                        camera.transform.LookAt(new Vector3(0f, 16f, middle));
                        Shot($"Logs/EffectPreview/side-{tag}.png");
                    }
                }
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
