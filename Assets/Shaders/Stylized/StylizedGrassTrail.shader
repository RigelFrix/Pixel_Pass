Shader "Hidden/Stylized/Grass Trail"
{
    Properties
    {
        _MainTex("Previous Trail", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float4 _TrailBounds; // x = minX, y = minZ, z = span, w = decay
            float4 _FootData;    // xy = footXZ, zw = moveDirXZ
            float _FootRadius;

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
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 p = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _TrailBounds.w;
                float2 worldXZ = _TrailBounds.xy + input.uv * _TrailBounds.z;
                float2 d = worldXZ - _FootData.xy;
                float hit = smoothstep(_FootRadius, _FootRadius * 0.08, length(d));
                hit = hit * hit * (3.0 - 2.0 * hit);

                if (hit > p.b)
                {
                    float2 move = _FootData.zw;
                    float moving = step(0.06, length(move));
                    float2 radial = normalize(d + float2(1e-4, 0.0));
                    float2 dir = (moving > 0.5) ? normalize(radial * 0.3 + move) : float2(0.0, 0.0);
                    p = float4(dir * hit, hit, 1.0);
                }

                return p;
            }
            ENDHLSL
        }
    }
}
