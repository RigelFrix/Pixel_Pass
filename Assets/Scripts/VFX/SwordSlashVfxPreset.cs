using UnityEngine;

namespace EtherealStar.Vfx
{
    public enum SwordSlashStyleKind
    {
        EnemySteel = 0,
        PlayerAzure = 1,
        HeavyGold = 2,
        DeflectCounter = 3,
        PerilousCrimson = 4
    }

    /// <summary>
    /// Exact Master Timeline evaluator for Steps 1-6 of the Sword Slash VFX Specification.
    /// Shared by <see cref="SwordSlashVfx"/> and EditMode unit tests so every timestamp
    /// (a = 0.00, 0.10, 0.25, 0.50, 0.65, 0.75, 1.00) matches the spec formulas identically.
    /// </summary>
    public readonly struct SwordSlashTimelineSample
    {
        public readonly float NormalizedAge;
        public readonly float Offset;
        public readonly float Erosion;
        public readonly float EdgeFade;
        public readonly float OffsetWind;
        public readonly float ErosionWind;
        public readonly float WindAlpha;

        public SwordSlashTimelineSample(
            float normalizedAge,
            float offset,
            float erosion,
            float edgeFade,
            float offsetWind,
            float erosionWind,
            float windAlpha)
        {
            NormalizedAge = normalizedAge;
            Offset = offset;
            Erosion = erosion;
            EdgeFade = edgeFade;
            OffsetWind = offsetWind;
            ErosionWind = erosionWind;
            WindAlpha = windAlpha;
        }

        public static SwordSlashTimelineSample Evaluate(float normalizedAge, float windAlphaMax = 0.35f)
        {
            float a = Mathf.Clamp01(normalizedAge);

            // Step 2: linear UV.x offset 1 -> 0 during first half, then 0
            float offset = a < 0.5f ? 1.0f - (a / 0.5f) : 0.0f;

            // Step 3: erosion holds 0.30 during first half, then rises 0.30 -> 1.00
            float erosion = a < 0.5f ? 0.30f : Mathf.Lerp(0.30f, 1.00f, (a - 0.5f) / 0.5f);

            // Step 4: HDR leading-edge lifecycle fade
            float edgeFade = Smoothstep(0.00f, 0.08f, a) * (1.0f - Smoothstep(0.45f, 0.65f, a));

            // Step 5: independent wind lag, erosion curve [0.05 -> 0.55], and opacity envelope
            float aWind = Mathf.Clamp01((a - 0.05f) / 0.50f);
            float offsetWind = 1.0f - aWind;
            float erosionWind = Mathf.Lerp(0.05f, 0.55f, Smoothstep(0.15f, 1.00f, a));
            float windAlpha = Mathf.Clamp01(windAlphaMax)
                            * Smoothstep(0.00f, 0.10f, a)
                            * (1.0f - Smoothstep(0.70f, 1.00f, a));

            return new SwordSlashTimelineSample(a, offset, erosion, edgeFade, offsetWind, erosionWind, windAlpha);
        }

        public static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-6f, edge1 - edge0));
            return t * t * (3.0f - 2.0f * t);
        }
    }

    /// <summary>
    /// Step 7 Impact Line lifecycle evaluator (isolated from Steps 1-6 <see cref="SwordSlashTimelineSample"/>).
    /// Computes visibility, additive alpha, and asymmetric X/Y scale factors around the tangent anchor pivot
    /// using the effect's existing normalized age a = age / totalLifetime.
    /// </summary>
    public readonly struct SwordSlashImpactSample
    {
        public readonly bool Visible;
        public readonly float Alpha;
        public readonly float ScaleX;
        public readonly float ScaleY;

        public SwordSlashImpactSample(bool visible, float alpha, float scaleX, float scaleY)
        {
            Visible = visible;
            Alpha = alpha;
            ScaleX = scaleX;
            ScaleY = scaleY;
        }

        public static SwordSlashImpactSample Evaluate(
            float normalizedAge,
            bool impactEnabled,
            float startAge,
            float peakAge,
            float endAge)
        {
            if (!impactEnabled)
                return new SwordSlashImpactSample(false, 0f, 0f, 0f);

            float a = Mathf.Clamp01(normalizedAge);
            if (endAge <= startAge + 1e-4f || a < startAge || a > endAge)
                return new SwordSlashImpactSample(false, 0f, 0f, 0f);

            float peak = Mathf.Clamp(peakAge, startAge + 0.005f, endAge - 0.005f);

            if (a <= peak)
            {
                float u = Mathf.Clamp01((a - startAge) / Mathf.Max(1e-5f, peak - startAge));
                float alpha = SwordSlashTimelineSample.Smoothstep(0.0f, 0.22f, u);
                float scaleX = Mathf.Lerp(0.08f, 1.00f, SwordSlashTimelineSample.Smoothstep(0.0f, 1.0f, u));
                float scaleY = Mathf.Lerp(1.40f, 1.00f, u * u);
                return new SwordSlashImpactSample(alpha > 0.002f, alpha, scaleX, scaleY);
            }
            else
            {
                float v = Mathf.Clamp01((a - peak) / Mathf.Max(1e-5f, endAge - peak));
                float alpha = 1.0f - v;
                float scaleX = Mathf.Lerp(1.00f, 1.08f, v);
                float scaleY = Mathf.Lerp(1.00f, 0.30f, v);
                return new SwordSlashImpactSample(alpha > 0.002f, alpha, scaleX, scaleY);
            }
        }
    }

    /// <summary>
    /// Attack parameters shared by the Classic layers and material-driven strokes.
    /// HitConfirmedSlashVfx uses the contact settings independently of the swing variant.
    /// </summary>
    public readonly struct SwordSlashSettings
    {
        public readonly SwordSlashVariant Variant;
        public readonly bool Enabled;
        public readonly Texture2D TexMain;
        public readonly Texture2D TexEdge;
        public readonly Texture2D TexNoise;

        public readonly Color Color;
        public readonly float HdrIntensity;
        public readonly Color WindColor;
        public readonly float WindAlpha;
        public readonly float TotalLifetimeSec;
        public readonly float AnchorFollowFraction;

        public readonly int SparkCount;
        public readonly float SparkIntensity;
        public readonly float SparkSpeedMin;
        public readonly float SparkSpeedMax;
        public readonly float SparkLengthMin;
        public readonly float SparkLengthMax;
        public readonly float SparkWidthMin;
        public readonly float SparkWidthMax;
        public readonly float SparkLifeMinSec;
        public readonly float SparkLifeMaxSec;

        // Stylized endpoint refinement (tapered tips + organic bristle breakup + soft terminal edge)
        public readonly float TipTaperLength;
        public readonly float TipBreakupStrength;
        public readonly float TipSoftness;

        public const float DefaultTipTaperLength = 0.24f;
        public const float DefaultTipBreakupStrength = 0.72f;
        public const float DefaultTipSoftness = 0.10f;

        // Step 7 — Tangent Impact Line (video-audited defaults; pale white independent of arc/crit color)
        public readonly bool ImpactEnabled;
        public readonly Color ImpactColor;
        public readonly float ImpactHDRIntensity;
        public readonly float ImpactLength;
        public readonly float ImpactThickness;
        public readonly float ImpactScale;
        public readonly Vector2 ImpactAnchorOffset;
        public readonly float ImpactStartAge;
        public readonly float ImpactPeakAge;
        public readonly float ImpactEndAge;

        public const float DefaultImpactHDRIntensity = 1.8f;
        public const float DefaultImpactLength = 2.46f;
        public const float DefaultImpactThickness = 0.035f;
        public const float DefaultImpactScale = 1.0f;
        public static readonly Vector2 DefaultImpactAnchorOffset = new(-0.32f, 0.995f);
        public const float DefaultImpactStartAge = 0.10f;
        public const float DefaultImpactPeakAge = 0.34f;
        public const float DefaultImpactEndAge = 0.51f;

        public SwordSlashSettings(
            bool enabled,
            Texture2D texMain,
            Texture2D texEdge,
            Texture2D texNoise,
            Color color,
            float hdrIntensity,
            Color windColor,
            float windAlpha,
            float totalLifetimeSec,
            float anchorFollowFraction,
            int sparkCount,
            float sparkIntensity,
            float sparkSpeedMin,
            float sparkSpeedMax,
            float sparkLengthMin,
            float sparkLengthMax,
            float sparkWidthMin,
            float sparkWidthMax,
            float sparkLifeMinSec,
            float sparkLifeMaxSec)
            : this(
                enabled,
                texMain,
                texEdge,
                texNoise,
                color,
                hdrIntensity,
                windColor,
                windAlpha,
                totalLifetimeSec,
                anchorFollowFraction,
                sparkCount,
                sparkIntensity,
                sparkSpeedMin,
                sparkSpeedMax,
                sparkLengthMin,
                sparkLengthMax,
                sparkWidthMin,
                sparkWidthMax,
                sparkLifeMinSec,
                sparkLifeMaxSec,
                impactEnabled: true,
                impactColor: Color.white,
                impactHDRIntensity: DefaultImpactHDRIntensity,
                impactLength: DefaultImpactLength,
                impactThickness: DefaultImpactThickness,
                impactAnchorOffset: DefaultImpactAnchorOffset,
                impactStartAge: DefaultImpactStartAge,
                impactPeakAge: DefaultImpactPeakAge,
                impactEndAge: DefaultImpactEndAge)
        {
        }

        public SwordSlashSettings(
            bool enabled,
            Texture2D texMain,
            Texture2D texEdge,
            Texture2D texNoise,
            Color color,
            float hdrIntensity,
            Color windColor,
            float windAlpha,
            float totalLifetimeSec,
            float anchorFollowFraction,
            int sparkCount,
            float sparkIntensity,
            float sparkSpeedMin,
            float sparkSpeedMax,
            float sparkLengthMin,
            float sparkLengthMax,
            float sparkWidthMin,
            float sparkWidthMax,
            float sparkLifeMinSec,
            float sparkLifeMaxSec,
            bool impactEnabled,
            Color impactColor,
            float impactHDRIntensity,
            float impactLength,
            float impactThickness,
            Vector2 impactAnchorOffset,
            float impactStartAge,
            float impactPeakAge,
            float impactEndAge,
            float impactScale = DefaultImpactScale,
            float tipTaperLength = DefaultTipTaperLength,
            float tipBreakupStrength = DefaultTipBreakupStrength,
            float tipSoftness = DefaultTipSoftness,
            SwordSlashVariant variant = null)
        {
            Variant = variant;
            Enabled = enabled;
            TexMain = texMain;
            TexEdge = texEdge;
            TexNoise = texNoise;

            Color = color;
            HdrIntensity = Mathf.Clamp(hdrIntensity, 1.5f, 5.0f);
            WindColor = windColor;
            WindAlpha = Mathf.Clamp01(windAlpha);
            TotalLifetimeSec = Mathf.Clamp(totalLifetimeSec, 0.12f, 2.00f);
            AnchorFollowFraction = Mathf.Clamp01(anchorFollowFraction);
            TipTaperLength = Mathf.Clamp(tipTaperLength, 0.0f, 0.45f);
            TipBreakupStrength = Mathf.Clamp01(tipBreakupStrength);
            TipSoftness = Mathf.Clamp(tipSoftness, 0.0f, 0.25f);

            SparkCount = Mathf.Clamp(sparkCount, 0, 36);
            SparkIntensity = Mathf.Clamp(sparkIntensity, 1.0f, 3.5f);
            SparkSpeedMin = Mathf.Max(0.2f, sparkSpeedMin);
            SparkSpeedMax = Mathf.Max(SparkSpeedMin, sparkSpeedMax);
            SparkLengthMin = Mathf.Clamp(sparkLengthMin, 0.03f, 0.60f);
            SparkLengthMax = Mathf.Max(SparkLengthMin, Mathf.Clamp(sparkLengthMax, 0.04f, 0.80f));
            SparkWidthMin = Mathf.Clamp(sparkWidthMin, 0.005f, 0.12f);
            SparkWidthMax = Mathf.Max(SparkWidthMin, Mathf.Clamp(sparkWidthMax, 0.008f, 0.16f));
            SparkLifeMinSec = Mathf.Clamp(sparkLifeMinSec, 0.05f, 0.50f);
            SparkLifeMaxSec = Mathf.Max(SparkLifeMinSec, Mathf.Clamp(sparkLifeMaxSec, 0.08f, 0.60f));

            ImpactEnabled = impactEnabled;
            ImpactColor = impactColor;
            ImpactHDRIntensity = Mathf.Clamp(impactHDRIntensity, 0.5f, 5.0f);
            ImpactLength = Mathf.Clamp(impactLength, 0.25f, 5.0f);
            ImpactThickness = Mathf.Clamp(impactThickness, 0.005f, 0.25f);
            ImpactScale = Mathf.Clamp(impactScale, 0.25f, 6.0f);
            ImpactAnchorOffset = impactAnchorOffset;
            ImpactStartAge = Mathf.Clamp01(impactStartAge);
            ImpactPeakAge = Mathf.Clamp(impactPeakAge, ImpactStartAge + 0.01f, 0.98f);
            ImpactEndAge = Mathf.Clamp(impactEndAge, ImpactPeakAge + 0.01f, 1.0f);
        }

        public SwordSlashSettings WithArcColor(Color newArcColor)
        {
            return new SwordSlashSettings(
                Enabled, TexMain, TexEdge, TexNoise,
                newArcColor, HdrIntensity, WindColor, WindAlpha,
                TotalLifetimeSec, AnchorFollowFraction,
                SparkCount, SparkIntensity, SparkSpeedMin, SparkSpeedMax,
                SparkLengthMin, SparkLengthMax, SparkWidthMin, SparkWidthMax,
                SparkLifeMinSec, SparkLifeMaxSec,
                ImpactEnabled, ImpactColor, ImpactHDRIntensity,
                ImpactLength, ImpactThickness, ImpactAnchorOffset,
                ImpactStartAge, ImpactPeakAge, ImpactEndAge, ImpactScale,
                TipTaperLength, TipBreakupStrength, TipSoftness, Variant);
        }

        public SwordSlashSettings WithImpactEnabled(bool impactEnabled)
        {
            return new SwordSlashSettings(
                Enabled, TexMain, TexEdge, TexNoise,
                Color, HdrIntensity, WindColor, WindAlpha,
                TotalLifetimeSec, AnchorFollowFraction,
                SparkCount, SparkIntensity, SparkSpeedMin, SparkSpeedMax,
                SparkLengthMin, SparkLengthMax, SparkWidthMin, SparkWidthMax,
                SparkLifeMinSec, SparkLifeMaxSec,
                impactEnabled, ImpactColor, ImpactHDRIntensity,
                ImpactLength, ImpactThickness, ImpactAnchorOffset,
                ImpactStartAge, ImpactPeakAge, ImpactEndAge, ImpactScale,
                TipTaperLength, TipBreakupStrength, TipSoftness, Variant);
        }

        public static SwordSlashSettings CreateForStyle(SwordSlashStyleKind style)
        {
            Color mainColor = style switch
            {
                SwordSlashStyleKind.PlayerAzure => new Color(0.76f, 0.94f, 1.00f, 1f),
                SwordSlashStyleKind.HeavyGold => new Color(1.00f, 0.80f, 0.24f, 1f),
                SwordSlashStyleKind.DeflectCounter => new Color(1.00f, 0.96f, 0.84f, 1f),
                SwordSlashStyleKind.PerilousCrimson => new Color(1.00f, 0.24f, 0.18f, 1f),
                _ => Color.white // Spec default: painterly white (1, 1, 1)
            };

            float hdrIntensity = style == SwordSlashStyleKind.DeflectCounter ? 3.6f : 3.0f;
            float lifetimeSec = style switch
            {
                SwordSlashStyleKind.DeflectCounter => 0.20f,
                SwordSlashStyleKind.HeavyGold => 0.24f,
                SwordSlashStyleKind.PerilousCrimson => 0.24f,
                _ => 0.22f
            };

            return new SwordSlashSettings(
                enabled: true,
                texMain: null,
                texEdge: null,
                texNoise: null,
                color: mainColor,
                hdrIntensity: hdrIntensity,
                windColor: new Color(0.85f, 0.82f, 0.78f, 1f), // Spec default pale warm gray
                windAlpha: 0.35f,                               // Spec default _WindAlpha = 0.35
                totalLifetimeSec: lifetimeSec,                  // Snappy appear-and-disappear Main Slash lifetime
                anchorFollowFraction: 0.45f,
                sparkCount: 24,                                 // Spec default 24 sparks
                sparkIntensity: 2.0f,                           // Spec range 1.5 - 2.5
                sparkSpeedMin: 1.5f,                            // Spec 1.5 - 3.0 units/s (normalized)
                sparkSpeedMax: 3.0f,
                sparkLengthMin: 0.08f,                          // Spec 0.08 - 0.18
                sparkLengthMax: 0.18f,
                sparkWidthMin: 0.012f,                          // Spec 0.01 - 0.02
                sparkWidthMax: 0.020f,
                sparkLifeMinSec: 0.12f,                         // Spec 0.12 - 0.25s
                sparkLifeMaxSec: 0.25f);
        }

        public static SwordSlashSettings Default => CreateForStyle(SwordSlashStyleKind.EnemySteel);
    }

    /// <summary>
    /// Reusable, Inspector-editable preset asset for <see cref="SwordSlashVfx"/> (Steps 1-6).
    /// Changing <see cref="color"/> recolors Main, Edge, and Sparks together cleanly.
    /// </summary>
    [CreateAssetMenu(
        menuName = "Ethereal Star/VFX/Sword Slash Preset",
        fileName = "SwordSlash_EnemySteel",
        order = 25)]
    public sealed class SwordSlashVfxPreset : ScriptableObject
    {
        [Tooltip("Main swing only. Empty keeps the Classic layers for older presets.")]
        public SwordSlashVariant variant;

        [Header("Classic Textures")]
        public Texture2D texMain;
        public Texture2D texEdge;
        public Texture2D texNoise;

        [Header("Exposed Spec Parameters")]
        [Tooltip("_Color: main color (default white). Recolors Main, Edge, and Sparks together.")]
        public Color color = Color.white;
        [Tooltip("_HDRIntensity: leading edge brightness multiplier (default 3.0, range 2.5 - 4.0).")]
        [Range(1.5f, 5.0f)] public float hdrIntensity = 3.0f;
        [Tooltip("Wind layer tint (spec default pale warm gray 0.85, 0.82, 0.78).")]
        public Color windColor = new(0.85f, 0.82f, 0.78f, 1f);
        [Tooltip("_WindAlpha: wind opacity multiplier (spec default 0.35).")]
        [Range(0f, 1f)] public float windAlpha = 0.35f;
        [Tooltip("Total lifetime for one slash in seconds (default 0.22s for snappy appear-and-disappear Main Slash).")]
        [Range(0.12f, 2.00f)] public float totalLifetimeSec = 0.22f;
        [Range(0f, 1f)] public float anchorFollowFraction = 0.45f;

        [Header("Stylized Endpoint Refinement")]
        [Tooltip("Fraction of each arc end (tail & head) tapered into pointed, painterly brush tips.")]
        [Range(0.0f, 0.45f)] public float tipTaperLength = SwordSlashSettings.DefaultTipTaperLength;
        [Tooltip("Organic noise-driven bristle breakup intensity near both terminal tips.")]
        [Range(0.0f, 1.0f)] public float tipBreakupStrength = SwordSlashSettings.DefaultTipBreakupStrength;
        [Tooltip("Controlled tip-end softness gradient preventing hard polygon seams at uv.x = 0 and 1.")]
        [Range(0.0f, 0.25f)] public float tipSoftness = SwordSlashSettings.DefaultTipSoftness;

        [Header("Step 6 — Tangent Sparks")]
        [Range(0, 36)] public int sparkCount = 24;
        [Range(1.0f, 3.5f)] public float sparkIntensity = 2.0f;
        [Min(0.2f)] public float sparkSpeedMin = 1.5f;
        [Min(0.2f)] public float sparkSpeedMax = 3.0f;
        [Range(0.03f, 0.60f)] public float sparkLengthMin = 0.08f;
        [Range(0.04f, 0.80f)] public float sparkLengthMax = 0.18f;
        [Range(0.005f, 0.12f)] public float sparkWidthMin = 0.012f;
        [Range(0.008f, 0.16f)] public float sparkWidthMax = 0.020f;
        [Range(0.05f, 0.50f)] public float sparkLifeMinSec = 0.12f;
        [Range(0.08f, 0.60f)] public float sparkLifeMaxSec = 0.25f;

        [Header("Step 7 — Tangent Impact Line")]
        [Tooltip("Toggles the single flat tangent impact line quad. False reproduces exact Steps 1-6 baseline.")]
        public bool impactEnabled = true;
        [Tooltip("Impact line color (default white). Independent of arc/crit color so gold crits stay pale white.")]
        public Color impactColor = Color.white;
        [Tooltip("Additive HDR intensity for the impact line (default 1.8).")]
        [Range(0.5f, 5.0f)] public float impactHDRIntensity = SwordSlashSettings.DefaultImpactHDRIntensity;
        [Tooltip("Normalized impact line length relative to outer radius R_out (video-audited default 2.46).")]
        [Range(0.25f, 5.0f)] public float impactLength = SwordSlashSettings.DefaultImpactLength;
        [Tooltip("Normalized impact line peak thickness relative to R_out (default 0.035).")]
        [Range(0.005f, 0.25f)] public float impactThickness = SwordSlashSettings.DefaultImpactThickness;
        [Tooltip("Uniform proportional scale multiplier applied equally to impact line length and thickness (preserves exact original aspect ratio).")]
        [Range(0.25f, 6.0f)] public float impactScale = SwordSlashSettings.DefaultImpactScale;
        [Tooltip("Normalized (X, Y) scale-pivot anchor in arc space (video-audited default -0.32, 0.995 tangent to top rim).")]
        public Vector2 impactAnchorOffset = new(-0.32f, 0.995f);
        [Tooltip("Normalized age a when the impact line starts popping in (video-audited default 0.10).")]
        [Range(0.00f, 0.90f)] public float impactStartAge = SwordSlashSettings.DefaultImpactStartAge;
        [Tooltip("Normalized age a when the impact line reaches full length and peak brightness (video-audited default 0.34).")]
        [Range(0.05f, 0.95f)] public float impactPeakAge = SwordSlashSettings.DefaultImpactPeakAge;
        [Tooltip("Normalized age a when the impact line finishes fading out (video-audited default 0.51).")]
        [Range(0.10f, 1.00f)] public float impactEndAge = SwordSlashSettings.DefaultImpactEndAge;

        public void ApplyDefaultStep7Impact()
        {
            impactEnabled = true;
            impactColor = Color.white;
            impactHDRIntensity = SwordSlashSettings.DefaultImpactHDRIntensity;
            impactLength = SwordSlashSettings.DefaultImpactLength;
            impactThickness = SwordSlashSettings.DefaultImpactThickness;
            impactScale = SwordSlashSettings.DefaultImpactScale;
            impactAnchorOffset = SwordSlashSettings.DefaultImpactAnchorOffset;
            impactStartAge = SwordSlashSettings.DefaultImpactStartAge;
            impactPeakAge = SwordSlashSettings.DefaultImpactPeakAge;
            impactEndAge = SwordSlashSettings.DefaultImpactEndAge;
        }

        public void ApplyBuiltInStyle(SwordSlashStyleKind style)
        {
            SwordSlashSettings s = SwordSlashSettings.CreateForStyle(style);
            color = s.Color;
            hdrIntensity = s.HdrIntensity;
            windColor = s.WindColor;
            windAlpha = s.WindAlpha;
            totalLifetimeSec = s.TotalLifetimeSec;
            anchorFollowFraction = s.AnchorFollowFraction;
            tipTaperLength = s.TipTaperLength;
            tipBreakupStrength = s.TipBreakupStrength;
            tipSoftness = s.TipSoftness;
            sparkCount = s.SparkCount;
            sparkIntensity = s.SparkIntensity;
            sparkSpeedMin = s.SparkSpeedMin;
            sparkSpeedMax = s.SparkSpeedMax;
            sparkLengthMin = s.SparkLengthMin;
            sparkLengthMax = s.SparkLengthMax;
            sparkWidthMin = s.SparkWidthMin;
            sparkWidthMax = s.SparkWidthMax;
            sparkLifeMinSec = s.SparkLifeMinSec;
            sparkLifeMaxSec = s.SparkLifeMaxSec;
            ApplyDefaultStep7Impact();
        }

        public SwordSlashSettings ToSettings()
        {
            return new SwordSlashSettings(
                enabled: true,
                texMain: texMain,
                texEdge: texEdge,
                texNoise: texNoise,
                color: color,
                hdrIntensity: hdrIntensity,
                windColor: windColor,
                windAlpha: windAlpha,
                totalLifetimeSec: totalLifetimeSec,
                anchorFollowFraction: anchorFollowFraction,
                sparkCount: sparkCount,
                sparkIntensity: sparkIntensity,
                sparkSpeedMin: sparkSpeedMin,
                sparkSpeedMax: sparkSpeedMax,
                sparkLengthMin: sparkLengthMin,
                sparkLengthMax: sparkLengthMax,
                sparkWidthMin: sparkWidthMin,
                sparkWidthMax: sparkWidthMax,
                sparkLifeMinSec: sparkLifeMinSec,
                sparkLifeMaxSec: sparkLifeMaxSec,
                impactEnabled: impactEnabled,
                impactColor: impactColor,
                impactHDRIntensity: impactHDRIntensity,
                impactLength: impactLength,
                impactThickness: impactThickness,
                impactAnchorOffset: impactAnchorOffset,
                impactStartAge: impactStartAge,
                impactPeakAge: impactPeakAge,
                impactEndAge: impactEndAge,
                impactScale: impactScale,
                tipTaperLength: tipTaperLength,
                tipBreakupStrength: tipBreakupStrength,
                tipSoftness: tipSoftness,
                variant: variant);
        }
    }
}
