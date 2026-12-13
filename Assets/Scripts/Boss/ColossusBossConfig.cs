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

    public enum ColossusBossState
    {
        Idle,
        Run,
        Punch,
    }

    /// <summary>
    /// Developer-editable ScriptableObject tuning for the Colossus Boss
    /// (migrated 1:1 from RigelFrix.github.io world-boss.js + world-boss-anim.js).
    /// </summary>
    [CreateAssetMenu(menuName = "Niko/Boss/Colossus Boss Config", fileName = "DefaultColossusBossConfig")]
    public sealed class ColossusBossConfig : ScriptableObject
    {
        [Header("Locomotion & Arena Engagement (world-boss.js)")]
        [Tooltip("Lumbering stone-golem pursuit speed (m/s).")]
        public float runSpeed = 3.1f;
        [Tooltip("Melee strike trigger range at 1.0x scale (scales automatically with transform scale).")]
        public float attackRange = 3.65f;
        [Tooltip("Where pursuit stops to strike at 1.0x scale (scales automatically with transform scale).")]
        public float pursuitStopDist = 2.65f;
        [Tooltip("Active combat engagement range around player/spawn at 1.0x scale (scales automatically).")]
        public float engageMaxRange = 14.0f;
        [Tooltip("Arrival tolerance when returning to home spawn (m).")]
        public float homeReturnDist = 0.40f;
        [Tooltip("If false (Elden Ring giant default), the boss plants its feet solidly and does NOT slide forward while attacking.")]
        public bool allowAttackLungeMovement = false;
        [Tooltip("Optional pre-swing forward lunge speed when allowAttackLungeMovement is enabled (m/s).")]
        public float preSwingPushSpeed = 2.6f;
        [Tooltip("Minimum gap maintained during optional pre-swing forward push (m).")]
        public float preSwingStopDist = 2.05f;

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
        [Range(0.55f, 1.60f)] public float giantAttackSpeedScale = 1.05f;
        [Tooltip("Additional speed multiplier applied specifically during active claw swing arcs (Hit 1 & Hit 2) so swings snap through faster while telegraphs stay readable.")]
        [Range(0.80f, 2.00f)] public float swingSpeedMultiplier = 1.32f;

        [Header("2-Hit Claw Combo Timing (world-boss-anim.js)")]
        public float punchDuration = 2.45f;
        public float comboCooldown = 0.80f;
        public bool enableSecondHit = true;

        [Header("Hitbox, Lock-On & Impact")]
        public float colliderRadius = 0.85f;
        public float colliderHeight = 2.45f;
        public float lockOnFocusHeight = 1.65f;
        public float hitCheckRadius = 1.25f;
        public float hitVerticalTolerance = 1.15f;
        public float hit1CameraShake = 0.25f;
        public float hit2CameraShake = 0.28f;

        [Header("RigelFrix Per-Bone Claw Smear (world-smear.js)")]
        public float smearLagWeight = 6.8f;
        public float smearStretch = 1.48f;
        [Tooltip("Spatial 3D noise scale (RigelFrix 34.0 / 2.65 baked boss scale = 12.8).")]
        public float smearNoiseScale = 12.8f;
        public float smearNoisePower = 2.35f;
        public Color smearSheenColor = new(0.28f, 0.09f, 0.02f, 1f);
    }
}
