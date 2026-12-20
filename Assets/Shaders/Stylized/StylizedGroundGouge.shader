Shader "Stylized/Ground Gouge"
{
    Properties
    {
        _TrenchColor("Deep Excavated Crater Core", Color) = (0.10, 0.095, 0.09, 0.94)
        _WallColor("Scraped Subsoil & Drag Grooves", Color) = (0.22, 0.20, 0.18, 0.90)
        _RimColor("Fractured Crater Edge Dust", Color) = (0.36, 0.34, 0.31, 0.78)
        _Opacity("Opacity", Range(0, 1)) = 0.94
        _Fade("Strip Fade (1=Fresh, 0=Gone)", Range(0, 1)) = 1.0
        _Seed("Strip Seed", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardCraterBed"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TrenchColor;
                half4 _WallColor;
                half4 _RimColor;
                float _Opacity;
                float _Fade;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                half4 color : COLOR;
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
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.uv1 = IN.uv1;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float stripFade = saturate(_Fade);
                float pressure = saturate((float)IN.color.r);
                float endFade = saturate((float)IN.color.a);
                if (_Opacity <= 0.004 || stripFade <= 0.004 || pressure <= 0.004 || endFade <= 0.004)
                {
                    discard;
                }

                // uv.x = distance plowed along terrain (meters); uv.y = 0..1 across crater width
                // uv1.y = cavityMask (1 = excavated center bed, 0 = outer fractured rim under lifted cubes)
                float distM = IN.uv.x;
                float uvAcross = IN.uv.y;
                float across = abs(uvAcross - 0.5) * 2.0;
                float cavity = saturate(IN.uv1.y);
                float seed = _Seed + (float)IN.color.b * 41.0;

                // Angular fractured crater edge & rubble texture anchored strictly to furrow distance
                float sideId = uvAcross < 0.5 ? 2.3 : 7.1;
                float edgeCoarse = noise2D(float2(distM * 1.45 + seed * 1.13, sideId + seed * 0.37));
                float crackCoarse = noise2D(float2(distM * 2.80 + seed * 0.71, uvAcross * 9.0 + seed * 0.43));
                float crackFine = noise2D(float2(distM * 6.40 - seed * 1.67, uvAcross * 18.0 - seed * 0.89));
                float rubbleGrain = crackCoarse * 0.58 + crackFine * 0.42;

                // Lengthwise heavy drag scrape grooves inside the dark excavated crater bed
                float dragA = noise2D(float2(distM * 0.55 + seed * 0.91, uvAcross * 15.0 + seed * 0.29));
                float dragB = noise2D(float2(distM * 2.10 - seed * 1.19, uvAcross * 28.0));
                float dragGrooves = dragA * 0.62 + dragB * 0.38;

                // Dark crater interior transitioning to rough fractured rim around the lifted ground cube bases
                float coreMask = smoothstep(0.35, 0.88, cavity);
                half3 bedColor = lerp(_TrenchColor.rgb, _WallColor.rgb, (half)saturate(dragGrooves * 1.10 - 0.16));
                half3 rimColor = lerp(_WallColor.rgb, _RimColor.rgb, (half)saturate(rubbleGrain * 1.15 - 0.12));
                half3 finalRgb = lerp(rimColor, bedColor, (half)coreMask);

                // Crisp fracture cracks cutting across the crater bed
                float crackLine = smoothstep(0.22, 0.05, rubbleGrain) * (0.28 + 0.18 * coreMask);
                finalRgb *= (half)(1.0 - crackLine);

                // Jagged outer edge feathering seamlessly under & outside the lifted ground cubes (zero hard mesh seam)
                float roughOuter = across + ((edgeCoarse * 0.62 + crackFine * 0.38) - 0.5) * 0.24;
                float outerMask = (1.0 - smoothstep(0.74, 0.98, roughOuter)) * (1.0 - smoothstep(0.96, 1.00, across));

                // Soft feathered entry & front crater ends
                float endMask = smoothstep(0.05, 0.52, endFade + (rubbleGrain - 0.5) * 0.20) * smoothstep(0.0, 0.08, endFade);

                // Gradual dusty erosion during fadeout
                float fadeThresh = lerp(1.02, 0.0, stripFade);
                float fadeMask = smoothstep(fadeThresh - 0.24, fadeThresh + 0.18, rubbleGrain * 0.55 + (1.0 - across * 0.55) * 0.52);

                float zoneAlpha = lerp(_RimColor.a, _TrenchColor.a, coreMask);
                float alpha = outerMask * endMask * fadeMask * zoneAlpha * saturate(0.55 + pressure * 0.45) * stripFade * _Opacity;

                clip(alpha - 0.02);
                return half4(finalRgb, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
