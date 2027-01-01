Shader "Stylized/Slash Main"
{
    Properties
    {
        _MainTex("Main Brush Texture (TexMain, Alpha)", 2D) = "white" {}
        _NoiseTex("Erosion Noise Texture (TexNoise)", 2D) = "gray" {}
        _Color("Main Color", Color) = (1, 1, 1, 1)
        _Offset("UV.x Sweep Offset (1 -> 0)", Range(0.0, 1.2)) = 0.0
        _Erosion("Noise Erosion Cutoff (0.3 -> 1.0)", Range(0.0, 1.05)) = 0.30
        _Seed("Per-Slash Noise Offset", Float) = 0.0
        _TipTaperLength("Endpoint Taper Zone [0..0.45]", Range(0.0, 0.45)) = 0.24
        _TipBreakupStrength("Endpoint Bristle Breakup [0..1]", Range(0.0, 1.0)) = 0.72
        _TipSoftness("Endpoint Tip Softness [0..0.25]", Range(0.0, 0.25)) = 0.10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
        _OverlayContrast("Overlay Target Contrast (0=Off)", Range(0.0, 1.0)) = 0.0
        _OverlayEdgeTint("Overlay Crisp Edge Tint", Color) = (0.05, 0.07, 0.13, 1.0)
        _OverlayCoreBoost("Overlay Core Brightness Boost", Range(1.0, 2.2)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashMainUnlit"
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4 _Color;
                float _Offset;
                float _Erosion;
                float _Seed;
                float _TipTaperLength;
                float _TipBreakupStrength;
                float _TipSoftness;
                float _OverlayContrast;
                half4 _OverlayEdgeTint;
                float _OverlayCoreBoost;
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
                // Step 2: Slide texture UV.x from 1 -> 0 across the first half of lifetime
                float sx = IN.uv.x + _Offset;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                // Stylized endpoint shaping on BOTH true arc ends (IN.uv.x -> 0 tail & IN.uv.x -> 1 head)
                // so neither end ever appears guillotined flat when _Offset > 0 or at full reveal.
                float tipZone = max(0.001, _TipTaperLength);
                float tailProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone, IN.uv.x)) : 0.0;
                float headProx = _TipTaperLength > 0.001 ? (1.0 - smoothstep(0.0, tipZone * 1.15, 1.0 - IN.uv.x)) : 0.0;
                float tipProx = max(tailProx, headProx);

                // Pinch radial UV toward outer cutting spine (v = 0.72) near both tips for pointed brush ends
                const float tipSpine = 0.72;
                float radialPinch = lerp(1.0, 1.75, tipProx * tipProx);
                float pinchedV = saturate(tipSpine + (IN.uv.y - tipSpine) * radialPinch);

                float mainAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, float2(sx, pinchedV)).a;

                float distFromSpine = abs(IN.uv.y - tipSpine) / max(0.18, IN.uv.y > tipSpine ? (1.0 - tipSpine) : tipSpine);
                float radialTipMask = 1.0 - smoothstep(saturate(1.04 - tipProx * 0.92), saturate(1.16 - tipProx * 0.70), distFromSpine);

                // Step 3: Sample tileable noise stretched 4:1 along the arc (two non-aligned taps
                // prevent visible vertical tile-seam grooves while keeping exact painterly streak stretch)
                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.50 + _Seed * 0.23, IN.uv.y * 2.00 + _Seed * 0.11)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.92 + 0.37 + _Seed * 0.17, IN.uv.y * 3.65 + 0.61 + _Seed * 0.19)).r;
                float n = saturate((nA * 0.64 + nB * 0.36 - 0.14) / 0.72);

                // Organic brush-bristle breakup near endpoints: feathers tips into wispy directional streaks
                float tipErosionBoost = tipProx * tipProx * _TipBreakupStrength * 0.58;
                float effectiveErosion = saturate(_Erosion + tipErosionBoost);
                float erosionSoftness = 0.04 + tipProx * 0.08;
                float erosionMask = smoothstep(effectiveErosion, effectiveErosion + erosionSoftness, n);

                // Controlled terminal tip gradient so the extreme tip vertices never show a sharp polygon seam
                float softLen = max(0.001, _TipSoftness);
                float tipEndFalloff = _TipSoftness > 0.001
                    ? smoothstep(0.0, softLen, IN.uv.x) * smoothstep(0.0, softLen * 1.15, 1.0 - IN.uv.x)
                    : 1.0;

                float rawMask = mainAlpha * radialTipMask * erosionMask * tipEndFalloff;
                float alpha = rawMask * _Color.a;
                if (alpha < 0.01)
                    discard;

                if (_OverlayContrast <= 0.001)
                {
                    // Main Swing Slash baseline: intensity stays at 1.0 so bloom catches ONLY the HDR leading edge layer (Step 4)
                    return half4(_Color.rgb, alpha);
                }

                // Hit-Confirmed Slash target-overlay compositing: preserves exact brush silhouette, color,
                // and erosion while framing the existing anti-aliased fringe with subtle ink separation so the
                // white/gold stroke stays unmistakably readable over bright cel-lit armor, skin, and hair.
                float edgeBand = smoothstep(0.02, 0.24, rawMask) * (1.0 - smoothstep(0.32, 0.68, rawMask));
                float coreMask = smoothstep(0.28, 0.72, rawMask);
                float edgeMix = edgeBand * _OverlayContrast * 0.84;
                half3 coreCol = _Color.rgb * lerp(1.0, _OverlayCoreBoost, coreMask);
                half3 finalCol = lerp(coreCol, _OverlayEdgeTint.rgb, edgeMix);
                float finalAlpha = saturate(max(alpha, edgeBand * _OverlayContrast * 0.90 * _Color.a));
                return half4(finalCol, finalAlpha);
            }
            ENDHLSL
        }
    }
}
