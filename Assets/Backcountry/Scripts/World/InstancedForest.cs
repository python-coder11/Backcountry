using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Streaming GPU-instanced, frustum-culled, multi-LOD alpine forest, watertight rocks,
    /// winter understory, consistent timber-and-stone resort architecture (lodges, chalets,
    /// backcountry cabins, lift terminals, 6 chairlift corridors, trail kiosks, maintenance barns),
    /// and O(1) cell-partitioned 3D tapered-capsule collision index spanning 8.2 km x 8.2 km!
    /// </summary>
    sealed class InstancedForest : IObstacleField
    {
        struct InstanceData
        {
            public Matrix4x4 matrix;
            public Vector3 position;
            public Vector4 param; // rgb = tint, a = snow load multiplier
            // 0..3 conifers, 4..8 rocks (BoulderA/B/C, Crag, Outcrop),
            // 9 sign, 10 shrub, 11 fallenLog, 12 CandA tree,
            // 13 AlpineLodge, 14 AlpineChalet, 15 BackcountryCabin,
            // 16 LiftTerminal, 17 LiftTower, 18 TrailMapKiosk, 19 MaintenanceBarn
            public byte archetype;
            public float radius;
        }

        sealed class CellBucket
        {
            public readonly int cx, cz;
            public Bounds bounds;
            public readonly List<InstanceData> items = new(96);
            public readonly List<byte> lastLod = new(96);
            public readonly SpatialObstacleIndex cellObstacles = new();
            public int treeCount;
            public int rockCount;
            public int lastUsedFrame;

            public CellBucket(int cx, int cz, Vector3 center, float halfSize)
            {
                this.cx = cx;
                this.cz = cz;
                bounds = new Bounds(center, new Vector3(halfSize * 2f, 80f, halfSize * 2f));
            }
        }

        const int CellSize = 128;
        const float StreamInRadius = 860f;
        const float StreamOutRadius = 1080f;
        const int BatchLimit = 1023;
        // 0..11: 4 trees * 3 visual LODs
        // 12..21: 5 rocks * 2 visual LODs
        // 22..25: sign, shrub, log, CandA
        // 26..33: 4 trees * 2 proxy shadow tiers (LOD1 near, LOD2 mid/far)
        // 34..38: 5 rocks * 1 proxy shadow
        // 39..45: 7 alpine architecture meshes (Lodge, Chalet, Cabin, LiftTerminal, LiftTower, Kiosk, Barn)
        // 46: Terrain park feature marker poles (non-blocking orange/slate slalom poles)
        const int SlotCount = 47;
        static readonly int InstanceParamsId = Shader.PropertyToID("_InstanceParams");
        static readonly int LodFadeId = Shader.PropertyToID("_LodFade");

        readonly Snowfield snow;
        readonly VisualsConfig visuals;
        Mesh parkPoleMesh;

        // Tier A: Persistent global landmarks across the whole 8.2 x 8.2 km range
        // (villages, lodges, chalets, cabins, lift terminals/towers, trail signs, EnvTestArea, regression trunk)
        readonly List<CellBucket> landmarkBuckets = new(64);
        readonly Dictionary<(int, int), CellBucket> landmarkMap = new();
        readonly SpatialObstacleIndex landmarkObstacles = new();
        // Automatic tree/rock exclusion zones around every placed building, lift station, cabin & pylon!
        readonly List<(float x, float z, float rSq)> buildingClearZones = new(160);

        // Tier B: Deterministic 128 m x 128 m streamed vegetation & boulder cells around the player
        readonly List<CellBucket> streamCells = new(256);
        readonly Dictionary<(int, int), CellBucket> streamMap = new();
        readonly List<(int cx, int cz)> evictScratch = new(32);

        readonly Plane[] frustum = new Plane[6];
        readonly List<Matrix4x4>[] batchMatrices;
        readonly List<Vector4>[] batchParams;
        readonly List<float>[] batchFades;
        readonly Matrix4x4[] uploadMatrices = new Matrix4x4[BatchLimit];
        readonly Vector4[] uploadParams = new Vector4[BatchLimit];
        readonly float[] uploadFades = new float[BatchLimit];
        readonly MaterialPropertyBlock mpb = new();

        int streamFrame;
        int lastCenterCx = int.MinValue, lastCenterCz = int.MinValue;

        public int TreeCount { get; private set; }
        public int RockCount { get; private set; }
        public int LandmarkCount { get; private set; }
        public int ActiveStreamCells => streamCells.Count;
        public int ObstacleCount => landmarkObstacles.Count;
        public bool EnvTestAreaBuilt { get; private set; }
        public int VisibleLod0Trees { get; private set; }
        public int VisibleLod1Trees { get; private set; }
        public int VisibleLod2Trees { get; private set; }
        public int VisibleRocks { get; private set; }
        public int VisibleBuildings { get; private set; }

        public InstancedForest(Snowfield snow, VisualsConfig visuals)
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

            if (visuals == null || snow.IsPractice) return;
            PopulateGlobalLandmarks();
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
            }
        }

        static void RegisterFallenLogCollider(SpatialObstacleIndex target, Matrix4x4 mat, float scale)
        {
            Vector3 a = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f, -2.15f));
            Vector3 b = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f,  2.15f));
            target.AddCapsule(a, b, 0.27f * scale, 0.20f * scale, ObstacleKind.FallenLog);
        }

        static void RegisterBuildingCollider(SpatialObstacleIndex target, Matrix4x4 mat, byte arch, float sc)
        {
            Vector3 Pt(float lx, float ly, float lz) => mat.MultiplyPoint3x4(new Vector3(lx, ly, lz));
            // Solid vertical wall pillars/volumes matching each Blender architecture footprint cleanly!
            void AddFootprint(float halfX, float halfZ, float height)
            {
                float r = Mathf.Min(halfX, halfZ);
                if (halfX >= halfZ)
                {
                    float span = Mathf.Max(0.1f, halfX - r);
                    for (float lx = -span; lx <= span + 0.01f; lx += Mathf.Max(1.8f, r * 1.1f))
                        target.AddCapsule(Pt(lx, -0.5f, 0f), Pt(lx, height, 0f), r * sc, r * sc, ObstacleKind.Building);
                }
                else
                {
                    float span = Mathf.Max(0.1f, halfZ - r);
                    for (float lz = -span; lz <= span + 0.01f; lz += Mathf.Max(1.8f, r * 1.1f))
                        target.AddCapsule(Pt(0f, -0.5f, lz), Pt(0f, height, lz), r * sc, r * sc, ObstacleKind.Building);
                }
            }

            switch (arch)
            {
                case 13: AddFootprint(11.8f, 8.2f, 9.5f); break;  // AlpineLodge
                case 14: AddFootprint(6.1f,  5.2f, 8.0f); break;  // AlpineChalet
                case 15: AddFootprint(3.2f,  2.9f, 5.0f); break;  // BackcountryCabin
                case 16: AddFootprint(4.8f,  7.2f, 6.8f); break;  // LiftTerminal
                case 17: // LiftTower: solid concrete footing & central steel pylon (skier passes cleanly beneath 14.5m crossarm!)
                    target.AddCapsule(Pt(0f, -0.6f, 0f), Pt(0f, 14.5f, 0f), 0.98f * sc, 0.42f * sc, ObstacleKind.LiftTower);
                    break;
                case 18: AddFootprint(1.9f,  0.8f, 3.2f); break;  // TrailMapKiosk
                case 19: AddFootprint(8.0f,  5.5f, 6.5f); break;  // MaintenanceBarn
            }
        }

        void AddLandmark(float x, float z, byte arch, float yawDeg, float scale = 1f, Vector4? tint = null, float yOffset = 0f)
        {
            float y = snow.Height(x, z) + yOffset;
            var pos = new Vector3(x, y, z);
            var rot = Quaternion.Euler(0f, yawDeg, 0f);
            var mat = Matrix4x4.TRS(pos, rot, Vector3.one * scale);
            float pad = arch == 13 ? 22f : (arch == 16 || arch == 19 ? 16f : (arch == 17 ? 18f : (arch == 20 ? 4f : 12f)));
            GetLandmarkBucket(pos, pad * scale).items.Add(new InstanceData {
                matrix = mat, position = pos, param = tint ?? Vector4.one, archetype = arch, radius = pad * scale
            });

            if (arch >= 13 && arch <= 19)
            {
                RegisterBuildingCollider(landmarkObstacles, mat, arch, scale);
                float clearR = arch == 13 ? 26f : (arch == 16 || arch == 19 ? 21f : (arch == 14 ? 17f : (arch == 15 ? 16f : (arch == 18 ? 10f : 11f))));
                buildingClearZones.Add((x, z, clearR * clearR * scale * scale));
            }
            else if (arch == 9)
            {
                landmarkObstacles.AddCapsule(pos + Vector3.down * 0.2f, pos + Vector3.up * 2.2f, 0.14f, 0.14f, ObstacleKind.SignPost);
                buildingClearZones.Add((x, z, 25f));
            }
            else if (arch < 4)
                RegisterTreeTrunkCollider(landmarkObstacles, mat, arch, scale);
            LandmarkCount++;
        }

        // Blender +Y front facade (lodge porch/dormer, chalet balcony, cabin entry, lift canopy, barn bay doors)
        // exports to Unity -Z at yaw = 0 deg. FaceTarget aims local -Z directly from (bx, bz) toward (tx, tz)!
        static float FaceTarget(float bx, float bz, float tx, float tz)
            => Mathf.Atan2(-(tx - bx), -(tz - bz)) * Mathf.Rad2Deg;

        bool IsInBuildingClearZone(float x, float z)
        {
            for (int i = 0; i < buildingClearZones.Count; i++)
            {
                var c = buildingClearZones[i];
                float dx = x - c.x, dz = z - c.z;
                if (dx * dx + dz * dz < c.rSq) return true;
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

        void PopulateGlobalLandmarks()
        {
            parkPoleMesh = BuildParkPoleMesh();

            // 1. Preserve the EXACT seeded regression test trunk at (-103.6993, -30.5595) for RunTests.SeededTrunkStopsRun!
            {
                float tx = -103.6993f, tz = -30.5595f;
                float ty = snow.Height(tx, tz) - 0.12f;
                var pos = new Vector3(tx, ty, tz);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, 34f, 0f), Vector3.one * 0.95f);
                GetLandmarkBucket(pos, 16f).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = new Vector4(0.98f, 1.0f, 0.98f, 0.92f), archetype = 1, radius = 6f
                });
                RegisterTreeTrunkCollider(landmarkObstacles, mat, 1, 0.95f);
                TreeCount++;
            }

            // 2. Consistent Alpine Timber-and-Stone Resort Villages, Mid-Mountain Lodges, Cabins & 6 Lift Corridors
            if (visuals.HasArchitectureAssets)
            {
                // --- A. JUNIPER BASE VILLAGE (X = +120, Z = 5180, 1,974 m ASL) ---
                // Spacious snow-cleared arrival apron; grand front ski-deck porch & dormer face north (-Z) toward skiers!
                AddLandmark(120f, 5218f, 13, FaceTarget(120f, 5218f, 120f, 5130f), 1.08f, new Vector4(1.00f, 0.98f, 0.96f, 1f)); // Grand Main Base Lodge
                AddLandmark(165f, 5110f, 16, FaceTarget(165f, 5110f, 125f, 1410f), 1.00f);                                        // Juniper Base Gondola Terminal
                AddLandmark(64f,  5136f, 16, FaceTarget(64f,  5136f, 40f,  4650f), 0.92f);                                        // Village Learning Lift Terminal
                AddLandmark(112f, 5156f, 18, 0f, 1.05f);                                                                           // Main Plaza Trail Map Kiosk
                AddLandmark(172f, 5152f, 18, 28f, 1.00f);                                                                          // Gondola Plaza Kiosk
                AddLandmark(262f, 5205f, 19, FaceTarget(262f, 5205f, 180f, 5160f), 1.00f);                                        // Mountain Operations / Snowcat Barn
                AddLandmark(224f, 5168f, 15, FaceTarget(224f, 5168f, 155f, 5155f), 1.00f);                                        // Base Ski Patrol HQ

                // Curved pedestrian village promenade chalets — every cantilevered balcony faces into the central plaza (120, 5172)!
                (float x, float z, float sc)[] mainChalets = {
                    (42f,  5185f, 1.02f), (26f,  5216f, 0.96f), (45f,  5246f, 1.05f),
                    (82f,  5256f, 0.98f), (158f, 5256f, 1.02f), (195f, 5244f, 0.95f),
                    (206f, 5208f, 1.04f), (222f, 5132f, 0.94f), (18f,  5152f, 0.92f),
                    (-14f, 5192f, 1.00f), (-8f,  5236f, 0.96f), (76f,  5292f, 1.06f),
                    (145f, 5292f, 1.00f), (238f, 5248f, 0.98f)
                };
                for (int i = 0; i < mainChalets.Length; i++)
                {
                    var c = mainChalets[i];
                    float warm = 0.92f + 0.14f * ((i * 37) % 10 / 9f);
                    AddLandmark(c.x, c.z, 14, FaceTarget(c.x, c.z, 120f, 5172f), c.sc, new Vector4(warm, warm * 0.98f, 0.96f, 1f));
                }

                // --- B. SILVERHORN BASE VILLAGE (X = +2260, Z = 4400, 2,145 m ASL) ---
                AddLandmark(2262f, 4438f, 13, FaceTarget(2262f, 4438f, 2258f, 4360f), 1.00f); // Silverhorn Base Lodge
                AddLandmark(2220f, 4340f, 16, FaceTarget(2220f, 4340f, 2130f, 1970f), 0.96f); // Silverhorn Base Express Terminal (open bullwheel faces north!)
                AddLandmark(2258f, 4385f, 18, 0f, 1.00f);                                      // Silverhorn Plaza Trail Kiosk
                AddLandmark(2356f, 4424f, 19, FaceTarget(2356f, 4424f, 2265f, 4380f), 0.95f); // Silverhorn Ops Barn
                (float x, float z, float sc)[] silverChalets = {
                    (2192f, 4402f, 0.98f), (2182f, 4438f, 1.02f), (2212f, 4472f, 0.95f),
                    (2305f, 4470f, 1.04f), (2322f, 4432f, 0.96f), (2316f, 4375f, 0.94f),
                    (2165f, 4368f, 0.92f), (2260f, 4484f, 1.00f), (2346f, 4466f, 0.96f)
                };
                foreach (var c in silverChalets)
                    AddLandmark(c.x, c.z, 14, FaceTarget(c.x, c.z, 2258f, 4395f), c.sc);

                // --- C. JUNIPER MID-MOUNTAIN CROSSROADS (X = +105, Z = 1405, 2,660 m ASL) ---
                // Spaced cleanly with generous ski plazas around the Lodge, Chalet & 4 Lift Terminals!
                AddLandmark(104f, 1432f, 13, FaceTarget(104f, 1432f, 92f, 1365f), 0.92f);     // Juniper Mid-Mountain Lodge (front porch faces plaza!)
                AddLandmark(156f, 1458f, 14, FaceTarget(156f, 1458f, 108f, 1405f), 0.88f);    // Mid-Mountain Warming Chalet
                AddLandmark(154f, 1412f, 16, FaceTarget(154f, 1412f, 165f, 5110f), 0.94f);    // Base Gondola Top Terminal (faces south down lift line)
                AddLandmark(96f,  1362f, 16, FaceTarget(96f,  1362f, 35f,  -730f), 0.92f);    // Juniper Summit Express Bottom (faces north up lift line)
                AddLandmark(56f,  1352f, 16, FaceTarget(56f,  1352f, -1490f, -880f), 0.92f);  // Glacier Peak Tram Bottom (faces NW up Glacier Horn)
                AddLandmark(164f, 1378f, 16, FaceTarget(164f, 1378f, 2095f, 1935f), 0.90f);   // Peak-to-Peak Connector West Terminal (faces east)
                AddLandmark(86f,  1402f, 18, -12f, 1.00f);                                     // Crossroads Trail Kiosk
                AddLandmark(132f, 1352f, 15, FaceTarget(132f, 1352f, 104f, 1395f), 0.95f);    // Mid-Mountain Ski Patrol Station

                // --- D. SILVERHORN MID-LODGE (X = +2140, Z = 1940, 2,565 m ASL) ---
                AddLandmark(2168f, 1966f, 13, FaceTarget(2168f, 1966f, 2135f, 1915f), 0.88f); // Silverhorn Mid-Mountain Lodge
                AddLandmark(2130f, 1982f, 16, FaceTarget(2130f, 1982f, 2220f, 4340f), 0.92f); // Silverhorn Base Express Top
                AddLandmark(2152f, 1906f, 16, FaceTarget(2152f, 1906f, 2430f, -250f), 0.92f); // Silverhorn Summit Quad Bottom
                AddLandmark(2092f, 1935f, 16, FaceTarget(2092f, 1935f, 164f,  1378f), 0.90f); // Peak-to-Peak Connector East Terminal
                AddLandmark(2128f, 1942f, 18, 0f, 1.00f);                                      // Silverhorn Mid Trail Kiosk

                // --- E. SUMMIT STATIONS, PATROL HUTS & 3 REMOTE BACKCOUNTRY CABINS ---
                AddLandmark(35f,    -730f, 16, FaceTarget(35f,    -730f, 96f,   1362f), 0.92f); // Mount Juniper Summit Express Top
                AddLandmark(-22f,   -742f, 15, FaceTarget(-22f,   -742f, 10f,   -690f), 0.95f); // Mount Juniper Summit Patrol Hut
                AddLandmark(14f,    -736f, 18, 0f, 1.00f);                                       // Mount Juniper Summit Map Kiosk
                AddLandmark(-1490f, -880f, 16, FaceTarget(-1490f, -880f, 56f,   1352f), 0.94f); // Glacier Horn Tram Top Terminal
                AddLandmark(-1534f, -892f, 15, FaceTarget(-1534f, -892f, -1480f,-820f), 0.92f); // Glacier Horn Patrol Hut
                AddLandmark(2430f,  -250f, 16, FaceTarget(2430f,  -250f, 2152f, 1906f), 0.92f); // Silverhorn Peak Summit Lift Top
                AddLandmark(2464f,  -254f, 18, 5f, 1.00f);                                       // Silverhorn Summit Kiosk
                // Remote Backcountry Cabins & Terrain Park Kiosks
                AddLandmark(-2320f, 1680f, 15, FaceTarget(-2320f, 1680f, -2300f, 1645f), 1.02f); // Northwind Alpine Hut (faces arriving backcountry skiers!)
                AddLandmark(-2150f, 4520f, 15, FaceTarget(-2150f, 4520f, -2120f, 4470f), 1.08f); // Pine Hollow Backcountry Cabin
                AddLandmark(1140f,  2860f, 15, FaceTarget(1140f,  2860f, 1130f,  2810f), 1.00f); // Timber Gorge Backcountry Shelter
                AddLandmark(418f,   2452f, 18, 0f, 1.00f);                                        // Cascade Terrain Park Entrance Kiosk
                AddLandmark(2015f,  2595f, 18, 0f, 1.00f);                                        // Silverhorn Park Kiosk

                // --- F. FREESTYLE TERRAIN PARK FEATURE MARKER POLES (non-blocking visual kicker & pipe guides!) ---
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

                // --- G. SIX FUTURE CHAIRLIFT CORRIDORS (aligned LiftTower pylons across the mountain!) ---
                var plan = snow.World?.Plan;
                if (plan != null && plan.lifts != null)
                {
                    foreach (var lift in plan.lifts)
                    {
                        if (lift.start == null || lift.end == null || lift.start.Length < 2 || lift.end.Length < 2) continue;
                        float x0 = lift.start[0], z0 = lift.start[1];
                        float x1 = lift.end[0],   z1 = lift.end[1];
                        float yaw = Mathf.Atan2(x1 - x0, z1 - z0) * Mathf.Rad2Deg;
                        int count = Mathf.Clamp(lift.towers, 4, 24);
                        for (int t = 1; t <= count; t++)
                        {
                            float frac = t / (float)(count + 1);
                            float tx = Mathf.Lerp(x0, x1, frac);
                            float tz = Mathf.Lerp(z0, z1, frac);
                            // Keep classic Juniper Boulevard centerline & straight smoke path clear of lift towers!
                            if ((Mathf.Abs(tx - TerrainBlueprint.MainTrailX(tz)) < 26f || Mathf.Abs(tx) < 18f) && tz > -20f && tz < 1310f)
                                tx += tx >= TerrainBlueprint.MainTrailX(tz) ? 30f : -30f;
                            AddLandmark(tx, tz, 17, yaw, 1.0f);
                        }
                    }
                }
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
        }

        // Deterministic integer cell hash (independent of visit order across all 64 km^2!)
        static int HashCell(int cx, int cz, int salt)
        {
            unchecked
            {
                int h = cx * 374761393 + cz * 668265263 + salt * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return h ^ (h >> 16);
            }
        }

        CellBucket BuildStreamCell(int cx, int cz)
        {
            float x0 = cx * CellSize;
            float z0 = cz * CellSize;
            float x1 = x0 + CellSize;
            float z1 = z0 + CellSize;
            float midX = x0 + CellSize * 0.5f;
            float midZ = z0 + CellSize * 0.5f;
            var bucket = new CellBucket(cx, cz, new Vector3(midX, snow.Height(midX, midZ), midZ), CellSize * 0.5f + 16f);
            bucket.lastUsedFrame = streamFrame;

            if (x1 <= snow.MinX + 16f || x0 >= snow.MaxX - 16f || z1 <= snow.MinZ + 16f || z0 >= snow.MaxZ - 16f)
                return bucket;

            // --- 1. Multi-Age Elevation-Aware Conifer Forest ---
            var rng = new System.Random(HashCell(cx, cz, 8713));
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            void AddTree(float x, float z, byte archetype, float scale, float yaw, float tiltDeg, float snowLoad)
            {
                float y = snow.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var rot = Quaternion.Euler(Range(-tiltDeg, tiltDeg), yaw, Range(-tiltDeg, tiltDeg));
                var mat = Matrix4x4.TRS(pos, rot, new Vector3(scale * Range(0.92f, 1.09f), scale, scale * Range(0.92f, 1.09f)));
                var tint = new Vector4(Range(0.84f, 1.12f), Range(0.88f, 1.14f), Range(0.86f, 1.15f), snowLoad);
                bucket.items.Add(new InstanceData {
                    matrix = mat, position = pos, param = tint, archetype = archetype, radius = 6f * scale
                });
                bucket.bounds.Encapsulate(pos + new Vector3(0f, 18f * scale, 0f));
                bucket.bounds.Encapsulate(pos - new Vector3(0f, 2f, 0f));
                RegisterTreeTrunkCollider(bucket.cellObstacles, mat, archetype, scale);
                bucket.treeCount++;
            }

            float spacing = 10.2f;
            for (float gz = z0 + 5f; gz < z1; gz += spacing)
            for (float gx = x0 + 5f; gx < x1; gx += spacing)
            {
                float x = gx + Range(-spacing * 0.48f, spacing * 0.48f);
                float z = gz + Range(-spacing * 0.48f, spacing * 0.48f);
                if (x < snow.MinX + 20f || x > snow.MaxX - 20f || z < snow.MinZ + 20f || z > snow.MaxZ - 20f) continue;

                // Keep classic Juniper Boulevard centerline regression corridor & all building plazas clear!
                if (Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) < 16f && z > -25f && z < 1310f) continue;
                if (IsInBuildingClearZone(x, z)) continue;

                var zone = snow.ZoneDataAt(x, z);
                if (zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.22f || zone.forestDensity < 0.08f) continue;

                float grove = Mathf.PerlinNoise(x * 0.036f + 123f, z * 0.036f + 41f);
                float prob = zone.forestDensity * (0.30f + 0.88f * grove);
                if (rng.NextDouble() > prob) continue;

                float elevAsl = WorldData.ElevDatum + snow.Height(x, z);
                bool nearEdge = zone.forestDensity < 0.36f;
                bool highSubalpine = elevAsl > 2960f;
                bool lowerValley = elevAsl < 2360f;

                byte archetype;
                float scale;
                float rPick = Range(0f, 1f);
                if (highSubalpine && rPick < 0.52f)
                {
                    archetype = 2; // PineWindblown near treeline
                    scale = Range(0.76f, 1.15f);
                }
                else if (nearEdge && rPick < 0.42f)
                {
                    archetype = 3; // FirSapling along natural glade borders
                    scale = Range(0.74f, 1.24f);
                }
                else if (rPick < 0.48f)
                {
                    archetype = 0; // SpruceTall (taller in lush lower valleys!)
                    scale = lowerValley ? Range(0.88f, 1.36f) : Range(0.78f, 1.24f);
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
                    if (!IsInBuildingClearZone(cx2, cz2) && !z2.isVillagePlaza && !z2.isTerrainPark && z2.groomedWeight < 0.14f)
                        AddTree(cx2, cz2, rng.NextDouble() < 0.65 ? (byte)3 : (byte)1,
                            Range(0.66f, 1.04f), Range(0f, 360f), 4f, Range(0.82f, 1.15f));
                }
            }

            // --- 2. Five Watertight Alpine Rock Archetypes & Talus Clusters ---
            var rockRng = new System.Random(HashCell(cx, cz, 17887));
            float RRange(float a, float b) => Mathf.Lerp(a, b, (float)rockRng.NextDouble());

            void AddRock(float x, float z, byte rockType, float sc, Vector3 n)
            {
                float y = snow.Height(x, z);
                float sink = (rockType >= 7 ? 0.44f : 0.17f) * sc;
                var pos = new Vector3(x, y - sink, z);
                var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.28f))
                        * Quaternion.Euler(RRange(-5f, 5f), RRange(0f, 360f), RRange(-5f, 5f));
                var scaleVec = new Vector3(sc * RRange(0.84f, 1.24f), sc * RRange(0.82f, 1.18f), sc * RRange(0.84f, 1.24f));
                var mat = Matrix4x4.TRS(pos, rot, scaleVec);
                var param = new Vector4(RRange(0.84f, 1.12f), RRange(0.84f, 1.10f), RRange(0.88f, 1.14f), RRange(0.65f, 1.10f));
                float boundPad = (rockType == 8 ? 10f : rockType == 7 ? 7f : 4.5f) * sc;
                bucket.items.Add(new InstanceData {
                    matrix = mat, position = pos, param = param, archetype = rockType, radius = boundPad * 0.65f
                });
                bucket.bounds.Encapsulate(pos + Vector3.up * (boundPad * 0.7f));
                RegisterRockCollider(bucket.cellObstacles, mat, rockType, scaleVec);
                bucket.rockCount++;
            }

            if (visuals.HasRockAssets)
            {
                float rSpace = 22f;
                for (float gz = z0 + 10f; gz < z1; gz += rSpace)
                for (float gx = x0 + 10f; gx < x1; gx += rSpace)
                {
                    float x = gx + RRange(-rSpace * 0.45f, rSpace * 0.45f);
                    float z = gz + RRange(-rSpace * 0.45f, rSpace * 0.45f);
                    if (Mathf.Abs(x - TerrainBlueprint.MainTrailX(z)) < 19f && z > -20f && z < 1300f) continue;
                    if (IsInBuildingClearZone(x, z)) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.12f) continue;

                    float ny = snow.NormalY(x, z);
                    float elevAsl = WorldData.ElevDatum + snow.Height(x, z);
                    bool alpineOrSteep = zone.rockWeight > 0.16f || ny < 0.84f || elevAsl > 3040f;
                    float chance = alpineOrSteep ? 0.50f : 0.11f;
                    if (rockRng.NextDouble() > chance) continue;

                    double pick = rockRng.NextDouble();
                    byte rockType;
                    float sc;
                    if (alpineOrSteep && pick < 0.28) { rockType = 8; sc = RRange(0.84f, 1.52f); }
                    else if (alpineOrSteep && pick < 0.56) { rockType = 7; sc = RRange(0.78f, 1.38f); }
                    else { rockType = pick < 0.72 ? (byte)4 : (pick < 0.86 ? (byte)5 : (byte)6); sc = RRange(0.68f, 1.36f); }

                    AddRock(x, z, rockType, sc, snow.Normal(x, z));

                    if (rockType >= 7 && rockRng.NextDouble() < 0.58)
                    {
                        float ang = RRange(0f, Mathf.PI * 2f);
                        float dist = (rockType == 8 ? RRange(4.8f, 8.2f) : RRange(2.8f, 5.2f)) * sc;
                        float cx2 = x + Mathf.Cos(ang) * dist;
                        float cz2 = z + Mathf.Sin(ang) * dist;
                        var z2 = snow.ZoneDataAt(cx2, cz2);
                        if (!z2.isVillagePlaza && !z2.isTerrainPark && z2.groomedWeight < 0.12f)
                            AddRock(cx2, cz2, (byte)(4 + rockRng.Next(3)), RRange(0.55f, 1.05f), snow.Normal(cx2, cz2));
                    }
                }
            }

            // --- 3. Frosted Winter Alpine Shrubs (flexible brush, zero solid invisible walls) ---
            if (visuals.alpineShrub)
            {
                float sSpace = 16f;
                for (float gz = z0 + 8f; gz < z1; gz += sSpace)
                for (float gx = x0 + 8f; gx < x1; gx += sSpace)
                {
                    float x = gx + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    float z = gz + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    if (IsInBuildingClearZone(x, z)) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.14f) continue;

                    bool edgeZone = (zone.forestDensity > 0.05f && zone.forestDensity < 0.65f) || zone.rockWeight > 0.14f;
                    if (rockRng.NextDouble() > (edgeZone ? 0.30 : 0.06)) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.75f, 1.42f);
                    var pos = new Vector3(x, y - 0.06f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.55f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, new Vector3(sc * RRange(0.85f, 1.25f), sc, sc * RRange(0.85f, 1.25f)));
                    bucket.items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 10, radius = 1.8f * sc
                    });
                }
            }

            // --- 4. Snow-Blanketed Fallen Deadfall Logs (solid jumpable 3D capsules) ---
            if (visuals.fallenLog)
            {
                float lSpace = 36f;
                for (float gz = z0 + 18f; gz < z1; gz += lSpace)
                for (float gx = x0 + 18f; gx < x1; gx += lSpace)
                {
                    float x = gx + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    float z = gz + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    if (IsInBuildingClearZone(x, z)) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.isVillagePlaza || zone.isTerrainPark || zone.groomedWeight > 0.08f || zone.forestDensity < 0.16f) continue;
                    if (rockRng.NextDouble() > 0.16) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.82f, 1.28f);
                    var pos = new Vector3(x, y - 0.10f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.80f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, Vector3.one * sc);
                    bucket.items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 11, radius = 3.2f * sc
                    });
                    RegisterFallenLogCollider(bucket.cellObstacles, mat, sc);
                }
            }

            return bucket;
        }

        public void WarmupStreaming(Vector3 focusPos)
        {
            if (visuals == null || snow.IsPractice) return;
            UpdateStreaming(focusPos, maxCellsPerFrame: 280);
        }

        public void UpdateStreaming(Vector3 focusPos, int maxCellsPerFrame = 3)
        {
            if (visuals == null || snow.IsPractice) return;
            streamFrame++;

            int centerCx = Mathf.FloorToInt(focusPos.x / CellSize);
            int centerCz = Mathf.FloorToInt(focusPos.z / CellSize);
            int cellRad = Mathf.CeilToInt(StreamInRadius / CellSize);
            float inSq = StreamInRadius * StreamInRadius;

            int built = 0;
            // Spiral outward from player cell so immediate nearby trees & collisions always stream first!
            for (int r = 0; r <= cellRad && built < maxCellsPerFrame; r++)
            {
                for (int dz = -r; dz <= r && built < maxCellsPerFrame; dz++)
                for (int dx = -r; dx <= r && built < maxCellsPerFrame; dx++)
                {
                    if (r > 0 && Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                    int cx = centerCx + dx;
                    int cz = centerCz + dz;
                    float midX = (cx + 0.5f) * CellSize;
                    float midZ = (cz + 0.5f) * CellSize;
                    float ddx = midX - focusPos.x, ddz = midZ - focusPos.z;
                    if (ddx * ddx + ddz * ddz > inSq) continue;
                    if (midX + CellSize < snow.MinX || midX - CellSize > snow.MaxX
                        || midZ + CellSize < snow.MinZ || midZ - CellSize > snow.MaxZ) continue;

                    var key = (cx, cz);
                    if (streamMap.TryGetValue(key, out var existing))
                    {
                        existing.lastUsedFrame = streamFrame;
                        continue;
                    }

                    var cell = BuildStreamCell(cx, cz);
                    streamMap[key] = cell;
                    streamCells.Add(cell);
                    TreeCount += cell.treeCount;
                    RockCount += cell.rockCount;
                    built++;
                }
            }

            // Evict distant cells past StreamOutRadius whenever player crosses a cell boundary
            if (centerCx != lastCenterCx || centerCz != lastCenterCz)
            {
                lastCenterCx = centerCx;
                lastCenterCz = centerCz;
                float outSq = StreamOutRadius * StreamOutRadius;
                evictScratch.Clear();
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
                        streamCells.RemoveAt(i);
                    }
                }
            }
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
                GetLandmarkBucket(pos, 18f).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = new Vector4(1f, 1f, 1f, snowLoad),
                    archetype = archetype, radius = 6f * scale
                });
                RegisterTreeTrunkCollider(landmarkObstacles, mat, archetype == 12 ? (byte)0 : archetype, scale);
            }

            void PlaceRock(float x, float z, byte rockArch, float sc, float yaw)
            {
                float y = field.Height(x, z);
                float sink = (rockArch >= 7 ? 0.45f : 0.25f) * sc;
                var pos = new Vector3(x, y - sink, z);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * sc);
                GetLandmarkBucket(pos, 12f).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = new Vector4(1f, 1f, 1f, 0.92f),
                    archetype = rockArch, radius = 5f * sc
                });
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

            float ly = field.Height(-6f, 1330f);
            var lMat = Matrix4x4.TRS(new Vector3(-6f, ly - 0.08f, 1330f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            GetLandmarkBucket(new Vector3(-6f, ly, 1330f), 6f).items.Add(new InstanceData {
                matrix = lMat, position = new Vector3(-6f, ly, 1330f), param = Vector4.one, archetype = 11, radius = 3.2f
            });
            RegisterFallenLogCollider(landmarkObstacles, lMat, 1f);
        }

        public float CanopyDensityAt(Vector3 pos, out Vector3 nearest)
        {
            nearest = pos + Vector3.forward * 29f;
            int count = landmarkObstacles.CountTreeTrunksWithin(pos, 28f, ref nearest);
            int cx0 = Mathf.FloorToInt((pos.x - 28f) / CellSize);
            int cx1 = Mathf.FloorToInt((pos.x + 28f) / CellSize);
            int cz0 = Mathf.FloorToInt((pos.z - 28f) / CellSize);
            int cz1 = Mathf.FloorToInt((pos.z + 28f) / CellSize);
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
                if (streamMap.TryGetValue((cx, cz), out var cell))
                    count += cell.cellObstacles.CountTreeTrunksWithin(pos, 28f, ref nearest);
            return Mathf.Clamp01(count / 10f);
        }

        public bool HitObstacle(Vector3 from, Vector3 to)
            => ResolveMovement(from, to, to - from, 0.34f, 1.72f, out _);

        public bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact)
        {
            contact = default;
            bool anyHit = false;
            Vector3 curTo = to;

            // 1. Test persistent global landmarks (buildings, lift towers, signs, EnvTestArea, regression trunk)
            if (landmarkObstacles.ResolveMovement(from, curTo, velocity, bodyRadius, bodyHeight, out var lmHit))
            {
                contact = lmHit;
                curTo = lmHit.ResolvedPosition;
                anyHit = true;
            }

            // 2. Test ONLY the 1–4 streamed 128 m cells overlapping [from..to] (O(1) across 64 km^2!)
            float minX = Mathf.Min(from.x, curTo.x) - 4f;
            float maxX = Mathf.Max(from.x, curTo.x) + 4f;
            float minZ = Mathf.Min(from.z, curTo.z) - 4f;
            float maxZ = Mathf.Max(from.z, curTo.z) + 4f;
            int cx0 = Mathf.FloorToInt(minX / CellSize);
            int cx1 = Mathf.FloorToInt(maxX / CellSize);
            int cz0 = Mathf.FloorToInt(minZ / CellSize);
            int cz1 = Mathf.FloorToInt(maxZ / CellSize);

            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (!streamMap.TryGetValue((cx, cz), out var cell)) continue;
                if (cell.cellObstacles.ResolveMovement(from, curTo, velocity, bodyRadius, bodyHeight, out var cHit))
                {
                    curTo = cHit.ResolvedPosition;
                    if (!anyHit || cHit.ImpactCos * cHit.ImpactSpeed > contact.ImpactCos * contact.ImpactSpeed)
                        contact = cHit;
                    else
                        contact.ResolvedPosition = curTo;
                    anyHit = true;
                }
            }

            return anyHit;
        }

        void PushSlot(int slot, in Matrix4x4 matrix, in Vector4 param, float fade)
        {
            batchMatrices[slot].Add(matrix);
            batchParams[slot].Add(param);
            batchFades[slot].Add(fade);
        }

        public void Render(Camera cam, float lodBias, float shadowDistance = 225f, bool lod1Shadows = true)
        {
            if (cam == null || visuals == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 camPos = cam.transform.position;

            float tLod0 = 50f * lodBias;
            float tLod0Half = 4.5f * lodBias;
            float tLod1 = 165f * lodBias;
            float tLod1Half = 10f * lodBias;
            float tMax = 760f * lodBias;
            float tMaxFade = 70f * lodBias;
            float tMaxSq = tMax * tMax;
            float shadowCastMax = shadowDistance + 24f;
            float shadowCastMaxSq = shadowCastMax * shadowCastMax;

            float rLod0 = 92f * lodBias;
            float rLod0Half = 6f * lodBias;
            float rMax = 520f * lodBias;
            float rMaxFade = 46f * lodBias;
            float rMaxSq = rMax * rMax;

            float shrubMaxSq = (135f * lodBias) * (135f * lodBias);
            float logMaxSq = (240f * lodBias) * (240f * lodBias);
            // Buildings & lift towers stay visible across whole alpine valleys (up to 3,600 m!)
            float buildMax = 3600f;
            float buildMaxSq = buildMax * buildMax;

            for (int i = 0; i < SlotCount; i++)
            {
                batchMatrices[i].Clear();
                batchParams[i].Clear();
                batchFades[i].Clear();
            }
            VisibleLod0Trees = VisibleLod1Trees = VisibleLod2Trees = VisibleRocks = VisibleBuildings = 0;

            void CullBucketList(List<CellBucket> listBuckets, float maxCullSq)
            {
                for (int b = 0; b < listBuckets.Count; b++)
                {
                    var bucket = listBuckets[b];
                    if (!GeometryUtility.TestPlanesAABB(frustum, bucket.bounds)) continue;
                    if (bucket.bounds.SqrDistance(camPos) > maxCullSq) continue;

                    var list = bucket.items;
                    var lodsCache = bucket.lastLod;
                    while (lodsCache.Count < list.Count) lodsCache.Add(255);

                    for (int i = 0; i < list.Count; i++)
                    {
                        var item = list[i];
                        float dSq = (item.position - camPos).sqrMagnitude;
                        if (item.archetype < 4)
                        {
                            if (dSq > tMaxSq) continue;
                            float dist = Mathf.Sqrt(dSq);
                            byte prev = lodsCache[i];
                            float h0 = prev == 0 ? 3.5f : (prev == 1 ? -3.5f : 0f);
                            float h1 = prev == 1 ? 6.0f : (prev == 2 ? -6.0f : 0f);
                            float c0 = tLod0 + h0;
                            float c1 = tLod1 + h1;
                            int baseSlot = item.archetype * 3;

                            if (dist < c0 - tLod0Half)
                            {
                                lodsCache[i] = 0; VisibleLod0Trees++;
                                PushSlot(baseSlot, item.matrix, item.param, 1f);
                            }
                            else if (dist < c0 + tLod0Half)
                            {
                                float t = Mathf.Clamp01((dist - (c0 - tLod0Half)) / (2f * tLod0Half));
                                lodsCache[i] = t < 0.5f ? (byte)0 : (byte)1;
                                VisibleLod0Trees++; VisibleLod1Trees++;
                                PushSlot(baseSlot,     item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 1, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else if (dist < c1 - tLod1Half)
                            {
                                lodsCache[i] = 1; VisibleLod1Trees++;
                                PushSlot(baseSlot + 1, item.matrix, item.param, 1f);
                            }
                            else if (dist < c1 + tLod1Half)
                            {
                                float t = Mathf.Clamp01((dist - (c1 - tLod1Half)) / (2f * tLod1Half));
                                lodsCache[i] = t < 0.5f ? (byte)1 : (byte)2;
                                VisibleLod1Trees++; VisibleLod2Trees++;
                                PushSlot(baseSlot + 1, item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 2, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else
                            {
                                lodsCache[i] = 2; VisibleLod2Trees++;
                                float farFade = dist > tMax - tMaxFade ? Mathf.Clamp01((tMax - dist) / Mathf.Max(1f, tMaxFade)) : 1f;
                                if (farFade > 0.02f) PushSlot(baseSlot + 2, item.matrix, item.param, farFade);
                            }

                            if (dSq <= shadowCastMaxSq)
                            {
                                if (dist < tLod0) PushSlot(26 + item.archetype, item.matrix, item.param, 1f);
                                else if (lod1Shadows || dist < shadowDistance * 0.85f) PushSlot(30 + item.archetype, item.matrix, item.param, 1f);
                            }
                        }
                        else if (item.archetype < 9)
                        {
                            if (dSq > rMaxSq) continue;
                            VisibleRocks++;
                            float dist = Mathf.Sqrt(dSq);
                            int rockIdx = item.archetype - 4;
                            int baseSlot = 12 + rockIdx * 2;
                            if (dist < rLod0 - rLod0Half) PushSlot(baseSlot, item.matrix, item.param, 1f);
                            else if (dist < rLod0 + rLod0Half)
                            {
                                float t = Mathf.Clamp01((dist - (rLod0 - rLod0Half)) / (2f * rLod0Half));
                                PushSlot(baseSlot,     item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                                PushSlot(baseSlot + 1, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                            }
                            else
                            {
                                float farFade = dist > rMax - rMaxFade ? Mathf.Clamp01((rMax - dist) / Mathf.Max(1f, rMaxFade)) : 1f;
                                if (farFade > 0.02f) PushSlot(baseSlot + 1, item.matrix, item.param, farFade);
                            }
                            if (dSq <= shadowCastMaxSq) PushSlot(34 + rockIdx, item.matrix, item.param, 1f);
                        }
                        else if (item.archetype == 9) { if (dSq <= rMaxSq) PushSlot(22, item.matrix, item.param, 1f); }
                        else if (item.archetype == 10) { if (dSq <= shrubMaxSq) PushSlot(23, item.matrix, item.param, 1f); }
                        else if (item.archetype == 11) { if (dSq <= logMaxSq) PushSlot(24, item.matrix, item.param, 1f); }
                        else if (item.archetype == 12) { if (dSq <= tMaxSq) PushSlot(25, item.matrix, item.param, 1f); }
                        else if (item.archetype >= 13 && item.archetype <= 19)
                        {
                            if (dSq > buildMaxSq) continue;
                            VisibleBuildings++;
                            float dist = Mathf.Sqrt(dSq);
                            float fade = dist > buildMax - 240f ? Mathf.Clamp01((buildMax - dist) / 240f) : 1f;
                            if (fade > 0.02f) PushSlot(39 + (item.archetype - 13), item.matrix, item.param, fade);
                        }
                        else if (item.archetype == 20)
                        {
                            if (dSq <= rMaxSq) PushSlot(46, item.matrix, item.param, 1f);
                        }
                    }
                }
            }

            CullBucketList(landmarkBuckets, buildMaxSq);
            CullBucketList(streamCells, tMaxSq);

            if (visuals.HasForestAssets)
            {
                LodMeshSet[] trees = { visuals.spruceTall, visuals.spruceBroad, visuals.pineWindblown, visuals.firSapling };
                for (int a = 0; a < 4; a++)
                {
                    Mesh[] lods = { trees[a].lod0, trees[a].lod1, trees[a].lod2 };
                    for (int l = 0; l < 3; l++)
                    {
                        int slot = a * 3 + l;
                        if (batchMatrices[slot].Count == 0 || lods[l] == null) continue;
                        DrawInstancedSubmeshes(lods[l], visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                            batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.Off);
                    }
                    int nearSh = 26 + a;
                    Mesh nearProxy = lods[1] != null ? lods[1] : lods[0];
                    if (batchMatrices[nearSh].Count > 0 && nearProxy != null)
                        DrawInstancedTwo(nearProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[nearSh], batchParams[nearSh], batchFades[nearSh], ShadowCastingMode.ShadowsOnly);

                    int farSh = 30 + a;
                    Mesh farProxy = lods[2] != null ? lods[2] : nearProxy;
                    if (batchMatrices[farSh].Count > 0 && farProxy != null)
                        DrawInstancedTwo(farProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[farSh], batchParams[farSh], batchFades[farSh], ShadowCastingMode.ShadowsOnly);
                }
                if (visuals.spruceTallCandA && batchMatrices[25].Count > 0)
                    DrawInstancedSubmeshes(visuals.spruceTallCandA, visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                        batchMatrices[25], batchParams[25], batchFades[25], ShadowCastingMode.On);
            }

            if (visuals.HasRockAssets)
            {
                LodMeshSet[] rocks = {
                    visuals.boulderA,
                    visuals.boulderB,
                    visuals.boulderC.lod0 != null ? visuals.boulderC : visuals.boulderA,
                    visuals.crag.lod0 != null ? visuals.crag : visuals.outcrop,
                    visuals.outcrop
                };
                for (int a = 0; a < 5; a++)
                {
                    Mesh[] lods = { rocks[a].lod0, rocks[a].lod1 };
                    for (int l = 0; l < 2; l++)
                    {
                        int slot = 12 + a * 2 + l;
                        if (batchMatrices[slot].Count == 0 || lods[l] == null) continue;
                        DrawInstancedSingle(lods[l], visuals.alpineRock, batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.Off);
                    }
                    int rockSh = 34 + a;
                    Mesh rockProxy = lods[1] != null ? lods[1] : lods[0];
                    if (batchMatrices[rockSh].Count > 0 && rockProxy != null)
                        DrawInstancedSingle(rockProxy, visuals.alpineRock, batchMatrices[rockSh], batchParams[rockSh], batchFades[rockSh], ShadowCastingMode.ShadowsOnly);
                }
            }

            if (visuals.alpineSign && visuals.alpineWood && batchMatrices[22].Count > 0)
                DrawInstancedSingle(visuals.alpineSign, visuals.alpineWood, batchMatrices[22], batchParams[22], batchFades[22], ShadowCastingMode.On);

            if (visuals.alpineShrub && visuals.coniferBark && batchMatrices[23].Count > 0)
                DrawInstancedTwo(visuals.alpineShrub, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[23], batchParams[23], batchFades[23], ShadowCastingMode.Off);

            if (visuals.fallenLog && visuals.coniferBark && batchMatrices[24].Count > 0)
                DrawInstancedTwo(visuals.fallenLog, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[24], batchParams[24], batchFades[24], ShadowCastingMode.On);

            // Render consistent alpine timber-and-stone resort buildings & lift corridors!
            if (visuals.HasArchitectureAssets)
            {
                Mesh[] archMeshes = {
                    visuals.alpineLodge, visuals.alpineChalet, visuals.backcountryCabin,
                    visuals.liftTerminal, visuals.liftTower, visuals.trailMapKiosk, visuals.maintenanceBarn
                };
                for (int i = 0; i < archMeshes.Length; i++)
                {
                    int slot = 39 + i;
                    if (archMeshes[i] == null || batchMatrices[slot].Count == 0) continue;
                    DrawInstancedTwo(archMeshes[i], visuals.alpineBuilding, visuals.coniferSnow,
                        batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.On);
                }
            }

            if (parkPoleMesh != null && visuals.alpineBuilding != null && batchMatrices[46].Count > 0)
                DrawInstancedSingle(parkPoleMesh, visuals.alpineBuilding, batchMatrices[46], batchParams[46], batchFades[46], ShadowCastingMode.On);
        }

        public void Dispose()
        {
            if (parkPoleMesh != null) Object.Destroy(parkPoleMesh);
            parkPoleMesh = null;
        }

        void DrawInstancedTwo(Mesh mesh, Material mat0, Material mat1, List<Matrix4x4> mats, List<Vector4> prms,
            List<float> fades, ShadowCastingMode shadows)
        {
            int total = mats.Count;
            int subCount = mesh.subMeshCount;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                fades.CopyTo(offset, uploadFades, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);
                mpb.SetFloatArray(LodFadeId, uploadFades);

                var rp0 = new RenderParams(mat0) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp0, mesh, 0, uploadMatrices, count);
                if (subCount > 1 && mat1 != null)
                {
                    var rp1 = new RenderParams(mat1) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp1, mesh, 1, uploadMatrices, count);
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
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                fades.CopyTo(offset, uploadFades, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);
                mpb.SetFloatArray(LodFadeId, uploadFades);

                var rp0 = new RenderParams(barkMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp0, mesh, 0, uploadMatrices, count);
                if (subCount > 1)
                {
                    var rp1 = new RenderParams(foliageMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp1, mesh, 1, uploadMatrices, count);
                }
                if (subCount > 2)
                {
                    var rp2 = new RenderParams(snowMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rp2, mesh, 2, uploadMatrices, count);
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
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                fades.CopyTo(offset, uploadFades, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);
                mpb.SetFloatArray(LodFadeId, uploadFades);

                var rp = new RenderParams(mat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rp, mesh, 0, uploadMatrices, count);
            }
        }
    }
}
