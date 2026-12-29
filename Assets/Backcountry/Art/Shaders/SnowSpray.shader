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
                half puff = pow(saturate(1.0 - r2), 1.85);
                half cloudNoise = BackcountryFbm(p.uv * 4.8 + p.world.xz * 1.4);
                half alpha = puff * (0.42 + 0.58 * cloudNoise) * p.color.a * 0.58;

                // Resolve shaded fragments of the ski plume against bright snow at arm's length.
                half closeGrain = (1.0 - smoothstep(.48, .82, p.color.r)) * saturate(3.0 - distance(p.world, _WorldSpaceCameraPos));
                alpha = lerp(alpha, smoothstep(.42, .08, r2) * p.color.a, closeGrain);

                float3 viewDir = normalize(p.world - _WorldSpaceCameraPos);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half3 fakeN = normalize(half3(d.x * 0.55, 0.72 + (1.0 - r2) * 0.45, d.y * 0.55));
                half lit = saturate(dot(fakeN, L) * 0.55 + 0.58);
                // Luminous golden backlit powder glow (like Reference Images 1, 3, 6!)
                half forwardScatter = pow(saturate(dot(viewDir, L)), 3.0) * 0.85;
                half3 sunColor = AlpineSun * sun.shadowAttenuation;
                half3 rgb = p.color.rgb * (EvaluateAlpineAmbient(half3(0, 1, 0)) + sunColor * (lit + forwardScatter));
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
