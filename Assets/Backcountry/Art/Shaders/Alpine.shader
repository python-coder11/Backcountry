Shader "Backcountry/Alpine"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            #pragma multi_compile_local _ DISTANT_PINES
            float _BackcountryTreeRange;
            struct Vertex { float4 pos:POSITION; float3 normal:NORMAL; half4 tint:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 tint:COLOR; };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                #if defined(DISTANT_PINES)
                float d = distance(_WorldSpaceCameraPos, o.world);
                float grown = smoothstep(_BackcountryTreeRange - 105, _BackcountryTreeRange + 65, d);
                o.world.y -= (1 - grown) * v.tint.a * 20;
                #endif
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tint = v.tint;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                #if defined(DISTANT_PINES)
                return half4(ApplyAlpineAtmosphere(p.tint.rgb, p.world, GetMainLight().direction), 1);
                #else
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half3 N = normalize(p.normal);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                half3 albedo = p.tint.rgb;
                half ndotl = saturate(dot(N, L));
                half diffuse = saturate((dot(N, L) + 0.10) / 1.10) * lerp(0.30, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, 0.42, 0.04) * ndotl * shadow;

                half3 ambient = EvaluateAlpineAmbient(N);
                half3 sunColor = half3(1.42, 1.33, 1.18);
                half3 rgb = albedo * (ambient + sunColor * diffuse) + sunColor * spec * 0.75;

                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position:POSITION, float3 normal:NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(position.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
