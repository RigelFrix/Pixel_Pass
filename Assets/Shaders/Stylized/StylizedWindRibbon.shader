Shader "Stylized/Wind Ribbon"
{
    Properties
    {
        _TintColor("Ribbon Color", Color) = (0.93, 0.96, 1.0, 1.0)
        _Head("Head Progress", Range(0, 1)) = 0.0
        _Tail("Tail Progress", Range(0, 1)) = 0.0
        _Width("Screen Pixel Width", Float) = 1.7
        _Drift("World Drift Offset", Vector) = (0, 0, 0, 0)
        _Opacity("Opacity", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+3"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                float _Head;
                float _Tail;
                float _Width;
                float4 _Drift;
                float _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;      // x = normalized arc s (0..1), y = side (-1..+1)
                float3 nextPos : TEXCOORD1; // next vertex world position along curve
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float show : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 worldA = TransformObjectToWorld(IN.positionOS.xyz) + _Drift.xyz;
                float3 worldB = TransformObjectToWorld(IN.nextPos) + _Drift.xyz;

                float4 a = TransformWorldToHClip(worldA);
                float4 b = TransformWorldToHClip(worldB);

                float wa = abs(a.w) > 1e-4 ? a.w : 1e-4;
                float wb = abs(b.w) > 1e-4 ? b.w : 1e-4;
                float2 res = max(_ScreenParams.xy, float2(1.0, 1.0));
                float2 dir = (b.xy / wb - a.xy / wa) * res;
                float dirLen = length(dir);
                dir = dirLen > 1e-4 ? (dir / dirLen) : float2(1.0, 0.0);

                float aS = IN.uv.x;
                float aSide = IN.uv.y;
                float along = saturate((aS - _Tail) / max(_Head - _Tail, 1e-3));
                float inside = step(_Tail, aS) * step(aS, _Head);
                float taper = inside * pow(max(sin(3.14159265 * along), 0.0), 0.45);

                a.xy += float2(-dir.y, dir.x) * aSide * _Width * taper / res * a.w;

                OUT.positionCS = a;
                OUT.show = inside;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                clip(IN.show - 0.5);
                return half4(_TintColor.rgb, (half)(_Opacity * IN.show));
            }
            ENDHLSL
        }
    }
}
