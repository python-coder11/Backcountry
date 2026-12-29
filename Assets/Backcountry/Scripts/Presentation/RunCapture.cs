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
        public string Folder { get; }
        public Keyboard Keys { get; } = InputSystem.AddDevice<Keyboard>();
        public Mouse Pointer { get; } = InputSystem.AddDevice<Mouse>();
        public Gamepad Pad { get; } = InputSystem.AddDevice<Gamepad>();
        int frame;
        bool landed;
        readonly bool film = Array.IndexOf(Environment.GetCommandLineArgs(), "-movementFilm") >= 0;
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
            Folder = folder;
            Directory.CreateDirectory(folder);
            Application.runInBackground = true;
            // Keep the virtual replay devices enabled if the player loses focus during capture.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-backcountryProfile") >= 0)
                times = new double[1800];
            else
            {
                ScenicMode = Array.IndexOf(args, "-backcountryScenic") >= 0;
                envQaMode = Array.IndexOf(args, "-backcountryEnvQA") >= 0;
                Time.captureFramerate = 30;
            }
        }

        public bool ScenicMode { get; }
        readonly bool envQaMode;
        readonly double[] times;
        double previousTime;

        void PlaceEnvCamera(Vector3 pos, Vector3 lookTarget)
        {
            run.EnvCameraOverride = true;
            run.EnvCamPos = pos;
            run.EnvCamRot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
        }

        void EnvQaTour()
        {
            // Dedicated v0.5 Environmental Test Area QA tour:
            // compares Candidate A vs Candidate B tree snow, underside & 1st-person close-ups,
            // 360-degree front/rear/side views of all 5 watertight rock archetypes, and glade views.
            int step = frame - 14;
            if (step < 0) return;
            var snow = run.MainSnow;
            float H(float x, float z) => snow.Height(x, z);

            switch (step)
            {
                case 1:
                    run.EnterFreeSki(5); // Valley Base near Env Test Area
                    run.EnableEnvTestArea();
                    if (run.Settings != null) run.Settings.hideHud = true;
                    break;

                // 1. Side-by-side Candidate A (x=-22) vs Candidate B (x=-12) + SpruceBroad/Pine/Sapling
                case 6:
                    PlaceEnvCamera(new Vector3(-11f, H(-11f, 1286f) + 6.5f, 1286f),
                                   new Vector3(-8f, H(-8f, 1315f) + 6.5f, 1315f));
                    break;
                case 12: Check("env-01-trees-candA-vs-candB", true); break;

                // 2. Close-up first-person beside Candidate A (pure 3D feathered shader snow)
                case 15:
                    PlaceEnvCamera(new Vector3(-22f, H(-22f, 1308.5f) + 2.8f, 1308.5f),
                                   new Vector3(-22f, H(-22f, 1315f) + 4.4f, 1315f));
                    break;
                case 20: Check("env-02-tree-candA-closeup", true); break;

                // 3. Close-up first-person beside Candidate B (feathered needle snow + organic tufts)
                case 23:
                    PlaceEnvCamera(new Vector3(-12f, H(-12f, 1308.5f) + 2.8f, 1308.5f),
                                   new Vector3(-12f, H(-12f, 1315f) + 4.4f, 1315f));
                    break;
                case 28: Check("env-03-tree-candB-closeup", true); break;

                // 4. Directly underneath Candidate B SpruceTall looking straight UP into branches!
                case 31:
                    PlaceEnvCamera(new Vector3(-11.1f, H(-11.1f, 1313.3f) + 1.55f, 1313.3f),
                                   new Vector3(-12.0f, H(-12.0f, 1315.0f) + 7.2f, 1315.0f));
                    break;
                case 36: Check("env-04-tree-underside-lookup", true); break;

                // 5. All 5 watertight rock archetypes + FallenLog — FRONT view (from south)
                case 39:
                    PlaceEnvCamera(new Vector3(0f, H(0f, 1323f) + 5.8f, 1323f),
                                   new Vector3(1f, H(1f, 1345f) + 2.4f, 1345f));
                    break;
                case 44: Check("env-05-rocks-gallery-front", true); break;

                // 6. All 5 watertight rock archetypes — OPPOSITE 180-DEGREE REAR view (from north!)
                case 47:
                    PlaceEnvCamera(new Vector3(0f, H(0f, 1368f) + 5.8f, 1368f),
                                   new Vector3(1f, H(1f, 1345f) + 2.4f, 1345f));
                    break;
                case 52: Check("env-06-rocks-gallery-rear", true); break;

                // 7. Close-up oblique side view of AlpineOutcrop & AlpineCrag (360 solidarity + triplanar rock)
                case 55:
                    PlaceEnvCamera(new Vector3(17f, H(17f, 1356f) + 3.8f, 1356f),
                                   new Vector3(17f, H(17f, 1345f) + 2.2f, 1345f));
                    break;
                case 60: Check("env-07-rock-outcrop-closeup-side", true); break;

                // 8. Close-up of AlpineBoulderA, BoulderB, BoulderC & FallenLog
                case 63:
                    PlaceEnvCamera(new Vector3(-12f, H(-12f, 1335f) + 2.4f, 1335f),
                                   new Vector3(-12f, H(-12f, 1345f) + 0.9f, 1345f));
                    break;
                case 68: Check("env-08-rock-boulders-closeup", true); break;

                // 9. First-person close-range skiing in Spruce Glades
                case 72:
                    run.EnvCameraOverride = false;
                    run.EnterFreeSki(3);
                    run.ApplyPerspective(true);
                    break;
                case 96: Check("env-09-glades-fp-close", run.FirstPerson); break;

                // 10. Timberline Cut mid-distance forest & rock integration (matches baseline scenic-02!)
                case 100:
                    run.SelectMountainSpawn(2);
                    run.ApplyPerspective(false);
                    break;
                case 118: Check("env-10-timberline-forest-distance", true); break;

                case 120:
                    run.EnterFreeSki(5);
                    PlaceEnvCamera(new Vector3(-8.6f, H(-12f, 1315f) + 5.2f, 1317.4f),
                                   new Vector3(-11.3f, H(-12f, 1315f) + 3.9f, 1315.9f));
                    break;
                case 126: Check("env-11-sunlit-boughs", run.EnvCameraOverride); break;

                case 134:
                    Debug.Log(failed ? "ENVQA FAILED" : "ENVQA PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }

            if (step >= 76 && step < 96)
            {
                var keys = new KeyboardState();
                keys.Set(Key.W, true);
                InputSystem.QueueStateEvent(Keys, keys);
            }
            else if (step >= 104 && step < 118)
            {
                var keys = new KeyboardState();
                keys.Set(Key.W, true);
                InputSystem.QueueStateEvent(Keys, keys);
            }
        }

        void ScenicTour()
        {
            // Autonomous v0.4 visual QA tour covering Main Menu, Mountain Selection, Settings,
            // First-Person primary skiing (Summit, Carve, Glades, Look-Down at boots/skis),
            // Pause Menu, West Bowl, Timberline Cut, Touring & Bootpacking!
            int step = frame - 16;
            if (step < 0) return;
            var keys = new KeyboardState();
            var mouse = new MouseState();

            switch (step)
            {
                // 1. Live Cinematic Main Menu, Mountain Select & Settings UI QA!
                case 2: run.OpenMainMenu(); break;
                case 14: Check("v04-01-mainmenu", run.State == SkiRun.Phase.Menu); break;

                case 18: run.OpenMenuScreen(MenuScreen.MountainSelect); break;
                case 26: Check("v04-02-mountain-select", run.MenuOpen); break;

                case 30: run.OpenMenuScreen(MenuScreen.Settings); break;
                case 38: Check("v04-03-settings", run.MenuOpen); break;

                // 2. Drop directly into First-Person Primary Gameplay at Juniper Summit!
                case 42: run.EnterFreeSki(0); break;
                case 54: Check("v04-04-fp-summit", run.FirstPerson); break;

                // 3. First-Person high-speed carving (banking, skis on edge, gloves/poles & spray!)
                case 150: Check("v04-05-fp-carve", run.FirstPerson && run.Motor.Speed > 6f); break;

                // 4. First-Person free-look down at physical legs, boots in bindings, gloves & skis!
                case 172: Check("v04-06-fp-lookdown", run.FirstPerson); break;

                // 5. First-Person tree skiing in Spruce Glades (beside conifers, shrubs & fallen logs!)
                case 178: run.EnterFreeSki(3); break;
                case 206: Check("v04-07-fp-glades", run.FirstPerson); break;

                // Exercise the input path and let the menu repaint before checking it.
                case 210: case 219: keys.Set(Key.Escape, true); break;
                case 218: Check("v04-08-pause-menu", run.State == SkiRun.Phase.Paused && run.MenuOpen); break;
                case 221: failed |= run.State != SkiRun.Phase.Skiing || run.MenuOpen; break;

                // 7. Classic 3rd-person alpine zones & traversal regression QA
                case 222: run.EnterFreeSki(1); run.ApplyPerspective(false); break; // West Cirque Bowl
                case 244: Check("scenic-01-west-bowl", true); break;

                case 248: run.SelectMountainSpawn(2); break; // Timberline Cut
                case 264: Check("scenic-02-timberline", true); break;

                case 268: run.SelectMountainSpawn(5); break; // Valley Base -> Touring & Bootpack!
                case 274: keys.Set(Key.B, true); break;
                case 296: Check("scenic-05-touring", run.Motor.Mode == TraversalMode.SkiTouring); break;

                case 300: keys.Set(Key.E, true); break;
                case 324: Check("scenic-06-bootpack", run.Motor.Mode == TraversalMode.OnFoot); break;

                // Unobstructed skier inspection through a carve, jump and orbit.
                case 330: run.EnterFreeSki(0); run.Motor.FreeExplore = true; run.ApplyPerspective(true); keys.Set(Key.H, true); break;
                case 488: Check("skier-carve", (film || run.FirstPerson) && run.Motor.Speed > 10f); break;
                case 504: Check("skier-air", !run.Motor.Grounded); break;
                case 548: failed |= !landed; break;
                case 544: run.ApplyPerspective(false); break;
                case 563: Check("skier-chase", !run.FirstPerson && run.State == SkiRun.Phase.Skiing); break;
                case 577: Check("skier-side", run.State == SkiRun.Phase.Skiing); break;
                case 588: Check("skier-front", !run.FirstPerson && run.State == SkiRun.Phase.Skiing); break;

                case 598:
                    Debug.Log(failed ? "SCENIC FAILED" : "SCENIC PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }

            if (step >= 58 && step < 152) { keys.Set(Key.W, true); keys.Set(Key.D, step > 128); }
            if (step >= 154 && step < 174)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                mouse.delta = new Vector2(0f, -20f); // Pitch down cleanly to inspect boots/skis!
            }
            if (step >= 182 && step < 206) { keys.Set(Key.W, true); keys.Set(Key.A, step > 196); }
            if (step >= 226 && step < 244) { keys.Set(Key.W, true); keys.Set(Key.D, step > 234); }
            if (step >= 252 && step < 264) keys.Set(Key.W, true);
            if (step >= 278 && step < 296) keys.Set(Key.W, true);
            if (step >= 304 && step < 324) keys.Set(Key.W, true);

            // Air time varies with preload and the grade below the lip.
            if (!landed && step > 504 && step <= 548 && run.Motor.Grounded)
            {
                landed = true;
                bool cleanSwitch = run.Motor.Switch && !run.Motor.Crash && run.Motor.Speed > 10;
                Check("skier-landing", run.State == SkiRun.Phase.Skiing && (!film || cleanSwitch));
            }
            if (film && step >= 420)
            {
                if (step == 420) run.ApplyPerspective(false);
                if (step >= 478 && step < 510) keys.Set(Key.LeftShift, true);
                if (step >= 496 && step < 510)
                {
                    keys.Set(Key.Q, true);
                    keys.Set(Key.D, true);
                }
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"ski-{step:D3}.png"));
            }
            if (step >= 338 && step < 565) keys.Set(Key.W, true);
            if (!film && step >= 479 && step < 490) keys.Set(Key.A, true);
            if (step == 495) keys.Set(Key.Space, true);
            if ((!film && step >= 516 && step < 532) || (step >= 549 && step < 564)) keys.Set(Key.D, true);
            if (step >= 545)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                if (step < 553) mouse.scroll = new Vector2(0, 16);
                if (step >= 565 && step < 584) mouse.delta = new Vector2(33, 4);
            }

            InputSystem.QueueStateEvent(Keys, keys);
            InputSystem.QueueStateEvent(Pointer, mouse);
        }

        void Profile()
        {
            var pad = new GamepadState { rightTrigger = .85f };
            if (frame == 1080) pad = pad.WithButton(GamepadButton.RightStick);
            InputSystem.QueueStateEvent(Pad,pad);
            double now = Time.realtimeSinceStartupAsDouble;
            if (frame > 180)
            {
                times[frame - 181] = (now - previousTime) * 1000;
                failed |= run.State != SkiRun.Phase.Skiing;
            }
            previousTime = now;
            if (frame != times.Length + 180) return;
            for (int i = 0; i < times.Length; i += 900)
            {
                Array.Sort(times,i,900);
                double sum = 0;
                int slow = 0;
                for (int j = i; j < i+900; j++)
                {
                    sum += times[j];
                    if (times[j] > 20) slow++;
                }
                Debug.Log($"PROFILE {(i == 0 ? "chase" : "first")} {900000/sum:F2} fps, p50 {times[i+449]:F2} ms, p95 {times[i+854]:F2} ms, p99 {times[i+890]:F2} ms, max {times[i+899]:F2} ms, over 20 ms {slow}/900");
            }
            failed |= !run.FirstPerson;
            Debug.Log(failed ? "PROFILE FAILED" : "PROFILE COMPLETE");
            Application.Quit(failed ? 1 : 0);
        }

        void Check(string name, bool condition)
        {
            Debug.Log($"Capture {name}: {condition}, {run.State}, {run.Motor.Position}, {run.Motor.Speed:F2} m/s");
            failed |= !condition;
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,name+".png"));
        }

        public void Tick()
        {
            frame++;
            if (times != null)
            {
                Profile();
                return;
            }
            if (ScenicMode)
            {
                ScenicTour();
                return;
            }
            if (envQaMode)
            {
                EnvQaTour();
                return;
            }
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
            keys.Set(Key.UpArrow, next > 380 && next < 685);
            keys.Set(Key.F2, next == 790 || next == 815);
            keys.Set(Key.F3, next == 704);
            keys.Set(Key.RightBracket, next == 896);
            keys.Set(Key.R, next == 370 || next == 894);
            var pad = new GamepadState();
            if (next == 690) pad = pad.WithButton(GamepadButton.West);
            if (next == 693 || next == 696 || next == 699) pad = pad.WithButton(GamepadButton.DpadRight);
            if (next == 702 || next == 785) pad = pad.WithButton(GamepadButton.RightStick);
            if (next >= 710 && next < 784)
            {
                pad.rightTrigger = .65f;
                pad.leftStick = new Vector2(.4f,0);
            }
            if (next == 787) pad = pad.WithButton(GamepadButton.North);
            InputSystem.QueueStateEvent(Pad,pad);
            InputSystem.QueueStateEvent(Keys,keys);

            var mouse = new MouseState();
            if (next >= 342 && next < 362)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                mouse.delta = new Vector2(19,-1);
                mouse.scroll = next == 342 ? new Vector2(0,70) : Vector2.zero;
            }
            if (next == 794 || next == 797 || next == 800 || next == 802 || next == 805 || next == 812)
            {
                mouse = mouse.WithButton(MouseButton.Left);
                mouse.position = next switch {
                    794 => new Vector2(923,419), 797 => new Vector2(1145,545),
                    800 => new Vector2(1107,419), 802 => new Vector2(1210,293), 805 => new Vector2(1140,252),
                    _ => new Vector2(946,252)
                };
            }
            InputSystem.QueueStateEvent(Pointer,mouse);
            var m = run.Motor;
            switch (step)
            {
                case 6: Check("01-summit",run.State == SkiRun.Phase.Ready); break;
                case 175: Check("02-carve",m.Edge > .9f && m.Speed > 10); break;
                case 195:
                    Check("10-release",run.GetComponentInChildren<ParticleSystem>().particleCount > 0 &&
                        run.GetComponent<AudioSource>().isPlaying);
                    break;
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
                case 683: Time.timeScale = 1; break;
                case 780:
                    Check("07-ice",run.FirstPerson && run.Diagnostics && m.Surface == Surface.Ice &&
                        run.Controls.Tuck > .6f && run.Controls.Tuck < .7f && m.Edge > .1f);
                    break;
                case 810:
                    Check("08-lab",run.Lab.Open && run.Lab.Results != null &&
                        Mathf.Abs(run.Lab.Results[0].lateral - run.Lab.Results[1].lateral) > 1);
                    break;
                case 821:
                    failed |= run.Replay != Trial.LinkedTurns || !run.Lab.Recording;
                    Time.timeScale = 5;
                    break;
                case 886:
                    failed |= run.Replay.HasValue || run.Lab.Recording || run.State != SkiRun.Phase.Paused;
                    Time.timeScale = 1;
                    break;
                case 910:
                    Check("09-powder",!run.FirstPerson && m.Surface == Surface.Powder && run.StartIndex == 2);
                    break;
                case 920:
                    Debug.Log(failed ? "SMOKE FAILED" : "SMOKE PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }
        }
    }
}
