using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ScreenImpactPreset", menuName = "Screen Impact/Impact Preset", order = 0)]
public sealed class ScreenImpactPreset : ScriptableObject
{
    [Min(0)]
    [SerializeField] private int priority = 10;

    [Tooltip("Sequential impact steps. Middle step mirrors Vefects Impact Frame at t≈0.06s.")]
    [SerializeField] private List<ScreenImpactTintFlash> flashes = new List<ScreenImpactTintFlash>
    {
        ScreenImpactTintFlash.DefaultBlack,
        ScreenImpactTintFlash.DefaultVefectsPeak,
        ScreenImpactTintFlash.DefaultBlack
    };

    public int Priority => priority;
    public IReadOnlyList<ScreenImpactTintFlash> Flashes => flashes;

    public float TotalDuration
    {
        get
        {
            if (flashes == null || flashes.Count == 0)
                return 0.01f;

            float sum = 0f;
            for (int i = 0; i < flashes.Count; i++)
                sum += Mathf.Max(0.01f, flashes[i].duration);

            return Mathf.Max(0.01f, sum);
        }
    }

    public ScreenImpactRequest CreateRequest(
        Transform impactCenter = null,
        Vector3 impactCenterLocalOffset = default)
    {
        ScreenImpactTintFlash[] copy = flashes != null && flashes.Count > 0
            ? flashes.ToArray()
            : new[] { ScreenImpactTintFlash.DefaultVefectsPeak };

        return new ScreenImpactRequest
        {
            Priority = priority,
            Flashes = copy,
            ImpactCenter = impactCenter,
            ImpactCenterLocalOffset = impactCenterLocalOffset
        };
    }

#if UNITY_EDITOR
    private static bool IsEmpty(AnimationCurve curve) => curve == null || curve.length == 0;

    private void OnValidate()
    {
        if (flashes == null)
            flashes = new List<ScreenImpactTintFlash>();

        for (int i = 0; i < flashes.Count; i++)
        {
            ScreenImpactTintFlash flash = flashes[i];
            flash.duration = Mathf.Max(0.01f, flash.duration);
            flash.strength = Mathf.Clamp01(flash.strength);
            if (flash.fadeInCurve == null || flash.fadeInCurve.length == 0)
                flash.fadeInCurve = ScreenImpactTintFlash.DefaultFadeInCurve;
            if (flash.fadeOutCurve == null || flash.fadeOutCurve.length == 0)
                flash.fadeOutCurve = ScreenImpactTintFlash.DefaultFadeOutCurve;
            flash.distortIntensity = Mathf.Clamp(flash.distortIntensity, 0f, 8f);
            flash.distortSize = Mathf.Clamp(flash.distortSize, 0f, 4f);
            if (flash.distortRadius <= 0f)
                flash.distortRadius = 4f;
            flash.distortRadius = Mathf.Clamp(flash.distortRadius, 0.25f, 8f);
            flash.distortAmount = Mathf.Clamp(flash.distortAmount, 0f, 0.2f);
            flash.distortBoost = Mathf.Clamp(flash.distortBoost, 0f, 4f);
            flash.distortContrast = Mathf.Clamp(flash.distortContrast, 0f, 20f);
            flash.distortDesaturate = Mathf.Clamp01(flash.distortDesaturate);

            // Steps authored before the Vefects curves existed come back with empty curves.
            // Fill graded steps with the reference shape so they animate like the Port.
            if (flash.screenDistort)
            {
                if (IsEmpty(flash.distortIntensityCurve))
                    flash.distortIntensityCurve = ScreenImpactTintFlash.DefaultDistortIntensityCurve;
                if (IsEmpty(flash.distortContrastCurve))
                    flash.distortContrastCurve = ScreenImpactTintFlash.DefaultDistortContrastCurve;
                if (IsEmpty(flash.distortBoostCurve))
                    flash.distortBoostCurve = ScreenImpactTintFlash.DefaultDistortBoostCurve;
                if (IsEmpty(flash.distortDesaturateCurve))
                    flash.distortDesaturateCurve = ScreenImpactTintFlash.DefaultDistortDesaturateCurve;
                if (IsEmpty(flash.distortSizeCurve))
                    flash.distortSizeCurve = ScreenImpactTintFlash.DefaultDistortSizeCurve;

                // polarityCurve is left alone on purpose: empty = never flip, which is the
                // no-Invert behaviour. Opt in per step, or use the Vefects Frame preset.
            }

            if (flash.silhouetteThreshold <= 0f)
                flash.silhouetteThreshold = 0.5f;
            flash.silhouetteThreshold = Mathf.Clamp(flash.silhouetteThreshold, 0.01f, 0.99f);
            flash.silhouetteEdge = Mathf.Clamp(flash.silhouetteEdge, 0f, 8f);
            flashes[i] = flash;
        }
    }
#endif
}
