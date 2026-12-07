Shader "Stylized/Rain Splash"
{
    Properties
    {
        _TintColor("Splash Color", Color) = (0.88, 0.93, 0.98, 1.0)
        _Opacity("Opacity", Range(0, 1)) = 0.52
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+2"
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
            Offset -2, -2

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                float _Opacity;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _SplashParam) // x = age01, y = radius, z = spinRad, w = intensity
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION; // flat XZ quad [-0.5..+0.5]
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 splashParam : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);

                float4 param = UNITY_ACCESS_INSTANCED_PROP(Props, _SplashParam);
                float radius = max(param.y, 0.05);

                // Must use TransformObjectToWorld (UNITY_MATRIX_M) — raw unity_ObjectToWorld is NOT
                // remapped to unity_ObjectToWorldArray[unity_InstanceID] in URP 17 instancing!
                float3 center = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 worldPos = center + float3(IN.positionOS.x * (radius * 2.0), 0.035, IN.positionOS.z * (radius * 2.0));

                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.splashParam = param;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float age = saturate(IN.splashParam.x);
                float spin = IN.splashParam.z;
                float intensity = IN.splashParam.w;

                float2 p = IN.uv * 2.0 - 1.0;
                float d = length(p);
                if (d > 1.0) discard;

                // Expanding concentric water ripple (world-rain.js)
                float ringR = lerp(0.12, 0.92, sqrt(age));
                float ringW = lerp(0.11, 0.045, age);
                float ring = exp(-pow((d - ringR) / max(ringW, 0.01), 2.0));

                // 5-spoke crown splash droplets bursting outward early in age
                float ang = atan2(p.y, p.x) + spin;
                float spokes = pow(max(0.0, cos(ang * 5.0)), 6.0);
                float crownR = lerp(0.08, 0.56, age);
                float crown = spokes * exp(-pow((d - crownR) / 0.095, 2.0)) * (1.0 - smoothstep(0.50, 0.92, age));

                float fade = pow(saturate(1.0 - age), 1.5) * _Opacity * intensity;
                float alpha = saturate(ring * 0.85 + crown * 0.78) * fade;
                clip(alpha - 0.01);

                return half4(_TintColor.rgb, (half)alpha);
            }
            ENDHLSL
        }
    }
}
