using System;
using System.IO;
using UnityEngine;

namespace Backcountry
{
    [Serializable]
    public sealed class WorldPeakMeta
    {
        public string id;
        public string name;
        public string role;
        public float x, z, elevationY, elevationASL;
        public string desc;
    }

    [Serializable]
    public sealed class WorldBowlMeta
    {
        public string name;
        public float x, z, rx, rz, angle;
        public string region;
    }

    [Serializable]
    public sealed class WorldVillageMeta
    {
        public string id;
        public string name;
        public float x, z, flatR, blendR, elevationY, elevationASL;
        public string kind;
    }

    [Serializable]
    public sealed class WorldLiftMeta
    {
        public string name;
        public float[] start;
        public float[] end;
        public int towers;
    }

    [Serializable]
    public sealed class WorldParkMeta
    {
        public string id;
        public string name;
        public float x, zStart, zEnd, halfWidth;
    }

    [Serializable]
    public sealed class WorldRegionMeta
    {
        public int id;
        public string name;
        public float x, z, r;
    }

    [Serializable]
    public sealed class WorldSpawnMeta
    {
        public string name;
        public float x, z, heading, elevationY, elevationASL;
        public string tag;
        public string desc;
    }

    [Serializable]
    public sealed class WorldTrailMeta
    {
        public int id;
        public string name;
        public int difficulty; // 0=Green, 1=Blue, 2=Black, 3=DoubleBlack, 4=Park
        public float width;
        public float[] poles; // alternating x, z, bearing triples along each trail
        public string region;
        public float lengthM;
        public float verticalDropM;
        public float avgSlopeDeg;
        public float maxSlopeDeg;
        public float[] start;
        public float[] end;
    }

    [Serializable]
    public sealed class WorldMasterPlanMeta
    {
        public string worldName;
        public float minX, maxX, minZ, maxZ, spanMeters;
        public int heightRes, maskRes;
        public float elevDatumASL, minY, maxY, verticalReliefMeters;
        public WorldPeakMeta[] peaks;
        public WorldBowlMeta[] bowls;
        public WorldVillageMeta[] villages;
        public WorldLiftMeta[] lifts;
        public WorldParkMeta[] terrainParks;
        public WorldRegionMeta[] backcountryRegions;
        public WorldSpawnMeta[] spawns;
        public WorldTrailMeta[] trails;
    }

    /// <summary>
    /// Cached high-performance runtime reader for the 8.2 km x 8.2 km Juniper–Cascade Alpine Range
    /// binary heightfield, biome masks, trail-flow UVs, and structured master plan metadata.
    /// Evaluates shared deterministic 2 m micro-features (4 mogul fields, 2 freestyle terrain parks,
    /// natural snow swells) so physics and streamed LOD0 meshes match to the millimeter!
    /// </summary>
    public sealed class WorldData
    {
        public const int WorldMinX = -4096;
        public const int WorldMaxX = 4096;
        public const int WorldMinZ = -1800;
        public const int WorldMaxZ = 6392;
        public const int WorldSpan = 8192;
        public const float ElevDatum = 3120f;

        static WorldData cached;
        public static WorldData Current => cached ?? EnsureLoaded(null);

        public readonly WorldMasterPlanMeta Plan;
        readonly ushort[] heightGrid; // heightRes * heightRes
        readonly byte[] maskGrid;     // maskRes * maskRes * 4 (R=groomed, G=forest, B=rock, A=flags)
        readonly byte[] trailGrid;    // maskRes * maskRes * 4 (R=cross, G=along, B=trailId, A=regionId)
        readonly int hRes, mRes;
        readonly float minY, spanY;
        readonly float invSpanH, invSpanM;

        readonly string[] regionNames;
        readonly WorldTrailMeta[] trailsById;

        public bool IsValid => heightGrid != null && maskGrid != null && trailGrid != null && Plan != null;

        public static WorldData EnsureLoaded(VisualsConfig visuals)
        {
            if (cached != null && cached.IsValid) return cached;

            byte[] hBytes = visuals != null && visuals.worldHeightmap != null ? visuals.worldHeightmap.bytes : null;
            byte[] mBytes = visuals != null && visuals.worldMaskmap != null ? visuals.worldMaskmap.bytes : null;
            byte[] tBytes = visuals != null && visuals.worldTrailmap != null ? visuals.worldTrailmap.bytes : null;
            string json = visuals != null && visuals.worldMasterPlan != null ? visuals.worldMasterPlan.text : null;

            // Direct disk fallback for EditMode unit tests and headless tools without a scene VisualsConfig
            if (hBytes == null || mBytes == null || tBytes == null || string.IsNullOrEmpty(json))
            {
                string dir = Path.Combine(Application.dataPath, "Backcountry/Art/Terrain");
                string hp = Path.Combine(dir, "WorldHeightmap.bytes");
                string mp = Path.Combine(dir, "WorldMaskmap.bytes");
                string tp = Path.Combine(dir, "WorldTrailmap.bytes");
                string jp = Path.Combine(dir, "WorldMasterPlan.json");
                if (File.Exists(hp) && File.Exists(mp) && File.Exists(tp) && File.Exists(jp))
                {
                    hBytes = File.ReadAllBytes(hp);
                    mBytes = File.ReadAllBytes(mp);
                    tBytes = File.ReadAllBytes(tp);
                    json = File.ReadAllText(jp);
                }
            }

            if (hBytes == null || mBytes == null || tBytes == null || string.IsNullOrEmpty(json))
                return null;

            cached = new WorldData(hBytes, mBytes, tBytes, json);
            return cached;
        }

        WorldData(byte[] hBytes, byte[] mBytes, byte[] tBytes, string json)
        {
            Plan = JsonUtility.FromJson<WorldMasterPlanMeta>(json);
            hRes = Plan.heightRes > 0 ? Plan.heightRes : 2049;
            mRes = Plan.maskRes > 0 ? Plan.maskRes : 1025;
            minY = Plan.minY;
            spanY = Mathf.Max(1f, Plan.maxY - Plan.minY);
            invSpanH = (hRes - 1) / (float)WorldSpan;
            invSpanM = (mRes - 1) / (float)WorldSpan;

            heightGrid = new ushort[hRes * hRes];
            Buffer.BlockCopy(hBytes, 0, heightGrid, 0, Math.Min(hBytes.Length, heightGrid.Length * 2));
            maskGrid = mBytes;
            trailGrid = tBytes;

            // Build O(1) Region & Trail name lookup tables
            regionNames = new string[40];
            regionNames[0] = "Juniper Valley";
            if (Plan.peaks != null)
                for (int i = 0; i < Plan.peaks.Length && i + 1 < regionNames.Length; i++)
                    regionNames[i + 1] = Plan.peaks[i].name;
            if (Plan.bowls != null)
                for (int i = 0; i < Plan.bowls.Length && i + 7 < regionNames.Length; i++)
                    regionNames[i + 7] = Plan.bowls[i].name;
            if (Plan.backcountryRegions != null)
                for (int i = 0; i < Plan.backcountryRegions.Length; i++)
                {
                    int idx = 16 + Plan.backcountryRegions[i].id;
                    if (idx >= 0 && idx < regionNames.Length) regionNames[idx] = Plan.backcountryRegions[i].name;
                }
            regionNames[29] = "Cascade Terrain Park";
            regionNames[30] = "Silverhorn Park";
            regionNames[31] = "Juniper Base";
            regionNames[32] = "Silverhorn Base";
            regionNames[33] = "Juniper Mid-Mountain";
            regionNames[34] = "Silverhorn Junction";
            regionNames[35] = "Hidden Fork";
            regionNames[36] = "East Fork";

            int maxTid = 0;
            if (Plan.trails != null)
                foreach (var tr in Plan.trails)
                    if (tr.id > maxTid) maxTid = tr.id;
            trailsById = new WorldTrailMeta[maxTid + 1];
            if (Plan.trails != null)
                foreach (var tr in Plan.trails)
                    if (tr.id > 0 && tr.id < trailsById.Length) trailsById[tr.id] = tr;
        }

        public string GetRegionName(byte regionId)
            => regionId < regionNames.Length && !string.IsNullOrEmpty(regionNames[regionId])
                ? regionNames[regionId] : "Juniper Backcountry";

        public WorldTrailMeta GetTrail(byte trailId)
            => trailId > 0 && trailId < trailsById.Length ? trailsById[trailId] : null;

        public float SampleBaseHeight(float x, float z)
        {
            float fx = Mathf.Clamp((x - WorldMinX) * invSpanH, 0f, hRes - 1.0001f);
            float fz = Mathf.Clamp((z - WorldMinZ) * invSpanH, 0f, hRes - 1.0001f);
            int i0 = (int)fx;
            int j0 = (int)fz;
            float tx = fx - i0;
            float ty = fz - j0;
            int row0 = j0 * hRes + i0;
            int row1 = row0 + hRes;
            float h00 = heightGrid[row0];
            float h10 = heightGrid[row0 + 1];
            float h01 = heightGrid[row1];
            float h11 = heightGrid[row1 + 1];
            float h0 = h00 + (h10 - h00) * tx;
            float h1 = h01 + (h11 - h01) * tx;
            float norm = (h0 + (h1 - h0) * ty) * (1f / 65535f);
            return minY + norm * spanY;
        }

        /// <summary>
        /// Exact deterministic height at any integer 2 m world vertex (WorldMinX + ix*2, WorldMinZ + iz*2).
        /// Shared identically by Snowfield.Height() physics and WorldTerrainStreamer LOD0 meshes!
        /// </summary>
        public float SampleVertexHeight(float x, float z)
        {
            return SampleBaseHeight(x, z) + EvaluateMicroFeatures(x, z);
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Crisp 2 m micro-terrain features layered over the 4 m base mountain:
        ///  - 4 distinct rhythmic mogul fields (preserving classic Bumps Alley exact profile)
        ///  - 2 playable freestyle Terrain Parks (progression tabletop kickers, flow rollers, banked berms, snow quarterpipe)
        ///  - Natural alpine snow swells & wind-drifted pillows in bowls, glades & backcountry off-piste
        /// </summary>
        public float EvaluateMicroFeatures(float x, float z)
        {
            float delta = 0f;

            // 1. Four Distinct Alpine Mogul Fields (including classic Bumps Alley at (-76, 920)!)
            float mogulW = EvaluateMogulMask(x, z);
            if (mogulW > 0.001f)
            {
                float warp = (TerrainBlueprint.Perlin2D(x * 0.055f + 12f, z * 0.055f + 7f) - 0.5f) * 2.4f;
                float m1 = Mathf.Sin((x + warp) * 0.62f) * Mathf.Cos((z + warp * 0.8f) * 0.52f);
                float m2 = Mathf.Sin((x - warp * 0.6f) * 0.34f + 1.1f) * Mathf.Sin(z * 0.28f);
                float roll = 1.65f * Mathf.Sin((z - 720f) * 0.048f);
                delta += mogulW * (roll + 0.80f * m1 + 0.46f * m2);
            }

            // 2. Cascade Main Terrain Park (x in [330..560], z in [2460..3260])
            if (x > 335f && x < 555f && z > 2470f && z < 3250f)
                delta += EvaluateCascadePark(x, z);

            // 3. Silverhorn Progression Park (x in [1935..2115], z in [2610..3190])
            if (x > 1940f && x < 2110f && z > 2615f && z < 3185f)
                delta += EvaluateSilverhornPark(x, z);

            // 4. Natural Alpine Snow Swells & Wind-Drifted Pillows (off-piste bowls, ridges & woods)
            // Kept strictly zero inside the classic Juniper corridor (|x|<180, z in [-60..1360]),
            // villages, parks, and central groomed piste so regression parity stays locked!
            bool inClassicCorridor = Mathf.Abs(x) < 185f && z > -65f && z < 1370f;
            if (!inClassicCorridor && mogulW < 0.05f && maskGrid != null)
            {
                SampleMasks(x, z, out float gW, out _, out float rW, out byte flags);
                bool inHubOrPark = flags >= 192;
                float fade = Smooth(0f, 18f, Mathf.Max(Mathf.Abs(x) - 185f, Mathf.Max(-65f - z, z - 1370f)))
                    * (1f - Smooth(0f, .05f, mogulW));
                if (!inHubOrPark && gW < .45f && rW > .09f)
                {
                    // Long ribs cut by shorter cross joints, sampled by both skis and terrain vertices.
                    float strike = .84f * x + .54f * z;
                    float across = .84f * z - .54f * x;
                    float fold = TerrainBlueprint.Perlin2D(.018f * strike, .044f * across);
                    float seam = TerrainBlueprint.Perlin2D(.088f * strike, .032f * across + fold);
                    float rib = 1f - Mathf.Abs(2f * fold - 1f);
                    float bed = Smooth(.09f, .68f, rW) * (1f - Smooth(.05f, .45f, gW));
                    float ledge = TerrainBlueprint.Perlin2D(.052f * strike + seam, .146f * across + fold);
                    float shelf = Smooth(.37f, .56f, ledge) * Smooth(.24f, .62f, seam);
                    delta += fade * bed * (.65f + rib * rib * (1.1f + 4.4f * rW)
                        + 1.6f * Smooth(.34f, .64f, seam) + 1.75f * shelf * rW);
                }
                if (!inHubOrPark && gW < 0.65f && rW < 0.45f)
                {
                    float offMask = (1f - Smooth(0.18f, 0.65f, gW)) * (1f - Smooth(0.18f, 0.45f, rW));
                    float bowlBoost = (flags >= 128 && flags < 192) ? 1.35f : 1.0f;
                    float n1 = TerrainBlueprint.Perlin2D(x * 0.024f + 41.3f, z * 0.019f + 17.8f) - 0.5f;
                    float n2 = TerrainBlueprint.Perlin2D(x * 0.053f - 19.1f, z * 0.047f + 83.2f) - 0.5f;
                    // Wind-scoured troughs and shorter cross-slope pillows on the shared 2 m grid.
                    float wind = TerrainBlueprint.Perlin2D(.038f * x - .023f * z, .055f * x + .092f * z + n1);
                    float lip = Smooth(.47f, .81f, wind);
                    float bank = Smooth(.04f, .26f, gW) * (1f - Smooth(.26f, .65f, gW));
                    delta += fade * (
                        offMask * bowlBoost * (1.55f * n1 + .74f * n2 + .46f * (lip - .26f))
                        + bank * (.21f + .33f * lip) * (1f - Smooth(.18f, .45f, rW)));
                }
            }

            return delta;
        }

        public static float EvaluateMogulMask(float x, float z)
        {
            float w = 0f;
            // Classic Bumps Alley (preserved exact!)
            if (x > -150f && x < 10f && z > 700f && z < 1140f)
            {
                float mx = (x + 76f) / 56f, mz = (z - 920f) / 185f;
                float r = Mathf.Sqrt(mx * mx + mz * mz);
                float mainClear = 1f - TerrainBlueprint.MainTrailMask(x, z);
                w = Mathf.Max(w, (1f - Smooth(0.52f, 1.05f, r)) * mainClear);
            }
            // Cascade Bumps (Steep west gorge face below Juniper Junction)
            if (x > -520f && x < -40f && z > 2020f && z < 3680f)
            {
                float mx = (x + 285f) / 120f, mz = (z - 2850f) / 680f;
                w = Mathf.Max(w, 1f - Smooth(0.55f, 1.05f, Mathf.Sqrt(mx * mx + mz * mz)));
            }
            // East Ridge Bumps (Steep Cedar/Silverhorn eastern face)
            if (x > 1600f && x < 2080f && z > 2040f && z < 3780f)
            {
                float mx = (x - 1810f) / 120f, mz = (z - 2900f) / 650f;
                w = Mathf.Max(w, 1f - Smooth(0.55f, 1.05f, Mathf.Sqrt(mx * mx + mz * mz)));
            }
            // Sunridge Bumps
            if (x > -1560f && x < -1180f && z > 2820f && z < 3660f)
            {
                float mx = (x + 1370f) / 110f, mz = (z - 3240f) / 360f;
                w = Mathf.Max(w, 1f - Smooth(0.55f, 1.05f, Mathf.Sqrt(mx * mx + mz * mz)));
            }
            return w;
        }

        // Sculpted snow tabletop kicker matching SkiMotor.ClearsCrest() physics cleanly:
        // smooth upward transition lip launching airborne at dz=0, dipped safety knuckle, and smooth landing ramp!
        static float TabletopJump(float dx, float dz, float halfW, float rampLen, float deckLen, float landLen, float height)
        {
            float wx = 1f - Smooth(halfW * 0.72f, halfW + 4.5f, Mathf.Abs(dx));
            if (wx <= 0.001f) return 0f;

            // Crisp convex launch lip (same proven smoothstep-bell launch curvature as Practice.Jump!)
            float up = Smooth(-rampLen, 0f, dz);
            float down = 1f - Smooth(0f, deckLen, dz);
            float lip = up * down;
            // Subtle landing knuckle mound beyond the gap so players land smoothly onto a sloped down-ramp
            float deckEnd = deckLen + landLen;
            float knuckle = Smooth(deckLen * 0.35f, deckLen * 0.75f, dz) * (1f - Smooth(deckLen * 0.85f, deckEnd, dz)) * 0.32f;
            return wx * Mathf.Max(lip, knuckle) * height;
        }

        static float EvaluateCascadePark(float x, float z)
        {
            float tz = Mathf.Clamp01((z - 2480f) / 760f);
            float center = 440f + 22f * Mathf.Sin(tz * Mathf.PI * 1.5f);
            float lx = x - center;
            float h = 0f;

            // Lane A (lx ~ -22 m): 3-Jump Progression Kicker Line (Small -> Medium -> Large)
            h += TabletopJump(lx + 22f, z - 2595f, 10.0f, 11f, 13f, 20f, 2.65f);
            h += TabletopJump(lx + 22f, z - 2785f, 10.5f, 13f, 15f, 24f, 3.25f);
            h += TabletopJump(lx + 22f, z - 3010f, 11.5f, 15f, 18f, 28f, 4.00f);

            // Lane B (lx ~ +8 m): Flow Rollers & Banked Slalom Berms
            if (Mathf.Abs(lx - 8f) < 15f && z > 2530f && z < 3160f)
            {
                float env = (1f - Smooth(9f, 15f, Mathf.Abs(lx - 8f)))
                          * Smooth(2530f, 2575f, z) * (1f - Smooth(3115f, 3160f, z));
                float rollers = 1.15f * Mathf.Sin((z - 2530f) * 0.135f);
                float bankSide = Mathf.Sin((z - 2530f) * 0.068f);
                float berm = Mathf.Max(0f, (lx - 8f) * bankSide * 0.18f);
                h += env * (rollers + berm);
            }

            // Lane C (lx ~ +40 m): Wide Snow Halfpipe / Natural Quarterpipe Gully!
            if (Mathf.Abs(lx - 40f) < 20f && z > 2560f && z < 3120f)
            {
                float envZ = Smooth(2560f, 2610f, z) * (1f - Smooth(3070f, 3120f, z));
                float u = Mathf.Abs(lx - 40f);
                // Concave pipe floor (-1.6 m) rising into smooth 3.0 m coping walls at u = 11 m, tapering out at u = 19 m
                float wall = u < 11f
                    ? Mathf.Lerp(-1.55f, 2.35f, Mathf.Pow(u / 11f, 2.3f))
                    : Mathf.Lerp(2.35f, 0f, Smooth(11f, 19.5f, u));
                h += envZ * wall;
            }
            return h;
        }

        static float EvaluateSilverhornPark(float x, float z)
        {
            float tz = Mathf.Clamp01((z - 2620f) / 560f);
            float center = 2020f + 22f * Mathf.Sin(tz * Mathf.PI * 1.5f);
            float lx = x - center;
            float h = 0f;

            // Progression mini/medium tabletop kickers on left lane
            h += TabletopJump(lx + 15f, z - 2715f, 8.0f, 15f, 10f, 18f, 1.75f);
            h += TabletopJump(lx + 15f, z - 2910f, 9.0f, 19f, 14f, 24f, 2.65f);

            // Flowing banked rollers on right lane
            if (Mathf.Abs(lx - 14f) < 14f && z > 2670f && z < 3120f)
            {
                float env = (1f - Smooth(8.5f, 14f, Mathf.Abs(lx - 14f)))
                          * Smooth(2670f, 2715f, z) * (1f - Smooth(3075f, 3120f, z));
                h += env * (1.05f * Mathf.Sin((z - 2670f) * 0.14f) + 0.55f * Mathf.Cos((lx - 14f) * 0.25f));
            }
            return h;
        }

        public void SampleMasks(float x, float z, out float groomed, out float forest, out float rock, out byte flags)
        {
            float fx = Mathf.Clamp((x - WorldMinX) * invSpanM, 0f, mRes - 1.0001f);
            float fz = Mathf.Clamp((z - WorldMinZ) * invSpanM, 0f, mRes - 1.0001f);
            int i0 = (int)fx;
            int j0 = (int)fz;
            float tx = fx - i0;
            float ty = fz - j0;

            int o00 = (j0 * mRes + i0) * 4;
            int o10 = o00 + 4;
            int o01 = o00 + mRes * 4;
            int o11 = o01 + 4;

            float Bilerp(int ch)
            {
                float a = maskGrid[o00 + ch] + (maskGrid[o10 + ch] - maskGrid[o00 + ch]) * tx;
                float b = maskGrid[o01 + ch] + (maskGrid[o11 + ch] - maskGrid[o01 + ch]) * tx;
                return (a + (b - a) * ty) * (1f / 255f);
            }

            groomed = Bilerp(0);
            forest = Bilerp(1);
            rock = Bilerp(2);
            int nearIdx = (Mathf.RoundToInt(fz) * mRes + Mathf.RoundToInt(fx)) * 4;
            flags = maskGrid[nearIdx + 3];
        }

        public void SampleTrailData(float x, float z, out float trailCross, out float trailAlong,
            out byte trailId, out byte regionId)
        {
            SampleTrailData(x, z, out trailCross, out trailAlong, out trailId, out regionId, out _);
        }

        public void SampleTrailData(float x, float z, out float trailCross, out float trailAlong,
            out byte trailId, out byte regionId, out float trailCoherence)
        {
            float fx = Mathf.Clamp((x - WorldMinX) * invSpanM, 0f, mRes - 1.0001f);
            float fz = Mathf.Clamp((z - WorldMinZ) * invSpanM, 0f, mRes - 1.0001f);
            int nx = Mathf.Clamp(Mathf.RoundToInt(fx), 0, mRes - 1);
            int nz = Mathf.Clamp(Mathf.RoundToInt(fz), 0, mRes - 1);
            int oNear = (nz * mRes + nx) * 4;
            trailId = trailGrid[oNear + 2];
            regionId = trailGrid[oNear + 3];

            // Smooth wrap-safe bilinear interpolation with symmetric matching-trailId de-quantization
            // eliminates both 8 m block seams and 8-bit trailCross wobble across all 60 curved runs.
            int i0 = (int)fx;
            int j0 = (int)fz;
            float tx = fx - i0;
            float ty = fz - j0;
            int i1 = Mathf.Min(i0 + 1, mRes - 1);
            int j1 = Mathf.Min(j0 + 1, mRes - 1);
            int o00 = (j0 * mRes + i0) * 4;
            int o10 = (j0 * mRes + i1) * 4;
            int o01 = (j1 * mRes + i0) * 4;
            int o11 = (j1 * mRes + i1) * 4;

            byte id00 = trailGrid[o00 + 2];
            byte id10 = trailGrid[o10 + 2];
            byte id01 = trailGrid[o01 + 2];
            byte id11 = trailGrid[o11 + 2];

            // Symmetric cardinal filter preserves exact linear gradients while removing 8-bit byte stair-steps.
            // Only a neighbor with a DIFFERENT nonzero trailId marks a multi-trail Y-junction conflict!
            float SmoothCross(int ci, int cj, byte id, out float pure)
            {
                int oc = (cj * mRes + ci) * 4;
                float cc = (trailGrid[oc] * (1f / 255f)) * 80f - 40f;
                if (id == 0) { pure = 1f; return cc; }
                float acc = cc * 2f;
                float w = 2f;
                int conflicts = 0;

                if (ci > 0 && ci < mRes - 1)
                {
                    int oL = oc - 4, oR = oc + 4;
                    byte idL = trailGrid[oL + 2];
                    byte idR = trailGrid[oR + 2];
                    if (idL != 0 && idL != id) conflicts++;
                    if (idR != 0 && idR != id) conflicts++;
                    if (idL == id && idR == id)
                    {
                        float cL = (trailGrid[oL] * (1f / 255f)) * 80f - 40f;
                        float cR = (trailGrid[oR] * (1f / 255f)) * 80f - 40f;
                        if (Mathf.Abs(cL - cc) < 16f && Mathf.Abs(cR - cc) < 16f)
                        {
                            acc += (cL + cR) * 0.5f;
                            w += 1f;
                        }
                    }
                }
                if (cj > 0 && cj < mRes - 1)
                {
                    int stride = mRes * 4;
                    int oD = oc - stride, oU = oc + stride;
                    byte idD = trailGrid[oD + 2];
                    byte idU = trailGrid[oU + 2];
                    if (idD != 0 && idD != id) conflicts++;
                    if (idU != 0 && idU != id) conflicts++;
                    if (idD == id && idU == id)
                    {
                        float cD = (trailGrid[oD] * (1f / 255f)) * 80f - 40f;
                        float cU = (trailGrid[oU] * (1f / 255f)) * 80f - 40f;
                        if (Mathf.Abs(cD - cc) < 16f && Mathf.Abs(cU - cc) < 16f)
                        {
                            acc += (cD + cU) * 0.5f;
                            w += 1f;
                        }
                    }
                }
                pure = conflicts == 0 ? 1f : 0f;
                return acc / w;
            }

            float c00 = SmoothCross(i0, j0, id00, out float p00);
            float c10 = SmoothCross(i1, j0, id10, out float p10);
            float c01 = SmoothCross(i0, j1, id01, out float p01);
            float c11 = SmoothCross(i1, j1, id11, out float p11);

            byte refId = id00 != 0 ? id00 : (id10 != 0 ? id10 : (id01 != 0 ? id01 : id11));
            bool noConflict = (id00 == 0 || id00 == refId) && (id10 == 0 || id10 == refId)
                           && (id01 == 0 || id01 == refId) && (id11 == 0 || id11 == refId);
            if (noConflict && Mathf.Abs(c10 - c00) < 16f && Mathf.Abs(c01 - c00) < 16f && Mathf.Abs(c11 - c00) < 16f)
            {
                float c0 = c00 + (c10 - c00) * tx;
                float c1 = c01 + (c11 - c01) * tx;
                trailCross = c0 + (c1 - c0) * ty;

                float p0 = p00 + (p10 - p00) * tx;
                float p1 = p01 + (p11 - p01) * tx;
                trailCoherence = p0 + (p1 - p0) * ty;

                // Unwrap trailAlong (stored mod 256 m in a byte) relative to a00 before interpolating
                float a00 = trailGrid[o00 + 1];
                float Unwrap(float v)
                {
                    float d = v - a00;
                    if (d > 128f) d -= 256f;
                    else if (d < -128f) d += 256f;
                    return a00 + d;
                }
                float a10 = Unwrap(trailGrid[o10 + 1]);
                float a01 = Unwrap(trailGrid[o01 + 1]);
                float a11 = Unwrap(trailGrid[o11 + 1]);
                float a0 = a00 + (a10 - a00) * tx;
                float a1 = a01 + (a11 - a01) * tx;
                trailAlong = a0 + (a1 - a0) * ty;
            }
            else
            {
                trailCross = (trailGrid[oNear] * (1f / 255f)) * 80f - 40f;
                trailAlong = trailGrid[oNear + 1];
                trailCoherence = 0f;
            }
        }
    }
}
