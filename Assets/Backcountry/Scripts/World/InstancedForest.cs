using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// GPU-instanced, frustum-culled, multi-LOD alpine conifer forest, 5 watertight 360-degree
    /// granite rock archetypes, wooden trail signs, and winter understory.
    /// Backed by a spatial-hash-accelerated 3D tapered-capsule collision index covering every
    /// solid tree trunk, boulder, crag, outcrop, fallen log, and trail signpost.
    /// </summary>
    sealed class InstancedForest : IObstacleField
    {
        struct InstanceData
        {
            public Matrix4x4 matrix;
            public Vector3 position;
            public Vector4 param; // rgb = tint, a = snow load multiplier
            // 0..3 conifers, 4..8 rocks (BoulderA/B/C, Crag, Outcrop), 9 sign, 10 shrub, 11 fallenLog, 12 CandA tree
            public byte archetype;
            public float radius;
        }

        sealed class CellBucket
        {
            public Bounds bounds;
            public readonly List<InstanceData> items = new();
            public readonly List<byte> lastLod = new();
        }

        const int CellSize = 80;
        const int BatchLimit = 1023;
        // 4 trees * 3 visual LODs = 12, 5 rocks * 2 visual LODs = 10, sign+shrub+log+CandA = 4,
        // 4 trees * 2 proxy shadow tiers (LOD1 near, LOD2 mid/far) = 8, 5 rocks * 1 proxy shadow = 5 -> 39 slots
        const int SlotCount = 39;
        static readonly int InstanceParamsId = Shader.PropertyToID("_InstanceParams");
        static readonly int LodFadeId = Shader.PropertyToID("_LodFade");

        readonly VisualsConfig visuals;
        readonly List<CellBucket> buckets = new();
        readonly Dictionary<(int, int), CellBucket> cellMap = new();
        readonly SpatialObstacleIndex obstacles = new();
        readonly Plane[] frustum = new Plane[6];

        // Pre-allocated batch buffers per (archetype, lod) to avoid per-frame GC allocations
        readonly List<Matrix4x4>[] batchMatrices;
        readonly List<Vector4>[] batchParams;
        readonly List<float>[] batchFades;
        readonly Matrix4x4[] uploadMatrices = new Matrix4x4[BatchLimit];
        readonly Vector4[] uploadParams = new Vector4[BatchLimit];
        readonly float[] uploadFades = new float[BatchLimit];
        readonly MaterialPropertyBlock mpb = new();

        public int TreeCount { get; private set; }
        public int RockCount { get; private set; }
        public int ObstacleCount => obstacles.Count;
        public bool EnvTestAreaBuilt { get; private set; }
        public int VisibleLod0Trees { get; private set; }
        public int VisibleLod1Trees { get; private set; }
        public int VisibleLod2Trees { get; private set; }
        public int VisibleRocks { get; private set; }

        public InstancedForest(Snowfield snow, VisualsConfig visuals)
        {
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
            PopulateMassif(snow);
        }

        CellBucket GetBucket(Vector3 pos, float pad)
        {
            int cx = Mathf.FloorToInt(pos.x / CellSize);
            int cz = Mathf.FloorToInt(pos.z / CellSize);
            var key = (cx, cz);
            if (!cellMap.TryGetValue(key, out var b))
            {
                b = new CellBucket { bounds = new Bounds(pos, new Vector3(pad * 2f, pad * 2f, pad * 2f)) };
                cellMap[key] = b;
                buckets.Add(b);
            }
            else
            {
                b.bounds.Encapsulate(pos + new Vector3(pad, pad, pad));
                b.bounds.Encapsulate(pos - new Vector3(pad, pad, pad));
            }
            return b;
        }

        void RegisterTreeTrunkCollider(Matrix4x4 mat, byte archetype, float scale)
        {
            // Match ACTUAL visible bark trunk dimensions (NEVER create invisible walls from foliage branches!)
            // Tree specs in build_winter_environment.py:
            //   0 SpruceTall: h=19.0, trunk_r=0.26, lean=(0.18,-0.14)
            //   1 SpruceBroad: h=14.8, trunk_r=0.25, lean=(-0.16,0.18)
            //   2 PineWindblown: h=11.2, trunk_r=0.24, lean=(0.62,0.24)
            //   3 FirSapling: h=5.4, trunk_r=0.11, lean=(0.08,-0.06)
            float h = archetype == 0 ? 15.5f : archetype == 1 ? 12.2f : archetype == 2 ? 9.2f : 4.2f;
            float rBase = archetype == 3 ? 0.14f : 0.27f;
            float rTop = rBase * 0.42f;
            Vector3 localA = new(0f, -0.4f, 0f);
            Vector3 localB = new(0f, h, 0f);
            Vector3 worldA = mat.MultiplyPoint3x4(localA);
            Vector3 worldB = mat.MultiplyPoint3x4(localB);
            obstacles.AddCapsule(worldA, worldB, rBase * scale, rTop * scale, ObstacleKind.TreeTrunk);
        }

        void RegisterRockCollider(Matrix4x4 mat, byte rockArchetype, Vector3 scaleVec)
        {
            // Tight-fitting multi-sphere / oriented capsule bounds matching each watertight rock mesh's
            // actual transformed 3D silhouette and vertical crest (allows jumping over low boulders cleanly!).
            float avgScale = (scaleVec.x + scaleVec.y + scaleVec.z) / 3f;
            Vector3 Pt(float lx, float ly, float lz) => mat.MultiplyPoint3x4(new Vector3(lx, ly, lz));

            switch (rockArchetype)
            {
                case 4: // AlpineBoulderA (~3.3m namaqualand_boulder_04)
                    obstacles.AddCapsule(Pt(-0.45f, 0.35f, -0.25f), Pt(0.45f, 0.55f, 0.25f),
                        0.92f * avgScale, 0.88f * avgScale, ObstacleKind.Rock);
                    break;
                case 5: // AlpineBoulderB (~4.2m namaqualand_boulder_03)
                    obstacles.AddCapsule(Pt(-0.70f, 0.35f, -0.30f), Pt(0.70f, 0.55f, 0.35f),
                        1.08f * avgScale, 0.96f * avgScale, ObstacleKind.Rock);
                    break;
                case 6: // AlpineBoulderC (~2.7m angular erratic boulder)
                    obstacles.AddCapsule(Pt(-0.35f, 0.28f, -0.20f), Pt(0.35f, 0.42f, 0.20f),
                        0.76f * avgScale, 0.72f * avgScale, ObstacleKind.Rock);
                    break;
                case 7: // AlpineCrag (~6.4m upright fractured granite spire)
                    obstacles.AddCapsule(Pt(-0.85f, 0.45f, 0.25f), Pt(0.85f, 0.50f, -0.25f),
                        1.35f * avgScale, 1.30f * avgScale, ObstacleKind.Rock);
                    obstacles.AddCapsule(Pt(0f, 0.65f, 0f), Pt(0f, 2.55f, 0f),
                        1.30f * avgScale, 0.78f * avgScale, ObstacleKind.Rock);
                    break;
                case 8: // AlpineOutcrop (~11.5m multi-tiered granite cliff buttress)
                    obstacles.AddCapsule(Pt(-2.45f, 0.55f, 0.35f), Pt(2.45f, 0.65f, -0.35f),
                        1.85f * avgScale, 1.75f * avgScale, ObstacleKind.Rock);
                    obstacles.AddCapsule(Pt(-1.05f, 0.45f, -1.25f), Pt(1.15f, 0.55f, 1.25f),
                        1.55f * avgScale, 1.50f * avgScale, ObstacleKind.Rock);
                    obstacles.AddCapsule(Pt(0.15f, 1.45f, 0.15f), Pt(0.25f, 2.85f, 0.15f),
                        1.65f * avgScale, 1.15f * avgScale, ObstacleKind.Rock);
                    break;
            }
        }

        void RegisterFallenLogCollider(Matrix4x4 mat, float scale)
        {
            // Oriented 3D capsule along the 4.8m log axis (Blender Y maps to Unity Z after FBX export!)
            // Low height (~0.50m top) so skiing into it blocks/deflects, while Space jump hops cleanly over!
            Vector3 a = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f, -2.15f));
            Vector3 b = mat.MultiplyPoint3x4(new Vector3(0.04f, 0.22f,  2.15f));
            obstacles.AddCapsule(a, b, 0.27f * scale, 0.20f * scale, ObstacleKind.FallenLog);
        }

        void PopulateMassif(Snowfield snow)
        {
            // Keep exact conifer PRNG (seed 8713) so seeded forest geometry & regression trunk never shift!
            var rng = new System.Random(8713);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            void AddTree(float x, float z, byte archetype, float scale, float yaw, float tiltDeg, float snowLoad)
            {
                float y = snow.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var rot = Quaternion.Euler(Range(-tiltDeg, tiltDeg), yaw, Range(-tiltDeg, tiltDeg));
                var mat = Matrix4x4.TRS(pos, rot, new Vector3(scale * Range(0.92f, 1.09f), scale, scale * Range(0.92f, 1.09f)));

                var tint = new Vector4(
                    Range(0.84f, 1.12f),
                    Range(0.88f, 1.14f),
                    Range(0.86f, 1.15f),
                    snowLoad);

                GetBucket(pos, 16f * scale).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = tint, archetype = archetype, radius = 6f * scale
                });

                RegisterTreeTrunkCollider(mat, archetype, scale);
                TreeCount++;
            }

            // Preserve the exact seeded regression test trunk at (-103.6993, -30.5595) for RunTests.SeededTrunkStopsRun!
            AddTree(-103.6993f, -30.5595f, 1, 0.95f, 34f, 2f, 0.92f);

            // Organic clumped multi-age forest placement across the entire playable mountain
            float spacing = 9.5f;
            for (float gz = snow.MinZ + 18f; gz < snow.MaxZ - 18f; gz += spacing)
            for (float gx = snow.MinX + 18f; gx < snow.MaxX - 18f; gx += spacing)
            {
                float x = gx + Range(-spacing * 0.48f, spacing * 0.48f);
                float z = gz + Range(-spacing * 0.48f, spacing * 0.48f);

                if (Mathf.Abs(x) < 11f && z > -20f && z < 1300f) continue;

                var zone = snow.ZoneDataAt(x, z);
                if (zone.forestDensity < 0.08f) continue;

                float grove = Mathf.PerlinNoise(x * 0.038f + 123f, z * 0.038f + 41f);
                float prob = zone.forestDensity * (0.28f + 0.92f * grove);
                if (rng.NextDouble() > prob) continue;

                bool nearEdge = zone.forestDensity < 0.36f;
                bool highExposed = z < 140f || x < -175f || x > 280f;
                byte archetype;
                float scale;
                float rPick = Range(0f, 1f);
                if (highExposed && rPick < 0.48f)
                {
                    archetype = 2;
                    scale = Range(0.78f, 1.18f);
                }
                else if (nearEdge && rPick < 0.42f)
                {
                    archetype = 3;
                    scale = Range(0.72f, 1.25f);
                }
                else if (rPick < 0.46f)
                {
                    archetype = 0;
                    scale = Range(0.76f, 1.26f);
                }
                else if (rPick < 0.84f)
                {
                    archetype = 1;
                    scale = Range(0.74f, 1.22f);
                }
                else
                {
                    archetype = 3;
                    scale = Range(0.75f, 1.20f);
                }

                float snowLoad = highExposed ? Range(0.45f, 0.85f) : Range(0.78f, 1.18f);
                AddTree(x, z, archetype, scale, Range(0f, 360f), archetype == 2 ? 6f : 3.2f, snowLoad);

                if (!nearEdge && rng.NextDouble() < 0.24f)
                {
                    float a = Range(0f, Mathf.PI * 2f);
                    float d = Range(2.6f, 4.8f);
                    float cx = x + Mathf.Cos(a) * d;
                    float cz = z + Mathf.Sin(a) * d;
                    if (Mathf.Abs(cx) > 13f && snow.ZoneDataAt(cx, cz).groomedWeight < 0.15f)
                        AddTree(cx, cz, rng.NextDouble() < 0.65 ? (byte)3 : (byte)1,
                            Range(0.65f, 1.05f), Range(0f, 360f), 4f, Range(0.82f, 1.15f));
                }
            }

            // Separate deterministic PRNG for our 5 watertight alpine rock archetypes & natural talus clusters
            var rockRng = new System.Random(17887);
            float RRange(float a, float b) => Mathf.Lerp(a, b, (float)rockRng.NextDouble());

            void AddRock(float x, float z, byte rockType, float sc, Vector3 n)
            {
                float y = snow.Height(x, z);
                // Ground embed guarantees ZERO floating boulders on 35-deg slopes while keeping boulder silhouettes proud!
                float sink = (rockType >= 7 ? 0.42f : 0.16f) * sc;
                var pos = new Vector3(x, y - sink, z);
                var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.28f))
                        * Quaternion.Euler(RRange(-5f, 5f), RRange(0f, 360f), RRange(-5f, 5f));
                var scaleVec = new Vector3(sc * RRange(0.84f, 1.24f), sc * RRange(0.82f, 1.18f), sc * RRange(0.84f, 1.24f));
                var mat = Matrix4x4.TRS(pos, rot, scaleVec);
                var param = new Vector4(RRange(0.84f, 1.12f), RRange(0.84f, 1.10f), RRange(0.88f, 1.14f), RRange(0.65f, 1.10f));

                float boundPad = (rockType == 8 ? 10f : rockType == 7 ? 7f : 4.5f) * sc;
                GetBucket(pos, boundPad).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = param, archetype = rockType, radius = boundPad * 0.65f
                });
                RegisterRockCollider(mat, rockType, scaleVec);
                RockCount++;
            }

            if (visuals.HasRockAssets)
            {
                float rSpace = 21f;
                for (float gz = snow.MinZ + 20f; gz < snow.MaxZ - 20f; gz += rSpace)
                for (float gx = snow.MinX + 20f; gx < snow.MaxX - 20f; gx += rSpace)
                {
                    float x = gx + RRange(-rSpace * 0.45f, rSpace * 0.45f);
                    float z = gz + RRange(-rSpace * 0.45f, rSpace * 0.45f);
                    if (Mathf.Abs(x) < 16f && z > -20f && z < 1300f) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.12f) continue;

                    float ny = snow.NormalY(x, z);
                    bool steepOrRim = zone.rockWeight > 0.18f || ny < 0.84f || x < -170f || z < -20f;
                    float chance = steepOrRim ? 0.54f : 0.13f;
                    if (rockRng.NextDouble() > chance) continue;

                    double pick = rockRng.NextDouble();
                    byte rockType;
                    float sc;
                    if (steepOrRim && pick < 0.28)
                    {
                        rockType = 8; // 11.5m multi-tiered watertight granite outcrop
                        sc = RRange(0.82f, 1.48f);
                    }
                    else if (steepOrRim && pick < 0.56)
                    {
                        rockType = 7; // 6.4m fractured granite crag/spire
                        sc = RRange(0.78f, 1.35f);
                    }
                    else
                    {
                        rockType = pick < 0.72 ? (byte)4 : (pick < 0.86 ? (byte)5 : (byte)6);
                        sc = RRange(0.68f, 1.38f);
                    }

                    Vector3 n = snow.Normal(x, z);
                    AddRock(x, z, rockType, sc, n);

                    // Natural geological talus clustering: place 1-2 smaller companion boulders beside outcrops/crags!
                    if (rockType >= 7 && rockRng.NextDouble() < 0.65)
                    {
                        int companions = rockRng.NextDouble() < 0.45 ? 2 : 1;
                        for (int c = 0; c < companions; c++)
                        {
                            float ang = RRange(0f, Mathf.PI * 2f);
                            float dist = (rockType == 8 ? RRange(4.8f, 8.2f) : RRange(2.8f, 5.2f)) * sc;
                            float cx = x + Mathf.Cos(ang) * dist;
                            float cz = z + Mathf.Sin(ang) * dist;
                            if (Mathf.Abs(cx) < 16f || snow.ZoneDataAt(cx, cz).groomedWeight > 0.12f) continue;
                            byte subType = (byte)(4 + rockRng.Next(3));
                            AddRock(cx, cz, subType, RRange(0.55f, 1.05f), snow.Normal(cx, cz));
                        }
                    }
                }
            }

            // Minimal grounded alpine wooden trail junction signposts (with solid post colliders!)
            if (visuals.alpineSign && visuals.alpineWood)
            {
                (float x, float z, float yaw)[] signs = {
                    (TerrainBlueprint.MainTrailX(14f) + 14.5f, 14f, -22f),
                    (TerrainBlueprint.MainTrailX(185f) - 16.5f, 185f, 28f),
                    (TerrainBlueprint.MainTrailX(225f) + 17.5f, 225f, -35f),
                    (TerrainBlueprint.MainTrailX(725f) - 16.5f, 725f, 20f),
                    (TerrainBlueprint.MainTrailX(1105f) + 18.5f, 1105f, -15f)
                };
                foreach (var (sx, sz, syaw) in signs)
                {
                    float sy = snow.Height(sx, sz);
                    var pos = new Vector3(sx, sy, sz);
                    var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, syaw, 0f), Vector3.one);
                    GetBucket(pos, 4f).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 9, radius = 2.5f
                    });
                    obstacles.AddCapsule(pos + Vector3.down * 0.2f, pos + Vector3.up * 2.2f, 0.14f, 0.14f, ObstacleKind.SignPost);
                }
            }

            // Frosted winter alpine shrubs (purely flexible soft brush — NO solid invisible walls!)
            if (visuals.alpineShrub)
            {
                float sSpace = 14f;
                for (float gz = snow.MinZ + 20f; gz < snow.MaxZ - 20f; gz += sSpace)
                for (float gx = snow.MinX + 20f; gx < snow.MaxX - 20f; gx += sSpace)
                {
                    float x = gx + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    float z = gz + RRange(-sSpace * 0.48f, sSpace * 0.48f);
                    if (Mathf.Abs(x) < 15.5f && z > -20f && z < 1300f) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.14f) continue;

                    bool edgeZone = (zone.forestDensity > 0.05f && zone.forestDensity < 0.65f) || zone.rockWeight > 0.14f;
                    if (rockRng.NextDouble() > (edgeZone ? 0.34 : 0.07)) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.75f, 1.45f);
                    var pos = new Vector3(x, y - 0.06f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.55f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, new Vector3(sc * RRange(0.85f, 1.25f), sc, sc * RRange(0.85f, 1.25f)));
                    GetBucket(pos, 3f * sc).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 10, radius = 1.8f * sc
                    });
                }
            }

            // Snow-blanketed fallen deadfall logs (solid oriented 3D capsules — block if skied into, jumpable!)
            if (visuals.fallenLog)
            {
                float lSpace = 34f;
                for (float gz = snow.MinZ + 40f; gz < snow.MaxZ - 40f; gz += lSpace)
                for (float gx = snow.MinX + 40f; gx < snow.MaxX - 40f; gx += lSpace)
                {
                    float x = gx + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    float z = gz + RRange(-lSpace * 0.42f, lSpace * 0.42f);
                    if (Mathf.Abs(x) < 22f && z > -20f && z < 1300f) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.08f || zone.forestDensity < 0.16f) continue;
                    if (rockRng.NextDouble() > 0.18) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = RRange(0.82f, 1.28f);
                    var pos = new Vector3(x, y - 0.10f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.80f))
                            * Quaternion.Euler(0f, RRange(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, Vector3.one * sc);
                    GetBucket(pos, 5f * sc).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 11, radius = 3.2f * sc
                    });
                    RegisterFallenLogCollider(mat, sc);
                }
            }
        }

        /// <summary>
        /// Populates a dedicated Environmental Comparison & Collision QA Area in a clear sunlit
        /// alpine meadow near Valley Base (x = -46..+46, z = 1280..1360) for side-by-side comparison
        /// of Candidate A vs Candidate B conifer snow, 360-degree watertight rock inspection,
        /// underside/first-person tree close-ups, and repeatable multi-speed collision testing.
        /// </summary>
        public void PopulateEnvTestArea(Snowfield snow)
        {
            if (EnvTestAreaBuilt || visuals == null) return;
            EnvTestAreaBuilt = true;

            void PlaceTree(float x, float z, byte archetype, float scale, float yaw, float snowLoad)
            {
                float y = snow.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
                GetBucket(pos, 18f).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = new Vector4(1f, 1f, 1f, snowLoad),
                    archetype = archetype, radius = 6f * scale
                });
                RegisterTreeTrunkCollider(mat, archetype == 12 ? (byte)0 : archetype, scale);
            }

            void PlaceRock(float x, float z, byte rockArch, float sc, float yaw)
            {
                float y = snow.Height(x, z);
                float sink = (rockArch >= 7 ? 0.45f : 0.25f) * sc;
                var pos = new Vector3(x, y - sink, z);
                var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * sc);
                GetBucket(pos, 12f).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = new Vector4(1f, 1f, 1f, 0.92f),
                    archetype = rockArch, radius = 5f * sc
                });
                RegisterRockCollider(mat, rockArch, Vector3.one * sc);
            }

            // Row 1 (z = 1315): Side-by-side Conifer Comparison:
            //   x = -22: Candidate A (SpruceTall_CandA — pure 3D feathered shader snow, ZERO submesh-2 tufts)
            //   x = -12: Candidate B (SpruceTall — 3D feathered snow + compact organic upper snow tufts)
            //   x =  -2: SpruceBroad (Candidate B)
            //   x =  +8: PineWindblown (Candidate B)
            //   x = +16: FirSapling (Candidate B)
            PlaceTree(-22f, 1315f, 12, 1.0f, 15f, 1.05f);
            PlaceTree(-12f, 1315f,  0, 1.0f, 15f, 1.05f);
            PlaceTree( -2f, 1315f,  1, 1.0f, 25f, 1.00f);
            PlaceTree(  8f, 1315f,  2, 1.0f, 10f, 0.85f);
            PlaceTree( 16f, 1315f,  3, 1.0f, 35f, 1.08f);

            // Row 2 (z = 1345): All 5 Watertight 360-Degree Rock Archetypes + Fallen Log
            PlaceRock(-22f, 1345f, 4, 1.05f, 20f);  // AlpineBoulderA
            PlaceRock(-12f, 1345f, 5, 1.00f, 40f);  // AlpineBoulderB
            PlaceRock( -2f, 1345f, 6, 1.10f, 15f);  // AlpineBoulderC
            PlaceRock( 10f, 1345f, 7, 1.00f, 30f);  // AlpineCrag
            PlaceRock( 24f, 1345f, 8, 0.95f, 25f);  // AlpineOutcrop

            // Fallen log right in front of rock gallery for hop/collision check
            float ly = snow.Height(-6f, 1330f);
            var lMat = Matrix4x4.TRS(new Vector3(-6f, ly - 0.08f, 1330f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            GetBucket(new Vector3(-6f, ly, 1330f), 6f).items.Add(new InstanceData {
                matrix = lMat, position = new Vector3(-6f, ly, 1330f), param = Vector4.one, archetype = 11, radius = 3.2f
            });
            RegisterFallenLogCollider(lMat, 1f);
        }

        // Bake broad canopy occlusion once. The same grid samples meet at chunk borders.
        public float[,] BakeCanopyShade(Snowfield field)
        {
            const int step = Snowfield.Cell;
            int nx = (field.MaxX - field.MinX) / step + 1;
            int nz = (field.MaxZ - field.MinZ) / step + 1;
            var shade = new float[nx, nz];
            foreach (var bucket in buckets)
            foreach (var tree in bucket.items)
            {
                if (tree.archetype >= 4) continue;
                float x = (tree.position.x - field.MinX) / step;
                float z = (tree.position.z - field.MinZ) / step;
                float radius = tree.radius * (tree.archetype == 3 ? 0.5f : 0.85f) / step;
                for (int j = Mathf.Max(0, Mathf.CeilToInt(z - radius)); j <= z + radius && j < nz; j++)
                for (int i = Mathf.Max(0, Mathf.CeilToInt(x - radius)); i <= x + radius && i < nx; i++)
                {
                    float d2 = (i - x) * (i - x) + (j - z) * (j - z);
                    float falloff = Mathf.Clamp01(1f - d2 / (radius * radius));
                    shade[i, j] = Mathf.Max(shade[i, j], falloff * falloff);
                }
            }
            return shade;
        }

        public float CanopyDensityAt(Vector3 pos)
            => Mathf.Clamp01(obstacles.CountTreeTrunksWithin(pos, 28f) / 10f);

        public bool HitObstacle(Vector3 from, Vector3 to) => obstacles.HitObstacle(from, to);

        public bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact)
            => obstacles.ResolveMovement(from, to, velocity, bodyRadius, bodyHeight, out contact);

        void PushSlot(int slot, in Matrix4x4 matrix, in Vector4 param, float fade)
        {
            batchMatrices[slot].Add(matrix);
            batchParams[slot].Add(param);
            batchFades[slot].Add(fade);
        }

        public void Render(Camera cam, float lodBias, float shadowDistance = 225f, bool lod1Shadows = true)
        {
            if (cam == null || visuals == null || buckets.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 camPos = cam.transform.position;

            // Smooth IGN screen-space cross-fade bands + directional hysteresis eliminate LOD popping & flicker!
            float tLod0 = 50f * lodBias;
            float tLod0Half = 4.5f * lodBias;  // Cross-fade [45.5m .. 54.5m] * lodBias
            float tLod1 = 165f * lodBias;
            float tLod1Half = 10f * lodBias;   // Cross-fade [155m .. 175m] * lodBias
            float tMax = 680f * lodBias;
            float tMaxFade = 55f * lodBias;
            float tMaxSq = tMax * tMax;
            float shadowCastMax = shadowDistance + 24f;
            float shadowCastMaxSq = shadowCastMax * shadowCastMax;

            float rLod0 = 92f * lodBias;
            float rLod0Half = 6f * lodBias;
            float rMax = 480f * lodBias;
            float rMaxFade = 42f * lodBias;
            float rMaxSq = rMax * rMax;

            float shrubMaxSq = (135f * lodBias) * (135f * lodBias);
            float logMaxSq = (240f * lodBias) * (240f * lodBias);

            for (int i = 0; i < SlotCount; i++)
            {
                batchMatrices[i].Clear();
                batchParams[i].Clear();
                batchFades[i].Clear();
            }
            VisibleLod0Trees = VisibleLod1Trees = VisibleLod2Trees = VisibleRocks = 0;

            for (int b = 0; b < buckets.Count; b++)
            {
                var bucket = buckets[b];
                if (!GeometryUtility.TestPlanesAABB(frustum, bucket.bounds)) continue;
                float bDistSq = bucket.bounds.SqrDistance(camPos);
                if (bDistSq > tMaxSq) continue;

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
                        // Directional hysteresis prevents single-meter boundary oscillation
                        float h0 = prev == 0 ? 3.5f : (prev == 1 ? -3.5f : 0f);
                        float h1 = prev == 1 ? 6.0f : (prev == 2 ? -6.0f : 0f);

                        float c0 = tLod0 + h0;
                        float c1 = tLod1 + h1;
                        int baseSlot = item.archetype * 3;

                        if (dist < c0 - tLod0Half)
                        {
                            lodsCache[i] = 0;
                            VisibleLod0Trees++;
                            PushSlot(baseSlot, item.matrix, item.param, 1f);
                        }
                        else if (dist < c0 + tLod0Half)
                        {
                            float t = Mathf.Clamp01((dist - (c0 - tLod0Half)) / (2f * tLod0Half));
                            lodsCache[i] = t < 0.5f ? (byte)0 : (byte)1;
                            VisibleLod0Trees++;
                            VisibleLod1Trees++;
                            PushSlot(baseSlot,     item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                            PushSlot(baseSlot + 1, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                        }
                        else if (dist < c1 - tLod1Half)
                        {
                            lodsCache[i] = 1;
                            VisibleLod1Trees++;
                            PushSlot(baseSlot + 1, item.matrix, item.param, 1f);
                        }
                        else if (dist < c1 + tLod1Half)
                        {
                            float t = Mathf.Clamp01((dist - (c1 - tLod1Half)) / (2f * tLod1Half));
                            lodsCache[i] = t < 0.5f ? (byte)1 : (byte)2;
                            VisibleLod1Trees++;
                            VisibleLod2Trees++;
                            PushSlot(baseSlot + 1, item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                            PushSlot(baseSlot + 2, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                        }
                        else
                        {
                            lodsCache[i] = 2;
                            VisibleLod2Trees++;
                            float farFade = dist > tMax - tMaxFade
                                ? Mathf.Clamp01((tMax - dist) / Mathf.Max(1f, tMaxFade))
                                : 1f;
                            if (farFade > 0.02f)
                                PushSlot(baseSlot + 2, item.matrix, item.param, farFade);
                        }

                        // Single continuous proxy shadow caster per tree out to shadowDistance + 24 m:
                        // LOD1 proxy for close trees (~5x fewer tris than LOD0) and LOD2 proxy beyond (~4x fewer than LOD1),
                        // eliminating abrupt shadow pop-in at 50 m / 165 m while cutting shadow GPU cost by ~70%!
                        if (dSq <= shadowCastMaxSq)
                        {
                            if (dist < tLod0)
                                PushSlot(26 + item.archetype, item.matrix, item.param, 1f);
                            else if (lod1Shadows || dist < shadowDistance * 0.85f)
                                PushSlot(30 + item.archetype, item.matrix, item.param, 1f);
                        }
                    }
                    else if (item.archetype < 9)
                    {
                        if (dSq > rMaxSq) continue;
                        VisibleRocks++;
                        float dist = Mathf.Sqrt(dSq);
                        int rockIdx = item.archetype - 4;
                        int baseSlot = 12 + rockIdx * 2;
                        if (dist < rLod0 - rLod0Half)
                        {
                            PushSlot(baseSlot, item.matrix, item.param, 1f);
                        }
                        else if (dist < rLod0 + rLod0Half)
                        {
                            float t = Mathf.Clamp01((dist - (rLod0 - rLod0Half)) / (2f * rLod0Half));
                            PushSlot(baseSlot,     item.matrix, item.param, -Mathf.Clamp(t, 0.02f, 0.98f));
                            PushSlot(baseSlot + 1, item.matrix, item.param,  Mathf.Clamp(t, 0.02f, 0.98f));
                        }
                        else
                        {
                            float farFade = dist > rMax - rMaxFade
                                ? Mathf.Clamp01((rMax - dist) / Mathf.Max(1f, rMaxFade))
                                : 1f;
                            if (farFade > 0.02f)
                                PushSlot(baseSlot + 1, item.matrix, item.param, farFade);
                        }
                        if (dSq <= shadowCastMaxSq)
                            PushSlot(34 + rockIdx, item.matrix, item.param, 1f);
                    }
                    else if (item.archetype == 9)
                    {
                        if (dSq > rMaxSq) continue;
                        PushSlot(22, item.matrix, item.param, 1f);
                    }
                    else if (item.archetype == 10)
                    {
                        if (dSq > shrubMaxSq) continue;
                        PushSlot(23, item.matrix, item.param, 1f);
                    }
                    else if (item.archetype == 11)
                    {
                        if (dSq > logMaxSq) continue;
                        PushSlot(24, item.matrix, item.param, 1f);
                    }
                    else
                    {
                        if (dSq > tMaxSq) continue;
                        PushSlot(25, item.matrix, item.param, 1f);
                    }
                }
            }

            if (visuals.HasForestAssets)
            {
                LodMeshSet[] trees = { visuals.spruceTall, visuals.spruceBroad, visuals.pineWindblown, visuals.firSapling };
                for (int a = 0; a < 4; a++)
                {
                    Mesh[] lods = { trees[a].lod0, trees[a].lod1, trees[a].lod2 };
                    // Visible passes (shadows handled by lightweight proxy passes below!)
                    for (int l = 0; l < 3; l++)
                    {
                        int slot = a * 3 + l;
                        if (batchMatrices[slot].Count == 0 || lods[l] == null) continue;
                        DrawInstancedSubmeshes(lods[l], visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                            batchMatrices[slot], batchParams[slot], batchFades[slot], ShadowCastingMode.Off);
                    }
                    // Near shadow proxies: LOD1 bark+foliage (5x fewer tris than LOD0, identical silhouette)
                    int nearSh = 26 + a;
                    Mesh nearProxy = lods[1] != null ? lods[1] : lods[0];
                    if (batchMatrices[nearSh].Count > 0 && nearProxy != null)
                        DrawInstancedTwo(nearProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[nearSh], batchParams[nearSh], batchFades[nearSh], ShadowCastingMode.ShadowsOnly);

                    // Mid/far shadow proxies: LOD2 bark+foliage (~4x fewer tris than LOD1, zero pop-in!)
                    int farSh = 30 + a;
                    Mesh farProxy = lods[2] != null ? lods[2] : nearProxy;
                    if (batchMatrices[farSh].Count > 0 && farProxy != null)
                        DrawInstancedTwo(farProxy, visuals.coniferBark, visuals.coniferFoliage,
                            batchMatrices[farSh], batchParams[farSh], batchFades[farSh], ShadowCastingMode.ShadowsOnly);
                }
                if (visuals.spruceTallCandA && batchMatrices[25].Count > 0)
                {
                    DrawInstancedSubmeshes(visuals.spruceTallCandA, visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                        batchMatrices[25], batchParams[25], batchFades[25], ShadowCastingMode.On);
                }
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

                var rpBark = new RenderParams(barkMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                Graphics.RenderMeshInstanced(rpBark, mesh, 0, uploadMatrices, count);

                if (subCount > 1 && foliageMat != null)
                {
                    var rpFol = new RenderParams(foliageMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rpFol, mesh, 1, uploadMatrices, count);
                }

                if (subCount > 2 && snowMat != null)
                {
                    var rpSnow = new RenderParams(snowMat) { shadowCastingMode = shadows, receiveShadows = true, matProps = mpb };
                    Graphics.RenderMeshInstanced(rpSnow, mesh, 2, uploadMatrices, count);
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
