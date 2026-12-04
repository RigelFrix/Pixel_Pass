Shader "Stylized/Character Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clipping", Float) = 0.0
        [Toggle(_RECEIVE_SHADOWS_OFF)] _ReceiveShadowsOff("Disable Shadow Receiving", Float) = 0.0

        [Header(Genshin Cel Shading)]
        _CelThresholdLow("Cel Threshold Low", Range(0.0, 1.5)) = 0.32
        _CelThresholdHigh("Cel Threshold High", Range(0.0, 1.5)) = 0.48
        _CharAmbientColor("Shadow Ambient Floor", Color) = (0.19, 0.21, 0.31, 1.0)
        _ShadowBiasColor("Cool Shadow Bias", Color) = (0.05, 0.07, 0.15, 1.0)
        _CharKeyColor("Warm Key Lift Color", Color) = (0.24, 0.22, 0.19, 1.0)
        _CharKeyDir("Warm Key Direction", Vector) = (-0.42, 0.55, 0.72, 0.0)
        _DirectDiffuseFill("Direct Light Fill", Range(0.0, 1.0)) = 0.18
        _AmbientSHStrength("Scene Ambient SH Blend", Range(0.0, 1.0)) = 0.16

        [Header(Subsurface Terminator)]
        _SssCenter("SSS Band Center", Range(0.0, 1.2)) = 0.40
        _SssWidth("SSS Band Width", Range(0.02, 0.5)) = 0.13
        _SssColor("Body SSS Tint", Color) = (0.18, 0.08, 0.03, 1.0)
        _FaceSssColor("Face SSS Tint", Color) = (0.30, 0.13, 0.05, 1.0)
        [Toggle] _IsFace("Face Material Mode", Float) = 0.0
        _FaceLightBoost("Face Shadow Lift", Range(0.0, 0.5)) = 0.14

        [Header(Stepped Rim and Hair Angel Ring)]
        _RimColor("Rim Color", Color) = (1.0, 0.94, 0.84, 1.0)
        _RimLow("Rim Threshold Low", Range(0.0, 1.0)) = 0.58
        _RimHigh("Rim Threshold High", Range(0.0, 1.0)) = 0.78
        _RimStrength("Rim Strength", Range(0.0, 1.5)) = 0.18
        [Toggle] _IsHair("Hair Material Mode", Float) = 0.0
        _HairSheenColor("Hair Angel Ring Color", Color) = (0.95, 0.97, 1.0, 1.0)
        _HairSheenStrength("Hair Angel Ring Strength", Range(0.0, 1.0)) = 0.22

        [Header(Albedo Tinted Outline)]
        [Toggle] _OutlineEnabled("Enable Outline", Float) = 1.0
        _OutlineWidthPx("Outline Width (Screen px)", Range(0.0, 4.0)) = 1.15
        _OutlineDarken("Outline Darkness Multiplier", Range(0.2, 2.0)) = 1.0
        _OutlineZBias("Outline Depth Bias", Range(0.0, 0.01)) = 0.0005

        [Header(World and Emission)]
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.80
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

        // ------------------------------------------------------------------
        // Pass 1: Genshin-style Character Cel Lighting (RigelFrix withCharLight)
        // ------------------------------------------------------------------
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

            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassCustomLights.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl"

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
                half fogFactor : TEXCOORD3;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD4;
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
                output.positionCS = posInputs.positionCS;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(posInputs);
            #endif

                return output;
            }

            half3 AccumulateDirectLight(Light light, half3 albedo, half3 normalWS)
            {
                half ndotl = saturate(dot(normalWS, light.direction));
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                return albedo * light.color * (ndotl * atten);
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

                half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                half3 directDiffuse = 0.0h;

            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                {
                    directDiffuse += AccumulateDirectLight(mainLight, albedo, normalWS) * cloudShade;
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
                    directDiffuse += AccumulateDirectLight(light, albedo, normalWS);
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
                    directDiffuse += AccumulateDirectLight(light, albedo, normalWS);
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
                        directDiffuse += albedo * customColor * customBand;
                    }
                }

                // Genshin-style 2-tone cel evaluation (RigelFrix world.js withCharLight)
                half albLum = max(StylizedLuminance(albedo), 0.04h);
                half dirLum = StylizedLuminance(directDiffuse);
                half litRatio = clamp(dirLum / albLum, 0.0h, 2.5h);

                half celLow = min(_CelThresholdLow, _CelThresholdHigh - 0.001h);
                half cel = smoothstep(celLow, _CelThresholdHigh, litRatio);

                // Warm subsurface scattering band right along the shadow terminator
                half sssArg = (litRatio - _SssCenter) / max(_SssWidth, 0.01h);
                half sssBand = exp(-(sssArg * sssArg));
                half3 sssTintColor = _IsFace > 0.5h ? _FaceSssColor.rgb : _SssColor.rgb;
                half3 sssTint = albedo * sssTintColor * sssBand;

                // Shadow pole: cool ambient floor with subtle extra lift on face materials
                half faceLift = _IsFace > 0.5h ? (_FaceLightBoost * 0.55h) : 0.0h;
                half3 shadowCol = albedo * (_CharAmbientColor.rgb * 1.15h + _ShadowBiasColor.rgb + faceLift);

                // Lit pole: crisp albedo with directional warm key highlight + gentle direct fill
                half3 keyDir = SafeNormalize((half3)_CharKeyDir.xyz);
                half keyRamp = smoothstep(0.0h, 0.35h, dot(normalWS, keyDir));
                half3 litCol = albedo * (0.98h + _CharKeyColor.rgb * keyRamp * 0.55h) + directDiffuse * _DirectDiffuseFill;

                half3 color = lerp(shadowCol, litCol, cel) + sssTint;

                // Subtle scene SH tint so the character harmonizes with Unity skybox / lighting
                color += albedo * SampleSH(normalWS) * (_AmbientSHStrength * cloudShade);

                // Stepped stylized rim highlight (stronger on lit side)
                half ndotv = saturate(dot(normalWS, viewDirWS));
                half rimLow = min(_RimLow, _RimHigh - 0.001h);
                half cRim = smoothstep(rimLow, _RimHigh, 1.0h - ndotv) * (0.25h + 0.75h * cel);
                half rimStrength = _IsHair > 0.5h ? max(_RimStrength, 0.28h) : _RimStrength;
                color += _RimColor.rgb * (cRim * rimStrength * cloudShade);

                // Hair angel-ring sheen band (RigelFrix world.js hair branch)
                if (_IsHair > 0.5h)
                {
                    half sheen = smoothstep(0.62h, 0.86h, normalWS.y) *
                                 smoothstep(0.20h, 0.65h, abs(normalWS.z)) *
                                 cel;
                    color += _HairSheenColor.rgb * (sheen * _HairSheenStrength * cloudShade);
                }

                color += emission;
                color = MixFog(color, input.fogFactor);

                return half4(color, alpha);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Pass 2: Clip-Space Albedo-Tinted Inverted-Hull Outline (RigelFrix inkMaterial)
        // Executed automatically by URP Forward (SRPDefaultUnlit) with zero extra render passes.
        // ------------------------------------------------------------------
        Pass
        {
            Name "Outline"
            Tags
            {
                "LightMode" = "SRPDefaultUnlit"
            }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

            #include "StylizedCharacterLitInput.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl"

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings OutlineVert(OutlineAttributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                if (_OutlineEnabled < 0.5h || _OutlineWidthPx <= 0.001)
                {
                    output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
                    return output;
                }

                float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);
                float3 positionWS = TransformObjectToWorld(positionOS);
                float4 positionCS = TransformWorldToHClip(positionWS);

                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 normalVS = TransformWorldToViewDir(normalWS, true);
                float2 clipNormal = mul(UNITY_MATRIX_P, float4(normalVS, 0.0)).xy;
                float clipLen = length(clipNormal);
                clipNormal = clipLen > 1e-5 ? (clipNormal / clipLen) : float2(0.0, 1.0);

                // Constant screen-pixel thickness at any zoom or resolution (orthographic & perspective)
                float2 viewport = max(_ScreenParams.xy, float2(1.0, 1.0));
                positionCS.xy += clipNormal * (_OutlineWidthPx * 2.0 / viewport) * positionCS.w;

                // Push outline slightly back along depth to prevent z-fighting with front faces
            #if defined(UNITY_REVERSED_Z)
                positionCS.z -= _OutlineZBias * positionCS.w;
            #else
                positionCS.z += _OutlineZBias * positionCS.w;
            #endif

                output.positionCS = positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positionCS.z);

                return output;
            }

            half4 OutlineFrag(OutlineVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                if (_OutlineEnabled < 0.5h || _OutlineWidthPx <= 0.001)
                {
                    clip(-1.0);
                }

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

                // Genshin albedo-tinted plum-charcoal ink (RigelFrix world-niko.js inkMaterial)
                half3 baseInk = saturate(albedoAlpha.rgb * _BaseColor.rgb);
                half3 genshinInk = baseInk * lerp(
                    half3(0.16h, 0.13h, 0.20h),
                    baseInk * half3(0.22h, 0.17h, 0.24h),
                    0.5h) + half3(0.012h, 0.008h, 0.018h);

                half3 color = genshinInk * _OutlineDarken;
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
            #include "StylizedCharacterLitInput.hlsl"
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
            #include "StylizedCharacterLitInput.hlsl"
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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StylizedCharacterLitInput.hlsl"
            #include "../../PixelPass/ShaderLibrary/Passes/PixelPassDepthNormalsPass.hlsl"
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/Meta"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
