using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Living winter morning alpine atmosphere: delicate sunlit airborne diamond-dust crystals
    /// and wind-blown spindrift wisps drifting gently across the mountain even when standing still,
    /// enhancing peripheral sensation of speed during fast first-person descents.
    /// </summary>
    sealed class AlpineAtmosphere
    {
        readonly Transform anchor;
        readonly ParticleSystem dust;
        ParticleSystem.EmissionModule emission;
        ParticleSystem.VelocityOverLifetimeModule vel;
        ParticleSystem.MinMaxCurve velXCurve;
        float lastRate = -1f;

        public AlpineAtmosphere(Transform parent, Material sprayMat)
        {
            var go = new GameObject("Alpine Diamond Dust");
            anchor = go.transform;
            anchor.SetParent(parent, false);

            dust = go.AddComponent<ParticleSystem>();
            dust.Stop();
            var main = dust.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 180;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.0f, 5.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.028f, 0.068f);
            main.gravityModifier = 0.015f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.98f, 1.0f, 0.42f),
                new Color(1.0f, 0.95f, 0.85f, 0.62f));

            emission = dust.emission;
            emission.enabled = true;
            emission.rateOverTime = 28f;

            var shape = dust.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(26f, 10f, 26f);

            vel = dust.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            velXCurve = new ParticleSystem.MinMaxCurve(0.75f, 1.55f);
            vel.x = velXCurve;
            vel.y = new ParticleSystem.MinMaxCurve(-0.22f, 0.12f);
            vel.z = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);

            var col = dust.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.96f, 0.88f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.25f), new GradientAlphaKey(0.75f, 0.75f), new GradientAlphaKey(0f, 1f) });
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
            anchor.position = cam.transform.position + cam.transform.forward * 9f + Vector3.up * 2.2f;
            float active = Mathf.Clamp(atmosIntensity, 0f, 1.25f);
            float rate = active < 0.05f ? 0f : (24f + Mathf.Clamp01(speed / 24f) * 32f) * active;
            if (Mathf.Abs(rate - lastRate) > 0.5f)
            {
                lastRate = rate;
                emission.rateOverTime = rate;
            }
            if (rate > 0f)
            {
                float gust = 0.85f + 0.45f * Mathf.Sin(Time.time * 0.42f);
                velXCurve.constantMin = 0.65f * gust;
                velXCurve.constantMax = 1.50f * gust;
                vel.x = velXCurve;
            }
        }
    }
}
