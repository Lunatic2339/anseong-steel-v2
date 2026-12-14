using System;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>P1 카메라가 로봇의 걸음과 충격에 반응하는 정도. 전부 사람 크기(m)다. 멀미가 나면 줄이거나 끈다.</summary>
    [Serializable]
    public class CameraFeelSettings
    {
        [Tooltip("걸음마다 카메라가 살짝 내려앉는다(위아래만, 회전 없음).")]
        public bool steps = true;
        [Min(1f), Tooltip("한 걸음의 거리(m). 35m 로봇이 10m/s로 달리면 9m에 한 걸음 = 1초에 약 한 걸음.")]
        public float stepLength = 9f;
        [Range(0f, 0.08f), Tooltip("발을 디딜 때 내려앉는 깊이(m).")]
        public float stepDip = 0.04f;
        [Range(0.02f, 0.2f), Tooltip("발을 디딘 뒤 가장 깊이 내려앉는 시점(초). 짧을수록 쿵 하고 떨어진다. 그 뒤로 천천히 돌아온다.")]
        public float stepPeak = 0.06f;
        [Min(0.1f), Tooltip("이 속도(m/s)에서 걸음 반응이 전부 나온다. 느리면 그만큼 약하다.")]
        public float fullSpeed = 10f;

        [Tooltip("맞거나 막았을 때 카메라가 짧게 밀렸다 돌아온다(회전 없음).")]
        public bool impacts = true;
        [Range(0f, 0.2f), Tooltip("맞았을 때 밀리는 거리(m).")]
        public float hitPush = 0.08f;
        [Range(0f, 0.2f), Tooltip("막았을 때 밀리는 거리(m).")]
        public float blockPush = 0.03f;
        [Range(0.01f, 0.2f), Tooltip("가장 많이 밀리는 시점(초). 그 뒤로 서서히 돌아온다(약 6배 시간 뒤 거의 0).")]
        public float impactPeak = 0.04f;
        [Range(0f, 0.3f), Tooltip("걸음과 충격을 합친 최대 이동(m).")]
        public float maxOffset = 0.12f;

        [Tooltip("큰 충격에 조종석이 잠깐 떨린다(위치만, 회전 없음). 헤드셋에서는 눈이 아니라 조종석 틀이 떨린다.")]
        public bool shakes = true;
        [Range(0f, 0.06f), Tooltip("가장 센 충격(대검에 맞음)에서 떨리는 폭(m). 약한 충격은 이보다 작다.")]
        public float shakeSize = 0.03f;
        [Range(8f, 40f), Tooltip("떨림의 빠르기(1초에 몇 번). 낮을수록 무겁게 출렁이고, 높을수록 잘게 떤다.")]
        public float shakeRate = 11f;
        [Range(0f, 0.1f), Tooltip("바깥의 큰 것이 땅을 칠 때(보스의 발, 땅을 친 대검, 쓰러짐) 조종석이 내려앉는 깊이(m).")]
        public float thudDip = 0.05f;
    }

    /// <summary>
    /// 로봇 위치와 충격으로 카메라 추가 이동을 계산한다(Unity 장면과 무관한 계산만).
    /// 위치만 움직이고 회전은 절대 넣지 않는다: 헤드셋에서 고개를 강제로 돌리면 멀미가 난다.
    /// </summary>
    public class MechCameraFeel
    {
        Vector3 last, pushDirection;
        bool hasLast;
        float travelled, weight, pushSize, pushAge = float.MaxValue, stepAge = float.MaxValue, stepStrength;
        float shakeStrength, shakeSeconds, shakeAge = float.MaxValue, shakeClock, thudStrength, thudAge = float.MaxValue;
        bool wasMoving;
        Vector3 lastVelocity, inertia;
        float stopWeight;

        /// <summary>눈 위치에 더할 값(m, 월드).</summary>
        public Vector3 Offset { get; private set; }
        /// <summary>이번 Tick에서 발을 디뎠다(발소리·진동용).</summary>
        public bool Stepped { get; private set; }
        /// <summary>걸음 반응의 세기(0 = 서 있음, 1 = 전속력).</summary>
        public float StepWeight => weight;
        /// <summary>지금까지 디딘 발의 수. 발소리가 조종석이 내려앉는 순간과 같은 때에 나도록 소리 쪽이 이것을 본다.</summary>
        public int Steps { get; private set; }
        /// <summary>마지막으로 디딘 발의 세기(0~1).</summary>
        public float LastStepStrength => stepStrength;
        /// <summary>서 있다가 걷기 시작한 횟수(출발할 때 나는 기계 소리용).</summary>
        public int Starts { get; private set; }

        public void Reset()
        {
            hasLast = false;
            travelled = weight = 0f;
            pushAge = stepAge = shakeAge = thudAge = float.MaxValue;
            wasMoving = false;
            lastVelocity = inertia = Vector3.zero;
            stopWeight = 0f;
            Offset = Vector3.zero;
            Stepped = false;
        }

        /// <param name="direction">밀리는 방향(월드). 수평 성분만 쓴다.</param>
        public void Impact(Vector3 direction, float size)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f || size <= 0f) return;
            pushDirection = direction.normalized;
            pushSize = size;
            pushAge = 0f;
        }

        /// <summary>
        /// 떨림: strength(0~1)만큼의 폭으로 seconds 동안 잦아든다. 이미 떨리고 있으면 남은 것과 새것 가운데 큰 쪽을 쓴다(쌓이지 않는다).
        /// </summary>
        public void Shake(float strength, float seconds)
        {
            strength = Mathf.Clamp01(strength);
            if (strength <= 0f || seconds <= 0f) return;
            if (strength < ShakeNow) return;
            shakeStrength = strength;
            shakeSeconds = seconds;
            shakeAge = 0f;
        }

        /// <summary>지금 남아 있는 떨림의 세기(0~1).</summary>
        public float ShakeNow
        {
            get
            {
                if (shakeAge >= shakeSeconds) return 0f;
                float left = 1f - shakeAge / shakeSeconds;
                return shakeStrength * left * left;
            }
        }

        /// <summary>바깥에서 큰 것이 땅을 쳤다: 걸음처럼 한 번 툭 내려앉는다(발소리·걸음 수는 건드리지 않는다).</summary>
        public void Thud(float strength)
        {
            strength = Mathf.Clamp01(strength);
            if (strength <= 0f) return;
            // 아직 내려앉는 중이면 더 센 쪽만 받는다.
            if (thudAge < 0.3f && strength < thudStrength) return;
            thudStrength = strength;
            thudAge = 0f;
        }

        void Foot(float strength)
        {
            Stepped = true;
            Steps++;
            stepStrength = Mathf.Clamp01(strength);
            stepAge = 0f;
        }

        public void Tick(Vector3 mech, float dt, CameraFeelSettings s, bool sliding = false, bool headset = false)
        {
            Stepped = false;
            if (dt <= 0f) return;
            float moved = 0f;
            Vector3 velocity = Vector3.zero;
            if (hasLast)
            {
                var delta = mech - last;
                delta.y = 0f;
                moved = delta.magnitude;
                // 재시작처럼 순간 이동한 것은 걸음으로 치지 않는다.
                if (moved > s.fullSpeed * 3f * dt + 1f)
                {
                    moved = 0f;
                    wasMoving = false;
                    lastVelocity = inertia = Vector3.zero;
                }
                else if (!sliding) velocity = delta / dt;
            }
            last = mech;
            hasLast = true;

            // 가속할 때 뒤로, 제동할 때 앞으로 눌린다. 스틱을 놓으면 잔동작 없이 복귀한다.
            if (headset && s.steps && !sliding)
            {
                var force = Vector3.ClampMagnitude((lastVelocity - velocity) / dt, 12f);
                inertia = Vector3.Lerp(inertia, force * 0.0012f, 1f - Mathf.Exp(-dt * 7f));
            }
            else inertia = Vector3.zero;
            lastVelocity = velocity;
            if (sliding) { moved = 0f; wasMoving = false; travelled = 0f; }
            float target = s.steps ? Mathf.Clamp01(moved / dt / s.fullSpeed) : 0f;
            weight = Mathf.MoveTowards(weight, target, 4f * dt);
            // 무거운 걸음: 출발하면 곧(0.4걸음 뒤) 첫발을 디디고, 그 뒤로 한 걸음 거리마다 디딘다. 멈추면 마지막 발을 한 번 더 디딘다.
            bool moving = s.steps && moved / dt > 0.1f * s.fullSpeed;
            if (moving && !wasMoving) { travelled = s.stepLength * 0.6f; Starts++; stopWeight = 0f; }
            if (moving) stopWeight = Mathf.Max(stopWeight, weight);
            travelled += moved;
            if (moving && travelled >= s.stepLength) { travelled -= s.stepLength; Foot(Mathf.Max(weight, 0.35f)); }
            else if (!moving && wasMoving && s.steps && (travelled > s.stepLength * 0.25f || stopWeight > 0.45f && stepAge >= 0.32f))
            { travelled = 0f; Foot(Mathf.Clamp(stopWeight, 0.45f, 0.8f)); }
            wasMoving = moving;
            // 디딘 직후 툭 내려앉고(stepPeak초에 가장 깊다) 천천히 돌아온다. 위아래로 부드럽게 출렁이는 것이 아니라 발마다 한 번씩 떨어진다.
            float dip = 0f;
            if (s.steps && stepAge < s.stepPeak * 16f)
            {
                stepAge += dt;
                float k = stepAge / s.stepPeak;
                dip = s.stepDip * stepStrength * k * Mathf.Exp(1f - k);
            }

            var push = Vector3.zero;
            float peak = headset ? Mathf.Max(0.085f, s.impactPeak) : s.impactPeak;
            if (s.impacts && pushAge < peak * 12f)
            {
                pushAge += dt;
                float k = pushAge / peak;
                push = pushDirection * (pushSize * k * Mathf.Exp(1f - k));
            }
            // 바깥의 충격에 내려앉기: 걸음보다 조금 느리게 떨어지고 느리게 돌아온다.
            if (s.steps && thudAge < s.stepPeak * 24f)
            {
                thudAge += dt;
                float k = thudAge / (s.stepPeak * 1.5f);
                dip += s.thudDip * thudStrength * k * Mathf.Exp(1f - k);
            }

            // 떨림: 서로 다른 빠르기의 흔들림 셋을 겹쳐 규칙적으로 보이지 않게 한다. 위아래가 가장 크고 앞뒤가 가장 작다.
            var shake = Vector3.zero;
            if (s.shakes && shakeAge < shakeSeconds)
            {
                shakeAge += dt;
                shakeClock += dt;
                float a = s.shakeSize * ShakeNow * (headset ? 0.35f : 1f);
                float w = shakeClock * (headset ? Mathf.Min(11f, s.shakeRate) : s.shakeRate) * 2f * Mathf.PI;
                shake = new Vector3(Mathf.Sin(w * 1.31f + 1.7f) * 0.7f, Mathf.Sin(w), Mathf.Sin(w * 0.83f + 0.6f) * 0.4f) * a;
            }
            float limit = headset ? Mathf.Min(0.055f, s.maxOffset) : s.maxOffset;
            Offset = Vector3.ClampMagnitude(inertia + push + shake + Vector3.down * dip, limit);
        }
    }
}
