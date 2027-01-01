using System;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Value-type snapshot of gameplay capabilities and movement tuning multipliers for a combat discipline.
    /// Consumed directly at every locomotion, traversal, dodge, roll, and combat action entry point so
    /// controllers never scatter raw Armed/Unarmed booleans.
    ///
    /// Multipliers are applied relative to <c>CharacterLocomotionConfig</c> so Unarmed (all 1.0f)
    /// preserves existing movement feel 1:1 while Armed produces grounded, deliberate combat footwork.
    /// </summary>
    [Serializable]
    public struct CombatStanceCapabilities
    {
        [Header("Locomotion & Gait")]
        public bool canRun;
        public bool canEvolvedSprint;
        public bool canDodgeDrive;
        public bool canDodgeDriveSprintEvolution;

        [Header("Evasion")]
        public bool canGroundDodge;
        public bool canPerfectDodge;
        public bool canAirDodge;
        public bool canUseHandstandDive;
        public bool canFreeRoamRoll;

        [Header("Jump & Traversal")]
        public bool canJump;
        public bool canWallJump;
        public bool canClimb;
        public bool canLedgeHang;
        public bool canLedgePullUp;
        public bool canLedgePushOff;
        public bool canVault;

        [Header("Combat")]
        public bool canUseUnarmedCombo;
        public bool canUseAerialCounterattack;
        public bool canUseWeaponCombo;
        public bool canParry;
        public bool canDeflectCounter;

        [Header("Movement Tuning (Relative to CharacterLocomotionConfig)")]
        [Range(0.4f, 1.4f)] public float walkSpeedMultiplier;
        [Range(0.4f, 1.4f)] public float runSpeedMultiplier;
        [Range(0.4f, 1.4f)] public float lockMoveSpeedMultiplier;
        [Range(0.5f, 1.8f)] public float accelerationMultiplier;
        [Range(0.5f, 1.8f)] public float turnResponsivenessMultiplier;
        [Range(0.35f, 1.4f)] public float groundDodgeDistanceMultiplier;
        [Range(0.5f, 1.8f)] public float defensiveResponsivenessMultiplier;

        /// <summary>
        /// Unarmed Discipline — Mobility, Evasion and Countering.
        /// Preserves 100% of Niko's existing mobility, traversal, Evolved Sprint, Dodge Drive,
        /// Handstand Dive, aerial dodges, unarmed combos, and aerial projectile counterattacks.
        /// </summary>
        public static CombatStanceCapabilities CreateUnarmedDefault()
        {
            return new CombatStanceCapabilities
            {
                canRun = true,
                canEvolvedSprint = true,
                canDodgeDrive = true,
                canDodgeDriveSprintEvolution = true,

                canGroundDodge = true,
                canPerfectDodge = true,
                canAirDodge = true,
                canUseHandstandDive = true,
                canFreeRoamRoll = true,

                canJump = true,
                canWallJump = true,
                canClimb = true,
                canLedgeHang = true,
                canLedgePullUp = true,
                canLedgePushOff = true,
                canVault = true,

                canUseUnarmedCombo = true,
                canUseAerialCounterattack = true,
                canUseWeaponCombo = false,
                canParry = false,
                canDeflectCounter = false,

                walkSpeedMultiplier = 1.00f,
                runSpeedMultiplier = 1.00f,
                lockMoveSpeedMultiplier = 1.00f,
                accelerationMultiplier = 1.00f,
                turnResponsivenessMultiplier = 1.00f,
                groundDodgeDistanceMultiplier = 1.00f,
                defensiveResponsivenessMultiplier = 1.00f,
            };
        }

        /// <summary>
        /// Armed Discipline — Defense, Precision Parrying and Counterattacking.
        /// Keeps grounded walking, controlled combat footwork (capped below Evolved Sprint &amp; 180-stagger
        /// thresholds), directional positioning, short grounded defensive evasions, 3-hit sword combo,
        /// precision parry / perfect deflect / late guard / anti-spam decay, and deflect counter-slash.
        /// Disables Evolved Sprint, Dodge Drive, aerial dodges, Handstand Dive, wall jumping,
        /// ledge hang/pull-up/push-off, vaulting, climbing, and unarmed combos.
        /// </summary>
        public static CombatStanceCapabilities CreateArmedDefault()
        {
            return new CombatStanceCapabilities
            {
                canRun = true,
                canEvolvedSprint = false,
                canDodgeDrive = false,
                canDodgeDriveSprintEvolution = false,

                canGroundDodge = true,
                canPerfectDodge = false,
                canAirDodge = false,
                canUseHandstandDive = false,
                canFreeRoamRoll = true,

                canJump = true,
                canWallJump = false,
                canClimb = false,
                canLedgeHang = false,
                canLedgePullUp = false,
                canLedgePushOff = false,
                canVault = false,

                canUseUnarmedCombo = false,
                canUseAerialCounterattack = false,
                canUseWeaponCombo = true,
                canParry = true,
                canDeflectCounter = true,

                // Grounded, deliberate combat footwork relative to CharacterLocomotionConfig:
                // jogSpeed 4.6 * 0.88 = 4.05 m/s; runSpeed 8.5 * 0.68 = 5.78 m/s (< 6.0 turn180SpeedMin)
                // lockStandardRollDist 3.8 * 0.55 = 2.09 m compact grounded evasion
                walkSpeedMultiplier = 0.88f,
                runSpeedMultiplier = 0.68f,
                lockMoveSpeedMultiplier = 0.90f,
                accelerationMultiplier = 1.15f,
                turnResponsivenessMultiplier = 1.25f,
                groundDodgeDistanceMultiplier = 0.55f,
                defensiveResponsivenessMultiplier = 1.18f,
            };
        }

        public CombatStanceCapabilities Sanitized()
        {
            CombatStanceCapabilities c = this;
            c.walkSpeedMultiplier = Mathf.Clamp(c.walkSpeedMultiplier > 0.01f ? c.walkSpeedMultiplier : 1f, 0.4f, 1.4f);
            c.runSpeedMultiplier = Mathf.Clamp(c.runSpeedMultiplier > 0.01f ? c.runSpeedMultiplier : 1f, 0.4f, 1.4f);
            c.lockMoveSpeedMultiplier = Mathf.Clamp(c.lockMoveSpeedMultiplier > 0.01f ? c.lockMoveSpeedMultiplier : 1f, 0.4f, 1.4f);
            c.accelerationMultiplier = Mathf.Clamp(c.accelerationMultiplier > 0.01f ? c.accelerationMultiplier : 1f, 0.5f, 1.8f);
            c.turnResponsivenessMultiplier = Mathf.Clamp(c.turnResponsivenessMultiplier > 0.01f ? c.turnResponsivenessMultiplier : 1f, 0.5f, 1.8f);
            c.groundDodgeDistanceMultiplier = Mathf.Clamp(c.groundDodgeDistanceMultiplier > 0.01f ? c.groundDodgeDistanceMultiplier : 1f, 0.35f, 1.4f);
            c.defensiveResponsivenessMultiplier = Mathf.Clamp(c.defensiveResponsivenessMultiplier > 0.01f ? c.defensiveResponsivenessMultiplier : 1f, 0.5f, 1.8f);

            // Enforce internal capability invariants so inconsistent manual tuning cannot open loopholes
            if (!c.canRun) c.canEvolvedSprint = false;
            if (!c.canDodgeDrive) c.canDodgeDriveSprintEvolution = false;
            if (!c.canEvolvedSprint) c.canDodgeDriveSprintEvolution = false;
            if (!c.canLedgeHang)
            {
                c.canLedgePullUp = false;
                c.canLedgePushOff = false;
            }
            if (!c.canParry) c.canDeflectCounter = false;
            return c;
        }
    }

    /// <summary>
    /// Optional reusable ScriptableObject profile asset wrapping <see cref="CombatStanceCapabilities"/>
    /// for Inspector tuning of Unarmed and Armed combat disciplines.
    /// </summary>
    [CreateAssetMenu(fileName = "StanceProfile_New", menuName = "Ethereal Star/Combat/Stance Capability Profile")]
    public sealed class CombatStanceCapabilityProfile : ScriptableObject
    {
        [SerializeField] private CharacterCombatStance targetStance = CharacterCombatStance.Unarmed;
        [SerializeField] private CombatStanceCapabilities capabilities = CombatStanceCapabilities.CreateUnarmedDefault();

        public CharacterCombatStance TargetStance => targetStance;
        public CombatStanceCapabilities Capabilities => capabilities.Sanitized();

        public void InitializeDefaults(CharacterCombatStance stance)
        {
            targetStance = stance;
            capabilities = stance == CharacterCombatStance.Armed
                ? CombatStanceCapabilities.CreateArmedDefault()
                : CombatStanceCapabilities.CreateUnarmedDefault();
        }

        public void SetCapabilities(in CombatStanceCapabilities value)
        {
            capabilities = value.Sanitized();
        }

        private void OnValidate()
        {
            capabilities = capabilities.Sanitized();
        }
    }

    /// <summary>
    /// Explicit result of a stance-transition safety check.
    /// Unsafe transitions are rejected immediately without queuing delayed input.
    /// </summary>
    public readonly struct StanceTransitionValidation
    {
        public readonly bool Allowed;
        public readonly string RejectReason;

        public StanceTransitionValidation(bool allowed, string rejectReason)
        {
            Allowed = allowed;
            RejectReason = rejectReason;
        }

        public static StanceTransitionValidation Allow() => new(true, null);
        public static StanceTransitionValidation Reject(string reason) => new(false, string.IsNullOrEmpty(reason) ? "unsafe-state" : reason);
    }

    /// <summary>
    /// Interface implemented by locomotion/character controllers to participate in safe stance transitions
    /// without introducing circular dependencies from <c>Combat</c> to <c>Locomotion</c>.
    /// </summary>
    public interface IStanceTransitionParticipant
    {
        StanceTransitionValidation ValidateStanceTransition(CharacterCombatStance currentStance, CharacterCombatStance targetStance);
        void OnStanceTransitionApplied(CharacterCombatStance previousStance, CharacterCombatStance newStance, in CombatStanceCapabilities newCapabilities);
    }
}
