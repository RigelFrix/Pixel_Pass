Shader "Stylized/Rain Drop"
{
    Properties
    {
        _TintColor("Drop Color", Color) = (0.86, 0.92, 0.98, 1.0)
        _FallDir("Fall Direction (XYZ)", Vector) = (-0.25, -1.0, 0.35, 0)
        _DropLen("Drop Length", Float) = 0.95
        _DropWidth("Drop Width", Float) = 0.022
        _Opacity("Opacity", Range(0, 1)) = 0.48
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+4"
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
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                float4 _FallDir;
                float _DropLen;
                float _DropWidth;
                float _Opacity;
            CBUFFER_END

            // Per-draw GPU-procedural volume parameters (zero CPU drop loop, zero Matrix4x4 uploads!)
            float4 _VolumeCenter; // xyz = camera focus world pos, w = rainTime
            float4 _VolumeSize;   // x = width, y = height, z = depth, w = minY
            float4 _FallVel;      // xyz = world fall velocity (m/s), w = unused

            struct Attributes
            {
                float4 positionOS : POSITION; // quad [-0.5..+0.5] in XY
                float2 uv : TEXCOORD0;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 seedAlpha : TEXCOORD1;
            };

            float4 RainHash4(uint id)
            {
                uint n = id * 747796405u + 2891336453u;
                n = ((n >> ((n >> 28u) + 4u)) ^ n) * 277803737u;
                n = (n >> 22u) ^ n;
                uint n2 = n * 1664525u + 1013904223u;
                uint n3 = n2 * 1664525u + 1013904223u;
                uint n4 = n3 * 1664525u + 1013904223u;
                return float4(n & 0x00FFFFFFu, n2 & 0x00FFFFFFu, n3 & 0x00FFFFFFu, n4 & 0x00FFFFFFu) * (1.0 / 16777215.0);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                float4 h = RainHash4(IN.instanceID);
                float seed = h.w;
                float speedMul = 0.84 + seed * 0.34;

                // World-space modulo wrapping keeps raindrops anchored in 3D space as the camera moves
                float3 boxSize = max(_VolumeSize.xyz, float3(4.0, 4.0, 4.0));
                float3 boxMin = float3(_VolumeCenter.x - boxSize.x * 0.5, _VolumeSize.w, _VolumeCenter.z - boxSize.z * 0.5);

                float3 worldTravel = h.xyz * boxSize + _FallVel.xyz * (speedMul * _VolumeCenter.w);
                float3 rel = frac((worldTravel - boxMin) / boxSize);
                float3 center = boxMin + rel * boxSize;

                // Smooth edge fade along box XZ borders and top/bottom
                float2 edgeXZ = abs(rel.xz * 2.0 - 1.0);
                float edgeFade = (1.0 - smoothstep(0.72, 1.0, max(edgeXZ.x, edgeXZ.y)))
                               * smoothstep(0.0, 0.10, rel.y)
                               * (1.0 - smoothstep(0.88, 1.0, rel.y));

                float3 axis = _FallDir.xyz;
                float axisLen = length(axis);
                axis = axisLen > 1e-4 ? (axis / axisLen) : float3(0.0, -1.0, 0.0);

                float3 toCam;
                if (unity_OrthoParams.w > 0.5)
                {
                    // Orthographic camera: uniform view back direction prevents edge twist (world-rain.js)
                    toCam = normalize(float3(UNITY_MATRIX_V[2].x, UNITY_MATRIX_V[2].y, UNITY_MATRIX_V[2].z));
                }
                else
                {
                    toCam = GetCameraPositionWS() - center;
                    float toCamLen = length(toCam);
                    toCam = toCamLen > 1e-4 ? (toCam / toCamLen) : float3(0.0, 0.0, 1.0);
                }

                float3 right = cross(toCam, axis);
                float rightLen = length(right);
                right = rightLen > 1e-4 ? (right / rightLen) : float3(1.0, 0.0, 0.0);

                float dropLen = _DropLen * (0.72 + 0.56 * seed);
                float dropW = _DropWidth * (0.85 + 0.30 * seed);

                // uv.y = 0 at trailing top tail (-axis), uv.y = 1 at leading bottom head (+axis)
                float3 worldPos = center
                    + right * (IN.positionOS.x * dropW)
                    + axis * (IN.positionOS.y * dropLen);

                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.seedAlpha = float2(seed, edgeFade);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float u = IN.uv.x * 2.0 - 1.0;
                float v = IN.uv.y; // 0 = top tail, 1 = leading head

                float tailTaper = lerp(0.18, 1.0, smoothstep(0.0, 0.85, v));
                float headT = saturate((v - 0.85) / 0.15);
                float headRound = sqrt(max(0.0, 1.0 - headT * headT));
                float halfW = max(tailTaper * headRound, 0.01);

                float across = 1.0 - smoothstep(halfW * 0.42, halfW, abs(u));
                float along = smoothstep(0.0, 0.84, v) * (1.0 - smoothstep(0.93, 1.0, v));

                float alpha = across * along * _Opacity * (0.62 + 0.38 * IN.seedAlpha.x) * IN.seedAlpha.y;
                clip(alpha - 0.01);

                // Subtle brighter leading droplet head
                half3 col = _TintColor.rgb * (half)(0.92 + 0.18 * smoothstep(0.65, 0.96, v));
                return half4(col, (half)alpha);
            }
            ENDHLSL
        }
    }
}
