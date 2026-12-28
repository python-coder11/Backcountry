using UnityEngine;
using UnityEngine.InputSystem;

namespace Backcountry
{
    public sealed class SkiRun : MonoBehaviour
    {
        public SkiTuning tuning;
        public Camera chase;
        public Material alpine;
        public enum Phase { Ready, Skiing, Paused, Collision, Finish }
        public Phase State { get; private set; }
        public SkiMotor Motor { get; private set; }
        public SkiInput Controls { get; private set; }
        Mountain mountain;
        SkierView skier;
        SkiTracks tracks;
        ChaseCamera view;
        RunHud hud;
        Vector3 previous;
        Quaternion previousRotation;
        float jumpWindow;
        bool snap;
        RunCapture capture;

        void Awake()
        {
            Application.targetFrameRate = 60;
            var field = new Snowfield();
            Motor = new SkiMotor(field, tuning);
            mountain = new Mountain(transform,field,alpine);
            skier = new SkierView(transform,alpine);
            tracks = new SkiTracks(transform,alpine,field);
            view = new ChaseCamera(chase,field);
            hud = new RunHud();
            capture = RunCapture.FromArguments(this);
            Restart();
        }

        public void Restart()
        {
            Motor.Reset(0,0);
            tracks.Clear();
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
            var k = capture?.Keys ?? Keyboard.current;
            if (k == null) return;
            if (k.rKey.wasPressedThisFrame)
            {
                Restart();
                return;
            }
            if (k.escapeKey.wasPressedThisFrame)
            {
                if (State == Phase.Skiing) State = Phase.Paused;
                else if (State == Phase.Paused) State = Phase.Skiing;
                return;
            }
            Drive(new SkiInput {
                Tuck = k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0,
                Turn = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0)
                    - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0),
                Brake = k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0,
                Jump = k.spaceKey.wasPressedThisFrame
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
            if (!focused && capture == null && State == Phase.Skiing) State = Phase.Paused;
        }

        void FixedUpdate()
        {
            if (State != Phase.Skiing) return;
            previous = Motor.Position;
            previousRotation = Motor.Rotation;
            var input = Controls;
            input.Jump = jumpWindow > 0 && Motor.Grounded;
            jumpWindow = input.Jump ? 0 : Mathf.Max(0,jumpWindow-Time.fixedDeltaTime);
            Motor.Step(input,Time.fixedDeltaTime);
            Vector3 p = Motor.Position;
            if (p.z >= Snowfield.Finish) State = Phase.Finish;
            else if (Mathf.Abs(p.x) >= Snowfield.HalfWidth - 8 || mountain.HitTree(p))
                State = Phase.Collision;
        }

        void LateUpdate()
        {
            float t = State == Phase.Skiing ? (Time.time-Time.fixedTime)/Time.fixedDeltaTime : 1;
            Vector3 p = Vector3.Lerp(previous,Motor.Position,t);
            Quaternion rot = Quaternion.Slerp(previousRotation,Motor.Rotation,t);
            tracks.Trace(p,rot,Motor.Grounded);
            skier.Pose(p,rot,Motor,snap ? 1 : Time.deltaTime);
            view.Follow(p,Motor.Heading,Motor.Speed,Time.deltaTime,snap,capture?.Pointer ?? Mouse.current);
            snap = false;
        }

        void OnGUI() => hud?.Draw(this);

        void OnDestroy()
        {
            foreach (var filter in GetComponentsInChildren<MeshFilter>())
                Destroy(filter.sharedMesh);
        }
    }
}
