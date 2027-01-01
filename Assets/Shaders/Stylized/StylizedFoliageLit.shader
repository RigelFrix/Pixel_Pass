Shader "Stylized/Foliage Toon Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Foliage Atlas (RGBA)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [Header(3 Band Stylized Toon Ramp)]
        _BandLevel0("Shadow Band Level", Range(0.0, 1.0)) = 0.28
        _BandLevel1("Midtone Band Level", Range(0.0, 1.0)) = 0.64
        _BandLevel2("Lit Band Level", Range(0.0, 1.2)) = 1.06
        _BandEdge1("Shadow to Mid Edge", Range(0.0, 1.0)) = 0.44
        _BandEdge2("Mid to Lit Edge", Range(0.0, 1.0)) = 0.62
        _BandSoftness("Band Edge Softness", Range(0.005, 0.25)) = 0.05
        _ShadowTint("Cool Shadow Tint", Color) = (0.72, 0.83, 0.96, 1.0)
        _AmbientStrength("Scene Ambient SH Blend", Range(0.0, 1.2)) = 0.34

        [Header(Warm Sunlit Rim and Wind)]
        _RimColor("Warm Rim Color", Color) = (1.0, 0.93, 0.76, 1.0)
        _RimPower("Rim Falloff Power", Range(0.5, 8.0)) = 3.0
        _RimStrength("Rim Strength", Range(0.0, 0.6)) = 0.08
        _SwayAmount("Canopy Sway Amount", Range(0.0, 0.5)) = 0.16
        _FlutterAmount("Leaf Card Flutter Amount", Range(0.0, 0.25)) = 0.065

        [Header(Atmosphere and Camera)]
        _CloudShadeStrength("Cloud Shade Strength", Range(0.0, 1.0)) = 0.25
        [Toggle] _EnableLowElevationTint("Enable Low-Elevation Cool Tint", Float) = 1.0
        _LowTintMinY("Low Tint Min Y", Float) = -1.2
        _LowTintMaxY("Low Tint Max Y", Float) = 2.2
        _LowTintStrength("Low Tint Strength", Range(0.0, 1.0)) = 0.45
        _LowTintColor("Low Tint Color", Color) = (0.72, 0.84, 0.98, 1.0)
        [Toggle] _EnableAerialHaze("Enable Distance Aerial Haze", Float) = 1.0
        _AerialStartDist("Aerial Haze Start Distance", Float) = 85.0
        _AerialEndDist("Aerial Haze End Distance", Float) = 127.0
        _AerialStrength("Aerial Haze Strength", Range(0.0, 1.0)) = 0.16
        _AerialColor("Aerial Haze Color", Color) = (0.56, 0.72, 0.89, 1.0)
        [Toggle] _EnableSeeThroughDither("Enable Player See-Through Dither", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "ShaderLibrary/StylizedWindField.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
                half _BandLevel0;
                half _BandLevel1;
                half _BandLevel2;
                half _BandEdge1;
                half _BandEdge2;
                half _BandSoftness;
                half4 _ShadowTint;
                half _AmbientStrength;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _SwayAmount;
                half _FlutterAmount;
                half _CloudShadeStrength;
                half _EnableLowElevationTint;
                float _LowTintMinY;
                float _LowTintMaxY;
                half _LowTintStrength;
                half4 _LowTintColor;
                half _EnableAerialHaze;
                float _AerialStartDist;
                float _AerialEndDist;
                half _AerialStrength;
                half4 _AerialColor;
                half _EnableSeeThroughDither;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 leafData : TEXCOORD1; // x = tip flutter weight (0 at base, cardSize at tip), y = random phase
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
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

            float3 ApplyFoliageWindWS(float3 posWS, float3 normalWS, float localY, float2 leafData)
            {
                float3 originWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                StylizedWindSample wind = StylizedSampleWind(originWS.xz);
                float windT = _StylizedWindParams.x > 0.0001 ? _StylizedWindParams.x : _Time.y;

                float heightW = saturate(localY * 0.35);
                float windScale = clamp(0.70 + (wind.strength - 1.0) * 0.55, 0.25, 2.2);
                float lean = (0.04 + wind.wave * 0.11 + wind.gust * 0.16) * windScale * _SwayAmount * heightW;
                float crossSway = wind.flutter * 0.045 * windScale * _SwayAmount * heightW;
                posWS.xz += wind.dir * lean + wind.perp * crossSway;

                // Per-leaf-card tip flutter synchronized with passing gusts & rain patter
                float flap = sin(windT * (2.2 + leafData.y * 1.2) + leafData.y * 40.0) * (0.55 + wind.gust * 1.15)
                           + sin(windT * 14.0 + leafData.y * 55.0) * wind.rain * 0.35;
                posWS += normalWS * (flap * _FlutterAmount * leafData.x);
                return posWS;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                float3 rawPosWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 posWS = ApplyFoliageWindWS(rawPosWS, normInputs.normalWS, input.positionOS.y, input.leafData);

                output.positionWS = posWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexColor = input.color;
                output.positionCS = TransformWorldToHClip(posWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = TransformWorldToShadowCoord(posWS);
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                StylizedApplySeeThroughDither(input.positionWS, input.positionCS, _EnableSeeThroughDither);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(tex.a - _Cutoff);

                half3 albedo = tex.rgb * _BaseColor.rgb * input.vertexColor.rgb;
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
                float4 shadowCoord = 0.0;
            #endif

                Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                half cloudShade = StylizedSampleCloudShade(input.positionWS, _CloudShadeStrength);
                half cloudK = saturate(1.0h - cloudShade);
                half cloudDirectMul = saturate(1.0h - cloudK * 0.78h);

                // Ambient hemisphere stays bright and fresh (exact Three.js HemisphereLight parity)
                half3 color = albedo * StylizedSampleHemisphereAmbient(normalWS) * _AmbientStrength;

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
                color += albedo * mainLight.color * bandTint * band;

                color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.74h, 0.80h, 0.95h), cloudK * 0.35h);

                // Warm RigelFrix lamp & campfire pools
                color += StylizedEvaluateLampPools(input.positionWS, albedo);

                // Warm sunlit leaf canopy rim
                half rim = StylizedSafePow(1.0h - saturate(dot(normalWS, viewDirWS)), _RimPower);
                color += _RimColor.rgb * (rim * _RimStrength * cloudShade);

                half lowFactor = 0.0h;
                if (_EnableLowElevationTint > 0.5h)
                {
                    lowFactor = (half)(1.0 - smoothstep(_LowTintMinY, max(_LowTintMaxY, _LowTintMinY + 0.01), input.positionWS.y));
                    half3 lowColor = color * _LowTintColor.rgb + half3(0.01h, 0.04h, 0.07h);
                    color = lerp(color, lowColor, lowFactor * _LowTintStrength);
                }

                if (_EnableAerialHaze > 0.5h)
                {
                    float camDist = distance(GetCameraPositionWS(), input.positionWS);
                    half aerial = (half)smoothstep(_AerialStartDist, max(_AerialEndDist, _AerialStartDist + 0.01), camDist);
                    color = lerp(color, _AerialColor.rgb, saturate(aerial * (_AerialStrength + lowFactor * 0.20h)));
                }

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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            float3 _LightDirection;
            float3 _LightPosition;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
                half _BandLevel0;
                half _BandLevel1;
                half _BandLevel2;
                half _BandEdge1;
                half _BandEdge2;
                half _BandSoftness;
                half4 _ShadowTint;
                half _AmbientStrength;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _SwayAmount;
                half _FlutterAmount;
                half _CloudShadeStrength;
                half _EnableLowElevationTint;
                float _LowTintMinY;
                float _LowTintMaxY;
                half _LowTintStrength;
                half4 _LowTintColor;
                half _EnableAerialHaze;
                float _AerialStartDist;
                float _AerialEndDist;
                half _AerialStrength;
                half4 _AerialColor;
                half _EnableSeeThroughDither;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - posWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDir));
            #if UNITY_REVERSED_Z
                posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                output.positionCS = posCS;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
