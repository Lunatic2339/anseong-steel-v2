using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>실제 지면 이동만 담당한다. 조종석의 관성과 머리 추적은 별도다.</summary>
    public struct MechSlide
    {
        Vector3 direction;
        float distance, duration, age;
        public bool Active => duration > 0f && age < duration;
        public Vector3 Direction => direction;
        public float Duration => duration;
        public float Progress => duration > 0f ? Mathf.Clamp01(age / duration) : 0f;

        public static float Metres(GruntAttack attack, bool blocked)
        {
            switch (attack)
            {
                case GruntAttack.Kick: return blocked ? 2f : 5f;
                case GruntAttack.BigSlam:
                case GruntAttack.JumpSlam: return blocked ? 3f : 7f;
                case GruntAttack.Sweep: return blocked ? 3f : 6f;
                case GruntAttack.Thrust:
                case GruntAttack.Rush: return blocked ? 4f : 10f;
                case GruntAttack.ChargedShot: return blocked ? 1f : 4f;
                case GruntAttack.Shot: return 0f;
                default: return blocked ? 0f : 2f;
            }
        }

        public bool Start(Vector3 away, float metres, bool headset, float scale, bool clash = false, bool boss = false)
        {
            if (Active) return false;
            direction = SkirmishMath.Flat(away);
            distance = (headset ? Mathf.Min(2.4f, metres * 0.35f) : metres) * Mathf.Clamp01(scale);
            if (direction == Vector3.zero || distance < 0.01f) return false;
            // 가속과 제동 양쪽 끝의 속도가 0. 헤드셋에서는 밀리는 최고 속도도 제한한다.
            if (boss) duration = Mathf.Min(2.4f, 0.8f + distance * 0.036f);
            else if (clash) duration = 1.9f;
            else duration = headset ? Mathf.Max(0.95f, distance * 0.75f) : 0.65f + distance * 0.075f;
            age = 0f;
            return true;
        }

        public Vector3 Travel(float dt)
        {
            if (!Active || dt <= 0f) return Vector3.zero;
            float before = Mathf.SmoothStep(0f, distance, Progress);
            age = Mathf.Min(age + dt, duration);
            return direction * (Mathf.SmoothStep(0f, distance, Progress) - before);
        }
    }

    public sealed partial class SkirmishSession
    {
        // 서버에서 매 프레임 실제 로컬 착용 여부를 알려 준다. 규칙 시험은 XR 런타임에 의존하지 않는다.
        public bool Headset { get; set; }
        MechSlide slide;
        float braceLeft;
        bool pushedInLine;
        Vector3 slideStart;

        void Push(Vector3 away, float metres, bool clash = false)
        {
            var st = State;
            if (!Settings.Exhibition || st.stage != SceneStage.Fight || st.finale != FinaleStep.None ||
                st.hull <= 0f || dashLeft > 0f || (!clash && braceLeft > 0f)) return;
            if (!slide.Start(away, metres, Headset, Settings.pushScale, clash)) return;
            slideStart = home;
            braceLeft = 2.4f;
            st.sliding = true;
            Emit(SkirmishEventKind.MechSliding, clash ? 1 : 0, home, home + slide.Direction);
        }

        void MeleePush(GruntAttack attack, bool blocked)
        {
            if (pushedInLine || !Settings.Exhibition) return;
            float metres = MechSlide.Metres(attack, blocked);
            if (metres <= 0f) return;
            pushedInLine = true;
            Push(home - grunt.Position, metres);
        }

        void SlideStep(float dt)
        {
            braceLeft = Mathf.Max(0f, braceLeft - dt);
            if (!slide.Active) return;
            var step = Settings.pushScale > 0f ? slide.Travel(dt) : Vector3.zero;
            var to = home + step;
            Inside(Settings, to, out float x, out float z);
            var next = new Vector3(x, home.y, z);
            bool edge = (next - to).sqrMagnitude > 1e-7f;
            // 막아 낸 뒤의 반격 거리와 힘겨루기의 검 접점을 유지한다.
            if (grunt != null) grunt.FollowSlide(next - home);
            home = next;
            if (!slide.Active || edge || Settings.pushScale <= 0f)
            {
                slide = default;
                State.sliding = false;
                Emit(SkirmishEventKind.MechBraced, edge ? 1 : 0, slideStart, home);
            }
        }

        Vector3 Pursue(Vector3 move)
        {
            if (State.pursuit == 0 || grunt == null) return move;
            var gap = grunt.Position - home;
            gap.y = 0f;
            var forward = gap.normalized;
            if (Vector3.Dot(move.normalized, forward) < 0.65f) return move;
            // 앞으로 밀었을 때만 도와준다. 스틱을 놓거나 옆으로 움직이면 직접 조종한다.
            float stop = Settings.grunt.engageDistance + 3f;
            return forward * Mathf.Min(move.magnitude, Mathf.Clamp01((gap.magnitude - stop) / 8f));
        }
    }

    public sealed partial class GruntDuel
    {
        // 고로 앞 → 크레인 쪽 통로 → 벽돌 공장 앞. 목적지는 한 번만 잡고 추격하는 동안 더 멀리 옮기지 않는다.
        public int Pursuit { get; private set; }
        bool crossedYard;
        Vector3 fallbackPoint;
        bool CanTravel => Exhibition != null && Exhibition.arenaZones != null && Exhibition.arenaZones.Length > 0
            && Spec.onlyDoc == BossLine.None && Spec.plantFeet;

        bool PickDestination(int leg)
        {
            if (!CanTravel) return false;
            var facing = Quaternion.Euler(0f, Exhibition.mechYaw, 0f);
            // 추격하지 않은 경우 두 번째 돌진은 원래 고로를 등지고 들어온다.
            // 앞서 따라온 경우에는 벽돌 공장 쪽으로 이어 간다. 기체나 카메라는 돌리지 않는다.
            bool nearStart = Vector3.Distance(lastRobot, Exhibition.mechStart) < 25f;
            var landmark = Exhibition.mechStart + facing * (leg == 1 ? new Vector3(15f, 0f, 72f)
                : nearStart ? new Vector3(-33f, 0f, 65f) : new Vector3(-17f, 0f, 125f));
            var to = landmark - Position;
            to.y = 0f;
            var away = SkirmishMath.Flat(Position - lastRobot);
            // 이미 옆이나 뒤로 돌아갔다면 플레이어를 가로질러 달리지 않는다.
            if (to.magnitude < 14f || Vector3.Dot(away, to.normalized) < 0.25f) return false;
            var retreat = Vector3.RotateTowards(away, to.normalized, 0.85f, 0f);
            var goal = Position + retreat * Mathf.Min(leg == 1 ? 54f : 48f, to.magnitude);
            fallbackPoint = Bounds != null ? Bounds(goal) : goal;
            if ((fallbackPoint - Position).sqrMagnitude < 100f) return false;
            Pursuit = leg;
            return true;
        }

        bool StartPursuit()
        {
            if (crossedYard || !CanTravel || Hp > MaxHp * 0.7f || Hp <= MaxHp * Spec.variantsAt) return false;
            if (!PickDestination(1))
            {
                // 긴 싸움으로 서로의 위치가 바뀌었다면 현재 서 있는 쪽 통로를 쓴다.
                // 플레이어를 가로지를 필요가 있다면 다음 공격을 마치고 다시 시도한다.
                var away = SkirmishMath.Flat(Position - lastRobot);
                var lane = Quaternion.Euler(0f, Exhibition.mechYaw, 0f) * Vector3.forward;
                if (Vector3.Dot(lane, away) < 0f) lane = -lane;
                var goal = Position + Vector3.RotateTowards(away, lane, 0.85f, 0f) * 48f;
                fallbackPoint = Bounds != null ? Bounds(goal) : goal;
                if ((fallbackPoint - Position).sqrMagnitude < 100f || Vector3.Dot(fallbackPoint - Position, away) <= 0f)
                    return false;
                Pursuit = 1;
            }
            crossedYard = true;
            if (CannonBroken) ForceAt(50f, GruntAttack.Throw, GruntAttack.Slam);
            else ForceAt(50f, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slam);
            return true;
        }

        internal void FollowSlide(Vector3 shift)
        {
            if (Driven || passed || (Step != GruntStep.Stagger && BreakerAt != BreakerStage.Clash)) return;
            var next = Position + shift;
            Position = Bounds != null ? Bounds(next) : next;
        }

        public bool Driven => drive.Active;
        MechSlide drive;
        const float BodyHeight = 16f;
        bool lastStand, hitWall;
        internal Vector3 WallPoint { get; private set; }
        internal Vector3 DriveOrigin { get; private set; }

        // 네 번째 주먹, 또는 연타를 못 한 사람의 마지막 20% 진입 타격. 한 틈에 한 번만.
        bool droveThisOpening;
        void DriveBack()
        {
            if (Exhibition == null || FistCounterDistance <= 0f || Step != GruntStep.Stagger ||
                droveThisOpening || Hp <= HpFloor || passed) return;
            bool low = Hp <= MaxHp * 0.2f;
            if (!HeavyHit && (!low || lastStand)) return;
            lastStand |= low;
            HeavyHit = droveThisOpening = true;
            var away = SkirmishMath.Flat(Position - lastRobot);
            if (away == Vector3.zero) return;
            DriveOrigin = Position;
            var axis = away;
            float travel = 8f;
            hitWall = false;
            // 실제로 닿는 건물만 사용한다. 전방 부채꼴에서 가장 정면에 가까운 벽을 찾는다.
            for (int i = 0; i < 19 && CanTravel && ArenaWreck.Ray != null; i++)
            {
                float angle = (i % 2 == 0 ? -1f : 1f) * ((i + 1) / 2) * 5f;
                var dir = Quaternion.Euler(0f, angle, 0f) * away;
                // 고로의 하부는 비어 있어 다리와 몸통 높이의 첫 접촉을 함께 확인한다.
                float wall = 56f;
                Vector3 contact = Vector3.zero;
                for (int level = -2; level <= 1; level++)
                {
                    var origin = Position + Vector3.up * (BodyHeight + level * 4f);
                    float distance = ArenaWreck.Distance(origin, dir, wall);
                    if (distance <= 0f) continue;
                    contact = origin + dir * distance;
                    wall = distance;
                }
                if (contact == Vector3.zero || wall <= 6.1f) continue;
                var end = Position + dir * (wall - 6f);
                // 맵의 보행선과 기존 건물 사이에 안전 여백이 있다. 충돌하는 보스만 여백에 들어갔다가 걸어 나온다.
                if (Bounds != null && (Bounds(end) - end).sqrMagnitude > 16f * 16f) continue;
                WallPoint = contact;
                hitWall = true;
                travel = wall - 6f;
                axis = dir;
                break;
            }
            recoilLeft = 0f;
            postureBroke = false;
            drive.Start(axis, travel, false, 1f, boss: true);
            Timer = drive.Duration;
            Emit(GruntEventKind.Driven);
        }

        bool AdvanceDrive(float dt)
        {
            if (!Driven) return false;
            var next = Position + drive.Travel(dt);
            Position = !hitWall && Bounds != null ? Bounds(next) : next;
            Timer = Mathf.Max(0.01f, Timer - dt);
            if (Driven) return true;
            Emit(GruntEventKind.Braced, hitWall ? 1f : 0f);
            // 밀려난 자리에서 다음 동작을 고르지 않고 먼저 주먹이 닿을 거리로 걸어온다.
            Step = GruntStep.Approach;
            sprinting = false;
            planned.Clear();
            Line = BossLine.None;
            return true;
        }
    }
}
