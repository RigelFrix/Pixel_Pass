Shader "Stylized/Impact Ring"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (1, 1, 1, 1)
        _LoColor("Shadow Color", Color) = (0.78, 0.86, 0.94, 1)
        _RimColor("Pressure Lip / Line Aura Accent", Color) = (0.62, 0.84, 1.0, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.86
        _Progress("Expansion Progress", Range(0, 1)) = 0.0
        _Thickness("Wave Band Thickness", Range(0.03, 0.30)) = 0.115
        _Seed("Seed", Float) = 1.0
        _Mode("Mode (0=Legacy Ring, 1=Flat Wave, 2=3D Calligraphic Radial Wave, 3=Connecting Impact Line)", Float) = 0.0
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
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HiColor;
                half4 _LoColor;
                half4 _RimColor;
                float _Alpha;
                float _Progress;
                float _Thickness;
                float _Seed;
                float _Mode;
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
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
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

            float fbm2D(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                UNITY_UNROLL
                for (int i = 0; i < 3; i++)
                {
                    v += a * noise2D(p);
                    p = p * 2.07 + 13.7;
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;

                // Mode 2 (Compact 3D Calligraphic Radial Smoke Wave): subtle organic radial brush swell
                // along circumference so the circular silhouette feels hand-swept rather than mechanical.
                if (_Mode >= 1.5 && _Mode < 2.5)
                {
                    float ang = IN.uv.x * 6.2831853;
                    float swirl = (noise2D(float2(cos(ang) * 2.4 + _Seed, sin(ang) * 2.4 - _Progress * 1.9)) - 0.5) * 0.045;
                    float crownWeight = 1.0 - abs(IN.uv.y * 2.0 - 1.0);
                    posOS.xy *= (1.0 + swirl * (0.40 + 0.60 * crownWeight));
                }

                float3 posWS = TransformObjectToWorld(posOS);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_Alpha <= 0.004)
                    discard;

                // =========================================================================
                // Mode 3: Directional Impact Connecting Line (Fist Contact -> Target Travel)
                // Sleek, restrained pure-white kinetic thread with delicate ice-blue outer aura,
                // tapering to a sharp needle at the contact point and softly flaring at the target.
                //   IN.uv.x = normalized distance along trajectory [0=contact, 1=target]
                //   IN.uv.y = cross-width coordinate [0..1]
                // =========================================================================
                if (_Mode >= 2.5)
                {
                    float prog = saturate(_Progress);
                    float along = saturate(IN.uv.x);
                    float across = abs(IN.uv.y * 2.0 - 1.0);

                    // Rapid outward draw from fist -> target, followed by crisp sweep-off dissolution
                    float headPos = saturate(smoothstep(0.0, 0.24, prog) * 1.05);
                    float tailPos = smoothstep(0.32, 1.0, prog) * 0.96;
                    float spanMask = smoothstep(tailPos - 0.14, tailPos + 0.08, along)
                                   * (1.0 - smoothstep(headPos - 0.10, headPos + 0.03, along));

                    // Tapered needle silhouette: sharp point at fist contact, sleek taut beam through air,
                    // subtle kinetic impact flare where the line reaches the launched target
                    float fistTaper = smoothstep(0.0, 0.14, along);
                    float targetEndFade = 1.0 - smoothstep(0.90, 1.0, along);
                    float targetNode = exp(-pow((along - 0.92) * 8.5, 2.0)) * (1.0 - prog * 0.45);

                    float widthEnv = lerp(0.32, 1.0, fistTaper) * lerp(1.08, 0.42, prog) + targetNode * 0.55;
                    float shimmer = (noise2D(float2(along * 9.0 - prog * 14.0 + _Seed, across * 3.0)) - 0.5) * 0.08;
                    float d = max(0.0, across + shimmer * across);

                    float coreW = max(0.05, 0.19 * widthEnv);
                    float auraW = max(0.18, 0.82 * widthEnv);

                    float coreLine = exp(-pow(d / coreW, 2.0) * 3.6);
                    float auraGlow = exp(-pow(d / auraW, 2.0) * 2.9) * (1.0 - smoothstep(0.76, 1.0, across));

                    float fadeEnv = smoothstep(0.0, 0.05, prog) * (1.0 - smoothstep(0.62, 1.0, prog));
                    float mask = saturate(coreLine * 1.05 + auraGlow * 0.62 + targetNode * auraGlow * 0.45) * spanMask * targetEndFade * fadeEnv;
                    float finalAlpha = mask * _Alpha;
                    clip(finalAlpha - 0.012);

                    // Crisp pure white core wrapped in subtle cool ice-blue aura (matching reference)
                    half3 auraCol = lerp(_RimColor.rgb, _HiColor.rgb, (half)0.28);
                    half3 col = lerp(auraCol, _HiColor.rgb, (half)saturate(coreLine * 1.15));
                    col = saturate(col + _HiColor.rgb * (half)(coreLine * 0.22));
                    return half4(col, (half)saturate(finalAlpha));
                }

                // =========================================================================
                // Mode 2: Compact 3D Calligraphic Radial Smoke Wave
                // Restrained, airy painterly white smoke-wind ring with asymmetric sweeping
                // brush thickness, fine parallel split strands, gentle wispy taper/break,
                // clear hollow center, and smooth 3D shell curvature for all camera angles.
                //   IN.uv.x = normalized angle around circumference [0..1]
                //   IN.uv.y = cross-section profile [0=rear wake, 0.5=outer crest, 1=front wake]
                // =========================================================================
                if (_Mode >= 1.5)
                {
                    float prog = saturate(_Progress);
                    float ang = IN.uv.x * 6.2831853;
                    float s = IN.uv.y * 2.0 - 1.0; // -1..+1 across curved 3D shell
                    float absS = abs(s);

                    // Gentle tangential smoke swirl & multi-scale airy wisp variation
                    float swirlAng = ang + prog * 1.10;
                    float2 ringDir = float2(cos(swirlAng), sin(swirlAng));
                    float smokeCoarse = fbm2D(ringDir * 2.35 + float2(_Seed * 1.17, -_Seed * 0.73) - prog * 0.50);
                    float smokeFine   = noise2D(ringDir * 6.8 + float2(s * 2.4, _Seed * 2.1 - prog * 1.6));

                    // Asymmetric calligraphic brush envelope: one bold sweeping crescent (~230 deg)
                    // tapering gracefully into a wispy airy break on the opposite side (NOT a uniform tube!)
                    float mainArc = 0.5 + 0.5 * cos(ang + _Seed * 2.3 + prog * 0.70);
                    float subArc  = 0.5 + 0.5 * cos(ang * 2.0 - _Seed * 1.6 - prog * 0.45);
                    float brushWeight = saturate(0.22 + pow(mainArc, 0.72) * 0.74 + subArc * 0.22);
                    // Airy natural wispy gap where brush tail tapers thin (especially as wave matures)
                    float tailOpen = smoothstep(lerp(0.06, 0.34, prog), lerp(0.32, 0.62, prog), brushWeight + (smokeCoarse - 0.42) * 0.42);

                    // Inspector _Thickness controls effective cross-section width cleanly
                    float thickMul = clamp(_Thickness / 0.115, 0.55, 1.85);
                    float localBand = lerp(0.46, 1.05, brushWeight) * lerp(0.84, 1.20, saturate((thickMul - 0.55) / 1.30));
                    float normS = absS / max(0.28, localBand);

                    // Smooth zero-seam edge feathering at both wake lips (|s| -> 1)
                    float edgeFeather = 1.0 - smoothstep(0.68, 0.99, absS);

                    // Sleek parallel brush-bristle / split wind-smoke filaments along the sweeping arc!
                    float strandCenter = (smokeCoarse - 0.50) * 0.28;
                    float mainStroke = (1.0 - smoothstep(0.08, 0.72, abs(s - strandCenter) / max(0.32, localBand))) * edgeFeather;
                    float splitStrandA = (1.0 - smoothstep(0.03, 0.22, abs(absS - (0.48 + (smokeFine - 0.5) * 0.16))))
                                       * edgeFeather * smoothstep(0.28, 0.78, brushWeight) * 0.68;
                    float wispyVeil = (1.0 - smoothstep(0.15, 1.05, normS)) * edgeFeather * smoothstep(0.32, 0.76, smokeCoarse * 0.70 + smokeFine * 0.30) * 0.52;

                    // Crisp bright sweeping crest line right along the main brush stroke
                    float crestRidge = (1.0 - smoothstep(0.0, 0.22 * lerp(1.10, 0.76, prog), abs(s - strandCenter))) * edgeFeather * smoothstep(0.18, 0.65, brushWeight);

                    // 3D curved-shell Fresnel readability for oblique and 90-degree side camera angles
                    float3 nWS = normalize(IN.normalWS);
                    float3 vWS = normalize(IN.viewDirWS);
                    float ndotv = abs(dot(nWS, vWS));
                    float fresnelRim = pow(saturate(1.0 - ndotv), 1.55);

                    float strokeShape = saturate(mainStroke * 0.76 + splitStrandA + wispyVeil + crestRidge * 0.34);
                    // Organic airy smoke erosion in final third of lifetime
                    float erodeClip = lerp(0.04, 0.56, smoothstep(0.40, 1.0, prog));
                    float erodeMask = smoothstep(erodeClip, erodeClip + 0.22, smokeCoarse * 0.62 + smokeFine * 0.38 + mainStroke * 0.34);

                    float combined = saturate(strokeShape * tailOpen * erodeMask * lerp(0.86, 1.18, fresnelRim));
                    float finalAlpha = combined * _Alpha;
                    clip(finalAlpha - 0.015);

                    // Clean, luminous white painterly smoke palette with subtle cool silver-ice outer whisper
                    half3 softEdgeCol = lerp(_LoColor.rgb, _RimColor.rgb, (half)0.32);
                    half3 col = lerp(softEdgeCol, _HiColor.rgb, (half)saturate(crestRidge * 0.85 + mainStroke * 0.58 + fresnelRim * 0.35));
                    col = saturate(col + _HiColor.rgb * (half)(crestRidge * 0.12 * (1.0 - prog * 0.5)));
                    return half4(col, (half)saturate(finalAlpha));
                }

                float2 p = (IN.uv - 0.5) * 2.0;
                float r = length(p);
                clip(1.0 - r);

                float ang = atan2(p.y, p.x);

                // Mode 1: Flat circular wave fallback
                if (_Mode >= 0.5)
                {
                    float shimmer = (noise2D(float2(cos(ang) * 3.0 + _Seed, sin(ang) * 3.0 - _Progress * 2.2)) - 0.5) * 0.022;
                    float crestR = lerp(0.16, 0.90, _Progress) + shimmer;
                    float bandW = max(0.04, _Thickness * lerp(1.18, 0.76, _Progress));

                    float dr = r - crestR;
                    float outerEdge = 1.0 - smoothstep(0.0, bandW * 0.34, max(0.0, dr));
                    float innerWake = 1.0 - smoothstep(0.0, bandW * 1.12, max(0.0, -dr));
                    float primaryMask = outerEdge * innerWake;

                    float crestLine = 1.0 - smoothstep(0.0, bandW * 0.24, abs(dr));

                    float rippleR = max(0.06, crestR - bandW * 1.25);
                    float rippleBand = (1.0 - smoothstep(0.0, bandW * 0.38, abs(r - rippleR))) * 0.42 * (1.0 - _Progress * 0.55);

                    float combined = saturate(primaryMask * 0.88 + crestLine * 0.38 + rippleBand);
                    float finalAlpha = combined * _Alpha;
                    clip(finalAlpha - 0.015);

                    half3 shoulderCol = lerp(_LoColor.rgb, _RimColor.rgb, (half)0.55);
                    half3 col = lerp(shoulderCol, _HiColor.rgb, (half)saturate(crestLine * 0.88 + primaryMask * 0.35));
                    col += _HiColor.rgb * (half)(crestLine * 0.16 * (1.0 - _Progress * 0.5));
                    return half4(col, (half)saturate(finalAlpha));
                }

                // Mode 0: Legacy eroded impact ring
                float wobble = noise2D(float2(cos(ang) * 2.6 + _Seed, sin(ang) * 2.6 - _Seed)) * 0.14;
                float radius = lerp(0.22, 0.88, _Progress) + wobble * (0.4 + 0.6 * _Progress);
                float width = lerp(0.18, 0.05, _Progress);
                float dist = abs(r - radius);
                float band = 1.0 - smoothstep(width * 0.35, width, dist);
                float breakNoise = noise2D(float2(ang * 5.0 + _Seed * 3.0, r * 6.0));
                float erode = smoothstep(_Progress * 0.72, _Progress * 0.72 + 0.22, breakNoise + 0.28);
                float mask = band * erode;
                clip(mask - 0.25);

                half3 col = lerp(_LoColor.rgb, _HiColor.rgb, smoothstep(0.25, 0.9, mask));
                return half4(col, (half)(_Alpha * mask));
            }
            ENDHLSL
        }
    }
}
