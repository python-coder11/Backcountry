using UnityEngine;

namespace Backcountry
{
    public sealed class Snowfield : ISnow
    {
        public const int HalfWidth = 240, Start = -80, Finish = 1280, End = 1440, Cell = 2;
        readonly float[,] heights = new float[HalfWidth * 2 / Cell + 1, (End - Start) / Cell + 1];

        public static float Trail(float z) => 13 * Mathf.Sin(z * .011f) + 5 * Mathf.Sin(z * .027f);
        public static float Roughness(float x, float z) =>
            Mathf.SmoothStep(0, 1, (Mathf.Abs(x - Trail(z)) - 15) / 16);

        public bool IsPractice { get; }
        public Surface SurfaceAt(float x, float z) => IsPractice ? Practice.SurfaceAt(z) :
            Roughness(x, z) > .5f ? Surface.Powder : Surface.Groomed;

        public Snowfield(bool practice = false)
        {
            IsPractice = practice;
            for (int i = 0; i < heights.GetLength(0); i++)
            for (int j = 0; j < heights.GetLength(1); j++)
            {
                float x = Cell * i - HalfWidth, z = Cell * j + Start;
                if (practice)
                {
                    heights[i,j] = Practice.Height(x, z);
                    continue;
                }
                float bank = Mathf.Max(0, Mathf.Abs(x - Trail(z)) - 18);
                float rolls = 2.4f * Mathf.Sin(z * .045f) - 5 * Mathf.Sin(z * .014f);
                float bumps = Mathf.PerlinNoise(x * .082f + 90, z * .074f) * .85f;
                float hills = Mathf.PerlinNoise(x * .016f + 40, z * .013f);
                heights[i,j] = -.37f * z + rolls + .38f * Mathf.Sin(x * .13f + z * .059f)
                    + bank * (.07f + .32f * hills) + Roughness(x, z) * (bumps + hills * 3);
            }
        }

        // Match the rendered cell's diagonal exactly, including on the ungroomed banks.
        public float Height(float x, float z)
        {
            float u = Mathf.Clamp((x + HalfWidth) / Cell, 0, heights.GetLength(0) - 1);
            float v = Mathf.Clamp((z - Start) / Cell, 0, heights.GetLength(1) - 1);
            int i = Mathf.Min((int)u, heights.GetLength(0) - 2);
            int j = Mathf.Min((int)v, heights.GetLength(1) - 2);
            u -= i;
            v -= j;
            float b = heights[i+1,j], c = heights[i,j+1];
            return u + v <= 1
                ? heights[i,j] * (1 - u - v) + b * u + c * v
                : heights[i+1,j+1] * (u + v - 1) + b * (1 - v) + c * (1 - u);
        }
    }
}
