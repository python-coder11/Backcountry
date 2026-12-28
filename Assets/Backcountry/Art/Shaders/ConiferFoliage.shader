Shader "Backcountry/ConiferFoliage"
{
    Properties
    {
        _BaseMap ("Branch Albedo (RGBA)", 2D) = "white" {}
        _NormalMap ("Branch Normal", 2D) = "bump" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.9)) = 0.42
        _WindStrength ("Wind Sway", Range(0, 0.3)) = 0.06
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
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

            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                float _WindStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=flex, G=crown AO, A=bough shade
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                float phase = _Time.y * 1.15 + world.x * 0.17 + world.z * 0.13;
                float gust = sin(phase) + 0.4 * sin(phase * 2.3 + world.y * 0.35);
                world.x += gust * _WindStrength * v.color.r;
                world.z += cos(phase * 0.85) * _WindStrength * 0.6 * v.color.r;
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 treeTint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv);
                clip(tex.a - _Cutoff);

                half3 nMap = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xyz * 2.0 - 1.0;
                half3 N = normalize(p.normal + half3(nMap.x * 0.24, nMap.y * 0.18, nMap.x * 0.14));

                // Deep alpine evergreen spruce needles with subtle frost on upper tips so needles
                // blend organically with our draped 3D snow blankets (like RDR2 Ref #8 & #9!)
                half3 pineCol = tex.rgb * treeTint * half3(0.76, 0.90, 0.80) * (0.64 + 0.34 * p.color.a);
                half frost = smoothstep(0.46, 0.88, N.y) * smoothstep(0.32, 0.78, p.uv.y) * saturate(inst.a > 0.01 ? inst.a : 0.85) * 0.55;
                half3 albedo = lerp(pineCol, half3(0.80, 0.84, 0.89), frost);
                half ao = lerp(0.40, 1.0, p.color.g);

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                // Beyond shadow cascade range, blend to natural canopy self-shadowing (0.46) instead of 1.0
                // so distant hillside forests NEVER pop bright green!
                half shadow = lerp(sun.shadowAttenuation, 0.46, saturate((dist - 190.0) / 50.0));

                half3 sunColor = half3(1.58, 1.44, 1.22);
                half ndotl = saturate((dot(N, L) + 0.28) / 1.28);
                half direct = ndotl * lerp(0.20, 1.0, shadow);

                // Warm backlit conifer needle glow when looking toward the low alpine sun!
                half backLit = pow(saturate(dot(V, -L)), 3.2) * shadow * 0.34 * (1.0 - frost);
                half3 transCol = half3(0.18, 0.34, 0.16) * backLit;

                half3 ambient = EvaluateAlpineAmbient(N) * ao * 1.15;
                half3 rgb = albedo * (ambient + sunColor * direct) + sunColor * transCol;
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Off
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                float _WindStrength;
            CBUFFER_END
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
