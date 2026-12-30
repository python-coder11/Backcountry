Shader "Backcountry/SnowSpray"
{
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
                float2 d = p.uv * 2.0 - 1.0;
                half r2 = dot(d, d);
                if (r2 >= 1.0) discard;

                // Fast 2-octave billowing snow mist & crisp irregular snow-grain silhouette (zero circular polka dots!)
                half puff = pow(saturate(1.0 - r2), 1.95);
                half cloudNoise = BackcountryFbm2(p.uv * 4.2 + p.world.xz * 1.15);
                half alpha = puff * (0.34 + 0.66 * cloudNoise) * p.color.a * 0.56;

                // Close-range snow crystals thrown by ski shovels: sharp irregular snow grains, never blurry blue circles!
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half closeGrain = (1.0 - smoothstep(0.80, 0.94, p.color.r)) * saturate((3.2 - dist) * 0.65);
                half grainShape = smoothstep(0.46, 0.12, r2 + (cloudNoise - 0.5) * 0.34);
                alpha = lerp(alpha, grainShape * p.color.a * 0.72, closeGrain);

                float3 viewDir = normalize(p.world - _WorldSpaceCameraPos);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half3 fakeN = normalize(half3(d.x * 0.52, 0.75 + (1.0 - r2) * 0.42, d.y * 0.52));
                half lit = saturate(dot(fakeN, L) * 0.48 + 0.58);

                // Crisp sunlit forward Mie scatter through airborne powder plumes & diamond dust!
                half forwardScatter = pow(saturate(dot(viewDir, L)), 3.2) * 0.62;
                half3 sunColor = AlpineSun * lerp(0.18, 1.0, sun.shadowAttenuation);
                half3 rgb = p.color.rgb * (EvaluateAlpineAmbientRich(fakeN, L, 0.95) + sunColor * (lit + forwardScatter));
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
