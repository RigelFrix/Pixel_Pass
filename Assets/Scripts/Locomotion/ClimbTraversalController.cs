using System;
using System.Collections.Generic;
using EtherealStar.Character;
using UnityEngine;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Isolated, recoverable vertical climbing traversal controller owning:
    /// - Short-wall direct height-matched climb-up (obsH &lt; lipOffsetY + 0.02m)
    /// - Lip-anchored climb-up/mantle with gradual Jog -&gt; Run -&gt; Evolved Sprint exit progression
    /// - Tall-cliff 4-way wall climbing, wall catch, climb-hop, summit climb-up, wall-kick, and wall drop-off.
    ///
    /// Feature-gated behind <see cref="CharacterLocomotionConfig.enableClimbing"/> (false by default).
    /// Completely decoupled from <see cref="LedgeHangController"/> and <see cref="LedgeVaultController"/>
    /// so climbing can be redesigned or re-enabled later without modifying ledge hanging.
    /// </summary>
    public sealed class ClimbTraversalController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig config;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly ClimbSurfaceProbe probe;
        private readonly MoveJumpController jumpLoco;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        private Vector3 grabTargetPos;
        private Vector3 mantleEntryOffset;
        private const float MantleEntryBlend = 0.18f;

        public ClimbTraversalController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig locoConfig,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock,
            ClimbSurfaceProbe surfaceProbe,
            MoveJumpController jumpController = null)
        {
            state = locoState;
            config = locoConfig;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
            probe = surfaceProbe;
            jumpLoco = jumpController;
        }

        private float LipOut => library != null && library.climbLipOffsetOut > 0.05f ? library.climbLipOffsetOut : 0.3644f;
        private float LipY => library != null && library.climbLipOffsetY > 0.2f ? library.climbLipOffsetY : 1.7335f;
        private float WallStandOff => library != null && library.climbWallStandOff > 0.05f ? library.climbWallStandOff : 0.40f;
        private float WallStrideMeters => library != null && library.climbWallStrideMeters > 0.1f ? library.climbWallStrideMeters : 1.4604f;
        private float SideStrideMeters => library != null && library.climbSideStrideMeters > 0.1f ? library.climbSideStrideMeters : 0.541f;
        private float GrabContactTime => library != null && library.climbGrabContactTime > 0.02f ? library.climbGrabContactTime : (7f / 30f);

        private float ClipDuration(CharacterClipId id, float fallback)
        {
            return library != null ? library.GetDuration(id, fallback) : fallback;
        }

        private float GrabAlignDuration()
        {
            float dur = Mathf.Max(0.04f, state.ClimbDur);
            return Mathf.Min(GrabContactTime / Mathf.Max(0.25f, config.climbGrabAnimScale), dur);
        }

        private bool IsWallGrabCatchComplete()
        {
            return state.ClimbTimer >= GrabAlignDuration() - 1e-4f;
        }

        public float ClimbUpClipTime(float norm, float clipDur)
        {
            float startT = Mathf.Clamp(state.ClimbStartTime, 0f, Mathf.Max(0f, clipDur - 0.02f));
            return Mathf.Lerp(startT, clipDur, Mathf.Clamp01(norm));
        }

        public void TickCooldown(float dt)
        {
            if (state.ClimbCooldownT > 0f)
            {
                state.ClimbCooldownT = Mathf.Max(0f, state.ClimbCooldownT - dt);
            }
        }

        /// <summary>
        /// Probes ahead for vertical climbing attachments (short-wall direct climb-up or tall-cliff
        /// 4-way wall grab). Immediately returns false whenever <see cref="CharacterLocomotionConfig.enableClimbing"/> is false.
        /// </summary>
        public bool TryAttach(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            Vector3 approachDir,
            bool fromJump,
            bool fromFall,
            bool fromGround)
        {
            if (!config.enableClimbing || !state.ActiveCapabilities.canClimb || state.IsInTraversal || state.ClimbCooldownT > 0f || probe == null || rootTransform == null)
            {
                return false;
            }

            if (state.Attacking || state.Rolling || state.Turning180 || state.HardLanding || state.MediumLanding)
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

            if (fromJump && ClimbSurfaceProbe.WouldJumpApexClearTop(pos.y, state.VelY, config.fallGravity, hit.TopY))
            {
                return false;
            }

            if ((fromJump || fromFall) && !ClimbSurfaceProbe.IsWithinAirborneReach(pos, hit, maxReach: 1.24f))
            {
                return false;
            }

            // 1. Short walls that cannot fit an overhead hang route straight into height-matched ClimbUp
            if (dy > config.climbVaultMaxDy && dy <= (fromGround ? 1.85f : config.climbMantleMaxDy) && obsHeight < LipY + 0.02f)
            {
                return StartClimbUp(rig, rootTransform, hit, fromWall: false);
            }

            // 2. Tall cliff (> climbMantleMaxDy, airborne only): 4-way vertical wall climb
            if (!fromGround && dy > config.climbMantleMaxDy)
            {
                return StartWallGrab(rig, rootTransform, dustVfx, hit);
            }

            return false;
        }

        public bool StartWallGrab(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            in ClimbLedgeHit hit)
        {
            if (!config.enableClimbing || !state.ActiveCapabilities.canClimb || rootTransform == null) return false;

            bool wasAirborne = state.Jumping || state.Falling || state.Airborne;
            poseInertia?.CaptureLive(rig);
            ClearConflictingStates(hit);
            ApplyHitToState(hit);

            float dy = Mathf.Max(0.25f, hit.TopY - rootTransform.position.y);
            float animScale = Mathf.Max(0.25f, config.climbGrabAnimScale);
            float stand = WallStandOff;
            float tgtY = Mathf.Clamp(
                rootTransform.position.y,
                hit.BaseY + 0.15f,
                Mathf.Max(hit.BaseY + 0.20f, hit.TopY - LipY - 0.06f));

            grabTargetPos = new Vector3(
                hit.LipX + hit.WallOut.x * stand,
                tgtY,
                hit.LipZ + hit.WallOut.z * stand);

            state.Climbing = true;
            state.ClimbMode = ClimbMode.WallGrab;
            state.ClimbStage = ClimbStage.WallGrab;
            state.ClimbMotion = CharacterClipId.ClimbWallGrab;
            state.ClimbStartTime = 0f;
            state.ClimbTimer = 0f;
            state.ClimbDur = ClipDuration(CharacterClipId.ClimbWallGrab, 0.3667f) / animScale;
            state.ClimbWeight = 1f;
            state.ClimbPhase = 0f;
            state.ClimbMoveBlend = 0f;
            state.ClimbHopT = 0f;
            state.ClimbFromShift = state.ShiftHeld;
            state.ClimbStartPos = rootTransform.position;
            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", 0.21f);
            SpawnClimbDust(dustVfx, new Vector3(hit.LipX, grabTargetPos.y + 1.2f, hit.LipZ), hit.WallOut, wasAirborne ? 0.62f : 0.42f);
            DevLog.Action("Climb", "WallGrab", $"dy={dy:F2} topY={hit.TopY:F2} baseY={hit.BaseY:F2} obsH={hit.Height:F2}");
            return true;
        }

        public bool StartClimbUp(
            CharacterRigController rig,
            Transform rootTransform,
            in ClimbLedgeHit hit,
            bool fromWall)
        {
            if (!config.enableClimbing || !state.ActiveCapabilities.canClimb || rootTransform == null) return false;

            poseInertia?.CaptureLive(rig);
            if (!fromWall)
            {
                ClearConflictingStates(hit);
            }
            ApplyHitToState(hit);

            float lipOut = LipOut;
            float lipY = LipY;
            float[] rootTimes = library != null ? library.climbUpRootTimes : null;
            float[] upCurve = library != null ? library.climbUpCurve : null;
            float[] fwdCurve = library != null ? library.climbFwdCurve : null;
            float[] toeFloor = library != null ? library.climbToeFloor : null;
            int lastF = library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92;

            Vector3 curPos = rootTransform.position;
            float curDy = Mathf.Max(0.25f, hit.TopY - curPos.y);

            float wantedRise = fromWall ? 0f : Mathf.Clamp01(1f - curDy / lipY);
            float startF = 0f;
            if (upCurve != null && upCurve.Length > 1)
            {
                int maxIdx = Mathf.Min(lastF - 1, upCurve.Length - 2);
                int idx = 0;
                while (idx < maxIdx && upCurve[idx + 1] < wantedRise)
                {
                    idx++;
                }

                startF = idx;
                float interval = upCurve[idx + 1] - upCurve[idx];
                if (wantedRise > 0f && interval > 1e-5f)
                {
                    startF += Mathf.Clamp01((wantedRise - upCurve[idx]) / interval);
                }
            }

            float fullHangX = hit.LipX + hit.WallOut.x * lipOut;
            float fullHangZ = hit.LipZ + hit.WallOut.z * lipOut;
            float fullHangY = hit.TopY - lipY;

            if (toeFloor != null && toeFloor.Length > 1)
            {
                while (startF < lastF - 1 &&
                       fullHangY + CharacterAnimationLibrary.SampleCurveByFrame(toeFloor, startF, 0f) < hit.BaseY + 0.015f)
                {
                    startF += 1f;
                }
            }

            float clipDur = ClipDuration(CharacterClipId.ClimbUp, 1.541f);
            float rootStartTime = (rootTimes != null && rootTimes.Length > 1)
                ? CharacterAnimationLibrary.SampleCurveByFrame(rootTimes, startF, 0f)
                : (startF / Mathf.Max(1, lastF)) * clipDur;
            rootStartTime = Mathf.Clamp(rootStartTime, 0f, Mathf.Max(0f, clipDur - 0.12f));

            float fwd0 = CharacterAnimationLibrary.SampleCurveByFrame(fwdCurve, startF, 0f);
            float up0 = CharacterAnimationLibrary.SampleCurveByFrame(upCurve, startF, 0f);
            Vector3 curvePos0 = new Vector3(
                Mathf.Lerp(fullHangX, hit.TopX, fwd0),
                Mathf.Lerp(fullHangY, hit.TopY, up0),
                Mathf.Lerp(fullHangZ, hit.TopZ, fwd0));
            mantleEntryOffset = curPos - curvePos0;

            float scale = Mathf.Max(0.25f, config.climbMantleAnimScale);

            state.Climbing = true;
            state.ClimbMode = ClimbMode.ClimbUp;
            state.ClimbStage = ClimbStage.ClimbUp;
            state.ClimbMotion = CharacterClipId.ClimbUp;
            state.ClimbStartPos = new Vector3(fullHangX, fullHangY, fullHangZ);
            state.ClimbStartTime = rootStartTime;
            state.ClimbTimer = 0f;
            state.ClimbDur = Mathf.Max(0.12f, (clipDur - rootStartTime) / scale);
            state.ClimbWeight = 1f;
            state.ClimbHopT = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbFromShift = state.ClimbFromShift || state.ShiftHeld;
            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", MantleEntryBlend);
            DevLog.Action("Climb", "ClimbUp",
                $"dy={curDy:F2} startF={startF:F1} startT={rootStartTime:F2}s fromWall={fromWall} obsH={hit.Height:F2}");
            return true;
        }

        public bool OnJumpPressed(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            Vector3 liveInput,
            bool hasLockTarget,
            Action<Vector3> setRootPos)
        {
            if (!config.enableClimbing || !state.Climbing || rootTransform == null) return false;
            if (state.ClimbMode == ClimbMode.ClimbUp) return true;

            Vector3 flatIn = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = flatIn.sqrMagnitude > 0.04f;
            if (hasInput) flatIn.Normalize();

            if (hasInput && Vector3.Dot(flatIn, state.ClimbWallOut) > 0.55f)
            {
                if (!state.ActiveCapabilities.canWallJump) return false;
                Vector3 kickPos = rootTransform.position + state.ClimbWallOut * 0.24f;
                setRootPos?.Invoke(kickPos);

                state.Climbing = false;
                state.ClimbMode = ClimbMode.None;
                state.ClimbStage = ClimbStage.None;
                state.ClimbWeight = 0f;
                state.ClimbHopT = 0f;
                state.ClimbCooldownT = 0.38f;
                state.ClimbLookWeight = 0f;
                state.YawRad = Mathf.Atan2(state.ClimbWallOut.x, state.ClimbWallOut.z);
                state.MoveDir = state.ClimbWallOut;
                state.SpeedMeter = config.jogSpeed;

                if (jumpLoco != null && jumpLoco.Start(rig, rootTransform, state.ClimbWallOut, hasLockTarget, JumpVariant.Walk))
                {
                    // JumpWalk arc launched cleanly off the wall
                }
                else
                {
                    state.Falling = true;
                    state.Airborne = true;
                    state.VelY = 5.5f;
                    state.FallStartY = kickPos.y;
                    state.FallPeakY = kickPos.y;
                    state.AirVel = state.ClimbWallOut * config.jogSpeed;
                }

                SpawnClimbDust(dustVfx, kickPos + Vector3.up * 0.8f, state.ClimbWallOut, 0.85f);
                DevLog.Action("Climb", "WallKick", $"y={kickPos.y:F2}");
                return true;
            }

            if (state.ClimbMode == ClimbMode.WallGrab)
            {
                if (!IsWallGrabCatchComplete()) return true;
                state.ClimbMode = ClimbMode.Wall;
                state.ClimbStage = ClimbStage.WallClimb;
                state.ClimbMotion = CharacterClipId.ClimbWall;
                state.ClimbTimer = 0f;
            }

            if (state.ClimbHopT <= 0f)
            {
                float rem = state.ClimbTopY - rootTransform.position.y;
                float trig = LipY;
                if (rem <= trig + 0.35f)
                {
                    Vector3 probeStart = new Vector3(
                        rootTransform.position.x - state.ClimbWallIn.x * 0.22f,
                        state.ClimbBaseY + 0.10f,
                        rootTransform.position.z - state.ClimbWallIn.z * 0.22f);
                    ClimbLedgeHit summitHit = probe != null &&
                                              probe.ProbeLedge(probeStart, state.ClimbWallIn, out ClimbLedgeHit probedSummit, maxDist: 1.40f, minStepH: 0.45f)
                        ? probedSummit
                        : CurrentHitFromState();
                    StartClimbUp(rig, rootTransform, summitHit, fromWall: true);
                    return true;
                }

                state.ClimbHopT = Mathf.Max(0.08f, config.climbHopDur);
                SpawnClimbDust(dustVfx, rootTransform.position + Vector3.up * 0.4f, state.ClimbWallOut, 0.72f);
                DevLog.Action("Climb", "ClimbHop", $"y={rootTransform.position.y:F2} rem={rem:F2}");
            }

            return true;
        }

        public void DropOff(
            CharacterRigController rig,
            Transform rootTransform,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.Climbing || rootTransform == null) return;
            poseInertia?.CaptureLive(rig);

            Vector3 pos = rootTransform.position + state.ClimbWallOut * 0.24f;
            setRootPos?.Invoke(pos);

            state.Climbing = false;
            state.ClimbMode = ClimbMode.None;
            state.ClimbStage = ClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbHopT = 0f;
            state.ClimbMoveBlend = 0f;
            state.ClimbCooldownT = 0.40f;
            state.ClimbLookWeight = 0f;
            state.AirVel = Vector3.zero;
            ResetGaitToJog(0f);

            float floor = sampleFloor != null ? sampleFloor(pos) : state.ClimbBaseY;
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
            DevLog.Action("Climb", "DropOff", $"y={pos.y:F2} floor={floor:F2}");
        }

        public bool Step(
            CharacterRigController rig,
            Transform rootTransform,
            float dt,
            Vector3 liveInput,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.Climbing || rootTransform == null) return false;

            if (!config.enableClimbing)
            {
                DropOff(rig, rootTransform, sampleFloor, setRootPos);
                return false;
            }

            Vector3 dir = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = dir.sqrMagnitude > 0.0001f;
            if (hasInput) dir.Normalize();

            // 1. Wall-Grab catch settle
            if (state.ClimbMode == ClimbMode.WallGrab)
            {
                state.ClimbTimer += dt;
                float dur = Mathf.Max(0.04f, state.ClimbDur);
                float norm = Mathf.Clamp01(state.ClimbTimer / dur);
                float alignDur = GrabAlignDuration();
                float alignNorm = Mathf.Clamp01(state.ClimbTimer / Mathf.Max(0.03f, alignDur));
                float alignEase = alignNorm * alignNorm * (3f - 2f * alignNorm);

                float sag = alignNorm < 1f ? -0.015f * Mathf.Sin(alignEase * Mathf.PI) : 0f;
                Vector3 pos = Vector3.Lerp(state.ClimbStartPos, grabTargetPos, alignEase);
                pos.y += sag;
                setRootPos?.Invoke(pos);

                state.ClimbLookWeight = 0f;
                state.YawRad = state.ClimbWallYaw;
                state.MoveDir = state.ClimbWallIn;
                state.ClimbWeight = 1f;
                state.SpeedMeter = 0f;

                if (norm >= 1f)
                {
                    state.ClimbMode = ClimbMode.Wall;
                    state.ClimbStage = ClimbStage.WallClimb;
                    state.ClimbMotion = CharacterClipId.ClimbWall;
                    state.ClimbTimer = 0f;
                }
                return true;
            }

            // 2. Lip-Anchored Climb-Up Pull -> Press -> Step-Up -> Grounded Jog Handoff
            if (state.ClimbMode == ClimbMode.ClimbUp)
            {
                state.ClimbTimer += dt;
                float dur = Mathf.Max(1e-4f, state.ClimbDur);
                float norm = Mathf.Clamp01(state.ClimbTimer / dur);
                float clipDur = ClipDuration(CharacterClipId.ClimbUp, 1.541f);
                float clipTime = ClimbUpClipTime(norm, clipDur);

                float clipF = SampleFrameForTime(library?.climbUpRootTimes, clipTime, norm,
                    library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92);
                float uY = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbUpCurve, clipF, 1f);
                float uFwd = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbFwdCurve, clipF, 1f);

                float entryW = 1f - SmoothStep01(state.ClimbTimer / MantleEntryBlend);
                Vector3 nextPos = new Vector3(
                    Mathf.Lerp(state.ClimbStartPos.x, state.ClimbTopPos.x, uFwd),
                    Mathf.Lerp(state.ClimbStartPos.y, state.ClimbTopPos.y, uY),
                    Mathf.Lerp(state.ClimbStartPos.z, state.ClimbTopPos.z, uFwd)) + mantleEntryOffset * entryW;
                setRootPos?.Invoke(nextPos);

                state.YawRad = state.ClimbWallYaw;
                state.MoveDir = state.ClimbWallIn;
                state.ClimbWeight = 1f;
                state.SpeedMeter = hasInput ? config.jogSpeed * 0.72f : 0f;

                bool climbExitReady = norm >= 1f || (hasInput && norm >= 0.76f && uY >= 0.98f && uFwd >= 0.95f);
                if (climbExitReady)
                {
                    FinishClimbUpExit(rig, hasInput, dir, setRootPos);
                    return false;
                }
                return true;
            }

            // 3. Free 4-Way Vertical Wall Climbing
            Vector3 wallRight = ClimbSurfaceProbe.WallRight(state.ClimbWallIn);
            float upIn = hasInput ? Vector3.Dot(dir, state.ClimbWallIn) : 0f;
            float sideWallIn = hasInput ? Vector3.Dot(dir, wallRight) : 0f;

            float hopVy = 0f;
            if (state.ClimbHopT > 0f)
            {
                float hopDur = Mathf.Max(0.05f, config.climbHopDur);
                float hopH = config.climbHopHeight;
                float u = Mathf.Clamp01(state.ClimbHopT / hopDur);
                hopVy = (2f * hopH / hopDur) * u;
                state.ClimbHopT = Mathf.Max(0f, state.ClimbHopT - dt);
            }

            float speedV = upIn >= 0f ? config.climbSpeedUp : config.climbSpeedDown;
            float dyMove = (hopVy + upIn * speedV) * dt;
            float dSideWall = sideWallIn * config.climbSpeedSide * dt;

            Vector3 prevWPos = rootTransform.position;
            bool attemptingMove = Mathf.Abs(dSideWall) > 1e-5f || Mathf.Abs(dyMove) > 1e-5f;
            ClimbLedgeHit refreshedWall = CurrentHitFromState();
            bool hasRefreshed = false;

            if (attemptingMove && probe != null)
            {
                float candX = prevWPos.x + wallRight.x * dSideWall;
                float candZ = prevWPos.z + wallRight.z * dSideWall;
                float candY = prevWPos.y + dyMove;

                Vector3 probeStart = new Vector3(
                    candX - state.ClimbWallIn.x * 0.28f,
                    state.ClimbBaseY + 0.10f,
                    candZ - state.ClimbWallIn.z * 0.28f);

                if (probe.ProbeLedge(probeStart, state.ClimbWallIn, out ClimbLedgeHit candHit, maxDist: 1.50f, minStepH: 0.45f))
                {
                    hasRefreshed = true;
                    refreshedWall = candHit;
                    ApplyHitToState(candHit);
                    float stand = WallStandOff;
                    setRootPos?.Invoke(new Vector3(
                        candHit.LipX + candHit.WallOut.x * stand,
                        candY,
                        candHit.LipZ + candHit.WallOut.z * stand));
                }
                else
                {
                    Vector3 retryOrigin = new Vector3(
                        prevWPos.x - state.ClimbWallIn.x * 0.28f,
                        state.ClimbBaseY + 0.10f,
                        prevWPos.z - state.ClimbWallIn.z * 0.28f);
                    if (!probe.ProbeLedge(retryOrigin, state.ClimbWallIn, out ClimbLedgeHit stayHit, maxDist: 1.50f, minStepH: 0.45f))
                    {
                        DropOff(rig, rootTransform, sampleFloor, setRootPos);
                        return false;
                    }
                    hasRefreshed = true;
                    refreshedWall = stayHit;
                    setRootPos?.Invoke(new Vector3(prevWPos.x, candY, prevWPos.z));
                }

                float trigDy = LipY;
                float remTop = state.ClimbTopY - rootTransform.position.y;
                if (remTop <= trigDy + 0.025f && (upIn > 0.12f || hopVy > 0.20f))
                {
                    Vector3 restorePos = rootTransform.position;
                    restorePos.y = prevWPos.y;
                    setRootPos?.Invoke(restorePos);
                    return StartClimbUp(rig, rootTransform, hasRefreshed ? refreshedWall : CurrentHitFromState(), fromWall: true);
                }

                float minWallRem = trigDy + 0.02f;
                if (state.ClimbTopY - rootTransform.position.y < minWallRem)
                {
                    Vector3 clamped = rootTransform.position;
                    clamped.y = state.ClimbTopY - minWallRem;
                    setRootPos?.Invoke(clamped);
                }
            }

            if (rootTransform.position.y <= state.ClimbBaseY + 0.22f && upIn < -0.15f)
            {
                Vector3 groundPos = rootTransform.position;
                groundPos.y = sampleFloor != null ? sampleFloor(groundPos) : state.ClimbBaseY;
                setRootPos?.Invoke(groundPos);

                state.Climbing = false;
                state.ClimbMode = ClimbMode.None;
                state.ClimbStage = ClimbStage.None;
                state.ClimbWeight = 0f;
                state.ClimbLookWeight = 0f;
                state.ClimbCooldownT = 0.30f;
                state.Falling = false;
                state.Airborne = false;
                state.VelY = 0f;
                ResetGaitToJog(0f);

                poseInertia?.CaptureLive(rig);
                poseInertia?.Play("climb-out", 0.12f);
                return false;
            }

            Vector3 actualDelta = rootTransform.position - prevWPos;
            float movedWallDist = actualDelta.magnitude;
            float wallSideTravel = actualDelta.x * wallRight.x + actualDelta.z * wallRight.z;
            bool movingOnWall = movedWallDist > 0.0015f;

            if (movingOnWall)
            {
                if (Mathf.Abs(wallSideTravel) > Mathf.Abs(actualDelta.y) && hopVy <= 0.20f)
                {
                    SelectMotion(wallSideTravel < 0f ? CharacterClipId.ClimbWallLeft : CharacterClipId.ClimbWallRight, rig);
                    AdvancePhase(Mathf.Abs(wallSideTravel), SideStrideMeters);
                }
                else
                {
                    SelectMotion(actualDelta.y < 0f ? CharacterClipId.ClimbWallDown : CharacterClipId.ClimbWall, rig);
                    float dist = Mathf.Min(Mathf.Abs(actualDelta.y), dt * config.climbSpeedUp / 0.65f);
                    AdvancePhase(dist, WallStrideMeters);
                }
            }

            state.ClimbMoveBlend = CharacterLocomotionState.Damp(state.ClimbMoveBlend, movingOnWall ? 1f : 0f, 12f, dt);

            state.ClimbLookTarget = new Vector3(
                state.ClimbLipPos.x + state.ClimbWallOut.x * 0.05f + wallRight.x * sideWallIn * 0.35f,
                Mathf.Min(state.ClimbTopY + 0.06f, rootTransform.position.y + 1.95f + upIn * 0.35f),
                state.ClimbLipPos.z + state.ClimbWallOut.z * 0.05f + wallRight.z * sideWallIn * 0.35f);
            state.ClimbLookWeight = 0.85f;

            state.YawRad = state.ClimbWallYaw;
            state.MoveDir = state.ClimbWallIn;
            state.SpeedMeter = movedWallDist / Mathf.Max(1e-4f, dt);
            state.ClimbWeight = 1f;
            return true;
        }

        public void ApplyAnimation(CharacterAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;

            float norm = Mathf.Clamp01(state.ClimbTimer / Mathf.Max(0.001f, state.ClimbDur));
            if (state.ClimbMode == ClimbMode.WallGrab)
            {
                CharacterClipId grabClip = animDriver.HasClip(CharacterClipId.ClimbWallGrab) ? CharacterClipId.ClimbWallGrab : CharacterClipId.ClimbGrab;
                float dur = animDriver.GetClipDuration(grabClip, 0.3667f);
                animDriver.SetClip(grabClip, weight, norm * dur, loop: false);
                return;
            }

            if (state.ClimbMode == ClimbMode.ClimbUp)
            {
                float dur = animDriver.GetClipDuration(CharacterClipId.ClimbUp, 1.541f);
                animDriver.SetClip(CharacterClipId.ClimbUp, weight, ClimbUpClipTime(norm, dur), loop: false);
                return;
            }

            bool isWallClip = state.ClimbMotion == CharacterClipId.ClimbWall ||
                              state.ClimbMotion == CharacterClipId.ClimbWallDown ||
                              state.ClimbMotion == CharacterClipId.ClimbWallLeft ||
                              state.ClimbMotion == CharacterClipId.ClimbWallRight;
            CharacterClipId motion = isWallClip && animDriver.HasClip(state.ClimbMotion)
                ? state.ClimbMotion
                : CharacterClipId.ClimbWall;
            float wallDur = animDriver.GetClipDuration(motion, 1.0f);
            animDriver.SetClip(motion, weight, state.ClimbPhase * wallDur, loop: true);
        }

        /// <summary>
        /// Exits ClimbUp onto the deck at a slower Jog speed so the normal locomotion ladder
        /// smoothly accelerates through Jog -&gt; Running -&gt; Evolved Running.
        /// </summary>
        private void FinishClimbUpExit(
            CharacterRigController rig,
            bool hasInput,
            Vector3 dir,
            Action<Vector3> setRootPos)
        {
            setRootPos?.Invoke(state.ClimbTopPos);

            state.Climbing = false;
            state.ClimbMode = ClimbMode.None;
            state.ClimbStage = ClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbCooldownT = 0.22f;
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
                        float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, tempMatchQuats);
                        strideClock?.SyncStridesFrom(LocomotionGaitTier.Jog, p);
                    }
                }
                else if (!poseInertia.CaptureClipEnd(library, CharacterClipId.ClimbUp) && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                }

                poseInertia.Play("climb-out", hasInput ? 0.16f : 0.22f);
            }

            DevLog.Action("Climb", "TopOutExit", $"clip=ClimbUp moving={hasInput} tier={state.GaitTier} speed={state.SpeedMeter:F2}");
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
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandRollDist = 0f;
            MoveLandingController.ClearCounterLandingState(state);
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
            state.LedgeHangWeight = 0f;
            state.Vaulting = false;
            state.VaultWeight = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.PathOmega = 0f;
            state.YawRad = hit.WallYaw;
            state.MoveDir = hit.WallIn;
        }

        private void ApplyHitToState(in ClimbLedgeHit hit)
        {
            state.ClimbWallIn = hit.WallIn;
            state.ClimbWallOut = hit.WallOut;
            state.ClimbWallYaw = hit.WallYaw;
            state.ClimbLipPos = new Vector3(hit.LipX, hit.TopY, hit.LipZ);
            state.ClimbTopPos = new Vector3(hit.TopX, hit.TopY, hit.TopZ);
            state.ClimbTopY = hit.TopY;
            state.ClimbBaseY = hit.BaseY;
            state.YawRad = hit.WallYaw;
            state.MoveDir = hit.WallIn;
        }

        private ClimbLedgeHit CurrentHitFromState()
        {
            return new ClimbLedgeHit
            {
                LipX = state.ClimbLipPos.x,
                LipZ = state.ClimbLipPos.z,
                TopX = state.ClimbTopPos.x,
                TopZ = state.ClimbTopPos.z,
                TopY = state.ClimbTopY,
                BaseY = state.ClimbBaseY,
                Dy = state.ClimbTopY - state.ClimbBaseY,
                Height = state.ClimbTopY - state.ClimbBaseY,
                WallIn = state.ClimbWallIn,
                WallOut = state.ClimbWallOut,
                WallYaw = state.ClimbWallYaw,
                Dist = 0f,
            };
        }

        private void ResetGaitToJog(float speed)
        {
            state.DodgeDriveSprintActive = false;
            state.GaitEvolved = false;
            state.EvolvedGraceT = 0f;
            state.RunEvolveT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.GaitLevel = 0f;
            state.GaitTier = LocomotionGaitTier.Jog;
            state.GaitMix = 0f;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.SprintMul = 1f;
            state.SpeedMeter = speed;
        }

        private void SelectMotion(CharacterClipId nextMotion, CharacterRigController rig)
        {
            if (state.ClimbMotion == nextMotion) return;
            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("climb-in", 0.16f);
            state.ClimbMotion = nextMotion;
            state.ClimbPhase = 0f;
        }

        private void AdvancePhase(float distance, float strideMeters)
        {
            float stride = Mathf.Max(0.15f, strideMeters);
            state.ClimbPhase = (state.ClimbPhase + distance / stride) % 1f;
            if (state.ClimbPhase < 0f) state.ClimbPhase += 1f;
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

        private static void SpawnClimbDust(FootDustVfx dustVfx, Vector3 pos, Vector3 dir, float intensity)
        {
            if (dustVfx != null)
            {
                dustVfx.SpawnBurst(pos, DustBurstKind.Land, dir, intensity);
            }
        }
    }
}
