Shader "Backcountry/SnowSpray"
{
    Properties
    {
        _MainTex ("Snow Spray Atlas (4x4 RGBA)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            float _AirborneFlake;

            struct Vertex
            {
                float4 pos : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 color : COLOR;
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                // Precipitation uses one soft crystal per billboard, independent of the spray atlas.
                if (_AirborneFlake > .5)
                {
                    float2 q = p.uv - .5;
                    half core = 1.0 - smoothstep(.006, .20, dot(q, q));
                    half fade = smoothstep(.45, 1.8, distance(p.world, _WorldSpaceCameraPos));
                    return half4(p.color.rgb * (GetHorizonCoolColor() + .72), core * p.color.a * fade);
                }
                // Static authored snow-spray sprite sampling (zero swimming world-space noise!)
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, p.uv);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half nearCamFade = smoothstep(0.28, 0.78, dist);
                // Feather each atlas cell before mip bleed can expose a rectangular billboard.
                float2 tile = frac(p.uv * 4.0);
                half rim = 1.0 - smoothstep(.32, .495, length(tile - .5));
                half alpha = tex.a * p.color.a * nearCamFade * rim;
                if (alpha < 0.006) discard;

                // Upright per-tile vertical gradient (0=shaded base, 1=sunlit crest) calibrated for AgX:
                // gives thrown snow a crisp glacial-blue shaded underside and blazing sunlit white crest
                // so snow spray reads cleanly in 3D over both sunlit snow slopes and shaded forests (zero gray smoke!).
                half cellV = tile.y;
                half crest = smoothstep(0.12, 0.88, cellV);

                float3 viewDir = normalize(p.world - _WorldSpaceCameraPos);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);

                half3 N = normalize(half3(0.0, lerp(0.45, 0.96, crest), 0.0) + L * 0.30);
                half shadow = lerp(sun.shadowAttenuation, 1.0, BackcountryShadowFadeMask(dist));

                // Shaded underside receives clean cool sky bounce; sunlit crest catches blazing morning sun + Mie rim!
                half direct = lerp(0.18, 1.38, crest) * lerp(0.15, 1.0, shadow);
                half forwardScatter = pow(saturate(dot(viewDir, L)), 2.8) * 0.65 * shadow * lerp(0.35, 1.0, crest);

                // Clean glacial sky-blue underside nuance -> blazing snow-white sunlit crest (never muddy gray!)
                half3 shadeTint = lerp(half3(0.64, 0.77, 0.96), half3(1.06, 1.05, 1.02), crest);
                half3 ambient = EvaluateAlpineAmbientRich(N, L, lerp(0.72, 1.02, crest));
                half3 rgb = tex.rgb * p.color.rgb * shadeTint * (ambient + AlpineSun * (direct + forwardScatter));
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
