Shader "Stylized/Sky Gradient"
{
    Properties
    {
        _TopColor("Day Sky Top (#6fb6ea)", Color) = (0.435, 0.714, 0.918, 1.0)
        _MidColor("Day Sky Mid (#9fd3f5)", Color) = (0.624, 0.827, 0.961, 1.0)
        _HorizonColor("Day Sky Horizon (#d8eefa)", Color) = (0.847, 0.933, 0.980, 1.0)
        _StormTopColor("Storm Sky Top (#1a2438)", Color) = (0.102, 0.141, 0.220, 1.0)
        _HeatMidColor("Heat Sky Mid (#c4a882)", Color) = (0.769, 0.659, 0.510, 1.0)
        _HeatHorizonColor("Heat Sky Horizon (#f0d9a8)", Color) = (0.941, 0.851, 0.659, 1.0)
        _NightColor("Night Sky (#07061c)", Color) = (0.027, 0.024, 0.110, 1.0)
        _SunGlowColor("Upper-Right Sun Halo (#ffecbe)", Color) = (1.0, 0.925, 0.745, 1.0)
        _CloudWispStrength("Soft Sky Cloud Wisps", Range(0.0, 1.0)) = 0.62
        _StarStrength("Night Stars Strength", Range(0.0, 1.5)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "StylizedSkyGradient"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Published by StylizedSceneLighting:
            // _StylizedSkyParams = (dawn, storm, heat, gold)
            // _StylizedSkyExtra  = (sunX, rain, day, lightning)
            float4 _StylizedSkyParams;
            float4 _StylizedSkyExtra;

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _MidColor;
                half4 _HorizonColor;
                half4 _StormTopColor;
                half4 _HeatMidColor;
                half4 _HeatHorizonColor;
                half4 _NightColor;
                half4 _SunGlowColor;
                half _CloudWispStrength;
                half _StarStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half RadialEllipse(float2 uv, float2 center, float2 radius)
            {
                float2 d = (uv - center) / max(radius, float2(1e-4, 1e-4));
                return saturate(1.0h - (half)length(d));
            }

            half StarDot(float2 uv, float2 center, float radius, float phase)
            {
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float2 d = uv - center;
                d.x *= aspect;
                float dist = length(d);
                float twinkle = 0.72 + 0.28 * sin(_Time.y * 2.1 + phase);
                return (half)(smoothstep(radius, radius * 0.2, dist) * twinkle);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Screen-space UV works identically on Orthographic and Perspective cameras!
                // uv.y = 0 at bottom, 1 at top.
                float2 uv = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                half yTop = saturate((half)(1.0 - uv.y)); // 0 at top, 1 at bottom (CSS linear-gradient 180deg)

                // Default to bright fair daylight when StylizedSceneLighting hasn't published yet
                half dawn = (_StylizedSkyParams.x + _StylizedSkyParams.y + _StylizedSkyParams.z + _StylizedSkyParams.w + _StylizedSkyExtra.z) > 0.001h
                    ? saturate((half)_StylizedSkyParams.x)
                    : 1.0h;
                half storm = saturate((half)_StylizedSkyParams.y);
                half heat = saturate((half)_StylizedSkyParams.z);
                half gold = saturate((half)_StylizedSkyParams.w);
                half rain = saturate((half)_StylizedSkyExtra.y);
                half lightning = saturate((half)_StylizedSkyExtra.w);

                // Exact styles.css .world-sky vertical gradient
                half3 cTop = lerp(_TopColor.rgb, _StormTopColor.rgb, storm * 0.70h);
                half3 cMid = lerp(_MidColor.rgb, _HeatMidColor.rgb, heat * 0.45h);
                cMid = lerp(cMid, _StormTopColor.rgb * 1.45h, storm * 0.45h);
                half3 cBot = lerp(_HorizonColor.rgb, _HeatHorizonColor.rgb, heat * 0.40h);
                cBot = lerp(cBot, half3(0.45h, 0.54h, 0.66h), storm * 0.45h);

                half3 sky = yTop < 0.48h
                    ? lerp(cTop, cMid, yTop / 0.48h)
                    : lerp(cMid, cBot, (yTop - 0.48h) / 0.52h);

                // Soft painted cloud wisps (styles.css radial-gradients at 14%/22%, 82%/14%, 70%/92%)
                half w1 = smoothstep(0.0h, 0.75h, RadialEllipse(uv, float2(0.14, 0.78), float2(0.32, 0.14))) * 0.62h;
                half w2 = smoothstep(0.0h, 0.75h, RadialEllipse(uv, float2(0.82, 0.86), float2(0.26, 0.11))) * 0.50h;
                half w3 = smoothstep(0.0h, 0.75h, RadialEllipse(uv, float2(0.70, 0.08), float2(0.36, 0.13))) * 0.44h;
                half cloudAlpha = saturate((w1 + w2 + w3) * _CloudWispStrength * (1.0h - storm * 0.65h));
                sky = lerp(sky, half3(1.0h, 1.0h, 1.0h), cloudAlpha * 0.65h);

                // Warm upper-right sun halo (styles.css 88% 4%)
                half sunHalo = smoothstep(0.0h, 0.85h, RadialEllipse(uv, float2(0.88, 0.96), float2(0.48, 0.32)));
                half sunAmt = (0.45h + gold * 0.35h) * (1.0h - storm * 0.80h);
                sky = lerp(sky, _SunGlowColor.rgb, saturate(sunHalo * sunAmt * 0.55h));

                // Faint cool wet storm veil in upper half
                half rainVeil = smoothstep(0.45h, 1.0h, (half)uv.y) * rain * 0.22h;
                sky *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.58h, 0.68h, 0.82h), rainVeil);

                // Night transition + twinkling stars (styles.css .world-sky::before / ::after)
                half nightAmt = 1.0h - dawn;
                sky = lerp(sky, _NightColor.rgb, nightAmt);

                if (nightAmt > 0.02h && _StarStrength > 0.01h)
                {
                    half stars = 0.0h;
                    stars += StarDot(uv, float2(0.12, 0.91), 0.0026, 0.4);
                    stars += StarDot(uv, float2(0.31, 0.84), 0.0020, 1.9);
                    stars += StarDot(uv, float2(0.54, 0.94), 0.0032, 3.1) * 1.15h;
                    stars += StarDot(uv, float2(0.72, 0.87), 0.0020, 4.7);
                    stars += StarDot(uv, float2(0.88, 0.79), 0.0026, 5.5);
                    stars += StarDot(uv, float2(0.06, 0.70), 0.0020, 2.3);
                    stars += StarDot(uv, float2(0.94, 0.64), 0.0020, 6.1);
                    sky += half3(1.0h, 0.96h, 0.84h) * (stars * nightAmt * _StarStrength);
                }

                // Storm lightning sky flash
                sky = lerp(sky, half3(0.86h, 0.92h, 1.0h), lightning * 0.55h);

                return half4(sky, 1.0h);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
