Shader "Stylized/Slash Edge"
{
    Properties
    {
        _EdgeTex("Leading Edge Texture (TexEdge, Alpha)", 2D) = "white" {}
        _NoiseTex("Erosion Noise Texture (TexNoise)", 2D) = "gray" {}
        _Color("Main Color", Color) = (1, 1, 1, 1)
        _HDRIntensity("HDR Brightness Multiplier", Range(1.0, 5.0)) = 3.0
        _Offset("UV.x Sweep Offset (1 -> 0)", Range(0.0, 1.2)) = 0.0
        _Erosion("Main Erosion Value (0.3 -> 1.0)", Range(0.0, 1.05)) = 0.30
        _EdgeFade("Edge Lifecycle Fade [0..1]", Range(0.0, 1.0)) = 1.0
        _Seed("Per-Slash Noise Offset", Float) = 0.0
        _TipTaperLength("Endpoint Taper Zone [0..0.45]", Range(0.0, 0.45)) = 0.24
        _TipBreakupStrength("Endpoint Bristle Breakup [0..1]", Range(0.0, 1.0)) = 0.72
        _TipSoftness("Endpoint Tip Softness [0..0.25]", Range(0.0, 0.25)) = 0.10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
        _OverlayContrast("Overlay Target Contrast (0=Additive)", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashEdgeAdditive"
            Tags { "LightMode" = "UniversalForward" }

            // Premultiplied alpha: with dstAtten=0 (_OverlayContrast=0) this is bit-for-bit identical to
            // Blend SrcAlpha One; with _OverlayContrast>0 it gently attenuates bright underlying character pixels
            // directly behind the HDR edge so white-on-white surfaces never wash out the leading edge.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_EdgeTex);
            SAMPLER(sampler_EdgeTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _EdgeTex_ST;
                float4 _NoiseTex_ST;
                half4 _Color;
                float _HDRIntensity;
                float _Offset;
                float _Erosion;
                float _EdgeFade;
                float _Seed;
                float _TipTaperLength;
                float _TipBreakupStrength;
                float _TipSoftness;
                float _OverlayContrast;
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
                if (_EdgeFade <= 0.004)
                    discard;

                float sx = IN.uv.x + _Offset;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                float tipZone = max(0.001, _TipTaperLength);
                float tailProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone, IN.uv.x)) : 0.0;
                float headProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone * 1.15, 1.0 - IN.uv.x)) : 0.0;
                float tipProx = max(tailProx, headProx);

                const float tipSpine = 0.72;
                float radialPinch = lerp(1.0, 1.65, tipProx * tipProx);
                float pinchedV = saturate(tipSpine + (IN.uv.y - tipSpine) * radialPinch);

                float edgeAlpha = SAMPLE_TEXTURE2D(_EdgeTex, sampler_EdgeTex, float2(sx, pinchedV)).a;

                float distFromSpine = abs(IN.uv.y - tipSpine) / max(0.18, IN.uv.y > tipSpine ? (1.0 - tipSpine) : tipSpine);
                float radialTipMask = 1.0 - smoothstep(saturate(1.04 - tipProx * 0.88), saturate(1.16 - tipProx * 0.66), distFromSpine);

                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.50 + _Seed * 0.23, IN.uv.y * 2.00 + _Seed * 0.11)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.92 + 0.37 + _Seed * 0.17, IN.uv.y * 3.65 + 0.61 + _Seed * 0.19)).r;
                float n = saturate((nA * 0.64 + nB * 0.36 - 0.14) / 0.72);

                // Step 4: weaker erosion so the leading edge stays crisp, with stylized bristle breakup at endpoints
                float erosionEdge = saturate(max(0.0, _Erosion - 0.15) + tipProx * tipProx * _TipBreakupStrength * 0.48);
                float erosionMask = smoothstep(erosionEdge, erosionEdge + 0.04 + tipProx * 0.07, n);

                float softLen = max(0.001, _TipSoftness);
                float tipEndFalloff = _TipSoftness > 0.001
                    ? smoothstep(0.0, softLen, IN.uv.x) * smoothstep(0.0, softLen * 1.15, 1.0 - IN.uv.x)
                    : 1.0;

                float alpha = edgeAlpha * radialTipMask * erosionMask * tipEndFalloff * _EdgeFade;
                if (alpha < 0.005)
                    discard;

                if (_OverlayContrast <= 0.001)
                {
                    return half4(_Color.rgb * (_HDRIntensity * alpha), 0.0);
                }

                float skirt = smoothstep(0.02, 0.30, alpha) * (1.0 - smoothstep(0.36, 0.78, alpha));
                float dstAtten = saturate((alpha * 0.68 + skirt * 0.65) * _OverlayContrast);
                float coreWeight = lerp(0.55, 1.0, smoothstep(0.18, 0.62, alpha));
                return half4(_Color.rgb * (_HDRIntensity * alpha * coreWeight), dstAtten);
            }
            ENDHLSL
        }
    }
}
