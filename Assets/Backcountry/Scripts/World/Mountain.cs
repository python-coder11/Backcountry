using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Backcountry.Snowfield;

namespace Backcountry
{
    sealed class Mountain
    {
        public Snowfield Snow { get; }
        public GameObject Root { get; }
        readonly InstancedForest forest;
        readonly TerrainPark park;
        readonly Material distantPines;
        readonly WorldTerrainStreamer terrainStreamer;

        public Mountain(Transform parent, Snowfield field, Material propMaterial, VisualsConfig visuals)
        {
            Snow = field;
            Root = new GameObject(field.IsPractice ? "Practice" : "Juniper");
            Root.transform.SetParent(parent, false);

            Material terrainMat = visuals && visuals.snowTerrain ? visuals.snowTerrain : propMaterial;
            if (!field.IsPractice) AlpineRange.Build(parent, terrainMat, visuals ? visuals.tetonDem : null);

            Transform rootT = Root.transform;
            forest = new InstancedForest(field, visuals, rootT, propMaterial);

            if (field.IsOpenWorld)
            {
                park = new TerrainPark(field, rootT, propMaterial);
                distantPines = new Material(propMaterial);
                distantPines.EnableKeyword("DISTANT_PINES");
                BuildDistantPines(rootT, field.World);
                // Seamless quadtree multi-LOD terrain streaming for the 8.2 km x 8.2 km massif!
                terrainStreamer = new WorldTerrainStreamer(rootT, field, terrainMat);
                terrainStreamer.Warmup(new Vector3(0f, field.Height(0f, 0f), 0f), 225f);
                forest.WarmupStreaming(new Vector3(0f, field.Height(0f, 0f), 0f));
            }
            else
            {
                const int chunkSize = 120;
                for (int z0 = field.MinZ; z0 < field.MaxZ; z0 += chunkSize)
                {
                    int z1 = Mathf.Min(z0 + chunkSize, field.MaxZ);
                    for (int x0 = field.MinX; x0 < field.MaxX; x0 += chunkSize)
                    {
                        int x1 = Mathf.Min(x0 + chunkSize, field.MaxX);
                        BuildPracticeChunk(rootT, terrainMat, field, x0, x1, z0, z1);
                    }
                }
            }

            // Build piste boundary markers along classic Juniper Boulevard, Timberline Cut & practice lanes
            BuildMarkers(rootT, propMaterial, field);
        }

        // Two crossed triangles per crown beyond the range of the streamed collision cells.
        // Batched into 8x8 (1024 m) spatial chunks instead of 16x16 (512 m) to cut ~75 draw calls/frame!
        void BuildDistantPines(Transform parent, WorldData world)
        {
            var rng = new System.Random(5129);
            float Next() => (float)rng.NextDouble();
            for (int z0 = Snow.MinZ; z0 < Snow.MaxZ; z0 += 1024)
            for (int x0 = Snow.MinX; x0 < Snow.MaxX; x0 += 1024)
            {
                var grove = new MeshBuilder();
                for (int j = 0; j < 92; j++)
                for (int i = 0; i < 92; i++)
                {
                    float x = x0 + (i + Next()) * (1024f / 92f);
                    float z = z0 + (j + Next()) * (1024f / 92f);
                    world.SampleMasks(x, z, out float groom, out float density, out _, out byte flags);
                    if (groom > 0.15f || Next() >= density) continue;
                    Vector3 root = new(x, world.SampleBaseHeight(x, z) - 2f, z);
                    float height = 10f + 10f * Next();
                    float radius = height * (0.17f + 0.09f * Next());
                    float sun = 1f - (flags & 31) / 42f;
                    // Physically calibrated evergreen & snow-dusted crown albedos matched to lit ConiferFoliage LOD2
                    // (lit dynamically in Alpine.shader DISTANT_PINES — zero unlit glowing cyan wedges!)
                    float snowLoad = Next();
                    var shade = new Color(0.036f * sun, 0.070f * sun, 0.052f * sun, 0f);
                    var crown = Color.Lerp(
                        new Color(0.068f, 0.125f, 0.092f),
                        new Color(0.42f, 0.48f, 0.52f),
                        snowLoad * snowLoad * 0.72f) * sun;
                    crown.a = height / 20f;
                    int top = grove.Point(root + Vector3.up * height, crown);
                    var axis = new Vector3(radius, 0, radius * 0.45f);
                    grove.Triangle(top, grove.Point(root - axis, shade), grove.Point(root + axis, shade));
                    axis = new Vector3(-axis.z, 0, axis.x);
                    grove.Triangle(top, grove.Point(root - axis, shade), grove.Point(root + axis, shade));
                }
                if (grove.Count > 0) grove.Create($"Range pines {x0} {z0}", parent, distantPines, false);
            }
        }

        static void BuildPracticeChunk(Transform parent, Material material, Snowfield field,
            int x0, int x1, int z0, int z1)
        {
            int nx = (x1 - x0) / Cell + 1;
            int nz = (z1 - z0) / Cell + 1;
            int count = nx * nz;
            var verts = new Vector3[count];
            var uvs = new Vector3[count];
            var colors = new Color32[count];
            var normals = new Vector3[count];
            var tris = new int[(nx - 1) * (nz - 1) * 6];

            int idx = 0;
            for (int j = 0; j < nz; j++)
            {
                int z = z0 + j * Cell;
                for (int i = 0; i < nx; i++)
                {
                    int x = x0 + i * Cell;
                    verts[idx] = new Vector3(x, field.Height(x, z), z);
                    normals[idx] = field.Normal(x, z);
                    var zone = field.ZoneDataAt(x, z);
                    uvs[idx] = new Vector3(zone.trailCross, zone.trailAlong, 0f);
                    colors[idx] = new Color(zone.groomedWeight, zone.iceWeight, zone.rockWeight, zone.snowVariation);
                    idx++;
                }
            }

            int tri = 0;
            for (int j = 0; j < nz - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                int bl = j * nx + i;
                int br = bl + 1;
                int tl = bl + nx;
                int tr = tl + 1;
                tris[tri++] = bl; tris[tri++] = tl; tris[tri++] = br;
                tris[tri++] = br; tris[tri++] = tl; tris[tri++] = tr;
            }

            var mesh = new Mesh { name = $"Snow {x0}_{z0}" };
            if (count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.UploadMeshData(true);

            var obj = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void BuildMarkers(Transform parent, Material material, Snowfield field)
        {
            if (field.IsOpenWorld)
            {
                // Bucket trail poles into 1024 m spatial chunks so distant pistes frustum-cull cleanly
                // instead of emitting ~50 full-mountain trail meshes every frame!
                Color[] colors = { new(0.04f, 0.48f, 0.16f), new(0.04f, 0.25f, 0.76f),
                                   new(0.025f, 0.04f, 0.06f), new(0.82f, 0.08f, 0.025f) };
                var poleChunks = new Dictionary<(int, int), MeshBuilder>(32);
                foreach (var trail in field.World.Plan.trails)
                {
                    var poles = trail.poles;
                    if (poles == null || trail.difficulty >= colors.Length) continue;
                    var color = colors[trail.difficulty];
                    for (int k = 0; k + 2 < poles.Length; k += 3)
                    {
                        float side = k % 2 == 0 ? 1 : -1;
                        var offset = Quaternion.Euler(0, poles[k + 2], 0) * Vector3.right * (side * (trail.width * 0.5f + 1f));
                        float x = poles[k] + offset.x, z = poles[k + 1] + offset.z;
                        var zone = field.ZoneDataAt(x, z);
                        if (zone.isVillagePlaza || zone.isTerrainPark || zone.trailId != 0 && zone.trailId != trail.id) continue;
                        var key = (Mathf.FloorToInt(x / 1024f), Mathf.FloorToInt(z / 1024f));
                        if (!poleChunks.TryGetValue(key, out var markers))
                        {
                            markers = new MeshBuilder();
                            poleChunks[key] = markers;
                        }
                        var p = new Vector3(x, Snow.Height(x, z) - 0.25f, z);
                        markers.Tube(p, p + Vector3.up * 2.55f, 0.048f, 0.036f, color, 5);
                        markers.Tube(p + Vector3.up * 1.96f, p + Vector3.up * 2.16f, 0.065f, 0.065f, Color.white, 5);
                        markers.Tube(p + Vector3.up * 2.16f, p + Vector3.up * 2.55f, 0.095f, 0.095f, color, 5);
                    }
                }
                foreach (var kv in poleChunks)
                    if (kv.Value.Count > 0)
                        kv.Value.Create($"Piste chunk {kv.Key.Item1}_{kv.Key.Item2}", parent, material, false);
            }
            for (int z = Start; z < End; z += 160)
            {
                var flags = new MeshBuilder();
                for (int step = z; step < z + 160 && step < End; step += 40)
                {
                    if (step < -20 || step > Finish + 40) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (field.IsPractice)
                        {
                            Marker(flags, Trail(step) + 14.5f * side, step, side, true);
                            Marker(flags, Trail(step + 20) + 14.5f * side, step + 20, side, true);
                        }
                        else if (step % 80 == 0 || step % 80 == 40)
                        {
                            Marker(flags, Trail(step + 12) + 15.8f * side, step + 12, side, false);
                        }
                    }

                    if (!field.IsPractice && step >= 240 && step <= 1040 && step % 80 == 0)
                    {
                        float fx = TerrainBlueprint.ForestTrailX(step + 24);
                        Marker(flags, fx - 6.8f, step + 24, -1, false, isForestTrail: true);
                        Marker(flags, fx + 6.8f, step + 24, 1, false, isForestTrail: true);
                    }

                    if (field.IsPractice)
                    {
                        for (int j = step; j < step + 40; j += 10)
                        {
                            for (int side = -1; side <= 1; side += 2)
                            {
                                float x = Trail(j) + side * 6;
                                Vector3 Mark(float dx, float dz) => new(x + dx, Snow.Height(x + dx, j + dz) + .024f, j + dz);
                                flags.Face(Mark(-.6f, 0), Mark(-.6f, .17f), Mark(.6f, .17f), Mark(.6f, 0), new Color(.08f, .35f, .55f));
                            }
                        }
                    }
                }
                if (flags.Count > 0) flags.Create($"Piste {z}", parent, material);
            }
        }

        void Marker(MeshBuilder mesh, float x, float z, int side, bool practice, bool isForestTrail = false)
        {
            Vector3 p = new(x, Snow.Height(x, z) - .2f, z);
            Vector3 up = Vector3.up, outwards = side * Vector3.right;
            Color poleCol = isForestTrail ? new Color(.14f, .34f, .62f) : new Color(.78f, .19f, .05f);
            Color bandCol = new Color(.88f, .90f, .93f);
            float h = isForestTrail ? 2.15f : 2.55f;
            mesh.Tube(p, p + up * h, .036f, .026f, poleCol, 6);
            if (practice || !isForestTrail)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector3 a = p + up * (1.15f + .36f * i), b = a + outwards * .36f;
                    mesh.Face(a, a + up * .36f, b + up * .36f, b, i == 1 ? bandCol : poleCol);
                }
            }
            else
            {
                mesh.Tube(p + up * (h - 0.36f), p + up * (h - 0.04f), .038f, .034f, bandCol, 6);
            }
        }

        public void WarmupStreaming(Vector3 focusPos, float shadowDist = 225f, float lodBias = 1f)
        {
            terrainStreamer?.Warmup(focusPos, shadowDist);
            forest.WarmupStreaming(focusPos, lodBias);
        }

        public void UpdateStreaming(Vector3 focusPos, float shadowDist)
            => UpdateStreaming(focusPos, Vector3.zero, shadowDist, 1f, 0.85, 0.65);

        public void UpdateStreaming(Vector3 focusPos, Vector3 velocity, float shadowDist,
            float lodBias, double terrainBudgetMs = 0.85, double cellBudgetMs = 0.65)
        {
            terrainStreamer?.Update(focusPos, velocity, shadowDist, terrainBudgetMs, maxCommitsPerFrame: 2);
            double remainingCellBudget = System.Math.Max(0.20, cellBudgetMs - (terrainStreamer != null ? terrainStreamer.LastFrameMs * 0.35 : 0.0));
            forest.UpdateStreaming(focusPos, velocity, lodBias, maxCellsPerFrame: 2, budgetMs: remainingCellBudget);
        }

        public IObstacleField Obstacles => forest;
        public IRailField Rails => park;
        public InstancedForest Forest => forest;
        public int ActiveTerrainChunks => terrainStreamer != null ? terrainStreamer.ActiveDrawChunks : 0;
        public int PendingTerrainJobs => terrainStreamer != null ? terrainStreamer.PendingJobCount : 0;
        public int PooledTerrainTiles => terrainStreamer != null ? terrainStreamer.PooledTileCount : 0;
        public int TerrainBuiltTotal => terrainStreamer != null ? terrainStreamer.BuiltTotal : 0;
        public int LastFrameTerrainCommits => terrainStreamer != null ? terrainStreamer.LastFrameCommits : 0;
        public double LastFrameTerrainMs => terrainStreamer != null ? terrainStreamer.LastFrameMs : 0.0;
        public double LastFrameCellMs => forest != null ? forest.LastFrameCellMs : 0.0;
        public int LastFrameCellsBuilt => forest != null ? forest.LastFrameCellsBuilt : 0;
        public int ActiveForestCells => forest != null ? forest.ActiveStreamCells : 0;

        public bool HitTree(Vector3 from, Vector3 to) => forest.HitObstacle(from, to);

        public float CanopyDensityAt(Vector3 pos) => forest.CanopyDensityAt(pos);

        public void RenderForest(Camera cam, float lodBias, float shadowDistance = 225f, bool lod1Shadows = true)
            => forest.Render(cam, lodBias, shadowDistance, lod1Shadows);

        public void Dispose()
        {
            if (distantPines) Object.Destroy(distantPines);
            terrainStreamer?.Dispose();
            forest?.Dispose();
        }
    }
}
