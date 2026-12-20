using System.Collections.Generic;
using UnityEngine;
using EtherealStar.Boss;
using EtherealStar.DevGym;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Snapshot of an incoming enemy strike or projectile and the evasion options it allows
    /// (both in Lock-On and during Free-Roam movement/sprinting).
    /// </summary>
    public struct DodgeThreatInfo
    {
        public int AttackId;
        public Vector3 ThreatWorldPos;
        public bool PreferMirrorDodge;
        // Ground eruptions and descending strikes cannot be avoided by ducking in place.
        public bool RequiresDisplacement;
        public float WindowProgress01;
    }

    /// <summary>
    /// Decoupled contract implemented by enemies (e.g., ColossusBossController, TestGunnerRobot,
    /// TestMissileDrone) whose active swings or projectiles expose a precision Perfect Dodge window.
    /// </summary>
    public interface IDodgeableThreat
    {
        bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat);
        void NotifyAttackDodged(int attackId);
    }

    /// <summary>
    /// Decoupled contract for a physical projectile that Niko can intercept from its side,
    /// ride alongside while establishing a surface grip, spin with continuous momentum,
    /// and hurl directly back at its shooter.
    /// </summary>
    public interface ICounterableProjectile
    {
        bool CanBeCounterCaught { get; }
        bool IsCounterIntercepting { get; }
        Vector3 WorldPosition { get; }
        Vector3 Velocity { get; }
        /// <summary>True physical half-extent / surface radius of the projectile's side wall from its center (meters).</summary>
        float SurfaceRadius { get; }
        /// <summary>
        /// Claims the projectile for an active flank interception without altering, stopping, or
        /// magnetizing its real flight velocity/trajectory (prevents player damage during the side-sweep).
        /// </summary>
        void BeginCounterIntercept();
        /// <summary>Releases an interception claim if cancelled before physical side contact occurs.</summary>
        void CancelCounterIntercept();
        /// <summary>Transitions the projectile from real flight into the coupled rotational redirection at contact.</summary>
        void BeginCounterCatch(Vector3 catchWorldPos);
        /// <summary>Updates the projectile's coupled world position, tangent-aligned rotation, and live orbital velocity.</summary>
        void UpdateCounterHold(Vector3 worldPos, Quaternion worldRot, Vector3 orbitalVelocity, float spinAngleDeg);
        void ReleaseCounterThrow(Vector3 releaseWorldPos, Vector3 targetWorldPos, Transform targetRoot, float returnSpeed, System.Action<Vector3> onHitTarget = null);
        /// <summary>
        /// Releases a caught projectile when the player misses the timed throw window:
        /// projectile breaks free along <paramref name="slipVelocity"/> with zero shooter homing and skips player self-hit.
        /// </summary>
        void ReleaseCounterSlip(Vector3 releaseWorldPos, Vector3 slipVelocity);
    }

    /// <summary>
    /// Snapshot of an incoming counterable projectile and its shooter target for Aerial Perfect Counterattack.
    /// </summary>
    public struct CounterProjectileInfo
    {
        public int AttackId;
        public ICounterableProjectile Projectile;
        public Transform ShooterTransform;
        public Vector3 ShooterAimPoint;
        public Vector3 ProjectileWorldPos;
        public float ProjectileSurfaceRadius;
        public float ReturnSpeed;
        public float WindowProgress01;
    }

    /// <summary>
    /// Optional companion contract implemented by ranged threats (<see cref="IDodgeableThreat"/>)
    /// whose incoming projectiles can be caught and hurled back via Aerial Perfect Counterattack.
    /// </summary>
    public interface ICounterableProjectileThreat
    {
        bool TryQueryCounterableProjectile(Vector3 playerPos, float maxRange, out CounterProjectileInfo info);
        void NotifyProjectileCounterCaught(int attackId);
        void NotifyCounterProjectileHit(int attackId, Vector3 hitPoint);
    }

    /// <summary>
    /// Lightweight zero-GC registry of active <see cref="IDodgeableThreat"/> sources so Niko can
    /// detect and Perfect Dodge incoming projectiles or enemy attacks during Free-Roam without
    /// requiring manual target lock-on.
    /// </summary>
    public static class DodgeThreatRegistry
    {
        private static readonly List<IDodgeableThreat> ActiveThreats = new(16);

        public static IReadOnlyList<IDodgeableThreat> Threats => ActiveThreats;

        public static void Register(IDodgeableThreat threat)
        {
            if (threat != null && !ActiveThreats.Contains(threat))
            {
                ActiveThreats.Add(threat);
            }
        }

        public static void Unregister(IDodgeableThreat threat)
        {
            if (threat != null)
            {
                ActiveThreats.Remove(threat);
            }
        }

        /// <summary>
        /// Queries <paramref name="preferredSource"/> first (e.g. locked-on target) and all registered
        /// threat sources, returning the most urgent active incoming attack/projectile window.
        /// </summary>
        public static bool TryQueryMostUrgentThreat(
            Vector3 playerPos,
            float maxThreatRange,
            IDodgeableThreat preferredSource,
            out IDodgeableThreat bestSource,
            out DodgeThreatInfo bestThreat)
        {
            bestSource = null;
            bestThreat = default;
            float bestUrgency = -1f;

            if (preferredSource != null &&
                preferredSource.TryQueryPerfectDodgeWindow(playerPos, maxThreatRange, out DodgeThreatInfo prefInfo))
            {
                bestSource = preferredSource;
                bestThreat = prefInfo;
                bestUrgency = prefInfo.WindowProgress01 + 0.05f;
            }

            for (int i = ActiveThreats.Count - 1; i >= 0; i--)
            {
                IDodgeableThreat candidate = ActiveThreats[i];
                if (candidate == null)
                {
                    ActiveThreats.RemoveAt(i);
                    continue;
                }

                if (candidate == preferredSource)
                {
                    continue;
                }

                if (candidate is UnityEngine.Object unityObj && unityObj == null)
                {
                    ActiveThreats.RemoveAt(i);
                    continue;
                }

                if (candidate.TryQueryPerfectDodgeWindow(playerPos, maxThreatRange, out DodgeThreatInfo info) &&
                    info.WindowProgress01 > bestUrgency)
                {
                    bestUrgency = info.WindowProgress01;
                    bestSource = candidate;
                    bestThreat = info;
                }
            }

            return bestSource != null;
        }

        /// <summary>
        /// Queries <paramref name="preferredSource"/> first (e.g. locked-on shooter) and all registered
        /// <see cref="ICounterableProjectileThreat"/> sources, returning the most urgent catchable
        /// incoming projectile for Aerial Perfect Counterattack (works both lock-free and locked-on).
        /// </summary>
        public static bool TryQueryBestCounterableProjectile(
            Vector3 playerPos,
            float maxThreatRange,
            IDodgeableThreat preferredSource,
            out ICounterableProjectileThreat bestSource,
            out CounterProjectileInfo bestInfo)
        {
            bestSource = null;
            bestInfo = default;
            float bestUrgency = -1f;

            if (preferredSource is ICounterableProjectileThreat prefCounter &&
                prefCounter.TryQueryCounterableProjectile(playerPos, maxThreatRange, out CounterProjectileInfo prefInfo) &&
                prefInfo.Projectile != null &&
                prefInfo.Projectile.CanBeCounterCaught)
            {
                bestSource = prefCounter;
                bestInfo = prefInfo;
                bestUrgency = prefInfo.WindowProgress01 + 0.05f;
            }

            for (int i = ActiveThreats.Count - 1; i >= 0; i--)
            {
                IDodgeableThreat candidate = ActiveThreats[i];
                if (candidate == null)
                {
                    ActiveThreats.RemoveAt(i);
                    continue;
                }

                if (candidate == preferredSource) continue;

                if (candidate is UnityEngine.Object unityObj && unityObj == null)
                {
                    ActiveThreats.RemoveAt(i);
                    continue;
                }

                if (candidate is ICounterableProjectileThreat counterThreat &&
                    counterThreat.TryQueryCounterableProjectile(playerPos, maxThreatRange, out CounterProjectileInfo info) &&
                    info.Projectile != null &&
                    info.Projectile.CanBeCounterCaught &&
                    info.WindowProgress01 > bestUrgency)
                {
                    bestUrgency = info.WindowProgress01;
                    bestSource = counterThreat;
                    bestInfo = info;
                }
            }

            return bestSource != null;
        }
    }
}
