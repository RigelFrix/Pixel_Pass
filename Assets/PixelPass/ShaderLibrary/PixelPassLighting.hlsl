#ifndef PIXELPASS_LIGHTING_INCLUDED
#define PIXELPASS_LIGHTING_INCLUDED

// Requires URP Lighting.hlsl for the Light struct.
#include "PixelPassBanding.hlsl"
#include "../World/ShaderLibrary/PixelPassWorldClouds.hlsl"

// When > 0.5, fill/custom lights are multiplied by projected cloud shade (unified scene look).
float _PPFillLightsCloudOcclusion;

// Main-light shadow attenuation is remapped from [floor, 1] so cast shadows are not crushed to black.
float _PPMainLightShadowFloor;

half PixelPassRemapMainLightShadow(half shadowAttenuation)
{
    half floor = (half)saturate(_PPMainLightShadowFloor);
    return lerp(floor, 1.0h, saturate(shadowAttenuation));
}

half PixelPassEvaluateLightBand(Light light, half3 normalWS, half stepCount, half softness)
{
    half diffuse = saturate(dot(normalWS, light.direction));
    diffuse *= light.distanceAttenuation;
    diffuse *= PixelPassRemapMainLightShadow(light.shadowAttenuation);

    return PixelPassQuantizeLight(diffuse, stepCount, softness);
}

// Dylearn toon light(): min(diffuse, get_cloud_noise(world)) on the directional light only,
// then hard ceil cuts when softness is zero. Additional/custom fill lights skip cloud min
// unless _PPFillLightsCloudOcclusion is enabled.
half PixelPassEvaluateMainLightBand(
    Light light,
    half3 normalWS,
    float3 positionWS,
    half stepCount,
    half softness)
{
    half diffuse = saturate(dot(normalWS, light.direction));
    diffuse *= light.distanceAttenuation;
    diffuse *= PixelPassRemapMainLightShadow(light.shadowAttenuation);
    diffuse = min(diffuse, (half)PixelPassSampleCloudShade(positionWS));

    if (softness <= 0.0001h)
        return PixelPassQuantizeLightDylearn(diffuse, stepCount);

    return PixelPassQuantizeLight(diffuse, stepCount, softness);
}

half PixelPassApplyFillCloudOcclusion(half lightBand, float3 positionWS)
{
    if (_PPFillLightsCloudOcclusion <= 0.5h)
        return lightBand;

    half cloud = (half)PixelPassSampleCloudShade(positionWS);
    return lightBand * cloud;
}

#endif
