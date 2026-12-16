using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 주먹(또는 손에 든 검)이 적의 몸에 닿았는지(순수). 물리는 쓰지 않는다.
    /// 치는 쪽은 주먹에서 팔이 뻗은 방향으로 reach만큼 나간 선분, 맞는 쪽은 적의 몸통 캡슐이다.
    /// </summary>
    public static class PunchContact
    {
        /// <summary>손을 거두는 방향만 빼고 가로·세로·앞쪽 이동을 센다. 추적이 튄 프레임은 버린다.</summary>
        public static bool TrySwordSpeed(Vector3 velocity, Vector3 ahead, float dt, out float speed)
        {
            speed = 0f;
            if (dt <= 0f || dt > 0.1f || !SkirmishMath.Finite(velocity) || velocity.sqrMagnitude > 144f) return false;
            float retreat = Mathf.Min(0f, Vector3.Dot(velocity, ahead));
            speed = (velocity - ahead * retreat).magnitude;
            return true;
        }

        /// <summary>두 프레임 사이에 표시된 검이 몸통을 통째로 지나친 경우도 검사한다. 양 끝은 몸통 기준 좌표다.</summary>
        public static bool SweptBlade(Vector3 oldGrip, Vector3 oldTip, Vector3 grip, Vector3 tip, Vector3 height, float radius)
        {
            float moved = Mathf.Max(Vector3.Distance(oldGrip, grip), Vector3.Distance(oldTip, tip));
            int steps = Mathf.Clamp(Mathf.CeilToInt(moved / Mathf.Max(radius, 0.01f)), 1, 12);
            for (int i = 1; i < steps; i++)
            {
                float t = (float)i / steps;
                if (Distance(Vector3.Lerp(oldGrip, grip, t), Vector3.Lerp(oldTip, tip, t), Vector3.zero, height, out _) <= radius)
                    return true;
            }
            return false;
        }

        /// <param name="fist">주먹 자리(월드).</param>
        /// <param name="direction">주먹 정면(검이 뻗는 방향). 길이는 상관없다.</param>
        /// <param name="reach">주먹 앞으로 더 닿는 길이(m). 검 길이 또는 주먹의 여유.</param>
        /// <param name="a">적 몸통 캡슐의 아래 끝.</param>
        /// <param name="b">적 몸통 캡슐의 위 끝.</param>
        /// <param name="radius">캡슐 반지름.</param>
        /// <param name="point">치는 선분 위에서 몸통에 가장 가까운 자리.</param>
        public static bool Touches(Vector3 fist, Vector3 direction, float reach, Vector3 a, Vector3 b, float radius, out Vector3 point)
        {
            point = fist;
            if (!SkirmishMath.Finite(fist) || !SkirmishMath.Finite(direction)) return false;
            var tip = fist + (direction.sqrMagnitude > 1e-8f ? direction.normalized * Mathf.Max(0f, reach) : Vector3.zero);
            return Distance(fist, tip, a, b, out point) <= radius;
        }

        /// <summary>두 선분 사이의 가장 짧은 거리. onFirst는 첫 선분 위의 가장 가까운 점.</summary>
        public static float Distance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 onFirst)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-8f && e <= 1e-8f) { s = t = 0f; }
            else if (a <= 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float bb = Vector3.Dot(d1, d2), denom = a * e - bb * bb;
                    s = denom > 1e-8f ? Mathf.Clamp01((bb * f - c * e) / denom) : 0f;
                    t = (bb * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((bb - c) / a); }
                }
            }
            onFirst = p1 + d1 * s;
            return Vector3.Distance(onFirst, p2 + d2 * t);
        }
    }

    public enum SwingEvent : byte
    {
        None,
        /// <summary>휘두르기 시작(아직 안 닿음).</summary>
        Started,
        /// <summary>휘두르는 중에 닿음. 한 대로 친다.</summary>
        Hit,
        /// <summary>닿지 않고 휘두르기가 끝남.</summary>
        Missed,
    }

    /// <summary>1인 VR 1막. 손의 순변위로 한 동작을 구분하고 표시된 검이 몸통을 지날 때 반격한다.</summary>
    public sealed class FoundrySlash
    {
        const float Travel = .20f, MinSpeed = .85f;
        Vector3 displacement;
        float elapsed, rest, waiting, contact;
        int samples;
        bool armed, spent;

        public void Reset()
        {
            displacement = default;
            elapsed = rest = waiting = contact = 0f;
            samples = 0;
            armed = spent = false;
        }

        public void ChangeWindow()
        {
            if(!spent)Reset();
        }

        public bool Tick(bool held, Vector3 delta, Vector3 ahead, float dt, bool crossing, bool assist=true)
        {
            if (!held || dt <= 0f || !PunchContact.TrySwordSpeed(delta / dt, ahead, dt, out float speed))
            {
                Reset();
                return false;
            }
            // 뒤로 거두는 프레임은 유효 속도가 0이어도 앞서 뻗은 거리를 취소한다.
            if (Vector3.Dot(displacement, delta) < -.5f * displacement.magnitude * delta.magnitude)
                Reset();
            // 빠른 동작은 20cm가 되기 직전에 이미 장갑을 지나칠 수 있다.
            // 같은 동작 안에서만 잠깐 기억하고 반격 구간을 넘겨 쓰지 않는다.
            if (!assist)
            {
                contact = crossing && speed >= .3f ? .08f : contact - dt;
                crossing = contact > 0;
            }
            if (speed < .3f)
            {
                if (samples > 0) displacement += delta;
                rest += dt;
                if (rest >= .07f) Reset();
                return false;
            }
            rest = 0f;
            if (spent) return false;
            if (elapsed >= .55f) Reset();
            displacement += delta;
            elapsed += dt;
            samples++;
            float travel = (displacement - ahead * Mathf.Min(0f, Vector3.Dot(displacement, ahead))).magnitude;
            if (!armed)
            {
                if (samples < 3 || elapsed < .05f || travel < Travel || speed < MinSpeed) return false;
                armed = true;
            }
            else waiting += dt;

            // 팔 길이와 보정에 따라 모델이 짧게 보일 수 있다. 반격 범위 안에서만
            // 접촉을 우선하고, 6cm 더 진행하거나 감속하면 동작 자체도 받아 준다.
            if (!crossing && (!assist || (travel < Travel + .06f && speed >= MinSpeed && waiting < .08f))) return false;
            spent = true;
            return true;
        }
    }

    /// <summary>왼손 방어를 풀며 내리거나 옆으로 옮긴 동작과, 새로 앞으로 뻗은 펀치를 구분한다.</summary>
    public sealed class LeftPunchGate
    {
        float rest, travel;
        bool ready;

        public void Reset() { ready = false; rest = travel = 0f; }

        public bool Tick(bool free, Vector3 delta, Vector3 forward, float dt, float speed, bool countApproach = false)
        {
            // 추적이 끊겼다가 돌아온 프레임의 위치 차이를 펀치로 쓰지 않는다.
            if (!free || dt <= 0f || dt > 0.1f || delta.sqrMagnitude > 144f * dt * dt)
            {
                Reset();
                return false;
            }
            float advance = Vector3.Dot(delta, forward);
            if (advance < speed * PunchSwing.EndRatio * dt)
            {
                travel = 0f;
                rest += dt;
                if (rest >= 0.05f) ready = true;
                return false;
            }
            rest = 0f;
            if (advance < delta.magnitude * (countApproach ? .53f : .65f)) { travel = 0f; return false; }
            // 1인 VR은 가속 중의 거리도 포함한다. 실제 타격 속도는 Swing에서 다시 확인한다.
            if (ready && (countApproach || advance >= speed * dt)) travel += advance;
            return travel >= 0.08f;
        }
    }

    /// <summary>
    /// 한 손의 휘두르기 한 번의 흐름(순수). 공격 가능한 상태로 손이 빠르게 앞으로 나가면 시작하고,
    /// 그 사이에 닿으면 Hit, 닿지 못한 채 손이 느려지거나 시간이 지나면 Missed. 한 번 휘둘러 한 번만 친다.
    /// </summary>
    public class PunchSwing
    {
        /// <summary>손이 시작 속도의 이 비율 아래로 느려지면 휘두르기가 끝난 것으로 본다.</summary>
        public const float EndRatio = 0.35f;

        bool swinging, landed;
        float elapsed;

        public bool Swinging => swinging;

        public void Reset() { swinging = landed = false; elapsed = 0f; }

        /// <param name="held">이 손이 공격할 수 있는 상태다.</param>
        /// <param name="forwardSpeed">손이 앞으로 나가는 속도(m/s).</param>
        /// <param name="startSpeed">이 속도를 넘으면 휘두르기 시작.</param>
        /// <param name="touching">지금 주먹이나 검이 적에게 닿아 있다.</param>
        /// <param name="maxSeconds">휘두르기 한 번의 최대 길이.</param>
        public SwingEvent Tick(bool held, float forwardSpeed, float startSpeed, bool touching, float dt, float maxSeconds)
        {
            if (!swinging)
            {
                if (!held || forwardSpeed < startSpeed) return SwingEvent.None;
                swinging = true; landed = touching; elapsed = 0f;
                return touching ? SwingEvent.Hit : SwingEvent.Started;
            }
            elapsed += dt;
            if (!landed && touching && held)
            {
                landed = true;
                return SwingEvent.Hit;
            }
            if (held && forwardSpeed >= startSpeed * EndRatio && elapsed < maxSeconds) return SwingEvent.None;
            swinging = false;
            return landed ? SwingEvent.None : SwingEvent.Missed;
        }
    }
}
