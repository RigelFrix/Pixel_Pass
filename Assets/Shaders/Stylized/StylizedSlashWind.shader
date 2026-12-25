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
        _TipTaperLength("Endpoint Taper Zone [0..0.45]", Range(0.0, 0.45)) = 0.24
        _TipBreakupStrength("Endpoint Bristle Breakup [0..1]", Range(0.0, 1.0)) = 0.72
        _TipSoftness("Endpoint Tip Softness [0..0.25]", Range(0.0, 0.25)) = 0.10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
        _OverlayContrast("Overlay Target Contrast (0=Off)", Range(0.0, 1.0)) = 0.0
        _OverlayEdgeTint("Overlay Subtle Depth Tint", Color) = (0.14, 0.16, 0.22, 1.0)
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
                float _TipTaperLength;
                float _TipBreakupStrength;
                float _TipSoftness;
                float _OverlayContrast;
                half4 _OverlayEdgeTint;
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

                // Step 5 Factor 2: End fade in BOTH texture space (sx) AND true mesh arc space (IN.uv.x)
                // so the wind tail at IN.uv.x = 0 never guillotines flat while _OffsetWind > 0.
                float sx = IN.uv.x + _OffsetWind;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                float tipZone = max(0.001, _TipTaperLength);
                float tailProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone * 1.05, IN.uv.x)) : 0.0;
                float headProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone * 1.10, 1.0 - IN.uv.x)) : 0.0;
                float tipProx = max(tailProx, headProx);

                float softLen = max(0.04, _TipSoftness * 1.4);
                float meshEndFade = smoothstep(0.00, softLen, IN.uv.x) * smoothstep(0.00, softLen, 1.0 - IN.uv.x);
                float endFade = smoothstep(0.00, 0.14, sx) * (1.0 - smoothstep(0.86, 1.00, sx)) * meshEndFade;

                // Step 5 Factor 1: Soft band across thickness pinched gently toward wind spine near tips
                float pinchedV = saturate(0.58 + (IN.uv.y - 0.58) * lerp(1.0, 1.55, tipProx * tipProx));
                float band = smoothstep(0.00, 0.30, pinchedV) * (1.0 - smoothstep(0.70, 1.00, pinchedV));

                // Step 5 Factor 3: Strongly stretched noise (9:1 aspect ratio -> thinner, longer streaks)
                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.42 + _Seed * 0.19, IN.uv.y * 3.60 + _Seed * 0.13)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.78 + 0.41 + _Seed * 0.11, IN.uv.y * 5.40 + 0.29 + _Seed * 0.21)).r;
                float nWind = saturate((nA * 0.62 + nB * 0.38 - 0.14) / 0.72);
                float effectiveWindErosion = saturate(_ErosionWind + tipProx * tipProx * _TipBreakupStrength * 0.38);
                float windMask = smoothstep(effectiveWindErosion, effectiveWindErosion + 0.08 + tipProx * 0.06, nWind);

                float alpha = band * endFade * windMask * _WindAlpha;
                if (alpha < 0.004)
                    discard;

                if (_OverlayContrast <= 0.001)
                {
                    return half4(_WindColor.rgb, alpha);
                }

                // Subtle cool-neutral depth framing on wind streak edges so wind remains readable over bright armor
                float edgeBand = (1.0 - smoothstep(0.28, 0.85, band * windMask)) * _OverlayContrast * 0.45;
                half3 windCol = lerp(_WindColor.rgb, _OverlayEdgeTint.rgb, edgeBand);
                return half4(windCol, saturate(alpha * (1.0 + _OverlayContrast * 0.25)));
            }
            ENDHLSL
        }
    }
}
