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

        // Audio-thread filter state (stereo decorrelated channels)
        float bassL, bassR, midL, midR, hissL, hissR, forestL, forestR;
        float airSm, edgeSm, ringSm, powderSm, tourSm, forestSm;
        float impactEnv, stepEnv, clickEnv;
        float ringPhase, cordPhase;
        float sampleRateScale = 1f;
        uint seedL = 1539u, seedR = 7919u;

        // Main-thread event edge detectors
        volatile float targetPan;
        float pan;
        int lastStrideHalf = -1;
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

        internal void Drive(in SkierPoseState m, bool active, float canopyDensity, SkiContact[] skis, Transform listener, float landing, float poleStrike)
        {
            // Quiet living high-altitude mountain air even on the Main Menu or standing still!
            targetForest = Mathf.Clamp01(canopyDensity);
            if (!active)
            {
                targetWind = 0.045f;
                targetScrape = 0f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetTourSwish = 0f;
                targetPan = 0f;
                lastStrideHalf = -1;
                return;
            }

            float pace = Mathf.Clamp01(m.Speed / 28f);
            bool onFoot = m.Mode == TraversalMode.OnFoot;
            bool touring = m.Mode == TraversalMode.SkiTouring;

            // Alpine wind builds nonlinearly with speed + gentle ambient mountain breeze at rest
            targetWind = 0.045f + (0.35f * pace + 0.65f * pace * pace) * (1f - 0.32f * targetForest);

            if (landing > 0f) pendingImpact = Mathf.Max(pendingImpact, Mathf.Clamp01(landing * 1.5f));
            Vector3 source = Vector3.Lerp(skis[1].Point, skis[0].Point, skis[0].Pressure);
            targetPan = Mathf.Clamp(Vector3.Dot(listener.right, source - listener.position) * .85f, -.32f, .32f);
            Surface surface = skis[0].Pressure > .5f ? skis[0].Surface : skis[1].Surface;

            int strideHalf = Mathf.FloorToInt(m.StridePhase / Mathf.PI);
            if (onFoot && m.Grounded && m.Speed > .45f && strideHalf != lastStrideHalf)
            {
                lastStrideHalf = strideHalf;
                pendingFootstep = Mathf.Clamp01(.45f + m.Speed * .18f);
            }
            if (poleStrike != 0f)
            {
                clickPan = poleStrike * .38f * Vector3.Dot(listener.right, skis[0].Right);
                pendingPoleClick = touring ? .42f : .33f;
            }

            if (!m.Grounded || onFoot || surface == Surface.Rock)
            {
                targetScrape = 0f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetTourSwish = 0f;
                return;
            }

            if (touring)
            {
                targetTourSwish = Mathf.Clamp01(m.Speed / 2.8f) * 0.65f;
                targetScrape = targetTourSwish * 0.16f;
                targetEdgeRing = 0f;
                targetPowder = 0f;
                targetBrightness = 0.18f;
                return;
            }

            targetTourSwish = 0f;
            float load = Mathf.Clamp01(m.Load);
            float edgeSq = m.Edge * m.Edge;
            float slipBrake = Mathf.Clamp01(Mathf.Abs(m.Slip) / 3.0f + m.Brake);
            float baseContact = Mathf.Sqrt(pace) * (0.14f + 0.32f * edgeSq + 0.54f * slipBrake + m.Compression * 0.8f) * load;

            if (surface == Surface.Powder)
            {
                targetPowder = Mathf.Sqrt(pace) * (0.35f + 0.65f * edgeSq + 0.45f * slipBrake) * load;
                targetScrape = baseContact * 0.45f;
                targetEdgeRing = 0f;
                targetBrightness = 0.08f;
            }
            else if (surface == Surface.Ice)
            {
                targetPowder = 0f;
                targetScrape = baseContact * 1.15f;
                targetEdgeRing = Mathf.Sqrt(pace) * (0.28f + 0.72f * edgeSq + 0.4f * slipBrake) * load;
                targetBrightness = 0.78f;
            }
            else // Groomed corduroy
            {
                targetPowder = 0f;
                targetScrape = baseContact;
                targetEdgeRing = Mathf.Sqrt(pace) * edgeSq * 0.42f * load;
                targetBrightness = 0.30f;
            }
        }

        internal void RenderStereo(float[] data) => OnAudioFilterRead(data, 2);

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Consume main-thread one-shot triggers safely
            if (pendingImpact > 0f) { impactEnv = Mathf.Max(impactEnv, pendingImpact); pendingImpact = 0f; }
            if (pendingFootstep > 0f) { stepEnv = Mathf.Max(stepEnv, pendingFootstep); pendingFootstep = 0f; }
            if (pendingPoleClick > 0f) { clickEnv = Mathf.Max(clickEnv, pendingPoleClick); pendingPoleClick = 0f; }

            float master = targetMaster;
            float windVol = targetWindVol;
            float foleyVol = targetFoleyVol;
            float bright = targetBrightness;
            float sr = sampleRateScale;
            float impDecay = Mathf.Pow(0.99965f, sr);
            float stepDecay = Mathf.Pow(0.9988f, sr);
            float clickDecay = Mathf.Pow(0.9972f, sr);

            for (int i = 0; i < data.Length; i += channels)
            {
                seedL = unchecked(seedL * 1664525u + 1013904223u);
                seedR = unchecked(seedR * 1664525u + 1013904223u);
                float nL = (seedL >> 8) / 8388608f - 1f;
                float nR = (seedR >> 8) / 8388608f - 1f;

                // Smooth envelopes (sample-rate compensated for identical 44.1 / 48 kHz feel)
                pan += .001f * sr * (targetPan - pan);
                airSm += 0.0014f * sr * (targetWind - airSm);
                forestSm += 0.0006f * sr * (targetForest - forestSm);
                edgeSm += 0.0022f * sr * (targetScrape - edgeSm);
                ringSm += 0.0020f * sr * (targetEdgeRing - ringSm);
                powderSm += 0.0020f * sr * (targetPowder - powderSm);
                tourSm += 0.0025f * sr * (targetTourSwish - tourSm);

                // Multi-band stereo filters
                bassL += 0.018f * sr * (nL - bassL);
                bassR += 0.018f * sr * (nR - bassR);
                midL += 0.085f * sr * (nL - midL);
                midR += 0.085f * sr * (nR - midR);
                float brightStep = Mathf.Min(0.95f, bright * sr);
                hissL += brightStep * (nL - hissL);
                hissR += brightStep * (nR - hissR);
                forestL += 0.055f * sr * (nL - forestL);
                forestR += 0.055f * sr * (nR - forestR);

                // Subtle pine-bough breeze modulation + groomed corduroy micro-chatter
                cordPhase += (0.0045f + airSm * 0.014f) * sr;
                if (cordPhase > 6.2831853f) cordPhase -= 6.2831853f;
                float cordMod = 0.86f + 0.14f * Mathf.Sin(cordPhase * 12f);

                // Subtle resonant steel-edge carving bite on firm snow & ice
                ringPhase += (0.052f + bright * 0.045f) * sr;
                if (ringPhase > 6.2831853f) ringPhase -= 6.2831853f;
                float edgeBite = Mathf.Sin(ringPhase) * ringSm * 0.045f;

                // One-shot snow crunch & pole click decays
                float impactS = impactEnv * (bassL * 0.85f + (midL - bassL) * 0.45f) * 0.95f;
                impactEnv *= impDecay;
                float stepS = stepEnv * (midL - bassL * 0.6f) * 0.55f;
                stepEnv *= stepDecay;
                float clickS = clickEnv * (nL - midL) * 0.24f;
                clickEnv *= clickDecay;

                // Combine wind + forest breeze + snow surface contact + foley
                float windL = (0.58f * airSm * bassL + 0.14f * airSm * (midL - bassL) + 0.11f * forestSm * (forestL - bassL)) * windVol;
                float windR = (0.58f * airSm * bassR + 0.14f * airSm * (midR - bassR) + 0.11f * forestSm * (forestR - bassR)) * windVol;

                float skiL = (0.24f * edgeSm * (hissL - bassL) * cordMod + 0.28f * powderSm * (midL * 0.85f) + 0.16f * tourSm * (midL - bassL) + edgeBite + impactS + stepS + clickS * (1f - clickPan)) * foleyVol;
                float skiR = (0.24f * edgeSm * (hissR - bassR) * cordMod + 0.28f * powderSm * (midR * 0.85f) + 0.16f * tourSm * (midR - bassR) - edgeBite + impactS + stepS + clickS * (1f + clickPan)) * foleyVol;

                float outL = Mathf.Clamp((windL + skiL * (1f - pan)) * master, -0.95f, 0.95f);
                float outR = Mathf.Clamp((windR + skiR * (1f + pan)) * master, -0.95f, 0.95f);

                data[i] = outL;
                if (channels > 1) data[i + 1] = outR;
                for (int c = 2; c < channels; c++) data[i + c] = 0.5f * (outL + outR);
            }
        }
    }
}
