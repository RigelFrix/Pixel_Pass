Shader "Hidden/ScreenImpact/Silhouette"
{
    // Per-object tone mask for the impact flash. Drawn as an override shader, so every
    // renderer keeps its own material values (_BaseColor / _BaseMap) but resolves to ONE
    // flat tone for the whole object. That is what stops textures and detailed meshes
    // (player) from speckling when the flash floors the frame to two tones.
    //
    // R = tone      object albedo luma, constant across the object
    // G = coverage  1 where geometry drew, 0 = background/sky
    // BA = objectId 16-bit hash of the object transform, for silhouette rims

    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _ImpactSilhouetteTone("Impact Tone Override (0 = auto)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        Pass
        {
            Name "ScreenImpactSilhouette"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma editor_sync_compilation
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float _ImpactSilhouetteTone;
            CBUFFER_END

            // Fixed sample grid at a coarse mip: the taps do not depend on the fragment UV,
            // so every pixel of the object averages the same texels and lands on one tone.
            // Textures without mips fall back to 9 point taps — still flat, just rougher.
            static const float SI_TONE_LOD = 6.0;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // x = tone, yz = object id. All three are uniform per object, so carrying
                // them through the interpolator costs nothing and keeps Frag branch-free.
                float3 mask : TEXCOORD0;
            };

            float3 SiAverageBaseMap()
            {
                float3 sum = 0.0;

                UNITY_UNROLL
                for (int y = 0; y < 3; y++)
                {
                    UNITY_UNROLL
                    for (int x = 0; x < 3; x++)
                    {
                        float2 uv = (float2(x, y) + 0.5) / 3.0;
                        sum += SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_LinearClamp, uv, SI_TONE_LOD).rgb;
                    }
                }

                return sum / 9.0;
            }

            // Objects are separated by transform, not by depth: a light cube standing on a
            // light floor has no depth-independent boundary otherwise.
            float2 SiObjectId()
            {
                float3 origin = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float3 basis = float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m22);
                float3 p = frac((origin + basis * 17.317) * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yzx + 33.33);
                float id = frac((p.x + p.y) * p.z);

                float coarse = floor(id * 255.0) / 255.0;
                float fine = frac(id * 255.0);
                return float2(coarse, fine);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);

                // A material that has no _BaseColor / _BaseMap resolves to 0 here, which would
                // floor the whole object to black. Treat "absent" as neutral instead, otherwise
                // one unrecognised shader in the scene reads as a solid ink blob.
                float3 tint = _BaseColor.a > 0.0001 ? _BaseColor.rgb : 1.0;
                float3 map = SiAverageBaseMap();
                map = dot(map, float3(1.0, 1.0, 1.0)) > 0.0001 ? map : 1.0;

                float tone = saturate(dot(tint * map, float3(0.299, 0.587, 0.114)));

                // Threshold against what the colour picker shows, not linear intensity —
                // mid grey is 0.21 in linear and would always fall on the dark side.
                #ifndef UNITY_COLORSPACE_GAMMA
                tone = LinearToSRGB(tone);
                #endif

                // 0 = auto. Materials that never heard of this shader deserialize to 0.
                float overrideTone = saturate(_ImpactSilhouetteTone);
                output.mask = float3(
                    overrideTone > 0.0001 ? overrideTone : tone,
                    SiObjectId());

                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                return float4(input.mask.x, 1.0, input.mask.yz);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
