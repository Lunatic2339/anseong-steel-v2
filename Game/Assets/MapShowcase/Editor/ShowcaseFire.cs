using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.MapShowcase.Editor
{
    /// Big fires for the invasion damage: roaring flames, sparks, and a billowing smoke column that leans with the wind.
    /// Built from particle systems with the built-in legacy particle shaders (no custom shader), saved as one prefab.
    public static class ShowcaseFire
    {
        const string Root = "Assets/MapShowcase";

        static Material Mat(string name, string shader, string tex)
        {
            var tp = Root + "/Textures/" + tex + ".png"; var imp = (TextureImporter)AssetImporter.GetAtPath(tp);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.alphaSource = TextureImporterAlphaSource.FromInput; imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true; imp.maxTextureSize = 1024; imp.textureCompression = TextureImporterCompression.Compressed; imp.SaveAndReimport();
            var mp = Root + "/Materials/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            var sh = Shader.Find(shader); if (sh == null) { Debug.LogWarning("SHOWCASE fire: shader missing " + shader); sh = Shader.Find("Sprites/Default"); }
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); } else m.shader = sh;
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(tp); if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(.5f, .5f, .5f, .5f));
            EditorUtility.SetDirty(m); return m;
        }

        static Gradient Grad(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            g.SetKeys(keys.Select(k => new GradientColorKey(new Color(k.c.r, k.c.g, k.c.b), k.t)).ToArray(), keys.Select(k => new GradientAlphaKey(k.c.a, k.t)).ToArray());
            return g;
        }

        static ParticleSystem Sys(Transform parent, string name, Material mat, int max)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localRotation = Quaternion.Euler(-90, 0, 0);   // cone points up
            var ps = go.AddComponent<ParticleSystem>(); var main = ps.main; main.loop = true; main.prewarm = true; main.duration = 6; main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2); main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var tsa = ps.textureSheetAnimation; tsa.enabled = true; tsa.numTilesX = 2; tsa.numTilesY = 2; tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f); tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.maxParticleSize = 3f;
            return ps;
        }

        static GameObject BuildPrefab()
        {
            var flameMat = Mat("SC_FX_Flame", "Legacy Shaders/Particles/Additive", "SC_FX_Flame");
            var smokeMat = Mat("SC_FX_Smoke", "Legacy Shaders/Particles/Alpha Blended", "SC_FX_Smoke");
            var root = new GameObject("SC_FX_Fire");

            // flames: tall tongues that rise fast, twist and burn out
            var f = Sys(root.transform, "Flames", flameMat, 90); var fm = f.main;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.2f); fm.startSpeed = new ParticleSystem.MinMaxCurve(5f, 11f); fm.startSize = new ParticleSystem.MinMaxCurve(9f, 18f);
            fm.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);   // keep the pointed end up
            var fe = f.emission; fe.rateOverTime = 38; var fs = f.shape; fs.shapeType = ParticleSystemShapeType.Cone; fs.angle = 10; fs.radius = 4.5f;
            var fc = f.colorOverLifetime; fc.enabled = true; fc.color = Grad((0f, new Color(1f, .95f, .65f, 0f)), (.12f, new Color(1f, .82f, .35f, 1f)), (.5f, new Color(1f, .45f, .08f, .9f)), (.8f, new Color(.75f, .16f, .03f, .55f)), (1f, new Color(.2f, .04f, .02f, 0f)));
            var fz = f.sizeOverLifetime; fz.enabled = true; fz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .55f), new Keyframe(.3f, 1f), new Keyframe(1, .35f)));
            var fn = f.noise; fn.enabled = true; fn.strength = 1.6f; fn.frequency = .35f; fn.scrollSpeed = .6f;
            var fr = f.GetComponent<ParticleSystemRenderer>(); fr.sortingFudge = -5;

            // sparks: small bright embers thrown high
            var e = Sys(root.transform, "Embers", flameMat, 80); var em = e.main;
            em.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 5f); em.startSpeed = new ParticleSystem.MinMaxCurve(9f, 18f); em.startSize = new ParticleSystem.MinMaxCurve(.35f, .9f); em.gravityModifier = .15f;
            var ee = e.emission; ee.rateOverTime = 14; var es = e.shape; es.shapeType = ParticleSystemShapeType.Cone; es.angle = 22; es.radius = 3.5f;
            var ec = e.colorOverLifetime; ec.enabled = true; ec.color = Grad((0f, new Color(1f, .8f, .4f, 1f)), (.6f, new Color(1f, .4f, .1f, .9f)), (1f, new Color(.6f, .1f, .02f, 0f)));
            var en = e.noise; en.enabled = true; en.strength = 3f; en.frequency = .25f;

            // smoke: big dark billows that swell as they climb and lean downwind
            var s = Sys(root.transform, "Smoke", smokeMat, 150); var sm = s.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(16f, 24f); sm.startSpeed = new ParticleSystem.MinMaxCurve(6f, 9f); sm.startSize = new ParticleSystem.MinMaxCurve(13f, 20f);
            var se = s.emission; se.rateOverTime = 5.5f; var ss = s.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 7; ss.radius = 4f; ss.position = new Vector3(0, 0, 6f);
            var sc = s.colorOverLifetime; sc.enabled = true; sc.color = Grad((0f, new Color(.30f, .13f, .05f, 0f)), (.06f, new Color(.16f, .10f, .07f, .85f)), (.3f, new Color(.11f, .11f, .11f, .8f)), (.7f, new Color(.22f, .22f, .23f, .5f)), (1f, new Color(.4f, .41f, .42f, 0f)));
            var sz = s.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.25f, 1.3f), new Keyframe(1, 4.2f)));
            var sv = s.velocityOverLifetime; sv.enabled = true; sv.space = ParticleSystemSimulationSpace.World;
            sv.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 6f))); sv.y = new ParticleSystem.MinMaxCurve(0f); sv.z = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 2.2f)));
            var sr = s.rotationOverLifetime; sr.enabled = true; sr.z = new ParticleSystem.MinMaxCurve(-.25f, .25f);
            var sn = s.noise; sn.enabled = true; sn.strength = 2.2f; sn.frequency = .07f; sn.scrollSpeed = .15f;
            s.GetComponent<ParticleSystemRenderer>().sortingFudge = 5;

            var lg = new GameObject("Glow"); lg.transform.SetParent(root.transform, false); lg.transform.localPosition = new Vector3(0, 7, 0);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, .5f, .18f); l.intensity = 2.4f; l.range = 48f; l.shadows = LightShadows.None;

            var pp = Root + "/Prefabs/SC_FX_Fire.prefab"; AssetDatabase.DeleteAsset(pp); var pf = PrefabUtility.SaveAsPrefabAsset(root, pp); Object.DestroyImmediate(root); return pf;
        }

        public static void Apply()
        {
            var pf = BuildPrefab(); var holder = new GameObject("SC_Fires"); var spots = new List<Vector3>();
            // the old small flames and smoke puffs: reuse where they stood, then switch them off
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (ps.transform.IsChildOf(holder.transform)) continue; var n = ps.name;
                if (!(n.StartsWith("Rising industrial flames") || n.StartsWith("Fire aftermath smoke"))) continue;
                var p = ps.transform.position; p.y = 0; ps.gameObject.SetActive(false);
                if (!spots.Exists(q => (q - p).magnitude < 25f)) spots.Add(p);
            }
            Debug.Log("SHOWCASE fire: old effect spots " + spots.Count + " " + string.Join(" ", spots.Select(p => p.ToString("F0"))));
            // extra seats of fire: the burn scar by the steel stock, the collapsed pipe bridge, the damaged warehouse roof, behind the gas cleaning plant
            foreach (var p in new[] { new Vector3(93, 0, 240), new Vector3(268, 0, 471), new Vector3(-150, 20, 190), new Vector3(-150, 0, 590) })
                if (!spots.Exists(q => (q - p).magnitude < 25f)) spots.Add(p);
            int i = 0;
            foreach (var p in spots)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, holder.transform); go.transform.position = p + Vector3.up * 0.5f;
                float k = 0.8f + ((i * 37) % 10) / 10f * 0.7f; go.transform.localScale = Vector3.one * k; i++;   // 0.8x .. 1.5x so no two columns match
            }
            Debug.Log("SHOWCASE fires placed " + i);
        }
    }
}
