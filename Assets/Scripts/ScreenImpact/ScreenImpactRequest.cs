using System;
using UnityEngine;

/// <summary>
/// Runtime impact request built from a <see cref="ScreenImpactPreset"/>.
/// </summary>
[Serializable]
public struct ScreenImpactRequest
{
    [Min(0)]
    public int Priority;

    public ScreenImpactTintFlash[] Flashes;

    [Tooltip("World point used for distort epicenter.")]
    public Transform ImpactCenter;

    [Tooltip("Local-space offset from ImpactCenter (e.g. raise Y from feet to chest).")]
    public Vector3 ImpactCenterLocalOffset;

    public float TotalDuration
    {
        get
        {
            if (Flashes == null || Flashes.Length == 0)
                return 0.01f;

            float sum = 0f;
            for (int i = 0; i < Flashes.Length; i++)
                sum += Mathf.Max(0.01f, Flashes[i].duration);

            return Mathf.Max(0.01f, sum);
        }
    }

    public static ScreenImpactRequest Default => new ScreenImpactRequest
    {
        Priority = 0,
        Flashes = new[]
        {
            ScreenImpactTintFlash.DefaultBlack,
            ScreenImpactTintFlash.DefaultVefectsPeak,
            ScreenImpactTintFlash.DefaultBlack
        },
        ImpactCenter = null,
        ImpactCenterLocalOffset = Vector3.zero
    };
}
