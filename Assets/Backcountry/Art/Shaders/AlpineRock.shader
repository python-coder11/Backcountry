Shader "Backcountry/AlpineRock"
{
    Properties
    {
        _BaseMap ("Rock Albedo", 2D) = "gray" {}
        _NormalMap ("Rock Normal", 2D) = "bump" {}
        _SnowNormal ("Alpine Snow Micro Normal", 2D) = "bump" {}
        _SparkleNoise ("Sparkle Noise", 2D) = "bump" {}
        _SnowCap ("Snow Cap Coverage", Range(0, 1)) = 0.80
        _BaseDrift ("Ground Snow Drift Skirt", Range(0, 1)) = 0.78
        _TriScale ("Triplanar Scale", Float) = 0.28
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_SnowNormal);   SAMPLER(sampler_SnowNormal);
            TEXTURE2D(_SparkleNoise); SAMPLER(sampler_SparkleNoise);

            CBUFFER_START(UnityPerMaterial)
                half _SnowCap;
                half _BaseDrift;
                float _TriScale;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
                UNITY_DEFINE_INSTANCED_PROP(half, _LodFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=crevice AO, G=ledge snow bias, B=collar height (0=ground..1=crest)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.color = v.color;
                return o;
            }

            half3 UnpackTS(float4 s, half strength)
            {
                half3 n;
                n.xy = (s.xy * 2.0 - 1.0) * strength;
                n.z = sqrt(saturate(1.0 - dot(n.xy, n.xy)));
                return n;
            }

            // Ben Golus Whiteout Triplanar Normal Mapping — crisp lighting across all 6 faces
            half3 SampleTriplanarNormalWhiteout(TEXTURE2D_PARAM(tex, samp), float3 wp, half3 geoN, half3 blend, float scale, half strength)
            {
                half3 axisSign = half3(geoN.x < 0 ? -1.0 : 1.0, geoN.y < 0 ? -1.0 : 1.0, geoN.z < 0 ? -1.0 : 1.0);
                float2 uvX = wp.zy * scale;
                float2 uvY = wp.xz * scale;
                float2 uvZ = wp.xy * scale;

                half3 tX = UnpackTS(SAMPLE_TEXTURE2D(tex, samp, uvX), strength);
                half3 tY = UnpackTS(SAMPLE_TEXTURE2D(tex, samp, uvY), strength);
                half3 tZ = UnpackTS(SAMPLE_TEXTURE2D(tex, samp, uvZ), strength);

                half3 nX = half3(geoN.x, tX.y + geoN.y, tX.x * axisSign.x + geoN.z);
                half3 nY = half3(tY.x + geoN.x, geoN.y, tY.y * axisSign.y + geoN.z);
                half3 nZ = half3(tZ.x * axisSign.z + geoN.x, tZ.y + geoN.y, geoN.z);

                return normalize(nX * blend.x + nY * blend.y + nZ * blend.z);
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 tint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                half instSnow = inst.a > 0.01 ? inst.a : 1.0;

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 geoN = normalize(p.normal);

                half3 blend = pow(abs(geoN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);

                // Dual-scale triplanar granite albedo (distance-gated past 220 m for Metal GPU efficiency)
                float nearScale = _TriScale;
                float macroScale = _TriScale * 0.24;
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.zy * nearScale).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xz * nearScale).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xy * nearScale).rgb;
                half3 rockCol = (colX * blend.x + colY * blend.y + colZ * blend.z);

                float strata = BackcountryFbm2(float2((p.world.x + p.world.z) * 0.24, p.world.y * 0.72));
                float fissure = 0.58;
                if (dist < 220.0)
                {
                    half3 mColX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.zy * macroScale + 0.31).rgb;
                    half3 mColZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xy * macroScale + 0.17).rgb;
                    half3 macroCol = lerp(mColX, mColZ, blend.z / max(0.001, blend.x + blend.z));
                    fissure = smoothstep(0.22, 0.74, BackcountryFbm2(p.world.xz * 0.48 + p.world.y * 0.38));
                    rockCol = lerp(rockCol, rockCol * macroCol * 2.05, 0.36);
                }
                rockCol *= (0.50 + 0.54 * strata) * (0.70 + 0.40 * fissure) * tint;

                // Match SnowTerrain high-alpine granite palette (crisp dark charcoal-slate, quartz veins, deep fractures)
                half rockRough = 0.88;
                if (_BaseDrift > 0.05)
                {
                    half lum = dot(rockCol, half3(0.299, 0.587, 0.114));
                    half val = saturate(lum * 0.94 + 0.028);
                    half3 coolSlate  = half3(val * 0.82, val * 0.88, val * 0.99);
                    half3 warmQuartz = rockCol * 0.78 + 0.022;
                    rockCol = lerp(coolSlate, warmQuartz, 0.22 + 0.18 * smoothstep(0.42, 0.80, strata));
                    // Crisp pale quartz veining along fractured strata planes & deeper crack contrast
                    rockCol *= lerp(0.68, 1.14, fissure);
                    rockCol += half3(0.045, 0.050, 0.060) * smoothstep(0.70, 0.92, strata) * fissure;
                    rockRough = lerp(0.94, 0.74, smoothstep(0.45, 0.85, strata));
                }

                // Dual-scale Whiteout triplanar rock normal (sharper chiseled alpine granite facets!)
                half nearFade = saturate(1.0 - dist / 95.0);
                half3 rockN = geoN;
                if (dist < 220.0)
                {
                    rockN = SampleTriplanarNormalWhiteout(TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap),
                        p.world, geoN, blend, nearScale, lerp(0.95, 1.58, nearFade));
                    if (nearFade > 0.05 && _BackcountryShaderTier >= 0.5)
                    {
                        half3 fineN = SampleTriplanarNormalWhiteout(TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap),
                            p.world + 1.37, rockN, blend, nearScale * 3.1, 0.52 * nearFade);
                        rockN = normalize(lerp(rockN, fineN, 0.48));
                    }
                }

                // 1. Natural snow accumulation on upper ledges, crevices & windward shelves
                float snowNoise = BackcountryFbm2(p.world.xz * 0.46 + p.world.y * 0.24);
                float fineBreak = nearFade > 0.01 ? BackcountryNoise(p.world.xz * 1.85 + p.world.y * 1.05) : 0.5;
                half ledgeBias = p.color.g > 0.01 ? p.color.g : 0.75;
                half upScore = rockN.y * 0.70 + geoN.y * 0.30;
                half capSnow = smoothstep(0.43, 0.74, upScore + (snowNoise - 0.45) * 0.28 + (fineBreak - 0.5) * 0.14 + (ledgeBias - 0.65) * 0.14)
                             * _SnowCap * saturate(instSnow);

                // 2. Organic wind-drifted snow pockets nestled at boulder bases (zero pale gray band on vertical walls!)
                half collarH = p.color.b;
                float driftWave = BackcountryFbm2(p.world.xz * 0.58 + 4.2);
                half driftReach = 0.08 + 0.22 * driftWave + 0.14 * saturate(geoN.y);
                half baseDrift = (1.0 - smoothstep(0.01, driftReach, collarH))
                               * smoothstep(-0.15, 0.42, geoN.y + (driftWave - 0.45) * 0.55) * _BaseDrift * saturate(instSnow);

                // Subtle frost/wind-rime dusting catching micro-ledges around snow boundaries
                half rawSnow = saturate(max(capSnow, baseDrift));
                half frostRim = smoothstep(0.14, 0.42, rawSnow + (fineBreak - 0.5) * 0.18) * (1.0 - smoothstep(0.42, 0.68, rawSnow));
                half snowMask = smoothstep(0.32, 0.74, rawSnow);

                // Match SnowTerrain snow normal & calibrated reflectance seamlessly!
                half3 snowN = lerp(geoN, normalize(half3(geoN.x * 0.35, max(0.55, geoN.y + 0.55), geoN.z * 0.35)), baseDrift * 0.55);
                if (nearFade > 0.01)
                {
                    float4 sTex = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.34);
                    half2 sXY = (sTex.xy * 2.0 - 1.0) * (0.55 * nearFade);
                    snowN = normalize(half3(snowN.x + sXY.x, max(0.38, snowN.y), snowN.z + sXY.y));
                }

                half3 snowAlbedo = half3(0.875, 0.900, 0.935) * (0.95 + 0.08 * fineBreak);
                // Wind-rimed crevices lighten subtly near snowline so rock-to-snow boundary looks natural up close
                half3 rimedRock = lerp(rockCol, snowAlbedo * 0.92, frostRim * 0.42);
                half3 albedo = lerp(rimedRock, snowAlbedo, snowMask);
                half3 N = normalize(lerp(rockN, snowN, snowMask));
                half roughness = lerp(rockRough, 0.66, snowMask);
                half f0 = lerp(0.036, 0.038, snowMask);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 0.80, BackcountryShadowFadeMask(dist));

                half3 sunColor = AlpineSun;
                half NdotL = saturate(dot(N, L));
                half wrap = lerp(0.03, 0.16, snowMask);
                half direct = saturate((dot(N, L) + wrap) / (1.0 + wrap)) * lerp(0.06, 1.0, shadow);
                half sss = pow(saturate(dot(V, -L + N * 0.40)), 3.2) * snowMask * shadow * 0.24;
                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow * lerp(0.60, 1.05, snowMask);

                // Crisp sunlit micro-crystal snow sparkles on rock snow caps up close
                half sparkle = 0.0;
                if (snowMask > 0.45 && dist < 42.0 && shadow > 0.35)
                {
                    half3 sp = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, p.world.xz * 2.8 + V.xz * 0.08).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half glint = SnowGlint(sp, H, 155.0);
                    sparkle = glint * snowMask * saturate(1.0 - dist / 42.0) * shadow * 1.5;
                }

                // Subtle ground-contact AO right at base skirt (grounds boulders even when SSAO is off in Performance mode!)
                half baseContactAO = lerp(0.84, 1.0, smoothstep(0.0, 0.16, collarH));
                half ao = lerp(0.62, 1.0, p.color.r > 0.01 ? p.color.r : 0.85) * lerp(baseContactAO, 1.0, baseDrift * 0.72);
                half3 ambient = EvaluateAlpineAmbientRich(N, L, lerp(ao, 0.92 + 0.08 * ao, snowMask));
                half3 snowShadowTint = lerp(half3(1.0, 1.0, 1.0), half3(0.95, 0.99, 1.05), (1.0 - shadow) * snowMask * 0.48);

                half3 rgb = albedo * (ambient * snowShadowTint + sunColor * (direct + sss)) + sunColor * (spec + sparkle);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Back
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(Vertex v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
