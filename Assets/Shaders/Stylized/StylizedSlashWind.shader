Shader "Stylized/Slash Wind"
{
    Properties
    {
        _NoiseTex("Noise Texture (TexNoise)", 2D) = "gray" {}
        _WindColor("Wind Tint (Default Pale Warm Gray)", Color) = (0.85, 0.82, 0.78, 1)
        _OffsetWind("Wind UV.x Offset (1 -> 0)", Range(0.0, 1.2)) = 0.0
        _ErosionWind("Wind Erosion Cutoff (0.05 -> 0.55)", Range(0.0, 1.0)) = 0.05
        _WindAlpha("Wind Opacity Multiplier", Range(0.0, 1.0)) = 0.35
        _Seed("Per-Slash Noise Offset", Float) = 0.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashWindUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _WindColor;
                float _OffsetWind;
                float _ErosionWind;
                float _WindAlpha;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_WindAlpha <= 0.003)
                    discard;

                // Step 5 Factor 2: End fade along length in sampled texture space
                float sx = IN.uv.x + _OffsetWind;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                float endFade = smoothstep(0.00, 0.12, sx) * (1.0 - smoothstep(0.88, 1.00, sx));

                // Step 5 Factor 1: Soft band across thickness (0 at inner/outer borders, peak in middle)
                float band = smoothstep(0.00, 0.30, IN.uv.y) * (1.0 - smoothstep(0.70, 1.00, IN.uv.y));

                // Step 5 Factor 3: Strongly stretched noise (9:1 aspect ratio -> thinner, longer streaks)
                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.42 + _Seed * 0.19, IN.uv.y * 3.60 + _Seed * 0.13)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.78 + 0.41 + _Seed * 0.11, IN.uv.y * 5.40 + 0.29 + _Seed * 0.21)).r;
                float nWind = saturate((nA * 0.62 + nB * 0.38 - 0.14) / 0.72);
                float windMask = smoothstep(_ErosionWind, _ErosionWind + 0.08, nWind);

                float alpha = band * endFade * windMask * _WindAlpha;
                if (alpha < 0.004)
                    discard;

                return half4(_WindColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
