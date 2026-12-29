using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // Build in local coordinates. Reveal a single renderer per static chunk or moving body part.
    sealed class MeshBuilder
    {
        readonly List<Vector3> points = new();
        readonly List<Color32> colors = new();
        readonly List<int> indices = new();
        public int Count => points.Count;

        public int Point(Vector3 p, Color tint)
        {
            colors.Add(tint);
            points.Add(p);
            return Count - 1;
        }

        public void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        public void Quad(int a, int b, int c, int d)
        {
            Triangle(a, b, d);
            Triangle(d, b, c);
        }

        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
        {
            Quad(Point(a,tint), Point(b,tint), Point(c,tint), Point(d,tint));
        }

        public void Tube(Vector3 a, Vector3 b, float start, float end, Color tint,
            int sides = 8, float depth = 1)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.z) > .95f ? Vector3.left : Vector3.forward).normalized;
            Vector3 z = Vector3.Cross(x, axis) * depth;
            int first = Count;
            for (int i = 0; i < sides; i++)
            {
                float angle = (i + .5f) * 2 * Mathf.PI / sides;
                Vector3 spoke = x * Mathf.Cos(angle) + z * Mathf.Sin(angle);
                Point(a + spoke * start, tint);
                Point(b + spoke * end, tint);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = first + i * 2, k = first + (i + 1) % sides * 2;
                Quad(j, j + 1, k + 1, k);
                if (i > 0 && i < sides - 1)
                {
                    Triangle(first, j, k);
                    Triangle(first + 1, k + 1, j + 1);
                }
            }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        public Transform Create(string name, Transform parent, Material material, bool shadows = true)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = Build(name);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!shadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            return obj.transform;
        }
    }
}
