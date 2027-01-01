Shader "Stylized/Ground Skid Mark"
{
    Properties
    {
        _CoreColor("Core Scuff Color", Color) = (0.165, 0.160, 0.158, 0.76)
        _EdgeColor("Outer Rub Color", Color) = (0.32, 0.31, 0.30, 0.46)
        _Opacity("Opacity", Range(0, 1)) = 0.72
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

                // uv.x = distance along foot skid trajectory (meters); uv.y = 0..1 across shoe width
                float distM = IN.uv.x;
                float across = abs(IN.uv.y - 0.5) * 2.0; // 0 at center, 1 at outer edges
                float seed = _Seed + (float)IN.color.b * 37.0;

                // Fine human shoe-sole scuff striations (light dusty abrasion grooves, not deep tire treads)
                float grooveA = noise2D(float2(distM * 1.90 + seed, IN.uv.y * 10.0 + seed * 0.7));
                float grooveB = noise2D(float2(distM * 5.20 - seed * 1.3, IN.uv.y * 22.0));
                float striations = lerp(0.62, 1.12, grooveA * 0.60 + grooveB * 0.40);

                // Asymmetric organic border variation so left and right edges never look like parallel tire walls
                float sideSign = IN.uv.y < 0.5 ? 1.3 : 4.7;
                float edgeLow = noise2D(float2(distM * 3.1 + seed * 2.1, sideSign + seed * 0.3));
                float edgeHigh = noise2D(float2(distM * 8.4 - seed * 1.6, IN.uv.y * 7.0 + sideSign));
                float edgeJitter = ((edgeLow * 0.65 + edgeHigh * 0.35) - 0.5) * 0.46;
                float roughAcross = across + edgeJitter;

                // Longitudinal slip-stick friction skips: lighter sole contact breaks into soft, patchy scuffs
                float skipLow = noise2D(float2(distM * 2.6 + seed * 1.7, IN.uv.y * 2.2 + seed * 0.4));
                float skipFine = noise2D(float2(distM * 7.2 - seed * 2.3, IN.uv.y * 6.5));
                float skipField = skipLow * 0.68 + skipFine * 0.32;
                float skipCut = lerp(0.38, 0.08, saturate(pressure));
                float skipMask = smoothstep(skipCut - 0.16, skipCut + 0.22, skipField);

                // Soft feathered cross-section (narrow subtle scuff core, broad soft dusty edge)
                float outerLimit = lerp(0.56, 0.97, saturate(pressure * 1.08));
                float outerMask = 1.0 - smoothstep(0.10, outerLimit, roughAcross);
                outerMask = pow(saturate(outerMask), 1.08);
                float coreMask = 1.0 - smoothstep(0.05, 0.56, roughAcross);

                // Gritty dry scuff grain & gradual powdery dissolve as the mark fades away
                float dryGrain = noise2D(float2(distM * 7.5 + seed * 3.3, IN.uv.y * 15.0 - seed));
                float microDust = lerp(0.74, 1.10, dryGrain);
                float fadeThresh = lerp(0.96, 0.00, stripFade);
                float fadeDissolve = smoothstep(fadeThresh - 0.24, fadeThresh + 0.18, dryGrain * 0.68 + (1.0 - across) * 0.38);

                float intensity = saturate(pressure * striations * microDust);
                float coreWeight = saturate(coreMask * lerp(0.42, 0.94, intensity));
                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, (half)coreWeight);

                float alpha = outerMask * skipMask * fadeDissolve * lerp(_EdgeColor.a, _CoreColor.a, coreWeight);
                alpha *= saturate(0.34 + pressure * 0.74) * stripFade * _Opacity;

                clip(alpha - 0.012);
                return half4(col, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
