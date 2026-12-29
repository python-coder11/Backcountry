using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Backcountry
{
    public sealed class SkiRun : MonoBehaviour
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
        public string CourseName => StartIndex < 0
            ? (Motor != null && mountain != null && !mountain.Snow.IsPractice
                ? (State == Phase.Ready && MountainSpawnIndex == 0
                    ? "Juniper Ridge"
                    : TerrainBlueprint.FormatLocationLabel(mountain.Snow.World, mountain.Snow.ZoneDataAt(Motor.Position.x, Motor.Position.z)))
                : "Juniper Ridge")
            : Practice.Starts[StartIndex].name;

        public float RunDistanceMeters { get; private set; }
        public float RunVerticalDropMeters { get; private set; }
        public float RunElapsedSeconds { get; private set; }
        float runStartY;

        public PhysicsLab Lab { get; private set; }
        public GraphicsQuality Quality { get; private set; }
        public GameSettings Settings { get; private set; }
        public PerformanceMonitor Perf { get; private set; }
        public (int lod0, int lod1, int lod2, int rocks, int chunks, int bldgs) ForestStats => mountain?.Forest != null
            ? (mountain.Forest.VisibleLod0Trees, mountain.Forest.VisibleLod1Trees, mountain.Forest.VisibleLod2Trees,
               mountain.Forest.VisibleRocks, mountain.ActiveTerrainChunks, mountain.Forest.VisibleBuildings)
            : (0, 0, 0, 0, 0, 0);
        public Trial? Replay { get; private set; }
        public bool IsAutomated => capture != null || isTestRunner;
        public bool MenuOpen => menu != null && menu.ScreenState != MenuScreen.None;
        public float CompassHeading => view != null ? view.CurrentHeading : (Motor != null ? Motor.Heading : 0f);
        public Snowfield MainSnow => ridge?.Snow;
        public bool EnvCameraOverride { get; set; }
        public Vector3 EnvCamPos { get; set; }
        public Quaternion EnvCamRot { get; set; }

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
        SnowFeedback feedback = new();
        bool resetFeedback;
        ChaseCamera view;
        RunHud hud;
        MenuSystem menu;
        Volume sceneVolume;
        InputActionMap actions;
        Vector3 previous;
        Quaternion previousRotation;
        float jumpWindow, sessionSaveTimer;
        bool snap;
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
            Quality.BindScene(chase, sceneVolume, applyResolution: !IsAutomated);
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
            feedback.Silence();
            actions.Disable();
        }

        public void ApplyAudioSettings()
        {
            if (sound != null && Settings != null)
                sound.SetVolumes(Settings.masterVolume, Settings.windVolume, Settings.skiFoleyVolume,
                    Settings.equipmentVolume, Settings.environmentVolume);
        }

        public void ApplyPerspective(bool firstPerson)
        {
            FirstPerson = firstPerson;
            skier?.SetFirstPerson(firstPerson);
            snap = true;
        }

        public void OpenMainMenu()
        {
            SaveSessionProgress();
            State = Phase.Menu;
            Controls = default;
            jumpWindow = 0f;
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
            Motor.Reset(Settings.lastX, Settings.lastZ, Settings.lastHeading);
            Motor.SetMode((TraversalMode)Mathf.Clamp(Settings.lastTraversalMode, 0, 2));
            mountain?.WarmupStreaming(Motor.Position, Quality != null ? Quality.EffectiveShadowDistance : 225f);
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            ApplyPerspective(Settings.defaultFirstPerson);
            State = Phase.Ready;
        }

        public void ResumePlay()
        {
            menu.Close();
            if (State == Phase.Paused) State = Phase.Skiing;
            jumpWindow = 0f;
            Controls = default;
        }

        public void QuitGame()
        {
            SaveSessionProgress();
            Settings?.Save(IsAutomated);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void SaveSessionProgress()
        {
            if (IsAutomated || Settings == null || Motor == null || StartIndex >= 0) return;
            Settings.hasContinueSession = true;
            Settings.lastSpawnIndex = MountainSpawnIndex;
            Settings.lastX = Motor.Position.x;
            Settings.lastZ = Motor.Position.z;
            Settings.lastHeading = Motor.Heading;
            Settings.lastTraversalMode = (int)Motor.Mode;
            Settings.Save(false);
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

        public void TeleportFreeExplore(float x, float z, float heading = 0f)
        {
            menu?.Close();
            StartIndex = -1;
            ResetFeedback(mountain != ridge);
            if (mountain != ridge)
            {
                mountain?.Root.SetActive(false);
                mountain = ridge;
                mountain.Root.SetActive(true);
                Motor = new SkiMotor(mountain.Snow, Lab.Live);
            }
            Motor.Obstacles = mountain.Obstacles;
            Motor.FreeExplore = true;
            Motor.Reset(x, z, heading);
            mountain.WarmupStreaming(Motor.Position, Quality != null ? Quality.EffectiveShadowDistance : 225f);
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            jumpWindow = 0f;
            Controls = default;
            State = Phase.Ready;
            snap = true;
        }

        void ResetFeedback(bool clearTracks)
        {
            tracks.Break(clearTracks);
            spray.Clear();
            feedback.Silence();
            feedback = new SnowFeedback { drift = feedback.drift };
            resetFeedback = true;
        }

        public void Restart()
        {
            Replay = null;
            Lab.StopRecording();
            if (StartIndex >= 0) practice ??= new Mountain(transform, LabSnow, alpine, visuals);
            var selected = StartIndex < 0 ? ridge : practice;
            ResetFeedback(mountain != selected || StartIndex >= 0);
            if (mountain != selected)
            {
                mountain?.Root.SetActive(false);
                mountain = selected;
                mountain.Root.SetActive(true);
                Motor = new SkiMotor(mountain.Snow, Lab.Live);
            }
            Motor.Obstacles = mountain.Obstacles;
            // Keep scripted smoke/playmode/lab baselines deterministic while allowing WorldQA full 8.2 km FreeExplore!
            Motor.FreeExplore = capture == null || capture.WorldQaMode;

            if (StartIndex < 0)
            {
                var sp = TerrainBlueprint.Spawns[MountainSpawnIndex];
                Motor.Reset(sp.x, sp.z, sp.heading);
                mountain.WarmupStreaming(Motor.Position, Quality != null ? Quality.EffectiveShadowDistance : 225f);
            }
            else
            {
                int z = Practice.Starts[StartIndex].z;
                Motor.Reset(Snowfield.Trail(z), z);
            }
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            RunDistanceMeters = 0f;
            RunVerticalDropMeters = 0f;
            RunElapsedSeconds = 0f;
            runStartY = Motor.Position.y;
            jumpWindow = 0;
            Controls = default;
            State = Phase.Ready;
            snap = true;
        }

        void Update()
        {
            capture?.Tick();

            // When Main Menu, Mountain Selection, Settings, or interactive Pause Menu is open,
            // let MenuSystem handle all input cleanly without driving the skier!
            if (State == Phase.Menu || MenuOpen)
            {
                if (State == Phase.Paused && actions["Pause"].WasPressedThisFrame() && menu.ScreenState == MenuScreen.Pause)
                    ResumePlay();
                return;
            }

            if (actions["Lab"].WasPressedThisFrame()) Lab.Open = !Lab.Open;
            if (actions["Record"].WasPressedThisFrame())
            {
                if (Lab.Recording) Lab.StopRecording();
                else Lab.StartRecording(CourseName);
            }
            if (actions["View"].WasPressedThisFrame()) ApplyPerspective(!FirstPerson);
            if (actions["Diagnostics"].WasPressedThisFrame()) Diagnostics = !Diagnostics;

            var kb = Keys;
            if (!Replay.HasValue && StartIndex < 0 && State != Phase.Paused)
            {
                if (actions["Tour"].WasPressedThisFrame()) ToggleMode(TraversalMode.SkiTouring);
                else if (actions["Walk"].WasPressedThisFrame()) ToggleMode(TraversalMode.OnFoot);
            }
            if (kb != null && !Replay.HasValue)
            {
                if (kb.f5Key.wasPressedThisFrame) Quality?.Cycle(IsAutomated);
                if (kb.hKey.wasPressedThisFrame && Settings != null)
                {
                    Settings.hideHud = !Settings.hideHud;
                    Settings.Save(IsAutomated);
                }
                if (kb.mKey.wasPressedThisFrame && !IsAutomated && StartIndex < 0)
                {
                    State = Phase.Paused;
                    menu.Open(MenuScreen.MountainSelect, MenuScreen.Pause, MountainSpawnIndex);
                    return;
                }
                if (StartIndex < 0 && State != Phase.Paused)
                {
                    if (kb.digit1Key.wasPressedThisFrame) { SelectMountainSpawn(0); return; }
                    else if (kb.digit2Key.wasPressedThisFrame) { SelectMountainSpawn(1); return; }
                    else if (kb.digit3Key.wasPressedThisFrame) { SelectMountainSpawn(2); return; }
                    else if (kb.digit4Key.wasPressedThisFrame) { SelectMountainSpawn(3); return; }
                    else if (kb.digit5Key.wasPressedThisFrame) { SelectMountainSpawn(4); return; }
                    else if (kb.digit6Key.wasPressedThisFrame) { SelectMountainSpawn(5); return; }
                    else if (kb.digit7Key.wasPressedThisFrame) { SelectMountainSpawn(6); return; }
                    else if (kb.digit8Key.wasPressedThisFrame) { SelectMountainSpawn(7); return; }
                    else if (kb.digit9Key.wasPressedThisFrame) { SelectMountainSpawn(8); return; }
                    else if (kb.digit0Key.wasPressedThisFrame) { SelectMountainSpawn(13); return; }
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
            if (actions["Reset"].WasPressedThisFrame())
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
                jumpWindow = 0;
                Controls = default;
                return;
            }
            if (Replay.HasValue) return;
            float steerMult = steeringSensitivity * (Settings != null ? Settings.steeringSensitivity : 1f);
            Drive(new SkiInput {
                Tuck = actions["Tuck"].ReadValue<float>(),
                Turn = Mathf.Clamp(actions["Steer"].ReadValue<float>() * steerMult, -1, 1),
                Brake = actions["Brake"].ReadValue<float>(),
                Technical = Motor.FreeExplore && actions[Settings.swapTrickButtons ? "Grab" : "Technical"].IsPressed(),
                Grab = Motor.FreeExplore && actions[Settings.swapTrickButtons ? "Technical" : "Grab"].IsPressed(),
                Jump = actions["Jump"].WasPressedThisFrame()
            });
        }

        void ToggleMode(TraversalMode mode)
        {
            if (Motor.SetMode(Motor.Mode == mode ? TraversalMode.AlpineSkiing : mode) && State == Phase.Ready)
                State = Phase.Skiing;
        }

        void Drive(SkiInput input)
        {
            if (State == Phase.Ready && (input.Tuck > .1f || Mathf.Abs(input.Turn) > .3f && Motor.Mode != TraversalMode.AlpineSkiing))
                State = Phase.Skiing;
            if (State != Phase.Skiing) return;
            Controls = input;
            if (input.Jump) jumpWindow = .1f;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) feedback.Silence();
            if (!focused && !IsAutomated && State == Phase.Skiing)
            {
                State = Phase.Paused;
                menu.Open(MenuScreen.Pause, MenuScreen.None);
                jumpWindow = 0;
                Controls = default;
            }
        }

        void FixedUpdate()
        {
            if (State != Phase.Skiing) return;
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            var input = Controls;
            input.Jump = jumpWindow > 0 && Motor.Grounded;
            jumpWindow = input.Jump ? 0 : Mathf.Max(0, jumpWindow - Time.fixedDeltaTime);
            if (Replay.HasValue) Controls = input = SkiTrial.Input(Replay.Value, replayTick++);
            Motor.LandingAssist = Settings.assistLandings ? 1 : 0;
            bool grounded = Motor.Grounded;
            Motor.Step(input, Time.fixedDeltaTime);
            feedback.Observe(Motor, grounded);
            Lab.Sample(Motor, input);
            Vector3 p = Motor.Position;
            RunElapsedSeconds += Time.fixedDeltaTime;
            RunDistanceMeters += Vector3.Distance(previous, p);
            RunVerticalDropMeters = Mathf.Max(RunVerticalDropMeters, runStartY - p.y);

            bool openWorldFree = Motor.FreeExplore && StartIndex < 0 && !Replay.HasValue;
            if (!openWorldFree)
            {
                if (!Replay.HasValue && p.z >= Snowfield.Finish) State = Phase.Finish;
                else if (Mathf.Abs(p.x) >= Snowfield.HalfWidth - 8 || Motor.LastObstacleContact.Hit || mountain.HitTree(previous, p))
                {
                    Motor.Stop();
                    State = Phase.Collision;
                }
            }
            else
            {
                sessionSaveTimer += Time.fixedDeltaTime;
                if (sessionSaveTimer > 6f) { sessionSaveTimer = 0f; SaveSessionProgress(); }

                bool outOfWorld = p.x < mountain.Snow.MinX + 14 || p.x > mountain.Snow.MaxX - 14
                    || p.z < mountain.Snow.MinZ + 14 || p.z > mountain.Snow.MaxZ - 14;
                if (outOfWorld)
                {
                    Motor.Stop();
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
        }

        void LateUpdate()
        {
            Perf?.Sample();
            bool allowAdaptive = !IsAutomated || (capture != null && capture.BenchMode);
            Quality?.TickAdaptive(Perf, Time.unscaledDeltaTime, allowAdaptive);

            float lodBias = Quality != null ? Quality.LodBias : 1f;
            float shadowDist = Quality != null ? Quality.EffectiveShadowDistance : 225f;
            bool lod1Shadows = Quality == null || Quality.EffectiveLod1Shadows;
            float atmosEff = Quality != null ? Quality.EffectiveAtmos * Quality.EffectiveParticles : 1f;

            if (State == Phase.Menu)
            {
                feedback.Silence();
                feedback.Sample(Motor, mountain, visuals, Motor.Position, Time.deltaTime, resetFeedback);
                sound.Drive(Motor, false, feedback, chase.transform);
                view.FollowMenu(mountain.Snow, Time.unscaledTime);
                mountain?.UpdateStreaming(chase.transform.position, shadowDist);
                atmosphere?.Update(chase, 2f, atmosEff, feedback.wind);
                mountain?.RenderForest(chase, lodBias, shadowDist, lod1Shadows);
                return;
            }

            float t = State == Phase.Skiing ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
            Vector3 p = Vector3.Lerp(previous, Motor.Position, t);
            Quaternion rot = Quaternion.Slerp(previousRotation, Motor.Rotation, t);
            mountain?.UpdateStreaming(EnvCameraOverride ? EnvCamPos : p, shadowDist);
            bool active = State == Phase.Skiing;
            feedback.Sample(Motor, mountain, visuals, p, Time.deltaTime, resetFeedback);
            resetFeedback = false;
            skier.Pose(p, rot, Motor, mountain.Snow, snap ? 1f : Time.deltaTime, feedback);
            if (State != Phase.Paused && State != Phase.Finish)
            {
                spray.Update(Motor, skier, mountain.Snow, feedback, Quality.EffectiveParticles, Time.deltaTime);
                tracks.Trace(skier, Motor, mountain.Snow, feedback);
            }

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
                view.Follow(p, Motor, mountain.Snow, skier, FirstPerson, Time.deltaTime, snap,
                    delta, drag || stick != Vector2.zero, MenuOpen ? 0f : actions["Zoom"].ReadValue<float>(),
                    Settings, sceneVolume, feedback);
            }

            sound.Drive(Motor, active || State == Phase.Collision, feedback, chase.transform);
            if ((active || State == Phase.Collision && feedback.hit.Hit) && !IsAutomated && Application.isFocused)
                feedback.Vibrate(Settings.vibration, Time.deltaTime);
            else feedback.Silence();
            feedback.Consume();
            atmosphere?.Update(chase, Motor.Speed, atmosEff, feedback.wind);
            mountain?.RenderForest(chase, lodBias, shadowDist, lod1Shadows);
            snap = false;
        }

        void OnGUI()
        {
            hud?.Draw(this);
            menu?.Draw(this);
        }

        void OnDestroy()
        {
            SaveSessionProgress();
            Perf?.Dispose();
            feedback.Silence();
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
