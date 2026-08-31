Shader "PixelPass/Cel Character Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [Header(Cel Shading)]
        _ShadeSteps("Shade Steps", Range(2.0, 8.0)) = 3.0
        _HighlightColor("Highlight Tint", Color) = (1.0, 0.98, 0.94, 1.0)
        _ShadowColor("Shadow Tint", Color) = (0.42, 0.48, 0.62, 1.0)
        _AmbientStrength("Ambient Strength", Range(0.0, 2.0)) = 0.4
        _BandSoftness("Band Softness", Range(0.0, 1.0)) = 0.12

        [Header(Specular)]
        _SpecularThreshold("Specular Threshold", Range(0.0, 1.0)) = 0.82
        _SpecularStrength("Specular Strength", Range(0.0, 2.0)) = 0.22
        _SpecularColor("Specular Color", Color) = (1.0, 1.0, 1.0, 1.0)

        [Header(Rim Light)]
        _RimColor("Rim Color", Color) = (0.75, 0.85, 1.0, 1.0)
        _RimPower("Rim Power", Range(0.5, 8.0)) = 3.5
        _RimStrength("Rim Strength", Range(0.0, 2.0)) = 0.35

        [Header(Compatibility)]
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.35
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 0)
        _EmissionMap("Emission Map", 2D) = "white" {}
        [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0

        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _Blend("__blend", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
        [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _MainTex("Base Map", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)

        // Driven per renderer by PixelPassSmearEffect. Strength 0 leaves the vertex stage untouched.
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
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

            #include "CelCharacterLitInput.hlsl"
            #include "../ShaderLibrary/PixelPassCustomLights.hlsl"
            #include "../ShaderLibrary/PixelPassLighting.hlsl"
            #include "../ShaderLibrary/PixelPassForwardInput.hlsl"
            #include "../ShaderLibrary/PixelPassSurfaceVertex.hlsl"

            // The cel look pushes highlights tighter than the toon look does.
            #define CEL_SPECULAR_MIN_EXPONENT 8.0h
            #define CEL_SPECULAR_MAX_EXPONENT 96.0h

            half3 ShadeAlbedo(half3 albedo, half lightBand)
            {
                return albedo * lerp(_ShadowColor.rgb, _HighlightColor.rgb, lightBand);
            }

            half EvaluateLightBand(Light light, half3 normalWS)
            {
                return PixelPassEvaluateLightBand(light, normalWS, _ShadeSteps, _BandSoftness);
            }

            half EvaluateMainLightBand(Light light, half3 normalWS, float3 positionWS)
            {
                return PixelPassEvaluateMainLightBand(light, normalWS, positionWS, _ShadeSteps, _BandSoftness);
            }

            half EvaluateCelSpecular(Light light, half3 normalWS, half3 viewDirectionWS)
            {
                half steppedSpecular = PixelPassStepSpecular(
                    light.direction,
                    normalWS,
                    viewDirectionWS,
                    _Smoothness,
                    CEL_SPECULAR_MIN_EXPONENT,
                    CEL_SPECULAR_MAX_EXPONENT,
                    _SpecularThreshold);

                steppedSpecular *= light.distanceAttenuation * light.shadowAttenuation;
                return steppedSpecular * _SpecularStrength;
            }

            half EvaluateCustomLightSpecular(half3 lightDirectionWS, half3 normalWS, half3 viewDirectionWS, half lightBand)
            {
                half steppedSpecular = PixelPassStepSpecular(
                    lightDirectionWS,
                    normalWS,
                    viewDirectionWS,
                    _Smoothness,
                    CEL_SPECULAR_MIN_EXPONENT,
                    CEL_SPECULAR_MAX_EXPONENT,
                    _SpecularThreshold);

                return steppedSpecular * _SpecularStrength * lightBand;
            }

            half EvaluateRim(half3 normalWS, half3 viewDirectionWS)
            {
                half rim = 1.0h - saturate(dot(normalWS, viewDirectionWS));
                rim = pow(rim, _RimPower);
                return rim * _RimStrength;
            }

            void AccumulateLight(
                half3 albedo,
                half3 normalWS,
                half3 viewDirectionWS,
                half3 lightColor,
                half lightBand,
                half specular,
                inout half3 color)
            {
                color += ShadeAlbedo(albedo, lightBand) * lightColor;
                color += _SpecularColor.rgb * lightColor * specular;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);
                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                half3 emission = SampleEmission(input.uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
                uint meshRenderingLayers = GetMeshRenderingLayer();
                InputData inputData;
                PixelPassInitForwardInputData(input.positionWS, input.positionCS, inputData);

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

                half3 color = ShadeAlbedo(albedo, 0.0h);
                half cloudFill = (half)PixelPassSampleCloudShade(input.positionWS);
                color += albedo * SampleSH(normalWS) * _AmbientStrength * cloudFill;

            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                {
                    half mainBand = EvaluateMainLightBand(mainLight, normalWS, input.positionWS);
                    half mainSpecular = EvaluateCelSpecular(mainLight, normalWS, viewDirectionWS);
                    AccumulateLight(albedo, normalWS, viewDirectionWS, mainLight.color, mainBand, mainSpecular, color);
                }

            #if defined(USE_CLUSTER_LIGHT_LOOP)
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

                    half lightBand = EvaluateLightBand(light, normalWS);
                    half lightSpecular = EvaluateCelSpecular(light, normalWS, viewDirectionWS);
                    AccumulateLight(albedo, normalWS, viewDirectionWS, light.color, lightBand, lightSpecular, color);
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

                    half lightBand = EvaluateLightBand(light, normalWS);
                    half lightSpecular = EvaluateCelSpecular(light, normalWS, viewDirectionWS);
                    AccumulateLight(albedo, normalWS, viewDirectionWS, light.color, lightBand, lightSpecular, color);
                LIGHT_LOOP_END
            #endif

                int customLightCount = min(_PixelPassCustomLightCount, PIXELPASS_MAX_CUSTOM_LIGHTS);
                UNITY_LOOP for (int customLightIndex = 0; customLightIndex < customLightCount; ++customLightIndex)
                {
                    half3 customLightColor;
                    half3 customLightDirection;
                    half customLightBand = PixelPassEvaluateCustomLightBand(customLightIndex, input.positionWS, normalWS, customLightColor, customLightDirection);

                    if (customLightBand <= 0.0h)
                        continue;

                    half customLightSpecular = EvaluateCustomLightSpecular(customLightDirection, normalWS, viewDirectionWS, customLightBand);
                    AccumulateLight(albedo, normalWS, viewDirectionWS, customLightColor, customLightBand, customLightSpecular, color);
                }

                color += _RimColor.rgb * EvaluateRim(normalWS, viewDirectionWS) * cloudFill;
                color += emission;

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
            #include "CelCharacterLitInput.hlsl"
            #include "../ShaderLibrary/Passes/PixelPassShadowCasterPass.hlsl"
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
            #include "CelCharacterLitInput.hlsl"
            #include "../ShaderLibrary/Passes/PixelPassDepthOnlyPass.hlsl"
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CelCharacterLitInput.hlsl"
            #include "../ShaderLibrary/Passes/PixelPassDepthNormalsPass.hlsl"
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/Meta"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
