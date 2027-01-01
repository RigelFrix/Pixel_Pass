using System;
using System.Collections.Generic;
using EtherealStar.Character;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Independent ledge-hanging controller owning the ledge-hang lifecycle:
    /// - Valid ledge-grab attachment and grab-to-hang settle (<see cref="LedgeHangStage.Grab"/>)
    /// - Stable hanging idle and horizontal left/right shimmy (<see cref="LedgeHangStage.Hang"/>)
    ///   driven strictly by directional input alone (never auto-triggering pull-up)
    /// - Intentional 180-degree Ledge Push-Off Jump (<see cref="LedgeHangStage.PushOff"/>) via
    ///   Space + clear camera-relative direction away from the wall
    /// - Intentional Pull-Up onto the ledge deck (<see cref="LedgeHangStage.PullUp"/>) via
    ///   neutral Space (hanging idle) or Space + clear camera-relative direction toward the platform,
    ///   exiting via Jog -&gt; Run -&gt; Evolved
    /// - Explicit drop-off (R / X) into falling or grounded locomotion.
    ///
    /// Architectural boundary:
    /// - Completely independent of vertical wall climbing (<see cref="ClimbTraversalController"/>)
    ///   and low-obstacle vaulting (<see cref="LedgeVaultController"/>).
    /// - Directional input alone ONLY shimmies or idles; neutral Space or Space + toward triggers Pull-Up
    ///   when <see cref="CharacterLocomotionConfig.enableLedgePullUp"/> is on; Space + away triggers 180-deg Push-Off;
    ///   purely lateral or ambiguous diagonal Space presses are ignored cleanly.
    /// - Short walls (&lt; lipOffsetY + 0.02m) are rejected so overhead hang never clamps hands above the floor.
    /// </summary>
    public readonly struct LedgeHangInputClassification
    {
        public readonly LedgeHangIntent Intent;
        public readonly float TowardDot;
        public readonly float SideDot;
        public readonly float AwayDot;
        public readonly float ShimmySpeedFactor;

        public LedgeHangInputClassification(
            LedgeHangIntent intent,
            float towardDot,
            float sideDot,
            float awayDot,
            float shimmySpeedFactor)
        {
            Intent = intent;
            TowardDot = towardDot;
            SideDot = sideDot;
            AwayDot = awayDot;
            ShimmySpeedFactor = shimmySpeedFactor;
        }
    }

    public sealed class LedgeHangController
    {
        private const float PullUpEntryBlend = 0.18f;
        private const float PushOffReleaseNorm = 0.14f;
        private const float GrabToHangBlend = 0.22f;
        private const float ShimmySettleDur = 0.22f;

        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig config;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly ClimbSurfaceProbe probe;
        private readonly MoveLandingController landingLoco;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        private struct CornerTransitionState
        {
            public bool Active;
            public bool IsInner;
            public int SideSign;
            public float Progress;
            public float ArcLength;
            public float LipOut;
            public float ExitLead;
            public Vector3 CornerVertex;
            public Vector3 StartWallIn;
            public Vector3 EndWallIn;
            public Vector3 StartPos;
            public Vector3 StartLip;
            public float StartTopY;
            public float EndTopY;
            public float StartBaseY;
            public float EndBaseY;
            public float EndTopLandingInset;
        }

        private Vector3 grabTargetPos;
        private Vector3 pullUpEntryOffset;
        private float pullUpEntryBlend = PullUpEntryBlend;
        private Vector3 pushOffOriginWallIn;
        private Vector3 pushOffOriginLipPos;
        private float grabStartYaw;
        private bool pushOffLaunched;
        private int activeShimmySign;
        private float shimmyGraceT;
        private bool leftHasInnerCorner;
        private bool rightHasInnerCorner;
        private bool lastFrameShimmyActive;
        private float shimmySettleStartBlend;
        private float shimmySettleT;
        private bool spacePressedDuringHang;
        private CornerTransitionState corner;

        public LedgeHangController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig locoConfig,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            ClimbSurfaceProbe surfaceProbe,
            CharacterStrideClock clock = null,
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

        private float ClipDuration(CharacterClipId id, float fallback)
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
            return CharacterAnimationLibrary.SampleCurve(library != null ? library.ledgePushOffYawCurve : null, norm, fallback);
        }

        public CharacterClipId ActivePushOffClipId()
        {
            if (state.LedgePushOffMirror && library != null && library.ledgePushOffMirror != null)
            {
                return CharacterClipId.LedgePushOffMirror;
            }
            if (library != null && library.ledgePushOff != null)
            {
                return CharacterClipId.LedgePushOff;
            }
            return state.LedgePushOffMirror ? CharacterClipId.JumpWalkMirror : CharacterClipId.JumpWalk;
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
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            Vector3 approachDir,
            bool fromJump,
            bool fromFall,
            bool fromGround)
        {
            if (!config.enableLedgeHang || !state.ActiveCapabilities.canLedgeHang || state.IsInTraversal || state.LedgeHangCooldownT > 0f || probe == null || rootTransform == null)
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
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            in ClimbLedgeHit hit)
        {
            if (!state.ActiveCapabilities.canLedgeHang)
            {
                return false;
            }

            float lipY = LipY;
            if (hit.TopY - hit.BaseY < lipY + 0.02f)
            {
                return false;
            }

            bool wasAirborne = state.Jumping || state.Falling || state.Airborne || state.IsLedgePushingOff;
            float entryYaw = CharacterLocomotionState.WrapYawRad(state.YawRad);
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
            state.LedgeHangStage = LedgeHangStage.Grab;
            state.LedgeHangIntent = LedgeHangIntent.Idle;
            state.LedgeHangMotion = CharacterClipId.ClimbGrab;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = ClipDuration(CharacterClipId.ClimbGrab, 0.5667f) / animScale;
            state.LedgeHangWeight = 1f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangIdleTime = 0f;
            state.LedgeHangShimmyPhase = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgePullUpStartTime = 0f;
            state.LedgeStartPos = rootTransform.position;
            state.ClimbLookWeight = 0f;
            pushOffLaunched = false;
            activeShimmySign = 0;
            shimmyGraceT = 0f;
            spacePressedDuringHang = false;
            ResetCornerState();
            ResetLedgeBoundaryState();

            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", 0.21f);
            SpawnLedgeDust(dustVfx, new Vector3(hit.LipX, hit.TopY, hit.LipZ), hit.WallOut, wasAirborne ? 0.62f : 0.42f);
            DevLog.Action("LedgeHang", "Grab", $"dy={dy:F2} topY={hit.TopY:F2} baseY={hit.BaseY:F2} obsH={hit.Height:F2}");
            return true;
        }

        /// <summary>
        /// Pure geometric classifier mapping camera-relative horizontal input into the actual
        /// ledge basis (<paramref name="wallIn"/>, <see cref="ClimbSurfaceProbe.WallRight"/>).
        /// Independent of camera yaw and world axes:
        /// - Prioritizes lateral shimmy across a wide band along the ledge so rotated/isometric
        ///   cameras and slight diagonals never accidentally trigger Pull-Up.
        /// - Requires clear directional intent toward the ledge top surface for Pull-Up, with
        ///   stricter angular hysteresis while actively shimmying so minor camera rotations do
        ///   not flip a shimmy into a pull-up.
        /// - Reserves a clean straight-away cone for Away (hang idle / 180-degree push-off prep).
        /// </summary>
        public static LedgeHangInputClassification ClassifyHangInput(
            Vector3 cameraRelativeInput,
            Vector3 wallIn,
            bool wasShimmying,
            int activeShimmySign,
            CharacterLocomotionConfig cfg)
        {
            float deadzone = cfg != null ? Mathf.Clamp(cfg.ledgeHangInputDeadzone, 0.05f, 0.50f) : 0.20f;
            Vector3 flat = new Vector3(cameraRelativeInput.x, 0f, cameraRelativeInput.z);
            float mag = flat.magnitude;
            if (mag < deadzone)
            {
                return new LedgeHangInputClassification(LedgeHangIntent.Idle, 0f, 0f, 0f, 0f);
            }

            Vector3 dir = flat / mag;
            Vector3 wIn = new Vector3(wallIn.x, 0f, wallIn.z);
            wIn = wIn.sqrMagnitude > 1e-6f ? wIn.normalized : Vector3.forward;
            Vector3 wRight = ClimbSurfaceProbe.WallRight(wIn);

            float toward = Vector3.Dot(dir, wIn);
            float side = Vector3.Dot(dir, wRight);
            float away = -toward;
            float absSide = Mathf.Abs(side);

            float pullEnterDot = cfg != null ? Mathf.Clamp(cfg.ledgePullUpTowardDot, 0.55f, 0.95f) : 0.78f;
            float pullFromShimmyDot = cfg != null ? Mathf.Clamp(cfg.ledgePullUpFromShimmyDot, pullEnterDot, 0.97f) : 0.86f;
            float pullDot = wasShimmying ? pullFromShimmyDot : pullEnterDot;

            float sideEnterDot = cfg != null ? Mathf.Clamp(cfg.ledgeShimmySideEnterDot, 0.15f, 0.60f) : 0.32f;
            float sideExitDot = cfg != null ? Mathf.Clamp(cfg.ledgeShimmySideExitDot, 0.10f, sideEnterDot) : 0.22f;
            float sideThresh = wasShimmying ? sideExitDot : sideEnterDot;

            float awayIdleDot = cfg != null ? Mathf.Clamp(cfg.ledgeAwayIdleDot, 0.60f, 0.95f) : 0.82f;

            // 1. Deliberate Pull-Up cone strictly toward the top surface (dominates lateral component)
            if (toward >= pullDot && toward > absSide * 1.25f)
            {
                return new LedgeHangInputClassification(LedgeHangIntent.PullUp, toward, side, away, 0f);
            }

            // 2. Straight-away cone reserved for neutral hang / 180-degree push-off preparation
            if (away >= awayIdleDot && away > absSide * 1.25f)
            {
                return new LedgeHangInputClassification(LedgeHangIntent.Away, toward, side, away, 0f);
            }

            // 3. Wide lateral shimmy sector (left/right along the actual ledge tangent)
            if (absSide >= sideThresh)
            {
                int sign = side < 0f ? -1 : 1;
                float speedScale = Mathf.Clamp(absSide / 0.7071f, 0.45f, 1.0f) * Mathf.Clamp01(mag);
                LedgeHangIntent intent = sign < 0 ? LedgeHangIntent.ShimmyLeft : LedgeHangIntent.ShimmyRight;
                return new LedgeHangInputClassification(intent, toward, side, away, sign * speedScale);
            }

            // 4. Narrow hysteresis hold if already shimmying right near sector edge
            if (wasShimmying && activeShimmySign != 0 && absSide >= sideExitDot * 0.75f && toward < pullDot && away < awayIdleDot)
            {
                int sign = side < 0f ? -1 : (side > 0f ? 1 : activeShimmySign);
                float speedScale = Mathf.Clamp(absSide / 0.7071f, 0.40f, 1.0f) * Mathf.Clamp01(mag);
                LedgeHangIntent intent = sign < 0 ? LedgeHangIntent.ShimmyLeft : LedgeHangIntent.ShimmyRight;
                return new LedgeHangInputClassification(intent, toward, side, away, sign * speedScale);
            }

            return new LedgeHangInputClassification(LedgeHangIntent.Idle, toward, side, away, 0f);
        }

        /// <summary>
        /// Pure geometric classifier for explicit Spacebar-driven hanging actions using camera-relative
        /// directional input resolved against the actual ledge orientation (<paramref name="wallIn"/>):
        /// - Clear direction away from the ledge -> <see cref="LedgeHangIntent.Away"/> (180-deg Push-Off).
        /// - Neutral (no direction), Forward, Forward + Left/Right, or lateral non-away shimmy input
        ///   (including isometric W+D / W+A along rotated walls) -> <see cref="LedgeHangIntent.PullUp"/>.
        /// - Ambiguous away-diagonals -> <see cref="LedgeHangIntent.Idle"/> (no action triggered).
        /// </summary>
        public static LedgeHangIntent ClassifyJumpAction(
            Vector3 cameraRelativeInput,
            Vector3 wallIn,
            CharacterLocomotionConfig cfg)
        {
            float deadzone = cfg != null ? Mathf.Clamp(cfg.ledgeHangInputDeadzone, 0.05f, 0.50f) : 0.20f;
            Vector3 flat = new Vector3(cameraRelativeInput.x, 0f, cameraRelativeInput.z);
            if (flat.sqrMagnitude < deadzone * deadzone)
            {
                return LedgeHangIntent.PullUp;
            }

            Vector3 dir = flat.normalized;
            Vector3 wIn = new Vector3(wallIn.x, 0f, wallIn.z);
            wIn = wIn.sqrMagnitude > 1e-6f ? wIn.normalized : Vector3.forward;
            Vector3 wRight = ClimbSurfaceProbe.WallRight(wIn);

            float toward = Vector3.Dot(dir, wIn);
            float away = -toward;
            float absSide = Mathf.Abs(Vector3.Dot(dir, wRight));

            // 1. Clear outward direction + Space -> 180-degree Ledge Push-Off
            float pushDot = cfg != null ? Mathf.Clamp(cfg.ledgePushOffOutDot, 0.55f, 0.90f) : 0.60f;
            if (away >= pushDot && away > absSide * 1.10f)
            {
                return LedgeHangIntent.Away;
            }

            // 2. Forward, Forward + Left/Right, or non-away lateral input + Space -> Ledge Pull-Up
            //    Default -0.15 ensures isometric W+D / W+A on 45-deg rotated cameras (which can project
            //    to toward = 0.0 along a cardinal wall) pull up reliably while rejecting away-diagonals.
            float pullDot = cfg != null ? Mathf.Clamp(cfg.ledgeJumpPullUpTowardDot, -0.35f, 0.55f) : -0.15f;
            if (toward >= pullDot)
            {
                return LedgeHangIntent.PullUp;
            }

            // Ambiguous away-diagonal -> remain hanging safely
            return LedgeHangIntent.Idle;
        }

        /// <summary>
        /// Evaluates Spacebar (Jump) press while hanging using actual ledge orientation and camera-relative input:
        /// - Neutral Space (hanging idle), Space + Forward, or Space + Left/Right + Forward (when
        ///   <see cref="CharacterLocomotionConfig.enableLedgePullUp"/> is on): triggers Pull-Up from the character's
        ///   actual position along the ledge.
        /// - Space + clear direction away from the ledge: triggers the 180-degree Ledge Push-Off Jump.
        /// - Purely lateral Space, ambiguous away-diagonals, incomplete grab catch, or mid-corner wrap:
        ///   ignored cleanly on press; holding Space while adding Forward later is handled live in Step.
        /// - Already pushing off or pulling up: ignored cleanly (prevents repeat triggers when spamming Space).
        /// </summary>
        public bool OnJumpPressed(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            Vector3 cameraRelativeInput)
        {
            if (!state.LedgeHanging || rootTransform == null) return false;

            if (state.LedgeHangStage == LedgeHangStage.PushOff || state.LedgeHangStage == LedgeHangStage.PullUp)
            {
                return true;
            }

            // Record that Space was intentionally pressed while hanging (distinct from holding Space
            // during the jump that originally grabbed the ledge) so holding Space + Forward works seamlessly.
            spacePressedDuringHang = true;

            if (state.LedgeHangStage == LedgeHangStage.Grab && !IsGrabCatchComplete())
            {
                return false;
            }

            if (corner.Active)
            {
                return false;
            }

            Vector3 wallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : WallForwardFallback();
            Vector3 wallOut = state.LedgeWallOut.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallOut.x, 0f, state.LedgeWallOut.z).normalized
                : -wallIn;

            LedgeHangIntent jumpAction = ClassifyJumpAction(cameraRelativeInput, wallIn, config);
            if (jumpAction == LedgeHangIntent.Away)
            {
                if (!state.ActiveCapabilities.canLedgePushOff || !state.ActiveCapabilities.canWallJump)
                {
                    return false;
                }
                Vector3 flatIn = new Vector3(cameraRelativeInput.x, 0f, cameraRelativeInput.z).normalized;
                return StartPushOff(rig, rootTransform, dustVfx, flatIn, wallOut);
            }

            if (jumpAction == LedgeHangIntent.PullUp && config.enableLedgePullUp && state.ActiveCapabilities.canLedgePullUp)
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
            CharacterRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            MoveJumpController.FloorProbeFunc probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<Vector3> setRootPos,
            Action<float> snapRootY,
            bool jumpHeld = false)
        {
            if (!state.LedgeHanging || rootTransform == null)
            {
                return false;
            }

            // Clear held-Space flag the instant Space is released (zero delayed input queues)
            if (!jumpHeld)
            {
                spacePressedDuringHang = false;
            }

            Vector3 dir = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = dir.sqrMagnitude > 0.0001f;
            if (hasInput) dir.Normalize();

            // 1. Grab-to-Hang settle transition
            if (state.LedgeHangStage == LedgeHangStage.Grab)
            {
                state.LedgeHangTimer += dt;
                float dur = Mathf.Max(0.04f, state.LedgeHangDur);
                float norm = Mathf.Clamp01(state.LedgeHangTimer / dur);
                float alignDur = GrabAlignDuration();
                float alignNorm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.03f, alignDur));
                float alignEase = alignNorm * alignNorm * (3f - 2f * alignNorm);

                float sag = alignNorm < 1f ? -0.015f * Mathf.Sin(alignEase * Mathf.PI) : 0f;
                Vector3 pos = Vector3.Lerp(state.LedgeStartPos, grabTargetPos, alignEase);
                pos.y += sag;
                setRootPos?.Invoke(pos);

                state.ClimbLookWeight = 0f;
                float yawDelta = CharacterLocomotionState.WrapYawRad(state.LedgeWallYaw - grabStartYaw);
                state.YawRad = CharacterLocomotionState.WrapYawRad(grabStartYaw + yawDelta * alignEase);
                state.MoveDir = state.LedgeWallIn;
                state.LedgeHangWeight = 1f;
                state.SpeedMeter = 0f;

                if (norm >= 1f)
                {
                    // Bridge ClimbGrab[-1] cleanly into phase-matched ClimbHang via PoseInertia so
                    // arm/leg differences (~15-35 deg) settle continuously while hand IK ramps in.
                    float matchedIdleTime = 0f;
                    if (poseInertia != null)
                    {
                        bool captured = false;
                        if (rig != null)
                        {
                            poseInertia.CaptureLive(rig);
                            captured = poseInertia.SnapshotQuats.Count >= 8;
                            poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                            float matchedPhase = poseInertia.MatchClipPhase(library, CharacterClipId.ClimbHang, tempMatchQuats);
                            matchedIdleTime = matchedPhase * ClipDuration(CharacterClipId.ClimbHang, 2.4f);
                        }
                        if (!captured)
                        {
                            poseInertia.CaptureClipEnd(library, CharacterClipId.ClimbGrab);
                        }
                        poseInertia.Play("climb-in", GrabToHangBlend);
                    }

                    state.LedgeHangStage = LedgeHangStage.Hang;
                    state.LedgeHangIntent = LedgeHangIntent.Idle;
                    state.LedgeHangMotion = CharacterClipId.ClimbHang;
                    state.LedgeHangTimer = 0f;
                    state.LedgeHangT = 0f;
                    state.LedgeHangHoldFwdT = 0f;
                    state.LedgeHangIdleTime = matchedIdleTime;
                    state.LedgeHangShimmyBlend = 0f;
                    activeShimmySign = 0;
                    shimmyGraceT = 0f;
                    lastFrameShimmyActive = false;
                    shimmySettleStartBlend = 0f;
                    shimmySettleT = 0f;
                    ResetCornerState();
                    RefreshLedgeBoundaries(rootTransform.position, ClimbSurfaceProbe.WallRight(state.LedgeWallIn), LipY, LipOut);
                    DevLog.Event("LedgeHang", "Settled", $"topY={state.LedgeTopY:F2} idleT={matchedIdleTime:F2}");
                }
                return true;
            }

            // 2. 180-Degree Ledge Push-Off Jump (synchronized pose, 180-deg yaw curve, ballistic launch & handoff)
            if (state.LedgeHangStage == LedgeHangStage.PushOff)
            {
                return StepPushOff(rig, rootTransform, cameraImpulse, dustVfx, dt, dir, hasInput, probeFloor, moveRoot, snapRootY);
            }

            // 3. Optional config-gated PullUp onto the ledge deck
            if (state.LedgeHangStage == LedgeHangStage.PullUp)
            {
                return StepPullUp(rig, dt, dir, hasInput, setRootPos);
            }

            // 4. Stable Hanging Idle, Curved/Flat Lateral Shimmy & Continuous Corner Traversal
            state.LedgeHangT += dt;
            state.LedgeHangIdleTime += dt;

            float lipY = LipY;
            float lipOut = LipOut;

            if (corner.Active)
            {
                return StepCornerTransition(rig, rootTransform, dt, liveInput, lipY, setRootPos);
            }

            Vector3 right = ClimbSurfaceProbe.WallRight(state.LedgeWallIn);
            RefreshLedgeBoundaries(rootTransform.position, right, lipY, lipOut);

            // Allow holding Space (pressed while hanging) together with Forward or Left/Right + Forward
            // to initiate Pull-Up seamlessly from either stationary hanging or active shimmying.
            if (jumpHeld && spacePressedDuringHang && config.enableLedgePullUp &&
                ClassifyJumpAction(liveInput, state.LedgeWallIn, config) == LedgeHangIntent.PullUp)
            {
                return StartPullUp(rig, rootTransform);
            }

            bool wasShimmying = activeShimmySign != 0 || shimmyGraceT > 0f;
            LedgeHangInputClassification cls = ClassifyHangInput(
                liveInput, state.LedgeWallIn, wasShimmying, activeShimmySign, config);
            state.LedgeHangIntent = cls.Intent;
            // Directional input alone never initiates Pull-Up; explicit Space + toward-platform is required.
            state.LedgeHangHoldFwdT = 0f;

            float movedDist = 0f;
            float phaseDist = 0f;
            bool blockedByEndpoint = false;
            bool wantsShimmy = cls.Intent == LedgeHangIntent.ShimmyLeft || cls.Intent == LedgeHangIntent.ShimmyRight;

            // Lateral shimmy takes priority across the wide sideways sector along the actual ledge geometry
            if (wantsShimmy && probe != null)
            {
                int sideSign = cls.Intent == LedgeHangIntent.ShimmyLeft ? -1 : 1;
                Vector3 sideDir = right * sideSign;
                float dSide = cls.ShimmySpeedFactor * config.climbShimmySpeed * dt;
                float absDSide = Mathf.Abs(dSide);

                // Clamp lateral travel at genuine ledge endpoints (where no connected corner exists)
                // so Niko never moves into an invalid hanging position or plays a treadmill shimmy against empty air.
                float sideExtent = sideSign < 0 ? state.LedgeLeftExtent : state.LedgeRightExtent;
                bool sideHasCorner = sideSign < 0 ? state.LedgeLeftHasCorner : state.LedgeRightHasCorner;
                if (!sideHasCorner && sideExtent < 0.45f)
                {
                    float minMargin = Mathf.Clamp(config.ledgeEndpointMinCenterMargin, 0.02f, 0.25f);
                    float remaining = sideExtent - minMargin;
                    if (remaining <= 0.005f)
                    {
                        blockedByEndpoint = true;
                        dSide = 0f;
                        absDSide = 0f;
                    }
                    else if (absDSide > remaining)
                    {
                        dSide = sideSign * remaining;
                        absDSide = remaining;
                    }
                }

                // 4a. Detect sharp concave (inner) corner directly blocking sideways movement
                if (!blockedByEndpoint && TryDetectInnerCorner(rootTransform.position, sideSign, sideDir, lipY, lipOut, out CornerTransitionState innerCorner))
                {
                    BeginCornerTransition(innerCorner);
                    return StepCornerTransition(rig, rootTransform, dt, liveInput, lipY, setRootPos);
                }

                // 4b. Normal flat or gently curved ledge step (bounded rotation & displacement; no acceleration spikes!)
                bool sharpNormalKink = false;
                bool stepped = !blockedByEndpoint && TryStepShimmy(rootTransform.position, right, dSide, dt, lipY, lipOut, allowKinkStep: false, setRootPos, out movedDist, out phaseDist, out sharpNormalKink);
                if (!blockedByEndpoint && !stepped && !sharpNormalKink)
                {
                    stepped = TryStepShimmy(rootTransform.position, right, dSide * 0.5f, dt, lipY, lipOut, allowKinkStep: false, setRootPos, out movedDist, out phaseDist, out sharpNormalKink);
                }

                // 4c. Sharp convex (outer) corner detection when reaching a cube/platform corner or steep normal kink
                if (!blockedByEndpoint && !stepped && TryDetectOuterCorner(rootTransform.position, sideSign, sideDir, lipY, lipOut, out CornerTransitionState outerCorner))
                {
                    BeginCornerTransition(outerCorner);
                    return StepCornerTransition(rig, rootTransform, dt, liveInput, lipY, setRootPos);
                }

                // 4d. If a steep normal gradient occurred (e.g., grabbed near a corner or just exited one)
                //     and there is NO outer corner ahead, allow bounded-turn shimmy so movement never deadlocks!
                if (!blockedByEndpoint && !stepped && sharpNormalKink)
                {
                    stepped = TryStepShimmy(rootTransform.position, right, dSide, dt, lipY, lipOut, allowKinkStep: true, setRootPos, out movedDist, out phaseDist, out _);
                }

                if (stepped)
                {
                    CharacterClipId wantClip = sideSign < 0 ? CharacterClipId.ClimbShimmyLeft : CharacterClipId.ClimbShimmyRight;
                    if (state.LedgeHangShimmyClip != wantClip && state.LedgeHangShimmyBlend > 0.25f)
                    {
                        poseInertia?.CaptureLive(rig);
                        poseInertia?.Play("climb-in", 0.14f);
                    }
                    state.LedgeHangShimmyClip = wantClip;
                    state.LedgeHangMotion = wantClip;
                    activeShimmySign = sideSign;
                    shimmyGraceT = Mathf.Max(0.02f, config.ledgeShimmyReleaseGraceSec);
                    float clampedPhaseDist = Mathf.Min(phaseDist, Mathf.Max(0.001f, absDSide * 1.15f));
                    AdvanceShimmyPhase(clampedPhaseDist, SideStrideMeters);

                    // Keep endpoint extents synchronized with the newly stepped root position on the same frame
                    RefreshLedgeBoundaries(rootTransform.position, ClimbSurfaceProbe.WallRight(state.LedgeWallIn), lipY, lipOut);
                }
            }

            bool movedThisFrame = movedDist > 0.0025f;
            if (!movedThisFrame)
            {
                // Release input / switching to PullUp or Away / hitting a genuine ledge endpoint returns
                // cleanly toward hanging idle; brief grace only smooths single-frame mid-wall probe blips.
                shimmyGraceT = (wantsShimmy && !blockedByEndpoint) ? Mathf.Max(0f, shimmyGraceT - dt) : 0f;
                if (shimmyGraceT <= 0f)
                {
                    activeShimmySign = 0;
                    state.LedgeHangMotion = CharacterClipId.ClimbHang;
                }
            }

            bool wasShimmyActive = lastFrameShimmyActive;
            bool shimmyActive = movedThisFrame || shimmyGraceT > 0f;
            lastFrameShimmyActive = shimmyActive;

            if (shimmyActive)
            {
                shimmySettleStartBlend = 0f;
                shimmySettleT = 0f;
                state.LedgeHangShimmyBlend = CharacterLocomotionState.Damp(state.LedgeHangShimmyBlend, 1f, 14f, dt);
            }
            else
            {
                // When stopping shimmy, phase-match the destination hanging idle clip once and ease
                // out along a smooth S-curve while gently completing any mid-stride hand plant to
                // the nearest double-support phase (0.0 or 0.5) so arms & legs never snap!
                if (wasShimmyActive && state.LedgeHangShimmyBlend > 0.01f)
                {
                    shimmySettleStartBlend = state.LedgeHangShimmyBlend;
                    shimmySettleT = 0f;

                    if (poseInertia != null && rig != null)
                    {
                        CharacterClipId targetIdleClip = state.LedgeRightReleaseWeight >= 0.5f
                            ? CharacterClipId.ClimbHangOneHandL
                            : (state.LedgeLeftReleaseWeight >= 0.5f ? CharacterClipId.ClimbHangOneHandR : CharacterClipId.ClimbHang);
                        poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                        float matchedPhase = poseInertia.MatchClipPhase(library, targetIdleClip, tempMatchQuats);
                        state.LedgeHangIdleTime = matchedPhase * ClipDuration(targetIdleClip, 2.4f);
                    }
                }

                if (state.LedgeHangShimmyBlend > 0f)
                {
                    if (shimmySettleStartBlend <= 0.005f)
                    {
                        shimmySettleStartBlend = state.LedgeHangShimmyBlend;
                        shimmySettleT = 0f;
                    }

                    shimmySettleT += dt;
                    float settleU = Mathf.Clamp01(shimmySettleT / ShimmySettleDur);
                    state.LedgeHangShimmyBlend = shimmySettleStartBlend * (1f - SmoothStep01(settleU));

                    // Glide shimmy phase cleanly toward the nearest planted two-hand phase (0.0 or 0.5)
                    float p = state.LedgeHangShimmyPhase;
                    float targetPlant = p < 0.25f ? 0f : (p < 0.75f ? 0.5f : 1f);
                    float phaseDelta = targetPlant - p;
                    float maxPhaseStep = (dt / Mathf.Max(0.15f, ClipDuration(state.LedgeHangShimmyClip, 1.0667f))) * 1.15f;
                    float nextP = Mathf.Abs(phaseDelta) <= maxPhaseStep
                        ? targetPlant
                        : p + Mathf.Sign(phaseDelta) * maxPhaseStep;
                    state.LedgeHangShimmyPhase = ((nextP % 1f) + 1f) % 1f;

                    if (settleU >= 1f || state.LedgeHangShimmyBlend < 0.005f)
                    {
                        state.LedgeHangShimmyBlend = 0f;
                        shimmySettleStartBlend = 0f;
                        shimmySettleT = 0f;
                    }
                }
            }

            // Drive authored one-handed release weights smoothly from physical ledge boundaries so the
            // PlayableGraph owns the full release/idle pose and hand IK cleanly yields to it.
            int activeShimmySideSign = (wantsShimmy && !blockedByEndpoint)
                ? (cls.Intent == LedgeHangIntent.ShimmyLeft ? -1 : 1)
                : 0;
            UpdateOneHandReleaseWeights(dt, inCorner: false, activeShimmySideSign);

            if (!shimmyActive)
            {
                if (state.LedgeRightReleaseWeight >= 0.5f) state.LedgeHangMotion = CharacterClipId.ClimbHangOneHandL;
                else if (state.LedgeLeftReleaseWeight >= 0.5f) state.LedgeHangMotion = CharacterClipId.ClimbHangOneHandR;
                else state.LedgeHangMotion = CharacterClipId.ClimbHang;
            }

            state.YawRad = state.LedgeWallYaw;
            state.MoveDir = state.LedgeWallIn;
            state.SpeedMeter = movedDist / Mathf.Max(1e-4f, dt);
            state.LedgeHangWeight = 1f;
            return true;
        }

        /// <summary>
        /// Intersects two horizontal ledge edge lines defined by lip points (<paramref name="p1"/>, <paramref name="p2"/>)
        /// and unit inward normals (<paramref name="n1"/>, <paramref name="n2"/>) in XZ space.
        /// </summary>
        public static bool TryIntersectEdgeLinesXZ(
            Vector3 p1,
            Vector3 n1,
            Vector3 p2,
            Vector3 n2,
            out Vector3 cornerXZ)
        {
            float det = n1.x * n2.z - n1.z * n2.x;
            if (Mathf.Abs(det) < 0.20f)
            {
                cornerXZ = Vector3.zero;
                return false;
            }

            float c1 = p1.x * n1.x + p1.z * n1.z;
            float c2 = p2.x * n2.x + p2.z * n2.z;
            float cx = (c1 * n2.z - c2 * n1.z) / det;
            float cz = (n1.x * c2 - n2.x * c1) / det;
            cornerXZ = new Vector3(cx, 0f, cz);
            return true;
        }

        private bool TryStepShimmy(
            Vector3 prevPos,
            Vector3 right,
            float dSide,
            float dt,
            float lipY,
            float lipOut,
            bool allowKinkStep,
            Action<Vector3> setRootPos,
            out float movedDist,
            out float phaseDist,
            out bool sharpNormalKink)
        {
            movedDist = 0f;
            phaseDist = 0f;
            sharpNormalKink = false;
            if (Mathf.Abs(dSide) < 1e-5f) return false;

            float candX = prevPos.x + right.x * dSide;
            float candZ = prevPos.z + right.z * dSide;
            Vector3 probeStart = new Vector3(
                candX - state.LedgeWallIn.x * 0.32f,
                state.LedgeBaseY + 0.10f,
                candZ - state.LedgeWallIn.z * 0.32f);

            if (!probe.ProbeLedge(probeStart, state.LedgeWallIn, out ClimbLedgeHit refreshed, maxDist: 1.50f, minStepH: 0.45f) ||
                Mathf.Abs(refreshed.TopY - state.LedgeTopY) > 0.35f ||
                refreshed.TopY - refreshed.BaseY < lipY + 0.02f)
            {
                return false;
            }

            // Detect sudden corner normal jump (e.g., 8-ray probe grazing a sharp 90-deg cube corner)
            // so we try continuous circular corner traversal first; if no corner exists ahead,
            // allowKinkStep permits bounded-turn movement so shimmy never deadlocks near corners.
            Vector3 curWallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : WallForwardFallback();
            Vector3 refWallIn = new Vector3(refreshed.WallIn.x, 0f, refreshed.WallIn.z).normalized;
            float normalAngleDeg = Vector3.Angle(curWallIn, refWallIn);
            if (!allowKinkStep && normalAngleDeg > 22f)
            {
                sharpNormalKink = true;
                return false;
            }

            // On curved ledges, bound per-frame angular turn rate so facing & lip offset transition smoothly
            float maxTurnDeg = Mathf.Max(60f, config.ledgeCurveMaxTurnDegPerSec) * dt;
            Vector3 smoothWallIn = normalAngleDeg > maxTurnDeg && normalAngleDeg > 1e-3f
                ? SlerpHorizontal(curWallIn, refWallIn, maxTurnDeg / normalAngleDeg)
                : refWallIn;
            Vector3 smoothWallOut = -smoothWallIn;

            float targetHangY = Mathf.Max(refreshed.BaseY + 0.02f, refreshed.TopY - lipY);
            Vector3 rawNextPos = new Vector3(
                refreshed.LipX + smoothWallOut.x * lipOut,
                targetHangY,
                refreshed.LipZ + smoothWallOut.z * lipOut);

            // Clamp single-frame horizontal displacement so irregular geometry never causes a jump or phase spike
            Vector3 deltaXZ = new Vector3(rawNextPos.x - prevPos.x, 0f, rawNextPos.z - prevPos.z);
            float rawDistXZ = deltaXZ.magnitude;
            float maxStepXZ = Mathf.Max(Mathf.Abs(dSide) * 1.25f, config.climbShimmySpeed * dt * 1.25f);
            Vector3 nextPos = rawNextPos;
            if (rawDistXZ > maxStepXZ && rawDistXZ > 1e-5f)
            {
                float ratio = maxStepXZ / rawDistXZ;
                nextPos.x = prevPos.x + deltaXZ.x * ratio;
                nextPos.z = prevPos.z + deltaXZ.z * ratio;
            }

            // Smooth vertical height tracking on uneven/sloped ledges
            nextPos.y = CharacterLocomotionState.Damp(prevPos.y, targetHangY, 18f, dt);

            refreshed.WallIn = smoothWallIn;
            refreshed.WallOut = smoothWallOut;
            refreshed.WallYaw = Mathf.Atan2(smoothWallIn.x, smoothWallIn.z);
            ApplyHitToState(refreshed);
            setRootPos?.Invoke(nextPos);

            movedDist = Vector2.Distance(new Vector2(prevPos.x, prevPos.z), new Vector2(nextPos.x, nextPos.z));
            // Phase advances strictly with tangential travel (capped to requested stride) so curves never accelerate animation
            float tangentialDist = Mathf.Abs(Vector3.Dot(new Vector3(nextPos.x - prevPos.x, 0f, nextPos.z - prevPos.z), right));
            phaseDist = Mathf.Max(tangentialDist, Mathf.Min(movedDist, Mathf.Abs(dSide)));
            return movedDist > 0.0005f;
        }

        private bool TryDetectOuterCorner(
            Vector3 prevPos,
            int sideSign,
            Vector3 sideDir,
            float lipY,
            float lipOut,
            out CornerTransitionState result)
        {
            result = default;
            if (probe == null) return false;

            Vector3 curWallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : WallForwardFallback();

            // Probe from just past the corner lip inward toward the adjacent perpendicular/angled face (-sideDir)
            Vector3 baseLip = new Vector3(state.LedgeLipPos.x, state.LedgeBaseY + 0.10f, state.LedgeLipPos.z);
            float[] forwardOffsets = { 0.34f, 0.56f };
            float[] sideOffsets = { lipOut + 0.24f, lipOut + 0.44f };

            ClimbLedgeHit adjHit = default;
            bool found = false;
            for (int fi = 0; fi < forwardOffsets.Length && !found; fi++)
            {
                for (int si = 0; si < sideOffsets.Length && !found; si++)
                {
                    Vector3 probeStart = baseLip + sideDir * sideOffsets[si] + curWallIn * forwardOffsets[fi];
                    if (probe.ProbeLedge(probeStart, -sideDir, out ClimbLedgeHit cand, maxDist: 1.35f, minStepH: 0.45f) &&
                        Mathf.Abs(cand.TopY - state.LedgeTopY) <= 0.35f &&
                        cand.TopY - cand.BaseY >= lipY + 0.02f)
                    {
                        Vector3 candIn = new Vector3(cand.WallIn.x, 0f, cand.WallIn.z).normalized;
                        float turnDeg = Vector3.Angle(curWallIn, candIn);
                        // Outer corner turns toward -sideDir (Dot(candIn, -sideDir) > 0.25)
                        if (turnDeg >= 20f && turnDeg <= 125f && Vector3.Dot(candIn, -sideDir) > 0.25f)
                        {
                            adjHit = cand;
                            found = true;
                        }
                    }
                }
            }

            if (!found) return false;

            Vector3 endWallIn = new Vector3(adjHit.WallIn.x, 0f, adjHit.WallIn.z).normalized;
            Vector3 p1 = new Vector3(state.LedgeLipPos.x, 0f, state.LedgeLipPos.z);
            Vector3 p2 = new Vector3(adjHit.LipX, 0f, adjHit.LipZ);
            if (!TryIntersectEdgeLinesXZ(p1, curWallIn, p2, endWallIn, out Vector3 cornerXZ))
            {
                cornerXZ = new Vector3(adjHit.LipX, 0f, adjHit.LipZ);
            }

            // Guard against jumping to a distant unrelated ledge across a gap
            float distToCorner = Vector2.Distance(new Vector2(p1.x, p1.z), new Vector2(cornerXZ.x, cornerXZ.z));
            if (distToCorner > 0.85f)
            {
                return false;
            }

            // Distinguish a genuine thin-wall ledge endpoint from a traversable perpendicular face:
            // require the adjacent face to extend at least 0.42m from the corner vertex.
            Vector3 endTangent = ClimbSurfaceProbe.WallRight(endWallIn) * sideSign;
            Vector3 cornerLip = new Vector3(cornerXZ.x, adjHit.TopY, cornerXZ.z);
            float adjFaceLen = probe.MeasureLedgeExtent(
                cornerLip, endWallIn, adjHit.TopY, adjHit.BaseY, endTangent, 0.55f, lipY + 0.02f);
            if (adjFaceLen < 0.42f)
            {
                return false;
            }

            float turnRad = Vector3.Angle(curWallIn, endWallIn) * Mathf.Deg2Rad;
            // Exit 0.30m past the corner vertex so ClimbSurfaceProbe's 0.28m radial gradient reads
            // the pure adjacent face normal immediately upon resuming normal shimmy.
            const float exitLead = 0.30f;
            float leadIn = Vector2.Distance(
                new Vector2(prevPos.x, prevPos.z),
                new Vector2(cornerXZ.x - curWallIn.x * lipOut, cornerXZ.z - curWallIn.z * lipOut));
            float arcLen = Mathf.Max(0.36f, turnRad * lipOut + Mathf.Min(0.32f, leadIn) + exitLead);

            result = new CornerTransitionState
            {
                Active = true,
                IsInner = false,
                SideSign = sideSign,
                Progress = 0f,
                ArcLength = arcLen,
                LipOut = lipOut,
                ExitLead = exitLead,
                CornerVertex = new Vector3(cornerXZ.x, (state.LedgeTopY + adjHit.TopY) * 0.5f, cornerXZ.z),
                StartWallIn = curWallIn,
                EndWallIn = endWallIn,
                StartPos = prevPos,
                StartLip = state.LedgeLipPos,
                StartTopY = state.LedgeTopY,
                EndTopY = adjHit.TopY,
                StartBaseY = state.LedgeBaseY,
                EndBaseY = adjHit.BaseY,
                EndTopLandingInset = library != null && library.climbTopLandingInset > 0.05f ? library.climbTopLandingInset : 0.4527f,
            };
            return true;
        }

        private bool TryDetectInnerCorner(
            Vector3 prevPos,
            int sideSign,
            Vector3 sideDir,
            float lipY,
            float lipOut,
            out CornerTransitionState result)
        {
            result = default;
            if (probe == null) return false;

            Vector3 curWallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : WallForwardFallback();

            Vector3 probeStart = new Vector3(prevPos.x, state.LedgeBaseY + 0.10f, prevPos.z);
            if (!probe.ProbeLedge(probeStart, sideDir, out ClimbLedgeHit innerHit, maxDist: lipOut + 0.24f, minStepH: 0.45f, checkClearance: false) ||
                Mathf.Abs(innerHit.TopY - state.LedgeTopY) > 0.35f ||
                innerHit.TopY - innerHit.BaseY < lipY + 0.02f)
            {
                return false;
            }

            Vector3 endWallIn = new Vector3(innerHit.WallIn.x, 0f, innerHit.WallIn.z).normalized;
            float turnDeg = Vector3.Angle(curWallIn, endWallIn);
            if (turnDeg < 25f || turnDeg > 125f || Vector3.Dot(endWallIn, sideDir) < 0.45f)
            {
                return false;
            }

            // Only begin inner corner wrap once Niko is within lipOut + 0.14m of the perpendicular face
            float distToInnerLip = (innerHit.LipX - prevPos.x) * endWallIn.x + (innerHit.LipZ - prevPos.z) * endWallIn.z;
            if (distToInnerLip > lipOut + 0.14f)
            {
                return false;
            }

            Vector3 p1 = new Vector3(state.LedgeLipPos.x, 0f, state.LedgeLipPos.z);
            Vector3 p2 = new Vector3(innerHit.LipX, 0f, innerHit.LipZ);
            if (!TryIntersectEdgeLinesXZ(p1, curWallIn, p2, endWallIn, out Vector3 cornerXZ))
            {
                cornerXZ = p2;
            }

            float turnRad = turnDeg * Mathf.Deg2Rad;
            const float exitLead = 0.30f;
            float arcLen = Mathf.Max(0.36f, turnRad * 0.28f + exitLead);

            result = new CornerTransitionState
            {
                Active = true,
                IsInner = true,
                SideSign = sideSign,
                Progress = 0f,
                ArcLength = arcLen,
                LipOut = lipOut,
                ExitLead = exitLead,
                CornerVertex = new Vector3(cornerXZ.x, (state.LedgeTopY + innerHit.TopY) * 0.5f, cornerXZ.z),
                StartWallIn = curWallIn,
                EndWallIn = endWallIn,
                StartPos = prevPos,
                StartLip = state.LedgeLipPos,
                StartTopY = state.LedgeTopY,
                EndTopY = innerHit.TopY,
                StartBaseY = state.LedgeBaseY,
                EndBaseY = innerHit.BaseY,
                EndTopLandingInset = library != null && library.climbTopLandingInset > 0.05f ? library.climbTopLandingInset : 0.4527f,
            };
            return true;
        }

        private void BeginCornerTransition(in CornerTransitionState nextCorner)
        {
            corner = nextCorner;
            state.LedgeCornerTransitioning = true;
            state.LedgeCornerProgress = 0f;
            state.LedgeCornerIsInner = corner.IsInner;
            state.LedgeCornerVertex = corner.CornerVertex;
            state.LedgeCornerNextWallIn = corner.EndWallIn;
            DevLog.Event("LedgeHang", corner.IsInner ? "InnerCornerStart" : "OuterCornerStart",
                $"side={corner.SideSign} arcLen={corner.ArcLength:F2}");
        }

        private bool StepCornerTransition(
            CharacterRigController rig,
            Transform rootTransform,
            float dt,
            Vector3 liveInput,
            float lipY,
            Action<Vector3> setRootPos)
        {
            // Evaluate camera-relative input against BOTH current interpolated face and entry face
            // so holding a steady sideways key carries Niko smoothly all the way around a 90-deg corner.
            LedgeHangInputClassification curCls = ClassifyHangInput(
                liveInput, state.LedgeWallIn, wasShimmying: true, activeShimmySign: corner.SideSign, config);
            LedgeHangInputClassification entryCls = ClassifyHangInput(
                liveInput, corner.StartWallIn, wasShimmying: true, activeShimmySign: corner.SideSign, config);

            LedgeHangIntent fwdIntent = corner.SideSign < 0 ? LedgeHangIntent.ShimmyLeft : LedgeHangIntent.ShimmyRight;
            LedgeHangIntent revIntent = corner.SideSign < 0 ? LedgeHangIntent.ShimmyRight : LedgeHangIntent.ShimmyLeft;

            float baseSpeed = config.climbShimmySpeed * Mathf.Clamp(config.ledgeCornerArcSpeedScale, 0.50f, 1.25f);
            float dirStep = 0f;
            int travelSign = corner.SideSign;

            if (curCls.Intent == fwdIntent || entryCls.Intent == fwdIntent)
            {
                float mag = curCls.Intent == fwdIntent
                    ? Mathf.Abs(curCls.ShimmySpeedFactor)
                    : Mathf.Abs(entryCls.ShimmySpeedFactor);
                dirStep = Mathf.Clamp(mag, 0.60f, 1.0f) * baseSpeed * dt;
                travelSign = corner.SideSign;
                state.LedgeHangIntent = fwdIntent;
                state.LedgeHangHoldFwdT = 0f;
            }
            else if (curCls.Intent == revIntent && corner.Progress < 0.85f)
            {
                dirStep = -Mathf.Clamp(Mathf.Abs(curCls.ShimmySpeedFactor), 0.60f, 1.0f) * baseSpeed * dt;
                travelSign = -corner.SideSign;
                state.LedgeHangIntent = revIntent;
                state.LedgeHangHoldFwdT = 0f;
            }
            else
            {
                // Player released input or changed intent mid-corner: smoothly glide to the nearer face
                // so Niko never stops balanced precariously on a sharp corner edge.
                float settleSign = corner.Progress >= 0.45f ? 1f : -1f;
                dirStep = settleSign * (baseSpeed * 0.80f) * dt;
                travelSign = settleSign > 0f ? corner.SideSign : -corner.SideSign;
                state.LedgeHangIntent = curCls.Intent;
                state.LedgeHangHoldFwdT = 0f;
            }

            float prevProgress = corner.Progress;
            float invArc = 1f / Mathf.Max(0.15f, corner.ArcLength);
            corner.Progress = Mathf.Clamp01(corner.Progress + dirStep * invArc);
            float actualArcStep = Mathf.Abs(corner.Progress - prevProgress) * corner.ArcLength;

            float u = corner.Progress;
            float tTurnRaw = corner.IsInner ? u : Mathf.Clamp01((u - 0.16f) / 0.66f);
            float uTurn = Mathf.Lerp(tTurnRaw, SmoothStep01(tTurnRaw), 0.30f);
            Vector3 wallIn = SlerpHorizontal(corner.StartWallIn, corner.EndWallIn, uTurn);
            Vector3 wallOut = -wallIn;
            float topY = Mathf.Lerp(corner.StartTopY, corner.EndTopY, u);
            float baseY = Mathf.Lerp(corner.StartBaseY, corner.EndBaseY, u);
            float hangY = Mathf.Max(baseY + 0.02f, topY - lipY);

            Vector3 endRight = ClimbSurfaceProbe.WallRight(corner.EndWallIn) * corner.SideSign;
            Vector3 cornerXZ = new Vector3(corner.CornerVertex.x, 0f, corner.CornerVertex.z);
            Vector3 pos;
            Vector3 lipPos;

            if (!corner.IsInner)
            {
                // Smooth 3-phase outer-corner wrap: approach corner -> circular arc at lipOut -> step cleanly onto Face 2
                Vector3 arcStart = cornerXZ + (-corner.StartWallIn) * corner.LipOut;
                Vector3 startOff = new Vector3(corner.StartPos.x - arcStart.x, 0f, corner.StartPos.z - arcStart.z);
                Vector3 endOff = endRight * corner.ExitLead;
                float wIn = 1f - SmoothStep01(u / 0.22f);
                float wOut = SmoothStep01((u - 0.76f) / 0.24f);

                Vector3 posXZ = cornerXZ + wallOut * corner.LipOut + startOff * wIn + endOff * wOut;
                pos = new Vector3(posXZ.x, hangY, posXZ.z);

                Vector3 startLipOff = new Vector3(corner.StartLip.x - cornerXZ.x, 0f, corner.StartLip.z - cornerXZ.z);
                Vector3 lipXZ = cornerXZ + startLipOff * wIn + endOff * wOut;
                lipPos = new Vector3(lipXZ.x, topY, lipXZ.z);
            }
            else
            {
                // Smooth concave inner-corner wrap around innerPivot (simultaneously lipOut clear of BOTH walls!)
                Vector3 innerPivot = cornerXZ + (-corner.StartWallIn) * corner.LipOut + (-corner.EndWallIn) * corner.LipOut;
                Vector3 p0 = new Vector3(corner.StartPos.x, 0f, corner.StartPos.z);
                Vector3 p2 = innerPivot + endRight * corner.ExitLead;
                float omt = 1f - u;
                Vector3 posXZ = (omt * omt) * p0 + (2f * omt * u) * innerPivot + (u * u) * p2;
                pos = new Vector3(posXZ.x, hangY, posXZ.z);

                Vector3 lipXZ = posXZ + wallIn * corner.LipOut;
                lipPos = new Vector3(lipXZ.x, topY, lipXZ.z);
            }

            Vector3 topPos = new Vector3(
                lipPos.x + wallIn.x * corner.EndTopLandingInset,
                topY,
                lipPos.z + wallIn.z * corner.EndTopLandingInset);

            state.LedgeWallIn = wallIn;
            state.LedgeWallOut = wallOut;
            state.LedgeWallYaw = Mathf.Atan2(wallIn.x, wallIn.z);
            state.LedgeLipPos = lipPos;
            state.LedgeTopPos = topPos;
            state.LedgeTopY = topY;
            state.LedgeBaseY = baseY;
            state.YawRad = state.LedgeWallYaw;
            state.MoveDir = wallIn;
            state.LedgeCornerTransitioning = true;
            state.LedgeCornerProgress = u;

            setRootPos?.Invoke(pos);

            // Advance shimmy phase strictly at constant arc-step speed (zero acceleration or restarts!)
            CharacterClipId wantClip = travelSign < 0 ? CharacterClipId.ClimbShimmyLeft : CharacterClipId.ClimbShimmyRight;
            if (state.LedgeHangShimmyClip != wantClip && state.LedgeHangShimmyBlend > 0.25f)
            {
                poseInertia?.CaptureLive(rig);
                poseInertia?.Play("climb-in", 0.14f);
            }
            state.LedgeHangShimmyClip = wantClip;
            state.LedgeHangMotion = wantClip;
            activeShimmySign = travelSign;
            shimmyGraceT = Mathf.Max(0.02f, config.ledgeShimmyReleaseGraceSec);
            AdvanceShimmyPhase(actualArcStep, SideStrideMeters);

            lastFrameShimmyActive = true;
            state.LedgeHangShimmyBlend = CharacterLocomotionState.Damp(state.LedgeHangShimmyBlend, 1f, 14f, dt);
            UpdateOneHandReleaseWeights(dt, inCorner: true, activeShimmySideSign: travelSign);
            state.SpeedMeter = actualArcStep / Mathf.Max(1e-4f, dt);
            state.LedgeHangWeight = 1f;

            if (corner.Progress >= 1f - 1e-4f || corner.Progress <= 1e-4f)
            {
                bool finishedNewFace = corner.Progress >= 0.5f;
                ResetCornerState();
                state.LedgeHangHoldFwdT = 0f;
                DevLog.Event("LedgeHang", "CornerComplete", $"newFace={finishedNewFace} yaw={state.LedgeWallYaw * Mathf.Rad2Deg:F1}");
            }

            return true;
        }

        private void RefreshLedgeBoundaries(Vector3 rootPos, Vector3 wallRight, float lipY, float lipOut)
        {
            const float maxScan = 0.65f;
            if (probe == null)
            {
                state.LedgeLeftExtent = maxScan;
                state.LedgeRightExtent = maxScan;
                state.LedgeLeftHasCorner = false;
                state.LedgeRightHasCorner = false;
                return;
            }

            float minHangH = lipY + 0.02f;
            float leftExt = probe.MeasureLedgeExtent(
                state.LedgeLipPos, state.LedgeWallIn, state.LedgeTopY, state.LedgeBaseY, -wallRight, maxScan, minHangH);
            float rightExt = probe.MeasureLedgeExtent(
                state.LedgeLipPos, state.LedgeWallIn, state.LedgeTopY, state.LedgeBaseY, wallRight, maxScan, minHangH);

            state.LedgeLeftExtent = leftExt;
            state.LedgeRightExtent = rightExt;

            // Distinguish a genuine ledge endpoint from connected outer vs inner corners
            bool leftOuter = leftExt < 0.44f && TryDetectOuterCorner(rootPos, -1, -wallRight, lipY, lipOut, out _);
            bool leftInner = leftExt < 0.44f && TryDetectInnerCorner(rootPos, -1, -wallRight, lipY, lipOut, out _);
            bool rightOuter = rightExt < 0.44f && TryDetectOuterCorner(rootPos, +1, wallRight, lipY, lipOut, out _);
            bool rightInner = rightExt < 0.44f && TryDetectInnerCorner(rootPos, +1, wallRight, lipY, lipOut, out _);

            leftHasInnerCorner = leftInner;
            rightHasInnerCorner = rightInner;
            state.LedgeLeftHasCorner = leftOuter || leftInner;
            state.LedgeRightHasCorner = rightOuter || rightInner;
        }

        private void ResetCornerState()
        {
            corner = default;
            state.LedgeCornerTransitioning = false;
            state.LedgeCornerProgress = 0f;
            state.LedgeCornerIsInner = false;
        }

        private void UpdateOneHandReleaseWeights(float dt, bool inCorner, int activeShimmySideSign)
        {
            float releaseEnter = config != null ? Mathf.Clamp(config.ledgeHandReleaseThreshold, 0.08f, 0.32f) : 0.22f;
            float releaseExit = releaseEnter + 0.05f;

            // Hysteresis prevents sub-centimeter probe noise from popping a released hand back up while idle
            float leftThresh = state.LedgeLeftReleaseWeight > 0.35f ? releaseExit : releaseEnter;
            float rightThresh = state.LedgeRightReleaseWeight > 0.35f ? releaseExit : releaseEnter;

            // Only treat a corner as valid forward hand support while actively wrapping a corner,
            // against a solid concave inner wall, or actively shimmying into a connected outer corner.
            // When stationary near an outer corner or genuine ledge endpoint, empty space past the face
            // has no surface under the outer hand -> settle cleanly into the one-handed hanging idle pose.
            bool leftCornerSupport = inCorner || leftHasInnerCorner || (state.LedgeLeftHasCorner && activeShimmySideSign < 0);
            bool rightCornerSupport = inCorner || rightHasInnerCorner || (state.LedgeRightHasCorner && activeShimmySideSign > 0);

            bool leftSupported = leftCornerSupport || state.LedgeLeftExtent >= leftThresh;
            bool rightSupported = rightCornerSupport || state.LedgeRightExtent >= rightThresh;

            // Release an unsupported edge-side hand ONLY when the opposite hand has valid solid contact
            // (never release both hands simultaneously, and never release while wrapping a connected corner).
            bool wantLeftRelease = !inCorner && !leftSupported && rightSupported;
            bool wantRightRelease = !inCorner && !rightSupported && leftSupported;

            // Keep transitions mutually exclusive if shifting quickly between sides on narrow geometry
            if (wantLeftRelease && state.LedgeRightReleaseWeight > 0.05f) wantLeftRelease = false;
            if (wantRightRelease && state.LedgeLeftReleaseWeight > 0.05f) wantRightRelease = false;

            state.LedgeLeftReleaseWeight = CharacterLocomotionState.Damp(
                state.LedgeLeftReleaseWeight, wantLeftRelease ? 1f : 0f, wantLeftRelease ? 10f : 14f, dt);
            state.LedgeRightReleaseWeight = CharacterLocomotionState.Damp(
                state.LedgeRightReleaseWeight, wantRightRelease ? 1f : 0f, wantRightRelease ? 10f : 14f, dt);

            if (!wantLeftRelease && state.LedgeLeftReleaseWeight < 0.005f) state.LedgeLeftReleaseWeight = 0f;
            else if (wantLeftRelease && state.LedgeLeftReleaseWeight > 0.995f) state.LedgeLeftReleaseWeight = 1f;

            if (!wantRightRelease && state.LedgeRightReleaseWeight < 0.005f) state.LedgeRightReleaseWeight = 0f;
            else if (wantRightRelease && state.LedgeRightReleaseWeight > 0.995f) state.LedgeRightReleaseWeight = 1f;
        }

        private void ResetLedgeBoundaryState()
        {
            state.LedgeLeftExtent = 1f;
            state.LedgeRightExtent = 1f;
            state.LedgeLeftHasCorner = false;
            state.LedgeRightHasCorner = false;
            state.LedgeLeftReleaseWeight = 0f;
            state.LedgeRightReleaseWeight = 0f;
            leftHasInnerCorner = false;
            rightHasInnerCorner = false;
            lastFrameShimmyActive = false;
            shimmySettleStartBlend = 0f;
            shimmySettleT = 0f;
        }

        private static Vector3 SlerpHorizontal(Vector3 from, Vector3 to, float t)
        {
            float a0 = Mathf.Atan2(from.x, from.z);
            float a1 = Mathf.Atan2(to.x, to.z);
            float delta = CharacterLocomotionState.WrapYawRad(a1 - a0);
            float a = a0 + delta * Mathf.Clamp01(t);
            return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        }

        /// <summary>
        /// Releases the ledge cleanly into free-fall or grounded locomotion (explicit drop-off action).
        /// Ignored once a dedicated Push-Off Jump or Pull-Up has committed so actions stay coherent.
        /// </summary>
        public void DropOff(
            CharacterRigController rig,
            Transform rootTransform,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> setRootPos)
        {
            if (!state.LedgeHanging || rootTransform == null) return;
            if (state.LedgeHangStage == LedgeHangStage.PushOff || state.LedgeHangStage == LedgeHangStage.PullUp) return;

            poseInertia?.CaptureLive(rig);

            Vector3 pos = rootTransform.position + state.LedgeWallOut * 0.24f;
            setRootPos?.Invoke(pos);

            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
            state.LedgeHangIntent = LedgeHangIntent.Idle;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgeHangCooldownT = 0.40f;
            state.ClimbLookWeight = 0f;
            state.AirVel = Vector3.zero;
            activeShimmySign = 0;
            shimmyGraceT = 0f;
            spacePressedDuringHang = false;
            ResetCornerState();
            ResetLedgeBoundaryState();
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
        /// Drives the active ledge-hang, smooth hang-to-shimmy crossfade, pull-up, or push-off clip
        /// on Niko's single-clock <see cref="CharacterAnimationDriver"/>.
        /// </summary>
        public void ApplyAnimation(CharacterAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;

            if (state.LedgeHangStage == LedgeHangStage.Grab)
            {
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(CharacterClipId.ClimbGrab, 0.5667f);
                animDriver.SetClip(CharacterClipId.ClimbGrab, weight, norm * dur, loop: false);
                return;
            }

            if (state.LedgeHangStage == LedgeHangStage.PushOff)
            {
                CharacterClipId pushClip = ActivePushOffClipId();
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(pushClip, 0.7333f);
                animDriver.SetClip(pushClip, weight, norm * dur, loop: false);
                return;
            }

            if (state.LedgeHangStage == LedgeHangStage.PullUp)
            {
                float norm = Mathf.Clamp01(state.LedgeHangTimer / Mathf.Max(0.001f, state.LedgeHangDur));
                float dur = animDriver.GetClipDuration(CharacterClipId.ClimbUp, 1.541f);
                animDriver.SetClip(CharacterClipId.ClimbUp, weight, PullUpClipTime(norm, dur), loop: false);
                return;
            }

            float hangDur = animDriver.GetClipDuration(CharacterClipId.ClimbHang, 2.4f);
            float hangTime = state.LedgeHangIdleTime % Mathf.Max(0.01f, hangDur);
            float shimmyW = Mathf.Clamp01(state.LedgeHangShimmyBlend);
            CharacterClipId shimmyClip = state.LedgeHangShimmyClip == CharacterClipId.ClimbShimmyLeft
                ? CharacterClipId.ClimbShimmyLeft
                : CharacterClipId.ClimbShimmyRight;

            // ClimbHangOneHandL = Left gripping / Right released; ClimbHangOneHandR = Right gripping / Left released
            float oneHandLW = animDriver.HasClip(CharacterClipId.ClimbHangOneHandL) ? Mathf.Clamp01(state.LedgeRightReleaseWeight) : 0f;
            float oneHandRW = animDriver.HasClip(CharacterClipId.ClimbHangOneHandR) ? Mathf.Clamp01(state.LedgeLeftReleaseWeight) : 0f;
            float oneHandTotal = Mathf.Clamp01(oneHandLW + oneHandRW);

            // Smoothly coordinate shimmy vs one-handed endpoint idle on the shared clock:
            // - While stationary, suppress shimmy bleed completely as one-handed idle settles (pure 100% idle pose).
            // - While actively resuming shimmy away from the edge, allow responsive blend back into two-hand shimmy.
            float shimmySuppress = lastFrameShimmyActive ? (1f - oneHandTotal * 0.65f) : (1f - oneHandTotal);
            float effShimmyW = (shimmyW > 0.005f && animDriver.HasClip(shimmyClip))
                ? shimmyW * Mathf.Clamp01(shimmySuppress)
                : 0f;
            float idleShare = Mathf.Max(0f, 1f - effShimmyW);
            float twoHandHangW = weight * idleShare * (1f - oneHandTotal);
            float clipOneHandLW = weight * idleShare * oneHandLW;
            float clipOneHandRW = weight * idleShare * oneHandRW;
            float clipShimmyW = weight * effShimmyW;

            if (twoHandHangW > 0.002f)
            {
                animDriver.SetClip(CharacterClipId.ClimbHang, twoHandHangW, hangTime, loop: true);
            }
            if (clipOneHandLW > 0.002f)
            {
                float durL = animDriver.GetClipDuration(CharacterClipId.ClimbHangOneHandL, hangDur);
                animDriver.SetClip(CharacterClipId.ClimbHangOneHandL, clipOneHandLW, state.LedgeHangIdleTime % Mathf.Max(0.01f, durL), loop: true);
            }
            if (clipOneHandRW > 0.002f)
            {
                float durR = animDriver.GetClipDuration(CharacterClipId.ClimbHangOneHandR, hangDur);
                animDriver.SetClip(CharacterClipId.ClimbHangOneHandR, clipOneHandRW, state.LedgeHangIdleTime % Mathf.Max(0.01f, durR), loop: true);
            }
            if (clipShimmyW > 0.002f)
            {
                float shimmyDur = animDriver.GetClipDuration(shimmyClip, 1.0667f);
                animDriver.SetClip(shimmyClip, clipShimmyW, state.LedgeHangShimmyPhase * shimmyDur, loop: true);
            }
        }

        private bool StartPushOff(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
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

            float startYaw = CharacterLocomotionState.WrapYawRad(state.LedgeWallYaw);
            float targetYaw = Mathf.Atan2(pushDir.x, pushDir.z);
            float yawDelta = CharacterLocomotionState.WrapYawRad(targetYaw - startYaw);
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
            CharacterClipId pushClip = ActivePushOffClipId();
            float clipDur = ClipDuration(pushClip, 0.7333f);

            state.LedgeHanging = true;
            state.LedgeHangStage = LedgeHangStage.PushOff;
            state.LedgeHangIntent = LedgeHangIntent.Away;
            state.LedgeHangMotion = pushClip;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = clipDur;
            state.LedgeHangWeight = 1f;
            state.LedgeHangHoldFwdT = 0f;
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
            activeShimmySign = 0;
            shimmyGraceT = 0f;
            spacePressedDuringHang = false;
            ResetCornerState();
            ResetLedgeBoundaryState();

            poseInertia?.Play("climb-in", 0.07f);
            SpawnLedgeDust(dustVfx, new Vector3(state.LedgeLipPos.x, state.LedgeTopY, state.LedgeLipPos.z), wallOut, 0.75f);
            DevLog.Action("LedgeHang", "PushOffStart",
                $"mirror={mirror} yawDelta={yawDelta * Mathf.Rad2Deg:F1} outDir=({pushDir.x:F2},{pushDir.z:F2}) dur={clipDur:F3}");
            return true;
        }

        private bool StepPushOff(
            CharacterRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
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
            state.YawRad = CharacterLocomotionState.WrapYawRad(state.LedgePushOffStartYawRad + state.LedgePushOffYawDeltaRad * yawFrac);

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

                dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, config.fallGravity, config.terminalVel, dt, out float nextVy);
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
                        CharacterGravityPhysics.HasTouchedFloor(beforePos.y, rootTransform.position.y, state.VelY, true, floorY) ||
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
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx)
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

        private void FinishPushOffToAirborne(CharacterRigController rig, Transform rootTransform)
        {
            float endYaw = CharacterLocomotionState.WrapYawRad(state.LedgePushOffStartYawRad + state.LedgePushOffYawDeltaRad);
            Vector3 moveDir = state.AirVel.sqrMagnitude > 0.04f
                ? new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized
                : state.LedgePushOffDir;
            float speed = new Vector2(state.AirVel.x, state.AirVel.z).magnitude;

            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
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
            // Mark as athletic push-off launch (FallFromGait = 1) so FallRun/FallRunMirror —
            // which matches LedgePushOff[-1] bone-for-bone — stays active instead of snapping 120 deg into FallIdle.
            state.FallFromGait = 1;
            state.YawRad = endYaw;
            state.MoveDir = moveDir;
            state.SpeedMeter = speed;
            pushOffLaunched = false;

            if (rootTransform != null)
            {
                rootTransform.rotation = Quaternion.Euler(0f, endYaw * Mathf.Rad2Deg, 0f);
            }

            if (poseInertia != null)
            {
                bool captured = false;
                if (rig != null)
                {
                    poseInertia.CaptureLive(rig);
                    captured = poseInertia.SnapshotQuats.Count >= 8;
                }
                if (!captured)
                {
                    poseInertia.CaptureClipEnd(library, ActivePushOffClipId());
                }
                poseInertia.Play("jump-out", 0.12f);
            }
            DevLog.Action("LedgeHang", "PushOffToAirborne", $"yaw={endYaw * Mathf.Rad2Deg:F1} vy={state.VelY:F2} speed={speed:F2}");
        }

        private void FinishPushOffLanding(
            CharacterRigController rig,
            Transform rootTransform,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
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
            state.LedgeHangStage = LedgeHangStage.None;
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

            state.LandingTier = LandingTier.Normal;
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

        private bool StartPullUp(CharacterRigController rig, Transform rootTransform)
        {
            bool fromDynamicPose = state.LedgeHangShimmyBlend > 0.20f ||
                                   state.LedgeLeftReleaseWeight > 0.20f ||
                                   state.LedgeRightReleaseWeight > 0.20f;
            pullUpEntryBlend = fromDynamicPose ? 0.22f : PullUpEntryBlend;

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
                       fullHangY + CharacterAnimationLibrary.SampleCurveByFrame(toeFloor, startF, 0f) < state.LedgeBaseY + 0.015f)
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
                Mathf.Lerp(fullHangX, state.LedgeTopPos.x, fwd0),
                Mathf.Lerp(fullHangY, state.LedgeTopPos.y, up0),
                Mathf.Lerp(fullHangZ, state.LedgeTopPos.z, fwd0));
            pullUpEntryOffset = rootTransform.position - curvePos0;

            float scale = Mathf.Max(0.25f, config.climbMantleAnimScale);

            state.LedgeHanging = true;
            state.LedgeHangStage = LedgeHangStage.PullUp;
            state.LedgeHangIntent = LedgeHangIntent.PullUp;
            state.LedgeHangMotion = CharacterClipId.ClimbUp;
            state.LedgeStartPos = new Vector3(fullHangX, fullHangY, fullHangZ);
            state.LedgePullUpStartTime = rootStartTime;
            state.LedgeHangTimer = 0f;
            state.LedgeHangDur = Mathf.Max(0.12f, (clipDur - rootStartTime) / scale);
            state.LedgeHangWeight = 1f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.ClimbLookWeight = 0f;
            activeShimmySign = 0;
            shimmyGraceT = 0f;
            spacePressedDuringHang = false;
            ResetCornerState();
            ResetLedgeBoundaryState();
            ResetGaitToJog(0f);

            poseInertia?.Play("climb-in", pullUpEntryBlend);
            DevLog.Action("LedgeHang", "PullUp", $"startF={startF:F1} startT={rootStartTime:F2}s topY={state.LedgeTopY:F2}");
            return true;
        }

        private bool StepPullUp(
            CharacterRigController rig,
            float dt,
            Vector3 dir,
            bool hasInput,
            Action<Vector3> setRootPos)
        {
            state.LedgeHangTimer += dt;
            float dur = Mathf.Max(1e-4f, state.LedgeHangDur);
            float norm = Mathf.Clamp01(state.LedgeHangTimer / dur);
            float clipDur = ClipDuration(CharacterClipId.ClimbUp, 1.541f);
            float clipTime = PullUpClipTime(norm, clipDur);

            float clipF = SampleFrameForTime(library?.climbUpRootTimes, clipTime, norm,
                library != null && library.climbUpLastFrame > 0 ? library.climbUpLastFrame : 92);
            float uY = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbUpCurve, clipF, 1f);
            float uFwd = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbFwdCurve, clipF, 1f);

            float entryW = 1f - SmoothStep01(state.LedgeHangTimer / Mathf.Max(0.05f, pullUpEntryBlend));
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
            CharacterRigController rig,
            bool hasInput,
            Vector3 dir,
            Action<Vector3> setRootPos)
        {
            setRootPos?.Invoke(state.LedgeTopPos);

            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
            state.LedgeHangIntent = LedgeHangIntent.Idle;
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
            activeShimmySign = 0;
            shimmyGraceT = 0f;
            spacePressedDuringHang = false;
            ResetCornerState();
            ResetLedgeBoundaryState();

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
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandRollDist = 0f;
            MoveLandingController.ClearCounterLandingState(state);
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.Vaulting = false;
            state.VaultWeight = 0f;
            state.Climbing = false;
            state.ClimbMode = ClimbMode.None;
            state.ClimbStage = ClimbStage.None;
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

        private static void SpawnLedgeDust(FootDustVfx dustVfx, Vector3 pos, Vector3 dir, float intensity)
        {
            if (dustVfx != null)
            {
                dustVfx.SpawnBurst(pos, DustBurstKind.Land, dir, intensity);
            }
        }
    }
}
