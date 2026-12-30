using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // Shared sky, lighting, height fog and wind-driven precipitation.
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

        public static readonly (string name, Profile light, float snowfall)[] Conditions = {
            ("Clear", ClearColdMorning, 0f),
            ("Overcast", new Profile(
                new(.46f,.48f,.52f), .87f, new(.23f,.29f,.40f), 2.8f,
                new(.39f,.46f,.56f), 3f, new(.60f,.68f,.79f), -360f,
                new(.86f,.85f,.80f), 520f, new(.84f,.54f), 2f), 0f),
            ("Fog", new Profile(
                new(.17f,.18f,.21f), .97f, new(.43f,.51f,.59f), 54f,
                new(.55f,.63f,.71f), 6f, new(.65f,.73f,.80f), 240f,
                new(.85f,.86f,.85f), 1350f, new(.84f,.54f), .48f), 0f),
            ("Snowfall", new Profile(
                new(.24f,.26f,.31f), 1f, new(.18f,.23f,.33f), 23f,
                new(.35f,.43f,.55f), 5f, new(.54f,.63f,.76f), 110f,
                new(.74f,.78f,.83f), 1400f, new(.84f,.54f), 3.6f), 1f),
            ("Alpenglow", new Profile(
                new(2.45f,1.29f,.73f), .46f, new(.048f,.052f,.19f), 3.5f,
                new(.27f,.22f,.40f), 1.7f, new(.71f,.43f,.49f), -540f,
                new(1.55f,.68f,.30f), 370f, new(.84f,.54f), .75f), 0f)
        };

        Profile current;
        float snowfall;
        int previous = -1;
        float transition;
        Profile start;
        float startSnow;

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
        readonly ParticleSystem drift, shed;
        readonly ParticleSystem.Particle[] flakes = new ParticleSystem.Particle[96];
        readonly System.Random random = new(714);
        Vector2 cloudOffset;
        float driftBudget, nextShed, shelter;
        public Vector3 Wind { get; private set; }
        public float WindSpeed => Wind.magnitude;

        public static Vector2 WindAt(in Profile profile, float time, float canopy)
        {
            float wave = Mathf.Sin(.49f * time + .85f * Mathf.Sin(.23f * time)) + .28f * Mathf.Sin(1.13f * time);
            float gust = Mathf.SmoothStep(0f, 1f, (wave - .22f) * 1.25f);
            float veer = .42f * Mathf.Sin(.29f * time) + .15f * Mathf.Sin(.87f * time);
            Vector2 dir = profile.windDir;
            dir = (dir + new Vector2(-dir.y, dir.x) * veer).normalized;
            float speed = profile.windSpeed * (.85f + .25f * Mathf.Sin(1.7f * time)) + 6f * Mathf.Sqrt(profile.windSpeed) * gust;
            return dir * speed * ShelterFactor(canopy);
        }

        static float ShelterFactor(float canopy) => Mathf.Lerp(1f, .48f, canopy);

        float lastRate = -1f;

        /// <summary>
        /// Applies any atmospheric lighting/weather profile globally across all Backcountry shaders.
        /// </summary>
        public static void ApplyProfile(in Profile p) => ApplyProfile(p, p.windDir * p.windSpeed, 0f);

        static void ApplyProfile(in Profile p, Vector2 flow, float squall)
        {
            Shader.SetGlobalVector(SunTintId,     new Vector4(p.sunRadiance.x, p.sunRadiance.y, p.sunRadiance.z, p.cloudCoverage));
            Shader.SetGlobalVector(SkyZenithId,   new Vector4(p.skyZenith.x, p.skyZenith.y, p.skyZenith.z, p.mistScale * (1f + .48f * squall)));
            Shader.SetGlobalVector(SkyMidId,      new Vector4(p.skyMid.x, p.skyMid.y, p.skyMid.z, p.rayleighScale));
            Shader.SetGlobalVector(HorizonCoolId, new Vector4(p.horizonCool.x, p.horizonCool.y, p.horizonCool.z, p.mistReferenceY));
            Shader.SetGlobalVector(HorizonWarmId, new Vector4(p.horizonWarm.x, p.horizonWarm.y, p.horizonWarm.z, p.mistScaleHeight));
            Shader.SetGlobalVector(WindParamsId,  new Vector4(flow.normalized.x, flow.normalized.y, flow.magnitude, squall));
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
            main.maxParticles = 2400;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.1f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.gravityModifier = 0.012f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.96f, 0.98f, 1.00f, 0.24f),
                new Color(1.00f, 0.99f, 0.95f, 0.36f));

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
            var col = dust.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.97f, 0.99f, 1f), 0f), new GradientColorKey(new Color(1f, 0.99f, 0.96f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.25f), new GradientAlphaKey(0.65f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var rend = dust.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = sprayMat;
            var block = new MaterialPropertyBlock();
            block.SetFloat("_AirborneFlake", 1f);
            rend.SetPropertyBlock(block);
            rend.maxParticleSize = .022f;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            dust.Play();

            shed = SnowSpray.BuildMistSystem(parent, sprayMat);
            shed.name = "Bough snow";
            drift = SnowSpray.BuildMistSystem(parent, sprayMat);
            drift.name = "Ground spindrift";
            var ground = drift.main;
            ground.maxParticles = flakes.Length;
            ground.gravityModifier = 0f;
            var drag = drift.limitVelocityOverLifetime;
            drag.enabled = false;
        }

        internal void Update(Camera cam, float speed, float atmosIntensity, int weather, Mountain mountain, float canopy)
        {
            if (cam == null) return;
            var target = Conditions[weather];
            if (weather != previous)
            {
                start = current;
                startSnow = snowfall;
                transition = previous < 0 ? 1f : 0f;
                previous = weather;
            }
            transition = Mathf.Min(1f, transition + Time.unscaledDeltaTime * .65f);
            float blend = Mathf.SmoothStep(0f, 1f, transition);
            current = Profile.Lerp(start, target.light, blend);
            snowfall = Mathf.Lerp(startSnow, target.snowfall, blend);
            shelter = Mathf.MoveTowards(shelter, canopy, Time.deltaTime);
            Vector2 flow = WindAt(current, Time.time, 0f);
            Wind = new Vector3(flow.x, 0f, flow.y) * ShelterFactor(shelter);
            float gust = Mathf.InverseLerp(1.5f, 7f, WindSpeed);
            ApplyProfile(current, flow, gust);
            cloudOffset += flow * (.0014f * Time.deltaTime);
            Shader.SetGlobalVector("_AlpineCloudOffset", new Vector4(cloudOffset.x, cloudOffset.y, 0, 0));

            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            Vector3 wind = Wind;
            anchor.position = cam.transform.position + forward * 10f + Vector3.up * (2f + snowfall) - wind * (.65f + .25f * snowfall);
            var main = dust.main;
            main.startSize = new ParticleSystem.MinMaxCurve(.008f + .024f * snowfall, .019f + .066f * snowfall);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.96f,.98f,1f,.24f + .55f * snowfall),
                new Color(1f,.99f,.95f,.36f + .60f * snowfall));
            float active = Mathf.Clamp(atmosIntensity, 0f, 1.25f);
            float rate = active < 0.05f ? 0f : Mathf.Lerp(14f + Mathf.Clamp01(speed / 26f) * 18f, 790f + 30f * Mathf.Min(speed, 28f), snowfall) * active * (1f + .55f * gust);
            if (Mathf.Abs(rate - lastRate) > 0.5f)
            {
                lastRate = rate;
                emission.rateOverTime = rate;
            }
            if (rate > 0f)
            {
                vel.y = new ParticleSystem.MinMaxCurve(-.16f - 2.45f * snowfall, .08f - 1.55f * snowfall);
                vel.x = new ParticleSystem.MinMaxCurve(wind.x * .65f, wind.x * 1.35f);
                vel.z = new ParticleSystem.MinMaxCurve(wind.z * .65f, wind.z * 1.35f);
            }
            BlowSnow(mountain, cam.transform.position, forward, wind, gust, active);
        }

        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        void BlowSnow(Mountain mountain, Vector3 eye, Vector3 forward, Vector3 wind, float gust, float density)
        {
            if (density < .05f) return;
            var crowns = mountain.Forest.NearbyCrowns;
            if (WindSpeed > 2.6f && Time.time >= nextShed && crowns.Count > 0)
            {
                nextShed = Time.time + Range(.45f, 1.4f);
                Vector3 branch = crowns[random.Next(crowns.Count)];
                for (int i = 0; i < 9 * density; i++)
                    shed.Emit(new ParticleSystem.EmitParams {
                        position = branch + new Vector3(Range(-.7f,.7f), Range(-1f,1f), Range(-.7f,.7f)),
                        velocity = wind * Range(.18f,.52f) + Vector3.down * Range(.4f,1.8f),
                        startLifetime = Range(1f,2.2f), startSize = Range(.65f,1.85f)
                    }, 1);
            }

            driftBudget += Time.deltaTime * density * gust * 12f;
            while (driftBudget >= 1f)
            {
                driftBudget--;
                Vector3 origin = eye + forward * Range(6f, 36f) + Vector3.Cross(Vector3.up, forward) * Range(-16f,16f) - wind * .8f;
                for (int i = 0; i < 3; i++)
                    drift.Emit(new ParticleSystem.EmitParams {
                        position = origin + wind * Range(-.23f,.23f),
                        startLifetime = Range(1.1f,2.3f), startSize = Range(1.3f,3.4f),
                        startColor = new Color(.93f,.97f,1f,Range(.16f,.36f))
                    }, 1);
            }
            // Follow the same snow surface as the skis, including across steep rollovers.
            int count = drift.GetParticles(flakes);
            for (int i = 0; i < count; i++)
            {
                ref var flake = ref flakes[i];
                Vector3 p = flake.position;
                float age = 1f - flake.remainingLifetime / flake.startLifetime;
                p.y = mountain.Snow.Height(p.x, p.z) + .08f + .16f * flake.startSize * Mathf.Sin(age * Mathf.PI);
                flake.position = p;
                flake.velocity = wind * (.6f + .12f * flake.startSize);
            }
            if (count > 0) drift.SetParticles(flakes, count);
        }
    }
}
