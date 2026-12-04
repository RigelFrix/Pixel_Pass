#ifndef STYLIZED_COMMON_INCLUDED
#define STYLIZED_COMMON_INCLUDED

// Shared helpers for RigelFrix stylized URP 17 shaders.
// Include after URP Core.hlsl and Lighting.hlsl.

#include "../../../PixelPass/World/ShaderLibrary/PixelPassWorldClouds.hlsl"

// Published per frame by CameraOcclusionBroadcaster (camera view space, OpenGL -Z forward).
float4 _PixelPassPlayerViewPos;
float _PixelPassSeeThroughRadius;

static const float kStylizedBayer4x4[16] =
{
    0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
    12.0 / 16.0, 4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
    3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
    15.0 / 16.0, 7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
};

// URP 17 _CLUSTER_LIGHT_LOOP reads inputData.positionWS and inputData.normalizedScreenSpaceUV
// inside LIGHT_LOOP_BEGIN. Call once at the top of Frag before any additional-light loop.
void StylizedInitForwardInputData(float3 positionWS, float4 positionCS, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
}

half StylizedSafePow(half baseVal, half exponent)
{
    return pow(max(baseVal, 0.0001h), exponent);
}

half StylizedLuminance(half3 rgb)
{
    return dot(rgb, half3(0.299h, 0.587h, 0.114h));
}

// Samples PixelPassWorldLighting's projected cloud shadows and blends by material strength.
half StylizedSampleCloudShade(float3 positionWS, half cloudStrength)
{
    half rawCloud = (half)PixelPassSampleCloudShade(positionWS);
    return lerp(1.0h, rawCloud, saturate(cloudStrength));
}

// Migrated from RigelFrix.github.io (world-island.js makeRamp):
// 3-band crisp stylized toon ramp with soft edges (defaults: [76, 158, 252]/255 at u = 0.46, 0.64).
half StylizedEvaluateThreeBandRamp(
    half ndotl,
    half shadowAtten,
    half edge1,
    half edge2,
    half softness,
    half level0,
    half level1,
    half level2)
{
    half u = saturate(ndotl * 0.5h + 0.5h);
    half soft = max(softness, 0.001h);
    half t1 = smoothstep(edge1 - soft, edge1 + soft, u);
    half t2 = smoothstep(edge2 - soft, edge2 + soft, u);
    half ramp = lerp(level0, level1, t1);
    ramp = lerp(ramp, level2, t2);
    return lerp(level0, ramp, saturate(shadowAtten));
}

// Migrated from RigelFrix.github.io (world-island.js occlude):
// Screen-space dither cutout for scenery sitting between the camera and the player chest.
void StylizedApplySeeThroughDither(float3 positionWS, float4 positionCS, half enabled)
{
    if (enabled < 0.5h || _PixelPassPlayerViewPos.w < 0.5 || _PixelPassSeeThroughRadius <= 0.01)
    {
        return;
    }

    float3 viewPos = TransformWorldToView(positionWS);
    // Unity view space looks along -Z, so fragments closer to the camera have larger Z.
    if (viewPos.z <= _PixelPassPlayerViewPos.z + 0.9)
    {
        return;
    }

    float radialDist = length(viewPos.xy - _PixelPassPlayerViewPos.xy);
    if (radialDist >= _PixelPassSeeThroughRadius)
    {
        return;
    }

    float fade = smoothstep(_PixelPassSeeThroughRadius, _PixelPassSeeThroughRadius * 0.45, radialDist);
    uint2 px = uint2(positionCS.xy) & 3u;
    float threshold = kStylizedBayer4x4[px.y * 4u + px.x];
    clip(threshold - fade * 0.85);
}

#endif
