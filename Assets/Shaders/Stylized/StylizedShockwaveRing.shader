Shader "Stylized/Shockwave Ring"
{
    Properties
    {
        [Header(Ring Mode and Blending)]
        [Enum(InkEdge,0,WhiteRing,1,LeadingEdge,2)] _Mode ("Ring Layer Mode", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test (4=LEqual, 8=Always)", Float) = 8
        [Toggle] _PremultiplyGlow ("Premultiplied HDR Glow", Float) = 0

        [Header(Palette)]
        _CoreColor ("Core Color", Color) = (1, 1, 1, 1)
        _MidColor ("Body Color", Color) = (0.90, 0.93, 0.98, 1)
        _OuterTint ("Outer Spectral Tint", Color) = (0.58, 0.80, 1.0, 1)
        _InnerTint ("Inner Spectral Tint", Color) = (1.0, 0.80, 0.56, 1)
        _HDRIntensity ("HDR Intensity", Range(0.2, 4.0)) = 1.65
        _Opacity ("Master Opacity", Range(0.0, 2.0)) = 1.0

        [Header(Analytical SDF Shape)]
        _TailRatio ("Inner Tail Width Ratio", Range(0.5, 6.0)) = 3.2
        _TailPower ("Inner Tail Falloff Power", Range(0.6, 4.0)) = 1.85
        _GlowSpread ("Leading Glow Spread", Range(0.5, 5.0)) = 2.4
        _GlowIntensity ("Leading Glow Intensity", Range(0.0, 2.0)) = 0.65
        _ChromaticSplit ("Radial Chromatic Split", Range(0.0, 0.05)) = 0.015
        _EdgeSoftness ("Edge Anti Alias Scale", Range(0.5, 4.0)) = 1.4
        _DepthFade ("Soft Depth Fade", Range(0.0, 1.0)) = 0.08

        [Header(Inspector Preview Fallback)]
        _PreviewRadius ("Preview Radius", Range(0.05, 0.92)) = 0.68
        _PreviewWidth ("Preview Width", Range(0.005, 0.25)) = 0.045
        _PreviewIntensity ("Preview Intensity", Range(0.0, 2.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+270"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedShockwaveRing"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                float _PremultiplyGlow;
                half4 _CoreColor;
                half4 _MidColor;
                half4 _OuterTint;
                half4 _InnerTint;
                half _HDRIntensity;
                half _Opacity;
                float _TailRatio;
                float _TailPower;
                float _GlowSpread;
                float _GlowIntensity;
                float _ChromaticSplit;
                float _EdgeSoftness;
                float _DepthFade;
                float _PreviewRadius;
                float _PreviewWidth;
                float _PreviewIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 custom1    : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 custom1    : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
                float  viewDepth  : TEXCOORD3;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.color = IN.color;
                OUT.uv = IN.uv;
                OUT.custom1 = IN.custom1;
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.viewDepth = -posInputs.positionVS.z;
                return OUT;
            }

            float EvaluateDepthFade(float4 screenPos, float viewDepth)
            {
                if (_DepthFade <= 0.001)
                    return 1.0;

                float2 screenUV = screenPos.xy / max(screenPos.w, 1e-5);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float diff = sceneEyeDepth - viewDepth;
                return saturate(diff / max(_DepthFade, 0.001));
            }

            float RingBand(float r, float radius, float halfWidth, float aa)
            {
                float d = abs(r - radius);
                return 1.0 - smoothstep(max(0.0, halfWidth - aa), halfWidth + aa, d);
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float2 p = IN.uv * 2.0 - 1.0;
                float r = length(p);

                // Hard circular clip inside quad border so glow never touches card edges
                float edgeClip = 1.0 - smoothstep(0.94, 0.995, r);
                if (edgeClip <= 0.001)
                    discard;

                float4 c1 = IN.custom1;
                bool hasCustom = (c1.x + c1.y + c1.z + c1.w) > 0.0001;
                float radius    = hasCustom ? clamp(c1.x, 0.02, 0.93) : _PreviewRadius;
                float width     = hasCustom ? clamp(c1.y, 0.004, 0.35) : _PreviewWidth;
                float intensity = hasCustom ? max(0.0, c1.z) : _PreviewIntensity;
                float chromFade = hasCustom ? saturate(c1.w) : 1.0;

                float aa = max(fwidth(r) * _EdgeSoftness, 0.0035);
                float depthFade = EvaluateDepthFade(IN.screenPos, IN.viewDepth);
                float halfW = max(width * 0.5, aa * 0.75);

                half3 rgb = half3(0.0, 0.0, 0.0);
                half alpha = 0.0;

                if (_Mode < 0.5)
                {
                    // MODE 0: Dark Ink Edge (Normal-blended contrast anchor hugging behind the white wave)
                    float coreBand = RingBand(r, radius, halfW, aa);
                    float softOuter = exp(-pow(max(0.0, abs(r - radius) - halfW * 0.6) / max(halfW * 1.4, 0.01), 2.0));
                    float mask = saturate(coreBand + softOuter * 0.28);
                    rgb = _CoreColor.rgb * IN.color.rgb;
                    alpha = saturate(mask * _Opacity * intensity * IN.color.a * edgeClip * depthFade);
                }
                else if (_Mode < 1.5)
                {
                    // MODE 1: White Ring (Shock Front — sharp outer boundary + soft inward pressure gradient tail)
                    float outerCut = 1.0 - smoothstep(radius - aa * 0.8, radius + aa * 1.6, r);
                    float behind = max(0.0, radius - r);
                    float tailW = max(width * _TailRatio, 0.045);
                    float tailGrad = pow(saturate(1.0 - behind / tailW), _TailPower);
                    float rimCrest = RingBand(r, radius - halfW * 0.45, halfW * 0.95, aa * 1.25);

                    float bodyMask = saturate(tailGrad * outerCut);
                    float alphaMask = saturate(bodyMask * 0.84 + rimCrest * 0.55);

                    half3 baseCol = lerp(_MidColor.rgb, _CoreColor.rgb, saturate(tailGrad * 0.65 + rimCrest * 0.75));
                    half hdrBoost = lerp(1.0h, _HDRIntensity, saturate(rimCrest * 0.85 + pow(tailGrad, 2.2) * 0.35));
                    rgb = baseCol * hdrBoost * IN.color.rgb;
                    alpha = saturate(alphaMask * _Opacity * intensity * IN.color.a * edgeClip * depthFade);
                }
                else
                {
                    // MODE 2: Leading Edge (Razor HDR shock frontier + soft glow + radial spectral RGB rim fringe)
                    float split = _ChromaticSplit * chromFade;
                    float glowW = max(width * _GlowSpread, 0.024);

                    // Radial chromatic dispersion: blue shifts slightly outward, amber/red shifts slightly inward
                    float bandG = RingBand(r, radius, halfW, aa);
                    float bandB = RingBand(r, radius + split, halfW * 1.15, aa * 1.35);
                    float bandR = RingBand(r, max(0.01, radius - split), halfW * 1.15, aa * 1.35);

                    float glowG = exp(-pow((r - radius) / glowW, 2.0)) * _GlowIntensity;
                    float glowB = exp(-pow((r - (radius + split * 1.35)) / (glowW * 1.15), 2.0)) * _GlowIntensity;
                    float glowR = exp(-pow((r - max(0.01, radius - split * 1.35)) / (glowW * 1.15), 2.0)) * _GlowIntensity;

                    half3 coreCol = _CoreColor.rgb * (bandG + glowG * 0.55);
                    half3 outerFringe = _OuterTint.rgb * saturate(bandB * 0.72 + glowB * 0.85);
                    half3 innerFringe = _InnerTint.rgb * saturate(bandR * 0.65 + glowR * 0.75);

                    // Blend pure white core over subtle outer-cool / inner-warm spectral fringe
                    half3 combined = lerp(outerFringe + innerFringe, _CoreColor.rgb * 1.25h, saturate(bandG * 1.15));
                    combined += coreCol * 0.35h;

                    float totalMask = saturate(max(bandG, max(bandB, bandR) * 0.82) + max(glowG, max(glowB, glowR)) * 0.62);
                    float effAlpha = saturate(totalMask * _Opacity * min(intensity, 1.5) * IN.color.a * edgeClip * depthFade);

                    rgb = combined * _HDRIntensity * max(0.0, intensity) * IN.color.rgb;
                    alpha = effAlpha;
                }

                if (_PremultiplyGlow > 0.5)
                {
                    // Premultiplied HDR output: keeps spectral fringe rich on bright floors while HDR core still blooms
                    rgb *= saturate(IN.color.a * edgeClip * depthFade * min(intensity, 1.35));
                }

                clip(alpha - 0.002);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
