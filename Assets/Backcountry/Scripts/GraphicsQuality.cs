using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    public enum GraphicsPreset
    {
        Performance = 0,
        Balanced = 1,
        High = 2,
        Ultra = 3,
        Adaptive = 4
    }

    /// <summary>
    /// Authoritative runtime graphics & adaptive performance facade connecting persistent
    /// GameSettings, URP pipeline features (SSAO, shadow cascades, render scale, Metal VSync),
    /// and AdaptivePerformanceController.
    /// </summary>
    public sealed class GraphicsQuality
    {
        readonly VisualsConfig visuals;
        readonly GameSettings settings;
        readonly AdaptivePerformanceController adaptive = new();
        Camera cam;
        Volume volume;

        public GraphicsPreset Preset => (GraphicsPreset)Mathf.Clamp(settings.preset, 0, 4);
        public AdaptivePerformanceController Adaptive => adaptive;
        public float LodBias => settings.adaptiveGraphics ? adaptive.EffectiveLodBias : settings.vegetationLodBias;
        public float EffectiveRenderScale => settings.adaptiveGraphics ? adaptive.EffectiveRenderScale : settings.renderScale;
        public float EffectiveShadowDistance => settings.adaptiveGraphics ? adaptive.EffectiveShadowDistance : settings.shadowDistance;
        public float EffectiveAtmos => settings.adaptiveGraphics ? adaptive.EffectiveAtmos : settings.atmosphericEffects;
        public float EffectiveParticles => settings.adaptiveGraphics ? adaptive.EffectiveParticles : settings.particleDensity;
        public bool EffectiveSsao => settings.adaptiveGraphics ? adaptive.EffectiveSsao : settings.ssaoEnabled;
        public bool EffectiveLod1Shadows => settings.adaptiveGraphics ? adaptive.EffectiveLod1Shadows : settings.lod1TreeShadows;

        public GraphicsQuality(VisualsConfig visuals, GameSettings settings)
        {
            this.visuals = visuals;
            this.settings = settings;
        }

        public void BindScene(Camera camera, Volume vol, bool applyResolution)
        {
            cam = camera;
            volume = vol;
            settings.ApplyRuntime(cam, visuals, volume, applyResolution);
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if (settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
        }

        public void TickAdaptive(PerformanceMonitor monitor, float dt, bool allowAdaptive)
        {
            if (!allowAdaptive || monitor == null || !settings.adaptiveGraphics) return;
            if (adaptive.Step(monitor.Latest, settings, dt))
                ApplyEffectiveAdaptive();
        }

        void ApplyEffectiveAdaptive()
        {
            settings.ApplyRuntimeOverrides(
                cam, visuals, volume,
                adaptive.EffectiveRenderScale,
                adaptive.EffectiveShadowDistance,
                adaptive.EffectiveAtmos,
                adaptive.EffectiveSsao);
        }

        public void Cycle(bool automated = false)
        {
            var next = (GraphicsPreset)(((int)Preset + 1) % 5);
            Apply(next, automated);
        }

        public void Apply(GraphicsPreset preset, bool automated = false, bool allowAdaptive = false)
        {
            settings.ApplyPreset(preset);
            settings.ApplyRuntime(cam, visuals, volume, applyResolution: false);
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if ((!automated || allowAdaptive) && settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
            settings.Save(automated);
        }

        public void ApplyCurrent(bool applyResolution = false, bool automated = false)
        {
            settings.ApplyRuntime(cam, visuals, volume, applyResolution);
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if (!automated && settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
            settings.Save(automated);
        }
    }
}
