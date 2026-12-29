Shader "Stylized/Ground Crack Decal"
{
    Properties
    {
        [NoScaleOffset] _CrackMap("Authored Fracture Map (R=Chasm, G=Rim, B=Reveal, A=Mask)", 2D) = "black" {}
        _ChasmColor("Deep Fracture Core", Color) = (0.025, 0.030, 0.040, 0.99)
        _RimColor("Crushed Stone Bevel Rim", Color) = (0.17, 0.16, 0.15, 0.85)
        [HDR] _FrontGlintColor("Brief Pressure Front Glint", Color) = (1.35, 1.24, 0.85, 1.0)
        _Reveal("Directional Crack Unzip (0..1.15)", Range(0, 1.2)) = 1.0
        _FrontGlint("Pressure Front Glint Strength", Range(0, 1.5)) = 0.0
        _Opacity("Opacity", Range(0, 1)) = 0.98
        _ChasmThreshold("Sharp Crack Step Threshold", Range(0.1, 0.85)) = 0.28
    }

    SubShader
    {
        // CRITICAL: URP 17.5 DecalScreenSpaceRenderPass filters with RenderQueueRange.opaque (0..2500).
        // Queue MUST be Geometry (2000), NOT Transparent (3000), or URP discards 100% of decals!
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "PreviewType" = "Plane"
            "DisableBatching" = "False"
        }

        // Native URP 17.5 ScreenSpace Decal Projector Pass with full Decal Rendering Layer isolation!
        // Ground-crack decals project ONLY onto renderers carrying matching Decal Rendering Layer bits
        // (never onto characters, combat dummies, or bosses).
        Pass
        {
            Name "DecalScreenSpaceProjector"
            Tags { "LightMode" = "DecalScreenSpaceProjector" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _DECAL_LAYERS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #ifdef _DECAL_LAYERS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"
            #endif

            TEXTURE2D(_CrackMap);
            SAMPLER(sampler_CrackMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ChasmColor;
                half4 _RimColor;
                half4 _FrontGlintColor;
                float _Reveal;
                float _FrontGlint;
                float _Opacity;
                float _ChasmThreshold;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Decal)
                UNITY_DEFINE_INSTANCED_PROP(half4x4, _NormalToWorld)
                UNITY_DEFINE_INSTANCED_PROP(float, _DecalLayerMaskFromDecal)
            UNITY_INSTANCING_BUFFER_END(Decal)

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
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
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target0
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 pixelCoord = input.positionCS.xy;
                TransformScreenUV(pixelCoord, _ScreenSize.y);

            #ifdef _DECAL_LAYERS
                uint surfaceLayer = LoadSceneRenderingLayer((uint2)pixelCoord);
                uint projectorLayer = asuint(UNITY_ACCESS_INSTANCED_PROP(Decal, _DecalLayerMaskFromDecal));
                clip((surfaceLayer & projectorLayer) - 0.1);
            #endif

                float rawDepth = LoadSceneDepth((uint2)pixelCoord);
                #if !UNITY_REVERSED_Z
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                float2 screenUV = input.positionCS.xy * _ScreenSize.zw;
                float3 positionWS = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);

                // Transform world point into DecalProjector unit cube [-0.5..+0.5]^3
                float3 positionDS = TransformWorldToObject(positionWS);
                positionDS.y = -positionDS.y;
                float boundsClip = 0.5 - Max3(abs(positionDS.x), abs(positionDS.y), abs(positionDS.z));
                clip(boundsClip);

                // Read URP DecalProjector.fadeFactor packed into _NormalToWorld[0][3]
                // and UV scale/bias packed into _NormalToWorld[3]
                half4x4 normalToWorld = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                float fadeFactor = saturate((float)normalToWorld[0][3]);
                if (fadeFactor <= 0.004 || _Opacity <= 0.004) discard;

                float2 uvScale = float2((float)normalToWorld[3][0], (float)normalToWorld[3][1]);
                float2 uvOffset = float2((float)normalToWorld[3][2], (float)normalToWorld[3][3]);
                if (dot(uvScale, uvScale) < 1e-4)
                {
                    uvScale = float2(1.0, 1.0);
                    uvOffset = float2(0.0, 0.0);
                }
                float2 uv = (positionDS.xz + 0.5) * uvScale + uvOffset;
                float4 crack = SAMPLE_TEXTURE2D(_CrackMap, sampler_CrackMap, uv);

                // Directional/radial unzip driven by authored Channel B reveal field (V = 0 -> 1)
                float revealMask = 1.0 - smoothstep(_Reveal - 0.08, _Reveal + 0.02, crack.b);
                if (revealMask <= 0.004) discard;

                // Razor-thin recessed Voronoi fracture seam + delicate chipped floor recess bevel
                float chasm = smoothstep(_ChasmThreshold - 0.10, _ChasmThreshold + 0.08, crack.r);
                float rim = smoothstep(0.10, 0.55, crack.g);

                // Smooth dry-edge dissolve as DecalProjector.fadeFactor drops 1 -> 0
                float fadeThresh = lerp(1.02, -0.06, fadeFactor);
                float dissolve = smoothstep(fadeThresh - 0.20, fadeThresh + 0.16, crack.r * 0.72 + crack.g * 0.45);

                // Brief pressure highlight right along the unzipping Voronoi seam front
                float frontBand = exp(-pow((crack.b - _Reveal) * 11.0, 2.0)) * _FrontGlint * saturate(chasm + rim * 0.35);

                half3 rgb = lerp(_RimColor.rgb, _ChasmColor.rgb, (half)chasm);
                rgb += _FrontGlintColor.rgb * (half)frontBand;

                float baseAlpha = max(chasm * _ChasmColor.a, rim * _RimColor.a);
                float finalAlpha = saturate(baseAlpha * crack.a * revealMask * dissolve * fadeFactor * _Opacity);
                clip(finalAlpha - 0.010);

                return half4(rgb, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
