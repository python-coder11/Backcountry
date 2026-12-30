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
                // Cross-track profile (u in 0..1): recessed carved groove in center, crisp sunlit berm at edges
                half across = p.uv.x * 2.0 - 1.0;
                half trench = 1.0 - abs(across);
                half edgeSoft = smoothstep(1.0, 0.72, abs(across));
                half berm = smoothstep(0.46, 0.86, abs(across)) * edgeSoft;

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half shadow = lerp(sun.shadowAttenuation, 1.0, BackcountryShadowFadeMask(dist));

                float3 dx = ddx(p.world), dy = ddy(p.world);
                float2 du = float2(ddx(p.uv.x), ddy(p.uv.x));
                float3 acrossDir = dx * du.x + dy * du.y;
                acrossDir *= rsqrt(max(dot(acrossDir, acrossDir), 1e-16));

                half wall = smoothstep(0.18, 0.60, abs(across)) - smoothstep(0.60, 0.84, abs(across));
                half grain = BackcountryNoise(p.world.xz * 34.0);
                half tilt = sign(across) * (wall * 0.68 - berm * 0.40) * (0.82 + grain * 0.36);
                half3 N = normalize(p.normal - acrossDir * tilt);

                // Physically coherent recessed snow groove & crisp sunlit snow berms matched to SnowTerrain
                half3 trenchCol = half3(0.68, 0.77, 0.88);
                half3 bermCol   = half3(0.96, 0.98, 1.00);
                half3 albedo = lerp(trenchCol, bermCol, berm);

                half ndotl = saturate((dot(N, L) + 0.14) / 1.14) * lerp(0.10, 1.0, shadow);
                half3 ambient = EvaluateAlpineAmbientRich(N, L, 1.0 - 0.24 * trench);
                half3 rgb = albedo * (ambient + AlpineSun * ndotl);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                half alpha = edgeSoft * (0.72 + 0.24 * trench) * p.color.a * (1.0 - smoothstep(140.0, 280.0, dist));
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
