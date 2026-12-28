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
                half puff = pow(1.0 - r2, 1.85);
                half noise = BackcountryNoise(p.uv * 5.0 + p.world.xz * 2.0);
                half alpha = puff * (0.68 + 0.32 * noise) * p.color.a * 0.72;

                Light sun = GetMainLight();
                half3 L = normalize(sun.direction);
                half3 fakeN = normalize(half3(d.x * 0.5, 0.75 + (1.0 - r2) * 0.4, d.y * 0.5));
                half lit = saturate(dot(fakeN, L) * 0.55 + 0.62);
                half3 rgb = p.color.rgb * (EvaluateAlpineAmbient(half3(0, 1, 0)) + half3(1.42, 1.33, 1.18) * lit);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
