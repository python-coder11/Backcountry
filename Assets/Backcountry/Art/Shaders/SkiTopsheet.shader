Shader "Backcountry/SkiTopsheet"
{
    Properties
    {
        [PerRendererData] _SkiFlex ("Ski flex", Float) = 0
        [PerRendererData] _SnowCover ("Accumulation", Float) = 0.1
        [PerRendererData] _PowderOffset ("Powder offset", Float) = 0
        _BaseMap ("Ski Topsheet Graphic", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #include "SkiFlex.hlsl"
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            float _PowderOffset, _SnowCover;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Pixel { float4 pos : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; float2 uv : TEXCOORD2; };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(FlexSki(v.pos.xyz));
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 N = normalize(p.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv).rgb;
                // Snow catches at the edges and in front of the toe piece. Keep it fixed to the ski.
                float2 uv = p.uv * float2(7.0, 92.0) + _PowderOffset;
                half edge = smoothstep(0.24, 0.50, abs(p.uv.x - 0.5));
                half buildup = edge * 0.31 + 0.18 * saturate(1.0 - abs(p.uv.y - 0.60) * 5.0);
                half coarse = BackcountryNoise(uv);
                half fine = lerp(BackcountryNoise(uv * 3.85), 0.5, saturate(length(fwidth(uv)) * 1.8));
                half powder = smoothstep(0.83, 1.09, coarse * 0.63 + fine * 0.37 + buildup + _SnowCover * .28);
                powder *= saturate((9.0 - dist) * 0.25);
                albedo = lerp(albedo, half3(0.78,0.87,0.99), powder);
                albedo *= 1.0 - .28 * saturate(1.0 - abs(p.uv.y - .48) * 5.2);
                half ndotl = saturate(dot(N, L));
                half diff = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.22, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, 0.22, 0.05) * ndotl * shadow * 1.4;
                half3 R = reflect(-V, N);
                half3 envRefl = EvaluateAlpineSky(R, L) * pow(1.0 - saturate(dot(N, V)), 3.2) * 0.35;

                half3 sunColor = half3(1.88, 1.68, 1.42);
                half3 rgb = albedo * (EvaluateAlpineAmbient(N) + sunColor * diff) + (sunColor * spec + envRefl) * (1.0 - powder);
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
            #include "SkiFlex.hlsl"
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(FlexSki(position.xyz));
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
