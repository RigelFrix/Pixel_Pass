Shader "Hidden/PixelPass/OutlinedPixelate"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        Cull Off
        ZWrite Off
        ZTest Always

        HLSLINCLUDE
        #pragma target 2.0
        #pragma editor_sync_compilation
        #pragma vertex Vert

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

        TEXTURE2D_X(_SourceTexture);
        TEXTURE2D_X(_LowColorTexture);
        TEXTURE2D_X_FLOAT(_LowDepthTexture);
        TEXTURE2D_X(_LowNormalTexture);
        TEXTURE2D_X(_LowMaskTexture);
        TEXTURE2D_X(_LowOutlineMaskTexture);
        TEXTURE2D_X_FLOAT(_LowEdgeTexture);
        TEXTURE2D_X(_CompositeTexture);

        float4 _LowResolution;
        float _NormalEdgeStrength;
        float _DepthEdgeStrength;
        float _UseLayerMask;
        float _UseOutlineMask;

        float SampleReferenceDepth(float2 uv)
        {
            float depth = SampleSceneDepth(uv);

            #if UNITY_REVERSED_Z
            depth = 1.0 - depth;
            #endif

            return depth;
        }

        float3 SampleViewNormal(float2 uv)
        {
            float3 normalWS = SampleSceneNormals(uv);
            return normalize(mul((float3x3)UNITY_MATRIX_V, normalWS));
        }

        float SampleStoredMask(float2 uv)
        {
            if (_UseLayerMask <= 0.5)
                return 1.0;

            return SAMPLE_TEXTURE2D_X(_LowMaskTexture, sampler_PointClamp, uv).r;
        }

        float SampleStoredOutlineMask(float2 uv)
        {
            if (_UseOutlineMask <= 0.5)
                return 0.0;

            return SAMPLE_TEXTURE2D_X(_LowOutlineMaskTexture, sampler_PointClamp, uv).r;
        }

        float SampleStoredEdge(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_LowEdgeTexture, sampler_PointClamp, uv).r;
        }

        float SampleStoredDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_LowDepthTexture, sampler_PointClamp, uv).r;
        }

        float SampleDepthOffset(float2 uv, int offsetX, int offsetY)
        {
            float2 sampleUv = uv + float2(offsetX, offsetY) * _LowResolution.zw;
            return SampleStoredDepth(sampleUv);
        }

        float3 SampleStoredNormal(float2 uv)
        {
            float3 normal = SAMPLE_TEXTURE2D_X(_LowNormalTexture, sampler_PointClamp, uv).xyz;
            return normalize(normal);
        }

        float3 SampleNormalOffset(float2 uv, int offsetX, int offsetY)
        {
            float2 sampleUv = uv + float2(offsetX, offsetY) * _LowResolution.zw;
            return SampleStoredNormal(sampleUv);
        }

        float DepthEdgeIndicator(float2 uv, float depth)
        {
            float diff = 0.0;
            diff += saturate(SampleDepthOffset(uv, 1, 0) - depth);
            diff += saturate(SampleDepthOffset(uv, -1, 0) - depth);
            diff += saturate(SampleDepthOffset(uv, 0, 1) - depth);
            diff += saturate(SampleDepthOffset(uv, 0, -1) - depth);

            return floor(smoothstep(0.01, 0.02, diff) * 2.0) * 0.5;
        }

        float NeighborNormalEdgeIndicator(float2 uv, int offsetX, int offsetY, float depth, float3 normal)
        {
            float neighborDepth = SampleDepthOffset(uv, offsetX, offsetY);
            float depthDiff = neighborDepth - depth;

            float3 neighborNormal = SampleNormalOffset(uv, offsetX, offsetY);
            float3 normalEdgeBias = float3(1.0, 1.0, 1.0);

            float normalDiff = dot(normal - neighborNormal, normalEdgeBias);
            float normalIndicator = saturate(smoothstep(-0.01, 0.01, normalDiff));
            float depthIndicator = saturate(sign(depthDiff * 0.25 + 0.0025));

            return (1.0 - dot(normal, neighborNormal)) * depthIndicator * normalIndicator;
        }

        float NormalEdgeIndicator(float2 uv, float depth, float3 normal)
        {
            float indicator = 0.0;
            indicator += NeighborNormalEdgeIndicator(uv, 0, -1, depth, normal);
            indicator += NeighborNormalEdgeIndicator(uv, 0, 1, depth, normal);
            indicator += NeighborNormalEdgeIndicator(uv, -1, 0, depth, normal);
            indicator += NeighborNormalEdgeIndicator(uv, 1, 0, depth, normal);

            return step(0.1, indicator);
        }

        float EdgeStrength(float2 uv)
        {
            float depth = SampleStoredDepth(uv);
            float3 normal = SampleStoredNormal(uv);

            float depthEdge = _DepthEdgeStrength > 0.0 ? DepthEdgeIndicator(uv, depth) : 0.0;
            float normalEdge = _NormalEdgeStrength > 0.0 ? NormalEdgeIndicator(uv, depth, normal) : 0.0;

            return depthEdge > 0.0
                ? (1.0 - _DepthEdgeStrength * depthEdge)
                : (1.0 + _NormalEdgeStrength * normalEdge);
        }
        ENDHLSL

        Pass
        {
            Name "CopySource"

            HLSLPROGRAM
            #pragma fragment FragCopySource

            float4 FragCopySource(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_PointClamp, input.texcoord);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CopyDepth"

            HLSLPROGRAM
            #pragma fragment FragCopyDepth

            float FragCopyDepth(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return SampleReferenceDepth(input.texcoord);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CopyNormals"

            HLSLPROGRAM
            #pragma fragment FragCopyNormals

            float4 FragCopyNormals(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return float4(SampleViewNormal(input.texcoord), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "EdgeFactor"

            HLSLPROGRAM
            #pragma fragment FragEdgeFactor

            float FragEdgeFactor(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return EdgeStrength(input.texcoord);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"

            HLSLPROGRAM
            #pragma fragment FragComposite

            float4 FragComposite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float4 color = SAMPLE_TEXTURE2D_X(_LowColorTexture, sampler_PointClamp, uv);

                if (_UseLayerMask > 0.5 && SampleStoredMask(uv) < 0.5)
                    return color;

                return color * SampleStoredEdge(uv);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Upscale"

            HLSLPROGRAM
            #pragma fragment FragUpscale

            float4 FragUpscale(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 originalColor = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_PointClamp, uv);

                if (SampleStoredMask(uv) >= 0.5)
                    return SAMPLE_TEXTURE2D_X(_CompositeTexture, sampler_PointClamp, uv);

                if (SampleStoredOutlineMask(uv) >= 0.5)
                    return originalColor * SampleStoredEdge(uv);

                return originalColor;
            }
            ENDHLSL
        }
    }
}
