using System;
using System.Collections.Generic;
using EtherealStar.Combat;
using EtherealStar.Vfx;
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

    public enum NpcAttackFacingRequirement
    {
        FrontOnly = 0,
        RearOrFlank = 1,
        AnyAngle = 2
    }

    /// <summary>
    /// Sekiro TAE Type=224 style normalized turn-tracking window. Outside active windows
    /// (such as during the live blade swing &amp; zanshin recovery), yaw tracking locks to 0 deg/s
    /// so well-timed dodges and parries remain fair and readable.
    /// </summary>
    [Serializable]
    public sealed class NpcTurnTrackingWindow
    {
        [Range(0f, 1f)] public float startNorm01 = 0f;
        [Range(0f, 1f)] public float endNorm01 = 0.28f;
        [Min(0f)] public float turnRateDegPerSec = 360f;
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

        [Header("Optional Per-Hit Slash VFX Override (Multi-Hit Attacks)")]
        [Tooltip("When >= 0, triggers an independent Main Swing Slash synced to this strike window.")]
        [Range(-1f, 0.95f)] public float slashStartNorm01 = -1f;
        public bool overrideSlashSweepDirection;
        public bool slashSweepClockwise = true;
        [Min(0.5f)] public float slashRadiusScale = 1.0f;
        public Vector3 slashLocalOriginOffset;
        public Vector3 slashLocalPlaneEuler;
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

        [Header("Rear-Target Response (Sekiro AI_DIR_TYPE_B)")]
        [Tooltip("Minimum angle off forward (degrees) treated as the rear/flank zone eligible for turnaround attacks.")]
        [Range(75f, 150f)] public float rearAttackMinAngleDeg = 95f;
        [Tooltip("Minimum reaction delay (sec) before committing a turnaround attack once an engaged player slips behind.")]
        [Min(0.06f)] public float rearAttackDecisionMinSec = 0.10f;
        [Tooltip("Maximum reaction delay (sec) before committing a turnaround attack once an engaged player slips behind.")]
        [Min(0.08f)] public float rearAttackDecisionMaxSec = 0.18f;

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
        public string attackId = "AnimeInwardSlash";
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
        [Tooltip("Cumulative normalized lunge displacement over normalized action time [0..1].")]
        public AnimationCurve displacementCurve = CreateDefaultLungeCurve();
        [Tooltip("Allows negative displacementCurve deltas (e.g. a coiled back-step wind-up before a rocket lunge).")]
        public bool allowSignedDisplacement;
        [Tooltip("Degrees/sec target tracking allowed during early windup (locks direction before release).")]
        [Min(0f)] public float windupTurnTrackingDeg = 220f;
        [Range(0.2f, 0.95f)] public float trackingCutoffNormOfAnticipation = 0.72f;

        [Header("Facing Zone & Sekiro TAE Turn-Tracking Windows")]
        [Tooltip("Determines whether this attack fires only when facing the target, only when the target is behind/flanking, or at any angle.")]
        public NpcAttackFacingRequirement facingRequirement = NpcAttackFacingRequirement.FrontOnly;
        [Range(0f, 180f)] public float minRelativeAngleDeg = 0f;
        [Range(15f, 180f)] public float maxRelativeAngleDeg = 36f;
        [Tooltip("Optional Sekiro TAE Type=224 normalized turn-speed intervals. When non-empty, replaces legacy tracking cutoff and locks yaw strictly to 0 deg/s outside listed windows.")]
        public List<NpcTurnTrackingWindow> turnTrackingWindows = new();
        [Tooltip("When the target starts directly behind (>= 145 deg), force clockwise (+1) pivot rotation to match right-shoulder turnaround choreography.")]
        public bool preferClockwiseTurnOnDirectRear = false;

        [Header("Contact & Threat Properties")]
        [Tooltip("Controls Sekiro parry interaction: normal deflect, heavy posture deflect, or undeflectable perilous strike.")]
        public IncomingAttackDeflectability deflectability = IncomingAttackDeflectability.Deflectable;
        [Min(0.03f)] public float bladeHitRadius = 0.10f;
        [Min(0.5f)] public float fallbackMeleeReach = 2.30f;
        public bool requiresDodgeDisplacement;
        public bool preferMirrorDodge;
        [Range(0f, 0.2f)] public float cameraHitShake = 0.048f;

        [Header("Full-Body Humanoid Animation Clip")]
        [Tooltip("Full-body Unity Humanoid AnimationClip driving hips, footwork, torso weight, and weapon momentum.")]
        public AnimationClip overrideClip;
        [Tooltip("If overrideClip has authored root motion, consume OnAnimatorMove deltas through HumanoidNpcMotor.")]
        public bool useRootMotionWhenClipAssigned;

        [Header("Anime Squash, Stretch & Tension")]
        [Tooltip("Enables solid-bodied anime wind-up squash, tension tremble, active whip stretch, and catch bounce.")]
        public bool enableAnimeSquashStretch = true;
        [Range(0.90f, 1.00f)] public float windupSquashY = 0.92f;
        [Range(0f, 3.0f)] public float windupTrembleDeg = 1.75f;
        [Range(1.00f, 1.08f)] public float swingStretchBodyY = 1.055f;
        [Range(1.00f, 1.12f)] public float swingStretchArmLength = 1.11f;
        [Range(0.90f, 1.00f)] public float catchSquashY = 0.94f;

        [Header("Sword Slash Arc VFX")]
        [Tooltip("Triggers the character-local Main Swing Slash synchronized to the explosive swing beat.")]
        public bool enableSwordSlashVfx = true;
        [Tooltip("Triggers the isolated straight Hit-Confirmed impact line when the blade genuinely lands a hit.")]
        public bool enableHitConfirmedSlashVfx = true;
        public SwordSlashVfxPreset slashVfxPreset;
        [Tooltip("Character-local directional motion profile matching the authored attack swing trajectory.")]
        public SwordSlashDirectionProfile slashDirectionProfile = SwordSlashDirectionProfile.Horizontal;
        [Tooltip("Mirrors sweep direction & tilt for opposite-handed or combo-reversed swings.")]
        public bool slashMirrorDirection = false;
        [Range(0.05f, 0.85f)] public float slashStartNorm01 = 0.415f;
        [Range(0.12f, 1.50f)] public float slashDurationSec = 0.22f;
        [Range(0.75f, 3.60f)] public float slashRadius = 1.65f;
        public bool slashSweepClockwise = true;
        public Vector3 slashLocalOriginOffset = new(0.06f, 1.16f, 0.26f);
        public Vector3 slashLocalPlaneEuler = new(2f, 4f, 4f);

        [Header("Stylized Swing Smear (Optional — Disabled on CombatDummy in Favor of Speed Lines)")]
        [Tooltip("Enables Pixel_Pass stylized swing smear strictly on the swinging arm/hand and equipped sword during active swing bursts; body/head/legs stay 100% sharp and smear resets to 0 during wind-ups & zanshin holds.")]
        public bool enableAttackMotionBlur = false;
        [Range(0.25f, 1.75f)] public float motionBlurIntensity = 0.95f;
        [Range(0.005f, 0.08f)] public float motionBlurLeadNorm01 = 0.015f;
        [Range(0.01f, 0.12f)] public float motionBlurTailNorm01 = 0.045f;
        public bool motionBlurEnableArmSmear = true;
        public bool motionBlurEnableSwordSmear = true;

        [Header("Anime Speed Lines VFX (Sharp Mesh + Dual-Polarity Speed Needles)")]
        [Tooltip("Streams crisp white & #0b0b10 dark ink anime speed lines along fast weapon sweeps and body blitz corridors without warping the 3D character or sword mesh.")]
        public bool enableAttackSpeedLines = false;
        [Range(0.25f, 2.20f)] public float speedLinesIntensity = 1.15f;
        [Range(0.005f, 0.08f)] public float speedLinesLeadNorm01 = 0.015f;
        [Range(0.01f, 0.12f)] public float speedLinesTailNorm01 = 0.035f;
        [Tooltip("When true, streams dense full-body linear speed-blitz corridor needles in addition to blade-tip streaks.")]
        public bool speedLinesIsBlitzRush = false;

        [Header("Speed-Blitz Ground Break VFX (Excavated Furrow + 3D Lifted Floor Slabs)")]
        [Tooltip("Rips open an excavated ground furrow, paired opaque 3D lifted ground slabs, and flying chiseled rock chunks along high-speed blitz dashes.")]
        public bool enableBlitzGroundBreak = false;
        [Range(0f, 1f)] public float blitzGroundBreakStartNorm01 = 35f / 102f;
        [Range(0f, 1f)] public float blitzGroundBreakEndNorm01 = 53f / 102f;
        [Range(0.5f, 3.5f)] public float blitzGroundBreakWidth = 1.52f;
        [Range(0.10f, 0.65f)] public float blitzGroundBreakSlabHeight = 0.28f;

        [Header("Wind Piercing Thrust VFX (Multi-Layer Wind Wavefront + Voronoi Floor Fracture)")]
        [Tooltip("Triggers the 4-beat multi-layer Piercing Wind Thrust VFX (foot surface gust & spiral intake, volumetric 3-track wind ribbons, traveling vortex rings, curving air trails, flush Voronoi floor fracture, subtle flying ground chunks, restrained skid scuffs, and lingering mist) synchronized to a speed-blitz thrust.")]
        public bool enableWindThrustVfx = false;
        [Range(0f, 1f)] public float windThrustTriggerNorm01 = 30.2f / 102f;
        [Range(0.5f, 2.0f)] public float windThrustScale = 1.05f;
        [Range(0f, 0.30f)] public float windThrustLaunchShake = 0.11f;

        [Header("2D-Strip-to-3D Anime Radial Wind Wave VFX (Takeoff Mach Cone & Landing Brake)")]
        [Tooltip("Triggers an explosive vertical pure-white 3D Mach shock cone (leading lip +blitzDir, flared skirt -blitzDir) on blitz takeoff.")]
        public bool enableTakeoffRadialWindWave = false;
        [Range(0f, 1f)] public float takeoffRadialWindWaveNorm01 = 35.5f / 102f;
        [Range(0.4f, 2.5f)] public float takeoffRadialWindWaveXzScale = 1.12f;
        [Range(0.3f, 2.0f)] public float takeoffRadialWindWaveYScale = 1.00f;

        [Tooltip("Triggers a sleek compact aerodynamic 3D brake shock collar when the actor slams down and halts the blitz.")]
        public bool enableLandingRadialWindWave = false;
        [Range(0f, 1f)] public float landingRadialWindWaveNorm01 = 49.5f / 102f;
        [Range(0.3f, 2.0f)] public float landingRadialWindWaveXzScale = 0.66f;
        [Range(0.25f, 1.5f)] public float landingRadialWindWaveYScale = 0.68f;

        [Header("Speed-Blitz Localized Directional Blur & Spiky Mesh Smear")]
        [Tooltip("Drives SpeedBlitzSmearDriver (spiky velocity-extruded trailing smear + 4 directional blur echoes) during supersonic dash travel.")]
        public bool enableSpeedBlitzSmear = false;
        [Range(0f, 1f)] public float speedBlitzSmearStartNorm01 = 35.5f / 102f;
        [Range(0f, 1f)] public float speedBlitzSmearEndNorm01 = 48.5f / 102f;
        [Range(0.6f, 3.2f)] public float speedBlitzSmearLength = 2.05f;
        [Range(0.35f, 1.6f)] public float speedBlitzSmearIntensity = 1.00f;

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

            // Dedicated 2H Odachi Greatsword sparring moveset:
            //   1. DoubleSpinSlash     (144f = 2.40s @ 60fps): close-to-mid soaring 720-degree double cleave.
            //   2. ChargedPierce       (102f = 1.70s @ 60fps): readable grounded 2H rail-lance coil (zero slide)
            //      -> airborne speed-blitz jousting dash -> drop-in full-extension contact impale -> 2H flourish.
            //   3. TurnaroundBackSlash ( 96f = 1.60s @ 60fps): Sekiro-inspired rear/flank turnaround 2H horizontal cleave.
            // Previous 1H AnimeInwardSlash remains intentionally disabled from the active sparring roster.
            attacks.Add(CreateDoubleSpinSlashDefinition());
            attacks.Add(CreateChargedPierceDefinition());
            attacks.Add(CreateTurnaroundBackSlashDefinition());
        }

        public static NpcAttackDefinition CreateAnimeInwardSlashDefinition()
        {
            return new NpcAttackDefinition
            {
                attackId = "AnimeInwardSlash",
                archetype = NpcAttackArchetype.HorizontalSlash,
                handlingStyle = NpcWeaponHandlingStyle.OneHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 1.10f,
                maxRange = 4.60f,
                idealRange = 2.65f,
                cooldownSec = 1.55f,
                selectionWeight = 1.50f,
                anticipationSec = 0.56f,
                activeSec = 0.14f,
                recoverySec = 0.60f,
                dodgeWindowLeadSec = 0.27f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.43f,
                        endNorm01 = 0.54f,
                        dodgeLeadNorm01 = 0.21f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.0f,
                        cameraHitShake = 0.068f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true
                    }
                },
                lungeDistance = 1.40f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.20f, 0.04f),
                    new Keyframe(0.41f, 0.06f),
                    new Keyframe(0.55f, 0.96f),
                    new Keyframe(0.64f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 240f,
                trackingCutoffNormOfAnticipation = 0.72f,
                deflectability = IncomingAttackDeflectability.Deflectable,
                bladeHitRadius = 0.105f,
                fallbackMeleeReach = 2.55f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = true,
                cameraHitShake = 0.068f,
                enableAnimeSquashStretch = true,
                windupSquashY = 0.92f,
                windupTrembleDeg = 1.75f,
                swingStretchBodyY = 1.055f,
                swingStretchArmLength = 1.11f,
                catchSquashY = 0.94f,
                enableSwordSlashVfx = true,
                slashDirectionProfile = SwordSlashDirectionProfile.Horizontal,
                slashMirrorDirection = false,
                slashStartNorm01 = 0.415f,
                slashDurationSec = 0.22f,
                slashRadius = 1.65f,
                slashSweepClockwise = true,
                slashLocalOriginOffset = new Vector3(0.06f, 1.16f, 0.26f),
                slashLocalPlaneEuler = new Vector3(2f, 4f, 4f)
            };
        }

        public static NpcAttackDefinition CreateDoubleSpinSlashDefinition()
        {
            return new NpcAttackDefinition
            {
                attackId = "DoubleSpinSlash",
                archetype = NpcAttackArchetype.ChargedSpinCleave,
                handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                minRange = 1.40f,
                maxRange = 6.20f,
                idealRange = 3.60f,
                cooldownSec = 2.40f,
                selectionWeight = 1.50f,
                anticipationSec = 0.533f,
                activeSec = 0.834f,
                recoverySec = 1.033f,
                dodgeWindowLeadSec = 0.24f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 0.222f,
                        endNorm01 = 0.278f,
                        dodgeLeadNorm01 = 0.11f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.05f,
                        cameraHitShake = 0.058f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true,
                        slashStartNorm01 = 0.215f,
                        overrideSlashSweepDirection = true,
                        slashSweepClockwise = true,
                        slashRadiusScale = 1.04f,
                        slashLocalOriginOffset = new Vector3(0.00f, 1.32f, 0.35f),
                        slashLocalPlaneEuler = new Vector3(-12f, 0f, 14f)
                    },
                    new()
                    {
                        startNorm01 = 0.514f,
                        endNorm01 = 0.569f,
                        dodgeLeadNorm01 = 0.12f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.10f,
                        cameraHitShake = 0.088f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true,
                        slashStartNorm01 = 0.507f,
                        overrideSlashSweepDirection = true,
                        slashSweepClockwise = true,
                        slashRadiusScale = 1.15f,
                        slashLocalOriginOffset = new Vector3(0.00f, 0.78f, 0.44f),
                        slashLocalPlaneEuler = new Vector3(4f, 0f, -5f)
                    }
                },
                lungeDistance = 4.20f,
                displacementCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.21f, 0.28f),
                    new Keyframe(0.28f, 0.48f),
                    new Keyframe(0.49f, 0.74f),
                    new Keyframe(0.57f, 0.96f),
                    new Keyframe(0.68f, 1.00f),
                    new Keyframe(1.00f, 1.00f)),
                windupTurnTrackingDeg = 300f,
                trackingCutoffNormOfAnticipation = 0.94f,
                deflectability = IncomingAttackDeflectability.Deflectable,
                bladeHitRadius = 0.115f,
                fallbackMeleeReach = 3.25f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = true,
                cameraHitShake = 0.088f,
                enableAnimeSquashStretch = false,
                windupSquashY = 1.00f,
                windupTrembleDeg = 0.00f,
                swingStretchBodyY = 1.00f,
                swingStretchArmLength = 1.00f,
                catchSquashY = 1.00f,
                enableSwordSlashVfx = true,
                slashDirectionProfile = SwordSlashDirectionProfile.Horizontal,
                slashMirrorDirection = false,
                slashStartNorm01 = 0.215f,
                slashDurationSec = 0.24f,
                slashRadius = 2.25f,
                slashSweepClockwise = true,
                slashLocalOriginOffset = new Vector3(0.00f, 1.24f, 0.36f),
                slashLocalPlaneEuler = new Vector3(-8f, 0f, 8f),
                enableAttackMotionBlur = false,
                motionBlurIntensity = 0.98f,
                motionBlurLeadNorm01 = 0.014f,
                motionBlurTailNorm01 = 0.042f,
                motionBlurEnableArmSmear = false,
                motionBlurEnableSwordSmear = false,
                enableAttackSpeedLines = true,
                speedLinesIntensity = 1.15f,
                speedLinesLeadNorm01 = 0.014f,
                speedLinesTailNorm01 = 0.040f,
                speedLinesIsBlitzRush = false,
                enableBlitzGroundBreak = false
            };
        }

        public static NpcAttackDefinition CreateChargedPierceDefinition()
        {
            // 102f (1.700s @ 60fps) stylized 2H speed-blitz pierce — ZERO floor sliding:
            //   - f0..f12  : crisp back-step recoil (-0.56 m) while Right boot actually lifts & steps back
            //   - f12..f34 : 0.00 m/s ROCK-SOLID locked feet through the entire readable 0.37s wind-up coil!
            //   - f37..f49 : ~43 m/s blinding airborne blitz (+8.60 m strictly while visibly mid-air in dash pose!)
            //   - f49..f54 : crisp 0.42 m landing dig-in stop as lead boot stomps flat & arms blast into contact impale
            //   - f54..f102: 0.00 m/s DEAD-ZERO movement through impale hold & grounded 2H flourish reset!
            AnimationCurve surgeCurve = new(
                new Keyframe(0.000f,  0.000f, 0f,    0f),
                new Keyframe(0.118f, -0.060f, 0f,    0f),    // f12: crisp back-step recoil (-0.56 m) while Right foot steps
                new Keyframe(0.333f, -0.060f, 0f,    0f),    // f34: ZERO sliding during readable wind-up coil hold!
                new Keyframe(0.363f,  0.040f, 5.2f,  9.2f),  // f37: explosive takeoff push-off into airborne dash!
                new Keyframe(0.480f,  0.955f, 7.6f,  1.8f),  // f49: +8.60 m blazing airborne blitz STRICTLY while mid-air!
                new Keyframe(0.529f,  1.000f, 0.25f, 0f),    // f54: crisp 0.42 m boot-dig stop on contact slam (+9.40 m net)
                new Keyframe(1.000f,  1.000f, 0f,    0f));   // f102: ZERO sliding during impale hold & 2H flourish reset!

            return new NpcAttackDefinition
            {
                attackId = "ChargedPierce",
                archetype = NpcAttackArchetype.LungingThrust,
                handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                isSpecialAbility = true,
                useTwoHandedGripIk = false,
                minRange = 3.80f,
                maxRange = 13.00f,
                idealRange = 8.20f,
                cooldownSec = 2.90f,
                selectionWeight = 1.65f,
                anticipationSec = 0.583f,  // f0..f35 @ 60fps (clear, readable 0.58s coiled rail-lance telegraph!)
                activeSec = 0.350f,        // f35..f56 @ 60fps (21f active across ENTIRE airborne blitz dash + contact impale punch!)
                recoverySec = 0.767f,      // f56..f102 @ 60fps (held impale lock + grounded diagonal flourish)
                dodgeWindowLeadSec = 0.26f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 35f / 102f,
                        endNorm01 = 56f / 102f,
                        dodgeLeadNorm01 = 0.16f,
                        hitHand = NpcHitHand.BothHands,
                        hitRadiusScale = 1.18f,
                        cameraHitShake = 0.120f,
                        requiresDodgeDisplacement = true,
                        preferMirrorDodge = false,
                        slashStartNorm01 = -1f
                    }
                },
                lungeDistance = 9.40f,
                displacementCurve = surgeCurve,
                allowSignedDisplacement = true,
                windupTurnTrackingDeg = 360f,
                trackingCutoffNormOfAnticipation = 0.88f,
                deflectability = IncomingAttackDeflectability.HeavyDeflectable,
                bladeHitRadius = 0.130f,
                fallbackMeleeReach = 3.75f,
                requiresDodgeDisplacement = true,
                preferMirrorDodge = false,
                cameraHitShake = 0.120f,
                enableAnimeSquashStretch = false,
                windupSquashY = 1.00f,
                windupTrembleDeg = 0.00f,
                swingStretchBodyY = 1.00f,
                swingStretchArmLength = 1.00f,
                catchSquashY = 1.00f,
                enableSwordSlashVfx = false,
                enableHitConfirmedSlashVfx = true,
                enableAttackMotionBlur = false,
                motionBlurIntensity = 0.95f,
                motionBlurLeadNorm01 = 0.020f,
                motionBlurTailNorm01 = 0.015f,
                motionBlurEnableArmSmear = false,
                motionBlurEnableSwordSmear = false,
                enableAttackSpeedLines = true,
                speedLinesIntensity = 1.38f,
                speedLinesLeadNorm01 = 0.015f,
                speedLinesTailNorm01 = 0.025f,
                speedLinesIsBlitzRush = true,
                enableBlitzGroundBreak = false,
                blitzGroundBreakStartNorm01 = 35f / 102f,
                blitzGroundBreakEndNorm01 = 53f / 102f,
                blitzGroundBreakWidth = 1.54f,
                blitzGroundBreakSlabHeight = 0.28f,
                enableWindThrustVfx = true,
                windThrustTriggerNorm01 = 30.2f / 102f,
                windThrustScale = 1.05f,
                windThrustLaunchShake = 0.11f,
                enableTakeoffRadialWindWave = true,
                takeoffRadialWindWaveNorm01 = 35.5f / 102f,
                takeoffRadialWindWaveXzScale = 1.12f,
                takeoffRadialWindWaveYScale = 1.00f,
                enableLandingRadialWindWave = true,
                landingRadialWindWaveNorm01 = 49.5f / 102f,
                landingRadialWindWaveXzScale = 0.66f,
                landingRadialWindWaveYScale = 0.68f,
                enableSpeedBlitzSmear = true,
                speedBlitzSmearStartNorm01 = 35.5f / 102f,
                speedBlitzSmearEndNorm01 = 48.5f / 102f,
                speedBlitzSmearLength = 2.05f,
                speedBlitzSmearIntensity = 1.00f
            };
        }

        public static NpcAttackDefinition CreateTurnaroundBackSlashDefinition()
        {
            // 96f (1.600s @ 60fps) Sekiro Owl 3028 / Isshin 3076 inspired 2H Odachi rear-punish cleave:
            //   - f0..f8   : crisp shoulder-check drop & left-flank coil (140 deg/s start pivot)
            //   - f8..f27.5: rapid 540 deg/s turnaround pivot onto rear target (clockwise when directly behind)
            //   - f28..f38 : motor yaw HARD-LOCKS to 0 deg/s while 2H Odachi rips a 215-deg horizontal cleave!
            //   - f38..f96 : grounded crouched zanshin punish window + 1-foot-at-a-time 2H guard reset (0 m/s slide)
            AnimationCurve stepInCurve = new(
                new Keyframe(0.000f, 0.000f, 0f, 0f),
                new Keyframe(15f / 96f, 0.050f, 0.25f, 0.55f),
                new Keyframe(27f / 96f, 0.550f, 2.40f, 2.80f),
                new Keyframe(36f / 96f, 0.960f, 1.40f, 0.35f),
                new Keyframe(42f / 96f, 1.000f, 0.10f, 0f),
                new Keyframe(1.000f, 1.000f, 0f, 0f));

            return new NpcAttackDefinition
            {
                attackId = "TurnaroundBackSlash",
                archetype = NpcAttackArchetype.HorizontalSlash,
                handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                isSpecialAbility = false,
                useTwoHandedGripIk = false,
                facingRequirement = NpcAttackFacingRequirement.RearOrFlank,
                minRelativeAngleDeg = 95f,
                maxRelativeAngleDeg = 180f,
                preferClockwiseTurnOnDirectRear = true,
                minRange = 0.85f,
                maxRange = 4.65f,
                idealRange = 2.40f,
                cooldownSec = 2.05f,
                selectionWeight = 2.20f,
                anticipationSec = 28f / 60f,  // 0.467s (f0..f28 @ 60fps)
                activeSec = 10f / 60f,        // 0.167s (f28..f38 @ 60fps)
                recoverySec = 58f / 60f,      // 0.967s (f38..f96 @ 60fps)
                dodgeWindowLeadSec = 0.23f,
                hitWindows = new List<NpcHitWindow>
                {
                    new()
                    {
                        startNorm01 = 28f / 96f,
                        endNorm01 = 38f / 96f,
                        dodgeLeadNorm01 = 0.145f,
                        hitHand = NpcHitHand.RightHand,
                        hitRadiusScale = 1.12f,
                        cameraHitShake = 0.082f,
                        requiresDodgeDisplacement = false,
                        preferMirrorDodge = true,
                        slashStartNorm01 = 27.5f / 96f,
                        overrideSlashSweepDirection = true,
                        slashSweepClockwise = true,
                        slashRadiusScale = 1.0f,
                        slashLocalOriginOffset = new Vector3(0.00f, 0.94f, 0.36f),
                        slashLocalPlaneEuler = new Vector3(2f, 0f, -3f)
                    }
                },
                turnTrackingWindows = new List<NpcTurnTrackingWindow>
                {
                    new() { startNorm01 = 0.000f, endNorm01 = 8f / 96f, turnRateDegPerSec = 140f },
                    new() { startNorm01 = 8f / 96f, endNorm01 = 27.5f / 96f, turnRateDegPerSec = 540f }
                },
                lungeDistance = 0.95f,
                displacementCurve = stepInCurve,
                allowSignedDisplacement = false,
                windupTurnTrackingDeg = 540f,
                trackingCutoffNormOfAnticipation = 0.96f,
                deflectability = IncomingAttackDeflectability.Deflectable,
                bladeHitRadius = 0.115f,
                fallbackMeleeReach = 3.15f,
                requiresDodgeDisplacement = false,
                preferMirrorDodge = true,
                cameraHitShake = 0.082f,
                enableAnimeSquashStretch = false,
                windupSquashY = 1.00f,
                windupTrembleDeg = 0.00f,
                swingStretchBodyY = 1.00f,
                swingStretchArmLength = 1.00f,
                catchSquashY = 1.00f,
                enableSwordSlashVfx = true,
                enableHitConfirmedSlashVfx = true,
                slashDirectionProfile = SwordSlashDirectionProfile.Horizontal,
                slashMirrorDirection = false,
                slashStartNorm01 = 27.5f / 96f,
                slashDurationSec = 0.24f,
                slashRadius = 2.45f,
                slashSweepClockwise = true,
                slashLocalOriginOffset = new Vector3(0.00f, 0.94f, 0.36f),
                slashLocalPlaneEuler = new Vector3(2f, 0f, -3f),
                enableAttackMotionBlur = false,
                motionBlurIntensity = 0.95f,
                motionBlurLeadNorm01 = 0.015f,
                motionBlurTailNorm01 = 0.040f,
                motionBlurEnableArmSmear = false,
                motionBlurEnableSwordSmear = false,
                enableAttackSpeedLines = true,
                speedLinesIntensity = 1.22f,
                speedLinesLeadNorm01 = 0.015f,
                speedLinesTailNorm01 = 0.035f,
                speedLinesIsBlitzRush = false,
                enableBlitzGroundBreak = false
            };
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
