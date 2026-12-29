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
            Cull Off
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
                half edgeSoft = 1.0 - smoothstep(.72 - .24 * p.color.g, 1.0, abs(across));
                if (p.color.r < .5)
                {
                    half toe = abs(p.uv.y * 2.0 - 1.0);
                    edgeSoft *= 1.0 - smoothstep(.72, 1.0, toe + across * across * .28);
                    trench *= .65 + .35 * step(.32, frac(p.uv.y * 7.0));
                }
                half berm = smoothstep(0.45, 0.85, abs(across)) * edgeSoft;

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                // Recover the ski width direction from the ribbon UVs, including switch turns.
                float3 dx = ddx(p.world), dy = ddy(p.world);
                float2 du = float2(ddx(p.uv.x), ddy(p.uv.x));
                float3 acrossDir = dx * du.x + dy * du.y;
                acrossDir *= rsqrt(max(dot(acrossDir, acrossDir), 1e-16));
                half wall = smoothstep(0.20, 0.61, abs(across)) - smoothstep(0.61, 0.82, abs(across));
                half grain = BackcountryNoise(p.world.xz * 38.0);
                half tilt = sign(across) * (wall * (.70 - p.color.g * .36) - berm * 0.42) * (0.80 + grain * 0.40);
                half3 N = normalize(p.normal - acrossDir * tilt);
                half3 albedo = lerp(half3(0.49, 0.59, 0.73), half3(0.90, 0.93, 0.98), berm);
                if (p.color.r < .5) albedo *= .68;
                half ndotl = saturate((dot(N, L) + 0.12) / 1.12) * shadow;
                half3 rgb = albedo * (EvaluateAlpineAmbient(N) * (1.0 - 0.24 * trench) + AlpineSun * ndotl);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                half alpha = edgeSoft * (0.72 + 0.24 * trench) * p.color.a * (1.0 - smoothstep(130.0, 260.0, dist));
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
