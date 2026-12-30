using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Builds a dramatic, geologically authentic 42 km x 42 km distant alpine mountain panorama
    /// combining real-world USGS 3DEP / Mapzen Terrarium 16-bit Grand Teton elevation data with
    /// crisp multi-octave ridged alpine crags & couloirs. Wraps seamlessly outside the 8.2 km x 8.2 km
    /// playable Juniper–Cascade Alpine Range while opening a sweeping sunlit glacial valley pass
    /// toward the blazing morning sun on the south-southeast horizon!
    /// </summary>
    static class AlpineRange
    {
        const int DemSize = 512;

        public static void Build(Transform parent, Material terrainMaterial, TextAsset tetonDem)
        {
            var root = new GameObject("Alpine Range").transform;
            root.SetParent(parent, false);

            ushort[] dem = ParseDem(tetonDem);
            BuildTetonPanorama(root, terrainMaterial, dem);
        }

        static ushort[] ParseDem(TextAsset asset)
        {
            if (asset == null) return null;
            byte[] bytes = asset.bytes;
            if (bytes == null || bytes.Length < DemSize * DemSize * 2) return null;
            var data = new ushort[DemSize * DemSize];
            Buffer.BlockCopy(bytes, 0, data, 0, data.Length * 2);
            return data;
        }

        static float SampleDem(ushort[] dem, float u, float v)
        {
            u = Mathf.PingPong(Mathf.Abs(u), 1f);
            v = Mathf.PingPong(Mathf.Abs(v), 1f);
            float fx = u * (DemSize - 1);
            float fy = v * (DemSize - 1);
            int x0 = Mathf.Clamp((int)fx, 0, DemSize - 2);
            int y0 = Mathf.Clamp((int)fy, 0, DemSize - 2);
            float tx = fx - x0;
            float ty = fy - y0;
            float a = dem[y0 * DemSize + x0];
            float b = dem[y0 * DemSize + x0 + 1];
            float c = dem[(y0 + 1) * DemSize + x0];
            float d = dem[(y0 + 1) * DemSize + x0 + 1];
            float h = Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
            return h / 65535f;
        }

        static void BuildTetonPanorama(Transform parent, Material material, ushort[] dem)
        {
            // Preserve the DEM's ridge detail before partitioning into culled chunks.
            const int res = 512;
            const int chunksPerSide = 4;
            const int chunkQuads = res / chunksPerSide;
            const float span = 42000f;
            const float centerX = 0f;
            const float centerZ = 2296f; // Exact midpoint of [-1800 .. +6392]

            int stride = res + 1;
            int vCount = stride * stride;
            var allVerts = new Vector3[vCount];
            var allNormals = new Vector3[vCount];
            var allUvs = new Vector4[vCount];
            var allColors = new Color32[vCount];

            var world = WorldData.Current;
            int idx = 0;
            for (int j = 0; j <= res; j++)
            {
                float vz = (float)j / res;
                float wz = centerZ + (vz - 0.5f) * span;
                for (int i = 0; i <= res; i++)
                {
                    float ux = (float)i / res;
                    float wx = centerX + (ux - 0.5f) * span;

                    float dxPlay = Mathf.Max(0f, Mathf.Abs(wx) - (WorldData.WorldMaxX - 180f));
                    float dzPlay = Mathf.Max(0f, Mathf.Max(WorldData.WorldMinZ + 180f - wz, wz - (WorldData.WorldMaxZ - 180f)));
                    float distOut = Mathf.Sqrt(dxPlay * dxPlay + dzPlay * dzPlay);

                    float innerMask = Smooth(80f, 3400f, distOut);
                    float outerDist = Mathf.Max(Mathf.Abs(ux - 0.5f), Mathf.Abs(vz - 0.5f)) * 2f;
                    float outerMask = 1f - Smooth(0.84f, 1.0f, outerDist);

                    float elev01 = dem != null
                        ? SampleDem(dem, 0.08f + ux * 0.84f, 0.08f + vz * 0.84f)
                        : TerrainBlueprint.RidgedFbm(wx * 0.00025f, wz * 0.00025f, 5, 17f);

                    float ridgeA = TerrainBlueprint.RidgedFbm(wx * 0.00042f + 13.7f, wz * 0.00042f - 8.3f, 4, 29f);
                    float ridgeB = TerrainBlueprint.RidgedFbm(wx * 0.00125f - 4.1f, wz * 0.00125f + 19.2f, 3, 53f);
                    float sharpRidge = Mathf.Pow(Mathf.Clamp01(ridgeA), 1.65f) * .66f + ridgeB * .34f;
                    // Sharpen actual divides and cut their drainages instead of lifting every slope.
                    float convexity = 0f;
                    if (dem != null)
                    {
                        float u = .08f + ux * .84f, v = .08f + vz * .84f;
                        const float d = 5f / DemSize;
                        convexity = elev01 - .25f * (SampleDem(dem, u - d, v) + SampleDem(dem, u + d, v)
                            + SampleDem(dem, u, v - d) + SampleDem(dem, u, v + d));
                    }
                    float cragBoost = (sharpRidge + 1.65f * convexity) * Smooth(.06f, .57f, elev01);

                    float relZ = wz - centerZ;
                    float ang = Mathf.Atan2(wx, relZ);
                    float sunPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 22f));
                    float sunCorridor = 1f - 0.48f * (1f - Smooth(6f, 26f, sunPassDiff)) * Smooth(3600f, 9500f, relZ);
                    float centerPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 0f));
                    float valleyOpen = 1f - 0.28f * (1f - Smooth(8f, 32f, centerPassDiff)) * Smooth(3600f, 10500f, relZ);

                    float distFromCenter = Mathf.Sqrt(wx * wx + relZ * relZ);
                    float farScale = Mathf.Lerp(0.78f, 1.32f, Smooth(5200f, 15500f, distFromCenter));

                    float edgeY = world != null
                        ? world.SampleBaseHeight(Mathf.Clamp(wx, WorldData.WorldMinX, WorldData.WorldMaxX),
                                                 Mathf.Clamp(wz, WorldData.WorldMinZ, WorldData.WorldMaxZ)) - 6f
                        : (wz < 1200f ? -650f : -1180f);
                    float baseSkirt = Mathf.Lerp(-620f, -1220f, Smooth(300f, 2100f, wz));
                    float rawRelief = (elev01 * 2180f + cragBoost * 870f) * farScale * sunCorridor * valleyOpen;
                    float farY = Mathf.Lerp(baseSkirt - 180f, baseSkirt + rawRelief, outerMask);
                    float y = Mathf.Lerp(edgeY, farY, innerMask);

                    allVerts[idx] = new Vector3(wx, y, wz);
                    float distantForest = Smooth(-220f, -920f, y) * Smooth(0.15f, 0.55f, 1f - ridgeA) * 0.58f;
                    allUvs[idx] = new Vector4(wx * 0.005f, wz * 0.005f, distantForest, -1f);

                    float highRock = Smooth(.38f, .85f, elev01 * .52f + sharpRidge * .48f + convexity) * .57f;
                    float var = Mathf.Clamp01(0.45f + 0.45f * elev01);
                    allColors[idx] = new Color(0f, 0f, highRock, var);
                    idx++;
                }
            }

            // Compute seamless continuous normals across chunk boundaries before slicing into 16 frustum-culled meshes
            float stepW = span / res;
            float inv2Step = 1f / (2f * stepW);
            for (int j = 0; j <= res; j++)
            {
                int jm = Mathf.Max(0, j - 1);
                int jp = Mathf.Min(res, j + 1);
                for (int i = 0; i <= res; i++)
                {
                    int im = Mathf.Max(0, i - 1);
                    int ip = Mathf.Min(res, i + 1);
                    float hL = allVerts[j * stride + im].y;
                    float hR = allVerts[j * stride + ip].y;
                    float hD = allVerts[jm * stride + i].y;
                    float hU = allVerts[jp * stride + i].y;
                    float nx = (hL - hR) * inv2Step;
                    float nz = (hD - hU) * inv2Step;
                    float invLen = 1f / Mathf.Sqrt(nx * nx + 1f + nz * nz);
                    allNormals[j * stride + i] = new Vector3(nx * invLen, invLen, nz * invLen);
                }
            }

            int cStride = chunkQuads + 1;
            int cVertCount = cStride * cStride;
            var cVerts = new Vector3[cVertCount];
            var cNorms = new Vector3[cVertCount];
            var cUvs = new Vector4[cVertCount];
            var cCols = new Color32[cVertCount];
            var cTris = new int[chunkQuads * chunkQuads * 6];

            for (int cz = 0; cz < chunksPerSide; cz++)
            for (int cx = 0; cx < chunksPerSide; cx++)
            {
                int i0 = cx * chunkQuads;
                int j0 = cz * chunkQuads;

                int tri = 0;
                for (int lj = 0; lj < chunkQuads; lj++)
                for (int li = 0; li < chunkQuads; li++)
                {
                    int gi = i0 + li;
                    int gj = j0 + lj;
                    float wx = centerX + (gi / (float)res - 0.5f) * span;
                    float wz = centerZ + (gj / (float)res - 0.5f) * span;
                    if (wx > WorldData.WorldMinX + 180f && wx < WorldData.WorldMaxX - 180f
                        && wz > WorldData.WorldMinZ + 180f && wz < WorldData.WorldMaxZ - 180f)
                        continue;

                    int a = lj * cStride + li;
                    int b = a + 1;
                    int c = a + cStride;
                    int d = c + 1;
                    cTris[tri++] = a; cTris[tri++] = c; cTris[tri++] = b;
                    cTris[tri++] = b; cTris[tri++] = c; cTris[tri++] = d;
                }
                if (tri == 0) continue;

                for (int lj = 0; lj <= chunkQuads; lj++)
                {
                    int srcRow = (j0 + lj) * stride + i0;
                    int dstRow = lj * cStride;
                    for (int li = 0; li <= chunkQuads; li++)
                    {
                        cVerts[dstRow + li] = allVerts[srcRow + li];
                        cNorms[dstRow + li] = allNormals[srcRow + li];
                        cUvs[dstRow + li] = allUvs[srcRow + li];
                        cCols[dstRow + li] = allColors[srcRow + li];
                    }
                }

                var trisOut = new int[tri];
                Array.Copy(cTris, trisOut, tri);

                var mesh = new Mesh { name = $"Range GrandTetonDEM_{cx}_{cz}" };
                mesh.SetVertices(cVerts);
                mesh.SetNormals(cNorms);
                mesh.SetUVs(0, cUvs);
                mesh.SetColors(cCols);
                mesh.SetTriangles(trisOut, 0, calculateBounds: true);
                mesh.UploadMeshData(true);

                var obj = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(parent, false);
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = obj.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
    }
}
