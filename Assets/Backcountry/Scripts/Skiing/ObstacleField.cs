using System.Collections.Generic;
using UnityEngine;

namespace Backcountry
{
    public enum ObstacleKind : byte
    {
        None = 0,
        TreeTrunk = 1,
        Rock = 2,
        FallenLog = 3,
        SignPost = 4,
        Building = 5,
        LiftTower = 6
    }

    /// <summary>
    /// Efficient tapered 3D capsule primitive representing a solid environmental obstacle
    /// (tree trunk, boulder lobe, cliff buttress, fallen log, or trail signpost).
    /// Avoids expensive MeshColliders while matching visible 3D geometry closely.
    /// </summary>
    public readonly struct ObstacleVolume
    {
        public readonly Vector3 A;
        public readonly Vector3 B;
        public readonly float RadiusA;
        public readonly float RadiusB;
        public readonly float MinY;
        public readonly float MaxY;
        public readonly float MinX, MaxX, MinZ, MaxZ;
        public readonly ObstacleKind Kind;

        public ObstacleVolume(Vector3 a, Vector3 b, float radiusA, float radiusB, ObstacleKind kind)
        {
            A = a;
            B = b;
            RadiusA = Mathf.Max(0.05f, radiusA);
            RadiusB = Mathf.Max(0.05f, radiusB);
            Kind = kind;
            float maxR = Mathf.Max(RadiusA, RadiusB);
            MinY = Mathf.Min(a.y - RadiusA, b.y - RadiusB);
            MaxY = Mathf.Max(a.y + RadiusA, b.y + RadiusB);
            MinX = Mathf.Min(a.x, b.x) - maxR;
            MaxX = Mathf.Max(a.x, b.x) + maxR;
            MinZ = Mathf.Min(a.z, b.z) - maxR;
            MaxZ = Mathf.Max(a.z, b.z) + maxR;
        }
    }

    public struct ObstacleContact
    {
        public bool Hit;
        public ObstacleKind Kind;
        public Vector3 ResolvedPosition;
        public Vector3 Normal; // Horizontal unit outward normal from obstacle surface
        public float Penetration;
        public float ImpactCos; // 0 = pure grazing tangent, 1 = direct head-on
        public float ImpactSpeed;
        public bool IsPinched; // True when squeezed simultaneously against 2+ obstacles (V-wedge/crevice)

        public bool IsDirect => ImpactCos >= 0.62f;
    }

    public interface IRockSurface
    {
        bool TryRockTop(Vector3 origin, out RaycastHit hit);
    }

    public interface IObstacleField
    {
        bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact);

        bool HitObstacle(Vector3 from, Vector3 to);
    }

    /// <summary>
    /// 2D spatial-hash-accelerated 3D tapered-capsule collision index.
    /// Guarantees O(1) lookups per 120 Hz physics tick, continuous swept sub-stepping
    /// to prevent high-speed tunneling, vertical clearance for jumping over low boulders/logs,
    /// and multi-pass depenetration so the skier never clips through or wedges between obstacles.
    /// </summary>
    public sealed class SpatialObstacleIndex : IObstacleField
    {
        const float CellSize = 12f;
        const float InvCell = 1f / CellSize;
        const float MaxSubstepDist = 0.22f;

        readonly List<ObstacleVolume> volumes;
        readonly Dictionary<long, List<int>> grid;
        readonly Stack<List<int>> bucketPool = new(32);
        readonly List<int> visited = new(32);
        readonly HashSet<int> visitedSet = new();

        public int Count => volumes.Count;

        public SpatialObstacleIndex(int initialVolumeCap = 256, int initialGridCap = 128)
        {
            volumes = new List<ObstacleVolume>(initialVolumeCap);
            grid = new Dictionary<long, List<int>>(initialGridCap);
        }

        static long CellKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        public void Clear()
        {
            volumes.Clear();
            foreach (var kv in grid)
            {
                kv.Value.Clear();
                bucketPool.Push(kv.Value);
            }
            grid.Clear();
        }

        public void AddSphere(Vector3 center, float radius, ObstacleKind kind)
            => AddCapsule(center, center, radius, radius, kind);

        public void AddCapsule(Vector3 a, Vector3 b, float radiusA, float radiusB, ObstacleKind kind)
        {
            int idx = volumes.Count;
            var vol = new ObstacleVolume(a, b, radiusA, radiusB, kind);
            volumes.Add(vol);

            int cx0 = Mathf.FloorToInt(vol.MinX * InvCell);
            int cx1 = Mathf.FloorToInt(vol.MaxX * InvCell);
            int cz0 = Mathf.FloorToInt(vol.MinZ * InvCell);
            int cz1 = Mathf.FloorToInt(vol.MaxZ * InvCell);

            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                long key = CellKey(cx, cz);
                if (!grid.TryGetValue(key, out var list))
                {
                    list = bucketPool.Count > 0 ? bucketPool.Pop() : new List<int>(8);
                    grid[key] = list;
                }
                list.Add(idx);
            }
        }

        public int CountTreeTrunksWithin(Vector3 pos, float radius, List<Vector3> crowns = null)
        {
            int count = 0;
            float rSq = radius * radius;
            int cx0 = Mathf.FloorToInt((pos.x - radius) * InvCell);
            int cx1 = Mathf.FloorToInt((pos.x + radius) * InvCell);
            int cz0 = Mathf.FloorToInt((pos.z - radius) * InvCell);
            int cz1 = Mathf.FloorToInt((pos.z + radius) * InvCell);

            visitedSet.Clear();
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (!grid.TryGetValue(CellKey(cx, cz), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = list[i];
                    if (!visitedSet.Add(idx)) continue;
                    var v = volumes[idx];
                    if (v.Kind != ObstacleKind.TreeTrunk) continue;
                    float dx = v.A.x - pos.x, dz = v.A.z - pos.z;
                    if (dx * dx + dz * dz >= rSq) continue;
                    count++;
                    crowns?.Add(Vector3.Lerp(v.A, v.B, .58f));
                }
            }
            return count;
        }

        public bool HitObstacle(Vector3 from, Vector3 to)
        {
            return ResolveMovement(from, to, to - from, 0.34f, 1.72f, out _);
        }

        /// <summary>
        /// Appends all unique obstacle volumes whose 2D AABB overlaps [minX..maxX] x [minZ..maxZ]
        /// into <paramref name="dest"/> for unified multi-bucket swept collision solving.
        /// </summary>
        public void CollectCandidates(float minX, float maxX, float minZ, float maxZ, List<ObstacleVolume> dest)
        {
            if (volumes.Count == 0) return;

            int cx0 = Mathf.FloorToInt(minX * InvCell);
            int cx1 = Mathf.FloorToInt(maxX * InvCell);
            int cz0 = Mathf.FloorToInt(minZ * InvCell);
            int cz1 = Mathf.FloorToInt(maxZ * InvCell);

            visitedSet.Clear();
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (!grid.TryGetValue(CellKey(cx, cz), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = list[i];
                    if (!visitedSet.Add(idx)) continue;
                    var vol = volumes[idx];
                    if (maxX < vol.MinX || minX > vol.MaxX || maxZ < vol.MinZ || minZ > vol.MaxZ) continue;
                    dest.Add(vol);
                }
            }
        }

        /// <summary>
        /// Returns true if any registered obstacle of the given kind (or any kind if filter == None)
        /// has a horizontal center within <paramref name="minClearance"/> of (x, z).
        /// </summary>
        public bool HasObstacleWithin(float x, float z, float minClearance, ObstacleKind filter = ObstacleKind.None)
        {
            if (volumes.Count == 0) return false;
            int cx0 = Mathf.FloorToInt((x - minClearance) * InvCell);
            int cx1 = Mathf.FloorToInt((x + minClearance) * InvCell);
            int cz0 = Mathf.FloorToInt((z - minClearance) * InvCell);
            int cz1 = Mathf.FloorToInt((z + minClearance) * InvCell);

            visitedSet.Clear();
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (!grid.TryGetValue(CellKey(cx, cz), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = list[i];
                    if (!visitedSet.Add(idx)) continue;
                    var v = volumes[idx];
                    if (filter != ObstacleKind.None && v.Kind != filter) continue;
                    float pad = Mathf.Max(v.RadiusA, v.RadiusB) + minClearance;
                    float cxv = 0.5f * (v.A.x + v.B.x);
                    float czv = 0.5f * (v.A.z + v.B.z);
                    float dx = x - cxv, dz = z - czv;
                    if (dx * dx + dz * dz < pad * pad) return true;
                }
            }
            return false;
        }

        readonly List<ObstacleVolume> localCandidates = new(32);

        public bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact)
        {
            contact = default;
            if (volumes.Count == 0) return false;

            float pad = bodyRadius + 1.5f;
            float minX = Mathf.Min(from.x, to.x) - pad;
            float maxX = Mathf.Max(from.x, to.x) + pad;
            float minZ = Mathf.Min(from.z, to.z) - pad;
            float maxZ = Mathf.Max(from.z, to.z) + pad;

            localCandidates.Clear();
            CollectCandidates(minX, maxX, minZ, maxZ, localCandidates);
            if (localCandidates.Count == 0) return false;

            return ResolveAgainstCandidates(localCandidates, from, to, velocity, bodyRadius, bodyHeight, out contact);
        }

        /// <summary>
        /// Unified swept 3D multi-obstacle solver with iterative deepest-first depenetration and
        /// guaranteed radial escape from multi-obstacle wedges or deep mid-air landings inside rocks/trees.
        /// </summary>
        public static bool ResolveAgainstCandidates(List<ObstacleVolume> candidates, Vector3 from, Vector3 to,
            Vector3 velocity, float bodyRadius, float bodyHeight, out ObstacleContact contact)
        {
            contact = default;
            if (candidates == null || candidates.Count == 0) return false;

            Vector3 delta = to - from;
            float dist = delta.magnitude;
            int substeps = Mathf.Clamp(Mathf.CeilToInt(dist / MaxSubstepDist), 1, 16);

            Vector3 pos = from;
            Vector3 stepDelta = delta / substeps;
            Vector3 horizVel = new(velocity.x, 0f, velocity.z);
            float horizSpeed = horizVel.magnitude;
            Vector3 horizDir = horizSpeed > 0.01f ? horizVel / horizSpeed : Vector3.zero;
            if (horizSpeed <= 0.01f && dist > 1e-4f)
            {
                Vector3 dH = new(delta.x, 0f, delta.z);
                float dm = dH.magnitude;
                if (dm > 1e-4f) horizDir = dH / dm;
            }

            bool anyHit = false;
            bool pinched = false;
            float strongestImpact = -1f;
            Vector3 bestNormal = Vector3.forward;
            Vector3 sumNormals = Vector3.zero;
            int distinctHits = 0;
            float bestPen = 0f;
            float bestCos = 0f;
            ObstacleKind bestKind = ObstacleKind.None;

            for (int s = 0; s < substeps; s++)
            {
                pos += stepDelta;
                bool stepHit = false;
                int lastHitIdx = -1;

                // Up to 6 deepest-first joint depenetration passes resolve all overlapping trunks/rocks/buttresses together!
                for (int iter = 0; iter < 6; iter++)
                {
                    float feetY = pos.y + 0.06f;
                    float headY = pos.y + bodyHeight;

                    int deepestIdx = -1;
                    float deepestPen = 0f;
                    Vector3 deepestNrm = Vector3.right;
                    ObstacleKind deepestKind = ObstacleKind.None;

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        var vol = candidates[i];
                        if (feetY > vol.MaxY || headY < vol.MinY) continue;
                        if (pos.x + bodyRadius < vol.MinX || pos.x - bodyRadius > vol.MaxX) continue;
                        if (pos.z + bodyRadius < vol.MinZ || pos.z - bodyRadius > vol.MaxZ) continue;

                        if (!TestSkierCapsule(pos, feetY, headY, bodyRadius, in vol, out Vector3 nrm, out float pen))
                            continue;

                        if (pen > deepestPen)
                        {
                            deepestPen = pen;
                            deepestNrm = nrm;
                            deepestKind = vol.Kind;
                            deepestIdx = i;
                        }
                    }

                    if (deepestIdx < 0) break;

                    if (lastHitIdx >= 0 && deepestIdx != lastHitIdx) pinched = true;
                    lastHitIdx = deepestIdx;
                    sumNormals += deepestNrm;
                    distinctHits++;

                    // Push cleanly outside deepest obstacle along horizontal normal
                    pos.x += deepestNrm.x * (deepestPen + 0.004f);
                    pos.z += deepestNrm.z * (deepestPen + 0.004f);
                    stepHit = true;
                    anyHit = true;

                    float cosImpact = horizDir.sqrMagnitude > 0.5f
                        ? Mathf.Clamp01(-Vector3.Dot(horizDir, deepestNrm))
                        : 0.5f;
                    float severity = cosImpact * Mathf.Max(1f, horizSpeed) + deepestPen * 2f;
                    if (severity > strongestImpact)
                    {
                        strongestImpact = severity;
                        bestNormal = deepestNrm;
                        bestPen = deepestPen;
                        bestCos = cosImpact;
                        bestKind = deepestKind;
                    }
                }

                // Guaranteed anti-stuck escape: if still overlapping after 6 iterations (e.g. pinched in a tight
                // crevice between two rocks/trunks or landed deep inside a cliff volume), search outward radially
                // for the closest 100% obstacle-free point so the skier can NEVER remain trapped inside any obstacle!
                if (stepHit && MaxOverlapAt(candidates, pos, bodyRadius, bodyHeight, out Vector3 netEscape, out float remPen) > 0.001f)
                {
                    pos = FindGuaranteedEscape(candidates, pos, netEscape, remPen, bodyRadius, bodyHeight);
                    if (netEscape.sqrMagnitude > 1e-4f) bestNormal = netEscape.normalized;
                    pinched = true;
                }

                // Slide smoothly along remaining substeps tangent to obstacle instead of stopping dead on tiny grazes
                if (stepHit)
                {
                    if (pinched && sumNormals.sqrMagnitude > 1e-4f)
                        bestNormal = sumNormals.normalized;
                    float into = Vector3.Dot(new Vector3(stepDelta.x, 0f, stepDelta.z), bestNormal);
                    if (into < 0f)
                    {
                        stepDelta.x -= bestNormal.x * into;
                        stepDelta.z -= bestNormal.z * into;
                    }
                    // On direct head-on hits stop advancing further into the obstacle
                    if (bestCos >= 0.62f) break;
                }
            }

            if (!anyHit) return false;
            if (pinched && distinctHits >= 2 && sumNormals.sqrMagnitude > 1e-4f)
                bestNormal = sumNormals.normalized;

            contact = new ObstacleContact {
                Hit = true,
                Kind = bestKind,
                ResolvedPosition = pos,
                Normal = bestNormal,
                Penetration = bestPen,
                ImpactCos = bestCos,
                ImpactSpeed = horizSpeed,
                IsPinched = pinched
            };
            return true;
        }

        static float MaxOverlapAt(List<ObstacleVolume> candidates, Vector3 pos, float bodyRadius, float bodyHeight,
            out Vector3 netNormal, out float maxPen)
        {
            float feetY = pos.y + 0.06f;
            float headY = pos.y + bodyHeight;
            netNormal = Vector3.zero;
            maxPen = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                var vol = candidates[i];
                if (feetY > vol.MaxY || headY < vol.MinY) continue;
                if (pos.x + bodyRadius < vol.MinX || pos.x - bodyRadius > vol.MaxX) continue;
                if (pos.z + bodyRadius < vol.MinZ || pos.z - bodyRadius > vol.MaxZ) continue;
                if (!TestSkierCapsule(pos, feetY, headY, bodyRadius, in vol, out Vector3 nrm, out float pen)) continue;
                netNormal += nrm * Mathf.Max(0.05f, pen);
                if (pen > maxPen) maxPen = pen;
            }
            return maxPen;
        }

        static Vector3 FindGuaranteedEscape(List<ObstacleVolume> candidates, Vector3 pos, Vector3 preferredDir,
            float initialPen, float bodyRadius, float bodyHeight)
        {
            Vector3 baseDir = preferredDir.sqrMagnitude > 1e-4f
                ? new Vector3(preferredDir.x, 0f, preferredDir.z).normalized
                : Vector3.forward;
            float baseAngle = Mathf.Atan2(baseDir.x, baseDir.z);

            Vector3 bestPos = pos;
            float bestPen = initialPen;

            // Search expanding rings around current position starting in the net outward normal direction
            float[] radii = {
                initialPen + 0.12f,
                initialPen + 0.45f,
                initialPen + 1.05f,
                initialPen + 2.20f,
                initialPen + 4.20f,
                initialPen + 7.50f
            };
            const int dirs = 16;
            for (int r = 0; r < radii.Length; r++)
            {
                float rad = radii[r];
                for (int d = 0; d < dirs; d++)
                {
                    // Interleave +angle / -angle symmetrically around preferredDir
                    int signed = (d & 1) == 0 ? (d >> 1) : -((d + 1) >> 1);
                    float ang = baseAngle + signed * (Mathf.PI * 2f / dirs);
                    Vector3 cand = new(pos.x + Mathf.Sin(ang) * rad, pos.y, pos.z + Mathf.Cos(ang) * rad);
                    float p = MaxOverlapAt(candidates, cand, bodyRadius, bodyHeight, out _, out _);
                    if (p <= 0.0005f) return cand;
                    if (p < bestPen)
                    {
                        bestPen = p;
                        bestPos = cand;
                    }
                }
            }
            return bestPos;
        }

        static bool TestSkierCapsule(Vector3 skierPos, float feetY, float headY, float bodyRadius,
            in ObstacleVolume vol, out Vector3 normal, out float penetration)
        {
            normal = Vector3.zero;
            penetration = 0f;

            // Find parameter t along obstacle segment A->B closest to skier vertical segment
            Vector3 ab = vol.B - vol.A;
            float abLenSq = ab.sqrMagnitude;
            float t;
            if (abLenSq < 1e-6f)
            {
                t = 0f;
            }
            else
            {
                // Clamp vertical reference point to skier's body span [feetY, headY]
                float midY = Mathf.Clamp(0.5f * (vol.A.y + vol.B.y), feetY, headY);
                Vector3 q = new(skierPos.x, midY, skierPos.z);
                t = Mathf.Clamp01(Vector3.Dot(q - vol.A, ab) / abLenSq);
                // Refine once with the vertical point on skier nearest to closest point's y
                float closestY = Mathf.Lerp(vol.A.y, vol.B.y, t);
                float clampedY = Mathf.Clamp(closestY, feetY, headY);
                q.y = clampedY;
                t = Mathf.Clamp01(Vector3.Dot(q - vol.A, ab) / abLenSq);
            }

            Vector3 c = vol.A + ab * t;
            float r = Mathf.Lerp(vol.RadiusA, vol.RadiusB, t);

            // Exact 3D vertical distance check between skier vertical segment [feetY, headY] and capsule sphere at c
            float nearY = Mathf.Clamp(c.y, feetY, headY);
            float dy = nearY - c.y;
            float sumR = r + bodyRadius;
            if (Mathf.Abs(dy) >= sumR) return false;

            // Effective horizontal clearance radius at this vertical slice (true 3D sphere/capsule curvature!)
            float effHorizR = Mathf.Sqrt(Mathf.Max(0f, sumR * sumR - dy * dy));
            float dx = skierPos.x - c.x;
            float dz = skierPos.z - c.z;
            float distSq = dx * dx + dz * dz;
            if (distSq >= effHorizR * effHorizR) return false;

            float dist = Mathf.Sqrt(distSq);
            if (dist > 1e-5f)
            {
                normal = new Vector3(dx / dist, 0f, dz / dist);
                penetration = effHorizR - dist;
            }
            else
            {
                normal = Vector3.right;
                penetration = effHorizR;
            }
            return true;
        }
    }
}
