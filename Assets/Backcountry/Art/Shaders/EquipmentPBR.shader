Shader "Backcountry/EquipmentPBR"
{
    Properties
    {
        [PerRendererData] _SkiFlex ("Ski flex", Float) = 0
        _ShellDetail ("Outerwear detail", 2D) = "gray" {}
        _FabricNoise ("Micro Weave Normal", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #include "SkiFlex.hlsl"
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_ShellDetail); SAMPLER(sampler_ShellDetail);
            TEXTURE2D(_FabricNoise); SAMPLER(sampler_FabricNoise);

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // RGB = albedo, A = smoothness (0.18 matte Gore-Tex .. 0.94 iridium lens)
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 tangent : TEXCOORD3;
                half4 color : COLOR;
            };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(FlexSki(v.pos.xyz));
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.tangent = half4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w * GetOddNegativeScale());
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 N = normalize(p.normal);

                half smoothness = saturate(p.color.a);
                half roughness = saturate(1.0 - smoothness);
                half3 albedo = p.color.rgb;
                half snowFlecks = 0.0;

                // Read linear RGB micro-weave & shell detail in the garment tangent frame
                if (smoothness < 0.41 && dist < 10.0)
                {
                    half3 T = p.tangent.xyz;
                    half3 B = cross(N, T) * p.tangent.w;
                    half2 weave = SAMPLE_TEXTURE2D(_FabricNoise, sampler_FabricNoise, p.uv * 1.8).rg * 2.0 - 1.0;
                    half strength = saturate(1.0 - dist * 0.1);
                    half2 relief = weave * 0.44;
                    if (smoothness < 0.31)
                    {
                        half4 shell = SAMPLE_TEXTURE2D(_ShellDetail, sampler_ShellDetail, p.uv);
                        relief += (shell.rg * 2.0 - 1.0) * 0.78;
                        albedo *= shell.b * 1.38;
                        snowFlecks = shell.a * saturate(N.y * 0.85 + 0.15);
                        // Clean natural alpine snow crystals on jacket sleeves matching SnowTerrain!
                        albedo = lerp(albedo, half3(0.925, 0.950, 0.985), snowFlecks);
                        roughness = max(roughness, 0.74);
                    }
                    else
                    {
                        // Natural matte leather grain on gloves & pole grip straps (never glossy plastic!)
                        half grain = BackcountryNoise(p.uv * 105.0) - 0.5;
                        half wear = BackcountryNoise(p.uv * 12.0) - 0.5;
                        albedo *= 1.0 + (grain * 0.28 + wear * 0.16) * strength;
                        relief += half2(grain, wear) * 0.16;
                        roughness = saturate(roughness + 0.08 + grain * 0.22 + wear * 0.10);
                    }
                    N = normalize(N + (T * relief.x + B * relief.y) * strength);
                }

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 1.0, BackcountryShadowFadeMask(dist));

                half metallic = smoothstep(0.78, 0.91, smoothness) * 0.76 * (1.0 - snowFlecks);
                half3 f0 = lerp(half3(0.04, 0.04, 0.04), albedo * 1.12, metallic);
                half3 diffAlbedo = albedo * (1.0 - metallic);

                half NdotL = saturate(dot(N, L));
                half diffuse = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.16, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, max(0.06, roughness), max(f0.r, max(f0.g, f0.b))) * NdotL * shadow;

                // Physically grounded alpine sky + snow-ground reflection on metal bindings, boots, helmet & goggles
                half3 R = reflect(-V, N);
                half3 envCol = EvaluateAlpineSky(R, L);
                half fresnel = pow(1.0 - saturate(dot(N, V)), 3.2);
                half reflScale = smoothness * smoothness * (1.0 - snowFlecks) * 0.44;
                half3 envRefl = envCol * fresnel * reflScale;

                // Soft microfiber Gore-Tex grazing sheen (restrained, sunlit)
                half rim = pow(1.0 - saturate(dot(N, V)), 3.4);
                half sunRim = rim * (0.28 + 0.72 * pow(saturate(dot(V, -L)), 2.2)) * (1.0 - smoothness) * shadow;

                // Unified Clear Cold Alpine Morning sun & bright snowpack upward bounce!
                half3 sunColor = AlpineSun;
                half3 ambient = EvaluateAlpineAmbientRich(N, L, 0.94);
                half3 rgb = diffAlbedo * (ambient + sunColor * diffuse)
                          + sunColor * spec * lerp(half3(1, 1, 1), albedo, metallic)
                          + envRefl * lerp(half3(0.65, 0.70, 0.78), albedo, metallic)
                          + sunColor * albedo * sunRim * 0.22;

                // Mirrored iridium goggle shield reflecting sky & alpine snow ridges
                if (smoothness > 0.90)
                {
                    half elevation = saturate(R.y * 0.72 + 0.54);
                    half3 tint = lerp(half3(0.52, 0.025, 0.08), half3(1.0, 0.54, 0.08), elevation);
                    half3 snowRefl = lerp(half3(0.24, 0.30, 0.44), half3(1.45, 1.54, 1.72), elevation);
                    half ridge = 0.08 + 0.18 * BackcountryFbm(R.xz * 8.0);
                    half3 mirror = lerp(snowRefl, envCol, smoothstep(ridge - 0.035, ridge + 0.035, R.y));
                    mirror *= 0.42 + 0.58 * smoothstep(0.0, 0.085, abs(R.y - ridge));
                    rgb = tint * mirror * 1.45 + spec * sunColor;
                }
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex VertMV
            #pragma fragment FragMV
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            #include "SkiFlex.hlsl"

            struct AttrMV
            {
                float4 pos : POSITION;
                float3 posOld : TEXCOORD4;
            };

            struct VaryMV
            {
                float4 posCS : SV_POSITION;
                float4 curCS : TEXCOORD0;
                float4 prevCS : TEXCOORD1;
            };

            VaryMV VertMV(AttrMV v)
            {
                VaryMV o;
                float3 flexed = FlexSki(v.pos.xyz);
                float3 worldCur = TransformObjectToWorld(flexed);
                o.posCS = TransformWorldToHClip(worldCur);
                o.curCS = mul(_NonJitteredViewProjMatrix, float4(worldCur, 1.0));
                float4 prevObj = (unity_MotionVectorsParams.x == 1) ? float4(v.posOld, 1.0) : float4(flexed, 1.0);
                o.prevCS = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, prevObj));
                return o;
            }

            float4 FragMV(VaryMV i) : SV_Target
            {
                return float4(CalcNdcMotionVectorFromCsPositions(i.curCS, i.prevCS), 0.0, 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #include "SkiFlex.hlsl"
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(FlexSki(position.xyz));
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
