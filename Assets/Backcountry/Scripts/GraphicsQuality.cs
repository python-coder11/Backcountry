using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    public enum GraphicsPreset { Low = 0, Medium = 1, High = 2, Ultra = 3 }

    /// <summary>
    /// Thin facade over persistent GameSettings so runtime presets (F5) and the Settings UI
    /// share a single authoritative graphics configuration.
    /// </summary>
    public sealed class GraphicsQuality
    {
        readonly VisualsConfig visuals;
        readonly GameSettings settings;
        Camera cam;
        Volume volume;

        public GraphicsPreset Preset => (GraphicsPreset)Mathf.Clamp(settings.preset, 0, 3);
        public float LodBias => settings.vegetationLodBias;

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
        }

        public void Cycle(bool automated = false)
        {
            var next = (GraphicsPreset)(((int)Preset + 1) % 4);
            Apply(next, automated);
        }

        public void Apply(GraphicsPreset preset, bool automated = false)
        {
            settings.ApplyPreset(preset);
            settings.ApplyRuntime(cam, visuals, volume, applyResolution: false);
            settings.Save(automated);
        }

        public void ApplyCurrent(bool applyResolution = false, bool automated = false)
        {
            settings.ApplyRuntime(cam, visuals, volume, applyResolution);
            settings.Save(automated);
        }
    }
}
