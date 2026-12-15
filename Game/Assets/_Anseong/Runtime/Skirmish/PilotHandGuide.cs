using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    // 실제 판정은 SkirmishMechArms가 저장한다. 이쪽은 저장 전에 같은 팔 길이 제약을 검사한다.
    internal sealed class PilotHandGuide
    {
        internal enum Hint { Ready, Linked, Missing, Up, Down, Out, In, Reach, Closer, Forward, Hold }

        internal readonly int side;
        internal readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly ArmCalibration sample = new ArmCalibration();
        internal Vector3 grip, goal;
        internal Quaternion rotation = Quaternion.identity;
        internal Hint tip = Hint.Missing;
        internal bool Tracked => tip != Hint.Missing;
        internal bool Ready => tip == Hint.Ready;
        internal float since;
        static readonly int Scan = Shader.PropertyToID("_ScanTime"), Solid = Shader.PropertyToID("_Solid"),
            Link = Shader.PropertyToID("_Link");

        internal PilotHandGuide(int side) => this.side = side;

        internal void Reset()
        {
            sample.Reset();
            tip = Hint.Missing;
        }

        // 몸 정면 기준, +Z가 앞. 실제 손은 목표점으로 끌어당기거나 보정하지 않는다.
        internal void Read(int step, bool tracked, Vector3 hand, Quaternion orientation)
        {
            bool valid = tracked && ArmCalibration.Finite(hand) && ArmCalibration.ValidRotation(orientation);
            if (valid)
            {
                grip = hand;
                rotation = orientation.normalized;
            }
            bool guard = step > 0;
            float depth = valid ? hand.z : guard ? .287f : .525f;
            goal = guard ? new Vector3(.137f * side, -.122f, Mathf.Clamp(depth, .25f, .38f))
                         : new Vector3(.21f * side, -.207f, Mathf.Clamp(depth, .45f, .71f));
            Hint result = !valid ? Hint.Missing : step >= 2 ? Hint.Linked : Check(guard);
            if (result != tip) since = Time.unscaledTime;
            tip = result;
        }

        internal void ChangeStep(int step)
        {
            var tracked = Tracked;
            tip = Hint.Missing;
            Read(step, tracked, grip, rotation);
        }

        Hint Check(bool guard)
        {
            float dy = grip.y - goal.y, limit = guard ? .101f : .113f;
            if (dy < -limit) return Hint.Up;
            if (dy > limit) return Hint.Down;
            float dx = (grip.x - goal.x) * side;
            if (dx < -.097f) return Hint.Out;
            if (dx > .11f) return Hint.In;
            if (!guard)
            {
                if (grip.z < .32f) return Hint.Reach;
                if (grip.z > .92f) return Hint.Closer;
                return sample.CaptureForward(new Vector3(0,-.1f,-.09f), 0, grip, rotation, side > 0)
                    == CalibrationError.None ? Hint.Ready : Hint.Reach;
            }
            if (grip.z < .13f) return Hint.Forward;
            if (grip.z > .39f || sample.CaptureGuardAfterReach(grip, rotation) != CalibrationError.None)
                return Hint.Closer;
            return Hint.Ready;
        }

        // v066 포즈의 원점은 손목. 그립 중심을 손 안에 놓고 팔꿈치만 추정한다.
        internal void Pose(out Matrix4x4 fist, out Matrix4x4 forearm, float armor)
        {
            var wrist = grip - rotation * new Vector3(-side*.017f,.008f,.068f);
            var elbow = new Vector3(side * (.365f + Mathf.Max(0, Mathf.Abs(wrist.x)-.3f)*.42f),
                Mathf.Min(-.49f, wrist.y-.125f), .005f);
            Vector3 forward = (wrist-elbow).normalized, up = rotation * Vector3.up;
            if (Mathf.Abs(Vector3.Dot(up,forward)) > .975f) up = Vector3.Cross(forward,rotation*Vector3.right);
            fist = Matrix4x4.TRS(wrist,rotation,Vector3.one);
            forearm = Matrix4x4.TRS(wrist,Quaternion.LookRotation(forward,up),
                new Vector3(1,1,Mathf.Clamp(Vector3.Distance(wrist,elbow)/.23f,.74f,1.1f)));
            properties.SetFloat(Scan,Time.unscaledTime);
            properties.SetFloat(Link,tip == Hint.Linked ? 1 : Ready ? Mathf.SmoothStep(0,1,(Time.unscaledTime-since)/.32f) : 0);
            properties.SetFloat(Solid,armor);
        }
    }
}
