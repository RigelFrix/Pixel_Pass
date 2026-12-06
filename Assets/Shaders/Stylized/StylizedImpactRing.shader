Shader "Stylized/Impact Ring"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (1, 1, 1, 1)
        _LoColor("Shadow Color", Color) = (0.68, 0.70, 0.74, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.85
        _Progress("Expansion Progress", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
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
                float _Progress;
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
