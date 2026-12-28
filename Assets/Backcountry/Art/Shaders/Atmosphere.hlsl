#ifndef BACKCOUNTRY_ATMOSPHERE_INCLUDED
#define BACKCOUNTRY_ATMOSPHERE_INCLUDED

// Clear Winter Morning alpine atmosphere & physically informed illumination for Backcountry v0.4.
// Features:
//  - Deep high-altitude sapphire sky gradient with drifting animated alpine clouds
//  - Blazing low morning sun disc, dual-lobe Mie aureole, subtle lens starburst & crepuscular shafts
//  - Physically informed hemisphere ambient + bright snow-bounce indirect fill on undersides
//  - Altitude-layered cold crisp air + golden sunlit valley mist & aerial perspective
//  - Runtime global scalar _BackcountryAtmosIntensity (controlled by Settings -> Atmospheric Effects)

float _BackcountryAtmosIntensity;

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
    half3 coolHorizon = half3(0.54, 0.72, 0.96);
    half3 warmHorizon = half3(1.30, 1.06, 0.78);
    return lerp(coolHorizon, warmHorizon, pow(sunCos, 2.2) * 0.66);
}

half3 EvaluateAlpineSky(float3 dir, float3 sunDir)
{
    float3 v = normalize(dir);
    float h = saturate(v.y);
    float sunCos = saturate(dot(v, sunDir));
    float atmos = _BackcountryAtmosIntensity > 0.001 ? _BackcountryAtmosIntensity : 1.0;

    // Crisp cold clear-winter-morning Rayleigh gradient (deep cobalt zenith -> crystalline azure -> luminous horizon)
    half3 zenith = half3(0.018, 0.098, 0.39);
    half3 midSky = half3(0.12, 0.34, 0.74);
    half3 horizon = EvaluateAlpineHorizon(v, sunDir);

    half3 sky = lerp(horizon, midSky, pow(h, 0.34));
    sky = lerp(sky, zenith, smoothstep(0.13, 0.72, h));

    if (v.y < 0.0)
        sky = lerp(horizon, half3(0.30, 0.42, 0.60), saturate(-v.y * 4.5));

    // Gently drifting high-altitude alpine cirrus & sunlit lenticular cloud banks (alive even when standing still!)
    if (v.y > 0.010)
    {
        float2 drift = float2(_Time.y * 0.0024, _Time.y * 0.0010);
        float2 uv = v.xz / (h + 0.15) + drift;
        float2 warp = float2(BackcountryFbm(uv * 0.52 + 3.1 + drift * 0.5),
                             BackcountryFbm(uv * 0.52 + 9.4 - drift * 0.3));
        float cloudMacro = BackcountryFbm(uv * float2(0.64, 1.28) + warp * 0.88);
        float cloudDetail = BackcountryFbm(uv * float2(2.2, 3.8) - warp * 0.52 + drift * 1.4);
        float density = smoothstep(0.49, 0.81, cloudMacro * 0.70 + cloudDetail * 0.30);
        density *= smoothstep(0.012, 0.13, h) * (1.0 - smoothstep(0.74, 0.98, h) * 0.45);

        // Silver-lined cloud rims catching the blazing low morning sun
        half silverLining = pow(sunCos, 5.0) * smoothstep(0.46, 0.68, cloudMacro) * (1.0 - density * 0.45);
        half3 cloudShade = lerp(half3(0.42, 0.53, 0.71), half3(0.88, 0.91, 0.96), smoothstep(0.44, 0.82, cloudMacro));
        half3 cloudSun = half3(1.65, 1.44, 1.18);
        half3 cloudCol = lerp(cloudShade, cloudSun, 0.36 + 0.64 * pow(sunCos, 2.0)) + half3(0.95, 0.80, 0.58) * silverLining;
        sky = lerp(sky, cloudCol, density * 0.70 * saturate(0.45 + 0.55 * atmos));
    }

    // Blazing clear winter morning sun + luminous atmospheric Mie halo + delicate crepuscular rays
    float mieBroad = pow(sunCos, 4.2) * 0.36 * atmos;
    float mieMid = pow(sunCos, 22.0) * 0.90 * atmos;
    float mieCore = pow(sunCos, 165.0) * 2.55;
    float sunDisc = smoothstep(0.99918, 0.99968, dot(v, sunDir));

    float3 sunRight = normalize(cross(float3(0, 1, 0), sunDir));
    float3 sunUp = cross(sunDir, sunRight);
    float2 sunPlane = float2(dot(v, sunRight), dot(v, sunUp));
    float rayAng = atan2(sunPlane.y, sunPlane.x);
    float rays = (pow(abs(cos(rayAng * 6.0)), 14.0) * 0.55 + pow(abs(cos(rayAng * 12.0 + 0.4)), 24.0) * 0.25)
               * pow(sunCos, 48.0) * atmos;

    sky += half3(1.02, 0.88, 0.66) * (mieBroad + mieMid + rays);
    sky += half3(1.45, 1.30, 1.08) * mieCore;
    sky += half3(9.0, 8.0, 6.2) * sunDisc;

    return sky;
}

half3 EvaluateAlpineAmbient(half3 normal)
{
    // Physically informed winter indirect illumination:
    //  - Upward faces receive cold crisp cobalt sky light (for authentic blue alpine snow shadows)
    //  - Downward faces (tree undersides, cliff overhangs, skier gear) receive bright reflected snow bounce!
    half up = saturate(normal.y);
    half down = saturate(-normal.y);
    half side = 1.0 - abs(normal.y);

    half3 skyFill = half3(0.19, 0.36, 0.70);       // Cold blue winter sky dome
    half3 horizonFill = half3(0.32, 0.43, 0.60);   // Luminous alpine horizon bounce
    half3 snowBounce = half3(0.34, 0.42, 0.54);    // Strong upward light bounced off sunlit snowpack!
    return skyFill * up + horizonFill * (side * 0.68) + snowBounce * (down * 0.88) + half3(0.05, 0.08, 0.13);
}

half3 ApplyAlpineAtmosphere(half3 color, float3 worldPos, float3 sunDir)
{
    float3 toPoint = worldPos - _WorldSpaceCameraPos;
    float dist = length(toPoint);
    float3 viewDir = toPoint / max(dist, 1e-4);
    float atmos = _BackcountryAtmosIntensity > 0.001 ? _BackcountryAtmosIntensity : 1.0;

    // Altitude-layered winter morning mist: dense luminous golden-blue mist settles in the glacial valley
    // while upper ridges & foreground snow stay razor-crisp!
    float valleyMist = exp(-max(0.0, (worldPos.y + 420.0)) * 0.0026);
    float density = (0.000084 + 0.000165 * valleyMist) * (0.45 + 0.55 * atmos);
    half fog = saturate(1.0 - exp(-dist * density));
    fog *= smoothstep(42.0, 210.0, dist);

    float sunCos = saturate(dot(viewDir, sunDir));
    half3 fogCool = half3(0.45, 0.64, 0.90);
    half3 fogWarm = half3(1.32, 1.08, 0.78);
    half3 fogCol = lerp(fogCool, fogWarm, pow(sunCos, 2.6) * 0.72);
    fogCol = lerp(fogCol, EvaluateAlpineHorizon(float3(viewDir.x, max(0.0, viewDir.y), viewDir.z), sunDir),
                  saturate(dist / 6200.0) * 0.56);

    half3 result = lerp(color, fogCol, fog);

    // Subtle volumetric sun-shaft / crepuscular aerial scatter streaming across distant ridges & forested slopes
    if (atmos > 0.25 && dist > 35.0)
    {
        float shaftNoise = BackcountryNoise(float2(atan2(viewDir.x, viewDir.z) * 14.0, viewDir.y * 8.0 + _Time.y * 0.03));
        float shaftMask = pow(sunCos, 6.0) * (0.65 + 0.35 * shaftNoise) * smoothstep(35.0, 520.0, dist) * (0.35 + 0.65 * valleyMist);
        result += half3(0.42, 0.34, 0.22) * shaftMask * 0.42 * atmos;
    }

    return result;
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
