using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// 맵에서 키 35m 로봇이 걸어 다닐 수 있는 빈 땅이 어디까지인지 잰다(읽기만 한다. 맵은 저장하지 않는다).
    /// 싸움터 둘레를 2m 칸으로 나누고, 땅에서 3m 넘게 솟은 물건(건물, 크레인, 컨테이너)이 덮은 칸을 막힌 칸으로 친다.
    /// -executeMethod Anseong.EditorTools.MapOpenGround.Run  →  Logs/MapOpenGround/open.png(위가 북쪽 +z, 오른쪽이 동쪽 +x. 흰 칸이 빈 땅), open.txt
    /// </summary>
    public static class MapOpenGround
    {
        const float Cell = 2f, Half = 320f;

        public static void Run()
        {
            try
            {
                var settings = Anseong.Skirmish.SkirmishSettings.BossAct1OnMap();
                var center = settings.mechStart;
                var map = EditorSceneManager.OpenScene(SkirmishSandboxMenu.MapScenePath, OpenSceneMode.Single);
                int n = Mathf.RoundToInt(Half * 2f / Cell);
                var blocked = new bool[n, n];
                var names = new Dictionary<string, int>();
                float ground = center.y;
                foreach (var renderer in map.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(false)))
                {
                    if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is LineRenderer || renderer is TrailRenderer) continue;
                    var b = renderer.bounds;
                    // 땅에 깔린 것(도로, 바닥)과 하늘 높이 뜬 것은 막지 않는다. 너무 큰 덩어리(땅 전체, 바다, 산)도 뺀다.
                    if (b.max.y < ground + 3f || b.min.y > ground + 34f) continue;
                    if (b.size.x > 400f || b.size.z > 400f) continue;
                    if (b.max.x < center.x - Half || b.min.x > center.x + Half || b.max.z < center.z - Half || b.min.z > center.z + Half) continue;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt((b.min.x - center.x + Half) / Cell), 0, n - 1), x1 = Mathf.Clamp(Mathf.FloorToInt((b.max.x - center.x + Half) / Cell), 0, n - 1);
                    int z0 = Mathf.Clamp(Mathf.FloorToInt((b.min.z - center.z + Half) / Cell), 0, n - 1), z1 = Mathf.Clamp(Mathf.FloorToInt((b.max.z - center.z + Half) / Cell), 0, n - 1);
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++) blocked[x, z] = true;
                    var top = renderer.transform;
                    while (top.parent != null && top.parent.parent != null) top = top.parent;
                    string key = top.name;
                    names[key] = names.TryGetValue(key, out int had) ? had + 1 : 1;
                }
                var image = new Texture2D(n, n, TextureFormat.RGB24, false);
                for (int x = 0; x < n; x++)
                    for (int z = 0; z < n; z++) image.SetPixel(x, z, blocked[x, z] ? new Color(0.15f, 0.15f, 0.18f) : Color.white);
                // 표시: 로봇의 처음 자리(파랑), 보스(초록), 헬기(빨강). 50m 눈금.
                void Dot(Vector3 at, Color color, int size)
                {
                    int cx = Mathf.RoundToInt((at.x - center.x + Half) / Cell), cz = Mathf.RoundToInt((at.z - center.z + Half) / Cell);
                    for (int x = cx - size; x <= cx + size; x++)
                        for (int z = cz - size; z <= cz + size; z++)
                            if (x >= 0 && z >= 0 && x < n && z < n) image.SetPixel(x, z, color);
                }
                for (int g = 0; g < n; g += Mathf.RoundToInt(50f / Cell))
                    for (int i = 0; i < n; i += 3)
                    {
                        if (!blocked[g, i]) image.SetPixel(g, i, new Color(0.8f, 0.85f, 1f));
                        if (!blocked[i, g]) image.SetPixel(i, g, new Color(0.8f, 0.85f, 1f));
                    }
                Dot(settings.mechStart, Color.blue, 3);
                Dot(settings.grunts[0].start, new Color(0f, 0.6f, 0f), 3);
                Dot(settings.gunnerPost, Color.red, 3);
                image.Apply();
                Directory.CreateDirectory("Logs/MapOpenGround");
                File.WriteAllBytes("Logs/MapOpenGround/open.png", image.EncodeToPNG());
                var lines = new List<string>
                {
                    $"center(mech) {center}  boss {settings.grunts[0].start}  heli {settings.gunnerPost}  yaw {settings.mechYaw}",
                    $"image {n}x{n}, {Cell}m per pixel, pixel(0,0) = world x {center.x - Half}, z {center.z - Half}; image y is north(+z)",
                    "blockers (top-level object: renderers):",
                };
                lines.AddRange(names.OrderByDescending(p => p.Value).Take(60).Select(p => $"  {p.Value}\t{p.Key}"));
                File.WriteAllLines("Logs/MapOpenGround/open.txt", lines);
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
