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
                half grain = BackcountryNoise(p.world.xz * 34.0);
                half clump = BackcountryNoise(p.world.xz * 7.0) - .5;
                bool boot = p.color.r < .2;
                bool wake = !boot && p.color.r < .8;
                if (boot)
                {
                    half y = p.uv.y * 2.0 - 1.0;
                    half waist = 1.0 - .23 * smoothstep(.0, .35, abs(y + .16));
                    half2 sole = half2(abs(across) * (1.0 + waist * .42 - .10 * y), abs(y) * 1.12);
                    across = length(max(sole - half2(.36, .62), 0.0)) + .42 + clump * .08;
                }
                else if (!wake) across *= 1.0 + clump * (.12 + .44 * p.color.g);
                else across = 0.0;
                half trench = wake ? 0.0 : 1.0 - saturate(abs(across));
                half edgeSoft = 1.0 - smoothstep(.66, .99, abs(across));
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
                half tilt = sign(across) * (wall * 0.68 - berm * 0.40) * (0.82 + grain * 0.36);
                half3 N = normalize(p.normal - acrossDir * tilt * (boot ? .28 : 1.0));

                // Physically coherent recessed snow groove & crisp sunlit snow berms matched to SnowTerrain
                half3 trenchCol = half3(.50, .62, .78);
                half3 bermCol   = half3(0.96, 0.98, 1.00);
                // Break the cut into clumps fixed to the ground as the ski moves past.
                half bank = smoothstep(.18, .87, p.color.g + clump * .48 + (grain - .5) * .27);
                half3 albedo = lerp(trenchCol, bermCol, wake ? bank : berm);
                if (boot) albedo *= .55 + .21 * smoothstep(.24, .42, abs(frac(p.uv.y * 9.0) - .5));
                albedo *= .94 + .12 * grain;

                half ndotl = saturate((dot(N, L) + 0.14) / 1.14) * lerp(0.10, 1.0, shadow);
                ndotl *= wake ? lerp(.47, 1.0, bank) : 1.0 - trench * .38;
                half3 ambient = EvaluateAlpineAmbientRich(N, L, 1.0 - 0.24 * trench);
                half3 rgb = albedo * (ambient + AlpineSun * ndotl);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);

                half alpha = edgeSoft * (wake ? 1.0 : 0.72 + 0.24 * trench) * p.color.a * (1.0 - smoothstep(140.0, 280.0, dist));
                if (wake) alpha *= saturate(.82 + clump * .65 + (grain - .5) * .36);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
