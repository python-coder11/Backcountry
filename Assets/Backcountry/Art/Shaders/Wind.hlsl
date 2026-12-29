#ifndef BACKCOUNTRY_WIND
#define BACKCOUNTRY_WIND
float4 _AlpineWind; // Horizontal wind (m/s), integrated cloud offset
float4 _SkierBrush;
float3 Sway(float3 world, float weight)
{
    float phase = _Time.y * 1.15 - world.x * .17 - world.z * .13;
    float gust = .36 + sin(phase) * .54 + .22 * sin(phase * 2.3 + world.y * .35);
    world.xz += _AlpineWind.xy * (gust * weight * .24);
    // Only flexible branch tips within reach deflect. Both shadow and color passes use this position.
    float3 d = world - _SkierBrush.xyz;
    float bend = saturate(1.0 - dot(d, d) * .64);
    world += (d + float3(0, .38, 0)) * (bend * weight * _SkierBrush.w);
    return world;
}
#endif
