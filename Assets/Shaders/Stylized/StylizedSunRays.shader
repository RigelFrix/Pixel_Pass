Shader "Stylized/Sun Rays"
{
    Properties
    {
        _SunRayColor("Ray Tint", Color) = (1.0, 0.94, 0.78, 1.0)
        _Strength("Air Haze Strength", Range(0, 1)) = 0.035
        _RayAmount("Beam Strength", Range(0, 1.5)) = 0.45
        _SliceStep("Slice Spacing", Float) = 1.44
        _VolumeRadius("Volume Radius", Float) = 18.0
        _MinY("Volume Min Y", Float) = 0.15
        _MaxY("Volume Max Y", Float) = 12.0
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

        Pass
        {
            Name "VolumetricSunRays"
            Tags { "LightMode" = "UniversalForward" }

            // Screen blend (world-rays.js): lifts lit air smoothly without blowing out highlights
            Blend One OneMinusSrcColor, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _SunRayColor;
                float _Strength;
                float _RayAmount;
                float _SliceStep;
                float _VolumeRadius;
                float _MinY;
                float _MaxY;
                float4 _VolumeCenter; // xyz = focus center
                float4 _LightRight;   // xyz = perpendicular basis right
                float4 _LightUp;      // xyz = perpendicular basis up
                float4 _ViewDir;      // xyz = camera forward dir for slice IGN jitter
                float _BeamTime;
            CBUFFER_END

            // Cloud globals published by StylizedSceneLighting
            float _StylizedCloudCover;
            float _StylizedCloudShade;
            float _StylizedCloudTime;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            // Interleaved Gradient Noise (Jimenez) for smooth slice dithering & soft shadow penumbra
            float IgnNoise(float2 pixelCoord)
            {
                return frac(52.9829189 * frac(dot(pixelCoord, float2(0.06711056, 0.00583715))));
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Single hardware-PCF shadow tap with per-pixel IGN disk offset (72x cheaper than 4x full PCF across 16 slices)
            half SampleFastSunLit(float3 worldPos, float jitter)
            {
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    float angle = jitter * 6.2831853;
                    float3 offset = (_LightRight.xyz * cos(angle) + _LightUp.xyz * sin(angle)) * 0.24;
                    float4 shadowCoord = TransformWorldToShadowCoord(worldPos + offset);
                    if (shadowCoord.z <= 0.0 || shadowCoord.z >= 1.0)
                    {
                        return 1.0h;
                    }
                    real atten = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, shadowCoord.xyz);
                    return (half)atten;
                #elif defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = TransformWorldToShadowCoord(worldPos);
                    return (half)MainLightRealtimeShadow(shadowCoord);
                #else
                    return 1.0h;
                #endif
            }

            // Drifting canopy shaft beams projected onto the plane perpendicular to the sun (world-rays.js beamAt)
            half SampleCanopyBeam(float3 worldPos)
            {
                float2 proj = float2(dot(worldPos, _LightRight.xyz), dot(worldPos, _LightUp.xyz));
                float2 drift = float2(_BeamTime * 0.14, -_BeamTime * 0.09);

                float n1 = ValueNoise2D(proj * 0.28 + drift);
                float shafts = smoothstep(0.42, 0.84, n1);

                float cloudDim = 1.0;
                if (_StylizedCloudShade > 0.02)
                {
                    float cloud = ValueNoise2D(worldPos.xz * 0.045 + float2(_StylizedCloudTime * 0.18, -_StylizedCloudTime * 0.12));
                    cloudDim = 1.0 - _StylizedCloudShade * smoothstep(1.0 - _StylizedCloudCover, 1.05 - _StylizedCloudCover * 0.5, cloud);
                }

                return (half)(shafts * saturate(cloudDim));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = worldPos;
                OUT.positionCS = TransformWorldToHClip(worldPos);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float ign = IgnNoise(IN.positionCS.xy);
                float3 samplePos = IN.positionWS + _ViewDir.xyz * ((ign - 0.5) * _SliceStep);

                // Radial & vertical fade so volume edges never pop
                float2 dXZ = samplePos.xz - _VolumeCenter.xz;
                float radialFade = 1.0 - smoothstep(_VolumeRadius * 0.42, _VolumeRadius, length(dXZ));
                float hNorm = saturate((samplePos.y - _MinY) / max(_MaxY - _MinY, 0.1));
                float heightFade = smoothstep(0.0, 0.18, hNorm) * (1.0 - smoothstep(0.68, 1.0, hNorm));
                float mask = radialFade * heightFade;
                if (mask <= 0.004) discard;

                half beam = SampleCanopyBeam(samplePos);
                half sunLit = SampleFastSunLit(samplePos, ign);

                // Per-slice screen-blended energy scaled for 8 slices
                half energy = sunLit * ((half)_Strength + beam * (half)_RayAmount) * (half)(mask * 0.135);
                if (energy <= 0.001h) discard;

                return half4(_SunRayColor.rgb * energy, 1.0h);
            }
            ENDHLSL
        }
    }
}
