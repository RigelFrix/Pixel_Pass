Shader "Stylized/Wind 2D Flipbook"
{
    Properties
    {
        [NoScaleOffset] _MainTex("2D Flipbook or Streak Ribbon (RGBA)", 2D) = "white" {}
        [NoScaleOffset] _StreamTex("Seamless Wind Erosion Noise (RGBA)", 2D) = "white" {}
        [Header(Stylized Pure Anime White and Silver Volumetric Palette)]
        [HDR] _CoreColor("Sunlit White Core Color", Color) = (1.0, 1.0, 0.99, 1.0)
        _BodyColor("Bright Chalk White Wind Body", Color) = (0.95, 0.95, 0.94, 1.0)
        _ShadowColor("Volumetric Neutral Silver Shadow", Color) = (0.76, 0.76, 0.76, 1.0)
        [Header(Blend Separation Volumetric Light and Erosion)]
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend (5=SrcAlpha 1=One)", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend (10=OneMinusSrcAlpha 1=One)", Float) = 10
        _Additive("LightEmission Mode (0=AlphaBlend 1=Additive)", Range(0, 1)) = 0.0
        _Mode("Mode (0=FlipbookSprite 1=StretchedStreak 2=ScrollingTrail)", Range(0, 2)) = 0.0
        _Opacity("Max Airy Opacity", Range(0, 1)) = 0.42
        _HDRIntensity("Sunlit Volumetric Bloom Boost", Range(0.5, 4.0)) = 1.55
        _VolumetricLight("Volumetric Sun Scattering Weight", Range(0, 1)) = 0.72
        _ScrollSpeed("Wind Erosion Scroll Speed", Float) = 4.8
        _NoiseTilingU("Noise Tiling Along Flow", Float) = 1.4
        _NoiseTilingV("Noise Tiling Across Width", Float) = 4.0
        _NoiseStrength("Wind Shredding Erosion Weight", Range(0, 1)) = 0.35
        _DepthFade("Soft Floor Depth Fade (m)", Range(0.0, 0.6)) = 0.08
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+16"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardWind2DFlipbook"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_StreamTex);
            SAMPLER(sampler_StreamTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _BodyColor;
                half4 _ShadowColor;
                float _SrcBlend;
                float _DstBlend;
                float _Additive;
                float _Mode;
                float _Opacity;
                float _HDRIntensity;
                float _VolumetricLight;
                float _ScrollSpeed;
                float _NoiseTilingU;
                float _NoiseTilingV;
                float _NoiseStrength;
                float _DepthFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float viewDepth : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
            };

            float SampleEyeDepthOrthoSafe(float2 screenUV)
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

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(posWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.viewDepth = -TransformWorldToView(posWS).z;
                output.viewDirWS = GetWorldSpaceViewDir(posWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float pAlpha = saturate((float)input.color.a);
                float baseAlpha = pAlpha * saturate(_Opacity);
                if (baseAlpha <= 0.002) discard;

                float2 uv = input.uv;
                float3 tint = saturate((float3)input.color.rgb);
                float3 coreCol = _CoreColor.rgb * tint;
                float3 bodyCol = _BodyColor.rgb * tint;
                float3 shadowCol = _ShadowColor.rgb;

                float bodyMask = 0.0;
                float hotMask = 0.0;
                float depthMask = 0.0;
                float alpha = 0.0;

                if (_Mode < 0.5)
                {
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    if (tex.a <= 0.006) discard;

                    float shredMul = 1.0;
                    if (_NoiseStrength > 0.005)
                    {
                        float2 nUV = float2(uv.x * _NoiseTilingU - _Time.y * _ScrollSpeed * 0.25, uv.y * _NoiseTilingV);
                        float4 nTex = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, nUV);
                        float erodeThresh = saturate((1.0 - pAlpha) * _NoiseStrength);
                        shredMul = lerp(1.0, smoothstep(erodeThresh - 0.14, erodeThresh + 0.24, nTex.b * 0.72 + tex.a * 0.48), _NoiseStrength);
                    }

                    bodyMask = tex.r;
                    hotMask = tex.g;
                    depthMask = tex.b;
                    alpha = saturate(tex.a * shredMul) * baseAlpha;
                }
                else if (_Mode < 1.5)
                {
                    float endTaper = smoothstep(0.00, 0.18, uv.x) * (1.0 - smoothstep(0.80, 1.00, uv.x));
                    if (endTaper <= 0.004) discard;

                    float2 sUV = float2(uv.x * _NoiseTilingU - _Time.y * _ScrollSpeed, uv.y);
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sUV);
                    float erodeCut = smoothstep((1.0 - pAlpha) * 0.75 - 0.14, (1.0 - pAlpha) * 0.75 + 0.18, tex.b * 0.75 + tex.g * 0.35);

                    bodyMask = tex.r;
                    hotMask = tex.g;
                    depthMask = saturate(tex.r * (1.0 - tex.g * 0.75));
                    alpha = saturate(tex.a * endTaper * erodeCut) * baseAlpha;
                }
                else
                {
                    float endTaper = smoothstep(0.00, 0.14, uv.x) * (1.0 - smoothstep(0.84, 1.00, uv.x));
                    if (endTaper <= 0.004) discard;

                    float2 tUV = float2(uv.x * _NoiseTilingU - _Time.y * _ScrollSpeed, uv.y);
                    float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, tUV);
                    float2 nUV = float2(uv.x * (_NoiseTilingU * 1.45) - _Time.y * (_ScrollSpeed * 1.30), uv.y * _NoiseTilingV);
                    float4 nTex = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, nUV);

                    float ageErode = saturate(1.0 - pAlpha);
                    float shredField = saturate(tex.b * 0.62 + nTex.b * 0.50);
                    float erodeCut = smoothstep(ageErode * 0.88 - 0.14, ageErode * 0.88 + 0.22, shredField);

                    bodyMask = saturate(tex.r * (0.72 + 0.38 * nTex.r));
                    hotMask = tex.g * erodeCut;
                    depthMask = saturate(bodyMask * (1.0 - hotMask * 0.75));
                    alpha = saturate(tex.a * endTaper * erodeCut) * saturate(_Opacity) * smoothstep(0.0, 0.32, pAlpha);
                }

                if (_DepthFade > 0.005)
                {
                    float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                    float sceneEyeDepth = SampleEyeDepthOrthoSafe(screenUV);
                    float depthDiff = sceneEyeDepth - input.viewDepth;
                    alpha *= saturate(depthDiff / _DepthFade);
                }

                clip(alpha - 0.005);

                // Live URP sun forward-scattering + cool grey volumetric underside depth so white/grey-white wind pops stylistically!
                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction + float3(0.0, 1e-4, 0.0));
                float3 V = normalize(input.viewDirWS + float3(0.0, 1e-4, 0.0));
                float scatter = pow(saturate(dot(-V, L)), 2.6) * 0.35 * saturate(_VolumetricLight);
                float3 lightTint = lerp(float3(1.0, 1.0, 1.0), saturate(mainLight.color), 0.24 * saturate(_VolumetricLight));

                float shadowAmt = saturate(depthMask * 0.56 * (1.0 - _Additive));
                float3 col = lerp(bodyCol, shadowCol, shadowAmt);
                col = lerp(col, coreCol, saturate(smoothstep(0.18, 0.76, hotMask) + scatter));
                col *= lightTint;

                if (_Additive >= 0.5)
                {
                    float hdr = lerp(0.95, _HDRIntensity, smoothstep(0.10, 0.75, hotMask));
                    return half4(col * (alpha * hdr), 0.0h);
                }

                float lipBoost = lerp(1.0, _HDRIntensity, saturate(smoothstep(0.42, 0.90, hotMask) + scatter * 0.6));
                return half4(col * lipBoost, (half)alpha);
            }
            ENDHLSL
        }
    }
}
