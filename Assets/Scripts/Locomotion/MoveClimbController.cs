using System;
using System.Collections.Generic;
using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Genshin-style climbing, ledge-hanging, lateral shimmy, low-vault, short-wall direct
    /// height-matched climb-up, 4-way wall-climbing, climb-hop, wall-kick, and drop-off controller
    /// ported 1:1 from RigelFrix.github.io (loco/move-climb.js).
    ///
    /// Standing invariants preserved:
    /// - Zero runtime climbing hand IK (authored clips provide exact lip-anchored poses).
    /// - Knee/Hip/Waist contact (0.42..1.05m) OR short block (obsH &lt;= 1.08m): instant height-scaled Vault.
    /// - Chest/Shoulder/Head contact (1.05..2.35m): Grab -> Hang -> ClimbUp, with short walls
    ///   (obsH &lt; lipOffsetY + 0.02m) skipping overhead hang and entering ClimbUp on the exact
    ///   fractional height-matched upCurve + toeFloor tuck frame.
    /// - Tall cliff (&gt; 2.35m airborne): 4-way wall climb with locked holds, climb-hop, and JumpWalk wall-kick.
    /// - Ballistic apex-clearance guard prevents mid-jump wall snatching when jump clears topY+0.06m.
    /// - Zero delayed input queues during Grab/ClimbUp/Vault.
    /// - Movement-preserving exits into live Jog/Run with PoseInertia + StrideClock phase matching.
    /// </summary>
    public sealed class MoveClimbController
    {
        private readonly NikoLocoState state;
        private readonly NikoLocoConfig config;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;
        private readonly ClimbSurfaceProbe probe;
        private readonly MoveJumpController jumpLoco;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        private NikoClimbMode grabTargetMode = NikoClimbMode.Hang;
        private Vector3 grabTargetPos;
        private Vector3 mantleEntryOffset;
        private const float MantleEntryBlend = 0.18f;
        private bool hadContinuousFwd;

        public MoveClimbController(
            NikoLocoState locoState,
            NikoLocoConfig locoConfig,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            NikoStrideClock clock,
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

        private float ClipDuration(NikoClipId id, float fallback)
        {
            return library != null ? library.GetDuration(id, fallback) : fallback;
        }

        private float GrabAlignDuration()
        {
            float dur = Mathf.Max(0.04f, state.ClimbDur);
            return Mathf.Min(GrabContactTime / Mathf.Max(0.25f, config.climbGrabAnimScale), dur);
        }

        private bool IsGrabCatchComplete()
        {
            return state.ClimbTimer >= GrabAlignDuration() - 1e-4f;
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

        /// <summary>
        /// Maps normalized climb progress (0..1) into clip seconds starting at <see cref="NikoLocoState.ClimbStartTime"/>.
        /// </summary>
        public float ClimbUpClipTime(float norm, float clipDur)
        {
            float startT = Mathf.Clamp(state.ClimbStartTime, 0f, Mathf.Max(0f, clipDur - 0.02f));
            return Mathf.Lerp(startT, clipDur, Mathf.Clamp01(norm));
        }

        /// <summary>
        /// Unity LH right vector perpendicular to horizontal wallIn: Cross(Up, wallIn) = (wallIn.z, 0, -wallIn.x).
        /// </summary>
        public static Vector3 WallRight(Vector3 wallIn)
        {
            Vector3 r = new Vector3(wallIn.z, 0f, -wallIn.x);
            return r.sqrMagnitude > 1e-6f ? r.normalized : Vector3.right;
        }

        public void TickCooldown(float dt)
        {
            if (state.ClimbCooldownT > 0f)
            {
                state.ClimbCooldownT = Mathf.Max(0f, state.ClimbCooldownT - dt);
            }
        }

        /// <summary>
        /// Probes ahead along <paramref name="approachDir"/> and routes into Knee/Waist Vault,
        /// Short-Wall Height-Matched Climb-Up, Chest/Overhead Hang Grab, or 4-Way Tall Wall Grab
        /// matching move-climb.js tryAttach 1:1.
        /// </summary>
        public bool TryAttach(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            Vector3 approachDir,
            bool fromJump,
            bool fromFall,
            bool fromGround,
            Action<Vector3> setRootPos)
        {
            if (state.Climbing || state.ClimbCooldownT > 0f || probe == null || rootTransform == null)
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

            float vaultMin = config.climbVaultMinDy;
            float vaultMax = config.climbVaultMaxDy;
            float mantleMax = config.climbMantleMaxDy;
            float dy = hit.Dy;
            float obsHeight = hit.TopY - hit.BaseY;

            // Ballistic apex-clearance guard: if rising jump will naturally clear topY + 0.06m, let Niko land cleanly!
            if (fromJump && state.VelY > 0.25f)
            {
                float g = config.fallGravity > 1f ? config.fallGravity : 28f;
                float predictedApexY = pos.y + (state.VelY * state.VelY) / (2f * g);
                if (predictedApexY >= hit.TopY + 0.06f)
                {
                    return false;
                }
            }

            // Physical airborne reach gate: avoid snapping across wide mid-air gaps before body contact
            if (fromJump || fromFall)
            {
                float lipDist = (hit.LipX - pos.x) * hit.WallIn.x + (hit.LipZ - pos.z) * hit.WallIn.z;
                float maxReach = (dy <= vaultMax || obsHeight <= 1.08f) ? 1.05f : 1.24f;
                if (lipDist > maxReach)
                {
                    return false;
                }
            }

            if (fromGround)
            {
                if (dy >= vaultMin && (dy <= vaultMax || obsHeight <= 1.08f))
                {
                    return StartVault(rig, rootTransform, dustVfx, hit);
                }

                if (dy > vaultMax && dy <= 1.85f)
                {
                    return StartGrab(rig, rootTransform, dustVfx, hit, NikoClimbMode.Hang);
                }

                return false;
            }

            // Height-tiered airborne routing (exact move-climb.js lines 388-401):
            // - Knee/Hip/Waist contact (0.42..1.05m) OR short block (<= 1.08m): instant athletic Vault!
            // - Chest/Shoulder/Overhead contact (1.05..2.35m): Grab -> Hang -> ClimbUp (or direct height-matched ClimbUp on short walls).
            // - Tall cliff (> 2.35m): 4-way wall climb.
            if (dy >= vaultMin && (dy <= vaultMax || obsHeight <= 1.08f))
            {
                return StartVault(rig, rootTransform, dustVfx, hit);
            }

            if (dy > vaultMax && dy <= mantleMax)
            {
                return StartGrab(rig, rootTransform, dustVfx, hit, NikoClimbMode.Hang);
            }

            if (dy > mantleMax)
            {
                return StartGrab(rig, rootTransform, dustVfx, hit, NikoClimbMode.Wall);
            }

            return false;
        }

        private void ClearOtherStates(in ClimbLedgeHit hit)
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

        public bool StartGrab(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            in ClimbLedgeHit hit,
            NikoClimbMode targetMode)
        {
            float lipY = LipY;
            // Standing invariant: full overhead hang only fits if root sits below lip without floor clamp!
            if (targetMode == NikoClimbMode.Hang && hit.TopY - hit.BaseY < lipY + 0.02f)
            {
                return StartClimbUp(rig, rootTransform, dustVfx, hit, fromWall: false, fromGrab: false, fromHang: false);
            }

            bool wasAirborne = state.Jumping || state.Falling || state.Airborne;
            poseInertia?.CaptureLive(rig);
            ClearOtherStates(hit);
            ApplyHitToState(hit);

            float dy = Mathf.Max(0.25f, hit.TopY - rootTransform.position.y);
            float animScale = Mathf.Max(0.25f, config.climbGrabAnimScale);

            if (targetMode == NikoClimbMode.Wall)
            {
                float stand = WallStandOff;
                float tgtY = Mathf.Clamp(
                    rootTransform.position.y,
                    hit.BaseY + 0.15f,
                    Mathf.Max(hit.BaseY + 0.20f, hit.TopY - lipY - 0.06f));
                grabTargetPos = new Vector3(
                    hit.LipX + hit.WallOut.x * stand,
                    tgtY,
                    hit.LipZ + hit.WallOut.z * stand);
                state.ClimbStage = NikoClimbStage.WallGrab;
                state.ClimbDur = ClipDuration(NikoClipId.ClimbWallGrab, 0.3667f) / animScale;
            }
            else
            {
                float hangY = Mathf.Max(hit.BaseY + 0.02f, hit.TopY - lipY);
                grabTargetPos = new Vector3(
                    hit.LipX + hit.WallOut.x * LipOut,
                    hangY,
                    hit.LipZ + hit.WallOut.z * LipOut);
                state.ClimbStage = NikoClimbStage.GrabSettle;
                state.ClimbDur = ClipDuration(NikoClipId.ClimbGrab, 0.5667f) / animScale;
            }

            grabTargetMode = targetMode;
            state.Climbing = true;
            state.ClimbMode = NikoClimbMode.Grab;
            state.ClimbMotion = targetMode == NikoClimbMode.Wall ? NikoClipId.ClimbWall : NikoClipId.ClimbHang;
            state.ClimbStartTime = 0f;
            state.ClimbTimer = 0f;
            state.ClimbWeight = 1f;
            state.ClimbPhase = 0f;
            state.ClimbIdleTime = 0f;
            state.ClimbHangT = 0f;
            state.ClimbHangHoldFwdT = 0f;
            state.ClimbShimmyBlend = 0f;
            state.ClimbMoveBlend = 0f;
            state.ClimbHopT = 0f;
            state.ClimbFromShift = state.ShiftHeld;
            state.ClimbStartPos = rootTransform.position;
            ResetGaitToJog(0f);
            hadContinuousFwd = true;

            poseInertia?.Play("climb-in", 0.21f);
            SpawnClimbDust(
                dustVfx,
                new Vector3(hit.LipX, targetMode == NikoClimbMode.Wall ? grabTargetPos.y + 1.2f : hit.TopY, hit.LipZ),
                hit.WallOut,
                wasAirborne ? 0.62f : 0.42f);

            DevLog.Action("Climb", targetMode == NikoClimbMode.Wall ? "WallGrab" : "LedgeGrab",
                $"dy={dy:F2} topY={hit.TopY:F2} baseY={hit.BaseY:F2} obsH={hit.Height:F2}");
            return true;
        }

        public bool StartVault(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            in ClimbLedgeHit hit)
        {
            bool wasAirborne = state.Jumping || state.Falling || state.Airborne;
            float entryDy = Mathf.Clamp(hit.TopY - rootTransform.position.y, 0.35f, 1.15f);
            bool fromShift = state.ShiftHeld || state.GaitLevel >= 1f;

            poseInertia?.CaptureLive(rig);
            ClearOtherStates(hit);
            ApplyHitToState(hit);

            // Height-scaled vault duration (exact move-climb.js lines 280-282: snappier at knee height, fuller at waist)
            float clipDur = ClipDuration(NikoClipId.ClimbVault, 0.56f);
            float heightRatio = Mathf.Clamp(entryDy / 0.85f, 0.72f, 1.15f);
            float dur = clipDur * Mathf.Lerp(0.80f, 1.08f, (heightRatio - 0.72f) / 0.43f);

            state.Climbing = true;
            state.ClimbMode = NikoClimbMode.Vault;
            state.ClimbStage = NikoClimbStage.Vault;
            state.ClimbMotion = NikoClipId.ClimbVault;
            state.ClimbStartTime = 0f;
            state.ClimbTimer = 0f;
            state.ClimbDur = dur;
            state.ClimbWeight = 1f;
            state.ClimbHopT = 0f;
            state.ClimbShimmyBlend = 0f;
            state.ClimbFromShift = fromShift;
            state.ClimbStartPos = rootTransform.position;
            state.ClimbLookWeight = 0f;

            poseInertia?.Play("climb-in", 0.15f);
            SpawnClimbDust(dustVfx, new Vector3(hit.LipX, hit.TopY, hit.LipZ), hit.WallOut, wasAirborne ? 0.50f : 0.32f);
            DevLog.Action("Climb", "Vault", $"dy={entryDy:F2} dur={dur:F2} topY={hit.TopY:F2} obsH={hit.Height:F2}");
            return true;
        }

        public bool StartClimbUp(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            in ClimbLedgeHit hit,
            bool fromWall,
            bool fromGrab = false,
            bool fromHang = false)
        {
            poseInertia?.CaptureLive(rig);
            if (!fromGrab && !fromHang)
            {
                ClearOtherStates(hit);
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

            // Exact move-climb.js lines 202-218: fractional height-matched entry on upCurve + fullHangY toeFloor clearance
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

            // Low obstacles cannot fit full-length hanging legs: advance startF until toes clear baseY + 0.015m!
            if (toeFloor != null && toeFloor.Length > 1)
            {
                while (startF < lastF - 1 &&
                       fullHangY + NikoAnimationLibrary.SampleCurveByFrame(toeFloor, startF, 0f) < hit.BaseY + 0.015f)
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
                Mathf.Lerp(fullHangX, hit.TopX, fwd0),
                Mathf.Lerp(fullHangY, hit.TopY, up0),
                Mathf.Lerp(fullHangZ, hit.TopZ, fwd0));
            mantleEntryOffset = curPos - curvePos0;

            float scale = Mathf.Max(0.25f, config.climbMantleAnimScale);

            state.Climbing = true;
            state.ClimbMode = NikoClimbMode.ClimbUp;
            state.ClimbStage = NikoClimbStage.ClimbUp;
            state.ClimbMotion = NikoClipId.ClimbUp;
            state.ClimbStartPos = new Vector3(fullHangX, fullHangY, fullHangZ);
            state.ClimbStartTime = rootStartTime;
            state.ClimbTimer = 0f;
            state.ClimbDur = Mathf.Max(0.12f, (clipDur - rootStartTime) / scale);
            state.ClimbWeight = 1f;
            state.ClimbHopT = 0f;
            state.ClimbShimmyBlend = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbFromShift = state.ClimbFromShift || state.ShiftHeld;
            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", MantleEntryBlend);
            DevLog.Action("Climb", "ClimbUp",
                $"dy={curDy:F2} startF={startF:F1} startT={rootStartTime:F2}s fromWall={fromWall} fromHang={fromHang} obsH={hit.Height:F2}");
            return true;
        }

        /// <summary>
        /// Handles Space while climbing (move-climb.js onJumpPressed):
        /// - Ignored during Grab, ClimbUp, or Vault (zero delayed queues).
        /// - Away + Space: JumpWalk Wall-Kick off the wall!
        /// - Hang + Space: Climb-Up.
        /// - Wall + Space: Summit Climb-Up near top, otherwise Climb-Hop burst.
        /// </summary>
        public bool OnJumpPressed(
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            Vector3 liveInput,
            bool hasLockTarget,
            Action<Vector3> setRootPos)
        {
            if (!state.Climbing) return false;

            if (state.ClimbMode == NikoClimbMode.ClimbUp || state.ClimbMode == NikoClimbMode.Vault)
            {
                return true;
            }

            Vector3 flatIn = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = flatIn.sqrMagnitude > 0.04f;
            if (hasInput) flatIn.Normalize();

            // Wall-Kick only when intentionally pulling away from the wall + Space
            if (hasInput && Vector3.Dot(flatIn, state.ClimbWallOut) > 0.55f)
            {
                Vector3 kickPos = rootTransform.position + state.ClimbWallOut * 0.24f;
                setRootPos?.Invoke(kickPos);

                state.Climbing = false;
                state.ClimbMode = NikoClimbMode.None;
                state.ClimbStage = NikoClimbStage.None;
                state.ClimbWeight = 0f;
                state.ClimbHopT = 0f;
                state.ClimbCooldownT = 0.38f;
                state.ClimbLookWeight = 0f;
                state.YawRad = Mathf.Atan2(state.ClimbWallOut.x, state.ClimbWallOut.z);
                state.MoveDir = state.ClimbWallOut;
                state.SpeedMeter = config.jogSpeed;

                if (jumpLoco != null && jumpLoco.Start(rig, rootTransform, state.ClimbWallOut, hasLockTarget, NikoJumpVariant.Walk))
                {
                    // JumpWalk arc launched cleanly off the wall!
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

            // Ignore accidental jump double-taps only during the initial pre-contact reach;
            // once hands have caught the lip, respond immediately so hanging never feels locked.
            if (state.ClimbMode == NikoClimbMode.Grab)
            {
                if (!IsGrabCatchComplete())
                {
                    return true;
                }

                if (grabTargetMode == NikoClimbMode.Hang)
                {
                    StartClimbUp(rig, rootTransform, dustVfx, CurrentHitFromState(), fromWall: false, fromGrab: true, fromHang: true);
                    return true;
                }

                state.ClimbMode = NikoClimbMode.Wall;
                state.ClimbStage = NikoClimbStage.WallClimb;
                state.ClimbMotion = NikoClipId.ClimbWall;
                state.ClimbTimer = 0f;
            }

            if (state.ClimbMode == NikoClimbMode.Hang)
            {
                StartClimbUp(rig, rootTransform, dustVfx, CurrentHitFromState(), fromWall: false, fromGrab: false, fromHang: true);
                return true;
            }

            // 4-way Wall mode: summit climb-up or climb-hop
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
                    ClimbLedgeHit summitHit = probe.ProbeLedge(probeStart, state.ClimbWallIn, out ClimbLedgeHit probedSummit, maxDist: 1.40f, minStepH: 0.45f)
                        ? probedSummit
                        : CurrentHitFromState();
                    StartClimbUp(rig, rootTransform, dustVfx, summitHit, fromWall: true);
                    return true;
                }

                state.ClimbHopT = Mathf.Max(0.08f, config.climbHopDur);
                SpawnClimbDust(dustVfx, rootTransform.position + Vector3.up * 0.4f, state.ClimbWallOut, 0.72f);
                DevLog.Action("Climb", "ClimbHop", $"y={rootTransform.position.y:F2} rem={rem:F2}");
            }

            return true;
        }

        public void DropOff(
            NikoRigController rig,
            Transform rootTransform,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.Climbing) return;
            poseInertia?.CaptureLive(rig);

            Vector3 pos = rootTransform.position + state.ClimbWallOut * 0.24f;
            setRootPos?.Invoke(pos);

            state.Climbing = false;
            state.ClimbMode = NikoClimbMode.None;
            state.ClimbStage = NikoClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbHopT = 0f;
            state.ClimbShimmyBlend = 0f;
            state.ClimbCooldownT = 0.40f;
            state.ClimbLookWeight = 0f;
            state.SpeedMeter = 0f;
            state.AirVel = Vector3.zero;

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
            NikoRigController rig,
            Transform rootTransform,
            NikoFootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.Climbing) return false;

            Vector3 dir = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = dir.sqrMagnitude > 0.0001f;
            if (hasInput) dir.Normalize();

            // 1. Dedicated Grab-to-Hang / Grab-to-Wall settle transition
            if (state.ClimbMode == NikoClimbMode.Grab)
            {
                state.ClimbTimer += dt;
                float dur = Mathf.Max(0.04f, state.ClimbDur);
                float norm = Mathf.Clamp01(state.ClimbTimer / dur);
                float alignDur = GrabAlignDuration();
                float alignNorm = Mathf.Clamp01(state.ClimbTimer / Mathf.Max(0.03f, alignDur));
                float alignEase = alignNorm * alignNorm * (3f - 2f * alignNorm);

                float towardDot = hasInput ? Vector3.Dot(dir, state.ClimbWallIn) : 0f;
                if (!hasInput || towardDot <= 0.35f)
                {
                    hadContinuousFwd = false;
                }

                float sag = alignNorm < 1f ? -0.015f * Mathf.Sin(alignEase * Mathf.PI) : 0f;
                Vector3 pos = Vector3.Lerp(state.ClimbStartPos, grabTargetPos, alignEase);
                pos.y += sag;
                setRootPos?.Invoke(pos);

                state.ClimbLookWeight = 0f;
                state.YawRad = state.ClimbWallYaw;
                state.MoveDir = state.ClimbWallIn;
                state.ClimbWeight = 1f;
                state.SpeedMeter = 0f;

                // Once hands have caught the lip, respond immediately to a fresh toward-ledge press
                if (IsGrabCatchComplete() && grabTargetMode == NikoClimbMode.Hang && !hadContinuousFwd && hasInput && towardDot > 0.35f)
                {
                    return StartClimbUp(rig, rootTransform, dustVfx, CurrentHitFromState(), fromWall: false, fromGrab: true, fromHang: true);
                }

                if (norm >= 1f)
                {
                    if (grabTargetMode == NikoClimbMode.Hang)
                    {
                        state.ClimbMode = NikoClimbMode.Hang;
                        state.ClimbStage = NikoClimbStage.HangIdle;
                        state.ClimbMotion = NikoClipId.ClimbHang;
                        state.ClimbTimer = 0f;
                        state.ClimbHangT = 0f;
                        state.ClimbHangHoldFwdT = 0f;
                        state.ClimbShimmyBlend = 0f;
                    }
                    else
                    {
                        state.ClimbMode = NikoClimbMode.Wall;
                        state.ClimbStage = NikoClimbStage.WallClimb;
                        state.ClimbMotion = NikoClipId.ClimbWall;
                        state.ClimbTimer = 0f;
                    }
                }
                return true;
            }

            // 2. Dedicated Ledge Hanging Idle & Lateral Shimmy
            if (state.ClimbMode == NikoClimbMode.Hang)
            {
                state.ClimbHangT += dt;
                state.ClimbIdleTime += dt;
                Vector3 right = WallRight(state.ClimbWallIn);

                float towardDot = 0f;
                float sideIn = 0f;
                if (hasInput)
                {
                    towardDot = Vector3.Dot(dir, state.ClimbWallIn);
                    sideIn = Vector3.Dot(dir, right);
                }
                else
                {
                    hadContinuousFwd = false;
                }

                float lipY = LipY;
                float lipOut = LipOut;

                // Pulling back down a tall cliff (> 2.35m) transitions cleanly into free 4-way wall climb!
                if (hasInput && towardDot < -0.45f && (state.ClimbTopY - state.ClimbBaseY) > 2.35f)
                {
                    Vector3 dropPos = rootTransform.position;
                    dropPos.y = Mathf.Min(dropPos.y, state.ClimbTopY - lipY - 0.08f);
                    setRootPos?.Invoke(dropPos);
                    SelectMotion(NikoClipId.ClimbWallDown, rig);
                    state.ClimbMode = NikoClimbMode.Wall;
                    state.ClimbStage = NikoClimbStage.WallClimb;
                    state.ClimbMoveBlend = 0.25f;
                    state.ClimbShimmyBlend = 0f;
                    return true;
                }

                // Forward input triggers Climb-Up immediately on a fresh press while hanging,
                // or after a brief settle hold when continuously holding forward from the jump/grab.
                if (hasInput && towardDot > 0.35f)
                {
                    state.ClimbHangHoldFwdT += dt;
                    if (!hadContinuousFwd ||
                        (state.ClimbHangT >= config.climbHangSettleSec && state.ClimbHangHoldFwdT >= config.climbHangAutoClimbHoldSec))
                    {
                        return StartClimbUp(rig, rootTransform, dustVfx, CurrentHitFromState(), fromWall: false, fromGrab: false, fromHang: true);
                    }
                }
                else
                {
                    state.ClimbHangHoldFwdT = 0f;
                    if (hasInput && Mathf.Abs(sideIn) > 0.35f) hadContinuousFwd = false;
                }

                // Lateral shimmy along ledge lip
                float movedDist = 0f;
                if (hasInput && Mathf.Abs(sideIn) > 0.35f && towardDot <= 0.35f)
                {
                    float dSide = sideIn * config.climbShimmySpeed * dt;
                    Vector3 prevPos = rootTransform.position;
                    float candX = prevPos.x + right.x * dSide;
                    float candZ = prevPos.z + right.z * dSide;
                    Vector3 probeStart = new Vector3(
                        candX - state.ClimbWallIn.x * 0.32f,
                        state.ClimbBaseY + 0.10f,
                        candZ - state.ClimbWallIn.z * 0.32f);

                    if (probe.ProbeLedge(probeStart, state.ClimbWallIn, out ClimbLedgeHit refreshed, maxDist: 1.50f, minStepH: 0.45f) &&
                        Mathf.Abs(refreshed.TopY - state.ClimbTopY) <= 0.35f)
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
                state.ClimbShimmyBlend = NikoLocoState.Damp(state.ClimbShimmyBlend, shimmying ? 1f : 0f, 12f, dt);
                if (shimmying)
                {
                    SelectMotion(sideIn < 0f ? NikoClipId.ClimbShimmyLeft : NikoClipId.ClimbShimmyRight, rig);
                    AdvancePhase(movedDist, SideStrideMeters);
                }
                else if (state.ClimbMotion == NikoClipId.ClimbShimmyLeft || state.ClimbMotion == NikoClipId.ClimbShimmyRight)
                {
                    SelectMotion(NikoClipId.ClimbHang, rig);
                    state.ClimbIdleTime = 0f;
                }

                state.YawRad = state.ClimbWallYaw;
                state.MoveDir = state.ClimbWallIn;
                state.SpeedMeter = movedDist / Mathf.Max(1e-4f, dt);
                state.ClimbWeight = 1f;
                return true;
            }

            // 3A. Instant Low/Hip-Height Athletic Vault-Mantle
            if (state.ClimbMode == NikoClimbMode.Vault)
            {
                state.ClimbTimer += dt;
                float dur = Mathf.Max(0.10f, state.ClimbDur);
                float norm = Mathf.Clamp01(state.ClimbTimer / dur);
                int lastF = library != null && library.climbVaultLastFrame > 0 ? library.climbVaultLastFrame : 34;
                float fFloat = norm * lastF;
                float uY = NikoAnimationLibrary.SampleCurveByFrame(library?.climbVaultUpCurve, fFloat, norm);
                float uFwd = NikoAnimationLibrary.SampleCurveByFrame(library?.climbVaultFwdCurve, fFloat, norm);

                Vector3 nextPos = new Vector3(
                    Mathf.Lerp(state.ClimbStartPos.x, state.ClimbTopPos.x, uFwd),
                    Mathf.Lerp(state.ClimbStartPos.y, state.ClimbTopPos.y, uY),
                    Mathf.Lerp(state.ClimbStartPos.z, state.ClimbTopPos.z, uFwd));
                setRootPos?.Invoke(nextPos);

                state.YawRad = state.ClimbWallYaw;
                state.MoveDir = state.ClimbWallIn;
                state.ClimbWeight = 1f;
                state.SpeedMeter = hasInput ? (state.ShiftHeld ? config.runSpeed * 0.85f : config.jogSpeed * 0.95f) : 0f;

                bool vaultExitReady = norm >= 1f || (hasInput && norm >= 0.76f);
                if (vaultExitReady)
                {
                    FinishTopOutExit(rig, NikoClipId.ClimbVault, state.ClimbTopPos, hasInput, dir,
                        cooldown: 0.18f, runRatio: 0.85f, jogRatio: 0.95f, gaitMix: 0.75f,
                        blendMove: 0.13f, blendIdle: 0.18f, preserveRunTier: true, setRootPos);
                    return false;
                }
                return true;
            }

            // 3B. Dedicated Lip-Anchored Climb-Up Pull -> Press -> Step-Up -> Grounded Stand-Up
            if (state.ClimbMode == NikoClimbMode.ClimbUp)
            {
                state.ClimbTimer += dt;
                float dur = Mathf.Max(1e-4f, state.ClimbDur);
                float norm = Mathf.Clamp01(state.ClimbTimer / dur);
                float clipDur = ClipDuration(NikoClipId.ClimbUp, 1.541f);
                float clipTime = ClimbUpClipTime(norm, clipDur);

                float clipF = SampleFrameForTime(library?.climbUpRootTimes, clipTime, norm,
                    library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92);
                float uY = NikoAnimationLibrary.SampleCurveByFrame(library?.climbUpCurve, clipF, 1f);
                float uFwd = NikoAnimationLibrary.SampleCurveByFrame(library?.climbFwdCurve, clipF, 1f);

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
                    // Always start at a slower jog speed after climbing up so normal Jog -> Run -> Evolved acceleration takes over smoothly
                    FinishTopOutExit(rig, NikoClipId.ClimbUp, state.ClimbTopPos, hasInput, dir,
                        cooldown: 0.22f, runRatio: 0.72f, jogRatio: 0.72f, gaitMix: 0f,
                        blendMove: 0.16f, blendIdle: 0.22f, preserveRunTier: false, setRootPos);
                    return false;
                }
                return true;
            }

            // 4. Free 4-Way Wall-Climb Mode with Locked Idle Holds & Summit Climb-Up
            Vector3 wallRight = WallRight(state.ClimbWallIn);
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

            if (attemptingMove)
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
                    return StartClimbUp(rig, rootTransform, dustVfx, hasRefreshed ? refreshedWall : CurrentHitFromState(), fromWall: true);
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
                state.ClimbMode = NikoClimbMode.None;
                state.ClimbStage = NikoClimbStage.None;
                state.ClimbWeight = 0f;
                state.ClimbLookWeight = 0f;
                state.ClimbCooldownT = 0.30f;
                state.Falling = false;
                state.Airborne = false;
                state.VelY = 0f;
                state.SpeedMeter = 0f;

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
                    SelectMotion(wallSideTravel < 0f ? NikoClipId.ClimbWallLeft : NikoClipId.ClimbWallRight, rig);
                    AdvancePhase(Mathf.Abs(wallSideTravel), SideStrideMeters);
                }
                else
                {
                    SelectMotion(actualDelta.y < 0f ? NikoClipId.ClimbWallDown : NikoClipId.ClimbWall, rig);
                    float dist = Mathf.Min(Mathf.Abs(actualDelta.y), dt * config.climbSpeedUp / 0.65f);
                    AdvancePhase(dist, WallStrideMeters);
                }
            }

            state.ClimbMoveBlend = NikoLocoState.Damp(state.ClimbMoveBlend, movingOnWall ? 1f : 0f, 12f, dt);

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

        private void FinishTopOutExit(
            NikoRigController rig,
            NikoClipId exitClipId,
            Vector3 topPos,
            bool hasInput,
            Vector3 dir,
            float cooldown,
            float runRatio,
            float jogRatio,
            float gaitMix,
            float blendMove,
            float blendIdle,
            bool preserveRunTier,
            Action<Vector3> setRootPos)
        {
            setRootPos?.Invoke(topPos);

            state.Climbing = false;
            state.ClimbMode = NikoClimbMode.None;
            state.ClimbStage = NikoClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbCooldownT = cooldown;
            state.VelY = 0f;
            state.Airborne = false;
            state.Falling = false;

            bool enterRunDirectly = preserveRunTier && hasInput && state.ShiftHeld;
            if (enterRunDirectly)
            {
                state.Walk = 1f;
                state.MoveDir = dir;
                state.YawRad = Mathf.Atan2(dir.x, dir.z);
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = NikoGaitTier.Run;
                state.GaitMix = gaitMix;
                state.SpeedMeter = Mathf.Max(config.runSpeed * runRatio, config.jogSpeed * 1.20f);
            }
            else if (hasInput)
            {
                state.Walk = 1f;
                state.MoveDir = dir;
                state.YawRad = Mathf.Atan2(dir.x, dir.z);
                ResetGaitToJog(config.jogSpeed * jogRatio);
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
                    if (enterRunDirectly && library != null && library.run != null)
                    {
                        float p = poseInertia.MatchClipPhase(library, NikoClipId.Run, tempMatchQuats);
                        strideClock?.SyncStridesFrom(NikoGaitTier.Run, p);
                    }
                    else if (library != null && library.jog != null)
                    {
                        float p = poseInertia.MatchClipPhase(library, NikoClipId.Jog, tempMatchQuats);
                        strideClock?.SyncStridesFrom(NikoGaitTier.Jog, p);
                    }
                }
                else if (!poseInertia.CaptureClipEnd(library, exitClipId) && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                }

                poseInertia.Play("climb-out", hasInput ? blendMove : blendIdle);
            }

            DevLog.Action("Climb", "TopOutExit", $"clip={exitClipId} moving={hasInput} tier={state.GaitTier} speed={state.SpeedMeter:F2}");
        }

        private void SelectMotion(NikoClipId nextMotion, NikoRigController rig)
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

        private static void SpawnClimbDust(NikoFootDustVfx dustVfx, Vector3 pos, Vector3 dir, float intensity)
        {
            if (dustVfx != null)
            {
                dustVfx.SpawnBurst(pos, NikoDustBurstKind.Land, dir, intensity);
            }
        }
    }
}
