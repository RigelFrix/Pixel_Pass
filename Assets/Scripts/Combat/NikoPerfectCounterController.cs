using System;
using Niko.Character;
using Niko.Locomotion;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Combat
{
    /// <summary>
    /// Decoupled controller for Niko's Aerial Perfect Counterattack (<see cref="NikoClipId.PerfectCounterThrow"/>).
    /// Triggered by pressing Attack (LMB) while an incoming counterable projectile is inside its catch window
    /// (works both Lock-On and Lock-Free, grounded or already airborne):
    ///   1. Snatches the projectile mid-air with the `Restrain.fbx` f45 cupped open-palm Right Hand grab.
    ///   2. Spins rapidly 360 deg (Aerial Evade B-Twist) while orbiting the caught projectile in RightHand.
    ///   3. Whip-throws the projectile directly back at its shooter at boosted speed with RightArm smear & hitstop.
    ///   4. Rides a dramatic mid-air kickback recoil before righting into a poised landing-gather or airborne fall.
    /// </summary>
    public sealed class NikoPerfectCounterController
    {
        private static readonly Color CounterThrowSmearSheen = new(0.85f, 0.94f, 1.0f, 1f);

        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;

        private ICounterableProjectile caughtProjectile;
        private ICounterableProjectileThreat activeThreatSource;
        private Transform shooterTransform;
        private Vector3 shooterAimPoint;
        private float returnSpeed;
        private const float FlankOrbitRadius = 1.22f; // ~0.80m wide extended arm + 0.42m outer cube offset for crisp 1x readability
        private const float HandSocketHeightOffset = 1.16f;
        private const float OuterPalmOffset = 0.42f;
        private const float MinSideInputDot = 0.25f;       // Req 1: clear left/right (or diagonal) dodge direction
        private const float MaxCrossOppositeDist = 1.15f;  // Req 2: never dive across through the bullet's face from far opposite
        private const float MaxFlankAreaDist = 2.50f;      // Req 2: must be within the projectile's side area
        private const float MaxFlankDodgeReach = 2.35f;    // Req 2: reachable lateral dodge to projectile's side

        private int caughtAttackId;
        private Vector3 evadeSideDir;
        private float evadeSign = 1f;
        private Vector3 evadeStartRootPos;
        private Vector3 evadeTargetRootPos;
        private Vector3 bulletLineOrigin;
        private Vector3 interceptBulletPos;
        private Vector3 spinCarryVel;
        private Vector3 catchSeamlessOffset;
        private float catchSeamlessBlendT;
        private bool catchSeamlessCaptured;
        private float interceptElapsed;
        private float interceptDur;
        private bool interceptActive;
        private bool smearWasDriven;
        private bool landFxFired;

        /// <summary>
        /// Fired when Niko initiates a confirmed Perfect Counterattack so PerfectDodgeVfxDirector
        /// can leave a fainted origin afterimage without coupling to combat controllers.
        /// </summary>
        public event Action<PerfectDodgeEvent> PerfectCounterConfirmed;

        /// <summary>
        /// Fired at the exact whip-throw release frame (releaseWorldPos, throwDir) for audio/VFX hooks.
        /// </summary>
        public event Action<Vector3, Vector3> OnCounterThrowReleased;

        public bool IsActive => state.CounterAttacking;

        public NikoPerfectCounterController(
            NikoLocoState locoState,
            NikoLocoConfig config,
            NikoAnimationLibrary animLibrary,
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
        /// Aerial Perfect Counterattack is ONLY triggerable while Niko is genuinely airborne / in aerial mode:
        /// - Active Air Flip (<see cref="NikoLocoState.RollBranchedFlip"/>), Perfect Jump (<see cref="NikoLocoState.RollPerfectJump"/>),
        ///   Air Corkscrew (<see cref="NikoLocoState.RollAirCorkscrew"/>), or Aerial Evade (<see cref="NikoLocoState.RollAirEvade"/>)
        ///   while still off the ground,
        /// - Any standard aerial mode (<see cref="NikoLocoState.Airborne"/>, <see cref="NikoLocoState.Falling"/>,
        ///   <see cref="NikoLocoState.JumpAirborne"/>, or mid-air <see cref="NikoLocoState.Jumping"/>),
        /// - Airborne counterattack recovery chaining (<see cref="NikoLocoState.CounterAttacking"/> while still <see cref="NikoLocoState.Airborne"/>).
        /// Rejects on-foot locomotion, grounded Dodge Drive (<see cref="NikoLocoState.Dodging"/> or on-foot
        /// <see cref="NikoLocoState.HasPerfectDodgeFollowUp"/>), grounded rolls/handstand dives, and post-touchdown landings.
        /// </summary>
        public static bool IsEligibleAerialState(NikoLocoState s)
        {
            if (s == null) return false;
            if (s.IsInTraversal || s.StuntPlaying || s.HardLanding || s.MediumLanding || s.Dodging)
                return false;

            if (s.Rolling)
            {
                if (s.RollAirEvade)
                    return s.Airborne || !s.RollFlipLandFxFired;

                if (s.RollAirCorkscrew)
                    return s.Airborne || (s.RollAirCorkscrewStage != NikoAirCorkscrewStage.Land && !s.RollFlipLandFxFired);

                if (s.RollBranchedFlip || s.RollPerfectJump)
                    return !s.RollFlipLandFxFired;

                // Grounded roll or Handstand Dive (DodgeMacaco) -> not eligible on foot
                return false;
            }

            if (s.CounterAttacking)
                return s.Airborne;

            return s.Airborne || s.Falling || s.JumpAirborne || (s.Jumping && !s.JumpLanded);
        }

        /// <summary>
        /// Evaluates the two directional counterattack requirements:
        /// 1. Explicit directional side-dodge input (<paramref name="dodgeInput"/> has a clear left/right component
        ///    relative to the incoming projectile axis — pure neutral or head-on forward/back input is rejected).
        /// 2. Dodging to the side of the projectile's area: Niko can cleanly reach the chosen flank
        ///    (<see cref="FlankOrbitRadius"/> beside the bullet's straight trajectory) without crossing head-on
        ///    through the projectile from far on the opposite side or being outside the projectile's flank area.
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
            counterDir = Vector3.forward;
            resolvedEvadeSideDir = Vector3.right;
            resolvedEvadeSign = 1f;
            resolvedInterceptBulletPos = info.ProjectileWorldPos;
            resolvedEvadeTargetRootPos = originPos;
            resolvedInterceptDur = 0.06f;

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

            // Requirement 1: Directional dodge input must have a clear lateral side component (Left or Right, incl. diagonals)
            Vector3 flatIn = new(dodgeInput.x, 0f, dodgeInput.z);
            if (flatIn.sqrMagnitude < 0.04f)
                return false;

            Vector3 flatInDir = flatIn.normalized;
            float sideDot = Vector3.Dot(flatInDir, sideRight);
            if (Mathf.Abs(sideDot) < MinSideInputDot)
                return false;

            resolvedEvadeSign = sideDot >= 0f ? 1f : -1f; // +1 = dodge RIGHT (RightHand CCW), -1 = dodge LEFT (LeftHand CW mirror)
            resolvedEvadeSideDir = sideRight * resolvedEvadeSign;

            // Requirement 2: Dodging cleanly to the side of the projectile's area along its true straight flight line
            Vector3 lineOrigin = info.ProjectileWorldPos;
            Vector3 inVelFlat = info.Projectile.Velocity;
            inVelFlat.y = 0f;
            float realSpeed = Mathf.Max(18f, inVelFlat.magnitude);
            Vector3 lineDir = inVelFlat.sqrMagnitude > 1e-4f ? inVelFlat.normalized : -counterDir;

            Vector3 toOriginFlat = originPos - lineOrigin;
            toOriginFlat.y = 0f;
            float baseAlong = Mathf.Max(0f, Vector3.Dot(toOriginFlat, lineDir));
            Vector3 abreastBulletPos = lineOrigin + lineDir * baseAlong;
            abreastBulletPos.y = lineOrigin.y;

            float currentLateral = Vector3.Dot(originPos - abreastBulletPos, sideRight);
            if (Mathf.Abs(currentLateral) > MaxFlankAreaDist)
                return false;

            // Reject if Niko is far on the opposite side and presses across *through* the bullet's front face
            if (currentLateral * resolvedEvadeSign < -MaxCrossOppositeDist)
                return false;

            // Allow diagonal input to subtly shift intercept point forward/back ALONG the bullet's true straight line
            float fwdDot = Vector3.Dot(flatInDir, counterDir);
            float alongShift = Mathf.Clamp(-fwdDot * 0.35f, -0.35f, 0.35f);
            float finalAlong = Mathf.Max(0f, baseAlong + alongShift);
            resolvedInterceptBulletPos = lineOrigin + lineDir * finalAlong;
            resolvedInterceptBulletPos.y = lineOrigin.y;

            resolvedEvadeTargetRootPos = resolvedInterceptBulletPos + resolvedEvadeSideDir * FlankOrbitRadius;
            resolvedEvadeTargetRootPos.y = Mathf.Max(originPos.y, resolvedInterceptBulletPos.y - HandSocketHeightOffset);

            Vector3 evadeDeltaFlat = resolvedEvadeTargetRootPos - originPos;
            evadeDeltaFlat.y = 0f;
            if (evadeDeltaFlat.magnitude > MaxFlankDodgeReach)
                return false;

            float naturalArrivalSec = finalAlong / realSpeed;
            // Keep intercept right near the authored 4-frame (0.067s) flank sweep so f00..f04 NEVER slows down!
            resolvedInterceptDur = Mathf.Clamp(naturalArrivalSec, 0.040f, 0.085f);
            return true;
        }

        public bool CanCancelRecovery()
        {
            if (!state.CounterAttacking || !state.CounterReleased) return false;
            float norm = state.CounterDur > 1e-4f ? Mathf.Clamp01(state.CounterTimer / state.CounterDur) : 1f;
            return norm >= GetCancelNorm();
        }

        public bool TryStart(
            NikoRigController rig,
            Transform root,
            ICounterableProjectileThreat threatSource,
            in CounterProjectileInfo info,
            Vector3 dodgeInput,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null,
            Action cancelActiveAerialAction = null)
        {
            if (root == null || library == null || library.perfectCounterThrow == null) return false;
            if (info.Projectile == null || !info.Projectile.CanBeCounterCaught) return false;
            if (state.CounterAttacking || state.IsInTraversal || state.StuntPlaying) return false;
            if (!IsEligibleAerialState(state)) return false;

            Vector3 originPos = root.position;
            Quaternion originRot = root.rotation;

            // Enforce BOTH directional side-dodge requirements BEFORE cancelling the active aerial action!
            if (!TryResolveDirectionalFlankDodge(
                originPos,
                root.forward,
                dodgeInput,
                in info,
                out Vector3 counterDir,
                out Vector3 resolvedEvadeSideDir,
                out float resolvedEvadeSign,
                out Vector3 resolvedInterceptBulletPos,
                out Vector3 resolvedEvadeTargetRootPos,
                out float resolvedInterceptDur))
            {
                return false;
            }

            bool wasPhysicsAirborne = state.Airborne || state.Falling || state.JumpAirborne || state.RollAirCorkscrew || state.RollAirEvade;
            bool wasAnimatedAirFlip = state.Rolling && (state.RollBranchedFlip || state.RollPerfectJump);
            cancelActiveAerialAction?.Invoke();

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, Vector3.zero);

            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float counterYaw = Mathf.Atan2(counterDir.x, counterDir.z);
            evadeSideDir = resolvedEvadeSideDir;
            evadeSign = resolvedEvadeSign;
            bool useMirror = evadeSign < 0f;

            NikoClipId chosenClipId = (useMirror && library.perfectCounterThrowMirror != null)
                ? NikoClipId.PerfectCounterThrowMirror
                : NikoClipId.PerfectCounterThrow;
            float clipDur = library.GetDuration(chosenClipId, 0.8167f);

            // Emit PerfectDodgeConfirmed BEFORE snapping root rotation so the afterimage stays on the bullet's
            // original line while directional speed lines streak along the player's chosen side-dodge direction!
            PerfectCounterConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                originPos,
                originRot,
                evadeSideDir,
                isDirectional: true,
                expectedDuration: clipDur,
                attackId: info.AttackId,
                activatedDodgeDrive: !wasDriveOpen));

            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-in", cfg.counterBlendIn);

            // Clear any interrupted jump/fall/attack/roll flags cleanly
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
            state.RollAirCorkscrewStage = NikoAirCorkscrewStage.None;
            state.RollAirEvade = false;
            state.RollInvulnerable = false;
            state.Attacking = false;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;

            caughtProjectile = info.Projectile;
            activeThreatSource = threatSource;
            shooterTransform = info.ShooterTransform;
            shooterAimPoint = info.ShooterAimPoint;
            returnSpeed = info.ReturnSpeed > 1f
                ? info.ReturnSpeed
                : Mathf.Max(46f, info.Projectile.Velocity.magnitude * cfg.counterReturnSpeedScale);
            caughtAttackId = info.AttackId;
            smearWasDriven = false;
            landFxFired = false;

            bulletLineOrigin = info.ProjectileWorldPos;
            interceptBulletPos = resolvedInterceptBulletPos;
            evadeStartRootPos = originPos;
            evadeTargetRootPos = resolvedEvadeTargetRootPos;
            interceptDur = resolvedInterceptDur;
            interceptElapsed = 0f;
            interceptActive = true;
            catchSeamlessOffset = Vector3.zero;
            catchSeamlessBlendT = 0f;
            catchSeamlessCaptured = false;

            // Carry smooth momentum straight through the flank catch into the spin (zero stop on grab!):
            // absorbs a fraction of the projectile's incoming force (-counterDir) + lateral side-slip inertia!
            Vector3 entrySideVel = (evadeTargetRootPos - evadeStartRootPos) / Mathf.Max(0.05f, interceptDur);
            entrySideVel.y = 0f;
            spinCarryVel = Vector3.ClampMagnitude(entrySideVel * 0.35f, 3.2f) - counterDir * 4.2f;

            // Keep the projectile at its exact live world position (ZERO teleport or freeze!)
            caughtProjectile.BeginCounterCatch(bulletLineOrigin);
            threatSource?.NotifyProjectileCounterCaught(info.AttackId);

            state.YawRad = counterYaw;
            state.CounterDir = counterDir;
            state.MoveDir = counterDir;
            state.CounterAttacking = true;
            state.CounterTimer = 0f;
            state.CounterDur = clipDur;
            state.CounterWeight = 1f;
            state.CounterInvulnerable = true;
            state.CounterCaught = false;
            state.CounterReleased = false;
            state.CounterMirror = useMirror;
            state.CounterHitstopT = 0f;
            state.DodgeLastHitIndex = info.AttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);

            // Keep Niko cleanly buoyed mid-air (animated flips start near floorY so give full launch pop)
            state.Airborne = true;
            state.VelY = (wasPhysicsAirborne && !wasAnimatedAirFlip)
                ? Mathf.Max(state.VelY, cfg.counterAirPopVelY)
                : cfg.counterGroundLaunchVelY;
            state.SpeedMeter = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;

            root.rotation = Quaternion.Euler(0f, counterYaw * Mathf.Rad2Deg, 0f);
            footDust?.SpawnBurst(originPos, NikoDustBurstKind.Takeoff, -counterDir, 1.25f);
            rig?.CloakPhysics?.AddCloakGust(1.30f);
            cameraImpulse?.AddVerticalImpact(0.032f);

            DevLog.Action("Counter", "PerfectCounterStart",
                $"attackId={info.AttackId} side={(useMirror ? "LEFT-CW" : "RIGHT-CCW")} physicsAir={wasPhysicsAirborne} animFlip={wasAnimatedAirFlip} velY={state.VelY:F1} dur={clipDur:F3}s");
            return true;
        }

        /// <summary>
        /// Steps the Aerial Perfect Counterattack on a single shared clock: catch freeze, reduced-gravity
        /// B-Twist spin hang, whip-throw release back at shooter, backward aerial recoil, and landing/fall handoff.
        /// Returns true while still owning Niko.
        /// </summary>
        public bool Step(
            NikoRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            Func<Vector3, float> sampleFloor,
            Action<Vector3> moveHorizontal,
            Action<float> setRootY,
            CameraImpulseFeedback cameraImpulse = null,
            NikoFootDustVfx footDust = null)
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

            // Stage 0 — Real-Flight Intercept & Continuous Side-Slip Evade (f00..f04):
            // Uses constant-flow ease-in (NO smoothstep braking to 0 at u=1!) so Niko glides smoothly into
            // the projectile's flank at full speed and carries straight through catch into the spin with ZERO stop!
            if (interceptActive)
            {
                float prevU = Mathf.Clamp01(interceptElapsed / Mathf.Max(1e-4f, interceptDur));
                interceptElapsed += dt;
                float nextU = Mathf.Clamp01(interceptElapsed / Mathf.Max(1e-4f, interceptDur));
                // Non-braking ease-in curve: smooth takeoff, arrives at flank moving smoothly into spin!
                float prevCurve = 0.72f * prevU + 0.28f * (prevU * prevU);
                float nextCurve = 0.72f * nextU + 0.28f * (nextU * nextU);

                Vector3 deltaMove = (evadeTargetRootPos - evadeStartRootPos) * (nextCurve - prevCurve);
                Vector3 horizStep = new(deltaMove.x, 0f, deltaMove.z);
                if (horizStep.sqrMagnitude > 1e-8f)
                {
                    moveHorizontal?.Invoke(horizStep);
                }

                float intFloorY = sampleFloor != null ? sampleFloor(root.position) : 0f;
                float targetY = Mathf.Max(intFloorY + 0.12f, Mathf.Lerp(evadeStartRootPos.y, evadeTargetRootPos.y, nextCurve));
                setRootY?.Invoke(targetY);

                // Sync clip clock f00..f04 directly to bullet arrival at Niko's flank!
                state.CounterTimer = nextU * (catchNorm * dur);
                state.CounterWeight = 1f;
                state.CounterInvulnerable = true;

                if (nextU >= 1f)
                {
                    interceptActive = false;
                    state.CounterCaught = true;
                    // ZERO hitstop freeze on grab! Riding the bullet's force smoothly into the spin without stopping!
                    state.CounterHitstopT = 0f;
                    rig?.CloakPhysics?.AddCloakGust(1.15f);
                    cameraImpulse?.AddVerticalImpact(0.018f);
                    DevLog.Action("Counter", "ProjectileFlankCaught", $"attackId={caughtAttackId} interceptDur={interceptDur:F3}s");
                }
                return true;
            }

            state.CounterTimer += dt;
            float norm = Mathf.Clamp01(state.CounterTimer / dur);
            state.CounterWeight = 1f;

            // Fallback safety if catchNorm wasn't triggered via intercept
            if (!state.CounterCaught && norm >= catchNorm)
            {
                state.CounterCaught = true;
                rig?.CloakPhysics?.AddCloakGust(1.15f);
                cameraImpulse?.AddVerticalImpact(0.018f);
            }

            // 2. Tangential whip-throw release at f26 -> rocket caught projectile straight back at shooter!
            if (!state.CounterReleased && norm >= releaseNorm)
            {
                ReleaseCaughtProjectile(rig, root, cameraImpulse, footDust);
            }

            // Keep evade i-frames through flank catch, 540-deg spin, and throw release
            state.CounterInvulnerable = norm <= Mathf.Min(0.80f, releaseNorm + 0.10f);

            // 3. Horizontal motion:
            //    - During spin (f04..release): ride the bullet's incoming force smoothly (`spinCarryVel` decaying cleanly
            //      as Niko redirects its momentum into the throw) + live steering, ZERO dead stop on grab!
            //    - After release: dramatic kickback recoil!
            float horizDelta = 0f;
            if (norm > releaseNorm && norm <= releaseNorm + 0.24f)
            {
                float recU = Mathf.Clamp01((norm - releaseNorm) / 0.24f);
                float recEnv = Mathf.Sin(Mathf.PI * recU);
                horizDelta = -cfg.counterRecoilBackSpeed * recEnv * dt;
            }
            else if (norm < releaseNorm)
            {
                float spinU = Mathf.Clamp01((norm - catchNorm) / Mathf.Max(0.05f, releaseNorm - catchNorm));
                // Smoothly ride & redirect incoming force across the spin (never brakes abruptly at catch!)
                float carryEnv = (1f - spinU) * (1f - spinU);
                Vector3 spinDrift = spinCarryVel * carryEnv;

                Vector3 flatIn = new(liveInput.x, 0f, liveInput.z);
                if (flatIn.sqrMagnitude > 0.04f)
                {
                    spinDrift += flatIn.normalized * 1.8f;
                }

                if (spinDrift.sqrMagnitude > 1e-6f)
                {
                    moveHorizontal?.Invoke(spinDrift * dt);
                }
            }

            if (Mathf.Abs(horizDelta) > 1e-6f)
            {
                moveHorizontal?.Invoke(state.CounterDir * horizDelta);
            }

            // 4. Vertical physics: reduced spin gravity hang before throw, full crisp gravity through recoil & gather
            float gravScale = norm < releaseNorm ? cfg.counterSpinGravityScale : 1.0f;
            float grav = cfg.fallGravity * gravScale;
            float prevY = root.position.y;
            float nextY = prevY + state.VelY * dt - 0.5f * grav * dt * dt;
            state.VelY -= grav * dt;

            float floorY = sampleFloor != null ? sampleFloor(root.position) : 0f;
            bool touchedFloor = nextY <= floorY + 0.02f && state.VelY <= 0f;

            if (touchedFloor)
            {
                setRootY?.Invoke(floorY);
                state.VelY = 0f;
                state.Airborne = false;

                if (!landFxFired && norm >= releaseNorm + 0.05f)
                {
                    landFxFired = true;
                    footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, -state.CounterDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.95f);
                    cameraImpulse?.AddVerticalImpact(0.040f);
                }

                // Exit early into movement once landed & past recoil cancel frame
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
            FinishCounter(rig, root, liveInput, hasLockTarget, toAirFall: stillHighAboveFloor, floorY);
            return false;
        }

        /// <summary>
        /// Runs in LateUpdate AFTER PlayableGraph evaluates bones so the caught projectile tracks
        /// Niko's live animated RightHand bone with zero 1-frame lag, and drives RightArm smear during the whip-throw.
        /// </summary>
        public void ApplyPostPose(NikoRigController rig, Transform root, StylizedSkinnedSmear armSmear, float dt)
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

            float dur = Mathf.Max(0.20f, state.CounterDur);
            float norm = Mathf.Clamp01(state.CounterTimer / dur);

            // 1. Update projectile with ZERO magnetism:
            //    - Stage 0 (interceptActive): bullet flies 100% STRAIGHT along its true incoming line to interceptBulletPos!
            //    - Stage 1 (caught & spinning f04..f26): bullet rides flush on the OUTER side of Niko's outstretched
            //      RightHand palm (+OuterPalmOffset radially outward) along the exact 540-deg CCW tangential circle!
            if (caughtProjectile != null && !state.CounterReleased)
            {
                if (interceptActive)
                {
                    float uInt = Mathf.Clamp01(interceptElapsed / Mathf.Max(1e-4f, interceptDur));
                    Vector3 straightPos = Vector3.Lerp(bulletLineOrigin, interceptBulletPos, uInt);
                    Vector3 flightDir = (interceptBulletPos - bulletLineOrigin);
                    Quaternion flightRot = flightDir.sqrMagnitude > 1e-6f
                        ? Quaternion.LookRotation(flightDir.normalized, Vector3.up)
                        : Quaternion.LookRotation(-state.CounterDir, Vector3.up);
                    caughtProjectile.UpdateCounterHold(straightPos, flightRot, 0f);
                }
                else
                {
                    float catchNorm = GetCatchNorm();
                    float releaseNorm = Mathf.Max(catchNorm + 0.05f, GetReleaseNorm());
                    float spinU = Mathf.Clamp01((norm - catchNorm) / (releaseNorm - catchNorm));
                    // Matches readable accelerating 1.5-turn (540 deg) 26-deg diagonal swing in export-perfect-counter-throw.py!
                    float spinAccel = 0.72f * spinU + 0.28f * (spinU * spinU);
                    float thetaRad = spinAccel * (540f * Mathf.Deg2Rad);

                    // Clean 26-deg diagonal swing plane (soaring high on opposite flank, swooping low on throw flank)
                    // while preserving exact horizontal -counterDir (catch) & +counterDir (throw) tangency!
                    float tiltEnv = Mathf.Sin(Mathf.PI * spinU);
                    float tiltRad = (26f * Mathf.Deg2Rad) * tiltEnv;
                    Vector3 tiltedFlankAxis = -Mathf.Cos(tiltRad) * evadeSideDir + Mathf.Sin(tiltRad) * Vector3.up;
                    Vector3 radialDir = Mathf.Cos(thetaRad) * tiltedFlankAxis - Mathf.Sin(thetaRad) * state.CounterDir;
                    Vector3 tangentDir = -Mathf.Sin(thetaRad) * tiltedFlankAxis - Mathf.Cos(thetaRad) * state.CounterDir;
                    Quaternion orbitRot = tangentDir.sqrMagnitude > 1e-4f
                        ? Quaternion.LookRotation(tangentDir.normalized, Vector3.up)
                        : Quaternion.LookRotation(state.CounterDir, Vector3.up);

                    string handName = state.CounterMirror ? "LeftHand" : "RightHand";
                    Transform handBone = null;
                    rig?.TryGetBone(handName, out handBone);
                    Vector3 bulletPos;
                    if (handBone != null)
                    {
                        Vector3 chestCenter = root != null ? (root.position + Vector3.up * HandSocketHeightOffset) : handBone.position;
                        Vector3 handOut = handBone.position - chestCenter;
                        handOut = handOut.sqrMagnitude > 1e-4f ? handOut.normalized : radialDir;
                        // Seat cube center +0.42m outward from the cupped palm so the wide 2.44m swing arc stays
                        // clearly separated from Niko's cloak & body from the 45.71-deg gameplay camera!
                        bulletPos = handBone.position + handOut * OuterPalmOffset;
                    }
                    else
                    {
                        Vector3 chestCenter = (root != null ? root.position : Vector3.zero) + Vector3.up * HandSocketHeightOffset;
                        bulletPos = chestCenter + radialDir * FlankOrbitRadius;
                    }

                    // Absorb any sub-frame residual gap between straight intercept and live hand socket over 3 frames
                    // so the bullet NEVER pops or hesitates at the moment of flank contact!
                    if (!catchSeamlessCaptured)
                    {
                        catchSeamlessCaptured = true;
                        catchSeamlessOffset = interceptBulletPos - bulletPos;
                        catchSeamlessBlendT = 0f;
                    }
                    if (catchSeamlessBlendT < 1f)
                    {
                        catchSeamlessBlendT = Mathf.Clamp01(catchSeamlessBlendT + dt / 0.055f);
                        float rem = (1f - catchSeamlessBlendT) * (1f - catchSeamlessBlendT);
                        bulletPos += catchSeamlessOffset * rem;
                    }

                    // Smooth axial spin matching the 1.5-turn CCW (+1) or CW (-1) diagonal swing!
                    float spinAngleDeg = evadeSign * spinAccel * 540f;
                    caughtProjectile.UpdateCounterHold(bulletPos, orbitRot, spinAngleDeg);
                }
            }

            // 2. Drive progressive throwing-arm smear across the diagonal swing -> explosive release whip!
            if (armSmear != null)
            {
                float catchNormSmear = GetCatchNorm();
                float releaseNorm = GetReleaseNorm();
                bool inSwingArc = norm >= (catchNormSmear + 0.05f) && norm <= (releaseNorm + 0.06f);
                if (inSwingArc)
                {
                    float swingRamp = Mathf.Clamp01((norm - catchNormSmear) / Mathf.Max(0.10f, releaseNorm - catchNormSmear));
                    bool inHitstop = state.CounterHitstopT > 0f;
                    SmearArmSide smearSide = state.CounterMirror ? SmearArmSide.Left : SmearArmSide.Right;
                    armSmear.SheenColor = CounterThrowSmearSheen;
                    float lagRate = inHitstop ? 22f : Mathf.Lerp(13.5f, 7.0f, swingRamp);
                    float lagStrength = inHitstop ? 0.55f : Mathf.Lerp(0.68f, 1.32f, swingRamp);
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

        public void Cancel(NikoRigController rig, StylizedSkinnedSmear armSmear)
        {
            if (caughtProjectile != null && !state.CounterReleased)
            {
                // Never leave a caught bullet frozen forever if teleported or cancelled mid-spin
                caughtProjectile.ReleaseCounterThrow(
                    caughtProjectile.WorldPosition,
                    shooterAimPoint,
                    shooterTransform,
                    returnSpeed);
            }

            caughtProjectile = null;
            activeThreatSource = null;
            shooterTransform = null;
            interceptActive = false;
            interceptElapsed = 0f;
            state.CounterAttacking = false;
            state.CounterTimer = 0f;
            state.CounterWeight = 0f;
            state.CounterInvulnerable = false;
            state.CounterCaught = false;
            state.CounterReleased = false;
            state.CounterHitstopT = 0f;
            if (smearWasDriven && armSmear != null)
            {
                armSmear.ResetSmear(SmearArmSide.Both);
                smearWasDriven = false;
            }
        }

        private void ReleaseCaughtProjectile(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            state.CounterReleased = true;
            state.CounterHitstopT = cfg.counterReleaseHitstopSec;

            Vector3 releasePos = ResolveHandSocketPos(rig, root, state.CounterDir, state.CounterMirror);
            Vector3 liveTarget = shooterTransform != null
                ? new Vector3(shooterTransform.position.x, shooterAimPoint.y, shooterTransform.position.z)
                : shooterAimPoint;

            Vector3 throwDir = (liveTarget - releasePos);
            throwDir = throwDir.sqrMagnitude > 1e-4f ? throwDir.normalized : state.CounterDir;

            ICounterableProjectileThreat threatRef = activeThreatSource;
            int atkId = caughtAttackId;
            if (caughtProjectile != null)
            {
                caughtProjectile.ReleaseCounterThrow(
                    releasePos,
                    liveTarget,
                    shooterTransform,
                    returnSpeed,
                    hitPoint => threatRef?.NotifyCounterProjectileHit(atkId, hitPoint));
                caughtProjectile = null;
            }

            footDust?.SpawnBurst(root.position, NikoDustBurstKind.Takeoff, -state.CounterDir, 1.25f);
            rig?.CloakPhysics?.AddCloakGust(1.45f);
            cameraImpulse?.AddShake(0.11f);
            cameraImpulse?.AddVerticalImpact(0.048f);

            OnCounterThrowReleased?.Invoke(releasePos, throwDir);
            DevLog.Action("Counter", "PerfectCounterReleased",
                $"attackId={atkId} speed={returnSpeed:F1} dir=({throwDir.x:F2},{throwDir.y:F2},{throwDir.z:F2})");
        }

        private void FinishCounter(
            NikoRigController rig,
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

            state.CounterAttacking = false;
            state.CounterWeight = 0f;
            state.CounterInvulnerable = false;
            state.CounterHitstopT = 0f;

            if (toAirFall)
            {
                state.Airborne = true;
                state.Falling = true;
                state.FallTimer = 0f;
                state.FallStartY = root.position.y;
                state.FallPeakY = root.position.y;
                state.FallEntrySpeed = 2.4f;
                state.FallFromGait = state.ShiftHeld ? 1 : 0;
                state.AirVel = -state.CounterDir * 1.8f;
                poseInertia.CaptureLive(rig);
                poseInertia.Play("counter-fall", cfg.counterBlendOut);
                DevLog.Action("Counter", "PerfectCounterToFall", $"y={root.position.y:F2} velY={state.VelY:F1}");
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
            state.GaitTier = state.GaitLevel >= 0.5f ? NikoGaitTier.Run : NikoGaitTier.Jog;
            state.GaitMix = state.GaitLevel * 0.5f;
            state.SpeedMeter = hasMove ? (hasLockTarget ? cfg.lockJogSpeed * 0.80f : cfg.jogSpeed * 0.85f) : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("counter-out", cfg.counterBlendOut);
            DevLog.Action("Counter", "PerfectCounterComplete", $"toMove={hasMove} y={floorY:F2}");
        }

        private float GetCatchNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowCatchFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowCatchFrame / library.perfectCounterThrowLastFrame);
            }
            return 4f / 49f;
        }

        private float GetReleaseNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowReleaseFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowReleaseFrame / library.perfectCounterThrowLastFrame);
            }
            return 28f / 49f;
        }

        private float GetCancelNorm()
        {
            if (library != null && library.perfectCounterThrowLastFrame > 0 && library.perfectCounterThrowCancelFrame > 0)
            {
                return Mathf.Clamp01((float)library.perfectCounterThrowCancelFrame / library.perfectCounterThrowLastFrame);
            }
            return 40f / 49f;
        }

        private static Vector3 ResolveHandSocketPos(NikoRigController rig, Transform root, Vector3 dir, bool mirror)
        {
            string handName = mirror ? "LeftHand" : "RightHand";
            if (rig != null && rig.TryGetBone(handName, out Transform hand) && hand != null)
            {
                return hand.position + hand.up * 0.14f + hand.forward * 0.06f;
            }
            return (root != null ? root.position : Vector3.zero) + Vector3.up * 1.25f + dir * 0.78f;
        }
    }
}
