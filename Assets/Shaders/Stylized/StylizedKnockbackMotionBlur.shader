Shader "Stylized/Knockback Motion Blur"
{
    Properties
    {
        [HideInInspector] _SmearCurrBoneTex("Smear Curr Bone Tex", 2D) = "black" {}
        _MotionBlurParamsA("BlurWorldSpan / Intensity / BodyMix / WakeExtrudeMul", Vector) = (1.35, 0.90, 0.78, 0.90)
        _MotionBlurParamsB("DepthTolMeters / Vel01 / JitterSeed / TailOpacity", Vector) = (1.10, 1.0, 1.0, 0.85)
        _CameraViewDirWS("Camera View Dir WS", Vector) = (0, 0, -1, 0)
        _KnockbackDirWS("Knockback Travel Dir WS + Scale", Vector) = (0, 0, -1, 1.0)
        _BodyCenterWS("Body Center WS + RootY", Vector) = (0, 1.5, 0, 0.0)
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

        // Single-pass GPU-skinned directional motion blur for the Boss during knockback.
        // Draws right before Stylized/Knockback Spiky Smear (Transparent+5):
        // - Strictly ONE-SIDED toward where the knockback came from (-_KnockbackDirWS),
        //   keeping the Boss's leading edge crisp while streaking cel-shaded armor, rims,
        //   and outlines smoothly back toward the punch impact origin.
        // - Extrudes the trailing blur skirt purely in the camera view plane (wakePerp) so it
        //   matches the foreshortened blur span 1:1 in all 360 camera angles and never pokes
        //   forward toward the camera into Niko.
        // - Hardware Stencil (URP user bit 3 = 8) guarantees each Boss/wake screen pixel is
        //   shaded at most ONCE (zero overdraw blotches across overlapping limbs/backfaces).
        // - Ortho + Perspective depth-guarded sampling prevents floor, sky, or foreground
        //   Niko pixels from ever bleeding into the Boss's directional blur.
        Pass
        {
            Name "KnockbackDirectionalMotionBlur"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Cull Off

            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 8
                Comp NotEqual
                Pass Replace
                Fail Keep
                ZFail Keep
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertBlur
            #pragma fragment FragBlur

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "ShaderLibrary/StylizedKnockbackSmearCommon.hlsl"

            TEXTURE2D(_SmearCurrBoneTex);
            SAMPLER(sampler_SmearCurrBoneTex);

            float _KnockbackBoneWeights[KB_SMEAR_MAX_BONES];

            CBUFFER_START(UnityPerMaterial)
                float4 _MotionBlurParamsA;
                float4 _MotionBlurParamsB;
                float4 _CameraViewDirWS;
                float4 _KnockbackDirWS;
                float4 _BodyCenterWS;
            CBUFFER_END

            float KnockbackBlurGetBoneWeight(float idxFloat)
            {
                int b = (int)(idxFloat + 0.5);
                float w = 0.0;
                if (b >= 0 && b < KB_SMEAR_MAX_BONES)
                {
                    w = _KnockbackBoneWeights[b];
                }
                return w;
            }

            // Projects a world position into the exact UV space of URP's GetNormalizedScreenSpaceUV
            // (matches SampleSceneColor / SampleSceneDepth across DX12, Vulkan, Metal, OpenGL, Ortho & Perspective).
            float2 KnockbackWorldToSceneUV(float3 posWS)
            {
                float4 posCS = TransformWorldToHClip(posWS);
                float invW = rcp(max(abs(posCS.w), 1e-5));
                float2 ndc = posCS.xy * invW;
            #if UNITY_UV_STARTS_AT_TOP
                float2 uv = float2(ndc.x * 0.5 + 0.5, -ndc.y * 0.5 + 0.5);
            #else
                float2 uv = ndc * 0.5 + 0.5;
            #endif
                TransformNormalizedScreenUV(uv);
                return uv;
            }

            float KnockbackWorldToEyeDepth(float3 posWS)
            {
                float3 posVS = TransformWorldToView(posWS);
                return -posVS.z;
            }

            float KnockbackGetLinearEyeDepth(float rawDepth)
            {
                if (unity_OrthoParams.w > 0.5)
                {
                #if defined(UNITY_REVERSED_Z)
                    rawDepth = 1.0 - rawDepth;
                #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                }
                return LinearEyeDepth(rawDepth, _ZBufferParams);
            }

            // Interleaved Gradient Noise (Jorge Jimenez) turns 10 bilinear taps into silky smooth directional motion blur
            float KnockbackBlurIGN(float2 pixelPos, float seed)
            {
                float2 p = pixelPos + float2(seed * 17.3, seed * 31.7);
                return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
            }

            struct BlurAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
            };

            struct BlurVaryings
            {
                float4 positionCS : SV_POSITION;
                float4 blurScreenVec : TEXCOORD0; // xy = blurDeltaUV (+knockbackDir), z = blurEyeDepthDelta, w = currEyeDepth
                float4 blurMeta : TEXCOORD1;      // x = extrude01, y = vertexWeight, z = height01, w = extrudeFrac
            };

            BlurVaryings VertBlur(BlurAttributes IN)
            {
                BlurVaryings OUT = (BlurVaryings)0;

                float4 restPos4 = float4(IN.smearRestPos.xyz, 1.0);
                float3 currWS = KnockbackSkinPoint(TEXTURE2D_ARGS(_SmearCurrBoneTex, sampler_SmearCurrBoneTex), restPos4, IN.smearBoneIdx, IN.smearBoneW);
                float3 currNormWS = KnockbackSkinNormal(TEXTURE2D_ARGS(_SmearCurrBoneTex, sampler_SmearCurrBoneTex), IN.normalOS, IN.smearBoneIdx, IN.smearBoneW);

                float blurWorldSpan = max(0.0, _MotionBlurParamsA.x);
                float wakeExtrudeMul = saturate(_MotionBlurParamsA.w);
                float bodyScale = max(0.5, _KnockbackDirWS.w);
                float rootY = _BodyCenterWS.w;

                float regionW = saturate(
                    KnockbackBlurGetBoneWeight(IN.smearBoneIdx.x) * IN.smearBoneW.x +
                    KnockbackBlurGetBoneWeight(IN.smearBoneIdx.y) * IN.smearBoneW.y +
                    KnockbackBlurGetBoneWeight(IN.smearBoneIdx.z) * IN.smearBoneW.z +
                    KnockbackBlurGetBoneWeight(IN.smearBoneIdx.w) * IN.smearBoneW.w
                );
                // Keep lower limbs subtly blurred for body cohesion while boots stay clean over ground gouges
                float height01 = saturate((currWS.y - rootY) / max(0.4, 2.55 * bodyScale));
                float vertexWeight = lerp(0.32, 1.0, regionW) * smoothstep(0.03, 0.24, height01);

                float3 kbDir = SafeNormalize(_KnockbackDirWS.xyz);
                float3 wakeDir = -kbDir;
                float3 viewDir = SafeNormalize(_CameraViewDirWS.xyz);

                // Project wake direction onto camera image plane so trailing skirt matches exact screen-space
                // foreshortening in all 360 angles and stays at the Boss's depth plane (never pokes into Niko).
                float3 wakePerp = wakeDir - viewDir * dot(wakeDir, viewDir);
                float wakePerpLen = length(wakePerp);
                float3 wakePerpDir = wakePerpLen > 1e-4 ? (wakePerp / wakePerpLen) : wakeDir;

                float alignWake = dot(currNormWS, wakePerpDir);
                float extrudeFactor = smoothstep(-0.04, 0.34, alignWake);
                float extrudeFrac = wakeExtrudeMul * extrudeFactor * vertexWeight;

                // Extrude strictly along wakePerp (whose magnitude already carries exact foreshortening)
                float3 finalWS = currWS + wakePerp * (blurWorldSpan * extrudeFrac);

                // Project +knockbackDir blur span into exact URP scene-color UV space:
                // Gathering along +knockbackDir smears every Boss feature backward along -knockbackDir
                // (toward where the knockback came from)!
                float2 uvStart = KnockbackWorldToSceneUV(currWS);
                float2 uvEnd = KnockbackWorldToSceneUV(currWS + kbDir * blurWorldSpan);
                float2 blurDeltaUV = uvEnd - uvStart;

                float currEyeDepth = KnockbackWorldToEyeDepth(currWS);
                float endEyeDepth = KnockbackWorldToEyeDepth(currWS + kbDir * blurWorldSpan);
                float blurEyeDepthDelta = endEyeDepth - currEyeDepth;

                // Cap max screen-space blur span cleanly and keep eye-depth delta scaled in lockstep
                float deltaLen = length(blurDeltaUV);
                const float maxScreenSpanUV = 0.14;
                if (deltaLen > maxScreenSpanUV)
                {
                    float clampScale = maxScreenSpanUV / deltaLen;
                    blurDeltaUV *= clampScale;
                    blurEyeDepthDelta *= clampScale;
                }

                OUT.positionCS = TransformWorldToHClip(finalWS);
                OUT.blurScreenVec = float4(blurDeltaUV.x, blurDeltaUV.y, blurEyeDepthDelta, currEyeDepth);
                OUT.blurMeta = float4(extrudeFactor, vertexWeight, height01, extrudeFrac);
                return OUT;
            }

            half4 FragBlur(BlurVaryings IN) : SV_Target
            {
                float blurIntensity = saturate(_MotionBlurParamsA.y);
                float bodyBlurMix = saturate(_MotionBlurParamsA.z);
                float depthTolBase = max(0.35, _MotionBlurParamsB.x);
                float vel01 = saturate(_MotionBlurParamsB.y);
                float jitterSeed = _MotionBlurParamsB.z;
                float tailOpacity = saturate(_MotionBlurParamsB.w);

                float2 blurDeltaUV = IN.blurScreenVec.xy;
                float blurEyeDepthDelta = IN.blurScreenVec.z;
                float currEyeDepth = IN.blurScreenVec.w;
                float extrude01 = saturate(IN.blurMeta.x);
                float vertexWeight = saturate(IN.blurMeta.y);
                float height01 = saturate(IN.blurMeta.z);
                float extrudeFrac = saturate(IN.blurMeta.w);

                float spanLenUV = length(blurDeltaUV);
                if (blurIntensity <= 0.005 || spanLenUV <= 0.0006 || vertexWeight <= 0.01)
                {
                    clip(-1.0);
                }

                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float centerSceneDepth = KnockbackGetLinearEyeDepth(SampleSceneDepth(clamp(screenUV, 0.001, 0.999)));

                // Depth tolerance envelopes around the Boss's eye depth:
                // - Rejects Niko / foreground objects closer than the Boss (frontTol)
                // - Rejects ground/floor/sky farther behind the Boss (backTol tightens slightly near boots)
                float frontTol = depthTolBase * 0.80;
                float backTol = depthTolBase * lerp(0.68, 1.24, smoothstep(0.08, 0.42, height01));

                // Determine whether this screen pixel lies on the opaque Boss body or on the trailing blur wake
                float centerDiff = centerSceneDepth - currEyeDepth;
                float onBodyMask = smoothstep(-frontTol, -frontTol * 0.35, centerDiff) *
                                   (1.0 - smoothstep(backTol * 0.48, backTol * 0.92, centerDiff));

                // Per-pixel interleaved gradient noise jitters taps along the streak axis for silky grainless blur
                float jitter = KnockbackBlurIGN(IN.positionCS.xy, jitterSeed);

                const int TAP_COUNT = 10;
                float3 accumColor = float3(0.0, 0.0, 0.0);
                float bossWeightSum = 0.0;
                float totalKernelWeight = 0.0;

                UNITY_UNROLL
                for (int i = 0; i < TAP_COUNT; i++)
                {
                    float f = ((float)i + jitter) / (float)TAP_COUNT;
                    float2 tapUV = clamp(screenUV + blurDeltaUV * f, float2(0.001, 0.001), float2(0.999, 0.999));

                    float tapEyeDepth = KnockbackGetLinearEyeDepth(SampleSceneDepth(tapUV));
                    float bodyShift = max(0.0, f - extrudeFrac * (1.0 - onBodyMask));
                    float expectedTapDepth = currEyeDepth + blurEyeDepthDelta * bodyShift;
                    float depthDiff = tapEyeDepth - expectedTapDepth;

                    // Depth-guard each tap so only actual Boss pixels participate in the directional blur
                    float inFrontOk = smoothstep(-frontTol * 1.25, -frontTol * 0.55, depthDiff);
                    float inBackOk = 1.0 - smoothstep(backTol * 0.68, backTol * 1.18, depthDiff);
                    float tapAccept = inFrontOk * inBackOk;

                    // Exponential velocity-weighted shutter kernel (strong anchor near live Boss, tapering cleanly)
                    float kernelW = exp(-1.35 * f);
                    totalKernelWeight += kernelW;

                    if (tapAccept > 0.001)
                    {
                        float3 tapCol = SampleSceneColor(tapUV);
                        float w = kernelW * tapAccept;
                        accumColor += tapCol * w;
                        bossWeightSum += w;
                    }
                }

                clip(bossWeightSum - 0.015);

                float3 blurredBossCol = accumColor / max(bossWeightSum, 1e-4);
                float bossCoverage = saturate(bossWeightSum / max(totalKernelWeight, 1e-4));

                // On-body directional blur: smears the Boss's own rendered cel-lighting & outlines backward
                // while preserving crisp leading-edge silhouette readability.
                float bodyAlpha = bodyBlurMix * blurIntensity * lerp(0.55, 1.0, vertexWeight);

                // Trailing wake directional blur: soft shutter-coverage fade extending toward where the
                // knockback came from (-_KnockbackDirWS), tapering smoothly into empty air.
                float wakeSoftFade = 1.0 - smoothstep(0.68, 1.0, extrude01) * 0.55;
                float wakeAlpha = pow(bossCoverage, 0.88) * tailOpacity * blurIntensity * wakeSoftFade * smoothstep(0.04, 0.28, height01);

                float finalAlpha = lerp(wakeAlpha, bodyAlpha, onBodyMask);
                // Preserve crisp cel readability while giving high-velocity directional wake a subtle kinetic lift
                float3 finalCol = blurredBossCol * lerp(0.96, 1.03, vel01 * (1.0 - onBodyMask * 0.5));

                clip(finalAlpha - 0.015);
                return half4((half3)finalCol, (half)saturate(finalAlpha));
            }
            ENDHLSL
        }
    }
}
