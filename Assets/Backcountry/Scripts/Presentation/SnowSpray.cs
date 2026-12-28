using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Physically responsive snow spray & powder plumes driven by edge load, lateral slip,
    /// braking, landing compression and snow surface type (billowing powder puffs vs crisp ice spray).
    /// </summary>
    sealed class SnowSpray
    {
        readonly ParticleSystem flakes;
        float remainder;
        float lastCompression;

        public SnowSpray(Transform root, Material material)
        {
            var obj = new GameObject("Edge spray");
            obj.transform.SetParent(root, false);
            flakes = obj.AddComponent<ParticleSystem>();
            flakes.Stop();
            var main = flakes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 320;
            main.gravityModifier = 0.72f;
            main.startColor = new Color(.94f, .96f, 1f, 0.85f);

            var emission = flakes.emission;
            emission.enabled = false;
            var shape = flakes.shape;
            shape.enabled = false;

            // Smooth size expansion & alpha fade so spray reads as billowing snow mist rather than harsh dots
            var sizeOverLife = flakes.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.35f, 1.15f), new Keyframe(1f, 1.85f)));

            var colOverLife = flakes.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(.88f, .92f, .98f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.14f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = flakes.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            flakes.Play();
        }

        public void Update(SkiMotor m, Vector3 p, float dt)
        {
            if (!m.Grounded || m.Mode == TraversalMode.OnFoot)
            {
                lastCompression = m.Compression;
                return;
            }

            // Landing snow burst on touchdown impact
            if (m.Compression > lastCompression + 0.12f)
            {
                int burst = Mathf.Clamp(Mathf.RoundToInt(m.Compression * 26f), 6, 24);
                float puffScale = m.Surface == Surface.Powder ? 1.55f : 1.0f;
                for (int i = 0; i < burst; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 outDir = new Vector3(Mathf.Cos(a), Random.Range(0.25f, 0.9f), Mathf.Sin(a));
                    flakes.Emit(new ParticleSystem.EmitParams {
                        position = p + new Vector3(outDir.x * 0.35f, 0.12f, outDir.z * 0.45f),
                        velocity = m.Velocity * 0.35f + outDir * Random.Range(1.2f, 3.8f),
                        startLifetime = Random.Range(0.30f, 0.72f),
                        startSize = Random.Range(0.22f, 0.56f) * puffScale,
                        startColor = new Color(.94f, .96f, 1f, 0.78f)
                    }, 1);
                }
            }
            lastCompression = m.Compression;

            if (m.Mode == TraversalMode.SkiTouring || m.Speed < 1.5f) return;

            float softness = m.Surface == Surface.Powder ? 1.85f : m.Surface == Surface.Ice ? .38f : 1.0f;
            float cut = Mathf.Abs(m.Slip) * 1.15f + m.Brake * 3.2f + Mathf.Abs(m.Edge) * .7f + m.Compression * 2.5f;
            remainder += dt * Mathf.Min(320f, softness * cut * m.Speed * Mathf.Clamp01(m.Load) * 4.5f);

            while (remainder >= 1f)
            {
                remainder--;
                // Emit preferentially from the loaded outside ski edge & tail!
                float side = Random.value < m.LeftPressure ? -1f : 1f;
                float sprayOut = m.Edge != 0f ? -Mathf.Sign(m.Edge) : side;
                float life = Random.Range(0.22f, m.Surface == Surface.Powder ? 0.78f : 0.48f);
                float size = Random.Range(0.14f, m.Surface == Surface.Powder ? 0.62f : 0.34f) * softness;
                Vector3 localPos = new Vector3(0.20f * side, 0.10f, Random.Range(-0.75f, 0.15f));
                Vector3 localVel = new Vector3(
                    sprayOut * Random.Range(0.8f, 3.4f) + Random.Range(-0.4f, 0.4f),
                    Random.Range(0.6f, m.Surface == Surface.Powder ? 2.6f : 1.6f),
                    Random.Range(-2.4f, -0.4f));

                flakes.Emit(new ParticleSystem.EmitParams {
                    position = p + m.Rotation * localPos,
                    velocity = m.Velocity * 0.42f + m.Rotation * localVel,
                    startLifetime = life,
                    startSize = size,
                    startColor = m.Surface == Surface.Ice
                        ? new Color(.86f, .93f, 1f, 0.55f)
                        : new Color(.96f, .98f, 1f, m.Surface == Surface.Powder ? 0.85f : 0.68f)
                }, 1);
            }
        }

        public void Dispose() { }
        public void Clear() => flakes.Clear();
    }
}
