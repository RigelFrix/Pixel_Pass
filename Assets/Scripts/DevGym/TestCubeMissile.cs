using System;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Fast, plain huge cube projectile launched by <see cref="TestMissileDrone"/> directly toward the player
    /// for dodge-mechanic prototyping. Uses swept-segment 15-OBB hurtbox detection (<see cref="CharacterHitboxes"/>)
    /// with cylinder fallback, world collision, near-miss tracking, and an optional
    /// <see cref="CanHitPlayerPredicate"/> hook for dodge invulnerability frames.
    /// Implements <see cref="ICounterableProjectile"/> so Niko can snatch it mid-air, spin it, and hurl it back.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Test Cube Missile")]
    public sealed class TestCubeMissile : MonoBehaviour, ICounterableProjectile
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
        [SerializeField] private float playerHitShake = 0.20f;
        [Min(0f)]
        [SerializeField] private float playerHitVerticalDip = 0.08f;
        [SerializeField] private Transform visualCube;

        private static Material sharedCounterTrailMaterial;

        private Transform ownerRoot;
        private Transform playerRoot;
        private CharacterHitboxes playerHitboxes;
        private CameraImpulseFeedback cameraImpulse;
        private TrailRenderer counterTrail;
        private Vector3 velocity;
        private float age;
        private bool active;
        private bool resolved;
        private bool nearMissEvaluated;
        private bool counterIntercepting;
        private bool counterCaught;
        private bool counterReturned;
        private bool counterSlipped;
        private float visualHalfExtent = 0.5f;
        private Transform returnTargetRoot;
        private Vector3 returnTargetPoint;
        private Action<Vector3> onCounterTargetHit;
        private float closestDistToPlayer = float.PositiveInfinity;
        private Vector3 closestPointToPlayer;

        private readonly RaycastHit[] worldHits = new RaycastHit[8];

        /// <summary>Optional hook for upcoming dodge i-frames. Return false to let the cube pass cleanly through the player.</summary>
        public Func<TestCubeMissile, bool> CanHitPlayerPredicate { get; set; }

        public event Action<TestCubeMissile, Vector3, string> OnHitPlayer;
        public event Action<TestCubeMissile, Vector3> OnHitWorld;
        public event Action<TestCubeMissile, Vector3, float> OnNearMiss;
        public event Action<TestCubeMissile, Vector3> OnCounterHitTarget;

        public Vector3 Velocity => velocity;
        public bool IsActive => active && !resolved;
        public bool IsCounterIntercepting => counterIntercepting;
        public bool IsCounterCaught => counterCaught;
        public bool IsCounterReturned => counterReturned;
        public bool IsCounterSlipped => counterSlipped;
        public bool CanBeCounterCaught => active && !resolved && !counterIntercepting && !counterCaught && !counterReturned && !counterSlipped;
        public Vector3 WorldPosition => transform.position;
        public float SurfaceRadius => visualHalfExtent;
        public float Speed => speed;
        public float HitRadius => hitRadius;
        public float NearMissRadius => nearMissRadius;

        private TrailRenderer EnsureCounterTrail()
        {
            if (counterTrail != null) return counterTrail;
            if (!Application.isPlaying) return null;

            counterTrail = GetComponent<TrailRenderer>();
            if (counterTrail == null)
            {
                counterTrail = gameObject.AddComponent<TrailRenderer>();
            }

            if (sharedCounterTrailMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh != null)
                {
                    sharedCounterTrailMaterial = new Material(sh) { name = "CounterSwingArcTrailMat" };
                }
            }

            counterTrail.sharedMaterial = sharedCounterTrailMaterial;
            counterTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            counterTrail.receiveShadows = false;
            counterTrail.minVertexDistance = 0.08f;
            counterTrail.numCornerVertices = 3;
            counterTrail.numCapVertices = 2;
            counterTrail.alignment = LineAlignment.View;

            Gradient grad = new();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.98f, 0.88f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.82f, 0.36f), 0.45f),
                    new GradientColorKey(new Color(1.00f, 0.52f, 0.16f), 1.00f),
                },
                new[]
                {
                    new GradientAlphaKey(0.92f, 0.00f),
                    new GradientAlphaKey(0.62f, 0.45f),
                    new GradientAlphaKey(0.00f, 1.00f),
                });
            counterTrail.colorGradient = grad;
            counterTrail.emitting = false;
            return counterTrail;
        }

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
            CharacterHitboxes targetHitboxes,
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
            counterIntercepting = false;
            counterCaught = false;
            counterReturned = false;
            counterSlipped = false;
            returnTargetRoot = null;
            returnTargetPoint = Vector3.zero;
            onCounterTargetHit = null;
            closestDistToPlayer = float.PositiveInfinity;
            closestPointToPlayer = launchOrigin;
            if (counterTrail != null)
            {
                counterTrail.emitting = false;
                counterTrail.Clear();
            }

            Vector3 dir = velocity.normalized;
            transform.SetPositionAndRotation(launchOrigin, Quaternion.LookRotation(dir, Vector3.up));
            float scale = Mathf.Max(0.15f, visualScale);
            visualHalfExtent = scale * 0.5f;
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
            CharacterHitboxes targetHitboxes,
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

        public void BeginCounterIntercept()
        {
            if (!CanBeCounterCaught) return;

            // Claim for flank interception while keeping 100% REAL unmodified flight velocity & trajectory!
            counterIntercepting = true;
            nearMissEvaluated = true;
        }

        public void CancelCounterIntercept()
        {
            if (!counterIntercepting || resolved) return;

            counterIntercepting = false;
        }

        public void BeginCounterCatch(Vector3 catchWorldPos)
        {
            if (resolved || counterCaught || counterReturned || !active) return;

            counterIntercepting = false;
            counterCaught = true;
            counterReturned = false;
            nearMissEvaluated = true;
            age = 0f;
            // Preserve live velocity continuity (do NOT zero velocity on catch!); only sync position if needed.
            if ((transform.position - catchWorldPos).sqrMagnitude > 1e-8f)
            {
                transform.position = catchWorldPos;
            }

            TrailRenderer tr = EnsureCounterTrail();
            if (tr != null)
            {
                tr.Clear();
                tr.time = 0.24f;
                tr.startWidth = Mathf.Clamp(visualHalfExtent * 0.42f, 0.20f, 0.52f);
                tr.endWidth = 0.04f;
                tr.emitting = true;
            }
        }

        public void UpdateCounterHold(Vector3 worldPos, Quaternion worldRot, Vector3 orbitalVelocity, float spinAngleDeg)
        {
            if (!counterCaught || resolved) return;

            transform.position = worldPos;
            // Keep the exact contacted flat side wall flush against Niko's palm (zero artificial axial tumble
            // during the grip so corners never clip through his hand; axial roll starts only after release!).
            transform.rotation = worldRot;
            velocity = orbitalVelocity;
            if (orbitalVelocity.sqrMagnitude > 1e-4f)
            {
                speed = orbitalVelocity.magnitude;
            }

            if (counterTrail != null)
            {
                bool swinging = Mathf.Abs(spinAngleDeg) > 1f;
                float baseW = Mathf.Clamp(visualHalfExtent * 0.55f, 0.26f, 0.62f);
                counterTrail.startWidth = swinging ? baseW : baseW * 0.55f;
                counterTrail.time = swinging ? 0.26f : 0.14f;
                counterTrail.emitting = true;
            }
        }

        public void ReleaseCounterThrow(
            Vector3 releaseWorldPos,
            Vector3 targetWorldPos,
            Transform targetRoot,
            float returnSpeed,
            Action<Vector3> onHitTarget = null)
        {
            if (resolved) return;

            counterIntercepting = false;
            counterCaught = false;
            counterReturned = true;
            active = true;
            age = 0f;
            maxLifetime = Mathf.Max(maxLifetime, 3.0f);
            gravity = 0f;
            homingTurnRateDeg = 0f;
            returnTargetRoot = targetRoot;
            returnTargetPoint = targetWorldPos;
            onCounterTargetHit = onHitTarget;

            TrailRenderer tr = EnsureCounterTrail();
            if (tr != null)
            {
                tr.startWidth = 0.50f;
                tr.endWidth = 0.04f;
                tr.time = 0.22f;
                tr.emitting = true;
            }

            Vector3 toTarget = targetWorldPos - releaseWorldPos;
            Vector3 dir = toTarget.sqrMagnitude > 1e-5f ? toTarget.normalized : transform.forward;
            float spd = Mathf.Max(12f, returnSpeed > 1f ? returnSpeed : speed * 1.45f);
            speed = spd;
            velocity = dir * spd;
            transform.SetPositionAndRotation(releaseWorldPos, Quaternion.LookRotation(dir, Vector3.up));
            DevLog.Action("Counter", "ProjectileThrown", $"speed={spd:F1} origin=({releaseWorldPos.x:F2},{releaseWorldPos.y:F2},{releaseWorldPos.z:F2}) target=({targetWorldPos.x:F2},{targetWorldPos.y:F2},{targetWorldPos.z:F2})");
        }

        public void ReleaseCounterSlip(Vector3 releaseWorldPos, Vector3 slipVelocity)
        {
            if (resolved) return;

            counterIntercepting = false;
            counterCaught = false;
            counterReturned = false;
            counterSlipped = true;
            nearMissEvaluated = true;
            active = true;
            age = 0f;
            maxLifetime = Mathf.Max(maxLifetime, 3.0f);
            gravity = 10.5f;
            homingTurnRateDeg = 0f;
            returnTargetRoot = null;
            returnTargetPoint = Vector3.zero;
            onCounterTargetHit = null;

            Vector3 vel = slipVelocity.sqrMagnitude > 1f ? slipVelocity : transform.forward * Mathf.Max(18f, speed);
            speed = vel.magnitude;
            velocity = vel;
            transform.SetPositionAndRotation(releaseWorldPos, Quaternion.LookRotation(vel.normalized, Vector3.up));

            TrailRenderer tr = EnsureCounterTrail();
            if (tr != null)
            {
                Gradient slipGrad = new();
                slipGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.00f, 0.56f, 0.28f), 0.00f),
                        new GradientColorKey(new Color(0.92f, 0.24f, 0.16f), 0.55f),
                        new GradientColorKey(new Color(0.45f, 0.12f, 0.10f), 1.00f),
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.85f, 0.00f),
                        new GradientAlphaKey(0.50f, 0.55f),
                        new GradientAlphaKey(0.00f, 1.00f),
                    });
                tr.colorGradient = slipGrad;
                tr.startWidth = 0.36f;
                tr.endWidth = 0.03f;
                tr.time = 0.20f;
                tr.emitting = true;
            }

            DevLog.Action("Counter", "ProjectileSlipped",
                $"speed={speed:F1} origin=({releaseWorldPos.x:F2},{releaseWorldPos.y:F2},{releaseWorldPos.z:F2}) vel=({vel.x:F1},{vel.y:F1},{vel.z:F1})");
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

            if (counterCaught)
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

            if (counterReturned)
            {
                StepCounterReturned(dt);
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

            // 2. Swept check against player hurtboxes (zero tunneling even at 38+ m/s; skipped while Niko
            //    is actively executing an aerial flank interception or after a grip-slip breakaway)
            if (!counterIntercepting && !counterSlipped && playerRoot != null && (CanHitPlayerPredicate == null || CanHitPlayerPredicate(this)))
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

            // 4. Advance cube along trajectory (wild off-axis tumble when slipped; steady flight otherwise)
            transform.position = endPos;
            if (velocity.sqrMagnitude > 1e-6f)
            {
                transform.rotation = counterSlipped
                    ? Quaternion.LookRotation(velocity.normalized, Vector3.up) * Quaternion.Euler(age * 460f, age * 310f, age * 640f)
                    : Quaternion.LookRotation(velocity.normalized, Vector3.up);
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

        private void StepCounterReturned(float dt)
        {
            Vector3 startPos = transform.position;
            bool hasLockedTarget = returnTargetRoot != null;

            // ONLY apply homing course-lock and target-proximity snap when manually locked onto a target!
            // Unlocked free-aim cursor throws fly 100% straight along the cursor aim vector with ZERO
            // automatic redirection toward the original shooter or any nearby enemy.
            if (hasLockedTarget)
            {
                Vector3 liveAim = new(returnTargetRoot.position.x, returnTargetPoint.y, returnTargetRoot.position.z);
                Vector3 toAim = liveAim - startPos;
                if (toAim.sqrMagnitude > 0.04f)
                {
                    float mag = velocity.magnitude;
                    Vector3 curDir = mag > 1e-4f ? velocity / mag : transform.forward;
                    Vector3 steered = Vector3.RotateTowards(curDir, toAim.normalized, 180f * Mathf.Deg2Rad * dt, 0f);
                    velocity = steered.normalized * mag;
                }
            }

            Vector3 stepDelta = velocity * dt;
            float stepDist = stepDelta.magnitude;
            Vector3 endPos = startPos + stepDelta;

            // 1. Locked-target swept proximity check (generous radius so locked counter throws connect cleanly)
            if (hasLockedTarget)
            {
                Vector3 liveAim = new(returnTargetRoot.position.x, returnTargetPoint.y, returnTargetRoot.position.z);
                Vector3 closestOnSeg = ClosestPointOnSegment(startPos, endPos, liveAim);
                float hitThresh = Mathf.Max(1.35f, hitRadius * 2.15f);
                if (Vector3.Distance(closestOnSeg, liveAim) <= hitThresh)
                {
                    HandleCounterTargetHit(closestOnSeg, returnTargetRoot);
                    return;
                }
            }

            // 2. Swept physics check against enemies & solid world geometry (sorted by closest real hit!)
            if (stepDist > 1e-5f)
            {
                float castRadius = Mathf.Max(0.18f, hitRadius * 0.55f);
                int count = Physics.SphereCastNonAlloc(
                    startPos,
                    castRadius,
                    stepDelta / stepDist,
                    worldHits,
                    stepDist,
                    worldLayers,
                    QueryTriggerInteraction.Ignore);

                float bestDist = float.PositiveInfinity;
                Vector3 bestPt = endPos;
                Transform bestHitTransform = null;
                bool bestIsTarget = false;

                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = worldHits[i];
                    if (h.collider == null || h.collider.isTrigger) continue;
                    Transform ht = h.collider.transform;
                    if (ht == transform || ht.IsChildOf(transform)) continue;
                    if (playerRoot != null && (ht == playerRoot || ht.IsChildOf(playerRoot))) continue;

                    bool isLockedHit = hasLockedTarget && (ht == returnTargetRoot || ht.IsChildOf(returnTargetRoot));
                    bool isFreeAimEnemyHit = !hasLockedTarget && (
                        (ownerRoot != null && (ht == ownerRoot || ht.IsChildOf(ownerRoot))) ||
                        ht.GetComponentInParent<CameraTargetable>() != null ||
                        ht.GetComponentInParent<ICounterableProjectileThreat>() != null ||
                        ht.GetComponentInParent<ICameraCombatActor>() != null);

                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        bestPt = h.point;
                        bestHitTransform = ht;
                        bestIsTarget = isLockedHit || isFreeAimEnemyHit;
                    }
                }

                if (bestHitTransform != null)
                {
                    if (bestIsTarget)
                    {
                        HandleCounterTargetHit(bestPt, bestHitTransform);
                    }
                    else
                    {
                        HandleWorldHit(bestPt);
                    }
                    return;
                }
            }

            transform.position = endPos;
            if (velocity.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, age * 720f);
            }
        }

        private void HandleCounterTargetHit(Vector3 hitPoint, Transform hitTransform = null)
        {
            transform.position = hitPoint;
            if (cameraImpulse != null)
            {
                cameraImpulse.AddShake(0.14f);
                cameraImpulse.AddVerticalImpact(0.055f);
            }
            DevLog.Action("Counter", "ReturnedProjectileHit", $"target={(hitTransform != null ? hitTransform.name : "locked")} pos=({hitPoint.x:F2},{hitPoint.y:F2},{hitPoint.z:F2})");

            bool hitOriginalOwner = hitTransform == null ||
                (ownerRoot != null && (hitTransform == ownerRoot || hitTransform.IsChildOf(ownerRoot) || ownerRoot.IsChildOf(hitTransform)));
            if (hitOriginalOwner || returnTargetRoot != null)
            {
                onCounterTargetHit?.Invoke(hitPoint);
            }
            else
            {
                ICounterableProjectileThreat otherThreat = hitTransform.GetComponentInParent<ICounterableProjectileThreat>();
                otherThreat?.NotifyCounterProjectileHit(-1, hitPoint);
            }

            OnCounterHitTarget?.Invoke(this, hitPoint);
            Despawn();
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
            counterIntercepting = false;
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
