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
        public bool GuardRaised => lastLeft.y >= -.31f && lastLeft.z > .06f && Mathf.Abs(lastLeft.x) < .48f;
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
            Progress = skipTime = 0;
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
                    PreviewTime = 0;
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
                    Progress = guard && GuardRaised ? Progress + dt / .7f : 0f;
                    break;
                case Lesson.Slash:
                    if (slash.Tick(rt, db, Vector3.forward, dt, true)) Progress = 1;
                    break;
                case Lesson.Punch:
                    bool Punch(LeftPunchGate gate, bool held, Vector3 delta) =>
                        gate.Tick(!guard, delta, Vector3.forward, dt, FoundryDuel.PunchSpeed, true)
                        && held && delta.z >= FoundryDuel.PunchSpeed * dt;
                    if (Punch(left, lt, da) || Punch(right, rt, db)) Progress = 1;
                    break;
            }
            if (Progress >= 1f) { Progress = 1; Completed++; successTime = .85f; }
        }

        // 정면 기준 미터 단위의 시범 동작. 실제 입력 판정에는 사용하지 않는다.
        public static Vector3 Example(Lesson step, float seconds, bool left)
        {
            float side = left ? -1 : 1;
            float t = Mathf.Repeat(seconds, 1.85f);
            float end = step == Lesson.Punch ? .74f : .86f;
            float p = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,end,t)) *
                      (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.25f,1.82f,t)));
            if (step == Lesson.Guard)
                return Vector3.Lerp(new Vector3(-.24f,-.34f,.38f),new Vector3(-.15f,-.12f,.31f),p);
            if (step == Lesson.Slash)
                return Vector3.Lerp(new Vector3(.31f,-.06f,.40f),new Vector3(.035f,-.28f,.53f),p);
            return Vector3.Lerp(new Vector3(side*.2f,-.21f,.27f),new Vector3(side*.16f,-.15f,.58f),p);
        }
    }
}
