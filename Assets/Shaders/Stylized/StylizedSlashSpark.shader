Shader "Stylized/Slash Spark"
{
    Properties
    {
        _Color("Spark Base Color", Color) = (1, 1, 1, 1)
        _SparkIntensity("Spark HDR Intensity (1.5 - 2.5)", Range(1.0, 4.0)) = 2.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+30"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashSparkAdditive"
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _SparkIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float along = abs(IN.uv.x * 2.0 - 1.0);
                float across = abs(IN.uv.y * 2.0 - 1.0);
                float shape = (1.0 - smoothstep(0.25, 1.0, along)) * (1.0 - smoothstep(0.15, 1.0, across));
                float alpha = shape * IN.color.a;
                if (alpha < 0.005)
                    discard;

                return half4(_Color.rgb * IN.color.rgb * _SparkIntensity, alpha);
            }
            ENDHLSL
        }
    }
}
