using UnityEngine;

namespace EtherealStar.Vfx
{
    public enum SwordSlashOrientationMode
    {
        /// <summary>Faces the gameplay camera at spawn with upright roll and screen-space left/right flip.</summary>
        FaceCameraUpright = 0,
        /// <summary>Aligns the slash plane horizontally along the world attack direction.</summary>
        AlignToAttackDirection = 1,
        /// <summary>Faces the surface hit normal with upright screen alignment.</summary>
        AlignToHitNormal = 2
    }

    public enum SwordSlashScaleMode
    {
        /// <summary>Uses the approved fixed world width without resizing per target.</summary>
        Fixed = 0,
        /// <summary>Scales world width proportionally to clamp(targetRadius * 2.2, minWidth, maxWidth).</summary>
        FitTarget = 1
    }

    /// <summary>
    /// Immutable snapshot payload passed from confirmed combat resolution to <see cref="SwordSlashVfx.PlayAtHit"/>.
    /// Carries all target, hit, damage, crit, and sorting data captured at the moment of hit so
    /// the VFX never depends on attacker, weapon, target, or camera transforms after spawning.
    /// </summary>
    public struct SwordSlashHitContext
    {
        public int SwingId;
        public int AttackerId;
        public int TargetId;
        public Vector3 HitPoint;
        public Vector3 TargetAimPoint;
        public Vector3 HitNormal;
        public Vector3 AttackDirection;
        public bool IsCrit;
        public float DamageDealt;
        public float ShieldDamageDealt;
        public bool Accepted;
        public bool WasBlocked;
        public float TargetRadius;
        public int SortingLayerId;
        public int SortingOrder;
        public Camera ViewCamera;
        public SwordSlashVfxPreset PresetOverride;
    }
}
