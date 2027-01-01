using System;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Single unified vertical physics, gravity, and airborne momentum solver for Niko,
    /// mirroring RigelFrix.github.io (world-loco.js + loco/move-jump.js) 1:1:
    /// - Velocity-Verlet trapezoidal integration: nextVy = max(terminalVel, vy - g * dt), dy = 0.5 * (vy + nextVy) * dt
    /// - Exact ballistic jump arc solver calibrated to RigelFrix NIKO_SCALE (2.5):
    ///   jumpGravity = 8 * apex / airDur^2, jumpV0 = 4 * apex / airDur
    /// - Crisp center-ray floor probing with thin-seam heel fallback (never stretches cliff edges)
    /// - True conserved horizontal air momentum &amp; air steering during free-fall off ledges
    /// - Swept touchdown guard (0.015m threshold, anti-tunneling) and abyss void-fall rescue.
    /// </summary>
    public sealed class CharacterGravityPhysics
    {
        public const float TouchdownTolerance = 0.015f;

        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly RaycastHit[] floorHits = new RaycastHit[16];

        private Vector3 lastSafeGroundPos;
        private float lastSafeGroundYawDeg;
        private bool hasSafeGround;

        public bool HasSafeGround => hasSafeGround;
        public Vector3 LastSafeGroundPos => lastSafeGroundPos;
        public float LastSafeGroundYawDeg => lastSafeGroundYawDeg;

        public CharacterGravityPhysics(CharacterLocomotionState locoState, CharacterLocomotionConfig locoConfig)
        {
            state = locoState;
            cfg = locoConfig;
        }

        public void RecordSafeGround(Vector3 worldPos, float yawDeg)
        {
            lastSafeGroundPos = worldPos;
            lastSafeGroundYawDeg = yawDeg;
            hasSafeGround = true;
        }

        /// <summary>
        /// Computes exact RigelFrix parabolic jump takeoff velocity and gravity so the physical arc
        /// reaches the authored world apex at mid-air and touches down cleanly at touchF.
        /// </summary>
        public static void ComputeJumpArc(
            float authoredUpMax,
            float apexScale,
            float heightScale,
            int takeoffFrame,
            int touchFrame,
            float animRate,
            out float apexWorld,
            out float jumpV0,
            out float jumpGravity)
        {
            apexWorld = Mathf.Max(0.95f, authoredUpMax * Mathf.Max(0.5f, apexScale)) * Mathf.Max(0.25f, heightScale);
            float airDur = Mathf.Max(0.28f, (Mathf.Max(1, touchFrame - takeoffFrame) / 30f) / Mathf.Max(0.25f, animRate));
            jumpGravity = (8f * apexWorld) / (airDur * airDur);
            jumpV0 = (4f * apexWorld) / airDur;
        }

        /// <summary>
        /// Exact velocity-Verlet trapezoidal vertical step matching world-loco.js &amp; move-jump.js:
        /// integrates velocity from curVy -> nextVy clamped at terminalVel and returns exact displacement dy.
        /// </summary>
        public static float IntegrateVertical(float curVy, float gravity, float terminalVel, float dt, out float nextVy)
        {
            nextVy = Mathf.Max(terminalVel, curVy - gravity * dt);
            return 0.5f * (curVy + nextVy) * dt;
        }

        /// <summary>
        /// Selects active gravity during jump arcs vs free-fall:
        /// uses ballistic jumpGravity above launch height, transitioning to fallGravity (28 m/s^2)
        /// once descending past the takeoff elevation (exact move-jump.js:627-629).
        /// </summary>
        public float ResolveJumpGravity(float currentY)
        {
            return (state.VelY < 0f && currentY < state.JumpLaunchY)
                ? cfg.fallGravity
                : state.JumpGravity;
        }

        /// <summary>
        /// Samples walkable floor directly below <paramref name="pos"/> with a crisp center raycast
        /// (no cliff-edge stretching). Falls back to a tight 0.08m heel cast only when grounded over
        /// thin collider seams so stair treads never miss.
        /// </summary>
        public bool SampleFloor(
            Transform ownerRoot,
            Vector3 pos,
            LayerMask groundLayers,
            float probeUp,
            float probeDown,
            float maxStepUpHeight,
            out float floorY)
        {
            bool airborne = state != null && (state.Airborne || state.Falling || state.JumpAirborne);
            float stepLimit = airborne ? cfg.climbAirStepUp : maxStepUpHeight;
            float maxWalkableY = pos.y + stepLimit;
            float originOffset = Mathf.Max(probeUp, stepLimit + 0.35f);
            Vector3 origin = new Vector3(pos.x, pos.y + originOffset, pos.z);
            float maxDist = originOffset + probeDown;

            float bestY = float.NegativeInfinity;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, maxDist, groundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = floorHits[i];
                if (hit.collider == null) continue;
                Transform ht = hit.collider.transform;
                if (ht == ownerRoot || ht.IsChildOf(ownerRoot)) continue;
                if (hit.normal.y < 0.55f) continue;
                if (hit.point.y > maxWalkableY) continue;
                if (hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                }
            }

            // Tight seam fallback ONLY when the center ray completely missed (e.g. hairline crack between
            // two plank/stair colliders) — never overrides a valid lower floor so cliff lips stay razor sharp.
            if (bestY <= float.NegativeInfinity)
            {
                float seamRadius = airborne ? 0.06f : 0.08f;
                hitCount = Physics.SphereCastNonAlloc(origin, seamRadius, Vector3.down, floorHits, maxDist, groundLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit hit = floorHits[i];
                    if (hit.collider == null) continue;
                    Transform ht = hit.collider.transform;
                    if (ht == ownerRoot || ht.IsChildOf(ownerRoot)) continue;
                    if (hit.normal.y < 0.55f) continue;
                    if (hit.point.y > maxWalkableY) continue;
                    if (hit.point.y > bestY)
                    {
                        bestY = hit.point.y;
                    }
                }
            }

            if (bestY > float.NegativeInfinity)
            {
                floorY = bestY;
                return true;
            }

            floorY = pos.y - 25f;
            return false;
        }

        /// <summary>
        /// Initializes free-fall state when Niko steps or slides off a ledge exceeding ledgeDropThreshold,
        /// conserving exact horizontal momentum into state.AirVel.
        /// </summary>
        public void BeginFreeFall(Vector3 rootPos)
        {
            state.Falling = true;
            state.Airborne = true;
            state.VelY = 0f;
            state.FallTimer = 0f;
            state.FallStartY = rootPos.y;
            state.FallPeakY = rootPos.y;
            state.FallEntrySpeed = state.SpeedMeter;
            state.FallFromGait = (state.GaitEvolved || state.GaitLevel >= 1.5f)
                ? 2
                : ((state.GaitLevel >= 0.5f || state.SprintIntentActive) ? 1 : 0);

            Vector3 horizDir = state.MoveDir;
            horizDir.y = 0f;
            if (horizDir.sqrMagnitude > 1e-4f)
            {
                state.AirVel = horizDir.normalized * state.SpeedMeter;
            }
            else
            {
                state.AirVel = Vector3.zero;
            }
        }

        /// <summary>
        /// Advances horizontal air velocity and yaw steering during non-jump free-fall off ledges,
        /// conserving run/sprint momentum instead of letting grounded friction freeze Niko in mid-air.
        /// </summary>
        public Vector3 StepFreeFallHorizontal(Vector3 liveInput, float dt)
        {
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;
            bool fastFall = state.FallFromGait >= 1 || state.FallEntrySpeed >= cfg.RunGaitEnter;

            if (hasInput)
            {
                float curSpd = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
                float dot = curSpd > 0.2f
                    ? ((state.AirVel.x * liveInput.x + state.AirVel.z * liveInput.z) / curSpd)
                    : 1f;

                float maxAirSpd = Mathf.Max(cfg.jogSpeed, state.FallEntrySpeed);
                bool keepFast = fastFall && dot >= 0f && state.SprintIntentActive;
                float alignedTarget = keepFast ? maxAirSpd : Mathf.Min(maxAirSpd, Mathf.Max(cfg.jogSpeed, curSpd));
                float sideOrBackCap = Mathf.Lerp(
                    cfg.idleAirSpeed,
                    Mathf.Min(maxAirSpd, cfg.jogSpeed * 0.85f),
                    Mathf.Clamp01(dot + 1f));
                float targetSpd = dot >= 0.1f ? alignedTarget : sideOrBackCap;
                float baseAccel = fastFall ? cfg.runAirAccel : cfg.airAccel;
                float accel = (curSpd > 0.3f && dot < 0.1f) ? cfg.airBrakeAccel : baseAccel;

                StepTowardAirVel(liveInput.x * targetSpd, liveInput.z * targetSpd, accel * dt);

                float steerRate = fastFall ? cfg.airSteerRate : cfg.walkAirSteerRate;
                SteerYaw(liveInput, steerRate, dt);
            }
            else
            {
                state.AirVel *= Mathf.Exp(-cfg.airReleaseDrag * dt);
                if (state.AirVel.sqrMagnitude < 0.0025f) state.AirVel = Vector3.zero;
            }

            float speed = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
            state.SpeedMeter = speed;
            if (speed > 0.15f)
            {
                state.MoveDir = new Vector3(state.AirVel.x / speed, 0f, state.AirVel.z / speed);
            }
            state.Sprint = Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);

            return new Vector3(state.AirVel.x * dt, 0f, state.AirVel.z * dt);
        }

        /// <summary>
        /// Swept vertical touchdown test: catches landings even at terminal velocity (-18 m/s)
        /// when a frame crosses from above floorY to below floorY + TouchdownTolerance.
        /// </summary>
        public static bool HasTouchedFloor(float prevY, float currentY, float velY, bool hasFloor, float floorY)
        {
            if (!hasFloor || velY > 0f) return false;
            return currentY <= floorY + TouchdownTolerance && prevY >= floorY - 0.65f;
        }

        /// <summary>
        /// Returns true when Niko has fallen into the sky abyss past voidRescueY with no ground below.
        /// </summary>
        public bool ShouldRescueFromVoid(float currentY, bool hasFloor)
        {
            return hasSafeGround && !hasFloor && currentY < cfg.voidRescueY;
        }

        private void StepTowardAirVel(float tx, float tz, float maxDelta)
        {
            float dx = tx - state.AirVel.x;
            float dz = tz - state.AirVel.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist <= maxDelta || dist < 1e-6f)
            {
                state.AirVel = new Vector3(tx, 0f, tz);
            }
            else
            {
                float k = maxDelta / dist;
                state.AirVel = new Vector3(state.AirVel.x + dx * k, 0f, state.AirVel.z + dz * k);
            }
        }

        private void SteerYaw(Vector3 liveInput, float rate, float dt)
        {
            float intentYaw = Mathf.Atan2(liveInput.x, liveInput.z);
            float curYaw = CharacterLocomotionState.WrapYawRad(state.YawRad);
            float diff = CharacterLocomotionState.WrapYawRad(intentYaw - curYaw);
            if (Mathf.Abs(Mathf.Abs(diff) - Mathf.PI) < 1e-3f)
            {
                diff = (state.FallMirror ? -1f : 1f) * Mathf.PI;
            }
            float maxStep = rate * dt;
            state.YawRad = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(diff, -maxStep, maxStep));
        }
    }
}
