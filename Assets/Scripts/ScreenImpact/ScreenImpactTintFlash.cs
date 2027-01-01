using System;
using UnityEngine;

namespace EtherealStar.ScreenImpact
{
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
    /// How the floor decides an object's pole.
    /// Silhouette = every object takes ink, background takes paper — the classic solid impact frame.
    /// Tone = each object picks a pole from its own albedo, which keeps the scene's light/dark
    /// structure but leaves a light object indistinguishable from a light field.
    /// </summary>
    public enum ScreenImpactFloorMode
    {
        Silhouette = 0,
        Tone = 1
    }

    /// <summary>
    /// Beat mode for directional / procedural combat impact frames.
    /// Off preserves legacy tint / Vefects grade behavior unchanged.
    /// ProceduralCollision drives Pixel_Pass's signature continuous, target-coupled kinetic ink fracture.
    /// </summary>
    public enum ScreenImpactAnimeStage
    {
        Off = 0,
        Ignition = 1,
        GraphicSplit = 2,
        GraphicExpand = 3,
        WhiteShutter = 4,
        ReleaseBlur = 5,
        ProceduralCollision = 6,
        VefectsOverview = 7
    }

    /// <summary>
    /// Graphic composition signature for <see cref="ScreenImpactAnimeStage.ProceduralCollision"/>.
    /// Auto selects/adapts procedurally per hit from punch angle, intensity, target size, and seed.
    /// </summary>
    public enum ScreenImpactProceduralStyle
    {
        Auto = -1,
        ShearRift = 0,
        ConcussionEclipse = 1,
        CrossSlam = 2,
        OverdriveShatter = 3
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

        [Tooltip("Normalized step time 0→1 → multiplier on Intensity. Vefects Custom Data shape.")]
        public AnimationCurve distortIntensityCurve;

        [Tooltip("Normalized step time 0→1 → multiplier on Contrast. Vefects Custom Data shape.")]
        public AnimationCurve distortContrastCurve;

        [Tooltip("Normalized step time 0→1 → multiplier on Boost. Vefects Custom Data shape.")]
        public AnimationCurve distortBoostCurve;

        [Tooltip("Normalized step time 0→1 → multiplier on Desaturate. Vefects Custom Data shape.")]
        public AnimationCurve distortDesaturateCurve;

        [Tooltip("Normalized step time 0→1 → multiplier on Warp Size. Vefects Custom Data shape.")]
        public AnimationCurve distortSizeCurve;

        [Tooltip("Vefects Invert, as polarity: ≥ 0.5 swaps ink and paper for that slice of the step. " +
                 "Flips hard rather than blending, because a half-flip would collapse both poles to grey.")]
        public AnimationCurve polarityCurve;

        [Tooltip("Floor every object to one flat tone (per-object albedo) instead of per-pixel luma. " +
                 "Stops textures and detailed meshes from blending during the flash.")]
        public bool silhouetteFloor;

        [Tooltip("Silhouette: every object floods with ink and only the background stays paper — the solid " +
                 "impact frame. Tone: each object picks its pole from its own albedo, which preserves the " +
                 "scene's light/dark read but makes a light object vanish into a light field.")]
        public ScreenImpactFloorMode silhouetteMode;

        [Range(0.01f, 0.99f)]
        [Tooltip("Tone mode only. Object albedo luma below this floors to ink, above it floors to paper.")]
        public float silhouetteThreshold;

        [Range(0f, 8f)]
        [Tooltip("Rim on object boundaries, in pixels, drawn in the opposite pole to the surface it cuts into. " +
                 "Separates touching objects that floored to the same pole. 0 = off.")]
        public float silhouetteEdge;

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

        [Header("Anime Directional Impact")]
        [Tooltip("Off = legacy Screen Impact behavior. Non-Off activates a dedicated sakuga beat aligned to the punch direction.")]
        public ScreenImpactAnimeStage animeStage;

        [Tooltip("Pure ink / negative-space forward hemisphere & subject silhouette color (default Pure Black).")]
        public Color animeInkColor;

        [Tooltip("Blinding blast corridor / expanding pressure sphere & white shutter color (default Pure White).")]
        public Color animePaperColor;

        [Tooltip("Rear punch-hemisphere flat accent color (default reference Acid Yellow #F8DF1A).")]
        public Color animeAccentColor;

        [Tooltip("Primary electric rim/fracture accent for sub-beat 1 (default Pink/Magenta #FF45B8).")]
        public Color animeRimColorA;

        [Tooltip("Secondary hot rim/shock-arc accent for sub-beat 2 (default Crimson-Orange #FF3B1F).")]
        public Color animeRimColorB;

        [Range(0.05f, 1.25f)]
        [Tooltip("Normalized screen-height radius of the central white pressure sphere / ignition core.")]
        public float animeSphereRadius;

        [Range(0f, 2.0f)]
        [Tooltip("Intensity of jagged radial ink spikes, fangs, and torn debris blotches.")]
        public float animeSpikeIntensity;

        [Range(0f, 0.08f)]
        [Tooltip("Peak punch-axis directional motion blur strength across the impact sequence and launch release (decays smoothly to 0).")]
        public float animeBlurStrength;

        [Range(0f, 1.5f)]
        [Tooltip("Cohesion weight tying directional motion blur across Contact Snap -> Impact Frames -> Launch Release along the punch & knockback vector (0 = release-only).")]
        public float animeDirectionalBlurCohesion;

        [Tooltip("When enabled, renders ONLY the registered actor renderers (Attacker + Struck Target) into the silhouette mask so the orthographic ground never turns solid black.")]
        public bool animeSubjectSilhouetteOnly;

        [Header("Procedural Collision Impact")]
        [Tooltip("Auto selects/adapts graphic layout per collision from angle, target size, intensity, and seed; choose a specific style to lock for tuning.")]
        public ScreenImpactProceduralStyle animeProceduralStyle;

        [Range(0f, 1.6f)]
        [Tooltip("Strength of struck-target hit flash, directional shudder, internal fracture cracks, and exit blowout cone.")]
        public float animeTargetEmphasis;

        [Range(0f, 0.06f)]
        [Tooltip("Organic inward compression pinch and traveling shock-ring UV distortion amplitude.")]
        public float animeDistortionStrength;

        [Range(0f, 1f)]
        [Tooltip("Per-hit procedural variation in timing cadence, fault tilt, and graphic shape dynamics.")]
        public float animeVariationAmount;

        [Header("Procedural Character Streaks (Vefects Hybrid — 0 = Pure Original)")]
        [Range(0f, 0.12f)]
        [Tooltip("Vefects polar blue-noise radial silhouette tearing applied directly to Niko & the struck target (0 = pure original crisp cutouts).")]
        public float animeCharStreakWarp;

        [Range(0f, 1.2f)]
        [Tooltip("Electric cyan/prismatic chromatic micro-glint along the outer radial tips of streaked character silhouettes.")]
        public float animeCharStreakChroma;

        [Range(0f, 1.5f)]
        [Tooltip("Fine high-frequency radial needle-scratches lingering off Niko & the target as live 3D returns after the shock-wipe.")]
        public float animeCharStreakAfterglow;

        [Range(0f, 1f)]
        [Tooltip("Vefects-style live scene & character readability through the impact frame (0 = opaque flat graphic wall, 0.78 = inverted readable scene + characters).")]
        public float animeHybridSceneReadability;

        [Header("Vefects Overview Impact (Stage 7)")]
        [Range(0f, 0.14f)]
        [Tooltip("Polar blue-noise radial distortion tearing silhouettes & scene edges outward from the contact epicenter.")]
        public float vefectsWarpStrength;

        [Range(1.0f, 6.0f)]
        [Tooltip("Radial scale of the expanding spiky LUT Core ring (Vefects Overview style).")]
        public float vefectsRingAmplitude;

        [Range(0f, 0.35f)]
        [Tooltip("Jagged polar blue-noise spike height along both inner and outer edges of the expanding LUT Core ring.")]
        public float vefectsRingSpikes;

        [Range(0f, 2.0f)]
        [Tooltip("Intensity of the crimson-magenta electric Zap lightning bolt and black contact crack tendrils.")]
        public float vefectsZapIntensity;

        [Tooltip("Electric Zap lightning accent color (Vefects Overview crimson-magenta #FF1464).")]
        public Color vefectsZapColor;

        [Range(0f, 1.2f)]
        [Tooltip("Subtle cyan/warm chromatic micro-glint along the outer radial streak tips of torn silhouettes.")]
        public float vefectsChromaSplit;

        [Range(0f, 2.0f)]
        [Tooltip("Intensity of the glossy refractive center shockwave dome crescent emerging during Beat 2–3.")]
        public float vefectsDomeGlowIntensity;

        [Range(1.0f, 14.0f)]
        [Tooltip("High-contrast monochrome world crush behind the inverted/non-inverted beats.")]
        public float vefectsWorldContrast;

        public static readonly Color DefaultAnimeInk = Color.black;
        public static readonly Color DefaultAnimePaper = Color.white;
        public static readonly Color DefaultAnimeAcidYellow = new Color(0.9725f, 0.8745f, 0.1020f, 1f); // #F8DF1A
        public static readonly Color DefaultAnimePinkMagenta = new Color(1.0f, 0.2706f, 0.7216f, 1f);  // #FF45B8
        public static readonly Color DefaultAnimeCrimson = new Color(1.0f, 0.2314f, 0.1216f, 1f);      // #FF3B1F

        // Pixel_Pass original signature Kinetic Ink Fracture palette (preserved on HitImpact_AnimePunch.asset)
        public static readonly Color DefaultSignatureInk = new Color(0.0314f, 0.0392f, 0.0706f, 1f);   // #080A12 Deep Sumi Ink
        public static readonly Color DefaultSignaturePaper = new Color(0.9843f, 0.9843f, 1.0f, 1f);    // #FBFBFF Crisp Paper
        public static readonly Color DefaultSignatureEmber = new Color(1.0f, 0.2275f, 0.1255f, 1f);    // #FF3A20 Kinetic Ember Vermilion
        public static readonly Color DefaultSignatureCyan = new Color(0.1961f, 0.9020f, 1.0f, 1f);     // #32E6FF High-Contrast Kinetic Cyan
        public static readonly Color DefaultSignatureGold = new Color(1.0f, 0.8314f, 0.2314f, 1f);     // #FFD43B Ignition Spark Gold

        // Vefects Easy Impact Frames Overview palette & defaults (HitImpact_VefectsOverview.asset)
        public static readonly Color DefaultVefectsInk = new Color(0.0157f, 0.0157f, 0.0235f, 1f);     // #040406 Pitch Black
        public static readonly Color DefaultVefectsPaper = new Color(0.9412f, 0.9412f, 0.9529f, 1f);   // #F0F0F3 Crisp Stark White
        public static readonly Color DefaultVefectsZapCrimson = new Color(1.0f, 0.0784f, 0.3922f, 1f); // #FF1464 Neon Crimson-Magenta Zap
        public const float DefaultVefectsWarpStrength = 0.058f;
        public const float DefaultVefectsRingAmplitude = 2.65f;
        public const float DefaultVefectsRingSpikes = 0.115f;
        public const float DefaultVefectsZapIntensity = 1.20f;
        public const float DefaultVefectsChromaSplit = 0.38f;
        public const float DefaultVefectsDomeGlowIntensity = 1.05f;
        public const float DefaultVefectsWorldContrast = 7.5f;

        // Hybrid Original Anime + Vefects Character Streaks defaults (HitImpact_AnimeVefectsHybrid.asset)
        public const float DefaultHybridCharStreakWarp = 0.058f;
        public const float DefaultHybridCharStreakChroma = 0.55f;
        public const float DefaultHybridCharStreakAfterglow = 1.05f;
        public const float DefaultHybridSceneReadability = 0.78f;
        public const float DefaultDirectionalBlurCohesion = 1.0f;

        public float EffectiveTintStrength => Mathf.Clamp01(strength);

        public static AnimationCurve DefaultFadeInCurve => AnimationCurve.Linear(0f, 0f, 1f, 1f);

        public static AnimationCurve DefaultFadeOutCurve => AnimationCurve.Linear(0f, 1f, 1f, 0f);

        // Vefects VFX_Impact_Frame_01 Custom Data over a 1s lifetime. Ported verbatim from the
        // Port driver so a Screen Impact step can reproduce the reference frame exactly.
        // Flat tangents on purpose — the reference does not smooth these.
        public static AnimationCurve DefaultDistortIntensityCurve => new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        public static AnimationCurve DefaultDistortContrastCurve => new AnimationCurve(
            new Keyframe(0f, 0.5f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        public static AnimationCurve DefaultDistortBoostCurve => new AnimationCurve(
            new Keyframe(0f, 0.5f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0.5f),
            new Keyframe(1f, 0.5f));

        public static AnimationCurve DefaultDistortDesaturateCurve => new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.7f, 1f),
            new Keyframe(1f, 0f));

        public static AnimationCurve DefaultDistortSizeCurve => new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.2f, 0.3f),
            new Keyframe(0.6f, 1f),
            new Keyframe(1f, 1f));

        public static AnimationCurve DefaultPolarityCurve => new AnimationCurve(
            new Keyframe(0f, 0f),
            new Keyframe(0.2f, 1f),
            new Keyframe(0.6f, 0f),
            new Keyframe(1f, 0f));

        public static AnimationCurve DefaultFlatCurve => AnimationCurve.Constant(0f, 1f, 1f);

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

        // Curves scale the authored value, exactly like the Vefects particle multiplies its
        // material constant by Custom Data. A missing curve means "hold at full", which keeps
        // steps authored before the curves existed behaving as flat values.
        private static float Scale(AnimationCurve curve, float normalizedTime)
        {
            if (curve == null || curve.length == 0)
                return 1f;

            return curve.Evaluate(Mathf.Clamp01(normalizedTime));
        }

        public float EvaluateDistortIntensity(float normalizedTime) =>
            Mathf.Max(0f, distortIntensity * Scale(distortIntensityCurve, normalizedTime));

        public float EvaluateDistortContrast(float normalizedTime) =>
            Mathf.Max(0f, distortContrast * Scale(distortContrastCurve, normalizedTime));

        public float EvaluateDistortBoost(float normalizedTime) =>
            Mathf.Max(0f, distortBoost * Scale(distortBoostCurve, normalizedTime));

        public float EvaluateDistortDesaturate(float normalizedTime) =>
            Mathf.Clamp01(distortDesaturate * Scale(distortDesaturateCurve, normalizedTime));

        public float EvaluateDistortSize(float normalizedTime) =>
            Mathf.Max(0f, distortSize * Scale(distortSizeCurve, normalizedTime));

        /// <summary>Vefects Invert as a hard ink/paper swap. No curve = never flipped.</summary>
        public bool EvaluatePolarityFlip(float normalizedTime)
        {
            if (polarityCurve == null || polarityCurve.length == 0)
                return false;

            return polarityCurve.Evaluate(Mathf.Clamp01(normalizedTime)) >= 0.5f;
        }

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

        public static ScreenImpactTintFlash CreateAnimeStep(
            ScreenImpactAnimeStage stage,
            float duration,
            float sphereRadius,
            float spikeIntensity,
            float blurStrength = 0f,
            bool subjectSilhouetteOnly = true)
        {
            ScreenImpactTintFlash step = CreateDefault(Color.white, grade: false, lutCore: false);
            step.duration = Mathf.Max(0.01f, duration);
            step.strength = 1f;
            step.fadeIn = false;
            step.fadeOut = false;
            step.animeStage = stage;
            step.animeInkColor = DefaultAnimeInk;
            step.animePaperColor = DefaultAnimePaper;
            step.animeAccentColor = DefaultAnimeAcidYellow;
            step.animeRimColorA = DefaultAnimePinkMagenta;
            step.animeRimColorB = DefaultAnimeCrimson;
            step.animeSphereRadius = sphereRadius;
            step.animeSpikeIntensity = spikeIntensity;
            step.animeBlurStrength = blurStrength;
            step.animeDirectionalBlurCohesion = DefaultDirectionalBlurCohesion;
            step.animeSubjectSilhouetteOnly = subjectSilhouetteOnly;
            step.animeProceduralStyle = ScreenImpactProceduralStyle.Auto;
            step.animeTargetEmphasis = 1f;
            step.animeDistortionStrength = 0.018f;
            step.animeVariationAmount = 0.75f;
            ApplyDefaultVefectsOverviewSettings(ref step);
            return step;
        }

        public static void ApplyDefaultVefectsOverviewSettings(ref ScreenImpactTintFlash step)
        {
            step.vefectsWarpStrength = DefaultVefectsWarpStrength;
            step.vefectsRingAmplitude = DefaultVefectsRingAmplitude;
            step.vefectsRingSpikes = DefaultVefectsRingSpikes;
            step.vefectsZapIntensity = DefaultVefectsZapIntensity;
            step.vefectsZapColor = DefaultVefectsZapCrimson;
            step.vefectsChromaSplit = DefaultVefectsChromaSplit;
            step.vefectsDomeGlowIntensity = DefaultVefectsDomeGlowIntensity;
            step.vefectsWorldContrast = DefaultVefectsWorldContrast;
        }

        public static void SanitizeVefectsOverviewSettings(ref ScreenImpactTintFlash step)
        {
            bool uninitialized = step.vefectsRingAmplitude <= 0.05f && step.vefectsWorldContrast <= 0.05f && step.vefectsZapColor.a <= 0.001f;
            if (uninitialized)
            {
                ApplyDefaultVefectsOverviewSettings(ref step);
                return;
            }

            if (step.vefectsRingAmplitude <= 0.05f) step.vefectsRingAmplitude = DefaultVefectsRingAmplitude;
            if (step.vefectsWorldContrast <= 0.05f) step.vefectsWorldContrast = DefaultVefectsWorldContrast;
            if (step.vefectsZapColor.a <= 0.001f) step.vefectsZapColor = DefaultVefectsZapCrimson;

            step.vefectsWarpStrength = Mathf.Clamp(step.vefectsWarpStrength, 0f, 0.14f);
            step.vefectsRingAmplitude = Mathf.Clamp(step.vefectsRingAmplitude, 1.0f, 6.0f);
            step.vefectsRingSpikes = Mathf.Clamp(step.vefectsRingSpikes, 0f, 0.35f);
            step.vefectsZapIntensity = Mathf.Clamp(step.vefectsZapIntensity, 0f, 2.0f);
            step.vefectsChromaSplit = Mathf.Clamp(step.vefectsChromaSplit, 0f, 1.2f);
            step.vefectsDomeGlowIntensity = Mathf.Clamp(step.vefectsDomeGlowIntensity, 0f, 2.0f);
            step.vefectsWorldContrast = Mathf.Clamp(step.vefectsWorldContrast, 1.0f, 14.0f);
        }

        public static ScreenImpactTintFlash CreateProceduralCollisionStep(
            float duration = 0.30f,
            ScreenImpactProceduralStyle style = ScreenImpactProceduralStyle.Auto,
            float baseRadius = 0.42f,
            float spikeIntensity = 1.05f,
            float blurStrength = 0.028f,
            float targetEmphasis = 1.05f,
            float distortionStrength = 0.018f,
            float variationAmount = 0.78f)
        {
            ScreenImpactTintFlash step = CreateDefault(Color.white, grade: false, lutCore: false);
            step.duration = Mathf.Max(0.08f, duration);
            step.strength = 1f;
            step.fadeIn = false;
            step.fadeOut = false;
            step.animeStage = ScreenImpactAnimeStage.ProceduralCollision;
            step.animeInkColor = DefaultSignatureInk;
            step.animePaperColor = DefaultSignaturePaper;
            step.animeAccentColor = DefaultSignatureEmber;
            step.animeRimColorA = DefaultSignatureCyan;
            step.animeRimColorB = DefaultSignatureGold;
            step.animeSphereRadius = baseRadius;
            step.animeSpikeIntensity = spikeIntensity;
            step.animeBlurStrength = blurStrength;
            step.animeDirectionalBlurCohesion = DefaultDirectionalBlurCohesion;
            step.animeSubjectSilhouetteOnly = true;
            step.animeProceduralStyle = style;
            step.animeTargetEmphasis = targetEmphasis;
            step.animeDistortionStrength = distortionStrength;
            step.animeVariationAmount = variationAmount;
            step.animeCharStreakWarp = 0f;
            step.animeCharStreakChroma = 0f;
            step.animeCharStreakAfterglow = 0f;
            step.animeHybridSceneReadability = 0f;
            ApplyDefaultVefectsOverviewSettings(ref step);
            return step;
        }

        public static ScreenImpactTintFlash CreateAnimeVefectsHybridStep(
            float duration = 0.30f,
            ScreenImpactProceduralStyle style = ScreenImpactProceduralStyle.Auto,
            float charStreakWarp = DefaultHybridCharStreakWarp,
            float charStreakChroma = DefaultHybridCharStreakChroma,
            float charStreakAfterglow = DefaultHybridCharStreakAfterglow,
            float sceneReadability = DefaultHybridSceneReadability)
        {
            ScreenImpactTintFlash step = CreateProceduralCollisionStep(duration, style);
            step.animeCharStreakWarp = Mathf.Clamp(charStreakWarp, 0f, 0.12f);
            step.animeCharStreakChroma = Mathf.Clamp(charStreakChroma, 0f, 1.2f);
            step.animeCharStreakAfterglow = Mathf.Clamp(charStreakAfterglow, 0f, 1.5f);
            step.animeHybridSceneReadability = Mathf.Clamp01(sceneReadability);
            return step;
        }

        public static ScreenImpactTintFlash[] CreateDefaultAnimeVefectsHybridSequence()
        {
            return new[] { CreateAnimeVefectsHybridStep() };
        }

        public static ScreenImpactTintFlash CreateVefectsOverviewStep(
            float duration = 0.30f,
            float warpStrength = DefaultVefectsWarpStrength,
            float ringAmplitude = DefaultVefectsRingAmplitude,
            float ringSpikes = DefaultVefectsRingSpikes,
            float zapIntensity = DefaultVefectsZapIntensity)
        {
            ScreenImpactTintFlash step = CreateDefault(Color.white, grade: false, lutCore: false);
            step.duration = Mathf.Max(0.10f, duration);
            step.strength = 1f;
            step.fadeIn = false;
            step.fadeOut = false;
            step.animeStage = ScreenImpactAnimeStage.VefectsOverview;
            step.animeInkColor = DefaultVefectsInk;
            step.animePaperColor = DefaultVefectsPaper;
            step.animeAccentColor = DefaultVefectsZapCrimson;
            step.animeRimColorA = DefaultSignatureCyan;
            step.animeRimColorB = DefaultSignatureGold;
            step.animeSphereRadius = 0.42f;
            step.animeSpikeIntensity = 1.05f;
            step.animeBlurStrength = 0.022f;
            step.animeDirectionalBlurCohesion = 0.85f;
            step.animeSubjectSilhouetteOnly = true;
            step.animeProceduralStyle = ScreenImpactProceduralStyle.Auto;
            step.animeTargetEmphasis = 1.15f;
            step.animeDistortionStrength = 0.022f;
            step.animeVariationAmount = 0.65f;
            step.vefectsWarpStrength = Mathf.Clamp(warpStrength, 0f, 0.14f);
            step.vefectsRingAmplitude = Mathf.Clamp(ringAmplitude, 1.0f, 6.0f);
            step.vefectsRingSpikes = Mathf.Clamp(ringSpikes, 0f, 0.35f);
            step.vefectsZapIntensity = Mathf.Clamp(zapIntensity, 0f, 2.0f);
            step.vefectsZapColor = DefaultVefectsZapCrimson;
            step.vefectsChromaSplit = DefaultVefectsChromaSplit;
            step.vefectsDomeGlowIntensity = DefaultVefectsDomeGlowIntensity;
            step.vefectsWorldContrast = DefaultVefectsWorldContrast;
            return step;
        }

        public static ScreenImpactTintFlash[] CreateDefaultProceduralImpactSequence()
        {
            return new[] { CreateProceduralCollisionStep() };
        }

        public static ScreenImpactTintFlash[] CreateDefaultVefectsOverviewSequence()
        {
            return new[] { CreateVefectsOverviewStep() };
        }

        public static ScreenImpactTintFlash[] CreateDefaultAnimePunchSequence()
        {
            // 5-beat sakuga sequence faithful to reference (f002-f010 @ 24fps, tuned snappy for gameplay):
            //   1. Ignition      (~38ms): live 3D + fist core, jagged gold corona, directional cone, cross-star flare
            //   2. GraphicSplit  (~68ms): hard cut -> Pure Black jagged forward + Pure White corridor/sphere + Acid Yellow rear + solid black Niko
            //   3. GraphicExpand (~68ms): hard jump -> 2.5x white blast, radial ink spikes + ink debris, crimson arc + solid black Niko
            //   4. WhiteShutter  (~34ms): crisp single-frame pure white retinal reset
            //   5. ReleaseBlur  (~110ms): immediate full-color 3D snap-back with decaying radial/directional blur
            return new[]
            {
                CreateAnimeStep(ScreenImpactAnimeStage.Ignition, 0.038f, sphereRadius: 0.14f, spikeIntensity: 0.55f, blurStrength: 0f, subjectSilhouetteOnly: false),
                CreateAnimeStep(ScreenImpactAnimeStage.GraphicSplit, 0.068f, sphereRadius: 0.25f, spikeIntensity: 0.65f, blurStrength: 0f, subjectSilhouetteOnly: true),
                CreateAnimeStep(ScreenImpactAnimeStage.GraphicExpand, 0.068f, sphereRadius: 0.64f, spikeIntensity: 1.15f, blurStrength: 0f, subjectSilhouetteOnly: true),
                CreateAnimeStep(ScreenImpactAnimeStage.WhiteShutter, 0.034f, sphereRadius: 0.80f, spikeIntensity: 0f, blurStrength: 0f, subjectSilhouetteOnly: false),
                CreateAnimeStep(ScreenImpactAnimeStage.ReleaseBlur, 0.110f, sphereRadius: 0.45f, spikeIntensity: 0f, blurStrength: 0.022f, subjectSilhouetteOnly: false),
            };
        }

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
                distortIntensityCurve = grade ? DefaultDistortIntensityCurve : DefaultFlatCurve,
                distortContrastCurve = grade ? DefaultDistortContrastCurve : DefaultFlatCurve,
                distortBoostCurve = grade ? DefaultDistortBoostCurve : DefaultFlatCurve,
                distortDesaturateCurve = grade ? DefaultDistortDesaturateCurve : DefaultFlatCurve,
                distortSizeCurve = grade ? DefaultDistortSizeCurve : DefaultFlatCurve,
                // No curve = never flipped. A flat 1 here would pin the step to inverted.
                polarityCurve = grade ? DefaultPolarityCurve : new AnimationCurve(),
                silhouetteFloor = grade,
                silhouetteMode = ScreenImpactFloorMode.Silhouette,
                silhouetteThreshold = 0.5f,
                silhouetteEdge = 2f,
                lutCore = lutCore,
                lutCoreMode = ScreenImpactLutCoreMode.VefectsRadius,
                lutCoreAmount = 1f,
                lutCoreAmplitude = 5f,
                lutCoreDistortAmount = 0.05f,
                lutCoreSize = 1f,
                lutCorePanCurve = DefaultLutCorePanCurve,
                lutCoreSizeCurve = DefaultLutCoreSizeCurve,
                animeStage = ScreenImpactAnimeStage.Off,
                animeInkColor = DefaultAnimeInk,
                animePaperColor = DefaultAnimePaper,
                animeAccentColor = DefaultAnimeAcidYellow,
                animeRimColorA = DefaultAnimePinkMagenta,
                animeRimColorB = DefaultAnimeCrimson,
                animeSphereRadius = 0.25f,
                animeSpikeIntensity = 0.65f,
                animeBlurStrength = 0.02f,
                animeDirectionalBlurCohesion = DefaultDirectionalBlurCohesion,
                animeSubjectSilhouetteOnly = true,
                animeProceduralStyle = ScreenImpactProceduralStyle.Auto,
                animeTargetEmphasis = 1.0f,
                animeDistortionStrength = 0.018f,
                animeVariationAmount = 0.75f,
                animeCharStreakWarp = 0f,
                animeCharStreakChroma = 0f,
                animeCharStreakAfterglow = 0f,
                animeHybridSceneReadability = 0f,
                vefectsWarpStrength = DefaultVefectsWarpStrength,
                vefectsRingAmplitude = DefaultVefectsRingAmplitude,
                vefectsRingSpikes = DefaultVefectsRingSpikes,
                vefectsZapIntensity = DefaultVefectsZapIntensity,
                vefectsZapColor = DefaultVefectsZapCrimson,
                vefectsChromaSplit = DefaultVefectsChromaSplit,
                vefectsDomeGlowIntensity = DefaultVefectsDomeGlowIntensity,
                vefectsWorldContrast = DefaultVefectsWorldContrast
            };
        }
    }
}
