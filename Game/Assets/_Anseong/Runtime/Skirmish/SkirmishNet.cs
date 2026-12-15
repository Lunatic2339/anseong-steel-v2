using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>이 PC가 맡은 자리. 호스트 = 메카(P1), 클라이언트 = 공중포대(P2).</summary>
    public enum SkirmishSeat : byte
    {
        Mech,
        Gunner,
    }

    /// <summary>
    /// 서버가 모든 PC에 보내는 교전 상태 한 장. 화면은 이것만 보고 그린다.
    /// 칸을 더하면 <see cref="NetworkSerialize{T}"/>, <see cref="From"/>, <see cref="CopyTo"/> 세 곳을 같이 고친다.
    /// </summary>
    public struct NetSkirmishState : INetworkSerializable
    {
        public const int MaxShells = 8;

        public int Epoch;
        public byte Phase;
        public float Elapsed;
        public Vector3 Mech;
        public float Hull;
        public bool Guarding;
        public Vector3 GuardDirection;
        /// <summary>화면 표시용: 메카 오른팔과 공중포대 포신이 향한 방향.</summary>
        public Vector3 MechAim, GunnerAim;

        public Vector3 Enemy0Position, Enemy1Position;
        public float Enemy0Hp, Enemy1Hp, Enemy0Timer, Enemy1Timer;
        public byte Enemy0Step, Enemy1Step;

        public byte Missiles;
        public sbyte LockTarget;
        public float LockProgress, CannonHeat;
        public bool CannonOverheated;
        public byte Furnace;

        public byte GuardSide;
        public sbyte GruntIndex;
        public Vector3 GruntPosition;
        public float GruntHp, GruntTimer;
        public byte GruntStep, GruntAttack, GruntsDown;
        public bool ShieldOpen, ShieldBroken, SwordBroken;
        public byte Act, GruntSide, GruntLine, GruntBeat, GruntKind, GruntCharge, GruntBreaker;
        public bool GruntRed, GruntBroken, GruntCannonBroken;
        public float GruntCannonHeat, GruntImpactIn, CannonJam, SideStep, GruntPosture, GruntBlock, GruntShake, DashCool, MechTurn;
        public byte Finale;
        public float FinaleProgress;
        public bool FinaleMech, FinaleGunner;
        public byte Stage, Tried, MissFeint, MissBig, MissThrust;
        public bool CannonBounced;
        public float StageTimer, Lift;
        public float StatSeconds, StatTaken, StatGunnerDamage;
        public ushort StatBlocks, StatPerfect, StatDrones;
        public float SlowMotion;
        public float GruntShell, BackHp, BackShell, RebootTimer;
        public bool GruntAiming;
        public Vector3 GruntAim, GruntMuzzle;
        public sbyte BackIndex;
        public Vector3 BackPosition;
        public byte BackStep, RebootsLeft;
        public float WeakTimer, MarkTimer;
        public Vector3 GunnerMark, HeliPost;
        public bool HeliMoved;
        public Vector3 WeakPoint;

        public byte ShellCount;
        public int[] ShellId;
        public byte[] ShellKind;
        public Vector3[] ShellPosition, ShellVelocity;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Epoch); s.SerializeValue(ref Phase); s.SerializeValue(ref Elapsed);
            s.SerializeValue(ref Mech); s.SerializeValue(ref Hull); s.SerializeValue(ref Guarding);
            s.SerializeValue(ref GuardDirection); s.SerializeValue(ref MechAim); s.SerializeValue(ref GunnerAim);
            s.SerializeValue(ref Enemy0Position); s.SerializeValue(ref Enemy1Position);
            s.SerializeValue(ref Enemy0Hp); s.SerializeValue(ref Enemy1Hp);
            s.SerializeValue(ref Enemy0Timer); s.SerializeValue(ref Enemy1Timer);
            s.SerializeValue(ref Enemy0Step); s.SerializeValue(ref Enemy1Step);
            s.SerializeValue(ref Missiles); s.SerializeValue(ref LockTarget);
            s.SerializeValue(ref LockProgress); s.SerializeValue(ref CannonHeat);
            s.SerializeValue(ref CannonOverheated); s.SerializeValue(ref Furnace);
            s.SerializeValue(ref GuardSide); s.SerializeValue(ref GruntIndex); s.SerializeValue(ref GruntPosition);
            s.SerializeValue(ref GruntHp); s.SerializeValue(ref GruntTimer);
            s.SerializeValue(ref GruntStep); s.SerializeValue(ref GruntAttack); s.SerializeValue(ref GruntsDown);
            s.SerializeValue(ref ShieldOpen); s.SerializeValue(ref ShieldBroken); s.SerializeValue(ref SlowMotion);
            s.SerializeValue(ref GruntShell); s.SerializeValue(ref BackHp); s.SerializeValue(ref BackShell); s.SerializeValue(ref RebootTimer);
            s.SerializeValue(ref BackIndex); s.SerializeValue(ref BackPosition); s.SerializeValue(ref BackStep); s.SerializeValue(ref RebootsLeft);
            s.SerializeValue(ref WeakTimer); s.SerializeValue(ref WeakPoint); s.SerializeValue(ref MarkTimer); s.SerializeValue(ref GunnerMark); s.SerializeValue(ref HeliPost); s.SerializeValue(ref HeliMoved);
            s.SerializeValue(ref SwordBroken); s.SerializeValue(ref Act); s.SerializeValue(ref GruntSide);
            s.SerializeValue(ref GruntLine); s.SerializeValue(ref GruntBeat); s.SerializeValue(ref GruntKind); s.SerializeValue(ref GruntCharge); s.SerializeValue(ref GruntRed); s.SerializeValue(ref GruntBroken); s.SerializeValue(ref GruntBreaker); s.SerializeValue(ref GruntCannonHeat); s.SerializeValue(ref GruntCannonBroken);
            s.SerializeValue(ref GruntImpactIn); s.SerializeValue(ref CannonJam); s.SerializeValue(ref SideStep);
            s.SerializeValue(ref GruntPosture); s.SerializeValue(ref GruntBlock); s.SerializeValue(ref GruntShake); s.SerializeValue(ref DashCool); s.SerializeValue(ref MechTurn);
            s.SerializeValue(ref Finale); s.SerializeValue(ref FinaleProgress);
            s.SerializeValue(ref FinaleMech); s.SerializeValue(ref FinaleGunner);
            s.SerializeValue(ref MissFeint); s.SerializeValue(ref MissBig); s.SerializeValue(ref MissThrust); s.SerializeValue(ref CannonBounced);
            s.SerializeValue(ref Stage); s.SerializeValue(ref Tried); s.SerializeValue(ref StageTimer); s.SerializeValue(ref Lift);
            s.SerializeValue(ref StatSeconds); s.SerializeValue(ref StatTaken); s.SerializeValue(ref StatGunnerDamage);
            s.SerializeValue(ref StatBlocks); s.SerializeValue(ref StatPerfect); s.SerializeValue(ref StatDrones);
            s.SerializeValue(ref GruntAiming); s.SerializeValue(ref GruntAim); s.SerializeValue(ref GruntMuzzle);
            s.SerializeValue(ref ShellCount);
            if (ShellCount > MaxShells) ShellCount = MaxShells;
            if (s.IsReader)
            {
                ShellId = new int[ShellCount]; ShellKind = new byte[ShellCount];
                ShellPosition = new Vector3[ShellCount]; ShellVelocity = new Vector3[ShellCount];
            }
            for (int i = 0; i < ShellCount; i++)
            {
                s.SerializeValue(ref ShellId[i]); s.SerializeValue(ref ShellKind[i]);
                s.SerializeValue(ref ShellPosition[i]); s.SerializeValue(ref ShellVelocity[i]);
            }
        }

        public static NetSkirmishState From(SkirmishState st, Vector3 mechAim, Vector3 gunnerAim)
        {
            int count = Mathf.Min(st.shells.Count, MaxShells);
            var net = new NetSkirmishState
            {
                Epoch = st.epoch, Phase = (byte)st.phase, Elapsed = st.elapsed,
                Mech = st.mech, Hull = st.hull, Guarding = st.guarding, GuardDirection = st.guardDirection,
                MechAim = mechAim, GunnerAim = gunnerAim,
                Enemy0Position = st.enemies[0].position, Enemy1Position = st.enemies[1].position,
                Enemy0Hp = st.enemies[0].hp, Enemy1Hp = st.enemies[1].hp,
                Enemy0Timer = st.enemies[0].timer, Enemy1Timer = st.enemies[1].timer,
                Enemy0Step = (byte)st.enemies[0].step, Enemy1Step = (byte)st.enemies[1].step,
                Missiles = (byte)st.missiles, LockTarget = (sbyte)st.lockTarget,
                LockProgress = st.lockProgress, CannonHeat = st.cannonHeat,
                CannonOverheated = st.cannonOverheated, Furnace = (byte)st.furnace,
                GuardSide = (byte)st.guardSide, GruntIndex = (sbyte)st.gruntIndex, GruntPosition = st.gruntPosition,
                GruntHp = st.gruntHp, GruntTimer = st.gruntTimer,
                GruntStep = (byte)st.gruntStep, GruntAttack = (byte)st.gruntAttack, GruntsDown = (byte)st.gruntsDown,
                ShieldOpen = st.shieldOpen, ShieldBroken = st.shieldBroken, SlowMotion = st.slowMotion,
                GruntShell = st.gruntShell, BackHp = st.backHp, BackShell = st.backShell, RebootTimer = st.rebootTimer,
                BackIndex = (sbyte)st.backIndex, BackPosition = st.backPosition, BackStep = (byte)st.backStep, RebootsLeft = (byte)st.rebootsLeft,
                WeakTimer = st.weakTimer, WeakPoint = st.weakPoint, MarkTimer = st.markTimer, GunnerMark = st.gunnerMark, HeliPost = st.heliPost, HeliMoved = st.heliMoved,
                SwordBroken = st.swordBroken, Act = (byte)st.act, GruntSide = (byte)st.gruntSide,
                GruntLine = (byte)st.gruntLine, GruntBeat = st.gruntBeat, GruntKind = st.gruntKind, GruntCharge = st.gruntCharge, GruntRed = st.gruntRed, GruntBroken = st.gruntBroken, GruntBreaker = st.gruntBreaker, GruntCannonHeat = st.gruntCannonHeat, GruntCannonBroken = st.gruntCannonBroken,
                GruntImpactIn = st.gruntImpactIn, CannonJam = st.cannonJam, SideStep = st.sideStep,
                GruntPosture = st.gruntPosture, GruntBlock = st.gruntBlock, GruntShake = st.gruntShake, DashCool = st.dashCool, MechTurn = st.mechTurn,
                Finale = (byte)st.finale, FinaleProgress = st.finaleProgress, FinaleMech = st.finaleMech, FinaleGunner = st.finaleGunner,
                MissFeint = st.missFeint, MissBig = st.missBig, MissThrust = st.missThrust, CannonBounced = st.cannonBounced,
                Stage = (byte)st.stage, Tried = st.tried, StageTimer = st.stageTimer, Lift = st.lift,
                StatSeconds = st.statSeconds, StatTaken = st.statTaken, StatGunnerDamage = st.statGunnerDamage,
                StatBlocks = (ushort)st.statBlocks, StatPerfect = (ushort)st.statPerfect, StatDrones = (ushort)st.statDrones,
                GruntAiming = st.gruntAiming, GruntAim = st.gruntAim, GruntMuzzle = st.gruntMuzzle,
                ShellCount = (byte)count,
                ShellId = new int[count], ShellKind = new byte[count],
                ShellPosition = new Vector3[count], ShellVelocity = new Vector3[count],
            };
            for (int i = 0; i < count; i++)
            {
                var shell = st.shells[i];
                net.ShellId[i] = shell.id; net.ShellKind[i] = (byte)shell.kind;
                net.ShellPosition[i] = shell.position; net.ShellVelocity[i] = shell.velocity;
            }
            return net;
        }

        /// <summary>받은 상태를 화면용 <see cref="SkirmishState"/>에 옮긴다(규칙 계산에는 쓰지 않는다).</summary>
        public void CopyTo(SkirmishState st)
        {
            st.epoch = Epoch; st.phase = (SkirmishPhase)Phase; st.elapsed = Elapsed;
            st.mech = Mech; st.hull = Hull; st.guarding = Guarding; st.guardDirection = GuardDirection;
            st.enemies ??= new[] { new SkirmishEnemy { id = 0 }, new SkirmishEnemy { id = 1 } };
            st.enemies[0].position = Enemy0Position; st.enemies[1].position = Enemy1Position;
            st.enemies[0].hp = Enemy0Hp; st.enemies[1].hp = Enemy1Hp;
            st.enemies[0].timer = Enemy0Timer; st.enemies[1].timer = Enemy1Timer;
            st.enemies[0].step = (EnemyStep)Enemy0Step; st.enemies[1].step = (EnemyStep)Enemy1Step;
            st.missiles = Missiles; st.lockTarget = LockTarget; st.lockProgress = LockProgress;
            st.cannonHeat = CannonHeat; st.cannonOverheated = CannonOverheated; st.furnace = Furnace;
            st.guardSide = (Anseong.Pilot.PilotSide)GuardSide; st.gruntIndex = GruntIndex; st.gruntPosition = GruntPosition;
            st.gruntHp = GruntHp; st.gruntTimer = GruntTimer;
            st.gruntStep = (GruntStep)GruntStep; st.gruntAttack = (GruntAttack)GruntAttack; st.gruntsDown = GruntsDown;
            st.shieldOpen = ShieldOpen; st.shieldBroken = ShieldBroken; st.slowMotion = SlowMotion;
            st.gruntShell = GruntShell; st.backHp = BackHp; st.backShell = BackShell; st.rebootTimer = RebootTimer;
            st.backIndex = BackIndex; st.backPosition = BackPosition; st.backStep = (GruntStep)BackStep; st.rebootsLeft = RebootsLeft;
            st.weakTimer = WeakTimer; st.weakPoint = WeakPoint; st.markTimer = MarkTimer; st.gunnerMark = GunnerMark; st.heliPost = HeliPost; st.heliMoved = HeliMoved;
            st.swordBroken = SwordBroken; st.act = Act; st.gruntSide = (Anseong.Pilot.PilotSide)GruntSide;
            st.gruntLine = (BossLine)GruntLine; st.gruntBeat = GruntBeat; st.gruntKind = GruntKind; st.gruntCharge = GruntCharge; st.gruntRed = GruntRed; st.gruntBroken = GruntBroken; st.gruntBreaker = GruntBreaker; st.gruntCannonHeat = GruntCannonHeat; st.gruntCannonBroken = GruntCannonBroken;
            st.gruntImpactIn = GruntImpactIn; st.cannonJam = CannonJam; st.sideStep = SideStep;
            st.gruntPosture = GruntPosture; st.gruntBlock = GruntBlock; st.gruntShake = GruntShake; st.dashCool = DashCool; st.mechTurn = MechTurn;
            st.finale = (FinaleStep)Finale; st.finaleProgress = FinaleProgress; st.finaleMech = FinaleMech; st.finaleGunner = FinaleGunner;
            st.missFeint = MissFeint; st.missBig = MissBig; st.missThrust = MissThrust; st.cannonBounced = CannonBounced;
            st.stage = (SceneStage)Stage; st.tried = Tried; st.stageTimer = StageTimer; st.lift = Lift;
            st.statSeconds = StatSeconds; st.statTaken = StatTaken; st.statGunnerDamage = StatGunnerDamage;
            st.statBlocks = StatBlocks; st.statPerfect = StatPerfect; st.statDrones = StatDrones;
            st.gruntAiming = GruntAiming; st.gruntAim = GruntAim; st.gruntMuzzle = GruntMuzzle;
            st.shells.Clear();
            for (int i = 0; i < ShellCount; i++)
                st.shells.Add(new SkirmishShell
                {
                    id = ShellId[i], kind = (ShellKind)ShellKind[i],
                    position = ShellPosition[i], velocity = ShellVelocity[i],
                });
        }
    }

    /// <summary>
    /// 빈 자리를 대신하는 단순한 자동 조작. 혼자 헤드셋 하나로 시험할 때와 자동 접속 시험에 쓴다.
    /// 잘하도록 만든 것이 아니라 "상대가 뭔가 하고 있는" 상태를 만드는 용도다.
    /// </summary>
    public static class SkirmishBots
    {
        /// <summary>
        /// 자동 조작의 솜씨(0~1). 1이면 답을 아는 채로 완벽하게 한다(접속 확인용).
        /// 낮추면 사람처럼 실수한다: 반대쪽으로 막고, 큰 내려베기를 미리 막아 버리고, 돌진을 못 피하고, 강한 탄을 빗맞히고, 예고를 흔들 때를 놓친다.
        /// 한 판이 사람에게 얼마나 가는지 어림하려는 것이다(실행 인자 -autoSkill 0.6).
        /// </summary>
        public static float Skill = 1f;

        /// <summary>이번 구간(3초쯤)에 p의 확률로 참. 솜씨와 상관없는 선택(막을까 빠질까)에 쓴다.</summary>
        static bool Chance(SkirmishState st, int salt, float p)
        {
            uint h = (uint)(Mathf.FloorToInt(st.elapsed / 3f) * 73856093) ^ (uint)(salt * 19349663) ^ (uint)(st.epoch * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFF) / 65536f < p;
        }

        /// <summary>이번 공격(3초쯤의 한 구간)에서 잘하는가. 같은 구간에서는 같은 답이 나온다.</summary>
        static bool Good(SkirmishState st, int salt)
        {
            if (Skill >= 1f) return true;
            uint h = (uint)(Mathf.FloorToInt(st.elapsed / 3f) * 73856093) ^ (uint)(salt * 19349663) ^ (uint)(st.epoch * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFF) / 65536f < Skill;
        }

        /// <summary>큰 탄이 오면 그쪽으로 가드, 아니면 G3(없으면 G4)를 쏜다.</summary>
        public static MechInput Mech(SkirmishState st, SkirmishSettings s)
        {
            if (st.GruntAlive && st.finale != FinaleStep.None)
            {
                if (s.Exhibition) return new MechInput
                {
                    guard = st.finale == FinaleStep.Raise || st.finale == FinaleStep.Catch,
                    guardDirection = st.gruntPosition - st.mech,
                    finishPose = st.finale == FinaleStep.Armed ? FinishPose.Extended : FinishPose.Ready
                };
                var toBoss = st.gruntPosition - st.mech;
                toBoss.y = 0f;
                bool one = s.singlePlayer;
                return new MechInput
                {
                    move = one && !SkirmishSession.FinaleNear(st, s) ? toBoss.normalized : Vector3.zero,
                    guard = st.finale == FinaleStep.Catch || one && st.finale == FinaleStep.Together,
                    guardDirection = st.gruntPosition - st.mech, guardSide = Anseong.Pilot.PilotSide.Left,
                    aim = (SkirmishSession.GruntCenter(st, s) - SkirmishSession.Gun(st, s)).normalized,
                    // 사람이 주먹을 내는 빠르기(0.6초에 한 번)로 친다.
                    punchSeq = Mathf.FloorToInt(st.elapsed / 0.15f),
                    punchDamage = st.finale == FinaleStep.Together || one && st.finale == FinaleStep.Open ? 25f : 0f,
                };
            }
            if (st.GruntAlive)
            {
                // 돌격형: 예고가 보이면 오는 쪽으로 막고, 튕겨난 틈에 0.6초마다 잽. 큰 탄이 날아오면 그쪽으로 막는다.
                bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
                var incoming = st.shells.FirstOrDefault(x => x.kind == ShellKind.BigShell);
                // 제자리에 서 있는 적에게는 걸어가서 맞붙는다.
                var toGrunt = st.gruntPosition - st.mech;
                toGrunt.y = 0f;
                bool walk = st.gruntStep == GruntStep.Approach && s.grunts != null && st.gruntIndex < s.grunts.Length
                            && s.grunts[st.gruntIndex].spec.standStill && toGrunt.magnitude > s.grunt.engageDistance - 1f;
                // 보스의 특별한 공격: 답을 아는 채로 한다(속임 베기의 쪽, 큰 내려베기의 때). 돌진은 닿기 1초 전에 옆으로 비킨다.
                var attack = st.gruntAttack;
                bool big = telegraph && attack == GruntAttack.BigSlam;
                bool good = Good(st, 1);
                // 실수: 큰 내려베기를 미리 막아 버린다(틈이 안 난다), 돌진을 못 피한다.
                // 뛰어 내려찍기도 잘할 때는 딱 맞추거나 빠지고, 못할 때는 미리 막아 절반을 맞는다.
                bool jump = telegraph && attack == GruntAttack.JumpSlam, sweep = telegraph && attack == GruntAttack.Sweep;
                // 빠질 수 없을 때(방금 빠졌다)는 딱 맞춰 막는다.
                bool guard = big ? st.gruntImpactIn <= (good ? 0.2f : 1.2f)
                    : jump || sweep ? !good || (st.dashCool > 0f && st.gruntImpactIn <= 0.2f)
                    : telegraph ? attack != GruntAttack.Thrust && attack != GruntAttack.CallSwarm : incoming != null;
                // 포: 보통 탄은 방패를 들고 받는다. 모아 쏜 것은 잘할 때는 닿기 직전에 들어서 되돌려 보내고, 못할 때는 미리 들어서 절반을 맞는다.
                var cannonShell = st.shells.FirstOrDefault(x => x.kind == ShellKind.CannonShell || x.kind == ShellKind.ChargedShell);
                if (cannonShell != null || telegraph && GruntDuel.IsShot(attack))
                {
                    bool chargedShell = cannonShell != null && cannonShell.kind == ShellKind.ChargedShell;
                    float eta = cannonShell != null
                        ? Vector3.Distance(cannonShell.position, SkirmishSession.Chest(st, s)) / Mathf.Max(1f, cannonShell.velocity.magnitude) : 99f;
                    guard = chargedShell ? !good || eta <= 0.2f : telegraph && attack == GruntAttack.ChargedShot ? !good : true;
                }
                bool step = good && telegraph && attack == GruntAttack.Thrust && st.gruntImpactIn <= 1.2f;
                // 모아 돌진: 잘할 때는 빛깔을 본다. 붉은빛이 되면 그때부터 옆으로 걷고(출발 전부터 걷고 있어야 벗어난다), 흰빛인 채로 오면 닿는 순간 쳐낸다. 못할 때는 미리 막아 절반을 맞는다.
                bool rush = telegraph && attack == GruntAttack.Rush;
                bool rushWalk = rush && good && st.gruntRed;
                if (rush) guard = rushWalk ? false : !good || st.gruntImpactIn <= 0.2f;
                var sideways = Vector3.Cross(Vector3.up, toGrunt.normalized) * (Chance(st, 8, 0.5f) ? 1f : -1f);
                bool atShell = incoming != null && !telegraph;
                // 보스가 멀어지면(유인, 밀려남) 걸어서 따라간다. 내려치는 순간에는 서 있는다.
                // 땅 울림: 예고부터 충격이 지나갈 때까지 방패를 든다. 던진 구조물: 잘할 때는 떨어지는 동안 옆으로 걸어 벗어나고, 못할 때는 막아서 절반을 맞는다.
                bool wave = telegraph && attack == GruntAttack.Quake || st.shells.Any(x => x.kind == ShellKind.Shockwave);
                bool wreck = st.shells.Any(x => x.kind == ShellKind.Wreck);
                // 던진 파이프는 방패로 받는다.
                bool pipe = st.shells.Any(x => x.kind == ShellKind.Pipe);
                if (wave || pipe) guard = true;
                else if (wreck) guard = !good;
                bool wreckWalk = wreck && good && !wave;
                bool follow = !rush && st.gruntStep != GruntStep.Strike && st.gruntStep != GruntStep.Approach && toGrunt.magnitude > s.grunt.engageDistance + 3f;
                // 세 번에 한 번쯤은 보통 일격을 막지 않고 뒤로 확 빠져서 헛치게 한다(빠지기가 있는 장면에서만).
                bool dash = s.dashDistance > 0f && good && telegraph && (attack == GruntAttack.Slam || attack == GruntAttack.Swing)
                            && st.gruntImpactIn <= 0.45f && Chance(st, 5, 0.34f);
                // 회전 베기는 닿기 직전에 뒤로 빠지고, 뛰어 내려찍기는 뛰어오른 뒤에 그 자리를 벗어난다.
                dash |= s.dashDistance > 0f && good && st.dashCool <= 0f && (sweep && st.gruntImpactIn <= 0.5f || jump && st.gruntStep == GruntStep.Strike && st.gruntImpactIn <= 0.7f);
                if (dash) guard = false;
                return new MechInput
                {
                    dash = dash,
                    move = wreckWalk ? sideways : rushWalk ? sideways
                        : walk || follow && !dash ? toGrunt.normalized : step ? Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.left : Vector3.zero,
                    guard = guard,
                    guardDirection = atShell ? incoming.position - SkirmishSession.Chest(st, s) : st.gruntPosition - st.mech,
                    // 실수: 반대쪽으로 막는다.
                    guardSide = good ? st.gruntSide : st.gruntSide == Anseong.Pilot.PilotSide.Left ? Anseong.Pilot.PilotSide.Right : Anseong.Pilot.PilotSide.Left,
                    aim = (SkirmishSession.GruntCenter(st, s) - SkirmishSession.Gun(st, s)).normalized,
                    // 서툴수록 틈에 덜 친다(0.6초마다 → 1초마다).
                    punchSeq = Mathf.FloorToInt(st.elapsed / Mathf.Lerp(1f, 0.6f, Skill)), punchDamage = st.gruntStep == GruntStep.Stagger ? 25f : 0f,
                    leftPunch = s.Exhibition && st.swordBroken && !guard && (st.statHits & 1) != 0,
                };
            }
            if (st.stage == SceneStage.Setup)
            {
                // 준비: 왼쪽으로 막고, 오른쪽으로 막고, 검을 휘두르고, 옆으로 한 걸음, 뒤로 확 빠지기.
                float t = st.stageTimer;
                return new MechInput
                {
                    dash = !s.Exhibition && t > 5f && t < 5.3f,
                    guard = t < 2f, guardDirection = Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.forward,
                    guardSide = t < 1f ? Anseong.Pilot.PilotSide.Left : Anseong.Pilot.PilotSide.Right,
                    punchSeq = t > 2f ? 1 : 0, punchDamage = 25f,
                    // 옆으로 한 걸음(튕기기)이 있는 장면이면 짧게, 걸어 다니는 장면이면 1초 걸었다가 돌아온다.
                    move = s.Exhibition ? Vector3.zero : t > 2.5f && t < (s.sideStepDistance > 0f ? 2.8f : 3.5f) ? Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.right
                        : s.sideStepDistance <= 0f && t >= 3.5f && t < 4.5f ? Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.left : Vector3.zero,
                };
            }
            var shell = st.shells.FirstOrDefault(x => x.kind == ShellKind.BigShell);
            int target = st.enemies[SkirmishSession.G3].Alive ? SkirmishSession.G3 : SkirmishSession.G4;
            return new MechInput
            {
                guard = shell != null,
                guardDirection = shell != null ? shell.position - SkirmishSession.Chest(st, s) : Vector3.forward,
                fire = shell == null && st.enemies[target].Alive,
                aim = (SkirmishSession.Center(st, s, target) - SkirmishSession.Gun(st, s)).normalized,
            };
        }

        /// <summary>G4(없으면 G3)를 기관포로 쏜다. 요격과 미사일은 쓰지 않는다.</summary>
        public static GunnerInput Gunner(SkirmishState st, SkirmishSettings s)
        {
            if (st.GruntAlive && SkirmishSettings.IsBoss(s, st.gruntIndex))
            {
                // 보스: 튕겨난 틈에는 가슴을 쏘고, 그 밖에는 날아오는 자폭 드론을 쏜다.
                var chest = (SkirmishSession.GruntCenter(st, s) - s.gunnerPost).normalized;
                if (st.finale != FinaleStep.None)
                {
                    // 마무리: 가슴의 표시를 쏘고, 같이 끝낼 때는 지시기 버튼을 누르고 있는다.
                    var mark = (st.weakPoint - s.gunnerPost).normalized;
                    return new GunnerInput { fire = st.finale == FinaleStep.Open, aim = mark, pointer = mark, lockHeld = st.finale == FinaleStep.Together };
                }
                if (st.gruntStep == GruntStep.Stagger)
                {
                    // 틈: 강한 탄이 있으면 스캔해서(틈에는 금방 끝난다) 약점이 뜨면 놓아 꽂는다. 그동안 포도 쏜다.
                    if (st.missiles > 0 && st.weakTimer > 0f)
                    {
                        // 실수: 약점이 아니라 가슴께를 보고 놓아 버린다(빗나가고 한 발이 준다).
                        var weak = ((Good(st, 2) ? st.weakPoint : SkirmishSession.GruntCenter(st, s) + Vector3.up * 14f) - s.gunnerPost).normalized;
                        return new GunnerInput { fire = true, aim = weak, pointer = weak, lockHeld = false };
                    }
                    return new GunnerInput { fire = true, aim = chest, pointer = chest, lockHeld = st.missiles > 0 };
                }
                var drone = st.shells.FirstOrDefault(x => x.kind == ShellKind.BigShell);
                if (drone == null)
                {
                    // 드론이 없으면 보스가 대검을 든 동안 퍼부어 예고를 흔든다.
                    bool raised = Good(st, 3) && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold) && st.gruntShake < 1f
                        && (st.gruntAttack == GruntAttack.Slam || st.gruntAttack == GruntAttack.Swing || st.gruntAttack == GruntAttack.BigSlam || st.gruntAttack == GruntAttack.Feint);
                    return new GunnerInput { fire = raised, aim = chest, pointer = chest };
                }
                var at = (drone.position - s.gunnerPost).normalized;
                return new GunnerInput { fire = true, aim = at, pointer = chest };
            }
            if (st.stage == SceneStage.Setup)
            {
                // 준비: 제자리에 닿으면 아직 안 맞힌 폐차를 차례로 쏜다.
                for (int i = 0; st.lift >= 1f && s.wrecks != null && i < s.wrecks.Length && i < 3; i++)
                {
                    if ((st.tried & (SkirmishState.TryWreck << i)) != 0) continue;
                    var at = (s.wrecks[i] + Vector3.up * 2f - s.gunnerPost).normalized;
                    return new GunnerInput { fire = true, aim = at, pointer = at };
                }
                return new GunnerInput { aim = Vector3.forward, pointer = Vector3.forward };
            }
            if (st.stage == SceneStage.Drones)
            {
                // 자폭 드론 장면: 날아오는 것을 쏜다.
                var coming = st.shells.FirstOrDefault(x => x.kind == ShellKind.BigShell);
                var at = coming != null ? (coming.position - s.gunnerPost).normalized : Vector3.forward;
                return new GunnerInput { fire = coming != null, aim = at, pointer = at };
            }
            if (st.GruntAlive && st.gruntStep == GruntStep.Guard)
            {
                // 가드를 굳힌 돌격형을 쏴서 연다.
                var open = (SkirmishSession.GruntCenter(st, s) - s.gunnerPost).normalized;
                return new GunnerInput { fire = true, aim = open, pointer = open };
            }
            int target = st.enemies[SkirmishSession.G4].Alive ? SkirmishSession.G4 : SkirmishSession.G3;
            var aim = (SkirmishSession.Center(st, s, target) - s.gunnerPost).normalized;
            return new GunnerInput { fire = st.enemies[target].Alive, aim = aim, pointer = aim };
        }
    }
}
