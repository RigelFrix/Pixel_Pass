using System;
using System.Collections.Generic;
using EtherealStar.Combat;
using UnityEngine;

namespace EtherealStar.Npc
{
    public enum NpcWeaponHandlingStyle
    {
        OneHanded = 0,
        TwoHanded = 1,
        DualWield = 2,
        Unarmed = 3
    }

    public enum NpcHitHand
    {
        RightHand = 0,
        LeftHand = 1,
        BothHands = 2
    }

    public enum NpcAttackArchetype
    {
        HorizontalSlash = 0,
        OverheadCleave = 1,
        LungingThrust = 2,
        ChargedSpinCleave = 3
    }

    /// <summary>
    /// Individual strike window inside a single-hit or multi-hit chained attack animation.
    /// Normalized [0..1] times map directly onto the authored clip duration so chained combos
    /// and 360-degree spins trigger accurate blade hit checks and Perfect Dodge windows per hit.
    /// </summary>
    [Serializable]
    public sealed class NpcHitWindow
    {
        [Range(0f, 1f)] public float startNorm01 = 0.35f;
        [Range(0f, 1f)] public float endNorm01 = 0.50f;
        [Range(0.02f, 0.35f)] public float dodgeLeadNorm01 = 0.16f;
        public NpcHitHand hitHand = NpcHitHand.RightHand;
        [Min(0.5f)] public float hitRadiusScale = 1.0f;
        [Range(0f, 0.2f)] public float cameraHitShake = 0.048f;
        public bool requiresDodgeDisplacement;
        public bool preferMirrorDodge;
    }

    [Serializable]
    public sealed class NpcLocomotionProfile
    {
        [Header("Detection & Engagement Distances")]
        [Min(1f)] public float detectionRange = 14.0f;
        [Min(2f)] public float disengageRange = 22.0f;
        [Min(0.8f)] public float preferredMinDistance = 2.55f;
        [Min(1.2f)] public float preferredMaxDistance = 4.35f;
        [Min(0.5f)] public float retreatTriggerDistance = 1.65f;
        [Min(2f)] public float sprintEngageDistance = 7.2f;

        [Header("Animation-Matched Gait Speeds (m/s)")]
        [Tooltip("Matched to the authored Humanoid Walk clip stride speed to prevent foot sliding.")]
        [Min(0.3f)] public float walkSpeed = 1.75f;
        [Min(0.3f)] public float strafeSpeed = 1.65f;
        [Min(0.5f)] public float retreatSpeed = 1.45f;
        [Tooltip("Matched to the authored Humanoid Run clip stride speed.")]
        [Min(0.8f)] public float runSpeed = 4.15f;
        [Tooltip("Matched to the authored Humanoid Sprint clip stride speed.")]
        [Min(1.2f)] public float sprintSpeed = 5.95f;

        [Header("Acceleration & Turning")]
        [Min(1f)] public float acceleration = 11.5f;
        [Min(1f)] public float deceleration = 15.0f;
        [Min(30f)] public float idleTurnRateDeg = 180f;
        [Min(30f)] public float combatTurnRateDeg = 310f;
        [Range(25f, 120f)] public float turnInPlaceThresholdDeg = 52f;
        [Range(4f, 35f)] public float turnInPlaceCompleteDeg = 14f;

        [Header("Soulslike Spacing Cadence")]
        [Min(0.2f)] public float strafeDecisionMinSec = 1.35f;
        [Min(0.3f)] public float strafeDecisionMaxSec = 2.55f;
        [Min(0.15f)] public float attackDecisionMinSec = 0.55f;
        [Min(0.25f)] public float attackDecisionMaxSec = 1.30f;
        [Range(0f, 1f)] public float strafePauseChance = 0.24f;

        [Header("Grounding & Arena Bounds")]
        [Min(0.3f)] public float personalSpaceRadius = 1.15f;
        [Tooltip("Optional tether radius around spawn position (0 disables tether for open-world NPCs).")]
        [Min(0f)] public float maxArenaTetherRadius = 18.0f;
        public LayerMask groundLayers = ~0;
        [Min(0.2f)] public float groundProbeUp = 0.85f;
        [Min(0.5f)] public float groundProbeDown = 2.2f;
    }

    [Serializable]
    public sealed class NpcAttackDefinition
    {
        public string attackId = "HeavyWideSlash";
        public NpcAttackArchetype archetype = NpcAttackArchetype.HorizontalSlash;
        public NpcWeaponHandlingStyle handlingStyle = NpcWeaponHandlingStyle.OneHanded;
        public bool isSpecialAbility;

        [Tooltip("Locks the off-hand onto the primary weapon's SecondaryGrip pommel via 2-bone IK during this attack.")]
        public bool useTwoHandedGripIk;

        [Header("Selection Range & Cadence")]
        [Min(0f)] public float minRange = 1.15f;
        [Min(0.5f)] public float maxRange = 3.25f;
        [Min(0.5f)] public float idealRange = 2.35f;
        [Min(0f)] public float cooldownSec = 1.8f;
        [Min(0.05f)] public float selectionWeight = 1.0f;

        [Header("Animation-Synchronized Phase Timings (sec)")]
        [Min(0.12f)] public float anticipationSec = 0.46f;
        [Min(0.06f)] public float activeSec = 0.18f;
        [Min(0.12f)] public float recoverySec = 0.66f;
        [Tooltip("Fallback Perfect Dodge lead time when Hit Windows list is empty.")]
        [Min(0.06f)] public float dodgeWindowLeadSec = 0.24f;

        [Header("Multi-Hit Strike Windows (Optional — Overrides Single Active Span)")]
        public List<NpcHitWindow> hitWindows = new();

        [Header("Controlled Displacement & Tracking")]
        [Min(0f)] public float lungeDistance = 1.05f;
        [Tooltip("Cumulative normalized [0..1] lunge displacement over normalized action time [0..1].")]
        public AnimationCurve displacementCurve = CreateDefaultLungeCurve();
        [Tooltip("Degrees/sec target tracking allowed during early windup (locks direction before release).")]
        [Min(0f)] public float windupTurnTrackingDeg = 220f;
        [Range(0.2f, 0.95f)] public float trackingCutoffNormOfAnticipation = 0.72f;

        [Header("Contact & Threat Properties")]
        [Tooltip("Controls Sekiro parry interaction: normal deflect, heavy posture deflect, or undeflectable perilous strike.")]
        public IncomingAttackDeflectability deflectability = IncomingAttackDeflectability.Deflectable;
        [Min(0.15f)] public float bladeHitRadius = 0.42f;
        [Min(0.5f)] public float fallbackMeleeReach = 2.30f;
        public bool requiresDodgeDisplacement;
        public bool preferMirrorDodge;
        [Range(0f, 0.2f)] public float cameraHitShake = 0.048f;

        [Header("Full-Body Humanoid Animation Clip")]
        [Tooltip("Full-body Unity Humanoid AnimationClip driving hips, footwork, torso weight, and weapon momentum.")]
        public AnimationClip overrideClip;
        [Tooltip("If overrideClip has authored root motion, consume OnAnimatorMove deltas through HumanoidNpcMotor.")]
        public bool useRootMotionWhenClipAssigned;

        public float TotalDuration => overrideClip != null && overrideClip.length > 0.15f
            ? overrideClip.length
            : Mathf.Max(0.1f, anticipationSec + activeSec + recoverySec);

        public static AnimationCurve CreateDefaultLungeCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 0f),
                new Keyframe(0.32f, 0.10f, 0.4f, 1.4f),
                new Keyframe(0.56f, 0.92f, 2.0f, 0.5f),
                new Keyframe(0.76f, 1.00f, 0.1f, 0f),
                new Keyframe(1.00f, 1.00f, 0f, 0f));
        }
    }

    [Serializable]
    public sealed class NpcHitReactionProfile
    {
        [Range(0f, 0.90f)] public float resistance = 0.14f;
        [Min(0.1f)] public float poiseMax = 1.0f;
        [Min(0.2f)] public float poiseRegenDelaySec = 2.6f;
        [Min(0.05f)] public float poiseRegenPerSec = 0.65f;
        [Min(0.10f)] public float lightFlinchSec = 0.34f;
        [Min(0.25f)] public float heavyStaggerSec = 0.92f;
        [Min(0f)] public float knockbackDistanceBase = 2.7f;
        [Range(2f, 14f)] public float knockbackDecay = 5.4f;
        [Range(5f, 45f)] public float maxUpperRecoilDeg = 28f;
        public bool heavyImpactAlwaysStaggers = true;
    }

    /// <summary>
    /// Reusable, Inspector-editable Soulslike combat &amp; movement configuration asset for humanoid NPCs.
    /// Supports 1H, 2H, and Dual-Wielding choreography, multi-hit strike windows, and full-body clip wiring.
    /// </summary>
    [CreateAssetMenu(
        fileName = "HumanoidNpcCombatConfig",
        menuName = "Ethereal Star/NPC/Humanoid Combat Config",
        order = 10)]
    public sealed class HumanoidNpcCombatConfig : ScriptableObject
    {
        public NpcLocomotionProfile locomotion = new();
        public NpcHitReactionProfile hitReaction = new();
        public List<NpcAttackDefinition> attacks = new();

        public void PopulateDefaultSparringMoveset()
        {
            locomotion ??= new NpcLocomotionProfile();
            hitReaction ??= new NpcHitReactionProfile();
            attacks ??= new List<NpcAttackDefinition>();
            attacks.Clear();

            // 1. 1H Wide Dragging Anime Cut (78f = 1.30s, active f29..f41 -> [0.37..0.53])
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "HeavyWideSlash",
                archetype = NpcAttackArchetype.HorizontalSlash,
                handlingStyle = NpcWeaponHandlingStyle.OneHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 1.15f,
                maxRange = 3.35f,
                idealRange = 2.35f,
                cooldownSec = 1.80f,
                selectionWeight = 1.25f,
                anticipationSec = 0.48f,
                activeSec = 0.20f,
                recoverySec = 0.62f,
                dodgeWindowLeadSec = 0.24f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.37f,
                        endNorm01 = 0.54f,
                        dodgeLeadNorm01 = 0.18f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.05f,
                        cameraHitShake = 0.052f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = false
                    }
                },
                lungeDistance = 1.05f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.32f, 0.06f),
                    new Keyframe(0.50f, 0.88f),
                    new Keyframe(0.68f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 240f,
                trackingCutoffNormOfAnticipation = 0.72f,
                bladeHitRadius = 0.44f,
                fallbackMeleeReach = 2.35f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = false,
                cameraHitShake = 0.052f
            });

            // 2. 1H Fast Aggressive 2-Hit Cross Combo (90f = 1.50s: Hit 1 f19..f28, Hit 2 f47..f57)
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "ChainedCrossCombo",
                archetype = NpcAttackArchetype.HorizontalSlash,
                handlingStyle = NpcWeaponHandlingStyle.OneHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 1.20f,
                maxRange = 3.55f,
                idealRange = 2.45f,
                cooldownSec = 2.65f,
                selectionWeight = 1.20f,
                anticipationSec = 0.32f,
                activeSec = 0.64f,
                recoverySec = 0.54f,
                dodgeWindowLeadSec = 0.22f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.21f,
                        endNorm01 = 0.32f,
                        dodgeLeadNorm01 = 0.14f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.0f,
                        cameraHitShake = 0.042f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = false
                    },
                    new()
                    {
                        startNorm01 = 0.52f,
                        endNorm01 = 0.64f,
                        dodgeLeadNorm01 = 0.14f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.08f,
                        cameraHitShake = 0.056f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true
                    }
                },
                lungeDistance = 1.60f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.18f, 0.08f),
                    new Keyframe(0.32f, 0.45f),
                    new Keyframe(0.45f, 0.50f),
                    new Keyframe(0.62f, 0.96f),
                    new Keyframe(0.76f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 250f,
                trackingCutoffNormOfAnticipation = 0.78f,
                bladeHitRadius = 0.42f,
                fallbackMeleeReach = 2.40f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = false,
                cameraHitShake = 0.048f
            });

            // 3. 1H Gap-Closing Lunging Piercer (80f = 1.33s, active f30..f43 -> [0.37..0.54])
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "LungingPiercer",
                archetype = NpcAttackArchetype.LungingThrust,
                handlingStyle = NpcWeaponHandlingStyle.OneHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 3.15f,
                maxRange = 6.20f,
                idealRange = 4.65f,
                cooldownSec = 3.40f,
                selectionWeight = 1.35f,
                anticipationSec = 0.50f,
                activeSec = 0.22f,
                recoverySec = 0.61f,
                dodgeWindowLeadSec = 0.25f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.37f,
                        endNorm01 = 0.54f,
                        dodgeLeadNorm01 = 0.18f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 0.95f,
                        cameraHitShake = 0.056f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = false
                    }
                },
                lungeDistance = 2.95f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.34f, 0.04f),
                    new Keyframe(0.52f, 0.94f),
                    new Keyframe(0.68f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 240f,
                trackingCutoffNormOfAnticipation = 0.76f,
                bladeHitRadius = 0.40f,
                fallbackMeleeReach = 2.75f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = false,
                cameraHitShake = 0.056f
            });

            // 4. 2H Weighty Overhead Breaker Slam (96f = 1.60s, active slam f39..f49 -> [0.40..0.52])
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "TwoHandedOverheadBreaker",
                archetype = NpcAttackArchetype.OverheadCleave,
                handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = true,
                minRange = 1.30f,
                maxRange = 3.80f,
                idealRange = 2.65f,
                cooldownSec = 2.90f,
                selectionWeight = 1.30f,
                anticipationSec = 0.64f,
                activeSec = 0.20f,
                recoverySec = 0.76f,
                dodgeWindowLeadSec = 0.28f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.40f,
                        endNorm01 = 0.53f,
                        dodgeLeadNorm01 = 0.18f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.18f,
                        cameraHitShake = 0.074f,
                        requiresDodgeDisplacement = true,
                        preferMirrorDodge = true
                    }
                },
                lungeDistance = 1.35f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.36f, 0.02f),
                    new Keyframe(0.52f, 0.95f),
                    new Keyframe(0.64f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 205f,
                trackingCutoffNormOfAnticipation = 0.68f,
                deflectability = IncomingAttackDeflectability.HeavyDeflectable,
                bladeHitRadius = 0.48f,
                fallbackMeleeReach = 2.55f,
                requiresDodgeDisplacement = true,
                preferMirrorDodge = true,
                cameraHitShake = 0.074f
            });

            // 5. Special Ability: 2H 360-Degree Full-Body Whirlwind Cleave (112f = 1.87s, 2 sweeping arcs f43..f54 & f57..f69)
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "Special_WhirlwindCleave",
                archetype = NpcAttackArchetype.ChargedSpinCleave,
                handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                isSpecialAbility = true,
                useTwoHandedGripIk = true,
                minRange = 1.85f,
                maxRange = 5.40f,
                idealRange = 3.65f,
                cooldownSec = 6.80f,
                selectionWeight = 1.05f,
                anticipationSec = 0.70f,
                activeSec = 0.45f,
                recoverySec = 0.72f,
                dodgeWindowLeadSec = 0.30f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.38f,
                        endNorm01 = 0.49f,
                        dodgeLeadNorm01 = 0.16f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.25f,
                        cameraHitShake = 0.064f,
                        requiresDodgeDisplacement = true,
                        preferMirrorDodge = false
                    },
                    new()
                    {
                        startNorm01 = 0.51f,
                        endNorm01 = 0.63f,
                        dodgeLeadNorm01 = 0.12f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.32f,
                        cameraHitShake = 0.088f,
                        requiresDodgeDisplacement = true,
                        preferMirrorDodge = true
                    }
                },
                lungeDistance = 2.45f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.35f, 0.02f),
                    new Keyframe(0.52f, 0.64f),
                    new Keyframe(0.68f, 0.98f),
                    new Keyframe(0.78f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 185f,
                trackingCutoffNormOfAnticipation = 0.64f,
                deflectability = IncomingAttackDeflectability.PerilousUndeflectable,
                bladeHitRadius = 0.56f,
                fallbackMeleeReach = 2.85f,
                requiresDodgeDisplacement = true,
                preferMirrorDodge = true,
                cameraHitShake = 0.088f
            });

            // 6. Dual-Wield Coordinated 3-Beat Twin Cross Flurry (104f = 1.73s: Left hook -> Right chop -> Twin X-Rend)
            attacks.Add(new NpcAttackDefinition
            {
                attackId = "DualWieldTwinCrossFlurry",
                archetype = NpcAttackArchetype.HorizontalSlash,
                handlingStyle = NpcWeaponHandlingStyle.DualWield,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 1.15f,
                maxRange = 4.20f,
                idealRange = 2.75f,
                cooldownSec = 2.40f,
                selectionWeight = 1.80f,
                anticipationSec = 0.25f,
                activeSec = 1.05f,
                recoverySec = 0.43f,
                dodgeWindowLeadSec = 0.22f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.15f,
                        endNorm01 = 0.24f,
                        dodgeLeadNorm01 = 0.12f,
                        hitHand = NpcHitHand.LeftHand,
                        hitRadiusScale = 0.95f,
                        cameraHitShake = 0.036f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true
                    },
                    new()
                    {
                        startNorm01 = 0.35f,
                        endNorm01 = 0.44f,
                        dodgeLeadNorm01 = 0.11f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.05f,
                        cameraHitShake = 0.048f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = false
                    },
                    new()
                    {
                        startNorm01 = 0.65f,
                        endNorm01 = 0.76f,
                        dodgeLeadNorm01 = 0.15f,
                        hitHand = NpcHitHand.BothHands,
                        hitRadiusScale = 1.20f,
                        cameraHitShake = 0.078f,
                        requiresDodgeDisplacement = true,
                        preferMirrorDodge = false
                    }
                },
                lungeDistance = 2.15f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.14f, 0.05f),
                    new Keyframe(0.26f, 0.28f),
                    new Keyframe(0.46f, 0.52f),
                    new Keyframe(0.62f, 0.54f),
                    new Keyframe(0.76f, 0.98f),
                    new Keyframe(0.86f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 260f,
                trackingCutoffNormOfAnticipation = 0.80f,
                bladeHitRadius = 0.42f,
                fallbackMeleeReach = 2.45f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = false,
                cameraHitShake = 0.068f
            });
        }

        public static HumanoidNpcCombatConfig CreateRuntimeDefault()
        {
            HumanoidNpcCombatConfig cfg = CreateInstance<HumanoidNpcCombatConfig>();
            cfg.name = "RuntimeDefaultHumanoidNpcConfig";
            cfg.PopulateDefaultSparringMoveset();
            return cfg;
        }
    }
}
