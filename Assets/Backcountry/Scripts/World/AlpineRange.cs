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
            const int res = 640;
            const float span = 42000f;
            const float centerX = 0f;
            const float centerZ = 2296f; // Exact midpoint of [-1800 .. +6392]

            int vCount = (res + 1) * (res + 1);
            var verts = new Vector3[vCount];
            var uvs = new Vector4[vCount];
            var colors = new Color32[vCount];
            var tris = new int[res * res * 6];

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

                    // Seamless elevation-locked collar matching the exact perimeter of the 8,192 m x 8,192 m massif!
                    float dxPlay = Mathf.Max(0f, Mathf.Abs(wx) - (WorldData.WorldMaxX - 180f));
                    float dzPlay = Mathf.Max(0f, Mathf.Max(WorldData.WorldMinZ + 180f - wz, wz - (WorldData.WorldMaxZ - 180f)));
                    float distOut = Mathf.Sqrt(dxPlay * dxPlay + dzPlay * dzPlay);

                    float innerMask = Smooth(80f, 3400f, distOut);
                    float outerDist = Mathf.Max(Mathf.Abs(ux - 0.5f), Mathf.Abs(vz - 0.5f)) * 2f;
                    float outerMask = 1f - Smooth(0.84f, 1.0f, outerDist);

                    float elev01;
                    if (dem != null)
                    {
                        float du = 0.08f + ux * 0.84f;
                        float dv = 0.08f + vz * 0.84f;
                        elev01 = SampleDem(dem, du, dv);
                    }
                    else
                    {
                        elev01 = TerrainBlueprint.RidgedFbm(wx * 0.00025f, wz * 0.00025f, 5, 17f);
                    }

                    // Crisp multi-octave alpine crags, sharp arêtes, and glacial couloirs on real Teton DEM
                    float ridgeA = TerrainBlueprint.RidgedFbm(wx * 0.00042f + 13.7f, wz * 0.00042f - 8.3f, 4, 29f);
                    float ridgeB = TerrainBlueprint.RidgedFbm(wx * 0.00125f - 4.1f, wz * 0.00125f + 19.2f, 3, 53f);
                    float sharpRidge = Mathf.Pow(Mathf.Clamp01(ridgeA), 1.35f) * 0.74f + ridgeB * 0.26f;
                    float cragBoost = sharpRidge * Smooth(0.14f, 0.65f, elev01);

                    // Open a sweeping sunlit glacial valley pass along the downrange solar corridor (+22 deg right of +Z)
                    float relZ = wz - centerZ;
                    float ang = Mathf.Atan2(wx, relZ);
                    float sunPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 22f));
                    float sunCorridor = 1f - 0.48f * (1f - Smooth(6f, 26f, sunPassDiff)) * Smooth(3600f, 9500f, relZ);
                    float centerPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 0f));
                    float valleyOpen = 1f - 0.28f * (1f - Smooth(8f, 32f, centerPassDiff)) * Smooth(3600f, 10500f, relZ);

                    float distFromCenter = Mathf.Sqrt(wx * wx + relZ * relZ);
                    float farScale = Mathf.Lerp(0.78f, 1.32f, Smooth(5200f, 15500f, distFromCenter));

                    // Match the exact playable world edge height at distOut = 0, eliminating any perimeter cliff or seam!
                    float edgeY = world != null
                        ? world.SampleBaseHeight(Mathf.Clamp(wx, WorldData.WorldMinX, WorldData.WorldMaxX),
                                                 Mathf.Clamp(wz, WorldData.WorldMinZ, WorldData.WorldMaxZ)) - 6f
                        : (wz < 1200f ? -650f : -1180f);
                    float baseSkirt = Mathf.Lerp(-620f, -1220f, Smooth(300f, 2100f, wz));
                    float rawRelief = (elev01 * 2180f + cragBoost * 680f) * farScale * sunCorridor * valleyOpen;
                    float farY = Mathf.Lerp(baseSkirt - 180f, baseSkirt + rawRelief, outerMask);
                    float y = Mathf.Lerp(edgeY, farY, innerMask);

                    verts[idx] = new Vector3(wx, y, wz);
                    // Distant valley flanks below 2,900 m get organic snow-dusted evergreen forest tint via uv.z!
                    float distantForest = Smooth(-220f, -920f, y) * Smooth(0.15f, 0.55f, 1f - ridgeA) * 0.58f;
                    uvs[idx] = new Vector4(wx * 0.005f, wz * 0.005f, distantForest, -1f);

                    float highRock = Smooth(0.62f, 0.94f, elev01 * 0.58f + ridgeA * 0.42f) * 0.28f;
                    float var = Mathf.Clamp01(0.45f + 0.45f * elev01);
                    colors[idx] = new Color(0f, 0f, highRock, var);
                    idx++;
                }
            }

            int tri = 0;
            int stride = res + 1;
            for (int j = 0; j < res; j++)
            for (int i = 0; i < res; i++)
            {
                int a = j * stride + i;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;
                float wx = centerX + (i / (float)res - 0.5f) * span;
                float wz = centerZ + (j / (float)res - 0.5f) * span;
                // Cut clean interior hole inside the playable 8.2 x 8.2 km massif (leaving ~180 m overlap under rim!)
                if (wx > WorldData.WorldMinX + 180f && wx < WorldData.WorldMaxX - 180f
                    && wz > WorldData.WorldMinZ + 180f && wz < WorldData.WorldMaxZ - 180f)
                    continue;

                tris[tri++] = a; tris[tri++] = c; tris[tri++] = b;
                tris[tri++] = b; tris[tri++] = c; tris[tri++] = d;
            }
            if (tri < tris.Length) Array.Resize(ref tris, tri);

            var mesh = new Mesh { name = "Range GrandTetonDEM", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);

            var obj = new GameObject("Range GrandTetonDEM", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
    }
}
