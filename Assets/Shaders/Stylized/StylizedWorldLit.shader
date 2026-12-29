Shader "Stylized/World Toon Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [Toggle] _UseVertexColor("Multiply Vertex Color", Float) = 0.0
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clipping", Float) = 0.0
        [Toggle(_RECEIVE_SHADOWS_OFF)] _ReceiveShadowsOff("Disable Shadow Receiving", Float) = 0.0

        [Header(3 Band Stylized Toon Ramp)]
        _BandLevel0("Shadow Band Level (76/255)", Range(0.0, 1.0)) = 0.30
        _BandLevel1("Midtone Band Level (158/255)", Range(0.0, 1.0)) = 0.64
        _BandLevel2("Lit Band Level (252/255)", Range(0.0, 1.2)) = 1.06
        _BandEdge1("Shadow to Mid Edge", Range(0.0, 1.0)) = 0.46
        _BandEdge2("Mid to Lit Edge", Range(0.0, 1.0)) = 0.64
        _BandSoftness("Band Edge Softness", Range(0.005, 0.25)) = 0.04
        _ShadowTint("Cool Shadow Tint", Color) = (0.76, 0.84, 0.96, 1.0)
        _AmbientStrength("Scene Ambient SH Blend", Range(0.0, 1.2)) = 0.40

        [Header(Warm Sunlit Fresnel Rim)]
        _RimColor("Warm Rim Color", Color) = (1.0, 0.902, 0.769, 1.0)
        _RimPower("Rim Falloff Power", Range(0.5, 8.0)) = 3.0
        _RimStrength("Rim Strength", Range(0.0, 0.6)) = 0.06

        [Header(Atmosphere and Clouds)]
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.25
        [Toggle] _EnableLowElevationTint("Enable Low Elevation Cool Tint", Float) = 0.0
        _LowTintMinY("Low Tint Min Y", Float) = -1.2
        _LowTintMaxY("Low Tint Max Y", Float) = 2.2
        _LowTintStrength("Low Tint Strength", Range(0.0, 1.0)) = 0.45
        _LowTintColor("Low Tint Color", Color) = (0.72, 0.84, 0.98, 1.0)
        [Toggle] _EnableAerialHaze("Enable Distance Aerial Haze", Float) = 0.0
        _AerialStartDist("Aerial Haze Start Distance", Float) = 85.0
        _AerialEndDist("Aerial Haze End Distance", Float) = 127.0
        _AerialStrength("Aerial Haze Strength", Range(0.0, 1.0)) = 0.16
        _AerialColor("Aerial Haze Color", Color) = (0.56, 0.72, 0.89, 1.0)

        [Header(Camera Occlusion)]
        [Toggle] _EnableSeeThroughDither("Enable Player See-Through Dither", Float) = 1.0

        [Header(Emission)]
        [Toggle(_EMISSION)] _UseEmission("Enable Emission", Float) = 0.0
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 0)
        _EmissionMap("Emission Map", 2D) = "white" {}

        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _Blend("__blend", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _MainTex("Base Map", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)

        // Vertex VFX compatibility (PixelPassSmearEffect). Strength 0 leaves vertices untouched.
        [HideInInspector] _SmearCurrentPositionWS("Smear Current Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SmearPreviousPositionWS("Smear Previous Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SmearStrength("Smear Strength", Float) = 0.0
        [HideInInspector] _SmearMaxDistance("Smear Max Distance", Float) = 1.0
        [HideInInspector] _SmearNoiseScale("Smear Noise Scale", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

            #include "StylizedWorldLitInput.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassCustomLights.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 vertexColor : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
            #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);
                VertexPositionInputs posInputs = GetVertexPositionInputs(positionOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexColor = input.color;
                output.positionCS = posInputs.positionCS;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(posInputs);
            #endif

                return output;
            }

            half3 EvaluateAdditionalToonLight(Light light, half3 albedo, half3 normalWS)
            {
                half ndotl = dot(normalWS, light.direction);
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half band = StylizedEvaluateThreeBandRamp(
                    ndotl,
                    1.0h,
                    _BandEdge1,
                    _BandEdge2,
                    _BandSoftness,
                    0.0h,
                    _BandLevel1,
                    _BandLevel2);
                return albedo * light.color * (band * atten);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                StylizedApplySeeThroughDither(input.positionWS, input.positionCS, _EnableSeeThroughDither);

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);
                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                if (_UseVertexColor > 0.5h)
                {
                    albedo *= input.vertexColor.rgb;
                }

                half3 emission = SampleEmission(input.uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
                uint meshRenderingLayers = GetMeshRenderingLayer();

                InputData inputData;
                StylizedInitForwardInputData(input.positionWS, input.positionCS, inputData);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
                float4 shadowCoord = 0.0;
            #endif

                Light mainLight = GetMainLight(shadowCoord, input.positionWS, shadowMask);
            #if defined(_RECEIVE_SHADOWS_OFF)
                mainLight.shadowAttenuation = 1.0h;
            #endif

                // RigelFrix CLOUD_SHADE: clouds attenuate direct sun (1 - cloudK * 0.78) and add a cool sky tint,
                // while Hemisphere ambient fill stays vibrant so shadowed greens never turn muddy.
                half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                half cloudK = saturate(1.0h - cloudShade);
                half cloudDirectMul = saturate(1.0h - cloudK * 0.78h);
                half3 color = albedo * StylizedSampleHemisphereAmbient(normalWS) * _AmbientStrength;

            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                {
                    half ndotl = dot(normalWS, mainLight.direction);
                    half shadowCombined = mainLight.distanceAttenuation * mainLight.shadowAttenuation * cloudDirectMul;
                    half band = StylizedEvaluateThreeBandRamp(
                        ndotl,
                        shadowCombined,
                        _BandEdge1,
                        _BandEdge2,
                        _BandSoftness,
                        _BandLevel0,
                        _BandLevel1,
                        _BandLevel2);

                    half shadowMix = saturate((band - _BandLevel0) / max(_BandLevel2 - _BandLevel0, 0.001h));
                    half3 bandTint = lerp(_ShadowTint.rgb, half3(1.0h, 1.0h, 1.0h), shadowMix);
                    color += albedo * mainLight.color * bandTint * band;
                }

                // Subtle cool cloud tint matching world-island.js CLOUD_TINT (0.74, 0.80, 0.95)
                color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.74h, 0.80h, 0.95h), cloudK * 0.35h);

            #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                #if defined(_RECEIVE_SHADOWS_OFF)
                    light.shadowAttenuation = 1.0h;
                #endif
                #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                        continue;
                #endif
                    color += EvaluateAdditionalToonLight(light, albedo, normalWS);
                }
            #endif

            #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                #if defined(_RECEIVE_SHADOWS_OFF)
                    light.shadowAttenuation = 1.0h;
                #endif
                #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                        continue;
                #endif
                    color += EvaluateAdditionalToonLight(light, albedo, normalWS);
                LIGHT_LOOP_END
            #endif

                int customLightCount = min(_PixelPassCustomLightCount, PIXELPASS_MAX_CUSTOM_LIGHTS);
                UNITY_LOOP for (int customIdx = 0; customIdx < customLightCount; ++customIdx)
                {
                    half3 customColor;
                    half3 customDir;
                    half customBand = PixelPassEvaluateCustomLightBand(customIdx, input.positionWS, normalWS, customColor, customDir);
                    if (customBand > 0.0h)
                    {
                        color += albedo * customColor * customBand;
                    }
                }

                // Warm RigelFrix lamp & campfire ground pools (world-island.js LAMP_LIGHT)
                color += StylizedEvaluateLampPools(input.positionWS, albedo);

                // Warm sunlit fresnel rim (RigelFrix world-island.js withRim)
                half rim = StylizedSafePow(1.0h - saturate(dot(normalWS, viewDirWS)), _RimPower);
                color += _RimColor.rgb * (rim * _RimStrength * cloudShade);

                // Optional RigelFrix low-elevation cool tint and distance aerial haze (world-island.js atmos)
                half lowFactor = 0.0h;
                if (_EnableLowElevationTint > 0.5h)
                {
                    lowFactor = (half)(1.0 - smoothstep(_LowTintMinY, max(_LowTintMaxY, _LowTintMinY + 0.01), input.positionWS.y));
                    half3 lowColor = color * _LowTintColor.rgb + half3(0.01h, 0.04h, 0.07h);
                    color = lerp(color, lowColor, lowFactor * _LowTintStrength);
                }

                if (_EnableAerialHaze > 0.5h)
                {
                    float camDist = distance(GetCameraPositionWS(), input.positionWS);
                    half aerial = (half)smoothstep(_AerialStartDist, max(_AerialEndDist, _AerialStartDist + 0.01), camDist);
                    color = lerp(color, _AerialColor.rgb, saturate(aerial * (_AerialStrength + lowFactor * 0.20h)));
                }

                color += emission;
                color = MixFog(color, input.fogFactor);

                return half4(color, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowCasterVert
            #pragma fragment ShadowCasterFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StylizedWorldLitInput.hlsl"
            #include "../../PixelPass/ShaderLibrary/Passes/PixelPassShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVert
            #pragma fragment DepthOnlyFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StylizedWorldLitInput.hlsl"
            #include "../../PixelPass/ShaderLibrary/Passes/PixelPassDepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "StylizedWorldLitInput.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl"

            struct WorldDN_Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct WorldDN_Varyings
            {
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            WorldDN_Varyings DepthNormalsVert(WorldDN_Attributes input)
            {
                WorldDN_Varyings output = (WorldDN_Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = NormalizeNormalPerVertex(normalInputs.normalWS);
                output.positionCS = TransformObjectToHClip(positionOS);
                return output;
            }

            void DepthNormalsFrag(
                WorldDN_Varyings input
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

            #if defined(_GBUFFER_NORMALS_OCT)
                float3 normalWS = normalize(input.normalWS);
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                outNormalWS = half4(packedNormalWS, 0.0);
            #else
                outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            #endif

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/Meta"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
