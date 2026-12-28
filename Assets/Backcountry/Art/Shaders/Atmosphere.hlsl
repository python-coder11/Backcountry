#ifndef BACKCOUNTRY_ATMOSPHERE_INCLUDED
#define BACKCOUNTRY_ATMOSPHERE_INCLUDED

// High-contrast alpine morning/late-afternoon lighting & atmospheric scattering
// tuned for ACES Filmic HDR tonemapping, blazing low alpine sun-in-frame, rich cobalt
// snow shadows, and photographic aerial perspective across real-DEM mountain ranges.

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
    half3 coolHorizon = half3(0.56, 0.72, 0.94);
    half3 warmHorizon = half3(1.22, 1.04, 0.82);
    return lerp(coolHorizon, warmHorizon, pow(sunCos, 2.4) * 0.62);
}

half3 EvaluateAlpineSky(float3 dir, float3 sunDir)
{
    float3 v = normalize(dir);
    float h = saturate(v.y);
    float sunCos = saturate(dot(v, sunDir));

    // Deep crisp high-altitude bluebird Rayleigh gradient (like Steep & RDR2 mountain skies!)
    half3 zenith = half3(0.024, 0.112, 0.41);
    half3 midSky = half3(0.14, 0.36, 0.74);
    half3 horizon = EvaluateAlpineHorizon(v, sunDir);

    half3 sky = lerp(horizon, midSky, pow(h, 0.36));
    sky = lerp(sky, zenith, smoothstep(0.14, 0.74, h));

    if (v.y < 0.0)
        sky = lerp(horizon, half3(0.32, 0.44, 0.62), saturate(-v.y * 4.5));

    // Sculpted alpine clouds (soft bright cumulus banks & high wispy cirrus!)
    if (v.y > 0.012)
    {
        float2 uv = v.xz / (h + 0.16);
        float2 warp = float2(BackcountryFbm(uv * 0.55 + 3.1), BackcountryFbm(uv * 0.55 + 9.4));
        float cloudMacro = BackcountryFbm(uv * float2(0.68, 1.35) + warp * 0.90);
        float cloudDetail = BackcountryFbm(uv * float2(2.1, 3.6) - warp * 0.55);
        float density = smoothstep(0.50, 0.82, cloudMacro * 0.72 + cloudDetail * 0.28);
        density *= smoothstep(0.015, 0.14, h) * (1.0 - smoothstep(0.72, 0.98, h) * 0.45);

        half3 cloudShade = lerp(half3(0.44, 0.54, 0.70), half3(0.86, 0.89, 0.95), smoothstep(0.44, 0.82, cloudMacro));
        half3 cloudSun = half3(1.55, 1.38, 1.18);
        half3 cloudCol = lerp(cloudShade, cloudSun, 0.38 + 0.62 * pow(sunCos, 2.2));
        sky = lerp(sky, cloudCol, density * 0.68);
    }

    // Blazing low alpine sun with luminous atmospheric Mie halo & crisp subtle starburst rays!
    float mieBroad = pow(sunCos, 4.5) * 0.34;
    float mieMid = pow(sunCos, 24.0) * 0.85;
    float mieCore = pow(sunCos, 160.0) * 2.40;
    float sunDisc = smoothstep(0.99915, 0.99965, dot(v, sunDir));

    // Subtle photographic lens starburst around the blazing sun
    float3 sunRight = normalize(cross(float3(0, 1, 0), sunDir));
    float3 sunUp = cross(sunDir, sunRight);
    float2 sunPlane = float2(dot(v, sunRight), dot(v, sunUp));
    float rayAng = atan2(sunPlane.y, sunPlane.x);
    float rays = pow(abs(cos(rayAng * 6.0)), 14.0) * pow(sunCos, 64.0) * 0.65;

    sky += half3(1.0, 0.88, 0.68) * (mieBroad + mieMid + rays);
    sky += half3(1.4, 1.28, 1.08) * mieCore;
    sky += half3(8.5, 7.6, 6.0) * sunDisc;

    return sky;
}

half3 EvaluateAlpineAmbient(half3 normal)
{
    // Rich luminous cobalt-blue shadow fill (classic alpine contrast against warm golden sun!)
    half up = normal.y * 0.5 + 0.5;
    half3 groundBounce = half3(0.18, 0.26, 0.42);
    half3 skyFill = half3(0.20, 0.36, 0.68);
    half3 horizonFill = half3(0.28, 0.38, 0.54);
    half3 hemi = lerp(groundBounce, skyFill, up);
    half horizonBand = 1.0 - abs(normal.y);
    return lerp(hemi, horizonFill, horizonBand * 0.28);
}

half3 ApplyAlpineAtmosphere(half3 color, float3 worldPos, float3 sunDir)
{
    float3 toPoint = worldPos - _WorldSpaceCameraPos;
    float dist = length(toPoint);
    float3 viewDir = toPoint / max(dist, 1e-4);

    // Elevation-aware valley mist + crisp mountain-layer separation across 12 km real DEM peaks
    float valleyMist = exp(-max(0.0, (worldPos.y + 460.0)) * 0.0024);
    float density = 0.000088 + 0.000145 * valleyMist;
    half fog = saturate(1.0 - exp(-dist * density));
    fog *= smoothstep(45.0, 220.0, dist);

    float sunCos = saturate(dot(viewDir, sunDir));
    half3 fogCool = half3(0.46, 0.64, 0.88);
    half3 fogWarm = half3(1.25, 1.06, 0.80); // Golden forward-scattered alpine sun mist!
    half3 fogCol = lerp(fogCool, fogWarm, pow(sunCos, 2.8) * 0.68);
    fogCol = lerp(fogCol, EvaluateAlpineHorizon(float3(viewDir.x, max(0.0, viewDir.y), viewDir.z), sunDir), saturate(dist / 6500.0) * 0.55);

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
