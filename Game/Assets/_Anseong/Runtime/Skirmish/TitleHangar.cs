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
            var shader = Resources.Load<Shader>("AnseongTitleHangar");
            var letters = Resources.Load<Texture2D>("HangarLettering");
            var steel = Resources.Load<Texture2D>("HangarSteel");
            var print = Resources.Load<Texture2D>("HangarPrint");
            var mech = Resources.Load<Texture2D>("HangarMech");
            if (!shader || !shader.isSupported || !letters || !steel || !print || !mech || !File.Exists(Movie))
            {
                Debug.LogWarning("[Title] 격납고 자료가 없어 기존 대기 화면을 사용합니다.");
                return null;
            }
            var root = new GameObject("Title hangar");
            root.transform.SetParent(parent, false);
            var title = root.AddComponent<TitleHangar>();
            title.room = BuildRoom();
            title.commands = new CommandBuffer { name = "Anseong title hangar" };
            title.material = new Material(shader) { hideFlags = HideFlags.DontSave };
            title.material.SetTexture("_Letters", letters);
            title.material.SetTexture("_Steel", steel);
            title.material.SetTexture("_Print", print);
            title.material.SetTexture("_Mech", mech);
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

        public void Show(Camera camera, Vector3 seat, float yaw, bool returning)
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
            void Beam(float x, float y, float z, float w, float h, float depth, float tilt = 0)
            {
                var center = new Vector3(x,y,z);
                var rotation = Quaternion.Euler(0,0,tilt);
                Vector3 a = rotation * Vector3.right * w, b = rotation * Vector3.up * h, c = Vector3.forward * depth;
                for (int side = -1; side <= 1; side += 2)
                {
                    Panel(center + a * (side * 0.5f), c, b, 3);
                    Panel(center + b * (side * 0.5f), a, c, 4);
                    Panel(center + c * (side * 0.5f), a, b, 2);
                }
            }

            Panel(new Vector3(0,0,14), Vector3.right * 58, Vector3.up * 38, 0);
            Panel(new Vector3(0,0,-4), Vector3.right * 6.8f, Vector3.up * 4, 1);
            Panel(new Vector3(0,1.99f,-0.65f), Vector3.right * 6.8f, Vector3.forward * 6.8f, 1);
            Panel(new Vector3(0,-1.62f,-0.65f), Vector3.right * 6.8f, Vector3.forward * 6.8f, 5);
            for (int side = -1; side <= 1; side += 2)
            {
                Panel(new Vector3(side * 3.39f,0,-0.65f), Vector3.forward * 6.8f, Vector3.up * 4, 1);
                for (int j = 0; j < 4; j++)
                {
                    float z = 2.63f - j * 2.14f;
                    Beam(3.18f * side,0,z,0.27f,4,0.28f);
                    Beam(3.18f * side,0,z-0.15f,0.39f,4,0.045f);
                    Beam(2.88f * side,1.49f,z,0.14f,1.22f,0.19f,43 * side);
                    Beam(3.12f * side,-1.21f,z,0.54f,0.82f,0.5f);
                    Beam(3.11f * side,-0.8f,z,0.60f,0.07f,0.55f);
                    // 벽 쪽 등받이와 보호대. 문 바깥으로 등이 떠 보이지 않게 고정한다.
                    Beam(2.98f * side,0.35f,z,0.21f,0.71f,0.145f);
                    Panel(new Vector3(2.87f * side,0.35f,z),Vector3.forward * 0.064f, Vector3.up * 0.57f,6);
                    for (int k = -1; k <= 1; k++)
                        Beam(2.86f * side,0.35f + k * 0.187f,z,0.026f,0.015f,0.145f);
                    if (side > 0) Beam(0,1.84f,z,6.7f,0.27f,0.26f);
                }
                for (int j = 0; j < 3; j++)
                    Beam(2.82f * side,1.29f + 0.115f * j,-0.67f,0.085f,0.085f,6.66f);
                Beam(side * 2.83f,-0.74f,-0.7f,0.075f,0.07f,6.6f);
                Beam(side * 2.2f,0,-3.89f,0.23f,4,0.2f);
                Beam(1.36f * side,1.16f,-3.91f,1.38f,0.15f,0.15f);
                Panel(new Vector3(1.36f * side,1.16f,-3.825f), Vector3.right * 1.25f, Vector3.up * 0.045f, 6);
            }
            Beam(0,1.69f,2.5f,6.6f,0.09f,0.35f);
            Beam(0,-1.6f,2.67f,6.77f,0.05f,0.16f);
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
