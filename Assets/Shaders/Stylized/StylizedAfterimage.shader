Shader "Stylized/Afterimage"
{
    Properties
    {
        [MainTexture] _BaseMap("Character Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Character Base Color", Color) = (1, 1, 1, 1)
        _CoreColor("Optional Core Tint", Color) = (1.0, 1.0, 1.0, 1.0)
        _RimColor("Rim Glow Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Desaturate("Color Faint / Desaturate", Range(0, 1)) = 0.35
        _ColorLift("Ghost Lightness Lift", Range(0, 0.75)) = 0.22
        _GlowIntensity("HDR Glow Intensity", Range(0.5, 6.0)) = 2.2
        _Alpha("Overall Opacity", Range(0, 1)) = 0.72
        _CoreFill("Core Fill Ratio", Range(0, 1)) = 0.78
        _RimPower("Rim Power", Range(0.5, 6.0)) = 2.0
        _Dissolve("Dissolve Progress", Range(0, 1)) = 0.0
        _DissolveDir("Dissolve World Axis", Vector) = (0, 1, 0, 0)
        _Seed("Seed", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+2"
            "IgnoreProjector" = "True"
        }

        // Single-pass fainted character-color afterimage with soft luminous Fresnel rim glow.
        // Drawn at Transparent+2 right after Stylized/Afterimage Depth (Transparent+1) so overlapping
        // character/wardrobe meshes resolve to one clean frontmost silhouette with zero double-blending.
        Pass
        {
            Name "AfterimageForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _CoreColor;
                half4 _RimColor;
                float _Desaturate;
                float _ColorLift;
                float _GlowIntensity;
                float _Alpha;
                float _CoreFill;
                float _RimPower;
                float _Dissolve;
                float4 _DissolveDir;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalVS = SafeNormalize(TransformWorldToViewDir(IN.normalWS, true));
                float3 viewDirVS = unity_OrthoParams.w > 0.5
                    ? float3(0.0, 0.0, 1.0)
                    : SafeNormalize(TransformWorldToViewDir(GetWorldSpaceNormalizeViewDir(IN.positionWS), true));
                float ndotv = saturate(abs(dot(normalVS, viewDirVS)));

                // Sample Niko's real surface texture/color and soften it into a fainted ethereal version
                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 rawAlbedo = texSample.rgb * _BaseColor.rgb;
                half luma = dot(rawAlbedo, half3(0.299h, 0.587h, 0.114h));
                half3 fainted = lerp(rawAlbedo, half3(luma, luma, luma), (half)saturate(_Desaturate));
                fainted = lerp(fainted, half3(1.0h, 1.0h, 1.0h), (half)saturate(_ColorLift));
                // Subtle stylized top-down form shading so limbs & folds remain legible
                half formShade = (half)lerp(0.86, 1.06, saturate(normalVS.y * 0.5 + 0.5));
                fainted *= formShade * _CoreColor.rgb;

                // Soft luminous Fresnel rim glow (neutral white / character-matched, zero blue wash)
                float fresnel = pow(1.0 - ndotv, max(0.5, _RimPower));
                float rimSoft = smoothstep(0.14, 0.74, fresnel);
                float rimHot = smoothstep(0.45, 0.88, fresnel);

                // Directional anime sliver dissolve during late release
                float3 axis = _DissolveDir.xyz;
                float axisLen = length(axis);
                axis = axisLen > 1e-4 ? (axis / axisLen) : float3(0.0, 1.0, 0.0);
                float3 sideRef = abs(axis.y) > 0.9 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 sideAxis = normalize(cross(sideRef, axis));

                float along = dot(IN.positionWS, axis);
                float across = dot(IN.positionWS, sideAxis) + IN.positionWS.y * 0.65;
                float sliverNoise = noise2D(float2(along * 1.8 + _Seed, across * 9.5 - _Seed * 1.3));
                float threshold = saturate(_Dissolve);
                clip(sliverNoise - threshold * 0.96);

                // Subtle luminous edge along the dissolve cut
                float dissolveEdge = smoothstep(threshold * 0.96 + 0.16, threshold * 0.96, sliverNoise) * step(0.04, threshold);

                float glow = max(0.5, _GlowIntensity);
                float rimMix = saturate(rimSoft * 0.65 + rimHot * 0.35 + dissolveEdge * 0.45);
                half3 rimTarget = lerp(fainted, _RimColor.rgb, 0.68h);
                half3 baseRgb = lerp(fainted, rimTarget, (half)rimMix);
                float emissionBoost = lerp(1.04, glow, saturate(rimSoft * 0.68 + rimHot * 0.45 + dissolveEdge * 0.40));
                half3 hdrCol = baseRgb * (half)emissionBoost;

                float shapeOpacity = lerp(_CoreFill, 1.0, saturate(rimSoft * 0.75 + rimHot * 0.35));
                float finalAlpha = saturate(_Alpha * shapeOpacity * (1.0 + dissolveEdge * 0.20));
                clip(finalAlpha - 0.01);

                return half4(hdrCol, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
