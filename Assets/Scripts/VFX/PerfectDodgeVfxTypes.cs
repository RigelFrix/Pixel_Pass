using UnityEngine;
using EtherealStar.Locomotion;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Immutable payload emitted once per confirmed Perfect Dodge (never for ordinary dodges).
    /// Carries exact origin pose/position, directional metadata, and the live character transform
    /// so independent VFX modules (afterimage, directional speed lines, future effects) can react
    /// without coupling to locomotion internals.
    /// </summary>
    public readonly struct PerfectDodgeEvent
    {
        public readonly Transform CharacterRoot;
        public readonly Vector3 OriginPosition;
        public readonly Quaternion OriginRotation;
        public readonly Vector3 DodgeDirection;
        public readonly bool IsDirectional;
        public readonly float ExpectedDuration;
        public readonly int AttackId;
        public readonly bool ActivatedDodgeDrive;
        public readonly bool IsAerial;

        public PerfectDodgeEvent(
            Transform characterRoot,
            Vector3 originPosition,
            Quaternion originRotation,
            Vector3 dodgeDirection,
            bool isDirectional,
            float expectedDuration,
            int attackId,
            bool activatedDodgeDrive,
            bool isAerial = false)
        {
            CharacterRoot = characterRoot;
            OriginPosition = originPosition;
            OriginRotation = originRotation;
            DodgeDirection = dodgeDirection.sqrMagnitude > 1e-4f ? dodgeDirection.normalized : Vector3.zero;
            IsDirectional = isDirectional && DodgeDirection.sqrMagnitude > 1e-4f;
            ExpectedDuration = Mathf.Max(0.05f, expectedDuration);
            AttackId = attackId;
            ActivatedDodgeDrive = activatedDodgeDrive;
            IsAerial = isAerial;
        }
    }

    /// <summary>
    /// Lightweight contract for modular Perfect Dodge VFX layers coordinated by
    /// <see cref="PerfectDodgeVfxDirector"/>. New effects (afterimage variants,
    /// sparks, camera/post accents) implement this interface without touching dodge controllers.
    /// </summary>
    public interface IPerfectDodgeVfxModule
    {
        int ActiveCount { get; }
        void Trigger(in PerfectDodgeEvent evt);
        void TickAndRender(float dt, Camera activeCamera, int renderLayer);
        void ClearAll();
        void Dispose();
    }
}
