Shader "Backcountry/Daybreak"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            Pixel Vert(float4 vertex : POSITION)
            {
                Pixel p;
                p.pos = TransformObjectToHClip(vertex.xyz);
                p.dir = vertex.xyz;
                return p;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                Light sun = GetMainLight();
                float3 sunDir = length(sun.direction) > 0.01 ? normalize(sun.direction) : normalize(float3(-0.72, 0.52, 0.46));
                half3 sky = EvaluateAlpineSky(p.dir, sunDir);
                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
