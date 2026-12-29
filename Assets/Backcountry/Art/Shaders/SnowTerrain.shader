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
        _Granite ("CC0 Granite", 2D) = "gray" {}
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
                float4 uv : TEXCOORD0;
                half4 tint : COLOR;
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
                half3 t = normalize(cross(half3(0.0, 0.0, 1.0), baseN));
                half3 b = cross(baseN, t);
                return normalize(t * tsN.x + b * tsN.y + baseN * tsN.z);
            }

            void SampleTriplanarCliff(float3 worldPos, half3 worldN, out half3 rockCol, out half3 rockN)
            {
                half3 blend = pow(abs(worldN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);
                // Offset the strata across faults so a single bed never repeats across a whole cirque.
                float2 faultUV = worldPos.xz + worldPos.y * float2(0.14, -0.21);
                float fault = BackcountryFbm2(faultUV * 0.014);
                float bed = worldPos.y + worldPos.x * 0.23 - worldPos.z * 0.11
                          + 17.0 * fault + 5.0 * smoothstep(0.45, 0.52, fault);
                float2 uvX = float2(worldPos.z, bed) * float2(0.052, 0.081);
                float2 uvY = worldPos.xz * 0.062;
                float2 uvZ = float2(worldPos.x, bed) * float2(0.057, 0.081);

                half3 colX = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvZ).rgb;
                rockCol = colX * blend.x + colY * blend.y + colZ * blend.z;

                float2 seamUV = float2(worldPos.x * 0.79 - worldPos.z * 0.61 + 26 * fault, bed);
                half3 granite = SAMPLE_TEXTURE2D(_Granite, sampler_Granite, seamUV * 0.009).rgb;
                half vein = BackcountryFbm2(seamUV * float2(0.045, 0.018));
                half lum = dot(rockCol, half3(0.30, 0.59, 0.11));
                half mineral = dot(granite, half3(0.30, 0.59, 0.11));
                half value = (0.014 + lum * 0.50 + mineral * 0.75) * (0.40 + vein * 1.18);
                rockCol = value * lerp(half3(0.78, 0.84, 0.94), half3(1.07, 0.96, 0.83), saturate(mineral * 3.6));

                half3 nX = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvX), 1.14);
                half3 nY = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvY), 1.14);
                half3 nZ = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvZ), 1.14);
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
                shadow = min(shadow, 1.0 - 0.87 * saturate(p.uv.w));

                half groomedW = saturate(p.tint.r);
                half iceW = saturate(p.tint.g);
                half explicitRock = saturate(p.tint.b);
                half variation = p.tint.a;

                // Only the non-playable panorama infers exposure. Playable faces share the ski contact mask.
                half rockW = explicitRock;
                if (p.uv.w < 0.0)
                {
                    float ribs = BackcountryFbm2(float2(p.world.x - p.world.z * 0.45, p.world.y * 0.43) * 0.018);
                    rockW = saturate((0.78 - geoN.y) * 2.6 + ribs * 0.76 + explicitRock);
                }

                // Distance-gated CC0 Poly Haven anti-tiling snow normals & sculptural wind-carved sastrugi:
                // softened non-harmonic scales eliminate mid-range granular noise while making rollovers & gullies pop!
                half nearFade = saturate(1.0 - dist / 115.0);
                half midFade = saturate(1.0 - dist / 520.0);
                float2 uvMicroB = float2(p.world.x * 0.13 - p.world.z * 0.11, p.world.x * 0.11 + p.world.z * 0.13) + 0.43;

                half3 snowTS = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, float2(p.world.z * 0.013, -p.world.x * 0.013) + 0.37), 0.27);
                if (midFade > 0.01)
                {
                    half3 nMacroA = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, p.world.xz * 0.037), 0.44 * midFade);
                    snowTS = BlendRNM(nMacroA, snowTS);
                }
                half3 nMicro = half3(0.0, 0.0, 1.0);
                if (nearFade > 0.01)
                {
                    half3 nMicroA = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, p.world.xz * 0.21), 0.27 * nearFade);
                    if (_BackcountryShaderTier >= 0.5)
                    {
                        half3 nMicroB = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, uvMicroB), 0.18 * nearFade);
                        nMicro = BlendRNM(nMicroA, nMicroB);
                    }
                    else
                    {
                        nMicro = nMicroA;
                    }
                    snowTS = BlendRNM(snowTS, nMicro);
                }

                // Weathered former-resort piste texture: broken wind-drifted snow patches interrupt old tracks
                // so trails feel organically abandoned & alpine instead of endless laser-cut factory ribs!
                half cordFade = groomedW * saturate(1.0 - dist / 42.0);
                half weatheredTrack = 0.0;
                if (cordFade > 0.01)
                {
                    half driftCover = smoothstep(0.24, 0.78, BackcountryNoise(p.world.xz * 0.052) * 0.62 + variation * 0.38);
                    weatheredTrack = cordFade * lerp(0.18, 0.68, driftCover);
                    float2 cordUV = float2(p.uv.x * 0.64, p.uv.y * 0.19);
                    half aa = saturate(1.0 - fwidth(cordUV.x) * 4.2);
                    half3 nCord = UnpackTSNormal(SAMPLE_TEXTURE2D(_CorduroyNormal, sampler_CorduroyNormal, cordUV), 0.38 * weatheredTrack * aa);
                    snowTS = BlendRNM(lerp(snowTS, nMicro, groomedW * 0.42 * saturate(2.0 - dist / 22.0)), nCord);
                }

                if (iceW > 0.01 && nearFade > 0.01)
                {
                    half3 nIce = UnpackTSNormal(SAMPLE_TEXTURE2D(_IceNormal, sampler_IceNormal, p.world.xz * 0.24), 0.85 * nearFade);
                    snowTS = lerp(snowTS, BlendRNM(snowTS * half3(0.28, 0.28, 1.0), nIce), iceW);
                }

                half3 snowN = ApplyWorldPerturb(geoN, snowTS);

                // Balanced physical snow albedo with distance-gated dual-scale detail!
                half snowTex = 0.55;
                if (nearFade > 0.01)
                {
                    half snowTexA = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, p.world.xz * 0.16).r;
                    if (_BackcountryShaderTier >= 0.5)
                    {
                        half snowTexB = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, uvMicroB * 0.42).r;
                        snowTex = lerp(snowTexA, snowTexB, 0.45);
                    }
                    else
                    {
                        snowTex = snowTexA;
                    }
                }
                else if (midFade > 0.01)
                {
                    snowTex = SAMPLE_TEXTURE2D(_SnowAlbedo, sampler_SnowAlbedo, p.world.xz * 0.16).r;
                }
                // Subtle slope-aspect tone shift helps convex rollovers and steep plunges read sharply in first person!
                half steepShade = smoothstep(0.95, 0.62, geoN.y);
                half3 powderAlbedo = half3(0.82, 0.85, 0.90) * (0.92 + 0.12 * snowTex);
                half3 groomedAlbedo = half3(0.79, 0.82, 0.88) * (0.93 + 0.09 * snowTex);
                half3 iceAlbedo = half3(0.49, 0.65, 0.82);

                half3 snowAlbedo = lerp(powderAlbedo, groomedAlbedo, groomedW * 0.78);
                snowAlbedo = lerp(snowAlbedo, iceAlbedo, iceW);
                snowAlbedo *= (0.92 + 0.12 * variation);
                // Preserve near-field parallax in flat light with the existing world-space samples.
                snowAlbedo *= 1.0 + (snowTex - .55) * .22 * (1.0 - smoothstep(4.0, 22.0, dist));
                snowAlbedo *= lerp(half3(1.0, 1.0, 1.0), half3(0.94, 0.97, 1.03), steepShade * 0.55);

                // Broken canopy shadows tie the low-detail crowns to the snow below.
                half cover = smoothstep(265.0, 760.0, dist) * saturate(p.uv.z) * (1 - groomedW);
                if (cover > 0.01)
                {
                    half gaps = BackcountryFbm2(p.world.xz * 0.069);
                    half3 pine = lerp(half3(0.047, 0.089, 0.087), half3(0.31, 0.39, 0.44), smoothstep(0.38, 0.78, gaps));
                    snowAlbedo = lerp(snowAlbedo, pine, saturate(cover * 1.16));
                }

                if (weatheredTrack > 0.01)
                {
                    float cordPhase = p.uv.x * 0.64 * 12.0 * 6.2831853;
                    half aa = saturate(1.0 - fwidth(cordPhase) * 0.35);
                    snowAlbedo *= 1.0 + 0.024 * cos(cordPhase) * weatheredTrack * aa;
                }

                // Wind scour exposes irregular polished patches between drifts (distance-gated past 320 m).
                half scour = dist < 320.0
                    ? smoothstep(0.26, 0.75, BackcountryNoise(p.world.xz * float2(0.75, 0.22)) + (snowTex - 0.5) * 0.34)
                    : 0.35;
                half snowRoughness = lerp(0.79, 0.55, groomedW) - 0.12 * scour;
                snowRoughness = lerp(snowRoughness, lerp(0.36, 0.14, scour), iceW);
                half snowF0 = lerp(0.035, 0.052, iceW);

                half3 albedo = snowAlbedo;
                half3 N = snowN;
                half roughness = snowRoughness;
                half f0 = snowF0;
                if (rockW > 0.25)
                {
                    // Preserve the planes of fractured stone under finer normal-map detail.
                    half3 face = normalize(cross(ddy(p.world), ddx(p.world)));
                    face *= dot(face, geoN) < 0 ? -1 : 1;
                    half3 rockCol, rockN;
                    SampleTriplanarCliff(p.world, normalize(lerp(geoN, face, 0.62)), rockCol, rockN);
                    float bed = p.world.y + p.world.x * 0.23 - p.world.z * 0.11;
                    float joints = BackcountryFbm2(float2((p.world.x - p.world.z * 0.51) * 0.34, bed * 0.84));
                    half boundary = rockW + (joints - 0.5) * 0.32 + (0.6 - rockN.y) * 0.13;
                    half aa = clamp(fwidth(boundary) * 0.6, 0.025, 0.14);
                    rockW = smoothstep(0.5 - aa, 0.5 + aa, boundary);
                    albedo = lerp(snowAlbedo, rockCol, rockW);
                    N = normalize(lerp(snowN, rockN, rockW));
                    roughness = lerp(snowRoughness, 0.88, rockW);
                    f0 = lerp(snowF0, 0.035, rockW);
                    iceW *= 1.0 - rockW;
                }
                else rockW = 0;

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

                // Crisp sunlit micro-crystal snow sparkles (1 tap in Performance tier, dual-scale in Balanced+)
                half sparkle = 0.0;
                if (_SparkleStrength > 0.01 && dist < 56.0 && rockW < 0.4 && shadow > 0.35)
                {
                    float2 spUV1 = p.world.xz * 2.45 + V.xz * 0.10;
                    half3 f1 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV1).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half g1 = SnowGlint(f1, H, 120.0);
                    half g2 = 0.0;
                    if (_BackcountryShaderTier >= 0.5)
                    {
                        float2 spUV2 = p.world.xz * 5.20 - V.xz * 0.07;
                        half3 f2 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV2).xyz * 2.0 - 1.0;
                        g2 = SnowGlint(f2, H, 165.0) * 0.9;
                    }
                    half spDistFade = smoothstep(0.8, 3.2, dist) * (1.0 - smoothstep(18.0, 54.0, dist));
                    half spSurface = lerp(1.15, 0.72, groomedW) * (1.0 - rockW);
                    sparkle = (g1 + g2) * spDistFade * spSurface * _SparkleStrength * (0.35 + 0.65 * NdotL) * shadow;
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
