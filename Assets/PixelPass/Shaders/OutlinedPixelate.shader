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

        Pass
        {
            Name "OutlinedPixelate"

            HLSLPROGRAM
            #pragma target 2.0
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            TEXTURE2D_X_FLOAT(_LayerMaskTexture);

            float _PixelSize;
            float _NormalEdgeStrength;
            float _DepthEdgeStrength;
            float _UseLayerMask;
            float4 _RenderResolution;

            float2 SnapUV(float2 uv)
            {
                return (floor(_RenderResolution.xy * uv) + 0.5) * _RenderResolution.zw;
            }

            float SampleLayerMask(float2 uv)
            {
                if (_UseLayerMask <= 0.5)
                    return 1.0;

                return SAMPLE_TEXTURE2D_X(_LayerMaskTexture, sampler_PointClamp, uv).r;
            }

            float SampleReferenceDepth(float2 uv)
            {
                float depth = SampleSceneDepth(uv);

                #if UNITY_REVERSED_Z
                depth = 1.0 - depth;
                #endif

                return depth;
            }

            float SampleDepthOffset(float2 baseUv, int offsetX, int offsetY)
            {
                float2 sampleUv = baseUv + float2(offsetX, offsetY) * _RenderResolution.zw;
                return SampleReferenceDepth(sampleUv);
            }

            float3 SampleViewNormal(float2 uv)
            {
                float3 normalWS = SampleSceneNormals(uv);
                return normalize(mul((float3x3)UNITY_MATRIX_V, normalWS));
            }

            float3 SampleNormalOffset(float2 baseUv, int offsetX, int offsetY)
            {
                float2 sampleUv = baseUv + float2(offsetX, offsetY) * _RenderResolution.zw;
                return SampleViewNormal(sampleUv);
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

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 snappedUv = SnapUV(input.texcoord);
                float4 originalColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, input.texcoord);

                float currentMask = SampleLayerMask(input.texcoord);
                if (_UseLayerMask > 0.5 && currentMask < 0.5)
                    return originalColor;

                float snappedMask = SampleLayerMask(snappedUv);
                bool useSnappedSample = snappedMask >= 0.5;

                float4 snappedColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, snappedUv);
                float4 color = useSnappedSample ? snappedColor : originalColor;
                float2 effectUv = useSnappedSample ? snappedUv : input.texcoord;

                float depth = 0.0;
                float3 normal = 0.0;

                if (_DepthEdgeStrength > 0.0 || _NormalEdgeStrength > 0.0)
                {
                    depth = SampleReferenceDepth(effectUv);
                    normal = SampleViewNormal(effectUv);
                }

                float depthEdge = _DepthEdgeStrength > 0.0 ? DepthEdgeIndicator(effectUv, depth) : 0.0;
                float normalEdge = _NormalEdgeStrength > 0.0 ? NormalEdgeIndicator(effectUv, depth, normal) : 0.0;

                float edgeStrength = depthEdge > 0.0
                    ? (1.0 - _DepthEdgeStrength * depthEdge)
                    : (1.0 + _NormalEdgeStrength * normalEdge);

                return color * edgeStrength;
            }
            ENDHLSL
        }
    }
}
