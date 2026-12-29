using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // Ballistic chips and slower suspended powder share a fixed particle pool.
    sealed class SnowSpray
    {
        readonly ParticleSystem flakes;
        float remainder;
        float drift;

        public SnowSpray(Transform root, Material material)
        {
            var obj = new GameObject("Edge spray");
            obj.transform.SetParent(root, false);
            flakes = obj.AddComponent<ParticleSystem>();
            flakes.Stop();
            var main = flakes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 420;
            main.gravityModifier = .64f;
            main.startColor = new Color(.96f, .98f, 1f, 0.90f);

            var emission = flakes.emission;
            emission.enabled = false;
            var shape = flakes.shape;
            shape.enabled = false;

            var sizeOverLife = flakes.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.42f), new Keyframe(0.32f, 1.25f), new Keyframe(1f, 1.75f)));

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

        public void Update(SkiMotor m, SkierView skier, Snowfield field, SnowFeedback f, float density, float dt)
        {
            if (density <= 0) return;
            if (f.shed || f.hit.Kind == ObstacleKind.TreeTrunk && f.impact > .12f)
            {
                Vector3 branch = f.shed ? f.tree : f.hit.ResolvedPosition - f.hit.Normal * .65f;
                branch.y = field.Height(branch.x, branch.z) + 3.4f;
                for (int i = 0; i < 16 * density; i++)
                    Puff(branch + Random.insideUnitSphere * .72f, Random.insideUnitSphere + f.wind * .3f - Vector3.up,
                        Random.Range(.06f, .34f), Random.Range(.52f, .93f), .48f);
            }

            if (f.wind.sqrMagnitude > 7 && f.surface != Surface.Ice)
            {
                drift += dt * density * (f.wind.magnitude - 2) * 4;
                while (drift >= 1)
                {
                    drift--;
                    Vector3 point = m.Position + Random.insideUnitSphere * 13;
                    point.y = field.Height(point.x, point.z) + .16f;
                    Puff(point, f.wind * .82f + Vector3.up * .9f, Random.Range(.3f, .75f), .53f, .16f);
                }
            }

            bool walking = m.Mode == TraversalMode.OnFoot;
            if (walking && f.step >= 0)
                Puff(skier.Contact(f.step), Vector3.up * .68f + f.wind * .16f, .14f, .28f, .48f);
            if (walking || !m.Grounded && !f.takeoff) return;
            float pace = Mathf.Clamp01(m.Speed / 16);
            float cut = Mathf.Clamp01(.44f * Mathf.Abs(m.Edge) + f.skid + f.chatter * .16f);
            float loose = Mathf.Clamp01(f.depth * 28);
            float rate = pace * (10 + 62 * loose + 158 * cut) * Mathf.Clamp01(m.Load);
            if (m.Mode == TraversalMode.SkiTouring) rate *= .32f;
            float burst = f.landing * 26 + f.impact * 18 + (f.takeoff ? 5 : 0);
            remainder += (dt * rate + burst) * density * f.snow.spray;
            while (remainder >= 1)
            {
                remainder--;
                int ski = Random.value < m.LeftPressure ? 0 : 1;
                Vector3 forward = skier.Forward(ski);
                Vector3 across = Vector3.Cross(Vector3.up, forward).normalized;
                float side = Mathf.Abs(m.Slip) > .65f ? Mathf.Sign(m.Slip) :
                    Mathf.Abs(m.Edge) > .15f ? -Mathf.Sign(m.Edge) : ski == 0 ? -1 : 1;
                bool bowWave = loose > .48f && Random.value < .28f;
                Vector3 p = skier.Contact(ski) + forward * (bowWave ? Random.Range(.48f, .8f) : Random.Range(-.68f, .4f));
                p.y = field.Height(p.x, p.z) + .045f;
                bool grain = f.surface == Surface.Ice || Random.value > .32f + loose * .4f;
                float lift = .48f + cut + f.landing + f.impact;
                Vector3 fan = across * side * Random.Range(.38f, 2.8f) + Vector3.up * Random.Range(.7f, 1.68f);
                Vector3 v = m.Velocity * (grain ? .35f : .14f) + fan * lift + f.wind * (grain ? .08f : .32f);
                if (bowWave) v = v * .52f + m.Velocity * .52f;
                float size = grain ? Random.Range(.024f, .082f) : Random.Range(.16f, .37f) * (1 + loose * .92f);
                float life = grain ? Random.Range(.18f, .46f) : Random.Range(.34f, .54f) + loose * .31f;
                Puff(p, v, size, life, grain ? .84f : .54f);
            }
        }

        void Puff(Vector3 p, Vector3 v, float size, float life, float alpha)
        {
            flakes.Emit(new ParticleSystem.EmitParams {
                position = p, velocity = v, startSize = size, startLifetime = life,
                rotation = Random.Range(0f, 360f), startColor = new Color(.96f, .98f, 1, alpha)
            }, 1);
        }

        public void Clear()
        {
            remainder = drift = 0;
            flakes.Clear();
        }
    }
}
