Shader "Stylized/Impact Smoke Burst"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (0.98, 0.99, 1.0, 1.0)
        _LoColor("Shadow Color", Color) = (0.58, 0.65, 0.78, 1.0)
        _RimColor("Early Flash Rim Color", Color) = (1.0, 0.34, 0.16, 1.0)
        _Alpha("Alpha", Range(0, 1)) = 0.80
        _Progress("Burst Progress", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
        _Mode("Mode (0=RadialCollar, 1=WispPlume)", Float) = 0.0
        _AspectStretch("Stretch", Range(0.5, 2.5)) = 1.0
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
                half4 _RimColor;
                float _Alpha;
                float _Progress;
                float _Seed;
                float _Mode;
                float _AspectStretch;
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

            float SmokeHash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float SmokeNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = SmokeHash21(i);
                float b = SmokeHash21(i + float2(1.0, 0.0));
                float c = SmokeHash21(i + float2(0.0, 1.0));
                float d = SmokeHash21(i + float2(1.0, 1.0));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float SmokeFbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                UNITY_UNROLL
                for (int i = 0; i < 3; i++)
                {
                    v += a * SmokeNoise2D(p);
                    p = p * 2.07 + 13.7;
                    a *= 0.5;
                }
                return v;
            }

            float SmokeLobe(float2 p, float2 c, float2 r)
            {
                float2 q = (p - c) / max(r, float2(0.02, 0.02));
                return exp(-dot(q, q) * 2.25);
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
                float prog = saturate(_Progress);
                float invP = 1.0 - prog;
                float easeOut = 1.0 - invP * invP * invP;
                float2 p = (IN.uv - 0.5) * 2.0;

                float alphaMask = 0.0;
                float litFactor = 0.5;
                float earlyFlash = (1.0 - smoothstep(0.0, 0.30, prog));

                if (_Mode < 0.5)
                {
                    // Mode 0: Radial Pressure Collar with jagged irregular rim & open center cavity
                    float r = length(p);
                    clip(1.02 - r);

                    float ang = atan2(p.y, p.x);
                    float2 unitRing = float2(cos(ang), sin(ang));
                    float lobeCoarse = SmokeFbm(unitRing * 2.15 + float2(_Seed * 1.37, -_Seed * 0.83) + easeOut * 0.45);
                    float lobeFine = SmokeNoise2D(unitRing * 5.8 + float2(-_Seed * 2.1, _Seed * 1.9) - easeOut * 0.70);
                    float irreg = (lobeCoarse * 0.68 + lobeFine * 0.32) - 0.48;

                    // Fast outward cavity expansion keeps the struck target & Niko readable inside the blast
                    float innerHole = lerp(0.14, 0.74, easeOut) + irreg * lerp(0.08, 0.20, easeOut);
                    float outerRim = lerp(0.54, 0.94, easeOut) + irreg * lerp(0.24, 0.18, easeOut);
                    outerRim = max(innerHole + 0.06, outerRim);

                    float innerEdge = smoothstep(innerHole - 0.055, innerHole + 0.065, r);
                    float outerEdge = 1.0 - smoothstep(outerRim - 0.095, outerRim + 0.045, r);
                    float collar = innerEdge * outerEdge;

                    // Sharp stylized anime wisps radiating outward as the collar tears apart
                    float rayNoise = SmokeFbm(unitRing * 3.8 + float2(r * 2.2 - easeOut * 1.6, _Seed * 2.7));
                    float erodeClip = lerp(0.10, 0.66, prog * prog);
                    float erodeMask = smoothstep(erodeClip, erodeClip + 0.20, rayNoise + collar * 0.36);

                    alphaMask = collar * erodeMask;
                    float radialRim = saturate((r - innerHole) / max(0.06, outerRim - innerHole));
                    litFactor = saturate(0.28 + radialRim * 0.62 + lobeFine * 0.22);
                    earlyFlash *= saturate(1.0 - radialRim * 0.85);
                }
                else
                {
                    // Mode 1: Irregular Directional Wisp Plume stretched radially along local +X
                    float stretch = max(0.5, _AspectStretch);
                    float2 q = float2(p.x / stretch, p.y);
                    float n = SmokeFbm(q * 2.6 + float2(_Seed * 1.9 - easeOut * 1.15, -_Seed * 1.3));

                    float field = 0.0;
                    field += SmokeLobe(q, float2(0.08, 0.02), float2(0.42, 0.28));
                    field += SmokeLobe(q, float2(-0.24, 0.16), float2(0.30, 0.22)) * 0.85;
                    field += SmokeLobe(q, float2(0.34, -0.10), float2(0.26, 0.20)) * 0.78;
                    field += SmokeLobe(q, float2(-0.10, -0.22), float2(0.24, 0.16)) * 0.62;
                    field *= (0.76 + 0.44 * n);

                    float baseShape = smoothstep(0.30, 0.56, field);
                    float erodeClip = lerp(0.08, 0.72, prog * prog);
                    float erode = smoothstep(erodeClip, erodeClip + 0.22, n * 0.82 + field * 0.38);

                    alphaMask = baseShape * erode;
                    litFactor = saturate(0.32 + q.x * 0.42 + q.y * 0.22 + n * 0.25);
                    earlyFlash *= saturate(0.55 - q.x * 0.45);
                }

                float finalAlpha = saturate(alphaMask) * _Alpha * (1.0 - smoothstep(0.58, 1.0, prog));
                clip(finalAlpha - 0.015);

                half3 baseCol = lerp(_LoColor.rgb, _HiColor.rgb, smoothstep(0.22, 0.78, litFactor));
                half3 col = lerp(baseCol, _RimColor.rgb, (half)(earlyFlash * 0.65));
                return half4(col, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
