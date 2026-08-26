#ifndef VEFFECTS_IMPACT_FRAME_PORT_INCLUDED
#define VEFFECTS_IMPACT_FRAME_PORT_INCLUDED

// -----------------------------------------------------------------------------
// Port hit flash: Vefects polar noise warp + Boost/Contrast/Invert/Desaturate.
// Solid BW only while Invert is up. No LUT Core.
// PixelPass is muted while this is active (see OutlinedPixelateRendererFeature).
// -----------------------------------------------------------------------------

TEXTURE2D(_VefectsNoiseTexture);

float4 _VefectsCenter;   // xy epicenter UV, z aspect, w effectTime
float4 _VefectsCustom1;  // Intensity, Desaturate, Contrast, Invert
float4 _VefectsCustom2;  // Boost, Size, unused, active

static const float VF_BOOST_BASE = 10.0;
static const float VF_RADIAL_DISTORT = 0.01;
static const float2 VF_SIZE_BASE = float2(1.0, 0.01);
static const float2 VF_SPEED = float2(0.1, -0.1);
static const float VF_RADIUS = 4.0;
static const float VF_TAU = 6.2831853;

float3 VefectsContrast(float3 color, float contrast)
{
    float t = 0.5 * (1.0 - contrast);
    return saturate(color * contrast + t);
}

float VefectsMirror1(float v)
{
    float a = abs(v);
    float f = frac(a);
    return (fmod(floor(a), 2.0) >= 1.0) ? (1.0 - f) : f;
}

float2 VefectsMirrorUV(float2 uv)
{
    return float2(VefectsMirror1(uv.x), VefectsMirror1(uv.y));
}

// Aspect-corrected polar (same contract as ScreenImpactDistortUV).
void VefectsPolar(float2 uv, out float2 polar, out float rad)
{
    float aspect = max(0.01, _VefectsCenter.z);
    float2 delta = (uv - _VefectsCenter.xy) * float2(aspect, 1.0) * 2.0;
    rad = length(delta);
    float ang01 = frac(atan2(delta.x, delta.y) / VF_TAU);
    polar = float2(ang01, rad);
}

float2 VefectsDistortOffset(float2 uv)
{
    if (_VefectsCustom2.w < 0.5)
        return float2(0.0, 0.0);

    float intensity = max(0.0, _VefectsCustom1.x);
    float sizeMul = max(0.001, _VefectsCustom2.y);
    float effectTime = _VefectsCenter.w;
    float aspect = max(0.01, _VefectsCenter.z);

    float2 polar;
    float rad;
    VefectsPolar(uv, polar, rad);

    float2 size = float2(
        max(0.001, VF_SIZE_BASE.x * sizeMul),
        max(0.0001, VF_SIZE_BASE.y * sizeMul));
    float2 noiseUV = polar * size + VF_SPEED * effectTime;
    float2 noiseSigned = (SAMPLE_TEXTURE2D(_VefectsNoiseTexture, sampler_LinearRepeat, frac(noiseUV)).rg - 0.5) * 2.0;

    float gate = saturate(1.0 - rad / VF_RADIUS);
    float warp = VF_RADIAL_DISTORT * intensity * gate * sizeMul;
    float2 distort = noiseSigned * warp;
    return float2(distort.x / aspect, distort.y);
}

// Solid BW while Invert is up — Desat alone must NOT crush (Desat=1 from t=0).
// Reads screen luma and keeps the inverted black↔white plate (flash uses both tones).
float3 VefectsSolidSilhouette(float3 graded, float contrast, float invert)
{
    float amount = saturate(invert);
    if (amount < 0.001)
        return graded;

    float luma = dot(graded, float3(0.299, 0.587, 0.114));
    float crush = max(10.0, contrast);
    luma = saturate((luma - 0.5) * crush + 0.5);
    luma = step(0.5, luma);

    // graded already had Invert applied — solid locks to that inverted BW plate.
    float3 solid = luma.xxx;
    return lerp(graded, solid, amount);
}

float3 VefectsGrade(float3 screenRgb)
{
    if (_VefectsCustom2.w < 0.5)
        return screenRgb;

    float desaturate = saturate(_VefectsCustom1.y);
    float contrast = max(0.0, _VefectsCustom1.z);
    float invert = saturate(_VefectsCustom1.w);
    float boost = max(0.0, _VefectsCustom2.x);

    float3 graded = saturate(screenRgb * (VF_BOOST_BASE * boost));
    graded = VefectsContrast(graded, contrast);
    graded = lerp(graded, 1.0 - graded, invert);
    float luma = dot(graded, float3(0.299, 0.587, 0.114));
    graded = lerp(graded, luma.xxx, desaturate);
    return VefectsSolidSilhouette(graded, contrast, invert);
}

#endif
