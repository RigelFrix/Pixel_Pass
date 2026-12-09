using System;
using System.Collections.Generic;
using Niko.Character;
using Niko.Locomotion;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Combat
{
    /// <summary>
    /// Decoupled combat / attack action sub-controller running on Niko's existing single-clock
    /// PlayableGraph without mixing attack logic into core movement sub-controllers.
    ///
    /// Two Evolved-Sprint Tornado Kick variants on the same trigger (Key.K):
    /// 1. Grounded Tornado Kick (GroundedTornadoKick): triggered while GROUNDED in Evolved Sprint.
    ///    Performs the @jankyanims planted-foot CCW pivot wind-up (f00..f18) on the floor, launches
    ///    upward at takeoffFrame, strikes dead-center forward (f30) with 45ms hitstop, carries full
    ///    continuous CCW rotational leg follow-through, and transitions seamlessly into FlipKickRecovery.
    /// 2. Mid-Air Tornado Kick (RunningFlipKick): triggered while MID-AIR out of an Evolved Sprint
    ///    jump/fall (max once per airtime). Performs an instant aerial CCW spin, dead-center forward
    ///    volley strike (f23) with 45ms hitstop, continuous CCW leg follow-through, and hands off to
    ///    FlipKickRecovery on touchdown or FallRun if still high in the air.
    /// </summary>
    public sealed class NikoAttackController
    {
        private const float EntryBlendSec = 0.065f;
        private const float ExitBlendSec = 0.12f;
        private const float ImpactHitstopSec = 0.045f;
        private const float LaunchUpPopMinVy = 4.6f;
        private const float LaunchUpPopCarry = 0.32f;
        private const float GroundedLaunchUpVy = 8.4f;
        private const float MinLaunchHorizSpeed = 8.4f;
        private const float MaxLaunchHorizSpeed = 11.2f;
        private const float TouchdownEnableNorm = 0.84f;
        private const float MaxLandingWaitSec = 0.28f;

        public readonly struct SegmentedSquashStretch
        {
            public readonly float PelvisSy;
            public readonly float SpineSy;
            public readonly float RightLegSy;
            public readonly float LeftLegSy;
            public readonly float ArmsSy;

            public SegmentedSquashStretch(float pelvisSy, float spineSy, float rightLegSy, float leftLegSy, float armsSy)
            {
                PelvisSy = pelvisSy;
                SpineSy = spineSy;
                RightLegSy = rightLegSy;
                LeftLegSy = leftLegSy;
                ArmsSy = armsSy;
            }
        }

        private static readonly string[] DrivenScaleBones =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Head",
            "RightUpLeg", "RightLeg", "RightFoot",
            "LeftUpLeg", "LeftLeg",
            "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
        };

        private static readonly Color StrikeSmearSheen = new(0.32f, 0.24f, 0.16f, 1f);

        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        private float launchHorizSpeed;
        private bool smearWasDriven;
        private bool boneScaleWasDriven;
        private bool attackGroundedWindup;
        private bool attackPivotDustFired;
        private float prevGroundedRootFwd;
        private float prevRecoveryRootFwd;
        private bool recRollDustFired;
        private bool recApexDustFired;
        private bool recHandPushFired;
        private bool recoveryWallBlocked;

        /// <summary>
        /// Fired once per attack at the clip's authored contact frame (worldImpactPos, worldKickDir).
        /// Gameplay systems (ball return physics, hit detection, hitstop) subscribe here independently.
        /// </summary>
        public event Action<Vector3, Vector3> OnAttackImpact;

        /// <summary>
        /// Fired when an attack starts (worldStartPos, worldDir, timeToImpactSec, predictedImpactWorldPos).
        /// Used by optional test visualizers such as <see cref="AttackTestBallPreview"/>.
        /// </summary>
        public event Action<Vector3, Vector3, float, Vector3> OnAttackStarted;

        public NikoAttackController(
            NikoLocoState locoState,
            NikoLocoConfig config,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            NikoStrideClock clock)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
        }

        public string RejectReason(bool hasLockTarget)
        {
            if (library == null) return "no-clip";
            if (state.Attacking) return "busy-attack";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Rolling || state.Turning180 || state.HardLanding || state.MediumLanding) return "busy-special";
            if (hasLockTarget) return "lock";

            bool isGroundedFree = !state.Airborne && !state.Jumping && !state.Falling;
            if (isGroundedFree)
            {
                if (library.GetClip(NikoClipId.GroundedTornadoKick) == null) return "no-clip";
                bool groundedEvolved = state.GaitEvolved || state.EvolvedGraceT > 0f;
                if (!groundedEvolved) return "requires-evolved-sprint";
                return null;
            }

            if (library.GetClip(NikoClipId.RunningFlipKick) == null) return "no-clip";
            if (state.AttackAirUsed) return "air-used";

            bool inMidAirJump = state.Jumping && state.JumpAirborne && !state.JumpLanded;
            bool inMidAirFall = state.Falling && state.Airborne;
            if (!inMidAirJump && !inMidAirFall) return "not-airborne";

            bool fromEvolvedSprint = (inMidAirJump && state.JumpFromGait >= 2) ||
                                     (inMidAirFall && state.FallFromGait >= 2);
            if (!fromEvolvedSprint) return "requires-evolved-sprint";

            return null;
        }

        public bool RequestFlipKick(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget)
        {
            string reason = RejectReason(hasLockTarget);
            if (reason != null)
            {
                DevLog.Event("Attack", "Reject", $"reason={reason} air={state.Airborne} evolved={state.GaitEvolved} jumpGait={state.JumpFromGait} fallGait={state.FallFromGait}");
                return false;
            }

            bool groundedVariant = !state.Airborne && !state.Jumping && !state.Falling;

            Vector3 dir;
            if (liveInput.sqrMagnitude > 0.04f)
            {
                dir = new Vector3(liveInput.x, 0f, liveInput.z).normalized;
            }
            else if (state.AirVel.sqrMagnitude > 0.04f)
            {
                dir = new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized;
            }
            else if (root != null)
            {
                dir = new Vector3(root.forward.x, 0f, root.forward.z);
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            }
            else
            {
                dir = state.MoveDir.sqrMagnitude > 1e-4f
                    ? new Vector3(state.MoveDir.x, 0f, state.MoveDir.z).normalized
                    : Vector3.forward;
            }

            float curHorizSpeed = Mathf.Max(
                state.SpeedMeter,
                new Vector2(state.AirVel.x, state.AirVel.z).magnitude,
                state.JumpEntrySpeed,
                state.FallEntrySpeed);
            launchHorizSpeed = Mathf.Clamp(
                Mathf.Max(curHorizSpeed, cfg != null ? cfg.sprintSpeed * 0.94f : 9.6f),
                MinLaunchHorizSpeed,
                MaxLaunchHorizSpeed);

            float startY = root != null ? root.position.y : 0f;
            float startVy = groundedVariant ? 0f : Mathf.Max(state.VelY * LaunchUpPopCarry, LaunchUpPopMinVy);

            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Stopping = false;
            state.StopWeight = 0f;

            NikoClipId chosenClip = groundedVariant ? NikoClipId.GroundedTornadoKick : NikoClipId.RunningFlipKick;
            float fallbackDur = groundedVariant ? 1.1167f : 0.7333f;
            float clipDur = library.GetDuration(chosenClip, fallbackDur);

            state.Airborne = !groundedVariant;
            state.VelY = startVy;
            state.FallPeakY = groundedVariant ? startY : Mathf.Max(state.FallPeakY, startY);
            state.FallFromGait = 2;
            state.FallEntrySpeed = launchHorizSpeed;
            state.AirVel = groundedVariant ? Vector3.zero : (dir * launchHorizSpeed);

            float yaw = Mathf.Atan2(dir.x, dir.z);

            state.Attacking = true;
            state.AttackAirUsed = !groundedVariant;
            state.AttackClip = chosenClip;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.25f, clipDur);
            state.AttackWeight = 1f;
            state.AttackDir = dir;
            state.AttackImpactFired = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackFromGait = 2;
            state.AttackInRecovery = false;
            state.YawRad = yaw;
            state.MoveDir = dir;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.ClimbLookWeight = 0f;

            attackGroundedWindup = groundedVariant;
            attackPivotDustFired = false;
            prevGroundedRootFwd = groundedVariant ? SampleGroundedKickRootForwardMeters(0f) : 0f;
            prevRecoveryRootFwd = 0f;
            recRollDustFired = false;
            recApexDustFired = false;
            recHandPushFired = false;
            recoveryWallBlocked = false;

            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            }

            poseInertia?.CaptureLive(rig);
            poseInertia?.Play(groundedVariant ? "roll-out" : "jump-in", EntryBlendSec);

            // Predict exact 3D mid-air impact point at contactFrame so test ball / gameplay hooks align 1:1
            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;
            float timeToImpact = contactNorm * state.AttackDur;
            Vector3 startPos = root != null ? root.position : Vector3.zero;
            Quaternion launchRot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            Vector3 predictedRootAtContact = groundedVariant
                ? SimulateGroundedToAirTrajectory(startPos, dir, launchHorizSpeed, state.AttackDur, takeoffNorm, contactNorm)
                : SimulateAirTrajectoryToNorm(startPos, dir, startVy, launchHorizSpeed, state.AttackDur, 0f, contactNorm, contactNorm);
            Vector3 predictedImpactPos = predictedRootAtContact + launchRot * contactLocalOffset;

            OnAttackStarted?.Invoke(startPos, dir, timeToImpact, predictedImpactPos);
            DevLog.Action("Attack", "Start", $"clip={chosenClip} grounded={groundedVariant} dur={state.AttackDur:F2}s vy={startVy:F2} spd={launchHorizSpeed:F2}");
            return true;
        }

        public delegate bool FloorProbeFn(Vector3 pos, out float floorY);

        public bool StepAirborne(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            if (!state.Attacking) return false;

            if (state.AttackInRecovery)
            {
                return StepAfterKickRecovery(
                    rig,
                    root,
                    cameraImpulse,
                    dustVfx,
                    dt,
                    liveInput,
                    probeFloor,
                    moveRoot,
                    snapRootY,
                    out sampledFloorY);
            }

            // Local anime hitstop freeze-frame right on impact beat (does not mutate Time.timeScale)
            if (state.AttackHitstopT > 0f)
            {
                state.AttackHitstopT = Mathf.Max(0f, state.AttackHitstopT - dt);
                state.AttackWeight = 1f;
                state.Airborne = true;
                if (probeFloor != null && root != null && probeFloor(root.position, out float hsFloor))
                {
                    sampledFloorY = hsFloor;
                    state.JumpLift = Mathf.Max(0f, root.position.y - hsFloor);
                }
                return true;
            }

            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float rawRatio = state.AttackTimer / dur;
            float norm = Mathf.Clamp01(rawRatio);

            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float takeoffNorm = Mathf.Clamp01(takeoffF / (float)lastF);
            float contactNorm = Mathf.Clamp01(contactF / (float)lastF);
            bool isGroundedClip = state.AttackClip == NikoClipId.GroundedTornadoKick;

            Vector3 before = root != null ? root.position : Vector3.zero;

            // --- PHASE A (Grounded Tornado Kick ONLY): Planted-foot CCW pivot wind-up -> explosive takeoff launch ---
            if (isGroundedClip && attackGroundedWindup)
            {
                float curFwd = SampleGroundedKickRootForwardMeters(norm);
                float deltaFwd;
                if (library.groundedTornadoKickRoot != null && library.groundedTornadoKickRoot.Length >= 2)
                {
                    deltaFwd = Mathf.Max(0f, curFwd - prevGroundedRootFwd);
                    prevGroundedRootFwd = curFwd;
                }
                else
                {
                    deltaFwd = (launchHorizSpeed * 0.78f) * dt;
                }

                moveRoot?.Invoke(state.AttackDir * deltaFwd);
                Vector3 gPos = root != null ? root.position : (before + state.AttackDir * deltaFwd);

                float gFloorY = gPos.y - 25f;
                bool gHasFloor = probeFloor != null && probeFloor(gPos, out gFloorY);
                float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

                float pivotNorm = Mathf.Clamp01(library.groundedTornadoKickPivotFrame / (float)lastF);
                if (!attackPivotDustFired && norm >= pivotNorm)
                {
                    attackPivotDustFired = true;
                    rig?.CloakPhysics?.AddCloakGust(0.55f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), NikoDustBurstKind.Takeoff, state.AttackDir, 0.85f);
                    }
                }

                bool walkedOffEdge = !gHasFloor || gPos.y > gFloorY + dropThresh;
                if (norm >= takeoffNorm || walkedOffEdge)
                {
                    // Explosive grounded takeoff launch into the aerial tornado volley!
                    attackGroundedWindup = false;
                    state.AttackTakeoffFired = true;
                    state.Airborne = true;
                    state.AttackAirUsed = true;
                    state.VelY = GroundedLaunchUpVy;
                    state.AirVel = state.AttackDir * launchHorizSpeed;
                    state.FallPeakY = gPos.y;
                    cameraImpulse?.AddVerticalImpact(0.045f);
                    rig?.CloakPhysics?.AddCloakGust(0.85f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), NikoDustBurstKind.Takeoff, state.AttackDir, 1.20f);
                    }
                }
                else if (gHasFloor)
                {
                    sampledFloorY = gFloorY;
                    snapRootY?.Invoke(NikoLocoState.Damp(gPos.y, gFloorY, 26f, dt));
                }

                float gSpd = deltaFwd / Mathf.Max(1e-4f, dt);
                state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                state.MoveDir = state.AttackDir;
                state.SpeedMeter = gSpd;
                state.Sprint = 1f;
                state.SprintMul = cfg != null ? Mathf.Max(1f, gSpd / Mathf.Max(0.1f, cfg.jogSpeed)) : 1.4f;
                state.Walk = 1f;
                state.Pace = 1f;
                state.JumpLift = 0f;
                state.AttackWeight = 1f;
                return true;
            }

            // --- PHASE B (Both Variants): Aerial CCW tornado volley + continuous rotational follow-through ---
            float horizSpd = EvaluateHorizSpeed(norm, launchHorizSpeed, contactNorm);
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);
            float hangEnd = Mathf.Min(0.76f, contactNorm + 0.10f);
            float effGravity;

            if (norm < hangStart)
            {
                effGravity = baseFallG * 0.88f;
            }
            else if (norm < hangEnd)
            {
                effGravity = baseFallG * 0.24f;
                state.VelY = Mathf.Lerp(state.VelY, Mathf.Clamp(state.VelY, -0.8f, 1.0f), 1f - Mathf.Exp(-12f * dt));
            }
            else
            {
                effGravity = baseFallG * 1.12f;
            }

            float dy = NikoGravityPhysics.IntegrateVertical(state.VelY, effGravity, termVel, dt, out float nextVy);
            state.VelY = nextVy;
            state.AirVel = state.AttackDir * horizSpd;

            Vector3 motion = new(state.AirVel.x * dt, dy, state.AirVel.z * dt);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }
            if ((moveFlags & CollisionFlags.Sides) != 0)
            {
                // Arrest wall-ramming carry immediately so limbs/body never clip into walls while descending
                launchHorizSpeed = Mathf.Min(launchHorizSpeed, 1.5f);
                state.AirVel = state.AttackDir * launchHorizSpeed;
            }

            Vector3 rootPos = root != null ? root.position : (before + motion);
            Quaternion rootRot = root != null ? root.rotation : Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);

            // 1. Mid-air spin-up cloak beat
            if (!state.AttackTakeoffFired && norm >= takeoffNorm)
            {
                state.AttackTakeoffFired = true;
                rig?.CloakPhysics?.AddCloakGust(0.65f);
            }

            // 2. Impact beat (fires exactly once on contactFrame + crisp 45ms hitstop; immediately resumes CCW leg follow-through!)
            if (!state.AttackImpactFired && norm >= contactNorm)
            {
                state.AttackImpactFired = true;
                state.AttackHitstopT = ImpactHitstopSec;

                Vector3 impactWorld = rootPos + rootRot * contactLocalOffset;
                cameraImpulse?.AddShake(0.28f);
                cameraImpulse?.AddVerticalImpact(0.095f);
                rig?.CloakPhysics?.AddCloakGust(1.15f);

                OnAttackImpact?.Invoke(impactWorld, state.AttackDir);
                DevLog.Event("Attack", "Impact", $"clip={state.AttackClip} frame={contactF} pos=({impactWorld.x:F2},{impactWorld.y:F2},{impactWorld.z:F2})");
            }

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = horizSpd;
            state.Sprint = 1f;
            state.SprintMul = cfg != null ? Mathf.Max(1f, horizSpd / Mathf.Max(0.1f, cfg.jogSpeed)) : 1.5f;
            state.Walk = 1f;
            state.Pace = 1f;
            state.Airborne = true;
            state.AttackWeight = 1f;

            // Real swept floor check on descent (probe from max(before.y, rootPos.y) so fast falls never tunnel past terrain/ramps)
            float tdNorm = isGroundedClip ? 0.86f : TouchdownEnableNorm;
            Vector3 probeOrigin = dy <= 0f
                ? new Vector3(rootPos.x, Mathf.Max(before.y, rootPos.y), rootPos.z)
                : rootPos;
            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(probeOrigin, out floorY);
            if (hasFloor)
            {
                sampledFloorY = floorY;
                state.JumpLift = Mathf.Max(0f, rootPos.y - floorY);

                // Never sink below floor/terrain at any frame of the aerial descent
                if (rootPos.y < floorY)
                {
                    snapRootY?.Invoke(floorY);
                    rootPos = root != null ? root.position : new Vector3(rootPos.x, floorY, rootPos.z);
                    if (norm < tdNorm && state.VelY < 0f) state.VelY = 0f;
                    state.JumpLift = 0f;
                }

                bool touchedGround = norm >= tdNorm &&
                    (NikoGravityPhysics.HasTouchedFloor(before.y, rootPos.y, state.VelY, true, floorY) ||
                     ((moveFlags & CollisionFlags.Below) != 0 && state.VelY <= 0f && rootPos.y <= floorY + 0.08f) ||
                     rootPos.y <= floorY + 0.06f);

                if (touchedGround)
                {
                    snapRootY?.Invoke(floorY);
                    if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                    {
                        return true;
                    }
                    FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                    return false;
                }
            }
            else
            {
                state.JumpLift = 0f;
            }

            // Hold clean touchdown-brace pose briefly (up to 0.28s) if nearing ground so higher jumps still roll seamlessly!
            float waitPastEnd = state.AttackTimer - dur;
            if (rawRatio < 1f || (hasFloor && (rootPos.y - floorY) < 2.2f && waitPastEnd < MaxLandingWaitSec))
            {
                return true;
            }

            if (hasFloor && rootPos.y <= floorY + 0.14f)
            {
                snapRootY?.Invoke(floorY);
                if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                {
                    return true;
                }
                FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                return false;
            }

            FinishAttackToAirborne(rig, rootPos);
            return false;
        }

        private bool TryStartAfterKickRecovery(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float floorY)
        {
            if (library == null || library.GetClip(NikoClipId.FlipKickRecovery) == null)
            {
                return false;
            }

            float impactVy = Mathf.Abs(state.VelY);
            float cushionAmp = Mathf.Clamp(impactVy / 12.0f, 0.55f, 1.15f);

            state.AttackInRecovery = true;
            state.AttackClip = NikoClipId.FlipKickRecovery;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.25f, library.GetDuration(NikoClipId.FlipKickRecovery, 0.75f));
            state.AttackWeight = 1f;
            state.AttackHitstopT = 0f;
            state.AttackAirUsed = false;
            state.Airborne = false;
            state.Falling = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.JumpLift = 0f;

            prevRecoveryRootFwd = SampleRecoveryRootForwardMeters(0f);
            recRollDustFired = false;
            recApexDustFired = false;
            recHandPushFired = false;
            recoveryWallBlocked = false;

            cameraImpulse?.AddVerticalImpact(0.052f * cushionAmp);
            rig?.CloakPhysics?.AddCloakGust(0.55f * cushionAmp);
            if (dustVfx != null && root != null)
            {
                Vector3 touchPos = new(root.position.x, floorY, root.position.z);
                dustVfx.SpawnBurst(touchPos, NikoDustBurstKind.Land, state.AttackDir, Mathf.Clamp(0.95f * cushionAmp, 0.75f, 1.35f));
            }

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                // Smooth linear S-curve ("roll-out") across the 0.056-deg bone-matched handoff (never fastOut snap!)
                poseInertia.Play("roll-out", 0.10f);
            }

            DevLog.Action("Attack", "AfterKickRollStart", $"dur={state.AttackDur:F2}s");
            return true;
        }

        private bool StepAfterKickRecovery(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float norm = Mathf.Clamp01(state.AttackTimer / dur);

            // Committed fall-recovery stagger: NO directional steering, NO early cancel, NO jump/roll/climb overrides!
            // Authored forward carry from flipKickRecoveryRoot (halted cleanly on solid wall contact so body never clips walls).
            float curFwd = SampleRecoveryRootForwardMeters(norm);
            float deltaFwd;
            if (library.flipKickRecoveryRoot != null && library.flipKickRecoveryRoot.Length >= 2)
            {
                deltaFwd = Mathf.Max(0f, curFwd - prevRecoveryRootFwd);
                prevRecoveryRootFwd = curFwd;
            }
            else
            {
                float fallbackSpd = Mathf.Lerp(7.6f, 6.4f, norm);
                deltaFwd = fallbackSpd * dt;
            }

            if (recoveryWallBlocked)
            {
                deltaFwd = 0f;
            }

            Vector3 motion = state.AttackDir * deltaFwd;
            CollisionFlags recFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((recFlags & CollisionFlags.Sides) != 0)
            {
                recoveryWallBlocked = true;
            }

            Vector3 rootPos = root != null ? root.position : motion;

            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(rootPos, out floorY);
            float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

            // If Niko rolls off the edge of a platform/cliff, smoothly transition into airborne FallRun!
            if (!hasFloor || rootPos.y > floorY + dropThresh)
            {
                state.AttackInRecovery = false;
                state.AirVel = state.AttackDir * (recoveryWallBlocked ? 0f : Mathf.Max(deltaFwd / Mathf.Max(1e-4f, dt), 5.5f));
                FinishAttackToAirborne(rig, rootPos);
                return false;
            }

            sampledFloorY = floorY;
            // Never lag underneath rising ramps/terrains during fast roll carry; smooth only gentle downward slopes
            float snappedY = floorY > rootPos.y
                ? floorY
                : NikoLocoState.Damp(rootPos.y, floorY, 22f, dt);
            snapRootY?.Invoke(snappedY);
            Vector3 groundPos = new(rootPos.x, floorY, rootPos.z);

            int lastF = Mathf.Max(1, library.flipKickRecoveryLastFrame);
            float rollStartNorm = Mathf.Clamp01(library.flipKickRecoveryRollStartFrame / (float)lastF);
            float rollApexNorm = Mathf.Clamp01(library.flipKickRecoveryRollApexFrame / (float)lastF);
            float handPushNorm = Mathf.Clamp01(library.flipKickRecoveryHandPushFrame / (float)lastF);

            if (!recRollDustFired && norm >= rollStartNorm)
            {
                recRollDustFired = true;
                rig?.CloakPhysics?.AddCloakGust(0.55f);
                dustVfx?.SpawnBurst(groundPos, NikoDustBurstKind.Takeoff, state.AttackDir, 0.85f);
            }

            if (!recApexDustFired && norm >= rollApexNorm)
            {
                recApexDustFired = true;
                dustVfx?.SpawnBurst(groundPos, NikoDustBurstKind.Land, state.AttackDir, 0.72f);
            }

            if (!recHandPushFired && norm >= handPushNorm)
            {
                recHandPushFired = true;
                cameraImpulse?.AddVerticalImpact(0.032f);
                rig?.CloakPhysics?.AddCloakGust(0.70f);
                dustVfx?.SpawnBurst(groundPos + state.AttackDir * 0.25f, NikoDustBurstKind.Takeoff, state.AttackDir, 1.00f);
            }

            float instSpd = recoveryWallBlocked ? 0f : (deltaFwd / Mathf.Max(1e-4f, dt));
            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = instSpd;
            state.Walk = 1f;
            state.Pace = 1f;
            state.Sprint = state.ShiftHeld ? 1f : Mathf.Clamp01(instSpd / Mathf.Max(0.1f, cfg != null ? cfg.sprintSpeed : 9.6f));
            state.Airborne = false;
            state.JumpLift = 0f;
            state.AttackWeight = 1f;

            // Full recovery stagger — player regains control strictly once recovery animation finishes (norm >= 1f).
            if (norm < 1f)
            {
                return true;
            }

            FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: true);
            return false;
        }

        private float SampleRecoveryRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library != null ? library.flipKickRecoveryRoot : null;
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = NikoAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            // ExtractRoot2D stores glTF [fwdX, latZ] in Vector2(x, y), so forward travel is r.x!
            return r.x * scale;
        }

        public void ApplyAnimation(NikoAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;
            NikoClipId clipId = state.AttackClip;
            if (!animDriver.HasClip(clipId)) return;

            float clipDur = animDriver.GetClipDuration(clipId, 1.00f);
            float norm = state.AttackDur > 1e-4f ? Mathf.Clamp01(state.AttackTimer / state.AttackDur) : 1f;
            animDriver.SetClip(clipId, weight, norm * clipDur, loop: false);
        }

        /// <summary>
        /// Applies post-pose anime Squash &amp; Stretch (volume-preserving pelvis + Sakuga kicking-leg
        /// whip elongation) and per-bone Quadratic-Bezier RightLeg mesh smear.
        /// Guaranteed to restore bone scales and smear cleanly when not attacking.
        /// </summary>
        public void ApplyPostPoseVfx(
            NikoRigController rig,
            StylizedSkinnedSmear smear,
            float dt)
        {
            if (!state.Attacking)
            {
                if (boneScaleWasDriven)
                {
                    ResetAnimeBoneScales(rig);
                    boneScaleWasDriven = false;
                }
                if (smearWasDriven && smear != null)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                return;
            }

            float norm = state.AttackDur > 1e-4f ? Mathf.Clamp01(state.AttackTimer / state.AttackDur) : 1f;

            if (state.AttackInRecovery)
            {
                // Clean segmented recovery squash & stretch (dive lunge -> roll tuck -> spring-out into sprint!) and zero kick smear
                if (smearWasDriven && smear != null)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                if (rig != null)
                {
                    SegmentedSquashStretch recSeg = EvaluateRecoverySegmentedSquashStretch(norm);
                    ApplySegmentedBoneScales(rig, recSeg);
                    boneScaleWasDriven = true;
                }
                return;
            }

            bool inHitstop = state.AttackHitstopT > 0f;
            bool isGroundedClip = state.AttackClip == NikoClipId.GroundedTornadoKick;
            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out _);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;

            // 1. Segmented per-body-part volume-preserving Squash & Stretch (torso, kicking leg,
            //    takeoff/split leg, and windmill arms — with Head counter-scale so the head never distorts!)
            if (rig != null)
            {
                SegmentedSquashStretch seg = isGroundedClip
                    ? EvaluateGroundedSegmentedSquashStretch(norm, takeoffNorm, contactNorm)
                    : EvaluateMidAirSegmentedSquashStretch(norm, contactNorm);
                ApplySegmentedBoneScales(rig, seg);
                boneScaleWasDriven = true;
            }

            // 2. Crisp anime whip-frame RightLeg smear (strictly around contactNorm chamber->strike snap;
            //    catches up cleanly on hitstop so the CCW follow-through silhouette stays razor-sharp!)
            if (smear != null)
            {
                float smearStretch = EvaluateSmearStretch(norm, contactNorm, out float smearWeight, out Color sheen);
                if (smearStretch > 0.01f)
                {
                    if (!smearWasDriven)
                    {
                        // Snap lag pose cleanly to the exact chamber frame before opening the whip smear!
                        smear.ResetSmear(SmearArmSide.Both);
                    }
                    float effWeight = inHitstop ? 22.0f : smearWeight;
                    float effStretch = inHitstop ? smearStretch * 0.45f : smearStretch;
                    smear.SheenColor = sheen;
                    smear.StepLag(dt, effWeight, effStretch, SmearArmSide.RightLeg);
                    smearWasDriven = true;
                }
                else if (smearWasDriven)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
            }
        }

        public void Cancel(NikoRigController rig = null, StylizedSkinnedSmear smear = null)
        {
            state.Attacking = false;
            state.AttackTimer = 0f;
            state.AttackWeight = 0f;
            state.AttackImpactFired = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackInRecovery = false;
            attackGroundedWindup = false;

            if (boneScaleWasDriven)
            {
                ResetAnimeBoneScales(rig);
                boneScaleWasDriven = false;
            }
            if (smearWasDriven && smear != null)
            {
                smear.ResetSmear(SmearArmSide.Both);
                smearWasDriven = false;
            }
        }

        /// <summary>
        /// Legacy helper returning overall effective body stretch + kicking-leg elongation
        /// (delegates to the segmented Mid-Air Squash &amp; Stretch evaluator).
        /// </summary>
        public static void EvaluateAnimeSquashStretch(float norm, out float bodySy, out float kickLegStretch)
        {
            SegmentedSquashStretch s = EvaluateMidAirSegmentedSquashStretch(norm);
            bodySy = s.PelvisSy * s.SpineSy;
            kickLegStretch = s.RightLegSy;
        }

        /// <summary>
        /// Independent per-body-part volume-preserving Squash &amp; Stretch for the Mid-Air Aerial Bow-Draw Volley + CCW Twist:
        /// bow-draw opens the chest/eagle-wing arms while coiling the cocked kicking leg, then snaps explosively into
        /// impact elongation and elastic CCW cartwheel follow-through (with Head counter-scale).
        /// </summary>
        public static SegmentedSquashStretch EvaluateMidAirSegmentedSquashStretch(float norm, float contactNorm = 18f / 44f)
        {
            float n = Mathf.Clamp01(norm);
            float bowEnd = Mathf.Max(0.16f, contactNorm - 0.14f);
            float impactPeak = Mathf.Min(0.56f, contactNorm + 0.04f);
            float sweepEnd = Mathf.Max(impactPeak + 0.18f, 0.68f);
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < bowEnd)
            {
                // AERIAL BOW-DRAW / SCISSOR-COCK: chest & eagle-wing arms draw open long while kicking leg coils tight behind!
                float u = Smooth01(n / bowEnd);
                pelvisSy = Mathf.Lerp(1.00f, 0.95f, u);
                spineSy = Mathf.Lerp(1.00f, 1.12f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.84f, u);
                lLegSy = Mathf.Lerp(1.00f, 1.08f, u);
                armsSy = Mathf.Lerp(1.00f, 1.16f, u);
            }
            else if (n < impactPeak)
            {
                // EXPLOSIVE SCISSOR-SWITCH BANANA-ARCH VOLLEY STRETCH: torso + kicking leg + opposing arms all elongate!
                float u = Smooth01((n - bowEnd) / Mathf.Max(0.05f, impactPeak - bowEnd));
                pelvisSy = Mathf.Lerp(0.95f, 1.08f, u);
                spineSy = Mathf.Lerp(1.12f, 1.22f, u);
                rLegSy = Mathf.Lerp(0.84f, 1.30f, u);
                lLegSy = Mathf.Lerp(1.08f, 1.16f, u);
                armsSy = Mathf.Lerp(1.16f, 1.20f, u);
            }
            else if (n < sweepEnd)
            {
                // Continuous CCW leg sweep + aerial windmill cartwheel (kicking leg & arms stay elastic!)
                float u = Smooth01((n - impactPeak) / Mathf.Max(0.06f, sweepEnd - impactPeak));
                pelvisSy = Mathf.Lerp(1.08f, 0.96f, u);
                spineSy = Mathf.Lerp(1.22f, 0.94f, u);
                rLegSy = Mathf.Lerp(1.30f, 1.16f, u);
                lLegSy = Mathf.Lerp(1.16f, 1.04f, u);
                armsSy = Mathf.Lerp(1.20f, 1.15f, u);
            }
            else
            {
                // Clean settle to exact 1.0 BEFORE TouchdownEnableNorm (0.84) for a zero-pop seam!
                float u = Smooth01((n - sweepEnd) / Mathf.Max(0.05f, 0.82f - sweepEnd));
                pelvisSy = Mathf.Lerp(0.96f, 1.00f, u);
                spineSy = Mathf.Lerp(0.94f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.16f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.00f, u);
                armsSy = Mathf.Lerp(1.15f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateGroundedSegmentedSquashStretch(float norm, float takeoffNorm, float contactNorm)
        {
            float n = Mathf.Clamp01(norm);
            float pivotLow = takeoffNorm * 0.65f;
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < pivotLow)
            {
                // Deep low grounded tiger-crouch: torso & planted left leg squash tightly while torque arms stretch wide!
                float u = Smooth01(n / Mathf.Max(0.05f, pivotLow));
                pelvisSy = Mathf.Lerp(1.00f, 0.92f, u);
                spineSy = Mathf.Lerp(1.00f, 0.84f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                lLegSy = Mathf.Lerp(1.00f, 0.86f, u);
                armsSy = Mathf.Lerp(1.00f, 1.16f, u);
            }
            else if (n < takeoffNorm + 0.05f)
            {
                // EXPLOSIVE GROUNDED TAKEOFF LAUNCH: torso, push-off left leg, and sky-pumping arms all stretch upward!
                float u = Smooth01((n - pivotLow) / Mathf.Max(0.05f, (takeoffNorm + 0.05f) - pivotLow));
                pelvisSy = Mathf.Lerp(0.92f, 1.06f, u);
                spineSy = Mathf.Lerp(0.84f, 1.18f, u);
                rLegSy = Mathf.Lerp(0.94f, 0.90f, u);
                lLegSy = Mathf.Lerp(0.86f, 1.22f, u);
                armsSy = Mathf.Lerp(1.16f, 1.18f, u);
            }
            else if (n < contactNorm - 0.06f)
            {
                // Mid-air chamber coil right before horizontal whip
                float start = takeoffNorm + 0.05f;
                float end = Mathf.Max(start + 0.04f, contactNorm - 0.06f);
                float u = Smooth01((n - start) / (end - start));
                pelvisSy = Mathf.Lerp(1.06f, 0.92f, u);
                spineSy = Mathf.Lerp(1.18f, 0.88f, u);
                rLegSy = Mathf.Lerp(0.90f, 0.86f, u);
                lLegSy = Mathf.Lerp(1.22f, 0.96f, u);
                armsSy = Mathf.Lerp(1.18f, 0.92f, u);
            }
            else if (n < contactNorm + 0.03f)
            {
                // EXPLOSIVE HORIZONTAL VOLLEY IMPACT!
                float u = Smooth01((n - (contactNorm - 0.06f)) / 0.09f);
                pelvisSy = Mathf.Lerp(0.92f, 1.08f, u);
                spineSy = Mathf.Lerp(0.88f, 1.22f, u);
                rLegSy = Mathf.Lerp(0.86f, 1.30f, u);
                lLegSy = Mathf.Lerp(0.96f, 1.16f, u);
                armsSy = Mathf.Lerp(0.92f, 1.20f, u);
            }
            else if (n < contactNorm + 0.18f)
            {
                // Continuous CCW leg rotation + windmill cartwheel
                float u = Smooth01((n - (contactNorm + 0.03f)) / 0.15f);
                pelvisSy = Mathf.Lerp(1.08f, 0.96f, u);
                spineSy = Mathf.Lerp(1.22f, 0.94f, u);
                rLegSy = Mathf.Lerp(1.30f, 1.16f, u);
                lLegSy = Mathf.Lerp(1.16f, 1.04f, u);
                armsSy = Mathf.Lerp(1.20f, 1.15f, u);
            }
            else
            {
                // Clean settle to exact 1.0 BEFORE grounded touchdown (0.86)!
                float start = contactNorm + 0.18f;
                float u = Smooth01((n - start) / Mathf.Max(0.05f, 0.84f - start));
                pelvisSy = Mathf.Lerp(0.96f, 1.00f, u);
                spineSy = Mathf.Lerp(0.94f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.16f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.00f, u);
                armsSy = Mathf.Lerp(1.15f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateRecoverySegmentedSquashStretch(float norm)
        {
            float n = Mathf.Clamp01(norm);
            float pelvisSy, spineSy, legsSy, armsSy;
            if (n < 0.14f)
            {
                // Stretched dive lunge into the roll
                float u = Smooth01(n / 0.14f);
                pelvisSy = Mathf.Lerp(1.00f, 1.04f, u);
                spineSy = Mathf.Lerp(1.00f, 1.12f, u);
                legsSy = Mathf.Lerp(1.00f, 1.08f, u);
                armsSy = Mathf.Lerp(1.00f, 1.14f, u);
            }
            else if (n < 0.30f)
            {
                // Ground shoulder-roll contact compression
                float u = Smooth01((n - 0.14f) / 0.16f);
                pelvisSy = Mathf.Lerp(1.04f, 0.92f, u);
                spineSy = Mathf.Lerp(1.12f, 0.85f, u);
                legsSy = Mathf.Lerp(1.08f, 1.12f, u);
                armsSy = Mathf.Lerp(1.14f, 0.94f, u);
            }
            else if (n < 0.56f)
            {
                // Rolling momentum coil with stretched staggered legs
                float u = Smooth01((n - 0.30f) / 0.26f);
                pelvisSy = Mathf.Lerp(0.92f, 0.95f, u);
                spineSy = Mathf.Lerp(0.85f, 0.90f, u);
                legsSy = Mathf.Lerp(1.12f, 1.06f, u);
                armsSy = Mathf.Lerp(0.94f, 1.00f, u);
            }
            else if (n < 0.78f)
            {
                // Elastic spring-out elongation directly into standard Sprint!
                float u = Smooth01((n - 0.56f) / 0.22f);
                pelvisSy = Mathf.Lerp(0.95f, 1.05f, u);
                spineSy = Mathf.Lerp(0.90f, 1.15f, u);
                legsSy = Mathf.Lerp(1.06f, 1.14f, u);
                armsSy = Mathf.Lerp(1.00f, 1.10f, u);
            }
            else
            {
                // Smooth settle to exact 1.0
                float u = Smooth01((n - 0.78f) / 0.22f);
                pelvisSy = Mathf.Lerp(1.05f, 1.00f, u);
                spineSy = Mathf.Lerp(1.15f, 1.00f, u);
                legsSy = Mathf.Lerp(1.14f, 1.00f, u);
                armsSy = Mathf.Lerp(1.10f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, legsSy, legsSy, armsSy);
        }

        private static void ApplySegmentedBoneScales(NikoRigController rig, in SegmentedSquashStretch seg)
        {
            SetVolScale(rig, "Hips", seg.PelvisSy);

            // Distribute torso stretch smoothly across Spine / Spine1 / Spine2 (cube root per segment!)
            float spineSegSy = Mathf.Pow(Mathf.Max(0.5f, seg.SpineSy), 1f / 3f);
            SetVolScale(rig, "Spine", spineSegSy);
            SetVolScale(rig, "Spine1", spineSegSy);
            SetVolScale(rig, "Spine2", spineSegSy);

            // Partially counter-scale Head so Niko's head stays clean & recognizable instead of turning into an egg!
            float headCompSy = 1f / Mathf.Pow(Mathf.Max(0.5f, seg.PelvisSy * seg.SpineSy), 0.72f);
            SetVolScale(rig, "Head", headCompSy);

            // Kicking Right Leg chain (progressive elongation toward the whipping foot!)
            SetVolScale(rig, "RightUpLeg", 1f + (seg.RightLegSy - 1f) * 0.45f);
            SetVolScale(rig, "RightLeg", seg.RightLegSy);
            SetVolScale(rig, "RightFoot", 1f + (seg.RightLegSy - 1f) * 0.65f);

            // Push-off / counterbalance Left Leg chain
            SetVolScale(rig, "LeftUpLeg", 1f + (seg.LeftLegSy - 1f) * 0.45f);
            SetVolScale(rig, "LeftLeg", seg.LeftLegSy);

            // Expressive windmill arm chains
            float upperArmSy = 1f + (seg.ArmsSy - 1f) * 0.55f;
            SetVolScale(rig, "LeftArm", upperArmSy);
            SetVolScale(rig, "LeftForeArm", seg.ArmsSy);
            SetVolScale(rig, "RightArm", upperArmSy);
            SetVolScale(rig, "RightForeArm", seg.ArmsSy);
        }

        private static void SetVolScale(NikoRigController rig, string boneName, float sy)
        {
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null) return;
            float clampedY = Mathf.Clamp(sy, 0.72f, 1.38f);
            float sxz = 1f / Mathf.Sqrt(clampedY);
            bone.localScale = new Vector3(sxz, clampedY, sxz);
        }

        private static float EvaluateSmearStretch(float norm, float contactNorm, out float weight, out Color sheen)
        {
            sheen = StrikeSmearSheen;
            float start = contactNorm - 0.11f;
            float peak = contactNorm - 0.02f;
            float end = contactNorm + 0.06f;

            // Strictly gated to the fast chamber->strike whip snap around contactNorm:
            // ZERO smear during pivot/spin-up and ZERO lingering blob during CCW follow-through!
            if (norm < start || norm > end)
            {
                weight = 18.0f;
                return 0f;
            }

            if (norm < peak)
            {
                float rampIn = Smooth01((norm - start) / Mathf.Max(0.02f, peak - start));
                weight = 14.0f;
                return 1.05f * rampIn;
            }

            float fadeOut = 1f - Smooth01((norm - peak) / Mathf.Max(0.02f, end - peak));
            weight = 18.0f;
            return 1.05f * fadeOut;
        }

        private static float EvaluateHorizSpeed(float norm, float launchSpd, float contactNorm)
        {
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);
            float hangEnd = Mathf.Min(0.76f, contactNorm + 0.10f);
            if (norm < hangStart)
            {
                return launchSpd * Mathf.Lerp(1.04f, 0.90f, norm / hangStart);
            }
            if (norm < hangEnd)
            {
                float u = (norm - hangStart) / Mathf.Max(0.05f, hangEnd - hangStart);
                return launchSpd * Mathf.Lerp(0.90f, 0.64f, Smooth01(u));
            }
            float r = (norm - hangEnd) / Mathf.Max(0.05f, 1f - hangEnd);
            return launchSpd * Mathf.Lerp(0.64f, 0.78f, Smooth01(r));
        }

        private void GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset)
        {
            if (state.AttackClip == NikoClipId.GroundedTornadoKick)
            {
                lastF = Mathf.Max(1, library.groundedTornadoKickLastFrame);
                takeoffF = Mathf.Clamp(library.groundedTornadoKickTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.groundedTornadoKickContactFrame, takeoffF + 1, lastF - 1);
                contactLocalOffset = library.groundedTornadoKickContactLocalOffset;
            }
            else
            {
                lastF = Mathf.Max(1, library.runningFlipKickLastFrame);
                takeoffF = Mathf.Clamp(library.runningFlipKickTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.runningFlipKickContactFrame, 1, lastF - 1);
                contactLocalOffset = library.runningFlipKickContactLocalOffset;
            }
        }

        private float SampleGroundedKickRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library != null ? library.groundedTornadoKickRoot : null;
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = NikoAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            return r.x * scale;
        }

        private Vector3 SimulateGroundedToAirTrajectory(Vector3 startPos, Vector3 dir, float launchSpd, float dur, float takeoffNorm, float contactNorm)
        {
            float groundFwd;
            if (library != null && library.groundedTornadoKickRoot != null && library.groundedTornadoKickRoot.Length >= 2)
            {
                groundFwd = Mathf.Max(0f, SampleGroundedKickRootForwardMeters(takeoffNorm) - SampleGroundedKickRootForwardMeters(0f));
            }
            else
            {
                groundFwd = launchSpd * 0.78f * (takeoffNorm * dur);
            }
            Vector3 takeoffPos = startPos + dir * groundFwd;
            return SimulateAirTrajectoryToNorm(takeoffPos, dir, GroundedLaunchUpVy, launchSpd, dur, takeoffNorm, contactNorm, contactNorm);
        }

        private Vector3 SimulateAirTrajectoryToNorm(
            Vector3 startPos,
            Vector3 dir,
            float startVy,
            float launchSpd,
            float dur,
            float startNorm,
            float targetNorm,
            float contactNorm)
        {
            const int steps = 28;
            float spanNorm = Mathf.Max(1e-4f, targetNorm - startNorm);
            float dtStep = (spanNorm * dur) / steps;
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);

            Vector3 pos = startPos;
            float vy = startVy;
            for (int i = 0; i < steps; i++)
            {
                float norm = startNorm + ((i + 0.5f) / steps) * spanNorm;
                float hSpd = EvaluateHorizSpeed(norm, launchSpd, contactNorm);
                float g = norm < hangStart ? baseFallG * 0.88f : baseFallG * 0.24f;
                if (norm >= hangStart)
                {
                    vy = Mathf.Lerp(vy, Mathf.Clamp(vy, -0.8f, 1.0f), 1f - Mathf.Exp(-12f * dtStep));
                }
                float dy = NikoGravityPhysics.IntegrateVertical(vy, g, termVel, dtStep, out float nextVy);
                vy = nextVy;
                pos += dir * (hSpd * dtStep);
                pos.y += dy;
            }
            return pos;
        }

        private void FinishAttackToGround(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            Vector3 liveInput,
            float floorY,
            bool alreadyLandedVfx)
        {
            float impactVy = Mathf.Abs(state.VelY);
            state.Attacking = false;
            state.AttackInRecovery = false;
            state.AttackTimer = state.AttackDur;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;
            state.AttackAirUsed = false;
            state.Airborne = false;
            state.Falling = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.JumpLift = 0f;
            state.LandingTier = NikoLandingTier.Normal;

            if (!alreadyLandedVfx)
            {
                float cushionAmp = Mathf.Clamp(impactVy / 12.0f, 0.65f, 1.25f);
                state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.88f * cushionAmp);
                cameraImpulse?.AddVerticalImpact(0.055f * cushionAmp);
                rig?.CloakPhysics?.AddCloakGust(0.42f * cushionAmp);
                if (dustVfx != null && root != null)
                {
                    Vector3 landPos = new(root.position.x, floorY, root.position.z);
                    dustVfx.SpawnBurst(landPos, NikoDustBurstKind.Land, state.AttackDir, Mathf.Clamp(0.95f * cushionAmp, 0.8f, 1.4f));
                }
            }

            bool hasMove = liveInput.sqrMagnitude > 0.04f;
            if (hasMove && state.ShiftHeld)
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.28f;
                state.JumpLandGraceT = 0.28f;
                state.GaitLevel = 2f;
                state.GaitTier = NikoGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg != null ? cfg.sprintEvolveTime : 0.65f;
                state.SpeedMeter = cfg != null ? Mathf.Max(state.SpeedMeter, cfg.sprintSpeed * 0.94f) : state.SpeedMeter;
                state.WasSprinting = true;
            }
            else if (hasMove)
            {
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = NikoGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
                state.SpeedMeter = cfg != null ? cfg.jogSpeed * 0.85f : 3.4f;
                state.WasSprinting = false;
            }
            else
            {
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = NikoGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
                state.SpeedMeter = 0f;
                state.Walk = 0f;
                state.Pace = 0f;
                state.WasSprinting = false;
            }

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                if (hasMove)
                {
                    NikoClipId targetClip = state.GaitEvolved ? NikoClipId.Sprint : NikoClipId.Jog;
                    NikoGaitTier targetTier = state.GaitEvolved ? NikoGaitTier.Sprint : NikoGaitTier.Jog;
                    poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                    float phase = poseInertia.MatchClipPhase(library, targetClip, tempMatchQuats);
                    strideClock?.SyncStridesFrom(targetTier, phase);
                }
                poseInertia.Play("jump-out", ExitBlendSec);
            }

            DevLog.Action("Attack", "Land", $"clip=RunningFlipKick evolvedKeep={state.GaitEvolved}");
        }

        private void FinishAttackToAirborne(NikoRigController rig, Vector3 rootPos)
        {
            state.Attacking = false;
            state.AttackInRecovery = false;
            state.AttackTimer = state.AttackDur;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;

            // Seamless airborne handoff into FallRun (AttackAirUsed stays true until touching ground!)
            state.Falling = true;
            state.Airborne = true;
            state.FallTimer = 0f;
            state.FallWeight = 1f;
            state.FallFastMix = 1f;
            state.FallFromGait = 2;
            state.FallStartY = Mathf.Max(state.FallStartY, rootPos.y);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);
            state.FallEntrySpeed = Mathf.Max(state.SpeedMeter, cfg != null ? cfg.runSpeed : 7.6f);

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                NikoClipId fallId = state.FallMirror && library.GetClip(NikoClipId.FallRunMirror) != null
                    ? NikoClipId.FallRunMirror
                    : NikoClipId.FallRun;
                poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(library, fallId, tempMatchQuats);
                state.FallTime = phase * library.GetDuration(fallId, 0.8f);
                poseInertia.Play("jump-out", ExitBlendSec);
            }

            DevLog.Action("Attack", "ExitAirborne", $"clip=RunningFlipKick vy={state.VelY:F2}");
        }

        private static void ResetAnimeBoneScales(NikoRigController rig)
        {
            if (rig == null) return;
            for (int i = 0; i < DrivenScaleBones.Length; i++)
            {
                if (rig.TryGetBone(DrivenScaleBones[i], out Transform bone) && bone != null)
                {
                    bone.localScale = Vector3.one;
                }
            }
        }

        private static float Smooth01(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * (3f - 2f * c);
        }
    }
}
