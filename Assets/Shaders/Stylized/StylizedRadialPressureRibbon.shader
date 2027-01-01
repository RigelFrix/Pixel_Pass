Shader "Stylized/Radial Pressure Ribbon"
{
    Properties
    {
        _CoreColor("Bright Wind Core", Color) = (1.0, 1.0, 1.0, 1.0)
        _EdgeShadowColor("Cel Rim Shadow", Color) = (0.80, 0.89, 0.99, 1.0)
        _GlowColor("Contact Ignition Glow", Color) = (0.96, 1.0, 0.82, 1.0)
        _Head("Head Progress", Range(0, 1)) = 1.0
        _Tail("Tail Progress", Range(0, 1)) = 0.0
        _Progress("Normalized Age", Range(0, 1)) = 0.0
        _Opacity("Opacity", Range(0, 1)) = 0.92
        _Dissolve("Shear Dissolve", Range(0, 1)) = 0.0
        _CoreGlow("Epicenter Glow Strength", Range(0, 1.5)) = 0.6
        _Seed("Procedural Seed", Float) = 1.0
        _Mode("Mode (0=3D Ribbon Blade, 1=Epicenter Vortex Ring)", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+13"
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
                half4 _EdgeShadowColor;
                half4 _GlowColor;
                float _Head;
                float _Tail;
                float _Progress;
                float _Opacity;
                float _Dissolve;
                float _CoreGlow;
                float _Seed;
                float _Mode;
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

            float fbm2(float2 p)
            {
                float n = noise2D(p) * 0.65;
                n += noise2D(p * 2.13 + float2(7.3, -4.1)) * 0.35;
                return n;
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
                if (_Opacity <= 0.004)
                {
                    discard;
                }

                // Mode 1: Concentrated open-center white pressure vortex ring right at fist contact
                if (_Mode >= 0.5)
                {
                    float2 p = IN.uv * 2.0 - 1.0;
                    float r = length(p);
                    if (r > 1.02 || r < 0.14)
                    {
                        discard;
                    }

                    float ang = atan2(p.y, p.x);
                    float swirlCoord = ang * 2.546479 + r * 3.8 - _Progress * 5.2 + _Seed;
                    float swirl = fbm2(float2(swirlCoord, r * 4.5 + _Seed * 0.7));
                    float ripple = (swirl - 0.5) * 0.16;

                    float innerR = lerp(0.34, 0.66, saturate(_Progress * 1.15)) + ripple * 0.55;
                    float outerR = lerp(0.76, 0.96, saturate(_Progress * 0.85)) + ripple;

                    float innerEdge = smoothstep(innerR - 0.06, innerR + 0.07, r);
                    float outerEdge = 1.0 - smoothstep(outerR - 0.10, outerR + 0.04, r);
                    float ringMask = innerEdge * outerEdge;

                    // Crisp luminous core band with subtle inner ignition glow & cool outer cel edge
                    float midR = (innerR + outerR) * 0.5;
                    float coreBand = 1.0 - smoothstep(0.04, max(0.08, (outerR - innerR) * 0.45), abs(r - midR));
                    float innerHot = (1.0 - smoothstep(innerR, innerR + 0.14, r)) * saturate(_CoreGlow);

                    float shearBreak = smoothstep(_Dissolve * 0.92 - 0.12, _Dissolve * 0.92 + 0.22, swirl * 0.72 + coreBand * 0.45);
                    float alpha = ringMask * shearBreak * _Opacity;
                    clip(alpha - 0.015);

                    half3 col = lerp(_EdgeShadowColor.rgb, _CoreColor.rgb, (half)saturate(coreBand * 0.85 + 0.22));
                    col = lerp(col, _GlowColor.rgb, (half)saturate(innerHot * 0.72));
                    col += _GlowColor.rgb * (half)(innerHot * 0.25);
                    return half4(col, (half)saturate(alpha));
                }

                // Mode 0: Broad sculpted 3D radial pressure ribbon blade
                // uv.x = normalized length s (0=epicenter origin, 1=outer swept tip)
                // uv.y = across blade width (0=torn trailing edge, 1=crisp leading cel edge)
                float s = IN.uv.x;
                float v = IN.uv.y;
                float span = max(_Head - _Tail, 0.008);
                float along = (s - _Tail) / span;
                if (along < -0.02 || along > 1.02)
                {
                    discard;
                }
                float alongSat = saturate(along);

                // Razor-sharp calligraphic taper at origin/tail and sweeping leading tip
                float tailTaper = smoothstep(0.0, 0.18, alongSat);
                float headTaper = 1.0 - smoothstep(0.84, 1.0, alongSat);
                float endEnvelope = tailTaper * headTaper;

                // Longitudinal wind-shear striations running down the broad ribbon body
                float shearA = noise2D(float2(s * 6.5 - _Progress * 4.2 + _Seed, v * 3.8 + _Seed * 0.37));
                float shearB = noise2D(float2(s * 16.0 - _Progress * 7.8 - _Seed * 1.4, v * 9.5));
                float windGrain = shearA * 0.65 + shearB * 0.35;

                // Asymmetric blade profile: crisp pure-white leading edge (v~0.88), jagged/feathered trailing wake (v~0.10)
                float leadLimit = 0.96 - (1.0 - endEnvelope) * 0.44 - (shearA - 0.5) * 0.08;
                float trailLimit = 0.08 + (1.0 - endEnvelope) * 0.46 + (windGrain - 0.38) * 0.36;

                float leadMask = 1.0 - smoothstep(leadLimit - 0.07, leadLimit + 0.025, v);
                float trailMask = smoothstep(trailLimit - 0.06, trailLimit + 0.14, v);
                float bodyMask = leadMask * trailMask;

                // Progressive directional shear dissolve so ribbons shred into whipping air strands as they disperse
                float dissThresh = _Dissolve * 1.08;
                float strandField = windGrain * 0.72 + smoothstep(0.20, 0.88, v) * 0.36;
                float dissolveMask = smoothstep(dissThresh - 0.18, dissThresh + 0.16, strandField);

                // Cel-like two-tone air shading: bright luminous white core + subtle cool underside shadow
                float coreWeight = smoothstep(0.28, 0.78, v) * lerp(0.82, 1.05, windGrain);
                float epicentreGlow = (1.0 - smoothstep(0.0, 0.28, s)) * saturate(_CoreGlow) * (1.0 - _Progress);

                half3 col = lerp(_EdgeShadowColor.rgb, _CoreColor.rgb, (half)saturate(coreWeight));
                col = lerp(col, _GlowColor.rgb, (half)saturate(epicentreGlow * 0.55));
                col += _CoreColor.rgb * (half)(epicentreGlow * 0.18);

                float vertOpacity = saturate((float)IN.color.a);
                float alpha = bodyMask * dissolveMask * endEnvelope * vertOpacity * _Opacity;
                clip(alpha - 0.015);

                return half4(col, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
