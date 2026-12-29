using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Lush, sunlit billowing powder plumes & carving rooster-tail spray (inspired by Steep & Riders Republic)
    /// driven by edge load, lateral slip, braking, landing compression and snow surface type.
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
            main.maxParticles = 420;
            main.gravityModifier = 0.58f;
            main.startColor = new Color(.96f, .98f, 1f, 0.90f);

            var emission = flakes.emission;
            emission.enabled = false;
            var shape = flakes.shape;
            shape.enabled = false;

            var sizeOverLife = flakes.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.42f), new Keyframe(0.32f, 1.25f), new Keyframe(1f, 2.20f)));

            var colOverLife = flakes.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(.88f, .93f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.12f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = flakes.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            flakes.Play();
        }

        public void Update(SkiMotor m, Vector3 p, float dt)
        {
            if (!m.Grounded || m.Mode == TraversalMode.OnFoot || m.Surface == Surface.Rock)
            {
                lastCompression = m.Compression;
                return;
            }

            // Dramatic powder cloud burst on landing touchdown
            if (m.Compression > lastCompression + 0.10f)
            {
                int burst = Mathf.Clamp(Mathf.RoundToInt(m.Compression * 34f), 10, 32);
                float puffScale = m.Surface == Surface.Powder ? 1.75f : 1.15f;
                for (int i = 0; i < burst; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 outDir = new Vector3(Mathf.Cos(a), Random.Range(0.28f, 1.05f), Mathf.Sin(a));
                    flakes.Emit(new ParticleSystem.EmitParams {
                        position = p + new Vector3(outDir.x * 0.40f, 0.14f, outDir.z * 0.50f),
                        velocity = m.Velocity * 0.40f + outDir * Random.Range(1.5f, 4.4f),
                        startLifetime = Random.Range(0.38f, 0.92f),
                        startSize = Random.Range(0.34f, 0.85f) * puffScale,
                        startColor = new Color(.96f, .98f, 1f, 0.88f)
                    }, 1);
                }
            }
            lastCompression = m.Compression;

            if (m.Mode == TraversalMode.SkiTouring || m.Speed < 3.6f) return;

            float effSpeed = Mathf.Max(0f, m.Speed - 3.0f);
            float softness = m.Surface == Surface.Powder ? 1.85f : m.Surface == Surface.Ice ? .55f : 1.35f;
            float hockey = Mathf.Abs(m.HockeyStop);
            float cut = Mathf.Abs(m.Slip) * 1.45f + m.Brake * 3.2f + hockey * 5.2f + Mathf.Abs(m.Edge) * 1.30f + m.Compression * 2.6f;
            remainder += dt * Mathf.Min(380f, softness * cut * effSpeed * Mathf.Clamp01(m.Load) * 6.8f);

            while (remainder >= 1f)
            {
                remainder--;
                float side = Random.value < m.LeftPressure ? -1f : 1f;
                float sprayOut = hockey > 0.15f
                    ? -Mathf.Sign(m.HockeyStop)
                    : (m.Edge != 0f ? -Mathf.Sign(m.Edge) : side);
                float life = Random.Range(0.28f, m.Surface == Surface.Powder ? 0.85f : 0.62f) * (1f + hockey * 0.25f);
                float size = Random.Range(0.24f, m.Surface == Surface.Powder ? 0.88f : 0.56f) * softness * (1f + hockey * 0.22f);
                // Separate fast grains from the slower cloud at the ski edge.
                bool grain = Random.value < 0.30f;
                if (grain) size *= 0.18f;
                Vector3 localPos = new Vector3(0.20f * side, 0.12f, Random.Range(-0.92f, 0.25f));
                Vector3 localVel = new Vector3(
                    sprayOut * Random.Range(1.8f, 5.2f + hockey * 2.4f) + Random.Range(-0.55f, 0.55f),
                    Random.Range(0.8f + hockey * 0.5f, m.Surface == Surface.Powder ? 2.9f : 2.2f),
                    Random.Range(-3.4f, -0.6f));

                flakes.Emit(new ParticleSystem.EmitParams {
                    position = p + m.Rotation * localPos,
                    velocity = m.Velocity * 0.40f + m.Rotation * localVel * (grain ? 1.48f : 1f),
                    startLifetime = life,
                    startSize = size,
                    startColor = m.Surface == Surface.Ice
                        ? new Color(.88f, .94f, 1f, 0.65f)
                        : new Color(.98f, .99f, 1f, m.Surface == Surface.Powder ? 0.82f : 0.72f)
                }, 1);
            }
        }

        public void Dispose() { }
        public void Clear() => flakes.Clear();
    }
}
