using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 타격 멈춤: 부딪힌 순간 화면 전체가 아주 잠깐 선다(규칙의 시간도 같이 선다. 혼자 하는 판에서만 쓴다).
    /// 손과 머리는 계속 따라온다. 내 검이 들어갔을 때의 멈춤은 규칙이 따로 한다(보스와 오른팔만 선다).
    /// </summary>
    public class SkirmishHitStop : MonoBehaviour
    {
        static SkirmishHitStop runner;
        float until;
        bool holding;
        const float Slow = 0.03f;

        public static bool Holding => runner != null && runner.holding;

        public static void Hold(float seconds)
        {
            if (!Application.isPlaying || seconds <= 0f) return;
            if (runner == null)
            {
                var go = new GameObject("Hit stop") { hideFlags = HideFlags.HideAndDontSave };
                runner = go.AddComponent<SkirmishHitStop>();
            }
            // 다른 것이 시간을 바꿔 놓았으면(멈춤 화면 등) 건드리지 않는다.
            if (!runner.holding && !Mathf.Approximately(Time.timeScale, 1f)) return;
            runner.until = Mathf.Max(runner.until, Time.unscaledTime + Mathf.Min(seconds, 0.2f));
            runner.holding = true;
            Time.timeScale = Slow;
        }

        void Update()
        {
            if (holding && Time.unscaledTime >= until) Release();
        }

        void Release()
        {
            if (!holding) return;
            holding = false;
            if (Mathf.Approximately(Time.timeScale, Slow)) Time.timeScale = 1f;
        }

        void OnDisable() => Release();
        void OnDestroy() { Release(); if (runner == this) runner = null; }
    }
}
