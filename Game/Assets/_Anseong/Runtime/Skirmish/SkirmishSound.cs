using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 전투 소리. 규칙에는 관여하지 않고, 화면과 같이 상태와 그 틱의 사건만 보고 낸다(두 PC에서 따로 돈다).
    /// 자기 탈것의 소리(헬기 로터, 자기 포, 경고음)는 머리 안에서, 나머지는 일어난 자리에서 들린다.
    /// 소리 파일은 Audio/Clips에 있고 장면을 만드는 메뉴가 꽂는다. 비어 있는 칸은 그냥 안 난다.
    /// </summary>
    public class SkirmishSound : MonoBehaviour
    {
        [Serializable]
        public class Cue
        {
            public AudioClip[] clips = new AudioClip[0];
            [Range(0f, 2f)] public float volume = 1f;
            [Range(0.3f, 2f)] public float pitch = 1f;
            public AudioClip Pick(int n) => clips == null || clips.Length == 0 ? null : clips[Mathf.Abs(n) % clips.Length];
        }

        [Header("전체")]
        [SerializeField, Range(0f, 1f)] float master = 0.5f;
        [SerializeField, Range(0f, 1f), Tooltip("음악 크기. 0 = 끔.")] float musicVolume = 0.35f;
        [SerializeField, Range(0f, 1f), Tooltip("공장 배경음 크기.")] float ambienceVolume = 0.3f;
        [SerializeField, Min(1f), Tooltip("자리에서 나는 소리가 이 거리(m)까지는 줄지 않는다. 로봇이 35m라 크게 잡는다.")] float nearDistance = 30f;
        [SerializeField, Tooltip("보스전에서만 음악을 튼다.")] bool playMusic = true;

        [Header("계속 나는 소리")]
        public Cue music = new Cue();
        public Cue ambience = new Cue();
        public Cue heliRotor = new Cue();
        public Cue cannonLoop = new Cue();
        public Cue droneLoop = new Cue();
        public Cue jamAlarm = new Cue();

        [Header("로봇")]
        public Cue mechStep = new Cue();
        public Cue mechServo = new Cue();
        [Tooltip("쇠가 부딪힐 때마다 밑에 까는 낮고 묵직한 울림. 쇳소리만 나면 깡통 소리가 된다(선우 2026-12-01).")]
        public Cue clashBody = new Cue();
        public Cue block = new Cue();
        public Cue swordHit = new Cue();
        public Cue fistHit = new Cue();
        public Cue bounce = new Cue();
        public Cue gearBreak = new Cue();
        public Cue mechHit = new Cue();
        public Cue reboot = new Cue();

        [Header("보스")]
        public Cue bossStep = new Cue();
        public Cue bossSwing = new Cue();
        public Cue bossSlamSwing = new Cue();
        public Cue bossThrust = new Cue();
        public Cue bossStagger = new Cue();
        public Cue bossFall = new Cue();
        public Cue heliShot = new Cue();

        [Header("드론·미사일")]
        public Cue explodeSmall = new Cue();
        public Cue explodeLarge = new Cue();
        public Cue missile = new Cue();

        [Header("신호")]
        public Cue telegraph = new Cue();
        public Cue telegraphSpecial = new Cue();
        public Cue actChange = new Cue();
        public Cue weakShown = new Cue();
        public Cue radio = new Cue();

        [Header("간격")]
        [SerializeField, Min(0.1f), Tooltip("보스가 걸을 때 발소리 간격(초).")] float bossStepEvery = 0.9f;
        [SerializeField, Min(0.5f), Tooltip("로봇이 이만큼(m) 움직일 때마다 발소리(P1의 조종석 걸음을 모를 때만 쓴다. P2 화면 등).")] float mechStepEvery = 9f;
        [SerializeField, Min(0.05f), Tooltip("포 소리가 마지막 발사 뒤 이 시간(초) 동안 이어진다.")] float cannonTail = 0.15f;

        const int Voices = 14;
        readonly List<AudioSource> voices = new List<AudioSource>();
        AudioSource musicSource, ambienceSource, rotorSource, cannonSource, droneSource, alarmSource;
        int next, count, epoch = -1;
        float cannonUntil, bossStepIn, mechWalked;
        Vector3 lastMech, lastBoss;
        GruntStep lastStep;
        bool started;

        public void SetMusic(bool on) => playMusic = on;

        MechCameraFeel pilotFeel;
        int pilotSteps, pilotStarts, bossFootfalls;
        BossMotion bossMotion;
        float bossLookIn;
        /// <summary>P1 화면이면 조종석의 걸음을 넘긴다. 발소리가 조종석이 내려앉는 순간과 정확히 같은 때에 난다.</summary>
        public void SetPilotFeel(MechCameraFeel feel) => pilotFeel = feel;

        void Build()
        {
            if (started) return;
            started = true;
            for (int i = 0; i < Voices; i++) voices.Add(Source("Voice " + i, false));
            musicSource = Source("Music", true);
            ambienceSource = Source("Ambience", true);
            rotorSource = Source("Heli rotor", true);
            cannonSource = Source("Cannon", true);
            droneSource = Source("Drone", true);
            alarmSource = Source("Jam alarm", true);
        }

        AudioSource Source(string name, bool loop)
        {
            var go = new GameObject("Sound " + name);
            go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.dopplerLevel = 0f;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.minDistance = nearDistance;
            a.maxDistance = 1500f;
            return a;
        }

        /// <summary>한 번 나는 소리. inHead면 자리 없이 머리 안에서 난다.</summary>
        void Play(Cue cue, Vector3 at, bool inHead, float gain = 1f, float pitch = 1f)
        {
            var clip = cue?.Pick(count++);
            if (clip == null) return;
            var a = voices[next];
            cutAt[next] = 0f;
            next = (next + 1) % voices.Count;
            a.Stop();
            a.transform.position = at;
            a.spatialBlend = inHead ? 0f : 1f;
            a.clip = clip;
            a.volume = Mathf.Clamp01(cue.volume * gain * master);
            a.pitch = cue.pitch * pitch * UnityEngine.Random.Range(0.96f, 1.04f);
            a.Play();
        }

        /// <summary>
        /// 35m짜리 쇳덩이끼리 부딪히는 소리: 쇳소리(cue)에 낮은 울림(clashBody)을 겹친다. body는 울림의 크기(0 = 없음).
        /// </summary>
        void Clash(Cue cue, Vector3 at, bool inHead, float body, float gain = 1f, float pitch = 1f)
        {
            Play(cue, at, inHead, gain, pitch);
            if (body <= 0f) return;
            // 울림은 짧게 끊는다: 쿵 하는 첫머리만 쓰고 꼬리는 빨리 줄인다(길게 울리면 지저분하다, 선우 2026-12-01).
            int voice = next;
            Play(clashBody, at, inHead, body);
            if (voices[voice].isPlaying) cutAt[voice] = Time.time + clashBodySeconds;
        }

        readonly float[] cutAt = new float[Voices];
        [SerializeField, Min(0.05f), Tooltip("부딪힐 때 밑에 까는 울림을 이 시간(초) 뒤부터 빠르게 줄인다.")] float clashBodySeconds = 0.22f;

        void CutTails(float dt)
        {
            for (int i = 0; i < voices.Count; i++)
            {
                if (cutAt[i] <= 0f || Time.time < cutAt[i]) continue;
                var a = voices[i];
                a.volume = Mathf.MoveTowards(a.volume, 0f, 4f * dt);
                if (a.volume <= 0.001f || !a.isPlaying) { a.Stop(); cutAt[i] = 0f; }
            }
        }

        /// <summary>계속 나는 소리를 켜고 끈다. 크기는 부드럽게 따라간다.</summary>
        void Loop(AudioSource a, Cue cue, bool on, Vector3 at, bool inHead, float gain, float dt, float fade = 4f)
        {
            var clip = cue?.Pick(0);
            if (clip == null) { if (a.isPlaying) a.Stop(); return; }
            float target = on ? Mathf.Clamp01(cue.volume * gain * master) : 0f;
            if (on && !a.isPlaying) { a.clip = clip; a.volume = 0f; a.pitch = cue.pitch; a.Play(); }
            a.transform.position = at;
            a.spatialBlend = inHead ? 0f : 1f;
            a.volume = Mathf.MoveTowards(a.volume, target, fade * dt);
            if (!on && a.isPlaying && a.volume <= 0.001f) a.Stop();
        }

        /// <summary>이번 프레임의 상태와 그 틱의 사건으로 소리를 낸다. 화면을 그릴 때 같이 부른다.</summary>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, SkirmishSeat seat, float dt)
        {
            if (st == null || s == null) return;
            Build();
            bool gunner = seat == SkirmishSeat.Gunner;
            bool fighting = st.phase == SkirmishPhase.Fighting;
            if (st.epoch != epoch)
            {
                epoch = st.epoch; lastMech = st.mech; lastBoss = st.gruntPosition; lastStep = st.gruntStep;
                mechWalked = 0f; bossStepIn = 0f;
                if (pilotFeel != null) { pilotSteps = pilotFeel.Steps; pilotStarts = pilotFeel.Starts; }
            }

            CutTails(dt);
            // 계속 나는 소리.
            bool boss = SkirmishSettings.IsBoss(s, Mathf.Max(0, st.gruntIndex));
            Loop(ambienceSource, ambience, true, st.mech, true, ambienceVolume, dt, 0.5f);
            // 음악은 보스가 나온 뒤부터(앞 장면에서는 배경음만).
            bool fightStage = st.stage == SceneStage.None || st.stage == SceneStage.Fight;
            Loop(musicSource, music, playMusic && boss && fighting && fightStage, st.mech, true, musicVolume, dt, 0.5f);
            Loop(rotorSource, heliRotor, !s.singlePlayer, SkirmishSession.GunnerAt(st, s), gunner, gunner ? 0.55f : 1f, dt, 1f);
            Loop(cannonSource, cannonLoop, Time.time < cannonUntil, s.gunnerPost, gunner, gunner ? 0.7f : 1f, dt, 12f);
            Loop(alarmSource, jamAlarm, gunner && st.cannonJam > 0f, s.gunnerPost, true, 1f, dt, 8f);
            // 가장 가까운 드론 하나의 소리만 낸다.
            bool anyDrone = false; var drone = st.mech; float best = float.MaxValue;
            var ear = gunner ? s.gunnerPost : st.mech;
            foreach (var shell in st.shells)
            {
                if (shell.kind != ShellKind.BigShell) continue;
                float d = (shell.position - ear).sqrMagnitude;
                if (d < best) { best = d; drone = shell.position; anyDrone = true; }
            }
            Loop(droneSource, droneLoop, anyDrone, drone, false, 1f, dt, 3f);

            // 걸음: 로봇은 움직인 거리로, 보스는 다가오거나 물러서는 동안 일정한 간격으로.
            if (pilotFeel != null && !gunner)
            {
                // 걷기 시작할 때 관절이 도는 소리, 발을 디딜 때마다 쿵. 세게 디딘 발일수록 크다.
                if (pilotFeel.Starts != pilotStarts) { pilotStarts = pilotFeel.Starts; Play(mechServo, st.mech, true, 0.5f, 0.8f); }
                if (pilotFeel.Steps != pilotSteps) { pilotSteps = pilotFeel.Steps; Play(mechStep, st.mech, true, 0.6f + 0.4f * pilotFeel.LastStepStrength); }
                lastMech = st.mech;
            }
            else
            {
                mechWalked += Vector3.Distance(st.mech, lastMech);
                lastMech = st.mech;
                if (mechWalked >= mechStepEvery) { mechWalked = 0f; Play(mechStep, st.mech, !gunner, 1f); }
            }
            bool bossAlive = st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead;
            bool bossMoving = bossAlive && Vector3.Distance(st.gruntPosition, lastBoss) > 0.5f * dt;
            lastBoss = st.gruntPosition;
            // 보스의 발이 실제로 땅을 바꿔 디디는 순간을 알면 그때 소리를 낸다(걷든, 공격하며 내딛든).
            if (bossMotion == null && (bossLookIn -= dt) <= 0f)
            {
                bossLookIn = 1f;
                bossMotion = FindFirstObjectByType<BossMotion>();
                if (bossMotion != null) bossFootfalls = bossMotion.Footfalls;
            }
            if (bossMotion != null)
            {
                if (bossMotion.Footfalls != bossFootfalls)
                {
                    bossFootfalls = bossMotion.Footfalls;
                    if (bossAlive) Play(bossStep, st.gruntPosition, false);
                }
            }
            else if (bossMoving)
            {
                bossStepIn -= dt;
                if (bossStepIn <= 0f) { bossStepIn = bossStepEvery; Play(bossStep, st.gruntPosition, false); }
            }
            else bossStepIn = 0f;

            // 보스가 칼을 내리는 순간(예고가 끝나고 치기 시작할 때)의 바람 소리.
            if (bossAlive && st.gruntStep == GruntStep.Strike && lastStep != GruntStep.Strike)
            {
                var at = st.gruntPosition + Vector3.up * 30f;
                switch (st.gruntAttack)
                {
                    case GruntAttack.Thrust: Play(bossThrust, at, false); break;
                    case GruntAttack.Slam:
                    case GruntAttack.BigSlam: Play(bossSlamSwing, at, false, st.gruntAttack == GruntAttack.BigSlam ? 1.3f : 1f); break;
                    case GruntAttack.CallSwarm: break;
                    default: Play(bossSwing, at, false); break;
                }
            }
            lastStep = st.gruntStep;

            if (events == null) return;
            bool brokeNow = false;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case SkirmishEventKind.CannonShot: cannonUntil = Time.time + cannonTail; break;
                    case SkirmishEventKind.MechGunShot: Play(missile, e.From, !gunner, 0.5f, 1.4f); break;
                    case SkirmishEventKind.GruntTelegraph:
                        Play(e.Id > (int)GruntAttack.Swing ? telegraphSpecial : telegraph, e.From, true);
                        break;
                    case SkirmishEventKind.GruntBlocked: Clash(block, e.To, !gunner, 0.9f); break;
                    case SkirmishEventKind.GruntPerfectBlock: Clash(block, e.To, !gunner, 1f, 1.2f, 1.25f); break;
                    case SkirmishEventKind.ShellBlocked: Play(block, e.To, !gunner, 0.8f); Play(explodeSmall, e.From, false); break;
                    // 보스의 포: 쏘는 소리는 터지는 소리를 높게, 모아 쏜 것은 낮고 크게.
                    case SkirmishEventKind.BossCannonFired: Play(explodeLarge, e.From, false, e.Id == 1 ? 1.1f : 0.75f, e.Id == 1 ? 0.8f : 1.3f); break;
                    case SkirmishEventKind.ShellReflected: Clash(block, e.From, !gunner, 1f, 1.2f, 1.4f); break;
                    case SkirmishEventKind.ReflectedHit: Play(explodeLarge, e.To, false, 1.1f, 0.9f); break;
                    case SkirmishEventKind.MechHit: Play(mechHit, e.To, !gunner); break;
                    case SkirmishEventKind.PunchHit: Clash(st.swordBroken ? fistHit : swordHit, e.To, false, 0.8f); break;
                    case SkirmishEventKind.PunchBounced: Clash(bounce, e.To, false, 0.5f, 0.7f); break;
                    case SkirmishEventKind.GuardClosed: Clash(bounce, e.To, false, 0.4f, 0.6f, 0.8f); break;
                    case SkirmishEventKind.GuardBroken:
                    case SkirmishEventKind.EnemyStaggered: Play(bossStagger, e.To, false); break;
                    case SkirmishEventKind.GruntDown:
                    case SkirmishEventKind.EnemyDown: Play(bossFall, e.To, false); break;
                    case SkirmishEventKind.ShieldBroken:
                    case SkirmishEventKind.SwordBroken:
                        // 방패와 검이 같이 나가면 한 번만 낸다.
                        if (!brokeNow) Play(gearBreak, e.To, !gunner);
                        brokeNow = true;
                        break;
                    case SkirmishEventKind.ActChanged: Play(actChange, e.From, true); break;
                    case SkirmishEventKind.HeliShot:
                        if (e.Id == 1) Play(heliShot, e.To, gunner);
                        else Play(bossSlamSwing, e.To, false, 0.8f);
                        break;
                    case SkirmishEventKind.SwarmCalled: Play(radio, e.From, true); break;
                    case SkirmishEventKind.ThrustPassed: Play(bossSwing, e.To, false, 1f, 0.8f); break;
                    // 예고가 흔들림: 쇠가 삐걱하는 소리(보스 자리에서)와, 둘 다 알아듣는 신호음.
                    // 대검이 땅을 침.
                    case SkirmishEventKind.GruntWhiffed: Play(mechHit, e.To, false, 0.8f); break;
                    // 확 빠지기: 분사 소리와 관절 소리, 멈춰 설 때 쿵.
                    case SkirmishEventKind.MechDashed: Play(missile, e.From, !gunner, 0.8f, 0.7f); Play(mechServo, e.From, !gunner, 0.7f, 1.2f); break;
                    case SkirmishEventKind.MechLanded: Play(mechStep, e.To, !gunner, 1.2f, 0.9f); Play(clashBody, e.To, !gunner, 0.5f); break;
                    case SkirmishEventKind.GruntEvaded: Play(bossSwing, e.From, false, 0.7f, 1.3f); Play(bossStep, e.From, false); break;
                    case SkirmishEventKind.GruntCovered: Clash(block, e.From, false, 0.3f, 0.8f, 0.9f); break;
                    case SkirmishEventKind.GruntShaken: Clash(bounce, e.To, false, 0.4f, 0.9f, 0.7f); Play(weakShown, e.To, true, 0.8f, 0.8f); break;
                    case SkirmishEventKind.SideStep: Play(mechServo, st.mech, !gunner); break;
                    case SkirmishEventKind.ShellIntercepted: Play(explodeSmall, e.To, false); break;
                    case SkirmishEventKind.ShellMissed: Play(explodeLarge, e.To, false, 0.7f); break;
                    case SkirmishEventKind.FurnaceHit: Play(explodeLarge, e.To, false); break;
                    case SkirmishEventKind.MissileFired: Play(missile, e.From, gunner); break;
                    case SkirmishEventKind.MissileHit: Play(explodeLarge, e.To, false); break;
                    case SkirmishEventKind.WeakPointShown: Play(weakShown, e.To, true); break;
                    case SkirmishEventKind.WreckHit: Play(explodeSmall, e.To, false); break;
                    case SkirmishEventKind.StageChanged:
                        Play(e.Id == (int)SceneStage.Entrance ? actChange : radio, e.From, true, e.Id == (int)SceneStage.Entrance ? 0.8f : 1f);
                        break;
                    case SkirmishEventKind.FinaleStarted: Play(actChange, e.From, true); break;
                    case SkirmishEventKind.FinaleCaught: Clash(block, e.To, !gunner, 1f, 1.3f, 0.8f); break;
                    case SkirmishEventKind.FinaleOpened: Play(explodeLarge, e.From, false, 1.2f); Play(bossStagger, e.From, false); break;
                    case SkirmishEventKind.FinaleBlow:
                        // 주먹과 같이 P2의 미사일이 꽂힌다.
                        Play(missile, s.gunnerPost, gunner);
                        Play(fistHit, e.From, false, 1.3f);
                        Play(explodeLarge, e.From, false, 1.3f, 0.8f);
                        Play(actChange, e.From, true, 0.8f);
                        break;
                    case SkirmishEventKind.Rebooting:
                    case SkirmishEventKind.Failed: Play(reboot, st.mech, true); break;
                }
            }
        }
    }
}
