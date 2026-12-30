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
        float breathTime;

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

        public void Update(in SkierPoseState pose, SkiContact[] contacts, float impact, float density, float dt)
        {
            if (!pose.Grounded || pose.Mode != TraversalMode.AlpineSkiing || pose.Surface == Surface.Rock) return;
            float skid = Mathf.Clamp01(Mathf.Abs(pose.Slip) / 4f + pose.Brake + Mathf.Abs(pose.HockeyStop));
            float edge = Mathf.Abs(pose.Edge) * Mathf.Clamp01(pose.Load);
            float speed = Mathf.InverseLerp(1.8f, 19f, pose.Speed);
            float powder = (contacts[0].Surface == Surface.Powder ? .5f : 0f)
                + (contacts[1].Surface == Surface.Powder ? .5f : 0f);
            float rate = speed * (24f + 145f * edge + 210f * skid + 180f * powder);
            remainder += density * (dt * Mathf.Min(350f, rate) + impact * 36f);
            int count = Mathf.Min(64, (int)remainder);
            remainder -= (int)remainder;
            for (int i = 0; i < count; i++)
            {
                int index = Random.value < contacts[0].Pressure ? 0 : 1;
                ref readonly var ski = ref contacts[index];
                if (ski.Surface == Surface.Rock) continue;
                bool soft = ski.Surface == Surface.Powder;
                bool grain = Random.value < .62f;
                float side = index == 0 ? -1f : 1f;
                float along = pose.Switch ? -1f : 1f;
                float lift = .6f + edge + skid + 1.8f * impact + (soft ? 1.1f : 0);
                float z = grain ? Random.Range(.61f, .89f) : Random.Range(-.72f, .45f);
                float outward = side * Random.Range(.55f, 2.6f) - Mathf.Clamp(pose.Slip, -3f, 3f) * .48f;
                float size = grain ? Random.Range(.024f, .075f) : Random.Range(.14f, .39f);
                flakes.Emit(new ParticleSystem.EmitParams {
                    position = ski.Point + ski.Forward * (along * z) + ski.Up * .035f + ski.Right * (side * .045f),
                    velocity = pose.Velocity * (grain ? .98f : .36f) + ski.Right * outward
                        + ski.Up * (lift * Random.Range(.65f, grain ? 1.95f : 1f)),
                    startLifetime = grain ? Random.Range(.12f, .28f) : Random.Range(.28f, .62f),
                    startSize = size * (soft ? 1.55f : ski.Surface == Surface.Ice ? .6f : 1f),
                    startColor = grain && Random.value < .48f
                        ? new Color(.84f, .90f, .96f, .80f) : new Color(.97f, .985f, 1f, .82f)
                }, 1);
            }
        }

        public void Breath(Camera camera, float speed, float dt)
        {
            if (speed > .45f) { breathTime = 0f; return; }
            breathTime += dt;
            if (breathTime < 4.4f) return;
            breathTime = 0f;
            var head = camera.transform;
            flakes.Emit(new ParticleSystem.EmitParams {
                position = head.position + head.forward * .26f - Vector3.up * .17f,
                velocity = head.forward * .42f + Vector3.right * .23f + Vector3.up * .08f,
                startLifetime = .72f, startSize = .17f, startColor = new Color(.93f, .96f, 1f, .18f)
            }, 1);
        }

        public void Dispose() { }
        public void Clear() { flakes.Clear(); remainder = breathTime = 0f; }
    }
}
