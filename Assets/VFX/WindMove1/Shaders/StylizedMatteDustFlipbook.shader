Shader "Stylized/Matte Dust Flipbook"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Cel Dust or Mist Flipbook (RGBA)", 2D) = "white" {}
        [Header(Matte Non Emissive Anime Dust Palette)]
        _HighlightColor("Lit Cloud Crown Color", Color) = (0.64, 0.62, 0.55, 1.0)
        _MidColor("Mid Dust Body Color", Color) = (0.46, 0.45, 0.40, 1.0)
        _ShadowColor("Shadow Valley Color", Color) = (0.28, 0.28, 0.26, 1.0)
        _Opacity("Opacity", Range(0, 1)) = 0.36
        _AlphaCutoff("Silhouette Center Threshold", Range(0.05, 0.8)) = 0.18
        _EdgeSoftness("Silhouette Feather Softness", Range(0.05, 1.0)) = 0.72
        _AtlasGrid("Flipbook Grid Tiles Per Axis (4 or 8)", Float) = 4.0
        _RadialFeather("Per Cell Radial Soft Falloff", Range(0, 1)) = 0.0
        _DepthFade("Ground Soft Depth Fade (m)", Range(0.02, 1.0)) = 0.32
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+11"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardMatteDustFlipbook"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _HighlightColor;
                half4 _MidColor;
                half4 _ShadowColor;
                float _Opacity;
                float _AlphaCutoff;
                float _EdgeSoftness;
                float _AtlasGrid;
                float _RadialFeather;
                float _DepthFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float viewDepth : TEXCOORD2;
            };

            float SampleEyeDepthOrthoSafe(float2 screenUV)
            {
                float rawDepth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    float orthoZ = lerp(_ProjectionParams.z, _ProjectionParams.y, rawDepth);
                #else
                    float orthoZ = lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                #endif
                float perspZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                return lerp(perspZ, orthoZ, unity_OrthoParams.w);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 worldPos = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(worldPos);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.viewDepth = -TransformWorldToView(worldPos).z;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float vAlpha = saturate((float)input.color.a) * saturate(_Opacity);
                if (vAlpha <= 0.002) discard;

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

                // Soft silhouette edge + optional per-cell radial feather eliminates round circular disc boundaries!
                float edge = max(0.04, _AlphaCutoff);
                float halfSoft = max(0.04, _EdgeSoftness * 0.5);
                float sil = smoothstep(edge - halfSoft, edge + halfSoft, (float)tex.a);
                if (_RadialFeather > 0.005)
                {
                    float grid = max(1.0, _AtlasGrid);
                    float2 cellUV = frac(input.uv * grid);
                    float cellR = length(cellUV * 2.0 - 1.0);
                    float radSoft = 1.0 - smoothstep(0.26, 0.90, cellR);
                    sil *= lerp(1.0, radSoft, saturate(_RadialFeather));
                }
                if (sil <= 0.006) discard;

                // Softened 3-band matte cel dust tones (clamped <= 1.0 -> zero bloom bleed)
                float lum = saturate((float)tex.r);
                half3 col = lerp(_ShadowColor.rgb, _MidColor.rgb, (half)smoothstep(0.36, 0.62, lum));
                col = lerp(col, _HighlightColor.rgb, (half)smoothstep(0.70, 0.92, lum));
                col *= saturate(input.color.rgb);

                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                float sceneEyeDepth = SampleEyeDepthOrthoSafe(screenUV);
                float depthDiff = sceneEyeDepth - input.viewDepth;
                float softGround = saturate(depthDiff / max(_DepthFade, 0.02));

                float finalAlpha = saturate(sil * vAlpha * softGround);
                clip(finalAlpha - 0.006);
                return half4(col, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
