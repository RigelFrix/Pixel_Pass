using System;
using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Forward roll controller supporting:
    /// 1. Free-roam run/sprint forward dive-roll (Key.R) with committed forward momentum and gait/stop handoff.
    /// 2. Lock-on 360-degree directional combat roll (Key.Space while locked on) with evade i-frames,
    ///    front-loaded tumble travel, cancelable stand-up recovery, and brief post-roll cooldown.
    /// </summary>
    public sealed class MoveRollController
    {
        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;

        public MoveRollController(
            NikoLocoState locoState,
            NikoLocoConfig config,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            NikoStrideClock clock,
            MoveStopController stop,
            MoveTurn180Controller turn,
            MoveLandingController landing)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
            stopLoco = stop;
            turnLoco = turn;
            landingLoco = landing;
        }

        public NikoClipId ActiveClipId()
        {
            if (state.RollFromLock && state.RollIsPerfectFollowUp && library != null)
            {
                if (state.RollAirCorkscrew)
                {
                    if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Start && library.lockAirCorkscrewStart != null)
                    {
                        return NikoClipId.LockAirCorkscrewStart;
                    }
                    if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Land && library.lockAirCorkscrewLand != null)
                    {
                        return NikoClipId.LockAirCorkscrewLand;
                    }
                    if (library.lockAirCorkscrew != null)
                    {
                        return NikoClipId.LockAirCorkscrew;
                    }
                }
                if (state.RollPerfectJump && library.lockPerfectJump != null)
                {
                    return NikoClipId.LockPerfectJump;
                }
                if (state.RollBranchedFlip && library.lockDiveTwistFlip != null)
                {
                    return NikoClipId.LockDiveTwistFlip;
                }
                if (library.lockDiveRoll != null)
                {
                    return NikoClipId.LockDiveRoll;
                }
            }
            return NikoClipId.Roll;
        }

        /// <summary>
        /// True while Niko is mid-air inside <see cref="NikoClipId.LockDiveTwistFlip"/> and eligible to branch
        /// downward/forward into the stylized Dive-In Roll Perfect Dodge (<see cref="NikoClipId.LockDiveRoll"/>)
        /// on a perfect-timed F press against a fresh incoming attack or bullet.
        /// </summary>
        public bool CanChainFlipToDiveRoll()
        {
            if (!state.Rolling || !state.RollFromLock || !state.RollBranchedFlip || state.RollAirCorkscrew || state.RollPerfectJump)
            {
                return false;
            }
            if (library == null || library.lockDiveRoll == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= 0.08f && norm <= 0.85f;
        }

        /// <summary>
        /// Mid-air Perfect Dodge branch from <see cref="NikoClipId.LockDiveTwistFlip"/> on timed [F] into
        /// the stylized Dive-In Roll (<see cref="NikoClipId.LockDiveRoll"/>) with frame-0 evade i-frames,
        /// directional redirect, threat whiff notification, and Dodge Drive refresh.
        /// </summary>
        public bool TriggerFlipDiveRollDodge(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            if (!CanChainFlipToDiveRoll()) return false;

            float flipNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;

            // Capture live mid-air pose BEFORE redirecting root so PoseInertia blends smoothly down into the dive-in roll
            poseInertia.CaptureLive(rig);
            poseInertia.Play("corkscrew-in", 0.10f);

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            if (flatInput.sqrMagnitude > 0.04f)
            {
                Vector3 nextDir = flatInput.normalized;
                float nextYaw = Mathf.Atan2(nextDir.x, nextDir.z);
                state.YawRad = nextYaw;
                state.RollDir = nextDir;
                state.MoveDir = nextDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, nextYaw * Mathf.Rad2Deg, 0f);
            }

            float clipDur = library.GetDuration(NikoClipId.LockDiveRoll, 1.0500f);
            state.RollBranchedFlip = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollPerfectJump = false;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = clipDur / Mathf.Max(0.5f, cfg.lockRollAnimScale);
            state.RollDist = cfg.lockRollDist * cfg.rollDistScale;
            state.RollInvulnerable = true;
            state.RollWeight = 1f;

            threatSource?.NotifyAttackDodged(dodgedAttackId);
            state.DodgeLastHitIndex = dodgedAttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Land, -state.RollDir, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.15f);
            cameraImpulse?.AddVerticalImpact(0.065f);

            DevLog.Action("Roll", "FlipToDiveRollPerfectDodge",
                $"fromFlipNorm={flipNorm:F2} dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) dur={state.RollDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        /// <summary>
        /// True while Niko is mid-air inside <see cref="NikoClipId.LockDiveTwistFlip"/> and eligible to chain
        /// into the stylized Chest-Wrap Corkscrew Drill (<see cref="NikoClipId.LockAirCorkscrew"/>) on a
        /// perfect-timed Space press against a fresh incoming attack or bullet.
        /// </summary>
        public bool CanChainAirCorkscrew()
        {
            if (!state.Rolling || !state.RollFromLock || !state.RollBranchedFlip || state.RollAirCorkscrew || state.RollPerfectJump)
            {
                return false;
            }
            if (library == null || library.lockAirCorkscrew == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= 0.08f && norm <= 0.85f;
        }

        /// <summary>
        /// Mid-air Perfect Dodge chain from <see cref="NikoClipId.LockDiveTwistFlip"/> into the high-launch,
        /// indefinitely looping Chest-Wrap Corkscrew Drill (<see cref="NikoClipId.LockAirCorkscrew"/>).
        /// Transfers live mid-air Hips lift seamlessly into world root Y (zero vertical dip), then rockets
        /// Niko upward under real ballistic gravity until actual ground touchdown.
        /// </summary>
        public bool TriggerAirCorkscrewDodge(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            if (!CanChainAirCorkscrew()) return false;

            float flipNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;

            // Transfer baked mid-air Hips height from Flip Twist into root.position.y with exact inverse on Hips
            // so the PoseInertia snapshot preserves Niko's exact world elevation with zero vertical snap!
            if (root != null && rig != null && rig.TryGetBone("Hips", out Transform hips) && hips != null)
            {
                float targetRootY = Mathf.Max(root.position.y, hips.position.y - 1.12f);
                float liftShift = targetRootY - root.position.y;
                if (liftShift > 0.001f)
                {
                    root.position += Vector3.up * liftShift;
                    hips.position -= Vector3.up * liftShift;
                }
            }

            // Capture live pose BEFORE rotating root so PoseInertia slerps smoothly into the corkscrew heading
            poseInertia.CaptureLive(rig);
            poseInertia.Play("corkscrew-in", cfg.corkscrewBlendIn);

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            if (flatInput.sqrMagnitude > 0.04f)
            {
                Vector3 nextDir = flatInput.normalized;
                float nextYaw = Mathf.Atan2(nextDir.x, nextDir.z);
                state.YawRad = nextYaw;
                state.RollDir = nextDir;
                state.MoveDir = nextDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, nextYaw * Mathf.Rad2Deg, 0f);
            }

            bool hasStartClip = library.lockAirCorkscrewStart != null;
            float startDur = hasStartClip
                ? library.GetDuration(NikoClipId.LockAirCorkscrewStart, 0.2167f)
                : library.GetDuration(NikoClipId.LockAirCorkscrew, 0.2000f);
            state.RollAirCorkscrew = true;
            state.RollAirCorkscrewStage = hasStartClip ? NikoAirCorkscrewStage.Start : NikoAirCorkscrewStage.Loop;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = startDur;
            state.RollInvulnerable = true;
            state.RollWeight = 1f;
            state.Airborne = true;
            state.VelY = cfg.corkscrewLaunchVelY;

            threatSource?.NotifyAttackDodged(dodgedAttackId);
            state.DodgeLastHitIndex = dodgedAttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Takeoff, -state.RollDir, 1.35f);
            rig?.CloakPhysics?.AddCloakGust(1.35f);
            cameraImpulse?.AddVerticalImpact(0.075f);

            DevLog.Action("Roll", "AirCorkscrewLaunch",
                $"stage={state.RollAirCorkscrewStage} fromFlipNorm={flipNorm:F2} dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) velY={state.VelY:F1} startY={(root != null ? root.position.y : 0f):F2} attackId={dodgedAttackId}");
            return true;
        }

        private float GetCorkscrewLandTouchdownTime(float landDur)
        {
            if (library != null && library.lockAirCorkscrewLandLastFrame > 0 && library.lockAirCorkscrewLandTouchdownFrame > 0)
            {
                return landDur * Mathf.Clamp01((float)library.lockAirCorkscrewLandTouchdownFrame / library.lockAirCorkscrewLandLastFrame);
            }
            return landDur * (14f / 34f);
        }

        private float GetCorkscrewLandCancelTime(float landDur)
        {
            if (library != null && library.lockAirCorkscrewLandLastFrame > 0 && library.lockAirCorkscrewLandCancelFrame > 0)
            {
                return landDur * Mathf.Clamp01((float)library.lockAirCorkscrewLandCancelFrame / library.lockAirCorkscrewLandLastFrame);
            }
            return landDur * (23f / 34f);
        }

        /// <summary>
        /// Steps the 3-phase spliced high-launch acrobatic Chest-Wrap Corkscrew Drill:
        /// 1. Start (<see cref="NikoClipId.LockAirCorkscrewStart"/>): Ball pose -> snap open into corkscrew during ascent.
        /// 2. Loop (<see cref="NikoClipId.LockAirCorkscrew"/>): Fast 360-deg acrobatic corkscrew spin indefinitely while airborne.
        /// 3. Land (<see cref="NikoClipId.LockAirCorkscrewLand"/>): Kinematic pre-land open-out -> grounded landing crouch -> recovery.
        /// </summary>
        public bool StepAirCorkscrew(
            NikoRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            Func<Vector3, float> sampleFloorY,
            Action<Vector3> moveRootHorizontal,
            Action<float> setRootY,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            if (!state.Rolling || !state.RollAirCorkscrew) return false;

            state.RollWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            bool hasMove = flatInput.sqrMagnitude > 0.04f;
            float landDur = library != null && library.lockAirCorkscrewLand != null
                ? library.GetDuration(NikoClipId.LockAirCorkscrewLand, 0.5667f)
                : 0.5667f;
            float touchdownTime = GetCorkscrewLandTouchdownTime(landDur);
            float cancelTime = GetCorkscrewLandCancelTime(landDur);

            // =========================================================================
            // PHASE 3B: GROUNDED LANDING CROUCH & RECOVERY (post-touchdown)
            // =========================================================================
            if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Land && state.RollFlipLandFxFired)
            {
                state.RollTimer += dt;
                state.Airborne = false;
                state.VelY = 0f;
                state.RollInvulnerable = false;
                state.SpeedMeter = 0f;

                float floorNow = (sampleFloorY != null && root != null) ? sampleFloorY(root.position) : (root != null ? root.position.y : 0f);
                setRootY?.Invoke(floorNow);

                bool canEarlyExit = state.RollTimer >= cancelTime && hasMove;
                if (canEarlyExit || state.RollTimer >= state.RollDur)
                {
                    ExitAirCorkscrewClean(rig, hasMove);
                    return false;
                }
                return true;
            }

            // =========================================================================
            // AIRBORNE PHASES (Start, Loop, or Phase 3A Pre-Land Open-Out)
            // =========================================================================
            state.RollTimer += dt;
            state.RollAirCorkscrewTotalAirTime += dt;
            state.Airborne = true;
            state.RollInvulnerable = true;

            // Gentle mid-air directional influence while spinning/descending
            if (hasMove && state.RollAirCorkscrewStage != NikoAirCorkscrewStage.Land)
            {
                Vector3 desired = flatInput.normalized;
                state.RollDir = Vector3.Slerp(state.RollDir, desired, 1f - Mathf.Exp(-2.2f * dt)).normalized;
                state.YawRad = Mathf.Atan2(state.RollDir.x, state.RollDir.z);
                if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            }

            float glideMul = state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Land ? 0.55f : 1.0f;
            Vector3 horizDelta = state.RollDir * (cfg.corkscrewGlideSpeed * glideMul * dt);
            if (horizDelta.sqrMagnitude > 1e-10f)
            {
                moveRootHorizontal?.Invoke(horizDelta);
            }
            state.SpeedMeter = cfg.corkscrewGlideSpeed * glideMul;
            state.MoveDir = state.RollDir;

            float prevY = root != null ? root.position.y : 0f;
            float gravity = Mathf.Max(1f, cfg.fallGravity);
            float dy = NikoGravityPhysics.IntegrateVertical(state.VelY, gravity, cfg.terminalVel, dt, out float nextVy);
            state.VelY = nextVy;
            float nextY = prevY + dy;
            float floorY = (sampleFloorY != null && root != null) ? sampleFloorY(root.position) : 0f;
            bool touchedGround = state.VelY <= 0f && nextY <= floorY + 0.02f;

            // 1. Start (Ball -> Corkscrew) seamless handoff into fast Loop (exact fEnd == f0 seam!)
            if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Start && !touchedGround && state.RollTimer >= state.RollDur)
            {
                state.RollAirCorkscrewStage = NikoAirCorkscrewStage.Loop;
                state.RollTimer = 0f;
                state.RollDur = library != null
                    ? library.GetDuration(NikoClipId.LockAirCorkscrew, 0.2000f)
                    : 0.2000f;
            }

            // 2. Kinematic pre-land open-out trigger from Loop -> Land when time-to-impact <= open-out duration
            if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Loop &&
                !touchedGround &&
                state.VelY < 0f &&
                library != null &&
                library.lockAirCorkscrewLand != null)
            {
                float h = Mathf.Max(0f, nextY - floorY);
                float downSpeed = -state.VelY;
                float tAccel = (-downSpeed + Mathf.Sqrt(downSpeed * downSpeed + 2f * gravity * h)) / gravity;
                float maxDown = Mathf.Max(1f, Mathf.Abs(cfg.terminalVel));
                float timeToImpact = Mathf.Max(tAccel, h / maxDown);
                if (timeToImpact <= touchdownTime)
                {
                    poseInertia.CaptureLive(rig);
                    poseInertia.Play("corkscrew-in", 0.085f);
                    state.RollAirCorkscrewStage = NikoAirCorkscrewStage.Land;
                    state.RollDur = landDur;
                    state.RollTimer = Mathf.Clamp(touchdownTime - timeToImpact, 0f, touchdownTime * 0.45f);
                    DevLog.Action("Roll", "AirCorkscrewOpenOut", $"airTime={state.RollAirCorkscrewTotalAirTime:F2}s h={h:F2} tti={timeToImpact:F2}s");
                }
            }

            // 3. Touchdown handling
            if (touchedGround)
            {
                setRootY?.Invoke(floorY);

                // Square yaw smoothly toward locked target on touchdown
                if (root != null && hasLockTarget)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        state.YawRad = Mathf.Atan2(toTarget.x, toTarget.z);
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }

                footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.MediumLand, state.RollDir, 1.25f);
                rig?.CloakPhysics?.AddCloakGust(1.05f);
                cameraImpulse?.AddVerticalImpact(0.095f);

                if (library != null && library.lockAirCorkscrewLand != null)
                {
                    if (state.RollAirCorkscrewStage != NikoAirCorkscrewStage.Land)
                    {
                        poseInertia.CaptureLive(rig);
                        poseInertia.Play("corkscrew-in", 0.08f);
                        state.RollAirCorkscrewStage = NikoAirCorkscrewStage.Land;
                        state.RollDur = landDur;
                    }
                    state.Airborne = false;
                    state.VelY = 0f;
                    state.RollFlipLandFxFired = true;
                    state.RollInvulnerable = false;
                    state.RollTimer = Mathf.Max(state.RollTimer, touchdownTime);
                    state.LandCushionVel = -3.8f;
                    DevLog.Action("Roll", "AirCorkscrewTouchdown", $"airTime={state.RollAirCorkscrewTotalAirTime:F2}s floorY={floorY:F2}");
                    return true;
                }

                // Fallback when lockAirCorkscrewLand clip is unassigned
                state.LandCushionVel = -5.5f;
                ExitAirCorkscrewClean(rig, hasMove);
                return false;
            }

            // Keep pre-land open-out poised at touchdown pose if ground suddenly dropped away below Niko
            if (state.RollAirCorkscrewStage == NikoAirCorkscrewStage.Land && !state.RollFlipLandFxFired && state.RollTimer > touchdownTime)
            {
                state.RollTimer = touchdownTime;
            }

            setRootY?.Invoke(nextY);
            return true;
        }

        private void ExitAirCorkscrewClean(NikoRigController rig, bool hasMove)
        {
            float totalAirTime = state.RollAirCorkscrewTotalAirTime;
            state.Airborne = false;
            state.VelY = 0f;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollInvulnerable = false;
            state.RollWeight = 0f;
            state.RollDist = 0f;
            state.RollCooldownT = Mathf.Max(0f, cfg.lockRollCooldown);
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.GaitLevel = state.ShiftHeld && hasMove ? 1f : 0f;
            state.GaitTier = state.GaitLevel >= 0.5f ? NikoGaitTier.Run : NikoGaitTier.Jog;
            state.GaitMix = state.GaitLevel * 0.5f;
            state.SpeedMeter = hasMove ? cfg.lockJogSpeed * 0.75f : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("corkscrew-out", cfg.corkscrewBlendOut);

            DevLog.Action("Roll", "AirCorkscrewLandComplete", $"airTime={totalAirTime:F2}s toMove={hasMove}");
        }

        /// <summary>
        /// True while Niko is mid-dive in a Perfect-Dodge Follow-Up Dive-In Roll before entering the ground shoulder roll,
        /// allowing a second Space press to rebound into the Front Twist Flip. Standard lock-on rolls never branch.
        /// </summary>
        public bool CanBranchDiveToTwistFlip()
        {
            if (!state.Rolling || !state.RollFromLock || !state.RollIsPerfectFollowUp || state.RollBranchedFlip || state.RollPerfectJump || state.RollAirCorkscrew) return false;
            if (library == null || library.lockDiveTwistFlip == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= cfg.lockDiveFlipWindowStart && norm <= cfg.lockDiveFlipWindowEnd;
        }

        /// <summary>
        /// Branches an active Lock-On Dive-In Roll during its diving window into the Front Twist Flip
        /// (replaces the shoulder roll with an explosive upward twist-flip jump and superhero landing).
        /// </summary>
        public bool TriggerDiveTwistFlip(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0)
        {
            if (!CanBranchDiveToTwistFlip()) return false;

            float diveNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;

            // Allow subtle directional redirect (up to +/-35 deg) off the dive heading if holding a direction
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            if (flatInput.sqrMagnitude > 0.04f)
            {
                float curYaw = Mathf.Atan2(state.RollDir.x, state.RollDir.z);
                float wantYaw = Mathf.Atan2(flatInput.x, flatInput.z);
                float err = NikoLocoState.WrapYawRad(wantYaw - curYaw);
                float maxSteer = 35f * Mathf.Deg2Rad;
                float newYaw = NikoLocoState.WrapYawRad(curYaw + Mathf.Clamp(err, -maxSteer, maxSteer));
                state.YawRad = newYaw;
                state.RollDir = new Vector3(Mathf.Sin(newYaw), 0f, Mathf.Cos(newYaw)).normalized;
                state.MoveDir = state.RollDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, newYaw * Mathf.Rad2Deg, 0f);
            }

            float clipDur = library.GetDuration(NikoClipId.LockDiveTwistFlip, 0.8833f);
            state.RollBranchedFlip = true;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = clipDur / Mathf.Max(0.5f, cfg.lockDiveFlipAnimScale);
            state.RollInvulnerable = true;
            state.RollWeight = 1f;
            if (threatSource != null && dodgedAttackId != 0)
            {
                threatSource.NotifyAttackDodged(dodgedAttackId);
                state.DodgeLastHitIndex = dodgedAttackId;
                state.DodgeFlashTimer = 0.65f;
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                state.RollCooldownT = 0f;
            }
            else
            {
                state.PerfectDodgeFollowUpLabel = "FRONT TWIST FLIP!";
                state.PerfectDodgeFollowUpSpentFlashT = 0.65f;
            }

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Takeoff, -state.RollDir, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.065f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dive-flip-in", cfg.lockDiveFlipBlendIn);

            DevLog.Action("Roll", "DiveTwistFlip",
                $"diveNorm={diveNorm:F2} dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) dur={state.RollDur:F3}s");
            return true;
        }

        /// <summary>
        /// Launches Niko's fast, stylized directional Front Twist Flip (<see cref="NikoClipId.LockDiveTwistFlip"/>):
        /// - When <paramref name="airbornePerfectDodge"/> is true (timed Space during an incoming boss swing):
        ///   acts as an Airborne Perfect Dodge variant, whiffs the incoming swing, grants airborne evade i-frames,
        ///   and opens the Perfect Dodge Follow-Up meter.
        /// - When <paramref name="airbornePerfectDodge"/> is false (Space pressed while in Perfect Dodge state
        ///   or while the Perfect Dodge Follow-Up meter is active): consumes the follow-up meter and launches
        ///   directionally into the stylized flip.
        /// </summary>
        public bool RequestPerfectTwistFlip(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            bool airbornePerfectDodge,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            if (library == null || library.lockDiveTwistFlip == null) return false;
            if (state.Rolling || state.Attacking || state.Jumping || state.Falling || state.Airborne || state.IsInTraversal) return false;
            if (state.Turning180 && !turnLoco.CanCancel()) return false;
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return false;

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 flipDir = flatInput.sqrMagnitude > 0.04f
                ? flatInput.normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            if (flipDir.sqrMagnitude < 0.001f) flipDir = Vector3.forward;

            float flipYaw = Mathf.Atan2(flipDir.x, flipDir.z);
            float clipDur = library.GetDuration(NikoClipId.LockDiveTwistFlip, 0.8833f);

            state.YawRad = flipYaw;
            state.RollDir = flipDir;
            state.MoveDir = flipDir;
            state.Rolling = true;
            state.RollFromLock = true;
            state.RollIsPerfectFollowUp = true;
            state.RollBranchedFlip = true;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = clipDur / Mathf.Max(0.5f, cfg.lockDiveFlipAnimScale);
            state.RollDist = 3.76f * cfg.lockDiveFlipDistScale * cfg.rollDistScale;
            state.RollEntrySpeed = Mathf.Max(state.SpeedMeter, cfg.lockJogSpeed);
            state.RollFromGait = state.ShiftHeld ? 1 : 0;
            state.RollWeight = 1f;
            state.RollInvulnerable = true;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;

            // Lock-on mode never carries Evolved Sprint
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;

            if (airbornePerfectDodge)
            {
                threatSource?.NotifyAttackDodged(dodgedAttackId);
                state.DodgeLastHitIndex = dodgedAttackId;
                state.DodgeFlashTimer = 0.65f;
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
                state.RollCooldownT = 0f;
            }
            else
            {
                state.ConsumePerfectDodgeFollowUp("FRONT TWIST FLIP!", 0.45f);
            }

            if (root != null) root.rotation = Quaternion.Euler(0f, flipYaw * Mathf.Rad2Deg, 0f);
            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Takeoff, -flipDir, 1.20f);
            rig?.CloakPhysics?.AddCloakGust(1.15f);
            cameraImpulse?.AddVerticalImpact(0.065f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", 0.055f);

            DevLog.Action("Roll", airbornePerfectDodge ? "AirbornePerfectTwistFlip" : "PerfectFollowUpTwistFlip",
                $"dir=({flipDir.x:F2},{flipDir.z:F2}) dur={state.RollDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        /// <summary>
        /// Launches Niko's neutral in-place stylized flared-legs Perfect Jump Dodge (<see cref="NikoClipId.LockPerfectJump"/>)
        /// when Jump Dodges are unlocked via Perfect Dodge [F] and Space is pressed without directional input at perfect timing.
        /// </summary>
        public bool RequestPerfectJumpDodge(
            NikoRigController rig,
            Transform root,
            Vector3 targetFocus,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            if (library == null || library.lockPerfectJump == null) return false;
            if (state.Rolling || state.Attacking || state.Jumping || state.Falling || state.Airborne || state.IsInTraversal) return false;
            if (state.Turning180 && !turnLoco.CanCancel()) return false;
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return false;

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, Vector3.zero);

            Vector3 faceDir = root != null ? (targetFocus - root.position) : Vector3.forward;
            faceDir.y = 0f;
            faceDir = faceDir.sqrMagnitude > 1e-4f
                ? faceDir.normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            float faceYaw = Mathf.Atan2(faceDir.x, faceDir.z);

            float clipDur = library.GetDuration(NikoClipId.LockPerfectJump, 0.8500f);

            state.YawRad = faceYaw;
            state.RollDir = faceDir;
            state.MoveDir = faceDir;
            state.Rolling = true;
            state.RollFromLock = true;
            state.RollIsPerfectFollowUp = true;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = true;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = clipDur;
            state.RollDist = 0f;
            state.RollEntrySpeed = 0f;
            state.RollFromGait = 0;
            state.RollWeight = 1f;
            state.RollInvulnerable = true;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;

            // Lock-on mode never carries Evolved Sprint
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;

            threatSource?.NotifyAttackDodged(dodgedAttackId);
            state.DodgeLastHitIndex = dodgedAttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            if (root != null) root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Takeoff, Vector3.zero, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.055f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", 0.055f);

            DevLog.Action("Roll", "PerfectJumpDodge", $"dur={state.RollDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        public void TickCooldown(float dt)
        {
            if (state.RollCooldownT > 0f)
            {
                state.RollCooldownT = Mathf.Max(0f, state.RollCooldownT - dt);
            }
        }

        public bool CanCancelRecovery()
        {
            if (!state.Rolling || !state.RollFromLock) return false;
            if (state.RollAirCorkscrew)
            {
                if (state.RollAirCorkscrewStage != NikoAirCorkscrewStage.Land || !state.RollFlipLandFxFired)
                {
                    return false;
                }
                return state.RollTimer >= GetCorkscrewLandCancelTime(state.RollDur);
            }
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            float cancelNorm = GetLockRollCancelNorm();
            return norm >= cancelNorm;
        }

        private float GetLockRollCancelNorm()
        {
            if (state.RollIsPerfectFollowUp && state.RollAirCorkscrew && library != null && library.lockAirCorkscrew != null &&
                library.lockAirCorkscrewLastFrame > 0 && library.lockAirCorkscrewCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.lockAirCorkscrewCancelFrame / library.lockAirCorkscrewLastFrame);
            }
            if (state.RollIsPerfectFollowUp && state.RollPerfectJump && library != null && library.lockPerfectJump != null &&
                library.lockPerfectJumpLastFrame > 0 && library.lockPerfectJumpCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.lockPerfectJumpCancelFrame / library.lockPerfectJumpLastFrame);
            }
            if (state.RollIsPerfectFollowUp && state.RollBranchedFlip && library != null && library.lockDiveTwistFlip != null &&
                library.lockDiveTwistFlipLastFrame > 0 && library.lockDiveTwistFlipCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.lockDiveTwistFlipCancelFrame / library.lockDiveTwistFlipLastFrame);
            }
            if (state.RollIsPerfectFollowUp && library != null && library.lockDiveRoll != null &&
                library.lockDiveRollLastFrame > 0 && library.lockDiveRollCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.lockDiveRollCancelFrame / library.lockDiveRollLastFrame);
            }
            return cfg.lockRollCancelNorm;
        }

        public string RejectReason(bool hasLockTarget, bool isPerfectDodgeFollowUp = false)
        {
            bool hasClip = hasLockTarget && isPerfectDodgeFollowUp
                ? (library.GetClip(NikoClipId.LockDiveRoll) != null || library.GetClip(NikoClipId.Roll) != null)
                : library.GetClip(NikoClipId.Roll) != null;
            if (!hasClip) return "no-clip";
            if (state.Rolling) return "busy-roll";
            if (state.Attacking) return "busy-attack";
            if (state.Jumping || state.Falling || state.Airborne) return "busy-air";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Turning180 && !turnLoco.CanCancel()) return "busy-180";
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return "busy-hardland";

            if (hasLockTarget)
            {
                if (!isPerfectDodgeFollowUp && state.RollCooldownT > 0f) return "roll-cooldown";
                return null;
            }

            if (state.Stopping && !(state.StopHoldSprint || state.StopTimer >= 0.08f)) return "busy-stop";

            bool isRunningOrSprinting = (state.GaitLevel >= 0.5f || state.GaitEvolved) &&
                                        state.SpeedMeter >= cfg.RunGaitEnter;
            if (!isRunningOrSprinting) return "not-running";
            return null;
        }

        public bool Request(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null,
            bool isPerfectDodgeFollowUp = false)
        {
            string reason = RejectReason(hasLockTarget, isPerfectDodgeFollowUp);
            if (reason != null)
            {
                DevLog.Event("Roll", "Reject", $"reason={reason} locked={hasLockTarget} followUp={isPerfectDodgeFollowUp} speed={state.SpeedMeter:F2} cd={state.RollCooldownT:F2}s");
                return false;
            }

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            bool useDiveFollowUp = hasLockTarget && isPerfectDodgeFollowUp && library.lockDiveRoll != null;
            NikoClipId chosenClip = useDiveFollowUp ? NikoClipId.LockDiveRoll : NikoClipId.Roll;
            float clipDur = library.GetDuration(chosenClip, useDiveFollowUp ? 1.0500f : 1.1667f);
            state.Rolling = true;
            state.RollFromLock = hasLockTarget;
            state.RollIsPerfectFollowUp = useDiveFollowUp;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollWeight = 1f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            if (useDiveFollowUp)
            {
                state.ConsumePerfectDodgeFollowUp("DIVE-IN FOLLOW-UP!", 0.45f);
            }

            if (hasLockTarget)
            {
                // Lock-on 360-degree directional roll:
                // - Standard Space -> snappy directional combat roll (NikoClipId.Roll)
                // - Space after Perfect Dodge -> readable Dive-In Roll follow-up (NikoClipId.LockDiveRoll, branchable mid-dive)
                Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
                Vector3 rollDir;
                if (flatInput.sqrMagnitude > 0.04f)
                {
                    rollDir = flatInput.normalized;
                }
                else
                {
                    rollDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
                }
                if (rollDir.sqrMagnitude < 0.001f) rollDir = Vector3.forward;

                float rollYaw = Mathf.Atan2(rollDir.x, rollDir.z);
                state.YawRad = rollYaw;
                state.RollDir = rollDir;
                state.MoveDir = rollDir;
                float scale = useDiveFollowUp
                    ? Mathf.Max(0.5f, cfg.lockRollAnimScale)
                    : Mathf.Max(0.90f, cfg.lockStandardRollAnimScale);
                float baseDist = useDiveFollowUp ? cfg.lockRollDist : cfg.lockStandardRollDist;
                state.RollDur = clipDur / scale;
                state.RollDist = Mathf.Max(1.5f, baseDist * cfg.rollDistScale);
                state.RollEntrySpeed = Mathf.Max(state.SpeedMeter, cfg.lockJogSpeed);
                state.RollFromGait = state.ShiftHeld ? 1 : 0;
                state.RollInvulnerable = cfg.lockRollInvulnStart <= 0.001f;

                // Lock-on mode never carries Evolved Sprint
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
                state.EvolvedGraceT = 0f;
                state.SprintHold = false;
                state.GaitSprint = false;
                state.WasSprinting = false;
                state.Sprint = 0f;

                if (root != null) root.rotation = Quaternion.Euler(0f, rollYaw * Mathf.Rad2Deg, 0f);
                footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Land, -rollDir, useDiveFollowUp ? 1.05f : 0.85f);
                rig?.CloakPhysics?.AddCloakGust(useDiveFollowUp ? 0.95f : 0.75f);
                cameraImpulse?.AddVerticalImpact(useDiveFollowUp ? 0.055f : 0.040f);

                poseInertia.CaptureLive(rig);
                if (useDiveFollowUp)
                {
                    poseInertia.Play("lock-roll-in", cfg.lockRollBlendIn);
                }
                else
                {
                    poseInertia.Play("roll-in", cfg.rollBlendIn);
                }

                DevLog.Action("Roll", useDiveFollowUp ? "PerfectFollowUpDiveStart" : "LockStart",
                    $"clip={chosenClip} dir=({rollDir.x:F2},{rollDir.z:F2}) dur={state.RollDur:F3}s dist={state.RollDist:F2}");
                return true;
            }

            state.RollDur = clipDur / Mathf.Max(0.25f, cfg.rollAnimScale);
            state.RollInvulnerable = false;

            float launchSpeed = state.SpeedMeter;
            if (liveInput.sqrMagnitude > 0.0001f)
            {
                float intentYaw = Mathf.Atan2(liveInput.x, liveInput.z);
                float err = NikoLocoState.WrapYawRad(intentYaw - state.YawRad);
                state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + Mathf.Clamp(err, -0.35f, 0.35f));
            }

            state.RollDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            if (state.RollDir.sqrMagnitude < 0.001f) state.RollDir = state.MoveDir.normalized;

            state.RollEntrySpeed = launchSpeed;
            state.RollFromGait = (state.GaitEvolved || state.GaitLevel >= 1.5f)
                ? 2
                : ((state.GaitLevel >= 0.5f || state.ShiftHeld) ? 1 : 0);
            state.RollDist = Mathf.Max(1.2f, launchSpeed * state.RollDur * 0.95f * cfg.rollDistScale);

            if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            poseInertia.CaptureLive(rig);
            poseInertia.Play("roll-in", cfg.rollBlendIn);

            DevLog.Action("Roll", "Start", $"gait={state.RollFromGait} speed={launchSpeed:F2} dist={state.RollDist:F2}");
            return true;
        }

        public Vector3 StepHorizontalDelta(
            NikoRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            out bool stillRolling,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
        {
            stillRolling = false;
            if (!state.Rolling) return Vector3.zero;

            float dur = Mathf.Max(1e-4f, state.RollDur);
            float prev = Mathf.Clamp01(state.RollTimer / dur);
            state.RollTimer += dt;
            float norm = Mathf.Clamp01(state.RollTimer / dur);

            float along;
            if (state.RollFromLock && state.RollAirCorkscrew)
            {
                if (library != null && library.lockAirCorkscrewRoot != null && library.lockAirCorkscrewRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(library.lockAirCorkscrewRoot, prev);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(library.lockAirCorkscrewRoot, norm);
                    along = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.rollDistScale;
                }
                else
                {
                    float prevProg = EvalLockRollTravel01(prev);
                    float curProg = EvalLockRollTravel01(norm);
                    along = (curProg - prevProg) * (3.20f * cfg.rollDistScale);
                }

                state.RollInvulnerable = norm <= 0.74f;
                if (!state.RollFlipLandFxFired && norm >= 0.72f)
                {
                    state.RollFlipLandFxFired = true;
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Land, state.RollDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.080f);
                }

                if (root != null && hasLockTarget && norm > 0.76f)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                        float diff = NikoLocoState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else if (state.RollFromLock && state.RollPerfectJump)
            {
                // In-place stylized backflip Perfect Jump Dodge: zero horizontal drift, full airborne i-frames until landing catch
                along = 0f;
                state.RollInvulnerable = norm <= 0.68f;
                if (!state.RollFlipLandFxFired && norm >= 0.63f)
                {
                    state.RollFlipLandFxFired = true;
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Land, Vector3.zero, 1.10f);
                    rig?.CloakPhysics?.AddCloakGust(0.92f);
                    cameraImpulse?.AddVerticalImpact(0.070f);
                }
            }
            else if (state.RollFromLock && state.RollBranchedFlip)
            {
                if (library != null && library.lockDiveTwistFlipRoot != null && library.lockDiveTwistFlipRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(library.lockDiveTwistFlipRoot, prev);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(library.lockDiveTwistFlipRoot, norm);
                    float distScale = cfg.rollDistScale * cfg.lockDiveFlipDistScale;
                    along = (rCur.x - rPrev.x) * library.modelToWorldScale * distScale;
                }
                else
                {
                    float prevProg = EvalLockRollTravel01(prev);
                    float curProg = EvalLockRollTravel01(norm);
                    along = (curProg - prevProg) * (3.36f * cfg.lockDiveFlipDistScale * cfg.rollDistScale);
                }

                state.RollInvulnerable = norm <= cfg.lockDiveFlipInvulnEnd;

                // Superhero crouch touchdown burst once upon landing (~f52 / norm 0.66)
                if (!state.RollFlipLandFxFired && norm >= 0.66f)
                {
                    state.RollFlipLandFxFired = true;
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, NikoDustBurstKind.Land, state.RollDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.085f);
                }

                // Begin squaring up back toward locked target during late stand-up frames (76%..100%)
                if (root != null && hasLockTarget && norm > 0.76f)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                        float diff = NikoLocoState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else if (state.RollFromLock)
            {
                // Perfect-Dodge Follow-Up Dive-In Roll uses authored root travel; standard Lock-On Roll uses front-loaded curve.
                if (state.RollIsPerfectFollowUp && library != null && library.lockDiveRoll != null && library.lockDiveRollRoot != null && library.lockDiveRollRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(library.lockDiveRollRoot, prev);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(library.lockDiveRollRoot, norm);
                    float distScale = cfg.rollDistScale * (cfg.lockRollDist / 4.35f);
                    along = (rCur.x - rPrev.x) * library.modelToWorldScale * distScale;
                }
                else
                {
                    float prevProg = EvalLockRollTravel01(prev);
                    float curProg = EvalLockRollTravel01(norm);
                    along = (curProg - prevProg) * state.RollDist;
                }
                float invulnStart = state.RollIsPerfectFollowUp ? 0f : cfg.lockRollInvulnStart;
                state.RollInvulnerable = norm >= invulnStart && norm <= cfg.lockRollInvulnEnd;

                // Begin squaring up back toward locked target during late stand-up frames (78%..100%)
                if (root != null && hasLockTarget && norm > 0.78f)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                        float diff = NikoLocoState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else
            {
                along = (norm - prev) * state.RollDist;
                state.RollInvulnerable = false;
            }

            Vector3 delta = state.RollDir * along;

            float span = (norm - prev) * dur;
            if (span > 1e-5f) state.SpeedMeter = Mathf.Abs(along) / span;
            state.MoveDir = state.RollDir;
            state.Sprint = state.RollFromLock
                ? 0f
                : Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);
            state.Walk = 1f;
            state.Pace = 1f;
            state.RollWeight = 1f;

            bool hasMove = liveInput.sqrMagnitude > 0.04f;
            float moveCancelNorm = GetLockRollCancelNorm();
            bool cancelToMove = state.RollFromLock && hasMove && norm >= moveCancelNorm;
            if (norm < 1f && !cancelToMove)
            {
                stillRolling = true;
                return delta;
            }

            FinishRoll(rig, root, liveInput, hasLockTarget);
            return delta;
        }

        public void CancelForAction(NikoRigController rig)
        {
            if (!state.Rolling) return;
            bool wasLock = state.RollFromLock;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollInvulnerable = false;
            state.RollTimer = 0f;
            state.RollWeight = 0f;
            state.RollDist = 0f;
            if (wasLock)
            {
                state.RollCooldownT = Mathf.Max(state.RollCooldownT, cfg.lockRollCooldown);
            }
            poseInertia.CaptureLive(rig);
            poseInertia.Play("roll-out", 0.08f);
            DevLog.Action("Roll", "CancelRecovery", $"locked={wasLock} norm={norm:F2}");
        }

        private static float EvalLockRollTravel01(float norm)
        {
            float u = Mathf.Clamp01(norm / 0.78f);
            return 1f - Mathf.Pow(1f - u, 1.85f);
        }

        private void FinishRoll(NikoRigController rig, Transform root, Vector3 liveInput, bool hasLockTarget)
        {
            bool hasMove = liveInput.sqrMagnitude > 0.0001f;
            bool wasLockRoll = state.RollFromLock;
            bool wasFollowUp = state.RollIsPerfectFollowUp;
            bool wasBranchedFlip = state.RollBranchedFlip;
            bool wasPerfectJump = state.RollPerfectJump;
            bool wasAirCorkscrew = state.RollAirCorkscrew;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollFlipLandFxFired = false;
            state.RollInvulnerable = false;
            state.RollTimer = state.RollDur;
            state.RollWeight = 0f;
            state.RollDist = 0f;

            if (wasLockRoll)
            {
                state.RollCooldownT = Mathf.Max(0f, cfg.lockRollCooldown);
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
                state.EvolvedGraceT = 0f;
                state.GaitSprint = false;
                state.WasSprinting = false;
                state.Sprint = 0f;
                state.GaitLevel = state.ShiftHeld && hasMove ? 1f : 0f;
                state.GaitTier = state.GaitLevel >= 0.5f ? NikoGaitTier.Run : NikoGaitTier.Jog;
                state.GaitMix = state.GaitLevel * 0.5f;
                state.SpeedMeter = hasMove ? cfg.lockJogSpeed * 0.75f : 0f;

                poseInertia.CaptureLive(rig);
                poseInertia.Play("roll-out", wasFollowUp ? cfg.lockRollBlendOut : cfg.rollBlendOut);
                string endKind = wasAirCorkscrew ? "AirCorkscrewEnd" : (wasPerfectJump ? "PerfectJumpEnd" : (wasBranchedFlip ? "DiveTwistFlipEnd" : (wasFollowUp ? "PerfectFollowUpDiveEnd" : "LockEnd")));
                DevLog.Action("Roll", endKind, $"toMove={hasMove} speed={state.SpeedMeter:F2} cd={state.RollCooldownT:F2}s");
                return;
            }

            if (hasMove)
            {
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, state.RollEntrySpeed * 0.92f);
            }

            if (state.RollFromGait >= 2 && (state.ShiftHeld || hasMove))
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.22f;
                state.GaitLevel = 2f;
                state.GaitTier = NikoGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg.sprintEvolveTime;
            }
            else if (state.RollFromGait >= 1 && state.ShiftHeld)
            {
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = NikoGaitTier.Run;
                state.GaitSprint = false;
                state.GaitMix = 0.5f;
            }
            else if (!state.ShiftHeld)
            {
                state.GaitLevel = 0f;
                state.GaitTier = NikoGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
            }

            state.WasSprinting = state.GaitEvolved && hasMove && state.ShiftHeld;

            bool endStop = !hasMove && !hasLockTarget;
            if (endStop)
            {
                stopLoco.Start(rig, root, fromJump: true, sourceClipEnd: NikoClipId.Roll);
            }
            else if (poseInertia.CaptureClipEnd(library, NikoClipId.Roll))
            {
                if (state.GaitEvolved)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Sprint, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Sprint, p);
                }
                else if (state.GaitLevel >= 0.5f || state.ShiftHeld)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Run, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Run, p);
                }
                else if (hasMove)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Jog, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Jog, p);
                }
                poseInertia.Play("roll-out", cfg.rollBlendOut);
            }

            DevLog.Action("Roll", "End", $"tier={state.GaitTier} stop={endStop} speed={state.SpeedMeter:F2}");
        }
    }
}
