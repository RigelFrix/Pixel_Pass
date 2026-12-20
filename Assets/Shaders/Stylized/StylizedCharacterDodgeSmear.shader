Shader "Stylized/Dodge Character Smear"
{
    Properties
    {
        [MainTexture] _BaseMap("Character Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Character Base Color", Color) = (1, 1, 1, 1)
        _SmearVecWS("Smear Trail Vector WS", Vector) = (0, 0, -1, 0)
        _SmearPerpWS("Screen-Perp Axis WS", Vector) = (0, 1, 0, 0)
        _CameraViewDirWS("Camera View Dir WS", Vector) = (0, 0, -1, 0)
        _StreakDensity("Streak Density (per m)", Range(4, 24)) = 8.5
        _Thinness("Streak Thinness", Range(0, 1)) = 0.30
        _LengthVariation("Streak Length Variation", Range(0, 0.85)) = 0.56
        _TailFadePower("Tail Fade Power", Range(0.5, 4.0)) = 0.95
        _Desaturate("Color Softening", Range(0, 1)) = 0.14
        _TipBrighten("Tip Motion Brightening", Range(0, 1)) = 0.32
        _Alpha("Overall Opacity", Range(0, 1)) = 0.92
        _Seed("Seed", Float) = 1.0
        _CameraEdgeMode("Camera-Edge Sketch Mode", Range(0, 1)) = 0.0
        _EdgeRimPower("Camera Rim Tightness", Range(0.5, 4.0)) = 1.65
        _SketchInkMix("Ragged Sketch Ink Depth", Range(0, 1)) = 0.72
        _SketchInkColor("Sketch Ink Tint", Color) = (0.06, 0.05, 0.07, 1.0)
        _AccentRimColor("Edge Rim Accent Color", Color) = (1.0, 0.56, 0.22, 1.0)
        _AccentRimMix("Edge Rim Accent Strength", Range(0, 1)) = 0.22
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+4"
            "IgnoreProjector" = "True"
        }

        // Single-pass lightweight trailing extrusion sliced in fixed world space into organically
        // randomized medium-thin smears. When _CameraEdgeMode > 0, restricts extrusion to camera-facing
        // grazing silhouette edges (leaving the solid character body un-deformed!) and renders
        // ragged hand-sketched charcoal/ink speedline-smears seamlessly blended with the character's colors.
        Pass
        {
            Name "CharacterDodgeSmear"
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
                float4 _SmearVecWS;
                float4 _SmearPerpWS;
                float4 _CameraViewDirWS;
                float _StreakDensity;
                float _Thinness;
                float _LengthVariation;
                float _TailFadePower;
                float _Desaturate;
                float _TipBrighten;
                float _Alpha;
                float _Seed;
                float _CameraEdgeMode;
                float _EdgeRimPower;
                float _SketchInkMix;
                half4 _SketchInkColor;
                half4 _AccentRimColor;
                float _AccentRimMix;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float acrossWS : TEXCOORD1;
                float extrudeT : TEXCOORD2;
                float rimFactor : TEXCOORD3;
                float alongWS : TEXCOORD4;
            };

            // Ultra-cheap single-pass 1D -> 3D deterministic hash (zero loops, zero texture fetches)
            float3 hash13(float p)
            {
                float3 p3 = frac(float3(p, p, p) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float sketchNoise2D(float2 p)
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
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = SafeNormalize(TransformObjectToWorldNormal(IN.normalOS));

                float3 smearVec = _SmearVecWS.xyz;
                float smearLen = length(smearVec);
                float3 smearDir = smearLen > 1e-4 ? (smearVec / smearLen) : float3(0.0, 0.0, -1.0);
                float extrudeT = 0.0;
                float camRim = 0.0;

                if (smearLen > 1e-4)
                {
                    float align = dot(nWS, smearDir);
                    float classicExtrude = saturate(smoothstep(-0.32, 0.30, align));

                    float edgeMode = saturate(_CameraEdgeMode);
                    if (edgeMode > 0.01)
                    {
                        // True camera-relative grazing silhouette rim (orthographic & perspective accurate):
                        // Selects ONLY outer camera-visible edges (head, shoulders, arms, flanks, thighs, boots)
                        // while leaving the solid camera-facing body interior untouched (zero body deformation!).
                        float3 viewDir = SafeNormalize(_CameraViewDirWS.xyz);
                        float ndotv = abs(dot(nWS, viewDir));
                        float rimPow = max(0.5, _EdgeRimPower);
                        camRim = pow(saturate(smoothstep(0.76, 0.06, ndotv)), rimPow);

                        // Combine camera grazing edges + trailing faces so both side contours and wake throw sketched smears
                        float camEdgeExtrude = saturate(
                            camRim * lerp(0.74, 1.12, smoothstep(-0.65, 0.35, align))
                            + smoothstep(0.18, 0.72, align) * 0.64);
                        extrudeT = lerp(classicExtrude, camEdgeExtrude, edgeMode);

                        // Subtle outward push perpendicular to the camera ray right at the silhouette rim so
                        // ragged ink sketches sit cleanly around the solid body edges with crisp 2.5D depth
                        float3 silOut = nWS - viewDir * dot(nWS, viewDir);
                        float silLen = length(silOut);
                        silOut = silLen > 1e-4 ? (silOut / silLen) : smearDir;
                        float vRand = frac(sin(dot(posWS.xz, float2(12.9898, 78.233)) + posWS.y * 19.19 + _Seed) * 43758.5453);
                        float pushAmp = (0.024 + smearLen * 0.008) * camRim * edgeMode;
                        posWS += silOut * pushAmp + smearVec * (extrudeT * lerp(0.76, 1.24, vRand));
                    }
                    else
                    {
                        extrudeT = classicExtrude;
                        float vRand = frac(sin(dot(posWS.xz, float2(12.9898, 78.233)) + posWS.y * 19.19 + _Seed) * 43758.5453);
                        posWS += smearVec * (extrudeT * lerp(0.84, 1.16, vRand));
                    }
                }

                // Project world position directly onto the CPU-precomputed screen-perp axis so
                // streak bands stay fixed in world coordinates even as the character moves in Y.
                OUT.acrossWS = dot(posWS, _SmearPerpWS.xyz);
                OUT.alongWS = dot(posWS, smearDir);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                OUT.extrudeT = extrudeT;
                OUT.rimFactor = camRim;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Keep leading faces clean inside the real opaque character
                clip(IN.extrudeT - 0.03);

                float alongNorm = saturate((IN.extrudeT - 0.03) / 0.97);
                float edgeMode = saturate(_CameraEdgeMode);

                // Fixed world-space streak lanes with single cheap 3-channel hash for length, width & center jitter
                float laneCoord = IN.acrossWS * max(4.0, _StreakDensity) + _Seed * 3.17;
                float laneId = floor(laneCoord);
                float3 rnd = hash13(laneId + _Seed * 17.3);

                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 rawAlbedo = texSample.rgb * _BaseColor.rgb;
                half luma = dot(rawAlbedo, half3(0.299h, 0.587h, 0.114h));
                half3 smearBaseCol = lerp(rawAlbedo, half3(luma, luma, luma), (half)saturate(_Desaturate));

                if (edgeMode > 0.01)
                {
                    // -----------------------------------------------------------------
                    // CAMERA-EDGE RAGGED SKETCHED SPEEDLINE-SMEAR (Mob Psycho 100 style)
                    // Layer A: Ragged, choppy dry-brush charcoal/ink sketches hugging the camera rim
                    // Layer B: Longer razor-tapered speedline-smears seamlessly fused with the object's color
                    // -----------------------------------------------------------------
                    float dryBrush = sketchNoise2D(float2(IN.acrossWS * max(4.0, _StreakDensity) * 1.9 + _Seed * 2.1,
                                                          IN.alongWS * 4.2 - _Seed * 1.3));
                    float fineTooth = sketchNoise2D(float2(IN.acrossWS * max(4.0, _StreakDensity) * 4.8 - _Seed,
                                                           alongNorm * 9.5 + _Seed * 3.7));

                    // Layer B: Long character-colored speedline-smear streaks with jagged ragged flanks
                    float jitteredCenter = (rnd.x - 0.5) * 0.44 + (dryBrush - 0.5) * 0.22;
                    float laneDist = abs((frac(laneCoord) - 0.5 - jitteredCenter) * 2.0);
                    float maxT = lerp(saturate(1.0 - _LengthVariation), 1.0, rnd.x);
                    float prog = saturate(alongNorm / max(maxT, 0.14));
                    float baseWidth = lerp(0.42, 0.80, rnd.y) * lerp(1.0, 0.54, _Thinness);
                    float raggedW = baseWidth * pow(saturate(1.0 - prog), 1.35) * lerp(0.76, 1.18, fineTooth);
                    float laneActive = step(0.14, rnd.z) * step(alongNorm, maxT);
                    float streakMask = (1.0 - smoothstep(max(raggedW - 0.10, 0.0), max(raggedW, 0.01), laneDist)) * laneActive;
                    // Dry-brush breakups near the tapering tail so strokes feel hand-drawn
                    streakMask *= smoothstep(0.18 + prog * 0.34, 0.48 + prog * 0.30, dryBrush * 0.65 + fineTooth * 0.35 + (1.0 - prog) * 0.42);

                    // Layer A: Dense choppy ragged charcoal sketches hugging close/mid along camera-facing edges
                    float sketchCoord = IN.acrossWS * max(4.0, _StreakDensity) * 2.45 + _Seed * 7.31;
                    float sketchId = floor(sketchCoord);
                    float3 sRnd = hash13(sketchId + _Seed * 31.7);
                    float sDist = abs((frac(sketchCoord) - 0.5 - (sRnd.x - 0.5) * 0.38) * 2.0);
                    float sMaxT = lerp(0.14, 0.60, sRnd.y) * lerp(0.75, 1.18, saturate(IN.rimFactor));
                    float sProg = saturate(alongNorm / max(sMaxT, 0.10));
                    float sHalfW = lerp(0.32, 0.72, sRnd.z) * pow(saturate(1.0 - sProg), 1.15) * lerp(0.72, 1.24, dryBrush);
                    float sketchMask = (1.0 - smoothstep(max(sHalfW - 0.12, 0.0), max(sHalfW, 0.01), sDist))
                                     * step(0.20, sRnd.z) * step(alongNorm, sMaxT)
                                     * smoothstep(0.16, 0.62, IN.rimFactor + (1.0 - alongNorm) * 0.40);
                    sketchMask *= smoothstep(0.24, 0.58, fineTooth * 0.60 + dryBrush * 0.40 + (1.0 - sProg) * 0.25);

                    float combinedMask = saturate(max(streakMask, sketchMask));
                    clip(combinedMask - 0.06);

                    // Seamless character/object color fusion:
                    // - Root stays 100% grounded in the real surface pigment (rawAlbedo)
                    // - Ragged outer sketch borders & charcoal whiskers deepen the object's OWN pigment into ink
                    // - Inner speedline spines catch a subtle warm motion highlight without bleaching to flat white
                    half3 charDarkInk = lerp(smearBaseCol * 0.22h, _SketchInkColor.rgb * (0.45h + smearBaseCol * 0.90h), (half)saturate(_SketchInkMix));
                    float innerSpine = 1.0 - smoothstep(0.0, max(raggedW * 0.48, 0.01), laneDist);
                    float borderSketch = saturate((1.0 - innerSpine) * 0.72 + sketchMask * (1.0 - streakMask * 0.55));

                    half3 streakCol = lerp(smearBaseCol * 1.04h, charDarkInk, (half)saturate(borderSketch * 0.85));
                    // Subtle warm kinetic glint strictly along inner spines near mid-streak (preserves character hue!)
                    half accentGlow = (half)(innerSpine * smoothstep(0.10, 0.55, alongNorm) * (1.0 - prog * 0.55) * saturate(_AccentRimMix));
                    streakCol = lerp(streakCol, lerp(smearBaseCol * 1.38h, _AccentRimColor.rgb, 0.55h), accentGlow);

                    // Pure ragged dark-ink sketches dominate where only the choppy edge-sketch layer is present
                    float onlySketch = saturate(sketchMask * (1.0 - streakMask * 0.72));
                    half3 finalCol = lerp(streakCol, charDarkInk, (half)saturate(onlySketch * 0.88 + (1.0 - smoothstep(0.0, 0.22, alongNorm)) * 0.15));
                    // Blend cleanly from pure character albedo right at the body edge
                    float rootGlue = 1.0 - smoothstep(0.0, 0.16, alongNorm);
                    finalCol = lerp(finalCol, smearBaseCol, (half)(rootGlue * 0.62 * (1.0 - onlySketch * 0.75)));

                    float invProg = saturate(1.0 - min(prog, sProg) * 0.88);
                    float tailFade = lerp(invProg, invProg * invProg, saturate(_TailFadePower - 0.5));
                    float rootEntry = smoothstep(0.0, 0.04, alongNorm);
                    float finalAlpha = saturate(_Alpha * combinedMask * (0.34 + 0.66 * tailFade) * rootEntry);
                    clip(finalAlpha - 0.04);

                    return half4(finalCol, (half)finalAlpha);
                }

                // Classic Perfect Dodge smear path (_CameraEdgeMode == 0, preserved verbatim for Niko)
                clip(rnd.z - 0.16);
                float jitteredCenter = (rnd.x - 0.5) * 0.42;
                float laneDist = abs((frac(laneCoord) - 0.5 - jitteredCenter) * 2.0);
                float maxT = lerp(saturate(1.0 - _LengthVariation), 1.0, rnd.x);
                clip(maxT - alongNorm);
                float prog = saturate(alongNorm / max(maxT, 0.12));

                float baseWidth = lerp(0.46, 0.78, rnd.y) * lerp(1.0, 0.56, _Thinness);
                float halfWidth = baseWidth * (1.0 - prog * prog * 0.78);
                float edgeMask = 1.0 - smoothstep(max(halfWidth - 0.08, 0.0), max(halfWidth, 0.01), laneDist);
                clip(edgeMask - 0.06);

                float invProg = saturate(1.0 - prog * 0.90);
                float tailFade = lerp(invProg, invProg * invProg, saturate(_TailFadePower - 0.5));
                float spine = 1.0 - smoothstep(0.0, max(halfWidth * 0.45, 0.01), laneDist);
                float rootEntry = smoothstep(0.0, 0.07, alongNorm);

                half tipLift = (half)saturate(alongNorm * _TipBrighten + spine * 0.22);
                half3 smearCol = lerp(smearBaseCol, half3(1.0h, 1.0h, 1.0h), tipLift) * (half)lerp(1.0, 1.20, spine);

                float finalAlpha = saturate(_Alpha * edgeMask * (0.25 + 0.75 * tailFade) * rootEntry);
                clip(finalAlpha - 0.03);

                return half4(smearCol, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
