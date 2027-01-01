Shader "Stylized/Slash Flecks"
{
    Properties
    {
        _Radiance("Ivory core", Range(0, 3)) = 1.25
        _Halo("Gold halo", Range(0, 1)) = 0.13
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+30" }
        Pass
        {
            Name "GildedFlecks"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Radiance, _Halo;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            // A world-space center with a view-facing sliver. Project the flight
            // direction independently for each camera, including steep cuts.
            Varyings vert(float3 centerWS : POSITION, float4 shape : TEXCOORD0,
                          float3 flightWS : TEXCOORD1, half4 color : COLOR)
            {
                Varyings o;
                float3 centerVS = TransformWorldToView(centerWS);
                float2 flight = mul((float3x3)UNITY_MATRIX_V, flightWS).xy;
                float2 axis = dot(flight, flight) > 1e-6 ? normalize(flight) : float2(0, 1);
                float pixel = 2.0 * lerp(-centerVS.z, 1.0, unity_OrthoParams.w)
                            / (abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y);
                // Keep a sub-pixel glint legible at gameplay zoom without
                // stretching a streak that points straight at the viewer.
                float width = max(shape.w, 0.62 * pixel);
                float lengthAlong = max(width, shape.z * saturate(length(flight)));
                float2 side = float2(-axis.y, axis.x);
                centerVS.xy += 2.0 * (axis * shape.x * lengthAlong + side * shape.y * width);
                o.positionCS = TransformWViewToHClip(centerVS);
                o.uv = shape.xy * 2.0;
                o.color = color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // A chipped, pointed tail and a compact hot leading facet.
                float2 p = i.uv;
                float d = abs(p.y + 0.12 * p.x) + abs(p.x) * (p.x < 0 ? 0.83 : 1.42);
                float aa = clamp(0.42 * fwidth(d), 0.10, 0.76);
                float core = 1.0 - smoothstep(0.93 - aa, 0.93 + aa, d);
                float glow = saturate(1.0 - dot(p, p) * 0.25);
                float3 gold = i.color.rgb;
                float3 light = lerp(gold, 1.0.xxx, 0.56) * (_Radiance * core);
                light += gold * (_Halo * glow * glow);
                return half4(light, core * 0.76) * i.color.a;
            }
            ENDHLSL
        }
    }
}
