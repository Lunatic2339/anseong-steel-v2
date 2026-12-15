using System;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 새 동작 시연용 1인전. 위치는 전장 바닥의 미터 좌표, 시간은 각 동작의 초 단위다.
    /// 플레이어를 기준으로 공격 거리를 잡고, 돌진이 시작되면 목표점을 바꾸지 않는다.
    /// </summary>
    public sealed class FoundryDuel
    {
        public struct Timing
        {
            public float duration, open, recover, wall, clash, snap;
            public float[] hits;
        }

        public static readonly Vector2 WallPoint = new Vector2(15f, 58f);
        public static readonly Vector2 WallNormal = Vector2.down;
        public const float AimLock = 1.5f;
        public const float ShotStart = 1.6f;
        public const float ShotEnd = 2.53f;
        const float MinDistance = 18.5f;
        const float LaunchDistance = 35f;
        const float WalkSpeed = 7f;
        const float PlayerFront = 12f;

        readonly Func<string, Timing> timing;
        Timing motion;
        Vector2 from, goal, player, retreat;
        float length, launch;
        bool dashed, practiceStep;

        public string Clip { get; private set; }
        public int Serial { get; private set; }
        public float Time { get; private set; }
        public Vector2 Boss { get; private set; } = new Vector2(0f, 35f);
        public Vector2 Facing { get; private set; } = Vector2.down;
        public Vector2 WalkDirection => (goal - from).normalized;
        public float WalkDistance => (Boss - from).magnitude;
        public int Act { get; private set; } = 1;
        public float Health { get; private set; } = 100f;
        public bool Forced => Clip == "break" || Clip == "fall";
        public bool Finished { get; private set; }
        public Vector2 Aim { get; private set; }
        public bool Flying => Clip == "ranged" && Time >= ShotStart && Time < ShotEnd;
        public int HitIndex { get; private set; }
        public bool GuardFailed { get; private set; }

        // 이 틱에서만 올라오는 사건들. 한 패턴에서 반격은 한 번만 허용한다.
        public bool Blocked { get; private set; }
        public bool Struck { get; private set; }
        public bool Whiffed { get; private set; }
        public bool Countered { get; private set; }
        public float NextHit => HitIndex < HitCount ? Mathf.Max(0f, ImpactTime - Time) : float.PositiveInfinity;
        public bool CounterWindow => AllBlocked && Time >= motion.open && Time < motion.recover;
        public bool ApproachNeeded => AllBlocked && Time < motion.recover && Distance > CounterReach;
        public bool CounterOpen => CounterWindow && !ApproachNeeded;

        float Distance => (player - Boss).magnitude;
        int HitCount => Clip == "ranged" ? 1 : motion.hits?.Length ?? 0;
        float ImpactTime => Clip == "ranged" ? ShotEnd : motion.hits[HitIndex];
        bool AllBlocked => Clip != "ranged" && HitCount > 0 && !GuardFailed && HitIndex == HitCount;
        float Reach => Act == 1 ? 21f : 19.5f;
        float CounterReach => Act == 1 ? 23.5f : 20.15f;
        string Pattern => Health > 70f ? "cross" : Health > 40f ? "lunge" : Health > 20f ? "shoulder" : "jump";
        bool LongAttack => Pattern == "lunge" || Pattern == "jump";

        public FoundryDuel(Func<string, Timing> timing)
        {
            this.timing = timing ?? throw new ArgumentNullException(nameof(timing));
            Enter("arrival");
        }

        public static Vector2 ClampPlayer(Vector2 desired, Vector2 boss)
        {
            float x = Mathf.Clamp(desired.x, -11f, 11f);
            float dx = x - boss.x;
            float maxZ = boss.y - Mathf.Sqrt(Mathf.Max(0f, MinDistance * MinDistance - dx * dx));
            return new Vector2(x, Mathf.Clamp(desired.y, -3f, Mathf.Min(PlayerFront, maxZ)));
        }

        static Vector2 Arena(Vector2 position)
        {
            // 오른쪽 건물 앞에 기체 반경을 비운다. 왼쪽 길은 마지막 도약과 쓰러지는 장면에 쓴다.
            float limit = position.x < -8f ? 48f : 34f;
            return new Vector2(Mathf.Clamp(position.x, -22f, 22f), Mathf.Clamp(position.y, 14f, limit));
        }

        void Enter(string clip)
        {
            Clip = clip;
            Serial++;
            Time = 0f;
            HitIndex = 0;
            GuardFailed = dashed = false;
            from = goal = Boss;
            motion = clip == "walk" ? default : timing(clip);
            length = motion.duration;
            if (clip != "walk" && length <= 0f) throw new ArgumentException($"Missing duration for {clip}.");
            if (clip == "lunge") launch = 1.35f;
            if (clip == "jump") launch = 1.5f;
            if (clip == "ranged") Aim = player;
        }

        Vector2 LaunchPoint()
        {
            // 첫 추진 이동은 외벽 쪽, 두 번째는 맞은편. 모서리에서는 공간이 더 넓은 쪽을 쓴다.
            float x = Act == 2 ? Mathf.Clamp(player.x - 18f, -22f, -10f)
                : player.x > 3f ? player.x - 18f : Mathf.Min(22f, player.x + 18f);
            float dx = x - player.x;
            float forward = Mathf.Sqrt(LaunchDistance * LaunchDistance - dx * dx);
            return Arena(new Vector2(x, player.y + forward));
        }

        void PositionForAttack()
        {
            // 이동 중 플레이어가 움직이면 정지 지점에서 다시 거리를 잰다.
            // 원거리 공격도 목표를 좇아 계속 물러나지 않도록 출발 거리에 여유를 둔다.
            bool far = LongAttack;
            Vector2 desired = far ? LaunchPoint() : Arena(player + (Boss - player).normalized * Reach);
            bool inRange = far ? Distance >= 29f && Distance <= 40f : Mathf.Abs(Distance - Reach) <= .9f;
            if (inRange || (desired - Boss).sqrMagnitude < .16f)
            {
                Enter(Pattern);
                return;
            }
            Enter("walk");
            goal = desired;
            length = Mathf.Max(.5f, (goal - from).magnitude / WalkSpeed);
        }

        void FinishClip()
        {
            switch (Clip)
            {
                case "fall":
                    Finished = true;
                    return;
                case "hurt":
                    Enter("boost");
                    goal = LaunchPoint();
                    return;
                case "boost" when Act == 1:
                    Enter("ranged");
                    return;
                case "break":
                    Act = 2;
                    break;
                case "shoulder":
                    if (AllBlocked) practiceStep = true;
                    break;
            }
            PositionForAttack();
        }

        void Counter()
        {
            Countered = true;
            Health -= Act == 1 ? 30f : 20f;
            if (Health == 0f)
            {
                Enter("fall");
                goal = Arena(Boss - Facing * 17.5f);
            }
            else if (Health == 40f)
            {
                Enter("break");
                // 힘겨루기 동안 플레이어의 위치는 고정된다.
                // The extended blade reaches 37 m in this take. Meet the raised arms in front of the chest.
                var toWall=WallPoint + WallNormal * 5f - player;
                goal = player + toWall.normalized * Mathf.Min(47f,toWall.magnitude-1.5f);
            }
            else
            {
                Enter("hurt");
                goal = Arena(Boss - Facing * 3f);
            }
        }

        void ResolveHit(bool guarding)
        {
            HitIndex++;
            // 포탄은 발사 전에 목표를 고정한다. 빗나가거나 맞아도 다음 근접 패턴의 방어 기록과 무관하다.
            if (Clip == "ranged")
            {
                if ((player - Aim).magnitude >= 2.6f) Whiffed = true;
                else if (guarding) Blocked = true;
                else Struck = true;
                return;
            }
            Vector2 delta = player - Boss;
            bool contact = delta.magnitude <= Reach + 4f && Vector2.Dot(delta.normalized, Facing) >= .9f;
            if (!contact || !guarding) GuardFailed = true;
            if (!contact) Whiffed = true;
            else if (guarding) Blocked = true;
            else Struck = true;
            if (!AllBlocked) return;

            // 첫 근접 주먹 기회에는 한 걸음만큼 따라붙는다. 놓쳤을 때는 제자리에서도 다시 시도할 수 있다.
            from = Boss;
            float shift = Clip == "shoulder" && !practiceStep ? Mathf.Min(2.7f, PlayerFront - player.y) : 0f;
            retreat = Arena(from - Facing * Mathf.Max(0f, shift));
        }

        void UpdatePosition(float dt)
        {
            Vector2 next = Boss;
            if (AllBlocked)
                next = Vector2.Lerp(from, retreat, Ease(motion.hits[HitIndex - 1], motion.open));
            else switch (Clip)
            {
                case "walk":
                    next = Vector2.Lerp(from, goal, Ease(0f, length));
                    break;
                case "boost":
                    next = Vector2.Lerp(from, goal, Ease(.36f, length - .36f));
                    break;
                case "ranged":
                    if (Time < AimLock) Aim = player;
                    break;
                case "hurt":
                    next = Vector2.Lerp(from, goal, Ease(0f, length * .45f));
                    break;
                case "fall":
                    next = Vector2.Lerp(from, goal, Ease(0f, .97f));
                    break;
                case "break":
                    Vector2 wall = WallPoint + WallNormal * 5f;
                    if (Time < motion.wall)
                        next = Vector2.Lerp(from, wall, Mathf.Pow(Time / motion.wall, .8f));
                    else
                        next = Vector2.Lerp(wall, goal, Ease(motion.wall + .55f, motion.clash));
                    if (Time >= motion.snap) Act = 2;
                    break;
                case "lunge":
                case "jump":
                    if (Time < launch) break;
                    if (!dashed)
                    {
                        dashed = true;
                        goal = Arena(player + (from - player).normalized * Reach);
                    }
                    next = Vector2.Lerp(from, goal, Ease(launch, motion.hits[0]));
                    break;
            }

            // 위치를 고정한 공격에서 플레이어가 다가와도 양쪽 조종석이 겹치지 않는다.
            if (Clip != "break")
            {
                Vector2 away = next - player;
                if (away.sqrMagnitude < MinDistance * MinDistance)
                    next = player + (away.sqrMagnitude > .001f ? away.normalized : Vector2.up) * MinDistance;
            }
            Boss = next;
            if (Clip != "fall" && !dashed && HitIndex == 0 && NextHit > .35f && (Clip != "ranged" || Time < AimLock))
                Facing = Vector2.MoveTowards(Facing, (player - Boss).normalized, dt * 1.6f).normalized;
        }

        float Ease(float start, float end) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, Time));

        public void Tick(float dt, Vector2 player, bool guarding, bool counter)
        {
            Blocked = Struck = Whiffed = Countered = false;
            if (Finished || !(dt > 0f)) return;
            this.player = player;
            if (counter && CounterOpen) Counter();
            while (dt > 0f && !Finished)
            {
                // 열린 자세만 조금 더 길게 유지한다. 발을 디딜 때와 일격 시점에는 재생 속도를 보존한다.
                float rate = CounterWindow ? Mathf.Min(1f, (motion.recover - motion.open) / 2.1f) : 1f;
                float stop = length;
                if (HitIndex < HitCount) stop = ImpactTime;
                else if (AllBlocked && Time < motion.recover) stop = Time < motion.open ? motion.open : motion.recover;
                float slice = Mathf.Min(dt, .02f);
                float until = (stop - Time) / rate;
                if (slice >= until)
                {
                    slice = until;
                    Time = stop;
                }
                else Time += slice * rate;
                dt -= slice;
                UpdatePosition(slice);
                if (HitIndex < HitCount && Time >= ImpactTime) ResolveHit(guarding);
                if (counter && !Countered && CounterOpen) Counter();
                if (Time >= length) FinishClip();
            }
        }
    }
}
