Shader "Stylized/Island Water"
{
    Properties
    {
        _StreamColor("Stream Base Color", Color) = (0.36, 0.70, 0.92, 1.0)
        _FallColor("Waterfall Base Color", Color) = (0.62, 0.86, 0.98, 1.0)
        _FoamColor("Foam Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _SpeedScale("Flow Speed Scale", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "IslandStreamWater"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _StreamColor;
                half4 _FallColor;
                half4 _FoamColor;
                float _SpeedScale;
            CBUFFER_END

            // Published by IslandEnvironmentAnimator from StylizedSceneLighting
            half4 _StylizedWaterLight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR; // color.r = vFall (0 = stream, 1 = waterfall)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fall : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            float WaterHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float WaterNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(WaterHash(i), WaterHash(i + float2(1.0, 0.0)), f.x),
                    lerp(WaterHash(i + float2(0.0, 1.0)), WaterHash(i + float2(1.0, 1.0)), f.x),
                    f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.fall = IN.color.r;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float f = IN.fall;
                float t = _Time.y * _SpeedScale;
                float speed = lerp(1.1, 3.2, f);
                float n = WaterNoise(float2(IN.uv.x * lerp(4.0, 9.0, f), IN.uv.y * lerp(1.2, 0.7, f) - t * speed));
                float streak = smoothstep(0.52, 0.78, n);
                float edge = smoothstep(0.62, 1.0, abs(IN.uv.x * 2.0 - 1.0));

                half3 baseCol = lerp(_StreamColor.rgb, _FallColor.rgb, (half)f);
                half foamMask = (half)saturate(streak * lerp(0.5, 0.9, f) + edge * 0.7);
                half3 col = lerp(baseCol, _FoamColor.rgb, foamMask);

                half3 wLight = _StylizedWaterLight.a > 0.01h ? _StylizedWaterLight.rgb : half3(1.0h, 1.0h, 1.0h);
                col *= wLight;
                col = MixFog(col, IN.fogFactor);

                half alpha = (half)(lerp(0.90, 0.86, f) * (1.0 - smoothstep(0.90, 1.0, abs(IN.uv.x * 2.0 - 1.0)) * 0.6));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
