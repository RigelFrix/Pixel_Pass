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

        // Pass 0: Legacy Screen Impact (Tint / Vefects Grade / LUT Core) + 5-beat Anime Stages 1..5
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

            TEXTURE2D_X(_SourceTexture);

            #include "ScreenImpactFrame.hlsl"

            float4 _ImpactTint;
            float _FlashAmount;

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 identity = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, uv);

                // Anime Directional Impact path (5-beat sakuga impact frames with subject-only silhouette)
                if (_ImpactAnimeParams.x > 0.5)
                {
                    float3 animeColor = ScreenImpactEvaluateAnimeImpact(uv, identity.rgb);
                    return float4(animeColor, identity.a);
                }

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

        // Pass 1: Original Stage 6 Procedural Kinetic Ink Fracture (preserved pre-overhaul anime look)
        Pass
        {
            Name "ScreenImpactProceduralAnime"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment FragProceduralAnime

            #define SCREEN_IMPACT_PROCEDURAL_PASS 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_SourceTexture);

            #include "ScreenImpactFrame.hlsl"

            float4 FragProceduralAnime(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 identity = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, uv);
                float3 animeColor = ScreenImpactEvaluateProceduralAnime(uv, identity.rgb);
                return float4(animeColor, identity.a);
            }
            ENDHLSL
        }

        // Pass 2: Stage 7 Vefects Overview Impact (polar blue-noise silhouette tearing, expanding spiky
        // LUT Core ring with hard polarity inversion, crimson Zap lightning, and center shockwave dome)
        Pass
        {
            Name "ScreenImpactVefectsOverview"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma editor_sync_compilation
            #pragma vertex Vert
            #pragma fragment FragVefectsOverview

            #define SCREEN_IMPACT_VEFECTS_OVERVIEW_PASS 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_SourceTexture);

            #include "ScreenImpactFrame.hlsl"

            float4 FragVefectsOverview(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float4 identity = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, uv);
                float3 vefectsColor = ScreenImpactEvaluateVefectsOverview(uv, identity.rgb);
                return float4(vefectsColor, identity.a);
            }
            ENDHLSL
        }
    }
}
