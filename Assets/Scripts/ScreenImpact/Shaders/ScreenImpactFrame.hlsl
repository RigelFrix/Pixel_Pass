#ifndef SCREEN_IMPACT_FRAME_INCLUDED
#define SCREEN_IMPACT_FRAME_INCLUDED

// -----------------------------------------------------------------------------
// Vefects Easy Impact Frames — Radial distort + color grade + LUT Core.
// Sibling to PixelPass: warps/grades the already-composited frame.
//
// _ImpactCenter:        xy epicenter UV, z aspect, w effectTime (elapsed, not Time.y)
// _ImpactDistortParams: x enabled, y RadialDistortionAmount, z Size.x, w Size.y
// _ImpactDistortMotion: xy Speed, z Intensity, w Size (Custom2)
// _ImpactDistortGrade:  x Boost (particle), y Contrast, z Desaturate, w unused
// _ImpactDistortGradeBase: x material Boost (10), y Distort Radius (warp coverage)
// _ImpactLutCoreParams: x enabled, y Amount, z Amplitude, w DistortAmount
// _ImpactLutCoreMotion: x Pan (0→1), y Size28 (Custom2 Size), zw unused
// _ImpactSilhouetteParams: x floor enabled, y tone threshold, z rim width (px), w floor mode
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

// Anime / Procedural / Vefects Overview Impact uniforms (active when _ImpactAnimeParams.x > 0.5)
// _ImpactAnimeParams: x = stage (1..5 legacy beats, 6 = Original ProceduralCollision, 7 = VefectsOverview),
//                     y = stepNorm (0..1), z = sphereRadius, w = spikeIntensity
// _ImpactAnimeDir:    xy = aspect-corrected screen punch dir, z = blurStrength, w = hasActorMask
// _ImpactProcActors:  xy = targetUV, zw = attackerUV
// _ImpactProcMetrics: x = seed, y = intensity, z = targetScreenRadius, w = styleIndex (0..3)
// _ImpactProcTuning:  x = targetEmphasis, y = distortionStrength, z = variationAmount, w = contactToTargetDist
// _ImpactProcSpatial: x = ortho depthOrder (-1 target closer, +1 deeper), y = fwdVsRearBalance,
//                     z = lateralSpaceBias, w = actorSeparationNorm
// _ImpactProcSpaceDir: xy = openSpaceDir (into roomiest screen expanse), z = fwdRoom, w = rearRoom
float4 _ImpactAnimeParams;
float4 _ImpactAnimeDir;
float4 _ImpactAnimeInk;
float4 _ImpactAnimePaper;
float4 _ImpactAnimeAccent;
float4 _ImpactAnimeRimA;
float4 _ImpactAnimeRimB;
float4 _ImpactProcActors;
float4 _ImpactProcMetrics;
float4 _ImpactProcTuning;
float4 _ImpactProcSpatial;
float4 _ImpactProcSpaceDir;

// Vefects Overview (Pass 2, Stage 7) & Hybrid (Pass 1, Stage 6) shared uniforms:
//   Stage 7: ParamsA = (warpStrength, ringAmplitude, ringSpikes, zapIntensity), ParamsB = (chromaSplit, domeGlow, worldContrast, dirBlurCohesion)
//   Stage 6 Hybrid: ParamsA = (charStreakWarp, fineSize, chunkySize, charStreakChroma), ParamsB = (afterglow, sceneReadability, dirBlurCohesion, 1)
float4 _ImpactVefectsParamsA;
float4 _ImpactVefectsParamsB;
float4 _ImpactVefectsZapColor;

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
    float2 res = float2(SiValueNoise(uv * 8.0), SiValueNoise(uv * 8.0 + 19.7));
    if (_UseImpactNoise > 0.5)
        res = SAMPLE_TEXTURE2D(_ImpactNoiseTexture, sampler_LinearClamp, frac(uv)).rg;
    return res;
}

float SiSampleNoiseRLut(float2 uv)
{
    float res = SiValueNoise(uv * 8.0);
    if (_UseImpactNoise > 0.5)
        res = SAMPLE_TEXTURE2D(_ImpactNoiseTexture, sampler_LinearClamp, uv).r;
    return res;
}

// Branch-safe LOD-0 blue-noise lookup for polar radial distortion & spiky rings (zero X4000 warnings).
float2 SiSampleNoiseLodXY(float2 uv)
{
    float2 fuv = frac(uv);
    float2 res = float2(SiValueNoise(fuv * 32.0), SiValueNoise(fuv * 32.0 + 19.7));
    if (_UseImpactNoise > 0.5)
        res = SAMPLE_TEXTURE2D_LOD(_ImpactNoiseTexture, sampler_LinearClamp, fuv, 0).rg;
    return res;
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

// _ImpactSilhouette: R per-object tone (or attacker), G coverage (or target), BA id / NdotV.
float4 SiSampleSilhouette(float2 uv)
{
    return SAMPLE_TEXTURE2D_X_LOD(_ImpactSilhouette, sampler_PointClamp, saturate(uv), 0);
}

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
            float samePole = 1.0 - abs(neighbourPole - centerPole);

            rim = max(rim, boundary * samePole);
        }

        solid = lerp(solid, 1.0 - solid, rim);
    }

    return lerp(graded, solid, amount);
}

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
        maskU = frac(polar.x * amplitude) + warp;
        float reach = max(0.05, lerp(0.15, 1.35, saturate(pan)));
        maskFalloff = saturate(1.0 - rad / reach);
    }
    else
    {
        maskU = (1.0 - rad * amplitude) + pan + warp;
    }

    float mask = SAMPLE_TEXTURE2D(_ImpactLutCoreMask, sampler_ImpactLutCoreMask, maskU.xx).r;
    mask *= maskFalloff;

    float m = saturate(mask) * amount;
    float3 inverted = 1.0 - color;
    float3 once = lerp(color, inverted, m);
    return lerp(once, inverted, m * 0.35);
}

// -----------------------------------------------------------------------------
// Shared Anime Shape Helpers
// -----------------------------------------------------------------------------
float SiAnimeTriWave(float x)
{
    return abs(frac(x) * 2.0 - 1.0) * 2.0 - 1.0;
}

float SiAnimeJagged1D(float x)
{
    float n1 = SiValueNoise(float2(x * 1.0, 3.7)) * 2.0 - 1.0;
    float n2 = SiValueNoise(float2(x * 2.6 + 11.3, 7.1)) * 2.0 - 1.0;
    float n3 = SiAnimeTriWave(x * 0.45 + n1 * 0.25);
    return n1 * 0.45 + n2 * 0.30 + n3 * 0.25;
}

float SiAnimeAngularSpikes(float ang, float freq, float seedOffset)
{
    float2 ring = float2(cos(ang), sin(ang)) * freq + seedOffset;
    float a = SiValueNoise(ring * 1.4);
    float b = SiValueNoise(ring * 3.3 + 5.2);
    float sharp = pow(saturate(a * 0.58 + b * 0.42), 2.1);
    return sharp;
}

float SiSampleSubjectCoverage(float2 uv)
{
    if (_ImpactAnimeDir.w < 0.5)
        return 0.0;
    float4 m = SiSampleSilhouette(uv);
    return max(m.r, m.g);
}

float3 SiCompositeAnimeSubject(float3 fieldColor, float2 uv, float3 inkCol, float3 paperCol, float bgIsDark)
{
    float cov = SiSampleSubjectCoverage(uv);
    if (cov <= 0.5)
        return fieldColor;

    if (bgIsDark > 0.5)
    {
        float2 px = _ImpactSilhouetteTexel.xy * 1.75;
        float n0 = SiSampleSubjectCoverage(uv + float2(px.x, 0.0));
        float n1 = SiSampleSubjectCoverage(uv - float2(px.x, 0.0));
        float n2 = SiSampleSubjectCoverage(uv + float2(0.0, px.y));
        float n3 = SiSampleSubjectCoverage(uv - float2(0.0, px.y));
        float minNeighbor = min(min(n0, n1), min(n2, n3));
        float edgeMask = step(minNeighbor, 0.5);
        return lerp(inkCol, paperCol, edgeMask);
    }

    return inkCol;
}

// Interleaved Gradient Noise (Jorge Jimenez) for silky, zero-banding directional motion blur taps.
float SiDirectionalIGN(float2 uv, float seed)
{
    float2 px = uv * max(_ImpactSilhouetteTexel.zw, float2(640.0, 360.0)) + float2(seed * 19.7, seed * 37.3);
    return frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));
}

// 10-tap IGN-jittered punch-axis directional motion blur.
// Positive oneSidedBias gathers preferentially along +blurVecUV so features streak cleanly backward
// toward the impact origin (-punchDir), matching Stylized/Knockback Motion Blur 1:1.
float3 SiSampleDirectionalMotionBlur(
    float2 baseUV,
    float2 blurVecUV,
    float oneSidedBias,
    float seed,
    float chromaRatio)
{
    float3 result = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, baseUV, 0).rgb;
    float spanLen = length(blurVecUV);
    if (spanLen > 0.00025)
    {
        // Clamp max UV streak reach safely so extreme close-ups stay readable
        const float maxBlurUV = 0.095;
        if (spanLen > maxBlurUV)
        {
            blurVecUV *= (maxBlurUV / spanLen);
        }

        float jitter = SiDirectionalIGN(baseUV, seed);
        float bias = clamp(oneSidedBias, -1.0, 1.0);
        // Asymmetric tap window: at bias=+0.78 -> t in [-0.10 .. +1.12]; at bias=0 -> t in [-0.55 .. +0.55]
        float tMin = lerp(-0.55, -0.10, saturate(bias)) - saturate(-bias) * 0.45;
        float tMax = lerp(0.55, 1.12, saturate(bias)) - saturate(-bias) * 0.45;

        const int DIR_TAPS = 10;
        float3 accum = float3(0.0, 0.0, 0.0);
        float weightSum = 0.0;

        UNITY_UNROLL
        for (int i = 0; i < DIR_TAPS; i++)
        {
            float fracPos = ((float)i + jitter) / (float)DIR_TAPS;
            float t = lerp(tMin, tMax, fracPos);
            float2 tapUV = ScreenImpactMirrorUV(baseUV + blurVecUV * t);
            // Velocity-shutter kernel: crisp anchor near t=0 with smooth elongated directional trail
            float w = exp(-1.55 * abs(t));
            accum += SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, tapUV, 0).rgb * w;
            weightSum += w;
        }

        float3 blurred = accum / max(weightSum, 1e-4);

        if (chromaRatio > 0.005)
        {
            float2 cOff = blurVecUV * (0.28 * saturate(chromaRatio));
            float rS = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(baseUV + cOff), 0).r;
            float bS = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(baseUV - cOff), 0).b;
            blurred = lerp(blurred, float3(rS, blurred.g, bS), saturate(chromaRatio * 0.55));
        }

        result = blurred;
    }

    return result;
}

// Lightweight 6-tap IGN directional background streak sampler for Beat 2A/2B impact frames.
float3 SiSampleDirectionalSceneStreak(float2 baseUV, float2 blurVecUV, float seed)
{
    float3 result = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, baseUV, 0).rgb;
    float spanLen = length(blurVecUV);
    if (spanLen > 0.0003)
    {
        const float maxBgUV = 0.068;
        if (spanLen > maxBgUV)
        {
            blurVecUV *= (maxBgUV / spanLen);
        }

        float jitter = SiDirectionalIGN(baseUV, seed);
        const int BG_TAPS = 6;
        float3 accum = float3(0.0, 0.0, 0.0);
        float wSum = 0.0;

        UNITY_UNROLL
        for (int i = 0; i < BG_TAPS; i++)
        {
            float t = (((float)i + jitter) / (float)BG_TAPS - 0.35) * 1.15;
            float2 tapUV = ScreenImpactMirrorUV(baseUV + blurVecUV * t);
            float w = exp(-1.20 * abs(t));
            accum += SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, tapUV, 0).rgb * w;
            wSum += w;
        }

        result = accum / max(wSum, 1e-4);
    }

    return result;
}

// =============================================================================
// PASS 1: ORIGINAL STAGE 6 PROCEDURAL KINETIC INK FRACTURE (PRESERVED VERBATIM)
//         + UNIFIED HYBRID MODE (VEFECTS READABILITY + CHARACTER STREAKS)
// =============================================================================
#if defined(SCREEN_IMPACT_PROCEDURAL_PASS)

// High-contrast Vefects-style negative-film color inversion for readable 3D characters inside impact frames.
float3 SiInvertReadableCharacter(float3 liveRgb, float ndotv, float flipped, float3 inkCol, float3 accentTint)
{
    float3 boosted = saturate(SiContrast(liveRgb * 1.12, 1.55));
    float3 inverted = saturate(1.0 - boosted);
    float invLuma = dot(inverted, float3(0.299, 0.587, 0.114));
    float3 vividInv = saturate(lerp(invLuma.xxx, inverted, 1.32));

    // Beat 2A (flipped < 0.5): crisp vivid color-inverted 3D character (negative-film anime look, full limb/detail readability)
    float3 creaseDark = lerp(inkCol, vividInv, 0.52);
    float3 negBeat = lerp(creaseDark, vividInv, smoothstep(0.10, 0.62, ndotv));
    negBeat = lerp(negBeat, lerp(vividInv, accentTint, 0.35), pow(saturate(1.0 - ndotv), 2.2) * 0.40);

    // Beat 2B (flipped >= 0.5): hard polarity flip to dramatic high-contrast solarized-ink 3D character (still 100% readable!)
    float3 solarPos = saturate(SiContrast(liveRgb * 1.24, 1.78));
    float3 flipBeat = lerp(inkCol * 0.85 + solarPos * 0.32, solarPos * 1.12, smoothstep(0.16, 0.72, ndotv));
    flipBeat = lerp(flipBeat, lerp(vividInv, accentTint, 0.45), pow(saturate(1.0 - ndotv), 2.0) * 0.48);

    return lerp(negBeat, flipBeat, flipped);
}

// Polarity-aware graphic character silhouette: guarantees crisp figure-ground readability on EVERY impact frame.
//   - Over bright shock beams / light arena floor (bgBright -> 1): bold deep-ink anime silhouette with tight internal cel relief & hot rim
//     (never lets dark armor invert to white-on-white static!).
//   - Over dark voids / ink poles (bgBright -> 0): luminous high-contrast inverted/paper silhouette so limbs pop off the dark field.
float3 SiContrastReadableSilhouette(float3 liveRgb, float ndotv, float bgBright, float3 inkCol, float3 paperCol, float3 rimTint)
{
    float liveLuma = dot(liveRgb, float3(0.299, 0.587, 0.114));
    float celRelief = smoothstep(0.34, 0.66, liveLuma * 0.52 + ndotv * 0.56);
    float grazing = pow(saturate(1.0 - ndotv), 2.3);

    // Dark-ink graphic figure for bright backgrounds (strong solid silhouette mass + readable cel anatomy)
    float3 darkMid = lerp(inkCol, saturate(liveRgb * 0.62 + rimTint * 0.24), 0.54);
    float3 darkFigure = lerp(inkCol, darkMid, celRelief * 0.64);
    darkFigure = lerp(darkFigure, lerp(rimTint, paperCol, 0.25), grazing * 0.44);

    // Luminous figure for dark backgrounds (negative-film contrast floor kept bright enough to read cleanly)
    float3 boosted = saturate(SiContrast(liveRgb * 1.10, 1.42));
    float3 invCol = saturate(1.0 - boosted);
    float3 brightCore = lerp(paperCol * 0.76, invCol, 0.48);
    float3 lightFigure = lerp(lerp(inkCol, brightCore, 0.58), lerp(brightCore, paperCol, 0.38), smoothstep(0.16, 0.68, ndotv));
    lightFigure = lerp(lightFigure, lerp(paperCol, rimTint, 0.42), grazing * 0.54);

    return lerp(lightFigure, darkFigure, saturate(bgBright));
}

float3 ScreenImpactEvaluateProceduralAnime(float2 uv, float3 identityRgb)
{
    float stepNorm = saturate(_ImpactAnimeParams.y);
    float sphereR = max(0.04, _ImpactAnimeParams.z);
    float spikeAmp = max(0.0, _ImpactAnimeParams.w);

    float3 inkCol = _ImpactAnimeInk.rgb;
    float3 paperCol = _ImpactAnimePaper.rgb;
    float3 accentCol = _ImpactAnimeAccent.rgb;
    float3 rimColA = _ImpactAnimeRimA.rgb;
    float3 rimColB = _ImpactAnimeRimB.rgb;

    float aspect = max(0.01, _ImpactCenter.z);
    float2 epicenter = _ImpactCenter.xy;
    float2 delta = (uv - epicenter) * float2(aspect, 1.0);
    float2 dir = _ImpactAnimeDir.xy;
    float dirLen = length(dir);
    dir = dirLen > 1e-4 ? (dir / dirLen) : float2(-1.0, 0.0);
    float2 perp = float2(-dir.y, dir.x);

    float fwd = dot(delta, dir);
    float side = dot(delta, perp);
    float rad = length(delta);
    float ang = atan2(side, fwd);

    float u = stepNorm;
    float seed = _ImpactProcMetrics.x;
    float intensity = clamp(_ImpactProcMetrics.y, 0.55, 1.55);
    float targetR = clamp(_ImpactProcMetrics.z, 0.055, 0.44);
    int style = (int)round(_ImpactProcMetrics.w);
    float targetEmphasis = clamp(_ImpactProcTuning.x, 0.0, 1.6);
    float distortStr = clamp(_ImpactProcTuning.y, 0.0, 0.06);
    float variation = clamp(_ImpactProcTuning.z, 0.0, 1.0);
    float hasActors = _ImpactAnimeDir.w;

    float2 targetUV = _ImpactProcActors.xy;
    float2 attackerUV = _ImpactProcActors.zw;
    float2 aspectScale = float2(aspect, 1.0);

    // True orthographic depth order & available screen-space composition cues
    float depthOrder = clamp(_ImpactProcSpatial.x, -1.0, 1.0);
    float fwdVsRearBal = clamp(_ImpactProcSpatial.y, -1.0, 1.0);
    float latSpaceBias = clamp(_ImpactProcSpatial.z, -1.0, 1.0);
    float actorSepNorm = saturate(_ImpactProcSpatial.w);
    float2 openSpaceDir = _ImpactProcSpaceDir.xy;
    float openDirLen = length(openSpaceDir);
    openSpaceDir = openDirLen > 1e-4 ? (openSpaceDir / openDirLen) : dir;
    float fwdRoom = max(0.08, _ImpactProcSpaceDir.z);
    float rearRoom = max(0.08, _ImpactProcSpaceDir.w);

    float2 dTarget = (uv - targetUV) * aspectScale;
    float2 dAttacker = (uv - attackerUV) * aspectScale;
    float tFwd = dot(dTarget, dir);
    float tSide = dot(dTarget, perp);
    float rT = length(dTarget);
    float rA = length(dAttacker);
    float angT = atan2(tSide, tFwd);

    // Nonlinear timeline milestones with subtle intensity/seed rhythm variation
    float cutStart = 0.135 + (SiHash21(float2(seed, 3.1)) - 0.5) * 0.020 * variation;
    float flipStart = 0.275 + (SiHash21(float2(seed, 7.4)) - 0.5) * 0.025 * variation;
    float sweepStart = 0.445 + (SiHash21(float2(seed, 11.7)) - 0.5) * 0.025 * variation;
    float sweepEnd = 0.685;

    float2 dirUV = float2(dir.x / aspect, dir.y);
    float dirBlurStrength = max(0.0, _ImpactAnimeDir.z);
    float dirBlurCohesion = clamp(_ImpactVefectsParamsB.z, 0.0, 1.5);
    float dirBiasNorm = saturate(dirBlurCohesion);

    // 1. Live UV kinetic distortion: directional punch compression snap -> shockwave ripple + launch surge
    float2 warpedUV = uv;
    float shockWaveR = 0.0;
    float shockRingBand = 0.0;
    if (distortStr > 0.0001)
    {
        if (u < cutStart)
        {
            float pIn = saturate(u / max(0.01, cutStart));
            float pinchEnv = sin(pIn * 3.14159265) * distortStr * intensity;
            float pinch = pinchEnv * 0.72 * exp(-rad * 3.4);
            float2 pullVec = rad > 1e-4 ? (delta / rad) : float2(0.0, 0.0);
            // Directional impact compression snap pulls imagery along the actual punch vector
            float dirPullAmp = pinchEnv * 0.85 * dirBlurCohesion * exp(-rad * 2.1) * smoothstep(-0.35, 0.25, fwd);
            warpedUV = ScreenImpactMirrorUV(uv + float2(pullVec.x / aspect, pullVec.y) * pinch + dirUV * dirPullAmp);
        }
        else
        {
            float wT = saturate((u - cutStart) / max(0.05, 0.72 - cutStart));
            float invW = 1.0 - wT;
            float wEase = 1.0 - invW * invW * invW;
            shockWaveR = lerp(0.06, 1.38 * lerp(0.92, 1.15, saturate(intensity - 0.5)), wEase);
            float ringDelta = rad - shockWaveR;
            float ringWobble = (SiAnimeAngularSpikes(ang, 5.5, seed * 3.7 + wT * 1.4) - 0.5) * 0.045;
            shockRingBand = exp(-((ringDelta + ringWobble) * (ringDelta + ringWobble)) / 0.0038) * (1.0 - wT);
            float2 pushVec = rad > 1e-4 ? (delta / rad) : dir;
            float pushAmp = shockRingBand * distortStr * 1.25 * intensity;
            // Subtle directional knockback surge pushes the downrange shock corridor along +punchDir
            float corridorBand = smoothstep(-0.12, 0.22, fwd) * exp(-abs(side) * 2.6);
            float launchPush = (1.0 - wT) * (1.0 - wT) * distortStr * 0.72 * dirBlurCohesion * corridorBand * intensity;
            warpedUV = ScreenImpactMirrorUV(uv - float2(pushVec.x / aspect, pushVec.y) * pushAmp - dirUV * launchPush);
        }
    }

    // 2. Dual-actor silhouette sampling (Attacker = R, Target = G, NdotV = B)
    //    Evaluated BEFORE base directional motion blur so Niko stays razor-sharp while the struck
    //    target & knockback corridor receive punch-aligned directional launch blur!
    float charStreakWarp = clamp(_ImpactVefectsParamsA.x, 0.0, 0.12);
    float charFineSize   = _ImpactVefectsParamsA.y > 0.05 ? _ImpactVefectsParamsA.y : 1.05;
    float charChunkySize = _ImpactVefectsParamsA.z > 0.05 ? _ImpactVefectsParamsA.z : 0.30;
    float charStreakChroma = clamp(_ImpactVefectsParamsA.w, 0.0, 1.2);
    float charStreakAfterglow = clamp(_ImpactVefectsParamsB.x, 0.0, 1.5);
    float sceneReadability = clamp(_ImpactVefectsParamsB.y, 0.0, 1.0);
    bool useCharStreaks = (charStreakWarp > 0.0005) && (hasActors > 0.5);
    bool useHybridReadability = (charStreakWarp > 0.0005) && (sceneReadability > 0.01);

    float shudderPhase = max(0.0, u - 0.035);
    float shudderWave = sin(shudderPhase * 105.0 + seed * 13.7) * exp(-shudderPhase * 6.2);
    float recoilPush = sin(saturate(shudderPhase / 0.38) * 3.14159265) * (0.011 + 0.008 * dirBiasNorm);
    float shudderMag = (shudderWave * 0.012 + recoilPush) * intensity * targetEmphasis * step(0.035, u) * (1.0 - smoothstep(0.46, 0.68, u));
    float2 targetBaseUV = saturate(uv - dirUV * shudderMag);
    float2 attackerSampleUV = uv;
    float2 targetSampleUV = targetBaseUV;
    float2 charWarpUVOffset = float2(0.0, 0.0);
    float2 targetCharWarpUVOffset = float2(0.0, 0.0);
    float streakDetailLine = 0.0;

    if (charStreakWarp > 0.0005)
    {
        float2 radialDir = rad > 1e-4 ? (delta / rad) : dir;
        float2 tangDir = float2(-radialDir.y, radialDir.x);
        float ang01 = frac(atan2(delta.y, delta.x) / SI_TAU + 1.0);
        float animT = _ImpactCenter.w;

        // Exact Vefects Size cadence: fine needles (1.05) -> chunky jagged zigzags (0.30..0.35) -> fine scratches (1.05)
        float inP1 = step(u, cutStart);
        float inP2A = step(cutStart, u) * step(u, flipStart);
        float inP2B = step(flipStart, u) * step(u, sweepStart);
        float inP3 = step(sweepStart, u);
        float p1T = saturate(u / max(0.01, cutStart));
        float p3T = saturate((u - sweepStart) / max(0.05, 1.0 - sweepStart));

        float charNoiseSize = inP1 * charFineSize
                            + inP2A * charChunkySize
                            + inP2B * (charChunkySize * 1.18)
                            + inP3 * charFineSize;
        float charWarpAmp = inP1 * lerp(0.35, 0.78, p1T)
                          + inP2A * 1.32
                          + inP2B * 1.46
                          + inP3 * (0.94 * (1.0 - p3T) * (1.0 - p3T * 0.38));

        float2 sNoiseA = SiSampleNoiseLodXY(float2(ang01 * charNoiseSize + seed * 0.07 + animT * 0.11,
                                                   rad * 0.012 - animT * 0.13));
        float2 sNoiseB = SiSampleNoiseLodXY(float2(ang01 * (charNoiseSize * 2.60) + seed * 0.19 - animT * 0.08,
                                                   rad * 0.025 + animT * 0.09));
        // Punch-axis longitudinal streak noise so torn target silhouettes whip strongly along the launch vector!
        float2 dNoise = SiSampleNoiseLodXY(float2(side * (charNoiseSize * 3.8) + seed * 0.23,
                                                  fwd * 0.12 - animT * 0.55));

        float radPull = (sNoiseA.x - 0.5) * 1.50 + (sNoiseB.x - 0.5) * 0.54;
        float tanZig  = (sNoiseA.y - 0.5) * 0.36 + (sNoiseB.y - 0.5) * 0.16;
        float radialGate = saturate(1.0 - rad / 1.95) * smoothstep(0.010, 0.065, rad);
        float effCharWarp = charStreakWarp * charWarpAmp * radialGate * lerp(0.88, 1.24, saturate(intensity - 0.5));

        float2 radialWarpDelta = (radialDir * radPull + tangDir * tanZig) * effCharWarp;
        // Directional streak bias: blends cleanly into punch/knockback axis (stronger on struck target launch!)
        float dirStreakSigned = ((dNoise.x - 0.32) * 1.55 + (sNoiseB.x - 0.5) * 0.45);
        float2 dirWarpDelta = (dir * dirStreakSigned + perp * ((dNoise.y - 0.5) * 0.18)) * effCharWarp;

        float2 atkWarpDelta = lerp(radialWarpDelta, dirWarpDelta, 0.26 * dirBiasNorm);
        float2 tgtWarpDelta = lerp(radialWarpDelta, dirWarpDelta * 1.22, 0.54 * dirBiasNorm);

        charWarpUVOffset = float2(atkWarpDelta.x / aspect, atkWarpDelta.y);
        targetCharWarpUVOffset = float2(tgtWarpDelta.x / aspect, tgtWarpDelta.y);

        // High-frequency directional + radial ink scratch detail along stretched filaments
        streakDetailLine = smoothstep(0.56, 0.78, lerp(sNoiseB.y, dNoise.y, 0.42 * dirBiasNorm));

        if (useCharStreaks)
        {
            // Keep outer torn edge streaks tight & directional so characters never dissolve into noisy static clouds
            attackerSampleUV = ScreenImpactMirrorUV(uv + charWarpUVOffset * 0.52);
            targetSampleUV = ScreenImpactMirrorUV(targetBaseUV + targetCharWarpUVOffset * 0.70);
        }
    }

    float4 unwarpedRaw = hasActors > 0.5 ? SiSampleSilhouette(uv) : float4(0.0, 0.0, 0.5, 0.0);
    float4 targetCoreRaw = hasActors > 0.5 ? SiSampleSilhouette(targetBaseUV) : float4(0.0, 0.0, 0.5, 0.0);
    float4 actorRaw = hasActors > 0.5 ? SiSampleSilhouette(attackerSampleUV) : float4(0.0, 0.0, 0.5, 0.0);
    float4 targetRaw = hasActors > 0.5 ? SiSampleSilhouette(targetSampleUV) : float4(0.0, 0.0, 0.5, 0.0);

    float unwarpedAttacker = step(0.5, unwarpedRaw.r);
    float unwarpedTarget = step(0.5, targetCoreRaw.g);
    float warpedAttacker = step(0.5, actorRaw.r);
    float warpedTarget = step(0.5, targetRaw.g);

    // Union solid unwarped core silhouette with outer warped streaks so streaks NEVER chew holes out of either character!
    float rawAttacker = max(unwarpedAttacker, warpedAttacker);
    float rawTarget = max(unwarpedTarget, warpedTarget);
    float targetInFront = step(0.15, -depthOrder);
    float isAttacker = rawAttacker * (1.0 - rawTarget * targetInFront);
    float isTarget = rawTarget * (1.0 - isAttacker);
    float coreAttacker = unwarpedAttacker * (1.0 - unwarpedTarget * targetInFront);
    float coreTarget = unwarpedTarget * (1.0 - coreAttacker);
    float anyCoreActor = max(coreAttacker, coreTarget);

    float attackerNdotV = coreAttacker > 0.5 ? saturate(unwarpedRaw.b) : saturate(actorRaw.b);
    float targetNdotV = coreTarget > 0.5 ? saturate(targetCoreRaw.b) : saturate(targetRaw.b);
    float attackerFresnel = saturate(1.0 - attackerNdotV);
    float targetFresnel = saturate(1.0 - targetNdotV);

    float atkStreakOnly = useCharStreaks ? saturate(isAttacker - coreAttacker) : 0.0;
    float tgtStreakOnly = useCharStreaks ? saturate(isTarget - coreTarget) : 0.0;

    // Sample base live 3D color with COHESIVE PUNCH-VECTOR DIRECTIONAL MOTION BLUR:
    //   - Phase 1 (Contact Snap): tight forward punch-axis blur pulling into collision while protecting Niko.
    //   - Phase 3 (Release Wipe -> Target Launch): silky 10-tap IGN one-sided directional launch blur
    //     aligned strictly along +dirUV (smearing backward toward contact, matching Knockback Motion Blur 1:1!),
    //     protecting Niko's crisp pose while launching the Boss and knockback corridor cleanly into gameplay!
    float3 liveCol = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, warpedUV, 0).rgb;
    if (u < cutStart && dirBlurStrength > 0.0002 && dirBlurCohesion > 0.01)
    {
        float pIn = saturate(u / max(0.01, cutStart));
        float contactBlurAmt = dirBlurStrength * 0.56 * dirBlurCohesion * pow(pIn, 1.15) * lerp(0.88, 1.22, saturate(intensity - 0.5));
        float corridorFocus = lerp(0.45, 1.25, smoothstep(-0.22, 0.20, fwd) * exp(-abs(side) * 2.4));
        // Keep Niko sharp during fist contact while streaking background & struck target edge along punch vector
        float atkGuard = lerp(1.0, 0.16, unwarpedAttacker);
        float2 snapBlurVec = dirUV * (contactBlurAmt * corridorFocus * atkGuard);
        liveCol = SiSampleDirectionalMotionBlur(warpedUV, snapBlurVec, -0.55, seed + u * 19.0, 0.16 * pIn);
    }
    else if (u >= sweepStart && dirBlurStrength > 0.0002)
    {
        float relU = saturate((u - sweepStart) / max(0.05, 1.0 - sweepStart));
        float relDecay = 1.0 - relU;
        // Smooth launch curve: punchy right as Beat 2B wipes open, settling gracefully to 0.0 at u=1.0
        float blurEnv = relDecay * relDecay * (1.0 + 0.36 * relU);
        float blurAmt = dirBlurStrength * blurEnv * lerp(0.88, 1.26, saturate(intensity - 0.5));

        // Spatial launch-corridor weighting:
        //   - Strongest on the launching target & forward knockback path (+dir)
        //   - Moderate coherent directional sweep across arena surroundings
        //   - Tightly protected on Niko so Niko remains crisp and heroic in follow-through!
        float downrangeFocus = smoothstep(-0.10, 0.18, fwd) * exp(-abs(side) * 1.95);
        float nearTargetBoost = 1.0 - smoothstep(targetR * 0.85, targetR * 2.35 + 0.14, rT);
        float corridorWeight = lerp(0.50, 1.38, saturate(max(downrangeFocus, nearTargetBoost * 1.12)));
        float attackerProtect = lerp(1.0, 0.12, saturate(unwarpedAttacker + (1.0 - smoothstep(0.035, 0.095, rA)) * 0.65));
        float spatialMul = lerp(1.0, corridorWeight * attackerProtect, saturate(0.45 + 0.55 * dirBiasNorm));

        // Primarily punch/knockback direction (~88%) with only subtle peripheral radial convergence (~12%)
        float2 radialHint = (uv - epicenter) * (0.16 * (1.0 - 0.35 * dirBiasNorm));
        float2 launchBlurVec = (dirUV * lerp(0.92, 1.38, dirBiasNorm) + radialHint) * (blurAmt * spatialMul);
        liveCol = SiSampleDirectionalMotionBlur(
            warpedUV,
            launchBlurVec,
            lerp(0.25, 0.78, dirBiasNorm),
            seed + u * 29.0,
            0.24 * relDecay);
    }

    // Whisper-thin electric cyan chromatic micro-glint along the outer radial/directional tips of streaked silhouettes
    float actorChromaTip = 0.0;
    if (useCharStreaks && charStreakChroma > 0.01)
    {
        float2 cOff = targetCharWarpUVOffset * (0.18 * charStreakChroma);
        float4 cR = SiSampleSilhouette(ScreenImpactMirrorUV(targetSampleUV + cOff));
        float4 cB = SiSampleSilhouette(ScreenImpactMirrorUV(targetSampleUV - cOff));
        float covR = max(step(0.5, cR.r), step(0.5, cR.g));
        float covB = max(step(0.5, cB.r), step(0.5, cB.g));
        actorChromaTip = saturate(abs(covR - covB)) * charStreakChroma;
    }

    // Crisp bold unwarped silhouette outline detection + Niko/Boss overlap separation keyline
    float2 px = _ImpactSilhouetteTexel.xy * 2.4;
    float attackerEdge = 0.0;
    float targetEdge = 0.0;
    float overlapSepEdge = 0.0;
    if (hasActors > 0.5 && coreAttacker > 0.5)
    {
        float4 n0 = SiSampleSilhouette(uv + float2(px.x, 0.0));
        float4 n1 = SiSampleSilhouette(uv - float2(px.x, 0.0));
        float4 n2 = SiSampleSilhouette(uv + float2(0.0, px.y));
        float4 n3 = SiSampleSilhouette(uv - float2(0.0, px.y));
        attackerEdge = step(min(min(step(0.5, n0.r), step(0.5, n1.r)), min(step(0.5, n2.r), step(0.5, n3.r))), 0.5);
        overlapSepEdge = step(0.5, max(max(n0.g, n1.g), max(n2.g, n3.g)));
    }
    if (hasActors > 0.5 && coreTarget > 0.5)
    {
        float4 m0 = SiSampleSilhouette(targetBaseUV + float2(px.x, 0.0));
        float4 m1 = SiSampleSilhouette(targetBaseUV - float2(px.x, 0.0));
        float4 m2 = SiSampleSilhouette(targetBaseUV + float2(0.0, px.y));
        float4 m3 = SiSampleSilhouette(targetBaseUV - float2(0.0, px.y));
        targetEdge = step(min(min(step(0.5, m0.g), step(0.5, m1.g)), min(step(0.5, m2.g), step(0.5, m3.g))), 0.5);
        overlapSepEdge = max(overlapSepEdge, step(0.5, max(max(m0.r, m1.r), max(m2.r, m3.r))));
    }

    // 3. Phase 1 (0 .. cutStart): Contact Compression, Asymmetric Ignition Star & Staggered Target Hit-Flash
    float3 finalCol = liveCol;
    if (u < cutStart)
    {
        float pIn = saturate(u / max(0.01, cutStart));
        float pEase = 1.0 - (1.0 - pIn) * (1.0 - pIn);
        float3 col = liveCol;

        float prePunch = pEase * 0.24 * intensity;
        col = lerp(col, SiContrast(col, 1.38), prePunch);

        if (useHybridReadability)
        {
            // Hybrid Phase 1: draw directional wedge & hollow jagged energy corona strictly BEHIND
            // Niko and the struck Boss so both characters and the exact fist impact stay 100% readable!
            float anySolidActor = max(
                isAttacker * (1.0 - atkStreakOnly),
                isTarget * (1.0 - tgtStreakOnly));
            float bgOnly = 1.0 - max(isAttacker, isTarget);

            float wedgeLen = lerp(0.05, targetR * 1.45 + 0.16, pEase);
            float inWedgeFwd = smoothstep(-0.03, 0.02, fwd) * (1.0 - smoothstep(wedgeLen * 0.72, wedgeLen, fwd));
            float wedgeHalfW = lerp(0.038, 0.006, saturate(fwd / max(0.05, wedgeLen))) * lerp(0.85, 1.20, pIn);
            float wedgeMask = (1.0 - smoothstep(wedgeHalfW * 0.55, wedgeHalfW + 0.008, abs(side))) * inWedgeFwd * bgOnly;
            col = lerp(col, lerp(accentCol, paperCol, 0.52), wedgeMask * 0.84);

            float starSpikes = SiAnimeAngularSpikes(ang + seed * 1.9, 5.2, seed * 2.3 + pIn * 0.8);
            float coronaInnerR = lerp(0.028, 0.088, pEase);
            float coronaOuterR = lerp(0.068, 0.195 * lerp(0.88, 1.18, saturate(intensity - 0.4)), pEase)
                               * (1.0 + starSpikes * (1.28 * max(0.35, spikeAmp)));
            float coronaOuter = 1.0 - smoothstep(coronaOuterR - 0.012, coronaOuterR + 0.006, rad);
            float coronaHollow = smoothstep(coronaInnerR * 0.55, coronaInnerR * 1.18, rad);
            float coronaMask = coronaOuter * coronaHollow * bgOnly;
            float3 coronaCol = lerp(lerp(rimColB, accentCol, 0.45), paperCol, (1.0 - smoothstep(coronaInnerR, coronaOuterR * 0.72, rad)) * 0.45);
            col = lerp(col, coronaCol, coronaMask * 0.82);

            // Struck Boss IN FRONT of the burst: crisp dark-ink silhouette flash + hot contact rim (never bleaches white!)
            if (isTarget > 0.5 && targetEmphasis > 0.01)
            {
                float tFlashEnv = smoothstep(0.028, 0.095, u) * targetEmphasis;
                float hitSide = smoothstep(-targetR * 0.65, targetR * 0.45, -tFwd);
                if (tgtStreakOnly < 0.5)
                {
                    float3 tPreSil = SiContrastReadableSilhouette(liveCol, targetNdotV, 0.85, inkCol, paperCol, lerp(accentCol, rimColB, hitSide));
                    col = lerp(col, tPreSil, saturate(tFlashEnv * 0.72 * sceneReadability));
                    col = lerp(col, lerp(accentCol, paperCol, 0.45), saturate(targetEdge * 0.85 + targetFresnel * 0.62 * hitSide) * tFlashEnv);
                }
                else
                {
                    col = lerp(col, lerp(inkCol, accentCol, 0.45), pEase * 0.85);
                }
                col = lerp(col, paperCol, overlapSepEdge * 0.88);
            }

            // Niko IN FRONT of the burst: crisp dark-contrasted punching pose + hot contact-facing fist rim
            if (isAttacker > 0.5)
            {
                float punchSide = smoothstep(-0.04, 0.14, -fwd);
                if (atkStreakOnly < 0.5)
                {
                    col = lerp(col, saturate(SiContrast(liveCol, 1.32)), pEase * 0.55);
                }
                else
                {
                    col = lerp(col, lerp(paperCol, rimColA, 0.55), pEase * 0.85);
                }
                float rimMask = saturate(attackerEdge * 0.90 + pow(attackerFresnel, 2.0) * 0.72) * pEase;
                col = lerp(col, lerp(rimColA, lerp(rimColB, paperCol, 0.35), punchSide), rimMask * 0.84);
                col = lerp(col, paperCol, overlapSepEdge * 0.90);
            }
            if (isAttacker < 0.5 && isTarget < 0.5)
            {
                col = lerp(col, rimColA, actorChromaTip * pEase * 0.50);
            }

            // Foreground contact anchor ONLY: tight fist-sized white-gold spark + crisp hollow shock ring
            // + razor-thin translucent 4-way flash cross pointing straight into the fist contact!
            float pinSparkR = lerp(0.012, 0.032 * lerp(0.88, 1.18, saturate(intensity - 0.4)), pEase);
            float pinCore = 1.0 - smoothstep(pinSparkR * 0.38, pinSparkR, rad);
            float pinHalo = exp(-rad / max(0.012, pinSparkR * 1.55)) * lerp(0.55, 0.30, anySolidActor);
            float shockRingR = lerp(0.028, 0.142, pEase);
            float shockRing = (1.0 - smoothstep(0.002, 0.009, abs(rad - shockRingR))) * lerp(0.92, 0.42, pIn) * lerp(1.0, 0.45, anySolidActor);

            float crossEnv = smoothstep(0.35, 0.96, pIn);
            float beamAlong = exp(-abs(side) * 96.0) * exp(-abs(fwd) * 2.2) * crossEnv;
            float beamCross = exp(-abs(fwd) * 88.0) * exp(-abs(side) * 3.0) * crossEnv;
            float crossFlare = saturate(beamAlong + beamCross) * lerp(0.92, 0.40, anySolidActor);

            col = lerp(col, lerp(rimColB, accentCol, 0.38), saturate(pinHalo * 0.78));
            col = saturate(col + lerp(paperCol, rimColB, 0.18) * (crossFlare * 0.85 + shockRing * 0.78));
            col = lerp(col, paperCol, saturate(pinCore));
        }
        else
        {
            if (isTarget > 0.5 && targetEmphasis > 0.01)
            {
                float tFlashEnv = smoothstep(0.032, 0.095, u) * targetEmphasis;
                float hitSide = smoothstep(-targetR * 0.65, targetR * 0.45, -tFwd);
                float flashMix = saturate((0.35 + hitSide * 0.55 + targetFresnel * 0.45 + targetEdge * 0.55) * tFlashEnv);
                float3 flashCol = lerp(accentCol, paperCol, saturate(hitSide * 0.72 + pIn * 0.45));
                col = lerp(col, flashCol, flashMix);
                if (tgtStreakOnly > 0.5)
                {
                    col = lerp(col, lerp(paperCol, accentCol, 0.35), pEase * 0.90);
                }
            }

            if (isAttacker > 0.5)
            {
                float punchSide = smoothstep(-0.04, 0.16, -fwd);
                float rimMask = saturate(attackerEdge * 0.85 + pow(attackerFresnel, 2.2) * 0.65) * pEase;
                col = lerp(col, lerp(rimColA, rimColB, punchSide), rimMask * 0.72);
                if (atkStreakOnly > 0.5)
                {
                    col = lerp(col, lerp(paperCol, rimColA, 0.55), pEase * 0.85);
                }
            }
            if (useCharStreaks && isAttacker < 0.5 && isTarget < 0.5)
            {
                col = lerp(col, rimColA, actorChromaTip * pEase * 0.45);
            }

            float wedgeLen = lerp(0.05, targetR * 1.45 + 0.16, pEase);
            float inWedgeFwd = smoothstep(-0.03, 0.02, fwd) * (1.0 - smoothstep(wedgeLen * 0.72, wedgeLen, fwd));
            float wedgeHalfW = lerp(0.042, 0.006, saturate(fwd / max(0.05, wedgeLen))) * lerp(0.85, 1.25, pIn);
            float wedgeMask = (1.0 - smoothstep(wedgeHalfW * 0.55, wedgeHalfW + 0.008, abs(side))) * inWedgeFwd;
            col = lerp(col, lerp(accentCol, paperCol, 0.58), wedgeMask * 0.92);

            float starSpikes = SiAnimeAngularSpikes(ang + seed * 1.9, 4.4, seed * 2.3 + pIn * 0.8);
            float coreR = lerp(0.025, 0.115 * lerp(0.85, 1.25, saturate(intensity - 0.4)), pEase);
            float starR = coreR * (1.0 + starSpikes * (1.65 * max(0.35, spikeAmp)));
            float starOuter = 1.0 - smoothstep(starR * 0.82, starR + 0.010, rad);
            float starCore = 1.0 - smoothstep(coreR * 0.52, coreR * 0.96, rad);

            float crossEnv = smoothstep(0.45, 0.98, pIn);
            float beamAlong = exp(-abs(side) * 74.0) * exp(-abs(fwd) * 2.1) * crossEnv;
            float beamCross = exp(-abs(fwd) * 68.0) * exp(-abs(side) * 2.9) * crossEnv;
            col = lerp(col, lerp(rimColB, accentCol, 0.45), starOuter * 0.92);
            col = lerp(col, paperCol, saturate(starCore + (beamAlong + beamCross) * 1.15));
        }

        finalCol = col;
    }
    else
    {
    // 4. Phase 2 & 3 (cutStart .. sweepEnd): Procedural Graphic Fracture + Organic Sweep Return
    float graphicMask = 0.0;
    float wipeRim = 0.0;
    if (u < sweepEnd)
    {
        if (u < sweepStart)
        {
            graphicMask = 1.0;
        }
        else
        {
            float sT = saturate((u - sweepStart) / max(0.02, sweepEnd - sweepStart));
            float invS = 1.0 - sT;
            float sEase = 1.0 - invS * invS * invS * invS;
            float wipeBaseR = lerp(0.03, 1.85, sEase);
            float wipeJagged = (SiAnimeAngularSpikes(ang, 6.2, seed * 5.1 + sT * 2.2) - 0.35) * (0.24 * max(0.35, spikeAmp)) * (1.0 - sT * 0.55);
            // Elongate the organic wipe opening along +punchDir so release tears forward with the launched target!
            float fwdWipeScale = fwd >= 0.0 ? lerp(0.78, 0.58, dirBiasNorm) : lerp(0.84, 0.96, dirBiasNorm);
            float wipeDist = length(float2(fwd * fwdWipeScale, side * 1.14));
            float edgeR = wipeBaseR + wipeJagged;
            graphicMask = smoothstep(edgeR - 0.008, edgeR + 0.008, wipeDist);
            wipeRim = (1.0 - smoothstep(0.0, 0.034, abs(wipeDist - edgeR))) * (1.0 - sT * 0.65);
        }
    }

    if (graphicMask > 0.001)
    {
        float gT = saturate((u - cutStart) / max(0.05, sweepEnd - cutStart));
        float invG = 1.0 - gT;
        float expandEase = 1.0 - invG * invG * invG;
        float flipped = step(flipStart, u);
        bool isBwBeat = useHybridReadability && (flipped > 0.5);
        float3 poleDark = lerp(inkCol, paperCol, flipped);
        float3 poleLight = lerp(paperCol, inkCol, flipped);
        float3 activeAccent = isBwBeat ? paperCol : lerp(accentCol, rimColA, flipped * 0.65);
        float3 activeSecondary = isBwBeat ? inkCol : lerp(rimColA, rimColB, flipped);

        float dynScale = clamp(sphereR * lerp(0.78, 1.28, saturate(intensity - 0.35)) + targetR * 0.55, 0.24, 1.15);
        float dynRadius = dynScale * lerp(0.58, 1.32, expandEase);

        float spikeA = SiAnimeAngularSpikes(ang, 4.2, seed * 2.9 + expandEase * 0.75);
        float spikeB = SiAnimeAngularSpikes(ang, 9.6, seed * 7.3 - expandEase * 1.15);
        float spikeField = (spikeA * 0.62 + spikeB * 0.38) * max(0.25, spikeAmp);

        float2 openShift = openSpaceDir * (0.095 * expandEase * (1.0 - abs(fwdVsRearBal) * 0.35 + 0.35));
        float2 spatialDelta = delta - openShift;
        float sFwd = dot(spatialDelta, dir);
        float sSide = dot(spatialDelta, perp) - latSpaceBias * 0.065 * expandEase;

        float fwdStretch = lerp(0.84, 0.56, saturate(fwdVsRearBal * 0.5 + 0.5));
        float rearStretch = lerp(0.56, 0.84, saturate(fwdVsRearBal * 0.5 + 0.5));
        float axisFwd = sFwd >= 0.0 ? (sFwd * lerp(fwdStretch + 0.06, fwdStretch, expandEase))
                                    : (sFwd * lerp(rearStretch + 0.06, rearStretch, expandEase));
        float2 asymDelta = float2(axisFwd, sSide * lerp(1.18, 1.06, abs(latSpaceBias)));
        float asymRad = length(asymDelta);

        float isDarkField = 0.0;
        float accentBand = 0.0;
        float secondaryStreak = 0.0;

        if (style == 0)
        {
            float tilt = (SiHash21(float2(seed, 19.3)) - 0.5) * 0.36 * variation + latSpaceBias * 0.28;
            float cT = cos(tilt);
            float sT2 = sin(tilt);
            float rFwd = sFwd * cT - sSide * sT2;
            float rSide = sFwd * sT2 + sSide * cT;

            float faultCurve = rSide * rSide * 0.32 - (0.04 + fwdVsRearBal * 0.05) * expandEase;
            float faultJagged = SiAnimeJagged1D(rSide * 12.0 + seed * 6.0 + expandEase * 2.2) * (0.068 * max(0.3, spikeAmp));
            float corridorHalfW = lerp(0.08, 0.30, expandEase) * dynScale * 1.45 + spikeField * 0.08;
            float distToFault = rFwd - (faultCurve + faultJagged);

            float fwdVoid = smoothstep(corridorHalfW - 0.005, corridorHalfW + 0.005, distToFault);
            float rearWall = 1.0 - smoothstep(-corridorHalfW * 0.85 - 0.005, -corridorHalfW * 0.85 + 0.005, distToFault);
            isDarkField = saturate(max(fwdVoid, rearWall * step(0.18, abs(rSide) - expandEase * 0.12)));

            float fissureDist = abs(distToFault - corridorHalfW);
            accentBand = (1.0 - smoothstep(0.004, 0.022 + spikeA * 0.024, fissureDist));
            float lance = smoothstep(0.76, 0.90, SiValueNoise(float2(sSide * 34.0 + seed * 11.0, sFwd * 4.5 - expandEase * 3.0)));
            secondaryStreak = lance * (1.0 - isDarkField) * smoothstep(-0.22, 0.45, sFwd);
        }
        else if (style == 1)
        {
            float cavityR = dynRadius * 0.86 + spikeField * 0.16;
            isDarkField = smoothstep(cavityR - 0.006, cavityR + 0.006, asymRad);

            float arcR = dynRadius * lerp(0.54, 0.78, expandEase);
            float arcDist = abs(asymRad - arcR);
            float2 unitDelta1 = rad > 1e-4 ? (delta / rad) : openSpaceDir;
            float arcDirAlign = dot(unitDelta1, openSpaceDir);
            float arcFront = smoothstep(-0.35, 0.30, arcDirAlign);
            float brushBreak = SiValueNoise(float2(ang * 14.0 + seed * 4.1, asymRad * 18.0));
            float inkArc = (1.0 - smoothstep(0.006, 0.020, arcDist)) * arcFront * step(0.32, brushBreak);
            isDarkField = saturate(max(isDarkField, inkArc));

            float crescentDist = abs(asymRad - cavityR * 0.96);
            accentBand = (1.0 - smoothstep(0.005, 0.032, crescentDist)) * smoothstep(-0.25, 0.30, arcDirAlign);
            secondaryStreak = (1.0 - smoothstep(0.003, 0.014, abs(asymRad - cavityR * 1.14))) * spikeA * arcFront;
        }
        else if (style == 2)
        {
            float crossAngle = 1.22 + (SiHash21(float2(seed, 29.7)) - 0.5) * 0.30 * variation + latSpaceBias * 0.24;
            float cA = cos(crossAngle);
            float sA = sin(crossAngle);
            float cFwd = sFwd * cA - sSide * sA;
            float cSide = sFwd * sA + sSide * cA;

            float wedgeDirSign = fwdVsRearBal >= -0.35 ? 1.0 : -1.0;
            float mainWedgeW = lerp(0.055, 0.19, expandEase) + max(0.0, sFwd * wedgeDirSign) * 0.22 + spikeA * 0.06;
            float crossWedgeW = lerp(0.038, 0.14, expandEase) + abs(cFwd) * 0.12 + spikeB * 0.04;
            float inMainWedge = 1.0 - smoothstep(mainWedgeW - 0.005, mainWedgeW + 0.005, abs(sSide));
            float inCrossWedge = 1.0 - smoothstep(crossWedgeW - 0.005, crossWedgeW + 0.005, abs(cSide));
            float brightCross = saturate(max(inMainWedge, inCrossWedge));

            isDarkField = 1.0 - brightCross;
            float coreBlast = 1.0 - smoothstep(dynRadius * 0.42 - 0.006, dynRadius * 0.42 + 0.006, rad);
            isDarkField *= (1.0 - coreBlast);

            float mainRim = (1.0 - smoothstep(0.004, 0.018, abs(abs(sSide) - mainWedgeW)));
            float crossRim = (1.0 - smoothstep(0.004, 0.015, abs(abs(cSide) - crossWedgeW)));
            accentBand = saturate(mainRim);
            secondaryStreak = saturate(crossRim * 0.85);
        }
        else
        {
            float innerR = dynRadius * 0.62 + spikeB * 0.10;
            float midRingOut = dynRadius * 0.96 + spikeA * 0.20;
            float inInner = 1.0 - smoothstep(innerR - 0.006, innerR + 0.006, asymRad);
            float inMidPlate = smoothstep(innerR - 0.006, innerR + 0.006, asymRad)
                             * (1.0 - smoothstep(midRingOut - 0.006, midRingOut + 0.006, asymRad));

            float beamStartR = innerR * 0.85;
            float beamEndR = max(beamStartR + 0.06, midRingOut * 1.15);
            float2 unitDelta3 = rad > 1e-4 ? (delta / rad) : openSpaceDir;
            float openAlign = dot(unitDelta3, openSpaceDir);
            float radialBeams = step(0.46 - openAlign * 0.08, spikeA * 0.65 + spikeB * 0.35) * smoothstep(beamStartR, beamEndR, asymRad);
            isDarkField = saturate(max(inMidPlate * step(0.22, spikeA + smoothstep(-0.15, 0.35, openAlign)), radialBeams));
            isDarkField *= (1.0 - inInner);

            accentBand = (1.0 - smoothstep(0.005, 0.026, abs(asymRad - innerR))) * 0.95;
            secondaryStreak = (1.0 - smoothstep(0.004, 0.020, abs(asymRad - midRingOut))) * smoothstep(-0.35, 0.25, openAlign);
        }

        float3 gCol = lerp(poleLight, poleDark, isDarkField);
        float pixelIsDark = lerp(flipped, 1.0 - flipped, isDarkField);
        float overlayOp = 1.0;

        if (useHybridReadability)
        {
            // Vefects-readable warped high-contrast inverted scene canvas WITH punch-axis directional speed blur:
            // arena geometry, shadows & floor lines streak parallel to +punchDir like a manga launch panel!
            float2 sceneWarpedUV = ScreenImpactMirrorUV(warpedUV + charWarpUVOffset * 0.44);
            float2 bgStreakVec = dirUV * (dirBlurStrength * lerp(0.0, 1.35, dirBlurCohesion) * lerp(0.85, 1.25, saturate(intensity - 0.5)));
            float3 sceneRgb = dirBlurCohesion > 0.02
                ? SiSampleDirectionalSceneStreak(sceneWarpedUV, bgStreakVec, seed + flipped * 13.1)
                : SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, sceneWarpedUV, 0).rgb;
            float sceneLuma = dot(sceneRgb, float3(0.299, 0.587, 0.114));

            float2 envStep = _ImpactSilhouetteTexel.xy * 4.5;
            float3 envAvg = (
                SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(sceneWarpedUV + float2(envStep.x, envStep.y)), 0).rgb +
                SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(sceneWarpedUV - float2(envStep.x, envStep.y)), 0).rgb +
                SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(sceneWarpedUV + float2(envStep.x, -envStep.y)), 0).rgb +
                SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(sceneWarpedUV - float2(envStep.x, -envStep.y)), 0).rgb
            ) * 0.25;
            float envAvgLuma = dot(envAvg, float3(0.299, 0.587, 0.114));
            float envEdge = smoothstep(0.025, 0.145, abs(sceneLuma - envAvgLuma));

            float3 readableField;
            if (isBwBeat)
            {
                // Brief stark high-contrast Black & White impact beat (flipStart .. sweepStart):
                // pure ink & paper etched with parallel directional speed-streak lines along +punchDir!
                float bwPaperInk = saturate(max(smoothstep(0.24, 0.58, envEdge) * 0.94,
                                                (1.0 - smoothstep(0.14, 0.34, sceneLuma)) * 0.96));
                float bwInkEdge = saturate(max(smoothstep(0.26, 0.62, envEdge) * 0.90,
                                               smoothstep(0.76, 0.94, sceneLuma) * 0.72));
                float dirHatchN = SiValueNoise(float2(side * 68.0 + seed * 17.3, fwd * 2.8 - gT * 8.5));
                float dirHatchMask = smoothstep(0.76, 0.92, dirHatchN) * smoothstep(-0.28, 0.24, fwd) * dirBiasNorm * 0.65;
                float3 bwLightScene = lerp(paperCol, inkCol, saturate(max(bwPaperInk, dirHatchMask * 0.75)));
                float3 bwDarkScene = lerp(inkCol, paperCol, saturate(max(bwInkEdge, dirHatchMask * 0.72)));
                readableField = lerp(bwLightScene, bwDarkScene, pixelIsDark);
                gCol = lerp(gCol, readableField, saturate(sceneReadability * 0.92));
                overlayOp = lerp(1.0, 0.88, sceneReadability);
            }
            else
            {
                // Beat 2A: Vefects-readable warped color-inverted scene canvas
                float3 sceneContrast = saturate(SiContrast(sceneRgb, 1.48));
                float3 sceneInverted = saturate(1.0 - sceneContrast);
                float sceneInvLuma = dot(sceneInverted, float3(0.299, 0.587, 0.114));
                float3 sceneInvTint = lerp(sceneInvLuma.xxx, sceneInverted, 0.44);
                float3 sceneMonoLive = lerp(sceneLuma.xxx, sceneContrast, 0.28);

                // Dark-pole readable scene: moody ink-graded warped world with luminous edge contours
                float3 readableDarkScene = lerp(inkCol, sceneMonoLive * 0.56 + sceneInvTint * 0.18, 0.72);
                readableDarkScene = lerp(readableDarkScene, lerp(paperCol, rimColA, 0.24),
                                         saturate(envEdge * 0.64 + smoothstep(0.68, 0.96, sceneLuma) * 0.24 + streakDetailLine * envEdge * 0.22));

                // Light-pole readable scene: bright negative-print paper with crisp shadows, pillars & inverted landmarks
                float darkRelief = saturate(1.0 - smoothstep(0.08, 0.72, sceneLuma));
                float3 readableLightScene = lerp(paperCol, sceneInvTint * 0.68 + paperCol * 0.34, 0.58);
                readableLightScene = lerp(readableLightScene, lerp(inkCol, sceneInverted * 0.42, 0.32),
                                          saturate(darkRelief * 0.56 + envEdge * 0.74));

                readableField = lerp(readableLightScene, readableDarkScene, pixelIsDark);
                gCol = lerp(gCol, readableField, sceneReadability);
                overlayOp = lerp(1.0, 0.74, sceneReadability);
            }
        }

        float actorHaloQuiet = max(
            1.0 - smoothstep(0.055, 0.145, rA),
            1.0 - smoothstep(targetR * 0.82, targetR * 1.38 + 0.05, rT));
        float clutterGuard = 1.0 - actorHaloQuiet * 0.52;

        float fwdReachScale = clamp(fwdRoom * 1.35, 0.42, 1.30);
        float downrangeMask = smoothstep(-0.04, (targetR * 0.75 + 0.14) * fwdReachScale, tFwd)
                            * (1.0 - smoothstep(0.45, 1.35, abs(tSide) / max(0.18, tFwd + 0.25)));
        float shardNoiseA = SiValueNoise(float2(angT * 15.0 + seed * 3.3, rT * 14.0 - expandEase * 5.2));
        float shardNoiseB = SiValueNoise(float2(angT * 31.0 - seed * 5.7, rT * 26.0 - expandEase * 8.4));
        float shardMask = step(0.74, shardNoiseA * 0.58 + shardNoiseB * 0.42) * step(0.28, downrangeMask) * saturate(spikeAmp) * clutterGuard;
        gCol = lerp(gCol, poleDark, shardMask * 0.92 * overlayOp);

        float exitStart = targetR * 0.35;
        float exitLen = lerp(0.16, min(fwdRoom * 1.25, 0.62 + targetR * 1.20), expandEase) * intensity;
        float exitProgress = saturate((tFwd - exitStart) / max(0.08, exitLen));
        float inExitFwd = smoothstep(exitStart - 0.03, exitStart + 0.04, tFwd) * (1.0 - smoothstep(exitStart + exitLen * 0.72, exitStart + exitLen, tFwd));
        float exitConeW = max(0.025, targetR * 0.50 + (tFwd - exitStart) * 0.40);
        float exitSpikes = SiAnimeAngularSpikes(angT, 7.5, seed * 8.1 + expandEase * 2.4);
        float exitConeMask = (1.0 - smoothstep(exitConeW * 0.55, exitConeW + exitSpikes * 0.16, abs(tSide)))
                           * inExitFwd * smoothstep(0.16, 0.40, u) * targetEmphasis;
        float exitLance = step(0.45, exitSpikes) * exitConeMask;
        gCol = lerp(gCol, activeAccent, exitConeMask * 0.55 * overlayOp);
        gCol = lerp(gCol, poleLight, exitLance * 0.78 * (1.0 - exitProgress * 0.5) * overlayOp);

        float rearBoost = lerp(0.55, 1.15, saturate(-fwdVsRearBal * 0.5 + 0.5));
        float rearLen = lerp(0.12, min(rearRoom * 1.15, 0.58), expandEase) * intensity * rearBoost;
        float rearDist = max(0.0, -fwd - 0.05);
        float inRearCone = smoothstep(0.04, 0.12, -fwd) * (1.0 - smoothstep(rearLen * 0.68, rearLen, rearDist));
        float rearConeW = 0.05 + rearDist * 0.46;
        float rearSpikes = SiAnimeAngularSpikes(ang + 3.14159, 6.4, seed * 4.7 + expandEase * 2.1);
        float rearMask = (1.0 - smoothstep(rearConeW * 0.50, rearConeW + rearSpikes * 0.14, abs(side)))
                       * inRearCone * smoothstep(0.15, 0.36, u) * clutterGuard;
        gCol = lerp(gCol, lerp(activeSecondary, poleLight, 0.55), rearMask * 0.48 * step(0.38, rearSpikes) * overlayOp);

        gCol = lerp(gCol, activeAccent, saturate(accentBand * 0.94 * lerp(0.65, 1.0, clutterGuard) * lerp(1.0, 0.88, sceneReadability * (useHybridReadability ? 1.0 : 0.0))));
        gCol = lerp(gCol, activeSecondary, saturate(secondaryStreak * 0.86 * clutterGuard * lerp(1.0, 0.86, sceneReadability * (useHybridReadability ? 1.0 : 0.0))));

        float2 bridgeA = (attackerUV - epicenter) * aspectScale;
        float2 bridgeB = (targetUV - epicenter) * aspectScale + dir * (targetR * 0.55);
        float2 ba = bridgeB - bridgeA;
        float baLenSq = max(1e-4, dot(ba, ba));
        float hBridge = saturate(dot(delta - bridgeA, ba) / baLenSq);
        float bridgeDist = length((delta - bridgeA) - ba * hBridge);
        float bridgeThin = lerp(0.014, 0.005, expandEase) * (1.0 + sin(hBridge * 3.14159265) * 0.8);
        float bridgeMask = (1.0 - smoothstep(bridgeThin * 0.4, bridgeThin + 0.005, bridgeDist)) * (1.0 - expandEase * 0.55);
        gCol = lerp(gCol, isBwBeat ? paperCol : lerp(rimColB, paperCol, 0.65), bridgeMask * lerp(0.72, 0.20, anyCoreActor));

        // Measure actual composited background luminance BEFORE drawing characters so BOTH characters
        // automatically take high-contrast figure-ground polarity (dark graphic silhouette on bright beams/floor,
        // crisp luminous silhouette on dark ink voids — never white-on-white static!).
        float bgLuma = dot(gCol, float3(0.299, 0.587, 0.114));
        float bgIsBright = saturate(lerp(1.0 - pixelIsDark, smoothstep(0.32, 0.54, bgLuma), 0.72));
        float charReadMix = useHybridReadability ? saturate(sceneReadability * 1.15) : 0.0;

        if (isTarget > 0.5 && targetEmphasis > 0.01)
        {
            float crackSpikes = SiAnimeAngularSpikes(ang, 11.0, seed * 6.3 + flipped * 3.1);
            float crackNoise = SiValueNoise(float2(ang * 22.0 + seed * 2.1, rad * 18.0));
            float crackReach = 1.0 - smoothstep(targetR * 0.35, targetR * 2.25 + 0.12, rad);
            float crackMask = step(0.68, crackSpikes * 0.62 + crackNoise * 0.38) * crackReach;

            float entrySide = smoothstep(-targetR * 0.55, targetR * 0.55, -tFwd);
            float exitSide = smoothstep(-targetR * 0.35, targetR * 0.65, tFwd);

            float3 tgtLiveRgb = float3(0.5, 0.5, 0.5);
            if (useHybridReadability)
            {
                // Unwarped body UV inside core keeps 3D armor/limb planes crisp; warped UV reserved for outer streaks
                float2 tgtBodyUV = ScreenImpactMirrorUV(tgtStreakOnly > 0.5 ? lerp(targetBaseUV, targetSampleUV, 0.65) : targetBaseUV);
                tgtLiveRgb = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, tgtBodyUV, 0).rgb;
            }

            if (flipped < 0.5)
            {
                float3 tgtSolid = lerp(paperCol, rimColB, entrySide * 0.22);
                if (useHybridReadability && tgtStreakOnly < 0.5)
                {
                    float3 tgtRimTint = lerp(accentCol, rimColB, entrySide * 0.55);
                    float3 tgtGraphic = SiContrastReadableSilhouette(tgtLiveRgb, targetNdotV, bgIsBright, inkCol, paperCol, tgtRimTint);
                    tgtSolid = lerp(tgtSolid, tgtGraphic, charReadMix);
                }
                float3 tgtCol = tgtSolid;
                float3 crackInk = useHybridReadability ? lerp(inkCol, paperCol, bgIsBright * 0.85) : inkCol;
                tgtCol = lerp(tgtCol, crackInk, crackMask * (useHybridReadability ? 0.68 : 0.95));
                // Contact-facing hot crimson/gold impact edge + bold outer silhouette keyline
                tgtCol = lerp(tgtCol, lerp(accentCol, paperCol, 0.25), saturate(targetFresnel * 0.72 * entrySide + targetEdge * 0.82 * entrySide));
                float3 tgtBorderCol = useHybridReadability
                    ? lerp(paperCol, inkCol, bgIsBright)
                    : lerp(inkCol, paperCol, pixelIsDark * 0.0);
                tgtCol = lerp(tgtCol, tgtBorderCol, targetEdge * (1.0 - entrySide * 0.35));
                if (useCharStreaks && tgtStreakOnly > 0.5)
                {
                    // Outer torn kinetic spikes match figure-ground contrast: dark ink needles over bright beams, bright needles over dark voids!
                    if (useHybridReadability)
                    {
                        float3 streakBase = lerp(paperCol, inkCol, bgIsBright);
                        float3 streakAccent = lerp(inkCol, lerp(accentCol, rimColB, 0.40), bgIsBright);
                        tgtCol = lerp(streakBase, streakAccent, streakDetailLine * 0.52);
                    }
                    else
                    {
                        tgtCol = lerp(tgtCol, inkCol, streakDetailLine * 0.42);
                    }
                }
                tgtCol = lerp(tgtCol, lerp(inkCol, paperCol, bgIsBright), overlapSepEdge * (useCharStreaks ? 0.94 : 0.0));
                gCol = tgtCol;
            }
            else
            {
                float3 tgtSolid = inkCol;
                if (isBwBeat && tgtStreakOnly < 0.5)
                {
                    // Brief stark B&W beat: polarity-aware solid manga silhouette (jet-black on paper, crisp paper-white on ink!)
                    float tLuma = dot(tgtLiveRgb, float3(0.299, 0.587, 0.114));
                    float tCelHi = smoothstep(0.46, 0.74, tLuma * 0.58 + targetNdotV * 0.50);
                    float3 bwOnLight = lerp(inkCol, paperCol, tCelHi * 0.34);
                    float3 bwOnDark = lerp(paperCol, inkCol, (1.0 - tCelHi) * 0.32);
                    float3 tgtBw = lerp(bwOnDark, bwOnLight, bgIsBright);
                    tgtSolid = lerp(tgtSolid, tgtBw, charReadMix);
                }
                float3 tgtCol = tgtSolid;
                float3 crackCol = isBwBeat ? lerp(inkCol, paperCol, bgIsBright) : lerp(paperCol, rimColA, 0.45);
                float3 rimPopCol = isBwBeat ? lerp(inkCol, paperCol, bgIsBright) : lerp(accentCol, paperCol, 0.55);
                tgtCol = lerp(tgtCol, crackCol, crackMask * 0.88);
                tgtCol = lerp(tgtCol, rimPopCol, saturate(targetEdge * 0.88 + pow(targetFresnel, 1.8) * 0.68 * exitSide));
                if (useCharStreaks && tgtStreakOnly > 0.5)
                {
                    float3 bwStreakMain = isBwBeat ? lerp(paperCol, inkCol, bgIsBright) : inkCol;
                    float3 bwStreakVein = isBwBeat ? lerp(inkCol, paperCol, bgIsBright) : lerp(paperCol, rimColA, 0.50);
                    tgtCol = lerp(bwStreakMain, bwStreakVein, streakDetailLine * 0.48);
                }
                tgtCol = lerp(tgtCol, lerp(inkCol, paperCol, bgIsBright), overlapSepEdge * (useCharStreaks ? 0.94 : 0.0));
                gCol = tgtCol;
            }
        }
        else if (isAttacker > 0.5)
        {
            float punchFace = smoothstep(-0.04, 0.14, -fwd);
            float3 atkCol = inkCol;
            if (useHybridReadability && atkStreakOnly < 0.5)
            {
                float3 atkLiveRgb = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, uv, 0).rgb;
                if (isBwBeat)
                {
                    // Brief stark B&W beat: solid high-contrast manga Niko silhouette opposite the background tone
                    float aLuma = dot(atkLiveRgb, float3(0.299, 0.587, 0.114));
                    float aCelHi = smoothstep(0.46, 0.74, aLuma * 0.54 + attackerNdotV * 0.54);
                    float3 bwOnLight = lerp(inkCol, paperCol, aCelHi * 0.32);
                    float3 bwOnDark = lerp(paperCol, inkCol, (1.0 - aCelHi) * 0.30);
                    atkCol = lerp(atkCol, lerp(bwOnDark, bwOnLight, bgIsBright), charReadMix);
                }
                else
                {
                    // Beat 2A: bold graphic Niko silhouette popping sharply off bright beams/floor AND dark voids
                    float3 atkRimTint = lerp(rimColA, rimColB, punchFace);
                    float3 atkGraphic = SiContrastReadableSilhouette(atkLiveRgb, attackerNdotV, bgIsBright, inkCol, paperCol, atkRimTint);
                    atkCol = lerp(atkCol, atkGraphic, charReadMix);
                }
            }
            float depthRimBoost = saturate(-depthOrder * 0.85) * 0.55 + (1.0 - actorSepNorm) * 0.25;
            float sepEdge = attackerEdge * saturate(lerp(0.76, 1.0, max(isDarkField, flipped)) + depthRimBoost);
            float3 atkBorderCol = isBwBeat
                ? lerp(paperCol, inkCol, bgIsBright)
                : (useHybridReadability
                    ? lerp(lerp(paperCol, rimColA, 0.35), lerp(inkCol, rimColA, 0.22), bgIsBright)
                    : lerp(paperCol, rimColA, 0.35));
            atkCol = lerp(atkCol, atkBorderCol, sepEdge);
            atkCol = lerp(atkCol, isBwBeat ? lerp(inkCol, paperCol, bgIsBright) : lerp(rimColB, accentCol, 0.35), saturate(pow(attackerFresnel, 2.0) * punchFace * 0.72));
            if (useCharStreaks && atkStreakOnly > 0.5)
            {
                float3 atkStreakMain = useHybridReadability ? lerp(paperCol, inkCol, bgIsBright) : inkCol;
                float3 atkStreakVein = isBwBeat ? lerp(inkCol, paperCol, bgIsBright) : lerp(paperCol, rimColA, 0.48);
                atkCol = lerp(atkStreakMain, atkStreakVein, streakDetailLine * 0.48);
            }
            atkCol = lerp(atkCol, lerp(inkCol, paperCol, bgIsBright), overlapSepEdge * (useCharStreaks ? 0.94 : 0.0));
            gCol = atkCol;
        }
        else if (useCharStreaks && actorChromaTip > 0.01)
        {
            // Signature Vefects cyan/electric chromatic micro-glint (snaps crisp B&W during the brief B&W beat)
            float3 tipCol = isBwBeat ? lerp(paperCol, inkCol, bgIsBright) : lerp(rimColA, paperCol, 0.22);
            gCol = lerp(gCol, tipCol, saturate(actorChromaTip * 0.72));
        }

        // Tight surgical fist-contact spark & hollow framing ring — attenuated over solid character interiors
        // so Niko's outstretched fist & the Boss's struck torso stay clearly viewable right around the contact!
        float pinR = lerp(0.036, 0.015, expandEase) * intensity;
        float pinDiamond = abs(fwd) * 0.82 + abs(side) * 1.18;
        float pinCore = (1.0 - smoothstep(pinR * 0.42, pinR, pinDiamond)) * lerp(1.0, 0.78, anyCoreActor);
        float pinRing = (1.0 - smoothstep(0.003, 0.011, abs(rad - lerp(0.055, 0.21, expandEase)))) * (1.0 - expandEase * 0.72) * lerp(0.84, 0.26, anyCoreActor);
        gCol = lerp(gCol, isBwBeat ? paperCol : lerp(paperCol, rimColB, 0.25), saturate(pinCore + pinRing));

        float crestWidth = 0.020 * lerp(0.85, 1.15, saturate(intensity - 0.5));
        float crestEnv = (1.0 - smoothstep(0.0, crestWidth, abs(u - sweepStart))) * smoothstep(0.32, 0.44, u);
        float crestShape = saturate(1.0 - rad * 0.55 + spikeA * 0.35);
        gCol = lerp(gCol, paperCol, saturate(crestEnv * crestShape * (isBwBeat ? 0.82 : (useHybridReadability ? 0.58 : 0.88))));

        finalCol = lerp(liveCol, gCol, graphicMask);
        finalCol = lerp(finalCol, isBwBeat ? paperCol : lerp(paperCol, activeAccent, 0.35), wipeRim * 0.92);
    }

    if (u >= sweepStart)
    {
        float relU = saturate((u - sweepStart) / max(0.05, 1.0 - sweepStart));
        float relDecay = 1.0 - relU;

        if (isTarget > 0.5 && targetEmphasis > 0.01)
        {
            float afterglow = (relDecay * relDecay) * targetEmphasis;
            float rimPop = saturate(targetEdge * 0.75 + pow(targetFresnel, 1.9) * 0.70);
            finalCol = lerp(finalCol, lerp(accentCol, paperCol, 0.42), rimPop * afterglow * 0.78 * (1.0 - graphicMask));
            if (useCharStreaks && tgtStreakOnly > 0.5 && charStreakAfterglow > 0.01)
            {
                // Vefects f_0039..f_0040 fine radial needle-scratches lingering off the staggering Boss over live 3D!
                float scratchAlpha = saturate(relDecay * charStreakAfterglow * 0.92) * (1.0 - graphicMask);
                float3 scratchCol = lerp(paperCol, accentCol, 0.28 * (1.0 - streakDetailLine));
                finalCol = lerp(finalCol, scratchCol, scratchAlpha);
            }
        }
        else if (useCharStreaks && atkStreakOnly > 0.5 && charStreakAfterglow > 0.01)
        {
            // Fine radial needle-scratches trailing off Niko's punching silhouette as live 3D returns!
            float atkScratchAlpha = saturate(relDecay * charStreakAfterglow * 0.82) * (1.0 - graphicMask);
            float3 atkScratchCol = lerp(paperCol, rimColA, 0.38);
            finalCol = lerp(finalCol, atkScratchCol, atkScratchAlpha);
        }
        else if (useCharStreaks && actorChromaTip > 0.01 && charStreakAfterglow > 0.01)
        {
            finalCol = lerp(finalCol, rimColA, saturate(actorChromaTip * relDecay * charStreakAfterglow * 0.55) * (1.0 - graphicMask));
        }

        float releaseRingR = lerp(0.10, 0.68 + targetR * 0.85, 1.0 - relDecay * relDecay * relDecay);
        float releaseRing = (1.0 - smoothstep(0.0, 0.026, abs(rad - releaseRingR))) * (relDecay * relDecay) * 0.58;
        float releaseCore = exp(-rad * 3.8) * (relDecay * relDecay * relDecay) * 0.42;
        finalCol = lerp(finalCol, lerp(paperCol, rimColA, 0.22), saturate((releaseRing + releaseCore) * (1.0 - graphicMask)));
    }
    }

    return finalCol;
}

// =============================================================================
// PASS 2: STAGE 7 VEFECTS OVERVIEW IMPACT (VIDEO & OVERVIEW SCENE REFERENCE)
// Exact 4-beat choreography observed in Vefects Easy Impact Frames Overview Scene:
//   Beat 1 (0.00..0.215): Pitch-black void + bright radially feathered Niko & Boss silhouettes
//                         + blinding spiky pure-white core + neon crimson Zap bolt + black crack tendrils
//   Beat 2 (0.215..0.655): HARD INVERTED WHITEOUT (#F0F0F3) + chunky (Size=0.3) polar blue-noise
//                          radially torn pure-black silhouettes with cyan chroma micro-glints
//                          + HUGE expanding pure-black jagged spiky LUT Core ring
//                          + radial black ink needles inside center + eroding crimson Zap shards
//   Beat 3 (0.655..0.870): HARD FLIP BACK TO MOODY DARK LIVE 3D + fine radial white edge scratches
//                          + GIANT pure-white spiky LUT Core ring sweeping across viewport
//                          + bright glossy white/iridescent Shockwave Dome crescent at contact
//   Beat 4 (0.870..1.000): Ring sweeps past viewport corners, radial scratches & desaturation
//                          cleanly release to full-color 3D gameplay + 3D shockwave & wind
// =============================================================================
#elif defined(SCREEN_IMPACT_VEFECTS_OVERVIEW_PASS)

// Evaluates the crisp jagged crimson-magenta Zap lightning bolt (primary vertical-open bolt + forked branch)
// Returns float3(outerZapMask, hotInnerCoreMask, baseFlareGlow).
float3 SiEvaluateVefectsCrimsonZap(
    float2 delta,
    float2 zapAxis,
    float2 zapPerp,
    float rad,
    float u,
    float seed,
    float zapIntensity)
{
    if (zapIntensity <= 0.005 || u >= 0.47)
        return float3(0.0, 0.0, 0.0);

    float along = dot(delta, zapAxis);
    float across = dot(delta, zapPerp);

    // Base crimson-pink contact flare (strong in Beat 1, fading swiftly in early Beat 2)
    float flareEnv = (1.0 - smoothstep(0.14, 0.30, u)) * saturate(zapIntensity);
    float baseFlare = exp(-rad * 7.5) * flareEnv;

    if (along < -0.025)
        return float3(0.0, 0.0, baseFlare);

    // Organic crooked S-kink + high-frequency jagged lightning displacement
    float2 nLow  = SiSampleNoiseLodXY(float2(along * 1.85 + seed * 0.13, 0.27 + floor(u * 18.0) * 0.02));
    float2 nHigh = SiSampleNoiseLodXY(float2(along * 6.40 + seed * 0.37, 0.73));

    float kinkEnv = smoothstep(0.0, 0.18, along);
    float midS = sin(along * 9.5 + seed * 2.7) * 0.030 * kinkEnv;
    float sharpZig = ((nLow.x - 0.5) * 0.088 + (nHigh.x - 0.5) * 0.032) * kinkEnv;
    // Signature sharp stepped elbow around mid-height (mirroring Overview Scene Zap silhouette)
    float elbow = exp(-pow((along - 0.24) * 14.0, 2.0)) * 0.038 * (SiHash21(float2(seed, 9.1)) > 0.5 ? 1.0 : -1.0);
    float spineCenter = midS + sharpZig + elbow;

    float dMain = abs(across - spineCenter);

    // Tapered irregular lightning thickness (thick near bright contact base, whipping thinner upward)
    float widthNoise = 0.65 + nHigh.y * 0.75;
    float baseHalfW = lerp(0.0155, 0.0068, saturate(along * 1.15)) * widthNoise * lerp(0.78, 1.18, saturate(zapIntensity * 0.7));
    float reachMask = smoothstep(-0.02, 0.025, along) * (1.0 - smoothstep(0.78, 1.08, along));

    // Secondary forked sub-branch splitting off near the elbow
    float branchStart = 0.16;
    float branchT = saturate((along - branchStart) / 0.34);
    float branchSide = spineCenter + branchT * 0.075 * (elbow >= 0.0 ? -1.0 : 1.0) + (nHigh.y - 0.5) * 0.022 * branchT;
    float dBranch = abs(across - branchSide);
    float branchHalfW = baseHalfW * 0.48 * (1.0 - branchT * 0.75);
    float branchValid = step(branchStart, along) * (1.0 - smoothstep(0.36, 0.54, along));

    float mainOuter = (1.0 - smoothstep(baseHalfW * 0.55, baseHalfW + 0.004, dMain)) * reachMask;
    float mainCore  = (1.0 - smoothstep(baseHalfW * 0.18, baseHalfW * 0.45 + 0.0015, dMain)) * reachMask;
    float branchOuter = (1.0 - smoothstep(branchHalfW * 0.45, branchHalfW + 0.003, dBranch)) * branchValid;

    // Crisp Vefects-style noise erosion across Beat 2 (u = 0.215..0.45): fractures into sharp pink shards!
    float erodeT = smoothstep(0.20, 0.46, u);
    float2 erodeN = SiSampleNoiseLodXY(float2(along * 4.5 + seed * 0.29, across * 5.2 + 0.41));
    float erodeMask = smoothstep(erodeT * 1.12, erodeT * 1.12 + 0.035, saturate(erodeN.x * 0.78 + (1.0 - along * 0.55) * 0.28 + 0.08));

    float outer = saturate(max(mainOuter, branchOuter)) * erodeMask * saturate(zapIntensity);
    float core = saturate(mainCore) * erodeMask * saturate(zapIntensity);
    return float3(outer, core, baseFlare);
}

// Evaluates 4 sharp jet-black contact crack tendrils radiating horizontally/diagonally across the Beat 1 white core
float SiEvaluateVefectsBlackTendrils(float2 delta, float2 dir, float2 perp, float rad, float u, float seed)
{
    if (u >= 0.24 || rad > 0.38 || rad < 0.015)
        return 0.0;

    float fwd = dot(delta, dir);
    float side = dot(delta, perp);
    float ang = atan2(side, fwd);
    float ang01 = frac(ang / SI_TAU + 1.0);

    // 4 asymmetric horizontal-ish tendrils radiating from fist contact
    float2 nT = SiSampleNoiseLodXY(float2(rad * 4.2 + seed * 0.17, ang01 * 2.4 + 0.31));
    float angWobble = (nT.x - 0.5) * 0.28 * smoothstep(0.02, 0.22, rad);

    float best = 0.0;
    float angles[4] = { 0.18, 2.86, -0.34, -2.72 };
    UNITY_LOOP
    for (int i = 0; i < 4; i++)
    {
        float targetAng = angles[i] + (SiHash21(float2((float)i + seed * 3.1, 4.7)) - 0.5) * 0.32;
        float dAng = abs(atan2(sin(ang - targetAng + angWobble), cos(ang - targetAng + angWobble)));
        float arcDist = dAng * rad;
        float reach = lerp(0.16, 0.34, SiHash21(float2((float)i + seed * 7.3, 1.9)));
        float lenMask = smoothstep(0.018, 0.045, rad) * (1.0 - smoothstep(reach * 0.65, reach, rad));
        float halfW = lerp(0.0085, 0.0018, saturate(rad / max(0.05, reach)));
        float tMask = (1.0 - smoothstep(halfW * 0.45, halfW + 0.002, arcDist)) * lenMask;
        best = max(best, tMask);
    }

    float fade = 1.0 - smoothstep(0.18, 0.24, u);
    return best * fade;
}

float3 ScreenImpactEvaluateVefectsOverview(float2 uv, float3 identityRgb)
{
    float u = saturate(_ImpactAnimeParams.y);
    float seed = _ImpactProcMetrics.x;
    float intensity = clamp(_ImpactProcMetrics.y, 0.55, 1.55);
    float targetEmphasis = clamp(_ImpactProcTuning.x, 0.0, 1.6);
    float hasActors = _ImpactAnimeDir.w;

    float warpStrength = clamp(_ImpactVefectsParamsA.x, 0.0, 0.14);
    float ringAmpBase  = clamp(_ImpactVefectsParamsA.y, 1.0, 6.0);
    float ringSpikes   = clamp(_ImpactVefectsParamsA.z, 0.0, 0.35);
    float zapInt       = clamp(_ImpactVefectsParamsA.w, 0.0, 2.0);
    float chromaSplit  = clamp(_ImpactVefectsParamsB.x, 0.0, 1.2);
    float domeGlowInt  = clamp(_ImpactVefectsParamsB.y, 0.0, 2.0);
    float worldContrast = clamp(_ImpactVefectsParamsB.z, 1.0, 14.0);
    float vefectsDirBlurCohesion = clamp(_ImpactVefectsParamsB.w, 0.0, 1.5);
    float vefectsBlurStrength = max(0.0, _ImpactAnimeDir.z);

    float3 pitchBlack = _ImpactAnimeInk.rgb;
    float3 starkWhite = _ImpactAnimePaper.rgb;
    float3 zapColor   = _ImpactVefectsZapColor.rgb;

    float aspect = max(0.01, _ImpactCenter.z);
    float2 epicenter = _ImpactCenter.xy;
    float2 delta = (uv - epicenter) * float2(aspect, 1.0);
    float rad = length(delta);
    float ang = atan2(delta.y, delta.x);
    float ang01 = frac(ang / SI_TAU + 1.0);
    float2 radialDir = rad > 1e-4 ? (delta / rad) : float2(1.0, 0.0);
    float2 tangDir = float2(-radialDir.y, radialDir.x);

    float2 dir = _ImpactAnimeDir.xy;
    float dirLen = length(dir);
    dir = dirLen > 1e-4 ? (dir / dirLen) : float2(1.0, 0.0);
    float2 perp = float2(-dir.y, dir.x);
    float depthOrder = clamp(_ImpactProcSpatial.x, -1.0, 1.0);
    float targetInFront = step(0.15, -depthOrder);

    // -------------------------------------------------------------------------
    // 1. Exact Vefects Overview Hard Step-Cut Beat Timeline (matching f_0033..f_0040)
    //    Beat 1 (0.000..0.215): Dark void, fine streaks (Size=1.05), White spiky core + Crimson Zap
    //    Beat 2 (0.215..0.655): HARD INVERTED WHITEOUT, chunky streaks (Size=0.30), Black spiky ring
    //    Beat 3 (0.655..0.870): HARD FLIP BACK TO DARK LIVE 3D, fine streaks (Size=1.05), Giant White ring
    //    Beat 4 (0.870..1.000): Ring clears viewport corners, scratches & desat settle to live 3D
    // -------------------------------------------------------------------------
    float isBeat1 = step(u, 0.215);
    float isBeat2 = step(0.215, u) * step(u, 0.655);
    float isBeat3 = step(0.655, u) * step(u, 0.870);
    float isBeat4 = step(0.870, u);
    float releaseFade = 1.0 - smoothstep(0.82, 0.995, u);

    // Vefects CustomData Size curve: 1.05 (fine needles) -> 0.30 (bold chunky zigzags at Beat 2!) -> 1.05 (fine needles)
    float noiseSizeX = lerp(1.05, 0.30, isBeat2);
    float warpBeatAmp = isBeat1 * 0.62 + isBeat2 * 1.38 + isBeat3 * 0.72 + isBeat4 * (0.42 * releaseFade);

    // -------------------------------------------------------------------------
    // 2. Authentic Vefects Polar Blue-Noise Radial UV Warp (NO sizeMul shrink bug!)
    //    Samples polar stretched blue noise (high angular frequency, tiny 0.01 radial frequency)
    //    so actor & scene edges tear radially away from the confirmed fist contact point!
    // -------------------------------------------------------------------------
    float animT = _ImpactCenter.w;
    float2 warpNoiseA = SiSampleNoiseLodXY(float2(ang01 * noiseSizeX + seed * 0.07 + animT * 0.10,
                                                  rad * 0.012 - animT * 0.12));
    float2 warpNoiseB = SiSampleNoiseLodXY(float2(ang01 * (noiseSizeX * 2.55) + seed * 0.19 - animT * 0.08,
                                                  rad * 0.026 + animT * 0.09));

    // Strongly radial displacement with subtle punch-axis directional momentum lean
    float radPull = ((warpNoiseA.x - 0.5) * 1.48 + (warpNoiseB.x - 0.5) * 0.52);
    float tanZig  = ((warpNoiseA.y - 0.5) * 0.38 + (warpNoiseB.y - 0.5) * 0.18);
    float radialGate = saturate(1.0 - rad / 1.95) * smoothstep(0.012, 0.075, rad);
    float effWarp = warpStrength * warpBeatAmp * radialGate * lerp(0.88, 1.24, saturate(intensity - 0.5));
    float2 biasedAxis = normalize(lerp(radialDir, dir, 0.24 * saturate(vefectsDirBlurCohesion)));
    float2 warpDelta = (biasedAxis * radPull + tangDir * tanZig) * effWarp;

    float2 warpedUV = ScreenImpactMirrorUV(uv + float2(warpDelta.x / aspect, warpDelta.y));

    // Chromatic micro-glint offsets along the polar radial streak tips (seen on f_0035..f_0039 edges!)
    float2 chromaOff = float2(warpDelta.x / aspect, warpDelta.y) * (0.16 * chromaSplit * (isBeat2 + isBeat3 * 0.85));
    float2 warpedUVR = ScreenImpactMirrorUV(warpedUV + chromaOff);
    float2 warpedUVB = ScreenImpactMirrorUV(warpedUV - chromaOff);

    // Sample warped live 3D scene & dual-actor silhouette mask at the polar-warped UV!
    float3 liveBase   = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, uv, 0).rgb;
    float3 warpedScene = SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, warpedUV, 0).rgb;
    float  warpedLuma = dot(warpedScene, float3(0.299, 0.587, 0.114));

    // Local spatial contrast probe (keeps flat bright orthographic ground clean while catching real props/shadows!)
    float2 envStep = _ImpactSilhouetteTexel.xy * 6.0;
    float3 envAvg = (
        SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(warpedUV + float2(envStep.x, envStep.y)), 0).rgb +
        SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(warpedUV - float2(envStep.x, envStep.y)), 0).rgb +
        SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(warpedUV + float2(envStep.x, -envStep.y)), 0).rgb +
        SAMPLE_TEXTURE2D_X_LOD(_SourceTexture, sampler_LinearClamp, ScreenImpactMirrorUV(warpedUV - float2(envStep.x, -envStep.y)), 0).rgb
    ) * 0.25;
    float envAvgLuma = dot(envAvg, float3(0.299, 0.587, 0.114));
    float envDetail = abs(warpedLuma - envAvgLuma);

    // Dual-actor silhouette sampling at polar-warped UV (Niko = R, Struck Target = G, NdotV = B)
    float4 silW = hasActors > 0.5 ? SiSampleSilhouette(warpedUV) : float4(0.0, 0.0, 0.5, 0.0);
    float4 silR = (hasActors > 0.5 && chromaSplit > 0.01) ? SiSampleSilhouette(warpedUVR) : silW;
    float4 silB = (hasActors > 0.5 && chromaSplit > 0.01) ? SiSampleSilhouette(warpedUVB) : silW;

    float rawAtk = step(0.5, silW.r);
    float rawTgt = step(0.5, silW.g);
    float isAtk  = rawAtk * (1.0 - rawTgt * targetInFront);
    float isTgt  = rawTgt * (1.0 - isAtk);
    float anyActor = max(isAtk, isTgt);
    float actorNdotV = saturate(silW.b);

    // Subtle cyan chromatic fringe ONLY on torn silhouette outer tips (like f_0035..f_0039)
    float covR = max(step(0.5, silR.r), step(0.5, silR.g));
    float covB = max(step(0.5, silB.r), step(0.5, silB.g));
    float actorChromaTip = saturate(abs(covR - covB)) * chromaSplit;

    // Clean 1.7px internal boundary separating Niko from Boss when both overlap in Beat 2
    float actorSepEdge = 0.0;
    if (hasActors > 0.5 && anyActor > 0.5)
    {
        float2 px = _ImpactSilhouetteTexel.xy * 1.75;
        float4 n0 = SiSampleSilhouette(warpedUV + float2(px.x, 0.0));
        float4 n1 = SiSampleSilhouette(warpedUV - float2(px.x, 0.0));
        float4 n2 = SiSampleSilhouette(warpedUV + float2(0.0, px.y));
        float4 n3 = SiSampleSilhouette(warpedUV - float2(0.0, px.y));
        if (isAtk > 0.5)
            actorSepEdge = step(0.5, max(max(n0.g, n1.g), max(n2.g, n3.g)));
        else
            actorSepEdge = step(0.5, max(max(n0.r, n1.r), max(n2.r, n3.r)));
    }

    // -------------------------------------------------------------------------
    // 3. Compose Beat-Driven World + Radially Torn Actor Canvas
    // -------------------------------------------------------------------------
    float3 col = liveBase;

    if (isBeat1 > 0.5)
    {
        // BEAT 1 (f_0033..f_0034): Pitch-black world + stark bright white/silver radially feathered silhouettes!
        // Keep subtle high-contrast arena edge scratches in cool grey so the world feels warped into the void
        float worldAccent = smoothstep(0.065, 0.22, envDetail) * smoothstep(0.28, 0.85, warpedLuma) * 0.55;
        float worldFloorGlint = smoothstep(0.62, 0.92, warpedLuma) * (1.0 - smoothstep(0.18, 0.65, rad)) * 0.35;
        col = lerp(pitchBlack, float3(0.62, 0.64, 0.68), saturate(worldAccent + worldFloorGlint));

        // Niko & Struck Boss pop crisply as stark white / light-silver radially feathered silhouettes!
        if (anyActor > 0.5)
        {
            float shadeBand = lerp(0.76, 1.0, smoothstep(0.18, 0.72, actorNdotV));
            float3 actorWhite = lerp(float3(0.68, 0.70, 0.74), starkWhite, shadeBand);
            // Boost struck target brightness right at impact
            if (isTgt > 0.5)
                actorWhite = lerp(actorWhite, starkWhite, 0.55 * saturate(targetEmphasis));
            col = actorWhite;
        }
        // Soft cyan-white micro-glint on outer torn streak tips
        col = lerp(col, float3(0.78, 0.94, 1.0), actorChromaTip * 0.45 * (1.0 - anyActor));
    }
    else if (isBeat2 > 0.5)
    {
        // BEAT 2 (f_0035..f_0038): HARD INVERTED CRISP OFF-WHITE PAPER + JET-BLACK CHUNKY TORN SILHOUETTES!
        // Subtle crisp jagged black ink slashes from high-contrast world edges/shadows (never flooding flat ground!)
        float worldInkSlash = step(0.11, envDetail * (worldContrast * 0.16)) * step(0.18, rad) * 0.85;
        float darkShadowSlash = (1.0 - smoothstep(0.12, 0.28, warpedLuma)) * step(0.22, rad) * 0.92;
        float bgInk = saturate(max(worldInkSlash, darkShadowSlash));
        col = lerp(starkWhite, pitchBlack, bgInk);

        // Niko & Struck Boss HARD-FLIP to STARK PURE BLACK radially torn into chunky manga zigzag slashes!
        if (anyActor > 0.5)
        {
            col = pitchBlack;
            // Crisp white 1.7px separation border ONLY where Niko overlaps the Boss so both silhouettes read!
            col = lerp(col, starkWhite, actorSepEdge * 0.92);
        }

        // Signature whisper-thin electric cyan micro-glint along the jagged black streak tips (visible in f_0035..f_0038!)
        col = lerp(col, float3(0.20, 0.86, 0.95), actorChromaTip * 0.65 * (1.0 - anyActor));
    }
    else if (isBeat3 > 0.5)
    {
        // BEAT 3 (f_0039): HARD FLIP BACK TO MOODY DARKENED LIVE 3D + PUNCH-ALIGNED DIRECTIONAL LAUNCH BLUR!
        float2 dirUV = float2(dir.x / aspect, dir.y);
        float rawAtk3 = hasActors > 0.5 ? step(0.5, SiSampleSilhouette(uv).r) : 0.0;
        float rawTgt3 = hasActors > 0.5 ? step(0.5, SiSampleSilhouette(uv).g) : 0.0;
        float rawUnwarped = max(rawAtk3, rawTgt3);
        float3 darkLive = warpedScene;
        if (vefectsBlurStrength > 0.0002 && vefectsDirBlurCohesion > 0.01)
        {
            float fwd3 = dot(delta, dir);
            float side3 = dot(delta, perp);
            float corr3 = lerp(0.55, 1.32, smoothstep(-0.12, 0.22, fwd3) * exp(-abs(side3) * 2.0));
            float atkProtect3 = lerp(1.0, 0.16, rawAtk3);
            float2 b3Vec = dirUV * (vefectsBlurStrength * 1.15 * vefectsDirBlurCohesion * corr3 * atkProtect3);
            darkLive = SiSampleDirectionalMotionBlur(warpedUV, b3Vec, 0.72, seed + u * 21.0, 0.18);
        }
        float dLuma = dot(darkLive, float3(0.299, 0.587, 0.114));
        float3 monoDark = lerp(darkLive, dLuma.xxx, 0.92);
        // Dramatic dark low-key arena look matching f_0039 (dark floor, readable bright actors/landmarks)
        float3 gradedDark = saturate(SiContrast(monoDark * 0.62, 1.48) * 0.58);
        col = gradedDark;

        // Bright high-contrast live actors with crisp fine white radial needle-scratches ripping off their edges
        float edgeScratch = saturate(anyActor - rawUnwarped);
        if (rawUnwarped > 0.5)
        {
            float3 actorMid = lerp(liveBase, dot(liveBase, float3(0.299, 0.587, 0.114)).xxx, 0.82);
            col = lerp(actorMid * 1.12, starkWhite, saturate((1.0 - actorNdotV) * 0.45));
        }
        col = lerp(col, starkWhite, edgeScratch * 0.95);
        col = lerp(col, float3(0.55, 0.92, 1.0), actorChromaTip * 0.55 * (1.0 - rawUnwarped));
    }
    else
    {
        // BEAT 4 (f_0040): CLEAN RELEASE — live 3D color returns with decaying punch-vector directional blur!
        float b4T = saturate((u - 0.870) / 0.130);
        float b4Decay = 1.0 - b4T;
        float desatAmt = (1.0 - smoothstep(0.0, 0.85, b4T)) * 0.82;
        float rawAtk4 = hasActors > 0.5 ? step(0.5, SiSampleSilhouette(uv).r) : 0.0;
        float rawTgt4 = hasActors > 0.5 ? step(0.5, SiSampleSilhouette(uv).g) : 0.0;
        float rawUnwarped4 = max(rawAtk4, rawTgt4);

        float3 wLive = lerp(warpedScene, liveBase, smoothstep(0.20, 0.95, b4T));
        if (vefectsBlurStrength > 0.0002 && vefectsDirBlurCohesion > 0.01)
        {
            float2 dirUV = float2(dir.x / aspect, dir.y);
            float fwd4 = dot(delta, dir);
            float side4 = dot(delta, perp);
            float corr4 = lerp(0.48, 1.28, smoothstep(-0.12, 0.22, fwd4) * exp(-abs(side4) * 2.0));
            float atkProtect4 = lerp(1.0, 0.14, rawAtk4);
            float2 b4Vec = dirUV * (vefectsBlurStrength * 1.05 * vefectsDirBlurCohesion * (b4Decay * b4Decay) * corr4 * atkProtect4);
            wLive = SiSampleDirectionalMotionBlur(lerp(warpedUV, uv, b4T), b4Vec, 0.78, seed + u * 27.0, 0.16 * b4Decay);
        }
        float l4 = dot(wLive, float3(0.299, 0.587, 0.114));
        col = lerp(wLive, l4.xxx, desatAmt);

        // Residual fine radial edge scratches on actor silhouettes fading smoothly away
        float edgeScratch4 = saturate(anyActor - rawUnwarped4) * b4Decay;
        col = lerp(col, starkWhite, edgeScratch4 * 0.55);
    }

    // -------------------------------------------------------------------------
    // 4. THE HERO SIGNATURE: Expanding Spiky LUT Core Ring (T_VFX_Radial_Core_LUT_01_End!)
    //    Beat 1 (f_0033..34): Dense PURE WHITE spiky starburst core -> hollowing right at u~0.18
    //    Beat 2 (f_0035..38): THICK PURE BLACK spiky ring expanding rapidly across the white paper
    //                         + fine black radial speed-needles converging inside the cleared center
    //    Beat 3 (f_0039):     GIANT PURE WHITE spiky ring spanning the entire viewport
    //    Beat 4 (f_0040):     Ring sweeps out past the viewport corners and clears cleanly
    // -------------------------------------------------------------------------
    float panCurve = pow(u, 1.50) * 1.48 + u * 0.14;
    float effAmp = clamp(ringAmpBase * 0.62, 0.75, 3.4);

    // Multi-frequency polar blue-noise spike modulation (both fine bristles & bold sawtooth spikes!)
    float2 spFine   = SiSampleNoiseLodXY(float2(ang01 * 3.8 + seed * 0.11 + animT * 0.35, rad * 0.010 + animT * 1.4));
    float2 spCoarse = SiSampleNoiseLodXY(float2(ang01 * 1.4 + seed * 0.23 - animT * 0.25, rad * 0.015 + animT * 0.9));
    float spikeWave = (spFine.x * 0.60 + spCoarse.x * 0.40);
    float ringNoiseDisp = (spikeWave - 0.35) * (ringSpikes * 2.15 * lerp(0.85, 1.25, saturate(intensity - 0.5)));

    // Compute exact Vefects LUT U coordinate (widened slightly around the 0.928 band center for bold f_0035..39 thickness)
    float rawMaskU = (1.0 - rad * effAmp) + panCurve + ringNoiseDisp;
    float widenedU = 0.928 + (rawMaskU - 0.928) * 0.44;
    float lutRing = 0.0;
    if (_UseImpactLutCoreMask > 0.5)
    {
        lutRing = SAMPLE_TEXTURE2D_LOD(_ImpactLutCoreMask, sampler_LinearClamp, float2(saturate(widenedU), 0.5), 0).r;
    }
    else
    {
        lutRing = 1.0 - smoothstep(0.032, 0.044, abs(widenedU - 0.928));
    }

    // Crisp jagged high-contrast spike threshold on the LUT Core ring!
    float ringMask = smoothstep(0.24, 0.48, lutRing) * (1.0 - smoothstep(0.94, 1.0, u));

    // Beat 1 solid spiky white burst core (f_0033 solid -> f_0034 hollows smoothly at center!)
    float beat1CoreMask = 0.0;
    if (isBeat1 > 0.5)
    {
        float coreOutR = lerp(0.145, 0.185, u / 0.215) + spikeWave * (0.095 + ringSpikes * 0.55);
        float coreInR  = smoothstep(0.10, 0.21, u) * 0.072;
        float inCore   = 1.0 - smoothstep(coreOutR - 0.006, coreOutR + 0.006, rad);
        float holeOut  = smoothstep(coreInR - 0.004, coreInR + 0.008, rad + (spikeWave - 0.5) * 0.035);
        beat1CoreMask = inCore * holeOut;
        // Dark pitted hollow center in f_0034
        float darkCenter = (1.0 - holeOut) * smoothstep(0.08, 0.20, u);
        col = lerp(col, pitchBlack, darkCenter * 0.95);
    }

    float combinedRing = saturate(max(ringMask, beat1CoreMask));

    // Inside Beat 2's cleared white center (f_0035..f_0038): crisp radial black ink speed-needles + dark contact core!
    if (isBeat2 > 0.5)
    {
        float ringCenterR = (panCurve + 0.072) / max(0.35, effAmp);
        float insideRing = 1.0 - smoothstep(ringCenterR - 0.06, ringCenterR + 0.01, rad);
        float2 needleN = SiSampleNoiseLodXY(float2(ang01 * 5.2 + seed * 0.17, rad * 0.012 - u * 0.35));
        float needleMask = smoothstep(0.68, 0.78, needleN.x) * insideRing * smoothstep(0.015, 0.06, rad);
        float centerPit  = exp(-rad * 22.0) * (1.0 - smoothstep(0.55, 0.65, u) * 0.35);
        col = lerp(col, pitchBlack, saturate(needleMask * 0.88 + centerPit * 0.92));
    }

    // Apply the expanding spiky LUT Core ring with exact video polarity:
    //   Beat 1 (f_0033..34) -> PURE WHITE spiky burst core
    //   Beat 2 (f_0035..38) -> PURE BLACK spiky expanding ring
    //   Beat 3 (f_0039)     -> GIANT PURE WHITE spiky ring
    //   Beat 4 (f_0040)     -> Dark spiky ring exiting viewport corners
    float ringIsWhite = saturate(isBeat1 + isBeat3);
    float3 ringCol = lerp(pitchBlack, starkWhite, ringIsWhite);
    // Whisper-thin cyan edge glint along the giant Beat 3 white ring outer spikes (visible in f_0039!)
    float ringEdgeBand = smoothstep(0.10, 0.28, lutRing) * (1.0 - smoothstep(0.32, 0.50, lutRing));
    col = lerp(col, float3(0.45, 0.92, 1.0), ringEdgeBand * isBeat3 * chromaSplit * 0.55);
    col = lerp(col, ringCol, combinedRing);

    // -------------------------------------------------------------------------
    // 5. Beat 1 Black Contact Crack Tendrils + Crimson-Magenta Zap Lightning (f_0033..f_0036)
    // -------------------------------------------------------------------------
    if (zapInt > 0.005)
    {
        // Jet-black crack tendrils radiating across Beat 1's pure-white spiky core (f_0033..f_0034)
        float blackTendrils = SiEvaluateVefectsBlackTendrils(delta, dir, perp, rad, u, seed);
        col = lerp(col, pitchBlack, blackTendrils * 0.96 * saturate(zapInt));

        // Dramatic steep vertical-open crimson-magenta Zap bolt (f_0033..f_0034 bold -> f_0035..36 eroding pink shards)
        float tiltX = (SiHash21(float2(seed, 13.3)) - 0.5) * 0.28 + clamp(_ImpactProcSpatial.z, -1.0, 1.0) * 0.14;
        float2 zapAxis = normalize(float2(tiltX, 1.0));
        float2 zapPerp = float2(-zapAxis.y, zapAxis.x);

        float3 zap = SiEvaluateVefectsCrimsonZap(delta, zapAxis, zapPerp, rad, u, seed, zapInt);
        // Base pink-crimson flare halo at contact epicenter
        col = lerp(col, zapColor, zap.z * (isBeat1 * 0.72 + isBeat2 * 0.35));
        // Vivid crimson bolt + blazing hot white-pink inner filament
        float3 zapFinal = lerp(zapColor, lerp(zapColor, starkWhite, 0.78), zap.y);
        col = lerp(col, zapFinal, zap.x);
    }

    // -------------------------------------------------------------------------
    // 6. Glossy Translucent Contact Shockwave Dome Crescent (f_0037..f_0040)
    //    Emerges inside the cleared center right as Beat 2 opens into Beat 3 & 4,
    //    handing off seamlessly into our 3D expanding CircularRadialWave!
    // -------------------------------------------------------------------------
    if (domeGlowInt > 0.005 && u > 0.44)
    {
        float domeT = saturate((u - 0.44) / 0.56);
        float invD = 1.0 - domeT;
        float domeEase = 1.0 - invD * invD;
        float domeR = lerp(0.065, 0.225 * lerp(0.90, 1.18, saturate(intensity - 0.5)), domeEase);

        // Dome arches slightly upward/forward from contactUV like the 3D hemisphere in f_0038..f_0040
        float2 domeCenter = delta - float2(0.0, 0.015);
        float dRad = length(domeCenter);
        float upperArc = smoothstep(-0.25, 0.55, domeCenter.y / max(0.03, dRad));

        float rimBand = 1.0 - smoothstep(0.004, lerp(0.022, 0.036, domeEase), abs(dRad - domeR));
        float innerSheen = smoothstep(domeR * 0.58, domeR, dRad) * (1.0 - smoothstep(domeR, domeR + 0.012, dRad));
        float domeEnv = smoothstep(0.0, 0.22, domeT) * (1.0 - smoothstep(0.75, 1.0, domeT)) * saturate(domeGlowInt);

        // Subtle warm-gold / cyan prismatic Fresnel edge just like M_VFX_Shockwave_01 in f_0040!
        float3 prismTint = lerp(float3(1.0, 0.86, 0.68), float3(0.76, 0.94, 1.0), smoothstep(-0.5, 0.6, domeCenter.x / max(0.04, dRad)));
        float3 domeCol = lerp(prismTint, starkWhite, 0.72);
        float domeAlpha = saturate((rimBand * (0.45 + upperArc * 0.65) + innerSheen * upperArc * 0.35) * domeEnv);
        col = lerp(col, domeCol, domeAlpha * lerp(0.42, 0.90, saturate(isBeat3 + isBeat4)));
    }

    return col;
}

// =============================================================================
// PASS 0: 5-BEAT ANIME DIRECTIONAL IMPACT (STAGES 1..5 PRESERVED INTACT)
// =============================================================================
#else

float3 ScreenImpactEvaluateAnimeImpact(float2 uv, float3 identityRgb)
{
    int stage = (int)round(_ImpactAnimeParams.x);
    float stepNorm = saturate(_ImpactAnimeParams.y);
    float sphereR = max(0.04, _ImpactAnimeParams.z);
    float spikeAmp = max(0.0, _ImpactAnimeParams.w);

    float3 inkCol = _ImpactAnimeInk.rgb;
    float3 paperCol = _ImpactAnimePaper.rgb;
    float3 accentCol = _ImpactAnimeAccent.rgb;
    float3 rimColA = _ImpactAnimeRimA.rgb;
    float3 rimColB = _ImpactAnimeRimB.rgb;

    float aspect = max(0.01, _ImpactCenter.z);
    float2 epicenter = _ImpactCenter.xy;
    float2 delta = (uv - epicenter) * float2(aspect, 1.0);
    float2 dir = _ImpactAnimeDir.xy;
    float dirLen = length(dir);
    dir = dirLen > 1e-4 ? (dir / dirLen) : float2(-1.0, 0.0);
    float2 perp = float2(-dir.y, dir.x);

    float fwd = dot(delta, dir);
    float side = dot(delta, perp);
    float rad = length(delta);
    float ang = atan2(side, fwd);

    if (stage == 4)
    {
        return paperCol;
    }

    if (stage == 5)
    {
        float decay = 1.0 - stepNorm;
        float blurAmt = max(0.0, _ImpactAnimeDir.z) * (decay * decay);
        float3 col = identityRgb;

        if (blurAmt > 0.0002)
        {
            float2 dirUV = float2(dir.x / aspect, dir.y);
            float2 radialHint = (uv - epicenter) * 0.18;
            float2 blurVec = (dirUV * 1.25 + radialHint) * blurAmt;
            col = SiSampleDirectionalMotionBlur(uv, blurVec, 0.72, stepNorm * 17.3, 0.20 * decay);
        }

        float coreBloom = exp(-rad * 3.1) * (decay * decay * decay) * 0.62;
        float crispRing = (1.0 - smoothstep(0.0, 0.032, abs(rad - lerp(0.14, 0.56, stepNorm)))) * (decay * decay) * 0.65;
        col = lerp(col, paperCol, saturate(coreBloom + crispRing));
        return col;
    }

    if (stage == 1)
    {
        float sub = step(0.48, stepNorm);
        float3 col = identityRgb;

        float warmSpill = exp(-rad * 2.4) * lerp(0.14, 0.34, sub);
        col = lerp(col, lerp(accentCol, rimColB, 0.45), warmSpill);

        float backDist = max(0.0, -fwd + 0.02);
        float inRear = 1.0 - smoothstep(-0.02, 0.04, fwd);
        float coneHalfW = 0.028 + backDist * 0.24;
        float absSide = abs(side);
        float coneOuter = (1.0 - smoothstep(coneHalfW - 0.008, coneHalfW + 0.006, absSide)) * inRear;
        float coneInner = (1.0 - smoothstep(coneHalfW * 0.46 - 0.008, coneHalfW * 0.46 + 0.008, absSide)) * inRear;

        float lightningNoise = SiValueNoise(float2(backDist * 24.0, side * 32.0 + sub * 5.7));
        float bolt = smoothstep(0.68, 0.88, lightningNoise);
        float3 coneCoreCol = lerp(lerp(rimColA, rimColB, sub), paperCol, bolt * 0.72);
        col = lerp(col, accentCol, coneOuter * 0.96);
        col = lerp(col, coneCoreCol, coneInner * 0.94);

        float coronaTeeth = SiAnimeAngularSpikes(ang, 4.2, 1.3 + sub * 2.1) * 0.036;
        float discR = sphereR * lerp(0.92, 1.12, sub);
        float coronaMask = 1.0 - smoothstep(discR * 1.14 + coronaTeeth - 0.006, discR * 1.14 + coronaTeeth + 0.006, rad);
        float coreMask = 1.0 - smoothstep(discR - 0.008, discR + 0.006, rad);
        col = lerp(col, accentCol, coronaMask * 0.96);
        col = lerp(col, paperCol, coreMask);

        if (sub > 0.5)
        {
            float hBeam = exp(-abs(delta.y) * 82.0) * exp(-abs(delta.x) * 1.85);
            float vBeam = exp(-abs(delta.x) * 82.0) * exp(-abs(delta.y) * 2.60);
            float flareHalo = saturate((exp(-abs(delta.y) * 24.0) * exp(-abs(delta.x) * 1.55)
                                      + exp(-abs(delta.x) * 26.0) * exp(-abs(delta.y) * 2.1)) * 0.65);
            col = lerp(col, rimColB, flareHalo * 0.55);
            col = lerp(col, paperCol, saturate((hBeam + vBeam) * 1.15));
        }

        return col;
    }

    if (stage == 2)
    {
        float sub = step(0.50, stepNorm);
        float3 rimCol = lerp(rimColA, rimColB, sub);

        float yellowCurve = -0.05 - side * side * 0.42;
        float yellowJitter = SiAnimeJagged1D(side * 6.5 + 1.2) * 0.012;
        float yEdge = yellowCurve + yellowJitter;
        float isYellow = 1.0 - smoothstep(yEdge - 0.003, yEdge + 0.003, fwd);

        float3 col = lerp(paperCol, accentCol, isYellow);

        float blackCurve = 0.25 - side * side * 0.26 + side * 0.09;
        float inkJagged = SiAnimeJagged1D(side * 15.0 + 3.4) * (0.048 * max(0.25, spikeAmp));
        float fangT = (side + 0.16) * 11.5;
        float fangProfile = exp(-(fangT * fangT)) * 0.19 * saturate(spikeAmp);
        float blackEdge = blackCurve + inkJagged + fangProfile;
        float isBlack = smoothstep(blackEdge - 0.003, blackEdge + 0.003, fwd);
        col = lerp(col, inkCol, isBlack);

        float tendrilCenterFwd = 0.13 + sin(side * 8.5 + 0.7) * 0.025 + SiAnimeJagged1D(side * 10.0) * 0.018;
        float tendrilDist = abs(fwd - tendrilCenterFwd);
        float tendrilSpan = 1.0 - smoothstep(0.22, 0.46, abs(side + 0.10));
        float tendrilThick = (0.009 + SiValueNoise(float2(side * 18.0, 2.3)) * 0.014) * tendrilSpan;
        float tendrilMask = (1.0 - smoothstep(tendrilThick - 0.003, tendrilThick + 0.003, tendrilDist))
                          * (1.0 - isBlack) * (1.0 - isYellow);
        float tendrilCore = (1.0 - smoothstep(tendrilThick * 0.38, tendrilThick * 0.55, tendrilDist)) * tendrilMask;
        float3 tendrilCol = lerp(rimCol, paperCol, tendrilCore * (1.0 - sub) * 0.72);
        col = lerp(col, tendrilCol, tendrilMask);

        float2 sphereDelta = delta - dir * (-0.015);
        float sRad = length(sphereDelta);
        float sAng = atan2(dot(sphereDelta, perp), dot(sphereDelta, dir));
        float rimFlame = SiAnimeAngularSpikes(sAng, 3.8, 2.7) * 0.055;
        float finDA = sAng - 1.35;
        float finDB = abs(sAng) - 2.95;
        float finA = exp(-(finDA * finDA) * 14.0) * 0.095;
        float finB = exp(-(finDB * finDB) * 12.0) * 0.075;
        float outerRimR = sphereR + 0.036 + rimFlame + finA + finB;

        float inRim = 1.0 - smoothstep(outerRimR - 0.004, outerRimR + 0.004, sRad);
        float inCore = 1.0 - smoothstep(sphereR - 0.004, sphereR + 0.004, sRad);
        float rimCrack = SiValueNoise(float2(sAng * 9.0, sRad * 32.0 + sub * 4.0));
        float3 sphereRimCol = lerp(rimCol, paperCol, smoothstep(0.62, 0.85, rimCrack) * (1.0 - sub) * 0.70);

        col = lerp(col, sphereRimCol, inRim);
        col = lerp(col, paperCol, inCore);

        float bgIsDark = isBlack * (1.0 - inCore) * (1.0 - inRim);
        col = SiCompositeAnimeSubject(col, uv, inkCol, paperCol, bgIsDark);
        return col;
    }

    if (stage == 3)
    {
        float sub = step(0.50, stepNorm);
        float3 rimCol = lerp(rimColA, rimColB, sub);

        float3 col = paperCol;

        float rearSpikes = SiAnimeAngularSpikes(ang, 5.2, 4.1) * 0.14 * max(0.3, spikeAmp);
        float yellowR = sphereR * 0.86 + rearSpikes;
        float inRearYellow = smoothstep(yellowR - 0.004, yellowR + 0.004, rad)
                           * (1.0 - smoothstep(-0.34, -0.12, fwd));
        col = lerp(col, accentCol, inRearYellow);

        float spikeFine = SiAnimeAngularSpikes(ang, 8.5, 1.7);
        float spikeCoarse = SiAnimeAngularSpikes(ang, 3.6, 6.4);
        float radialTeeth = (spikeCoarse * 0.65 + spikeFine * 0.35) * (0.28 * max(0.35, spikeAmp));
        float blackBoundary = sphereR * 0.78 - radialTeeth;
        float forwardCone = smoothstep(0.06, 0.28, fwd);
        float isBlackVoid = smoothstep(blackBoundary - 0.004, blackBoundary + 0.004, fwd + rad * 0.22) * forwardCone;
        float farBlack = smoothstep(sphereR * 0.96 - radialTeeth * 0.7, sphereR * 0.96 - radialTeeth * 0.7 + 0.005, fwd);
        float isBlack = saturate(max(isBlackVoid, farBlack));
        col = lerp(col, inkCol, isBlack);

        float debrisBand = smoothstep(sphereR * 0.56, sphereR * 0.68, rad)
                         * (1.0 - smoothstep(sphereR * 0.86, sphereR * 1.00, rad))
                         * smoothstep(-0.02, 0.20, fwd);
        float blotchA = SiValueNoise(float2(ang * 13.0 + 1.9, rad * 19.0));
        float blotchB = SiValueNoise(float2(ang * 27.0 - 4.2, rad * 34.0));
        float debrisMask = step(0.76, blotchA * 0.62 + blotchB * 0.38) * step(0.25, debrisBand);
        col = lerp(col, inkCol, debrisMask);

        float arcRadius = sphereR * 0.69;
        float arcHalfW = lerp(0.020, 0.015, sub);
        float arcDist = abs(rad - arcRadius);
        float arcFrontMask = smoothstep(-0.18, 0.14, fwd);
        float arcCore = (1.0 - smoothstep(arcHalfW - 0.003, arcHalfW + 0.004, arcDist)) * arcFrontMask;
        float arcGlow = exp(-arcDist * 42.0) * arcFrontMask * 0.48;
        float arcSpark = smoothstep(0.66, 0.86, SiValueNoise(float2(ang * 18.0, rad * 50.0 + sub * 7.0)));
        float3 arcColor = lerp(rimCol, paperCol, arcSpark * (1.0 - sub) * 0.75);

        col = lerp(col, rimCol, arcGlow);
        col = lerp(col, arcColor, arcCore);

        float bgIsDark = max(isBlack, debrisMask);
        col = SiCompositeAnimeSubject(col, uv, inkCol, paperCol, bgIsDark);
        return col;
    }

    return identityRgb;
}

#endif

#endif
