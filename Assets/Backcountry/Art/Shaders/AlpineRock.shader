Shader "Backcountry/AlpineRock"
{
    Properties
    {
        _BaseMap ("Rock Albedo", 2D) = "gray" {}
        _NormalMap ("Rock Normal", 2D) = "bump" {}
        _SnowCap ("Snow Accumulation", Range(0, 1)) = 0.72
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

            CBUFFER_START(UnityPerMaterial)
                half _SnowCap;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams) // rgb = tint, a = snow cap mult
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half ao : TEXCOORD3;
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
                o.ao = v.color.r;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 tint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                half snowMult = inst.a > 0.01 ? inst.a : 1.0;

                half3 geoN = normalize(p.normal);
                half3 blend = pow(abs(geoN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);
                float sc = 0.22;
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.zy * sc).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xz * sc).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xy * sc).rgb;
                half3 rockCol = (colX * blend.x + colY * blend.y + colZ * blend.z) * tint;
                // Cool alpine charcoal-granite tint so boulders harmonize with stratified mountain cliffs!
                half rLum = dot(rockCol, half3(0.299, 0.587, 0.114));
                rockCol = lerp(half3(rLum * 0.86, rLum * 0.91, rLum * 1.02), rockCol, 0.36);

                half3 nX = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.world.zy * sc).xyz * 2.0 - 1.0;
                half3 nY = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.world.xz * sc).xyz * 2.0 - 1.0;
                half3 nZ = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.world.xy * sc).xyz * 2.0 - 1.0;
                half3 N = normalize(geoN + (nX * blend.x + nY * blend.y + nZ * blend.z) * 0.42);

                // Realistic wind-blown snow settled onto flat upper rock ledges
                float breakup = BackcountryNoise(p.world.xz * 0.65);
                half snowAmt = smoothstep(0.56, 0.84, N.y + (breakup - 0.5) * 0.18) * _SnowCap * snowMult;
                half3 snowCol = half3(0.84, 0.87, 0.91);
                half3 albedo = lerp(rockCol, snowCol, snowAmt);
                half roughness = lerp(0.86, 0.68, snowAmt);

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 180.0) / 45.0));

                half3 sunColor = half3(1.46, 1.36, 1.20);
                half wrap = lerp(0.06, 0.20, snowAmt);
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap)) * lerp(0.32, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, roughness, 0.035) * saturate(dot(N, L)) * shadow;
                half3 ambient = EvaluateAlpineAmbient(N) * lerp(p.ao, 1.0, snowAmt * 0.5);

                half3 rgb = albedo * (ambient + sunColor * ndotl) + sunColor * spec;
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
