Shader "Hidden/PixelPass/VolumetricLight"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "VolumetricLight"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../ShaderLibrary/PixelPassWorldClouds.hlsl"

            TEXTURE2D_X(_BlitTexture);
            SAMPLER(sampler_BlitTexture);

            float4 _PPGodRayParams;
            int _PPGodRaySteps;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float linearDepth : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;

                float rawDepth = SampleSceneDepth(output.uv);
                output.worldPos = ComputeWorldSpacePosition(output.uv, rawDepth, UNITY_MATRIX_I_VP);
                output.linearDepth = Linear01Depth(rawDepth, _ZBufferParams);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, input.uv);
                if (_PPGodRayParams.w < 0.5)
                    return scene;

                Light mainLight = GetMainLight();
                float3 lightDir = mainLight.direction;
                float intensity = _PPGodRayParams.x;
                float marchLength = _PPGodRayParams.y;
                float depthFadePower = _PPGodRayParams.z;
                int steps = max(_PPGodRaySteps, 1);

                float4 surfaceShadowCoord = TransformWorldToShadowCoord(input.worldPos);
                Light surfaceLight = GetMainLight(surfaceShadowCoord);
                half surfaceCloud = (half)PixelPassSampleCloudShade(input.worldPos);
                half surfaceLit = min(surfaceLight.shadowAttenuation, surfaceCloud);
                half shadowNeed = 1.0h - surfaceLit;

                half accum = 0.0h;
                float stepLen = marchLength / steps;
                UNITY_LOOP for (int i = 0; i < steps; ++i)
                {
                    float3 sampleWS = input.worldPos + lightDir * ((i + 0.5) * stepLen);
                    float4 shadowCoord = TransformWorldToShadowCoord(sampleWS);
                    Light sampleLight = GetMainLight(shadowCoord);
                    half cloud = (half)PixelPassSampleCloudShade(sampleWS);
                    half lit = min(sampleLight.shadowAttenuation, cloud);
                    accum += (1.0h - lit);
                }
                accum /= steps;

                half depthFade = pow(saturate(input.linearDepth), depthFadePower);
                half3 rays = mainLight.color * accum * shadowNeed * depthFade * intensity;
                return half4(scene.rgb + rays, scene.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
