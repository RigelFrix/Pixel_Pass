Shader "Stylized/Dodge Speed Line"
{
    Properties
    {
        _CoreColor("Core Highlight Color", Color) = (0.96, 0.99, 1.0, 1.0)
        _EdgeColor("Edge Contrast Color", Color) = (0.22, 0.40, 0.68, 1.0)
        _Alpha("Alpha", Range(0, 1)) = 0.82
        _Head("Head Progress", Range(0, 1)) = 1.0
        _Tail("Tail Progress", Range(0, 1)) = 0.0
        _Clip("Breakup Erosion", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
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
                half4 _CoreColor;
                half4 _EdgeColor;
                float _Alpha;
                float _Head;
                float _Tail;
                float _Clip;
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
                // uv.x runs 0 (origin / afterimage end) -> 1 (destination / Niko end)
                // uv.y runs 0 -> 1 across thickness
                float u = IN.uv.x;
                float v = abs(IN.uv.y * 2.0 - 1.0);

                float span = max(_Head - _Tail, 1e-4);
                float localAlong = (u - _Tail) / span;
                clip(localAlong);
                clip(1.0 - localAlong);

                // Sharp anime needle silhouette: long sleek tail, crisp pointed leading tip
                float tailTaper = smoothstep(0.0, 0.34, localAlong);
                float headTaper = smoothstep(1.0, 0.80, localAlong);
                float needleProfile = tailTaper * headTaper;

                // Subtle organic stroke jitter along the line so it feels hand-inked, not a sterile rectangle
                float strokeJitter = (noise2D(float2(u * 9.0 + _Seed, _Seed * 1.7)) - 0.5) * 0.18;
                float halfWidth = saturate(needleProfile * (0.92 + strokeJitter));

                // Hard graphic outer edge cutout (readable on bright and dark environments alike)
                float outerMask = 1.0 - smoothstep(max(halfWidth - 0.14, 0.0), max(halfWidth, 0.01), v);
                clip(outerMask - 0.25);

                // Break up the tail into crisp dissipating segments during late release
                float breakupNoise = noise2D(float2(u * 6.5 + _Seed * 2.3, IN.uv.y * 2.2 - _Seed));
                float tailBias = lerp(1.0, 0.35, localAlong);
                clip(breakupNoise - _Clip * tailBias);

                // Crisp bright center core framed by cool contrast edge
                float coreMask = 1.0 - smoothstep(halfWidth * 0.32, max(halfWidth * 0.68, 0.01), v);
                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(coreMask * 0.90 + localAlong * 0.15));

                float finalAlpha = saturate(_Alpha * (0.55 + 0.45 * needleProfile) * outerMask);
                clip(finalAlpha - 0.02);

                return half4(col, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
