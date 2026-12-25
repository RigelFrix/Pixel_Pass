Shader "Stylized/Slash Main"
{
    Properties
    {
        _MainTex("Main Brush Texture (TexMain, Alpha)", 2D) = "white" {}
        _NoiseTex("Erosion Noise Texture (TexNoise)", 2D) = "gray" {}
        _Color("Main Color", Color) = (1, 1, 1, 1)
        _Offset("UV.x Sweep Offset (1 -> 0)", Range(0.0, 1.2)) = 0.0
        _Erosion("Noise Erosion Cutoff (0.3 -> 1.0)", Range(0.0, 1.05)) = 0.30
        _Seed("Per-Slash Noise Offset", Float) = 0.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashMainUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4 _Color;
                float _Offset;
                float _Erosion;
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
                // Step 2: Slide texture UV.x from 1 -> 0 across the first half of lifetime
                float sx = IN.uv.x + _Offset;
                if (sx < 0.0 || sx > 1.0)
                    discard;

                float mainAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, float2(sx, IN.uv.y)).a;

                // Step 3: Sample tileable noise stretched 4:1 along the arc (two non-aligned taps
                // prevent visible vertical tile-seam grooves while keeping exact painterly streak stretch)
                float nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.50 + _Seed * 0.23, IN.uv.y * 2.00 + _Seed * 0.11)).r;
                float nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(IN.uv.x * 0.92 + 0.37 + _Seed * 0.17, IN.uv.y * 3.65 + 0.61 + _Seed * 0.19)).r;
                float n = saturate((nA * 0.64 + nB * 0.36 - 0.14) / 0.72);

                float erosionMask = smoothstep(_Erosion, _Erosion + 0.04, n);
                float alpha = mainAlpha * erosionMask * _Color.a;
                if (alpha < 0.01)
                    discard;

                // Intensity stays at 1.0 so bloom catches ONLY the HDR leading edge layer (Step 4)
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
