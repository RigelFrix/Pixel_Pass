using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Pure stateless scoring, classification, framing, zoom, and non-fighting soft-yaw math for
    /// <see cref="CameraContextDirector"/>. Kept strictly deterministic and Unity-scene-free so every
    /// invariant and gameplay scenario can be tested directly in EditMode unit tests.
    /// </summary>
    public static class CameraContextMath
    {
        public struct ThreatSelectionResult
        {
            public bool HasPrimary;
            public int PrimaryIndex;
            public float PrimaryScore;

            public bool HasUrgentThreat;
            public int UrgentThreatIndex;
            public float UrgentThreatUrgency;

            public int AwareCount;
            public int EngagedCount;
            public int AttackingCount;
        }

        /// <summary>
        /// Computes a deterministic priority score for a single combat actor relative to Niko.
        /// Priority order: imminent/active attack > engaged combatant > aware enemy > proximity,
        /// with a gentle boss preference and hysteresis bonus for the currently focused actor.
        /// </summary>
        public static float ScoreActorThreat(
            in CameraCombatActorSnapshot actor,
            Vector3 playerPos,
            float awarenessRange,
            bool isCurrentPrimary,
            bool isManualLockTarget,
            float hysteresisBonus)
        {
            if (!actor.IsAwareOrActive && !isManualLockTarget)
            {
                return 0f;
            }

            Vector3 toActor = actor.FocusPoint - playerPos;
            toActor.y = 0f;
            float dist = toActor.magnitude;
            float maxRange = Mathf.Max(2f, awarenessRange);
            if (dist > maxRange && !actor.HasImminentThreat && !isManualLockTarget)
            {
                return 0f;
            }

            float distScore = 1f - Mathf.Clamp01(dist / maxRange);
            float awarenessScore = actor.Awareness switch
            {
                CameraEnemyAwareness.Attacking => 0.95f,
                CameraEnemyAwareness.Engaged => 0.62f,
                CameraEnemyAwareness.Recovering => 0.56f,
                CameraEnemyAwareness.Aware => 0.30f,
                _ => 0.20f,
            };

            float imminentScore = actor.HasImminentThreat
                ? 0.85f + (0.65f * Mathf.Clamp01(actor.ThreatUrgency01))
                : 0.25f * Mathf.Clamp01(actor.ThreatUrgency01);

            float bossBonus = actor.IsBoss ? 0.14f : 0f;
            float lockBonus = isManualLockTarget ? 1.50f : 0f;
            float stickyBonus = isCurrentPrimary ? Mathf.Max(0f, hysteresisBonus) : 0f;

            return awarenessScore + imminentScore + (distScore * 0.48f) + bossBonus + lockBonus + stickyBonus;
        }

        /// <summary>
        /// Evaluates all visible/registered combat actors, returning the primary focus actor (with
        /// switch hysteresis to prevent camera ping-pong) plus the most urgent imminent attack threat.
        /// </summary>
        public static ThreatSelectionResult SelectThreats(
            IReadOnlyList<CameraCombatActorSnapshot> actors,
            in CameraPlayerSnapshot player,
            CameraContextSettings settings,
            int currentPrimaryActorId,
            float timeSinceLastSwitch)
        {
            ThreatSelectionResult result = new ThreatSelectionResult
            {
                PrimaryIndex = -1,
                UrgentThreatIndex = -1,
            };

            if (actors == null || actors.Count == 0 || settings == null)
            {
                return result;
            }

            int currentPrimaryIdx = -1;
            float currentPrimaryScore = -1f;
            int bestCandidateIdx = -1;
            float bestCandidateScore = 0f;

            int urgentIdx = -1;
            float bestUrgency = 0f;

            float maxRange = Mathf.Max(2f, settings.awarenessRange);

            for (int i = 0; i < actors.Count; i++)
            {
                CameraCombatActorSnapshot a = actors[i];
                bool isManual = player.HasManualLockOn &&
                                player.ManualLockTarget != null &&
                                a.ActorTransform != null &&
                                (a.ActorTransform == player.ManualLockTarget ||
                                 a.ActorTransform.IsChildOf(player.ManualLockTarget) ||
                                 player.ManualLockTarget.IsChildOf(a.ActorTransform));

                Vector3 flat = a.FocusPoint - player.Position;
                flat.y = 0f;
                float dist = flat.magnitude;
                bool inRange = dist <= maxRange || a.HasImminentThreat || isManual;
                if (!inRange)
                {
                    continue;
                }

                if (a.IsAwareOrActive || isManual)
                {
                    result.AwareCount++;
                }

                if (a.IsActivelyEngaged || isManual)
                {
                    result.EngagedCount++;
                }

                if (a.Awareness == CameraEnemyAwareness.Attacking || a.HasImminentThreat)
                {
                    result.AttackingCount++;
                }

                if (a.HasImminentThreat)
                {
                    float proxFactor = 1f - Mathf.Clamp01(dist / (maxRange * 1.25f));
                    float urgencyMetric = Mathf.Clamp01(a.ThreatUrgency01) + (proxFactor * 0.35f) + (a.IsBoss ? 0.08f : 0f);
                    if (urgencyMetric > bestUrgency)
                    {
                        bestUrgency = urgencyMetric;
                        urgentIdx = i;
                    }
                }

                bool isCurrent = currentPrimaryActorId != 0 && a.ActorId == currentPrimaryActorId;
                float score = ScoreActorThreat(a, player.Position, maxRange, isCurrent, isManual, settings.targetSwitchScoreMargin);
                if (isCurrent)
                {
                    currentPrimaryIdx = i;
                    currentPrimaryScore = score;
                }

                if (score > bestCandidateScore)
                {
                    bestCandidateScore = score;
                    bestCandidateIdx = i;
                }
            }

            // Enforce switch cooldown unless the new candidate is a manual lock target or has an imminent attack
            if (bestCandidateIdx >= 0 && currentPrimaryIdx >= 0 && bestCandidateIdx != currentPrimaryIdx)
            {
                CameraCombatActorSnapshot candidate = actors[bestCandidateIdx];
                bool candidateIsManual = player.HasManualLockOn &&
                                         player.ManualLockTarget != null &&
                                         candidate.ActorTransform == player.ManualLockTarget;
                bool allowImmediateOverride = candidateIsManual || candidate.HasImminentThreat;
                if (!allowImmediateOverride && timeSinceLastSwitch < settings.targetSwitchCooldownSec)
                {
                    bestCandidateIdx = currentPrimaryIdx;
                    bestCandidateScore = currentPrimaryScore;
                }
            }

            if (bestCandidateIdx >= 0)
            {
                result.HasPrimary = true;
                result.PrimaryIndex = bestCandidateIdx;
                result.PrimaryScore = bestCandidateScore;
            }

            if (urgentIdx >= 0)
            {
                result.HasUrgentThreat = true;
                result.UrgentThreatIndex = urgentIdx;
                result.UrgentThreatUrgency = actors[urgentIdx].ThreatUrgency01;
            }

            return result;
        }

        /// <summary>
        /// Classifies the current gameplay frame into a non-binary <see cref="CameraContextState"/>.
        /// </summary>
        public static CameraContextState EvaluateContextState(
            in CameraPlayerSnapshot player,
            in ThreatSelectionResult selection,
            bool hasPrimaryActor,
            in CameraCombatActorSnapshot primaryActor,
            bool threatResponseActive,
            bool disengageGraceActive,
            CameraContextSettings settings,
            bool holdEncounterPrep = false)
        {
            if (threatResponseActive)
            {
                return CameraContextState.ThreatDodgeResponse;
            }

            bool hasCombat = selection.EngagedCount > 0 || player.HasManualLockOn;
            if (!hasCombat && selection.AwareCount == 0)
            {
                return disengageGraceActive ? CameraContextState.Disengaging : CameraContextState.Exploration;
            }

            if (!hasCombat && selection.AwareCount > 0)
            {
                return CameraContextState.EncounterAnticipation;
            }

            if (player.IsAttacking)
            {
                return CameraContextState.PlayerAttackFocus;
            }

            if (holdEncounterPrep && !player.HasManualLockOn)
            {
                return CameraContextState.EncounterAnticipation;
            }

            // Distinguish high-speed Pursuit vs Retreat relative to the primary engaged threat (never during brief dodge bursts)
            float minRunSpeed = Mathf.Max(3.2f, settings.explorationLookAheadMinSpeed * 1.6f);
            if (!player.IsDodging && hasPrimaryActor && player.PlanarSpeed >= minRunSpeed && player.MoveDirection.sqrMagnitude > 0.04f)
            {
                Vector3 toEnemy = primaryActor.FocusPoint - player.Position;
                toEnemy.y = 0f;
                if (toEnemy.sqrMagnitude > 4.0f)
                {
                    Vector3 toEnemyDir = toEnemy.normalized;
                    Vector3 enemyVelPlanar = new Vector3(primaryActor.Velocity.x, 0f, primaryActor.Velocity.z);
                    bool enemyRetreating = enemyVelPlanar.sqrMagnitude > 1.0f &&
                                           Vector3.Dot(enemyVelPlanar.normalized, toEnemyDir) > 0.35f;
                    float moveDot = Vector3.Dot(player.MoveDirection.normalized, toEnemyDir);
                    if (moveDot >= (enemyRetreating ? 0.45f : 0.55f))
                    {
                        return CameraContextState.Pursuit;
                    }

                    if (moveDot <= -0.55f && (primaryActor.IsActivelyEngaged || selection.EngagedCount > 0))
                    {
                        return CameraContextState.Retreat;
                    }
                }
            }

            if (selection.EngagedCount >= 2)
            {
                return CameraContextState.MultiEnemyCombat;
            }

            return CameraContextState.DuelOneOnOne;
        }

        /// <summary>
        /// Computes the screen-space-aware ground anchor offset for a player + target pair so the camera
        /// first uses its available comfortable screen coverage (without shoving either character onto the
        /// screen edge) before needing orthographic zoom-out.
        /// </summary>
        public static Vector3 ComputeScreenSpacePairOffset(
            Vector3 playerFocus,
            Vector3 targetFocus,
            float targetRadius,
            float targetHeight,
            float baseWeight,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float effectiveHalfWidth,
            float effectiveHalfHeight,
            CameraContextSettings settings)
        {
            Vector3 toTarget = PlanarDelta(playerFocus, targetFocus);
            if (toTarget.sqrMagnitude < 1e-4f || settings == null)
            {
                return Vector3.zero;
            }

            float safeHalfW = Mathf.Max(0.5f, effectiveHalfWidth);
            float safeHalfH = Mathf.Max(0.5f, effectiveHalfHeight);
            float tilt = Mathf.Max(0.15f, Mathf.Sin(Mathf.Clamp(pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees) * Mathf.Deg2Rad));
            float marginPad = Mathf.Clamp(settings.combatFramingPadding, 0.05f, 0.38f);
            float usableHalfW = safeHalfW * (1f - marginPad);
            float usableHalfH = safeHalfH * (1f - marginPad);

            const float playerPadX = 1.05f;
            const float playerPadY = 1.15f;
            float enemyPadX = Mathf.Max(0.8f, targetRadius + 0.65f);
            float enemyPadY = Mathf.Max(1.0f, targetHeight * 0.42f);

            float maxPlayerShiftX = Mathf.Min(safeHalfW * settings.combatSafeExtentFraction, Mathf.Max(0.25f, usableHalfW - playerPadX));
            float maxPlayerShiftY = Mathf.Min(safeHalfH * settings.combatSafeExtentFraction, Mathf.Max(0.25f, usableHalfH - playerPadY));

            float dx = Vector3.Dot(toTarget, screenRight);
            float dy = Vector3.Dot(toTarget, screenForward) * tilt;
            float absDx = Mathf.Abs(dx);
            float absDy = Mathf.Abs(dy);

            float nomX = absDx * baseWeight;
            float nomY = absDy * baseWeight;
            float needX = Mathf.Max(0f, absDx + enemyPadX - usableHalfW);
            float needY = Mathf.Max(0f, absDy + enemyPadY - usableHalfH);

            float shiftX = (dx >= 0f ? 1f : -1f) * Mathf.Min(Mathf.Max(nomX, needX), Mathf.Min(maxPlayerShiftX, absDx * 0.52f));
            float shiftY = (dy >= 0f ? 1f : -1f) * Mathf.Min(Mathf.Max(nomY, needY), Mathf.Min(maxPlayerShiftY, absDy * 0.52f));

            Vector3 worldOffset = (screenRight * shiftX) + (screenForward * (shiftY / tilt));
            worldOffset.y = 0f;
            return Vector3.ClampMagnitude(worldOffset, settings.maxTargetFramingPullMeters);
        }

        /// <summary>
        /// Returns true when both Niko and the primary enemy currently sit comfortably inside the camera's
        /// padded viewport bounds at the supplied anchor offset and orthographic zoom multiplier.
        /// </summary>
        public static bool ArePlayerAndEnemyFramedComfortably(
            Vector3 playerFocus,
            in CameraCombatActorSnapshot enemy,
            Vector3 anchorOffset,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float baseHalfWidth,
            float baseHalfHeight,
            float appliedZoomMultiplier,
            CameraContextSettings settings)
        {
            if (settings == null)
            {
                return true;
            }

            float zoom = Mathf.Max(0.5f, appliedZoomMultiplier);
            float halfW = Mathf.Max(0.5f, baseHalfWidth) * zoom;
            float halfH = Mathf.Max(0.5f, baseHalfHeight) * zoom;
            float tilt = Mathf.Max(0.15f, Mathf.Sin(Mathf.Clamp(pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees) * Mathf.Deg2Rad));
            float pad = Mathf.Clamp(settings.combatFramingPadding - 0.03f, 0.04f, 0.36f);
            float usableHalfW = halfW * (1f - pad);
            float usableHalfH = halfH * (1f - pad);

            Vector3 anchor = playerFocus + anchorOffset;
            Vector3 pRel = playerFocus - anchor;
            Vector3 eRel = enemy.FocusPoint - anchor;

            float enemyPadX = Mathf.Max(0.8f, enemy.BodyRadius + 0.65f);
            float enemyPadY = Mathf.Max(1.0f, enemy.BodyHeight * 0.42f);

            float reqX = Mathf.Max(
                Mathf.Abs(Vector3.Dot(pRel, screenRight)) + 1.05f,
                Mathf.Abs(Vector3.Dot(eRel, screenRight)) + enemyPadX);
            float reqY = Mathf.Max(
                Mathf.Abs(Vector3.Dot(pRel, screenForward)) * tilt + 1.15f,
                Mathf.Abs(Vector3.Dot(eRel, screenForward)) * tilt + enemyPadY);

            return reqX <= usableHalfW && reqY <= usableHalfH;
        }

        /// <summary>
        /// Computes Niko's primary movement-direction framing look-ahead across jogging, running,
        /// and Evolved Sprint without rotating camera yaw.
        /// </summary>
        public static Vector3 ComputeMovementLookAhead(
            in CameraPlayerSnapshot player,
            CameraContextSettings settings,
            float scale = 1f)
        {
            if (settings == null || scale <= 0f || player.MoveDirection.sqrMagnitude <= 0.001f)
            {
                return Vector3.zero;
            }

            Vector3 moveDir = new Vector3(player.MoveDirection.x, 0f, player.MoveDirection.z);
            if (moveDir.sqrMagnitude <= 0.001f)
            {
                return Vector3.zero;
            }

            moveDir.Normalize();

            float runNorm = Mathf.InverseLerp(
                settings.explorationLookAheadMinSpeed,
                settings.lookAheadFullSpeed,
                player.PlanarSpeed);
            if (runNorm <= 0.0001f)
            {
                return Vector3.zero;
            }

            float sprintNorm = Mathf.InverseLerp(
                settings.lookAheadFullSpeed,
                settings.sprintLookAheadSpeed,
                player.PlanarSpeed);
            float targetMeters = Mathf.Lerp(
                settings.explorationLookAheadMaxMeters * runNorm,
                settings.sprintLookAheadMaxMeters,
                sprintNorm);

            return moveDir * (targetMeters * scale);
        }

        /// <summary>
        /// Computes the desired ground-plane anchor offset relative to Niko's focus point for the active state.
        /// Treats Niko's movement direction as the primary framing reference and relevant enemies / incoming
        /// threats as secondary contextual references without rotating camera yaw. Uses available screen space
        /// first before requesting orthographic zoom-out; <c>GameCameraController</c> also enforces
        /// <c>KeepPlayerInFrame</c> afterward using the director's damped safe extent fraction.
        /// </summary>
        public static Vector3 ComputeContextualAnchorOffset(
            CameraContextState state,
            in CameraPlayerSnapshot player,
            IReadOnlyList<CameraCombatActorSnapshot> actors,
            in ThreatSelectionResult selection,
            bool hasPrimaryActor,
            in CameraCombatActorSnapshot primaryActor,
            Vector3 activeThreatWorldPos,
            float disengageAlpha01,
            Vector3 lastCombatOffset,
            CameraContextSettings settings,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float effectiveHalfWidth,
            float effectiveHalfHeight)
        {
            Vector3 baseMoveLead = ComputeMovementLookAhead(player, settings, 1.0f);
            Vector3 offset = Vector3.zero;

            switch (state)
            {
                case CameraContextState.Exploration:
                    offset = baseMoveLead;
                    break;

                case CameraContextState.Disengaging:
                    offset = Vector3.Lerp(baseMoveLead, lastCombatOffset, Mathf.Clamp01(disengageAlpha01));
                    break;

                case CameraContextState.EncounterAnticipation:
                    if (hasPrimaryActor)
                    {
                        Vector3 moveLead = Vector3.ClampMagnitude(baseMoveLead * 0.80f, settings.combatMovementLeadMeters);
                        float prepWeight = primaryActor.IsActivelyEngaged
                            ? settings.duelTargetWeight
                            : settings.anticipationTargetWeight;
                        Vector3 pairPull = ComputeScreenSpacePairOffset(
                            player.FocusPoint,
                            primaryActor.FocusPoint,
                            primaryActor.BodyRadius,
                            primaryActor.BodyHeight,
                            prepWeight,
                            screenRight,
                            screenForward,
                            pitchDegrees,
                            effectiveHalfWidth,
                            effectiveHalfHeight,
                            settings);
                        offset = Vector3.ClampMagnitude(moveLead + pairPull, settings.maxTargetFramingPullMeters);
                    }
                    else
                    {
                        offset = baseMoveLead;
                    }
                    break;

                case CameraContextState.DuelOneOnOne:
                case CameraContextState.PlayerAttackFocus:
                    {
                        float moveScale = state == CameraContextState.PlayerAttackFocus ? 0.40f : 0.75f;
                        Vector3 moveLead = Vector3.ClampMagnitude(baseMoveLead * moveScale, settings.combatMovementLeadMeters);
                        if (hasPrimaryActor)
                        {
                            float weight = state == CameraContextState.PlayerAttackFocus
                                ? settings.duelTargetWeight * 0.88f
                                : settings.duelTargetWeight;
                            Vector3 duelPull = ComputeScreenSpacePairOffset(
                                player.FocusPoint,
                                primaryActor.FocusPoint,
                                primaryActor.BodyRadius,
                                primaryActor.BodyHeight,
                                weight,
                                screenRight,
                                screenForward,
                                pitchDegrees,
                                effectiveHalfWidth,
                                effectiveHalfHeight,
                                settings);
                            Vector3 enemyVel = new Vector3(primaryActor.Velocity.x, 0f, primaryActor.Velocity.z);
                            float leadScale = state == CameraContextState.PlayerAttackFocus ? settings.attackStabilityFactor : 1f;
                            Vector3 enemyMotionLead = Vector3.ClampMagnitude(enemyVel * 0.14f, settings.duelMotionLeadMeters) * leadScale;
                            offset = Vector3.ClampMagnitude(moveLead + duelPull + enemyMotionLead, settings.maxTargetFramingPullMeters);
                        }
                        else
                        {
                            offset = moveLead;
                        }
                    }
                    break;

                case CameraContextState.MultiEnemyCombat:
                    {
                        Vector3 moveLead = Vector3.ClampMagnitude(baseMoveLead * 0.65f, settings.combatMovementLeadMeters);
                        if (hasPrimaryActor)
                        {
                            Vector3 primaryPull = ComputeScreenSpacePairOffset(
                                player.FocusPoint,
                                primaryActor.FocusPoint,
                                primaryActor.BodyRadius,
                                primaryActor.BodyHeight,
                                settings.multiEnemyPrimaryWeight,
                                screenRight,
                                screenForward,
                                pitchDegrees,
                                effectiveHalfWidth,
                                effectiveHalfHeight,
                                settings);

                            Vector3 flankSum = Vector3.zero;
                            float flankWeightSum = 0f;
                            float flankRadius = Mathf.Max(2f, settings.multiEnemyFlankRadius);
                            if (actors != null)
                            {
                                for (int i = 0; i < actors.Count; i++)
                                {
                                    if (i == selection.PrimaryIndex)
                                    {
                                        continue;
                                    }

                                    CameraCombatActorSnapshot other = actors[i];
                                    if (!other.IsActivelyEngaged)
                                    {
                                        continue;
                                    }

                                    Vector3 toOther = PlanarDelta(player.FocusPoint, other.FocusPoint);
                                    float d = toOther.magnitude;
                                    if (d > flankRadius)
                                    {
                                        continue;
                                    }

                                    float w = (1f - (d / flankRadius)) * (other.HasImminentThreat ? 1.5f : 1.0f);
                                    flankSum += toOther * w;
                                    flankWeightSum += w;
                                }
                            }

                            Vector3 flankPull = flankWeightSum > 0.001f
                                ? (flankSum / flankWeightSum) * settings.multiEnemyGroupWeight
                                : Vector3.zero;

                            offset = Vector3.ClampMagnitude(moveLead + primaryPull + flankPull, settings.maxTargetFramingPullMeters);
                        }
                        else
                        {
                            offset = moveLead;
                        }
                    }
                    break;

                case CameraContextState.ThreatDodgeResponse:
                    {
                        Vector3 threatPull = ComputeScreenSpacePairOffset(
                            player.FocusPoint,
                            activeThreatWorldPos,
                            hasPrimaryActor ? primaryActor.BodyRadius : 0.8f,
                            hasPrimaryActor ? primaryActor.BodyHeight : 2.2f,
                            settings.threatFocusWeight,
                            screenRight,
                            screenForward,
                            pitchDegrees,
                            effectiveHalfWidth,
                            effectiveHalfHeight,
                            settings);
                        float leadScale = player.IsDodging ? 0.25f : 0.45f;
                        Vector3 moveLead = Vector3.ClampMagnitude(baseMoveLead * leadScale, settings.combatMovementLeadMeters * 0.65f);
                        offset = Vector3.ClampMagnitude(threatPull + moveLead, settings.maxTargetFramingPullMeters);
                    }
                    break;

                case CameraContextState.Pursuit:
                    {
                        float pursuitScale = settings.explorationLookAheadMaxMeters > 0.01f
                            ? Mathf.Max(1f, settings.pursuitLookAheadMeters / settings.explorationLookAheadMaxMeters)
                            : 1f;
                        float pursuitCap = Mathf.Max(settings.pursuitLookAheadMeters, settings.sprintLookAheadMaxMeters);
                        Vector3 pursuitLead = Vector3.ClampMagnitude(baseMoveLead * pursuitScale, pursuitCap);
                        if (hasPrimaryActor)
                        {
                            Vector3 enemyBias = ComputeScreenSpacePairOffset(
                                player.FocusPoint,
                                primaryActor.FocusPoint,
                                primaryActor.BodyRadius,
                                primaryActor.BodyHeight,
                                settings.duelTargetWeight * 0.60f,
                                screenRight,
                                screenForward,
                                pitchDegrees,
                                effectiveHalfWidth,
                                effectiveHalfHeight,
                                settings) * 0.65f;
                            offset = Vector3.ClampMagnitude(pursuitLead + enemyBias, settings.maxTargetFramingPullMeters);
                        }
                        else
                        {
                            offset = pursuitLead;
                        }
                    }
                    break;

                case CameraContextState.Retreat:
                    {
                        // Prioritize forward escape visibility so obstacles ahead are clear, with a gentle rear threat bias
                        float retreatScale = settings.explorationLookAheadMaxMeters > 0.01f
                            ? Mathf.Max(1f, settings.retreatLookAheadMeters / settings.explorationLookAheadMaxMeters)
                            : 1f;
                        float retreatCap = Mathf.Max(settings.retreatLookAheadMeters, settings.sprintLookAheadMaxMeters);
                        Vector3 escapeLead = Vector3.ClampMagnitude(baseMoveLead * retreatScale, retreatCap);
                        Vector3 rearBias = Vector3.zero;
                        if (hasPrimaryActor)
                        {
                            Vector3 toPursuer = PlanarDelta(player.FocusPoint, primaryActor.FocusPoint);
                            float maxRearPull = Mathf.Min(
                                settings.maxTargetFramingPullMeters * 0.30f,
                                Mathf.Max(0.8f, escapeLead.magnitude * 0.45f));
                            rearBias = Vector3.ClampMagnitude(toPursuer * settings.retreatThreatWeight, maxRearPull);
                        }

                        offset = Vector3.ClampMagnitude(escapeLead + rearBias, settings.maxTargetFramingPullMeters);
                    }
                    break;
            }

            offset.y = 0f;
            return offset;
        }

        /// <summary>
        /// Computes a bounded multiplicative orthographic zoom factor (<c>&lt; 1</c> = slightly closer,
        /// <c>&gt; 1</c> = slightly wider) to keep both Niko and the primary combatant comfortably inside
        /// the screen-space margins without ever zooming out excessively.
        /// </summary>
        public static float ComputeContextualZoomMultiplier(
            CameraContextState state,
            in CameraPlayerSnapshot player,
            bool hasPrimaryActor,
            in CameraCombatActorSnapshot primaryActor,
            Vector3 anchorOffset,
            Vector3 screenRight,
            Vector3 screenForward,
            float pitchDegrees,
            float baseHalfWidth,
            float baseHalfHeight,
            CameraContextSettings settings)
        {
            if (settings == null || !settings.enableContextualZoom)
            {
                return 1f;
            }

            bool useManualLockTarget = player.HasManualLockOn && (hasPrimaryActor || player.ManualLockTarget != null);
            if (!useManualLockTarget &&
                (!hasPrimaryActor ||
                 state == CameraContextState.Exploration ||
                 state == CameraContextState.Disengaging))
            {
                return 1f;
            }

            Vector3 targetFocus = hasPrimaryActor ? primaryActor.FocusPoint : player.ManualLockFocusPoint;
            if (player.HasManualLockOn && !hasPrimaryActor && player.ManualLockFocusPoint == Vector3.zero && player.ManualLockTarget != null)
            {
                targetFocus = player.ManualLockTarget.position + Vector3.up * 1.5f;
            }
            float bodyRadius = hasPrimaryActor ? primaryActor.BodyRadius : 0.7f;
            float bodyHeight = hasPrimaryActor ? primaryActor.BodyHeight : 2.2f;

            float safeHalfW = Mathf.Max(0.5f, baseHalfWidth);
            float safeHalfH = Mathf.Max(0.5f, baseHalfHeight);
            float pitchRad = Mathf.Clamp(pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees) * Mathf.Deg2Rad;
            float tilt = Mathf.Max(0.15f, Mathf.Sin(pitchRad));
            float cosPitch = Mathf.Cos(pitchRad);

            float marginPad = Mathf.Clamp(settings.combatFramingPadding, 0.05f, 0.38f);
            float usableHalfW = safeHalfW * (1f - marginPad);
            float usableHalfH = safeHalfH * (1f - marginPad);

            const float playerPadX = 1.05f;
            const float playerPadY = 1.15f;
            float enemyPadX = Mathf.Max(0.8f, bodyRadius + 0.65f);
            float enemyPadY = Mathf.Max(1.0f, bodyHeight * 0.42f);

            // Evaluate whether both characters can fit inside available 1.0x screen coverage first (midpoint placement
            // within combatSafeExtentFraction) so the camera NEVER zooms out unnecessarily when screen space suffices.
            // Include vertical focus-height projection (deltaY * cosPitch) so elevated/top-edge targets are framed accurately.
            Vector3 toEnemy = PlanarDelta(player.FocusPoint, targetFocus);
            float absDx = Mathf.Abs(Vector3.Dot(toEnemy, screenRight));
            float screenUpSpan = (Vector3.Dot(toEnemy, screenForward) * tilt) + ((targetFocus.y - player.FocusPoint.y) * cosPitch);
            float absDy = Mathf.Abs(screenUpSpan);

            float bestShiftX = Mathf.Min(absDx * 0.5f, safeHalfW * settings.combatSafeExtentFraction);
            float bestShiftY = Mathf.Min(absDy * 0.5f, safeHalfH * settings.combatSafeExtentFraction);

            float optReqX = Mathf.Max(bestShiftX + playerPadX, (absDx - bestShiftX) + enemyPadX);
            float optReqY = Mathf.Max(bestShiftY + playerPadY, (absDy - bestShiftY) + enemyPadY);
            float neededMultiplier = Mathf.Max(optReqX / Mathf.Max(0.25f, usableHalfW), optReqY / Mathf.Max(0.25f, usableHalfH));

            if (state == CameraContextState.MultiEnemyCombat && !player.HasManualLockOn)
            {
                neededMultiplier = Mathf.Max(neededMultiplier, 1.06f);
            }
            else if (state == CameraContextState.DuelOneOnOne && !player.HasManualLockOn && neededMultiplier < 0.72f)
            {
                // Close-quarters unlocked 1v1 gets a subtle intimate composition without losing readability
                return Mathf.Clamp(settings.duelCloseZoomMultiplier, 0.85f, settings.maxCombatZoomOutMultiplier);
            }
            else if (neededMultiplier <= 1.0f)
            {
                // Both characters already fit cleanly within available screen coverage — avoid unnecessary zooming!
                return 1.0f;
            }

            return Mathf.Clamp(neededMultiplier, 1.0f, settings.maxCombatZoomOutMultiplier);
        }

        /// <summary>
        /// Computes an optional, deadzone-gated, non-fighting soft yaw goal when the player is NOT
        /// manually locked on and NOT manually orbiting.
        /// - During <see cref="CameraContextState.ThreatDodgeResponse"/>: nudges camera orientation by up to
        ///   <c>threatYawAssistMaxDeg</c> toward an off-axis or rear incoming attack.
        /// - During <see cref="CameraContextState.DuelOneOnOne"/> / <see cref="CameraContextState.EncounterAnticipation"/>:
        ///   only gently opens a three-quarter sightline when Niko and the opponent stack directly along the depth ray.
        /// </summary>
        public static bool TryComputeSoftYawAssist(
            CameraContextState state,
            float currentYawDegrees,
            in CameraPlayerSnapshot player,
            bool hasPrimaryActor,
            in CameraCombatActorSnapshot primaryActor,
            Vector3 activeThreatWorldPos,
            CameraContextSettings settings,
            out float goalYawDegrees,
            out float maxYawSpeedDegPerSec)
        {
            goalYawDegrees = currentYawDegrees;
            maxYawSpeedDegPerSec = 0f;

            if (settings == null || !settings.enableSoftYawAssist || player.HasManualLockOn)
            {
                return false;
            }

            if (state == CameraContextState.ThreatDodgeResponse)
            {
                Vector3 toThreat = PlanarDelta(player.Position, activeThreatWorldPos);
                if (toThreat.sqrMagnitude < 0.25f)
                {
                    return false;
                }

                float threatYaw = CameraOrbitMath.YawDegreesFromDirection(toThreat);
                float delta = Mathf.DeltaAngle(currentYawDegrees, threatYaw);
                if (Mathf.Abs(delta) < settings.threatYawDeadzoneDeg)
                {
                    return false;
                }

                // Bounded yaw reveal toward the threat so the player sees the incoming danger without whipping
                float clampedDelta = Mathf.Clamp(delta * 0.55f, -settings.threatYawAssistMaxDeg, settings.threatYawAssistMaxDeg);
                goalYawDegrees = currentYawDegrees + clampedDelta;
                maxYawSpeedDegPerSec = Mathf.Max(settings.softYawMaxSpeedDegPerSec * 1.4f, 20f);
                return true;
            }

            if (state == CameraContextState.DuelOneOnOne && hasPrimaryActor)
            {
                Vector3 toEnemy = PlanarDelta(player.Position, primaryActor.FocusPoint);
                if (toEnemy.sqrMagnitude < 2.25f)
                {
                    return false;
                }

                float enemyYaw = CameraOrbitMath.YawDegreesFromDirection(toEnemy);
                float deltaFront = Mathf.DeltaAngle(currentYawDegrees, enemyYaw);
                float deltaBack = Mathf.DeltaAngle(currentYawDegrees, enemyYaw + 180f);

                // Check whether Niko and the opponent are stacked nearly collinearly along the camera look ray
                bool stackedInFront = Mathf.Abs(deltaFront) < settings.duelDepthStackConeDeg;
                bool stackedBehind = Mathf.Abs(deltaBack) < settings.duelDepthStackConeDeg;
                if (!stackedInFront && !stackedBehind)
                {
                    return false;
                }

                float refDelta = stackedInFront ? deltaFront : deltaBack;
                float sideSign = Mathf.Abs(refDelta) > 1f ? Mathf.Sign(refDelta) : 1f;
                float targetDelta = sideSign * (settings.duelSideAngleBiasDeg - Mathf.Abs(refDelta));
                goalYawDegrees = currentYawDegrees - targetDelta;
                maxYawSpeedDegPerSec = state == CameraContextState.EncounterAnticipation
                    ? settings.softYawMaxSpeedDegPerSec * 0.65f
                    : settings.softYawMaxSpeedDegPerSec;
                return true;
            }

            return false;
        }

        private static Vector3 PlanarDelta(Vector3 from, Vector3 to)
        {
            return new Vector3(to.x - from.x, 0f, to.z - from.z);
        }
    }
}
