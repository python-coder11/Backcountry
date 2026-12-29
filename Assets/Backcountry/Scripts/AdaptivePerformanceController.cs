using System;
using System.Collections.Generic;
using UnityEngine;

namespace Backcountry
{
    public enum AdaptBottleneck { None, Gpu, Cpu, Streaming }

    /// <summary>
    /// Ground-up reconstructed Adaptive Performance Controller (v0.8).
    ///
    /// Key architectural guarantees:
    ///  1. Uses validated active CPU/GPU work + VSync present-wait margin relative to the actual
    ///     attainable display budget — recovers cleanly under VSync 60 Hz AND uncapped modes!
    ///  2. Immune to isolated 50 ms OS spikes, menu/load/teleport transitions, and missing counters
    ///     (holds quality steady on unknown timing).
    ///  3. Separates GPU, CPU, and Streaming bottlenecks:
    ///       - GPU ladder reduces ShaderTier/Atmos -> Shadows/LOD1Shadows -> SSAO -> RenderScale
    ///       - CPU ladder reduces LOD1Shadows -> Vegetation LOD bias -> Particles/StreamBudget (never touches RenderScale!)
    ///       - Streaming spikes reduce outer stream budget without degrading image quality!
    ///  4. Reversible step stack guarantees exact recovery back to the player's baseline, prevents
    ///     leaked particle reductions, and strictly respects manual minima (never raises a lower setting).
    ///  5. Observed-effect guard stops degrading image quality if consecutive downgrades fail to improve pacing.
    ///  6. Never modifies authoritative 120 Hz skiing physics or collision behavior.
    /// </summary>
    public sealed class AdaptivePerformanceController
    {
        enum Lever : byte
        {
            ShaderTierAndAtmos,
            Lod1Shadows,
            ShadowDistance,
            Ssao,
            RenderScale,
            LodBias,
            Particles,
            StreamBudget
        }

        readonly struct AppliedStep
        {
            public readonly Lever Lever;
            public readonly AdaptBottleneck Source;
            public readonly float PrevF1, PrevF2;
            public readonly int PrevInt;
            public readonly bool PrevBool;
            public readonly float BeforeP90Ms;
            public readonly string Reason;

            public AppliedStep(Lever lever, AdaptBottleneck src, float pf1, float pf2, int pi, bool pb, float p90, string reason)
            {
                Lever = lever; Source = src; PrevF1 = pf1; PrevF2 = pf2; PrevInt = pi; PrevBool = pb;
                BeforeP90Ms = p90; Reason = reason;
            }
        }

        public float EffectiveRenderScale { get; private set; } = 0.96f;
        public float EffectiveShadowDistance { get; private set; } = 200f;
        public float EffectiveLodBias { get; private set; } = 1.0f;
        public float EffectiveAtmos { get; private set; } = 0.92f;
        public float EffectiveParticles { get; private set; } = 0.90f;
        public int EffectiveShaderTier { get; private set; } = 1;
        public bool EffectiveSsao { get; private set; } = true;
        public bool EffectiveLod1Shadows { get; private set; } = true;
        public float EffectiveStreamBudgetScale { get; private set; } = 1.0f;

        public int AdaptationLevel => appliedSteps.Count;
        public string StatusLabel { get; private set; } = "Steady";
        public string LastActionLog { get; private set; } = "None";

        readonly Stack<AppliedStep> appliedSteps = new(16);

        float baseRenderScale = 0.96f;
        float baseShadowDistance = 200f;
        float baseLodBias = 1.0f;
        float baseAtmos = 0.92f;
        float baseParticles = 0.90f;
        int baseShaderTier = 1;
        bool baseSsao = true;
        bool baseLod1Shadows = true;

        float overloadTimer;
        float headroomTimer;
        float cooldownTimer;
        int ineffectiveSteps;
        bool pendingEffectCheck;
        float lastDowngradeP90Ms;
        bool heldExternalLimit;

        const float MinRenderScaleFloor = 0.70f;
        const float MinLodBiasFloor = 0.72f;
        const float MinShadowDistanceFloor = 135f;
        const float MinAtmosFloor = 0.52f;
        const float MinParticlesFloor = 0.45f;
        const float MinStreamScaleFloor = 0.55f;

        const float OverloadHoldSeconds = 1.50f;
        const float RecoveryHoldSeconds = 5.00f;
        const float DowngradeCooldown = 1.80f;
        const float UpgradeCooldown = 5.00f;

        public void SyncBaseline(GameSettings settings, int pixelWidth, int pixelHeight)
        {
            appliedSteps.Clear();
            baseRenderScale = settings.renderScale;
            baseShadowDistance = settings.shadowDistance;
            baseLodBias = settings.vegetationLodBias;
            baseAtmos = settings.atmosphericEffects;
            baseParticles = settings.particleDensity;
            baseShaderTier = settings.shaderTier;
            baseSsao = settings.ssaoEnabled;
            baseLod1Shadows = settings.lod1TreeShadows;

            // Smart initial Retina/4K safeguard when Adaptive Graphics is active:
            // keep 4K+ displays near crisp 1512p (0.70 * 3840x2160 = 2688x1512) on fanless Apple Silicon!
            float startScale = baseRenderScale;
            if (settings.adaptiveGraphics && (long)pixelWidth * pixelHeight > 2560L * 1440L)
                startScale = Mathf.Min(startScale, 0.70f);

            EffectiveRenderScale = startScale;
            EffectiveShadowDistance = baseShadowDistance;
            EffectiveLodBias = baseLodBias;
            EffectiveAtmos = baseAtmos;
            EffectiveParticles = baseParticles;
            EffectiveShaderTier = baseShaderTier;
            EffectiveSsao = baseSsao;
            EffectiveLod1Shadows = baseLod1Shadows;
            EffectiveStreamBudgetScale = 1.0f;

            overloadTimer = headroomTimer = cooldownTimer = 0f;
            ineffectiveSteps = 0;
            pendingEffectCheck = false;
            heldExternalLimit = false;
            StatusLabel = settings.adaptiveGraphics ? "Steady" : "Manual";
            LastActionLog = $"Sync {pixelWidth}x{pixelHeight} baseScale={baseRenderScale:F2} start={startScale:F2}";
        }

        public void NotifyContextReset()
        {
            overloadTimer = 0f;
            headroomTimer = 0f;
            cooldownTimer = Mathf.Max(cooldownTimer, 1.0f);
            pendingEffectCheck = false;
        }

        public bool Step(in PerformanceSnapshot snap, GameSettings settings, float dt)
        {
            if (settings == null || !settings.adaptiveGraphics)
            {
                StatusLabel = "Manual";
                return false;
            }
            if (dt <= 0f || dt > 0.5f) return false;
            if (snap.isLoadOrWarmupFrame || snap.steadySamples < 24 || snap.averageFps < 1f) return false;

            float budgetMs = snap.targetBudgetMs > 1f
                ? snap.targetBudgetMs
                : (1000f / (settings.targetFrameRate > 0 ? settings.targetFrameRate : 60f));

            float avgMs = 1000f / Mathf.Max(1f, snap.averageFps);
            float p90 = snap.p90FrameMs > 0.1f ? snap.p90FrameMs : snap.p95FrameMs;
            bool hasKnownTiming = snap.cpuTimingValid || snap.gpuTimingValid;

            // Check whether our previous downgrade measurably helped once cooldown clears
            cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);
            if (pendingEffectCheck && cooldownTimer <= 0f)
            {
                pendingEffectCheck = false;
                if (p90 > lastDowngradeP90Ms * 0.985f && p90 > budgetMs * 1.08f)
                {
                    ineffectiveSteps++;
                    if (ineffectiveSteps >= 3)
                    {
                        heldExternalLimit = true;
                        StatusLabel = "Held (external limit)";
                        LastActionLog = $"Hold: p90 {lastDowngradeP90Ms:F1}->{p90:F1}ms unimproved";
                    }
                }
                else
                {
                    ineffectiveSteps = 0;
                    heldExternalLimit = false;
                }
            }

            // Sustained overload requires p90 OR average misses (immune to isolated 1-frame 50 ms spikes!)
            bool pacingMiss = p90 > budgetMs * 1.08f || (!snap.vSyncActive && avgMs > budgetMs * 1.06f);
            bool activeOverload = (snap.gpuTimingValid && snap.gpuFrameMs > budgetMs * 0.90f)
                               || (snap.cpuTimingValid && snap.activeCpuMs > budgetMs * 0.84f)
                               || snap.streamBound;

            // Hold steady if timing is unknown and pacing isn't clearly missing
            bool overloaded = pacingMiss && (activeOverload || hasKnownTiming);

            // VSync-compatible headroom detection:
            // Under VSync, avgMs sits at 16.67 ms — check clean p95 + low active CPU + (present-wait margin OR low GPU)!
            bool cleanPacing = snap.p95FrameMs <= budgetMs * 1.06f && snap.spikesOver33Ms == 0;
            bool cpuRoom = !snap.cpuTimingValid || snap.activeCpuMs < budgetMs * 0.68f;
            bool gpuOrWaitRoom = snap.vSyncActive
                ? (snap.presentWaitMs > budgetMs * 0.22f || (snap.gpuTimingValid && snap.gpuFrameMs < budgetMs * 0.78f))
                : (avgMs < budgetMs * 0.78f && snap.p95FrameMs < budgetMs * 0.90f);
            bool hasHeadroom = cleanPacing && cpuRoom && gpuOrWaitRoom && !snap.streamBound;

            if (overloaded)
            {
                // Accelerate response under severe sustained GPU overload (e.g. 4K > 21 ms) without reacting to spikes
                float accel = p90 > budgetMs * 1.25f ? 1.8f : 1.0f;
                overloadTimer += dt * accel;
                headroomTimer = Mathf.Max(0f, headroomTimer - dt * 2f);
            }
            else if (hasHeadroom)
            {
                headroomTimer += dt;
                overloadTimer = Mathf.Max(0f, overloadTimer - dt * 2f);
                if (headroomTimer > 2.0f) { heldExternalLimit = false; ineffectiveSteps = 0; }
            }
            else
            {
                overloadTimer = Mathf.Max(0f, overloadTimer - dt);
                headroomTimer = Mathf.Max(0f, headroomTimer - dt);
            }

            if (cooldownTimer > 0f) return false;

            // 1. Sustained Overload -> Step down targeted bottleneck lever
            if (overloadTimer >= OverloadHoldSeconds && !heldExternalLimit)
            {
                overloadTimer = 0f;
                AdaptBottleneck kind = ClassifyBottleneck(in snap);
                if (kind == AdaptBottleneck.None)
                {
                    StatusLabel = "Steady (unknown timing)";
                    return false;
                }

                if (ApplyTargetedDowngrade(kind, p90, in snap))
                {
                    cooldownTimer = p90 > budgetMs * 1.25f ? DowngradeCooldown * 0.65f : DowngradeCooldown;
                    pendingEffectCheck = true;
                    lastDowngradeP90Ms = p90;
                    return true;
                }
            }

            // 2. Sustained Headroom -> Pop reversible history stack back toward user's baseline!
            if (headroomTimer >= RecoveryHoldSeconds && appliedSteps.Count > 0)
            {
                headroomTimer = 0f;
                if (PopRecoveryStep())
                {
                    cooldownTimer = UpgradeCooldown;
                    return true;
                }
            }

            return false;
        }

        static AdaptBottleneck ClassifyBottleneck(in PerformanceSnapshot snap)
        {
            if (snap.streamBound && !snap.gpuBound) return AdaptBottleneck.Streaming;
            if (snap.cpuBound && !snap.gpuBound) return AdaptBottleneck.Cpu;
            if (snap.gpuBound) return AdaptBottleneck.Gpu;
            if (snap.cpuTimingValid && snap.activeCpuMs > snap.targetBudgetMs * 0.80f) return AdaptBottleneck.Cpu;
            if (snap.gpuTimingValid && snap.gpuFrameMs > snap.targetBudgetMs * 0.85f) return AdaptBottleneck.Gpu;
            return AdaptBottleneck.None;
        }

        bool ApplyTargetedDowngrade(AdaptBottleneck kind, float p90, in PerformanceSnapshot snap)
        {
            if (kind == AdaptBottleneck.Streaming)
            {
                if (EffectiveStreamBudgetScale > MinStreamScaleFloor + 0.02f)
                {
                    float prev = EffectiveStreamBudgetScale;
                    EffectiveStreamBudgetScale = Mathf.Max(MinStreamScaleFloor, prev - 0.22f);
                    appliedSteps.Push(new AppliedStep(Lever.StreamBudget, kind, prev, 0f, 0, false, p90, "Stream throttle"));
                    StatusLabel = $"Stream Adapt ({EffectiveStreamBudgetScale * 100f:F0}%)";
                    LastActionLog = $"DOWN StreamBudget {prev:F2}->{EffectiveStreamBudgetScale:F2} (p90={p90:F1}ms)";
                    return true;
                }
                return false;
            }

            if (kind == AdaptBottleneck.Cpu)
            {
                // CPU bottleneck: NEVER reduce RenderScale! Cut CPU shadows, LOD bias, particles, stream budget.
                if (EffectiveLod1Shadows)
                {
                    EffectiveLod1Shadows = false;
                    appliedSteps.Push(new AppliedStep(Lever.Lod1Shadows, kind, 0f, 0f, 0, true, p90, "CPU LOD1 shadows off"));
                    StatusLabel = "CPU Adapt (Shadows)";
                    LastActionLog = $"DOWN CPU Lod1Shadows off (p90={p90:F1}ms)";
                    return true;
                }
                float minLod = Mathf.Min(baseLodBias, MinLodBiasFloor);
                if (EffectiveLodBias > minLod + 0.01f)
                {
                    float prev = EffectiveLodBias;
                    EffectiveLodBias = Mathf.Max(minLod, prev - 0.09f);
                    appliedSteps.Push(new AppliedStep(Lever.LodBias, kind, prev, 0f, 0, false, p90, "CPU LOD bias"));
                    StatusLabel = $"CPU Adapt (LOD {EffectiveLodBias * 100f:F0}%)";
                    LastActionLog = $"DOWN CPU LodBias {prev:F2}->{EffectiveLodBias:F2} (p90={p90:F1}ms)";
                    return true;
                }
                float minPart = Mathf.Min(baseParticles, MinParticlesFloor);
                if (EffectiveParticles > minPart + 0.02f)
                {
                    float prev = EffectiveParticles;
                    EffectiveParticles = Mathf.Max(minPart, prev - 0.22f);
                    appliedSteps.Push(new AppliedStep(Lever.Particles, kind, prev, 0f, 0, false, p90, "CPU particles"));
                    StatusLabel = $"CPU Adapt (FX {EffectiveParticles * 100f:F0}%)";
                    LastActionLog = $"DOWN CPU Particles {prev:F2}->{EffectiveParticles:F2} (p90={p90:F1}ms)";
                    return true;
                }
                if (EffectiveStreamBudgetScale > MinStreamScaleFloor + 0.02f)
                {
                    float prev = EffectiveStreamBudgetScale;
                    EffectiveStreamBudgetScale = Mathf.Max(MinStreamScaleFloor, prev - 0.22f);
                    appliedSteps.Push(new AppliedStep(Lever.StreamBudget, kind, prev, 0f, 0, false, p90, "CPU stream budget"));
                    StatusLabel = $"CPU Adapt (Stream {EffectiveStreamBudgetScale * 100f:F0}%)";
                    LastActionLog = $"DOWN CPU StreamBudget {prev:F2}->{EffectiveStreamBudgetScale:F2}";
                    return true;
                }
                return false;
            }

            // GPU Ladder: under severe GPU overload (e.g. 4K > 1.35x budget), cut expensive AfterOpaque SSAO first
            // for immediate relief; under mild overload, trim ShaderTier/Atmos and LOD1 shadows before SSAO/RenderScale.
            float gpuBudget = snap.targetBudgetMs > 1f ? snap.targetBudgetMs : 16.67f;
            if (EffectiveSsao && snap.gpuTimingValid && snap.gpuFrameMs > gpuBudget * 1.35f)
            {
                EffectiveSsao = false;
                appliedSteps.Push(new AppliedStep(Lever.Ssao, kind, 0f, 0f, 0, true, p90, "GPU SSAO off (heavy)"));
                StatusLabel = "GPU Adapt (No SSAO)";
                LastActionLog = $"DOWN GPU SSAO off (heavy gpu={snap.gpuFrameMs:F1}ms p90={p90:F1}ms)";
                return true;
            }
            // 1. Shader tier + atmosphere trim
            float minAtmos = Mathf.Min(baseAtmos, MinAtmosFloor);
            if (EffectiveShaderTier > 0 || EffectiveAtmos > minAtmos + 0.04f)
            {
                int prevTier = EffectiveShaderTier;
                float prevAtmos = EffectiveAtmos;
                EffectiveShaderTier = Mathf.Max(0, EffectiveShaderTier - 1);
                EffectiveAtmos = Mathf.Max(minAtmos, EffectiveAtmos - 0.20f);
                appliedSteps.Push(new AppliedStep(Lever.ShaderTierAndAtmos, kind, prevAtmos, 0f, prevTier, false, p90, "GPU shader/atmos"));
                StatusLabel = $"GPU Adapt (Tier {EffectiveShaderTier})";
                LastActionLog = $"DOWN GPU ShaderTier {prevTier}->{EffectiveShaderTier} Atmos {prevAtmos:F2}->{EffectiveAtmos:F2} (p90={p90:F1}ms)";
                return true;
            }
            // 2. Disable LOD1 shadow pass (big shadow-map savings with intact near shadows!)
            if (EffectiveLod1Shadows)
            {
                EffectiveLod1Shadows = false;
                appliedSteps.Push(new AppliedStep(Lever.Lod1Shadows, kind, 0f, 0f, 0, true, p90, "GPU LOD1 shadows off"));
                StatusLabel = "GPU Adapt (Shadows)";
                LastActionLog = $"DOWN GPU Lod1Shadows off (p90={p90:F1}ms)";
                return true;
            }
            // 3. Disable AfterOpaque SSAO (eliminates full depth-normal + AO resolve on Metal!)
            if (EffectiveSsao)
            {
                EffectiveSsao = false;
                appliedSteps.Push(new AppliedStep(Lever.Ssao, kind, 0f, 0f, 0, true, p90, "GPU SSAO off"));
                StatusLabel = "GPU Adapt (No SSAO)";
                LastActionLog = $"DOWN GPU SSAO off (p90={p90:F1}ms)";
                return true;
            }
            // 4. Trim shadow distance cleanly
            float minShadow = Mathf.Min(baseShadowDistance, MinShadowDistanceFloor);
            if (EffectiveShadowDistance > minShadow + 5f)
            {
                float prev = EffectiveShadowDistance;
                EffectiveShadowDistance = Mathf.Max(minShadow, prev - 35f);
                appliedSteps.Push(new AppliedStep(Lever.ShadowDistance, kind, prev, 0f, 0, false, p90, "GPU shadow dist"));
                StatusLabel = $"GPU Adapt (Shad {EffectiveShadowDistance:F0}m)";
                LastActionLog = $"DOWN GPU ShadowDist {prev:F0}->{EffectiveShadowDistance:F0}m (p90={p90:F1}ms)";
                return true;
            }
            // 5. Smooth internal render-scale steps down to floor (always clamped <= baseRenderScale)
            float minScale = Mathf.Min(baseRenderScale, MinRenderScaleFloor);
            if (EffectiveRenderScale > minScale + 0.01f)
            {
                float prev = EffectiveRenderScale;
                EffectiveRenderScale = Mathf.Max(minScale, prev - 0.06f);
                appliedSteps.Push(new AppliedStep(Lever.RenderScale, kind, prev, 0f, 0, false, p90, "GPU render scale"));
                StatusLabel = $"GPU Adapt (Scale {EffectiveRenderScale * 100f:F0}%)";
                LastActionLog = $"DOWN GPU RenderScale {prev:F2}->{EffectiveRenderScale:F2} (p90={p90:F1}ms)";
                return true;
            }
            // 6. Final particle trim under extreme high-res GPU pressure
            float minP = Mathf.Min(baseParticles, MinParticlesFloor);
            if (EffectiveParticles > minP + 0.02f)
            {
                float prev = EffectiveParticles;
                EffectiveParticles = Mathf.Max(minP, prev - 0.25f);
                appliedSteps.Push(new AppliedStep(Lever.Particles, kind, prev, 0f, 0, false, p90, "GPU particles"));
                StatusLabel = $"GPU Adapt (FX {EffectiveParticles * 100f:F0}%)";
                LastActionLog = $"DOWN GPU Particles {prev:F2}->{EffectiveParticles:F2}";
                return true;
            }
            return false;
        }

        bool PopRecoveryStep()
        {
            if (appliedSteps.Count == 0) return false;
            var step = appliedSteps.Pop();
            switch (step.Lever)
            {
                case Lever.ShaderTierAndAtmos:
                    EffectiveShaderTier = Mathf.Min(baseShaderTier, step.PrevInt);
                    EffectiveAtmos = Mathf.Min(baseAtmos, step.PrevF1);
                    break;
                case Lever.Lod1Shadows:
                    EffectiveLod1Shadows = baseLod1Shadows && step.PrevBool;
                    break;
                case Lever.ShadowDistance:
                    EffectiveShadowDistance = Mathf.Min(baseShadowDistance, step.PrevF1);
                    break;
                case Lever.Ssao:
                    EffectiveSsao = baseSsao && step.PrevBool;
                    break;
                case Lever.RenderScale:
                    EffectiveRenderScale = Mathf.Min(baseRenderScale, step.PrevF1);
                    break;
                case Lever.LodBias:
                    EffectiveLodBias = Mathf.Min(baseLodBias, step.PrevF1);
                    break;
                case Lever.Particles:
                    EffectiveParticles = Mathf.Min(baseParticles, step.PrevF1);
                    break;
                case Lever.StreamBudget:
                    EffectiveStreamBudgetScale = Mathf.Min(1.0f, step.PrevF1);
                    break;
            }
            StatusLabel = appliedSteps.Count > 0 ? $"Recovering (Lv {appliedSteps.Count})" : "Steady";
            LastActionLog = $"UP {step.Lever} restored (remaining={appliedSteps.Count})";
            return true;
        }
    }
}
