Shader "Backcountry/ConiferFoliage"
{
    Properties
    {
        _BaseMap ("Branch Albedo (RGBA)", 2D) = "white" {}
        _NormalMap ("Branch Normal", 2D) = "bump" {}
        _SnowMask ("Branch Snow Mask (R=Clump, G=Height, B=AO)", 2D) = "black" {}
        _SnowNormal ("CC0 Snow Micro Normal", 2D) = "bump" {}
        _Cutoff ("Alpha Cutoff", Range(0.1, 0.9)) = 0.40
        _WindStrength ("Wind Sway", Range(0, 0.3)) = 0.055
        _SnowStrength ("Foliage Snow Load", Range(0, 1.6)) = 1.05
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

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);  SAMPLER(sampler_NormalMap);
            TEXTURE2D(_SnowMask);   SAMPLER(sampler_SnowMask);
            TEXTURE2D(_SnowNormal); SAMPLER(sampler_SnowNormal);

            CBUFFER_START(UnityPerMaterial)
                half _Cutoff;
                float _WindStrength;
                half _SnowStrength;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=flex, G=crown AO, B=bough snow exposure, A=needle shade var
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
                float gust = sin(phase) + 0.42 * sin(phase * 2.3 + world.y * 0.35);
                world.x += gust * _WindStrength * v.color.r;
                world.z += cos(phase * 0.85) * _WindStrength * 0.6 * v.color.r;
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Pixel p, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 treeTint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                half instSnow = inst.a > 0.01 ? inst.a : 0.88;

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.uv);
                clip(tex.a - _Cutoff);

                half3 maskData = SAMPLE_TEXTURE2D(_SnowMask, sampler_SnowMask, p.uv).rgb;
                half branchSnowClump = maskData.r;
                half snowPillowH = maskData.g;
                half needleAO = lerp(0.55, 1.0, maskData.b);

                half3 nMap = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.uv).xyz * 2.0 - 1.0;
                half3 baseN = normalize(p.normal);
                // Flip surface normal on underside of foliage cards so looking UP from beneath a pine
                // reveals shadowed dark evergreen needles rather than white painted undersides!
                half3 faceN = isFrontFace ? baseN : -baseN;
                half3 needleN = normalize(faceN + half3(nMap.x * 0.28, nMap.y * 0.20, nMap.x * 0.16));

                // World-space macro + micro snowfall breakup for natural irregular accumulation across twigs
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half nearFade = saturate(1.0 - dist / 80.0);

                float wMacro = BackcountryFbm(p.world.xz * 0.36 + p.world.y * 0.24);
                float wFine = BackcountryFbm(p.world.xz * 1.85 + p.world.y * 1.15);
                half boughExp = p.color.b > 0.02 ? p.color.b : 0.65;

                // Physical close-range underside line-of-sight test:
                // Standing right underneath a tree (dist < 14m) looking UP (V.y < -0.35) shows dark evergreen
                // needles & woody limbs, while uphill distant mountain forests keep full snow visibility!
                half closeUnder = saturate(1.0 - (dist - 8.0) / 10.0);
                half viewTop = lerp(1.0, smoothstep(-0.55, -0.14, V.y), closeUnder);
                half topFacing = (isFrontFace ? smoothstep(-0.04, 0.30, faceN.y) : 0.0) * viewTop;
                half snowBudget = saturate(boughExp * instSnow * _SnowStrength * (0.76 + 0.44 * wMacro));

                // Soft creamy snow transition across dense spruce needle mats (zero harsh ink-line border!)
                half rawSnow = branchSnowClump * snowBudget * topFacing + (wMacro - 0.48) * 0.14 * branchSnowClump * topFacing;
                half snowW = smoothstep(0.08, 0.56, rawSnow);
                half frostRim = smoothstep(0.03, 0.26, rawSnow) * (1.0 - snowW) * 0.52;

                // Soft rounded snow-pillow normal from CC0 snow micro-normal + gentle dome curvature
                // (no ddx/ddy screen-space edge spikes around cutout needles!)
                half3 sMicro = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.52 + p.uv * 0.55).xyz * 2.0 - 1.0;
                half3 snowN = normalize(half3(
                    baseN.x * 0.52 + sMicro.x * 0.28 * nearFade,
                    max(0.48, baseN.y * 0.72 + 0.38),
                    baseN.z * 0.52 + sMicro.y * 0.28 * nearFade
                ));

                // Rich dark alpine spruce needle color + crisp sunlit snow matching SnowTerrain!
                half3 pineCol = tex.rgb * treeTint * half3(0.84, 0.98, 0.88) * (0.68 + 0.34 * p.color.a);
                pineCol = lerp(pineCol, half3(0.60, 0.70, 0.78), frostRim);
                half3 snowCol = half3(0.86, 0.89, 0.94) * (0.95 + 0.07 * wFine);

                half3 albedo = lerp(pineCol, snowCol, snowW);
                half3 N = normalize(lerp(needleN, snowN, snowW));
                half ao = lerp(0.36, 1.0, p.color.g) * lerp(needleAO, 0.86 + 0.14 * needleAO, snowW);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, lerp(0.50, 0.78, snowW), saturate((dist - 190.0) / 50.0));

                half3 sunColor = half3(1.62, 1.48, 1.26);
                half wrap = lerp(0.28, 0.34, snowW);
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half direct = ndotl * lerp(0.22, 1.0, shadow);

                // Warm backlit translucency: green spruce glow through thin needles + bright snowy rim SSS!
                half backAmt = pow(saturate(dot(V, -L + N * 0.32)), 2.8) * shadow;
                half3 transCol = lerp(half3(0.20, 0.36, 0.18) * 0.38, half3(0.90, 0.92, 0.96) * 0.36, snowW) * backAmt;
                half spec = GGXSpecular(N, V, L, lerp(0.80, 0.60, snowW), 0.038) * saturate(dot(N, L)) * shadow * snowW;

                // Bright alpine snowpack ground-bounce light keeps shaded tree snow luminous cold blue-white
                // (like RDR2 Ref #8/#9) instead of dark muddy charcoal when viewed against the sun!
                half3 snowBounce = half3(0.34, 0.42, 0.56) * snowW;
                half3 ambient = (EvaluateAlpineAmbient(N) * lerp(1.08, 1.18, snowW) + snowBounce) * ao;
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
                float _WindStrength;
                half _SnowStrength;
            CBUFFER_END
            float3 _LightDirection;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 world = TransformObjectToWorld(v.pos.xyz);
                float phase = _Time.y * 1.15 + world.x * 0.17 + world.z * 0.13;
                float gust = sin(phase) + 0.42 * sin(phase * 2.3 + world.y * 0.35);
                world.x += gust * _WindStrength * v.color.r;
                world.z += cos(phase * 0.85) * _WindStrength * 0.6 * v.color.r;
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
