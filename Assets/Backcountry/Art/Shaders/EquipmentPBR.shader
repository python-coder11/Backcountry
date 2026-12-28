Shader "Backcountry/EquipmentPBR"
{
    Properties
    {
        _FabricNoise ("Micro Weave Normal", 2D) = "bump" {}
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

            TEXTURE2D(_FabricNoise); SAMPLER(sampler_FabricNoise);

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // RGB = albedo, A = smoothness (0.18 matte Gore-Tex .. 0.94 iridium lens)
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 N = normalize(p.normal);

                // Subtle micro fabric weave on matte apparel (suppressed on glossy goggles/skis)
                half smoothness = saturate(p.color.a > 0.01 ? p.color.a : 0.35);
                half roughness = saturate(1.0 - smoothness);
                if (smoothness < 0.55 && dist < 14.0)
                {
                    half3 fn = SAMPLE_TEXTURE2D(_FabricNoise, sampler_FabricNoise, p.uv * 16.0).xyz * 2.0 - 1.0;
                    N = normalize(N + fn * 0.08 * (1.0 - dist / 14.0));
                }

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                half3 albedo = p.color.rgb;
                // High smoothness (>0.82) corresponds to brushed steel ski edges & iridium goggle lens
                half metallic = smoothstep(0.80, 0.92, smoothness) * 0.65;
                half3 f0 = lerp(half3(0.04, 0.04, 0.04), albedo * 1.15, metallic);
                half3 diffAlbedo = albedo * (1.0 - metallic);

                half NdotL = saturate(dot(N, L));
                half diffuse = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.28, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, max(0.08, roughness), max(f0.r, max(f0.g, f0.b))) * NdotL * shadow;

                // Subtle alpine sky reflection on glossy goggles, helmet & lacquered skis
                half3 R = reflect(-V, N);
                half3 envRefl = EvaluateAlpineSky(R, L) * pow(1.0 - saturate(dot(N, V)), 3.0) * smoothness * 0.38;
                // Subtle cloth grazing rim sheen on Gore-Tex shell
                half clothRim = pow(1.0 - saturate(dot(N, V)), 4.0) * (1.0 - smoothness) * 0.08;

                half3 ambient = EvaluateAlpineAmbient(N);
                half3 sunColor = half3(1.44, 1.35, 1.20);
                half3 rgb = diffAlbedo * (ambient + sunColor * diffuse)
                          + sunColor * spec * lerp(half3(1, 1, 1), albedo, metallic)
                          + envRefl * lerp(half3(0.6, 0.65, 0.72), albedo, metallic)
                          + ambient * clothRim;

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
