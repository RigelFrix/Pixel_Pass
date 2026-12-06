Shader "Stylized/Shrine Beam"
{
    Properties
    {
        _BeamColor("Beam Color", Color) = (0.78, 0.90, 1.0, 1.0)
        _Strength("Beam Strength", Range(0, 2)) = 0.45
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

        Pass
        {
            Name "ShrineBeaconBeam"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float _Strength;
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
                float faceDot : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(IN.normalOS);
                float3 vWS = SafeNormalize(GetWorldSpaceViewDir(posWS));
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.faceDot = abs(dot(nWS, vWS));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Exact world-island.js lines 1830-1833 (clamped to prevent NaN under MSAA)
                float rise = pow(saturate(1.0 - IN.uv.y), 1.5);
                float shimmer = 0.85 + 0.15 * sin(IN.uv.y * 40.0 + _Time.y * 3.0);
                float a = pow(saturate(IN.faceDot), 2.5) * rise * shimmer * _Strength;
                return half4(_BeamColor.rgb, (half)a);
            }
            ENDHLSL
        }
    }
}
