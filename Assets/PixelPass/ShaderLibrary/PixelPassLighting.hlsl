#ifndef PIXELPASS_LIGHTING_INCLUDED
#define PIXELPASS_LIGHTING_INCLUDED

// Requires URP Lighting.hlsl for the Light struct.
#include "PixelPassBanding.hlsl"

half PixelPassEvaluateLightBand(Light light, half3 normalWS, half stepCount, half softness)
{
    half diffuse = saturate(dot(normalWS, light.direction));
    diffuse *= light.distanceAttenuation;
    diffuse *= light.shadowAttenuation;

    return PixelPassQuantizeLight(diffuse, stepCount, softness);
}

#endif
