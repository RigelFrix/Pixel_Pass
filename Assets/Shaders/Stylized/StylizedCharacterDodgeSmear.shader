Shader "Stylized/Dodge Character Smear"
{
    Properties
    {
        [MainTexture] _BaseMap("Character Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Character Base Color", Color) = (1, 1, 1, 1)
        _SmearVecWS("Smear Trail Vector WS", Vector) = (0, 0, -1, 0)
        _SmearPerpWS("Screen-Perp Axis WS", Vector) = (0, 1, 0, 0)
        _StreakDensity("Streak Density (per m)", Range(4, 24)) = 8.5
        _Thinness("Streak Thinness", Range(0, 1)) = 0.30
        _LengthVariation("Streak Length Variation", Range(0, 0.85)) = 0.56
        _TailFadePower("Tail Fade Power", Range(0.5, 4.0)) = 0.95
        _Desaturate("Color Softening", Range(0, 1)) = 0.14
        _TipBrighten("Tip Motion Brightening", Range(0, 1)) = 0.32
        _Alpha("Overall Opacity", Range(0, 1)) = 0.92
        _Seed("Seed", Float) = 1.0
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

        // Single-pass lightweight trailing extrusion sliced in fixed world space into organically
        // randomized medium-thin smears. World-space coordinates keep streak lanes locked when
        // the character's Y position moves; screen-perp axis is precomputed on CPU for minimal GPU cost.
        Pass
        {
            Name "CharacterDodgeSmear"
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

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _SmearVecWS;
                float4 _SmearPerpWS;
                float _StreakDensity;
                float _Thinness;
                float _LengthVariation;
                float _TailFadePower;
                float _Desaturate;
                float _TipBrighten;
                float _Alpha;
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
                float2 uv : TEXCOORD0;
                float acrossWS : TEXCOORD1;
                float extrudeT : TEXCOORD2;
            };

            // Ultra-cheap single-pass 1D -> 3D deterministic hash (zero loops, zero texture fetches)
            float3 hash13(float p)
            {
                float3 p3 = frac(float3(p, p, p) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = SafeNormalize(TransformObjectToWorldNormal(IN.normalOS));

                float3 smearVec = _SmearVecWS.xyz;
                float smearLen = length(smearVec);
                float extrudeT = 0.0;

                if (smearLen > 1e-4)
                {
                    float3 smearDir = smearVec / smearLen;
                    float align = dot(nWS, smearDir);
                    extrudeT = saturate(smoothstep(-0.32, 0.30, align));

                    // Cheap world-space vertex variation (no per-character-Y offset)
                    float vRand = frac(sin(dot(posWS.xz, float2(12.9898, 78.233)) + posWS.y * 19.19 + _Seed) * 43758.5453);
                    posWS += smearVec * (extrudeT * lerp(0.84, 1.16, vRand));
                }

                // Project world position directly onto the CPU-precomputed screen-perp axis so
                // streak bands stay fixed in world coordinates even as the character moves in Y.
                OUT.acrossWS = dot(posWS, _SmearPerpWS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                OUT.extrudeT = extrudeT;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Keep leading faces clean inside real Niko
                clip(IN.extrudeT - 0.03);

                float alongNorm = saturate((IN.extrudeT - 0.03) / 0.97);

                // Fixed world-space streak lanes with single cheap 3-channel hash for length, width & center jitter
                float laneCoord = IN.acrossWS * max(4.0, _StreakDensity) + _Seed * 3.17;
                float laneId = floor(laneCoord);
                float3 rnd = hash13(laneId + _Seed * 17.3);

                // Drop ~16% of lanes randomly for organic spacing without doubling shader passes
                clip(rnd.z - 0.16);

                // Jitter each streak's center inside its lane so bands never look mechanically uniform
                float jitteredCenter = (rnd.x - 0.5) * 0.42;
                float laneDist = abs((frac(laneCoord) - 0.5 - jitteredCenter) * 2.0);

                // Varied streak length & medium-thin stylized brush width with clean quadratic needle taper
                float maxT = lerp(saturate(1.0 - _LengthVariation), 1.0, rnd.x);
                clip(maxT - alongNorm);
                float prog = saturate(alongNorm / max(maxT, 0.12));

                float baseWidth = lerp(0.46, 0.78, rnd.y) * lerp(1.0, 0.56, _Thinness);
                float halfWidth = baseWidth * (1.0 - prog * prog * 0.78);
                float edgeMask = 1.0 - smoothstep(max(halfWidth - 0.08, 0.0), max(halfWidth, 0.01), laneDist);
                clip(edgeMask - 0.06);

                // Cheap algebraic tail fade + subtle bright spine
                float invProg = saturate(1.0 - prog * 0.90);
                float tailFade = lerp(invProg, invProg * invProg, saturate(_TailFadePower - 0.5));
                float spine = 1.0 - smoothstep(0.0, max(halfWidth * 0.45, 0.01), laneDist);
                float rootEntry = smoothstep(0.0, 0.07, alongNorm);

                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 rawAlbedo = texSample.rgb * _BaseColor.rgb;
                half luma = dot(rawAlbedo, half3(0.299h, 0.587h, 0.114h));
                half3 smearCol = lerp(rawAlbedo, half3(luma, luma, luma), (half)saturate(_Desaturate));
                half tipLift = (half)saturate(alongNorm * _TipBrighten + spine * 0.22);
                smearCol = lerp(smearCol, half3(1.0h, 1.0h, 1.0h), tipLift) * (half)lerp(1.0, 1.20, spine);

                float finalAlpha = saturate(_Alpha * edgeMask * (0.25 + 0.75 * tailFade) * rootEntry);
                clip(finalAlpha - 0.03);

                return half4(smearCol, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
