using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Modular alpine lighting, sky, atmospheric-perspective, and airborne diamond-dust controller.
    /// Establishes the primary "Clear Cold Alpine Morning" reference condition via shared global
    /// shader uniforms so future dynamic weather, sunrise/sunset, cloud-inversion, snowfall, and
    /// night states can transition seamlessly across every shader in the world.
    /// </summary>
    public sealed class AlpineAtmosphere
    {
        public readonly struct Profile
        {
            public readonly Vector3 sunRadiance;
            public readonly float cloudCoverage;
            public readonly Vector3 skyZenith;
            public readonly float mistScale;
            public readonly Vector3 skyMid;
            public readonly float rayleighScale;
            public readonly Vector3 horizonCool;
            public readonly float mistReferenceY;
            public readonly Vector3 horizonWarm;
            public readonly float mistScaleHeight;
            public readonly Vector2 windDir;
            public readonly float windSpeed;

            public Profile(
                Vector3 sunRadiance, float cloudCoverage,
                Vector3 skyZenith, float mistScale,
                Vector3 skyMid, float rayleighScale,
                Vector3 horizonCool, float mistReferenceY,
                Vector3 horizonWarm, float mistScaleHeight,
                Vector2 windDir, float windSpeed)
            {
                this.sunRadiance = sunRadiance;
                this.cloudCoverage = cloudCoverage;
                this.skyZenith = skyZenith;
                this.mistScale = mistScale;
                this.skyMid = skyMid;
                this.rayleighScale = rayleighScale;
                this.horizonCool = horizonCool;
                this.mistReferenceY = mistReferenceY;
                this.horizonWarm = horizonWarm;
                this.mistScaleHeight = mistScaleHeight;
                this.windDir = windDir;
                this.windSpeed = windSpeed;
            }

            public static Profile Lerp(in Profile a, in Profile b, float t)
            {
                t = Mathf.Clamp01(t);
                return new Profile(
                    Vector3.Lerp(a.sunRadiance, b.sunRadiance, t), Mathf.Lerp(a.cloudCoverage, b.cloudCoverage, t),
                    Vector3.Lerp(a.skyZenith, b.skyZenith, t), Mathf.Lerp(a.mistScale, b.mistScale, t),
                    Vector3.Lerp(a.skyMid, b.skyMid, t), Mathf.Lerp(a.rayleighScale, b.rayleighScale, t),
                    Vector3.Lerp(a.horizonCool, b.horizonCool, t), Mathf.Lerp(a.mistReferenceY, b.mistReferenceY, t),
                    Vector3.Lerp(a.horizonWarm, b.horizonWarm, t), Mathf.Lerp(a.mistScaleHeight, b.mistScaleHeight, t),
                    Vector2.Lerp(a.windDir, b.windDir, t).normalized, Mathf.Lerp(a.windSpeed, b.windSpeed, t));
            }
        }

        public static readonly Profile ClearColdMorning = new(
            sunRadiance: new Vector3(2.26f, 2.10f, 1.86f), cloudCoverage: 0.38f,
            skyZenith:   new Vector3(0.020f, 0.085f, 0.335f), mistScale: 1.00f,
            skyMid:      new Vector3(0.068f, 0.238f, 0.600f), rayleighScale: 1.00f,
            horizonCool: new Vector3(0.365f, 0.555f, 0.805f), mistReferenceY: -660f,
            horizonWarm: new Vector3(0.840f, 0.745f, 0.615f), mistScaleHeight: 260f,
            windDir:     new Vector2(0.84f, 0.54f), windSpeed: 1.0f);

        static readonly int SunTintId      = Shader.PropertyToID("_AlpineSunTint");
        static readonly int SkyZenithId    = Shader.PropertyToID("_AlpineSkyZenith");
        static readonly int SkyMidId       = Shader.PropertyToID("_AlpineSkyMid");
        static readonly int HorizonCoolId  = Shader.PropertyToID("_AlpineHorizonCool");
        static readonly int HorizonWarmId  = Shader.PropertyToID("_AlpineHorizonWarm");
        static readonly int WindParamsId   = Shader.PropertyToID("_AlpineWindParams");

        readonly Transform anchor;
        readonly ParticleSystem dust;
        ParticleSystem.EmissionModule emission;
        ParticleSystem.VelocityOverLifetimeModule vel;
        ParticleSystem.MinMaxCurve velXCurve, velZCurve;
        float lastRate = -1f;

        /// <summary>
        /// Applies any atmospheric lighting/weather profile globally across all Backcountry shaders.
        /// </summary>
        public static void ApplyProfile(in Profile p)
        {
            Shader.SetGlobalVector(SunTintId,     new Vector4(p.sunRadiance.x, p.sunRadiance.y, p.sunRadiance.z, p.cloudCoverage));
            Shader.SetGlobalVector(SkyZenithId,   new Vector4(p.skyZenith.x, p.skyZenith.y, p.skyZenith.z, p.mistScale));
            Shader.SetGlobalVector(SkyMidId,      new Vector4(p.skyMid.x, p.skyMid.y, p.skyMid.z, p.rayleighScale));
            Shader.SetGlobalVector(HorizonCoolId, new Vector4(p.horizonCool.x, p.horizonCool.y, p.horizonCool.z, p.mistReferenceY));
            Shader.SetGlobalVector(HorizonWarmId, new Vector4(p.horizonWarm.x, p.horizonWarm.y, p.horizonWarm.z, p.mistScaleHeight));
            Shader.SetGlobalVector(WindParamsId,  new Vector4(p.windDir.x, p.windDir.y, p.windSpeed, 0f));
        }

        /// <summary>
        /// Applies the reference Clear Cold Alpine Morning atmospheric profile globally.
        /// </summary>
        public static void ApplyClearMorningProfile() => ApplyProfile(ClearColdMorning);

        public AlpineAtmosphere(Transform parent, Material sprayMat)
        {
            ApplyClearMorningProfile();

            var go = new GameObject("Alpine Diamond Dust");
            anchor = go.transform;
            anchor.SetParent(parent, false);

            dust = go.AddComponent<ParticleSystem>();
            dust.Stop();
            var main = dust.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.4f, 5.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.gravityModifier = 0.012f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.96f, 0.98f, 1.00f, 0.24f),
                new Color(1.00f, 0.99f, 0.95f, 0.36f));

            var texAnim = dust.textureSheetAnimation;
            texAnim.enabled = true;
            texAnim.mode = ParticleSystemAnimationMode.Grid;
            texAnim.numTilesX = 4;
            texAnim.numTilesY = 4;
            texAnim.animation = ParticleSystemAnimationType.SingleRow;
            texAnim.rowMode = ParticleSystemAnimationRowMode.Custom;
            texAnim.rowIndex = 3;
            texAnim.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            texAnim.startFrame = new ParticleSystem.MinMaxCurve(0f, 1f);

            emission = dust.emission;
            emission.enabled = true;
            emission.rateOverTime = 16f;

            var shape = dust.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(28f, 10f, 28f);

            vel = dust.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            velXCurve = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            velZCurve = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            vel.x = velXCurve;
            vel.y = new ParticleSystem.MinMaxCurve(-0.16f, 0.08f);
            vel.z = velZCurve;

            var col = dust.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.97f, 0.99f, 1f), 0f), new GradientColorKey(new Color(1f, 0.99f, 0.96f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.25f), new GradientAlphaKey(0.65f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var rend = dust.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = sprayMat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            dust.Play();
        }

        public void Update(Camera cam, float speed, float atmosIntensity)
        {
            if (cam == null) return;
            anchor.position = cam.transform.position + cam.transform.forward * 11f + Vector3.up * 2.0f;
            float active = Mathf.Clamp(atmosIntensity, 0f, 1.25f);
            float rate = active < 0.05f ? 0f : (14f + Mathf.Clamp01(speed / 26f) * 18f) * active;
            if (Mathf.Abs(rate - lastRate) > 0.5f)
            {
                lastRate = rate;
                emission.rateOverTime = rate;
            }
            if (rate > 0f)
            {
                float gust = 0.85f + 0.40f * Mathf.Sin(Time.time * 0.38f);
                velXCurve.constantMin = 0.55f * gust;
                velXCurve.constantMax = 1.15f * gust;
                velZCurve.constantMin = 0.35f * gust;
                velZCurve.constantMax = 0.75f * gust;
                vel.x = velXCurve;
                vel.z = velZCurve;
            }
        }
    }
}
