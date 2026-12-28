Shader "Backcountry/SkiTracks"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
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
                // Cross-track profile (u in 0..1): carved trench in center, soft sunlit snow berm at edges
                half across = p.uv.x * 2.0 - 1.0;
                half trench = 1.0 - abs(across);
                half edgeSoft = smoothstep(1.0, 0.72, abs(across));
                half berm = smoothstep(0.45, 0.85, abs(across)) * edgeSoft;

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                // Recessed carved snow trench shading + crisp sunlit snow berm edge
                half3 trenchCol = half3(0.35, 0.49, 0.68);
                half3 bermCol = half3(0.96, 0.98, 1.00);
                half3 albedo = lerp(trenchCol, bermCol, berm * 0.68);

                half3 N = normalize(p.normal);
                half ndotl = saturate(dot(N, L) + 0.16) * lerp(0.36, 1.0, shadow);
                half3 rgb = albedo * (EvaluateAlpineAmbient(N) + half3(1.38, 1.29, 1.15) * ndotl * lerp(0.66, 1.14, berm));
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                half alpha = edgeSoft * (0.72 + 0.24 * trench) * p.color.a * (1.0 - smoothstep(130.0, 260.0, dist));
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
