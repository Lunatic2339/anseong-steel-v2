using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 보스전의 눈에 보이는 효과: 쇠가 부딪힐 때의 불꽃, 터질 때의 불과 연기, 발과 대검이 땅을 칠 때의 먼지와 파편.
    /// 소리(SkirmishSound)와 같은 사건을 받아 같은 순간에 낸다. 규칙에는 아무 영향이 없다.
    /// 모양은 밖에서 가져온 그림(Art/Effects, 출처.md)을 쓴다. 재질은 장면을 만들 때 넣어 준다(SkirmishSandboxMenu.Effects).
    /// 재질이 비어 있으면 그 겹은 내지 않는다. 크기는 35m 로봇 기준이다.
    /// </summary>
    public class SkirmishEffects : MonoBehaviour
    {
        [Range(0f, 2f), Tooltip("효과의 양. 0이면 끈다. 헤드셋에서 그리는 시간이 모자라면 줄인다.")] public float amount = 1f;
        [Range(0.5f, 4f), Tooltip("효과의 크기. 35m 로봇 둘이 싸우는 화면에서 멀리서도 보이는 크기로 맞춘다.")] public float scale = 1.8f;
        [SerializeField, Min(1f), Tooltip("로봇이 이만큼(m) 움직일 때마다 발밑에 먼지(조종석 걸음과 같은 거리).")] float mechStepEvery = 9f;

        [Header("재질 (밝게 더해지는 것)")]
        [Tooltip("불꽃 줄기. 날아가는 방향으로 길게 늘어난다.")] public Material spark;
        [Tooltip("부딪힌 순간의 섬광.")] public Material[] flash = new Material[0];
        [Tooltip("불.")] public Material[] fire = new Material[0];
        [Tooltip("땅에 퍼지는 충격 고리.")] public Material ring;
        [Tooltip("둥글고 부드러운 빛: 달아오른 쇠, 포탄의 꼬리, 포구에 맺히는 빛.")] public Material glow;
        [Tooltip("포구의 화염. 쏘는 방향으로 길게 늘어난다.")] public Material muzzle;
        [Header("재질 (가리는 것)")]
        [Tooltip("연기와 먼지.")] public Material[] smoke = new Material[0];
        [Tooltip("튀는 흙과 파편.")] public Material[] debris = new Material[0];

        [Header("P1의 눈앞")]
        [SerializeField, Min(0f), Tooltip("눈에서 이 거리(m) 안에서 생기는 연기와 먼지는 작고 옅게 낸다. 막을 때마다 화면이 연기로 덮이지 않게, 그리고 눈앞의 큰 반투명 그림이 그리는 시간을 잡아먹지 않게.")]
        float clearNear = 12f;
        [SerializeField, Min(1f), Tooltip("이 거리(m)부터는 연기와 먼지를 제 크기로 낸다.")] float clearFar = 34f;
        /// <summary>P1의 눈 자리. 비워 두면 화면을 그리는 카메라를 쓴다. 사진을 찍는 쪽에서 직접 넣을 수 있다.</summary>
        public Vector3? Eye;
        Camera eyeCamera;

        ParticleSystem sparkSystem, ringSystem, glowSystem, muzzleSystem, emberSystem;
        ParticleSystem[] flashSystems, fireSystems, smokeSystems, debrisSystems;
        bool built;
        BossMotion bossMotion;
        int bossFootfalls, epoch = -1;
        bool shedHit;
        Vector3 lastScrape;
        float bossLookIn, mechWalked, chargeIn, damageIn;
        Vector3 lastMech;
        readonly List<ParticleSystem> all = new List<ParticleSystem>();

        static readonly Color SparkColor = new Color(1f, 0.72f, 0.35f, 1f);
        static readonly Color HotColor = new Color(1f, 0.8f, 0.5f, 1f);
        static readonly Color FireColor = new Color(1f, 0.5f, 0.14f, 1f);
        static readonly Color SmokeColor = new Color(0.12f, 0.11f, 0.1f, 0.85f);
        static readonly Color DustColor = new Color(0.78f, 0.73f, 0.64f, 0.8f);
        static readonly Color DebrisColor = new Color(0.22f, 0.2f, 0.18f, 1f);
        static readonly Color SteelColor = new Color(0.62f, 0.64f, 0.68f, 1f);
        static readonly Color SteamColor = new Color(0.92f, 0.93f, 0.95f, 0.55f);
        static readonly Color EmberColor = new Color(1f, 0.45f, 0.12f, 1f);

        /// <summary>지금 살아 있는 입자의 수(그리는 양을 어림할 때 본다).</summary>
        public int Alive
        {
            get
            {
                int n = 0;
                foreach (var ps in all) n += ps.particleCount;
                return n;
            }
        }

        /// <summary>겹마다 살아 있는 입자의 수(확인용).</summary>
        public string AliveByLayer()
        {
            var text = new System.Text.StringBuilder();
            foreach (var ps in all) text.Append(ps.name.Replace("Effect ", "")).Append(' ').Append(ps.particleCount).Append(ps.isPlaying ? "" : ps.isPaused ? "(paused)" : "(stopped)").Append(", ");
            return text.ToString();
        }

        enum Look { Stretch, Billboard, Growing, Flat, Falling }

        void Build()
        {
            if (built) return;
            built = true;
            sparkSystem = Make("Sparks", spark, 700, 1.4f, Look.Stretch);
            // 불똥: 불꽃보다 느리고 오래 남아 포물선으로 떨어진다.
            emberSystem = Make("Embers", spark, 320, 2.6f, Look.Stretch);
            if (emberSystem != null)
            {
                var r = emberSystem.GetComponent<ParticleSystemRenderer>();
                r.velocityScale = 0.03f; r.lengthScale = 1.1f;
            }
            glowSystem = Make("Glow", glow, 120, 0f, Look.Billboard);
            muzzleSystem = Make("Muzzle", muzzle, 24, 0f, Look.Stretch);
            if (muzzleSystem != null)
            {
                var r = muzzleSystem.GetComponent<ParticleSystemRenderer>();
                r.velocityScale = 0f; r.lengthScale = 2.6f;
            }
            ringSystem = Make("Ring", ring, 30, 0f, Look.Flat);
            flashSystems = MakeAll("Flash", flash, 40, 0f, Look.Billboard);
            fireSystems = MakeAll("Fire", fire, 120, -0.05f, Look.Growing);
            smokeSystems = MakeAll("Smoke", smoke, 160, -0.02f, Look.Growing);
            debrisSystems = MakeAll("Debris", debris, 120, 2.2f, Look.Falling);
        }

        ParticleSystem[] MakeAll(string name, Material[] materials, int max, float gravity, Look look)
        {
            var list = new List<ParticleSystem>();
            if (materials != null)
                for (int i = 0; i < materials.Length; i++)
                {
                    var ps = Make(name + " " + i, materials[i], max, gravity, look);
                    if (ps != null) list.Add(ps);
                }
            return list.ToArray();
        }

        ParticleSystem Make(string name, Material material, int max, float gravity, Look look)
        {
            if (material == null) return null;
            var go = new GameObject("Effect " + name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            // 계속 돈다(스스로 내지는 않는다). 돌지 않게 두면 5초 뒤에 멈춰서 그 뒤의 효과가 나오지 않는다(미리 보기에서 확인).
            main.loop = true; main.playOnAwake = false;
            main.duration = 100000f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            main.startRotation3D = false;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            // 끝으로 갈수록 사라진다. 연기는 천천히 나타났다가 사라진다.
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            bool soft = look == Look.Growing || look == Look.Flat;
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                soft ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) }
                     : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            if (look == Look.Growing || look == Look.Flat)
            {
                // 퍼지면서 커진다.
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, look == Look.Flat ? 0.15f : 0.4f), new Keyframe(0.35f, 0.8f), new Keyframe(1f, 1f)));
            }
            if (look == Look.Growing)
            {
                var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.dampen = 0.1f; drag.limit = 1.5f;
                var spin = ps.rotationOverLifetime; spin.enabled = true;
                spin.separateAxes = false;
                spin.x = spin.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                spin.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            }
            if (look == Look.Falling)
            {
                var spin = ps.rotationOverLifetime; spin.enabled = true;
                spin.separateAxes = false;
                spin.x = spin.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                spin.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            }
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (look == Look.Stretch)
            {
                // 줄기의 길이는 빠르기를 따른다: 튀는 순간에는 길고, 느려지면 짧아진다(눈앞에서 화면을 가로지르는 긴 막대가 되지 않게 짧게 잡는다).
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 1.6f;
                // 공기에 걸려 금방 느려진 뒤 떨어진다.
                var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.dampen = 0.07f; drag.limit = 10f;
            }
            else if (look == Look.Flat) renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            ps.Play();
            all.Add(ps);
            return ps;
        }

        /// <summary>이번 프레임의 사건으로 효과를 낸다. 화면을 그릴 때 소리와 같이 부른다.</summary>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, float dt, SkirmishMechArms arms = null)
        {
            if (st == null || s == null || amount <= 0f) return;
            Build();
            if (st.epoch != epoch)
            {
                epoch = st.epoch; lastMech = st.mech; mechWalked = 0f;
                // 비운 뒤에는 다시 돌린다: 멈춰 있는 계통을 비우기만 하면 그 뒤로 입자가 나오지 않는다(2026-12-05에 따로 시험해 확인).
                foreach (var ps in all) { ps.Clear(); ps.Play(); }
            }
            // 장면 밖(에디터의 사진 찍기)에서는 입자가 스스로 흐르지 않으므로 직접 흘린다.
            if (!Application.isPlaying && dt > 0f)
                foreach (var ps in all) ps.Simulate(dt, false, false, false);

            // 손상 연기와 양팔의 실제 충전 단계는 따로 표시한다.
            if (s.Exhibition && st.BossSmoking)
            {
                damageIn -= dt;
                if (damageIn <= 0f)
                {
                    damageIn = 0.35f;
                    var toward = SkirmishMath.Flat(st.mech - st.gruntPosition);
                    var at = st.gruntPosition + Vector3.up * (s.gruntHeight * 0.68f)
                        + toward * 4f + Vector3.Cross(Vector3.up, toward) * 4f;
                    Puff(at, 3f, SmokeColor, Vector3.up * 5f, 1.2f);
                    Embers(at, Vector3.up, 6, 7f);
                }
            }
            else damageIn = 0f;
            if (s.Exhibition && st.FistsCharged && arms != null)
            {
                chargeIn -= dt;
                if (chargeIn <= 0f)
                {
                    chargeIn = Mathf.Lerp(.10f, .055f, st.finaleProgress);
                    var core = st.weakPoint + SkirmishMath.Flat(st.mech - st.gruntPosition) * 2.6f - Vector3.up * 4.9f;
                    Glow(core, 1.38f + .3f * Mathf.Sin(st.elapsed * 8f), .15f, new Color(1f, .12f, .025f, .88f));
                    for (int hand = 0; hand < 2; hand++)
                        if (arms.Fist(hand == 0, out var fist, out var forward, out _, out float length))
                            ChargeFist(fist, forward, length, st.finaleProgress);
                }
            }
            else chargeIn = 0f;

            if (s.Exhibition && st.finale == FinaleStep.Blow)
            {
                float at = st.finaleProgress * DualStrike.End;
                trailClock -= dt;
                if (at > DualStrike.Stop && at < DualStrike.Crash && trailClock <= 0f)
                {
                    trailClock = .055f;
                    var tail = st.gruntPosition + Vector3.up * 12f;
                    Embers(tail, st.mech - tail, 9, 15f);
                    Smoke(tail, 3f, 2, SmokeColor);
                    if (at >= DualStrike.Land)
                    {
                        Dust(st.gruntPosition, 6f, 4);
                        Sparks(st.gruntPosition + Vector3.up, st.mech - st.gruntPosition, 17, 29f);
                    }
                }
            }
            else trailClock = 0f;

            // 발밑의 먼지: 로봇은 걸은 거리로, 보스는 발을 실제로 디딜 때.
            float moved = Vector3.Distance(st.mech, lastMech);
            lastMech = st.mech;
            if (moved < 5f) mechWalked += moved;
            if (st.sliding)
            {
                if (mechWalked >= 0.7f) { Dust(st.mech, 4f, 3); mechWalked = 0f; }
            }
            else if (mechWalked >= mechStepEvery) { mechWalked = 0f; Dust(st.mech, 5f, 6); Ring(st.mech, 9f); }
            if (bossMotion == null && (bossLookIn -= dt) <= 0f)
            {
                bossLookIn = 1f;
                bossMotion = FindFirstObjectByType<BossMotion>();
                if (bossMotion != null) bossFootfalls = bossMotion.Footfalls;
            }
            if (bossMotion != null && bossMotion.Footfalls != bossFootfalls)
            {
                bossFootfalls = bossMotion.Footfalls;
                if (st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead)
                {
                    Dust(st.gruntPosition, 6f, 7); Ring(st.gruntPosition, 11f);
                    Debris(st.gruntPosition + Vector3.up, Vector3.up, 4, 9f, 0.5f);
                }
            }

            // 떨쳐 낸 장비가 닿은 끝에서 한 번, 바닥을 긁는 동안 지나간 거리에 따라 작게 낸다.
            if (bossMotion == null || !bossMotion.ShedImpact.HasValue) shedHit = false;
            else if (!shedHit)
            {
                shedHit = true;
                var at = bossMotion.ShedImpact.Value;
                lastScrape = bossMotion.ShedScrape ?? at;
                Dust(at, 5.8f, 13);
                Debris(at + Vector3.up, Vector3.up, 9, 13f, 0.65f);
            }
            else if (bossMotion.ShedScrape is Vector3 scrape && (scrape - lastScrape).sqrMagnitude >= 4f)
            {
                Dust(scrape, 1.8f, 3);
                Sparks(scrape + Vector3.up * 0.25f, (lastScrape - scrape).normalized + Vector3.up * 0.4f, 6, 8f);
                lastScrape = scrape;
            }

            // 날아가는 포탄: 불이 꼬리처럼 남는다. 모으는 동안에는 포구에 빛이 맺힌다.
            trailIn -= dt;
            if (trailIn <= 0f)
            {
                trailIn = 0.03f;
                foreach (var shell in st.shells)
                {
                    if (shell.kind < ShellKind.CannonShell) continue;
                    bool big = shell.kind != ShellKind.CannonShell;
                    Glow(shell.position, big ? 3.2f : 1.8f, 0.28f, big ? ChargeColor : FireColor);
                    // 포연이 꼬리로 남는다(두 번에 한 번).
                    if ((trailCount++ & 1) == 0) Puff(shell.position, big ? 2.2f : 1.4f, new Color(0.5f, 0.48f, 0.46f, 0.5f), -shell.velocity.normalized * 4f, 0.9f);
                }
                bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
                if (st.gruntIndex >= 0 && st.gruntAiming && telegraph && GruntDuel.IsShot(st.gruntAttack))
                {
                    bool big = st.gruntAttack == GruntAttack.ChargedShot;
                    chargeFor += 0.03f;
                    var muzzle = bossMotion != null && bossMotion.CannonMuzzle.HasValue ? bossMotion.CannonMuzzle.Value : st.gruntMuzzle;
                    Glow(muzzle, big ? Mathf.Min(1.2f + chargeFor * 1.6f, 5f) : 1.1f, 0.12f, big ? ChargeColor : new Color(1f, 0.25f, 0.15f, 1f));
                    if (big && Random.value < 0.5f) Embers(muzzle, Vector3.up, 2, 8f);
                }
                else chargeFor = 0f;
            }

            if (events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                // 대검이 방패에 걸리는 자리: 가슴에서 보스 쪽으로 조금 나가서, 조종석에서 내려다보이는 높이.
                var clash = Vector3.Lerp(e.To, e.From, 0.3f) + Vector3.up * 3f;
                // 로봇의 몸이 맞는 자리: 가슴 속이 아니라 조종석 바로 앞의 장갑(가슴 속에서 터지면 P1에게는 아무것도 안 보인다).
                var toward = e.From - e.To; toward.y = 0f;
                var armor = e.To + (toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.forward) * 6f + Vector3.up * 3f;
                // 닿음 판정(2026-12-08): 규칙이 대검이 실제로 닿은 자리를 주면(로봇의 가슴이 아니면) 바로 그 자리에서 튄다.
                if ((e.Kind == SkirmishEventKind.GruntBlocked || e.Kind == SkirmishEventKind.GruntPerfectBlock || e.Kind == SkirmishEventKind.MechHit)
                    && (e.To - SkirmishSession.Chest(st, s)).sqrMagnitude > 1f)
                    clash = armor = e.To;
                switch (e.Kind)
                {
                    // 대검이 방패에 걸렸다: 로봇의 가슴 앞, 보스 쪽에서 불꽃이 로봇 쪽으로 튄다. 쇳가루가 날리고 불똥이 떨어진다.
                    case SkirmishEventKind.GruntBlocked:
                    {
                        bool big = e.Id == (int)GruntAttack.BigSlam || e.Id == (int)GruntAttack.JumpSlam;
                        Sparks(clash, e.To - e.From, big ? 120 : 80, big ? 48f : 40f); Flash(clash, big ? 8f : 6f, HotColor);
                        Embers(clash, e.To - e.From, big ? 26 : 16, 14f);
                        Shavings(clash, e.To - e.From, big ? 16 : 10);
                        Heat(clash, big ? 3.5f : 2.5f, 0.5f);
                        Smoke(clash, 3.5f, 3, DustColor); Dust(st.mech, big ? 7f : 5f, big ? 9 : 6); Ring(st.mech, big ? 20f : 14f);
                        break;
                    }
                    case SkirmishEventKind.GruntPerfectBlock:
                    case SkirmishEventKind.FinaleCaught:
                        if (s.Exhibition) Glow(clash, 5f, 0.22f, Color.white);
                        Sparks(clash, e.To - e.From, 150, 52f);
                        Sparks(clash, e.From - e.To, 60, 44f);
                        Embers(clash, Vector3.up, 34, 18f);
                        Shavings(clash, e.From - e.To, 16);
                        Flash(clash, 11f, HotColor); Heat(clash, 4.5f, 0.8f);
                        Smoke(clash, 4.5f, 4, DustColor); Dust(st.mech, 7f, 9); Ring(st.mech, 20f);
                        break;
                    // 로봇이 맞았다: 가슴에서 불꽃과 쇳조각, 검은 연기.
                    case SkirmishEventKind.MechHit:
                        Sparks(armor, e.To - e.From, 110, 34f);
                        Embers(armor, e.To - e.From, 28, 12f);
                        Shavings(armor, e.To - e.From, 16);
                        Flash(armor, 8f, FireColor); Heat(armor, 3.5f, 0.8f);
                        Smoke(armor + Vector3.up * 2f, 5f, 6, SmokeColor);
                        Dust(st.mech, 6f, 7);
                        break;
                    // 로봇이 보스를 쳤다: 맞은 자리에서 불꽃이 로봇 쪽으로. 쇳조각이 튀고 맞은 자리가 잠깐 달아오른다.
                    case SkirmishEventKind.PunchHit:
                        if (s.Exhibition)
                        {
                            if (st.BossSmoking)
                            {
                                Shavings(e.To, e.From - e.To, 24);
                                Debris(e.To, e.From - e.To, 9, 18f, 0.8f);
                                Heat(e.To, 3.6f, 1f);
                            }
                            int damageLevel = Mathf.Min(4, (int)(st.bossDamage * 5f));
                            if (damageLevel > 0)
                            {
                                Smoke(e.To, 2f + damageLevel, damageLevel, SmokeColor);
                                Debris(e.To, e.From - e.To, damageLevel, 12f, 0.5f);
                            }
                            if (st.fistChain > 1) Sparks(e.To, Vector3.up, 10 * st.fistChain, 30f);
                            if (st.heavyHit) { Ring(st.gruntPosition, 17f); Glow(e.To, 5f, 0.24f, HotColor); }
                        }
                        Sparks(e.To, e.From - e.To, 90, 38f);
                        Embers(e.To, e.From - e.To, 20, 12f);
                        Flash(e.To, 7f, HotColor); Heat(e.To, 3f, 0.6f);
                        Debris(e.To, e.From - e.To, 3, 14f, 0.6f);
                        Shavings(e.To, e.From - e.To, 14);
                        if (st.swordBroken) Smoke(e.To, 3f, 3, DustColor);
                        break;
                    case SkirmishEventKind.PunchBounced:
                    case SkirmishEventKind.GuardClosed: Sparks(e.To, e.From - e.To, 30, 24f); Flash(e.To, 3.5f, HotColor); Shavings(e.To, e.From - e.To, 5); break;
                    case SkirmishEventKind.GruntShaken: Sparks(e.To, Vector3.up, 70, 28f); Flash(e.To, 6f, SparkColor); break;
                    case SkirmishEventKind.EnemyStaggered:
                    case SkirmishEventKind.GuardBroken:
                        Sparks(e.To, Vector3.up, 110, 36f); Embers(e.To, Vector3.up, 30, 14f);
                        Flash(e.To, 9f, HotColor);
                        Smoke(e.To, 6f, 5, SmokeColor);
                        break;
                    // 포탄이 닿은 자리의 작은 불꽃.
                    case SkirmishEventKind.CannonShot: Sparks(e.To, e.From - e.To, 5, 18f); Flash(e.To, 1.6f, SparkColor); break;
                    case SkirmishEventKind.MissileHit:
                    case SkirmishEventKind.FurnaceHit: Explosion(e.To, 9f); break;
                    case SkirmishEventKind.BossLanded:
                        Dust(e.To, 11f, 18); Ring(e.To, 28f);
                        Debris(e.To + Vector3.up, Vector3.up, 14, 22f, 1.2f);
                        break;
                    case SkirmishEventKind.BossCrashed:
                        Ring(st.gruntPosition, 36f);
                        Dust(st.gruntPosition, 12f, 18);
                        Shavings(e.To, Vector3.up, 38);
                        Sparks(e.To, Vector3.up, 95, 38f);
                        Debris(e.To, Vector3.up, 28, 25f, 1.6f);
                        break;
                    case SkirmishEventKind.FinaleOpened when !s.Exhibition:
                    case SkirmishEventKind.FinaleBlow:
                        if (s.Exhibition)
                        {
                            Ring(st.gruntPosition, 32f);
                            Dust(st.gruntPosition, 9f, 12);
                            Sparks(e.From, e.To - e.From, 130, 42f);
                        }
                        Explosion(e.From, 10f); Embers(e.From, Vector3.up, 40, 20f); Shavings(e.From, Vector3.up, 20);
                        break;
                    case SkirmishEventKind.ShellIntercepted:
                    case SkirmishEventKind.WreckHit: Explosion(e.To, 5f); break;
                    // 포탄이 빗나갔다: 땅 가까이면 흙과 조각이 솟는다.
                    case SkirmishEventKind.ShellMissed:
                        Explosion(e.To, 5f);
                        if (e.To.y - st.mech.y < 8f)
                        {
                            var ground = Ground(e.To, st);
                            Dust(ground, 8f, 10); Ring(ground, 18f);
                            Debris(ground + Vector3.up, Vector3.up, 12, 24f, 1.2f);
                        }
                        break;
                    case SkirmishEventKind.ShellBlocked: Explosion(e.From, 4f); Shavings(e.From, e.To - e.From, 8); break;
                    // 보스의 포가 나갔다: 포구에서 쏘는 방향으로 뻗는 화염과 섬광, 포연. 모아 쏜 것은 발밑에서 먼지까지 인다.
                    case SkirmishEventKind.BossCannonFired:
                    {
                        bool big = e.Id == 1;
                        var muzzle = bossMotion != null && bossMotion.CannonMuzzle.HasValue ? bossMotion.CannonMuzzle.Value : e.From;
                        var along = (e.To - e.From).sqrMagnitude > 1e-4f ? (e.To - e.From).normalized : Vector3.forward;
                        MuzzleFire(muzzle, along, big ? 16f : 10f, big ? ChargeColor : HotColor);
                        Flash(muzzle, big ? 14f : 9f, big ? ChargeColor : HotColor);
                        Heat(muzzle, big ? 5f : 3f, 0.6f);
                        Sparks(muzzle, along, big ? 120 : 50, big ? 70f : 55f);
                        // 포연: 포구 앞으로 밀려 나가는 것과 포구에 남는 것.
                        for (int k = 0, n = big ? 6 : 3; k < n; k++)
                            Puff(muzzle + along * (3f + k * 3.5f), (big ? 5.5f : 4f) * (1f + k * 0.2f), new Color(0.45f, 0.43f, 0.41f, 0.75f), along * (22f - k * 2.5f), 2.6f);
                        if (big) { Dust(st.gruntPosition, 8f, 10); Ring(st.gruntPosition, 22f); }
                        break;
                    }
                    case SkirmishEventKind.ShellReflected:
                        Sparks(e.From, e.To - e.From, 170, 62f); Embers(e.From, Vector3.up, 30, 16f);
                        Flash(e.From, 12f, ChargeColor); Heat(e.From, 4f, 0.6f);
                        break;
                    case SkirmishEventKind.ReflectedHit: Explosion(e.To, 11f); Debris(e.To, e.From - e.To, 10, 20f, 1.2f); Shavings(e.To, e.From - e.To, 20); break;
                    // 보스의 왼팔 포가 과부하로 터짐(2026-12-05): 되돌린 포탄이 맞을 때와 같은 폭발을 포구에서.
                    case SkirmishEventKind.BossCannonBurst: Explosion(e.From, 9f); Debris(e.From, Vector3.up, 8, 16f, 1.1f); Shavings(e.From, Vector3.up, 16); break;
                    // 대검이 땅을 쳤다(헛침), 돌진이 지나갔다, 쓰러졌다: 땅에서 먼지와 파편이 인다.
                    case SkirmishEventKind.GruntWhiffed:
                        Dust(e.To, 9f, 12); Ring(e.To, 20f);
                        Debris(e.To + Vector3.up, Vector3.up, 16, 24f, 1.4f);
                        Sparks(e.To + Vector3.up, Vector3.up, 60, 26f); Embers(e.To + Vector3.up, Vector3.up, 16, 12f);
                        Flash(e.To + Vector3.up * 2f, 5f, HotColor);
                        break;
                    case SkirmishEventKind.ThrustPassed: Dust(Ground(e.To, st), 7f, 9); Debris(Ground(e.To, st) + Vector3.up, Vector3.up, 6, 12f, 0.7f); break;
                    // 확 빠지기: 박차고 나간 자리에서 분사 불과 먼지, 멈춰 선 자리에서 먼지.
                    case SkirmishEventKind.MechDashed:
                        Dust(e.From, 6f, 8); Ring(e.From, 12f);
                        Glow(e.From + Vector3.up * 3f, 3f, 0.25f, FireColor);
                        break;
                    case SkirmishEventKind.MechBraced:
                        Dust(e.To, 9f, 12); Ring(e.To, 15f);
                        break;
                    case SkirmishEventKind.BossBraced:
                        Dust(st.gruntPosition, 8f, 10); Ring(st.gruntPosition, 14f);
                        if (e.Id == 1)
                        {
                            Sparks(e.To, e.From - e.To, 80, 30f);
                            Smoke(e.To, 7f, 7, DustColor);
                        }
                        break;
                    case SkirmishEventKind.MechLanded: Dust(e.To, 7f, 10); Ring(e.To, 16f); Debris(e.To + Vector3.up, Vector3.up, 5, 10f, 0.6f); break;
                    case SkirmishEventKind.GruntDown:
                    case SkirmishEventKind.EnemyDown:
                        if (s.Exhibition && st.finale == FinaleStep.Blow)
                        {
                            Explosion(e.To, 24f);
                            Explosion(e.To + Vector3.up * 8f, 17f);
                            Embers(e.To, Vector3.up, 100, 36f);
                            Flash(e.To, 25f, HotColor);
                            Shavings(e.To, Vector3.up, 38);
                            Smoke(e.To, 8f, 6, SmokeColor);
                        }
                        Dust(Ground(e.To, st), 12f, 16); Ring(Ground(e.To, st), 28f);
                        Debris(Ground(e.To, st) + Vector3.up, Vector3.up, 14, 22f, 1.4f);
                        Embers(e.To, Vector3.up, 30, 14f); Smoke(e.To, 6f, 5, SmokeColor);
                        break;
                    // 막이 바뀐다: 보스의 몸에서 증기가 터져 나오고 불똥이 떨어진다.
                    case SkirmishEventKind.ActChanged:
                        for (int k = 0; k < 8; k++) Puff(e.From + Random.insideUnitSphere * 5f, 5f, SteamColor, Random.onUnitSphere * 9f + Vector3.up * 6f, 2.4f);
                        Sparks(e.From, Vector3.up, 80, 30f); Embers(e.From, Vector3.up, 36, 16f);
                        Flash(e.From, 8f, HotColor);
                        break;
                    // 검과 방패가 부서진다: 쇳조각이 사방으로 튄다.
                    case SkirmishEventKind.ShieldBroken:
                    case SkirmishEventKind.SwordBroken:
                        Sparks(e.To, Vector3.up, 90, 36f); Embers(e.To, Vector3.up, 24, 14f);
                        Shavings(e.To, Vector3.up, 26); Debris(e.To, Vector3.up, 8, 16f, 0.8f);
                        Flash(e.To, 7f, HotColor);
                        break;
                }
            }
        }

        float trailIn, chargeFor, trailClock;
        int trailCount;
        // 모아 쏘는 포: 더 뜨거운 불의 색(용접 불빛 같은 푸른 흰색). 보통 포의 주황과 한눈에 갈린다.
        static readonly Color ChargeColor = new Color(0.72f, 0.86f, 1f, 1f);

        void ChargeFist(Vector3 fist, Vector3 forward, float length, float power)
        {
            float radius = Mathf.Clamp(length * 0.13f, 1f, 3f) * Mathf.Lerp(.5f, 1.15f, power);
            if (power > .48f)
            {
                var wrist = fist - forward * 1.6f;
                var vent = Vector3.Cross(Vector3.up, forward).normalized * (Random.value < .5f ? -1 : 1);
                Puff(wrist + vent * 1.4f, .72f, SteamColor, (vent + .4f * Vector3.up) * 5f, .42f);
                Glow(wrist, radius, .12f, new Color(1f, .28f, .03f, .47f));
            }
            var center = fist + forward * (radius * 0.45f);
            Glow(center, radius * 1.5f, 0.12f, new Color(1f, 0.52f, 0.16f, 0.48f));
            if (sparkSystem == null) return;
            for (int i = 0, n = Count(3); i < n; i++)
            {
                var offset = Random.onUnitSphere * (radius * 1.35f);
                sparkSystem.Emit(new ParticleSystem.EmitParams
                {
                    position = center + offset, velocity = -offset / 0.15f,
                    startSize = 0.1f * scale, startColor = SparkColor, startLifetime = 0.15f
                }, 1);
            }
        }

        /// <summary>그 자리에 잠깐 맺혔다 사라지는 빛(포탄의 꼬리, 포구에 모이는 빛).</summary>
        void Glow(Vector3 at, float size, float seconds, Color color)
        {
            var ps = glowSystem != null ? glowSystem : Any(flashSystems);
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startLifetime = seconds, startSize = size * 3.5f * scale * Mathf.Lerp(0.4f, 1f, Clear(at)), startColor = color,
                rotation = Random.Range(0f, 360f),
            };
            ps.Emit(p, 1);
        }

        static Vector3 Ground(Vector3 at, SkirmishState st) => new Vector3(at.x, st.mech.y, at.z);

        /// <summary>눈에서 먼 정도(0 = 눈앞, 1 = 충분히 멂). 눈을 모르면 1.</summary>
        float Clear(Vector3 at)
        {
            Vector3 eye;
            if (Eye.HasValue) eye = Eye.Value;
            else
            {
                if (eyeCamera == null) eyeCamera = Camera.main;
                if (eyeCamera == null) return 1f;
                eye = eyeCamera.transform.position;
            }
            return Mathf.InverseLerp(clearNear, Mathf.Max(clearNear + 1f, clearFar), Vector3.Distance(at, eye));
        }

        /// <summary>연기 한 덩이를 정해진 속도로 낸다(포연, 증기, 포탄의 꼬리).</summary>
        void Puff(Vector3 at, float size, Color color, Vector3 velocity, float seconds)
        {
            var ps = Any(smokeSystems);
            if (ps == null) return;
            float clear = Clear(at);
            color.a *= Mathf.Lerp(0.3f, 1f, clear);
            var p = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = seconds * Random.Range(0.8f, 1.2f),
                startSize = size * scale * Mathf.Lerp(0.5f, 1f, clear) * Random.Range(1.2f, 1.8f), startColor = color, rotation = Random.Range(0f, 360f),
            };
            ps.Emit(p, 1);
        }

        /// <summary>달아오른 쇠: 부딪힌 자리에 주황빛이 잠깐 남는다.</summary>
        void Heat(Vector3 at, float size, float seconds) => Glow(at, size, seconds, new Color(1f, 0.42f, 0.1f, 0.8f));

        /// <summary>불똥: 불꽃보다 느리게 튀어 포물선으로 떨어진다. 오래 남는다.</summary>
        void Embers(Vector3 at, Vector3 toward, int count, float speed)
        {
            if (emberSystem == null) return;
            speed *= Mathf.Sqrt(scale);
            if (toward.sqrMagnitude < 1e-6f) toward = Vector3.up;
            toward.Normalize();
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(count); i < n; i++)
            {
                p.position = at + Random.insideUnitSphere * 1.2f;
                p.velocity = (toward * 0.5f + Random.onUnitSphere).normalized * speed * Random.Range(0.3f, 1f) + Vector3.up * (speed * 0.7f);
                p.startLifetime = Random.Range(1.3f, 2.6f);
                p.startSize = Random.Range(0.3f, 0.6f) * Mathf.Sqrt(scale);
                p.startColor = Color.Lerp(EmberColor, HotColor, Random.value * 0.6f);
                emberSystem.Emit(p, 1);
            }
        }

        /// <summary>쇳가루와 쇳조각: 빛을 받아 반짝이는 잔 조각이 흩어져 떨어지고, 어두운 큰 조각이 몇 개 튄다.</summary>
        void Shavings(Vector3 at, Vector3 toward, int count)
        {
            if (toward.sqrMagnitude < 1e-6f) toward = Vector3.up;
            toward.Normalize();
            var p = new ParticleSystem.EmitParams();
            if (emberSystem != null)
                for (int i = 0, n = Count(count * 2); i < n; i++)
                {
                    p.position = at + Random.insideUnitSphere * 1.5f;
                    p.velocity = (toward * 0.6f + Random.onUnitSphere).normalized * Random.Range(6f, 20f) + Vector3.up * 5f;
                    p.startLifetime = Random.Range(0.7f, 1.6f);
                    p.startSize = Random.Range(0.12f, 0.3f) * Mathf.Sqrt(scale);
                    p.startColor = new Color(SteelColor.r, SteelColor.g, SteelColor.b, Random.Range(0.5f, 0.9f));
                    emberSystem.Emit(p, 1);
                }
            for (int i = 0, n = Count(Mathf.Max(1, count / 4)); i < n; i++)
            {
                var ps = Any(debrisSystems);
                if (ps == null) return;
                p.position = at + Random.insideUnitSphere * 0.8f;
                p.velocity = (toward * 0.6f + Random.onUnitSphere).normalized * Random.Range(8f, 18f) + Vector3.up * 6f;
                p.startLifetime = Random.Range(0.8f, 1.4f);
                p.startSize = Random.Range(0.5f, 1f) * scale;
                p.startColor = DebrisColor;
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>포구의 화염: 쏘는 방향으로 뻗는 불 셋(가운데가 가장 길다)과 옆으로 새는 짧은 불.</summary>
        void MuzzleFire(Vector3 at, Vector3 along, float size, Color color)
        {
            if (muzzleSystem == null) return;
            var p = new ParticleSystem.EmitParams { startLifetime = 0.14f, startColor = color };
            for (int i = 0; i < 3; i++)
            {
                float length = size * scale * (i == 0 ? 1f : 0.6f);
                var direction = i == 0 ? along : (along + Random.onUnitSphere * 0.45f).normalized;
                // 늘어나는 그림은 속도의 방향으로 눕는다. 속도는 방향만 알리는 만큼만 준다.
                p.position = at + direction * length * 0.9f;
                p.velocity = direction * 0.5f;
                p.startSize = length;
                muzzleSystem.Emit(p, 1);
            }
        }
        int Count(int n) => Mathf.Max(1, Mathf.RoundToInt(n * amount));
        static ParticleSystem Any(ParticleSystem[] list) => list == null || list.Length == 0 ? null : list[Random.Range(0, list.Length)];

        /// <summary>불꽃: toward 쪽 반구로 튀고, 떨어지면서 사라진다.</summary>
        void Sparks(Vector3 at, Vector3 toward, int count, float speed)
        {
            if (sparkSystem == null) return;
            speed *= Mathf.Sqrt(scale);
            if (toward.sqrMagnitude < 1e-6f) toward = Vector3.up;
            toward.Normalize();
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(count); i < n; i++)
            {
                var direction = (toward * 0.7f + Random.onUnitSphere).normalized;
                p.position = at + Random.insideUnitSphere * 1.5f;
                p.velocity = direction * speed * Random.Range(0.3f, 1f) + Vector3.up * (speed * 0.2f);
                p.startLifetime = Random.Range(0.5f, 1.4f);
                p.startSize = Random.Range(0.45f, 1.1f) * Mathf.Sqrt(scale);
                p.startColor = Color.Lerp(SparkColor, HotColor, Random.value);
                sparkSystem.Emit(p, 1);
            }
        }

        /// <summary>부딪힌 순간의 짧고 밝은 빛.</summary>
        void Flash(Vector3 at, float size, Color color)
        {
            var ps = Any(flashSystems);
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams
            {
                // 눈앞에서 터지는 섬광은 작게: 막을 때마다 화면 전체가 하얗게 되지 않게.
                position = at, velocity = Vector3.zero, startLifetime = 0.22f, startSize = size * 3.5f * scale * Mathf.Lerp(0.3f, 1f, Clear(at)), startColor = color,
                rotation = Random.Range(0f, 360f),
            };
            ps.Emit(p, 1);
        }

        void Smoke(Vector3 at, float size, int count, Color color)
        {
            size *= scale;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(count); i < n; i++)
            {
                var ps = Any(smokeSystems);
                if (ps == null) return;
                p.position = at + Random.insideUnitSphere * size * 0.4f;
                float clear = Clear(p.position);
                p.velocity = Random.insideUnitSphere * size * 0.5f + Vector3.up * size * 0.5f;
                p.startLifetime = Random.Range(1.4f, 2.8f) * Mathf.Lerp(0.6f, 1f, clear);
                p.startSize = size * Random.Range(1.4f, 2.4f) * Mathf.Lerp(0.45f, 1f, clear);
                p.startColor = new Color(color.r, color.g, color.b, color.a * Mathf.Lerp(0.3f, 1f, clear));
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>땅에서 이는 먼지: 낮게, 옆으로 퍼진다.</summary>
        void Dust(Vector3 ground, float size, int count)
        {
            size *= scale;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(count); i < n; i++)
            {
                var ps = Any(smokeSystems);
                if (ps == null) return;
                var ring = Random.insideUnitCircle.normalized;
                var outward = new Vector3(ring.x, 0f, ring.y);
                p.position = ground + outward * size * Random.Range(0.2f, 0.6f) + Vector3.up * size * 0.2f;
                float clear = Clear(p.position);
                p.velocity = outward * size * Random.Range(0.6f, 1.4f) + Vector3.up * size * Random.Range(0.1f, 0.35f);
                p.startLifetime = Random.Range(1.6f, 3f);
                p.startSize = size * Random.Range(1.6f, 2.6f) * Mathf.Lerp(0.45f, 1f, clear);
                p.startColor = new Color(DustColor.r, DustColor.g, DustColor.b, DustColor.a * Mathf.Lerp(0.3f, 1f, clear));
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>땅에 퍼지는 충격 고리.</summary>
        void Ring(Vector3 ground, float size)
        {
            if (ringSystem == null) return;
            var p = new ParticleSystem.EmitParams
            {
                position = ground + Vector3.up * 0.3f, velocity = Vector3.zero, startLifetime = 0.7f, startSize = size,
                startColor = new Color(DustColor.r, DustColor.g, DustColor.b, 0.6f),
                rotation = Random.Range(0f, 360f),
            };
            ringSystem.Emit(p, 1);
        }

        /// <summary>튀는 흙과 쇳조각: 솟았다가 떨어진다.</summary>
        void Debris(Vector3 at, Vector3 toward, int count, float speed, float size)
        {
            if (toward.sqrMagnitude < 1e-6f) toward = Vector3.up;
            toward.Normalize();
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(count); i < n; i++)
            {
                var ps = Any(debrisSystems);
                if (ps == null) return;
                p.position = at + Random.insideUnitSphere * size;
                p.velocity = (toward + Random.insideUnitSphere * 0.8f).normalized * speed * Random.Range(0.4f, 1f) + Vector3.up * speed * 0.3f;
                p.startLifetime = Random.Range(0.9f, 1.8f);
                p.startSize = size * Random.Range(1.5f, 3.5f) * scale;
                p.startColor = DebrisColor;
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        void Explosion(Vector3 at, float size)
        {
            float full = size;
            size *= scale;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0, n = Count(7); i < n; i++)
            {
                var ps = Any(fireSystems);
                if (ps == null) break;
                p.position = at + Random.insideUnitSphere * size * 0.3f;
                p.velocity = Random.insideUnitSphere * size * 0.9f;
                p.startLifetime = Random.Range(0.3f, 0.6f);
                p.startSize = size * Random.Range(1.3f, 2.2f);
                p.startColor = Color.Lerp(FireColor, HotColor, Random.value * 0.5f);
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
            Flash(at, full * 1.8f, HotColor);
            Heat(at, full * 0.5f, 0.5f);
            Sparks(at, Vector3.up, 40, full * 4f);
            Embers(at, Vector3.up, 14, full * 1.6f);
            Smoke(at, full * 0.9f, 6, SmokeColor);
        }
    }
}
