Shader "Backcountry/ConiferFoliage"
{
    Properties
    {
        _BaseMap ("Branch Albedo (RGBA)", 2D) = "white" {}
        _NormalMap ("Branch Normal", 2D) = "bump" {}
        _SnowMask ("Branch Snow Mask", 2D) = "gray" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.9)) = 0.42
        _SnowAmount ("Snow Coverage", Range(0, 1.3)) = 0.82
        _WindStrength ("Wind Sway", Range(0, 0.4)) = 0.09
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
            TEXTURE2D(_SnowMask);  SAMPLER(sampler_SnowMask);

            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                half _SnowAmount;
                float _WindStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams) // rgb = foliage hue/tint, a = per-tree snow multiplier
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=flex, G=crown AO, B=snow catch, A=bough shade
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

            float3 ApplyConiferWind(float3 worldPos, half flex, half snowFactor)
            {
                float stiff = 1.0 - saturate(snowFactor) * 0.55;
                float phase = _Time.y * 1.15 + worldPos.x * 0.17 + worldPos.z * 0.13;
                float gust = sin(phase) + 0.45 * sin(phase * 2.3 + worldPos.y * 0.4);
                worldPos.x += gust * _WindStrength * flex * stiff;
                worldPos.z += cos(phase * 0.85) * _WindStrength * 0.6 * flex * stiff;
                return worldPos;
            }

            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half snowMult = inst.a > 0.01 ? inst.a : 1.0;

                float3 world = TransformObjectToWorld(v.pos.xyz);
                world = ApplyConiferWind(world, v.color.r, _SnowAmount * snowMult);
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 treeTint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                half snowMult = inst.a > 0.01 ? inst.a : 1.0;

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv);
                clip(tex.a - _Cutoff);

                half snowTex = SAMPLE_TEXTURE2D(_SnowMask, sampler_SnowMask, p.uv).r;
                half3 nMap = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xyz * 2.0 - 1.0;

                // Keep baked conical volume normal dominant for lush 3D tree shading
                half3 N = normalize(p.normal + half3(nMap.x * 0.22, nMap.y * 0.16, nMap.x * 0.12));
                // Gently flip only underside contribution without ruining volume normal
                half upFacing = saturate(N.y * 0.55 + 0.45);
                if (facing < 0.0) upFacing *= 0.25;

                // Organic snow cushions perched on upper surfaces of spruce boughs
                half snowBuild = saturate((snowTex * 0.85 + 0.25) * p.color.b * _SnowAmount * snowMult * smoothstep(0.18, 0.72, upFacing));
                half snowBlend = smoothstep(0.24, 0.62, snowBuild);

                half3 needleAlbedo = tex.rgb * treeTint * (0.76 + 0.28 * p.color.a);
                half3 snowAlbedo = half3(0.84, 0.88, 0.93);
                half3 albedo = lerp(needleAlbedo, snowAlbedo, snowBlend);

                // Crown ambient occlusion (darker inside near trunk, luminous outer tips)
                half ao = lerp(lerp(0.52, 1.0, p.color.g), 1.0, snowBlend * 0.35);

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadowFade = saturate((dist - 180.0) / 45.0);
                half shadow = lerp(sun.shadowAttenuation, 1.0, shadowFade);

                half3 sunColor = half3(1.44, 1.35, 1.20);
                half wrap = lerp(0.42, 0.24, snowBlend);
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half direct = ndotl * lerp(0.42, 1.0, shadow);

                // Subtle needle translucency & snow-ground upward bounce so evergreen undersides stay rich dark pine
                half backLit = pow(saturate(dot(V, -L)), 3.5) * (1.0 - snowBlend) * shadow * 0.28;
                half3 transCol = half3(0.18, 0.38, 0.20) * backLit;

                half roughness = lerp(0.76, 0.68, snowBlend);
                half spec = GGXSpecular(N, V, L, roughness, 0.03) * saturate(dot(N, L)) * shadow * lerp(0.35, 0.85, snowBlend);

                half3 ambient = EvaluateAlpineAmbient(N) * ao * lerp(1.38, 1.05, snowBlend);
                half3 rgb = albedo * (ambient + sunColor * direct) + sunColor * (transCol + spec);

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
                half _SnowAmount;
                float _WindStrength;
            CBUFFER_END
            float3 _LightDirection;

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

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
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv).a;
                clip(a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
