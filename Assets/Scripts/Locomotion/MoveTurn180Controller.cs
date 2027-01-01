using EtherealStar.Character;
using UnityEngine;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Single-clock authored 180-degree stagger turn controller (loco/move-turn180.js).
    /// Drives pose, root travel deltas, entry-speed carry, W<->S release-gap joins,
    /// apex direction flip, and exact +-180 deg handoff onto a phase-matched sprint loop.
    /// </summary>
    public sealed class MoveTurn180Controller
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly MoveDirectionClassifier direction;

        public MoveTurn180Controller(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock,
            MoveDirectionClassifier dirClassifier)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
            direction = dirClassifier;
        }

        public float SampleYaw(float norm) => CharacterAnimationLibrary.SampleCurve(library.turn180YawCurve, norm, norm);

        public Vector2 SampleRoot(float norm) => CharacterAnimationLibrary.SampleRoot2D(library.turn180Root, norm);

        public float AuthoredSpeed(int frameA, int frameB)
        {
            Vector2[] track = library.turn180Root;
            if (track == null || track.Length < 2) return 0f;
            int last = track.Length - 1;
            int a = Mathf.Clamp(frameA, 0, last);
            int b = Mathf.Clamp(frameB, 0, last);
            float span = ((b - a) / (float)last) * Mathf.Max(0.05f, state.Turn180Dur);
            float dist = Vector2.Distance(track[a], track[b]);
            return span > 1e-5f ? (dist * state.Turn180Scale) / span : 0f;
        }

        private float CarryDist(float norm)
        {
            float from = state.Turn180CarryFrom;
            float span = Mathf.Max(1e-4f, state.Turn180CarryUntil - from);
            float u = 1f - Mathf.Clamp01((norm - from) / span);
            float pow = state.Turn180CarryPow + 1f;
            return state.Turn180Carry * Mathf.Max(0.05f, state.Turn180Dur) * (span / pow) * (1f - Mathf.Pow(u, pow));
        }

        public bool ReleasedFromSprint()
        {
            return direction.CommitTimer > 0f && state.Stopping && state.StopSpeed >= cfg.turn180SpeedMin;
        }

        public bool FastLocomotionActive()
        {
            if (state.Turn180RecoveryT > 0f && state.SprintIntentActive) return true;
            return state.Walk > 0.45f &&
                   (state.GaitEvolved || state.GaitLevel >= 0.45f || (state.SprintIntentActive && state.SpeedMeter >= cfg.turn180SpeedMin));
        }

        public bool CanCancel()
        {
            if (!state.Turning180) return true;
            float norm = state.Turn180Dur > 1e-4f ? state.Turn180Timer / state.Turn180Dur : 1f;
            return norm >= cfg.turn180CancelNorm;
        }

        public string BlockedReason(in DirectionEvalResult intent, bool hasLockTarget)
        {
            if (state.Turning180 || state.IsInSpecialMove) return "busy";
            if (hasLockTarget) return "blocked";
            if (state.Stopping && !intent.CommitLive) return "blocked";
            if (!state.WasMoving && !intent.CommitLive) return "not-moving";

            if (intent.Kind != MoveDirectionKind.Direct180)
            {
                return intent.ArcActive ? "gradual-arc" : "not-reverse";
            }

            if (intent.TravelDot >= cfg.turn180ReverseDot) return "not-reverse";

            bool recoveryReady = state.Turn180RecoveryT > 0f && state.SprintIntentActive;
            bool commitReady = intent.CommitLive && (intent.CommitWasFast || ReleasedFromSprint());
            if (!recoveryReady && !commitReady)
            {
                if (state.SpeedMeter < cfg.turn180SpeedMin) return "slow";
                if (!FastLocomotionActive()) return "not-running";
            }

            return null;
        }

        public float AuthoredYawDeltaUnityRad()
        {
            // Three.js RH yawDeltaDeg (-180 = right turn) flips sign to Unity LH (+PI = right turn).
            float sign = library.turn180YawDeltaDeg != 0f ? -Mathf.Sign(library.turn180YawDeltaDeg) : 1f;
            return sign * Mathf.PI;
        }

        public void CancelToAction(Transform root)
        {
            if (!state.Turning180) return;

            float endYaw = CharacterLocomotionState.WrapYawRad(state.Turn180StartYawRad + state.Turn180YawDeltaRad);
            state.YawRad = endYaw;
            if (root != null) root.rotation = Quaternion.Euler(0f, endYaw * Mathf.Rad2Deg, 0f);
            state.MoveDir = new Vector3(Mathf.Sin(endYaw), 0f, Mathf.Cos(endYaw));
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Turn180Timer = state.Turn180Dur;
            state.PathOmega = 0f;
            state.ChestTwist = 0f;

            int lastFrame = Mathf.Max(1, (library.turn180Root?.Length ?? 2) - 1);
            state.SpeedMeter = Mathf.Max(state.SpeedMeter, AuthoredSpeed(lastFrame - 1, lastFrame));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);

            if (state.SprintIntentActive)
            {
                state.Turn180RecoveryT = cfg.turn180RecoveryGrace;
                if (state.Turn180FromEvolved)
                {
                    state.SprintHold = true;
                    state.Sprint = 1f;
                    state.GaitEvolved = true;
                    state.EvolvedGraceT = 0.22f;
                    state.GaitLevel = 2f;
                    state.GaitTier = LocomotionGaitTier.Sprint;
                    state.GaitSprint = true;
                    state.GaitMix = 1f;
                    state.RunEvolveT = cfg.sprintEvolveTime;
                }
            }

            direction.SyncTravel(state.MoveDir);
        }

        public void Start(CharacterRigController rig, Transform root, in DirectionEvalResult intent)
        {
            float clipDur = library.GetDuration(CharacterClipId.Turn180, 0.6667f);
            Vector3 face = intent.RefDir.sqrMagnitude > 0.001f ? intent.RefDir : direction.GetReferenceDir();

            state.Turn180StartDir = new Vector3(face.x, 0f, face.z).normalized;
            if (state.Turn180StartDir.sqrMagnitude < 0.001f)
            {
                state.Turn180StartDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad));
            }
            state.Turn180TargetDir = -state.Turn180StartDir;
            state.Turn180StartYawRad = Mathf.Atan2(state.Turn180StartDir.x, state.Turn180StartDir.z);
            state.Turn180YawDeltaRad = AuthoredYawDeltaUnityRad();
            state.YawRad = state.Turn180StartYawRad;
            if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            state.ChestTwist = 0f;
            state.PathOmega = 0f;

            float turnDur = clipDur / Mathf.Max(0.25f, cfg.turn180AnimScale);
            bool fromStopGap = ReleasedFromSprint();
            float sinceRelease = fromStopGap ? (cfg.turn180ReverseGrace - direction.CommitTimer) : 0f;
            float joinNorm = Mathf.Clamp(sinceRelease / Mathf.Max(0.05f, turnDur), 0f, cfg.turn180JoinMax);
            float entrySpeed = state.Stopping
                ? state.SpeedMeter * cfg.stopSkidFactor
                : Mathf.Max(state.SpeedMeter, intent.CommitLive ? intent.RefSpeed : 0f);

            state.Turn180FromEvolved = state.GaitEvolved || state.SprintHold || (intent.CommitLive && intent.CommitFromEvolved);
            state.Turn180RecoveryT = 0f;
            state.Turning180 = true;
            state.Turn180Timer = joinNorm * turnDur;
            state.Turn180Dur = turnDur;
            state.Turn180StartSpeed = entrySpeed;
            state.SprintHold = false;
            direction.ConsumeDirectReversal();
            direction.ClearCommit();

            state.Turn180Scale = library.modelToWorldScale;
            int lastFrame = Mathf.Max(1, (library.turn180Root?.Length ?? 2) - 1);
            int joinFrame = Mathf.Min(lastFrame - 1, Mathf.FloorToInt(joinNorm * lastFrame));
            float authored = AuthoredSpeed(joinFrame, joinFrame + 1);
            state.Turn180Carry = Mathf.Clamp(entrySpeed - authored, -authored, 4f);
            state.Turn180CarryFrom = joinNorm;
            state.Turn180CarryUntil = joinNorm > 0f ? cfg.turn180JoinCarryUntil : cfg.turn180CarryUntil;
            state.Turn180CarryPow = joinNorm > 0f ? 1f : 2f;

            if (state.Stopping)
            {
                state.Stopping = false;
                state.StopHoldSprint = false;
                state.StopTimer = 0f;
                state.StopWeight = 0f;
                state.StopMirror = false;
            }

            state.Turn180Weight = 1f;
            state.Turn180SprintPhase = state.SprintAnimPhase;
            poseInertia.CaptureLive(rig);
            poseInertia.Play("in", cfg.turn180BlendIn);

            DevLog.Action("Turn180", "Start", $"entry={entrySpeed:F2} gapMs={Mathf.RoundToInt(sinceRelease * 1000f)} joinF={joinNorm * lastFrame:F1} evolved={state.Turn180FromEvolved}");
        }

        public Vector3 StepHorizontalDelta(Transform root, float dt, bool isSprint, out bool stillTurning)
        {
            float turnDur = Mathf.Max(0.05f, state.Turn180Dur);
            float prevNorm = Mathf.Clamp01(state.Turn180Timer / turnDur);
            state.Turn180Timer += dt;
            float turnNorm = Mathf.Clamp01(state.Turn180Timer / turnDur);
            state.PathOmega = 0f;

            Vector2 from = SampleRoot(prevNorm);
            Vector2 to = SampleRoot(turnNorm);
            Vector3 dir = state.Turn180StartDir;
            Vector3 left = new Vector3(-dir.z, 0f, dir.x);
            float forward = (to.x - from.x) * state.Turn180Scale + CarryDist(turnNorm) - CarryDist(prevNorm);
            float leftDelta = (to.y - from.y) * state.Turn180Scale;
            Vector3 delta = dir * forward + left * leftDelta;

            float span = (turnNorm - prevNorm) * turnDur;
            if (span > 1e-5f) state.SpeedMeter = Mathf.Sqrt(forward * forward + leftDelta * leftDelta) / span;

            float apexNorm = library.turn180ApexFrame / (float)Mathf.Max(1, library.turn180LastFrame);
            state.MoveDir = turnNorm < apexNorm ? dir : state.Turn180TargetDir;

            float yaw = CharacterLocomotionState.WrapYawRad(state.Turn180StartYawRad + state.Turn180YawDeltaRad * SampleYaw(turnNorm));
            state.YawRad = yaw;
            if (root != null) root.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);

            state.Sprint = Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);
            state.WasSprinting = state.Turn180FromEvolved && state.SpeedMeter >= cfg.stopThreshold;
            state.Pace = CharacterLocomotionState.Damp(state.Pace, 1f, 12f, dt);

            if (state.Turn180Timer < turnDur)
            {
                stillTurning = true;
                return delta;
            }

            // Exact handoff at norm = 1.0
            float endYaw = CharacterLocomotionState.WrapYawRad(state.Turn180StartYawRad + state.Turn180YawDeltaRad);
            bool shiftActive = isSprint || state.SprintIntentActive;
            state.Turning180 = false;
            state.MoveDir = state.Turn180TargetDir;
            state.YawRad = endYaw;
            if (root != null) root.rotation = Quaternion.Euler(0f, endYaw * Mathf.Rad2Deg, 0f);
            state.PathOmega = 0f;
            state.ChestTwist = 0f;
            state.Turn180Weight = 0f;

            int lastFrame = Mathf.Max(1, (library.turn180Root?.Length ?? 2) - 1);
            state.SpeedMeter = AuthoredSpeed(lastFrame - 1, lastFrame);
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);

            if (shiftActive)
            {
                state.Turn180RecoveryT = cfg.turn180RecoveryGrace;
                if (state.Turn180FromEvolved)
                {
                    state.SprintHold = true;
                    state.Sprint = 1f;
                    state.GaitEvolved = true;
                    state.EvolvedGraceT = 0.22f;
                    state.GaitLevel = 2f;
                    state.GaitTier = LocomotionGaitTier.Sprint;
                    state.GaitSprint = true;
                    state.GaitMix = 1f;
                    state.RunEvolveT = cfg.sprintEvolveTime;
                }
                else
                {
                    state.SprintHold = false;
                    state.GaitEvolved = false;
                    state.EvolvedGraceT = 0f;
                    state.GaitLevel = 1f;
                    state.GaitTier = LocomotionGaitTier.Run;
                    state.GaitSprint = false;
                    state.GaitMix = 0.5f;
                }
            }
            else
            {
                state.SprintHold = false;
                state.Turn180RecoveryT = 0f;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
            }

            direction.SyncTravel(state.MoveDir);

            if (poseInertia.CaptureClipEnd(library, CharacterClipId.Turn180))
            {
                LocomotionGaitTier exitTier = state.GaitEvolved
                    ? LocomotionGaitTier.Sprint
                    : (shiftActive ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog);
                CharacterClipId exitClip = exitTier == LocomotionGaitTier.Sprint
                    ? CharacterClipId.Sprint
                    : (exitTier == LocomotionGaitTier.Run ? CharacterClipId.Run : CharacterClipId.Jog);
                float phase = poseInertia.MatchClipPhase(library, exitClip, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(exitTier, phase);
                state.Turn180SprintPhase = state.SprintAnimPhase;
                poseInertia.Play("out", cfg.turn180BlendOut);
            }

            DevLog.Action("Turn180", "End", $"yaw={endYaw * Mathf.Rad2Deg:F1} speed={state.SpeedMeter:F2} tier={state.GaitTier}");
            stillTurning = false;
            return delta;
        }
    }
}
