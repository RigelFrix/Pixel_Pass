Shader "Stylized/Slash Edge"
{
    Properties
    {
        _EdgeTex("Leading Edge Texture (TexEdge, Alpha)", 2D) = "white" {}
        _NoiseTex("Erosion Noise Texture (TexNoise)", 2D) = "gray" {}
        _Color("Main Color", Color) = (1, 1, 1, 1)
        _HDRIntensity("HDR Brightness Multiplier", Range(1.0, 5.0)) = 3.0
        _Offset("UV.x Sweep Offset (1 -> 0)", Range(0.0, 1.2)) = 0.0
        _Erosion("Main Erosion Value (0.3 -> 1.0)", Range(0.0, 1.05)) = 0.30
        _EdgeFade("Edge Lifecycle Fade [0..1]", Range(0.0, 1.0)) = 1.0
        _Seed("Per-Slash Noise Offset", Float) = 0.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashEdgeAdditive"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_EdgeTex);
            SAMPLER(sampler_EdgeTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _EdgeTex_ST;
                float4 _NoiseTex_ST;
                half4 _Color;
                float _HDRIntensity;
                float _Offset;
                float _Erosion;
                float _EdgeFade;
                float _Seed;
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_EdgeFade <= 0.004)
                    discard;

                float sx = IN.uv.x + _Offset;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                float edgeAlpha = SAMPLE_TEXTURE2D(_EdgeTex, sampler_EdgeTex, float2(sx, IN.uv.y)).a;

                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.50 + _Seed * 0.23, IN.uv.y * 2.00 + _Seed * 0.11)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.92 + 0.37 + _Seed * 0.17, IN.uv.y * 3.65 + 0.61 + _Seed * 0.19)).r;
                float n = saturate((nA * 0.64 + nB * 0.36 - 0.14) / 0.72);

                // Step 4: weaker erosion so the leading edge stays crisp and readable
                float erosionEdge = max(0.0, _Erosion - 0.15);
                float erosionMask = smoothstep(erosionEdge, erosionEdge + 0.04, n);
                float alpha = edgeAlpha * erosionMask * _EdgeFade;
                if (alpha < 0.005)
                    discard;

                return half4(_Color.rgb * _HDRIntensity, alpha);
            }
            ENDHLSL
        }
    }
}
