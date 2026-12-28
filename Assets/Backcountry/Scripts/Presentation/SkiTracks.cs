using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // A bounded ring of independent segments so jumps never bridge gaps in the snow.
    sealed class SkiTracks
    {
        const int Capacity = 200;
        readonly Mesh mesh;
        readonly Vector3[] vertices = new Vector3[Capacity * 8];
        readonly Vector3[] lastEdges = new Vector3[4];
        Vector3 lastPosition;
        int cursor;
        bool connected;

        public SkiTracks(Transform parent, Material material)
        {
            var obj = new GameObject("Tracks", typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(parent,false);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var normals = new Vector3[vertices.Length];
            var colors = new Color32[vertices.Length];
            var triangles = new int[Capacity * 12];
            for (int i = 0; i < vertices.Length; i++)
            {
                colors[i] = new Color(.52f,.66f,.82f);
                normals[i] = Vector3.up;
            }
            for (int i = 0, j = 0; i < vertices.Length; i += 4)
            {
                triangles[j++] = i;
                triangles[j++] = i+2;
                triangles[j++] = i+1;
                triangles[j++] = i+1;
                triangles[j++] = i+2;
                triangles[j++] = i+3;
            }
            mesh = new Mesh { name = "Tracks" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Clear()
        {
            connected = false;
            cursor = 0;
            System.Array.Clear(vertices,0,vertices.Length);
            mesh.vertices = vertices;
        }

        public void Trace(Vector3 p, Quaternion rotation, SkiMotor motor, ISnow field)
        {
            if (!motor.Grounded)
            {
                connected = false;
                return;
            }
            if (connected && (p-lastPosition).sqrMagnitude < .09f) return;
            Vector3 axis = rotation * Vector3.right;
            for (int i = 0; i < 4; i++)
            {
                float width = Mathf.Lerp(.051f,.166f,Mathf.Abs(motor.Slip)/4);
                float offset = (i < 2 ? -.19f : .19f) + (i%2 == 0 ? -width : width);
                Vector3 edge = p + axis * offset;
                edge.y = field.Height(edge.x,edge.z) + .014f;
                int index = cursor * 8 + i/2 * 4 + i%2;
                vertices[index] = connected ? lastEdges[i] : edge;
                vertices[index+2] = edge;
                lastEdges[i] = edge;
            }
            connected = true;
            lastPosition = p;
            cursor = (cursor + 1) % Capacity;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }
    }
}
