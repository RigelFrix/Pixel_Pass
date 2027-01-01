using System;
using System.Collections.Generic;
using EtherealStar.Character;
using UnityEngine;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Independent low-obstacle hurdle vault controller (knee/hip/waist height obstacles:
    /// dy = 0.42..1.05m or short blocks &lt;= 1.08m).
    ///
    /// Separated cleanly from both <see cref="LedgeHangController"/> and
    /// <see cref="ClimbTraversalController"/> so low hurdle vaulting remains active even when
    /// vertical climbing is disabled.
    /// </summary>
    public sealed class LedgeVaultController
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig config;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly ClimbSurfaceProbe probe;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        public LedgeVaultController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig locoConfig,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock,
            ClimbSurfaceProbe surfaceProbe)
        {
            state = locoState;
            config = locoConfig;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
            probe = surfaceProbe;
        }

        private float ClipDuration(CharacterClipId id, float fallback)
        {
            return library != null ? library.GetDuration(id, fallback) : fallback;
        }

        public void TickCooldown(float dt)
        {
            if (state.VaultCooldownT > 0f)
            {
                state.VaultCooldownT = Mathf.Max(0f, state.VaultCooldownT - dt);
            }
        }

        /// <summary>
        /// Probes ahead along <paramref name="approachDir"/> for a low knee/waist obstacle
        /// and initiates an athletic height-scaled vault when clear and within reach.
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
            if (!config.enableLedgeVault || !state.ActiveCapabilities.canVault || state.IsInTraversal || state.VaultCooldownT > 0f || probe == null || rootTransform == null)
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
            if (!probe.ProbeLedge(pos, dir, out ClimbLedgeHit hit, maxDist: 1.45f, minStepH: config.climbVaultMinDy))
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
            if (dy < config.climbVaultMinDy || (dy > config.climbVaultMaxDy && obsHeight > 1.08f))
            {
                return false;
            }

            if (fromJump && ClimbSurfaceProbe.WouldJumpApexClearTop(pos.y, state.VelY, config.fallGravity, hit.TopY))
            {
                return false;
            }

            if ((fromJump || fromFall) && !ClimbSurfaceProbe.IsWithinAirborneReach(pos, hit, maxReach: 1.05f))
            {
                return false;
            }

            return StartVault(rig, rootTransform, dustVfx, hit);
        }

        public bool StartVault(
            CharacterRigController rig,
            Transform rootTransform,
            FootDustVfx dustVfx,
            in ClimbLedgeHit hit)
        {
            if (!state.ActiveCapabilities.canVault) return false;
            bool wasAirborne = state.Jumping || state.Falling || state.Airborne;
            float entryDy = Mathf.Clamp(hit.TopY - rootTransform.position.y, 0.35f, 1.15f);

            poseInertia?.CaptureLive(rig);
            ClearConflictingStates(hit);

            float clipDur = ClipDuration(CharacterClipId.ClimbVault, 0.56f);
            float heightRatio = Mathf.Clamp(entryDy / 0.85f, 0.72f, 1.15f);
            float dur = clipDur * Mathf.Lerp(0.80f, 1.08f, (heightRatio - 0.72f) / 0.43f);

            state.Vaulting = true;
            state.VaultTimer = 0f;
            state.VaultDur = dur;
            state.VaultWeight = 1f;
            state.VaultWallIn = hit.WallIn;
            state.VaultWallYaw = hit.WallYaw;
            state.VaultStartPos = rootTransform.position;
            state.VaultTopPos = new Vector3(hit.TopX, hit.TopY, hit.TopZ);
            state.ClimbLookWeight = 0f;

            poseInertia?.Play("climb-in", 0.15f);
            if (dustVfx != null)
            {
                dustVfx.SpawnBurst(new Vector3(hit.LipX, hit.TopY, hit.LipZ), DustBurstKind.Land, hit.WallOut, wasAirborne ? 0.50f : 0.32f);
            }

            DevLog.Action("LedgeVault", "Start", $"dy={entryDy:F2} dur={dur:F2} topY={hit.TopY:F2} obsH={hit.Height:F2}");
            return true;
        }

        public bool Step(
            CharacterRigController rig,
            float dt,
            Vector3 liveInput,
            Action<Vector3> setRootPos)
        {
            if (!state.Vaulting) return false;

            Vector3 dir = new Vector3(liveInput.x, 0f, liveInput.z);
            bool hasInput = dir.sqrMagnitude > 0.0001f;
            if (hasInput) dir.Normalize();

            state.VaultTimer += dt;
            float dur = Mathf.Max(0.10f, state.VaultDur);
            float norm = Mathf.Clamp01(state.VaultTimer / dur);
            int lastF = library != null && library.climbVaultLastFrame > 0 ? library.climbVaultLastFrame : 34;
            float fFloat = norm * lastF;
            float uY = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbVaultUpCurve, fFloat, norm);
            float uFwd = CharacterAnimationLibrary.SampleCurveByFrame(library?.climbVaultFwdCurve, fFloat, norm);

            Vector3 nextPos = new Vector3(
                Mathf.Lerp(state.VaultStartPos.x, state.VaultTopPos.x, uFwd),
                Mathf.Lerp(state.VaultStartPos.y, state.VaultTopPos.y, uY),
                Mathf.Lerp(state.VaultStartPos.z, state.VaultTopPos.z, uFwd));
            setRootPos?.Invoke(nextPos);

            state.YawRad = state.VaultWallYaw;
            state.MoveDir = state.VaultWallIn;
            state.VaultWeight = 1f;
            state.SpeedMeter = hasInput ? (state.SprintIntentActive ? config.runSpeed * 0.85f : config.jogSpeed * 0.95f) : 0f;

            bool vaultExitReady = norm >= 1f || (hasInput && norm >= 0.76f);
            if (vaultExitReady)
            {
                FinishExit(rig, hasInput, dir, setRootPos);
                return false;
            }

            return true;
        }

        public void ApplyAnimation(CharacterAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;
            float norm = Mathf.Clamp01(state.VaultTimer / Mathf.Max(0.001f, state.VaultDur));
            float dur = animDriver.GetClipDuration(CharacterClipId.ClimbVault, 0.56f);
            animDriver.SetClip(CharacterClipId.ClimbVault, weight, norm * dur, loop: false);
        }

        private void FinishExit(
            CharacterRigController rig,
            bool hasInput,
            Vector3 dir,
            Action<Vector3> setRootPos)
        {
            setRootPos?.Invoke(state.VaultTopPos);

            state.Vaulting = false;
            state.VaultWeight = 0f;
            state.VaultTimer = 0f;
            state.VaultCooldownT = 0.18f;
            state.ClimbLookWeight = 0f;
            state.VelY = 0f;
            state.Airborne = false;
            state.Falling = false;

            bool enterRun = hasInput && state.SprintIntentActive;
            if (enterRun)
            {
                state.Walk = 1f;
                state.MoveDir = dir;
                state.YawRad = Mathf.Atan2(dir.x, dir.z);
                state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitMix = 0.75f;
                state.SpeedMeter = Mathf.Max(config.runSpeed * 0.85f, config.jogSpeed * 1.20f);
            }
            else if (hasInput)
            {
                state.Walk = 1f;
                state.MoveDir = dir;
                state.YawRad = Mathf.Atan2(dir.x, dir.z);
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitMix = 0f;
                state.SpeedMeter = config.jogSpeed * 0.95f;
            }
            else
            {
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitMix = 0f;
                state.SpeedMeter = 0f;
                state.Walk = 0f;
            }

            if (poseInertia != null)
            {
                if (hasInput && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                    poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                    if (enterRun && library != null && library.run != null)
                    {
                        float p = poseInertia.MatchClipPhase(library, CharacterClipId.Run, tempMatchQuats);
                        strideClock?.SyncStridesFrom(LocomotionGaitTier.Run, p);
                    }
                    else if (library != null && library.jog != null)
                    {
                        float p = poseInertia.MatchClipPhase(library, CharacterClipId.Jog, tempMatchQuats);
                        strideClock?.SyncStridesFrom(LocomotionGaitTier.Jog, p);
                    }
                }
                else if (!poseInertia.CaptureClipEnd(library, CharacterClipId.ClimbVault) && rig != null)
                {
                    poseInertia.CaptureLive(rig);
                }

                poseInertia.Play("climb-out", hasInput ? 0.13f : 0.18f);
            }

            DevLog.Action("LedgeVault", "Exit", $"moving={hasInput} tier={state.GaitTier} speed={state.SpeedMeter:F2}");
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
            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
            state.LedgeHangWeight = 0f;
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
    }
}
