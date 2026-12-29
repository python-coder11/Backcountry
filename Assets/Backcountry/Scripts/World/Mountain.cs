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
        readonly WorldTerrainStreamer terrainStreamer;

        public Mountain(Transform parent, Snowfield field, Material propMaterial, VisualsConfig visuals)
        {
            Snow = field;
            Root = new GameObject(field.IsPractice ? "Practice" : "Juniper");
            Root.transform.SetParent(parent, false);

            Material terrainMat = visuals && visuals.snowTerrain ? visuals.snowTerrain : propMaterial;
            if (!field.IsPractice) AlpineRange.Build(parent, terrainMat, visuals ? visuals.tetonDem : null);

            Transform rootT = Root.transform;
            forest = new InstancedForest(field, visuals);

            if (field.IsOpenWorld)
            {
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

        public void WarmupStreaming(Vector3 focusPos, float shadowDist = 225f)
        {
            terrainStreamer?.Warmup(focusPos, shadowDist);
            forest.WarmupStreaming(focusPos);
        }

        public void UpdateStreaming(Vector3 focusPos, float shadowDist)
        {
            terrainStreamer?.Update(focusPos, shadowDist, maxBuildsPerFrame: 3);
            forest.UpdateStreaming(focusPos, maxCellsPerFrame: 3);
        }

        public IObstacleField Obstacles => forest;
        public InstancedForest Forest => forest;
        public int ActiveTerrainChunks => terrainStreamer != null ? terrainStreamer.ActiveDrawChunks : 0;

        public bool HitTree(Vector3 from, Vector3 to) => forest.HitObstacle(from, to);

        public float CanopyDensityAt(Vector3 pos, out Vector3 nearest) => forest.CanopyDensityAt(pos, out nearest);

        public void RenderForest(Camera cam, float lodBias, float shadowDistance = 225f, bool lod1Shadows = true)
            => forest.Render(cam, lodBias, shadowDistance, lod1Shadows);

        public void Dispose()
        {
            terrainStreamer?.Dispose();
            forest?.Dispose();
        }
    }
}
