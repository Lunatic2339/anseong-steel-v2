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
    }
}
