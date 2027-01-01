Shader "Stylized/Slash Gilded Brush"
{
    Properties
    {
        [NoScaleOffset] _BrushMap("Stroke / hot paint / fragments / radiance", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex("Tileable brush grain", 2D) = "gray" {}
        _Grain("Bristle contrast", Range(0, 1.5)) = 1
        _RimWidth("Cutting edge width", Range(0.005, 0.08)) = 0.023
        _Flare("Tip glint", Range(0, 2)) = 1
        [PerRendererData] _Color("Attack tint", Color) = (1, 1, 1, 1)
        [PerRendererData] _HDRIntensity("Edge intensity", Float) = 3
        [PerRendererData] _Phase("Time in sweep durations", Float) = 0.65
        [PerRendererData] _Age("Age", Float) = 0.4
        [PerRendererData] _Sweep("Tip progress", Float) = 0.7
        [PerRendererData] _Seed("Grain offset", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "GildedBrush"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BrushMap);
            SAMPLER(sampler_BrushMap);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Age, _Phase, _Sweep, _Seed, _HDRIntensity;
                float _Grain, _RimWidth, _Flare;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.uv = uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // One swipe of paint translates along the arc. The leading point
                // and the fraying tail both travel, even at full brush width.
                float u = input.uv.x;
                float v = input.uv.y;
                float lag = _Sweep - u;
                float dry = smoothstep(0.65, 1.17, _Phase);
                float gate = smoothstep(0.0, 0.009, lag) * smoothstep(0.0, 0.013, u);
                float trail = smoothstep(0.0, 0.17, u + 0.012 - 0.08 * dry);
                float charge = smoothstep(0.01, 0.27, _Phase);
                float shatter = smoothstep(0.96, 1.24, _Phase);

                // Fine variation follows the moving brush. A second, stationary
                // sample catches and tears the fibres as the paint burns away.
                float2 uv = float2(lag, v);
                float streak = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex,
                    uv * float2(1.55, 6.8) + _Seed).r - 0.5;
                float grit = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex,
                    float2(3.8 * u, v * 12.0) + _Seed * 0.31).r - 0.5;
                float grain = _Grain * (streak * 0.68 + grit * 0.32);
                uv.y += 0.023 * grain + 0.012 * sin(17.0 * lag + _Seed) * smoothstep(0.0, 0.3, lag);
                float4 brush = SAMPLE_TEXTURE2D(_BrushMap, sampler_BrushMap, uv);
                // Overlap a longer, thinner bundle under the fan. The broad
                // bands stay connected even when projected down to a few pixels.
                float under = SAMPLE_TEXTURE2D(_BrushMap, sampler_BrushMap,
                    float2(uv.x * 0.83, uv.y * 1.12 - 0.036 + 0.018 * sin(12.0 * lag))).r;
                float coverage = saturate(brush.r * (1.12 + grain * 1.20) - dry * (0.15 - grain) - 0.065);
                coverage += (1.0 - coverage) * under * 0.69;
                float channels = smoothstep(0.05, 0.27, lag) * smoothstep(0.02, 0.26, -grain);
                coverage *= 1.0 - 0.46 * channels;
                float opacity = gate * trail * charge * (1.0 - shatter);
                float paint = coverage * opacity;
                float3 gold = _Color.rgb;
                float3 ivory = lerp(gold, 1.0.xxx, 0.68);
                float3 lit = lerp(gold * 0.73, ivory, 0.46 * coverage);
                float3 rgb = lit * paint;
                float energy = _HDRIntensity * opacity * (1.0 - 0.90 * dry);
                float hot = brush.g * smoothstep(0.0, 0.07, lag) * (1.0 - smoothstep(0.09, 0.17, lag));
                float halo = brush.a * smoothstep(0.0, 0.10, 1.0 - v) * (1.0 - 0.67 * channels);
                rgb += energy * (ivory * hot * _Flare * 0.72 + gold * halo * 0.088);

                // A fine glint precedes the solid flash and carries into the tip.
                float rimDist = (1.0 - v) * 0.70 - 0.10 - 0.052 * exp(-19 * lag) - 0.01 * sin(lag * 13);
                float aa = max(0.001, 0.5 * fwidth(rimDist));
                float lip = 1.0 - smoothstep(0.0, _RimWidth + aa, abs(rimDist));
                lip *= gate * trail * (1.0 - smoothstep(0.18, 0.48, lag));
                rgb += gold * lip * (1.0 - shatter) * (0.56 - 0.35 * dry);

                // Residual slivers live in the last part of the swing plane,
                // drift apart very slowly and outlast the bright stroke.
                float drift = max(0.0, _Phase - 1.0);
                float2 shardUV = float2(0.84 - u + drift * 0.012, v - drift * 0.039);
                float shards = SAMPLE_TEXTURE2D(_BrushMap, sampler_BrushMap, shardUV).b;
                float residual = smoothstep(0.88, 1.18, _Phase) * (1.0 - smoothstep(0.43, 0.99, _Age));
                float fleck = residual * saturate(shards * (0.79 + grain) - 0.065 - drift * 0.095);
                rgb += lerp(gold, ivory, shards) * fleck * 0.88;
                return half4(rgb, paint + fleck * 0.26) * _Color.a;
            }
            ENDHLSL
        }
    }
}
