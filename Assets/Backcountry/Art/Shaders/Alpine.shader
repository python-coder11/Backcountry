Shader "Backcountry/Alpine"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Vertex { float4 pos:POSITION; float3 normal:NORMAL; half4 tint:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 tint:COLOR; };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tint = v.tint;
                return o;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                float dist = distance(p.world, _WorldSpaceCameraPos);
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 n = normalize(p.normal);
                half light = saturate(dot(n,sun.direction)) * lerp(sun.shadowAttenuation,1,saturate((dist-85)/26));
                half3 ambient = lerp(half3(.13,.19,.28), half3(.36,.51,.73), saturate(n.y));
                half3 albedo = p.tint.rgb;
                // Vertex alpha indicates groomed snow. Fade corduroy before the pixel footprint aliases.
                if (p.tint.a < .99 && dist < 26)
                {
                    float groove = (p.world.x - 13*sin(.011*p.world.z) - 5*sin(.027*p.world.z))*51;
                    albedo *= 1 + .046*cos(groove)*(1-p.tint.a)*saturate(1-fwidth(groove)*.32)*saturate(1-dist/26);
                }
                half3 rgb = albedo*(ambient + half3(.89,.76,.56)*light);
                half haze = 1-exp(-dist*.00029);
                return half4(lerp(rgb,half3(.47,.66,.9),haze),1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position:POSITION, float3 normal:NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(position.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world,TransformObjectToWorldNormal(normal),_LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
