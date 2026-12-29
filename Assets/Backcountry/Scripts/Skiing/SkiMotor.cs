using UnityEngine;

namespace Backcountry
{
    public interface ISnow
    {
        float Height(float x, float z);
        Surface SurfaceAt(float x, float z);
    }

    /// <summary>
    /// Extensible player traversal state foundation.
    /// Future states (e.g., Chairlift, Scrambling) extend this cleanly without rewriting core skiing.
    /// </summary>
    public enum TraversalMode
    {
        AlpineSkiing = 0,
        SkiTouring = 1,
        OnFoot = 2
    }

    public struct SkiInput
    {
        public float Turn, Brake, Tuck;
        public bool Jump, Technical, Grab;
    }

    // SI units. The skis can rotate independently of the direction of travel.
    public sealed class SkiMotor
    {
        readonly ISnow snow;
        readonly SkiTuning tuning;
        Vector3 normal;

        /// <summary>
        /// Enables open-world 360-degree fall-line skiing, flat pole-pushing, low-speed pivoting,
        /// tight skid turns, jump turns, uphill ski touring, and on-foot bootpacking.
        /// Defaults to false so v0.2 fixed-corridor EditMode tests and Lab trials remain 100% deterministic.
        /// </summary>
        public bool FreeExplore { get; set; }

        /// <summary>
        /// Optional spatial-hashed obstacle field (tree trunks, boulders, outcrops, fallen logs).
        /// Enables continuous swept collision detection & physically plausible deflection/recovery.
        /// </summary>
        public IObstacleField Obstacles { get; set; }
        public ObstacleContact LastObstacleContact { get; private set; }

        public TraversalMode Mode { get; private set; } = TraversalMode.AlpineSkiing;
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
        public float StridePhase { get; private set; }
        public float PolePush { get; private set; }
        public float Preload { get; private set; }
        public float Grab { get; private set; }
        public float Flip { get; private set; }
        public float Spin { get; private set; }
        public float HockeyStop { get; private set; }
        public float AirTime { get; private set; }
        public bool Switch => Speed > .5f && Vector3.Dot(Velocity, Orientation(normal) * Vector3.forward) < 0;
        public bool Crash { get; private set; }
        public float LastHitSpeed { get; private set; }
        public float LandingAssist { get; set; } = 1;
        float spinRate, flipRate, hockeySide;
        bool pitchArmed;
        Vector3 takeoffUp, airUp;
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

        public void Reset(float x, float z, float heading = 0f)
        {
            Position = new Vector3(x, snow.Height(x, z), z);
            Stop();
            Grounded = true;
            Mode = TraversalMode.AlpineSkiing;
            Heading = heading;
            Load = 1;
            LeftPressure = .5f;
            SideForce = 0;
            StridePhase = 0;
            PolePush = 0;
            LastObstacleContact = default;
            normal = Normal(Position);
            Rotation = Orientation(normal);
        }

        public void Stop()
        {
            spinRate = flipRate = Flip = Spin = Grab = Preload = HockeyStop = AirTime = hockeySide = 0;
            Crash = false;
            LastHitSpeed = 0;
            Velocity = Vector3.zero;
            Edge = Brake = Tuck = Impact = Compression = Acceleration = PolePush = 0;
        }

        /// <summary>
        /// Switch between AlpineSkiing, SkiTouring (climbing skins), and OnFoot (bootpacking).
        /// Smoothly bleeds excess speed if transitioning into a climbing/walking state.
        /// </summary>
        public bool SetMode(TraversalMode target)
        {
            if (Mode == target) return true;
            if (FreeExplore && (!Grounded || Speed > 5.5f)) return false;
            if (!Grounded && target != TraversalMode.AlpineSkiing) return false;
            if (target != TraversalMode.AlpineSkiing && Speed > 5.5f)
                Velocity = Vector3.ClampMagnitude(Velocity, 3.0f);
            Preload = 0;
            Mode = target;
            if (target != TraversalMode.AlpineSkiing)
            {
                Edge = Brake = Tuck = SideForce = 0;
                LeftPressure = 0.5f;
            }
            return true;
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
        public float Travel => Speed > .5f ? Mathf.Atan2(Velocity.x, Velocity.z) * Mathf.Rad2Deg : Heading;

        static float WrapAngle(float deg)
        {
            deg = (deg + 180f) % 360f;
            if (deg < 0f) deg += 360f;
            return deg - 180f;
        }

        void StepTouringOrFoot(SkiInput input, float dt)
        {
            bool onFoot = Mode == TraversalMode.OnFoot;
            float turnRate = onFoot ? 132f : 82f;
            Heading = WrapAngle(Heading + Mathf.Clamp(input.Turn, -1f, 1f) * turnRate * dt);

            Vector3 facing = Vector3.ProjectOnPlane(Quaternion.Euler(0, Heading, 0) * Vector3.forward, normal).normalized;
            float uphillGrade = Mathf.Max(0f, facing.y); // sin(climb angle)
            float maxClimbSin = onFoot ? 0.74f : 0.56f; // ~48 deg bootpacking, ~34 deg ski touring skins
            float gradeFactor = Mathf.Clamp01(1f - uphillGrade / maxClimbSin);

            float forwardCmd = Mathf.Clamp01(input.Tuck) - Mathf.Clamp01(input.Brake) * 0.65f;
            float baseSpeed = onFoot ? 4.2f : 3.5f;
            float targetSpeed = forwardCmd >= 0f
                ? forwardCmd * baseSpeed * (0.35f + 0.65f * gradeFactor)
                : forwardCmd * (onFoot ? 2.1f : 1.4f);

            // Skins allow mild downhill glide if pointing downslope; boots walk steadily at controlled pace.
            if (!onFoot && facing.y < -0.08f && forwardCmd > 0.1f)
                targetSpeed = Mathf.Lerp(targetSpeed, 5.2f, Mathf.Clamp01(-facing.y * 2.2f));

            Vector3 desired = facing * targetSpeed;
            float accel = onFoot ? 11f : 7.5f;
            Velocity = Vector3.MoveTowards(Velocity, desired, accel * dt);

            Load = Mathf.Clamp(normal.y, 0.4f, 1.8f);
            LeftPressure = 0.5f;
            SideForce = 0f;
            Edge = 0f;
            PolePush = Mathf.Clamp01(forwardCmd);
            if (Velocity.magnitude > 0.15f)
                StridePhase += Velocity.magnitude * dt * (onFoot ? 2.6f : 1.9f);

            if (input.Jump && Grounded)
            {
                Velocity += Vector3.up * (onFoot ? 4.3f : 3.4f);
                Grounded = false;
            }
        }

        void Glide(float speed, float dt, bool technical)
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

            // Low-speed pivoting, sidestepping & flat pole-pushing in open-world exploration
            PolePush = 0f;
            if (FreeExplore)
            {
                Vector3 skiForward = Vector3.ProjectOnPlane(Quaternion.Euler(0, Heading, 0) * Vector3.forward, normal).normalized;
                // Pole-assisted propulsion across flats, saddles and gentle terrain
                if (Tuck > 0.08f && speed < 5.4f && Brake < 0.2f)
                {
                    float flatFactor = Mathf.Clamp01(1f - speed / 5.4f);
                    float uphillPenalty = Mathf.Clamp01(1f - Mathf.Max(0f, skiForward.y) * 4.5f);
                    float push = Tuck * 5.2f * flatFactor * uphillPenalty;
                    v += skiForward * (push * dt);
                    PolePush = Tuck * flatFactor * uphillPenalty;
                    StridePhase += (1.8f + speed * 0.5f) * dt;
                }
                // Plant one ski across the hill at walking pace (when not finishing a high-speed hockey stop).
                if (speed < 1.6f && hockeySide == 0f && Brake > .6f && Mathf.Abs(Edge) > .1f)
                {
                    Vector3 step = Orientation(normal) * Vector3.right * Edge;
                    Velocity = Vector3.MoveTowards(Velocity, step, 9 * dt);
                    StridePhase += Speed * 4 * dt;
                    SideForce = 0;
                    LeftPressure = .5f + .35f * Edge;
                    return;
                }
                if (PolePush > 0)
                    v += Orientation(normal) * Vector3.right * (Edge * PolePush * 2 * dt);
            }

            // Outside support rises with the lateral load requested by the skier.
            float radius = tuning.carveRadius * Mathf.Cos(edge * tuning.maxEdgeDegrees * Mathf.Deg2Rad);
            float requestedG = speed * speed / (radius * tuning.gravity);
            LeftPressure = .5f + .4f * Edge * Mathf.Clamp01(requestedG / tuning.lateralG);
            float pressure = Mathf.Abs(LeftPressure - .5f) * 2;
            // Fraction of lateral response available during the first half of an edge change.
            float bite = Mathf.Clamp01(surface.edgeGrip * .5f / Mathf.Max(.1f, tuning.weightTransfer));
            float capacity = tuning.gravity * tuning.lateralG * Load * Mathf.Sqrt(bite)
                * (1 - .45f * Compression);

            // Tighter short-radius turn / controlled skid authority when blending light braking + steering in FreeExplore
            float tightTurnBoost = FreeExplore ? 1f + 0.55f * Brake : 1f;
            float effRadius = radius / tightTurnBoost;

            // Edge angle shortens the projected sidecut radius.
            float curvature = Edge * (.5f + .625f * pressure) / effRadius;
            float release = 1 - edge;
            float fallLineDelta = Heading;
            if (FreeExplore) fallLineDelta = 0;
            float assist = fallLineDelta * Mathf.Deg2Rad * tuning.recenter * release * release * (1 - Brake);
            float yaw = Mathf.Clamp(speed * curvature - assist, -speed / effRadius, speed / effRadius);
            // A shearing edge progressively loses the ability to bend into a tighter arc.
            float supported = capacity / Mathf.Max(1, speed);
            float skid = Mathf.Abs(Slip) / Mathf.Max(1, speed);
            float rolling = Mathf.Clamp(yaw, -supported, supported);
            yaw = Mathf.Lerp(rolling, yaw, Mathf.Exp(-surface.edgeGrip * skid));

            if (FreeExplore)
            {
                // Natural alpine hockey stop vs. controlled carving/pivoting (prevents endless helicopter spinning on snow).
                bool hockeyActive = Brake > 0.12f && !technical && speed > 2.2f;
                if (hockeyActive)
                {
                    if (Mathf.Abs(Edge) > 0.14f) hockeySide = Mathf.Sign(Edge);
                    else if (hockeySide == 0f)
                    {
                        float curDelta = Mathf.DeltaAngle(Travel, Heading);
                        hockeySide = Mathf.Abs(curDelta) > 6f ? Mathf.Sign(curDelta) : 1f;
                    }

                    // Slash skis parallel across the direction of travel (~56..78 deg) and hold that uphill edge cleanly.
                    float targetStopDeg = WrapAngle(Travel + hockeySide * Mathf.Lerp(54f, 78f, Brake));
                    float slashRate = Mathf.Lerp(150f, 245f, Brake);
                    Heading = WrapAngle(Mathf.MoveTowardsAngle(Heading, targetStopDeg, slashRate * dt));
                    float stopStrength = Brake * Mathf.Clamp01((speed - 1.5f) / 4.2f);
                    HockeyStop = Mathf.MoveTowards(HockeyStop, hockeySide * stopStrength, dt * 7.5f);
                }
                else
                {
                    if (Brake < 0.08f) hockeySide = 0f;
                    HockeyStop = Mathf.MoveTowards(HockeyStop, 0f, dt * 8.5f);

                    float baseYawDeg = yaw * Mathf.Rad2Deg;
                    if (speed <= 2.6f)
                    {
                        // Grounded low-speed turning / stepping in place (no frantic spinning).
                        float slowRate = Mathf.Lerp(technical ? 86f : 68f, technical ? 0.72f * tuning.pivotRate : 0f, Mathf.SmoothStep(0, 1, speed / 2.6f));
                        Heading = WrapAngle(Heading + (baseYawDeg + Edge * slowRate) * dt);
                    }
                    else
                    {
                        // Measure slip angle relative to nearest ski end (forward or switch).
                        float refTravel = Switch ? WrapAngle(Travel + 180f) : Travel;
                        float driftDeg = Mathf.DeltaAngle(refTravel, Heading);
                        float pivotAuth = technical
                            ? 0.72f
                            : 0.20f * Mathf.InverseLerp(0.65f, 1f, edge);

                        // Prevent continuous 360-degree spinning on snow during normal turns: taper extra brushed
                        // pivot smoothly to zero as the skis reach a natural ~42-deg skid angle.
                        if (!technical && Edge * driftDeg > 0f)
                            pivotAuth *= 1f - Mathf.InverseLerp(20f, 42f, Mathf.Abs(driftDeg));

                        float rate = pivotAuth * tuning.pivotRate;
                        Heading = WrapAngle(Heading + (baseYawDeg + Edge * rate) * dt);
                    }
                }
            }
            else
            {
                HockeyStop = 0f;
                Heading = Mathf.Clamp(Heading + yaw * Mathf.Rad2Deg * dt, -90, 90);
            }

            Vector3 across = Orientation(normal) * Vector3.right;
            float slip = Vector3.Dot(v, across);
            float crossSlope = Vector3.Dot(downhill, across);
            float grip = surface.edgeGrip * (1 + pressure);
            if (FreeExplore && technical) grip *= .18f;
            // Sidecut supplies a normal reaction. Sliding across the ski dissipates energy.
            Vector3 lateral = Vector3.Cross(normal, v.sqrMagnitude > 1e-6f ? v.normalized : Orientation(normal) * Vector3.forward);
            float carve = Mathf.Clamp(speed * yaw * bite * Mathf.Clamp01(Load), -capacity, capacity);
            if (FreeExplore && technical) carve *= .35f;
            if ((!FreeExplore && Mathf.Abs(Heading) >= 90) || grip == 0) carve = 0;
            float correction = -(slip + carve * dt) * (1 - Mathf.Exp(-grip * dt)) / dt;
            float shear = Mathf.Clamp(correction - crossSlope * bite * edge, -capacity - carve, capacity - carve);
            if (shear * (slip + carve * dt) > 0) shear = 0;
            SideForce = carve + shear;
            float availableSpeed = v.magnitude;
            v += (lateral * carve + across * shear) * dt;
            if (FreeExplore)
            {
                v = Vector3.ClampMagnitude(v, availableSpeed);
                // A released edge lets the skier sideslip. Grip recovers as they stand back up.
                if (technical) v = Vector3.MoveTowards(v, Vector3.Project(v, across), surface.braking * Brake * dt);
            }
            float drag = Mathf.Lerp(tuning.uprightDrag, tuning.tuckDrag, Tuck);
            if (FreeExplore) drag *= Mathf.Lerp(0.89f, 0.76f, Tuck);
            drag += surface.speedDrag;
            float brakeMult = 1f;
            if (FreeExplore && !technical && Brake > 0.12f)
            {
                float transverse = Mathf.Abs(Mathf.Sin(Mathf.DeltaAngle(Travel, Heading) * Mathf.Deg2Rad));
                brakeMult = 0.80f + 0.42f * transverse;
            }
            float resistance = surface.friction * tuning.gravity * Load + drag * v.sqrMagnitude
                + surface.braking * (FreeExplore && technical ? 0 : Brake * brakeMult) * Mathf.Min(1, Load / normal.y);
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

        void RotateInAir(SkiInput input, float turn, float dt)
        {
            float targetSpin;
            if (input.Technical)
            {
                targetSpin = turn * tuning.spinRate;
            }
            else
            {
                // Natural mid-air ski alignment / subtle shifty without continuous helicopter spinning
                // unless the player deliberately commits with the spin/trick modifier (Shift / LB).
                float casualMax = tuning.airTurnRate * 1.15f;
                float trimAllow = turn * Spin > 0f ? 1f - Mathf.InverseLerp(45f, 75f, Mathf.Abs(Spin)) : 1f;
                targetSpin = turn * casualMax * trimAllow;
            }
            float spinAccel = input.Technical || Mathf.Abs(targetSpin) < Mathf.Abs(spinRate) ? 2600f : 1100f;
            spinRate = Mathf.MoveTowards(spinRate, targetSpin, spinAccel * dt);
            // A held tuck or stop at the lip must not start a somersault.
            if (input.Tuck < .1f && input.Brake < .1f) pitchArmed = true;
            float pitch = input.Technical && pitchArmed ? input.Tuck - input.Brake : 0;
            flipRate = Mathf.MoveTowards(flipRate, Mathf.Clamp(pitch, -1, 1) * tuning.flipRate, 3000 * dt);
            Spin += spinRate * dt;
            Heading = WrapAngle(Heading + spinRate * dt);
            Flip += flipRate * dt;
            Grab = Mathf.MoveTowards(Grab, input.Grab ? 1 : 0, 6 * dt);
        }

        void Land(Vector3 up)
        {
            // Both ski ends are valid. Measure the error from the nearer end.
            Vector3 flat = Vector3.ProjectOnPlane(Velocity, up);
            float across = Mathf.Abs(Vector3.Dot(flat, Orientation(up) * Vector3.right));
            float pitchError = Mathf.Abs(WrapAngle(Flip));
            float allowance = Mathf.Clamp01(LandingAssist);
            float imbalance = Mathf.Max(0, across - 2 - allowance * 2)
                + Mathf.Max(0, pitchError - 12 - allowance * 18) * .13f + Grab * 2;
            Crash = Impact > 13 || pitchError > 75 || imbalance > 12;
            Compression = Mathf.Clamp01((Impact + imbalance) / 8);
            Velocity = Crash ? Vector3.zero : flat * Mathf.Exp(-.065f * imbalance);
            flipRate = spinRate = Flip = Grab = 0;
        }

        public void Step(SkiInput input, float dt)
        {
            bool wasGrounded = Grounded;
            float speed = Speed;
            Impact = 0;
            LastObstacleContact = default;
            Compression = Mathf.MoveTowards(Compression, 0, dt / tuning.recoverySeconds);
            float braking = Mathf.Clamp01(input.Brake);
            Brake = speed == 0 ? braking : Mathf.MoveTowards(Brake, braking, dt * 8);
            Tuck = Mathf.MoveTowards(Tuck, Mathf.Clamp01(input.Tuck) * (1 - Brake), dt * 5);
            float turn = Mathf.Clamp(input.Turn, -1, 1);

            if (Mode != TraversalMode.AlpineSkiing)
            {
                if (Grounded)
                    StepTouringOrFoot(input, dt);
                else
                {
                    Heading = WrapAngle(Heading + turn * 90f * dt);
                    Velocity += Vector3.down * (tuning.gravity * dt);
                }
            }
            else
            {
                Edge = Mathf.MoveTowards(Edge, Grounded ? turn : 0, dt * tuning.weightTransfer);
                if (Grounded)
                {
                    Glide(speed, dt, input.Technical);
                    if (FreeExplore)
                    {
                        Preload = Mathf.MoveTowards(Preload, input.Technical ? 1 : 0, 3 * dt);
                        Compression = Mathf.Max(Compression, Mathf.Clamp01((Load - 1) * .22f));
                    }
                    if (input.Jump)
                    {
                        Velocity += normal * (tuning.jumpSpeed * (1 + tuning.loadBoost * Preload));
                        Preload = 0;
                    }
                    Grounded = !input.Jump;
                }
                else
                {
                    if (FreeExplore) RotateInAir(input, turn, dt);
                    else Heading = Mathf.Clamp(Heading + turn * tuning.airTurnRate * dt, -90, 90);
                    Velocity += Vector3.down * (tuning.gravity * dt);
                }
            }

            Vector3 prevPos = Position;
            Vector3 next = Position + Velocity * dt;
            float ground = snow.Height(next.x, next.z);
            Vector3 up = Normal(next);
            if (Grounded && Mode == TraversalMode.AlpineSkiing && next.y > ground + .0005f && ClearsCrest())
                Grounded = false;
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
            if (Grounded && Crash && Compression < .1f) Crash = false;
            if (wasGrounded && !Grounded)
            {
                pitchArmed = input.Tuck < .1f && input.Brake < .1f;
                takeoffUp = normal;
                airUp = normal;
                AirTime = 0f;
                HockeyStop = 0f;
                hockeySide = 0f;
                Spin = Preload = 0;
                Crash = false;
            }
            if (!Grounded)
            {
                AirTime += dt;
                PolePush = 0;
                Load = SideForce = 0;
                LeftPressure = .5f;
            }
            else
            {
                AirTime = 0f;
            }

            // Swept 3D environmental obstacle collision resolution (trunks, boulders, crags, outcrops, logs)
            if (Obstacles != null && Obstacles.ResolveMovement(prevPos, next, Velocity, 0.34f, 1.72f, out var hit))
            {
                LastObstacleContact = hit;
                LastHitSpeed = hit.ImpactSpeed;
                next = hit.ResolvedPosition;
                up = Normal(next);
                float hitGround = snow.Height(next.x, next.z);
                if (Grounded || next.y <= hitGround)
                {
                    next.y = hitGround;
                    Grounded = true;
                }

                if (!FreeExplore)
                {
                    // Preserve exact v0.2 deterministic run-stop behavior in Practice/Automated tests
                    Position = next;
                    normal = up;
                    Stop();
                    Rotation = Orientation(up);
                    return;
                }

                ResolvePhysicalObstacleImpact(in hit, up);
            }

            if (FreeExplore && Mode == TraversalMode.AlpineSkiing && !wasGrounded && Grounded)
                Land(up);

            // Catch the skis at the snow line. Airborne crossings are free, and boots
            // can traverse a face after a bad landing or a saved-position restore.
            if (Grounded && Mode != TraversalMode.OnFoot && snow.SurfaceAt(next.x, next.z) == Surface.Rock)
            {
                float strike = Mathf.Max(speed, Impact);
                if (wasGrounded)
                {
                    next = prevPos;
                    up = normal;
                }
                if (strike > 1f)
                {
                    LastObstacleContact = new ObstacleContact {
                        Hit = true, Kind = ObstacleKind.Rock, ResolvedPosition = next,
                        Normal = -Vector3.ProjectOnPlane(Velocity, Vector3.up).normalized,
                        ImpactSpeed = strike, ImpactCos = 1f
                    };
                    LastHitSpeed = Impact = strike;
                    Compression = Mathf.Clamp01(strike / 9f);
                    Crash = strike > 5f;
                }
                Velocity = Vector3.zero;
                PolePush = SideForce = 0f;
            }
            Position = next;
            normal = up;
            Acceleration = (Speed - speed) / Mathf.Max(dt, 1e-4f);
            Vector3 targetUp = Mode == TraversalMode.OnFoot
                ? Vector3.Slerp(up, Vector3.up, 0.72f)
                : (Grounded ? normal : Vector3.Slerp(normal, Vector3.up, .45f));
            if (FreeExplore && !Grounded && Mode == TraversalMode.AlpineSkiing)
            {
                // Smoothly level the airborne reference frame toward the upcoming landing slope
                // instead of locking the body rigidly at the launch ramp angle throughout flight.
                Vector3 desiredAirUp = Vector3.Slerp(up, Vector3.up, 0.35f).normalized;
                airUp = Vector3.Slerp(airUp, desiredAirUp, 1f - Mathf.Exp(-3.2f * dt));
                Rotation = Orientation(airUp) * Quaternion.Euler(Flip, 0, 0);
            }
            else
                Rotation = Quaternion.Slerp(Rotation, Orientation(targetUp), 1 - Mathf.Exp(-24 * dt));
        }

        void ResolvePhysicalObstacleImpact(in ObstacleContact hit, Vector3 up)
        {
            Vector3 n = hit.Normal;
            Vector3 vH = new(Velocity.x, 0f, Velocity.z);
            float vInto = Mathf.Max(0f, -Vector3.Dot(vH, n));
            Vector3 vTang = vH + n * vInto;

            if (Mode != TraversalMode.AlpineSkiing)
            {
                // OnFoot / SkiTouring: clean solid blocking & smooth tangential slide, zero bounce or snagging
                Vector3 slid = vTang * 0.82f;
                Velocity = Grounded ? Vector3.ProjectOnPlane(slid, up) : new Vector3(slid.x, Velocity.y, slid.z);
                return;
            }

            bool heavyDirect = hit.IsDirect && hit.ImpactSpeed >= 4.5f;
            if (heavyDirect)
            {
                // Direct solid impact: strong realistic speed loss & knee absorption, smooth recovery (no stuck freeze!)
                Vector3 damped = Vector3.ClampMagnitude(vTang * 0.20f + n * Mathf.Min(0.42f, vInto * 0.045f), 1.80f);
                Velocity = Grounded ? Vector3.ProjectOnPlane(damped, up) : new Vector3(damped.x, Mathf.Min(Velocity.y, 0.5f), damped.z);
                Impact = Mathf.Max(Impact, Mathf.Min(6f, hit.ImpactSpeed * 0.45f));
                Compression = Mathf.Clamp01(Compression + Mathf.Clamp(hit.ImpactSpeed / 14f, 0.45f, 0.92f));
                Edge *= 0.25f;
            }
            else
            {
                // Glancing deflection: realistic tangential slide, proportional momentum bleed, gentle heading deflection
                float grazeRatio = Mathf.Clamp01(hit.ImpactCos / 0.62f);
                float retention = Mathf.Lerp(0.88f, 0.54f, grazeRatio);
                Vector3 deflected = vTang * retention + n * Mathf.Min(0.30f, vInto * 0.04f);
                Velocity = Grounded ? Vector3.ProjectOnPlane(deflected, up) : new Vector3(deflected.x, Velocity.y, deflected.z);

                if (Grounded && deflected.sqrMagnitude > 0.35f)
                {
                    float deflectHeading = Mathf.Atan2(deflected.x, deflected.z) * Mathf.Rad2Deg;
                    if (Switch) deflectHeading += 180;
                    Heading = WrapAngle(Mathf.LerpAngle(Heading, deflectHeading, Mathf.Lerp(0.32f, 0.64f, grazeRatio)));
                }
                float mildImp = hit.ImpactSpeed * hit.ImpactCos * 0.35f;
                Impact = Mathf.Max(Impact, mildImp);
                Compression = Mathf.Clamp01(Compression + Mathf.Clamp(mildImp / 8f, 0.08f, 0.46f));
            }
        }
    }
}
