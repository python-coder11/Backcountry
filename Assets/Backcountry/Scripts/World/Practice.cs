using UnityEngine;
using static UnityEngine.Mathf;

namespace Backcountry
{
    public static class Practice
    {
        public static readonly (string name, int z)[] Starts = {
            ("Gentle", 0), ("Moderate", 180), ("Powder", 340), ("Ice", 500),
            ("Steep", 680), ("Rollers", 800), ("Moguls", 900), ("Banks", 1000), ("Jumps", 1160)
        };

        public static Surface SurfaceAt(float z) => z < 340 || z >= 660 ? Surface.Groomed :
            z < 500 ? Surface.Powder : Surface.Ice;

        // Integrated linear grade change over 40 m, continuous in height and slope.
        static float Ramp(float z, float center)
        {
            float d = Max(0, z - center + 20);
            return d < 40 ? d * d / 80 : d - 20;
        }

        static float Window(float z, float start, float end) =>
            SmoothStep(0, 1, (z - start) / 14) * SmoothStep(0, 1, (end - z) / 14);

        static float Jump(float z, float lip) => 2.6f * SmoothStep(0, 1, (z - lip + 10) / 10)
            * SmoothStep(0, 1, (lip + 12 - z) / 12);

        public static float Height(float x, float z)
        {
            float y = -.14f * z - .22f * Ramp(z, 160) - .30f * Ramp(z, 660)
                + .34f * Ramp(z, 780) + .29f * Ramp(z, 1280);
            float lane = x - Snowfield.Trail(z);
            float width = SmoothStep(0, 1, (22 - Abs(lane)) / 10);
            float rolls = Window(z, 808, 900) * 1.25f * Sin((z - 808) * .165f);
            float moguls = Window(z, 912, 1000) * .26f * Cos(lane * .72f) * Cos(z * .56f);
            float banks = Window(z, 1010, 1160) * (.011f * lane * lane + .21f * lane * Sin((z - 1010) * .068f));
            float shoulder = Max(0, Abs(x) - 56);
            y += .003f * shoulder * shoulder;
            return y + width * (rolls + moguls + banks + Jump(z, 1210) + Jump(z, 1258));
        }
    }
}
