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

            #define PIXELPASS_MAX_CUSTOM_LIGHTS 8

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _HighlightColor;
            half4 _ShadowColor;
            half4 _SpecularColor;
            half4 _RimColor;
            half _Cutoff;
            half _Smoothness;
            half _ShadeSteps;
            half _AmbientStrength;
            half _BandSoftness;
            half _SpecularThreshold;
            half _SpecularStrength;
            half _RimPower;
            half _RimStrength;
            CBUFFER_END

            int _PixelPassCustomLightCount;
            float4 _PixelPassCustomLightPositionType[PIXELPASS_MAX_CUSTOM_LIGHTS];
            float4 _PixelPassCustomLightColorIntensity[PIXELPASS_MAX_CUSTOM_LIGHTS];
            float4 _PixelPassCustomLightDirectionRange[PIXELPASS_MAX_CUSTOM_LIGHTS];
            float4 _PixelPassCustomLightSpotAndStepData[PIXELPASS_MAX_CUSTOM_LIGHTS];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD3;
            #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half QuantizeLightWithSettings(half lightValue, half stepCount, half softness)
            {
                half clampedValue = saturate(lightValue);
                half levels = max(stepCount - 1.0h, 1.0h);
                half scaledValue = clampedValue * levels;

                if (softness <= 0.0001h)
                    return floor(scaledValue + 0.0001h) / levels;

                half bandFloor = floor(scaledValue);
                half bandFraction = frac(scaledValue);
                half bandWidth = max(fwidth(scaledValue) * softness * 2.0h, 0.0001h);
                half bandBlend = smoothstep(0.5h - bandWidth, 0.5h + bandWidth, bandFraction);

                return saturate((bandFloor + bandBlend) / levels);
            }

            half QuantizeLight(half lightValue)
            {
                return QuantizeLightWithSettings(lightValue, _ShadeSteps, _BandSoftness);
            }

            half3 ShadeAlbedo(half3 albedo, half lightBand)
            {
                return albedo * lerp(_ShadowColor.rgb, _HighlightColor.rgb, lightBand);
            }

            half EvaluateLightBand(Light light, half3 normalWS)
            {
                half diffuse = saturate(dot(normalWS, light.direction));
                diffuse *= light.distanceAttenuation;
                diffuse *= light.shadowAttenuation;
                return QuantizeLight(diffuse);
            }

            half EvaluateCelSpecular(Light light, half3 normalWS, half3 viewDirectionWS)
            {
                half3 halfVector = SafeNormalize(light.direction + viewDirectionWS);
                half specular = pow(saturate(dot(normalWS, halfVector)), lerp(8.0h, 96.0h, _Smoothness));
                half steppedSpecular = step(_SpecularThreshold, specular);
                steppedSpecular *= light.distanceAttenuation * light.shadowAttenuation;
                return steppedSpecular * _SpecularStrength;
            }

            half EvaluateRim(half3 normalWS, half3 viewDirectionWS)
            {
                half rim = 1.0h - saturate(dot(normalWS, viewDirectionWS));
                rim = pow(rim, _RimPower);
                return rim * _RimStrength;
            }

            float EvaluateCustomDistanceAttenuation(float distanceSqr, float range)
            {
                float safeRange = max(range, 0.01);
                float normalizedDistance = saturate(1.0 - distanceSqr / (safeRange * safeRange));
                return normalizedDistance * normalizedDistance;
            }

            float3 GetCustomLightDirectionAndAttenuation(int lightIndex, float3 positionWS, out float attenuation)
            {
                float4 positionType = _PixelPassCustomLightPositionType[lightIndex];
                float4 directionRange = _PixelPassCustomLightDirectionRange[lightIndex];
                float4 spotAndStepData = _PixelPassCustomLightSpotAndStepData[lightIndex];

                int lightType = (int)(positionType.w + 0.5);
                float3 forwardDirection = normalize(directionRange.xyz);

                if (lightType == 0)
                {
                    attenuation = 1.0;
                    return -forwardDirection;
                }

                float3 toLight = positionType.xyz - positionWS;
                float distanceSqr = max(dot(toLight, toLight), 0.0001);
                float3 lightDirection = toLight * rsqrt(distanceSqr);
                attenuation = EvaluateCustomDistanceAttenuation(distanceSqr, directionRange.w);

                if (lightType == 2)
                {
                    float3 lightToSurfaceDirection = -lightDirection;
                    float coneDot = dot(forwardDirection, lightToSurfaceDirection);
                    attenuation *= smoothstep(spotAndStepData.y, spotAndStepData.x, coneDot);
                }

                return lightDirection;
            }

            half EvaluateCustomLightBand(int lightIndex, float3 positionWS, half3 normalWS, out half3 lightColor, out half3 lightDirectionWS)
            {
                float4 colorIntensity = _PixelPassCustomLightColorIntensity[lightIndex];
                float4 spotAndStepData = _PixelPassCustomLightSpotAndStepData[lightIndex];

                float attenuation;
                float3 lightDirection = GetCustomLightDirectionAndAttenuation(lightIndex, positionWS, attenuation);
                half diffuse = saturate(dot(normalWS, lightDirection));
                diffuse *= attenuation;

                lightColor = colorIntensity.rgb * colorIntensity.a;
                lightDirectionWS = lightDirection;

                return QuantizeLightWithSettings(diffuse, spotAndStepData.z, spotAndStepData.w);
            }

            half EvaluateCustomLightSpecular(half3 lightDirectionWS, half3 normalWS, half3 viewDirectionWS, half lightBand)
            {
                half3 halfVector = SafeNormalize(lightDirectionWS + viewDirectionWS);
                half specular = pow(saturate(dot(normalWS, halfVector)), lerp(8.0h, 96.0h, _Smoothness));
                half steppedSpecular = step(_SpecularThreshold, specular);
                return steppedSpecular * _SpecularStrength * lightBand;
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

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionWS = positionInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = positionInputs.positionCS;

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(positionInputs);
            #endif

                return output;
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
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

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
                color += albedo * SampleSH(normalWS) * _AmbientStrength;

            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                {
                    half mainBand = EvaluateLightBand(mainLight, normalWS);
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
                    half customLightBand = EvaluateCustomLightBand(customLightIndex, input.positionWS, normalWS, customLightColor, customLightDirection);

                    if (customLightBand <= 0.0h)
                        continue;

                    half customLightSpecular = EvaluateCustomLightSpecular(customLightDirection, normalWS, viewDirectionWS, customLightBand);
                    AccumulateLight(albedo, normalWS, viewDirectionWS, customLightColor, customLightBand, customLightSpecular, color);
                }

                color += _RimColor.rgb * EvaluateRim(normalWS, viewDirectionWS);
                color += emission;

                return half4(color, alpha);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/Meta"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
