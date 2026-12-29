using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    public enum AntiAliasingChoice { Off = 0, FXAA = 1, MSAA4x = 2, TAA = 3 }
    public enum MotionBlurChoice { Off = 0, Low = 1, Medium = 2, High = 3 }
    public enum DisplayModeChoice { Windowed = 0, Borderless = 1, Fullscreen = 2 }

    /// <summary>
    /// Persistent player-facing settings and session resume state for Backcountry.
    /// Provides five genuinely differentiated presets (Performance, Balanced, High, Ultra, Adaptive),
    /// Apple Silicon Metal frame-pacing controls, and real URP feature scaling (SSAO, shadow cascades,
    /// shadow map resolution, tree shadow depth, render scale, atmosphere, and particles).
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        public static readonly Vector2Int[] Resolutions = {
            new(1280, 720),
            new(1440, 900),
            new(1600, 900),
            new(1920, 1080),
            new(0, 0), // Keep Native at its saved index.
            new(2560, 1440),
            new(3840, 2160)
        };

        public static readonly int[] TargetFrameRates = { 30, 60, 120, 0 };

        // Graphics & Display (Adaptive is the M5 MacBook Air default for smooth 60 FPS!)
        public int preset = (int)GraphicsPreset.Adaptive;
        public int resolutionIndex = 3;
        public int displayMode = (int)DisplayModeChoice.Windowed;
        public int targetFrameRate = 60;
        public bool adaptiveGraphics = true;
        public float renderScale = 0.92f;
        public float shadowDistance = 195f;
        public int shadowCascades = 2;
        public int shadowResolution = 2048;
        public bool ssaoEnabled = true;
        public bool lod1TreeShadows = true;
        public float vegetationLodBias = 1.0f;
        public float atmosphericEffects = 0.92f;
        public float particleDensity = 0.90f;
        public int antiAliasing = (int)AntiAliasingChoice.FXAA;
        public int motionBlur = (int)MotionBlurChoice.Low;

        // Camera & Immersion (First-Person is primary)
        public bool defaultFirstPerson = true;
        public float baseFov = 78f;
        public bool dynamicFov = true;
        public float cameraMovement = 0.85f;
        public bool goggles = false;
        public float vibration = .35f;
        public bool hideHud = false;

        // Audio
        public float masterVolume = 0.85f;
        public float windVolume = 0.85f;
        public float environmentVolume = .8f;
        public float equipmentVolume = .7f;
        public float skiFoleyVolume = 0.90f;

        // Controls
        public bool swapTrickButtons;
        public bool assistLandings = true;
        public float steeringSensitivity = 1.0f;
        public float lookSensitivity = 1.0f;
        public bool invertLookY = false;

        // Session Resume ("Continue" on Main Menu)
        public bool hasContinueSession = false;
        public int lastSpawnIndex = 0;
        public float lastX = 0f;
        public float lastZ = 0f;
        public float lastHeading = 0f;
        public int lastTraversalMode = 0;

        static string FilePath => Path.Combine(Application.persistentDataPath, "BackcountrySettings.json");
        static readonly int AtmosIntensityId = Shader.PropertyToID("_BackcountryAtmosIntensity");
        static readonly int ShadowFadeId = Shader.PropertyToID("_BackcountryShadowFade");
        static readonly int SparkleStrengthId = Shader.PropertyToID("_SparkleStrength");
        static readonly int ShadowFadeStartId = Shader.PropertyToID("_ShadowFadeStart");

        public static GameSettings Load(bool automated)
        {
            var s = new GameSettings { resolutionIndex = automated ? 0 : 3 };
            if (automated)
            {
                // Keep automated smoke/scenic captures deterministic at High quality
                s.ApplyPreset(GraphicsPreset.High);
                return s;
            }
            s.ApplyPreset(GraphicsPreset.Adaptive);
            try
            {
                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath);
                    JsonUtility.FromJsonOverwrite(json, s);
                    s.ClampAll();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not load BackcountrySettings.json: {e.Message}");
            }
            return s;
        }

        public void Save(bool automated = false)
        {
            if (automated) return;
            ClampAll();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? Application.persistentDataPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not save BackcountrySettings.json: {e.Message}");
            }
        }

        public void ClampAll()
        {
            preset = Mathf.Clamp(preset, 0, 4);
            resolutionIndex = Mathf.Clamp(resolutionIndex, 0, Resolutions.Length - 1);
            displayMode = Mathf.Clamp(displayMode, 0, 2);
            if (targetFrameRate != 0 && targetFrameRate != 30 && targetFrameRate != 60 && targetFrameRate != 120)
                targetFrameRate = 60;
            renderScale = Mathf.Clamp(renderScale, 0.65f, 1.20f);
            shadowDistance = Mathf.Clamp(shadowDistance, 95f, 300f);
            shadowCascades = Mathf.Clamp(shadowCascades, 1, 3);
            shadowResolution = shadowResolution <= 1024 ? 1024 : (shadowResolution >= 4096 ? 4096 : 2048);
            vegetationLodBias = Mathf.Clamp(vegetationLodBias, 0.55f, 1.40f);
            atmosphericEffects = Mathf.Clamp(atmosphericEffects, 0f, 1.25f);
            particleDensity = Mathf.Clamp(particleDensity, 0f, 1.25f);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, 3);
            motionBlur = Mathf.Clamp(motionBlur, 0, 3);
            baseFov = Mathf.Clamp(baseFov, 64f, 92f);
            cameraMovement = Mathf.Clamp01(cameraMovement);
            masterVolume = Mathf.Clamp01(masterVolume);
            windVolume = Mathf.Clamp01(windVolume);
            environmentVolume = Mathf.Clamp01(environmentVolume);
            equipmentVolume = Mathf.Clamp01(equipmentVolume);
            vibration = Mathf.Clamp01(vibration);
            skiFoleyVolume = Mathf.Clamp01(skiFoleyVolume);
            steeringSensitivity = Mathf.Clamp(steeringSensitivity, 0.4f, 1.8f);
            lookSensitivity = Mathf.Clamp(lookSensitivity, 0.4f, 2.0f);
        }

        public void ApplyPreset(GraphicsPreset p)
        {
            preset = (int)p;
            switch (p)
            {
                case GraphicsPreset.Performance:
                    adaptiveGraphics = false;
                    renderScale = 0.78f;
                    shadowDistance = 135f;
                    shadowCascades = 1;
                    shadowResolution = 1024;
                    ssaoEnabled = false;
                    lod1TreeShadows = false;
                    vegetationLodBias = 0.76f;
                    atmosphericEffects = 0.48f;
                    particleDensity = 0.45f;
                    antiAliasing = (int)AntiAliasingChoice.FXAA;
                    motionBlur = (int)MotionBlurChoice.Off;
                    break;
                case GraphicsPreset.Balanced:
                    adaptiveGraphics = false;
                    renderScale = 0.90f;
                    shadowDistance = 185f;
                    shadowCascades = 2;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 0.94f;
                    atmosphericEffects = 0.80f;
                    particleDensity = 0.78f;
                    antiAliasing = (int)AntiAliasingChoice.FXAA;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                case GraphicsPreset.Ultra:
                    adaptiveGraphics = false;
                    renderScale = 1.00f;
                    shadowDistance = 280f;
                    shadowCascades = 3;
                    shadowResolution = 4096;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.28f;
                    atmosphericEffects = 1.18f;
                    particleDensity = 1.18f;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                case GraphicsPreset.Adaptive:
                    adaptiveGraphics = true;
                    renderScale = 0.95f;
                    shadowDistance = 205f;
                    shadowCascades = 2;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.00f;
                    atmosphericEffects = 0.95f;
                    particleDensity = 0.92f;
                    antiAliasing = (int)AntiAliasingChoice.FXAA;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                default: // High
                    adaptiveGraphics = false;
                    renderScale = 1.00f;
                    shadowDistance = 225f;
                    shadowCascades = 3;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.05f;
                    atmosphericEffects = 1.00f;
                    particleDensity = 1.00f;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
            }
        }

        public float MotionBlurIntensity => (MotionBlurChoice)motionBlur switch {
            MotionBlurChoice.Low => 0.075f,
            MotionBlurChoice.Medium => 0.34f,
            MotionBlurChoice.High => 0.52f,
            _ => 0f
        };

        public void ApplyFramePacing(bool automated)
        {
            if (automated) return;
            // Synchronize cleanly with macOS CAMetalDisplayLink / VBlank instead of fighting it
            // with vSyncCount = 0 + software timer!
            if (targetFrameRate == 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else if (targetFrameRate == 30)
            {
                QualitySettings.vSyncCount = 2;
                Application.targetFrameRate = 30;
            }
            else if (targetFrameRate == 120)
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = 120;
            }
            else // 60 FPS smooth VBlank-paced default
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
            }
        }

        public void ApplyRuntimeOverrides(Camera cam, VisualsConfig visuals, Volume volume,
            float effRenderScale, float effShadowDist, float effAtmos, bool effSsao)
        {
            Shader.SetGlobalFloat(AtmosIntensityId, effAtmos);
            // Wide ~46% shadowDistance fade band into baked canopy shade eliminates any sudden bright-to-shaded line!
            float fadeStart = Mathf.Max(55f, effShadowDist * 0.50f);
            float fadeRange = Mathf.Max(48f, effShadowDist * 0.46f);
            Shader.SetGlobalVector(ShadowFadeId, new Vector4(fadeStart, fadeRange, 0f, 0f));

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = Mathf.Clamp(effRenderScale, 0.65f, 1.20f);
                urp.shadowDistance = Mathf.Clamp(effShadowDist, 95f, 300f);
            }

            if (visuals != null)
            {
                if (visuals.ssaoFeature != null)
                    visuals.ssaoFeature.SetActive(effSsao);
                if (visuals.snowTerrain != null)
                {
                    float sparkle = Mathf.Lerp(0.45f, 1.55f, Mathf.Clamp01(effAtmos));
                    visuals.snowTerrain.SetFloat(SparkleStrengthId, sparkle);
                    visuals.snowTerrain.SetFloat(ShadowFadeStartId, fadeStart);
                }
            }

            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Bloom>(out var bloom))
            {
                bloom.active = effAtmos > 0.05f;
                bloom.intensity.overrideState = true;
                bloom.intensity.value = 0.26f * Mathf.Clamp(effAtmos, 0.35f, 1.2f);
            }
        }

        public void ApplyRuntime(Camera cam, VisualsConfig visuals, Volume volume, bool applyResolution = false)
        {
            ClampAll();
            ApplyFramePacing(automated: false);

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var aa = (AntiAliasingChoice)antiAliasing;
            if (urp != null)
            {
                urp.shadowCascadeCount = shadowCascades;
                urp.mainLightShadowmapResolution = shadowResolution;
                urp.msaaSampleCount = aa == AntiAliasingChoice.MSAA4x ? 4 : 1;
                urp.upscalingFilter = renderScale < 0.99f ? UpscalingFilterSelection.Auto : UpscalingFilterSelection.Linear;
            }

            if (cam != null)
            {
                cam.allowMSAA = aa == AntiAliasingChoice.MSAA4x;
                var urpCam = cam.GetUniversalAdditionalCameraData();
                if (urpCam != null)
                {
                    urpCam.renderPostProcessing = true;
                    urpCam.antialiasing = aa switch {
                        AntiAliasingChoice.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                        AntiAliasingChoice.TAA => AntialiasingMode.TemporalAntiAliasing,
                        _ => AntialiasingMode.None
                    };
                }
            }

            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<MotionBlur>(out var mb))
            {
                float mbIntensity = MotionBlurIntensity;
                mb.active = mbIntensity > 0.001f;
                mb.intensity.overrideState = true;
                mb.intensity.value = mbIntensity;
            }

            ApplyRuntimeOverrides(cam, visuals, volume, renderScale, shadowDistance, atmosphericEffects, ssaoEnabled);

            if (applyResolution && !Application.isEditor)
            {
                var r = Resolutions[resolutionIndex];
                int w = r.x > 0 ? r.x : Display.main.systemWidth;
                int h = r.y > 0 ? r.y : Display.main.systemHeight;
                var mode = (DisplayModeChoice)displayMode switch {
                    DisplayModeChoice.Borderless => FullScreenMode.FullScreenWindow,
                    DisplayModeChoice.Fullscreen => Application.platform == RuntimePlatform.WindowsPlayer
                        ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow,
                    _ => FullScreenMode.Windowed
                };
                Screen.SetResolution(w, h, mode);
            }
        }

        public string ResolutionLabel()
        {
            var r = Resolutions[resolutionIndex];
            if (r.x == 3840) return "3840 × 2160 (4K)";
            return r.x > 0 ? $"{r.x} × {r.y}" : "Native";
        }

        public string TargetFpsLabel() => targetFrameRate == 0 ? "Uncapped" : $"{targetFrameRate} FPS";
    }
}
