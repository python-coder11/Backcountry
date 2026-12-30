using UnityEngine;

namespace Backcountry
{
    public enum MountainZone
    {
        Summit, GroomedMain, ForestTrail, PowderBowl, TreeGlades, MogulField, BackcountryRidge, ValleyBase,
        AlpinePeak, GlacierBowl, SilverhornResort, CedarForest, TerrainPark, BaseVillage, BackcountryPeak
    }

    public struct TerrainZoneData
    {
        public MountainZone zone;
        public Surface surface;
        public float groomedWeight;
        public float iceWeight;
        public float rockWeight;
        public float snowVariation;
        public float terrainShadow;
        public float forestDensity;
        public float trailCross;
        public float trailAlong;
        public byte trailId;
        public byte regionId;
        public bool isVillagePlaza;
        public bool isTerrainPark;
    }

    public readonly struct MountainSpawn
    {
        public readonly string name;
        public readonly float x, z, heading, descentMeters;
        public readonly string tag;
        public readonly string description;

        public MountainSpawn(string name, float x, float z, float heading = 0f, string tag = "", string description = "", float descentMeters = 0f)
        {
            this.name = name;
            this.x = x;
            this.z = z;
            this.heading = heading;
            this.tag = tag;
            this.description = description;
            this.descentMeters = descentMeters;
        }
    }

    /// <summary>
    /// Open-world alpine mountain zone evaluator, spawn catalog, and 16-bit DEM utility.
    /// Integrates the 8.2 km x 8.2 km Juniper–Cascade Alpine Range (WorldData) while preserving
    /// exact classic Juniper Boulevard / Timberline Cut / West Bowl / Bumps Alley regression parity!
    /// </summary>
    public static class TerrainBlueprint
    {
        // Indices 0..5 preserve exact v0.6 spawns for automated verification, Scenic, EnvQA, LodQA & Bench parity.
        // Indices 6..20 unlock all major new peaks, bowls, forest mountain, terrain park, backcountry & base village!
        public static readonly MountainSpawn[] Spawns = {
            new("Juniper Ridge",       0f,      0f,     0f,   "GROOMED  •  CENTRAL SPINE",       "Classic Juniper Boulevard drop-in continuing through Juniper Junction to the valley floor.", 5000f),
            new("West Cirque Bowl",   -118f,    185f,   16f,  "DEEP POWDER  •  CIRQUE BOWL",     "Open glacial cirque filled with untouched wind-drifted powder snow beside Juniper Boulevard."),
            new("Timberline Cut",     ForestTrailX(355f), 355f, 12f, "NARROW TRAIL  •  FORESTED","Winding blue trail carved straight through dense snow-draped old-growth spruce."),
            new("Spruce Glades",       118f,    255f,  -6f,   "TREE SKIING  •  OFF-PISTE",       "Naturally spaced evergreen glades for agile off-piste tree turns."),
            new("Bumps Alley",        -74f,     835f,   6f,   "MOGULS  •  TECHNICAL",            "Rhythmic steep mogul face testing knee absorption and quick edge changes."),
            new("Juniper Junction",  0f,      1245f,  180f, "CROSSROADS  •  TOURING & HUB",    "Juniper Mid-Mountain hub facing uphill — tour up or ski down to Juniper Base.", 4000f),
            new("Mount Juniper Summit",0f,     -740f,   20f,  "MAIN SUMMIT",  "Follow Upper Juniper Express into Juniper Boulevard, or bear east for Sentinel Face.", 6200f),
            new("Glacier Horn Summit",-1520f,  -880f,   18f,  "ALPINE PEAK",  "Highest exposed alpine horn above Glacier Cirque, Thunderhead Bowl & Grand Cascade.", 7100f),
            new("Silverhorn Peak",     2450f,  -240f,  -6f,   "EAST RESORT",  "Secondary resort mountain across Timber Creek Gorge with Sun Bowl & wide carving cruisers.", 5900f),
            new("Cedar Crest Glades",  1480f,   1380f, -10f,  "FOREST MOUNTAIN  •  GLADES",      "Heavily forested mid-mountain hub packed with long technical glades & winding forest runs."),
            new("Northwind Spire",    -2660f,   620f,   14f,  "BACKCOUNTRY PEAK",     "Wild remote backcountry peak above Ghost Basin, tree chutes & Pine Hollow Valley.", 6700f),
            new("Sunridge Overlook",  -985f,    2226f,  42f,  "OBSERVATORY SITE  •  PANORAMA",   "Panoramic ridge overlooking three valleys; plunge east down Eagle Ridge or west into Sunridge Bowl."),
            new("Cascade Terrain Park",440f,    2460f,  0f,   "FREESTYLE  •  STEEP PRO PARK",   "Steep 4-lane pro park: 14 grindable rails & boxes, 5 big-air jumps, hip & 22-ft Olympic superpipe."),
            new("Juniper Base",120f,    5060f,  180f, "FORGOTTEN VILLAGE  •  VALLEY FLOOR",   "Look uphill from the open valley runout where the main mountain descents converge."),
            new("Glacier Backside", -1650f, -995f, -133f, "BLACK  •  BEHIND THE HORN", "Drop northwest into Hidden Fork and follow Lost Creek into the woods."),
            new("Lost Creek", -3150f, -1110f, -44f, "BLUE  •  HIDDEN FORK", "Bank around the west wall into a sheltered forest valley."),
            new("Ghost Trees", -2750f, 661f, -57f, "BLACK  •  NORTHWIND", "Turn west down the wooded face toward Hidden Fork."),
            new("Pine Hollow Way", -3460f, 1930f, 36f, "GREEN  •  WEST VALLEY", "Follow the creek out of Hidden Fork to Pine Hollow."),
            new("North Star", 2484f, -391f, 163f, "BLUE  •  SILVERHORN BACKSIDE", "Ski north into the hanging valley, then swing east toward Fox Run."),
            new("High Divide", 2970f, 180f, 6f, "RIDGE  •  TWO VALLEYS", "Choose Sun Bowl to the west or Bluebird Chute to the east."),
            new("East Fork Return", 3460f, 2190f, 0f, "GREEN  •  EAST VALLEY", "Cruise through the outer woods and return to Silverhorn Base.")
        };

        // Main groomed boulevard centerline — kept identical to v0.2–v0.6 for regression parity.
        public static float MainTrailX(float z) => 13f * Mathf.Sin(z * .011f) + 5f * Mathf.Sin(z * .027f);

        // Winding narrow forested trail ("Timberline Cut") branching east off the main run.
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

        // Pure C# deterministic thread-safe 2D smooth value-gradient noise in [0, 1].
        // Safe on background worker threads and matches identically between physics & terrain jobs.
        public static float Perlin2D(float x, float z)
        {
            int xi = x >= 0f ? (int)x : (int)x - 1;
            int zi = z >= 0f ? (int)z : (int)z - 1;
            float xf = x - xi;
            float zf = z - zi;
            float u = xf * xf * (3f - 2f * xf);
            float v = zf * zf * (3f - 2f * zf);

            static float Grad(int ix, int iz, float dx, float dz)
            {
                unchecked
                {
                    int h = ix * 374761393 + iz * 668265263;
                    h = (h ^ (h >> 13)) * 1274126177;
                    h ^= h >> 16;
                    return (h & 7) switch {
                        0 =>  dx + dz,
                        1 => -dx + dz,
                        2 =>  dx - dz,
                        3 => -dx - dz,
                        4 =>  dx,
                        5 => -dx,
                        6 =>  dz,
                        _ => -dz
                    };
                }
            }

            float n00 = Grad(xi,     zi,     xf,      zf);
            float n10 = Grad(xi + 1, zi,     xf - 1f, zf);
            float n01 = Grad(xi,     zi + 1, xf,      zf - 1f);
            float n11 = Grad(xi + 1, zi + 1, xf - 1f, zf - 1f);
            float nx0 = n00 + (n10 - n00) * u;
            float nx1 = n01 + (n11 - n01) * u;
            float n = nx0 + (nx1 - nx0) * v;
            return Mathf.Clamp01(0.5f + 0.5f * n);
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
            if (z < -40f || z > 1360f) return 0f;
            float width = z > 1060f ? Mathf.Lerp(17f, 34f, Smooth(1060f, 1340f, z)) : 13.5f;
            float d = Mathf.Abs(x - MainTrailX(z));
            return (1f - Smooth(width - 2.5f, width + 5f, d)) * Smooth(-40f, 0f, z) * (1f - Smooth(1310f, 1360f, z));
        }

        public static float PowderBowlMask(float x, float z)
        {
            float bx = (x + 132f) / 108f;
            float bz = (z - 405f) / 315f;
            float r = Mathf.Sqrt(bx * bx + bz * bz);
            return 1f - Smooth(0.55f, 1.12f, r);
        }

        public static float MogulFieldMask(float x, float z) => WorldData.EvaluateMogulMask(x, z);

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
        /// Reusable real-world 16-bit DEM heightmap importer for external mountain datasets.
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

        public static TerrainZoneData EvaluateWorldZone(WorldData world, float x, float z, float slopeNormalY)
        {
            world.SampleMasks(x, z, out float groomedW, out float forestD, out float rockW, out byte flags);
            world.SampleTrailData(x, z, out float tCross, out float tAlong, out byte trailId, out byte regionId, out float trailCoherence);

            // Preserve exact crisp classic Juniper Boulevard & Timberline Cut masks in the central upper corridor
            float classicMain = MainTrailMask(x, z);
            float classicForest = ForestTrailMask(x, z);
            float classicBowl = PowderBowlMask(x, z);
            float mogulW = WorldData.EvaluateMogulMask(x, z);
            float gladesW = TreeGladesMask(x, z);

            if (classicMain > 0.01f || classicForest > 0.01f)
            {
                groomedW = Mathf.Max(groomedW, Mathf.Max(classicMain, classicForest));
                if (classicMain >= classicForest && classicMain > 0.25f)
                {
                    tCross = x - MainTrailX(z);
                    tAlong = z;
                    // Smoothly blend corduroy into packed junction snow right where classicMain hands off at Juniper Junction
                    trailCoherence = Smooth(0.25f, 0.58f, classicMain);
                }
                else if (classicForest > 0.25f)
                {
                    tCross = x - ForestTrailX(z);
                    tAlong = z;
                    trailCoherence = Smooth(0.25f, 0.58f, classicForest);
                }
                else
                {
                    trailCoherence *= 1f - Smooth(0.05f, 0.25f, Mathf.Max(classicMain, classicForest));
                }
            }

            bool isVillage = flags >= 224;
            bool inCascadeParkBounds = z > 2430f && z < 3275f && Mathf.Abs(x - WorldData.CascadeParkCenterX(z)) < 82f;
            bool inSilverhornParkBounds = z > 2580f && z < 3220f && Mathf.Abs(x - WorldData.SilverhornParkCenterX(z)) < 58f;
            bool isPark = (flags >= 192 && flags < 224) || inCascadeParkBounds || inSilverhornParkBounds;
            bool isBowl = flags >= 128 && flags < 192;
            bool isWindIce = flags >= 64 && flags < 128;

            float windNoise = Perlin2D(x * 0.025f + 77f, z * 0.021f + 33f);
            float iceW = isWindIce ? Mathf.Clamp01(0.45f + 0.45f * Smooth(0.55f, 0.85f, windNoise)) : 0f;
            if (!isBowl && !isVillage && groomedW < 0.2f)
                iceW = Mathf.Max(iceW, (1f - groomedW) * Smooth(0.78f, 0.92f, windNoise) * (1f - classicBowl * 0.85f));

            // The cliff shader uses the same half-coverage boundary. Keep named chutes skiable.
            rockW = isVillage || isPark || trailId != 0 ? 0f
                : Mathf.Max(rockW, Smooth(0.72f, 0.57f, slopeNormalY)) * (1f - groomedW);

            Surface surface = Surface.Powder;
            if (groomedW > 0.42f || isVillage || isPark) surface = Surface.Groomed;
            else if (rockW >= 0.5f) surface = Surface.Rock;
            else if (iceW > 0.48f) surface = Surface.Ice;
            else if (mogulW > 0.42f) surface = Surface.Groomed;

            MountainZone zone = MountainZone.BackcountryRidge;
            if (isVillage) zone = MountainZone.BaseVillage;
            else if (isPark) zone = MountainZone.TerrainPark;
            else if (z < 45f && z > -55f && Mathf.Abs(x) < 60f) zone = MountainZone.Summit;
            else if (z > 1180f && z < 1460f && Mathf.Abs(x) < 130f) zone = MountainZone.ValleyBase;
            else if (classicMain > 0.45f) zone = MountainZone.GroomedMain;
            else if (classicForest > 0.45f) zone = MountainZone.ForestTrail;
            else if (mogulW > 0.40f) zone = MountainZone.MogulField;
            else if (classicBowl > 0.35f) zone = MountainZone.PowderBowl;
            else if (gladesW > 0.35f) zone = MountainZone.TreeGlades;
            else if (isBowl) zone = MountainZone.GlacierBowl;
            else if (regionId >= 1 && regionId <= 6) zone = regionId == 3 ? MountainZone.BackcountryPeak : (regionId == 5 ? MountainZone.CedarForest : MountainZone.AlpinePeak);
            else if (regionId >= 7 && regionId <= 16) zone = MountainZone.PowderBowl;
            else if (groomedW > 0.42f) zone = x > 1600f ? MountainZone.SilverhornResort : MountainZone.GroomedMain;
            else if (forestD > 0.35f) zone = x > 1100f && x < 1900f ? MountainZone.CedarForest : MountainZone.TreeGlades;

            return new TerrainZoneData {
                zone = zone,
                surface = surface,
                groomedWeight = groomedW,
                iceWeight = iceW,
                rockWeight = rockW,
                terrainShadow = (flags & 31) / 31f,
                snowVariation = Mathf.Lerp(0.42f, 1.0f, Perlin2D(x * 0.052f + 31f, z * 0.088f + 17f)) * trailCoherence,
                forestDensity = forestD,
                trailCross = tCross,
                trailAlong = tAlong,
                trailId = trailId,
                regionId = regionId,
                isVillagePlaza = isVillage,
                isTerrainPark = isPark
            };
        }

        public static string FormatLocationLabel(WorldData world, in TerrainZoneData data)
        {
            if (world != null && data.trailId > 0)
            {
                var tr = world.GetTrail(data.trailId);
                if (tr != null)
                {
                    string sym = tr.difficulty switch {
                        0 => "●",
                        1 => "■",
                        2 => "◆",
                        3 => "◆◆",
                        4 => "★",
                        _ => "▲"
                    };
                    return $"{sym} {tr.name}";
                }
            }
            if (world != null && data.regionId > 0)
                return world.GetRegionName(data.regionId);
            return ZoneDisplayName(data.zone);
        }

        public static string ZoneDisplayName(MountainZone zone) => zone switch
        {
            MountainZone.Summit => "Juniper Summit",
            MountainZone.GroomedMain => "Juniper Boulevard",
            MountainZone.ForestTrail => "Timberline Cut",
            MountainZone.PowderBowl => "West Cirque Bowl",
            MountainZone.TreeGlades => "Spruce Glades",
            MountainZone.MogulField => "Bumps Alley",
            MountainZone.ValleyBase => "Mid-Mountain Crossroads",
            MountainZone.AlpinePeak => "High Alpine Peak",
            MountainZone.GlacierBowl => "Alpine Bowl",
            MountainZone.SilverhornResort => "Silverhorn Resort",
            MountainZone.CedarForest => "Cedar Crest Forest",
            MountainZone.TerrainPark => "Terrain Park",
            MountainZone.BaseVillage => "Alpine Base",
            MountainZone.BackcountryPeak => "Northwind Backcountry",
            _ => "Backcountry Ridge"
        };
    }
}
