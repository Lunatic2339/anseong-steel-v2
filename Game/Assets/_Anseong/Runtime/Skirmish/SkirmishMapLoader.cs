using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 교전 장면 위에 맵 장면을 겹쳐 불러온다. 맵은 맵 장면 하나에만 있고 교전 장면에는 복사하지 않는다(맵을 고치면 바로 반영).
    /// 맵 장면의 검토용 물건(검토 카메라, 경로선, 이름표 등)은 끄고, 안개·하늘·주변광이 맵의 것이 되도록 맵을 활성 장면으로 둔다.
    /// </summary>
    public class SkirmishMapLoader : MonoBehaviour
    {
        [SerializeField, Tooltip("겹쳐 불러올 맵 장면(Assets/…​.unity).")] string scenePath;
        [SerializeField, Tooltip("이 글자로 시작하는 맵 장면의 최상위 물건은 끈다(검토용).")] string[] hideRoots = new string[0];

        public bool Loaded { get; private set; }

        public void Bind(string path, string[] hidden)
        {
            scenePath = path; hideRoots = hidden;
        }

        IEnumerator Start()
        {
            var scene = SceneManager.GetSceneByPath(scenePath);
            if (!scene.isLoaded)
            {
#if UNITY_EDITOR
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
                yield return SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
#endif
                scene = SceneManager.GetSceneByPath(scenePath);
            }
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogError($"[SkirmishMapLoader] 맵 장면을 불러오지 못했습니다: {scenePath}", this);
                yield break;
            }
            Prepare(scene, hideRoots);
            SceneManager.SetActiveScene(scene);
            FixParticleCurves(scene);
            ApplyPost(scene);
            Loaded = true;
        }

        /// <summary>맵 장면에서 검토용 물건과 카메라·소리 듣는 귀를 끈다. 에디터에서 화면을 찍을 때도 쓴다.</summary>
        public static void Prepare(Scene scene, string[] hidden)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                bool hide = false;
                for (int i = 0; hidden != null && i < hidden.Length; i++)
                    if (root.name.StartsWith(hidden[i])) hide = true;
                if (hide) { root.SetActive(false); continue; }
                foreach (var camera in root.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                foreach (var listener in root.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            }
        }

        /// <summary>
        /// 맵의 연기·불 입자 가운데 속도 곡선의 방식이 축마다 다른 것을 맞춘다.
        /// 그대로 두면 Unity가 프레임마다 "Particle Velocity curves must all be in the same mode" 오류를 낸다(한 판에 십만 번 넘게. 2026-12-02 기록에서 확인).
        /// 모양은 바꾸지 않는다: 값이 하나뿐인 축을 같은 값의 범위로 바꿀 뿐이다.
        /// </summary>
        static void FixParticleCurves(UnityEngine.SceneManagement.Scene scene)
        {
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var v = ps.velocityOverLifetime;
                    var mode = v.x.mode;
                    if (v.y.mode == mode && v.z.mode == mode) continue;
                    // 곡선을 쓰는 축이 있으면(맵의 불: x와 z는 곡선, y는 값 하나) 값 하나인 축을 같은 값의 평평한 곡선으로 바꾼다.
                    // 없으면 가장 넓은 방식(두 값 사이)으로 맞춘다.
                    bool curves = IsCurve(v.x) || IsCurve(v.y) || IsCurve(v.z);
                    if (curves)
                    {
                        if (v.x.mode == ParticleSystemCurveMode.TwoCurves || v.y.mode == ParticleSystemCurveMode.TwoCurves || v.z.mode == ParticleSystemCurveMode.TwoCurves) continue;
                        v.x = Flat(v.x); v.y = Flat(v.y); v.z = Flat(v.z);
                    }
                    else { v.x = Range(v.x); v.y = Range(v.y); v.z = Range(v.z); }
                    count++;
                }
            if (count > 0) Debug.Log($"[Map] 입자 속도 곡선의 방식을 맞춤: {count}개");
        }

        static bool IsCurve(ParticleSystem.MinMaxCurve c) => c.mode == ParticleSystemCurveMode.Curve || c.mode == ParticleSystemCurveMode.TwoCurves;
        static ParticleSystem.MinMaxCurve Flat(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.Curve ? c
            : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, c.mode == ParticleSystemCurveMode.TwoConstants ? (c.constantMin + c.constantMax) * 0.5f : c.constant));
        static ParticleSystem.MinMaxCurve Range(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.TwoConstants ? c : new ParticleSystem.MinMaxCurve(c.constant, c.constant);

        /// <summary>
        /// 맵의 후처리(색 보정, 빛 번짐, 구석의 그늘)를 게임 카메라에 붙인다.
        /// 맵에는 전체에 걸리는 후처리 설정이 있는데, 그것을 받는 부품(PostProcessLayer)은 맵의 검토 카메라에만 있었다.
        /// 게임 카메라에는 없어서 실제 게임 화면은 후처리 없이 밋밋하게 나왔다(에디터에서 찍은 사진에만 걸려 있었다. 2026-12-02 실제 화면에서 확인).
        /// 후처리 묶음이 없는 프로젝트(v2)에서도 돌도록 이름으로 찾아 쓴다.
        /// 헤드셋에서는 그리는 시간과 모양을 확인하지 못했으므로 실행 인자 -vrPost를 줄 때만 켠다.
        /// </summary>
        static void ApplyPost(Scene scene)
        {
            var layerType = System.Type.GetType("UnityEngine.Rendering.PostProcessing.PostProcessLayer, Unity.Postprocessing.Runtime");
            if (layerType == null) return;
            bool vr = UnityEngine.XR.XRSettings.enabled;
            if (vr && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-vrPost") < 0) return;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-noPost") >= 0) return;
            Component from = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentsInChildren(layerType, true);
                if (found.Length > 0) { from = found[0]; break; }
            }
            if (from == null) return;
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var resources = layerType.GetField("m_Resources", Any)?.GetValue(from);
            if (resources == null) return;
            int count = 0;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.targetTexture != null || camera.gameObject.scene == scene || camera.GetComponent(layerType) != null) continue;
                var layer = camera.gameObject.AddComponent(layerType);
                foreach (var name in new[] { "volumeLayer", "antialiasingMode", "stopNaNPropagation", "finalBlitToCameraTarget", "fog" })
                {
                    var field = layerType.GetField(name, Any);
                    if (field != null) field.SetValue(layer, field.GetValue(from));
                }
                layerType.GetField("volumeTrigger", Any)?.SetValue(layer, camera.transform);
                layerType.GetMethod("Init", Any)?.Invoke(layer, new[] { resources });
                camera.allowHDR = true;
                count++;
            }
            Debug.Log($"[Map] 후처리를 게임 카메라에 붙임: {count}대{(vr ? " (헤드셋)" : "")}");
        }
    }
}
