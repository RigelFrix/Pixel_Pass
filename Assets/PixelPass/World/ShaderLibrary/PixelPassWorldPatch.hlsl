#ifndef PIXELPASS_WORLD_PATCH_INCLUDED
#define PIXELPASS_WORLD_PATCH_INCLUDED

// Shared world-space patch colouring (Dylearn albedo1/2/3 + noise thresholds).
// Consumer must declare UnityPerMaterial colours/scales and TEXTURE2D(_Albedo2Noise/_Albedo3Noise).

float3 PixelPassSamplePatchAlbedo(float3 worldPosition)
{
    float3 albedo = _Albedo1.rgb;
    float sample2 = SAMPLE_TEXTURE2D(_Albedo2Noise, sampler_PointRepeat, worldPosition.xz * _Albedo2Scale).r;
    float sample3 = SAMPLE_TEXTURE2D(_Albedo3Noise, sampler_PointRepeat, worldPosition.xz * _Albedo3Scale).r;

    if (sample2 > _Albedo2Threshold)
        albedo = _Albedo2.rgb;
    if (sample3 > _Albedo3Threshold)
        albedo = _Albedo3.rgb;

    return albedo;
}

// Returns 0 = base albedo1, 2/3 = patch overrides (matches Dylearn replace logic).
void PixelPassSamplePatchAlbedoDetailed(float3 worldPosition, out float3 albedo, out int patchIndex)
{
    albedo = _Albedo1.rgb;
    patchIndex = 0;

    float sample2 = SAMPLE_TEXTURE2D(_Albedo2Noise, sampler_PointRepeat, worldPosition.xz * _Albedo2Scale).r;
    float sample3 = SAMPLE_TEXTURE2D(_Albedo3Noise, sampler_PointRepeat, worldPosition.xz * _Albedo3Scale).r;

    if (sample2 > _Albedo2Threshold)
    {
        albedo = _Albedo2.rgb;
        patchIndex = 2;
    }

    if (sample3 > _Albedo3Threshold)
    {
        albedo = _Albedo3.rgb;
        patchIndex = 3;
    }
}

#endif
