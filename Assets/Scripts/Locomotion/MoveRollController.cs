using System;
using EtherealStar.Character;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Forward roll controller supporting:
    /// 1. Free-roam run/sprint forward dive-roll (Key.R) with committed forward momentum and gait/stop handoff.
    /// 2. Lock-on 360-degree directional combat roll (Key.Space while locked on) with evade i-frames,
    ///    front-loaded tumble travel, cancelable stand-up recovery, and brief post-roll cooldown.
    /// </summary>
    public sealed class MoveRollController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;
        private bool rollMacacoHandDustFired;
        private bool rollMacacoSpringDustFired;
        private bool rollMacacoLandDustFired;

        /// <summary>
        /// Fired once per confirmed airborne/follow-up Perfect Dodge before root rotation shifts.
        /// </summary>
        public event Action<PerfectDodgeEvent> PerfectDodgeConfirmed;

        public MoveRollController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock,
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

        public CharacterClipId ActiveClipId()
        {
            if (state.RollFromLock && state.RollIsPerfectFollowUp && library != null)
            {
                if (state.RollAirEvade && library.lockAirEvade != null)
                {
                    return CharacterClipId.LockAirEvade;
                }
                if (state.RollAirCorkscrew)
                {
                    if (state.RollAirCorkscrewStage == AirCorkscrewStage.Start && library.lockAirCorkscrewStart != null)
                    {
                        return CharacterClipId.LockAirCorkscrewStart;
                    }
                    if (state.RollAirCorkscrewStage == AirCorkscrewStage.Land && library.lockAirCorkscrewLand != null)
                    {
                        return CharacterClipId.LockAirCorkscrewLand;
                    }
                    if (library.lockAirCorkscrew != null)
                    {
                        return CharacterClipId.LockAirCorkscrew;
                    }
                }
                if (state.RollPerfectJump && library.lockPerfectJump != null)
                {
                    return CharacterClipId.LockPerfectJump;
                }
                if (state.RollBranchedFlip && library.lockDiveTwistFlip != null)
                {
                    return CharacterClipId.LockDiveTwistFlip;
                }
                if (library.dodgeMacaco != null)
                {
                    return state.RollMacacoMirror && library.dodgeMacacoMirror != null
                        ? CharacterClipId.DodgeMacacoMirror
                        : CharacterClipId.DodgeMacaco;
                }
            }
            return CharacterClipId.Roll;
        }

        /// <summary>
        /// True while Niko is mid-air inside <see cref="CharacterClipId.LockDiveTwistFlip"/> and eligible to branch
        /// downward/forward into the stylized Dive-In Handstand Flip Perfect Dodge (<see cref="CharacterClipId.DodgeMacaco"/>)
        /// on a perfect-timed RMB/F press against a fresh incoming attack or bullet.
        /// </summary>
        public bool CanChainFlipToDiveRoll()
        {
            if (!state.ActiveCapabilities.canAirDodge || !state.ActiveCapabilities.canUseHandstandDive) return false;
            if (!state.Rolling || !state.RollFromLock || !state.RollBranchedFlip || state.RollAirCorkscrew || state.RollAirEvade || state.RollPerfectJump)
            {
                return false;
            }
            if (library == null || library.dodgeMacaco == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= 0.08f && norm <= 0.85f;
        }

        /// <summary>
        /// Mid-air Perfect Dodge branch from <see cref="CharacterClipId.LockDiveTwistFlip"/> on timed RMB/F into
        /// the stylized Dive-In Handstand Flip (<see cref="CharacterClipId.DodgeMacaco"/> / <see cref="CharacterClipId.DodgeMacacoMirror"/>)
        /// with frame-0 evade i-frames, live WASD handstand spring-off steering, threat whiff notification, and Dodge Drive refresh.
        /// </summary>
        public bool TriggerFlipDiveRollDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!CanChainFlipToDiveRoll()) return false;

            float flipNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 diveDir = flatInput.sqrMagnitude > 0.04f ? flatInput.normalized : state.RollDir;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float estDiveDur = library.GetDuration(CharacterClipId.DodgeMacaco, 0.9167f) / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                root != null ? root.position : Vector3.zero,
                root != null ? root.rotation : Quaternion.identity,
                diveDir,
                isDirectional: true,
                expectedDuration: estDiveDur,
                attackId: dodgedAttackId,
                activatedDodgeDrive: !wasDriveOpen,
                isAerial: true));

            // Capture live mid-air pose BEFORE redirecting root so PoseInertia blends smoothly down into the handstand dive
            poseInertia.CaptureLive(rig);
            poseInertia.Play("corkscrew-in", 0.10f);

            if (flatInput.sqrMagnitude > 0.04f)
            {
                Vector3 nextDir = flatInput.normalized;
                float nextYaw = Mathf.Atan2(nextDir.x, nextDir.z);
                state.YawRad = nextYaw;
                state.RollDir = nextDir;
                state.MoveDir = nextDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, nextYaw * Mathf.Rad2Deg, 0f);
            }

            bool useMirror = false;
            if (root != null && state.LockTargetActive && library.dodgeMacacoMirror != null)
            {
                Vector3 toTarget = state.LockTargetPos - root.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f)
                {
                    Vector3 lockFwd = toTarget.normalized;
                    Vector3 lockRight = new(lockFwd.z, 0f, -lockFwd.x);
                    useMirror = Vector3.Dot(state.RollDir, lockRight) < -0.10f;
                }
            }

            CharacterClipId chosenClip = useMirror ? CharacterClipId.DodgeMacacoMirror : CharacterClipId.DodgeMacaco;
            float clipDur = library.GetDuration(chosenClip, 0.9167f);
            state.RollMacacoMirror = useMirror;
            state.RollBranchedFlip = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollPerfectJump = false;
            state.RollFlipLandFxFired = false;
            rollMacacoHandDustFired = false;
            rollMacacoSpringDustFired = false;
            rollMacacoLandDustFired = false;
            state.RollTimer = 0f;
            state.RollDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.RollDist = 5.50f * cfg.dodgeMacacoDistScale;
            state.RollInvulnerable = true;
            state.RollWeight = 1f;

            threatSource?.NotifyAttackDodged(dodgedAttackId);
            state.DodgeLastHitIndex = dodgedAttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -state.RollDir, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.15f);
            cameraImpulse?.AddVerticalImpact(0.035f);

            DevLog.Action("Roll", "FlipToHandstandDivePerfectDodge",
                $"fromFlipNorm={flipNorm:F2} clip={chosenClip} dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) dur={state.RollDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        /// <summary>
        /// True while Niko is mid-air inside <see cref="CharacterClipId.LockDiveTwistFlip"/> and eligible to chain
        /// into the stylized Chest-Wrap Corkscrew Drill (<see cref="CharacterClipId.LockAirCorkscrew"/>) on a
        /// perfect-timed Space press against a fresh incoming attack or bullet.
        /// </summary>
        public bool CanChainAirCorkscrew()
        {
            if (!state.ActiveCapabilities.canAirDodge) return false;
            if (!state.Rolling || !state.RollFromLock || !state.RollBranchedFlip || state.RollAirCorkscrew || state.RollAirEvade || state.RollPerfectJump)
            {
                return false;
            }
            if (library == null || library.lockAirCorkscrew == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= 0.08f && norm <= 0.85f;
        }

        /// <summary>
        /// Mid-air Perfect Dodge chain from <see cref="CharacterClipId.LockDiveTwistFlip"/> into the high-launch,
        /// indefinitely looping Chest-Wrap Corkscrew Drill (<see cref="CharacterClipId.LockAirCorkscrew"/>).
        /// Transfers live mid-air Hips lift seamlessly into world root Y (zero vertical dip), then rockets
        /// Niko upward under real ballistic gravity until actual ground touchdown.
        /// </summary>
        public bool TriggerAirCorkscrewDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!CanChainAirCorkscrew()) return false;

            float flipNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 corkLaunchDir = ((flatInput.sqrMagnitude > 0.04f ? flatInput.normalized : state.RollDir) * cfg.corkscrewGlideSpeed +
                                     Vector3.up * (cfg.corkscrewLaunchVelY * 0.45f)).normalized;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                root != null ? root.position : Vector3.zero,
                root != null ? root.rotation : Quaternion.identity,
                corkLaunchDir,
                isDirectional: true,
                expectedDuration: 0.45f,
                attackId: dodgedAttackId,
                activatedDodgeDrive: !wasDriveOpen,
                isAerial: true));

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
                ? library.GetDuration(CharacterClipId.LockAirCorkscrewStart, 0.2167f)
                : library.GetDuration(CharacterClipId.LockAirCorkscrew, 0.2000f);
            state.RollAirCorkscrew = true;
            state.RollAirCorkscrewStage = hasStartClip ? AirCorkscrewStage.Start : AirCorkscrewStage.Loop;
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

            rig?.CloakPhysics?.AddCloakGust(1.35f);
            cameraImpulse?.AddVerticalImpact(0.045f);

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
        /// 1. Start (<see cref="CharacterClipId.LockAirCorkscrewStart"/>): Ball pose -> snap open into corkscrew during ascent.
        /// 2. Loop (<see cref="CharacterClipId.LockAirCorkscrew"/>): Fast 360-deg acrobatic corkscrew spin indefinitely while airborne.
        /// 3. Land (<see cref="CharacterClipId.LockAirCorkscrewLand"/>): Kinematic pre-land open-out -> grounded landing crouch -> recovery.
        /// </summary>
        public bool StepAirCorkscrew(
            CharacterRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            Func<Vector3, float> sampleFloorY,
            Action<Vector3> moveRootHorizontal,
            Action<float> setRootY,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!state.Rolling || !state.RollAirCorkscrew) return false;

            state.RollWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            bool hasMove = flatInput.sqrMagnitude > 0.04f;
            float landDur = library != null && library.lockAirCorkscrewLand != null
                ? library.GetDuration(CharacterClipId.LockAirCorkscrewLand, 0.5667f)
                : 0.5667f;
            float touchdownTime = GetCorkscrewLandTouchdownTime(landDur);
            float cancelTime = GetCorkscrewLandCancelTime(landDur);

            // =========================================================================
            // PHASE 3B: GROUNDED LANDING CROUCH & RECOVERY (post-touchdown)
            // =========================================================================
            if (state.RollAirCorkscrewStage == AirCorkscrewStage.Land && state.RollFlipLandFxFired)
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
            if (hasMove && state.RollAirCorkscrewStage != AirCorkscrewStage.Land)
            {
                Vector3 desired = flatInput.normalized;
                state.RollDir = Vector3.Slerp(state.RollDir, desired, 1f - Mathf.Exp(-2.2f * dt)).normalized;
                state.YawRad = Mathf.Atan2(state.RollDir.x, state.RollDir.z);
                if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            }

            float glideMul = state.RollAirCorkscrewStage == AirCorkscrewStage.Land ? 0.55f : 1.0f;
            Vector3 horizDelta = state.RollDir * (cfg.corkscrewGlideSpeed * glideMul * dt);
            if (horizDelta.sqrMagnitude > 1e-10f)
            {
                moveRootHorizontal?.Invoke(horizDelta);
            }
            state.SpeedMeter = cfg.corkscrewGlideSpeed * glideMul;
            state.MoveDir = state.RollDir;

            float prevY = root != null ? root.position.y : 0f;
            float gravity = Mathf.Max(1f, cfg.fallGravity);
            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, gravity, cfg.terminalVel, dt, out float nextVy);
            state.VelY = nextVy;
            float nextY = prevY + dy;
            float floorY = (sampleFloorY != null && root != null) ? sampleFloorY(root.position) : 0f;
            bool touchedGround = state.VelY <= 0f && nextY <= floorY + 0.02f;

            // 1. Start (Ball -> Corkscrew) seamless handoff into fast Loop (exact fEnd == f0 seam!)
            if (state.RollAirCorkscrewStage == AirCorkscrewStage.Start && !touchedGround && state.RollTimer >= state.RollDur)
            {
                state.RollAirCorkscrewStage = AirCorkscrewStage.Loop;
                state.RollTimer = 0f;
                state.RollDur = library != null
                    ? library.GetDuration(CharacterClipId.LockAirCorkscrew, 0.2000f)
                    : 0.2000f;
            }

            // 2. Kinematic pre-land open-out trigger from Loop -> Land when time-to-impact <= open-out duration
            if (state.RollAirCorkscrewStage == AirCorkscrewStage.Loop &&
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
                    state.RollAirCorkscrewStage = AirCorkscrewStage.Land;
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

                footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.MediumLand, state.RollDir, 1.25f);
                rig?.CloakPhysics?.AddCloakGust(1.05f);
                cameraImpulse?.AddVerticalImpact(0.060f);

                if (library != null && library.lockAirCorkscrewLand != null)
                {
                    if (state.RollAirCorkscrewStage != AirCorkscrewStage.Land)
                    {
                        poseInertia.CaptureLive(rig);
                        poseInertia.Play("corkscrew-in", 0.08f);
                        state.RollAirCorkscrewStage = AirCorkscrewStage.Land;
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
            if (state.RollAirCorkscrewStage == AirCorkscrewStage.Land && !state.RollFlipLandFxFired && state.RollTimer > touchdownTime)
            {
                state.RollTimer = touchdownTime;
            }

            setRootY?.Invoke(nextY);
            return true;
        }

        private void ExitAirCorkscrewClean(CharacterRigController rig, bool hasMove)
        {
            float totalAirTime = state.RollAirCorkscrewTotalAirTime;
            state.Airborne = false;
            state.VelY = 0f;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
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
            state.GaitTier = state.GaitLevel >= 0.5f ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog;
            state.GaitMix = state.GaitLevel * 0.5f;
            state.SpeedMeter = hasMove ? cfg.lockJogSpeed * 0.75f : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("corkscrew-out", cfg.corkscrewBlendOut);

            DevLog.Action("Roll", "AirCorkscrewLandComplete", $"airTime={totalAirTime:F2}s toMove={hasMove}");
        }

        /// <summary>
        /// True while Niko is airborne inside the Corkscrew flying animation (<see cref="CharacterClipId.LockAirCorkscrew"/>)
        /// prior to ground touchdown and eligible to chain into the exaggerated horizontal B-Twist Aerial Evade
        /// (<see cref="CharacterClipId.LockAirEvade"/>) on a fresh Perfect Dodge click.
        /// </summary>
        public bool CanChainAirEvade()
        {
            if (!state.ActiveCapabilities.canAirDodge) return false;
            if (!state.Rolling || !state.RollAirCorkscrew || state.RollAirEvade || state.RollFlipLandFxFired)
            {
                return false;
            }
            if (library == null || library.lockAirEvade == null) return false;
            return state.RollAirCorkscrewTotalAirTime >= 0.06f;
        }

        /// <summary>
        /// Mid-air Perfect Dodge chain from the flying Corkscrew Drill into the stylized B-Twist Aerial Evade
        /// (<see cref="CharacterClipId.LockAirEvade"/>, authored from <c>Aerial Evade.fbx</c> frames 47–76).
        /// Preserves live elevation, grants a crisp aerodynamic lift pop &amp; horizontal evasion glide with
        /// full evade i-frames, whiffs the incoming threat, and refreshes Dodge Drive.
        /// </summary>
        public bool TriggerAirEvadeDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!CanChainAirEvade()) return false;

            float corkAirTime = state.RollAirCorkscrewTotalAirTime;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 evadeDir = flatInput.sqrMagnitude > 0.04f ? flatInput.normalized : state.RollDir;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float evadeDur = library.GetDuration(CharacterClipId.LockAirEvade, 0.7667f);
            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                root != null ? root.position : Vector3.zero,
                root != null ? root.rotation : Quaternion.identity,
                evadeDir,
                isDirectional: true,
                expectedDuration: evadeDur,
                attackId: dodgedAttackId,
                activatedDodgeDrive: !wasDriveOpen,
                isAerial: true));

            // Capture live mid-air Corkscrew pose BEFORE rotating root so PoseInertia blends smoothly into B-Twist entry
            poseInertia.CaptureLive(rig);
            poseInertia.Play("air-evade-in", cfg.airEvadeBlendIn);

            if (flatInput.sqrMagnitude > 0.04f)
            {
                Vector3 nextDir = flatInput.normalized;
                float nextYaw = Mathf.Atan2(nextDir.x, nextDir.z);
                state.YawRad = nextYaw;
                state.RollDir = nextDir;
                state.MoveDir = nextDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, nextYaw * Mathf.Rad2Deg, 0f);
            }

            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollAirEvade = true;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = evadeDur;
            state.RollInvulnerable = true;
            state.RollWeight = 1f;
            state.Airborne = true;
            state.VelY = Mathf.Max(state.VelY * 0.45f + cfg.airEvadeLaunchVelY, cfg.airEvadeLaunchVelY);

            threatSource?.NotifyAttackDodged(dodgedAttackId);
            state.DodgeLastHitIndex = dodgedAttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            rig?.CloakPhysics?.AddCloakGust(1.35f);
            cameraImpulse?.AddVerticalImpact(0.038f);

            DevLog.Action("Roll", "AirEvadeLaunch",
                $"fromCorkAir={corkAirTime:F2}s dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) velY={state.VelY:F1} y={(root != null ? root.position.y : 0f):F2} dur={evadeDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        /// <summary>
        /// Steps the airborne B-Twist Aerial Evade (<see cref="CharacterClipId.LockAirEvade"/>) under real ballistic
        /// gravity and sweeping horizontal glide until ground touchdown or natural mid-air completion into fall.
        /// </summary>
        public bool StepAirEvade(
            CharacterRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            Func<Vector3, float> sampleFloorY,
            Action<Vector3> moveRootHorizontal,
            Action<float> setRootY,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!state.Rolling || !state.RollAirEvade) return false;

            state.RollWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;
            state.Airborne = true;

            state.RollTimer += dt;
            float dur = Mathf.Max(1e-4f, state.RollDur);
            float norm = Mathf.Clamp01(state.RollTimer / dur);

            // Evade i-frames stay active through the full horizontal B-Twist & aerial leg whip-out
            state.RollInvulnerable = norm <= 0.84f;

            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            bool hasMove = flatInput.sqrMagnitude > 0.04f;
            if (hasMove && norm < 0.85f)
            {
                Vector3 desired = flatInput.normalized;
                state.RollDir = Vector3.Slerp(state.RollDir, desired, 1f - Mathf.Exp(-2.6f * dt)).normalized;
                state.YawRad = Mathf.Atan2(state.RollDir.x, state.RollDir.z);
                if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            }

            float glideEase = norm <= 0.78f ? 1.0f : Mathf.Lerp(1.0f, 0.50f, Mathf.InverseLerp(0.78f, 1.0f, norm));
            float glideSpeed = cfg.airEvadeGlideSpeed * glideEase;
            Vector3 horizDelta = state.RollDir * (glideSpeed * dt);
            if (horizDelta.sqrMagnitude > 1e-10f)
            {
                moveRootHorizontal?.Invoke(horizDelta);
            }
            state.SpeedMeter = glideSpeed;
            state.MoveDir = state.RollDir;

            float prevY = root != null ? root.position.y : 0f;
            float gravity = Mathf.Max(1f, cfg.fallGravity);
            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, gravity, cfg.terminalVel, dt, out float nextVy);
            state.VelY = nextVy;
            float nextY = prevY + dy;
            float floorY = (sampleFloorY != null && root != null) ? sampleFloorY(root.position) : 0f;
            bool touchedGround = state.VelY <= 0f && nextY <= floorY + 0.02f;

            if (touchedGround)
            {
                setRootY?.Invoke(floorY);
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
                footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.MediumLand, state.RollDir, 1.20f);
                rig?.CloakPhysics?.AddCloakGust(1.00f);
                cameraImpulse?.AddVerticalImpact(0.045f);
                state.LandCushionVel = -4.2f;
                ExitAirEvadeClean(rig, hasMove, toAirFall: false, currentY: floorY);
                return false;
            }

            setRootY?.Invoke(nextY);

            if (state.RollTimer >= dur)
            {
                bool stillAirborne = nextY > floorY + 0.15f;
                if (!stillAirborne)
                {
                    setRootY?.Invoke(floorY);
                    state.LandCushionVel = -3.4f;
                }
                ExitAirEvadeClean(rig, hasMove, toAirFall: stillAirborne, currentY: stillAirborne ? nextY : floorY);
                return false;
            }

            return true;
        }

        private void ExitAirEvadeClean(CharacterRigController rig, bool hasMove, bool toAirFall, float currentY)
        {
            float carrySpeed = state.SpeedMeter;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollAirEvade = false;
            state.RollFlipLandFxFired = false;
            state.RollInvulnerable = false;
            state.RollWeight = 0f;
            state.RollDist = 0f;
            state.RollCooldownT = Mathf.Max(0f, cfg.lockRollCooldown);

            if (toAirFall)
            {
                state.Airborne = true;
                state.Falling = true;
                state.FallTimer = 0f;
                state.FallStartY = currentY;
                state.FallPeakY = currentY;
                state.FallEntrySpeed = carrySpeed;
                state.FallFromGait = state.ShiftHeld ? 1 : 0;
                state.AirVel = state.RollDir * carrySpeed;
                poseInertia.CaptureLive(rig);
                poseInertia.Play("air-evade-fall", cfg.airEvadeBlendOut);
                DevLog.Action("Roll", "AirEvadeToFall", $"y={currentY:F2} velY={state.VelY:F1} speed={carrySpeed:F2}");
                return;
            }

            state.Airborne = false;
            state.VelY = 0f;
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.GaitLevel = state.ShiftHeld && hasMove ? 1f : 0f;
            state.GaitTier = state.GaitLevel >= 0.5f ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog;
            state.GaitMix = state.GaitLevel * 0.5f;
            state.SpeedMeter = hasMove ? (state.LockTargetActive ? cfg.lockJogSpeed * 0.80f : cfg.jogSpeed * 0.85f) : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("air-evade-out", cfg.airEvadeBlendOut);

            DevLog.Action("Roll", "AirEvadeLandComplete", $"toMove={hasMove}");
        }

        /// <summary>
        /// True while Niko is mid-dive in a Perfect-Dodge Follow-Up Dive-In Roll before entering the ground shoulder roll,
        /// allowing a second Space press to rebound into the Front Twist Flip. Standard lock-on rolls never branch.
        /// </summary>
        public bool CanBranchDiveToTwistFlip()
        {
            if (!state.ActiveCapabilities.canAirDodge) return false;
            if (!state.Rolling || !state.RollFromLock || !state.RollIsPerfectFollowUp || state.RollBranchedFlip || state.RollPerfectJump || state.RollAirCorkscrew || state.RollAirEvade) return false;
            if (library == null || library.lockDiveTwistFlip == null) return false;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            return norm >= cfg.lockDiveFlipWindowStart && norm <= cfg.lockDiveFlipWindowEnd;
        }

        /// <summary>
        /// Branches an active Lock-On Dive-In Roll during its diving window into the Front Twist Flip
        /// (replaces the shoulder roll with an explosive upward twist-flip jump and superhero landing).
        /// </summary>
        public bool TriggerDiveTwistFlip(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0)
        {
            if (!CanBranchDiveToTwistFlip()) return false;

            float diveNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 0f;
            Vector3 originPos = root != null ? root.position : Vector3.zero;
            Quaternion originRot = root != null ? root.rotation : Quaternion.identity;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;

            // Allow subtle directional redirect (up to +/-35 deg) off the dive heading if holding a direction
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 nextFlipDir = state.RollDir;
            if (flatInput.sqrMagnitude > 0.04f)
            {
                float curYaw = Mathf.Atan2(state.RollDir.x, state.RollDir.z);
                float wantYaw = Mathf.Atan2(flatInput.x, flatInput.z);
                float err = CharacterLocomotionState.WrapYawRad(wantYaw - curYaw);
                float maxSteer = 35f * Mathf.Deg2Rad;
                float newYaw = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(err, -maxSteer, maxSteer));
                nextFlipDir = new Vector3(Mathf.Sin(newYaw), 0f, Mathf.Cos(newYaw)).normalized;
            }

            float clipDur = library.GetDuration(CharacterClipId.LockDiveTwistFlip, 0.8833f);
            float scaledFlipDur = clipDur / Mathf.Max(0.5f, cfg.lockDiveFlipAnimScale);
            if (threatSource != null && dodgedAttackId != 0)
            {
                PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                    root,
                    originPos,
                    originRot,
                    nextFlipDir,
                    isDirectional: true,
                    expectedDuration: scaledFlipDur,
                    attackId: dodgedAttackId,
                    activatedDodgeDrive: !wasDriveOpen,
                    isAerial: true));
            }

            if (flatInput.sqrMagnitude > 0.04f)
            {
                float newYaw = Mathf.Atan2(nextFlipDir.x, nextFlipDir.z);
                state.YawRad = newYaw;
                state.RollDir = nextFlipDir;
                state.MoveDir = nextFlipDir;
                if (root != null) root.rotation = Quaternion.Euler(0f, newYaw * Mathf.Rad2Deg, 0f);
            }

            state.RollBranchedFlip = true;
            state.RollFlipLandFxFired = false;
            state.RollTimer = 0f;
            state.RollDur = scaledFlipDur;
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

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Takeoff, -state.RollDir, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.035f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dive-flip-in", cfg.lockDiveFlipBlendIn);

            DevLog.Action("Roll", "DiveTwistFlip",
                $"diveNorm={diveNorm:F2} dir=({state.RollDir.x:F2},{state.RollDir.z:F2}) dur={state.RollDur:F3}s");
            return true;
        }

        /// <summary>
        /// Launches Niko's fast, stylized directional Front Twist Flip (<see cref="CharacterClipId.LockDiveTwistFlip"/>):
        /// - When <paramref name="airbornePerfectDodge"/> is true (timed Space during an incoming boss swing):
        ///   acts as an Airborne Perfect Dodge variant, whiffs the incoming swing, grants airborne evade i-frames,
        ///   and opens the Perfect Dodge Follow-Up meter.
        /// - When <paramref name="airbornePerfectDodge"/> is false (Space pressed while in Perfect Dodge state
        ///   or while the Perfect Dodge Follow-Up meter is active): consumes the follow-up meter and launches
        ///   directionally into the stylized flip.
        /// </summary>
        public bool RequestPerfectTwistFlip(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool airbornePerfectDodge,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!state.ActiveCapabilities.canAirDodge || !state.ActiveCapabilities.canDodgeDrive) return false;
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
            float clipDur = library.GetDuration(CharacterClipId.LockDiveTwistFlip, 0.8833f);
            float scaledDur = clipDur / Mathf.Max(0.5f, cfg.lockDiveFlipAnimScale);

            if (airbornePerfectDodge)
            {
                bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
                PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                    root,
                    root != null ? root.position : Vector3.zero,
                    root != null ? root.rotation : Quaternion.identity,
                    flipDir,
                    isDirectional: true,
                    expectedDuration: scaledDur,
                    attackId: dodgedAttackId,
                    activatedDodgeDrive: !wasDriveOpen,
                    isAerial: true));
            }

            state.YawRad = flipYaw;
            state.RollDir = flipDir;
            state.MoveDir = flipDir;
            state.Rolling = true;
            state.RollFromLock = true;
            state.RollIsPerfectFollowUp = true;
            state.RollBranchedFlip = true;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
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
            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Takeoff, -flipDir, 1.20f);
            rig?.CloakPhysics?.AddCloakGust(1.15f);
            cameraImpulse?.AddVerticalImpact(0.035f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", 0.055f);

            DevLog.Action("Roll", airbornePerfectDodge ? "AirbornePerfectTwistFlip" : "PerfectFollowUpTwistFlip",
                $"dir=({flipDir.x:F2},{flipDir.z:F2}) dur={state.RollDur:F3}s attackId={dodgedAttackId}");
            return true;
        }

        /// <summary>
        /// Launches Niko's neutral in-place stylized flared-legs Perfect Jump Dodge (<see cref="CharacterClipId.LockPerfectJump"/>)
        /// when Jump Dodges are unlocked via Perfect Dodge [F] and Space is pressed without directional input at perfect timing.
        /// </summary>
        public bool RequestPerfectJumpDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 targetFocus,
            IDodgeableThreat threatSource = null,
            int dodgedAttackId = 0,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!state.ActiveCapabilities.canAirDodge || !state.ActiveCapabilities.canDodgeDrive) return false;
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

            float clipDur = library.GetDuration(CharacterClipId.LockPerfectJump, 0.8500f);

            // In-place stationary Perfect Jump Dodge: afterimage without misleading horizontal speed lines.
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                root != null ? root.position : Vector3.zero,
                root != null ? root.rotation : Quaternion.identity,
                Vector3.zero,
                isDirectional: false,
                expectedDuration: clipDur,
                attackId: dodgedAttackId,
                activatedDodgeDrive: !wasDriveOpen,
                isAerial: true));

            state.YawRad = faceYaw;
            state.RollDir = faceDir;
            state.MoveDir = faceDir;
            state.Rolling = true;
            state.RollFromLock = true;
            state.RollIsPerfectFollowUp = true;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = true;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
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
            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Takeoff, Vector3.zero, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.030f);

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
            if (state.RollAirEvade)
            {
                return false;
            }
            if (state.RollAirCorkscrew)
            {
                if (state.RollAirCorkscrewStage != AirCorkscrewStage.Land || !state.RollFlipLandFxFired)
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
            if (state.RollIsPerfectFollowUp && library != null && library.dodgeMacaco != null &&
                library.dodgeMacacoLastFrame > 0 && library.dodgeMacacoCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.dodgeMacacoCancelFrame / library.dodgeMacacoLastFrame);
            }
            return cfg.lockRollCancelNorm;
        }

        public string RejectReason(bool hasLockTarget, bool isPerfectDodgeFollowUp = false)
        {
            if (hasLockTarget && !state.ActiveCapabilities.canGroundDodge) return "stance-disabled";
            if (!hasLockTarget && !state.ActiveCapabilities.canFreeRoamRoll) return "stance-disabled";
            if (isPerfectDodgeFollowUp && (!state.ActiveCapabilities.canDodgeDrive || !state.ActiveCapabilities.canUseHandstandDive)) return "stance-disabled";

            bool hasClip = hasLockTarget && isPerfectDodgeFollowUp
                ? (library.GetClip(CharacterClipId.DodgeMacaco) != null || library.GetClip(CharacterClipId.Roll) != null)
                : library.GetClip(CharacterClipId.Roll) != null;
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
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null,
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

            bool useDiveFollowUp = hasLockTarget && isPerfectDodgeFollowUp && library.dodgeMacaco != null;
            bool useMacacoMirror = false;
            if (useDiveFollowUp && root != null && state.LockTargetActive && library.dodgeMacacoMirror != null)
            {
                Vector3 toTarget = state.LockTargetPos - root.position;
                toTarget.y = 0f;
                Vector3 flatDir = new(liveInput.x, 0f, liveInput.z);
                if (toTarget.sqrMagnitude > 1e-4f && flatDir.sqrMagnitude > 0.04f)
                {
                    Vector3 lockFwd = toTarget.normalized;
                    Vector3 lockRight = new(lockFwd.z, 0f, -lockFwd.x);
                    useMacacoMirror = Vector3.Dot(flatDir.normalized, lockRight) < -0.10f;
                }
            }
            CharacterClipId chosenClip = useDiveFollowUp
                ? (useMacacoMirror ? CharacterClipId.DodgeMacacoMirror : CharacterClipId.DodgeMacaco)
                : CharacterClipId.Roll;
            float clipDur = library.GetDuration(chosenClip, useDiveFollowUp ? 0.9167f : 1.1667f);
            state.Rolling = true;
            state.RollFromLock = hasLockTarget;
            state.RollIsPerfectFollowUp = useDiveFollowUp;
            state.RollMacacoMirror = useMacacoMirror;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollFlipLandFxFired = false;
            rollMacacoHandDustFired = false;
            rollMacacoSpringDustFired = false;
            rollMacacoLandDustFired = false;
            state.RollTimer = 0f;
            state.RollWeight = 1f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            if (useDiveFollowUp)
            {
                state.ConsumePerfectDodgeFollowUp("HANDSTAND DIVE!", 0.45f);
            }

            if (hasLockTarget)
            {
                // Lock-on 360-degree directional roll:
                // - Standard Space -> snappy directional combat roll (CharacterClipId.Roll)
                // - Follow-up dive -> Dive-In Handstand Flip (CharacterClipId.DodgeMacaco / Mirror, branchable mid-dive)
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
                    ? Mathf.Max(0.5f, cfg.dodgeAnimScale)
                    : Mathf.Max(0.90f, cfg.lockStandardRollAnimScale);
                float baseDist = useDiveFollowUp ? 5.50f * cfg.dodgeMacacoDistScale : cfg.lockStandardRollDist;
                float stanceDodgeScale = useDiveFollowUp
                    ? 1f
                    : Mathf.Clamp(state.ActiveCapabilities.groundDodgeDistanceMultiplier > 0.01f ? state.ActiveCapabilities.groundDodgeDistanceMultiplier : 1f, 0.35f, 1.4f);
                state.RollDur = clipDur / scale;
                state.RollDist = Mathf.Max(1.1f, baseDist * (useDiveFollowUp ? 1f : cfg.rollDistScale * stanceDodgeScale));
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
                footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -rollDir, useDiveFollowUp ? 1.05f : 0.85f);
                rig?.CloakPhysics?.AddCloakGust(useDiveFollowUp ? 0.95f : 0.75f);
                cameraImpulse?.AddVerticalImpact(useDiveFollowUp ? 0.030f : 0.025f);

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
                float err = CharacterLocomotionState.WrapYawRad(intentYaw - state.YawRad);
                state.YawRad = CharacterLocomotionState.WrapYawRad(state.YawRad + Mathf.Clamp(err, -0.35f, 0.35f));
            }

            state.RollDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            if (state.RollDir.sqrMagnitude < 0.001f) state.RollDir = state.MoveDir.normalized;

            state.RollEntrySpeed = launchSpeed;
            state.RollFromGait = (state.GaitEvolved || state.GaitLevel >= 1.5f)
                ? 2
                : ((state.GaitLevel >= 0.5f || state.SprintIntentActive) ? 1 : 0);
            float freeRollDistScale = Mathf.Clamp(state.ActiveCapabilities.groundDodgeDistanceMultiplier > 0.01f ? state.ActiveCapabilities.groundDodgeDistanceMultiplier : 1f, 0.35f, 1.4f);
            state.RollDist = Mathf.Max(1.1f, launchSpeed * state.RollDur * 0.95f * cfg.rollDistScale * freeRollDistScale);

            if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            poseInertia.CaptureLive(rig);
            poseInertia.Play("roll-in", cfg.rollBlendIn);

            DevLog.Action("Roll", "Start", $"gait={state.RollFromGait} speed={launchSpeed:F2} dist={state.RollDist:F2}");
            return true;
        }

        public Vector3 StepHorizontalDelta(
            CharacterRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            out bool stillRolling,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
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
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(library.lockAirCorkscrewRoot, prev);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(library.lockAirCorkscrewRoot, norm);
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
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, state.RollDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.045f);
                }

                if (root != null && hasLockTarget && norm > 0.76f)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                        float diff = CharacterLocomotionState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = CharacterLocomotionState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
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
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, Vector3.zero, 1.10f);
                    rig?.CloakPhysics?.AddCloakGust(0.92f);
                    cameraImpulse?.AddVerticalImpact(0.040f);
                }
            }
            else if (state.RollFromLock && state.RollBranchedFlip)
            {
                if (library != null && library.lockDiveTwistFlipRoot != null && library.lockDiveTwistFlipRoot.Length > 1)
                {
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(library.lockDiveTwistFlipRoot, prev);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(library.lockDiveTwistFlipRoot, norm);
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
                    footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, state.RollDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.050f);
                }

                // Begin squaring up back toward locked target during late stand-up frames (76%..100%)
                if (root != null && hasLockTarget && norm > 0.76f)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                        float diff = CharacterLocomotionState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = CharacterLocomotionState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else if (state.RollFromLock)
            {
                // Perfect-Dodge Follow-Up Dive-In Handstand Flip (DodgeMacaco) uses authored root travel +
                // live WASD spring-off steering; standard Lock-On Roll uses front-loaded tumble curve.
                if (state.RollIsPerfectFollowUp && library != null && library.dodgeMacaco != null)
                {
                    if (norm >= 0.34f && norm <= 0.62f && liveInput.sqrMagnitude > 0.04f)
                    {
                        Vector3 springWish = new(liveInput.x, 0f, liveInput.z);
                        if (springWish.sqrMagnitude > 0.04f)
                        {
                            springWish.Normalize();
                            Vector3 curDir = state.RollDir.sqrMagnitude > 1e-4f ? state.RollDir.normalized : springWish;
                            float curYaw = Mathf.Atan2(curDir.x, curDir.z);
                            float wishYaw = Mathf.Atan2(springWish.x, springWish.z);
                            float diff = CharacterLocomotionState.WrapYawRad(wishYaw - curYaw);
                            float steerRate = norm <= 0.50f ? 9.5f : 2.5f;
                            float stepYaw = Mathf.Sign(diff) * Mathf.Min(Mathf.Abs(diff), steerRate * dt);
                            float newYaw = CharacterLocomotionState.WrapYawRad(curYaw + stepYaw);
                            state.RollDir = new Vector3(Mathf.Sin(newYaw), 0f, Mathf.Cos(newYaw));
                            state.YawRad = newYaw;
                            if (root != null) root.rotation = Quaternion.Euler(0f, newYaw * Mathf.Rad2Deg, 0f);
                        }
                    }

                    if (library.dodgeMacacoRoot != null && library.dodgeMacacoRoot.Length > 1)
                    {
                        Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(library.dodgeMacacoRoot, prev);
                        Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(library.dodgeMacacoRoot, norm);
                        along = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeMacacoDistScale;
                    }
                    else
                    {
                        float prevProg = EvalLockRollTravel01(prev);
                        float curProg = EvalLockRollTravel01(norm);
                        along = (curProg - prevProg) * state.RollDist;
                    }

                    if (!rollMacacoHandDustFired && norm >= 0.28f && root != null)
                    {
                        rollMacacoHandDustFired = true;
                        footDust?.SpawnBurst(root.position, DustBurstKind.Land, -state.RollDir, 1.00f);
                        rig?.CloakPhysics?.AddCloakGust(0.85f);
                    }
                    if (!rollMacacoSpringDustFired && norm >= 0.43f && root != null)
                    {
                        rollMacacoSpringDustFired = true;
                        footDust?.SpawnBurst(root.position, DustBurstKind.Land, -state.RollDir, 1.35f);
                        rig?.CloakPhysics?.AddCloakGust(1.15f);
                    }
                    if (!rollMacacoLandDustFired && norm >= 0.64f && root != null)
                    {
                        rollMacacoLandDustFired = true;
                        footDust?.SpawnBurst(root.position, DustBurstKind.Land, state.RollDir, 1.10f);
                        rig?.CloakPhysics?.AddCloakGust(0.95f);
                    }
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
                        float diff = CharacterLocomotionState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = CharacterLocomotionState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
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
            bool isMacacoDive = state.RollFromLock && state.RollIsPerfectFollowUp && !state.RollBranchedFlip && !state.RollPerfectJump && !state.RollAirCorkscrew && library != null && library.dodgeMacaco != null;
            float moveCancelNorm = isMacacoDive ? Mathf.Max(GetLockRollCancelNorm(), 0.66f) : GetLockRollCancelNorm();
            bool cancelToMove = state.RollFromLock && hasMove && norm >= moveCancelNorm;
            if (norm < 1f && !cancelToMove)
            {
                stillRolling = true;
                return delta;
            }

            FinishRoll(rig, root, liveInput, hasLockTarget);
            return delta;
        }

        public void CancelForAction(CharacterRigController rig)
        {
            if (!state.Rolling) return;
            bool wasLock = state.RollFromLock;
            float norm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollMacacoMirror = false;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollFlipLandFxFired = false;
            rollMacacoHandDustFired = false;
            rollMacacoSpringDustFired = false;
            rollMacacoLandDustFired = false;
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

        private void FinishRoll(CharacterRigController rig, Transform root, Vector3 liveInput, bool hasLockTarget)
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
            state.RollMacacoMirror = false;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollFlipLandFxFired = false;
            rollMacacoHandDustFired = false;
            rollMacacoSpringDustFired = false;
            rollMacacoLandDustFired = false;
            state.RollInvulnerable = false;
            state.RollTimer = state.RollDur;
            state.RollWeight = 0f;
            state.RollDist = 0f;

            if (wasLockRoll)
            {
                state.RollCooldownT = Mathf.Max(0f, cfg.lockRollCooldown);
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
                state.EvolvedGraceT = 0f;
                state.GaitSprint = false;
                state.WasSprinting = false;
                state.Sprint = 0f;
                state.GaitLevel = state.ShiftHeld && hasMove ? 1f : 0f;
                state.GaitTier = state.GaitLevel >= 0.5f ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog;
                state.GaitMix = state.GaitLevel * 0.5f;
                state.SpeedMeter = hasMove ? (hasLockTarget ? cfg.lockJogSpeed * 0.75f : cfg.jogSpeed * 0.85f) : 0f;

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

            if (state.RollFromGait >= 2 && (state.SprintIntentActive || hasMove))
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.22f;
                state.GaitLevel = 2f;
                state.GaitTier = LocomotionGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg.sprintEvolveTime;
            }
            else if (state.RollFromGait >= 1 && state.SprintIntentActive)
            {
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitSprint = false;
                state.GaitMix = 0.5f;
            }
            else if (!state.SprintIntentActive)
            {
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
            }

            if (!hasMove) state.DodgeDriveSprintActive = false;
            state.WasSprinting = state.GaitEvolved && hasMove && state.SprintIntentActive;

            bool endStop = !hasMove && !hasLockTarget;
            if (endStop)
            {
                stopLoco.Start(rig, root, fromJump: true, sourceClipEnd: CharacterClipId.Roll);
            }
            else if (poseInertia.CaptureClipEnd(library, CharacterClipId.Roll))
            {
                if (state.GaitEvolved)
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Sprint, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Sprint, p);
                }
                else if (state.GaitLevel >= 0.5f || state.SprintIntentActive)
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Run, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Run, p);
                }
                else if (hasMove)
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Jog, p);
                }
                poseInertia.Play("roll-out", cfg.rollBlendOut);
            }

            DevLog.Action("Roll", "End", $"tier={state.GaitTier} stop={endStop} speed={state.SpeedMeter:F2}");
        }
    }
}
