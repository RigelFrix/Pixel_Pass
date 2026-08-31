#ifndef PIXELPASS_CUSTOM_LIGHTS_INCLUDED
#define PIXELPASS_CUSTOM_LIGHTS_INCLUDED

#include "PixelPassBanding.hlsl"
#include "../World/ShaderLibrary/PixelPassWorldClouds.hlsl"
#include "PixelPassLighting.hlsl"

#define PIXELPASS_MAX_CUSTOM_LIGHTS 8

// Uploaded by PixelPassCustomLightSystem. These stay outside UnityPerMaterial because they are
// global for the frame rather than per material.
int _PixelPassCustomLightCount;
float4 _PixelPassCustomLightPositionType[PIXELPASS_MAX_CUSTOM_LIGHTS];
float4 _PixelPassCustomLightColorIntensity[PIXELPASS_MAX_CUSTOM_LIGHTS];
float4 _PixelPassCustomLightDirectionRange[PIXELPASS_MAX_CUSTOM_LIGHTS];
float4 _PixelPassCustomLightSpotAndStepData[PIXELPASS_MAX_CUSTOM_LIGHTS];

float PixelPassCustomDistanceAttenuation(float distanceSqr, float range)
{
    float safeRange = max(range, 0.01);
    float normalizedDistance = saturate(1.0 - distanceSqr / (safeRange * safeRange));
    return normalizedDistance * normalizedDistance;
}

float3 PixelPassGetCustomLightDirection(int lightIndex, float3 positionWS, out float attenuation)
{
    float4 positionType = _PixelPassCustomLightPositionType[lightIndex];
    float4 directionRange = _PixelPassCustomLightDirectionRange[lightIndex];
    float4 spotAndStepData = _PixelPassCustomLightSpotAndStepData[lightIndex];

    int lightType = (int)(positionType.w + 0.5);
    float3 forwardDirection = normalize(directionRange.xyz);

    if (lightType == 0)
    {
        attenuation = 1.0;
        return -forwardDirection;
    }

    float3 toLight = positionType.xyz - positionWS;
    float distanceSqr = max(dot(toLight, toLight), 0.0001);
    float3 lightDirection = toLight * rsqrt(distanceSqr);
    attenuation = PixelPassCustomDistanceAttenuation(distanceSqr, directionRange.w);

    if (lightType == 2)
    {
        float3 lightToSurfaceDirection = -lightDirection;
        float coneDot = dot(forwardDirection, lightToSurfaceDirection);
        attenuation *= smoothstep(spotAndStepData.y, spotAndStepData.x, coneDot);
    }

    return lightDirection;
}

// Each custom light carries its own band count and softness, so it quantizes independently of
// the material's own shade steps.
half PixelPassEvaluateCustomLightBand(
    int lightIndex,
    float3 positionWS,
    half3 normalWS,
    out half3 lightColor,
    out half3 lightDirectionWS)
{
    float4 colorIntensity = _PixelPassCustomLightColorIntensity[lightIndex];
    float4 spotAndStepData = _PixelPassCustomLightSpotAndStepData[lightIndex];

    float attenuation;
    float3 lightDirection = PixelPassGetCustomLightDirection(lightIndex, positionWS, attenuation);
    half diffuse = saturate(dot(normalWS, lightDirection));
    diffuse *= attenuation;

    lightColor = colorIntensity.rgb * colorIntensity.a;
    lightDirectionWS = lightDirection;

    half band = PixelPassQuantizeLight(diffuse, spotAndStepData.z, spotAndStepData.w);
    return PixelPassApplyFillCloudOcclusion(band, positionWS);
}

#endif
