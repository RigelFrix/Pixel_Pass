Shader "Stylized/Geo Rock Lit"
{
    Properties
    {
        [Header(Stone Base and Cel Palette)]
        _BaseColor("Lit Stone Albedo", Color) = (0.86, 0.81, 0.76, 1.0)
        _ShadowTint("Cool Cel Shadow Tint", Color) = (0.50, 0.54, 0.68, 1.0)
        _AmbientStrength("Hemisphere Ambient Strength", Range(0.0, 1.2)) = 0.44
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.30

        [Header(3 Band Stylized Toon Ramp)]
        _BandLevel0("Shadow Band Level", Range(0.0, 1.0)) = 0.32
        _BandLevel1("Midtone Band Level", Range(0.0, 1.0)) = 0.68
        _BandLevel2("Lit Band Level", Range(0.0, 1.3)) = 1.08
        _BandEdge1("Shadow to Mid Edge", Range(0.0, 1.0)) = 0.44
        _BandEdge2("Mid to Lit Edge", Range(0.0, 1.0)) = 0.64
        _BandSoftness("Band Edge Softness", Range(0.005, 0.20)) = 0.035

        [Header(Geo Petra Crisp Facet Bevel Highlight)]
        _EdgeHighlightColor("Bevel Ridge Highlight", Color) = (1.0, 0.96, 0.89, 1.0)
        _EdgeHighlightStrength("Bevel Ridge Strength", Range(0.0, 1.5)) = 0.72
        _RimColor("Warm Sunlit Rim", Color) = (1.0, 0.92, 0.80, 1.0)
        _RimPower("Rim Power", Range(0.8, 8.0)) = 3.2
        _RimStrength("Rim Strength", Range(0.0, 0.6)) = 0.12

        [Header(Ground Contact Bounce and AO)]
        _BaseDustColor("Base Ground Dust Bounce", Color) = (0.54, 0.39, 0.32, 1.0)
        _BaseDustStrength("Base Contact Dust Strength", Range(0.0, 1.0)) = 0.52
        _BaseAoStrength("Base Contact AO Darkening", Range(0.0, 0.8)) = 0.32

        [Header(Ethereal Star Molten Ember Ascend Identity)]
        [HDR] _EmberColor("Molten Fissure Ember Color", Color) = (2.85, 0.92, 0.22, 1.0)
        [HDR] _AscendFlashColor("Ascend Crest Flash Color", Color) = (2.10, 1.65, 1.05, 1.0)
        _AscendFlash("Ascend Flash Intensity", Range(0.0, 1.5)) = 0.0
        _CrackGlow("Ember Crack Glow", Range(0.0, 2.0)) = 0.0
        _ToneShift("Per-Rock Tone Shift", Range(-0.25, 0.25)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "UniversalMaterialType" = "Lit"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half _AmbientStrength;
                half _CloudShadeStrength;
                half _BandLevel0;
                half _BandLevel1;
                half _BandLevel2;
                half _BandEdge1;
                half _BandEdge2;
                half _BandSoftness;
                half4 _EdgeHighlightColor;
                half _EdgeHighlightStrength;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half4 _BaseDustColor;
                half _BaseDustStrength;
                half _BaseAoStrength;
                half4 _EmberColor;
                half4 _AscendFlashColor;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _AscendFlash)
                UNITY_DEFINE_INSTANCED_PROP(float, _CrackGlow)
                UNITY_DEFINE_INSTANCED_PROP(float, _ToneShift)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // R = exact 3D bevel ridge mask (1 on chamfered polygon edges, 0 on flat facets)
                // G = local base-to-crest height (0 buried base, 1 upper crest)
                // B = facet albedo micro-variation (0..1)
                // A = basal/fracture ember seam mask (0..1)
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float3 positionWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 vertexColor : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
            #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float GeoRockHash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float GeoRockNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = GeoRockHash31(i + float3(0, 0, 0));
                float n100 = GeoRockHash31(i + float3(1, 0, 0));
                float n010 = GeoRockHash31(i + float3(0, 1, 0));
                float n110 = GeoRockHash31(i + float3(1, 1, 0));
                float n001 = GeoRockHash31(i + float3(0, 0, 1));
                float n101 = GeoRockHash31(i + float3(1, 0, 1));
                float n011 = GeoRockHash31(i + float3(0, 1, 1));
                float n111 = GeoRockHash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionWS = posInputs.positionWS;
                output.positionOS = input.positionOS.xyz;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.vertexColor = input.color;
                output.positionCS = posInputs.positionCS;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(posInputs);
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float ascendFlash = saturate(UNITY_ACCESS_INSTANCED_PROP(Props, _AscendFlash));
                float crackGlow = max(0.0, UNITY_ACCESS_INSTANCED_PROP(Props, _CrackGlow));
                float toneShift = UNITY_ACCESS_INSTANCED_PROP(Props, _ToneShift);

                half edgeMask = saturate(input.vertexColor.r);
                half height01 = saturate(input.vertexColor.g);
                half facetVar = input.vertexColor.b;
                half seamMask = saturate(input.vertexColor.a);

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

                // Subtle object-space micro-stone grain so flat facets read like carved limestone without noise clutter
                float grain = GeoRockNoise3D(input.positionOS * 6.5) * 0.08 - 0.04;
                half facetTone = (half)clamp(0.90 + facetVar * 0.18 + toneShift + grain, 0.72, 1.18);

                // Base stone albedo with warm dusty ground-bounce & subtle contact AO near buried roots
                half baseProx = saturate(1.0h - smoothstep(0.02h, 0.42h, height01));
                half3 stoneAlbedo = _BaseColor.rgb * facetTone;
                stoneAlbedo = lerp(stoneAlbedo, _BaseDustColor.rgb, baseProx * _BaseDustStrength);
                stoneAlbedo *= (1.0h - baseProx * _BaseAoStrength);

                // Subtle upward crest brightening matching Geo Petra's luminous sunlit slab tops
                half topFacing = saturate(normalWS.y * 0.5h + 0.5h);
                stoneAlbedo *= lerp(0.92h, 1.08h, topFacing * height01);

                // URP 17 forward lighting with RigelFrix 3-band toon ramp + hemisphere ambient + Dylearn cloud shade
                InputData inputData;
                StylizedInitForwardInputData(input.positionWS, input.positionCS, inputData);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
                float4 shadowCoord = 0.0;
            #endif

                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);
                Light mainLight = GetMainLight(shadowCoord, input.positionWS, shadowMask);

                half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                half cloudK = saturate(1.0h - cloudShade);
                half cloudDirectMul = saturate(1.0h - cloudK * 0.72h);

                half3 color = stoneAlbedo * StylizedSampleHemisphereAmbient(normalWS) * _AmbientStrength;

                half ndotl = dot(normalWS, mainLight.direction);
                half shadowCombined = mainLight.distanceAttenuation * mainLight.shadowAttenuation * cloudDirectMul;
                half band = StylizedEvaluateThreeBandRamp(
                    ndotl,
                    shadowCombined,
                    _BandEdge1,
                    _BandEdge2,
                    _BandSoftness,
                    _BandLevel0,
                    _BandLevel1,
                    _BandLevel2);

                half shadowMix = saturate((band - _BandLevel0) / max(_BandLevel2 - _BandLevel0, 0.001h));
                half3 bandTint = lerp(_ShadowTint.rgb, half3(1.0h, 1.0h, 1.0h), shadowMix);
                color += stoneAlbedo * mainLight.color * bandTint * band;

                // Cool cloud shadow tint matching world-island.js
                color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.76h, 0.82h, 0.96h), cloudK * 0.30h);

                // Warm sunlit fresnel rim
                half rim = StylizedSafePow(1.0h - saturate(dot(normalWS, viewDirWS)), _RimPower);
                color += _RimColor.rgb * (rim * _RimStrength * cloudShade);

                // SIGNATURE GEO PETRA CRISP FACET BEVEL HIGHLIGHT:
                // Sharp pale ivory catch-line strictly along 3D chamfered polygon ridges (zero triangle-diagonal artifacts!)
                half bevelVis = smoothstep(0.18h, 0.85h, edgeMask);
                half bevelLitWeight = lerp(0.58h, 1.15h, saturate(shadowMix * 0.65h + topFacing * 0.35h));
                half3 edgeTarget = max(color, _EdgeHighlightColor.rgb * bevelLitWeight);
                color = lerp(color, edgeTarget, saturate(bevelVis * _EdgeHighlightStrength));

                // ETHEREAL STAR / ASHEN REGENT IDENTITY:
                // 1. Molten ember veins glowing inside torn basal & mid-fracture seams during ascent
                float crackNoise = GeoRockNoise3D(input.positionOS * 9.0 + float3(0.0, 2.3, 0.0));
                half veinMask = seamMask * (half)smoothstep(0.28, 0.72, crackNoise + seamMask * 0.35);
                half3 emberEmit = _EmberColor.rgb * (veinMask * (half)crackGlow);

                // 2. Brief incandescent ivory-gold crest flash along ridges right as each rock slab breaks upward out of the earth
                half flashMask = saturate(bevelVis * 0.95h + height01 * 0.35h);
                half3 flashEmit = _AscendFlashColor.rgb * (flashMask * (half)(ascendFlash * 0.85));

                color += emberEmit + flashEmit;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            ShadowVaryings ShadowVert(ShadowAttributes input)
            {
                ShadowVaryings output = (ShadowVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings DepthVert(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthFrag(DepthVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormVert
            #pragma fragment DepthNormFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DepthNormAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthNormVaryings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthNormVaryings DepthNormVert(DepthNormAttributes input)
            {
                DepthNormVaryings output = (DepthNormVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            void DepthNormFrag(
                DepthNormVaryings input
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                outNormalWS = half4(packedNormalWS, 0.0h);
            #else
                outNormalWS = half4(normalWS, 0.0h);
            #endif
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
