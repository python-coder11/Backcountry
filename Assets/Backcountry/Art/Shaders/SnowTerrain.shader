Shader "Backcountry/SnowTerrain"
{
    Properties
    {
        _SnowAlbedo ("CC0 Snow Albedo", 2D) = "white" {}
        _SnowMicroNormal ("CC0 Snow Micro Normal", 2D) = "bump" {}
        _SnowMacroNormal ("CC0 Snow Macro Normal", 2D) = "bump" {}
        _CorduroyNormal ("Corduroy Normal", 2D) = "bump" {}
        _IceNormal ("Ice Normal", 2D) = "bump" {}
        _SparkleNoise ("Sparkle Noise", 2D) = "bump" {}
        _RockAlbedo ("CC0 Alpine Cliff Albedo", 2D) = "gray" {}
        _RockNormal ("CC0 Alpine Cliff Normal", 2D) = "bump" {}
        _SparkleStrength ("Sparkle Strength", Range(0, 3)) = 1.45
        _ShadowFadeStart ("Shadow Fade Start", Float) = 210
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
                float3 uv : TEXCOORD0;
                half4 tint : COLOR;
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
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
                half3 t = normalize(cross(half3(0.0, 0.0, 1.0), baseN));
                half3 b = cross(baseN, t);
                return normalize(t * tsN.x + b * tsN.y + baseN * tsN.z);
            }

            void SampleTriplanarCliff(float3 worldPos, half3 worldN, float dist, out half3 rockCol, out half3 rockN)
            {
                half3 blend = pow(abs(worldN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);
                // Dual-scale stratified granite: crisp micro-fractures near + bold alpine strata bands at distance!
                float nearScale = dist > 550.0 ? 0.024 : 0.072;
                float macroScale = 0.0065;
                float2 uvX = worldPos.zy * nearScale;
                float2 uvY = worldPos.xz * nearScale;
                float2 uvZ = worldPos.xy * nearScale;

                half3 colX = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvZ).rgb;
                rockCol = colX * blend.x + colY * blend.y + colZ * blend.z;

                // Secondary macro rock strata bands & dark geological fracture seams (like RDR2 Ref #9!)
                half3 mCol = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, float2(worldPos.x + worldPos.z, worldPos.y * 1.6) * macroScale).rgb;
                float strata = BackcountryFbm(float2(worldPos.x * 0.0035 + worldPos.z * 0.0035, worldPos.y * 0.022));
                float fissure = smoothstep(0.28, 0.72, BackcountryFbm(worldPos.xz * 0.011 + worldPos.y * 0.009));
                rockCol = lerp(rockCol, rockCol * mCol * 2.1, 0.42);
                rockCol *= (0.34 + 0.56 * strata) * (0.68 + 0.45 * fissure);

                // Crisp cool alpine charcoal-slate granite tone (never muddy brown!)
                half lum = dot(rockCol, half3(0.299, 0.587, 0.114));
                rockCol = lerp(half3(lum * 0.86, lum * 0.92, lum * 1.05), rockCol, 0.24);

                half3 nX = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvX), 1.55);
                half3 nY = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvY), 1.55);
                half3 nZ = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvZ), 1.55);
                half3 wnX = half3(worldN.x, nX.y + worldN.y, nX.x + worldN.z);
                half3 wnY = half3(nY.x + worldN.x, worldN.y, nY.y + worldN.z);
                half3 wnZ = half3(nZ.x + worldN.x, nZ.y + worldN.y, worldN.z);
                rockN = normalize(wnX * blend.x + wnY * blend.y + wnZ * blend.z);
            }

            half4 Frag(Pixel p) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 geoN = normalize(p.normal);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                // Silky cubic shadow fade into baked forest canopy shade (p.uv.z) eliminates sudden
                // bright-to-shaded pop-in as the skier descends into shadow range!
                half shadowFade = BackcountryShadowFadeMask(dist);
                half distantCanopyShadow = lerp(1.0, 0.30, saturate(p.uv.z * 1.45));
                half shadow = lerp(sun.shadowAttenuation, distantCanopyShadow, shadowFade);

                half groomedW = saturate(p.tint.r);
                half iceW = saturate(p.tint.g);
                half explicitRock = saturate(p.tint.b);
                half variation = p.tint.a;

                // Realistic snow-and-granite alpine peaks: skip expensive cliff FBM on gentle foreground snow slopes!
                float isFarRange = smoothstep(700.0, 1400.0, dist);
                half rockW = 0.0;
                if (geoN.y < 0.94 || explicitRock > 0.01 || isFarRange > 0.01)
                {
                    float macroBreakup = BackcountryFbm2(p.world.xz * (isFarRange > 0.5 ? 0.0028 : 0.016) + p.world.y * 0.008);
                    float strataLedge = BackcountryFbm2(float2((p.world.x + p.world.z) * 0.0042, p.world.y * 0.024));
                    float ribs = isFarRange > 0.01
                        ? BackcountryNoise(float2((p.world.x - p.world.z * 0.42) * 0.031, p.world.y * 0.009) + strataLedge * 2.1)
                        : 0.5;
                    half rockStart = lerp(0.79, 0.91, isFarRange);
                    half rockEnd   = lerp(0.56, 0.54, isFarRange);
                    half ledge = geoN.y + (macroBreakup - 0.5) * 0.16 + (strataLedge - 0.5) * 0.16;
                    ledge += isFarRange * ((ribs - 0.5) * 0.22 + (macroBreakup - 0.5) * 0.68);
                    half slopeRock = 1.0 - smoothstep(rockEnd, rockStart, ledge);
                    rockW = saturate(max(explicitRock * (1.0 - isFarRange * 0.45), slopeRock) * (1.0 - groomedW * 0.95));
                }

                // Real CC0 Poly Haven photographic anti-tiling rotated dual-scale snow normals + wind-carved sastrugi!
                half nearFade = saturate(1.0 - dist / 125.0);
                half midFade = saturate(1.0 - dist / 560.0);
                float2 uvMicroA = p.world.xz * 0.25;
                float2 uvMicroB = float2(p.world.x * 0.16 - p.world.z * 0.13, p.world.x * 0.13 + p.world.z * 0.16) + 0.43;
                half3 nMicroA = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, uvMicroA), 0.37 * nearFade);
                half3 nMicroB = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, uvMicroB), 0.23 * nearFade);
                half3 nMicro = BlendRNM(nMicroA, nMicroB);
                half3 nMacroA = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, p.world.xz * 0.042), 0.62 * midFade);
                half3 nMacroB = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, float2(p.world.z * 0.015, -p.world.x * 0.015) + 0.37), 0.31);
                half3 snowTS = BlendRNM(BlendRNM(nMacroA, nMacroB), nMicro);

                // Groomed corduroy normal aligned seamlessly along trail spline UV with crisp close-up teeth!
                half cordFade = groomedW * saturate(1.0 - dist / 46.0);
                if (cordFade > 0.01)
                {
                    float2 cordUV = float2(p.uv.x * 0.74, p.uv.y * 0.22);
                    half aa = saturate(1.0 - fwidth(cordUV.x) * 4.2);
                    half3 nCord = UnpackTSNormal(SAMPLE_TEXTURE2D(_CorduroyNormal, sampler_CorduroyNormal, cordUV), 0.57 * cordFade * aa);
                    snowTS = BlendRNM(lerp(snowTS, nMicro, groomedW * 0.58), nCord);
                }

                if (iceW > 0.01)
                {
                    half3 nIce = UnpackTSNormal(SAMPLE_TEXTURE2D(_IceNormal, sampler_IceNormal, p.world.xz * 0.24), 0.85 * nearFade);
                    snowTS = lerp(snowTS, BlendRNM(nMacroB * half3(0.28, 0.28, 1.0), nIce), iceW);
                }

                half3 snowN = ApplyWorldPerturb(geoN, snowTS);

                // Balanced physical snow albedo with anti-tiling dual-scale detail & distinct surface character!
                half snowTexA = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, p.world.xz * 0.16).r;
                half snowTexB = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, uvMicroB * 0.42).r;
                half snowTex = lerp(snowTexA, snowTexB, 0.45);
                half3 powderAlbedo = half3(0.81, 0.84, 0.89) * (0.90 + 0.15 * snowTex);
                half3 groomedAlbedo = half3(0.77, 0.80, 0.86) * (0.92 + 0.11 * snowTex);
                half3 iceAlbedo = half3(0.49, 0.65, 0.82);

                half3 snowAlbedo = lerp(powderAlbedo, groomedAlbedo, groomedW);
                snowAlbedo = lerp(snowAlbedo, iceAlbedo, iceW);
                snowAlbedo *= (0.90 + 0.15 * variation);

                // Seamless distant conifer forest canopy biome shading (beyond active 3D tree distance > 480 m):
                // forested flanks 1–8 km away read as organic snow-dusted pine canopy with natural dappled glades
                // and soft aerial contrast against winding ski trails and open alpine bowls!
                half canopyCov = saturate(p.uv.z);
                half aerialSoften = lerp(1.0, 0.64, smoothstep(1400.0, 4800.0, dist));
                half farForestBlend = smoothstep(420.0, 1020.0, dist) * canopyCov * (1.0 - groomedW * 0.88) * (1.0 - rockW * 0.85);
                if (farForestBlend > 0.01)
                {
                    float macroClump = BackcountryNoise(p.world.xz * 0.014) * 0.45 + BackcountryNoise(p.world.xz * 0.048) * 0.35 + BackcountryNoise(p.world.xz * 0.145) * 0.20;
                    half canopyPatch = smoothstep(0.26, 0.76, macroClump + canopyCov * 0.24);
                    half3 deepPine = half3(0.11, 0.175, 0.145);
                    half3 snowCrown = half3(0.46, 0.52, 0.56);
                    half3 evergreenCol = lerp(deepPine, snowCrown, smoothstep(0.36, 0.84, macroClump));
                    snowAlbedo = lerp(snowAlbedo, evergreenCol, farForestBlend * canopyPatch * 0.78 * aerialSoften);
                }

                if (cordFade > 0.01)
                {
                    float cordPhase = p.uv.x * 0.74 * 12.0 * 6.2831853;
                    half aa = saturate(1.0 - fwidth(cordPhase) * 0.35);
                    snowAlbedo *= 1.0 + 0.038 * cos(cordPhase) * cordFade * aa;
                }

                // Wind scour exposes irregular polished patches between drifts.
                half scour = smoothstep(0.26, 0.75, BackcountryNoise(p.world.xz * float2(0.75, 0.22))
                                              + (snowTex - 0.5) * 0.34);
                half snowRoughness = lerp(0.79, 0.55, groomedW) - 0.12 * scour;
                snowRoughness = lerp(snowRoughness, lerp(0.36, 0.14, scour), iceW);
                half snowF0 = lerp(0.035, 0.052, iceW);

                half3 albedo = snowAlbedo;
                half3 N = snowN;
                half roughness = snowRoughness;
                half f0 = snowF0;
                if (rockW > 0.01)
                {
                    half3 rockCol, rockN;
                    SampleTriplanarCliff(p.world, geoN, dist, rockCol, rockN);
                    // Snow catches horizontal alpine rock ledges while vertical faces stay dark dramatic granite!
                    half ledgeSnow = smoothstep(0.70, 0.89, rockN.y) * (1.0 - explicitRock * 0.35);
                    half effRock = saturate(rockW * (1.0 - ledgeSnow * 0.76));
                    albedo = lerp(snowAlbedo, rockCol, effRock);
                    N = normalize(lerp(snowN, rockN, effRock));
                    roughness = lerp(snowRoughness, 0.88, effRock);
                    f0 = lerp(snowF0, 0.035, effRock);
                    rockW = effRock;
                }

                // Balanced high-contrast golden alpine sun + luminous cobalt shadow fill + backlit snow SSS!
                half3 sunColor = AlpineSun;
                half NdotL = saturate(dot(N, L));
                half wrap = lerp(0.14, 0.02, rockW);
                half diffuseTerm = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half directLight = diffuseTerm * lerp(0.10, 1.0, shadow);

                // Warm golden backlit subsurface scatter on powder crests when looking toward the low sun!
                half rim = pow(saturate(dot(V, -L)), 4.0) * (1.0 - saturate(dot(geoN, V)));
                half sss = rim * (1.0 - rockW) * (1.0 - iceW) * shadow * lerp(0.38, 0.17, groomedW);
                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow * 1.15;

                // Crisp sunlit micro-crystal snow sparkles (like Reference Image 3!)
                half sparkle = 0.0;
                if (_SparkleStrength > 0.01 && dist < 56.0 && rockW < 0.4 && shadow > 0.35)
                {
                    float2 spUV1 = p.world.xz * 2.45 + V.xz * 0.10;
                    float2 spUV2 = p.world.xz * 5.20 - V.xz * 0.07;
                    half3 f1 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV1).xyz * 2.0 - 1.0;
                    half3 f2 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV2).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half g1 = SnowGlint(f1, H, 120.0);
                    half g2 = SnowGlint(f2, H, 165.0);
                    half spDistFade = smoothstep(0.8, 3.2, dist) * (1.0 - smoothstep(18.0, 54.0, dist));
                    half spSurface = lerp(1.15, 0.72, groomedW) * (1.0 - rockW);
                    sparkle = (g1 + g2 * 0.9) * spDistFade * spSurface * _SparkleStrength * (0.35 + 0.65 * NdotL) * shadow;
                }

                half3 ambient = EvaluateAlpineAmbient(N) * (1.0 - 0.56 * p.uv.z);
                half cloudShade = smoothstep(0.34, 0.70, BackcountryNoise(p.world.xz * 0.004 + _Time.y * 0.002));
                half3 direct = sunColor * (albedo * (directLight + sss) + (spec + sparkle * 2.4))
                             * (1.0 - cloudShade * 0.32);
                half3 rgb = albedo * ambient + direct;
                if (iceW > 0.01)
                {
                    half fresnel = pow(1.0 - saturate(dot(N, V)), 4.0);
                    half3 reflected = EvaluateAlpineHorizon(reflect(-V, N), L);
                    rgb = lerp(rgb, reflected, iceW * fresnel * (0.24 + 0.46 * scour));
                }

                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                // Sunlight scattered by mist between the camera and snow, occluded by passing trees.
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                half towardSun = saturate(dot(-V, L));
                if (_BackcountryAtmosIntensity >= 0.85 && towardSun > 0.58 && dist > 10.0)
                {
                    float reach = min(dist, 84.0);
                    float jitter = InterleavedGradientNoise(p.pos.xy, 0);
                    half visibility = 0;
                    [unroll] for (int i = 0; i < 3; i++)
                    {
                        float3 pointWS = _WorldSpaceCameraPos - V * (reach * (i + jitter) * 0.3333);
                        float3 coord = TransformWorldToShadowCoord(pointWS).xyz;
                        visibility += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, coord) * 0.3333;
                    }
                    half haze = smoothstep(10.0, 84.0, reach) * smoothstep(0.58, 1.0, towardSun);
                    rgb += AlpineSun * (0.055 * haze * visibility * _BackcountryAtmosIntensity);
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
