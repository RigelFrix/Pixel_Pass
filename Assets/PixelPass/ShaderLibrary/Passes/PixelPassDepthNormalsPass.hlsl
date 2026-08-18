#ifndef PIXELPASS_DEPTH_NORMALS_PASS_INCLUDED
#define PIXELPASS_DEPTH_NORMALS_PASS_INCLUDED

// Replaces UsePass "Universal Render Pipeline/Lit/DepthNormals". OutlinedPixelate derives its
// normal edges from this buffer, so the normals here must match the deformed ForwardLit surface.
//
// Include after URP Core.hlsl and after the material's own *Input.hlsl.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "../PixelPassVertexEffects.hlsl"

struct DepthNormalsAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct DepthNormalsVaryings
{
    float2 uv : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

DepthNormalsVaryings DepthNormalsVert(DepthNormalsAttributes input)
{
    DepthNormalsVaryings output = (DepthNormalsVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);

    VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.normalWS = NormalizeNormalPerVertex(normalInputs.normalWS);
    output.positionCS = TransformObjectToHClip(positionOS);

    return output;
}

half4 DepthNormalsFrag(DepthNormalsVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

#if defined(_GBUFFER_NORMALS_OCT)
    float3 normalWS = normalize(input.normalWS);
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
    return half4(packedNormalWS, 0.0);
#else
    return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
#endif
}

#endif
