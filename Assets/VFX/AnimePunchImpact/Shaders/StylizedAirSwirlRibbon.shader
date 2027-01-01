Shader "Stylized/Anime Air Swirl Ribbon"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Authored Brush / Needle Mask (RGBA)", 2D) = "white" {}
        _Mode("Mode (0=Type B 360 Air Swirl Ribbon, 1=Velocity Pierce Needle / Spike)", Range(0, 1)) = 0.0
        [HDR] _CoreColor("Core Wind / Highlight Color", Color) = (0.98, 0.99, 1.0, 1.0)
        _EdgeColor("Outer Contour / Ink Tint", Color) = (0.08, 0.09, 0.12, 1.0)
        _Opacity("Max Airy Opacity (0.15-0.38 for Swirl)", Range(0.0, 1.0)) = 0.30
        _InkOutlineBlend("Ink Contour Weight (0=Airy White, 1=Bold Ink Rim)", Range(0.0, 1.0)) = 0.0
        _TileUV("Streak Tiling (XY)", Vector) = (3.5, 1.0, 0.0, 0.0)
        _ScrollSpeed("Longitudinal U Scroll Speed", Float) = 3.2
        _FresnelPower("Grazing Fresnel Soft Fade (Mode 0)", Range(0.2, 3.0)) = 0.85
        _DefaultErosion("Preview / Fallback Erosion (0..1)", Range(0.0, 1.0)) = 0.10
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend (5=SrcAlpha 1=One)", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend (10=OneMinusSrcAlpha 1=One)", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+45"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeAirSwirlRibbonForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                half4 _CoreColor;
                half4 _EdgeColor;
                float _Opacity;
                float _InkOutlineBlend;
                float4 _TileUV;
                float _ScrollSpeed;
                float _FresnelPower;
                float _DefaultErosion;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            // Shuriken Custom Vertex Streams:
            //   Position (POSITION) | Normal (NORMAL) | Color (COLOR) | UV (TEXCOORD0.xy) | Custom1.xyzw (TEXCOORD1.xyzw)
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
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
                float3 normalWS : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(posWS);
                output.color = input.color;
                output.uv = input.uv;
                output.customData = input.custom1;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(posWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float vAlpha = saturate((float)input.color.a);
                if (vAlpha <= 0.005)
                {
                    discard;
                }

                float hasCustom = step(0.0001, abs(input.customData.x) + abs(input.customData.y) + abs(input.customData.z));
                float erosion = lerp(_DefaultErosion, saturate(input.customData.y), hasCustom);
                float seed = input.customData.w;

                if (_Mode < 0.5)
                {
                    // Mode 0: Plate 1 Type B Translucent 360-deg Sweeping Air Swirl Ribbon
                    // Stretched longitudinal brush streaks scrolling along U with airy Fresnel feathering
                    // so the arena floor grid reads clearly through every layer (ZERO opaque solid fill!).
                    float2 scrollUV = float2(
                        input.uv.x * _TileUV.x - _Time.y * _ScrollSpeed + seed * 3.17,
                        input.uv.y * _TileUV.y
                    );
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, scrollUV);

                    float streak = tex.r;
                    float fineHighlight = tex.g;
                    float erodeNoise = tex.b;
                    float vTaper = tex.a;

                    // Soft head/tail ribbon arc fade along mesh U [0..1]
                    float uArcFade = smoothstep(0.0, 0.14, input.uv.x) * (1.0 - smoothstep(0.84, 1.0, input.uv.x));
                    // Grazing angle Fresnel feathering so open cylinder rim never shows hard polygon edges
                    float3 N = normalize(input.normalWS + float3(0.0, 1e-4, 0.0));
                    float3 V = normalize(input.viewDirWS + float3(0.0, 1e-4, 0.0));
                    float ndotv = abs(dot(N, V));
                    float fresnelSoft = pow(saturate(ndotv * 1.15), _FresnelPower);

                    // Stepped brush-streak erosion over lifetime via Custom1.y
                    float erodeMask = smoothstep(erosion - 0.14, erosion + 0.12, streak * 0.72 + erodeNoise * 0.35);
                    float alpha = saturate((streak + fineHighlight * 0.45) * erodeMask * vTaper * uArcFade * fresnelSoft * _Opacity * vAlpha);

                    if (alpha <= 0.006)
                    {
                        discard;
                    }

                    float3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(0.55 + fineHighlight * 0.45)) * (float3)input.color.rgb;
                    return half4((half3)col, (half)alpha);
                }
                else
                {
                    // Mode 1: Velocity-Aligned Punch Pierce Needles & Heavy Finisher Spikes
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                    float core = tex.r;
                    float outer = tex.g;
                    float tailGrad = tex.b;

                    // Erodes from tail to tip cleanly
                    float erodeMask = smoothstep(erosion * 0.92 - 0.08, erosion * 0.92 + 0.06, tailGrad + 0.08);
                    float shapeAlpha = outer * erodeMask * _Opacity * vAlpha;
                    if (shapeAlpha <= 0.01)
                    {
                        discard;
                    }

                    float3 tintedCore = _CoreColor.rgb * (float3)input.color.rgb;
                    float3 col = lerp(tintedCore, lerp(_EdgeColor.rgb, tintedCore, core), _InkOutlineBlend);
                    return half4((half3)col, (half)saturate(shapeAlpha));
                }
            }
            ENDHLSL
        }
    }
}
