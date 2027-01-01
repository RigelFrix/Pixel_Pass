Shader "Stylized/Wind Particle Mesh"
{
    Properties
    {
        [NoScaleOffset] _MainTex("Authored Wind Mask (RGBA)", 2D) = "white" {}
        [NoScaleOffset] _StreamTex("Seamless Wind Stream Tile (RGBA)", 2D) = "white" {}
        [Header(Stylized Pure Anime White and Silver Volumetric Palette)]
        [HDR] _CoreColor("Sunlit White Core Color", Color) = (1.0, 1.0, 0.99, 1.0)
        [HDR] _AccentColor("Bright Chalk White Wind Body", Color) = (0.95, 0.95, 0.94, 1.0)
        _OuterColor("Volumetric Neutral Silver Shadow", Color) = (0.76, 0.76, 0.76, 1.0)
        [Header(Volumetric Light and Coherent Path Stroke)]
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend (5=SrcAlpha 1=One)", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend (10=OneMinusSrcAlpha 1=One)", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull Mode (0=Off 2=Back)", Float) = 0
        _Additive("LightEmission Mode (0=AlphaBlend 1=Additive)", Range(0, 1)) = 0.0
        _Mode("Mode (0=Glint 1=TorsoRing 3=GustCone 5=CoherentPathStroke 6=FloatingMote)", Range(0, 6)) = 5.0
        _HDRIntensity("Sunlit Volumetric Bloom Boost", Range(0.5, 4.5)) = 1.65
        _Opacity("Max Airy Opacity", Range(0, 1)) = 0.42
        _VolumetricLight("Volumetric Sun Scattering Weight", Range(0, 1)) = 0.80
        _WobbleAmp("Organic 2Hz Flow Wobble (m)", Range(0, 0.25)) = 0.055
        _TaperStart("Leading Tip Taper", Range(0.08, 0.85)) = 0.34
        _TaperEnd("Trailing Tail Taper", Range(0.08, 0.85)) = 0.66
        _ScrollSpeed("Stretched Wind Scroll Speed", Float) = 6.2
        _NoiseStretch("Longitudinal Noise Stretch", Range(1.0, 8.0)) = 5.5
        _FresnelPower("Fresnel Edge Feathering", Range(0.5, 4.0)) = 1.40
        _PreviewSweep("Material Preview Head", Range(0, 1.4)) = 0.88
        _PreviewErosion("Material Preview Tail or Erosion", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardWindParticleMesh"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_StreamTex);
            SAMPLER(sampler_StreamTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _AccentColor;
                half4 _OuterColor;
                float _SrcBlend;
                float _DstBlend;
                float _Cull;
                float _Additive;
                float _Mode;
                float _HDRIntensity;
                float _Opacity;
                float _VolumetricLight;
                float _WobbleAmp;
                float _TaperStart;
                float _TaperEnd;
                float _ScrollSpeed;
                float _NoiseStretch;
                float _FresnelPower;
                float _PreviewSweep;
                float _PreviewErosion;
            CBUFFER_END

            // Exact match for Unity Shuriken Custom Vertex Streams (UV2 fills TEXCOORD0.zw so Custom1 never splits!):
            //   Position (POSITION) | Normal (NORMAL) | Color (COLOR) | UV (TEXCOORD0.xy) | UV2 (TEXCOORD0.zw) | Custom1.xyzw (TEXCOORD1.xyzw)
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 uv0 : TEXCOORD0;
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
                float3 posOS = input.positionOS.xyz;
                float2 baseUV = input.uv0.xy;

                // Mode 5 (Coherent Path Stroke): subtle organic 2 Hz aerodynamic flutter along the 3D wind ribbon
                if (_Mode >= 4.5 && _Mode < 5.5 && _WobbleAmp > 0.0005)
                {
                    float seedPhase = input.custom1.w * 6.2831853;
                    float env = sin(saturate(baseUV.x) * 3.14159265);
                    float wave = sin(baseUV.x * 22.0 - _Time.y * 12.56637 + seedPhase);
                    posOS += input.normalOS * (wave * _WobbleAmp * env);
                }

                float3 posWS = TransformObjectToWorld(posOS);
                output.positionCS = TransformWorldToHClip(posWS);
                output.color = input.color;
                output.uv = baseUV;
                output.customData = input.custom1;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(posWS);
                return output;
            }

            // Live URP stylized volumetric light scattering:
            // Sun-facing / forward-scattered crests gleam crisp white; shaded undersides hold cool silver-grey depth!
            float3 ShadeVolumetricWind(
                float3 outerCol,
                float3 accentCol,
                float3 coreCol,
                float3 normalWS,
                float3 viewDirWS,
                float coreHint,
                out float sunlitBoost)
            {
                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction + float3(0.0, 1e-4, 0.0));
                float3 N = normalize(normalWS + float3(0.0, 1e-4, 0.0));
                float3 V = normalize(viewDirWS + float3(0.0, 1e-4, 0.0));

                // Flip normal toward camera for double-sided ribbons so volumetric wrap stays consistent
                float ndotvSigned = dot(N, V);
                float3 Nview = (ndotvSigned < 0.0 && _Cull < 1.5) ? -N : N;
                float ndotv = saturate(dot(Nview, V));

                // Soft half-Lambert volumetric wrap + stylized cel-stepped shoulder + forward scattering + rim light
                float halfLambert = saturate(dot(Nview, L) * 0.5 + 0.5);
                float celWrap = smoothstep(0.20, 0.76, halfLambert);
                float forwardScatter = pow(saturate(dot(-V, L)), 2.8) * 0.48;
                float rimLight = pow(1.0 - ndotv, 2.1) * saturate(halfLambert + 0.30) * 0.42;
                float volLit = saturate(celWrap * 0.76 + forwardScatter + rimLight);

                float w = saturate(_VolumetricLight);
                float3 litCol = lerp(outerCol, accentCol, lerp(0.55, volLit, w));
                float hotFactor = saturate(coreHint * 0.78 + saturate(volLit - 0.58) * 1.35 * w);
                litCol = lerp(litCol, coreCol, smoothstep(0.24, 0.84, hotFactor));

                // Harmonize subtly with scene directional light color (weather / time-of-day)
                float3 lightTint = lerp(float3(1.0, 1.0, 1.0), saturate(mainLight.color), 0.26 * w);
                sunlitBoost = lerp(1.0, _HDRIntensity, smoothstep(0.28, 0.86, hotFactor));
                return litCol * lightTint;
            }

            half4 OutputWind(float3 col, float alpha, float hdrBoost)
            {
                if (_Additive >= 0.5)
                {
                    return half4(col * (alpha * hdrBoost), 0.0h);
                }
                return half4(col * lerp(1.0, hdrBoost, 0.42), (half)alpha);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float vAlpha = saturate((float)input.color.a) * saturate(_Opacity);
                if (vAlpha <= 0.002) discard;

                float2 uv = input.uv;
                bool hasCustom = (abs(input.customData.x) + abs(input.customData.y) + abs(input.customData.z)) > 0.0001;
                float sweep = hasCustom ? input.customData.x : _PreviewSweep;
                float erosion = saturate(hasCustom ? input.customData.y : _PreviewErosion);
                float hdrMul = (hasCustom && input.customData.z > 0.001) ? input.customData.z : 1.0;
                float seed = input.customData.w;

                float nLen = max(length(input.normalWS), 1e-4);
                float vLen = max(length(input.viewDirWS), 1e-4);
                float3 nDir = input.normalWS / nLen;
                float3 vDir = input.viewDirWS / vLen;
                float ndotvSigned = dot(nDir, vDir);
                float ndotv = (_Cull > 1.5) ? saturate(ndotvSigned) : abs(ndotvSigned);

                float3 tint = saturate((float3)input.color.rgb);
                float3 coreCol = _CoreColor.rgb * tint;
                float3 accentCol = _AccentColor.rgb * tint;
                float3 outerCol = _OuterColor.rgb;

                // Mode 6: Beat 4 Floating Luminous Airborne Motes (PRESERVED)
                if (_Mode >= 5.5)
                {
                    float2 p = uv * 2.0 - 1.0;
                    float r2 = dot(p, p);
                    if (r2 >= 1.0) discard;

                    float coreDot = exp(-r2 * 14.0);
                    float halo = exp(-r2 * 4.2) * (1.0 - smoothstep(0.60, 1.0, sqrt(r2)));
                    float alpha = saturate(max(coreDot, halo * 0.58)) * vAlpha;
                    clip(alpha - 0.006);

                    float3 col = lerp(accentCol, coreCol, smoothstep(0.25, 0.88, coreDot));
                    float hdr = lerp(1.0, _HDRIntensity, smoothstep(0.20, 0.90, coreDot));
                    return OutputWind(col, alpha, hdr);
                }

                // Mode 5: Coherent Multi-Track Volumetric Wind Path Stroke (BroadGust / Whitecap / Slipstream)
                // Traveling tapered calligraphic stroke window (tail=Custom1.y -> head=Custom1.x) + live URP volumetric light!
                if (_Mode >= 4.5 && _Mode < 5.5)
                {
                    float head = sweep;
                    float tail = hasCustom ? input.customData.y : _PreviewErosion;
                    float span = max(head - tail, 0.05);
                    float seg = saturate((uv.x - tail) / span);
                    float inWindow = smoothstep(tail - 0.015, tail + 0.025, uv.x) * (1.0 - smoothstep(head - 0.025, head + 0.015, uv.x));
                    if (inWindow <= 0.003) discard;

                    // Asymmetric ParticleFX calligraphic taper (sharp leading tip, graceful trailing tail)
                    float leadTap = smoothstep(1.00, max(0.05, 1.0 - _TaperStart), seg);
                    float trailTap = pow(smoothstep(0.00, max(0.05, _TaperEnd), seg), 0.85);
                    float widthEnv = saturate(leadTap * trailTap);

                    // Taper actual cross-width smoothly toward both needle tips
                    float crossNorm = abs(uv.y * 2.0 - 1.0) / max(widthEnv, 0.07);
                    float crossMask = 1.0 - smoothstep(0.16, 1.0, crossNorm);
                    if (crossMask <= 0.004) discard;

                    // Fast-scrolling stretched aerodynamic filaments shred the trailing tail organically
                    float4 s1 = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, float2(uv.x * 2.8 - _Time.y * _ScrollSpeed * 0.45 + seed * 0.37, uv.y * 1.15));
                    float tailShred = smoothstep(0.04, 0.46, seg + s1.b * 0.36 - 0.08);
                    float bodyMask = saturate(crossMask * inWindow * tailShred * (0.68 + 0.42 * s1.r));

                    float alpha = bodyMask * vAlpha;
                    clip(alpha - 0.006);

                    float spineCore = saturate((1.0 - smoothstep(0.0, 0.42, crossNorm)) * (0.62 + 0.38 * seg) * (0.75 + 0.30 * s1.r));
                    float sunlitBoost;
                    float3 col = ShadeVolumetricWind(outerCol, accentCol, coreCol, nDir, vDir, spineCore, sunlitBoost);
                    return OutputWind(col, alpha, sunlitBoost * hdrMul);
                }

                // Mode 3: Volumetric Billowing Pressure Gust Cone & Sheared AirSlug (live URP volumetric sun scattering!)
                if (_Mode >= 2.5 && _Mode < 4.5)
                {
                    float headMask = 1.0 - smoothstep(sweep - 0.12, sweep + 0.03, uv.y);
                    float endFeather = smoothstep(0.04, 0.24, uv.y) * (1.0 - smoothstep(0.84, 1.00, uv.y));
                    if (headMask <= 0.002 || endFeather <= 0.002) discard;

                    float fresnelSoft = pow(ndotv, max(0.75, _FresnelPower));
                    float uStretch = max(1.0, _NoiseStretch);
                    float4 s1 = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, float2(uv.y * 1.25 - _Time.y * _ScrollSpeed * 0.45 - sweep * 1.2 + seed * 0.37, uv.x * uStretch * 0.55));
                    float4 s2 = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, float2(uv.y * 2.15 - _Time.y * _ScrollSpeed * 0.65 + 0.41, uv.x * uStretch * 0.85));

                    float windStreaks = saturate(0.24 + 0.62 * s1.r + 0.34 * s2.g);
                    float shredField = pow(saturate(s1.b * 0.52 + s2.r * 0.34 + uv.y * 0.30), 1.15);
                    float erodeCut = smoothstep(erosion - 0.10, erosion + 0.14, shredField);

                    float alpha = saturate(windStreaks * fresnelSoft * endFeather * headMask * erodeCut) * vAlpha;
                    clip(alpha - 0.008);

                    float coreHint = saturate(pow(ndotv, 1.35) * (0.45 + 0.55 * s1.r));
                    float sunlitBoost;
                    float3 col = ShadeVolumetricWind(outerCol, accentCol, coreCol, nDir, vDir, coreHint, sunlitBoost);
                    return OutputWind(col, alpha, sunlitBoost * hdrMul);
                }

                // Mode 1: Beat 1 Torso Ribbon & Foot Surface Gust Ring (volumetric sunlit white/grey-white!)
                float maskU = uv.x + (1.0 - sweep) * 0.88;
                float inArc = step(0.0, maskU) * step(maskU, 1.0);
                if (inArc <= 0.001) discard;

                float4 slashMask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, float2(saturate(maskU), uv.y));
                float4 stream = SAMPLE_TEXTURE2D(_StreamTex, sampler_StreamTex, float2(uv.x * 2.2 - sweep * _ScrollSpeed * 0.5 + seed * 0.37, uv.y * 1.4));

                float shapeRaw = saturate(max(slashMask.r * (0.68 + 0.40 * stream.r), slashMask.a * 0.45) * inArc);
                float erodeField = saturate(slashMask.b * 0.62 + stream.b * 0.45);
                float erodeCut = smoothstep(erosion - 0.10, erosion + 0.14, erodeField);
                float alpha = saturate(shapeRaw * erodeCut) * vAlpha;
                clip(alpha - 0.008);

                float hotCore = saturate(slashMask.g * erodeCut * inArc);
                float sunlitBoost;
                float3 col = ShadeVolumetricWind(outerCol, accentCol, coreCol, nDir, vDir, hotCore, sunlitBoost);
                return OutputWind(col, alpha, sunlitBoost * hdrMul);
            }
            ENDHLSL
        }
    }
}
