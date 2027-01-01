Shader "Stylized/Wind Tear"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (1, 1, 1, 1)
        _LoColor("Shadow Color", Color) = (0.78, 0.82, 0.90, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.85
        _Clip("Erosion Clip", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
        _EffectTime("Effect Time", Float) = 0.0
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
                float _Clip;
                float _Seed;
                float _EffectTime;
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
                float2 p = IN.uv * 2.0 - 1.0;
                float s = _Seed;

                // Lengthwise taper: sharp tips, thicker mid (anime speed needle)
                float along = 1.0 - abs(p.x);
                float tip = smoothstep(0.0, 0.18, along) * smoothstep(0.0, 0.14, along);

                // Slight wave / jagged edge so it reads as stylized wind, not a flat bar
                float jag = (noise2D(float2(p.x * 6.0 + s, s * 2.1) + _EffectTime * 0.2) - 0.5) * 0.55;
                float halfW = lerp(0.08, 0.42, tip) + jag * tip;
                float core = 1.0 - smoothstep(halfW * 0.15, max(halfW, 0.005), abs(p.y));

                // Hard stylized toon edge (step cutout, not soft glow halo)
                clip(core * tip - 0.22);

                // Procedural erosion dissolve along the streak
                float erode = noise2D(float2(p.x * 3.5 + s, p.y * 2.0 - s));
                clip(erode - _Clip);

                float lit = saturate(0.55 + (1.0 - abs(p.y) / max(halfW, 0.01)) * 0.45);
                half3 col = lerp(_LoColor.rgb, _HiColor.rgb, lit);
                float a = _Alpha * tip * (0.55 + 0.45 * core);
                clip(a - 0.02);

                return half4(col, (half)a);
            }
            ENDHLSL
        }
    }
}
