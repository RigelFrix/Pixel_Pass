Shader "Hidden/ScreenImpact/VefectsImpactFramePort"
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
            Name "VefectsImpactFramePort"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "VefectsImpactFramePort.hlsl"

            TEXTURE2D_X(_SourceTexture);

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float2 sampleUV = VefectsMirrorUV(uv + VefectsDistortOffset(uv));
                float4 warped = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, sampleUV);
                float3 color = VefectsGrade(warped.rgb);
                return float4(color, warped.a);
            }
            ENDHLSL
        }
    }
}
