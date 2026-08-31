using UnityEngine;

/// <summary>
/// Per-frame values for the impact filter (sibling to PixelPass).
/// Grade and warp are independent: warp Intensity 0 kills Effect 1 circle without killing grade.
/// ImpactCenterUV + EffectTime are frozen/driven from Play elapsed for stable retriggers.
/// </summary>
public static class ScreenImpactFrameState
{
    public static bool IsActive { get; private set; }
    public static Color Tint { get; private set; } = Color.white;
    public static float FlashAmount { get; private set; }
    public static Vector2 ImpactCenterUV { get; private set; } = new Vector2(0.5f, 0.5f);
    public static float EffectTime { get; private set; }

    public static bool ScreenGrade { get; private set; }
    public static bool ScreenWarp { get; private set; }
    public static float DistortIntensity { get; private set; }
    public static float DistortSize { get; private set; } = 0.15f;
    public static float DistortRadius { get; private set; } = 4f;
    public static float DistortAmount { get; private set; } = 0.01f;
    public static float DistortBoost { get; private set; } = 2f;
    public static float DistortContrast { get; private set; } = 10f;
    public static float DistortDesaturate { get; private set; } = 1f;

    public static bool SilhouetteFloor { get; private set; }
    public static ScreenImpactFloorMode SilhouetteMode { get; private set; } = ScreenImpactFloorMode.Silhouette;
    public static float SilhouetteThreshold { get; private set; } = 0.5f;
    public static float SilhouetteEdge { get; private set; } = 2f;

    public static bool LutCore { get; private set; }
    public static ScreenImpactLutCoreMode LutCoreMode { get; private set; } = ScreenImpactLutCoreMode.VefectsRadius;
    public static float LutCoreAmount { get; private set; } = 1f;
    public static float LutCoreAmplitude { get; private set; } = 5f;
    public static float LutCoreDistortAmount { get; private set; } = 0.05f;
    public static float LutCorePan { get; private set; }
    public static float LutCoreSize { get; private set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Clear();
    }

    public static void Publish(
        Color tint,
        float flashAmount,
        Vector2 impactCenterUV,
        float effectTime,
        bool screenGrade,
        bool screenWarp,
        float distortIntensity,
        float distortSize,
        float distortRadius,
        float distortAmount,
        float distortBoost,
        float distortContrast,
        float distortDesaturate,
        bool silhouetteFloor,
        ScreenImpactFloorMode silhouetteMode,
        float silhouetteThreshold,
        float silhouetteEdge,
        bool lutCore,
        ScreenImpactLutCoreMode lutCoreMode,
        float lutCoreAmount,
        float lutCoreAmplitude,
        float lutCoreDistortAmount,
        float lutCorePan,
        float lutCoreSize)
    {
        FlashAmount = Mathf.Clamp01(flashAmount);
        Tint = tint;
        ImpactCenterUV = new Vector2(
            Mathf.Clamp01(impactCenterUV.x),
            Mathf.Clamp01(impactCenterUV.y));
        EffectTime = Mathf.Max(0f, effectTime);

        ScreenGrade = screenGrade;
        ScreenWarp = screenWarp;
        DistortIntensity = Mathf.Clamp(distortIntensity, 0f, 8f);
        DistortSize = Mathf.Clamp(distortSize, 0f, 4f);
        DistortRadius = Mathf.Clamp(distortRadius, 0.25f, 8f);
        DistortAmount = Mathf.Clamp(distortAmount, 0f, 0.2f);
        DistortBoost = Mathf.Clamp(distortBoost, 0f, 4f);
        DistortContrast = Mathf.Clamp(distortContrast, 0f, 20f);
        DistortDesaturate = Mathf.Clamp01(distortDesaturate);

        SilhouetteFloor = silhouetteFloor;
        SilhouetteMode = silhouetteMode;
        SilhouetteThreshold = Mathf.Clamp(silhouetteThreshold, 0.01f, 0.99f);
        SilhouetteEdge = Mathf.Clamp(silhouetteEdge, 0f, 8f);

        LutCore = lutCore;
        LutCoreMode = lutCoreMode;
        LutCoreAmount = Mathf.Clamp01(lutCoreAmount);
        LutCoreAmplitude = Mathf.Clamp(lutCoreAmplitude, 0.5f, 30f);
        LutCoreDistortAmount = Mathf.Clamp(lutCoreDistortAmount, 0f, 0.5f);
        LutCorePan = lutCorePan;
        LutCoreSize = Mathf.Clamp(lutCoreSize, 0.05f, 4f);

        IsActive = FlashAmount > 0.001f || ScreenGrade || ScreenWarp || LutCore;
    }

    public static void Clear()
    {
        IsActive = false;
        Tint = Color.white;
        FlashAmount = 0f;
        ImpactCenterUV = new Vector2(0.5f, 0.5f);
        EffectTime = 0f;
        ScreenGrade = false;
        ScreenWarp = false;
        DistortIntensity = 0f;
        DistortSize = 0.15f;
        DistortRadius = 4f;
        DistortAmount = 0.01f;
        DistortBoost = 2f;
        DistortContrast = 10f;
        DistortDesaturate = 1f;
        SilhouetteFloor = false;
        SilhouetteMode = ScreenImpactFloorMode.Silhouette;
        SilhouetteThreshold = 0.5f;
        SilhouetteEdge = 2f;
        LutCore = false;
        LutCoreMode = ScreenImpactLutCoreMode.VefectsRadius;
        LutCoreAmount = 1f;
        LutCoreAmplitude = 5f;
        LutCoreDistortAmount = 0.05f;
        LutCorePan = 0f;
        LutCoreSize = 1f;
    }
}
