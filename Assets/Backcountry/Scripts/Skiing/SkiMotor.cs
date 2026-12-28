using UnityEngine;

namespace Backcountry
{
    public interface ISnow
    {
        float Height(float x, float z);
        Surface SurfaceAt(float x, float z);
    }

    public struct SkiInput
    {
        public float Turn, Brake, Tuck;
        public bool Jump;
    }

    // SI units. The skis can rotate independently of the direction of travel.
    public sealed class SkiMotor
    {
        readonly ISnow snow;
        readonly SkiTuning tuning;
        Vector3 normal;
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float Heading { get; private set; }
        public float Edge { get; private set; }
        public float Brake { get; private set; }
        public float Tuck { get; private set; }
        public float Impact { get; private set; }
        public float Compression { get; private set; }
        public float Acceleration { get; private set; }
        public bool Grounded { get; private set; }
        public Quaternion Rotation { get; private set; }
        public float Slip => Vector3.Dot(Velocity, Orientation(normal) * Vector3.right);
        public float Speed => Velocity.magnitude;
        public float Slope => Vector3.Angle(normal, Vector3.up);
        public Surface Surface => snow.SurfaceAt(Position.x, Position.z);
        public float Friction => Grounded ? tuning.For(Surface).friction : 0;

        public SkiMotor(ISnow snow, SkiTuning tuning)
        {
            this.snow = snow;
            this.tuning = tuning;
            Reset(0, 0);
        }

        public void Reset(float x, float z)
        {
            Position = new Vector3(x, snow.Height(x, z), z);
            Stop();
            Grounded = true;
            Heading = 0;
            normal = Normal(Position);
            Rotation = Orientation(normal);
        }

        public void Stop()
        {
            Velocity = Vector3.zero;
            Edge = Brake = Tuck = Impact = Compression = Acceleration = 0;
        }

        // Average support across the ski length to avoid snapping at triangle seams.
        Vector3 Normal(Vector3 p) => new Vector3(
            snow.Height(p.x - 1, p.z) - snow.Height(p.x + 1, p.z), 2,
            snow.Height(p.x, p.z - 1) - snow.Height(p.x, p.z + 1)).normalized;

        Quaternion Orientation(Vector3 up)
        {
            Vector3 facing = Quaternion.Euler(0, Heading, 0) * Vector3.forward;
            return Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up);
        }

        void Glide(float speed, float dt)
        {
            var surface = tuning.For(Surface);
            // Angular speed = v/r, bounded by the lateral load v²/r the skier can support.
            float maxForce = tuning.gravity * tuning.lateralG;
            float rate = Mathf.Min(speed / tuning.carveRadius, maxForce / Mathf.Max(.01f, speed)) * Mathf.Rad2Deg;
            float release = 1 - Mathf.Abs(Edge);
            float center = Heading * tuning.recenter * release * release * (1 - Brake);
            float turn = (Edge * rate - Mathf.Clamp(center, -rate, rate)) * dt;
            Heading = Mathf.Clamp(Heading + turn, -90, 90);

            Vector3 across = Orientation(normal) * Vector3.right;
            Vector3 v = Velocity + Vector3.ProjectOnPlane(Vector3.down, normal) * (tuning.gravity * dt);
            float slip = Vector3.Dot(v, across);
            float grip = surface.edgeGrip * (1 + .4f * Mathf.Abs(Edge)) * (1 - .45f * Compression);
            float correction = slip * (1 - Mathf.Exp(-grip * dt));
            v -= across * Mathf.Clamp(correction, -maxForce * dt, maxForce * dt);
            float drag = Mathf.Lerp(tuning.uprightDrag, tuning.tuckDrag, Tuck) + surface.speedDrag;
            float resistance = surface.friction * tuning.gravity * normal.y + drag * v.sqrMagnitude
                + surface.braking * Brake;
            Velocity = Vector3.MoveTowards(v, Vector3.zero, resistance * dt);
        }

        // Leave a convex lip when a free trajectory will clear the next ski length.
        bool ClearsCrest()
        {
            float speed = Speed;
            if (speed < 4) return false;
            // Check the near half too. A smoothed normal can otherwise cause a tiny hop before the lip.
            for (int i = 1; i <= 4; i++)
            {
                float distance = i * .5f;
                float t = distance / speed;
                Vector3 ahead = Position + Velocity * t;
                float clearance = ahead.y - .5f * tuning.gravity * t * t - snow.Height(ahead.x, ahead.z);
                if (clearance < .01f * distance * distance) return false;
            }
            return true;
        }

        public void Step(SkiInput input, float dt)
        {
            float speed = Speed;
            Impact = 0;
            Compression = Mathf.MoveTowards(Compression, 0, dt / tuning.recoverySeconds);
            float braking = Mathf.Clamp01(input.Brake);
            Brake = speed == 0 ? braking : Mathf.MoveTowards(Brake, braking, dt * 8);
            Tuck = Mathf.MoveTowards(Tuck, Mathf.Clamp01(input.Tuck) * (1 - Brake), dt * 5);
            float turn = Mathf.Clamp(input.Turn, -1, 1);
            Edge = Mathf.MoveTowards(Edge, Grounded ? turn : 0, dt * tuning.weightTransfer);
            if (Grounded)
            {
                Glide(speed, dt);
                if (input.Jump) Velocity += normal * tuning.jumpSpeed;
                Grounded = !input.Jump;
            }
            else
            {
                Heading = Mathf.Clamp(Heading + turn * tuning.airTurnRate * dt, -90, 90);
                Velocity += Vector3.down * (tuning.gravity * dt);
            }

            Vector3 next = Position + Velocity * dt;
            float ground = snow.Height(next.x, next.z);
            Vector3 up = Normal(next);
            if (Grounded && next.y > ground + .0005f && ClearsCrest()) Grounded = false;
            if (Grounded)
            {
                Velocity = Quaternion.FromToRotation(normal, up) * Velocity;
                next.y = ground;
            }
            else if (next.y <= ground)
            {
                next.y = ground;
                Impact = Mathf.Max(0, -Vector3.Dot(Velocity, up));
                Compression = Mathf.Clamp01(Impact / 6);
                Velocity = Vector3.ProjectOnPlane(Velocity, up);
                Grounded = true;
            }
            Position = next;
            normal = up;
            Acceleration = (Speed - speed) / dt;
            Vector3 targetUp = Grounded ? normal : Vector3.Slerp(normal, Vector3.up, .45f);
            Rotation = Quaternion.Slerp(Rotation, Orientation(targetUp), 1 - Mathf.Exp(-28 * dt));
        }
    }
}
