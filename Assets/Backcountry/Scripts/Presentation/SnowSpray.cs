using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    public struct LooseSnow
    {
        public Vector3 position, velocity;
        public float remaining;

        public void Step(Snowfield snow, float dt)
        {
            Vector3 normal = snow.Normal(position.x, position.z);
            // Sliding friction permits runout below the steeper release angle.
            velocity = Vector3.ProjectOnPlane(velocity + Vector3.down * (9.81f * dt), normal);
            velocity = Vector3.MoveTowards(velocity, Vector3.zero, (3.1f * normal.y + .016f * velocity.sqrMagnitude) * dt);
            position += velocity * dt;
            position.y = snow.Height(position.x, position.z);
            remaining -= dt;
            if (velocity.sqrMagnitude < .04f || position.x < snow.MinX || position.x > snow.MaxX ||
                position.z < snow.MinZ || position.z > snow.MaxZ) remaining = 0f;
        }
    }

    /// <summary>
    /// Physically grounded dual-layer ski snow displacement:
    /// 1. Crisp directional granular ski-edge spray (velocity-aligned snow crystal fans launched directly
    ///    off the loaded ski edges & front shovels with natural gravity arcs).
    /// 2. Delicate airy powder mist veil (zero rotation spin, aerodynamic air drag so snow erupts visibly
    ///    beside the ski tips in first person and naturally peels backward into a clean hanging roostertail).
    /// Zero mid-air camera-spawned blobs; every particle originates physically from ski-to-snow contact.
    /// </summary>
    sealed class SnowSpray
    {
        readonly ParticleSystem sprayGrains;
        readonly ParticleSystem powderMist;
        readonly LooseSnow[] slides = new LooseSnow[48];
        float release, slideTime;
        int nextSlide;
        public float SlideSound { get; private set; }
        float grainRemainder;
        float mistRemainder;
        float breathTime;

        /// <summary>
        /// Smoothed 0..1 intensity of active snow displacement around the skis
        /// (drives subtle stereo powder swoosh audio and peripheral vignette response).
        /// </summary>
        public float PowderPlumeIntensity { get; private set; }

        public SnowSpray(Transform root, Material material)
        {
            sprayGrains = BuildGrainSystem(root, material);
            powderMist = BuildMistSystem(root, material);
            var air = powderMist.velocityOverLifetime;
            air.enabled = true;
            air.space = ParticleSystemSimulationSpace.World;
        }

        static ParticleSystem BuildGrainSystem(Transform root, Material material)
        {
            var obj = new GameObject("Ski Spray Grains");
            obj.transform.SetParent(root, false);
            var ps = obj.AddComponent<ParticleSystem>();
            ps.Stop();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 540;
            main.gravityModifier = 0.78f;
            main.startColor = new Color(0.985f, 0.992f, 1f, 0.95f);

            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;

            // Bottom 2 rows (tiles 8..15) of SnowSprayAtlas: crisp granular snow-spray bursts!
            // WholeSheet + TwoConstants startFrame locks ONE random sprite per particle at birth (zero mid-flight flicker!).
            var texAnim = ps.textureSheetAnimation;
            texAnim.enabled = true;
            texAnim.mode = ParticleSystemAnimationMode.Grid;
            texAnim.numTilesX = 4;
            texAnim.numTilesY = 4;
            texAnim.animation = ParticleSystemAnimationType.WholeSheet;
            texAnim.cycleCount = 1;
            texAnim.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            texAnim.startFrame = new ParticleSystem.MinMaxCurve(0.5f, 0.999f);

            // Gentle air resistance slows fine snow flecks naturally along their ballistic arc
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 5.5f;
            drag.dampen = 0.05f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.72f), new Keyframe(0.32f, 1.06f), new Keyframe(1f, 0.86f)));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.96f, 0.98f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.98f, 0.07f), new GradientAlphaKey(0.78f, 0.60f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = material;
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.lengthScale = 1.08f;
            rend.velocityScale = 0.014f;
            rend.cameraVelocityScale = 0f; // Never distort with camera motion!
            rend.flip = new Vector3(0.5f, 0f, 0f); // Doubles horizontal variety while keeping sunlit top upright!
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = true;
            ps.Play();
            return ps;
        }

        internal static ParticleSystem BuildMistSystem(Transform root, Material material)
        {
            var obj = new GameObject("Powder Mist Veil");
            obj.transform.SetParent(root, false);
            var ps = obj.AddComponent<ParticleSystem>();
            ps.Stop();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 440;
            main.gravityModifier = 0.24f;
            main.startColor = new Color(0.985f, 0.992f, 1f, 0.64f);

            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;

            // Top 2 rows (tiles 0..7) of SnowSprayAtlas: delicate dry feathery powder plume fans!
            // WholeSheet + TwoConstants startFrame locks ONE static sprite per particle at birth (zero flicker or spin!).
            var texAnim = ps.textureSheetAnimation;
            texAnim.enabled = true;
            texAnim.mode = ParticleSystemAnimationMode.Grid;
            texAnim.numTilesX = 4;
            texAnim.numTilesY = 4;
            texAnim.animation = ParticleSystemAnimationType.WholeSheet;
            texAnim.cycleCount = 1;
            texAnim.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            texAnim.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.499f);

            // Real aerodynamic air drag: erupts visibly beside ski shovels, curls into an arch, then peels smoothly back!
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 3.2f;
            drag.dampen = 0.085f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.68f), new Keyframe(0.35f, 1.15f), new Keyframe(1f, 1.48f)));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.95f, 0.98f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.88f, 0.12f), new GradientAlphaKey(0.52f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = material;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.flip = new Vector3(0.5f, 0f, 0f); // 16 distinct upright cloud silhouettes!
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = true;
            ps.Play();
            return ps;
        }

        void AdvanceSlides(Snowfield snow, Vector3 listener, float dt)
        {
            const float step = 1f / 20f;
            slideTime += dt;
            while (slideTime >= step)
            {
                slideTime -= step;
                SlideSound = 0f;
                for (int i = 0; i < slides.Length; i++)
                {
                    ref var slide = ref slides[i];
                    if (slide.remaining <= 0f) continue;
                    slide.Step(snow, step);
                    if (slide.remaining <= 0f) continue;
                    float speed = slide.velocity.magnitude;
                    float strength = Mathf.Clamp01(speed * .15f) * Mathf.Clamp01(slide.remaining);
                    float distanceSq = (slide.position - listener).sqrMagnitude;
                    SlideSound = Mathf.Max(SlideSound, strength / (1f + distanceSq * .018f));
                    if (distanceSq > 6400f) continue;
                    var puff = new ParticleSystem.EmitParams {
                        position = slide.position + Vector3.up * .09f,
                        velocity = slide.velocity * .72f + Vector3.up * .5f,
                        startSize = .36f + .68f * strength,
                        startLifetime = .22f + .24f * strength,
                        startColor = new Color(.94f,.97f,1f,.32f * strength)
                    };
                    powderMist.Emit(puff, 1);
                    puff.velocity = slide.velocity + Vector3.up * .9f;
                    puff.startLifetime = .24f;
                    puff.startSize = .19f;
                    puff.startColor = new Color(1f,1f,1f,.8f * strength);
                    sprayGrains.Emit(puff, 1);
                }
            }
        }

        public void Update(Snowfield snow, Vector3 wind, in SkierPoseState pose, SkiContact[] contacts, float impact, float density, float dt,
            int bootStrike)
        {
            float clampedDt = Mathf.Min(dt, 0.05f);
            var air = powderMist.velocityOverLifetime;
            air.x = wind.x * .22f;
            air.z = wind.z * .22f;
            AdvanceSlides(snow, pose.Position, Mathf.Min(dt, .2f));
            if (bootStrike >= 0 && density > 0f && contacts[bootStrike].Surface != Surface.Rock)
                PolePuff(contacts[bootStrike].Point, pose.Velocity * .25f, contacts[bootStrike].Surface == Surface.Powder);
            // Grinding steel park rails & boxes emits crisp steel frost/spark flecks off ski edges!
            if (pose.Grinding)
            {
                PowderPlumeIntensity = Mathf.Lerp(PowderPlumeIntensity, 0f, 1f - Mathf.Exp(-8f * clampedDt));
                float sparkRate = Mathf.InverseLerp(2.5f, 16f, pose.Speed) * (pose.GrindIsBox ? 32f : 64f);
                grainRemainder += density * (clampedDt * sparkRate);
                int sparkCount = Mathf.Min(14, (int)grainRemainder);
                grainRemainder -= sparkCount;
                Color sparkCol = pose.GrindIsBox ? new Color(0.92f, 0.96f, 1f, 0.72f) : new Color(1.0f, 0.88f, 0.62f, 0.95f);
                for (int i = 0; i < sparkCount; i++)
                {
                    ref readonly var ski = ref contacts[i & 1];
                    float side = (i & 1) == 0 ? -1f : 1f;
                    sprayGrains.Emit(new ParticleSystem.EmitParams {
                        position = pose.Position + ski.Right * (side * Random.Range(0.05f, 0.18f)) + Vector3.up * 0.04f,
                        velocity = pose.Velocity * 0.45f + ski.Right * (side * Random.Range(0.8f, 2.4f))
                                 + Vector3.up * Random.Range(0.45f, 1.55f),
                        startLifetime = Random.Range(0.12f, 0.26f),
                        startSize = Random.Range(0.06f, 0.13f),
                        startColor = sparkCol
                    }, 1);
                }
                return;
            }

            if (!pose.Grounded || pose.Mode == TraversalMode.OnFoot)
            {
                PowderPlumeIntensity = Mathf.Lerp(PowderPlumeIntensity, 0f, 1f - Mathf.Exp(-6f * clampedDt));
                return;
            }

            // Sliding across exposed rock kicks up sparse dry granite-grit flecks instead of billowing white powder!
            if (pose.Surface == Surface.Rock)
            {
                PowderPlumeIntensity = Mathf.Lerp(PowderPlumeIntensity, 0f, 1f - Mathf.Exp(-8f * clampedDt));
                if (pose.Speed > 1.5f)
                {
                    float gritRate = Mathf.InverseLerp(1.5f, 16f, pose.Speed) * (36f + 55f * Mathf.Abs(pose.Edge));
                    grainRemainder += density * (clampedDt * gritRate);
                    int gritCount = Mathf.Min(12, (int)grainRemainder);
                    grainRemainder -= gritCount;
                    for (int i = 0; i < gritCount; i++)
                    {
                        ref readonly var ski = ref contacts[i & 1];
                        float side = (i & 1) == 0 ? -1f : 1f;
                        sprayGrains.Emit(new ParticleSystem.EmitParams {
                            position = ski.Point + ski.Forward * Random.Range(-0.25f, 0.45f) + ski.Up * 0.03f,
                            velocity = pose.Velocity * 0.55f + ski.Right * (side * Random.Range(0.7f, 2.2f))
                                     + ski.Up * Random.Range(0.45f, 1.35f),
                            startLifetime = Random.Range(0.16f, 0.30f),
                            startSize = Random.Range(0.08f, 0.16f),
                            startColor = new Color(0.56f, 0.55f, 0.53f, 0.72f)
                        }, 1);
                    }
                }
                return;
            }

            float skid = Mathf.Clamp01(Mathf.Abs(pose.Slip) / 3.8f + pose.Brake + Mathf.Abs(pose.HockeyStop));
            float edge = Mathf.Abs(pose.Edge) * Mathf.Clamp01(pose.Load);
            bool touring = pose.Mode == TraversalMode.SkiTouring;
            float speed = touring ? .18f * Mathf.InverseLerp(.2f, 3f, pose.Speed) : Mathf.InverseLerp(.6f, 13f, pose.Speed);
            float powder = (contacts[0].Surface == Surface.Powder ? 0.5f : 0f)
                         + (contacts[1].Surface == Surface.Powder ? 0.5f : 0f);
            float along = Vector3.Dot(pose.Velocity, contacts[0].Forward) < 0f ? -1f : 1f;

            // Only build strong plume intensity when actively carving, braking, landing, or plowing deep powder!
            float slash = Mathf.Abs(pose.HockeyStop) * Mathf.InverseLerp(.8f, 6f, Mathf.Abs(pose.Slip));
            float activeTurn = Mathf.Clamp01(edge * 0.95f + skid * 1.15f);
            if (!touring && pose.Surface != Surface.Ice && density > 0f)
            {
                float pitch = Mathf.InverseLerp(.927f, .766f, contacts[0].Up.y); // 22–40 degrees
                release += density * pitch * (.24f + .76f * powder)
                    * (clampedDt * speed * (4f + 6f * activeTurn + 6f * slash) + 4f * impact);
                while (release >= 1f)
                {
                    release--;
                    ref readonly var ski = ref contacts[nextSlide & 1];
                    int slot = nextSlide;
                    nextSlide = (nextSlide + 1) % slides.Length;
                    if (ski.Surface == Surface.Ice || ski.Surface == Surface.Rock) continue;
                    Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, ski.Up).normalized;
                    slides[slot] = new LooseSnow {
                        position = ski.Point,
                        velocity = pose.Velocity * .32f + downhill * (1.5f + 2f * pitch)
                            + ski.Right * ((slot % 2 == 0 ? -1f : 1f) * (.6f + 1.6f * skid)),
                        remaining = 1.6f + pitch * (2f + 3f * powder)
                    };
                }
            }
            float targetPlume = Mathf.Clamp01(
                speed * (powder * (0.30f + 0.70f * activeTurn) + (1f - powder) * (0.58f * activeTurn))
                + impact * (0.55f + 0.45f * powder));
            PowderPlumeIntensity = Mathf.Lerp(PowderPlumeIntensity, targetPlume, 1f - Mathf.Exp(-8f * clampedDt));

            // 1. CRISP DIRECTIONAL SKI-EDGE SNOW SPRAY (originates physically off front shovels & cutting edges!)
            // Quiet when straight-lining on groomers; crisp arcing snow spray fan when carving, braking, or plowing powder.
            float grainRate = speed * (
                powder * (158f + 165f * edge + 195f * skid) +
                (1f - powder) * (28f + 120f * edge + 170f * skid));
            grainRemainder += density * (clampedDt * Mathf.Min(290f, grainRate));
            int grainCount = Mathf.Min(34, (int)grainRemainder);
            grainRemainder -= grainCount;

            for (int i = 0; i < grainCount; i++)
            {
                int index = Random.value < contacts[0].Pressure ? 0 : 1;
                ref readonly var ski = ref contacts[index];
                if (ski.Surface == Surface.Rock) continue;
                bool soft = ski.Surface == Surface.Powder;
                bool ice = ski.Surface == Surface.Ice;
                float side = index == 0 ? -1f : 1f;
                // Spray cleanly outward toward the downhill/outside edge of the turn (or symmetrically parting in straight powder)
                float carveDir = Mathf.Abs(pose.Edge) > 0.14f ? -Mathf.Sign(pose.Edge) : side;
                float lateralDir = Mathf.Lerp(side, carveDir, Mathf.Clamp01(activeTurn * 0.92f));

                // Launch from front shovel & cutting edge so spray arcs visibly beside the ski tips in 1st person & 3rd person!
                float zAlong = soft ? Random.Range(0.62f, .94f) : Random.Range(0.48f, .90f);
                float outward = lateralDir * Random.Range(1.75f, soft ? 4.45f : 3.55f)
                              - Mathf.Clamp(pose.Slip, -3.5f, 3.5f) * 0.32f;
                float lift = (soft ? .55f + 1.95f * speed : .32f + .45f * speed) + 1.85f * edge + 2.05f * skid;
                float velInherit = soft ? Random.Range(0.95f, 1.08f) : Random.Range(0.84f, 0.98f);

                outward = Mathf.Lerp(outward, Mathf.Sign(pose.Slip) * 4.5f, slash);
                sprayGrains.Emit(new ParticleSystem.EmitParams {
                    position = ski.Point + ski.Forward * (along * zAlong)
                             + ski.Up * Random.Range(0.03f, 0.09f)
                             + ski.Right * (side * Random.Range(0.05f, 0.12f)),
                    velocity = pose.Velocity * velInherit
                             + ski.Forward * (along * Random.Range(soft ? 0.45f : 0.15f, soft ? 1.55f : 0.75f))
                             + ski.Right * outward
                             + ski.Up * (lift * Random.Range(0.78f, 1.35f)),
                    startLifetime = Random.Range(0.32f, soft ? 0.62f : 0.46f),
                    startSize = Random.Range(0.095f, soft ? 0.32f : 0.19f) * (ice ? 0.68f : 1f),
                    startColor = new Color(0.985f, 0.992f, 1f, soft ? 0.96f : (ice ? 0.80f : 0.90f))
                }, 1);
            }

            // 2. COHESIVE DRY-SNOW POWDER PLUME VEIL (arches cleanly off ski shovels & peels back with air drag!)
            float mistRate = speed * (
                powder * (94f + 105f * edge + 125f * skid) +
                (1f - powder) * (2f + 65f * edge + 105f * skid));
            mistRemainder += density * (clampedDt * Mathf.Min(190f, mistRate));
            int mistCount = Mathf.Min(24, (int)mistRemainder);
            mistRemainder -= mistCount;

            for (int i = 0; i < mistCount; i++)
            {
                int index = Random.value < contacts[0].Pressure ? 0 : 1;
                ref readonly var ski = ref contacts[index];
                if (ski.Surface == Surface.Rock) continue;
                bool soft = ski.Surface == Surface.Powder;
                bool ice = ski.Surface == Surface.Ice;
                float side = index == 0 ? -1f : 1f;
                float carveDir = Mathf.Abs(pose.Edge) > 0.14f ? -Mathf.Sign(pose.Edge) : side;
                float lateralDir = Mathf.Lerp(side, carveDir, Mathf.Clamp01(activeTurn * 0.90f));

                // Launch beside front shovels with gentle forward carry so the curling crest reads clearly beside the skis!
                float zAlong = soft ? Random.Range(0.62f, .94f) : Random.Range(0.38f, .86f);
                float outward = lateralDir * Random.Range(1.45f, soft ? 3.85f : 2.95f)
                              - Mathf.Clamp(pose.Slip, -3.5f, 3.5f) * 0.38f;
                float lift = (soft ? .38f + 1.32f * speed : .22f + .33f * speed) + 1.45f * edge + 1.65f * skid;
                float velInherit = soft ? Random.Range(0.94f, 1.06f) : Random.Range(0.78f, 0.92f);

                // The entire leading edge throws a curtain in the direction of the skid.
                float fan = ice ? 0f : slash * (soft ? 1f : .56f);
                if (fan > 0f)
                {
                    zAlong = Random.Range(-.82f, .94f);
                    outward = Mathf.Lerp(outward, Mathf.Sign(pose.Slip) * Random.Range(2f, 5f), slash);
                    lift += fan * 2.2f;
                    velInherit *= 1f - .5f * fan;
                }
                powderMist.Emit(new ParticleSystem.EmitParams {
                    position = ski.Point + ski.Forward * (along * zAlong)
                             + ski.Up * Random.Range(0.04f, soft ? 0.12f : 0.08f)
                             + ski.Right * (side * Random.Range(0.06f, 0.14f)),
                    velocity = pose.Velocity * velInherit
                             + ski.Forward * (along * (soft ? Random.Range(0.35f, 1.15f) : Random.Range(0.05f, 0.45f)))
                             + ski.Right * outward
                             + ski.Up * (lift * Random.Range(0.78f, 1.28f)),
                    startLifetime = Random.Range(0.44f, soft ? 0.82f : 0.58f) + fan * 1.2f,
                    startSize = (Random.Range(0.19f, soft ? 0.48f : 0.30f) + fan * .68f) * (ice ? 0.58f : 1f),
                    rotation = Random.Range(-28f, 28f), // Keep sunlit top upright & zero pinwheel spinning!
                    startColor = new Color(0.985f, 0.992f, 1f, soft ? 0.72f : 0.50f)
                }, 1);
            }

            // 3. CLEAN LANDING TOUCHDOWN SPRAY BURST (radiates low & wide off both skis on impact!)
            if (impact > 0.14f)
            {
                int nGrains = Mathf.Clamp(Mathf.RoundToInt(density * impact * (powder > 0.25f ? 26f : 16f)), 6, 26);
                int nMist = Mathf.Clamp(Mathf.RoundToInt(density * impact * (powder > 0.25f ? 16f : 9f)), 4, 16);
                for (int i = 0; i < nGrains; i++)
                {
                    ref readonly var ski = ref contacts[i & 1];
                    if (ski.Surface == Surface.Rock) continue;
                    bool soft = ski.Surface == Surface.Powder;
                    float ang = (i / (float)nGrains) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                    Vector3 radial = ski.Right * Mathf.Cos(ang) + ski.Forward * Mathf.Sin(ang);
                    sprayGrains.Emit(new ParticleSystem.EmitParams {
                        position = ski.Point + ski.Forward * (along * Random.Range(0.15f, 0.80f)) + radial * 0.10f + ski.Up * 0.04f,
                        velocity = pose.Velocity * 0.78f + radial * Random.Range(1.4f, soft ? 3.8f : 2.6f)
                                 + ski.Up * Random.Range(0.9f, soft ? 2.6f : 1.7f),
                        startLifetime = Random.Range(0.28f, soft ? 0.56f : 0.40f),
                        startSize = Random.Range(0.16f, soft ? 0.34f : 0.24f),
                        startColor = new Color(0.985f, 0.992f, 1f, 0.90f)
                    }, 1);
                }
                for (int i = 0; i < nMist; i++)
                {
                    ref readonly var ski = ref contacts[i & 1];
                    if (ski.Surface == Surface.Rock) continue;
                    bool soft = ski.Surface == Surface.Powder;
                    float ang = (i / (float)nMist) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
                    Vector3 radial = ski.Right * Mathf.Cos(ang) + ski.Forward * Mathf.Sin(ang);
                    powderMist.Emit(new ParticleSystem.EmitParams {
                        position = ski.Point + ski.Forward * (along * Random.Range(0.05f, 0.70f)) + radial * 0.14f + ski.Up * 0.06f,
                        velocity = pose.Velocity * 0.70f + radial * Random.Range(1.2f, soft ? 3.4f : 2.2f)
                                 + ski.Up * Random.Range(0.7f, soft ? 2.1f : 1.3f),
                        startLifetime = Random.Range(0.45f, soft ? 0.92f : 0.62f),
                        startSize = Random.Range(0.28f, soft ? 0.56f : 0.40f),
                        rotation = Random.Range(-28f, 28f),
                        startColor = new Color(0.985f, 0.992f, 1f, soft ? 0.66f : 0.46f)
                    }, 1);
                }
            }
        }

        public void PolePuff(Vector3 tipPos, Vector3 skierVel, bool soft)
        {
            int n = soft ? 5 : 3;
            for (int i = 0; i < n; i++)
            {
                Vector3 dir = new Vector3(Random.Range(-1f, 1f), Random.Range(0.4f, 1.2f), Random.Range(-1f, 1f)).normalized;
                sprayGrains.Emit(new ParticleSystem.EmitParams {
                    position = tipPos + Vector3.up * 0.04f,
                    velocity = skierVel * 0.55f + dir * Random.Range(0.6f, soft ? 1.8f : 1.1f),
                    startLifetime = Random.Range(0.20f, 0.36f),
                    startSize = Random.Range(0.09f, soft ? 0.18f : 0.13f),
                    startColor = new Color(0.985f, 0.992f, 1f, 0.78f)
                }, 1);
            }
            if (soft)
            {
                powderMist.Emit(new ParticleSystem.EmitParams {
                    position = tipPos + Vector3.up * 0.06f,
                    velocity = skierVel * 0.45f + Vector3.up * 0.65f,
                    startLifetime = 0.45f,
                    startSize = 0.22f,
                    rotation = Random.Range(-28f, 28f),
                    startColor = new Color(0.985f, 0.992f, 1f, 0.42f)
                }, 1);
            }
        }

        public void Breath(Camera camera, float speed, float dt)
        {
            if (speed > 0.65f) { breathTime = 0f; return; }
            breathTime += dt;
            if (breathTime < 3.8f) return;
            breathTime = 0f;
            var head = camera.transform;
            powderMist.Emit(new ParticleSystem.EmitParams {
                position = head.position + head.forward * 0.32f - Vector3.up * 0.16f + head.right * 0.03f,
                velocity = head.forward * 0.44f + head.right * 0.20f + Vector3.up * 0.08f,
                startLifetime = 0.85f,
                startSize = 0.19f,
                rotation = Random.Range(-25f, 25f),
                startColor = new Color(0.985f, 0.992f, 1f, 0.16f)
            }, 1);
        }

        public void Dispose() { }
        public void Clear()
        {
            System.Array.Clear(slides, 0, slides.Length);
            release = slideTime = SlideSound = 0f;
            nextSlide = 0;
            sprayGrains.Clear();
            powderMist.Clear();
            grainRemainder = mistRemainder = breathTime = PowderPlumeIntensity = 0f;
        }
    }
}
