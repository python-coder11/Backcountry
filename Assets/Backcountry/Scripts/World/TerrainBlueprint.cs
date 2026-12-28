using UnityEngine;

namespace Backcountry
{
    public enum MountainZone { Summit, GroomedMain, ForestTrail, PowderBowl, TreeGlades, MogulField, BackcountryRidge, ValleyBase }

    public struct TerrainZoneData
    {
        public MountainZone zone;
        public Surface surface;
        public float groomedWeight;
        public float iceWeight;
        public float rockWeight;
        public float snowVariation;
        public float forestDensity;
        public float trailCross;
        public float trailAlong;
    }

    public readonly struct MountainSpawn
    {
        public readonly string name;
        public readonly float x, z, heading;
        public MountainSpawn(string name, float x, float z, float heading = 0)
        {
            this.name = name;
            this.x = x;
            this.z = z;
            this.heading = heading;
        }
    }

    /// <summary>
    /// Reusable alpine mountain terrain generator & zone mask toolset.
    /// Combines ridged multifractal mountain relief, glacial cirque bowl sculpting,
    /// thermal talus + hydraulic gully erosion, spline-carved trails, mogul fields,
    /// and a 16-bit DEM heightmap import path for future large-scale mountains.
    /// </summary>
    public static class TerrainBlueprint
    {
        public static readonly MountainSpawn[] Spawns = {
            new("Summit", 0f, 0f, 0f),
            new("West Bowl", -118f, 185f, 16f),
            new("Timberline Cut", ForestTrailX(355f), 355f, 12f),
            new("Spruce Glades", 118f, 255f, -6f),
            new("Bumps Alley", -74f, 835f, 6f),
            new("Valley Base", 0f, 1245f, 180f)
        };

        // Main groomed boulevard centerline — kept identical to v0.2 Snowfield.Trail for regression parity.
        public static float MainTrailX(float z) => 13f * Mathf.Sin(z * .011f) + 5f * Mathf.Sin(z * .027f);

        // Winding narrow forested trail ("Timberline Cut") branching east off the main run and rejoining near the valley.
        public static float ForestTrailX(float z)
        {
            float t = Mathf.Clamp01((z - 210f) / 890f);
            float arch = Mathf.Sin(t * Mathf.PI);
            float meander = 24f * Mathf.Sin(t * Mathf.PI * 3.0f + 0.4f) + 10f * Mathf.Sin(t * Mathf.PI * 6.0f);
            return MainTrailX(z) + arch * (84f + meander);
        }

        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public static float ForestTrailMask(float x, float z)
        {
            if (z < 200f || z > 1110f) return 0f;
            float env = Smooth(200f, 245f, z) * Smooth(1110f, 1055f, z);
            float d = Mathf.Abs(x - ForestTrailX(z));
            return env * (1f - Smooth(5.2f, 10.5f, d));
        }

        public static float MainTrailMask(float x, float z)
        {
            float width = z > 1060f ? Mathf.Lerp(17f, 34f, Smooth(1060f, 1340f, z)) : 16.5f;
            float d = Mathf.Abs(x - MainTrailX(z));
            return 1f - Smooth(width - 2.5f, width + 11f, d);
        }

        public static float PowderBowlMask(float x, float z)
        {
            float bx = (x + 132f) / 108f;
            float bz = (z - 405f) / 315f;
            float r = Mathf.Sqrt(bx * bx + bz * bz);
            return 1f - Smooth(0.55f, 1.12f, r);
        }

        public static float MogulFieldMask(float x, float z)
        {
            float mx = (x + 76f) / 56f;
            float mz = (z - 920f) / 185f;
            float r = Mathf.Sqrt(mx * mx + mz * mz);
            return (1f - Smooth(0.52f, 1.05f, r)) * (1f - MainTrailMask(x, z));
        }

        public static float TreeGladesMask(float x, float z)
        {
            float gx = (x - 115f) / 115f;
            float gz = (z - 460f) / 370f;
            float r = Mathf.Sqrt(gx * gx + gz * gz);
            return (1f - Smooth(0.58f, 1.15f, r)) * (1f - MainTrailMask(x, z)) * (1f - ForestTrailMask(x, z));
        }

        public static float Fbm(float x, float z, int octaves = 4, float offset = 0f)
        {
            float sum = 0f, amp = 0.5f, norm = 0f, freq = 1f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Mathf.PerlinNoise(x * freq + offset + o * 37.3f, z * freq + offset + o * 19.7f);
                norm += amp;
                amp *= 0.5f;
                freq *= 2.04f;
            }
            return sum / norm;
        }

        public static float RidgedFbm(float x, float z, int octaves = 4, float offset = 100f)
        {
            float sum = 0f, amp = 0.5f, weight = 1f, norm = 0f, freq = 1f;
            for (int o = 0; o < octaves; o++)
            {
                float n = Mathf.PerlinNoise(x * freq + offset + o * 23.1f, z * freq + offset + o * 51.7f);
                float ridge = 1f - Mathf.Abs(n * 2f - 1f);
                ridge *= ridge * weight;
                weight = Mathf.Clamp01(ridge * 1.8f);
                sum += ridge * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.08f;
            }
            return sum / norm;
        }

        /// <summary>
        /// Build an interconnected open-world alpine massif heightfield with glacial cirque bowl,
        /// natural gradient changes, erosion gullies, sculpted groomed boulevard, forest cut,
        /// mogul field, and backcountry summit/east ridges.
        /// </summary>
        public static float[,] GenerateJuniperMassif(int minX, int maxX, int minZ, int maxZ, int cell)
        {
            int nx = (maxX - minX) / cell + 1;
            int nz = (maxZ - minZ) / cell + 1;
            var h = new float[nx, nz];

            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                float x = minX + i * cell;
                float z = minZ + j * cell;
                h[i, j] = EvaluateBaseHeight(x, z);
            }

            // Apply light thermal talus & hydraulic smoothing passes away from the main regression centerline
            // so ridges sharpen and valleys carve natural drainage gullies without altering centerline parity.
            ApplyAlpineErosion(h, minX, minZ, cell, iterations: 4);

            // Stamp crisp moguls & subtle groomed micro-rolls after erosion so features remain well-defined.
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                float x = minX + i * cell;
                float z = minZ + j * cell;
                float mogulW = MogulFieldMask(x, z);
                if (mogulW > 0.001f)
                {
                    // Natural irregular rhythmic mogul bumps + rolling terrain swells
                    float warp = (Mathf.PerlinNoise(x * 0.055f + 12f, z * 0.055f + 7f) - 0.5f) * 2.4f;
                    float m1 = Mathf.Sin((x + warp) * 0.62f) * Mathf.Cos((z + warp * 0.8f) * 0.52f);
                    float m2 = Mathf.Sin((x - warp * 0.6f) * 0.34f + 1.1f) * Mathf.Sin(z * 0.28f);
                    float roll = 1.95f * Mathf.Sin((z - 720f) * 0.048f);
                    h[i, j] += mogulW * (roll + 0.82f * m1 + 0.48f * m2);
                }
            }

            return h;
        }

        /// <summary>
        /// Reusable real-world 16-bit DEM heightmap importer for future mountain regions.
        /// Normalizes a 16-bit elevation grid onto the engine's metric coordinate system.
        /// </summary>
        public static float[,] FromDemHeightmap(ushort[,] dem, float minElevationMeters, float maxElevationMeters)
        {
            int nx = dem.GetLength(0);
            int nz = dem.GetLength(1);
            var h = new float[nx, nz];
            float span = maxElevationMeters - minElevationMeters;
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                h[i, j] = minElevationMeters + (dem[i, j] / 65535f) * span;
            return h;
        }

        static float EvaluateBaseHeight(float x, float z)
        {
            // Base spine descent: preserves Juniper Ridge's ~467 m vertical drop over 1,280 m along Z
            // while adding natural alpine pitch transitions (summit crest, mid bench, steep cruiser, valley floor).
            float baseDrop = -0.37f * z;
            // Gentle pitch modulation along the mountain (still averages ~-0.37 across 0..1280)
            float pitchWaves = 4.2f * Mathf.Sin(z * 0.0095f) - 5.2f * Mathf.Sin(z * 0.014f) + 2.3f * Mathf.Sin(z * 0.044f);
            // Natural wide alpine valley runout floor past z=1260 so players glide smoothly into an open meadow
            float valleyFloor = z > 1250f ? 0.26f * Mathf.Pow(Mathf.Min(z - 1250f, 260f), 1.04f) : 0f;

            // North summit knoll rising above the start (z < -25) for uphill ski-touring & bootpacking!
            float northPeak = 0f;
            if (z < -10f)
            {
                float nz = Smooth(-10f, -155f, z);
                float ridge = RidgedFbm(x * 0.0045f, z * 0.0045f, 4, 210f);
                northPeak = nz * (24f + 54f * ridge);
            }

            // Centerline regression safety envelope: within |x - MainTrailX(z)| < 18, keep cross-slope balanced
            // so an unsteered straight descent from (0, 0) stays within |x| < 12 and reaches z >= 1280 cleanly.
            float trailDist = Mathf.Abs(x - MainTrailX(z));
            float mainW = MainTrailMask(x, z);
            float forestW = ForestTrailMask(x, z);
            float bowlW = PowderBowlMask(x, z);
            float corridorMask = Smooth(14f, 38f, trailDist);

            // Large-scale alpine massif ribs, ridges & cirque amphitheater walls
            float macroRidge = RidgedFbm(x * 0.0028f + 4.1f, z * 0.0024f + 2.7f, 4, 15f);
            float medTerrain = Fbm(x * 0.0095f + 17f, z * 0.0085f + 9f, 4, 41f);
            float microDrift = Mathf.PerlinNoise(x * 0.072f + 90f, z * 0.064f + 13f) * 0.95f;

            // West Cirque Bowl: dramatic concave glacial amphitheater ringed by sculpted rocky west ridge
            float westWall = 0f;
            if (x < -15f)
            {
                float wx = Mathf.Max(0f, -x - 18f);
                float bowlScoop = -14f * bowlW;
                // Sculpted alpine ridge with craggy rock shoulders rather than an abrupt sheer grey wall
                float crag = RidgedFbm(x * 0.009f + 2.1f, z * 0.008f + 5.7f, 4, 311f);
                float rimRise = Mathf.Pow(Mathf.Max(0f, -x - 195f) / 210f, 1.45f) * (58f + 78f * macroRidge + 34f * crag);
                float gentleBank = wx * (0.048f + 0.14f * medTerrain);
                westWall = (gentleBank + bowlScoop + rimRise) * corridorMask;
            }

            // East Spruce Glades & Backcountry East Ridge/Saddle: rolling undulating glades rising to a skiable ridge
            float eastFlank = 0f;
            if (x > 15f)
            {
                float ex = Mathf.Max(0f, x - 18f);
                // Undulating glades up to x~220, a scenic backcountry ridge crest around x~310, dipping into east saddle!
                float ridgeArch = Mathf.Exp(-Mathf.Pow((x - 315f) / 135f, 2f)) * (48f + 46f * macroRidge);
                float farWall = Mathf.Pow(Mathf.Max(0f, x - 370f) / 160f, 1.55f) * (82f + 60f * macroRidge);
                float gentleSlope = ex * (0.048f + 0.14f * medTerrain);
                eastFlank = (gentleSlope + ridgeArch + farWall) * corridorMask;
            }

            // Flatten & bench the narrow forested trail ("Timberline Cut") gently into the east hillside
            float trailCarve = forestW > 0.01f ? -forestW * 2.4f : 0f;

            // Subtle natural cross-roll on main trail (matches v0.2 feel without pushing unsteered skier off-line)
            float subtleMainWave = 0.34f * Mathf.Sin(x * 0.13f + z * 0.059f);
            float offPisteDetail = (1f - Mathf.Max(mainW, forestW)) * (microDrift + medTerrain * 4.2f);

            return baseDrop + pitchWaves + valleyFloor + northPeak + westWall + eastFlank
                 + trailCarve + subtleMainWave + offPisteDetail;
        }

        static void ApplyAlpineErosion(float[,] h, int minX, int minZ, int cell, int iterations)
        {
            int nx = h.GetLength(0);
            int nz = h.GetLength(1);
            var temp = new float[nx, nz];
            float talusLimit = cell * 1.08f; // ~47 deg rocky talus repose angle

            for (int it = 0; it < iterations; it++)
            {
                for (int i = 1; i < nx - 1; i++)
                for (int j = 1; j < nz - 1; j++)
                {
                    float x = minX + i * cell;
                    float z = minZ + j * cell;
                    // Preserve crisp groomed main corridor untouched during thermal talus passes
                    if (Mathf.Abs(x - MainTrailX(z)) < 18f)
                    {
                        temp[i, j] = h[i, j];
                        continue;
                    }
                    float c = h[i, j];
                    float avg = 0.25f * (h[i - 1, j] + h[i + 1, j] + h[i, j - 1] + h[i, j + 1]);
                    float maxDiff = Mathf.Max(
                        Mathf.Max(Mathf.Abs(c - h[i - 1, j]), Mathf.Abs(c - h[i + 1, j])),
                        Mathf.Max(Mathf.Abs(c - h[i, j - 1]), Mathf.Abs(c - h[i, j + 1])));
                    // Smooth talus aprons below cliffs while preserving sharp crests
                    float relax = maxDiff > talusLimit ? 0.32f : 0.10f;
                    temp[i, j] = Mathf.Lerp(c, avg, relax);
                }
                for (int i = 1; i < nx - 1; i++)
                for (int j = 1; j < nz - 1; j++)
                    h[i, j] = temp[i, j];
            }
        }

        public static TerrainZoneData EvaluateZone(float x, float z, float slopeNormalY)
        {
            float mainW = MainTrailMask(x, z);
            float forestW = ForestTrailMask(x, z);
            float bowlW = PowderBowlMask(x, z);
            float mogulW = MogulFieldMask(x, z);
            float gladesW = TreeGladesMask(x, z);

            float groomedW = Mathf.Clamp01(Mathf.Max(mainW, forestW));
            // Wind-scoured exposed hardpack/ice patches on high wind-exposed crests & narrow ridge shoulders
            float windNoise = Mathf.PerlinNoise(x * 0.025f + 77f, z * 0.021f + 33f);
            float iceW = (1f - groomedW) * Smooth(0.76f, 0.90f, windNoise) * (1f - bowlW * 0.85f);
            if (z < -35f) iceW = Mathf.Max(iceW, 0.28f * Smooth(0.55f, 0.85f, windNoise));

            // Exposed alpine granite rock weight on steep cirque headwalls, high west rim & rocky outcrops
            float rockNoise = Mathf.PerlinNoise(x * 0.032f + 13f, z * 0.029f + 61f);
            float rimRock = Smooth(-210f, -310f, x) * Smooth(0.35f, 0.72f, rockNoise);
            float steepRock = Smooth(0.81f, 0.62f, slopeNormalY);
            float rockW = Mathf.Clamp01(Mathf.Max(rimRock, steepRock) * (1f - groomedW * 0.92f));

            // Forest density map: dense old-growth bordering trails, open glades in Spruce Glades,
            // zero trees on groomed pistes, open powder bowl, mogul field, or rocky alpine cliffs above treeline.
            float clump = Fbm(x * 0.014f + 5.2f, z * 0.014f + 11.4f, 3, 73f);
            float clearing = Smooth(0.32f, 0.68f, clump);
            float treeline = Smooth(-140f, 30f, z) * (1f - Smooth(0.35f, 0.65f, rockW));
            float openBowlClear = 1f - Smooth(0.10f, 0.45f, bowlW);
            float mogulClear = 1f - Smooth(0.15f, 0.55f, mogulW);
            float trailClear = 1f - Smooth(0.05f, 0.35f, groomedW);
            float gladeSpacing = Mathf.Lerp(1f, 0.72f, gladesW); // Lush yet cleanly skiable tree glades!
            float forestDensity = Mathf.Clamp01(clearing * treeline * openBowlClear * mogulClear * trailClear * gladeSpacing);

            // Nearest groomed trail UVs so corduroy ribs curve seamlessly along both Main Boulevard & Timberline Cut
            float trailCross = x - MainTrailX(z);
            float trailAlong = z;
            if (forestW > mainW)
                trailCross = x - ForestTrailX(z);

            Surface surface = Surface.Powder;
            if (groomedW > 0.45f) surface = Surface.Groomed;
            else if (iceW > 0.48f) surface = Surface.Ice;
            else if (mogulW > 0.45f) surface = Surface.Groomed; // Firm packed snow on mogul bumps

            MountainZone zone = MountainZone.BackcountryRidge;
            if (z < 45f && Mathf.Abs(x) < 60f) zone = MountainZone.Summit;
            else if (z > 1180f && Mathf.Abs(x) < 120f) zone = MountainZone.ValleyBase;
            else if (mainW > 0.45f) zone = MountainZone.GroomedMain;
            else if (forestW > 0.45f) zone = MountainZone.ForestTrail;
            else if (mogulW > 0.40f) zone = MountainZone.MogulField;
            else if (bowlW > 0.35f) zone = MountainZone.PowderBowl;
            else if (gladesW > 0.35f) zone = MountainZone.TreeGlades;

            return new TerrainZoneData {
                zone = zone,
                surface = surface,
                groomedWeight = groomedW,
                iceWeight = iceW,
                rockWeight = rockW,
                snowVariation = Mathf.PerlinNoise(x * 0.052f + 31f, z * 0.088f + 17f),
                forestDensity = forestDensity,
                trailCross = trailCross,
                trailAlong = trailAlong
            };
        }

        public static string ZoneDisplayName(MountainZone zone) => zone switch
        {
            MountainZone.Summit => "Juniper Summit",
            MountainZone.GroomedMain => "Juniper Boulevard",
            MountainZone.ForestTrail => "Timberline Cut",
            MountainZone.PowderBowl => "West Cirque Bowl",
            MountainZone.TreeGlades => "Spruce Glades",
            MountainZone.MogulField => "Bumps Alley",
            MountainZone.ValleyBase => "Alpine Valley",
            _ => "Backcountry Ridge"
        };
    }
}
