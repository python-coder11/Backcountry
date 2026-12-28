using UnityEngine;

namespace Backcountry
{
    sealed class SnowSpray
    {
        readonly ParticleSystem flakes;
        readonly Mesh crystal;
        float remainder;

        public SnowSpray(Transform root, Material material)
        {
            var obj = new GameObject("Edge spray");
            obj.transform.SetParent(root,false);
            flakes = obj.AddComponent<ParticleSystem>();
            flakes.Stop();
            var main = flakes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;
            main.gravityModifier = 1;
            main.startColor = new Color(.86f,.93f,1);
            var emission = flakes.emission;
            emission.enabled = false;
            var shape = flakes.shape;
            shape.enabled = false;
            var renderer = flakes.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            crystal = new Mesh { name = "Snow grain" };
            crystal.vertices = new[] { Vector3.up,Vector3.right,Vector3.forward,new Vector3(-1,-1,-1) };
            crystal.triangles = new[] { 0,2,1, 0,1,3, 0,3,2, 1,2,3 };
            crystal.RecalculateNormals();
            renderer.mesh = crystal;
            flakes.Play();
        }

        public void Update(SkiMotor m, Vector3 p, float dt)
        {
            if (!m.Grounded) return;
            float softness = m.Surface == Surface.Powder ? 1.7f : m.Surface == Surface.Ice ? .32f : 1;
            float cut = Mathf.Abs(m.Slip) + m.Brake * 3 + Mathf.Abs(m.Edge) * .6f + m.Compression * 3;
            remainder += dt * Mathf.Min(350,softness * cut * m.Speed * Mathf.Clamp01(m.Load) * 5);
            while (remainder >= 1)
            {
                remainder--;
                float side = Random.value < m.LeftPressure ? -1 : 1;
                float life = Random.Range(.12f,.38f);
                flakes.Emit(new ParticleSystem.EmitParams {
                    position = p + m.Rotation * new Vector3(.2f * side,.08f,-.6f),
                    velocity = m.Rotation * new Vector3(side * Random.Range(.3f,2.5f),life*5,-1),
                    startLifetime = life, startSize = Random.Range(.009f,.032f) * softness
                },1);
            }
        }

        public void Dispose() => Object.Destroy(crystal);
        public void Clear() => flakes.Clear();
    }
}