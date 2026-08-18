#ifndef PIXELPASS_DEPTH_ONLY_PASS_INCLUDED
#define PIXELPASS_DEPTH_ONLY_PASS_INCLUDED

// Replaces UsePass "Universal Render Pipeline/Lit/DepthOnly". The outline feature reads the
// camera depth texture, so this has to apply the same vertex effects as ForwardLit.
//
// Include after URP Core.hlsl and after the material's own *Input.hlsl.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "../PixelPassVertexEffects.hlsl"

struct DepthOnlyAttributes
{
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct DepthOnlyVaryings
{
    float2 uv : TEXCOORD0;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthOnlyVaryings DepthOnlyVert(DepthOnlyAttributes input)
{
    DepthOnlyVaryings output = (DepthOnlyVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);

    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.positionCS = TransformObjectToHClip(positionOS);

    return output;
}

half DepthOnlyFrag(DepthOnlyVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

    return 0;
}

#endif
