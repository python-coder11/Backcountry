using UnityEngine;
using UnityEngine.InputSystem;

namespace Backcountry
{
    public sealed class SkiRun : MonoBehaviour
    {
        public SkiTuning tuning;
        public Camera chase;
        public Material alpine;
        public InputActionAsset bindings;
        [Range(.2f, 2)] public float steeringSensitivity = 1;
        [Range(.01f, 1)] public float mouseSensitivity = .21f;
        [Range(30, 240)] public float stickDegreesPerSecond = 130;
        public enum Phase { Ready, Skiing, Paused, Collision, Finish }
        public Phase State { get; private set; }
        public SkiMotor Motor { get; private set; }
        public SkiInput Controls { get; private set; }
        public bool Diagnostics { get; private set; }
        public bool FirstPerson { get; private set; }
        public int StartIndex { get; private set; } = -1;
        public string CourseName => StartIndex < 0 ? "Juniper Ridge" : Practice.Starts[StartIndex].name;
        public PhysicsLab Lab { get; private set; }
        public Trial? Replay { get; private set; }
        int replayTick;
        Snowfield labSnow;
        public Snowfield LabSnow => labSnow ??= new Snowfield(true);
        Mountain ridge, practice, mountain;
        SkierView skier;
        SkiTracks tracks;
        SnowSpray spray;
        SkiSound sound;
        ChaseCamera view;
        RunHud hud;
        InputActionMap actions;
        Vector3 previous;
        Quaternion previousRotation;
        float jumpWindow;
        bool snap;
        RunCapture capture;
        internal Mouse Pointer => capture?.Pointer ?? Mouse.current;
        internal Keyboard Keys => capture?.Keys ?? Keyboard.current;

        void Awake()
        {
            Application.targetFrameRate = 60;
            ridge = new Mountain(transform,new Snowfield(),alpine);
            skier = new SkierView(transform,alpine);
            tracks = new SkiTracks(transform,alpine);
            view = new ChaseCamera(chase);
            spray = new SnowSpray(transform,alpine);
            if (!chase.TryGetComponent<AudioListener>(out _)) chase.gameObject.AddComponent<AudioListener>();
            sound = gameObject.AddComponent<SkiSound>();
            hud = new RunHud();
            capture = RunCapture.FromArguments(this);
            Lab = new PhysicsLab(tuning, System.IO.Path.Combine(capture?.Folder ?? Application.persistentDataPath, "PhysicsLab"));
            actions = bindings.FindActionMap("Ski", true).Clone();
            if (capture != null) actions.devices = new InputDevice[] { capture.Keys, capture.Pointer, capture.Pad };
            Restart();
        }

        void OnEnable() => actions.Enable();
        void OnDisable() => actions.Disable();

        public void Watch(Trial trial)
        {
            StartIndex = System.Array.FindIndex(Practice.Starts, start => start.z == SkiTrial.Start(trial));
            Restart();
            Replay = trial;
            replayTick = 0;
            State = Phase.Skiing;
            Lab.StartRecording(trial.ToString());
        }

        public void Restart()
        {
            Replay = null;
            Lab.StopRecording();
            if (StartIndex >= 0) practice ??= new Mountain(transform,LabSnow,alpine);
            var selected = StartIndex < 0 ? ridge : practice;
            if (mountain != selected)
            {
                mountain?.Root.SetActive(false);
                mountain = selected;
                mountain.Root.SetActive(true);
                Motor = new SkiMotor(mountain.Snow, Lab.Live);
            }
            int z = StartIndex < 0 ? 0 : Practice.Starts[StartIndex].z;
            Motor.Reset(Snowfield.Trail(z),z);
            tracks.Clear();
            spray.Clear();
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            jumpWindow = 0;
            Controls = default;
            State = Phase.Ready;
            snap = true;
        }

        void Update()
        {
            capture?.Tick();
            if (actions["Lab"].WasPressedThisFrame()) Lab.Open = !Lab.Open;
            if (actions["Record"].WasPressedThisFrame())
            {
                if (Lab.Recording) Lab.StopRecording();
                else Lab.StartRecording(CourseName);
            }
            if (actions["View"].WasPressedThisFrame())
            {
                FirstPerson = !FirstPerson;
                skier.SetFirstPerson(FirstPerson);
                snap = true;
            }
            if (actions["Diagnostics"].WasPressedThisFrame()) Diagnostics = !Diagnostics;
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
                if (State == Phase.Skiing) State = Phase.Paused;
                else if (State == Phase.Paused) State = Phase.Skiing;
                jumpWindow = 0;
                Controls = default;
                return;
            }
            if (Replay.HasValue) return;
            Drive(new SkiInput {
                Tuck = actions["Tuck"].ReadValue<float>(),
                Turn = Mathf.Clamp(actions["Steer"].ReadValue<float>() * steeringSensitivity, -1, 1),
                Brake = actions["Brake"].ReadValue<float>(),
                Jump = actions["Jump"].WasPressedThisFrame()
            });
        }

        void Drive(SkiInput input)
        {
            if (State == Phase.Ready && input.Tuck > .1f) State = Phase.Skiing;
            if (State != Phase.Skiing) return;
            Controls = input;
            if (input.Jump) jumpWindow = .1f;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && capture == null && State == Phase.Skiing)
            {
                State = Phase.Paused;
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
            jumpWindow = input.Jump ? 0 : Mathf.Max(0,jumpWindow-Time.fixedDeltaTime);
            if (Replay.HasValue) Controls = input = SkiTrial.Input(Replay.Value, replayTick++);
            Motor.Step(input,Time.fixedDeltaTime);
            Lab.Sample(Motor, input);
            Vector3 p = Motor.Position;
            if (!Replay.HasValue && p.z >= Snowfield.Finish) State = Phase.Finish;
            else if (Mathf.Abs(p.x) >= Snowfield.HalfWidth - 8 || mountain.HitTree(previous,p))
            {
                Motor.Stop();
                State = Phase.Collision;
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
            float t = State == Phase.Skiing ? (Time.time-Time.fixedTime)/Time.fixedDeltaTime : 1;
            Vector3 p = Vector3.Lerp(previous,Motor.Position,t);
            Quaternion rot = Quaternion.Slerp(previousRotation,Motor.Rotation,t);
            sound.Drive(Motor, State == Phase.Skiing);
            if (State == Phase.Skiing) spray.Update(Motor,p,Time.deltaTime);
            tracks.Trace(p,rot,Motor,mountain.Snow);
            skier.Pose(p,rot,Motor,snap ? 1 : Time.deltaTime);
            bool drag = actions["Drag"].IsPressed();
            Vector2 stick = actions["Look"].ReadValue<Vector2>();
            Vector2 delta = stick * (stickDegreesPerSecond * Time.deltaTime);
            if (drag) delta += actions["Pointer"].ReadValue<Vector2>() * mouseSensitivity;
            view.Follow(p,Motor,mountain.Snow,FirstPerson,Time.deltaTime,snap,
                delta,drag || stick != Vector2.zero,actions["Zoom"].ReadValue<float>());
            snap = false;
        }

        void OnGUI() => hud?.Draw(this);

        void OnDestroy()
        {
            spray?.Dispose();
            Lab?.Dispose();
            actions?.Dispose();
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
                Destroy(filter.sharedMesh);
        }
    }
}
