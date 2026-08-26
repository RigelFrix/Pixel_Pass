using UnityEngine;

/// <summary>
/// Per-frame state for the ground-up Vefects Advanced Impact Frame URP port.
/// CenterUV and EffectTime are frozen/driven from Play elapsed so moving the
/// character mid-flash does not scramble distortion.
/// </summary>
public static class VefectsImpactFramePortState
{
    public static bool IsActive { get; private set; }
    public static Vector2 CenterUV { get; private set; } = new Vector2(0.5f, 0.5f);
    public static float EffectTime { get; private set; }
    public static float Intensity { get; private set; }
    public static float Desaturate { get; private set; }
    public static float Contrast { get; private set; }
    public static float Invert { get; private set; }
    public static float Boost { get; private set; }
    public static float Size { get; private set; } = 1f;
    public static float LutCorePan { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Clear();
    }

    public static void Publish(
        Vector2 centerUV,
        float effectTime,
        float intensity,
        float desaturate,
        float contrast,
        float invert,
        float boost,
        float size,
        float lutCorePan)
    {
        CenterUV = new Vector2(Mathf.Clamp01(centerUV.x), Mathf.Clamp01(centerUV.y));
        EffectTime = Mathf.Max(0f, effectTime);
        Intensity = Mathf.Max(0f, intensity);
        Desaturate = Mathf.Clamp01(desaturate);
        Contrast = Mathf.Max(0f, contrast);
        Invert = Mathf.Clamp01(invert);
        Boost = Mathf.Max(0f, boost);
        Size = Mathf.Max(0.001f, size);
        LutCorePan = lutCorePan;
        IsActive = true;
    }

    public static void Clear()
    {
        IsActive = false;
        CenterUV = new Vector2(0.5f, 0.5f);
        EffectTime = 0f;
        Intensity = 0f;
        Desaturate = 0f;
        Contrast = 0f;
        Invert = 0f;
        Boost = 0f;
        Size = 1f;
        LutCorePan = 0f;
    }
}
