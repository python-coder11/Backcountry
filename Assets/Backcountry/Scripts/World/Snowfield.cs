using UnityEngine;

namespace Backcountry
{
    public sealed class Snowfield : ISnow
    {
        // Preserved v0.2 corridor constants for Practice course, Physics Lab & regression compatibility.
        public const int HalfWidth = 240, Start = -80, Finish = 1280, End = 1440, Cell = 2;

        // Expanded 8.2 km x 8.2 km open-world Juniper–Cascade Alpine Range bounds!
        public const int OpenMinX = WorldData.WorldMinX;
        public const int OpenMaxX = WorldData.WorldMaxX;
        public const int OpenMinZ = WorldData.WorldMinZ;
        public const int OpenMaxZ = WorldData.WorldMaxZ;

        readonly float[,] heights;
        readonly WorldData world;
        public WorldData World => world;
        public int MinX { get; }
        public int MaxX { get; }
        public int MinZ { get; }
        public int MaxZ { get; }
        public bool IsPractice { get; }
        public bool IsOpenWorld => world != null && !IsPractice;

        public static float Trail(float z) => TerrainBlueprint.MainTrailX(z);
        public static float Roughness(float x, float z) =>
            Mathf.SmoothStep(0, 1, (Mathf.Abs(x - Trail(z)) - 15) / 16);

        public Surface SurfaceAt(float x, float z)
        {
            if (IsPractice) return Practice.SurfaceAt(z);
            return ZoneDataAt(x, z).surface;
        }

        public TerrainZoneData ZoneDataAt(float x, float z)
        {
            if (IsPractice || world == null)
            {
                var surf = IsPractice
                    ? Practice.SurfaceAt(z)
                    : (TerrainBlueprint.MainTrailMask(x, z) > 0.45f ? Surface.Groomed : Surface.Powder);
                float groomed = surf == Surface.Groomed ? 1f : 0f;
                float ice = surf == Surface.Ice ? 1f : 0f;
                return new TerrainZoneData {
                    zone = MountainZone.GroomedMain,
                    surface = surf,
                    groomedWeight = groomed,
                    iceWeight = ice,
                    rockWeight = 0f,
                    snowVariation = Mathf.PerlinNoise(x * .086f + 31f, z * .17f),
                    forestDensity = 0f,
                    trailCross = x - Trail(z),
                    trailAlong = z
                };
            }
            return TerrainBlueprint.EvaluateWorldZone(world, x, z, NormalY(x, z));
        }

        public float NormalY(float x, float z)
        {
            float dx = Height(x - 2f, z) - Height(x + 2f, z);
            float dz = Height(x, z - 2f) - Height(x, z + 2f);
            return 4f / Mathf.Sqrt(dx * dx + 16f + dz * dz);
        }

        public Vector3 Normal(float x, float z)
        {
            float dx = Height(x - 1.5f, z) - Height(x + 1.5f, z);
            float dz = Height(x, z - 1.5f) - Height(x, z + 1.5f);
            return new Vector3(dx, 3f, dz).normalized;
        }

        public Snowfield(bool practice = false, VisualsConfig visuals = null)
        {
            IsPractice = practice;
            if (practice)
            {
                MinX = -HalfWidth;
                MaxX = HalfWidth;
                MinZ = Start;
                MaxZ = End;
                heights = new float[(MaxX - MinX) / Cell + 1, (MaxZ - MinZ) / Cell + 1];
                for (int i = 0; i < heights.GetLength(0); i++)
                for (int j = 0; j < heights.GetLength(1); j++)
                    heights[i, j] = Practice.Height(MinX + Cell * i, MinZ + Cell * j);
            }
            else
            {
                world = WorldData.EnsureLoaded(visuals);
                MinX = OpenMinX;
                MaxX = OpenMaxX;
                MinZ = OpenMinZ;
                MaxZ = OpenMaxZ;
            }
        }

        // Reusable constructor for external/real-world DEM elevation heightfields & flat test grids.
        public Snowfield(float[,] customHeights, int minX, int minZ)
        {
            IsPractice = false;
            heights = customHeights;
            MinX = minX;
            MinZ = minZ;
            MaxX = minX + (customHeights.GetLength(0) - 1) * Cell;
            MaxZ = minZ + (customHeights.GetLength(1) - 1) * Cell;
        }

        /// <summary>
        /// Exact height at a discrete 2 m grid vertex (MinX + i * Cell, MinZ + j * Cell).
        /// Shared identically by Height() physics interpolation and WorldTerrainStreamer LOD0 meshes.
        /// </summary>
        public float GridVertexHeight(int i, int j)
        {
            if (heights != null) return heights[i, j];
            if (world != null) return world.SampleVertexHeight(MinX + i * Cell, MinZ + j * Cell);
            return -0.37f * (MinZ + j * Cell);
        }

        // Match the rendered 2 m cell's diagonal (u + v <= 1) exactly across the entire 8.2 x 8.2 km world!
        public float Height(float x, float z)
        {
            int maxI = (MaxX - MinX) / Cell;
            int maxJ = (MaxZ - MinZ) / Cell;
            float u = Mathf.Clamp((x - MinX) / Cell, 0f, maxI);
            float v = Mathf.Clamp((z - MinZ) / Cell, 0f, maxJ);
            int i = Mathf.Min((int)u, maxI - 1);
            int j = Mathf.Min((int)v, maxJ - 1);
            u -= i;
            v -= j;
            // Fast path exact grid vertices (eliminates 2 redundant height evaluations during tile/grid sampling!)
            if (u <= 1e-6f && v <= 1e-6f) return GridVertexHeight(i, j);
            float b = GridVertexHeight(i + 1, j);
            float c = GridVertexHeight(i, j + 1);
            if (u + v <= 1f)
            {
                float a = GridVertexHeight(i, j);
                return a * (1f - u - v) + b * u + c * v;
            }
            float d = GridVertexHeight(i + 1, j + 1);
            return d * (u + v - 1f) + b * (1f - v) + c * (1f - u);
        }
    }
}
