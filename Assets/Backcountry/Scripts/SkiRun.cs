using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    public sealed partial class SkiRun : MonoBehaviour
    {
        public SkiTuning tuning;
        public Camera chase;
        public Material alpine;
        public VisualsConfig visuals;
        public InputActionAsset bindings;
        [Range(.2f, 2)] public float steeringSensitivity = 1;
        [Range(.01f, 1)] public float mouseSensitivity = .21f;
        [Range(30, 240)] public float stickDegreesPerSecond = 130;

        public enum Phase { Menu, Ready, Skiing, Paused, Collision, Finish }
        public Phase State { get; private set; }
        public SkiMotor Motor { get; private set; }
        public SkiInput Controls { get; private set; }
        public bool Diagnostics { get; private set; }
        public bool FirstPerson { get; private set; }
        public int StartIndex { get; private set; } = -1;
        public int MountainSpawnIndex { get; private set; }

        // Cached location label avoids per-frame string allocations in RunHud!
        string cachedCourseName = "Juniper Ridge";
        int cachedStartIdx = int.MinValue;
        byte cachedTrailId = 255, cachedRegionId = 255;
        MountainZone cachedZone = (MountainZone)255;
        bool cachedReadyMain;

        public string CourseName
        {
            get
            {
                if (StartIndex >= 0) return Practice.Starts[StartIndex].name;
                if (Motor == null || mountain == null || mountain.Snow.IsPractice) return "Juniper Ridge";
                bool readyMain = State == Phase.Ready && MountainSpawnIndex == 0;
                if (readyMain)
                {
                    if (!cachedReadyMain) { cachedReadyMain = true; cachedCourseName = "Juniper Ridge"; }
                    return cachedCourseName;
                }
                var z = mountain.Snow.ZoneDataAt(Motor.Position.x, Motor.Position.z);
                if (cachedReadyMain || cachedStartIdx != StartIndex || cachedTrailId != z.trailId
                    || cachedRegionId != z.regionId || cachedZone != z.zone)
                {
                    cachedReadyMain = false;
                    cachedStartIdx = StartIndex;
                    cachedTrailId = z.trailId;
                    cachedRegionId = z.regionId;
                    cachedZone = z.zone;
                    cachedCourseName = TerrainBlueprint.FormatLocationLabel(mountain.Snow.World, z);
                }
                return cachedCourseName;
            }
        }

        public float RunDistanceMeters { get; private set; }
        public float RunVerticalDropMeters { get; private set; }
        public float RunElapsedSeconds { get; private set; }
        float runStartY;

        public PhysicsLab Lab { get; private set; }
        public GraphicsQuality Quality { get; private set; }
        public GameSettings Settings { get; private set; }
        public PerformanceMonitor Perf { get; private set; }
        public TrickTracker Tricks { get; } = new();

        public (int lod0, int lod1, int lod2, int rocks, int chunks, int towers) ForestStats => mountain?.Forest != null
            ? (mountain.Forest.VisibleLod0Trees, mountain.Forest.VisibleLod1Trees, mountain.Forest.VisibleLod2Trees,
               mountain.Forest.VisibleRocks, mountain.ActiveTerrainChunks, mountain.Forest.VisibleTowers)
            : (0, 0, 0, 0, 0, 0);

        public (int activeChunks, int pendingJobs, int pooledTiles, int activeCells, int commits, int cellsBuilt, int builtTotal) StreamingStats
            => mountain != null
                ? (mountain.ActiveTerrainChunks, mountain.PendingTerrainJobs, mountain.PooledTerrainTiles,
                   mountain.ActiveForestCells, mountain.LastFrameTerrainCommits, mountain.LastFrameCellsBuilt, mountain.TerrainBuiltTotal)
                : (0, 0, 0, 0, 0, 0, 0);

        public Trial? Replay { get; private set; }
        public bool IsAutomated => capture != null || isTestRunner;
        public bool MenuOpen => menu != null && menu.ScreenState != MenuScreen.None;
        public float CompassHeading => view != null ? view.CurrentHeading : (Motor != null ? Motor.Heading : 0f);
        public Snowfield MainSnow => ridge?.Snow;
        public bool EnvCameraOverride { get; set; }
        public Vector3 EnvCamPos { get; set; }
        public Quaternion EnvCamRot { get; set; }

        // Optional fixed-step control hook for permanent FreeExplore PerfBench / Endurance routes
        internal System.Func<SkiMotor, SkiInput> ScriptedInputProvider { get; set; }
        internal int LastFrameFixedSteps { get; private set; }
        internal int TotalFixedSteps { get; private set; }

        public void EnableEnvTestArea()
        {
            if (mountain != null) mountain.Forest?.PopulateEnvTestArea(mountain.Snow);
        }

        int replayTick;
        bool isTestRunner;
        Snowfield labSnow;
        public Snowfield LabSnow => labSnow ??= new Snowfield(true);
        Mountain ridge, practice, mountain;
        SkierView skier;
        SkiTracks tracks;
        SnowSpray spray;
        AlpineAtmosphere atmosphere;
        SkiSound sound;
        float landing, vibration;
        Gamepad vibratingPad;
        ColorAdjustments lens;
        Color clearLens;
        LensDistortion distortion;
        float appliedCurvature = -1f;
        ChaseCamera view;
        RunHud hud;
        MenuSystem menu;
        Volume sceneVolume;
        InputActionMap actions;

        // Clock-synchronized pose snapshots (eliminates fixed-step quantization beat between root, rig & camera!)
        SkierPoseState prevPose, currPose;
        float jumpWindow, sessionSaveTimer;
        bool chargingJump;
        bool snap, cameraCut;
        bool isLoadOrWarmupFrame;

        // Per-frame high-resolution Stopwatch accumulators (zero allocations!)
        double framePhysicsMs, frameSaveMs;
        int frameFixedSteps;

        RunCapture capture;
        internal Mouse Pointer => capture?.Pointer ?? Mouse.current;
        internal Keyboard Keys => capture?.Keys ?? Keyboard.current;

        void Awake()
        {
            capture = RunCapture.FromArguments(this);
            isTestRunner = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-runTests") >= 0;

            Settings = GameSettings.Load(IsAutomated);
            Quality = new GraphicsQuality(visuals, Settings);
            Perf = new PerformanceMonitor();
            sceneVolume = Object.FindAnyObjectByType<Volume>();
            if (sceneVolume && sceneVolume.sharedProfile)
            {
                if (sceneVolume.sharedProfile.TryGet(out lens)) clearLens = lens.colorFilter.value;
                sceneVolume.sharedProfile.TryGet(out distortion);
            }
            Quality.BindScene(chase, sceneVolume, applyResolution: !IsAutomated, automated: IsAutomated);
            if (IsAutomated)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
            }
            else
            {
                Settings.ApplyFramePacing(automated: false);
            }

            if (chase != null && chase.farClipPlane < 24000f) chase.farClipPlane = 26000f;
            WorldData.EnsureLoaded(visuals);
            ridge = new Mountain(transform, new Snowfield(false, visuals), alpine, visuals);
            skier = new SkierView(transform, alpine, visuals);
            Material trackMat = visuals && visuals.skiTracks ? visuals.skiTracks : alpine;
            Material sprayMat = visuals && visuals.snowSpray ? visuals.snowSpray : alpine;
            tracks = new SkiTracks(transform, trackMat);
            view = new ChaseCamera(chase);
            spray = new SnowSpray(transform, sprayMat);
            atmosphere = new AlpineAtmosphere(transform, sprayMat);
            if (!chase.TryGetComponent<AudioListener>(out _)) chase.gameObject.AddComponent<AudioListener>();
            sound = gameObject.AddComponent<SkiSound>();
            ApplyAudioSettings();

            hud = new RunHud();
            menu = new MenuSystem();
            Lab = new PhysicsLab(tuning, System.IO.Path.Combine(capture?.Folder ?? Application.persistentDataPath, "PhysicsLab"));
            actions = bindings.FindActionMap("Ski", true).Clone();
            if (capture != null) actions.devices = new InputDevice[] { capture.Keys, capture.Pointer, capture.Pad };

            Restart();
            if (isTestRunner) Motor.FreeExplore = false;
            if (!IsAutomated)
            {
                // Launch interactive game cleanly into the live cinematic Main Menu!
                FirstPerson = Settings.defaultFirstPerson;
                skier.SetFirstPerson(FirstPerson);
                State = Phase.Menu;
                menu.Open(MenuScreen.Main);
            }
        }

        void OnEnable() => actions.Enable();
        void OnDisable()
        {
            CancelMovie();
            actions.Disable();
            StopVibration();
            SetLens(0f, false);
        }

        void SetLens(float curvature, bool amber)
        {
            if (lens)
            {
                Color target = amber ? clearLens * new Color(1f, .965f, .885f) : clearLens;
                lens.colorFilter.Override(amber && !snap && !cameraCut
                    ? Color.Lerp(lens.colorFilter.value, target, ChaseCamera.LensBlend(Time.unscaledDeltaTime))
                    : target);
            }
            if (!distortion || appliedCurvature == curvature) return;
            appliedCurvature = curvature;
            float strength = .63f * curvature;
            distortion.intensity.value = strength;
            // Invert URP 17.7 DistortUV at the diagonal corner to avoid stretched borders.
            float theta = Mathf.Deg2Rad * Mathf.Max(1.6f, 160f * strength);
            float corner = Mathf.Atan(1.414214f * Mathf.Tan(.5f * theta));
            distortion.scale.value = strength == 0f ? 1f : theta / (1.414214f * corner);
        }

        void StopVibration()
        {
            if (vibratingPad != null && vibratingPad.added) vibratingPad.ResetHaptics();
            vibratingPad = null;
            vibration = 0f;
        }

        void UpdateVibration()
        {
            var pad = Gamepad.current;
            if (vibratingPad != null && (pad != vibratingPad || !Settings.controllerVibration ||
                State != Phase.Skiing || Time.unscaledTime >= vibration)) StopVibration();
            if (IsAutomated || pad == null || !Settings.controllerVibration || State != Phase.Skiing) return;
            if (landing < .13f) return;
            vibratingPad = pad;
            pad.SetMotorSpeeds(.50f * landing, .27f * landing);
            vibration = Time.unscaledTime + .06f + .09f * landing;
        }

        public void ApplyAudioSettings()
        {
            if (sound != null && Settings != null)
                sound.SetVolumes(Settings.masterVolume, Settings.windVolume, Settings.skiFoleyVolume);
        }

        public void ApplyPerspective(bool firstPerson)
        {
            FirstPerson = firstPerson;
            skier?.SetFirstPerson(firstPerson);
            cameraCut = true;
        }

        public void OpenMainMenu()
        {
            SaveSessionProgress(asyncWrite: false);
            RecordingMovie = false;
            State = Phase.Menu;
            Controls = default;
            chargingJump = false;
            jumpWindow = 0f;
            Quality?.NotifyContextReset(Perf);
            menu.Open(MenuScreen.Main);
        }

        public void OpenMenuScreen(MenuScreen screen)
        {
            if (screen == MenuScreen.Main) { OpenMainMenu(); return; }
            if (screen == MenuScreen.Pause) { State = Phase.Paused; menu.Open(MenuScreen.Pause); return; }
            menu.Open(screen, State == Phase.Menu ? MenuScreen.Main : MenuScreen.Pause, MountainSpawnIndex);
        }

        public void EnterFreeSki(int spawnIndex)
        {
            menu.Close();
            StartIndex = -1;
            MountainSpawnIndex = Mathf.Clamp(spawnIndex, 0, TerrainBlueprint.Spawns.Length - 1);
            Restart();
            ApplyPerspective(Settings.defaultFirstPerson);
            State = Phase.Ready;
        }

        public void ResumeSavedSession()
        {
            menu.Close();
            StartIndex = -1;
            MountainSpawnIndex = Mathf.Clamp(Settings.lastSpawnIndex, 0, TerrainBlueprint.Spawns.Length - 1);
            Restart();
            ResetOnMountain(Settings.lastX, Settings.lastZ, Settings.lastHeading);
            Motor.SetMode((TraversalMode)Mathf.Clamp(Settings.lastTraversalMode, 0, 2));
            prevPose = currPose = SkierPoseState.Capture(Motor);
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            isLoadOrWarmupFrame = true;
            Quality?.NotifyContextReset(Perf);
            ApplyPerspective(Settings.defaultFirstPerson);
            State = Phase.Ready;
        }

        public void ResumePlay()
        {
            menu.Close();
            if (State == Phase.Paused) State = Phase.Skiing;
            chargingJump = false;
            jumpWindow = 0f;
            Controls = default;
            Quality?.NotifyContextReset(Perf);
        }

        public void QuitGame()
        {
            SaveSessionProgress(asyncWrite: false);
            Settings?.Save(IsAutomated);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

        void SaveSessionProgress(bool asyncWrite)
        {
            if (IsAutomated || Settings == null || Motor == null || StartIndex >= 0) return;
            long t0 = Stopwatch.GetTimestamp();
            Settings.hasContinueSession = true;
            Settings.lastSpawnIndex = MountainSpawnIndex;
            Settings.lastX = Motor.Position.x;
            Settings.lastZ = Motor.Position.z;
            Settings.lastHeading = Motor.Heading;
            Settings.lastTraversalMode = (int)Motor.Mode;
            if (asyncWrite) Settings.SaveAsync(false);
            else Settings.Save(false);
            frameSaveMs += (Stopwatch.GetTimestamp() - t0) * TicksToMs;
        }

        public void Watch(Trial trial)
        {
            StartIndex = System.Array.FindIndex(Practice.Starts, start => start.z == SkiTrial.Start(trial));
            Restart();
            Motor.FreeExplore = false;
            Replay = trial;
            replayTick = 0;
            State = Phase.Skiing;
            Lab.StartRecording(trial.ToString());
        }

        public void SelectMountainSpawn(int index)
        {
            StartIndex = -1;
            MountainSpawnIndex = Mathf.Clamp(index, 0, TerrainBlueprint.Spawns.Length - 1);
            Restart();
        }

        void ResetOnMountain(float x, float z, float heading)
        {
            mountain.WarmupStreaming(new Vector3(x, mountain.Snow.Height(x, z), z),
                Quality != null ? Quality.EffectiveShadowDistance : 225f,
                Quality != null ? Quality.LodBias : 1f);
            Motor.Reset(x, z, heading);
        }

        public void TeleportFreeExplore(float x, float z, float heading = 0f)
        {
            menu?.Close();
            StartIndex = -1;
            if (mountain != ridge)
            {
                mountain?.Root.SetActive(false);
                mountain = ridge;
                mountain.Root.SetActive(true);
                Motor = new SkiMotor(mountain.Snow, Lab.Live);
            }
            Motor.Obstacles = mountain.Obstacles;
            Motor.Rails = mountain.Rails;
            Motor.FreeExplore = true;
            ResetOnMountain(x, z, heading);
            Tricks.Reset();
            tracks.Clear();
            spray.Clear();
            prevPose = currPose = SkierPoseState.Capture(Motor);
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            chargingJump = false;
            jumpWindow = 0f;
            Controls = default;
            State = Phase.Ready;
            snap = true;
            isLoadOrWarmupFrame = true;
            Quality?.NotifyContextReset(Perf);
        }

        internal void StartScriptedFreeSki(int spawnIndex, bool firstPerson, System.Func<SkiMotor, SkiInput> inputFn)
        {
            ScriptedInputProvider = inputFn;
            EnterFreeSki(spawnIndex);
            Motor.FreeExplore = true;
            ApplyPerspective(firstPerson);
            State = Phase.Skiing;
            TotalFixedSteps = 0;
            prevPose = currPose = SkierPoseState.Capture(Motor);
            isLoadOrWarmupFrame = true;
            Quality?.NotifyContextReset(Perf);
        }

        public void Restart()
        {
            RecordingMovie = false;
            Replay = null;
            Lab.StopRecording();
            if (StartIndex >= 0) practice ??= new Mountain(transform, LabSnow, alpine, visuals);
            var selected = StartIndex < 0 ? ridge : practice;
            if (mountain != selected)
            {
                mountain?.Root.SetActive(false);
                mountain = selected;
                mountain.Root.SetActive(true);
                Motor = new SkiMotor(mountain.Snow, Lab.Live);
            }
            Motor.Obstacles = mountain.Obstacles;
            Motor.Rails = mountain.Rails;
            // Keep scripted smoke/playmode/lab baselines deterministic while allowing WorldQA/MechQA/PerfBench full 8.2 km FreeExplore!
            Motor.FreeExplore = capture == null || capture.WorldQaMode || capture.MechQaMode || capture.ParkQaMode || capture.PerfBenchMode || capture.EnduranceMode;

            if (StartIndex < 0)
            {
                var sp = TerrainBlueprint.Spawns[MountainSpawnIndex];
                ResetOnMountain(sp.x, sp.z, sp.heading);
            }
            else
            {
                int z = Practice.Starts[StartIndex].z;
                Motor.Reset(Snowfield.Trail(z), z);
            }
            Tricks.Reset();
            tracks.Clear();
            spray.Clear();
            prevPose = currPose = SkierPoseState.Capture(Motor);
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            chargingJump = false;
            jumpWindow = 0;
            Controls = default;
            State = Phase.Ready;
            snap = true;
            isLoadOrWarmupFrame = true;
            Quality?.NotifyContextReset(Perf);
        }

        SkiInput ReadLiveControls(bool includeJumpPress)
        {
            float steerMult = steeringSensitivity * (Settings != null ? Settings.steeringSensitivity : 1f);
            float tuck = actions["Tuck"].ReadValue<float>();
            float turn = Mathf.Clamp(actions["Steer"].ReadValue<float>() * steerMult, -1, 1);
            float brake = actions["Brake"].ReadValue<float>();
            bool free = Motor.FreeExplore;
            bool tech = free && actions[Settings.swapTrickButtons ? "Grab" : "Technical"].IsPressed();
            bool baseGrab = free && actions[Settings.swapTrickButtons ? "Technical" : "Grab"].IsPressed();

            var jump = actions["Jump"];
            bool chargeable = free && Motor.Mode == TraversalMode.AlpineSkiing && Motor.Grounded;
            bool jumpTriggered = false;
            if (includeJumpPress)
            {
                if (jump.WasPressedThisFrame())
                {
                    chargingJump = chargeable;
                    jumpTriggered = !chargeable && (Motor.Grounded || Motor.Grinding);
                }
                if (jump.WasReleasedThisFrame())
                {
                    jumpTriggered |= chargingJump && chargeable;
                    chargingJump = false;
                }
                if (!chargeable) chargingJump = false;
            }

            // Triggers stay dedicated to skiing. The stick or keyboard sets the trick direction.
            float stickY = actions["StickY"].ReadValue<float>();
            float keyPitch = (actions["Tuck"].activeControl?.device is Keyboard ? tuck : 0f)
                - (actions["Brake"].activeControl?.device is Keyboard ? brake : 0f);
            float airPitch = Mathf.Abs(stickY) > .15f ? stickY : keyPitch;
            GrabStyle grabStyle = GrabStyle.None;
            bool anyGrab = baseGrab;
            if (free)
            {
                bool gTail   = actions["GrabTail"]?.IsPressed() == true;
                bool gNose   = actions["GrabNose"]?.IsPressed() == true;
                bool gMute   = actions["GrabMute"]?.IsPressed() == true;
                bool gIndy   = actions["GrabIndy"]?.IsPressed() == true;
                bool gSpread = actions["GrabSpread"]?.IsPressed() == true;
                bool gMouse  = !Lab.Open && !MenuOpen && actions["QuickGrab"]?.IsPressed() == true;

                if (gSpread || ((baseGrab || gMouse) && tech)) grabStyle = GrabStyle.SpreadEagle;
                else if (gTail) grabStyle = GrabStyle.Tail;
                else if (gNose) grabStyle = GrabStyle.Nose;
                else if (gMute) grabStyle = GrabStyle.Mute;
                else if (gIndy) grabStyle = GrabStyle.Indy;
                else if (baseGrab || gMouse)
                {
                    // Directional combo with Q / Mouse Click / Gamepad RB + WASD or Left Stick!
                    if (airPitch > 0.35f) grabStyle = GrabStyle.Nose;
                    else if (airPitch < -0.35f) grabStyle = GrabStyle.Tail;
                    else if (turn < -0.35f) grabStyle = GrabStyle.Mute;
                    else if (turn > 0.35f) grabStyle = GrabStyle.Indy;
                    else grabStyle = GrabStyle.Safety;
                }
                anyGrab = baseGrab || grabStyle != GrabStyle.None;
            }

            // A pivot by itself never changes stance or charges a jump.
            float butterCmd = tech && anyGrab && Motor.Grounded && !chargingJump && Mathf.Abs(airPitch) > .25f
                ? Mathf.Clamp(airPitch, -1f, 1f)
                : 0f;

            return new SkiInput {
                Tuck = tuck,
                Turn = turn,
                Brake = brake,
                Technical = tech,
                Grab = anyGrab,
                Jump = jumpTriggered,
                PreloadHold = chargingJump && chargeable && jump.IsPressed(),
                AirPitch = airPitch,
                GrabType = grabStyle,
                ButterCmd = butterCmd
            };
        }

        void Update()
        {
            if (RenderingMovie) { WriteMovieFrame(); return; }
            capture?.Tick();
            if (Keys?.f8Key.wasPressedThisFrame == true && State != Phase.Menu && !MenuOpen && StartIndex < 0)
            {
                ToggleMovie();
                return;
            }

            // When Main Menu, Mountain Selection, Settings, or interactive Pause Menu is open,
            // let MenuSystem handle all input cleanly without driving the skier!
            if (State == Phase.Menu || MenuOpen)
            {
                chargingJump = false;
                if (State == Phase.Paused && menu.ScreenState == MenuScreen.Pause && actions["Pause"].WasPressedThisFrame())
                    ResumePlay();
                else if (State == Phase.Paused && menu.ScreenState == MenuScreen.MountainSelect
                    && Keys != null && Keys.mKey.wasPressedThisFrame)
                    ResumePlay();
                return;
            }

            if (actions["Lab"].WasPressedThisFrame()) Lab.Open = !Lab.Open;
            if (actions["Record"].WasPressedThisFrame())
            {
                if (Lab.Recording) Lab.StopRecording();
                else Lab.StartRecording(CourseName);
            }
            if (actions["View"].WasPressedThisFrame())
            {
                ApplyPerspective(!FirstPerson);
                if (!IsAutomated)
                    hud?.ShowToast(FirstPerson ? "FIRST-PERSON VIEW" : "THIRD-PERSON VIEW", 1.4f);
            }
            if (FirstPerson && actions["CycleLens"].WasPressedThisFrame())
            {
                Settings.SelectLens((Settings.LensIndex + 1) % GameSettings.Lenses.Length);
                Settings.SaveAsync(IsAutomated);
                hud?.ShowToast($"LENS  ·  {GameSettings.Lenses[Settings.LensIndex].name.ToUpper()}");
            }
            if (actions["Diagnostics"].WasPressedThisFrame()) Diagnostics = !Diagnostics;

            var kb = Keys;
            if (!Replay.HasValue && StartIndex < 0 && State != Phase.Paused)
            {
                if (actions["Tour"].WasPressedThisFrame()) ToggleMode(TraversalMode.SkiTouring);
                else if (actions["Walk"].WasPressedThisFrame()) ToggleMode(TraversalMode.OnFoot);
                else if (kb != null && !Lab.Open && kb.tabKey.wasPressedThisFrame)
                {
                    // One-key smart gear cycle: Ski -> Uphill Skins -> Walk On Foot -> Ski!
                    var nextMode = Motor.Mode == TraversalMode.AlpineSkiing ? TraversalMode.SkiTouring
                        : Motor.Mode == TraversalMode.SkiTouring ? TraversalMode.OnFoot
                        : TraversalMode.AlpineSkiing;
                    ToggleMode(nextMode);
                }
            }
            if (kb != null && !Replay.HasValue)
            {
                if (kb.f5Key.wasPressedThisFrame) Quality?.Cycle(IsAutomated, Perf);
                if (kb.f7Key.wasPressedThisFrame && Diagnostics) Perf?.ToggleCsvRecording();
                if (kb.yKey.wasPressedThisFrame)
                {
                    Settings.CycleWeather(1);
                    Settings.SaveAsync(IsAutomated);
                    hud?.ShowToast($"WEATHER  ·  {Settings.WeatherName.ToUpper()}");
                }
                if (kb.gKey.wasPressedThisFrame && Settings != null)
                {
                    Settings.colorGrade = (Settings.colorGrade + 1) % 5;
                    Settings.ApplyColorGrade(sceneVolume, Quality != null ? Quality.EffectiveAtmos : Settings.atmosphericEffects);
                    Settings.SaveAsync(IsAutomated);
                    hud?.ShowToast($"COLOR GRADE  ·  {Settings.ColorGradeName.ToUpper()}");
                }
                if (kb.hKey.wasPressedThisFrame && Settings != null)
                {
                    Settings.hideHud = !Settings.hideHud;
                    Settings.SaveAsync(IsAutomated);
                    if (!IsAutomated)
                        hud?.ShowToast(Settings.hideHud ? "HUD HIDDEN  •  PRESS H TO SHOW" : "HUD VISIBLE", 1.8f);
                }
                if (kb.mKey.wasPressedThisFrame && !IsAutomated && StartIndex < 0)
                {
                    State = Phase.Paused;
                    // Return straight back to live skiing when closing the Trail Map!
                    menu.Open(MenuScreen.MountainSelect, MenuScreen.None, MountainSpawnIndex);
                    return;
                }
            }

            if (kb != null && kb.f6Key.wasPressedThisFrame && StartIndex >= 0 && !Replay.HasValue)
            {
                Restart();
                Diagnostics = true;
                return;
            }
            bool next = actions["Next"].WasPressedThisFrame();
            bool back = actions["Previous"].WasPressedThisFrame();
            if (actions["Course"].WasPressedThisFrame() || next || back)
            {
                int count = Practice.Starts.Length;
                if (next || back)
                    StartIndex = (Mathf.Max(0, StartIndex) + (next ? 1 : -1) + count) % count;
                else StartIndex = StartIndex < 0 ? 0 : -1;
                Restart();
                return;
            }
            if (actions["Reset"].WasPressedThisFrame()
                || ((State == Phase.Finish || State == Phase.Collision)
                    && (actions["Jump"].WasPressedThisFrame() || (kb != null && kb.enterKey.wasPressedThisFrame))))
            {
                Restart();
                return;
            }
            if (actions["Pause"].WasPressedThisFrame())
            {
                if (State == Phase.Skiing || State == Phase.Ready)
                {
                    State = Phase.Paused;
                    if (!IsAutomated || capture?.ScenicMode == true) menu.Open(MenuScreen.Pause, MenuScreen.None);
                }
                else if (State == Phase.Paused)
                {
                    State = Phase.Skiing;
                }
                chargingJump = false;
                jumpWindow = 0;
                Controls = default;
                return;
            }
            if (Replay.HasValue || ScriptedInputProvider != null) return;
            Drive(ReadLiveControls(includeJumpPress: true));
        }

        void ToggleMode(TraversalMode mode)
        {
            var target = Motor.Mode == mode ? TraversalMode.AlpineSkiing : mode;
            if (Motor.SetMode(target))
            {
                if (State == Phase.Ready) State = Phase.Skiing;
                if (!IsAutomated)
                {
                    string label = target == TraversalMode.OnFoot ? "WALKING ON FOOT"
                        : target == TraversalMode.SkiTouring ? "UPHILL SKINS"
                        : "ALPINE SKIS";
                    hud?.ShowToast(label, 1.5f);
                }
            }
            else if (!IsAutomated && Motor.FreeExplore)
            {
                hud?.ShowToast(!Motor.Grounded ? "LAND FIRST TO SWITCH GEAR" : "SLOW DOWN TO SWITCH GEAR", 1.8f);
            }
        }

        void Drive(SkiInput input)
        {
            // Release cleanly into live gravity skiing when pushing off (W), turning skis (A/D), or hopping in (Space)
            if (State == Phase.Ready && (input.Tuck > .1f
                || (Motor.FreeExplore && (Mathf.Abs(input.Turn) > .25f || input.Jump || input.PreloadHold))
                || (Mathf.Abs(input.Turn) > .3f && Motor.Mode != TraversalMode.AlpineSkiing)))
                State = Phase.Skiing;
            if (State != Phase.Skiing) return;
            Controls = input;
            if (input.Jump) jumpWindow = .14f;
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused)
            {
                Quality?.RefreshDisplayPacing(IsAutomated, Perf);
            }
            else if (!IsAutomated && State == Phase.Skiing)
            {
                StopVibration();
                State = Phase.Paused;
                menu.Open(MenuScreen.Pause, MenuScreen.None);
                chargingJump = false;
                jumpWindow = 0;
                Controls = default;
            }
        }

        void FixedUpdate()
        {
            if (State != Phase.Skiing) return;
            long physStart = Stopwatch.GetTimestamp();

            prevPose = currPose;
            SkiInput input;
            if (Replay.HasValue)
            {
                Controls = input = SkiTrial.Input(Replay.Value, replayTick++);
            }
            else if (ScriptedInputProvider != null)
            {
                Controls = input = ScriptedInputProvider(Motor);
                if (input.Jump) jumpWindow = .1f;
            }
            else
            {
                // Poll freshest live analog steering/tuck/brake right before FixedUpdate step (cuts 1 frame of input lag!)
                if (!IsAutomated && !MenuOpen)
                    Controls = ReadLiveControls(includeJumpPress: false);
                input = Controls;
            }

            input.Jump = jumpWindow > 0 && Motor.CanJump;
            jumpWindow = input.Jump ? 0 : Mathf.Max(0, jumpWindow - Time.fixedDeltaTime);
            Motor.LandingAssist = Settings.assistLandings ? 1 : 0;

            Vector3 beforePos = Motor.Position;
            bool wasGrinding = Motor.Grinding;
            Motor.Step(input, Time.fixedDeltaTime);
            Tricks.Step(Motor, Time.fixedDeltaTime);
            // A single render can span several steps. Latch touchdown & rail lock-on clanks!
            if (!prevPose.Grounded && Motor.Grounded)
                landing = Mathf.Max(landing, Mathf.Clamp01(Motor.Impact / 7f));
            if (!wasGrinding && Motor.Grinding)
                sound?.TriggerObstacleImpact(Motor.GrindIsBox ? ObstacleKind.FallenLog : ObstacleKind.LiftTower, Mathf.Max(6f, Motor.Speed), 0.7f);
            currPose = SkierPoseState.Capture(Motor);
            frameFixedSteps++;
            TotalFixedSteps++;

            Lab.Sample(Motor, input);
            Vector3 p = Motor.Position;
            RunElapsedSeconds += Time.fixedDeltaTime;
            RunDistanceMeters += Vector3.Distance(beforePos, p);
            RunVerticalDropMeters = Mathf.Max(RunVerticalDropMeters, runStartY - p.y);

            bool openWorldFree = Motor.FreeExplore && StartIndex < 0 && !Replay.HasValue;
            if (!openWorldFree)
            {
                if (!Replay.HasValue && p.z >= Snowfield.Finish) State = Phase.Finish;
                else if (Mathf.Abs(p.x) >= Snowfield.HalfWidth - 8 || Motor.LastObstacleContact.Hit || mountain.HitTree(beforePos, p))
                {
                    Motor.Stop();
                    currPose = SkierPoseState.Capture(Motor);
                    State = Phase.Collision;
                }
            }
            else
            {
                sessionSaveTimer += Time.fixedDeltaTime;
                if (sessionSaveTimer > 6f)
                {
                    sessionSaveTimer = 0f;
                    // Coalesced background atomic write — NEVER blocks the 120 Hz simulation loop!
                    SaveSessionProgress(asyncWrite: true);
                }

                if (Motor.LastObstacleContact.Hit)
                {
                    var hit = Motor.LastObstacleContact;
                    landing = Mathf.Max(landing, Mathf.Clamp01(hit.ImpactSpeed * hit.ImpactCos / 14f));
                    sound?.TriggerObstacleImpact(hit.Kind, hit.ImpactSpeed, hit.ImpactCos);
                }

                bool outOfWorld = p.x < mountain.Snow.MinX + 14 || p.x > mountain.Snow.MaxX - 14
                    || p.z < mountain.Snow.MinZ + 14 || p.z > mountain.Snow.MaxZ - 14;
                if (outOfWorld)
                {
                    Motor.Stop();
                    currPose = SkierPoseState.Capture(Motor);
                    State = Phase.Collision;
                }
            }

            if (Replay.HasValue && State == Phase.Skiing && replayTick >= SkiTrial.Ticks)
            {
                Replay = null;
                State = Phase.Paused;
                Controls = default;
            }
            if (State != Phase.Skiing)
            {
                Replay = null;
                Lab.StopRecording();
            }

            RecordTick();
            framePhysicsMs += (Stopwatch.GetTimestamp() - physStart) * TicksToMs;
        }

        void LateUpdate()
        {
            if (!IsAutomated && !RenderingMovie && !RecordingMovie) Settings?.SetPaused(State == Phase.Paused);
            float lodBias = Quality != null ? Quality.LodBias : 1f;
            float shadowDist = Quality != null ? Quality.EffectiveShadowDistance : 225f;
            bool lod1Shadows = Quality == null || Quality.EffectiveLod1Shadows;
            float atmosEff = Quality != null ? Quality.EffectiveAtmos * Quality.EffectiveParticles : 1f;
            float streamScale = Quality != null ? Quality.EffectiveStreamBudgetScale : 1f;
            double terrainBudget = 0.85 * streamScale;
            double cellBudget = 0.65 * streamScale;

            long t0 = Stopwatch.GetTimestamp();
            double poseCamMs = 0.0, forestRenderMs = 0.0;

            if (snap || State != Phase.Skiing) landing = 0f;
            UpdateVibration();
            bool throughGoggles = FirstPerson && State != Phase.Menu && !EnvCameraOverride;
            float curvature = throughGoggles ? Settings.lensCurvature : 0f;
            // Blend zoom and distortion together so a lens switch never kicks the view in opposite directions.
            if (throughGoggles && !cameraCut && !snap && appliedCurvature >= 0f && Mathf.Abs(appliedCurvature - curvature) > .001f)
                curvature = Mathf.Lerp(appliedCurvature, curvature, ChaseCamera.LensBlend(Time.deltaTime));
            SetLens(curvature, throughGoggles && Settings.goggleTint);
            if (State == Phase.Menu)
            {
                view.FollowMenu(mountain.Snow, Time.unscaledTime);
                if (sceneVolume && sceneVolume.sharedProfile && sceneVolume.sharedProfile.TryGet<Vignette>(out var vig))
                    vig.intensity.value = Settings.ColorGradeVignetteBase;
                poseCamMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
                mountain?.UpdateStreaming(chase.transform.position, Vector3.zero, shadowDist, lodBias, terrainBudget, cellBudget);
                t0 = Stopwatch.GetTimestamp();
                float canopy = mountain.CanopyDensityAt(chase.transform.position);
                atmosphere.Update(chase, 2f, atmosEff, Settings.weather, mountain, canopy);
                sound.Drive(default, false, canopy, null, null, 0f, 0f, atmosphere.WindSpeed);
                mountain?.RenderForest(chase, lodBias, shadowDist, lod1Shadows);
                forestRenderMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
            }
            else
            {
                float t = State == Phase.Skiing ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
                var interp = RenderingMovie ? FilmPose() : State == Phase.Skiing ? SkierPoseState.Lerp(in prevPose, in currPose, t) : currPose;
                Vector3 p = interp.Position;

                // Predictive streaming using real velocity & bounded time budgets (<= 1.5 ms combined!)
                Vector3 streamFocus = EnvCameraOverride ? EnvCamPos : p;
                Vector3 streamVel = EnvCameraOverride ? Vector3.zero : interp.Velocity;
                mountain?.UpdateStreaming(streamFocus, streamVel, shadowDist, lodBias, terrainBudget, cellBudget);

                t0 = Stopwatch.GetTimestamp();
                float canopy = mountain != null ? mountain.CanopyDensityAt(streamFocus) : 0f;
                skier.Pose(in interp, Motor, snap ? 1f : Time.deltaTime);

                bool drag = !MenuOpen && actions["Drag"].IsPressed();
                Vector2 stick = !MenuOpen ? actions["Look"].ReadValue<Vector2>() : Vector2.zero;
                Vector2 delta = stick * (stickDegreesPerSecond * Time.deltaTime);
                if (drag) delta += actions["Pointer"].ReadValue<Vector2>() * mouseSensitivity;
                if (EnvCameraOverride)
                {
                    chase.transform.SetPositionAndRotation(EnvCamPos, EnvCamRot);
                }
                else
                {
                    view.Follow(in interp, mountain.Snow, skier, FirstPerson, Time.deltaTime, snap || cameraCut,
                        delta, drag || stick != Vector2.zero, MenuOpen ? 0f : actions["Zoom"].ReadValue<float>(),
                        Settings, sceneVolume, spray.PowderPlumeIntensity,
                        RenderingMovie && movieShot == 1 ? 42f * Mathf.Sin(Mathf.Max(0, frame) * .32f / Rates[movieRate]) : 0f);
                }
                atmosphere.Update(chase, interp.Speed, atmosEff, Settings.weather, mountain, canopy);
                if (State == Phase.Skiing || RenderingMovie)
                {
                    spray.Update(mountain.Snow, atmosphere.Wind, in interp, skier.Contacts, landing, Settings.particleDensity, Time.deltaTime, skier.BootStrike);
                    if (skier.PoleStrike != 0f)
                        spray.PolePuff(skier.LastPoleTipPos, interp.Velocity, skier.LastPoleSoft);
                    tracks.Trace(in interp, skier.Contacts, mountain.Snow, skier.BootStrike);
                }
                sound.Drive(in interp, State == Phase.Skiing || RenderingMovie, canopy, skier.Contacts, chase.transform, landing, skier.PoleStrike, atmosphere.WindSpeed, Mathf.Max(spray.PowderPlumeIntensity, spray.SlideSound), skier.BootStrike >= 0);
                if (throughGoggles && (RenderingMovie || State == Phase.Skiing || State == Phase.Ready))
                    spray.Breath(chase, interp.Speed, Time.deltaTime);
                landing = 0f;
                poseCamMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;

                t0 = Stopwatch.GetTimestamp();
                mountain?.RenderForest(chase, lodBias, shadowDist, lod1Shadows);
                forestRenderMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
                snap = cameraCut = false;
            }

            // Record exact subsystem timings and update PerformanceMonitor + Adaptive controller!
            var ss = StreamingStats;
            Perf?.RecordSubsystems(
                (float)framePhysicsMs,
                mountain != null ? (float)mountain.LastFrameTerrainMs : 0f,
                mountain != null ? (float)mountain.LastFrameCellMs : 0f,
                (float)forestRenderMs,
                (float)poseCamMs,
                (float)frameSaveMs,
                ss.commits, ss.pendingJobs, ss.cellsBuilt,
                isLoadOrWarmupFrame);

            double attainable = Quality != null && Quality.Pacing.AttainableFps > 1.0
                ? Quality.Pacing.AttainableFps
                : (Settings != null && Settings.targetFrameRate > 0 ? Settings.targetFrameRate : 60.0);
            bool vSyncOn = QualitySettings.vSyncCount > 0;
            Perf?.Sample((float)(1000.0 / attainable), vSyncOn);

            bool allowAdaptive = (!IsAutomated && State != Phase.Menu && !MenuOpen)
                || (capture != null && (capture.BenchMode || capture.PerfBenchMode || capture.EnduranceMode || capture.GoldRunMode));
            Quality?.TickAdaptive(Perf, Time.unscaledDeltaTime, allowAdaptive);

            LastFrameFixedSteps = frameFixedSteps;
            frameFixedSteps = 0;
            framePhysicsMs = 0.0;
            frameSaveMs = 0.0;
            isLoadOrWarmupFrame = false;

            capture?.LateTick();
        }

        void OnGUI()
        {
            if (RenderingMovie) { DrawFilm(); return; }
            hud?.Draw(this);
            if (RecordingMovie && !MenuOpen)
                GUI.Box(new Rect((Screen.width - 176) / 2, 12, 176, 28), $"● REC   {MovieSeconds:0.0}s   •   F8 STOP");
            menu?.Draw(this);
        }

        void OnDestroy()
        {
            SaveSessionProgress(asyncWrite: false);
            Perf?.Dispose();
            spray?.Dispose();
            skier?.Dispose();
            menu?.Dispose();
            Lab?.Dispose();
            actions?.Dispose();
            ridge?.Dispose();
            practice?.Dispose();
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null && (filter.sharedMesh.name.StartsWith("Snow ")
                    || filter.sharedMesh.name.StartsWith("Piste ")
                    || filter.sharedMesh.name.StartsWith("Range ")
                    || filter.sharedMesh.name == "Tracks"))
                    Destroy(filter.sharedMesh);
            }
        }
    }
}
