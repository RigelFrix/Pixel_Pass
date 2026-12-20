#ifndef STYLIZED_KNOCKBACK_SMEAR_COMMON_INCLUDED
#define STYLIZED_KNOCKBACK_SMEAR_COMMON_INCLUDED

// Shared math & lighting helpers for Knockback Spiky Streak Motion Smear.
// Directly borrows RigelFrix's 3D gradient FBM and 4x80 RGBAFloat GPU bone-matrix skinning
// from StylizedSkinnedSmear.hlsl, plus matched 2-tone cel lighting from Stylized/Character Lit.

#define KB_SMEAR_MAX_BONES 80

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);

// Optional scene climate globals published by StylizedSceneLighting (matches Stylized/Character Lit)
half _StylizedCharLightActive;
half4 _StylizedCharAmbientGlobal;
half4 _StylizedCharKeyGlobal;

float3 KnockbackSmearHash3(float3 p)
{
    p = float3(
        dot(p, float3(127.1, 311.7, 74.7)),
        dot(p, float3(269.5, 183.3, 246.1)),
        dot(p, float3(113.5, 271.9, 124.6))
    );
    return -1.0 + 2.0 * frac(sin(p) * 43758.5453123);
}

float KnockbackSmearGradNoise3D(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);

    return lerp(
        lerp(
            lerp(dot(KnockbackSmearHash3(i + float3(0.0, 0.0, 0.0)), f - float3(0.0, 0.0, 0.0)),
                 dot(KnockbackSmearHash3(i + float3(1.0, 0.0, 0.0)), f - float3(1.0, 0.0, 0.0)), u.x),
            lerp(dot(KnockbackSmearHash3(i + float3(0.0, 1.0, 0.0)), f - float3(0.0, 1.0, 0.0)),
                 dot(KnockbackSmearHash3(i + float3(1.0, 1.0, 0.0)), f - float3(1.0, 1.0, 0.0)), u.x),
            u.y
        ),
        lerp(
            lerp(dot(KnockbackSmearHash3(i + float3(0.0, 0.0, 1.0)), f - float3(0.0, 0.0, 1.0)),
                 dot(KnockbackSmearHash3(i + float3(1.0, 0.0, 1.0)), f - float3(1.0, 0.0, 1.0)), u.x),
            lerp(dot(KnockbackSmearHash3(i + float3(0.0, 1.0, 1.0)), f - float3(0.0, 1.0, 1.0)),
                 dot(KnockbackSmearHash3(i + float3(1.0, 1.0, 1.0)), f - float3(1.0, 1.0, 1.0)), u.x),
            u.y
        ),
        u.z
    );
}

float KnockbackSmearFbm3D(float3 p)
{
    float v = 0.5 + 0.5 * KnockbackSmearGradNoise3D(p);
    v = 0.68 * v + 0.32 * (0.5 + 0.5 * KnockbackSmearGradNoise3D(p * 2.07 + float3(13.7, 29.3, 7.1)));
    return smoothstep(0.20, 0.78, v);
}

float3 KnockbackSmearHash13(float p)
{
    float3 p3 = frac(float3(p, p, p) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xxy + p3.yzz) * p3.zyx);
}

float KnockbackSmearHash21(float2 p)
{
    p = frac(p * float2(127.1, 311.7));
    p += dot(p, p + 19.19);
    return frac(p.x * p.y);
}

float KnockbackSmearNoise2D(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float a = KnockbackSmearHash21(i);
    float b = KnockbackSmearHash21(i + float2(1.0, 0.0));
    float c = KnockbackSmearHash21(i + float2(0.0, 1.0));
    float d = KnockbackSmearHash21(i + float2(1.0, 1.0));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float3 KnockbackTransformPointFromTex(TEXTURE2D_PARAM(boneTex, boneSampler), float idxFloat, float4 restPos4)
{
    float v = (floor(idxFloat + 0.5) + 0.5) / (float)KB_SMEAR_MAX_BONES;
    float4 r0 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.125, v), 0);
    float4 r1 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.375, v), 0);
    float4 r2 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.625, v), 0);
    return float3(dot(r0, restPos4), dot(r1, restPos4), dot(r2, restPos4));
}

float3 KnockbackTransformNormalFromTex(TEXTURE2D_PARAM(boneTex, boneSampler), float idxFloat, float3 restNorm)
{
    float v = (floor(idxFloat + 0.5) + 0.5) / (float)KB_SMEAR_MAX_BONES;
    float3 r0 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.125, v), 0).xyz;
    float3 r1 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.375, v), 0).xyz;
    float3 r2 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.625, v), 0).xyz;
    return float3(dot(r0, restNorm), dot(r1, restNorm), dot(r2, restNorm));
}

float3 KnockbackSkinPoint(TEXTURE2D_PARAM(boneTex, boneSampler), float4 restPos4, float4 boneIdx, float4 boneW)
{
    float3 res = float3(0.0, 0.0, 0.0);
    if (boneW.x > 0.0001) res += KnockbackTransformPointFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.x, restPos4) * boneW.x;
    if (boneW.y > 0.0001) res += KnockbackTransformPointFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.y, restPos4) * boneW.y;
    if (boneW.z > 0.0001) res += KnockbackTransformPointFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.z, restPos4) * boneW.z;
    if (boneW.w > 0.0001) res += KnockbackTransformPointFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.w, restPos4) * boneW.w;
    return res;
}

float3 KnockbackSkinNormal(TEXTURE2D_PARAM(boneTex, boneSampler), float3 restNorm, float4 boneIdx, float4 boneW)
{
    float3 res = float3(0.0, 0.0, 0.0);
    if (boneW.x > 0.0001) res += KnockbackTransformNormalFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.x, restNorm) * boneW.x;
    if (boneW.y > 0.0001) res += KnockbackTransformNormalFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.y, restNorm) * boneW.y;
    if (boneW.z > 0.0001) res += KnockbackTransformNormalFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.z, restNorm) * boneW.z;
    if (boneW.w > 0.0001) res += KnockbackTransformNormalFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.w, restNorm) * boneW.w;
    return SafeNormalize(res);
}

// Matches Stylized/Character Lit ambient + 2-tone cel lighting so smears seamlessly inherit the character's rendered colors
half3 KnockbackEvaluateMatchedCharColor(half3 rawAlbedo, half3 normalWS)
{
    Light mainLight = GetMainLight();
    half ndotl = dot(normalWS, (half3)mainLight.direction);
    half cel = smoothstep(0.08h, 0.52h, ndotl * 0.5h + 0.5h);
    half3 amb = _StylizedCharLightActive > 0.5h ? _StylizedCharAmbientGlobal.rgb : half3(0.28h, 0.30h, 0.40h);
    half3 key = _StylizedCharLightActive > 0.5h ? _StylizedCharKeyGlobal.rgb : half3(0.28h, 0.26h, 0.23h);
    half3 shadowPole = rawAlbedo * (amb * 1.25h + half3(0.22h, 0.25h, 0.34h));
    half3 litPole = rawAlbedo * (0.94h + key * 0.35h) + rawAlbedo * (half3)mainLight.color * 0.16h;
    return saturate(lerp(shadowPole, litPole, cel));
}

#endif
