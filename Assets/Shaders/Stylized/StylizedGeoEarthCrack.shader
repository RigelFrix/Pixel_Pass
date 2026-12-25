Shader "Stylized/Geo Earth Crack"
{
    Properties
    {
        _CrackMode("Mode (0=Corridor Fissure, 1=Crater & Telegraph Ring)", Float) = 0.0
        _ChasmColor("Deep Fractured Chasm Core", Color) = (0.07, 0.055, 0.06, 0.96)
        _SoilColor("Crushed Earth & Dust Halo", Color) = (0.44, 0.33, 0.27, 0.72)
        [HDR] _EmberColor("Molten Crack Ember Vein", Color) = (3.10, 0.86, 0.16, 1.0)
        [HDR] _RingColor("Telegraph Fault Ring Color", Color) = (2.75, 0.56, 0.12, 1.0)
        _RevealProgress("Wave Reveal Progress (0..1)", Range(0.0, 1.2)) = 1.0
        _EmberHeat("Ember Heat Intensity", Range(0.0, 2.0)) = 1.0
        _TelegraphWeight("Telegraph Ring Weight (Mode 1)", Range(0.0, 1.0)) = 0.0
        _Fade("Fade Out (1=Fresh, 0=Gone)", Range(0.0, 1.0)) = 1.0
        _Seed("Pattern Seed", Float) = 1.0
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
            Name "ForwardEarthCrack"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _CrackMode;
                half4 _ChasmColor;
                half4 _SoilColor;
                half4 _EmberColor;
                half4 _RingColor;
                float _RevealProgress;
                float _EmberHeat;
                float _TelegraphWeight;
                float _Fade;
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

            float2 CrackHash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float CrackHash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float CrackNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = CrackHash21(i);
                float b = CrackHash21(i + float2(1.0, 0.0));
                float c = CrackHash21(i + float2(0.0, 1.0));
                float d = CrackHash21(i + float2(1.0, 1.0));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Cellular Voronoi distance to nearest cell edge (F2 - F1): produces razor-sharp polygonal earth cracks!
            float VoronoiEdgeDist(float2 p, float seedOffset)
            {
                float2 n = floor(p);
                float2 f = frac(p);
                float2 closestOffset = 0.0;
                float2 closestVec = 0.0;
                float minDist = 8.0;

                [unroll]
                for (int j = -1; j <= 1; j++)
                {
                    [unroll]
                    for (int i = -1; i <= 1; i++)
                    {
                        float2 g = float2((float)i, (float)j);
                        float2 o = CrackHash22(n + g + seedOffset) * 0.82 + 0.09;
                        float2 r = g + o - f;
                        float d = dot(r, r);
                        if (d < minDist)
                        {
                            minDist = d;
                            closestVec = r;
                            closestOffset = g;
                        }
                    }
                }

                float edgeDist = 8.0;
                [unroll]
                for (int j2 = -1; j2 <= 1; j2++)
                {
                    [unroll]
                    for (int i2 = -1; i2 <= 1; i2++)
                    {
                        float2 g = closestOffset + float2((float)i2, (float)j2);
                        float2 o = CrackHash22(n + g + seedOffset) * 0.82 + 0.09;
                        float2 r = g + o - f;
                        float2 diff = r - closestVec;
                        if (dot(diff, diff) > 0.0001)
                        {
                            edgeDist = min(edgeDist, dot(0.5 * (closestVec + r), normalize(diff)));
                        }
                    }
                }
                return edgeDist;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float fade = saturate(_Fade);
                if (fade <= 0.004) discard;

                float2 uv = input.uv;
                float seed = _Seed;

                if (_CrackMode < 0.5)
                {
                    // MODE 0: Traveling Seismic Earth-Crack Corridor (uv.x = 0 foot -> 1 target, uv.y = 0..1 across width)
                    float along = uv.x;
                    float across = abs(uv.y - 0.5) * 2.0; // 0 center .. 1 outer edge

                    // Organic jagged center fault offset
                    float wobble = (CrackNoise2D(float2(along * 4.2 + seed, seed * 1.7)) - 0.5) * 0.24;
                    float distFromSpine = abs((uv.y - 0.5) * 2.0 + wobble);

                    // Progressive unzip front ahead of rising rock crest
                    float revealFront = _RevealProgress;
                    float leadTip = 1.0 - smoothstep(revealFront - 0.06, revealFront + 0.09, along);
                    if (leadTip <= 0.004) discard;

                    // Multi-scale Voronoi fracture grid stretched naturally along the seismic path
                    float2 vorUv = float2(along * 6.8, (uv.y - 0.5) * 4.6);
                    float vCoarse = VoronoiEdgeDist(vorUv, seed);
                    float vFine = VoronoiEdgeDist(vorUv * 2.15 + 3.7, seed + 11.3);

                    // Corridor footprint narrows slightly at stomp origin and fans wider toward eruption
                    float halfWidthMask = 1.0 - smoothstep(0.42, 0.96, distFromSpine + (CrackNoise2D(vorUv * 1.6) - 0.5) * 0.22);
                    float endFeather = smoothstep(0.0, 0.08, along) * (1.0 - smoothstep(0.92, 1.0, along));

                    // Main central rupture trench + crisp branching Voronoi polygonal plate seams
                    float centralTrench = 1.0 - smoothstep(0.06, 0.26, distFromSpine + vCoarse * 0.18);
                    float plateCracks = (1.0 - smoothstep(0.018, 0.085, vCoarse)) * halfWidthMask;
                    float fineCracks = (1.0 - smoothstep(0.015, 0.065, vFine)) * halfWidthMask * 0.65;
                    float crackMask = saturate(max(centralTrench, max(plateCracks, fineCracks)));

                    // Warm crushed soil & dusty shadow halo surrounding the torn rock plates
                    float dustHalo = (1.0 - smoothstep(0.20, 0.95, across + (CrackNoise2D(vorUv * 2.2) - 0.5) * 0.26)) * 0.62;

                    // Incandescent Ashen Regent ember heat flares strongest right at the unzipping crack front!
                    float frontPulse = exp(-pow((along - revealFront) * 5.2, 2.0));
                    float emberCore = (1.0 - smoothstep(0.0, 0.048, vCoarse)) * halfWidthMask + centralTrench * 0.85;
                    float emberIntensity = saturate(emberCore) * (_EmberHeat * 0.65 + frontPulse * 1.35);

                    half3 rgb = lerp(_SoilColor.rgb, _ChasmColor.rgb, (half)crackMask);
                    rgb += _EmberColor.rgb * (half)emberIntensity;

                    // Dusty noise erosion during fadeout
                    float grain = CrackNoise2D(vorUv * 2.6 + seed * 3.1);
                    float fadeMask = smoothstep(lerp(1.02, -0.05, fade) - 0.20, lerp(1.02, -0.05, fade) + 0.16, grain * 0.55 + crackMask * 0.55);

                    float alpha = max(crackMask * _ChasmColor.a, dustHalo * _SoilColor.a) * leadTip * endFeather * fadeMask * fade;
                    clip(alpha - 0.02);
                    return half4(rgb, (half)saturate(alpha));
                }
                else
                {
                    // MODE 1: Circular Crater Fissure & Seismic Telegraph Ring (uv centered at 0.5, 0.5 -> radius 1.0 = strike.Radius)
                    float2 p = (uv - 0.5) * 2.0;
                    float r = length(p);
                    if (r > 1.06) discard;

                    float ang = atan2(p.y, p.x);
                    float radialJitter = (CrackNoise2D(float2(ang * 3.2 + seed, r * 2.4)) - 0.5) * 0.08;
                    float rJit = r + radialJitter;

                    // Voronoi fracture plates across the crater floor + sharp radial stress cracks from center
                    float vCrater = VoronoiEdgeDist(p * 3.6, seed + 5.1);
                    float spokeWave = abs(sin(ang * 4.5 + CrackNoise2D(p * 3.2 + seed) * 1.4));
                    float radialSpokes = (1.0 - smoothstep(0.02, 0.11, spokeWave)) * (1.0 - smoothstep(0.18, 0.96, rJit));

                    float vorCrackMask = (1.0 - smoothstep(0.022, 0.095, vCrater)) * (1.0 - smoothstep(0.68, 0.98, rJit));
                    float centerPit = (1.0 - smoothstep(0.16, 0.58, rJit + vCrater * 0.22)) * (1.0 - _TelegraphWeight * 0.72);
                    float fissureMask = saturate(max(centerPit, max(vorCrackMask, radialSpokes * 0.85)));

                    // Crisp outer seismic fault boundary ring (marks exact strike.Radius lethal zone!)
                    float outerRingBand = 1.0 - smoothstep(0.018, 0.068, abs(r - 0.935 + radialJitter * 0.35));
                    // Converging inner tension crack ring tightening from 0.92 -> 0.12 during telegraph!
                    float innerRingR = lerp(0.92, 0.10, saturate(_RevealProgress));
                    float innerRingBand = (1.0 - smoothstep(0.012, 0.052, abs(r - innerRingR))) * _TelegraphWeight;
                    float telegraphMask = saturate(outerRingBand * (0.35 + 0.65 * _TelegraphWeight) + innerRingBand);

                    // Warm dusty earth halo around crater collar
                    float dustHalo = (1.0 - smoothstep(0.45, 1.02, rJit)) * (0.58 - _TelegraphWeight * 0.28);

                    // Ember veins flare hot across all cracks during telegraph convergence & peak eruption
                    float emberVeins = saturate(
                        (1.0 - smoothstep(0.0, 0.050, vCrater)) * (1.0 - smoothstep(0.55, 0.95, rJit)) +
                        radialSpokes * 0.90 +
                        centerPit * 0.55);
                    float emberStrength = emberVeins * _EmberHeat;

                    half3 rgb = lerp(_SoilColor.rgb, _ChasmColor.rgb, (half)fissureMask);
                    rgb += _EmberColor.rgb * (half)emberStrength;
                    rgb = lerp(rgb, _RingColor.rgb, (half)saturate(telegraphMask * 0.92));

                    float grain = CrackNoise2D(p * 4.5 + seed * 2.1);
                    float fadeMask = smoothstep(lerp(1.02, -0.05, fade) - 0.20, lerp(1.02, -0.05, fade) + 0.16, grain * 0.50 + max(fissureMask, telegraphMask) * 0.60);

                    float crackReveal = saturate(0.45 + 0.55 * _RevealProgress);
                    float baseAlpha = max(fissureMask * _ChasmColor.a * crackReveal, dustHalo * _SoilColor.a);
                    float alpha = max(baseAlpha, telegraphMask * 0.92) * fadeMask * fade;
                    clip(alpha - 0.02);
                    return half4(rgb, (half)saturate(alpha));
                }
            }
            ENDHLSL
        }
    }
}
