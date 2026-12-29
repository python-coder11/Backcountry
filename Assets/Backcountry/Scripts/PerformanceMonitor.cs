using System;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace Backcountry
{
    public struct PerformanceSnapshot
    {
        public float currentFps;
        public float averageFps;
        public float onePercentLowFps;
        public float frameTimeMs;
        public float p50FrameMs;
        public float p90FrameMs;
        public float p95FrameMs;
        public float p99FrameMs;
        public float maxFrameMs;

        // Validated active work (present waits explicitly separated!)
        public float activeCpuMs;
        public float presentWaitMs;
        public float cpuFrameMs; // alias for activeCpuMs for clarity
        public float gpuFrameMs;
        public float mainThreadMs;
        public float renderThreadMs;
        public bool cpuTimingValid;
        public bool gpuTimingValid;

        // Exact high-resolution per-subsystem timings (ms)
        public float physicsMs;
        public float terrainStreamMs;
        public float cellStreamMs;
        public float forestRenderMs;
        public float poseCamMs;
        public float saveMs;
        public float totalStreamingMs;
        public bool isLoadOrWarmupFrame;

        // Render & memory counters
        public int drawCalls;
        public int batches;
        public long triangles;
        public int setPassCalls;
        public bool renderCountersValid;
        public float totalUsedMemoryMb;
        public float gcReservedMb;
        public int gcAllocCount;
        public int gcGen0Delta;
        public int gcGen0Total;

        // Pacing miss counters over rolling window
        public int spikesOver20Ms;
        public int spikesOver33Ms;
        public int steadySamples;

        // Validated bottleneck flags relative to current attainable frame budget
        public float targetBudgetMs;
        public bool vSyncActive;
        public bool gpuBound;
        public bool cpuBound;
        public bool streamBound;
    }

    /// <summary>
    /// Permanent low-overhead runtime performance telemetry (v0.8 reconstruction).
    /// Separates active CPU/GPU work from VSync present waits, records exact Stopwatch
    /// subsystem timings (physics, terrain streaming, cell streaming, forest render, pose/camera),
    /// tracks real GC Gen0 collections and counter validity, supports clean window resets across
    /// loads/teleports/display changes, and optionally records CSV benchmark traces (F7).
    /// </summary>
    public sealed class PerformanceMonitor : IDisposable
    {
        public const int HistoryLength = 180;

        readonly float[] frameHistory = new float[HistoryLength];
        readonly bool[] loadHistory = new bool[HistoryLength];
        readonly float[] sortScratch = new float[HistoryLength];
        readonly float[] steadyScratch = new float[HistoryLength];
        readonly FrameTiming[] timings = new FrameTiming[4];

        ProfilerRecorder mainThreadRec;
        ProfilerRecorder renderThreadRec;
        ProfilerRecorder drawCallsRec;
        ProfilerRecorder batchesRec;
        ProfilerRecorder trianglesRec;
        ProfilerRecorder setPassRec;
        ProfilerRecorder totalMemRec;
        ProfilerRecorder gcReservedRec;
        ProfilerRecorder gcAllocRec;

        int historyHead;
        int historyCount;
        double lastSampleTime;
        float smoothActiveCpuMs = 4f;
        float smoothPresentWaitMs = 0f;
        float smoothGpuMs = 0f;
        float smoothRenderThreadMs = 1f;
        float smoothFrameMs = 16.67f;
        float smoothStreamMs = 0f;
        bool initialized;
        int warmupSkipFrames;
        int lastGcGen0;

        // Per-frame subsystem accumulators pushed by SkiRun
        float subPhysicsMs, subTerrainMs, subCellMs, subForestMs, subPoseCamMs, subSaveMs;
        int subTerrainCommits, subPendingJobs, subCellsBuilt;
        bool subLoadFlag;

        // Optional live CSV benchmark recorder (F7 in Developer Diagnostics)
        StreamWriter csvWriter;
        public bool RecordingCsv => csvWriter != null;
        public string LastCsvPath { get; private set; }

        public FrameTiming RawTiming { get; private set; }
        public PerformanceSnapshot Latest { get; private set; }
        public float[] History => frameHistory;
        public int HistoryHead => historyHead;
        public int HistoryCount => historyCount;

        public PerformanceMonitor()
        {
            mainThreadRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            renderThreadRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 15);
            drawCallsRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            batchesRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            trianglesRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            setPassRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            totalMemRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            gcReservedRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Reserved Memory");
            gcAllocRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
            lastSampleTime = Time.realtimeSinceStartupAsDouble;
            lastGcGen0 = GC.CollectionCount(0);
        }

        /// <summary>
        /// Clears stale frame history after teleports, restarts, menu transitions, preset changes,
        /// or display refresh changes so AdaptivePerformanceController never acts on old spikes.
        /// </summary>
        public void ResetWindow(int skipFrames = 12)
        {
            historyHead = 0;
            historyCount = 0;
            warmupSkipFrames = Mathf.Max(0, skipFrames);
            smoothActiveCpuMs = 4f;
            smoothPresentWaitMs = 0f;
            smoothGpuMs = 0f;
            smoothStreamMs = 0f;
            lastSampleTime = Time.realtimeSinceStartupAsDouble;
            lastGcGen0 = GC.CollectionCount(0);
        }

        public void RecordSubsystems(float physicsMs, float terrainMs, float cellMs,
            float forestMs, float poseCamMs, float saveMs,
            int terrainCommits, int pendingJobs, int cellsBuilt, bool isLoadFrame)
        {
            subPhysicsMs = physicsMs;
            subTerrainMs = terrainMs;
            subCellMs = cellMs;
            subForestMs = forestMs;
            subPoseCamMs = poseCamMs;
            subSaveMs = saveMs;
            subTerrainCommits = terrainCommits;
            subPendingJobs = pendingJobs;
            subCellsBuilt = cellsBuilt;
            subLoadFlag = isLoadFrame;
        }

        public void ToggleCsvRecording()
        {
            if (csvWriter != null) StopCsvRecording();
            else StartCsvRecording();
        }

        public void StartCsvRecording(string customPath = null)
        {
            StopCsvRecording();
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "Benchmarks");
                Directory.CreateDirectory(dir);
                LastCsvPath = customPath ?? Path.Combine(dir, $"perf-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
                csvWriter = new StreamWriter(LastCsvPath);
                csvWriter.WriteLine("time_s,frame_ms,p95_ms,active_cpu_ms,wait_ms,rt_ms,gpu_ms,phys_ms,terrain_ms,cell_ms,forest_ms,pose_ms,commits,pending_jobs,cells_built,draws,tris,mem_mb,gc_gen0_delta");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to start performance CSV recording: {e.Message}");
                csvWriter = null;
            }
        }

        public void StopCsvRecording()
        {
            if (csvWriter == null) return;
            try { csvWriter.Flush(); csvWriter.Dispose(); }
            catch { /* ignore close errors */ }
            csvWriter = null;
        }

        public void Sample(float targetBudgetMs = 16.6667f, bool vSyncActive = true)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dtMs = initialized ? (float)((now - lastSampleTime) * 1000.0) : Time.unscaledDeltaTime * 1000f;
            lastSampleTime = now;
            initialized = true;
            dtMs = Mathf.Clamp(dtMs, 0.5f, 250f);

            bool isWarmup = warmupSkipFrames > 0 || subLoadFlag;
            if (warmupSkipFrames > 0) warmupSkipFrames--;

            frameHistory[historyHead] = dtMs;
            loadHistory[historyHead] = isWarmup;
            historyHead = (historyHead + 1) % HistoryLength;
            if (historyCount < HistoryLength) historyCount++;

            if (!isWarmup) smoothFrameMs = Mathf.Lerp(smoothFrameMs, dtMs, 0.12f);

            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);

            float measuredActiveWork = subPhysicsMs + subTerrainMs + subCellMs + subForestMs + subPoseCamMs + subSaveMs;
            float activeCpu = measuredActiveWork;
            float waitMs = 0f;
            float rtMs = renderThreadRec.Valid ? (float)(renderThreadRec.LastValue * 1e-6) : 0f;
            float gpuMs = 0f;
            bool cpuValid = measuredActiveWork > 0.01f;
            bool gpuValid = false;

            if (count > 0)
            {
                var ft = RawTiming = timings[0];
                if (ft.cpuMainThreadPresentWaitTime >= 0.0 && ft.cpuMainThreadPresentWaitTime < 250.0)
                    waitMs = (float)ft.cpuMainThreadPresentWaitTime;

                if (ft.cpuMainThreadFrameTime > 0.01 && ft.cpuMainThreadFrameTime < 250.0)
                {
                    // Subtract VSync/present wait so locked 60 Hz pacing NEVER masquerades as 16.7 ms CPU!
                    float activeMain = Mathf.Max(0.2f, (float)(ft.cpuMainThreadFrameTime - ft.cpuMainThreadPresentWaitTime));
                    activeCpu = Mathf.Max(activeMain, measuredActiveWork);
                    cpuValid = true;
                }
                else if (mainThreadRec.Valid)
                {
                    float mt = (float)(mainThreadRec.LastValue * 1e-6);
                    activeCpu = Mathf.Max(0.2f, mt - waitMs);
                    cpuValid = true;
                }

                if (ft.cpuRenderThreadFrameTime > 0.01 && ft.cpuRenderThreadFrameTime < 250.0)
                    rtMs = (float)ft.cpuRenderThreadFrameTime;

                if (ft.gpuFrameTime > 0.05 && ft.gpuFrameTime < 250.0)
                {
                    gpuMs = (float)ft.gpuFrameTime;
                    gpuValid = true;
                }
            }

            if (!isWarmup)
            {
                if (cpuValid) smoothActiveCpuMs = Mathf.Lerp(smoothActiveCpuMs, activeCpu, 0.16f);
                smoothPresentWaitMs = Mathf.Lerp(smoothPresentWaitMs, waitMs, 0.16f);
                if (rtMs > 0.01f) smoothRenderThreadMs = Mathf.Lerp(smoothRenderThreadMs, rtMs, 0.16f);
                if (gpuValid) smoothGpuMs = smoothGpuMs < 0.05f ? gpuMs : Mathf.Lerp(smoothGpuMs, gpuMs, 0.16f);
                float stMs = subTerrainMs + subCellMs;
                smoothStreamMs = Mathf.Lerp(smoothStreamMs, stMs, 0.25f);
            }

            int curGc0 = GC.CollectionCount(0);
            int gcDelta = Mathf.Max(0, curGc0 - lastGcGen0);
            lastGcGen0 = curGc0;

            // Player-facing percentiles include ALL frames; steady percentiles exclude warmup/load frames
            float sum = 0f;
            int over20 = 0, over33 = 0;
            int n = historyCount;
            int steadyN = 0;
            float steadySum = 0f;
            for (int i = 0; i < n; i++)
            {
                float v = frameHistory[i];
                sortScratch[i] = v;
                sum += v;
                if (v > 20f) over20++;
                if (v > 33.33f) over33++;
                if (!loadHistory[i])
                {
                    steadyScratch[steadyN++] = v;
                    steadySum += v;
                }
            }
            Array.Sort(sortScratch, 0, n);
            if (steadyN > 1) Array.Sort(steadyScratch, 0, steadyN);

            float avgMs = sum / Mathf.Max(1, n);
            float p50 = sortScratch[Mathf.Clamp((int)(n * 0.50f), 0, n - 1)];
            float p90 = steadyN > 0 ? steadyScratch[Mathf.Clamp((int)(steadyN * 0.90f), 0, steadyN - 1)]
                                    : sortScratch[Mathf.Clamp((int)(n * 0.90f), 0, n - 1)];
            float p95 = sortScratch[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
            float p99 = sortScratch[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
            int lowCount = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            float lowSum = 0f;
            for (int i = n - lowCount; i < n; i++) lowSum += sortScratch[i];
            float onePctLowMs = lowSum / lowCount;

            // Target-relative bottleneck classification (works across 30 / 60 / 120 Hz!)
            float budget = Mathf.Clamp(targetBudgetMs, 4f, 40f);
            float effCpu = Mathf.Max(smoothActiveCpuMs, smoothRenderThreadMs);
            float totalStream = subTerrainMs + subCellMs;
            bool streamBound = smoothStreamMs > 2.2f || totalStream > 3.5f;
            bool cpuBound = cpuValid && effCpu > budget * 0.78f && (!gpuValid || effCpu >= smoothGpuMs * 0.72f);
            bool gpuBound = (gpuValid && smoothGpuMs > budget * 0.88f && effCpu < budget * 0.78f)
                         || (!vSyncActive && steadyN > 15 && (steadySum / steadyN) > budget * 1.06f && effCpu < budget * 0.72f)
                         || (vSyncActive && p90 > budget * 1.12f && effCpu < budget * 0.72f && !streamBound);

            float memMb = totalMemRec.Valid
                ? (float)(totalMemRec.LastValue / (1024.0 * 1024.0))
                : (float)(Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0));
            float gcResMb = gcReservedRec.Valid
                ? (float)(gcReservedRec.LastValue / (1024.0 * 1024.0))
                : (float)(GC.GetTotalMemory(false) / (1024.0 * 1024.0));

            Latest = new PerformanceSnapshot {
                currentFps = 1000f / Mathf.Max(0.5f, smoothFrameMs),
                averageFps = 1000f / Mathf.Max(0.5f, avgMs),
                onePercentLowFps = 1000f / Mathf.Max(0.5f, onePctLowMs),
                frameTimeMs = dtMs,
                p50FrameMs = p50,
                p90FrameMs = p90,
                p95FrameMs = p95,
                p99FrameMs = p99,
                maxFrameMs = sortScratch[n - 1],
                activeCpuMs = smoothActiveCpuMs,
                presentWaitMs = smoothPresentWaitMs,
                cpuFrameMs = smoothActiveCpuMs,
                gpuFrameMs = smoothGpuMs,
                mainThreadMs = activeCpu,
                renderThreadMs = smoothRenderThreadMs,
                cpuTimingValid = cpuValid,
                gpuTimingValid = gpuValid,
                physicsMs = subPhysicsMs,
                terrainStreamMs = subTerrainMs,
                cellStreamMs = subCellMs,
                forestRenderMs = subForestMs,
                poseCamMs = subPoseCamMs,
                saveMs = subSaveMs,
                totalStreamingMs = totalStream,
                isLoadOrWarmupFrame = isWarmup,
                drawCalls = drawCallsRec.Valid ? (int)drawCallsRec.LastValue : 0,
                batches = batchesRec.Valid ? (int)batchesRec.LastValue : 0,
                triangles = trianglesRec.Valid ? trianglesRec.LastValue : 0,
                setPassCalls = setPassRec.Valid ? (int)setPassRec.LastValue : 0,
                renderCountersValid = drawCallsRec.Valid && trianglesRec.Valid,
                totalUsedMemoryMb = memMb,
                gcReservedMb = gcResMb,
                gcAllocCount = gcAllocRec.Valid ? (int)gcAllocRec.LastValue : 0,
                gcGen0Delta = gcDelta,
                gcGen0Total = curGc0,
                spikesOver20Ms = over20,
                spikesOver33Ms = over33,
                steadySamples = steadyN,
                targetBudgetMs = budget,
                vSyncActive = vSyncActive,
                gpuBound = gpuBound,
                cpuBound = cpuBound,
                streamBound = streamBound
            };

            if (csvWriter != null)
            {
                csvWriter.WriteLine($"{Time.realtimeSinceStartupAsDouble:F3},{dtMs:F2},{p95:F2},{activeCpu:F2},{waitMs:F2},{rtMs:F2},{gpuMs:F2},{subPhysicsMs:F3},{subTerrainMs:F3},{subCellMs:F3},{subForestMs:F3},{subPoseCamMs:F3},{subTerrainCommits},{subPendingJobs},{subCellsBuilt},{Latest.drawCalls},{Latest.triangles},{memMb:F1},{gcDelta}");
            }

            subLoadFlag = false;
        }

        public void Dispose()
        {
            StopCsvRecording();
            if (mainThreadRec.Valid) mainThreadRec.Dispose();
            if (renderThreadRec.Valid) renderThreadRec.Dispose();
            if (drawCallsRec.Valid) drawCallsRec.Dispose();
            if (batchesRec.Valid) batchesRec.Dispose();
            if (trianglesRec.Valid) trianglesRec.Dispose();
            if (setPassRec.Valid) setPassRec.Dispose();
            if (totalMemRec.Valid) totalMemRec.Dispose();
            if (gcReservedRec.Valid) gcReservedRec.Dispose();
            if (gcAllocRec.Valid) gcAllocRec.Dispose();
        }
    }
}
