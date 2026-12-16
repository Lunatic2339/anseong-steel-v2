using UnityEngine;

namespace Anseong.Skirmish
{
    // 관제실 정면 기준 미터. 화면 넘김과 출격은 각각 새 입력을 받아야 한다.
    public sealed class DispatchSequence
    {
        public const float Start = 28.72f, HoldAt = 37.97f, End = 40.55f;
        // Overture의 A구역 보고, 원격 정지 질문, 제철소 경보, ATLAS 출격 명령 직후의 무음 지점.
        internal const float Alert = 31.51f, RemoteStop = 33.62f, Steelworks = 36.25f;
        public float Cue => Page == 0 ? Alert : Page == 1 ? RemoteStop : Page == 2 ? Steelworks : HoldAt;
        public bool CanAdvance => Waiting && (Page == 0 || elapsed >= .58f);
        public static readonly Vector3 Button = new Vector3(0,-.193f,.50f);
        public static readonly Quaternion Tilt = Quaternion.Euler(21,0,0);
        public int Page { get; private set; }
        public bool Approved { get; private set; }
        public bool Waiting { get; private set; }
        public bool Active { get; private set; }
        public float Clock { get; private set; }
        public float Scroll => Page == 0 ? 0 : Page-1+Mathf.SmoothStep(0,1,elapsed/.48f);
        public bool CanLaunch => Page == 3 && (CanAdvance || Approved);
        public float PressTime { get; private set; }
        public Vector3? Left { get; private set; }
        public Vector3? Right { get; private set; }
        bool released;
        float elapsed;
        Hand left, right;

        struct Hand
        {
            Vector3? origin, last;
            float age;
            bool armed;
            public bool Read(Vector3? point, float dt, bool launch)
            {
                if (!point.HasValue) { this=default; return false; }
                var p=point.Value;
                if (last.HasValue && (last.Value-p).sqrMagnitude>.20f*.20f) this=default;
                last=p;
                if (launch)
                {
                    var d=Quaternion.Inverse(Tilt)*(p-Button);
                    float radius2=d.x*d.x+d.y*d.y;
                    if (radius2>.14f*.14f || d.z>.04f) { armed=false; return false; }
                    if (d.z<-.055f) armed=true;
                    return armed && Mathf.Abs(d.z)<.026f && radius2 < .094f*.094f;
                }
                if (p.z < .13f || p.y < -.53f) { origin=null; return false; }
                age+=dt;
                if (!origin.HasValue || p.x>origin.Value.x || age>.68f ||
                    Mathf.Abs(p.y-origin.Value.y)>.145f || Mathf.Abs(p.z-origin.Value.z)>.18f)
                {
                    origin=p;
                    age=0;
                }
                return origin.Value.x-p.x >= .145f && age>=.045f;
            }
        }

        public void Reset()
        {
            Active=Approved=Waiting=released=false;
            elapsed=Clock=PressTime=0;
            Page=0;
            Left=Right=null;
            left=right=default;
        }

        public bool Tick(float time, float dt, Vector3? a, Vector3? b, bool next, bool trigger)
        {
            if (time<Start || time>=End) { Reset(); return false; }
            Active=true;
            Left=a; Right=b;
            Waiting=time>=Cue && !Approved;
            if (dt<=0 || dt>.15f || (!a.HasValue && !b.HasValue))
            {
                released=false;
                left=right=default;
                return false;
            }
            Clock+=dt;
            elapsed+=dt;
            if (Approved) { PressTime+=dt; return false; }
            bool launch=Page==3;
            if (!CanAdvance)
            {
                // 설명 중에 시작한 동작이나 계속 누르고 있는 버튼으로 다음 장이 넘어가지 않게 한다.
                released=!(next || (launch && trigger));
                left=right=default;
                return false;
            }
            bool pressed=next || (launch && trigger);
            bool tap=released && pressed;
            released=!pressed;
            bool motion=left.Read(a,dt,launch) | right.Read(b,dt,launch);
            if (!(motion || tap)) return false;
            if (launch) { Approved=true; Waiting=false; }
            else { Page++; elapsed=0; Waiting=time>=Cue; }
            released=false;
            left=right=default;
            return true;
        }
    }
}
