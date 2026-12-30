Shader "Backcountry/ConiferFoliage"
{
    Properties
    {
        _BaseMap ("Branch Albedo (RGBA)", 2D) = "white" {}
        _NormalMap ("Branch Normal", 2D) = "bump" {}
        _SnowMask ("Branch Snow Mask (R=Clump, GB=Slope, A=AO)", 2D) = "black" {}
        _SnowNormal ("Alpine Snow Micro Normal", 2D) = "bump" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.9)) = 0.40
        _WindStrength ("Wind Sway", Range(0, 0.3)) = 0.055
        _SnowStrength ("Foliage Snow Load", Range(0, 1.6)) = 1.08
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
                if (dot(toCamV, toCamV) < 21025.0) // Skip vertex wind sway beyond 145 m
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

                // Distance-gate high-frequency tangent normal & snow micro-grain fetches past 80 m
                half3 needleN = isFrontFace ? baseN : -baseN;
                half3 snowN = normalize(baseN + half3(0.0, 0.22, 0.0));
                if (nearFade > 0.01)
                {
                    half3 T = normalize(p.tangent.xyz);
                    half3 B = cross(baseN, T) * p.tangent.w;
                    half2 needleSlope = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xy * 2.0 - 1.0;
                    needleN = normalize(baseN + (T * needleSlope.x - B * needleSlope.y) * (0.34 * nearFade));
                    if (!isFrontFace) needleN = -needleN;

                    half2 slope = mask.gb * 2.0 - 1.0;
                    half2 grain = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.65).xy * 2.0 - 1.0;
                    snowN = normalize(baseN + half3(0.0, 0.20, 0.0) + (T * slope.x + B * slope.y) * (0.85 * nearFade)
                                    + half3(grain.x, 0.0, grain.y) * (0.10 * nearFade));
                }

                // Broad, organic snow cushions along inner boughs (replaces polka-dot 6.2/m noise holes!)
                // while keeping spiky dark spruce needle tips & branch undersides cleanly exposed!
                half drift = nearFade > 0.01 ? BackcountryNoise(p.world.xz * 0.95 + p.world.y * 0.55) : 0.52;
                half exposure = p.color.b * instSnow * _SnowStrength * (0.78 + 0.36 * drift);
                half top = isFrontFace ? smoothstep(0.02, 0.72, baseN.y) : 0.0;
                half load = mask.r * exposure * top;
                half snowW = smoothstep(0.24, 0.74, load);
                half frost = smoothstep(0.06, 0.36, load) * (1.0 - snowW);

                // Authentic subalpine Engelmann spruce / subalpine fir needle coloration:
                // rich living deep conifer green with natural warm sun-touched foliage variation (never crushed black-teal!)
                half3 pineCol = (tex.rgb * half3(1.18, 1.38, 1.06) + half3(0.018, 0.036, 0.024))
                              * treeTint * (0.72 + 0.38 * p.color.a);
                pineCol += half3(0.16, 0.20, 0.24) * frost;

                // Match calibrated alpine snow reflectance cleanly across terrain, rocks, and conifers
                half3 snowCol = half3(0.875, 0.900, 0.935) * (0.91 + 0.09 * mask.r);
                half3 albedo = lerp(pineCol, snowCol, snowW);
                half3 N = normalize(lerp(needleN, snowN, snowW));
                half ao = lerp(0.56, 1.0, p.color.g) * lerp(0.74, 1.0, mask.a);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, lerp(0.46, 0.78, snowW), BackcountryShadowFadeMask(dist));

                half3 sunColor = AlpineSun;
                half wrap = lerp(0.32, 0.28, snowW);
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half direct = ndotl * lerp(0.16, 1.0, shadow);

                // Luminous backlit translucency: warm sunlit conifer needle glow + bright soft snow rim SSS!
                half backAmt = dist < 160.0 ? pow(saturate(dot(V, -L + N * 0.30)), 2.6) * shadow : 0.0;
                half3 needleTrans = half3(0.14, 0.24, 0.09) * (0.34 * backAmt * ao);
                half3 snowSss     = half3(0.92, 0.94, 0.98) * (0.20 * backAmt * ao);
                half3 transCol    = lerp(needleTrans, snowSss, snowW);

                half spec = dist < 130.0
                    ? GGXSpecular(N, V, L, lerp(0.76, 0.58, snowW), 0.038) * saturate(dot(N, L)) * shadow * lerp(0.28, 0.95, snowW) * saturate((130.0 - dist) * 0.03)
                    : 0.0;

                // Strong upward snowpack indirect bounce keeps foliage undersides natural & atmospheric!
                half3 ambient = EvaluateAlpineAmbientRich(N, L, ao);
                half3 snowShadowTint = lerp(half3(1.0, 1.0, 1.0), half3(0.94, 0.99, 1.06), (1.0 - shadow) * snowW * 0.45);
                half3 rgb = albedo * (ambient * snowShadowTint + sunColor * direct) + sunColor * (transCol + spec);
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
