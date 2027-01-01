Shader "Stylized/Island Grass"
{
    Properties
    {
        _LeafTex("Grass Tuft Cutout (RGBA)", 2D) = "white" {}
        _AccentTex("Accent Tuft Cutout (RGBA)", 2D) = "white" {}
        _GroundPaintMap("Island Ground Paint (sRGB)", 2D) = "white" {}
        _GrassGridBounds("Grid Bounds (minX, minZ, invSpan, useMap)", Vector) = (-44.0, -44.0, 0.011363636, 1.0)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [Header(3 Band Stylized Toon Ramp)]
        _BandLevel0("Shadow Band Level", Range(0.0, 1.0)) = 0.30
        _BandLevel1("Midtone Band Level", Range(0.0, 1.0)) = 0.64
        _BandLevel2("Lit Band Level", Range(0.0, 1.2)) = 1.06
        _BandEdge1("Shadow to Mid Edge", Range(0.0, 1.0)) = 0.46
        _BandEdge2("Mid to Lit Edge", Range(0.0, 1.0)) = 0.64
        _BandSoftness("Band Edge Softness", Range(0.005, 0.25)) = 0.04
        _ShadowTint("Cool Shadow Tint", Color) = (0.76, 0.84, 0.96, 1.0)
        _AmbientStrength("Scene Ambient SH Blend", Range(0.0, 1.2)) = 0.40

        [Header(Atmosphere and Clouds)]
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
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ShaderLibrary/StylizedCommon.hlsl"
            #include "ShaderLibrary/StylizedWindField.hlsl"

            struct GrassInstance
            {
                float4 posAndSize;   // xyz = world root, w = size
                float4 colorAndMeta; // rgb = linear ground color, a = seed (0..0.999) + kind*2.0
            };

            StructuredBuffer<GrassInstance> _GrassInstances;
            uint _GrassBaseInstance;

            TEXTURE2D(_LeafTex);
            SAMPLER(sampler_LeafTex);
            TEXTURE2D(_AccentTex);
            SAMPLER(sampler_AccentTex);
            TEXTURE2D(_GroundPaintMap);
            SAMPLER(sampler_GroundPaintMap);
            TEXTURE2D(_GrassTrailTex);
            SAMPLER(sampler_GrassTrailTex);

            float4 _GrassTrailBounds; // x = minX, y = minZ, z = invSpan, w = enabled

            CBUFFER_START(UnityPerMaterial)
                float4 _GrassGridBounds;
                half _Cutoff;
                half _BandLevel0;
                half _BandLevel1;
                half _BandLevel2;
                half _BandEdge1;
                half _BandEdge2;
                half _BandSoftness;
                half4 _ShadowTint;
                half _AmbientStrength;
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
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION; // quad x in [-0.5, 0.5], y in [0, 1]
                float2 uv : TEXCOORD0;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 grassUv : TEXCOORD0;   // xy = blade uv, z = shear, w = kind (0 or 1)
                float3 basePosWS : TEXCOORD1;
                half3 baseColor : TEXCOORD2;
                half2 gustPress : TEXCOORD3;  // x = gust, y = press
                half fogFactor : TEXCOORD4;
            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
            #endif
                float4 positionCS : SV_POSITION;
            };

            half3 EvaluateAdditionalToonLight(Light light, half3 albedo, half3 normalWS)
            {
                half ndotl = dot(normalWS, light.direction);
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half band = StylizedEvaluateThreeBandRamp(
                    ndotl,
                    1.0h,
                    _BandEdge1,
                    _BandEdge2,
                    _BandSoftness,
                    0.0h,
                    _BandLevel1,
                    _BandLevel2);
                return albedo * light.color * (band * atten);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                GrassInstance inst = _GrassInstances[_GrassBaseInstance + input.instanceID];

                float3 origin = inst.posAndSize.xyz;
                float size = inst.posAndSize.w;
                float meta = inst.colorAndMeta.a;
                float kind = step(1.5, meta);
                float seed = frac(meta);

                float v = saturate(input.positionOS.y);
                float bendW = v * v; // Cantilever quadratic bend: root (v=0) stays anchored, tip curves naturally
                float2 card = input.positionOS.xy * float2(0.76, 1.05) * size;
                if (kind > 0.5) card *= float2(1.0, 1.28);

                // Camera-facing width + slightly camera-tilted vertical axis so tufts stay full from 45-deg ortho camera
                float3 camRight = UNITY_MATRIX_V[0].xyz;
                float3 camUp = UNITY_MATRIX_V[1].xyz;
                float3 camFwd = -UNITY_MATRIX_V[2].xyz;
                float2 fwd = normalize(camFwd.xz + float2(1e-5, 0.0));
                float3 uprightAxis = normalize(lerp(float3(0.0, 1.0, 0.0), camUp, 0.58));

                // Sample unified shared 256x256 wind-wave texture (2 hardware bilinear taps, zero hash noise!)
                StylizedWindSample wind = StylizedSampleWind(origin.xz);
                float windT = _StylizedWindParams.x > 0.0001 ? _StylizedWindParams.x : _Time.y;

                // Real-time Niko foot trample trail (world-island.js lines 2407-2420)
                float press = 0.0;
                float3 tipPush = float3(0.0, 0.0, 0.0);
                if (_GrassTrailBounds.w > 0.5)
                {
                    float2 trailUv = (origin.xz - _GrassTrailBounds.xy) * _GrassTrailBounds.z;
                    float4 trail = SAMPLE_TEXTURE2D_LOD(_GrassTrailTex, sampler_GrassTrailTex, trailUv, 0);
                    press = saturate(trail.b);
                    float2 dirG = (press > 0.01) ? (trail.rg / max(trail.b, 1e-3)) : float2(0.0, 0.0);
                    float dirLen = length(dirG);
                    float hasDir = step(0.08, dirLen);
                    float2 scatter = float2(sin(seed * 6.283), cos(seed * 4.1));
                    dirG = (hasDir > 0.5) ? (dirG / dirLen) : normalize(-fwd + scatter * 0.55);

                    float quiver = sin(windT * 7.0 + seed * 6.283) * press * (1.0 - press) * 0.12;
                    card.y *= (1.0 - press * 0.55);
                    float tipLean = card.y * press * lerp(0.55, 0.90, hasDir) + quiver * size * bendW;
                    tipPush = float3(dirG.x, -press * 0.025, dirG.y) * (tipLean * bendW);
                }

                // True 3D natural curved wave bending along the shared wind vector + cross-eddy + arc-length dip
                float windScale = clamp(0.68 + (wind.strength - 1.0) * 0.56, 0.20, 2.25);
                float mainPush = (0.07 + wind.wave * 0.26 + wind.gust * 0.44) * windScale;
                float crossEddy = (wind.flutter * 0.14 + sin(windT * 2.0 + seed * 6.283) * 0.05) * (0.45 + wind.gust * 0.85) * windScale;
                float rainPatter = sin(windT * 14.0 + seed * 48.0) * wind.rain * 0.045;

                float calmFactor = 1.0 - press * 0.90;
                float2 bendXZ = (wind.dir * mainPush + wind.perp * (crossEddy + rainPatter)) * (size * 0.88 * calmFactor * bendW);
                float bendLen = length(bendXZ);
                float arcDrop = min(bendLen * bendLen * 0.46 / max(size, 0.25), card.y * 0.45);

                float3 worldPos = origin + camRight * card.x + uprightAxis * max(0.0, card.y - arcDrop) + float3(bendXZ.x, 0.0, bendXZ.y) + tipPush;
                worldPos.y = max(worldPos.y, origin.y + 0.02 * v);

                // Sample Island_GroundPaint.png directly with identical UV to Island_Terrain (uv = (z_u, x_u))
                // so every tuft matches the bilinear ground texel underneath it seamlessly!
                half3 tuftColor = (half3)inst.colorAndMeta.rgb;
                if (kind < 0.5 && _GrassGridBounds.w > 0.5)
                {
                    float2 groundUv = float2(
                        (origin.z - _GrassGridBounds.x) * _GrassGridBounds.z,
                        (origin.x - _GrassGridBounds.y) * _GrassGridBounds.z);
                    tuftColor = (half3)SAMPLE_TEXTURE2D_LOD(_GroundPaintMap, sampler_GroundPaintMap, groundUv, 0).rgb;
                }

                float intoScreen = dot(wind.dir, fwd);
                float waveCrest = saturate(wind.gust * 0.85 + wind.wave * 0.28) * calmFactor;

                output.positionCS = TransformWorldToHClip(worldPos);
                output.basePosWS = origin;
                output.baseColor = tuftColor;
                output.grassUv = float4(input.uv.x, input.uv.y, mainPush * 0.18 * intoScreen, kind);
                output.gustPress = half2((half)waveCrest, (half)press);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                // Offset +0.14m above terrain root to avoid terrain-triangle self-shadowing while keeping crisp tree/prop/Niko shadows
                output.shadowCoord = TransformWorldToShadowCoord(origin + float3(0.0, 0.14, 0.0));
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 leafUv = input.grassUv.xy;
                leafUv.x = saturate((leafUv.x - 0.5) * (leafUv.y * input.grassUv.z + 1.0) + 0.5);
                half maskA = (input.grassUv.w > 0.5)
                    ? SAMPLE_TEXTURE2D(_AccentTex, sampler_AccentTex, leafUv).a
                    : SAMPLE_TEXTURE2D(_LeafTex, sampler_LeafTex, leafUv).a;
                clip(maskA - _Cutoff);

                // Exact world-island.js line 2460 tip brightness sheen (root matches terrain, tips catch sunlight)
                half tip = smoothstep(0.15h, 0.95h, (half)input.grassUv.y);
                half3 albedo = input.baseColor * ((lerp(0.84h, 1.15h, tip) + input.gustPress.x * tip * 0.12h) * (1.0h - input.gustPress.y * 0.06h));

                half3 normalWS = half3(0.0h, 1.0h, 0.0h);

                InputData inputData;
                StylizedInitForwardInputData(input.basePosWS, input.positionCS, inputData);

            #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
            #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.basePosWS + float3(0.0, 0.14, 0.0));
            #else
                float4 shadowCoord = 0.0;
            #endif

                Light mainLight = GetMainLight(shadowCoord, input.basePosWS, half4(1, 1, 1, 1));
                half cloudShade = StylizedSampleCloudShade(input.basePosWS, _CloudShadeStrength);
                half cloudK = saturate(1.0h - cloudShade);
                half cloudDirectMul = saturate(1.0h - cloudK * 0.78h);

                // Exact Three.js HemisphereLight(up) matching StylizedWorldLit / Island_Terrain 1:1 in shadows.
                half3 skyAmbient = StylizedSampleHemisphereAmbient(normalWS);
                half3 color = albedo * skyAmbient * _AmbientStrength;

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

                // Match Island_Terrain: evaluate Cool Fill, Warm Rim, and Lantern/Campfire point lights!
            #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, input.basePosWS, half4(1, 1, 1, 1));
                    color += EvaluateAdditionalToonLight(light, albedo, normalWS);
                }
            #endif

            #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightsCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(additionalLightsCount)
                    Light light = GetAdditionalLight(lightIndex, input.basePosWS, half4(1, 1, 1, 1));
                    color += EvaluateAdditionalToonLight(light, albedo, normalWS);
                LIGHT_LOOP_END
            #endif

                color *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.74h, 0.80h, 0.95h), cloudK * 0.35h);

                // Warm RigelFrix lamp & campfire ground pools on grass tufts
                color += StylizedEvaluateLampPools(input.basePosWS, albedo);

                half lowFactor = 0.0h;
                if (_EnableLowElevationTint > 0.5h)
                {
                    lowFactor = (half)(1.0 - smoothstep(_LowTintMinY, max(_LowTintMaxY, _LowTintMinY + 0.01), input.basePosWS.y));
                    half3 lowColor = color * _LowTintColor.rgb + half3(0.01h, 0.04h, 0.07h);
                    color = lerp(color, lowColor, lowFactor * _LowTintStrength);
                }

                if (_EnableAerialHaze > 0.5h)
                {
                    float camDist = distance(GetCameraPositionWS(), input.basePosWS);
                    half aerial = (half)smoothstep(_AerialStartDist, max(_AerialEndDist, _AerialStartDist + 0.01), camDist);
                    color = lerp(color, _AerialColor.rgb, saturate(aerial * (_AerialStrength + lowFactor * 0.20h)));
                }

                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
