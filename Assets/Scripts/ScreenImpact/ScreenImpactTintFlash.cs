using System;
using UnityEngine;

/// <summary>
/// One sequential impact step. Screen Color paints the full frame; optional Vefects
/// radial distort + fullscreen grade run underneath that blend.
/// </summary>
[Serializable]
public struct ScreenImpactTintFlash
{
    [Tooltip("With Distort: paper (bright) of the smart grade — white → black objects on white. Without: solid fill.")]
    public Color tint;

    [Min(0.01f)]
    [Tooltip("How long this step stays active before the next one.")]
    public float duration;

    [Range(0f, 1f)]
    [Tooltip("With Distort: ink/paper remap amount. Without: solid fill amount (1 = solid Screen Color).")]
    public float strength;

    [Tooltip("Ramp this step in over its duration using Fade In Curve.")]
    public bool fadeIn;

    [Tooltip("Ramp this step out over its duration using Fade Out Curve.")]
    public bool fadeOut;

    [Tooltip("Normalized time 0→1 → envelope weight while Fade In is on. Default 0→1.")]
    public AnimationCurve fadeInCurve;

    [Tooltip("Normalized time 0→1 → envelope weight while Fade Out is on. Default 1→0.")]
    public AnimationCurve fadeOutCurve;

    [Tooltip("Vefects Impact Frame: polar-noise warp + Boost/Contrast/Desaturate grade; Screen Color sets polarity.")]
    public bool screenDistort;

    [Range(0f, 8f)]
    [Tooltip("Custom1 Intensity — radial warp strength (Vefects peak ~4 at t=0.06).")]
    public float distortIntensity;

    [Range(0f, 4f)]
    [Tooltip("Custom2 Size — noise scale and warp strength. Lower = softer (try ~0.1–0.3).")]
    public float distortSize;

    [Range(0.25f, 8f)]
    [Tooltip("How far the warp reaches from the epicenter. ~1 = center only; ~4+ = whole screen.")]
    public float distortRadius;

    [Range(0f, 0.2f)]
    [Tooltip("Material Radial Distortion Amount (Vefects Advanced = 0.01).")]
    public float distortAmount;

    [Range(0f, 4f)]
    [Tooltip("Custom2 Boost multiplier (Vefects peak ~2; material Boost 10 → ×20).")]
    public float distortBoost;

    [Range(0f, 20f)]
    [Tooltip("Custom1 Contrast — also crushes texture midtones for solid smart recolor.")]
    public float distortContrast;

    [Range(0f, 1f)]
    [Tooltip("Custom1 Desaturate (Vefects peak = 1).")]
    public float distortDesaturate;

    public float EffectiveTintStrength => Mathf.Clamp01(strength);

    public static AnimationCurve DefaultFadeInCurve => AnimationCurve.Linear(0f, 0f, 1f, 1f);

    public static AnimationCurve DefaultFadeOutCurve => AnimationCurve.Linear(0f, 1f, 1f, 0f);

    public float EvaluateEnvelope(float normalizedTime)
    {
        float u = Mathf.Clamp01(normalizedTime);
        float envelope = 1f;

        if (fadeIn)
        {
            AnimationCurve curve = fadeInCurve ?? DefaultFadeInCurve;
            envelope *= Mathf.Clamp01(curve.Evaluate(u));
        }

        if (fadeOut)
        {
            AnimationCurve curve = fadeOutCurve ?? DefaultFadeOutCurve;
            envelope *= Mathf.Clamp01(curve.Evaluate(u));
        }

        return Mathf.Clamp01(envelope);
    }

    public float EvaluateTintStrength(float normalizedTime) =>
        EffectiveTintStrength * EvaluateEnvelope(normalizedTime);

    public static ScreenImpactTintFlash DefaultWhite => new ScreenImpactTintFlash
    {
        tint = Color.white,
        duration = 0.05f,
        strength = 1f,
        fadeIn = false,
        fadeOut = false,
        fadeInCurve = DefaultFadeInCurve,
        fadeOutCurve = DefaultFadeOutCurve,
        screenDistort = false,
        distortIntensity = 4f,
        distortSize = 0.15f,
        distortRadius = 4f,
        distortAmount = 0.01f,
        distortBoost = 2f,
        distortContrast = 10f,
        distortDesaturate = 1f
    };

    public static ScreenImpactTintFlash DefaultBlack => new ScreenImpactTintFlash
    {
        tint = Color.black,
        duration = 0.05f,
        strength = 1f,
        fadeIn = false,
        fadeOut = false,
        fadeInCurve = DefaultFadeInCurve,
        fadeOutCurve = DefaultFadeOutCurve,
        screenDistort = false,
        distortIntensity = 4f,
        distortSize = 0.15f,
        distortRadius = 4f,
        distortAmount = 0.01f,
        distortBoost = 2f,
        distortContrast = 10f,
        distortDesaturate = 1f
    };

    public static ScreenImpactTintFlash DefaultVefectsPeak => new ScreenImpactTintFlash
    {
        tint = Color.white,
        duration = 0.08f,
        strength = 1f,
        fadeIn = false,
        fadeOut = false,
        fadeInCurve = DefaultFadeInCurve,
        fadeOutCurve = DefaultFadeOutCurve,
        screenDistort = true,
        distortIntensity = 4f,
        distortSize = 0.15f,
        distortRadius = 4f,
        distortAmount = 0.01f,
        distortBoost = 2f,
        distortContrast = 10f,
        distortDesaturate = 1f
    };
}
