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
            struct Pixel { float4 pos:SV_POSITION; float3 dir:TEXCOORD0; };
            Pixel Vert(float4 vertex:POSITION)
            {
                Pixel p;
                p.pos = TransformObjectToHClip(vertex.xyz);
                p.dir = vertex.xyz;
                return p;
            }
            float Hash(float2 p) { return frac(52.982*frac(dot(p,float2(.06711,.005837)))); }
            float Noise(float2 p)
            {
                float2 i = floor(p), t = smoothstep(0,1,frac(p));
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),t.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),t.x),t.y);
            }
            half4 Frag(Pixel p):SV_Target
            {
                float3 v = normalize(p.dir);
                float h = saturate(v.y);
                float3 sky = lerp(float3(.87,.91,.96),float3(.046,.278,.58),1-exp(-h*8.7));
                float2 uv = v.xz/max(.04,h)*float2(.86,2.4);
                float cloud = .55*Noise(uv)+.3*Noise(uv*2.7)+.15*Noise(uv*6.4);
                sky = lerp(sky,float3(1,.96,.88),smoothstep(.52,.85,cloud)*.67*smoothstep(.03,.24,h));
                float d = distance(v,normalize(float3(-.78,.65,.36)));
                sky += float3(1,.81,.55)*(.026/(.03+d*d)+1-smoothstep(.017,.02,d));
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}
