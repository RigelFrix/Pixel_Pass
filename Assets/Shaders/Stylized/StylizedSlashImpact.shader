Shader "Stylized/Slash Impact"
{
    Properties
    {
        _Color("Impact Color (Stays Pale White on Crit)", Color) = (1, 1, 1, 1)
        _HDRIntensity("HDR Brightness Multiplier", Range(0.5, 5.0)) = 1.8
        _ImpactAlpha("Lifecycle Alpha [0..1]", Range(0.0, 1.0)) = 1.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+40"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SlashImpactAdditive"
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
                float _HDRIntensity;
                float _ImpactAlpha;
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
                if (_ImpactAlpha <= 0.002)
                    discard;

                // Step 7 canonical procedural alpha profile:
                // short taper on the left, brightest near left-center crossing the arc,
                // long needle taper to a point on the right, soft top and bottom edges.
                float xProfile = smoothstep(0.00, 0.20, IN.uv.x)
                               * (1.0 - smoothstep(0.55, 1.00, IN.uv.x));
                float yProfile = 1.0 - smoothstep(0.25, 0.50, abs(IN.uv.y - 0.5));
                float alpha = xProfile * yProfile * _ImpactAlpha * _Color.a;
                if (alpha < 0.003)
                    discard;

                return half4(_Color.rgb * _HDRIntensity, alpha);
            }
            ENDHLSL
        }
    }
}
