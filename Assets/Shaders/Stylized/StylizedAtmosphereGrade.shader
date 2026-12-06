Shader "Stylized/Atmosphere Screen Grade"
{
    Properties
    {
        _SunSheenColor("Sun Sheen Color (#ffeec8)", Color) = (1.0, 0.933, 0.784, 1.0)
        _SunGlowColor("Sun Corner Glow (#ffd28c)", Color) = (1.0, 0.824, 0.549, 1.0)
        _BottomHazeColor("Cool Bottom Haze (#3278af)", Color) = (0.196, 0.471, 0.686, 1.0)
        _EdgeVignetteColor("Soft Edge Vignette (#14325a)", Color) = (0.078, 0.196, 0.353, 1.0)
        _SunSheenStrength("Diagonal Sun Sheen Strength", Range(0.0, 0.5)) = 0.028
        _SunGlowStrength("Sun Corner Warmth Strength", Range(0.0, 0.5)) = 0.032
        _BottomHazeStrength("Cool Bottom Haze Strength", Range(0.0, 0.5)) = 0.06
        _EdgeVignetteStrength("Soft Edge Vignette Strength", Range(0.0, 0.5)) = 0.11
        _GlobalOpacity("Global Grade Opacity", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+50"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        // Premultiplied alpha: allows simultaneous additive golden sun shafts + subtle dark edge/bottom tint in 1 pass
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "StylizedAtmosphereGrade"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _StylizedSkyParams; // (dawn, storm, heat, gold)
            float4 _StylizedSkyExtra;  // (sunX, rain, day, lightning)

            CBUFFER_START(UnityPerMaterial)
                half4 _SunSheenColor;
                half4 _SunGlowColor;
                half4 _BottomHazeColor;
                half4 _EdgeVignetteColor;
                half _SunSheenStrength;
                half _SunGlowStrength;
                half _BottomHazeStrength;
                half _EdgeVignetteStrength;
                half _GlobalOpacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv; // (0,0) bottom-left, (1,1) top-right

                half hasClimate = (_StylizedSkyParams.x + _StylizedSkyParams.y + _StylizedSkyParams.z + _StylizedSkyParams.w + _StylizedSkyExtra.z) > 0.001h ? 1.0h : 0.0h;
                half dawn = hasClimate > 0.5h ? saturate((half)_StylizedSkyParams.x) : 1.0h;
                half storm = hasClimate > 0.5h ? saturate((half)_StylizedSkyParams.y) : 0.0h;
                half heat = hasClimate > 0.5h ? saturate((half)_StylizedSkyParams.z) : 0.0h;
                half gold = hasClimate > 0.5h ? saturate((half)_StylizedSkyParams.w) : 0.0h;
                float sunX = hasClimate > 0.5h ? _StylizedSkyExtra.x : 0.18;

                // 1. Soft edge vignette + storm edge gloom (styles.css .world-vignette)
                float2 vDist = (uv - float2(0.5, 0.54)) / float2(0.65, 0.54);
                half edge = smoothstep(0.62h, 1.15h, (half)length(vDist));
                half vigAlpha = edge * (_EdgeVignetteStrength + storm * 0.24h);
                half3 tintCol = _EdgeVignetteColor.rgb;

                // 2. Soft cool haze toward the bottom edge (styles.css 60% -> 100% bottom)
                half bot = smoothstep(0.40h, 0.0h, (half)uv.y) * _BottomHazeStrength * dawn;
                half alpha = saturate(vigAlpha + bot * 0.65h);
                half3 premulRgb = tintCol * vigAlpha + _BottomHazeColor.rgb * (bot * 0.65h);

                // 3. Warm upper-left sun glow + subtle diagonal light shafts (styles.css .world-vignette::before / ::after)
                float2 sunOrigin = float2(sunX, 1.0);
                float2 dSun = (uv - sunOrigin) / float2(0.70, 0.62);
                half sunMask = smoothstep(0.95h, 0.0h, (half)length(dSun));
                half sunClear = dawn * (1.0h - storm * 0.78h);

                // Soft warm corner wash (additive glow: rgb > 0, alpha = 0 keeps shadows bright & airy)
                half glowAmt = sunMask * (_SunGlowStrength + gold * 0.08h) * sunClear;
                premulRgb += _SunGlowColor.rgb * glowAmt;

                // Diagonal 60-deg soft shafts (styles.css linear-gradient 60deg bands)
                half diag = (half)(uv.x * 0.866 + (1.0 - uv.y) * 0.5);
                half s1 = exp(-pow((diag - 0.34h) / 0.032h, 2.0h)) * 1.00h;
                half s2 = exp(-pow((diag - 0.47h) / 0.028h, 2.0h)) * 0.70h;
                half s3 = exp(-pow((diag - 0.57h) / 0.035h, 2.0h)) * 0.88h;
                half s4 = exp(-pow((diag - 0.71h) / 0.028h, 2.0h)) * 0.50h;
                half shafts = (s1 + s2 + s3 + s4) * sunMask * _SunSheenStrength * sunClear;
                premulRgb += _SunSheenColor.rgb * shafts;

                // 4. Heatwave subtle warm bottom lift
                if (heat > 0.01h)
                {
                    half heatBot = smoothstep(0.55h, 0.0h, (half)uv.y) * heat * 0.14h;
                    premulRgb += half3(1.0h, 0.68h, 0.34h) * heatBot;
                }

                return half4(premulRgb * _GlobalOpacity, alpha * _GlobalOpacity);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
