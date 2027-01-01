using System;
using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Defensive &amp; Evasion controller (SHIFT tap).
    /// Handles lock-free &amp; lock-on defensive actions, Dodge Drive activation, and combat rolls:
    /// 1. Directional input + Dodge inside an incoming threat's Perfect Dodge window:
    ///    - Both when activating Dodge Drive (!HasPerfectDodgeFollowUp) and while Dodge Drive is active
    ///      (HasPerfectDodgeFollowUp) -&gt; Directional Perfect Skid-Dodge
    ///      (<see cref="CharacterClipId.DodgeSkid"/> / <see cref="CharacterClipId.DodgeSkidBackDiag"/> + mirrors)
    ///      across all 360 deg directions, granting full Perfect Dodge i-frames and opening/refreshing Dodge Drive.
    /// 2. Neutral Dodge inside an incoming threat's Perfect Dodge window -&gt;
    ///    Directionless Perfect Dodge (<see cref="CharacterClipId.DodgeDuck"/> / <see cref="CharacterClipId.DodgeDuckAlt"/> / <see cref="CharacterClipId.DodgeSkidFwd"/>)
    ///    with full i-frames, whiff notification, and Dodge Drive activation.
    /// 3. Outside a Perfect Dodge window:
    ///    - Directional input while Dodge Drive is active -&gt; Handstand Dive
    ///      (<see cref="CharacterClipId.DodgeMacaco"/> / <see cref="CharacterClipId.DodgeMacacoMirror"/>) with live WASD spring-off steering.
    ///    - Directional input without Dodge Drive (or unlocked neutral) -&gt; Standard Combat Roll
    ///      (<see cref="CharacterClipId.Roll"/>) completely replacing the legacy backstep/step animations.
    ///    - Neutral Dodge while locked on -&gt; Stylized Standard Center Block (<see cref="CharacterClipId.BlockCenter"/>).
    /// </summary>
    public sealed class MoveDodgeController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;
        private readonly CharacterStrideClock strideClock;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);
        private bool macacoHandDustFired;
        private bool macacoSpringDustFired;
        private bool macacoLandDustFired;
        private bool stepUsesLockOrbit;
        private Vector2 stepOrbitLocalDir = Vector2.up;
        private bool stepSkidDustFired;
        private bool dodgeRollFromPerfectDodge;
        private float dodgeRollInvulnEndTimer;
        private float dodgeRollTurnFromYawRad;
        private float dodgeRollTurnStartNorm;
        private float dodgeRollTurnEndNorm;

        public static bool IsDirectionlessPerfectDodge(DodgeMode mode)
        {
            return mode == DodgeMode.PerfectDuck ||
                   mode == DodgeMode.PerfectDuckAlt ||
                   mode == DodgeMode.PerfectSkidFwd ||
                   mode == DodgeMode.PerfectLimbo;
        }

        public bool IsRollFromPerfectDodge => state.Dodging && state.DodgeMode == DodgeMode.DodgeRoll && dodgeRollFromPerfectDodge;

        public bool HasDirectionalStepDodgeClip()
        {
            return library != null &&
                   (library.dodgeStepFwd != null ||
                    library.dodgeStepFreeFwd != null ||
                    library.dodgeStepBack != null ||
                    library.dodgeStepLeft != null ||
                    library.dodgeStepRight != null);
        }

        public bool ShouldUseDirectionalStepDodge()
        {
            return cfg != null && cfg.useDirectionalStepDodge && HasDirectionalStepDodgeClip();
        }

        /// <summary>
        /// Fired once per confirmed Perfect Dodge right before root rotation changes,
        /// allowing decoupled VFX modules (afterimage, speed lines, etc.) to snapshot
        /// Niko's exact origin pose and track the dodge without coupling to locomotion.
        /// </summary>
        public event Action<PerfectDodgeEvent> PerfectDodgeConfirmed;

        public MoveDodgeController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            MoveStopController stop,
            MoveTurn180Controller turn,
            MoveLandingController landing,
            CharacterStrideClock clock = null)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            stopLoco = stop;
            turnLoco = turn;
            landingLoco = landing;
            strideClock = clock;
        }

        public CharacterClipId ActiveClipId()
        {
            if (state.DodgeMode == DodgeMode.CenterBlock && library != null && library.blockCenter != null)
            {
                return CharacterClipId.BlockCenter;
            }
            if (state.DodgeMode == DodgeMode.DodgeRoll && library != null && library.roll != null)
            {
                return CharacterClipId.Roll;
            }
            if (state.DodgeMode == DodgeMode.DirectionalStep && library != null)
            {
                return ResolveDirectionalStepClip(state.DodgeStepKind);
            }
            if (state.DodgeMode == DodgeMode.PerfectSkid && library != null)
            {
                if (state.DodgeSkidUseBackDiag && library.dodgeSkidBackDiag != null)
                {
                    return state.DodgeMirror && library.dodgeSkidBackDiagMirror != null
                        ? CharacterClipId.DodgeSkidBackDiagMirror
                        : CharacterClipId.DodgeSkidBackDiag;
                }
                if (library.dodgeSkid != null)
                {
                    return state.DodgeMirror && library.dodgeSkidMirror != null
                        ? CharacterClipId.DodgeSkidMirror
                        : CharacterClipId.DodgeSkid;
                }
            }
            if (state.DodgeMode == DodgeMode.PerfectMacaco && library != null && library.dodgeMacaco != null)
            {
                return state.DodgeMirror && library.dodgeMacacoMirror != null
                    ? CharacterClipId.DodgeMacacoMirror
                    : CharacterClipId.DodgeMacaco;
            }
            if (state.DodgeMode == DodgeMode.PerfectSkidFwd && library != null && library.dodgeSkidFwd != null)
            {
                return state.DodgeMirror && library.dodgeSkidFwdMirror != null
                    ? CharacterClipId.DodgeSkidFwdMirror
                    : CharacterClipId.DodgeSkidFwd;
            }
            if (state.DodgeMode == DodgeMode.PerfectDuckAlt && library != null && library.dodgeDuckAlt != null)
            {
                return state.DodgeMirror && library.dodgeDuckAltMirror != null
                    ? CharacterClipId.DodgeDuckAltMirror
                    : CharacterClipId.DodgeDuckAlt;
            }
            if (state.DodgeUseLimbo && library != null && library.dodgeLimbo != null)
            {
                return state.DodgeMirror && library.dodgeLimboMirror != null
                    ? CharacterClipId.DodgeLimboMirror
                    : CharacterClipId.DodgeLimbo;
            }
            return state.DodgeMirror && library != null && library.dodgeDuckMirror != null
                ? CharacterClipId.DodgeDuckMirror
                : CharacterClipId.DodgeDuck;
        }

        public float ActivePelvisYawRad()
        {
            if (!state.Dodging ||
                state.DodgeMode != DodgeMode.PerfectSkid ||
                Mathf.Abs(state.DodgeStepPelvisYawRad) <= 1e-4f)
            {
                return 0f;
            }

            float dur = Mathf.Max(1e-4f, state.DodgeDur);
            float norm = Mathf.Clamp01(state.DodgeTimer / dur);
            float easeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.045f, state.DodgeTimer));
            // PerfectSkid unwinds its sideways pelvis rotation smoothly in sync with standing recovery (28%..82%).
            float easeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.82f, norm));
            return state.DodgeStepPelvisYawRad * easeIn * easeOut;
        }

        public void TickCooldown(float dt)
        {
            if (state.DodgeStepCooldownT > 0f)
            {
                state.DodgeStepCooldownT = Mathf.Max(0f, state.DodgeStepCooldownT - dt);
            }
            if (state.PerfectDodgeFollowUpT > 0f)
            {
                state.PerfectDodgeFollowUpT = Mathf.Max(0f, state.PerfectDodgeFollowUpT - dt);
            }
            if (state.PerfectDodgeFollowUpSpentFlashT > 0f)
            {
                state.PerfectDodgeFollowUpSpentFlashT = Mathf.Max(0f, state.PerfectDodgeFollowUpSpentFlashT - dt);
            }
        }

        public bool CanCancelRecovery()
        {
            if (!state.Dodging) return false;
            float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
            return norm >= ActiveCancelNorm();
        }

        public bool CanCancelForParry()
        {
            if (!state.Dodging) return true;
            if (state.DodgeMode == DodgeMode.DirectionalStep)
            {
                float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
                return norm >= cfg.stepDodgeParryCancelNorm;
            }
            return CanCancelRecovery();
        }

        public bool CanChainNextAction(DodgeMode nextMode, int incomingAttackId, bool nextIsPerfect = true)
        {
            if (!state.Dodging) return true;

            if (!nextIsPerfect &&
                (state.DodgeMode == DodgeMode.DodgeRoll ||
                 state.DodgeMode == DodgeMode.DirectionalStep ||
                 state.DodgeMode == DodgeMode.PerfectMacaco))
            {
                // Regular (non-perfect) rolls/steps/dives finish burst & catch before another non-perfect press can chain,
                // while a true incoming Perfect Dodge can still cancel early at ActiveCancelNorm().
                if (nextMode == DodgeMode.DirectionalStep && state.DodgeStepCooldownT > 0f) return false;
                float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
                return norm >= ActiveMoveCancelNorm();
            }

            if (!CanCancelRecovery()) return false;

            // Perfect dodge chaining requires a distinct incoming attack id (Hit 1 -> Hit 2)
            bool modeCanBePerfect = nextIsPerfect && (
                nextMode == DodgeMode.PerfectDuck ||
                nextMode == DodgeMode.PerfectDuckAlt ||
                nextMode == DodgeMode.PerfectSkidFwd ||
                nextMode == DodgeMode.PerfectLimbo ||
                nextMode == DodgeMode.PerfectSkid);
            if (modeCanBePerfect && state.IsPerfectDodging)
            {
                return incomingAttackId != state.DodgeLastHitIndex;
            }

            return true;
        }

        public bool CanChainNextDodge(int incomingAttackId)
        {
            return CanChainNextAction(DodgeMode.PerfectDuck, incomingAttackId, nextIsPerfect: true);
        }

        private float ActiveCancelNorm()
        {
            if (library != null)
            {
                if (state.DodgeMode == DodgeMode.PerfectLimbo && library.dodgeLimboLastFrame > 0 && library.dodgeLimboCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeLimboCancelFrame / library.dodgeLimboLastFrame);
                }
                if (state.DodgeMode == DodgeMode.PerfectDuck && library.dodgeDuckLastFrame > 0 && library.dodgeDuckCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeDuckCancelFrame / library.dodgeDuckLastFrame);
                }
                if (state.DodgeMode == DodgeMode.PerfectDuckAlt && library.dodgeDuckAltLastFrame > 0 && library.dodgeDuckAltCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeDuckAltCancelFrame / library.dodgeDuckAltLastFrame);
                }
                if (state.DodgeMode == DodgeMode.PerfectSkidFwd && library.dodgeSkidFwdLastFrame > 0 && library.dodgeSkidFwdCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeSkidFwdCancelFrame / library.dodgeSkidFwdLastFrame);
                }
                if (state.DodgeMode == DodgeMode.PerfectSkid)
                {
                    if (state.DodgeSkidUseBackDiag && library.dodgeSkidBackDiagLastFrame > 0 && library.dodgeSkidBackDiagCancelFrame > 0)
                    {
                        return Mathf.Clamp01((float)library.dodgeSkidBackDiagCancelFrame / library.dodgeSkidBackDiagLastFrame);
                    }
                    if (library.dodgeSkidLastFrame > 0 && library.dodgeSkidCancelFrame > 0)
                    {
                        return Mathf.Clamp01((float)library.dodgeSkidCancelFrame / library.dodgeSkidLastFrame);
                    }
                }
                if (state.DodgeMode == DodgeMode.PerfectMacaco && library.dodgeMacacoLastFrame > 0 && library.dodgeMacacoCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeMacacoCancelFrame / library.dodgeMacacoLastFrame);
                }
            }

            return state.DodgeMode switch
            {
                DodgeMode.CenterBlock => cfg.blockCancelNorm,
                DodgeMode.DodgeRoll => dodgeRollFromPerfectDodge ? 0.28f : cfg.lockRollCancelNorm,
                DodgeMode.DirectionalStep => cfg.stepDodgeActionCancelNorm,
                _ => cfg.dodgeCancelNorm,
            };
        }

        private float ActiveMoveCancelNorm()
        {
            float baseCancel = ActiveCancelNorm();
            if (state.DodgeMode == DodgeMode.DodgeRoll)
            {
                return Mathf.Max(baseCancel, cfg.lockRollCancelNorm);
            }
            if (state.DodgeMode == DodgeMode.DirectionalStep)
            {
                return Mathf.Max(baseCancel, cfg.stepDodgeMoveCancelNorm);
            }
            if (state.DodgeMode == DodgeMode.PerfectSkid && state.DodgeDur > 0.90f)
            {
                return Mathf.Max(baseCancel, 0.32f);
            }
            // PerfectMacaco performs an authentic Mixamo Running Dive Roll dive -> flat-palm handstand (0 deg yaw) ->
            // explosive live-steered handstand spring vault into hero two-foot catch (~f36, ~65% of 55f):
            // held WASD steers the handstand spring takeoff without self-canceling, while explicit Hit 2 dodges & Dodge Drive Space flips cancel cleanly at f30 (0.500s)!
            if (state.DodgeMode == DodgeMode.PerfectMacaco)
            {
                return Mathf.Max(baseCancel, 0.66f);
            }
            return baseCancel;
        }

        private float ActiveBlendOut()
        {
            return state.DodgeMode switch
            {
                DodgeMode.CenterBlock => cfg.blockBlendOut,
                DodgeMode.DodgeRoll => cfg.rollBlendOut,
                DodgeMode.DirectionalStep => cfg.stepDodgeBlendOut,
                _ => cfg.dodgeBlendOut,
            };
        }

        public string RejectReason(
            bool hasLockTarget,
            bool wantDirectionalStep,
            bool hasIncomingThreat,
            int incomingAttackId,
            out DodgeMode plannedMode)
        {
            plannedMode = DodgeMode.None;
            if (!state.ActiveCapabilities.canGroundDodge) return "stance-disabled";
            if (library == null) return "no-clip";
            if (state.Attacking) return "busy-attack";
            if (state.Jumping || state.Falling || state.Airborne) return "airborne";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Rolling) return "busy-roll";
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return "busy-hardland";

            bool allowPerfectDodge = state.ActiveCapabilities.canPerfectDodge;
            bool allowDodgeDrive = state.ActiveCapabilities.canDodgeDrive;
            bool allowHandstandDive = state.ActiveCapabilities.canUseHandstandDive;
            bool effectiveThreat = hasIncomingThreat && allowPerfectDodge;
            bool effectiveDrive = state.HasPerfectDodgeFollowUp && allowDodgeDrive;

            bool hasSkid = library.GetClip(CharacterClipId.DodgeSkid) != null ||
                           library.GetClip(CharacterClipId.DodgeSkidBackDiag) != null;
            bool hasMacaco = allowHandstandDive && library.GetClip(CharacterClipId.DodgeMacaco) != null;
            bool hasRoll = library.GetClip(CharacterClipId.Roll) != null;
            bool hasPerfect = library.GetClip(CharacterClipId.DodgeDuck) != null ||
                              library.GetClip(CharacterClipId.DodgeDuckAlt) != null ||
                              library.GetClip(CharacterClipId.DodgeSkidFwd) != null;
            bool hasBlock = library.GetClip(CharacterClipId.BlockCenter) != null;

            bool nextIsPerfect = false;
            if (wantDirectionalStep && effectiveThreat && hasSkid)
            {
                // All grounded directional Perfect Dodges (both activating Dodge Drive and chaining while active)
                // route to Directional Perfect Skid across all 360 deg directions (Standing Corkscrew Evade removed).
                nextIsPerfect = true;
                plannedMode = DodgeMode.PerfectSkid;
            }
            else if (effectiveThreat && hasPerfect)
            {
                // Neutral (directionless) Perfect Dodge: DodgeDuck, DodgeDuckAlt, or DodgeSkidFwd
                // (no lock-on required; DodgeSkidFwd is exclusive to neutral zero-WASD Perfect Dodge).
                nextIsPerfect = true;
                plannedMode = DodgeMode.PerfectDuck;
            }
            else if (wantDirectionalStep && !effectiveThreat)
            {
                // Directional dodge outside an incoming threat window (Free-Roam, Free-Aim, OR Lock-On):
                // - While Dodge Drive is active and Handstand Dive is permitted -> upgraded Handstand Dive (DodgeMacaco)!
                // - When useDirectionalStepDodge is enabled -> Sekiro-profile 60fps Directional Step-Dodge!
                // - Otherwise -> standard grounded Combat Roll (CharacterClipId.Roll), scaled by stance groundDodgeDistanceMultiplier!
                if (effectiveDrive && hasMacaco)
                {
                    plannedMode = DodgeMode.PerfectMacaco;
                }
                else if (ShouldUseDirectionalStepDodge())
                {
                    if (!state.Dodging && state.DodgeStepCooldownT > 0f) return "step-cooldown";
                    plannedMode = DodgeMode.DirectionalStep;
                }
                else if (hasRoll)
                {
                    plannedMode = DodgeMode.DodgeRoll;
                }
                else if (hasLockTarget && hasBlock)
                {
                    plannedMode = DodgeMode.CenterBlock;
                }
                else
                {
                    return "no-incoming-swing";
                }
            }
            else if (!hasLockTarget)
            {
                // Neutral dodge outside Lock-On & outside an incoming threat window (Free-Roam / Free-Aim):
                // Routes to Directional Step-Dodge when useDirectionalStepDodge is enabled, otherwise Combat Roll.
                if (ShouldUseDirectionalStepDodge())
                {
                    if (!state.Dodging && state.DodgeStepCooldownT > 0f) return "step-cooldown";
                    plannedMode = DodgeMode.DirectionalStep;
                }
                else if (hasRoll)
                {
                    plannedMode = DodgeMode.DodgeRoll;
                }
                else
                {
                    return "no-incoming-swing";
                }
            }
            else if (hasBlock)
            {
                plannedMode = DodgeMode.CenterBlock;
            }
            else
            {
                return effectiveThreat ? "no-clip" : "no-incoming-swing";
            }

            if (state.Dodging && !CanChainNextAction(plannedMode, incomingAttackId, nextIsPerfect))
            {
                return "busy-dodge";
            }

            return null;
        }

        public bool Request(
            CharacterRigController rig,
            Transform root,
            Vector3 targetFocus,
            Vector3 liveInput,
            bool hasLockTarget,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust,
            bool hasFreeAimFocus = false)
        {
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            float deadzone = Mathf.Max(0.05f, cfg.dodgeStepInputDeadzone);
            bool wantDirectionalStep = flatInput.sqrMagnitude >= deadzone * deadzone;

            DodgeThreatInfo threat = default;
            bool hasThreat = threatSource != null &&
                             root != null &&
                             threatSource.TryQueryPerfectDodgeWindow(root.position, cfg.dodgeThreatRange, out threat);

            // Preserve neutral block against low/vertical attacks. Only a high arc can grant a duck.
            bool canEvade = hasThreat && (wantDirectionalStep || !threat.RequiresDisplacement);
            string reason = RejectReason(hasLockTarget, wantDirectionalStep, canEvade, threat.AttackId, out DodgeMode plannedMode);
            if (reason != null)
            {
                DevLog.Event("Dodge", "Reject", $"reason={reason} locked={hasLockTarget} dirStep={wantDirectionalStep} threat={hasThreat} drive={state.HasPerfectDodgeFollowUp} stepCd={state.DodgeStepCooldownT:F2}s");
                return false;
            }

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            Vector3 dodgeFwd;
            if (hasLockTarget)
            {
                Vector3 toTarget = targetFocus - root.position;
                toTarget.y = 0f;
                dodgeFwd = toTarget.sqrMagnitude > 1e-4f
                    ? toTarget.normalized
                    : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            }
            else if (hasThreat)
            {
                // Face the incoming threat source even without lock-on so backward/forward/lateral skids
                // and neutral duck/limbo all orient intelligibly against the real danger.
                Vector3 toThreat = threat.ThreatWorldPos - root.position;
                toThreat.y = 0f;
                dodgeFwd = toThreat.sqrMagnitude > 1e-4f
                    ? toThreat.normalized
                    : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            }
            else if (hasFreeAimFocus && !wantDirectionalStep)
            {
                // Neutral dodge in Free-Aim faces the detected enemy and cleanly backsteps away from them.
                Vector3 toFocus = targetFocus - root.position;
                toFocus.y = 0f;
                dodgeFwd = toFocus.sqrMagnitude > 1e-4f
                    ? toFocus.normalized
                    : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            }
            else
            {
                dodgeFwd = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            }
            Vector3 dodgeRight = new Vector3(dodgeFwd.z, 0f, -dodgeFwd.x).normalized;

            // Suppress sprint locomotion & visuals while dodge owns the body (no animation competition).
            state.DodgeDriveSprintActive = false;
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            state.SpeedMeter = 0f;
            state.DodgeForward = dodgeFwd;
            state.DodgeRight = dodgeRight;

            if (plannedMode == DodgeMode.DirectionalStep)
            {
                StartDirectionalStepDodge(
                    rig,
                    root,
                    flatInput,
                    wantDirectionalStep,
                    dodgeFwd,
                    dodgeRight,
                    hasLockTarget,
                    hasFreeAimFocus,
                    cameraImpulse,
                    footDust);
                return true;
            }

            if (plannedMode == DodgeMode.DodgeRoll)
            {
                Vector3 rollDir = wantDirectionalStep
                    ? flatInput.normalized
                    : (hasFreeAimFocus ? -dodgeFwd : dodgeFwd);
                StartDodgeRoll(rig, root, rollDir, dodgeFwd, cameraImpulse, footDust);
                return true;
            }

            if (plannedMode == DodgeMode.PerfectSkid)
            {
                StartPerfectSkid(rig, root, flatInput.normalized, dodgeFwd, dodgeRight, threat, threatSource, cameraImpulse, footDust);
                return true;
            }

            if (plannedMode == DodgeMode.PerfectMacaco)
            {
                StartHandstandDive(rig, root, flatInput.normalized, dodgeFwd, dodgeRight, hasLockTarget, cameraImpulse, footDust);
                return true;
            }

            if (plannedMode == DodgeMode.CenterBlock)
            {
                StartCenterBlock(rig, root, dodgeFwd, cameraImpulse, footDust);
                return true;
            }

            StartPerfectDodge(rig, root, flatInput, dodgeFwd, dodgeRight, threat, threatSource, cameraImpulse, footDust);
            return true;
        }

        /// <summary>
        /// Routes lock-on directional <c>Space + WASD</c> cleanly into the Sekiro-profile directional step-dodge
        /// when <see cref="CharacterLocomotionConfig.useDirectionalStepDodge"/> is enabled, without activating
        /// Perfect Dodge or Dodge Drive.
        /// </summary>
        public bool RequestLockOnDirectionalStep(
            CharacterRigController rig,
            Transform root,
            Vector3 targetFocus,
            Vector3 liveInput,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            if (!ShouldUseDirectionalStepDodge()) return false;
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            float deadzone = Mathf.Max(0.05f, cfg.dodgeStepInputDeadzone);
            if (flatInput.sqrMagnitude < deadzone * deadzone) return false;

            string reason = RejectReason(
                hasLockTarget: true,
                wantDirectionalStep: true,
                hasIncomingThreat: false,
                incomingAttackId: 0,
                out DodgeMode plannedMode);
            if (reason != null || plannedMode != DodgeMode.DirectionalStep)
            {
                DevLog.Event("Dodge", "LockSpaceStepReject", $"reason={reason ?? plannedMode.ToString()} cd={state.DodgeStepCooldownT:F2}s");
                return false;
            }

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            Vector3 toTarget = root != null ? (targetFocus - root.position) : Vector3.forward;
            toTarget.y = 0f;
            Vector3 dodgeFwd = toTarget.sqrMagnitude > 1e-4f
                ? toTarget.normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            Vector3 dodgeRight = new Vector3(dodgeFwd.z, 0f, -dodgeFwd.x).normalized;

            state.DodgeDriveSprintActive = false;
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.WasSprinting = false;
            state.Sprint = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            state.SpeedMeter = 0f;
            state.DodgeForward = dodgeFwd;
            state.DodgeRight = dodgeRight;

            StartDirectionalStepDodge(
                rig,
                root,
                flatInput,
                wantDirectionalStep: true,
                dodgeFwd,
                dodgeRight,
                hasLockTarget: true,
                hasFreeAimFocus: false,
                cameraImpulse,
                footDust);
            return true;
        }

        private CharacterClipId ResolveDirectionalStepClip(DodgeStepDirection dir)
        {
            switch (dir)
            {
                case DodgeStepDirection.Back:
                    if (library.dodgeStepBack != null)
                    {
                        return state.DodgeMirror && library.dodgeStepBackMirror != null
                            ? CharacterClipId.DodgeStepBackMirror
                            : CharacterClipId.DodgeStepBack;
                    }
                    break;
                case DodgeStepDirection.Left:
                    if (library.dodgeStepLeft != null) return CharacterClipId.DodgeStepLeft;
                    if (library.dodgeStep != null) return CharacterClipId.DodgeStep;
                    break;
                case DodgeStepDirection.Right:
                    if (library.dodgeStepRight != null) return CharacterClipId.DodgeStepRight;
                    if (library.dodgeStepMirror != null) return CharacterClipId.DodgeStepMirror;
                    break;
                case DodgeStepDirection.Forward:
                default:
                    if (state.DodgeStepUseFreeRoam && library.dodgeStepFreeFwd != null)
                    {
                        return CharacterClipId.DodgeStepFreeFwd;
                    }
                    if (state.DodgeStepUseFwdDiag && library.dodgeStepFwdDiag != null)
                    {
                        return state.DodgeMirror && library.dodgeStepFwdDiagMirror != null
                            ? CharacterClipId.DodgeStepFwdDiagMirror
                            : CharacterClipId.DodgeStepFwdDiag;
                    }
                    if (library.dodgeStepFwd != null) return CharacterClipId.DodgeStepFwd;
                    break;
            }

            if (library.dodgeStepFwd != null) return CharacterClipId.DodgeStepFwd;
            if (library.dodgeStepBack != null) return CharacterClipId.DodgeStepBack;
            if (library.dodgeStepLeft != null) return CharacterClipId.DodgeStepLeft;
            if (library.dodgeStepRight != null) return CharacterClipId.DodgeStepRight;
            return CharacterClipId.Roll;
        }

        private void StartDirectionalStepDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 flatInput,
            bool wantDirectionalStep,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            bool hasLockTarget,
            bool hasFreeAimFocus,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            Vector3 stepDir;
            DodgeStepDirection stepKind;
            float faceYaw;
            bool useFwdDiag = false;
            bool useFreeRoam = false;
            bool useMirror = false;
            Vector2 orbitLocal = Vector2.up;

            if (hasLockTarget)
            {
                stepDir = wantDirectionalStep && flatInput.sqrMagnitude > 1e-4f
                    ? flatInput.normalized
                    : dodgeFwd;
                float localFwd = Vector3.Dot(stepDir, dodgeFwd);
                float localRight = Vector3.Dot(stepDir, dodgeRight);
                Vector2 rawLocal = new(localRight, localFwd);
                orbitLocal = rawLocal.sqrMagnitude > 1e-4f ? rawLocal.normalized : Vector2.up;

                // Target-locked directional 60fps anime dash routing:
                // - Straight/diagonal backward (S, S+A, S+D -> localFwd <= -0.35f) -> DodgeStepBack / DodgeStepBackMirror
                // - Forward-diagonal carve (W+D / W+A -> localFwd >= 0.35f && |localRight| >= 0.25f) -> DodgeStepFwdDiag / DodgeStepFwdDiagMirror
                // - Straight forward (W) -> DodgeStepFwd; Left/Right (A/D) -> DodgeStepLeft / native DodgeStepRight
                if (localFwd <= -0.35f)
                {
                    stepKind = DodgeStepDirection.Back;
                    useMirror = localRight <= -0.25f && library.dodgeStepBackMirror != null;
                }
                else if (localFwd >= 0.35f && Mathf.Abs(localRight) >= 0.25f)
                {
                    stepKind = DodgeStepDirection.Forward;
                    useFwdDiag = library.dodgeStepFwdDiag != null;
                    useMirror = localRight < 0f && library.dodgeStepFwdDiagMirror != null;
                }
                else if (Mathf.Abs(localFwd) >= Mathf.Abs(localRight))
                {
                    stepKind = DodgeStepDirection.Forward;
                }
                else
                {
                    stepKind = localRight >= 0f ? DodgeStepDirection.Right : DodgeStepDirection.Left;
                }
                faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            }
            else if (!wantDirectionalStep && hasFreeAimFocus)
            {
                stepDir = -dodgeFwd;
                stepKind = DodgeStepDirection.Back;
                faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            }
            else
            {
                // Free-Roam / Unlocked camera (without target lock): rotate immediately into input (or facing on neutral)
                // and play the Sekiro-style athletic forward quickstep (`DodgeStepFreeFwd`), falling back to `DodgeStepFwd`.
                stepDir = wantDirectionalStep && flatInput.sqrMagnitude > 1e-4f
                    ? flatInput.normalized
                    : dodgeFwd;
                stepKind = DodgeStepDirection.Forward;
                useFreeRoam = library.dodgeStepFreeFwd != null;
                faceYaw = Mathf.Atan2(stepDir.x, stepDir.z);
            }

            if (stepDir.sqrMagnitude < 1e-4f) stepDir = Vector3.forward;
            else stepDir.Normalize();

            state.YawRad = faceYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
            }

            state.DodgeMode = DodgeMode.DirectionalStep;
            state.DodgeStepKind = stepKind;
            state.DodgeStepUseFwdDiag = useFwdDiag;
            state.DodgeStepUseFreeRoam = useFreeRoam;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = false;
            state.DodgeStepDir = stepDir;
            state.DodgeStepAlignedFwd = hasLockTarget ? dodgeFwd : stepDir;
            state.DodgeStepFaceYawRad = faceYaw;
            state.DodgeStepPelvisYawRad = 0f;
            stepUsesLockOrbit = hasLockTarget;
            stepOrbitLocalDir = orbitLocal;
            stepSkidDustFired = false;
            dodgeRollFromPerfectDodge = false;
            dodgeRollInvulnEndTimer = 0f;

            CharacterClipId chosenClip = ActiveClipId();
            // Native 60fps duration (56f / 60fps = 0.9333s) — zero playback speed multipliers!
            float clipDur = library.GetDuration(chosenClip, 56f / 60f);
            state.Dodging = true;
            state.DodgeDur = clipDur;
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            float invulnEnd = stepKind == DodgeStepDirection.Forward
                ? cfg.stepDodgeForwardInvulnNorm
                : cfg.stepDodgeSideBackInvulnNorm;
            state.DodgeInvulnerable = invulnEnd > 0.001f;
            state.DodgeLastHitIndex = 0;
            state.RollCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -stepDir, 0.90f);
            rig?.CloakPhysics?.AddCloakGust(0.85f);
            cameraImpulse?.AddVerticalImpact(0.020f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("step-dodge-in", cfg.stepDodgeBlendIn);

            DevLog.Action("Dodge", "DirectionalStep",
                $"kind={stepKind} clip={chosenClip} locked={hasLockTarget} dir=({stepDir.x:F2},{stepDir.z:F2}) yaw={faceYaw * Mathf.Rad2Deg:F0}deg dur={state.DodgeDur:F3}s");
        }

        private float GetStepDodgeTargetDistance(DodgeStepDirection kind)
        {
            float baseDist = kind switch
            {
                DodgeStepDirection.Forward => cfg.stepDodgeForwardDist,
                DodgeStepDirection.Back => cfg.stepDodgeBackDist,
                _ => cfg.stepDodgeSideDist,
            };
            float stanceScale = Mathf.Clamp(
                state.ActiveCapabilities.groundDodgeDistanceMultiplier > 0.01f
                    ? state.ActiveCapabilities.groundDodgeDistanceMultiplier
                    : 1f,
                0.35f,
                1.4f);
            return Mathf.Max(1.0f, baseDist * stanceScale);
        }

        private float EvalStepDodgeProgress01(DodgeStepDirection kind, float norm)
        {
            Vector2[] track = kind switch
            {
                DodgeStepDirection.Forward when state.DodgeStepUseFreeRoam && library != null && library.dodgeStepFreeFwdRoot != null && library.dodgeStepFreeFwdRoot.Length > 1
                    => library.dodgeStepFreeFwdRoot,
                DodgeStepDirection.Forward when state.DodgeStepUseFwdDiag && library != null && library.dodgeStepFwdDiagRoot != null && library.dodgeStepFwdDiagRoot.Length > 1
                    => library.dodgeStepFwdDiagRoot,
                DodgeStepDirection.Forward => library != null ? library.dodgeStepFwdRoot : null,
                DodgeStepDirection.Back => library != null ? library.dodgeStepBackRoot : null,
                _ => library != null ? library.dodgeStepLeftRoot : null,
            };
            if (track != null && track.Length > 1)
            {
                float total = (track[track.Length - 1] - track[0]).magnitude;
                if (total > 1e-4f)
                {
                    Vector2 cur = CharacterAnimationLibrary.SampleRoot2D(track, norm);
                    return Mathf.Clamp01((cur - track[0]).magnitude / total);
                }
            }
            // Analytical fallback matching our exact 56f Sekiro front-loaded curve (~78% by f24/0.43, ~95% by f36/0.64, 100% by f46/0.82)
            float u = Mathf.Clamp01(norm / 0.82f);
            return 1f - Mathf.Pow(1f - u, 2.35f);
        }

        private void StartDodgeRoll(
            CharacterRigController rig,
            Transform root,
            Vector3 rollDir,
            Vector3 dodgeFwd,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            if (rollDir.sqrMagnitude < 1e-4f)
            {
                rollDir = dodgeFwd.sqrMagnitude > 1e-4f ? dodgeFwd.normalized : Vector3.forward;
            }
            else
            {
                rollDir.Normalize();
            }

            float rollYaw = Mathf.Atan2(rollDir.x, rollDir.z);
            state.YawRad = rollYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, rollYaw * Mathf.Rad2Deg, 0f);
            }

            state.DodgeMode = DodgeMode.DodgeRoll;
            state.DodgeStepKind = DodgeStepDirection.Forward;
            state.DodgeStepUseFwdDiag = false;
            state.DodgeStepUseFreeRoam = false;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = false;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = false;
            state.DodgeStepDir = rollDir;
            state.DodgeStepAlignedFwd = rollDir;
            state.DodgeStepFaceYawRad = rollYaw;
            state.DodgeStepPelvisYawRad = 0f;
            dodgeRollFromPerfectDodge = false;
            dodgeRollInvulnEndTimer = 0f;
            dodgeRollTurnFromYawRad = rollYaw;
            dodgeRollTurnStartNorm = 0f;
            dodgeRollTurnEndNorm = 0f;

            CharacterClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.1667f);
            float scale = Mathf.Max(0.90f, cfg.lockStandardRollAnimScale);
            state.Dodging = true;
            state.DodgeDur = clipDur / scale;
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.RollCooldownT = 0f;
            state.DodgeStepCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -rollDir, 0.85f);
            rig?.CloakPhysics?.AddCloakGust(0.75f);
            cameraImpulse?.AddVerticalImpact(0.025f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("roll-in", cfg.rollBlendIn);

            DevLog.Action("Dodge", "DodgeRoll",
                $"clip={chosenClip} dir=({rollDir.x:F2},{rollDir.z:F2}) yaw={rollYaw * Mathf.Rad2Deg:F0}deg dur={state.DodgeDur:F3}s");
        }

        /// <summary>
        /// Smoothly transitions an active directionless Perfect Dodge (<see cref="DodgeMode.PerfectDuck"/>,
        /// <see cref="DodgeMode.PerfectDuckAlt"/>, <see cref="DodgeMode.PerfectLimbo"/>) into a
        /// directional roll (<see cref="DodgeMode.DodgeRoll"/> / <see cref="CharacterClipId.Roll"/>) when the
        /// player provides WASD input before the dodge finishes:
        /// - Captures live pose BEFORE changing state and plays an S-curve <c>"dodge-to-roll"</c> blend.
        /// - Smoothly pivots root yaw from the dodge facing into <paramref name="liveInput"/> over the roll's
        ///   entry tuck (zero 1-frame world-space snap) and starts right at the low tuck phase (~0.08).
        /// - Preserves remaining Perfect Dodge i-frames, attackId de-dup, and open Dodge Drive gauge.
        /// </summary>
        private void TransitionPerfectDodgeToRoll(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            float prevNorm,
            float prevElapsed,
            float prevDur,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            DodgeMode prevMode = state.DodgeMode;
            Vector3 rollDir = new(liveInput.x, 0f, liveInput.z);
            if (rollDir.sqrMagnitude < 1e-4f)
            {
                rollDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad));
            }
            rollDir.Normalize();

            // 1. Capture live low duck/limbo bone pose BEFORE modifying root or dodge mode so the
            //    S-curve PoseInertia bridge carries torso, hips, arms, and legs cleanly into the tuck.
            poseInertia.CaptureLive(rig);

            float startYaw = state.YawRad;
            float rollYaw = Mathf.Atan2(rollDir.x, rollDir.z);

            float prevInvulnCapSec = Mathf.Min(prevDur * cfg.dodgeInvulnNorm, 0.50f);
            float remInvuln = Mathf.Max(0.18f, prevInvulnCapSec - prevElapsed);

            float clipDur = library.GetDuration(CharacterClipId.Roll, 1.1667f);
            float scale = Mathf.Max(0.90f, cfg.lockStandardRollAnimScale);
            float rollDur = clipDur / scale;
            float entryNorm = Mathf.Clamp(cfg.dodgeToRollStartNorm, 0f, 0.16f);
            float entryTime = entryNorm * rollDur;

            state.DodgeMode = DodgeMode.DodgeRoll;
            state.DodgeStepKind = DodgeStepDirection.Forward;
            state.DodgeStepUseFwdDiag = false;
            state.DodgeStepUseFreeRoam = false;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = false;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = true;
            state.DodgeStepDir = rollDir;
            state.DodgeStepAlignedFwd = rollDir;
            state.DodgeStepFaceYawRad = rollYaw;
            state.DodgeStepPelvisYawRad = 0f;
            state.MoveDir = rollDir;

            state.Dodging = true;
            state.DodgeDur = rollDur;
            state.DodgeTimer = entryTime;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            // Preserve state.DodgeLastHitIndex and open Dodge Drive gauge seamlessly!

            dodgeRollFromPerfectDodge = true;
            dodgeRollInvulnEndTimer = entryTime + remInvuln;
            dodgeRollTurnFromYawRad = startYaw;
            dodgeRollTurnStartNorm = entryNorm;
            dodgeRollTurnEndNorm = Mathf.Clamp(entryNorm + cfg.dodgeToRollYawTurnSpan, entryNorm + 0.08f, 0.45f);

            poseInertia.Play("dodge-to-roll", cfg.dodgeToRollBlendIn);

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -rollDir, 0.90f);
            rig?.CloakPhysics?.AddCloakGust(0.85f);
            cameraImpulse?.AddVerticalImpact(0.020f);

            DevLog.Action("Dodge", "PerfectDodgeToRoll",
                $"from={prevMode} fromNorm={prevNorm:F2} dir=({rollDir.x:F2},{rollDir.z:F2}) yawDelta={Mathf.DeltaAngle(startYaw * Mathf.Rad2Deg, rollYaw * Mathf.Rad2Deg):F0}deg dur={rollDur:F3}s remInvuln={remInvuln:F2}s");
        }

        private void StartCenterBlock(
            CharacterRigController rig,
            Transform root,
            Vector3 dodgeFwd,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
            }

            state.DodgeMode = DodgeMode.CenterBlock;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = false;
            state.DodgeBlockActive = true;
            state.DodgeIsPerfect = false;
            state.DodgeStepPelvisYawRad = 0f;

            CharacterClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 0.5833f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.blockAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeFlashTimer = 0f;
            state.PerfectDodgeFollowUpT = 0f;

            footDust?.SpawnBurst(root.position, DustBurstKind.Land, -dodgeFwd, 0.55f);
            rig?.CloakPhysics?.AddCloakGust(0.35f);
            cameraImpulse?.AddVerticalImpact(0.015f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("block-in", cfg.blockBlendIn);

            DevLog.Action("Dodge", "CenterBlock", $"dur={state.DodgeDur:F3}s activeNorm={cfg.blockActiveNorm:F2}");
        }

        private void StartPerfectDodge(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            DodgeThreatInfo threat,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            Vector3 originPos = root != null ? root.position : Vector3.zero;
            Quaternion originRot = root != null ? root.rotation : Quaternion.identity;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float estDur = library.GetDuration(CharacterClipId.DodgeDuck, 0.6833f) / Mathf.Max(0.5f, cfg.dodgeAnimScale);

            // Stationary neutral Perfect Dodge: emits afterimage without misleading directional speed lines.
            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                originPos,
                originRot,
                Vector3.zero,
                isDirectional: false,
                expectedDuration: estDur,
                attackId: threat.AttackId,
                activatedDodgeDrive: !wasDriveOpen));

            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
            }

            bool useMirror = threat.PreferMirrorDodge;
            if (liveInput.sqrMagnitude > 0.16f)
            {
                float lat = Vector3.Dot(liveInput.normalized, dodgeRight);
                if (Mathf.Abs(lat) > 0.45f)
                {
                    useMirror = lat > 0f;
                }
            }

            bool hasDuck = library.GetClip(CharacterClipId.DodgeDuck) != null;
            bool hasDuckAlt = library.GetClip(CharacterClipId.DodgeDuckAlt) != null;
            bool hasSkidFwd = library.GetClip(CharacterClipId.DodgeSkidFwd) != null;
            bool wasChaining = state.IsPerfectDodging;
            DodgeMode prevMode = state.DodgeMode;

            // Neutral (zero-WASD) Perfect Dodge selects across Lean-Front (PerfectDuck),
            // Lean-Front One-Hand-Down (PerfectDuckAlt), and Matrix Lean-Back (PerfectSkidFwd,
            // moved exclusively out of directional dodges into the neutral pool).
            // When chaining Hit 1 -> Hit 2, never repeat the exact same style back-to-back!
            DodgeMode chosenMode = DodgeMode.PerfectDuck;
            DodgeMode[] pool = new DodgeMode[3];
            int poolCount = 0;
            if (hasDuck) pool[poolCount++] = DodgeMode.PerfectDuck;
            if (hasDuckAlt) pool[poolCount++] = DodgeMode.PerfectDuckAlt;
            if (hasSkidFwd) pool[poolCount++] = DodgeMode.PerfectSkidFwd;

            if (poolCount == 1)
            {
                chosenMode = pool[0];
            }
            else if (poolCount > 1)
            {
                if (wasChaining)
                {
                    DodgeMode[] altPool = new DodgeMode[3];
                    int altCount = 0;
                    for (int i = 0; i < poolCount; i++)
                    {
                        if (pool[i] != prevMode) altPool[altCount++] = pool[i];
                    }
                    chosenMode = altCount > 0 ? altPool[UnityEngine.Random.Range(0, altCount)] : pool[0];
                }
                else
                {
                    chosenMode = pool[UnityEngine.Random.Range(0, poolCount)];
                }
            }

            state.DodgeMode = chosenMode;
            state.DodgeSkidUseFwd = false;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = true;
            state.DodgeStepPelvisYawRad = 0f;

            CharacterClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.3000f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            state.DodgeLastHitIndex = threat.AttackId;
            state.DodgeFlashTimer = 0.65f;
            if (state.ActiveCapabilities.canDodgeDrive)
            {
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            }
            state.RollCooldownT = 0f;

            threatSource?.NotifyAttackDodged(threat.AttackId);

            rig?.CloakPhysics?.AddCloakGust(0.95f);
            cameraImpulse?.AddVerticalImpact(0.030f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", cfg.dodgeBlendIn);

            DevLog.Action("Dodge", "PerfectDodge",
                $"style={chosenMode} clip={chosenClip} attackId={threat.AttackId} mirror={useMirror} win={threat.WindowProgress01:F2} dur={state.DodgeDur:F3}s");
        }

        private void StartPerfectSkid(
            CharacterRigController rig,
            Transform root,
            Vector3 skidDir,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            DodgeThreatInfo threat,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            float localFwd = Vector3.Dot(skidDir, dodgeFwd);
            float localRight = Vector3.Dot(skidDir, dodgeRight);

            // Directional Perfect Skid selection (DodgeSkidAlt has been removed from Perfect Dodge & repurposed
            // into regular target-locked Backstep / Diagonal-Backward DodgeStepBack; DodgeSkidFwd is exclusive to neutral):
            //   - Diagonal-Backward (S+A+F, S+D+F, localFwd <= -0.35 && |localRight| >= 0.25): wide inverted-V braking skid (DodgeSkidBackDiag)
            //   - Forward, Diagonal-Forward, Pure Backward, and Lateral (W, W+A, W+D, S, A, D): low lean-forward one-hand-down skid (DodgeSkid + Mirror)
            bool hasBackDiagSkid = library.dodgeSkidBackDiag != null;
            bool useBackDiag = localFwd <= -0.35f && Mathf.Abs(localRight) >= 0.25f && hasBackDiagSkid;

            Vector3 originPos = root != null ? root.position : Vector3.zero;
            Quaternion originRot = root != null ? root.rotation : Quaternion.identity;
            bool wasDriveOpen = state.HasPerfectDodgeFollowUp;
            float estSkidDur = library.GetDuration(CharacterClipId.DodgeSkid, 1.3000f) / Mathf.Max(0.5f, cfg.dodgeAnimScale);

            PerfectDodgeConfirmed?.Invoke(new PerfectDodgeEvent(
                root,
                originPos,
                originRot,
                skidDir,
                isDirectional: true,
                expectedDuration: estSkidDur,
                attackId: threat.AttackId,
                activatedDodgeDrive: !wasDriveOpen));

            // All directional Perfect Skids face the locked target!
            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
            }

            AnimationClip activeMirrorClip = useBackDiag
                ? library.dodgeSkidBackDiagMirror
                : library.dodgeSkidMirror;
            bool useMirror = Mathf.Abs(localRight) > 0.15f
                ? (localRight < 0f && activeMirrorClip != null)
                : (threat.PreferMirrorDodge && activeMirrorClip != null);

            // Backward DodgeSkid rotates pelvis sideways (~82 deg on pure Back) to align legs against the camera;
            // Diagonal-Backward DodgeSkidBackDiag natively authors its 55 deg sideways inverted-V split (zero extra pelvis twist);
            // Forward / Diagonal-Forward / Lateral DodgeSkid carves cleanly into the movement direction.
            float pelvisYawRad;
            if (useBackDiag)
            {
                pelvisYawRad = 0f;
            }
            else if (localFwd >= 0.35f)
            {
                pelvisYawRad = Mathf.Clamp(localRight * 24f, -24f, 24f) * Mathf.Deg2Rad;
            }
            else if (localFwd <= -0.35f)
            {
                float rawSideways = useMirror
                    ? Mathf.Atan2(localFwd, -localRight)
                    : Mathf.Atan2(-localFwd, localRight);
                pelvisYawRad = Mathf.Clamp(rawSideways, -82f * Mathf.Deg2Rad, 82f * Mathf.Deg2Rad);
            }
            else
            {
                pelvisYawRad = Mathf.Clamp(localRight * 26f, -26f, 26f) * Mathf.Deg2Rad;
            }

            state.DodgeMode = DodgeMode.PerfectSkid;
            state.DodgeSkidUseAlt = false;
            state.DodgeSkidUseFwd = false;
            state.DodgeSkidUseBackDiag = useBackDiag;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = true;
            state.DodgeStepDir = skidDir;
            state.DodgeStepAlignedFwd = dodgeFwd;
            state.DodgeStepFaceYawRad = faceYaw;
            state.DodgeStepPelvisYawRad = pelvisYawRad;

            CharacterClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.3000f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            state.DodgeLastHitIndex = threat.AttackId;
            state.DodgeFlashTimer = 0.65f;
            if (state.ActiveCapabilities.canDodgeDrive)
            {
                state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            }
            state.RollCooldownT = 0f;

            threatSource?.NotifyAttackDodged(threat.AttackId);

            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.035f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", cfg.dodgeBlendIn);

            DevLog.Action("Dodge", "PerfectSkid",
                $"clip={chosenClip} attackId={threat.AttackId} dir=({skidDir.x:F2},{skidDir.z:F2}) mirror={useMirror} pelvisYaw={pelvisYawRad * Mathf.Rad2Deg:F0}deg win={threat.WindowProgress01:F2} dur={state.DodgeDur:F3}s");
        }

        private void StartHandstandDive(
            CharacterRigController rig,
            Transform root,
            Vector3 diveDir,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            bool hasLockTarget,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            float localRight = Vector3.Dot(diveDir, dodgeRight);

            // Mirror selects lead-leg / counterbalance handedness when diving left relative to a locked target.
            bool useMirror = hasLockTarget &&
                             Mathf.Abs(localRight) > 0.10f &&
                             localRight < 0f &&
                             library.dodgeMacacoMirror != null;

            // Straight-forward LockDiveRoll-parity dive -> directional handstand -> front-handspring swing-over
            // traveling continuously along diveDir (0 deg yaw delta during dive & handstand).
            float diveStartYaw = Mathf.Atan2(diveDir.x, diveDir.z);

            state.YawRad = diveStartYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, diveStartYaw * Mathf.Rad2Deg, 0f);
            }

            state.DodgeMode = DodgeMode.PerfectMacaco;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = false;
            state.DodgeStepDir = diveDir;
            state.DodgeStepAlignedFwd = dodgeFwd;
            state.DodgeStepFaceYawRad = diveStartYaw;
            state.DodgeStepPelvisYawRad = 0f;
            macacoHandDustFired = false;
            macacoSpringDustFired = false;
            macacoLandDustFired = false;

            CharacterClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 0.9167f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.RollCooldownT = 0f;

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -diveDir, 1.30f);
            rig?.CloakPhysics?.AddCloakGust(1.25f);
            cameraImpulse?.AddVerticalImpact(0.040f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", cfg.dodgeBlendIn);

            DevLog.Action("Dodge", "HandstandDive",
                $"clip={chosenClip} locked={hasLockTarget} dir=({diveDir.x:F2},{diveDir.z:F2}) mirror={useMirror} diveYaw={diveStartYaw * Mathf.Rad2Deg:F0}deg dur={state.DodgeDur:F3}s");
        }

        public Vector3 StepHorizontalDelta(
            CharacterRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            out bool stillDodging,
            FootDustVfx footDust = null,
            CameraImpulseFeedback cameraImpulse = null)
        {
            stillDodging = false;
            if (!state.Dodging) return Vector3.zero;

            float dur = Mathf.Max(1e-4f, state.DodgeDur);
            float prevNorm = Mathf.Clamp01(state.DodgeTimer / dur);
            state.DodgeTimer += dt;
            float norm = Mathf.Clamp01(state.DodgeTimer / dur);

            state.DodgeWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;

            Vector3 delta = Vector3.zero;
            if (state.DodgeMode == DodgeMode.DirectionalStep)
            {
                state.DodgeBlockActive = false;
                float invulnEnd = state.DodgeStepKind == DodgeStepDirection.Forward
                    ? cfg.stepDodgeForwardInvulnNorm
                    : cfg.stepDodgeSideBackInvulnNorm;
                state.DodgeInvulnerable = norm <= invulnEnd;

                // Lock-on live target-orbiting tangent: re-project initial local step direction onto the live
                // target basis each frame so Left/Right quicksteps carve smoothly around the enemy's flank
                // maintaining combat range (just like Sekiro) instead of drifting away on a straight chord!
                if (stepUsesLockOrbit && state.LockTargetActive && root != null)
                {
                    Vector3 toTarget = state.LockTargetPos - root.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 0.25f)
                    {
                        Vector3 liveFwd = toTarget.normalized;
                        Vector3 liveRight = new(liveFwd.z, 0f, -liveFwd.x);
                        Vector3 orbitDir = liveRight * stepOrbitLocalDir.x + liveFwd * stepOrbitLocalDir.y;
                        if (orbitDir.sqrMagnitude > 1e-4f)
                        {
                            state.DodgeStepDir = orbitDir.normalized;
                            state.DodgeStepAlignedFwd = liveFwd;
                        }
                    }
                }
                // Subtle late-recovery steering when unlocked so forward step curves smoothly into WASD
                else if (!state.LockTargetActive && norm >= 0.55f && liveInput.sqrMagnitude > 0.04f)
                {
                    Vector3 flatIn = new(liveInput.x, 0f, liveInput.z);
                    if (flatIn.sqrMagnitude > 0.04f)
                    {
                        float curYaw = Mathf.Atan2(state.DodgeStepDir.x, state.DodgeStepDir.z);
                        float wishYaw = Mathf.Atan2(flatIn.x, flatIn.z);
                        float yawErr = CharacterLocomotionState.WrapYawRad(wishYaw - curYaw);
                        float nextYaw = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(yawErr, -5.0f * dt, 5.0f * dt));
                        state.DodgeStepDir = new Vector3(Mathf.Sin(nextYaw), 0f, Mathf.Cos(nextYaw)).normalized;
                        state.DodgeStepFaceYawRad = nextYaw;
                    }
                }

                float stepDist = GetStepDodgeTargetDistance(state.DodgeStepKind);
                float prevProg = EvalStepDodgeProgress01(state.DodgeStepKind, prevNorm);
                float curProg = EvalStepDodgeProgress01(state.DodgeStepKind, norm);
                delta = state.DodgeStepDir * ((curProg - prevProg) * stepDist);
                delta.y = 0f;

                // Braking-skid dust burst right at f24 (~0.42 norm) when Niko slams into the low heel brake (Sekiro T792 cue)
                if (!stepSkidDustFired && norm >= 0.42f && root != null)
                {
                    stepSkidDustFired = true;
                    footDust?.SpawnBurst(root.position, DustBurstKind.Land, state.DodgeStepDir, 1.15f);
                    rig?.CloakPhysics?.AddCloakGust(0.65f);
                    cameraImpulse?.AddVerticalImpact(0.015f);
                }

                if (root != null)
                {
                    if (state.LockTargetActive)
                    {
                        // Keep torso locked squarely toward the target throughout Forward/Back/Left/Right step-dodges!
                        Vector3 toTarget = state.LockTargetPos - root.position;
                        toTarget.y = 0f;
                        if (toTarget.sqrMagnitude > 1e-4f)
                        {
                            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                            float diff = CharacterLocomotionState.WrapYawRad(targetYaw - state.YawRad);
                            state.YawRad = CharacterLocomotionState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-18f * dt)));
                            root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                        }
                    }
                    else
                    {
                        state.YawRad = state.DodgeStepFaceYawRad;
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else if (state.DodgeMode == DodgeMode.DodgeRoll)
            {
                state.DodgeBlockActive = false;
                state.DodgeInvulnerable = dodgeRollFromPerfectDodge && state.DodgeTimer <= dodgeRollInvulnEndTimer;

                // Subtle directional steering during late stand-up recovery when unlocked so exiting flows into WASD
                if (!state.LockTargetActive && norm >= 0.65f && liveInput.sqrMagnitude > 0.04f)
                {
                    Vector3 flatIn = new(liveInput.x, 0f, liveInput.z);
                    if (flatIn.sqrMagnitude > 0.04f)
                    {
                        float curYaw = Mathf.Atan2(state.DodgeStepDir.x, state.DodgeStepDir.z);
                        float wishYaw = Mathf.Atan2(flatIn.x, flatIn.z);
                        float yawErr = CharacterLocomotionState.WrapYawRad(wishYaw - curYaw);
                        float nextYaw = CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Clamp(yawErr, -4.0f * dt, 4.0f * dt));
                        state.DodgeStepDir = new Vector3(Mathf.Sin(nextYaw), 0f, Mathf.Cos(nextYaw)).normalized;
                        state.DodgeStepFaceYawRad = nextYaw;
                    }
                }

                float stanceDodgeScale = Mathf.Clamp(state.ActiveCapabilities.groundDodgeDistanceMultiplier > 0.01f ? state.ActiveCapabilities.groundDodgeDistanceMultiplier : 1f, 0.35f, 1.4f);
                float rollDist = Mathf.Max(1.1f, cfg.lockStandardRollDist * cfg.rollDistScale * stanceDodgeScale);
                float prevProg = EvalRollTravel01(prevNorm);
                float curProg = EvalRollTravel01(norm);
                delta = state.DodgeStepDir * ((curProg - prevProg) * rollDist);
                delta.y = 0f;

                if (root != null)
                {
                    if (dodgeRollFromPerfectDodge && norm < dodgeRollTurnEndNorm)
                    {
                        // Smoothly pivot root yaw from the directionless Perfect Dodge facing into the requested
                        // roll direction across the entry tuck so there is ZERO 1-frame world-space snap!
                        float turnU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(dodgeRollTurnStartNorm, dodgeRollTurnEndNorm, norm));
                        float yawDiff = CharacterLocomotionState.WrapYawRad(state.DodgeStepFaceYawRad - dodgeRollTurnFromYawRad);
                        state.YawRad = CharacterLocomotionState.WrapYawRad(dodgeRollTurnFromYawRad + yawDiff * turnU);
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                    else if (norm > 0.78f && state.LockTargetActive)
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
                    else
                    {
                        state.YawRad = state.DodgeStepFaceYawRad;
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            else if (state.DodgeMode == DodgeMode.PerfectSkid)
            {
                state.DodgeBlockActive = false;
                float invulnCapNorm = dur > 1e-4f ? Mathf.Min(cfg.dodgeInvulnNorm, 0.50f / dur) : cfg.dodgeInvulnNorm;
                state.DodgeInvulnerable = norm <= invulnCapNorm;

                Vector2[] skidRoot = state.DodgeSkidUseBackDiag && library != null && library.dodgeSkidBackDiagRoot != null && library.dodgeSkidBackDiagRoot.Length > 1
                    ? library.dodgeSkidBackDiagRoot
                    : (library != null ? library.dodgeSkidRoot : null);
                if (skidRoot != null && skidRoot.Length > 1)
                {
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(skidRoot, prevNorm);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(skidRoot, norm);
                    float dSkid = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeSkidDistScale;
                    delta = state.DodgeStepDir * dSkid;
                    delta.y = 0f;
                }

                if (root != null && state.LockTargetActive)
                {
                    // Keep Niko smoothly facing the locked target while carving around it in the primary low skid pose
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
            else if (state.DodgeMode == DodgeMode.PerfectMacaco)
            {
                // Regular non-perfect Handstand Dive mobility move (no Perfect Dodge i-frames).
                state.DodgeBlockActive = false;
                state.DodgeInvulnerable = false;

                // Live movement-input steering during handstand -> spring push-off (f19..f34):
                // holding a movement direction while in the handstand aims Niko's explosive spring-off vault
                // straight along the player's live input direction (both travel vector and body heading stay synced!).
                if (norm >= 0.34f && norm <= 0.62f && liveInput.sqrMagnitude > 0.04f)
                {
                    Vector3 springWish = new(liveInput.x, 0f, liveInput.z);
                    if (springWish.sqrMagnitude > 0.04f)
                    {
                        springWish.Normalize();
                        Vector3 curDir = state.DodgeStepDir.sqrMagnitude > 1e-4f
                            ? state.DodgeStepDir.normalized
                            : springWish;
                        float curYaw = Mathf.Atan2(curDir.x, curDir.z);
                        float wishYaw = Mathf.Atan2(springWish.x, springWish.z);
                        float diff = CharacterLocomotionState.WrapYawRad(wishYaw - curYaw);
                        float steerRate = norm <= 0.50f ? 9.5f : 2.5f;
                        float stepYaw = Mathf.Sign(diff) * Mathf.Min(Mathf.Abs(diff), steerRate * dt);
                        float newYaw = CharacterLocomotionState.WrapYawRad(curYaw + stepYaw);
                        state.DodgeStepDir = new Vector3(Mathf.Sin(newYaw), 0f, Mathf.Cos(newYaw));
                        state.DodgeStepFaceYawRad = newYaw;
                    }
                }

                Vector2[] macacoRoot = library != null ? library.dodgeMacacoRoot : null;
                if (macacoRoot != null && macacoRoot.Length > 1)
                {
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(macacoRoot, prevNorm);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(macacoRoot, norm);
                    // dodge-macaco.json stores positive glTF X forward travel along diveDir -> live-steered springDir.
                    float dMacaco = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeMacacoDistScale;
                    delta = state.DodgeStepDir * dMacaco;
                    delta.y = 0f;
                }

                if (!macacoHandDustFired && norm >= 0.28f && root != null)
                {
                    macacoHandDustFired = true;
                    footDust?.SpawnBurst(root.position, DustBurstKind.Land, -state.DodgeStepDir, 1.00f);
                    rig?.CloakPhysics?.AddCloakGust(0.85f);
                }
                if (!macacoSpringDustFired && norm >= 0.43f && root != null)
                {
                    macacoSpringDustFired = true;
                    footDust?.SpawnBurst(root.position, DustBurstKind.Land, -state.DodgeStepDir, 1.35f);
                    rig?.CloakPhysics?.AddCloakGust(1.15f);
                }
                if (!macacoLandDustFired && norm >= 0.64f && root != null)
                {
                    macacoLandDustFired = true;
                    footDust?.SpawnBurst(root.position, DustBurstKind.Land, -state.DodgeStepDir, 1.30f);
                }

                // Hold diveDir -> live-steered springDir heading through dive, handstand, and spring vault
                // (f00..f36, yawDelta=0 deg); when locked-on, smoothly square up to the live target during
                // upright hero catch & stand-up (0.66..1.0). When unlocked, keep the steered spring heading!
                if (root != null)
                {
                    float yawSign = state.DodgeMirror ? -1f : 1f;
                    float yawDeltaDeg = library != null ? library.dodgeMacacoYawDeltaDeg : 0f;
                    float turnFrac = 0f;
                    if (Mathf.Abs(yawDeltaDeg) > 1f)
                    {
                        turnFrac = library.dodgeMacacoYawCurve != null && library.dodgeMacacoYawCurve.Length > 1
                            ? CharacterAnimationLibrary.SampleCurve(library.dodgeMacacoYawCurve, norm, 1f)
                            : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.44f, norm));
                    }
                    float postTurnYaw = CharacterLocomotionState.WrapYawRad(state.DodgeStepFaceYawRad + yawSign * yawDeltaDeg * Mathf.Deg2Rad);
                    float faceYaw = CharacterLocomotionState.WrapYawRad(state.DodgeStepFaceYawRad + yawSign * yawDeltaDeg * Mathf.Deg2Rad * turnFrac);

                    if (norm > 0.66f && state.LockTargetActive)
                    {
                        Vector3 toTarget = state.LockTargetPos - root.position;
                        toTarget.y = 0f;
                        if (toTarget.sqrMagnitude > 1e-4f)
                        {
                            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                            float settleT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 1.0f, norm));
                            float yawDiff = CharacterLocomotionState.WrapYawRad(targetYaw - postTurnYaw);
                            faceYaw = CharacterLocomotionState.WrapYawRad(postTurnYaw + yawDiff * settleT);
                        }
                    }
                    state.YawRad = faceYaw;
                    root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
                }
            }
            else if (state.DodgeMode == DodgeMode.CenterBlock)
            {
                state.DodgeInvulnerable = false;
                state.DodgeBlockActive = norm <= cfg.blockActiveNorm;

                Vector2[] blockRoot = library != null ? library.blockCenterRoot : null;
                if (blockRoot != null && blockRoot.Length > 1)
                {
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(blockRoot, prevNorm);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(blockRoot, norm);
                    float dFwd = (rCur.x - rPrev.x) * library.modelToWorldScale;
                    float dRight = (rCur.y - rPrev.y) * library.modelToWorldScale;
                    delta = state.DodgeForward * dFwd + state.DodgeRight * dRight;
                    delta.y = 0f;
                }

                // Track locked target cleanly during block brace
                if (root != null && state.LockTargetActive)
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
                state.DodgeBlockActive = false;
                // Cap perfect-dodge i-frames cleanly at ~0.50s so long recovery animations (e.g. 1.30s dodge-lean-back)
                // protect the entire dodge & peak hold without remaining invulnerable while standing back up.
                float invulnCapNorm = dur > 1e-4f ? Mathf.Min(cfg.dodgeInvulnNorm, 0.50f / dur) : cfg.dodgeInvulnNorm;
                state.DodgeInvulnerable = norm <= invulnCapNorm;

                Vector2[] activeRoot = state.DodgeMode switch
                {
                    DodgeMode.PerfectSkidFwd when library != null && library.dodgeSkidFwdRoot != null && library.dodgeSkidFwdRoot.Length > 1
                        => library.dodgeSkidFwdRoot,
                    DodgeMode.PerfectLimbo when library != null && library.dodgeLimboRoot != null && library.dodgeLimboRoot.Length > 1
                        => library.dodgeLimboRoot,
                    DodgeMode.PerfectDuckAlt when library != null && library.dodgeDuckAltRoot != null && library.dodgeDuckAltRoot.Length > 1
                        => library.dodgeDuckAltRoot,
                    _ => library != null ? library.dodgeDuckRoot : null,
                };
                if (activeRoot != null && activeRoot.Length > 1)
                {
                    Vector2 rPrev = CharacterAnimationLibrary.SampleRoot2D(activeRoot, prevNorm);
                    Vector2 rCur = CharacterAnimationLibrary.SampleRoot2D(activeRoot, norm);
                    float dFwd = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeRootScale;
                    float latSign = state.DodgeMirror ? -1f : 1f;
                    float dRight = (rCur.y - rPrev.y) * latSign * library.modelToWorldScale * cfg.dodgeRootScale;
                    delta = state.DodgeForward * dFwd + state.DodgeRight * dRight;
                    delta.y = 0f;
                }
            }

            if (dt > 1e-5f)
            {
                float instSpd = delta.magnitude / dt;
                state.SpeedMeter = instSpd;
                if (delta.sqrMagnitude > 1e-8f)
                {
                    state.MoveDir = delta.normalized;
                }
            }

            bool hasMove = liveInput.sqrMagnitude > 0.04f;
            bool sprintHoldStepExit = state.DodgeMode == DodgeMode.DirectionalStep &&
                                      state.DodgeStepKind == DodgeStepDirection.Forward &&
                                      hasMove &&
                                      state.ShiftHeld &&
                                      norm >= cfg.stepDodgeSprintHoldExitNorm;
            bool cancelToMove = sprintHoldStepExit || (hasMove && norm >= ActiveMoveCancelNorm());

            // Directionless Perfect Dodge (PerfectDuck / PerfectDuckAlt / PerfectLimbo) + WASD before the
            // dodge animation ends -> smoothly transition into a directional roll carrying the newly requested
            // movement direction and momentum instead of abruptly snapping into walking!
            if (cancelToMove &&
                norm < 1f &&
                IsDirectionlessPerfectDodge(state.DodgeMode) &&
                library != null &&
                library.roll != null)
            {
                TransitionPerfectDodgeToRoll(rig, root, liveInput, norm, state.DodgeTimer, dur, cameraImpulse, footDust);
                stillDodging = true;
                return delta;
            }

            if (norm >= 1f || cancelToMove)
            {
                Finish(rig, root, hasMove, liveInput, sprintHoldStepExit);
                stillDodging = false;
                return delta;
            }

            stillDodging = true;
            return delta;
        }

        public void ApplyAnimation(CharacterAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;
            CharacterClipId clipId = ActiveClipId();
            float clipDur = animDriver.GetClipDuration(clipId, 0.6833f);
            float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
            animDriver.SetClip(clipId, weight, norm * clipDur, loop: false);
        }

        public void Cancel()
        {
            state.Dodging = false;
            state.DodgeMode = DodgeMode.None;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = false;
            state.DodgeStepUseFwdDiag = false;
            state.DodgeStepUseFreeRoam = false;
            state.DodgeSkidUseAlt = false;
            state.DodgeSkidUseFwd = false;
            state.DodgeSkidUseBackDiag = false;
            state.DodgeTimer = 0f;
            state.DodgeWeight = 0f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeStepPelvisYawRad = 0f;
            stepUsesLockOrbit = false;
            stepOrbitLocalDir = Vector2.up;
            stepSkidDustFired = false;
            dodgeRollFromPerfectDodge = false;
            dodgeRollInvulnEndTimer = 0f;
            dodgeRollTurnFromYawRad = 0f;
            dodgeRollTurnStartNorm = 0f;
            dodgeRollTurnEndNorm = 0f;
        }

        /// <summary>
        /// Cleanly interrupts dodge/block/step recovery when another player action (attack, jump, roll, stunt)
        /// overwrites the remaining recovery frames, preserving pose continuity via PoseInertia.
        /// </summary>
        public void CancelForAction(CharacterRigController rig)
        {
            if (!state.Dodging) return;
            DodgeMode cancelledMode = state.DodgeMode;
            float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
            Cancel();
            if (cancelledMode == DodgeMode.DirectionalStep)
            {
                state.DodgeStepCooldownT = Mathf.Max(state.DodgeStepCooldownT, cfg.stepDodgeCooldown);
            }
            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-cancel", 0.08f);
            DevLog.Action("Dodge", "CancelRecovery", $"mode={cancelledMode} norm={norm:F2}");
        }

        /// <summary>
        /// Immediately cancels an active Dodge Drive dodge, consumes the remaining Dodge Drive gauge,
        /// transfers momentum into the intended movement direction, and launches directly into Evolved Sprint
        /// with pose-matched stride continuity and zero overlapping dodge movement.
        /// </summary>
        public bool CancelIntoEvolvedSprint(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx footDust)
        {
            if (!state.ActiveCapabilities.canEvolvedSprint ||
                !state.ActiveCapabilities.canDodgeDrive ||
                !state.ActiveCapabilities.canDodgeDriveSprintEvolution ||
                !state.Dodging || !state.HasPerfectDodgeFollowUp || state.LockTargetActive)
            {
                return false;
            }

            DodgeMode endedMode = state.DodgeMode;
            bool hadStepDir = endedMode == DodgeMode.DirectionalStep ||
                              endedMode == DodgeMode.DodgeRoll ||
                              endedMode == DodgeMode.PerfectSkid ||
                              endedMode == DodgeMode.PerfectMacaco;
            Vector3 prevDodgeDir = new(state.DodgeStepDir.x, 0f, state.DodgeStepDir.z);
            float remainingDrive = state.PerfectDodgeFollowUpT;

            // 1. Capture live dodge pose before cancelling so PoseInertia blends seamlessly into Sprint.
            poseInertia.CaptureLive(rig);

            // 2. Genuinely terminate the active dodge state and consume the remaining Dodge Drive.
            Cancel();
            state.ConsumePerfectDodgeFollowUp("SPRINT DRIVE");

            // 3. Transfer momentum cleanly into the player's intended movement direction (or dodge/facing direction).
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            Vector3 launchDir;
            if (flatInput.sqrMagnitude > 0.04f)
            {
                launchDir = flatInput.normalized;
            }
            else if (hadStepDir && prevDodgeDir.sqrMagnitude > 0.04f)
            {
                launchDir = prevDodgeDir.normalized;
            }
            else
            {
                launchDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            }

            float launchYaw = Mathf.Atan2(launchDir.x, launchDir.z);
            state.MoveDir = launchDir;
            state.YawRad = launchYaw;
            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, launchYaw * Mathf.Rad2Deg, 0f);
            }

            // 4. Activate Evolved Sprint immediately with preserved momentum.
            float launchSpeed = Mathf.Max(state.SpeedMeter, cfg.sprintSpeed * 0.94f);
            state.DodgeDriveSprintActive = true;
            state.GaitEvolved = true;
            state.EvolvedGraceT = 0.28f;
            state.JumpLandGraceT = 0.25f;
            state.GaitLevel = 2f;
            state.GaitTier = LocomotionGaitTier.Sprint;
            state.GaitSprint = true;
            state.GaitMix = 1f;
            state.RunEvolveT = cfg.sprintEvolveTime;
            state.SpeedMeter = launchSpeed;
            state.Walk = 1f;
            state.Pace = 1f;
            state.Sprint = 1f;
            state.SprintMul = Mathf.Max(1f, launchSpeed / Mathf.Max(0.1f, cfg.jogSpeed));
            state.WasSprinting = true;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;

            if (strideClock != null && library != null && rig != null)
            {
                poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(library, CharacterClipId.Sprint, tempMatchQuats);
                strideClock.SyncStridesFrom(LocomotionGaitTier.Sprint, phase);
            }
            poseInertia.Play("dodge-to-sprint", 0.10f);

            footDust?.SpawnBurst(root != null ? root.position : Vector3.zero, DustBurstKind.Land, -launchDir, 1.30f);
            rig?.CloakPhysics?.AddCloakGust(1.15f);
            cameraImpulse?.AddVerticalImpact(0.025f);

            DevLog.Action("Dodge", "DodgeDriveSprintCancel",
                $"from={endedMode} consumedDrive={remainingDrive:F2}s dir=({launchDir.x:F2},{launchDir.z:F2}) speed={launchSpeed:F2}");
            return true;
        }

        private static float EvalRollTravel01(float norm)
        {
            float u = Mathf.Clamp01(norm / 0.78f);
            return 1f - Mathf.Pow(1f - u, 1.85f);
        }

        private void Finish(CharacterRigController rig, Transform root, bool toMove, Vector3 liveInput, bool sprintHoldStepExit = false)
        {
            DodgeMode endedMode = state.DodgeMode;
            bool wasRoll = endedMode == DodgeMode.DodgeRoll;
            bool wasStep = endedMode == DodgeMode.DirectionalStep;
            float exitCarrySpeed = (wasRoll || wasStep) ? state.SpeedMeter : 0f;
            float blendOut = ActiveBlendOut();

            state.Dodging = false;
            state.DodgeMode = DodgeMode.None;
            state.DodgeBlockActive = false;
            state.DodgeIsPerfect = false;
            state.DodgeStepUseFwdDiag = false;
            state.DodgeStepUseFreeRoam = false;
            state.DodgeSkidUseAlt = false;
            state.DodgeSkidUseFwd = false;
            state.DodgeSkidUseBackDiag = false;
            state.DodgeTimer = state.DodgeDur;
            state.DodgeWeight = 0f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeStepPelvisYawRad = 0f;
            if (wasStep)
            {
                state.DodgeStepCooldownT = Mathf.Max(state.DodgeStepCooldownT, cfg.stepDodgeCooldown);
            }
            stepUsesLockOrbit = false;
            stepOrbitLocalDir = Vector2.up;
            stepSkidDustFired = false;
            dodgeRollFromPerfectDodge = false;
            dodgeRollInvulnEndTimer = 0f;
            dodgeRollTurnFromYawRad = 0f;
            dodgeRollTurnStartNorm = 0f;
            dodgeRollTurnEndNorm = 0f;

            Vector3 flatLive = new(liveInput.x, 0f, liveInput.z);
            if (!state.LockTargetActive && toMove && flatLive.sqrMagnitude > 0.04f)
            {
                state.MoveDir = flatLive.normalized;
            }

            LocomotionGaitTier matchGait = LocomotionGaitTier.Jog;
            CharacterClipId matchClip = CharacterClipId.Jog;
            if (!toMove)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.RunEvolveT = 0f;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.WasSprinting = false;
                state.Sprint = 0f;
                state.SprintMul = 1f;
                state.SpeedMeter = 0f;
            }
            else if ((wasRoll || sprintHoldStepExit || (wasStep && state.ShiftHeld)) && !state.LockTargetActive && state.SprintIntentActive && state.ActiveCapabilities.canRun)
            {
                // Carry roll/forward-step momentum directly into Run when holding SHIFT on exit,
                // strictly respecting Armed/Unarmed stance speed caps (never leaking Evolved Sprint).
                float walkCap = cfg.jogSpeed * Mathf.Max(0.4f, state.ActiveCapabilities.walkSpeedMultiplier);
                float runCap = cfg.runSpeed * Mathf.Max(0.4f, state.ActiveCapabilities.runSpeedMultiplier);
                state.Walk = 1f;
                state.Pace = 1f;
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitSprint = false;
                state.GaitEvolved = false;
                state.GaitMix = 0.5f;
                state.SpeedMeter = Mathf.Min(Mathf.Max(exitCarrySpeed, walkCap * 1.18f), runCap);
                matchGait = LocomotionGaitTier.Run;
                matchClip = CharacterClipId.Run;
            }
            else
            {
                float walkMul = Mathf.Max(0.4f, state.ActiveCapabilities.walkSpeedMultiplier);
                float lockMul = Mathf.Max(0.4f, state.ActiveCapabilities.lockMoveSpeedMultiplier);
                state.SpeedMeter = state.LockTargetActive
                    ? (state.ShiftHeld && state.ActiveCapabilities.canRun ? cfg.lockRunSpeed * lockMul * 0.90f : cfg.lockJogSpeed * lockMul * 0.85f)
                    : ((wasRoll || wasStep) ? Mathf.Max(cfg.jogSpeed * walkMul * 0.92f, Mathf.Min(exitCarrySpeed, cfg.jogSpeed * walkMul * 1.05f)) : cfg.jogSpeed * walkMul * 0.85f);
                if (!state.LockTargetActive)
                {
                    state.Walk = 1f;
                    state.Pace = 1f;
                    state.GaitLevel = 0f;
                    state.GaitTier = LocomotionGaitTier.Jog;
                    state.GaitSprint = false;
                    state.GaitMix = 0f;
                }
            }

            poseInertia.CaptureLive(rig);
            if (!state.LockTargetActive && toMove && strideClock != null && library != null && rig != null)
            {
                poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(library, matchClip, tempMatchQuats);
                strideClock.SyncStridesFrom(matchGait, phase);
            }
            poseInertia.Play("dodge-out", blendOut);

            DevLog.Action("Dodge", "End", $"mode={endedMode} toMove={toMove} gait={matchGait}");
        }
    }
}
