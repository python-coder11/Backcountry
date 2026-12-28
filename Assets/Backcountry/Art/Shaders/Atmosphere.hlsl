#ifndef BACKCOUNTRY_ATMOSPHERE_INCLUDED
#define BACKCOUNTRY_ATMOSPHERE_INCLUDED

// Shared alpine sky, sun, hemisphere bounce and aerial perspective utilities.
// Keeps skybox, snow terrain, conifers, rocks and props cohesively lit in HDR.

float BackcountryHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float BackcountryNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = BackcountryHash21(i);
    float b = BackcountryHash21(i + float2(1.0, 0.0));
    float c = BackcountryHash21(i + float2(0.0, 1.0));
    float d = BackcountryHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float BackcountryFbm(float2 p)
{
    float sum = 0.0;
    float amp = 0.5;
    float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
    for (int i = 0; i < 4; i++)
    {
        sum += amp * BackcountryNoise(p);
        p = mul(rot, p) * 2.04 + float2(17.1, 31.7);
        amp *= 0.5;
    }
    return sum;
}

half3 EvaluateAlpineHorizon(float3 viewDir, float3 sunDir)
{
    float sunCos = saturate(dot(viewDir, sunDir));
    half3 coolHorizon = half3(0.62, 0.76, 0.93);
    half3 warmHorizon = half3(0.96, 0.90, 0.82);
    return lerp(coolHorizon, warmHorizon, pow(sunCos, 3.0) * 0.42);
}

half3 EvaluateAlpineSky(float3 dir, float3 sunDir)
{
    float3 v = normalize(dir);
    float h = saturate(v.y);
    float sunCos = saturate(dot(v, sunDir));

    // Crisp high-altitude bluebird Rayleigh sky gradient
    half3 zenith = half3(0.038, 0.165, 0.48);
    half3 midSky = half3(0.17, 0.41, 0.78);
    half3 horizon = EvaluateAlpineHorizon(v, sunDir);

    half3 sky = lerp(horizon, midSky, pow(h, 0.38));
    sky = lerp(sky, zenith, smoothstep(0.14, 0.78, h));

    // Subtle below-horizon ground reflection bounce
    if (v.y < 0.0)
    {
        sky = lerp(horizon, half3(0.46, 0.56, 0.68), saturate(-v.y * 4.0));
    }

    // Layered high-altitude alpine cirrus & lenticular wisps
    if (v.y > 0.015)
    {
        float2 uv = v.xz / (h + 0.14);
        float2 warp = float2(BackcountryFbm(uv * 0.65 + 4.2), BackcountryFbm(uv * 0.65 + 11.8));
        float cloud = BackcountryFbm(uv * float2(0.85, 1.85) + warp * 0.85);
        float detail = BackcountryFbm(uv * float2(2.6, 4.4) - warp * 0.5);
        float density = smoothstep(0.54, 0.86, cloud * 0.74 + detail * 0.26);
        density *= smoothstep(0.015, 0.16, h) * (1.0 - smoothstep(0.75, 0.98, h) * 0.35);

        half3 cloudDark = lerp(half3(0.66, 0.75, 0.88), half3(0.90, 0.92, 0.96), smoothstep(0.45, 0.85, cloud));
        half3 cloudLit = half3(1.18, 1.12, 1.04);
        half3 cloudCol = lerp(cloudDark, cloudLit, 0.48 + 0.52 * pow(sunCos, 2.0));
        sky = lerp(sky, cloudCol, density * 0.58);
    }

    // Physically inspired Mie forward-scattering solar glow + crisp HDR sun disc
    float mieWide = pow(sunCos, 6.0) * 0.16;
    float mieTight = pow(sunCos, 48.0) * 0.55;
    float sunDisc = smoothstep(0.99935, 0.99975, dot(v, sunDir));
    sky += half3(1.0, 0.91, 0.76) * (mieWide + mieTight);
    sky += half3(4.5, 4.1, 3.4) * sunDisc;

    return sky;
}

half3 EvaluateAlpineAmbient(half3 normal)
{
    // Balanced cool sky zenith + luminous snow ground bounce (linear HDR values)
    half up = normal.y * 0.5 + 0.5;
    half3 groundBounce = half3(0.28, 0.35, 0.45);
    half3 skyFill = half3(0.28, 0.44, 0.72);
    half3 horizonFill = half3(0.38, 0.46, 0.58);
    half3 hemi = lerp(groundBounce, skyFill, up);
    half horizonBand = 1.0 - abs(normal.y);
    return lerp(hemi, horizonFill, horizonBand * 0.32);
}

half3 ApplyAlpineAtmosphere(half3 color, float3 worldPos, float3 sunDir)
{
    float3 toPoint = worldPos - _WorldSpaceCameraPos;
    float dist = length(toPoint);
    float3 viewDir = toPoint / max(dist, 1e-4);

    // Clear alpine air with subtle valley-elevation mist and crisp distant ridge separation
    float heightFactor = exp(-max(0.0, (worldPos.y + 420.0)) * 0.0022);
    float density = 0.000115 + 0.000115 * heightFactor;
    half fog = saturate(1.0 - exp(-dist * density));
    // Keep foreground (< 40m) crystal clear so nearby snow/trees stay crisp
    fog *= smoothstep(32.0, 165.0, dist);

    float sunCos = saturate(dot(viewDir, sunDir));
    half3 fogCool = half3(0.56, 0.71, 0.90);
    half3 fogWarm = half3(0.92, 0.88, 0.82);
    half3 fogCol = lerp(fogCool, fogWarm, pow(sunCos, 3.5) * 0.44);
    fogCol = lerp(fogCol, EvaluateAlpineHorizon(float3(viewDir.x, max(0.0, viewDir.y), viewDir.z), sunDir), saturate(dist / 4200.0) * 0.62);

    return lerp(color, fogCol, fog);
}

half GGXSpecular(half3 N, half3 V, half3 L, half roughness, half f0)
{
    half3 H = normalize(V + L);
    half NdotH = saturate(dot(N, H));
    half NdotV = max(0.001, saturate(dot(N, V)));
    half NdotL = saturate(dot(N, L));
    half VdotH = saturate(dot(V, H));

    half a = max(0.04, roughness * roughness);
    half a2 = a * a;
    half denom = NdotH * NdotH * (a2 - 1.0) + 1.0;
    half D = a2 / (3.14159265 * denom * denom + 1e-5);

    half k = (roughness + 1.0);
    k = (k * k) * 0.125;
    half G = (NdotV / (NdotV * (1.0 - k) + k)) * (NdotL / (NdotL * (1.0 - k) + k));
    half F = f0 + (1.0 - f0) * pow(1.0 - VdotH, 5.0);

    return (D * G * F) / (4.0 * NdotV * NdotL + 0.001);
}

#endif
