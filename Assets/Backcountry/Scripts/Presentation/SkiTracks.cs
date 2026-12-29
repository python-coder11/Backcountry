using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // Session ring. Only upload new quads, even when retracing an old line.
    sealed class SkiTracks
    {
        const int Capacity = 8192;
        struct Vertex
        {
            public Vector3 position, normal;
            public Color32 tint;
            public Vector2 uv;
        }

        readonly Mesh mesh;
        readonly Vertex[] buffer = new Vertex[Capacity * 4];
        readonly Vertex[] edge = new Vertex[4];
        readonly Vector3[] previous = new Vector3[2];
        readonly bool[] connected = new bool[2];
        int cursor;

        public SkiTracks(Transform parent, Material material)
        {
            var obj = new GameObject("Tracks", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var triangles = new int[Capacity * 6];
            for (int i = 0, j = 0; i < buffer.Length; i += 4)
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
            mesh.SetVertexBufferParams(buffer.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(buffer, 0, 0, buffer.Length);
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 16000);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Break(bool clear)
        {
            connected[0] = connected[1] = false;
            if (!clear) return;
            cursor = 0;
            System.Array.Clear(buffer, 0, buffer.Length);
            mesh.SetVertexBufferData(buffer, 0, 0, buffer.Length);
        }

        public void Trace(SkierView skier, SkiMotor motor, Snowfield field, SnowFeedback f)
        {
            if (!motor.Grounded || f.takeoff) { Break(false); return; }
            int start = cursor;
            bool boot = motor.Mode == TraversalMode.OnFoot;
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = skier.Contact(i);
                if (boot)
                {
                    connected[i] = false;
                    if (i != f.step) continue;
                }
                Vector3 from = boot ? p - skier.Forward(i) * .11f : previous[i];
                if (boot) p += skier.Forward(i) * .18f;
                float length = Vector3.Distance(from, p);
                bool link = connected[i] && length < 3 && f.landing == 0;
                if (link && length < .18f) continue;
                if (!link && !boot) from = p;
                int count = link ? Mathf.CeilToInt(length / .34f) : 1;
                Vector3 across = Vector3.Cross(Vector3.up, link ? p - from : skier.Forward(i)).normalized;
                if (link && Vector3.Dot(across, edge[i*2+1].position - edge[i*2].position) < 0) across = -across;
                float pressure = i == 0 ? motor.LeftPressure : 1 - motor.LeftPressure;
                float spread = Mathf.Clamp01(f.skid + motor.Compression * .78f);
                float width = boot ? .068f : .061f + f.depth - .018f * Mathf.Abs(motor.Edge) + spread * .19f;
                float contrast = f.surface == Surface.Ice ? .23f : .47f + f.depth * 8;
                Color32 tint = new Color(boot ? 0 : 1, spread, 1, Mathf.Clamp01(contrast * (.68f + pressure * .45f + spread * .36f)));
                for (int n = boot ? 0 : 1; n <= count; n++)
                {
                    Vector3 center = Vector3.Lerp(from, p, (float)n / count);
                    Vector3 normal = field.Normal(center.x, center.z);
                    for (int j = 0; j < 2; j++)
                    {
                        Vector3 v = center + across * (j == 0 ? -width : width);
                        v.y = field.Height(v.x, v.z) + .009f;
                        int index = i * 2 + j;
                        buffer[cursor + j] = edge[index];
                        edge[index] = new Vertex { position = v, normal = normal, tint = tint, uv = new Vector2(j, n) };
                        buffer[cursor + j + 2] = edge[index];
                    }
                    if (n > 0 && (link || boot)) cursor = (cursor + 4) % buffer.Length;
                }
                previous[i] = p;
                connected[i] = !boot;
            }
            if (cursor < start)
            {
                mesh.SetVertexBufferData(buffer, start, start, buffer.Length - start);
                start = 0;
            }
            if (cursor > start) mesh.SetVertexBufferData(buffer, start, start, cursor - start);
        }
    }
}
