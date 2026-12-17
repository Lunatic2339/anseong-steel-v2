using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Video;

namespace Anseong.Skirmish
{
    // XR에서는 후처리가 눈별 렌더 타깃을 교체하기 전에 격납고, 보정 및 영상을 그린다.
    internal static class PilotScreen
    {
        internal static CameraEvent Pass(Camera camera) => camera.stereoEnabled
            ? CameraEvent.AfterForwardAlpha : CameraEvent.AfterImageEffects;
    }

    // 맵과 조종석은 그대로 둔다. 대기 중에만 양안 카메라의 마지막 패스에 격납고를 그린다.
    public sealed class TitleHangar : MonoBehaviour
    {
        CameraEvent pass;
        static readonly int Returning = Shader.PropertyToID("_Returning");
        static readonly int ControllerStart = Shader.PropertyToID("_ControllerStart");
        static readonly int Clock = Shader.PropertyToID("_Clock");
        static readonly int Button = Shader.PropertyToID("_StartRect");
        static readonly Vector3 PanelCenter = new Vector3(-1.42f, .1f, 3.5f);
        public static string Movie => Path.Combine(Application.streamingAssetsPath, "title.mp4");
        VideoPlayer player;
        Camera attached;
        Mesh room;
        PilotPrompt prompt;
        public bool Presented { get; private set; }
        Material material;
        CommandBuffer commands;
        bool failed;

        public static TitleHangar Create(Transform parent)
        {
            // 출격 맵과 같은 벽돌, 지붕, 셔터, 야드 재질을 참조하는 대기 전용 원본.
            var mill = Resources.Load<Material>("TitleMill");
            if (!mill || !mill.shader || !mill.shader.isSupported)
            {
                Debug.LogWarning("[Title] 격납고 자료가 없어 기존 대기 화면을 사용합니다.");
                return null;
            }
            var root = new GameObject("Title hangar");
            root.transform.SetParent(parent, false);
            var title = root.AddComponent<TitleHangar>();
            title.room = BuildRoom();
            title.prompt = new PilotPrompt();
            title.commands = new CommandBuffer { name = "Anseong title hangar" };
            title.material = new Material(mill) { hideFlags = HideFlags.DontSave };
            title.material.SetTexture("_ForceCo", Resources.Load<Texture2D>("ForceCo"));
            title.material.SetVector(Button, new Vector4(.5f, .139f, .211f, .091f));
            if (!File.Exists(Movie))
            {
                Debug.LogWarning("[Title] 대기 영상이 없어 정지된 격납고에서 시작합니다.");
                title.failed = true;
                return title;
            }
            var p = title.player = root.AddComponent<VideoPlayer>();
            p.playOnAwake = false;
            p.source = VideoSource.Url;
            p.url = Movie;
            p.renderMode = VideoRenderMode.APIOnly;
            p.isLooping = true;
            p.waitForFirstFrame = true;
            p.audioOutputMode = VideoAudioOutputMode.Direct;
            p.controlledAudioTrackCount = 1;
            p.EnableAudioTrack(0, true);
            p.SetDirectAudioVolume(0, 0.55f);
            p.errorReceived += (_, reason) =>
            {
                Debug.LogWarning("[Title] " + reason);
                title.failed = true;
                title.material.mainTexture = Texture2D.blackTexture;
            };
            return title;
        }

        void Rendered(Camera camera)
        {
            if (camera != attached) return;
            Presented = true;
            Camera.onPostRender -= Rendered;
            Debug.Log($"[Title] 시작 화면 표시 · {pass} · stereo={camera.stereoEnabled}");
        }

        static readonly Vector3 StartCenter = PanelCenter + Vector3.down * .53f;
        Vector2? leftCursor, rightCursor;

        internal void ClearPointers() => leftCursor = rightCursor = null;

        internal bool Point(bool left, Vector3 origin, Vector3 direction)
        {
            if (direction.z <= .001f || origin.z >= StartCenter.z) return false;
            var hit = origin + direction * ((StartCenter.z - origin.z) / direction.z);
            Vector2 cursor = (hit - StartCenter) / PilotPrompt.TitleScale;
            if (left) leftCursor = cursor; else rightCursor = cursor;
            return PilotPrompt.OnStart(cursor);
        }

        public void Show(Camera camera, Vector3 seat, float yaw, bool returning, bool controller = false)
        {
            if (!camera) { Hide(); return; }
            var next = PilotScreen.Pass(camera);
            if (camera != attached || pass != next)
            {
                if (attached) attached.RemoveCommandBuffer(pass, commands);
                attached = camera;
                pass = next;
                attached.AddCommandBuffer(pass, commands);
                Presented = false;
                Camera.onPostRender -= Rendered;
                Camera.onPostRender += Rendered;
                if (!failed)
                {
                    player.SetDirectAudioMute(0, false);
                    if (!player.isPlaying) player.Play();
                }
            }
            var facing = Quaternion.Euler(0, yaw, 0);
            var matrix = Matrix4x4.TRS(seat, facing, Vector3.one);
            commands.Clear();
            commands.ClearRenderTarget(true, true, Color.black);
            commands.DrawMesh(room, matrix, material, 0, 0);
            if (controller && !returning) prompt.Title(commands, matrix, StartCenter, leftCursor, rightCursor);
            material.SetFloat(Returning, returning ? 1f : 0f);
            material.SetFloat(ControllerStart, controller && !returning && prompt.Available ? 1f : 0f);
            material.SetFloat(Clock, Time.unscaledTime);
            if (!failed && player.texture) material.mainTexture = player.texture;
        }

        public void Hide()
        {
            // 대기 영상은 AudioListener를 통하지 않는다. 카메라가 먼저 해제돼도 재생을 끝낸다.
            if (player && (attached || player.isPlaying))
            {
                player.SetDirectAudioMute(0, true);
                player.Stop();
            }
            if (!attached) return;
            Camera.onPostRender -= Rendered;
            Presented = false;
            attached.RemoveCommandBuffer(pass, commands);
            attached = null;
            material.mainTexture = Texture2D.blackTexture;
        }

        void OnDisable() => Hide();
        void OnDestroy()
        {
            commands?.Release();
            if (room) Destroy(room);
            prompt?.Dispose();
            if (material) Destroy(material);
        }

        // 좌석이 원점이다. 뒤쪽 영상, 개구부, 가까운 기둥과 배관, 글자를 서로 다른 거리에 둔다.
        static Mesh BuildRoom()
        {
            var points = new List<Vector3>();
            var layers = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            void Panel(Vector3 center, Vector3 width, Vector3 height, int layer, float curve = 0)
            {
                int i = points.Count;
                points.Add(center - width / 2 - height / 2);
                points.Add(center + width / 2 - height / 2);
                points.Add(center + width / 2 + height / 2);
                points.Add(center - width / 2 + height / 2);
                // 배관은 인접한 면의 법선을 이어 얇은 광택도 원통을 따라 흐르게 한다.
                var n = Vector3.Cross(width, height).normalized;
                var t = width.normalized * curve;
                normals.Add(n-t); normals.Add(n+t); normals.Add(n+t); normals.Add(n-t);
                layers.Add(new Vector3(0, 0, layer)); layers.Add(new Vector3(1, 0, layer));
                layers.Add(new Vector3(1, 1, layer)); layers.Add(new Vector3(0, 1, layer));
                indices.Add(i); indices.Add(i+2); indices.Add(i+1);
                indices.Add(i); indices.Add(i+3); indices.Add(i+2);
            }
            Panel(new Vector3(0,0,14), Vector3.right * 58, Vector3.up * 38, 0);
            Panel(PanelCenter, Vector3.right * 2.94f, Vector3.up * 1.47f, 7);
            new HangarInterior(Panel).Build();
            var mesh = new Mesh { name = "Hangar portal and lettering" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,layers);
            mesh.SetTriangles(indices,0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
