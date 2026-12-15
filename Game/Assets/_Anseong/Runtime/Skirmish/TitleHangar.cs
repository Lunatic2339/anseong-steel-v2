using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Video;

namespace Anseong.Skirmish
{
    // 맵과 조종석은 그대로 둔다. 대기 중에만 양안 카메라의 마지막 패스에 격납고를 그린다.
    public sealed class TitleHangar : MonoBehaviour
    {
        const CameraEvent Pass = CameraEvent.AfterImageEffects;
        static readonly int Returning = Shader.PropertyToID("_Returning");
        static readonly int ControllerStart = Shader.PropertyToID("_ControllerStart");
        static readonly int Clock = Shader.PropertyToID("_Clock");
        public static string Movie => Path.Combine(Application.streamingAssetsPath, "title.mp4");
        VideoPlayer player;
        Camera attached;
        Mesh room;
        Material material;
        CommandBuffer commands;
        bool failed;

        public static TitleHangar Create(Transform parent)
        {
            // 출격 맵과 같은 벽돌, 지붕, 셔터, 야드 재질을 참조하는 대기 전용 원본.
            var mill = Resources.Load<Material>("TitleMill");
            if (!mill || !mill.shader || !mill.shader.isSupported || !File.Exists(Movie))
            {
                Debug.LogWarning("[Title] 격납고 자료가 없어 기존 대기 화면을 사용합니다.");
                return null;
            }
            var root = new GameObject("Title hangar");
            root.transform.SetParent(parent, false);
            var title = root.AddComponent<TitleHangar>();
            title.room = BuildRoom();
            title.commands = new CommandBuffer { name = "Anseong title hangar" };
            title.material = new Material(mill) { hideFlags = HideFlags.DontSave };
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
                title.Hide();
            };
            return title;
        }

        public void Show(Camera camera, Vector3 seat, float yaw, bool returning, bool controller = false)
        {
            if (failed || !camera) { Hide(); return; }
            if (camera != attached)
            {
                Hide();
                attached = camera;
                commands.Clear();
                commands.ClearRenderTarget(true, true, Color.black);
                commands.DrawMesh(room, Matrix4x4.TRS(seat, Quaternion.Euler(0, yaw, 0), Vector3.one), material, 0, 0);
                attached.AddCommandBuffer(Pass, commands);
                player.Play();
            }
            material.SetFloat(Returning, returning ? 1f : 0f);
            material.SetFloat(ControllerStart, controller && !returning ? 1f : 0f);
            material.SetFloat(Clock, Time.unscaledTime);
            if (player.texture) material.mainTexture = player.texture;
        }

        public void Hide()
        {
            if (!attached) return;
            attached.RemoveCommandBuffer(Pass, commands);
            attached = null;
            player.Stop();
            material.mainTexture = Texture2D.blackTexture;
        }

        void OnDisable() => Hide();
        void OnDestroy()
        {
            commands?.Release();
            if (room) Destroy(room);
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
            Panel(new Vector3(-1.42f,0.1f,3.5f), Vector3.right * 2.94f, Vector3.up * 1.47f, 7);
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
