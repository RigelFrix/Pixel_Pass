using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Targeted Lock-On Defensive &amp; Evasion controller (Key.F).
    /// Handles lock-on defensive actions from a single cohesive input:
    /// 1. Directional input + F inside an incoming threat's Perfect Dodge window ->
    ///    Randomly chooses (and alternates on chained hits) between Directional Perfect Skid-Dodge
    ///    (<see cref="NikoClipId.DodgeSkid"/> / <see cref="NikoClipId.DodgeSkidMirror"/>) and
    ///    Directional Perfect Step-Dodge (<see cref="NikoClipId.DodgeStep"/> / <see cref="NikoClipId.DodgeStepBack"/> /
    ///    <see cref="NikoClipId.DodgeStepFwd"/>), granting full Perfect Dodge i-frames and opening Dodge Drive.
    /// 2. Neutral F inside an incoming threat's Perfect Dodge window ->
    ///    Perfect Duck / Matrix Limbo Dodge (<see cref="NikoClipId.DodgeDuck"/> / <see cref="NikoClipId.DodgeDuckAlt"/> / <see cref="NikoClipId.DodgeLimbo"/>)
    ///    with full i-frames, whiff notification, and Hit 1 -&gt; Hit 2 mirrored chaining.
    /// 3. Any F (neutral or directional) outside the Perfect Dodge window ->
    ///    Stylized Standard Center Block (<see cref="NikoClipId.BlockCenter"/>) guarding incoming hits.
    /// </summary>
    public sealed class MoveDodgeController
    {
        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;
        private bool skidMidDustFired;

        public MoveDodgeController(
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

        public NikoClipId ActiveClipId()
        {
            if (state.DodgeMode == NikoDodgeMode.CenterBlock && library != null && library.blockCenter != null)
            {
                return NikoClipId.BlockCenter;
            }
            if (state.DodgeMode == NikoDodgeMode.DirectionalStep && library != null)
            {
                if (state.DodgeStepKind == NikoDodgeStepDirKind.Back && library.dodgeStepBack != null)
                {
                    return state.DodgeMirror && library.dodgeStepBackMirror != null
                        ? NikoClipId.DodgeStepBackMirror
                        : NikoClipId.DodgeStepBack;
                }
                if (state.DodgeStepKind == NikoDodgeStepDirKind.Forward && library.dodgeStepFwd != null)
                {
                    return state.DodgeMirror && library.dodgeStepFwdMirror != null
                        ? NikoClipId.DodgeStepFwdMirror
                        : NikoClipId.DodgeStepFwd;
                }
                if (library.dodgeStep != null)
                {
                    return state.DodgeMirror && library.dodgeStepMirror != null
                        ? NikoClipId.DodgeStepMirror
                        : NikoClipId.DodgeStep;
                }
            }
            if (state.DodgeMode == NikoDodgeMode.PerfectSkid && library != null && library.dodgeSkid != null)
            {
                return state.DodgeMirror && library.dodgeSkidMirror != null
                    ? NikoClipId.DodgeSkidMirror
                    : NikoClipId.DodgeSkid;
            }
            if (state.DodgeMode == NikoDodgeMode.PerfectDuckAlt && library != null && library.dodgeDuckAlt != null)
            {
                return state.DodgeMirror && library.dodgeDuckAltMirror != null
                    ? NikoClipId.DodgeDuckAltMirror
                    : NikoClipId.DodgeDuckAlt;
            }
            if (state.DodgeUseLimbo && library != null && library.dodgeLimbo != null)
            {
                return state.DodgeMirror && library.dodgeLimboMirror != null
                    ? NikoClipId.DodgeLimboMirror
                    : NikoClipId.DodgeLimbo;
            }
            return state.DodgeMirror && library != null && library.dodgeDuckMirror != null
                ? NikoClipId.DodgeDuckMirror
                : NikoClipId.DodgeDuck;
        }

        public float ActivePelvisYawRad()
        {
            if (!state.Dodging ||
                (state.DodgeMode != NikoDodgeMode.DirectionalStep && state.DodgeMode != NikoDodgeMode.PerfectSkid) ||
                Mathf.Abs(state.DodgeStepPelvisYawRad) <= 1e-4f)
            {
                return 0f;
            }

            float dur = Mathf.Max(1e-4f, state.DodgeDur);
            float norm = Mathf.Clamp01(state.DodgeTimer / dur);
            float easeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.045f, state.DodgeTimer));
            // PerfectSkid unwinds its sideways pelvis rotation smoothly in sync with standing recovery (28%..82%);
            // DirectionalStep holds pelvis alignment through airborne hop + touchdown catch (55%..92%).
            float unwindStart = state.DodgeMode == NikoDodgeMode.PerfectSkid ? 0.28f : 0.55f;
            float unwindEnd = state.DodgeMode == NikoDodgeMode.PerfectSkid ? 0.82f : 0.92f;
            float easeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(unwindStart, unwindEnd, norm));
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

        public bool CanChainNextAction(NikoDodgeMode nextMode, int incomingAttackId)
        {
            if (!CanCancelRecovery()) return false;

            // Perfect dodge chaining requires a distinct incoming attack id (Hit 1 -> Hit 2)
            bool nextIsPerfect = nextMode == NikoDodgeMode.PerfectDuck ||
                                 nextMode == NikoDodgeMode.PerfectDuckAlt ||
                                 nextMode == NikoDodgeMode.PerfectLimbo ||
                                 nextMode == NikoDodgeMode.PerfectSkid ||
                                 nextMode == NikoDodgeMode.DirectionalStep;
            if (nextIsPerfect && state.IsPerfectDodging)
            {
                return incomingAttackId != state.DodgeLastHitIndex;
            }

            return true;
        }

        public bool CanChainNextDodge(int incomingAttackId)
        {
            return CanChainNextAction(NikoDodgeMode.PerfectDuck, incomingAttackId);
        }

        private float ActiveCancelNorm()
        {
            if (library != null)
            {
                if (state.DodgeMode == NikoDodgeMode.PerfectLimbo && library.dodgeLimboLastFrame > 0 && library.dodgeLimboCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeLimboCancelFrame / library.dodgeLimboLastFrame);
                }
                if (state.DodgeMode == NikoDodgeMode.PerfectDuck && library.dodgeDuckLastFrame > 0 && library.dodgeDuckCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeDuckCancelFrame / library.dodgeDuckLastFrame);
                }
                if (state.DodgeMode == NikoDodgeMode.PerfectDuckAlt && library.dodgeDuckAltLastFrame > 0 && library.dodgeDuckAltCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeDuckAltCancelFrame / library.dodgeDuckAltLastFrame);
                }
                if (state.DodgeMode == NikoDodgeMode.PerfectSkid && library.dodgeSkidLastFrame > 0 && library.dodgeSkidCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeSkidCancelFrame / library.dodgeSkidLastFrame);
                }
                if (state.DodgeMode == NikoDodgeMode.DirectionalStep &&
                    state.DodgeStepKind == NikoDodgeStepDirKind.Back &&
                    library.dodgeStepBackLastFrame > 0 &&
                    library.dodgeStepBackCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeStepBackCancelFrame / library.dodgeStepBackLastFrame);
                }
                if (state.DodgeMode == NikoDodgeMode.DirectionalStep &&
                    (state.DodgeStepKind == NikoDodgeStepDirKind.Left || state.DodgeStepKind == NikoDodgeStepDirKind.Right) &&
                    library.dodgeStepLastFrame > 0 &&
                    library.dodgeStepCancelFrame > 0)
                {
                    return Mathf.Clamp01((float)library.dodgeStepCancelFrame / library.dodgeStepLastFrame);
                }
            }

            return state.DodgeMode switch
            {
                NikoDodgeMode.CenterBlock => cfg.blockCancelNorm,
                NikoDodgeMode.DirectionalStep => cfg.dodgeStepCancelNorm,
                _ => cfg.dodgeCancelNorm,
            };
        }

        private float ActiveMoveCancelNorm()
        {
            float baseCancel = ActiveCancelNorm();
            // Directional + F actions (DirectionalStep & PerfectSkid) are triggered while WASD is held:
            // wait until touchdown/skid brake finishes (~0.37..0.42s) before held WASD exits into strafing,
            // while explicit action buttons and Hit 2 dodges still cancel immediately at f10 (0.167s)!
            if (state.DodgeMode == NikoDodgeMode.DirectionalStep && state.DodgeDur > 0.90f)
            {
                return Mathf.Max(baseCancel, 0.28f);
            }
            if (state.DodgeMode == NikoDodgeMode.PerfectSkid && state.DodgeDur > 0.90f)
            {
                return Mathf.Max(baseCancel, 0.32f);
            }
            return baseCancel;
        }

        private float ActiveBlendOut()
        {
            return state.DodgeMode switch
            {
                NikoDodgeMode.CenterBlock => cfg.blockBlendOut,
                NikoDodgeMode.DirectionalStep => cfg.dodgeStepBlendOut,
                _ => cfg.dodgeBlendOut,
            };
        }

        public string RejectReason(
            bool hasLockTarget,
            bool wantDirectionalStep,
            bool hasIncomingThreat,
            int incomingAttackId,
            out NikoDodgeMode plannedMode)
        {
            plannedMode = NikoDodgeMode.None;
            if (library == null) return "no-clip";
            if (!hasLockTarget) return "not-locked-on";
            if (state.Attacking) return "busy-attack";
            if (state.Jumping || state.Falling || state.Airborne) return "airborne";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Rolling) return "busy-roll";
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return "busy-hardland";

            bool hasSkid = library.GetClip(NikoClipId.DodgeSkid) != null;
            bool hasStep = library.GetClip(NikoClipId.DodgeStep) != null ||
                           library.GetClip(NikoClipId.DodgeStepBack) != null ||
                           library.GetClip(NikoClipId.DodgeStepFwd) != null;
            bool hasPerfect = library.GetClip(NikoClipId.DodgeDuck) != null ||
                              library.GetClip(NikoClipId.DodgeDuckAlt) != null ||
                              library.GetClip(NikoClipId.DodgeLimbo) != null;
            bool hasBlock = library.GetClip(NikoClipId.BlockCenter) != null;

            if (wantDirectionalStep && hasIncomingThreat && (hasSkid || hasStep))
            {
                plannedMode = hasSkid ? NikoDodgeMode.PerfectSkid : NikoDodgeMode.DirectionalStep;
            }
            else if (hasIncomingThreat && hasPerfect)
            {
                plannedMode = NikoDodgeMode.PerfectDuck;
            }
            else if (hasBlock)
            {
                plannedMode = NikoDodgeMode.CenterBlock;
            }
            else
            {
                return hasIncomingThreat ? "no-clip" : "no-incoming-swing";
            }

            if (state.Dodging && !CanChainNextAction(plannedMode, incomingAttackId))
            {
                return "busy-dodge";
            }

            return null;
        }

        public bool Request(
            NikoRigController rig,
            Transform root,
            Vector3 targetFocus,
            Vector3 liveInput,
            bool hasLockTarget,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            Vector3 flatInput = new(liveInput.x, 0f, liveInput.z);
            float deadzone = Mathf.Max(0.05f, cfg.dodgeStepInputDeadzone);
            bool wantDirectionalStep = flatInput.sqrMagnitude >= deadzone * deadzone;

            DodgeThreatInfo threat = default;
            bool hasThreat = hasLockTarget &&
                             threatSource != null &&
                             root != null &&
                             threatSource.TryQueryPerfectDodgeWindow(root.position, cfg.dodgeThreatRange, out threat);

            string reason = RejectReason(hasLockTarget, wantDirectionalStep, hasThreat, threat.AttackId, out NikoDodgeMode plannedMode);
            if (reason != null)
            {
                DevLog.Event("Dodge", "Reject", $"reason={reason} locked={hasLockTarget} dirStep={wantDirectionalStep} threat={hasThreat} stepCd={state.DodgeStepCooldownT:F2}s");
                return false;
            }

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            Vector3 toTarget = targetFocus - root.position;
            toTarget.y = 0f;
            Vector3 dodgeFwd = toTarget.sqrMagnitude > 1e-4f
                ? toTarget.normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            Vector3 dodgeRight = new Vector3(dodgeFwd.z, 0f, -dodgeFwd.x).normalized;

            // Suppress sprint/evolved state cleanly across all defensive actions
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

            if (plannedMode == NikoDodgeMode.PerfectSkid || plannedMode == NikoDodgeMode.DirectionalStep)
            {
                bool hasSkid = library.GetClip(NikoClipId.DodgeSkid) != null;
                bool hasStep = library.GetClip(NikoClipId.DodgeStep) != null ||
                               library.GetClip(NikoClipId.DodgeStepBack) != null ||
                               library.GetClip(NikoClipId.DodgeStepFwd) != null;
                bool useStep;
                if (hasSkid && hasStep)
                {
                    if (state.IsPerfectDodging && state.DodgeMode == NikoDodgeMode.PerfectSkid)
                    {
                        useStep = true;
                    }
                    else if (state.IsPerfectDodging && state.DodgeMode == NikoDodgeMode.DirectionalStep)
                    {
                        useStep = false;
                    }
                    else
                    {
                        useStep = Random.value < 0.5f;
                    }
                }
                else
                {
                    useStep = hasStep;
                }

                if (useStep)
                {
                    StartPerfectStep(rig, root, flatInput.normalized, dodgeFwd, dodgeRight, threat, threatSource, cameraImpulse, footDust);
                }
                else
                {
                    StartPerfectSkid(rig, root, flatInput.normalized, dodgeFwd, dodgeRight, threat, threatSource, cameraImpulse, footDust);
                }
                return true;
            }

            if (plannedMode == NikoDodgeMode.CenterBlock)
            {
                StartCenterBlock(rig, root, dodgeFwd, cameraImpulse, footDust);
                return true;
            }

            StartPerfectDodge(rig, root, flatInput, dodgeFwd, dodgeRight, threat, threatSource, cameraImpulse, footDust);
            return true;
        }

        private void StartPerfectStep(
            NikoRigController rig,
            Transform root,
            Vector3 stepDir,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            DodgeThreatInfo threat,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            // Classify camera-relative directional input against the locked target into 4 distinct step animations:
            //   - Back    (S+F & S+A/S+D back-diagonals, +/-67.5 deg cone): original DodgeStepBack + pelvis yaw rotated onto diagonal travel line
            //   - Forward (W+F & W+A/W+D front-diagonals, +/-67.5 deg cone): DodgeStepFwd / Mirror
            //   - Left    (A+F): DodgeStep (lateral sidestep Left)
            //   - Right   (D+F): DodgeStepMirror (lateral sidestep Right)
            const float coneCos675 = 0.3827f; // cos(67.5 deg): cleanly captures pure + 45-deg diagonals without boundary flips
            float localFwd = Vector3.Dot(stepDir, dodgeFwd);
            float localRight = Vector3.Dot(stepDir, dodgeRight);

            NikoDodgeStepDirKind stepKind;
            bool useMirror;
            float faceBiasDeg = 0f;
            float pelvisYawRad = 0f;

            if (localFwd <= -coneCos675 && library.dodgeStepBack != null)
            {
                stepKind = NikoDodgeStepDirKind.Back;
                // Keep the original back-step clip and rotate the pelvis so -Hips.forward aligns directly with the diagonal step vector.
                useMirror = false;
                faceBiasDeg = 0f;
                pelvisYawRad = Mathf.Clamp(Mathf.Atan2(-localRight, -localFwd), -65f * Mathf.Deg2Rad, 65f * Mathf.Deg2Rad);
            }
            else if (localFwd >= coneCos675 && library.dodgeStepFwd != null)
            {
                stepKind = NikoDodgeStepDirKind.Forward;
                useMirror = localRight > 0.15f && library.dodgeStepFwdMirror != null;
                faceBiasDeg = Mathf.Clamp(localRight * 22f, -18f, 18f);
            }
            else if (localRight > 0f)
            {
                stepKind = NikoDodgeStepDirKind.Right;
                useMirror = library.dodgeStepMirror != null;
                faceBiasDeg = Mathf.Clamp(-localFwd * 16f, -14f, 14f);
            }
            else
            {
                stepKind = NikoDodgeStepDirKind.Left;
                useMirror = false;
                faceBiasDeg = Mathf.Clamp(localFwd * 16f, -14f, 14f);
            }

            // Always keep Niko facing toward the locked boss (with subtle diagonal bias — NEVER rotating 90 deg sideways!)
            float baseTargetYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            float stepFaceYaw = NikoLocoState.WrapYawRad(baseTargetYaw + faceBiasDeg * Mathf.Deg2Rad);
            Vector3 alignedFwd = new Vector3(Mathf.Sin(stepFaceYaw), 0f, Mathf.Cos(stepFaceYaw)).normalized;

            state.YawRad = stepFaceYaw;
            root.rotation = Quaternion.Euler(0f, stepFaceYaw * Mathf.Rad2Deg, 0f);

            state.DodgeMode = NikoDodgeMode.DirectionalStep;
            state.DodgeStepKind = stepKind;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeStepDir = stepDir;
            state.DodgeStepAlignedFwd = alignedFwd;
            state.DodgeStepFaceYawRad = stepFaceYaw;
            state.DodgeStepPelvisYawRad = pelvisYawRad;

            NikoClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.3000f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeStepAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            state.DodgeLastHitIndex = threat.AttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;
            state.DodgeStepCooldownT = 0f;

            threatSource.NotifyAttackDodged(threat.AttackId);

            footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, -stepDir, 1.20f);
            rig?.CloakPhysics?.AddCloakGust(1.00f);
            cameraImpulse?.AddVerticalImpact(0.065f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-step-in", cfg.dodgeStepBlendIn);

            DevLog.Action("Dodge", "PerfectStep",
                $"kind={stepKind} clip={chosenClip} attackId={threat.AttackId} dir=({stepDir.x:F2},{stepDir.z:F2}) mirror={useMirror} pelvisYaw={pelvisYawRad * Mathf.Rad2Deg:F0}deg dur={state.DodgeDur:F3}s");
        }

        private void StartCenterBlock(
            NikoRigController rig,
            Transform root,
            Vector3 dodgeFwd,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);

            state.DodgeMode = NikoDodgeMode.CenterBlock;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = false;
            state.DodgeBlockActive = true;
            state.DodgeStepPelvisYawRad = 0f;

            NikoClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 0.5833f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.blockAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeFlashTimer = 0f;
            state.PerfectDodgeFollowUpT = 0f;

            footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, -dodgeFwd, 0.55f);
            rig?.CloakPhysics?.AddCloakGust(0.35f);
            cameraImpulse?.AddVerticalImpact(0.025f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("block-in", cfg.blockBlendIn);

            DevLog.Action("Dodge", "CenterBlock", $"dur={state.DodgeDur:F3}s activeNorm={cfg.blockActiveNorm:F2}");
        }

        private void StartPerfectDodge(
            NikoRigController rig,
            Transform root,
            Vector3 liveInput,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            DodgeThreatInfo threat,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);

            bool useMirror = threat.PreferMirrorDodge;
            if (liveInput.sqrMagnitude > 0.16f)
            {
                float lat = Vector3.Dot(liveInput.normalized, dodgeRight);
                if (Mathf.Abs(lat) > 0.45f)
                {
                    useMirror = lat > 0f;
                }
            }

            bool hasDuck = library.GetClip(NikoClipId.DodgeDuck) != null;
            bool hasDuckAlt = library.GetClip(NikoClipId.DodgeDuckAlt) != null;
            bool hasLimbo = library.GetClip(NikoClipId.DodgeLimbo) != null;
            bool wasChaining = state.IsPerfectDodging;
            NikoDodgeMode prevMode = state.DodgeMode;

            // Choose among available Perfect Dodge styles (Lean-Front, Lean-Front One-Hand-Down, Lean-Back).
            // When chaining Hit 1 -> Hit 2, always pick a different style than Hit 1!
            NikoDodgeMode chosenMode = NikoDodgeMode.PerfectDuck;
            NikoDodgeMode[] pool = new NikoDodgeMode[3];
            int poolCount = 0;
            if (hasDuck) pool[poolCount++] = NikoDodgeMode.PerfectDuck;
            if (hasDuckAlt) pool[poolCount++] = NikoDodgeMode.PerfectDuckAlt;
            if (hasLimbo) pool[poolCount++] = NikoDodgeMode.PerfectLimbo;

            if (poolCount == 1)
            {
                chosenMode = pool[0];
            }
            else if (poolCount > 1)
            {
                if (wasChaining)
                {
                    NikoDodgeMode[] altPool = new NikoDodgeMode[3];
                    int altCount = 0;
                    for (int i = 0; i < poolCount; i++)
                    {
                        if (pool[i] != prevMode) altPool[altCount++] = pool[i];
                    }
                    chosenMode = altCount > 0 ? altPool[Random.Range(0, altCount)] : pool[0];
                }
                else
                {
                    chosenMode = pool[Random.Range(0, poolCount)];
                }
            }

            state.DodgeMode = chosenMode;
            state.DodgeUseLimbo = chosenMode == NikoDodgeMode.PerfectLimbo;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeStepPelvisYawRad = 0f;

            NikoClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.3000f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            state.DodgeLastHitIndex = threat.AttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            threatSource.NotifyAttackDodged(threat.AttackId);

            Vector3 dustDir = useMirror ? -dodgeRight : dodgeRight;
            footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, dustDir, 1.15f);
            rig?.CloakPhysics?.AddCloakGust(0.95f);
            cameraImpulse?.AddVerticalImpact(0.065f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", cfg.dodgeBlendIn);

            DevLog.Action("Dodge", "PerfectDodge",
                $"style={chosenMode} clip={chosenClip} attackId={threat.AttackId} mirror={useMirror} win={threat.WindowProgress01:F2} dur={state.DodgeDur:F3}s");
        }

        private void StartPerfectSkid(
            NikoRigController rig,
            Transform root,
            Vector3 skidDir,
            Vector3 dodgeFwd,
            Vector3 dodgeRight,
            DodgeThreatInfo threat,
            IDodgeableThreat threatSource,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust)
        {
            float faceYaw = Mathf.Atan2(dodgeFwd.x, dodgeFwd.z);
            state.YawRad = faceYaw;
            root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);

            float localFwd = Vector3.Dot(skidDir, dodgeFwd);
            float localRight = Vector3.Dot(skidDir, dodgeRight);

            // Unmirrored DodgeSkid drops Right hand onto the floor with Left wing high -> ideal for Rightward skids.
            // Mirrored DodgeSkidMirror drops Left hand onto the floor with Right wing high -> ideal for Leftward skids.
            bool useMirror = Mathf.Abs(localRight) > 0.15f
                ? (localRight < 0f && library.dodgeSkidMirror != null)
                : (threat.PreferMirrorDodge && library.dodgeSkidMirror != null);

            // Backward Perfect Skid rotates the pelvis sideways (~82 deg on pure Back, ~45 deg on back-diagonals)
            // so the wide-spread legs & feet align vertically along the backward skid axis against the camera,
            // then eases smoothly back to 0 deg into the animation's front-facing end pose.
            float pelvisYawRad;
            if (localFwd <= -0.35f)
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

            state.DodgeMode = NikoDodgeMode.PerfectSkid;
            state.DodgeUseLimbo = false;
            state.DodgeMirror = useMirror;
            state.DodgeBlockActive = false;
            state.DodgeStepDir = skidDir;
            state.DodgeStepAlignedFwd = dodgeFwd;
            state.DodgeStepFaceYawRad = faceYaw;
            state.DodgeStepPelvisYawRad = pelvisYawRad;
            skidMidDustFired = false;

            NikoClipId chosenClip = ActiveClipId();
            float clipDur = library.GetDuration(chosenClip, 1.3000f);
            state.Dodging = true;
            state.DodgeDur = clipDur / Mathf.Max(0.5f, cfg.dodgeAnimScale);
            state.DodgeTimer = 0f;
            state.DodgeWeight = 1f;
            state.DodgeInvulnerable = true;
            state.DodgeLastHitIndex = threat.AttackId;
            state.DodgeFlashTimer = 0.65f;
            state.OpenPerfectDodgeFollowUp(cfg.perfectDodgeFollowUpWindow);
            state.RollCooldownT = 0f;

            threatSource.NotifyAttackDodged(threat.AttackId);

            footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, -skidDir, 1.35f);
            rig?.CloakPhysics?.AddCloakGust(1.10f);
            cameraImpulse?.AddVerticalImpact(0.075f);

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-in", cfg.dodgeBlendIn);

            DevLog.Action("Dodge", "PerfectSkid",
                $"clip={chosenClip} attackId={threat.AttackId} dir=({skidDir.x:F2},{skidDir.z:F2}) mirror={useMirror} pelvisYaw={pelvisYawRad * Mathf.Rad2Deg:F0}deg win={threat.WindowProgress01:F2} dur={state.DodgeDur:F3}s");
        }

        public Vector3 StepHorizontalDelta(
            NikoRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            out bool stillDodging,
            NikoFootDustVfx footDust = null)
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
            if (state.DodgeMode == NikoDodgeMode.DirectionalStep)
            {
                state.DodgeBlockActive = false;
                float invulnCapNorm = dur > 1e-4f ? Mathf.Min(cfg.dodgeInvulnNorm, 0.50f / dur) : cfg.dodgeInvulnNorm;
                state.DodgeInvulnerable = norm <= invulnCapNorm;

                Vector2[] stepRoot = state.DodgeStepKind switch
                {
                    NikoDodgeStepDirKind.Back when library != null && library.dodgeStepBackRoot != null && library.dodgeStepBackRoot.Length > 1
                        => library.dodgeStepBackRoot,
                    NikoDodgeStepDirKind.Forward when library != null && library.dodgeStepFwdRoot != null && library.dodgeStepFwdRoot.Length > 1
                        => library.dodgeStepFwdRoot,
                    _ => library != null ? library.dodgeStepRoot : null,
                };
                if (stepRoot != null && stepRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(stepRoot, prevNorm);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(stepRoot, norm);
                    float dStep;
                    if (state.DodgeStepKind == NikoDodgeStepDirKind.Back)
                    {
                        // dodge-step-back.json stores negative glTF X; negate so travel advances along DodgeStepDir (away from boss).
                        dStep = -(rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeStepDistScale;
                    }
                    else if (state.DodgeStepKind == NikoDodgeStepDirKind.Forward)
                    {
                        // dodge-step-fwd.json stores positive glTF X; advances along DodgeStepDir (toward boss).
                        dStep = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeStepDistScale;
                    }
                    else
                    {
                        // dodge-step.json stores negative glTF right (y < 0); negate so travel advances along DodgeStepDir.
                        dStep = -(rCur.y - rPrev.y) * library.modelToWorldScale * cfg.dodgeStepDistScale;
                    }
                    delta = state.DodgeStepDir * dStep;
                    delta.y = 0f;
                }

                // Hold target-facing step yaw through launch & landing catch (0..0.72), then smoothly square up to live target (0.72..1.0)
                if (root != null)
                {
                    float faceYaw = state.DodgeStepFaceYawRad;
                    if (norm > 0.72f)
                    {
                        Vector3 toTarget = state.LockTargetActive
                            ? state.LockTargetPos - root.position
                            : state.DodgeForward;
                        toTarget.y = 0f;
                        if (toTarget.sqrMagnitude > 1e-4f)
                        {
                            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z);
                            float settleT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1.0f, norm));
                            float yawDiff = NikoLocoState.WrapYawRad(targetYaw - state.DodgeStepFaceYawRad);
                            faceYaw = NikoLocoState.WrapYawRad(state.DodgeStepFaceYawRad + yawDiff * settleT);
                        }
                    }
                    state.YawRad = faceYaw;
                    root.rotation = Quaternion.Euler(0f, faceYaw * Mathf.Rad2Deg, 0f);
                }
            }
            else if (state.DodgeMode == NikoDodgeMode.PerfectSkid)
            {
                state.DodgeBlockActive = false;
                float invulnCapNorm = dur > 1e-4f ? Mathf.Min(cfg.dodgeInvulnNorm, 0.50f / dur) : cfg.dodgeInvulnNorm;
                state.DodgeInvulnerable = norm <= invulnCapNorm;

                Vector2[] skidRoot = library != null ? library.dodgeSkidRoot : null;
                if (skidRoot != null && skidRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(skidRoot, prevNorm);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(skidRoot, norm);
                    float dSkid = (rCur.x - rPrev.x) * library.modelToWorldScale * cfg.dodgeSkidDistScale;
                    delta = state.DodgeStepDir * dSkid;
                    delta.y = 0f;
                }

                if (!skidMidDustFired && norm >= 0.14f && root != null)
                {
                    skidMidDustFired = true;
                    footDust?.SpawnBurst(root.position, NikoDustBurstKind.Land, -state.DodgeStepDir, 0.95f);
                }

                // Keep Niko smoothly facing the locked target while carving around it in the low skid pose
                if (root != null && state.LockTargetActive)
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
            else if (state.DodgeMode == NikoDodgeMode.CenterBlock)
            {
                state.DodgeInvulnerable = false;
                state.DodgeBlockActive = norm <= cfg.blockActiveNorm;

                Vector2[] blockRoot = library != null ? library.blockCenterRoot : null;
                if (blockRoot != null && blockRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(blockRoot, prevNorm);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(blockRoot, norm);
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
                        float diff = NikoLocoState.WrapYawRad(targetYaw - state.YawRad);
                        state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + diff * (1f - Mathf.Exp(-14f * dt)));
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
                    NikoDodgeMode.PerfectLimbo when library != null && library.dodgeLimboRoot != null && library.dodgeLimboRoot.Length > 1
                        => library.dodgeLimboRoot,
                    NikoDodgeMode.PerfectDuckAlt when library != null && library.dodgeDuckAltRoot != null && library.dodgeDuckAltRoot.Length > 1
                        => library.dodgeDuckAltRoot,
                    _ => library != null ? library.dodgeDuckRoot : null,
                };
                if (activeRoot != null && activeRoot.Length > 1)
                {
                    Vector2 rPrev = NikoAnimationLibrary.SampleRoot2D(activeRoot, prevNorm);
                    Vector2 rCur = NikoAnimationLibrary.SampleRoot2D(activeRoot, norm);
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
            bool cancelToMove = hasMove && norm >= ActiveMoveCancelNorm();
            if (norm >= 1f || cancelToMove)
            {
                Finish(rig, root, hasMove);
                stillDodging = false;
                return delta;
            }

            stillDodging = true;
            return delta;
        }

        public void ApplyAnimation(NikoAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;
            NikoClipId clipId = ActiveClipId();
            float clipDur = animDriver.GetClipDuration(clipId, 0.6833f);
            float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
            animDriver.SetClip(clipId, weight, norm * clipDur, loop: false);
        }

        public void Cancel()
        {
            state.Dodging = false;
            state.DodgeMode = NikoDodgeMode.None;
            state.DodgeBlockActive = false;
            state.DodgeTimer = 0f;
            state.DodgeWeight = 0f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeStepPelvisYawRad = 0f;
        }

        /// <summary>
        /// Cleanly interrupts dodge/block/step recovery when another player action (attack, jump, roll, stunt)
        /// overwrites the remaining recovery frames, preserving pose continuity via PoseInertia.
        /// </summary>
        public void CancelForAction(NikoRigController rig)
        {
            if (!state.Dodging) return;
            NikoDodgeMode cancelledMode = state.DodgeMode;
            float norm = state.DodgeDur > 1e-4f ? Mathf.Clamp01(state.DodgeTimer / state.DodgeDur) : 1f;
            Cancel();
            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-cancel", 0.08f);
            DevLog.Action("Dodge", "CancelRecovery", $"mode={cancelledMode} norm={norm:F2}");
        }

        private void Finish(NikoRigController rig, Transform root, bool toMove)
        {
            NikoDodgeMode endedMode = state.DodgeMode;
            float blendOut = ActiveBlendOut();

            state.Dodging = false;
            state.DodgeMode = NikoDodgeMode.None;
            state.DodgeBlockActive = false;
            state.DodgeTimer = state.DodgeDur;
            state.DodgeWeight = 0f;
            state.DodgeInvulnerable = false;
            state.DodgeLastHitIndex = 0;
            state.DodgeStepPelvisYawRad = 0f;
            state.SpeedMeter = toMove ? cfg.lockJogSpeed * 0.65f : 0f;

            poseInertia.CaptureLive(rig);
            poseInertia.Play("dodge-out", blendOut);

            DevLog.Action("Dodge", "End", $"mode={endedMode} toMove={toMove}");
        }
    }
}
