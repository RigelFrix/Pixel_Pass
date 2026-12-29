using System;
using EtherealStar.Character;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Responsive 3-tier physical jump controller (loco/move-jump.js):
    /// - True vertical root physics (velY + gravity + 120ms coyote time)
    /// - Strips baked vertical Hips lift from jump clips (zero double-lift)
    /// - 3 stride-mirrored tiers (Idle / Walk / 50-50 Run or Big with identical arc mechanics)
    /// - Planted running coil anticipation, 2D air steering/braking, zero delayed jump buffering.
    /// </summary>
    public sealed class MoveJumpController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;

        private float airWispTimer;

        public MoveJumpController(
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

        private void GetVariantSpec(
            out bool isIdle,
            out bool isWalk,
            out int lastF,
            out int takeF,
            out int touchF,
            out float animScale,
            out float[] upTrack,
            out float authoredUpMax)
        {
            isIdle = state.JumpVariant == JumpVariant.Idle;
            isWalk = state.JumpVariant == JumpVariant.Walk;
            bool isBig = state.JumpVariant == JumpVariant.Big;

            lastF = Mathf.Max(1, isIdle ? library.jumpIdleLastFrame : (isWalk ? library.jumpWalkLastFrame : library.jumpLastFrame));
            takeF = isIdle ? cfg.jumpIdleTakeoffFrame : (isWalk ? cfg.jumpWalkTakeoffFrame : cfg.jumpTakeoffFrame);
            touchF = isIdle ? cfg.jumpIdleTouchdownFrame : (isWalk ? cfg.jumpWalkTouchdownFrame : cfg.jumpTouchdownFrame);
            animScale = isIdle ? cfg.jumpIdleAnimScale : (isWalk ? cfg.jumpWalkAnimScale : cfg.jumpAnimScale);
            upTrack = isIdle ? library.jumpIdleRootUp : (isWalk ? library.jumpWalkRootUp : (isBig ? library.jumpBigRootUp : library.jumpRootUp));
            authoredUpMax = isIdle ? library.jumpIdleAuthoredUpMax : (isWalk ? library.jumpWalkAuthoredUpMax : (isBig ? library.jumpBigAuthoredUpMax : library.jumpAuthoredUpMax));
        }

        public float StartNorm()
        {
            if (state.JumpVariant == JumpVariant.Idle || state.JumpVariant == JumpVariant.Walk) return 0f;
            return Mathf.Clamp(cfg.jumpStartFrame / (float)Mathf.Max(1, library.jumpLastFrame), 0f, 0.8f);
        }

        public float FrameToNorm(float frame)
        {
            GetVariantSpec(out _, out _, out int lastF, out _, out _, out _, out _, out _);
            float sn = StartNorm();
            float clipNorm = Mathf.Clamp01(frame / lastF);
            return Mathf.Clamp01((clipNorm - sn) / Mathf.Max(1e-4f, 1f - sn));
        }

        public float LandCancelNorm()
        {
            if (state.JumpVariant == JumpVariant.Idle)
            {
                return Mathf.Clamp(cfg.jumpIdleLandFrame / (float)Mathf.Max(1, library.jumpIdleLastFrame), 0.7f, 1f);
            }
            if (state.JumpVariant == JumpVariant.Walk)
            {
                return Mathf.Clamp(cfg.jumpWalkLandFrame / (float)Mathf.Max(1, library.jumpWalkLastFrame), 0.7f, 1f);
            }
            float sn = StartNorm();
            float ln = cfg.jumpLandFrame / (float)Mathf.Max(1, library.jumpLastFrame);
            return Mathf.Clamp((ln - sn) / Mathf.Max(1e-4f, 1f - sn), 0.7f, 1f);
        }

        public float ClipTime(float norm, float clipDur)
        {
            float sn = StartNorm();
            return (sn + Mathf.Clamp01(norm) * (1f - sn)) * clipDur;
        }

        public CharacterClipId ActiveClipId()
        {
            bool m = state.JumpMirror;
            switch (state.JumpVariant)
            {
                case JumpVariant.Idle:
                    return m && library.jumpIdleMirror != null ? CharacterClipId.JumpIdleMirror : CharacterClipId.JumpIdle;
                case JumpVariant.Walk:
                    return m && library.jumpWalkMirror != null ? CharacterClipId.JumpWalkMirror : CharacterClipId.JumpWalk;
                case JumpVariant.Big:
                    return m && library.jumpBigMirror != null ? CharacterClipId.JumpBigMirror : CharacterClipId.JumpBig;
                default:
                    return m && library.jumpMirror != null ? CharacterClipId.JumpMirror : CharacterClipId.Jump;
            }
        }

        /// <summary>
        /// Strips baked upward Hips lift right after PlayableGraph.Evaluate() because real root physics
        /// drives vertical displacement (zero double-lift or ledge snap).
        /// </summary>
        public void StripBakedLift(CharacterRigController rig, Transform root)
        {
            if (!state.Jumping || state.JumpLanded || rig == null || root == null) return;
            if (!rig.TryGetBone("Hips", out Transform hips) || hips == null) return;

            float jumpShare = Mathf.Max(0f, 1f - state.FallWeight);
            if (jumpShare <= 1e-4f) return;

            GetVariantSpec(out _, out _, out int lastF, out _, out int touchF, out _, out float[] upTrack, out _);
            float sn = StartNorm();
            float norm = state.JumpDur > 1e-4f ? Mathf.Clamp01(state.JumpTimer / state.JumpDur) : 1f;
            float clipNorm = sn + norm * (1f - sn);
            if (clipNorm * lastF >= touchF) return;

            float rawUp = Mathf.Max(0f, CharacterAnimationLibrary.SampleCurve(upTrack, clipNorm, 0f)) * jumpShare;
            if (rawUp <= 1e-5f) return;

            float stripWorld = rawUp * state.JumpScale;
            Vector3 worldPos = hips.position;
            worldPos.y = Mathf.Max(root.position.y + 0.20f * state.JumpScale, worldPos.y - stripWorld);
            hips.position = worldPos;
        }

        public string RejectReason(bool hasLockTarget, bool hasMoveInput = false)
        {
            if (!state.ActiveCapabilities.canJump) return "stance-disabled";
            if (library.GetClip(CharacterClipId.Jump) == null) return "no-clip";
            if (state.Jumping) return "busy-jump";
            if (state.Attacking) return "busy-attack";
            bool inCoyote = state.Falling && !state.Jumping && state.FallTimer <= cfg.coyoteSec;
            if ((state.Falling || state.Airborne) && !inCoyote) return "airborne";
            if (state.Rolling) return "busy-roll";
            if (state.Turning180 && !turnLoco.CanCancel()) return "busy-180";
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return "busy-hardland";
            if (hasLockTarget && hasMoveInput) return "lock-dir";
            if (state.Stopping && !(state.StopHoldSprint || state.StopTimer >= 0.08f)) return "busy-stop";
            return null;
        }

        public bool Request(CharacterRigController rig, Transform root, Vector3 liveInput, bool hasLockTarget)
        {
            bool hasMoveInput = new Vector2(liveInput.x, liveInput.z).sqrMagnitude > 0.04f;
            if (state.Jumping && state.JumpLanded)
            {
                float norm = state.JumpDur > 1e-4f ? Mathf.Clamp01(state.JumpTimer / state.JumpDur) : 1f;
                if (norm >= LandCancelNorm())
                {
                    if (hasLockTarget && hasMoveInput) return false;
                    FinishLanding(rig, root, liveInput, chaining: true, hasLockTarget: hasLockTarget);
                    return Start(rig, root, liveInput, hasLockTarget);
                }
            }

            string reason = RejectReason(hasLockTarget, hasMoveInput);
            if (reason == null) return Start(rig, root, liveInput, hasLockTarget);
            DevLog.Event("Jump", "Reject", $"reason={reason} speed={state.SpeedMeter:F2}");
            return false;
        }

        public bool Start(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget,
            JumpVariant? variantOverride = null)
        {
            bool hasMoveInput = new Vector2(liveInput.x, liveInput.z).sqrMagnitude > 0.04f;
            string reason = RejectReason(hasLockTarget, hasMoveInput);
            if (reason != null) return false;

            bool fromCoyote = state.Falling && !state.Jumping;
            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            bool hasInput = liveInput.sqrMagnitude > 0.0001f;
            float launchSpeed = hasInput ? state.SpeedMeter : 0f;
            bool isRunOrSprint = hasInput && (state.GaitLevel >= 0.5f || state.GaitEvolved) && launchSpeed >= cfg.RunGaitEnter;

            JumpVariant variant;
            if (variantOverride.HasValue)
            {
                variant = variantOverride.Value;
            }
            else if ((!hasInput || launchSpeed < 1.5f) && library.jumpIdle != null)
            {
                variant = JumpVariant.Idle;
            }
            else if (!isRunOrSprint && library.jumpWalk != null)
            {
                variant = JumpVariant.Walk;
            }
            else if (!isRunOrSprint && library.jumpIdle != null)
            {
                variant = JumpVariant.Idle;
            }
            else
            {
                variant = (library.jumpBig != null && UnityEngine.Random.value < 0.5f)
                    ? JumpVariant.Big
                    : JumpVariant.Run;
            }

            state.JumpVariant = variant;
            if (variant == JumpVariant.Idle)
            {
                state.JumpMirror = !state.JumpMirror;
            }
            else if (variant == JumpVariant.Walk)
            {
                state.JumpMirror = stopLoco.LiveLeadFoot(rig, root) != "L";
            }
            else
            {
                state.JumpMirror = stopLoco.LiveLeadFoot(rig, root) != "R";
            }
            state.FallMirror = state.JumpMirror;

            GetVariantSpec(out bool isIdleJump, out bool isWalkJump, out _, out int takeoffF, out int touchF, out float rate, out _, out float authoredUpMax);
            float clipDur = library.GetDuration(ActiveClipId(), 1.2667f);
            float sn = StartNorm();

            state.Jumping = true;
            state.JumpDur = (clipDur * (1f - sn)) / Mathf.Max(0.25f, rate);
            state.JumpTimer = 0f;
            state.JumpWeight = 1f;
            state.JumpLift = 0f;
            state.Falling = false;
            state.FallTimer = 0f;
            state.FallWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Airborne = false;
            state.VelY = 0f;
            state.JumpLaunchY = root.position.y;
            state.FallStartY = fromCoyote ? state.FallStartY : root.position.y;
            state.FallPeakY = Mathf.Max(state.FallStartY, root.position.y);

            float curFaceYaw = CharacterLocomotionState.WrapYawRad(root.eulerAngles.y * Mathf.Deg2Rad);
            Vector3 launchDir = state.AirVel.sqrMagnitude > 0.04f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;

            if (!hasInput)
            {
                launchSpeed = 0f;
                state.SpeedMeter = 0f;
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
            }

            state.YawRad = curFaceYaw;
            state.JumpDir = new Vector3(Mathf.Sin(curFaceYaw), 0f, Mathf.Cos(curFaceYaw)).normalized;
            if (!hasInput) state.AirVel = Vector3.zero;
            else if (launchSpeed < 1.2f) state.AirVel = liveInput.normalized * launchSpeed;
            else state.AirVel = launchDir * launchSpeed;

            state.JumpEntrySpeed = launchSpeed;
            state.JumpTouchSpeed = 0f;
            state.JumpAirBraked = false;
            state.JumpNoInputAirT = 0f;
            state.LandingTier = LandingTier.None;
            state.JumpFromGait = (state.GaitEvolved || state.GaitLevel >= 1.5f)
                ? 2
                : ((state.GaitLevel >= 0.5f || state.SprintIntentActive) ? 1 : ((launchSpeed > 0.4f || hasInput) ? 0 : -1));

            state.JumpScale = library.modelToWorldScale;
            float apexScale = cfg.jumpApexScale > 0.1f ? cfg.jumpApexScale : state.JumpScale;
            CharacterGravityPhysics.ComputeJumpArc(
                authoredUpMax,
                apexScale,
                cfg.jumpHeightScale,
                takeoffF,
                touchF,
                rate,
                out _,
                out state.JumpV0,
                out state.JumpGravity);

            if (fromCoyote)
            {
                state.JumpAirborne = true;
                state.Airborne = true;
                state.VelY = state.JumpV0;
                state.JumpLaunchY = root.position.y;
                state.FallPeakY = Mathf.Max(state.FallStartY, root.position.y);
                state.JumpTimer = FrameToNorm(takeoffF) * state.JumpDur;
            }

            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            airWispTimer = 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("jump-in", isWalkJump ? cfg.jumpWalkBlendIn : cfg.jumpBlendIn);

            DevLog.Action("Jump", "Start", $"variant={variant} mirror={state.JumpMirror} speed={launchSpeed:F2} coyote={fromCoyote}");
            return true;
        }

        public void FinishLanding(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool chaining,
            bool hasLockTarget)
        {
            bool hasMove = liveInput.sqrMagnitude > 0.0001f;
            CharacterClipId endedClip = ActiveClipId();
            bool isIdleJump = state.JumpVariant == JumpVariant.Idle;
            bool isWalkJump = state.JumpVariant == JumpVariant.Walk;
            bool isSoftJump = isIdleJump || isWalkJump;

            state.Jumping = false;
            state.JumpTimer = state.JumpDur;
            state.JumpWeight = 0f;
            state.JumpLift = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.FallWeight = 0f;
            state.Airborne = false;
            state.VelY = 0f;

            float effectiveLandSpeed = Mathf.Max(state.SpeedMeter, state.JumpTouchSpeed);
            state.JumpTouchSpeed = 0f;
            bool preserveRunGait = !state.JumpAirBraked && state.JumpFromGait >= 1;
            bool preserveStopMomentum = !isSoftJump && preserveRunGait &&
                                        state.JumpEntrySpeed >= cfg.stopThreshold &&
                                        effectiveLandSpeed >= cfg.runLandStopMinSpeed;
            bool landStop = !isSoftJump && !chaining && !hasMove &&
                            (effectiveLandSpeed >= cfg.stopThreshold || preserveStopMomentum) &&
                            !hasLockTarget;

            if (!hasLockTarget && hasMove && state.JumpFromGait >= 2 && state.SprintIntentActive && (preserveRunGait || effectiveLandSpeed >= cfg.stopThreshold))
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.28f;
                state.JumpLandGraceT = 0.28f;
                state.GaitLevel = 2f;
                state.GaitTier = LocomotionGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg.sprintEvolveTime;
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, effectiveLandSpeed, state.JumpEntrySpeed * 0.90f, cfg.runSpeed * 0.92f);
            }
            else if (hasMove && state.SprintIntentActive && (preserveRunGait || effectiveLandSpeed >= cfg.RunGaitEnter))
            {
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
                state.EvolvedGraceT = 0f;
                state.GaitLevel = hasLockTarget ? 1f : Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitSprint = false;
                state.GaitMix = 0.5f;
                state.JumpLandGraceT = 0.22f;
                float minRunSpeed = hasLockTarget ? cfg.lockJogSpeed * 1.15f : cfg.jogSpeed * 1.15f;
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, effectiveLandSpeed, minRunSpeed);
                if (hasLockTarget)
                {
                    state.SpeedMeter = Mathf.Min(state.SpeedMeter, cfg.lockRunSpeed);
                }
            }
            else if (!hasMove && !landStop)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
                state.Walk = 0f;
                state.SpeedMeter = 0f;
                state.AirVel = Vector3.zero;
            }
            else
            {
                if (!hasMove) state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                if (!hasMove) state.Walk = 0f;
            }

            if (!chaining) state.AirVel = Vector3.zero;
            state.WasSprinting = state.GaitEvolved && hasMove && state.SprintIntentActive;

            if (landStop)
            {
                state.SpeedMeter = preserveStopMomentum
                    ? Mathf.Max(effectiveLandSpeed, Mathf.Min(state.JumpEntrySpeed * 0.88f, cfg.runSpeed))
                    : effectiveLandSpeed;
                stopLoco.Start(rig, root, fromJump: true, sourceClipEnd: endedClip);
            }
            else if (!chaining)
            {
                poseInertia.CaptureLive(rig);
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

                float outBlend = (!hasMove && isSoftJump)
                    ? cfg.jumpIdleBlendOut
                    : (isWalkJump ? cfg.jumpWalkBlendOut : cfg.jumpBlendOut);
                poseInertia.Play("jump-out", outBlend);
            }

            DevLog.Action("Jump", "End", $"tier={state.GaitTier} stop={landStop} speed={state.SpeedMeter:F2}");
        }

        public delegate bool FloorProbeFunc(Vector3 pos, out float floorY);

        public bool Step(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            FloorProbeFunc sampleFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY)
        {
            if (!state.Jumping) return false;

            Vector3 before = root.position;
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;
            GetVariantSpec(out bool isIdleJump, out bool isWalkJump, out int lastF, out int takeF, out int touchF, out _, out _, out _);
            float sn = StartNorm();
            float airHoldTimer = FrameToNorm(Mathf.Max(takeF + 1f, touchF - 0.5f)) * state.JumpDur;
            float touchTimer = FrameToNorm(touchF) * state.JumpDur;
            bool isRunWindup = !isIdleJump && !isWalkJump;

            float windupMoveScale = 1f;
            float deltaY = 0f;

            if (!state.JumpAirborne && !state.JumpLanded)
            {
                float curNorm = Mathf.Clamp01(state.JumpTimer / Mathf.Max(1e-4f, state.JumpDur));
                float curCf = (sn + curNorm * (1f - sn)) * lastF;
                float coilDtScale = (isRunWindup && hasInput && curCf >= 2.0f && curCf <= 6.2f)
                    ? cfg.runWindupHoldScale
                    : 1f;
                if (isRunWindup)
                {
                    float down = SmoothRange(1.2f, 3.0f, curCf);
                    float up = SmoothRange(6.5f, takeF, curCf);
                    windupMoveScale = Mathf.Lerp(1f, cfg.runWindupMoveFactor, down * (1f - up));
                }

                state.JumpTimer += dt * coilDtScale;
                float n = Mathf.Clamp01(state.JumpTimer / Mathf.Max(1e-4f, state.JumpDur));
                float cf = (sn + n * (1f - sn)) * lastF;
                bool hasGroundHere = sampleFloor(root.position, out float groundHere);

                if (cf >= takeF || !hasGroundHere || root.position.y > groundHere + cfg.ledgeDropThreshold)
                {
                    state.JumpAirborne = true;
                    state.Airborne = true;
                    state.VelY = state.JumpV0;
                    state.JumpLaunchY = root.position.y;
                    airWispTimer = 0f;
                    if (isRunWindup && hasInput && !state.JumpAirBraked)
                    {
                        float maxLaunch = Mathf.Max(cfg.jogSpeed, state.JumpEntrySpeed) * cfg.runTakeoffBoost;
                        float curLaunch = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
                        if (curLaunch > 0.2f)
                        {
                            float targetLaunch = Mathf.Min(maxLaunch, curLaunch * cfg.runTakeoffBoost);
                            state.AirVel *= targetLaunch / curLaunch;
                        }
                    }

                    if (footDust != null && hasGroundHere && root.position.y <= groundHere + 0.25f)
                    {
                        float takeoffInt = isIdleJump ? 0.65f : (isWalkJump ? 0.80f : 1.05f);
                        footDust.SpawnBurst(root.position, DustBurstKind.Takeoff, state.JumpDir, takeoffInt);
                    }

                    deltaY = CharacterGravityPhysics.IntegrateVertical(state.VelY, state.JumpGravity, cfg.terminalVel, dt, out float nextVy);
                    state.VelY = nextVy;
                    state.FallPeakY = Mathf.Max(state.FallPeakY, root.position.y + deltaY);
                }
            }
            else if (state.JumpAirborne && !state.JumpLanded)
            {
                float g = (state.VelY < 0f && root.position.y < state.JumpLaunchY)
                    ? cfg.fallGravity
                    : state.JumpGravity;
                deltaY = CharacterGravityPhysics.IntegrateVertical(state.VelY, g, cfg.terminalVel, dt, out float nextVy);
                state.VelY = nextVy;
                state.FallPeakY = Mathf.Max(state.FallPeakY, root.position.y + deltaY);

                if (state.VelY < -10.5f && footDust != null)
                {
                    airWispTimer += dt;
                    if (airWispTimer >= 0.16f)
                    {
                        airWispTimer = 0f;
                        footDust.SpawnBurst(root.position, DustBurstKind.AirWisp, state.JumpDir, 0.7f);
                    }
                }

                if (state.JumpTimer < airHoldTimer)
                {
                    state.JumpTimer = Mathf.Min(airHoldTimer, state.JumpTimer + dt);
                    if (state.JumpTimer >= airHoldTimer - 1e-4f) state.JumpFalling = true;
                }
                else
                {
                    state.JumpFalling = true;
                }
            }
            else
            {
                state.JumpTimer += dt;
            }

            float norm = Mathf.Clamp01(state.JumpTimer / Mathf.Max(1e-4f, state.JumpDur));
            float clipFrame = (sn + norm * (1f - sn)) * lastF;

            UpdateHorizontalAirVel(dt, liveInput, hasInput, isIdleJump, isWalkJump);

            Vector3 motion = new Vector3(
                state.AirVel.x * dt * windupMoveScale,
                deltaY,
                state.AirVel.z * dt * windupMoveScale);
            CollisionFlags moveFlags = moveRoot(motion);

            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }

            bool hasCurFloor = sampleFloor(root.position, out float curFloor);
            if (!state.JumpAirborne && !state.JumpLanded)
            {
                if (!hasCurFloor || root.position.y > curFloor + cfg.ledgeDropThreshold)
                {
                    state.JumpAirborne = true;
                    state.Airborne = true;
                    state.VelY = state.JumpV0;
                    state.JumpLaunchY = root.position.y;
                    airWispTimer = 0f;
                    float liftDy = CharacterGravityPhysics.IntegrateVertical(state.VelY, state.JumpGravity, cfg.terminalVel, dt, out float nextVy);
                    moveRoot(new Vector3(0f, liftDy, 0f));
                    state.VelY = nextVy;
                    state.FallPeakY = Mathf.Max(state.FallPeakY, root.position.y);
                }
                else
                {
                    snapRootY(curFloor);
                }
            }
            else if (state.JumpAirborne && !state.JumpLanded)
            {
                bool touchedGround =
                    CharacterGravityPhysics.HasTouchedFloor(before.y, root.position.y, state.VelY, hasCurFloor, curFloor) ||
                    ((moveFlags & CollisionFlags.Below) != 0 && hasCurFloor && state.VelY <= 0f && root.position.y <= curFloor + 0.05f);
                if (touchedGround)
                {
                    bool wasFallLoop = state.JumpFalling || state.FallWeight > 0.08f;
                    float impactVy = Mathf.Abs(state.VelY);
                    float netDrop = Mathf.Max(0f, state.FallStartY - curFloor);
                    float fallDist = Mathf.Max(0f, state.FallPeakY - curFloor);
                    snapRootY(curFloor);

                    float touchSpd = Mathf.Max(state.SpeedMeter, new Vector2(state.AirVel.x, state.AirVel.z).magnitude);
                    if (landingLoco.TryStartImpact(
                        rig, root, cameraImpulse, footDust, impactVy, netDrop, fallDist,
                        state.JumpDir, touchSpd, state.JumpFromGait, state.FallMirror, liveInput))
                    {
                        return false;
                    }

                    state.LandingTier = LandingTier.Normal;
                    state.JumpTouchSpeed = touchSpd;
                    float cushionAmp = Mathf.Clamp(impactVy / 12.5f, 0.45f, 1.15f);
                    state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.78f * cushionAmp);
                    cameraImpulse?.AddVerticalImpact(0.042f * cushionAmp);
                    rig?.CloakPhysics?.AddCloakGust(0.22f * cushionAmp);

                    if (footDust != null)
                    {
                        float landInt = Mathf.Clamp(impactVy / 11f, 0.60f, 1.45f);
                        footDust.SpawnBurst(root.position, DustBurstKind.Land, state.JumpDir, landInt);
                    }

                    state.VelY = 0f;
                    state.JumpAirborne = false;
                    state.JumpFalling = false;
                    state.FallWeight = 0f;
                    state.Airborne = false;
                    state.JumpLanded = true;

                    if (wasFallLoop || clipFrame < touchF - 1.5f)
                    {
                        poseInertia.CaptureLive(rig);
                        poseInertia.Play("jump-out", wasFallLoop ? 0.09f : 0.065f);
                    }
                    state.JumpTimer = Mathf.Max(state.JumpTimer, touchTimer);
                }
            }
            else
            {
                if (!hasCurFloor || root.position.y > curFloor + cfg.ledgeDropThreshold)
                {
                    state.JumpAirborne = true;
                    state.JumpFalling = true;
                    state.Airborne = true;
                    state.JumpLanded = false;
                    state.VelY = 0f;
                    state.JumpLaunchY = root.position.y;
                    state.FallStartY = root.position.y;
                    state.FallPeakY = root.position.y;
                    state.JumpTimer = airHoldTimer;
                }
                else
                {
                    snapRootY(curFloor);
                }
            }

            float finalNorm = Mathf.Clamp01(state.JumpTimer / Mathf.Max(1e-4f, state.JumpDur));
            state.JumpLift = hasCurFloor ? Mathf.Max(0f, root.position.y - curFloor) : Mathf.Max(0f, root.position.y - state.JumpLaunchY);

            if (dt > 1e-5f)
            {
                float horizMoved = Vector2.Distance(new Vector2(before.x, before.z), new Vector2(root.position.x, root.position.z));
                float rawHorizSpd = horizMoved / dt;
                float coilKeepSpd = (!state.JumpAirborne && !state.JumpLanded && isRunWindup && hasInput)
                    ? new Vector2(state.AirVel.x, state.AirVel.z).magnitude
                    : 0f;
                state.SpeedMeter = Mathf.Max(rawHorizSpd, coilKeepSpd);
                if (windupMoveScale > 0.5f && state.AirVel.sqrMagnitude > 0.04f && horizMoved < 0.001f)
                {
                    state.AirVel *= 0.5f;
                }
            }

            state.MoveDir = state.AirVel.sqrMagnitude > 0.0225f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : state.JumpDir;
            state.Sprint = Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);
            state.Walk = hasInput ? 1f : (state.SpeedMeter > 1.2f ? Mathf.Clamp01(state.SpeedMeter / cfg.jogSpeed) : 0f);
            state.Pace = hasInput ? 1f : Mathf.Clamp01(state.SpeedMeter / cfg.jogSpeed);
            state.JumpWeight = 1f;

            if (state.JumpLanded && !hasInput)
            {
                float stopTriggerNorm = FrameToNorm(Mathf.Min(lastF, touchF + (isWalkJump ? 1.5f : 2.0f)));
                if (finalNorm >= stopTriggerNorm)
                {
                    FinishLanding(rig, root, liveInput, chaining: false, hasLockTarget: hasLockTarget);
                    return false;
                }
            }

            if (state.JumpLanded && hasInput && !isIdleJump && !isWalkJump)
            {
                float runExitNorm = FrameToNorm(Mathf.Min(lastF, cfg.runLandExitFrame));
                if (finalNorm >= runExitNorm)
                {
                    FinishLanding(rig, root, liveInput, chaining: false, hasLockTarget: hasLockTarget);
                    return false;
                }
            }

            if (!state.JumpLanded || finalNorm < 1f) return true;

            FinishLanding(rig, root, liveInput, chaining: false, hasLockTarget: hasLockTarget);
            return false;
        }

        private void UpdateHorizontalAirVel(float dt, Vector3 liveInput, bool hasInput, bool isIdleJump, bool isWalkJump)
        {
            if (!state.JumpAirborne && !state.JumpLanded)
            {
                if (hasInput)
                {
                    float cap = (isIdleJump && state.JumpEntrySpeed < 0.5f)
                        ? 1.2f
                        : Mathf.Max(state.JumpEntrySpeed, isIdleJump ? cfg.idleAirSpeed : cfg.jogSpeed);
                    StepTowardAirVel(liveInput.x * cap, liveInput.z * cap, 10f * dt);
                    SteerJumpYaw(liveInput, isIdleJump ? 9.5f : (isWalkJump ? 8f : 5.5f), dt);
                }
                else
                {
                    state.AirVel *= Mathf.Exp(-4f * dt);
                }
            }
            else if (state.JumpAirborne && !state.JumpLanded)
            {
                if (hasInput)
                {
                    state.JumpNoInputAirT = 0f;
                    float curSpd = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
                    float dot = curSpd > 0.2f ? ((state.AirVel.x * liveInput.x + state.AirVel.z * liveInput.z) / curSpd) : 1f;
                    if (curSpd > 1.0f && dot < -0.25f) state.JumpAirBraked = true;

                    float maxAirSpd = isIdleJump ? cfg.idleAirSpeed : Mathf.Max(cfg.jogSpeed, state.JumpEntrySpeed);
                    bool maintainFast = !isIdleJump && !isWalkJump && dot >= 0f && state.SprintIntentActive && !state.JumpAirBraked;
                    float alignedTarget = (isIdleJump || maintainFast)
                        ? maxAirSpd
                        : Mathf.Min(maxAirSpd, Mathf.Max(cfg.jogSpeed, curSpd));
                    // Limit lateral/reverse target speed so midair direction changes feel weighted instead of whipping 180 deg at full speed
                    float sideOrBackCap = Mathf.Lerp(
                        cfg.idleAirSpeed,
                        Mathf.Min(maxAirSpd, cfg.jogSpeed * 0.85f),
                        Mathf.Clamp01(dot + 1f));
                    float targetSpd = (isIdleJump || dot >= 0.1f) ? alignedTarget : sideOrBackCap;
                    float baseAccel = (isIdleJump || isWalkJump) ? cfg.airAccel : cfg.runAirAccel;
                    float accel = (curSpd > 0.3f && dot < 0.1f) ? cfg.airBrakeAccel : baseAccel;

                    StepTowardAirVel(liveInput.x * targetSpd, liveInput.z * targetSpd, accel * dt);
                    SteerJumpYaw(liveInput, isIdleJump ? cfg.idleAirSteerRate : (isWalkJump ? cfg.walkAirSteerRate : cfg.airSteerRate), dt);
                }
                else
                {
                    state.JumpNoInputAirT += dt;
                    state.AirVel *= Mathf.Exp(-cfg.airReleaseDrag * dt);
                    if (state.AirVel.sqrMagnitude < 0.0025f) state.AirVel = Vector3.zero;
                    if (state.JumpNoInputAirT >= cfg.airBrakeCommitSec &&
                        new Vector2(state.AirVel.x, state.AirVel.z).magnitude < cfg.airBrakeCancelSpeed)
                    {
                        state.JumpAirBraked = true;
                    }
                }
            }
            else
            {
                if (hasInput)
                {
                    float groundTgt = Mathf.Max(cfg.jogSpeed, state.JumpEntrySpeed);
                    StepTowardAirVel(liveInput.x * groundTgt, liveInput.z * groundTgt, 14f * dt);
                    SteerJumpYaw(liveInput, (isIdleJump || isWalkJump) ? 10.5f : 8.5f, dt);
                }
                else
                {
                    state.AirVel *= Mathf.Exp(-cfg.landGroundBrake * dt);
                    if (state.AirVel.sqrMagnitude < 0.0025f) state.AirVel = Vector3.zero;
                }
            }
        }

        private void StepTowardAirVel(float tx, float tz, float maxDelta)
        {
            float dx = tx - state.AirVel.x;
            float dz = tz - state.AirVel.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist <= maxDelta || dist < 1e-6f)
            {
                state.AirVel.x = tx;
                state.AirVel.z = tz;
            }
            else
            {
                float k = maxDelta / dist;
                state.AirVel.x += dx * k;
                state.AirVel.z += dz * k;
            }
        }

        private void SteerJumpYaw(Vector3 liveInput, float rate, float dt)
        {
            float intentYaw = Mathf.Atan2(liveInput.x, liveInput.z);
            float curYaw = CharacterLocomotionState.WrapYawRad(state.YawRad);
            float diff = CharacterLocomotionState.WrapYawRad(intentYaw - curYaw);
            if (Mathf.Abs(Mathf.Abs(diff) - Mathf.PI) < 1e-3f)
            {
                diff = (state.JumpMirror ? -1f : 1f) * Mathf.PI;
            }

            float nextYaw = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(diff, -rate * dt, rate * dt));
            state.YawRad = nextYaw;
            state.JumpDir = new Vector3(Mathf.Sin(nextYaw), 0f, Mathf.Cos(nextYaw)).normalized;
        }

        private static float SmoothRange(float a, float b, float x)
        {
            float u = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return u * u * (3f - 2f * u);
        }
    }
}
