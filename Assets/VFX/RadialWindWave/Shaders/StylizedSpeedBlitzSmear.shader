Shader "Stylized/Speed Blitz Smear"
{
    Properties
    {
        [Header(Anime Speed Blitz Spiky Smear and Directional Blur Palette)]
        _CoreColor("Bright Pale-White Leading Streak", Color) = (0.96, 0.98, 1.00, 1.0)
        _TailColor("Cool Silver-Grey Velocity Tail", Color) = (0.64, 0.70, 0.79, 1.0)
        _SilhouetteColor("Subtle Slate Silhouette Core", Color) = (0.28, 0.33, 0.42, 1.0)
        _RimColor("High-Key Velocity Rim Highlight", Color) = (1.00, 1.00, 1.00, 1.0)

        [Header(Directional Extrusion and Shutter Blur Controls)]
        _SmearDir("Trailing Smear Direction WS (-blitzDir)", Vector) = (0.0, 0.0, -1.0, 0.0)
        _SmearOrigin("Actor Reference Center WS", Vector) = (0.0, 1.0, 0.0, 0.0)
        _SmearLength("Spiky Trailing Extrusion Length (m)", Range(0.0, 4.0)) = 1.90
        _SmearFade("Master Opacity Fade", Range(0.0, 1.0)) = 0.80
        _SpikeSharpness("Spiky Fin Noise Power", Range(1.0, 5.0)) = 3.0
        _SpikeDensity("Spiky Needle Angular Density", Range(2.0, 28.0)) = 12.5
        _BlurStretch("Layer B Shutter-Angle Axial Stretch", Range(1.0, 2.5)) = 1.0
        _LateralSquash("Layer B Lateral Compression", Range(0.75, 1.0)) = 1.0
        _Seed("Per-Snapshot Variation Seed", Float) = 0.0
        _LayerMode("Mode (0=SpikySmear 1=DirBlurGhost 2=StreakRibbon)", Range(0.0, 2.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+18"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardSpeedBlitzSmear"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _TailColor;
                float4 _SilhouetteColor;
                float4 _RimColor;
                float4 _SmearDir;
                float4 _SmearOrigin;
                float _SmearLength;
                float _SmearFade;
                float _SpikeSharpness;
                float _SpikeDensity;
                float _BlurStretch;
                float _LateralSquash;
                float _Seed;
                float _LayerMode;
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
                float4 smearData : TEXCOORD3; // x=trailMask, y=stretch01, z=spikeRidge, w=alongNorm
            };

            float ComputeSpikyFinNoise(float pX, float pY, float ang, float density, float seed, float sharpness)
            {
                // High-contrast layered angular & vertical bands perpendicular to -blitzDir
                float bandA = 0.5 + 0.5 * sin(pY * density + seed * 6.2831853 + pX * 4.2);
                float bandB = 0.5 + 0.5 * sin(ang * 7.0 - pY * (density * 1.45) + seed * 11.7);
                float bandC = 0.5 + 0.5 * cos(pX * (density * 1.15) - pY * 5.8 + seed * 4.9);
                float combined = saturate(bandA * 0.46 + bandB * 0.36 + bandC * 0.18);
                return pow(max(0.0001, combined), max(1.0, sharpness));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;

                float3 dir = _SmearDir.xyz;
                float dirLen = length(dir);
                dir = dirLen > 1e-4 ? (dir / dirLen) : float3(0.0, 0.0, -1.0);

                float3 refUp = abs(dir.y) > 0.92 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 sideAxis = normalize(cross(refUp, dir));
                float3 upAxis = cross(dir, sideAxis);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS) + float3(0.0, 1e-4, 0.0));

                float trailMask = saturate(dot(normalWS, dir));
                float stretch01 = 0.0;
                float spikeRidge = 0.0;
                float alongNorm = 0.0;

                float3 rel = posWS - _SmearOrigin.xyz;
                float along = dot(rel, dir);
                float pX = dot(rel, sideAxis);
                float pY = dot(rel, upAxis);

                if (_LayerMode < 0.5)
                {
                    // Layer A: Spiky Velocity-Extruded Mesh Smear (leading silhouette stays intact; trailing vertices rip into razor fins!)
                    float ang = atan2(pY, pX);
                    float sharpNoise = ComputeSpikyFinNoise(pX, pY, ang, _SpikeDensity, _Seed, _SpikeSharpness);
                    // Secondary micro-fin variation gives uneven anime speedline needle tips
                    float microNeedle = pow(saturate(0.5 + 0.5 * sin(pY * (_SpikeDensity * 2.1) + ang * 3.0 - _Seed * 9.1)), 2.2);
                    float spikyFactor = saturate(sharpNoise * 0.78 + microNeedle * 0.34);

                    float shapedTrail = pow(trailMask, 0.72);
                    float extrudeDist = max(0.0, _SmearLength) * shapedTrail * spikyFactor;
                    // Subtle lateral taper toward spike tips for razor-pointed silhouettes
                    float tipPinch = saturate(extrudeDist / max(0.15, _SmearLength));
                    float3 perpVec = rel - dir * along;
                    posWS += dir * extrudeDist - perpVec * (tipPinch * 0.14);

                    stretch01 = tipPinch;
                    spikeRidge = spikyFactor;
                    alongNorm = saturate((along + 0.65) * 0.55);
                }
                else if (_LayerMode < 1.5)
                {
                    // Layer B: Directional Motion-Blur Ghost (shutter-angle stretch along dash axis + subtle lateral compression)
                    float stretchMul = max(1.0, _BlurStretch);
                    float squashMul = clamp(_LateralSquash, 0.75, 1.0);
                    float3 perpVec = rel - dir * along;
                    // Gentle trailing edge smear feather along -blitzDir
                    float tailPull = max(0.0, _SmearLength) * 0.16 * pow(trailMask, 1.25);
                    posWS = _SmearOrigin.xyz + dir * (along * stretchMul + tailPull) + perpVec * squashMul;
                    stretch01 = saturate(tailPull / max(0.15, _SmearLength * 0.25));
                    spikeRidge = trailMask;
                    alongNorm = saturate((along + 0.85) * 0.5);
                }
                else
                {
                    // Layer C: Tapered World-Space Spiky Anime Speed-Streak Ribbon
                    stretch01 = saturate(input.uv.x);
                    spikeRidge = 1.0 - abs(input.uv.y * 2.0 - 1.0);
                    alongNorm = stretch01;
                }

                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = input.uv;
                output.normalWS = normalWS;
                output.viewDirWS = GetWorldSpaceViewDir(posWS);
                output.smearData = float4(trailMask, stretch01, spikeRidge, alongNorm);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float fade = saturate(_SmearFade);
                if (fade <= 0.001)
                {
                    discard;
                }

                float trailMask = input.smearData.x;
                float stretch01 = input.smearData.y;
                float spikeRidge = input.smearData.z;
                float alongNorm = input.smearData.w;

                float3 N = normalize(input.normalWS + float3(0.0, 1e-4, 0.0));
                float3 V = normalize(input.viewDirWS + float3(0.0, 1e-4, 0.0));
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, 1.65);

                if (_LayerMode < 0.5)
                {
                    // Layer A: Spiky Velocity-Extruded Mesh Smear
                    // Hide leading face cleanly so crisp un-smeared dummy silhouette leads in front
                    float rearPresence = smoothstep(0.04, 0.26, trailMask);
                    if (rearPresence <= 0.002)
                    {
                        discard;
                    }

                    // Razor needle breakup along stretch length: fades cleanly to 0 toward spike tips
                    float tipFade = pow(saturate(1.0 - stretch01), 1.32);
                    float ridgePop = smoothstep(0.14, 0.72, spikeRidge);
                    float3 baseCol = lerp(_SilhouetteColor.rgb, _TailColor.rgb, smoothstep(0.05, 0.55, stretch01));
                    float3 finalRgb = lerp(baseCol, _CoreColor.rgb, saturate(ridgePop * 0.72 + fresnel * 0.42));
                    finalRgb = min(finalRgb * 1.12, float3(1.20, 1.20, 1.20));

                    float alpha = saturate(rearPresence * tipFade * (0.42 + 0.58 * ridgePop) * fade);
                    if (alpha <= 0.002)
                    {
                        discard;
                    }
                    return half4((half3)finalRgb, (half)alpha);
                }
                else if (_LayerMode < 1.5)
                {
                    // Layer B: Directional Motion-Blur Ghost Echo (soft shutter silhouette + high-key cool white velocity rim)
                    float edgeWeight = saturate(0.50 + 0.50 * fresnel);
                    float3 ghostCol = lerp(_SilhouetteColor.rgb, _TailColor.rgb, saturate(0.38 + 0.45 * alongNorm));
                    ghostCol = lerp(ghostCol, _RimColor.rgb, saturate(fresnel * 0.78 + stretch01 * 0.25));
                    ghostCol = min(ghostCol * 1.10, float3(1.20, 1.20, 1.20));

                    float tailDissolve = 1.0 - smoothstep(0.70, 1.00, stretch01) * 0.45;
                    float alpha = saturate(edgeWeight * tailDissolve * fade);
                    if (alpha <= 0.002)
                    {
                        discard;
                    }
                    return half4((half3)ghostCol, (half)alpha);
                }
                else
                {
                    // Layer C: Tapered Spiky Speed-Streak Ribbon peeling off shoulders/hilt along -blitzDir
                    // uv.x = 0 (anchor head) -> 1 (razor trailing tip); uv.y = 0..1 across width
                    float u = saturate(input.uv.x);
                    float widthEnv = smoothstep(0.00, 0.14, u) * pow(saturate(1.0 - u), 1.35);
                    float crossDist = abs(input.uv.y * 2.0 - 1.0) / max(0.06, widthEnv);
                    float crossMask = 1.0 - smoothstep(0.20, 1.00, crossDist);
                    if (crossMask <= 0.004)
                    {
                        discard;
                    }

                    float coreSpine = 1.0 - smoothstep(0.0, 0.48, crossDist);
                    float3 streakCol = lerp(_TailColor.rgb, _CoreColor.rgb, saturate(coreSpine * 0.78 + (1.0 - u) * 0.30));
                    streakCol = min(streakCol * 1.14, float3(1.20, 1.20, 1.20));
                    float alpha = saturate(crossMask * widthEnv * fade);
                    if (alpha <= 0.002)
                    {
                        discard;
                    }
                    return half4((half3)streakCol, (half)alpha);
                }
            }
            ENDHLSL
        }
    }
}
