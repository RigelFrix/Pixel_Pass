using System;
using UnityEngine;

/// <summary>
/// How LUT Core samples the End LUT.
/// VefectsRadius = Advanced shader exact (radius + Pan) — expanding ring/burst.
/// RadialLines = experimental angle spokes (makes a star with Amplitude=5; not the reference).
/// </summary>
public enum ScreenImpactLutCoreMode
{
    VefectsRadius = 0,
    RadialLines = 1
}

/// <summary>
/// One sequential impact step. Screen Color paints the full frame; optional Vefects
/// grade (+ optional warp) + LUT Core run with that blend.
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

    [Tooltip("Vefects grade (Boost/Contrast/Desaturate) + Screen Color polarity. Warp is separate (Intensity > 0).")]
    public bool screenDistort;

    [Range(0f, 8f)]
    [Tooltip("Warp Intensity — your radial noise distortion. Independent of LUT Core.")]
    public float distortIntensity;

    [Range(0f, 4f)]
    [Tooltip("Warp Size — warp noise only. LUT Core has its own Size.")]
    public float distortSize;

    [Range(0.25f, 8f)]
    [Tooltip("Warp reach from epicenter. ~1 = center; ~4+ = whole screen.")]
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

    [Tooltip("LUT Core overlay. Off = only your grade/warp.")]
    public bool lutCore;

    [Tooltip("VefectsRadius = Advanced exact (ring/wave). RadialLines = straight spokes from center.")]
    public ScreenImpactLutCoreMode lutCoreMode;

    [Range(0f, 1f)]
    [Tooltip("How strongly LUT Core composites.")]
    public float lutCoreAmount;

    [Range(0.5f, 30f)]
    [Tooltip("VefectsRadius: radius→U scale (Advanced=5). RadialLines: spoke count wraps.")]
    public float lutCoreAmplitude;

    [Range(0f, 0.5f)]
    [Tooltip("Noise wobble on mask U (Advanced=0.05).")]
    public float lutCoreDistortAmount;

    [Range(0.05f, 4f)]
    [Tooltip("LUT Core noise X (Custom2 Size peak = 1). Not shared with warp Size.")]
    public float lutCoreSize;

    [Tooltip("VefectsRadius: Custom2 Pan ease-in. RadialLines: how far spokes reach (0→1).")]
    public AnimationCurve lutCorePanCurve;

    [Tooltip("Normalized step time 0→1 → LUT Core Size mul (Vefects 1→0.3→1).")]
    public AnimationCurve lutCoreSizeCurve;

    public float EffectiveTintStrength => Mathf.Clamp01(strength);

    public static AnimationCurve DefaultFadeInCurve => AnimationCurve.Linear(0f, 0f, 1f, 1f);

    public static AnimationCurve DefaultFadeOutCurve => AnimationCurve.Linear(0f, 1f, 1f, 0f);

    public static AnimationCurve DefaultLutCorePanCurve
    {
        get
        {
            var k0 = new Keyframe(0f, 0f, 0f, 0f);
            var k1 = new Keyframe(1f, 1f, 4.722329f, 4.722329f)
            {
                weightedMode = WeightedMode.In,
                inWeight = 0.20833337f,
                outWeight = 0f
            };
            return new AnimationCurve(k0, k1);
        }
    }

    public static AnimationCurve DefaultLutCoreSizeCurve
    {
        get
        {
            var curve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.2f, 0.3f),
                new Keyframe(0.6f, 1f),
                new Keyframe(1f, 1f));
            for (int i = 0; i < curve.length; i++)
                curve.SmoothTangents(i, 0f);
            return curve;
        }
    }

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

    public float EvaluateLutCorePan(float normalizedTime)
    {
        AnimationCurve curve = lutCorePanCurve ?? DefaultLutCorePanCurve;
        return curve.Evaluate(Mathf.Clamp01(normalizedTime));
    }

    public float EvaluateLutCoreSize(float normalizedTime)
    {
        float baseSize = lutCoreSize > 0f ? lutCoreSize : 1f;
        AnimationCurve curve = lutCoreSizeCurve ?? DefaultLutCoreSizeCurve;
        return Mathf.Max(0.05f, baseSize * curve.Evaluate(Mathf.Clamp01(normalizedTime)));
    }

    public static ScreenImpactTintFlash DefaultWhite => CreateDefault(Color.white, false, false);

    public static ScreenImpactTintFlash DefaultBlack => CreateDefault(Color.black, false, false);

    public static ScreenImpactTintFlash DefaultVefectsPeak => CreateDefault(Color.white, true, true);

    private static ScreenImpactTintFlash CreateDefault(Color tint, bool grade, bool lutCore)
    {
        return new ScreenImpactTintFlash
        {
            tint = tint,
            duration = grade ? 0.08f : 0.05f,
            strength = 1f,
            fadeIn = false,
            fadeOut = false,
            fadeInCurve = DefaultFadeInCurve,
            fadeOutCurve = DefaultFadeOutCurve,
            screenDistort = grade,
            distortIntensity = 4f,
            distortSize = 0.15f,
            distortRadius = 4f,
            distortAmount = 0.01f,
            distortBoost = 2f,
            distortContrast = 10f,
            distortDesaturate = 1f,
            lutCore = lutCore,
            lutCoreMode = ScreenImpactLutCoreMode.VefectsRadius,
            lutCoreAmount = 1f,
            lutCoreAmplitude = 5f,
            lutCoreDistortAmount = 0.05f,
            lutCoreSize = 1f,
            lutCorePanCurve = DefaultLutCorePanCurve,
            lutCoreSizeCurve = DefaultLutCoreSizeCurve
        };
    }
}
