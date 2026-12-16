using UnityEngine;

namespace Anseong.Skirmish
{
    // 좁은 창 안에 원래 촬영 구도를 그대로 담는다. XR 카메라의 렌즈와 시선은 건드리지 않는다.
    // 창을 열 때만 실제 맵과 조종석을 눈별로 넓게 그린다. 최종 배율 1에서는 바탕의 양안 화면과 겹친다.
    internal sealed class IntroWindow
    {
        static readonly int BoundsId = Shader.PropertyToID("_WindowBounds");
        static readonly int LeftId = Shader.PropertyToID("_WindowLeft"), RightId = Shader.PropertyToID("_WindowRight");
        static readonly int EyeId = Shader.PropertyToID("_EyeSplit");
        Camera source, wide;
        RenderTexture left, right;
        Material surface;
        Vector4 bounds;
        int frame = -1;
        const float End = IntroScreen.FullScale + .45f;
        bool failed, logged, beforeGrading;

        public void Prepare(Camera camera, Material mat, SkirmishSettings settings, float aspect, float elapsed)
        {
            if (failed || !camera || elapsed < -.25f || elapsed >= End ||
                IntroScreen.WorldScale(settings, aspect, 0f) >= 1f)
            {
                Close();
                return;
            }
            if (source != camera || !wide)
            {
                Close();
                source = camera;
                surface = mat;
                wide = new GameObject("Intro wide view") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
                wide.CopyFrom(source);
                wide.enabled = false;
                wide.stereoTargetEye = StereoTargetEyeMask.None;
                wide.ResetWorldToCameraMatrix();
                wide.ResetProjectionMatrix();
                wide.ResetCullingMatrix();
                wide.useOcclusionCulling = false;
                beforeGrading = source.stereoEnabled && SkirmishMapLoader.HasPost(source);
                if (!source.stereoEnabled) SkirmishMapLoader.CopyPost(source, wide);
                left = Target();
                if (source.stereoEnabled) right = Target();
                Camera.onPreCull += Draw;
            }
            // 가장자리 페더링과 창이 더 넓어지는 부분까지 여유를 둔다.
            float y = Mathf.Tan(.5f * Mathf.Deg2Rad * settings.introVideoFov);
            float tx = y * 1.14f / aspect, ty = y * 1.42f;
            wide.aspect = tx / ty;
            wide.fieldOfView = 2f * Mathf.Atan(ty) * Mathf.Rad2Deg;
            wide.transform.rotation = Quaternion.LookRotation(settings.IntroDirection);
            float zoom = IntroScreen.WorldScale(settings, aspect, elapsed);
            // XR 합성은 후처리 전이다. 이미 색이 입혀진 영상과 HDR 장면의 차이를 맞추고 본래 투영 전에 걷는다.
            float grade = beforeGrading ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.20f, IntroScreen.FullScale, elapsed)) : 0f;
            bounds = new Vector4(tx * zoom, ty * zoom, 1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(IntroScreen.FullScale,End,elapsed)), grade);
        }

        static RenderTexture Target()
        {
            var rt = new RenderTexture(1472,1024,24,RenderTextureFormat.DefaultHDR)
            {
                name = "Intro wide eye", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            if (!rt.Create())
            {
                Release(rt);
                return null;
            }
            return rt;
        }

        // 이 시점에는 머리와 양손, 보스의 자세가 모두 갱신되어 있다. 멀티패스도 두 눈을 한 번씩만 그린다.
        void Draw(Camera camera)
        {
            if (camera != source || !wide || !surface || (Application.isPlaying && frame == Time.frameCount)) return;
            frame = Time.frameCount;
            try
            {
                Vector3 center = camera.transform.position, a = center, b = center;
                if (camera.stereoEnabled)
                {
                    if (!right) right = Target();
                    a = camera.GetStereoViewMatrix(Camera.StereoscopicEye.Left).inverse.GetColumn(3);
                    b = camera.GetStereoViewMatrix(Camera.StereoscopicEye.Right).inverse.GetColumn(3);
                    // XR 시작 직후 아직 뷰 행렬이 준비되지 않았을 때에도 맵의 원점에서 그리지 않는다.
                    if ((a-center).sqrMagnitude > .25f || (b-center).sqrMagnitude > .25f)
                        a = b = center;
                }
                if (!left || (camera.stereoEnabled && !right)) throw new System.InvalidOperationException("Missing intro render target");
                wide.cullingMask = camera.cullingMask;
                wide.transform.position = a;
                wide.targetTexture = left;
                wide.Render();
                if (camera.stereoEnabled)
                {
                    wide.transform.position = b;
                    wide.targetTexture = right;
                    wide.Render();
                }
                var axis = (b - a).normalized;
                surface.SetVector(EyeId, new Vector4(axis.x,axis.y,axis.z,-Vector3.Dot(axis,(a+b)*.5f)));
                surface.SetTexture(LeftId, left);
                surface.SetTexture(RightId, camera.stereoEnabled ? right : left);
                surface.SetVector(BoundsId, bounds);
                if (!logged)
                {
                    logged = true;
                    Debug.Log($"[IntroWindow] stereo={camera.stereoEnabled} left={a} right={b} halfSize={bounds.x:F3},{bounds.y:F3}");
                }
            }
            catch (System.Exception error)
            {
                // 보조 카메라가 실패해도 기존 양안 화면은 가리지 않는다.
                failed = true;
                Debug.LogWarning("[IntroWindow] " + error);
                Close();
            }
        }

        public void Close()
        {
            if (source == null && wide == null && !left && !right) return;
            Camera.onPreCull -= Draw;
            if (surface)
            {
                surface.SetVector(BoundsId, Vector4.zero);
                surface.SetTexture(LeftId, null);
                surface.SetTexture(RightId, null);
            }
            if (wide) { wide.targetTexture = null; Release(wide.gameObject); }
            if (left) Release(left);
            if (right) Release(right);
            wide = source = null;
            left = right = null;
            surface = null;
            frame = -1;
        }

        static void Release(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
