Shader "Stylized/Boss Ground Gouge"
{
    Properties
    {
        _TrenchColor("Deep Trench Color", Color) = (0.11, 0.10, 0.095, 0.90)
        _MidColor("Scraped Earth Color", Color) = (0.26, 0.24, 0.22, 0.78)
        _BermColor("Raised Stone Berm Color", Color) = (0.58, 0.55, 0.50, 0.68)
        _Opacity("Opacity", Range(0, 1)) = 0.88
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
                half4 _TrenchColor;
                half4 _MidColor;
                half4 _BermColor;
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

                // uv.x = distance plowed along terrain (meters); uv.y = 0..1 across wide creature gouge
                float distM = IN.uv.x;
                float across = abs(IN.uv.y - 0.5) * 2.0; // 0 = trench center, 1 = outer rubble berm edge
                float seed = _Seed + (float)IN.color.b * 41.0;

                // Coarse rock-gouge edge distortion so flanks look torn into earth/stone, never parallel tire edges
                float sideId = IN.uv.y < 0.5 ? 2.1 : 6.9;
                float edgeCoarse = noise2D(float2(distM * 1.45 + seed * 1.3, sideId + seed * 0.4));
                float edgeCrag = noise2D(float2(distM * 4.60 - seed * 1.9, IN.uv.y * 5.2 + sideId));
                float roughAcross = across + ((edgeCoarse * 0.62 + edgeCrag * 0.38) - 0.5) * 0.48;

                // Heavy creature heel/claw plow furrows running lengthwise through the churned center
                float furrowA = noise2D(float2(distM * 0.85 + seed, IN.uv.y * 7.5 + seed * 0.5));
                float furrowB = noise2D(float2(distM * 3.10 - seed * 0.8, IN.uv.y * 16.0));
                float clodNoise = noise2D(float2(distM * 6.4 + seed * 2.3, IN.uv.y * 11.5 - seed));
                float furrowRidges = lerp(0.55, 1.18, furrowA * 0.58 + furrowB * 0.42);

                // Heavy gouge cross-section: deep dark trench core -> rough scraped wall -> lighter heaped stone berm!
                float outerLimit = lerp(0.72, 1.00, saturate(pressure * 1.12));
                float outerMask = 1.0 - smoothstep(0.68, outerLimit, roughAcross);
                float coreTrench = 1.0 - smoothstep(0.18, 0.58, roughAcross);
                float bermRing = smoothstep(0.46, 0.68, roughAcross) * (1.0 - smoothstep(0.76, outerLimit, roughAcross));

                // Fractured rocky breakup so lighter pressure breaks into jagged clods & cracks
                float skipField = furrowA * 0.52 + clodNoise * 0.48;
                float skipCut = lerp(0.42, 0.06, saturate(pressure));
                float fractureMask = smoothstep(skipCut - 0.16, skipCut + 0.18, skipField);

                // Gradual dusty erosion during fadeout
                float fadeThresh = lerp(0.98, 0.0, stripFade);
                float fadeMask = smoothstep(fadeThresh - 0.22, fadeThresh + 0.18, clodNoise * 0.62 + (1.0 - across) * 0.42);

                half3 col = lerp(_MidColor.rgb, _TrenchColor.rgb, (half)saturate(coreTrench * furrowRidges));
                col = lerp(col, _BermColor.rgb, (half)saturate(bermRing * (0.65 + clodNoise * 0.45)));

                float baseAlpha = lerp(_MidColor.a, _TrenchColor.a, saturate(coreTrench));
                baseAlpha = max(baseAlpha, bermRing * _BermColor.a);
                float alpha = outerMask * fractureMask * fadeMask * baseAlpha * saturate(0.38 + pressure * 0.72) * stripFade * _Opacity;

                clip(alpha - 0.015);
                return half4(col, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
