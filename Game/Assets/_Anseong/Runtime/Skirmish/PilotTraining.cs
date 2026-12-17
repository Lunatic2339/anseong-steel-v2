using UnityEngine;

namespace Anseong.Skirmish
{
    // 보정 직후에만 실행한다. 전투의 손동작 판정을 빌리되 실제 타격 번호나 대시를 보내지 않는다.
    public sealed class PilotTraining
    {
        public enum Lesson { Guard = 2, Slash, Punch, Done }
        public Lesson Step { get; private set; } = Lesson.Done;
        public const int Required = 2;
        public int Completed { get; private set; }
        public int Stage => (int)Step - (int)Lesson.Guard + 1;
        // 조종사의 양손을 전방 표적 평면에 투영한다. 조준 표시와 판정이 같은 좌표를 쓴다.
        internal static readonly Vector3 Target = new Vector3(0, -.18f, 3.15f);
        internal static readonly Vector3 GuardCenter = new Vector3(-.11f, -.14f, .58f);
        internal const float Radius = .64f, ShieldRadius = .225f;
        internal const float SweepDuration = 1.9f, Recovery = .65f;
        internal static Vector3 Aim(Vector3 hand) =>
            Target + new Vector3(hand.x, hand.y + .16f, 0) * 2.65f;
        internal Vector3 Shield => new Vector3(lastLeft.x, lastLeft.y, GuardCenter.z);
        public bool GuardRaised => lastLeft.z > .06f && (Shield - GuardCenter).sqrMagnitude <= ShieldRadius * ShieldRadius;
        internal Vector2 Swing { get; private set; }
        internal float SweepClock { get; private set; }
        internal float HitAge => .85f - successTime;
        internal bool Defending { get; private set; }
        internal bool StrikingLeft { get; private set; }
        internal bool Swinging => Step == Lesson.Guard && !Success &&
            SweepClock >= SweepDuration - .32f && SweepClock < SweepDuration;
        internal float SweepPhase => Step != Lesson.Guard ? 0 :
            Success ? 1 + Mathf.Clamp01((HitAge-.12f)/.64f) :
            SweepClock < SweepDuration ? SweepClock / SweepDuration :
            1 + Mathf.Clamp01((SweepClock-SweepDuration)/Recovery);
        static bool Touches(Vector3 hand, Vector3 delta)
        {
            if (hand.z < .14f) return false;
            Vector3 b = Aim(hand), d = b - Aim(hand-delta);
            float near = Mathf.Clamp01(Vector3.Dot(b - Target,d) / Mathf.Max(.000001f,d.sqrMagnitude));
            return (b - d*near - Target).sqrMagnitude <= Radius*Radius;
        }
        public bool Done => Step == Lesson.Done;
        public bool Success => successTime > 0;
        public bool Release { get; private set; }
        public float Progress { get; private set; }
        public float PreviewTime { get; private set; }
        public float SkipProgress => skipTime / .8f;

        readonly FoundrySlash slash = new FoundrySlash();
        readonly LeftPunchGate left = new LeftPunchGate(), right = new LeftPunchGate();
        Vector3 lastLeft, lastRight;
        float successTime, skipTime;
        bool sampled, skipReady;

        public void Begin()
        {
            Step = Lesson.Guard;
            Completed = 0;
            successTime = 0;
            Lost();
        }

        public void Skip() => Step = Lesson.Done;

        public void Lost()
        {
            sampled = skipReady = false;
            Progress = skipTime = SweepClock = 0;
            Defending = StrikingLeft = false;
            PreviewTime = 0;
            Release = true;
            slash.Reset();
            left.Reset();
            right.Reset();
        }

        public void Tick(float dt, bool tracked, bool guard, bool lt, bool rt,
            bool skip, Vector3 a, Vector3 b)
        {
            if (Done) return;
            if (!tracked || dt <= 0 || dt > .1f) { Lost(); return; }
            if (!skip) skipReady = true;
            skipTime = skipReady && skip ? skipTime + dt : 0f;
            if (skipTime >= .8f) { Skip(); return; }
            PreviewTime += dt;

            Vector3 da = sampled ? a - lastLeft : Vector3.zero, db = sampled ? b - lastRight : Vector3.zero;
            lastLeft = a; lastRight = b; sampled = true;
            Defending = guard;
            if (Success)
            {
                successTime -= dt;
                if (!Success)
                {
                    if (Completed == Required)
                    {
                        Step++;
                        Completed = 0;
                    }
                    slash.Reset();
                    left.Reset();
                    right.Reset();
                    PreviewTime = SweepClock = 0;
                    Release = true;
                    Progress = 0;
                }
                return;
            }
            // 새 과제의 입력이 이미 눌려 있으면 놓을 때까지 기다린다.
            if (Release)
            {
                bool held = guard || lt || rt;
                if (held) return;
                Release = false;
            }
            switch (Step)
            {
                case Lesson.Guard:
                    bool beforeContact = SweepClock < SweepDuration;
                    SweepClock += dt;
                    // 첫 가로베기의 접촉 프레임만 판정한다. 늦게 올린 방패는 다음 공격부터 유효하다.
                    if (beforeContact && SweepClock >= SweepDuration && guard && GuardRaised)
                        Progress = 1;
                    if (SweepClock >= SweepDuration + Recovery) SweepClock = 0;
                    break;
                case Lesson.Slash:
                    if (slash.Tick(rt, db, Vector3.forward, dt, Touches(b,db)))
                    {
                        Swing = db;
                        Progress = 1;
                    }
                    break;
                case Lesson.Punch:
                    bool Punch(LeftPunchGate gate, bool held, Vector3 delta) =>
                        gate.Tick(!guard, delta, Vector3.forward, dt, FoundryDuel.PunchSpeed, true)
                        && held && delta.z >= FoundryDuel.PunchSpeed * dt;
                    StrikingLeft = Punch(left, lt, da) && Touches(a,da);
                    if ((Punch(right, rt, db) && Touches(b,db)) || StrikingLeft) Progress = 1;
                    break;
            }
            if (Progress >= 1f) { Progress = 1; Completed++; successTime = .85f; }
        }

        // 정면 기준 미터 단위의 시범 동작. 실제 입력 판정에는 사용하지 않는다.
        public static Vector3 Example(Lesson step, float seconds, bool left)
        {
            float side = left ? -1 : 1;
            float t = step == Lesson.Guard ? seconds : Mathf.Repeat(seconds,1.85f);
            float end = step == Lesson.Punch ? .74f : .86f;
            float p = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,end,t)) *
                      (step == Lesson.Guard ? 1 : 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.25f,1.82f,t)));
            if (step == Lesson.Guard)
                return Vector3.Lerp(new Vector3(-.24f,-.34f,.38f),new Vector3(-.15f,-.12f,.31f),p);
            if (step == Lesson.Slash)
                return Vector3.Lerp(new Vector3(.31f,-.06f,.40f),new Vector3(.035f,-.28f,.53f),p);
            return Vector3.Lerp(new Vector3(side*.2f,-.21f,.27f),new Vector3(side*.16f,-.15f,.58f),p);
        }
    }
}
