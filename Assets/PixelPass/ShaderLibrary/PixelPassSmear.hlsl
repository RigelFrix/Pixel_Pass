#ifndef PIXELPASS_SMEAR_INCLUDED
#define PIXELPASS_SMEAR_INCLUDED

// Motion smear.
//
// PixelPassSmearEffect feeds this the renderer's current world position and its position from a
// few frames ago. Vertices that trail the direction of travel get stretched back toward where the
// object used to be, which reads as a hand-drawn streak. The leading face is left untouched so
// the silhouette stays readable once the frame is pixelated.
//
// Constants are declared by PIXELPASS_VERTEX_EFFECT_PROPERTIES inside UnityPerMaterial.

float PixelPassSmearHash(float n)
{
    return frac(sin(n) * 43758.5453);
}

float PixelPassSmearNoise(float3 x)
{
    float3 p = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);

    float n = p.x + p.y * 57.0 + 113.0 * p.z;

    return lerp(
        lerp(lerp(PixelPassSmearHash(n + 0.0), PixelPassSmearHash(n + 1.0), f.x),
             lerp(PixelPassSmearHash(n + 57.0), PixelPassSmearHash(n + 58.0), f.x), f.y),
        lerp(lerp(PixelPassSmearHash(n + 113.0), PixelPassSmearHash(n + 114.0), f.x),
             lerp(PixelPassSmearHash(n + 170.0), PixelPassSmearHash(n + 171.0), f.x), f.y),
        f.z);
}

float3 PixelPassApplySmear(float3 positionOS)
{
    float3 travelWS = _SmearCurrentPositionWS.xyz - _SmearPreviousPositionWS.xyz;
    float travelDistance = length(travelWS);

    if (_SmearStrength <= 0.0 || travelDistance < 1e-5)
        return positionOS;

    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 fromPivot = positionWS - _SmearCurrentPositionWS.xyz;

    // SafeNormalize keeps vertices sitting exactly on the pivot from producing a NaN direction.
    float trailing = saturate(-dot(travelWS / travelDistance, SafeNormalize(fromPivot)));

    float noise = _SmearNoiseScale > 1e-4
        ? PixelPassSmearNoise(positionWS * _SmearNoiseScale)
        : 1.0;

    // Clamped per axis rather than by magnitude, matching how the streak length is authored.
    float3 clampedTravel = clamp(travelWS, -_SmearMaxDistance.xxx, _SmearMaxDistance.xxx);
    float3 smearWS = -clampedTravel * trailing * noise * _SmearStrength;

    return TransformWorldToObject(positionWS + smearWS);
}

#endif
