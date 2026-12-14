using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;

namespace Anseong.EditorTools
{
    public static partial class SkirmishSandboxMenu
    {
        /// <summary>
        /// 등장 영상 파일을 게임과 같은 방식(VideoPlayer, StreamingAssets)으로 열어 본다: 길이·크기·초당 장 수를 적고,
        /// 마지막 컷 바로 앞뒤 두 장(INTRO_CUT초의 앞 장과 그 장)을 Logs/IntroCapture/player-*.png로 남긴다(게임에서 보이는 색 그대로).
        /// 창 없는 Unity에서 VideoPlayer가 돌지 않으면 그렇다고 적고 끝낸다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CheckIntroVideo (끝나면 스스로 닫는다. -quit을 주지 않는다)
        /// </summary>
        public static void CheckIntroVideo()
        {
            float cut = float.TryParse(System.Environment.GetEnvironmentVariable("INTRO_CUT"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var c) ? c : new Anseong.Skirmish.SkirmishSettings().introVideoCut;
            string path = Path.Combine(Application.streamingAssetsPath, new Anseong.Skirmish.SkirmishSettings().introVideo);
            if (!File.Exists(path)) { Debug.LogError($"{LogPrefix} INTRO_VIDEO 파일 없음 {path}"); EditorApplication.Exit(1); return; }
            string folder = System.Environment.GetEnvironmentVariable("INTRO_OUTPUT") == null
                ? "Logs/IntroCapture" : "Logs/Match58/" + Path.GetFileName(System.Environment.GetEnvironmentVariable("INTRO_OUTPUT"));
            Directory.CreateDirectory(folder);
            var go = new GameObject("Intro video check");
            var player = go.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = path;
            player.renderMode = VideoRenderMode.APIOnly;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.sendFrameReadyEvents = true;
            player.skipOnDrop = false;
            long[] wanted = new long[2];
            int got = 0;
            double started = EditorApplication.timeSinceStartup;
            void Save(Texture texture, string name)
            {
                var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(texture, rt);
                var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                image.Apply();
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
            }
            player.errorReceived += (p, message) => { Debug.LogError($"{LogPrefix} INTRO_VIDEO 오류 {message}"); EditorApplication.Exit(1); };
            player.prepareCompleted += p =>
            {
                Debug.Log($"{LogPrefix} INTRO_VIDEO 열림 {p.width}x{p.height} {p.frameRate:F3}fps {p.frameCount}장 {p.length:F3}초 텍스처 {p.texture?.GetType().Name} {p.texture?.graphicsFormat}");
                long cutFrame = (long)System.Math.Round(cut * p.frameRate);
                wanted[0] = cutFrame - 1; wanted[1] = cutFrame;
                p.frame = wanted[0];
                p.Play();
            };
            player.frameReady += (p, frame) =>
            {
                if (got >= 2) return;
                if (frame == wanted[got])
                {
                    Save(p.texture, got == 0 ? "player-before-cut" : "player-at-cut");
                    Debug.Log($"{LogPrefix} INTRO_VIDEO {frame}장(시각 {p.time:F3}) 저장");
                    got++;
                    if (got >= 2) { p.Stop(); Debug.Log($"{LogPrefix} INTRO_VIDEO_OK"); EditorApplication.Exit(0); }
                }
                else if (frame > wanted[got] + 2) { p.frame = wanted[got]; }
            };
            EditorApplication.update += () =>
            {
                // 배치 편집기는 가만히 두면 플레이어 루프가 돌지 않아 영상 준비가 끝나지 않을 수 있다.
                EditorApplication.QueuePlayerLoopUpdate();
                if (EditorApplication.timeSinceStartup - started > 60.0)
                {
                    Debug.LogWarning($"{LogPrefix} INTRO_VIDEO 60초 안에 장면을 받지 못함(창 없는 Unity에서는 영상이 돌지 않을 수 있다). 준비됨 {player.isPrepared}, 재생 {player.isPlaying}, 장 {player.frame}");
                    EditorApplication.Exit(2);
                }
            };
            player.Prepare();
        }
    }
}
