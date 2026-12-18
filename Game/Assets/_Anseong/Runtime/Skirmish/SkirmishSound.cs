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
            [Tooltip("파일마다 크기를 맞추는 배수(파일과 같은 순서). 장면을 만들 때 파일의 가장 큰 0.4초를 재서 넣는다. 비어 있으면 1.")]
            public float[] gains = new float[0];
            [Range(0f, 2f)] public float volume = 1f;
            [Range(0.3f, 2f)] public float pitch = 1f;
            public AudioClip Pick(int n) => clips == null || clips.Length == 0 ? null : clips[Mathf.Abs(n) % clips.Length];
            public float Gain(int n) => clips == null || clips.Length == 0 || gains == null || gains.Length != clips.Length ? 1f : gains[Mathf.Abs(n) % clips.Length];
        }

        /// <summary>
        /// 파일의 크기를 잰다: 가장 큰 0.4초의 평균 세기를 기준 세기(0.25)에 맞추는 배수. 잴 수 없는 파일(흘려 트는 것)은 1.
        /// 파일마다 녹음된 크기가 20배까지 달라서(2026-12-05에 잼), 이것 없이는 Cue의 volume이 뜻하는 크기가 파일마다 다르다.
        /// </summary>
        public static float Level(AudioClip clip)
        {
            if (clip == null || clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.samples <= 0) return 1f;
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return 1f;
            int window = Mathf.Max(1, Mathf.Min(clip.samples, Mathf.RoundToInt(0.4f * clip.frequency))) * clip.channels;
            int hop = Mathf.Max(clip.channels, window / 8);
            double best = 0;
            for (int start = 0; start + window <= data.Length; start += hop)
            {
                double sum = 0;
                for (int i = start; i < start + window; i++) sum += data[i] * data[i];
                if (sum > best) best = sum;
            }
            float rms = Mathf.Sqrt((float)(best / window));
            return rms < 1e-4f ? 1f : Mathf.Clamp(0.25f / rms, 0.25f, 6f);
        }

        [Header("전체")]
        [SerializeField, Range(0f, 1f)] float master = 0.7f;
        [SerializeField, Range(0f, 1f), Tooltip("음악 크기. 0 = 끔.")] float musicVolume = 0.3f;
        [SerializeField, Range(0f, 1f), Tooltip("큰 충격이 나는 순간 음악이 이만큼 줄었다가 돌아온다(충격이 묻히지 않게). 0 = 줄이지 않음.")] float musicDuck = 0.5f;
        [SerializeField, Range(0f, 2f), Tooltip("조종석의 떨림·내려앉음·진동의 세기. 0 = 끔.")] float joltScale = 1f;
        [SerializeField, Range(0f, 2f), Tooltip("타격 멈춤의 길이 배수(막았을 때 0.05초, 맞았을 때 0.09초에 곱한다). 0 = 끔.")] float hitStopScale = 1f;
        [SerializeField, Min(0f), Tooltip("먼 곳의 포 소리가 늦게 닿는다: 소리의 빠르기(m/s). 0 = 바로 들림.")] float soundSpeed = 340f;
        [SerializeField, Range(0f, 1f), Tooltip("공장 배경음 크기.")] float ambienceVolume = 0.3f;
        [SerializeField, Min(1f), Tooltip("자리에서 나는 소리가 이 거리(m)까지는 줄지 않는다. 로봇이 35m라 크게 잡는다.")] float nearDistance = 30f;
        [SerializeField, Tooltip("보스전에서만 음악을 튼다.")] bool playMusic = true;

        [Header("계속 나는 소리")]
        public Cue music = new Cue();
        [Tooltip("음악 위에 얹는 겹. 첫째는 2막부터, 둘째는 3막부터 들린다. 음악과 빠르기가 같아야 한다(같은 순간에 시작해 계속 같이 돈다).")]
        public Cue[] musicLayers = new Cue[0];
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
        [Tooltip("맞았을 때 얹는 쇠 찌그러지는 소리.")] public Cue metalCrash = new Cue();
        [Tooltip("낮고 짧은 쿵(주먹, 착지, 큰 일격을 막았을 때).")] public Cue thud = new Cue();
        [Tooltip("딱 맞춰 막았을 때 얹는 맑은 쇳소리.")] public Cue parry = new Cue();
        [Tooltip("확 빠질 때의 분사.")] public Cue thruster = new Cue();
        public Cue reboot = new Cue();

        [Header("보스")]
        public Cue bossStep = new Cue();
        public Cue bossSwing = new Cue();
        public Cue bossSlamSwing = new Cue();
        public Cue bossThrust = new Cue();
        public Cue bossStagger = new Cue();
        public Cue bossFall = new Cue();
        [Tooltip("포 한 발: 날카로운 첫머리.")] public Cue cannonFire = new Cue();
        [Tooltip("모아 쏜 포.")] public Cue cannonFireBig = new Cue();
        [Tooltip("포 소리 밑에 까는 낮은 울림.")] public Cue cannonBoom = new Cue();
        [Tooltip("날아오는 포탄.")] public Cue shellIncoming = new Cue();
        [Tooltip("대검이나 포탄이 땅을 쳤을 때.")] public Cue groundSmash = new Cue();
        [Tooltip("부서진 조각이 떨어지는 소리.")] public Cue debris = new Cue();
        [Tooltip("증기가 빠지는 소리(막이 바뀔 때 보스에서).")] public Cue steam = new Cue();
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

        const int Voices = 20;
        readonly List<AudioSource> voices = new List<AudioSource>();
        readonly float[] voiceUntil = new float[Voices];
        readonly int[] voiceRank = new int[Voices];
        AudioSource musicSource, ambienceSource, rotorSource, cannonSource, droneSource, alarmSource;
        AudioSource[] layerSources = new AudioSource[0];
        bool musicOn;
        float duck;
        int count, epoch = -1;
        /// <summary>소리의 순위. 음원이 모자라면 낮은 것부터 끊긴다. Low = 걸음·관절·신호음, Key = 맞음·막음·포 같은 싸움의 중심.</summary>
        const int Low = 0, Mid = 1, Key = 2;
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

        Cue counterImpact, thirdPunch, bladeCut, finalBlow;
        float compression;
        internal void FoundryBoost(Vector3 nozzle) => Play(thruster,nozzle,false,1f,.87f);
        float resonance;
        void Build()
        {
            if (started) return;
            started = true;
            var cut=Resources.Load<AudioClip>("FoundryBladeCut");
            bladeCut=cut ? new Cue { clips=new[]{cut}, volume=.94f } : swordHit;
            var bass=Resources.Load<AudioClip>("FoundryThirdPunch");
            thirdPunch=bass ? new Cue { clips=new[]{bass}, volume=.8f } : null;
            var final=Resources.Load<AudioClip>("FoundryFinalBlow");
            finalBlow=final ? new Cue { clips=new[]{final}, volume=.94f } : null;
            var impact=Resources.Load<AudioClip>("AnseongCounterImpact");
            counterImpact=impact ? new Cue { clips=new[]{impact}, volume=.95f } : thud;
            for (int i = 0; i < Voices; i++) voices.Add(Source("Voice " + i, false));
            musicSource = Source("Music", true);
            layerSources = new AudioSource[musicLayers != null ? musicLayers.Length : 0];
            for (int i = 0; i < layerSources.Length; i++) layerSources[i] = Source("Music layer " + i, true);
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

        /// <summary>
        /// 쓸 음원을 고른다: 쉬는 것이 있으면 그것, 없으면 순위가 가장 낮고 가장 먼저 끝나는 것. 그것마저 지금 소리보다 순위가 높으면 -1(내지 않는다).
        /// </summary>
        int Voice(int rank)
        {
            int best = -1;
            for (int i = 0; i < voices.Count; i++)
            {
                if (!voices[i].isPlaying && Time.time >= voiceUntil[i]) return i;
                if (best < 0 || voiceRank[i] < voiceRank[best] || voiceRank[i] == voiceRank[best] && voiceUntil[i] < voiceUntil[best]) best = i;
            }
            return best >= 0 && voiceRank[best] <= rank ? best : -1;
        }

        /// <summary>한 번 나는 소리. inHead면 자리 없이 머리 안에서 난다. delay(초)만큼 늦게 낼 수 있다. 쓴 음원의 번호를 돌려준다(못 냈으면 -1).</summary>
        int Play(Cue cue, Vector3 at, bool inHead, float gain = 1f, float pitch = 1f, int rank = Mid, float delay = 0f)
        {
            int n = count++;
            var clip = cue?.Pick(n);
            if (clip == null) return -1;
            int voice = Voice(rank);
            if (voice < 0) return -1;
            var a = voices[voice];
            cutAt[voice] = 0f;
            a.Stop();
            a.transform.position = at;
            a.spatialBlend = inHead ? 0f : 1f;
            a.clip = clip;
            a.volume = Mathf.Clamp01(cue.volume * cue.Gain(n) * gain * master);
            a.pitch = cue.pitch * pitch * UnityEngine.Random.Range(0.96f, 1.04f);
            if (delay > 0.01f) a.PlayDelayed(delay); else a.Play();
            voiceRank[voice] = rank;
            voiceUntil[voice] = Time.time + delay + clip.length / Mathf.Max(0.1f, a.pitch);
            return voice;
        }

        /// <summary>
        /// 35m짜리 쇳덩이끼리 부딪히는 소리: 쇳소리(cue)에 낮은 울림(clashBody)을 겹친다. body는 울림의 크기(0 = 없음).
        /// </summary>
        void Clash(Cue cue, Vector3 at, bool inHead, float body, float gain = 1f, float pitch = 1f)
        {
            Play(cue, at, inHead, gain, pitch, Key);
            if (body <= 0f) return;
            // 울림은 짧게 끊는다: 쿵 하는 첫머리만 쓰고 꼬리는 빨리 줄인다(길게 울리면 지저분하다, 선우 2026-12-01).
            int voice = Play(clashBody, at, inHead, body, 1f, Key);
            if (voice >= 0) cutAt[voice] = Time.time + clashBodySeconds;
            // 큰 충격이 나는 순간에는 음악이 물러난다.
            duck = Mathf.Max(duck, Mathf.Clamp01(body));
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

        /// <summary>
        /// 음악과 그 위의 겹. 전부 같은 순간에 시작해서 계속 같이 돌고(겹은 소리 없이 돌다가 제 막에서 커진다), 박자가 어긋나지 않는다.
        /// 큰 충격이 나면 잠깐 물러났다가 돌아온다.
        /// </summary>
        void Music(bool on, int act, bool finale, float dt)
        {
            duck = Mathf.MoveTowards(duck, 0f, dt / 0.9f);
            float level = musicVolume * master * (1f - musicDuck * duck);
            if(compression>0)level*=.15f;
            var clip = music?.Pick(0);
            if (clip == null) on = false;
            if (on && !musicOn)
            {
                // 0.1초 뒤의 같은 순간에 전부 시작한다.
                double at = AudioSettings.dspTime + 0.1;
                musicSource.clip = clip; musicSource.volume = 0f; musicSource.pitch = 1f; musicSource.spatialBlend = 0f;
                musicSource.PlayScheduled(at);
                for (int i = 0; i < layerSources.Length; i++)
                {
                    var layer = musicLayers[i]?.Pick(0);
                    if (layer == null) continue;
                    var a = layerSources[i];
                    a.clip = layer; a.volume = 0f; a.pitch = 1f; a.spatialBlend = 0f;
                    a.PlayScheduled(at);
                }
            }
            musicOn = on;
            musicSource.volume = Mathf.MoveTowards(musicSource.volume, on ? Mathf.Clamp01(music.volume * music.Gain(0) * level) : 0f, 0.5f * dt);
            if (!on && musicSource.isPlaying && musicSource.volume <= 0.001f) musicSource.Stop();
            for (int i = 0; i < layerSources.Length; i++)
            {
                var a = layerSources[i];
                var cue = musicLayers[i];
                if (cue == null || a.clip == null) continue;
                // 첫째 겹은 2막부터, 둘째 겹은 3막부터. 마무리에서는 전부.
                bool heard = on && (act > i || finale);
                a.volume = Mathf.MoveTowards(a.volume, heard ? Mathf.Clamp01(cue.volume * cue.Gain(0) * level) : 0f, 0.35f * dt);
                if (!on && a.isPlaying && musicSource.volume <= 0.001f) a.Stop();
            }
        }

        SkirmishLimiter limiter;
        float limiterLookIn;
        /// <summary>귀(AudioListener)에 넘침 막이를 단다. 여러 소리가 겹쳐 한계를 넘으면 찌그러지는 대신 잠깐 전체가 줄어든다.</summary>
        void Limit(float dt)
        {
            if (limiter != null || !Application.isPlaying || (limiterLookIn -= dt) > 0f) return;
            limiterLookIn = 1f;
            var ear = FindFirstObjectByType<AudioListener>();
            if (ear == null) return;
            limiter = ear.GetComponent<SkirmishLimiter>();
            if (limiter == null) limiter = ear.gameObject.AddComponent<SkirmishLimiter>();
        }

        bool swingHeard, contactHeard;
        internal void Practice(PilotTraining lesson)
        {
            bool swing=lesson!=null && !lesson.Done && lesson.Swinging;
            bool contact=lesson!=null && !lesson.Done && lesson.Success;
            if(swing && !swingHeard) Play(bossSwing,Vector3.zero,true,.45f,1.18f);
            if(contact && !contactHeard)
            {
                Cue cue=lesson.Step==PilotTraining.Lesson.Guard ? block :
                    lesson.Step==PilotTraining.Lesson.Slash ? bladeCut : fistHit;
                Play(cue,Vector3.zero,true,.88f,1,Key);
            }
            swingHeard=swing;
            contactHeard=contact;
        }

        internal void StopCombat()
        {
            if (!started) return;
            foreach (var a in voices) a.Stop();
            Array.Clear(voiceUntil, 0, Voices);
            Array.Clear(cutAt, 0, Voices);
            void StopLoop(AudioSource a) { a.Stop(); a.volume = 0f; }
            StopLoop(musicSource);
            foreach (var a in layerSources) StopLoop(a);
            StopLoop(rotorSource);
            StopLoop(ambienceSource);
            ambienceSource.ignoreListenerVolume = false;
            compression = resonance = 0f;
            StopLoop(cannonSource);
            StopLoop(droneSource);
            StopLoop(alarmSource);
            musicOn = false;
            duck = cannonUntil = 0f;
        }

        /// <summary>이번 프레임의 상태와 그 틱의 사건으로 소리를 낸다. 화면을 그릴 때 같이 부른다.</summary>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, SkirmishSeat seat, float dt, bool foundry = false)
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
            Limit(dt);
            // 계속 나는 소리.
            bool boss = SkirmishSettings.IsBoss(s, Mathf.Max(0, st.gruntIndex));
            bool charge = s.Exhibition && fighting && st.finale == FinaleStep.Charge;
            bool hush = s.Exhibition && fighting && st.finale == FinaleStep.Armed;
            if (charge || hush) duck = Mathf.Max(duck, hush ? 1f : .62f);
            bool title = s.Exhibition && st.phase == SkirmishPhase.Waiting;
            // 대사·영상이 입력을 기다려도 관제실 환풍기는 같은 루프로 계속 돈다.
            // 영상이 다른 게임 소리를 줄이는 구간에서만 이 소스의 음량을 따로 조절한다.
            float seconds = st.stageTimer - SkirmishSettings.IntroLead;
            float edge = Mathf.Min(seconds - DispatchSequence.Start, DispatchSequence.End - seconds);
            bool dispatch = CinemaStage.Live && s.Exhibition && fighting && st.stage == SceneStage.Entrance && edge > -.8f;
            if (dispatch && !ambienceSource.ignoreListenerVolume) ambienceSource.volume = 0f;
            ambienceSource.ignoreListenerVolume = dispatch;
            float room = dispatch ? Mathf.SmoothStep(0, 1, 1 + edge / .8f) : hush ? .12f : foundry ? .4f : 1f;
            compression=foundry?Mathf.Max(0,compression-dt):0;
            if(compression>0)room*=.18f;
            Loop(ambienceSource, ambience, !title, st.mech, true, ambienceVolume * room, dt, compression>0?2f:.5f);
            resonance = Mathf.Max(0, resonance - dt);
            if (resonance > 0) duck = Mathf.Max(duck, .82f);
            // 음악은 보스가 나온 뒤부터(앞 장면에서는 배경음만).
            bool fightStage = st.stage == SceneStage.None || st.stage == SceneStage.Fight;
            // 새 2막 전투는 첫 막부터 드럼 A를, 두 번째 막에서는 B까지 쓴다.
            Music(playMusic && boss && fighting && fightStage, st.act + (foundry ? 1 : 0), st.finale != FinaleStep.None, dt);
            // 전시판에는 헬기가 없어서 그 지속음 채널로 양팔의 모터음을 낸다.
            if (s.Exhibition)
            {
                Loop(rotorSource, mechServo, charge && st.finaleProgress > 0f, st.mech, true, .4f + st.finaleProgress, dt, 6f);
                rotorSource.pitch = Mathf.Lerp(.65f, 1.65f, st.finaleProgress);
            }
            else Loop(rotorSource, heliRotor, !s.singlePlayer, SkirmishSession.GunnerAt(st, s), gunner, gunner ? 0.55f : 1f, dt, 1f);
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
                if (pilotFeel.Starts != pilotStarts) { pilotStarts = pilotFeel.Starts; Play(mechServo, st.mech, true, 0.5f, 0.8f, Low); }
                if (pilotFeel.Steps != pilotSteps) { pilotSteps = pilotFeel.Steps; Play(mechStep, st.mech, true, 0.6f + 0.4f * pilotFeel.LastStepStrength, 1f, Low); }
                lastMech = st.mech;
            }
            else
            {
                mechWalked += Vector3.Distance(st.mech, lastMech);
                lastMech = st.mech;
                if (mechWalked >= mechStepEvery) { mechWalked = 0f; Play(mechStep, st.mech, !gunner, 1f, 1f, Low); }
            }
            bool bossAlive = st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead;
            bool bossStepped = false;
            bool bossMoving = bossAlive && Vector3.Distance(st.gruntPosition, lastBoss) > 0.5f * dt;
            lastBoss = st.gruntPosition;
            // 보스의 발이 실제로 땅을 바꿔 디디는 순간을 알면 그때 소리를 낸다(걷든, 공격하며 내딛든).
            if (bossMotion == null && (bossLookIn -= dt) <= 0f)
            {
                bossLookIn = 1f;
                bossMotion = FindFirstObjectByType<BossMotion>();
                if (bossMotion != null) bossFootfalls = bossMotion.Footfalls;
            }
            if (!foundry && bossMotion != null)
            {
                if (bossMotion.Footfalls != bossFootfalls)
                {
                    bossFootfalls = bossMotion.Footfalls;
                    if (bossAlive) { Play(bossStep, st.gruntPosition, false); bossStepped = true; }
                }
            }
            else if (bossMoving && (!foundry || st.gruntStep == GruntStep.Approach))
            {
                bossStepIn -= dt;
                if (bossStepIn <= 0f) { bossStepIn = bossStepEvery; Play(bossStep, st.gruntPosition, false); bossStepped = true; }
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
                    case GruntAttack.JumpSlam:
                    case GruntAttack.BigSlam: Play(bossSlamSwing, at, false, st.gruntAttack == GruntAttack.BigSlam ? 1.3f : 1f); break;
                    case GruntAttack.CallSwarm: break;
                    default: Play(bossSwing, at, false); break;
                }
            }
            lastStep = st.gruntStep;

            // 조종석의 충격(떨림, 내려앉음, 손의 진동, 타격 멈춤): 소리와 같은 사건에서 같은 순간에 낸다. P1 화면에서만.
            if (!foundry && pilotFeel != null && !gunner && joltScale > 0f)
            {
                var jolt = SkirmishImpactFeel.Sum(events, st, bossStepped);
                SkirmishImpactFeel.Apply(jolt, pilotFeel, joltScale);
                if (jolt.stop > 0f && hitStopScale > 0f && s.singlePlayer) SkirmishHitStop.Hold(jolt.stop * hitStopScale);
            }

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
                        Play(e.Id > (int)GruntAttack.Swing ? telegraphSpecial : telegraph, e.From, true, 1f, 1f, Low);
                        break;
                    // 대검이 방패에 걸렸다: 쇳소리 + 낮은 울림. 큰 일격은 쿵 하는 무게를 더 얹는다.
                    case SkirmishEventKind.GruntBlocked:
                    {
                        bool big = e.Id == (int)GruntAttack.BigSlam || e.Id == (int)GruntAttack.JumpSlam;
                        Clash(block, e.To, !gunner, big ? 1f : 0.9f, big ? 1.15f : 1f, big ? 0.9f : 1f);
                        if (big) Play(thud, e.To, !gunner, 0.9f, 0.9f, Key);
                        break;
                    }
                    // 딱 맞춰 막았다: 같은 쇳소리 위에 맑게 울리는 쇳소리가 얹혀, 귀로도 "제때였다"를 안다.
                    case SkirmishEventKind.GruntPerfectBlock:
                        Clash(block, e.To, !gunner, 1f, 1.1f, 1.1f);
                        Play(parry, e.To, !gunner, 1f, 0.6f, Key);
                        break;
                    case SkirmishEventKind.ShellBlocked:
                        Clash(block, e.To, !gunner, 0.7f, 0.8f);
                        Play(explodeSmall, e.From, false, 1f, 1f, Key);
                        break;
                    // 보스의 포: 날카로운 첫머리 + 낮은 울림. 멀리서 쏘면 소리가 섬광보다 늦게 닿는다. 그 뒤로 포탄이 날아오는 소리.
                    case SkirmishEventKind.BossCannonFired:
                    {
                        bool big = e.Id == 1;
                        float far = Vector3.Distance(e.From, st.mech);
                        float late = soundSpeed > 0f ? Mathf.Min(far / soundSpeed, 0.5f) : 0f;
                        Play(big ? cannonFireBig : cannonFire, e.From, false, 1f, 1f, Key, late);
                        Play(cannonBoom, e.From, false, big ? 1f : 0.7f, big ? 0.85f : 1f, Key, late);
                        // 날아오는 소리는 가장 커지는 때(파일의 0.55초쯤)가 닿는 순간에 오도록 맞춘다.
                        float travel = foundry ? FoundryDuel.ShotEnd - FoundryDuel.ShotStart :
                            Vector3.Distance(e.From, e.To) / Mathf.Max(1f, big ? s.bossChargedSpeed : s.bossShellSpeed);
                        const float peak = 0.55f;
                        float pitch = travel < peak ? Mathf.Min(peak / Mathf.Max(0.1f, travel), 1.6f) : 1f;
                        Play(shellIncoming, st.mech, !gunner, big ? 1f : 0.7f, pitch * (big ? 0.85f : 1f), Mid, Mathf.Max(0f, travel - peak / pitch));
                        if (big) duck = Mathf.Max(duck, 0.6f);
                        break;
                    }
                    // 되받아쳤다: 딱 맞춰 막은 소리(같이 나오는 GruntPerfectBlock)에 더 낮은 쇳소리 하나.
                    case SkirmishEventKind.ShellReflected: Play(parry, e.From, !gunner, 1f, 0.45f, Key); Play(thud, e.From, !gunner, 0.8f, 1f, Key); break;
                    case SkirmishEventKind.BossCannonBurst:
                        Play(explodeLarge, e.From, false, 1.1f, 0.85f, Key);
                        Play(metalCrash, e.From, false, 1f, 0.75f, Key);
                        duck = Mathf.Max(duck, 0.8f);
                        break;
                    case SkirmishEventKind.ReflectedHit:
                        Play(explodeLarge, e.To, false, 1.1f, 0.9f, Key);
                        Play(metalCrash, e.To, false, 0.9f, 0.8f, Key);
                        duck = Mathf.Max(duck, 0.8f);
                        break;
                    // 맞았다: 쇠가 찌그러지는 소리 + 낮은 쿵 + 땅까지 울리는 소리. 음악이 물러난다.
                    case SkirmishEventKind.MechHit:
                        Play(metalCrash, e.To, !gunner, 1f, 0.85f, Key);
                        Play(thud, e.To, !gunner, 1f, 0.9f, Key);
                        Play(mechHit, e.To, !gunner, 0.7f, 1f, Key);
                        duck = 1f;
                        break;
                    // 내 검이 들어갔다. 검이 부러진 뒤(주먹)에는 쇳소리 대신 둔하고 무거운 소리.
                    case SkirmishEventKind.PunchHit:
                        if (st.swordBroken)
                        {
                            if(foundry && st.heavyHit && thirdPunch != null)
                            {
                                Play(thirdPunch,e.To,true,1f,1f,Key);
                                Play(thud,e.To,false,.54f,.68f,Key,.21f);
                                resonance=1.88f;
                            }
                            float weight = st.heavyHit ? 1f : Mathf.Clamp01((st.fistChain - 1) * 0.22f);
                            Play(fistHit, e.To, false, 1f, 1f - weight * 0.15f, Key);
                            Play(thud, e.To, false, 0.8f + weight * 0.4f, 1f - weight * 0.18f, Key);
                            duck = Mathf.Max(duck, 0.7f + weight * 0.2f);
                        }
                        else if(foundry)
                        {
                            Play(bladeCut,e.To,true,1f,1f,Key);
                            Play(counterImpact,e.To,true,.46f,1.13f,Key);
                            Play(swordHit,e.To,false,.36f,.79f,Mid,.105f);
                            duck=1f;
                        }
                        else Clash(swordHit, e.To, false, 0.8f);
                        break;
                    case SkirmishEventKind.PunchBounced:
                        if(foundry && !st.swordBroken)
                        {
                            int ring=Play(swordHit,e.To,false,.45f,1.1f);
                            if(ring>=0)cutAt[ring]=Time.time+.14f;
                        }
                        else Clash(bounce, e.To, false, 0.5f, 0.7f);
                        break;
                    case SkirmishEventKind.GuardClosed: Clash(bounce, e.To, false, 0.4f, 0.6f, 0.8f); break;
                    case SkirmishEventKind.GuardBroken:
                    case SkirmishEventKind.EnemyStaggered: Play(bossStagger, e.To, false, 1f, 1f, Key); Play(metalCrash, e.To, false, 0.6f, 0.7f); break;
                    case SkirmishEventKind.DualChargeReady:
                        Play(parry, st.mech, true, .75f, 1.25f, Key); break;
                    case SkirmishEventKind.BossLanded:
                        Play(groundSmash, e.To, false, 1f, .85f, Key); break;
                    case SkirmishEventKind.BossCrashed:
                        Play(metalCrash, e.To, false, 1.2f, .76f, Key);
                        Play(debris, e.To, false, 1f, .85f, Mid, .15f); break;
                    case SkirmishEventKind.GruntDown:
                    case SkirmishEventKind.EnemyDown:
                        if (s.Exhibition && st.finale == FinaleStep.Blow) Play(explodeLarge, e.To, false, 1.25f, .8f, Key);
                        Play(bossFall, e.To, false, 1f, 1f, Key);
                        Play(groundSmash, e.To, false, 1f, 0.8f, Key, 0.25f);
                        Play(debris, e.To, false, 1f, 0.8f, Mid, 0.5f);
                        duck = 1f;
                        break;
                    case SkirmishEventKind.ShieldBroken:
                    case SkirmishEventKind.SwordBroken:
                        // 방패와 검이 같이 나가면 한 번만 낸다.
                        if (!brokeNow) { Play(gearBreak, e.To, !gunner, 1f, 1f, Key); Play(metalCrash, e.To, !gunner, 1f, 1f, Key); duck = 1f; }
                        brokeNow = true;
                        break;
                    // 막이 바뀐다: 크게 한 번 울리고, 보스의 몸에서 증기가 빠진다.
                    case SkirmishEventKind.ActChanged: Play(actChange, e.From, true, 1f, 1f, Key); Play(steam, e.From, false, 1f, 0.7f, Mid, 0.2f); duck = 1f; break;
                    case SkirmishEventKind.HeliShot:
                        if (e.Id == 1) Play(heliShot, e.To, gunner);
                        else Play(bossSlamSwing, e.To, false, 0.8f);
                        break;
                    case SkirmishEventKind.SwarmCalled: Play(radio, e.From, true, 1f, 1f, Low); break;
                    case SkirmishEventKind.ThrustPassed: Play(bossSwing, e.To, false, 1f, 0.8f); Play(thud, e.To, false, 0.7f, 0.8f); break;
                    // 대검이 땅을 침: 콘크리트가 깨지는 소리와 낮은 쿵, 조금 뒤에 조각이 떨어지는 소리.
                    case SkirmishEventKind.GruntWhiffed:
                        Play(groundSmash, e.To, false, 1f, 1f, Key);
                        Play(thud, e.To, false, 0.8f, 0.8f, Key);
                        Play(debris, e.To, false, 1f, 1f, Low, 0.3f);
                        duck = Mathf.Max(duck, 0.7f);
                        break;
                    // 확 빠지기: 분사 소리와 관절 소리, 멈춰 설 때 쿵.
                    case SkirmishEventKind.MechDashed: Play(thruster, e.From, !gunner, 1f, 1.1f); Play(mechServo, e.From, !gunner, 0.7f, 1.2f, Low); break;
                    case SkirmishEventKind.MechSliding:
                        Play(mechServo, e.From, !gunner, 0.9f, 0.7f, Mid);
                        Play(debris, e.From, false, 0.6f, 0.75f, Low);
                        break;
                    case SkirmishEventKind.BossBraced:
                        if (e.Id == 1) Play(metalCrash, e.To, false, 1f, 0.8f, Key);
                        Play(thud, e.To, false, 1f, 0.8f, Key);
                        break;
                    case SkirmishEventKind.MechBraced:
                        Play(mechStep, e.To, !gunner, 1.1f, 0.8f, Key);
                        Play(thud, e.To, !gunner, 0.85f, 0.8f, Mid, 0.05f);
                        break;
                    case SkirmishEventKind.MechLanded: Play(mechStep, e.To, !gunner, 1.2f, 0.9f); Play(thud, e.To, !gunner, 0.8f); break;
                    case SkirmishEventKind.GruntEvaded: Play(bossSwing, e.From, false, 0.7f, 1.3f); Play(bossStep, e.From, false); break;
                    case SkirmishEventKind.GruntCovered: Clash(block, e.From, false, 0.3f, 0.8f, 0.9f); break;
                    case SkirmishEventKind.GruntShaken: Clash(bounce, e.To, false, 0.4f, 0.9f, 0.7f); Play(weakShown, e.To, true, 0.8f, 0.8f, Low); break;
                    case SkirmishEventKind.SideStep: Play(mechServo, st.mech, !gunner, 1f, 1f, Low); break;
                    case SkirmishEventKind.ShellIntercepted: Play(explodeSmall, e.To, false); break;
                    // 포탄이 빗나가 땅에 꽂혔다.
                    case SkirmishEventKind.ShellMissed: Play(explodeLarge, e.To, false, 0.8f); Play(groundSmash, e.To, false, 0.8f, 1.1f); Play(debris, e.To, false, 0.8f, 1f, Low, 0.25f); break;
                    case SkirmishEventKind.FurnaceHit: Play(explodeLarge, e.To, false); break;
                    case SkirmishEventKind.MissileFired: Play(missile, e.From, gunner); break;
                    case SkirmishEventKind.MissileHit: Play(explodeLarge, e.To, false); break;
                    case SkirmishEventKind.WeakPointShown: Play(weakShown, e.To, true, 1f, 1f, Low); break;
                    case SkirmishEventKind.WreckHit: Play(explodeSmall, e.To, false); break;
                    case SkirmishEventKind.StageChanged:
                        Play(e.Id == (int)SceneStage.Entrance ? actChange : radio, e.From, true, e.Id == (int)SceneStage.Entrance ? 0.8f : 1f);
                        break;
                    case SkirmishEventKind.FinaleStarted: Play(actChange, e.From, true, 1f, 1f, Key); break;
                    case SkirmishEventKind.FinaleCaught: Clash(block, e.To, !gunner, 1f, 1.3f, 0.8f); Play(thud, e.To, !gunner, 1f, 0.8f, Key); break;
                    case SkirmishEventKind.FinaleOpened: Play(explodeLarge, e.From, false, 1.2f, 1f, Key); Play(bossStagger, e.From, false, 1f, 1f, Key); break;
                    case SkirmishEventKind.FinaleBlow:
                        if(foundry && finalBlow!=null)
                        {
                            // 원음의 압축과 파열 간격은 보스의 정지 시간과 같다.
                            int voice=Play(finalBlow,e.From,true,1f,1f,Key);
                            if(voice>=0)voices[voice].pitch=1f;
                            compression=FoundryDuel.FinishStop;
                            Play(explodeLarge,e.From,false,.79f,.76f,Key,compression);
                            Play(metalCrash,e.From,false,.95f,.67f,Key,compression+.24f);
                            resonance=2.22f;
                            duck=1f;
                            break;
                        }
                        if (!s.singlePlayer) Play(missile, s.gunnerPost, gunner);
                        Play(fistHit, e.From, false, 1.3f, 1f, Key);
                        Play(metalCrash, e.From, false, 1f, 0.7f, Key);
                        Play(explodeLarge, e.From, false, 1.3f, 0.8f, Key);
                        Play(actChange, e.From, true, 0.8f, 1f, Key);
                        duck = 1f;
                        break;
                    case SkirmishEventKind.Rebooting:
                    case SkirmishEventKind.Failed: Play(reboot, st.mech, true, 1f, 1f, Key); break;
                }
            }
        }
    }
}
