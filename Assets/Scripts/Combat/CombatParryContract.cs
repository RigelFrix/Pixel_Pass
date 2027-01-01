using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Classifies how an incoming enemy attack interacts with precision parry / deflection.
    /// Allows differentiating standard deflectable slashes, heavy posture-breaking slams, and
    /// perilous sweeps/grabs that require dodging or jumping instead of parrying.
    /// </summary>
    public enum IncomingAttackDeflectability
    {
        Deflectable = 0,
        HeavyDeflectable = 1,
        PerilousUndeflectable = 2
    }

    /// <summary>
    /// Outcome resolved synchronously when an enemy attack connects with a defender implementing
    /// <see cref="ICombatDeflectableReceiver"/>.
    /// </summary>
    public enum ParryOutcome
    {
        NotParrying = 0,
        PerfectDeflect = 1,
        LateImperfectGuard = 2,
        GuardBrokenPerilous = 3
    }

    /// <summary>
    /// Payload passed from an attacking enemy's actual hit resolution into the defender's parry system.
    /// Ensures deflection is resolved strictly as part of real incoming attack contact (never duplicate proximity checks).
    /// </summary>
    public struct IncomingAttackParryQuery
    {
        public Transform AttackerRoot;
        public ICombatDeflectableAttacker Attacker;
        public int AttackInstanceId;
        public Vector3 ContactWorldPos;
        public Vector3 AttackDirection;
        public IncomingAttackDeflectability Deflectability;
        public float ImpactStrength;
        public float CameraHitShake;
    }

    /// <summary>
    /// Reaction payload delivered back to the attacker when its strike is cleanly deflected by the defender.
    /// </summary>
    public struct DeflectionReactionPayload
    {
        public Transform DefenderRoot;
        public Vector3 ContactWorldPos;
        public Vector3 DeflectPushDirection;
        public bool IsHeavyDeflect;
        public float PostureDamage;
        public float HitstopSec;
        public float PushbackSpeed;
    }

    /// <summary>
    /// Resolution result returned to the attacker's contact evaluator.
    /// </summary>
    public struct ParryResolutionResult
    {
        public ParryOutcome Outcome;
        public Vector3 BladeContactWorldPos;
        public float HitstopSec;
        public bool AttackerInterrupted;
    }

    /// <summary>
    /// Contract implemented by any attacking NPC or boss whose strikes can be deflected and recoil/stagger on parry.
    /// </summary>
    public interface ICombatDeflectableAttacker
    {
        void OnAttackDeflected(in DeflectionReactionPayload reaction);
    }

    /// <summary>
    /// Contract implemented by any defender (player or parrying enemy) capable of precision-timing deflection.
    /// </summary>
    public interface ICombatDeflectableReceiver
    {
        ParryResolutionResult EvaluateIncomingAttack(in IncomingAttackParryQuery query);
    }
}
