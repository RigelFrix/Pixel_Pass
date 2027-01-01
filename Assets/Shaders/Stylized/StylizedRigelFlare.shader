Shader "Stylized/Rigel Star Flare"
{
    Properties
    {
        [HDR] _CoreColor("Core White-Blue Color", Color) = (1.0, 0.98, 1.0, 1.0)
        [HDR] _AuraColor("Rigel Blue Aura (#8cbeff)", Color) = (0.549, 0.745, 1.0, 1.0)
        _Opacity("Opacity", Range(0.0, 1.5)) = 0.95
        _TwinkleSpeed("Twinkle Speed", Range(0.0, 8.0)) = 2.4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+15"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha One

        Pass
        {
            Name "StylizedRigelFlare"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _AuraColor;
                half _Opacity;
                float _TwinkleSpeed;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4x4 m = GetObjectToWorldMatrix();
                float3 centerWS = float3(m[0][3], m[1][3], m[2][3]);
                float sx = length(float3(m[0][0], m[1][0], m[2][0]));
                float sy = length(float3(m[0][1], m[1][1], m[2][1]));
                float3 camRight = UNITY_MATRIX_V[0].xyz;
                float3 camUp = UNITY_MATRIX_V[1].xyz;
                float3 posWS = centerWS + camRight * (input.positionOS.x * sx) + camUp * (input.positionOS.y * sy);
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Exact world-intro.js Rigel flare: white-hot core, blue aura, thin halo ring, 4 diffraction spikes
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                float edgeMask = smoothstep(1.0, 0.78, r);

                float twinkle = 0.92 + 0.08 * sin(_Time.y * _TwinkleSpeed) * cos(_Time.y * (_TwinkleSpeed * 0.63));

                // 1. White-hot core + rich blue outer aura
                half core = (half)exp(-r * r * 72.0);
                half innerHalo = (half)exp(-r * r * 14.0) * 0.75h;
                half outerAura = (half)pow(saturate(1.0 - r), 2.4) * 0.48h;

                // 2. Thin diffraction ring at r = 0.515 (66/128 px in world-intro.js)
                half ring = (half)exp(-pow((r - 0.515) / 0.018, 2.0)) * 0.30h;

                // 3. Thin horizontal & vertical primary diffraction spikes
                float spikeH = exp(-abs(p.y) * 44.0) * saturate(1.0 - abs(p.x)) * (1.0 - abs(p.x) * 0.45);
                float spikeV = exp(-abs(p.x) * 44.0) * saturate(1.0 - abs(p.y)) * (1.0 - abs(p.y) * 0.45);

                // 4. Shorter 45-degree diagonal secondary spikes
                float2 d45 = float2(p.x + p.y, p.x - p.y) * 0.70710678;
                float spikeD1 = exp(-abs(d45.y) * 62.0) * saturate(1.0 - abs(d45.x) * 1.9) * 0.52;
                float spikeD2 = exp(-abs(d45.x) * 62.0) * saturate(1.0 - abs(d45.y) * 1.9) * 0.52;

                half spikes = (half)(spikeH + spikeV + spikeD1 + spikeD2) * (half)twinkle;

                half3 col = _AuraColor.rgb * (outerAura + innerHalo + ring)
                          + _CoreColor.rgb * (core * 1.35h + spikes * 0.95h);

                half alpha = saturate((core + innerHalo + outerAura + ring + spikes) * (half)edgeMask * _Opacity);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
