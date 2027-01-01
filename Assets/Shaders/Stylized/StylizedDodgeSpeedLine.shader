Shader "Stylized/Dodge Speed Line"
{
    Properties
    {
        [MainTexture] _BaseMap("Source Character Map", 2D) = "white" {}
        [MainColor] _BaseColor("Source Character Color", Color) = (1, 1, 1, 1)
        _CoreColor("Core Highlight Color", Color) = (0.96, 0.99, 1.0, 1.0)
        _EdgeColor("Edge Contrast Color", Color) = (0.22, 0.40, 0.68, 1.0)
        _Alpha("Alpha", Range(0, 1)) = 0.82
        _Head("Head Progress", Range(0, 1)) = 1.0
        _Tail("Tail Progress", Range(0, 1)) = 0.0
        _Clip("Breakup Erosion", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
        _SourceColorBlend("Character Color Blend", Range(0, 1)) = 0.0
        _SketchStyle("Ragged Sketch Style", Range(0, 1)) = 0.0
        _SourceUvHint("Source UV Sample Hint", Vector) = (0.5, 0.5, 0.14, 0.0)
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

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _CoreColor;
                half4 _EdgeColor;
                float _Alpha;
                float _Head;
                float _Tail;
                float _Clip;
                float _Seed;
                float _SourceColorBlend;
                float _SketchStyle;
                float4 _SourceUvHint;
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
                // uv.x runs 0 (origin / wake end) -> 1 (character silhouette end)
                // uv.y runs 0 -> 1 across thickness
                float u = IN.uv.x;
                float v = abs(IN.uv.y * 2.0 - 1.0);

                float span = max(_Head - _Tail, 1e-4);
                float localAlong = (u - _Tail) / span;
                clip(localAlong);
                clip(1.0 - localAlong);

                float sketch = saturate(_SketchStyle);
                float colorBlend = saturate(_SourceColorBlend);

                // Sharp anime needle silhouette: long sleek tail, crisp pointed leading tip
                float tailTaper = smoothstep(0.0, lerp(0.34, 0.44, sketch), localAlong);
                float headTaper = smoothstep(1.0, lerp(0.80, 0.86, sketch), localAlong);
                float needleProfile = tailTaper * headTaper;

                // Hand-inked stroke jitter + ragged charcoal brush teeth when _SketchStyle > 0
                float strokeJitter = (noise2D(float2(u * 9.0 + _Seed, _Seed * 1.7)) - 0.5) * 0.18;
                float raggedTooth = (noise2D(float2(u * 26.0 + _Seed * 3.1, IN.uv.y * 5.0 + _Seed * 2.3)) - 0.5) * (0.44 * sketch);
                float halfWidth = saturate(needleProfile * (0.92 + strokeJitter + raggedTooth));

                // Hard graphic outer edge cutout (readable on bright and dark environments alike)
                float outerMask = 1.0 - smoothstep(max(halfWidth - 0.14, 0.0), max(halfWidth, 0.01), v);
                clip(outerMask - 0.25);

                // Parallel dry-brush charcoal fiber striations when _SketchStyle > 0 (like sketched speedline-smears!)
                float fiber = noise2D(float2(u * 14.0 - _Seed * 1.7, IN.uv.y * 9.5 + _Seed * 4.3));
                float fiberMask = lerp(1.0, smoothstep(0.18, 0.52, fiber + (1.0 - v) * 0.48), sketch * 0.72);
                clip(fiberMask - 0.12);

                // Break up the tail into crisp dissipating segments during late release
                float breakupNoise = noise2D(float2(u * 6.5 + _Seed * 2.3, IN.uv.y * 2.2 - _Seed));
                float tailBias = lerp(1.0, 0.35, localAlong);
                clip(breakupNoise - _Clip * tailBias);

                // Core & edge palette: optionally fuse seamlessly with the character/object's real GPU surface texture!
                half3 coreCol = _CoreColor.rgb;
                half3 edgeCol = _EdgeColor.rgb;
                if (colorBlend > 0.01)
                {
                    float2 sampleUV = frac(_SourceUvHint.xy + float2(u * _SourceUvHint.z, (IN.uv.y - 0.5) * 0.06));
                    sampleUV = sampleUV * _BaseMap_ST.xy + _BaseMap_ST.zw;
                    half3 charSurface = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV).rgb * _BaseColor.rgb;
                    // Match typical Stylized/Character Lit daylight exposure so streaks blend naturally into the body
                    half3 litChar = saturate(charSurface * 1.08h);
                    // Character-harmonized dark charcoal sketch edge + rich body-color core with subtle energy glint
                    half3 charSketchEdge = litChar * 0.24h + _EdgeColor.rgb * 0.16h;
                    half3 charFusedCore = lerp(litChar * 1.18h, lerp(litChar * 1.35h, _CoreColor.rgb, 0.38h), (half)saturate(0.35 + localAlong * 0.45));
                    coreCol = lerp(coreCol, charFusedCore, (half)colorBlend);
                    edgeCol = lerp(edgeCol, charSketchEdge, (half)colorBlend);
                }

                // Crisp core framed by ragged dark sketch edge; glue smoothly into character color near silhouette end
                float coreMask = 1.0 - smoothstep(halfWidth * lerp(0.32, 0.24, sketch), max(halfWidth * lerp(0.68, 0.74, sketch), 0.01), v);
                half3 col = lerp(edgeCol, coreCol, saturate(coreMask * 0.90 + localAlong * 0.15));

                float finalAlpha = saturate(_Alpha * (0.55 + 0.45 * needleProfile) * outerMask * fiberMask);
                clip(finalAlpha - 0.02);

                return half4(col, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
