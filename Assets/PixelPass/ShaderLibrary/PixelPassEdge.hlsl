#ifndef PIXELPASS_EDGE_INCLUDED
#define PIXELPASS_EDGE_INCLUDED

// Outline detection for the pixelation pass.
//
// Every tap reads the already downsampled depth and normal buffers, so a one texel step is one
// pixel of the art grid rather than one pixel of the display. That is what keeps outline weight
// constant no matter what resolution the game is running at.
//
// Include after URP Core.hlsl and Blit.hlsl, which provide sampler_PointClamp.

TEXTURE2D_X_FLOAT(_LowDepthTexture);
TEXTURE2D_X(_LowNormalTexture);

// xy is the low resolution size, zw is its texel size.
float4 _LowResolution;

float _NormalEdgeStrength;
float _DepthEdgeStrength;

// Depth step at which a silhouette starts to register, and how far past it the response ramps.
float _DepthEdgeThreshold;
float _DepthEdgeSoftness;

// How much accumulated normal difference counts as a crease.
float _NormalEdgeThreshold;

// Lets a neighbour that is slightly nearer still count as a crease rather than a silhouette,
// which stops creases from dropping out on surfaces angled away from the camera.
float _NormalEdgeDepthTolerance;

// Per axis weighting of the normal difference. Equal weights treat every facing change alike.
float4 _NormalEdgeBias;

float PixelPassSampleStoredDepth(float2 uv)
{
    return SAMPLE_TEXTURE2D_X(_LowDepthTexture, sampler_PointClamp, uv).r;
}

float3 PixelPassSampleStoredNormal(float2 uv)
{
    float3 normal = SAMPLE_TEXTURE2D_X(_LowNormalTexture, sampler_PointClamp, uv).xyz;
    return normalize(normal);
}

float PixelPassSampleDepthOffset(float2 uv, int offsetX, int offsetY)
{
    return PixelPassSampleStoredDepth(uv + float2(offsetX, offsetY) * _LowResolution.zw);
}

float3 PixelPassSampleNormalOffset(float2 uv, int offsetX, int offsetY)
{
    return PixelPassSampleStoredNormal(uv + float2(offsetX, offsetY) * _LowResolution.zw);
}

// Quantized to half steps so the silhouette darkens in flat bands rather than a gradient.
float PixelPassDepthEdgeIndicator(float2 uv, float depth)
{
    float diff = 0.0;
    diff += saturate(PixelPassSampleDepthOffset(uv, 1, 0) - depth);
    diff += saturate(PixelPassSampleDepthOffset(uv, -1, 0) - depth);
    diff += saturate(PixelPassSampleDepthOffset(uv, 0, 1) - depth);
    diff += saturate(PixelPassSampleDepthOffset(uv, 0, -1) - depth);

    float threshold = max(_DepthEdgeThreshold, 1e-6);
    float upperBound = threshold + max(_DepthEdgeSoftness, 1e-6);

    return floor(smoothstep(threshold, upperBound, diff) * 2.0) * 0.5;
}

float PixelPassNeighborNormalEdgeIndicator(float2 uv, int offsetX, int offsetY, float depth, float3 normal)
{
    float neighborDepth = PixelPassSampleDepthOffset(uv, offsetX, offsetY);
    float depthDiff = neighborDepth - depth;

    float3 neighborNormal = PixelPassSampleNormalOffset(uv, offsetX, offsetY);

    float normalDiff = dot(normal - neighborNormal, _NormalEdgeBias.xyz);
    float normalIndicator = saturate(smoothstep(-0.01, 0.01, normalDiff));
    float depthIndicator = saturate(sign(depthDiff * 0.25 + _NormalEdgeDepthTolerance));

    return (1.0 - dot(normal, neighborNormal)) * depthIndicator * normalIndicator;
}

float PixelPassNormalEdgeIndicator(float2 uv, float depth, float3 normal)
{
    float indicator = 0.0;
    indicator += PixelPassNeighborNormalEdgeIndicator(uv, 0, -1, depth, normal);
    indicator += PixelPassNeighborNormalEdgeIndicator(uv, 0, 1, depth, normal);
    indicator += PixelPassNeighborNormalEdgeIndicator(uv, -1, 0, depth, normal);
    indicator += PixelPassNeighborNormalEdgeIndicator(uv, 1, 0, depth, normal);

    return step(_NormalEdgeThreshold, indicator);
}

// Returns a multiplier for the pixel's colour: below one darkens a silhouette, above one
// brightens a crease. Depth edges win where both fire.
float PixelPassEdgeStrength(float2 uv)
{
    float depth = PixelPassSampleStoredDepth(uv);
    float3 normal = PixelPassSampleStoredNormal(uv);

    float depthEdge = _DepthEdgeStrength > 0.0 ? PixelPassDepthEdgeIndicator(uv, depth) : 0.0;
    float normalEdge = _NormalEdgeStrength > 0.0 ? PixelPassNormalEdgeIndicator(uv, depth, normal) : 0.0;

    return depthEdge > 0.0
        ? (1.0 - _DepthEdgeStrength * depthEdge)
        : (1.0 + _NormalEdgeStrength * normalEdge);
}

#endif
