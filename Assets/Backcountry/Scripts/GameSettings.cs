using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    public enum AntiAliasingChoice { Off = 0, FXAA = 1, MSAA4x = 2, TAA = 3, SMAA = 4 }
    public enum MotionBlurChoice { Off = 0, Low = 1, Medium = 2, High = 3 }
    public enum DisplayModeChoice { Windowed = 0, Borderless = 1, Fullscreen = 2 }
    public enum ColorGradePreset { AlpineCinema = 0, CrispNatural = 1, GoldenMorning = 2, GlacierCold = 3, KodakFilm = 4 }

    public readonly struct DisplayPacingInfo
    {
        public readonly int RequestedFps;
        public readonly double DisplayRefreshHz;
        public readonly double AttainableFps;
        public readonly int VSyncCount;
        public readonly int ApplicationTargetFps;
        public readonly string CadenceLabel;

        public DisplayPacingInfo(int req, double refreshHz, double attainable, int vSync, int appTarget, string label)
        {
            RequestedFps = req;
            DisplayRefreshHz = refreshHz;
            AttainableFps = attainable;
            VSyncCount = vSync;
            ApplicationTargetFps = appTarget;
            CadenceLabel = label;
        }
    }

    /// <summary>
    /// Persistent player-facing settings and session resume state for Backcountry (v0.8).
    /// Provides six coherent presets (Performance, Balanced, High, Ultra, Adaptive, Custom),
    /// display-refresh-aware Apple Silicon Metal VSync divisor resolution, real URP/shader feature
    /// scaling, and non-blocking coalesced asynchronous atomic session saves.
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

        // Graphics & Display (Adaptive + Native display resolution for razor-sharp 4K / Retina monitors!)
        public int preset = (int)GraphicsPreset.Adaptive;
        public int resolutionIndex = 4; // Native display resolution (e.g. 4K on a 27" 4K monitor!)
        public int displayMode = (int)DisplayModeChoice.Borderless;
        public int targetFrameRate = 60;
        public bool adaptiveGraphics = true;
        public float renderScale = 0.96f;
        public float shadowDistance = 200f;
        public int shadowCascades = 2;
        public int shadowResolution = 2048;
        public bool ssaoEnabled = true;
        public bool lod1TreeShadows = true;
        public float vegetationLodBias = 1.0f;
        public float atmosphericEffects = 0.92f;
        public float particleDensity = 0.90f;
        public int shaderTier = 1; // 0 = Performance, 1 = Balanced/Adaptive, 2 = High/Ultra
        public int antiAliasing = (int)AntiAliasingChoice.SMAA;
        public int motionBlur = (int)MotionBlurChoice.Low;
        // Only presentation changes. Physics, saved positions and telemetry stay in SI.
        public bool metricUnits;
        public float LengthScale => metricUnits ? 1f : 1f / .3048f;
        public string LengthUnit => metricUnits ? "m" : "ft";
        public string ElevationUnit => metricUnits ? "M" : "FT";
        public string DistanceUnit => metricUnits ? "KM" : "MI";
        public string SpeedUnit => metricUnits ? "KM/H" : "MPH";
        public float Distance(float meters) => meters / (metricUnits ? 1000f : 1609.344f);
        public int Speed(float metersPerSecond) => Mathf.RoundToInt(Distance(metersPerSecond * 3600f));
        public int Length(float meters) => Mathf.RoundToInt(meters * LengthScale);
        public string MapSize => metricUnits ? "8.2 × 8.2 KM" : "5.1 × 5.1 MI";

        public int weather;
        public string WeatherName => AlpineAtmosphere.Conditions[weather].name;

        public void CycleWeather(int direction)
        {
            int count = AlpineAtmosphere.Conditions.Length;
            weather = (weather + direction + count) % count;
        }

        public int colorGrade = (int)ColorGradePreset.AlpineCinema;

        // Camera & Immersion
        public bool defaultFirstPerson = true;
        public static readonly (string name, float fov, float curvature)[] Lenses = {
            ("Standard", 70f, 0f), ("Wide", 80f, 0f), ("Ultra Wide", 98f, .60f), ("Fisheye", 114f, 1f)
        };
        public float baseFov = 80f;
        public float lensCurvature;

        public int LensIndex
        {
            get
            {
                for (int i = 0; i < Lenses.Length; i++)
                    if (Mathf.Approximately(baseFov, Lenses[i].fov) && Mathf.Approximately(lensCurvature, Lenses[i].curvature))
                        return i;
                return -1;
            }
        }

        public void SelectLens(int index)
        {
            var lens = Lenses[Mathf.Clamp(index, 0, Lenses.Length - 1)];
            baseFov = lens.fov;
            lensCurvature = lens.curvature;
        }

        public bool dynamicFov = true;
        public float cameraMovement = 0.70f;
        public float cameraBank = 0.45f;
        public bool stabilizeTricks = true;
        public bool goggleTint;
        public bool controllerVibration = true;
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
        static readonly int ShaderTierId = Shader.PropertyToID("_BackcountryShaderTier");
        static readonly int ShadowFadeId = Shader.PropertyToID("_BackcountryShadowFade");
        static readonly int SparkleStrengthId = Shader.PropertyToID("_SparkleStrength");
        static readonly int ShadowFadeStartId = Shader.PropertyToID("_ShadowFadeStart");

        static readonly object SaveLock = new();
        static int asyncSaveInFlight;
        static volatile string pendingJsonPayload;
        static volatile string pendingFilePath;

        [NonSerialized] public DisplayPacingInfo ActivePacing;

        public static double QueryDisplayRefreshHz()
        {
            var ratio = Screen.currentResolution.refreshRateRatio;
            double hz = ratio.denominator > 0 ? ratio.numerator / (double)ratio.denominator : 60.0;
            if (double.IsNaN(hz) || double.IsInfinity(hz) || hz < 24.0 || hz > 360.0) hz = 60.0;
            return hz;
        }

        /// <summary>
        /// Pure, deterministic display-refresh-aware VSync divisor solver.
        /// Guarantees 60 FPS on a 120 Hz ProMotion/external panel resolves to VSync divisor 2 (true 60 Hz)
        /// instead of running uncapped at 120 Hz, and honestly reports panel refresh caps on 60 Hz displays.
        /// </summary>
        public static DisplayPacingInfo ResolveDisplayPacing(int requestedFps, double displayRefreshHz)
        {
            double hz = displayRefreshHz >= 24.0 && displayRefreshHz <= 360.0 ? displayRefreshHz : 60.0;
            if (requestedFps <= 0)
                return new DisplayPacingInfo(0, hz, 0.0, 0, -1, $"Uncapped ({hz:F0} Hz display)");

            // If requested exceeds panel refresh, sync at panel max (VSync 1) and disclose actual rate.
            if (requestedFps >= hz * 0.96)
            {
                string label = requestedFps > hz * 1.08
                    ? $"{hz:F0} Hz panel cap (req {requestedFps})"
                    : $"{hz:F0} Hz (VSync ÷1)";
                return new DisplayPacingInfo(requestedFps, hz, hz, 1, -1, label);
            }

            // Try exact integer VSync divisor (1..4) within ±8% of requested target.
            int divisor = Mathf.Clamp((int)Math.Round(hz / requestedFps), 1, 4);
            double divided = hz / divisor;
            if (Math.Abs(divided - requestedFps) <= requestedFps * 0.08)
            {
                return new DisplayPacingInfo(requestedFps, hz, divided, divisor, -1,
                    $"{divided:F0} Hz (VSync ÷{divisor} on {hz:F0} Hz)");
            }

            // Non-integer display cadence (e.g. 144 Hz requesting 60 FPS): use software frame pacing.
            return new DisplayPacingInfo(requestedFps, hz, requestedFps, 0, requestedFps,
                $"Timed {requestedFps} FPS ({hz:F0} Hz display)");
        }

        public static GameSettings Load(bool automated)
        {
            var s = new GameSettings {
                resolutionIndex = automated ? 0 : 4,
                displayMode = automated ? (int)DisplayModeChoice.Windowed : (int)DisplayModeChoice.Borderless
            };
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
            string path = FilePath;
            string json = JsonUtility.ToJson(this, true);
            WriteAtomic(path, json);
        }

        /// <summary>
        /// Coalesced non-blocking background atomic save for periodic gameplay session checkpoints
        /// (eliminates synchronous File.WriteAllText stalls from the 120 Hz FixedUpdate loop!).
        /// </summary>
        public void SaveAsync(bool automated = false)
        {
            if (automated) return;
            ClampAll();
            pendingFilePath = FilePath;
            pendingJsonPayload = JsonUtility.ToJson(this, true);
            if (Interlocked.CompareExchange(ref asyncSaveInFlight, 1, 0) != 0) return;

            Task.Run(() =>
            {
                try
                {
                    while (true)
                    {
                        string p = pendingFilePath;
                        string j = Interlocked.Exchange(ref pendingJsonPayload, null);
                        if (j == null) break;
                        WriteAtomic(p, j);
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref asyncSaveInFlight, 0);
                    if (pendingJsonPayload != null && Interlocked.CompareExchange(ref asyncSaveInFlight, 1, 0) == 0)
                    {
                        Task.Run(() =>
                        {
                            try
                            {
                                string j2 = Interlocked.Exchange(ref pendingJsonPayload, null);
                                if (j2 != null) WriteAtomic(pendingFilePath, j2);
                            }
                            finally { Interlocked.Exchange(ref asyncSaveInFlight, 0); }
                        });
                    }
                }
            });
        }

        static void WriteAtomic(string path, string json)
        {
            try
            {
                lock (SaveLock)
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, json);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not save BackcountrySettings.json: {e.Message}");
            }
        }

        public void ClampAll()
        {
            preset = Mathf.Clamp(preset, 0, (int)GraphicsPreset.Custom);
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
            particleDensity = Mathf.Clamp(particleDensity, 0.25f, 1.25f);
            shaderTier = Mathf.Clamp(shaderTier, 0, 2);
            antiAliasing = Mathf.Clamp(antiAliasing, 0, 4);
            motionBlur = Mathf.Clamp(motionBlur, 0, 3);
            weather = Mathf.Clamp(weather, 0, AlpineAtmosphere.Conditions.Length - 1);
            colorGrade = Mathf.Clamp(colorGrade, 0, 4);
            baseFov = Mathf.Clamp(baseFov, 64f, 120f);
            lensCurvature = Mathf.Clamp01(lensCurvature);
            cameraMovement = Mathf.Clamp01(cameraMovement);
            cameraBank = Mathf.Clamp01(cameraBank);
            masterVolume = Mathf.Clamp01(masterVolume);
            windVolume = Mathf.Clamp01(windVolume);
            skiFoleyVolume = Mathf.Clamp01(skiFoleyVolume);
            steeringSensitivity = Mathf.Clamp(steeringSensitivity, 0.4f, 1.8f);
            lookSensitivity = Mathf.Clamp(lookSensitivity, 0.4f, 2.0f);
        }

        public void ApplyPreset(GraphicsPreset p)
        {
            preset = (int)p;
            if (p == GraphicsPreset.Custom)
            {
                ClampAll();
                return;
            }
            switch (p)
            {
                case GraphicsPreset.Performance:
                    // Attractive crisp snow & lighting with lean single-cascade shadows, no SSAO, Tier-0 shader
                    adaptiveGraphics = false;
                    renderScale = 0.85f;
                    shadowDistance = 145f;
                    shadowCascades = 1;
                    shadowResolution = 1024;
                    ssaoEnabled = false;
                    lod1TreeShadows = false;
                    vegetationLodBias = 0.82f;
                    atmosphericEffects = 0.62f;
                    particleDensity = 0.58f;
                    shaderTier = 0;
                    antiAliasing = (int)AntiAliasingChoice.FXAA;
                    motionBlur = (int)MotionBlurChoice.Off;
                    break;
                case GraphicsPreset.Balanced:
                    adaptiveGraphics = false;
                    renderScale = 0.92f;
                    shadowDistance = 185f;
                    shadowCascades = 2;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 0.94f;
                    atmosphericEffects = 0.86f;
                    particleDensity = 0.80f;
                    shaderTier = 1;
                    antiAliasing = (int)AntiAliasingChoice.SMAA;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                case GraphicsPreset.Ultra:
                    adaptiveGraphics = false;
                    renderScale = 1.00f;
                    shadowDistance = 265f;
                    shadowCascades = 3;
                    shadowResolution = 4096;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.22f;
                    atmosphericEffects = 1.12f;
                    particleDensity = 1.12f;
                    shaderTier = 2;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                case GraphicsPreset.Adaptive:
                    adaptiveGraphics = true;
                    renderScale = 0.96f;
                    shadowDistance = 200f;
                    shadowCascades = 2;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.00f;
                    atmosphericEffects = 0.94f;
                    particleDensity = 0.90f;
                    shaderTier = 1;
                    antiAliasing = (int)AntiAliasingChoice.SMAA;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
                default: // High
                    adaptiveGraphics = false;
                    renderScale = 1.00f;
                    shadowDistance = 220f;
                    shadowCascades = 3;
                    shadowResolution = 2048;
                    ssaoEnabled = true;
                    lod1TreeShadows = true;
                    vegetationLodBias = 1.04f;
                    atmosphericEffects = 1.00f;
                    particleDensity = 1.00f;
                    shaderTier = 2;
                    antiAliasing = (int)AntiAliasingChoice.MSAA4x;
                    motionBlur = (int)MotionBlurChoice.Low;
                    break;
            }
        }

        public float MotionBlurIntensity => (MotionBlurChoice)motionBlur switch {
            MotionBlurChoice.Low => 0.065f,
            MotionBlurChoice.Medium => 0.13f,
            MotionBlurChoice.High => 0.22f,
            _ => 0f
        };

        public static string ColorGradeLabel(ColorGradePreset grade) => grade switch {
            ColorGradePreset.CrispNatural  => "Crisp Natural",
            ColorGradePreset.GoldenMorning => "Golden Morning",
            ColorGradePreset.GlacierCold   => "Glacier Cold",
            ColorGradePreset.KodakFilm     => "Kodak Film",
            _ => "Alpine Cinema"
        };

        public string ColorGradeName => ColorGradeLabel((ColorGradePreset)Mathf.Clamp(colorGrade, 0, 4));

        public float ColorGradeVignetteBase => (ColorGradePreset)Mathf.Clamp(colorGrade, 0, 4) switch {
            ColorGradePreset.CrispNatural  => 0.06f,
            ColorGradePreset.GoldenMorning => 0.13f,
            ColorGradePreset.GlacierCold   => 0.14f,
            ColorGradePreset.KodakFilm     => 0.12f,
            _ => 0.11f
        };

        public void ApplyColorGrade(Volume volume, float effAtmos = 1f)
        {
            if (volume == null || volume.sharedProfile == null) return;
            var profile = volume.sharedProfile;
            var grade = (ColorGradePreset)Mathf.Clamp(colorGrade, 0, 4);

            float agxContrast, agxMidGrey, postExp, contrast, saturation, wbTemp, wbTint;
            Color splitShadow, splitHi;
            float splitBal;
            Vector4 lift, gamma, gain;
            float bloomThresh, bloomInt, bloomScatter, grainInt;

            switch (grade)
            {
                case ColorGradePreset.CrispNatural:
                    agxContrast = 1.28f; agxMidGrey = 0.162f;
                    postExp = -0.18f; contrast = 7f; saturation = 6f;
                    wbTemp = 0f; wbTint = 0f;
                    splitShadow = new Color(0.488f, 0.500f, 0.520f, 1f);
                    splitHi     = new Color(0.514f, 0.508f, 0.496f, 1f);
                    splitBal    = 0f;
                    lift  = new Vector4(1f, 1f, 1f, 0f);
                    gamma = new Vector4(1f, 1f, 1f, 0f);
                    gain  = new Vector4(1f, 1f, 1f, 0f);
                    bloomThresh = 1.38f; bloomInt = 0.16f; bloomScatter = 0.66f;
                    grainInt = 0f;
                    break;

                case ColorGradePreset.GoldenMorning:
                    agxContrast = 1.32f; agxMidGrey = 0.160f;
                    postExp = -0.19f; contrast = 14f; saturation = 17f;
                    wbTemp = 14f; wbTint = 2f;
                    splitShadow = new Color(0.402f, 0.462f, 0.625f, 1f);
                    splitHi     = new Color(0.635f, 0.540f, 0.400f, 1f);
                    splitBal    = 12f;
                    lift  = new Vector4(0.974f, 0.985f, 1.022f, -0.014f);
                    gamma = new Vector4(1.004f, 1.000f, 0.993f, 0f);
                    gain  = new Vector4(1.038f, 1.006f, 0.958f, 0.010f);
                    bloomThresh = 1.22f; bloomInt = 0.24f; bloomScatter = 0.70f;
                    grainInt = 0f;
                    break;

                case ColorGradePreset.GlacierCold:
                    agxContrast = 1.35f; agxMidGrey = 0.160f;
                    postExp = -0.22f; contrast = 15f; saturation = 7f;
                    wbTemp = -10f; wbTint = 1f;
                    splitShadow = new Color(0.395f, 0.502f, 0.632f, 1f);
                    splitHi     = new Color(0.486f, 0.516f, 0.556f, 1f);
                    splitBal    = -10f;
                    lift  = new Vector4(0.976f, 0.996f, 1.024f, -0.016f);
                    gamma = new Vector4(0.994f, 1.000f, 1.010f, 0f);
                    gain  = new Vector4(0.994f, 1.008f, 1.028f, 0.006f);
                    bloomThresh = 1.32f; bloomInt = 0.18f; bloomScatter = 0.64f;
                    grainInt = 0f;
                    break;

                case ColorGradePreset.KodakFilm:
                    agxContrast = 1.29f; agxMidGrey = 0.163f;
                    postExp = -0.19f; contrast = 11f; saturation = 15f;
                    wbTemp = 9f; wbTint = -4f;
                    splitShadow = new Color(0.440f, 0.515f, 0.542f, 1f);
                    splitHi     = new Color(0.598f, 0.548f, 0.446f, 1f);
                    splitBal    = 6f;
                    lift  = new Vector4(1.010f, 1.016f, 1.020f, 0.012f);
                    gamma = new Vector4(1.008f, 1.002f, 0.986f, 0f);
                    gain  = new Vector4(1.024f, 1.008f, 0.974f, 0.006f);
                    bloomThresh = 1.24f; bloomInt = 0.22f; bloomScatter = 0.70f;
                    grainInt = 0.11f;
                    break;

                default: // AlpineCinema (Default!)
                    agxContrast = 1.33f; agxMidGrey = 0.160f;
                    postExp = -0.20f; contrast = 13f; saturation = 14f;
                    wbTemp = 3f; wbTint = 1f;
                    splitShadow = new Color(0.418f, 0.488f, 0.605f, 1f);
                    splitHi     = new Color(0.582f, 0.530f, 0.444f, 1f);
                    splitBal    = 8f;
                    lift  = new Vector4(0.984f, 0.992f, 1.014f, -0.012f);
                    gamma = new Vector4(1.002f, 1.000f, 0.998f, 0f);
                    gain  = new Vector4(1.018f, 1.006f, 0.990f, 0.008f);
                    bloomThresh = 1.28f; bloomInt = 0.20f; bloomScatter = 0.68f;
                    grainInt = 0f;
                    break;
            }

            if (profile.TryGet<Tonemapping>(out var tone))
            {
                tone.active = true;
                tone.mode.Override(TonemappingMode.AgX);
                tone.agxContrast.Override(agxContrast);
                tone.agxMidGrey.Override(agxMidGrey);
            }
            if (profile.TryGet<ColorAdjustments>(out var ca))
            {
                ca.active = true;
                ca.postExposure.Override(postExp);
                ca.contrast.Override(contrast);
                ca.saturation.Override(saturation);
            }
            if (profile.TryGet<WhiteBalance>(out var wb))
            {
                wb.active = true;
                wb.temperature.Override(wbTemp);
                wb.tint.Override(wbTint);
            }
            if (profile.TryGet<SplitToning>(out var split))
            {
                split.active = true;
                split.shadows.Override(splitShadow);
                split.highlights.Override(splitHi);
                split.balance.Override(splitBal);
            }
            if (profile.TryGet<LiftGammaGain>(out var lgg))
            {
                lgg.active = true;
                lgg.lift.Override(lift);
                lgg.gamma.Override(gamma);
                lgg.gain.Override(gain);
            }
            if (profile.TryGet<Bloom>(out var bloom))
            {
                bloom.active = effAtmos > 0.05f;
                bloom.threshold.Override(bloomThresh);
                bloom.intensity.Override(bloomInt * Mathf.Clamp(effAtmos, 0.45f, 1.15f));
                bloom.scatter.Override(bloomScatter);
            }
            if (profile.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.Override(ColorGradeVignetteBase);
                vig.smoothness.Override(0.54f);
            }
            if (profile.TryGet<FilmGrain>(out var grain))
            {
                grain.active = grainInt > 0.001f;
                grain.type.Override(FilmGrainLookup.Thin1);
                grain.intensity.Override(grainInt);
                grain.response.Override(0.75f);
            }
        }

        [NonSerialized] bool paused;

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            ApplyFramePacing(false);
        }

        public DisplayPacingInfo ApplyFramePacing(bool automated)
        {
            double refreshHz = QueryDisplayRefreshHz();
            ActivePacing = ResolveDisplayPacing(paused ? 30 : targetFrameRate, refreshHz);
            if (!automated)
            {
                QualitySettings.vSyncCount = ActivePacing.VSyncCount;
                Application.targetFrameRate = ActivePacing.ApplicationTargetFps;
            }
            return ActivePacing;
        }

        public void ApplyRuntimeOverrides(Camera cam, VisualsConfig visuals, Volume volume,
            float effRenderScale, float effShadowDist, float effAtmos, bool effSsao, int effShaderTier = -1)
        {
            int tier = effShaderTier >= 0 ? effShaderTier : shaderTier;
            Shader.SetGlobalFloat(AtmosIntensityId, effAtmos);
            Shader.SetGlobalFloat(ShaderTierId, tier);
            // Wide ~46% shadowDistance fade band into baked canopy shade eliminates any sudden bright-to-shaded line!
            float fadeStart = Mathf.Max(55f, effShadowDist * 0.50f);
            float fadeRange = Mathf.Max(48f, effShadowDist * 0.46f);
            Shader.SetGlobalVector(ShadowFadeId, new Vector4(fadeStart, fadeRange, 0f, 0f));

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = Mathf.Clamp(effRenderScale, 0.65f, 1.20f);
                urp.shadowDistance = Mathf.Clamp(effShadowDist, 95f, 300f);
#pragma warning disable CS0618
                urp.upscalingFilter = effRenderScale < 0.99f ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Linear;
#pragma warning restore CS0618
            }

            if (visuals != null)
            {
                if (visuals.ssaoFeature != null)
                    visuals.ssaoFeature.SetActive(effSsao);
                if (visuals.snowTerrain != null)
                {
                    float sparkle = Mathf.Lerp(0.65f, 1.50f, Mathf.Clamp01(effAtmos));
                    visuals.snowTerrain.SetFloat(SparkleStrengthId, sparkle);
                    visuals.snowTerrain.SetFloat(ShadowFadeStartId, fadeStart);
                }
            }

            ApplyColorGrade(volume, effAtmos);
        }

        public void ApplyRuntime(Camera cam, VisualsConfig visuals, Volume volume,
            bool applyResolution = false, bool automated = false)
        {
            ClampAll();
            ApplyFramePacing(automated);

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var aa = (AntiAliasingChoice)antiAliasing;
            if (urp != null)
            {
                urp.shadowCascadeCount = shadowCascades;
                urp.mainLightShadowmapResolution = shadowResolution;
                urp.msaaSampleCount = aa == AntiAliasingChoice.MSAA4x ? 4 : 1;
#pragma warning disable CS0618
                urp.upscalingFilter = renderScale < 0.99f ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Linear;
#pragma warning restore CS0618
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
                        AntiAliasingChoice.SMAA => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                        AntiAliasingChoice.TAA => AntialiasingMode.TemporalAntiAliasing,
                        _ => AntialiasingMode.None
                    };
                    urpCam.antialiasingQuality = (aa == AntiAliasingChoice.SMAA && shaderTier < 2)
                        ? AntialiasingQuality.Medium
                        : AntialiasingQuality.High;
                    if (aa == AntiAliasingChoice.TAA)
                    {
                        ref var taa = ref urpCam.taaSettings;
                        taa.quality = TemporalAAQuality.High;
                        taa.baseBlendFactor = 0.84f;
                        taa.varianceClampScale = 0.90f;
                        taa.contrastAdaptiveSharpening = 0.22f;
                        taa.mipBias = -0.35f;
                        taa.jitterScale = 1.0f;
                    }
                }
            }

            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<MotionBlur>(out var mb))
            {
                float mbIntensity = MotionBlurIntensity;
                mb.active = mbIntensity > 0.001f;
                mb.mode.Override(MotionBlurMode.CameraAndObjects);
                mb.intensity.overrideState = true;
                mb.intensity.value = mbIntensity;
                mb.quality.Override((MotionBlurChoice)motionBlur switch {
                    MotionBlurChoice.High => MotionBlurQuality.High,
                    MotionBlurChoice.Medium => MotionBlurQuality.Medium,
                    _ => MotionBlurQuality.Low
                });
                mb.clamp.Override(0.014f);
            }

            ApplyRuntimeOverrides(cam, visuals, volume, renderScale, shadowDistance, atmosphericEffects, ssaoEnabled, shaderTier);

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

        public string TargetFpsLabel()
        {
            if (paused || targetFrameRate == 0) return targetFrameRate == 0 ? "Uncapped" : $"{targetFrameRate} FPS";
            if (ActivePacing.DisplayRefreshHz > 0 && ActivePacing.AttainableFps > 0
                && Math.Abs(ActivePacing.AttainableFps - targetFrameRate) > 4.0)
                return $"{targetFrameRate} ({ActivePacing.AttainableFps:F0} Hz cap)";
            return $"{targetFrameRate} FPS";
        }
    }
}
