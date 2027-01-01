Shader "Stylized/Radial Smoke Ring"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Channel-Packed Smoke/Wind Strip (R=Erosion, G=Cel, B=Breakup, A=Mask)", 2D) = "white" {}

        [Header(Crisp Pure Anime White 2 Tone Cel Palette)]
        _HighlightColor("Sunlit Crest Highlight (Pure White)", Color) = (1.00, 1.00, 0.99, 1.0)
        _ShadowColor("Neutral Bright Chalk-White Shadow", Color) = (0.94, 0.94, 0.93, 1.0)
        _OutlineColor("Hairline Neutral Silver-Graphite Rim", Color) = (0.50, 0.50, 0.50, 1.0)
        _WhiteBoost("Crisp White Brightness (Below 1.24 Bloom)", Range(1.0, 1.22)) = 1.22
        _OutlineWidth("Hairline Rim Band Width", Range(0.0, 0.14)) = 0.024
        _OutlineStrength("Hairline Rim Contrast", Range(0.0, 1.0)) = 0.34
        _Opacity("Master Opacity", Range(0.0, 1.0)) = 0.64
        _EdgeSoftness("Cel Erosion Edge Softness", Range(0.005, 0.20)) = 0.068

        [Header(Vertex Curl Wobble and UV Roll)]
        _CurlAmount("Outward Crest Curl Distance (m)", Range(0.0, 1.0)) = 0.24
        _VScrollAmount("Downward V Roll Over Lifetime", Range(0.0, 0.35)) = 0.22
        _USwirlAmount("Subtle Horizontal Wind Twist (U)", Range(-0.5, 0.5)) = 0.10
        _BaseFadeEnd("Leading Shock-Lip Soft Feather (V=0)", Range(0.0, 0.35)) = 0.15
        _TopGuardStart("Unscrolled V Top-Rim Soft Fade Start", Range(0.70, 0.95)) = 0.82

        [Header(3D Bowl Depth and Orthographic Safe URP Floor Fade)]
        _DepthFadeDistance("URP Floor/Wall Depth Fade (m)", Range(0.0, 0.60)) = 0.06
        _BackFaceAlphaMul("Back-Face Bowl Alpha Multiplier", Range(0.35, 1.0)) = 0.92
        _BackFaceShadowShift("Back-Face Neutral Shadow Shift", Range(0.0, 0.65)) = 0.06

        [Header(Material Inspector and MPB Runtime Controls)]
        _UseMpbOverride("Force MPB Controls (0=Shuriken Custom1, 1=MPB)", Range(0.0, 1.0)) = 0.0
        _PreviewErosion("Preview / MPB Erosion (when Custom1=0)", Range(0.0, 1.0)) = 0.04
        _PreviewCurl("Preview / MPB Curl/Roll (when Custom1=0)", Range(0.0, 1.0)) = 0.35
        _PreviewWobble("Preview / MPB Radial Wobble Amp (m)", Range(0.0, 0.45)) = 0.14
        _PreviewPhase("Preview / MPB Random Phase", Float) = 0.0
        _AlphaMul("Runtime MPB Alpha Multiplier", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+25"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardRadialSmokeRing"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _HighlightColor;
                float4 _ShadowColor;
                float4 _OutlineColor;
                float _WhiteBoost;
                float _OutlineWidth;
                float _OutlineStrength;
                float _Opacity;
                float _EdgeSoftness;
                float _CurlAmount;
                float _VScrollAmount;
                float _USwirlAmount;
                float _BaseFadeEnd;
                float _TopGuardStart;
                float _DepthFadeDistance;
                float _BackFaceAlphaMul;
                float _BackFaceShadowShift;
                float _UseMpbOverride;
                float _PreviewErosion;
                float _PreviewCurl;
                float _PreviewWobble;
                float _PreviewPhase;
                float _AlphaMul;
            CBUFFER_END

            // Exact match for Unity Shuriken Custom Vertex Streams (UV2 fills TEXCOORD0.zw so Custom1 never splits!):
            //   Position (POSITION) | Normal (NORMAL) | Color (COLOR) | UV (TEXCOORD0.xy) | UV2 (TEXCOORD0.zw) | Custom1.xyzw (TEXCOORD1.xyzw)
            //   Custom1.x = Cel Erosion (0 -> 1)
            //   Custom1.y = Outward Crest Curl & V Roll (0 -> 1)
            //   Custom1.z = Radial Wobble Amplitude (m)
            //   Custom1.w = Per-Instance Random Phase (0 .. 6.2831853)
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 uv0 : TEXCOORD0;
                float4 custom1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 customData : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float eyeDepth : TEXCOORD3;
            };

            float SampleEyeDepthOrthoSafe(float2 screenUV)
            {
                float rawDepth = SampleSceneDepth(screenUV);
                // Orthographic-safe URP depth linearization with explicit UNITY_REVERSED_Z guard
            #if defined(UNITY_REVERSED_Z)
                float orthoZ = lerp(_ProjectionParams.z, _ProjectionParams.y, rawDepth);
            #else
                float orthoZ = lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
            #endif
                float perspZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                return lerp(perspZ, orthoZ, unity_OrthoParams.w);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;

                // Allow erosion > 1.0 (up to 1.20) so every last torn filament erodes completely to 0 before despawn!
                float customXyzSum = abs(input.custom1.x) + abs(input.custom1.y) + abs(input.custom1.z);
                float hasCustom = (1.0 - step(0.5, _UseMpbOverride)) * step(0.0001, customXyzSum);
                float erosion = clamp(lerp(_PreviewErosion, input.custom1.x, hasCustom), 0.0, 1.20);
                float curlProgress = lerp(_PreviewCurl, saturate(input.custom1.y), hasCustom);
                float wobbleAmp = lerp(_PreviewWobble, max(0.0, input.custom1.z), hasCustom);
                float phase = lerp(_PreviewPhase, input.custom1.w, hasCustom);

                float2 baseUV = input.uv0.xy;
                float vUnscrolled = saturate(baseUV.y);
                float theta = baseUV.x * 6.2831853;

                // Asymmetric multi-sine radial wobble anchored strictly at base (V = 0)
                float radialWobble = (0.65 * sin(3.0 * theta + phase) + 0.35 * sin(5.0 * theta - 1.7 * phase))
                                   * wobbleAmp * vUnscrolled;

                // Outward crest curl weighted toward the upper wave lip (V^1.5)
                float radialCurl = _CurlAmount * pow(max(0.0001, vUnscrolled), 1.5) * curlProgress;

                float3 radialDir = input.normalOS;
                float radialLen = length(radialDir);
                radialDir = radialLen > 1e-4 ? (radialDir / radialLen) : float3(0.0, 0.0, 0.0);

                float3 posOS = input.positionOS.xyz + radialDir * (radialWobble + radialCurl);
                float3 posWS = TransformObjectToWorld(posOS);
                float3 posVS = TransformWorldToView(posWS);

                output.positionCS = TransformWorldToHClip(posWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                // When driven via Graphics.DrawMesh MPB (_UseMpbOverride >= 0.5) on a mesh without COLOR stream,
                // D3D12 IA defaults unbound COLOR to (0,0,0,1); force white so punch waves never turn black.
                half mpbMode = (half)step(0.5, _UseMpbOverride);
                output.color = lerp(input.color, half4(1.0, 1.0, 1.0, 1.0), mpbMode);
                output.uv = baseUV;
                output.customData = float4(erosion, curlProgress, wobbleAmp, phase);
                // Positive eye-space depth matching both orthographic (_ProjectionParams.y..z) and perspective LinearEyeDepth
                output.eyeDepth = -posVS.z;
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                // Smooth particle alpha from Shuriken Color over Lifetime (never thresholded or step-clamped)
                float vAlpha = saturate((float)input.color.a);
                if (vAlpha <= 0.0005 || _Opacity <= 0.0005)
                {
                    discard;
                }

                // Do NOT saturate erosion to 1.0: sweeping up to ~1.08 guarantees 100% of wisps dissolve to 0 before death
                float erosion = clamp(input.customData.x, 0.0, 1.20);
                float curlProgress = saturate(input.customData.y);
                float vUnscrolled = saturate(input.uv.y);

                // Leading shock-lip feather (V=0) + trailing top-rim guard (V=1) eliminate hard funnel band edges
                float baseEdgeFeather = _BaseFadeEnd > 0.001 ? smoothstep(0.0, _BaseFadeEnd, vUnscrolled) : 1.0;
                float topEdgeGuard = smoothstep(1.0, min(0.98, _TopGuardStart), vUnscrolled);
                if (baseEdgeFeather * topEdgeGuard <= 0.001)
                {
                    discard;
                }

                // Downward V roll sweeps air filaments cleanly from the narrow leading lip (V=0) toward the trailing skirt (V=1)
                float2 sampleUV = float2(
                    frac(input.uv.x + _USwirlAmount * curlProgress),
                    saturate(vUnscrolled - _VScrollAmount * curlProgress));

                float4 strip = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUV);

                // Tight sheared-air silhouette mask trims heavy haze into crisp anime wind ribbons
                float celMaskA = smoothstep(0.14, 0.54, strip.a);
                if (celMaskA <= 0.002)
                {
                    discard;
                }

                // Smoothly tearing cel erosion: R (filament core) + B (wispy detached breakup)
                float combinedMask = strip.r * 0.72 + strip.b * 0.28;
                float soft = max(0.010, _EdgeSoftness);
                float eroAlpha = smoothstep(erosion - soft * 0.35, erosion + soft * 0.65, combinedMask);

                // Orthographic & perspective safe URP depth fade for clean floor contact
                float depthFade = 1.0;
                if (_DepthFadeDistance > 0.001)
                {
                    float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                    float sceneEyeDepth = SampleEyeDepthOrthoSafe(screenUV);
                    float depthDiff = sceneEyeDepth - input.eyeDepth;
                    depthFade = saturate(depthDiff / _DepthFadeDistance);
                }

                // 2-tone pure anime white cel shading driven by G channel (sunlit pure white crests + airy chalk underside)
                half celFactor = (half)smoothstep(0.18, 0.70, saturate(strip.g));
                half3 celRgb = lerp(_ShadowColor.rgb, _HighlightColor.rgb, celFactor);

                // Delicate neutral silver-graphite hairline rim along the active cel erosion step (zero dark blue cast)
                float rimW = max(0.005, _OutlineWidth);
                float rimBand = smoothstep(erosion - rimW * 0.35, erosion + rimW * 0.45, combinedMask)
                              * (1.0 - smoothstep(erosion + rimW * 0.45, erosion + rimW * 1.55, combinedMask));
                float rimWeight = saturate(rimBand * _OutlineStrength * celMaskA);
                celRgb = lerp(celRgb, _OutlineColor.rgb, (half)rimWeight);

                // SV_IsFrontFace back-face bowl depth separation (near exterior crisp white, far interior gently airier)
                bool isFront = IS_FRONT_VFACE(frontFace, true, false);
                float faceAlphaMul = isFront ? 1.0 : _BackFaceAlphaMul;
                if (!isFront)
                {
                    celRgb = lerp(celRgb, _ShadowColor.rgb, (half)_BackFaceShadowShift);
                }

                // Crisp luminous anime white (below 1.24 bloom) multiplied smoothly by BOTH eroAlpha and input.color.a!
                half whiteBoost = (half)clamp(_WhiteBoost, 1.0, 1.22);
                half3 finalRgb = min(celRgb * input.color.rgb * whiteBoost, (half3)1.22);
                float finalAlpha = saturate(eroAlpha * celMaskA * baseEdgeFeather * topEdgeGuard * depthFade * _Opacity * _AlphaMul * faceAlphaMul);
                finalAlpha *= vAlpha;

                if (finalAlpha <= 0.0005)
                {
                    discard;
                }
                return half4(finalRgb, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
