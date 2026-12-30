Shader "Backcountry/AlpineRock"
{
    Properties
    {
        _BaseMap ("Rock Albedo (2K Alpine Granite)", 2D) = "gray" {}
        _NormalMap ("Rock Normal + Height (2K Linear)", 2D) = "bump" {}
        _DetailNormal ("Rock Micro-Detail Normal + Cavity (2K Linear)", 2D) = "bump" {}
        _SnowNormal ("Alpine Snow Micro Normal", 2D) = "bump" {}
        _SparkleNoise ("Sparkle Noise", 2D) = "bump" {}
        _SnowCap ("Snow Cap Coverage", Range(0, 1)) = 0.84
        _BaseDrift ("Ground Snow Drift Skirt", Range(0, 1)) = 0.78
        _TriScale ("Triplanar Scale", Float) = 0.16
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_DetailNormal); SAMPLER(sampler_DetailNormal);
            TEXTURE2D(_SnowNormal);   SAMPLER(sampler_SnowNormal);
            TEXTURE2D(_SparkleNoise); SAMPLER(sampler_SparkleNoise);

            CBUFFER_START(UnityPerMaterial)
                half _SnowCap;
                half _BaseDrift;
                float _TriScale;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceParams)
                UNITY_DEFINE_INSTANCED_PROP(half, _LodFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // R=crevice AO, G=ledge snow bias, B=collar height, A=convex ridge edge-wear
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Pixel
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 color : COLOR;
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
                o.color = v.color;
                return o;
            }

            half3 UnpackTS(float4 s, half strength)
            {
                half3 n;
                n.xy = (s.xy * 2.0 - 1.0) * strength;
                n.z = sqrt(saturate(1.0 - dot(n.xy, n.xy)));
                return n;
            }

            // Ben Golus Whiteout Triplanar Normal + Height Sampling with optional Parallax UV offset!
            half3 SampleTriplanarNormalHeight(TEXTURE2D_PARAM(tex, samp), float2 uvX, float2 uvY, float2 uvZ,
                half3 geoN, half3 blend, half strength, out half outHeight)
            {
                half3 axisSign = half3(geoN.x < 0 ? -1.0 : 1.0, geoN.y < 0 ? -1.0 : 1.0, geoN.z < 0 ? -1.0 : 1.0);
                float4 sX = SAMPLE_TEXTURE2D(tex, samp, uvX);
                float4 sY = SAMPLE_TEXTURE2D(tex, samp, uvY);
                float4 sZ = SAMPLE_TEXTURE2D(tex, samp, uvZ);
                outHeight = (half)(sX.a * blend.x + sY.a * blend.y + sZ.a * blend.z);

                half3 tX = UnpackTS(sX, strength);
                half3 tY = UnpackTS(sY, strength);
                half3 tZ = UnpackTS(sZ, strength);

                half3 nX = half3(geoN.x, tX.y + geoN.y, tX.x * axisSign.x + geoN.z);
                half3 nY = half3(tY.x + geoN.x, geoN.y, tY.y * axisSign.y + geoN.z);
                half3 nZ = half3(tZ.x * axisSign.z + geoN.x, tZ.y + geoN.y, geoN.z);

                return normalize(nX * blend.x + nY * blend.y + nZ * blend.z);
            }

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 tint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);
                // Negative inst.a marks cliff-embedded buttresses/spires -> disable ground white snow-collar skirt!
                half instSnow = abs(inst.a) > 0.01 ? abs(inst.a) : 1.0;
                half baseDriftScale = inst.a < 0.0 ? 0.0 : _BaseDrift;

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 geoN = normalize(p.normal);
                bool isGranite = (_BaseDrift > 0.05);

                half3 blend = pow(abs(geoN), 4.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);

                // Subtle geological dip tilts strata gently across granite cliff buttresses & boulders
                float bedY = isGranite ? (p.world.y + p.world.x * 0.14 - p.world.z * 0.09) : p.world.y;
                float nearScale = _TriScale;
                float2 uvX = float2(p.world.z, bedY) * nearScale;
                float2 uvY = p.world.xz * nearScale;
                float2 uvZ = float2(p.world.x, bedY) * nearScale;

                // Triplanar Height Parallax Offset up close (< 90 m, Tier >= 1): gives real 3D recessed crack & ledge depth at 4K!
                half nearFade = saturate(1.0 - dist / 105.0);
                half parallaxFade = isGranite ? saturate(1.0 - dist / 90.0) : 0.0;
                half rockH = 0.5;
                if (parallaxFade > 0.02 && _BackcountryShaderTier >= 0.5)
                {
                    half hX = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvX).a;
                    half hY = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvY).a;
                    half hZ = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvZ).a;
                    half pAmp = 0.036 * parallaxFade;
                    half3 axisSign = half3(geoN.x < 0 ? -1.0 : 1.0, geoN.y < 0 ? -1.0 : 1.0, geoN.z < 0 ? -1.0 : 1.0);
                    uvX += float2(V.z * axisSign.x, V.y) * ((hX - 0.5) * pAmp);
                    uvY += float2(V.x, V.z * axisSign.y) * ((hY - 0.5) * pAmp);
                    uvZ += float2(V.x * axisSign.z, V.y) * ((hZ - 0.5) * pAmp);
                }

                // Sample 2K photographic granite albedo & macro scale variation (eliminates any tiling on 27 m buttresses!)
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 rockCol = colX * blend.x + colY * blend.y + colZ * blend.z;

                float strata = isGranite ? BackcountryFbm2(float2((p.world.x - p.world.z * 0.5) * 0.075, bedY * 0.22)) : 0.5;
                if (isGranite && dist < 420.0)
                {
                    float macroScale = nearScale * 0.28;
                    half3 mX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(p.world.z, bedY) * macroScale + 0.31).rgb;
                    half3 mZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(p.world.x, bedY) * macroScale + 0.17).rgb;
                    half3 mY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.world.xz * macroScale + .43).rgb;
                    half3 macroCol = mX * blend.x + mY * blend.y + mZ * blend.z;
                    rockCol = lerp(rockCol, rockCol * (0.58 + macroCol * 2.15), .44 * (1.0 - smoothstep(280.0, 420.0, dist)));
                }
                rockCol *= tint;

                // Dual-scale crisp Whiteout triplanar normals (2K layered cliff strata + 2K close chipped granite micro-detail!)
                half3 rockN = geoN;
                half detailCav = 0.72;
                if (dist < 420.0)
                {
                    half nStr = isGranite ? lerp(.86, 1.24, nearFade) : 1.15;
                    rockN = SampleTriplanarNormalHeight(TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap),
                        uvX, uvY, uvZ, geoN, blend, nStr, rockH);

                    half relief = 1.0 - smoothstep(280.0, 420.0, dist);
                    rockN = normalize(lerp(geoN, rockN, relief));
                    rockH = lerp(.5, rockH, relief);
                    if (isGranite && nearFade > 0.02 && _BackcountryShaderTier >= 0.5)
                    {
                        float dScale = nearScale * 2.65;
                        half3 fineN = SampleTriplanarNormalHeight(TEXTURE2D_ARGS(_DetailNormal, sampler_DetailNormal),
                            float2(p.world.z, p.world.y) * dScale + 0.23,
                            p.world.xz * dScale + 0.41,
                            float2(p.world.x, p.world.y) * dScale + 0.17,
                            rockN, blend, 0.78 * nearFade, detailCav);
                        rockN = normalize(lerp(rockN, fineN, 0.52 * nearFade));
                    }
                }

                // Granite geological character: natural cool Teton slate-gray (never crushed midnight indigo!),
                // crisp convex ridge edge-wear (p.color.a), mineral variation & variable cleaved quartz roughness!
                half edgeWear = isGranite ? saturate(p.color.a) : 0.0;
                half rockRough = 0.88;
                if (isGranite)
                {
                    // Lift linear albedo cleanly (AlpineGraniteAlbedo already carries photographic fracture cavities!)
                    rockCol = AlpineGraniteColor(rockCol, p.world, rockH, edgeWear);
                    half microCav = lerp(0.82, 1.12, rockH) * lerp(0.88, 1.06, detailCav);
                    rockCol *= microCav * (0.80 + 0.42 * strata);
                    // Subtle weathered pale-granite / quartz highlight along sharp chiseled ridges & brows!
                    rockCol += half3(.032, .031, .029) * smoothstep(0.26, 0.86, edgeWear);
                    rockRough = lerp(0.94, 0.60, saturate(rockH * 0.65 + edgeWear * 0.45));
                }

                float3 field = AlpineCliffField(p.world, dist);
                half farWall = isGranite ? smoothstep(55.0, 330.0, dist) : 0.0;
                half3 stone = CliffStone(field.z);
                rockCol = lerp(rockCol, stone * tint, farWall);
                rockN = normalize(lerp(rockN, CliffReliefNormal(p.world, geoN, field.x), farWall * .68));

                // 1. Realistic ledge-only snow shelves (thick snow on flat horizontal benches & strata pockets;
                //    sheer chiseled rock faces stay crisp, dry, dark alpine granite with delicate edge frost!)
                float snowNoise = BackcountryFbm2(p.world.xz * 0.26 + p.world.y * 0.16);
                float fineBreak = nearFade > 0.01 ? BackcountryNoise(p.world.xz * 1.45 + p.world.y * 0.85) : 0.5;
                half ledgeBias = p.color.g > 0.01 ? p.color.g : 0.65;
                half upScore = field.y * (.12 + .34 * farWall) + rockN.y * .28 + geoN.y * .72 + (.5 - rockH) * .14;
                half capSnow = smoothstep(0.46, 0.72, upScore + (snowNoise - 0.48) * 0.24 + (fineBreak - 0.5) * 0.12 + (ledgeBias - 0.58) * 0.16)
                             * _SnowCap * lerp(.68, 1.0, saturate(instSnow));

                // 2. Grounded wind-drifted snow apron hugging base skirt (disabled on cliff-embedded buttresses!)
                half collarH = p.color.b;
                float driftWave = BackcountryFbm2(p.world.xz * 0.38 + 4.2);
                half driftReach = .12 + .23 * driftWave + .08 * saturate(geoN.y) + .065 * (fineBreak - .5);
                half baseDrift = (1.0 - smoothstep(0.01, driftReach, collarH))
                               * smoothstep(-.45, .12, geoN.y + (driftWave - 0.48) * 0.50) * baseDriftScale * saturate(instSnow);

                half rawSnow = saturate(max(capSnow, baseDrift));
                half frostRim = smoothstep(0.16, 0.44, rawSnow + edgeWear * 0.16 + (fineBreak - 0.5) * 0.14)
                              * (1.0 - smoothstep(0.44, 0.68, rawSnow));
                half snowMask = smoothstep(.32, .66, rawSnow);
                rockCol *= 1.0 - .21 * frostRim;

                half3 snowN = lerp(geoN, normalize(half3(geoN.x * 0.35, max(0.55, geoN.y + 0.55), geoN.z * 0.35)), baseDrift * 0.55);
                if (nearFade > 0.01)
                {
                    float4 sTex = SAMPLE_TEXTURE2D(_SnowNormal, sampler_SnowNormal, p.world.xz * 0.34);
                    half2 sXY = (sTex.xy * 2.0 - 1.0) * (0.55 * nearFade);
                    snowN = normalize(half3(snowN.x + sXY.x, max(0.38, snowN.y), snowN.z + sXY.y));
                }

                half3 snowAlbedo = half3(0.875, 0.900, 0.935) * (0.95 + 0.08 * fineBreak);
                half3 rimedRock = lerp(rockCol, snowAlbedo * 0.90, frostRim * 0.38);
                half3 albedo = lerp(rimedRock, snowAlbedo, snowMask);
                half3 N = normalize(lerp(rockN, snowN, snowMask));
                half roughness = lerp(rockRough, 0.66, snowMask);
                half f0 = lerp(0.042, 0.038, snowMask);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 0.80, BackcountryShadowFadeMask(dist));

                // 1-Tap Sun-Direction Micro-Relief Self-Shadowing: every photographic ledge & crack casts a real dark shadow!
                if (isGranite && dist < 240.0 && shadow > 0.12 && snowMask < 0.75 && _BackcountryShaderTier >= 0.5)
                {
                    half3 axisSign = half3(geoN.x < 0 ? -1.0 : 1.0, geoN.y < 0 ? -1.0 : 1.0, geoN.z < 0 ? -1.0 : 1.0);
                    float stepUV = 0.018;
                    half hsX = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvX + float2(L.z * axisSign.x, L.y) * stepUV).a;
                    half hsY = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvY + float2(L.x, L.z * axisSign.y) * stepUV).a;
                    half hsZ = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uvZ + float2(L.x * axisSign.z, L.y) * stepUV).a;
                    half hSun = hsX * blend.x + hsY * blend.y + hsZ * blend.z;
                    half microSh = 1.0 - saturate((hSun - rockH) * 4.2) * .52 * (1.0 - snowMask) * (1.0 - smoothstep(155.0, 240.0, dist));
                    shadow *= microSh;
                }

                half3 sunColor = AlpineSun;
                half NdotL = saturate(dot(N, L));
                half wrap = lerp(0.02, 0.16, snowMask);
                half direct = saturate((dot(N, L) + wrap) / (1.0 + wrap)) * lerp(0.05, 1.0, shadow);
                half sss = pow(saturate(dot(V, -L + N * 0.40)), 3.2) * snowMask * shadow * 0.24;
                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow * lerp(0.75, 1.05, snowMask);

                // Crisp sunlit micro-crystal snow sparkles on ledges up close
                half sparkle = 0.0;
                if (snowMask > 0.45 && dist < 44.0 && shadow > 0.35)
                {
                    half3 sp = SAMPLE_TEXTURE2D(_SparkleNoise, sampler_SparkleNoise, p.world.xz * 2.8 + V.xz * 0.08).xyz * 2.0 - 1.0;
                    half3 H = normalize(V + L);
                    half glint = SnowGlint(sp, H, 155.0);
                    sparkle = glint * snowMask * saturate(1.0 - dist / 44.0) * shadow * 1.5;
                }

                // Deep geometric crevice AO (p.color.r) + grounded base contact AO + shaded granite facet relief!
                half baseContactAO = lerp(0.84, 1.0, smoothstep(0.0, 0.15, collarH));
                half geomAO = p.color.r > 0.01 ? p.color.r : 0.85;
                half ao = lerp(0.56, 1.0, geomAO) * lerp(baseContactAO, 1.0, baseDrift * 0.72);
                half facetRelief = lerp(0.80 + 0.52 * saturate(dot(N, normalize(half3(-L.x * 0.6, 0.86, -L.z * 0.6)))), 1.0, snowMask);
                half3 rawAmbient = EvaluateAlpineAmbientRich(N, L, lerp(ao, 0.92 + 0.08 * ao, snowMask)) * facetRelief;
                // Keep shaded granite crisp cool slate-gray matching SnowTerrain cliffs seamlessly!
                half ambLum = dot(rawAmbient, half3(0.299, 0.587, 0.114));
                half3 rockAmbient = lerp(half3(ambLum, ambLum, ambLum) * half3(0.99, 1.0, 1.04), rawAmbient, .22) * 1.12;
                half3 ambient = lerp(rockAmbient, rawAmbient, snowMask);
                half3 snowShadowTint = lerp(half3(1.0, 1.0, 1.0), half3(0.94, 0.99, 1.06), (1.0 - shadow) * snowMask * 0.50);

                half3 rgb = albedo * (ambient * snowShadowTint + sunColor * (direct + sss)) + sunColor * (spec + sparkle);
                rgb = ApplyAlpineAtmosphere(rgb, p.world, L);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Back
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
                // Zero normal extrusion on closed watertight rock meshes prevents split-edge shadow pinhole leaks at 4K!
                return TransformWorldToHClip(ApplyShadowBias(world, float3(0.0, 0.0, 0.0), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
