using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Forward roll controller restricted to run/sprint with committed forward momentum,
    /// zero delayed input buffering, and clean gait or sprint-stop handoff (loco/move-roll.js).
    /// </summary>
    public sealed class MoveRollController
    {
        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;
        private readonly MoveStopController stopLoco;
        private readonly MoveTurn180Controller turnLoco;
        private readonly MoveLandingController landingLoco;

        public MoveRollController(
            NikoLocoState locoState,
            NikoLocoConfig config,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            NikoStrideClock clock,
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

        public string RejectReason(bool hasLockTarget)
        {
            if (library.GetClip(NikoClipId.Roll) == null) return "no-clip";
            if (state.Rolling) return "busy-roll";
            if (state.Attacking) return "busy-attack";
            if (state.Jumping || state.Falling || state.Airborne) return "busy-air";
            if (state.Turning180 && !turnLoco.CanCancel()) return "busy-180";
            if (landingLoco.IsActive && !landingLoco.CanCancel()) return "busy-hardland";
            if (hasLockTarget) return "lock";
            if (state.Stopping && !(state.StopHoldSprint || state.StopTimer >= 0.08f)) return "busy-stop";

            bool isRunningOrSprinting = (state.GaitLevel >= 0.5f || state.GaitEvolved) &&
                                        state.SpeedMeter >= cfg.RunGaitEnter;
            if (!isRunningOrSprinting) return "not-running";
            return null;
        }

        public bool Request(NikoRigController rig, Transform root, Vector3 liveInput, bool hasLockTarget)
        {
            string reason = RejectReason(hasLockTarget);
            if (reason != null)
            {
                DevLog.Event("Roll", "Reject", $"reason={reason} speed={state.SpeedMeter:F2}");
                return false;
            }

            if (state.Stopping) stopLoco.CancelToMove(rig);
            if (state.Turning180) turnLoco.CancelToAction(root);
            if (landingLoco.IsActive) landingLoco.CancelToMove(rig, liveInput);

            float clipDur = library.GetDuration(NikoClipId.Roll, 1.1667f);
            state.Rolling = true;
            state.RollDur = clipDur / Mathf.Max(0.25f, cfg.rollAnimScale);
            state.RollTimer = 0f;
            state.RollWeight = 1f;

            float launchSpeed = state.SpeedMeter;
            if (liveInput.sqrMagnitude > 0.0001f)
            {
                float intentYaw = Mathf.Atan2(liveInput.x, liveInput.z);
                float err = NikoLocoState.WrapYawRad(intentYaw - state.YawRad);
                state.YawRad = NikoLocoState.WrapYawRad(state.YawRad + Mathf.Clamp(err, -0.35f, 0.35f));
            }

            state.RollDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad)).normalized;
            if (state.RollDir.sqrMagnitude < 0.001f) state.RollDir = state.MoveDir.normalized;

            state.RollEntrySpeed = launchSpeed;
            state.RollFromGait = (state.GaitEvolved || state.GaitLevel >= 1.5f)
                ? 2
                : ((state.GaitLevel >= 0.5f || state.ShiftHeld) ? 1 : 0);
            state.RollDist = Mathf.Max(1.2f, launchSpeed * state.RollDur * 0.95f * cfg.rollDistScale);
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;

            if (root != null) root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            poseInertia.CaptureLive(rig);
            poseInertia.Play("roll-in", cfg.rollBlendIn);

            DevLog.Action("Roll", "Start", $"gait={state.RollFromGait} speed={launchSpeed:F2} dist={state.RollDist:F2}");
            return true;
        }

        public Vector3 StepHorizontalDelta(
            NikoRigController rig,
            Transform root,
            float dt,
            Vector3 liveInput,
            bool hasLockTarget,
            out bool stillRolling)
        {
            stillRolling = false;
            if (!state.Rolling) return Vector3.zero;

            float dur = Mathf.Max(1e-4f, state.RollDur);
            float prev = Mathf.Clamp01(state.RollTimer / dur);
            state.RollTimer += dt;
            float norm = Mathf.Clamp01(state.RollTimer / dur);

            float along = (norm - prev) * state.RollDist;
            Vector3 delta = state.RollDir * along;

            float span = (norm - prev) * dur;
            if (span > 1e-5f) state.SpeedMeter = Mathf.Abs(along) / span;
            state.MoveDir = state.RollDir;
            state.Sprint = Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);
            state.Walk = 1f;
            state.Pace = 1f;
            state.RollWeight = 1f;

            if (norm < 1f)
            {
                stillRolling = true;
                return delta;
            }

            FinishRoll(rig, root, liveInput, hasLockTarget);
            return delta;
        }

        private void FinishRoll(NikoRigController rig, Transform root, Vector3 liveInput, bool hasLockTarget)
        {
            bool hasMove = liveInput.sqrMagnitude > 0.0001f;
            state.Rolling = false;
            state.RollTimer = state.RollDur;
            state.RollWeight = 0f;
            state.RollDist = 0f;

            if (hasMove)
            {
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, state.RollEntrySpeed * 0.92f);
            }

            if (state.RollFromGait >= 2 && (state.ShiftHeld || hasMove))
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.22f;
                state.GaitLevel = 2f;
                state.GaitTier = NikoGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg.sprintEvolveTime;
            }
            else if (state.RollFromGait >= 1 && state.ShiftHeld)
            {
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = NikoGaitTier.Run;
                state.GaitSprint = false;
                state.GaitMix = 0.5f;
            }
            else if (!state.ShiftHeld)
            {
                state.GaitLevel = 0f;
                state.GaitTier = NikoGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
            }

            state.WasSprinting = state.GaitEvolved && hasMove && state.ShiftHeld;

            bool endStop = !hasMove && !hasLockTarget;
            if (endStop)
            {
                stopLoco.Start(rig, root, fromJump: true, sourceClipEnd: NikoClipId.Roll);
            }
            else if (poseInertia.CaptureClipEnd(library, NikoClipId.Roll))
            {
                if (state.GaitEvolved)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Sprint, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Sprint, p);
                }
                else if (state.GaitLevel >= 0.5f || state.ShiftHeld)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Run, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Run, p);
                }
                else if (hasMove)
                {
                    float p = poseInertia.MatchClipPhase(library, NikoClipId.Jog, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Jog, p);
                }
                poseInertia.Play("roll-out", cfg.rollBlendOut);
            }

            DevLog.Action("Roll", "End", $"tier={state.GaitTier} stop={endStop} speed={state.SpeedMeter:F2}");
        }
    }
}
