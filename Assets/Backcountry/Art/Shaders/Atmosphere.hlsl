#ifndef BACKCOUNTRY_ATMOSPHERE_INCLUDED
#define BACKCOUNTRY_ATMOSPHERE_INCLUDED

// =============================================================================
// Backcountry Q5 — Physically Informed Clear Cold Alpine Morning Atmosphere
// Shared lighting, sky, cloud, indirect snow-bounce, and analytical height-fog
// module across skybox, terrain, distant Teton DEM, conifers, rocks, tracks,
// spray, architecture, and first-person equipment.
// =============================================================================

float  _BackcountryAtmosIntensity;
float  _BackcountryShaderTier;      // 0 = Performance, 1 = Balanced/Adaptive, 2 = High/Ultra
float2 _BackcountryShadowFade;      // x = fadeStart, y = fadeRange

// Modular weather / lighting-condition uniforms (zero-safe defaults -> Clear Cold Alpine Morning)
float4 _AlpineSunTint;              // xyz = HDR directional sun radiance, w = cloud coverage (0..1)
float4 _AlpineSkyZenith;            // xyz = zenith radiance, w = valley mist density scale
float4 _AlpineSkyMid;               // xyz = mid-sky cerulean radiance, w = rayleigh haze scale
float4 _AlpineHorizonCool;          // xyz = anti-solar crisp horizon, w = valley mist reference Y
float4 _AlpineHorizonWarm;          // xyz = solar-side horizon glow, w = valley mist height scale
float4 _AlpineWindParams;           // xy = world XZ wind dir, z = wind speed, w = local gust
float2 _AlpineCloudOffset;

float3 BendConifer(float3 world, float flex)
{
    float3 root = TransformObjectToWorld(float3(0,0,0));
    float3 delta = root - _WorldSpaceCameraPos;
    float fade = 1.0 - smoothstep(8100.0, 21025.0, dot(delta, delta));
    if (fade <= 0.0) return world;
    float height = max(0.0, world.y - root.y);
    float phase = _Time.y * 2.1 - dot(root.xz, float2(.17,.11));
    float sway = .68 + .32 * sin(phase);
    float bend = .00031 * height * height + flex * (.43 + .32 * sin(phase * 2.3 + height));
    world.xz += _AlpineWindParams.xy * min(_AlpineWindParams.z, 11.0) * bend * sway * fade;
    return world;
}

// Calibrated 5500K high-altitude clear winter morning sun (preserves full snow highlight relief under AgX!)
half3 GetAlpineSunColor()
{
    return _AlpineSunTint.x > 0.01 ? half3(_AlpineSunTint.xyz) : half3(2.26, 2.10, 1.86);
}

#define AlpineSun (GetAlpineSunColor())

half AlpineOvercast() { return smoothstep(.48, .96, _AlpineSunTint.w); }

half3 GetZenithColor()      { return _AlpineSkyZenith.z   > 0.01 ? half3(_AlpineSkyZenith.xyz)   : half3(0.020, 0.085, 0.335); }
half3 GetMidSkyColor()      { return _AlpineSkyMid.z      > 0.01 ? half3(_AlpineSkyMid.xyz)      : half3(0.068, 0.238, 0.600); }
half3 GetHorizonCoolColor() { return _AlpineHorizonCool.z > 0.01 ? half3(_AlpineHorizonCool.xyz) : half3(0.365, 0.555, 0.805); }
half3 GetHorizonWarmColor() { return _AlpineHorizonWarm.x > 0.01 ? half3(_AlpineHorizonWarm.xyz) : half3(0.840, 0.745, 0.615); }

// Fast Interleaved Gradient Noise (IGN) screen-space LOD cross-fade for GPU-instanced trees & rocks.
void BackcountryLodDither(float2 pixelPos, half fade)
{
    if (fade >= 0.995 || abs(fade) < 0.001) return;
    half thresh = frac(52.9829189 * frac(dot(floor(pixelPos), float2(0.06711056, 0.00583715))));
    if (fade > 0.0)
        clip(fade - thresh);
    else
        clip(thresh - (-fade));
}

half BackcountryShadowFadeMask(float dist)
{
    float start = _BackcountryShadowFade.x > 1.0 ? _BackcountryShadowFade.x : 115.0;
    float range = _BackcountryShadowFade.y > 1.0 ? _BackcountryShadowFade.y : 95.0;
    half t = saturate((dist - start) / range);
    return t * t * (3.0 - 2.0 * t);
}

#if defined(UNIVERSAL_LIGHTING_INCLUDED)
half AlpineShadow(float3 world, float dist, half distantShade)
{
    half fade = BackcountryShadowFadeMask(dist);
    // Skip cascade selection and filtering only after the dynamic contribution is zero.
    UNITY_BRANCH
    if (fade == 1.0) return distantShade;
    return lerp(GetMainLight(TransformWorldToShadowCoord(world)).shadowAttenuation, distantShade, fade);
}
#endif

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

float BackcountryFbm2(float2 p)
{
    float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
    float n0 = BackcountryNoise(p);
    float n1 = BackcountryNoise(mul(rot, p) * 2.04 + float2(17.1, 31.7));
    return n0 * 0.667 + n1 * 0.333;
}

// Folded beds intersect steep runoff channels. Both rock meshes and terrain use the
// same world coordinates so the large formations continue across their seams.
float4 AlpineCliffField(float3 world, float dist)
{
    float2 slope = float2(world.x - world.z * .61, world.z + world.x * .47);
    float bed = world.y + dot(slope, float2(.11, -.18));
    float fold = BackcountryFbm2(slope * .0053 + bed * .0026) - .5;
    float2 wall = float2(slope.x + bed * .16, slope.y - bed * .21);
    wall += fold * float2(118, -83);
    float gully = BackcountryFbm2(wall * .018 + bed * .003);
    float seam = BackcountryFbm2(float2(slope.y * .028 + fold, bed * .068 + gully * 1.8));
    float2 fault = float2(slope.x + .42 * slope.y, bed - .32 * slope.y);
    float block = BackcountryFbm2(fault * float2(.072,.134) + float2(seam, gully));
    float crack = abs(BackcountryFbm2(float2(slope.y + bed * .51, bed + slope.x * .21) * .18 + block) - .5);
    float chips = BackcountryNoise(wall * .43 + bed * .29 + block);
    float detail = (chips - .5) * (1.0 - smoothstep(620.0, 2400.0, dist));
    float ridge = 1.0 - abs(gully * 2.0 - 1.0);
    float relief = ridge * 4.8 + seam * 3.7 + block * 3.4 + detail * .57 + crack * 2.6;
    float shelter = (gully - .5) * 1.35 + (seam - .5) * .87 + (block - .5) * .64 + detail * .24;
    // Intersect dipping beds with cross joints. Their recesses occlude skylight
    // as well as direct sun, so the rock keeps its shape on shaded traverses.
    float cavity = 0;
    if (dist < 210.0)
    {
        float2 bedding = float2(.32 * slope.x + .21 * slope.y, bed + .15 * slope.y);
        float joint = BackcountryNoise(bedding * float2(.55, 1.24) + float2(block, chips * .14));
        float split = BackcountryNoise(float2(.71 * slope.y + .27 * bed, .50 * slope.x) + seam);
        float opening = min(abs(joint - .49), abs(split - .53) * 1.6);
        float width = max(.012, fwidth(opening));
        cavity = (1.0 - smoothstep(.006, .052 + width, opening)) * saturate(.055 / width)
            * (1.0 - smoothstep(68.0, 210.0, dist));
        relief -= cavity * .075;
    }
    return float4(relief, shelter, .24 * ridge + .27 * seam + .34 * block + .68 * crack + detail * .28, cavity);
}

// Trace the scan's height channel at ski distance. Reuse the incoming gradients
// so each step samples the same mip, even when neighbouring rays hit different beds.
float2 GraniteUV(TEXTURE2D_PARAM(scan, scanSampler), float2 uv, float2 ray, float dist, half weight)
{
    float2 dx = ddx(uv), dy = ddy(uv);
    float h = SAMPLE_TEXTURE2D_GRAD(scan, scanSampler, uv, dx, dy).a;
    float2 offset = uv + ray * (h - .5);
    if (dist >= 26.0 || weight < .12) return offset;
    float depth = 0.0;
    float gap = 1.0 - SAMPLE_TEXTURE2D_GRAD(scan, scanSampler, uv + .5 * ray, dx, dy).a;
    [unroll] for (int i = 1; i <= 7; ++i)
    {
        float t = i / 7.0;
        float next = 1.0 - t - SAMPLE_TEXTURE2D_GRAD(scan, scanSampler, uv + (.5 - t) * ray, dx, dy).a;
        if (next <= 0.0)
        {
            depth = t - saturate(-next / max(gap - next, .0001)) / 7.0;
            break;
        }
        gap = next;
    }
    float fade = (1.0 - smoothstep(12.0, 26.0, dist)) * smoothstep(.12, .42, weight);
    return lerp(offset, uv + ray * (.5 - depth), fade);
}

half3 CliffStone(float tone)
{
    return lerp(half3(.048,.054,.068), half3(.246,.235,.224), smoothstep(.14,.95,tone));
}

half3 CliffReliefNormal(float3 world, half3 n, float height)
{
    float3 dx = ddx(world), dy = ddy(world);
    float3 u = cross(dy, n), v = cross(n, dx);
    float determinant = dot(dx, u);
    float3 gradient = (ddx(height) * u + ddy(height) * v) * sign(determinant);
    return normalize(n - gradient / max(abs(determinant), 1e-6));
}

// Continuous mineral bands across the terrain and embedded granite meshes.
half3 AlpineGraniteColor(half3 albedo, float3 world, half height, half wear)
{
    float bed = world.y + world.x * .14 - world.z * .09;
    float vein = BackcountryFbm2(float2((world.x - world.z * .48) * .17, bed * .64));
    half oxide = smoothstep(.49, .84, vein) * (1.0 - wear);
    half quartz = smoothstep(.64, .88, height * .62 + vein * .38 + wear * .19);
    half3 base = pow(max(albedo, .002), .84) * 1.34;
    base = lerp(base, dot(base, half3(.30, .59, .11)).xxx, .26);
    base *= lerp(half3(.98, 1.0, 1.01), half3(1.24, 1.04, .86), oxide);
    return base + half3(.065, .062, .057) * quartz;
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

// Cornette-Shanks anisotropic Mie phase function (physically normalized solar corona)
float CornetteShanksPhase(float cosTheta, float g)
{
    float g2 = g * g;
    float num = 3.0 * (1.0 - g2) * (1.0 + cosTheta * cosTheta);
    float denom = max(1e-4, 2.0 * (2.0 + g2) * pow(abs(1.0 + g2 - 2.0 * g * cosTheta), 1.5));
    return num / denom;
}

half3 EvaluateAlpineHorizon(float3 viewDir, float3 sunDir)
{
    float sunCos = saturate(dot(viewDir, sunDir));
    half3 coolH = GetHorizonCoolColor();
    half3 warmH = GetHorizonWarmColor();
    // Keep anti-solar / north alpine horizon crisp glacial blue; warm glow concentrates toward sun azimuth
    half warmMix = pow(sunCos, 3.2) * 0.52 + pow(sunCos, 10.0) * 0.28;
    return lerp(coolH, warmH, saturate(warmMix));
}

// Crisp windswept alpine cirrus & delicate mountain cumulus cloud density (single-return, zero Metal warning)
float SampleAlpineCloudField(float2 uv, float2 drift, float detailLevel)
{
    float2 windUV = float2(uv.x * 0.72 + uv.y * 0.28, -uv.x * 0.28 + uv.y * 0.72);
    float result;
    if (detailLevel < 0.65)
    {
        float macro = BackcountryFbm2(windUV * float2(0.62, 1.95) + drift);
        float wisp = BackcountryNoise(windUV * float2(2.6, 5.4) + drift * 1.4);
        result = macro * 0.66 + wisp * 0.34;
    }
    else
    {
        float2 warp = float2(BackcountryFbm2(windUV * 0.44 + 2.7 + drift * 0.45),
                             BackcountryFbm2(windUV * 0.44 + 8.9 - drift * 0.30));
        float cirrus = BackcountryFbm(windUV * float2(0.58, 2.25) + warp * 0.75 + drift);
        float streak = BackcountryFbm2(windUV * float2(2.8, 6.2) - warp * 0.46 + drift * 1.35);
        result = cirrus * 0.62 + streak * 0.38;
    }
    return result;
}

half3 EvaluateAlpineSky(float3 dir, float3 sunDir)
{
    float3 v = normalize(dir);
    float h = saturate(v.y);
    float rawCos = dot(v, sunDir);
    float sunCos = saturate(rawCos);
    float atmos = _BackcountryAtmosIntensity > 0.001 ? _BackcountryAtmosIntensity : 0.92;

    // Crisp, deep high-altitude clear-morning Rayleigh sky:
    // Rich azure-cerulean immediately above mountain peaks -> deep cobalt zenith, clean narrow luminous horizon belt!
    half overcast = AlpineOvercast();
    half3 zenith  = GetZenithColor();
    half3 midSky  = GetMidSkyColor();
    half3 horizon = EvaluateAlpineHorizon(v, sunDir);

    half horizonBand = pow(1.0 - h, 4.2);
    half midToZenith = smoothstep(0.06, 0.62, h);
    half3 sky = lerp(midSky, zenith, midToZenith);
    sky = lerp(sky, horizon, horizonBand);

    // Subtle crisp Rayleigh brightness around the solar quadrant without washing out the blue dome
    sky += half3(0.10, 0.11, 0.10) * pow(sunCos, 4.0) * pow(1.0 - h, 1.8);

    if (v.y < 0.0)
        sky = lerp(horizon, half3(0.28, 0.40, 0.56), saturate(-v.y * 4.5));

    // Crisp sunlit white alpine cirrus wisps floating cleanly against deep blue sky (1-step directional cloud self-shadow!)
    float cloudCov = _AlpineSunTint.w > 0.001 ? _AlpineSunTint.w : 0.38;
    if (v.y > 0.016 && atmos > 0.05 && cloudCov > 0.02)
    {
        float2 drift = -_AlpineCloudOffset;
        float2 uv = v.xz / (h + 0.155);

        float cVal = SampleAlpineCloudField(uv, drift, atmos);
        float threshLow = lerp(.66, .45, saturate(cloudCov)) - .14 * overcast;
        float threshHigh = threshLow + 0.22;
        float density = smoothstep(threshLow, threshHigh, cVal);
        float elevMask = smoothstep(0.018, 0.11, h) * (1.0 - smoothstep(0.76, 0.99, h) * 0.42);
        density *= elevMask;

        if (density > 0.005)
        {
            float2 sunStep = sunDir.xz / max(0.24, sunDir.y + 0.16) * 0.12;
            float cSunSample = SampleAlpineCloudField(uv + sunStep, drift, 0.35);
            float sunOcc = smoothstep(threshLow - 0.03, threshHigh + 0.06, cSunSample);
            half lit = saturate(1.0 - sunOcc * 0.68);

            half silverRim = pow(sunCos, 6.0) * (1.0 - density * 0.50) * saturate(0.45 + 0.55 * lit);
            // Clean crisp glacial-blue shaded cloud bases & bright pure sunlit white-gold cloud tops!
            half3 cloudShadowCol = half3(0.32, 0.44, 0.64);
            half3 cloudLitCol    = half3(1.18, 1.16, 1.12) + half3(0.24, 0.18, 0.10) * pow(sunCos, 2.2);
            half3 cloudCol       = lerp(cloudShadowCol, cloudLitCol, 0.34 + 0.66 * lit)
                                 + half3(0.68, 0.62, 0.50) * silverRim;

            cloudCol = lerp(cloudCol, midSky * (.78 + .65 * lit + .24 * cVal), overcast);
            cloudCol = lerp(horizon, cloudCol, smoothstep(0.018, 0.14, h));
            sky = lerp(sky, cloudCol, density * 0.86 * saturate(0.45 + 0.55 * atmos));
        }
    }

    // Physically based Cornette-Shanks solar corona + crisp alpine sun disc
    float mieWide  = CornetteShanksPhase(rawCos, 0.64) * 0.032 * atmos;
    float mieTight = CornetteShanksPhase(rawCos, 0.91) * 0.020 * atmos;
    float mieCore  = pow(sunCos, 420.0) * 1.95;
    float sunDisc  = smoothstep(0.99985, 0.99995, rawCos);

    float3 sunRight = normalize(cross(float3(0, 1, 0), sunDir));
    float3 sunUp = cross(sunDir, sunRight);
    float2 sunPlane = float2(dot(v, sunRight), dot(v, sunUp));
    float rayAng = atan2(sunPlane.y, sunPlane.x);
    float rays = pow(abs(cos(rayAng * 6.0)), 18.0) * 0.07 * pow(sunCos, 64.0) * atmos;

    half3 glow = lerp(half3(1.04, .94, .78), GetHorizonWarmColor(), .58);
    sky += glow * (mieWide + mieTight + rays + 1.32 * mieCore + 9.5 * sunDisc)
         * (1.0 - overcast) * (1.0 - overcast);
    return sky;
}

// Physically informed 3-zone alpine indirect illumination + sunlit snowpack bounce:
// Calibrated so snow shadows retain crisp readable alpine blue without washing out sunlit contrast!
half3 EvaluateAlpineAmbient(half3 normal)
{
    half up = saturate(normal.y);
    half down = saturate(-normal.y);
    half side = 1.0 - abs(normal.y);

    half3 skyFill     = half3(0.185, 0.335, 0.615); // Crisp clear cold alpine blue sky dome
    half3 horizonFill = half3(0.265, 0.365, 0.505); // Luminous alpine air fill on vertical faces
    half3 snowBounce  = half3(0.355, 0.425, 0.535); // Bright upward bounce reflected off sunlit snowpack!
    half cloud = AlpineOvercast();
    skyFill = lerp(skyFill, GetMidSkyColor() * .67 + half3(.28,.31,.35), cloud);
    horizonFill = lerp(horizonFill, GetHorizonCoolColor() * .85, cloud);
    snowBounce = lerp(snowBounce, GetHorizonCoolColor() * .72, cloud);
    return skyFill * up + horizonFill * (side * 0.76) + snowBounce * (down * 0.90) + half3(0.025, 0.032, 0.048);
}

// Extended indirect illumination with directional snow-bounce fill for 3D rocks, conifers & skier gear
half3 EvaluateAlpineAmbientRich(half3 normal, half3 sunDir, half skyVisibility)
{
    half3 baseAmb = EvaluateAlpineAmbient(normal) * lerp(0.48, 1.0, skyVisibility);
    // Sunlit surrounding snowfields bounce subtle warm-neutral diffuse light onto shadow-facing sides
    half antiSunSide = saturate(dot(normal, -sunDir) * 0.5 + 0.5) * (1.0 - abs(normal.y) * 0.52);
    half3 terrainBounce = half3(0.085, 0.098, 0.118) * antiSunSide * lerp(0.42, 1.0, skyVisibility);
    return baseAmb + terrainBounce;
}

// Analytical Exponential Height-Fog Optical Depth Integral along ray from camY to worldY:
// Crystal-clear cold mountain air on summits & ridges, crisp cerulean Rayleigh depth separation
// across 1–20 km mountain layers, and delicate luminous cold mist nestled deep in glacial valleys!
half3 ApplyAlpineAtmosphere(half3 color, float3 worldPos, float3 sunDir)
{
    // Broad banks of shade sweep across the terrain under passing clouds.
    if (_BackcountryShaderTier > .5 && _AlpineSunTint.w < .86)
        color *= 1.0 - .19 * smoothstep(.42, .78, BackcountryNoise(worldPos.xz * .004 - _AlpineCloudOffset * 18.0));
    float3 toPoint = worldPos - _WorldSpaceCameraPos;
    float distSq = dot(toPoint, toPoint);
    float fog = smoothstep(4.0, 22.0, _AlpineSkyZenith.w);
    if (distSq <= 16.0 || (fog == 0.0 && distSq <= 2025.0)) return color;

    float dist = sqrt(distSq);
    float3 viewDir = toPoint / dist;
    float atmos = _BackcountryAtmosIntensity > 0.001 ? _BackcountryAtmosIntensity : 0.92;
    float mistScale = _AlpineSkyZenith.w > 0.001 ? _AlpineSkyZenith.w : 1.0;
    float rayScale  = _AlpineSkyMid.w    > 0.001 ? _AlpineSkyMid.w    : 1.0;

    float y0 = _WorldSpaceCameraPos.y;
    float y1 = worldPos.y;
    float dy = y1 - y0;

    // 1. High-altitude clear-air Rayleigh aerial perspective (crisp layered peaks from 1 .. 22 km, never milky soup!)
    const float H_ray = 3100.0;
    float relY0Ray = clamp((y0 - 150.0) / H_ray, -3.5, 4.0);
    float dyRay = dy / H_ray;
    float intRay = abs(dyRay) > 1e-3 ? (1.0 - exp(-dyRay)) / dyRay : (1.0 - 0.5 * dyRay);
    float odRay = dist * 0.000024 * rayScale * exp(-relY0Ray) * max(0.0, intRay);

    // 2. Shallow glacial valley mist nestled below timberline (yRef ~ -660 m -> ~2460 m ASL, H = 260 m)
    float yRefMist = _AlpineHorizonCool.w != 0.0 ? _AlpineHorizonCool.w : -660.0;
    float H_mist   = _AlpineHorizonWarm.w > 1.0  ? _AlpineHorizonWarm.w : 260.0;
    float relY0Mist = clamp((y0 - yRefMist) / H_mist, -2.0, 6.5);
    float dyMist = clamp(dy / H_mist, -6.5, 6.5);
    float intMist = abs(dyMist) > 1e-3 ? (1.0 - exp(-dyMist)) / dyMist : (1.0 - 0.5 * dyMist);
    float odMist = dist * 0.000068 * mistScale * (0.45 + 0.55 * atmos) * exp(-relY0Mist) * max(0.0, intMist);

    float nearClear = lerp(smoothstep(45.0, 210.0, dist), smoothstep(4.0, 46.0, dist), fog);
    float totalOD = (odRay + odMist) * nearClear;

    float rawCos = dot(viewDir, sunDir);
    float sunCos = saturate(rawCos);

    // Clean alpine cerulean Rayleigh scatter + soft silver-blue / sunlit-ivory valley mist
    half3 rayleighCol = lerp(half3(0.24, 0.44, 0.78), half3(0.56, 0.69, 0.86), smoothstep(0.0, 0.60, sunCos));
    half3 mistCool    = half3(0.46, 0.62, 0.84);
    half3 mistWarm    = half3(0.92, 0.82, 0.68);
    half mieForward   = rawCos > 0.0 ? saturate(CornetteShanksPhase(rawCos, 0.66) * 0.14) : 0.0;
    half3 mistCol     = lerp(mistCool, mistWarm, saturate(pow(sunCos, 3.4) * 0.46 + mieForward));

    half mistShare = saturate(odMist / max(1e-5, odRay + odMist));
    half3 inScatter = lerp(rayleighCol, mistCol, mistShare);
    half3 horizon = EvaluateAlpineHorizon(viewDir, sunDir);
    inScatter = lerp(inScatter, horizon, max(AlpineOvercast(), .55 * mistShare));

    // Distant skyline smoothly blends into horizon sky luminance (skipped for near/mid forest geometry < 900 m)
    if (dist > 900.0)
    {
        inScatter = lerp(inScatter, horizon, saturate((dist - 900.0) / 15100.0) * .55);
    }

    // Subtle wavelength-dependent extinction: distant ridges shift naturally cool blue while sunlit crests stay crisp!
    half3 transmittance = exp(-half3(1.10, 1.00, 0.88) * totalOD);
    half3 result = color * transmittance + inScatter * (1.0 - transmittance);

    // Subtle crepuscular sunlight glow streaming across misty glacial valleys (gated to sunward sector > 0.48)
    if (sunCos > 0.48 && atmos > 0.35 && _BackcountryShaderTier >= 0.5 && dist > 80.0)
    {
        float shaftNoise = BackcountryNoise(float2(atan2(viewDir.x, viewDir.z) * 12.0, viewDir.y * 7.0 + _Time.y * 0.02));
        float valleyPresence = saturate(odMist * 2.5);
        float shaftMask = pow(sunCos, 6.0) * (0.68 + 0.32 * shaftNoise)
                        * smoothstep(80.0, 720.0, dist) * (0.22 + 0.78 * valleyPresence);
        result += half3(0.42, 0.36, 0.27) * shaftMask * 0.12 * atmos * (1.0 - AlpineOvercast());
    }

    return result;
}

half SnowGlint(half3 facet, half3 H, half exponent)
{
    half variance = smoothstep(0.05, 0.32, dot(facet.xy, facet.xy));
    return variance * pow(saturate(dot(normalize(facet.xzy), H)), exponent);
}

half GGXSpecular(half3 N, half3 V, half3 L, half roughness, half f0)
{
    half3 H = normalize(V + L);
    half NdotH = saturate(dot(N, H));
    half NdotV = max(0.001, saturate(dot(N, V)));
    half NdotL = saturate(dot(N, L));
    half VdotH = saturate(dot(V, H));

    half a = max(0.035, roughness * roughness);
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
