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
    /// Persistent player-facing settings and session resume state for Backcountry v0.4.
    /// Scales cleanly across Apple Silicon M5 MacBook Air and higher-powered hardware,
    /// persisting to BackcountrySettings.json between launches.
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

        // Graphics & Display
        public int preset = (int)GraphicsPreset.High;
        public int resolutionIndex = 0;
        public int displayMode = (int)DisplayModeChoice.Windowed;
        public float renderScale = 1.0f;
        public float shadowDistance = 235f;
        public float vegetationLodBias = 1.05f;
        public float atmosphericEffects = 1.0f;
        public int antiAliasing = (int)AntiAliasingChoice.MSAA4x;
        public int motionBlur = (int)MotionBlurChoice.Low;

        // Camera & Immersion (First-Person is primary in v0.4!)
        public bool defaultFirstPerson = true;
        public float baseFov = 78f;
        public bool dynamicFov = true;
        public float cameraMovement = 0.85f;
        public bool hideHud = false;

        // Audio
        public float masterVolume = 0.85f;
        public float windVolume = 0.85f;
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
        static readonly int SparkleStrengthId = Shader.PropertyToID("_SparkleStrength");
        static readonly int ShadowFadeStartId = Shader.PropertyToID("_ShadowFadeStart");

        public static GameSettings Load(bool automated)
        {
            var s = new GameSettings { resolutionIndex = automated ? 0 : 3 };
            if (automated) return s;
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
            preset = Mathf.Clamp(preset, 0, 3);
            resolutionIndex = Mathf.Clamp(resolutionIndex, 0, Resolutions.Length - 1);
            displayMode = Mathf.Clamp(displayMode, 0, 2);
            renderScale = Mathf.Clamp(renderScale, 0.70f, 1.25f);
            shadowDistance = Mathf.Clamp(shadowDistance, 95f, 300f);
            vegetationLodBias = Mathf.Clamp(vegetationLodBias, 0.55f, 1.40f);
            atmosphericEffects = Mathf.Clamp(atmosphericEffects, 0f, 1.25f);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, 3);
            motionBlur = Mathf.Clamp(motionBlur, 0, 3);
            baseFov = Mathf.Clamp(baseFov, 64f, 92f);
            cameraMovement = Mathf.Clamp01(cameraMovement);
            masterVolume = Mathf.Clamp01(masterVolume);
            windVolume = Mathf.Clamp01(windVolume);
            skiFoleyVolume = Mathf.Clamp01(skiFoleyVolume);
            steeringSensitivity = Mathf.Clamp(steeringSensitivity, 0.4f, 1.8f);
            lookSensitivity = Mathf.Clamp(lookSensitivity, 0.4f, 2.0f);
        }

        public void ApplyPreset(GraphicsPreset p)
        {
            preset = (int)p;
            switch (p)
            {
                case GraphicsPreset.Low:
                    renderScale = 0.85f;
                    shadowDistance = 120f;
                    vegetationLodBias = 0.65f;
                    atmosphericEffects = 0.50f;
                    antiAliasing = (int)AntiAliasingChoice.FXAA;
                    motionBlur = (int)MotionBlurChoice.Off;
                    break;
                case GraphicsPreset.Medium:
                    renderScale = 1.0f;
                    shadowDistance = 180f;
                    vegetationLodBias = 0.88f;
                    atmosphericEffects = 0.85f;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                case GraphicsPreset.Ultra:
                    renderScale = 1.15f;
                    shadowDistance = 280f;
                    vegetationLodBias = 1.30f;
                    atmosphericEffects = 1.15f;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Medium;
                    break;
                default: // High (M5 MacBook Air 60 FPS sweet spot)
                    renderScale = 1.0f;
                    shadowDistance = 235f;
                    vegetationLodBias = 1.05f;
                    atmosphericEffects = 1.0f;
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

        public void ApplyRuntime(Camera cam, VisualsConfig visuals, Volume volume, bool applyResolution = false)
        {
            ClampAll();
            Shader.SetGlobalFloat(AtmosIntensityId, atmosphericEffects);

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var aa = (AntiAliasingChoice)antiAliasing;
            if (urp != null)
            {
                urp.renderScale = renderScale;
                urp.shadowDistance = shadowDistance;
                urp.mainLightShadowmapResolution = preset == (int)GraphicsPreset.Ultra ? 4096 : 2048;
                urp.msaaSampleCount = aa == AntiAliasingChoice.MSAA4x ? 4 : 1;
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

            if (visuals != null && visuals.snowTerrain != null)
            {
                float sparkle = Mathf.Lerp(0.45f, 1.55f, Mathf.Clamp01(atmosphericEffects));
                visuals.snowTerrain.SetFloat(SparkleStrengthId, sparkle);
                visuals.snowTerrain.SetFloat(ShadowFadeStartId, Mathf.Max(80f, shadowDistance - 35f));
            }

            if (volume != null && volume.sharedProfile != null)
            {
                if (volume.sharedProfile.TryGet<MotionBlur>(out var mb))
                {
                    float mbIntensity = MotionBlurIntensity;
                    mb.active = mbIntensity > 0.001f;
                    mb.intensity.overrideState = true;
                    mb.intensity.value = mbIntensity;
                }
                if (volume.sharedProfile.TryGet<Bloom>(out var bloom))
                {
                    bloom.active = atmosphericEffects > 0.05f;
                    bloom.intensity.overrideState = true;
                    bloom.intensity.value = 0.26f * Mathf.Clamp(atmosphericEffects, 0.35f, 1.2f);
                }
            }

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
    }
}
