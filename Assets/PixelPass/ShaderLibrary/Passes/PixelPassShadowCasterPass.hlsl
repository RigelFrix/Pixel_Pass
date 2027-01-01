#ifndef PIXELPASS_SHADOW_CASTER_PASS_INCLUDED
#define PIXELPASS_SHADOW_CASTER_PASS_INCLUDED

// Replaces UsePass "Universal Render Pipeline/Lit/ShadowCaster". A UsePass cannot run our vertex
// effects, so cast shadows would keep the un-deformed silhouette.
//
// Include after URP Core.hlsl and after the material's own *Input.hlsl.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
#include "../PixelPassVertexEffects.hlsl"

float3 _LightDirection;
float3 _LightPosition;

struct ShadowCasterAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct ShadowCasterVaryings
{
    float2 uv : TEXCOORD0;
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

float4 PixelPassGetShadowPositionHClip(float3 positionOS, float3 normalOS)
{
    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);

#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif

    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
    return ApplyShadowClamping(positionCS);
}

ShadowCasterVaryings ShadowCasterVert(ShadowCasterAttributes input)
{
    ShadowCasterVaryings output = (ShadowCasterVaryings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionOS = PixelPassApplyVertexEffects(input.positionOS.xyz);

    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.positionCS = PixelPassGetShadowPositionHClip(positionOS, input.normalOS);

    return output;
}

half4 ShadowCasterFrag(ShadowCasterVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    half4 albedoAlpha = SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    Alpha(albedoAlpha.a, _BaseColor, _Cutoff);

    return 0;
}

#endif
