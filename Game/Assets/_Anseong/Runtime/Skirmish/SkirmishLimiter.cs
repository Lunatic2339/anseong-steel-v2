using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 넘침 막이. 여러 소리가 겹쳐 내보내는 신호가 한계를 넘으면(2026-12-05에 잰 가장 큰 값 1.76) 스피커에서 찌그러진다.
    /// 넘는 순간 전체를 줄이고 0.25초에 걸쳐 되돌린다. 귀(AudioListener)와 같은 물체에 붙어야 전체에 걸린다.
    /// </summary>
    public class SkirmishLimiter : MonoBehaviour
    {
        [Range(0.3f, 1f), Tooltip("이 크기를 넘지 않게 한다.")] public float ceiling = 0.92f;
        float gain = 1f, release = 1f / 12000f;
        /// <summary>지금까지 가장 많이 줄인 배수(1 = 줄인 적 없음). 소리가 너무 크게 잡혔는지 볼 때 쓴다.</summary>
        public float Lowest { get; private set; } = 1f;

        void OnEnable() => release = 1f / (0.25f * Mathf.Max(8000, AudioSettings.outputSampleRate));

        void OnAudioFilterRead(float[] data, int channels)
        {
            for (int i = 0; i < data.Length; i += channels)
            {
                float peak = 0f;
                for (int c = 0; c < channels; c++) { float v = data[i + c]; if (v < 0f) v = -v; if (v > peak) peak = v; }
                if (peak * gain > ceiling) gain = ceiling / peak;
                else if (gain < 1f) { gain += release; if (gain > 1f) gain = 1f; }
                if (gain < Lowest) Lowest = gain;
                if (gain < 1f) for (int c = 0; c < channels; c++) data[i + c] *= gain;
            }
        }
    }
}
