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

        // Owns the low resolution depth and normal buffers plus every outline tuning constant.
        #include "../ShaderLibrary/PixelPassEdge.hlsl"

        TEXTURE2D_X(_SourceTexture);
        TEXTURE2D_X(_LowMaskTexture);
        TEXTURE2D_X(_LowOutlineMaskTexture);
        TEXTURE2D_X(_LowOutlineExcludeMaskTexture);
        TEXTURE2D_X_FLOAT(_LowEdgeTexture);
        TEXTURE2D_X(_CompositeTexture);

        float4 _SubPixelOffset;
        float _UseLayerMask;
        float _UseOutlineMask;
        float _UseOutlineExcludeMask;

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

        float SampleStoredOutlineExcludeMask(float2 uv)
        {
            if (_UseOutlineExcludeMask <= 0.5)
                return 0.0;

            return SAMPLE_TEXTURE2D_X(_LowOutlineExcludeMaskTexture, sampler_PointClamp, uv).r;
        }

        float SampleStoredEdge(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_LowEdgeTexture, sampler_PointClamp, uv).r;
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
                return PixelPassEdgeStrength(input.texcoord);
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

                if (_UseOutlineExcludeMask > 0.5 && SampleStoredOutlineExcludeMask(uv) >= 0.5)
                    return color;

                return float4(PixelPassApplyEdge(color.rgb, uv, SampleStoredEdge(uv)), color.a);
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

                // The camera was quantized onto the pixel grid before this frame rendered.
                // Sampling the low resolution buffers at a fractional grid offset slides the
                // block boundaries across the screen at full screen precision, which restores
                // smooth motion while everything inside a block stays locked to the grid.
                float2 lowUv = uv + _SubPixelOffset.xy;
                // Snap to texel centre so sub-pixel camera motion cannot pull neighbour colours through the outline.
                float2 lowPixel = floor(lowUv * _LowResolution.xy);
                lowUv = (lowPixel + 0.5) * _LowResolution.zw;

                float4 originalColor = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_PointClamp, uv);

                if (SampleStoredMask(lowUv) >= 0.5)
                    return SAMPLE_TEXTURE2D_X(_CompositeTexture, sampler_PointClamp, lowUv);

                if (SampleStoredOutlineMask(lowUv) >= 0.5)
                {
                    return float4(
                        PixelPassApplyEdge(originalColor.rgb, lowUv, SampleStoredEdge(lowUv)),
                        originalColor.a);
                }

                return originalColor;
            }
            ENDHLSL
        }
    }
}
