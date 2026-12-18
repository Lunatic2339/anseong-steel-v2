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

        public static readonly Vector2 WallPoint = new Vector2(53.6f, 38.5f);
        public Vector2 ImpactSite { get; }
        Vector2 BrakePoint => ImpactSite-ImpactSite.normalized*5f;
        public const float AimLock = 1.5f;
        public const float ShotStart = 1.6f;
        public const float ShotEnd = 2.53f;
        public const float FinishCharge = DualStrike.ChargeSeconds;
        public const float FinishImpact = FinishCharge + .30f;
        // 접촉부터 압축이 풀릴 때까지. 타격 판정과 두 손 입력 시간은 그대로 둔다.
        public const float FinishStop = .55f;
        public const float PunchInterval = .18f;
        public const float PunchSpeed = 1.10f;
        public const float ComboSeconds = 1.65f;
        // 2026-12-17 선우: 검이나 주먹이 맞는 순간(충격파가 나올 때)을 길게 가져가 육중하게.
        // 맞는 순간 상대를 세우고(Stop), 그 뒤 반동을 아주 느리게 시작해 제 빠르기로 돌아온다(Recovery).
        // 세우고 늦추는 것은 상대뿐이다. 헤드셋과 손, 소리는 실제 시간 그대로 간다.
        public const float SwordStop = .20f;
        public const float PunchStop = .09f, LastPunchStop = .32f;
        const float AttackRate = 1.58f;
        const float SwordRecovery = .62f, PunchRecovery = .30f, LastPunchRecovery = 1.90f;
        float impactHold, slowRemaining, slowSpan = SwordRecovery, slowFloor = .25f;
        // 연타 간격은 실제 시간으로 잰다: 상대를 늦춰도 다음 주먹이 늦게 받아들여지지 않는다.
        float sincePunch = 10f;
        void Weigh(float stop, float recovery, float floor, float sustain = 0f)
        {
            impactHold = stop;
            slowRemaining = recovery;
            slowSpan = recovery - sustain;
            slowFloor = floor;
        }
        const float MinDistance = 26.5f;
        const float LaunchDistance = 45.5f;
        const float SwordRange = 31.5f;
        const float FistRange = 30f;
        const float CruiseSpeed = 9f;
        const float MaxWalkSpeed = 9.5f;
        const float WalkAcceleration = 26f;
        const float PlayerFront = 12f;

        readonly Func<string, Timing> timing;
        Timing motion;
        Vector2 from, goal, player, retreat;
        float length, launch, walkRamp;
        bool dashed, practiceStep;
        bool vr;
        bool previousPunch;
        float lastPunch;
        FinishPose vrPose;
        float pairAge = -1f;
        Leg[] route;
        int leg;

        public bool Extended { get; }
        public bool Intro { get; private set; }
        public string Clip { get; private set; }
        public string Take => !Extended ? Clip : Clip == "arrival" ? "wake" :
            Clip == "break" ? "clash" : Clip == "fall" ? "collapse" : Clip;
        public int Serial { get; private set; }
        public float Time { get; private set; }
        public Vector2 Boss { get; private set; } = new Vector2(0f, LaunchDistance);
        public Vector2 Facing { get; private set; } = Vector2.down;
        public Vector2 WalkDirection => (goal - from).normalized;
        public float WalkDistance => (Boss - from).magnitude;
        public float WalkLength => (goal - from).magnitude;
        public float WalkRemaining => Clip == "walk" ? Mathf.Max(0f, length - Time) : 0f;
        public float WalkSpeed => Clip == "walk" ? WalkAcceleration * Mathf.Min(walkRamp, Mathf.Min(Time, WalkRemaining)) : 0f;
        public float WalkProgress => Clip == "walk" ? Stride() : 0f;
        public float WalkCycles => WalkProgress * Mathf.Max(1,Mathf.RoundToInt(WalkLength / 12.6f));
        public bool Inbound => Clip=="boost" && (Intro || (Act==2 && Round==1));
        bool CraneRoute => vr && Extended && Act == 1 && Round >= 3;
        internal bool LowBoost => CraneRoute && Clip == "boost" && WalkLength < 16f;
        internal const float ReturnStart = 164f / 30f;
        internal float ReturnThrust => vr && Extended && Clip == "break"
            ? Ease(ReturnStart - .14f, ReturnStart + .26f) * (1 - Ease(motion.clash - .54f, motion.clash - .08f))
            : 0f;
        public float FlightHeight
        {
            get
            {
                if(Clip!="boost" && Clip!="jump")return ReturnThrust * 1.1f;
                bool leap=Clip=="jump";
                float u=leap ? Mathf.InverseLerp(1.5f,motion.hits[0],Time)
                             : Mathf.InverseLerp(.36f,1.74f,Time);
                float apex=leap?12f:LowBoost?Mathf.Min(1.8f,WalkLength*.19f):Inbound?10.5f:6.3f;
                return 4*apex*u*(1-u);
            }
        }
        public int Act { get; private set; } = 1;
        public float Health { get; private set; } = 100f;
        public int Round => Mathf.Clamp(1 + (int)((Act == 1 ? 100f - Health : 40f - Health) / CounterDamage),
            1, Extended ? 4 : 2);
        public float FinishTime { get; private set; } = -1f;
        public bool Finishing => FinishTime >= 0 && Clip != "fall";
        public bool VRArmed => vr && Finishing && FinishTime >= FinishCharge;
        public bool Forced => Finishing || Clip == "break" || Clip == "fall";
        public bool Finished { get; private set; }
        public Vector2 Aim { get; private set; }
        public bool Flying => Clip == "ranged" && Time >= ShotStart && Time < ShotEnd;
        public int HitIndex { get; private set; }
        public bool GuardFailed { get; private set; }

        // 이 틱에서만 올라오는 사건들. 후속타도 각각 한 번씩만 전달한다.
        public bool Blocked { get; private set; }
        public bool Struck { get; private set; }
        public bool Whiffed { get; private set; }
        public bool Countered { get; private set; }
        public bool SwordCounter => Countered && Act == 1;
        public bool Glanced { get; private set; }
        public bool SwordInReach => Act==1 && !Forced && !Finished && Distance<=CounterReach
            && (Clip!="hurt" || Time>=.52f);
        public int PunchCount { get; private set; }
        public float PunchAge => Time - lastPunch;
        public bool ComboOpen => PunchCount > 0 && PunchCount < 3 && Time < ComboSeconds &&
            Distance <= CounterReach + 3.5f; // 반격으로 밀려나는 3m까지 허용
        public float NextHit => HitIndex < HitCount ? Mathf.Max(0f, ImpactTime - Time)
            / (vr && Clip!="ranged" ? AttackRate : 1f) : float.PositiveInfinity;
        public bool CounterWindow => !Finishing && AllBlocked && Time >= motion.open && Time < motion.recover;
        public bool ApproachNeeded => !Finishing && AllBlocked && Time < motion.recover && Distance > CounterReach;
        public bool CounterOpen => CounterWindow && !ApproachNeeded;
        public float CounterRemaining => CounterOpen ? Mathf.InverseLerp(motion.recover,motion.open,Time) : 0f;
        public bool FinalOpening => CounterOpen && Health <= CounterDamage;

        float Distance => (player - Boss).magnitude;
        int HitCount => Clip == "ranged" ? 1 : motion.hits?.Length ?? 0;
        float ImpactTime => Clip == "ranged" ? ShotEnd : motion.hits[HitIndex];
        bool AllBlocked => Clip != "ranged" && HitCount > 0 && !GuardFailed && HitIndex == HitCount;
        // The cockpit needs clearance for the sweep. Keep the step-in cost
        // relative to the new presentation distance in both directions.
        float Reach => Act == 1 ? SwordRange : FistRange;
        float CounterReach => Reach + (Act == 1 ? 2.5f : vr ? 2.6f : Clip == "jump" ? 1.4f : .65f);
        public float Crush => Clip=="break" ? Ease(motion.clash,motion.snap) : 0;
        public float ReleaseAge => Clip=="break" ? Time-motion.snap : -1;
        public float ReleaseDuration => length-motion.snap;
        float CounterDamage => (Act == 1 ? 30f : 20f) * (Extended ? .5f : 1f);
        bool LongAttack => Round % 2 == 0;
        string Pattern => Act == 1 ? (LongAttack ? "lunge" : "cross") : (LongAttack ? "jump" : "shoulder");

        public FoundryDuel(Func<string, Timing> timing, bool extended = false, Vector2? impactSite = null)
        {
            this.timing = timing ?? throw new ArgumentNullException(nameof(timing));
            Extended = extended;
            ImpactSite = impactSite ?? WallPoint;
            Intro = extended;
            if (extended)
            {
                Boss = new Vector2(-13f, 69.5f);
                Facing = -Boss.normalized;
            }
            Enter("arrival");
        }

        // 도입 영상이 조종석으로 이어질 때는 이미 눈앞에 서 있는 보스를 인계받는다.
        // 생성자에서 고른 기동 동작을 그 자리에서 재생하고 장거리 진입만 생략한다.
        public void StartFromIntro(Vector2 currentBoss)
        {
            if (Clip != "arrival" || Time != 0f)
                throw new InvalidOperationException("The intro must hand over before the first combat tick.");
            Intro = false;
            Boss = from = goal = currentBoss;
            Facing = -currentBoss.normalized;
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
            float limit = position.x < -8f ? 48f : 46f;
            return new Vector2(Mathf.Clamp(position.x, -22f, 22f), Mathf.Clamp(position.y, 14f, limit));
        }

        void Enter(string clip)
        {
            PunchCount = 0;
            Clip = clip;
            Serial++;
            Time = 0f;
            HitIndex = 0;
            GuardFailed = dashed = false;
            from = goal = Boss;
            motion = clip == "walk" ? default : timing(Take);
            length = motion.duration;
            // Leave room for the recoil and skid in the condensed cut too.
            if (clip == "break" && !Extended) length = Mathf.Max(length, motion.snap + 2.68f);
            if (clip == "break" && vr) length = motion.snap + FoundryFracture.HiltLife + .15f;
            if (clip != "walk" && length <= 0f) throw new ArgumentException($"Missing duration for {clip}.");
            if (clip == "lunge") launch = 1.35f;
            if (clip == "jump") launch = 1.5f;
            if (clip == "ranged") Aim = player;
        }

        Vector2 LaunchPoint()
        {
            // 첫 추진 이동은 크레인 쪽, 두 번째는 맞은편. 모서리에서는 공간이 더 넓은 쪽을 쓴다.
            float x = Act == 2 ? Mathf.Clamp(player.x - 18f, -22f, -10f)
                : player.x > 3f ? player.x - 18f : Mathf.Min(22f, player.x + 18f);
            float dx = x - player.x;
            float forward = Mathf.Sqrt(LaunchDistance * LaunchDistance - dx * dx);
            return Arena(new Vector2(x, player.y + forward));
        }

        // 한 구간이 끝날 때마다 플레이어의 새 위치에서 다음 반경과 옆거리를 잰다.
        // 같은 진입 동작도 전투 중 이동한 만큼 도착 지점, 걸음 수와 시간은 달라진다.
        readonly struct Leg
        {
            public readonly string clip;
            public readonly float side, range, speed;
            public Leg(string clip, float side = 0, float range = 0, float speed = 0)
            {
                this.clip = clip;
                this.side = side;
                this.range = range;
                this.speed = speed;
            }
        }

        static Leg Step(float side, float range, float speed = CruiseSpeed) => new Leg("walk", side, range, speed);
        static Leg Boost(float side, float range) => new Leg("boost", side, range);
        static readonly Leg Brace = new Leg("ready"), Fire = new Leg("ranged");
        // 전진할 때는 한 번에 간격을 좁힌다. 큰 방향 전환은 추진기로, 다음 공격의 짧은 거리 조정만 걸음으로 한다.
        static readonly Leg[] Approach = { Boost(-3f, 43.5f), Step(-1f, SwordRange, 8.8f) };
        static readonly Leg[] FirstSalvo = { Boost(-18f, LaunchDistance), Fire };
        static readonly Leg[] Flank = { Step(-11f, 42.5f, 7.8f), Brace, Step(-6f, SwordRange) };
        static readonly Leg[] WallRun = { Boost(16f, 44.5f), Brace };
        static readonly Leg[] CloseIn = { Boost(21f, 41.5f), Step(12f, FistRange, MaxWalkSpeed) };
        static readonly Leg[] FirstLeap = { Boost(-16f, LaunchDistance), Brace };
        static readonly Leg[] Reversal = { Step(-13f, 41.5f, 8.2f), Fire, Step(-6f, FistRange, MaxWalkSpeed) };
        static readonly Leg[] LastLeap = { Boost(-18f, 46.5f), Brace };
        // 1인 VR에서는 후퇴 뒤 제자리 대기를 없애고 다음 공격 거리로 바로 이동한다.
        static readonly Leg[] VrCloseIn = { Boost(8f, FistRange) };
        static readonly Leg[] VrFlank = { Boost(-7f, SwordRange) };

        void WalkTo(Vector2 target, float speed)
        {
            Enter("walk");
            goal = target;
            float distance = (goal - from).magnitude;
            // 짧은 보정 걸음은 최고 속도에 닿기 전에 감속한다.
            float peak = Mathf.Min(speed, Mathf.Sqrt(distance * WalkAcceleration));
            walkRamp = peak / WalkAcceleration;
            length = distance / peak + walkRamp;
        }

        void Stage(Leg[] sequence)
        {
            route = sequence;
            leg = 0;
            NextLeg();
        }

        void NextLeg()
        {
            while (leg < route.Length)
            {
                var next = route[leg++];
                if (vr && next.clip == "ready") continue;
                if (next.range == 0f)
                {
                    Enter(next.clip);
                    return;
                }
                float x = Mathf.Clamp(player.x + next.side, -22f, 22f);
                float dx = x - player.x;
                float dz = Mathf.Sqrt(next.range * next.range - dx * dx);
                var target = new Vector2(x, Mathf.Clamp(player.y + dz, 14f, 47f));
                if (Act == 2 && Round == 4 && next.clip == "boost") target = LaunchPoint();
                // 이미 크레인 쪽에 있으면 옆으로 살짝 옮기는 동작을 생략한다.
                if ((target - Boss).sqrMagnitude < (CraneRoute ? 16f : 1f)) continue;
                if (next.clip == "walk") WalkTo(target, next.speed);
                else
                {
                    Enter(next.clip);
                    goal = target;
                }
                return;
            }
            route = null;
            PositionForAttack();
        }

        Vector2 StrikePoint(Vector2 origin)
        {
            // 전장 경계에 걸린 만큼 옆거리를 줄여, 비스듬히 돌아오거나 착지해도 반격이 닿게 한다.
            Vector2 target = Arena(player + (origin - player).normalized * Reach);
            float dz = target.y - player.y;
            float dx = Mathf.Sqrt(Mathf.Max(0f, Reach * Reach - dz * dz));
            target.x = Mathf.Clamp(target.x, player.x - dx, player.x + dx);
            return target;
        }

        void PositionForAttack()
        {
            // 이동 중 플레이어가 움직이면 정지 지점에서 다시 거리를 잰다.
            // 원거리 공격도 목표를 좇아 계속 물러나지 않도록 출발 거리에 여유를 둔다.
            bool far = LongAttack;
            Vector2 desired = far ? LaunchPoint() : StrikePoint(Boss);
            bool inRange = far ? Distance >= 38f && Distance <= 51f : Mathf.Abs(Distance - Reach) <= .9f;
            if (inRange || (desired - Boss).sqrMagnitude < .16f)
            {
                Intro = false;
                Enter(Pattern);
                return;
            }
            if (CraneRoute)
            {
                Enter("boost");
                goal = desired;
            }
            else WalkTo(desired, CruiseSpeed);
        }

        void FinishClip()
        {
            if (route != null)
            {
                NextLeg();
                return;
            }
            switch (Clip)
            {
                case "arrival" when Intro:
                    Stage(Approach);
                    return;
                case "fall":
                    Finished = true;
                    return;
                case "hurt" when Extended:
                    Stage(Act == 1 ? (Round == 2 ? FirstSalvo : Round == 3 ? (vr ? VrFlank : Flank) : WallRun)
                        : (Round == 2 ? FirstLeap : Round == 3 ? Reversal : LastLeap));
                    return;
                case "hurt":
                    Enter("boost");
                    goal = LaunchPoint();
                    return;
                case "boost" when Act == 1 && !Extended:
                    Enter("ranged");
                    return;
                case "break":
                    Act = 2;
                    Stage(vr ? VrCloseIn : CloseIn);
                    return;
                case "shoulder":
                    if (AllBlocked) practiceStep = true;
                    break;
            }
            PositionForAttack();
        }

        // VR에서는 마지막 방어를 마치고 사거리에 들어오면 자세를 잡을 때까지 기다린다.
        // 일반 반격 입력은 이 시점부터 두 손을 대신할 수 없다.
        bool TakeOpening(bool pressed) => CounterOpen && (pressed || (vr && FinalOpening));

        // 한 틱에 한 번만 쓰는 추적 표본. 일시 정지 중에도 추적이 끊기면 충전을 지운다.
        public void SetVRPose(FinishPose pose)
        {
            vr = true;
            vrPose = pose;
            if (Finishing && pose == FinishPose.Lost) ResetCharge();
        }

        void ResetCharge()
        {
            FinishTime = 0f;
            pairAge = -1f;
        }

        void TickVRFinish(FinishPose pose, float dt)
        {
            const FinishPose held = FinishPose.Tracking | FinishPose.Held;
            if ((pose & held) != held || (!VRArmed && pose != FinishPose.Ready))
            {
                ResetCharge();
                return;
            }
            if (!VRArmed)
            {
                FinishTime += dt;
                if (FinishTime >= FinishCharge - .00001f) FinishTime = FinishCharge;
                return;
            }

            // 충전을 끝내고 기다리는 시간은 자유다. 한 손이 먼저 뻗은 순간부터만 차이를 잰다.
            if (pairAge >= 0f) pairAge += dt;
            else if ((pose & (FinishPose.LeftOut | FinishPose.RightOut)) != 0) pairAge = 0f;
            if (pairAge > DualStrike.PairSeconds + .00001f) ResetCharge();
            else if (pose == FinishPose.Extended)
            {
                FinishTime = FinishImpact;
                Counter();
            }
        }

        void Counter()
        {
            // The final counter commits both arms. Damage belongs to the impact,
            // never to the input or the start of the wind-up.
            if (Health <= CounterDamage && FinishTime < 0)
            {
                FinishTime = 0;
                return;
            }
            Countered = true;
            Health = Mathf.Max(0f, Health - CounterDamage);
            sincePunch = 0f;
            // 마무리 일격은 제 멈춤이 따로 있다(FinishStop).
            if (vr && Act == 1) Weigh(SwordStop, SwordRecovery, .16f);
            else if (vr && Health > 0f) Weigh(PunchStop, PunchRecovery, .3f);
            if (Health == 0f)
            {
                Enter("fall");
                goal = Arena(Boss - Facing * 17.5f);
            }
            else if (Health == 40f)
            {
                Enter("break");
                // The bind starts inside the point and travels towards the guard.
                var toWall=BrakePoint-player;
                goal = player + toWall.normalized * Mathf.Min(42f,toWall.magnitude-1.5f);
            }
            else
            {
                Enter("hurt");
                if (vr && Act == 2)
                {
                    PunchCount = 1;
                    lastPunch = 0f;
                }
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
            float shift = Clip == "shoulder" && !practiceStep ? Mathf.Min(vr ? 1.85f : 2.7f, PlayerFront - player.y) : 0f;
            retreat = Arena(from - Facing * Mathf.Max(0f, shift));
        }

        // 평지에서는 첫걸음과 마지막 걸음만 가감속하고 가운데는 일정한 보폭을 유지한다.
        float Stride()
        {
            float edge = walkRamp;
            float since = Mathf.Min(Time, length - Time);
            float p = (since < edge ? .5f * since * since / edge : since - .5f * edge) / (length - edge);
            return Time <= length * .5f ? p : 1f - p;
        }

        void UpdatePosition(float dt)
        {
            Vector2 next = Boss;
            if (AllBlocked)
                next = Vector2.Lerp(from, retreat, Ease(motion.hits[HitIndex - 1], motion.open));
            else switch (Clip)
            {
                case "walk":
                    // 플레이어가 길을 막았다가 빠져도 남은 거리를 한 프레임에 따라잡지 않는다.
                    next = Vector2.MoveTowards(Boss, Vector2.Lerp(from, goal, Stride()), MaxWalkSpeed * dt);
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
                    next = Vector2.Lerp(from, goal, Ease(0f, Extended ? 44f / 30f : .97f));
                    break;
                case "break":
                    Vector2 wall = BrakePoint;
                    if (Time < motion.wall)
                        next = Vector2.Lerp(from, wall, Ease(0f, motion.wall));
                    else
                        next = Vector2.Lerp(wall, goal, Ease(Extended ? ReturnStart : motion.wall + .55f, motion.clash));
                    if (Time >= motion.clash)
                    {
                        // First drive, the pilot pushes back, then a second step breaks the lock.
                        float push=3.3f*Ease(motion.clash,Mathf.Lerp(motion.clash,motion.snap,.24f))
                                  -1.2f*Ease(Mathf.Lerp(motion.clash,motion.snap,.24f),Mathf.Lerp(motion.clash,motion.snap,.52f))
                                  +2.4f*Ease(Mathf.Lerp(motion.clash,motion.snap,.62f),motion.snap);
                        next -= (goal-player).normalized*push;
                    }
                    if (Time >= motion.snap) Act = 2;
                    break;
                case "lunge":
                case "jump":
                    if (Time < launch) break;
                    if (!dashed)
                    {
                        dashed = true;
                        goal = StrikePoint(from);
                    }
                    next = Vector2.Lerp(from, goal, Ease(launch, motion.hits[0]));
                    break;
            }

            // 막 전환 때 크레인으로 밀려나는 대각선 경로에서도 두 조종석의 간격을 지킨다.
            Vector2 away = next - player;
            if (away.sqrMagnitude < MinDistance * MinDistance)
                next = player + (away.sqrMagnitude > .001f ? away.normalized : Vector2.up) * MinDistance;
            Boss = next;
            if (Clip != "fall" && !dashed && HitIndex == 0 && NextHit > .35f && (Clip != "ranged" || Time < AimLock))
                Facing = Vector2.MoveTowards(Facing, (player - Boss).normalized, dt * 1.6f).normalized;
        }

        float Ease(float start, float end) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, Time));

        // Animation markers stay in clip seconds. Give the pilot the original
        // response time and shorten the wind-up, regrouping and empty recovery.
        float PlaybackRate()
        {
            if(CounterWindow)return Mathf.Min(1f,(motion.recover-motion.open)/2.1f);
            if(!vr)return 1;
            if(Clip=="break")
            {
                if(Time>=motion.snap)return 1;
                if(Time<motion.wall)return 1.2f;
                return Time<motion.clash-1f?1.75f:1.22f;
            }
            if(Forced)return 1;
            switch(Clip)
            {
                case "arrival":return Extended?2.4f:1.4f;
                case "ready":return 1.9f;
                case "walk":return 1.65f;
                case "boost":return LowBoost ? 2.55f : 1.53f;
                case "ranged":return HitIndex==0?1f:2.1f;
                case "hurt":return Act==1?1.85f:Time<ComboSeconds?1f:2f;
                default:return HitIndex<HitCount?AttackRate:2.3f;
            }
        }

        public void Tick(float dt, Vector2 player, bool guarding, bool counter)
        {
            Blocked = Struck = Whiffed = Countered = Glanced = false;
            if (Finished || !(dt > 0f)) return;
            this.player = player;
            var pose = vrPose;
            vrPose = FinishPose.Lost;
            // A contact belongs to the frame the hand crossed the target.
            // A window opening later in this tick cannot upgrade it to damage.
            bool input=counter;
            if(vr && Act==1 && counter)
            {
                Glanced=!previousPunch && SwordInReach && !CounterOpen;
                counter=!previousPunch && CounterOpen;
            }
            // During the original recoil, accept two fresh gestures. The six
            // possible bonus points stay below one round, preserving the last
            // defence and the two-hand finish even with three perfect chains.
            sincePunch += dt;
            if (counter && !previousPunch && ComboOpen && sincePunch >= PunchInterval)
            {
                lastPunch = Time;
                sincePunch = 0f;
                PunchCount++;
                Health -= 1f;
                Countered = true;
                // 마지막 타격은 깊은 저음에 맞춰 반동이 천천히 풀린다.
                if (vr)
                {
                    if (PunchCount == 3) Weigh(LastPunchStop, LastPunchRecovery, .025f, 1.12f);
                    else Weigh(PunchStop, PunchRecovery, .3f);
                }
            }
            else if (TakeOpening(counter)) Counter();
            previousPunch = input;
            while (dt > 0f && !Finished)
            {
                if (vr && Finishing)
                {
                    TickVRFinish(pose, dt);
                    return;
                }
                if (FinishTime >= 0 && FinishTime < FinishImpact + FinishStop)
                {
                    float end = Finishing ? FinishImpact : FinishImpact + FinishStop;
                    float remaining = end - FinishTime;
                    if (dt < remaining)
                    {
                        FinishTime = Mathf.Min(end, FinishTime + dt);
                        dt = 0;
                    }
                    else
                    {
                        FinishTime = end;
                        dt -= remaining;
                    }
                    if (Finishing && FinishTime >= FinishImpact) Counter();
                    continue;
                }
                // Only hold the opponent. Head tracking, hands, audio and the
                // world-space shock wave continue on the real frame clock.
                if(impactHold>0)
                {
                    float pause=Mathf.Min(dt,impactHold);
                    impactHold-=pause;dt-=pause;
                    continue;
                }
                float rate=PlaybackRate();
                // 반격이 실제로 들어간 직후만 상대의 반동을 늦춘다. 추적과 효과음은 실시간이다.
                if(slowRemaining>0f)
                    rate*=Mathf.SmoothStep(slowFloor,1f,1f-slowRemaining/slowSpan);
                float stop = length;
                if (vr && Clip=="break" && Time<motion.snap) stop=motion.snap;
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
                slowRemaining=Mathf.Max(0f,slowRemaining-slice);
                if (Clip == "fall") FinishTime = FinishImpact + FinishStop + Time;
                UpdatePosition(Clip=="walk" ? slice*rate : slice);
                if (HitIndex < HitCount && Time >= ImpactTime) ResolveHit(guarding);
                if (!Countered && TakeOpening(counter)) Counter();
                if (Time >= length) FinishClip();
            }
        }
    }
}
