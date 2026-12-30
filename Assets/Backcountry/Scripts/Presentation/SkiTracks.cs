using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // A bounded ring of independent segments so jumps never bridge gaps in the snow.
    // Tracks each ski's real world edge position & width with soft recessed snow shading.
    sealed class SkiTracks
    {
        const int Capacity = 520;
        const int Rows = 8;
        const int VertexCount = Capacity * 4 + 4 * Rows * 3;
        public GameObject Root { get; }
        readonly Mesh mesh;
        readonly Vector3[] vertices = new Vector3[VertexCount];
        readonly Vector3[] normals = new Vector3[VertexCount];
        readonly Vector2[] uvs = new Vector2[VertexCount];
        readonly Color32[] colors = new Color32[VertexCount];
        readonly Vector3[] lastEdges = new Vector3[4];
        Vector3 lastPosition;
        int cursor;
        readonly bool[] connected = new bool[2];
        TraversalMode lastMode;
        bool hadWake;

        public SkiTracks(Transform parent, Material material)
        {
            var obj = Root = new GameObject("Tracks", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var triangles = new int[Capacity * 6 + 4 * (Rows - 1) * 12];
            for (int i = 0; i < vertices.Length; i++)
            {
                colors[i] = new Color32(255, 255, 255, 210);
                normals[i] = Vector3.up;
                int vInQuad = i % 4;
                uvs[i] = new Vector2((vInQuad & 1) == 0 ? 0f : 1f, vInQuad < 2 ? 0f : 1f);
            }
            for (int i = 0, j = 0; i < Capacity * 4; i += 4)
            {
                triangles[j++] = i;
                triangles[j++] = i + 2;
                triangles[j++] = i + 1;
                triangles[j++] = i + 1;
                triangles[j++] = i + 2;
                triangles[j++] = i + 3;
            }
            int k = Capacity * 6;
            for (int strip = 0; strip < 4; strip++)
            for (int row = 0; row < Rows - 1; row++)
            for (int lane = 0; lane < 2; lane++)
            {
                int a = Capacity * 4 + (strip * Rows + row) * 3 + lane;
                triangles[k++] = a;
                triangles[k++] = a + 3;
                triangles[k++] = a + 1;
                triangles[k++] = a + 1;
                triangles[k++] = a + 3;
                triangles[k++] = a + 4;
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
            connected[0] = connected[1] = hadWake = false;
            cursor = 0;
            System.Array.Clear(vertices, 0, vertices.Length);
            System.Array.Clear(colors, 0, colors.Length);
            mesh.vertices = vertices;
            mesh.colors32 = colors;
        }

        void SetPoint(int index, Vector3 point, ISnow field, Vector3 normal, Color32 color, float rise = 0f)
        {
            point.y = field.Height(point.x, point.z) + .008f + rise;
            vertices[index] = point;
            normals[index] = normal;
            colors[index] = color;
        }

        // Four tapered ridges of displaced snow, two around each leading shovel.
        void Wake(int ski, in SkiContact c, ISnow field, float along, float speed)
        {
            float amount = speed * (.55f + .65f * c.Pressure);
            for (int row = 0; row < Rows; row++)
            {
                float t = row / (Rows - 1f);
                Vector3 center = c.Point + c.Forward * (along * t * .98f);
                float noise = Mathf.PerlinNoise(center.x * 3f, center.z * 3f);
                float crest = Mathf.Sin(t * Mathf.PI) * (.5f + t + noise * .55f);
                float width = (.085f + .12f * c.Powder) * (1.2f - .7f * t) * (.76f + .5f * noise);
                float rise = (.033f + .085f * c.Powder) * crest * amount * (.6f + .8f * noise);
                int first = Capacity * 4 + (ski * 2 * Rows + row) * 3;
                Color32 clear = new Color32(128, 255, 255, 0);
                Color32 peak = new Color32(128, 255, 255, (byte)(250 * Mathf.Clamp01(crest * amount * 1.6f)));
                SetPoint(first, center, field, c.Up, new Color32(128, 0, 255, (byte)(peak.a * .82f)));
                for (int side = 0; side < 2; side++)
                {
                    Vector3 outDir = c.Right * (side == 0 ? -1f : 1f);
                    int a = first + side * Rows * 3;
                    if (side == 1)
                    {
                        vertices[a] = vertices[first];
                        normals[a] = c.Up;
                        colors[a] = colors[first];
                    }
                    SetPoint(a + 1, center + outDir * (.050f + width * .32f), field, c.Up, peak, rise);
                    SetPoint(a + 2, center + outDir * (.065f + width), field, c.Up + outDir * .65f, clear);
                }
            }
        }

        public void Trace(in SkierPoseState motor, SkiContact[] contacts, ISnow field, int bootStrike)
        {
            bool walking = motor.Mode == TraversalMode.OnFoot;
            bool snow = motor.Grounded && motor.Surface != Surface.Rock;
            Vector3 p = motor.Position;
            float distanceSq = (p - lastPosition).sqrMagnitude;
            if (!snow || walking || lastMode != motor.Mode || distanceSq > 16f)
                connected[0] = connected[1] = false;
            lastMode = motor.Mode;
            bool sample = distanceSq >= .025f || !(connected[0] || connected[1]);
            float speed = Mathf.InverseLerp(.15f, motor.Mode == TraversalMode.SkiTouring ? 7f : 5f, motor.Speed);
            bool wake = snow && !walking && speed > 0f;
            if (hadWake && !wake) System.Array.Clear(vertices, Capacity * 4, VertexCount - Capacity * 4);
            bool dirty = hadWake || wake;
            hadWake = wake;
            float slip = Mathf.Clamp01(Mathf.Abs(motor.Slip) / 3.8f);
            for (int i = 0; snow && i < 2; i++)
            {
                ref readonly var c = ref contacts[i];
                if (c.Surface == Surface.Rock)
                {
                    connected[i] = false;
                    System.Array.Clear(vertices, Capacity * 4 + i * Rows * 6, Rows * 6);
                    continue;
                }
                int a = cursor * 4;
                if (walking)
                {
                    if (i != bootStrike) continue;
                    Color32 boot = new Color32(0, 255, 255, (byte)(c.Surface == Surface.Powder ? 245 : c.Surface == Surface.Ice ? 65 : 170));
                    for (int j = 0; j < 4; j++)
                        SetPoint(a + j, c.Point + c.Right * ((j & 1) == 0 ? -.098f : .098f)
                            + c.Forward * (j < 2 ? -.18f : .23f), field, c.Up, boot);
                }
                else
                {
                    if (wake) Wake(i, c, field, Vector3.Dot(motor.Velocity, c.Forward) < 0f ? -1f : 1f, speed);
                    if (!sample && connected[i]) continue;
                    float width = .079f + .052f * c.Powder + .118f * slip;
                    float strength = c.Surface == Surface.Ice ? .42f : 1f + .34f * c.Powder;
                    byte alpha = (byte)Mathf.Min(250f, (96 + 108 * c.Pressure + 60 * slip) * strength);
                    var col = new Color32(255, (byte)(255 * c.Powder), 255, alpha);
                    // Cross-sections follow travel even in a sideways skid.
                    Vector3 right = Vector3.Cross(c.Up, motor.Velocity).normalized;
                    if (right.sqrMagnitude < .5f) right = c.Right;
                    if (connected[i] && Vector3.Dot(right, lastEdges[i * 2 + 1] - lastEdges[i * 2]) < 0f) right = -right;
                    for (int j = 0; j < 2; j++)
                    {
                        int e = i * 2 + j;
                        SetPoint(a + 2 + j, c.Point + right * (j == 0 ? -width : width), field, c.Up, col);
                        vertices[a + j] = connected[i] ? lastEdges[e] : vertices[a + 2 + j];
                        normals[a + j] = c.Up;
                        colors[a + j] = col;
                        lastEdges[e] = vertices[a + 2 + j];
                    }
                    connected[i] = true;
                }
                lastPosition = p;
                cursor = (cursor + 1) % Capacity;
                dirty = true;
            }
            if (!dirty) return;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.bounds = new Bounds(p, new Vector3(180f, 120f, 180f));
        }
    }
}
