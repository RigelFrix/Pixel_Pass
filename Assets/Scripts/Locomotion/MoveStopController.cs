using EtherealStar.Character;
using UnityEngine;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Root-motion sprint stop controller with live lead-foot mirror selection, entry-speed carry
    /// eased to zero before the plant frame, and smooth cancel-to-move (loco/move-stop.js).
    /// </summary>
    public sealed class MoveStopController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;

        public MoveStopController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
        }

        public string LiveLeadFoot(CharacterRigController rig, Transform root)
        {
            if (rig == null || root == null) return library.stopAuthoredLead;
            if (!rig.TryGetBone("LeftFoot", out Transform lf) || !rig.TryGetBone("RightFoot", out Transform rf))
            {
                return library.stopAuthoredLead;
            }

            Vector3 fwd = state.MoveDir.sqrMagnitude > 1e-6f
                ? state.MoveDir.normalized
                : new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad));
            Vector3 origin = root.position;
            float lAlong = (lf.position.x - origin.x) * fwd.x + (lf.position.z - origin.z) * fwd.z;
            float rAlong = (rf.position.x - origin.x) * fwd.x + (rf.position.z - origin.z) * fwd.z;
            return lAlong >= rAlong ? "L" : "R";
        }

        public CharacterClipId ActiveClipId => state.StopMirror ? CharacterClipId.StopMirror : CharacterClipId.Stop;

        private Vector2[] ActiveRootTrack =>
            state.StopMirror && library.stopRootMirror != null && library.stopRootMirror.Length > 0
                ? library.stopRootMirror
                : library.stopRoot;

        public float AuthoredSpeed(int frameA, int frameB)
        {
            Vector2[] track = ActiveRootTrack;
            if (track == null || track.Length < 2) return 0f;
            int last = track.Length - 1;
            int a = Mathf.Clamp(frameA, 0, last);
            int b = Mathf.Clamp(frameB, 0, last);
            float span = ((b - a) / (float)last) * Mathf.Max(0.05f, state.StopDur);
            float dist = Vector2.Distance(track[a], track[b]);
            return span > 1e-5f ? (dist * state.StopScale) / span : 0f;
        }

        private float CarryDist(float norm)
        {
            float carryUntil = library.stopPlantFrame / (float)Mathf.Max(1, library.stopLastFrame);
            float span = Mathf.Max(1e-4f, carryUntil);
            float u = 1f - Mathf.Clamp01(norm / span);
            return state.StopCarry * Mathf.Max(0.05f, state.StopDur) * (span / 3f) * (1f - u * u * u);
        }

        public void Start(CharacterRigController rig, Transform root, bool fromJump = false, CharacterClipId? sourceClipEnd = null)
        {
            state.StopMirror = LiveLeadFoot(rig, root) != library.stopAuthoredLead;
            float clipDur = library.GetDuration(ActiveClipId, 0.65f);
            state.Stopping = true;
            state.StopDur = clipDur / Mathf.Max(0.25f, cfg.stopAnimScale);
            bool rapidTapReentry = !fromJump && state.MoveSinceStopCancel < 0.26f;
            state.StopHoldSprint = rapidTapReentry && (state.SprintIntentActive || state.GaitSprint);
            state.StopTimer = 0f;
            state.StopSpeed = state.SpeedMeter;
            state.StopDir = new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad));
            if (state.StopDir.sqrMagnitude < 0.001f) state.StopDir = state.MoveDir.normalized;
            state.StopScale = library.modelToWorldScale;

            float authoredIn = AuthoredSpeed(0, 1);
            state.StopCarry = Mathf.Clamp(state.StopSpeed - authoredIn, -4f, 10f);
            state.StopWeight = 1f;

            if (!state.StopHoldSprint)
            {
                if (!sourceClipEnd.HasValue || !poseInertia.CaptureClipEnd(library, sourceClipEnd.Value))
                {
                    poseInertia.CaptureLive(rig);
                }
                poseInertia.Play("stop-in", cfg.stopBlendIn);
            }

            DevLog.Action("Stop", "Start", $"mirror={state.StopMirror} speed={state.StopSpeed:F2}");
        }

        public void CancelToMove(CharacterRigController rig)
        {
            if (!state.Stopping) return;

            bool stopCommitted = !state.StopHoldSprint && state.StopTimer >= 0.14f;
            state.StopHoldSprint = false;
            state.MoveSinceStopCancel = 0f;
            bool wantSprintNow = state.SprintIntentActive || state.SprintHold;
            state.Walk = 1f;
            state.Pace = 1f;

            if (wantSprintNow)
            {
                if (!stopCommitted)
                {
                    state.GaitEvolved = state.GaitEvolved || state.GaitLevel >= 1.5f;
                    state.GaitLevel = Mathf.Max(state.GaitLevel, state.GaitEvolved ? 2f : 1f);
                    state.GaitSprint = state.GaitEvolved;
                    state.GaitMix = state.GaitEvolved ? 1f : 0.5f;
                    state.GaitTier = state.GaitEvolved ? LocomotionGaitTier.Sprint : LocomotionGaitTier.Run;
                }
                else if (state.SpeedMeter <= cfg.Turn180GaitExitSpeed)
                {
                    state.GaitSprint = false;
                    state.GaitMix = 0f;
                    state.GaitLevel = 0f;
                    state.GaitTier = LocomotionGaitTier.Jog;
                    state.DodgeDriveSprintActive = false;
                    state.GaitEvolved = false;
                    state.EvolvedGraceT = 0f;
                    state.RunEvolveT = 0f;
                }
            }

            if (stopCommitted)
            {
                poseInertia.CaptureLive(rig);
                if (wantSprintNow && state.GaitEvolved)
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Sprint, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Sprint, p);
                }
                else if (wantSprintNow)
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Run, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Run, p);
                }
                else
                {
                    float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, poseInertia.SnapshotQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Jog, p);
                }
                poseInertia.Play("stop-out", 0.12f);
            }
            else if (poseInertia.Active && (poseInertia.Kind == "stop-in" || poseInertia.Kind == "stop-out"))
            {
                poseInertia.Cancel();
            }

            state.Stopping = false;
            state.StopTimer = 0f;
            state.StopWeight = 0f;
            state.StopCarry = 0f;
            state.StopMirror = false;
        }

        public Vector3 StepHorizontalDelta(CharacterRigController rig, float dt, out bool finished)
        {
            finished = false;
            if (!state.Stopping) return Vector3.zero;

            float dur = Mathf.Max(1e-4f, state.StopDur);
            float prev = Mathf.Clamp01(state.StopTimer / dur);
            state.StopTimer += dt;
            if (state.StopHoldSprint && state.StopTimer >= 0.14f)
            {
                state.StopHoldSprint = false;
                poseInertia.CaptureLive(rig);
                poseInertia.Play("stop-in", 0.12f);
            }

            float norm = Mathf.Clamp01(state.StopTimer / dur);
            Vector2 rootA = CharacterAnimationLibrary.SampleRoot2D(ActiveRootTrack, prev);
            Vector2 rootB = CharacterAnimationLibrary.SampleRoot2D(ActiveRootTrack, norm);
            float df = (rootB.x - rootA.x) * state.StopScale;
            float dl = (rootB.y - rootA.y) * state.StopScale;
            float carry = CarryDist(norm) - CarryDist(prev);

            Vector3 fwd = state.StopDir;
            // Unity LH left = (-fz, 0, +fx)
            Vector3 left = new Vector3(-fwd.z, 0f, fwd.x);
            Vector3 delta = fwd * (df + carry) + left * dl;

            float moved = new Vector2(delta.x, delta.z).magnitude;
            state.SpeedMeter = dt > 1e-5f ? moved / dt : 0f;
            state.Sprint = Mathf.Clamp01((state.SpeedMeter - cfg.jogSpeed) / Mathf.Max(0.001f, cfg.sprintSpeed - cfg.jogSpeed));
            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / cfg.jogSpeed);

            if (norm >= 1f)
            {
                CharacterClipId endedClip = ActiveClipId;
                finished = true;
                state.Stopping = false;
                state.StopTimer = state.StopDur;
                state.StopWeight = 0f;
                state.SpeedMeter = 0f;
                state.Sprint = 0f;
                state.SprintMul = 1f;
                state.StopCarry = 0f;
                state.GaitMix = 0f;
                state.GaitSprint = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.RunEvolveT = 0f;
                state.StopMirror = false;

                if (poseInertia.CaptureClipEnd(library, endedClip))
                {
                    poseInertia.Play("stop-out", cfg.stopBlendOut);
                }
                DevLog.Action("Stop", "End", "handoff=idle");
            }

            return delta;
        }
    }
}
