using UnityEngine;

namespace Niko.Boss
{
    /// <summary>
    /// Dedicated, reusable ScriptableObject preset locking the approved Boss knockback
    /// spiky streak character smear look (<c>Stylized/Boss Knockback Speedline Smear</c>).
    /// Can be assigned to <see cref="ColossusBossConfig.knockbackSmearPreset"/> or shared across
    /// future heavy enemies/bosses without risking accidental edits to inline combat config values.
    /// </summary>
    [CreateAssetMenu(menuName = "Niko/Boss/Knockback Spiky Smear Preset", fileName = "BossKnockback_SpikyStreakSmear")]
    public sealed class BossKnockbackSmearPreset : ScriptableObject
    {
        public readonly struct ResolvedSettings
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

            public ResolvedSettings(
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
        }

        [Header("Activation & Velocity Coupling")]
        [Tooltip("Master enable for the dedicated Boss knockback spiky streak smear.")]
        public bool enableSmear = true;
        [Tooltip("Minimum knockback push speed (m/s) required to drive the spiky smear.")]
        [Range(0.5f, 12.0f)] public float minSpeed = 2.0f;
        [Tooltip("Knockback speed (m/s) at which the spiky smear reaches full elongation and intensity.")]
        [Range(6.0f, 32.0f)] public float peakSpeed = 16.5f;
        [Tooltip("Base maximum spiky smear trail reach at 1.0x scale (meters; scales automatically with giant scale).")]
        [Range(0.8f, 6.5f)] public float maxLength = 3.25f;
        [Tooltip("Exponential catch-up rate of trailing bone lag (lower = longer spikes; accelerates as velocity decays).")]
        [Range(1.5f, 16.0f)] public float lagRate = 4.2f;

        [Header("Spiky Deformation & Sakuga Cadence")]
        [Tooltip("Quadratic-Bezier stretch multiplier on the Boss's GPU-skinned spiky smear.")]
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
        [Tooltip("Tip chop breakup snapping needle tips into jagged shards as the boss decelerates.")]
        [Range(0f, 1f)] public float breakupStrength = 0.78f;
        [Tooltip("Charcoal ink edge weight wrapping every jagged spike blade.")]
        [Range(0f, 1f)] public float sketchInkMix = 0.82f;
        [Tooltip("Velocity-scaled kinetic ridge sheen slicing down razor spike centerlines.")]
        [Range(0f, 1f)] public float sheenStrength = 0.58f;
        [Tooltip("Peak graphic opacity inside the crisp cut-out spiky streaks.")]
        [Range(0.15f, 1.0f)] public float peakOpacity = 0.96f;
        [Tooltip("Warm kinetic ridge sheen highlight color along fast-launch spike spines.")]
        public Color ridgeSheenColor = new(1.0f, 0.72f, 0.36f, 1f);
        [Tooltip("Dark charcoal ink tint blended with the boss's own pigment along spike edges and root teeth.")]
        public Color inkContourColor = new(0.05f, 0.04f, 0.07f, 1f);

        [Header("Directional Knockback Motion Blur")]
        [Tooltip("Renders a one-sided directional motion blur on the Boss streaking back toward where the knockback came from.")]
        public bool enableMotionBlur = true;
        [Tooltip("World-space directional motion blur span at 1.0x scale at peak launch speed (meters; scales automatically with boss scale).")]
        [Range(0.15f, 3.2f)] public float motionBlurSpan = 1.35f;
        [Tooltip("Master peak strength of the directional knockback motion blur.")]
        [Range(0f, 1f)] public float motionBlurIntensity = 0.90f;
        [Tooltip("How strongly the directional motion blur smears across the Boss's own rendered body while keeping leading edges crisp.")]
        [Range(0f, 1f)] public float motionBlurBodyMix = 0.78f;
        [Tooltip("Trailing blur wake skirt reach behind the Boss toward the knockback origin (fraction of motionBlurSpan).")]
        [Range(0f, 1.35f)] public float motionBlurWakeTail = 0.90f;
        [Tooltip("Opacity of the soft directional motion-blur wake fading off the Boss's trailing silhouette.")]
        [Range(0f, 1f)] public float motionBlurTailOpacity = 0.85f;

        public static BossKnockbackSmearPreset CreateDedicatedSpikyDefault()
        {
            BossKnockbackSmearPreset preset = CreateInstance<BossKnockbackSmearPreset>();
            preset.name = "BossKnockback_SpikyStreakSmear";
            return preset;
        }

        public static ResolvedSettings Resolve(ColossusBossConfig cfg)
        {
            if (cfg != null && cfg.knockbackSmearPreset != null)
            {
                BossKnockbackSmearPreset p = cfg.knockbackSmearPreset;
                return new ResolvedSettings(
                    cfg.enableKnockbackSmearAndStreaks && p.enableSmear,
                    p.minSpeed,
                    p.peakSpeed,
                    p.maxLength,
                    p.lagRate,
                    p.stretch,
                    p.noiseScale,
                    p.noisePower,
                    p.irregularity,
                    p.taperPinch,
                    p.breakupStrength,
                    p.sketchInkMix,
                    p.sheenStrength,
                    p.peakOpacity,
                    p.sakugaStepFps,
                    p.ridgeSheenColor,
                    p.inkContourColor,
                    cfg.enableKnockbackSmearAndStreaks && p.enableMotionBlur,
                    p.motionBlurSpan,
                    p.motionBlurIntensity,
                    p.motionBlurBodyMix,
                    p.motionBlurWakeTail,
                    p.motionBlurTailOpacity);
            }

            if (cfg != null)
            {
                return new ResolvedSettings(
                    cfg.enableKnockbackSmearAndStreaks,
                    cfg.knockbackMotionMinSpeed,
                    cfg.knockbackSmearPeakSpeed,
                    cfg.knockbackSmearMaxLength,
                    cfg.knockbackSmearLagRate,
                    cfg.knockbackSmearStretch,
                    cfg.knockbackSmearNoiseScale,
                    cfg.knockbackSmearNoisePower,
                    cfg.knockbackSmearIrregularity,
                    cfg.knockbackSmearTaperPinch,
                    cfg.knockbackBreakupStrength,
                    cfg.knockbackSketchInkMix,
                    cfg.knockbackSheenStrength,
                    cfg.knockbackSmearOpacity,
                    22f,
                    cfg.knockbackStreakCoreColor,
                    cfg.knockbackStreakEdgeColor,
                    cfg.enableKnockbackSmearAndStreaks && cfg.enableKnockbackMotionBlur,
                    cfg.knockbackMotionBlurSpan,
                    cfg.knockbackMotionBlurIntensity,
                    cfg.knockbackMotionBlurBodyMix,
                    cfg.knockbackMotionBlurWakeTail,
                    cfg.knockbackMotionBlurTailOpacity);
            }

            return new ResolvedSettings(
                true, 2.0f, 16.5f, 3.25f, 4.2f, 1.48f, 9.2f, 2.85f,
                0.90f, 0.24f, 0.78f, 0.82f, 0.58f, 0.96f, 22f,
                new Color(1.0f, 0.72f, 0.36f, 1f),
                new Color(0.05f, 0.04f, 0.07f, 1f),
                true, 1.35f, 0.90f, 0.78f, 0.90f, 0.85f);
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
