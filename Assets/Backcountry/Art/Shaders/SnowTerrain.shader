Shader "Backcountry/SnowTerrain"
{
    Properties
    {
        _SnowMicroNormal ("Snow Micro Normal", 2D) = "bump" {}
        _SnowMacroNormal ("Snow Macro Normal", 2D) = "bump" {}
        _CorduroyNormal ("Corduroy Normal", 2D) = "bump" {}
        _IceNormal ("Ice Normal", 2D) = "bump" {}
        _SparkleNoise ("Sparkle Noise", 2D) = "bump" {}
        _RockAlbedo ("Alpine Rock Albedo", 2D) = "gray" {}
        _RockNormal ("Alpine Rock Normal", 2D) = "bump" {}
        _SparkleStrength ("Sparkle Strength", Range(0, 2)) = 0.85
        _ShadowFadeStart ("Shadow Fade Start", Float) = 190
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
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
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
                // Construct stable tangent frame on terrain surface (X-right, Z-downhill)
                half3 t = normalize(cross(half3(0.0, 0.0, 1.0), baseN));
                half3 b = cross(baseN, t);
                return normalize(t * tsN.x + b * tsN.y + baseN * tsN.z);
            }

            void SampleTriplanarRock(float3 worldPos, half3 worldN, out half3 rockCol, out half3 rockN)
            {
                half3 blend = pow(abs(worldN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);
                float scale = 0.085;
                float2 uvX = worldPos.zy * scale;
                float2 uvY = worldPos.xz * scale;
                float2 uvZ = worldPos.xy * scale;

                half3 colX = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvZ).rgb;
                rockCol = colX * blend.x + colY * blend.y + colZ * blend.z;

                // Second larger strata variation to eliminate cliff tiling
                float2 uvMacro = worldPos.xz * 0.015 + worldPos.y * 0.022;
                half macro = SAMPLE_TEXTURE2D(_RockAlbedo, sampler_RockAlbedo, uvMacro).r;
                rockCol *= (0.76 + 0.48 * macro);

                half3 nX = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvX), 1.15);
                half3 nY = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvY), 1.15);
                half3 nZ = UnpackTSNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, uvZ), 1.15);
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
                half shadowFade = saturate((dist - _ShadowFadeStart) / max(1.0, _ShadowFadeRange));
                half shadow = lerp(sun.shadowAttenuation, 1.0, shadowFade);

                // Decode zone weights from vertex color
                half groomedW = saturate(p.tint.r);
                half iceW = saturate(p.tint.g);
                half explicitRock = saturate(p.tint.b);
                half variation = p.tint.a;

                // Automatic cliff/rock exposure on steep slopes (> ~39-50 deg) modulated by macro breakup
                float macroBreakup = BackcountryNoise(p.world.xz * 0.045 + p.world.y * 0.03);
                float strataLedge = BackcountryFbm(float2(p.world.x * 0.018 + p.world.z * 0.018, p.world.y * 0.042));
                half slopeRock = smoothstep(0.76, 0.54, geoN.y + (macroBreakup - 0.5) * 0.16 + (strataLedge - 0.5) * 0.14);
                half rockW = saturate(max(explicitRock * 0.85, slopeRock) * (1.0 - groomedW * 0.92));

                // Dual-scale snow normals (eliminates tiling from 0.5m to 4000m)
                half nearFade = saturate(1.0 - dist / 95.0);
                half midFade = saturate(1.0 - dist / 420.0);
                half3 nMicro = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMicroNormal, sampler_SnowMicroNormal, p.world.xz * 0.42), 0.52 * nearFade);
                half3 nMacroA = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, p.world.xz * 0.038), 0.62 * midFade);
                half3 nMacroB = UnpackTSNormal(SAMPLE_TEXTURE2D(_SnowMacroNormal, sampler_SnowMacroNormal, float2(p.world.z * 0.017, -p.world.x * 0.017) + 0.37), 0.38);
                half3 snowTS = BlendRNM(BlendRNM(nMacroA, nMacroB), nMicro);

                // Groomed corduroy normal aligned smoothly along trail spline UV
                half cordFade = groomedW * saturate(1.0 - dist / 34.0);
                if (cordFade > 0.01)
                {
                    float2 cordUV = float2(p.uv.x * 0.72, p.uv.y * 0.22);
                    half aa = saturate(1.0 - fwidth(cordUV.x) * 4.5);
                    half3 nCord = UnpackTSNormal(SAMPLE_TEXTURE2D(_CorduroyNormal, sampler_CorduroyNormal, cordUV), 0.78 * cordFade * aa);
                    // Groomed snow has flatter macro wind drift, sharper corduroy
                    snowTS = BlendRNM(lerp(snowTS, nMicro, groomedW * 0.55), nCord);
                }

                // Icy scraped hardpack normal
                if (iceW > 0.01)
                {
                    half3 nIce = UnpackTSNormal(SAMPLE_TEXTURE2D(_IceNormal, sampler_IceNormal, p.world.xz * 0.24), 0.65 * nearFade);
                    snowTS = lerp(snowTS, BlendRNM(nMacroB * half3(0.35, 0.35, 1.0), nIce), iceW);
                }

                half3 snowN = ApplyWorldPerturb(geoN, snowTS);

                // Photographic alpine snow albedos (linear space — neutral bright snow, never flat cyan)
                half3 powderAlbedo = half3(0.84, 0.87, 0.91);
                half3 groomedAlbedo = half3(0.80, 0.84, 0.89);
                half3 iceAlbedo = half3(0.56, 0.68, 0.79);

                half3 snowAlbedo = lerp(powderAlbedo, groomedAlbedo, groomedW);
                snowAlbedo = lerp(snowAlbedo, iceAlbedo, iceW);
                // Subtle natural tonal variation from wind compaction & drifts
                snowAlbedo *= (0.93 + 0.11 * variation + 0.05 * macroBreakup);

                // Subtle corduroy micro-occlusion in troughs so groomed lanes read cleanly
                if (cordFade > 0.01)
                {
                    float cordPhase = p.uv.x * 0.72 * 12.0 * 6.2831853;
                    half aa = saturate(1.0 - fwidth(cordPhase) * 0.35);
                    snowAlbedo *= 1.0 + 0.026 * cos(cordPhase) * cordFade * aa;
                }

                half snowRoughness = lerp(0.80, 0.52, groomedW);
                snowRoughness = lerp(snowRoughness, 0.20, iceW);
                half snowF0 = lerp(0.032, 0.048, iceW);

                // Blend triplanar alpine granite on steep rock faces
                half3 albedo = snowAlbedo;
                half3 N = snowN;
                half roughness = snowRoughness;
                half f0 = snowF0;
                if (rockW > 0.01)
                {
                    half3 rockCol, rockN;
                    SampleTriplanarRock(p.world, geoN, rockCol, rockN);
                    // Snow dusting catches upward-facing rock ledges
                    half ledgeSnow = smoothstep(0.68, 0.88, rockN.y) * (1.0 - explicitRock * 0.45);
                    half effRock = saturate(rockW * (1.0 - ledgeSnow * 0.72));
                    albedo = lerp(snowAlbedo, rockCol, effRock);
                    N = normalize(lerp(snowN, rockN, effRock));
                    roughness = lerp(snowRoughness, 0.88, effRock);
                    f0 = lerp(snowF0, 0.035, effRock);
                    rockW = effRock;
                }

                // Physically plausible alpine sun + wrap subsurface scatter + sky hemisphere ambient
                half3 sunColor = half3(1.48, 1.38, 1.22);
                half NdotL = saturate(dot(N, L));
                // Snow subsurface scatter softens terminator and lifts sunlit ridges
                half wrap = lerp(0.22, 0.04, rockW);
                half diffuseTerm = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half directLight = diffuseTerm * lerp(0.32, 1.0, shadow);
                // Crisp grazing/back-scatter snow translucency
                half sss = pow(saturate(dot(V, -L + N * 0.45)), 3.0) * (1.0 - rockW) * shadow * 0.16;

                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow;

                // Subtle, physically-motivated crystalline snow micro-glint (only in direct sun, near camera)
                half sparkle = 0.0;
                if (_SparkleStrength > 0.01 && dist < 48.0 && rockW < 0.5 && shadow > 0.25)
                {
                    float2 spUV1 = p.world.xz * 2.15 + V.xz * 0.08;
                    float2 spUV2 = p.world.xz * 4.70 - V.xz * 0.06;
                    half3 f1 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV1).xyz * 2.0 - 1.0;
                    half3 f2 = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, spUV2).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half g1 = pow(saturate(dot(normalize(f1), H)), 140.0);
                    half g2 = pow(saturate(dot(normalize(f2), H)), 180.0);
                    half spDistFade = smoothstep(1.2, 4.0, dist) * (1.0 - smoothstep(16.0, 46.0, dist));
                    half spSurface = lerp(1.0, 0.65, groomedW) * (1.0 - iceW * 0.5) * (1.0 - rockW);
                    sparkle = (g1 + g2 * 0.8) * spDistFade * spSurface * _SparkleStrength * NdotL * shadow;
                }

                // Hemisphere ambient with cool alpine sky shadow fill
                half3 ambient = EvaluateAlpineAmbient(N);
                // Slightly deepen crevices/shadow contrast naturally
                half3 direct = sunColor * (albedo * (directLight + sss) + (spec + sparkle * 1.4));
                half3 rgb = albedo * ambient + direct;

                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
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
