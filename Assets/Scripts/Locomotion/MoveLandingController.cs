using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// 3-tier fall impact controller (Normal cushion / Medium half-squat + mirror / Hard 3-point),
    /// ported from RigelFrix.github.io (loco/move-hard-land.js) and wired to CameraImpulseFeedback
    /// and NikoCloakPhysics.
    /// </summary>
    public sealed class MoveLandingController
    {
        private readonly NikoLocoState state;
        private readonly NikoLocoConfig cfg;
        private readonly NikoAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly NikoStrideClock strideClock;

        public MoveLandingController(
            NikoLocoState locoState,
            NikoLocoConfig config,
            NikoAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            NikoStrideClock clock)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
        }

        public bool IsActive => state.HardLanding || state.MediumLanding;

        public NikoLandingTier Classify(float netDrop, float fallDist, float impactVy)
        {
            if (netDrop >= cfg.hardLandMinNetDrop &&
                fallDist >= cfg.hardLandMinFallDist &&
                impactVy >= cfg.hardLandMinImpactVy)
            {
                return NikoLandingTier.Hard;
            }

            if (netDrop >= cfg.mediumLandMinNetDrop &&
                fallDist >= cfg.mediumLandMinFallDist &&
                impactVy >= cfg.mediumLandMinImpactVy)
            {
                return NikoLandingTier.Medium;
            }

            return NikoLandingTier.Normal;
        }

        public float CancelNorm()
        {
            if (state.MediumLanding && !state.HardLanding)
            {
                return Mathf.Clamp(library.mediumLandCancelFrame / (float)Mathf.Max(1, library.mediumLandLastFrame), 0.25f, 0.95f);
            }

            return Mathf.Clamp(library.hardLandCancelFrame / (float)Mathf.Max(1, library.hardLandLastFrame), 0.35f, 0.95f);
        }

        public bool CanCancel()
        {
            if (!IsActive) return true;
            if (state.MediumLanding && !state.HardLanding)
            {
                float norm = state.MediumLandDur > 1e-4f ? state.MediumLandTimer / state.MediumLandDur : 1f;
                return norm >= CancelNorm();
            }

            float hardNorm = state.HardLandDur > 1e-4f ? state.HardLandTimer / state.HardLandDur : 1f;
            return hardNorm >= CancelNorm();
        }

        public bool TryStartImpact(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            float entrySpeed,
            int fromGait,
            bool mirror)
        {
            NikoLandingTier tier = Classify(netDrop, fallDist, impactVy);
            state.LandingTier = tier;
            if (tier == NikoLandingTier.Hard)
            {
                return StartHard(rig, root, cameraImpulse, footDust, impactVy, netDrop, fallDist, moveDir);
            }
            if (tier == NikoLandingTier.Medium)
            {
                return StartMedium(rig, root, cameraImpulse, footDust, impactVy, netDrop, fallDist, moveDir, entrySpeed, fromGait, mirror);
            }
            return false;
        }

        private bool StartMedium(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir,
            float entrySpeed,
            int fromGait,
            bool mirror)
        {
            bool useMirror = mirror && library.mediumLandMirror != null;
            NikoClipId clipId = useMirror ? NikoClipId.MediumLandMirror : NikoClipId.MediumLand;
            if (library.GetClip(clipId) == null) return false;

            float clipDur = library.GetDuration(clipId, 0.7f);
            state.HardLanding = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;

            state.MediumLanding = true;
            state.MediumLandTimer = 0f;
            state.MediumLandDur = clipDur / Mathf.Max(0.25f, cfg.mediumLandAnimScale);
            state.MediumLandWeight = 1f;
            state.MediumLandMirror = useMirror;
            state.LandingTier = NikoLandingTier.Medium;

            ClearAirborneAndTransient(root);
            state.FallFromGait = fromGait;
            state.FallEntrySpeed = entrySpeed;

            Vector3 dir = moveDir.sqrMagnitude > 1e-5f ? moveDir : state.MoveDir;
            float slideDist = Mathf.Clamp((entrySpeed / Mathf.Max(1f, cfg.sprintSpeed)) * cfg.mediumLandSlideMax, 0f, cfg.mediumLandSlideMax);
            float slideSpan = Mathf.Max(0.08f, state.MediumLandDur * 0.35f);
            float initSlideVel = (2f * slideDist) / slideSpan;
            if (dir.sqrMagnitude > 1e-5f && slideDist > 0.01f)
            {
                Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized;
                state.MedLandSlideVel = flat * initSlideVel;
            }
            else
            {
                state.MedLandSlideVel = Vector3.zero;
            }

            ZeroLocomotionSpeeds(preserveRun: fromGait >= 1 && state.SprintIntentActive);

            float strength = Mathf.Clamp(Mathf.Max((impactVy - 8.5f) / 4.5f, (netDrop - 1.3f) / 1.8f), 0.65f, 1.25f);
            cameraImpulse?.AddVerticalImpact(cfg.mediumLandCameraPunch * strength);
            rig?.CloakPhysics?.AddCloakGust(cfg.mediumLandCloakGust * strength);
            if (footDust != null && root != null)
            {
                footDust.SpawnBurst(root.position, NikoDustBurstKind.MediumLand, dir, strength);
            }

            poseInertia.CaptureLive(rig);
            poseInertia.Play("medland-in", cfg.mediumLandBlendIn);

            DevLog.Action("Landing", "MediumStart", $"vy={impactVy:F2} netDrop={netDrop:F2} fallDist={fallDist:F2} mirror={useMirror}");
            return true;
        }

        private bool StartHard(
            NikoRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            NikoFootDustVfx footDust,
            float impactVy,
            float netDrop,
            float fallDist,
            Vector3 moveDir)
        {
            if (library.GetClip(NikoClipId.HardLand) == null) return false;

            float clipDur = library.GetDuration(NikoClipId.HardLand, 1.2333f);
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.MediumLandTimer = 0f;
            state.MedLandSlideVel = Vector3.zero;

            state.HardLanding = true;
            state.HardLandTimer = 0f;
            state.HardLandDur = clipDur / Mathf.Max(0.25f, cfg.hardLandAnimScale);
            state.HardLandWeight = 1f;
            state.LandingTier = NikoLandingTier.Hard;

            ClearAirborneAndTransient(root);
            ZeroLocomotionSpeeds(preserveRun: false);

            float strength = Mathf.Clamp(Mathf.Max((impactVy - 10.5f) / 5.5f, (netDrop - 1.8f) / 3.2f), 0.8f, 1.5f);
            cameraImpulse?.AddVerticalImpact(cfg.hardLandCameraPunch * strength);
            rig?.CloakPhysics?.AddCloakGust(cfg.hardLandCloakGust * strength);
            if (footDust != null && root != null)
            {
                Vector3 dir = moveDir.sqrMagnitude > 1e-5f ? moveDir : state.MoveDir;
                footDust.SpawnBurst(root.position, NikoDustBurstKind.HardLand, dir, strength);
            }

            poseInertia.CaptureLive(rig);
            poseInertia.Play("hardland-in", cfg.hardLandBlendIn);

            DevLog.Action("Landing", "HardStart", $"vy={impactVy:F2} netDrop={netDrop:F2} fallDist={fallDist:F2} strength={strength:F2}");
            return true;
        }

        public void CancelToMove(NikoRigController rig, Vector3 liveInput)
        {
            if (!IsActive) return;
            bool wasMedium = state.MediumLanding && !state.HardLanding;
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;

            state.HardLanding = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.MediumLandTimer = 0f;
            state.MedLandSlideVel = Vector3.zero;

            poseInertia.CaptureLive(rig);
            if (wasMedium && hasInput && state.SprintIntentActive)
            {
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = NikoGaitTier.Run;
                state.GaitMix = 0.5f;
                state.SpeedMeter = Mathf.Max(state.SpeedMeter, cfg.jogSpeed * 1.1f);
                float p = poseInertia.MatchClipPhase(library, NikoClipId.Run, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(NikoGaitTier.Run, p);
            }
            else
            {
                float p = poseInertia.MatchClipPhase(library, NikoClipId.Jog, poseInertia.SnapshotQuats);
                strideClock.SyncStridesFrom(NikoGaitTier.Jog, p);
            }

            poseInertia.Play(wasMedium ? "medland-out" : "hardland-out", 0.12f);
        }

        public Vector3 StepHorizontalDelta(NikoRigController rig, float dt, Vector3 liveInput, out bool stillActive)
        {
            stillActive = false;
            if (!IsActive) return Vector3.zero;

            bool isMedium = state.MediumLanding && !state.HardLanding;
            bool hasInput = liveInput.sqrMagnitude > 0.0001f;

            if (isMedium)
            {
                state.MediumLandTimer += dt;
                float norm = Mathf.Clamp01(state.MediumLandTimer / Mathf.Max(1e-4f, state.MediumLandDur));
                state.MediumLandWeight = 1f;
                state.Walk = 0f;
                state.Pace = 0f;

                Vector3 delta = Vector3.zero;
                if (norm < 0.35f && state.MedLandSlideVel.sqrMagnitude > 0.0004f)
                {
                    delta = state.MedLandSlideVel * dt;
                    state.MedLandSlideVel *= Mathf.Exp(-12f * dt);
                    state.SpeedMeter = dt > 1e-5f ? new Vector2(delta.x, delta.z).magnitude / dt : 0f;
                }
                else
                {
                    state.MedLandSlideVel = Vector3.zero;
                    state.SpeedMeter = 0f;
                }

                if (hasInput && norm >= CancelNorm())
                {
                    CancelToMove(rig, liveInput);
                    return delta;
                }

                if (norm < 1f)
                {
                    stillActive = true;
                    return delta;
                }

                NikoClipId ended = state.MediumLandMirror ? NikoClipId.MediumLandMirror : NikoClipId.MediumLand;
                state.MediumLanding = false;
                state.MediumLandWeight = 0f;
                state.MediumLandTimer = 0f;
                state.MedLandSlideVel = Vector3.zero;
                ZeroLocomotionSpeeds(preserveRun: false);
                if (poseInertia.CaptureClipEnd(library, ended))
                {
                    poseInertia.Play("medland-out", cfg.mediumLandBlendOut);
                }
                DevLog.Action("Landing", "MediumEnd", "");
                return delta;
            }

            state.HardLandTimer += dt;
            float hNorm = Mathf.Clamp01(state.HardLandTimer / Mathf.Max(1e-4f, state.HardLandDur));
            state.HardLandWeight = 1f;
            state.Walk = 0f;
            state.Pace = 0f;

            if (hasInput && hNorm >= CancelNorm())
            {
                CancelToMove(rig, liveInput);
                return Vector3.zero;
            }

            if (hNorm < 1f)
            {
                stillActive = true;
                return Vector3.zero;
            }

            state.HardLanding = false;
            state.HardLandWeight = 0f;
            state.HardLandTimer = 0f;
            ZeroLocomotionSpeeds(preserveRun: false);
            if (poseInertia.CaptureClipEnd(library, NikoClipId.HardLand))
            {
                poseInertia.Play("hardland-out", cfg.hardLandBlendOut);
            }
            DevLog.Action("Landing", "HardEnd", "");
            return Vector3.zero;
        }

        private void ClearAirborneAndTransient(Transform root)
        {
            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpLift = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.JumpTouchSpeed = 0f;
            state.JumpAirBraked = false;
            state.JumpNoInputAirT = 0f;
            state.LandCushion = 0f;
            state.LandCushionVel = 0f;
            state.Falling = false;
            state.FallTimer = 0f;
            state.FallWeight = 0f;
            state.Airborne = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            if (root != null)
            {
                state.FallStartY = root.position.y;
                state.FallPeakY = root.position.y;
            }
            state.Stopping = false;
            state.StopWeight = 0f;
            state.StopTimer = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Rolling = false;
            state.RollWeight = 0f;
            state.Bank = 0f;
            state.ChestTwist = 0f;
            state.PathOmega = 0f;
        }

        private void ZeroLocomotionSpeeds(bool preserveRun)
        {
            state.SpeedMeter = 0f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;
            state.SprintMul = 1f;
            state.WasSprinting = false;
            if (!preserveRun)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitLevel = 0f;
                state.GaitTier = NikoGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitEvolved = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
            }
        }
    }
}
