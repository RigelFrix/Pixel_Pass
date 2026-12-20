Shader "Stylized/Impact Ring"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (1, 1, 1, 1)
        _LoColor("Shadow Color", Color) = (0.68, 0.70, 0.74, 1)
        _RimColor("Pressure Lip Accent", Color) = (0.62, 0.92, 1.0, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.85
        _Progress("Expansion Progress", Range(0, 1)) = 0.0
        _Thickness("Wave Band Thickness", Range(0.03, 0.30)) = 0.125
        _Seed("Seed", Float) = 1.0
        _Mode("Mode (0=Legacy Ring, 1=Deliberate Circular Pressure Wave)", Float) = 0.0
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
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HiColor;
                half4 _LoColor;
                half4 _RimColor;
                float _Alpha;
                float _Progress;
                float _Thickness;
                float _Seed;
                float _Mode;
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

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = (IN.uv - 0.5) * 2.0;
                float r = length(p);
                clip(1.0 - r);

                float ang = atan2(p.y, p.x);

                // Mode 1: Deliberate, slow, unmistakably circular radial pressure wave.
                // Hollow center keeps Niko & boss completely readable; crisp bright leading shock front +
                // smooth compressed-air inner shoulder + subtle harmonic inner lip keep it visually distinct
                // from the jagged calligraphic wind ribbons.
                if (_Mode >= 0.5)
                {
                    if (_Alpha <= 0.004)
                        discard;

                    // Gentle continuous harmonic shimmer (keeps a true circular silhouette without blotchy erosion)
                    float shimmer = (noise2D(float2(cos(ang) * 3.0 + _Seed, sin(ang) * 3.0 - _Progress * 2.2)) - 0.5) * 0.022;
                    float crestR = lerp(0.16, 0.90, _Progress) + shimmer;
                    float bandW = max(0.04, _Thickness * lerp(1.18, 0.76, _Progress));

                    // Asymmetric pressure-wave profile: razor-crisp outer shock front, softer compressed-air wake inside
                    float dr = r - crestR;
                    float outerEdge = 1.0 - smoothstep(0.0, bandW * 0.34, max(0.0, dr));
                    float innerWake = 1.0 - smoothstep(0.0, bandW * 1.12, max(0.0, -dr));
                    float primaryMask = outerEdge * innerWake;

                    // Luminous thin leading rim right at the shock crest
                    float crestLine = 1.0 - smoothstep(0.0, bandW * 0.24, abs(dr));

                    // Secondary trailing pressure ripple slightly inside the primary wave for physical shock depth
                    float rippleR = max(0.06, crestR - bandW * 1.25);
                    float rippleBand = (1.0 - smoothstep(0.0, bandW * 0.38, abs(r - rippleR))) * 0.42 * (1.0 - _Progress * 0.55);

                    float combined = saturate(primaryMask * 0.88 + crestLine * 0.38 + rippleBand);
                    float finalAlpha = combined * _Alpha;
                    clip(finalAlpha - 0.015);

                    half3 shoulderCol = lerp(_LoColor.rgb, _RimColor.rgb, (half)0.55);
                    half3 col = lerp(shoulderCol, _HiColor.rgb, (half)saturate(crestLine * 0.88 + primaryMask * 0.35));
                    col += _HiColor.rgb * (half)(crestLine * 0.16 * (1.0 - _Progress * 0.5));
                    return half4(col, (half)saturate(finalAlpha));
                }

                // Mode 0: Legacy eroded impact ring
                float wobble = noise2D(float2(cos(ang) * 2.6 + _Seed, sin(ang) * 2.6 - _Seed)) * 0.14;
                float radius = lerp(0.22, 0.88, _Progress) + wobble * (0.4 + 0.6 * _Progress);
                float width = lerp(0.18, 0.05, _Progress);
                float dist = abs(r - radius);
                float band = 1.0 - smoothstep(width * 0.35, width, dist);
                float breakNoise = noise2D(float2(ang * 5.0 + _Seed * 3.0, r * 6.0));
                float erode = smoothstep(_Progress * 0.72, _Progress * 0.72 + 0.22, breakNoise + 0.28);
                float mask = band * erode;
                clip(mask - 0.25);

                half3 col = lerp(_LoColor.rgb, _HiColor.rgb, smoothstep(0.25, 0.9, mask));
                return half4(col, (half)(_Alpha * mask));
            }
            ENDHLSL
        }
    }
}
