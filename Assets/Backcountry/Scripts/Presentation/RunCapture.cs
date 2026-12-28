using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Backcountry
{
    // A reproducible player smoke test. Only active with an explicit capture destination.
    sealed class RunCapture
    {
        readonly SkiRun run;
        readonly string folder;
        public Keyboard Keys { get; } = InputSystem.AddDevice<Keyboard>();
        public Mouse Pointer { get; } = InputSystem.AddDevice<Mouse>();
        int frame;
        bool failed;

        public static RunCapture FromArguments(SkiRun run)
        {
            if (Application.isEditor) return null;
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args,"-backcountryCapture");
            return index >= 0 && index + 1 < args.Length ? new RunCapture(run,args[index+1]) : null;
        }

        RunCapture(SkiRun run, string folder)
        {
            this.run = run;
            this.folder = folder;
            Directory.CreateDirectory(folder);
            Application.runInBackground = true;
            Time.captureFramerate = 30;
        }

        void Check(string name, bool condition)
        {
            Debug.Log($"Capture {name}: {condition}, {run.State}, {run.Motor.Position}, {run.Motor.Speed:F2} m/s");
            failed |= !condition;
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,name+".png"));
        }

        public void Tick()
        {
            frame++;
            if (frame < 60) return;
            int step = frame - 60;
            // Queue on isolated virtual devices for the next input update, through the same
            // keyboard and camera bindings used in interactive play.
            int next = step + 1;
            var keys = new KeyboardState();
            keys.Set(Key.W, next >= 10 && next < 225);
            keys.Set(Key.D, next >= 160 && next < 176);
            keys.Set(Key.A, next >= 176 && next < 192);
            keys.Set(Key.Space, next == 208);
            keys.Set(Key.S, next >= 252 && next < 340);
            keys.Set(Key.Escape, next == 340 || next == 365);
            keys.Set(Key.R, next == 370);
            keys.Set(Key.UpArrow, next > 380);
            InputSystem.QueueStateEvent(Keys,keys);

            var mouse = new MouseState();
            if (next >= 342 && next < 362)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                mouse.delta = new Vector2(19,-1);
                mouse.scroll = next == 342 ? new Vector2(0,70) : Vector2.zero;
            }
            InputSystem.QueueStateEvent(Pointer,mouse);
            var m = run.Motor;
            switch (step)
            {
                case 6: Check("01-summit",run.State == SkiRun.Phase.Ready); break;
                case 175: Check("02-carve",m.Edge > .9f && m.Speed > 10); break;
                case 221: Check("03-jump",!m.Grounded); break;
                case 335: Check("04-stop",m.Grounded && m.Speed < .01f); break;
                case 361:
                    var offset = run.chase.transform.position - m.Position - Vector3.up * 1.05f;
                    Check("05-orbit",run.State == SkiRun.Phase.Paused &&
                        Mathf.Abs(offset.x) > 3 && offset.magnitude < 5);
                    break;
                case 369: failed |= run.State != SkiRun.Phase.Skiing; break;
                case 380:
                    failed |= run.State != SkiRun.Phase.Ready;
                    Time.timeScale = 8;
                    break;
                case 680:
                    Check("06-finish",run.State == SkiRun.Phase.Finish);
                    break;
                case 690:
                    Debug.Log(failed ? "SMOKE FAILED" : "SMOKE PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }
        }
    }
}
