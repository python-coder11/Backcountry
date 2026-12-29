using UnityEngine;

namespace Backcountry
{
    /// <summary>
    /// Adaptive graphics controller that continuously monitors real CPU vs. GPU frame times
    /// (via PerformanceMonitor) and adjusts rendering budgets with hysteresis, cooldowns,
    /// minimum quality floors, and gradual recovery without ever altering gameplay physics,
    /// collision reliability, or input responsiveness.
    /// </summary>
    public sealed class AdaptivePerformanceController
    {
        public float EffectiveRenderScale { get; private set; } = 1.0f;
        public float EffectiveShadowDistance { get; private set; } = 200f;
        public float EffectiveLodBias { get; private set; } = 1.0f;
        public float EffectiveAtmos { get; private set; } = 1.0f;
        public float EffectiveParticles { get; private set; } = 1.0f;
        public bool EffectiveSsao { get; private set; } = true;
        public bool EffectiveLod1Shadows { get; private set; } = true;
        public int AdaptationLevel { get; private set; }
        public string StatusLabel { get; private set; } = "Steady";

        float baseRenderScale = 1.0f;
        float baseShadowDistance = 200f;
        float baseLodBias = 1.0f;
        float baseAtmos = 1.0f;
        float baseParticles = 1.0f;
        bool baseSsao = true;
        bool baseLod1Shadows = true;

        float overloadTimer;
        float headroomTimer;
        float cooldownTimer;

        const float MinRenderScale = 0.68f;
        const float MinLodBias = 0.70f;
        const float MinShadowDistance = 135f;
        const float MinAtmos = 0.45f;
        const float MinParticles = 0.40f;

        const float OverloadHoldSeconds = 1.15f;
        const float RecoveryHoldSeconds = 4.0f;
        const float DowngradeCooldown = 1.45f;
        const float UpgradeCooldown = 4.25f;

        public void SyncBaseline(GameSettings settings, int pixelWidth, int pixelHeight)
        {
            baseRenderScale = settings.renderScale;
            baseShadowDistance = settings.shadowDistance;
            baseLodBias = settings.vegetationLodBias;
            baseAtmos = settings.atmosphericEffects;
            baseParticles = settings.particleDensity;
            baseSsao = settings.ssaoEnabled;
            baseLod1Shadows = settings.lod1TreeShadows;

            // Smart initial Retina/4K safeguard when Adaptive Graphics is active:
            // avoid starting at 4K+ full supersampling on fanless Apple Silicon displays.
            float startScale = baseRenderScale;
            if (settings.adaptiveGraphics && (long)pixelWidth * pixelHeight > 2560L * 1440L)
                startScale = Mathf.Min(startScale, 0.82f);

            EffectiveRenderScale = Mathf.Clamp(startScale, MinRenderScale, 1.25f);
            EffectiveShadowDistance = baseShadowDistance;
            EffectiveLodBias = baseLodBias;
            EffectiveAtmos = baseAtmos;
            EffectiveParticles = baseParticles;
            EffectiveSsao = baseSsao;
            EffectiveLod1Shadows = baseLod1Shadows;
            AdaptationLevel = 0;
            overloadTimer = headroomTimer = cooldownTimer = 0f;
            StatusLabel = settings.adaptiveGraphics ? "Steady" : "Manual";
        }

        /// <summary>
        /// Evaluates sustained CPU/GPU frame timings and returns true when runtime URP/quality
        /// parameters changed and should be applied.
        /// </summary>
        public bool Step(in PerformanceSnapshot snap, GameSettings settings, float dt)
        {
            if (settings == null || !settings.adaptiveGraphics)
            {
                StatusLabel = "Manual";
                return false;
            }

            // Target frame time budget in ms (defaults to 60 FPS -> 16.67 ms when Uncapped/0)
            int targetFps = settings.targetFrameRate > 0 ? settings.targetFrameRate : 60;
            float budgetMs = 1000f / targetFps;

            // Ignore invalid warmup readings
            if (snap.averageFps < 1f || snap.frameTimeMs <= 0.1f) return false;

            float avgMs = 1000f / Mathf.Max(1f, snap.averageFps);
            cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);

            bool overloaded = avgMs > budgetMs * 1.08f || snap.p95FrameMs > budgetMs * 1.24f;
            bool hasHeadroom = avgMs < budgetMs * 0.80f && snap.p95FrameMs < budgetMs * 0.92f;

            if (overloaded)
            {
                overloadTimer += dt;
                headroomTimer = Mathf.Max(0f, headroomTimer - dt * 2f);
            }
            else if (hasHeadroom)
            {
                headroomTimer += dt;
                overloadTimer = Mathf.Max(0f, overloadTimer - dt * 2f);
            }
            else
            {
                overloadTimer = Mathf.Max(0f, overloadTimer - dt);
                headroomTimer = Mathf.Max(0f, headroomTimer - dt);
            }

            if (cooldownTimer > 0f) return false;

            // 1. Sustained Overload -> Step down targeted GPU or CPU levers
            if (overloadTimer >= OverloadHoldSeconds)
            {
                overloadTimer = 0f;
                bool cpuBottleneck = snap.cpuBound && !snap.gpuBound;

                if (cpuBottleneck)
                {
                    // Never shrink rendering resolution for a primarily CPU-bound bottleneck!
                    bool changed = StepDownCpu();
                    if (changed)
                    {
                        AdaptationLevel++;
                        cooldownTimer = DowngradeCooldown;
                        StatusLabel = $"CPU Adapt (LOD {EffectiveLodBias * 100f:F0}%)";
                        return true;
                    }
                }
                else
                {
                    bool changed = StepDownGpu();
                    if (changed)
                    {
                        AdaptationLevel++;
                        cooldownTimer = DowngradeCooldown;
                        StatusLabel = $"GPU Adapt ({EffectiveRenderScale * 100f:F0}%)";
                        return true;
                    }
                }
            }

            // 2. Sustained Headroom -> Gradually recover quality toward player baseline
            if (headroomTimer >= RecoveryHoldSeconds && IsAdapted())
            {
                headroomTimer = 0f;
                bool changed = StepUpQuality();
                if (changed)
                {
                    AdaptationLevel = Mathf.Max(0, AdaptationLevel - 1);
                    cooldownTimer = UpgradeCooldown;
                    StatusLabel = IsAdapted() ? $"Recovering ({EffectiveRenderScale * 100f:F0}%)" : "Steady";
                    return true;
                }
            }

            return false;
        }

        bool IsAdapted() =>
            EffectiveRenderScale < baseRenderScale - 0.01f
            || EffectiveShadowDistance < baseShadowDistance - 2f
            || EffectiveLodBias < baseLodBias - 0.01f
            || EffectiveAtmos < baseAtmos - 0.02f
            || EffectiveParticles < baseParticles - 0.02f
            || (baseSsao && !EffectiveSsao)
            || (baseLod1Shadows && !EffectiveLod1Shadows);

        bool StepDownGpu()
        {
            // Tier 1: Smooth internal render-scale reduction first (minimal visible scene disruption)
            if (EffectiveRenderScale > MinRenderScale + 0.005f)
            {
                EffectiveRenderScale = Mathf.Max(MinRenderScale, EffectiveRenderScale - 0.06f);
                return true;
            }
            // Tier 2: Trim shadow distance, atmospheric shader octaves & particle density
            if (EffectiveShadowDistance > MinShadowDistance + 5f || EffectiveAtmos > MinAtmos + 0.05f)
            {
                EffectiveShadowDistance = Mathf.Max(MinShadowDistance, EffectiveShadowDistance - 35f);
                EffectiveAtmos = Mathf.Max(MinAtmos, EffectiveAtmos - 0.22f);
                EffectiveParticles = Mathf.Max(Mathf.Min(MinParticles, baseParticles), EffectiveParticles - 0.22f);
                return true;
            }
            // Tier 3: Disable SSAO & LOD1 tree shadows under extreme high-res / thermal load
            if (EffectiveSsao)
            {
                EffectiveSsao = false;
                return true;
            }
            if (EffectiveLod1Shadows)
            {
                EffectiveLod1Shadows = false;
                return true;
            }
            return false;
        }

        bool StepDownCpu()
        {
            // Address CPU draw/culling load directly via vegetation LOD bias, LOD1 shadows & particles
            if (EffectiveLod1Shadows)
            {
                EffectiveLod1Shadows = false;
                return true;
            }
            if (EffectiveLodBias > MinLodBias + 0.01f)
            {
                EffectiveLodBias = Mathf.Max(MinLodBias, EffectiveLodBias - 0.08f);
                EffectiveParticles = Mathf.Max(Mathf.Min(MinParticles, baseParticles), EffectiveParticles - 0.15f);
                return true;
            }
            return false;
        }

        bool StepUpQuality()
        {
            // Recover in reverse order so visual fidelity returns cleanly without sudden hitches
            if (baseLod1Shadows && !EffectiveLod1Shadows)
            {
                EffectiveLod1Shadows = true;
                return true;
            }
            if (baseSsao && !EffectiveSsao)
            {
                EffectiveSsao = true;
                return true;
            }
            if (EffectiveLodBias < baseLodBias - 0.01f)
            {
                EffectiveLodBias = Mathf.Min(baseLodBias, EffectiveLodBias + 0.06f);
                return true;
            }
            if (EffectiveShadowDistance < baseShadowDistance - 2f || EffectiveAtmos < baseAtmos - 0.02f)
            {
                EffectiveShadowDistance = Mathf.Min(baseShadowDistance, EffectiveShadowDistance + 25f);
                EffectiveAtmos = Mathf.Min(baseAtmos, EffectiveAtmos + 0.15f);
                EffectiveParticles = Mathf.Min(baseParticles, EffectiveParticles + 0.15f);
                return true;
            }
            if (EffectiveRenderScale < baseRenderScale - 0.005f)
            {
                EffectiveRenderScale = Mathf.Min(baseRenderScale, EffectiveRenderScale + 0.04f);
                return true;
            }
            return false;
        }
    }
}
