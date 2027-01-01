#ifndef PIXELPASS_WORLD_WIND_INCLUDED
#define PIXELPASS_WORLD_WIND_INCLUDED

// 3DPixelArt_Tutorial_Vegetation global wind — one scrolling noise field for the whole scene.
// Globals are published by PixelPassWorldWind.

TEXTURE2D(_PPWindNoise);
float4 _PPWindParams;      // x scale, y speed, z strength, w swayBack
float4 _PPWindDirection;   // xyz world direction, w enabled
float _PPWindMipLevel;

float PixelPassSampleGlobalWind(float3 worldPosition, float time)
{
    if (_PPWindDirection.w < 0.5)
        return 0.0;

    float speed = time * _PPWindParams.y;
    float2 uv = worldPosition.xz * _PPWindParams.x - speed * _PPWindDirection.xz;
    float mip = max(_PPWindMipLevel, 0.0);
    float n = SAMPLE_TEXTURE2D_LOD(_PPWindNoise, sampler_LinearRepeat, uv, mip).r;
    return n * (1.0 + _PPWindParams.w) - _PPWindParams.w;
}

#endif
