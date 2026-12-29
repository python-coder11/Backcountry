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
        Adaptive = 4,
        Custom = 5
    }

    /// <summary>
    /// Authoritative runtime graphics & adaptive performance facade connecting persistent
    /// GameSettings, display-refresh-aware Metal frame pacing, URP pipeline features,
    /// and AdaptivePerformanceController.
    /// </summary>
    public sealed class GraphicsQuality
    {
        readonly VisualsConfig visuals;
        readonly GameSettings settings;
        readonly AdaptivePerformanceController adaptive = new();
        Camera cam;
        Volume volume;
        int lastScreenW, lastScreenH;

        public GraphicsPreset Preset => (GraphicsPreset)Mathf.Clamp(settings.preset, 0, (int)GraphicsPreset.Custom);
        public AdaptivePerformanceController Adaptive => adaptive;
        public DisplayPacingInfo Pacing => settings.ActivePacing;

        public float LodBias => settings.adaptiveGraphics ? adaptive.EffectiveLodBias : settings.vegetationLodBias;
        public float EffectiveRenderScale => settings.adaptiveGraphics ? adaptive.EffectiveRenderScale : settings.renderScale;
        public float EffectiveShadowDistance => settings.adaptiveGraphics ? adaptive.EffectiveShadowDistance : settings.shadowDistance;
        public float EffectiveAtmos => settings.adaptiveGraphics ? adaptive.EffectiveAtmos : settings.atmosphericEffects;
        public float EffectiveParticles => settings.adaptiveGraphics ? adaptive.EffectiveParticles : settings.particleDensity;
        public int EffectiveShaderTier => settings.adaptiveGraphics ? adaptive.EffectiveShaderTier : settings.shaderTier;
        public bool EffectiveSsao => settings.adaptiveGraphics ? adaptive.EffectiveSsao : settings.ssaoEnabled;
        public bool EffectiveLod1Shadows => settings.adaptiveGraphics ? adaptive.EffectiveLod1Shadows : settings.lod1TreeShadows;
        public float EffectiveStreamBudgetScale => settings.adaptiveGraphics ? adaptive.EffectiveStreamBudgetScale : 1.0f;

        public GraphicsQuality(VisualsConfig visuals, GameSettings settings)
        {
            this.visuals = visuals;
            this.settings = settings;
        }

        public void BindScene(Camera camera, Volume vol, bool applyResolution, bool automated = false)
        {
            cam = camera;
            volume = vol;
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            settings.ApplyRuntime(cam, visuals, volume, applyResolution, automated);
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if (settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
        }

        public void RefreshDisplayPacing(bool automated, PerformanceMonitor monitor = null)
        {
            bool resized = Screen.width != lastScreenW || Screen.height != lastScreenH;
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            settings.ApplyFramePacing(automated);
            if (resized)
            {
                adaptive.SyncBaseline(settings, Screen.width, Screen.height);
                if (settings.adaptiveGraphics) ApplyEffectiveAdaptive();
                monitor?.ResetWindow(12);
            }
        }

        public void NotifyContextReset(PerformanceMonitor monitor = null)
        {
            adaptive.NotifyContextReset();
            monitor?.ResetWindow(12);
        }

        public void TickAdaptive(PerformanceMonitor monitor, float dt, bool allowAdaptive)
        {
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                lastScreenW = Screen.width;
                lastScreenH = Screen.height;
                adaptive.SyncBaseline(settings, Screen.width, Screen.height);
                if (settings.adaptiveGraphics) ApplyEffectiveAdaptive();
                monitor?.ResetWindow(12);
                return;
            }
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
                adaptive.EffectiveSsao,
                adaptive.EffectiveShaderTier);
        }

        public void Cycle(bool automated = false, PerformanceMonitor monitor = null)
        {
            // F5 cycles the 5 curated presets (Performance..Adaptive)
            var next = (GraphicsPreset)(((int)Preset + 1) % 5);
            Apply(next, automated, allowAdaptive: true, monitor: monitor);
        }

        public void Apply(GraphicsPreset preset, bool automated = false, bool allowAdaptive = false, PerformanceMonitor monitor = null)
        {
            settings.ApplyPreset(preset);
            settings.ApplyRuntime(cam, visuals, volume, applyResolution: false, automated: automated);
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if ((!automated || allowAdaptive) && settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
            monitor?.ResetWindow(12);
            settings.Save(automated);
        }

        public void ApplyCurrent(bool applyResolution = false, bool automated = false, PerformanceMonitor monitor = null)
        {
            settings.ApplyRuntime(cam, visuals, volume, applyResolution, automated);
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            adaptive.SyncBaseline(settings, Screen.width, Screen.height);
            if (!automated && settings.adaptiveGraphics)
                ApplyEffectiveAdaptive();
            monitor?.ResetWindow(12);
            settings.Save(automated);
        }
    }
}
