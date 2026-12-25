using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Character-local directional motion profile for <see cref="SwordSlashVfx"/> (Main Swing Slash).
    /// Maps each attack's weapon trajectory into a clean character-local plane rotation, elongation
    /// scale, and sweep handedness without consulting camera orientation.
    /// </summary>
    public enum SwordSlashDirectionProfile
    {
        /// <summary>Uses the caller's explicit LocalPlaneEuler, LocalScaleOverride, and Clockwise values verbatim.</summary>
        Custom = 0,
        /// <summary>Flat horizontal sweep across front (+Z). Unmirrored: L->R (CW); Mirrored: R->L (CCW).</summary>
        Horizontal = 1,
        /// <summary>Diagonal rising slash. Unmirrored: lower-left -> upper-right; Mirrored: lower-right -> upper-left.</summary>
        DiagonalAscending = 2,
        /// <summary>Diagonal descending slash. Unmirrored: upper-left -> lower-right; Mirrored: upper-right -> lower-left.</summary>
        DiagonalDescending = 3,
        /// <summary>Vertical cleave. Unmirrored: overhead downward cleave; Mirrored: rising upward cut.</summary>
        Vertical = 4,
        /// <summary>Elongated forward thrust streak stretching along character local +Z.</summary>
        ForwardThrust = 5
    }

    /// <summary>
    /// Resolves character-local plane orientation, non-uniform shape elongation, and sweep handedness
    /// for <see cref="SwordSlashVfx"/> based strictly on the attack's authored directional profile.
    /// </summary>
    public static class SwordSlashLocalOrientation
    {
        public static void Resolve(
            SwordSlashDirectionProfile profile,
            bool mirrored,
            Vector3 customLocalEuler,
            Vector3 customLocalScale,
            bool customClockwise,
            out Vector3 resolvedEuler,
            out Vector3 resolvedScale,
            out bool resolvedClockwise)
        {
            Vector3 baseScale = customLocalScale.sqrMagnitude > 1e-4f ? customLocalScale : Vector3.one;

            switch (profile)
            {
                case SwordSlashDirectionProfile.Horizontal:
                    resolvedEuler = new Vector3(4f, 0f, mirrored ? -6f : 6f) + customLocalEuler;
                    resolvedScale = baseScale;
                    resolvedClockwise = !mirrored;
                    break;

                case SwordSlashDirectionProfile.DiagonalAscending:
                    // Roll +34 deg puts local -X at lower-left and +X at upper-right (CW sweeps lower-left -> upper-right).
                    // Mirroring uses -34 deg + CCW (+X at lower-right -> -X at upper-left).
                    resolvedEuler = new Vector3(-10f, 0f, mirrored ? -34f : 34f) + customLocalEuler;
                    resolvedScale = baseScale;
                    resolvedClockwise = !mirrored;
                    break;

                case SwordSlashDirectionProfile.DiagonalDescending:
                    // Roll -34 deg puts local -X at upper-left and +X at lower-right (CW sweeps upper-left -> lower-right).
                    // Mirroring uses +34 deg + CCW (+X at upper-right -> -X at lower-left).
                    resolvedEuler = new Vector3(10f, 0f, mirrored ? 34f : -34f) + customLocalEuler;
                    resolvedScale = baseScale;
                    resolvedClockwise = !mirrored;
                    break;

                case SwordSlashDirectionProfile.Vertical:
                    // Roll -84 deg puts local -X overhead (+Y) and +X downward (-Y).
                    // Unmirrored CW sweeps overhead -> front -> down; mirrored CCW sweeps low -> front -> overhead!
                    resolvedEuler = new Vector3(0f, mirrored ? 6f : -6f, -84f) + customLocalEuler;
                    resolvedScale = baseScale;
                    resolvedClockwise = !mirrored;
                    break;

                case SwordSlashDirectionProfile.ForwardThrust:
                    // Narrow lateral width + strong forward +Z elongation along thrust axis
                    resolvedEuler = new Vector3(0f, 0f, mirrored ? -14f : 14f) + customLocalEuler;
                    resolvedScale = Vector3.Scale(new Vector3(0.42f, 1.0f, 1.58f), baseScale);
                    resolvedClockwise = !mirrored;
                    break;

                default: // Custom
                    resolvedEuler = customLocalEuler;
                    resolvedScale = baseScale;
                    resolvedClockwise = customClockwise;
                    break;
            }
        }
    }

    public enum SwordSlashOrientationMode
    {
        /// <summary>Faces the gameplay camera at spawn with upright roll and screen-space left/right flip.</summary>
        FaceCameraUpright = 0,
        /// <summary>Aligns the slash plane horizontally along the world attack direction.</summary>
        AlignToAttackDirection = 1,
        /// <summary>Faces the surface hit normal with upright screen alignment.</summary>
        AlignToHitNormal = 2,
        /// <summary>True 3D world-space orientation derived from HitNormal and AttackDirection projected onto the local impact plane.</summary>
        ImpactPlaneWorldSpace = 3,
        /// <summary>Layered VFX visualizer plane facing the camera view at spawn, rotated cleanly across 360 deg to follow the exact projected AttackDirection.</summary>
        CameraOverlayDirectional = 4
    }

    public enum SwordSlashScaleMode
    {
        /// <summary>Uses the configured fixed world width without resizing per target.</summary>
        Fixed = 0,
        /// <summary>Scales world width proportionally to clamp(targetRadius * 2.2, minWidth, maxWidth).</summary>
        FitTarget = 1
    }

    /// <summary>
    /// Immutable snapshot payload passed from confirmed combat resolution to <see cref="HitConfirmedSlashVfx.PlayAtHit"/>.
    /// Carries all target, hit, damage, crit, and sorting data captured at the moment of hit so
    /// the VFX never depends on attacker, weapon, target, or camera transforms after spawning.
    /// </summary>
    public struct SwordSlashHitContext
    {
        public int SwingId;
        public int AttackerId;
        public int TargetId;
        public Transform TargetTransform;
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

        /// <summary>
        /// When true, carries the exact rendered world rotation, sweep handedness (CW/CCW), and directional
        /// profile of the active Main Swing Slash so the Hit-Confirmed VFX matches its direction identically
        /// without recalculating from HitNormal or applying random jitter.
        /// </summary>
        public bool HasMainSwingOrientation;
        public Quaternion MainSwingWorldRot;
        public bool MainSwingClockwise;
        public SwordSlashDirectionProfile MainSwingDirectionProfile;
    }
}
