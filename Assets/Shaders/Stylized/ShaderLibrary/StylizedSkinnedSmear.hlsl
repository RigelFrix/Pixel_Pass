#ifndef STYLIZED_SKINNED_SMEAR_INCLUDED
#define STYLIZED_SKINNED_SMEAR_INCLUDED

// Per-bone skinned Quadratic-Bezier mesh smearing migrated 1:1 from RigelFrix.github.io (world-smear.js),
// based on Godot "Mesh smearing" (celyk) adapted for Unity SkinnedMeshRenderer.
//
// Each bound mesh carries:
//   TEXCOORD1 (float4): (restPos.xyz, 1.0) - bind-pose vertex position for seam-free 3D noise
//   TEXCOORD2 (float4): (boneIdx0, boneIdx1, boneIdx2, boneIdx3)
//   TEXCOORD3 (float4): (boneWeight0, boneWeight1, boneWeight2, boneWeight3)
//
// Bone matrix textures are 4 x 80 RGBAFloat (col 0..2 = affine matrix rows 0..2, row y = bone index).
// Active strictly on swinging arm bones (Hand=1.0, ForeArm=0.88, Arm=0.55, Shoulder=0.20).
// Zero GPU cost when _SmearStretch <= 0.001.

#define STYLIZED_SMEAR_MAX_BONES 80

TEXTURE2D(_SmearMidBoneTex);
SAMPLER(sampler_SmearMidBoneTex);
TEXTURE2D(_SmearLagBoneTex);
SAMPLER(sampler_SmearLagBoneTex);

float _SmearBoneArmWeights[STYLIZED_SMEAR_MAX_BONES];

float3 StylizedSmearHash3(float3 p)
{
    p = float3(
        dot(p, float3(127.1, 311.7, 74.7)),
        dot(p, float3(269.5, 183.3, 246.1)),
        dot(p, float3(113.5, 271.9, 124.6))
    );
    return -1.0 + 2.0 * frac(sin(p) * 43758.5453123);
}

float StylizedSmearGradNoise3D(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);

    return lerp(
        lerp(
            lerp(dot(StylizedSmearHash3(i + float3(0.0, 0.0, 0.0)), f - float3(0.0, 0.0, 0.0)),
                 dot(StylizedSmearHash3(i + float3(1.0, 0.0, 0.0)), f - float3(1.0, 0.0, 0.0)), u.x),
            lerp(dot(StylizedSmearHash3(i + float3(0.0, 1.0, 0.0)), f - float3(0.0, 1.0, 0.0)),
                 dot(StylizedSmearHash3(i + float3(1.0, 1.0, 0.0)), f - float3(1.0, 1.0, 0.0)), u.x),
            u.y
        ),
        lerp(
            lerp(dot(StylizedSmearHash3(i + float3(0.0, 0.0, 1.0)), f - float3(0.0, 0.0, 1.0)),
                 dot(StylizedSmearHash3(i + float3(1.0, 0.0, 1.0)), f - float3(1.0, 0.0, 1.0)), u.x),
            lerp(dot(StylizedSmearHash3(i + float3(0.0, 1.0, 1.0)), f - float3(0.0, 1.0, 1.0)),
                 dot(StylizedSmearHash3(i + float3(1.0, 1.0, 1.0)), f - float3(1.0, 1.0, 1.0)), u.x),
            u.y
        ),
        u.z
    );
}

float StylizedSmearFbm(float3 p)
{
    float v = 0.5 + 0.5 * StylizedSmearGradNoise3D(p);
    v = 0.68 * v + 0.32 * (0.5 + 0.5 * StylizedSmearGradNoise3D(p * 2.07 + float3(13.7, 29.3, 7.1)));
    return smoothstep(0.22, 0.76, v);
}

float StylizedGetArmBoneMask(float idxFloat)
{
    int b = (int)(idxFloat + 0.5);
    if (b >= 0 && b < STYLIZED_SMEAR_MAX_BONES)
    {
        return _SmearBoneArmWeights[b];
    }
    return 0.0;
}

float3 StylizedTransformBoneFromTex(TEXTURE2D_PARAM(boneTex, boneSampler), float idxFloat, float4 restPos4)
{
    float v = (floor(idxFloat + 0.5) + 0.5) / (float)STYLIZED_SMEAR_MAX_BONES;
    float4 r0 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.125, v), 0);
    float4 r1 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.375, v), 0);
    float4 r2 = SAMPLE_TEXTURE2D_LOD(boneTex, boneSampler, float2(0.625, v), 0);
    return float3(dot(r0, restPos4), dot(r1, restPos4), dot(r2, restPos4));
}

float3 StylizedSkinFromBoneTex(TEXTURE2D_PARAM(boneTex, boneSampler), float4 restPos4, float4 boneIdx, float4 boneW)
{
    float3 res = float3(0.0, 0.0, 0.0);
    if (boneW.x > 0.0001) res += StylizedTransformBoneFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.x, restPos4) * boneW.x;
    if (boneW.y > 0.0001) res += StylizedTransformBoneFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.y, restPos4) * boneW.y;
    if (boneW.z > 0.0001) res += StylizedTransformBoneFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.z, restPos4) * boneW.z;
    if (boneW.w > 0.0001) res += StylizedTransformBoneFromTex(TEXTURE2D_ARGS(boneTex, boneSampler), boneIdx.w, restPos4) * boneW.w;
    return res;
}

/// Applies RigelFrix Quadratic-Bezier per-bone smear in world space.
/// Leaves non-arm vertices and unbound meshes (restPosAndFlag.w < 0.5) completely untouched.
float3 StylizedApplySkinnedSmearWS(
    float3 positionWS,
    float3 normalWS,
    float4 restPosAndFlag,
    float4 boneIdx,
    float4 boneW,
    out half smearT)
{
    smearT = 0.0h;

    if (_SmearStretch <= 0.001 || restPosAndFlag.w < 0.5)
    {
        return positionWS;
    }

    float handMask = saturate(
        StylizedGetArmBoneMask(boneIdx.x) * boneW.x +
        StylizedGetArmBoneMask(boneIdx.y) * boneW.y +
        StylizedGetArmBoneMask(boneIdx.z) * boneW.z +
        StylizedGetArmBoneMask(boneIdx.w) * boneW.w
    );

    if (handMask <= 0.001)
    {
        return positionWS;
    }

    float4 restPos4 = float4(restPosAndFlag.xyz, 1.0);
    float3 skinnedMidWS = StylizedSkinFromBoneTex(TEXTURE2D_ARGS(_SmearMidBoneTex, sampler_SmearMidBoneTex), restPos4, boneIdx, boneW);
    float3 skinnedLagWS = StylizedSkinFromBoneTex(TEXTURE2D_ARGS(_SmearLagBoneTex, sampler_SmearLagBoneTex), restPos4, boneIdx, boneW);

    float3 wakeVec = skinnedLagWS - positionWS;
    float wakeLen = length(wakeVec);
    if (wakeLen <= 0.0005)
    {
        return positionWS;
    }

    float3 wakeDir = wakeVec / wakeLen;
    float trailAlign = smoothstep(-0.42, 0.38, dot(SafeNormalize(normalWS), wakeDir));

    // Seam-free 3D gradient FBM on bind-pose position (world-smear.js lines 140-148)
    float3 noisePos = float3(
        restPosAndFlag.x * _SmearNoiseScale * 1.35,
        restPosAndFlag.y * _SmearNoiseScale * 0.55,
        restPosAndFlag.z * _SmearNoiseScale * 1.35
    );
    float n = StylizedSmearFbm(noisePos);
    float streakProfile = 0.24 + 0.86 * pow(max(n, 0.0001), _SmearNoisePower);
    float t = clamp(streakProfile * _SmearStretch * handMask * trailAlign, 0.0, 1.32);

    // Quadratic Bezier interpolation through curr (t=0), mid (t=0.5), lag (t=1.0)
    float3 ctrl = 2.0 * skinnedMidWS - 0.5 * (positionWS + skinnedLagWS);
    float u = 1.0 - t;
    float3 arcWS = u * u * positionWS + 2.0 * u * t * ctrl + t * t * skinnedLagWS;

    smearT = (half)saturate(t * saturate(wakeLen * 4.5));
    return arcWS;
}

#endif
