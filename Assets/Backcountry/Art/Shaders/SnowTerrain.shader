Shader "Backcountry/SnowTerrain"
{
    Properties
    {
        _SnowAlbedo ("Snow Detail Reference", 2D) = "white" {}
        _SnowMicroNormal ("Alpine Snow Micro Normal+Height", 2D) = "bump" {}
        _SnowMacroNormal ("Alpine Snow Sastrugi Macro Normal+Height", 2D) = "bump" {}
        _CorduroyNormal ("Groomer Corduroy Normal+Height", 2D) = "bump" {}
        _IceNormal ("Alpine Ice Normal+Scrapes", 2D) = "bump" {}
        _SparkleNoise ("Snow Crystal Sparkle Facets", 2D) = "bump" {}
        _RockAlbedo ("Alpine Cliff Albedo", 2D) = "gray" {}
        _RockNormal ("Alpine Cliff Normal", 2D) = "bump" {}
        _Granite ("Alpine Granite Detail", 2D) = "gray" {}
        _SparkleStrength ("Sparkle Strength", Range(0, 3)) = 1.45
        _ShadowFadeStart ("Shadow Fade Start", Float) = 205
        _ShadowFadeRange ("Shadow Fade Range", Float) = 45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_SnowAlbedo);      SAMPLER(sampler_SnowAlbedo);
            TEXTURE2D(_SnowMicroNormal); SAMPLER(sampler_SnowMicroNormal);
            TEXTURE2D(_SnowMacroNormal); SAMPLER(sampler_SnowMacroNormal);
            TEXTURE2D(_CorduroyNormal);  SAMPLER(sampler_CorduroyNormal);
            TEXTURE2D(_IceNormal);       SAMPLER(sampler_IceNormal);
            TEXTURE2D(_SparkleNoise);    SAMPLER(sampler_SparkleNoise);
            TEXTURE2D(_RockAlbedo);      SAMPLER(sampler_RockAlbedo);
            TEXTURE2D(_Granite);         SAMPLER(sampler_Granite);
            TEXTURE2D(_RockNormal);      SAMPLER(sampler_RockNormal);

            CBUFFER_START(UnityPerMaterial)
                float _SparkleStrength;
                float _ShadowFadeStart;
                float _ShadowFadeRange;
            CBUFFER_END

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float4 uv : TEXCOORD0; // x = trailCross (m), y = trailAlong (m), z = canopyDensity, w = terrainShadow (<0 on distant Teton DEM)
                half4 tint : COLOR;    // r = groomedW, g = iceW, b = rockW, a = snowVariation
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float4 uv : TEXCOORD2;
                half4 tint : COLOR;
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.tint = v.tint;
                return o;
            }

            half3 UnpackTSNormal(float4 s, half strength)
            {
                half3 n;
                n.xy = (s.xy * 2.0 - 1.0) * strength;
                n.z = sqrt(saturate(1.0 - dot(n.xy, n.xy)));
                return n;
            }

            half3 BlendRNM(half3 n1, half3 n2)
            {
                return normalize(half3(n1.xy + n2.xy, n1.z * n2.z));
            }

            half3 ApplyWorldPerturb(half3 baseN, half3 tsN)
            {
                half3 upRef = abs(baseN.z) < 0.94 ? half3(0.0, 0.0, 1.0) : half3(1.0, 0.0, 0.0);
                half3 t = normalize(cross(upRef, baseN));
                half3 b = cross(baseN, t);
                return normalize(t * tsN.x + b * tsN.y + baseN * tsN.z);
            }

            // Dual-Scale Signed Whiteout Triplanar Alpine Granite (sharp fractured Tetons/Mont Blanc granite from 2 m to 4 km!)
            void SampleTriplanarAlpineGranite(float3 worldPos, half3 worldN, float dist,
                out half3 rockCol, out half3 rockN, out half rockRough, out half ledgeSnowMask)
            {
                half3 blend = pow(abs(worldN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);
                half3 axisSign = half3(worldN.x < 0 ? -1.0 : 1.0, worldN.y < 0 ? -1.0 : 1.0, worldN.z < 0 ? -1.0 : 1.0);

                // Subtle geological dip + gentle fault offset (avoids rubbery smooth wave warping!)
                float bed = worldPos.y + worldPos.x * 0.16 - worldPos.z * 0.11;
                float strata = BackcountryFbm2(float2(worldPos.x * 0.085 - worldPos.z * 0.068, bed * 0.19));

                // Macro fractured rock slabs (~17 m period — stays bold & sharp on distant spires & canyon cliffs!)
                float2 uvMX = float2(worldPos.z, bed) * float2(0.054, 0.072);
                float2 uvMY = worldPos.xz * 0.060;
                float2 uvMZ = float2(worldPos.x, bed) * float2(0.058, 0.072);

                half3 mColX = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvMX).rgb;
                half3 mColY = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvMY).rgb;
                half3 mColZ = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvMZ).rgb;
                half3 macroCol = mColX * blend.x + mColY * blend.y + mColZ * blend.z;
                half macroLum = dot(macroCol, half3(0.30, 0.59, 0.11));

                // Broad geological mineral banding across massifs
                float2 seamUV = float2(worldPos.x * 0.78 - worldPos.z * 0.62, bed);
                half3 granite = SAMPLE_TEXTURE2D(_Granite, sampler_Granite, seamUV * 0.014).rgb;
                half mineral = dot(granite, half3(0.30, 0.59, 0.11));

                // Macro signed Whiteout triplanar normal (sharp crag faces readable even at 1–3 km!)
                half3 tmX = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvMX), 1.48);
                half3 tmY = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvMY), 1.48);
                half3 tmZ = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvMZ), 1.48);
                half3 wnMX = half3(worldN.x, tmX.y + worldN.y, tmX.x * axisSign.x + worldN.z);
                half3 wnMY = half3(tmY.x + worldN.x, worldN.y, tmY.y * axisSign.y + worldN.z);
                half3 wnMZ = half3(tmZ.x * axisSign.z + worldN.x, tmZ.y + worldN.y, worldN.z);
                rockN = normalize(wnMX * blend.x + wnMY * blend.y + wnMZ * blend.z);

                // Near/mid crisp fractured granite blocks (~4.5 m period matching AlpineRock boulders, distance-gated past 520 m)
                half detailFade = saturate(1.0 - dist / 520.0);
                half detailLum = macroLum;
                if (detailFade > 0.02)
                {
                    float2 uvDX = float2(worldPos.z, bed) * 0.21 + 0.37;
                    float2 uvDY = worldPos.xz * 0.22 + 0.19;
                    float2 uvDZ = float2(worldPos.x, bed) * 0.21 + 0.53;

                    half3 dColX = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvDX).rgb;
                    half3 dColY = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvDY).rgb;
                    half3 dColZ = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvDZ).rgb;
                    detailLum = dot(dColX * blend.x + dColY * blend.y + dColZ * blend.z, half3(0.30, 0.59, 0.11));

                    half dStr = lerp(0.90, 1.45, saturate(1.0 - dist / 180.0)) * detailFade;
                    half3 tdX = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvDX), dStr);
                    half3 tdY = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvDY), dStr);
                    half3 tdZ = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvDZ), dStr);
                    half3 wnDX = half3(worldN.x, tdX.y + worldN.y, tdX.x * axisSign.x + worldN.z);
                    half3 wnDY = half3(tdY.x + worldN.x, worldN.y, tdY.y * axisSign.y + worldN.z);
                    half3 wnDZ = half3(tdZ.x * axisSign.z + worldN.x, tdZ.y + worldN.y, worldN.z);
                    half3 detailN = normalize(wnDX * blend.x + wnDY * blend.y + wnDZ * blend.z);
                    rockN = normalize(lerp(rockN, detailN, 0.54 * detailFade));
                }

                // Authentic high-alpine Tetons / Mont Blanc cool slate-granite albedo:
                // Deep dark fracture clefts + cool silver-slate faces + pale quartz crests (clean cool gray even under warm morning sun!)
                half fracture = saturate(lerp(macroLum, detailLum, 0.58 * detailFade));
                half cleftMask = smoothstep(0.14, 0.68, fracture * 0.72 + strata * 0.36);
                half quartz = smoothstep(0.56, 0.86, fracture * 0.55 + mineral * 0.55);
                half value = lerp(0.056, 0.37, cleftMask) * (0.72 + 0.52 * mineral);
                half3 coolSlate = lerp(half3(0.56, 0.68, 0.88), half3(0.75, 0.84, 0.98), quartz);
                rockCol = value * coolSlate;
                rockRough = lerp(0.95, 0.74, quartz);

                // Relative upward fracture tilt catches crisp windblown snow strips even on 60-75 deg alpine cliff walls!
                half facetTilt = saturate((rockN.y - worldN.y) * 2.35 + 0.30);
                half slopeAllow = smoothstep(0.14, 0.56, worldN.y);
                half shelf = smoothstep(0.46, 0.78, facetTilt * 0.68 + strata * 0.42) * lerp(0.42, 1.0, slopeAllow);
                ledgeSnowMask = saturate(shelf * 1.12);
            }

            half4 Frag(Pixel p) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 geoN = normalize(p.normal);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);

                // Silky cubic shadow fade into baked forest canopy shade (p.uv.z) & long-range mountain shadow (p.uv.w)
                half shadowFade = BackcountryShadowFadeMask(dist);
                half distantCanopyShadow = lerp(1.0, 0.34, saturate(p.uv.z * 1.35));
                half shadow = lerp(sun.shadowAttenuation, distantCanopyShadow, shadowFade);
                half mountainShadow = 1.0 - 0.88 * saturate(p.uv.w);
                shadow = min(shadow, mountainShadow);

                half groomedW = saturate(p.tint.r);
                half iceW = saturate(p.tint.g);
                half explicitRock = saturate(p.tint.b);
                half variation = p.tint.a;
                half canopy = saturate(p.uv.z);
                bool isPanorama = (p.uv.w < 0.0);

                // Distant Teton DEM panorama infers dramatic jagged snow-and-granite arêtes & couloirs
                half rockW = explicitRock;
                if (isPanorama)
                {
                    float ribs = BackcountryFbm2(float2(p.world.x * 0.82 - p.world.z * 0.57, p.world.y * 0.52) * 0.0085);
                    float fineRib = BackcountryNoise(float2(p.world.x + p.world.z * 0.35, p.world.y * 0.9) * 0.022);
                    half steepCliff = smoothstep(0.82, 0.50, geoN.y);
                    rockW = saturate(steepCliff * (0.68 + 0.55 * ribs) + (fineRib - 0.45) * 0.24 + explicitRock);
                }

                // =====================================================================
                // 1. MULTI-SCALE ANTI-TILING ALPINE SNOW NORMALS & DISTINCT SURFACES
                // =====================================================================
                half nearFade = saturate(1.0 - dist / 110.0);
                half midFade  = saturate(1.0 - dist / 560.0);

                // Prevailing wind-aligned rotated coordinates break all axis-aligned tiling from 0.5 m to 8 km
                float2 wp = p.world.xz;
                float2 uvMacroA = float2(wp.x * 0.023 + wp.y * 0.011, -wp.x * 0.011 + wp.y * 0.023);
                float2 uvMacroB = float2(wp.x * 0.0085 - wp.y * 0.0062, wp.x * 0.0062 + wp.y * 0.0085) + 0.37;
                float2 uvMicroA = float2(wp.x * 0.24 + wp.y * 0.09, -wp.x * 0.09 + wp.y * 0.24);
                float2 uvMicroB = float2(wp.x * 0.41 - wp.y * 0.27, wp.x * 0.27 + wp.y * 0.41) + 0.43;

                // Wind-exposure & elevation modulation: high alpine ridges show sleeker wind-carved sastrugi,
                // sheltered forests hold softer, deeper pillow snow
                half windExposed = smoothstep(-80.0, 260.0, p.world.y) * (1.0 - canopy * 0.85) * (1.0 - groomedW * 0.75);
                half forestSnow = canopy * (1.0 - groomedW);

                float4 macroSampleB = SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, uvMacroB);
                half3 snowTS = UnpackTSNormal(macroSampleB, lerp(0.42, 0.62, windExposed));
                half driftHeight = macroSampleB.a;

                if (midFade > 0.01)
                {
                    float4 macroSampleA = SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, uvMacroA);
                    half macroStr = lerp(0.74, 0.28, groomedW) * lerp(1.0, 1.28, windExposed) * midFade;
                    snowTS = BlendRNM(UnpackTSNormal(macroSampleA, macroStr), snowTS);
                    driftHeight = lerp(driftHeight, macroSampleA.a, 0.56 * midFade);
                }

                half3 nMicro = half3(0.0, 0.0, 1.0);
                half microHeight = 0.5;
                if (nearFade > 0.01)
                {
                    float4 microSampleA = SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, uvMicroA);
                    half3 nMicroA = UnpackTSNormal(microSampleA, 0.54 * nearFade);
                    microHeight = microSampleA.a;
                    if (_BackcountryShaderTier >= 0.5)
                    {
                        float4 microSampleB = SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, uvMicroB);
                        half3 nMicroB = UnpackTSNormal(microSampleB, 0.34 * nearFade);
                        nMicro = BlendRNM(nMicroA, nMicroB);
                        microHeight = lerp(microHeight, microSampleB.a, 0.44);
                    }
                    else
                    {
                        nMicro = nMicroA;
                    }
                    snowTS = BlendRNM(snowTS, nMicro);
                }

                half3 snowN = ApplyWorldPerturb(geoN, snowTS);

                // =====================================================================
                // 2. REALISTIC GROOMED & PARTIALLY RECLAIMED CORDUROY (SEAM-SAFE!)
                // =====================================================================
                // Smooth bilinear trail UVs prevent 8 m grid blocks; guard only true wrap discontinuities & cliffs
                float uvDeriv = max(fwidth(p.uv.x), fwidth(p.uv.y));
                half seamSafe = (1.0 - smoothstep(0.85, 2.20, uvDeriv)) * smoothstep(0.64, 0.86, geoN.y);
                half cordFade = groomedW * seamSafe * saturate(1.0 - dist / 62.0);
                half cordMask = 0.0;
                half cordHeight = 0.5;

                if (cordFade > 0.01)
                {
                    // Abandoned-resort natural reclamation: core groomed lanes retain crisp ~11.5 cm corduroy,
                    // while multi-trail junctions (variation -> 0) and wind-drifted shoulders fade into packed snow!
                    half coreStrength = smoothstep(0.28, 0.86, groomedW) * smoothstep(0.06, 0.34, variation);
                    half driftBreak = smoothstep(0.18, 0.74, BackcountryFbm2(wp * 0.032) * 0.62 + variation * 0.38);
                    cordMask = cordFade * coreStrength * lerp(0.30, 0.88, driftBreak);

                    // 16 ribs per tile / 1.85 m => authentic ~11.5 cm ski-groomer corduroy rib pitch!
                    float2 cordUV = float2(p.uv.x * 0.54, p.uv.y * 0.16);
                    half aa = saturate(1.0 - fwidth(cordUV.x) * 3.8);
                    float4 cordTex = SAMPLE_TEXTURE2D(_CorduroyNormal, sampler_CorduroyNormal, cordUV);
                    cordHeight = cordTex.a;
                    half3 nCord = UnpackTSNormal(cordTex, 0.62 * cordMask * aa);

                    // Smooth trail-aligned tangent frame from smoothly interpolated trailCross gradient
                    float3 dxW = ddx(p.world);
                    float3 dyW = ddy(p.world);
                    float2 duX = float2(ddx(p.uv.x), ddy(p.uv.x));
                    float3 trailRightRaw = dxW * duX.x + dyW * duX.y;
                    float trLenSq = dot(trailRightRaw, trailRightRaw);
                    half3 fallbackT = normalize(cross(half3(0.0, 0.0, 1.0), geoN));
                    half validGrad = smoothstep(1e-7, 1e-4, trLenSq);
                    half3 gradT = trLenSq > 1e-9
                        ? normalize(half3(trailRightRaw * rsqrt(trLenSq)) - geoN * dot(half3(trailRightRaw * rsqrt(trLenSq)), geoN))
                        : fallbackT;
                    half3 trailT = normalize(lerp(fallbackT, gradT, validGrad));
                    half3 trailB = cross(geoN, trailT);
                    half3 cordWorldN = normalize(trailT * nCord.x + trailB * nCord.y + geoN * nCord.z);

                    // Blend smoothed groomed base with crisp corduroy normal
                    half3 flatGroomN = ApplyWorldPerturb(geoN, lerp(snowTS, nMicro, 0.58));
                    snowN = normalize(lerp(snowN, normalize(lerp(flatGroomN, cordWorldN, 0.80)), cordMask));
                }

                // =====================================================================
                // 3. WIND-GLAZED ALPINE ICE & SCRAPED HARDPACK
                // =====================================================================
                half iceScrape = 0.0;
                if (iceW > 0.01 && nearFade > 0.01)
                {
                    float4 iceTex = SAMPLE_TEXTURE2D(_IceNormal, sampler_IceNormal, wp * 0.22);
                    iceScrape = iceTex.a;
                    half3 nIce = UnpackTSNormal(iceTex, 0.88 * nearFade);
                    half3 iceWorldN = ApplyWorldPerturb(geoN, BlendRNM(snowTS * half3(0.20, 0.20, 1.0), nIce));
                    snowN = normalize(lerp(snowN, iceWorldN, iceW));
                }

                // =====================================================================
                // 4. PHYSICALLY CLEAN ALPINE SNOW ALBEDO & ROUGHNESS PER SURFACE
                // =====================================================================
                half macroDrift = (driftHeight - 0.5);
                half microRelief = (microHeight - 0.5) * nearFade;
                half bowlMacro = BackcountryNoise(wp * 0.0095 + 11.3) - 0.5;

                // Clean winter snow reflectance (~0.84..0.90 linear) calibrated for crisp highlight detail!
                half3 powderAlbedo  = half3(0.875, 0.900, 0.935) * (1.0 + 0.085 * macroDrift + 0.036 * bowlMacro);
                half3 groomedAlbedo = half3(0.845, 0.875, 0.920) * (1.0 + 0.042 * macroDrift);
                half3 windAlbedo    = half3(0.865, 0.895, 0.940) * (1.0 + 0.095 * macroDrift);
                half3 forestAlbedo  = half3(0.835, 0.868, 0.910) * (1.0 + 0.065 * macroDrift);
                // Glacier / hardpack ice: translucent cool glacier blue-cyan glaze cut with bright white ski-edge chatter!
                half3 iceAlbedo     = lerp(half3(0.58, 0.74, 0.88), half3(0.86, 0.91, 0.96), iceScrape * 0.82);

                half3 snowAlbedo = lerp(powderAlbedo, windAlbedo, windExposed * 0.72);
                snowAlbedo = lerp(snowAlbedo, forestAlbedo, forestSnow * 0.65);
                snowAlbedo = lerp(snowAlbedo, groomedAlbedo, groomedW * 0.85);
                snowAlbedo = lerp(snowAlbedo, iceAlbedo, iceW);

                // Tactile near-field crystal relief & crisp corduroy trough micro-occlusion
                snowAlbedo *= 1.0 + microRelief * 0.13 * (1.0 - smoothstep(4.0, 32.0, dist));
                if (cordMask > 0.01)
                {
                    half ribShade = (cordHeight - 0.5) * 0.095 * cordMask;
                    snowAlbedo *= (1.0 + ribShade);
                }

                // Subtle slope-aspect tone nuance helps rollovers & steep bowls read crisply from eye level
                half steepAspect = smoothstep(0.96, 0.64, geoN.y);
                snowAlbedo *= lerp(half3(1.0, 1.0, 1.0), half3(0.965, 0.982, 1.015), steepAspect * 0.45);

                // Seamless distant forest canopy tint (distance-filtered to eliminate far-valley noise speckle!)
                half cover = smoothstep(255.0, 740.0, dist) * canopy * (1.0 - groomedW);
                if (cover > 0.01)
                {
                    half gapDetail = smoothstep(3200.0, 850.0, dist);
                    half gaps = lerp(0.54, BackcountryFbm2(wp * 0.055), gapDetail);
                    half3 deepSpruce = half3(0.052, 0.102, 0.078);
                    half3 snowCrown  = half3(0.66, 0.73, 0.80);
                    half3 pine = lerp(deepSpruce, snowCrown, smoothstep(0.40, 0.80, gaps) * 0.60);
                    snowAlbedo = lerp(snowAlbedo, pine, saturate(cover * 1.12));
                }

                // Distinct per-surface roughness (critical for reading snow conditions by grazing sunlight!)
                half windGlaze = dist < 340.0
                    ? smoothstep(0.32, 0.78, driftHeight * 0.65 + BackcountryNoise(wp * float2(0.18, 0.08)) * 0.35)
                    : 0.35;
                half snowRoughness = lerp(0.82, 0.58, windExposed * 0.55 + windGlaze * 0.45);
                snowRoughness = lerp(snowRoughness, 0.86, forestSnow * 0.50);            // Soft sheltered forest powder
                snowRoughness = lerp(snowRoughness, 0.46 - 0.06 * cordHeight, groomedW); // Silky compacted groomed sheen!
                snowRoughness = lerp(snowRoughness, lerp(0.11, 0.28, iceScrape), iceW);  // Glossy glazed glacier ice!
                half snowF0 = lerp(0.036, 0.058, iceW);

                // =====================================================================
                // 5. NATURAL GEOLOGICAL ROCK & SNOW-POCKETED CLIFF TRANSITIONS
                // =====================================================================
                half3 albedo = snowAlbedo;
                half3 N = snowN;
                half roughness = snowRoughness;
                half f0 = snowF0;
                half effectiveRock = 0.0;

                if (rockW > 0.18)
                {
                    half3 face = normalize(cross(ddy(p.world), ddx(p.world)));
                    face *= dot(face, geoN) < 0 ? -1 : 1;
                    half3 cliffBaseN = isPanorama ? geoN : normalize(lerp(geoN, face, 0.52));
                    half3 rockCol, rockN;
                    half rockRough, ledgeSnowMask;
                    SampleTriplanarAlpineGranite(p.world, cliffBaseN, dist, rockCol, rockN, rockRough, ledgeSnowMask);

                    float bed = p.world.y + p.world.x * 0.21 - p.world.z * 0.13;
                    float joints = BackcountryFbm2(float2((p.world.x - p.world.z * 0.48) * 0.28, bed * 0.72));
                    float fineFrost = nearFade > 0.01 ? BackcountryNoise(p.world.xz * 1.45 + p.world.y * 0.9) : 0.5;

                    // Natural snow-pocketed cliff faces: horizontal strata ledges & diagonal fractures
                    // hold crisp strips of windblown alpine snow even across steep mountain walls!
                    half ledgeCatch = saturate(ledgeSnowMask * 0.85 + smoothstep(0.50, 0.84, rockN.y) * 0.35);
                    half boundary = rockW + (joints - 0.5) * 0.32 + (0.58 - rockN.y) * 0.18 - ledgeCatch * 0.36;

                    half frostDust = smoothstep(0.28, 0.50, boundary + (fineFrost - 0.5) * 0.14) * (1.0 - smoothstep(0.50, 0.65, boundary));
                    half rockSolid = smoothstep(0.44, 0.60, boundary);
                    effectiveRock = saturate(rockSolid + frostDust * 0.45);

                    // Crisp snow veins nestled in rock crevices & ledges break up steep granite walls organically
                    half creviceSnow = ledgeSnowMask * smoothstep(0.36, 0.74, joints);
                    half3 dustedRock = lerp(rockCol, snowAlbedo * 0.94, saturate(frostDust * 0.55 + creviceSnow * 0.78));
                    albedo = lerp(snowAlbedo, dustedRock, effectiveRock);
                    N = normalize(lerp(snowN, rockN, saturate(rockSolid * (1.0 - creviceSnow * 0.55) + frostDust * 0.42)));
                    roughness = lerp(snowRoughness, rockRough, effectiveRock * (1.0 - creviceSnow * 0.68));
                    f0 = lerp(snowF0, 0.036, effectiveRock);
                    iceW *= 1.0 - effectiveRock;
                }

                // =====================================================================
                // 6. UNIFIED ALPINE MORNING LIGHTING, SUBSURFACE SCATTER & SPARKLES
                // =====================================================================
                half3 sunColor = AlpineSun;
                half NdotL = saturate(dot(N, L));
                half snowPresence = 1.0 - effectiveRock;

                // Soft snow subsurface wrap diffuse vs crisp matte rock Lambertian
                half wrap = lerp(0.02, 0.16, snowPresence);
                half diffuseTerm = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half shadowFloor = lerp(0.04, 0.08, snowPresence);
                half directLight = diffuseTerm * lerp(shadowFloor, 1.0, shadow);

                // Warm luminous forward subsurface scatter on backlit powder ridges & sastrugi lips
                half backRim = pow(saturate(dot(V, -L)), 3.8) * (1.0 - saturate(dot(geoN, V)));
                half crestLight = saturate(0.55 + 0.90 * macroDrift);
                half sss = backRim * snowPresence * (1.0 - iceW) * shadow * lerp(0.32, 0.12, groomedW) * crestLight;

                // Clean grazing specular sheen (reveals slope rollovers, groomed shimmer & wind glaze!)
                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow;

                // Delicate pinprick sunlit micro-crystal snow sparkles (crisp, natural, non-blotchy)
                half sparkle = 0.0;
                if (_SparkleStrength > 0.01 && dist < 52.0 && effectiveRock < 0.35 && shadow > 0.35)
                {
                    float2 spUV1 = wp * 2.85 + V.xz * 0.09;
                    half3 f1 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV1).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half g1 = SnowGlint(f1, H, 155.0);
                    half g2 = 0.0;
                    if (_BackcountryShaderTier >= 0.5)
                    {
                        float2 spUV2 = wp * 5.90 - V.xz * 0.06;
                        half3 f2 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV2).xyz * 2.0 - 1.0;
                        g2 = SnowGlint(f2, H, 210.0) * 0.85;
                    }
                    half spDistFade = smoothstep(0.6, 2.8, dist) * (1.0 - smoothstep(16.0, 50.0, dist));
                    half spSurface = lerp(1.20, 0.62, groomedW) * snowPresence;
                    sparkle = (g1 + g2) * spDistFade * spSurface * _SparkleStrength * (0.38 + 0.62 * NdotL) * shadow;
                }

                // Physically informed cool sky ambient + directional snow-ripple & cliff-facet shadow contrast!
                half skyVis = (1.0 - 0.36 * canopy) * lerp(0.86, 1.08, driftHeight) * lerp(0.90, 1.08, microHeight * nearFade + 0.5 * (1.0 - nearFade));
                half shadowSlopeRelief = 0.88 + 0.24 * saturate(dot(N, normalize(half3(-L.x, 0.75, -L.z))));
                half cliffFacetRelief  = 0.70 + 0.62 * saturate(dot(N, normalize(half3(-L.x * 0.65, 0.85, -L.z * 0.65))));
                half ambientRelief = lerp(lerp(1.0, shadowSlopeRelief, 1.0 - shadow), cliffFacetRelief, effectiveRock);
                half3 ambient = EvaluateAlpineAmbientRich(N, L, skyVis) * ambientRelief;
                half3 snowShadowTint = lerp(half3(1.0, 1.0, 1.0), half3(0.92, 0.98, 1.08), (1.0 - shadow) * snowPresence * 0.60);

                // Subtle macro atmospheric sun variation (gentle 6% alpine light play, zero blotchy dark clouds!)
                half macroSunPlay = 1.0 - 0.06 * smoothstep(0.35, 0.75, BackcountryNoise(wp * 0.0014 + _Time.y * 0.0008));

                half3 direct = sunColor * (albedo * (directLight + sss) + (spec * 1.15 + sparkle * 2.8)) * macroSunPlay;
                half3 rgb = albedo * ambient * snowShadowTint + direct;

                // Crisp sky reflection on glazed glacier ice patches
                if (iceW > 0.01)
                {
                    half fresnel = 0.08 + 0.92 * pow(1.0 - saturate(dot(N, V)), 3.6);
                    half3 reflected = EvaluateAlpineSky(reflect(-V, N), L);
                    rgb = lerp(rgb, reflected, iceW * fresnel * lerp(0.68, 0.20, iceScrape));
                }

                // Analytical height-integrated Rayleigh & alpine valley mist aerial perspective
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                // Subtle volumetric sunlight shafts through forest canopies when skiing toward the low morning sun
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                half towardSun = saturate(dot(-V, L));
                if (_BackcountryAtmosIntensity >= 0.72 && _BackcountryShaderTier >= 0.5 && towardSun > 0.56 && dist > 10.0)
                {
                    float reach = min(dist, 82.0);
                    float jitter = InterleavedGradientNoise(p.pos.xy, 0);
                    half visibility = 0.0;
                    [unroll] for (int i = 0; i < 3; i++)
                    {
                        float3 pointWS = _WorldSpaceCameraPos - V * (reach * (i + jitter) * 0.3333);
                        float3 coord = TransformWorldToShadowCoord(pointWS).xyz;
                        visibility += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, coord) * 0.3333;
                    }
                    half haze = smoothstep(10.0, 80.0, reach) * pow(smoothstep(0.56, 1.0, towardSun), 1.6);
                    rgb += sunColor * (0.042 * haze * visibility * _BackcountryAtmosIntensity);
                }
                #endif

                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(position.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
