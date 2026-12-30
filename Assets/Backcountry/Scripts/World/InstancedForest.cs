using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Background-threaded, GPU-instanced, frustum-culled, multi-LOD alpine forest, watertight rocks,
    /// winter understory, pistes, lift towers, moving chairs,
    /// and O(1) cell-partitioned 3D tapered-capsule collision index spanning 8.2 km x 8.2 km!
    /// </summary>
    sealed class InstancedForest : IObstacleField
    {
        sealed class CellBucket
        {
            public int cx, cz;
            public Bounds bounds;
            // Structure-of-Arrays layout keeps hot culling loop compact (13 bytes vs 104-byte struct copy!)
            public readonly List<Vector3> positions = new(128);
            public readonly List<byte> archetypes = new(128);
            public readonly List<float> radii = new(128);
            public readonly List<Matrix4x4> matrices = new(128);
            public readonly List<Vector4> itemParams = new(128);
            public readonly List<byte> lastLod = new(128);
            public readonly SpatialObstacleIndex cellObstacles = new(128, 64);
            public int treeCount;
            public int rockCount;
            public int lastUsedFrame;

            public int Count => positions.Count;

            public CellBucket(int cx, int cz, Vector3 center, float halfSize)
            {
                Reset(cx, cz, center, halfSize);
            }

            public void Reset(int cx, int cz, Vector3 center, float halfSize)
            {
                this.cx = cx;
                this.cz = cz;
                bounds = new Bounds(center, new Vector3(halfSize * 2f, 80f, halfSize * 2f));
                positions.Clear();
                archetypes.Clear();
                radii.Clear();
                matrices.Clear();
                itemParams.Clear();
                lastLod.Clear();
                cellObstacles.Clear();
                treeCount = 0;
                rockCount = 0;
            }

            public void AddItem(in Matrix4x4 matrix, Vector3 position, in Vector4 param, byte archetype, float radius)
            {
                positions.Add(position);
                archetypes.Add(archetype);
                radii.Add(radius);
                matrices.Add(matrix);
                itemParams.Add(param);
                lastLod.Add(255);
            }
        }

        sealed class LiftRopeGroup
        {
            public Bounds bounds;
            public int startIdx;
            public int count;
        }

        const int CellSize = 128;
        const int BatchLimit = 1023;
        const int MaxCellWorkers = 2;
        static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
        // 0..11: 4 trees * 3 visual LODs
        // 12..25: 7 rocks * 2 visual LODs (boulderA/B/C, crag, outcrop, cliffButtress, ridgeSpire)
        // 26..29: sign, shrub, log, CandA
        // 30..37: 4 trees * 2 proxy shadow tiers (LOD1 near, LOD2 mid/far)
        // 38..44: 7 rocks * 1 proxy shadow
        // 45 lift towers, 46 park poles, 47 chairs
        const int SlotCount = 48;
        static readonly int InstanceParamsId = Shader.PropertyToID("_InstanceParams");
        static readonly int LodFadeId = Shader.PropertyToID("_LodFade");
        static readonly int TreeRangeId = Shader.PropertyToID("_BackcountryTreeRange");

        static bool IsRockArchetype(byte arch) => (arch >= 4 && arch <= 8) || arch == 13 || arch == 14;
        static int RockIndex(byte arch) => arch <= 8 ? arch - 4 : (arch == 13 ? 5 : 6);

        readonly Snowfield snow;
        readonly VisualsConfig visuals;
        readonly bool hasForestAssets, hasRockAssets, hasShrubs, hasFallenLogs;
        Mesh parkPoleMesh, chairMesh;
        readonly List<(Vector3 a, Vector3 b, float start, float end)> haulRope = new();
        readonly List<LiftRopeGroup> liftGroups = new(8);

        // Cached LOD mesh references (zero per-frame array allocations!)
        readonly Mesh[,] treeLodMeshes = new Mesh[4, 3];
        readonly Mesh[,] rockLodMeshes = new Mesh[7, 2];

        // Tier A: Persistent global landmarks across the whole 8.2 x 8.2 km range
        readonly List<CellBucket> landmarkBuckets = new(64);
        readonly Dictionary<(int, int), CellBucket> landmarkMap = new();
        readonly SpatialObstacleIndex landmarkObstacles = new(512, 256);
        readonly List<(float x, float z, float rSq)> clearZones = new(160);
        (float x, float z, float rSq)[] clearZoneSnapshot = System.Array.Empty<(float, float, float)>();

        // Tier B: Pooled, background-threaded deterministic 128 m x 128 m streamed cells around the player
        readonly List<CellBucket> streamCells = new(160);
        readonly Dictionary<(int, int), CellBucket> streamMap = new(160);
        readonly ConcurrentBag<CellBucket> cellPool = new();
        readonly ConcurrentQueue<CellBucket> completedCells = new();
        readonly HashSet<(int, int)> inFlightCells = new(128);
        readonly List<(int cx, int cz, float distSq)> pendingCellJobs = new(128);
        int activeCellWorkers;
        volatile bool disposed;

        readonly Plane[] frustum = new Plane[6];
        readonly List<Matrix4x4>[] batchMatrices;
        readonly List<Vector4>[] batchParams;
        readonly List<float>[] batchFades;

        // Size-tiered upload scratch arrays avoid uploading 1023-entry MPB arrays for tiny LOD0 batches!
        readonly Matrix4x4[] uploadMat64 = new Matrix4x4[64];
        readonly Vector4[] uploadPrm64 = new Vector4[64];
        readonly float[] uploadFade64 = new float[64];
        readonly Matrix4x4[] uploadMat256 = new Matrix4x4[256];
        readonly Vector4[] uploadPrm256 = new Vector4[256];
        readonly float[] uploadFade256 = new float[256];
        readonly Matrix4x4[] uploadMatrices = new Matrix4x4[BatchLimit];
        readonly Vector4[] uploadParams = new Vector4[BatchLimit];
        readonly float[] uploadFades = new float[BatchLimit];
        readonly MaterialPropertyBlock mpb = new();
        readonly List<ObstacleVolume> sharedCandidates = new(64);

        int streamFrame;
        int lastCenterCx = int.MinValue, lastCenterCz = int.MinValue;

        public int TreeCount { get; private set; }
        public int RockCount { get; private set; }
        public int LandmarkCount { get; private set; }
        public int ActiveStreamCells => streamCells.Count;
        public int PooledStreamCells => cellPool.Count;
        public int LastFrameCellsBuilt { get; private set; }
        public double LastFrameCellMs { get; private set; }
        public int ObstacleCount => landmarkObstacles.Count;
        public bool EnvTestAreaBuilt { get; private set; }
        public int VisibleLod0Trees { get; private set; }
        public int VisibleLod1Trees { get; private set; }
        public int VisibleLod2Trees { get; private set; }
        public int VisibleRocks { get; private set; }
        public int VisibleTowers { get; private set; }

        public InstancedForest(Snowfield snow, VisualsConfig visuals, Transform parent, Material props)
        {
            this.snow = snow;
            this.visuals = visuals;
            batchMatrices = new List<Matrix4x4>[SlotCount];
            batchParams = new List<Vector4>[SlotCount];
            batchFades = new List<float>[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                batchMatrices[i] = new List<Matrix4x4>(256);
                batchParams[i] = new List<Vector4>(256);
                batchFades[i] = new List<float>(256);
            }

            if (visuals != null)
            {
                hasForestAssets = visuals.HasForestAssets;
                hasRockAssets = visuals.HasRockAssets;
                hasShrubs = visuals.alpineShrub != null;
                hasFallenLogs = visuals.fallenLog != null;
                if (hasForestAssets)
                {
                    CacheTree(0, visuals.spruceTall);
                    CacheTree(1, visuals.spruceBroad);
                    CacheTree(2, visuals.pineWindblown);
                    CacheTree(3, visuals.firSapling);
                }
                if (hasRockAssets)
                {
                    CacheRock(0, visuals.boulderA);
                    CacheRock(1, visuals.boulderB);
                    CacheRock(2, visuals.boulderC.lod0 != null ? visuals.boulderC : visuals.boulderA);
                    CacheRock(3, visuals.crag.lod0 != null ? visuals.crag : visuals.outcrop);
                    CacheRock(4, visuals.outcrop);
                    CacheRock(5, visuals.cliffButtress.lod0 != null ? visuals.cliffButtress : visuals.outcrop);
                    CacheRock(6, visuals.ridgeSpire.lod0 != null ? visuals.ridgeSpire : visuals.crag);
                }
            }

            if (visuals == null || snow.IsPractice) return;
            PopulateGlobalLandmarks(parent, props);
            clearZoneSnapshot = clearZones.ToArray();
        }

        void CacheTree(int a, LodMeshSet set)
        {
            treeLodMeshes[a, 0] = set.lod0;
            treeLodMeshes[a, 1] = set.lod1;
            treeLodMeshes[a, 2] = set.lod2;
        }

        void CacheRock(int a, LodMeshSet set)
        {
            rockLodMeshes[a, 0] = set.lod0;
            rockLodMeshes[a, 1] = set.lod1;
        }

        CellBucket GetLandmarkBucket(Vector3 pos, float pad)
        {
            int cx = Mathf.FloorToInt(pos.x / 256f);
            int cz = Mathf.FloorToInt(pos.z / 256f);
            var key = (cx, cz);
            if (!landmarkMap.TryGetValue(key, out var b))
            {
                b = new CellBucket(cx, cz, pos, pad);
                landmarkMap[key] = b;
                landmarkBuckets.Add(b);
            }
            else
            {
                b.bounds.Encapsulate(pos + new Vector3(pad, pad, pad));
                b.bounds.Encapsulate(pos - new Vector3(pad, pad, pad));
            }
            return b;
        }

        static void RegisterTreeTrunkCollider(SpatialObstacleIndex target, Matrix4x4 mat, byte archetype, float scale)
        {
            float h = archetype == 0 ? 15.5f : archetype == 1 ? 12.2f : archetype == 2 ? 9.2f : 4.2f;
            float rBase = archetype == 3 ? 0.14f : 0.27f;
            float rTop = rBase * 0.42f;
            Vector3 worldA = mat.MultiplyPoint3x4(new Vector3(0f, -0.4f, 0f));
            Vector3 worldB = mat.MultiplyPoint3x4(new Vector3(0f, h, 0f));
            target.AddCapsule(worldA, worldB, rBase * scale, rTop * scale, ObstacleKind.TreeTrunk);
        }

        static void RegisterRockCollider(SpatialObstacleIndex target, Matrix4x4 mat, byte rockArchetype, Vector3 scaleVec)
        {
            float avgScale = (scaleVec.x + scaleVec.y + scaleVec.z) / 3f;
            Vector3 Pt(float lx, float ly, float lz) => mat.MultiplyPoint3x4(new Vector3(lx, ly, lz));

            switch (rockArchetype)
            {
                case 4:
                    target.AddCapsule(Pt(-0.45f, 0.35f, -0.25f), Pt(0.45f, 0.55f, 0.25f),
                        0.92f * avgScale, 0.88f * avgScale, ObstacleKind.Rock);
                    break;
                case 5:
                    target.AddCapsule(Pt(-0.70f, 0.35f, -0.30f), Pt(0.70f, 0.55f, 0.35f),
                        1.08f * avgScale, 0.96f * avgScale, ObstacleKind.Rock);
                    break;
                case 6:
                    target.AddCapsule(Pt(-0.35f, 0.28f, -0.20f), Pt(0.35f, 0.42f, 0.20f),
                        0.76f * avgScale, 0.72f * avgScale, ObstacleKind.Rock);
                    break;
                case 7:
                    target.AddCapsule(Pt(-0.85f, 0.45f, 0.25f), Pt(0.85f, 0.50f, -0.25f),
                        1.35f * avgScale, 1.30f * avgScale, ObstacleKind.Rock);
                    target.AddCapsule(Pt(0f, 0.65f, 0f), Pt(0f, 2.55f, 0f),
                        1.30f * avgScale, 0.78f * avgScale, ObstacleKind.Rock);
                    break;
                case 8:
                    target.AddCapsule(Pt(-2.45f, 0.55f, 0.35f), Pt(2.45f, 0.65f, -0.35f),
                        1.85f * avgScale, 1.75f * avgScale, ObstacleKind.Rock);
                    target.AddCapsule(Pt(-1.05f, 0.45f, -1.25f), Pt(1.15f, 0.55f, 1.25f),
                        1.55f * avgScale, 1.50f * avgScale, ObstacleKind.Rock);
                    target.AddCapsule(Pt(0.15f, 1.45f, 0.15f), Pt(0.25f, 2.85f, 0.15f),
                        1.65f * avgScale, 1.15f * avgScale, ObstacleKind.Rock);
                    break;
                case 13: // Monumental AlpineCliffButtress (~27 m): hug solid granite core tightly, zero invisible air balloons!
                    target.AddCapsule(Pt(-5.8f, 1.2f, 0.2f), Pt(5.8f, 1.2f, 0.2f),
                        3.15f * avgScale, 3.15f * avgScale, ObstacleKind.Rock);
                    target.AddCapsule(Pt(0.0f, 1.0f, 0.2f), Pt(0.0f, 7.6f, 0.5f),
                        3.55f * avgScale, 2.35f * avgScale, ObstacleKind.Rock);
                    break;
                case 14: // Jagged AlpineRidgeSpire (~24 m): tight core hugging rock ridge teeth
                    target.AddCapsule(Pt(-5.2f, 1.0f, 0.0f), Pt(5.2f, 1.0f, 0.0f),
                        2.55f * avgScale, 2.55f * avgScale, ObstacleKind.Rock);
                    target.AddCapsule(Pt(0.0f, 1.2f, 0.0f), Pt(0.0f, 8.8f, 0.0f),
                        2.75f * avgScale, 1.45f * avgScale, ObstacleKind.Rock);
                    break;
            }
        }

        static void RegisterFallenLogCollider(SpatialObstacleIndex target, Matrix4x4 mat, float scale)
        {
            Vector3 a = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f, -2.15f));
            Vector3 b = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f,  2.15f));
            target.AddCapsule(a, b, 0.27f * scale, 0.20f * scale, ObstacleKind.FallenLog);
        }

        void AddLandmark(float x, float z, byte arch, float yawDeg, float scale = 1f, Vector4? tint = null, float yOffset = 0f)
        {
            float y = snow.Height(x, z) + yOffset;
            var pos = new Vector3(x, y, z);
            var rot = Quaternion.Euler(0f, yawDeg, 0f);
            var mat = Matrix4x4.TRS(pos, rot, Vector3.one * scale);
            float pad = arch == 17 ? 18f : arch == 20 ? 4f : 12f;
            GetLandmarkBucket(pos, pad * scale).AddItem(mat, pos, tint ?? Vector4.one, arch, pad * scale);

            if (arch == 17)
            {
                landmarkObstacles.AddCapsule(pos - Vector3.up * 0.6f, pos + Vector3.up * 14.5f, 0.98f, 0.42f, ObstacleKind.LiftTower);
                clearZones.Add((x, z, 49f));
            }
            else if (arch == 9)
            {
                landmarkObstacles.AddCapsule(pos + Vector3.down * 0.2f, pos + Vector3.up * 2.2f, 0.14f, 0.14f, ObstacleKind.SignPost);
                clearZones.Add((x, z, 25f));
            }
            else if (arch < 4)
                RegisterTreeTrunkCollider(landmarkObstacles, mat, arch, scale);
            LandmarkCount++;
        }

        bool IsInClearZone(float x, float z)
        {
            var zones = clearZoneSnapshot;
            for (int i = 0; i < zones.Length; i++)
            {
                var c = zones[i];
                float dx = x - c.x, dz = z - c.z;
                if (dx * dx + dz * dz < c.rSq) return true;
            }
            var spawns = TerrainBlueprint.Spawns;
            for (int i = 0; i < spawns.Length; i++)
            {
                float dx = x - spawns[i].x, dz = z - spawns[i].z;
                if (dx * dx + dz * dz < 64f) return true;
            }
            return false;
        }

        static Mesh BuildParkPoleMesh()
        {
            // Clean 2.5 m flexible alpine terrain-park gate pole (safety-amber glowing beacon band over dark slate shaft)
            var verts = new List<Vector3>(32);
            var norms = new List<Vector3>(32);
            var uvs = new List<Vector2>(32);
            var cols = new List<Color>(32);
            var tris = new List<int>(96);

            void AddRingBand(float y0, float y1, float r0, float r1, Color col)
            {
                const int segs = 6;
                int baseIdx = verts.Count;
                for (int s = 0; s < segs; s++)
                {
                    float a = s * Mathf.PI * 2f / segs;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var n = new Vector3(ca, 0f, sa);
                    verts.Add(new Vector3(ca * r0, y0, sa * r0));
                    norms.Add(n); uvs.Add(new Vector2(s / (float)segs, 0f)); cols.Add(col);
                    verts.Add(new Vector3(ca * r1, y1, sa * r1));
                    norms.Add(n); uvs.Add(new Vector2(s / (float)segs, 1f)); cols.Add(col);
                }
                for (int s = 0; s < segs; s++)
                {
                    int ns = (s + 1) % segs;
                    int a = baseIdx + s * 2, b = a + 1;
                    int c = baseIdx + ns * 2, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            // Dark anodized lower pole + vivid safety-orange alpine freestyle top sleeve + top cap
            AddRingBand(-0.35f, 1.35f, 0.085f, 0.072f, new Color(0.16f, 0.19f, 0.24f, 0.12f));
            AddRingBand( 1.35f, 2.45f, 0.078f, 0.068f, new Color(0.98f, 0.42f, 0.08f, 0.96f));
            AddRingBand( 2.45f, 2.55f, 0.068f, 0.005f, new Color(1.00f, 0.62f, 0.18f, 0.98f));

            var m = new Mesh { name = "ParkMarkerPole" };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        void PopulateGlobalLandmarks(Transform parent, Material props)
        {
            parkPoleMesh = BuildParkPoleMesh();

            // 1. Preserve the EXACT seeded regression test trunk at (-103.6993, -30.5595) for RunTests.SeededTrunkStopsRun!
            {
                float tx = -103.6993f, tz = -30.5595f;
                float ty = snow.Height(tx, tz) - 0.12f;
                var pos = new Vector3(tx, ty, tz);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, 34f, 0f), Vector3.one * 0.95f);
                GetLandmarkBucket(pos, 16f).AddItem(mat, pos, new Vector4(0.98f, 1.0f, 0.98f, 0.92f), 1, 6f);
                RegisterTreeTrunkCollider(landmarkObstacles, mat, 1, 0.95f);
                TreeCount++;
            }

            if (visuals.liftTower && visuals.alpineBuilding)
            {
                void AddParkGate(float cx, float z, float halfSpan)
                {
                    AddLandmark(cx - halfSpan, z, 20, 0f, 1.0f);
                    AddLandmark(cx + halfSpan, z, 20, 0f, 1.0f);
                }
                // Cascade Terrain Park: 3 progression tabletop kickers + rollers + halfpipe coping walls
                float[] cascadeKickerZ = { 2595f, 2785f, 3010f };
                float[] cascadeKickerW = { 10.6f, 11.2f, 12.2f };
                for (int k = 0; k < cascadeKickerZ.Length; k++)
                {
                    float kz = cascadeKickerZ[k];
                    float tz = Mathf.Clamp01((kz - 2480f) / 760f);
                    float c = 440f + 22f * Mathf.Sin(tz * Mathf.PI * 1.5f);
                    AddParkGate(c - 22f, kz, cascadeKickerW[k]);        // Launch lip gate
                    AddParkGate(c - 22f, kz + 14f, cascadeKickerW[k]);  // Landing zone gate
                }
                for (float pz = 2620f; pz <= 3060f; pz += 110f)
                {
                    float tz = Mathf.Clamp01((pz - 2480f) / 760f);
                    float c = 440f + 22f * Mathf.Sin(tz * Mathf.PI * 1.5f);
                    AddParkGate(c + 40f, pz, 12.5f);                    // Halfpipe deck wall poles
                }
                // Silverhorn Progression Park: 2 tabletop kickers
                foreach (float kz in new[] { 2715f, 2910f })
                {
                    float tz = Mathf.Clamp01((kz - 2620f) / 560f);
                    float c = 2020f + 22f * Mathf.Sin(tz * Mathf.PI * 1.5f);
                    AddParkGate(c - 15f, kz, 9.2f);
                }

                chairMesh = BuildChair();
                if (snow.World?.Plan.lifts != null)
                    foreach (var lift in snow.World.Plan.lifts) BuildLift(lift, parent, props);
            }

            // 3. Trail Junction Wooden Signposts (classic 5 Juniper signs strictly outside |x|<14 m + open-world junctions)
            if (visuals.alpineSign && visuals.alpineWood)
            {
                (float x, float z, float yaw)[] signs = {
                    (TerrainBlueprint.MainTrailX(14f) + 17.5f, 14f, -22f),
                    (TerrainBlueprint.MainTrailX(185f) - 21.5f, 185f, 28f),
                    (TerrainBlueprint.MainTrailX(225f) + 18.5f, 225f, -35f),
                    (TerrainBlueprint.MainTrailX(725f) + 18.5f, 725f, -24f),
                    (TerrainBlueprint.MainTrailX(1105f) - 18.5f, 1105f, 18f),
                    // Expanded open-world trail & summit wayfinding signposts
                    (20f, -720f, -15f), (-1505f, -860f, 20f), (2440f, -210f, -18f),
                    (1495f, 1405f, -25f), (-945f, 2205f, 25f), (-2640f, 640f, 18f),
                    (468f, 2475f, -20f), (2048f, 2610f, -20f), (44f, 1425f, 12f),
                    (208f, 2540f, -18f), (155f, 4120f, -10f), (2215f, 1985f, 15f),
                    (2295f, 4345f, -22f), (-2125f, 4545f, 32f), (-760f, 1635f, 18f),
                    (995f, 1170f, -12f), (152f, 5095f, 180f), (-125f, 4965f, 35f)
                };
                foreach (var (sx, sz, syaw) in signs)
                {
                    // Guard unsteered classic smoke corridor (x ~ 0, z in [-20..1310]) against any signpost collision
                    if (sz > -20f && sz < 1310f && Mathf.Abs(sx) < 12f) continue;
                    AddLandmark(sx, sz, 9, syaw, 1.0f);
                }
            }

            // 4. Persistent Monumental 3D Granite Cliff Buttresses & Jagged Ridge Spires across steep mountain walls!
            //    Gives sheer mountain faces (Juniper East Wall, Glacier Horn, West Bowl headwall, Silverhorn) real
            //    jutting 3D granite silhouettes & cast shadows visible out to 1.38 km (instead of flat painted ramps!).
            if (hasRockAssets)
            {
                clearZoneSnapshot = clearZones.ToArray();
                PopulateGlobalCliffFormations();
            }
        }

        void PopulateGlobalCliffFormations()
        {
            var rng = new System.Random(90421);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            // Tight 26 m geological scan hits sheer 40 m cliff faces (like Juniper East Wall) and steep alpine horns
            // cleanly, interlocking 30-52 m 3D granite buttresses & jagged ridge spires across walls and skylines!
            const float step = 26f;
            float minX = snow.MinX + 120f, maxX = snow.MaxX - 120f;
            float minZ = snow.MinZ + 120f, maxZ = snow.MaxZ - 120f;

            for (float gz = minZ; gz < maxZ; gz += step)
            for (float gx = minX; gx < maxX; gx += step)
            {
                float x = gx + R(-9.5f, 9.5f);
                float z = gz + R(-9.5f, 9.5f);

                // Strictly keep all trails, classic Juniper corridor, EnvTestArea, villages, parks & spawns open!
                if (z > -60f && z < 1360f && Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) < 38f) continue;
                if (Mathf.Abs(x) < 75f && z > 1255f && z < 1410f) continue;
                if (IsInClearZone(x, z)) continue;

                var zone = snow.ZoneDataAt(x, z);
                if (zone.trailId != 0 || zone.groomedWeight > 0.04f || zone.isVillagePlaza || zone.isTerrainPark) continue;

                Vector3 n = snow.Normal(x, z);
                float ny = n.y;
                if (ny > 0.76f) continue;

                // Catch both exposed rock walls AND sheer upper cliff rims (ny < 0.62 even where rock mask tapers!)
                bool hasCliffFace = (zone.rockWeight > 0.24f && ny < 0.74f) || ny < 0.58f;
                if (!hasCliffFace) continue;

                // Measure local ridge convexity / skyline rim curvature (22 m ring)
                float h0 = snow.Height(x, z);
                float hAvg = 0.25f * (snow.Height(x + 22f, z) + snow.Height(x - 22f, z)
                                    + snow.Height(x, z + 22f) + snow.Height(x, z - 22f));
                float crest = h0 - hAvg;

                float geoBand = TerrainBlueprint.Perlin2D(x * 0.011f + 23f, z * 0.011f - 41f);
                Vector3 horizOut = new Vector3(n.x, 0f, n.z);
                if (horizOut.sqrMagnitude < 1e-4f) horizOut = Vector3.forward;
                else horizOut.Normalize();

                bool isRidgeCrest = crest > 0.85f && (zone.rockWeight > 0.18f || ny < 0.68f);
                bool isUltraSheer = ny < 0.48f;
                bool isVerySteep = ny < 0.58f;
                bool isSheerCliff = ny < 0.70f && (zone.rockWeight > 0.30f || ny < 0.58f);
                if (!isRidgeCrest && !isSheerCliff) continue;

                // Denser interlocking formations on ultra-sheer walls & skyline crests so cliffs read as solid jagged 3D rock!
                float prob = isUltraSheer
                    ? 0.84f
                    : (isRidgeCrest
                        ? (0.54f + 0.36f * geoBand)
                        : (isVerySteep ? (0.48f + 0.38f * geoBand) : (0.18f + 0.34f * geoBand)));
                if (rng.NextDouble() > prob) continue;

                byte arch = isRidgeCrest ? (byte)14 : (byte)13;
                float sc = isRidgeCrest
                    ? R(1.12f, 1.88f)
                    : (isUltraSheer ? R(1.38f, 2.25f) : (isVerySteep ? R(1.22f, 1.96f) : R(0.95f, 1.54f)));
                Quaternion rot;
                Vector3 pos;
                Vector3 scaleVec;

                // Tilt partially toward the cliff slope normal so the entire rock bottom & back buries 100% inside
                // sheer 55-70 deg walls with ZERO overhanging flat undersides!
                Quaternion slopeTilt = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, isUltraSheer ? 0.48f : 0.36f));

                if (arch == 14)
                {
                    // Jagged Teton AlpineRidgeSpire crowning cliff rims & sharp peaks!
                    Vector3 strike = new Vector3(-horizOut.z, 0f, horizOut.x);
                    if (rng.NextDouble() < 0.5) strike = -strike;
                    rot = slopeTilt * Quaternion.LookRotation(strike, Vector3.up)
                        * Quaternion.Euler(R(-6f, 6f), R(-20f, 20f), R(-8f, 8f));
                    pos = new Vector3(x, h0 - 5.4f * sc, z) - horizOut * (3.2f * sc);
                    scaleVec = new Vector3(sc * R(0.95f, 1.34f), sc * R(0.96f, 1.42f), sc * R(0.92f, 1.24f));
                }
                else
                {
                    // Monumental interlocking AlpineCliffButtress jutting out of sheer mountain walls!
                    rot = slopeTilt * Quaternion.LookRotation(-horizOut, Vector3.up)
                        * Quaternion.Euler(R(-4f, 8f), R(-18f, 18f), R(-6f, 6f));
                    pos = new Vector3(x, h0 - 5.2f * sc, z) - horizOut * (6.8f * sc);
                    scaleVec = new Vector3(sc * R(1.06f, 1.48f), sc * R(0.96f, 1.36f), sc * R(0.96f, 1.26f));
                }

                var mat = Matrix4x4.TRS(pos, rot, scaleVec);
                // Negative W disables bottom ground-snow skirt on wall-embedded cliff buttresses (only top snow ledges!)
                var param = new Vector4(R(0.90f, 1.10f), R(0.90f, 1.10f), R(0.92f, 1.12f), -R(0.50f, 0.96f));
                float radius = 22f * sc;
                var bucket = GetLandmarkBucket(pos, radius);
                bucket.AddItem(mat, pos, param, arch, radius);
                RegisterRockCollider(landmarkObstacles, mat, arch, scaleVec);
                RockCount++;
            }
        }

        static Mesh BuildChair()
        {
            var chair = new MeshBuilder();
            Color steel = new(0.075f, 0.098f, 0.12f, 0.1f);
            Color seat = new(0.72f, 0.12f, 0.035f, 0.1f);
            chair.Tube(Vector3.zero, new Vector3(0, -1.5f, -0.5f), 0.065f, 0.05f, steel, 6);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 corner = new(1.12f * side, -1.7f, -0.5f);
                chair.Tube(new Vector3(0, -1.5f, -0.5f), corner, 0.05f, 0.05f, steel, 5);
                chair.Tube(corner, corner + Vector3.down * 1.15f, 0.05f, 0.05f, steel, 5);
            }
            chair.Tube(new(-1.18f, -2.85f, 0), new(1.18f, -2.85f, 0), 0.13f, 0.13f, steel, 6, 4f);
            chair.Tube(new(-1.18f, -2.50f, -0.45f), new(1.18f, -2.50f, -0.45f), 0.30f, 0.30f, seat, 6, 0.35f);
            return chair.Build("Lift chair");
        }

        void BuildLift(WorldLiftMeta lift, Transform parent, Material props)
        {
            if (lift.start == null || lift.end == null || lift.start.Length < 2 || lift.end.Length < 2) return;
            Vector3 a = new(lift.start[0], 0, lift.start[1]), b = new(lift.end[0], 0, lift.end[1]);
            Vector3 along = (b - a).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, along);
            float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
            var rope = new MeshBuilder();
            Color cable = new(0.045f, 0.057f, 0.065f);
            const float radius = 3.35f;
            var supports = new List<Vector3>();
            Vector3 Support(float t)
            {
                Vector3 p = Vector3.Lerp(a, b, t);
                p.y = snow.Height(p.x, p.z) + 14.1f;
                return p;
            }

            // Split spans over convex terrain so the haul rope clears the snow.
            void Span(Vector3 start, Vector3 end)
            {
                var mid = (start + end) * 0.5f;
                if ((end - start).sqrMagnitude > 30 * 30 && mid.y < snow.Height(mid.x, mid.z) + 10f
                    && !(mid.z > -20 && mid.z < 1310 && Mathf.Abs(mid.x - TerrainBlueprint.MainTrailX(mid.z)) < 26f))
                {
                    mid.y = snow.Height(mid.x, mid.z) + 14.1f;
                    Span(start, mid);
                    Span(mid, end);
                    return;
                }
                supports.Add(end);
            }
            supports.Add(Support(0));
            int spans = Mathf.Clamp(lift.towers + 1, 5, 25);
            for (int i = 1; i <= spans; i++) Span(supports[^1], Support(i / (float)spans));
            foreach (var p in supports) AddLandmark(p.x, p.z, 17, yaw);

            int first = haulRope.Count;
            float distance = 0;
            Vector3 previous = supports[0] + side * radius;
            void Link(Vector3 p)
            {
                float next = distance + Vector3.Distance(previous, p);
                rope.Tube(previous, p, 0.046f, 0.046f, cable, 4);
                haulRope.Add((previous, p, distance, next));
                previous = p;
                distance = next;
            }
            // Both directions share the same sampled cable with semicircular returns.
            for (int dir = 1; dir >= -1; dir -= 2)
            {
                int i = dir > 0 ? 0 : supports.Count - 1;
                for (; i + dir >= 0 && i + dir < supports.Count; i += dir)
                {
                    var from = supports[i];
                    var to = supports[i + dir];
                    float sag = Mathf.Min(2.4f, Vector3.Distance(from, to) * 0.014f);
                    for (int j = 1; j <= 6; j++)
                    {
                        float t = j / 6f;
                        Link(Vector3.Lerp(from, to, t) + side * (dir * radius) - Vector3.up * (4f * sag * t * (1 - t)));
                    }
                }
                var wheel = supports[i];
                rope.Tube(wheel - Vector3.up * 0.16f, wheel + Vector3.up * 0.16f, radius, radius, cable, 16);
                for (int j = 1; j <= 12; j++)
                {
                    float angle = Mathf.PI * j / 12;
                    Link(wheel + (side * Mathf.Cos(angle) + along * Mathf.Sin(angle)) * (dir * radius));
                }
            }
            // Fit a whole number of chairs around each loop so none pop at the return wheel.
            float scale = 62f * Mathf.Round(distance / 62f) / distance;
            var groupBounds = new Bounds(haulRope[first].a, Vector3.zero);
            for (int i = first; i < haulRope.Count; i++)
            {
                var span = haulRope[i];
                haulRope[i] = (span.a, span.b, span.start * scale, span.end * scale);
                groupBounds.Encapsulate(span.a);
                groupBounds.Encapsulate(span.b);
            }
            groupBounds.Expand(12f);
            liftGroups.Add(new LiftRopeGroup { bounds = groupBounds, startIdx = first, count = haulRope.Count - first });
            rope.Create($"Piste lift {lift.name}", parent, props, false);
        }

        static int HashCell(int cx, int cz, int salt)
        {
            unchecked
            {
                int h = cx * 374761393 + cz * 668265263 + salt * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return h ^ (h >> 16);
            }
        }

        CellBucket AcquireBucket(int cx, int cz, Vector3 center, float halfSize)
        {
            if (cellPool.TryTake(out var b))
            {
                b.Reset(cx, cz, center, halfSize);
                return b;
            }
            return new CellBucket(cx, cz, center, halfSize);
        }

        CellBucket BuildStreamCell(int cx, int cz, int stampedFrame)
        {
            float x0 = cx * CellSize;
            float z0 = cz * CellSize;
            float x1 = x0 + CellSize;
            float z1 = z0 + CellSize;
            float midX = x0 + CellSize * 0.5f;
            float midZ = z0 + CellSize * 0.5f;
            var bucket = AcquireBucket(cx, cz, new Vector3(midX, snow.Height(midX, midZ), midZ), CellSize * 0.5f + 16f);
            bucket.lastUsedFrame = stampedFrame;

            if (x1 <= snow.MinX + 16f || x0 >= snow.MaxX - 16f || z1 <= snow.MinZ + 16f || z0 >= snow.MaxZ - 16f)
                return bucket;

            // --- 1. Multi-Age Elevation-Aware Conifer Forest ---
            var rng = new System.Random(HashCell(cx, cz, 8713));
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            void AddTree(float x, float z, byte archetype, float scale, float yaw, float tiltDeg, float snowLoad)
            {
                // Guarantee clean navigable spacing between tree trunks so two trunks NEVER form an impossible skier trap!
                if (bucket.cellObstacles.HasObstacleWithin(x, z, 2.25f)) return;
                float y = snow.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var rot = Quaternion.Euler(Range(-tiltDeg, tiltDeg), yaw, Range(-tiltDeg, tiltDeg));
                var mat = Matrix4x4.TRS(pos, rot, new Vector3(scale * Range(0.92f, 1.09f), scale, scale * Range(0.92f, 1.09f)));
                var tint = new Vector4(Range(0.84f, 1.12f), Range(0.88f, 1.14f), Range(0.86f, 1.15f), snowLoad);
                bucket.AddItem(mat, pos, tint, archetype, 6f * scale);
                bucket.bounds.Encapsulate(pos + new Vector3(0f, 18f * scale, 0f));
                bucket.bounds.Encapsulate(pos - new Vector3(0f, 2f, 0f));
                RegisterTreeTrunkCollider(bucket.cellObstacles, mat, archetype, scale);
                bucket.treeCount++;
            }

            const float spacing = CellSize / 17f;
            for (float gz = z0 + spacing * 0.5f; gz < z1; gz += spacing)
            for (float gx = x0 + spacing * 0.5f; gx < x1; gx += spacing)
            {
                float x = gx + Range(-spacing * 0.48f, spacing * 0.48f);
                float z = gz + Range(-spacing * 0.48f, spacing * 0.48f);
                if (x < snow.MinX + 20f || x > snow.MaxX - 20f || z < snow.MinZ + 20f || z > snow.MaxZ - 20f) continue;

                // Keep classic Juniper Boulevard centerline regression corridor & all trail junctions clear!
                if (Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) < 16f && z > -25f && z < 1310f) continue;
                if (IsInClearZone(x, z)) continue;

                var zone = snow.ZoneDataAt(x, z);
                if (zone.isVillagePlaza || zone.isTerrainPark || zone.forestDensity < 0.08f) continue;

                // Abandoned-resort trail reclamation: keep every trail centerline & classic Juniper corridor 100% open,
                // while allowing sparse young saplings to creep naturally onto weathered outer piste margins!
                bool inClassicCorridor = z >= -25f && z <= 1320f
                    && (Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) <= 28f || Mathf.Abs(x) <= 16f);
                bool reclaimedEdge = !inClassicCorridor && zone.groomedWeight >= 0.08f && zone.groomedWeight <= 0.30f;
                if ((zone.groomedWeight > 0.14f || zone.trailId != 0) && !reclaimedEdge) continue;

                float grove = TerrainBlueprint.Perlin2D(x * 0.034f + 123f, z * 0.034f + 41f);
                float clearing = TerrainBlueprint.Perlin2D(x * 0.014f - 57f, z * 0.014f + 91f);
                // Natural irregular forest clusters & sunlit glade pockets (never uniform grids!)
                float cluster = Mathf.Clamp01((grove * 0.65f + clearing * 0.35f - 0.14f) * 1.45f);
                float prob = reclaimedEdge
                    ? zone.forestDensity * (0.14f + 0.24f * cluster)
                    : zone.forestDensity * (0.34f + 1.05f * cluster);
                if (rng.NextDouble() > prob) continue;

                float elevAsl = WorldData.ElevDatum + snow.Height(x, z);
                bool nearEdge = zone.forestDensity < 0.36f || reclaimedEdge;
                bool highSubalpine = elevAsl > 2960f;
                bool lowerValley = elevAsl < 2280f;

                byte archetype;
                float scale;
                float rPick = Range(0f, 1f);
                if (reclaimedEdge)
                {
                    // Young encroaching fir saplings reclaiming the edges of forgotten resort runs
                    archetype = 3;
                    scale = Range(0.58f, 0.96f);
                }
                else if (highSubalpine && rPick < 0.56f)
                {
                    archetype = 2; // PineWindblown near treeline & bowl rims
                    scale = Range(0.74f, 1.18f);
                }
                else if (nearEdge && rPick < 0.44f)
                {
                    archetype = 3; // FirSapling along natural glade borders
                    scale = Range(0.72f, 1.22f);
                }
                else if (rPick < 0.48f)
                {
                    archetype = 0; // SpruceTall (taller in lush lower valleys!)
                    scale = lowerValley ? Range(0.88f, 1.38f) : Range(0.78f, 1.24f);
                }
                else if (rPick < 0.85f)
                {
                    archetype = 1; // SpruceBroad
                    scale = lowerValley ? Range(0.82f, 1.28f) : Range(0.74f, 1.20f);
                }
                else
                {
                    archetype = 3;
                    scale = Range(0.76f, 1.18f);
                }

                float snowLoad = highSubalpine ? Range(0.48f, 0.86f) : Range(0.80f, 1.18f);
                AddTree(x, z, archetype, scale, Range(0f, 360f), archetype == 2 ? 6f : 3.2f, snowLoad);

                // Organic small companion cluster (sapling or twin spruce) for natural forest rhythm
                if (!nearEdge && rng.NextDouble() < 0.22f)
                {
                    float a = Range(0f, Mathf.PI * 2f);
                    float d = Range(2.8f, 4.9f);
                    float cx2 = x + Mathf.Cos(a) * d;
                    float cz2 = z + Mathf.Sin(a) * d;
                    var z2 = snow.ZoneDataAt(cx2, cz2);
                    if (!IsInClearZone(cx2, cz2) && z2.trailId == 0 && z2.forestDensity > 0.08f && z2.groomedWeight < 0.14f)
                        AddTree(cx2, cz2, rng.NextDouble() < 0.65 ? (byte)3 : (byte)1,
                            Range(0.66f, 1.04f), Range(0f, 360f), 4f, Range(0.82f, 1.15f));
                }
            }

            // --- 2. Geologically Grounded Alpine Outcrops, Crags & Gravity-Fed Talus Boulder Aprons ---
            // NO random isolated boulders floating in open snow bowls or stuck like pimples on smooth mountain tops!
            var rockRng = new System.Random(HashCell(cx, cz, 17887));
            float RRange(float a, float b) => Mathf.Lerp(a, b, (float)rockRng.NextDouble());

            void AddRock(float x, float z, byte rockType, float sc, Vector3 n, bool alignToSlope)
            {
                float y = snow.Height(x, z);
                float sink = (rockType >= 8 ? 1.15f : (rockType == 7 ? 0.62f : 0.24f)) * sc;
                Vector3 horizOut = new Vector3(n.x, 0f, n.z);
                bool hasSlope = horizOut.sqrMagnitude > 1e-4f;
                if (hasSlope) horizOut.Normalize();
                Vector3 pushIn = alignToSlope && hasSlope ? -horizOut * ((rockType >= 8 ? 1.6f : 0.65f) * sc) : Vector3.zero;
                var pos = new Vector3(x, y - sink, z) + pushIn;
                Quaternion rot = alignToSlope && hasSlope
                    ? Quaternion.LookRotation(-horizOut, Vector3.up) * Quaternion.Euler(RRange(-6f, 8f), RRange(-24f, 24f), RRange(-6f, 6f))
                    : Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.34f))
                      * Quaternion.Euler(RRange(-6f, 6f), RRange(0f, 360f), RRange(-6f, 6f));
                var scaleVec = new Vector3(sc * RRange(0.84f, 1.24f), sc * RRange(0.84f, 1.20f), sc * RRange(0.84f, 1.24f));
                var mat = Matrix4x4.TRS(pos, rot, scaleVec);
                var param = new Vector4(RRange(0.84f, 1.12f), RRange(0.85f, 1.10f), RRange(0.88f, 1.14f), RRange(0.60f, 1.08f));
                if (alignToSlope) param.w = -param.w;
                float boundPad = (rockType == 8 ? 11.5f : rockType == 7 ? 7.5f : 4.5f) * sc;
                bucket.AddItem(mat, pos, param, rockType, boundPad * 0.65f);
                bucket.bounds.Encapsulate(pos + Vector3.up * (boundPad * 0.7f));
                RegisterRockCollider(bucket.cellObstacles, mat, rockType, scaleVec);
                bucket.rockCount++;
            }

            if (hasRockAssets)
            {
                float rSpace = 24f;
                for (float gz = z0 + 12f; gz < z1; gz += rSpace)
                for (float gx = x0 + 12f; gx < x1; gx += rSpace)
                {
                    float x = gx + RRange(-rSpace * 0.44f, rSpace * 0.44f);
                    float z = gz + RRange(-rSpace * 0.44f, rSpace * 0.44f);
                    if (Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) < 22f && z > -25f && z < 1320f) continue;
                    if (Mathf.Abs(x) < 62f && z > 1270f && z < 1390f) continue;
                    if (IsInClearZone(x, z)) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.trailId != 0 || zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.10f) continue;

                    Vector3 n = snow.Normal(x, z);
                    float ny = n.y;
                    Vector3 horizOut = new Vector3(n.x, 0f, n.z);
                    float hLen = horizOut.magnitude;
                    Vector3 uphillDir = hLen > 0.05f ? -horizOut / hLen : Vector3.back;

                    // Sample 16 m uphill to detect real gravity-fed talus aprons beneath steep rocky cliffs!
                    float ux = x + uphillDir.x * 16f;
                    float uz = z + uphillDir.z * 16f;
                    var upZone = snow.ZoneDataAt(ux, uz);
                    float upNy = snow.NormalY(ux, uz);

                    float cluster = TerrainBlueprint.Perlin2D(x * 0.022f + 71f, z * 0.022f - 19f);

                    // Zone A: Stepped Granite Outcrops & Jagged Crags along rocky ridges, rims & couloir shoulders
                    if (zone.rockWeight > 0.24f && ny < 0.84f && cluster > 0.38f)
                    {
                        if (rockRng.NextDouble() > 0.46f) continue;
                        bool large = rockRng.NextDouble() < 0.48;
                        byte rockType = large ? (byte)8 : (byte)7;
                        float sc = large ? RRange(0.76f, 1.32f) : RRange(0.74f, 1.28f);
                        AddRock(x, z, rockType, sc, n, alignToSlope: true);

                        // Grounded talus scree blocks nestled directly at the downhill foot of the outcrop (NOT on top!)
                        if (ny > 0.72f && rockRng.NextDouble() < 0.62)
                        {
                            int nTalus = rockRng.Next(2, 4);
                            for (int t = 0; t < nTalus; t++)
                            {
                                float spread = RRange(-0.9f, 0.9f);
                                Vector3 sideDir = new Vector3(-uphillDir.z, 0f, uphillDir.x);
                                float distOut = (large ? RRange(5.2f, 9.0f) : RRange(3.2f, 5.8f)) * sc;
                                float cx2 = x - uphillDir.x * distOut + sideDir.x * (spread * distOut * 0.65f);
                                float cz2 = z - uphillDir.z * distOut + sideDir.z * (spread * distOut * 0.65f);
                                var z2 = snow.ZoneDataAt(cx2, cz2);
                                if (z2.trailId == 0 && !z2.isVillagePlaza && !z2.isTerrainPark && z2.groomedWeight < 0.10f && snow.NormalY(cx2, cz2) > 0.74f)
                                    AddRock(cx2, cz2, (byte)(4 + rockRng.Next(3)), RRange(0.48f, 0.92f), snow.Normal(cx2, cz2), alignToSlope: false);
                            }
                        }
                    }
                    // Zone B: Real Gravity-Fed Talus / Scree Boulder Aprons at the base of steep granite cliffs!
                    else if ((upZone.rockWeight > 0.28f || upNy < 0.76f) && ny >= 0.76f && ny <= 0.95f && cluster > 0.42f)
                    {
                        if (rockRng.NextDouble() > 0.36f) continue;
                        byte leadType = rockRng.NextDouble() < 0.55 ? (byte)5 : (byte)4;
                        float sc = RRange(0.66f, 1.18f);
                        AddRock(x, z, leadType, sc, n, alignToSlope: false);

                        // Natural angular scree cluster of 1-3 smaller companion fragments half-buried in drifted snow
                        int comp = rockRng.Next(1, 4);
                        for (int c = 0; c < comp; c++)
                        {
                            float ang = RRange(0f, Mathf.PI * 2f);
                            float d = RRange(2.0f, 4.6f) * sc;
                            float cx2 = x + Mathf.Cos(ang) * d;
                            float cz2 = z + Mathf.Sin(ang) * d;
                            var z2 = snow.ZoneDataAt(cx2, cz2);
                            if (z2.trailId == 0 && !z2.isVillagePlaza && !z2.isTerrainPark && z2.groomedWeight < 0.10f)
                                AddRock(cx2, cz2, (byte)(4 + rockRng.Next(3)), RRange(0.42f, 0.78f), snow.Normal(cx2, cz2), alignToSlope: false);
                        }
                    }
                    // Zone C: Sparse mossy/snow-capped weathered erratic slabs strictly inside rocky forest margins
                    // (ZERO lonely boulders in wide-open snow bowls!)
                    else if (zone.forestDensity > 0.24f && zone.rockWeight > 0.10f && ny > 0.84f && cluster > 0.62f)
                    {
                        if (rockRng.NextDouble() > 0.14f) continue;
                        AddRock(x, z, (byte)(4 + rockRng.Next(3)), RRange(0.58f, 0.98f), n, alignToSlope: false);
                    }
                }
            }

            // --- 3. Frosted Winter Alpine Shrubs (flexible brush, zero solid invisible walls) ---
            if (hasShrubs)
            {
                float sSpace = 16f;
                for (float gz = z0 + 8f; gz < z1; gz += sSpace)
                for (float gx = x0 + 8f; gx < x1; gx += sSpace)
                {
                    float x = gx + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    float z = gz + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    if (IsInClearZone(x, z)) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.trailId != 0 || zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.14f) continue;

                    bool edgeZone = (zone.forestDensity > 0.05f && zone.forestDensity < 0.65f) || zone.rockWeight > 0.14f;
                    if (rockRng.NextDouble() > (edgeZone ? 0.30 : 0.06)) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.75f, 1.42f);
                    var pos = new Vector3(x, y - 0.06f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.55f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, new Vector3(sc * RRange(0.85f, 1.25f), sc, sc * RRange(0.85f, 1.25f)));
                    bucket.AddItem(mat, pos, Vector4.one, 10, 1.8f * sc);
                }
            }

            // --- 4. Snow-Blanketed Fallen Deadfall Logs (solid jumpable 3D capsules) ---
            if (hasFallenLogs)
            {
                float lSpace = 36f;
                for (float gz = z0 + 18f; gz < z1; gz += lSpace)
                for (float gx = x0 + 18f; gx < x1; gx += lSpace)
                {
                    float x = gx + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    float z = gz + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    if (IsInClearZone(x, z)) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.trailId != 0 || zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.08f || zone.forestDensity < 0.16f) continue;
                    if (rockRng.NextDouble() > 0.16) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.82f, 1.28f);
                    var pos = new Vector3(x, y - 0.10f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.80f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, Vector3.one * sc);
                    bucket.AddItem(mat, pos, Vector4.one, 11, 3.2f * sc);
                    RegisterFallenLogCollider(bucket.cellObstacles, mat, sc);
                }
            }

            // Scatter low flexible brush and broken branches without changing obstacle seeds.
            if (hasShrubs && hasFallenLogs)
            {
                for (int i = 0; i < 48; i++)
                {
                    float x = x0 + RRange(2f, CellSize - 2f), z = z0 + RRange(2f, CellSize - 2f);
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.forestDensity < .12f || zone.rockWeight > .4f || zone.trailId != 0 ||
                        zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > .1f || IsInClearZone(x, z)) continue;
                    int count = rockRng.Next(2, 5);
                    for (int j = 0; j < count; j++)
                    {
                        float bx = x + RRange(-1.6f, 1.6f), bz = z + RRange(-1.6f, 1.6f);
                        bool stick = j > 0 && rockRng.NextDouble() < .62;
                        float size = RRange(.32f, .79f);
                        var scale = stick ? new Vector3(.085f, .085f, size * .38f) : new Vector3(size, size * .72f, size);
                        var pos = new Vector3(bx, snow.Height(bx, bz) - (stick ? .012f : .042f), bz);
                        var rot = Quaternion.FromToRotation(Vector3.up, snow.Normal(bx, bz)) * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                        bucket.AddItem(Matrix4x4.TRS(pos, rot, scale), pos, Vector4.one, (byte)(stick ? 11 : 10), 1.2f);
                    }
                }
            }

            return bucket;
        }

        void CommitCompletedCell(CellBucket cell, Vector3 focusPos, float outSq)
        {
            var key = (cell.cx, cell.cz);
            inFlightCells.Remove(key);
            float ddx = (cell.cx + 0.5f) * CellSize - focusPos.x;
            float ddz = (cell.cz + 0.5f) * CellSize - focusPos.z;
            if (streamMap.ContainsKey(key) || ddx * ddx + ddz * ddz > outSq)
            {
                if (cellPool.Count < 128) cellPool.Add(cell);
                return;
            }
            cell.lastUsedFrame = streamFrame;
            streamMap[key] = cell;
            streamCells.Add(cell);
            TreeCount += cell.treeCount;
            RockCount += cell.rockCount;
            LastFrameCellsBuilt++;
        }

        void EnsureCellSync(int cx, int cz)
        {
            float midX = (cx + 0.5f) * CellSize;
            float midZ = (cz + 0.5f) * CellSize;
            if (midX + CellSize < snow.MinX || midX - CellSize > snow.MaxX
                || midZ + CellSize < snow.MinZ || midZ - CellSize > snow.MaxZ) return;

            var key = (cx, cz);
            if (streamMap.TryGetValue(key, out var existing))
            {
                existing.lastUsedFrame = streamFrame;
                return;
            }
            var cell = BuildStreamCell(cx, cz, streamFrame);
            streamMap[key] = cell;
            streamCells.Add(cell);
            TreeCount += cell.treeCount;
            RockCount += cell.rockCount;
            LastFrameCellsBuilt++;
        }

        void DispatchCellWorkers()
        {
            while (pendingCellJobs.Count > 0 && Volatile.Read(ref activeCellWorkers) < MaxCellWorkers)
            {
                int bestIdx = 0;
                float bestD = pendingCellJobs[0].distSq;
                for (int i = 1; i < pendingCellJobs.Count; i++)
                {
                    if (pendingCellJobs[i].distSq < bestD)
                    {
                        bestD = pendingCellJobs[i].distSq;
                        bestIdx = i;
                    }
                }
                var job = pendingCellJobs[bestIdx];
                int last = pendingCellJobs.Count - 1;
                pendingCellJobs[bestIdx] = pendingCellJobs[last];
                pendingCellJobs.RemoveAt(last);

                if (streamMap.ContainsKey((job.cx, job.cz)))
                {
                    inFlightCells.Remove((job.cx, job.cz));
                    continue;
                }

                int cx = job.cx, cz = job.cz, stamped = streamFrame;
                Interlocked.Increment(ref activeCellWorkers);
                Task.Run(() =>
                {
                    try
                    {
                        if (!disposed)
                            completedCells.Enqueue(BuildStreamCell(cx, cz, stamped));
                    }
                    finally
                    {
                        Interlocked.Decrement(ref activeCellWorkers);
                    }
                });
            }
        }

        /// <summary>
        /// Synchronous warmup around a spawn/teleport point so frame 0 has 100% resident
        /// trees, rocks, and collisions with zero pop-in.
        /// </summary>
        public void WarmupStreaming(Vector3 focusPos, float lodBias = 1f)
        {
            if (visuals == null || snow.IsPractice) return;
            long t0 = Stopwatch.GetTimestamp();
            streamFrame++;
            LastFrameCellsBuilt = 0;
            pendingCellJobs.Clear();

            float streamIn = Mathf.Clamp(520f * Mathf.Clamp(lodBias, 0.65f, 1.35f) + 135f, 460f, 700f);
            float streamOut = streamIn + 190f;
            float inSq = streamIn * streamIn;
            float outSq = streamOut * streamOut;

            while (completedCells.TryDequeue(out var done))
                CommitCompletedCell(done, focusPos, outSq);

            int centerCx = Mathf.FloorToInt(focusPos.x / CellSize);
            int centerCz = Mathf.FloorToInt(focusPos.z / CellSize);
            int cellRad = Mathf.CeilToInt(streamIn / CellSize);
            for (int r = 0; r <= cellRad; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (r > 0 && Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                int cx = centerCx + dx, cz = centerCz + dz;
                float midX = (cx + 0.5f) * CellSize, midZ = (cz + 0.5f) * CellSize;
                float ddx = midX - focusPos.x, ddz = midZ - focusPos.z;
                if (ddx * ddx + ddz * ddz > inSq) continue;
                EnsureCellSync(cx, cz);
            }

            lastCenterCx = centerCx;
            lastCenterCz = centerCz;
            LastFrameCellMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
        }

        public void UpdateStreaming(Vector3 focusPos, int maxCellsPerFrame = 2)
            => UpdateStreaming(focusPos, Vector3.zero, 1f, maxCellsPerFrame, budgetMs: 0.65);

        public void UpdateStreaming(Vector3 focusPos, Vector3 velocity, float lodBias,
            int maxCellsPerFrame = 2, double budgetMs = 0.65)
        {
            if (visuals == null || snow.IsPractice) return;
            long t0 = Stopwatch.GetTimestamp();
            streamFrame++;
            LastFrameCellsBuilt = 0;

            float streamIn = Mathf.Clamp(520f * Mathf.Clamp(lodBias, 0.65f, 1.35f) + 135f, 460f, 700f);
            float streamOut = streamIn + 190f;
            float inSq = streamIn * streamIn;
            float outSq = streamOut * streamOut;

            // 1. Drain background-completed cells onto main thread (pure dictionary insert ~0.01 ms!)
            int commitCap = Mathf.Max(4, maxCellsPerFrame * 2);
            int committed = 0;
            while (committed < commitCap && completedCells.TryDequeue(out var done))
            {
                CommitCompletedCell(done, focusPos, outSq);
                committed++;
                if ((Stopwatch.GetTimestamp() - t0) * TicksToMs >= budgetMs) break;
            }

            int centerCx = Mathf.FloorToInt(focusPos.x / CellSize);
            int centerCz = Mathf.FloorToInt(focusPos.z / CellSize);

            // 2. Safety fallback: only build the player's own 1x1 cell synchronously if somehow missing!
            if (!streamMap.ContainsKey((centerCx, centerCz)))
                EnsureCellSync(centerCx, centerCz);

            // 3. Queue missing predictive & surrounding cells for background worker threads!
            Vector3 horizVel = new(velocity.x, 0f, velocity.z);
            float speed = horizVel.magnitude;
            Vector3 predPos = speed > 2f
                ? focusPos + horizVel * Mathf.Min(2.8f, 140f / speed)
                : focusPos;

            void QueueCellAsync(int cx, int cz, float priorityBiasSq)
            {
                float midX = (cx + 0.5f) * CellSize;
                float midZ = (cz + 0.5f) * CellSize;
                if (midX + CellSize < snow.MinX || midX - CellSize > snow.MaxX
                    || midZ + CellSize < snow.MinZ || midZ - CellSize > snow.MaxZ) return;

                var key = (cx, cz);
                if (streamMap.TryGetValue(key, out var existing))
                {
                    existing.lastUsedFrame = streamFrame;
                    return;
                }
                if (inFlightCells.Contains(key)) return;
                inFlightCells.Add(key);
                float dx = midX - predPos.x, dz = midZ - predPos.z;
                pendingCellJobs.Add((cx, cz, dx * dx + dz * dz + priorityBiasSq));
            }

            // Immediate 3x3 + predictive arrival corridor get top worker priority (bias 0)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                QueueCellAsync(centerCx + dx, centerCz + dz, 0f);

            int predCx = Mathf.FloorToInt(predPos.x / CellSize);
            int predCz = Mathf.FloorToInt(predPos.z / CellSize);
            if (predCx != centerCx || predCz != centerCz)
            {
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    QueueCellAsync(predCx + dx, predCz + dz, 400f);
            }

            // Outer ring cells scan only when player enters a new cell or queue is idle (saves CPU!)
            if (centerCx != lastCenterCx || centerCz != lastCenterCz || (pendingCellJobs.Count == 0 && (streamFrame & 7) == 0))
            {
                int cellRad = Mathf.CeilToInt(streamIn / CellSize);
                for (int r = 2; r <= cellRad; r++)
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                    int cx = centerCx + dx, cz = centerCz + dz;
                    float midX = (cx + 0.5f) * CellSize, midZ = (cz + 0.5f) * CellSize;
                    float ddx = midX - focusPos.x, ddz = midZ - focusPos.z;
                    if (ddx * ddx + ddz * ddz > inSq) continue;
                    QueueCellAsync(cx, cz, 40000f);
                }
            }

            DispatchCellWorkers();

            // 4. Evict distant cells back into thread-safe cellPool (zero GC!) whenever crossing a cell boundary
            if (centerCx != lastCenterCx || centerCz != lastCenterCz)
            {
                lastCenterCx = centerCx;
                lastCenterCz = centerCz;
                for (int i = streamCells.Count - 1; i >= 0; i--)
                {
                    var c = streamCells[i];
                    float ddx = (c.cx + 0.5f) * CellSize - focusPos.x;
                    float ddz = (c.cz + 0.5f) * CellSize - focusPos.z;
                    if (ddx * ddx + ddz * ddz > outSq)
                    {
                        TreeCount -= c.treeCount;
                        RockCount -= c.rockCount;
                        streamMap.Remove((c.cx, c.cz));
                        int last = streamCells.Count - 1;
                        streamCells[i] = streamCells[last];
                        streamCells.RemoveAt(last);
                        if (cellPool.Count < 128) cellPool.Add(c);
                    }
                }
            }

            LastFrameCellMs = (Stopwatch.GetTimestamp() - t0) * TicksToMs;
        }

        /// <summary>
        /// Dedicated Environmental Comparison & Collision QA Area in clear sunlit meadow
        /// near Mid-Mountain (x = -46..+46, z = 1280..1360) for EnvQA, LodQA & PlayMode tests.
        /// </summary>
        public void PopulateEnvTestArea(Snowfield field)
        {
            if (EnvTestAreaBuilt || visuals == null) return;
            EnvTestAreaBuilt = true;

            void PlaceTree(float x, float z, byte archetype, float scale, float yaw, float snowLoad)
            {
                float y = field.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
                GetLandmarkBucket(pos, 18f).AddItem(mat, pos, new Vector4(1f, 1f, 1f, snowLoad), archetype, 6f * scale);
                RegisterTreeTrunkCollider(landmarkObstacles, mat, archetype == 12 ? (byte)0 : archetype, scale);
            }

            void PlaceRock(float x, float z, byte rockArch, float sc, float yaw)
            {
                float y = field.Height(x, z);
                float sink = (rockArch >= 7 ? 0.45f : 0.25f) * sc;
                var pos = new Vector3(x, y - sink, z);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * sc);
                GetLandmarkBucket(pos, 12f).AddItem(mat, pos, new Vector4(1f, 1f, 1f, 0.92f), rockArch, 5f * sc);
                RegisterRockCollider(landmarkObstacles, mat, rockArch, Vector3.one * sc);
            }

            PlaceTree(-22f, 1315f, 12, 1.0f, 15f, 1.05f);
            PlaceTree(-12f, 1315f,  0, 1.0f, 15f, 1.05f);
            PlaceTree( -2f, 1315f,  1, 1.0f, 25f, 1.00f);
            PlaceTree(  8f, 1315f,  2, 1.0f, 10f, 0.85f);
            PlaceTree( 16f, 1315f,  3, 1.0f, 35f, 1.08f);

            PlaceRock(-22f, 1345f, 4, 1.05f, 20f);
            PlaceRock(-12f, 1345f, 5, 1.00f, 40f);
            PlaceRock( -2f, 1345f, 6, 1.10f, 15f);
            PlaceRock( 10f, 1345f, 7, 1.00f, 30f);
            PlaceRock( 24f, 1345f, 8, 0.95f, 25f);
            PlaceRock( 46f, 1356f, 13, 0.82f, 15f);
            PlaceRock(-44f, 1356f, 14, 0.82f, -20f);

            float ly = field.Height(-6f, 1330f);
            var lMat = Matrix4x4.TRS(new Vector3(-6f, ly - 0.08f, 1330f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            GetLandmarkBucket(new Vector3(-6f, ly, 1330f), 6f).AddItem(lMat, new Vector3(-6f, ly, 1330f), Vector4.one, 11, 3.2f);
            RegisterFallenLogCollider(landmarkObstacles, lMat, 1f);
        }

        public float CanopyDensityAt(Vector3 pos)
        {
            int count = landmarkObstacles.CountTreeTrunksWithin(pos, 28f);
            int cx0 = Mathf.FloorToInt((pos.x - 28f) / CellSize);
            int cx1 = Mathf.FloorToInt((pos.x + 28f) / CellSize);
            int cz0 = Mathf.FloorToInt((pos.z - 28f) / CellSize);
            int cz1 = Mathf.FloorToInt((pos.z + 28f) / CellSize);
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
                if (streamMap.TryGetValue((cx, cz), out var cell))
                    count += cell.cellObstacles.CountTreeTrunksWithin(pos, 28f);
            return Mathf.Clamp01(count / 10f);
        }

        public bool HitObstacle(Vector3 from, Vector3 to)
            => ResolveMovement(from, to, to - from, 0.34f, 1.72f, out _);

        public bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact)
        {
            contact = default;
            // Generous 16 m search pad catches monumental rock outcrops & buttresses protruding across stream cell edges
            // before the skier ever enters their volume, and solves ALL landmark + stream obstacles jointly!
            float pad = Mathf.Max(16f, bodyRadius + 4f);
            float minX = Mathf.Min(from.x, to.x) - pad;
            float maxX = Mathf.Max(from.x, to.x) + pad;
            float minZ = Mathf.Min(from.z, to.z) - pad;
            float maxZ = Mathf.Max(from.z, to.z) + pad;

            sharedCandidates.Clear();
            landmarkObstacles.CollectCandidates(minX, maxX, minZ, maxZ, sharedCandidates);

            int cx0 = Mathf.FloorToInt(minX / CellSize);
            int cx1 = Mathf.FloorToInt(maxX / CellSize);
            int cz0 = Mathf.FloorToInt(minZ / CellSize);
            int cz1 = Mathf.FloorToInt(maxZ / CellSize);
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (streamMap.TryGetValue((cx, cz), out var cell))
                    cell.cellObstacles.CollectCandidates(minX, maxX, minZ, maxZ, sharedCandidates);
            }

            if (sharedCandidates.Count == 0) return false;
            return SpatialObstacleIndex.ResolveAgainstCandidates(
                sharedCandidates, from, to, velocity, bodyRadius, bodyHeight, out contact);
        }

        void PushSlot(int slot, in Matrix4x4 matrix, in Vector4 param, float fade)
        {
            batchMatrices[slot].Add(matrix);
            batchParams[slot].Add(param);
            batchFades[slot].Add(fade);
        }

        bool SphereInFrustum(Vector3 center, float radius)
        {
            for (int p = 0; p < 6; p++)
            {
                var pl = frustum[p];
                if (pl.normal.x * center.x + pl.normal.y * center.y + pl.normal.z * center.z + pl.distance < -radius)
                    return false;
            }
            return true;
        }

        // 0 = Outside, 1 = Intersects, 2 = FullyInside (skips per-item SphereInFrustum for ~75% of cells!)
        int FrustumClassifyAABB(in Bounds b)
        {
            Vector3 c = b.center;
            Vector3 e = b.extents;
            int result = 2;
            for (int p = 0; p < 6; p++)
            {
                var pl = frustum[p];
                Vector3 n = pl.normal;
                float r = e.x * Mathf.Abs(n.x) + e.y * Mathf.Abs(n.y) + e.z * Mathf.Abs(n.z);
                float d = n.x * c.x + n.y * c.y + n.z * c.z + pl.distance;
                if (d < -r) return 0;
                if (d < r) result = 1;
            }
            return result;
        }

        public void Render(Camera cam, float lodBias, float shadowDistance = 225f, bool lod1Shadows = true)
        {
            if (cam == null || visuals == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;

            float tLod0 = 43f * lodBias;
            float tLod0Half = 5.5f * lodBias;
            float tLod1 = 142f * lodBias;
            float tLod1Half = 11.5f * lodBias;
            float tMax = 440f * lodBias;
            Shader.SetGlobalFloat(TreeRangeId, tMax);
            float tMaxFade = 70f * lodBias;
            float tMaxSq = tMax * tMax;
            float tMaxFadeStart = tMax - tMaxFade;
            float tMaxFadeStartSq = tMaxFadeStart * tMaxFadeStart;
            float invTMaxFade = 1f / Mathf.Max(1f, tMaxFade);
            float lod2OnlyDist = tLod1 + tLod1Half + 8f;
            float lod2OnlySq = lod2OnlyDist * lod2OnlyDist;
            float shadowCastMax = shadowDistance + 24f;
            float shadowCastMaxSq = shadowCastMax * shadowCastMax;
            float nearOnlyShadowMax = Mathf.Min(tLod0 * 1.20f, shadowDistance * 0.52f);

            float rLod0 = 96f * lodBias;
            float rLod0Half = 7f * lodBias;
            float rMax = 520f * lodBias;
            float rMaxFade = 46f * lodBias;
            float rMaxSq = rMax * rMax;

            // Monumental 3D mountain cliff buttresses & jagged ridge spires remain visible out to 1.38 km!
            float heroRockLod0 = 230f * lodBias;
            float heroRockMax = 1380f * lodBias;
            float heroRockFade = 140f * lodBias;
            float heroRockMaxSq = heroRockMax * heroRockMax;

            float shrubMaxSq = (135f * lodBias) * (135f * lodBias);
            float logMaxSq = (240f * lodBias) * (240f * lodBias);
            float buildMax = 3600f;
            float buildMaxSq = buildMax * buildMax;

            for (int i = 0; i < SlotCount; i++)
            {
                batchMatrices[i].Clear();
                batchParams[i].Clear();
                batchFades[i].Clear();
            }
            VisibleLod0Trees = VisibleLod1Trees = VisibleLod2Trees = VisibleRocks = VisibleTowers = 0;

            void CullBucketList(List<CellBucket> listBuckets, float maxCullSq)
            {
                for (int b = 0; b < listBuckets.Count; b++)
                {
                    var bucket = listBuckets[b];
                    float bucketDistSq = bucket.bounds.SqrDistance(camPos);
                    if (bucketDistSq > maxCullSq) continue;

                    int frustumState = FrustumClassifyAABB(in bucket.bounds);
                    bool bucketInFrustum = frustumState > 0;
                    bool bucketFullyInside = frustumState == 2;
                    bool bucketCanCastShadow = bucketDistSq <= shadowCastMaxSq;
                    if (!bucketInFrustum && !bucketCanCastShadow) continue;

                    bool farLod2Only = bucketDistSq > lod2OnlySq && !bucketCanCastShadow;

                    var positions = bucket.positions;
                    var archetypes = bucket.archetypes;
                    var radii = bucket.radii;
                    var matrices = bucket.matrices;
                    var itemParams = bucket.itemParams;
                    var lodsCache = bucket.lastLod;
                    int count = positions.Count;

                    for (int i = 0; i < count; i++)
                    {
                        Vector3 itemPos = positions[i];
                        float dx = itemPos.x - camPos.x;
                        float dy = itemPos.y - camPos.y;
                        float dz = itemPos.z - camPos.z;
                        float dSq = dx * dx + dy * dy + dz * dz;
                        byte arch = archetypes[i];

                        if (arch < 4)
                        {
                            if (dSq > tMaxSq) continue;
                            bool visible = bucketFullyInside || (bucketInFrustum && SphereInFrustum(
                                new Vector3(itemPos.x, itemPos.y + 1.35f * radii[i], itemPos.z), radii[i] * 1.95f));

                            if (farLod2Only)
                            {
                                if (!visible) continue;
                                lodsCache[i] = 2;
                                VisibleLod2Trees++;
                                float farFade = dSq > tMaxFadeStartSq ? Mathf.Clamp01((tMax - Mathf.Sqrt(dSq)) * invTMaxFade) : 1f;
                                if (farFade > 0.02f) PushSlot(arch * 3 + 2, matrices[i], itemParams[i], farFade);
                                continue;
                            }

                            float dist = -1f;
                            if (bucketCanCastShadow && dSq <= shadowCastMaxSq)
                            {
                                float fwdDot = dx * camFwd.x + dy * camFwd.y + dz * camFwd.z;
                                if (visible || fwdDot > -38f)
                                {
                                    dist = Mathf.Sqrt(dSq);
                                    if (dist < tLod0) PushSlot(30 + arch, matrices[i], itemParams[i], 1f);
                                    else if (lod1Shadows) PushSlot(34 + arch, matrices[i], itemParams[i], 1f);
                                    else if (dist < nearOnlyShadowMax) PushSlot(34 + arch, matrices[i], itemParams[i], 1f);
                                }
                            }
                            if (!visible) continue;
                            if (dist < 0f) dist = Mathf.Sqrt(dSq);

                            // Decoupled directional hysteresis: state flips ONLY after completing the full
                            // cross-fade band, eliminating single-frame dither snaps when crossing 50%!
                            byte prev = lodsCache[i];
                            float c0 = prev == 0 ? tLod0 + 2.5f : (prev == 1 ? tLod0 - 2.5f : tLod0);
                            float c1 = prev == 1 ? tLod1 + 4.5f : (prev == 2 ? tLod1 - 4.5f : tLod1);
                            int baseSlot = arch * 3;

                            if (dist <= c0 - tLod0Half)
                            {
                                lodsCache[i] = 0; VisibleLod0Trees++;
                                PushSlot(baseSlot, matrices[i], itemParams[i], 1f);
                            }
                            else if (dist < c0 + tLod0Half)
                            {
                                float t = Mathf.Clamp01((dist - (c0 - tLod0Half)) / (2f * tLod0Half));
                                VisibleLod0Trees++; VisibleLod1Trees++;
                                PushSlot(baseSlot,     matrices[i], itemParams[i], -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 1, matrices[i], itemParams[i],  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else if (dist <= c1 - tLod1Half)
                            {
                                lodsCache[i] = 1; VisibleLod1Trees++;
                                PushSlot(baseSlot + 1, matrices[i], itemParams[i], 1f);
                            }
                            else if (dist < c1 + tLod1Half)
                            {
                                float t = Mathf.Clamp01((dist - (c1 - tLod1Half)) / (2f * tLod1Half));
                                VisibleLod1Trees++; VisibleLod2Trees++;
                                PushSlot(baseSlot + 1, matrices[i], itemParams[i], -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 2, matrices[i], itemParams[i],  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else
                            {
                                lodsCache[i] = 2; VisibleLod2Trees++;
                                float farFade = dist > tMaxFadeStart ? Mathf.Clamp01((tMax - dist) * invTMaxFade) : 1f;
                                if (farFade > 0.02f) PushSlot(baseSlot + 2, matrices[i], itemParams[i], farFade);
                            }
                        }
                        else if (IsRockArchetype(arch))
                        {
                            bool isHero = arch >= 13;
                            float maxSq = isHero ? heroRockMaxSq : rMaxSq;
                            if (dSq > maxSq) continue;
                            bool visible = bucketFullyInside || (bucketInFrustum && SphereInFrustum(
                                new Vector3(itemPos.x, itemPos.y + 0.5f * radii[i], itemPos.z), radii[i] * 1.55f));
                            int rockIdx = RockIndex(arch);
                            if (bucketCanCastShadow && dSq <= shadowCastMaxSq)
                            {
                                float fwdDot = dx * camFwd.x + dy * camFwd.y + dz * camFwd.z;
                                if (visible || fwdDot > (isHero ? -64f : -28f)) PushSlot(38 + rockIdx, matrices[i], itemParams[i], 1f);
                            }
                            if (!visible) continue;
                            VisibleRocks++;
                            float dist = Mathf.Sqrt(dSq);
                            float curLod0 = isHero ? heroRockLod0 : rLod0;
                            float curMax = isHero ? heroRockMax : rMax;
                            float curFade = isHero ? heroRockFade : rMaxFade;
                            int baseSlot = 12 + rockIdx * 2;
                            if (dist < curLod0 - rLod0Half) PushSlot(baseSlot, matrices[i], itemParams[i], 1f);
                            else if (dist < curLod0 + rLod0Half)
                            {
                                float t = Mathf.Clamp01((dist - (curLod0 - rLod0Half)) / (2f * rLod0Half));
                                PushSlot(baseSlot,     matrices[i], itemParams[i], -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 1, matrices[i], itemParams[i],  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else
                            {
                                float farFade = dist > curMax - curFade ? Mathf.Clamp01((curMax - dist) / Mathf.Max(1f, curFade)) : 1f;
                                if (farFade > 0.02f) PushSlot(baseSlot + 1, matrices[i], itemParams[i], farFade);
                            }
                        }
                        else if (!bucketInFrustum) continue;
                        else if (arch == 9) { if (dSq <= rMaxSq) PushSlot(26, matrices[i], itemParams[i], 1f); }
                        else if (arch == 10) { if (dSq <= shrubMaxSq) PushSlot(27, matrices[i], itemParams[i], 1f); }
                        else if (arch == 11) { if (dSq <= logMaxSq) PushSlot(28, matrices[i], itemParams[i], 1f); }
                        else if (arch == 12) { if (dSq <= tMaxSq) PushSlot(29, matrices[i], itemParams[i], 1f); }
                        else if (arch == 17)
                        {
                            if (dSq > buildMaxSq) continue;
                            VisibleTowers++;
                            float dist = Mathf.Sqrt(dSq);
                            float fade = dist > buildMax - 240f ? Mathf.Clamp01((buildMax - dist) / 240f) : 1f;
                            if (fade > 0.02f) PushSlot(45, matrices[i], itemParams[i], fade);
                        }
                        else if (arch == 20)
                        {
                            if (dSq <= rMaxSq) PushSlot(46, matrices[i], itemParams[i], 1f);
                        }
                    }
                }
            }

            CullBucketList(landmarkBuckets, buildMaxSq);
            CullBucketList(streamCells, Mathf.Max(tMaxSq, rMaxSq));

            if (visuals.HasForestAssets)
            {
                for (int a = 0; a < 4; a++)
                {
                    for (int l = 0; l < 3; l++)
                    {
                        int slot = a * 3 + l;
                        Mesh m = treeLodMeshes[a, l];
                        if (batchMatrices[slot].Count == 0 || m == null) continue;
                        DrawInstancedSubmeshes(m, visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                            batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.Off);
                    }
                    int nearSh = 30 + a;
                    Mesh nearProxy = treeLodMeshes[a, 1] != null ? treeLodMeshes[a, 1] : treeLodMeshes[a, 0];
                    if (batchMatrices[nearSh].Count > 0 && nearProxy != null)
                        DrawInstancedTwo(nearProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[nearSh], batchParams[nearSh], batchFades[nearSh], ShadowCastingMode.ShadowsOnly);

                    int farSh = 34 + a;
                    Mesh farProxy = treeLodMeshes[a, 2] != null ? treeLodMeshes[a, 2] : nearProxy;
                    if (batchMatrices[farSh].Count > 0 && farProxy != null)
                        DrawInstancedTwo(farProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[farSh], batchParams[farSh], batchFades[farSh], ShadowCastingMode.ShadowsOnly);
                }
                if (visuals.spruceTallCandA && batchMatrices[29].Count > 0)
                    DrawInstancedSubmeshes(visuals.spruceTallCandA, visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                        batchMatrices[29], batchParams[29], batchFades[29], ShadowCastingMode.On);
            }

            if (visuals.HasRockAssets)
            {
                for (int a = 0; a < 7; a++)
                {
                    for (int l = 0; l < 2; l++)
                    {
                        int slot = 12 + a * 2 + l;
                        Mesh m = rockLodMeshes[a, l];
                        if (batchMatrices[slot].Count == 0 || m == null) continue;
                        DrawInstancedSingle(m, visuals.alpineRock, batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.Off);
                    }
                    int rockSh = 38 + a;
                    Mesh rockProxy = rockLodMeshes[a, 1] != null ? rockLodMeshes[a, 1] : rockLodMeshes[a, 0];
                    if (batchMatrices[rockSh].Count > 0 && rockProxy != null)
                        DrawInstancedSingle(rockProxy, visuals.alpineRock, batchMatrices[rockSh], batchParams[rockSh], batchFades[rockSh], ShadowCastingMode.ShadowsOnly);
                }
            }

            if (visuals.alpineSign && visuals.alpineWood && batchMatrices[26].Count > 0)
                DrawInstancedSingle(visuals.alpineSign, visuals.alpineWood, batchMatrices[26], batchParams[26], batchFades[26], ShadowCastingMode.On);

            if (visuals.alpineShrub && visuals.coniferBark && batchMatrices[27].Count > 0)
                DrawInstancedTwo(visuals.alpineShrub, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[27], batchParams[27], batchFades[27], ShadowCastingMode.Off);

            if (visuals.fallenLog && visuals.coniferBark && batchMatrices[28].Count > 0)
                DrawInstancedTwo(visuals.fallenLog, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[28], batchParams[28], batchFades[28], ShadowCastingMode.On);

            if (batchMatrices[45].Count > 0)
                DrawInstancedTwo(visuals.liftTower, visuals.alpineBuilding, visuals.coniferSnow,
                    batchMatrices[45], batchParams[45], batchFades[45], ShadowCastingMode.On);

            // Lift-level frustum + distance culling for moving chairs (skips distant lifts in O(1)!)
            float phase = Mathf.Repeat(Time.time * 4.2f, 62f);
            const float chairRangeSq = 1050f * 1050f;
            for (int g = 0; g < liftGroups.Count; g++)
            {
                var grp = liftGroups[g];
                if (grp.bounds.SqrDistance(camPos) > chairRangeSq) continue;
                if (!GeometryUtility.TestPlanesAABB(frustum, grp.bounds)) continue;
                int endIdx = grp.startIdx + grp.count;
                for (int i = grp.startIdx; i < endIdx; i++)
                {
                    var span = haulRope[i];
                    if ((span.a - camPos).sqrMagnitude > chairRangeSq) continue;
                    float d = span.start + Mathf.Repeat(phase - span.start, 62f);
                    if (d >= span.end) continue;
                    Vector3 pos = Vector3.Lerp(span.a, span.b, (d - span.start) / (span.end - span.start));
                    Vector3 heading = Vector3.ProjectOnPlane(span.b - span.a, Vector3.up);
                    if (heading.sqrMagnitude > 1e-4f)
                        PushSlot(47, Matrix4x4.TRS(pos, Quaternion.LookRotation(heading), Vector3.one), Vector4.one, 1f);
                }
            }
            if (batchMatrices[47].Count > 0)
                DrawInstancedSingle(chairMesh, visuals.alpineBuilding, batchMatrices[47], batchParams[47], batchFades[47], ShadowCastingMode.On);

            if (parkPoleMesh != null && visuals.alpineBuilding != null && batchMatrices[46].Count > 0)
                DrawInstancedSingle(parkPoleMesh, visuals.alpineBuilding, batchMatrices[46], batchParams[46], batchFades[46], ShadowCastingMode.On);
        }

        public void Dispose()
        {
            disposed = true;
            if (parkPoleMesh != null) Object.Destroy(parkPoleMesh);
            parkPoleMesh = null;
            if (chairMesh) Object.Destroy(chairMesh);
            chairMesh = null;
        }

        Matrix4x4[] PrepareUpload(List<Matrix4x4> mats, List<Vector4> prms, List<float> fades, int offset, int count)
        {
            Matrix4x4[] dstM;
            Vector4[] dstP;
            float[] dstF;
            if (count <= 64) { dstM = uploadMat64; dstP = uploadPrm64; dstF = uploadFade64; }
            else if (count <= 256) { dstM = uploadMat256; dstP = uploadPrm256; dstF = uploadFade256; }
            else { dstM = uploadMatrices; dstP = uploadParams; dstF = uploadFades; }

            mats.CopyTo(offset, dstM, 0, count);
            prms.CopyTo(offset, dstP, 0, count);
            fades.CopyTo(offset, dstF, 0, count);
            mpb.Clear();
            mpb.SetVectorArray(InstanceParamsId, dstP);
            mpb.SetFloatArray(LodFadeId, dstF);
            return dstM;
        }

        void DrawInstancedTwo(Mesh mesh, Material mat0, Material mat1, List<Matrix4x4> mats, List<Vector4> prms,
            List<float> fades, ShadowCastingMode shadows)
        {
            int total = mats.Count;
            int subCount = mesh.subMeshCount;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                var dstM = PrepareUpload(mats, prms, fades, offset, count);

                var rp0 = new RenderParams(mat0) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp0, mesh, 0, dstM, count);
                if (subCount > 1 && mat1 != null)
                {
                    var rp1 = new RenderParams(mat1) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp1, mesh, 1, dstM, count);
                }
            }
        }

        void DrawInstancedSubmeshes(Mesh mesh, Material barkMat, Material foliageMat, Material snowMat,
            List<Matrix4x4> mats, List<Vector4> prms, List<float> fades, ShadowCastingMode shadows)
        {
            int total = mats.Count;
            int subCount = mesh.subMeshCount;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                var dstM = PrepareUpload(mats, prms, fades, offset, count);

                var rp0 = new RenderParams(barkMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp0, mesh, 0, dstM, count);
                if (subCount > 1)
                {
                    var rp1 = new RenderParams(foliageMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp1, mesh, 1, dstM, count);
                }
                if (subCount > 2)
                {
                    var rp2 = new RenderParams(snowMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp2, mesh, 2, dstM, count);
                }
            }
        }

        void DrawInstancedSingle(Mesh mesh, Material mat, List<Matrix4x4> mats, List<Vector4> prms,
            List<float> fades, ShadowCastingMode shadows)
        {
            int total = mats.Count;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                var dstM = PrepareUpload(mats, prms, fades, offset, count);

                var rp = new RenderParams(mat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp, mesh, 0, dstM, count);
            }
        }
    }
}
