Shader "Backcountry/ConiferSnow"
{
    Properties
    {
        _SnowNormal ("CC0 Snow Normal", 2D) = "bump" {}
        _SparkleNoise ("Sparkle Noise", 2D) = "bump" {}
        _WindStrength ("Wind Sway", Range(0, 0.3)) = 0.055
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _WindStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
                UNITY_DEFINE_INSTANCED_PROP(half, _LodFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            float3 SnowPosition(float3 position, half4 color, half snowLoad)
            {
                // Shrubs and logs have no drift depth. Sink lighter loads into the needles.
                if (color.b < 0.9 && snowLoad > 0.01)
                    position.y += color.b * (snowLoad - 1.0) * 0.55;
                float3 world = TransformObjectToWorld(position);
                float phase = _Time.y * 1.15 + world.x * 0.17 + world.z * 0.13;
                float gust = sin(phase) + 0.42 * sin(phase * 2.3 + world.y * 0.35);
                world.x += gust * _WindStrength * color.r;
                world.z += cos(phase * 0.85) * _WindStrength * 0.6 * color.r;
                return world;
            }
        ENDHLSL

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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_SnowNormal);   SAMPLER(sampler_SnowNormal);
            TEXTURE2D(_SparkleNoise); SAMPLER(sampler_SparkleNoise);


            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR; // Flex, ambient light, drift depth, coverage
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 aoRim : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = SnowPosition(v.pos.xyz, v.color, UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams).a);
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.aoRim = v.color.gab;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half instSnow = inst.a > 0.01 ? inst.a : 0.90;

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                float nEdge = BackcountryFbm2(p.world.xz * 3.8 + p.world.y * 2.1);
                float nFine = dist < 90.0 ? BackcountryNoise(p.world.xz * 29.5 - p.world.y * 18.2) : 0.5;
                half rim = p.aoRim.y;
                half clumpKeep = rim * (0.72 + 0.35 * instSnow) + (nEdge - 0.46) * 0.48 + (nFine - 0.5) * 0.22;
                if (p.aoRim.z > 0.9) clip(clumpKeep - 0.30);

                half3 N = normalize(p.normal);
                half nearFade = saturate(1.0 - dist / 85.0);
                if (nearFade > 0.01)
                {
                    half3 nTex = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.52 + p.world.y * 0.25).xyz * 2.0 - 1.0;
                    N = normalize(N + half3(nTex.x * 0.32, nTex.y * 0.16, nTex.y * 0.32) * nearFade);
                }

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 0.72, BackcountryShadowFadeMask(dist));

                // Soft sunlit powder snow matching SnowTerrain exposure, cobalt ambient & micro-sparkles
                half3 albedo = half3(0.82, 0.85, 0.90) * (0.60 + 0.44 * nEdge + 0.22 * nFine);
                // Needles caught in the underside of a drift break up the contact line.
                half base = 1.0 - smoothstep(0.05, 0.62, clumpKeep + (nFine - 0.5) * 0.51);
                base *= p.aoRim.z < 0.9 ? 1.0 : 0.0;
                albedo = lerp(albedo, half3(0.08, 0.13, 0.12), base);
                half3 sunColor = AlpineSun;
                half wrap = 0.22;
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half direct = ndotl * lerp(0.16, 1.0, shadow);
                half sss = pow(saturate(dot(V, -L + N * 0.45)), 3.0) * shadow * 0.28;
                half spec = GGXSpecular(N, V, L, 0.62, 0.036) * saturate(dot(N, L)) * shadow;

                half sparkle = 0.0;
                if (dist < 38.0 && shadow > 0.35)
                {
                    half3 sp = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, p.world.xz * 2.8 + V.xz * 0.08).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    sparkle = SnowGlint(sp, H, 125.0) * saturate(1.0 - dist / 38.0) * shadow * 1.2;
                }

                // Slightly darken very rim edges where snow meets shadowed evergreen needles
                half rimAO = lerp(0.76, 1.0, smoothstep(0.30, 0.65, clumpKeep));
                half3 ambient = EvaluateAlpineAmbient(N) * lerp(0.32, 1.04, p.aoRim.x) * rimAO;
                ambient *= lerp(0.48, 1.0, smoothstep(-0.82, 0.18, N.y));
                half3 rgb = albedo * (ambient + sunColor * (direct + sss)) + sunColor * (spec + sparkle);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Atmosphere.hlsl"
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel { float4 pos : SV_POSITION; float3 world : TEXCOORD0; half rim : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = SnowPosition(v.pos.xyz, v.color, UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams).a);
                o.world = world;
                o.pos = TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
                o.rim = v.color.b < 0.9 ? 1.0 : v.color.a;
                return o;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                float nEdge = BackcountryFbm2(p.world.xz * 3.8 + p.world.y * 2.1);
                if (p.rim < 0.99) clip(p.rim + (nEdge - 0.46) * 0.45 - 0.32);
                return 0;
            }
            ENDHLSL
        }
    }
}
