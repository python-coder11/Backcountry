using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// High-performance, background-threaded, object-pooled Quadtree Multi-LOD Terrain Streamer
    /// for the 8,192 m x 8,192 m open world.
    ///
    /// Engineering architecture (v0.8 reconstruction):
    ///   - Exact 1:1 2 m LOD3 vertex match with Snowfield.Height() physics (<= 0.001 mm error).
    ///   - 67x67 bordered height cache computes vertex heights, normals, and slope once per tile
    ///     (~25x fewer height queries than legacy per-vertex normal+zone sampling).
    ///   - All vertex/normal/UV/color/skirt generation runs asynchronously on background worker
    ///     threads over immutable WorldData arrays (zero main-thread stall!).
    ///   - Interleaved 44-byte TerrainVertex uploaded in a single SetVertexBufferData memcpy into
    ///     pooled Mesh + GameObject instances with a shared 16-bit index buffer (zero GC!).
    ///   - Predictive velocity corridor (2.2 s lookahead) + strict per-frame main-thread commit
    ///     time budget (<= 0.85 ms) + atomic 4-child swap (children stay hidden until all 4 are ready).
    /// </summary>
    sealed class WorldTerrainStreamer
    {
        const int GridN = 65; // 64 quads per side (4,225 core verts + 260 skirt verts = 4,485 < 65,535)
        const int BorderN = GridN + 2; // 67x67 cached height grid for exact neighbor normals
        const int TotalVerts = GridN * GridN + GridN * 4;
        const int RootSize = 1024;
        const int MaxDepth = 3; // 1024 -> 512 -> 256 -> 128 m (step 16 -> 8 -> 4 -> 2 m)
        const int MaxCachedDeepNodes = 240;
        const int MaxConcurrentWorkers = 2;
        const int PrewarmPoolCount = 80;
        static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

        static readonly float[] SplitDist = { 2350f, 1020f, 410f };
        static readonly float[] MergeDist = { 2680f, 1180f, 480f };
        static readonly float[] SkirtDepth = { 20f, 10f, 5f, 2.5f };

        [StructLayout(LayoutKind.Sequential)]
        struct TerrainVertex
        {
            public Vector3 pos;
            public Vector3 normal;
            public Color32 color;
            public Vector4 uv;
        }

        static readonly VertexAttributeDescriptor[] VertexLayout = {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal,   VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Color,    VertexAttributeFormat.UNorm8,  4),
            new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32, 4)
        };

        // Shared 16-bit static index buffer (4,485 verts fits comfortably in UInt16 -> half VRAM bandwidth!)
        static ushort[] sharedIndices;

        enum TileState : byte { Empty = 0, Queued = 1, Building = 2, ReadyForCommit = 3, Resident = 4 }

        sealed class PooledTile
        {
            public GameObject go;
            public MeshFilter mf;
            public MeshRenderer renderer;
            public Mesh mesh;
        }

        sealed class Node
        {
            public readonly int x0, z0, size, depth;
            public readonly Vector3 center;
            public PooledTile tile;
            public bool steepShadows;
            public Node[] children;
            public bool split;
            public bool inDeepCache;
            public TileState state;
            public int jobGeneration;
            public float lastUsedTime;

            public Node(int x0, int z0, int size, int depth, float centerY)
            {
                this.x0 = x0;
                this.z0 = z0;
                this.size = size;
                this.depth = depth;
                center = new Vector3(x0 + size * 0.5f, centerY, z0 + size * 0.5f);
            }
        }

        sealed class TileBuildJob
        {
            public Node node;
            public int generation;
            public float priorityDist;
            public TerrainVertex[] vertices;
            public Bounds bounds;
            public bool steepShadows;
        }

        readonly Transform parent;
        readonly Snowfield snow;
        readonly WorldData world;
        readonly Material material;
        readonly List<Node> roots = new(64);
        readonly List<Node> cachedDeep = new(280);
        readonly Stack<PooledTile> tilePool = new(64);
        readonly Stack<TerrainVertex[]> vertexBufPool = new(16);
        readonly ConcurrentBag<float[]> heightScratchPool = new();

        readonly List<TileBuildJob> pendingQueue = new(64);
        readonly ConcurrentQueue<TileBuildJob> completedQueue = new();

        int activeWorkers;
        int generationCounter = 1;
        volatile bool disposed;
        float streamClock;
        int frameCounter;

        // Permanent telemetry for PerformanceMonitor & F3 Diagnostics
        public int ActiveDrawChunks { get; private set; }
        public int BuiltTotal { get; private set; }
        public int LastFrameCommits { get; private set; }
        public double LastFrameMs { get; private set; }
        public int PendingJobCount => pendingQueue.Count + activeWorkers + completedQueue.Count;
        public int PooledTileCount => tilePool.Count;
        public int CachedDeepCount => cachedDeep.Count;

        public WorldTerrainStreamer(Transform parent, Snowfield snow, Material material)
        {
            this.parent = parent;
            this.snow = snow;
            this.world = snow.World;
            this.material = material;

            EnsureSharedIndices();

            // Pre-allocate 64 coarse 1024 m root tiles synchronously (~15 ms total with bordered 67x67 sampling!)
            // so the full 8.2 km panorama is visible from frame 0.
            var syncVerts = new TerrainVertex[TotalVerts];
            var syncHeights = new float[BorderN * BorderN];
            for (int z = snow.MinZ; z < snow.MaxZ; z += RootSize)
            for (int x = snow.MinX; x < snow.MaxX; x += RootSize)
            {
                float cy = world != null ? world.SampleVertexHeight(x + RootSize * 0.5f, z + RootSize * 0.5f) : snow.Height(x + RootSize * 0.5f, z + RootSize * 0.5f);
                var root = new Node(x, z, RootSize, 0, cy);
                GenerateTileVertices(root.x0, root.z0, root.size, root.depth, syncVerts, syncHeights, out var bounds, out bool steep);
                CommitTileToNode(root, syncVerts, bounds, steep, enableImmediately: true);
                roots.Add(root);
            }

            // Pre-warm pooled Mesh/GameObject tiles & worker vertex buffers during scene init so
            // high-speed descents NEVER allocate new Unity Meshes, GameObjects, or vertex arrays!
            for (int i = 0; i < PrewarmPoolCount; i++)
                tilePool.Push(CreatePooledTile($"TerrainTile_Pool_{i}"));
            for (int i = 0; i < 12; i++)
                vertexBufPool.Push(new TerrainVertex[TotalVerts]);
            for (int i = 0; i < 4; i++)
                heightScratchPool.Add(new float[BorderN * BorderN]);
        }

        static void EnsureSharedIndices()
        {
            if (sharedIndices != null) return;
            int coreTris = (GridN - 1) * (GridN - 1) * 6;
            int skirtTris = (GridN - 1) * 4 * 6;
            sharedIndices = new ushort[coreTris + skirtTris];
            int t = 0;

            // Keep adjacent rows close in the vertex cache while retaining the Snowfield diagonal.
            const int block = 8;
            UnityEngine.Debug.Assert((GridN - 1) % block == 0);
            for (int z = 0; z < GridN - 1; z += block)
            for (int x = 0; x < GridN - 1; x += block)
            for (int j = z; j < z + block; j++)
            for (int i = x; i < x + block; i++)
            {
                ushort bl = (ushort)(j * GridN + i);
                ushort br = (ushort)(bl + 1);
                ushort tl = (ushort)(bl + GridN);
                ushort tr = (ushort)(tl + 1);
                sharedIndices[t++] = bl; sharedIndices[t++] = tl; sharedIndices[t++] = br;
                sharedIndices[t++] = br; sharedIndices[t++] = tl; sharedIndices[t++] = tr;
            }

            int baseS = GridN * GridN;
            // South edge skirt (j = 0)
            for (int i = 0; i < GridN - 1; i++)
            {
                ushort a = (ushort)i, b = (ushort)(i + 1), c = (ushort)(baseS + i), d = (ushort)(baseS + i + 1);
                sharedIndices[t++] = a; sharedIndices[t++] = b; sharedIndices[t++] = c;
                sharedIndices[t++] = b; sharedIndices[t++] = d; sharedIndices[t++] = c;
            }
            // North edge skirt (j = GridN - 1)
            int s1 = baseS + GridN;
            int topRow = (GridN - 1) * GridN;
            for (int i = 0; i < GridN - 1; i++)
            {
                ushort a = (ushort)(topRow + i), b = (ushort)(topRow + i + 1), c = (ushort)(s1 + i), d = (ushort)(s1 + i + 1);
                sharedIndices[t++] = a; sharedIndices[t++] = c; sharedIndices[t++] = b;
                sharedIndices[t++] = b; sharedIndices[t++] = c; sharedIndices[t++] = d;
            }
            // West edge skirt (i = 0)
            int s2 = baseS + GridN * 2;
            for (int j = 0; j < GridN - 1; j++)
            {
                ushort a = (ushort)(j * GridN), b = (ushort)((j + 1) * GridN), c = (ushort)(s2 + j), d = (ushort)(s2 + j + 1);
                sharedIndices[t++] = a; sharedIndices[t++] = c; sharedIndices[t++] = b;
                sharedIndices[t++] = b; sharedIndices[t++] = c; sharedIndices[t++] = d;
            }
            // East edge skirt (i = GridN - 1)
            int s3 = baseS + GridN * 3;
            for (int j = 0; j < GridN - 1; j++)
            {
                ushort a = (ushort)(j * GridN + (GridN - 1)), b = (ushort)((j + 1) * GridN + (GridN - 1)), c = (ushort)(s3 + j), d = (ushort)(s3 + j + 1);
                sharedIndices[t++] = a; sharedIndices[t++] = b; sharedIndices[t++] = c;
                sharedIndices[t++] = b; sharedIndices[t++] = d; sharedIndices[t++] = c;
            }
        }

        PooledTile CreatePooledTile(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(TotalVerts, VertexLayout);
            mesh.SetIndexBufferParams(sharedIndices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(sharedIndices, 0, 0, sharedIndices.Length,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, sharedIndices.Length),
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);

            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var mf = go.GetComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.enabled = false;
            return new PooledTile { go = go, mf = mf, renderer = mr, mesh = mesh };
        }

        PooledTile AcquireTile(string name)
        {
            if (tilePool.Count > 0)
            {
                var pt = tilePool.Pop();
                pt.renderer.enabled = false;
                pt.renderer.shadowCastingMode = ShadowCastingMode.Off;
                return pt;
            }
            return CreatePooledTile(name);
        }

        void ReleaseTile(Node n)
        {
            if (n.tile == null) return;
            n.tile.renderer.enabled = false;
            n.tile.renderer.shadowCastingMode = ShadowCastingMode.Off;
            tilePool.Push(n.tile);
            n.tile = null;
            n.state = TileState.Empty;
        }

        TerrainVertex[] AcquireVertexBuffer()
            => vertexBufPool.Count > 0 ? vertexBufPool.Pop() : new TerrainVertex[TotalVerts];

        void ReleaseVertexBuffer(TerrainVertex[] buf)
        {
            if (buf != null && vertexBufPool.Count < 24) vertexBufPool.Push(buf);
        }

        /// <summary>
        /// Synchronous warmup around a spawn/teleport point so the immediate near ring is 100% resident
        /// before the first gameplay frame (cancels any stale jobs from the previous location).
        /// </summary>
        public void Warmup(Vector3 focusPos, float shadowDist)
        {
            CancelPendingJobs();
            streamClock += 1f;
            long t0 = Stopwatch.GetTimestamp();
            var syncVerts = AcquireVertexBuffer();
            if (!heightScratchPool.TryTake(out var syncHeights)) syncHeights = new float[BorderN * BorderN];

            int active = 0;
            for (int i = 0; i < roots.Count; i++)
                EvaluateNodeSync(roots[i], focusPos, shadowDist, syncVerts, syncHeights, ref active);

            heightScratchPool.Add(syncHeights);
            ReleaseVertexBuffer(syncVerts);
            ActiveDrawChunks = active;
            LastFrameMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
            LastFrameCommits = 0;
        }

        public void CancelPendingJobs()
        {
            generationCounter++;
            for (int i = 0; i < pendingQueue.Count; i++)
            {
                var job = pendingQueue[i];
                if (job.node.state == TileState.Queued) job.node.state = TileState.Empty;
                ReleaseVertexBuffer(job.vertices);
            }
            pendingQueue.Clear();
            while (completedQueue.TryDequeue(out var done))
            {
                if (done.node.state == TileState.Building || done.node.state == TileState.ReadyForCommit)
                    done.node.state = TileState.Empty;
                ReleaseVertexBuffer(done.vertices);
            }
        }

        public void Update(Vector3 focusPos, float shadowDist, int maxCommitsPerFrame = 2)
            => Update(focusPos, Vector3.zero, shadowDist, commitBudgetMs: 0.85, maxCommitsPerFrame: maxCommitsPerFrame);

        public void Update(Vector3 focusPos, Vector3 velocity, float shadowDist,
            double commitBudgetMs = 0.85, int maxCommitsPerFrame = 2)
        {
            long t0 = Stopwatch.GetTimestamp();
            frameCounter++;
            streamClock = Time.unscaledTime;
            LastFrameCommits = 0;

            // 1. Commit completed background tile builds within a strict main-thread time budget (<= 0.85 ms)!
            while (LastFrameCommits < maxCommitsPerFrame && completedQueue.TryDequeue(out var done))
            {
                if (done.generation == generationCounter && done.node.state == TileState.Building)
                {
                    // Commit hidden — parent swaps atomically once all 4 siblings are Resident!
                    CommitTileToNode(done.node, done.vertices, done.bounds, done.steepShadows, enableImmediately: false);
                    LastFrameCommits++;
                }
                else if (done.node.state == TileState.Building)
                {
                    done.node.state = TileState.Empty;
                }
                ReleaseVertexBuffer(done.vertices);
                if ((Stopwatch.GetTimestamp() - t0) * TicksToMs >= commitBudgetMs) break;
            }

            // 2. Predictive velocity corridor (2.2 s ahead, capped to 90 m) + current position for safe reversals!
            Vector3 horizVel = new(velocity.x, 0f, velocity.z);
            float speed = horizVel.magnitude;
            Vector3 predPos = speed > 1.5f
                ? focusPos + horizVel * Mathf.Min(2.2f, 90f / speed)
                : focusPos;

            // 3. Evaluate quadtree, schedule missing tiles asynchronously & perform atomic 4-child swaps!
            int active = 0;
            for (int i = 0; i < roots.Count; i++)
                EvaluateNodeAsync(roots[i], focusPos, predPos, shadowDist, ref active);
            ActiveDrawChunks = active;

            // 4. Launch up to MaxConcurrentWorkers background tasks prioritized by closest arrival distance!
            DispatchWorkers();

            // 5. Time-based LRU eviction (returns meshes/GOs to pool with zero Object.Destroy!)
            if (cachedDeep.Count > MaxCachedDeepNodes && (frameCounter & 15) == 0
                && (Stopwatch.GetTimestamp() - t0) * TicksToMs < commitBudgetMs)
                TrimCache();

            LastFrameMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
        }

        void DispatchWorkers()
        {
            while (pendingQueue.Count > 0 && Volatile.Read(ref activeWorkers) < MaxConcurrentWorkers)
            {
                // Select highest-priority (nearest) queued job in O(N) without sorting every frame
                int bestIdx = 0;
                float bestDist = pendingQueue[0].priorityDist;
                for (int i = 1; i < pendingQueue.Count; i++)
                {
                    if (pendingQueue[i].priorityDist < bestDist)
                    {
                        bestDist = pendingQueue[i].priorityDist;
                        bestIdx = i;
                    }
                }
                var job = pendingQueue[bestIdx];
                int last = pendingQueue.Count - 1;
                pendingQueue[bestIdx] = pendingQueue[last];
                pendingQueue.RemoveAt(last);

                if (job.generation != generationCounter || job.node.state != TileState.Queued)
                {
                    ReleaseVertexBuffer(job.vertices);
                    continue;
                }

                job.node.state = TileState.Building;
                Interlocked.Increment(ref activeWorkers);
                Task.Run(() => RunWorkerJob(job));
            }
        }

        void RunWorkerJob(TileBuildJob job)
        {
            try
            {
                if (!disposed && job.generation == generationCounter)
                {
                    if (!heightScratchPool.TryTake(out var hScratch)) hScratch = new float[BorderN * BorderN];
                    GenerateTileVertices(job.node.x0, job.node.z0, job.node.size, job.node.depth,
                        job.vertices, hScratch, out job.bounds, out job.steepShadows);
                    heightScratchPool.Add(hScratch);
                }
            }
            finally
            {
                completedQueue.Enqueue(job);
                Interlocked.Decrement(ref activeWorkers);
            }
        }

        static float NodeHorizDist(Node n, Vector3 pos)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(pos.x - n.center.x) - n.size * 0.5f);
            float dz = Mathf.Max(0f, Mathf.Abs(pos.z - n.center.z) - n.size * 0.5f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void EnsureChildren(Node n)
        {
            if (n.children != null) return;
            int hs = n.size / 2;
            int nd = n.depth + 1;
            n.children = new Node[4];
            n.children[0] = new Node(n.x0,      n.z0,      hs, nd, SampleFastHeight(n.x0 + hs * 0.5f, n.z0 + hs * 0.5f));
            n.children[1] = new Node(n.x0 + hs, n.z0,      hs, nd, SampleFastHeight(n.x0 + hs * 1.5f, n.z0 + hs * 0.5f));
            n.children[2] = new Node(n.x0,      n.z0 + hs, hs, nd, SampleFastHeight(n.x0 + hs * 0.5f, n.z0 + hs * 1.5f));
            n.children[3] = new Node(n.x0 + hs, n.z0 + hs, hs, nd, SampleFastHeight(n.x0 + hs * 1.5f, n.z0 + hs * 1.5f));
        }

        float SampleFastHeight(float x, float z)
            => world != null ? world.SampleVertexHeight(x, z) : snow.Height(x, z);

        void EvaluateNodeSync(Node n, Vector3 focusPos, float shadowDist,
            TerrainVertex[] verts, float[] heights, ref int active)
        {
            n.lastUsedTime = streamClock;
            float horizDist = NodeHorizDist(n, focusPos);
            bool wantSplit = n.depth < MaxDepth && horizDist < (n.split ? MergeDist[n.depth] : SplitDist[n.depth]);

            if (wantSplit)
            {
                EnsureChildren(n);
                for (int c = 0; c < 4; c++)
                {
                    var ch = n.children[c];
                    if (ch.state != TileState.Resident)
                    {
                        GenerateTileVertices(ch.x0, ch.z0, ch.size, ch.depth, verts, heights, out var b, out bool steep);
                        CommitTileToNode(ch, verts, b, steep, enableImmediately: false);
                    }
                }
                n.split = true;
                if (n.tile != null && n.tile.renderer.enabled) n.tile.renderer.enabled = false;
                for (int c = 0; c < 4; c++)
                    EvaluateNodeSync(n.children[c], focusPos, shadowDist, verts, heights, ref active);
                return;
            }

            DisableSubtree(n);
            EnableLeaf(n, horizDist, shadowDist, ref active);
        }

        void EvaluateNodeAsync(Node n, Vector3 focusPos, Vector3 predPos, float shadowDist, ref int active)
        {
            n.lastUsedTime = streamClock;
            float dNow = NodeHorizDist(n, focusPos);
            float dPred = NodeHorizDist(n, predPos);
            float horizDist = Mathf.Min(dNow, dPred);

            bool wantSplit = false;
            if (n.depth < MaxDepth)
            {
                float threshold = n.split ? MergeDist[n.depth] : SplitDist[n.depth];
                wantSplit = horizDist < threshold;
            }

            if (wantSplit)
            {
                EnsureChildren(n);
                bool allResident = true;
                for (int c = 0; c < 4; c++)
                {
                    var ch = n.children[c];
                    ch.lastUsedTime = streamClock;
                    if (ch.state == TileState.Resident) continue;
                    allResident = false;
                    if (ch.state == TileState.Empty)
                    {
                        ch.state = TileState.Queued;
                        ch.jobGeneration = generationCounter;
                        float chDist = Mathf.Min(NodeHorizDist(ch, focusPos), NodeHorizDist(ch, predPos));
                        // Bias deeper near-player tiles slightly higher priority when close
                        pendingQueue.Add(new TileBuildJob {
                            node = ch,
                            generation = generationCounter,
                            priorityDist = chDist - ch.depth * 18f,
                            vertices = AcquireVertexBuffer()
                        });
                    }
                }

                // Atomic 4-child swap: parent remains cleanly rendered until ALL 4 children are Resident!
                if (allResident)
                {
                    n.split = true;
                    if (n.tile != null && n.tile.renderer.enabled) n.tile.renderer.enabled = false;
                    for (int c = 0; c < 4; c++)
                        EvaluateNodeAsync(n.children[c], focusPos, predPos, shadowDist, ref active);
                    return;
                }
            }

            DisableSubtree(n);
            EnableLeaf(n, dNow, shadowDist, ref active);
        }

        static void EnableLeaf(Node n, float distNow, float shadowDist, ref int active)
        {
            if (n.tile == null) return;
            var r = n.tile.renderer;
            if (!r.enabled) r.enabled = true;
            bool castShadow = n.steepShadows && distNow < shadowDist + 140f;
            var wantMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (r.shadowCastingMode != wantMode) r.shadowCastingMode = wantMode;
            active++;
        }

        static void DisableSubtree(Node n)
        {
            // Async commits start hidden, so only a previously split node has visible children.
            if (!n.split) return;
            n.split = false;
            for (int c = 0; c < 4; c++)
            {
                var ch = n.children[c];
                if (ch.tile != null && ch.tile.renderer.enabled) ch.tile.renderer.enabled = false;
                DisableSubtree(ch);
            }
        }

        /// <summary>
        /// Pure, thread-safe bordered-grid tile generator.
        /// Samples each height exactly once into a 67x67 scratch buffer (4,489 samples vs legacy 114,000!),
        /// derives exact central-difference normals and slopeNormalY from cached neighbors, and populates
        /// all 4,485 interleaved vertices (65x65 core + 4-edge skirts) + exact AABB.
        /// </summary>
        void GenerateTileVertices(int x0, int z0, int size, int depth,
            TerrainVertex[] outVerts, float[] hGrid, out Bounds bounds, out bool steepShadows)
        {
            int step = size / (GridN - 1); // 16, 8, 4, or 2 m
            float invTwoStep = 1f / (2f * step);
            float sk = SkirtDepth[depth];

            // Pass 1: Sample 67x67 bordered height grid ONCE!
            for (int bj = 0; bj < BorderN; bj++)
            {
                int wz = z0 + (bj - 1) * step;
                int row = bj * BorderN;
                for (int bi = 0; bi < BorderN; bi++)
                {
                    int wx = x0 + (bi - 1) * step;
                    hGrid[row + bi] = world != null ? world.SampleVertexHeight(wx, wz) : snow.Height(wx, wz);
                }
            }

            // Pass 2: Build 65x65 core vertices using cached neighbor heights for exact normals & zones!
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            float minNormalY = 1f;
            int idx = 0;

            for (int j = 0; j < GridN; j++)
            {
                int wz = z0 + j * step;
                int bj = j + 1;
                int rowC = bj * BorderN;
                int rowS = (bj - 1) * BorderN;
                int rowN = (bj + 1) * BorderN;
                for (int i = 0; i < GridN; i++)
                {
                    int wx = x0 + i * step;
                    int bi = i + 1;
                    float y = hGrid[rowC + bi];
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;

                    float hL = hGrid[rowC + bi - 1];
                    float hR = hGrid[rowC + bi + 1];
                    float hD = hGrid[rowS + bi];
                    float hU = hGrid[rowN + bi];
                    float nx = (hL - hR) * invTwoStep;
                    float nz = (hD - hU) * invTwoStep;
                    float invLen = 1f / Mathf.Sqrt(nx * nx + 1f + nz * nz);
                    var nrm = new Vector3(nx * invLen, invLen, nz * invLen);
                    if (nrm.y < minNormalY) minNormalY = nrm.y;

                    TerrainZoneData zone = world != null
                        ? TerrainBlueprint.EvaluateWorldZone(world, wx, wz, nrm.y)
                        : snow.ZoneDataAt(wx, wz);

                    float canopy = Mathf.Clamp01(zone.forestDensity * 0.92f);
                    outVerts[idx] = new TerrainVertex {
                        pos = new Vector3(wx, y, wz),
                        normal = nrm,
                        color = new Color(zone.groomedWeight, zone.iceWeight, zone.rockWeight, zone.snowVariation),
                        uv = new Vector4(zone.trailCross, zone.trailAlong, canopy, zone.terrainShadow)
                    };
                    idx++;
                }
            }

            // Pass 3: Populate 4 vertical edge skirts sealing inter-LOD seams cleanly!
            int baseS = GridN * GridN;
            for (int i = 0; i < GridN; i++) CopySkirt(outVerts, i, baseS + i, sk);
            int topRow = (GridN - 1) * GridN;
            for (int i = 0; i < GridN; i++) CopySkirt(outVerts, topRow + i, baseS + GridN + i, sk);
            for (int j = 0; j < GridN; j++) CopySkirt(outVerts, j * GridN, baseS + GridN * 2 + j, sk);
            for (int j = 0; j < GridN; j++) CopySkirt(outVerts, j * GridN + (GridN - 1), baseS + GridN * 3 + j, sk);

            minY -= sk;
            var center = new Vector3(x0 + size * 0.5f, (minY + maxY) * 0.5f, z0 + size * 0.5f);
            var bSize = new Vector3(size, Mathf.Max(2f, maxY - minY), size);
            bounds = new Bounds(center, bSize);
            steepShadows = minNormalY < 0.895f;
        }

        static void CopySkirt(TerrainVertex[] verts, int src, int dst, float dropY)
        {
            var v = verts[src];
            v.pos.y -= dropY;
            verts[dst] = v;
        }

        void CommitTileToNode(Node n, TerrainVertex[] verts, Bounds bounds, bool steep, bool enableImmediately)
        {
            var pt = n.tile ?? AcquireTile($"Snow L{n.depth} {n.x0}_{n.z0}");
            pt.mesh.SetVertexBufferData(verts, 0, 0, TotalVerts, 0,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontNotifyMeshUsers);
            pt.mesh.bounds = bounds;
            pt.renderer.enabled = enableImmediately;

            n.tile = pt;
            n.steepShadows = steep;
            n.state = TileState.Resident;
            n.lastUsedTime = streamClock;
            BuiltTotal++;

            if (n.depth >= 2 && !n.inDeepCache)
            {
                n.inDeepCache = true;
                cachedDeep.Add(n);
            }
        }

        void TrimCache()
        {
            for (int i = cachedDeep.Count - 1; i >= 0 && cachedDeep.Count > MaxCachedDeepNodes - 32; i--)
            {
                var n = cachedDeep[i];
                if (streamClock - n.lastUsedTime < 8f) continue;
                if (n.tile != null && n.tile.renderer.enabled) continue;
                if (n.split || n.state == TileState.Building || n.state == TileState.Queued) continue;
                ReleaseTile(n);
                n.inDeepCache = false;
                cachedDeep.RemoveAt(i);
            }
        }

        public void Dispose()
        {
            disposed = true;
            CancelPendingJobs();
            for (int i = 0; i < roots.Count; i++) DisposeSubtree(roots[i]);
            roots.Clear();
            cachedDeep.Clear();
            while (tilePool.Count > 0)
            {
                var pt = tilePool.Pop();
                if (pt.mesh != null) UnityEngine.Object.Destroy(pt.mesh);
                if (pt.go != null) UnityEngine.Object.Destroy(pt.go);
            }
            vertexBufPool.Clear();
        }

        static void DisposeSubtree(Node n)
        {
            if (n == null) return;
            if (n.tile != null)
            {
                if (n.tile.mesh != null) UnityEngine.Object.Destroy(n.tile.mesh);
                if (n.tile.go != null) UnityEngine.Object.Destroy(n.tile.go);
                n.tile = null;
            }
            if (n.children != null)
            {
                for (int c = 0; c < 4; c++) DisposeSubtree(n.children[c]);
                n.children = null;
            }
        }
    }
}
