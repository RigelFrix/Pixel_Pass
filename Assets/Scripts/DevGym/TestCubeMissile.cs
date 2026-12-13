using System;
using Niko.Character;
using UnityEngine;

namespace Niko.DevGym
{
    /// <summary>
    /// Fast, plain huge cube projectile launched by <see cref="TestMissileDrone"/> directly toward the player
    /// for dodge-mechanic prototyping. Uses swept-segment 15-OBB hurtbox detection (<see cref="NikoHitboxes"/>)
    /// with cylinder fallback, world collision, near-miss tracking, and an optional
    /// <see cref="CanHitPlayerPredicate"/> hook for dodge invulnerability frames.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Niko/Dev Gym/Test Cube Missile")]
    public sealed class TestCubeMissile : MonoBehaviour
    {
        private const float FallbackPlayerRadius = 0.42f;
        private const float FallbackPlayerHeight = 2.05f;

        [Header("Flight")]
        [Min(1f)]
        [Tooltip("Forward flight speed in meters per second.")]
        [SerializeField] private float speed = 38f;

        [Min(0f)]
        [Tooltip("Optional downward gravity (0 = direct straight-line throw at Niko).")]
        [SerializeField] private float gravity = 0f;

        [Min(0f)]
        [Tooltip("Optional homing turn rate in deg/s (0 = straight committed throw).")]
        [SerializeField] private float homingTurnRateDeg = 0f;

        [Min(0.25f)]
        [Tooltip("Maximum lifetime in seconds before self-destructing.")]
        [SerializeField] private float maxLifetime = 4.0f;

        [Header("Collision & Dodge Windows")]
        [Min(0.1f)]
        [Tooltip("Effective hurtbox hit radius of the huge cube against Niko.")]
        [SerializeField] private float hitRadius = 1.05f;

        [Min(0.3f)]
        [Tooltip("Distance around player chest that counts as a Near Miss when dodged cleanly.")]
        [SerializeField] private float nearMissRadius = 2.65f;

        [Tooltip("World layers that stop the cube.")]
        [SerializeField] private LayerMask worldLayers = ~0;

        [Header("Feedback & Visual")]
        [Min(0f)]
        [SerializeField] private float playerHitShake = 0.42f;
        [Min(0f)]
        [SerializeField] private float playerHitVerticalDip = 0.18f;
        [SerializeField] private Transform visualCube;

        private Transform ownerRoot;
        private Transform playerRoot;
        private NikoHitboxes playerHitboxes;
        private CameraImpulseFeedback cameraImpulse;
        private Vector3 velocity;
        private float age;
        private bool active;
        private bool resolved;
        private bool nearMissEvaluated;
        private float closestDistToPlayer = float.PositiveInfinity;
        private Vector3 closestPointToPlayer;

        private readonly RaycastHit[] worldHits = new RaycastHit[8];

        /// <summary>Optional hook for upcoming dodge i-frames. Return false to let the cube pass cleanly through the player.</summary>
        public Func<TestCubeMissile, bool> CanHitPlayerPredicate { get; set; }

        public event Action<TestCubeMissile, Vector3, string> OnHitPlayer;
        public event Action<TestCubeMissile, Vector3> OnHitWorld;
        public event Action<TestCubeMissile, Vector3, float> OnNearMiss;

        public Vector3 Velocity => velocity;
        public bool IsActive => active && !resolved;
        public float Speed => speed;
        public float HitRadius => hitRadius;
        public float NearMissRadius => nearMissRadius;

        private void Awake()
        {
            if (visualCube == null)
            {
                visualCube = transform;
            }
        }

        /// <summary>
        /// Computes launch velocity so the projectile reaches <paramref name="targetPoint"/> from
        /// <paramref name="origin"/> at nominal <paramref name="nominalSpeed"/> under optional <paramref name="gravity"/>.
        /// </summary>
        public static Vector3 ComputeBallisticLaunchVelocity(Vector3 origin, Vector3 targetPoint, float nominalSpeed, float gravity)
        {
            Vector3 delta = targetPoint - origin;
            float dist = delta.magnitude;
            if (dist <= 1e-4f)
            {
                return Vector3.forward * Mathf.Max(1f, nominalSpeed);
            }

            float spd = Mathf.Max(1f, nominalSpeed);
            if (gravity <= 1e-4f)
            {
                return (delta / dist) * spd;
            }

            float flightTime = Mathf.Clamp(dist / spd, 0.06f, 3.5f);
            Vector3 v = delta / flightTime;
            v.y += 0.5f * gravity * flightTime;
            return v;
        }

        public void LaunchWithVelocity(
            Transform owner,
            Transform targetPlayer,
            NikoHitboxes targetHitboxes,
            CameraImpulseFeedback impulse,
            Vector3 launchOrigin,
            Vector3 initialVelocity,
            float launchGravity,
            float launchHomingDegPerSec,
            float launchHitRadius,
            float launchNearMissRadius,
            float launchMaxLifetime,
            LayerMask launchWorldLayers,
            float visualScale)
        {
            ownerRoot = owner;
            playerRoot = targetPlayer;
            playerHitboxes = targetHitboxes;
            cameraImpulse = impulse;

            velocity = initialVelocity.sqrMagnitude > 1e-4f ? initialVelocity : Vector3.forward * 38f;
            speed = velocity.magnitude;
            gravity = Mathf.Max(0f, launchGravity);
            homingTurnRateDeg = Mathf.Max(0f, launchHomingDegPerSec);
            hitRadius = Mathf.Max(0.1f, launchHitRadius);
            nearMissRadius = Mathf.Max(hitRadius + 0.25f, launchNearMissRadius);
            maxLifetime = Mathf.Max(0.25f, launchMaxLifetime);
            worldLayers = launchWorldLayers;

            age = 0f;
            active = true;
            resolved = false;
            nearMissEvaluated = false;
            closestDistToPlayer = float.PositiveInfinity;
            closestPointToPlayer = launchOrigin;

            Vector3 dir = velocity.normalized;
            transform.SetPositionAndRotation(launchOrigin, Quaternion.LookRotation(dir, Vector3.up));
            float scale = Mathf.Max(0.15f, visualScale);
            if (visualCube != null && visualCube != transform)
            {
                visualCube.localScale = Vector3.one * scale;
                visualCube.localRotation = Quaternion.identity;
            }
            else
            {
                transform.localScale = Vector3.one * scale;
            }
        }

        public void Launch(
            Transform owner,
            Transform targetPlayer,
            NikoHitboxes targetHitboxes,
            CameraImpulseFeedback impulse,
            Vector3 launchOrigin,
            Vector3 launchDirection,
            float launchSpeed,
            float launchHomingDegPerSec,
            float launchHitRadius,
            float launchNearMissRadius,
            float launchMaxLifetime,
            LayerMask launchWorldLayers,
            float visualScale)
        {
            Vector3 dir = launchDirection.sqrMagnitude > 1e-6f ? launchDirection.normalized : Vector3.forward;
            LaunchWithVelocity(
                owner,
                targetPlayer,
                targetHitboxes,
                impulse,
                launchOrigin,
                dir * Mathf.Max(1f, launchSpeed),
                launchGravity: 0f,
                launchHomingDegPerSec,
                launchHitRadius,
                launchNearMissRadius,
                launchMaxLifetime,
                launchWorldLayers,
                visualScale);
        }

        private void Update()
        {
            if (!active || resolved)
            {
                return;
            }

            Step(Time.deltaTime);
        }

        /// <summary>
        /// Deterministic simulation step (callable directly from EditMode tests).
        /// </summary>
        public void Step(float dt)
        {
            if (!active || resolved || dt <= 0f)
            {
                return;
            }

            age += dt;
            if (age >= maxLifetime)
            {
                EvaluateNearMissIfPending(transform.position);
                Despawn();
                return;
            }

            if (homingTurnRateDeg > 0f && playerRoot != null)
            {
                Vector3 aimPoint = ResolvePlayerAimPoint();
                Vector3 toAim = aimPoint - transform.position;
                if (toAim.sqrMagnitude > 1e-4f)
                {
                    float curMag = velocity.magnitude;
                    Vector3 curDir = curMag > 1e-5f ? velocity / curMag : transform.forward;
                    Vector3 newDir = Vector3.RotateTowards(curDir, toAim.normalized, homingTurnRateDeg * Mathf.Deg2Rad * dt, 0f);
                    velocity = newDir.normalized * curMag;
                }
            }

            Vector3 startPos = transform.position;
            Vector3 midVel = velocity - Vector3.up * (0.5f * gravity * dt);
            velocity.y -= gravity * dt;
            Vector3 stepDelta = midVel * dt;
            float stepDist = stepDelta.magnitude;
            Vector3 endPos = startPos + stepDelta;

            // 1. Track closest approach to player chest for near-miss / Perfect Dodge detection
            if (playerRoot != null)
            {
                Vector3 playerChest = ResolvePlayerAimPoint();
                Vector3 closestOnSeg = ClosestPointOnSegment(startPos, endPos, playerChest);
                float distToChest = Vector3.Distance(closestOnSeg, playerChest);
                if (distToChest < closestDistToPlayer)
                {
                    closestDistToPlayer = distToChest;
                    closestPointToPlayer = closestOnSeg;
                }
            }

            // 2. Swept check against player hurtboxes (zero tunneling even at 38+ m/s)
            if (playerRoot != null && (CanHitPlayerPredicate == null || CanHitPlayerPredicate(this)))
            {
                if (TestPlayerSegmentHit(startPos, endPos, stepDist, out Vector3 hitPoint, out string hitSegment))
                {
                    HandlePlayerHit(hitPoint, hitSegment);
                    return;
                }
            }

            // 3. Swept check against solid world geometry
            if (stepDist > 1e-5f && TestWorldHit(startPos, stepDelta / stepDist, stepDist, out Vector3 worldHitPoint))
            {
                EvaluateNearMissIfPending(worldHitPoint);
                HandleWorldHit(worldHitPoint);
                return;
            }

            // 4. Advance plain cube directly along trajectory (no spin/animation)
            transform.position = endPos;
            if (velocity.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
            }

            // 5. Emit Near Miss once cube passes behind player without hitting
            if (!nearMissEvaluated && playerRoot != null)
            {
                Vector3 toPlayer = ResolvePlayerAimPoint() - endPos;
                if (Vector3.Dot(toPlayer, velocity) < 0f)
                {
                    EvaluateNearMissIfPending(closestPointToPlayer);
                }
            }
        }

        private bool TestPlayerSegmentHit(Vector3 startPos, Vector3 endPos, float stepDist, out Vector3 hitPoint, out string hitSegment)
        {
            hitPoint = endPos;
            hitSegment = "body";

            float sampleSpacing = Mathf.Max(0.18f, hitRadius * 0.45f);
            int samples = Mathf.Clamp(Mathf.CeilToInt(stepDist / sampleSpacing), 1, 24);

            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                Vector3 probe = Vector3.Lerp(startPos, endPos, t);

                if (playerHitboxes != null && playerHitboxes.TestSphereOverlap(probe, hitRadius, out string seg))
                {
                    hitPoint = probe;
                    hitSegment = string.IsNullOrEmpty(seg) ? "body" : seg;
                    return true;
                }

                if (playerHitboxes == null && TestFallbackPlayerCylinder(probe))
                {
                    hitPoint = probe;
                    hitSegment = "cylinder";
                    return true;
                }
            }

            return false;
        }

        private bool TestFallbackPlayerCylinder(Vector3 probe)
        {
            Vector3 p = playerRoot.position;
            if (probe.y < p.y - hitRadius || probe.y > p.y + FallbackPlayerHeight + hitRadius)
            {
                return false;
            }

            float dx = probe.x - p.x;
            float dz = probe.z - p.z;
            float r = FallbackPlayerRadius + hitRadius;
            return (dx * dx + dz * dz) <= (r * r);
        }

        private bool TestWorldHit(Vector3 origin, Vector3 dir, float distance, out Vector3 hitPoint)
        {
            hitPoint = origin + dir * distance;
            float castRadius = Mathf.Max(0.18f, hitRadius * 0.55f);
            int count = Physics.SphereCastNonAlloc(
                origin,
                castRadius,
                dir,
                worldHits,
                distance,
                worldLayers,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit h = worldHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;

                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (ownerRoot != null && (ht == ownerRoot || ht.IsChildOf(ownerRoot))) continue;
                if (playerRoot != null && (ht == playerRoot || ht.IsChildOf(playerRoot))) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    hitPoint = h.point;
                    found = true;
                }
            }

            return found;
        }

        private void HandlePlayerHit(Vector3 hitPoint, string hitSegment)
        {
            transform.position = hitPoint;

            if (cameraImpulse != null)
            {
                cameraImpulse.AddShake(playerHitShake);
                cameraImpulse.AddVerticalImpact(playerHitVerticalDip);
            }

            DevLog.Action("TestDrone", "HitPlayer", $"seg={hitSegment} pos=({hitPoint.x:F2},{hitPoint.y:F2},{hitPoint.z:F2})");
            OnHitPlayer?.Invoke(this, hitPoint, hitSegment);
            Despawn();
        }

        private void HandleWorldHit(Vector3 hitPoint)
        {
            transform.position = hitPoint;
            DevLog.Action("TestDrone", "WorldHit", $"pos=({hitPoint.x:F2},{hitPoint.y:F2},{hitPoint.z:F2})");
            OnHitWorld?.Invoke(this, hitPoint);
            Despawn();
        }

        private void EvaluateNearMissIfPending(Vector3 refPoint)
        {
            if (nearMissEvaluated || resolved)
            {
                return;
            }

            nearMissEvaluated = true;
            if (closestDistToPlayer <= nearMissRadius)
            {
                DevLog.Action("TestDrone", "NearMiss", $"dist={closestDistToPlayer:F2}m pos=({refPoint.x:F2},{refPoint.y:F2},{refPoint.z:F2})");
                OnNearMiss?.Invoke(this, refPoint, closestDistToPlayer);
            }
        }

        private void Despawn()
        {
            resolved = true;
            active = false;
            if (Application.isPlaying)
            {
                Destroy(gameObject);
            }
        }

        private Vector3 ResolvePlayerAimPoint()
        {
            if (playerHitboxes != null && playerHitboxes.TryGetSegmentCenter("chest", out Vector3 chest))
            {
                return chest;
            }

            return playerRoot.position + new Vector3(0f, 1.08f, 0f);
        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float denom = ab.sqrMagnitude;
            if (denom <= 1e-8f)
            {
                return a;
            }

            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom);
            return a + ab * t;
        }
    }
}
