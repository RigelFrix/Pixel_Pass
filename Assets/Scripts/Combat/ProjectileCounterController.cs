using System;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Combat
{
    public enum CounterThrowAimMode
    {
        /// <summary>Legacy/test fallback targeting the original shooter when no live aim context is provided.</summary>
        DefaultShooter = 0,
        /// <summary>Manual target lock-on is active: prioritize the locked target transform and focus point.</summary>
        LockedTarget = 1,
        /// <summary>Unlocked free-aim: throw straight toward the resolved mouse-cursor world point with zero auto-homing.</summary>
        FreeCursorAim = 2,
    }

    public struct CounterThrowAim
    {
        public CounterThrowAimMode Mode;
        public Transform LockedTargetRoot;
        public Vector3 AimWorldPoint;
        public Vector3 FallbackDirection;

        public static CounterThrowAim Locked(Transform targetRoot, Vector3 focusPoint) => new()
        {
            Mode = CounterThrowAimMode.LockedTarget,
            LockedTargetRoot = targetRoot,
            AimWorldPoint = focusPoint,
            FallbackDirection = Vector3.zero,
        };

        public static CounterThrowAim FreeAim(Vector3 worldAimPoint, Vector3 fallbackDirection = default) => new()
        {
            Mode = CounterThrowAimMode.FreeCursorAim,
            LockedTargetRoot = null,
            AimWorldPoint = worldAimPoint,
            FallbackDirection = fallbackDirection,
        };
    }

    /// <summary>
    /// Decoupled controller for Niko's Aerial Perfect Counterattack (<see cref="CharacterClipId.PerfectCounterThrow"/>
    /// and its sagittal mirror <see cref="CharacterClipId.PerfectCounterThrowMirror"/>).
    ///
    /// Momentum-Coupled Directional Aerial Choreography:
    ///   Stage 0 (Real-Flight Flank Interception & Alongside Drift):
    ///     - Supports all four primary WASD directions and diagonals (rejecting neutral or head-on face-crossing).
    ///     - Projectile stays in 100% unmodified real flight (zero velocity zeroing, zero warping, zero magnetism).
    ///     - Niko sweeps laterally onto the chosen side flank (Right-side = RightHand CCW; Left-side = LeftHand CW)
    ///       while accelerating alongside the projectile's incoming velocity to meet its actual physical side wall.
    ///   Stage 1 (Directional Aerial Drift + Bold 42-deg Low-to-High Diagonal Redirection):
    ///     - Coupled pivot C(u) transfers the heavy incoming momentum smoothly into the player's chosen WASD
    ///       redirection direction along a C1 Cubic Bezier velocity curve (V0 = exact incoming drift -> peak
    ///       directional surge -> sustained aerial carry), visibly displacing Niko's entire body through mid-air.
    ///     - Projectile orbits C(u) on an accelerating 540-deg 42-deg -> 26-deg low-catch-to-high-throw diagonal
    ///       plane (phi-indexed 1:1 with export-perfect-counter-throw.py) with exact C1 position & velocity
    ///       continuity at catch and release, keeping its contacted flat side wall flush against Niko's palm.
    ///     - Dynamic whole-body inertia banking tilts Hips/torso cleanly into the live drift vector before
    ///       analytical 2-bone arm IK settles Niko's palm onto the explicit side-wall grip anchor.
    ///   Stage 2 (Elevated Diagonal Tangential Release, Follow-Through & Momentum-Carrying Aerial Recovery):
    ///     - Releases from the exact live orbital position P_proj(1) straight toward the shooter (zero wrist snap)
    ///       while Niko carries his directional aerial momentum smoothly through follow-through and fall handoff.
    /// </summary>
    public sealed class ProjectileCounterController
    {
        private static readonly Color CounterThrowSmearSheen = new(0.85f, 0.94f, 1.0f, 1f);

        // Shared geometric constants matched 1:1 with Tools/export-perfect-counter-throw.py
        public const float GripArmReach = 0.70f;             // Anatomical body-axis to palm center during athletic counter-lean
        public const float PalmSurfaceMargin = 0.03f;        // Flush palm contact clearance outside projectile side wall
        public const float CatchPalmHeightOffset = 1.35f;    // Blender-verified palm height above Niko root at catch (f08)
        private const float SpinTotalDeg = 540f;             // 1.5 turns: 9->3 o'clock (Right CCW) or 3->9 o'clock (Left CW)
        private const float SpinTotalRad = SpinTotalDeg * Mathf.Deg2Rad;
        private const float SpinPhiLinear = 0.65f;           // Must match export-perfect-counter-throw.py SPIN_PHI_LINEAR
        private const float SpinPhiQuad = 0.35f;             // Must match export-perfect-counter-throw.py SPIN_PHI_QUAD
        public const float MaxDiagonalTiltDeg = 42f;         // Must match export-perfect-counter-throw.py MAX_DIAGONAL_TILT_DEG
        public const float ReleaseDiagonalTiltDeg = 26f;     // Must match export-perfect-counter-throw.py RELEASE_DIAGONAL_TILT_DEG

        private const float MinExplicitSideDot = 0.25f;      // Explicit Left/Right bias threshold; pure W/S uses safe nearest flank
        private const float MinInterceptSec = 0.060f;        // Minimum readable flank approach & alongside-drift build
        private const float MaxInterceptSec = 0.320f;        // Never magnetize/wait on a projectile still far across the arena
        private const float MaxDriftBankDeg = 11.5f;         // Subtle inertia lean into live WASD aerial drift velocity

        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;

        private ICounterableProjectile caughtProjectile;
        private ICounterableProjectileThreat activeThreatSource;
        private Transform shooterTransform;
        private Vector3 shooterAimPoint;
        private float returnSpeed;
        private int caughtAttackId;

        // Side, player WASD redirection intent, and projectile physical dimensions
        private Vector3 evadeSideDir;
        private Vector3 intendedDriftDir;
        private float evadeSign = 1f;
        private float projSurfaceRadius = 0.5f;
        private float activeOrbitRadius = 1.23f;

        // Stage 0 (Real-Flight Intercept & Alongside Drift) state
        private Vector3 evadeStartRootPos;
        private Vector3 evadeStartVel;
        private Vector3 evadeTargetRootPos;
        private Vector3 incomingDirFlat;
        private Vector3 targetDriftVel;
        private float targetDriftSpeed;
        private float interceptElapsed;
        private float interceptDur;
        private bool interceptActive;
        private bool interceptMidLogged;
        private float gripYOffset;

        // Stage 1 (Coupled Directional Aerial Drift + 42-deg Diagonal Redirection) state
        private Vector3 spinPivotStartXZ;
        private Vector3 spinVel0;
        private Vector3 spinVel1;
        private Vector3 spinVel2;
        private Vector3 spinVel3;
        private float spinPivotStartY;
        private float spinPivotStartVelY;
        private float spinPivotEndY;
        private float spinPivotEndVelY;
        private float spinCarryPeakSpeed;
        private float spinCarryExitSpeed;
        private float spinOmega0;
        private float spinOmega1;
        private float spinTargetRad = SpinTotalRad;
        private float spinDur;
        private float spinElapsed;
        private int spinSampleMask;

        // Stage 2 (Post-release or post-slip momentum carry into aerial follow-through / fall)
        private Vector3 liveBodyDriftVel;
        private Vector3 stage2DriftVel;

        // Live coupled orbital snapshot (single source of truth for Stage 1 projectile, grip IK, and release)
        private Vector3 liveProjCenter;
        private Vector3 liveProjVel;
        private Quaternion liveProjRot = Quaternion.identity;
        private Vector3 liveGripContactPos;
        private Vector3 liveRadialDir;
        private Vector3 liveSwingTangentDir = Vector3.forward;
        private Vector3 livePlaneNormal = Vector3.up;
        private float liveSpinAngleDeg;
        private float liveExtraSpinRad;
        private float liveDiagonalTiltDeg;
        private float liveSpinU;
        private float liveSlipStrain01;
        private float lastHandToGripError;

        private bool smearWasDriven;
        private bool landFxFired;

        /// <summary>
        /// Optional deterministic [0, 1] RNG provider for unit tests; defaults to <see cref="UnityEngine.Random.value"/>.
        /// </summary>
        public Func<float> Random01Provider { get; set; }

        /// <summary>
        /// Fired when Niko initiates a confirmed Perfect Counterattack so PerfectDodgeVfxDirector
        /// can leave a fainted origin afterimage without coupling to combat controllers.
        /// </summary>
        public event Action<PerfectDodgeEvent> PerfectCounterConfirmed;

        /// <summary>
        /// Fired at the exact whip-throw release frame (releaseWorldPos, throwDir) for audio/VFX hooks.
        /// </summary>
        public event Action<Vector3, Vector3> OnCounterThrowReleased;

        /// <summary>
        /// Fired when the player misses the timed release window and the projectile slips free unpredictably
        /// (slipWorldPos, slipVelocity).
        /// </summary>
        public event Action<Vector3, Vector3> OnCounterGripSlipped;

        public bool IsActive => state.CounterAttacking;
        public bool IsIntercepting => state.CounterAttacking && interceptActive;
        public bool IsSpinning => state.CounterAttacking && state.CounterCaught && !state.CounterReleased && !state.CounterSlipped;
        public bool IsReleaseWindowOpen => IsSpinning && state.CounterReleaseWindowOpen;
        public bool IsSlipped => state.CounterSlipped;
        public float LiveSpinProgress01 => liveSpinU;
        public Transform CaughtProjectileTransform => caughtProjectile is Component c ? c.transform : null;
        public float ActiveOrbitRadius => activeOrbitRadius;
        public float ActiveProjectileSurfaceRadius => projSurfaceRadius;
        public Vector3 IntendedDriftDirection => intendedDriftDir;
        public Vector3 LiveBodyDriftVelocity => liveBodyDriftVel;
        public Vector3 LastGripContactPoint => liveGripContactPos;
        public Vector3 LastProjectilePosition => liveProjCenter;
        public Vector3 LastProjectileVelocity => liveProjVel;
        public Vector3 LastSwingTangentDirection => liveSwingTangentDir;
        public Vector3 LastSpinPlaneNormal => livePlaneNormal;
        public float LastSpinSign => evadeSign;
        public float LastSpinAngleDeg => liveSpinAngleDeg;
        public float LastDiagonalTiltDeg => liveDiagonalTiltDeg;
        public float LastHandToGripError => lastHandToGripError;

        public ProjectileCounterController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            MoveStopController stop,
            MoveTurn180Controller turn,
            MoveLandingController landing)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            stopLoco = stop;
            turnLoco = turn;
            landingLoco = landing;
        }

        /// <summary>
        /// Exact C1 diagonal tilt curve (deg) indexed by normalized spin progress <paramref name="phi"/> in [0, 1].
        /// Matches Tools/export-perfect-counter-throw.py `eval_diagonal_tilt_mag_from_phi` 1:1.
        /// </summary>
        public static float EvalDiagonalTiltDegFromPhi(float phi)
        {
            float p = Mathf.Clamp01(phi);
            if (p <= 0.16f)
            {
                return MaxDiagonalTiltDeg * SmootherStep01(p / 0.16f);
            }
            if (p <= 0.78f)
            {
                return MaxDiagonalTiltDeg;
            }
            float uOut = SmootherStep01((p - 0.78f) / 0.22f);
            return Mathf.Lerp(MaxDiagonalTiltDeg, ReleaseDiagonalTiltDeg, uOut);
        }

        /// <summary>
        /// Aerial Perfect Counterattack is ONLY triggerable while Niko is genuinely airborne / in aerial mode:
        /// - Active Air Flip, Perfect Jump, Air Corkscrew, or Aerial Evade while still off the ground,
        /// - Any standard aerial mode (Airborne, Falling, JumpAirborne, mid-air Jumping),
        /// - Airborne counterattack recovery chaining while still Airborne.
        /// Rejects on-foot locomotion, grounded Dodge Drive, grounded rolls/handstand dives, and post-touchdown landings.
        /// </summary>
        public static bool IsEligibleAerialState(CharacterLocomotionState s)
        {
            if (s == null) return false;
            if (s.IsInTraversal || s.StuntPlaying || s.HardLanding || s.MediumLanding || s.Dodging)
                return false;

            if (s.Rolling)
            {
                if (s.RollAirEvade)
                    return s.Airborne || !s.RollFlipLandFxFired;

                if (s.RollAirCorkscrew)
                    return s.Airborne || (s.RollAirCorkscrewStage != AirCorkscrewStage.Land && !s.RollFlipLandFxFired);

                if (s.RollBranchedFlip || s.RollPerfectJump)
                    return !s.RollFlipLandFxFired;

                return false;
            }

            if (s.CounterAttacking)
                return s.Airborne;

            return s.Airborne || s.Falling || s.JumpAirborne || (s.Jumping && !s.JumpLanded);
        }

        /// <summary>
        /// Evaluates the directional counterattack requirements and solves the real-flight rendezvous
        /// without warping or stopping the projectile:
        /// 1. Explicit WASD directional input (<paramref name="dodgeInput"/> non-neutral — all four primary WASD
        ///    directions and diagonals are supported; lateral inputs pick Right/Left grip explicitly, while
        ///    camera-aligned forward/backward inputs pick Niko's nearest safe flank without crossing the face).
        /// 2. Reachable flank interception beside the projectile's true physical surface (<see cref="GripArmReach"/>
        ///    + projectile's real <see cref="ICounterableProjectile.SurfaceRadius"/>) without diving across the face
        ///    from far on the opposite side.
        /// </summary>
        public static bool TryResolveDirectionalFlankDodge(
            Vector3 originPos,
            Vector3 fallbackForward,
            Vector3 dodgeInput,
            in CounterProjectileInfo info,
            out Vector3 counterDir,
            out Vector3 resolvedEvadeSideDir,
            out float resolvedEvadeSign,
            out Vector3 resolvedInterceptBulletPos,
            out Vector3 resolvedEvadeTargetRootPos,
            out float resolvedInterceptDur)
        {
            return TryResolveDirectionalFlankDodgeInternal(
                originPos,
                fallbackForward,
                dodgeInput,
                in info,
                out counterDir,
                out resolvedEvadeSideDir,
                out resolvedEvadeSign,
                out resolvedInterceptBulletPos,
                out resolvedEvadeTargetRootPos,
                out resolvedInterceptDur,
                out _,
                out _,
                out _,
                out _,
                out _);
        }

        private static bool TryResolveDirectionalFlankDodgeInternal(
            Vector3 originPos,
            Vector3 fallbackForward,
            Vector3 dodgeInput,
            in CounterProjectileInfo info,
            out Vector3 counterDir,
            out Vector3 resolvedEvadeSideDir,
            out float resolvedEvadeSign,
            out Vector3 resolvedInterceptBulletPos,
            out Vector3 resolvedEvadeTargetRootPos,
            out float resolvedInterceptDur,
            out float resolvedSurfaceRadius,
            out float resolvedOrbitRadius,
            out Vector3 resolvedIncomingDirFlat,
            out Vector3 resolvedIntendedDriftDir,
            out float resolvedDriftSpeed)
        {
            counterDir = Vector3.forward;
            resolvedEvadeSideDir = Vector3.right;
            resolvedEvadeSign = 1f;
            resolvedInterceptBulletPos = info.ProjectileWorldPos;
            resolvedEvadeTargetRootPos = originPos;
            resolvedInterceptDur = MinInterceptSec;
            resolvedSurfaceRadius = 0.5f;
            resolvedOrbitRadius = GripArmReach + 0.5f + PalmSurfaceMargin;
            resolvedIncomingDirFlat = Vector3.back;
            resolvedIntendedDriftDir = Vector3.right;
            resolvedDriftSpeed = 10f;

            if (info.Projectile == null) return false;

            // Face toward the shooter (fallback to opposite incoming projectile direction)
            Vector3 toShooter = info.ShooterAimPoint - originPos;
            toShooter.y = 0f;
            if (toShooter.sqrMagnitude < 1e-4f)
            {
                Vector3 oppVel = -info.Projectile.Velocity;
                oppVel.y = 0f;
                toShooter = oppVel.sqrMagnitude > 1e-4f ? oppVel : fallbackForward;
            }
            counterDir = toShooter.sqrMagnitude > 1e-4f ? toShooter.normalized : Vector3.forward;

            Vector3 sideRight = Vector3.Cross(Vector3.up, counterDir);
            sideRight = sideRight.sqrMagnitude > 1e-4f ? sideRight.normalized : Vector3.right;

            // Requirement 1: Non-neutral WASD directional input (all 4 cardinal directions + diagonals supported)
            Vector3 flatIn = new(dodgeInput.x, 0f, dodgeInput.z);
            if (flatIn.sqrMagnitude < 0.04f)
                return false;

            resolvedIntendedDriftDir = flatIn.normalized;
            float sideDot = Vector3.Dot(resolvedIntendedDriftDir, sideRight);

            // True projectile surface radius (0.325m Gunner cube vs 1.075m Drone monolith)
            float surfR = info.ProjectileSurfaceRadius > 0.05f
                ? info.ProjectileSurfaceRadius
                : info.Projectile.SurfaceRadius;
            resolvedSurfaceRadius = Mathf.Clamp(surfR > 0.05f ? surfR : 0.35f, 0.15f, 2.20f);
            resolvedOrbitRadius = GripArmReach + resolvedSurfaceRadius + PalmSurfaceMargin;

            // Requirement 2: Real-flight trajectory geometry (ZERO speed warping)
            Vector3 lineOrigin = info.ProjectileWorldPos;
            Vector3 inVel = info.Projectile.Velocity;
            Vector3 inVelFlat = new(inVel.x, 0f, inVel.z);
            float inSpeedFlat = inVelFlat.magnitude;
            if (inSpeedFlat < 6f)
            {
                inVelFlat = -counterDir * Mathf.Max(18f, inVel.magnitude);
                inSpeedFlat = inVelFlat.magnitude;
            }
            resolvedIncomingDirFlat = inVelFlat / inSpeedFlat;

            Vector3 toOriginFlat = originPos - lineOrigin;
            toOriginFlat.y = 0f;
            float s0 = Vector3.Dot(toOriginFlat, resolvedIncomingDirFlat);
            Vector3 abreastBulletPos = lineOrigin + resolvedIncomingDirFlat * Mathf.Max(0f, s0);
            abreastBulletPos.y = lineOrigin.y;

            float currentLateral = Vector3.Dot(originPos - abreastBulletPos, sideRight);
            float maxFlankArea = Mathf.Max(2.50f, resolvedOrbitRadius + 1.45f);
            float maxCrossOpposite = Mathf.Max(1.15f, resolvedSurfaceRadius + 0.55f);
            if (Mathf.Abs(currentLateral) > maxFlankArea)
                return false;

            // Explicit Left/Right (or diagonal) input selects grip side directly; camera-aligned forward/back
            // selects the safe side Niko is already biased toward (never crossing head-on through the cube!).
            if (Mathf.Abs(sideDot) >= MinExplicitSideDot)
            {
                resolvedEvadeSign = sideDot >= 0f ? 1f : -1f;
            }
            else
            {
                resolvedEvadeSign = currentLateral >= -0.02f ? 1f : -1f;
            }
            resolvedEvadeSideDir = sideRight * resolvedEvadeSign;

            // Never dive head-on across through the projectile's face from far on the opposite side
            if (currentLateral * resolvedEvadeSign < -maxCrossOpposite)
                return false;

            // Alongside drift velocity Niko builds by contact so he moves WITH the incoming projectile
            float vDrift = Mathf.Clamp(inSpeedFlat * 0.32f, 7.0f, 13.5f);
            float readabilityDriftFloor = inSpeedFlat - 26f * resolvedOrbitRadius;
            if (readabilityDriftFloor > vDrift)
            {
                vDrift = Mathf.Clamp(readabilityDriftFloor, vDrift, inSpeedFlat * 0.44f);
            }
            resolvedDriftSpeed = vDrift;

            // Solve true physical rendezvous time T where unmodified bullet flight meets Niko's alongside drift
            float fwdDot = Vector3.Dot(resolvedIntendedDriftDir, counterDir);
            float alongBias = Mathf.Clamp(-fwdDot * 0.30f, -0.30f, 0.30f);
            float relClosureSpeed = Mathf.Max(8f, inSpeedFlat - 0.5f * vDrift);
            float naturalT = (s0 + alongBias) / relClosureSpeed;

            if (naturalT > MaxInterceptSec)
                return false;

            float tIntercept = Mathf.Clamp(naturalT, MinInterceptSec, MaxInterceptSec);
            Vector3 predictedCatchPos = lineOrigin + inVel * tIntercept;

            Vector3 targetRootPos = predictedCatchPos + resolvedEvadeSideDir * resolvedOrbitRadius;
            targetRootPos.y = predictedCatchPos.y - CatchPalmHeightOffset;

            Vector3 evadeDeltaFlat = targetRootPos - originPos;
            evadeDeltaFlat.y = 0f;
            float maxReach = Mathf.Max(3.60f, resolvedOrbitRadius + 2.25f);
            if (evadeDeltaFlat.magnitude > maxReach)
                return false;

            resolvedInterceptBulletPos = predictedCatchPos;
            resolvedEvadeTargetRootPos = targetRootPos;
            resolvedInterceptDur = tIntercept;
            return true;
        }

        public bool CanCancelRecovery()
        {
            if (!state.CounterAttacking || !state.CounterReleased || state.CounterSlipped) return false;
            float norm = state.CounterDur > 1e-4f ? Mathf.Clamp01(state.CounterTimer / state.CounterDur) : 1f;
            return norm >= GetCancelNorm();
        }

        /// <summary>
        /// Player-controlled Beat 1 input: attempts to release and throw the spinning projectile.
        /// - When <paramref name="aim"/> is <see cref="CounterThrowAimMode.LockedTarget"/>, prioritizes the locked target.
        /// - When <paramref name="aim"/> is <see cref="CounterThrowAimMode.FreeCursorAim"/>, aims toward the resolved
        ///   mouse-cursor world point with ZERO automatic redirection or homing toward any enemy.
        /// Strictly registers ONLY while <see cref="IsReleaseWindowOpen"/> is true — early clicks during
        /// intercept/initial acceleration and late clicks after grip strain begins are completely ignored.
        /// </summary>
        public bool TryTriggerTimedRelease(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null,
            CounterThrowAim aim = default)
        {
            if (!IsSpinning || root == null)
            {
                return false;
            }

            if (!state.CounterReleaseWindowOpen)
            {
                string reason = liveSpinU < cfg.counterReleaseWindowStart ? "early" : "late";
                DevLog.Info("Counter", $"ReleaseClickIgnored reason={reason} u={liveSpinU:F2} win=[{cfg.counterReleaseWindowStart:F2},{cfg.counterReleaseWindowEnd:F2}]");
                return false;
            }

            // Capture live mid-spin pose so transitioning from ANY angle in the window into the whip-throw
            // follow-through (f36..f41) blends smoothly over ~4 frames with zero visual pop!
            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-throw", 0.065f);

            float dur = Mathf.Max(0.20f, state.CounterDur);
            state.CounterTimer = GetReleaseNorm() * dur;
            float timingProgress01 = state.CounterReleaseWindowProgress01;
            float timingSpeedScale = Mathf.Lerp(0.96f, 1.12f, timingProgress01);

            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;
            liveSlipStrain01 = 0f;
            liveExtraSpinRad = 0f;

            ReleaseCaughtProjectile(rig, root, cameraImpulse, footDust, timingSpeedScale, timingProgress01, aim);
            return true;
        }

        /// <summary>
        /// Computes an unpredictable randomized breakaway velocity when the player misses the timed release window.
        /// Guarantees the slipped projectile departs from its live accelerated speed at a meaningful angular scatter
        /// away from the shooter so missed timing never rewards a free bullseye return shot.
        /// </summary>
        public static Vector3 ComputeUnpredictableSlipVelocity(
            Vector3 liveOrbitalVel,
            Vector3 dirToShooter,
            float minYawScatterDeg,
            float maxYawScatterDeg,
            float minPitchDeg,
            float maxPitchDeg,
            float randSide01,
            float randYaw01,
            float randPitch01)
        {
            float baseSpeed = Mathf.Max(24f, liveOrbitalVel.magnitude * 0.96f);
            Vector3 flatBase = new(liveOrbitalVel.x, 0f, liveOrbitalVel.z);
            if (flatBase.sqrMagnitude < 1e-4f)
            {
                flatBase = new Vector3(dirToShooter.x, 0f, dirToShooter.z);
            }
            if (flatBase.sqrMagnitude < 1e-4f)
            {
                flatBase = Vector3.forward;
            }
            flatBase.Normalize();

            float sideSign = randSide01 >= 0.5f ? 1f : -1f;
            float minYaw = Mathf.Clamp(minYawScatterDeg, 12f, 80f);
            float maxYaw = Mathf.Clamp(maxYawScatterDeg, minYaw + 10f, 135f);
            float yawOffsetDeg = sideSign * Mathf.Lerp(minYaw, maxYaw, Mathf.Clamp01(randYaw01));
            Vector3 scatteredFlat = Quaternion.AngleAxis(yawOffsetDeg, Vector3.up) * flatBase;
            scatteredFlat.y = 0f;
            scatteredFlat = scatteredFlat.sqrMagnitude > 1e-4f ? scatteredFlat.normalized : Vector3.right;

            // Guarantee meaningful horizontal deviation away from the shooter so a botched slip never auto-hits the shooter
            Vector3 shooterFlat = new(dirToShooter.x, 0f, dirToShooter.z);
            if (shooterFlat.sqrMagnitude > 1e-4f)
            {
                shooterFlat.Normalize();
                float signedToShooter = Vector3.SignedAngle(shooterFlat, scatteredFlat, Vector3.up);
                if (Mathf.Abs(signedToShooter) < minYaw)
                {
                    float pushSign = Mathf.Abs(signedToShooter) > 1f ? Mathf.Sign(signedToShooter) : sideSign;
                    scatteredFlat = Quaternion.AngleAxis(pushSign * minYaw, Vector3.up) * shooterFlat;
                    scatteredFlat.y = 0f;
                    scatteredFlat.Normalize();
                }
            }

            float pitchDeg = Mathf.Lerp(minPitchDeg, maxPitchDeg, Mathf.Clamp01(randPitch01));
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            Vector3 finalDir = (scatteredFlat * Mathf.Cos(pitchRad) + Vector3.up * Mathf.Sin(pitchRad)).normalized;
            return finalDir * baseSpeed;
        }

        public bool TryStart(
            CharacterRigController rig,
            Transform root,
            ICounterableProjectileThreat threatSource,
            in CounterProjectileInfo info,
            Vector3 dodgeInput,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null,
            Action cancelActiveAerialAction = null)
        {
            if (!state.ActiveCapabilities.canUseAerialCounterattack) return false;
            if (root == null || library == null || library.perfectCounterThrow == null) return false;
            if (info.Projectile == null || !info.Projectile.CanBeCounterCaught) return false;
            if (state.CounterAttacking || state.IsInTraversal || state.StuntPlaying) return false;
            if (!IsEligibleAerialState(state)) return false;

            Vector3 originPos = root.position;
            Quaternion originRot = root.rotation;

            if (!TryResolveDirectionalFlankDodgeInternal(
                originPos,
                root.forward,
                dodgeInput,
                in info,
                out Vector3 counterDir,
                out Vector3 resolvedEvadeSideDir,
                out float resolvedEvadeSign,
                out Vector3 resolvedInterceptBulletPos,
                out Vector3 resolvedEvadeTargetRootPos,
                out float resolvedInterceptDur,
                out float resolvedSurfaceRadius,
                out float resolvedOrbitRadius,
                out Vector3 resolvedIncomingDirFlat,
                out Vector3 resolvedIntendedDriftDir,
                out float resolvedDriftSpeed))
            {
                return false;
            }

            Vector3 initialHorizVel = state.AirVel;
            initialHorizVel.y = 0f;
            if (initialHorizVel.sqrMagnitude < 0.04f && state.SpeedMeter > 0.1f)
            {
                initialHorizVel = state.MoveDir * state.SpeedMeter;
                initialHorizVel.y = 0f;
            }
            initialHorizVel = Vector3.ClampMagnitude(initialHorizVel, 14f);

            bool wasPhysicsAirborne = state.Airborne || state.Falling || state.JumpAirborne || state.RollAirCorkscrew || state.RollAirEvade;
            bool wasAnimatedAirFlip = state.Rolling && (state.RollBranchedFlip || state.RollPerfectJump);
            cancelActiveAerialAction?.Invoke();

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, Vector3.zero);

            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float counterYaw = Mathf.Atan2(counterDir.x, counterDir.z);
            evadeSideDir = resolvedEvadeSideDir;
            intendedDriftDir = resolvedIntendedDriftDir;
            evadeSign = resolvedEvadeSign;
            projSurfaceRadius = resolvedSurfaceRadius;
            activeOrbitRadius = resolvedOrbitRadius;
            incomingDirFlat = resolvedIncomingDirFlat;
            targetDriftSpeed = resolvedDriftSpeed;
            targetDriftVel = incomingDirFlat * targetDriftSpeed;
            bool useMirror = evadeSign < 0f;

            CharacterClipId chosenClipId = (useMirror && library.perfectCounterThrowMirror != null)
                ? CharacterClipId.PerfectCounterThrowMirror
                : CharacterClipId.PerfectCounterThrow;
            float clipDur = library.GetDuration(chosenClipId, 0.9833f);

            // Emit PerfectDodgeConfirmed with the player's chosen directional drift vector for afterimage/speed lines
            PerfectCounterConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                originPos,
                originRot,
                intendedDriftDir,
                isDirectional: true,
                expectedDuration: clipDur,
                attackId: info.AttackId,
                activatedDodgeDrive: !wasDriveOpen,
                isAerial: true));

            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-in", cfg.counterBlendIn);

            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Rolling = false;
            state.RollWeight = 0f;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirEvade = false;
            state.RollInvulnerable = false;
            state.Attacking = false;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;

            caughtProjectile = info.Projectile;
            activeThreatSource = threatSource;
            shooterTransform = info.ShooterTransform;
            shooterAimPoint = info.ShooterAimPoint;
            float inSpeed = info.Projectile.Velocity.magnitude;
            returnSpeed = info.ReturnSpeed > 1f
                ? info.ReturnSpeed
                : Mathf.Max(46f, inSpeed * cfg.counterReturnSpeedScale);
            caughtAttackId = info.AttackId;
            smearWasDriven = false;
            landFxFired = false;

            evadeStartRootPos = originPos;
            evadeStartVel = initialHorizVel;
            evadeTargetRootPos = resolvedEvadeTargetRootPos;
            interceptDur = resolvedInterceptDur;
            interceptElapsed = 0f;
            interceptActive = true;
            interceptMidLogged = false;
            gripYOffset = 0f;

            spinElapsed = 0f;
            spinTargetRad = SpinTotalRad;
            spinDur = Mathf.Clamp(0.68f, cfg.counterSpinMinDur, cfg.counterSpinMaxDur);
            spinSampleMask = 0;
            liveBodyDriftVel = initialHorizVel;
            stage2DriftVel = Vector3.zero;

            liveProjCenter = info.ProjectileWorldPos;
            liveProjVel = info.Projectile.Velocity;
            liveProjRot = liveProjVel.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(liveProjVel.normalized, Vector3.up)
                : Quaternion.LookRotation(-counterDir, Vector3.up);
            liveRadialDir = -evadeSideDir;
            livePlaneNormal = Vector3.up;
            liveGripContactPos = liveProjCenter + evadeSideDir * (projSurfaceRadius + PalmSurfaceMargin);
            liveSpinAngleDeg = 0f;
            liveExtraSpinRad = 0f;
            liveDiagonalTiltDeg = 0f;
            liveSpinU = 0f;
            liveSlipStrain01 = 0f;
            lastHandToGripError = 0f;

            // Claim projectile for real-flight flank interception (ZERO stop / teleport / velocity warp!)
            caughtProjectile.BeginCounterIntercept();
            threatSource?.NotifyProjectileCounterCaught(info.AttackId);

            MoveLandingController.ClearCounterLandingState(state);
            state.YawRad = counterYaw;
            state.CounterDir = counterDir;
            state.MoveDir = intendedDriftDir;
            state.CounterAttacking = true;
            state.CounterTimer = 0f;
            state.CounterDur = clipDur;
            state.CounterWeight = 1f;
            state.CounterInvulnerable = true;
            state.CounterCaught = false;
            state.CounterReleased = false;
            state.CounterSlipped = false;
            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;
            state.CounterSlipFlashT = 0f;
            state.CounterMirror = useMirror;
            state.CounterHitstopT = 0f;
            state.DodgeLastHitIndex = info.AttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);

            state.Airborne = true;
            state.VelY = (wasPhysicsAirborne && !wasAnimatedAirFlip)
                ? Mathf.Max(state.VelY, cfg.counterAirPopVelY * 0.55f)
                : cfg.counterGroundLaunchVelY * 0.60f;
            state.SpeedMeter = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;

            root.rotation = Quaternion.Euler(0f, counterYaw * Mathf.Rad2Deg, 0f);
            footDust?.SpawnBurst(originPos, DustBurstKind.Takeoff, -intendedDriftDir, 1.25f);
            rig?.CloakPhysics?.AddCloakGust(1.30f);
            cameraImpulse?.AddVerticalImpact(0.028f);

            DevLog.Action("Counter", "PerfectCounterStart",
                $"attackId={info.AttackId} side={(useMirror ? "LEFT-CW" : "RIGHT-CCW")} surfR={projSurfaceRadius:F2}m orbitR={activeOrbitRadius:F2}m " +
                $"inSpd={inSpeed:F1} vDrift={targetDriftSpeed:F1} intDur={interceptDur:F3}s " +
                $"driftDir=({intendedDriftDir.x:F2},{intendedDriftDir.z:F2}) " +
                $"proj=({liveProjCenter.x:F2},{liveProjCenter.y:F2},{liveProjCenter.z:F2}) niko=({originPos.x:F2},{originPos.y:F2},{originPos.z:F2})");
            return true;
        }

        /// <summary>
        /// Steps the coupled Aerial Perfect Counterattack across Stage 0 (real-flight interception + alongside drift),
        /// Stage 1 (WASD directional aerial drift + bold 42-deg diagonal redirection), and Stage 2 (elevated
        /// tangential release + momentum-carrying follow-through & aerial recovery).
        /// </summary>
        public bool Step(
            CharacterRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> moveHorizontal,
            Action<float> setRootY,
            CameraImpulseFeedback cameraImpulse = null,
            FootDustVfx footDust = null)
        {
            if (!state.CounterAttacking || root == null)
            {
                return false;
            }

            if (state.CounterHitstopT > 0f)
            {
                state.CounterHitstopT = Mathf.Max(0f, state.CounterHitstopT - dt);
                state.CounterWeight = 1f;
                return true;
            }

            float dur = Mathf.Max(0.20f, state.CounterDur);
            float catchNorm = GetCatchNorm();
            float releaseNorm = GetReleaseNorm();
            float cancelNorm = GetCancelNorm();
            float floorY = sampleFloor != null ? sampleFloor(root.position) : 0f;

            // Allow live directional curving if player continues steering WASD mid-maneuver (retains initial WASD if released)
            Vector3 flatLiveIn = new(liveInput.x, 0f, liveInput.z);
            if (flatLiveIn.sqrMagnitude > 0.04f && !state.CounterReleased)
            {
                Vector3 desiredDir = flatLiveIn.normalized;
                intendedDriftDir = Vector3.RotateTowards(intendedDriftDir, desiredDir, 110f * Mathf.Deg2Rad * dt, 0f).normalized;
                if (state.CounterCaught)
                {
                    RefreshSpinBezierDriftTargets();
                }
            }

            // =========================================================================
            // STAGE 0: Real-Flight Interception & Alongside Momentum Drift (f00..f08)
            // =========================================================================
            if (interceptActive)
            {
                if (caughtProjectile == null || (caughtProjectile is UnityEngine.Object uo && uo == null))
                {
                    interceptActive = false;
                    FinishCounter(rig, root, liveInput, hasLockTarget, toAirFall: (root.position.y - floorY) > 0.25f, floorY);
                    return false;
                }

                interceptElapsed += dt;
                float uInt = Mathf.Clamp01(interceptElapsed / Mathf.Max(1e-4f, interceptDur));
                float remTime = Mathf.Max(0f, interceptDur - interceptElapsed);

                Vector3 liveBulletPos = caughtProjectile.WorldPosition;
                Vector3 liveBulletVel = caughtProjectile.Velocity;
                liveProjCenter = liveBulletPos;
                liveProjVel = liveBulletVel;
                if (liveBulletVel.sqrMagnitude > 1e-4f)
                {
                    liveProjRot = Quaternion.LookRotation(liveBulletVel.normalized, Vector3.up);
                }

                Vector3 livePredictedCatch = liveBulletPos + liveBulletVel * remTime;
                float rawTargetRootY = livePredictedCatch.y - CatchPalmHeightOffset;
                float minRootY = floorY + 0.14f;
                float clampedTargetRootY = Mathf.Max(minRootY, rawTargetRootY);
                gripYOffset = Mathf.Clamp((clampedTargetRootY + CatchPalmHeightOffset) - livePredictedCatch.y, -0.45f * projSurfaceRadius, 0.45f * projSurfaceRadius);

                evadeTargetRootPos = livePredictedCatch + evadeSideDir * activeOrbitRadius;
                evadeTargetRootPos.y = clampedTargetRootY;

                Vector3 desiredPos = EvalCubicHermite(
                    evadeStartRootPos,
                    evadeStartVel,
                    evadeTargetRootPos,
                    targetDriftVel,
                    interceptDur,
                    uInt);
                liveBodyDriftVel = EvalCubicHermiteDeriv(
                    evadeStartRootPos,
                    evadeStartVel,
                    evadeTargetRootPos,
                    targetDriftVel,
                    interceptDur,
                    uInt);
                liveBodyDriftVel.y = 0f;

                Vector3 horizStep = new(desiredPos.x - root.position.x, 0f, desiredPos.z - root.position.z);
                if (horizStep.sqrMagnitude > 1e-8f)
                {
                    moveHorizontal?.Invoke(horizStep);
                }

                float desiredY = Mathf.Max(minRootY, desiredPos.y);
                setRootY?.Invoke(desiredY);

                liveRadialDir = -evadeSideDir;
                liveGripContactPos = liveBulletPos + evadeSideDir * (projSurfaceRadius + PalmSurfaceMargin) + Vector3.up * gripYOffset;

                state.CounterTimer = uInt * (catchNorm * dur);
                state.CounterWeight = 1f;
                state.CounterInvulnerable = true;

                if (!interceptMidLogged && uInt >= 0.5f)
                {
                    interceptMidLogged = true;
                    DevLog.Info("Counter",
                        $"InterceptMid u={uInt:F2} proj=({liveBulletPos.x:F2},{liveBulletPos.y:F2},{liveBulletPos.z:F2}) projSpd={liveBulletVel.magnitude:F1} " +
                        $"niko=({root.position.x:F2},{root.position.y:F2},{root.position.z:F2}) nikoSpd={liveBodyDriftVel.magnitude:F1}");
                }

                if (uInt >= 1f)
                {
                    TransitionInterceptToCoupledSpin(rig, root, floorY, moveHorizontal, cameraImpulse);
                }

                return true;
            }

            // =========================================================================
            // STAGE 1: Directional Aerial Drift + Accelerating Diagonal Spin (Timed LMB Release!)
            // =========================================================================
            if (!state.CounterReleased)
            {
                spinElapsed += dt;
                float u = Mathf.Clamp01(spinElapsed / Mathf.Max(0.08f, spinDur));
                liveSpinU = u;

                // 1. Exact C1 accelerating orbital angle theta(u): accelerates smoothly from spinOmega0 -> spinOmega1
                //    passing exact 3 o'clock (540 deg or 900 deg) at uWinEnd, then over-spinning into grip strain!
                float thetaRad = spinDur * (spinOmega0 * u + 0.5f * (spinOmega1 - spinOmega0) * u * u);
                float omegaLive = Mathf.Lerp(spinOmega0, spinOmega1, u);
                float phiNormToTarget = Mathf.Clamp01(thetaRad / Mathf.Max(1f, spinTargetRad));
                float phiClip = Mathf.Clamp01(thetaRad / SpinTotalRad);
                liveExtraSpinRad = Mathf.Max(0f, thetaRad - SpinTotalRad);
                liveSpinAngleDeg = evadeSign * (thetaRad * Mathf.Rad2Deg);

                // 2. Sync clip frames f08..f36 1:1 to physical normalized angle phiClip (extra spin > 540 deg
                //    continues seamlessly around livePlaneNormal in ApplyPostPose so body never freezes!)
                float disc = SpinPhiLinear * SpinPhiLinear + 4f * SpinPhiQuad * phiClip;
                float sAnim = (-SpinPhiLinear + Mathf.Sqrt(Mathf.Max(0f, disc))) / (2f * SpinPhiQuad);
                state.CounterTimer = Mathf.Lerp(catchNorm * dur, releaseNorm * dur, Mathf.Clamp01(sAnim));
                state.CounterWeight = 1f;
                state.CounterInvulnerable = true;

                // 3. Timed Release Window (Beat 1): open ONLY during [counterReleaseWindowStart, counterReleaseWindowEnd]
                float winStart = Mathf.Clamp(cfg.counterReleaseWindowStart, 0.15f, 0.70f);
                float winEnd = Mathf.Clamp(cfg.counterReleaseWindowEnd, winStart + 0.12f, 0.94f);
                bool inReleaseWindow = u >= winStart && u <= winEnd;
                state.CounterReleaseWindowOpen = inReleaseWindow;
                state.CounterReleaseWindowProgress01 = inReleaseWindow
                    ? Mathf.Clamp01((u - winStart) / Mathf.Max(1e-4f, winEnd - winStart))
                    : 0f;
                liveSlipStrain01 = u > winEnd
                    ? Mathf.Clamp01((u - winEnd) / Mathf.Max(1e-4f, 1f - winEnd))
                    : 0f;

                // 4. Coupled directional aerial drift C_xz(u) via exact C1 Cubic Bezier velocity integral:
                //    V(0) == spinVel0 (exact incoming momentum alignment -> 0 m/s kink at catch!)
                //    Surges strongly into intendedDriftDir across the swing -> carries full body through mid-air!
                float om = 1f - u;
                float om2 = om * om;
                float u2 = u * u;
                float u3 = u2 * u;
                float u4 = u3 * u;

                Vector3 pivotVelXZ = (om2 * om) * spinVel0
                                   + (3f * u * om2) * spinVel1
                                   + (3f * u2 * om) * spinVel2
                                   + u3 * spinVel3;
                float i0 = u - 1.5f * u2 + u3 - 0.25f * u4;
                float i1 = 1.5f * u2 - 2f * u3 + 0.75f * u4;
                float i2 = u3 - 0.75f * u4;
                float i3 = 0.25f * u4;
                Vector3 desiredPivotXZ = spinPivotStartXZ + (spinVel0 * i0 + spinVel1 * i1 + spinVel2 * i2 + spinVel3 * i3) * spinDur;
                liveBodyDriftVel = pivotVelXZ;

                // Smooth C1 vertical aerial ascent C_y(u) giving clean ground clearance for the 42-deg low swoop
                // and a strong visual height climb from low-flank catch -> elevated diagonal overhand release!
                float pivotY = EvalScalarCubicHermite(spinPivotStartY, spinPivotStartVelY, spinPivotEndY, spinPivotEndVelY, spinDur, u);
                float pivotVelY = EvalScalarCubicHermiteDeriv(spinPivotStartY, spinPivotStartVelY, spinPivotEndY, spinPivotEndVelY, spinDur, u);

                Vector3 rootHorizStep = new(desiredPivotXZ.x - root.position.x, 0f, desiredPivotXZ.z - root.position.z);
                if (rootHorizStep.sqrMagnitude > 1e-8f)
                {
                    moveHorizontal?.Invoke(rootHorizStep);
                }

                float desiredRootY = Mathf.Max(floorY + 0.14f, pivotY - CatchPalmHeightOffset + gripYOffset);
                setRootY?.Invoke(desiredRootY);
                state.VelY = pivotVelY;
                state.Airborne = true;

                // Read back actual post-collision root XZ so Niko & cube stay coupled even near walls
                Vector3 actualPivot = new(root.position.x, pivotY, root.position.z);

                // 5. Bold 42-deg -> 26-deg low-catch-to-high-throw diagonal orthonormal basis (phi-indexed 1:1 with clip!)
                float tiltDeg = EvalDiagonalTiltDegFromPhi(phiNormToTarget);
                liveDiagonalTiltDeg = tiltDeg;
                float tiltRad = tiltDeg * Mathf.Deg2Rad;

                float sSmooth = 3f * u2 - 2f * u3;
                Vector3 spinForward = Vector3.Slerp(-incomingDirFlat, state.CounterDir, sSmooth);
                spinForward.y = 0f;
                spinForward = spinForward.sqrMagnitude > 1e-4f ? spinForward.normalized : state.CounterDir;
                Vector3 spinSide = Vector3.Cross(Vector3.up, spinForward).normalized * evadeSign;

                // Low on catch flank (+e1: -spinSide, -up) -> soaring HIGH on throw flank (-e1: +spinSide, +up)!
                Vector3 e1 = -Mathf.Cos(tiltRad) * spinSide - Mathf.Sin(tiltRad) * Vector3.up;
                Vector3 e2 = -spinForward;
                Vector3 planeNormal = (-Mathf.Sin(tiltRad) * spinSide + Mathf.Cos(tiltRad) * Vector3.up).normalized;
                livePlaneNormal = planeNormal;

                float cosT = Mathf.Cos(thetaRad);
                float sinT = Mathf.Sin(thetaRad);
                Vector3 radialDir = (cosT * e1 + sinT * e2).normalized;
                Vector3 tangentDir = (-sinT * e1 + cosT * e2).normalized;

                liveRadialDir = radialDir;
                liveSwingTangentDir = tangentDir;
                liveProjCenter = actualPivot + radialDir * activeOrbitRadius;
                float minProjY = floorY + projSurfaceRadius + 0.08f;
                if (liveProjCenter.y < minProjY)
                {
                    liveProjCenter.y = minProjY;
                }

                liveProjVel = pivotVelXZ + Vector3.up * pivotVelY + tangentDir * (omegaLive * activeOrbitRadius);
                liveProjRot = tangentDir.sqrMagnitude > 1e-4f
                    ? Quaternion.LookRotation(tangentDir, planeNormal)
                    : Quaternion.LookRotation(state.CounterDir, Vector3.up);

                // Explicit grip contact anchor on the projectile's actual flat inner side wall
                // (begins pulling slightly outward during post-window over-spin grip strain)
                float slipPullOut = liveSlipStrain01 * 0.09f;
                liveGripContactPos = liveProjCenter - radialDir * (projSurfaceRadius + PalmSurfaceMargin - slipPullOut) + Vector3.up * gripYOffset;

                caughtProjectile?.UpdateCounterHold(liveProjCenter, liveProjRot, liveProjVel, liveSpinAngleDeg);

                LogSpinMilestoneIfNeeded(u, pivotVelXZ, root.position);

                // Missed the timed LMB release window -> centrifugal grip breaks & projectile slips unpredictably!
                if (u >= 1f)
                {
                    TriggerGripSlip(rig, root, cameraImpulse, footDust);
                }

                return true;
            }

            // =========================================================================
            // STAGE 2: Post-Throw Whip Recoil OR Grip-Slip Off-Balance Reaction + Timed Landing Window!
            // =========================================================================
            state.CounterTimer += dt;
            float norm = Mathf.Clamp01(state.CounterTimer / dur);
            state.CounterWeight = 1f;
            state.CounterInvulnerable = !state.CounterSlipped && norm <= Mathf.Min(0.84f, releaseNorm + 0.14f);

            // Carry directional aerial momentum smoothly out of release/slip with subtle air drag + kickback
            if (flatLiveIn.sqrMagnitude > 0.04f && state.Airborne)
            {
                float steerAccel = state.CounterSlipped ? 2.4f : 4.0f;
                stage2DriftVel += flatLiveIn.normalized * (steerAccel * dt);
                stage2DriftVel = Vector3.ClampMagnitude(stage2DriftVel, 11.5f);
            }
            float drag = state.Airborne ? 1.85f : 7.5f;
            stage2DriftVel *= Mathf.Exp(-drag * dt);

            Vector3 stage2Vel = stage2DriftVel;
            if (!state.CounterSlipped && norm > releaseNorm && norm <= releaseNorm + 0.22f)
            {
                float recU = Mathf.Clamp01((norm - releaseNorm) / 0.22f);
                float recEnv = Mathf.Sin(Mathf.PI * recU);
                // Subtle tactile throw kickback without erasing the player's directional WASD aerial carry!
                stage2Vel -= state.CounterDir * (cfg.counterRecoilBackSpeed * 0.35f * recEnv);
            }
            else if (state.CounterSlipped && norm <= 0.45f)
            {
                float slipRecEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(norm / 0.45f));
                stage2Vel -= state.CounterDir * (cfg.counterRecoilBackSpeed * 0.42f * slipRecEnv);
            }
            liveBodyDriftVel = stage2Vel;
            state.CounterLandingCarryVel = stage2DriftVel;
            if (stage2Vel.sqrMagnitude > 1e-5f)
            {
                moveHorizontal?.Invoke(stage2Vel * dt);
            }

            float grav = cfg.fallGravity;
            float prevY = root.position.y;
            float nextY = prevY + state.VelY * dt - 0.5f * grav * dt * dt;
            state.VelY -= grav * dt;

            state.CounterLandingPeakY = Mathf.Max(state.CounterLandingPeakY, nextY);
            MoveLandingController.UpdateCounterLandingPreWindow(state, cfg, nextY, floorY);

            bool touchedFloor = nextY <= floorY + 0.02f && state.VelY <= 0f;
            if (touchedFloor)
            {
                float impactVy = Mathf.Abs(state.VelY);
                setRootY?.Invoke(floorY);
                state.VelY = 0f;
                state.Airborne = false;

                if (state.CounterLandingPending && landingLoco != null)
                {
                    Vector3 carryVel = stage2DriftVel;
                    carryVel.y = 0f;
                    FinishCounterToTimedLanding(rig, root, cameraImpulse, footDust, impactVy, carryVel, liveInput);
                    return false;
                }

                if (!landFxFired && (state.CounterSlipped || norm >= releaseNorm + 0.05f))
                {
                    landFxFired = true;
                    footDust?.SpawnBurst(root.position, DustBurstKind.Land, -intendedDriftDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.040f);
                }

                bool hasMove = liveInput.sqrMagnitude > 0.04f;
                if (norm >= cancelNorm && (hasMove || norm >= 0.96f))
                {
                    FinishCounter(rig, root, liveInput, hasLockTarget, toAirFall: false, floorY);
                    return false;
                }
            }
            else
            {
                setRootY?.Invoke(nextY);
            }

            if (norm < 1f)
            {
                return true;
            }

            bool stillHighAboveFloor = (root.position.y - floorY) > 0.25f;
            if (!stillHighAboveFloor && state.CounterLandingPending && landingLoco != null)
            {
                float impactVy = Mathf.Max(Mathf.Abs(state.VelY), cfg.hardLandMinImpactVy + 1.0f);
                setRootY?.Invoke(floorY);
                state.VelY = 0f;
                state.Airborne = false;
                Vector3 carryVel = stage2DriftVel;
                carryVel.y = 0f;
                FinishCounterToTimedLanding(rig, root, cameraImpulse, footDust, impactVy, carryVel, liveInput);
                return false;
            }

            FinishCounter(rig, root, liveInput, hasLockTarget, toAirFall: stillHighAboveFloor, floorY);
            return false;
        }

        private void TransitionInterceptToCoupledSpin(
            CharacterRigController rig,
            Transform root,
            float floorY,
            Action<Vector3> moveHorizontal,
            CameraImpulseFeedback cameraImpulse)
        {
            interceptActive = false;
            state.CounterCaught = true;
            state.CounterHitstopT = 0f;

            Vector3 liveBulletPos = caughtProjectile != null ? caughtProjectile.WorldPosition : liveProjCenter;
            Vector3 liveBulletVel = caughtProjectile != null ? caughtProjectile.Velocity : liveProjVel;
            float vInSpeed = Mathf.Max(12f, liveBulletVel.magnitude);
            Vector3 liveInFlat = new(liveBulletVel.x, 0f, liveBulletVel.z);
            if (liveInFlat.sqrMagnitude > 1e-4f)
            {
                incomingDirFlat = liveInFlat.normalized;
            }

            Vector3 exactPivotPos = liveBulletPos + evadeSideDir * activeOrbitRadius;
            Vector3 gapDelta = new(exactPivotPos.x - root.position.x, 0f, exactPivotPos.z - root.position.z);
            float posGap = gapDelta.magnitude;
            if (gapDelta.sqrMagnitude > 1e-8f)
            {
                moveHorizontal?.Invoke(gapDelta);
            }
            spinPivotStartXZ = new Vector3(root.position.x, 0f, root.position.z);

            Vector3 postMoveFlat = new(liveBulletPos.x - root.position.x, 0f, liveBulletPos.z - root.position.z);
            float postMoveDist = postMoveFlat.magnitude;
            if (postMoveDist > projSurfaceRadius + 0.25f)
            {
                activeOrbitRadius = postMoveDist;
            }

            // Solve exact C1 entry & accelerating angular velocities so the timed click window has real human reaction time!
            float vInFlatSpeed = Mathf.Max(12f, new Vector2(liveBulletVel.x, liveBulletVel.z).magnitude);
            float vDriftActual = Mathf.Clamp(targetDriftSpeed, 6.0f, vInFlatSpeed * 0.45f);
            spinOmega0 = Mathf.Clamp((vInFlatSpeed - vDriftActual) / Mathf.Max(0.45f, activeOrbitRadius), 8.0f, 28.0f);
            vDriftActual = Mathf.Max(0f, vInFlatSpeed - spinOmega0 * activeOrbitRadius);

            float targetOrbitalEndSpeed = Mathf.Max(vInFlatSpeed * 1.18f, returnSpeed - 1.5f);
            spinOmega1 = Mathf.Clamp(targetOrbitalEndSpeed / Mathf.Max(0.45f, activeOrbitRadius), spinOmega0 * 1.35f, 44.0f);

            // Reach exact 3 o'clock (540 deg or 900 deg for very fast small bullets) at uWinEnd so the
            // player always gets a responsive ~0.30-0.36s reactive release window before over-spin grip break!
            float uWinEnd = Mathf.Clamp(cfg.counterReleaseWindowEnd, 0.55f, 0.92f);
            float denom = spinOmega0 * uWinEnd + 0.5f * (spinOmega1 - spinOmega0) * uWinEnd * uWinEnd;
            spinTargetRad = SpinTotalRad;
            float rawT = spinTargetRad / Mathf.Max(6f, denom);
            if (rawT < cfg.counterSpinMinDur * 0.88f)
            {
                spinTargetRad = SpinTotalRad + 2f * Mathf.PI; // 900 deg (2.5 turns) — exact same 3 o'clock release alignment!
                rawT = spinTargetRad / Mathf.Max(6f, denom);
            }
            spinDur = Mathf.Clamp(rawT, cfg.counterSpinMinDur, cfg.counterSpinMaxDur);

            float reqOmega1 = spinOmega0 + (2f * ((spinTargetRad / spinDur) - spinOmega0 * uWinEnd)) / Mathf.Max(0.1f, uWinEnd * uWinEnd);
            if (reqOmega1 >= spinOmega0 * 1.25f)
            {
                spinOmega1 = Mathf.Clamp(reqOmega1, spinOmega0 * 1.25f, 48f);
            }
            spinElapsed = 0f;
            liveExtraSpinRad = 0f;
            liveSlipStrain01 = 0f;
            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;

            // Directional aerial body carry speeds scaled by incoming projectile momentum
            spinCarryPeakSpeed = Mathf.Clamp(vInFlatSpeed * 0.38f, 11.5f, 15.5f);
            spinCarryExitSpeed = Mathf.Clamp(spinCarryPeakSpeed * 0.62f, 7.2f, 9.8f);
            spinVel0 = incomingDirFlat * vDriftActual;
            RefreshSpinBezierDriftTargets();

            // Vertical C1 aerial lift so the bold 42-deg low swoop clears the floor cleanly AND the swing
            // rises dramatically from low-flank catch -> elevated diagonal overhand release!
            spinPivotStartY = liveBulletPos.y;
            spinPivotStartVelY = liveBulletVel.y;
            float diagVertSpan = activeOrbitRadius * Mathf.Sin(MaxDiagonalTiltDeg * Mathf.Deg2Rad);
            float minSafePivotY = floorY + projSurfaceRadius + diagVertSpan + 0.16f;
            spinPivotEndY = Mathf.Max(spinPivotStartY + 0.85f, minSafePivotY);
            spinPivotEndVelY = 1.4f;

            liveProjCenter = liveBulletPos;
            liveProjVel = liveBulletVel;
            liveProjRot = liveBulletVel.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(liveBulletVel.normalized, Vector3.up)
                : Quaternion.LookRotation(incomingDirFlat, Vector3.up);
            liveRadialDir = -evadeSideDir;
            liveSwingTangentDir = incomingDirFlat.sqrMagnitude > 1e-4f ? incomingDirFlat : state.CounterDir;
            liveGripContactPos = liveProjCenter - liveRadialDir * (projSurfaceRadius + PalmSurfaceMargin) + Vector3.up * gripYOffset;
            liveSpinAngleDeg = 0f;
            liveDiagonalTiltDeg = 0f;
            liveSpinU = 0f;

            caughtProjectile?.BeginCounterCatch(liveBulletPos);
            caughtProjectile?.UpdateCounterHold(liveProjCenter, liveProjRot, liveProjVel, 0f);

            rig?.CloakPhysics?.AddCloakGust(1.25f);
            cameraImpulse?.AddVerticalImpact(0.018f);

            Vector3 orbitStartVel = spinVel0 + Vector3.up * spinPivotStartVelY + incomingDirFlat * (spinOmega0 * activeOrbitRadius);
            float velJump = Vector3.Distance(liveBulletVel, orbitStartVel);
            DevLog.Action("Counter", "ProjectileFlankCaught",
                $"attackId={caughtAttackId} side={(state.CounterMirror ? "LEFT-CW" : "RIGHT-CCW")} intDur={interceptDur:F3}s " +
                $"rootGap={posGap:F3}m vIn={vInSpeed:F1} vOrbit0={orbitStartVel.magnitude:F1} velJump={velJump:F2}m/s " +
                $"driftDir=({intendedDriftDir.x:F2},{intendedDriftDir.z:F2}) carryPeak={spinCarryPeakSpeed:F1} " +
                $"pivY={spinPivotStartY:F2}->{spinPivotEndY:F2} spinDur={spinDur:F3}s");
        }

        private void RefreshSpinBezierDriftTargets()
        {
            spinVel1 = intendedDriftDir * spinCarryPeakSpeed;
            spinVel2 = intendedDriftDir * (spinCarryPeakSpeed * 0.92f);
            spinVel3 = intendedDriftDir * spinCarryExitSpeed;
        }

        private void LogSpinMilestoneIfNeeded(float u, Vector3 pivotVelXZ, Vector3 nikoPos)
        {
            int bucket = u >= 0.75f ? 3 : (u >= 0.50f ? 2 : (u >= 0.25f ? 1 : 0));
            if (bucket == 0) return;
            int bit = 1 << bucket;
            if ((spinSampleMask & bit) != 0) return;
            spinSampleMask |= bit;
            DevLog.Info("Counter",
                $"SpinSample u={u:F2} theta={liveSpinAngleDeg:F0}deg tilt={liveDiagonalTiltDeg:F1}deg " +
                $"projSpd={liveProjVel.magnitude:F1} niko=({nikoPos.x:F2},{nikoPos.y:F2},{nikoPos.z:F2}) " +
                $"nikoVel=({pivotVelXZ.x:F1},{pivotVelXZ.z:F1}) proj=({liveProjCenter.x:F2},{liveProjCenter.y:F2},{liveProjCenter.z:F2}) gripErr={lastHandToGripError:F3}m");
        }

        /// <summary>
        /// Runs in LateUpdate AFTER PlayableGraph evaluates bones:
        ///   1. Applies subtle physics-driven inertia banking into the live WASD directional drift vector so
        ///      Niko's hips, torso, shoulders, and trailing legs visually respond to his aerial displacement.
        ///   2. Settles Niko's catching palm onto the projectile's flat side-wall grip anchor via analytical
        ///      2-bone arm IK without ever pulling or magnetizing the projectile.
        ///   3. Drives progressive throwing-arm smear through the 42-deg diagonal redirection & release whip.
        /// </summary>
        public void ApplyPostPose(CharacterRigController rig, Transform root, StylizedSkinnedSmear armSmear, float dt)
        {
            if (!state.CounterAttacking)
            {
                if (smearWasDriven && armSmear != null)
                {
                    armSmear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                return;
            }

            if (rig != null)
            {
                // 1. Dynamic whole-body inertia banking into the live WASD directional aerial drift
                ApplyDirectionalDriftBanking(rig, liveBodyDriftVel, state.CounterReleased ? 0.80f : 1.0f);

                // 1b. Continuous extra orbital rotation around livePlaneNormal whenever fast spin or over-spin
                //     strain sweeps past the clip's 540-deg f36 pose (zero freeze / zero snap!).
                if (!state.CounterReleased && state.CounterCaught && liveExtraSpinRad > 1e-4f)
                {
                    if (rig.TryGetBone("Hips", out Transform hips) && hips != null)
                    {
                        float extraDeg = -evadeSign * (liveExtraSpinRad * Mathf.Rad2Deg);
                        hips.rotation = Quaternion.AngleAxis(extraDeg, livePlaneNormal) * hips.rotation;
                    }
                }

                // 2. Analytical 2-bone arm IK settling catching palm onto liveGripContactPos (ZERO projectile pull!)
                if (!state.CounterReleased)
                {
                    float ikWeight = 0f;
                    if (interceptActive)
                    {
                        float uInt = Mathf.Clamp01(interceptElapsed / Mathf.Max(1e-4f, interceptDur));
                        if (uInt > 0.65f)
                        {
                            float t = (uInt - 0.65f) / 0.35f;
                            ikWeight = (t * t * (3f - 2f * t)) * 0.65f;
                        }
                    }
                    else if (state.CounterCaught)
                    {
                        float rampIn = Mathf.Clamp01(spinElapsed / 0.035f);
                        float wIn = 0.65f + 0.35f * (rampIn * rampIn * (3f - 2f * rampIn));
                        // During post-window over-spin grip strain, grip weakens visibly right before slipping loose
                        float wOut = 1f - liveSlipStrain01 * 0.42f;
                        ikWeight = wIn * wOut;
                    }

                    if (ikWeight > 1e-3f)
                    {
                        lastHandToGripError = ApplyTwoBoneArmGripIK(rig, state.CounterMirror, liveGripContactPos, ikWeight);
                    }

                    // 2b. Visibly telegraph escalating centrifugal grip-strain struggle right before slip break!
                    if (liveSlipStrain01 > 1e-3f)
                    {
                        ApplyGripStrainTremor(rig, state.CounterMirror, liveSlipStrain01, spinElapsed);
                    }
                }
            }

            // 3. Progressive throwing-arm smear across the diagonal redirection -> whip release (suppressed on slip)
            float dur = Mathf.Max(0.20f, state.CounterDur);
            float norm = Mathf.Clamp01(state.CounterTimer / dur);
            if (armSmear != null)
            {
                float catchNormSmear = GetCatchNorm();
                float releaseNorm = GetReleaseNorm();
                bool inSwingArc = !state.CounterSlipped && state.CounterCaught && norm >= (catchNormSmear + 0.04f) && norm <= (releaseNorm + 0.08f);
                if (inSwingArc)
                {
                    float swingRamp = Mathf.Clamp01((norm - catchNormSmear) / Mathf.Max(0.10f, releaseNorm - catchNormSmear));
                    bool inHitstop = state.CounterHitstopT > 0f;
                    SmearArmSide smearSide = state.CounterMirror ? SmearArmSide.Left : SmearArmSide.Right;
                    armSmear.SheenColor = state.CounterReleaseWindowOpen
                        ? new Color(1.0f, 0.90f, 0.50f, 1f)
                        : CounterThrowSmearSheen;
                    float lagRate = inHitstop ? 22f : Mathf.Lerp(13.5f, 6.4f, swingRamp);
                    float lagStrength = inHitstop ? 0.55f : Mathf.Lerp(0.68f, state.CounterReleaseWindowOpen ? 1.48f : 1.25f, swingRamp);
                    armSmear.StepLag(dt, lagRate, lagStrength, smearSide);
                    smearWasDriven = true;
                }
                else if (smearWasDriven)
                {
                    armSmear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
            }
        }

        public void Cancel(CharacterRigController rig, StylizedSkinnedSmear armSmear)
        {
            if (caughtProjectile != null)
            {
                if (interceptActive)
                {
                    caughtProjectile.CancelCounterIntercept();
                }
                else if (!state.CounterReleased)
                {
                    Vector3 slipVel = ComputeUnpredictableSlipVelocity(
                        liveProjVel,
                        state.CounterDir,
                        cfg.counterSlipMinScatterYawDeg,
                        cfg.counterSlipMaxScatterYawDeg,
                        cfg.counterSlipMinPitchDeg,
                        cfg.counterSlipMaxPitchDeg,
                        NextRandom01(),
                        NextRandom01(),
                        NextRandom01());
                    caughtProjectile.ReleaseCounterSlip(liveProjCenter, slipVel);
                }
            }

            caughtProjectile = null;
            activeThreatSource = null;
            shooterTransform = null;
            interceptActive = false;
            interceptElapsed = 0f;
            spinElapsed = 0f;
            liveExtraSpinRad = 0f;
            liveSlipStrain01 = 0f;
            liveBodyDriftVel = Vector3.zero;
            stage2DriftVel = Vector3.zero;
            state.CounterAttacking = false;
            state.CounterTimer = 0f;
            state.CounterWeight = 0f;
            state.CounterInvulnerable = false;
            state.CounterCaught = false;
            state.CounterReleased = false;
            state.CounterSlipped = false;
            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;
            state.CounterHitstopT = 0f;
            MoveLandingController.ClearCounterLandingState(state);
            if (smearWasDriven && armSmear != null)
            {
                armSmear.ResetSmear(SmearArmSide.Both);
                smearWasDriven = false;
            }
        }

        private float NextRandom01()
        {
            return Random01Provider != null ? Mathf.Clamp01(Random01Provider()) : UnityEngine.Random.value;
        }

        private void ArmCounterLandingRecovery(Transform root, Vector3 carryVel)
        {
            state.CounterLandingPending = true;
            state.CounterLandingWindowOpen = false;
            state.CounterLandingWindowProgress01 = 0f;
            state.CounterLandingRollPressed = false;
            state.CounterLandingPostGraceT = 0f;
            Vector3 flatCarry = new(carryVel.x, 0f, carryVel.z);
            state.CounterLandingCarryVel = flatCarry;
            state.CounterLandingPeakY = root != null ? root.position.y : 2.0f;
        }

        private void ReleaseCaughtProjectile(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float timingSpeedScale,
            float timingProgress01,
            CounterThrowAim aim)
        {
            state.CounterReleased = true;
            state.CounterSlipped = false;
            state.CounterHitstopT = cfg.counterReleaseHitstopSec;

            // Carry live directional aerial momentum cleanly out of the diagonal swing into Stage 2!
            stage2DriftVel = liveBodyDriftVel;
            if (stage2DriftVel.sqrMagnitude < 1f)
            {
                stage2DriftVel = intendedDriftDir * spinCarryExitSpeed;
            }

            // Release from exact live elevated diagonal orbital position (zero inward wrist snap!)
            Vector3 releasePos = liveProjCenter;
            float preReleaseSnap = caughtProjectile != null ? Vector3.Distance(caughtProjectile.WorldPosition, releasePos) : 0f;
            float orbitalExitSpeed = liveProjVel.magnitude;

            Vector3 liveTarget;
            Transform releaseTargetRoot;
            ICounterableProjectileThreat hitNotifyThreat = activeThreatSource;
            string aimTag;

            if (aim.Mode == CounterThrowAimMode.LockedTarget && aim.LockedTargetRoot != null)
            {
                releaseTargetRoot = aim.LockedTargetRoot;
                liveTarget = aim.AimWorldPoint;
                aimTag = $"LOCKED({releaseTargetRoot.name})";

                bool lockedIsOriginalShooter = shooterTransform != null &&
                    (releaseTargetRoot == shooterTransform || releaseTargetRoot.IsChildOf(shooterTransform) || shooterTransform.IsChildOf(releaseTargetRoot));
                if (!lockedIsOriginalShooter)
                {
                    hitNotifyThreat = releaseTargetRoot.GetComponentInParent<ICounterableProjectileThreat>();
                }
            }
            else if (aim.Mode == CounterThrowAimMode.FreeCursorAim)
            {
                // Unlocked free-aim: launch strictly toward the mouse cursor's world aim point with ZERO homing
                // and ZERO automatic redirection toward the original shooter or any nearby enemy!
                releaseTargetRoot = null;
                Vector3 rawDelta = aim.AimWorldPoint - releasePos;
                if (rawDelta.sqrMagnitude < 0.25f)
                {
                    Vector3 fallbackDir = aim.FallbackDirection.sqrMagnitude > 1e-4f
                        ? aim.FallbackDirection.normalized
                        : state.CounterDir;
                    liveTarget = releasePos + fallbackDir * 24f;
                }
                else
                {
                    liveTarget = aim.AimWorldPoint;
                }
                aimTag = "CURSOR";
            }
            else
            {
                // Default fallback (used by legacy/headless callers without camera/cursor context)
                releaseTargetRoot = shooterTransform;
                liveTarget = shooterTransform != null
                    ? new Vector3(shooterTransform.position.x, shooterAimPoint.y, shooterTransform.position.z)
                    : shooterAimPoint;
                aimTag = "SHOOTER";
            }

            Vector3 throwDir = liveTarget - releasePos;
            throwDir = throwDir.sqrMagnitude > 1e-4f ? throwDir.normalized : state.CounterDir;
            float finalReturnSpeed = Mathf.Max(returnSpeed * timingSpeedScale, orbitalExitSpeed * 1.05f);

            // Orient Niko's throw follow-through & recoil cleanly toward the chosen throw direction!
            Vector3 flatThrowDir = new(throwDir.x, 0f, throwDir.z);
            if (flatThrowDir.sqrMagnitude > 1e-4f)
            {
                flatThrowDir.Normalize();
                state.CounterDir = flatThrowDir;
                state.YawRad = Mathf.Atan2(flatThrowDir.x, flatThrowDir.z);
                if (root != null)
                {
                    root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                }
            }

            ICounterableProjectileThreat threatRef = hitNotifyThreat;
            int atkId = caughtAttackId;
            if (caughtProjectile != null)
            {
                caughtProjectile.ReleaseCounterThrow(
                    releasePos,
                    liveTarget,
                    releaseTargetRoot,
                    finalReturnSpeed,
                    hitPoint => threatRef?.NotifyCounterProjectileHit(atkId, hitPoint));
                caughtProjectile = null;
            }

            state.VelY = Mathf.Max(state.VelY, 2.2f);
            ArmCounterLandingRecovery(root, stage2DriftVel);

            footDust?.SpawnBurst(root.position, DustBurstKind.Takeoff, -intendedDriftDir, 1.25f);
            rig?.CloakPhysics?.AddCloakGust(1.45f);
            cameraImpulse?.AddShake(0.11f);
            cameraImpulse?.AddVerticalImpact(0.048f);

            OnCounterThrowReleased?.Invoke(releasePos, throwDir);
            Vector3 netDisp = root.position - evadeStartRootPos;
            DevLog.Action("Counter", "PerfectCounterReleased",
                $"attackId={atkId} aim={aimTag} side={(state.CounterMirror ? "LEFT-CW" : "RIGHT-CCW")} timedWin={timingProgress01:F2} orbSpd={orbitalExitSpeed:F1} " +
                $"retSpd={finalReturnSpeed:F1} snapDist={preReleaseSnap:F3}m relTilt={liveDiagonalTiltDeg:F1}deg " +
                $"nikoDisp=({netDisp.x:F2},{netDisp.y:F2},{netDisp.z:F2}) carryVel=({stage2DriftVel.x:F1},{stage2DriftVel.z:F1}) " +
                $"pos=({releasePos.x:F2},{releasePos.y:F2},{releasePos.z:F2}) target=({liveTarget.x:F2},{liveTarget.y:F2},{liveTarget.z:F2}) dir=({throwDir.x:F2},{throwDir.y:F2},{throwDir.z:F2})");
        }

        private void TriggerGripSlip(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            state.CounterReleased = true;
            state.CounterSlipped = true;
            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;
            state.CounterSlipFlashT = 0.85f;
            state.CounterHitstopT = 0f;
            liveSlipStrain01 = 0f;
            liveExtraSpinRad = 0f;

            // Seamless live pose bridge from over-spin strain into the dedicated grip-slip reaction clip!
            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-slip", 0.055f);

            bool hasSlipClip = library != null &&
                               (state.CounterMirror ? (library.perfectCounterSlipMirror != null || library.perfectCounterSlip != null) : library.perfectCounterSlip != null);
            if (hasSlipClip)
            {
                CharacterClipId slipId = (state.CounterMirror && library.perfectCounterSlipMirror != null)
                    ? CharacterClipId.PerfectCounterSlipMirror
                    : CharacterClipId.PerfectCounterSlip;
                state.CounterDur = library.GetDuration(slipId, 0.6500f);
                state.CounterTimer = 0f;
            }
            else
            {
                float dur = Mathf.Max(0.20f, state.CounterDur);
                state.CounterTimer = GetReleaseNorm() * dur;
            }

            // Compute unpredictable randomized breakaway trajectory from live orbital state!
            Vector3 releasePos = liveProjCenter;
            Vector3 liveTarget = shooterTransform != null
                ? new Vector3(shooterTransform.position.x, shooterAimPoint.y, shooterTransform.position.z)
                : shooterAimPoint;
            Vector3 toShooter = liveTarget - releasePos;
            Vector3 slipVel = ComputeUnpredictableSlipVelocity(
                liveProjVel,
                toShooter.sqrMagnitude > 1e-4f ? toShooter.normalized : state.CounterDir,
                cfg.counterSlipMinScatterYawDeg,
                cfg.counterSlipMaxScatterYawDeg,
                cfg.counterSlipMinPitchDeg,
                cfg.counterSlipMaxPitchDeg,
                NextRandom01(),
                NextRandom01(),
                NextRandom01());

            if (caughtProjectile != null)
            {
                caughtProjectile.ReleaseCounterSlip(releasePos, slipVel);
                caughtProjectile = null;
            }

            // Niko gets thrown off-balance backward-sideways while retaining partial directional drift
            Vector3 baseDrift = liveBodyDriftVel.sqrMagnitude > 0.5f
                ? liveBodyDriftVel * 0.72f
                : intendedDriftDir * (spinCarryExitSpeed * 0.65f);
            stage2DriftVel = baseDrift - state.CounterDir * 2.8f;
            stage2DriftVel.y = 0f;
            state.VelY = Mathf.Max(state.VelY, 2.0f);

            // Beat 2 landing roll recovery stays independently available even after a grip slip!
            ArmCounterLandingRecovery(root, stage2DriftVel);

            footDust?.SpawnBurst(root.position, DustBurstKind.Takeoff, -slipVel.normalized, 0.85f);
            rig?.CloakPhysics?.AddCloakGust(1.30f);
            cameraImpulse?.AddShake(0.14f);
            cameraImpulse?.AddVerticalImpact(0.036f);

            OnCounterGripSlipped?.Invoke(releasePos, slipVel);
            DevLog.Action("Counter", "PerfectCounterGripSlip",
                $"attackId={caughtAttackId} side={(state.CounterMirror ? "LEFT-CW" : "RIGHT-CCW")} " +
                $"slipPos=({releasePos.x:F2},{releasePos.y:F2},{releasePos.z:F2}) slipVel=({slipVel.x:F1},{slipVel.y:F1},{slipVel.z:F1}) " +
                $"nikoCarry=({stage2DriftVel.x:F1},{stage2DriftVel.z:F1})");
        }

        private void FinishCounterToTimedLanding(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            float impactVy,
            Vector3 carryVel,
            Vector3 liveInput)
        {
            caughtProjectile = null;
            activeThreatSource = null;
            shooterTransform = null;
            interceptActive = false;

            state.CounterAttacking = false;
            state.CounterWeight = 0f;
            state.CounterInvulnerable = false;
            state.CounterHitstopT = 0f;
            state.CounterReleaseWindowOpen = false;
            state.CounterReleaseWindowProgress01 = 0f;

            landingLoco.StartCounterLanding(rig, root, cameraImpulse, footDust, impactVy, carryVel, liveInput);
        }

        private static void ApplyGripStrainTremor(CharacterRigController rig, bool useLeftArm, float strain01, float elapsed)
        {
            if (rig == null || strain01 <= 1e-3f) return;
            string prefix = useLeftArm ? "Left" : "Right";
            float waveA = Mathf.Sin(elapsed * 94f);
            float waveB = Mathf.Cos(elapsed * 71f);
            float ampDeg = Mathf.Lerp(3.5f, 10.5f, strain01);

            if (rig.TryGetBone(prefix + "Arm", out Transform arm) && arm != null)
            {
                arm.localRotation *= Quaternion.Euler(waveA * ampDeg * 0.65f, waveB * ampDeg * 0.55f, waveA * ampDeg * 0.45f);
            }
            if (rig.TryGetBone(prefix + "ForeArm", out Transform foreArm) && foreArm != null)
            {
                foreArm.localRotation *= Quaternion.Euler(waveB * ampDeg * 0.85f, waveA * ampDeg * 0.70f, 0f);
            }
        }

        private void FinishCounter(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget,
            bool toAirFall,
            float floorY)
        {
            bool hasMove = liveInput.sqrMagnitude > 0.04f;
            caughtProjectile = null;
            activeThreatSource = null;
            shooterTransform = null;
            interceptActive = false;

            state.CounterAttacking = false;
            state.CounterWeight = 0f;
            state.CounterInvulnerable = false;
            state.CounterHitstopT = 0f;

            if (toAirFall)
            {
                state.Airborne = true;
                state.Falling = true;
                state.FallTimer = 0f;
                state.FallStartY = Mathf.Max(root.position.y, state.CounterLandingPeakY);
                state.FallPeakY = Mathf.Max(root.position.y, state.CounterLandingPeakY);
                // Hand off live directional aerial momentum cleanly into Fall instead of dropping straight down!
                Vector3 handoffVel = stage2DriftVel;
                handoffVel.y = 0f;
                if (handoffVel.sqrMagnitude < 1.0f)
                {
                    handoffVel = intendedDriftDir * 3.2f;
                }
                state.FallEntrySpeed = Mathf.Clamp(handoffVel.magnitude, 2.4f, 9.5f);
                state.FallFromGait = state.ShiftHeld ? 1 : 0;
                state.AirVel = handoffVel;
                state.CounterLandingCarryVel = handoffVel;
                poseInertia.CaptureLive(rig);
                poseInertia.Play("counter-fall", cfg.counterBlendOut);
                DevLog.Action("Counter", "PerfectCounterToFall",
                    $"y={root.position.y:F2} velY={state.VelY:F1} airVel=({handoffVel.x:F1},{handoffVel.z:F1}) slipped={state.CounterSlipped}");
                return;
            }

            MoveLandingController.ClearCounterLandingState(state);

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
            state.SpeedMeter = hasMove ? (hasLockTarget ? cfg.lockJogSpeed * 0.80f : cfg.jogSpeed * 0.85f) : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-out", cfg.counterBlendOut);
            DevLog.Action("Counter", "PerfectCounterComplete", $"toMove={hasMove} y={floorY:F2}");
        }

        private static void ApplyDirectionalDriftBanking(CharacterRigController rig, Vector3 horizDriftVel, float scale)
        {
            float spd = new Vector2(horizDriftVel.x, horizDriftVel.z).magnitude;
            if (spd < 0.75f || scale <= 1e-3f) return;

            Vector3 driftDir = new Vector3(horizDriftVel.x, 0f, horizDriftVel.z) / spd;
            // World-space axis perpendicular to drift direction so +angle tilts upper body cleanly INTO driftDir
            Vector3 bankAxis = Vector3.Cross(Vector3.up, driftDir);
            if (bankAxis.sqrMagnitude < 1e-5f) return;
            bankAxis.Normalize();

            float bankDeg = Mathf.Clamp01(spd / 14f) * MaxDriftBankDeg * scale;
            Quaternion hipsLean = Quaternion.AngleAxis(bankDeg, bankAxis);
            Quaternion headCounter = Quaternion.AngleAxis(-bankDeg * 0.55f, bankAxis);

            if (rig.TryGetBone("Hips", out Transform hips) && hips != null)
            {
                hips.rotation = hipsLean * hips.rotation;
            }
            if (rig.TryGetBone("Head", out Transform head) && head != null)
            {
                head.rotation = headCounter * head.rotation;
            }
        }

        private static float ApplyTwoBoneArmGripIK(
            CharacterRigController rig,
            bool useLeftArm,
            Vector3 targetPalmPos,
            float weight)
        {
            string prefix = useLeftArm ? "Left" : "Right";
            if (!rig.TryGetBone(prefix + "Arm", out Transform upperArm) || upperArm == null) return 0f;
            if (!rig.TryGetBone(prefix + "ForeArm", out Transform foreArm) || foreArm == null) return 0f;
            if (!rig.TryGetBone(prefix + "Hand", out Transform hand) || hand == null) return 0f;
            rig.TryGetBone(prefix + "HandMiddle1", out Transform middle1);

            Vector3 a = upperArm.position;
            Vector3 b = foreArm.position;
            Vector3 c = hand.position;

            float len1 = Vector3.Distance(a, b);
            float len2 = Vector3.Distance(b, c);
            if (len1 < 0.05f || len2 < 0.05f) return 0f;

            Vector3 palmOffset = middle1 != null
                ? (middle1.position - c) * 0.5f
                : ((c - b).sqrMagnitude > 1e-5f ? (c - b).normalized * 0.06f : Vector3.zero);
            Vector3 targetWrist = targetPalmPos - palmOffset;

            Vector3 aToTarget = targetWrist - a;
            float rawDist = aToTarget.magnitude;
            if (rawDist < 1e-4f) return 0f;
            Vector3 dirAT = aToTarget / rawDist;

            float minDist = Mathf.Abs(len1 - len2) + 0.02f;
            float maxDist = (len1 + len2) * 0.985f;
            float d = Mathf.Clamp(rawDist, minDist, maxDist);

            Vector3 ab = b - a;
            Vector3 pole = ab - dirAT * Vector3.Dot(ab, dirAT);
            if (pole.sqrMagnitude < 1e-5f)
            {
                pole = Vector3.Cross(dirAT, Vector3.up);
                if (pole.sqrMagnitude < 1e-5f) pole = Vector3.Cross(dirAT, Vector3.right);
            }
            Vector3 poleDir = pole.normalized;

            float cosAlpha = Mathf.Clamp((len1 * len1 + d * d - len2 * len2) / (2f * len1 * d), -1f, 1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));
            Vector3 desiredUpperDir = (dirAT * cosAlpha + poleDir * sinAlpha).normalized;

            Vector3 curUpperDir = ab / len1;
            Quaternion upperDelta = Quaternion.FromToRotation(curUpperDir, desiredUpperDir);
            upperArm.rotation = Quaternion.Slerp(upperArm.rotation, upperDelta * upperArm.rotation, weight);

            Vector3 bNow = foreArm.position;
            Vector3 cNow = hand.position;
            Vector3 curLower = cNow - bNow;
            Vector3 desiredLower = targetWrist - bNow;
            if (curLower.sqrMagnitude > 1e-6f && desiredLower.sqrMagnitude > 1e-6f)
            {
                Quaternion lowerDelta = Quaternion.FromToRotation(curLower.normalized, desiredLower.normalized);
                foreArm.rotation = Quaternion.Slerp(foreArm.rotation, lowerDelta * foreArm.rotation, weight);
            }

            Vector3 finalPalm = hand.position + (middle1 != null ? (middle1.position - hand.position) * 0.5f : palmOffset);
            return Vector3.Distance(finalPalm, targetPalmPos);
        }

        private static float SmootherStep01(float t)
        {
            float u = Mathf.Clamp01(t);
            return u * u * u * (u * (u * 6f - 15f) + 10f);
        }

        private static Vector3 EvalCubicHermite(Vector3 p0, Vector3 v0, Vector3 p1, Vector3 v1, float dur, float u)
        {
            float u2 = u * u;
            float u3 = u2 * u;
            float h00 = 2f * u3 - 3f * u2 + 1f;
            float h10 = u3 - 2f * u2 + u;
            float h01 = -2f * u3 + 3f * u2;
            float h11 = u3 - u2;
            return h00 * p0 + h10 * (v0 * dur) + h01 * p1 + h11 * (v1 * dur);
        }

        private static Vector3 EvalCubicHermiteDeriv(Vector3 p0, Vector3 v0, Vector3 p1, Vector3 v1, float dur, float u)
        {
            float invDur = 1f / Mathf.Max(1e-4f, dur);
            float u2 = u * u;
            float dh00 = 6f * u2 - 6f * u;
            float dh10 = 3f * u2 - 4f * u + 1f;
            float dh01 = -6f * u2 + 6f * u;
            float dh11 = 3f * u2 - 2f * u;
            return (dh00 * p0 + dh01 * p1) * invDur + dh10 * v0 + dh11 * v1;
        }

        private static float EvalScalarCubicHermite(float p0, float v0, float p1, float v1, float dur, float u)
        {
            float u2 = u * u;
            float u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * p0
                 + (u3 - 2f * u2 + u) * (v0 * dur)
                 + (-2f * u3 + 3f * u2) * p1
                 + (u3 - u2) * (v1 * dur);
        }

        private static float EvalScalarCubicHermiteDeriv(float p0, float v0, float p1, float v1, float dur, float u)
        {
            float invDur = 1f / Mathf.Max(1e-4f, dur);
            float u2 = u * u;
            return ((6f * u2 - 6f * u) * p0 + (-6f * u2 + 6f * u) * p1) * invDur
                 + (3f * u2 - 4f * u + 1f) * v0
                 + (3f * u2 - 2f * u) * v1;
        }

        private float GetCatchNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowCatchFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowCatchFrame / library.perfectCounterThrowLastFrame);
            }
            return 8f / 59f;
        }

        private float GetReleaseNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowReleaseFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowReleaseFrame / library.perfectCounterThrowLastFrame);
            }
            return 36f / 59f;
        }

        private float GetCancelNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowCancelFrame / library.perfectCounterThrowLastFrame);
            }
            return 50f / 59f;
        }
    }
}
