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

        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        static System.Type LayerType => System.Type.GetType("UnityEngine.Rendering.PostProcessing.PostProcessLayer, Unity.Postprocessing.Runtime");

        /// <summary>
        /// 맵의 후처리(색 보정, 빛 번짐, 구석의 그늘)를 게임 카메라에 붙인다.
        /// 맵에는 전체에 걸리는 후처리 설정이 있는데, 그것을 받는 부품(PostProcessLayer)은 맵의 검토 카메라에만 있었다.
        /// 게임 카메라에는 없어서 실제 게임 화면은 후처리 없이 밋밋하게 나왔다(에디터에서 찍은 사진에만 걸려 있었다. 2026-12-02 실제 화면에서 확인).
        /// 후처리 묶음이 없는 프로젝트(v2)에서도 돌도록 이름으로 찾아 쓴다.
        /// 헤드셋에서도 켠다(2026-12-14 선우: 등장 영상과 빛을 맞춘다. 영상은 이 색 보정이 걸린 사진에서 만들었다). 헤드셋에서는 구석의 그늘(AO)만 뺀다
        /// (두 눈 화면에서 그리는 시간과 모양을 확인하지 못했다. -vrAO를 주면 켠다). 실행 인자 -noPost는 후처리를 모두 끈다.
        /// </summary>
        static void ApplyPost(Scene scene)
        {
            var layerType = LayerType;
            if (layerType == null) return;
            bool vr = UnityEngine.XR.XRSettings.enabled;
            var args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-noPost") >= 0) return;
            Component from = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentsInChildren(layerType, true);
                if (found.Length > 0) { from = found[0]; break; }
            }
            if (from == null) return;
            if (vr && System.Array.IndexOf(args, "-vrAO") < 0) TurnOffAO(scene);
            int count = 0;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.targetTexture != null || camera.gameObject.scene == scene || camera.GetComponent(layerType) != null) continue;
                if (CopyPost(from, camera)) count++;
            }
            Debug.Log($"[Map] 후처리를 게임 카메라에 붙임: {count}대{(vr ? " (헤드셋, 구석의 그늘 뺌)" : "")}");
        }

        internal static bool HasPost(Camera camera) =>
            LayerType is System.Type type && camera.GetComponent(type) is Behaviour layer && layer.enabled;

        /// <summary>
        /// 카메라 like에 붙은 후처리를 카메라 to에도 붙인다(이미 있으면 그대로). like에 없으면 아무것도 하지 않는다.
        /// 등장 영상에서 게임으로 넘길 때 그리는 그림이 헤드셋 화면과 같은 색이 되게 한다(IntroScreen).
        /// </summary>
        public static void CopyPost(Camera like, Camera to)
        {
            var layerType = LayerType;
            if (layerType == null || like == null || to == null || to.GetComponent(layerType) != null) return;
            var from = like.GetComponent(layerType);
            if (from == null || !((Behaviour)from).enabled) return;
            CopyPost(from, to);
        }

        static bool CopyPost(Component from, Camera camera)
        {
            var layerType = LayerType;
            var resources = layerType.GetField("m_Resources", Any)?.GetValue(from);
            if (resources == null) return false;
            var layer = camera.gameObject.AddComponent(layerType);
            foreach (var name in new[] { "volumeLayer", "antialiasingMode", "stopNaNPropagation", "finalBlitToCameraTarget", "fog" })
            {
                var field = layerType.GetField(name, Any);
                if (field != null) field.SetValue(layer, field.GetValue(from));
            }
            layerType.GetField("volumeTrigger", Any)?.SetValue(layer, camera.transform);
            layerType.GetMethod("Init", Any)?.Invoke(layer, new[] { resources });
            camera.allowHDR = true;
            return true;
        }

        /// <summary>맵의 후처리 묶음에서 구석의 그늘(AmbientOcclusion)을 끈다(이 판의 사본만 바뀐다).</summary>
        static void TurnOffAO(Scene scene)
        {
            var volumeType = System.Type.GetType("UnityEngine.Rendering.PostProcessing.PostProcessVolume, Unity.Postprocessing.Runtime");
            if (volumeType == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var volume in root.GetComponentsInChildren(volumeType, true))
                {
                    // profile을 읽으면 이 볼륨만의 사본이 생긴다(자산 파일은 바뀌지 않는다).
                    var profile = volumeType.GetProperty("profile", Any)?.GetValue(volume);
                    if (profile == null) continue;
                    if (!(profile.GetType().GetField("settings", Any)?.GetValue(profile) is System.Collections.IList settings)) continue;
                    foreach (var effect in settings)
                        if (effect != null && effect.GetType().Name == "AmbientOcclusion")
                            effect.GetType().GetField("active", Any)?.SetValue(effect, false);
                }
        }
    }
}
