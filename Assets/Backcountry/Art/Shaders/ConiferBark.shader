Shader "Backcountry/ConiferBark"
{
    Properties
    {
        _BaseMap ("Bark Albedo", 2D) = "gray" {}
        _NormalMap ("Bark Normal", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half, _LodFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=flex, G=AO, B=root-collar height
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half2 aoCollar : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.aoCollar = half2(v.color.g, v.color.b);
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half3 geoN = normalize(p.normal);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv).rgb;
                half3 nTex = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xyz * 2.0 - 1.0;

                // Proper tangent frame around cylindrical bark trunk/limb
                half3 upRef = abs(geoN.y) < 0.92 ? half3(0, 1, 0) : half3(1, 0, 0);
                half3 tVec = normalize(cross(upRef, geoN));
                half3 bVec = cross(geoN, tVec);
                half3 N = normalize(tVec * (nTex.x * 0.55) + bVec * (nTex.y * 0.55) + geoN);

                // Subtle winter snow-collar frost ONLY near ground root flare (aoCollar.y < 0.22)
                // and light rime dusting on the very top face of horizontal limbs (never painting limbs white!)
                float frostNoise = BackcountryFbm2(p.world.xz * 1.4 + p.world.y * 0.9);
                half collarSnow = (1.0 - smoothstep(0.02, 0.20 + frostNoise * 0.10, p.aoCollar.y)) * 0.58;
                half limbSnow = smoothstep(0.74, 0.94, N.y + (frostNoise - 0.5) * 0.14) * 0.38;
                half snowW = saturate(max(collarSnow, limbSnow));
                albedo = lerp(albedo, half3(0.80, 0.84, 0.89), snowW);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half shadow = lerp(sun.shadowAttenuation, 0.82, BackcountryShadowFadeMask(dist));

                half3 sunColor = half3(1.48, 1.37, 1.21);
                half ndotl = saturate(dot(N, L)) * lerp(0.24, 1.0, shadow);
                half3 ambient = EvaluateAlpineAmbient(N) * lerp(0.46, 1.0, p.aoCollar.x);
                half3 rgb = albedo * (ambient + sunColor * ndotl);

                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(Vertex v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
