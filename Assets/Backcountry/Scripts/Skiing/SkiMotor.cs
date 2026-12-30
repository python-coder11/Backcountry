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

    public enum GrabStyle : byte
    {
        None = 0,
        Safety = 1,
        Mute = 2,
        Indy = 3,
        Nose = 4,
        Tail = 5,
        SpreadEagle = 6
    }

    public struct SkiInput
    {
        public float Turn, Brake, Tuck;
        public bool Jump, Technical, Grab;
        public bool PreloadHold;
        public float AirPitch;
        public GrabStyle GrabType;
        public float ButterCmd;
    }

    // SI units. The skis can rotate independently of the direction of travel.
    public sealed class SkiMotor : ISnow
    {
        readonly ISnow snow;
        readonly SkiTuning tuning;
        Vector3 normal;
        bool ridingRock;

        // Keep the rig on the support plane across a lip instead of bending the ski down the wall.
        float ISnow.Height(float x, float z)
        {
            if (!ridingRock) return snow.Height(x, z);
            float plane = Position.y - ((x - Position.x) * normal.x + (z - Position.z) * normal.z) / normal.y;
            return Mathf.Max(plane, snow.Height(x, z));
        }

        Surface ISnow.SurfaceAt(float x, float z) => ridingRock ? Surface.Rock : snow.SurfaceAt(x, z);

        float Support(Vector3 p, float ceiling, out Vector3 up, out bool rock)
        {
            float terrain = snow.Height(p.x, p.z);
            if (FreeExplore && Obstacles is IRockSurface field &&
                field.TryRockTop(new Vector3(p.x, ceiling, p.z), out var hit) && hit.point.y > terrain)
            {
                rock = true;
                up = hit.normal;
                return hit.point.y;
            }
            rock = false;
            up = Normal(p);
            return terrain;
        }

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
        public IRailField Rails { get; set; }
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
        public bool Grinding { get; private set; }
        public bool GrindIsBox { get; private set; }
        public string ActiveRailName { get; private set; }
        public float GrindAngle { get; private set; }
        public float GrindPress { get; private set; }
        public float GrindDistance { get; private set; }
        public Quaternion Rotation { get; private set; }
        public float StridePhase { get; private set; }
        public float PolePush { get; private set; }
        public float PoleCycle { get; private set; }
        public float AeroTuck { get; private set; }
        public float PumpBoost { get; private set; }
        public float RockScrape { get; private set; }
        public float Stumble { get; private set; }
        public float Butter { get; private set; }
        public float JumpCooldown { get; private set; }
        public bool CanJump => (Grounded || Grinding) && (!FreeExplore || JumpCooldown <= 0f);
        public float Preload { get; private set; }
        public float Grab { get; private set; }
        public GrabStyle ActiveGrab { get; private set; }
        public float Flip { get; private set; }
        public float Spin { get; private set; }
        public float Roll { get; private set; }
        public float HockeyStop { get; private set; }
        public float AirTime { get; private set; }
        public bool Switch => Speed > .5f && Vector3.Dot(Velocity, Orientation(normal) * Vector3.forward) < 0;
        public bool Crash { get; private set; }
        public float LastHitSpeed { get; private set; }
        public float LandingAssist { get; set; } = 1;
        float spinRate, flipRate, rollRate, hockeySide;
        float jumpFatigue, poleStrokeTime, poleStrokeDur, poleTapBonus, crestMemory, carveEnergy, prevAbsEdge;
        float prewindTurn, railLockoutTimer;
        int activeRailIndex = -1, lastRailIndex = -1;
        float railDistAlong, railSpeed, railSpinYaw;
        bool pitchArmed, prevTuckHeld, tookOffFromPipe;
        Vector3 takeoffUp, airUp;
        public float Slip => Vector3.Dot(Velocity, Orientation(normal) * Vector3.right);
        public float Speed => Velocity.magnitude;
        public float Slope => Vector3.Angle(normal, Vector3.up);
        public Surface Surface => ridingRock ? Surface.Rock : snow.SurfaceAt(Position.x, Position.z);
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
            PoleCycle = 0;
            AeroTuck = 0;
            PumpBoost = 0;
            RockScrape = 0;
            Stumble = 0;
            Butter = 0;
            JumpCooldown = 0;
            Grinding = false;
            GrindIsBox = false;
            ActiveRailName = null;
            GrindAngle = GrindPress = GrindDistance = 0f;
            ActiveGrab = GrabStyle.None;
            Roll = rollRate = prewindTurn = railLockoutTimer = 0f;
            activeRailIndex = lastRailIndex = -1;
            railDistAlong = railSpeed = railSpinYaw = 0f;
            tookOffFromPipe = false;
            jumpFatigue = crestMemory = carveEnergy = prevAbsEdge = 0;
            poleStrokeTime = -1f;
            poleStrokeDur = 0.80f;
            poleTapBonus = 1f;
            prevTuckHeld = false;
            LastObstacleContact = default;
            float y = Support(Position, Position.y + 120f, out normal, out ridingRock);
            Position = new Vector3(x, y, z);
            Rotation = Orientation(normal);
        }

        public void Stop()
        {
            spinRate = flipRate = rollRate = Flip = Spin = Roll = Grab = Preload = HockeyStop = AirTime = hockeySide = 0;
            AeroTuck = PumpBoost = RockScrape = Stumble = Butter = JumpCooldown = 0;
            Grinding = false;
            GrindIsBox = false;
            ActiveRailName = null;
            GrindAngle = GrindPress = GrindDistance = 0f;
            ActiveGrab = GrabStyle.None;
            prewindTurn = railLockoutTimer = 0f;
            activeRailIndex = lastRailIndex = -1;
            railDistAlong = railSpeed = railSpinYaw = 0f;
            tookOffFromPipe = false;
            jumpFatigue = crestMemory = carveEnergy = prevAbsEdge = 0;
            poleStrokeTime = -1f;
            prevTuckHeld = false;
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
                StridePhase += Velocity.magnitude * dt * (onFoot ? 4.2f : 1.9f);

            if (input.Jump && Grounded)
            {
                Velocity += Vector3.up * (onFoot ? 4.3f : 3.4f);
                Grounded = false;
            }
        }

        void Glide(float speed, float dt, bool technical, float rawTuck, bool tuckTapped)
        {
            var surface = tuning.For(Surface);
            // In open-world skiing, powder glides with buoyant freeride flow (still noticeably slower than groomers)
            float surfFriction = FreeExplore && Surface == Surface.Powder ? surface.friction * 0.78f : surface.friction;
            float surfSpeedDrag = FreeExplore && Surface == Surface.Powder ? surface.speedDrag * 0.62f : surface.speedDrag;
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal) * tuning.gravity;
            Vector3 v = Velocity + downhill * dt;
            float edge = Mathf.Abs(Edge);
            float support = tuning.gravity * normal.y;
            if (speed > 1 && !ridingRock)
            {
                Vector3 ahead = Position + Velocity / speed;
                support += Vector3.Dot(Normal(ahead) - normal, -Velocity) * speed;
            }
            Load = Mathf.Clamp(support / tuning.gravity, 0, 3);

            // Low-speed rhythmic double-poling / skating, sidestepping & high-speed aerodynamic tuck in open-world skiing
            PolePush = 0f;
            PumpBoost = Mathf.MoveTowards(PumpBoost, 0f, dt * 3.8f);
            if (FreeExplore)
            {
                Vector3 skiForward = Vector3.ProjectOnPlane(Quaternion.Euler(0, Heading, 0) * Vector3.forward, normal).normalized;

                // 1. Rhythmic Double-Poling & Ski-Skating (discrete physical stroke pulses below ~8.5-9.5 m/s;
                //    NO smooth invisible electric motor! Tapping W rhythmically yields snappier, stronger strokes!)
                bool canPole = speed < 9.4f && Brake < 0.2f && !Switch;
                if (canPole && (tuckTapped || (rawTuck > 0.15f && poleStrokeTime < 0f)))
                {
                    if (tuckTapped && (poleStrokeTime < 0f || poleStrokeTime >= poleStrokeDur * 0.62f))
                    {
                        // Crisp athletic double-pole tap: starts ready to plant cleanly with a rhythmic cadence bonus!
                        poleTapBonus = 1.34f;
                        poleStrokeDur = 0.66f;
                        poleStrokeTime = poleStrokeTime < 0f ? poleStrokeDur * 0.24f : 0f;
                    }
                    else if (poleStrokeTime < 0f)
                    {
                        // Holding W at low speed cycles steady human double-pole strokes
                        poleTapBonus = 1.0f;
                        poleStrokeDur = 0.84f;
                        poleStrokeTime = poleStrokeDur * 0.24f;
                    }
                }

                if (poleStrokeTime >= 0f)
                {
                    poleStrokeTime += dt;
                    float u = poleStrokeTime / Mathf.Max(0.2f, poleStrokeDur);
                    if (u >= 1f)
                    {
                        if (canPole && rawTuck > 0.15f)
                        {
                            poleTapBonus = 1.0f;
                            poleStrokeDur = 0.84f;
                            poleStrokeTime -= poleStrokeDur;
                            u = poleStrokeTime / poleStrokeDur;
                        }
                        else
                        {
                            poleStrokeTime = -1f;
                            u = 1f;
                        }
                    }

                    if (poleStrokeTime >= 0f)
                    {
                        PoleCycle = u * (Mathf.PI * 2f);
                        // Discrete physical stroke: 0..0.28 reach forward, 0.28..0.74 plant & drive pulse, 0.74..1.0 glide!
                        float drive = (u >= 0.28f && u <= 0.74f)
                            ? Mathf.Sin(((u - 0.28f) / 0.46f) * Mathf.PI)
                            : 0f;
                        float maxPoleSpeed = poleTapBonus > 1.05f ? 9.4f : 8.2f;
                        float speedTaper = Mathf.Clamp01(1f - speed / maxPoleSpeed);
                        float uphillPenalty = Mathf.Clamp01(1f - Mathf.Max(0f, skiForward.y) * 2.4f);
                        float rockPenalty = Surface == Surface.Rock ? 0.52f : 1f;
                        float pushAccel = drive * 10.6f * poleTapBonus * speedTaper * uphillPenalty * rockPenalty;
                        v += skiForward * (pushAccel * dt);
                        // Active poling presence drives synchronized double-pole arm & torso animation
                        PolePush = Mathf.Clamp01(speedTaper * uphillPenalty * (0.45f + 0.55f * drive));
                        StridePhase += (2.4f + speed * 0.35f) * dt;
                    }
                }
                else
                {
                    PoleCycle = Mathf.MoveTowards(PoleCycle, 0f, dt * 6f);
                }

                // 2. True Aerodynamic Downhill Tuck: engages purely at gliding speed (> 4.5 m/s) to cut air drag
                //    (ZERO fake forward thrust!), naturally rising slightly when cranking sharp edge angles!
                float speedGate = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4.2f, 8.6f, speed));
                float targetAero = (!Switch && Brake < 0.12f)
                    ? Mathf.Clamp01(Tuck * speedGate * (1f - 0.36f * edge))
                    : 0f;
                AeroTuck = Mathf.MoveTowards(AeroTuck, targetAero, dt * (targetAero > AeroTuck ? 3.8f : 6.2f));

                // 3. Terrain-Roller Pumping: pressing skis down the backside of rollers / gully compressions
                //    converts vertical terrain relief into authentic forward momentum!
                if (Load < 0.90f && speed > 4.2f)
                    crestMemory = Mathf.Min(1f, crestMemory + (0.90f - Load) * 3.8f * dt);
                else
                    crestMemory = Mathf.MoveTowards(crestMemory, 0f, 1.25f * dt);

                if (crestMemory > 0.04f && Load > 1.03f && speed > 4.2f && Brake < 0.1f && Surface != Surface.Rock)
                {
                    float compLoad = Mathf.Clamp01((Load - 1.03f) * 1.45f);
                    float activePump = 0.42f + 0.58f * Mathf.Max(rawTuck, technical ? 0.95f : 0f);
                    float pumpAccel = compLoad * crestMemory * activePump * 4.6f;
                    Vector3 travelDir = v.sqrMagnitude > 1e-4f ? v.normalized : skiForward;
                    v += travelDir * (pumpAccel * dt);
                    PumpBoost = Mathf.Max(PumpBoost, Mathf.Clamp01(pumpAccel / 2.8f));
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
            else
            {
                AeroTuck = 0f;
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

            // Real skiing trade-off: staying tucked low widens your turn radius (super-G arcs);
            // rising out of the tuck restores snappy slalom carving & tight skid turns!
            float tuckRadiusScale = FreeExplore ? 1f + 0.68f * AeroTuck : 1f;
            float tightTurnBoost = FreeExplore ? 1f + 0.55f * Brake : 1f;
            float effRadius = (radius * tuckRadiusScale) / tightTurnBoost;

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
                    float slashRate = Mathf.Lerp(125f, 192f, Brake);
                    Heading = WrapAngle(Mathf.MoveTowardsAngle(Heading, targetStopDeg, slashRate * dt));
                    float stopStrength = Brake * Mathf.Clamp01((speed - 1.5f) / 4.2f);
                    HockeyStop = Mathf.MoveTowards(HockeyStop, hockeySide * stopStrength, dt * 3.4f);
                }
                else
                {
                    if (Brake < 0.08f) hockeySide = 0f;
                    HockeyStop = Mathf.MoveTowards(HockeyStop, 0f, dt * 8.5f);

                    float baseYawDeg = yaw * Mathf.Rad2Deg;
                    if (speed <= 2.6f)
                    {
                        // Responsive grounded low-speed kick-turn / step around in place (easy to turn off obstacles/flats).
                        float slowRate = Mathf.Lerp(technical ? 105f : 92f, technical ? 0.72f * tuning.pivotRate : 0f, Mathf.SmoothStep(0, 1, speed / 2.6f));
                        Heading = WrapAngle(Heading + (baseYawDeg + Edge * slowRate) * dt);
                    }
                    else
                    {
                        // Measure slip angle relative to nearest ski end (forward or switch).
                        float refTravel = Switch ? WrapAngle(Travel + 180f) : Travel;
                        float driftDeg = Mathf.DeltaAngle(refTravel, Heading);
                        float pivotAuth = technical
                            ? 0.72f
                            : 0.20f * Mathf.InverseLerp(0.65f, 1f, edge) * (1f - 0.65f * AeroTuck);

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

            // A skidding ski spends its grip plowing snow instead of carving a second braking arc.
            if (Surface != Surface.Rock) capacity *= 1f - .87f * Mathf.Abs(HockeyStop);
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

                // 4. Clean Carve-Exit Rebound: loading a genuine high-g rail-to-rail arc stores ski camber energy
                //    that snaps forward as you release the edge into the next turn (cannot be farmed by flat wiggling!)
                if (edge > 0.42f && skid < 0.20f && Brake < 0.08f && speed > 6.5f
                    && Mathf.Abs(SideForce) > 3.5f && Surface != Surface.Rock && Surface != Surface.Ice)
                {
                    carveEnergy = Mathf.Min(1f, carveEnergy + edge * Mathf.Clamp01(Load) * 0.95f * dt);
                }
                else if (carveEnergy > 0.05f && edge < prevAbsEdge - 0.01f && Brake < 0.1f && skid < 0.26f)
                {
                    float releaseSnap = Mathf.Min(carveEnergy, (prevAbsEdge - edge) * 2.2f + dt * 1.8f);
                    carveEnergy = Mathf.Max(0f, carveEnergy - releaseSnap);
                    if (v.sqrMagnitude > 1f)
                    {
                        v += v.normalized * (releaseSnap * 1.55f);
                        PumpBoost = Mathf.Max(PumpBoost, Mathf.Clamp01(releaseSnap * 3.5f));
                    }
                }
                else
                {
                    carveEnergy = Mathf.MoveTowards(carveEnergy, 0f, (skid > 0.25f ? 2.4f : 0.75f) * dt);
                }
                prevAbsEdge = edge;
            }
            float drag;
            if (FreeExplore)
            {
                // Distinct real alpine drag contrast: upright athletic skiing (~75-85 km/h on reds)
                // vs sleek aerodynamic tuck (~105-135+ km/h on steep faces) purely via drag reduction!
                drag = Mathf.Lerp(tuning.uprightDrag * 0.78f, tuning.tuckDrag * 0.56f, AeroTuck);
            }
            else
            {
                drag = Mathf.Lerp(tuning.uprightDrag, tuning.tuckDrag, Tuck);
            }
            drag += surfSpeedDrag;
            float brakeMult = 1f;
            if (FreeExplore && !technical && Brake > 0.12f)
            {
                float transverse = Mathf.Abs(Mathf.Sin(Mathf.DeltaAngle(Travel, Heading) * Mathf.Deg2Rad));
                float biteAcross = Mathf.SmoothStep(.16f, .81f, transverse * transverse);
                brakeMult = Surface == Surface.Rock ? .8f + .42f * transverse
                    : Mathf.Lerp(1f, biteAcross, Mathf.InverseLerp(1.5f, 3.5f, speed));
            }
            // Sloppy high-angle skidding dissipates extra snow-plowing resistance (rewarding clean carving!)
            float skidDrag = FreeExplore && !technical && Brake < 0.1f && skid > 0.22f
                ? (skid - 0.22f) * (skid - 0.22f) * surface.braking * 0.18f
                : 0f;
            float resistance = surfFriction * tuning.gravity * Load + drag * v.sqrMagnitude + skidDrag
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
            // Effortless freestyle air control on BOTH Keyboard & Gamepad:
            // - A / D (Left Stick X) spins smoothly right away (320 deg/s) with ZERO Shift needed!
            // - Holding Shift / LB boosts rotation speed to full pro spinRate (384 deg/s, exact test parity!)
            // - W / S (Left Stick Y) pitches smooth Frontflips & Backflips; combining with A/D produces 3D off-axis Corks/Rodeos!
            float baseSpinSpeed = input.Technical ? tuning.spinRate : tuning.spinRate * 0.84f;
            float targetSpin = turn * baseSpinSpeed;
            spinRate = Mathf.MoveTowards(spinRate, targetSpin, 2400f * dt);

            // Smart pitch arming:
            // - A held W tuck across the lip won't accidentally frontflip you on tick 1 until you release & press W,
            // - Pressing S (or Stick Down) ALWAYS arms immediately so Backflips out of a full-speed tuck are effortless!
            float rawPitch = Mathf.Abs(input.AirPitch) > 0.05f ? input.AirPitch : (input.Tuck - input.Brake);
            if (input.Tuck < .1f && input.Brake < .1f && Mathf.Abs(input.AirPitch) < .1f) pitchArmed = true;
            if (rawPitch < -0.15f) pitchArmed = true;
            float pitch = pitchArmed ? Mathf.Clamp(rawPitch, -1f, 1f) : 0f;
            float maxFlipSpeed = input.Technical ? tuning.flipRate : tuning.flipRate * 0.84f;
            flipRate = Mathf.MoveTowards(flipRate, pitch * maxFlipSpeed, 3000f * dt);

            // Stylish 3D off-axis Cork / Misty / Rodeo roll when combining Spin + Flip!
            bool corking = Mathf.Abs(turn) > 0.25f && Mathf.Abs(pitch) > 0.25f;
            float targetRoll = corking ? -Mathf.Sign(turn) * (pitch > 0f ? 38f : 44f) : 0f;
            float rollSpeed = corking ? 220f : 165f;
            Roll = Mathf.MoveTowards(Roll, targetRoll, rollSpeed * dt);

            Spin += spinRate * dt;
            Heading = WrapAngle(Heading + spinRate * dt);
            Flip += flipRate * dt;

            // Smart Auto-Stomp Landing Assist (when enabled in Settings, ON by default):
            // Releasing W/S near upright gently finishes the flip so you spot the landing instead of faceplanting,
            // and releasing A/D gently squares your skis forward or switch for buttery stomps!
            if (LandingAssist > 0.5f)
            {
                if (Mathf.Abs(pitch) < 0.08f && Mathf.Abs(Flip) > 18f)
                {
                    float nearest360 = Mathf.Round(Flip / 360f) * 360f;
                    float flipErr = nearest360 - Flip;
                    if (Mathf.Abs(flipErr) < 78f)
                    {
                        float step = Mathf.Sign(flipErr) * Mathf.Min(Mathf.Abs(flipErr), 245f * dt);
                        Flip += step;
                    }
                }
                if (Mathf.Abs(turn) < 0.08f && Mathf.Abs(spinRate) < 85f && Mathf.Abs(Spin) > 35f && Speed > 3f)
                {
                    float travelYaw = Mathf.Atan2(Velocity.x, Velocity.z) * Mathf.Rad2Deg;
                    float fwdErr = Mathf.DeltaAngle(Heading, travelYaw);
                    float swErr  = Mathf.DeltaAngle(Heading, WrapAngle(travelYaw + 180f));
                    float bestErr = Mathf.Abs(fwdErr) <= Mathf.Abs(swErr) ? fwdErr : swErr;
                    if (Mathf.Abs(bestErr) < 48f)
                    {
                        float yawStep = Mathf.Sign(bestErr) * Mathf.Min(Mathf.Abs(bestErr), 180f * dt);
                        Heading = WrapAngle(Heading + yawStep);
                        Spin += yawStep;
                    }
                }
            }

            // Distinct grab style selection (Left-Click / Q / Gamepad RB + WASD/Stick, plus bonus F/Z/J/L/X shortcuts)
            GrabStyle wantStyle = input.GrabType;
            if (wantStyle == GrabStyle.None && input.Grab)
                wantStyle = GrabStyle.Safety;
            bool grabbing = wantStyle != GrabStyle.None;
            if (grabbing) ActiveGrab = wantStyle;
            float grabReleaseRate = LandingAssist > 0.5f ? 9.5f : 6f;
            Grab = Mathf.MoveTowards(Grab, grabbing ? 1f : 0f, (grabbing ? 6.5f : grabReleaseRate) * dt);
            if (Grab < 0.04f && !grabbing) ActiveGrab = GrabStyle.None;
        }

        void StepRailGrind(SkiInput input, float turn, float dt)
        {
            if (Rails == null || !Rails.SampleRail(activeRailIndex, railDistAlong, out var snap))
            {
                ExitRail(false, 0f);
                return;
            }

            float gravAlong = Vector3.Dot(Vector3.down * tuning.gravity, snap.Tangent);
            float railFriction = snap.IsBox ? 0.022f : 0.014f;
            railSpeed = Mathf.Max(3.4f, railSpeed + (gravAlong - railFriction * tuning.gravity) * dt);
            float step = railSpeed * dt;
            railDistAlong += step;
            GrindDistance += step;

            float railYaw = Mathf.Atan2(snap.Tangent.x, snap.Tangent.z) * Mathf.Rad2Deg;
            float stanceTurnRate = input.Technical ? 290f : 195f;
            if (Mathf.Abs(turn) > 0.1f)
            {
                railSpinYaw = WrapAngle(railSpinYaw + turn * stanceTurnRate * dt);
            }
            else
            {
                float nearest = Mathf.Round(railSpinYaw / 90f) * 90f;
                railSpinYaw = WrapAngle(Mathf.MoveTowardsAngle(railSpinYaw, nearest, 220f * dt));
            }
            Heading = WrapAngle(railYaw + railSpinYaw);
            GrindAngle = Mathf.Abs(Mathf.DeltaAngle(0f, railSpinYaw));

            float wantPress = Mathf.Abs(input.AirPitch) > 0.1f ? input.AirPitch : (input.Tuck - input.Brake);
            GrindPress = Mathf.MoveTowards(GrindPress, Mathf.Clamp(wantPress, -1f, 1f), dt * 7f);

            if (input.Jump)
            {
                ExitRail(jumpedOff: true, turn: turn, snap: snap);
                return;
            }

            if (railDistAlong >= snap.TotalLength - 0.05f)
            {
                ExitRail(jumpedOff: false, turn: turn, snap: snap);
                return;
            }

            Rails.SampleRail(activeRailIndex, railDistAlong, out snap);
            Position = snap.Position;
            Velocity = snap.Tangent * railSpeed;
            normal = snap.Up;
            Grounded = false;
            AirTime = 0f;
            Load = 1.0f;
            Edge = turn * 0.35f;
            AeroTuck = 0f;
            PolePush = 0f;
            RockScrape = 0f;
            Butter = 0f;
            GrindIsBox = snap.IsBox;
            ActiveRailName = snap.Name;
            Rotation = Quaternion.Slerp(Rotation, Orientation(snap.Up), 1f - Mathf.Exp(-24f * dt));
        }

        void ExitRail(bool jumpedOff, float turn, RailSnap snap = default)
        {
            lastRailIndex = activeRailIndex;
            activeRailIndex = -1;
            Grinding = false;
            GrindPress = 0f;
            railLockoutTimer = 0.26f;
            Grounded = false;
            AirTime = 0f;
            Spin = 0f;
            Flip = 0f;
            Roll = 0f;
            pitchArmed = true;
            takeoffUp = normal;
            airUp = Vector3.up;

            if (jumpedOff)
            {
                float pop = tuning.jumpSpeed * 0.96f;
                Vector3 railRight = Vector3.Cross(Vector3.up, snap.Tangent.sqrMagnitude > 0.1f ? snap.Tangent : Vector3.forward).normalized;
                Velocity += Vector3.up * pop + railRight * (turn * 1.45f);
                spinRate = turn * 180f;
                JumpCooldown = 0.25f;
            }
            else
            {
                Velocity += Vector3.up * Mathf.Max(1.25f, Velocity.y * 0.35f);
            }
        }

        void Land(Vector3 up, Surface landSurface)
        {
            // Both ski ends are valid. Measure the error from the nearer end.
            Vector3 flat = Vector3.ProjectOnPlane(Velocity, up);
            float across = Mathf.Abs(Vector3.Dot(flat, Orientation(up) * Vector3.right));
            float pitchError = Mathf.Abs(WrapAngle(Flip));
            float rollError = Mathf.Abs(WrapAngle(Roll));
            float allowance = Mathf.Clamp01(LandingAssist);
            float rockHarshness = landSurface == Surface.Rock ? Impact * 0.25f : 0f;
            float imbalance = Mathf.Max(0, across - 2.2f - allowance * 2.6f)
                + Mathf.Max(0, pitchError - 14 - allowance * 22) * .13f
                + Mathf.Max(0, rollError - 18 - allowance * 24) * .08f
                + Grab * 1.5f + rockHarshness;
            Crash = Impact > (landSurface == Surface.Rock ? 10.5f : 14.5f) || pitchError > 75 || imbalance > 12;
            Compression = Mathf.Clamp01((Impact + imbalance) / 8);
            // Landing compression absorbs vertical drop energy and scrubs a realistic fraction of glide speed
            float impactScrub = Mathf.Max(0f, Impact - 1.0f) * (landSurface == Surface.Powder ? 0.022f : 0.015f);
            Velocity = Crash ? Vector3.zero : flat * Mathf.Exp(-(.065f * imbalance + impactScrub));
            // Real knee-absorption recovery prevents pogo-stick jump spamming on tick 1 of landing!
            JumpCooldown = 0.36f + Compression * 0.22f;
            if (landSurface == Surface.Rock && Impact > 3.2f)
            {
                LastObstacleContact = new ObstacleContact {
                    Hit = true, Kind = ObstacleKind.Rock, ResolvedPosition = Position,
                    Normal = up, ImpactSpeed = Impact, ImpactCos = 0.75f
                };
            }
            flipRate = spinRate = rollRate = Flip = Roll = Grab = 0;
            ActiveGrab = GrabStyle.None;
            tookOffFromPipe = false;
        }

        public void Step(SkiInput input, float dt)
        {
            bool wasGrounded = Grounded;
            float speed = Speed;
            Impact = 0;
            LastObstacleContact = default;
            Compression = Mathf.MoveTowards(Compression, 0, dt / tuning.recoverySeconds);
            Stumble = Mathf.MoveTowards(Stumble, 0f, dt * 2.2f);
            if (railLockoutTimer > 0f)
            {
                railLockoutTimer = Mathf.Max(0f, railLockoutTimer - dt);
                if (railLockoutTimer <= 0f) lastRailIndex = -1;
            }
            if (Grounded)
            {
                JumpCooldown = Mathf.Max(0f, JumpCooldown - dt);
                jumpFatigue = Mathf.MoveTowards(jumpFatigue, 0f, dt * 0.45f);
            }
            float rawTuck = Mathf.Clamp01(input.Tuck);
            bool tuckHeld = rawTuck > 0.22f;
            bool tuckTapped = tuckHeld && !prevTuckHeld;
            prevTuckHeld = tuckHeld;

            float braking = Mathf.Clamp01(input.Brake);
            Brake = speed == 0 ? braking : Mathf.MoveTowards(Brake, braking, dt * 8);
            Tuck = Mathf.MoveTowards(Tuck, rawTuck * (1 - Brake), dt * 5);
            float turn = Mathf.Clamp(input.Turn, -1, 1);

            if (FreeExplore && Grinding)
            {
                StepRailGrind(input, turn, dt);
                Acceleration = (Speed - speed) / Mathf.Max(dt, 1e-4f);
                return;
            }

            if (Mode != TraversalMode.AlpineSkiing)
            {
                AeroTuck = 0f;
                PumpBoost = 0f;
                Butter = 0f;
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
                float edgeRate = FreeExplore ? tuning.weightTransfer * (1f - 0.30f * AeroTuck) : tuning.weightTransfer;
                Edge = Mathf.MoveTowards(Edge, Grounded ? turn : 0, dt * edgeRate);
                if (Grounded)
                {
                    float targetButter = FreeExplore && speed > 1.8f && Surface != Surface.Rock
                        ? Mathf.Clamp(input.ButterCmd, -1f, 1f)
                        : 0f;
                    Butter = Mathf.MoveTowards(Butter, targetButter, dt * 7.5f);
                    bool butterActive = Mathf.Abs(Butter) > 0.25f;

                    Glide(speed, dt, input.Technical || butterActive, butterActive ? 0f : rawTuck, !butterActive && tuckTapped);
                    if (FreeExplore)
                    {
                        bool loading = input.Technical || input.PreloadHold;
                        Preload = Mathf.MoveTowards(Preload, loading ? 1 : 0, 3 * dt);
                        if (loading && Mathf.Abs(turn) > 0.15f)
                            prewindTurn = Mathf.MoveTowards(prewindTurn, turn, dt * 4.5f);
                        else if (!loading)
                            prewindTurn = Mathf.MoveTowards(prewindTurn, 0f, dt * 5f);
                        Compression = Mathf.Max(Compression, Mathf.Clamp01((Load - 1) * .22f));
                    }
                    bool jumpAccepted = input.Jump && CanJump;
                    if (jumpAccepted)
                    {
                        if (FreeExplore)
                        {
                            // Pure gravity-opposed vertical pop + stamina fatigue:
                            // eliminates the slope-normal downhill speed exploit while keeping preloaded jumps & kickers crisp!
                            float fatigueMult = Mathf.Lerp(1f, 0.44f, jumpFatigue);
                            float popSpeed = tuning.jumpSpeed * (0.94f + (tuning.loadBoost + 0.04f) * Preload) * fatigueMult;
                            Vector3 popDir = Vector3.up;
                            if (Slope > 34f && Mathf.Abs(normal.x) > 0.45f)
                            {
                                popDir = (Vector3.up * 0.88f + new Vector3(normal.x, 0f, 0f).normalized * 0.34f).normalized;
                                popSpeed *= 1.18f;
                                tookOffFromPipe = true;
                            }
                            Velocity += popDir * popSpeed;
                            if (Mathf.Abs(prewindTurn) > 0.2f)
                                spinRate = prewindTurn * tuning.spinRate * 0.45f;
                            if (speed > 2.5f && Preload < 0.2f && !tookOffFromPipe)
                            {
                                Vector3 hVel = new(Velocity.x, 0f, Velocity.z);
                                float hMag = hVel.magnitude;
                                if (hMag > 0.5f)
                                {
                                    float check = Mathf.Min(0.42f, hMag * 0.032f);
                                    Velocity -= new Vector3((hVel.x / hMag) * check, 0f, (hVel.z / hMag) * check);
                                }
                            }
                            jumpFatigue = Mathf.Clamp01(jumpFatigue + 0.52f);
                            poleStrokeTime = -1f;
                            AeroTuck = 0f;
                            Butter = 0f;
                            prewindTurn = 0f;
                        }
                        else
                        {
                            Velocity += normal * (tuning.jumpSpeed * (1 + tuning.loadBoost * Preload));
                        }
                        Preload = 0;
                        Grounded = false;
                    }
                }
                else
                {
                    AeroTuck = Mathf.MoveTowards(AeroTuck, 0f, dt * 6f);
                    PumpBoost = Mathf.MoveTowards(PumpBoost, 0f, dt * 5f);
                    Butter = Mathf.MoveTowards(Butter, 0f, dt * 8f);
                    if (FreeExplore)
                    {
                        RotateInAir(input, turn, dt);
                        // Real aerodynamic air resistance continues acting in flight (prevents jump-spam bypassing drag!)
                        float airDrag = Mathf.Lerp(tuning.uprightDrag * 1.05f, tuning.tuckDrag * 1.10f,
                            Mathf.Clamp01(Grab * 0.65f + Tuck * 0.35f));
                        Velocity = Vector3.MoveTowards(Velocity, Vector3.zero, airDrag * Velocity.sqrMagnitude * dt);
                    }
                    else
                    {
                        Heading = Mathf.Clamp(Heading + turn * tuning.airTurnRate * dt, -90, 90);
                    }
                    Velocity += Vector3.down * (tuning.gravity * dt);
                }
            }

            Vector3 prevPos = Position;
            Vector3 next = Position + Velocity * dt;

            // Check magnetic 3D Terrain Park Rail & Box lock-on BEFORE terrain floor check!
            if (FreeExplore && Mode == TraversalMode.AlpineSkiing && Rails != null && speed > 2.2f
                && Rails.TryAcquireRail(prevPos, next, Velocity, lastRailIndex, out var railSnap))
            {
                Grinding = true;
                activeRailIndex = railSnap.RailIndex;
                railDistAlong = railSnap.DistanceAlong;
                railSpeed = Mathf.Max(4.2f, Vector3.Dot(Velocity, railSnap.Tangent));
                float railYaw = Mathf.Atan2(railSnap.Tangent.x, railSnap.Tangent.z) * Mathf.Rad2Deg;
                float relYaw = WrapAngle(Heading - railYaw);
                railSpinYaw = Mathf.Round(relYaw / 90f) * 90f;
                Heading = WrapAngle(railYaw + railSpinYaw);
                GrindAngle = Mathf.Abs(Mathf.DeltaAngle(0f, railSpinYaw));
                GrindPress = 0f;
                GrindDistance = 0f;
                GrindIsBox = railSnap.IsBox;
                ActiveRailName = railSnap.Name;
                Position = railSnap.Position;
                Velocity = railSnap.Tangent * railSpeed;
                normal = railSnap.Up;
                Grounded = false;
                ridingRock = false;
                AirTime = 0f;
                Flip = Roll = Grab = 0f;
                ActiveGrab = GrabStyle.None;
                spinRate = flipRate = rollRate = 0f;
                Impact = Mathf.Clamp(speed * 0.25f, 1.5f, 4.5f);
                Compression = Mathf.Clamp01(Impact / 9f);
                Rotation = Orientation(railSnap.Up);
                Acceleration = (Speed - speed) / Mathf.Max(dt, 1e-4f);
                return;
            }

            // Limit step-up from below, but sweep the full vertical fall when landing.
            float ceiling = Mathf.Max(prevPos.y, next.y) + .23f;
            float ground = Support(next, ceiling, out Vector3 up, out bool rock);
            if (Grounded && ridingRock && next.y - ground > .18f)
                Grounded = false;
            else if (Grounded && !rock && !ridingRock && Mode == TraversalMode.AlpineSkiing &&
                     next.y > ground + .0005f && ClearsCrest())
            {
                Grounded = false;
                if (FreeExplore && Slope > 34f && Mathf.Abs(normal.x) > 0.45f)
                {
                    Velocity += (Vector3.up * 0.72f + new Vector3(normal.x, 0f, 0f).normalized * 0.45f) * Mathf.Clamp(speed * 0.14f, 0.8f, 2.8f);
                    tookOffFromPipe = true;
                }
            }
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
                Spin = Preload = Roll = 0;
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

            // Swept 3D environmental obstacle collision resolution (trunks, boulders, crags, outcrops, cliff buttresses, logs)
            if (Obstacles != null && Obstacles.ResolveMovement(prevPos, next, Velocity, 0.34f, 1.72f, out var hit))
            {
                LastObstacleContact = hit;
                LastHitSpeed = hit.ImpactSpeed;
                next = hit.ResolvedPosition;
                float hitGround = Support(next, ceiling, out up, out rock);
                if (Grounded || next.y <= hitGround)
                {
                    next.y = hitGround;
                    Grounded = true;
                }
                // Post-ground-snap depenetration guard: pushing downhill on a steep slope lowers next.y,
                // which could touch the wider base of a tapered rock/buttress capsule — re-verify cleanly!
                if (FreeExplore && Obstacles.ResolveMovement(next, next, Vector3.zero, 0.34f, 1.72f, out var postHit))
                {
                    next = postHit.ResolvedPosition;
                    float postGround = Support(next, ceiling, out up, out rock);
                    if (Grounded || next.y <= postGround) next.y = postGround;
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

            ridingRock = Grounded && rock;
            Surface nextSurface = ridingRock ? Surface.Rock : snow.SurfaceAt(next.x, next.z);
            if (FreeExplore && Mode == TraversalMode.AlpineSkiing && !wasGrounded && Grounded)
                Land(up, nextSurface);

            // Realistic rock interaction:
            // In FreeExplore, skis SLIDE & SCRAPE across exposed granite slabs/scree with high friction & low edge grip
            // (never freezing into an invisible brick wall or snapping back inside nearby rock colliders!).
            if (!FreeExplore && Grounded && Mode != TraversalMode.OnFoot && nextSurface == Surface.Rock)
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
            RockScrape = FreeExplore && Grounded && Mode == TraversalMode.AlpineSkiing && nextSurface == Surface.Rock
                ? Mathf.Clamp01(Speed / 10f)
                : 0f;
            Acceleration = (Speed - speed) / Mathf.Max(dt, 1e-4f);
            // On extreme >26 deg couloirs & cliff faces, skis still hug the true slope while the body stays
            // naturally balanced upright against gravity instead of sticking perpendicular out of a sheer wall!
            Vector3 skiBodyUp = FreeExplore && Grounded
                ? Vector3.Slerp(normal, Vector3.up, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, 62f, Slope)) * 0.62f)
                : normal;
            Vector3 targetUp = Mode == TraversalMode.OnFoot
                ? Vector3.Slerp(up, Vector3.up, 0.72f)
                : (Grounded ? skiBodyUp : Vector3.Slerp(normal, Vector3.up, .45f));
            if (FreeExplore && !Grounded && Mode == TraversalMode.AlpineSkiing)
            {
                // Smoothly level the airborne reference frame toward the upcoming landing slope
                // while applying crisp 3D Flip + off-axis Cork Roll!
                Vector3 desiredAirUp = Vector3.Slerp(up, Vector3.up, 0.35f).normalized;
                airUp = Vector3.Slerp(airUp, desiredAirUp, 1f - Mathf.Exp(-3.2f * dt));
                Rotation = Orientation(airUp) * Quaternion.Euler(Flip, 0, Roll);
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
                Vector3 slid = vTang * 0.85f + n * 0.12f;
                Velocity = Grounded ? Vector3.ProjectOnPlane(slid, up) : new Vector3(slid.x, Velocity.y, slid.z);
                return;
            }

            bool heavyDirect = hit.IsDirect && hit.ImpactSpeed >= 4.5f;
            if (heavyDirect)
            {
                // Direct solid impact: strong speed loss + crisp outward recoil separation so slope gravity
                // NEVER immediately glues the skier back against the uphill face of a trunk or boulder!
                Vector3 tangDir = vTang.sqrMagnitude > 0.04f ? vTang.normalized : Vector3.Cross(Vector3.up, n).normalized;
                float bounceOut = Mathf.Clamp(0.95f + vInto * 0.07f, 0.95f, 1.85f);
                Vector3 damped = Vector3.ClampMagnitude(vTang * 0.24f + tangDir * 0.38f + n * bounceOut, 2.25f);
                Velocity = Grounded ? Vector3.ProjectOnPlane(damped, up) : new Vector3(damped.x, Mathf.Min(Velocity.y, 0.5f), damped.z);
                Impact = Mathf.Max(Impact, Mathf.Min(6f, hit.ImpactSpeed * 0.45f));
                Compression = Mathf.Clamp01(Compression + Mathf.Clamp(hit.ImpactSpeed / 14f, 0.45f, 0.92f));
                Stumble = Mathf.Clamp01(Stumble + Mathf.Clamp(hit.ImpactSpeed / 11f, 0.55f, 1.0f));
                AeroTuck = 0f;
                Edge *= 0.25f;
                if (Grounded && damped.sqrMagnitude > 0.25f)
                {
                    float escapeDeg = Mathf.Atan2(damped.x, damped.z) * Mathf.Rad2Deg;
                    if (Switch) escapeDeg += 180f;
                    Heading = WrapAngle(Mathf.LerpAngle(Heading, escapeDeg, 0.38f));
                }
            }
            else
            {
                // Glancing deflection & low-speed tree/rock brushing: smooth tangential slide + clean outward clearance!
                float grazeRatio = Mathf.Clamp01(hit.ImpactCos / 0.62f);
                float retention = Mathf.Lerp(0.90f, 0.58f, grazeRatio);
                float sepOut = Mathf.Clamp(0.32f + vInto * 0.055f, 0.32f, 0.90f);
                Vector3 deflected = vTang * retention + n * sepOut;

                // Anti-wedge step-out: if pinched in a multi-obstacle V-crevice or actively steering around a trunk/rock
                // at low speed, smoothly push outward & laterally in the steering direction so the skier NEVER gets wedged!
                if (Grounded && (hit.IsPinched || (hit.ImpactSpeed < 3.5f && Mathf.Abs(Edge) > 0.15f)))
                {
                    Vector3 tangRight = new Vector3(-n.z, 0f, n.x);
                    float sideSign = Mathf.Abs(Edge) > 0.10f ? Mathf.Sign(Edge) : (Vector3.Dot(vTang, tangRight) >= 0f ? 1f : -1f);
                    float escapeScale = hit.IsPinched ? 2.4f : 1.15f;
                    deflected += n * (hit.IsPinched ? 1.55f : 0.45f) + tangRight * (sideSign * escapeScale);
                }

                Velocity = Grounded ? Vector3.ProjectOnPlane(deflected, up) : new Vector3(deflected.x, Velocity.y, deflected.z);

                // Only deflect ski heading on real moving grazes (> 2.5 m/s) — never fight the player's steering
                // when turning out of a tree or boulder pocket at low speed!
                if (Grounded && hit.ImpactSpeed >= 2.5f && deflected.sqrMagnitude > 0.35f)
                {
                    float deflectHeading = Mathf.Atan2(deflected.x, deflected.z) * Mathf.Rad2Deg;
                    if (Switch) deflectHeading += 180;
                    Heading = WrapAngle(Mathf.LerpAngle(Heading, deflectHeading, Mathf.Lerp(0.30f, 0.60f, grazeRatio)));
                }
                float mildImp = hit.ImpactSpeed * hit.ImpactCos * 0.35f;
                Impact = Mathf.Max(Impact, mildImp);
                Compression = Mathf.Clamp01(Compression + Mathf.Clamp(mildImp / 8f, 0.08f, 0.46f));
                Stumble = Mathf.Clamp01(Stumble + Mathf.Clamp(mildImp / 7f, 0.12f, 0.55f));
            }
        }
    }
}
