using UnityEngine;

namespace Anseong.Skirmish
{
    // 보정 직후에만 실행한다. 전투의 손동작 판정을 빌리되 실제 타격 번호나 대시를 보내지 않는다.
    public sealed class PilotTraining
    {
        public enum Lesson { Move, Dash, Guard, Slash, Punch, Done }
        public Lesson Step { get; private set; } = Lesson.Done;
        public bool Done => Step == Lesson.Done;
        public bool Success => successTime > 0;
        public bool Release { get; private set; }
        public float Progress { get; private set; }
        public float SkipProgress => skipTime / .8f;

        readonly FoundrySlash slash = new FoundrySlash();
        readonly LeftPunchGate left = new LeftPunchGate(), right = new LeftPunchGate();
        Vector3 lastLeft, lastRight;
        float successTime, skipTime;
        bool sampled, skipReady;

        public void Begin()
        {
            Step = Lesson.Move;
            successTime = 0;
            Lost();
        }

        public void Skip() => Step = Lesson.Done;

        public void Lost()
        {
            sampled = skipReady = false;
            Progress = skipTime = 0;
            Release = true;
            slash.Reset();
            left.Reset();
            right.Reset();
        }

        public void Tick(float dt, bool tracked, Vector2 stick, bool dash, bool guard, bool lt, bool rt,
            bool skip, Vector3 a, Vector3 b)
        {
            if (Done) return;
            if (!tracked || dt <= 0 || dt > .1f) { Lost(); return; }
            if (!skip) skipReady = true;
            skipTime = skipReady && skip ? skipTime + dt : 0f;
            if (skipTime >= .8f) { Skip(); return; }

            Vector3 da = sampled ? a - lastLeft : Vector3.zero, db = sampled ? b - lastRight : Vector3.zero;
            lastLeft = a; lastRight = b; sampled = true;
            if (Success)
            {
                successTime -= dt;
                if (!Success)
                {
                    Step++;
                    Release = true;
                    Progress = 0;
                }
                return;
            }
            // 새 과제의 입력이 이미 눌려 있으면 놓을 때까지 기다린다.
            if (Release)
            {
                bool held = Step == Lesson.Move ? lt || rt || stick.sqrMagnitude > .09f :
                    Step == Lesson.Dash ? dash : Step == Lesson.Guard ? guard :
                    Step == Lesson.Slash ? rt : lt || rt || guard;
                if (held) return;
                Release = false;
            }
            switch (Step)
            {
                case Lesson.Move:
                    Progress = stick.magnitude >= .45f ? Progress + dt / .14f : 0f;
                    break;
                case Lesson.Dash:
                    if (dash) Progress = 1;
                    break;
                case Lesson.Guard:
                    Progress = guard ? Progress + dt / .4f : 0f;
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
            if (Progress >= 1f) { Progress = 1; successTime = .38f; }
        }
    }
}
