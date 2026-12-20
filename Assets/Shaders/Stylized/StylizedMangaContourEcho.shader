Shader "Stylized/Manga Contour Echo"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _AccentColor("Manga Accent Color", Color) = (0.24, 0.78, 1.0, 1.0)
        _InkColor("Manga Contour Ink", Color) = (0.05, 0.07, 0.14, 1.0)
        _MotionDirWS("Motion Direction WS", Vector) = (0, 0, 1, 0)
        _PivotWS("Echo Pivot WS", Vector) = (0, 1, 0, 2.1)
        _DeformParams("x=Stretch, y=SpikeAmp, z=ColorBlend, w=HatchStrength", Vector) = (0.30, 0.28, 0.48, 0.52)
        _AnimParams("x=AgeNorm, y=Opacity, z=Seed, w=StepPhase", Vector) = (0, 0.65, 1.0, 0.0)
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
            Name "MangaContourEcho"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _AccentColor;
                half4 _InkColor;
                float4 _MotionDirWS;
                float4 _PivotWS;
                float4 _DeformParams;
                float4 _AnimParams;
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
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half trailMask : TEXCOORD3;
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

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = SafeNormalize(TransformObjectToWorldNormal(IN.normalOS));

                float3 rawDir = _MotionDirWS.xyz;
                float lenSq = dot(rawDir, rawDir);
                float3 dirWS = lenSq > 1e-5 ? (rawDir * rsqrt(lenSq)) : float3(0.0, 0.0, 1.0);
                float3 refUp = abs(dirWS.y) > 0.90 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 latAxis = normalize(cross(refUp, dirWS));
                float3 upAxis = normalize(cross(dirWS, latAxis));

                float3 rel = posWS - _PivotWS.xyz;
                float along = dot(rel, dirWS);
                float ageNorm = saturate(_AnimParams.x);
                float stretch = _DeformParams.x * (0.75 + 0.55 * ageNorm);

                // Stretch trailing half backward along motion wake + inflate silhouette subtly
                float trailSide = smoothstep(0.15, -0.35, along / max(_PivotWS.w * 0.35, 0.25));
                float backAlign = smoothstep(-0.12, 0.70, dot(nWS, -dirWS));
                float stepped = floor(_AnimParams.w * 18.0) + _AnimParams.z;
                float2 perpCoord = float2(dot(rel, latAxis), dot(rel, upAxis));
                float spikeN = noise2D(perpCoord * 5.2 + float2(stepped * 2.1, -stepped * 1.6));
                float spike = smoothstep(0.30, 0.92, spikeN);
                spike *= spike;

                float pullLen = stretch * (0.28 + 0.85 * trailSide) * abs(min(along, 0.0))
                              + _DeformParams.y * backAlign * (0.22 + 0.95 * spike) * (0.8 + 0.5 * ageNorm);
                posWS -= dirWS * pullLen;
                posWS += nWS * (0.012 + 0.018 * backAlign);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.normalWS = (half3)nWS;
                OUT.trailMask = (half)saturate(max(backAlign, trailSide * 0.72));
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float ageNorm = saturate(_AnimParams.x);
                float opacity = saturate(_AnimParams.y);
                if (opacity <= 0.005 || ageNorm >= 0.995)
                {
                    discard;
                }

                float3 rawDir = _MotionDirWS.xyz;
                float lenSq = dot(rawDir, rawDir);
                float3 dirWS = lenSq > 1e-5 ? (rawDir * rsqrt(lenSq)) : float3(0.0, 0.0, 1.0);
                float3 refUp = abs(dirWS.y) > 0.90 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 latAxis = normalize(cross(refUp, dirWS));
                float3 upAxis = normalize(cross(dirWS, latAxis));

                float3 rel = IN.positionWS - _PivotWS.xyz;
                float seed = _AnimParams.z;
                float stepped = floor(_AnimParams.w * 18.0);

                // Sample Niko's actual albedo so echoes carry colorized manga tones, not generic monochrome ghosts
                half4 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                half3 viewDirWS = SafeNormalize((half3)GetWorldSpaceViewDir(IN.positionWS));
                half3 nWS = SafeNormalize(IN.normalWS);
                half ndotv = saturate(dot(nWS, viewDirWS));

                // Emphasize bold manga silhouette contour + directional hatched interior streaks
                half contourRim = smoothstep(0.18h, 0.72h, 1.0h - ndotv);
                half inkEdge = smoothstep(0.54h, 0.86h, 1.0h - ndotv);

                float perpSlice = dot(rel, latAxis) * 18.0 + dot(rel, upAxis) * 14.0 + seed * 3.1;
                float alongCoord = dot(rel, dirWS) * 3.6 - ageNorm * 4.5 + stepped * 0.6;
                float streakA = noise2D(float2(perpSlice, alongCoord));
                float streakB = noise2D(float2(perpSlice * 2.4 - seed, alongCoord * 1.9));
                float mangaLines = streakA * 0.65 + streakB * 0.35;

                // Slice interior cleanly into directional colorized manga bands while keeping the outer contour bold
                float hatchCut = lerp(0.28, 0.78, ageNorm);
                float interiorMask = smoothstep(hatchCut - 0.16, hatchCut + 0.18, mangaLines);
                float contourKeep = saturate((float)contourRim * 1.35 + (float)IN.trailMask * 0.35);

                half colorBlend = saturate((half)_DeformParams.z);
                half3 colorizedFill = lerp(texCol.rgb * 1.08h, _AccentColor.rgb * max(texCol.rgb * 0.85h + 0.32h, 0.45h), colorBlend);
                // Crisp dark manga ink border on outermost grazing silhouette & dark hatch ticks
                half hatchInk = (half)(smoothstep(0.68, 0.90, streakB) * saturate(_DeformParams.w));
                half3 finalCol = lerp(colorizedFill, _InkColor.rgb, saturate(inkEdge * 0.78h + hatchInk * 0.42h));
                // Subtle luminous edge accent right inside the ink contour
                finalCol += _AccentColor.rgb * (contourRim * (1.0h - inkEdge) * 0.28h);

                float alphaShape = max(interiorMask * 0.62, contourKeep * (0.48 + 0.52 * mangaLines));
                float fadeOut = 1.0 - smoothstep(0.25, 1.0, ageNorm);
                float alpha = alphaShape * fadeOut * opacity * (float)texCol.a;
                clip(alpha - 0.025);

                return half4(finalCol, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
