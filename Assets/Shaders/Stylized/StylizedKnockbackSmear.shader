Shader "Stylized/Knockback Spiky Smear"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _SketchInkColor("Contour Ink Tint", Color) = (0.05, 0.04, 0.07, 1.0)
        _SheenColor("Kinetic Ridge Sheen Color", Color) = (1.0, 0.72, 0.36, 1.0)
        [HideInInspector] _SmearCurrBoneTex("Smear Curr Bone Tex", 2D) = "black" {}
        [HideInInspector] _SmearMidBoneTex("Smear Mid Bone Tex", 2D) = "black" {}
        [HideInInspector] _SmearLagBoneTex("Smear Lag Bone Tex", 2D) = "black" {}
        _KnockbackParamsA("Stretch / NoiseScale / NoisePow / Vel01", Vector) = (1.48, 9.2, 2.85, 1.0)
        _KnockbackParamsB("Irregularity / Breakup / InkMix / Opacity", Vector) = (0.90, 0.78, 0.82, 0.96)
        _KnockbackParamsC("SteppedSeed / TaperPinch / SheenStr / CamRimBias", Vector) = (1.3, 0.24, 0.58, 0.92)
        _CameraViewDirWS("Camera View Dir WS", Vector) = (0, 0, -1, 0)
        _ScreenPerpWS("Screen Perp Axis WS", Vector) = (0, 1, 0, 0)
        _KnockbackDirWS("Knockback Travel Dir WS", Vector) = (0, 0, -1, 0)
        _BodyCenterWS("Body Center WS + Scale", Vector) = (0, 1.5, 0, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+5"
            "IgnoreProjector" = "True"
        }

        // Single-pass GPU-skinned spiky character smear adapted from StylizedSkinnedSmear:
        // Zero detached afterimage copies — anchored strictly at t=0 on the real Boss silhouette,
        // erupting via ridged 3D FBM into ultra-spiky, jagged, character-colored streak spears
        // with deep negative-space gaps, razor ink edges, and snappy stepped anime cadence.
        Pass
        {
            Name "KnockbackSpikyStreakSmear"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertSkinned
            #pragma fragment FragSkinned

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ShaderLibrary/StylizedKnockbackSmearCommon.hlsl"

            TEXTURE2D(_SmearCurrBoneTex);
            SAMPLER(sampler_SmearCurrBoneTex);
            TEXTURE2D(_SmearMidBoneTex);
            SAMPLER(sampler_SmearMidBoneTex);
            TEXTURE2D(_SmearLagBoneTex);
            SAMPLER(sampler_SmearLagBoneTex);

            float _KnockbackBoneWeights[KB_SMEAR_MAX_BONES];

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _SketchInkColor;
                half4 _SheenColor;
                float4 _KnockbackParamsA;
                float4 _KnockbackParamsB;
                float4 _KnockbackParamsC;
                float4 _CameraViewDirWS;
                float4 _ScreenPerpWS;
                float4 _KnockbackDirWS;
                float4 _BodyCenterWS;
            CBUFFER_END

            float KnockbackGetBoneWeight(float idxFloat)
            {
                int b = (int)(idxFloat + 0.5);
                float w = 0.0;
                if (b >= 0 && b < KB_SMEAR_MAX_BONES)
                {
                    w = _KnockbackBoneWeights[b];
                }
                return w;
            }

            // Sharp ridged 3D multifractal noise (knife-edge spiky crests + deep V-shaped valleys, never blobby!)
            float KnockbackRidgedSpike3D(float3 p)
            {
                float n1 = 1.0 - abs(KnockbackSmearGradNoise3D(p));
                float n2 = 1.0 - abs(KnockbackSmearGradNoise3D(p * 2.18 + float3(17.3, -11.9, 23.7)));
                float r1 = n1 * n1;
                float r2 = n2 * n2;
                return saturate(r1 * 0.64 + r2 * 0.36);
            }

            struct SkinnedAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
            };

            struct SkinnedVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 smearData : TEXCOORD2; // x=totalT, y=spikeRidge, z=acrossWS, w=camRim
                float4 detailData : TEXCOORD3; // x=alongDist, y=macroVar, z=maxVertexT, w=unused
            };

            SkinnedVaryings VertSkinned(SkinnedAttributes IN)
            {
                SkinnedVaryings OUT = (SkinnedVaryings)0;

                float4 restPos4 = float4(IN.smearRestPos.xyz, 1.0);
                float3 currWS = KnockbackSkinPoint(TEXTURE2D_ARGS(_SmearCurrBoneTex, sampler_SmearCurrBoneTex), restPos4, IN.smearBoneIdx, IN.smearBoneW);
                float3 currNormWS = KnockbackSkinNormal(TEXTURE2D_ARGS(_SmearCurrBoneTex, sampler_SmearCurrBoneTex), IN.normalOS, IN.smearBoneIdx, IN.smearBoneW);

                float stretch = max(0.0, _KnockbackParamsA.x);
                float noiseScale = max(0.5, _KnockbackParamsA.y);
                float noisePower = max(0.5, _KnockbackParamsA.z);
                float vel01 = saturate(_KnockbackParamsA.w);
                float irregularity = saturate(_KnockbackParamsB.x);
                float steppedSeed = _KnockbackParamsC.x;
                float taperPinch = saturate(_KnockbackParamsC.y);
                float camRimBias = saturate(_KnockbackParamsC.w);

                float regionW = saturate(
                    KnockbackGetBoneWeight(IN.smearBoneIdx.x) * IN.smearBoneW.x +
                    KnockbackGetBoneWeight(IN.smearBoneIdx.y) * IN.smearBoneW.y +
                    KnockbackGetBoneWeight(IN.smearBoneIdx.z) * IN.smearBoneW.z +
                    KnockbackGetBoneWeight(IN.smearBoneIdx.w) * IN.smearBoneW.w
                );

                float3 finalWS = currWS;
                float totalT = 0.0;
                float spikeRidge = 0.0;
                float macroVar = 0.5;
                float camRim = 0.0;
                float alongDist = 0.0;
                float maxVertexT = 1.0;

                if (stretch > 0.001 && regionW > 0.001 && IN.smearRestPos.w > 0.5)
                {
                    float3 midWS = KnockbackSkinPoint(TEXTURE2D_ARGS(_SmearMidBoneTex, sampler_SmearMidBoneTex), restPos4, IN.smearBoneIdx, IN.smearBoneW);
                    float3 lagWS = KnockbackSkinPoint(TEXTURE2D_ARGS(_SmearLagBoneTex, sampler_SmearLagBoneTex), restPos4, IN.smearBoneIdx, IN.smearBoneW);

                    float3 wakeVec = lagWS - currWS;
                    float wakeLen = length(wakeVec);

                    if (wakeLen > 0.004)
                    {
                        float3 wakeDir = wakeVec / wakeLen;
                        float3 viewDir = SafeNormalize(_CameraViewDirWS.xyz);

                        // Select ONLY trailing back faces & outer camera silhouette edges (protect front interior!)
                        float alignDot = dot(currNormWS, wakeDir);
                        float frontFacing = saturate(dot(currNormWS, viewDir));
                        float wakeTowardCam = saturate(dot(wakeDir, viewDir));
                        float interiorProtect = 1.0 - smoothstep(0.20, 0.58, frontFacing) * wakeTowardCam;
                        float trailAlign = smoothstep(-0.32, 0.34, alignDot) * interiorProtect;
                        float ndotv = abs(dot(currNormWS, viewDir));
                        camRim = pow(saturate(smoothstep(0.76, 0.05, ndotv)), 1.35);

                        float surfaceSelect = saturate(max(
                            trailAlign * 0.96,
                            camRim * camRimBias * lerp(0.50, 1.12, smoothstep(-0.58, 0.28, alignDot))));

                        // Ridged 3D multifractal spike field on bind-pose coords + stepped sakuga jitter:
                        // Creates violently spiky, uneven razor spears shooting directly out of the Boss!
                        float3 seedShift = float3(steppedSeed * 1.9, -steppedSeed * 1.3, steppedSeed * 2.3);
                        float3 restScaled = IN.smearRestPos.xyz * noiseScale;

                        spikeRidge = KnockbackRidgedSpike3D(restScaled * float3(1.15, 0.95, 1.15) + seedShift);
                        macroVar   = KnockbackSmearFbm3D(restScaled * float3(0.42, 0.38, 0.42) - seedShift * 0.5);

                        // Extreme contrast between deep valleys (~0.02) and razor-long spikes (~1.45)!
                        float sharpSpike = pow(max(spikeRidge, 0.0001), noisePower);
                        float spikyProfile = lerp(0.18, 0.04 + 1.48 * sharpSpike * lerp(0.45, 1.28, macroVar), irregularity);

                        // Anchored strictly at t=0 on the real Boss (ZERO detached afterimage translation!)
                        float wakeGate = saturate(wakeLen * 2.2);
                        totalT = clamp(spikyProfile * stretch * regionW * surfaceSelect * wakeGate, 0.0, 1.55);
                        maxVertexT = max(0.25, stretch * regionW);

                        // Quadratic-Bezier curve (0..1) + taut razor-spear extension past 1.0
                        float3 ctrl = 2.0 * midWS - 0.5 * (currWS + lagWS);
                        float tCurve = saturate(totalT);
                        float u = 1.0 - tCurve;
                        float3 arcWS = u * u * currWS + 2.0 * u * tCurve * ctrl + tCurve * tCurve * lagWS;
                        float excessT = max(0.0, totalT - 1.0);
                        if (excessT > 0.0001)
                        {
                            float3 tailDir = SafeNormalize(lagWS - midWS);
                            arcWS += tailDir * (wakeLen * excessT * 0.95);
                        }

                        // Slight spiky silhouette flare at root + taut inward taper toward the wake axis
                        float bodyScale = max(0.5, _BodyCenterWS.w);
                        float3 silOut = currNormWS - viewDir * dot(currNormWS, viewDir);
                        float silLen = length(silOut);
                        silOut = silLen > 1e-4 ? (silOut / silLen) : wakeDir;
                        arcWS += silOut * (0.032 * bodyScale * camRim * smoothstep(0.0, 0.16, totalT) * (1.0 - smoothstep(0.40, 1.25, totalT)));

                        float3 wakeCenterAtT = _BodyCenterWS.xyz + wakeVec * min(totalT, 1.35);
                        float3 toArc = arcWS - wakeCenterAtT;
                        float3 transverse = toArc - wakeDir * dot(toArc, wakeDir);
                        float pinch = taperPinch * pow(saturate(totalT / 1.35), 1.25) * lerp(0.60, 1.40, 1.0 - sharpSpike);
                        arcWS -= transverse * saturate(pinch);

                        finalWS = arcWS;
                        alongDist = length(finalWS - currWS);
                    }
                }

                OUT.positionCS = TransformWorldToHClip(finalWS);
                OUT.uv = IN.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                OUT.normalWS = currNormWS;
                OUT.smearData = float4(totalT, spikeRidge, dot(finalWS, _ScreenPerpWS.xyz), camRim);
                OUT.detailData = float4(alongDist, macroVar, maxVertexT, 0.0);
                return OUT;
            }

            // Evaluates one jagged, razor-tapered, unevenly-spaced spiky streak-line layer.
            // Returns float3(signedEdge, spineMask, streakReach01).
            float3 EvaluateSpikyStreakLayer(
                float acrossCoord, float prog, float alongDist,
                float density, float widthScale, float spikeBias,
                float breakup, float vel01, float seed, float dropRate)
            {
                float laneF = acrossCoord * density + seed * 3.17;
                float laneId = floor(laneF);
                float3 rnd = KnockbackSmearHash13(laneId + seed * 19.3);

                // Drop lanes aggressively so wide clean gaps separate the razor spikes (ZERO solid afterimage!)
                float alive = step(dropRate, rnd.z);

                // Sawtooth directional wiggle along the spike flanks so streaks look hand-inked & vicious
                float flankJagged = (KnockbackSmearNoise2D(float2(laneId * 2.3 + seed, alongDist * 3.4 - seed * 1.7)) - 0.5) * 0.34;
                float laneCenter = (rnd.x - 0.5) * 0.48 + flankJagged * (0.25 + 0.75 * prog);
                float laneDist = abs((frac(laneF) - 0.5 - laneCenter) * 2.0);

                // Wildly staggered spike lengths: some needles stab way out past 1.0, neighbors end sharp & short!
                float maxReach = lerp(0.22, 1.05, pow(rnd.y, 0.78) * lerp(0.55, 1.20, spikeBias));
                float localProg = saturate(prog / max(0.08, maxReach));
                float inLength = step(prog, maxReach);

                // Razor-spiky concave needle taper: jagged triangular root pinching rapidly to a needle point!
                float toothBite = KnockbackSmearNoise2D(float2(laneId * 5.7 - seed, prog * 14.0 + seed * 2.9));
                float baseHalfW = lerp(0.24, 0.72, rnd.x) * widthScale;
                float spikeHalfW = baseHalfW * pow(saturate(1.0 - localProg), 1.92) * lerp(0.68, 1.28, toothBite);

                // Sharp jagged fragmentation near needle tips & as Boss decelerates
                float tipChop = KnockbackSmearNoise2D(float2(laneId * 7.1 + seed * 2.1, alongDist * 4.8 + seed));
                float chopThresh = smoothstep(0.32, 0.98, localProg) * breakup * lerp(1.08, 0.68, vel01);
                float chopAlive = step(chopThresh, tipChop);

                float signedEdge = (spikeHalfW - laneDist) * alive * inLength * chopAlive - (1.0 - alive * inLength * chopAlive);
                float spine = 1.0 - smoothstep(0.0, max(spikeHalfW * 0.45, 0.01), laneDist);
                return float3(signedEdge, spine * alive * inLength * chopAlive, localProg);
            }

            half4 FragSkinned(SkinnedVaryings IN) : SV_Target
            {
                float totalT = IN.smearData.x;
                float spikeRidge = IN.smearData.y;
                float acrossWS = IN.smearData.z;
                float camRim = IN.smearData.w;
                float alongDist = IN.detailData.x;
                float macroVar = IN.detailData.y;

                // Keep real opaque Boss completely crisp & untouched
                clip(totalT - 0.035);

                float vel01 = saturate(_KnockbackParamsA.w);
                float irregularity = saturate(_KnockbackParamsB.x);
                float breakup = saturate(_KnockbackParamsB.y);
                float inkMix = saturate(_KnockbackParamsB.z);
                float peakOpacity = saturate(_KnockbackParamsB.w);
                float steppedSeed = _KnockbackParamsC.x;
                float sheenStr = saturate(_KnockbackParamsC.z);
                float bodyScale = max(0.5, _BodyCenterWS.w);

                // Normalized progress from silhouette root (0) to far spiky tips (1)
                float prog = saturate((totalT - 0.035) / 1.18);

                // Warp across coordinate organically with macroVar so streaks have irregular widths & spacing (no barcode!)
                float invScaleSqrt = 1.0 / sqrt(bodyScale);
                float warpedAcross = acrossWS + (macroVar - 0.5) * (0.28 * bodyScale * irregularity);

                // Layer A: Bold varying-width hero spiky streaks (deep open gaps between spikes!)
                float3 hero = EvaluateSpikyStreakLayer(
                    warpedAcross, prog, alongDist,
                    5.2 * invScaleSqrt, 0.92, spikeRidge,
                    breakup, vel01, steppedSeed, 0.34);

                // Layer B: High-speed razor-thin secondary spiky needles piercing between & beyond hero spikes!
                float3 needle = EvaluateSpikyStreakLayer(
                    warpedAcross + 0.13 * bodyScale, prog, alongDist,
                    12.8 * invScaleSqrt, 0.64, saturate(spikeRidge * 0.8 + camRim * 0.35),
                    breakup * 0.92, vel01, steppedSeed + 11.7, 0.44);

                // Layer C: Short ferocious charcoal root teeth right along the Boss's silhouette rim (prog < 0.34)
                float3 rootTeeth = EvaluateSpikyStreakLayer(
                    acrossWS, prog * 2.6, alongDist,
                    18.5 * invScaleSqrt, 0.72, camRim,
                    0.45, vel01, steppedSeed + 27.3, 0.38);
                rootTeeth.x *= step(prog, 0.38);

                // Combine strictly via MAX (NEVER average!) so 60-75% crisp empty air separates every razor spike!
                float bestEdge = max(hero.x, max(needle.x, rootTeeth.x));
                clip(bestEdge);

                float bestSpine = hero.x >= needle.x ? hero.y : needle.y;
                float activeLocalProg = hero.x >= needle.x ? hero.z : needle.z;
                float isRootTooth = step(max(hero.x, needle.x), rootTeeth.x);

                // Crisp razor graphic cutout + tight hand-inked charcoal edge hugging every spike blade!
                float graphicMask = smoothstep(0.0, 0.055, bestEdge);
                float inkEdge = 1.0 - smoothstep(0.02, 0.16, bestEdge);

                // Inherit Boss's real surface color + matched 2-tone cel lighting so spikes belong 100% to the Boss
                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 rawAlbedo = texSample.rgb * _BaseColor.rgb;
                half3 litChar = KnockbackEvaluateMatchedCharColor(rawAlbedo, (half3)SafeNormalize(IN.normalWS));

                // Dark pigment-matched charcoal ink border + bold Boss color spine + velocity ridge sheen!
                half3 charInk = lerp(litChar * 0.15h, _SketchInkColor.rgb * (0.35h + litChar * 0.85h), (half)inkMix);
                half3 spikeCol = lerp(charInk, litChar * 1.08h, (half)saturate(bestSpine * 0.92 + (1.0 - inkEdge) * 0.75));

                // Hot kinetic ridge sheen slicing down the razor centerline during initial high-speed launch
                half ridgeSheen = (half)(bestSpine * smoothstep(0.05, 0.45, prog) * (1.0 - activeLocalProg * 0.45) * vel01 * sheenStr);
                spikeCol = lerp(spikeCol, saturate(litChar * 1.20h + _SheenColor.rgb * 0.82h), ridgeSheen);

                // Root teeth lean heavily into sketchy charcoal ink so the tear-off silhouette pops fiercely!
                spikeCol = lerp(spikeCol, charInk, (half)(isRootTooth * 0.72));

                float rootEntry = smoothstep(0.0, 0.035, prog);
                float tipFade = 1.0 - smoothstep(0.72, 1.0, activeLocalProg) * 0.50;
                float velFade = smoothstep(0.05, 0.36, vel01);
                float alpha = saturate(peakOpacity * graphicMask * rootEntry * tipFade * lerp(0.30, 1.0, velFade));
                clip(alpha - 0.04);

                return half4(spikeCol, (half)alpha);
            }
            ENDHLSL
        }
    }
}
