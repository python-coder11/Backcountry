using UnityEngine;

namespace Backcountry
{
    public sealed class Snowfield : ISnow
    {
        // Preserved v0.2 corridor constants for Practice course, Physics Lab & regression compatibility.
        public const int HalfWidth = 240, Start = -80, Finish = 1280, End = 1440, Cell = 2;

        // Expanded interconnected open-world Juniper Massif bounds (1,040 m x 1,720 m playable mountain).
        public const int OpenHalfWidth = 520, OpenStart = -220, OpenEnd = 1500;

        readonly float[,] heights;
        public int MinX { get; }
        public int MaxX { get; }
        public int MinZ { get; }
        public int MaxZ { get; }
        public bool IsPractice { get; }

        public static float Trail(float z) => TerrainBlueprint.MainTrailX(z);
        public static float Roughness(float x, float z) =>
            Mathf.SmoothStep(0, 1, (Mathf.Abs(x - Trail(z)) - 15) / 16);

        public Surface SurfaceAt(float x, float z)
        {
            if (IsPractice) return Practice.SurfaceAt(z);
            var zone = TerrainBlueprint.EvaluateZone(x, z, NormalY(x, z));
            // Steep exposed granite terrain patches respond as firm scraped hardpack rather than soft powder
            if (zone.rockWeight > 0.62f && zone.groomedWeight < 0.15f) return Surface.Ice;
            return zone.surface;
        }

        public TerrainZoneData ZoneDataAt(float x, float z)
        {
            if (IsPractice)
            {
                var surf = Practice.SurfaceAt(z);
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
            return TerrainBlueprint.EvaluateZone(x, z, NormalY(x, z));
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

        public Snowfield(bool practice = false)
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
                MinX = -OpenHalfWidth;
                MaxX = OpenHalfWidth;
                MinZ = OpenStart;
                MaxZ = OpenEnd;
                heights = TerrainBlueprint.GenerateJuniperMassif(MinX, MaxX, MinZ, MaxZ, Cell);
            }
        }

        // Reusable constructor for external/real-world DEM elevation heightfields.
        public Snowfield(float[,] customHeights, int minX, int minZ)
        {
            IsPractice = false;
            heights = customHeights;
            MinX = minX;
            MinZ = minZ;
            MaxX = minX + (customHeights.GetLength(0) - 1) * Cell;
            MaxZ = minZ + (customHeights.GetLength(1) - 1) * Cell;
        }

        // Match the rendered cell's diagonal exactly across the entire open-world heightfield.
        public float Height(float x, float z)
        {
            float u = Mathf.Clamp((x - MinX) / Cell, 0, heights.GetLength(0) - 1);
            float v = Mathf.Clamp((z - MinZ) / Cell, 0, heights.GetLength(1) - 1);
            int i = Mathf.Min((int)u, heights.GetLength(0) - 2);
            int j = Mathf.Min((int)v, heights.GetLength(1) - 2);
            u -= i;
            v -= j;
            float b = heights[i + 1, j], c = heights[i, j + 1];
            return u + v <= 1
                ? heights[i, j] * (1 - u - v) + b * u + c * v
                : heights[i + 1, j + 1] * (u + v - 1) + b * (1 - v) + c * (1 - u);
        }
    }
}
