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
                o.world = BendConifer(TransformObjectToWorld(v.pos.xyz), 0.0);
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
                half3 N = normalize(tVec * (nTex.x * 0.62) + bVec * (nTex.y * 0.62) + geoN);

                // Weathered subalpine spruce bark: rich warm dark-umber with cool silver weathering highlights
                albedo = albedo * half3(0.95, 0.92, 0.90) + half3(0.014, 0.012, 0.011);

                // Keep dark rough spruce bark grounded firmly into the snowpack (no blurry white base fade!)
                // Only light crystalline rime dusting on the upper faces of horizontal limbs
                float frostNoise = BackcountryFbm2(p.world.xz * 1.35 + p.world.y * 0.85);
                half limbSnow = smoothstep(0.74, 0.95, N.y + (frostNoise - 0.5) * 0.14) * 0.42;
                albedo = lerp(albedo, half3(0.875, 0.900, 0.935), limbSnow);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                float dist = distance(p.world, _WorldSpaceCameraPos);
                half shadow = lerp(sun.shadowAttenuation, 0.76, BackcountryShadowFadeMask(dist));

                half3 sunColor = AlpineSun;
                half ndotl = saturate((dot(N, L) + 0.06) / 1.06) * lerp(0.14, 1.0, shadow);
                // Crisp ground-contact snow-well occlusion grounds every trunk solidly into the snow!
                half rootAO = lerp(0.46, 1.0, smoothstep(0.0, 0.22, p.aoCollar.y));
                half skyVis = lerp(0.52, 1.0, p.aoCollar.x) * rootAO;
                half3 ambient = EvaluateAlpineAmbientRich(N, L, skyVis);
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
            #include "Atmosphere.hlsl"
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(Vertex v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = BendConifer(TransformObjectToWorld(v.pos.xyz), 0.0);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
