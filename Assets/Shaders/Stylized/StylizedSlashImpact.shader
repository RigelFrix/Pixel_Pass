Shader "Stylized/Slash Impact"
{
    Properties
    {
        _Color("Impact Color (Stays Pale White on Crit)", Color) = (1, 1, 1, 1)
        _HDRIntensity("HDR Brightness Multiplier", Range(0.5, 5.0)) = 1.8
        _ImpactAlpha("Lifecycle Alpha [0..1]", Range(0.0, 1.0)) = 1.0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test (4=LEqual, 8=Always)", Float) = 4
        _OverlayContrast("Overlay Target Contrast (0=Additive)", Range(0.0, 1.0)) = 0.0
        _CenteredProfile("Symmetric Midpoint Profile (0=Step7, 1=HitCentered)", Range(0.0, 1.0)) = 0.0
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

            // Premultiplied alpha: with dstAtten=0 (_OverlayContrast=0) this is identical to Blend SrcAlpha One;
            // on Hit-Confirmed Slash (_OverlayContrast>0), the outer feather attenuates bright underlying target
            // pixels directly behind the thin impact line so the pale-white needle stays razor-sharp over white armor.
            Blend One OneMinusSrcAlpha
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
                float _OverlayContrast;
                float _CenteredProfile;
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

                float xProfile;
                float yProfile;
                float coreFocus = 1.0;

                if (_CenteredProfile > 0.5)
                {
                    // Standalone Hit-Confirmed VFX: strictly symmetric midpoint profile centered at uv.x = 0.5
                    // (exact authoritative HitPoint), tapering symmetrically into razor-sharp needle points at both ends.
                    float distFromMid = abs(IN.uv.x - 0.5) * 2.0;
                    xProfile = 1.0 - smoothstep(0.14, 1.00, distFromMid);
                    float tipWidthFactor = lerp(1.0, 0.28, smoothstep(0.18, 1.00, distFromMid));
                    float yNorm = abs(IN.uv.y - 0.5) / max(0.05, 0.50 * tipWidthFactor);
                    yProfile = 1.0 - smoothstep(0.42, 1.00, yNorm);
                    coreFocus = 1.0 + 0.22 * (1.0 - smoothstep(0.0, 0.35, distFromMid));
                }
                else
                {
                    // Step 7 canonical procedural alpha profile:
                    // short taper on the left, brightest near left-center crossing the arc,
                    // long needle taper to a point on the right, soft top and bottom edges.
                    xProfile = smoothstep(0.00, 0.20, IN.uv.x)
                             * (1.0 - smoothstep(0.55, 1.00, IN.uv.x));
                    yProfile = 1.0 - smoothstep(0.25, 0.50, abs(IN.uv.y - 0.5));
                }

                float alpha = xProfile * yProfile * _ImpactAlpha * _Color.a;
                if (alpha < 0.003)
                    discard;

                if (_OverlayContrast <= 0.001)
                {
                    return half4(_Color.rgb * (_HDRIntensity * coreFocus * alpha), 0.0);
                }

                // Exact same thin impact quad profile, framed by a razor-thin contrast sheath on its soft
                // upper/lower edges so the piercing pale-white line never washes out over bright characters.
                float coreY = smoothstep(0.26, 0.80, yProfile);
                float coreAlpha = xProfile * coreY * _ImpactAlpha * _Color.a;
                float sheathAlpha = saturate(alpha * 0.88 * _OverlayContrast);
                return half4(_Color.rgb * (_HDRIntensity * coreFocus * coreAlpha), sheathAlpha);
            }
            ENDHLSL
        }
    }
}
