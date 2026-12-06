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
        [Tooltip("Melee strike trigger range (m).")]
        public float attackRange = 3.65f;
        [Tooltip("Where pursuit stops to strike (well inside attackRange).")]
        public float pursuitStopDist = 2.65f;
        [Tooltip("Active combat engagement range around player/spawn (m).")]
        public float engageMaxRange = 14.0f;
        [Tooltip("Arrival tolerance when returning to home spawn (m).")]
        public float homeReturnDist = 0.40f;
        [Tooltip("Pre-swing forward lunge speed during wind-up telegraph (m/s).")]
        public float preSwingPushSpeed = 2.6f;
        [Tooltip("Minimum gap maintained during pre-swing forward push (m).")]
        public float preSwingStopDist = 2.05f;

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
