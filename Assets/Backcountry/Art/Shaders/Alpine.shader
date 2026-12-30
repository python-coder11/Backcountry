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
            #include "Atmosphere.hlsl"

            #pragma multi_compile_local _ DISTANT_PINES
            float _BackcountryTreeRange;
            struct Vertex { float4 pos:POSITION; float3 normal:NORMAL; half4 tint:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 tint:COLOR; };

            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.world = TransformObjectToWorld(v.pos.xyz);
                #if defined(DISTANT_PINES)
                float d = distance(_WorldSpaceCameraPos, o.world);
                float grown = smoothstep(_BackcountryTreeRange - 95.0, _BackcountryTreeRange + 75.0, d);
                o.world.y -= (1.0 - grown) * v.tint.a * 20.0;
                #endif
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tint = v.tint;
                return o;
            }

            half4 Frag(Pixel p, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                #if defined(DISTANT_PINES)
                // Physically lit distant alpine conifers with organic irregular snow clumps & soft spruce silhouette
                // (eliminates zebra stripes & sharp geometric cones; matches ConiferFoliage + ConiferSnow LOD2!)
                Light sun = GetMainLight();
                half3 L = normalize(sun.direction);
                half3 N = normalize(isFrontFace ? p.normal : -p.normal);
                half crownUp = saturate(p.tint.a * 1.15);

                // Irregular multi-scale organic spruce bough & snow clump breakup (zero repeating sin-wave stripes!)
                float boughA = BackcountryNoise(p.world.xz * 0.27 + p.world.y * 0.21);
                float boughB = BackcountryNoise(p.world.xz * 0.64 - p.world.y * 0.48 + 3.7);
                float clump = boughA * 0.62 + boughB * 0.38;
                // Gentle serrated bough silhouette notches along lower skirts without harsh geometric cutouts
                clip(0.18 + crownUp * 0.42 + (clump - 0.46) * 0.95);

                N = normalize(lerp(N, half3(N.x * 0.55, 0.80, N.z * 0.55), crownUp));
                // Natural snow pillows draped across ~50% of upper/mid spruce boughs, matching LOD2 conifers cleanly
                half snowClump = smoothstep(0.36, 0.72, clump + crownUp * 0.24);
                half3 spruceNeedle = lerp(half3(0.055, 0.112, 0.082), p.tint.rgb * half3(0.92, 1.04, 0.94), 0.55);
                half3 snowPillow   = half3(0.84, 0.88, 0.93);
                half3 albedo       = lerp(spruceNeedle, snowPillow, snowClump * 0.76);

                half wrap = 0.38;
                half ndotl = saturate((dot(N, L) + wrap) / (1.0 + wrap));
                half canopyShade = lerp(0.46, 0.95, crownUp);
                half3 ambient = EvaluateAlpineAmbientRich(N, L, lerp(0.68, 0.96, crownUp));
                half3 rgb = albedo * (ambient + AlpineSun * (ndotl * canopyShade));
                return half4(ApplyAlpineAtmosphere(rgb, p.world, L), 1.0);
                #else
                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half3 N = normalize(isFrontFace ? p.normal : -p.normal);
                half shadow = lerp(sun.shadowAttenuation, 1.0, BackcountryShadowFadeMask(dist));

                half3 albedo = p.tint.rgb;
                half ndotl = saturate(dot(N, L));
                half diffuse = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.18, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, 0.42, 0.04) * ndotl * shadow;

                half3 ambient = EvaluateAlpineAmbientRich(N, L, 0.92);
                half3 sunColor = AlpineSun;
                half3 rgb = albedo * (ambient + sunColor * diffuse) + sunColor * spec * 0.65;

                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
                #endif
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
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
