using System;
using Unity.Profiling;
using UnityEngine;

namespace Backcountry
{
    public struct PerformanceSnapshot
    {
        public float currentFps;
        public float averageFps;
        public float onePercentLowFps;
        public float frameTimeMs;
        public float p95FrameMs;
        public float p99FrameMs;
        public float maxFrameMs;
        public float cpuFrameMs;
        public float gpuFrameMs;
        public float mainThreadMs;
        public float renderThreadMs;
        public float physicsMs;
        public int drawCalls;
        public int batches;
        public long triangles;
        public int setPassCalls;
        public float totalUsedMemoryMb;
        public float gcReservedMb;
        public int gcAllocCount;
        public int spikesOver20Ms;
        public int spikesOver33Ms;
        public bool gpuBound;
        public bool cpuBound;
    }

    /// <summary>
    /// Low-overhead runtime performance telemetry backed by Unity 6 ProfilerRecorder,
    /// FrameTimingManager (Metal CPU/GPU timings), and a fixed-size ring buffer (zero GC allocations).
    /// Powers both the Developer Diagnostics HUD (F3), AdaptiveGraphicsController, and standalone
    /// multi-scenario benchmark verification (-backcountryBench).
    /// </summary>
    public sealed class PerformanceMonitor : IDisposable
    {
        public const int HistoryLength = 180;

        readonly float[] frameHistory = new float[HistoryLength];
        readonly float[] sortScratch = new float[HistoryLength];
        readonly FrameTiming[] timings = new FrameTiming[4];

        ProfilerRecorder mainThreadRec;
        ProfilerRecorder renderThreadRec;
        ProfilerRecorder physicsRec;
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
        float smoothCpuMs = 8f;
        float smoothGpuMs = 8f;
        float smoothFrameMs = 16.67f;
        bool initialized;

        public PerformanceSnapshot Latest { get; private set; }
        public float[] History => frameHistory;
        public int HistoryHead => historyHead;
        public int HistoryCount => historyCount;

        public PerformanceMonitor()
        {
            mainThreadRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            renderThreadRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 15);
            physicsRec = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "FixedUpdate.PhysicsFixedUpdate", 15);
            drawCallsRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            batchesRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            trianglesRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            setPassRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            totalMemRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            gcReservedRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Reserved Memory");
            gcAllocRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
            lastSampleTime = Time.realtimeSinceStartupAsDouble;
        }

        public void Sample()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dtMs = initialized ? (float)((now - lastSampleTime) * 1000.0) : Time.unscaledDeltaTime * 1000f;
            lastSampleTime = now;
            initialized = true;
            dtMs = Mathf.Clamp(dtMs, 0.5f, 250f);

            frameHistory[historyHead] = dtMs;
            historyHead = (historyHead + 1) % HistoryLength;
            if (historyCount < HistoryLength) historyCount++;

            smoothFrameMs = Mathf.Lerp(smoothFrameMs, dtMs, 0.12f);

            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);

            float cpuMs = mainThreadRec.Valid ? (float)(mainThreadRec.LastValue * 1e-6) : 0f;
            float rtMs = renderThreadRec.Valid ? (float)(renderThreadRec.LastValue * 1e-6) : 0f;
            float gpuMs = 0f;

            if (count > 0)
            {
                var ft = timings[0];
                if (ft.cpuFrameTime > 0.01) cpuMs = (float)ft.cpuFrameTime;
                if (ft.cpuMainThreadFrameTime > 0.01) cpuMs = Mathf.Max(cpuMs, (float)ft.cpuMainThreadFrameTime);
                if (ft.cpuRenderThreadFrameTime > 0.01) rtMs = (float)ft.cpuRenderThreadFrameTime;
                if (ft.gpuFrameTime > 0.01) gpuMs = (float)ft.gpuFrameTime;
            }

            if (cpuMs > 0.01f) smoothCpuMs = Mathf.Lerp(smoothCpuMs, cpuMs, 0.14f);
            if (gpuMs > 0.01f) smoothGpuMs = Mathf.Lerp(smoothGpuMs, gpuMs, 0.14f);

            // Compute percentiles and 1% low without heap allocations
            float sum = 0f;
            int over20 = 0, over33 = 0;
            int n = historyCount;
            for (int i = 0; i < n; i++)
            {
                float v = frameHistory[i];
                sortScratch[i] = v;
                sum += v;
                if (v > 20f) over20++;
                if (v > 33.33f) over33++;
            }
            Array.Sort(sortScratch, 0, n);

            float avgMs = sum / Mathf.Max(1, n);
            int p95Idx = Mathf.Clamp((int)(n * 0.95f), 0, n - 1);
            int p99Idx = Mathf.Clamp((int)(n * 0.99f), 0, n - 1);
            int lowCount = Mathf.Max(1, Mathf.CeilToInt(n * 0.01f));
            float lowSum = 0f;
            for (int i = n - lowCount; i < n; i++) lowSum += sortScratch[i];
            float onePctLowMs = lowSum / lowCount;

            // Apple Silicon Metal TBDR can report gpuFrameTime slightly overlapping across frames;
            // compare CPU main+render budget vs GPU/frame budget conservatively to distinguish bottlenecks.
            float effCpu = Mathf.Max(smoothCpuMs, rtMs);
            bool cpuBound = effCpu > 12.5f && effCpu >= smoothGpuMs * 0.92f;
            bool gpuBound = (smoothGpuMs > 12.0f && smoothGpuMs > effCpu * 0.85f)
                         || (avgMs > 17.5f && effCpu < 11.5f);

            Latest = new PerformanceSnapshot {
                currentFps = 1000f / Mathf.Max(0.5f, smoothFrameMs),
                averageFps = 1000f / Mathf.Max(0.5f, avgMs),
                onePercentLowFps = 1000f / Mathf.Max(0.5f, onePctLowMs),
                frameTimeMs = dtMs,
                p95FrameMs = sortScratch[p95Idx],
                p99FrameMs = sortScratch[p99Idx],
                maxFrameMs = sortScratch[n - 1],
                cpuFrameMs = smoothCpuMs,
                gpuFrameMs = smoothGpuMs,
                mainThreadMs = mainThreadRec.Valid ? (float)(mainThreadRec.LastValue * 1e-6) : smoothCpuMs,
                renderThreadMs = rtMs,
                physicsMs = physicsRec.Valid ? (float)(physicsRec.LastValue * 1e-6) : 0f,
                drawCalls = drawCallsRec.Valid ? (int)drawCallsRec.LastValue : 0,
                batches = batchesRec.Valid ? (int)batchesRec.LastValue : 0,
                triangles = trianglesRec.Valid ? trianglesRec.LastValue : 0,
                setPassCalls = setPassRec.Valid ? (int)setPassRec.LastValue : 0,
                totalUsedMemoryMb = totalMemRec.Valid ? (float)(totalMemRec.LastValue / (1024.0 * 1024.0)) : 0f,
                gcReservedMb = gcReservedRec.Valid ? (float)(gcReservedRec.LastValue / (1024.0 * 1024.0)) : 0f,
                gcAllocCount = gcAllocRec.Valid ? (int)gcAllocRec.LastValue : 0,
                spikesOver20Ms = over20,
                spikesOver33Ms = over33,
                gpuBound = gpuBound,
                cpuBound = cpuBound
            };
        }

        public void Dispose()
        {
            if (mainThreadRec.Valid) mainThreadRec.Dispose();
            if (renderThreadRec.Valid) renderThreadRec.Dispose();
            if (physicsRec.Valid) physicsRec.Dispose();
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
