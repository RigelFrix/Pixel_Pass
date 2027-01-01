#ifndef PIXELPASS_EDGE_INCLUDED
#define PIXELPASS_EDGE_INCLUDED

// Outline detection for the pixelation pass.
//
// Every tap reads the already downsampled depth and normal buffers, so a one texel step is one
// pixel of the art grid rather than one pixel of the display. That is what keeps outline weight
// constant no matter what resolution the game is running at.
//
// Include after URP Core.hlsl and Blit.hlsl, which provide sampler_PointClamp.

// URP's Core.hlsl does not pull this in, and the adaptive outline needs Luminance /
// LinearToSRGB. Guarded upstream, so including it again costs nothing.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

TEXTURE2D_X_FLOAT(_LowDepthTexture);
TEXTURE2D_X(_LowNormalTexture);

// The graded frame at grid resolution. Needed because the outline decides its own polarity
// from the luminance it has to stand out against, not from depth and normals alone.
TEXTURE2D_X(_LowColorTexture);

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

// Adaptive polarity. 0 keeps the plain multiply, which ties outline contrast to how bright the
// pixel already is and therefore loses the silhouette in an unlit scene.
float _OutlineAdaptive;

// Luminance below which a darkening outline stops reading, and the width of the crossover.
float _OutlineAdaptiveThreshold;
float _OutlineAdaptiveSoftness;

// How far the lifted outline travels toward white.
float _OutlineAdaptiveLift;

// How many grid pixels to walk into the object when reading how lit its surface is. Wide enough
// to average across cel bands, or the outline flips polarity on every band boundary.
float _OutlineAdaptiveSmoothing;

float PixelPassSampleStoredDepth(float2 uv)
{
    return SAMPLE_TEXTURE2D_X(_LowDepthTexture, sampler_PointClamp, uv).r;
}

float3 PixelPassSampleStoredNormal(float2 uv)
{
    float3 normal = SAMPLE_TEXTURE2D_X(_LowNormalTexture, sampler_PointClamp, uv).xyz;
    return normalize(normal);
}

float3 PixelPassSampleStoredColor(float2 uv)
{
    return SAMPLE_TEXTURE2D_X(_LowColorTexture, sampler_PointClamp, uv).rgb;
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

float PixelPassPerceptualLuma(float3 color)
{
    float luma = saturate(Luminance(color));

    // Compared against what the colour picker shows rather than linear intensity, so the
    // threshold slider means the same thing an artist sees. Mid grey is 0.21 in linear and
    // would otherwise always fall on the dark side.
    #ifndef UNITY_COLORSPACE_GAMMA
    luma = LinearToSRGB(luma);
    #endif

    return luma;
}

// Screen-space depth gradient. Points toward the background; the object interior is behind us.
float2 PixelPassEdgeDepthGradient(float2 uv)
{
    return float2(
        PixelPassSampleDepthOffset(uv, 1, 0) - PixelPassSampleDepthOffset(uv, -1, 0),
        PixelPassSampleDepthOffset(uv, 0, 1) - PixelPassSampleDepthOffset(uv, 0, -1));
}

// Direction from the silhouette into the body of the object it belongs to.
float2 PixelPassEdgeInwardDirection(float2 uv)
{
    float2 gradient = PixelPassEdgeDepthGradient(uv);
    float length2 = dot(gradient, gradient);
    return length2 > 1e-12 ? -gradient * rsqrt(length2) : float2(0.0, 0.0);
}

// Direction from the silhouette toward whatever sits behind it along the depth step.
float2 PixelPassEdgeOutwardDirection(float2 uv)
{
    float2 gradient = PixelPassEdgeDepthGradient(uv);
    float length2 = dot(gradient, gradient);
    return length2 > 1e-12 ? gradient * rsqrt(length2) : float2(0.0, 0.0);
}

// One tap along the inward walk. Taps that fall past a silhouette are dropped so a thin object
// cannot average in whatever is behind it.
void PixelPassAccumulateSurface(
    float2 uv, float2 offset, float depth, inout float3 sum, inout float weight)
{
    float2 tapUv = uv + offset;
    float w = 1.0 - step(_DepthEdgeThreshold, PixelPassSampleStoredDepth(tapUv) - depth);
    sum += PixelPassSampleStoredColor(tapUv) * w;
    weight += w;
}

// How lit the surface under this outline is.
//
// Read from a short walk into the object rather than from the outline pixel itself. The edge
// pixel alone is a terrible sample: cel shading puts hard bands across a surface, so a threshold
// on one pixel flips polarity wherever a band boundary crosses it and the outline breaks into
// alternating light and dark runs. Averaging across the bands leaves only the large scale
// difference between a lit and an unlit part of the object, which is the thing worth reacting to.
float PixelPassEdgeSurfaceLuma(float2 uv, float depth, float3 color)
{
    float2 inward = PixelPassEdgeInwardDirection(uv);
    float span = max(_OutlineAdaptiveSmoothing, 0.0);

    if (span <= 0.0001 || dot(inward, inward) < 0.5)
        return PixelPassPerceptualLuma(color);

    float2 stride = inward * span * 0.25 * _LowResolution.zw;

    float3 sum = color;
    float weight = 1.0;
    PixelPassAccumulateSurface(uv, stride, depth, sum, weight);
    PixelPassAccumulateSurface(uv, stride * 2.0, depth, sum, weight);
    PixelPassAccumulateSurface(uv, stride * 3.0, depth, sum, weight);
    PixelPassAccumulateSurface(uv, stride * 4.0, depth, sum, weight);

    return PixelPassPerceptualLuma(sum / weight);
}

// One tap along the outward walk. Only farther depth counts so we read the backdrop, not
// the near side of the same object.
void PixelPassAccumulateBackground(
    float2 uv, float2 offset, float depth, inout float3 sum, inout float weight)
{
    float2 tapUv = uv + offset;
    float w = step(_DepthEdgeThreshold, PixelPassSampleStoredDepth(tapUv) - depth);
    sum += PixelPassSampleStoredColor(tapUv) * w;
    weight += w;
}

// How bright the field behind this silhouette edge is.
//
// A mid-tone object used to pick one polarity for its whole outline because only the inward
// surface walk ran. Reading the backdrop per edge lets the rim react to black void, bright
// ground, emissive props, and other local context while the inward walk still keeps cel bands
// from flipping polarity on every shade step.
float PixelPassEdgeBackgroundLuma(float2 uv, float depth)
{
    float2 outward = PixelPassEdgeOutwardDirection(uv);
    float span = max(_OutlineAdaptiveSmoothing, 0.0);

    if (span <= 0.0001 || dot(outward, outward) < 0.5)
        return PixelPassPerceptualLuma(PixelPassSampleStoredColor(uv));

    float2 stride = outward * span * 0.25 * _LowResolution.zw;

    float3 sum = 0.0;
    float weight = 0.0;
    PixelPassAccumulateBackground(uv, stride, depth, sum, weight);
    PixelPassAccumulateBackground(uv, stride * 2.0, depth, sum, weight);
    PixelPassAccumulateBackground(uv, stride * 3.0, depth, sum, weight);
    PixelPassAccumulateBackground(uv, stride * 4.0, depth, sum, weight);

    // Open sky / empty void: treat as dark so mid-tone silhouettes lift against it.
    if (weight <= 0.0)
        return 0.0;

    return PixelPassPerceptualLuma(sum / weight);
}

// Dark surfaces must lift; bright surfaces can darken; mid-tones contrast with the backdrop.
float PixelPassEdgeAdaptivePolarity(float surfaceLuma, float backgroundLuma)
{
    float softness = max(_OutlineAdaptiveSoftness, 1e-4);
    float low = _OutlineAdaptiveThreshold - softness;
    float high = _OutlineAdaptiveThreshold + softness;

    if (surfaceLuma < low)
        return 1.0;

    if (surfaceLuma > high)
        return 0.0;

    return backgroundLuma < _OutlineAdaptiveThreshold ? 1.0 : 0.0;
}

// Applies the stored edge response to a pixel. Below one the stored value is a silhouette,
// above one a crease, exactly one means no edge — see PixelPassEdgeStrength.
float3 PixelPassApplyEdge(float3 color, float2 uv, float edge)
{
    // Creases (edge above one) already brighten and exactly one means no edge, so only the
    // darkening silhouette has a polarity to lose.
    if (edge >= 1.0)
        return color * edge;

    // Depth Edge Strength above 1 drives the stored multiplier negative, which would flip the
    // colour and clamp to a flat black that carries no shading at all. Working from a saturated
    // amount instead keeps a strong setting at "fully black" rather than "inverted".
    float amount = saturate(1.0 - edge);
    // Hard black silhouettes — partial darkening leaves object colour on the edge and reads as bleed
    // once the low-res composite is upscaled with sub-pixel motion.
    float3 darkened = amount > 0.001 ? 0.0 : color;

    if (_OutlineAdaptive <= 0.5)
        return darkened;

    float depth = PixelPassSampleStoredDepth(uv);
    float surfaceLuma = PixelPassEdgeSurfaceLuma(uv, depth, color);
    float backgroundLuma = PixelPassEdgeBackgroundLuma(uv, depth);

    // Quantized like the depth indicator: the outline should switch in flat bands rather than
    // gradient along the silhouette.
    float polarity = floor(PixelPassEdgeAdaptivePolarity(surfaceLuma, backgroundLuma) * 2.0) * 0.5;

    // A blend toward white, not a gain. A gain cannot brighten a pixel that is already black,
    // which is the exact case an unlit scene produces.
    float3 lifted = lerp(color, 1.0, saturate(amount * _OutlineAdaptiveLift));

    return lerp(darkened, lifted, polarity);
}

#endif
