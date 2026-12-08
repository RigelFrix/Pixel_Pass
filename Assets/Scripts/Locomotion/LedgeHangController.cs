using System;
using System.Collections.Generic;
using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Independent ledge-hanging controller owning the ledge-hang lifecycle:
    /// - Valid ledge-grab attachment and grab-to-hang settle (<see cref="NikoLedgeHangStage.Grab"/>)
    /// - Stable hanging idle and horizontal left/right shimmy (<see cref="NikoLedgeHangStage.Hang"/>)
    /// - Intentional 180-degree Ledge Push-Off Jump (<see cref="NikoLedgeHangStage.PushOff"/>) when pressing
    ///   Jump together with camera-relative input pointing away from the wall, synchronizing authored
    ///   animation, 180-degree yaw rotation, parabolic launch, and seamless airborne handoff
    /// - Pulling up onto the ledge deck (<see cref="NikoLedgeHangStage.PullUp"/>) via toward-wall
    ///   input or neutral/toward Jump, exiting gradually through Jog -&gt; Run -&gt; Evolved
    /// - Explicit drop-off (R / X) into falling or grounded locomotion.
    ///
    /// Architectural boundary:
    /// - Completely independent of vertical wall climbing (<see cref="ClimbTraversalController"/>)
    ///   and low-obstacle vaulting (<see cref="LedgeVaultController"/>).
    /// - Outward directional input + Jump triggers Push-Off (never pull-up or climbing); neutral or
    ///   toward-wall Jump triggers Pull-Up when <see cref="NikoLocoConfig.enableLedgePullUp"/> is on.
    /// - Short walls (&lt; lipOffsetY + 0.02m) are rejected so overhead hang never clamps hands above the floor.
    /// </summary>
    public sealed class LedgeHangController
    {
        private const float PullUpEntryBlend = 0.18f;
        private const float PushOffReleaseNorm = 0.14f;

        private readonly NikoLocoState state;
        private readonly NikoLocoConfig config;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;
        private readonly ClimbSurfaceProbe probe;
        private readonly MoveLandingController landingLoco;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        private Vector3 grabTargetPos;
        private Vector3 pullUpEntryOffset;
        private Vector3 pushOffOriginWallIn;
        private Vector3 pushOffOriginLipPos;
        private float grabStartYaw;
        private bool hadContinuousFwd;
        private bool pushOffLaunched;

        public LedgeHangController(
            NikoLocoState locoState,
            NikoLocoConfig locoConfig,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            ClimbSurfaceProbe surfaceProbe,
            NikoStrideClock clock = null,
            MoveLandingController landingController = null)
        {
            state = locoState;
            config = locoConfig;
            library = animLibrary;
            poseInertia = inertia;
            probe = surfaceProbe;
            strideClock = clock;
            landingLoco = landingController;
        }

        private float LipOut => library != null && library.climbLipOffsetOut > 0.05f ? library.climbLipOffsetOut : 0.3644f;
        private float LipY => library != null && library.climbLipOffsetY > 0.2f ? library.climbLipOffsetY : 1.7335f;
        private float SideStrideMeters => library != null && library.climbSideStrideMeters > 0.1f ? library.climbSideStrideMeters : 0.541f;
        private float GrabContactTime => library != null && library.climbGrabContactTime > 0.02f ? library.climbGrabContactTime : (7f / 30f);

        private float ClipDuration(NikoClipId id, float fallback)
        {
            return library != null ? library.GetDuration(id, fallback) : fallback;
        }

        private float GrabAlignDuration()
        {
            float dur = Mathf.Max(0.04f, state.LedgeHangDur);
            return Mathf.Min(GrabContactTime / Mathf.Max(0.25f, config.climbGrabAnimScale), dur);
        }

        private bool IsGrabCatchComplete()
        {
            return state.LedgeHangTimer >= GrabAlignDuration() - 1e-4f;
        }

        public float PullUpClipTime(float norm, float clipDur)
        {
            float startT = Mathf.Clamp(state.LedgePullUpStartTime, 0f, Mathf.Max(0f, clipDur - 0.02f));
            return Mathf.Lerp(startT, clipDur, Mathf.Clamp01(norm));
        }

        public float SamplePushOffYaw(float norm)
        {
            float fallback = SmoothStep01(norm);
            return NikoAnimationLibrary.SampleCurve(library != null ? library.ledgePushOffYawCurve : null, norm, fallback);
        }

        public NikoClipId ActivePushOffClipId()
        {
            if (state.LedgePushOffMirror && library != null && library.ledgePushOffMirror != null)
            {
                return NikoClipId.LedgePushOffMirror;
            }
            if (library != null && library.ledgePushOff != null)
            {
                return NikoClipId.LedgePushOff;
            }
            return state.LedgePushOffMirror ? NikoClipId.JumpWalkMirror : NikoClipId.JumpWalk;
        }

        public void TickCooldown(float dt)
        {
            if (state.LedgeHangCooldownT > 0f)
            {
                state.LedgeHangCooldownT = Mathf.Max(0f, state.LedgeHangCooldownT - dt);
            }
        }

        /// <summary>
        /// Probes ahead along <paramref name="approachDir"/> for a valid hangable ledge and
        /// initiates a grab-to-hang catch when height, reach, apex-clearance, and overhead
        /// hang-fit invariants are all satisfied.
        /// </summary>
        public bool TryAttach(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            Vector3 approachDir,
            bool fromJump,
            bool fromFall,
            bool fromGround)
        {
            if (!config.enableLedgeHang || state.IsInTraversal || state.LedgeHangCooldownT > 0f || probe == null || rootTransform == null)
            {
                return false;
            }

            if (state.Rolling || state.Turning180 || state.HardLanding || state.MediumLanding)
            {
                return false;
            }

            Vector3 dir = new Vector3(approachDir.x, 0f, approachDir.z);
            if (dir.sqrMagnitude < 0.04f) return false;
            if (fromJump && (!state.JumpAirborne || state.JumpLanded)) return false;
            dir.Normalize();

            Vector3 pos = rootTransform.position;
            if (!probe.ProbeLedge(pos, dir, out ClimbLedgeHit hit, maxDist: 1.45f, minStepH: config.climbMantleMinDy))
            {
                return false;
            }

            float towardDot = Vector3.Dot(dir, hit.WallIn);
            if (towardDot < (fromGround ? 0.72f : 0.35f))
            {
                return false;
            }

            float dy = hit.Dy;
            float obsHeight = hit.TopY - hit.BaseY;

            // Standing invariant: overhead hang requires full hanging clearance below the lip.
            if (obsHeight < LipY + 0.02f)
            {
                return false;
            }

            float maxDy = fromGround ? 1.85f : config.climbMantleMaxDy;
            if (dy <= config.climbVaultMaxDy || dy > maxDy)
            {
                return false;
            }

            if (fromJump && ClimbSurfaceProbe.WouldJumpApexClearTop(pos.y, state.VelY, config.fallGravity, hit.TopY))
            {
                return false;
            }

            if ((fromJump || fromFall) && !ClimbSurfaceProbe.IsWithinAirborneReach(pos, hit, maxReach: 1.24f))
            {
                return false;
            }

            return StartGrab(rig, rootTransform, dustVfx, hit);
        }

        public bool StartGrab(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            in ClimbLedgeHit hit)
        {
            float lipY = LipY;
            if (hit.TopY - hit.BaseY < lipY + 0.02f)
            {
                return false;
            }

            bool wasAirborne = state.Jumping || state.Falling || state.Airborne || state.IsLedgePushingOff;
            float entryYaw = NikoLocoState.WrapYawRad(state.YawRad);
            poseInertia?.CaptureLive(rig);
            ClearConflictingStates(hit);
            ApplyHitToState(hit);
            grabStartYaw = wasAirborne ? entryYaw : hit.WallYaw;
            state.YawRad = grabStartYaw;

            float dy = Mathf.Max(0.25f, hit.TopY - rootTransform.position.y);
            float animScale = Mathf.Max(0.25f, config.climbGrabAnimScale);
            float hangY = Mathf.Max(hit.BaseY + 0.02f, hit.TopY - lipY);

            grabTargetPos = new Vector3(
                hit.LipX + hit.WallOut.x * LipOut,
                hangY,
                hit.LipZ + hit.WallOut.z * LipOut);

            state.LedgeHanging = true;
            state.LedgeHangStage = NikoLedgeHangStage.Grab;
            state.LedgeHangMotion = NikoClipId.ClimbGrab;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = ClipDuration(NikoClipId.ClimbGrab, 0.5667f) / animScale;
            state.LedgeHangWeight = 1f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangIdleTime = 0f;
            state.LedgeHangShimmyPhase = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgePullUpStartTime = 0f;
            state.LedgeStartPos = rootTransform.position;
            state.ClimbLookWeight = 0f;
            hadContinuousFwd = true;
            pushOffLaunched = false;

            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", 0.21f);
            SpawnLedgeDust(dustVfx, new Vector3(hit.LipX, hit.TopY, hit.LipZ), hit.WallOut, wasAirborne ? 0.62f : 0.42f);
            DevLog.Action("LedgeHang", "Grab", $"dy={dy:F2} topY={hit.TopY:F2} baseY={hit.BaseY:F2} obsH={hit.Height:F2}");
            return true;
        }

        /// <summary>
        /// Evaluates Jump while hanging using actual ledge orientation and camera-relative input:
        /// - Outward directional input (Dot(input, WallOut) &gt;= ledgePushOffOutDot) + Jump: triggers
        ///   the synchronized 180-degree Ledge Push-Off Jump.
        /// - Neutral or toward-wall Jump when <see cref="NikoLocoConfig.enableLedgePullUp"/> is on:
        ///   triggers Pull-Up onto the ledge deck (exiting gradually into Jog -&gt; Run -&gt; Evolved).
        /// - Already pushing off or pulling up: ignored cleanly (prevents repeat triggers).
        /// </summary>
        public bool OnJumpPressed(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            Vector3 cameraRelativeInput)
        {
            if (!state.LedgeHanging || rootTransform == null) return false;

            if (state.LedgeHangStage == NikoLedgeHangStage.PushOff || state.LedgeHangStage == NikoLedgeHangStage.PullUp)
            {
                return true;
            }

            if (state.LedgeHangStage == NikoLedgeHangStage.Grab && !IsGrabCatchComplete())
            {
                return false;
            }

            Vector3 wallOut = state.LedgeWallOut.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallOut.x, 0f, state.LedgeWallOut.z).normalized
                : -WallForwardFallback();

            Vector3 flatIn = new Vector3(cameraRelativeInput.x, 0f, cameraRelativeInput.z);
            bool hasInput = flatIn.sqrMagnitude >= 0.04f;
            if (hasInput)
            {
                flatIn.Normalize();
                float awayDot = Vector3.Dot(flatIn, wallOut);
                if (awayDot >= config.ledgePushOffOutDot)
                {
                    return StartPushOff(rig, rootTransform, dustVfx, flatIn, wallOut);
                }

                // Avoid ambiguous deadzone between sideways and outward-away push-off
                float towardDot = Vector3.Dot(flatIn, state.LedgeWallIn);
                if (towardDot < -0.15f)
                {
                    return false;
                }
            }

            if (config.enableLedgePullUp)
            {
                return StartPullUp(rig, rootTransform);
            }

            return false;
        }

        /// <summary>
        /// Steps active Grab settle, Hang idle + lateral shimmy, PushOff 180-degree jump, and
        /// optional config-gated PullUp.
        /// </summary>
        public bool Step(
            NikoRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            MoveJumpController.FloorProbeFunc probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<Vector3> setRootPos,
            Action<float> snapRootY)
        {
            if (!state.LedgeHanging || rootTransform == null)
            {
                return false;
            }

            Vector3 dir = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = dir.sqrMagnitude > 0.0001f;
            if (hasInput) dir.Normalize();

            // 1. Grab-to-Hang settle transition
            if (state.LedgeHangStage == NikoLedgeHangStage.Grab)
            {
                state.LedgeHangTimer += dt;
                float dur = Mathf.Max(0.04f, state.LedgeHangDur);
                float norm = Mathf.Clamp01(state.LedgeHangTimer / dur);
                float alignDur = GrabAlignDuration();
                float alignNorm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.03f, alignDur));
                float alignEase = alignNorm * alignNorm * (3f - 2f * alignNorm);

                float towardDot = hasInput ? Vector3.Dot(dir, state.LedgeWallIn) : 0f;
                if (!hasInput || towardDot <= 0.35f)
                {
                    hadContinuousFwd = false;
                }

                float sag = alignNorm < 1f ? -0.015f * Mathf.Sin(alignEase * Mathf.PI) : 0f;
                Vector3 pos = Vector3.Lerp(state.LedgeStartPos, grabTargetPos, alignEase);
                pos.y += sag;
                setRootPos?.Invoke(pos);

                state.ClimbLookWeight = 0f;
                float yawDelta = NikoLocoState.WrapYawRad(state.LedgeWallYaw - grabStartYaw);
                state.YawRad = NikoLocoState.WrapYawRad(grabStartYaw + yawDelta * alignEase);
                state.MoveDir = state.LedgeWallIn;
                state.LedgeHangWeight = 1f;
                state.SpeedMeter = 0f;

                if (config.enableLedgePullUp && IsGrabCatchComplete() && !hadContinuousFwd && hasInput && towardDot > 0.35f)
                {
                    return StartPullUp(rig, rootTransform);
                }

                if (norm >= 1f)
                {
                    state.LedgeHangStage = NikoLedgeHangStage.Hang;
                    state.LedgeHangMotion = NikoClipId.ClimbHang;
                    state.LedgeHangTimer = 0f;
                    state.LedgeHangT = 0f;
                    state.LedgeHangHoldFwdT = 0f;
                    state.LedgeHangIdleTime = 0f;
                    state.LedgeHangShimmyBlend = 0f;
                    DevLog.Event("LedgeHang", "Settled", $"topY={state.LedgeTopY:F2}");
                }
                return true;
            }

            // 2. 180-Degree Ledge Push-Off Jump (synchronized pose, 180-deg yaw curve, ballistic launch & handoff)
            if (state.LedgeHangStage == NikoLedgeHangStage.PushOff)
            {
                return StepPushOff(rig, rootTransform, cameraImpulse, dustVfx, dt, dir, hasInput, probeFloor, moveRoot, snapRootY);
            }

            // 3. Optional config-gated PullUp onto the ledge deck
            if (state.LedgeHangStage == NikoLedgeHangStage.PullUp)
            {
                return StepPullUp(rig, dt, dir, hasInput, setRootPos);
            }

            // 4. Stable Hanging Idle & Lateral Left/Right Shimmy
            state.LedgeHangT += dt;
            state.LedgeHangIdleTime += dt;
            Vector3 right = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);

            float hangTowardDot = 0f;
            float sideIn = 0f;
            if (hasInput)
            {
                hangTowardDot = Vector3.Dot(dir, state.LedgeWallIn);
                sideIn = Vector3.Dot(dir, right);
            }
            else
            {
                hadContinuousFwd = false;
            }

            if (config.enableLedgePullUp && hasInput && hangTowardDot > 0.35f)
            {
                state.LedgeHangHoldFwdT += dt;
                if (!hadContinuousFwd ||
                    (state.LedgeHangT >= config.climbHangSettleSec && state.LedgeHangHoldFwdT >= config.climbHangAutoClimbHoldSec))
                {
                    return StartPullUp(rig, rootTransform);
                }
            }
            else
            {
                state.LedgeHangHoldFwdT = 0f;
                if (hasInput && Mathf.Abs(sideIn) > 0.35f) hadContinuousFwd = false;
            }

            float lipY = LipY;
            float lipOut = LipOut;
            float movedDist = 0f;

            // Keep horizontal shimmy responsive when pressing sideways along the ledge
            if (hasInput && Mathf.Abs(sideIn) > 0.28f && (!config.enableLedgePullUp || hangTowardDot <= 0.35f) && probe != null)
            {
                float dSide = sideIn * config.climbShimmySpeed * dt;
                Vector3 prevPos = rootTransform.position;
                float candX = prevPos.x + right.x * dSide;
                float candZ = prevPos.z + right.z * dSide;
                Vector3 probeStart = new Vector3(
                    candX - state.LedgeWallIn.x * 0.32f,
                    state.LedgeBaseY + 0.10f,
                    candZ - state.LedgeWallIn.z * 0.32f);

                if (probe.ProbeLedge(probeStart, state.LedgeWallIn, out ClimbLedgeHit refreshed, maxDist: 1.50f, minStepH: 0.45f) &&
                    Mathf.Abs(refreshed.TopY - state.LedgeTopY) <= 0.35f &&
                    refreshed.TopY - refreshed.BaseY >= lipY + 0.02f)
                {
                    float hangY = Mathf.Max(refreshed.BaseY + 0.02f, refreshed.TopY - lipY);
                    ApplyHitToState(refreshed);
                    Vector3 nextPos = new Vector3(
                        refreshed.LipX + refreshed.WallOut.x * lipOut,
                        hangY,
                        refreshed.LipZ + refreshed.WallOut.z * lipOut);
                    setRootPos?.Invoke(nextPos);
                    movedDist = Vector2.Distance(new Vector2(prevPos.x, prevPos.z), new Vector2(nextPos.x, nextPos.z));
                }
            }

            bool shimmying = movedDist > 0.001f;
            state.LedgeHangShimmyBlend = NikoLocoState.Damp(state.LedgeHangShimmyBlend, shimmying ? 1f : 0f, 12f, dt);

            if (shimmying)
            {
                SelectMotion(sideIn < 0f ? NikoClipId.ClimbShimmyLeft : NikoClipId.ClimbShimmyRight, rig);
                AdvanceShimmyPhase(movedDist, SideStrideMeters);
            }
            else if (state.LedgeHangMotion == NikoClipId.ClimbShimmyLeft || state.LedgeHangMotion == NikoClipId.ClimbShimmyRight)
            {
                SelectMotion(NikoClipId.ClimbHang, rig);
                state.LedgeHangIdleTime = 0f;
            }

            state.YawRad = state.LedgeWallYaw;
            state.MoveDir = state.LedgeWallIn;
            state.SpeedMeter = movedDist / Mathf.Max(1e-4f, dt);
            state.LedgeHangWeight = 1f;
            return true;
        }

        /// <summary>
        /// Releases the ledge cleanly into free-fall or grounded locomotion (explicit drop-off action).
        /// Ignored once a Push-Off Jump is already airborne.
        /// </summary>
        public void DropOff(
            NikoRigController rig,
            Transform rootTransform,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.LedgeHanging || rootTransform == null) return;
            if (state.LedgeHangStage == NikoLedgeHangStage.PushOff) return;

            poseInertia?.CaptureLive(rig);

            Vector3 pos = rootTransform.position + state.LedgeWallOut * 0.24f;
            setRootPos?.Invoke(pos);

            state.LedgeHanging = false;
            state.LedgeHangStage = NikoLedgeHangStage.None;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgeHangCooldownT = 0.40f;
            state.ClimbLookWeight = 0f;
            state.AirVel = Vector3.zero;
            ResetGaitToJog(0f);

            float floor = sampleFloor != null ? sampleFloor(pos) : state.LedgeBaseY;
            if (pos.y <= floor + config.ledgeDropThreshold)
            {
                pos.y = floor;
                setRootPos?.Invoke(pos);
                state.Falling = false;
                state.Airborne = false;
                state.VelY = 0f;
            }
            else
            {
                state.Falling = true;
                state.Airborne = true;
                state.VelY = -1.0f;
                state.FallTimer = 0f;
                state.FallTime = 0f;
                state.FallStartY = pos.y;
                state.FallPeakY = pos.y;
                state.FallEntrySpeed = 0f;
                state.FallFromGait = 0;
            }

            poseInertia?.Play("climb-out", 0.12f);
            DevLog.Action("LedgeHang", "DropOff", $"y={pos.y:F2} floor={floor:F2} falling={state.Falling}");
        }

        /// <summary>
        /// Drives the active ledge-hang or push-off clip on Niko's single-clock <see cref="NikoAnimationDriver"/>.
        /// </summary>
        public void ApplyAnimation(NikoAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;

            if (state.LedgeHangStage == NikoLedgeHangStage.Grab)
            {
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(NikoClipId.ClimbGrab, 0.5667f);
                animDriver.SetClip(NikoClipId.ClimbGrab, weight, norm * dur, loop: false);
                return;
            }

            if (state.LedgeHangStage == NikoLedgeHangStage.PushOff)
            {
                NikoClipId pushClip = ActivePushOffClipId();
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(pushClip, 0.7333f);
                animDriver.SetClip(pushClip, weight, norm * dur, loop: false);
                return;
            }

            if (state.LedgeHangStage == NikoLedgeHangStage.PullUp)
            {
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(NikoClipId.ClimbUp, 1.541f);
                animDriver.SetClip(NikoClipId.ClimbUp, weight, PullUpClipTime(norm, dur), loop: false);
                return;
            }

            bool isShimmy = state.LedgeHangMotion == NikoClipId.ClimbShimmyLeft ||
                            state.LedgeHangMotion == NikoClipId.ClimbShimmyRight;
            NikoClipId motion = isShimmy && animDriver.HasClip(state.LedgeHangMotion)
                ? state.LedgeHangMotion
                : NikoClipId.ClimbHang;

            float clipDur = animDriver.GetClipDuration(motion, 0.8f);
            if (motion == NikoClipId.ClimbHang)
            {
                animDriver.SetClip(motion, weight, state.LedgeHangIdleTime % clipDur, loop: true);
            }
            else
            {
                animDriver.SetClip(motion, weight, state.LedgeHangShimmyPhase * clipDur, loop: true);
            }
        }

        private bool StartPushOff(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            Vector3 outwardInput,
            Vector3 wallOut)
        {
            poseInertia?.CaptureLive(rig);

            // Compute camera-relative outward launch direction clamped within +/-35 deg of WallOut
            // so Niko always clears the wall cleanly while respecting diagonal player intent.
            Vector3 wallRight = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);
            float sideComponent = Vector3.Dot(outwardInput, wallRight);
            float clampedSide = Mathf.Clamp(sideComponent, -0.57f, 0.57f);
            Vector3 pushDir = (wallOut + wallRight * clampedSide);
            pushDir.y = 0f;
            pushDir = pushDir.sqrMagnitude > 1e-4f ? pushDir.normalized : wallOut;

            bool hasMirror = library != null && library.ledgePushOffMirror != null;
            bool mirror = hasMirror && sideComponent < -0.15f;

            // Three.js / glTF RH yawDeltaDeg (-180 = right turn) flips sign to Unity LH (+PI = right turn).
            float baseDeg = library != null && Mathf.Abs(library.ledgePushOffYawDeltaDeg) > 1f
                ? library.ledgePushOffYawDeltaDeg
                : -180f;
            float baseSign = -Mathf.Sign(baseDeg);
            float wantSign = mirror ? -baseSign : baseSign;

            float startYaw = NikoLocoState.WrapYawRad(state.LedgeWallYaw);
            float targetYaw = Mathf.Atan2(pushDir.x, pushDir.z);
            float yawDelta = NikoLocoState.WrapYawRad(targetYaw - startYaw);
            if (Mathf.Abs(Mathf.Abs(yawDelta) - Mathf.PI) < 0.05f)
            {
                yawDelta = wantSign * Mathf.PI;
            }
            else if (wantSign > 0f && yawDelta < 0f)
            {
                yawDelta += 2f * Mathf.PI;
            }
            else if (wantSign < 0f && yawDelta > 0f)
            {
                yawDelta -= 2f * Mathf.PI;
            }

            pushOffOriginWallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : WallForwardFallback();
            pushOffOriginLipPos = state.LedgeLipPos;

            state.LedgePushOffMirror = mirror;
            NikoClipId pushClip = ActivePushOffClipId();
            float clipDur = ClipDuration(pushClip, 0.7333f);

            state.LedgeHanging = true;
            state.LedgeHangStage = NikoLedgeHangStage.PushOff;
            state.LedgeHangMotion = pushClip;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = clipDur;
            state.LedgeHangWeight = 1f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgePushOffStartYawRad = startYaw;
            state.LedgePushOffYawDeltaRad = yawDelta;
            state.LedgePushOffDir = pushDir;
            state.ClimbLookWeight = 0f;
            state.YawRad = startYaw;
            state.MoveDir = pushDir;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.FallStartY = rootTransform.position.y;
            state.FallPeakY = rootTransform.position.y;
            pushOffLaunched = false;

            poseInertia?.Play("climb-in", 0.07f);
            SpawnLedgeDust(dustVfx, new Vector3(state.LedgeLipPos.x, state.LedgeTopY, state.LedgeLipPos.z), wallOut, 0.75f);
            DevLog.Action("LedgeHang", "PushOffStart",
                $"mirror={mirror} yawDelta={yawDelta * Mathf.Rad2Deg:F1} outDir=({pushDir.x:F2},{pushDir.z:F2}) dur={clipDur:F3}");
            return true;
        }

        private bool StepPushOff(
            NikoRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float dt,
            Vector3 dir,
            bool hasInput,
            MoveJumpController.FloorProbeFunc probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY)
        {
            Vector3 beforePos = rootTransform.position;
            float dur = Mathf.Max(0.15f, state.LedgeHangDur);
            state.LedgeHangTimer += dt;
            float norm = Mathf.Clamp01(state.LedgeHangTimer / dur);

            // 1. Synchronize root yaw 1:1 with the clip's authored 180-degree yawCurve
            float yawFrac = SamplePushOffYaw(norm);
            state.YawRad = NikoLocoState.WrapYawRad(state.LedgePushOffStartYawRad + state.LedgePushOffYawDeltaRad * yawFrac);

            // 2. Coil push (0..ReleaseNorm) -> ballistic launch -> parabolic flight + subtle air steer
            float dy = 0f;
            Vector3 horizDelta;

            if (!pushOffLaunched && norm < PushOffReleaseNorm)
            {
                // Hands pressing off the wall during initial coil: gentle outward push before detaching
                float pressSpeed = config.ledgePushOffOutSpeed * 0.28f;
                horizDelta = state.LedgePushOffDir * (pressSpeed * dt);
                state.SpeedMeter = pressSpeed;
            }
            else
            {
                if (!pushOffLaunched)
                {
                    pushOffLaunched = true;
                    state.Airborne = true;
                    state.VelY = config.ledgePushOffUpVel;
                    state.AirVel = state.LedgePushOffDir * config.ledgePushOffOutSpeed;
                    state.FallStartY = rootTransform.position.y;
                    state.FallPeakY = rootTransform.position.y;
                    SpawnLedgeDust(dustVfx, rootTransform.position + Vector3.up * 0.9f, state.LedgePushOffDir, 0.65f);
                }

                // Gentle weighted air influence after initial turn momentum builds (preserves push-off arc)
                if (hasInput && norm >= 0.30f)
                {
                    float maxAirSpd = Mathf.Max(config.jogSpeed, config.ledgePushOffOutSpeed);
                    float steerAccel = config.airAccel * 0.45f;
                    StepTowardAirVel(dir.x * maxAirSpd, dir.z * maxAirSpd, steerAccel * dt);
                }

                dy = NikoGravityPhysics.IntegrateVertical(state.VelY, config.fallGravity, config.terminalVel, dt, out float nextVy);
                state.VelY = nextVy;
                horizDelta = new Vector3(state.AirVel.x * dt, 0f, state.AirVel.z * dt);
                state.SpeedMeter = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
            }

            Vector3 motion = new Vector3(horizDelta.x, dy, horizDelta.z);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if (moveRoot == null)
            {
                rootTransform.position += motion;
            }

            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }

            if (pushOffLaunched)
            {
                state.FallPeakY = Mathf.Max(state.FallPeakY, rootTransform.position.y);

                // Catch another reachable ledge mid-flight (wall-to-wall / ledge-to-ledge push-off)
                if (norm >= 0.22f && TryCatchLedgeDuringPushOff(rig, rootTransform, dustVfx))
                {
                    return true;
                }

                // Early floor touchdown during descent hands off cleanly to landing / grounded locomotion
                float floorY = 0f;
                bool hasFloor = probeFloor != null && probeFloor(rootTransform.position, out floorY);
                if (hasFloor && state.VelY <= 0f)
                {
                    bool touched =
                        NikoGravityPhysics.HasTouchedFloor(beforePos.y, rootTransform.position.y, state.VelY, true, floorY) ||
                        ((moveFlags & CollisionFlags.Below) != 0 && rootTransform.position.y <= floorY + 0.05f);
                    if (touched)
                    {
                        FinishPushOffLanding(rig, rootTransform, cameraImpulse, dustVfx, floorY, snapRootY);
                        return false;
                    }
                }
            }

            if (state.AirVel.sqrMagnitude > 0.04f)
            {
                state.MoveDir = new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized;
            }
            else
            {
                state.MoveDir = state.LedgePushOffDir;
            }
            state.LedgeHangWeight = 1f;
            state.Walk = 1f;

            // 3. Complete push-off animation -> seamless airborne handoff into Falling (FallRun)
            if (norm >= 1f)
            {
                FinishPushOffToAirborne(rig, rootTransform);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Probes ahead along the active push-off flight trajectory so Niko can catch and hang on
        /// another ledge mid-flight (wall-to-wall / ledge-to-ledge traversal), while strictly
        /// rejecting the origin ledge and any obstacle too low to hang from.
        /// </summary>
        private bool TryCatchLedgeDuringPushOff(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx)
        {
            if (!config.enableLedgeHang || probe == null || rootTransform == null)
            {
                return false;
            }

            Vector3 travelDir = state.AirVel.sqrMagnitude > 0.04f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : state.LedgePushOffDir;
            if (travelDir.sqrMagnitude < 0.04f)
            {
                return false;
            }
            travelDir.Normalize();

            Vector3 pos = rootTransform.position;
            if (!probe.ProbeLedge(pos, travelDir, out ClimbLedgeHit hit, maxDist: 1.45f, minStepH: config.climbMantleMinDy))
            {
                return false;
            }

            // Never re-grab the origin ledge we just pushed off from
            Vector3 hitLip = new Vector3(hit.LipX, hit.TopY, hit.LipZ);
            if (Vector3.Dot(hit.WallIn, pushOffOriginWallIn) > 0.55f &&
                Vector3.Distance(hitLip, pushOffOriginLipPos) < 1.35f)
            {
                return false;
            }

            if (Vector3.Dot(travelDir, hit.WallIn) < 0.35f)
            {
                return false;
            }

            // Full overhead hanging clearance below the target lip (never hang on low hurdles)
            if (hit.TopY - hit.BaseY < LipY + 0.02f)
            {
                return false;
            }

            float dy = hit.Dy;
            if (dy < config.climbMantleMinDy || dy > config.climbMantleMaxDy)
            {
                return false;
            }

            // If push-off apex clears the target ledge top cleanly, let Niko land on top instead of snagging
            if (ClimbSurfaceProbe.WouldJumpApexClearTop(pos.y, state.VelY, config.fallGravity, hit.TopY))
            {
                return false;
            }

            if (!ClimbSurfaceProbe.IsWithinAirborneReach(pos, hit, maxReach: 1.24f))
            {
                return false;
            }

            DevLog.Action("LedgeHang", "PushOffCatch",
                $"dy={dy:F2} topY={hit.TopY:F2} wallIn=({hit.WallIn.x:F2},{hit.WallIn.z:F2})");
            return StartGrab(rig, rootTransform, dustVfx, hit);
        }

        private void FinishPushOffToAirborne(NikoRigController rig, Transform rootTransform)
        {
            float endYaw = NikoLocoState.WrapYawRad(state.LedgePushOffStartYawRad + state.LedgePushOffYawDeltaRad);
            Vector3 moveDir = state.AirVel.sqrMagnitude > 0.04f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : state.LedgePushOffDir;
            float speed = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;

            state.LedgeHanging = false;
            state.LedgeHangStage = NikoLedgeHangStage.None;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangCooldownT = 0f;
            state.ClimbLookWeight = 0f;

            state.Falling = true;
            state.Airborne = true;
            state.FallTimer = 0f;
            state.FallTime = 0f;
            state.FallWeight = 1f;
            state.FallFastMix = 1f;
            state.FallMirror = state.LedgePushOffMirror;
            state.FallEntrySpeed = speed;
            state.FallFromGait = 0;
            state.YawRad = endYaw;
            state.MoveDir = moveDir;
            state.SpeedMeter = speed;
            pushOffLaunched = false;

            if (rootTransform != null)
            {
                rootTransform.rotation = Quaternion.Euler(0f, endYaw * Mathf.Rad2Deg, 0f);
            }

            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("jump-out", 0.08f);
            DevLog.Action("LedgeHang", "PushOffToAirborne", $"yaw={endYaw * Mathf.Rad2Deg:F1} vy={state.VelY:F2} speed={speed:F2}");
        }

        private void FinishPushOffLanding(
            NikoRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx dustVfx,
            float floorY,
            Action<float> snapRootY)
        {
            float impactVy = Mathf.Abs(state.VelY);
            float netDrop = Mathf.Max(0f, state.FallStartY - floorY);
            float fallDist = Mathf.Max(0f, state.FallPeakY - floorY);
            float touchSpd = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;
            Vector3 moveDir = state.AirVel.sqrMagnitude > 0.04f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : state.LedgePushOffDir;

            snapRootY?.Invoke(floorY);

            state.LedgeHanging = false;
            state.LedgeHangStage = NikoLedgeHangStage.None;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangCooldownT = 0.30f;
            state.ClimbLookWeight = 0f;
            state.MoveDir = moveDir;
            pushOffLaunched = false;

            if (landingLoco != null && landingLoco.TryStartImpact(
                    rig, rootTransform, cameraImpulse, dustVfx,
                    impactVy, netDrop, fallDist, moveDir, touchSpd, 0, state.LedgePushOffMirror))
            {
                return;
            }

            state.LandingTier = NikoLandingTier.Normal;
            state.VelY = 0f;
            state.Airborne = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.AirVel = Vector3.zero;
            state.SpeedMeter = Mathf.Min(touchSpd, config.jogSpeed);

            float cushionAmp = Mathf.Clamp(impactVy / 12.5f, 0.45f, 1.15f);
            state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.78f * cushionAmp);
            cameraImpulse?.AddVerticalImpact(0.042f * cushionAmp);
            rig?.CloakPhysics?.AddCloakGust(0.22f * cushionAmp);
            SpawnLedgeDust(dustVfx, rootTransform.position, moveDir, Mathf.Clamp(impactVy / 11f, 0.60f, 1.35f));

            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("jump-out", 0.12f);
            DevLog.Action("LedgeHang", "PushOffLanded", $"vy={impactVy:F2} y={floorY:F2}");
        }

        private bool StartPullUp(NikoRigController rig, Transform rootTransform)
        {
            poseInertia?.CaptureLive(rig);

            float lipOut = LipOut;
            float lipY = LipY;
            float fullHangX = state.LedgeLipPos.x + state.LedgeWallOut.x * lipOut;
            float fullHangZ = state.LedgeLipPos.z + state.LedgeWallOut.z * lipOut;
            float fullHangY = state.LedgeTopY - lipY;

            float[] rootTimes = library != null ? library.climbUpRootTimes : null;
            float[] upCurve = library != null ? library.climbUpCurve : null;
            float[] fwdCurve = library != null ? library.climbFwdCurve : null;
            float[] toeFloor = library != null ? library.climbToeFloor : null;
            int lastF = library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92;

            float startF = 0f;
            if (toeFloor != null && toeFloor.Length > 1)
            {
                while (startF < lastF - 1 &&
                       fullHangY + NikoAnimationLibrary.SampleCurveByFrame(toeFloor, startF, 0f) < state.LedgeBaseY + 0.015f)
                {
                    startF += 1f;
                }
            }

            float clipDur = ClipDuration(NikoClipId.ClimbUp, 1.541f);
            float rootStartTime = (rootTimes != null && rootTimes.Length > 1)
                ? NikoAnimationLibrary.SampleCurveByFrame(rootTimes, startF, 0f)
                : (startF / Mathf.Max(1, lastF)) * clipDur;
            rootStartTime = Mathf.Clamp(rootStartTime, 0f, Mathf.Max(0f, clipDur - 0.12f));

            float fwd0 = NikoAnimationLibrary.SampleCurveByFrame(fwdCurve, startF, 0f);
            float up0 = NikoAnimationLibrary.SampleCurveByFrame(upCurve, startF, 0f);
            Vector3 curvePos0 = new Vector3(
                Mathf.Lerp(fullHangX, state.LedgeTopPos.x, fwd0),
                Mathf.Lerp(fullHangY, state.LedgeTopPos.y, up0),
                Mathf.Lerp(fullHangZ, state.LedgeTopPos.z, fwd0));
            pullUpEntryOffset = rootTransform.position - curvePos0;

            float scale = Mathf.Max(0.25f, config.climbMantleAnimScale);

            state.LedgeHanging = true;
            state.LedgeHangStage = NikoLedgeHangStage.PullUp;
            state.LedgeHangMotion = NikoClipId.ClimbUp;
            state.LedgeStartPos = new Vector3(fullHangX, fullHangY, fullHangZ);
            state.LedgePullUpStartTime = rootStartTime;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = Mathf.Max(0.12f, (clipDur - rootStartTime) / scale);
            state.LedgeHangWeight = 1f;
            state.LedgeHangShimmyBlend = 0f;
            state.ClimbLookWeight = 0f;
            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", PullUpEntryBlend);
            DevLog.Action("LedgeHang", "PullUp", $"startF={startF:F1} startT={rootStartTime:F2}s topY={state.LedgeTopY:F2}");
            return true;
        }

        private bool StepPullUp(
            NikoRigController rig,
            float dt,
            Vector3 dir,
            bool hasInput,
            Action<Vector3> setRootPos)
        {
            state.LedgeHangTimer += dt;
            float dur = Mathf.Max(1e-4f, state.LedgeHangDur);
            float norm = Mathf.Clamp01(state.LedgeHangTimer / dur);
            float clipDur = ClipDuration(NikoClipId.ClimbUp, 1.541f);
            float clipTime = PullUpClipTime(norm, clipDur);

            float clipF = SampleFrameForTime(library?.climbUpRootTimes, clipTime, norm,
                library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92);
            float uY = NikoAnimationLibrary.SampleCurveByFrame(library?.climbUpCurve, clipF, 1f);
            float uFwd = NikoAnimationLibrary.SampleCurveByFrame(library?.climbFwdCurve, clipF, 1f);

            float entryW = 1f - SmoothStep01(state.LedgeHangTimer / PullUpEntryBlend);
            Vector3 nextPos = new Vector3(
                Mathf.Lerp(state.LedgeStartPos.x, state.LedgeTopPos.x, uFwd),
                Mathf.Lerp(state.LedgeStartPos.y, state.LedgeTopPos.y, uY),
                Mathf.Lerp(state.LedgeStartPos.z, state.LedgeTopPos.z, uFwd)) + pullUpEntryOffset * entryW;
            setRootPos?.Invoke(nextPos);

            state.YawRad = state.LedgeWallYaw;
            state.MoveDir = state.LedgeWallIn;
            state.LedgeHangWeight = 1f;
            state.SpeedMeter = hasInput ? config.jogSpeed * 0.72f : 0f;

            bool pullUpExitReady = norm >= 1f || (hasInput && norm >= 0.76f && uY >= 0.98f && uFwd >= 0.95f);
            if (pullUpExitReady)
            {
                FinishPullUpExit(rig, hasInput, dir, setRootPos);
                return false;
            }
            return true;
        }

        private void FinishPullUpExit(
            NikoRigController rig,
            bool hasInput,
            Vector3 dir,
            Action<Vector3> setRootPos)
        {
            setRootPos?.Invoke(state.LedgeTopPos);

            state.LedgeHanging = false;
            state.LedgeHangStage = NikoLedgeHangStage.None;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgeHangCooldownT = 0.22f;
            state.ClimbLookWeight = 0f;
            state.VelY = 0f;
            state.Airborne = false;
            state.Falling = false;

            if (hasInput)
            {
                state.Walk = 1f;
                state.MoveDir = dir;
                state.YawRad = Mathf.Atan2(dir.x, dir.z);
                ResetGaitToJog(config.jogSpeed * 0.72f);
            }
            else
            {
                ResetGaitToJog(0f);
                state.Walk = 0f;
            }

            if (poseInertia != null)
            {
                if (hasInput && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                    poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                    if (library != null && library.jog != null)
                    {
                        float p = poseInertia.MatchClipPhase(library, NikoClipId.Jog, tempMatchQuats);
                        strideClock?.SyncStridesFrom(NikoGaitTier.Jog, p);
                    }
                }
                else if (!poseInertia.CaptureClipEnd(library, NikoClipId.ClimbUp) && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                }

                poseInertia.Play("climb-out", hasInput ? 0.16f : 0.22f);
            }

            DevLog.Action("LedgeHang", "PullUpExit", $"moving={hasInput} tier={state.GaitTier} speed={state.SpeedMeter:F2}");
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

        private Vector3 WallForwardFallback()
        {
            return new Vector3(Mathf.Sin(state.LedgeWallYaw), 0f, Mathf.Cos(state.LedgeWallYaw));
        }

        private void ClearConflictingStates(in ClimbLedgeHit hit)
        {
            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.JumpLift = 0f;
            state.Falling = false;
            state.FallWeight = 0f;
            state.FallTimer = 0f;
            state.Airborne = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.Stopping = false;
            state.StopWeight = 0f;
            state.Turn180RecoveryT = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Rolling = false;
            state.RollWeight = 0f;
            state.HardLanding = false;
            state.HardLandWeight = 0f;
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.Vaulting = false;
            state.VaultWeight = 0f;
            state.Climbing = false;
            state.ClimbMode = NikoClimbMode.None;
            state.ClimbStage = NikoClimbStage.None;
            state.ClimbWeight = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.PathOmega = 0f;
            state.YawRad = hit.WallYaw;
            state.MoveDir = hit.WallIn;
        }

        private void ApplyHitToState(in ClimbLedgeHit hit)
        {
            state.LedgeWallIn = hit.WallIn;
            state.LedgeWallOut = hit.WallOut;
            state.LedgeWallYaw = hit.WallYaw;
            state.LedgeLipPos = new Vector3(hit.LipX, hit.TopY, hit.LipZ);
            state.LedgeTopPos = new Vector3(hit.TopX, hit.TopY, hit.TopZ);
            state.LedgeTopY = hit.TopY;
            state.LedgeBaseY = hit.BaseY;
            state.YawRad = hit.WallYaw;
            state.MoveDir = hit.WallIn;
        }

        private void ResetGaitToJog(float speed)
        {
            state.GaitEvolved = false;
            state.EvolvedGraceT = 0f;
            state.RunEvolveT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.GaitLevel = 0f;
            state.GaitTier = NikoGaitTier.Jog;
            state.GaitMix = 0f;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.SprintMul = 1f;
            state.SpeedMeter = speed;
        }

        private void SelectMotion(NikoClipId nextMotion, NikoRigController rig)
        {
            if (state.LedgeHangMotion == nextMotion) return;
            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("climb-in", 0.16f);
            state.LedgeHangMotion = nextMotion;
            state.LedgeHangShimmyPhase = 0f;
        }

        private void AdvanceShimmyPhase(float distance, float strideMeters)
        {
            float stride = Mathf.Max(0.15f, strideMeters);
            state.LedgeHangShimmyPhase = (state.LedgeHangShimmyPhase + distance / stride) % 1f;
            if (state.LedgeHangShimmyPhase < 0f) state.LedgeHangShimmyPhase += 1f;
        }

        private static float SampleFrameForTime(float[] rootTimes, float clipTime, float fallbackNorm, int lastFrame)
        {
            if (rootTimes == null || rootTimes.Length < 2)
            {
                return Mathf.Clamp01(fallbackNorm) * Mathf.Max(1, lastFrame);
            }

            int idx = 0;
            int maxIdx = rootTimes.Length - 2;
            while (idx < maxIdx && rootTimes[idx + 1] < clipTime)
            {
                idx++;
            }

            float span = rootTimes[idx + 1] - rootTimes[idx];
            float frac = span > 1e-6f ? Mathf.Clamp01((clipTime - rootTimes[idx]) / span) : 0f;
            return idx + frac;
        }

        private static float SmoothStep01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }

        private static void SpawnLedgeDust(NikoFootDustVfx dustVfx, Vector3 pos, Vector3 dir, float intensity)
        {
            if (dustVfx != null)
            {
                dustVfx.SpawnBurst(pos, NikoDustBurstKind.Land, dir, intensity);
            }
        }
    }
}
