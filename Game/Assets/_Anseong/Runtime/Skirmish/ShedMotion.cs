using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>막 전환에서 떨어져 나간 장비의 화면 연출. 분리 때의 바닥과 방향을 고정한다.</summary>
    public readonly struct ShedMotion
    {
        const float Gravity = 9.8f, TipAngle = 44f, Settle = 0.23f, Slide = 0.72f;
        readonly Pose start;
        readonly Vector3 travel, tiltAxis, carry;
        readonly float floor, halfLength, downSpeed, startAngle, blend;
        public float ContactTime { get; }
        public float StopTime => ContactTime + Slide;
        public Vector3 ContactPoint { get; }

        public ShedMotion(Pose pose, Vector3 sweep, Vector3 right, float ground, float half)
        {
            start = pose;
            floor = ground;
            halfLength = half;
            // 팔이 쓸고 가던 쪽을 유지한다. 체험자 바로 앞까지 들어오면 방패가 착지를 가린다.
            var side = Vector3.ProjectOnPlane(right, Vector3.up).normalized;
            var depth = Vector3.Cross(side, Vector3.up);
            float lateral = Vector3.Dot(sweep, side);
            float speed = Mathf.Clamp(Mathf.Abs(lateral) * 1.12f, 36f, 44f);
            travel = (side * Mathf.Sign(lateral) - depth * 0.8f) * speed;
            downSpeed = Mathf.Clamp(-sweep.y / 3f, 20f, 24f);

            // 긴 축의 앞쪽 끝이 먼저 닿는다. 현재 비틀림은 유지하고 기울기만 바꾼다.
            var axis = pose.rotation * Vector3.forward;
            var along = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
            if (along == Vector3.zero) along = side;
            tiltAxis = Vector3.Cross(along, Vector3.down);
            startAngle = -Mathf.Asin(Mathf.Clamp(axis.y, -1f, 1f)) * Mathf.Rad2Deg;
            // 분리 직전의 속도에서 0.1초에 걸쳐 이어 간다. 짧은 구간의 이동량도 접지 계산에 포함한다.
            float fall = Mathf.Max(0f, pose.position.y - ground - Support(half, TipAngle));
            blend = fall > 10f && sweep.sqrMagnitude > 1f ? 0.1f : 0f;
            var inherited = Vector3.ClampMagnitude(sweep, 90f);
            inherited.y = Mathf.Min(0f, inherited.y);
            carry = (inherited - travel + Vector3.up * downSpeed) * (0.5f * blend);
            fall += carry.y;
            ContactTime = (Mathf.Sqrt(downSpeed * downSpeed + 2f * Gravity * fall) - downSpeed) / Gravity;
            float angle = TipAngle * Mathf.Deg2Rad;
            var tip = pose.position + carry + travel * ContactTime + along * (half * (Mathf.Cos(angle) - 0.35f * Mathf.Sin(angle)));
            ContactPoint = new Vector3(tip.x, ground, tip.z);
        }

        // 이 모델의 길이는 11m, 두께는 3.9m. 기울어진 동안도 아래쪽 끝을 바닥에 맞춘다.
        static float Support(float half, float angle)
        {
            float rad = angle * Mathf.Deg2Rad;
            return half * (Mathf.Abs(Mathf.Sin(rad)) + 0.35f * Mathf.Cos(rad));
        }

        // 경과 시간으로 직접 구해 프레임이 접지 순간을 건너뛰어도 같은 자리에 멈춘다.
        public Pose At(float seconds)
        {
            float t = Mathf.Max(0f, seconds);
            Vector3 center;
            float tilt;
            if (t < ContactTime)
            {
                float u = t / ContactTime;
                tilt = Mathf.Lerp(startAngle, TipAngle, u * (2f - u));
                float ramp = blend > 0f ? Mathf.Min(t / blend, 1f) : 1f;
                center = start.position + carry * (ramp * (2f - ramp)) + travel * t
                    - Vector3.up * (t * (downSpeed + 0.5f * Gravity * t));
            }
            else
            {
                float slide = Mathf.Min(t - ContactTime, Slide);
                float settle = Mathf.Clamp01(slide / Settle);
                tilt = TipAngle * (1f - settle * settle);
                // 첫 충격에 속도가 줄고 바닥을 긁으며 감속한다.
                center = start.position + carry + travel * (ContactTime + 0.62f * slide * (1f - slide / (2f * Slide)));
                center.y = floor + Support(halfLength, tilt);
            }
            return new Pose(center, Quaternion.AngleAxis(tilt - startAngle, tiltAxis) * start.rotation);
        }
    }
}
