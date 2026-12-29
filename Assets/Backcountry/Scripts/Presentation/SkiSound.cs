using UnityEngine;

namespace Backcountry
{
    /// <summary>
    /// Multi-layered real-time stereo procedural alpine soundscape synthesized on the audio thread.
    /// Zero repeating loops: blends high-altitude mountain air ambiance, conifer forest bough rustle,
    /// speed-responsive wind rush, distinct groomed corduroy / soft powder / glassy ice ski contact,
    /// resonant steel-edge carving bite, landing touchdown crunch, ski pole stabs, climbing-skin
    /// touring swish, and crunchy on-foot bootpack footsteps.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class SkiSound : MonoBehaviour
    {
        volatile float targetWind, targetForest, targetScrape, targetEdgeRing, targetBrightness;
        volatile float targetPowder, targetTourSwish, targetMaster = 0.85f, targetWindVol = 0.85f, targetFoleyVol = 0.90f;
        volatile float pendingImpact, pendingFootstep, pendingPoleClick;

        volatile float gearVolume, environmentVolume, targetGear, targetBreath, targetResort, targetRock;
        volatile float windPan, treePan, resortPan, skiPan, texture, pendingShed;
        float rustle, gear, breath, resort, rock, shed, slow, rumble, breathPhase, liftPhase;
        float windSide, treeSide, resortSide, skiSide;
        readonly float[] reflections = new float[4096];
        int delayIndex;
        TraversalMode lastMode;

        // Audio-thread filter state (stereo decorrelated channels)
        float bassL, bassR, midL, midR, hissL, hissR;
        float airSm, edgeSm, ringSm, powderSm, tourSm, forestSm;
        float impactEnv, stepEnv, clickEnv, foot, crunch, buffeting, airPressure;
        float ringPhase, cordPhase;
        uint seedL = 1539u, seedR = 7919u;

        void Awake()
        {
            var source = GetComponent<AudioSource>();
            source.loop = true;
            source.spatialBlend = 0f;
            if (!RunCapture.ImmersionFilm) source.Play();
        }

        public void SetVolumes(float master, float windVol, float foleyVol, float equipment, float environment)
        {
            gearVolume = equipment;
            environmentVolume = environment;
            targetMaster = Mathf.Clamp01(master);
            targetWindVol = Mathf.Clamp01(windVol);
            targetFoleyVol = Mathf.Clamp01(foleyVol);
        }

        public void TriggerObstacleImpact(ObstacleKind kind, float speed, float impactCos)
        {
            float strength = Mathf.Clamp01((speed * (0.35f + 0.65f * impactCos)) / 14f);
            if (strength < 0.08f) return;
            pendingImpact = Mathf.Max(pendingImpact, Mathf.Clamp01(0.28f + strength * 0.72f));
            if (kind == ObstacleKind.Rock || kind == ObstacleKind.SignPost || kind == ObstacleKind.Building || kind == ObstacleKind.LiftTower)
                pendingPoleClick = Mathf.Max(pendingPoleClick, Mathf.Clamp01(0.35f + strength * 0.55f));
        }

        internal void Drive(SkiMotor m, bool active, SnowFeedback f, Transform listener)
        {
            Vector3 right = listener.right;
            float wind = f.wind.magnitude;
            windPan = -Vector3.Dot(f.wind.normalized, right) * .26f;
            targetWind = .026f + .032f * wind;
            Vector3 offset = f.tree - listener.position;
            treePan = Vector3.Dot(offset.normalized, right) * .56f;
            resortPan = Vector3.Dot(f.village.normalized, right) * .47f;
            targetForest = f.canopy * (.28f + wind * .3f);
            targetRock = f.rock;
            targetResort = f.resort;
            if (f.shed) pendingShed = Mathf.Clamp01(1 - offset.magnitude * .08f);

            targetGear = targetBreath = 0;
            if (!active)
            {
                targetScrape = targetEdgeRing = targetPowder = targetTourSwish = 0;
                return;
            }
            float pace = Mathf.Clamp01(m.Speed / 28f);
            bool onFoot = m.Mode == TraversalMode.OnFoot;
            bool touring = m.Mode == TraversalMode.SkiTouring;
            targetWind += Mathf.Pow(Mathf.Clamp01((m.Velocity - f.wind * .55f).magnitude / 30), 1.7f) * .84f;
            targetBrightness = f.snow.brightness;
            texture = f.chatter;
            skiPan = (1 - 2 * m.LeftPressure) * .32f;
            targetGear = Mathf.Clamp01(Mathf.Abs(m.Edge) * .3f + f.chatter + m.Compression + m.PolePush * .32f);
            targetBreath = onFoot || touring ? Mathf.Clamp01(m.Speed * .42f) : .08f;
            if (f.landing > .04f) pendingImpact = f.landing;
            if (f.hit.Hit) TriggerObstacleImpact(f.hit.Kind, f.hit.ImpactSpeed, f.hit.ImpactCos);
            if (m.Mode != lastMode || f.takeoff) pendingPoleClick = .28f;
            lastMode = m.Mode;
            if (f.step >= 0)
            {
                if (onFoot) pendingFootstep = Mathf.Clamp01(.34f + m.Speed * .13f);
                else if (touring || m.PolePush > .35f) pendingPoleClick = .31f;
            }
            if (!m.Grounded || onFoot)
            {
                targetScrape = 0f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetTourSwish = 0f;
                return;
            }

            if (touring)
            {
                targetTourSwish = Mathf.Clamp01(m.Speed / 2.8f) * (.36f + .28f * Mathf.Abs(Mathf.Cos(m.StridePhase)));
                targetScrape = targetTourSwish * 0.16f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetBrightness = 0.18f;
                return;
            }

            targetTourSwish = 0f;
            float load = Mathf.Clamp01(m.Load);
            float edgeSq = m.Edge * m.Edge;
            float slipBrake = f.skid;
            float baseContact = Mathf.Sqrt(pace) * (.19f + .23f * edgeSq + .5f * slipBrake + .44f * m.Compression) * load;
            float softness = Mathf.Clamp01(f.depth * 29);
            targetPowder = softness * Mathf.Sqrt(pace) * (.46f + .44f * edgeSq + .56f * slipBrake) * load;
            targetScrape = baseContact * (1 - .62f * softness);
            targetEdgeRing = Mathf.Sqrt(pace) * f.snow.roughness * (.14f + .8f * edgeSq + .42f * slipBrake) * load;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (!RunCapture.ImmersionFilm) Mix(data, channels);
        }

        internal void Mix(float[] data, int channels)
        {
            // Consume main-thread one-shot triggers safely
            if (pendingImpact > 0f) { impactEnv = Mathf.Max(impactEnv, pendingImpact); pendingImpact = 0f; }
            if (pendingFootstep > 0f) { stepEnv = Mathf.Max(stepEnv, pendingFootstep); pendingFootstep = 0f; }
            if (pendingPoleClick > 0f) { clickEnv = Mathf.Max(clickEnv, pendingPoleClick); pendingPoleClick = 0f; }

            if (pendingShed > 0) { shed = pendingShed; pendingShed = 0; }
            float master = targetMaster;
            float windVol = targetWindVol;
            float foleyVol = targetFoleyVol;
            float bright = targetBrightness;

            for (int i = 0; i < data.Length; i += channels)
            {
                seedL = unchecked(seedL * 1664525u + 1013904223u);
                seedR = unchecked(seedR * 1664525u + 1013904223u);
                float nL = (seedL >> 8) / 8388608f - 1f;
                float nR = (seedR >> 8) / 8388608f - 1f;

                // Smooth envelopes
                airSm += 0.0014f * (targetWind - airSm);
                forestSm += 0.0006f * (targetForest - forestSm);
                edgeSm += 0.0022f * (targetScrape - edgeSm);
                ringSm += 0.0020f * (targetEdgeRing - ringSm);
                powderSm += 0.0020f * (targetPowder - powderSm);
                tourSm += 0.0025f * (targetTourSwish - tourSm);

                gear += .001f * (targetGear - gear);
                breath += .0002f * (targetBreath - breath);
                resort += .0001f * (targetResort - resort);
                rock += .0004f * (targetRock - rock);
                windSide += .0005f * (windPan - windSide);
                treeSide += .0005f * (treePan - treeSide);
                skiSide += .001f * (skiPan - skiSide);
                resortSide += .0005f * (resortPan - resortSide);

                // Multi-band stereo filters
                bassL += 0.018f * (nL - bassL);
                bassR += 0.018f * (nR - bassR);
                midL += 0.085f * (nL - midL);
                midR += 0.085f * (nR - midR);
                hissL += bright * (nL - hissL);
                hissR += bright * (nR - hissR);

                slow += .003f * (nR - slow);
                rumble += .015f * (bassL - rumble);
                rustle += .03f * (hissR - rustle);
                breathPhase = (breathPhase + .000031f + breath * .000023f) % 6.2831853f;
                liftPhase = (liftPhase + .0086f + .0004f * slow) % 6.2831853f;

                // Subtle pine-bough breeze modulation + groomed corduroy micro-chatter
                cordPhase += 0.0045f + airSm * 0.014f;
                if (cordPhase > 6.2831853f) cordPhase -= 6.2831853f;
                float cordMod = 1 + (.09f + texture * .26f) * Mathf.Sin(cordPhase * 12f + slow * 12);

                // Subtle resonant steel-edge carving bite on firm snow & ice
                ringPhase += .048f + bright * .035f + slow * .18f;
                if (ringPhase > 6.2831853f) ringPhase -= 6.2831853f;
                float edgeBite = (Mathf.Sin(ringPhase) * .065f + hissL - midL) * ringSm * .083f * cordMod;

                // One-shot snow crunch & pole click decays
                crunch += .006f * (impactEnv - crunch);
                float impactS = crunch * (.68f * bassL + .72f * rumble + .26f * (midL - bassL));
                impactEnv *= .99956f;
                foot += .008f * (stepEnv - foot);
                float stepS = foot * (.31f * midL + .57f * rumble + bright * .16f * hissR);
                stepEnv *= .99936f;
                float clickS = clickEnv * (nL - midL) * 0.24f;
                clickEnv *= 0.9972f;

                float exhale = Mathf.Max(0, Mathf.Sin(breathPhase));
                float clothes = gear * (.042f * (midR - rustle) + .085f * rumble);
                float equipment = (clothes + clickS + breath * exhale * exhale * (rustle - bassR) * .19f) * gearVolume;
                float skiL = (.175f * edgeSm * (hissL - bassL) * cordMod + .48f * powderSm * (bassL + rumble * (1.6f + slow * 9))
                    + .16f * tourSm * (midL - bassL) + edgeBite + impactS + stepS) * foleyVol;
                float skiR = (.175f * edgeSm * (hissR - bassR) * cordMod + .48f * powderSm * (bassR + rumble * (1.6f + slow * 9))
                    + .16f * tourSm * (midR - bassR) + edgeBite + impactS + stepS) * foleyVol;
                float echo = reflections[delayIndex] * rock * .12f;
                reflections[delayIndex] = (skiL + skiR) * .5f;
                delayIndex = (delayIndex + 1) & 4095;
                float lift = resort * (.005f * Mathf.Sin(liftPhase) + .14f * slow + .036f * rustle);
                float needles = (forestSm * .115f + shed * .26f) * (midR - bassR);
                shed *= .99982f;
                float ambientL = (lift * (1 - resortSide) + needles * (1 - treeSide) + echo) * environmentVolume;
                float ambientR = (lift * (1 + resortSide) + needles * (1 + treeSide) + echo) * environmentVolume;
                // Slow pressure changes at the ears under gusts and at speed.
                buffeting += .00051f * (slow - buffeting);
                airPressure += .004f * (bassR - airPressure);
                float gust = (1 + Mathf.Clamp(buffeting * 19, -.4f, .4f)) * airSm * windVol;
                float windL = gust * (.48f * bassL + .085f * (midL - bassL) + airPressure * 1.25f);
                float windR = gust * (.48f * bassR + .085f * (midR - bassR) + airPressure * 1.25f);
                float outL = Mathf.Clamp((windL * (1 - windSide) + skiL * (1 - skiSide) + ambientL + equipment) * master, -.95f, .95f);
                float outR = Mathf.Clamp((windR * (1 + windSide) + skiR * (1 + skiSide) + ambientR + equipment) * master, -.95f, .95f);

                data[i] = outL;
                if (channels > 1) data[i + 1] = outR;
                for (int c = 2; c < channels; c++) data[i + c] = 0.5f * (outL + outR);
            }
        }
    }
}
