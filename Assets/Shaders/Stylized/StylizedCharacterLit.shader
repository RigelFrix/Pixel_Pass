Shader "Stylized/Character Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clipping", Float) = 0.0
        [Toggle(_RECEIVE_SHADOWS_OFF)] _ReceiveShadowsOff("Disable Shadow Receiving", Float) = 0.0

        [Header(Genshin Cel Shading)]
        _CelThresholdLow("Cel Threshold Low", Range(0.0, 1.5)) = 0.32
        _CelThresholdHigh("Cel Threshold High", Range(0.0, 1.5)) = 0.48
        _CharAmbientColor("Shadow Ambient Floor", Color) = (0.472, 0.494, 0.591, 1.0)
        _ShadowBiasColor("Cool Shadow Bias", Color) = (0.248, 0.294, 0.424, 1.0)
        _CharKeyColor("Warm Key Lift Color", Color) = (0.526, 0.505, 0.472, 1.0)
        _CharKeyDir("Warm Key Direction (View Space)", Vector) = (-0.42, 0.55, 0.72, 0.0)
        _DirectDiffuseFill("Direct Light Fill", Range(0.0, 1.0)) = 0.18
        _AmbientSHStrength("Scene Ambient SH Blend", Range(0.0, 1.0)) = 0.0

        [Header(Subsurface Terminator)]
        _SssCenter("SSS Band Center", Range(0.0, 1.2)) = 0.40
        _SssWidth("SSS Band Width", Range(0.02, 0.5)) = 0.13
        _SssColor("Body SSS Tint", Color) = (0.461, 0.314, 0.191, 1.0)
        _FaceSssColor("Face SSS Tint", Color) = (0.583, 0.397, 0.248, 1.0)
        [Toggle] _IsFace("Face Material Mode", Float) = 0.0
        _FaceLightBoost("Face Shadow Lift", Range(0.0, 0.5)) = 0.14

        [Header(Stepped Rim and Hair Angel Ring)]
        _RimColor("Rim Color", Color) = (1.0, 0.973, 0.926, 1.0)
        _RimLow("Rim Threshold Low", Range(0.0, 1.0)) = 0.58
        _RimHigh("Rim Threshold High", Range(0.0, 1.0)) = 0.78
        _RimStrength("Rim Strength", Range(0.0, 1.5)) = 0.18
        [Toggle] _IsHair("Hair Material Mode", Float) = 0.0
        _HairSheenColor("Hair Angel Ring Color", Color) = (0.977, 0.986, 1.0, 1.0)
        _HairSheenStrength("Hair Angel Ring Strength", Range(0.0, 1.0)) = 0.22
        _HairInkColor("Hair Crease & Depth Tint", Color) = (0.32, 0.37, 0.55, 1.0)
        _HairCreaseStrength("Hair Strand Crease Ink", Range(0.0, 1.0)) = 0.0
        _HairCreaseThreshold("Hair Crease Sensitivity", Range(0.05, 1.0)) = 0.26
        _HairBackfaceDarken("Hair Inner Lock Depth", Range(0.0, 1.0)) = 0.0
        _HairTipGradient("Hair Underside Cool Depth", Range(0.0, 1.0)) = 0.0

        [Header(Albedo Tinted Outline)]
        [Toggle] _OutlineEnabled("Enable Outline", Float) = 1.0
        _OutlineWidthPx("Outline Width (CSS px)", Range(0.0, 4.0)) = 0.85
        _OutlineDarken("Outline Darkness Multiplier", Range(0.2, 2.0)) = 1.0
        _OutlineZBias("Outline Depth Bias", Range(0.0, 0.01)) = 0.0
        [Toggle] _UseOutlineVertexColorAlpha("Mask Outline by Vertex Alpha", Float) = 0.0

        [Header(Surface and World)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull Mode", Float) = 2.0
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.80
        [Toggle(_EMISSION)] _UseEmission("Enable Emission", Float) = 0.0
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 0)
        _EmissionMap("Emission Map", 2D) = "white" {}

        [Header(RigelFrix Skinned Arm Smear)]
        _SmearStretch("Smear Stretch", Float) = 0.0
        _SmearNoiseScale("Smear Noise Scale", Float) = 13.0
        _SmearNoisePower("Smear Noise Power", Float) = 2.35
        _SmearSheenColor("Smear Ridge Sheen Color", Color) = (0.28, 0.09, 0.02, 1.0)
        [HideInInspector] _SmearMidBoneTex("Smear Mid Bone Tex", 2D) = "black" {}
        [HideInInspector] _SmearLagBoneTex("Smear Lag Bone Tex", 2D) = "black" {}

        [HideInInspector] _MangaDeformPivotWS("Manga Deform Pivot WS", Vector) = (0, 1, 0, 2.1)
        [HideInInspector] _MangaDeformDirWS("Manga Deform Dir WS", Vector) = (0, 0, 1, 0)
        [HideInInspector] _MangaDeformParams("Manga Deform Params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MangaSmearParams("Manga Smear Params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MangaAccentColor("Manga Accent Color", Color) = (0.24, 0.78, 1.0, 0.45)

        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _Blend("__blend", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _MainTex("Base Map", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }

        // ------------------------------------------------------------------
        // Pass 1: Genshin-style Character Cel Lighting + RigelFrix Skinned Smear
        // ------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "ShaderLibrary/StylizedSkinnedSmear.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"
            #include "../../PixelPass/ShaderLibrary/PixelPassCustomLights.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                half smearT : TEXCOORD4;
                half mangaSmearT : TEXCOORD6;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
            #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                half smearT = 0.0h;
                positionWS = StylizedApplySkinnedSmearWS(
                    positionWS,
                    normalWS,
                    input.smearRestPos,
                    input.smearBoneIdx,
                    input.smearBoneW,
                    smearT);

                half mangaSmearT = 0.0h;
                half mangaTrailMask = 0.0h;
                float allowSpikes = _IsFace > 0.5h ? 0.0 : 1.0;
                float regionSpikeScale = _IsHair > 0.5h ? 1.35 : 1.0;
                positionWS = StylizedApplyMangaDeformWS(
                    positionWS,
                    normalWS,
                    allowSpikes,
                    regionSpikeScale,
                    mangaSmearT,
                    mangaTrailMask);

                float4 positionCS = TransformWorldToHClip(positionWS);

                output.positionWS = positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = positionCS;
                output.fogFactor = ComputeFogFactor(positionCS.z);
                output.smearT = smearT;
                output.mangaSmearT = mangaSmearT;

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                VertexPositionInputs posInputs = (VertexPositionInputs)0;
                posInputs.positionWS = positionWS;
                posInputs.positionCS = positionCS;
                output.shadowCoord = GetShadowCoord(posInputs);
            #endif

                return output;
            }

            // Exact RigelFrix MeshToonMaterial + makeRamp([76, 158, 252]/255 at 0.46, 0.64):
            // matches world.js reflectedLight.directDiffuse so litRatio & Genshin cel threshold match 1:1.
            half3 AccumulateDirectLight(Light light, half3 albedo, half3 normalWS)
            {
                half ndotl = dot(normalWS, light.direction);
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half band = StylizedEvaluateThreeBandRamp(
                    ndotl,
                    atten,
                    0.46h,
                    0.64h,
                    0.04h,
                    0.298h,
                    0.620h,
                    0.988h);
                return albedo * light.color * band;
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);
                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                half3 emission = SampleEmission(input.uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                // Match Three.js DoubleSide (Niko_Hair _Cull: 0): flip back-face normals so hair lock undersides
                // shade and release shadows cleanly instead of inverting lighting across thin bangs.
                if (!isFrontFace)
                {
                    normalWS = -normalWS;
                }

                // Hair volume depth: separate inner back-facing shells & downward lock undersides on light/white hair
                // so front bangs pop off the inner cap and bright Angel-Ring highlights don't clip into flat white.
                if (_IsHair > 0.5h)
                {
                    if (!isFrontFace && _HairBackfaceDarken > 0.001h)
                    {
                        albedo *= lerp(half3(1.0h, 1.0h, 1.0h), _HairInkColor.rgb, _HairBackfaceDarken);
                    }
                    if (_HairTipGradient > 0.001h)
                    {
                        half underT = smoothstep(0.35h, -0.55h, normalWS.y);
                        albedo *= lerp(half3(1.0h, 1.0h, 1.0h), lerp(half3(1.0h, 1.0h, 1.0h), _HairInkColor.rgb, 0.55h), underT * _HairTipGradient);
                    }
                }
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
                uint meshRenderingLayers = GetMeshRenderingLayer();

                InputData inputData;
                StylizedInitForwardInputData(input.positionWS, input.positionCS, inputData);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
                float4 shadowCoord = 0.0;
            #endif

                Light mainLight = GetMainLight(shadowCoord, input.positionWS, shadowMask);
            #if defined(_RECEIVE_SHADOWS_OFF)
                mainLight.shadowAttenuation = 1.0h;
            #endif

                half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                half cloudK = saturate(1.0h - cloudShade);
                half cloudDirectMul = saturate(1.0h - cloudK * 0.78h);
                half3 directDiffuse = 0.0h;

            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                {
                    // Exact world.js order: evaluate directDiffuse & cel/hair shadow release BEFORE CLOUD_SHADE,
                    // so drifting clouds softly tint the character afterward without chopping up hair shadows.
                    directDiffuse += AccumulateDirectLight(mainLight, albedo, normalWS);
                }

            #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                #if defined(_RECEIVE_SHADOWS_OFF)
                    light.shadowAttenuation = 1.0h;
                #endif
                #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                        continue;
                #endif
                    directDiffuse += AccumulateDirectLight(light, albedo, normalWS);
                }
            #endif

            #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                #if defined(_RECEIVE_SHADOWS_OFF)
                    light.shadowAttenuation = 1.0h;
                #endif
                #if defined(_LIGHT_LAYERS)
                    if (!IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                        continue;
                #endif
                    directDiffuse += AccumulateDirectLight(light, albedo, normalWS);
                LIGHT_LOOP_END
            #endif

                int customLightCount = min(_PixelPassCustomLightCount, PIXELPASS_MAX_CUSTOM_LIGHTS);
                UNITY_LOOP for (int customIdx = 0; customIdx < customLightCount; ++customIdx)
                {
                    half3 customColor;
                    half3 customDir;
                    half customBand = PixelPassEvaluateCustomLightBand(customIdx, input.positionWS, normalWS, customColor, customDir);
                    if (customBand > 0.0h)
                    {
                        directDiffuse += albedo * customColor * customBand;
                    }
                }

                // View-space normal (OpenGL +X right, +Y up, +Z toward camera — exact Three.js view-space normal!)
                half3 normalVS = SafeNormalize((half3)TransformWorldToViewDir(normalWS, true));
                half3 viewDirVS = unity_OrthoParams.w > 0.5h
                    ? half3(0.0h, 0.0h, 1.0h)
                    : SafeNormalize((half3)TransformWorldToViewDir(viewDirWS, true));
                half3 keyDirVS = SafeNormalize((half3)_CharKeyDir.xyz);

                // Genshin-style 2-tone cel evaluation (RigelFrix world.js withCharLight)
                half albLum = max(StylizedLuminance(albedo), 0.04h);
                half dirLum = StylizedLuminance(directDiffuse);
                half litRatio = clamp(dirLum / albLum, 0.0h, 2.5h);

                // In heavy overcast / rain / storm, direct sun dims dramatically. Preserve crisp 2-tone
                // Genshin modeling via soft overcast sky-dome key lighting instead of collapsing Niko
                // into 100% flat shadowCol. (stormT == 0 in Fair weather -> zero change to Fair daylight.)
                half stormT = _StylizedCharLightActive > 0.5h ? saturate((half)_StylizedSkyParams.y) : 0.0h;
                half overcastKeyLit = saturate(dot(normalVS, keyDirVS) * 0.58h + 0.26h) *
                                      (0.68h + 0.32h * saturate(normalWS.y));
                litRatio = max(litRatio, overcastKeyLit * stormT * 0.74h);

                half celLow = min(_CelThresholdLow, _CelThresholdHigh - 0.001h);
                half cel = smoothstep(celLow, _CelThresholdHigh, litRatio);

                // Warm subsurface scattering band right along the shadow terminator (cooler/gentler in storm)
                half sssArg = (litRatio - _SssCenter) / max(_SssWidth, 0.01h);
                half sssBand = exp(-(sssArg * sssArg));
                half3 sssTintColor = _IsFace > 0.5h ? _FaceSssColor.rgb : _SssColor.rgb;
                half3 sssTint = albedo * sssTintColor * (sssBand * lerp(1.0h, 0.65h, stormT));

                // Shadow pole: cool ambient floor with subtle extra lift on face materials
                half3 charAmbient = _StylizedCharLightActive > 0.5h ? _StylizedCharAmbientGlobal.rgb : _CharAmbientColor.rgb;
                half3 charKey = _StylizedCharLightActive > 0.5h ? _StylizedCharKeyGlobal.rgb : _CharKeyColor.rgb;
                half charFaceBoost = _StylizedCharLightActive > 0.5h ? _StylizedCharFaceLiftGlobal : _FaceLightBoost;

                half faceLift = _IsFace > 0.5h ? (charFaceBoost * 0.55h) : 0.0h;
                half3 shadowCol = albedo * (charAmbient * 1.15h + _ShadowBiasColor.rgb + faceLift);

                // Lit pole: crisp albedo with camera upper-left key highlight + gentle direct fill
                half keyRamp = smoothstep(0.0h, 0.35h, dot(normalVS, keyDirVS));
                half overcastDim = lerp(1.0h, 0.88h, stormT);
                half3 litCol = albedo * (0.98h * overcastDim + charKey * keyRamp * 0.55h) + directDiffuse * _DirectDiffuseFill;

                half3 color = lerp(shadowCol, litCol, cel) + sssTint;

                if (_AmbientSHStrength > 0.001h)
                {
                    color += albedo * StylizedSampleHemisphereAmbient(normalWS) * (_AmbientSHStrength * cloudShade);
                }

                // Stepped stylized silhouette rim highlight in view space (exact world.js cRim)
                half ndotv = saturate(dot(normalVS, viewDirVS));
                half rimLow = min(_RimLow, _RimHigh - 0.001h);
                half cRim = smoothstep(rimLow, _RimHigh, 1.0h - ndotv) * (0.25h + 0.75h * cel);
                half rimStrength = _IsHair > 0.5h ? max(_RimStrength, 0.28h) : _RimStrength;
                half3 rimTint = lerp(_RimColor.rgb, half3(0.76h, 0.86h, 1.00h), stormT * 0.65h);
                color += rimTint * (cRim * rimStrength);

                // Hair angel-ring sheen band + crisp inner-strand crease & lock-edge anime ink
                if (_IsHair > 0.5h)
                {
                    half sheen = smoothstep(0.62h, 0.86h, normalVS.y) *
                                 smoothstep(0.20h, 0.65h, abs(normalVS.z)) *
                                 cel;
                    color += _HairSheenColor.rgb * (sheen * _HairSheenStrength);

                    if (_HairCreaseStrength > 0.001h)
                    {
                        // Normal-discontinuity ink along sharp hair lock ridges/seams + subtle grazing lock contour
                        float3 dnx = ddx((float3)normalVS);
                        float3 dny = ddy((float3)normalVS);
                        half nGrad = (half)sqrt(dot(dnx, dnx) + dot(dny, dny));
                        half crease = smoothstep(_HairCreaseThreshold, _HairCreaseThreshold + 0.24h, nGrad);
                        half lockEdge = smoothstep(0.30h, 0.07h, ndotv) * (isFrontFace ? 0.68h : 0.35h);
                        half hairInkMask = saturate(max(crease, lockEdge * 0.72h)) * _HairCreaseStrength;
                        half3 hairLineCol = _HairInkColor.rgb * (0.42h + 0.18h * cel);
                        color = lerp(color, hairLineCol, hairInkMask);
                    }
                }

                // RigelFrix smear ridge sheen highlight (world-smear.js lines 227-231)
                if (input.smearT > 0.01h)
                {
                    half ridge = smoothstep(0.08h, 0.78h, input.smearT);
                    color = lerp(color, color * 1.14h + _SmearSheenColor.rgb, ridge * 0.68h);
                }

                // Colorized manga directional hatching & rim accent on stretched trailing silhouette
                color = StylizedApplyMangaFragmentShading(color, input.positionWS, normalWS, viewDirWS, input.mangaSmearT);

                // Subtle cool cloud tint matching world.js CLOUD_SHADE(vCharPos, 0.8)
                color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.76h, 0.82h, 0.96h), cloudK * 0.22h);

                // Warm RigelFrix lamp & campfire bounce onto Niko (world-island.js lamped)
                color += StylizedEvaluateLampPools(input.positionWS, albedo);

                color += emission;

                if (_StylizedCharLightActive > 0.5h)
                {
                    // Rich rain wetness: deepens cool cloth/hair color and adds a crisp upper wet-sheen rim
                    // WITHOUT pasting a milky flat weather-fog veil over the foreground character.
                    half wet = saturate(_StylizedWeatherWet);
                    color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.88h, 0.91h, 0.98h), wet * 0.32h);
                    half wetRim = smoothstep(0.50h, 0.82h, 1.0h - ndotv) * saturate(normalWS.y * 0.5h + 0.60h) * wet;
                    color += half3(0.66h, 0.78h, 1.00h) * (wetRim * 0.20h);
                }

                color = MixFog(color, input.fogFactor);

                return half4(color, alpha);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Pass 2: Clip-Space Albedo-Tinted Inverted-Hull Outline (tracks smeared arc)
        // ------------------------------------------------------------------
        Pass
        {
            Name "Outline"
            Tags
            {
                "LightMode" = "SRPDefaultUnlit"
            }

            Cull Front
            ZWrite On
            ZTest LEqual
            // Exact world-niko.js polygonOffset(1.5, 2.25): pushes back-face ink hull cleanly behind
            // front geometry without ortho clip-space zBias pushing outlines 9cm into walls/limbs.
            Offset 1.5, 2.25

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedSkinnedSmear.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct OutlineVaryings
            {
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                half outlineWeight : TEXCOORD2;
                half mangaTrailMask : TEXCOORD3;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            OutlineVaryings OutlineVert(OutlineAttributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                half outlineWeight = _UseOutlineVertexColorAlpha > 0.5h ? input.color.a : 1.0h;
                if (_OutlineEnabled < 0.5h || _OutlineWidthPx <= 0.001 || outlineWeight <= 0.01h)
                {
                    output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
                    output.outlineWeight = 0.0h;
                    return output;
                }

                // Use welded smooth outline normal baked into TANGENT.xyz (skinned automatically by Unity!)
                // Self-detecting: standard UV tangents are orthogonal to normalOS (dot ~ 0), smooth normals have dot > 0.25.
                float3 inkNormalOS = (dot(input.normalOS, input.tangentOS.xyz) > 0.25) ? input.tangentOS.xyz : input.normalOS;

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(inkNormalOS);

                half smearT = 0.0h;
                positionWS = StylizedApplySkinnedSmearWS(
                    positionWS,
                    normalWS,
                    input.smearRestPos,
                    input.smearBoneIdx,
                    input.smearBoneW,
                    smearT);

                half mangaSmearT = 0.0h;
                half mangaTrailBody = 0.0h;
                float allowSpikes = _IsFace > 0.5h ? 0.0 : 1.0;
                float regionSpikeScale = _IsHair > 0.5h ? 1.35 : 1.0;
                positionWS = StylizedApplyMangaDeformWS(
                    positionWS,
                    normalWS,
                    allowSpikes,
                    regionSpikeScale,
                    mangaSmearT,
                    mangaTrailBody);

                float3 extraInkPullWS;
                half mangaTrailOutline;
                float mangaWidthMul = StylizedComputeMangaOutlineMod(positionWS, normalWS, extraInkPullWS, mangaTrailOutline);
                if (allowSpikes > 0.5)
                {
                    positionWS += extraInkPullWS * regionSpikeScale;
                }

                float4 positionCS = TransformWorldToHClip(positionWS);

                float3 normalVS = TransformWorldToViewDir(normalWS, true);
                float2 clipNormal = mul(UNITY_MATRIX_P, float4(normalVS, 0.0)).xy;
                float clipLen = length(clipNormal);
                clipNormal = clipLen > 1e-5 ? (clipNormal / clipLen) : float2(0.0, 1.0);

                float2 viewport = max(_ScreenParams.xy, float2(1.0, 1.0));
                // Match RigelFrix CSS-pixel resolution scaling (~760-800 CSS px height) so 0.85px outlines
                // stay crisply defined on 1080p/1440p/4K displays instead of vanishing under 4x MSAA.
                float cssScale = clamp(viewport.y / 760.0, 1.0, 2.5);
                float effOutlineMul = allowSpikes > 0.5 ? mangaWidthMul : lerp(1.0, mangaWidthMul, 0.35);
                positionCS.xy += clipNormal * (_OutlineWidthPx * effOutlineMul * cssScale * outlineWeight * 2.0 / viewport) * positionCS.w;

                if (_OutlineZBias > 1e-6)
                {
                #if defined(UNITY_REVERSED_Z)
                    positionCS.z -= _OutlineZBias * positionCS.w;
                #else
                    positionCS.z += _OutlineZBias * positionCS.w;
                #endif
                }

                output.positionCS = positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positionCS.z);
                output.outlineWeight = outlineWeight;
                output.mangaTrailMask = mangaTrailOutline;

                return output;
            }

            half4 OutlineFrag(OutlineVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                if (_OutlineEnabled < 0.5h || _OutlineWidthPx <= 0.001 || input.outlineWeight <= 0.01h)
                {
                    clip(-1.0);
                }

                half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

                half3 baseInk = saturate(albedoAlpha.rgb * _BaseColor.rgb);
                half3 genshinInk = baseInk * lerp(
                    half3(0.16h, 0.13h, 0.20h),
                    baseInk * half3(0.22h, 0.17h, 0.24h),
                    0.5h) + half3(0.012h, 0.008h, 0.018h);

                if (_IsHair > 0.5h && _HairCreaseStrength > 0.001h)
                {
                    // Keep white/silver hair's outer silhouette ink crisp cool indigo-slate rather than pale grey
                    genshinInk = lerp(genshinInk, _HairInkColor.rgb * 0.34h, 0.65h);
                }

                half3 color = genshinInk * _OutlineDarken;
                if (input.mangaTrailMask > 0.01h && _MangaSmearParams.z > 0.005)
                {
                    half3 mangaInkTint = lerp(genshinInk * 0.65h, _MangaAccentColor.rgb * 0.42h, 0.65h);
                    color = lerp(color, mangaInkTint, input.mangaTrailMask * saturate((half)_MangaSmearParams.z));
                }
                color = MixFog(color, input.fogFactor);

                return half4(color, alpha);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Pass 3: ShadowCaster (tracks smeared arc so cast shadows match!)
        // ------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowCasterVert
            #pragma fragment ShadowCasterFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedSkinnedSmear.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float2 uv : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            ShadowVaryings ShadowCasterVert(ShadowAttributes input)
            {
                ShadowVaryings output = (ShadowVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                half smearT = 0.0h;
                positionWS = StylizedApplySkinnedSmearWS(
                    positionWS,
                    normalWS,
                    input.smearRestPos,
                    input.smearBoneIdx,
                    input.smearBoneW,
                    smearT);

                half mangaSmearT = 0.0h;
                half mangaTrailMask = 0.0h;
                positionWS = StylizedApplyMangaDeformWS(
                    positionWS,
                    normalWS,
                    _IsFace > 0.5h ? 0.0 : 1.0,
                    _IsHair > 0.5h ? 1.35 : 1.0,
                    mangaSmearT,
                    mangaTrailMask);

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif

                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowCasterFrag(ShadowVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #if defined(_ALPHATEST_ON)
                half alpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a * _BaseColor.a;
                clip(alpha - _Cutoff);
            #endif
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Pass 4: DepthOnly (tracks smeared arc)
        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVert
            #pragma fragment DepthOnlyFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedSkinnedSmear.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float2 uv : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings DepthOnlyVert(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                half smearT = 0.0h;
                positionWS = StylizedApplySkinnedSmearWS(
                    positionWS,
                    normalWS,
                    input.smearRestPos,
                    input.smearBoneIdx,
                    input.smearBoneW,
                    smearT);

                half mangaSmearT = 0.0h;
                half mangaTrailMask = 0.0h;
                positionWS = StylizedApplyMangaDeformWS(
                    positionWS,
                    normalWS,
                    _IsFace > 0.5h ? 0.0 : 1.0,
                    _IsHair > 0.5h ? 1.35 : 1.0,
                    mangaSmearT,
                    mangaTrailMask);

                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half DepthOnlyFrag(DepthVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #if defined(_ALPHATEST_ON)
                half alpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a * _BaseColor.a;
                clip(alpha - _Cutoff);
            #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Pass 5: DepthNormals (tracks smeared arc)
        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "StylizedCharacterLitInput.hlsl"
            #include "ShaderLibrary/StylizedSkinnedSmear.hlsl"
            #include "ShaderLibrary/StylizedMangaMotionDeform.hlsl"

            struct DN_Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 smearRestPos : TEXCOORD1;
                float4 smearBoneIdx : TEXCOORD2;
                float4 smearBoneW : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DN_Varyings
            {
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DN_Varyings DepthNormalsVert(DN_Attributes input)
            {
                DN_Varyings output = (DN_Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                half smearT = 0.0h;
                positionWS = StylizedApplySkinnedSmearWS(
                    positionWS,
                    normalWS,
                    input.smearRestPos,
                    input.smearBoneIdx,
                    input.smearBoneW,
                    smearT);

                half mangaSmearT = 0.0h;
                half mangaTrailMask = 0.0h;
                positionWS = StylizedApplyMangaDeformWS(
                    positionWS,
                    normalWS,
                    _IsFace > 0.5h ? 0.0 : 1.0,
                    _IsHair > 0.5h ? 1.35 : 1.0,
                    mangaSmearT,
                    mangaTrailMask);

                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = NormalizeNormalPerVertex(normalWS);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            void DepthNormalsFrag(
                DN_Varyings input
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #if defined(_ALPHATEST_ON)
                half alpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a * _BaseColor.a;
                clip(alpha - _Cutoff);
            #endif
                float3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                outNormalWS = half4(normalWS, 0.0h);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/Meta"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
