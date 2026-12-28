using System.Collections.Generic;
using UnityEngine;
using static Backcountry.Snowfield;

namespace Backcountry
{
    sealed class Mountain
    {
        readonly System.Random random = new(8713);
        public Snowfield Snow { get; }
        public GameObject Root { get; }
        readonly List<Vector4> trunks = new();
        readonly Color powder = new(.69f,.79f,.93f);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        public Mountain(Transform parent, Snowfield field, Material material)
        {
            Snow = field;
            Root = new GameObject(field.IsPractice ? "Practice" : "Juniper");
            Root.transform.SetParent(parent, false);
            if (!field.IsPractice) RangeMesh(parent, material);
            parent = Root.transform;
            for (int z = Start; z < End; z += 80)
            {
                var ground = new MeshBuilder();
                for (int j = z; j <= z + 80; j += Cell)
                for (int i = -HalfWidth; i <= HalfWidth; i += Cell)
                {
                    float rough = Roughness(i, j);
                    Color color = Color.Lerp(new Color(.87f,.93f,1), new Color(.62f,.76f,.94f), rough);
                    if (field.IsPractice)
                    {
                        var surface = field.SurfaceAt(i,j);
                        if (surface == Surface.Ice) color = new Color(.42f,.73f,.96f);
                        if (surface == Surface.Powder) color = new Color(.77f,.83f,.98f);
                        if (surface != Surface.Groomed) rough = 1;
                    }
                    float wind = Mathf.PerlinNoise(i*.086f+31, j*.17f);
                    color *= field.IsPractice ? .82f + wind * .29f : .93f + wind * .1f;
                    color.a = rough;
                    int n = ground.Point(new Vector3(i,Snow.Height(i,j),j), color);
                    const int row = HalfWidth * 2 / Cell + 1;
                    if (i > -HalfWidth && j > z) ground.Quad(n-row-1, n-1, n, n-row);
                }
                ground.Create($"Snow {z}", parent, material, false);
                var flags = new MeshBuilder();
                for (int side = -1; side <= 1; side += 2)
                {
                    if (!field.IsPractice) Forest(parent, material, z, side);
                    Marker(flags, z + 12, side);
                    Marker(flags, z + 52, side);
                    if (field.IsPractice)
                    {
                        Marker(flags, z + 32, side);
                        Marker(flags, z + 72, side);
                        // Ten-metre calibration marks give the open lanes a speed reference.
                        for (int j = z; j < z + 80; j += 10)
                        {
                            float x = Trail(j) + side * 6;
                            Vector3 Mark(float dx, float dz) => new(x + dx,Snow.Height(x + dx,j + dz) + .024f,j + dz);
                            flags.Face(Mark(-.6f,0),Mark(-.6f,.17f),Mark(.6f,.17f),Mark(.6f,0),new Color(.08f,.35f,.55f));
                        }
                    }
                }
                flags.Create($"Piste {z}",parent, material);
            }
        }

        public bool HitTree(Vector3 from, Vector3 to)
        {
            if (Mathf.Max(Mathf.Abs(from.x), Mathf.Abs(to.x)) < 9) return false;
            Vector2 start = new(from.x, from.z);
            Vector2 step = new(to.x - from.x, to.z - from.z);
            float length = step.sqrMagnitude;
            float min = Mathf.Min(from.z, to.z) - .64f, max = Mathf.Max(from.z, to.z) + .64f;
            foreach (var tree in trunks)
            {
                // Trunks are stored in 80 m chunks, unordered within each chunk.
                if (tree.z > max + 80) break;
                if (tree.z < min || tree.z > max) continue;
                Vector2 offset = new(tree.x - start.x, tree.z - start.y);
                float t = length > 0 ? Mathf.Clamp01(Vector2.Dot(offset, step) / length) : 0;
                if ((offset - step * t).sqrMagnitude < .4f && Mathf.Lerp(from.y,to.y,t) < tree.w)
                    return true;
            }
            return false;
        }

        void Forest(Transform parent, Material material, int z, int side)
        {
            var mesh = new MeshBuilder();
            for (int i = 0; i < 152; i++)
            {
                float along = z + Range(0,80);
                float offset = Range(18,226);
                float x = Trail(along) + side * offset;
                if (Mathf.Abs(x) < 10 || Mathf.PerlinNoise(x*.024f+40,along*.018f) < .32f) continue;
                Vector3 foot = new(x,Snow.Height(x,along),along);
                float h = Range(4,12);
                trunks.Add(new Vector4(foot.x, foot.y, foot.z, foot.y + h * .65f));
                Color pine = Color.Lerp(new Color(.008f,.043f,.048f),new Color(.025f,.13f,.115f),Range(0,1));
                mesh.Tube(foot - Vector3.up,foot + Vector3.up * h * .65f,.19f,.08f,new Color(.065f,.05f,.038f),5);
                int levels = offset < 66 ? 8 : 4;
                int sides = offset < 66 ? 11 : 6;
                for (int k = 0; k < levels; k++)
                {
                    float t = (float)k / levels;
                    float radius = h * (.205f - .147f*t) * Range(.84f,1.1f);
                    Vector3 basePoint = foot + Vector3.up * h * (.09f + .79f*t);
                    Vector3 tip = basePoint + Vector3.up * h * (.315f - .09f*t);
                    int top = mesh.Point(tip,powder);
                    for (int j = 0; j < sides; j++)
                    {
                        float angle = j * 2*Mathf.PI/sides + k*1.43f;
                        Vector3 branch = new Vector3(Mathf.Cos(angle),Range(-.32f,.16f),Mathf.Sin(angle))*radius*(j%2==0 ? 1.14f : .69f);
                        mesh.Point(basePoint + branch,pine);
                        mesh.Point(basePoint + branch*.94f + Vector3.up*h*Range(.022f,.046f),pine);
                        mesh.Point(basePoint + branch*.95f + Vector3.up*h*Range(.05f,.091f),powder);
                    }
                    for (int j = 0; j < sides; j++)
                    {
                        int a = top + 1 + j * 3, b = top + 1 + ((j + 1) % sides) * 3;
                        mesh.Quad(a,a+1,b+1,b);
                        mesh.Quad(a+1,a+2,b+2,b+1);
                        mesh.Triangle(a+2,top,b+2);
                    }
                }
            }
            mesh.Create($"Firs {side} / {z}",parent,material);
        }

        void Marker(MeshBuilder mesh, float z, int side)
        {
            float x = Trail(z) + 14.5f * side;
            Vector3 p = new(x,Snow.Height(x,z)-.2f,z);
            Vector3 up = Vector3.up, outwards = side * Vector3.right;
            Color orange = new(1,.138f,.012f);
            mesh.Tube(p,p+up*2.7f,.045f,.033f,orange,6);
            for (int i = 0; i < 3; i++)
            {
                Vector3 a = p + up*(1.08f + .53f*i), b = a + outwards*.48f;
                mesh.Face(a,a+up*.53f,b+up*.53f,b,i==1 ? Color.white : orange);
            }
        }

        // Two broken ridgelines around the valley with steeper, exposed rock faces.
        void RangeMesh(Transform parent, Material material)
        {
            const int slices = 640, rows = 62;
            for (int layer = 0; layer < 2; layer++)
            {
                var mesh = new MeshBuilder();
                for (int i = 0; i <= slices; i++)
                {
                    float angle = (i % slices) * 2*Mathf.PI/slices;
                    float x = Mathf.Sin(angle), z = Mathf.Cos(angle);
                    float peak = -5 + 500 * Mathf.PerlinNoise(17+x*5+layer*17,32+z*5)
                        + 130 * Mathf.Sin(angle*11+layer) + 43*Mathf.Sin(angle*29)
                        + 25 * Mathf.Sin(angle*57) + 10 * Mathf.Cos(angle*113);
                    for (int j = 0; j <= rows; j++)
                    {
                        float t = (float)j / rows;
                        float r = 240 + layer*1560 + t*(1740 + 170*Mathf.Cos(angle*8) + 48*Mathf.Sin(angle*20));
                        float a = x*8 + t*3.7f + layer*15, b = z*8 + t*4.4f;
                        float rock = Mathf.PerlinNoise(a,b)*320 + Mathf.PerlinNoise(a*4,b*4)*110
                            + Mathf.PerlinNoise(a*11,b*11)*47;
                        float height = -680 + t * (peak + 429 + layer*334) + rock * (.13f + .36f*t);
                        height += 65 * Mathf.Sin(t * 9 + angle * 11) * Mathf.Sin(t*Mathf.PI);
                        var point = new Vector3(x*r,height,640+z*(r+670));
                        float cover = Mathf.SmoothStep(0,1,(rock-204)/58 + t*.34f);
                        Color cliff = Color.Lerp(new Color(.028f,.057f,.09f),powder,cover);
                        Color tint = Color.Lerp(new Color(.024f,.091f,.132f),cliff,
                            Mathf.SmoothStep(0,1,(height+425)/270));
                        int n = mesh.Point(point,tint);
                        if (i > 0 && j > 0) mesh.Quad(n-rows-2,n-rows-1,n,n-1);
                    }
                }
                mesh.Create("Ridge " + layer,parent,material,false);
            }
        }
    }
}
