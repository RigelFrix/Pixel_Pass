using UnityEngine;

namespace EtherealStar.Npc
{
    /// <summary>
    /// Explicit single-owner movement mode so steering locomotion, committed attack/ability
    /// displacement (curve or animation root motion), and impact knockback never fight over
    /// the NPC's Transform position.
    /// </summary>
    public enum NpcMovementAuthority
    {
        MotorDriven = 0,
        ActionDriven = 1,
        ImpactKnockback = 2
    }

    /// <summary>
    /// Single-owner grounded locomotion &amp; displacement motor for humanoid NPCs.
    /// All planar motion (steering, attack lunges, optional Animator root motion, and knockback)
    /// flows through this component, which maintains smooth acceleration, personal-space separation,
    /// arena tether bounds, and ground-height clamping. Exposes realized planar &amp; local velocities
    /// so <see cref="HumanoidNpcAnimationDriver"/> matches stride animations to actual ground travel.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/NPC/Humanoid NPC Motor")]
    public sealed class HumanoidNpcMotor : MonoBehaviour
    {
        [SerializeField] private HumanoidNpcCombatConfig config;

        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private Vector3 planarVelocity;
        private Vector3 knockbackVelocity;
        private Vector3 pendingRootMotionDelta;
        private float signedTurnRateDeg;
        private float previousYawDeg;
        private bool isTurningInPlace;
        private int turnInPlaceDirection; // -1 = left, +1 = right
        private bool isGrounded = true;
        private bool initialized;

        public NpcMovementAuthority Authority { get; private set; } = NpcMovementAuthority.MotorDriven;
        public Vector3 SpawnPosition => spawnPosition;
        public Quaternion SpawnRotation => spawnRotation;
        public Vector3 PlanarVelocity => planarVelocity;
        public Vector3 KnockbackVelocity => knockbackVelocity;
        public float PlanarSpeed => new Vector2(planarVelocity.x, planarVelocity.z).magnitude;
        public Vector3 LocalVelocity => transform.InverseTransformDirection(planarVelocity);
        public float SignedTurnRateDeg => signedTurnRateDeg;
        public bool IsTurningInPlace => isTurningInPlace;
        public int TurnInPlaceDirection => turnInPlaceDirection;
        public bool IsGrounded => isGrounded;

        public void Configure(HumanoidNpcCombatConfig combatConfig)
        {
            if (combatConfig != null) config = combatConfig;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (initialized) return;
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            previousYawDeg = transform.eulerAngles.y;
            initialized = true;
        }

        public void ResetHomeAnchor()
        {
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
        }

        public void SetAuthority(NpcMovementAuthority authority)
        {
            EnsureInitialized();
            if (Authority == authority) return;
            Authority = authority;
            if (authority != NpcMovementAuthority.MotorDriven)
            {
                isTurningInPlace = false;
                turnInPlaceDirection = 0;
            }
        }

        /// <summary>
        /// Queues a root-motion planar delta captured from an Animator clip's OnAnimatorMove().
        /// Consumed strictly when <see cref="Authority"/> is <see cref="NpcMovementAuthority.ActionDriven"/>.
        /// </summary>
        public void EnqueueAnimatorRootMotion(Vector3 worldDeltaPos)
        {
            worldDeltaPos.y = 0f;
            pendingRootMotionDelta += worldDeltaPos;
        }

        public Vector3 ConsumePendingRootMotion()
        {
            Vector3 d = pendingRootMotionDelta;
            pendingRootMotionDelta = Vector3.zero;
            return d;
        }

        public void ClearPendingRootMotion()
        {
            pendingRootMotionDelta = Vector3.zero;
        }

        public void ApplyKnockbackVelocity(Vector3 worldVelocity)
        {
            EnsureInitialized();
            worldVelocity.y = 0f;
            knockbackVelocity = worldVelocity;
            planarVelocity = worldVelocity;
            Authority = NpcMovementAuthority.ImpactKnockback;
        }

        public void ClearKnockback()
        {
            knockbackVelocity = Vector3.zero;
        }

        /// <summary>
        /// Steps motor-driven planar locomotion toward <paramref name="desiredWorldVelocity"/> and
        /// rotates smoothly toward <paramref name="desiredFacingDir"/>, reporting realized velocity
        /// back to the animation layer to avoid foot sliding.
        /// </summary>
        public void StepLocomotion(
            Vector3 desiredWorldVelocity,
            Vector3 desiredFacingDir,
            float turnRateDegPerSec,
            Transform separationTarget,
            float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();
            Authority = NpcMovementAuthority.MotorDriven;
            ClearPendingRootMotion();

            NpcLocomotionProfile loco = config != null ? config.locomotion : null;
            float accel = loco != null ? loco.acceleration : 11.5f;
            float decel = loco != null ? loco.deceleration : 15.0f;

            desiredWorldVelocity.y = 0f;
            bool accelerating = desiredWorldVelocity.sqrMagnitude > planarVelocity.sqrMagnitude;
            float rate = accelerating ? accel : decel;
            planarVelocity = Vector3.MoveTowards(planarVelocity, desiredWorldVelocity, rate * dt);

            Vector3 before = transform.position;
            ApplyPlanarDisplacementInternal(planarVelocity * dt, separationTarget, allowPushOut: true);
            Vector3 realizedDelta = transform.position - before;
            realizedDelta.y = 0f;
            planarVelocity = realizedDelta / dt;

            StepFacing(desiredFacingDir, turnRateDegPerSec, allowTurnInPlaceState: true, dt);
        }

        /// <summary>
        /// Steps committed attack/ability displacement (either curve-driven lunge or Animator root motion)
        /// through the same grounded, separation-safe movement pipeline.
        /// </summary>
        public void StepActionDisplacement(
            Vector3 worldDelta,
            Vector3 optionalFacingDir,
            float optionalTurnRateDeg,
            Transform separationTarget,
            float dt,
            int forcedTurnSign = 0)
        {
            if (dt <= 0f) return;
            EnsureInitialized();
            Authority = NpcMovementAuthority.ActionDriven;
            isTurningInPlace = false;
            turnInPlaceDirection = 0;

            worldDelta.y = 0f;
            Vector3 before = transform.position;
            ApplyPlanarDisplacementInternal(worldDelta, separationTarget, allowPushOut: true);
            Vector3 realizedDelta = transform.position - before;
            realizedDelta.y = 0f;
            planarVelocity = realizedDelta / dt;

            if (optionalTurnRateDeg > 0.01f && optionalFacingDir.sqrMagnitude > 1e-4f)
            {
                StepFacing(optionalFacingDir, optionalTurnRateDeg, allowTurnInPlaceState: false, dt, forcedTurnSign);
            }
            else
            {
                UpdateObservedTurnRate(dt);
            }
        }

        /// <summary>
        /// Steps decaying grounded knockback slide while respecting arena tether and ground contact.
        /// </summary>
        public void StepKnockback(float decayRate, float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();
            Authority = NpcMovementAuthority.ImpactKnockback;
            isTurningInPlace = false;
            turnInPlaceDirection = 0;
            ClearPendingRootMotion();

            Vector3 before = transform.position;
            if (knockbackVelocity.sqrMagnitude > 1e-4f)
            {
                ApplyPlanarDisplacementInternal(knockbackVelocity * dt, separationTarget: null, allowPushOut: false);
                knockbackVelocity *= Mathf.Exp(-Mathf.Max(0.5f, decayRate) * dt);
                if (knockbackVelocity.sqrMagnitude < 0.002f) knockbackVelocity = Vector3.zero;
            }

            Vector3 realizedDelta = transform.position - before;
            realizedDelta.y = 0f;
            planarVelocity = realizedDelta / dt;
            UpdateObservedTurnRate(dt);
        }

        /// <summary>
        /// Smoothly turns the NPC toward <paramref name="desiredFacingDir"/> without moving horizontally.
        /// </summary>
        public void StepFacing(Vector3 desiredFacingDir, float turnRateDegPerSec, bool allowTurnInPlaceState, float dt, int forcedTurnSign = 0)
        {
            if (dt <= 0f) return;
            EnsureInitialized();

            desiredFacingDir.y = 0f;
            if (desiredFacingDir.sqrMagnitude > 1e-4f)
            {
                desiredFacingDir.Normalize();
                float signedAngle = Vector3.SignedAngle(transform.forward, desiredFacingDir, Vector3.up);
                float absAngle = Mathf.Abs(signedAngle);

                NpcLocomotionProfile loco = config != null ? config.locomotion : null;
                float enterThresh = loco != null ? loco.turnInPlaceThresholdDeg : 52f;
                float exitThresh = loco != null ? loco.turnInPlaceCompleteDeg : 14f;

                if (allowTurnInPlaceState && PlanarSpeed < 0.35f)
                {
                    if (!isTurningInPlace && absAngle >= enterThresh)
                    {
                        isTurningInPlace = true;
                        turnInPlaceDirection = signedAngle >= 0f ? 1 : -1;
                    }
                    else if (isTurningInPlace && absAngle <= exitThresh)
                    {
                        isTurningInPlace = false;
                        turnInPlaceDirection = 0;
                    }
                }
                else
                {
                    isTurningInPlace = false;
                    turnInPlaceDirection = 0;
                }

                float maxStep = Mathf.Max(0f, turnRateDegPerSec) * dt;
                if (forcedTurnSign != 0 && absAngle > 1.5f)
                {
                    float directionalAngle = forcedTurnSign > 0
                        ? (signedAngle >= 0f ? signedAngle : 360f + signedAngle)
                        : (signedAngle <= 0f ? -signedAngle : 360f - signedAngle);
                    float stepDeg = Mathf.Min(directionalAngle, maxStep);
                    transform.rotation = Quaternion.AngleAxis(forcedTurnSign > 0 ? stepDeg : -stepDeg, Vector3.up) * transform.rotation;
                }
                else
                {
                    Quaternion targetRot = Quaternion.LookRotation(desiredFacingDir, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, maxStep);
                }
            }
            else
            {
                isTurningInPlace = false;
                turnInPlaceDirection = 0;
            }

            UpdateObservedTurnRate(dt);
        }

        private void ApplyPlanarDisplacementInternal(Vector3 planarDelta, Transform separationTarget, bool allowPushOut)
        {
            Vector3 nextPos = transform.position + new Vector3(planarDelta.x, 0f, planarDelta.z);

            NpcLocomotionProfile loco = config != null ? config.locomotion : null;
            float personalSpace = loco != null ? loco.personalSpaceRadius : 1.15f;
            float tetherRadius = loco != null ? loco.maxArenaTetherRadius : 18.0f;

            // Keep solid minimum separation so the NPC never walks inside the player's body capsule
            if (allowPushOut && separationTarget != null && personalSpace > 0.25f)
            {
                Vector3 fromTarget = nextPos - separationTarget.position;
                fromTarget.y = 0f;
                float dist = fromTarget.magnitude;
                if (dist < personalSpace)
                {
                    Vector3 pushDir = dist > 1e-4f ? fromTarget / dist : -transform.forward;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 1e-4f) pushDir = Vector3.back;
                    pushDir.Normalize();
                    nextPos = new Vector3(
                        separationTarget.position.x + pushDir.x * personalSpace,
                        nextPos.y,
                        separationTarget.position.z + pushDir.z * personalSpace);
                }
            }

            // Optional arena tether (keeps sparring dummy inside combat pad; set 0 for free-roaming NPCs)
            if (tetherRadius > 0.5f)
            {
                Vector3 fromSpawn = nextPos - spawnPosition;
                fromSpawn.y = 0f;
                if (fromSpawn.magnitude > tetherRadius)
                {
                    fromSpawn = fromSpawn.normalized * tetherRadius;
                    nextPos = new Vector3(spawnPosition.x + fromSpawn.x, nextPos.y, spawnPosition.z + fromSpawn.z);
                    if (Authority == NpcMovementAuthority.ImpactKnockback)
                    {
                        knockbackVelocity *= 0.25f;
                    }
                }
            }

            // Ground probe clamping (ignoring our own colliders)
            nextPos.y = SampleGroundHeight(nextPos, out isGrounded);
            transform.position = nextPos;
        }

        private float SampleGroundHeight(Vector3 probePos, out bool foundGround)
        {
            NpcLocomotionProfile loco = config != null ? config.locomotion : null;
            float probeUp = loco != null ? loco.groundProbeUp : 0.85f;
            float probeDown = loco != null ? loco.groundProbeDown : 2.2f;
            LayerMask mask = loco != null ? loco.groundLayers : (LayerMask)~0;

            Vector3 origin = new(probePos.x, probePos.y + probeUp, probePos.z);
            float maxDist = probeUp + probeDown;

            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDist, mask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            float bestY = probePos.y;
            foundGround = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestY = hits[i].point.y;
                    foundGround = true;
                }
            }

            return foundGround ? bestY : probePos.y;
        }

        private void UpdateObservedTurnRate(float dt)
        {
            float yaw = transform.eulerAngles.y;
            float deltaYaw = Mathf.DeltaAngle(previousYawDeg, yaw);
            previousYawDeg = yaw;
            signedTurnRateDeg = dt > 1e-5f ? deltaYaw / dt : 0f;
        }
    }
}
