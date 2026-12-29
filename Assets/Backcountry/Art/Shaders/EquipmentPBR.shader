Shader "Backcountry/EquipmentPBR"
{
    Properties
    {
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
                o.world = TransformObjectToWorld(v.pos.xyz);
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
                half roughness = 1.0 - smoothness;
                half3 albedo = p.color.rgb;
                // Read the linear RGB weave in the garment's tangent frame, including mirrored sleeves.
                if (smoothness < 0.41 && dist < 10.0)
                {
                    half3 T = p.tangent.xyz;
                    half3 B = cross(N,T) * p.tangent.w;
                    half2 weave = SAMPLE_TEXTURE2D(_FabricNoise, sampler_FabricNoise, p.uv * 1.8).rg * 2.0 - 1.0;
                    half strength = saturate(1.0 - dist * 0.1);
                    half2 relief = weave * 0.46;
                    if (smoothness < 0.31)
                    {
                        half4 shell = SAMPLE_TEXTURE2D(_ShellDetail, sampler_ShellDetail, p.uv);
                        relief += (shell.rg * 2.0 - 1.0) * 0.82;
                        albedo *= shell.b * 1.42;
                        albedo = lerp(albedo, half3(0.8,0.88,1.0), shell.a * saturate(N.y) * (.25 + .75 * _SkiSnowCover));
                    }
                    else
                    {
                        // Finer, irregular leather grain on the palm and the grip.
                        half grain = BackcountryNoise(p.uv * 105.0) - 0.5;
                        half wear = BackcountryNoise(p.uv * 12.0) - 0.5;
                        albedo *= 1.0 + (grain * 0.32 + wear * 0.19) * strength;
                        relief += half2(grain, wear) * 0.17;
                        roughness += grain * 0.24 + wear * 0.12;
                    }
                    N = normalize(N + (T * relief.x + B * relief.y) * strength);
                }

                if (dist < 7.0 && smoothness < .89 && _SkiSnowCover > .01)
                {
                    half flecks = smoothstep(.62, .83, BackcountryNoise(p.uv * 73.0));
                    albedo = lerp(albedo, half3(.8,.87,.94), flecks * saturate(N.y) * _SkiSnowCover * .46);
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 1.0, saturate((dist - 195.0) / 45.0));

                half metallic = smoothstep(0.80, 0.92, smoothness) * 0.72;
                half3 f0 = lerp(half3(0.04, 0.04, 0.04), albedo * 1.15, metallic);
                half3 diffAlbedo = albedo * (1.0 - metallic);

                half NdotL = saturate(dot(N, L));
                half diffuse = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.22, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, max(0.06, roughness), max(f0.r, max(f0.g, f0.b))) * NdotL * shadow;

                // Crisp alpine sky reflection on glossy iridium goggles, helmet & skis
                half3 R = reflect(-V, N);
                half3 sky = EvaluateAlpineSky(R, L);
                half3 envRefl = sky * pow(1.0 - saturate(dot(N, V)), 2.8) * smoothness * 0.52;
                // Microfiber Gore-Tex cloth grazing rim sheen (especially backlit by low alpine sun!)
                half rim = pow(1.0 - saturate(dot(N, V)), 3.2);
                half sunRim = rim * (0.35 + 0.65 * pow(saturate(dot(V, -L)), 2.0)) * (1.0 - smoothness) * shadow;

                half3 ambient = EvaluateAlpineAmbient(N);
                half3 sunColor = half3(1.88, 1.68, 1.40);
                half3 rgb = diffAlbedo * (ambient + sunColor * diffuse)
                          + sunColor * spec * lerp(half3(1, 1, 1), albedo, metallic)
                          + envRefl * lerp(half3(0.6, 0.65, 0.72), albedo, metallic)
                          + sunColor * albedo * sunRim * 0.35;

                // Mirrored shield reflects the sky and snow with an amber to rose coating.
                if (smoothness > 0.90)
                {
                    half elevation = saturate(R.y * 0.72 + 0.54);
                    half3 tint = lerp(half3(0.52,0.018,0.07), half3(1.0,0.49,0.055), elevation);
                    half3 snow = lerp(half3(0.16,0.18,0.3), half3(1.6,1.74,2.0), elevation);
                    half ridge = 0.08 + 0.18 * BackcountryFbm(R.xz * 8.0);
                    half3 mirror = lerp(snow, sky, smoothstep(ridge - 0.035, ridge + 0.035, R.y));
                    mirror *= 0.38 + 0.62 * smoothstep(0.0, 0.085, abs(R.y - ridge));
                    rgb = tint * mirror * 1.8 + spec * sunColor;
                }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(position.xyz);
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
