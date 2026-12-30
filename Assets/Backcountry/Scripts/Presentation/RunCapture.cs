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
        readonly int lensIndex = -1;
        readonly int colorGradeOverride = -1;
        readonly bool movieQA;
        Vector3 movieStop;
        GameSettings movieSettings;
        float lastMovieHeading;
        readonly bool povFilm;
        BinaryWriter filmAudio;
        float[] audioFrame;
        byte[] pcm;
        SkiSound filmSound;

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
            int li = Array.IndexOf(args, "-backcountryLens");
            if (li >= 0 && li + 1 < args.Length && int.TryParse(args[li + 1], out int index))
                lensIndex = index;
            int gi = Array.IndexOf(args, "-backcountryColorGrade");
            if (gi >= 0 && gi + 1 < args.Length && int.TryParse(args[gi + 1], out int gradeIdx))
                colorGradeOverride = gradeIdx;
            benchPreset = -1;
            int pi = Array.IndexOf(args, "-backcountryPreset");
            if (pi >= 0 && pi + 1 < args.Length) int.TryParse(args[pi + 1], out benchPreset);
            benchUncapped = Array.IndexOf(args, "-backcountryUncapped") >= 0;
            benchTargetFps = 60;
            int ti = Array.IndexOf(args, "-backcountryTargetFps");
            if (ti >= 0 && ti + 1 < args.Length) int.TryParse(args[ti + 1], out benchTargetFps);
            saveBenchFrames = Array.IndexOf(args, "-backcountrySaveFrames") >= 0;

            if (Array.IndexOf(args, "-backcountryProfile") >= 0)
                times = new double[1800];
            else if (Array.IndexOf(args, "-backcountryPerfBench") >= 0)
                perfBenchMode = true;
            else if (Array.IndexOf(args, "-backcountryGoldRun") >= 0)
                goldRunMode = true;
            else if (Array.IndexOf(args, "-backcountryEndurance") >= 0)
            {
                enduranceMode = true;
                int ei = Array.IndexOf(args, "-backcountryEndurance");
                enduranceMinutes = (ei + 1 < args.Length && float.TryParse(args[ei + 1], out float m) && m > 0.25f) ? m : 30f;
            }
            else if (Array.IndexOf(args, "-backcountryBench") >= 0)
                benchMode = true;
            else
            {
                movieQA = Array.IndexOf(args, "-backcountryMovieQA") >= 0;
                povFilm = Array.IndexOf(args, "-firstPersonFilm") >= 0;
                ScenicMode = Array.IndexOf(args, "-backcountryScenic") >= 0;
                envQaMode = Array.IndexOf(args, "-backcountryEnvQA") >= 0;
                rockQaMode = Array.IndexOf(args, "-backcountryRockQA") >= 0;
                mechQaMode = Array.IndexOf(args, "-backcountryMechQA") >= 0;
                parkQaMode = Array.IndexOf(args, "-backcountryParkQA") >= 0;
                lodQaMode = Array.IndexOf(args, "-backcountryLodQA") >= 0;
                worldQaMode = Array.IndexOf(args, "-backcountryWorldQA") >= 0;
                Time.captureFramerate = 30;
            }
        }

        public bool ScenicMode { get; }
        public bool WorldQaMode => worldQaMode;
        public bool MechQaMode => mechQaMode;
        public bool ParkQaMode => parkQaMode;
        public bool BenchMode => benchMode;
        public bool PerfBenchMode => perfBenchMode;
        public bool EnduranceMode => enduranceMode;
        public bool GoldRunMode => goldRunMode;
        readonly bool envQaMode;
        readonly bool rockQaMode;
        readonly bool mechQaMode;
        readonly bool parkQaMode;
        readonly bool lodQaMode;
        readonly bool worldQaMode;
        readonly bool benchMode;
        readonly bool perfBenchMode;
        readonly bool enduranceMode;
        readonly bool goldRunMode;
        readonly float enduranceMinutes;
        readonly bool benchUncapped;
        readonly bool saveBenchFrames;
        readonly int benchPreset;
        readonly int benchTargetFps;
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

        // =========================================================================
        // PERMANENT MATCHED FREE-EXPLORE PERFORMANCE BENCHMARK & 30-MIN ENDURANCE
        // =========================================================================
        sealed class PerfRouteSpec
        {
            public string name;
            public int spawn;
            public bool firstPerson;
            public int targetTicks;
            public int mode; // 0 = ridge spline follow, 1 = straight tuck, 2 = touring climb
        }

        static readonly PerfRouteSpec[] PerfRoutes = {
            new() { name = "01_Ridge_HighSpeed_1st",   spawn = 0, firstPerson = true,  targetTicks = 3840, mode = 0 },
            new() { name = "02_SpruceGlades_Forest",   spawn = 3, firstPerson = true,  targetTicks = 1680, mode = 1 },
            new() { name = "03_GlacierCirque_Bowl",    spawn = 7, firstPerson = true,  targetTicks = 2160, mode = 1 },
            new() { name = "04_BumpsAlley_Moguls",     spawn = 4, firstPerson = true,  targetTicks = 1680, mode = 1 },
            new() { name = "05_Summit_To_Mid_Descent", spawn = 6, firstPerson = true,  targetTicks = 3000, mode = 0 },
            new() { name = "06_Ridge_Chase_3rd",       spawn = 0, firstPerson = false, targetTicks = 1920, mode = 0 }
        };

        int perfRouteIdx = -1;
        readonly System.Collections.Generic.List<double> perfIntervals = new(4096);
        readonly System.Collections.Generic.List<double> perfTerrainMs = new(4096);
        readonly System.Collections.Generic.List<double> perfCellMs = new(4096);
        readonly System.Collections.Generic.List<double> perfForestMs = new(4096);
        readonly System.Collections.Generic.List<double> perfPoseMs = new(4096);
        readonly System.Collections.Generic.List<double> perfPhysMs = new(4096);
        readonly System.Collections.Generic.List<double> perfActiveCpu = new(4096);
        readonly System.Collections.Generic.List<double> perfGpu = new(4096);
        int perfGcStart, perfTilesStart, perfCommitsInOver33, perfOver20, perfOver25, perfOver33, perfTotalFrames;
        double perfDrawSum, perfTriSum, perfMemPeak, perfLod0Sum, perfLod1Sum, perfLod2Sum;
        float perfScaleMin, perfScaleEnd;
        bool perfShotSaved;
        int perfSkipAfterShot;
        StreamWriter perfSummaryCsv;

        // Endurance mode state
        double enduranceStartTime, enduranceMinuteStart;
        int enduranceMinuteIdx, enduranceRouteLoop;

        void InitPerfBenchmarkPipeline()
        {
            if (benchPreset >= 0 && run.Quality != null)
            {
                run.Settings.targetFrameRate = benchUncapped ? 0 : benchTargetFps;
                run.Quality.Apply((GraphicsPreset)Mathf.Clamp(benchPreset, 0, 5), automated: false, allowAdaptive: true, monitor: run.Perf);
            }
            if (benchUncapped)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else
            {
                run.Settings.targetFrameRate = benchTargetFps;
                run.Settings.ApplyFramePacing(automated: false);
            }

            var p = run.Settings.ActivePacing;
            Debug.Log($"PERFBENCH INIT | preset={run.Quality?.Preset} res={Screen.width}x{Screen.height} pacing={p.CadenceLabel} vsync={QualitySettings.vSyncCount} rs={run.Quality?.EffectiveRenderScale:F2} ssao={(run.Quality?.EffectiveSsao == true ? 1 : 0)} tier={run.Quality?.EffectiveShaderTier}");

            string csvName = enduranceMode
                ? $"endurance_preset{benchPreset}.csv"
                : $"perfbench_preset{benchPreset}_{(benchUncapped ? "uncapped" : $"cap{benchTargetFps}")}.csv";
            perfSummaryCsv = new StreamWriter(Path.Combine(Folder, csvName));
            if (enduranceMode)
                perfSummaryCsv.WriteLine("minute,route,frames,fps,low1,p50,p95,p99,max,gt20,gt33,active_cpu_p95,gpu_avg,terr_max,cell_max,forest_p95,mem_mb,gc_gen0,rs,ssao,adapt_lvl");
            else
                perfSummaryCsv.WriteLine("route,preset,res,vsync,frames,fps,low1,p50,p95,p99,max,gt20,gt25,gt33,commits_in_gt33,tiles_built,active_cpu_p95,gpu_avg,terr_p95,terr_max,cell_max,forest_p95,pose_p95,phys_p99,draws,trisM,lod0,lod1,lod2,mem_peak_mb,gc_gen0,scale_min,scale_end,ssao_end,end_x,end_z,end_speed");
        }

        static SkiInput DrivePerfRoute(PerfRouteSpec spec, SkiMotor m)
        {
            var inp = new SkiInput { Tuck = 1f };
            if (spec.mode == 0)
            {
                float target;
                if (m.Position.z < 0f)
                {
                    // Follow Upper Juniper Express smoothly down from Mount Juniper Summit (0, -740) -> (0, 0)
                    float lookZ = Mathf.Min(0f, m.Position.z + 45f);
                    int seg = 1;
                    while (seg < 6 && lookZ > GoldRunWaypoints[seg].y) seg++;
                    float t = Mathf.Clamp01((lookZ - GoldRunWaypoints[seg - 1].y) / Mathf.Max(1f, GoldRunWaypoints[seg].y - GoldRunWaypoints[seg - 1].y));
                    target = Mathf.Lerp(GoldRunWaypoints[seg - 1].x, GoldRunWaypoints[seg].x, t);
                }
                else
                {
                    target = TerrainBlueprint.MainTrailX(m.Position.z + 40f);
                }
                float heading = Mathf.Atan2(target - m.Position.x, 55f) * Mathf.Rad2Deg;
                inp.Turn = Mathf.Clamp(Mathf.DeltaAngle(m.Heading, heading) / 20f, -0.85f, 0.85f);
            }
            return inp;
        }

        void StartPerfRoute(int index)
        {
            perfRouteIdx = index;
            var spec = PerfRoutes[index];
            perfIntervals.Clear();
            perfTerrainMs.Clear();
            perfCellMs.Clear();
            perfForestMs.Clear();
            perfPoseMs.Clear();
            perfPhysMs.Clear();
            perfActiveCpu.Clear();
            perfGpu.Clear();
            perfOver20 = perfOver25 = perfOver33 = perfCommitsInOver33 = perfTotalFrames = 0;
            perfDrawSum = perfTriSum = perfMemPeak = perfLod0Sum = perfLod1Sum = perfLod2Sum = 0;
            perfScaleMin = 2f;
            perfScaleEnd = 1f;
            perfShotSaved = false;
            perfSkipAfterShot = 0;

            run.StartScriptedFreeSki(spec.spawn, spec.firstPerson, m => DrivePerfRoute(spec, m));
            perfGcStart = GC.CollectionCount(0);
            perfTilesStart = run.StreamingStats.builtTotal;
            previousTime = Time.realtimeSinceStartupAsDouble;
        }

        static double Pct(System.Collections.Generic.List<double> list, double p)
        {
            if (list.Count == 0) return 0.0;
            list.Sort();
            int idx = Mathf.Clamp((int)Math.Floor(p * (list.Count - 1)), 0, list.Count - 1);
            return list[idx];
        }

        void RecordPerfFrameSample(double dtMs)
        {
            var snap = run.Perf.Latest;
            var fs = run.ForestStats;
            var ss = run.StreamingStats;

            perfIntervals.Add(dtMs);
            perfTerrainMs.Add(snap.terrainStreamMs);
            perfCellMs.Add(snap.cellStreamMs);
            perfForestMs.Add(snap.forestRenderMs);
            perfPoseMs.Add(snap.poseCamMs);
            perfPhysMs.Add(snap.physicsMs);
            perfActiveCpu.Add(snap.activeCpuMs);
            perfGpu.Add(snap.gpuFrameMs);

            if (dtMs > 20.0) perfOver20++;
            if (dtMs > 25.0) perfOver25++;
            if (dtMs > 33.33)
            {
                perfOver33++;
                if (ss.commits > 0) perfCommitsInOver33++;
            }
            perfDrawSum += snap.drawCalls;
            perfTriSum += snap.triangles;
            if (snap.totalUsedMemoryMb > perfMemPeak) perfMemPeak = snap.totalUsedMemoryMb;
            perfLod0Sum += fs.lod0;
            perfLod1Sum += fs.lod1;
            perfLod2Sum += fs.lod2;
            float rs = run.Quality != null ? run.Quality.EffectiveRenderScale : 1f;
            if (rs < perfScaleMin) perfScaleMin = rs;
            perfScaleEnd = rs;
            perfTotalFrames++;
        }

        void PerfBenchLateTick()
        {
            if (perfRouteIdx < 0)
            {
                InitPerfBenchmarkPipeline();
                StartPerfRoute(0);
                return;
            }

            var spec = PerfRoutes[perfRouteIdx];
            double now = Time.realtimeSinceStartupAsDouble;
            double dtMs = (now - previousTime) * 1000.0;
            previousTime = now;

            // Skip initial 120 physics ticks (1.0 s settle) just like PRODUCTION_QUALITY_PLAN.md!
            if (run.TotalFixedSteps >= 120)
            {
                if (perfSkipAfterShot > 0)
                {
                    perfSkipAfterShot--;
                }
                else
                {
                    RecordPerfFrameSample(dtMs);
                    if (saveBenchFrames && !perfShotSaved && run.TotalFixedSteps >= Math.Min(1800, spec.targetTicks / 2))
                    {
                        perfShotSaved = true;
                        perfSkipAfterShot = 4; // exclude PNG readback/disk I/O stall from benchmark frame times!
                        ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"perf-{run.Quality?.Preset}-{spec.name}.png"));
                    }
                }
            }

            if (run.TotalFixedSteps < spec.targetTicks && run.State == SkiRun.Phase.Skiing) return;

            int n = Math.Max(1, perfIntervals.Count);
            double sum = 0;
            for (int i = 0; i < perfIntervals.Count; i++) sum += perfIntervals[i];
            perfIntervals.Sort();
            int lowN = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            double lowSum = 0;
            for (int i = n - lowN; i < n; i++) lowSum += perfIntervals[i];

            double avgFps = (n * 1000.0) / Math.Max(0.1, sum);
            double low1 = (lowN * 1000.0) / Math.Max(0.1, lowSum);
            double p50 = perfIntervals[n / 2];
            double p95 = perfIntervals[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
            double p99 = perfIntervals[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
            double maxMs = perfIntervals[n - 1];

            double cpuP95 = Pct(perfActiveCpu, 0.95);
            double gpuSum = 0; for (int i = 0; i < perfGpu.Count; i++) gpuSum += perfGpu[i];
            double gpuAvg = gpuSum / Math.Max(1, perfGpu.Count);
            double terrP95 = Pct(perfTerrainMs, 0.95);
            double terrMax = perfTerrainMs.Count > 0 ? perfTerrainMs[perfTerrainMs.Count - 1] : 0;
            double cellMax = Pct(perfCellMs, 1.0);
            double forestP95 = Pct(perfForestMs, 0.95);
            double poseP95 = Pct(perfPoseMs, 0.95);
            double physP99 = Pct(perfPhysMs, 0.99);
            int gcDelta = GC.CollectionCount(0) - perfGcStart;
            int tilesBuilt = run.StreamingStats.builtTotal - perfTilesStart;
            var pos = run.Motor.Position;

            Debug.Log($"PERFBENCH {spec.name,-24} | {run.Quality?.Preset,-11} {Screen.width}x{Screen.height} vs={QualitySettings.vSyncCount} | " +
                      $"fps={avgFps:F1} low1={low1:F1} | p50={p50:F2} p95={p95:F2} p99={p99:F2} max={maxMs:F2} ms | " +
                      $"cpu95={cpuP95:F2} gpu={gpuAvg:F1} terr95/max={terrP95:F2}/{terrMax:F2} cellMax={cellMax:F2} frst95={forestP95:F2} pose95={poseP95:F2} phys99={physP99:F3} ms | " +
                      $"draws={perfDrawSum / n:F0} tris={perfTriSum / (n * 1e6):F2}M mem={perfMemPeak:F0}MB gc0={gcDelta} | " +
                      $"rs={perfScaleMin:F2}->{perfScaleEnd:F2} ao={(run.Quality?.EffectiveSsao == true ? 1 : 0)} | >20={perfOver20} >25={perfOver25} >33={perfOver33}(c={perfCommitsInOver33}) tiles={tilesBuilt} | end=({pos.x:F1},{pos.z:F1}) v={run.Motor.Speed:F1}");

            perfSummaryCsv?.WriteLine($"{spec.name},{run.Quality?.Preset},{Screen.width}x{Screen.height},{QualitySettings.vSyncCount},{n},{avgFps:F2},{low1:F2},{p50:F2},{p95:F2},{p99:F2},{maxMs:F2},{perfOver20},{perfOver25},{perfOver33},{perfCommitsInOver33},{tilesBuilt},{cpuP95:F2},{gpuAvg:F2},{terrP95:F2},{terrMax:F2},{cellMax:F2},{forestP95:F2},{poseP95:F2},{physP99:F3},{perfDrawSum / n:F1},{perfTriSum / (n * 1e6):F3},{perfLod0Sum / n:F1},{perfLod1Sum / n:F1},{perfLod2Sum / n:F1},{perfMemPeak:F1},{gcDelta},{perfScaleMin:F2},{perfScaleEnd:F2},{(run.Quality?.EffectiveSsao == true ? 1 : 0)},{pos.x:F2},{pos.z:F2},{run.Motor.Speed:F2}");
            perfSummaryCsv?.Flush();

            if (perfRouteIdx + 1 < PerfRoutes.Length)
                StartPerfRoute(perfRouteIdx + 1);
            else
            {
                perfSummaryCsv?.Dispose();
                perfSummaryCsv = null;
                Debug.Log("PERFBENCH COMPLETE");
                Application.Quit(0);
            }
        }

        void EnduranceLateTick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (perfRouteIdx < 0)
            {
                InitPerfBenchmarkPipeline();
                enduranceStartTime = enduranceMinuteStart = now;
                enduranceMinuteIdx = 0;
                enduranceRouteLoop = 0;
                StartPerfRoute(0);
                return;
            }

            double dtMs = (now - previousTime) * 1000.0;
            previousTime = now;
            if (run.TotalFixedSteps >= 120) RecordPerfFrameSample(dtMs);

            // Switch to next alternating route (woods, bowl, moguls, summit, ridge, touring) smoothly!
            var spec = PerfRoutes[perfRouteIdx];
            if (run.TotalFixedSteps >= spec.targetTicks || run.State != SkiRun.Phase.Skiing)
            {
                enduranceRouteLoop = (enduranceRouteLoop + 1) % PerfRoutes.Length;
                var nextSpec = PerfRoutes[enduranceRouteLoop];
                perfRouteIdx = enduranceRouteLoop;
                run.StartScriptedFreeSki(nextSpec.spawn, nextSpec.firstPerson, m => DrivePerfRoute(nextSpec, m));
                previousTime = Time.realtimeSinceStartupAsDouble;
            }

            // Flush one full minute summary every 60 seconds!
            if (now - enduranceMinuteStart >= 60.0)
            {
                enduranceMinuteIdx++;
                int n = Math.Max(1, perfIntervals.Count);
                double sum = 0; for (int i = 0; i < perfIntervals.Count; i++) sum += perfIntervals[i];
                perfIntervals.Sort();
                int lowN = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
                double lowSum = 0; for (int i = n - lowN; i < n; i++) lowSum += perfIntervals[i];
                double avgFps = (n * 1000.0) / Math.Max(0.1, sum);
                double low1 = (lowN * 1000.0) / Math.Max(0.1, lowSum);
                double p50 = perfIntervals[n / 2];
                double p95 = perfIntervals[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
                double p99 = perfIntervals[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
                double maxMs = perfIntervals[n - 1];
                double cpuP95 = Pct(perfActiveCpu, 0.95);
                double gpuSum = 0; for (int i = 0; i < perfGpu.Count; i++) gpuSum += perfGpu[i];
                double gpuAvg = gpuSum / Math.Max(1, perfGpu.Count);
                double terrMax = Pct(perfTerrainMs, 1.0);
                double cellMax = Pct(perfCellMs, 1.0);
                double frstP95 = Pct(perfForestMs, 0.95);
                int gcDelta = GC.CollectionCount(0) - perfGcStart;

                Debug.Log($"ENDURANCE min={enduranceMinuteIdx:D2} | route={spec.name} | fps={avgFps:F1} low1={low1:F1} p50={p50:F2} p95={p95:F2} p99={p99:F2} max={maxMs:F2} ms | >20={perfOver20} >33={perfOver33} | cpu95={cpuP95:F2} gpu={gpuAvg:F1} terrMax={terrMax:F2} cellMax={cellMax:F2} frst95={frstP95:F2} | mem={perfMemPeak:F0}MB gc0={gcDelta} rs={run.Quality?.EffectiveRenderScale:F2} ao={(run.Quality?.EffectiveSsao == true ? 1 : 0)} lv={run.Quality?.Adaptive.AdaptationLevel}");
                perfSummaryCsv?.WriteLine($"{enduranceMinuteIdx},{spec.name},{n},{avgFps:F2},{low1:F2},{p50:F2},{p95:F2},{p99:F2},{maxMs:F2},{perfOver20},{perfOver33},{cpuP95:F2},{gpuAvg:F2},{terrMax:F2},{cellMax:F2},{frstP95:F2},{perfMemPeak:F1},{gcDelta},{run.Quality?.EffectiveRenderScale:F2},{(run.Quality?.EffectiveSsao == true ? 1 : 0)},{run.Quality?.Adaptive.AdaptationLevel}");
                perfSummaryCsv?.Flush();

                // Reset minute window
                perfIntervals.Clear(); perfTerrainMs.Clear(); perfCellMs.Clear(); perfForestMs.Clear();
                perfPoseMs.Clear(); perfPhysMs.Clear(); perfActiveCpu.Clear(); perfGpu.Clear();
                perfOver20 = perfOver25 = perfOver33 = perfCommitsInOver33 = 0;
                perfGcStart = GC.CollectionCount(0);
                enduranceMinuteStart = now;
            }

            if (now - enduranceStartTime >= enduranceMinutes * 60.0)
            {
                perfSummaryCsv?.Dispose();
                perfSummaryCsv = null;
                Debug.Log($"ENDURANCE COMPLETE ({enduranceMinutes:F1} min)");
                Application.Quit(0);
            }
        }

        // =========================================================================
        // GOLD-STANDARD REGION REPEATABLE 3-5 MINUTE BENCHMARK DESCENT (-backcountryGoldRun)
        // Mount Juniper Summit -> Upper Juniper Express -> Juniper Boulevard ->
        // Juniper Junction -> Cascade Headwall & Highway -> Lower Gorge -> Juniper Base!
        // =========================================================================
        static readonly Vector2[] GoldRunWaypoints = {
            new(0f, -740f), new(54f, -620f), new(158f, -478f), new(136f, -365f), new(32f, -234f), new(-42f, -108f),
            new(0f, 0f), new(0f, 1280f),
            new(15f, 1350f), new(-115f, 1710f), new(75f, 2130f), new(195f, 2560f),
            new(65f, 3060f), new(235f, 3580f), new(125f, 4140f), new(180f, 4660f), new(120f, 5140f)
        };
        static readonly (float z, string label)[] GoldRunMilestones = {
            (-690f, "gold-01-summit-dropin"),
            (-360f, "gold-02-upper-juniper-steep"),
            ( 160f, "gold-03-juniper-ridge-bowl"),
            ( 740f, "gold-04-juniper-forest-bumps"),
            (1360f, "gold-05-juniper-junction"),
            (1820f, "gold-06-cascade-headwall"),
            (2580f, "gold-07-cascade-park-bench"),
            (3420f, "gold-08-lower-timber-gorge"),
            (4280f, "gold-09-lower-gorge-plunge"),
            (5000f, "gold-10-forgotten-village-runout")
        };

        bool goldInitialized;
        int goldWpIdx = 1;
        int goldMilestoneIdx;
        float goldStartY, goldMaxSpeed;
        int goldSlopeSamples, goldUnder10, gold10To18, gold18To25, gold25To35, goldOver35;
        double goldSlopeSum;

        SkiInput DriveGoldRun(SkiMotor m)
        {
            while (goldWpIdx < GoldRunWaypoints.Length - 1 && m.Position.z > GoldRunWaypoints[goldWpIdx].y)
                goldWpIdx++;
            float lookZ = Mathf.Min(GoldRunWaypoints[goldWpIdx].y, m.Position.z + 52f);
            float segDz = Mathf.Max(1f, GoldRunWaypoints[goldWpIdx].y - GoldRunWaypoints[goldWpIdx - 1].y);
            float lookT = Mathf.Clamp01((lookZ - GoldRunWaypoints[goldWpIdx - 1].y) / segDz);
            float targetX = m.Position.z >= 0f && m.Position.z < 1280f
                ? TerrainBlueprint.MainTrailX(m.Position.z + 38f)
                : Mathf.Lerp(GoldRunWaypoints[goldWpIdx - 1].x, GoldRunWaypoints[goldWpIdx].x, lookT);

            float routeDeg = Mathf.Atan2(targetX - m.Position.x, 52f) * Mathf.Rad2Deg;
            float desiredHeading = Mathf.Clamp(routeDeg, -62f, 62f);
            float turnCmd = Mathf.Clamp(Mathf.DeltaAngle(m.Heading, desiredHeading) / 18f, -0.85f, 0.85f);
            // Natural freeride cruising rhythm (~19-25 m/s) across the 6.3 km descent (~4 minutes real skiing!)
            float brakeCmd = m.Speed > 25.0f ? Mathf.Clamp01((m.Speed - 25.0f) * 0.14f) : 0f;
            float tuckCmd = m.Speed < 19.5f ? 0.72f : 0f;
            return new SkiInput { Turn = turnCmd, Brake = brakeCmd, Tuck = tuckCmd };
        }

        void GoldRunLateTick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!goldInitialized)
            {
                goldInitialized = true;
                InitPerfBenchmarkPipeline();
                goldWpIdx = 1;
                goldMilestoneIdx = 0;
                goldMaxSpeed = 0f;
                goldSlopeSamples = goldUnder10 = gold10To18 = gold18To25 = gold25To35 = goldOver35 = 0;
                goldSlopeSum = 0;
                perfSkipAfterShot = 0;
                run.StartScriptedFreeSki(6, firstPerson: true, DriveGoldRun);
                goldStartY = run.Motor.Position.y;
                perfGcStart = GC.CollectionCount(0);
                perfTilesStart = run.StreamingStats.builtTotal;
                previousTime = Time.realtimeSinceStartupAsDouble;
                return;
            }

            double dtMs = (now - previousTime) * 1000.0;
            previousTime = now;

            var pos = run.Motor.Position;
            if (run.Motor.Speed > goldMaxSpeed) goldMaxSpeed = run.Motor.Speed;

            if (run.TotalFixedSteps >= 120)
            {
                // Sample local terrain pitch right under the skis
                float ny = Mathf.Clamp(run.MainSnow.NormalY(pos.x, pos.z), 0.01f, 1f);
                float slopeDeg = Mathf.Acos(ny) * Mathf.Rad2Deg;
                goldSlopeSamples++;
                goldSlopeSum += slopeDeg;
                if (slopeDeg < 10f) goldUnder10++;
                else if (slopeDeg < 18f) gold10To18++;
                else if (slopeDeg < 25f) gold18To25++;
                else if (slopeDeg < 35f) gold25To35++;
                else goldOver35++;

                if (perfSkipAfterShot > 0)
                {
                    perfSkipAfterShot--;
                }
                else
                {
                    RecordPerfFrameSample(dtMs);
                    if (goldMilestoneIdx < GoldRunMilestones.Length && pos.z >= GoldRunMilestones[goldMilestoneIdx].z)
                    {
                        string label = GoldRunMilestones[goldMilestoneIdx].label;
                        goldMilestoneIdx++;
                        perfSkipAfterShot = 4; // exclude PNG readback stall from pacing stats
                        ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"{label}.png"));
                        Debug.Log($"GOLDRUN SHOT {label} | pos=({pos.x:F1},{pos.z:F1}) elev={WorldData.ElevDatum + pos.y:F0}m speed={run.Motor.Speed:F1}m/s slope={slopeDeg:F1}deg");
                    }
                }
            }

            bool finished = pos.z >= 5100f || run.RunElapsedSeconds >= 330f || run.State != SkiRun.Phase.Skiing;
            if (!finished) return;

            int n = Math.Max(1, perfIntervals.Count);
            double sum = 0; for (int i = 0; i < perfIntervals.Count; i++) sum += perfIntervals[i];
            perfIntervals.Sort();
            int lowN = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            double lowSum = 0; for (int i = n - lowN; i < n; i++) lowSum += perfIntervals[i];
            double avgFps = (n * 1000.0) / Math.Max(0.1, sum);
            double low1 = (lowN * 1000.0) / Math.Max(0.1, lowSum);
            double p50 = perfIntervals[n / 2];
            double p95 = perfIntervals[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
            double p99 = perfIntervals[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
            double maxMs = perfIntervals[n - 1];
            double cpuP95 = Pct(perfActiveCpu, 0.95);
            double gpuSum = 0; for (int i = 0; i < perfGpu.Count; i++) gpuSum += perfGpu[i];
            double gpuAvg = gpuSum / Math.Max(1, perfGpu.Count);
            double terrP95 = Pct(perfTerrainMs, 0.95);
            double terrMax = Pct(perfTerrainMs, 1.0);
            double cellMax = Pct(perfCellMs, 1.0);
            double frstP95 = Pct(perfForestMs, 0.95);
            int gcDelta = GC.CollectionCount(0) - perfGcStart;
            float dropM = goldStartY - pos.y;
            float sn = Mathf.Max(1, goldSlopeSamples);

            Debug.Log($"GOLDRUN SUMMARY | dist={run.RunDistanceMeters:F0}m drop={dropM:F0}m time={run.RunElapsedSeconds:F1}s avgSpd={run.RunDistanceMeters / Mathf.Max(1f, run.RunElapsedSeconds):F1}m/s maxSpd={goldMaxSpeed:F1}m/s | " +
                      $"slopeAvg={goldSlopeSum / sn:F1}deg (<10={100f * goldUnder10 / sn:F1}% 10-18={100f * gold10To18 / sn:F1}% 18-25={100f * gold18To25 / sn:F1}% 25-35={100f * gold25To35 / sn:F1}% >35={100f * goldOver35 / sn:F1}%) | " +
                      $"fps={avgFps:F1} low1={low1:F1} p50={p50:F2} p95={p95:F2} p99={p99:F2} max={maxMs:F2}ms >20={perfOver20} >25={perfOver25} >33={perfOver33} | " +
                      $"cpu95={cpuP95:F2} gpu={gpuAvg:F1} terr95/max={terrP95:F2}/{terrMax:F2} cellMax={cellMax:F2} frst95={frstP95:F2} draws={perfDrawSum / n:F0} tris={perfTriSum / (n * 1e6):F2}M mem={perfMemPeak:F0}MB gc0={gcDelta}");
            perfSummaryCsv?.Dispose();
            perfSummaryCsv = null;
            Debug.Log("GOLDRUN COMPLETE");
            Application.Quit(0);
        }

        public void LateTick()
        {
            if (povFilm && frame <= 1080)
            {
                filmSound.RenderStereo(audioFrame);
                Buffer.BlockCopy(audioFrame, 0, pcm, 0, pcm.Length);
                filmAudio.Write(pcm);
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"pov-{frame:D4}.png"));
                if (frame % 15 == 0)
                    Debug.Log($"POV {frame} {run.Motor.Position} {run.Motor.Speed:F2} m/s {run.Motor.Mode} {run.Motor.Surface} grounded={run.Motor.Grounded} switch={run.Motor.Switch}");
            }
            else if (perfBenchMode) PerfBenchLateTick();
            else if (enduranceMode) EnduranceLateTick();
            else if (goldRunMode) GoldRunLateTick();
        }

        void WorldQaTour()
        {
            // Comprehensive 20-frame Open-World Visual QA tour covering all 6 peaks, bowls,
            // forests, terrain parks, back valleys, chairlift corridors, base areas & aerial vista!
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

                case 56:
                    run.TeleportFreeExplore(85f, 1340f, 15f);
                    if (run.Settings != null) run.Settings.hideHud = true;
                    Aim(new Vector3(58f, H(58f, 1322f) + 16f, 1322f), new Vector3(114f, H(114f, 1418f) + 5f, 1418f), 58f);
                    break;
                case 64: Check("world-05-juniper-junction", true); break;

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

                case 112:
                    run.TeleportFreeExplore(2240f, 4295f, 0f);
                    Aim(new Vector3(2232f, H(2232f, 4286f) + 17f, 4286f), new Vector3(2262f, H(2262f, 4428f) + 5f, 4428f), 58f);
                    break;
                case 120: Check("world-09-silverhorn-base", true); break;

                // 10. Remote Northwind Spire Backcountry & Ghost Basin!
                case 124:
                    run.EnterFreeSki(10);
                    Aim(new Vector3(-2670f, H(-2670f, 595f) + 16f, 595f), new Vector3(-2820f, H(-2820f, 1450f) - 10f, 1450f), 62f);
                    break;
                case 132: Check("world-10-northwind-backcountry", true); break;

                case 136:
                    run.TeleportFreeExplore(-2310f, 1646f, 0f);
                    Aim(new Vector3(-2296f, H(-2296f, 1648f) + 5.2f, 1648f), new Vector3(-2320f, H(-2320f, 1680f) + 2.8f, 1680f), 54f);
                    break;
                case 144: Check("world-11-northwind-woods", true); break;

                // 12. Sunridge Overlook sweeping scenic ridge panorama!
                case 148:
                    run.EnterFreeSki(11);
                    Aim(new Vector3(-975f, H(-975f, 2150f) + 16f, 2150f), new Vector3(120f, H(120f, 3800f) + 20f, 3800f), 64f);
                    break;
                case 156: Check("world-12-sunridge-panorama", true); break;

                case 160:
                    run.EnterFreeSki(13);
                    if (run.Settings != null) run.Settings.hideHud = false;
                    Aim(new Vector3(125f, H(125f, 4890f) + 22f, 4890f), new Vector3(120f, H(120f, 5210f) + 4f, 5210f), 58f);
                    break;
                case 168: Check("world-13-juniper-base-approach", true); break;

                case 172:
                    if (run.Settings != null) run.Settings.hideHud = true;
                    Aim(new Vector3(92f, H(92f, 5118f) + 13f, 5118f), new Vector3(126f, H(126f, 5212f) + 5.5f, 5212f), 58f);
                    break;
                case 180: Check("world-14-juniper-base", true); break;

                // 15. Chairlift tower corridor marching up Mount Juniper!
                case 184:
                    run.TeleportFreeExplore(150f, 4550f, 180f);
                    Aim(new Vector3(166f, H(166f, 4660f) + 17f, 4660f), new Vector3(162f, H(162f, 4380f) + 14f, 4380f), 56f);
                    break;
                case 192: Check("world-15-lift-corridor-vista", true); break;

                // 16. High Aerial Overview of the coherent 8.2 x 8.2 km Juniper–Cascade Alpine Range!
                case 196:
                    run.TeleportFreeExplore(120f, 5060f, 180f);
                    Aim(new Vector3(-180f, 1080f, 6100f), new Vector3(150f, -240f, 1200f), 62f);
                    break;
                case 206: Check("world-16-aerial-massif-overview", true); break;

                case 210:
                    run.EnterFreeSki(14);
                    Aim(new Vector3(-1670, H(-1670, -1000) + 24, -1000), new Vector3(-2480, H(-2480, -1370) + 20, -1370));
                    break;
                case 219: Check("world-17-behind-the-horn", run.Motor.Surface != Surface.Rock); break;
                case 222:
                    run.EnterFreeSki(17);
                    Aim(new Vector3(-3615, H(-3615, 1720) + 32, 1720), new Vector3(-3460, H(-3460, 1930) + 12, 1930), 54);
                    break;
                case 231: Check("world-18-hidden-fork", run.Motor.Surface != Surface.Rock); break;
                case 234:
                    run.EnterFreeSki(18);
                    Aim(new Vector3(2600, H(2600, -704) + 50, -704), new Vector3(3210, H(3210, -925) + 30, -925));
                    break;
                case 243: Check("world-19-north-star", run.Motor.Surface != Surface.Rock); break;
                case 246:
                    run.EnterFreeSki(20);
                    Aim(new Vector3(3540, H(3540, 2085) + 24, 2085), new Vector3(3460, H(3460, 2190) + 6, 2190), 53);
                    break;
                case 255: Check("world-20-east-fork", run.Motor.Surface != Surface.Rock); break;
                case 261:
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

        void RockQaTour()
        {
            // Dedicated native 4K (3840x2160) Mountain Cliff, Buttress, Spire & Boulder Inspection Tour!
            int step = frame - 14;
            if (step < 0) return;
            var snow = run.MainSnow;
            float H(float x, float z) => snow.Height(x, z);

            switch (step)
            {
                // 1. Juniper Ridge First-Person Vista looking straight at the rebuilt East Cliff Wall!
                case 1:
                    run.EnterFreeSki(0);
                    run.ApplyPerspective(true);
                    if (run.Settings != null) run.Settings.hideHud = true;
                    break;
                case 10: Check("rock4k-01-juniper-east-wall", true); break;

                // 2. Close-up angled vista looking straight up the Juniper East Cliff Wall & jutting 3D buttresses!
                case 14:
                    PlaceEnvCamera(new Vector3(72f, H(72f, 115f) + 18f, 115f),
                                   new Vector3(235f, H(235f, 175f) - 18f, 175f), 54f);
                    break;
                case 22: Check("rock4k-02-juniper-cliff-closeup", true); break;

                // 3. Glacier Horn Panorama (previously smooth cone with barnacle boulders -> jagged granite spires & buttresses!)
                case 26:
                    run.EnterFreeSki(7);
                    PlaceEnvCamera(new Vector3(-1560f, H(-1560f, -920f) + 18f, -920f),
                                   new Vector3(-600f, H(-600f, 350f) + 15f, 350f), 64f);
                    break;
                case 36: Check("rock4k-03-glacier-horn-peak", true); break;

                // 4. Glacier Cirque Bowl looking up at jagged headwall & clean powder (zero random lone boulders!)
                case 40:
                    run.EnvCameraOverride = false;
                    run.TeleportFreeExplore(-1400f, -220f, 18f);
                    run.ApplyPerspective(true);
                    break;
                case 52: Check("rock4k-04-glacier-cirque-fp", true); break;

                // 5. West Cirque Bowl (clean open snow bowl + jagged rocky wall + grounded talus base!)
                case 56:
                    run.EnterFreeSki(1);
                    run.ApplyPerspective(false);
                    break;
                case 68: Check("rock4k-05-west-bowl-clean", true); break;

                // 6. All 7 Sculpted Granite Archetypes in EnvTestArea — Hero Wide Front View (4K, clear of trees!)
                case 72:
                    run.EnterFreeSki(5);
                    run.EnableEnvTestArea();
                    PlaceEnvCamera(new Vector3(4f, H(4f, 1320f) + 8.5f, 1320f),
                                   new Vector3(4f, H(4f, 1350f) + 3.2f, 1350f), 64f);
                    break;
                case 82: Check("rock4k-06-gallery-all7", true); break;

                // 7. Close-up 4K inspection of AlpineCliffButtress + AlpineOutcrop (check sharp facets, parallax & normals!)
                case 86:
                    PlaceEnvCamera(new Vector3(36f, H(36f, 1326f) + 5.8f, 1326f),
                                   new Vector3(36f, H(36f, 1352f) + 4.2f, 1352f), 52f);
                    break;
                case 94: Check("rock4k-07-buttress-closeup", true); break;

                // 8. Close-up 4K inspection of AlpineBoulderA/B/C + AlpineCrag at ski-pass distance!
                case 98:
                    PlaceEnvCamera(new Vector3(-6f, H(-6f, 1332f) + 3.2f, 1332f),
                                   new Vector3(-2f, H(-2f, 1345f) + 1.4f, 1345f), 52f);
                    break;
                case 106: Check("rock4k-08-boulders-crag-closeup", true); break;

                // 9. Close-up 4K inspection of AlpineRidgeSpire!
                case 110:
                    PlaceEnvCamera(new Vector3(-42f, H(-42f, 1328f) + 6.5f, 1328f),
                                   new Vector3(-44f, H(-44f, 1356f) + 5.0f, 1356f), 52f);
                    break;
                case 118: Check("rock4k-09-ridgespire-closeup", true); break;

                case 122:
                    run.TeleportFreeExplore(-1456f, -664f, 270f);
                    PlaceEnvCamera(new Vector3(-1456f, H(-1456f, -664f) + 1.45f, -664f),
                                   new Vector3(-1453f, H(-1453f, -662f) + .2f, -662f), 64f);
                    break;
                case 134: Check("rock4k-10-traverse-bedrock", true); break;
                case 140:
                    Debug.Log(failed ? "ROCKQA FAILED" : "ROCKQA PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }
        }

        void MechQaTour()
        {
            // Native 4K (3840x2160) Gameplay Mechanics & Animation QA Tour:
            // Verifies synchronized double-poling, deep aero tuck pose (3rd & 1st person),
            // upright carving angulation, jump takeoff/apex, rock sliding & tree/rock deflection!
            int step = frame - 14;
            if (step < 0) return;
            var keys = new KeyboardState();
            var mouse = new MouseState();

            switch (step)
            {
                // 1. Synchronized Double-Poling push-off on flat Juniper Base Plaza (3rd-person angled side view)
                case 1:
                    run.EnterFreeSki(13);
                    run.TeleportFreeExplore(120f, 5120f, 0f);
                    run.ApplyPerspective(false);
                    if (run.Settings != null) run.Settings.hideHud = false;
                    break;
                case 18: Check("mech4k-01-double-pole-drive", run.Motor.PolePush > 0.1f && run.Motor.Speed > 1.2f); break;

                // 2. Deep Aerodynamic Downhill Tuck at high speed on Juniper Ridge (3rd-person angled side view)
                case 24:
                    run.EnterFreeSki(0);
                    run.ApplyPerspective(false);
                    break;
                case 210: Check("mech4k-02-aero-tuck-3rd", run.Motor.AeroTuck > 0.7f && run.Motor.Speed > 19f); break;

                // 3. First-Person Deep Aero Tuck (low viewpoint, sleek framed gloves & rushing speed!)
                case 212: run.ApplyPerspective(true); break;
                case 232: Check("mech4k-03-aero-tuck-1st", run.FirstPerson && run.Motor.AeroTuck > 0.7f && run.Motor.Speed > 21f); break;

                // 4. Release Tuck -> Stand up & Carve Hard Left (3rd-person hip angulation & counter-chest!)
                case 234: run.ApplyPerspective(false); break;
                case 262: Check("mech4k-04-upright-carve-3rd", Mathf.Abs(run.Motor.Edge) > 0.65f && run.Motor.AeroTuck < 0.25f); break;

                // 5. First-Person Upright Carve with HUD speed readout
                case 264: run.ApplyPerspective(true); break;
                case 282: Check("mech4k-05-upright-carve-1st", run.FirstPerson && Mathf.Abs(run.Motor.Edge) > 0.55f); break;

                // 6. Preloaded Big Air Jump Apex on open Juniper Boulevard (3rd-person athletic tuck & clean flight!)
                case 286:
                    run.TeleportFreeExplore(0f, 180f, 0f);
                    run.ApplyPerspective(false);
                    break;
                case 352: Check("mech4k-06-jump-apex-3rd", !run.Motor.Grounded); break;

                // 7. Obstacle Glancing & Anti-Stuck Test in EnvTestArea boulders/trees (drive right past boulder!)
                case 372:
                    run.EnterFreeSki(5);
                    run.EnableEnvTestArea();
                    run.TeleportFreeExplore(-21.2f, 1339f, 0f);
                    run.ApplyPerspective(false);
                    break;
                case 408: Check("mech4k-07-rock-deflect-clear", run.Motor.Speed > 1.0f); break;

                // 8. Steep Alpine Rock-Face Sliding QA (open treeless East Cliff granite apron facing downhill west!)
                case 412:
                    run.EnterFreeSki(0);
                    run.TeleportFreeExplore(195f, 175f, 270f);
                    run.ApplyPerspective(true);
                    break;
                case 450: Check("mech4k-08-rock-slide-1st", run.FirstPerson && run.Motor.Speed > 3.0f); break;

                case 456:
                    Debug.Log(failed ? "MECHQA FAILED" : "MECHQA PASSED");
                    Application.Quit(failed ? 1 : 0);
                    break;
            }

            if (step >= 5 && step < 22)
            {
                keys.Set(Key.W, true);
                if (step >= 5 && step < 16) { mouse = mouse.WithButton(MouseButton.Right); mouse.delta = new Vector2(18f, 0f); }
            }
            if (step >= 28 && step < 233)
            {
                keys.Set(Key.W, true);
                if (step >= 194 && step < 209) { mouse = mouse.WithButton(MouseButton.Right); mouse.delta = new Vector2(16f, 0f); }
            }
            if (step >= 236 && step < 264) keys.Set(Key.A, true);
            if (step >= 266 && step < 284) keys.Set(Key.D, true);
            if (step >= 290 && step < 342) keys.Set(Key.W, true);
            if (step >= 326 && step < 342) keys.Set(Key.Space, true);
            if (step >= 345 && step < 362) keys.Set(Key.Q, true);
            if (step >= 376 && step < 410) { keys.Set(Key.W, true); keys.Set(Key.D, step > 394); }
            if (step >= 416 && step < 452) keys.Set(Key.W, true);

            InputSystem.QueueStateEvent(Keys, keys);
            InputSystem.QueueStateEvent(Pointer, mouse);
        }

        int parkStage = -1;
        int parkStageTick;
        int parkActionTicks;
        bool parkTriggered;

        void ParkQaTour()
        {
            // Native 4K (3840x2160) Pro Terrain Park, Rail Grinding, Freestyle Tricks & Olympic Superpipe QA Tour!
            if (frame < 14) return;
            var snow = run.MainSnow;
            float H(float x, float z) => snow.Height(x, z);
            float LaneA(float z) => WorldData.CascadeParkCenterX(z) - 40f;
            float LaneB(float z) => WorldData.CascadeParkCenterX(z) - 18f;
            float LaneD(float z) => WorldData.CascadeParkCenterX(z) + 44f;

            var keys = new KeyboardState();
            var mouse = new MouseState();

            if (parkStage < 0)
            {
                parkStage = 0;
                parkStageTick = 0;
                parkActionTicks = 0;
                parkTriggered = false;
            }
            parkStageTick++;

            void NextStage()
            {
                parkStage++;
                parkStageTick = 0;
                parkActionTicks = 0;
                parkTriggered = false;
            }

            switch (parkStage)
            {
                // 1. Elevated 4K vista from top of steep Cascade Park Drop-In Arch looking down all 4 lanes!
                case 0:
                    if (parkStageTick == 1)
                    {
                        run.EnterFreeSki(12);
                        if (run.Settings != null) run.Settings.hideHud = true;
                        float cx = WorldData.CascadeParkCenterX(2455f);
                        PlaceEnvCamera(
                            new Vector3(cx + 8f, H(cx + 8f, 2442f) + 25f, 2442f),
                            new Vector3(WorldData.CascadeParkCenterX(2820f) - 2f, H(WorldData.CascadeParkCenterX(2820f), 2820f) + 4f, 2820f),
                            62f);
                    }
                    else if (parkStageTick == 10)
                    {
                        Check("park4k-01-overview-dropin", true);
                        NextStage();
                    }
                    break;

                // 2. Close-up 4K inspection of Lane A 3D Steel Rails, Rainbow Rail, Battleship Kink & A-Frame Box!
                case 1:
                    if (parkStageTick == 1)
                    {
                        float xCam = LaneA(2644f) + 14f;
                        float xLook = LaneA(2744f) - 1f;
                        PlaceEnvCamera(
                            new Vector3(xCam, H(xCam, 2644f) + 7.2f, 2644f),
                            new Vector3(xLook, H(xLook, 2744f) + 2.0f, 2744f),
                            54f);
                    }
                    else if (parkStageTick == 10)
                    {
                        Check("park4k-02-rails-garden-closeup", true);
                        NextStage();
                    }
                    break;

                // 3. LIVE 3rd-person Boardslide + Nose Press grind on Cascade Ride-On Funbox with sparks & Trick HUD!
                case 2:
                    if (parkStageTick == 1)
                    {
                        run.EnvCameraOverride = false;
                        if (run.Settings != null) run.Settings.hideHud = false;
                        float x0 = LaneA(2498f);
                        float x1 = LaneA(2536f);
                        float hdg = Mathf.Atan2(x1 - x0, 38f) * Mathf.Rad2Deg;
                        run.TeleportFreeExplore(x0, 2498f, hdg);
                        run.ApplyPerspective(false);
                    }
                    keys.Set(Key.W, true);
                    if (run.Motor.Grinding)
                    {
                        parkTriggered = true;
                        parkActionTicks++;
                        keys.Set(Key.D, true); // 90-deg Boardslide!
                        keys.Set(Key.W, true); // Nose Press!
                        if (parkActionTicks <= 7)
                        {
                            mouse = mouse.WithButton(MouseButton.Right);
                            mouse.delta = new Vector2(18f, 0f);
                        }
                    }
                    if ((parkTriggered && parkActionTicks == 10) || parkStageTick > 160)
                    {
                        Check("park4k-03-rail-grind-3rd", parkTriggered && run.Motor.Grinding);
                        NextStage();
                    }
                    break;

                // 4. LIVE 1st-person grind on Cascade Pro Down Rail (steel pipe + sparks + Trick HUD)!
                case 3:
                    if (parkStageTick == 1)
                    {
                        float x0 = LaneA(2634f);
                        float x1 = LaneA(2672f);
                        float hdg = Mathf.Atan2(x1 - x0, 38f) * Mathf.Rad2Deg;
                        run.TeleportFreeExplore(x0, 2634f, hdg);
                        run.ApplyPerspective(true);
                    }
                    keys.Set(Key.W, true);
                    if (run.Motor.Grinding)
                    {
                        parkTriggered = true;
                        parkActionTicks++;
                    }
                    if ((parkTriggered && parkActionTicks == 7) || parkStageTick > 190)
                    {
                        Check("park4k-04-rail-grind-1st", run.FirstPerson && parkTriggered);
                        NextStage();
                    }
                    break;

                // 5. LIVE 3rd-person Big Air Cork + Japan Tail Grab off Lane B Pro Tabletop #2!
                case 4:
                    if (parkStageTick == 1)
                    {
                        float x0 = LaneB(2634f);
                        float x1 = LaneB(2715f);
                        float hdg = Mathf.Atan2(x1 - x0, 81f) * Mathf.Rad2Deg;
                        run.TeleportFreeExplore(x0, 2634f, hdg);
                        run.ApplyPerspective(false);
                    }
                    if (run.Motor.Grounded)
                    {
                        keys.Set(Key.W, true);
                        // Preload Space approaching the steep kicker lip at z = 2705 and release right at takeoff!
                        if (run.Motor.Position.z > 2690f && run.Motor.Position.z < 2703f)
                            keys.Set(Key.Space, true);
                    }
                    else
                    {
                        parkTriggered = true;
                        parkActionTicks++;
                        keys.Set(Key.LeftShift, true);
                        keys.Set(Key.S, true);
                        keys.Set(Key.D, true);
                        keys.Set(Key.F, true);
                        if (parkActionTicks <= 8)
                        {
                            mouse = mouse.WithButton(MouseButton.Right);
                            mouse.delta = new Vector2(14f, 0f);
                        }
                    }
                    if ((parkTriggered && parkActionTicks == 15) || parkStageTick > 210)
                    {
                        Check("park4k-05-bigair-cork-grab-3rd", !run.Motor.Grounded && run.Motor.ActiveGrab == GrabStyle.Tail && Mathf.Abs(run.Motor.Roll) > 15f);
                        NextStage();
                    }
                    break;

                // 6. LIVE 3rd-person 22-ft Olympic Superpipe wall launch + Spread Eagle above the coping!
                case 5:
                    if (parkStageTick == 1)
                    {
                        float xStart = LaneD(2635f) - 10.5f;
                        run.TeleportFreeExplore(xStart, 2635f, 18f); // build speed steeply down pipe wall, then carve up right wall!
                        run.ApplyPerspective(false);
                    }
                    if (run.Motor.Grounded)
                    {
                        keys.Set(Key.W, true);
                        float lxPipe = run.Motor.Position.x - LaneD(run.Motor.Position.z);
                        if (run.Motor.Position.z > 2685f && lxPipe < 10f) keys.Set(Key.D, true);
                        if (lxPipe > 5f && lxPipe < 12.2f) keys.Set(Key.Space, true);
                    }
                    else
                    {
                        parkTriggered = true;
                        parkActionTicks++;
                        keys.Set(Key.A, true);
                        keys.Set(Key.X, true); // Spread Eagle high above the 22-ft coping!
                    }
                    if ((parkTriggered && parkActionTicks == 10) || parkStageTick > 210)
                    {
                        Check("park4k-06-superpipe-air-3rd", parkTriggered && !run.Motor.Grounded);
                        NextStage();
                    }
                    break;

                // 7. Wide scenic 4K vista looking steeply down the symmetric 660 m / 22-ft Olympic Superpipe trench!
                case 6:
                    if (parkStageTick == 1)
                    {
                        if (run.Settings != null) run.Settings.hideHud = true;
                        float cx = LaneD(2545f);
                        float lookX = LaneD(2880f);
                        PlaceEnvCamera(
                            new Vector3(cx, H(cx, 2545f) + 14.5f, 2545f),
                            new Vector3(lookX, H(lookX, 2880f) + 3.5f, 2880f),
                            62f);
                    }
                    else if (parkStageTick == 10)
                    {
                        Check("park4k-07-superpipe-vista", true);
                        NextStage();
                    }
                    break;

                // 8. LIVE 3rd-person On-Snow Nose Butter (Shift + Q + W + D) with tilted skis & live Trick Callout!
                case 7:
                    if (parkStageTick == 1)
                    {
                        run.EnvCameraOverride = false;
                        if (run.Settings != null) run.Settings.hideHud = false;
                        run.TeleportFreeExplore(LaneB(2495f), 2495f, 0f);
                        run.ApplyPerspective(false);
                    }
                    keys.Set(Key.W, true);
                    if (parkStageTick > 22)
                    {
                        keys.Set(Key.LeftShift, true);
                        keys.Set(Key.Q, true);
                        keys.Set(Key.D, true);
                        if (parkStageTick <= 34)
                        {
                            mouse = mouse.WithButton(MouseButton.Right);
                            mouse.delta = new Vector2(18f, 0f);
                        }
                    }
                    if (parkStageTick == 44)
                    {
                        Check("park4k-08-nose-butter-3rd", run.Motor.Butter > 0.4f);
                        NextStage();
                    }
                    break;

                // 9. Elevated 4K vista down the upgraded steep Silverhorn Progression Park (Drop-In Arch + kickers + 5 rails/boxes)!
                case 8:
                    if (parkStageTick == 1)
                    {
                        if (run.Settings != null) run.Settings.hideHud = true;
                        float sx = WorldData.SilverhornParkCenterX(2596f);
                        float lookSx = WorldData.SilverhornParkCenterX(2920f);
                        run.TeleportFreeExplore(sx, 2608f, 0f);
                        PlaceEnvCamera(
                            new Vector3(sx + 6f, H(sx + 6f, 2596f) + 21f, 2596f),
                            new Vector3(lookSx, H(lookSx, 2920f) + 3f, 2920f),
                            60f);
                    }
                    else if (parkStageTick == 12)
                    {
                        Check("park4k-09-silverhorn-park", true);
                        Debug.Log(failed ? "PARKQA FAILED" : "PARKQA PASSED");
                        Application.Quit(failed ? 1 : 0);
                    }
                    break;
            }

            InputSystem.QueueStateEvent(Keys, keys);
            InputSystem.QueueStateEvent(Pointer, mouse);
        }

        // Six continuous POV shots at 30 Hz. Render the game's stereo mix on the same clock as the PNGs.
        void FilmInput()
        {
            if (frame == 1)
            {
                filmAudio = new BinaryWriter(File.Create(Path.Combine(Folder, "mix.f32")));
                audioFrame = new float[2 * 48000 / 30];
                pcm = new byte[audioFrame.Length * sizeof(float)];
                filmSound = run.GetComponent<SkiSound>();
                run.Settings.hideHud = true;
                run.StartScriptedFreeSki(6, true, DriveGoldRun);
            }
            if (frame == 181) run.StartScriptedFreeSki(0, true, m => {
                int t = run.TotalFixedSteps;
                return new SkiInput { Tuck = t < 560 ? 1 : 0, Turn = t >= 360 && t < 396 ? -1 : 0,
                    Brake = t >= 560 ? 1 : 0 };
            });
            if (frame == 421) run.StartScriptedFreeSki(0, true, m => {
                int t = run.TotalFixedSteps;
                bool spin = t > 628 && t <= 684;
                return new SkiInput { Tuck = 1, PreloadHold = t >= 574 && t < 628, Jump = t == 628,
                    Technical = spin, Grab = spin, Turn = spin ? 1 : 0 };
            });
            if (frame == 661) run.StartScriptedFreeSki(1, true, m => new SkiInput { Tuck = 1, Turn = run.TotalFixedSteps > 380 ? .55f : 0 });
            if (frame == 811) run.StartScriptedFreeSki(4, true, m => new SkiInput { Tuck = 1 });
            if (frame == 931)
            {
                run.StartScriptedFreeSki(5, true, m => new SkiInput { Tuck = run.TotalFixedSteps > 120 ? 1 : 0 });
                run.Motor.SetMode(TraversalMode.SkiTouring);
            }
            var mouse = new MouseState();
            if (frame >= 24 && frame < 68)
                { mouse = mouse.WithButton(MouseButton.Right); mouse.delta = new Vector2(frame < 52 ? 10 : 0, 0); }
            if (frame >= 241 && frame < 304 || frame >= 982 && frame < 1060)
                { mouse = mouse.WithButton(MouseButton.Right); mouse.delta = new Vector2(0, -8); }
            InputSystem.QueueStateEvent(Pointer, mouse);
            if (frame == 1081)
            {
                filmAudio.Dispose();
                Application.Quit(0);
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

                // First-person deep powder slash QA (wide-open Glacier Cirque Bowl: bow wave, snow chunks, face-shot & ski snow cover!)
                case 594:
                    run.EnterFreeSki(7);
                    run.TeleportFreeExplore(-1372f, -220f, 14f);
                    run.ApplyPerspective(true);
                    if (run.Settings != null) run.Settings.hideHud = true;
                    break;
                case 650: Check("fp-shovels", run.FirstPerson && run.Motor.Grounded && run.Motor.Surface == Surface.Powder && run.Motor.Speed > 2f); break;
                case 692: Check("fp-powder-slash", run.FirstPerson && run.Motor.Surface == Surface.Powder && run.Motor.Speed > 8f); break;

                // Pixel-aligned cinematic Color Grade preset comparison at Juniper Boulevard first-person overlook
                case 698:
                    run.EnterFreeSki(0);
                    run.ApplyPerspective(true);
                    if (run.Settings != null)
                    {
                        run.Settings.hideHud = true;
                        run.Settings.colorGrade = 0;
                        run.Quality?.ApplyCurrent(false, true, run.Perf);
                    }
                    break;
                case 706: Check("grade-0-alpine-cinema", true); break;
                case 708: if (run.Settings != null) { run.Settings.colorGrade = 1; run.Quality?.ApplyCurrent(false, true, run.Perf); } break;
                case 714: Check("grade-1-crisp-natural", true); break;
                case 716: if (run.Settings != null) { run.Settings.colorGrade = 2; run.Quality?.ApplyCurrent(false, true, run.Perf); } break;
                case 722: Check("grade-2-golden-morning", true); break;
                case 724: if (run.Settings != null) { run.Settings.colorGrade = 3; run.Quality?.ApplyCurrent(false, true, run.Perf); } break;
                case 730: Check("grade-3-glacier-cold", true); break;
                case 732: if (run.Settings != null) { run.Settings.colorGrade = 4; run.Quality?.ApplyCurrent(false, true, run.Perf); } break;
                case 738: Check("grade-4-kodak-film", true); break;

                case 744:
                    run.Settings.colorGrade = 0;
                    run.Quality.ApplyCurrent(false, true, run.Perf);
                    break;
                case 750: Check("weather-clear", run.Settings.weather == 0); break;
                case 752: case 812: case 872: case 932:
                    keys.Set(Key.Y, true);
                    break;
                case 810: Check("weather-overcast", run.Settings.weather == 1); break;
                case 870: Check("weather-fog", run.Settings.weather == 2); break;
                case 930: Check("weather-snowfall", run.Settings.weather == 3); break;
                case 990: Check("weather-alpenglow", run.Settings.weather == 4); break;
                case 996:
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
                if (step >= 478 && step < 496) keys.Set(Key.Space, true);
                if (step >= 497 && step < 511)
                {
                    keys.Set(Key.LeftShift, true);
                    keys.Set(Key.Q, true);
                    keys.Set(Key.D, true);
                }
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder, $"ski-{step:D3}.png"));
            }
            if (step >= 338 && step < 565) keys.Set(Key.W, true);
            if (!film && step >= 479 && step < 490) keys.Set(Key.A, true);
            if (step == 495) keys.Set(Key.Space, true);
            if ((!film && step >= 516 && step < 532) || (step >= 549 && step < 564)) keys.Set(Key.D, true);
            if (step >= 545 && step < 594)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                if (step < 553) mouse.scroll = new Vector2(0, 16);
                if (step >= 565 && step < 584) mouse.delta = new Vector2(33, 4);
            }
            if (step >= 634 && step < 651)
            {
                mouse = mouse.WithButton(MouseButton.Right);
                mouse.delta = new Vector2(0f, -15f);
            }
            if (step >= 600 && step < 694)
            {
                // Accelerate straight down wide-open Glacier Cirque powder bowl, then carve hard right into deep snow!
                keys.Set(Key.W, true);
                keys.Set(Key.D, step >= 672 && step < 694);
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
            if (frame == 1 && lensIndex >= 0) run.Settings.SelectLens(lensIndex);
            if (frame == 1 && colorGradeOverride >= 0 && run.Settings != null)
            {
                run.Settings.colorGrade = Mathf.Clamp(colorGradeOverride, 0, 4);
                run.Quality?.ApplyCurrent(false, true, run.Perf);
            }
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
            if (perfBenchMode || enduranceMode || goldRunMode)
            {
                return;
            }
            if (movieQA)
            {
                if (frame == 1) run.StartScriptedFreeSki(0, true, m => {
                    int t = run.TotalFixedSteps;
                    bool spin = t > 354 && t <= 410;
                    return new SkiInput {
                        Tuck = t < 300 ? 1 : 0, PreloadHold = t >= 300 && t < 354, Jump = t == 354,
                        Technical = spin, Turn = spin ? 1 : 0, Grab = t > 366 && t < 438, GrabType = t > 366 && t < 438 ? GrabStyle.Indy : GrabStyle.None
                    };
                });
                if (frame == 65) run.ToggleMovie();
                if (frame > 65 && frame <= 155 &&
                    Mathf.Abs(Mathf.DeltaAngle(lastMovieHeading, run.CompassHeading)) > 11f)
                {
                    Debug.LogError("MOVIE camera snapped during switch landing");
                    Application.Quit(1);
                    return;
                }
                lastMovieHeading = run.CompassHeading;
                if (frame == 155)
                {
                    run.ToggleMovie();
                    Debug.Log($"MOVIE landing grounded={run.Motor.Grounded} switch={run.Motor.Switch} spin={run.Motor.Spin} crash={run.Motor.Crash}");
                    if (!run.Motor.Grounded || !run.Motor.Switch || run.Motor.Crash) { Application.Quit(1); return; }
                    movieStop = run.Motor.Position;
                    movieSettings = run.Settings;
                    ScreenCapture.CaptureScreenshot(Path.Combine(Folder, "run-film.png"));
                }
                if (frame == 158)
                {
                    run.ExportMovie();
                    run.CancelMovie();
                    if (run.RenderingMovie || run.Settings != movieSettings || run.MovieSeconds < 2.99f)
                    { Application.Quit(1); return; }
                }
                if (frame == 160) run.ExportMovie();
                if (frame >= 161 && frame <= 163)
                {
                    bool ok = run.MovieStatus.EndsWith(".mov") && File.Exists(run.MoviePath)
                        && run.Settings == movieSettings && run.Motor.Position == movieStop && run.FirstPerson
                        && Mathf.Abs(run.MovieSeconds - 3f) < .01f;
                    Debug.Log($"MOVIE {run.MovieSeconds:F2}s {run.MoviePath} {run.MovieStatus} ok={ok}");
                    if (!ok) { Application.Quit(1); return; }
                    if (frame == 161) { run.movieShot = 1; run.movieRate = 0; run.ExportMovie(); }
                    else if (frame == 162) { run.fullHD = true; run.movieShot = 2; run.movieRate = 2; run.ExportMovie(); }
                    else { Debug.Log("MOVIEQA PASSED"); Application.Quit(0); }
                }
                return;
            }
            if (povFilm)
            {
                FilmInput();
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
            if (rockQaMode)
            {
                RockQaTour();
                return;
            }
            if (mechQaMode)
            {
                MechQaTour();
                return;
            }
            if (parkQaMode)
            {
                ParkQaTour();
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
