Shader "Stylized/Ground Skid Mark"
{
    Properties
    {
        _CoreColor("Core Scrape Color", Color) = (0.06, 0.07, 0.095, 0.92)
        _EdgeColor("Outer Rub Color", Color) = (0.16, 0.175, 0.21, 0.72)
        _Opacity("Opacity", Range(0, 1)) = 0.90
        _Fade("Strip Fade (1=Fresh, 0=Gone)", Range(0, 1)) = 1.0
        _Seed("Strip Seed", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+2"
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
            Offset -2, -2

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                float _Opacity;
                float _Fade;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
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
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float stripFade = saturate(_Fade);
                float pressure = saturate((float)IN.color.r);
                if (_Opacity <= 0.004 || stripFade <= 0.004 || pressure <= 0.004)
                {
                    discard;
                }

                // uv.x = distance along skid trajectory (meters); uv.y = 0..1 across width
                float distM = IN.uv.x;
                float across = abs(IN.uv.y - 0.5) * 2.0; // 0 at center, 1 at outer edges
                float seed = _Seed + (float)IN.color.b * 37.0;

                // Longitudinal friction striations (boot sole / rubber scrape grooves)
                float grooveA = noise2D(float2(distM * 1.45 + seed, IN.uv.y * 13.0 + seed * 0.7));
                float grooveB = noise2D(float2(distM * 3.80 - seed * 1.3, IN.uv.y * 26.0));
                float striations = lerp(0.76, 1.16, grooveA * 0.65 + grooveB * 0.35);

                // Slight rough organic scrape border so the thick dark line feels painted/gouged onto stone
                float edgeJitter = (noise2D(float2(distM * 4.2 + seed * 2.1, IN.uv.y * 5.0)) - 0.5) * 0.24;
                float roughAcross = across + edgeJitter;

                // Heavy force pushes the scrape solid and thick; lighter contact tapers narrower & broken
                float outerLimit = lerp(0.56, 0.98, saturate(pressure * 1.15));
                float outerMask = 1.0 - smoothstep(outerLimit - 0.24, outerLimit, roughAcross);
                float coreMask = 1.0 - smoothstep(0.32, 0.76, roughAcross);

                // Dry scrape grain & gradual edge-inward dissolve as the skid mark fades away
                float dryGrain = noise2D(float2(distM * 6.5 + seed * 3.3, IN.uv.y * 16.0 - seed));
                float fadeThresh = lerp(0.95, 0.02, stripFade);
                float fadeDissolve = smoothstep(fadeThresh - 0.22, fadeThresh + 0.16, dryGrain * 0.65 + (1.0 - across) * 0.45);

                float intensity = saturate(pressure * striations);
                float coreWeight = saturate(coreMask * lerp(0.55, 1.0, intensity));
                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, (half)coreWeight);

                float alpha = outerMask * fadeDissolve * lerp(_EdgeColor.a, _CoreColor.a, coreWeight);
                alpha *= saturate(0.35 + pressure * 0.75) * stripFade * _Opacity;

                clip(alpha - 0.015);
                return half4(col, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
