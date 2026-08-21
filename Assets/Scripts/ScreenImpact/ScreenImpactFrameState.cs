using UnityEngine;

/// <summary>
/// Per-frame values for the impact filter (sibling to PixelPass).
/// Optional solid tint + Vefects-style radial distort and fullscreen color grade.
/// </summary>
public static class ScreenImpactFrameState
{
    public static bool IsActive { get; private set; }
    public static Color Tint { get; private set; } = Color.white;
    public static float FlashAmount { get; private set; }
    public static Vector2 ImpactCenterUV { get; private set; } = new Vector2(0.5f, 0.5f);

    public static bool ScreenDistort { get; private set; }
    public static float DistortIntensity { get; private set; } = 4f;
    public static float DistortSize { get; private set; } = 0.15f;
    public static float DistortRadius { get; private set; } = 4f;
    public static float DistortAmount { get; private set; } = 0.01f;
    public static float DistortBoost { get; private set; } = 2f;
    public static float DistortContrast { get; private set; } = 10f;
    public static float DistortDesaturate { get; private set; } = 1f;

    public static void Publish(
        Color tint,
        float flashAmount,
        Vector2 impactCenterUV,
        bool screenDistort,
        float distortIntensity,
        float distortSize,
        float distortRadius,
        float distortAmount,
        float distortBoost,
        float distortContrast,
        float distortDesaturate)
    {
        FlashAmount = Mathf.Clamp01(flashAmount);
        Tint = tint;
        ImpactCenterUV = new Vector2(
            Mathf.Clamp01(impactCenterUV.x),
            Mathf.Clamp01(impactCenterUV.y));

        ScreenDistort = screenDistort;
        DistortIntensity = Mathf.Clamp(distortIntensity, 0f, 8f);
        DistortSize = Mathf.Clamp(distortSize, 0f, 4f);
        DistortRadius = Mathf.Clamp(distortRadius, 0.25f, 8f);
        DistortAmount = Mathf.Clamp(distortAmount, 0f, 0.2f);
        DistortBoost = Mathf.Clamp(distortBoost, 0f, 4f);
        DistortContrast = Mathf.Clamp(distortContrast, 0f, 20f);
        DistortDesaturate = Mathf.Clamp01(distortDesaturate);

        IsActive = FlashAmount > 0.001f || ScreenDistort;
    }

    public static void Clear()
    {
        IsActive = false;
        Tint = Color.white;
        FlashAmount = 0f;
        ImpactCenterUV = new Vector2(0.5f, 0.5f);
        ScreenDistort = false;
        DistortIntensity = 4f;
        DistortSize = 0.15f;
        DistortRadius = 4f;
        DistortAmount = 0.01f;
        DistortBoost = 2f;
        DistortContrast = 10f;
        DistortDesaturate = 1f;
    }
}
