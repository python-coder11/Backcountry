using UnityEngine;

namespace Backcountry
{
    public interface ISnow
    {
        float Height(float x, float z);
    }

    public struct SkiInput
    {
        public float Turn;
        public bool Brake, Tuck, Jump;
    }

    // SI units. A constrained point mass with separate longitudinal drag and edge grip.
    public sealed class SkiMotor
    {
        readonly ISnow snow;
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float Heading { get; private set; }
        public float Edge { get; private set; }
        public bool Grounded { get; private set; }
        public Quaternion Rotation { get; private set; }
        public float Speed => Velocity.magnitude;

        public SkiMotor(ISnow snow)
        {
            this.snow = snow;
            Reset(0, 0);
        }

        public void Reset(float x, float z)
        {
            Position = new Vector3(x, snow.Height(x, z), z);
            Velocity = Vector3.zero;
            Grounded = true;
            Heading = Edge = 0;
            Rotation = Orientation(Normal());
        }

        // Average support across the ski length to avoid snapping at triangle seams.
        Vector3 Normal()
        {
            float x = Position.x, z = Position.z;
            return new Vector3(snow.Height(x - 1, z) - snow.Height(x + 1, z), 2,
                snow.Height(x, z - 1) - snow.Height(x, z + 1)).normalized;
        }

        Quaternion Orientation(Vector3 up)
        {
            Vector3 facing = Quaternion.Euler(0, Heading, 0) * Vector3.forward;
            return Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
        }

        public void Step(SkiInput input, float dt)
        {
            Vector3 gravity = Vector3.down * 9.81f;
            if (Grounded)
            {
                Vector3 normal = Normal();
                Edge = Mathf.MoveTowards(Edge, Mathf.Clamp(input.Turn, -1, 1), dt * 6);
                float rate = Mathf.Lerp(90, 44, Speed / 28);
                Heading = Mathf.Clamp(Heading + Edge * rate * dt, -105, 105);
                if (Mathf.Abs(input.Turn) < .01f && !input.Brake)
                    Heading *= Mathf.Exp(-dt * .85f);

                Rotation = Orientation(normal);
                Vector3 across = Rotation * Vector3.right;
                Vector3 v = Vector3.ProjectOnPlane(Velocity + gravity * dt, normal);
                // Edging redirects the glide. The residual slip dissipates energy.
                float slip = Vector3.Dot(v, across);
                float grip = 1 - Mathf.Exp(-dt * (input.Brake ? 5 : 12));
                v -= across * (slip * grip);
                float drag = (input.Tuck ? .0048f : .008f) * v.sqrMagnitude;
                float resistance = .16f + drag + (input.Brake ? 12 : 0);
                Velocity = Vector3.MoveTowards(v, Vector3.zero, resistance * dt);
                if (input.Jump)
                {
                    Velocity += normal * 4.15f;
                    Grounded = false;
                }
            }

            if (!Grounded) Velocity += gravity * dt;
            Vector3 next = Position + Velocity * dt;
            float ground = snow.Height(next.x, next.z);
            if (Grounded || next.y <= ground)
            {
                next.y = ground;
                Position = next;
                if (!Grounded) Velocity = Vector3.ProjectOnPlane(Velocity, Normal());
                Grounded = true;
            }
            Position = next;
        }
    }
}
