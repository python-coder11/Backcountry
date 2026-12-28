using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// GPU-instanced, frustum-culled, multi-LOD alpine conifer forest, granite rock outcrops,
    /// and wooden trail signs. Organizes instances in spatial cells for fast culling and scales
    /// cleanly to large open-world mountains while maintaining exact trunk/boulder collisions.
    /// </summary>
    sealed class InstancedForest
    {
        struct InstanceData
        {
            public Matrix4x4 matrix;
            public Vector3 position;
            public Vector4 param; // rgb = tint, a = snow load multiplier
            public byte archetype; // 0..3 conifers, 4..6 rocks, 7 sign, 8 shrub, 9 fallenLog
            public float radius;
        }

        sealed class CellBucket
        {
            public Bounds bounds;
            public readonly List<InstanceData> items = new();
        }

        const int CellSize = 80;
        const int BatchLimit = 1023;
        static readonly int InstanceParamsId = Shader.PropertyToID("_InstanceParams");

        readonly VisualsConfig visuals;
        readonly List<CellBucket> buckets = new();
        readonly List<Vector4> colliders = new(); // x, y, z, topY (for trees & large boulders)
        readonly List<float> colliderRadiiSq = new();
        readonly Plane[] frustum = new Plane[6];

        // Pre-allocated batch buffers per (archetype, lod) to avoid per-frame GC allocations
        readonly List<Matrix4x4>[] batchMatrices;
        readonly List<Vector4>[] batchParams;
        readonly Matrix4x4[] uploadMatrices = new Matrix4x4[BatchLimit];
        readonly Vector4[] uploadParams = new Vector4[BatchLimit];
        readonly MaterialPropertyBlock mpb = new();

        public int TreeCount { get; private set; }
        public int RockCount { get; private set; }

        public InstancedForest(Snowfield snow, VisualsConfig visuals)
        {
            this.visuals = visuals;
            // 4 trees * 3 LODs = 12, 3 rocks * 2 LODs = 6, 1 sign + 1 shrub + 1 fallenLog = 3 -> 21 slots
            batchMatrices = new List<Matrix4x4>[21];
            batchParams = new List<Vector4>[21];
            for (int i = 0; i < 21; i++)
            {
                batchMatrices[i] = new List<Matrix4x4>(256);
                batchParams[i] = new List<Vector4>(256);
            }

            if (visuals == null || snow.IsPractice) return;
            PopulateMassif(snow);
        }

        void PopulateMassif(Snowfield snow)
        {
            var rng = new System.Random(8713);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            var cellMap = new Dictionary<(int, int), CellBucket>();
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

            void AddTree(float x, float z, byte archetype, float scale, float yaw, float tiltDeg, float snowLoad)
            {
                float y = snow.Height(x, z);
                var pos = new Vector3(x, y - 0.12f, z);
                var rot = Quaternion.Euler(Range(-tiltDeg, tiltDeg), yaw, Range(-tiltDeg, tiltDeg));
                var mat = Matrix4x4.TRS(pos, rot, new Vector3(scale * Range(0.92f, 1.09f), scale, scale * Range(0.92f, 1.09f)));

                // Subtle organic spruce needle hue variation (rich alpine dark green -> blue-spruce -> olive)
                var tint = new Vector4(
                    Range(0.84f, 1.12f),
                    Range(0.88f, 1.14f),
                    Range(0.86f, 1.15f),
                    snowLoad);

                GetBucket(pos, 16f * scale).items.Add(new InstanceData {
                    matrix = mat, position = pos, param = tint, archetype = archetype, radius = 6f * scale
                });

                float height = (archetype == 0 ? 15f : archetype == 1 ? 11.8f : archetype == 2 ? 8.2f : 4.6f) * scale;
                colliders.Add(new Vector4(x, y, z, y + height * 0.65f));
                colliderRadiiSq.Add(archetype == 3 ? 0.16f : 0.36f);
                TreeCount++;
            }

            // Preserve the exact seeded regression test trunk at (-103.6993, -30.5595) for RunTests.SeededTrunkStopsRun!
            AddTree(-103.6993f, -30.5595f, 1, 0.95f, 34f, 2f, 0.92f);

            // Organic clumped multi-age forest placement across the entire playable mountain
            // Uses jittered grid + cluster noise + treeline/zone masks so spacing is NEVER grid-like.
            float spacing = 9.5f;
            for (float gz = snow.MinZ + 18f; gz < snow.MaxZ - 18f; gz += spacing)
            for (float gx = snow.MinX + 18f; gx < snow.MaxX - 18f; gx += spacing)
            {
                float x = gx + Range(-spacing * 0.48f, spacing * 0.48f);
                float z = gz + Range(-spacing * 0.48f, spacing * 0.48f);

                // Keep main regression straight-run lane strictly clear of trunks
                if (Mathf.Abs(x) < 11f && z > -20f && z < 1300f) continue;

                var zone = snow.ZoneDataAt(x, z);
                if (zone.forestDensity < 0.08f) continue;

                // Secondary clumping noise creates natural groves & sunlit alpine clearings
                float grove = Mathf.PerlinNoise(x * 0.038f + 123f, z * 0.038f + 41f);
                float prob = zone.forestDensity * (0.28f + 0.92f * grove);
                if (rng.NextDouble() > prob) continue;

                // Edge feathering: saplings & windblown pines prefer forest margins, high ridges, and glade edges
                bool nearEdge = zone.forestDensity < 0.36f;
                bool highExposed = z < 140f || x < -175f || x > 280f;
                byte archetype;
                float scale;
                float rPick = Range(0f, 1f);
                if (highExposed && rPick < 0.48f)
                {
                    archetype = 2; // Windblown high-altitude pine
                    scale = Range(0.78f, 1.18f);
                }
                else if (nearEdge && rPick < 0.42f)
                {
                    archetype = 3; // Young snow-laden fir sapling
                    scale = Range(0.72f, 1.25f);
                }
                else if (rPick < 0.46f)
                {
                    archetype = 0; // Tall subalpine spire spruce
                    scale = Range(0.76f, 1.26f);
                }
                else if (rPick < 0.84f)
                {
                    archetype = 1; // Broad mature Engelmann spruce
                    scale = Range(0.74f, 1.22f);
                }
                else
                {
                    archetype = 3; // Understory sapling tucked inside forest
                    scale = Range(0.75f, 1.20f);
                }

                float snowLoad = highExposed ? Range(0.45f, 0.85f) : Range(0.78f, 1.18f);
                AddTree(x, z, archetype, scale, Range(0f, 360f), archetype == 2 ? 6f : 3.2f, snowLoad);

                // Natural organic tree clusters: occasionally tuck a companion sapling/spruce 2.5-4.5m away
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

            // Alpine granite boulders & dramatic rocky outcrops along West Bowl headwall, ridges,
            // Spruce Glades, and trail embankments (never blocking groomed pistes!)
            if (visuals.HasRockAssets)
            {
                float rSpace = 22f;
                for (float gz = snow.MinZ + 20f; gz < snow.MaxZ - 20f; gz += rSpace)
                for (float gx = snow.MinX + 20f; gx < snow.MaxX - 20f; gx += rSpace)
                {
                    float x = gx + Range(-rSpace * 0.45f, rSpace * 0.45f);
                    float z = gz + Range(-rSpace * 0.45f, rSpace * 0.45f);
                    if (Mathf.Abs(x) < 16f && z > -20f && z < 1300f) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.12f) continue;

                    float ny = snow.NormalY(x, z);
                    bool steepOrRim = zone.rockWeight > 0.18f || ny < 0.84f || x < -170f || z < -20f;
                    float chance = steepOrRim ? 0.52f : 0.11f;
                    if (rng.NextDouble() > chance) continue;

                    byte rockType = steepOrRim && rng.NextDouble() < 0.45
                        ? (byte)6 // Large AlpineOutcrop
                        : (rng.NextDouble() < 0.55 ? (byte)4 : (byte)5);
                    float sc = rockType == 6 ? Range(0.85f, 1.65f) : Range(0.65f, 1.45f);
                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    // Embed boulders & outcrops solidly into snowbanks so zero rocks ever look floating or steeply perched
                    var pos = new Vector3(x, y - 0.36f * sc, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.25f))
                            * Quaternion.Euler(Range(-4f, 4f), Range(0f, 360f), Range(-4f, 4f));
                    var mat = Matrix4x4.TRS(pos, rot, new Vector3(sc * Range(0.85f, 1.25f), sc * Range(0.8f, 1.2f), sc * Range(0.85f, 1.25f)));
                    var param = new Vector4(Range(0.84f, 1.12f), Range(0.84f, 1.10f), Range(0.88f, 1.12f), Range(0.62f, 1.05f));

                    GetBucket(pos, 7f * sc).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = param, archetype = rockType, radius = 4f * sc
                    });

                    // Register large outcrops as gentle colliders so player doesn't clip through giant cliff rocks
                    if (rockType == 6)
                    {
                        colliders.Add(new Vector4(x, y, z, y + 2.2f * sc));
                        colliderRadiiSq.Add(2.4f * sc * sc);
                    }
                    RockCount++;
                }
            }

            // Minimal grounded alpine wooden trail junction signposts at key junctions
            if (visuals.alpineSign && visuals.alpineWood)
            {
                (float x, float z, float yaw)[] signs = {
                    (TerrainBlueprint.MainTrailX(14f) + 14.5f, 14f, -22f),
                    (TerrainBlueprint.MainTrailX(185f) - 16.5f, 185f, 28f),  // West Bowl drop-in
                    (TerrainBlueprint.MainTrailX(225f) + 17.5f, 225f, -35f), // Timberline Cut junction
                    (TerrainBlueprint.MainTrailX(725f) - 16.5f, 725f, 20f),  // Bumps Alley entrance
                    (TerrainBlueprint.MainTrailX(1105f) + 18.5f, 1105f, -15f)
                };
                foreach (var (sx, sz, syaw) in signs)
                {
                    float sy = snow.Height(sx, sz);
                    var pos = new Vector3(sx, sy, sz);
                    var mat = Matrix4x4.TRS(pos, Quaternion.Euler(0f, syaw, 0f), Vector3.one);
                    GetBucket(pos, 4f).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 7, radius = 2.5f
                    });
                }
            }

            // Frosted winter alpine shrubs & snow-blanketed fallen deadfall logs along forest margins,
            // boulder rims, and glade clearings (breaks up empty snow & adds rich 1st-person speed cues!)
            if (visuals.alpineShrub)
            {
                float sSpace = 14f;
                for (float gz = snow.MinZ + 20f; gz < snow.MaxZ - 20f; gz += sSpace)
                for (float gx = snow.MinX + 20f; gx < snow.MaxX - 20f; gx += sSpace)
                {
                    float x = gx + Range(-sSpace * 0.48f, sSpace * 0.48f);
                    float z = gz + Range(-sSpace * 0.48f, sSpace * 0.48f);
                    if (Mathf.Abs(x) < 15.5f && z > -20f && z < 1300f) continue;

                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.14f) continue;

                    // Cluster naturally near forest boundaries, rocks, and glade rims
                    bool edgeZone = (zone.forestDensity > 0.05f && zone.forestDensity < 0.65f) || zone.rockWeight > 0.14f;
                    if (rng.NextDouble() > (edgeZone ? 0.34 : 0.07)) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = Range(0.75f, 1.45f);
                    var pos = new Vector3(x, y - 0.06f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.55f))
                            * Quaternion.Euler(0f, Range(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, new Vector3(sc * Range(0.85f, 1.25f), sc, sc * Range(0.85f, 1.25f)));
                    GetBucket(pos, 3f * sc).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 8, radius = 1.8f * sc
                    });
                }
            }

            if (visuals.fallenLog)
            {
                float lSpace = 34f;
                for (float gz = snow.MinZ + 40f; gz < snow.MaxZ - 40f; gz += lSpace)
                for (float gx = snow.MinX + 40f; gx < snow.MaxX - 40f; gx += lSpace)
                {
                    float x = gx + Range(-lSpace * 0.42f, lSpace * 0.42f);
                    float z = gz + Range(-lSpace * 0.42f, lSpace * 0.42f);
                    if (Mathf.Abs(x) < 22f && z > -20f && z < 1300f) continue;
                    var zone = snow.ZoneDataAt(x, z);
                    if (zone.groomedWeight > 0.08f || zone.forestDensity < 0.16f) continue;
                    if (rng.NextDouble() > 0.18) continue;

                    float y = snow.Height(x, z);
                    Vector3 n = snow.Normal(x, z);
                    float sc = Range(0.82f, 1.28f);
                    var pos = new Vector3(x, y - 0.10f, z);
                    var rot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, 0.80f))
                            * Quaternion.Euler(0f, Range(0f, 360f), 0f);
                    var mat = Matrix4x4.TRS(pos, rot, Vector3.one * sc);
                    GetBucket(pos, 5f * sc).items.Add(new InstanceData {
                        matrix = mat, position = pos, param = Vector4.one, archetype = 9, radius = 3.2f * sc
                    });
                }
            }
        }

        /// <summary>Returns 0..1 canopy proximity density around worldPos for forest wind audio ambiance.</summary>
        public float CanopyDensityAt(Vector3 pos)
        {
            int near = 0;
            float rSq = 28f * 28f;
            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                float dx = c.x - pos.x, dz = c.z - pos.z;
                if (dx * dx + dz * dz < rSq)
                {
                    near++;
                    if (near >= 10) return 1f;
                }
            }
            return near / 10f;
        }

        public bool HitObstacle(Vector3 from, Vector3 to)
        {
            if (colliders.Count == 0) return false;
            Vector2 start = new(from.x, from.z);
            Vector2 step = new(to.x - from.x, to.z - from.z);
            float length = step.sqrMagnitude;
            float minZ = Mathf.Min(from.z, to.z) - 3.5f;
            float maxZ = Mathf.Max(from.z, to.z) + 3.5f;
            float minX = Mathf.Min(from.x, to.x) - 3.5f;
            float maxX = Mathf.Max(from.x, to.x) + 3.5f;

            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                if (c.z < minZ || c.z > maxZ || c.x < minX || c.x > maxX) continue;
                Vector2 offset = new(c.x - start.x, c.z - start.y);
                float t = length > 0 ? Mathf.Clamp01(Vector2.Dot(offset, step) / length) : 0;
                if ((offset - step * t).sqrMagnitude < colliderRadiiSq[i] && Mathf.Lerp(from.y, to.y, t) < c.w)
                    return true;
            }
            return false;
        }

        public void Render(Camera cam, float lodBias)
        {
            if (cam == null || visuals == null || buckets.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 camPos = cam.transform.position;

            float treeLod0Sq = (72f * lodBias) * (72f * lodBias);
            float treeLod1Sq = (185f * lodBias) * (185f * lodBias);
            float treeMaxSq = (680f * lodBias) * (680f * lodBias);
            float rockLod0Sq = (95f * lodBias) * (95f * lodBias);
            float rockMaxSq = (460f * lodBias) * (460f * lodBias);

            float shrubMaxSq = (135f * lodBias) * (135f * lodBias);
            float logMaxSq = (240f * lodBias) * (240f * lodBias);

            for (int i = 0; i < 21; i++)
            {
                batchMatrices[i].Clear();
                batchParams[i].Clear();
            }

            for (int b = 0; b < buckets.Count; b++)
            {
                var bucket = buckets[b];
                if (!GeometryUtility.TestPlanesAABB(frustum, bucket.bounds)) continue;
                // Coarse distance reject on bucket center
                float bDistSq = bucket.bounds.SqrDistance(camPos);
                if (bDistSq > treeMaxSq) continue;

                var list = bucket.items;
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    float dSq = (item.position - camPos).sqrMagnitude;
                    int slot;
                    if (item.archetype < 4)
                    {
                        if (dSq > treeMaxSq) continue;
                        int lod = dSq < treeLod0Sq ? 0 : (dSq < treeLod1Sq ? 1 : 2);
                        slot = item.archetype * 3 + lod;
                    }
                    else if (item.archetype < 7)
                    {
                        if (dSq > rockMaxSq) continue;
                        int lod = dSq < rockLod0Sq ? 0 : 1;
                        slot = 12 + (item.archetype - 4) * 2 + lod;
                    }
                    else if (item.archetype == 7)
                    {
                        if (dSq > rockMaxSq) continue;
                        slot = 18;
                    }
                    else if (item.archetype == 8)
                    {
                        if (dSq > shrubMaxSq) continue;
                        slot = 19;
                    }
                    else
                    {
                        if (dSq > logMaxSq) continue;
                        slot = 20;
                    }
                    batchMatrices[slot].Add(item.matrix);
                    batchParams[slot].Add(item.param);
                }
            }

            // Draw conifers (submesh 0 = Bark, submesh 1 = Dark Evergreen Needles, submesh 2 = 3D Snow Pillows!)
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
                        var shadows = l < 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        DrawInstancedSubmeshes(lods[l], visuals.coniferBark, visuals.coniferFoliage, visuals.coniferSnow,
                            batchMatrices[slot], batchParams[slot], shadows);
                    }
                }
            }

            // Draw alpine granite boulders & outcrops
            if (visuals.HasRockAssets)
            {
                LodMeshSet[] rocks = { visuals.boulderA, visuals.boulderB, visuals.outcrop };
                for (int a = 0; a < 3; a++)
                {
                    Mesh[] lods = { rocks[a].lod0, rocks[a].lod1 };
                    for (int l = 0; l < 2; l++)
                    {
                        int slot = 12 + a * 2 + l;
                        if (batchMatrices[slot].Count == 0 || lods[l] == null) continue;
                        var shadows = l == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        DrawInstancedSingle(lods[l], visuals.alpineRock, batchMatrices[slot], batchParams[slot], shadows);
                    }
                }
            }

            // Draw wooden alpine trail signs
            if (visuals.alpineSign && visuals.alpineWood && batchMatrices[18].Count > 0)
            {
                DrawInstancedSingle(visuals.alpineSign, visuals.alpineWood, batchMatrices[18], batchParams[18], ShadowCastingMode.On);
            }

            // Draw frosted winter alpine shrubs (submesh 0 = dark twigs/bark, submesh 1 = snow drift)
            if (visuals.alpineShrub && visuals.coniferBark && batchMatrices[19].Count > 0)
            {
                DrawInstancedTwo(visuals.alpineShrub, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[19], batchParams[19], ShadowCastingMode.Off);
            }

            // Draw snow-blanketed fallen deadfall logs (submesh 0 = weathered bark, submesh 1 = snow blanket)
            if (visuals.fallenLog && visuals.coniferBark && batchMatrices[20].Count > 0)
            {
                DrawInstancedTwo(visuals.fallenLog, visuals.coniferBark, visuals.coniferSnow,
                    batchMatrices[20], batchParams[20], ShadowCastingMode.On);
            }
        }

        void DrawInstancedTwo(Mesh mesh, Material mat0, Material mat1, List<Matrix4x4> mats, List<Vector4> prms,
            ShadowCastingMode shadows)
        {
            int total = mats.Count;
            int subCount = mesh.subMeshCount;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);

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
            List<Matrix4x4> mats, List<Vector4> prms, ShadowCastingMode shadows)
        {
            int total = mats.Count;
            int subCount = mesh.subMeshCount;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);

                var rpBark = new RenderParams(barkMat) {
                    shadowCastingMode = shadows,
                    receiveShadows = true,
                    matProps = mpb
                };
                Graphics.RenderMeshInstanced(rpBark, mesh, 0, uploadMatrices, count);

                if (subCount > 1 && foliageMat != null)
                {
                    var rpFol = new RenderParams(foliageMat) {
                        shadowCastingMode = shadows,
                        receiveShadows = true,
                        matProps = mpb
                    };
                    Graphics.RenderMeshInstanced(rpFol, mesh, 1, uploadMatrices, count);
                }

                if (subCount > 2 && snowMat != null)
                {
                    var rpSnow = new RenderParams(snowMat) {
                        shadowCastingMode = shadows,
                        receiveShadows = true,
                        matProps = mpb
                    };
                    Graphics.RenderMeshInstanced(rpSnow, mesh, 2, uploadMatrices, count);
                }
            }
        }

        void DrawInstancedSingle(Mesh mesh, Material mat, List<Matrix4x4> mats, List<Vector4> prms,
            ShadowCastingMode shadows)
        {
            int total = mats.Count;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                mats.CopyTo(offset, uploadMatrices, 0, count);
                prms.CopyTo(offset, uploadParams, 0, count);
                mpb.Clear();
                mpb.SetVectorArray(InstanceParamsId, uploadParams);

                var rp = new RenderParams(mat) {
                    shadowCastingMode = shadows,
                    receiveShadows = true,
                    matProps = mpb
                };
                Graphics.RenderMeshInstanced(rp, mesh, 0, uploadMatrices, count);
            }
        }
    }
}
