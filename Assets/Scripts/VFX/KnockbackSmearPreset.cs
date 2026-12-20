using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Entity-agnostic runtime settings driving <see cref="KnockbackSmearVfx"/> (spiky streak
    /// character smear + one-sided directional knockback motion blur).
    /// </summary>
    public readonly struct KnockbackSmearSettings
    {
        public readonly bool Enabled;
        public readonly float MinSpeed;
        public readonly float PeakSpeed;
        public readonly float MaxLength;
        public readonly float LagRate;
        public readonly float Stretch;
        public readonly float NoiseScale;
        public readonly float NoisePower;
        public readonly float Irregularity;
        public readonly float TaperPinch;
        public readonly float BreakupStrength;
        public readonly float SketchInkMix;
        public readonly float SheenStrength;
        public readonly float PeakOpacity;
        public readonly float SakugaStepFps;
        public readonly Color RidgeSheenColor;
        public readonly Color InkContourColor;
        public readonly bool MotionBlurEnabled;
        public readonly float MotionBlurSpan;
        public readonly float MotionBlurIntensity;
        public readonly float MotionBlurBodyMix;
        public readonly float MotionBlurWakeTail;
        public readonly float MotionBlurTailOpacity;

        public KnockbackSmearSettings(
            bool enabled,
            float minSpeed,
            float peakSpeed,
            float maxLength,
            float lagRate,
            float stretch,
            float noiseScale,
            float noisePower,
            float irregularity,
            float taperPinch,
            float breakupStrength,
            float sketchInkMix,
            float sheenStrength,
            float peakOpacity,
            float sakugaStepFps,
            Color ridgeSheenColor,
            Color inkContourColor,
            bool motionBlurEnabled,
            float motionBlurSpan,
            float motionBlurIntensity,
            float motionBlurBodyMix,
            float motionBlurWakeTail,
            float motionBlurTailOpacity)
        {
            Enabled = enabled;
            MinSpeed = Mathf.Clamp(minSpeed, 0.5f, 12f);
            PeakSpeed = Mathf.Clamp(peakSpeed, MinSpeed + 2f, 32f);
            MaxLength = Mathf.Clamp(maxLength, 0.8f, 6.5f);
            LagRate = Mathf.Clamp(lagRate, 1.5f, 16f);
            Stretch = Mathf.Clamp(stretch, 0.2f, 2.2f);
            NoiseScale = Mathf.Clamp(noiseScale, 1.5f, 20f);
            NoisePower = Mathf.Clamp(noisePower, 0.6f, 4.5f);
            Irregularity = Mathf.Clamp01(irregularity);
            TaperPinch = Mathf.Clamp(taperPinch, 0f, 0.85f);
            BreakupStrength = Mathf.Clamp01(breakupStrength);
            SketchInkMix = Mathf.Clamp01(sketchInkMix);
            SheenStrength = Mathf.Clamp01(sheenStrength);
            PeakOpacity = Mathf.Clamp(peakOpacity, 0.15f, 1f);
            SakugaStepFps = Mathf.Clamp(sakugaStepFps, 8f, 60f);
            RidgeSheenColor = ridgeSheenColor;
            InkContourColor = inkContourColor;
            MotionBlurEnabled = motionBlurEnabled;
            MotionBlurSpan = Mathf.Clamp(motionBlurSpan, 0.15f, 3.2f);
            MotionBlurIntensity = Mathf.Clamp01(motionBlurIntensity);
            MotionBlurBodyMix = Mathf.Clamp01(motionBlurBodyMix);
            MotionBlurWakeTail = Mathf.Clamp(motionBlurWakeTail, 0f, 1.35f);
            MotionBlurTailOpacity = Mathf.Clamp01(motionBlurTailOpacity);
        }

        public bool AnyEnabled => Enabled || MotionBlurEnabled;

        public static KnockbackSmearSettings Default => new(
            true, 2.0f, 16.5f, 3.25f, 4.2f, 1.48f, 9.2f, 2.85f,
            0.90f, 0.24f, 0.78f, 0.82f, 0.58f, 0.96f, 22f,
            new Color(1.0f, 0.72f, 0.36f, 1f),
            new Color(0.05f, 0.04f, 0.07f, 1f),
            true, 1.35f, 0.90f, 0.78f, 0.90f, 0.85f);
    }

    /// <summary>
    /// Reusable ScriptableObject preset locking a stylized knockback spiky streak character smear
    /// and directional motion blur look (<c>Stylized/Knockback Spiky Smear</c> +
    /// <c>Stylized/Knockback Motion Blur</c>). Shareable across any rigged character, enemy, or boss.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/VFX/Knockback Smear Preset", fileName = "KnockbackSmear_SpikyStreak")]
    public sealed class KnockbackSmearPreset : ScriptableObject
    {
        [Header("Activation & Velocity Coupling")]
        [Tooltip("Master enable for the knockback spiky streak smear.")]
        public bool enableSmear = true;
        [Tooltip("Minimum knockback push speed (m/s) required to drive the spiky smear.")]
        [Range(0.5f, 12.0f)] public float minSpeed = 2.0f;
        [Tooltip("Knockback speed (m/s) at which the spiky smear reaches full elongation and intensity.")]
        [Range(6.0f, 32.0f)] public float peakSpeed = 16.5f;
        [Tooltip("Base maximum spiky smear trail reach at 1.0x character scale (meters; scales automatically with entity scale).")]
        [Range(0.8f, 6.5f)] public float maxLength = 3.25f;
        [Tooltip("Exponential catch-up rate of trailing bone lag (lower = longer spikes; accelerates as velocity decays).")]
        [Range(1.5f, 16.0f)] public float lagRate = 4.2f;

        [Header("Spiky Deformation & Sakuga Cadence")]
        [Tooltip("Quadratic-Bezier stretch multiplier on the GPU-skinned spiky smear.")]
        [Range(0.2f, 2.2f)] public float stretch = 1.48f;
        [Tooltip("Bind-pose ridged 3D FBM frequency controlling how many sharp spikes erupt off the silhouette.")]
        [Range(1.5f, 20.0f)] public float noiseScale = 9.2f;
        [Tooltip("Ridged 3D FBM spike exponent (higher = narrower, sharper needle spikes).")]
        [Range(0.6f, 4.5f)] public float noisePower = 2.85f;
        [Tooltip("Strength of jagged spike-length variation and uneven streak spacing.")]
        [Range(0f, 1f)] public float irregularity = 0.90f;
        [Tooltip("Inward taper pinch tightening elongated spikes into taut directional spears.")]
        [Range(0f, 0.85f)] public float taperPinch = 0.24f;
        [Tooltip("Stepped anime flicker rate (fps) so jagged spikes crackle dynamically instead of gliding smoothly.")]
        [Range(8f, 60f)] public float sakugaStepFps = 22f;

        [Header("Breakup, Charcoal Ink & Ridge Sheen")]
        [Tooltip("Tip chop breakup snapping needle tips into jagged shards as the character decelerates.")]
        [Range(0f, 1f)] public float breakupStrength = 0.78f;
        [Tooltip("Charcoal ink edge weight wrapping every jagged spike blade.")]
        [Range(0f, 1f)] public float sketchInkMix = 0.82f;
        [Tooltip("Velocity-scaled kinetic ridge sheen slicing down razor spike centerlines.")]
        [Range(0f, 1f)] public float sheenStrength = 0.58f;
        [Tooltip("Peak graphic opacity inside the crisp cut-out spiky streaks.")]
        [Range(0.15f, 1.0f)] public float peakOpacity = 0.96f;
        [Tooltip("Warm kinetic ridge sheen highlight color along fast-launch spike spines.")]
        public Color ridgeSheenColor = new(1.0f, 0.72f, 0.36f, 1f);
        [Tooltip("Dark charcoal ink tint blended with the character's own pigment along spike edges and root teeth.")]
        public Color inkContourColor = new(0.05f, 0.04f, 0.07f, 1f);

        [Header("Directional Knockback Motion Blur")]
        [Tooltip("Renders a one-sided directional motion blur streaking back toward where the knockback came from.")]
        public bool enableMotionBlur = true;
        [Tooltip("World-space directional motion blur span at 1.0x scale at peak launch speed (meters; scales automatically with entity scale).")]
        [Range(0.15f, 3.2f)] public float motionBlurSpan = 1.35f;
        [Tooltip("Master peak strength of the directional knockback motion blur.")]
        [Range(0f, 1f)] public float motionBlurIntensity = 0.90f;
        [Tooltip("How strongly the directional motion blur smears across the rendered body while keeping leading edges crisp.")]
        [Range(0f, 1f)] public float motionBlurBodyMix = 0.78f;
        [Tooltip("Trailing blur wake skirt reach behind the character toward the knockback origin (fraction of motionBlurSpan).")]
        [Range(0f, 1.35f)] public float motionBlurWakeTail = 0.90f;
        [Tooltip("Opacity of the soft directional motion-blur wake fading off the trailing silhouette.")]
        [Range(0f, 1f)] public float motionBlurTailOpacity = 0.85f;

        public static KnockbackSmearPreset CreateDefaultSpikyPreset()
        {
            KnockbackSmearPreset preset = CreateInstance<KnockbackSmearPreset>();
            preset.name = "KnockbackSmear_SpikyStreak";
            return preset;
        }

        public KnockbackSmearSettings ToSettings(bool masterEnabled = true)
        {
            return new KnockbackSmearSettings(
                masterEnabled && enableSmear,
                minSpeed,
                peakSpeed,
                maxLength,
                lagRate,
                stretch,
                noiseScale,
                noisePower,
                irregularity,
                taperPinch,
                breakupStrength,
                sketchInkMix,
                sheenStrength,
                peakOpacity,
                sakugaStepFps,
                ridgeSheenColor,
                inkContourColor,
                masterEnabled && enableMotionBlur,
                motionBlurSpan,
                motionBlurIntensity,
                motionBlurBodyMix,
                motionBlurWakeTail,
                motionBlurTailOpacity);
        }

        public static KnockbackSmearSettings Resolve(
            KnockbackSmearPreset preset,
            in KnockbackSmearSettings fallback,
            bool masterEnabled = true)
        {
            if (preset != null)
            {
                return preset.ToSettings(masterEnabled);
            }
            return masterEnabled ? fallback : new KnockbackSmearSettings(
                false, fallback.MinSpeed, fallback.PeakSpeed, fallback.MaxLength, fallback.LagRate,
                fallback.Stretch, fallback.NoiseScale, fallback.NoisePower, fallback.Irregularity,
                fallback.TaperPinch, fallback.BreakupStrength, fallback.SketchInkMix, fallback.SheenStrength,
                fallback.PeakOpacity, fallback.SakugaStepFps, fallback.RidgeSheenColor, fallback.InkContourColor,
                false, fallback.MotionBlurSpan, fallback.MotionBlurIntensity, fallback.MotionBlurBodyMix,
                fallback.MotionBlurWakeTail, fallback.MotionBlurTailOpacity);
        }

        private void OnValidate()
        {
            minSpeed = Mathf.Clamp(minSpeed, 0.5f, 12f);
            peakSpeed = Mathf.Clamp(peakSpeed, minSpeed + 2f, 32f);
            maxLength = Mathf.Clamp(maxLength, 0.8f, 6.5f);
            lagRate = Mathf.Clamp(lagRate, 1.5f, 16f);
            stretch = Mathf.Clamp(stretch, 0.2f, 2.2f);
            noiseScale = Mathf.Clamp(noiseScale, 1.5f, 20f);
            noisePower = Mathf.Clamp(noisePower, 0.6f, 4.5f);
            irregularity = Mathf.Clamp01(irregularity);
            taperPinch = Mathf.Clamp(taperPinch, 0f, 0.85f);
            sakugaStepFps = Mathf.Clamp(sakugaStepFps, 8f, 60f);
            breakupStrength = Mathf.Clamp01(breakupStrength);
            sketchInkMix = Mathf.Clamp01(sketchInkMix);
            sheenStrength = Mathf.Clamp01(sheenStrength);
            peakOpacity = Mathf.Clamp(peakOpacity, 0.15f, 1f);
            motionBlurSpan = Mathf.Clamp(motionBlurSpan, 0.15f, 3.2f);
            motionBlurIntensity = Mathf.Clamp01(motionBlurIntensity);
            motionBlurBodyMix = Mathf.Clamp01(motionBlurBodyMix);
            motionBlurWakeTail = Mathf.Clamp(motionBlurWakeTail, 0f, 1.35f);
            motionBlurTailOpacity = Mathf.Clamp01(motionBlurTailOpacity);
        }
    }
}
