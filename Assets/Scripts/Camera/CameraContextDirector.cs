using System.Collections.Generic;
using EtherealStar.Locomotion;
using UnityEngine;
using EtherealStar.Diagnostics;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Per-frame framing recommendation emitted by <see cref="CameraContextDirector"/> and consumed by
    /// <see cref="GameCameraController"/> and <see cref="CameraZoomController"/>.
    /// </summary>
    public struct CameraContextOutput
    {
        public CameraContextState State;
        public CameraFocusMode FocusMode;
        public Vector3 SmoothedAnchorOffset;
        public float DesiredZoomMultiplier;
        public bool HasSoftYawGoal;
        public float SoftYawGoalDegrees;
        public float SoftYawMaxSpeedDegPerSec;
        public float FollowResponsivenessScale;
        public float CursorPeekScale;
        public float EffectiveSafeExtentFraction;
        public Transform PrimaryFocusEnemy;
        public Vector3 ActiveThreatWorldPos;
        public int AwareEnemyCount;
        public int EngagedEnemyCount;
    }

    /// <summary>
    /// Context-aware camera director acting as Niko's situational perception layer.
    /// Reuses live state from <see cref="CharacterLocomotionController"/>, <see cref="CameraTargeting"/>,
    /// <see cref="CameraInputHandler"/>, and registered <see cref="ICameraCombatActor"/> enemies to compute
    /// smooth, non-fighting framing, bounded orthographic zoom, and threat-aware dodge responses while
    /// preserving Pixel_Pass's angled orthographic camera identity.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Camera/Camera Context Director")]
    public sealed class CameraContextDirector : MonoBehaviour
    {
        private readonly List<CameraCombatActorSnapshot> actorBuffer = new List<CameraCombatActorSnapshot>(16);

        private CharacterLocomotionController playerLocomotion;
        private CameraInputHandler inputHandler;

        private CameraContextState currentState = CameraContextState.Exploration;
        private CameraFocusMode currentFocusMode = CameraFocusMode.AwarenessOnly;
        private int primaryActorId;
        private Transform primaryActorTransform;
        private float timeSincePrimarySwitch = 99f;

        private float threatResponseTimer;
        private Vector3 activeThreatWorldPos;
        private bool hasActiveThreatPos;
        private bool wasPlayerDodging;

        private float disengageTimer;
        private Vector3 lastCombatAnchorOffset;
        private float playerOrbitYieldTimer;

        private Vector3 smoothedAnchorOffset;
        private float smoothedZoomMultiplier = 1f;
        private float smoothedSafeExtentFraction = 0.35f;
        private bool hasInitializedSafeExtent;
        private bool inEncounterCycle;
        private bool encounterReadyForFreeAim;
        private float encounterPrepTimer;
        private Vector3 lastPlayerPos;
        private bool hasLastPlayerPos;

        private CameraContextOutput latestOutput;

        public CameraContextOutput LatestOutput => latestOutput;
        public CameraContextState CurrentState => currentState;
        public CameraFocusMode CurrentFocusMode => currentFocusMode;
        public Transform PrimaryFocusEnemy => primaryActorTransform;
        public int EngagedEnemyCount => latestOutput.EngagedEnemyCount;

        public void ResetState()
        {
            currentState = CameraContextState.Exploration;
            currentFocusMode = CameraFocusMode.AwarenessOnly;
            primaryActorId = 0;
            primaryActorTransform = null;
            timeSincePrimarySwitch = 99f;
            threatResponseTimer = 0f;
            activeThreatWorldPos = Vector3.zero;
            hasActiveThreatPos = false;
            wasPlayerDodging = false;
            disengageTimer = 0f;
            lastCombatAnchorOffset = Vector3.zero;
            playerOrbitYieldTimer = 0f;
            smoothedAnchorOffset = Vector3.zero;
            smoothedZoomMultiplier = 1f;
            smoothedSafeExtentFraction = 0.35f;
            hasInitializedSafeExtent = false;
            inEncounterCycle = false;
            encounterReadyForFreeAim = false;
            encounterPrepTimer = 0f;
            hasLastPlayerPos = false;
            latestOutput = new CameraContextOutput
            {
                State = CameraContextState.Exploration,
                FocusMode = CameraFocusMode.AwarenessOnly,
                DesiredZoomMultiplier = 1f,
                FollowResponsivenessScale = 1f,
                CursorPeekScale = 1f,
                EffectiveSafeExtentFraction = 0.35f,
            };
        }

        /// <summary>
        /// Live runtime evaluation called by <see cref="GameCameraController"/> inside <c>LateUpdate</c>.
        /// </summary>
        public CameraContextOutput EvaluateRuntime(
            Transform playerRoot,
            Transform followTarget,
            Transform manualLockTarget,
            Vector3 manualLockFocusPoint,
            float currentYawDegrees,
            float currentPitchDegrees,
            float baseHalfWidth,
            float baseHalfHeight,
            float deltaTime,
            CameraRigSettings rigSettings)
        {
            CameraContextSettings cfg = rigSettings != null ? rigSettings.context : null;
            if (cfg == null || !cfg.enableContextDirector || followTarget == null)
            {
                ResetState();
                return latestOutput;
            }

            ResolveDependencies(playerRoot);

            bool manualOrbitActive = inputHandler != null &&
                                     (inputHandler.IsOrbitDragging ||
                                      Mathf.Abs(inputHandler.MouseOrbitDeltaX) > 0.01f ||
                                      Mathf.Abs(inputHandler.GamepadOrbitInputX) > 0.05f);

            CameraPlayerSnapshot playerSnap = BuildPlayerSnapshot(
                followTarget,
                rigSettings,
                manualLockTarget,
                manualLockFocusPoint,
                deltaTime);

            actorBuffer.Clear();
            IReadOnlyList<ICameraCombatActor> registered = CameraCombatRegistry.Actors;
            for (int i = 0; i < registered.Count; i++)
            {
                ICameraCombatActor actor = registered[i];
                if (actor == null)
                {
                    continue;
                }

                if (actor.TryGetCameraCombatSnapshot(playerSnap.Position, out CameraCombatActorSnapshot snap))
                {
                    actorBuffer.Add(snap);
                }
            }

            return EvaluateStep(
                playerSnap,
                actorBuffer,
                currentYawDegrees,
                currentPitchDegrees,
                baseHalfWidth,
                baseHalfHeight,
                manualOrbitActive,
                rigSettings.reducedMotion,
                deltaTime,
                cfg,
                rigSettings.frameSafeExtentFraction);
        }

        /// <summary>
        /// Deterministic simulation step usable directly from EditMode tests as well as runtime Play Mode.
        /// </summary>
        public CameraContextOutput EvaluateStep(
            in CameraPlayerSnapshot player,
            IReadOnlyList<CameraCombatActorSnapshot> actors,
            float currentYawDegrees,
            float currentPitchDegrees,
            float baseHalfWidth,
            float baseHalfHeight,
            bool manualOrbitActive,
            bool reducedMotion,
            float deltaTime,
            CameraContextSettings cfg,
            float baseSafeExtentFraction = 0.35f)
        {
            float dt = Mathf.Max(0.0001f, deltaTime);
            float clampedBaseSafe = Mathf.Clamp(baseSafeExtentFraction, 0.15f, 0.85f);
            if (!hasInitializedSafeExtent)
            {
                smoothedSafeExtentFraction = clampedBaseSafe;
                hasInitializedSafeExtent = true;
            }
            timeSincePrimarySwitch += dt;
            CameraOrbitMath.ComputeGroundAxes(currentYawDegrees, out Vector3 screenFwd, out Vector3 screenRight);

            if (manualOrbitActive)
            {
                playerOrbitYieldTimer = cfg.playerOrbitYieldSec;
            }
            else if (playerOrbitYieldTimer > 0f)
            {
                playerOrbitYieldTimer = Mathf.Max(0f, playerOrbitYieldTimer - dt);
            }

            CameraContextMath.ThreatSelectionResult selection = CameraContextMath.SelectThreats(
                actors,
                player,
                cfg,
                primaryActorId,
                timeSincePrimarySwitch);

            bool hasPrimary = selection.HasPrimary && actors != null && selection.PrimaryIndex >= 0 && selection.PrimaryIndex < actors.Count;
            CameraCombatActorSnapshot primaryActor = hasPrimary ? actors[selection.PrimaryIndex] : default;

            if (hasPrimary)
            {
                if (primaryActor.ActorId != primaryActorId)
                {
                    primaryActorId = primaryActor.ActorId;
                    primaryActorTransform = primaryActor.ActorTransform;
                    timeSincePrimarySwitch = 0f;
                }
            }
            else if (disengageTimer <= 0f)
            {
                primaryActorId = 0;
                primaryActorTransform = null;
            }

            // Threat-aware dodge trigger:
            // Activates when Niko dodges while an enemy is attacking/imminent OR actively engaged nearby,
            // prioritizing the real incoming attack source (even if from behind or outside Niko's facing).
            bool dodgeJustStarted = player.IsDodging && !wasPlayerDodging;
            wasPlayerDodging = player.IsDodging;

            bool hasUrgent = selection.HasUrgentThreat && actors != null && selection.UrgentThreatIndex >= 0 && selection.UrgentThreatIndex < actors.Count;
            CameraCombatActorSnapshot urgentActor = hasUrgent ? actors[selection.UrgentThreatIndex] : default;

            if ((dodgeJustStarted || player.IsDodging) && (hasUrgent || (hasPrimary && primaryActor.IsActivelyEngaged)))
            {
                Vector3 threatSourcePos = hasUrgent
                    ? urgentActor.ThreatWorldPos
                    : (primaryActor.HasImminentThreat ? primaryActor.ThreatWorldPos : primaryActor.FocusPoint);
                UpdateActiveThreatPos(threatSourcePos, dt, reducedMotion);
                threatResponseTimer = Mathf.Max(threatResponseTimer, cfg.threatResponseHoldSec);
            }
            else if (hasUrgent && urgentActor.ThreatUrgency01 >= 0.80f && !player.HasManualLockOn)
            {
                // Subtle early awareness of a close imminent off-axis / rear strike before Niko presses dodge
                Vector3 toThreat = urgentActor.ThreatWorldPos - player.Position;
                toThreat.y = 0f;
                float distSq = toThreat.sqrMagnitude;
                Vector3 facing = player.FacingDirection.sqrMagnitude > 0.01f
                    ? new Vector3(player.FacingDirection.x, 0f, player.FacingDirection.z).normalized
                    : Vector3.forward;
                if (distSq > 0.25f && distSq <= 14f * 14f && Vector3.Dot(facing, toThreat.normalized) < 0.25f)
                {
                    UpdateActiveThreatPos(urgentActor.ThreatWorldPos, dt, reducedMotion);
                    threatResponseTimer = Mathf.Max(threatResponseTimer, cfg.threatResponseHoldSec * 0.50f);
                }
                else if (threatResponseTimer > 0f)
                {
                    threatResponseTimer = Mathf.Max(0f, threatResponseTimer - dt);
                    UpdateActiveThreatPos(urgentActor.ThreatWorldPos, dt, reducedMotion);
                }
            }
            else if (threatResponseTimer > 0f)
            {
                threatResponseTimer = Mathf.Max(0f, threatResponseTimer - dt);
                if (hasUrgent)
                {
                    UpdateActiveThreatPos(urgentActor.ThreatWorldPos, dt, reducedMotion);
                }
                else if (threatResponseTimer <= 0f)
                {
                    hasActiveThreatPos = false;
                }
            }
            else
            {
                hasActiveThreatPos = false;
            }

            bool hasActiveCombat = selection.EngagedCount > 0 || player.HasManualLockOn || threatResponseTimer > 0f;
            if (hasActiveCombat)
            {
                disengageTimer = cfg.disengageGraceSec;
            }
            else if (disengageTimer > 0f)
            {
                disengageTimer = Mathf.Max(0f, disengageTimer - dt);
            }

            // Staged encounter preparation: when an enemy detects Niko from outside current comfortable framing,
            // first expand screen coverage (EncounterAnticipation), use available viewport space, adjust zoom
            // only if both characters still cannot fit comfortably, and then transition cleanly into Free-Aim.
            if (selection.AwareCount == 0 && selection.EngagedCount == 0 && !player.HasManualLockOn && disengageTimer <= 0f)
            {
                inEncounterCycle = false;
                encounterReadyForFreeAim = false;
                encounterPrepTimer = 0f;
            }
            else if (hasPrimary && (selection.AwareCount > 0 || selection.EngagedCount > 0) && !player.HasManualLockOn)
            {
                bool bothFramedNow = CameraContextMath.ArePlayerAndEnemyFramedComfortably(
                    player.FocusPoint,
                    primaryActor,
                    smoothedAnchorOffset,
                    screenRight,
                    screenFwd,
                    currentPitchDegrees,
                    baseHalfWidth,
                    baseHalfHeight,
                    smoothedZoomMultiplier,
                    cfg);

                if (!inEncounterCycle)
                {
                    inEncounterCycle = true;
                    encounterPrepTimer = 0f;
                    // If an engaged opponent is already comfortably framed on frame 1 (close-quarters start), enter
                    // Free-Aim immediately without artificial delay; otherwise run staged EncounterAnticipation first.
                    encounterReadyForFreeAim = selection.EngagedCount > 0 && bothFramedNow;
                }
                else if (!encounterReadyForFreeAim)
                {
                    encounterPrepTimer += dt;
                    bool minPrepDone = reducedMotion || encounterPrepTimer >= cfg.encounterPrepMinSec;
                    bool maxPrepDone = encounterPrepTimer >= cfg.encounterPrepMaxSec;
                    encounterReadyForFreeAim = (bothFramedNow && minPrepDone) || maxPrepDone;
                }
            }

            bool holdEncounterPrep = selection.EngagedCount > 0 && !encounterReadyForFreeAim && !player.HasManualLockOn;

            CameraContextState nextState = CameraContextMath.EvaluateContextState(
                player,
                selection,
                hasPrimary,
                primaryActor,
                threatResponseTimer > 0f,
                disengageTimer > 0f,
                cfg,
                holdEncounterPrep);

            CameraFocusMode nextFocusMode;
            if (player.HasManualLockOn)
            {
                nextFocusMode = CameraFocusMode.ManualLockOn;
            }
            else if (nextState == CameraContextState.DuelOneOnOne ||
                     nextState == CameraContextState.MultiEnemyCombat ||
                     nextState == CameraContextState.ThreatDodgeResponse ||
                     nextState == CameraContextState.EncounterAnticipation ||
                     nextState == CameraContextState.PlayerAttackFocus ||
                     nextState == CameraContextState.Pursuit ||
                     nextState == CameraContextState.Retreat)
            {
                nextFocusMode = CameraFocusMode.SoftFocus;
            }
            else
            {
                nextFocusMode = CameraFocusMode.AwarenessOnly;
            }

            if (nextState != currentState || nextFocusMode != currentFocusMode)
            {
                DevLog.Event(
                    "CameraContext",
                    "StateChanged",
                    $"state={currentState}->{nextState} focus={nextFocusMode} aware={selection.AwareCount} engaged={selection.EngagedCount} primary={(hasPrimary && primaryActor.ActorTransform != null ? primaryActor.ActorTransform.name : "none")}");
                currentState = nextState;
                currentFocusMode = nextFocusMode;
            }

            float disengageAlpha = cfg.disengageGraceSec > 0.01f
                ? Mathf.Clamp01(disengageTimer / cfg.disengageGraceSec)
                : 0f;

            float combatSafeExtent = Mathf.Max(clampedBaseSafe, Mathf.Clamp(cfg.combatSafeExtentFraction, 0.35f, 0.82f));
            float desiredSafeExtent = currentState switch
            {
                CameraContextState.Exploration => clampedBaseSafe,
                CameraContextState.Disengaging => Mathf.Lerp(clampedBaseSafe, combatSafeExtent, disengageAlpha),
                _ => combatSafeExtent,
            };
            smoothedSafeExtentFraction = reducedMotion
                ? desiredSafeExtent
                : CameraOrbitMath.Damp(smoothedSafeExtentFraction, desiredSafeExtent, cfg.safeExtentResponsiveness, dt);

            Vector3 desiredOffset = CameraContextMath.ComputeContextualAnchorOffset(
                currentState,
                player,
                actors,
                selection,
                hasPrimary,
                primaryActor,
                activeThreatWorldPos,
                disengageAlpha,
                lastCombatAnchorOffset,
                cfg,
                screenRight,
                screenFwd,
                currentPitchDegrees,
                baseHalfWidth * smoothedZoomMultiplier,
                baseHalfHeight * smoothedZoomMultiplier);

            if (hasActiveCombat)
            {
                lastCombatAnchorOffset = desiredOffset;
            }

            float offsetResp = currentState switch
            {
                CameraContextState.ThreatDodgeResponse => cfg.threatResponseResponsiveness,
                CameraContextState.PlayerAttackFocus => cfg.focusOffsetResponsiveness * cfg.attackStabilityFactor,
                CameraContextState.EncounterAnticipation => cfg.focusOffsetResponsiveness * (hasPrimary && primaryActor.IsActivelyEngaged ? 0.85f : 0.65f),
                CameraContextState.Disengaging => cfg.focusOffsetResponsiveness * 0.55f,
                _ => cfg.focusOffsetResponsiveness,
            };

            smoothedAnchorOffset = reducedMotion
                ? desiredOffset
                : CameraOrbitMath.Damp(smoothedAnchorOffset, desiredOffset, offsetResp, dt);

            float desiredZoom = CameraContextMath.ComputeContextualZoomMultiplier(
                currentState,
                player,
                hasPrimary,
                primaryActor,
                smoothedAnchorOffset,
                screenRight,
                screenFwd,
                currentPitchDegrees,
                baseHalfWidth,
                baseHalfHeight,
                cfg);

            // During early EncounterAnticipation, expand available screen coverage first before easing orthographic zoom out.
            if (currentState == CameraContextState.EncounterAnticipation &&
                !reducedMotion &&
                desiredZoom > 1.001f)
            {
                float coverageReadyThreshold = Mathf.Lerp(clampedBaseSafe, combatSafeExtent, 0.50f);
                bool coverageExpanded = smoothedSafeExtentFraction >= coverageReadyThreshold ||
                                        encounterPrepTimer >= cfg.encounterPrepMinSec * 0.55f;
                if (!coverageExpanded)
                {
                    desiredZoom = Mathf.Max(1f, smoothedZoomMultiplier);
                }
            }

            float zoomRate = (player.HasManualLockOn && desiredZoom > smoothedZoomMultiplier + 0.01f)
                ? Mathf.Max(cfg.contextZoomResponsiveness, 3.6f)
                : cfg.contextZoomResponsiveness;
            smoothedZoomMultiplier = reducedMotion
                ? desiredZoom
                : CameraOrbitMath.Damp(smoothedZoomMultiplier, desiredZoom, zoomRate, dt);

            bool hasSoftYaw = false;
            float softYawGoal = currentYawDegrees;
            float softYawSpeed = 0f;

            if (cfg.enableSoftYawAssist &&
                !player.HasManualLockOn &&
                !reducedMotion &&
                playerOrbitYieldTimer <= 0f &&
                !manualOrbitActive)
            {
                hasSoftYaw = CameraContextMath.TryComputeSoftYawAssist(
                    currentState,
                    currentYawDegrees,
                    player,
                    hasPrimary,
                    primaryActor,
                    activeThreatWorldPos,
                    cfg,
                    out softYawGoal,
                    out softYawSpeed);
            }

            float followScale = currentState switch
            {
                CameraContextState.PlayerAttackFocus => Mathf.Lerp(0.65f, 1.0f, cfg.attackStabilityFactor),
                CameraContextState.ThreatDodgeResponse => 0.85f,
                CameraContextState.Pursuit => 1.05f,
                CameraContextState.Retreat => 1.05f,
                _ => 1.0f,
            };

            float cursorPeekScale = currentState switch
            {
                CameraContextState.ThreatDodgeResponse => 0.15f,
                CameraContextState.PlayerAttackFocus => 0.25f,
                CameraContextState.DuelOneOnOne => 0.45f,
                CameraContextState.MultiEnemyCombat => 0.40f,
                CameraContextState.EncounterAnticipation => 0.70f,
                _ => 1.0f,
            };

            latestOutput = new CameraContextOutput
            {
                State = currentState,
                FocusMode = currentFocusMode,
                SmoothedAnchorOffset = smoothedAnchorOffset,
                DesiredZoomMultiplier = smoothedZoomMultiplier,
                HasSoftYawGoal = hasSoftYaw,
                SoftYawGoalDegrees = softYawGoal,
                SoftYawMaxSpeedDegPerSec = softYawSpeed,
                FollowResponsivenessScale = followScale,
                CursorPeekScale = cursorPeekScale,
                EffectiveSafeExtentFraction = smoothedSafeExtentFraction,
                PrimaryFocusEnemy = primaryActorTransform,
                ActiveThreatWorldPos = activeThreatWorldPos,
                AwareEnemyCount = selection.AwareCount,
                EngagedEnemyCount = selection.EngagedCount,
            };

            return latestOutput;
        }

        private void UpdateActiveThreatPos(Vector3 targetPos, float dt, bool reducedMotion)
        {
            if (!hasActiveThreatPos || threatResponseTimer <= 0f || reducedMotion)
            {
                activeThreatWorldPos = targetPos;
                hasActiveThreatPos = true;
                return;
            }

            activeThreatWorldPos = CameraOrbitMath.Damp(activeThreatWorldPos, targetPos, 6f, dt);
        }

        private void ResolveDependencies(Transform playerRoot)
        {
            if (playerLocomotion == null && playerRoot != null)
            {
                playerLocomotion = playerRoot.GetComponent<CharacterLocomotionController>() ??
                                   playerRoot.GetComponentInParent<CharacterLocomotionController>();
            }

            if (playerLocomotion == null)
            {
                playerLocomotion = FindAnyObjectByType<CharacterLocomotionController>();
            }

            if (inputHandler == null)
            {
                inputHandler = GetComponent<CameraInputHandler>() ?? FindAnyObjectByType<CameraInputHandler>();
            }
        }

        private CameraPlayerSnapshot BuildPlayerSnapshot(
            Transform followTarget,
            CameraRigSettings rigSettings,
            Transform manualLockTarget,
            Vector3 manualLockFocusPoint,
            float deltaTime)
        {
            Vector3 pos = followTarget.position;
            Vector3 rawVel = hasLastPlayerPos && deltaTime > 1e-4f
                ? (pos - lastPlayerPos) / deltaTime
                : Vector3.zero;
            rawVel.y = 0f;
            lastPlayerPos = pos;
            hasLastPlayerPos = true;

            Vector3 facing = followTarget.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.001f)
            {
                facing = Vector3.forward;
            }
            else
            {
                facing.Normalize();
            }

            CameraPlayerSnapshot snap = new CameraPlayerSnapshot
            {
                Position = pos,
                FocusPoint = pos + rigSettings.focusOffset,
                PlanarVelocity = rawVel,
                MoveDirection = rawVel.sqrMagnitude > 0.04f ? rawVel.normalized : Vector3.zero,
                FacingDirection = facing,
                PlanarSpeed = rawVel.magnitude,
                HasManualLockOn = manualLockTarget != null,
                ManualLockTarget = manualLockTarget,
                ManualLockFocusPoint = manualLockFocusPoint,
            };

            if (playerLocomotion != null && playerLocomotion.State != null)
            {
                CharacterLocomotionState s = playerLocomotion.State;
                Vector3 moveDir = new Vector3(s.MoveDir.x, 0f, s.MoveDir.z);
                if (moveDir.sqrMagnitude > 0.001f)
                {
                    moveDir.Normalize();
                }

                Vector3 yawFacing = new Vector3(Mathf.Sin(s.YawRad), 0f, Mathf.Cos(s.YawRad));
                snap.FacingDirection = yawFacing.sqrMagnitude > 0.001f ? yawFacing.normalized : snap.FacingDirection;
                if (s.SpeedMeter > 0.05f && moveDir.sqrMagnitude > 0.001f)
                {
                    snap.MoveDirection = moveDir;
                    snap.PlanarSpeed = Mathf.Max(snap.PlanarSpeed, s.SpeedMeter);
                    snap.PlanarVelocity = moveDir * snap.PlanarSpeed;
                }

                snap.IsDodging = s.Dodging || s.Rolling;
                snap.IsPerfectDodge = s.IsPerfectDodging || (s.Rolling && s.RollIsPerfectFollowUp);
                snap.DodgeDirection = s.Dodging ? s.DodgeStepDir : (s.Rolling ? s.RollDir : Vector3.zero);
                snap.IsAttacking = s.Attacking;
                snap.AttackDirection = s.AttackDir;
            }

            return snap;
        }

        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (latestOutput.PrimaryFocusEnemy != null)
            {
                Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
                Gizmos.DrawWireSphere(latestOutput.PrimaryFocusEnemy.position + Vector3.up * 1.5f, 0.75f);
            }

            if (latestOutput.State == CameraContextState.ThreatDodgeResponse)
            {
                Gizmos.color = new Color(1f, 0.15f, 0.15f, 0.95f);
                Gizmos.DrawWireSphere(latestOutput.ActiveThreatWorldPos, 0.55f);
            }
        }
    }
}
