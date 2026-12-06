Shader "Stylized/Contact Shadow"
{
    Properties
    {
        _Color("Shadow Tint", Color) = (0.06, 0.11, 0.20, 0.48)
        _Opacity("Runtime Opacity Scale", Range(0.0, 1.0)) = 1.0
        _Softness("Radial Falloff Power", Range(0.5, 4.0)) = 2.1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "StylizedContactShadow"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity;
                half _Softness;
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
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                half r = (half)length(p);
                half edge = saturate(1.0h - r);
                half a = pow(edge, _Softness) * smoothstep(1.0h, 0.65h, r);
                return half4(_Color.rgb, saturate(a * _Color.a * _Opacity));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
