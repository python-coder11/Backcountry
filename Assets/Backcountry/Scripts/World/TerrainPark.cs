using System.Collections.Generic;
using UnityEngine;

namespace Backcountry
{
    public enum ParkFeatureKind : byte
    {
        RoundRail = 0,
        DoubleRail = 1,
        RainbowRail = 2,
        KinkRail = 3,
        FlatBox = 4,
        DownBox = 5,
        AFrameBox = 6,
        CurvedBox = 7,
        CannonRail = 8
    }

    public readonly struct RailSnap
    {
        public readonly int RailIndex;
        public readonly float DistanceAlong;
        public readonly float TotalLength;
        public readonly Vector3 Position;
        public readonly Vector3 Tangent;
        public readonly Vector3 Up;
        public readonly float HalfWidth;
        public readonly ParkFeatureKind Kind;
        public readonly string Name;

        public bool IsBox => Kind == ParkFeatureKind.FlatBox || Kind == ParkFeatureKind.DownBox
                          || Kind == ParkFeatureKind.AFrameBox || Kind == ParkFeatureKind.CurvedBox;

        public RailSnap(int idx, float dist, float len, Vector3 pos, Vector3 tan, Vector3 up,
            float halfW, ParkFeatureKind kind, string name)
        {
            RailIndex = idx; DistanceAlong = dist; TotalLength = len;
            Position = pos; Tangent = tan; Up = up;
            HalfWidth = halfW; Kind = kind; Name = name;
        }
    }

    public interface IRailField
    {
        int RailCount { get; }
        bool TryAcquireRail(Vector3 prevPos, Vector3 nextPos, Vector3 velocity, int ignoreRailIndex, out RailSnap snap);
        bool SampleRail(int railIndex, float distanceAlong, out RailSnap snap);
    }

    /// <summary>
    /// Procedural 3D freestyle terrain park infrastructure for Cascade Terrain Park (steep 4-lane pro slopestyle +
    /// 22-foot Olympic superpipe) and Silverhorn Progression Park.
    /// Generates batched static 3D meshes (steel rails, double-bars, rainbow arcs, kink rails, wide funboxes,
    /// A-frame boxes, curved C-boxes, cannon rails, drop-in park arch, jump-lip gates & superpipe coping markers)
    /// and implements O(1) spline queries for magnetic 120 Hz grinding physics.
    /// </summary>
    public sealed class TerrainPark : IRailField
    {
        sealed class RailDef
        {
            public readonly int Index;
            public readonly string Name;
            public readonly ParkFeatureKind Kind;
            public readonly float HalfWidth;
            public readonly Color AccentColor;
            public readonly Vector3[] Points;
            public readonly float[] CumDist;
            public readonly float TotalLength;
            public readonly Bounds Bounds;

            public RailDef(int index, string name, ParkFeatureKind kind, float halfWidth, Color accent, Vector3[] pts)
            {
                Index = index; Name = name; Kind = kind; HalfWidth = halfWidth; AccentColor = accent;
                Points = pts;
                CumDist = new float[pts.Length];
                float acc = 0f;
                var b = new Bounds(pts[0], Vector3.zero);
                for (int i = 0; i < pts.Length; i++)
                {
                    if (i > 0) acc += Vector3.Distance(pts[i - 1], pts[i]);
                    CumDist[i] = acc;
                    b.Encapsulate(pts[i]);
                }
                TotalLength = acc;
                b.Expand(new Vector3(halfWidth + 1.5f, 2.5f, halfWidth + 1.5f));
                Bounds = b;
            }

            public RailSnap Evaluate(float dist)
            {
                dist = Mathf.Clamp(dist, 0f, TotalLength);
                int seg = 0;
                for (int i = 0; i < CumDist.Length - 2; i++)
                {
                    if (dist >= CumDist[i + 1]) seg = i + 1;
                    else break;
                }
                float segLen = Mathf.Max(1e-4f, CumDist[seg + 1] - CumDist[seg]);
                float t = Mathf.Clamp01((dist - CumDist[seg]) / segLen);
                Vector3 a = Points[seg], b = Points[seg + 1];
                Vector3 pos = Vector3.Lerp(a, b, t);
                Vector3 tan = (b - a).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tan);
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                right.Normalize();
                Vector3 up = Vector3.Cross(tan, right).normalized;
                return new RailSnap(Index, dist, TotalLength, pos, tan, up, HalfWidth, Kind, Name);
            }
        }

        readonly List<RailDef> rails = new(24);
        public int RailCount => rails.Count;

        static readonly Color SteelTop    = new(0.80f, 0.84f, 0.89f);
        static readonly Color BoxHdpeTop  = new(0.14f, 0.17f, 0.22f);
        static readonly Color PostDark    = new(0.11f, 0.14f, 0.18f);
        static readonly Color ParkOrange  = new(0.95f, 0.36f, 0.06f);
        static readonly Color ParkCyan    = new(0.08f, 0.68f, 0.86f);
        static readonly Color ParkRed     = new(0.84f, 0.12f, 0.12f);
        static readonly Color ParkGold    = new(0.94f, 0.72f, 0.12f);
        static readonly Color ParkLime    = new(0.18f, 0.76f, 0.36f);

        public TerrainPark(ISnow snow, Transform parent, Material propMaterial)
        {
            if (snow == null) return;
            BuildCascadeParkFeatures(snow);
            BuildSilverhornParkFeatures(snow);

            if (parent != null && propMaterial != null)
            {
                BuildVisualMeshes(snow, parent, propMaterial);
            }
        }

        /// <summary>
        /// Pure simulation constructor (no Unity GameObjects) for EditMode unit testing of rail/box grinding.
        /// </summary>
        public static TerrainPark CreateForTests(ISnow snow) => new TerrainPark(snow, null, null);

        static float CascadeCenterX(float z) => WorldData.CascadeParkCenterX(z);
        static float SilverhornCenterX(float z) => WorldData.SilverhornParkCenterX(z);

        void AddTerrainRail(ISnow snow, string name, ParkFeatureKind kind, float x0, float z0, float x1, float z1,
            float heightOffset, float halfWidth, Color accent, int steps = 10, float archBoost = 0f, float curveX = 0f)
        {
            var pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = Mathf.Lerp(x0, x1, t) + curveX * Mathf.Sin(t * Mathf.PI);
                float z = Mathf.Lerp(z0, z1, t);
                float extraY = 0f;
                if (kind == ParkFeatureKind.RainbowRail)
                    extraY = Mathf.Sin(t * Mathf.PI) * archBoost;
                else if (kind == ParkFeatureKind.AFrameBox)
                    extraY = (t < 0.32f ? t / 0.32f : (t < 0.68f ? 1f : (1f - t) / 0.32f)) * archBoost;
                else if (kind == ParkFeatureKind.CannonRail)
                    extraY = t * archBoost;
                else if (kind == ParkFeatureKind.KinkRail)
                {
                    // Classic double-kink battleship profile: flat -> drop -> flat -> drop
                    float baseY0 = snow.Height(x0, z0);
                    float baseY1 = snow.Height(x1, z1);
                    float linearY = Mathf.Lerp(baseY0, baseY1, t);
                    float kinkFrac = t < 0.25f ? 0.08f * (t / 0.25f)
                        : t < 0.55f ? 0.08f + 0.44f * ((t - 0.25f) / 0.30f)
                        : t < 0.75f ? 0.52f + 0.06f * ((t - 0.55f) / 0.20f)
                        : 0.58f + 0.42f * ((t - 0.75f) / 0.25f);
                    float kinkY = Mathf.Lerp(baseY0, baseY1, kinkFrac);
                    pts[i] = new Vector3(x, Mathf.Max(snow.Height(x, z) + 0.42f, kinkY + heightOffset), z);
                    continue;
                }
                else if (kind == ParkFeatureKind.DownBox)
                {
                    // Flat entry lip for first 25%, then dives sharply parallel to the steep landing slope
                    float flatH = snow.Height(x0, z0) + heightOffset * 0.85f;
                    float slopeH = snow.Height(x, z) + heightOffset;
                    float blend = t < 0.28f ? 0f : Mathf.SmoothStep(0f, 1f, (t - 0.28f) / 0.18f);
                    pts[i] = new Vector3(x, Mathf.Lerp(Mathf.Max(flatH, slopeH), slopeH, blend), z);
                    continue;
                }

                float y = snow.Height(x, z) + heightOffset + extraY;
                pts[i] = new Vector3(x, y, z);
            }
            rails.Add(new RailDef(rails.Count, name, kind, halfWidth, accent, pts));
        }

        void BuildCascadeParkFeatures(ISnow snow)
        {
            // === LANE A (lx = -40 m): DENSE STEEP 10-FEATURE STREET RAIL & BOX GARDEN ===
            // Sits squarely on the level cross-terrace with back-to-back flow features every ~60 m!
            float LaneA(float z) => CascadeCenterX(z) - 40f;
            float LaneA2(float z) => CascadeCenterX(z) - 31f;
            AddTerrainRail(snow, "Ride-On Funbox",      ParkFeatureKind.FlatBox,     LaneA(2524f),  2524f, LaneA(2538f),  2538f, 0.42f, 0.90f, ParkCyan,   8);
            AddTerrainRail(snow, "Warmup Flat Rail",    ParkFeatureKind.RoundRail,   LaneA2(2528f), 2528f, LaneA2(2544f), 2544f, 0.56f, 0.18f, ParkOrange, 8);
            AddTerrainRail(snow, "Flat-Down Box",       ParkFeatureKind.DownBox,     LaneA(2588f),  2588f, LaneA(2606f),  2606f, 0.58f, 0.78f, ParkOrange, 10);
            AddTerrainRail(snow, "Pro Down Rail",       ParkFeatureKind.RoundRail,   LaneA(2658f),  2658f, LaneA(2678f),  2678f, 0.76f, 0.18f, ParkRed,    10);
            AddTerrainRail(snow, "Rainbow Rail",        ParkFeatureKind.RainbowRail, LaneA(2732f),  2732f, LaneA(2750f),  2750f, 0.58f, 0.18f, ParkGold,   14, archBoost: 2.05f);
            AddTerrainRail(snow, "Battleship Kink",     ParkFeatureKind.KinkRail,    LaneA(2812f),  2812f, LaneA(2834f),  2834f, 0.80f, 0.18f, ParkOrange, 14);
            AddTerrainRail(snow, "A-Frame Box",         ParkFeatureKind.AFrameBox,   LaneA(2894f),  2894f, LaneA(2914f),  2914f, 0.48f, 0.82f, ParkCyan,   12, archBoost: 1.50f);
            AddTerrainRail(snow, "Curved C-Box",        ParkFeatureKind.CurvedBox,   LaneA(2966f),  2966f, LaneA(2986f),  2986f, 0.48f, 0.82f, ParkLime,   14, curveX: 3.10f);
            AddTerrainRail(snow, "Cannon Up-Rail",      ParkFeatureKind.CannonRail,  LaneA(3040f),  3040f, LaneA(3056f),  3056f, 0.56f, 0.19f, ParkRed,    10, archBoost: 2.55f);
            AddTerrainRail(snow, "Finish Double Rail",  ParkFeatureKind.DoubleRail,  LaneA(3128f),  3128f, LaneA(3150f),  3150f, 0.76f, 0.26f, ParkGold,   12);

            // === LANE C (lx = +12 m): HYBRID SLOPESTYLE FLOW LINE (Boxes + Gap Rails + Jumps!) ===
            float LaneC(float z) => CascadeCenterX(z) + 12f;
            AddTerrainRail(snow, "Up-Box Launch",       ParkFeatureKind.CannonRail,  LaneC(2546f),  2546f, LaneC(2560f),  2560f, 0.38f, 0.84f, ParkCyan,   10, archBoost: 1.25f);
            AddTerrainRail(snow, "Gap-On Down Rail",    ParkFeatureKind.RoundRail,   LaneC(2654f),  2654f, LaneC(2672f),  2672f, 0.78f, 0.18f, ParkOrange, 10);
            AddTerrainRail(snow, "Wide Battleship Box", ParkFeatureKind.AFrameBox,   LaneC(2844f),  2844f, LaneC(2864f),  2864f, 0.46f, 0.90f, ParkGold,   12, archBoost: 1.25f);
            AddTerrainRail(snow, "Shotgun Double Rail", ParkFeatureKind.DoubleRail,  LaneC(3082f),  3082f, LaneC(3104f),  3104f, 0.76f, 0.26f, ParkRed,    12);
        }

        void BuildSilverhornParkFeatures(ISnow snow)
        {
            // Upgraded Silverhorn Progression Park right lane (+16 m): 5 grindable rails & boxes!
            float LaneR(float z) => SilverhornCenterX(z) + 16f;
            AddTerrainRail(snow, "Silverhorn Funbox",   ParkFeatureKind.FlatBox,     LaneR(2662f), 2662f, LaneR(2678f), 2678f, 0.40f, 0.90f, ParkCyan,   8);
            AddTerrainRail(snow, "Silverhorn Down Rail",ParkFeatureKind.RoundRail,   LaneR(2774f), 2774f, LaneR(2794f), 2794f, 0.72f, 0.18f, ParkOrange, 10);
            AddTerrainRail(snow, "Silverhorn Rainbow",  ParkFeatureKind.RainbowRail, LaneR(2860f), 2860f, LaneR(2878f), 2878f, 0.54f, 0.18f, ParkGold,   12, archBoost: 1.75f);
            AddTerrainRail(snow, "Silverhorn A-Frame",  ParkFeatureKind.AFrameBox,   LaneR(2946f), 2946f, LaneR(2964f), 2964f, 0.46f, 0.80f, ParkCyan,   12, archBoost: 1.25f);
            AddTerrainRail(snow, "Silverhorn Down Box", ParkFeatureKind.DownBox,     LaneR(3024f), 3024f, LaneR(3042f), 3042f, 0.50f, 0.78f, ParkLime,   10);
        }

        public bool SampleRail(int railIndex, float distanceAlong, out RailSnap snap)
        {
            if (railIndex < 0 || railIndex >= rails.Count)
            {
                snap = default;
                return false;
            }
            snap = rails[railIndex].Evaluate(distanceAlong);
            return true;
        }

        public static bool OnPipeWall(Vector3 p)
        {
            if (p.z < 2520f || p.z > 3210f) return false;
            float offset = Mathf.Abs(p.x - WorldData.CascadeParkCenterX(p.z) - 44f);
            return offset >= 3.8f && offset <= 14f;
        }

        public bool TryAcquireRail(Vector3 prevPos, Vector3 nextPos, Vector3 velocity, int ignoreRailIndex, out RailSnap snap)
        {
            snap = default;
            float bestDistSq = float.MaxValue;
            bool found = false;

            for (int r = 0; r < rails.Count; r++)
            {
                if (r == ignoreRailIndex) continue;
                var rail = rails[r];
                if (!rail.Bounds.Contains(nextPos) && !rail.Bounds.Contains(prevPos)) continue;

                bool isBox = rail.Kind == ParkFeatureKind.FlatBox || rail.Kind == ParkFeatureKind.DownBox
                          || rail.Kind == ParkFeatureKind.AFrameBox || rail.Kind == ParkFeatureKind.CurvedBox;
                float latRadius = isBox ? rail.HalfWidth + .24f : .48f;

                var pts = rail.Points;
                for (int s = 0; s < pts.Length - 1; s++)
                {
                    Vector3 a = pts[s], b = pts[s + 1];
                    Vector3 ab = b - a;
                    float abSq = ab.sqrMagnitude;
                    if (abSq < 1e-5f) continue;

                    // Crossing sideways or skiing underneath must not redirect the skier.
                    float along = Vector3.Dot(velocity, ab.normalized);
                    if (along < Mathf.Max(2f, velocity.magnitude * .65f)) continue;
                    // Project nextPos onto segment in XZ for clean horizontal capture
                    float abXZ = ab.x * ab.x + ab.z * ab.z;
                    float t = abXZ > 1e-5f
                        ? Mathf.Clamp01(((nextPos.x - a.x) * ab.x + (nextPos.z - a.z) * ab.z) / abXZ)
                        : 0f;
                    Vector3 p = Vector3.Lerp(a, b, t);
                    float dx = nextPos.x - p.x, dz = nextPos.z - p.z;
                    float latSq = dx * dx + dz * dz;
                    if (latSq > latRadius * latRadius) continue;

                    // Vertical catch window: ski soles passing near or crossing downward through rail/box deck
                    float prevDy = prevPos.y - p.y;
                    float nextDy = nextPos.y - p.y;
                    bool crossedTop = prevDy >= -.08f && nextDy <= .12f;
                    bool rideOn = s == 0 && t * Mathf.Sqrt(abSq) < 2f && nextDy >= -.65f && nextDy <= .12f;
                    if (!(crossedTop || rideOn) || velocity.y > ab.y * along / Mathf.Sqrt(abSq) + .9f) continue;

                    float score = latSq + Mathf.Abs(nextDy) * 0.5f;
                    if (score < bestDistSq)
                    {
                        bestDistSq = score;
                        float distAlong = Mathf.Lerp(rail.CumDist[s], rail.CumDist[s + 1], t);
                        snap = rail.Evaluate(distAlong);
                        found = true;
                    }
                }
            }
            return found;
        }

        void BuildVisualMeshes(ISnow snow, Transform parent, Material propMaterial)
        {
            var mesh = new MeshBuilder();

            // 1. Build every 3D Steel Rail, Double-Rail, Rainbow, Kink & Park Box cleanly anchored into snow!
            for (int r = 0; r < rails.Count; r++)
            {
                var rail = rails[r];
                bool isBox = rail.Kind == ParkFeatureKind.FlatBox || rail.Kind == ParkFeatureKind.DownBox
                          || rail.Kind == ParkFeatureKind.AFrameBox || rail.Kind == ParkFeatureKind.CurvedBox
                          || rail.HalfWidth >= 0.45f;
                var pts = rail.Points;

                if (isBox)
                {
                    BuildBoxMesh(mesh, snow, pts, rail.HalfWidth, rail.AccentColor);
                }
                else
                {
                    BuildRailMesh(mesh, snow, pts, rail.Kind == ParkFeatureKind.DoubleRail, rail.AccentColor);
                }
            }

            // 2. Overhead Steel/Timber Freestyle Drop-In Arches at Cascade & Silverhorn Parks!
            BuildParkEntranceArch(mesh, snow, CascadeCenterX(2474f), 2474f, 18f);
            BuildParkEntranceArch(mesh, snow, SilverhornCenterX(2626f), 2626f, 14f);

            // 3. Superpipe Coping Edge Stripes & Coping Marker Poles along both 660 m walls of the Cascade Olympic Superpipe!
            BuildSuperpipeVisuals(mesh, snow);

            // 4. Crisp Red/Amber Jump Lip Marker Flags flanking every Pro Kicker in Cascade & Silverhorn!
            BuildJumpLipFlags(mesh, snow);

            if (mesh.Count > 0)
                mesh.Create("TerrainParkFeatures", parent, propMaterial, shadows: true);
        }

        static void BuildRailMesh(MeshBuilder mb, ISnow snow, Vector3[] pts, bool doubleBar, Color accent)
        {
            float barRadius = 0.095f;
            float offset = doubleBar ? 0.175f : 0f;
            int bars = doubleBar ? 2 : 1;

            for (int b = 0; b < bars; b++)
            {
                float side = bars == 1 ? 0f : (b == 0 ? -offset : offset);
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    Vector3 a = pts[i], c = pts[i + 1];
                    Vector3 tan = (c - a).normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
                    Vector3 pa = a + right * side;
                    Vector3 pc = c + right * side;
                    // Bold brushed steel sliding top pipe + vibrant painted structural beam underneath
                    mb.Tube(pa, pc, barRadius, barRadius, SteelTop, 8);
                    mb.Tube(pa - Vector3.up * 0.115f, pc - Vector3.up * 0.115f, barRadius * 0.85f, barRadius * 0.85f, accent, 6);
                }
            }

            // Support stanchion legs & buried crossbars every ~3.2 m
            for (int i = 0; i < pts.Length; i++)
            {
                bool isEnd = i == 0 || i == pts.Length - 1;
                if (!isEnd && (i % 2 != 0)) continue;
                Vector3 p = pts[i];
                float gY = snow.Height(p.x, p.z) - 0.65f;
                Vector3 basePt = new(p.x, gY, p.z);
                if (doubleBar)
                {
                    Vector3 tan = (pts[Mathf.Min(i + 1, pts.Length - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
                    mb.Tube(p - right * 0.21f - Vector3.up * 0.10f, p + right * 0.21f - Vector3.up * 0.10f, 0.068f, 0.068f, accent, 6);
                }
                mb.Tube(basePt, p - Vector3.up * 0.08f, 0.078f, 0.068f, PostDark, 6);
                mb.Tube(p - Vector3.up * 0.28f, p - Vector3.up * 0.09f, 0.095f, 0.095f, accent, 6);
            }
        }

        static void BuildBoxMesh(MeshBuilder mb, ISnow snow, Vector3[] pts, float halfW, Color accent)
        {
            const float boxDepth = 0.26f;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                Vector3 tan = (b - a).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
                Vector3 up = Vector3.Cross(tan, right).normalized;

                Vector3 aL = a - right * halfW, aR = a + right * halfW;
                Vector3 bL = b - right * halfW, bR = b + right * halfW;

                // Slick dark HDPE top deck
                mb.Face(aL, bL, bR, aR, BoxHdpeTop);

                // Crisp steel coping pipes along both outer edges (catches bright alpine sunlight!)
                mb.Tube(aL, bL, 0.045f, 0.045f, SteelTop, 6);
                mb.Tube(aR, bR, 0.045f, 0.045f, SteelTop, 6);

                // Painted side skirts extending cleanly down into the snowpack
                float gAL = snow.Height(aL.x, aL.z) - 0.55f;
                float gBL = snow.Height(bL.x, bL.z) - 0.55f;
                float gAR = snow.Height(aR.x, aR.z) - 0.55f;
                float gBR = snow.Height(bR.x, bR.z) - 0.55f;

                Vector3 aLBot = new(aL.x, Mathf.Min(aL.y - boxDepth, gAL), aL.z);
                Vector3 bLBot = new(bL.x, Mathf.Min(bL.y - boxDepth, gBL), bL.z);
                Vector3 aRBot = new(aR.x, Mathf.Min(aR.y - boxDepth, gAR), aR.z);
                Vector3 bRBot = new(bR.x, Mathf.Min(bR.y - boxDepth, gBR), bR.z);

                mb.Face(aLBot, bLBot, bL, aL, accent);
                mb.Face(aR, bR, bRBot, aRBot, accent);

                // Close front & rear end caps
                if (i == 0) mb.Face(aLBot, aL, aR, aRBot, PostDark);
                if (i == pts.Length - 2) mb.Face(bRBot, bR, bL, bLBot, PostDark);
            }
        }

        static void BuildParkEntranceArch(MeshBuilder mb, ISnow snow, float cx, float cz, float halfSpan)
        {
            const float archH = 7.4f;
            Vector3 leftBase = new(cx - halfSpan, snow.Height(cx - halfSpan, cz) - 0.8f, cz);
            Vector3 rightBase = new(cx + halfSpan, snow.Height(cx + halfSpan, cz) - 0.8f, cz);
            float topY = Mathf.Max(leftBase.y, rightBase.y) + archH;
            Vector3 leftTop = new(cx - halfSpan, topY, cz);
            Vector3 rightTop = new(cx + halfSpan, topY, cz);

            // Twin angled truss towers
            mb.Tube(leftBase, leftTop, 0.34f, 0.24f, PostDark, 8);
            mb.Tube(rightBase, rightTop, 0.34f, 0.24f, PostDark, 8);
            // Diagonal braces
            mb.Tube(leftBase + Vector3.right * 1.6f, leftTop - Vector3.up * 0.5f, 0.16f, 0.14f, ParkOrange, 6);
            mb.Tube(rightBase - Vector3.right * 1.6f, rightTop - Vector3.up * 0.5f, 0.16f, 0.14f, ParkOrange, 6);
            // Overhead freestyle banner beam (high-contrast safety orange + ice-blue trim)
            mb.Tube(leftTop, rightTop, 0.26f, 0.26f, PostDark, 8);
            mb.Tube(leftTop - Vector3.up * 1.05f, rightTop - Vector3.up * 1.05f, 0.20f, 0.20f, PostDark, 8);
            mb.Face(leftTop - Vector3.up * 1.0f, leftTop, rightTop, rightTop - Vector3.up * 1.0f, ParkOrange);
            mb.Face(rightTop - Vector3.up * 1.0f, rightTop, leftTop, leftTop - Vector3.up * 1.0f, ParkOrange);
            mb.Face(leftTop - Vector3.up * 1.22f, leftTop - Vector3.up * 1.0f, rightTop - Vector3.up * 1.0f, rightTop - Vector3.up * 1.22f, ParkCyan);
            mb.Face(rightTop - Vector3.up * 1.22f, rightTop - Vector3.up * 1.0f, leftTop - Vector3.up * 1.0f, leftTop - Vector3.up * 1.22f, ParkCyan);
        }

        static void BuildSuperpipeVisuals(MeshBuilder mb, ISnow snow)
        {
            // Razor-smooth flush Olympic blue-dye coping stripes & deck poles along BOTH 660 m symmetric walls!
            const float zStart = 2560f, zEnd = 3164f, step = 4f;
            int count = Mathf.FloorToInt((zEnd - zStart) / step) + 1;
            var rawY = new float[count];
            var smoothY = new float[count];

            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < count; i++)
                {
                    float z = zStart + i * step;
                    float x = CascadeCenterX(z) + 44f + side * 14.0f;
                    rawY[i] = snow.Height(x, z);
                }
                // 5-tap longitudinal smoothing so the blue dye stripe glides silk-smooth along the snow coping deck
                for (int i = 0; i < count; i++)
                {
                    float sum = 0f, wSum = 0f;
                    for (int k = -2; k <= 2; k++)
                    {
                        int idx = Mathf.Clamp(i + k, 0, count - 1);
                        float w = 3 - Mathf.Abs(k);
                        sum += rawY[idx] * w;
                        wSum += w;
                    }
                    smoothY[i] = sum / wSum;
                }

                for (int i = 0; i < count - 1; i++)
                {
                    float z0 = zStart + i * step, z1 = z0 + step;
                    float x0 = CascadeCenterX(z0) + 44f + side * 14.0f;
                    float x1 = CascadeCenterX(z1) + 44f + side * 14.0f;
                    float y0 = Mathf.Max(rawY[i], smoothY[i]) + 0.14f;
                    float y1 = Mathf.Max(rawY[i + 1], smoothY[i + 1]) + 0.14f;
                    // Continuous flat alpine-blue coping dye stripe cleanly clearing the 2 m mesh diagonal!
                    Vector3 aIn  = new(x0 - side * 0.28f, y0, z0);
                    Vector3 aOut = new(x0 + side * 0.28f, y0, z0);
                    Vector3 bIn  = new(x1 - side * 0.28f, y1, z1);
                    Vector3 bOut = new(x1 + side * 0.28f, y1, z1);
                    mb.Face(aIn, bIn, bOut, aOut, ParkCyan);
                    mb.Face(aOut, bOut, bIn, aIn, ParkCyan);

                    // Crisp deck marker pole every 28 m outside the coping lip
                    if (i % 7 == 0)
                    {
                        float px = x0 + side * 1.15f;
                        Vector3 p0 = new(px, snow.Height(px, z0) - 0.35f, z0);
                        Color poleAccent = (i % 14 == 0) ? ParkOrange : ParkCyan;
                        mb.Tube(p0, p0 + Vector3.up * 2.55f, 0.06f, 0.05f, PostDark, 6);
                        mb.Tube(p0 + Vector3.up * 1.65f, p0 + Vector3.up * 2.55f, 0.075f, 0.070f, poleAccent, 6);
                    }
                }
            }
        }

        static void BuildJumpLipFlags(MeshBuilder mb, ISnow snow)
        {
            void AddLipPair(float cx, float z, float halfW, Color col)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = cx + side * (halfW + 0.8f);
                    Vector3 p = new(x, snow.Height(x, z) - 0.35f, z);
                    mb.Tube(p, p + Vector3.up * 2.85f, 0.065f, 0.052f, PostDark, 6);
                    mb.Tube(p + Vector3.up * 1.65f, p + Vector3.up * 2.85f, 0.082f, 0.076f, col, 6);
                    Vector3 flagIn = new(-side * 0.62f, 0f, 0f);
                    mb.Face(p + Vector3.up * 2.15f, p + Vector3.up * 2.80f, p + Vector3.up * 2.80f + flagIn, p + Vector3.up * 2.15f + flagIn, col);
                    mb.Face(p + Vector3.up * 2.15f + flagIn, p + Vector3.up * 2.80f + flagIn, p + Vector3.up * 2.80f, p + Vector3.up * 2.15f, col);
                }
                // Crisp alpine-blue takeoff lip stripe right across the jump lip so players spot takeoff timing instantly!
                Vector3 lipL = new(cx - halfW * 0.82f, snow.Height(cx - halfW * 0.82f, z) + 0.045f, z);
                Vector3 lipR = new(cx + halfW * 0.82f, snow.Height(cx + halfW * 0.82f, z) + 0.045f, z);
                Vector3 lipL2 = new(lipL.x, snow.Height(lipL.x, z - 0.55f) + 0.045f, z - 0.55f);
                Vector3 lipR2 = new(lipR.x, snow.Height(lipR.x, z - 0.55f) + 0.045f, z - 0.55f);
                mb.Face(lipL2, lipL, lipR, lipR2, ParkCyan);
            }

            // Lane B (Pro Big Air Line, lx = -18 m): 5 steep jumps
            (float z, float hw)[] laneB = { (2595f, 11.0f), (2705f, 11.8f), (2830f, 12.6f), (2965f, 12.2f), (3100f, 13.5f) };
            foreach (var (z, hw) in laneB) AddLipPair(CascadeCenterX(z) - 18f, z, hw, ParkOrange);

            // Lane C (Hybrid Flow Line, lx = +12 m): Gap kicker, Slopestyle jump & Finish Quarterpipe
            AddLipPair(CascadeCenterX(2644f) + 12f, 2644f, 6.4f, ParkCyan);
            AddLipPair(CascadeCenterX(2975f) + 12f, 2975f, 10.8f, ParkGold);
            AddLipPair(CascadeCenterX(3195f) + 12f, 3195f, 12.2f, ParkRed);

            // Silverhorn Park Kickers (lx = -16 m) & finish quarterpipe (lx = +16 m)
            foreach (float z in new[] { 2695f, 2855f, 3030f })
                AddLipPair(SilverhornCenterX(z) - 16f, z, 9.8f, ParkOrange);
            AddLipPair(SilverhornCenterX(3108f) + 16f, 3108f, 8.5f, ParkCyan);
        }
    }
}
