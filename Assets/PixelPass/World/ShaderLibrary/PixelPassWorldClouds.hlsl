#ifndef PIXELPASS_WORLD_CLOUDS_INCLUDED
#define PIXELPASS_WORLD_CLOUDS_INCLUDED

// Projected cloud shade. Globals are published by PixelPassWorldLighting.
// Dylearn defaults live in Params/Params2; density + formation in Params3.

TEXTURE2D(_PPCloudNoise);

float4 _PPCloudParams;    // x scale, y speed, z contrast, w threshold
float4 _PPCloudParams2; // x shadowMin, y worldY, z divergeAngleDegrees, w enabled
float4 _PPCloudParams3; // x layer2Scale, y layer2ScrollMult, z densityPower, w multiplyBlend
float4 _PPCloudDirection; // xy scroll direction
float4 _PPCloudLightDir;  // xyz = Godot light_direction (basis.z / -Unity forward)

float2 PixelPassWorldRotateVec2(float2 vectorValue, float angleDegrees)
{
    float angle = angleDegrees * (PI / 180.0);
    float c = cos(angle);
    float s = sin(angle);
    return float2(vectorValue.x * c - vectorValue.y * s, vectorValue.x * s + vectorValue.y * c);
}

// Returns 0..1 shade multiplier (cloud_shadow_min .. 1). 1 = full light.
float PixelPassSampleCloudShade(float3 worldPosition)
{
    if (_PPCloudParams2.w < 0.5)
        return 1.0;

    float cloudScale = max(_PPCloudParams.x, 0.001);
    float cloudSpeed = _PPCloudParams.y;
    float cloudContrast = _PPCloudParams.z;
    float cloudThreshold = _PPCloudParams.w;
    float cloudShadowMin = _PPCloudParams2.x;
    float cloudWorldY = _PPCloudParams2.y;
    float divergeAngle = _PPCloudParams2.z;

    float layer2Scale = max(_PPCloudParams3.x, 0.001);
    float layer2ScrollMult = _PPCloudParams3.y;
    float densityPower = max(_PPCloudParams3.z, 0.01);
    float multiplyBlend = saturate(_PPCloudParams3.w);

    float3 lightDirection = _PPCloudLightDir.xyz;
    float lightY = lightDirection.y;
    if (abs(lightY) < 1e-5)
        lightY = lightY < 0.0 ? -1e-5 : 1e-5;

    float t = (cloudWorldY - worldPosition.y) / lightY;
    float3 hitPos = worldPosition + t * lightDirection;
    float invScale = 1.0 / cloudScale;

    float2 cloudDirection = _PPCloudDirection.xy;
    float2 direction1 = PixelPassWorldRotateVec2(cloudDirection, divergeAngle);
    float2 direction2 = PixelPassWorldRotateVec2(cloudDirection, -divergeAngle);
    float2 scroll1 = _Time.y * cloudSpeed * normalize(direction1 + 1e-5);
    float2 scroll2 = _Time.y * cloudSpeed * normalize(direction2 + 1e-5) * layer2ScrollMult;

    float sample1 = SAMPLE_TEXTURE2D_LOD(_PPCloudNoise, sampler_LinearRepeat, hitPos.xz * invScale + scroll1, 0).r;
    float sample2 = SAMPLE_TEXTURE2D_LOD(
        _PPCloudNoise,
        sampler_LinearRepeat,
        hitPos.xz * (invScale * layer2Scale) + scroll2,
        0).r;

    float multiplied = sample1 * sample2;
    float averaged = (sample1 + sample2) * 0.5;
    float cloudSample = lerp(averaged, multiplied, multiplyBlend);
    cloudSample = pow(saturate(cloudSample), densityPower);

    float lightValue = saturate(cloudSample + cloudThreshold);
    lightValue = (lightValue - 0.5) * cloudContrast + 0.5;
    lightValue = clamp(lightValue + cloudThreshold, cloudShadowMin, 1.0);
    return lightValue;
}

#endif
