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
        /// 효과만 따로 찍어 본다(1분쯤). 회색 땅 위에 35m 기둥 둘(로봇과 보스 자리)을 세우고, 효과마다 터뜨린 뒤 0.1초, 0.4초, 1.2초 뒤를 찍는다.
        /// 전체 장면을 찍는 것(8분)보다 훨씬 빨라서 크기와 색을 맞출 때 쓴다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureEffectPreview  →  Logs/EffectPreview/*.png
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
                Vector3 mech = Vector3.zero, boss = new Vector3(0f, 0f, 22f);
                foreach (var at in new[] { mech, boss })
                {
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.transform.position = at + Vector3.up * 17.5f;
                    pillar.transform.localScale = new Vector3(9f, 35f, 7f);
                    pillar.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = at == mech ? new Color(0.75f, 0.76f, 0.78f) : new Color(0.15f, 0.35f, 0.2f) };
                }
                var root = new GameObject("Effects");
                var effects = Effects(root);
                var camera = Camera.main != null ? Camera.main : new GameObject("Camera").AddComponent<Camera>();
                camera.fieldOfView = 50f;
                camera.farClipPlane = 2000f;
                var side = new Vector3(70f, 22f, 11f);
                var look = new Vector3(0f, 16f, 11f);

                var settings = new SkirmishSettings();
                var st = new SkirmishState { mech = mech, gruntPosition = boss, gruntIndex = 0 };
                // 기둥 속이 아니라 카메라 쪽 겉면에서 터지게 한다.
                Vector3 chest = mech + new Vector3(4.8f, 24f, 3.7f), center = boss + new Vector3(4.8f, 17.5f, -3.7f);
                var cases = new (string name, SkirmishEvent e)[]
                {
                    ("block", new SkirmishEvent { Kind = SkirmishEventKind.GruntBlocked, From = center, To = chest }),
                    ("perfect-block", new SkirmishEvent { Kind = SkirmishEventKind.GruntPerfectBlock, From = center, To = chest }),
                    ("mech-hit", new SkirmishEvent { Kind = SkirmishEventKind.MechHit, From = center, To = chest }),
                    ("punch-hit", new SkirmishEvent { Kind = SkirmishEventKind.PunchHit, From = chest, To = center + Vector3.up * 6f }),
                    ("missile", new SkirmishEvent { Kind = SkirmishEventKind.MissileHit, From = new Vector3(40f, 40f, 0f), To = center + Vector3.up * 8f }),
                    ("whiff-ground", new SkirmishEvent { Kind = SkirmishEventKind.GruntWhiffed, From = center, To = new Vector3(6f, 0f, 9f) }),
                    ("boss-down", new SkirmishEvent { Kind = SkirmishEventKind.GruntDown, From = center, To = boss + new Vector3(6f, 0f, 0f) }),
                };
                Directory.CreateDirectory("Logs/EffectPreview");
                var target = new RenderTexture(960, 600, 24);
                var read = new Texture2D(960, 600, TextureFormat.RGB24, false);
                var none = new List<SkirmishEvent>();
                int epoch = 1;
                foreach (var (name, e) in cases)
                {
                    // 새 판으로 쳐서 앞의 효과를 지운다.
                    st.epoch = ++epoch;
                    effects.Show(st, settings, none, 0f);
                    effects.Show(st, settings, new List<SkirmishEvent> { e }, 0f);
                    float now = 0f;
                    foreach (float at in new[] { 0.1f, 0.4f, 1.2f })
                    {
                        while (now < at - 1e-4f) { effects.Show(st, settings, none, 0.02f); now += 0.02f; }
                        camera.transform.position = side;
                        camera.transform.LookAt(look);
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        read.ReadPixels(new Rect(0, 0, 960, 600), 0, 0);
                        read.Apply();
                        RenderTexture.active = null;
                        camera.targetTexture = null;
                        File.WriteAllBytes($"Logs/EffectPreview/{name}-{Mathf.RoundToInt(at * 10f):00}.png", read.EncodeToPNG());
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
