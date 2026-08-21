#ifndef SCREEN_IMPACT_FRAME_INCLUDED
#define SCREEN_IMPACT_FRAME_INCLUDED

// -----------------------------------------------------------------------------
// Vefects Easy Impact Frames — Radial distort + color grade (Custom Data).
// Sibling to PixelPass: warps/grades the already-composited frame.
//
// Custom1: Intensity, Desaturate, Contrast (Invert removed — Screen Color owns polarity)
// Custom2: Boost, Size, (LUT Core Pan unused here)
// Material: RadialDistortionAmount, Size.xy, Speed.xy, Boost base
//
// _ImpactCenter:        xy epicenter UV, z aspect
// _ImpactDistortParams: x enabled, y RadialDistortionAmount, z Size.x, w Size.y
// _ImpactDistortMotion: xy Speed, z Intensity, w Size (Custom2)
// _ImpactDistortGrade:  x Boost (particle), y Contrast, z Desaturate, w unused
// _ImpactDistortGradeBase: x material Boost (10), y Distort Radius (warp coverage)
// -----------------------------------------------------------------------------

TEXTURE2D(_ImpactNoiseTexture);

float4 _ImpactCenter;
float4 _ImpactDistortParams;
float4 _ImpactDistortMotion;
float4 _ImpactDistortGrade;
float4 _ImpactDistortGradeBase;
float _UseImpactNoise;

static const float SI_TAU = 6.2831853;

float SiHash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float SiValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = SiHash21(i);
    float b = SiHash21(i + float2(1.0, 0.0));
    float c = SiHash21(i + float2(0.0, 1.0));
    float d = SiHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float2 SiSampleNoiseXY(float2 uv)
{
    if (_UseImpactNoise > 0.5)
        return SAMPLE_TEXTURE2D(_ImpactNoiseTexture, sampler_LinearClamp, frac(uv)).rg;

    return float2(SiValueNoise(uv * 8.0), SiValueNoise(uv * 8.0 + 19.7));
}

// ASE-style CalculateContrast.
float3 SiContrast(float3 color, float contrast)
{
    float t = 0.5 * (1.0 - contrast);
    return saturate(color * contrast + t);
}

// Soft radial gate. Radius scales how far the warp reaches (1 ≈ center blob, 4+ ≈ full screen).
float ScreenImpactDistortGate(float rad, float radius)
{
    return saturate(1.0 - rad / max(0.01, radius));
}

float2 ScreenImpactDistortUV(float2 uv)
{
    if (_ImpactDistortParams.x <= 0.5)
        return uv;

    float amount = max(0.0, _ImpactDistortParams.y);
    float2 sizeBase = float2(
        max(0.01, _ImpactDistortParams.z),
        max(0.001, _ImpactDistortParams.w));
    float2 speed = _ImpactDistortMotion.xy;
    float intensity = max(0.0, _ImpactDistortMotion.z);
    float sizeMul = max(0.0, _ImpactDistortMotion.w);
    float radius = max(0.01, _ImpactDistortGradeBase.y);

    float aspect = max(0.01, _ImpactCenter.z);
    float2 epicenter = _ImpactCenter.xy;

    float2 delta = (uv - epicenter) * float2(aspect, 1.0) * 2.0;
    float rad = length(delta);
    float ang01 = frac(atan2(delta.x, delta.y) / SI_TAU);

    float2 polar = float2(ang01, rad);
    // Size scales both noise axes (Vefects Custom2 Size) and warp amplitude so lowering
    // Size actually softens the distortion instead of only changing noise frequency.
    float2 size = float2(
        max(0.001, sizeBase.x * sizeMul),
        max(0.0001, sizeBase.y * sizeMul));
    float2 noiseUV = polar * size + speed * _Time.y;
    float2 noiseSigned = (SiSampleNoiseXY(noiseUV) - 0.5) * 2.0;

    float gate = ScreenImpactDistortGate(rad, radius);
    float warp = amount * intensity * gate * sizeMul;
    float2 distort = noiseSigned * warp;
    // Match Vefects grab offset scale (no extra boost).
    return uv + float2(distort.x / aspect, distort.y);
}

// Vefects post-grab grade: Boost → Contrast → Desaturate (no Invert — Screen Color sets polarity).
float3 ScreenImpactGradeColor(float3 color)
{
    if (_ImpactDistortParams.x <= 0.5)
        return color;

    float boostParticle = max(0.0, _ImpactDistortGrade.x);
    float contrast = max(0.0, _ImpactDistortGrade.y);
    float desaturate = saturate(_ImpactDistortGrade.z);
    float boostBase = max(0.0, _ImpactDistortGradeBase.x);

    float3 graded = saturate(color * (boostBase * boostParticle));
    graded = SiContrast(graded, contrast);

    float luma = dot(graded, float3(0.299, 0.587, 0.114));
    graded = lerp(graded, luma.xxx, desaturate);
    return graded;
}

// Solid ink/paper plate from Screen Color. Crushes texture midtones so detailed /
// PixelPass-lit meshes read like flat cubes instead of blending albedo into the flash.
float3 ScreenImpactSmartRecolor(float3 graded, float3 paper, float amount)
{
    amount = saturate(amount);
    if (amount <= 0.001)
        return graded;

    float luma = dot(graded, float3(0.299, 0.587, 0.114));

    // Crush shading/texture variation, then soft-binarize to ink vs paper.
    float crush = max(4.0, _ImpactDistortGrade.y);
    luma = saturate((luma - 0.5) * crush + 0.5);
    luma = smoothstep(0.45, 0.55, luma);

    float3 ink = 1.0 - paper;
    float3 remapped = lerp(ink, paper, luma);
    return lerp(graded, remapped, amount);
}

#endif
