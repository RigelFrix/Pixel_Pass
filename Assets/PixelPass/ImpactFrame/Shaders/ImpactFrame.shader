Shader "Hidden/PixelPass/ImpactFrame"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "ImpactFrame"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_SourceTexture);
            TEXTURE2D_X(_TargetMask);
            SAMPLER(sampler_TargetMask);
            TEXTURE2D(_ColorLut);
            SAMPLER(sampler_ColorLut);
            TEXTURE2D(_NoiseTexture);
            SAMPLER(sampler_NoiseTexture);

            float _Intensity;
            float _Style;
            float4 _TargetObjectColor;
            float4 _BackgroundColor;
            float _LuminanceThreshold;
            float _LuminanceFeather;
            float _ScreenFlip;
            float _InvertTargetMask;
            float _UseTargetMask;
            float2 _FocusCenter;
            float _RadialRadius;
            float _RadialFeather;
            float _RadialHardness;
            float _Contrast;
            float _Brightness;
            float _Saturation;
            float _Invert;
            float4 _TintColor;
            float _TintStrength;
            float4 _OverlayColor;
            float _OverlayStrength;
            float _LutStrength;
            float _LutOffset;
            float _LutScrollSpeed;
            float _RadialDistortion;
            float _ZoomPunch;
            float4 _NoiseScale;
            float4 _NoiseSpeed;
            float _NoiseStrength;
            float _LineCount;
            float _LineStrength;
            float _LineThickness;
            float _GrainStrength;
            float4 _FlashColor;
            float _FlashStrength;

            float RadialMask(float2 uv, float2 center, float radius, float feather, float hardness)
            {
                float dist = length(uv - center);
                float softness = max(feather, 0.0001);
                float mask = 1.0 - smoothstep(radius - softness, radius + softness, dist);
                return pow(saturate(mask), max(hardness, 0.01));
            }

            float SceneLuma(float3 color)
            {
                return dot(color, float3(0.299, 0.587, 0.114));
            }

            float MapLuminance(float luma, float flipValue)
            {
                float mapped;
                if (_LuminanceFeather <= 0.00001)
                {
                    mapped = luma >= _LuminanceThreshold ? 1.0 : 0.0;
                }
                else
                {
                    mapped = smoothstep(_LuminanceThreshold, _LuminanceThreshold + _LuminanceFeather, luma);
                }

                return flipValue >= 0.5 ? (1.0 - mapped) : mapped;
            }

            float3 PosterizeLuma(float luma, float flipValue)
            {
                float mapped = MapLuminance(luma, flipValue);
                return lerp(_TargetObjectColor.rgb, _BackgroundColor.rgb, mapped);
            }

            float3 ApplyVefectsPosterize(float3 scene, float2 uv)
            {
                float targetMask = 0.0;
                if (_UseTargetMask > 0.5)
                {
                    targetMask = SAMPLE_TEXTURE2D_X(_TargetMask, sampler_TargetMask, uv).r;
                }

                float3 poster;
                if (_UseTargetMask > 0.5)
                {
                    // Masked mode: flat region colors — target object vs fullscreen background.
                    poster = lerp(_BackgroundColor.rgb, _TargetObjectColor.rgb, saturate(targetMask));
                }
                else
                {
                    // Fullscreen mode: luminance crush between the two impact colors.
                    float luma = SceneLuma(scene);
                    poster = PosterizeLuma(luma, _ScreenFlip);
                }

                return lerp(scene, poster, saturate(_Intensity));
            }

            float3 ApplyContrast(float3 color, float contrast)
            {
                float t = 0.5 * (1.0 - contrast);
                return saturate(color * contrast + t);
            }

            float3 ApplySaturation(float3 color, float saturation)
            {
                float luma = SceneLuma(color);
                return lerp(luma.xxx, color, saturation);
            }

            float Hash21(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float SketchLines(float2 uv, float2 center, float count, float thickness, float strength)
            {
                float2 delta = uv - center;
                float angle = atan2(delta.y, delta.x);
                float radial = length(delta);
                float spokes = abs(sin(angle * count));
                float sketchLine = smoothstep(1.0 - thickness * 80.0, 1.0, spokes);
                float fade = saturate(1.0 - radial * 1.15);
                return sketchLine * fade * strength;
            }

            float3 ApplyGradedEffect(float3 scene, float2 uv, float2 center, float effectWeight)
            {
                float2 toCenter = uv - center;
                float2 noisePan = _Time.y * _NoiseSpeed.xy;
                float noise = 0.5;

                if (_NoiseStrength > 0.001)
                {
                    float2 noiseUv = uv * _NoiseScale.xy + noisePan;
                    noise = SAMPLE_TEXTURE2D(_NoiseTexture, sampler_NoiseTexture, noiseUv).r;
                    noise = noise * 2.0 - 1.0;
                }

                float2 distortedUv = uv
                    + normalize(toCenter + 1e-5) * (_RadialDistortion * effectWeight)
                    + noise * _NoiseStrength * 0.01 * effectWeight;

                distortedUv = lerp(distortedUv, center + toCenter * (1.0 - _ZoomPunch * effectWeight), effectWeight * 0.5);

                float3 graded = ApplyContrast(scene * _Brightness, lerp(1.0, _Contrast, effectWeight));
                graded = ApplySaturation(graded, lerp(1.0, _Saturation, effectWeight));
                graded = lerp(graded, 1.0 - graded, _Invert * effectWeight);
                graded = lerp(graded, graded * _TintColor.rgb, _TintStrength * effectWeight);
                graded = lerp(graded, _OverlayColor.rgb, _OverlayStrength * effectWeight);

                if (_LutStrength > 0.001)
                {
                    float lutU = saturate(SceneLuma(graded));
                    lutU = frac(lutU + _LutOffset + _Time.y * _LutScrollSpeed);
                    float3 lutSample = SAMPLE_TEXTURE2D(_ColorLut, sampler_ColorLut, float2(lutU, 0.5)).rgb;
                    graded = lerp(graded, lutSample, _LutStrength * effectWeight);
                }

                float lines = SketchLines(uv, center, _LineCount, _LineThickness, _LineStrength);
                float grain = (Hash21(uv * _ScreenParams.xy + _Time.y) - 0.5) * _GrainStrength;
                graded = saturate(graded - lines * effectWeight + grain * effectWeight);
                graded = lerp(graded, _FlashColor.rgb, _FlashStrength * effectWeight);

                return graded;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 center = _FocusCenter;
                float3 scene = SAMPLE_TEXTURE2D_X(_SourceTexture, sampler_LinearClamp, uv).rgb;

                if (_Style < 0.5)
                {
                    return half4(ApplyVefectsPosterize(scene, uv), 1.0);
                }

                float focusMask = RadialMask(uv, center, _RadialRadius, _RadialFeather, _RadialHardness);
                float gradedWeight = focusMask * _Intensity;
                float3 graded = ApplyGradedEffect(scene, uv, center, gradedWeight);
                return half4(lerp(scene, graded, gradedWeight), 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
