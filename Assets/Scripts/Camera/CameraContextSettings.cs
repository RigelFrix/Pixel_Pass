using System;
using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Inspector-editable tuning block for <see cref="CameraContextDirector"/>, embedded directly on
    /// <see cref="CameraRigSettings"/> so every scene preset (Island, Movement Gym, etc.) can tune
    /// contextual combat framing, threat awareness, bounded zoom, and soft-focus stability natively.
    /// </summary>
    [Serializable]
    public sealed class CameraContextSettings
    {
        [Header("Master Switch")]
        [Tooltip("Enables context-aware combat framing, threat dodge response, movement look-ahead, and bounded orthographic zoom.")]
        public bool enableContextDirector = true;

        [Header("Awareness, Hysteresis & Disengagement")]
        [Min(2f)]
        [Tooltip("Maximum planar distance (m) at which aware/engaged enemies influence contextual camera composition.")]
        public float awarenessRange = 28f;

        [Min(0.1f)]
        [Tooltip("Grace time (s) after enemies stop engaging before smoothly easing back to Exploration (prevents abrupt snaps).")]
        public float disengageGraceSec = 1.6f;

        [Min(0f)]
        [Tooltip("Minimum time (s) to hold the current primary focus enemy before switching to a non-imminent rival.")]
        public float targetSwitchCooldownSec = 0.65f;

        [Range(0f, 1f)]
        [Tooltip("Extra priority score a rival enemy must exceed over the current primary focus to steal focus.")]
        public float targetSwitchScoreMargin = 0.28f;

        [Header("Exploration, Pursuit & Retreat Look-Ahead")]
        [Min(0f)]
        [Tooltip("Primary forward movement look-ahead distance (m) during normal jogging/running.")]
        public float explorationLookAheadMaxMeters = 2.40f;

        [Min(0f)]
        [Tooltip("Extended forward look-ahead distance (m) when Niko reaches Evolved Sprint so obstacles ahead stay readable.")]
        public float sprintLookAheadMaxMeters = 3.60f;

        [Min(0f)]
        [Tooltip("Movement-direction framing lead (m) retained during unlocked combat/free-aim so movement stays the primary framing reference.")]
        public float combatMovementLeadMeters = 1.65f;

        [Min(0.1f)]
        [Tooltip("Minimum planar speed (m/s) before movement look-ahead begins blending in.")]
        public float explorationLookAheadMinSpeed = 1.5f;

        [Min(0.5f)]
        [Tooltip("Planar speed (m/s) at which normal running look-ahead reaches full strength.")]
        public float lookAheadFullSpeed = 8.2f;

        [Min(1.0f)]
        [Tooltip("Planar speed (m/s) at which Evolved Sprint look-ahead reaches full strength.")]
        public float sprintLookAheadSpeed = 10.5f;

        [Min(0f)]
        [Tooltip("Forward look-ahead distance (m) while actively pursuing an engaged enemy.")]
        public float pursuitLookAheadMeters = 2.80f;

        [Min(0f)]
        [Tooltip("Forward escape look-ahead distance (m) while sprinting away from a pursuing threat.")]
        public float retreatLookAheadMeters = 2.60f;

        [Range(0f, 0.45f)]
        [Tooltip("Residual pull toward a pursuing enemy during Retreat so rear danger stays readable without fighting escape.")]
        public float retreatThreatWeight = 0.18f;

        [Header("One-on-One & Multi-Enemy Framing")]
        [Range(0f, 0.55f)]
        [Tooltip("Focus blend weight toward the enemy during Encounter Anticipation (enemy just detected Niko).")]
        public float anticipationTargetWeight = 0.24f;

        [Range(0f, 0.60f)]
        [Tooltip("Focus blend weight toward the opponent in a One-on-One duel (keeps both characters composed naturally).")]
        public float duelTargetWeight = 0.36f;

        [Range(0f, 0.55f)]
        [Tooltip("Primary threat focus weight when fighting multiple enemies.")]
        public float multiEnemyPrimaryWeight = 0.34f;

        [Range(0f, 0.35f)]
        [Tooltip("Additional weight toward nearby flanking enemies (strictly radius-capped so distant enemies never shrink the frame).")]
        public float multiEnemyGroupWeight = 0.14f;

        [Min(2f)]
        [Tooltip("Planar radius (m) around Niko within which secondary enemies contribute to multi-enemy awareness framing.")]
        public float multiEnemyFlankRadius = 11f;

        [Min(0.5f)]
        [Tooltip("Hard ceiling (m) on how far contextual enemy framing can pull the anchor away from Niko when using available screen coverage.")]
        public float maxTargetFramingPullMeters = 10.5f;

        [Range(0.35f, 0.80f)]
        [Tooltip("Maximum comfortable fraction of visible half-extents Niko may occupy from screen center during encounter/combat framing before falling back to orthographic zoom-out.")]
        public float combatSafeExtentFraction = 0.66f;

        [Min(0f)]
        [Tooltip("Minimum time (s) spent expanding screen-space framing when an enemy outside comfortable coverage detects Niko before transitioning into Free-Aim.")]
        public float encounterPrepMinSec = 0.30f;

        [Min(0.1f)]
        [Tooltip("Maximum time (s) spent in encounter framing preparation before decisively transitioning into Free-Aim.")]
        public float encounterPrepMaxSec = 0.85f;

        [Min(0.5f)]
        [Tooltip("Exponential damping rate (1/s) transitioning keep-in-frame screen coverage between exploration and combat.")]
        public float safeExtentResponsiveness = 3.2f;

        [Range(0f, 1.5f)]
        [Tooltip("Subtle world-meter lead applied in the shared movement direction of Niko + opponent during a duel.")]
        public float duelMotionLeadMeters = 0.25f;

        [Header("Bounded Orthographic Framing Zoom")]
        [Tooltip("Gently adjusts orthographic framing via CameraZoomController during combat while strictly preserving user scroll control.")]
        public bool enableContextualZoom = true;

        [Range(0.05f, 0.38f)]
        [Tooltip("Target screen-edge margin fraction kept around Niko and the primary opponent when sizing combat framing.")]
        public float combatFramingPadding = 0.18f;

        [Range(0.85f, 1.05f)]
        [Tooltip("Subtle intimate framing multiplier when fighting close-quarters in a 1v1 duel (< 1 zooms slightly closer).")]
        public float duelCloseZoomMultiplier = 0.98f;

        [Range(1.0f, 1.65f)]
        [Tooltip("Hard cap on automatic combat zoom-out so wide separations stay accommodated without making Niko too small.")]
        public float maxCombatZoomOutMultiplier = 1.42f;

        [Min(0.1f)]
        [Tooltip("Exponential damping rate for contextual orthographic zoom adjustments.")]
        public float contextZoomResponsiveness = 1.6f;

        [Header("Threat-Aware Dodge Response")]
        [Range(0f, 0.60f)]
        [Tooltip("Temporary focus pull toward the incoming attack source when Niko dodges a threat.")]
        public float threatFocusWeight = 0.34f;

        [Range(0f, 70f)]
        [Tooltip("Maximum temporary yaw assist (deg) nudging camera orientation toward an off-axis or rear incoming attack during dodge.")]
        public float threatYawAssistMaxDeg = 22f;

        [Range(5f, 60f)]
        [Tooltip("Minimum angle (deg) from camera forward before a dodge threat requests a yaw orientation assist.")]
        public float threatYawDeadzoneDeg = 42f;

        [Min(0.1f)]
        [Tooltip("Duration (s) the threat-response focus/yaw holds after a dodge threat before smoothly returning.")]
        public float threatResponseHoldSec = 0.55f;

        [Min(0.5f)]
        [Tooltip("Responsiveness (1/s) while pivoting focus into an urgent dodge threat.")]
        public float threatResponseResponsiveness = 3.0f;

        [Header("Soft Focus Yaw & Attack Stability")]
        [Tooltip("Opt-in legacy soft yaw assist while unlocked. Disabled by default so manual RMB orientation is strictly preserved outside Manual Lock-On.")]
        public bool enableSoftYawAssist = false;

        [Range(0f, 90f)]
        [Tooltip("Maximum angular speed (deg/s) for non-locked soft yaw assist so WASD never feels hijacked.")]
        public float softYawMaxSpeedDegPerSec = 14f;

        [Range(0f, 40f)]
        [Tooltip("When Niko and a 1v1 opponent line up within this angle (deg) of camera depth, gently opens a three-quarter sightline.")]
        public float duelDepthStackConeDeg = 15f;

        [Range(10f, 55f)]
        [Tooltip("Target off-axis three-quarter viewing angle (deg) used to unstack overlapping 1v1 silhouettes.")]
        public float duelSideAngleBiasDeg = 24f;

        [Min(0f)]
        [Tooltip("Seconds after manual RMB/gamepad camera orbit during which soft yaw assist yields completely to the player.")]
        public float playerOrbitYieldSec = 1.5f;

        [Range(0.05f, 1f)]
        [Tooltip("Damping scale applied during fast player attacks/combos to eliminate jitter and keep strikes readable.")]
        public float attackStabilityFactor = 0.30f;

        [Header("General Damping")]
        [Min(0.5f)]
        [Tooltip("Exponential damping rate (1/s) for contextual focus offset transitions.")]
        public float focusOffsetResponsiveness = 2.8f;

        [HideInInspector]
        [SerializeField] private bool serializedInitialized = true;

        public void EnsureDefaultsIfUninitialized()
        {
            if (serializedInitialized && awarenessRange > 0.1f)
            {
                if (combatSafeExtentFraction <= 0.01f)
                {
                    CameraContextSettings defs = new CameraContextSettings();
                    combatSafeExtentFraction = defs.combatSafeExtentFraction;
                    encounterPrepMinSec = defs.encounterPrepMinSec;
                    encounterPrepMaxSec = defs.encounterPrepMaxSec;
                    safeExtentResponsiveness = defs.safeExtentResponsiveness;
                }
                if (sprintLookAheadMaxMeters <= 0.01f)
                {
                    CameraContextSettings defs = new CameraContextSettings();
                    sprintLookAheadMaxMeters = defs.sprintLookAheadMaxMeters;
                    combatMovementLeadMeters = defs.combatMovementLeadMeters;
                    sprintLookAheadSpeed = defs.sprintLookAheadSpeed;
                    enableSoftYawAssist = defs.enableSoftYawAssist;
                }
                Validate();
                return;
            }

            CameraContextSettings defaults = new CameraContextSettings();
            enableContextDirector = defaults.enableContextDirector;
            awarenessRange = defaults.awarenessRange;
            disengageGraceSec = defaults.disengageGraceSec;
            targetSwitchCooldownSec = defaults.targetSwitchCooldownSec;
            targetSwitchScoreMargin = defaults.targetSwitchScoreMargin;
            explorationLookAheadMaxMeters = defaults.explorationLookAheadMaxMeters;
            sprintLookAheadMaxMeters = defaults.sprintLookAheadMaxMeters;
            combatMovementLeadMeters = defaults.combatMovementLeadMeters;
            explorationLookAheadMinSpeed = defaults.explorationLookAheadMinSpeed;
            lookAheadFullSpeed = defaults.lookAheadFullSpeed;
            sprintLookAheadSpeed = defaults.sprintLookAheadSpeed;
            pursuitLookAheadMeters = defaults.pursuitLookAheadMeters;
            retreatLookAheadMeters = defaults.retreatLookAheadMeters;
            retreatThreatWeight = defaults.retreatThreatWeight;
            anticipationTargetWeight = defaults.anticipationTargetWeight;
            duelTargetWeight = defaults.duelTargetWeight;
            multiEnemyPrimaryWeight = defaults.multiEnemyPrimaryWeight;
            multiEnemyGroupWeight = defaults.multiEnemyGroupWeight;
            multiEnemyFlankRadius = defaults.multiEnemyFlankRadius;
            maxTargetFramingPullMeters = defaults.maxTargetFramingPullMeters;
            combatSafeExtentFraction = defaults.combatSafeExtentFraction;
            encounterPrepMinSec = defaults.encounterPrepMinSec;
            encounterPrepMaxSec = defaults.encounterPrepMaxSec;
            safeExtentResponsiveness = defaults.safeExtentResponsiveness;
            duelMotionLeadMeters = defaults.duelMotionLeadMeters;
            enableContextualZoom = defaults.enableContextualZoom;
            combatFramingPadding = defaults.combatFramingPadding;
            duelCloseZoomMultiplier = defaults.duelCloseZoomMultiplier;
            maxCombatZoomOutMultiplier = defaults.maxCombatZoomOutMultiplier;
            contextZoomResponsiveness = defaults.contextZoomResponsiveness;
            threatFocusWeight = defaults.threatFocusWeight;
            threatYawAssistMaxDeg = defaults.threatYawAssistMaxDeg;
            threatYawDeadzoneDeg = defaults.threatYawDeadzoneDeg;
            threatResponseHoldSec = defaults.threatResponseHoldSec;
            threatResponseResponsiveness = defaults.threatResponseResponsiveness;
            enableSoftYawAssist = defaults.enableSoftYawAssist;
            softYawMaxSpeedDegPerSec = defaults.softYawMaxSpeedDegPerSec;
            duelDepthStackConeDeg = defaults.duelDepthStackConeDeg;
            duelSideAngleBiasDeg = defaults.duelSideAngleBiasDeg;
            playerOrbitYieldSec = defaults.playerOrbitYieldSec;
            attackStabilityFactor = defaults.attackStabilityFactor;
            focusOffsetResponsiveness = defaults.focusOffsetResponsiveness;
            serializedInitialized = true;
            Validate();
        }

        public void Validate()
        {
            awarenessRange = Mathf.Max(2f, awarenessRange);
            disengageGraceSec = Mathf.Max(0.1f, disengageGraceSec);
            targetSwitchCooldownSec = Mathf.Max(0f, targetSwitchCooldownSec);
            targetSwitchScoreMargin = Mathf.Clamp01(targetSwitchScoreMargin);
            explorationLookAheadMaxMeters = Mathf.Max(0f, explorationLookAheadMaxMeters);
            sprintLookAheadMaxMeters = Mathf.Max(explorationLookAheadMaxMeters, sprintLookAheadMaxMeters);
            combatMovementLeadMeters = Mathf.Max(0f, combatMovementLeadMeters);
            explorationLookAheadMinSpeed = Mathf.Max(0.1f, explorationLookAheadMinSpeed);
            lookAheadFullSpeed = Mathf.Max(explorationLookAheadMinSpeed + 0.25f, lookAheadFullSpeed);
            sprintLookAheadSpeed = Mathf.Max(lookAheadFullSpeed + 0.25f, sprintLookAheadSpeed);
            pursuitLookAheadMeters = Mathf.Max(0f, pursuitLookAheadMeters);
            retreatLookAheadMeters = Mathf.Max(0f, retreatLookAheadMeters);
            retreatThreatWeight = Mathf.Clamp(retreatThreatWeight, 0f, 0.45f);
            anticipationTargetWeight = Mathf.Clamp(anticipationTargetWeight, 0f, 0.55f);
            duelTargetWeight = Mathf.Clamp(duelTargetWeight, 0f, 0.60f);
            multiEnemyPrimaryWeight = Mathf.Clamp(multiEnemyPrimaryWeight, 0f, 0.55f);
            multiEnemyGroupWeight = Mathf.Clamp(multiEnemyGroupWeight, 0f, 0.35f);
            multiEnemyFlankRadius = Mathf.Max(2f, multiEnemyFlankRadius);
            maxTargetFramingPullMeters = Mathf.Max(0.5f, maxTargetFramingPullMeters);
            combatSafeExtentFraction = Mathf.Clamp(combatSafeExtentFraction, 0.35f, 0.80f);
            encounterPrepMinSec = Mathf.Max(0f, encounterPrepMinSec);
            encounterPrepMaxSec = Mathf.Max(encounterPrepMinSec + 0.05f, encounterPrepMaxSec);
            safeExtentResponsiveness = Mathf.Max(0.5f, safeExtentResponsiveness);
            duelMotionLeadMeters = Mathf.Clamp(duelMotionLeadMeters, 0f, 1.5f);
            combatFramingPadding = Mathf.Clamp(combatFramingPadding, 0.05f, 0.38f);
            duelCloseZoomMultiplier = Mathf.Clamp(duelCloseZoomMultiplier, 0.85f, 1.05f);
            maxCombatZoomOutMultiplier = Mathf.Clamp(maxCombatZoomOutMultiplier, 1.0f, 1.65f);
            contextZoomResponsiveness = Mathf.Max(0.1f, contextZoomResponsiveness);
            threatFocusWeight = Mathf.Clamp(threatFocusWeight, 0f, 0.60f);
            threatYawAssistMaxDeg = Mathf.Clamp(threatYawAssistMaxDeg, 0f, 70f);
            threatYawDeadzoneDeg = Mathf.Clamp(threatYawDeadzoneDeg, 5f, 60f);
            threatResponseHoldSec = Mathf.Max(0.1f, threatResponseHoldSec);
            threatResponseResponsiveness = Mathf.Max(0.5f, threatResponseResponsiveness);
            softYawMaxSpeedDegPerSec = Mathf.Clamp(softYawMaxSpeedDegPerSec, 0f, 90f);
            duelDepthStackConeDeg = Mathf.Clamp(duelDepthStackConeDeg, 0f, 40f);
            duelSideAngleBiasDeg = Mathf.Clamp(duelSideAngleBiasDeg, 10f, 55f);
            playerOrbitYieldSec = Mathf.Max(0f, playerOrbitYieldSec);
            attackStabilityFactor = Mathf.Clamp(attackStabilityFactor, 0.05f, 1f);
            focusOffsetResponsiveness = Mathf.Max(0.5f, focusOffsetResponsiveness);
        }
    }
}
