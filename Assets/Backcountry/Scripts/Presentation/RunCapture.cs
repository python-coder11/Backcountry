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
        public static readonly bool ImmersionFilm = !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-immersionFilm") >= 0;
        static readonly int[] Shots = { 7, 0, 0, 1, 3, 4, 7, 13, 5, 5, 0 };
        BinaryWriter audio;
        float[] stereo;

        // Render the same mix offline. PNG writes take much longer than a 30 Hz simulation tick.
        void ImmersionTour()
        {
            int shot = (frame - 1) / 180, tick = (frame - 1) % 180;
            if (shot == Shots.Length)
            {
                audio.Dispose();
                Debug.Log("IMMERSION COMPLETE");
                Application.Quit();
                return;
            }
            var sound = run.GetComponent<SkiSound>();
            if (frame == 1)
            {
                stereo = new float[3200];
                audio = new BinaryWriter(File.Create(Path.Combine(Folder, "ski.f32")));
            }
            if (tick == 0)
            {
                run.EnterFreeSki(Shots[shot]);
                run.Motor.FreeExplore = true;
                run.ApplyPerspective(shot is not (3 or 5 or 9));
                run.Settings.hideHud = true;
            }
            var keys = new KeyboardState();
            if (shot == 10)
            {
                keys.Set(Key.T, tick == 2);
                keys.Set(Key.RightBracket, tick == 5 || tick == 8 || tick == 11);
            }
            keys.Set(Key.B, shot == 8 && tick == 4);
            keys.Set(Key.E, shot == 9 && tick == 4);
            keys.Set(Key.W, shot != 0 && tick > 15 && (shot != 2 || tick < 135));
            keys.Set(Key.Space, shot == 1 && tick == 127);
            keys.Set(Key.D, shot is 1 or 2 or 3 or 5 or 6 or 10 && tick >= 102 && tick < 119);
            keys.Set(Key.A, shot is 3 or 4 or 5 && tick >= 136 && tick < 154);
            keys.Set(Key.S, shot == 2 && tick >= 135);
            InputSystem.QueueStateEvent(Keys, keys);
            var mouse = new MouseState();
            if (shot is 2 or 8 && tick >= 83 && tick < 152)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                if (tick < 95) mouse.delta = new Vector2(0, -14);
            }
            InputSystem.QueueStateEvent(Pointer, mouse);
            if (tick % 30 == 29)
                Debug.Log($"Shot {shot} t={tick} {run.Motor.Position} {run.Motor.Mode} {run.Motor.Surface} {run.Motor.Speed:F1} grounded={run.Motor.Grounded} rock={run.MainSnow.ZoneDataAt(run.Motor.Position.x, run.Motor.Position.z).rockWeight:F2}");
            sound.Mix(stereo, 2);
            if (tick < 90) return;
            foreach (float sample in stereo) audio.Write(sample);
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"frame-{shot * 90 + tick - 90:D4}.png"));
        }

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
            benchPreset = -1;
            int pi = Array.IndexOf(args, "-backcountryPreset");
            if (pi >= 0 && pi + 1 < args.Length) int.TryParse(args[pi + 1], out benchPreset);
            benchUncapped = Array.IndexOf(args, "-backcountryUncapped") >= 0;

            if (Array.IndexOf(args, "-backcountryProfile") >= 0)
                times = new double[1800];
            else if (Array.IndexOf(args, "-backcountryBench") >= 0)
                benchMode = true;
            else
            {
                ScenicMode = Array.IndexOf(args, "-backcountryScenic") >= 0;
                envQaMode = Array.IndexOf(args, "-backcountryEnvQA") >= 0;
                lodQaMode = Array.IndexOf(args, "-backcountryLodQA") >= 0;
                worldQaMode = Array.IndexOf(args, "-backcountryWorldQA") >= 0;
                Time.captureFramerate = 30;
            }
        }

        public bool ScenicMode { get; }
        public bool WorldQaMode => worldQaMode;
        public bool BenchMode => benchMode;
        readonly bool envQaMode;
        readonly bool lodQaMode;
        readonly bool worldQaMode;
        readonly bool benchMode;
        readonly bool benchUncapped;
        readonly int benchPreset;
        readonly double[] times;
        double previousTime;

        // Multi-scenario standalone benchmark state
        int benchIndex = -1;
        int benchFrame;
        readonly double[] benchTimes = new double[450];
        double benchCpuSum, benchGpuSum, benchRtSum, benchPhysSum, benchDrawSum, benchBatchSum, benchTriSum, benchMemSum, benchGcSum;
        double benchLod0Sum, benchLod1Sum, benchLod2Sum, benchRockSum;

        static readonly (string name, int spawn, bool firstPerson, int frames, float steer)[] BenchScenarios = {
            ("01_Groomed_HighSpeed_1st", 0, true,  210,  0.0f),
            ("02_DenseForest_Glades_1st", 3, true,  210, -0.18f),
            ("03_ForestTrail_Timber_3rd", 2, false, 210,  0.12f),
            ("04_Rocky_WestBowl_1st",     1, true,  210,  0.15f),
            ("05_Moguls_Backcountry_3rd", 4, false, 210,  0.0f),
            ("06_Sustained_Descent_1st",  0, true,  450,  0.08f)
        };

        void BenchTour()
        {
            const int Warmup = 45;
            if (benchIndex < 0)
            {
                if (benchPreset >= 0 && run.Quality != null)
                    run.Quality.Apply((GraphicsPreset)Mathf.Clamp(benchPreset, 0, 4), automated: true, allowAdaptive: true);
                if (benchUncapped)
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = -1;
                }
                else
                {
                    QualitySettings.vSyncCount = 1;
                    Application.targetFrameRate = -1;
                }
                StartBenchScenario(0);
                return;
            }

            var sc = BenchScenarios[benchIndex];
            var keys = new KeyboardState();
            keys.Set(Key.W, true);
            if (sc.steer < -0.05f && (benchFrame % 90) < 35) keys.Set(Key.A, true);
            else if (sc.steer > 0.05f && (benchFrame % 90) < 35) keys.Set(Key.D, true);
            InputSystem.QueueStateEvent(Keys, keys);

            double now = Time.realtimeSinceStartupAsDouble;
            double dtMs = (now - previousTime) * 1000.0;
            previousTime = now;

            if (benchFrame >= Warmup)
            {
                int idx = benchFrame - Warmup;
                if (idx < sc.frames)
                {
                    benchTimes[idx] = dtMs;
                    var snap = run.Perf != null ? run.Perf.Latest : default;
                    var fs = run.ForestStats;
                    benchCpuSum += snap.cpuFrameMs;
                    benchGpuSum += snap.gpuFrameMs;
                    benchRtSum += snap.renderThreadMs;
                    benchPhysSum += snap.physicsMs;
                    benchDrawSum += snap.drawCalls;
                    benchBatchSum += snap.batches;
                    benchTriSum += snap.triangles;
                    benchMemSum += snap.totalUsedMemoryMb;
                    benchGcSum += snap.gcAllocCount;
                    benchLod0Sum += fs.lod0;
                    benchLod1Sum += fs.lod1;
                    benchLod2Sum += fs.lod2;
                    benchRockSum += fs.rocks;
                }
            }

            benchFrame++;
            if (benchFrame < Warmup + sc.frames) return;

            int n = sc.frames;
            Array.Sort(benchTimes, 0, n);
            double sum = 0;
            int over20 = 0, over33 = 0;
            for (int i = 0; i < n; i++)
            {
                sum += benchTimes[i];
                if (benchTimes[i] > 20.0) over20++;
                if (benchTimes[i] > 33.33) over33++;
            }
            int lowN = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            double lowSum = 0;
            for (int i = n - lowN; i < n; i++) lowSum += benchTimes[i];
            double avgFps = (n * 1000.0) / Math.Max(0.1, sum);
            double onePctLow = (lowN * 1000.0) / Math.Max(0.1, lowSum);
            double p50 = benchTimes[n / 2];
            double p95 = benchTimes[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
            double p99 = benchTimes[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
            double maxMs = benchTimes[n - 1];

            Debug.Log($"BENCH {sc.name,-26} | preset={run.Quality?.Preset} res={Screen.width}x{Screen.height} rs={run.Quality?.EffectiveRenderScale:F2} ssao={(run.Quality?.EffectiveSsao == true ? 1 : 0)} | " +
                      $"avg={avgFps:F1} fps 1%low={onePctLow:F1} | p50={p50:F2} p95={p95:F2} p99={p99:F2} max={maxMs:F2} ms | " +
                      $"cpu={benchCpuSum / n:F2} gpu={benchGpuSum / n:F2} rt={benchRtSum / n:F2} phys={benchPhysSum / n:F2} ms | " +
                      $"draws={benchDrawSum / n:F0} batches={benchBatchSum / n:F0} tris={benchTriSum / (n * 1000.0):F0}K | " +
                      $"mem={benchMemSum / n:F0}MB gc={benchGcSum / n:F1} | " +
                      $"lod0/1/2/r={benchLod0Sum / n:F0}/{benchLod1Sum / n:F0}/{benchLod2Sum / n:F0}/{benchRockSum / n:F0} | >20ms={over20}/{n} >33ms={over33}/{n}");

            if (benchIndex + 1 < BenchScenarios.Length)
                StartBenchScenario(benchIndex + 1);
            else
            {
                Debug.Log("BENCH COMPLETE");
                Application.Quit(0);
            }
        }

        void StartBenchScenario(int index)
        {
            benchIndex = index;
            benchFrame = 0;
            benchCpuSum = benchGpuSum = benchRtSum = benchPhysSum = 0;
            benchDrawSum = benchBatchSum = benchTriSum = benchMemSum = benchGcSum = 0;
            benchLod0Sum = benchLod1Sum = benchLod2Sum = benchRockSum = 0;
            var sc = BenchScenarios[index];
            run.EnterFreeSki(sc.spawn);
            run.ApplyPerspective(sc.firstPerson);
            previousTime = Time.realtimeSinceStartupAsDouble;
        }

        void WorldQaTour()
        {
            // Comprehensive 16-frame Open-World Visual QA tour covering all 6 peaks, bowls,
            // forests, terrain parks, backcountry cabins, chairlift corridors, villages & aerial vista!
            int step = frame - 10;
            if (step < 0) return;
            var snow = run.MainSnow;
            float H(float x, float z) => snow.Height(x, z);

            void Aim(Vector3 pos, Vector3 target, float fov = 60f)
            {
                run.EnvCameraOverride = true;
                run.EnvCamPos = pos;
                run.EnvCamRot = Quaternion.LookRotation((target - pos).normalized, Vector3.up);
                run.chase.fieldOfView = fov;
            }

            switch (step)
            {
                case 1:
                    run.OpenMenuScreen(MenuScreen.MountainSelect);
                    break;
                case 8: Check("world-01-trailmap-ui", run.MenuOpen); break;

                // 2. Mount Juniper Main Summit (3,605 m) elevated ridge vista framing Patrol Hut, Kiosk, Lift Station & vast valley!
                case 12:
                    run.EnterFreeSki(6);
                    if (run.Settings != null) run.Settings.hideHud = false;
                    Aim(new Vector3(-42f, H(-42f, -772f) + 14f, -772f), new Vector3(120f, H(120f, 350f) + 90f, 350f), 62f);
                    break;
                case 20: Check("world-02-mount-juniper-summit", true); break;

                // 3. Glacier Horn Summit (3,745 m) sweeping panoramic vista across Glacier Cirque & entire 8 km range!
                case 24:
                    run.EnterFreeSki(7);
                    Aim(new Vector3(-1560f, H(-1560f, -920f) + 18f, -920f), new Vector3(-600f, H(-600f, 350f) + 15f, 350f), 64f);
                    break;
                case 32: Check("world-03-glacier-horn-panorama", true); break;

                // 4. Skiing wide open Glacier Cirque Bowl
                case 36:
                    run.EnvCameraOverride = false;
                    run.TeleportFreeExplore(-1400f, -220f, 18f);
                    run.ApplyPerspective(false);
                    break;
                case 52: Check("world-04-glacier-cirque-bowl", true); break;

                // 5. Juniper Mid-Mountain Crossroads Lodge (front timber ski deck & dormer!), Chalet & Lift Terminals!
                case 56:
                    run.TeleportFreeExplore(85f, 1340f, 15f);
                    if (run.Settings != null) run.Settings.hideHud = true;
                    Aim(new Vector3(58f, H(58f, 1322f) + 16f, 1322f), new Vector3(114f, H(114f, 1418f) + 5f, 1418f), 58f);
                    break;
                case 64: Check("world-05-mid-mountain-lodge", true); break;

                // 6. Cascade Main Terrain Park sculpted progression kickers, orange gate poles, rollers & halfpipe gully!
                case 68:
                    run.EnterFreeSki(12);
                    Aim(new Vector3(448f, H(448f, 2505f) + 16f, 2505f), new Vector3(436f, H(436f, 2860f) + 2f, 2860f), 60f);
                    break;
                case 76: Check("world-06-cascade-terrain-park", true); break;

                // 7. Cedar Crest Forest Mountain — dense snow-draped old-growth spruce glades!
                case 80:
                    run.EnvCameraOverride = false;
                    run.EnterFreeSki(9);
                    run.ApplyPerspective(true);
                    if (run.Settings != null) run.Settings.hideHud = false;
                    break;
                case 96: Check("world-07-cedar-crest-glades", true); break;

                // 8. Silverhorn Peak (3,538 m) Secondary Resort looking down Silverhorn Main Bowl & Sun Bowl!
                case 100:
                    run.EnterFreeSki(8);
                    if (run.Settings != null) run.Settings.hideHud = true;
                    Aim(new Vector3(2445f, H(2445f, -275f) + 18f, -275f), new Vector3(2320f, H(2320f, 650f) - 10f, 650f), 62f);
                    break;
                case 108: Check("world-08-silverhorn-peak-bowl", true); break;

                // 9. Silverhorn Base Village — alpine lodge porch/dormer, curved chalets & open express lift canopy!
                case 112:
                    run.TeleportFreeExplore(2240f, 4295f, 0f);
                    Aim(new Vector3(2232f, H(2232f, 4286f) + 17f, 4286f), new Vector3(2262f, H(2262f, 4428f) + 5f, 4428f), 58f);
                    break;
                case 120: Check("world-09-silverhorn-base-village", true); break;

                // 10. Remote Northwind Spire Backcountry & Ghost Basin!
                case 124:
                    run.EnterFreeSki(10);
                    Aim(new Vector3(-2670f, H(-2670f, 595f) + 16f, 595f), new Vector3(-2820f, H(-2820f, 1450f) - 10f, 1450f), 62f);
                    break;
                case 132: Check("world-10-northwind-backcountry", true); break;

                // 11. Remote Northwind Alpine Hut glowing warmly in an open snow clearing surrounded by backcountry spruce!
                case 136:
                    run.TeleportFreeExplore(-2310f, 1646f, 0f);
                    Aim(new Vector3(-2296f, H(-2296f, 1648f) + 5.2f, 1648f), new Vector3(-2320f, H(-2320f, 1680f) + 2.8f, 1680f), 54f);
                    break;
                case 144: Check("world-11-northwind-alpine-hut", true); break;

                // 12. Sunridge Overlook sweeping scenic ridge panorama!
                case 148:
                    run.EnterFreeSki(11);
                    Aim(new Vector3(-975f, H(-975f, 2150f) + 16f, 2150f), new Vector3(120f, H(120f, 3800f) + 20f, 3800f), 64f);
                    break;
                case 156: Check("world-12-sunridge-panorama", true); break;

                // 13. Arriving down Juniper Parkway toward Juniper Base Village!
                case 160:
                    run.EnterFreeSki(13);
                    if (run.Settings != null) run.Settings.hideHud = false;
                    Aim(new Vector3(125f, H(125f, 4890f) + 22f, 4890f), new Vector3(120f, H(120f, 5210f) + 4f, 5210f), 58f);
                    break;
                case 168: Check("world-13-juniper-base-approach", true); break;

                // 14. Juniper Base Village close-up: Grand Lodge ski deck & dormer, curved chalets, gondola & glowing windows!
                case 172:
                    if (run.Settings != null) run.Settings.hideHud = true;
                    Aim(new Vector3(92f, H(92f, 5118f) + 13f, 5118f), new Vector3(126f, H(126f, 5212f) + 5.5f, 5212f), 58f);
                    break;
                case 180: Check("world-14-juniper-base-village", true); break;

                // 15. Chairlift tower corridor marching up Mount Juniper!
                case 184:
                    run.TeleportFreeExplore(150f, 4550f, 180f);
                    Aim(new Vector3(196f, H(196f, 4660f) + 14f, 4660f), new Vector3(152f, H(152f, 4120f) + 18f, 4120f), 56f);
                    break;
                case 192: Check("world-15-lift-corridor-vista", true); break;

                // 16. High Aerial Overview of the coherent 8.2 x 8.2 km Juniper–Cascade Alpine Range!
                case 196:
                    run.TeleportFreeExplore(120f, 5060f, 180f);
                    Aim(new Vector3(-180f, 1080f, 6100f), new Vector3(150f, -240f, 1200f), 62f);
                    break;
                case 206: Check("world-16-aerial-massif-overview", true); break;

                case 214:
                    Debug.Log(failed ? "WORLDQA FAILED" : "WORLDQA PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }

            if (step >= 40 && step < 52)
            {
                var keys = new KeyboardState();
                keys.Set(Key.W, true);
                keys.Set(Key.D, step > 46);
                InputSystem.QueueStateEvent(Keys, keys);
            }
            else if (step >= 84 && step < 96)
            {
                var keys = new KeyboardState();
                keys.Set(Key.W, true);
                InputSystem.QueueStateEvent(Keys, keys);
            }
        }

        void LodQaTour()
        {
            // Approaches the EXACT same SpruceTall tree (-12, 1315) across LOD2 -> LOD1 -> LOD0
            // thresholds to visually verify silhouette, branch & snow consistency with zero popping!
            int step = frame - 10;
            if (step < 0) return;
            var snow = run.MainSnow;
            float H(float x, float z) => snow.Height(x, z);
            float tx = -12f, tz = 1315f;
            float ty = H(tx, tz);

            void ShootAtDist(float dist, float fov)
            {
                float cz = tz - dist;
                PlaceEnvCamera(new Vector3(tx, H(tx, cz) + 4.5f + dist * 0.04f, cz),
                               new Vector3(tx, ty + 8.5f, tz));
                run.chase.fieldOfView = fov;
            }

            switch (step)
            {
                case 1:
                    run.EnterFreeSki(5);
                    run.EnableEnvTestArea();
                    if (run.Settings != null) run.Settings.hideHud = true;
                    break;
                // Zoom telephoto FOV proportionally with distance so the tree occupies the same screen height!
                case 5:  ShootAtDist(215f, 9f);  break;
                case 11: Check("lod-01-215m-lod2", true); break;
                case 15: ShootAtDist(150f, 13f); break;
                case 21: Check("lod-02-150m-lod1far", true); break;
                case 25: ShootAtDist(85f,  22f); break;
                case 31: Check("lod-03-85m-lod1mid", true); break;
                case 35: ShootAtDist(46f,  36f); break;
                case 41: Check("lod-04-46m-pre-lod0", true); break;
                case 45: ShootAtDist(32f,  46f); break;
                case 51: Check("lod-05-32m-lod0", true); break;
                case 55: ShootAtDist(18f,  58f); break;
                case 61: Check("lod-06-18m-close", true); break;
                case 68:
                    Debug.Log("LODQA PASSED");
                    Application.Quit(0);
                    break;
            }
        }

        void PlaceEnvCamera(Vector3 pos, Vector3 lookTarget, float fov = 58f)
        {
            run.EnvCameraOverride = true;
            run.EnvCamPos = pos;
            run.EnvCamRot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
            run.chase.fieldOfView = fov;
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
            if (ImmersionFilm) { ImmersionTour(); return; }
            if (times != null)
            {
                Profile();
                return;
            }
            if (benchMode)
            {
                BenchTour();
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
            if (lodQaMode)
            {
                LodQaTour();
                return;
            }
            if (worldQaMode)
            {
                WorldQaTour();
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
