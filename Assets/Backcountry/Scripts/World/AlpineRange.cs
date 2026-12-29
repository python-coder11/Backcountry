using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Builds a dramatic, geologically authentic 18.4 km x 18.4 km distant alpine mountain panorama
    /// combining real-world USGS 3DEP / Mapzen Terrarium 16-bit Grand Teton elevation data with
    /// crisp multi-octave ridged alpine crags & couloirs. Frames a sweeping sunlit glacial valley
    /// pass toward the low alpine sun so the blazing solar disc & golden rays shine cleanly over
    /// the saddle while towering jagged Teton spires soar on both flanks!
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
            const int res = 480;
            const float span = 18400f;
            const float centerZ = 640f;

            int vCount = (res + 1) * (res + 1);
            var verts = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            var colors = new Color32[vCount];
            var tris = new int[res * res * 6];

            int idx = 0;
            for (int j = 0; j <= res; j++)
            {
                float vz = (float)j / res;
                float wz = centerZ + (vz - 0.5f) * span;
                for (int i = 0; i <= res; i++)
                {
                    float ux = (float)i / res;
                    float wx = (ux - 0.5f) * span;

                    // Elliptical alpine basin around the playable Juniper Massif (pushed further back for true scale!)
                    float dx = wx / 840f;
                    float dz = (wz - 640f) / 1280f;
                    float rEll = Mathf.Sqrt(dx * dx + dz * dz);

                    float innerMask = Smooth(0.95f, 2.75f, rEll);
                    float outerDist = Mathf.Max(Mathf.Abs(ux - 0.5f), Mathf.Abs(vz - 0.5f)) * 2f;
                    float outerMask = 1f - Smooth(0.84f, 1.0f, outerDist);

                    float elev01;
                    if (dem != null)
                    {
                        float du = 0.18f + ux * 0.68f;
                        float dv = 0.12f + vz * 0.76f;
                        elev01 = SampleDem(dem, du, dv);
                    }
                    else
                    {
                        elev01 = TerrainBlueprint.RidgedFbm(wx * 0.00045f, wz * 0.00045f, 5, 17f);
                    }

                    // Layer crisp multi-octave alpine crags, sharp arêtes, and glacial couloirs onto the real DEM
                    float ridgeA = TerrainBlueprint.RidgedFbm(wx * 0.00078f + 13.7f, wz * 0.00078f - 8.3f, 4, 29f);
                    float ridgeB = TerrainBlueprint.RidgedFbm(wx * 0.00210f - 4.1f, wz * 0.00210f + 19.2f, 3, 53f);
                    float sharpRidge = Mathf.Pow(Mathf.Clamp01(ridgeA), 1.35f) * 0.74f + ridgeB * 0.26f;
                    float cragBoost = sharpRidge * Smooth(0.16f, 0.68f, elev01);

                    // Carve a sweeping sunlit glacial valley pass along the downrange solar corridor (+22 deg right of +Z)
                    float relZ = wz - centerZ;
                    float ang = Mathf.Atan2(wx, relZ);
                    float sunPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 22f));
                    float sunCorridor = 1f - 0.42f * (1f - Smooth(6f, 25f, sunPassDiff)) * Smooth(900f, 3200f, relZ);
                    float centerPassDiff = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 0f));
                    float valleyOpen = 1f - 0.24f * (1f - Smooth(8f, 30f, centerPassDiff)) * Smooth(900f, 3600f, relZ);

                    float distFromCenter = Mathf.Sqrt(wx * wx + relZ * relZ);
                    float farScale = Mathf.Lerp(0.70f, 1.22f, Smooth(1600f, 6800f, distFromCenter));

                    float baseValley = -820f;
                    float rawRelief = (elev01 * 1760f + cragBoost * 540f) * farScale * sunCorridor * valleyOpen;
                    float y = Mathf.Lerp(baseValley - 260f, baseValley + rawRelief, innerMask * outerMask);

                    verts[idx] = new Vector3(wx, y, wz);
                    uvs[idx] = new Vector2(wx * 0.005f, wz * 0.005f);

                    // Keep distant peaks bright & snow-dominant; shader exposes sharp dark granite on steep ridges!
                    float highRock = Smooth(0.68f, 0.96f, elev01 * 0.6f + ridgeA * 0.4f) * 0.22f;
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
                float wx = (i / (float)res - 0.5f) * span;
                float wz = centerZ + (j / (float)res - 0.5f) * span;
                if (Mathf.Abs(wx) < 420f && wz > -160f && wz < 1420f) continue;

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
