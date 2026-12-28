using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Builds dramatic, multi-layered distant alpine mountain ranges surrounding the playable
    /// massif using ridged multifractal geology, sharp pyramidal arêtes, glaciated U-valleys,
    /// couloirs, and slope-adaptive snow/granite coloring rendered with SnowTerrain.shader.
    /// </summary>
    static class AlpineRange
    {
        public static void Build(Transform parent, Material terrainMaterial)
        {
            var root = new GameObject("Alpine Range").transform;
            root.SetParent(parent, false);

            // Inner ring (1.2 km .. 3.4 km): bold nearby jagged sub-peaks, granite faces & valley walls
            BuildRing(root, "Range Mid", terrainMaterial,
                innerRadius: 960f, outerRadius: 3450f, centerZ: 640f,
                baseY: -690f, peakGain: 980f, rockExposure: 0.42f,
                slices: 320, rows: 44, seedOffset: 17f);

            // Outer high-alpine massif ring (3.0 km .. 7.8 km): soaring snow-capped Matterhorn/Teton silhouettes
            BuildRing(root, "Range High", terrainMaterial,
                innerRadius: 2950f, outerRadius: 7600f, centerZ: 740f,
                baseY: -760f, peakGain: 1580f, rockExposure: 0.56f,
                slices: 300, rows: 38, seedOffset: 83f);
        }

        static void BuildRing(Transform parent, string name, Material material,
            float innerRadius, float outerRadius, float centerZ,
            float baseY, float peakGain, float rockExposure,
            int slices, int rows, float seedOffset)
        {
            int vertCount = (slices + 1) * (rows + 1);
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color32[vertCount];
            var tris = new int[slices * rows * 6];

            int idx = 0;
            for (int i = 0; i <= slices; i++)
            {
                float angle = (i % slices) * (2f * Mathf.PI / slices);
                float sx = Mathf.Sin(angle);
                float sz = Mathf.Cos(angle);

                // Sculpt dramatic glacial valley vista downrange (+Z) so the player sees layered peaks
                // framing a sweeping alpine corridor rather than a flat wall!
                float valleyCorridor = 1f - 0.34f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 0f) / 28f, 2f));
                // Sculpt crisp irregular mountain summits around the compass
                float macroMassif = TerrainBlueprint.RidgedFbm(sx * 2.1f + seedOffset, sz * 2.1f + seedOffset, 4, seedOffset);
                float arête = TerrainBlueprint.RidgedFbm(sx * 5.2f + seedOffset * 0.7f, sz * 5.2f - seedOffset * 0.4f, 3, seedOffset + 40f);

                for (int j = 0; j <= rows; j++)
                {
                    float t = (float)j / rows;
                    // Non-linear radial spacing: denser near playable valley, wider at horizon
                    float rt = Mathf.Pow(t, 1.18f);
                    float radius = Mathf.Lerp(innerRadius, outerRadius, rt);
                    float wx = sx * radius;
                    float wz = centerZ + sz * (radius * 1.14f);

                    // Ridge envelope peaks sharply around t = 0.65..0.85, then falls away cleanly behind
                    float env = Mathf.Sin(Mathf.Clamp01(t * 1.06f) * Mathf.PI * 0.88f);
                    env = Mathf.Pow(Mathf.Max(0f, env), 0.78f);

                    // Sharp ridged multifractal geology + steep vertical couloir gullies
                    float ridge3D = TerrainBlueprint.RidgedFbm(wx * 0.00052f, wz * 0.00052f, 5, seedOffset + 12f);
                    float couloir = TerrainBlueprint.RidgedFbm(wx * 0.0019f + 4.3f, wz * 0.0019f + 8.1f, 3, seedOffset + 65f);
                    float spurs = TerrainBlueprint.Fbm(wx * 0.0011f, wz * 0.0011f, 3, seedOffset + 90f);

                    // Glacial U-valley floor transition near t=0 so range never clips abruptly into playable terrain
                    float height = baseY
                        + env * valleyCorridor * peakGain * (0.28f + 0.50f * macroMassif + 0.22f * arête) * (0.45f + 0.72f * ridge3D)
                        + env * 135f * (couloir - 0.45f)
                        + env * 85f * (spurs - 0.5f);

                    // Lower the inner lip smoothly beneath the playable valley edge so seams stay invisible
                    if (t < 0.14f)
                        height = Mathf.Lerp(baseY - 120f, height, Mathf.SmoothStep(0f, 1f, t / 0.14f));

                    verts[idx] = new Vector3(wx, height, wz);
                    uvs[idx] = new Vector2(wx * 0.01f, wz * 0.01f);

                    // Encode vertex colors for SnowTerrain.shader:
                    // R=0 (ungroomed), G=0 (no ice), B=exposed granite rock weight (boosted on high sharp faces), A=variation
                    float couloirM = Mathf.Clamp01((couloir - 0.32f) / 0.46f);
                    float elevM = Mathf.Clamp01((height + 250f) / 670f);
                    float rockW = Mathf.Clamp01(rockExposure * couloirM * couloirM * (3f - 2f * couloirM) * elevM);
                    float variation = Mathf.Clamp01(0.35f + 0.55f * spurs);
                    colors[idx] = new Color(0f, 0f, rockW, variation);
                    idx++;
                }
            }

            int tri = 0;
            int stride = rows + 1;
            for (int i = 0; i < slices; i++)
            for (int j = 0; j < rows; j++)
            {
                int a = i * stride + j;
                int b = (i + 1) * stride + j;
                int c = b + 1;
                int d = a + 1;
                tris[tri++] = a; tris[tri++] = d; tris[tri++] = b;
                tris[tri++] = b; tris[tri++] = d; tris[tri++] = c;
            }

            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Weld ring seam normals across i=0 and i=slices for seamless 360-degree mountain vistas
            var normals = mesh.normals;
            for (int j = 0; j <= rows; j++)
            {
                int i0 = j;
                int i1 = slices * stride + j;
                Vector3 avg = (normals[i0] + normals[i1]).normalized;
                normals[i0] = avg;
                normals[i1] = avg;
            }
            mesh.SetNormals(normals);
            mesh.UploadMeshData(true);

            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
