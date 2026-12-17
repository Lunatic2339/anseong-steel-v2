using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Anseong.Skirmish
{
    // 구경하는 사람이 보는 PC 창. 헤드셋 한쪽 눈을 창 모양으로 잘라 보이면 위아래가 잘려 시야가 좁다.
    // 전투 동안에는 조종사의 머리 자리에서 넓은 시야로 한 번 더 그려 창을 채운다(2026-12-17 선우).
    // 헤드셋에 보이는 화면은 건드리지 않는다. 그리지 못하면 원래 화면(한쪽 눈)이 그대로 보인다.
    // F3: 넓은 화면과 원래 화면을 바꾼다. 실행 인자 -narrowMonitor: 원래 화면으로 시작한다(F3으로 켠다).
    // -monitorFov 90: 세로 시야(도). 90이면 16:10 창에서 가로 약 116도로, 에디터에서 찍는 영상과 같은 넓이다.
    public sealed class FoundryMonitor : MonoBehaviour
    {
        Camera source, wide;
        RenderTexture target;
        Quaternion aim;
        float fov = 90f, last;
        int drawn = -1;
        bool shown = true, ready, failed, forced, logged;

        public Texture Picture => ready ? target : null;

        // force: 헤드셋 없이 찍어 볼 때(에디터 촬영). 게임에서는 두 눈으로 그리는 카메라에만 붙는다.
        public static FoundryMonitor Open(Camera eye, bool force = false)
        {
            var args = Environment.GetCommandLineArgs();
            if (!eye || (!force && (Application.isBatchMode || !eye.stereoEnabled))) return null;
            var monitor = new GameObject("Foundry monitor") { hideFlags = HideFlags.HideAndDontSave }
                .AddComponent<FoundryMonitor>();
            monitor.source = eye;
            monitor.forced = force;
            monitor.useGUILayout = false;
            monitor.shown = force || Array.IndexOf(args, "-narrowMonitor") < 0;
            int at = Array.IndexOf(args, "-monitorFov");
            if (at >= 0 && at + 1 < args.Length &&
                float.TryParse(args[at + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float asked))
                monitor.fov = Mathf.Clamp(asked, 50f, 110f);
            if (!force) Camera.onPreCull += monitor.Draw;
            return monitor;
        }

        public void Close()
        {
            if (!this) return;
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null || !keys.f3Key.wasPressedThisFrame) return;
            shown = !shown;
            ready = false;
            Debug.Log("[Monitor] " + (shown ? "wide" : "eye"));
        }

        // 멀티패스는 눈마다 한 번씩 부른다. 한 프레임에 한 번, 그것도 두 프레임에 한 번만 그린다:
        // 구경하는 화면은 헤드셋의 절반 빠르기면 충분하고, 헤드셋이 쓸 시간을 덜 뺏는다.
        void Draw(Camera camera)
        {
            if (camera != source || !shown || failed || drawn == Time.frameCount) return;
            drawn = Time.frameCount;
            if (ready && (drawn & 1) != 0) return;
            Render();
        }

        public bool Render()
        {
            try
            {
                if (!source) return false;
                int h = forced ? 900 : Mathf.Clamp(Screen.height, 540, 900);
                int w = forced ? 1440 : Mathf.Max(2, Mathf.RoundToInt(h * (float)Screen.width / Mathf.Max(1, Screen.height)) & ~1);
                if (!target || target.width != w || target.height != h)
                {
                    Release();
                    // 창에는 글자 그리는 길(OnGUI)로 올린다: 색이 맞게 sRGB로 둔다.
                    target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                    {
                        name = "Foundry monitor", hideFlags = HideFlags.HideAndDontSave,
                        wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                    };
                    if (!target.Create()) throw new InvalidOperationException("Missing monitor render target");
                    ready = false;
                }
                var head = source.transform;
                if (!wide)
                {
                    wide = new GameObject("Foundry monitor view") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
                    wide.CopyFrom(source);
                    wide.enabled = false;
                    wide.stereoTargetEye = StereoTargetEyeMask.None;
                    wide.ResetWorldToCameraMatrix();
                    wide.ResetProjectionMatrix();
                    wide.ResetCullingMatrix();
                    wide.useOcclusionCulling = false;
                    // 헤드셋 화면과 같은 색 보정을 건다.
                    SkirmishMapLoader.CopyPost(source, wide);
                    aim = head.rotation;
                    last = Time.unscaledTime;
                }
                // 머리의 잔떨림은 구경하는 화면에서 어지럽다: 보는 방향만 조금 늦게 따라간다. 자리는 머리 그대로.
                float dt = Mathf.Clamp(Time.unscaledTime - last, 0f, .1f);
                last = Time.unscaledTime;
                aim = forced ? head.rotation : Quaternion.Slerp(aim, head.rotation, 1f - Mathf.Exp(-16f * dt));
                wide.transform.SetPositionAndRotation(head.position, aim);
                wide.cullingMask = source.cullingMask;
                wide.aspect = (float)w / h;
                wide.fieldOfView = fov;
                wide.targetTexture = target;
                wide.Render();
                ready = true;
                if (!logged)
                {
                    logged = true;
                    Debug.Log($"[Monitor] wide view {w}x{h} fov={fov:F0} post={SkirmishMapLoader.HasPost(wide)}");
                }
                return true;
            }
            catch (Exception error)
            {
                // 못 그리면 원래 화면이 그대로 보이게 물러난다.
                failed = true;
                ready = false;
                Debug.LogWarning("[Monitor] " + error);
                return false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !shown || !ready || failed || !target) return;
            GUI.depth = 1000;   // 다른 글자(운영자 안내 줄)보다 뒤에 깔린다
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), target, ScaleMode.StretchToFill, false);
        }

        void Release()
        {
            if (!target) return;
            if (wide) wide.targetTexture = null;
            target.Release();
            if (Application.isPlaying) Destroy(target); else DestroyImmediate(target);
            target = null;
        }

        void OnDestroy()
        {
            Camera.onPreCull -= Draw;
            Release();
            if (!wide) return;
            if (Application.isPlaying) Destroy(wide.gameObject); else DestroyImmediate(wide.gameObject);
        }
    }
}
