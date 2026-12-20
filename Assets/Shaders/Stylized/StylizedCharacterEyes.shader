Shader "Stylized/Character Eyes"
{
    Properties
    {
        [MainTexture] _ScleraMap("Sclera Map", 2D) = "black" {}
        _IrisMap("Iris Map", 2D) = "black" {}
        _LashMap("Lash Map", 2D) = "black" {}
        _BrowMap("Brow Map", 2D) = "black" {}
        _ShutMap("Shut Lash Map", 2D) = "black" {}
        [MainColor] _BaseColor("Tint Color", Color) = (0.957, 0.933, 0.933, 1.0)

        [Header(Eye State)]
        [Toggle] _IsBrow("Brow Layer Mode", Float) = 0.0
        [Toggle] _IsLit("Shade With Face Cel Light", Float) = 1.0
        _EyeShut("Blink Shut (0-1)", Range(0.0, 1.0)) = 0.0
        _EyeGaze("Gaze UV Offset (XY)", Vector) = (0.0, 0.0, 0.0, 0.0)
        _LodBias("Texture Sharpness LOD Bias", Range(-1.5, 0.0)) = -0.6

        [Header(Cel Shading Match)]
        _CelThresholdLow("Cel Threshold Low", Range(0.0, 1.5)) = 0.32
        _CelThresholdHigh("Cel Threshold High", Range(0.0, 1.5)) = 0.48
        _CharAmbientColor("Shadow Ambient Floor", Color) = (0.19, 0.21, 0.31, 1.0)
        _ShadowBiasColor("Cool Shadow Bias", Color) = (0.05, 0.07, 0.15, 1.0)
        _CharKeyColor("Warm Key Lift Color", Color) = (0.24, 0.22, 0.19, 1.0)
        _CharKeyDir("Warm Key Direction", Vector) = (-0.42, 0.55, 0.72, 0.0)
        _FaceLightBoost("Face Shadow Lift", Range(0.0, 0.5)) = 0.14
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.80

        [HideInInspector] _BaseMap("Base Map Fallback", 2D) = "white" {}
        [HideInInspector] _ImpactSilhouetteTone("Impact Silhouette Tone", Float) = 0.25

        // Vertex VFX compatibility (PixelPassSmearEffect). Strength 0 leaves vertices untouched.
        [HideInInspector] _SmearCurrentPositionWS("Smear Current Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SmearPreviousPositionWS("Smear Previous Position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SmearStrength("Smear Strength", Float) = 0.0
        [HideInInspector] _SmearMaxDistance("Smear Max Distance", Float) = 1.0
        [HideInInspector] _SmearNoiseScale("Smear Noise Scale", Float) = 0.0

        // Colorized manga motion deformation compatibility (syncs eyes flush with deformed head; 0 = untouched)
        [HideInInspector] _MangaDeformPivotWS("Manga Deform Pivot WS", Vector) = (0, 1, 0, 2.1)
        [HideInInspector] _MangaDeformDirWS("Manga Deform Dir WS", Vector) = (0, 0, 1, 0)
        [HideInInspector] _MangaDeformParams("Manga Deform Params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MangaSmearParams("Manga Smear Params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MangaAccentColor("Manga Accent Color", Color) = (0.24, 0.78, 1.0, 0.45)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardEyes"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -4, -4

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffectProperties.hlsl"

            TEXTURE2D(_ScleraMap); SAMPLER(sampler_ScleraMap);
            TEXTURE2D(_IrisMap);   SAMPLER(sampler_IrisMap);
            TEXTURE2D(_LashMap);   SAMPLER(sampler_LashMap);
            TEXTURE2D(_BrowMap);   SAMPLER(sampler_BrowMap);
            TEXTURE2D(_ShutMap);   SAMPLER(sampler_ShutMap);

            CBUFFER_START(UnityPerMaterial)
            float4 _ScleraMap_ST;
            half4 _BaseColor;
            half4 _CharAmbientColor;
            half4 _ShadowBiasColor;
            half4 _CharKeyColor;
            float4 _CharKeyDir;
            float4 _EyeGaze;
            half _IsBrow;
            half _IsLit;
            half _EyeShut;
            float _LodBias;
            half _CelThresholdLow;
            half _CelThresholdHigh;
            half _FaceLightBoost;
            half _CloudShadeStrength;
            half _ImpactSilhouetteTone;
            float4 _MangaDeformPivotWS;
            float4 _MangaDeformDirWS;
            float4 _MangaDeformParams;
            float4 _MangaSmearParams;
            half4 _MangaAccentColor;
            PIXELPASS_VERTEX_EFFECT_PROPERTIES
            CBUFFER_END

            half _StylizedCharLightActive;
            half4 _StylizedCharAmbientGlobal;
            half4 _StylizedCharKeyGlobal;
            half _StylizedCharFaceLiftGlobal;
            half _StylizedCharEyeMult;
            half _StylizedWeatherWet;
            half _StylizedWeatherFog;
            half4 _StylizedWeatherFogColor;

            #include "../../PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"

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
                float3 positionWS = TransformObjectToWorld(positionOS);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                // Deform eyes cleanly in lockstep with the character's face (allowContourSpikes=0 keeps eyes crisp & un-torn)
                half mangaSmearT = 0.0h;
                half mangaTrailMask = 0.0h;
                positionWS = StylizedApplyMangaDeformWS(positionWS, normalWS, 0.0, 1.0, mangaSmearT, mangaTrailMask);
                float4 positionCS = TransformWorldToHClip(positionWS);

                output.positionWS = positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalWS);
                output.uv = input.uv;
                output.positionCS = positionCS;
                output.fogFactor = ComputeFogFactor(positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                VertexPositionInputs posInputs = (VertexPositionInputs)0;
                posInputs.positionWS = positionWS;
                posInputs.positionCS = positionCS;
                output.shadowCoord = GetShadowCoord(posInputs);
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                {
                    discard;
                }

                half4 eyeSample;
                if (_IsBrow > 0.5h)
                {
                    eyeSample = SAMPLE_TEXTURE2D_BIAS(_BrowMap, sampler_BrowMap, saturate(uv), _LodBias);
                }
                else
                {
                    half4 scl = SAMPLE_TEXTURE2D_BIAS(_ScleraMap, sampler_ScleraMap, saturate(uv), _LodBias);
                    half4 iris = SAMPLE_TEXTURE2D_BIAS(_IrisMap, sampler_IrisMap, saturate(uv - _EyeGaze.xy), _LodBias);
                    half4 lash = SAMPLE_TEXTURE2D_BIAS(_LashMap, sampler_LashMap, saturate(uv), _LodBias);
                    half4 shut = SAMPLE_TEXTURE2D_BIAS(_ShutMap, sampler_ShutMap, saturate(uv), _LodBias);

                    half3 eyeCol = lerp(scl.rgb, iris.rgb, iris.a * scl.a);
                    eyeCol = lerp(eyeCol, lash.rgb, lash.a);
                    half4 openEye = half4(eyeCol, max(scl.a, lash.a));
                    eyeSample = lerp(openEye, shut, saturate(_EyeShut));
                }

                half alpha = eyeSample.a * _BaseColor.a;
                if (alpha <= 0.01h)
                {
                    discard;
                }

                half3 albedo = eyeSample.rgb * _BaseColor.rgb;
                half3 color = albedo;

                if (_IsLit > 0.5h)
                {
                    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                    half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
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
                    half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                    half ndotl = saturate(dot(normalWS, mainLight.direction));
                    half3 directDiffuse = albedo * mainLight.color * (ndotl * mainLight.distanceAttenuation * mainLight.shadowAttenuation * cloudShade);

                    half albLum = max(StylizedLuminance(albedo), 0.04h);
                    half dirLum = StylizedLuminance(directDiffuse);
                    half litRatio = clamp(dirLum / albLum, 0.0h, 2.5h);
                    half celLow = min(_CelThresholdLow, _CelThresholdHigh - 0.001h);
                    half cel = smoothstep(celLow, _CelThresholdHigh, litRatio);

                    half3 charAmbient = _StylizedCharLightActive > 0.5h ? _StylizedCharAmbientGlobal.rgb : _CharAmbientColor.rgb;
                    half3 charKey = _StylizedCharLightActive > 0.5h ? _StylizedCharKeyGlobal.rgb : _CharKeyColor.rgb;
                    half faceBoost = _StylizedCharLightActive > 0.5h ? _StylizedCharFaceLiftGlobal : _FaceLightBoost;

                    half3 shadowCol = albedo * (charAmbient * 1.15h + _ShadowBiasColor.rgb + faceBoost * 0.55h);
                    half3 keyDir = SafeNormalize((half3)_CharKeyDir.xyz);
                    half keyRamp = smoothstep(0.0h, 0.35h, dot(normalWS, keyDir));
                    half3 litCol = albedo * (0.98h + charKey * keyRamp * 0.55h) + directDiffuse * 0.18h;
                    color = lerp(shadowCol, litCol, cel);
                }
                else if (_StylizedCharLightActive > 0.5h)
                {
                    color *= max(_StylizedCharEyeMult, 0.5h);
                }

                if (_StylizedCharLightActive > 0.5h)
                {
                    // Gentle cool tint in rain without washing out eye irises into milky fog
                    color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.90h, 0.93h, 0.99h), saturate(_StylizedWeatherWet) * 0.22h);
                }

                color = MixFog(color, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
