using System.Collections.Generic;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// Z2 교전 규칙. 서버(호스트)만 돌린다. MonoBehaviour·네트워크와 분리된 순수 클래스.
    /// G3는 메카에게 큰 탄을 쏘고, G4는 자리를 잡고 고로를 포격한다.
    /// 공중포대는 기관포로 직접 쏘거나 큰 탄을 요격하고, 미사일을 누구에게 쓸지 고른다.
    /// 같은 입력을 같은 순서로 넣으면 항상 같은 결과가 나온다(난수 없음).
    /// </summary>
    public sealed partial class SkirmishSession
    {
        public const int G3 = 0, G4 = 1;
        /// <summary>강한 탄(미사일)이 맞붙은 적(보스)을 잠갔을 때의 표적 번호.</summary>
        public const int GruntTarget = 2;
        /// <summary>빗나간 강한 탄: 표적 없이 곧게 날아가다 사라진다.</summary>
        const int NoTarget = -2;

        public readonly SkirmishSettings Settings;
        public SkirmishState State { get; private set; }
        /// <summary>마지막 Tick에서 일어난 일.</summary>
        public readonly List<SkirmishEvent> Events = new List<SkirmishEvent>();

        MechInput mech;
        GunnerInput gunner;
        float mechGunCooldown, cannonCooldown;
        bool lockWasHeld, lockCancelled;
        int nextShellId;
        GruntDuel grunt;
        float gruntWait;
        int lastPunchSeq;
        Vector3 mechVelocity, dashDirection;
        float dashLeft, dashCool, dashDuration, dashMetres;
        bool smoothDash;
        bool dashWas, turning;
        bool shieldBreakPending;
        GruntDuel back;         // 뒤에서 기다리는 돌격형
        int nextWave;           // 다음에 내보낼 돌격형 번호
        bool waveShellDone;     // 맞붙을 적의 "지나가면 한 발"을 이미 쐈는가
        float finaleTimer, finaleWait, finaleWind;   // 마무리: 단계가 끝날 때까지, 그 단계에서 기다린 시간, P1의 주먹이 유효한 남은 시간
        float fightSeconds;     // 보스와 맞붙은 뒤 흐른 실제 초
        bool finaleComing;      // 마무리를 시작할 때가 됐는데 보스가 멀다: 들어오는 중
        float real;             // 이번 틱의 실제 초(느린 시간과 상관없음)
        bool actEnded;          // 맞붙은 적의 체력이 endAtHp까지 내려가 싸움이 끝남
        float droneTimer;       // 다음 자폭 드론까지 남은 초
        int weakIndex = -1;     // 지금(또는 마지막으로) 표시된 약점 번호. 스캔할 때마다 다음 것으로 넘어간다
        bool scanSpent;         // 약점 표시가 시간이 다 돼 꺼짐. 버튼을 놓았다가 다시 눌러야 스캔한다
        int startAct;           // 재기동 뒤에 다시 시작할 막. 0이면 처음부터
        Vector3 home;           // 옆으로 비키기 전의 로봇 자리. 적은 이 자리를 보고 선다
        float stepTime = -1f;   // 옆으로 한 걸음을 시작한 뒤 흐른 초. 안 하는 중이면 음수
        int stepSign;
        bool stepHeld;          // 스틱이 아직 옆으로 넘어가 있다(한 번 튕길 때 한 걸음만)

        /// <summary>P2가 없을 때 true. 돌격형의 가드가 스스로 더 빨리 풀린다.</summary>
        public bool Solo;
        /// <summary>지금 나와 있는 돌격형의 규칙(서버 전용). 없으면 null.</summary>
        public GruntDuel Grunt => grunt;
        /// <summary>뒤에서 기다리는 돌격형(서버 전용). 없으면 null.</summary>
        public GruntDuel WaitingGrunt => back;

        public SkirmishSession(SkirmishSettings settings = null)
        {
            Settings = settings ?? new SkirmishSettings();
            // 이전에 저장한 씬의 출발·제동 기본값도 새 시연에 맞춘다.
            if (Settings.Exhibition)
            {
                if (Mathf.Approximately(Settings.mechAccelSeconds, 0.7f)) Settings.mechAccelSeconds = 1f;
                if (Mathf.Approximately(Settings.mechStopSeconds, 0.45f)) Settings.mechStopSeconds = 0.8f;
            }
            // 헬기의 처음 자리를 적어 두고, 새 판은 늘 거기서 시작한다.
            if (!Settings.gunnerHomeSet) { Settings.gunnerHome = Settings.gunnerPost; Settings.gunnerHomeSet = true; }
            Settings.gunnerPost = Settings.gunnerHome;
            State = NewState(1);
            home = State.mech;
        }

        SkirmishState NewState(int epoch)
        {
            var s = Settings;
            var first = s.rangedEnemies ? EnemyStep.Advance : EnemyStep.Dead;
            return new SkirmishState
            {
                epoch = epoch,
                mech = s.mechStart,
                hull = s.mechHull,
                missiles = s.missiles,
                furnace = s.furnaceHits,
                rebootsLeft = s.reboots,
                enemies = new[]
                {
                    new SkirmishEnemy { id = G3, position = s.g3Start, hp = s.rangedEnemies ? s.g3Hp : 0f, step = first },
                    new SkirmishEnemy { id = G4, position = s.g4Start, hp = s.rangedEnemies ? s.g4Hp : 0f, step = first },
                },
            };
        }

        /// <summary>처음 상태로 되돌린다. 날아가던 탄도 사라지고 두 사람 모두 다시 준비해야 한다.</summary>
        public void Reset()
        {
            State = NewState(State.epoch + 1);
            Events.Clear();
            mech = default;
            gunner = default;
            mechGunCooldown = cannonCooldown = 0f;
            lockWasHeld = lockCancelled = false;
            grunt = null;
            gruntWait = 0f;
            lastPunchSeq = 0;
            bossTouch = default;
            dashLeft = dashCool = 0f;
            slide = default;
            pushedInLine = false;
            braceLeft = 0f;
            dashWas = turning = false;
            lastStrikeSeq = 0;
            mechVelocity = Vector3.zero;
            shieldBreakPending = false;
            back = null;
            nextWave = 0;
            waveShellDone = false;
            actEnded = false;
            introLaunched = 0; introGap = 0f; introRetried = false;
            tallyHull = -1f; setupDone = 0f; calibrated = false;
            finaleTimer = finaleWait = finaleWind = fightSeconds = 0f;
            finaleComing = false;
            droneTimer = 0f;
            weakIndex = -1;
            scanSpent = false;
            missileTimer = 0f;
            startAct = 0;
            home = State.mech;
            stepTime = -1f;
            stepHeld = false;
        }

        /// <summary>재기동이 끝났을 때: 그 장면의 적과 탄을 처음으로 돌리고 로봇 내구도를 100으로. 재기동 횟수는 되돌리지 않는다. 보스전은 하던 막의 처음으로 돌아간다.</summary>
        void RestartScene()
        {
            var old = State;
            int left = old.rebootsLeft;
            Reset();
            // 앞 장면에서 졌으면 자폭 드론 장면의 처음으로, 보스전에서 졌으면 하던 막의 처음으로.
            if (old.stage != SceneStage.None)
            {
                State.stage = old.stage == SceneStage.Fight ? SceneStage.Fight : AfterSetup;
                State.lift = 1f;
                State.tried = SkirmishState.TryAll;
                introLaunched = 0; introGap = 1.5f;
            }
            // 결과 화면의 기록은 재기동해도 이어 간다.
            State.statSeconds = old.statSeconds; State.statBlocks = old.statBlocks; State.statPerfect = old.statPerfect;
            State.missFeint = old.missFeint; State.missBig = old.missBig; State.missThrust = old.missThrust; State.cannonBounced = old.cannonBounced;
            State.statTaken = old.statTaken; State.statDrones = old.statDrones; State.statGunnerDamage = old.statGunnerDamage;
            State.statHits = old.statHits; State.statReboots = old.statReboots;
            startAct = old.act;
            var st = State;
            st.rebootsLeft = left;
            st.mechReady = old.mechReady; st.gunnerReady = old.gunnerReady;
            st.phase = SkirmishPhase.Fighting;
            if (Settings.restartElsewhere) st.mech = home = Settings.mechRestart;
            Emit(SkirmishEventKind.SceneRestarted, -1, st.mech, st.mech);
        }

        /// <summary>아군 드론이 돌격형을 멈춰 세운다. index는 돌격형 번호. 맞붙은 적도 기다리는 적도 된다. 그 번호의 적이 없으면 false.</summary>
        public bool FreezeGrunt(int index, float seconds)
        {
            var st = State;
            var target = grunt != null && grunt.Alive && st.gruntIndex == index ? grunt
                : back != null && st.backIndex == index ? back : null;
            if (target == null) return false;
            target.Freeze(seconds);
            if (target == grunt) CopyGrunt(); else CopyBack();
            return true;
        }

        /// <summary>
        /// 차폐판을 부순다(장면 6의 보스 두 손 내려찍기가 부른다). 다음 틱에 반영되고 <see cref="SkirmishEventKind.ShieldBroken"/>이 한 번 나온다.
        /// 부서진 뒤에도 막기 판정은 같다(같은 왼팔, 같은 자리).
        /// </summary>
        public void BreakShield() => shieldBreakPending = true;

        public void SetReady(bool mechReady, bool gunnerReady)
        {
            State.mechReady = mechReady;
            State.gunnerReady = gunnerReady;
            if (State.phase == SkirmishPhase.Waiting && mechReady && gunnerReady) State.phase = SkirmishPhase.Fighting;
        }

        public void SetMech(MechInput input) => mech = input;
        /// <summary>근접 공격을 닿음으로 판정한다(GruntDuel.ContactRules). 화면의 판정 상자가 준비됐을 때만 켠다.</summary>
        public bool ContactRules;
        BossTouch bossTouch;
        /// <summary>화면이 잰 보스 공격의 닿음(BossMotion.TakeTouch). 다음 틱에 보스에게 넘긴다.</summary>
        public void SetBossTouch(BossTouch touch) { if (bossTouch.blade == TouchKind.None) { bossTouch.blade = touch.blade; bossTouch.bladePart = touch.bladePart; bossTouch.bladePoint = touch.bladePoint; } if (bossTouch.leg == TouchKind.None) { bossTouch.leg = touch.leg; bossTouch.legPart = touch.legPart; bossTouch.legPoint = touch.legPoint; } }
        /// <summary>지금 보스(없으면 null). 확인 도구가 닿음 판정의 결과를 읽는다.</summary>
        public GruntDuel Boss => grunt;
        public void SetGunner(GunnerInput input) => gunner = input;

        public Vector3 MechChest => Chest(State, Settings);
        public Vector3 MechGun => Gun(State, Settings);
        public Vector3 EnemyCenter(int id) => Center(State, Settings, id);
        public Vector3 EnemyMuzzle(int id) => Muzzle(State, Settings, id);

        // 상태만 있는 쪽(클라이언트 화면, 자동 조작)도 같은 위치 계산을 쓴다.
        public static Vector3 Chest(SkirmishState state, SkirmishSettings s) => state.mech + Vector3.up * s.mechChestHeight;
        public static Vector3 Gun(SkirmishState state, SkirmishSettings s) => state.mech + Vector3.up * s.mechGunHeight;
        public static Vector3 Center(SkirmishState state, SkirmishSettings s, int id) => state.enemies[id].position + Vector3.up * (s.enemyHeight * 0.5f);
        public static Vector3 Muzzle(SkirmishState state, SkirmishSettings s, int id) => state.enemies[id].position + Vector3.up * s.enemyMuzzleHeight;
        /// <summary>P2의 헬기(사수의 눈)가 지금 있는 자리. 준비 장면에서 로봇 발 옆에서 제자리까지 일정한 빠르기로 떠오른다.</summary>
        public static Vector3 GunnerAt(SkirmishState state, SkirmishSettings s) =>
            s.intro ? Vector3.Lerp(s.gunnerStart, s.gunnerPost, Mathf.Clamp01(state.lift)) : s.gunnerPost;
        public static Vector3 GruntCenter(SkirmishState state, SkirmishSettings s) => state.gruntPosition + Vector3.up * (s.gruntHeight * 0.5f);

        public void Tick(float dt)
        {
            Events.Clear();
            var st = State;
            if (st.phase == SkirmishPhase.Rebooting && dt > 0f)
            {
                st.rebootTimer -= dt;
                if (st.rebootTimer <= 0f) RestartScene();
                return;
            }
            if (st.phase != SkirmishPhase.Fighting || dt <= 0f) return;

            // 딱 맞춰 막은 직후에는 세상의 시간이 느리게 흐른다. 로봇의 이동만은 평소 속도다(눈이 타고 있는 몸의 속도가 갑자기 바뀌면 멀미가 난다).
            float world = dt;
            real = dt;
            if (st.slowMotion > 0f)
            {
                float slow = Mathf.Min(dt, st.slowMotion);
                world = slow * Settings.perfectSlowScale + (dt - slow);
                st.slowMotion -= slow;
            }
            st.elapsed += world;

            MoveMech(dt);
            if (shieldBreakPending)
            {
                shieldBreakPending = false;
                if (!st.shieldBroken)
                {
                    st.shieldBroken = true;
                    st.shieldOpen = false;
                    Emit(SkirmishEventKind.ShieldBroken, -1, MechChest, MechChest);
                }
            }
            TickGrunt(world);
            TickEnemy(st.enemies[G3], world);
            TickEnemy(st.enemies[G4], world);
            MechGunFire(world);
            CannonFire(world);
            MissileLock(world);
            TickShells(world);
            Tally(dt);
            Resolve();
        }

        float tallyHull = -1f;
        bool calibrated;
        // 새 판에서 보정을 시작한 뒤 받은 완료 신호만 인정한다.
        public void CompleteCalibration()
        {
            if (Settings.Exhibition && State.stage == SceneStage.Setup) calibrated = true;
        }

        float setupDone;        // 준비 장면에서 해 볼 것을 다 한 뒤 흐른 초
        /// <summary>1인 게임인가(헬기와 P2가 없다). 앞 장면과 마무리를 P1 혼자 하는 것으로 돌린다.</summary>
        bool One => Solo || Settings.singlePlayer;
        SceneStage AfterSetup => One || Settings.introDrones <= 0 ? SceneStage.Entrance : SceneStage.Drones;

        // 같은 착용자의 재도전에서만 사용한다. 새 착용자는 원래 준비와 보정을 거친다.
        public void RetryFight()
        {
            if (!Settings.Exhibition || (State.phase != SkirmishPhase.Cleared && State.phase != SkirmishPhase.Failed)) return;
            int previousSwing = mech.punchSeq;
            Reset();
            lastStrikeSeq = lastPunchSeq = previousSwing;
            SetReady(true, true);
            Stage(SceneStage.Fight);
        }
        bool introRetried;      // 자폭 드론 장면을 한 번 다시 했다
        int introLaunched;      // 장면 1에서 띄운 자폭 드론 수
        float introGap;         // 다음 드론까지 남은 초

        void Stage(SceneStage next)
        {
            var st = State;
            st.stage = next;
            st.stageTimer = 0f;
            if (next != SceneStage.Setup) st.lift = 1f;
            if (next == SceneStage.Drones) { introLaunched = 0; introGap = 1.5f; }
            if (next == SceneStage.Fight) gruntWait = 0f;
            // 자폭 드론은 연습이다: 거기서 깎인 내구도는 보스가 나올 때 다시 채운다.
            if (next == SceneStage.Entrance) { st.hull = Settings.mechHull; tallyHull = st.hull; }
            // 등장 장면의 사건은 보스가 나타나는 자리에서 난다(효과와 소리가 그 자리에 붙는다).
            bool walkIn = next == SceneStage.Entrance && Settings.entranceWalk && Settings.IntroVideoTotal <= 0f;
            Emit(SkirmishEventKind.StageChanged, (int)next, walkIn ? Settings.entranceFrom : st.mech, st.mech);
        }

        /// <summary>운영자가 지금 장면을 넘긴다(준비, 자폭 드론, 등장 영상). 보스전에서는 다음 막으로, 마지막 막에서는 마무리로 넘긴다.</summary>
        public void SkipStage()
        {
            var st = State;
            if (!Settings.intro || st.phase != SkirmishPhase.Fighting || st.stage == SceneStage.None) return;
            if (st.stage == SceneStage.Fight) { SkipAct(); return; }
            st.shells.RemoveAll(x => x.kind == ShellKind.BigShell);
            // 걸어 나오던 보스는 치우고, 보스전의 제자리에서 새로 나오게 한다.
            if (st.stage == SceneStage.Entrance && grunt != null) { grunt = null; nextWave = 0; st.gruntIndex = -1; st.gruntHp = 0f; }
            Stage(st.stage == SceneStage.Setup ? AfterSetup : st.stage + 1);
        }

        /// <summary>
        /// 1인 시연은 팔 보정 → 등장 → 보스전. 예전 2인 장면만 드론을 쓴다.
        /// 1인 게임에서는 헬기의 이륙과 P2의 몫(폐차 쏘기)이 없다. 아직 보스전이 아니면 true(보스의 싸움 규칙을 돌리지 않는다).
        /// </summary>
        bool Intro(bool punched, float dt)
        {
            var st = State; var s = Settings;
            if (!s.intro || st.stage == SceneStage.Fight) return false;
            if (st.stage == SceneStage.None)
            {
                Stage(SceneStage.Setup);
                st.lift = s.liftSeconds > 0f && !One ? 0f : 1f;
                st.tried = 0;
                setupDone = 0f;
            }
            st.stageTimer += real;
            switch (st.stage)
            {
                case SceneStage.Setup:
                    if (s.Exhibition)
                    {
                        if (calibrated) Stage(SceneStage.Entrance);
                        break;
                    }
                    // 헬기가 없는 판에서는 떠오르기를 기다리지 않는다.
                    st.lift = s.liftSeconds > 0f && !One ? Mathf.Clamp01(st.stageTimer / s.liftSeconds) : 1f;
                    if (st.guarding) st.tried |= st.guardSide == Anseong.Pilot.PilotSide.Left ? SkirmishState.TryLeft : SkirmishState.TryRight;
                    if (punched) st.tried |= SkirmishState.TrySwing;
                    // 옆으로 한 걸음이 있는 장면이면 그것을, 걸어 다니는 장면이면 3 넘게 걸어 본 것을 친다.
                    if (Mathf.Abs(st.sideStep) > 1f || s.sideStepDistance <= 0f && Vector3.Distance(home, s.mechStart) > 3f) st.tried |= SkirmishState.TryStep;
                    // 혼자 할 때는 P2의 몫(폐차 셋)을 한 것으로 친다. 폐차가 없는 장면도 마찬가지다.
                    if (st.lift >= 1f && (One || s.wrecks == null || s.wrecks.Length == 0)) st.tried |= SkirmishState.TryAll - SkirmishState.TryAllMech;
                    for (int i = s.wrecks != null ? s.wrecks.Length : 0; i < 3; i++) st.tried |= (byte)(SkirmishState.TryWreck << i);
                    // 대시 연습은 기존 연습장에만 필요하다.
                    foreach (var e in Events) if (e.Kind == SkirmishEventKind.MechDashed) st.tried |= SkirmishState.TryDash;
                    if (!One || s.dashDistance <= 0f) st.tried |= SkirmishState.TryDash;
                    const byte Everything = SkirmishState.TryAll | SkirmishState.TryDash;
                    bool all = (st.tried & Everything) == Everything && st.lift >= 1f;
                    // 다 해 봤으면 한 숨 돌리고 넘어간다("좋다. 곧 시작한다"가 읽히게).
                    setupDone = all ? setupDone + real : 0f;
                    if (all && setupDone >= s.setupDoneHold || s.setupSeconds > 0f && st.stageTimer >= s.setupSeconds) Stage(AfterSetup);
                    break;
                case SceneStage.Drones:
                    introGap -= real;
                    if (introLaunched < s.introDrones && introGap <= 0f)
                    {
                        introGap = s.introDroneGap;
                        introLaunched++;
                        FireBigShell(s.droneFrom, introLaunched == s.introFastDrone ? s.introFastSpeed : 1f);
                    }
                    bool flying = false;
                    foreach (var shell in st.shells) flying |= shell.kind == ShellKind.BigShell;
                    if (introLaunched >= s.introDrones && !flying) Stage(SceneStage.Entrance);
                    break;
                case SceneStage.Entrance:
                    if (s.IntroVideoTotal > 0f && s.grunts != null && s.grunts.Length > 0)
                    {
                        // 등장 영상(2026-12-14): 어두운 곳의 큰 화면으로 영상을 보고, 넘기는 장면(조종석 창틀 너머의 보스)에서 화면 속이 실제 세상이 된다(IntroScreen).
                        // 보스는 그 장면처럼 앞 IntroBossDistance(32m)에 서서 기다린다(규칙은 돌리지 않는다: 다가오기 단계 그대로). 보스전이 시작되면 보스전 자리(22)까지 달려든다.
                        if (grunt == null)
                        {
                            var wave = s.grunts[0];
                            var at = s.IntroSeat + Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.forward * SkirmishSettings.IntroBossDistance;
                            at.y = wave.start.y;
                            grunt = new GruntDuel(at, wave.spec, s.grunt, Solo) { Avoid = s.gunnerPost };
                            st.gruntIndex = 0;
                            nextWave = 1;
                            waveShellDone = false;
                            StartActs();
                        }
                        grunt.Solo = Solo;
                        CopyGrunt();
                        // 보이는 모습: 넘기는 장면의 보스처럼 어깨를 올리고 머리를 낮춘 채 대검을 아래로 쥔 낮은 시작 자세(방패 깨기 줄의 시작 자세, MS_stance_low)로 서 있다.
                        st.gruntStep = GruntStep.Idle; st.gruntLine = BossLine.ShieldBreak; st.gruntBeat = 0;
                        st.gruntTimer = Mathf.Max(3f, s.IntroVideoTotal - st.stageTimer + 3f);
                        if (st.stageTimer >= s.IntroVideoTotal) Stage(SceneStage.Fight);
                    }
                    else if (s.entranceWalk && s.grunts != null && s.grunts.Length > 0)
                    {
                        // 보스가 나타나 로봇 앞까지 걸어온다. 조종석에 앉은 채로 본다. 다 와서 서면 보스전이다.
                        if (grunt == null)
                        {
                            var wave = s.grunts[0];
                            grunt = new GruntDuel(s.entranceFrom, wave.spec, s.grunt, Solo) { Avoid = s.gunnerPost };
                            st.gruntIndex = 0;
                            nextWave = 1;
                            waveShellDone = false;
                            StartActs();
                        }
                        grunt.Solo = Solo;
                        grunt.Tick(dt, home, false, st.guardSide);
                        foreach (var e in grunt.Events)
                            if (!ShellEvent(grunt, st.gruntIndex, e)) OnGruntEvent(e);
                        CopyGrunt();
                        if (grunt.Step != GruntStep.Approach) Stage(SceneStage.Fight);
                    }
                    else if (st.stageTimer >= s.entranceSeconds) Stage(SceneStage.Fight);
                    break;
            }
            return st.stage != SceneStage.Fight;
        }

        /// <summary>준비 장면: 조준선이 폐차에 닿았는가.</summary>
        bool WreckOnRay(Vector3 origin, Vector3 direction, out int index, out float distance)
        {
            index = -1; distance = float.MaxValue;
            var wrecks = Settings.wrecks;
            for (int i = 0; wrecks != null && i < wrecks.Length && i < 3; i++)
            {
                var center = wrecks[i] + Vector3.up * 2f;
                float along = Vector3.Dot(center - origin, direction);
                if (along <= 0f || along >= distance) continue;
                if ((origin + direction * along - center).sqrMagnitude > Settings.wreckRadius * Settings.wreckRadius) continue;
                index = i; distance = along;
            }
            return index >= 0;
        }

        /// <summary>강한 탄이 보스에 꽂힌다. 깎인 만큼을 P2의 기록에 더한다.</summary>
        bool StrongHit(float seconds)
        {
            float before = grunt.Hp;
            // P1이 연 틈에 꽂으면 더 크게 들어간다.
            bool hit = grunt.StrongHit(Settings.missileDamage * (grunt.Step == GruntStep.Stagger ? Settings.openMissileBonus : 1f), seconds);
            State.statGunnerDamage += Mathf.Max(0f, before - grunt.Hp);
            return hit;
        }

        /// <summary>결과 화면에 쓸 기록을 이 틱에 일어난 일에서 센다.</summary>
        void Tally(float dt)
        {
            var st = State;
            // 기록은 보스전의 것이다. 준비와 자폭 드론 연습은 세지 않는다.
            if (Settings.intro && st.stage != SceneStage.Fight) { tallyHull = st.hull; return; }
            st.statSeconds += dt;
            // 내구도가 줄어든 만큼이 받은 피해다(막이 바뀌며 가득 차는 것은 세지 않는다).
            if (tallyHull >= 0f && st.hull < tallyHull) st.statTaken += tallyHull - st.hull;
            tallyHull = st.hull;
            foreach (var e in Events)
                switch (e.Kind)
                {
                    case SkirmishEventKind.GruntPerfectBlock: st.statBlocks++; st.statPerfect++; break;
                    case SkirmishEventKind.GruntBlocked:
                    case SkirmishEventKind.ShellBlocked: st.statBlocks++; break;
                    case SkirmishEventKind.ShellIntercepted: st.statDrones++; break;
                    case SkirmishEventKind.FinaleBlow when Settings.Exhibition:
                    case SkirmishEventKind.PunchHit: st.statHits++; break;
                }
        }

        void MoveMech(float dt)
        {
            var st = State; var s = Settings;
            if (s.Exhibition && (st.stage == SceneStage.None || st.stage == SceneStage.Setup)) return;
            // 영상 속에서 걸음·대시가 누적되면 창이 열릴 때 보스가 옆으로 밀린다.
            // 화면이 완전히 가려진 뒤에만 출발 위치를 잡는다. 머리 추적에는 관여하지 않는다.
            if (st.stage == SceneStage.Entrance && s.IntroVideoTotal > 0f)
            {
                dashLeft = dashCool = st.dashCool = 0f;
                dashWas = mech.dash;
                mechVelocity = Vector3.zero;
                stepTime = -1f;
                if (st.stageTimer >= SkirmishSettings.IntroLead)
                {
                    st.mechTurn = 0f;
                    turning = st.guarding = false;
                    st.sideStep = 0f;
                    st.mech = home = s.IntroSeat;
                }
                return;
            }
            var move = new Vector3(mech.move.x, 0f, mech.move.z);
            if (s.Exhibition && SkirmishMath.Finite(move)) move = Pursue(move);
            // 뒤로 빠지기: 버튼을 누르는 순간 한 번. 스틱을 밀고 있으면 그쪽으로, 아니면 보스에게서 멀어지는 쪽(보스가 없으면 로봇의 뒤)으로.
            dashCool = Mathf.Max(0f, dashCool - dt);
            if (!slide.Active && s.dashDistance > 0f && mech.dash && !dashWas && dashCool <= 0f && dashLeft <= 0f && st.phase == SkirmishPhase.Fighting)
            {
                var away = grunt != null && grunt.Alive ? SkirmishMath.Flat(home - grunt.Position) : Vector3.zero;
                dashDirection = SkirmishMath.Finite(move) && move.sqrMagnitude > 0.25f ? move.normalized
                    : away != Vector3.zero ? away : Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.back;
                smoothDash = Headset && s.Exhibition;
                dashDuration = smoothDash ? Mathf.Max(0.9f, s.dashSeconds) : s.dashSeconds;
                dashMetres = smoothDash ? Mathf.Min(3f, s.dashDistance) : s.dashDistance;
                dashLeft = dashDuration;
                dashCool = s.dashCooldown;
                Emit(SkirmishEventKind.MechDashed, 0, home, home + dashDirection * dashMetres);
            }
            dashWas = mech.dash;
            st.dashCool = dashCool;
            if (dashLeft > 0f)
            {
                // 처음에 빠르고 끝에 느려진다: 속도가 곧게 줄어 dashSeconds에 dashDistance를 간다.
                float step = Mathf.Min(dt, dashLeft);
                float travel;
                if (smoothDash)
                {
                    float duration = dashDuration;
                    float d = dashMetres;
                    travel = Mathf.SmoothStep(0f, d, dashLeft / duration) - Mathf.SmoothStep(0f, d, (dashLeft - step) / duration);
                }
                else travel = 2f * dashMetres / dashDuration * ((dashLeft - step * 0.5f) / dashDuration) * step;
                var p = home + dashDirection * travel;
                Inside(s, p, out float x, out float z);
                home = new Vector3(x, p.y, z);
                mechVelocity = Vector3.zero;
                dashLeft -= dt;
                if (dashLeft <= 0f) { dashLeft = 0f; Emit(SkirmishEventKind.MechLanded, 0, home, home); }
            }
            else if (SkirmishMath.Finite(move))
            {
                // 속도를 바로 바꾸지 않고 올리고 내린다(출발·정지가 부드럽게).
                var wanted = Vector3.ClampMagnitude(move, 1f) * s.mechSpeed;
                bool slowing = wanted.sqrMagnitude < mechVelocity.sqrMagnitude;
                float seconds = slowing ? s.mechStopSeconds : s.mechAccelSeconds;
                mechVelocity = seconds <= 0f ? wanted : Vector3.MoveTowards(mechVelocity, wanted, s.mechSpeed / seconds * dt);
                var p = home + mechVelocity * dt;
                Inside(s, p, out float x, out float z);
                // 벽에 닿으면 그 방향 속도는 버린다.
                if (x != p.x) mechVelocity.x = 0f;
                if (z != p.z) mechVelocity.z = 0f;
                home = new Vector3(x, p.y, z);
            }
            if (s.Exhibition) SlideStep(dt);
            // 몸 돌리기: 보스가 정면에서 벗어나면 느릿하게 따라 돈다. 다 돌 때까지는 멈추지 않고, 끝에서 느려진다.
            if (s.mechTurnSpeed > 0f && grunt != null && grunt.Alive && st.phase == SkirmishPhase.Fighting)
            {
                var to = grunt.Position - home;
                if (to.x * to.x + to.z * to.z > 1f)
                {
                    float want = Mathf.DeltaAngle(s.mechYaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                    float gap = Mathf.Abs(Mathf.DeltaAngle(st.mechTurn, want));
                    if (gap > s.mechTurnDeadzone) turning = true;
                    else if (gap < 1f) turning = false;
                    if (turning) st.mechTurn = Mathf.MoveTowardsAngle(st.mechTurn, want, Mathf.Min(s.mechTurnSpeed, 4f + gap * 2f) * dt);
                }
            }
            st.sideStep = SideStep(dt, move);
            st.mech = home + Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.right * st.sideStep;
            st.guarding = mech.guard;
            st.guardDirection = SkirmishMath.Flat(mech.guardDirection);
            st.guardSide = mech.guardSide;
            st.shieldOpen = !st.shieldBroken && (s.Exhibition && st.swordBroken ? st.guarding : !mech.shieldFolded);
        }

        /// <summary>
        /// 옆으로 한 걸음(기획안 3절): 스틱을 왼쪽이나 오른쪽으로 튕기면 sideStepSeconds에 sideStepDistance만큼 비켰다가 sideStepHold 뒤에 제자리로 돌아온다.
        /// 지금 비켜 있는 거리(오른쪽이 +)를 돌려준다. 한 걸음이 끝나기 전에는 다시 튕겨도 받지 않는다.
        /// </summary>
        float SideStep(float dt, Vector3 move)
        {
            var s = Settings;
            if (s.sideStepDistance <= 0f) return 0f;
            float lateral = SkirmishMath.Finite(move) ? Vector3.Dot(Vector3.ClampMagnitude(move, 1f), Quaternion.Euler(0f, s.mechYaw, 0f) * Vector3.right) : 0f;
            bool flick = Mathf.Abs(lateral) > 0.6f;
            if (stepTime < 0f && flick && !stepHeld)
            {
                stepTime = 0f;
                stepSign = lateral > 0f ? 1 : -1;
                Emit(SkirmishEventKind.SideStep, stepSign, home, home);
            }
            stepHeld = flick;
            if (stepTime < 0f) return 0f;
            stepTime += dt;
            float go = s.sideStepSeconds, stay = s.sideStepHold;
            if (stepTime >= go * 2f + stay) { stepTime = -1f; return 0f; }
            float k = stepTime < go ? stepTime / go : stepTime < go + stay ? 1f : 1f - (stepTime - go - stay) / go;
            return stepSign * s.sideStepDistance * Mathf.SmoothStep(0f, 1f, k);
        }

        /// <summary>보스도 로봇과 같은 싸움터 안에만 선다(건물을 뚫고 들어가지 않게).</summary>
        Vector3 Confine(Vector3 p)
        {
            var zones = Settings.arenaZones;
            if (zones == null || zones.Length == 0) return p;
            float x = p.x, z = p.z, best = float.MaxValue;
            foreach (var zone in zones)
            {
                float cx = Mathf.Clamp(p.x, zone.x, zone.z), cz = Mathf.Clamp(p.z, zone.y, zone.w);
                float d = (cx - p.x) * (cx - p.x) + (cz - p.z) * (cz - p.z);
                if (d >= best) continue;
                best = d; x = cx; z = cz;
            }
            return new Vector3(x, p.y, z);
        }

        /// <summary>
        /// 헬기가 싸움을 따라온다: 로봇과 보스의 가운데에서 처음과 같은 만큼 떨어진 자리로 천천히 옮긴다(높이와 방향은 그대로).
        /// 조금 움직인 것에는 따라가지 않는다(8 넘게 벗어나야 움직이기 시작한다). 멀수록 빨리, heliFollowSpeed까지.
        /// </summary>
        void FollowWithHeli(float dt)
        {
            var s = Settings; var st = State;
            if (s.heliFollowSpeed <= 0f || grunt == null || !grunt.Alive || (s.intro && st.lift < 1f) || s.grunts == null || s.grunts.Length == 0) return;
            var middleHome = (s.mechStart + s.grunts[0].start) * 0.5f;
            var middle = (st.mech + grunt.Position) * 0.5f;
            var want = s.gunnerHome + (middle - middleHome);
            want.y = s.gunnerPost.y;
            var flat = want - s.gunnerPost; flat.y = 0f;
            float off = flat.magnitude;
            if (!heliChasing && off < 8f) return;
            heliChasing = off > 1.5f;
            float speed = Mathf.Min(s.heliFollowSpeed, off * 0.6f + 0.5f);
            s.gunnerPost = Vector3.MoveTowards(s.gunnerPost, want, speed * dt);
            st.heliPost = s.gunnerPost; st.heliMoved = true;
        }
        bool heliChasing;

        /// <summary>갈 수 있는 곳 안에서 p와 가장 가까운 점. 범위가 여러 칸이면 그 가운데 가장 가까운 칸으로 붙는다.</summary>
        static void Inside(SkirmishSettings s, Vector3 p, out float x, out float z)
        {
            if (s.mechZones == null || s.mechZones.Length == 0)
            {
                x = Mathf.Clamp(p.x, s.mechArea.x, s.mechArea.z);
                z = Mathf.Clamp(p.z, s.mechArea.y, s.mechArea.w);
                return;
            }
            x = p.x; z = p.z;
            float best = float.MaxValue;
            foreach (var zone in s.mechZones)
            {
                float cx = Mathf.Clamp(p.x, zone.x, zone.z), cz = Mathf.Clamp(p.z, zone.y, zone.w);
                float d = (cx - p.x) * (cx - p.x) + (cz - p.z) * (cz - p.z);
                if (d >= best) continue;
                best = d; x = cx; z = cz;
            }
        }

        /// <summary>메카의 지금 속도(m/s).</summary>
        public Vector3 MechVelocity => mechVelocity;

        /// <summary>돌격형은 한 번에 한 명. 앞의 적이 쓰러지면 gruntGap 뒤에 다음이 나온다.</summary>
        void TickGrunt(float dt)
        {
            var st = State; var s = Settings;
            bool punched = mech.punchSeq != lastPunchSeq && mech.punchDamage > 0f;
            lastPunchSeq = mech.punchSeq;
            // 입력 번호는 착용자를 바꿔도 이어진다. 새 판에서 지난 휘두르기를 다시 쓰지 않는다.
            if (s.Exhibition && st.stage == SceneStage.None) punched = false;
            if (mech.leftPunch && (!s.Exhibition || !st.swordBroken || st.guarding)) punched = false;
            if (Intro(punched, dt)) return;
            if (s.grunts == null || s.grunts.Length == 0) return;
            if (Finale(punched) || !finaleComing && EndAct()) return;
            if (grunt == null || !grunt.Alive)
            {
                if (back != null)
                {
                    // 한 번에 한 명: 맞붙던 적이 쓰러지면 기다리던 적이 잠시 뒤에 들어온다. 그동안에도 큰 탄은 쏜다.
                    gruntWait -= dt;
                    if (gruntWait > 0f) { TickBack(dt); return; }
                    grunt = back;
                    back = null;
                    grunt.Release();
                    st.gruntIndex = st.backIndex;
                    st.backIndex = -1;
                    st.backShell = 0f;
                    waveShellDone = true;
                }
                else
                {
                    if (nextWave >= s.grunts.Length) return;
                    gruntWait -= dt;
                    if (gruntWait > 0f) return;
                    var wave = s.grunts[nextWave];
                    grunt = new GruntDuel(wave.start, wave.spec, s.grunt, Solo) { Avoid = s.gunnerPost };
                    st.gruntIndex = nextWave++;
                    waveShellDone = false;
                    StartActs();
                    // 같이 출발하는 적은 35 거리에서 기다린다. 혼자 할 때는 앞의 적이 쓰러진 뒤에 따로 출발한다.
                    if (!Solo && nextWave < s.grunts.Length && s.grunts[nextWave].withPrevious)
                    {
                        var behind = s.grunts[nextWave];
                        back = new GruntDuel(behind.start, behind.spec, s.grunt);
                        back.Hold();
                        st.backIndex = nextWave++;
                    }
                }
            }
            grunt.Solo = Solo;
            // 위태로울수록 조금 쉬워진다: 내구도가 낮으면 예고가 길어진다.
            grunt.TelegraphScale = s.lowHullBelow > 0f && st.hull < s.lowHullBelow ? s.lowHullTelegraphScale : 1f;
            // 적은 로봇이 옆으로 비킨 것을 따라오지 않는다(비키기 전의 자리를 보고 선다).
            grunt.Dodge = Mathf.Abs(st.sideStep);
            grunt.RobotSwinging = mech.swinging;
            grunt.FistCounterDistance = One && st.swordBroken ? s.fistCounterDistance : 0f;
            grunt.Bounds = Settings.arenaZones != null && Settings.arenaZones.Length > 0 ? Confine : (System.Func<Vector3, Vector3>)null;
            grunt.ContactRules = ContactRules;
            grunt.Touch(bossTouch);
            bossTouch = default;
            var previousBreaker = grunt.BreakerAt;
            grunt.Tick(dt, home, st.guarding, st.guardSide);
            if (s.Exhibition && previousBreaker != BreakerStage.Clash && grunt.BreakerAt == BreakerStage.Clash)
                Push(home - grunt.Position, st.guarding ? 3f : 6f, true);
            FollowWithHeli(dt);
            if (punched)
            {
                float damage = s.swordDamage > 0f && !st.swordBroken ? s.swordDamage : mech.punchDamage;
                grunt.Punch(damage * (mech.punchPower > 0f ? mech.punchPower : 1f), deferFall: NaturalFinish);
            }
            TickDrones(dt);
            // 서 있는 적: 로봇이 정해진 선을 지나면 큰 탄을 한 번 겨눈다.
            float line = s.grunts[st.gruntIndex].shellWhenRobotPassesZ;
            if (!s.Exhibition && !waveShellDone && line > 0f && st.mech.z >= line)
            {
                waveShellDone = true;
                grunt.BeginShell();
            }
            foreach (var e in grunt.Events)
            {
                if (!ShellEvent(grunt, st.gruntIndex, e)) OnGruntEvent(e);
            }
            // 막이 바뀌며 시작한 일(검·방패를 부수는 일격의 예고)도 같은 틱에 알린다.
            int seen = grunt.Events.Count;
            if (NextAct())
                for (int i = seen; i < grunt.Events.Count; i++) OnGruntEvent(grunt.Events[i]);
            CopyGrunt();
            TickBack(dt);
        }

        /// <summary>지금 막의 자폭 드론 간격. 0이면 안 온다.</summary>
        float DroneEvery
        {
            get
            {
                var st = State;
                var acts = st.gruntIndex >= 0 ? Settings.grunts[st.gruntIndex].acts : null;
                bool own = acts != null && st.act > 0 && st.act <= acts.Length && acts[st.act - 1].droneEvery > 0f;
                return own ? acts[st.act - 1].droneEvery : Settings.droneEvery;
            }
        }

        float DroneInterval => DroneEvery * (Solo ? 2f : 1f);

        /// <summary>
        /// 운영자가 보스전의 막을 넘긴다. 시간으로 끊지 않고 사람이 보고 정한다.
        /// 보스 체력을 다음 막의 선(마지막 막이면 끝 선)으로 내려서, 평소와 같은 막 전환과 마무리가 그대로 일어나게 한다.
        /// </summary>
        void SkipAct()
        {
            var st = State;
            // 막 전환의 달려오기(Breaker)는 처음 다가오는 것과 달리 넘길 수 있다.
            if (grunt == null || !grunt.Alive || st.gruntIndex < 0 || st.finale != FinaleStep.None || grunt.Step == GruntStep.Approach && !grunt.Breaker) return;
            var wave = Settings.grunts[st.gruntIndex];
            float target = wave.acts != null && st.act < wave.acts.Length
                ? ActHp(st.act)
                : NaturalFinish ? 0f : wave.endAtHp * grunt.MaxHp / Mathf.Max(1f, wave.spec.hp);
            grunt.ForceHp(target);
        }

        /// <summary>그 번호의 막이 시작되는 체력. 혼자 할 때는 체력이 낮게 시작하므로 같은 비율로 낮춘다.</summary>
        float ActHp(int index)
        {
            var wave = Settings.grunts[State.gruntIndex];
            return wave.acts[index].belowHp * grunt.MaxHp / Mathf.Max(1f, wave.spec.hp);
        }

        /// <summary>적이 새로 나왔을 때: 막을 처음으로(재기동 뒤면 하던 막으로) 맞춘다. 2막부터 다시 하면 검은 이미 없다. 방패는 끝까지 있다(기획 문서 2절).</summary>
        void StartActs()
        {
            var st = State;
            if (Settings.Exhibition) grunt.BeginExhibition(Settings);
            var acts = Settings.grunts[st.gruntIndex].acts;
            st.act = 0;
            if (startAct > 0 && acts != null && acts.Length > 0)
            {
                st.act = Mathf.Min(startAct, acts.Length);
                grunt.StartAt(ActHp(st.act - 1));
                for (int i = 0; i < st.act; i++)
                    if (acts[i].breakWeapons) { st.swordBroken = true; grunt.BreakCannon(); }
            }
            startAct = 0;
            ApplyAct();
        }

        /// <summary>지금 막의 공격 순서, 체력이 멈추는 선, 드론 간격을 적용한다.</summary>
        void ApplyAct()
        {
            var st = State;
            var wave = Settings.grunts[st.gruntIndex];
            var acts = wave.acts;
            bool more = acts != null && st.act < acts.Length;
            if (acts != null && st.act > 0 && st.act <= acts.Length && acts[st.act - 1].attacks != null && acts[st.act - 1].attacks.Length > 0)
                grunt.SetAttacks(acts[st.act - 1].attacks);
            // 막마다 템포가 다를 수 있다(뒤로 갈수록 빨라진다).
            grunt.Tempo = acts != null && st.act > 0 && st.act <= acts.Length && acts[st.act - 1].tempo > 0f ? acts[st.act - 1].tempo : wave.spec.tempo;
            // 한 방에 선을 넘겨도 체력은 다음 막의 선(마지막 막은 싸움이 끝나는 선)에서 멈춘다.
            grunt.HpFloor = more ? ActHp(st.act) : NaturalFinish ? 0f : wave.endAtHp * grunt.MaxHp / Mathf.Max(1f, wave.spec.hp);
            droneTimer = DroneInterval;
        }

        /// <summary>
        /// 체력이 다음 막의 선까지 내려갔으면 막을 넘긴다: 로봇 내구도를 가득 채우고, 날아오던 드론과 약점 표시를 치우고,
        /// 보스는 하던 공격을 끊고 물러서서 자세를 다시 잡는다(검과 방패를 부수는 막이면 그 일격을 시작한다). 넘겼으면 true.
        /// </summary>
        bool NextAct()
        {
            var st = State; var s = Settings;
            if (grunt == null || !grunt.Alive || st.gruntIndex < 0 || grunt.Step == GruntStep.Approach) return false;
            var acts = s.grunts[st.gruntIndex].acts;
            if (acts == null || st.act >= acts.Length || grunt.Hp > ActHp(st.act)) return false;
            var act = acts[st.act];
            st.act++;
            st.hull = Mathf.Lerp(st.hull, s.mechHull, s.actRefill);
            // 재기동은 막마다 다시 채운다. 앞 막에서 한 번 쓰러졌다고 뒤의 막을 못 보고 끝나지 않게.
            st.rebootsLeft = Mathf.Max(st.rebootsLeft, s.reboots);
            st.shells.RemoveAll(x => x.kind == ShellKind.BigShell);
            st.weakTimer = 0f; st.lockTarget = -1; st.lockProgress = 0f;
            if (act.breakWeapons && !st.swordBroken) grunt.BeginBreaker();
            else
            {
                grunt.Regroup(s.actBreakSeconds);
                // 막이 넘어가는 순간이 눈에 보이게: 선을 넘긴 일격에 시간이 잠깐 느려진다(검과 방패가 부서질 때와 같은 길이).
                st.slowMotion = Mathf.Max(st.slowMotion, s.breakSlowSeconds);
            }
            ApplyAct();
            var center = grunt.Position + Vector3.up * (s.gruntHeight * 0.5f);
            Emit(SkirmishEventKind.ActChanged, st.act, center, MechChest);
            return true;
        }

        /// <summary>맞붙은 동안 자폭 드론이 하나씩 로봇 가슴으로 온다. 큰 탄과 같은 규칙이다(P2가 2발로 요격, P1이 막으면 피해 없음).</summary>
        void TickDrones(float dt)
        {
            if (Settings.Exhibition) return;
            if (DroneEvery <= 0f || grunt == null || !grunt.Alive || grunt.Step == GruntStep.Approach && !grunt.Breaker) return;
            // P2가 보고 말해 줘야 하는 예고 중에는 띄우지 않는다.
            if (grunt.NeedsCall) return;
            droneTimer -= dt;
            if (droneTimer > 0f) return;
            droneTimer += DroneInterval;
            FireBigShell(Settings.droneFrom);
        }

        /// <summary>마무리에서 P2가 쏘는 가슴의 표시 자리(보스의 정면 쪽).</summary>
        Vector3 FinaleChest
        {
            get
            {
                var toward = SkirmishMath.Flat(home - grunt.Position);
                return grunt.Position + Vector3.up * (Settings.gruntHeight * Settings.finaleChestHeight) + toward * 4f;
            }
        }

        bool NaturalFinish => Settings.Exhibition && State.gruntIndex >= 0 && Settings.grunts[State.gruntIndex].finale;

        // 시연은 실제 명중을 그 자리에서 필살기로 바꾼다. 대검 예고나 추가 입력을 기다리지 않는다.
        void FinishHit(bool leftPunch)
        {
            var st = State;
            grunt.Halt();
            st.shells.Clear();
            slide = default;
            st.sliding = false;
            st.lockTarget = -1;
            st.weakTimer = st.lockProgress = 0f;
            st.slowMotion = Mathf.Max(st.slowMotion, 0.25f);
            finaleTimer = Settings.finaleBlowSeconds;
            FinaleNext(FinaleStep.Blow, SkirmishEventKind.FinaleBlow, leftPunch);
        }

        void FinaleNext(FinaleStep step, SkirmishEventKind kind, bool leftPunch = false)
        {
            var st = State;
            st.finale = step;
            st.finaleProgress = 0f;
            st.finaleMech = st.finaleGunner = false;
            finaleWait = finaleWind = 0f;
            Emit(kind, (int)step, FinaleChest, MechChest, leftPunch);
        }

        /// <summary>
        /// 보스전 마무리: 체력이 끝 선까지 내려가거나 맞붙은 지 finaleAfterSeconds가 지나면 시작한다.
        /// 시간이 느려지고, 보스는 공격하지 않으며, 화면이 알려 주는 일을 해내야 넘어간다. 여기서는 지지 않는다.
        /// 1인 시연은 실제 타격이 체력을 소진하면 Blow의 쓰러지는 시간만 쓴다.
        /// 일반 1인 모드에서는 가슴을 연 뒤 왼팔로 붙들고 한 번 더 친다.
        /// 2인: P1이 막아 받아 냄 → P2가 가슴의 표시를 쏴서 터뜨림 → P1의 주먹과 P2의 지시기 버튼이 같은 때에 → 쓰러짐.
        /// 마무리 중이면 true(이 틱에 보스의 보통 규칙을 돌리지 않는다).
        /// </summary>
        bool Finale(bool punched)
        {
            var st = State; var s = Settings;
            if (actEnded || grunt == null || !grunt.Alive || st.gruntIndex < 0) return false;
            var wave = s.grunts[st.gruntIndex];
            if (!wave.finale) return false;
            if (s.Exhibition && st.finale == FinaleStep.None)
            {
                if (grunt.Hp > 0f) return false;
                FinishHit(false); // 운영자가 마지막 막을 넘겼을 때
            }
            if (st.finale == FinaleStep.None)
            {
                // 처음 다가오는 동안은 기다린다. 막 전환의 달려오기(Breaker)는 다르다: 운영자가 넘기면 그 사이에도 마무리로 간다(아니면 막이 그냥 끝나 버린다).
                if (grunt.Step == GruntStep.Approach && !grunt.Breaker) return false;
                fightSeconds += real;
                float end = wave.endAtHp * grunt.MaxHp / Mathf.Max(1f, wave.spec.hp);
                bool late = s.finaleAfterSeconds > 0f && fightSeconds >= s.finaleAfterSeconds
                            && !grunt.Breaker && grunt.Step != GruntStep.Regroup;
                if (grunt.Hp > end && !late) return false;
                // 1인 게임: 보스가 멀리(포를 쏘던 자리 같은 곳) 있을 때는 바로 시작하지 않는다. 대검으로 치러 들어오게 하고, 닿을 거리에 오면 시작한다.
                // 로봇이 걸어갈 수 없는 곳에 보스가 서 있을 수 있어서다(로봇이 걷는 범위가 더 좁다).
                if (One && !FinaleNear(st, s))
                {
                    if (!finaleComing) { finaleComing = true; grunt.ForceAt(0f, GruntAttack.Slam); }
                    return false;
                }
                finaleComing = false;
                slide = default;
                st.sliding = false;
                st.pursuit = 0;
                st.bossDriven = false;
                grunt.Halt();
                st.heavyHit = false;
                st.fistChain = 0;
                st.shells.RemoveAll(x => x.kind == ShellKind.BigShell);
                st.weakTimer = 0f; st.lockTarget = -1; st.lockProgress = 0f; st.cannonJam = 0f;
                finaleTimer = s.finaleRaiseSeconds;
                FinaleNext(FinaleStep.Raise, SkirmishEventKind.FinaleStarted);
            }

            // 마무리 내내 시간이 느리다.
            st.slowMotion = Mathf.Max(st.slowMotion, 0.25f);
            st.weakPoint = FinaleChest;
            finaleWait += real;
            bool auto = s.finaleAutoSeconds > 0f && finaleWait >= s.finaleAutoSeconds;
            bool one = One;
            // 1인 게임: 주먹이 닿을 만큼 다가가 있어야 한다.
            bool near = !one || FinaleNear(st, s);
            switch (st.finale)
            {
                case FinaleStep.Raise:
                    finaleTimer -= real;
                    if (finaleTimer <= 0f) { st.finale = FinaleStep.Catch; finaleWait = 0f; }
                    break;
                case FinaleStep.Catch:
                    st.finaleProgress = st.guarding && near ? Mathf.Clamp01(st.finaleProgress + real / s.finaleCatchHold) : 0f;
                    if (st.finaleProgress >= 1f || auto) FinaleNext(FinaleStep.Open, SkirmishEventKind.FinaleCaught);
                    break;
                case FinaleStep.Open:
                {
                    if (one)
                    {
                        if (punched && near)
                        {
                            int hits = Mathf.Max(1, s.finaleOpenPunches);
                            st.finaleProgress = Mathf.Clamp01((Mathf.RoundToInt(st.finaleProgress * hits) + 1f) / hits);
                            Emit(SkirmishEventKind.PunchHit, st.gruntIndex, MechChest, FinaleChest);
                        }
                    }
                    else
                    {
                        var aim = gunner.aim;
                        bool on = gunner.fire && SkirmishMath.Direction(ref aim)
                                  && Vector3.Angle(aim, st.weakPoint - s.gunnerPost) <= s.finaleAimDegrees;
                        if (on) st.finaleProgress = Mathf.Clamp01(st.finaleProgress + real / s.finaleOpenSeconds);
                    }
                    if (st.finaleProgress >= 1f || auto) FinaleNext(FinaleStep.Together, SkirmishEventKind.FinaleOpened);
                    break;
                }
                case FinaleStep.Together:
                    if (punched && near) finaleWind = s.finaleWindSeconds;
                    finaleWind -= real;
                    st.finaleMech = finaleWind > 0f;
                    st.finaleGunner = one ? st.guarding && near : gunner.lockHeld;
                    if ((st.finaleMech && st.finaleGunner) || auto)
                    {
                        finaleTimer = s.finaleBlowSeconds;
                        FinaleNext(FinaleStep.Blow, SkirmishEventKind.FinaleBlow);
                        st.finaleMech = st.finaleGunner = true;
                    }
                    break;
                case FinaleStep.Blow:
                    finaleTimer -= real;
                    if (finaleTimer <= 0f)
                    {
                        var center = grunt.Position + Vector3.up * (s.gruntHeight * 0.5f);
                        grunt.Fall();
                        actEnded = true;
                        st.gruntsDown++;
                        Emit(SkirmishEventKind.GruntDown, st.gruntIndex, center, center);
                    }
                    break;
            }
            CopyGrunt();
            return true;
        }

        /// <summary>1인 게임의 마무리: 로봇이 보스에게 주먹이 닿을 만큼 다가가 있는가(화면도 같은 계산으로 "다가가라"를 띄운다).</summary>
        public static bool FinaleNear(SkirmishState st, SkirmishSettings s)
        {
            var gap = st.mech - st.gruntPosition;
            gap.y = 0f;
            return gap.magnitude <= s.grunt.engageDistance + s.finaleNear;
        }

        /// <summary>맞붙은 적의 체력이 그 막의 끝(endAtHp)까지 내려갔으면 싸움을 끝낸다. 끝났으면 true.</summary>
        bool EndAct()
        {
            if (actEnded) return true;
            var st = State;
            if (grunt == null || !grunt.Alive || st.gruntIndex < 0) return false;
            var wave = Settings.grunts[st.gruntIndex];
            if (NaturalFinish || wave.endAtHp <= 0f) return false;
            // 혼자 할 때는 체력이 낮게 시작하므로 끝도 같은 비율로 낮춘다.
            float end = wave.endAtHp * grunt.MaxHp / Mathf.Max(1f, wave.spec.hp);
            if (grunt.Hp > end) return false;
            actEnded = true;
            st.gruntsDown++;
            CopyGrunt();
            // 날아오던 자폭 드론은 같이 사라진다(막이 끝난 뒤에 맞지 않게).
            st.shells.RemoveAll(x => x.kind == ShellKind.BigShell);
            return true;
        }

        bool GruntLockable => grunt != null && grunt.Alive && !actEnded && State.finale == FinaleStep.None && grunt.Spec.strongShotTarget && grunt.Step != GruntStep.Approach
                              && grunt.Step != GruntStep.Regroup && !grunt.Breaker;

        /// <summary>강한 탄이 잠글 수 있는 것 가운데 지시선이 처음 닿는 것. 없으면 -1.</summary>
        int LockOnRay(Vector3 origin, Vector3 direction)
        {
            int enemy = EnemyOnRay(origin, direction, out float enemyDistance);
            return GruntLockable && GruntOnRay(origin, direction, out float gruntDistance) && gruntDistance < enemyDistance ? GruntTarget : enemy;
        }

        Vector3 TargetCenter(int id) => id != GruntTarget ? EnemyCenter(id) : weakIndex >= 0 ? WeakPoint(weakIndex) : GruntCenter(State, Settings);

        /// <summary>
        /// 약점 자리: 등, 어깨, 옆구리를 차례로 돈다. 셋 다 허리 위다(P2의 헬기에서는 보스의 다리가 기수에 가린다). 보스 기준(x 보스의 오른쪽, z 로봇 쪽)이고 P2가 있는 쪽(로봇의 오른쪽 = 보스의 왼쪽)을 쓴다.
        /// </summary>
        Vector3 WeakPoint(int index)
        {
            float h = Settings.gruntHeight;
            Vector3 local;
            switch (index % 3)
            {
                case 0: local = new Vector3(-1.5f, h * 0.8f, -4f); break;      // 등 위쪽
                case 1: local = new Vector3(-7f, h * 0.78f, 0f); break;        // 어깨
                // 옆구리: 키의 0.55 높이에서는 P2 헬기의 기수에 가렸다(11/27 사진). 팔 아래 0.66 높이로 올렸다.
                default: local = new Vector3(-6f, h * 0.66f, 2.5f); break;
            }
            var forward = SkirmishMath.Flat(home - grunt.Position);
            if (forward == Vector3.zero) forward = Vector3.back;
            return grunt.Position + Quaternion.LookRotation(forward) * local;
        }

        /// <summary>보스처럼 스캔해서 약점을 쏘는 적과 맞붙어 있다(강한 탄을 그냥 잠가 쏘지 않는다).</summary>
        bool ScanMode => grunt != null && grunt.Spec.strongShotTarget;
        float missileTimer;

        /// <summary>
        /// 스캔과 약점 사격(기획안 2026-11-27). 버튼을 누른 채 포 조준이 보스 위에 scanSeconds 머물면 약점이 weakPointSeconds 동안 뜬다.
        /// 뜬 동안 버튼을 놓으면 강한 탄이 나간다. 놓는 순간 조준이 약점 반지름 안이면 맞고, 아니면 한 발만 줄어든다.
        /// 혼자 할 때는 없다.
        /// </summary>
        void Scan(float dt)
        {
            var st = State; var s = Settings;
            // P2가 짚은 땅: 지시기가 가리키는 곳(로봇이 선 높이의 땅)에 표시를 남긴다. 버튼을 놓아도 3초 남는다.
            st.markTimer = Mathf.Max(0f, st.markTimer - dt);
            if (gunner.mark)
            {
                var ray = gunner.pointer;
                if (SkirmishMath.Direction(ref ray) && ray.y < -0.05f)
                {
                    float t = (st.mech.y - s.gunnerPost.y) / ray.y;
                    if (t > 0f && t < 600f) { st.gunnerMark = s.gunnerPost + ray * t; st.markTimer = 3f; }
                }
            }
            // 강한 탄은 쓰면 다시 찬다. 가장 센 한 방을 한 판에 몇 번으로 묶어 두지 않는다.
            if (s.missileRecharge > 0f && st.missiles < s.missiles)
            {
                missileTimer += dt;
                if (missileTimer >= s.missileRecharge) { st.missiles++; missileTimer = 0f; }
            }
            else missileTimer = 0f;
            bool can = GruntLockable && !Solo && st.missiles > 0;
            if (st.weakTimer > 0f)
            {
                st.weakTimer -= dt;
                st.weakPoint = can ? WeakPoint(weakIndex) : st.weakPoint;
                if (st.weakTimer <= 0f || !can) { st.weakTimer = 0f; scanSpent = true; }
            }
            if (gunner.cancel) lockCancelled = true;
            if (lockCancelled || !can) { st.weakTimer = 0f; st.lockTarget = -1; st.lockProgress = 0f; }

            if (gunner.lockHeld)
            {
                if (!lockCancelled && can && !scanSpent && st.weakTimer <= 0f)
                {
                    var aim = gunner.aim;
                    if (!SkirmishMath.Direction(ref aim) || !GruntOnRay(s.gunnerPost, aim, out _))
                    {
                        // 조준이 벗어나면 처음부터.
                        st.lockTarget = -1; st.lockProgress = 0f;
                    }
                    else
                    {
                        st.lockTarget = GruntTarget;
                        // P1이 틈을 열었으면(보스가 튕겨나 있으면) 약점이 훨씬 빨리 뜬다.
                        st.lockProgress += dt / s.scanSeconds * (grunt.Step == GruntStep.Stagger ? s.openScanSpeed : 1f);
                        if (st.lockProgress >= 1f)
                        {
                            st.lockProgress = 1f;
                            weakIndex++;
                            st.weakTimer = s.weakPointSeconds;
                            st.weakPoint = WeakPoint(weakIndex);
                            Emit(SkirmishEventKind.WeakPointShown, weakIndex % 3, s.gunnerPost, st.weakPoint);
                        }
                    }
                }
                else if (scanSpent) { st.lockTarget = -1; st.lockProgress = 0f; }
            }
            else
            {
                if (lockWasHeld && !lockCancelled && can && st.weakTimer > 0f) FireStrongShot();
                st.weakTimer = 0f;
                st.lockTarget = -1;
                st.lockProgress = 0f;
                lockCancelled = scanSpent = false;
            }
            lockWasHeld = gunner.lockHeld;
        }

        void FireStrongShot()
        {
            var st = State; var s = Settings;
            st.missiles--;
            var aim = gunner.aim;
            bool hit = SkirmishMath.Direction(ref aim) &&
                       SkirmishMath.RayToSegment(s.gunnerPost, aim, st.weakPoint, st.weakPoint, out _) <= s.weakPointRadius;
            if (!hit && aim.sqrMagnitude < 0.5f) aim = (st.weakPoint - s.gunnerPost).normalized;
            var shell = new SkirmishShell
            {
                id = nextShellId++, kind = ShellKind.Missile, position = s.gunnerPost,
                velocity = (hit ? (st.weakPoint - s.gunnerPost).normalized : aim) * s.missileSpeed,
                target = hit ? GruntTarget : NoTarget, life = hit ? 12f : 3f,
            };
            st.shells.Add(shell);
            Emit(SkirmishEventKind.MissileFired, shell.id, s.gunnerPost, hit ? st.weakPoint : s.gunnerPost + aim * 200f);
        }

        void TickBack(float dt)
        {
            if (back == null) return;
            back.Solo = Solo;
            back.FireShells = !Solo;
            back.Tick(dt, State.mech, false, PilotSide.Left);
            foreach (var e in back.Events) ShellEvent(back, State.backIndex, e);
            CopyBack();
        }

        void CopyBack()
        {
            var st = State;
            st.backPosition = back.Position; st.backHp = back.Hp; st.backStep = back.Step; st.backShell = back.ShellWindup;
        }

        /// <summary>돌격형의 큰 탄 사건이면 처리하고 true.</summary>
        bool ShellEvent(GruntDuel from, int index, GruntEvent e)
        {
            var muzzle = from.Position + Vector3.up * (Settings.gruntHeight * 0.6f);
            if (e.Kind == GruntEventKind.ShellWindupStarted)
            {
                Emit(SkirmishEventKind.GruntShellWindup, index, muzzle, MechChest);
                return true;
            }
            if (e.Kind != GruntEventKind.ShellFired) return false;
            FireBigShell(muzzle);
            return true;
        }

        /// <summary>메카 가슴을 향해 느린 큰 탄을 쏜다. 옆으로 피하면 지나가서 사라진다.</summary>
        void FireBigShell(Vector3 from, float speedScale = 1f)
        {
            var s = Settings;
            var to = MechChest;
            float speed = s.bigShellSpeed * Mathf.Max(0.1f, speedScale);
            var shell = new SkirmishShell
            {
                id = nextShellId++, kind = ShellKind.BigShell, position = from,
                velocity = (to - from).normalized * speed, target = -1, hitsLeft = s.bigShellHits,
                life = Vector3.Distance(from, to) / speed + (s.bigShellTurn > 0f ? 4f : 1.5f),
            };
            State.shells.Add(shell);
            Emit(SkirmishEventKind.ShellFired, shell.id, from, to);
        }

        /// <summary>보스가 다음에 칠 묶음을 정해 준다(시험, 확인용).</summary>
        public void ForceBossPattern(params GruntAttack[] sequence) { if (grunt != null && grunt.Alive) grunt.Force(sequence); }
        /// <summary>보스가 지금 치는 줄에 남은 공격의 수(확인용).</summary>
        public int BossPlannedLeft => grunt != null ? grunt.PlannedLeft : 0;
        /// <summary>보스가 지금까지 고른 줄의 수(확인용).</summary>
        public int BossPatterns => grunt != null ? grunt.Patterns : 0;
        /// <summary>같은 것인데 포를 쏠 때 서는 거리를 정해 준다(0 = 멀리).</summary>
        public void ForceBossLine(float range, params GruntAttack[] sequence) { if (grunt != null && grunt.Alive) grunt.ForceAt(range, sequence); }
        /// <summary>같은 것인데 일격마다 박자와 종류를 정해 준다.</summary>
        public void ForceBossBeats(float range, params Beat[] beats) { if (grunt != null && grunt.Alive) grunt.ForceBeats(range, beats); }
        /// <summary>보스가 다음에 칠 줄(기획 문서 7절의 번호)을 정해 준다(시험, 확인용). variants면 2막처럼 끝이 갈린다. charge가 0이 아니면 모으는 공격을 그 단계까지 모은다.</summary>
        public void ForceBossDocLine(BossLine line, bool variants = false, int charge = 0)
        {
            if (grunt == null || !grunt.Alive) return;
            grunt.ForceLine(line, variants);
            grunt.ForceCharge = charge;
        }

        /// <summary>보스의 왼팔 포구(규칙이 쓰는 어림 자리: 가슴 높이, 로봇 쪽으로 10, 보스의 왼쪽으로 6).</summary>
        Vector3 BossMuzzle()
        {
            var toward = SkirmishMath.Flat(State.mech - grunt.Position);
            if (toward == Vector3.zero) toward = Vector3.forward;
            return grunt.Position + Vector3.up * (Settings.gruntHeight * 0.62f) + toward * 10f + Vector3.Cross(toward, Vector3.up) * 6f;
        }

        /// <summary>조준선이 가리키는 자리(로봇의 가슴 높이).</summary>
        Vector3 BossAim() => grunt.AimPoint + Vector3.up * Settings.mechChestHeight;

        /// <summary>
        /// 보스의 포탄이 조준선이 멈춘 자리로 곧게 나간다. 로봇이 그 선에서 벗어나 있으면 지나쳐서 뒤에서 터진다.
        /// 그 너머에 부서지는 건물이 있으면 건물까지 날아가 거기서 터진다(2026-12-14, 건물은 화면 쪽이 부순다. <see cref="ArenaWreck"/>).
        /// </summary>
        void FireBossCannon(bool charged)
        {
            var s = Settings;
            Vector3 from = BossMuzzle(), to = BossAim();
            float speed = charged ? s.bossChargedSpeed : s.bossShellSpeed;
            var direction = (to - from).normalized;
            float past = 0.45f * speed, wall = ArenaWreck.Distance(to, direction, ArenaWreck.ShellReach);
            if (wall >= 0f) past = wall;
            var shell = new SkirmishShell
            {
                id = nextShellId++, kind = charged ? ShellKind.ChargedShell : ShellKind.CannonShell, position = from,
                velocity = direction * speed, target = -1,
                life = (Vector3.Distance(from, to) + past) / speed,
            };
            State.shells.Add(shell);
            Emit(SkirmishEventKind.BossCannonFired, charged ? 1 : 0, from, to);
        }

        /// <summary>땅 울림: 보스가 내리밟은 자리(로봇 쪽으로 한 걸음 앞)에서 충격이 땅을 타고 퍼진다.</summary>
        void FireQuake()
        {
            var toward = SkirmishMath.Flat(State.mech - grunt.Position);
            if (toward == Vector3.zero) toward = Vector3.forward;
            var origin = grunt.Position + toward * 6f;
            origin.y = State.mech.y;
            // 줄의 둘째 충격파는 빠르다.
            float speed = Mathf.Max(1f, grunt.Spec.quakeSpeed) * (grunt.Kind == 1 ? Mathf.Max(1f, grunt.Spec.quakeQuick) : 1f);
            var shell = new SkirmishShell
            {
                id = nextShellId++, kind = ShellKind.Shockwave, position = origin, from = origin, to = origin,
                velocity = toward * speed, target = -1, life = grunt.Spec.quakeReach / speed,
            };
            State.shells.Add(shell);
            Emit(SkirmishEventKind.QuakeStruck, shell.id, origin, origin);
        }

        /// <summary>구조물 던지기: 왼손을 떠난 구조물이 높이 떠서 지금 로봇이 있는 자리에 떨어진다.</summary>
        void ThrowWreck()
        {
            var toward = SkirmishMath.Flat(State.mech - grunt.Position);
            if (toward == Vector3.zero) toward = Vector3.forward;
            var hand = grunt.Position + Vector3.up * (Settings.gruntHeight * 0.95f) + toward * 8f;
            // 쇳덩이는 높이 떠서 로봇의 발밑에 떨어지고, 파이프는 가슴으로 곧게 온다.
            bool pipe = grunt.Kind == 1;
            var land = pipe ? MechChest : State.mech;
            float flight = Mathf.Max(0.3f, pipe ? grunt.Spec.pipeFlight : grunt.Spec.throwFlight);
            var shell = new SkirmishShell
            {
                id = nextShellId++, kind = pipe ? ShellKind.Pipe : ShellKind.Wreck, position = hand, from = hand, to = land, duration = flight,
                velocity = (land - hand) / flight, target = -1, life = flight + 1f,
            };
            State.shells.Add(shell);
            Emit(SkirmishEventKind.WreckThrown, shell.id, hand, land);
        }

        static readonly GruntSpec DefaultSpec = new GruntSpec();
        int lastStrikeSeq;

        void CopyGrunt()
        {
            var st = State;
            st.pursuit = grunt.Pursuit;
            st.bossDriven = grunt.Driven;
            st.guardEnergy = grunt.GuardEnergy;
            st.fistChain = grunt.FistChain;
            st.heavyHit = grunt.HeavyHit;
            st.bossDamage = 1f - Mathf.Clamp01(grunt.Hp / Mathf.Max(1f, grunt.MaxHp));
            st.gruntAiming = grunt.CannonUp;
            if (st.gruntAiming) { st.gruntAim = BossAim(); st.gruntMuzzle = BossMuzzle(); }
            st.gruntPosition = grunt.Position; st.gruntHp = grunt.Hp; st.gruntStep = grunt.Step;
            st.gruntTimer = grunt.Timer; st.gruntAttack = grunt.Attack; st.gruntShell = grunt.ShellWindup;
            st.gruntSide = grunt.Side; st.gruntImpactIn = grunt.ImpactIn;
            st.gruntLine = grunt.Line; st.gruntBeat = (byte)Mathf.Clamp(grunt.BeatIndex, 0, 255); st.gruntKind = grunt.Kind;
            st.gruntCharge = (byte)grunt.ChargeStage; st.gruntRed = grunt.Red;
            st.gruntPosture = grunt.PostureFraction; st.gruntBlock = grunt.BlockShow; st.gruntBroken = grunt.Broken; st.gruntBreaker = (byte)grunt.BreakerAt; st.gruntCannonHeat = grunt.CannonHeatFraction; st.gruntCannonBroken = grunt.CannonBroken;
            st.gruntShake = grunt.Step == GruntStep.Rise || grunt.Step == GruntStep.Hold || grunt.Step == GruntStep.Strike ? grunt.Shake : 0f;
        }

        /// <summary>특별한 공격을 놓쳤거나(맞음) 맞혔을 때(막음, 비킴) 연속으로 놓친 횟수를 고친다.</summary>
        void Missed(GruntAttack attack, bool missed)
        {
            var st = State;
            byte Next(byte now) => missed ? (byte)Mathf.Min(now + 1, 9) : (byte)0;
            if (attack == GruntAttack.Feint) st.missFeint = Next(st.missFeint);
            else if (attack == GruntAttack.BigSlam) st.missBig = Next(st.missBig);
            else if (attack == GruntAttack.Thrust || attack == GruntAttack.Rush) st.missThrust = Next(st.missThrust);
        }

        void DamageMech(float amount)
        {
            if (Settings.Exhibition) amount *= Settings.demoDamageTaken;
            State.hull = Mathf.Max(0f, State.hull - amount);
        }

        void OnGruntEvent(GruntEvent e)
        {
            var st = State;
            var center = grunt.Position + Vector3.up * (Settings.gruntHeight * 0.5f);
            // 닿음 판정으로 난 막힘·맞음은 실제로 닿은 자리에서 일어난다(불꽃, 소리). 아니면 로봇의 가슴.
            var struckAt = grunt.TouchedNow ? grunt.LastTouchPoint : MechChest;
            switch (e.Kind)
            {
                case GruntEventKind.Driven:
                    Emit(SkirmishEventKind.BossDriven, 0, MechChest, center);
                    break;
                case GruntEventKind.Braced:
                    bool wall = e.Amount > 0f;
                    Emit(SkirmishEventKind.BossBraced, wall ? 1 : 0, grunt.DriveOrigin + Vector3.up * (wall ? grunt.WallPoint.y : 0f),
                        wall ? grunt.WallPoint : grunt.Position);
                    break;
                case GruntEventKind.Arrived: Emit(SkirmishEventKind.GruntArrived, st.gruntIndex, center, MechChest); break;
                case GruntEventKind.TelegraphStarted:
                    if (grunt.BeatIndex <= 1) pushedInLine = false;
                    Emit(SkirmishEventKind.GruntTelegraph, (int)e.Attack, center, MechChest);
                    break;
                case GruntEventKind.Blocked:
                    Missed(e.Attack, false);
                    MeleePush(e.Attack, true);
                    Emit(SkirmishEventKind.GruntBlocked, (int)e.Attack, center, struckAt);
                    break;
                case GruntEventKind.PerfectBlocked:
                    Missed(e.Attack, false);
                    st.slowMotion = Settings.perfectSlowSeconds;
                    Emit(SkirmishEventKind.GruntPerfectBlock, (int)e.Attack, center, struckAt);
                    break;
                case GruntEventKind.RobotHit:
                    Missed(e.Attack, true);
                    DamageMech(e.Amount);
                    MeleePush(e.Attack, false);
                    Emit(SkirmishEventKind.MechHit, -1, center, struckAt);
                    break;
                case GruntEventKind.HeliShot:
                {
                    // 붉은 선이 가던 P2의 얼굴로 나간다. 숨어 있지 않으면 포가 멈춘다.
                    bool hit = !Solo && !gunner.hide;
                    if (hit) st.cannonJam = Settings.heliJamSeconds;
                    Emit(SkirmishEventKind.HeliShot, hit ? 1 : 0, center, Settings.gunnerPost);
                    break;
                }
                case GruntEventKind.SwarmCalled:
                {
                    if (Settings.Exhibition) break;
                    // 동쪽에서 한꺼번에: 옆으로 벌리고 조금씩 뒤로 물려서, 차례로 닿게 한다.
                    Emit(SkirmishEventKind.SwarmCalled, st.gruntIndex, center, Settings.droneFrom);
                    int count = Solo ? Mathf.Max(1, Settings.swarmCount / 2) : Settings.swarmCount;
                    var from = Settings.droneFrom;
                    var behind = (from - MechChest).normalized;
                    var side = Vector3.Cross(Vector3.up, behind).normalized;
                    for (int i = 0; i < count; i++)
                        FireBigShell(from + side * ((i - (count - 1) * 0.5f) * 24f) + behind * (i * 12f));
                    droneTimer = Mathf.Max(droneTimer, DroneInterval);
                    break;
                }
                case GruntEventKind.Whiffed:
                {
                    // 대검은 보스 앞, 로봇이 있던 쪽 땅에 떨어진다.
                    var reach = SkirmishMath.Flat(st.mech - grunt.Position);
                    var ground = grunt.Position + reach * Mathf.Min(Settings.swordReach + 4f, Vector3.Distance(st.mech, grunt.Position) - 4f);
                    Emit(SkirmishEventKind.GruntWhiffed, (int)e.Attack, center, ground);
                    break;
                }
                case GruntEventKind.Evaded: Emit(SkirmishEventKind.GruntEvaded, st.gruntIndex, center, MechChest); break;
                case GruntEventKind.CannonFired: FireBossCannon(e.Amount > 0.5f); break;
                case GruntEventKind.CannonBurst: Emit(SkirmishEventKind.BossCannonBurst, st.gruntIndex, BossMuzzle(), BossMuzzle()); break;
                case GruntEventKind.QuakeStruck: FireQuake(); break;
                case GruntEventKind.Thrown: ThrowWreck(); break;
                case GruntEventKind.Covered: Emit(SkirmishEventKind.GruntCovered, st.gruntIndex, center, Settings.gunnerPost); break;
                case GruntEventKind.Shaken: Emit(SkirmishEventKind.GruntShaken, (int)e.Attack, Settings.gunnerPost, center); break;
                // Id는 지나간 공격(찌르며 돌진, 모아 돌진).
                case GruntEventKind.ThrustPassed: Missed(GruntAttack.Thrust, false); Emit(SkirmishEventKind.ThrustPassed, (int)e.Attack, center, MechChest); break;
                case GruntEventKind.WeaponsBroken:
                    // 보스의 일격에 검이 부러진다. 방패는 끝까지 남는다(기획 문서 2절). 이후로는 방패로 받고 주먹으로 친다.
                    st.swordBroken = true;
                    st.slowMotion = Settings.breakSlowSeconds;
                    Emit(SkirmishEventKind.SwordBroken, -1, center, MechGun);
                    break;
                case GruntEventKind.PunchHit:
                    if (NaturalFinish && grunt.Hp <= 0f) FinishHit(mech.leftPunch);
                    else Emit(SkirmishEventKind.PunchHit, st.gruntIndex, MechChest, center, mech.leftPunch);
                    break;
                case GruntEventKind.PunchBounced: Emit(SkirmishEventKind.PunchBounced, st.gruntIndex, MechChest, center, mech.leftPunch); break;
                case GruntEventKind.GuardClosed: Emit(SkirmishEventKind.GuardClosed, st.gruntIndex, center, center); break;
                case GruntEventKind.GuardBroken: Emit(SkirmishEventKind.GuardBroken, st.gruntIndex, center, center); break;
                case GruntEventKind.Down:
                    st.gruntsDown++;
                    gruntWait = back != null ? Settings.gruntSwapSeconds : Settings.gruntGap;
                    Emit(SkirmishEventKind.GruntDown, st.gruntIndex, center, center);
                    break;
            }
        }

        /// <summary>조준선이 살아 있는 돌격형에 닿는 거리. 안 닿으면 false.</summary>
        bool GruntOnRay(Vector3 origin, Vector3 direction, out float distance)
        {
            distance = float.MaxValue;
            if (grunt == null || !grunt.Alive) return false;
            var s = Settings;
            var a = grunt.Position + Vector3.up * s.gruntRadius;
            var b = grunt.Position + Vector3.up * (s.gruntHeight - s.gruntRadius);
            if (SkirmishMath.RayToSegment(origin, direction, a, b, out float t) > s.gruntRadius) return false;
            distance = t;
            return true;
        }

        void TickEnemy(SkirmishEnemy e, float dt)
        {
            if (!e.Alive) return;
            var s = Settings;
            bool isG4 = e.id == G4;
            e.staggerImmunity = Mathf.Max(0f, e.staggerImmunity - dt);
            switch (e.step)
            {
                case EnemyStep.Advance:
                    var post = isG4 ? s.g4Post : s.g3Post;
                    e.position = Vector3.MoveTowards(e.position, post, (isG4 ? s.g4Speed : s.g3Speed) * dt);
                    if ((e.position - post).sqrMagnitude < 0.0001f) { e.atPost = true; BeginWindup(e); }
                    break;
                case EnemyStep.Windup:
                    e.timer -= dt;
                    if (e.timer > 0f) break;
                    Fire(e);
                    e.step = EnemyStep.Recover;
                    e.timer = isG4 ? s.g4Recover : s.g3Recover;
                    break;
                case EnemyStep.Recover:
                    e.timer -= dt;
                    if (e.timer <= 0f) BeginWindup(e);
                    break;
                case EnemyStep.Stagger:
                    e.timer -= dt;
                    if (e.timer > 0f) break;
                    if (e.atPost) BeginWindup(e); else e.step = EnemyStep.Advance;
                    break;
            }
        }

        void BeginWindup(SkirmishEnemy e)
        {
            e.step = EnemyStep.Windup;
            e.timer = e.id == G4 ? Settings.g4Charge : Settings.g3Windup;
            e.windupDamage = 0f;
            Emit(SkirmishEventKind.WindupStarted, e.id, EnemyMuzzle(e.id), e.id == G4 ? Settings.furnacePoint : MechChest);
        }

        void Fire(SkirmishEnemy e)
        {
            var s = Settings;
            bool isG4 = e.id == G4;
            var from = EnemyMuzzle(e.id);
            var to = isG4 ? s.furnacePoint : MechChest;
            float speed = isG4 ? s.furnaceShellSpeed : s.bigShellSpeed;
            float distance = Vector3.Distance(from, to);
            var shell = new SkirmishShell
            {
                id = nextShellId++,
                kind = isG4 ? ShellKind.FurnaceShell : ShellKind.BigShell,
                position = from,
                velocity = (to - from).normalized * speed,
                target = -1,
                hitsLeft = isG4 ? 0 : s.bigShellHits,
                // 큰 탄은 메카가 옆으로 피하면 지나가서 사라진다.
                life = distance / speed + (isG4 ? 0f : 1.5f),
            };
            State.shells.Add(shell);
            Emit(SkirmishEventKind.ShellFired, shell.id, from, to);
        }

        void Damage(SkirmishEnemy e, float amount, bool heavy)
        {
            if (!e.Alive) return;
            e.hp -= amount;
            if (e.hp <= 0f)
            {
                e.hp = 0f;
                e.step = EnemyStep.Dead;
                if (State.lockTarget == e.id) { State.lockTarget = -1; State.lockProgress = 0f; }
                Emit(SkirmishEventKind.EnemyDown, e.id, EnemyCenter(e.id), EnemyCenter(e.id));
                return;
            }
            bool stagger = heavy;
            if (!heavy && e.step == EnemyStep.Windup)
            {
                e.windupDamage += amount;
                stagger = e.windupDamage >= (e.id == G4 ? Settings.g4InterruptDamage : Settings.g3InterruptDamage);
            }
            if (!stagger || e.staggerImmunity > 0f || e.step == EnemyStep.Stagger) return;
            e.step = EnemyStep.Stagger;
            e.timer = Settings.staggerSeconds;
            e.staggerImmunity = Settings.staggerSeconds + Settings.staggerImmunity;
            e.windupDamage = 0f;
            Emit(SkirmishEventKind.EnemyStaggered, e.id, EnemyCenter(e.id), EnemyCenter(e.id));
        }

        /// <summary>조준선이 처음 닿는 살아 있는 적. 없으면 -1.</summary>
        public int EnemyOnRay(Vector3 origin, Vector3 direction, out float distance)
        {
            int best = -1;
            distance = float.MaxValue;
            var s = Settings;
            foreach (var e in State.enemies)
            {
                if (!e.Alive) continue;
                var a = e.position + Vector3.up * s.enemyRadius;
                var b = e.position + Vector3.up * (s.enemyHeight - s.enemyRadius);
                if (SkirmishMath.RayToSegment(origin, direction, a, b, out float t) > s.enemyRadius || t >= distance) continue;
                distance = t;
                best = e.id;
            }
            return best;
        }

        SkirmishShell BigShellOnRay(Vector3 origin, Vector3 direction, out float distance)
        {
            SkirmishShell best = null;
            distance = float.MaxValue;
            foreach (var shell in State.shells)
            {
                if (shell.kind != ShellKind.BigShell) continue;
                if (SkirmishMath.RayToSegment(origin, direction, shell.position, shell.position, out float t) > Settings.bigShellRadius || t >= distance) continue;
                distance = t;
                best = shell;
            }
            return best;
        }

        void MechGunFire(float dt)
        {
            mechGunCooldown -= dt;
            var aim = mech.aim;
            if (!Settings.mechGun || !mech.fire || mechGunCooldown > 0f || !SkirmishMath.Direction(ref aim)) return;
            mechGunCooldown = Settings.mechGunInterval;
            int hit = EnemyOnRay(MechGun, aim, out float d);
            Emit(SkirmishEventKind.MechGunShot, hit, MechGun, MechGun + aim * (hit >= 0 ? d : 400f));
            if (hit >= 0) Damage(State.enemies[hit], Settings.mechGunDamage, false);
        }

        void CannonFire(float dt)
        {
            var st = State; var s = Settings;
            st.cannonHeat = Mathf.Max(0f, st.cannonHeat - s.cannonCooling * dt);
            st.cannonJam = Mathf.Max(0f, st.cannonJam - dt);
            if (st.cannonOverheated && st.cannonHeat <= s.cannonResumeHeat) st.cannonOverheated = false;
            cannonCooldown -= dt;
            var aim = gunner.aim;
            if (!gunner.fire || st.cannonOverheated || cannonCooldown > 0f || !SkirmishMath.Direction(ref aim)) return;
            // 보스의 일격을 맞은 뒤에는 잠시 포가 멈춘다.
            if (st.cannonJam > 0f) return;
            // 스캔하는 동안에는 포가 나가지 않는다.
            if (ScanMode && !Solo && gunner.lockHeld) return;
            // 준비 장면: 떠오르는 동안에는 포를 잡지 않는다.
            bool setup = s.intro && st.stage == SceneStage.Setup;
            if (setup && st.lift < 1f) return;
            cannonCooldown = s.cannonInterval;
            st.cannonHeat += s.cannonHeatPerShot;
            if (st.cannonHeat >= 1f) { st.cannonHeat = 1f; st.cannonOverheated = true; }
            // 준비 장면: 폐차 셋을 쏴 본다.
            if (setup && WreckOnRay(s.gunnerPost, aim, out int wreck, out float wreckDistance))
            {
                Emit(SkirmishEventKind.CannonShot, -1, s.gunnerPost, s.gunnerPost + aim * wreckDistance);
                byte bit = (byte)(SkirmishState.TryWreck << wreck);
                if ((st.tried & bit) == 0)
                {
                    st.tried |= bit;
                    Emit(SkirmishEventKind.WreckHit, wreck, s.wrecks[wreck], s.wrecks[wreck]);
                }
                return;
            }

            int enemy = EnemyOnRay(s.gunnerPost, aim, out float enemyDistance);
            var shell = BigShellOnRay(s.gunnerPost, aim, out float shellDistance);
            bool shellFirst = shell != null && shellDistance < enemyDistance;
            // 돌격형이 탄이나 다른 적보다 앞에 있으면 돌격형이 맞는다(가드 깨기).
            if (GruntOnRay(s.gunnerPost, aim, out float gruntDistance) && gruntDistance < Mathf.Min(enemyDistance, shellDistance))
            {
                Emit(SkirmishEventKind.CannonShot, -1, s.gunnerPost, s.gunnerPost + aim * gruntDistance);
                // 막이 끝난 뒤에는 더 깎이지 않는다.
                if (actEnded) return;
                float before = grunt.Hp;
                grunt.CannonHit(s.cannonDamage);
                st.statGunnerDamage += Mathf.Max(0f, before - grunt.Hp);
                // 닫힌 보스에게는 튕긴다. 마무리에서 가슴을 쏘는 것은 튕긴 것으로 치지 않는다.
                if (grunt.Hp >= before && grunt.Spec.openOnlyWhenStaggered && grunt.Step != GruntStep.Stagger && st.finale == FinaleStep.None) st.cannonBounced = true;
                foreach (var e in grunt.Events)
                    if (e.Kind == GruntEventKind.GuardBroken || e.Kind == GruntEventKind.Shaken || e.Kind == GruntEventKind.Covered) OnGruntEvent(e);
                CopyGrunt();
                return;
            }
            float reach = shellFirst ? shellDistance : enemy >= 0 ? enemyDistance : 400f;
            Emit(SkirmishEventKind.CannonShot, shellFirst ? shell.id : enemy, s.gunnerPost, s.gunnerPost + aim * reach);
            if (shellFirst)
            {
                if (--shell.hitsLeft > 0) return;
                st.shells.Remove(shell);
                Emit(SkirmishEventKind.ShellIntercepted, shell.id, shell.position, shell.position);
            }
            else if (enemy >= 0) Damage(st.enemies[enemy], s.cannonDamage, false);
        }

        void MissileLock(float dt)
        {
            var st = State; var s = Settings;
            // 마무리에서는 지시기 버튼이 "같이 끝내기"의 P2 몫이다. 스캔과 강한 탄은 쉰다.
            if (st.finale != FinaleStep.None) { st.lockTarget = -1; st.lockProgress = 0f; return; }
            if (ScanMode) { Scan(dt); return; }
            if (gunner.cancel) { lockCancelled = true; st.lockTarget = -1; st.lockProgress = 0f; }
            if (gunner.lockHeld)
            {
                if (!lockCancelled)
                {
                    var pointer = gunner.pointer;
                    int target = SkirmishMath.Direction(ref pointer) ? LockOnRay(s.gunnerPost, pointer) : -1;
                    if (target < 0 || st.missiles <= 0) { st.lockTarget = -1; st.lockProgress = 0f; }
                    else if (target != st.lockTarget) { st.lockTarget = target; st.lockProgress = 0f; }
                    else st.lockProgress = Mathf.Min(1f, st.lockProgress + dt / s.lockSeconds);
                }
            }
            else
            {
                // 놓는 순간: 잠금이 끝났을 때만 발사하고 미사일을 쓴다.
                if (lockWasHeld && !lockCancelled && st.lockTarget >= 0 && st.lockProgress >= 1f && st.missiles > 0)
                {
                    st.missiles--;
                    var shell = new SkirmishShell
                    {
                        id = nextShellId++, kind = ShellKind.Missile, position = s.gunnerPost,
                        velocity = (TargetCenter(st.lockTarget) - s.gunnerPost).normalized * s.missileSpeed,
                        target = st.lockTarget, life = 12f,
                    };
                    st.shells.Add(shell);
                    Emit(SkirmishEventKind.MissileFired, shell.id, s.gunnerPost, TargetCenter(st.lockTarget));
                }
                st.lockTarget = -1;
                st.lockProgress = 0f;
                lockCancelled = false;
            }
            lockWasHeld = gunner.lockHeld;
        }

        void TickShells(float dt)
        {
            var st = State; var s = Settings;
            // 이번 틱에 검이나 주먹을 휘둘렀나(던진 구조물을 쳐서 떨어뜨릴 때 본다).
            bool struck = mech.swinging || mech.punchSeq != lastStrikeSeq;
            lastStrikeSeq = mech.punchSeq;
            var bossSpec = grunt != null ? grunt.Spec : DefaultSpec;
            for (int i = st.shells.Count - 1; i >= 0; i--)
            {
                var shell = st.shells[i];
                shell.life -= dt;
                bool done = false;
                switch (shell.kind)
                {
                    case ShellKind.BigShell:
                        // 로봇이 걸어 다니므로 자폭 드론은 로봇을 따라 방향을 튼다(걸어서 그냥 벗어나지 못한다. 막거나 P2가 쏴야 한다).
                        if (s.bigShellTurn > 0f)
                        {
                            var want = (MechChest - shell.position).normalized * shell.velocity.magnitude;
                            shell.velocity = Vector3.RotateTowards(shell.velocity, want, s.bigShellTurn * Mathf.Deg2Rad * dt, 0f);
                        }
                        shell.position += shell.velocity * dt;
                        if (Vector3.Distance(shell.position, MechChest) <= s.bigShellContact)
                        {
                            var incoming = SkirmishMath.Flat(shell.position - shell.velocity * 0.5f - MechChest);
                            bool blocked = st.guarding && st.guardDirection.sqrMagnitude > 0f &&
                                           Vector3.Angle(st.guardDirection, incoming) <= s.guardDegrees;
                            if (blocked) Emit(SkirmishEventKind.ShellBlocked, shell.id, shell.position, MechChest);
                            else
                            {
                                DamageMech(s.bigShellDamage);
                                Emit(SkirmishEventKind.MechHit, shell.id, shell.position, MechChest);
                            }
                            done = true;
                        }
                        else if (shell.life <= 0f)
                        {
                            Emit(SkirmishEventKind.ShellMissed, shell.id, shell.position, shell.position);
                            done = true;
                        }
                        break;

                    case ShellKind.CannonShell:
                    case ShellKind.ChargedShell:
                    {
                        bool charged = shell.kind == ShellKind.ChargedShell;
                        var before = shell.position;
                        shell.position += shell.velocity * dt;
                        // 빠른 탄이라 한 틱에 지나친 것도 본다: 지난 자리와 지금 자리 사이에서 가슴에 가장 가까운 점.
                        var path = shell.position - before;
                        float along = path.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(MechChest - before, path) / path.sqrMagnitude) : 0f;
                        var nearest = before + path * along;
                        if (Vector3.Distance(nearest, MechChest) <= (charged ? s.bossChargedContact : s.bossShellContact))
                        {
                            var incoming = SkirmishMath.Flat(-shell.velocity);
                            bool blocked = st.guarding && st.guardDirection.sqrMagnitude > 0f &&
                                           Vector3.Angle(st.guardDirection, incoming) <= s.guardDegrees;
                            if (blocked && charged && grunt != null && grunt.Alive && grunt.GuardHeldFor <= s.grunt.perfectWindow)
                            {
                                // 딱 맞춰 받아쳤다: 포탄이 보스에게 되돌아간다.
                                var back = grunt.Position + Vector3.up * (s.gruntHeight * 0.55f);
                                shell.kind = ShellKind.ReflectedShell;
                                shell.position = nearest;
                                shell.velocity = (back - nearest).normalized * s.bossChargedSpeed;
                                shell.life = 4f;
                                st.slowMotion = s.perfectSlowSeconds;
                                Emit(SkirmishEventKind.GruntPerfectBlock, (int)GruntAttack.ChargedShot, nearest, MechChest);
                                Emit(SkirmishEventKind.ShellReflected, shell.id, nearest, back);
                                break;
                            }
                            if (charged) Push(shell.velocity, MechSlide.Metres(GruntAttack.ChargedShot, blocked));
                            float damage = charged ? s.bossChargedDamage : s.bossShellDamage;
                            if (blocked) damage = charged && !s.Exhibition ? damage * 0.5f : 0f;
                            if (blocked) Emit(SkirmishEventKind.ShellBlocked, shell.id, nearest, MechChest);
                            if (damage > 0f)
                            {
                                DamageMech(damage);
                                Emit(SkirmishEventKind.MechHit, shell.id, nearest, MechChest);
                            }
                            done = true;
                        }
                        else if (shell.life <= 0f)
                        {
                            Emit(SkirmishEventKind.ShellMissed, shell.id, shell.position, shell.position);
                            done = true;
                        }
                        break;
                    }

                    case ShellKind.Shockwave:
                    {
                        // 충격의 앞머리가 땅을 타고 로봇 쪽으로 온다. 걸어도 물러나도 닿는다. 닿을 때 보스 쪽으로 막고 있으면 버틴다.
                        shell.age += dt;
                        var reach = st.mech - shell.from; reach.y = 0f;
                        float distance = reach.magnitude, radius = shell.age * shell.velocity.magnitude;
                        var outward = distance > 0.01f ? reach / distance : Vector3.forward;
                        shell.position = shell.from + outward * Mathf.Min(radius, distance);
                        if (radius >= distance)
                        {
                            bool blocked = st.guarding && st.guardDirection.sqrMagnitude > 0f && Vector3.Angle(st.guardDirection, -outward) <= s.guardDegrees;
                            if (blocked) Emit(SkirmishEventKind.ShellBlocked, shell.id, shell.position + Vector3.up * 4f, MechChest);
                            else
                            {
                                DamageMech(bossSpec.quakeDamage);
                                Emit(SkirmishEventKind.MechHit, shell.id, shell.position, MechChest);
                            }
                            done = true;
                        }
                        else if (shell.life <= 0f) done = true;
                        break;
                    }

                    case ShellKind.Wreck:
                    {
                        // 던진 구조물: 높이 떠서 던진 순간 로봇이 있던 자리에 떨어진다.
                        shell.age += dt;
                        float u = Mathf.Clamp01(shell.age / Mathf.Max(0.1f, shell.duration));
                        var before = shell.position;
                        shell.position = Vector3.Lerp(shell.from, shell.to, u) + Vector3.up * (bossSpec.throwArc * 4f * u * (1f - u));
                        if (dt > 0f) shell.velocity = (shell.position - before) / dt;
                        // 내려오는 동안 가까이 왔을 때 검이나 주먹을 휘두르면 쳐서 떨어뜨린다.
                        if (u > 0.5f && struck && Vector3.Distance(shell.position, MechChest) <= bossSpec.throwStrike)
                        {
                            Emit(SkirmishEventKind.ShellIntercepted, shell.id, MechChest, shell.position);
                            done = true;
                            break;
                        }
                        if (u < 1f) break;
                        var off = st.mech - shell.to; off.y = 0f;
                        if (off.magnitude <= bossSpec.throwRadius)
                        {
                            bool blocked = st.guarding && st.guardDirection.sqrMagnitude > 0f &&
                                           Vector3.Angle(st.guardDirection, SkirmishMath.Flat(shell.from - MechChest)) <= s.guardDegrees;
                            if (!blocked || !s.Exhibition)
                            {
                                DamageMech(bossSpec.throwDamage * (blocked ? 0.5f : 1f));
                                Emit(SkirmishEventKind.MechHit, shell.id, shell.position, MechChest);
                            }
                            if (blocked) Emit(SkirmishEventKind.ShellBlocked, shell.id, shell.position, MechChest);
                        }
                        else Emit(SkirmishEventKind.ShellMissed, shell.id, shell.position, shell.position);
                        done = true;
                        break;
                    }

                    case ShellKind.Pipe:
                    {
                        // 던진 파이프: 던진 순간 로봇의 가슴이 있던 자리로 곧게(조금 휘어) 날아온다. 방패로 막으면 피해가 없다.
                        shell.age += dt;
                        float u = Mathf.Clamp01(shell.age / Mathf.Max(0.1f, shell.duration));
                        var before = shell.position;
                        shell.position = Vector3.Lerp(shell.from, shell.to, u) + Vector3.up * (6f * 4f * u * (1f - u));
                        if (dt > 0f) shell.velocity = (shell.position - before) / dt;
                        // 닿기 전에 검이나 주먹을 휘두르면 쳐서 떨어뜨린다.
                        if (u > 0.5f && struck && Vector3.Distance(shell.position, MechChest) <= bossSpec.throwStrike)
                        {
                            Emit(SkirmishEventKind.ShellIntercepted, shell.id, MechChest, shell.position);
                            done = true;
                            break;
                        }
                        if (u < 1f) break;
                        var off = MechChest - shell.to; off.y = 0f;
                        if (off.magnitude <= bossSpec.pipeRadius)
                        {
                            bool blocked = st.guarding && st.guardDirection.sqrMagnitude > 0f &&
                                           Vector3.Angle(st.guardDirection, SkirmishMath.Flat(shell.from - MechChest)) <= s.guardDegrees;
                            if (blocked) Emit(SkirmishEventKind.ShellBlocked, shell.id, shell.position, MechChest);
                            else
                            {
                                DamageMech(bossSpec.pipeDamage);
                                Emit(SkirmishEventKind.MechHit, shell.id, shell.position, MechChest);
                            }
                        }
                        else Emit(SkirmishEventKind.ShellMissed, shell.id, shell.position, shell.position);
                        done = true;
                        break;
                    }

                    case ShellKind.ReflectedShell:
                    {
                        if (grunt == null || !grunt.Alive || shell.life <= 0f)
                        {
                            Emit(SkirmishEventKind.ShellMissed, shell.id, shell.position, shell.position);
                            done = true;
                            break;
                        }
                        var chest = grunt.Position + Vector3.up * (s.gruntHeight * 0.55f);
                        float speed = shell.velocity.magnitude;
                        if (Vector3.Distance(shell.position, chest) <= speed * dt + s.gruntRadius * 0.5f)
                        {
                            Emit(SkirmishEventKind.ReflectedHit, shell.id, shell.position, chest);
                            if (grunt.Reflected(s.bossReflectDamage, grunt.Spec.reflectStagger))
                            {
                                Emit(SkirmishEventKind.EnemyStaggered, GruntTarget, chest, chest);
                                CopyGrunt();
                            }
                            done = true;
                        }
                        else
                        {
                            shell.velocity = (chest - shell.position).normalized * speed;
                            shell.position += shell.velocity * dt;
                        }
                        break;
                    }

                    case ShellKind.FurnaceShell:
                        shell.position += shell.velocity * dt;
                        if (shell.life <= 0f)
                        {
                            st.furnace = Mathf.Max(0, st.furnace - 1);
                            Emit(SkirmishEventKind.FurnaceHit, shell.id, s.furnacePoint, s.furnacePoint);
                            done = true;
                        }
                        break;

                    case ShellKind.Missile:
                        if (shell.target == NoTarget)
                        {
                            shell.position += shell.velocity * dt;
                            if (shell.life <= 0f)
                            {
                                Emit(SkirmishEventKind.MissileLost, shell.id, shell.position, shell.position);
                                done = true;
                            }
                            break;
                        }
                        bool atGrunt = shell.target == GruntTarget;
                        var enemy = atGrunt ? null : st.enemies[shell.target];
                        if (!(atGrunt ? GruntLockable : enemy.Alive) || shell.life <= 0f)
                        {
                            // 표적이 먼저 쓰러졌으면 미사일은 그대로 소모된다.
                            Emit(SkirmishEventKind.MissileLost, shell.id, shell.position, shell.position);
                            done = true;
                            break;
                        }
                        var center = TargetCenter(shell.target);
                        float step = s.missileSpeed * dt;
                        if (Vector3.Distance(shell.position, center) <= step + (!atGrunt ? s.enemyRadius : ScanMode ? 1f : s.gruntRadius))
                        {
                            Emit(SkirmishEventKind.MissileHit, shell.target, shell.position, center);
                            if (!atGrunt) Damage(enemy, s.missileDamage, true);
                            else if (StrongHit(ScanMode ? s.weakPointStagger : s.staggerSeconds))
                            {
                                // 강한 탄은 끊는 패다: 어떤 예고든 끊기고 튕겨난다.
                                Emit(SkirmishEventKind.EnemyStaggered, GruntTarget, center, center);
                                CopyGrunt();
                            }
                            done = true;
                        }
                        else
                        {
                            shell.velocity = (center - shell.position).normalized * s.missileSpeed;
                            shell.position += shell.velocity * dt;
                        }
                        break;
                }
                if (done) st.shells.RemoveAt(i);
            }
        }

        void Resolve()
        {
            var st = State;
            // 자폭 드론 장면에서는 지지 않는다(아직 배우는 중이다): 내구도가 바닥나면 한 번은 그 장면을 처음부터, 그다음에는 그냥 넘어간다. 재기동 횟수를 쓰지 않는다.
            if (Settings.intro && st.stage == SceneStage.Drones && st.hull <= 0f)
            {
                st.hull = Settings.mechHull;
                st.shells.RemoveAll(x => x.kind == ShellKind.BigShell);
                bool again = !introRetried;
                introRetried = true;
                Stage(again ? SceneStage.Drones : SceneStage.Entrance);
            }
            if (st.hull <= 0f || st.furnace <= 0)
            {
                if (st.rebootsLeft > 0)
                {
                    // 한 판에 한 번: 3초 "기체 재기동" 뒤에 그 장면의 처음부터.
                    st.rebootsLeft--;
                    st.statReboots++;
                    st.rebootTimer = Settings.rebootSeconds;
                    st.phase = SkirmishPhase.Rebooting;
                    Emit(SkirmishEventKind.Rebooting, st.furnace <= 0 ? G4 : G3, st.mech, st.mech);
                    return;
                }
                st.phase = SkirmishPhase.Failed;
                Emit(SkirmishEventKind.Failed, st.furnace <= 0 ? G4 : G3, st.mech, st.mech);
                return;
            }
            if (st.enemies[G3].Alive || st.enemies[G4].Alive) return;
            int gruntCount = Settings.grunts != null ? Settings.grunts.Length : 0;
            if (st.gruntsDown < gruntCount) return;
            foreach (var shell in st.shells)
                if (shell.kind != ShellKind.Missile) return;
            st.phase = SkirmishPhase.Cleared;
            Emit(SkirmishEventKind.Cleared, -1, st.mech, st.mech);
        }

        void Emit(SkirmishEventKind kind, int id, Vector3 from, Vector3 to, bool leftPunch = false) =>
            Events.Add(new SkirmishEvent { Kind = kind, Id = id, From = from, To = to, LeftPunch = leftPunch });
    }

    /// <summary>교전 판정에 쓰는 기하 계산. 순수 함수.</summary>
    public static class SkirmishMath
    {
        public static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
              float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        /// <summary>수평 방향만 남긴 단위 벡터. 거의 수직이면 0.</summary>
        public static Vector3 Flat(Vector3 v)
        {
            if (!Finite(v)) return Vector3.zero;
            v.y = 0f;
            return v.sqrMagnitude < 1e-8f ? Vector3.zero : v.normalized;
        }

        /// <summary>쓸 수 있는 방향이면 단위 벡터로 바꾸고 true.</summary>
        public static bool Direction(ref Vector3 v)
        {
            if (!Finite(v) || v.sqrMagnitude < 1e-8f) return false;
            v.Normalize();
            return true;
        }

        /// <summary>
        /// 반직선(origin + direction·t, t ≥ 0)과 선분 a–b 사이의 가장 가까운 거리.
        /// <paramref name="along"/>은 그때의 반직선 위 거리. direction은 단위 벡터.
        /// </summary>
        public static float RayToSegment(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, out float along)
        {
            var v = b - a;
            var w = origin - a;
            float bDot = Vector3.Dot(direction, v);
            float c = Vector3.Dot(v, v);
            float d = Vector3.Dot(direction, w);
            float e = Vector3.Dot(v, w);
            float denominator = c - bDot * bDot;
            float s = denominator > 1e-6f ? Mathf.Clamp01((e - bDot * d) / denominator) : 0f;
            along = bDot * s - d;
            if (along < 0f)
            {
                along = 0f;
                s = c > 1e-6f ? Mathf.Clamp01(e / c) : 0f;
            }
            return Vector3.Distance(origin + direction * along, a + v * s);
        }
    }
}
