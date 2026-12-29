Shader "Stylized/Anime Air Distortion"
{
    Properties
    {
        [NoScaleOffset] _FlowTex("Seamless Flow Normal (RG) + Noise (B) + Wisp (A)", 2D) = "bump" {}
        _Mode("Mode (0=Radial Shockwave Ring, 1=Turbulent Thermal/Dash Haze)", Range(0, 1)) = 0.0
        _DistortionStrength("Screen UV Distortion Strength", Range(0.0, 0.16)) = 0.048
        _DefaultRadius("Preview / Fallback Radial Progress (0..1)", Range(0.0, 1.0)) = 0.55
        _DefaultThickness("Preview / Fallback Ring Thickness", Range(0.02, 0.45)) = 0.16
        _AirRimColor("Subtle Air-Rim Highlight Tint", Color) = (0.95, 0.98, 1.0, 1.0)
        _AirRimIntensity("Subtle Air-Rim Peak Glint (0..0.25)", Range(0.0, 0.25)) = 0.065
        _MistAlpha("Thermal Haze Subtle White Mist (Mode 1)", Range(0.0, 0.22)) = 0.09
        _TileUV("Turbulence Noise Tiling (XY)", Vector) = (1.6, 1.8, 0.0, 0.0)
        _ScrollSpeed("Vertical / Flow Scroll Speed (XY)", Vector) = (0.12, -1.85, 0.0, 0.0)
        _ChromaticSplit("Subtle Chromatic Edge Fringing", Range(0.0, 0.35)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeAirDistortionForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_FlowTex);
            SAMPLER(sampler_FlowTex);

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                float _DistortionStrength;
                float _DefaultRadius;
                float _DefaultThickness;
                half4 _AirRimColor;
                float _AirRimIntensity;
                float _MistAlpha;
                float4 _TileUV;
                float4 _ScrollSpeed;
                float _ChromaticSplit;
            CBUFFER_END

            // Shuriken Custom Vertex Streams:
            //   Position (POSITION) | Color (COLOR) | UV (TEXCOORD0.xy) | Custom1.xyzw (TEXCOORD1.xyzw)
            //   Custom1.x = Radial Wave Progress (0 -> 1)
            //   Custom1.y = Ring Thickness (Mode 0) or Haze Softness (Mode 1)
            //   Custom1.z = Distortion Amplitude Multiplier (0 -> 1)
            //   Custom1.w = Per-particle random phase seed
            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 custom1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 customData : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.customData = input.custom1;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float vAlpha = saturate((float)input.color.a);
                if (vAlpha <= 0.001)
                {
                    discard;
                }

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 centered = input.uv - 0.5;
                float d = length(centered) * 2.0;

                // Graceful fallback when previewed on a raw mesh/quad without Custom1 vertex streams
                float hasCustom = step(0.0001, abs(input.customData.x) + abs(input.customData.y) + abs(input.customData.z));
                float radius = lerp(_DefaultRadius, saturate(input.customData.x), hasCustom);
                float thickness = max(0.02, lerp(_DefaultThickness, max(0.02, input.customData.y), hasCustom));
                float ampMul = lerp(1.0, saturate(input.customData.z), hasCustom);
                float seed = input.customData.w;

                float2 offsetUV = float2(0.0, 0.0);
                float mask = 0.0;
                float airGlint = 0.0;

                if (_Mode < 0.5)
                {
                    // Mode 0: Radial Screen-Space Shockwave Ring (Punch Impact 00:02, 00:13)
                    float edgeKill = 1.0 - smoothstep(0.90, 1.0, d);
                    float inner = smoothstep(radius - thickness, radius, d);
                    float outer = 1.0 - smoothstep(radius, radius + thickness, d);
                    float ring = inner * outer * edgeKill;

                    // Subtle flow ripple along the shockwave ring so refracted lines bend organically
                    float2 flowUV = input.uv * _TileUV.xy + float2(seed * 1.7, -_Time.y * 0.6);
                    float4 flowSample = SAMPLE_TEXTURE2D(_FlowTex, sampler_FlowTex, flowUV);
                    float2 turb = (flowSample.rg - 0.5) * 0.25;

                    float2 radialDir = d > 1e-4 ? (centered / (d * 0.5)) : float2(0.0, 0.0);
                    offsetUV = (radialDir + turb) * (ring * _DistortionStrength * ampMul * vAlpha);
                    mask = saturate(ring * 1.85) * vAlpha;

                    // Subtle optional +0.04..0.08 white Fresnel/crest rim strictly on the peak of the wave
                    float peak = pow(saturate(ring * 4.0), 1.6);
                    airGlint = peak * _AirRimIntensity * ampMul * vAlpha;
                }
                else
                {
                    // Mode 1: Rising Thermal Air Haze / Dash Wake Turbulence (Plate 1 [2], 00:08)
                    float ovalMask = (1.0 - smoothstep(0.28, 0.96, d));
                    float vertFade = smoothstep(0.02, 0.22, input.uv.y) * (1.0 - smoothstep(0.70, 0.99, input.uv.y));
                    float plume = ovalMask * vertFade;

                    float2 flowUV1 = input.uv * _TileUV.xy + _ScrollSpeed.xy * _Time.y + float2(seed * 2.3, seed * 1.1);
                    float2 flowUV2 = input.uv * (_TileUV.xy * 1.65) + (_ScrollSpeed.xy * 1.35) * _Time.y - float2(seed * 1.3, 0.0);
                    float4 s1 = SAMPLE_TEXTURE2D(_FlowTex, sampler_FlowTex, flowUV1);
                    float4 s2 = SAMPLE_TEXTURE2D(_FlowTex, sampler_FlowTex, flowUV2);

                    float2 nrm = ((s1.rg - 0.5) + (s2.rg - 0.5) * 0.65) * 1.35;
                    offsetUV = nrm * (plume * _DistortionStrength * ampMul * vAlpha);
                    mask = saturate(plume * 1.35) * vAlpha;

                    // Ultra-faint rising kinetic steam/air shimmer (alpha ~0.08-0.12)
                    float wisp = saturate(s1.a * 0.65 + s2.a * 0.45);
                    airGlint = plume * wisp * _MistAlpha * vAlpha;
                }

                if (mask <= 0.002 && airGlint <= 0.002)
                {
                    discard;
                }

                // Sample URP _CameraOpaqueTexture with subtle chromatic edge split for crisp anime pressure
                float2 uvBase = clamp(screenUV + offsetUV, float2(0.001, 0.001), float2(0.999, 0.999));
                float3 refracted;
                if (_ChromaticSplit > 0.005)
                {
                    float2 uvR = clamp(screenUV + offsetUV * (1.0 + _ChromaticSplit), float2(0.001, 0.001), float2(0.999, 0.999));
                    float2 uvB = clamp(screenUV + offsetUV * (1.0 - _ChromaticSplit), float2(0.001, 0.001), float2(0.999, 0.999));
                    refracted.r = SampleSceneColor(uvR).r;
                    refracted.g = SampleSceneColor(uvBase).g;
                    refracted.b = SampleSceneColor(uvB).b;
                }
                else
                {
                    refracted = SampleSceneColor(uvBase);
                }

                float3 finalCol = lerp(refracted, _AirRimColor.rgb, saturate(airGlint));
                float outAlpha = saturate(max(mask, airGlint));
                return half4((half3)finalCol, (half)outAlpha);
            }
            ENDHLSL
        }
    }
}
