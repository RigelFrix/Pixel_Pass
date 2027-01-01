using System;
using UnityEngine;

namespace EtherealStar.Vfx
{
    public enum MangaDeformActionKind
    {
        ProjectileCounterSpin = 0,
        DirectionalPerfectDodge = 1,
        NeutralPerfectDodge = 2,
        NormalDodge = 3,
        PunchAttack = 4,
        KickAttack = 5,
        PowerfulImpact = 6,
        AerialManeuver = 7,
        HighSpeedAcceleration = 8,
    }

    /// <summary>
    /// Developer-editable ScriptableObject configuration for Niko's opt-in Colorized Manga Motion
    /// Deformation &amp; Outline Smearing system.
    ///
    /// Strictly sequence-controlled by default: only <see cref="projectileCounterSpin"/> (Niko's
    /// projectile counterattack spin-and-swing sequence) is enabled out of the box. General locomotion,
    /// dodges, Perfect Dodges, punches, kicks, and aerial movement remain untouched unless explicitly
    /// opted-in for a selected future animation sequence.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/VFX/Manga Motion Deformation Config", fileName = "DefaultMangaMotionDeformConfig")]
    public sealed class MangaMotionDeformConfig : ScriptableObject
    {
        [Serializable]
        public sealed class ActionProfile
        {
            [Tooltip("Opt-in switch enabling manga deformation & contour smearing specifically for this sequence/action.")]
            public bool enabled = false;

            [Range(0f, 1.5f)]
            [Tooltip("Peak deformation & smear intensity for this sequence.")]
            public float intensity = 0.90f;

            [Range(0f, 0.85f)]
            [Tooltip("Anisotropic directional stretch along the live swing/motion vector.")]
            public float directionalStretch = 0.40f;

            [Range(0f, 0.45f)]
            [Tooltip("Lateral squash perpendicular to motion for volume preservation.")]
            public float horizontalSquash = 0.20f;

            [Range(-0.35f, 0.45f)]
            [Tooltip("Vertical squash (positive flattens; negative elongates along the swing plane).")]
            public float verticalSquash = 0.06f;

            [Range(-0.45f, 0.55f)]
            [Tooltip("Dynamic upper-body whip-bend curving asymmetrically into rotational/swing force.")]
            public float whipBend = 0.32f;

            [Range(0f, 3.5f)]
            [Tooltip("Extra asymmetric outline thickness multiplier on the trailing silhouette contour.")]
            public float outlineThicknessBoost = 2.25f;

            [Range(0f, 0.55f)]
            [Tooltip("Trailing jagged manga-ink spike displacement (meters) along the rotational/motion wake.")]
            public float contourDisplacement = 0.34f;

            [Tooltip("Colorized manga rim/echo tint complementing Niko's original palette.")]
            public Color accentColor = new(0.24f, 0.78f, 1.0f, 1f);

            [Tooltip("Dark colorized ink tone for smeared trailing contour outlines and echoes.")]
            public Color inkColor = new(0.05f, 0.08f, 0.18f, 1f);

            [Range(0f, 0.85f)]
            [Tooltip("Blend strength of the colorized manga accent tint (keeps Niko's original colors recognizable).")]
            public float colorBlend = 0.44f;

            [Range(0f, 0.85f)]
            [Tooltip("Directional hand-drawn manga motion-hatching stroke density on stretched trailing surfaces.")]
            public float hatchStrength = 0.50f;

            [Range(0, 4)]
            [Tooltip("Number of short-lived colorized contour echoes captured during the peak swing window.")]
            public int echoCount = 3;

            [Range(0.20f, 1.80f)]
            [Tooltip("World-space distance (meters) between consecutive contour echoes for triggered actions.")]
            public float echoSpacingMeters = 0.55f;

            [Range(0.06f, 0.38f)]
            [Tooltip("Lifetime (seconds) of each spawned colorized contour echo.")]
            public float echoDuration = 0.20f;

            [Range(0.15f, 0.90f)]
            [Tooltip("Peak opacity of each colorized contour echo (balanced so character and projectile stay readable).")]
            public float echoOpacity = 0.56f;

            [Range(0.06f, 0.65f)]
            [Tooltip("Active sustain duration (seconds) for one-shot triggered actions.")]
            public float duration = 0.24f;

            [Range(0.005f, 0.12f)]
            [Tooltip("Snappy rise time (seconds) reaching peak deformation.")]
            public float attackTime = 0.025f;

            [Range(0.05f, 0.45f)]
            [Tooltip("Smooth recovery duration (seconds) restoring Niko's exact normal proportions during release/recovery.")]
            public float recoveryTime = 0.16f;
        }

        [Header("Master Switches & Global Tuning")]
        public bool enableDeformation = true;
        public bool enableOutlineSmearing = true;
        public bool enableContourEchoes = true;

        [Range(0f, 1.5f)]
        [Tooltip("Global multiplier scaling opted-in sequence deformation intensities.")]
        public float globalIntensityScale = 1.0f;

        [Range(8f, 36f)]
        [Tooltip("Stepped sakuga frame rate for animated jagged manga contour boiling (20 fps = crisp hand-drawn feel).")]
        public float sakugaStepFps = 20f;

        [Range(6f, 28f)]
        [Tooltip("Smoothing rate for fluid ramp-in and clean recovery back to rest proportions.")]
        public float recoverySmoothRate = 18f;

        [Header("Active Opt-In Sequence — Projectile Counterattack Spin & Swing")]
        [Tooltip("Enables colorized manga deformation specifically during Niko's projectile counterattack spin-and-swing sequence.")]
        public bool enableProjectileCounterSpin = true;

        [Range(0.04f, 0.35f)]
        [Tooltip("Normalized spin progress u where deformation finishes ramping into peak rotational force.")]
        public float counterSpinRampInEnd = 0.16f;

        [Range(0.35f, 0.82f)]
        [Tooltip("Normalized spin progress u where peak swing deformation begins tapering smoothly toward projectile release.")]
        public float counterSpinTaperStart = 0.62f;

        [Range(0.65f, 1.00f)]
        [Tooltip("Normalized spin progress u where deformation settles to a restrained pre-release floor.")]
        public float counterSpinTaperEnd = 0.92f;

        [Range(0.05f, 0.40f)]
        [Tooltip("Normalized spin progress u where rotational contour echoes begin capturing.")]
        public float counterSpinEchoStartU = 0.14f;

        [Range(0.40f, 0.85f)]
        [Tooltip("Normalized spin progress u where rotational contour echoes stop capturing so release remains clean.")]
        public float counterSpinEchoEndU = 0.64f;

        public ActionProfile projectileCounterSpin = new()
        {
            enabled = true,
            intensity = 1.00f,
            directionalStretch = 0.42f,
            horizontalSquash = 0.20f,
            verticalSquash = 0.06f,
            whipBend = 0.34f,
            outlineThicknessBoost = 2.35f,
            contourDisplacement = 0.34f,
            accentColor = new Color(0.24f, 0.78f, 1.00f, 1f),
            inkColor = new Color(0.04f, 0.08f, 0.20f, 1f),
            colorBlend = 0.44f,
            hatchStrength = 0.50f,
            echoCount = 3,
            echoSpacingMeters = 0.50f,
            echoDuration = 0.19f,
            echoOpacity = 0.56f,
            duration = 0.30f,
            attackTime = 0.020f,
            recoveryTime = 0.16f,
        };

        [Header("Future Opt-In Action Profiles (Disabled By Default)")]
        [Tooltip("Master gate for optional automatic locomotion/dodge/combat hooks. Leave FALSE to keep deformation strictly sequence opt-in.")]
        public bool allowAutoLocomotionTriggers = false;

        [Range(6f, 35f)]
        public float minAccelerationForMotionStretch = 15.5f;

        [Range(6f, 16f)]
        public float minSprintSpeedForMotionStretch = 9.4f;

        public ActionProfile directionalPerfectDodge = new()
        {
            enabled = false,
            intensity = 0.95f,
            directionalStretch = 0.40f,
            horizontalSquash = 0.20f,
            verticalSquash = 0.12f,
            whipBend = 0.28f,
            outlineThicknessBoost = 2.15f,
            contourDisplacement = 0.30f,
            accentColor = new Color(0.24f, 0.80f, 1.00f, 1f),
            inkColor = new Color(0.04f, 0.08f, 0.18f, 1f),
            colorBlend = 0.42f,
            hatchStrength = 0.48f,
            echoCount = 3,
            echoSpacingMeters = 0.52f,
            echoDuration = 0.20f,
            echoOpacity = 0.60f,
            duration = 0.26f,
            attackTime = 0.020f,
            recoveryTime = 0.16f,
        };

        public ActionProfile neutralPerfectDodge = new()
        {
            enabled = false,
            intensity = 0.70f,
            directionalStretch = 0.18f,
            horizontalSquash = 0.12f,
            verticalSquash = 0.22f,
            whipBend = 0.15f,
            outlineThicknessBoost = 1.50f,
            contourDisplacement = 0.18f,
            accentColor = new Color(0.32f, 0.84f, 1.00f, 1f),
            inkColor = new Color(0.05f, 0.08f, 0.17f, 1f),
            colorBlend = 0.34f,
            hatchStrength = 0.36f,
            echoCount = 1,
            echoSpacingMeters = 0.35f,
            echoDuration = 0.16f,
            echoOpacity = 0.48f,
            duration = 0.20f,
            attackTime = 0.018f,
            recoveryTime = 0.15f,
        };

        public ActionProfile normalDodge = new()
        {
            enabled = false,
            intensity = 0.22f,
            directionalStretch = 0.10f,
            horizontalSquash = 0.06f,
            verticalSquash = 0.05f,
            whipBend = 0.08f,
            outlineThicknessBoost = 0.45f,
            contourDisplacement = 0.05f,
            accentColor = new Color(0.68f, 0.82f, 0.96f, 1f),
            inkColor = new Color(0.07f, 0.08f, 0.13f, 1f),
            colorBlend = 0.14f,
            hatchStrength = 0.16f,
            echoCount = 0,
            echoSpacingMeters = 0.60f,
            echoDuration = 0.12f,
            echoOpacity = 0.30f,
            duration = 0.14f,
            attackTime = 0.025f,
            recoveryTime = 0.12f,
        };

        public ActionProfile punchAttack = new()
        {
            enabled = false,
            intensity = 0.96f,
            directionalStretch = 0.38f,
            horizontalSquash = 0.20f,
            verticalSquash = 0.08f,
            whipBend = 0.32f,
            outlineThicknessBoost = 2.10f,
            contourDisplacement = 0.30f,
            accentColor = new Color(1.00f, 0.48f, 0.16f, 1f),
            inkColor = new Color(0.16f, 0.05f, 0.06f, 1f),
            colorBlend = 0.44f,
            hatchStrength = 0.52f,
            echoCount = 2,
            echoSpacingMeters = 0.58f,
            echoDuration = 0.18f,
            echoOpacity = 0.58f,
            duration = 0.24f,
            attackTime = 0.022f,
            recoveryTime = 0.16f,
        };

        public ActionProfile kickAttack = new()
        {
            enabled = false,
            intensity = 0.84f,
            directionalStretch = 0.30f,
            horizontalSquash = 0.16f,
            verticalSquash = 0.04f,
            whipBend = 0.22f,
            outlineThicknessBoost = 1.75f,
            contourDisplacement = 0.24f,
            accentColor = new Color(1.00f, 0.32f, 0.42f, 1f),
            inkColor = new Color(0.14f, 0.05f, 0.10f, 1f),
            colorBlend = 0.36f,
            hatchStrength = 0.44f,
            echoCount = 2,
            echoSpacingMeters = 0.48f,
            echoDuration = 0.16f,
            echoOpacity = 0.54f,
            duration = 0.19f,
            attackTime = 0.018f,
            recoveryTime = 0.14f,
        };

        public ActionProfile powerfulImpact = new()
        {
            enabled = false,
            intensity = 1.12f,
            directionalStretch = 0.46f,
            horizontalSquash = 0.24f,
            verticalSquash = 0.18f,
            whipBend = 0.34f,
            outlineThicknessBoost = 2.85f,
            contourDisplacement = 0.40f,
            accentColor = new Color(1.00f, 0.24f, 0.18f, 1f),
            inkColor = new Color(0.14f, 0.03f, 0.05f, 1f),
            colorBlend = 0.52f,
            hatchStrength = 0.60f,
            echoCount = 1,
            echoSpacingMeters = 0.40f,
            echoDuration = 0.16f,
            echoOpacity = 0.64f,
            duration = 0.16f,
            attackTime = 0.008f,
            recoveryTime = 0.15f,
        };

        public ActionProfile aerialManeuver = new()
        {
            enabled = false,
            intensity = 0.88f,
            directionalStretch = 0.34f,
            horizontalSquash = 0.18f,
            verticalSquash = -0.10f,
            whipBend = 0.26f,
            outlineThicknessBoost = 1.85f,
            contourDisplacement = 0.26f,
            accentColor = new Color(0.42f, 0.68f, 1.00f, 1f),
            inkColor = new Color(0.05f, 0.07f, 0.18f, 1f),
            colorBlend = 0.38f,
            hatchStrength = 0.44f,
            echoCount = 2,
            echoSpacingMeters = 0.62f,
            echoDuration = 0.20f,
            echoOpacity = 0.56f,
            duration = 0.26f,
            attackTime = 0.022f,
            recoveryTime = 0.18f,
        };

        public ActionProfile highSpeedAcceleration = new()
        {
            enabled = false,
            intensity = 0.40f,
            directionalStretch = 0.20f,
            horizontalSquash = 0.10f,
            verticalSquash = 0.06f,
            whipBend = 0.18f,
            outlineThicknessBoost = 0.90f,
            contourDisplacement = 0.13f,
            accentColor = new Color(0.32f, 0.82f, 1.00f, 1f),
            inkColor = new Color(0.05f, 0.08f, 0.16f, 1f),
            colorBlend = 0.22f,
            hatchStrength = 0.28f,
            echoCount = 0,
            echoSpacingMeters = 0.80f,
            echoDuration = 0.14f,
            echoOpacity = 0.38f,
            duration = 0.16f,
            attackTime = 0.04f,
            recoveryTime = 0.16f,
        };

        public ActionProfile GetProfile(MangaDeformActionKind kind)
        {
            return kind switch
            {
                MangaDeformActionKind.ProjectileCounterSpin => projectileCounterSpin,
                MangaDeformActionKind.DirectionalPerfectDodge => directionalPerfectDodge,
                MangaDeformActionKind.NeutralPerfectDodge => neutralPerfectDodge,
                MangaDeformActionKind.NormalDodge => normalDodge,
                MangaDeformActionKind.PunchAttack => punchAttack,
                MangaDeformActionKind.KickAttack => kickAttack,
                MangaDeformActionKind.PowerfulImpact => powerfulImpact,
                MangaDeformActionKind.AerialManeuver => aerialManeuver,
                MangaDeformActionKind.HighSpeedAcceleration => highSpeedAcceleration,
                _ => projectileCounterSpin,
            };
        }
    }
}
