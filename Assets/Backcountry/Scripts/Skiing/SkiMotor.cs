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
            Load = 1;
            LeftPressure = .5f;
            SideForce = 0;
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

        public float Load { get; private set; }
        public float LeftPressure { get; private set; }
        public float SideForce { get; private set; }
        public float Travel => Speed > .5f ? Mathf.Atan2(Velocity.x,Velocity.z) * Mathf.Rad2Deg : Heading;

        void Glide(float speed, float dt)
        {
            var surface = tuning.For(Surface);
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal) * tuning.gravity;
            Vector3 v = Velocity + downhill * dt;
            float edge = Mathf.Abs(Edge);
            float support = tuning.gravity * normal.y;
            if (speed > 1)
            {
                Vector3 ahead = Position + Velocity / speed;
                support += Vector3.Dot(Normal(ahead) - normal, -Velocity) * speed;
            }
            Load = Mathf.Clamp(support / tuning.gravity, 0, 3);
            // Outside support rises with the lateral load requested by the skier.
            float radius = tuning.carveRadius * Mathf.Cos(edge * tuning.maxEdgeDegrees * Mathf.Deg2Rad);
            float requestedG = speed * speed / (radius * tuning.gravity);
            LeftPressure = .5f + .4f * Edge * Mathf.Clamp01(requestedG / tuning.lateralG);
            float pressure = Mathf.Abs(LeftPressure - .5f) * 2;
            // Fraction of lateral response available during the first half of an edge change.
            float bite = Mathf.Clamp01(surface.edgeGrip * .5f / Mathf.Max(.1f,tuning.weightTransfer));
            float capacity = tuning.gravity * tuning.lateralG * Load * Mathf.Sqrt(bite)
                * (1 - .45f * Compression);

            // Edge angle shortens the projected sidecut radius.
            float curvature = Edge * (.5f + .625f * pressure) / radius;
            float release = 1 - edge;
            float assist = Heading * Mathf.Deg2Rad * tuning.recenter * release * release * (1 - Brake);
            float yaw = Mathf.Clamp(speed * curvature - assist, -speed / radius, speed / radius);
            // A shearing edge progressively loses the ability to bend into a tighter arc.
            float supported = capacity / Mathf.Max(1,speed);
            float skid = Mathf.Abs(Slip) / Mathf.Max(1,speed);
            float rolling = Mathf.Clamp(yaw,-supported,supported);
            yaw = Mathf.Lerp(rolling,yaw,Mathf.Exp(-surface.edgeGrip * skid));
            Heading = Mathf.Clamp(Heading + yaw * Mathf.Rad2Deg * dt,-90,90);
            Vector3 across = Orientation(normal) * Vector3.right;
            float slip = Vector3.Dot(v, across);
            float crossSlope = Vector3.Dot(downhill,across);
            float grip = surface.edgeGrip * (1 + pressure);
            // Sidecut supplies a normal reaction. Sliding across the ski dissipates energy.
            Vector3 lateral = Vector3.Cross(normal,v.normalized);
            float carve = Mathf.Clamp(speed * yaw * bite * Mathf.Clamp01(Load), -capacity, capacity);
            if (Mathf.Abs(Heading) >= 90 || grip == 0) carve = 0;
            float correction = -(slip + carve * dt) * (1 - Mathf.Exp(-grip * dt)) / dt;
            float shear = Mathf.Clamp(correction - crossSlope * bite * edge, -capacity - carve, capacity - carve);
            if (shear * (slip + carve * dt) > 0) shear = 0;
            SideForce = carve + shear;
            v += (lateral * carve + across * shear) * dt;
            float drag = Mathf.Lerp(tuning.uprightDrag, tuning.tuckDrag, Tuck) + surface.speedDrag;
            float resistance = surface.friction * tuning.gravity * Load + drag * v.sqrMagnitude
                + surface.braking * Brake * Mathf.Min(1, Load / normal.y);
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
            if (!Grounded)
            {
                Load = SideForce = 0;
                LeftPressure = .5f;
            }
            Position = next;
            normal = up;
            Acceleration = (Speed - speed) / dt;
            Vector3 targetUp = Grounded ? normal : Vector3.Slerp(normal, Vector3.up, .45f);
            Rotation = Quaternion.Slerp(Rotation, Orientation(targetUp), 1 - Mathf.Exp(-28 * dt));
        }
    }
}
