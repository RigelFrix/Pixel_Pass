#ifndef SCREEN_IMPACT_FRAME_INCLUDED
#define SCREEN_IMPACT_FRAME_INCLUDED

// -----------------------------------------------------------------------------
// Vefects Easy Impact Frames — Radial distort + color grade + LUT Core.
// Sibling to PixelPass: warps/grades the already-composited frame.
//
// Custom1: Intensity, Desaturate, Contrast (Invert removed — Screen Color owns polarity)
// Custom2: Boost, Size, LUT Core Pan
// Material: RadialDistortionAmount, Size.xy, Speed.xy, Boost base, LUT Core*
//
// _ImpactCenter:        xy epicenter UV, z aspect, w effectTime (elapsed, not Time.y)
// _ImpactDistortParams: x enabled, y RadialDistortionAmount, z Size.x, w Size.y
// _ImpactDistortMotion: xy Speed, z Intensity, w Size (Custom2)
// _ImpactDistortGrade:  x Boost (particle), y Contrast, z Desaturate, w unused
// _ImpactDistortGradeBase: x material Boost (10), y Distort Radius (warp coverage)
// _ImpactLutCoreParams: x enabled, y Amount, z Amplitude, w DistortAmount
// _ImpactLutCoreMotion: x Pan (0→1), y Size28 (Custom2 Size), zw unused
// _ImpactSilhouetteParams: x floor enabled, y tone threshold, z rim width (px), w floor mode
//                          (0 Silhouette = objects always ink, 1 Tone = albedo picks the pole)
// _ImpactSilhouetteTexel:  xy 1/screen size, zw screen size
// -----------------------------------------------------------------------------

TEXTURE2D(_ImpactNoiseTexture);
TEXTURE2D(_ImpactLutCoreMask);
TEXTURE2D_X(_ImpactSilhouette);
// Use Core's sampler_PointRepeat / sampler_LinearClamp — do not redeclare them
// (redefinition breaks this blit and clears the frame for the flash duration).
SAMPLER(sampler_ImpactLutCoreMask);

float4 _ImpactCenter;
float4 _ImpactDistortParams;
float4 _ImpactDistortMotion;
float4 _ImpactDistortGrade;
float4 _ImpactDistortGradeBase;
float4 _ImpactLutCoreParams;
float4 _ImpactLutCoreMotion;
float4 _ImpactSilhouetteParams;
float4 _ImpactSilhouetteTexel;
float _UseImpactNoise;
float _UseImpactLutCoreMask;

static const float SI_TAU = 6.2831853;
static const float2 SI_LUT_CORE_NOISE_SIZE = float2(1.0, 0.01);
static const float2 SI_LUT_CORE_NOISE_SPEED = float2(3.333, 10.0);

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

// Vefects samples blue noise; frac keeps polar noise tiling for our warp path.
float2 SiSampleNoiseXY(float2 uv)
{
    // Always init — DXC flags early-return SAMPLE paths as "potentially uninitialized".
    float2 procedural = float2(SiValueNoise(uv * 8.0), SiValueNoise(uv * 8.0 + 19.7));
    if (_UseImpactNoise > 0.5)
        return SAMPLE_TEXTURE2D(_ImpactNoiseTexture, sampler_LinearClamp, frac(uv)).rg;
    return procedural;
}

float SiSampleNoiseRLut(float2 uv)
{
    float procedural = SiValueNoise(uv * 8.0);
    if (_UseImpactNoise > 0.5)
        return SAMPLE_TEXTURE2D(_ImpactNoiseTexture, sampler_LinearClamp, uv).r;
    return procedural;
}

float SiMirror1(float v)
{
    float a = abs(v);
    float f = frac(a);
    return (fmod(floor(a), 2.0) >= 1.0) ? (1.0 - f) : f;
}

// Edge-safe sample UV — saturate() hard-cuts warp at screen borders.
float2 ScreenImpactMirrorUV(float2 uv)
{
    return float2(SiMirror1(uv.x), SiMirror1(uv.y));
}

// ASE-style CalculateContrast.
float3 SiContrast(float3 color, float contrast)
{
    float t = 0.5 * (1.0 - contrast);
    return saturate(color * contrast + t);
}

// Soft radial gate for warp only (Effect 1). Radius scales reach; Intensity 0 disables warp.
float ScreenImpactDistortGate(float rad, float radius)
{
    return saturate(1.0 - rad / max(0.01, radius));
}

// Warp polar: aspect-corrected so our distortion stays circular on screen.
void ScreenImpactPolar(float2 uv, out float2 polar, out float rad, out float sphereGate)
{
    float aspect = max(0.01, _ImpactCenter.z);
    float2 epicenter = _ImpactCenter.xy;
    float2 delta = (uv - epicenter) * float2(aspect, 1.0) * 2.0;
    rad = length(delta);
    float ang01 = frac(atan2(delta.x, delta.y) / SI_TAU);
    polar = float2(ang01, rad);
    sphereGate = saturate(1.0 - rad);
}

// Vefects Impact Frame polar: UV*2-1, NO aspect (billboard UV space).
void ScreenImpactPolarVefects(float2 uv, out float2 polar, out float rad, out float sphereGate)
{
    float2 epicenter = _ImpactCenter.xy;
    float2 delta = (uv - epicenter) * 2.0;
    rad = length(delta);
    float ang01 = frac(atan2(delta.x, delta.y) / SI_TAU);
    polar = float2(ang01, rad);
    sphereGate = saturate(1.0 - rad);
}

float2 ScreenImpactDistortUV(float2 uv)
{
    // DistortParams.x = warp enable (separate from grade).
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

    float2 polar;
    float rad;
    float sphereGate;
    ScreenImpactPolar(uv, polar, rad, sphereGate);

    float2 size = float2(
        max(0.001, sizeBase.x * sizeMul),
        max(0.0001, sizeBase.y * sizeMul));
    float2 noiseUV = polar * size + speed * _ImpactCenter.w;
    float2 noiseSigned = (SiSampleNoiseXY(noiseUV) - 0.5) * 2.0;

    float gate = ScreenImpactDistortGate(rad, radius);
    float warp = amount * intensity * gate * sizeMul;
    float2 distort = noiseSigned * warp;
    float aspect = max(0.01, _ImpactCenter.z);
    return uv + float2(distort.x / aspect, distort.y);
}

// Vefects post-grab grade: Boost → Contrast → Desaturate.
// GradeBase.z = grade enable (independent of warp / Effect 1).
float3 ScreenImpactGradeColor(float3 color)
{
    if (_ImpactDistortGradeBase.z <= 0.5)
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

// _ImpactSilhouette: R per-object tone, G coverage, BA 16-bit object id.
float4 SiSampleSilhouette(float2 uv)
{
    return SAMPLE_TEXTURE2D_X(_ImpactSilhouette, sampler_PointClamp, saturate(uv));
}

// Floor the frame to two tones using the per-object mask instead of per-pixel luma.
// paper = Screen Color (the field), ink = 1 - paper. Screen Color owns polarity: a black
// Screen Color swaps which pole is which.
//
// Params.w picks how a covered pixel resolves:
//   0 Silhouette — every object floods with ink, only the background stays paper. Anything
//     the camera can see reads as one solid shape, which is the impact-frame look.
//   1 Tone — the object's own albedo luma picks its pole, so the scene keeps its light/dark
//     structure. The cost is that a light object on a light field has no shape of its own.
//
// Either way, touching forms can land on the same pole and lose their shape, so those
// boundaries get a rim in the opposite pole to the surface it cuts into. The rim is limited to
// boundaries where both sides floored the same way — a shape already sitting against the other
// pole needs no help, and rimming it would only eat into the silhouette.
//
// Boundaries come from the object id, not from depth: a white cube on a white floor has no
// coverage break between them, only a different transform.
float3 ScreenImpactFloorRecolor(float3 graded, float2 uv, float3 paper, float amount)
{
    float3 ink = 1.0 - paper;
    float threshold = saturate(_ImpactSilhouetteParams.y);
    float rimPixels = max(0.0, _ImpactSilhouetteParams.z);
    float toneDriven = saturate(_ImpactSilhouetteParams.w);

    float4 center = SiSampleSilhouette(uv);
    float covered = center.g;
    float bit = step(threshold, center.r) * toneDriven;
    float3 solid = lerp(paper, lerp(ink, paper, bit), covered);

    // 0 = this pixel floored to ink, 1 = to paper. Uncovered pixels are always paper.
    float centerPole = lerp(1.0, bit, covered);

    if (rimPixels > 0.01 && covered > 0.5)
    {
        float2 texelStep = _ImpactSilhouetteTexel.xy * rimPixels;
        float2 offsets[4] =
        {
            float2(texelStep.x, 0.0),
            float2(-texelStep.x, 0.0),
            float2(0.0, texelStep.y),
            float2(0.0, -texelStep.y)
        };

        float rim = 0.0;
        UNITY_UNROLL
        for (int i = 0; i < 4; i++)
        {
            float4 neighbour = SiSampleSilhouette(uv + offsets[i]);
            float idDelta = abs(neighbour.b - center.b) + abs(neighbour.a - center.a);
            float otherObject = step(0.002, idDelta) * neighbour.g;
            float openSky = 1.0 - neighbour.g;
            float boundary = max(otherObject, openSky);

            float neighbourBit = step(threshold, neighbour.r) * toneDriven;
            float neighbourPole = lerp(1.0, neighbourBit, neighbour.g);
            // Poles are 0 or 1, so this is 1 only when both sides floored to the same tone.
            float samePole = 1.0 - abs(neighbourPole - centerPole);

            rim = max(rim, boundary * samePole);
        }

        solid = lerp(solid, 1.0 - solid, rim);
    }

    return lerp(graded, solid, amount);
}

// Fallback when the silhouette mask is off: classify each pixel from the unwarped identity
// luma. Cheap, but textures and shade bands split a single object across both poles.
float3 ScreenImpactSmartRecolor(float3 graded, float3 identityRgb, float2 maskUV, float3 paper, float amount)
{
    amount = saturate(amount);
    if (amount <= 0.001)
        return graded;

    if (_ImpactSilhouetteParams.x > 0.5)
        return ScreenImpactFloorRecolor(graded, maskUV, paper, amount);

    float3 ink = 1.0 - paper;
    float threshold = saturate(_ImpactSilhouetteParams.y);
    float srcLuma = saturate(dot(identityRgb, float3(0.299, 0.587, 0.114)));
    float bit = step(threshold, srcLuma);

    return lerp(graded, lerp(ink, paper, bit), amount);
}

// LUT Core — two modes (not a pass-stack artifact; one blit, optional overlay):
//   Motion.z = 0 VefectsRadius: maskU = (1 - rad*Amp) + Pan + warp  → expanding ring/wave
//   Motion.z = 1 RadialLines:   fixed angle spokes (no Pan rotation) → straight lines
float3 ScreenImpactApplyLutCore(float3 color, float2 uv, float3 paper)
{
    if (_ImpactLutCoreParams.x <= 0.5 || _UseImpactLutCoreMask < 0.5)
        return color;

    float amount = saturate(_ImpactLutCoreParams.y);
    if (amount <= 0.001)
        return color;

    float amplitude = max(0.01, _ImpactLutCoreParams.z);
    float distortAmount = max(0.0, _ImpactLutCoreParams.w);
    float pan = _ImpactLutCoreMotion.x;
    float size28 = max(0.05, _ImpactLutCoreMotion.y);
    float mode = _ImpactLutCoreMotion.z;

    float2 polar;
    float rad;
    float sphereGate;
    ScreenImpactPolarVefects(uv, polar, rad, sphereGate);

    float2 noiseSize = float2(
        max(0.001, SI_LUT_CORE_NOISE_SIZE.x * size28),
        max(0.0001, SI_LUT_CORE_NOISE_SIZE.y));
    float2 noiseUV = polar * noiseSize + SI_LUT_CORE_NOISE_SPEED * _ImpactCenter.w;
    float noiseR = saturate(SiSampleNoiseRLut(noiseUV));
    float warp = saturate(saturate(noiseR * sphereGate) * distortAmount);

    float maskU;
    float maskFalloff = 1.0;
    if (mode > 0.5)
    {
        // RadialLines: End LUT white band on *angle* only — fixed spokes (Amplitude ≈ count).
        // Pan opens reach (not rotation). Avoids counterclockwise spin from Pan-in-U.
        maskU = frac(polar.x * amplitude) + warp;
        float reach = max(0.05, lerp(0.15, 1.35, saturate(pan)));
        maskFalloff = saturate(1.0 - rad / reach);
    }
    else
    {
        // Vefects Advanced exact — expanding ring as Pan runs.
        maskU = (1.0 - rad * amplitude) + pan + warp;
    }

    float mask = SAMPLE_TEXTURE2D(_ImpactLutCoreMask, sampler_ImpactLutCoreMask, maskU.xx).r;
    mask *= maskFalloff;

    // Local invert under the mask (keeps dual-tone). Solid ink paint swallowed remapped
    // white cubes when the flash field went black.
    float m = saturate(mask) * amount;
    float3 inverted = 1.0 - color;
    float3 once = lerp(color, inverted, m);
    return lerp(once, inverted, m * 0.35);
}

#endif
