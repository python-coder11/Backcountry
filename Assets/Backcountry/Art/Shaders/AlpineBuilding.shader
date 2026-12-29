Shader "Backcountry/AlpineBuilding"
{
    Properties
    {
        _WoodAlbedo ("Timber Albedo", 2D) = "white" {}
        _WoodNormal ("Timber Normal", 2D) = "bump" {}
        _StoneAlbedo ("Stone Albedo", 2D) = "gray" {}
        _StoneNormal ("Stone Normal", 2D) = "bump" {}
        _WindowGlow ("Window Emissive Intensity", Range(0, 6)) = 2.15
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

            TEXTURE2D(_WoodAlbedo);  SAMPLER(sampler_WoodAlbedo);
            TEXTURE2D(_WoodNormal);  SAMPLER(sampler_WoodNormal);
            TEXTURE2D(_StoneAlbedo); SAMPLER(sampler_StoneAlbedo);
            TEXTURE2D(_StoneNormal); SAMPLER(sampler_StoneNormal);

            CBUFFER_START(UnityPerMaterial)
                half _WindowGlow;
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
                half4 color : COLOR; // RGB = architectural albedo tint, A = material class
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
                o.world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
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

            half4 Frag(Pixel p) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(p);
                half lodFade = UNITY_ACCESS_INSTANCED_PROP(Props, _LodFade);
                BackcountryLodDither(p.pos.xy, lodFade);
                half4 inst = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceParams);
                half3 instTint = dot(inst.rgb, inst.rgb) > 0.01 ? inst.rgb : half3(1.0, 1.0, 1.0);

                float3 toCam = _WorldSpaceCameraPos - p.world;
                float dist = length(toCam);
                half3 V = half3(toCam / max(dist, 1e-4));
                half3 N = normalize(p.normal);

                Light sun = GetMainLight(TransformWorldToShadowCoord(p.world));
                half3 L = normalize(sun.direction);
                half shadow = lerp(sun.shadowAttenuation, 0.78, BackcountryShadowFadeMask(dist));

                half matClass = p.color.a;
                half3 baseCol = p.color.rgb * instTint;
                half roughness = 0.78;
                half f0 = 0.04;
                half3 emissive = half3(0.0, 0.0, 0.0);

                // World-space architectural detail projection for crisp scale across lodges, chalets & towers!
                float2 wallUV = abs(N.x) > 0.6 ? p.world.zy * 0.28 : (abs(N.z) > 0.6 ? p.world.xy * 0.28 : p.world.xz * 0.28);

                if (matClass > 0.90)
                {
                    // Warm glowing alpine window panes (or backlit trail map board) with crisp sky reflection!
                    half fresnel = pow(1.0 - saturate(dot(N, V)), 4.0);
                    half3 skyRefl = EvaluateAlpineHorizon(reflect(-V, N), L);
                    half interiorVar = 0.78 + 0.34 * BackcountryNoise(p.world.xy * 1.4 + p.world.z * 0.9);
                    baseCol = lerp(baseCol * 0.45, skyRefl, 0.35 + 0.55 * fresnel);
                    emissive = p.color.rgb * _WindowGlow * interiorVar * (1.0 - fresnel * 0.45);
                    roughness = 0.12;
                    f0 = 0.06;
                }
                else if (matClass > 0.55)
                {
                    // Grounded alpine granite masonry plinths & fireplace chimneys
                    half3 stoneTex = SAMPLE_TEXTURE2D(_StoneAlbedo, sampler_StoneAlbedo, wallUV * 1.15).rgb;
                    half stoneLum = dot(stoneTex, half3(0.299, 0.587, 0.114));
                    baseCol = baseCol * (0.62 + 0.76 * stoneLum);
                    half3 sn = UnpackTS(SAMPLE_TEXTURE2D(_StoneNormal, sampler_StoneNormal, wallUV * 1.15), 0.75);
                    half3 t = normalize(cross(abs(N.y) < 0.9 ? half3(0, 1, 0) : half3(1, 0, 0), N));
                    half3 b = cross(N, t);
                    N = normalize(N + (t * sn.x + b * sn.y) * saturate(1.0 - dist / 180.0));
                    roughness = 0.88;
                }
                else if (matClass > 0.24)
                {
                    // Weathered alpine cedar timber siding & heavy post-and-beam framing
                    half3 woodTex = SAMPLE_TEXTURE2D(_WoodAlbedo, sampler_WoodAlbedo, wallUV * 0.95).rgb;
                    half woodLum = dot(woodTex, half3(0.299, 0.587, 0.114));
                    half plank = 0.90 + 0.16 * sin(wallUV.x * 26.0);
                    baseCol = baseCol * (0.68 + 0.62 * woodLum) * plank;
                    half3 wn = UnpackTS(SAMPLE_TEXTURE2D(_WoodNormal, sampler_WoodNormal, wallUV * 0.95), 0.60);
                    half3 t = normalize(cross(abs(N.y) < 0.9 ? half3(0, 1, 0) : half3(1, 0, 0), N));
                    half3 b = cross(N, t);
                    N = normalize(N + (t * wn.x + b * wn.y) * saturate(1.0 - dist / 160.0));
                    roughness = 0.76;
                }
                else
                {
                    // Standing-seam dark charcoal metal roofs & galvanized chairlift steel
                    half seam = 0.92 + 0.12 * sin((p.world.x + p.world.z) * 7.5);
                    baseCol *= seam;
                    roughness = 0.36;
                    f0 = 0.22;
                }

                // Subtle frost/snow dusting on upward horizontal ledges (balcony rails, timber sills, crossarms)
                if (matClass < 0.90 && N.y > 0.65)
                {
                    half frost = smoothstep(0.68, 0.94, N.y) * 0.62;
                    baseCol = lerp(baseCol, half3(0.82, 0.85, 0.90), frost);
                    roughness = lerp(roughness, 0.64, frost);
                }

                half NdotL = saturate(dot(N, L));
                half direct = saturate((dot(N, L) + 0.08) / 1.08) * lerp(0.14, 1.0, shadow);
                half spec = GGXSpecular(N, V, L, roughness, f0) * NdotL * shadow;
                half3 ambient = EvaluateAlpineAmbient(N) + half3(0.10, 0.13, 0.17) * (1.0 - abs(N.y));
                half3 rgb = baseCol * (ambient + AlpineSun * direct) + AlpineSun * spec + emissive;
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
                return TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(v.normal), _LightDirection));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
