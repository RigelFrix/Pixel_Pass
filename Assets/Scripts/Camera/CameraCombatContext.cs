using System.Collections.Generic;
using UnityEngine;
using EtherealStar.Boss;
using EtherealStar.DevGym;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// High-level contextual camera situation evaluated each frame by <see cref="CameraContextDirector"/>.
    /// Distinguishes non-binary combat, awareness, dodge-threat, attack, pursuit, retreat, and disengagement states.
    /// </summary>
    public enum CameraContextState
    {
        Exploration = 0,
        EncounterAnticipation = 1,
        DuelOneOnOne = 2,
        MultiEnemyCombat = 3,
        ThreatDodgeResponse = 4,
        PlayerAttackFocus = 5,
        Pursuit = 6,
        Retreat = 7,
        Disengaging = 8,
    }

    /// <summary>
    /// Separation between passive environmental awareness, soft contextual focus, and explicit player lock-on.
    /// </summary>
    public enum CameraFocusMode
    {
        /// <summary>Camera follows exploration/movement while quietly monitoring surrounding actors.</summary>
        AwarenessOnly = 0,

        /// <summary>Camera prioritizes a relevant enemy or threat without forcing a target lock or rotating Niko.</summary>
        SoftFocus = 1,

        /// <summary>Player explicitly locked onto a target (MMB / T); camera maintains deliberate combat focus.</summary>
        ManualLockOn = 2,
    }

    /// <summary>
    /// Awareness / engagement state reported directly by an enemy controller (no duplicate camera-side AI).
    /// </summary>
    public enum CameraEnemyAwareness
    {
        Unaware = 0,
        Aware = 1,
        Engaged = 2,
        Attacking = 3,
        Recovering = 4,
    }

    /// <summary>
    /// Lightweight per-frame snapshot exposed by any enemy or hazard implementing <see cref="ICameraCombatActor"/>.
    /// </summary>
    public struct CameraCombatActorSnapshot
    {
        public Transform ActorTransform;
        public Vector3 FocusPoint;
        public Vector3 Velocity;
        public float BodyRadius;
        public float BodyHeight;
        public CameraEnemyAwareness Awareness;
        public bool HasImminentThreat;
        public float ThreatUrgency01;
        public Vector3 ThreatWorldPos;
        public bool IsBoss;
        public int ActorId;

        public bool IsAwareOrActive => Awareness != CameraEnemyAwareness.Unaware;
        public bool IsActivelyEngaged => Awareness >= CameraEnemyAwareness.Engaged;
    }

    /// <summary>
    /// Lightweight snapshot of Niko's current gameplay state consumed by <see cref="CameraContextMath"/>.
    /// </summary>
    public struct CameraPlayerSnapshot
    {
        public Vector3 Position;
        public Vector3 FocusPoint;
        public Vector3 PlanarVelocity;
        public Vector3 MoveDirection;
        public Vector3 FacingDirection;
        public float PlanarSpeed;
        public bool IsDodging;
        public bool IsPerfectDodge;
        public Vector3 DodgeDirection;
        public bool IsAttacking;
        public Vector3 AttackDirection;
        public bool HasManualLockOn;
        public Transform ManualLockTarget;
        public Vector3 ManualLockFocusPoint;
    }

    /// <summary>
    /// Decoupled contract implemented by existing enemies (ColossusBossController, TestGunnerRobot,
    /// TestMissileDrone, and future AI) so the camera reuses their live awareness, engagement, and
    /// attack threat states with zero duplicate detection logic.
    /// </summary>
    public interface ICameraCombatActor
    {
        bool TryGetCameraCombatSnapshot(Vector3 playerPos, out CameraCombatActorSnapshot snapshot);
    }

    /// <summary>
    /// Zero-allocation static registry of active <see cref="ICameraCombatActor"/> instances in the scene.
    /// Actors register in <c>OnEnable</c> and unregister in <c>OnDisable</c>.
    /// </summary>
    public static class CameraCombatRegistry
    {
        private static readonly List<ICameraCombatActor> RegisteredActors = new List<ICameraCombatActor>(16);

        public static IReadOnlyList<ICameraCombatActor> Actors => RegisteredActors;

        public static void Register(ICameraCombatActor actor)
        {
            if (actor == null)
            {
                return;
            }

            if (!RegisteredActors.Contains(actor))
            {
                RegisteredActors.Add(actor);
            }
        }

        public static void Unregister(ICameraCombatActor actor)
        {
            if (actor == null)
            {
                return;
            }

            RegisteredActors.Remove(actor);
        }

        public static void Clear()
        {
            RegisteredActors.Clear();
        }
    }
}
