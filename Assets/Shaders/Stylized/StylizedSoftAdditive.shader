Shader "Stylized/Soft Additive Halo"
{
    Properties
    {
        [HDR] _Color("Halo Color", Color) = (1.0, 0.72, 0.36, 0.65)
        _Softness("Radial Falloff Power", Range(0.5, 4.0)) = 2.0
        _CoreBoost("Bright Core Boost", Range(0.0, 2.0)) = 0.65
        [Toggle] _Billboard("Camera-Facing Billboard", Float) = 1.0
        _PulseSpeed("Gentle Pulse Speed", Range(0.0, 12.0)) = 0.0
        _PulseAmp("Gentle Pulse Amplitude", Range(0.0, 0.5)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha One

        Pass
        {
            Name "StylizedSoftAdditive"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Softness;
                half _CoreBoost;
                half _Billboard;
                float _PulseSpeed;
                half _PulseAmp;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                if (_Billboard > 0.5h)
                {
                    float4x4 m = GetObjectToWorldMatrix();
                    float3 centerWS = float3(m[0][3], m[1][3], m[2][3]);
                    float sx = length(float3(m[0][0], m[1][0], m[2][0]));
                    float sy = length(float3(m[0][1], m[1][1], m[2][1]));
                    float3 camRight = UNITY_MATRIX_V[0].xyz;
                    float3 camUp = UNITY_MATRIX_V[1].xyz;
                    float3 posWS = centerWS + camRight * (input.positionOS.x * sx) + camUp * (input.positionOS.y * sy);
                    output.positionCS = TransformWorldToHClip(posWS);
                }
                else
                {
                    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                }

                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 p = input.uv * 2.0 - 1.0;
                half r = (half)length(p);
                half edge = saturate(1.0h - r);
                // Matches world-island.js radial gradient stops: 1.0 at 0, 0.45 at 0.25, 0.12 at 0.6, 0 at 1.0
                half glow = pow(edge, _Softness) * 0.68h + exp(-r * r * 11.0h) * (0.35h + _CoreBoost * 0.45h);
                glow *= smoothstep(1.0h, 0.72h, r);

                half pulse = 1.0h;
                if (_PulseSpeed > 0.01 && _PulseAmp > 0.001h)
                {
                    pulse += (half)sin(_Time.y * _PulseSpeed) * _PulseAmp;
                }

                half4 col = _Color;
            #if defined(UNITY_INSTANCING_ENABLED)
                half4 instCol = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceColor);
                if (instCol.a > 0.0001h) col *= instCol;
            #endif

                return half4(col.rgb * pulse, saturate(glow * col.a));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
