#ifndef STYLIZED_COMMON_INCLUDED
#define STYLIZED_COMMON_INCLUDED

// Shared helpers for RigelFrix stylized URP 17 shaders.
// Include after URP Core.hlsl and Lighting.hlsl.

#include "../../../PixelPass/World/ShaderLibrary/PixelPassWorldClouds.hlsl"

// Published per frame by CameraOcclusionBroadcaster (camera view space, OpenGL -Z forward).
float4 _PixelPassPlayerViewPos;
float _PixelPassSeeThroughRadius;

// Published per frame by IslandEnvironmentAnimator / StylizedSceneLighting (world-island.js LAMP_GLSL).
#define STYLIZED_MAX_LAMPS 16
float4 _StylizedLampLights[STYLIZED_MAX_LAMPS]; // xyz = world pos, w = radius
int _StylizedLampCount;
float _StylizedLampGain;
float _StylizedLampPoolMin;

// Exact RigelFrix world-island.js lampAt / LAMP_LIGHT quadratic warm ground pools (LAMP_COLOUR = 1.0, 0.66, 0.26).
half3 StylizedEvaluateLampPools(float3 positionWS, half3 albedo)
{
    int count = min(_StylizedLampCount, STYLIZED_MAX_LAMPS);
    float gain = max(_StylizedLampGain, _StylizedLampPoolMin);
    if (count <= 0 || gain <= 0.001)
    {
        return half3(0.0h, 0.0h, 0.0h);
    }

    float k = 0.0;
    UNITY_LOOP for (int i = 0; i < count; ++i)
    {
        float4 lp = _StylizedLampLights[i];
        float3 d = positionWS - lp.xyz;
        float r2 = max(lp.w * lp.w, 0.01);
        float f = max(0.0, 1.0 - dot(d, d) / r2);
        k += f * f;
    }

    return (albedo * 0.85h + 0.04h) * half3(1.0h, 0.66h, 0.26h) * (half)(k * gain);
}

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

// Exact Three.js HemisphereLight evaluation: mix(ground, sky, normalWS.y * 0.5 + 0.5).
// Avoids Unity Trilight SampleSH's ~25% darkening on upward surfaces and keeps Indirect Grass,
// Terrain, Foliage, and Props 100% matched in cast shadows.
half3 StylizedSampleHemisphereAmbient(half3 normalWS)
{
    half hemiT = saturate(normalWS.y * 0.5h + 0.5h);
    return lerp((half3)unity_AmbientGround.rgb, (half3)unity_AmbientSky.rgb, hemiT);
}

// Migrated from RigelFrix.github.io (world-island.js makeRamp + Three.js MeshToonMaterial):
// 3-band stylized toon ramp ([76, 158, 252]/255 at u = 0.46, 0.64) for NdotL self-shading,
// multiplied by cast shadowAtten so cast shadows cut 100% of direct sun and let the cool
// sky HemisphereLight own the shadow color cleanly (matching Three.js PCFShadowMap).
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
    return ramp * saturate(shadowAtten);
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
