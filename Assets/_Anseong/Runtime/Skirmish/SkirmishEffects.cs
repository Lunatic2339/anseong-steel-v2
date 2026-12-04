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
        [Header("재질 (가리는 것)")]
        [Tooltip("연기와 먼지.")] public Material[] smoke = new Material[0];
        [Tooltip("튀는 흙과 파편.")] public Material[] debris = new Material[0];

        ParticleSystem sparkSystem, ringSystem;
        ParticleSystem[] flashSystems, fireSystems, smokeSystems, debrisSystems;
        bool built;
        BossMotion bossMotion;
        int bossFootfalls, epoch = -1;
        float bossLookIn, mechWalked;
        Vector3 lastMech;
        readonly List<ParticleSystem> all = new List<ParticleSystem>();

        static readonly Color SparkColor = new Color(1f, 0.72f, 0.35f, 1f);
        static readonly Color HotColor = new Color(1f, 0.8f, 0.5f, 1f);
        static readonly Color FireColor = new Color(1f, 0.5f, 0.14f, 1f);
        static readonly Color SmokeColor = new Color(0.12f, 0.11f, 0.1f, 0.85f);
        static readonly Color DustColor = new Color(0.78f, 0.73f, 0.64f, 0.8f);
        static readonly Color DebrisColor = new Color(0.22f, 0.2f, 0.18f, 1f);

        enum Look { Stretch, Billboard, Growing, Flat, Falling }

        void Build()
        {
            if (built) return;
            built = true;
            sparkSystem = Make("Sparks", spark, 700, 1.4f, Look.Stretch);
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
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.2f;
                renderer.lengthScale = 4f;
            }
            else if (look == Look.Flat) renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            ps.Play();
            all.Add(ps);
            return ps;
        }

        /// <summary>이번 프레임의 사건으로 효과를 낸다. 화면을 그릴 때 소리와 같이 부른다.</summary>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, float dt)
        {
            if (st == null || s == null || amount <= 0f) return;
            Build();
            if (st.epoch != epoch)
            {
                epoch = st.epoch; lastMech = st.mech; mechWalked = 0f;
                foreach (var ps in all) ps.Clear();
            }
            // 장면 밖(에디터의 사진 찍기)에서는 입자가 스스로 흐르지 않으므로 직접 흘린다.
            if (!Application.isPlaying && dt > 0f)
                foreach (var ps in all) ps.Simulate(dt, false, false, false);

            // 발밑의 먼지: 로봇은 걸은 거리로, 보스는 발을 실제로 디딜 때.
            float moved = Vector3.Distance(st.mech, lastMech);
            lastMech = st.mech;
            if (moved < 5f) mechWalked += moved;
            if (mechWalked >= mechStepEvery) { mechWalked = 0f; Dust(st.mech, 5f, 6); Ring(st.mech, 9f); }
            if (bossMotion == null && (bossLookIn -= dt) <= 0f)
            {
                bossLookIn = 1f;
                bossMotion = FindFirstObjectByType<BossMotion>();
                if (bossMotion != null) bossFootfalls = bossMotion.Footfalls;
            }
            if (bossMotion != null && bossMotion.Footfalls != bossFootfalls)
            {
                bossFootfalls = bossMotion.Footfalls;
                if (st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead) { Dust(st.gruntPosition, 6f, 7); Ring(st.gruntPosition, 11f); }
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
                }
                bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
                if (st.gruntIndex >= 0 && st.gruntAiming && telegraph && GruntDuel.IsShot(st.gruntAttack))
                {
                    bool big = st.gruntAttack == GruntAttack.ChargedShot;
                    chargeFor += 0.03f;
                    var muzzle = bossMotion != null && bossMotion.CannonMuzzle.HasValue ? bossMotion.CannonMuzzle.Value : st.gruntMuzzle;
                    Glow(muzzle, big ? Mathf.Min(1.2f + chargeFor * 1.6f, 5f) : 1.1f, 0.12f, big ? ChargeColor : new Color(1f, 0.25f, 0.15f, 1f));
                    if (big && Random.value < 0.5f) Sparks(muzzle, Vector3.up, 2, 10f);
                }
                else chargeFor = 0f;
            }

            if (events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                var clash = Vector3.Lerp(e.To, e.From, 0.3f);
                switch (e.Kind)
                {
                    // 대검이 방패에 걸렸다: 로봇의 가슴 앞, 보스 쪽에서 불꽃이 로봇 쪽으로 튄다.
                    case SkirmishEventKind.GruntBlocked:
                        Sparks(clash, e.To - e.From, 80, 40f); Flash(clash, 6f, HotColor);
                        Smoke(clash, 3.5f, 3, DustColor); Dust(st.mech, 5f, 6); Ring(st.mech, 14f);
                        break;
                    case SkirmishEventKind.GruntPerfectBlock:
                    case SkirmishEventKind.FinaleCaught:
                        Sparks(clash, e.To - e.From, 150, 52f);
                        Flash(clash, 11f, HotColor);
                        Smoke(clash, 4.5f, 4, DustColor); Dust(st.mech, 7f, 9); Ring(st.mech, 20f);
                        break;
                    // 로봇이 맞았다: 가슴에서 불꽃과 검은 연기.
                    case SkirmishEventKind.MechHit:
                        Sparks(e.To, e.To - e.From, 80, 32f);
                        Flash(e.To, 7f, FireColor);
                        Smoke(e.To, 5f, 6, SmokeColor);
                        break;
                    // 로봇이 보스를 쳤다: 맞은 자리에서 불꽃이 로봇 쪽으로.
                    case SkirmishEventKind.PunchHit:
                        Sparks(e.To, e.From - e.To, 80, 38f);
                        Flash(e.To, 7f, HotColor);
                        Debris(e.To, e.From - e.To, 6, 14f, 0.9f);
                        break;
                    case SkirmishEventKind.PunchBounced:
                    case SkirmishEventKind.GuardClosed: Sparks(e.To, e.From - e.To, 30, 24f); Flash(e.To, 3.5f, HotColor); break;
                    case SkirmishEventKind.GruntShaken: Sparks(e.To, Vector3.up, 70, 28f); Flash(e.To, 6f, SparkColor); break;
                    case SkirmishEventKind.EnemyStaggered:
                    case SkirmishEventKind.GuardBroken:
                        Sparks(e.To, Vector3.up, 110, 36f);
                        Flash(e.To, 9f, HotColor);
                        Smoke(e.To, 6f, 5, SmokeColor);
                        break;
                    // 포탄이 닿은 자리의 작은 불꽃.
                    case SkirmishEventKind.CannonShot: Sparks(e.To, e.From - e.To, 5, 18f); Flash(e.To, 1.6f, SparkColor); break;
                    case SkirmishEventKind.MissileHit:
                    case SkirmishEventKind.FurnaceHit: Explosion(e.To, 9f); break;
                    case SkirmishEventKind.FinaleBlow:
                    case SkirmishEventKind.FinaleOpened: Explosion(e.From, 10f); break;
                    case SkirmishEventKind.ShellIntercepted:
                    case SkirmishEventKind.ShellMissed:
                    case SkirmishEventKind.WreckHit: Explosion(e.To, 5f); break;
                    case SkirmishEventKind.ShellBlocked: Explosion(e.From, 4f); break;
                    // 보스의 포가 나갔다: 포구의 섬광과 불꽃, 연기. 모아 쏜 것은 발밑에서 먼지까지 인다.
                    case SkirmishEventKind.BossCannonFired:
                    {
                        bool big = e.Id == 1;
                        var muzzle = bossMotion != null && bossMotion.CannonMuzzle.HasValue ? bossMotion.CannonMuzzle.Value : e.From;
                        Flash(muzzle, big ? 14f : 8f, big ? ChargeColor : HotColor);
                        Sparks(muzzle, e.To - e.From, big ? 120 : 50, big ? 70f : 55f);
                        Smoke(muzzle, big ? 5f : 3.2f, big ? 6 : 3, SmokeColor);
                        if (big) { Dust(st.gruntPosition, 8f, 10); Ring(st.gruntPosition, 22f); }
                        break;
                    }
                    case SkirmishEventKind.ShellReflected: Sparks(e.From, e.To - e.From, 170, 62f); Flash(e.From, 13f, ChargeColor); break;
                    case SkirmishEventKind.ReflectedHit: Explosion(e.To, 11f); Debris(e.To, e.From - e.To, 10, 20f, 1.2f); break;
                    // 대검이 땅을 쳤다(헛침), 돌진이 지나갔다, 쓰러졌다: 땅에서 먼지와 파편이 인다.
                    case SkirmishEventKind.GruntWhiffed:
                        Dust(e.To, 9f, 12); Ring(e.To, 20f);
                        Debris(e.To + Vector3.up, Vector3.up, 14, 22f, 1.4f);
                        Sparks(e.To + Vector3.up, Vector3.up, 50, 26f);
                        break;
                    case SkirmishEventKind.ThrustPassed: Dust(Ground(e.To, st), 7f, 9); break;
                    // 확 빠지기: 박차고 나간 자리와 멈춰 선 자리에서 먼지가 인다.
                    case SkirmishEventKind.MechDashed: Dust(e.From, 6f, 8); Ring(e.From, 12f); break;
                    case SkirmishEventKind.MechLanded: Dust(e.To, 7f, 10); Ring(e.To, 16f); break;
                    case SkirmishEventKind.GruntDown:
                    case SkirmishEventKind.EnemyDown:
                        Dust(Ground(e.To, st), 12f, 16); Ring(Ground(e.To, st), 28f);
                        Debris(Ground(e.To, st) + Vector3.up, Vector3.up, 12, 20f, 1.4f);
                        break;
                }
            }
        }

        float trailIn, chargeFor;
        static readonly Color ChargeColor = new Color(0.55f, 1f, 0.6f, 1f);

        /// <summary>그 자리에 잠깐 맺혔다 사라지는 빛(포탄의 꼬리, 포구에 모이는 빛).</summary>
        void Glow(Vector3 at, float size, float seconds, Color color)
        {
            var ps = Any(flashSystems);
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startLifetime = seconds, startSize = size * 3.5f * scale, startColor = color,
                rotation = Random.Range(0f, 360f),
            };
            ps.Emit(p, 1);
        }

        static Vector3 Ground(Vector3 at, SkirmishState st) => new Vector3(at.x, st.mech.y, at.z);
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
                position = at, velocity = Vector3.zero, startLifetime = 0.22f, startSize = size * 3.5f * scale, startColor = color,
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
                p.velocity = Random.insideUnitSphere * size * 0.5f + Vector3.up * size * 0.5f;
                p.startLifetime = Random.Range(1.4f, 2.8f);
                p.startSize = size * Random.Range(1.4f, 2.4f);
                p.startColor = color;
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
                p.velocity = outward * size * Random.Range(0.6f, 1.4f) + Vector3.up * size * Random.Range(0.1f, 0.35f);
                p.startLifetime = Random.Range(1.6f, 3f);
                p.startSize = size * Random.Range(1.6f, 2.6f);
                p.startColor = DustColor;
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
            Sparks(at, Vector3.up, 40, full * 4f);
            Smoke(at, full * 0.9f, 6, SmokeColor);
        }
    }
}
