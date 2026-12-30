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
        volatile float targetPowder, targetPlume, targetShell, targetTourSwish, targetMaster = 0.85f, targetWindVol = 0.85f, targetFoleyVol = 0.90f;
        volatile float pendingImpact, pendingFootstep, pendingPoleClick;
        volatile bool pendingSoftLanding;

        // Audio-thread filter state (stereo decorrelated channels)
        float bassL, bassR, subL, subR, midL, midR, hissL, hissR, forestL, forestR;
        float airSm, edgeSm, ringSm, powderSm, plumeSm, shellSm, tourSm, forestSm;
        float impactEnv, stepEnv, clickEnv;
        bool impactSoft;
        float ringPhase, cordPhase, gustPhase;
        float sampleRateScale = 1f;
        uint seedL = 1539u, seedR = 7919u;

        // Main-thread event edge detectors
        volatile float targetPan;
        float pan;
        volatile float clickPan;

        void Awake()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-firstPersonFilm") >= 0)
                return;
            sampleRateScale = 48000f / Mathf.Max(22050, AudioSettings.outputSampleRate);
            var source = GetComponent<AudioSource>();
            source.loop = true;
            source.spatialBlend = 0f;
            source.Play();
        }

        public void SetVolumes(float master, float windVol, float foleyVol)
        {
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

        internal void Drive(in SkierPoseState m, bool active, float canopyDensity, SkiContact[] skis, Transform listener,
            float landing, float poleStrike, float windSpeed, float powderPlume = 0f, bool bootStrike = false)
        {
            // Quiet living high-altitude mountain air even on the Main Menu or standing still!
            targetForest = Mathf.Clamp01(canopyDensity) * Mathf.Clamp01(.24f + .14f * windSpeed);
            targetWind = .035f + .044f * windSpeed;
            if (!active)
            {
                targetScrape = 0f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetPlume = 0f;
                targetShell = 0f;
                targetTourSwish = 0f;
                targetPan = 0f;
                return;
            }

            float pace = Mathf.Clamp01(m.Speed / 28f);
            bool onFoot = m.Mode == TraversalMode.OnFoot;
            bool touring = m.Mode == TraversalMode.SkiTouring;

            // Alpine wind builds nonlinearly with speed & audibly hushes when ducking into sheltered spruce glades
            float tuckRush = m.AeroTuck * pace * 0.22f;
            targetWind += (0.34f * pace + 0.74f * pace * pace + tuckRush) * (1f - 0.38f * canopyDensity);
            // Subtle ski-shell / goggle air rush on fast carves, aero tucks & drops
            targetShell = !onFoot && !touring ? pace * pace * (0.28f + 0.72f * Mathf.Max(Mathf.Abs(m.Edge), m.AeroTuck * 0.85f)) : 0f;

            Vector3 source = Vector3.Lerp(skis[1].Point, skis[0].Point, skis[0].Pressure);
            targetPan = Mathf.Clamp(Vector3.Dot(listener.right, source - listener.position) * .88f, -.38f, .38f);
            Surface surface = skis[0].Pressure > .5f ? skis[0].Surface : skis[1].Surface;
            if (landing > 0f)
            {
                pendingImpact = Mathf.Max(pendingImpact, Mathf.Clamp01(landing * 1.65f));
                pendingSoftLanding = surface == Surface.Powder;
            }

            if (bootStrike) pendingFootstep = Mathf.Clamp01(.45f + m.Speed * .18f);
            if (poleStrike != 0f)
            {
                clickPan = poleStrike * .42f * Vector3.Dot(listener.right, skis[0].Right);
                pendingPoleClick = touring ? .42f : .35f;
            }

            // Distinct metallic steel-rail ring & slick plastic box slide while grinding Terrain Park rails/boxes!
            if (m.Grinding)
            {
                float gPace = Mathf.Clamp01(m.Speed / 16f);
                targetTourSwish = 0f;
                targetPowder = 0f;
                targetPlume = 0f;
                targetScrape = (0.55f + 0.75f * gPace) * (m.GrindIsBox ? 0.78f : 1.05f);
                targetEdgeRing = (0.45f + 0.85f * gPace) * (m.GrindIsBox ? 0.35f : 1.35f);
                targetBrightness = m.GrindIsBox ? 0.52f : 0.96f;
                return;
            }

            if (!m.Grounded || onFoot)
            {
                targetScrape = 0f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetPlume = Mathf.Clamp01(powderPlume * 0.4f);
                targetTourSwish = 0f;
                return;
            }

            // Realistic gritty steel-edge-on-granite rock scraping sound when sliding across exposed rock slabs!
            if (surface == Surface.Rock)
            {
                float rockDrive = Mathf.Clamp01(m.RockScrape + Mathf.Sqrt(pace) * 0.55f);
                targetTourSwish = 0f;
                targetPowder = 0f;
                targetPlume = 0f;
                targetScrape = rockDrive * (1.25f + 0.45f * Mathf.Abs(m.Edge));
                targetEdgeRing = rockDrive * 0.95f;
                targetBrightness = 0.94f;
                return;
            }

            if (touring)
            {
                targetTourSwish = Mathf.Clamp01(m.Speed / 2.8f) * 0.65f;
                targetScrape = targetTourSwish * 0.16f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetPlume = 0f;
                targetBrightness = 0.18f;
                return;
            }

            targetTourSwish = 0f;
            float load = Mathf.Clamp01(m.Load);
            float edgeSq = m.Edge * m.Edge;
            float slipBrake = Mathf.Clamp01(Mathf.Abs(m.Slip) / 3.0f + m.Brake + Mathf.Abs(m.HockeyStop));
            float baseContact = Mathf.Sqrt(pace) * (0.14f + 0.34f * edgeSq + 0.56f * slipBrake + m.Compression * 0.85f) * load;

            if (surface == Surface.Powder)
            {
                targetPowder = Mathf.Sqrt(pace) * (0.48f + 0.72f * edgeSq + 0.58f * slipBrake) * load;
                targetPlume  = Mathf.Clamp01(powderPlume * 1.15f + targetPowder * 0.45f);
                targetScrape = baseContact * 0.38f;
                targetEdgeRing = 0f;
                targetBrightness = 0.08f;
            }
            else if (surface == Surface.Ice)
            {
                targetPowder = 0f;
                targetPlume  = Mathf.Clamp01(powderPlume * 0.30f);
                targetScrape = baseContact * 1.18f;
                targetEdgeRing = Mathf.Sqrt(pace) * (0.30f + 0.74f * edgeSq + 0.42f * slipBrake) * load;
                targetBrightness = 0.78f;
            }
            else // Groomed corduroy
            {
                targetPowder = 0f;
                targetPlume  = Mathf.Clamp01(powderPlume * 0.55f);
                targetScrape = baseContact;
                targetEdgeRing = Mathf.Sqrt(pace) * edgeSq * 0.44f * load;
                targetBrightness = 0.30f;
            }
        }

        internal void SetOffline(bool offline)
        {
            var source = GetComponent<AudioSource>();
            if (offline) source.Stop();
            sampleRateScale = offline ? 1f : 48000f / Mathf.Max(22050, AudioSettings.outputSampleRate);
            if (!offline) source.Play();
        }

        internal void RenderStereo(float[] data) => OnAudioFilterRead(data, 2);

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Consume main-thread one-shot triggers safely
            if (pendingImpact > 0f) { impactEnv = Mathf.Max(impactEnv, pendingImpact); impactSoft = pendingSoftLanding; pendingImpact = 0f; }
            if (pendingFootstep > 0f) { stepEnv = Mathf.Max(stepEnv, pendingFootstep); pendingFootstep = 0f; }
            if (pendingPoleClick > 0f) { clickEnv = Mathf.Max(clickEnv, pendingPoleClick); pendingPoleClick = 0f; }

            float master = targetMaster;
            float windVol = targetWindVol;
            float foleyVol = targetFoleyVol;
            float bright = targetBrightness;
            float sr = sampleRateScale;
            float impDecay = Mathf.Pow(impactSoft ? 0.99978f : 0.99962f, sr);
            float stepDecay = Mathf.Pow(0.9988f, sr);
            float clickDecay = Mathf.Pow(0.9972f, sr);

            for (int i = 0; i < data.Length; i += channels)
            {
                seedL = unchecked(seedL * 1664525u + 1013904223u);
                seedR = unchecked(seedR * 1664525u + 1013904223u);
                float nL = (seedL >> 8) / 8388608f - 1f;
                float nR = (seedR >> 8) / 8388608f - 1f;

                // Smooth envelopes (sample-rate compensated for identical 44.1 / 48 kHz feel)
                pan += .0012f * sr * (targetPan - pan);
                airSm += 0.0014f * sr * (targetWind - airSm);
                forestSm += 0.0006f * sr * (targetForest - forestSm);
                edgeSm += 0.0022f * sr * (targetScrape - edgeSm);
                ringSm += 0.0020f * sr * (targetEdgeRing - ringSm);
                powderSm += 0.0024f * sr * (targetPowder - powderSm);
                plumeSm += 0.0026f * sr * (targetPlume - plumeSm);
                shellSm += 0.0018f * sr * (targetShell - shellSm);
                tourSm += 0.0025f * sr * (targetTourSwish - tourSm);

                // Multi-band stereo filters (including sub-bass velvety powder billow band)
                subL += 0.0075f * sr * (nL - subL);
                subR += 0.0075f * sr * (nR - subR);
                bassL += 0.018f * sr * (nL - bassL);
                bassR += 0.018f * sr * (nR - bassR);
                midL += 0.085f * sr * (nL - midL);
                midR += 0.085f * sr * (nR - midR);
                float brightStep = Mathf.Min(0.95f, bright * sr);
                hissL += brightStep * (nL - hissL);
                hissR += brightStep * (nR - hissR);
                forestL += 0.055f * sr * (nL - forestL);
                forestR += 0.055f * sr * (nR - forestR);

                // Organic alpine ridge gust breathing + groomed corduroy micro-chatter
                gustPhase += 0.000038f * sr;
                if (gustPhase > 6.2831853f) gustPhase -= 6.2831853f;
                float gustMod = 0.88f + 0.14f * Mathf.Sin(gustPhase) + 0.06f * Mathf.Sin(gustPhase * 2.7f);

                cordPhase += (0.0045f + airSm * 0.014f) * sr;
                if (cordPhase > 6.2831853f) cordPhase -= 6.2831853f;
                float cordMod = 0.86f + 0.14f * Mathf.Sin(cordPhase * 12f);

                // Subtle resonant steel-edge carving bite on firm snow & ice
                ringPhase += (0.052f + bright * 0.045f) * sr;
                if (ringPhase > 6.2831853f) ringPhase -= 6.2831853f;
                float edgeBite = Mathf.Sin(ringPhase) * ringSm * 0.045f;

                // Surface-distinct landing touchdown: deep muffled snow-poof in powder vs crisp crunch on pack!
                float impactS = impactSoft
                    ? impactEnv * (subL * 1.15f + bassL * 0.65f + (midL - bassL) * 0.32f) * 1.05f
                    : impactEnv * (bassL * 0.85f + (midL - bassL) * 0.52f) * 0.98f;
                impactEnv *= impDecay;
                float stepS = stepEnv * (midL - bassL * 0.6f) * 0.55f;
                stepEnv *= stepDecay;
                float clickS = clickEnv * (nL - midL) * 0.24f;
                clickEnv *= clickDecay;

                // Combine stereo alpine wind + ridge gusts + forest boughs + shell rush + lush billowing powder swoosh
                float windL = (0.58f * airSm * gustMod * bassL + 0.15f * airSm * (midL - bassL) + 0.12f * forestSm * (forestL - bassL) + 0.08f * shellSm * (midL - bassL)) * windVol;
                float windR = (0.58f * airSm * gustMod * bassR + 0.15f * airSm * (midR - bassR) + 0.12f * forestSm * (forestR - bassR) + 0.08f * shellSm * (midR - bassR)) * windVol;

                // Lush dual-band stereo powder displacement: warm sub-cushion + billowing snow-spray swoosh!
                float powBillowL = 0.42f * powderSm * (subL * 1.05f + midL * 0.72f) + 0.22f * plumeSm * (midL - bassL * 0.4f);
                float powBillowR = 0.42f * powderSm * (subR * 1.05f + midR * 0.72f) + 0.22f * plumeSm * (midR - bassR * 0.4f);

                float skiL = (0.24f * edgeSm * (hissL - bassL) * cordMod + powBillowL + 0.16f * tourSm * (midL - bassL) + edgeBite + impactS + stepS + clickS * (1f - clickPan)) * foleyVol;
                float skiR = (0.24f * edgeSm * (hissR - bassR) * cordMod + powBillowR + 0.16f * tourSm * (midR - bassR) - edgeBite + impactS + stepS + clickS * (1f + clickPan)) * foleyVol;

                float outL = Mathf.Clamp((windL + skiL * (1f - pan)) * master, -0.95f, 0.95f);
                float outR = Mathf.Clamp((windR + skiR * (1f + pan)) * master, -0.95f, 0.95f);

                data[i] = outL;
                if (channels > 1) data[i + 1] = outR;
                for (int c = 2; c < channels; c++) data[i + c] = 0.5f * (outL + outR);
            }
        }
    }
}
