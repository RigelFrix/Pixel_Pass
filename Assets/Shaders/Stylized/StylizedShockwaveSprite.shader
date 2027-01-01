Shader "Stylized/Shockwave Sprite"
{
    Properties
    {
        [Header(Textures and Blending)]
        _MainTex ("Sprite Texture", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test (4=LEqual, 8=Always)", Float) = 8
        [Toggle] _Additive ("Additive Mode", Float) = 0

        [Header(Palette)]
        _Color ("Tint Color", Color) = (1, 1, 1, 1)
        _HDRIntensity ("HDR Intensity", Range(0.2, 4.0)) = 1.35
        _Opacity ("Master Opacity", Range(0.0, 2.0)) = 1.0
        _DepthFade ("Soft Depth Fade", Range(0.0, 1.0)) = 0.06
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+272"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StylizedShockwaveSprite"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _HDRIntensity;
                half _Opacity;
                float _Additive;
                float _DepthFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  viewDepth  : TEXCOORD2;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.color = IN.color;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.viewDepth = -posInputs.positionVS.z;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                float depthFade = 1.0;
                if (_DepthFade > 0.001)
                {
                    float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                    float rawDepth = SampleSceneDepth(screenUV);
                    float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                    depthFade = saturate((sceneEye - IN.viewDepth) / _DepthFade);
                }

                half alpha = saturate(tex.a * _Color.a * IN.color.a * _Opacity * depthFade);
                half3 rgb = tex.rgb * _Color.rgb * IN.color.rgb * _HDRIntensity;

                if (_Additive > 0.5)
                {
                    rgb *= alpha;
                }

                clip(alpha - 0.002);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
