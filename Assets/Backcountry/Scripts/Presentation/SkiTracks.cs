using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // A bounded ring of independent segments so jumps never bridge gaps in the snow.
    // Tracks each ski's real world edge position & width with soft recessed snow shading.
    sealed class SkiTracks
    {
        const int Capacity = 260;
        readonly Mesh mesh;
        readonly Vector3[] vertices = new Vector3[Capacity * 8];
        readonly Vector3[] normals = new Vector3[Capacity * 8];
        readonly Vector2[] uvs = new Vector2[Capacity * 8];
        readonly Color32[] colors = new Color32[Capacity * 8];
        readonly Vector3[] lastEdges = new Vector3[4];
        Vector3 lastPosition;
        int cursor;
        bool connected;

        public SkiTracks(Transform parent, Material material)
        {
            var obj = new GameObject("Tracks", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var triangles = new int[Capacity * 12];
            for (int i = 0; i < vertices.Length; i++)
            {
                colors[i] = new Color32(255, 255, 255, 210);
                normals[i] = Vector3.up;
                int vInQuad = i % 4;
                uvs[i] = new Vector2((vInQuad & 1) == 0 ? 0f : 1f, vInQuad < 2 ? 0f : 1f);
            }
            for (int i = 0, j = 0; i < vertices.Length; i += 4)
            {
                triangles[j++] = i;
                triangles[j++] = i + 2;
                triangles[j++] = i + 1;
                triangles[j++] = i + 1;
                triangles[j++] = i + 2;
                triangles[j++] = i + 3;
            }
            mesh = new Mesh { name = "Tracks" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Clear()
        {
            connected = false;
            cursor = 0;
            System.Array.Clear(vertices, 0, vertices.Length);
            mesh.vertices = vertices;
        }

        public void Trace(Vector3 p, Quaternion rotation, SkiMotor motor, ISnow field)
        {
            if (!motor.Grounded || motor.Mode == TraversalMode.OnFoot || motor.Surface == Surface.Rock)
            {
                connected = false;
                return;
            }
            if (connected && (p - lastPosition).sqrMagnitude < .08f) return;

            Vector3 axis = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            float slipRatio = Mathf.Clamp01(Mathf.Abs(motor.Slip) / 3.8f);
            float surfaceDepth = motor.Surface == Surface.Powder ? 1.25f : motor.Surface == Surface.Ice ? 0.45f : 0.92f;
            float width = Mathf.Lerp(.058f, .195f, slipRatio) * (motor.Surface == Surface.Powder ? 1.28f : 1f);
            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.Clamp01((0.58f + 0.42f * slipRatio) * surfaceDepth)), 55, 245);
            var col = new Color32(255, 255, 255, alpha);

            for (int i = 0; i < 4; i++)
            {
                float offset = (i < 2 ? -.19f : .19f) + (i % 2 == 0 ? -width : width);
                Vector3 edge = p + axis * offset;
                edge.y = field.Height(edge.x, edge.z) + .028f;
                int index = cursor * 8 + i / 2 * 4 + i % 2;
                vertices[index] = connected ? lastEdges[i] : edge;
                vertices[index + 2] = edge;
                normals[index] = up;
                normals[index + 2] = up;
                colors[index] = col;
                colors[index + 2] = col;
                lastEdges[i] = edge;
            }
            connected = true;
            lastPosition = p;
            cursor = (cursor + 1) % Capacity;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            // Update AABB centered on active ski trail instead of scanning all 2,080 vertices on every 0.28 m step!
            mesh.bounds = new Bounds(p, new Vector3(180f, 120f, 180f));
        }
    }
}
