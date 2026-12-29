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

        public bool IsDirect => ImpactCos >= 0.62f;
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

        public int CountTreeTrunksWithin(Vector3 pos, float radius)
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
                    if (dx * dx + dz * dz < rSq) count++;
                }
            }
            return count;
        }

        public bool HitObstacle(Vector3 from, Vector3 to)
        {
            return ResolveMovement(from, to, to - from, 0.34f, 1.72f, out _);
        }

        public bool ResolveMovement(Vector3 from, Vector3 to, Vector3 velocity, float bodyRadius, float bodyHeight,
            out ObstacleContact contact)
        {
            contact = default;
            if (volumes.Count == 0) return false;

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
            float strongestImpact = -1f;
            Vector3 bestNormal = Vector3.forward;
            float bestPen = 0f;
            float bestCos = 0f;
            ObstacleKind bestKind = ObstacleKind.None;

            for (int s = 0; s < substeps; s++)
            {
                pos += stepDelta;

                // Up to 3 iterative depenetration passes cleanly resolve multi-obstacle wedges
                for (int iter = 0; iter < 3; iter++)
                {
                    bool iterHit = false;
                    float feetY = pos.y + 0.06f; // Small ski-base clearance so jumping clears low logs/rocks cleanly
                    float headY = pos.y + bodyHeight;

                    int cx0 = Mathf.FloorToInt((pos.x - bodyRadius - 0.5f) * InvCell);
                    int cx1 = Mathf.FloorToInt((pos.x + bodyRadius + 0.5f) * InvCell);
                    int cz0 = Mathf.FloorToInt((pos.z - bodyRadius - 0.5f) * InvCell);
                    int cz1 = Mathf.FloorToInt((pos.z + bodyRadius + 0.5f) * InvCell);

                    visited.Clear();
                    visitedSet.Clear();
                    for (int cz = cz0; cz <= cz1; cz++)
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        if (!grid.TryGetValue(CellKey(cx, cz), out var list)) continue;
                        for (int i = 0; i < list.Count; i++)
                        {
                            int idx = list[i];
                            if (visitedSet.Add(idx)) visited.Add(idx);
                        }
                    }

                    for (int i = 0; i < visited.Count; i++)
                    {
                        var vol = volumes[visited[i]];
                        if (feetY > vol.MaxY || headY < vol.MinY) continue;
                        if (pos.x + bodyRadius < vol.MinX || pos.x - bodyRadius > vol.MaxX) continue;
                        if (pos.z + bodyRadius < vol.MinZ || pos.z - bodyRadius > vol.MaxZ) continue;

                        if (!TestSkierCapsule(pos, feetY, headY, bodyRadius, in vol, out Vector3 nrm, out float pen))
                            continue;

                        // Push cleanly outside obstacle along horizontal normal
                        pos.x += nrm.x * (pen + 0.003f);
                        pos.z += nrm.z * (pen + 0.003f);
                        iterHit = true;
                        anyHit = true;

                        float cosImpact = horizDir.sqrMagnitude > 0.5f
                            ? Mathf.Clamp01(-Vector3.Dot(horizDir, nrm))
                            : 0.5f;
                        float severity = cosImpact * Mathf.Max(1f, horizSpeed) + pen * 2f;
                        if (severity > strongestImpact)
                        {
                            strongestImpact = severity;
                            bestNormal = nrm;
                            bestPen = pen;
                            bestCos = cosImpact;
                            bestKind = vol.Kind;
                        }
                    }

                    if (!iterHit) break;
                }

                // If we already hit a solid obstacle during a swept substep, stop advancing further into it
                if (anyHit) break;
            }

            if (!anyHit) return false;

            contact = new ObstacleContact {
                Hit = true,
                Kind = bestKind,
                ResolvedPosition = pos,
                Normal = bestNormal,
                Penetration = bestPen,
                ImpactCos = bestCos,
                ImpactSpeed = horizSpeed
            };
            return true;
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
