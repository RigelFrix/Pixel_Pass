Shader "Stylized/Anime Cel Ring Outline"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Authored SDF Mask (R=SDF, G=Erode, B=InnerAccent, A=Mask)", 2D) = "white" {}
        _Mode("Mode (0=Asymmetric Radial Ring, 1=Cel Ground Dash Wake)", Range(0, 1)) = 0.0
        [HDR] _CoreColor("Pure Cel Fill Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _OutlineColor("Crisp Ink Outline Color", Color) = (0.04, 0.045, 0.06, 1.0)
        _OutlineWidth("Ink Outline Width (SDF units)", Range(0.02, 0.34)) = 0.13
        _MinPixelOutline("Minimum Screen-Space Outline (px)", Range(0.5, 3.5)) = 1.6
        _InnerAccentStrength("Secondary Inner Echo Ring Weight (Mode 0)", Range(0.0, 1.0)) = 0.55
        _DefaultReveal("Preview / Fallback Reveal (0..1)", Range(0.0, 1.0)) = 1.0
        _DefaultErosion("Preview / Fallback Erosion (0..1)", Range(0.0, 1.0)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeCelRingOutlineForward"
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                half4 _CoreColor;
                half4 _OutlineColor;
                float _OutlineWidth;
                float _MinPixelOutline;
                float _InnerAccentStrength;
                float _DefaultReveal;
                float _DefaultErosion;
            CBUFFER_END

            // Shuriken Custom Vertex Streams:
            //   Position (POSITION) | Color (COLOR) | UV (TEXCOORD0.xy) | Custom1.xyzw (TEXCOORD1.xyzw)
            //   Custom1.x = Head Reveal (0 -> 1)
            //   Custom1.y = Cel Arc / Tail-to-Tip Erosion (0 -> 1)
            //   Custom1.z = Outline Width Multiplier (default 1)
            //   Custom1.w = Random UV rotation seed (Mode 0)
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

            float2 RotateUV(float2 uv, float angleRad)
            {
                float2 p = uv - 0.5;
                float s = sin(angleRad);
                float c = cos(angleRad);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c) + 0.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float vAlpha = saturate((float)input.color.a);
                if (vAlpha <= 0.005)
                {
                    discard;
                }

                float hasCustom = step(0.0001, abs(input.customData.x) + abs(input.customData.y) + abs(input.customData.z));
                float reveal = lerp(_DefaultReveal, saturate(input.customData.x), hasCustom);
                float erosion = lerp(_DefaultErosion, saturate(input.customData.y), hasCustom);
                float outlineScale = lerp(1.0, max(0.35, input.customData.z), hasCustom);
                float seed = input.customData.w;

                if (_Mode < 0.5)
                {
                    // Mode 0: Asymmetric Ink-Outlined Radial Shockwave Ring (Plate 2)
                    // Rotate each ring by per-particle seed so concentric rings never align identically!
                    float2 sampleUV = RotateUV(input.uv, seed * 6.2831853);
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUV);

                    float mainSdf = tex.r;
                    float breakMask = tex.g;
                    float innerSdf = tex.b * _InnerAccentStrength;
                    float field = max(mainSdf, innerSdf);

                    // As erosion climbs 0 -> 1, raise silhouette threshold so thick white band thins down
                    // to razor-thin broken anime ink arcs (Plate 2 14.85s -> 15.18s) before vanishing cleanly!
                    float angularClip = lerp(0.0, 0.58, erosion) * (1.0 - breakMask * 0.72);
                    float outerEdge = 0.44 + erosion * 0.44 + angularClip * 0.35;

                    float aa = max(fwidth(field), 0.004);
                    float pxOutline = aa * _MinPixelOutline;
                    float outlineBand = max(_OutlineWidth * outlineScale * lerp(1.0, 0.65, erosion), pxOutline);

                    // Outer silhouette includes crisp black ink contour; inner core shrinks faster into white hairlines
                    float outerAlpha = smoothstep(outerEdge - aa, outerEdge + aa, field);
                    float whiteThreshold = outerEdge + outlineBand;
                    float coreFill = smoothstep(whiteThreshold - aa, whiteThreshold + aa, field);

                    // Late-life thin broken ink-arc preservation right before final clip
                    float finalAlpha = outerAlpha * step(0.02, 1.0 - erosion * 0.98) * vAlpha;
                    if (finalAlpha <= 0.01)
                    {
                        discard;
                    }

                    float3 col = lerp(_OutlineColor.rgb, _CoreColor.rgb * (float3)input.color.rgb, coreFill);
                    return half4((half3)col, (half)finalAlpha);
                }
                else
                {
                    // Mode 1: Cel-Shaded Ground Dash Wake (Plate 2 [C], Plate 3 1.64s-2.50s)
                    // R = SDF centered at 0.5, G = tail-to-tip stepped dissolve gradient (0=rear tail, 1=front tip)
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                    float sdf = tex.r;
                    float dissolve = tex.g;

                    // Unzip forward along travel path (u=1 tail -> u=0 front tip) via Custom1.x
                    float unzipField = (1.0 - input.uv.x) + (reveal * 1.15 - 0.10);
                    float revealSdf = saturate(unzipField * 1.6);

                    // Tail-to-tip cel erosion via Custom1.y (hard stepped, zero blurry fade)
                    float erodeSdf = saturate(0.5 + (dissolve - erosion * 1.08) * 2.4);

                    float combined = min(sdf, min(revealSdf, erodeSdf));
                    float aa = max(fwidth(combined), 0.0035);
                    float outlineBand = max(_OutlineWidth * outlineScale, aa * _MinPixelOutline * 1.25);

                    float outerAlpha = smoothstep(0.50 - aa, 0.50 + aa, combined) * vAlpha;
                    if (outerAlpha <= 0.01)
                    {
                        discard;
                    }

                    float coreFill = smoothstep(0.50 + outlineBand - aa, 0.50 + outlineBand + aa, combined);
                    float3 col = lerp(_OutlineColor.rgb, _CoreColor.rgb * (float3)input.color.rgb, coreFill);
                    return half4((half3)col, (half)outerAlpha);
                }
            }
            ENDHLSL
        }
    }
}
