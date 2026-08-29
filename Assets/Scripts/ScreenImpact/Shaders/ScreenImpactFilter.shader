Shader "Hidden/ScreenImpact/Filter"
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
            Name "ScreenImpactFilter"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "ScreenImpactFrame.hlsl"

            TEXTURE2D_X(_SourceTexture);

            float4 _ImpactTint;
            float _FlashAmount;

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 identity = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, uv);
                float2 sampleUV = ScreenImpactMirrorUV(ScreenImpactDistortUV(uv));
                float4 source = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, sampleUV);

                // Grade the warped sample. The silhouette mask is read at the warped UV too,
                // so floored objects still ride the radial distortion; the per-pixel fallback
                // classifies from the unwarped identity to keep object tone stable.
                float3 color = ScreenImpactGradeColor(source.rgb);

                float amount = saturate(_FlashAmount);
                if (amount > 0.001)
                {
                    if (_ImpactDistortGradeBase.z > 0.5)
                        color = ScreenImpactSmartRecolor(color, identity.rgb, sampleUV, _ImpactTint.rgb, amount);
                    else
                        color = lerp(color, _ImpactTint.rgb, amount);
                }

                color = ScreenImpactApplyLutCore(color, uv, _ImpactTint.rgb);

                return float4(color, source.a);
            }
            ENDHLSL
        }
    }
}
