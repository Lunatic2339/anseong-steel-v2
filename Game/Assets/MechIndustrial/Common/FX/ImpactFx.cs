using UnityEngine;
using UnityEngine.Rendering;

namespace MechIndustrial
{
    /// <summary>
    /// Shared world-space pools per building. Local Y=0 is used as a cheap collision
    /// plane only for cosmetic fragments. Real debris is simulated separately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ImpactFx : MonoBehaviour
    {
        [Range(0, 1.5f)] public float particleDensity = 1f;
        [Range(0, 1)] public float volume = 0.86f;
        [Tooltip("World-space wind, in metres per second squared.")]
        public Vector3 wind = new Vector3(0.28f, 0.08f, 0.12f);
        [HideInInspector] public Material billows, swarf, spall;
        [HideInInspector] public Mesh[] shards;
        [HideInInspector] public AudioClip[] crush, shear;

        ParticleSystem dust, sparks, chips;
        AudioSource[] voices;
        MaterialPropertyBlock lightBlock;
        ParticleSystemRenderer dustRenderer, chipRenderer;
        float nextFall, nextStrike, nextCrushSound, nextShearSound;
        int voiceIndex;
        uint state = 0x5ab6a1cfu;
        static readonly int SunVector = Shader.PropertyToID("_SunVector");
        static readonly Vector3 DefaultSun = new Vector3(0.48f, 0.77f, 0.42f).normalized;

        // Local, reproducible random sequence; never disturb gameplay RNG.
        float Pick(float lo, float hi)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return lo + (hi - lo) * (state & 0xffffff) * (1f / 16777216f);
        }

        GameObject Child(string title)
        {
            var o = new GameObject(title);
            o.SetActive(false);
            o.layer = gameObject.layer;
            o.transform.SetParent(transform, false);
            return o;
        }

        ParticleSystem Pool(string title, Material material, ParticleSystemRenderMode mode,
            int capacity, float gravity, float drag, AnimationCurve sizes, out ParticleSystemRenderer renderer)
        {
            var child = Child(title);
            var p = child.AddComponent<ParticleSystem>();
            var main = p.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = capacity;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startRotation3D = mode == ParticleSystemRenderMode.Mesh;
            main.gravityModifier = gravity;
            main.startSpeed = 0;
            p.useAutoRandomSeed = false;
            p.randomSeed = (uint)capacity + 241u;
            var e = p.emission;
            e.enabled = false;
            var shape = p.shape;
            shape.enabled = false;
            var size = p.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, sizes);
            var limit = p.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 200;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
            if (gravity > 0)
            {
                var c = p.collision;
                c.enabled = true;
                c.type = ParticleSystemCollisionType.Planes;
                c.AddPlane(transform);
                c.radiusScale = 0.32f;
                c.bounce = 0.31f;
                c.dampen = 0.44f;
                c.lifetimeLoss = 0.07f;
            }
            renderer = child.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mode;
            renderer.sharedMaterial = material;
            renderer.applyActiveColorSpace = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 1.3f;
            renderer.enableGPUInstancing = false;
            child.SetActive(true);
            return p;
        }

        static void Opacity(ParticleSystem pool, params GradientAlphaKey[] values)
        {
            var fade = pool.colorOverLifetime;
            fade.enabled = true;
            var curve = new Gradient();
            curve.SetKeys(new [] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, values);
            fade.color = curve;
        }

        /// <summary>Optional prewarm. Otherwise no pools are allocated until the first hit.</summary>
        public void WarmUp()
        {
            if (dust) return;
            lightBlock = new MaterialPropertyBlock();
            dust = Pool("Dust • billows", billows, ParticleSystemRenderMode.Billboard, 148, 0, 1.08f,
                new AnimationCurve(new Keyframe(0, .19f, 2.7f, 2.7f), new Keyframe(.3f,.73f,.88f,.88f),
                    new Keyframe(1, 1, .22f, .22f)), out dustRenderer);
            dustRenderer.sortMode = ParticleSystemSortMode.Distance;
            var atlas = dust.textureSheetAnimation;
            atlas.enabled = true;
            atlas.numTilesX = atlas.numTilesY = 2;
            atlas.startFrame = new ParticleSystem.MinMaxCurve(0f, .999f);
            atlas.frameOverTime = 0f;
            var curl = dust.noise;
            curl.enabled = true;
            curl.quality = ParticleSystemNoiseQuality.Medium;
            curl.strength = .72f;
            curl.frequency = .30f;
            curl.scrollSpeed = .45f;
            var breeze = dust.forceOverLifetime;
            breeze.enabled = true;
            breeze.space = ParticleSystemSimulationSpace.World;
            breeze.x = wind.x; breeze.y = wind.y; breeze.z = wind.z;
            Opacity(dust, new GradientAlphaKey(.3f,0), new GradientAlphaKey(1,.06f),
                new GradientAlphaKey(.73f,.32f), new GradientAlphaKey(.25f,.63f), new GradientAlphaKey(0,1));

            sparks = Pool("Incandescent swarf", swarf, ParticleSystemRenderMode.Stretch, 176, 1.1f, .48f,
                AnimationCurve.Linear(0,1,1,.52f), out var trails);
            trails.velocityScale = .042f;
            trails.cameraVelocityScale = 0f;
            trails.lengthScale = 1.38f;
            trails.minParticleSize = .0016f;
            Opacity(sparks, new GradientAlphaKey(1,0), new GradientAlphaKey(.86f,.36f), new GradientAlphaKey(0,1));

            chips = Pool("Spall • concrete and sheet steel", spall, ParticleSystemRenderMode.Mesh, 192, 1, .135f,
                new AnimationCurve(new Keyframe(0,1), new Keyframe(.8f,1), new Keyframe(1,0)), out chipRenderer);
            chipRenderer.SetMeshes(shards);
            voices = new AudioSource[5];
            for (int i=0; i<voices.Length; i++)
            {
                var child = Child("Structural audio " + (i + 1));
                var v = voices[i] = child.AddComponent<AudioSource>();
                v.playOnAwake = false;
                v.spatialBlend = 1;
                v.dopplerLevel = 0;
                v.spread = 45;
                v.rolloffMode = AudioRolloffMode.Logarithmic;
                child.SetActive(true);
            }
        }

        void PlayAudio(Vector3 pos, float radius, float intensity, bool collapse, float now)
        {
            var clips = collapse ? shear : crush;
            if (volume <= 0 || clips == null || clips.Length == 0 ||
                now < (collapse ? nextShearSound : nextCrushSound)) return;
            if (collapse) nextShearSound = now + .24f;
            else nextCrushSound = now + .15f;
            // Preserve the low end of a direct impact throughout the collapse.
            var v = voices[collapse ? 2 + (voiceIndex++ % 3) : (voices[0].isPlaying ? 1 : 0)];
            v.Stop();
            v.transform.position = pos;
            v.clip = clips[(int)Pick(0,clips.Length)];
            v.minDistance = Mathf.Clamp(radius*4, 22, 53);
            v.maxDistance = 380;
            v.pitch = Pick(.87f,1.05f) * Mathf.Lerp(1.05f,.93f,intensity);
            v.volume = volume * Mathf.Lerp(.31f,.85f,intensity) * (collapse ? .39f : 1);
            v.Play();
        }

        /// <summary>World-space contact, outward normal, radius in metres, severity [0..1].</summary>
        public void Burst(Vector3 point, Vector3 outward, float radius, float intensity, bool collapse)
        {
            if (!isActiveAndEnabled || intensity <= 0) return;
            float now = Time.time;
            if (now < (collapse ? nextFall : nextStrike)) return;
            if (collapse) nextFall = now + .081f;
            else nextStrike = now + .047f;
            WarmUp();
            radius = Mathf.Clamp(radius, 1.1f, 22f);
            intensity = Mathf.Clamp01(intensity);
            PlayAudio(point, radius, intensity, collapse, now);
            if (particleDensity <= 0) return;

            var sun = RenderSettings.sun;
            var sunDir = sun ? -sun.transform.forward : DefaultSun;
            float exposure = sun ? Mathf.Clamp(.4f + .49f*sun.intensity,.31f,1.35f) : 1f;
            lightBlock.SetVector(SunVector, new Vector4(sunDir.x,sunDir.y,sunDir.z,exposure));
            dustRenderer.SetPropertyBlock(lightBlock);
            chipRenderer.SetPropertyBlock(lightBlock);
            if (!dust.isPlaying) dust.Play(false);
            if (!sparks.isPlaying) sparks.Play(false);
            if (!chips.isPlaying) chips.Play(false);

            Vector3 n = outward.sqrMagnitude > 1e-5f ? outward.normalized : Vector3.up;
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) > .86f ? Vector3.forward : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(n, u);
            float amount = particleDensity * Mathf.Lerp(.36f,1f,intensity) * (collapse ? .24f : 1f);
            float extent = radius * (collapse ? .56f : 1f);
            float energy = Mathf.Lerp(.45f,1f,intensity) * (collapse ? .66f : 1);
            float size = Mathf.Clamp(Mathf.Sqrt(extent/8),.5f,1.4f);
            int fans = collapse ? 2 : 5;
            float start = Pick(0,6.283f);
            int clouds = Mathf.RoundToInt(35*amount);
            int filings = Mathf.RoundToInt(57*amount*(collapse ? .45f : 1));
            int fragments = Mathf.RoundToInt(52*amount);
            for (int i=0; i<clouds+filings+fragments; i++)
            {
                bool cloud = i < clouds;
                bool spark = !cloud && i < clouds + filings;
                float a = start + (i % fans)*6.2831853f/fans + (cloud ? Pick(-.72f,.72f) : Pick(-.21f,.21f));
                var radial = u*Mathf.Cos(a) + v*Mathf.Sin(a);
                var pos = point + extent*(radial*Pick(cloud ? .12f : .48f,.89f) + n*Pick(.018f,.11f));
                float h = Vector3.Dot(pos - transform.position, transform.up);
                if (h < .16f) pos += transform.up*(.16f-h);
                var p = new ParticleSystem.EmitParams { position = pos };
                if (cloud)
                {
                    float tint = Pick(.46f,.74f);
                    p.startColor = new Color(tint,tint*.963f,tint*.91f,Pick(.32f,.67f));
                    p.velocity = (radial*Pick(3f,10f) + n*Pick(.3f,5f))*energy + Vector3.up*Pick(.6f,2.6f);
                    p.startSize = Pick(4.4f,10.5f)*size;
                    p.startLifetime = Pick(2.3f,5.4f)*(collapse ? .76f : 1);
                    p.rotation = Pick(-180,180);
                    p.angularVelocity = Pick(-21,21);
                    dust.Emit(p,1);
                }
                else if (spark)
                {
                    p.velocity = (radial*Pick(7f,24f) + n*Pick(1,9))*energy + Vector3.up*Pick(0,3);
                    p.startSize = Pick(.068f,.18f)*size;
                    p.startLifetime = Pick(.16f,.72f);
                    p.startColor = new Color(1,Pick(.45f,.81f),Pick(.1f,.26f),Pick(.73f,1));
                    sparks.Emit(p,1);
                }
                else
                {
                    float tint = Pick(.21f,.59f);
                    p.startColor = new Color(tint,tint*.95f,tint*.9f);
                    p.velocity = (radial*Pick(2f,15f) + n*Pick(-1f,8f))*energy + Vector3.up*Pick(.6f,4);
                    p.startSize = Pick(.12f,.69f)*size;
                    p.startLifetime = Pick(3.7f,6.4f);
                    p.rotation3D = new Vector3(Pick(-180,180),Pick(-180,180),Pick(-180,180));
                    p.angularVelocity3D = new Vector3(Pick(-540,540),Pick(-270,270),Pick(-460,460));
                    chips.Emit(p,1);
                }
            }
            CancelInvoke(nameof(Rest));
            Invoke(nameof(Rest),6.7f);
        }

        void Rest()
        {
            if (!dust) return;
            dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            chips.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void ClearFx()
        {
            CancelInvoke(nameof(Rest));
            Rest();
            if (voices != null) foreach (var v in voices) if (v) v.Stop();
            voiceIndex = 0;
            state = 0x5ab6a1cfu;
            nextFall = nextStrike = nextCrushSound = nextShearSound = 0;
        }

        void OnDisable() => ClearFx();
    }
}
