using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    public enum GraphicsPreset { Low = 0, Medium = 1, High = 2 }

    /// <summary>
    /// Runtime configurable graphics quality settings balancing visual fidelity and steady 60 FPS
    /// on Apple Silicon M5 MacBook Air while scaling cleanly to higher-powered machines.
    /// </summary>
    public sealed class GraphicsQuality
    {
        public GraphicsPreset Preset { get; private set; } = GraphicsPreset.High;
        public float LodBias { get; private set; } = 1.0f;

        static readonly int SparkleStrengthId = Shader.PropertyToID("_SparkleStrength");
        static readonly int ShadowFadeStartId = Shader.PropertyToID("_ShadowFadeStart");

        readonly VisualsConfig visuals;

        public GraphicsQuality(VisualsConfig visuals)
        {
            this.visuals = visuals;
            Apply(GraphicsPreset.High);
        }

        public void Cycle() => Apply((GraphicsPreset)(((int)Preset + 1) % 3));

        public void Apply(GraphicsPreset preset)
        {
            Preset = preset;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            switch (preset)
            {
                case GraphicsPreset.Low:
                    LodBias = 0.65f;
                    if (urp != null)
                    {
                        urp.shadowDistance = 115f;
                        urp.msaaSampleCount = 2;
                        urp.renderScale = 0.85f;
                    }
                    SetSnowParams(0.35f, 88f);
                    break;
                case GraphicsPreset.Medium:
                    LodBias = 0.85f;
                    if (urp != null)
                    {
                        urp.shadowDistance = 175f;
                        urp.msaaSampleCount = 4;
                        urp.renderScale = 1.0f;
                    }
                    SetSnowParams(0.65f, 140f);
                    break;
                default:
                    LodBias = 1.05f;
                    if (urp != null)
                    {
                        urp.shadowDistance = 225f;
                        urp.msaaSampleCount = 4;
                        urp.renderScale = 1.0f;
                    }
                    SetSnowParams(0.88f, 185f);
                    break;
            }
        }

        void SetSnowParams(float sparkle, float shadowFadeStart)
        {
            if (visuals == null || visuals.snowTerrain == null) return;
            visuals.snowTerrain.SetFloat(SparkleStrengthId, sparkle);
            visuals.snowTerrain.SetFloat(ShadowFadeStartId, shadowFadeStart);
        }
    }
}
