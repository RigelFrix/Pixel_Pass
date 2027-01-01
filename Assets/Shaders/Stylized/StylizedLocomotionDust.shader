Shader "Stylized/Locomotion Dust"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (1, 1, 1, 1)
        _LoColor("Shadow Color", Color) = (0.68, 0.70, 0.74, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.85
        _Clip("Erosion Clip", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
        _EffectTime("Effect Time", Float) = 0.0
        _Style("Style (0=Puff, 1=Arc, 2=Wisp)", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+12"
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
                float _Alpha;
                float _Clip;
                float _Seed;
                float _EffectTime;
                float _Style;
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

            float fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * noise2D(p);
                    p = p * 2.05 + 11.0;
                    a *= 0.5;
                }
                return v;
            }

            float lobe(float2 p, float2 c, float2 r)
            {
                float2 q = (p - c) / r;
                return exp(-dot(q, q) * 2.4);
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
                float2 uv = IN.uv;
                float s = _Seed;
                float n = fbm(uv * 3.0 + float2(s, s * 1.4) + _EffectTime * 0.12);
                float field = 0.0;
                float thresh = 0.38;
                float2 p;

                if (_Style < 0.5)
                {
                    // Style 0: Organic 4-lobe stylized toon puff
                    p = (uv - float2(0.5, 0.42)) * float2(2.4, 2.5);
                    field += lobe(p, float2(0.0, 0.0), float2(0.42, 0.38));
                    field += lobe(p, float2(-0.22, 0.16), float2(0.28, 0.26)) * 0.9;
                    field += lobe(p, float2(0.20, 0.12), float2(0.26, 0.24)) * 0.9;
                    field += lobe(p, float2(0.02, 0.34), float2(0.22, 0.20)) * 0.75;
                    field *= 0.82 + 0.28 * n;
                    thresh = 0.40;
                }
                else if (_Style < 1.5)
                {
                    // Style 1: Crescent arc opening along local +X = trail direction
                    p = (uv - float2(0.5, 0.45)) * float2(2.2, 2.4);
                    float ang = atan2(p.y, p.x);
                    float rad = length(p);
                    float band = abs(rad - 0.55 - n * 0.06);
                    float arcMask = smoothstep(1.15, 0.35, abs(ang));
                    float thick = 0.16 + n * 0.04;
                    field = (1.0 - smoothstep(0.0, thick, band)) * arcMask;
                    field += lobe(p, float2(0.42, 0.28), float2(0.18, 0.16)) * 0.7 * arcMask;
                    field += lobe(p, float2(0.42, -0.22), float2(0.16, 0.14)) * 0.65 * arcMask;
                    field *= step(0.22 + _Clip * 0.35, rad);
                    thresh = 0.28;
                }
                else
                {
                    // Style 2: Thin curved swoosh wisp stretched along local +X = trail
                    p = (uv - float2(0.5, 0.5)) * float2(2.3, 2.6);
                    float curve = p.y - sin(p.x * 1.8 + s) * 0.28 - p.x * p.x * 0.12;
                    float along = smoothstep(-1.05, -0.15, p.x) * smoothstep(1.1, 0.2, p.x);
                    float ribbon = exp(-curve * curve * (38.0 + n * 10.0));
                    float taper = lerp(0.35, 1.0, smoothstep(-0.9, 0.4, p.x));
                    field = ribbon * along * taper * (0.7 + 0.3 * n);
                    field += lobe(p, float2(-0.55, 0.18), float2(0.10, 0.08)) * 0.45;
                    field += lobe(p, float2(0.35, -0.12), float2(0.08, 0.07)) * 0.35;
                    thresh = 0.22;
                }

                clip(field - thresh);

                float erode = fbm(p * 1.35 + float2(s * 2.0, -s) + _EffectTime * 0.1);
                erode = smoothstep(0.2, 0.8, erode);
                clip(erode - _Clip);

                float lit = saturate(0.58 + p.y * 0.3 + n * 0.18);
                half3 col = lerp(_LoColor.rgb, _HiColor.rgb, lit);
                half a = (half)_Alpha;
                if (_Style > 1.5)
                {
                    a *= (half)(0.72 + 0.22 * field);
                }

                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
