Shader "Stylized/Perfect Dodge Smoke"
{
    Properties
    {
        _HiColor("Highlight Color", Color) = (0.99, 0.995, 1.0, 1.0)
        _LoColor("Shadow Color", Color) = (0.58, 0.64, 0.74, 1.0)
        _Alpha("Alpha", Range(0, 1)) = 0.80
        _Age("Normalized Age", Range(0, 1)) = 0.0
        _Seed("Seed", Float) = 1.0
        _EffectTime("Effect Time", Float) = 0.0
        _Style("Style (0=Arc Billow, 1=Wind Fleck, 2=Shockwave Barrier)", Float) = 0.0
        _DepthFade("Soft Depth Fade (m)", Range(0.02, 1.5)) = 0.26
        _CharacterCenterWS("Character Center (xyz) & Clearance Radius (w)", Vector) = (0, -999, 0, 0.56)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+11"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HiColor;
                half4 _LoColor;
                float _Alpha;
                float _Age;
                float _Seed;
                float _EffectTime;
                float _Style;
                float _DepthFade;
                float4 _CharacterCenterWS;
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
                float4 screenPos : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float viewDepth : TEXCOORD3;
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

            float fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * noise2D(p);
                    p = p * 2.05 + float2(11.3, 7.1);
                    a *= 0.5;
                }
                return v;
            }

            float lobe(float2 p, float2 c, float2 r)
            {
                float2 q = (p - c) / r;
                return exp(-dot(q, q) * 2.35);
            }

            float SampleLinearEyeDepthOrthoSafe(float2 screenUV)
            {
                float rawDepth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    float orthoZ = lerp(_ProjectionParams.z, _ProjectionParams.y, rawDepth);
                #else
                    float orthoZ = lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                #endif
                float perspZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                return lerp(perspZ, orthoZ, unity_OrthoParams.w);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.worldPos = worldPos;
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.viewDepth = -TransformWorldToView(worldPos).z;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_Alpha <= 0.004)
                {
                    discard;
                }

                float age = saturate(_Age);
                float s = _Seed;
                float alpha;
                float lit;

                if (_Style >= 1.5)
                {
                    // Style 2: Directional Smoke-and-Wind Shockwave Barrier (curved 3D crescent wave)
                    // uv.x = 0..1 across crescent arc (0.5 = center front); uv.y = 0 (trailing tail) .. 1 (leading shock crest)
                    float arcDist = abs(IN.uv.x - 0.5) * 2.0; // 0 at center, 1 at outer wingtips
                    float archEnv = 1.0 - pow(saturate(arcDist), 1.65);

                    // Wind-sheared smoke coordinates streaming sharply backward off the leading shock front
                    float2 flowUV = float2(IN.uv.x * 5.2 + s * 1.1, IN.uv.y * 2.6 - age * 2.15);
                    float billowN = fbm3(flowUV);
                    float streakN = noise2D(float2(IN.uv.x * 16.0 - s * 0.7, IN.uv.y * 2.2 - age * 3.4));
                    float fineShear = noise2D(float2(IN.uv.x * 26.0 + s * 2.3, IN.uv.y * 3.5 - age * 4.2));

                    // Leading compressed shock crest near uv.y = 0.70..0.95 with billowing front edge
                    float frontEdge = 0.97 - (1.0 - archEnv) * 0.18 - (billowN - 0.5) * 0.14;
                    float frontCut = 1.0 - smoothstep(frontEdge - 0.10, frontEdge, IN.uv.y);

                    // Trailing edge rips into sharp anime wind-streaked wisps (pushes forward as the barrier breaks up)
                    float tailLift = lerp(0.06, 0.78, smoothstep(0.18, 1.0, age));
                    float tailCut = smoothstep(tailLift - 0.18, tailLift + 0.24, IN.uv.y + (streakN - 0.45) * 0.34 + (billowN - 0.5) * 0.22);

                    // Concentrated shockwave ridge right behind the leading rim
                    float ridgeBand = exp(-pow((IN.uv.y - (0.76 - (1.0 - archEnv) * 0.10)) / 0.22, 2.0));
                    float windStreaks = smoothstep(0.32, 0.78, streakN * 0.65 + fineShear * 0.35) * smoothstep(0.05, 0.55, IN.uv.y);

                    float bodyDensity = saturate(ridgeBand * (0.85 + 0.45 * billowN) + windStreaks * 0.58);
                    float wingMask = smoothstep(0.02, 0.28, archEnv + (billowN - 0.5) * 0.18);

                    // Directional tear-apart erosion in second half of life
                    float tearNoise = billowN * 0.60 + streakN * 0.40;
                    float tearClip = lerp(0.02, 0.90, smoothstep(0.28, 1.0, age));
                    float tearMask = smoothstep(tearClip - 0.14, tearClip + 0.16, tearNoise + ridgeBand * 0.22);

                    alpha = frontCut * tailCut * wingMask * bodyDensity * tearMask * _Alpha;

                    // Crisp high-contrast cel-shaded shock crest (bright leading rim over cool slate undercut)
                    float crestRim = smoothstep(0.56, 0.90, IN.uv.y) * frontCut;
                    lit = saturate(0.28 + crestRim * 0.68 + ridgeBand * 0.26 + (billowN - 0.5) * 0.30 - age * 0.12);
                }
                else
                {
                    float2 p = (IN.uv - 0.5) * 2.25;
                    float swirlAng = (age * 0.95 + 0.10) * (frac(s * 0.37) > 0.5 ? 1.0 : -1.0);
                    float cs = cos(swirlAng);
                    float sn = sin(swirlAng);
                    float2 pRot = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);

                    if (_Style < 0.5)
                    {
                        // Style 0: Sculpted directional shockwave smoke billow (elongated along surge direction)
                        float2 warp = float2(
                            fbm3(pRot * 1.7 + float2(s, s * 1.3) + _EffectTime * 0.28),
                            fbm3(pRot * 1.7 + float2(s * 2.1 + 4.0, -s) - _EffectTime * 0.22)) - 0.5;
                        float2 q = pRot + warp * lerp(0.14, 0.52, age);

                        float field = 0.0;
                        field += lobe(q, float2(0.08, 0.0), float2(0.52, 0.38));
                        field += lobe(q, float2(-0.28, 0.14), float2(0.32, 0.24)) * 0.85;
                        field += lobe(q, float2(0.24, -0.10), float2(0.28, 0.22)) * 0.82;

                        float n = fbm3(q * 2.5 + float2(s * 1.5, -s * 0.8) + _EffectTime * 0.18);
                        field *= 0.82 + 0.36 * n;

                        float softEdge = lerp(0.08, 0.24, age);
                        float shapeMask = smoothstep(0.36 - softEdge * 0.5, 0.36 + softEdge, field);

                        float erodeNoise = fbm3(q * 2.3 + float2(-s * 1.9, s * 1.2) + _EffectTime * 0.18);
                        float erodeU = smoothstep(0.22, 1.0, age);
                        float erodeClip = lerp(0.06, 0.90, erodeU * erodeU);
                        float erodeMask = smoothstep(erodeClip - 0.14, erodeClip + 0.16, erodeNoise);

                        alpha = shapeMask * erodeMask * _Alpha;
                        lit = saturate(0.46 + p.x * 0.24 + p.y * 0.22 + (n - 0.5) * 0.42 + field * 0.14 - age * 0.12);
                    }
                    else
                    {
                        // Style 1: Crisp leading wind-shear shock fleck
                        float n = noise2D(pRot * 3.6 + float2(s * 2.1, -s * 1.4));
                        float2 q = pRot + (n - 0.5) * 0.16;
                        float field = 0.0;
                        field += lobe(q, float2(0.12, 0.02), float2(0.44, 0.24));
                        field += lobe(q, float2(-0.24, -0.06), float2(0.22, 0.15)) * 0.80;
                        field *= 0.88 + 0.26 * n;

                        float erodeThresh = lerp(0.32, 0.90, smoothstep(0.30, 1.0, age));
                        float fleckMask = smoothstep(erodeThresh - 0.06, erodeThresh + 0.05, field);
                        alpha = fleckMask * _Alpha;
                        lit = saturate(0.80 + p.x * 0.18 + (n - 0.5) * 0.16);
                    }
                }

                // Silhouette protection: keep Niko cleanly readable if near the origin
                float clearanceR = max(_CharacterCenterWS.w, 0.01);
                float charDist = length(IN.worldPos - _CharacterCenterWS.xyz);
                float minClear = _Style >= 1.5 ? 0.52 : (_Style > 0.5 ? 0.42 : 0.26);
                alpha *= lerp(minClear, 1.0, smoothstep(clearanceR * 0.35, clearanceR * 1.15, charDist));

                // Ortho-safe URP soft depth fade prevents harsh floor-clipping seams
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float sceneEyeDepth = SampleLinearEyeDepthOrthoSafe(screenUV);
                float depthDiff = sceneEyeDepth - IN.viewDepth;
                alpha *= saturate(depthDiff / max(_DepthFade, 0.02));

                clip(alpha - 0.015);

                half3 col = lerp(_LoColor.rgb, _HiColor.rgb, lit);
                return half4(col, (half)saturate(alpha));
            }
            ENDHLSL
        }
    }
}
