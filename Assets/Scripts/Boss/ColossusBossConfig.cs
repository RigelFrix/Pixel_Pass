using UnityEngine;

namespace Niko.Boss
{
    public enum ColossusBossMode
    {
        Auto,
        Idle,
        Run,
        Punch,
    }

    public enum RegentAttack { HighSweep, RiftStomp, OverheadSlam, ReturnSweep, DiagonalRake }
    public enum RegentDrill { Mixed, HighOnly, StompOnly, SlamOnly, DoubleSweep, ReturnOnly, RakeOnly }

    public enum ColossusBossState
    {
        Idle,
        Run,
        Punch,
        Stagger,
    }

    /// <summary>
    /// Developer-editable ScriptableObject tuning for the Colossus Boss
    /// and the Ashen Regent dodge drills.
    /// </summary>
    [CreateAssetMenu(menuName = "Niko/Boss/Colossus Boss Config", fileName = "DefaultColossusBossConfig")]
    public sealed class ColossusBossConfig : ScriptableObject
    {
        [Header("Locomotion & Arena Engagement (world-boss.js)")]
        [Tooltip("Lumbering stone-golem pursuit speed (m/s).")]
        public float runSpeed = 3.1f;
        [Tooltip("Melee strike trigger range at 1.0x scale (scales automatically with transform scale).")]
        public float attackRange = 1.89f;
        [Tooltip("Where pursuit stops to strike at 1.0x scale (scales automatically with transform scale).")]
        public float pursuitStopDist = 1.6f;
        [Tooltip("Active combat engagement range around player/spawn at 1.0x scale (scales automatically).")]
        public float engageMaxRange = 14.0f;
        [Tooltip("Arrival tolerance when returning to home spawn (m).")]
        public float homeReturnDist = 0.40f;
        [Tooltip("If false (Elden Ring giant default), the boss plants its feet solidly and does NOT slide forward while attacking.")]
        public bool allowAttackLungeMovement = false;
        [Tooltip("Optional pre-swing forward lunge speed when allowAttackLungeMovement is enabled (m/s).")]
        public float preSwingPushSpeed = 2.6f;
        [Tooltip("Minimum gap maintained during optional pre-swing forward push (m).")]
        public float preSwingStopDist = 1.45f;

        [Header("Giant Rotation & Heavy Weight Feel (Elden Ring Style)")]
        [Tooltip("Max heavy turn-in-place speed during Idle/Alert at 1.0x scale (deg/s; scales heavier as boss scale increases).")]
        [Range(20f, 180f)] public float idleTurnSpeedDeg = 72f;
        [Tooltip("Max turning speed while lumbering in Run pursuit at 1.0x scale (deg/s; scales heavier with boss scale).")]
        [Range(20f, 180f)] public float pursuitTurnSpeedDeg = 82f;
        [Tooltip("Max slow telegraph tracking speed during Hit 1 / Hit 2 wind-up at 1.0x scale (deg/s; active swings lock to 0).")]
        [Range(10f, 120f)] public float windupTurnSpeedDeg = 38f;
        [Tooltip("Max slow drag turn speed during post-combo recovery at 1.0x scale (deg/s).")]
        [Range(5f, 90f)] public float recoveryTurnSpeedDeg = 22f;
        [Tooltip("Rotational inertia acceleration (deg/s^2) so giant turns build weight and decelerate smoothly instead of snapping.")]
        [Range(60f, 600f)] public float yawAccelDegPerSec2 = 220f;
        [Tooltip("Maximum angle off forward (degrees) within which the giant will initiate a new attack combo; beyond this it pivots in place first.")]
        [Range(15f, 90f)] public float attackStartMaxAngleDeg = 42f;
        [Tooltip("Attack animation time scale when scaled to giant size (>= 1.8x) for snappy yet weighty Soulsborne telegraphs.")]
        [Range(0.55f, 1.60f)] public float giantAttackSpeedScale = 1f;
        [Tooltip("Additional speed multiplier applied specifically during active claw swing arcs (Hit 1 & Hit 2) so swings snap through faster while telegraphs stay readable.")]
        [Range(0.80f, 2.00f)] public float swingSpeedMultiplier = 1f;

        [Header("Ashen Regent | Dodge training")]
        [Tooltip("Mixed cycles through five strings. Single drills repeat one attack.")]
        public RegentDrill drill;
        [Min(0.35f)] public float highWindup = 0.44f;
        [Min(0.35f)] public float stompWindup = 0.64f;
        [Min(0.55f)] public float slamWindup = 0.78f;
        [Range(0.3f, 1f)] public float followUpWindupScale = 0.46f;
        [Range(0.08f, 0.35f)] public float dodgeLead = 0.22f;
        [Min(0f)] public float comboCooldown = 0.35f;
        public bool enableSecondHit = true;

        [Header("Contact heights in player world metres")]
        [Range(1.2f, 2f)] public float highHeight = 1.66f;
        [Range(0.18f, 0.55f)] public float clawRadius = 0.36f;

        [Header("Rift Stomp | world metres and seconds")]
        [Range(0.28f, 0.75f)] public float eruptionDelay = 0.40f;
        [Range(0.7f, 1.8f)] public float eruptionRadius = 1.15f;
        [Range(1f, 3f)] public float spikeHeight = 2.15f;
        public Material spikeStone;
        public Material fissureGlow;

        [Header("Hitbox, Lock-On & Impact")]
        public float colliderRadius = 0.85f;
        public float colliderHeight = 2.45f;
        public float lockOnFocusHeight = 1.65f;
        public float hit1CameraShake = 0.25f;
        public float hit2CameraShake = 0.28f;

        [Header("Combat Hit Recoil, Knockback & Stagger")]
        [Tooltip("Maximum grounded knockback distance (meters) on an overwhelming Nuke Punch before armor resistance scales it.")]
        [Min(0f)] public float impactPushbackDistance = 8.2f;
        [Tooltip("Exponential ground-friction damping rate for boss knockback skid (lower = longer, heavier foot-scraping slide).")]
        [Min(1.5f)] public float impactPushbackDecay = 2.65f;
        [Tooltip("Knockback resistance while idle, pursuing, or early windup (0 = full knockback, 1 = immovable).")]
        [Range(0f, 0.95f)] public float idleArmorResistance = 0.12f;
        [Tooltip("Hyper-armor knockback resistance during committed active swings (preserves swing AI while still delivering strong recoil & shove).")]
        [Range(0f, 0.95f)] public float activeSwingArmorResistance = 0.50f;
        [Tooltip("Peak additive torso pitch/twist recoil amplitude (radians).")]
        [Range(0f, 0.85f)] public float recoilTorsoRadians = 0.58f;
        [Tooltip("Peak additive neck/head whip recoil amplitude (radians).")]
        [Range(0f, 1.10f)] public float recoilHeadRadians = 0.80f;
        [Tooltip("Peak additive asymmetric shoulder flare recoil amplitude (radians).")]
        [Range(0f, 0.85f)] public float recoilShoulderRadians = 0.56f;
        [Tooltip("Brief local hit-freeze pause on boss motion when struck solidly (seconds).")]
        [Range(0f, 0.12f)] public float impactHitFreezeSec = 0.055f;
        [Tooltip("Enables the weighty foot-scraping titan stagger animation sample when struck by heavy impacts.")]
        public bool enableHeavyStagger = true;
        [Tooltip("Allows overwhelming confirmed heavy attacks (such as Niko's Nuke Punch) to interrupt and override the boss's active swing pose into heavy stagger.")]
        public bool allowHeavyStaggerInterruptDuringSwing = true;
        [Tooltip("Total duration of the heavy titan skid stagger & balance-recovery animation sample (seconds).")]
        [Range(0.75f, 2.80f)] public float staggerDuration = 1.75f;
        [Tooltip("Minimum combat impact impulse required to overpower the boss's stability into a full heavy stagger.")]
        [Range(0.40f, 1.50f)] public float staggerImpulseThreshold = 0.72f;
        [Tooltip("Overall pose amplitude multiplier for the titan stagger animation sample.")]
        [Range(0.60f, 1.40f)] public float staggerPoseIntensity = 1.08f;
        [Tooltip("Brief combat grace cooldown after recovering from a full stagger before initiating the next combo (seconds).")]
        [Min(0f)] public float staggerRecoveryCooldown = 0.40f;

        [Header("Ground Skidding, Gouge Marks & Lifting Rocks")]
        [Tooltip("Carves heavy creature ground-gouge marks and kicks up rocks/debris from both feet during knockback skids.")]
        public bool enableGroundSkidVfx = true;
        [Tooltip("Minimum horizontal knockback slide speed (m/s) required to carve ground gouges and kick up rocks.")]
        [Range(0.5f, 6.0f)] public float skidMinSpeed = 1.8f;
        [Tooltip("Base ground-gouge trench width per foot at 1.0x scale (meters; scales automatically with boss scale).")]
        [Range(0.18f, 1.20f)] public float skidMarkWidth = 0.58f;
        [Tooltip("Seconds carved ground-gouge trenches remain crisp before fading away.")]
        [Range(0.5f, 8.0f)] public float skidMarkHoldSec = 3.2f;
        [Tooltip("Seconds over which ground-gouge trenches gradually dust away.")]
        [Range(0.5f, 6.0f)] public float skidMarkFadeSec = 2.0f;
        [Tooltip("Peak rocks/clods kicked up per second across both skidding feet at high knockback speed.")]
        [Range(4f, 60f)] public float skidRockSpawnRate = 30f;
        [Tooltip("Scale multiplier for ground-displaced rock chunks and pebbles.")]
        [Range(0.5f, 2.0f)] public float skidRockSizeScale = 1.0f;
        [Tooltip("Upward and forward launch speed scale for kicked-up rocks (m/s).")]
        [Range(2.0f, 12.0f)] public float skidRockLaunchSpeed = 6.2f;

        [Header("Knockback Motion Smear & Streaklines")]
        [Tooltip("Streams character-colored motion smear strands and directional anime streaklines behind the boss during heavy knockback slides.")]
        public bool enableKnockbackSmearAndStreaks = true;
        [Tooltip("Minimum initial knockback push speed (m/s) required to trigger knockback smear & streaklines.")]
        [Range(1.0f, 12.0f)] public float knockbackMotionMinSpeed = 3.5f;
        [Tooltip("Active duration (seconds) of the trailing boss-colored knockback smear strands.")]
        [Range(0.20f, 1.40f)] public float knockbackSmearDuration = 0.74f;
        [Tooltip("Base maximum knockback smear trail length at 1.0x boss scale (meters; scales automatically with giant scale).")]
        [Range(0.8f, 6.0f)] public float knockbackSmearMaxLength = 2.85f;
        [Tooltip("Peak opacity of the trailing boss-colored knockback smear strands.")]
        [Range(0.15f, 1.0f)] public float knockbackSmearOpacity = 0.88f;
        [Tooltip("Enables Mob-Psycho-style camera-silhouette ragged sketched ink & color-fused edge smears without deforming the boss body.")]
        [Range(0f, 1f)] public float knockbackCameraEdgeSketch = 1.0f;
        [Tooltip("Blends the trailing speedlines directly into the boss's actual surface texture & color (0 = pure core/edge tint, 0.88 = seamless body-color blend).")]
        [Range(0f, 1f)] public float knockbackCharacterColorBlend = 0.88f;
        [Tooltip("How darkly the ragged silhouette ink sketches deepen the boss's pigment.")]
        [Range(0f, 1f)] public float knockbackSketchInkMix = 0.74f;
        [Tooltip("Subtle warm kinetic accent strength along inner edge-smear spines.")]
        [Range(0f, 1f)] public float knockbackRimAccentMix = 0.22f;
        [Tooltip("Number of camera-facing directional anime streaklines framing the boss's knockback trajectory.")]
        [Range(3, 18)] public int knockbackStreakLineCount = 14;
        [Tooltip("Maximum lifetime (seconds) of the knockback streaklines trailing behind the sliding boss.")]
        [Range(0.20f, 1.20f)] public float knockbackStreakDuration = 0.68f;
        [Tooltip("Peak opacity of the knockback streaklines.")]
        [Range(0.15f, 1.0f)] public float knockbackStreakOpacity = 0.86f;
        [Tooltip("Warm highlight blend color mixed subtly into the character-matched knockback streak cores.")]
        public Color knockbackStreakCoreColor = new(1.0f, 0.78f, 0.48f, 1f);
        [Tooltip("Dark charcoal ink edge tint blended with the boss's pigment along ragged sketch edges.")]
        public Color knockbackStreakEdgeColor = new(0.08f, 0.06f, 0.07f, 1f);

        [Header("RigelFrix Per-Bone Claw Smear (world-smear.js)")]
        public float smearLagWeight = 6.8f;
        public float smearStretch = 1.48f;
        [Tooltip("Spatial 3D noise scale (RigelFrix 34.0 / 2.65 baked boss scale = 12.8).")]
        public float smearNoiseScale = 12.8f;
        public float smearNoisePower = 2.35f;
        public Color smearSheenColor = new(0.28f, 0.09f, 0.02f, 1f);
    }
}
