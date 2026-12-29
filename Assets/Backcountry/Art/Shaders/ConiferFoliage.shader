Shader "Backcountry/ConiferFoliage"
{
    Properties
    {
        _BaseMap ("Branch Albedo (RGBA)", 2D) = "white" {}
        _NormalMap ("Branch Normal", 2D) = "bump" {}
        _SnowMask ("Branch Snow Mask (R=Clump, GB=Slope, A=AO)", 2D) = "black" {}
        _SnowNormal ("CC0 Snow Micro Normal", 2D) = "bump" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.9)) = 0.40
        _WindStrength ("Wind Sway", Range(0, 0.3)) = 0.055
        _SnowStrength ("Foliage Snow Load", Range(0, 1.6)) = 1.05
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            AlphaToMask On
            HLSLPROGRAM
            #define _ALPHATEST_ON 1
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);
            TEXTURE2D(_SnowMask);   SAMPLER(sampler_SnowMask);
            TEXTURE2D(_SnowNormal); SAMPLER(sampler_SnowNormal);

            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                float _WindStrength;
                half _SnowStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
                UNITY_DEFINE_INSTANCED_PROP(half, _LodFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=flex, G=crown AO, B=bough snow exposure, A=needle shade var
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 tangent : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                float3 toCamV = _WorldSpaceCameraPos - world;
                if (dot(toCamV, toCamV) < 21025.0) // Skip vertex wind sway beyond 145 m!
                {
                    float phase = _Time.y * 1.15 + world.x * 0.17 + world.z * 0.13;
                    float gust = sin(phase) + 0.42 * sin(phase * 2.3 + world.y * 0.35);
                    world.x += gust * _WindStrength * v.color.r;
                    world.z += cos(phase * 0.85) * _WindStrength * 0.6 * v.color.r;
                }
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tangent = half4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w * GetOddNegativeScale());
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 treeTint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                half instSnow = inst.a > 0.01 ? inst.a : 0.88;

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv);
                half coverage = AlphaClip(tex.a, _Cutoff);
                half4 mask = SAMPLE_TEXTURE2D(_SnowMask, sampler_SnowMask, p.uv);
                half3 baseN = normalize(p.normal);

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half nearFade = saturate(1.0 - dist / 80.0);

                // Distance-gate high-frequency tangent normal & grain fetches (>80 m LOD1/LOD2 skip 2 texture fetches!)
                half3 needleN = isFrontFace ? baseN : -baseN;
                half3 snowN = normalize(baseN + half3(0.0, 0.14, 0.0));
                half pocket = 0.54;
                if (nearFade > 0.01)
                {
                    half3 T = normalize(p.tangent.xyz);
                    half3 B = cross(baseN, T) * p.tangent.w;
                    half2 needleSlope = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xy * 2 - 1;
                    needleN = normalize(baseN + (T * needleSlope.x - B * needleSlope.y) * (0.32 * nearFade));
                    if (!isFrontFace) needleN = -needleN;

                    pocket = BackcountryNoise(p.world.xz * 6.2 + p.world.y * 3.4);
                    half2 slope = mask.gb * 2 - 1;
                    half2 grain = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.72).xy * 2 - 1;
                    snowN = normalize(baseN + half3(0, 0.14, 0) + (T * slope.x + B * slope.y) * (0.95 * nearFade)
                                    + half3(grain.x, 0, grain.y) * (0.12 * nearFade));
                }

                // Shelter and slope determine snow coverage even when the camera moves under a limb.
                half drift = BackcountryNoise(p.world.xz * 1.65 + p.world.y * 0.83);
                half exposure = p.color.b * instSnow * _SnowStrength * (0.75 + 0.5 * drift);
                half top = isFrontFace ? smoothstep(0.04, 0.80, baseN.y) : 0;
                half load = mask.r * exposure * top * (0.26 + 0.92 * pocket);
                half snowW = smoothstep(0.27, 0.92, load);
                half frost = smoothstep(0.04, 0.47, load) * (1.0 - snowW);
                half3 pineCol = (tex.rgb * half3(1.36, 1.22, 1.32) + half3(0.029, 0.045, 0.041))
                              * treeTint * (0.64 + 0.42 * p.color.a);
                pineCol += half3(0.19, 0.23, 0.26) * frost;
                half3 snowCol = half3(0.81, 0.85, 0.90) * (0.85 + 0.15 * mask.r);
                half3 albedo = lerp(pineCol, snowCol, snowW);
                half3 N = normalize(lerp(needleN, snowN, snowW));
                half ao = lerp(0.48, 1.0, p.color.g) * lerp(0.67, 1.0, mask.a);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, lerp(0.50, 0.78, snowW), BackcountryShadowFadeMask(dist));

                half3 sunColor = AlpineSun;
                half wrap = lerp(0.28, 0.34, snowW);
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half direct = ndotl * lerp(0.22, 1.0, shadow);

                // Warm backlit translucency: green spruce glow through thin needles + bright snowy rim SSS!
                half backAmt = pow(saturate(dot(V, -L + N * 0.32)), 2.8) * shadow;
                half3 transCol = lerp(half3(0.18, 0.26, 0.14) * 0.24, half3(0.90, 0.92, 0.96) * 0.19, snowW) * backAmt * ao;
                half spec = GGXSpecular(N, V, L, lerp(0.80, 0.60, snowW), 0.038) * saturate(dot(N, L)) * shadow * snowW;

                half3 ambient = (EvaluateAlpineAmbient(N) + half3(0.11, 0.14, 0.18)) * ao;
                half3 rgb = albedo * (ambient + sunColor * direct) + sunColor * (transCol + spec);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, coverage);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Off
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                float _WindStrength;
                half _SnowStrength;
            CBUFFER_END
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                // Align shadow-pass phase cleanly with forward wind sway (damped amplitude prevents shadow shimmer)
                float phase = _Time.y * 1.15 + world.x * 0.17 + world.z * 0.13;
                float gust = sin(phase);
                world.x += gust * (_WindStrength * 0.35) * v.color.r;
                world.z += cos(phase * 0.85) * (_WindStrength * 0.21) * v.color.r;
                o.pos = TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv).a - max(0.18, _Cutoff * 0.68));
                return 0;
            }
            ENDHLSL
        }
    }
}
