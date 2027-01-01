using System;
using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;

namespace EtherealStar.Npc
{
    public enum NpcCombatPhase
    {
        None = 0,
        Anticipation = 1,
        Active = 2,
        Recovery = 3,
        Flinch = 4,
        HeavyStagger = 5,
        DeflectedRecoil = 6
    }

    /// <summary>
    /// Executes single-hit and multi-hit chained Soulslike attacks &amp; special abilities with
    /// animation-synchronized phase timing, live Right/Left/Dual weapon blade sweeps, per-hit
    /// precision Perfect Dodge &amp; Sekiro Deflection resolution, poise tracking, and decisive recoil/stagger interruptions.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(156)]
    [AddComponentMenu("Ethereal Star/NPC/Humanoid NPC Combat Executor")]
    public sealed class HumanoidNpcCombatExecutor : MonoBehaviour, ICombatDeflectableAttacker
    {
        [SerializeField] private HumanoidNpcCombatConfig config;
        [SerializeField] private HumanoidNpcMotor motor;
        [SerializeField] private HumanoidNpcAnimationDriver animationDriver;
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private SwordSlashVfx swordSlashVfx;
        [SerializeField] private HitConfirmedSlashVfx hitSlashVfx;
        [SerializeField] private NpcAttackMotionBlurVfx motionBlurVfx;
        [SerializeField] private CombatSpeedLinesVfx speedLinesVfx;
        [SerializeField] private BlitzGroundBreakVfx blitzGroundBreakVfx;
        [SerializeField] private WindMove1Runner windThrustVfx;
        [SerializeField] private RadialWindWaveRunner radialWindWaveVfx;
        [SerializeField] private SpeedBlitzSmearDriver speedBlitzSmear;

        [Header("Collision Validation & Debug")]
        [Tooltip("Development-only fallback when no equipped blade or target hurtbox/collider is present. OFF by default so production combat fails closed.")]
        [SerializeField] private bool allowDevProximityFallback = false;
        [Tooltip("Optional temporary collision debug visualization (previous/current blade, swept volume, hurtboxes/colliders, contact/normal, near misses). Disabled by default.")]
        [SerializeField] private bool debugCollisionVisualization = false;

        private readonly Dictionary<string, float> cooldownRemainingByAttack = new(12);
        private readonly List<NpcHitWindow> runtimeWindows = new(4);
        private readonly bool[] windowResolvedFlags = new bool[8];
        private readonly bool[] windowSlashFiredFlags = new bool[8];
        private readonly int[] windowAttackIds = new int[8];
        private readonly HashSet<int> hitTargetIdsThisWindow = new();
        private readonly BladeCollisionDebugTrace debugTrace = new();

        private NpcAttackDefinition activeAttack;
        private NpcCombatPhase phase = NpcCombatPhase.None;
        private float phaseTimerSec;
        private float actionElapsedSec;
        private float prevCurveSample;
        private int nextAttackInstanceId = 1;
        private int currentHitWindowIndex = -1;
        private bool hasPrevRightBlade;
        private Vector3 prevRightBaseWS;
        private Vector3 prevRightTipWS;
        private bool hasPrevLeftBlade;
        private Vector3 prevLeftBaseWS;
        private Vector3 prevLeftTipWS;
        private Vector3 lockedAttackDir = Vector3.forward;
        private int activeAttackForcedTurnSign;
        private bool slashVfxFiredThisAttack;
        private bool windThrustVfxFiredThisAttack;
        private bool windThrustLaunchShakeFiredThisAttack;
        private bool takeoffRadialWindFiredThisAttack;
        private bool landingRadialWindFiredThisAttack;
        private bool speedBlitzSmearStartedThisAttack;
        private bool speedBlitzSmearEndedThisAttack;
        private bool pendingLateUpdateHitEval;
        private int pendingLateHitWindowIdx = -1;
        private Transform pendingLateHitTarget;
        private int totalConfirmedHits;

        // Poise & hit-reaction state
        private float currentPoise = 1f;
        private float poiseRegenCooldownSec;
        private float staggerRemainingSec;
        private string lastOutcome = string.Empty;

        // Cached target combat components
        private Transform cachedTarget;
        private CharacterHitboxes targetHitboxes;
        private Collider[] targetColliders;
        private CharacterLocomotionController targetLocomotion;
        private ICombatDeflectableReceiver targetDeflectReceiver;
        private ICombatTarget targetCombatEntity;
        private ICombatImpactReceiver targetImpactReceiver;

        public event Action<NpcAttackDefinition, Vector3, string> OnAttackResolved;
        public event Action<CombatHitResult> OnHitConfirmed;

        public NpcCombatPhase Phase => phase;
        public NpcAttackDefinition ActiveAttack => activeAttack;
        public bool IsBusy => phase != NpcCombatPhase.None;
        public bool IsAttacking => phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery;
        public bool IsStaggered => phase == NpcCombatPhase.Flinch || phase == NpcCombatPhase.HeavyStagger || phase == NpcCombatPhase.DeflectedRecoil;
        public int ActiveAttackInstanceId => currentHitWindowIndex >= 0 && currentHitWindowIndex < windowAttackIds.Length
            ? windowAttackIds[currentHitWindowIndex]
            : (nextAttackInstanceId - 1);
        public int ActiveHitWindowIndex => currentHitWindowIndex;
        public int HitWindowCount => runtimeWindows.Count;
        public string LastOutcome => lastOutcome;
        public float CurrentPoise => currentPoise;
        public int TotalConfirmedHits => totalConfirmedHits;
        public bool AllowDevProximityFallback { get => allowDevProximityFallback; set => allowDevProximityFallback = value; }
        public bool DebugCollisionVisualization { get => debugCollisionVisualization; set => debugCollisionVisualization = value; }

        public float NormalizedActionProgress01 =>
            activeAttack != null ? Mathf.Clamp01(actionElapsedSec / activeAttack.TotalDuration) : 0f;

        public float NormalizedPhaseProgress01
        {
            get
            {
                if (activeAttack == null)
                {
                    float dur = Mathf.Max(0.1f, phaseTimerSec + Mathf.Max(0f, staggerRemainingSec));
                    return Mathf.Clamp01(phaseTimerSec / dur);
                }
                return NormalizedActionProgress01;
            }
        }

        public void Configure(
            HumanoidNpcCombatConfig combatConfig,
            HumanoidNpcMotor npcMotor,
            HumanoidNpcAnimationDriver animDriver,
            HumanoidWeaponMount mount,
            SwordSlashVfx slashVfx = null,
            HitConfirmedSlashVfx confirmedHitSlashVfx = null,
            NpcAttackMotionBlurVfx attackMotionBlurVfx = null,
            CombatSpeedLinesVfx attackSpeedLinesVfx = null,
            BlitzGroundBreakVfx groundBreakVfx = null,
            WindMove1Runner piercingWindThrustVfx = null,
            RadialWindWaveRunner radialWindVfx = null,
            SpeedBlitzSmearDriver blitzSmearVfx = null)
        {
            if (combatConfig != null) config = combatConfig;
            if (npcMotor != null) motor = npcMotor;
            if (animDriver != null) animationDriver = animDriver;
            if (mount != null) weaponMount = mount;
            if (slashVfx != null) swordSlashVfx = slashVfx;
            if (confirmedHitSlashVfx != null) hitSlashVfx = confirmedHitSlashVfx;
            if (attackMotionBlurVfx != null) motionBlurVfx = attackMotionBlurVfx;
            if (attackSpeedLinesVfx != null) speedLinesVfx = attackSpeedLinesVfx;
            if (groundBreakVfx != null) blitzGroundBreakVfx = groundBreakVfx;
            if (piercingWindThrustVfx != null) windThrustVfx = piercingWindThrustVfx;
            if (radialWindVfx != null) radialWindWaveVfx = radialWindVfx;
            if (blitzSmearVfx != null) speedBlitzSmear = blitzSmearVfx;
            ResetPoise();
        }

        private void Awake()
        {
            if (motor == null) motor = GetComponent<HumanoidNpcMotor>();
            if (animationDriver == null) animationDriver = GetComponent<HumanoidNpcAnimationDriver>();
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            if (motionBlurVfx == null) motionBlurVfx = GetComponent<NpcAttackMotionBlurVfx>();
            if (speedLinesVfx == null) speedLinesVfx = GetComponent<CombatSpeedLinesVfx>();
            if (blitzGroundBreakVfx == null) blitzGroundBreakVfx = GetComponent<BlitzGroundBreakVfx>();
            if (windThrustVfx == null) windThrustVfx = GetComponentInChildren<WindMove1Runner>(true);
            if (radialWindWaveVfx == null) radialWindWaveVfx = GetComponentInChildren<RadialWindWaveRunner>(true);
            if (speedBlitzSmear == null) speedBlitzSmear = GetComponentInChildren<SpeedBlitzSmearDriver>(true);
            ResetPoise();
        }

        private void OnDisable()
        {
            speedBlitzSmear?.ResetImmediate();
            speedBlitzSmearStartedThisAttack = false;
            speedBlitzSmearEndedThisAttack = false;
        }

        private void LateUpdate()
        {
            if (pendingLateUpdateHitEval)
            {
                pendingLateUpdateHitEval = false;
                int winIdx = pendingLateHitWindowIdx;
                Transform target = pendingLateHitTarget;
                pendingLateHitWindowIdx = -1;
                pendingLateHitTarget = null;

                if (activeAttack != null &&
                    phase == NpcCombatPhase.Active &&
                    winIdx >= 0 &&
                    winIdx < runtimeWindows.Count &&
                    !windowResolvedFlags[winIdx] &&
                    target != null)
                {
                    EvaluateActiveWindowHit(winIdx, runtimeWindows[winIdx], target);
                }
            }

            StepAttackPresentationVfx(Time.deltaTime);

            if (debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled)
            {
                debugTrace.DrawRuntimeDebugLines(Time.time);
                if (targetHitboxes != null && targetHitboxes.HasReadySegments)
                {
                    targetHitboxes.DrawHurtboxesDebugLines(new Color(0.15f, 0.85f, 0.78f, 0.75f));
                }
            }
        }

        private void OnDrawGizmos()
        {
            if (debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled)
            {
                debugTrace.DrawGizmos(Application.isPlaying ? Time.time : 0f);
            }
        }

        public void ResetPoise()
        {
            currentPoise = config != null && config.hitReaction != null ? config.hitReaction.poiseMax : 1f;
            poiseRegenCooldownSec = 0f;
        }

        public bool IsAttackOffCooldown(NpcAttackDefinition attack)
        {
            if (attack == null || string.IsNullOrEmpty(attack.attackId)) return false;
            return !cooldownRemainingByAttack.TryGetValue(attack.attackId, out float rem) || rem <= 0f;
        }

        public bool TryStartAttack(NpcAttackDefinition attack, Transform target)
        {
            if (attack == null || IsBusy) return false;

            activeAttack = attack;
            phase = NpcCombatPhase.Anticipation;
            phaseTimerSec = 0f;
            actionElapsedSec = 0f;
            prevCurveSample = attack.displacementCurve != null ? attack.displacementCurve.Evaluate(0f) : 0f;
            currentHitWindowIndex = -1;
            hasPrevRightBlade = false;
            hasPrevLeftBlade = false;
            slashVfxFiredThisAttack = false;
            windThrustVfxFiredThisAttack = false;
            windThrustLaunchShakeFiredThisAttack = false;
            takeoffRadialWindFiredThisAttack = false;
            landingRadialWindFiredThisAttack = false;
            speedBlitzSmearStartedThisAttack = false;
            speedBlitzSmearEndedThisAttack = false;
            pendingLateUpdateHitEval = false;
            pendingLateHitWindowIdx = -1;
            pendingLateHitTarget = null;
            hitTargetIdsThisWindow.Clear();

            BuildRuntimeHitWindows(attack);

            Vector3 dir = transform.forward;
            activeAttackForcedTurnSign = 0;
            if (target != null)
            {
                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f)
                {
                    dir = toTarget.normalized;
                    if (attack.preferClockwiseTurnOnDirectRear && Vector3.Angle(transform.forward, dir) >= 145f)
                    {
                        activeAttackForcedTurnSign = 1;
                    }
                }
            }
            lockedAttackDir = dir;

            if (!string.IsNullOrEmpty(attack.attackId) && attack.cooldownSec > 0f)
            {
                cooldownRemainingByAttack[attack.attackId] = attack.cooldownSec;
            }

            motor?.SetAuthority(NpcMovementAuthority.ActionDriven);
            motor?.ClearPendingRootMotion();
            motionBlurVfx?.ResetMotionBlur(clearActiveGhosts: false);
            speedLinesVfx?.ResetEmission(clearActiveLines: false);
            blitzGroundBreakVfx?.EndActiveBlitz();
            speedBlitzSmear?.ResetImmediate();
            animationDriver?.SetCombatActionPresentation(phase, activeAttack, 0f, 0f);

            DevLog.Action("NpcCombat", "AttackStart",
                $"npc={name} attack={attack.attackId} style={attack.handlingStyle} hits={runtimeWindows.Count} special={attack.isSpecialAbility}");
            return true;
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;
            float resistance = hr != null ? Mathf.Clamp01(hr.resistance) : 0.14f;
            float kbBase = hr != null ? hr.knockbackDistanceBase : 2.7f;
            float kbDecay = hr != null ? hr.knockbackDecay : 5.4f;
            float flinchDur = hr != null ? hr.lightFlinchSec : 0.34f;
            float heavyDur = hr != null ? hr.heavyStaggerSec : 0.92f;
            bool heavyAlwaysStaggers = hr == null || hr.heavyImpactAlwaysStaggers;

            Vector3 dir = hit.ImpactDirection.sqrMagnitude > 1e-4f ? hit.ImpactDirection : -transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = -transform.forward;
            dir.Normalize();

            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.45f, 1.85f);
            float effectiveScale = (1f - resistance) * impulse;
            float pushSpeed = Mathf.Clamp(kbBase * kbDecay * effectiveScale, 0f, 20f);

            currentPoise = Mathf.Max(0f, currentPoise - effectiveScale * 0.72f);
            poiseRegenCooldownSec = hr != null ? hr.poiseRegenDelaySec : 2.6f;

            bool triggerHeavyStagger =
                (hit.ForceHeavyStaggerOverride && heavyAlwaysStaggers) ||
                impulse >= 1.15f ||
                currentPoise <= 0.001f;

            if (triggerHeavyStagger)
            {
                InterruptIntoStagger(NpcCombatPhase.HeavyStagger, heavyDur, dir * pushSpeed);
                ResetPoise();
            }
            else if (phase != NpcCombatPhase.Active)
            {
                InterruptIntoStagger(NpcCombatPhase.Flinch, flinchDur, dir * (pushSpeed * 0.55f));
            }
            else
            {
                motor?.ApplyKnockbackVelocity(dir * (pushSpeed * 0.25f));
            }

            float recoilW = Mathf.Clamp01(0.62f * effectiveScale + 0.30f);
            animationDriver?.TriggerImpactRecoil(dir, effectiveScale, triggerHeavyStagger);

            DevLog.Action("NpcCombat", "ImpactReceived", $"npc={name} heavy={triggerHeavyStagger} push={pushSpeed:F2} phase={phase}");

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = pushSpeed,
                RecoilWeight01 = recoilW,
                Resistance01 = resistance,
                TargetVelocityAfterHit = motor != null ? motor.KnockbackVelocity : dir * pushSpeed
            };
        }

        public void StepCombat(float dt, Transform target, bool deferBladeEvaluationToLateUpdate = false)
        {
            if (dt <= 0f) return;

            TickCooldowns(dt);
            TickPoiseRegen(dt);

            if (phase == NpcCombatPhase.None)
            {
                animationDriver?.SetCombatActionPresentation(NpcCombatPhase.None, null, 0f, 0f);
                return;
            }

            if (phase == NpcCombatPhase.Flinch || phase == NpcCombatPhase.HeavyStagger || phase == NpcCombatPhase.DeflectedRecoil)
            {
                StepStaggerPhase(dt);
                return;
            }

            if (activeAttack == null)
            {
                ExitActionToNone();
                return;
            }

            StepAttackAction(dt, target, deferBladeEvaluationToLateUpdate);
        }

        public void OnAttackDeflected(in DeflectionReactionPayload reaction)
        {
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;

            Vector3 pushDir = reaction.DeflectPushDirection;
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude < 1e-4f) pushDir = -transform.forward;
            pushDir.Normalize();

            float postureDmg = Mathf.Max(0.15f, reaction.PostureDamage);
            currentPoise = Mathf.Max(0f, currentPoise - postureDmg);
            poiseRegenCooldownSec = hr != null ? hr.poiseRegenDelaySec : 2.6f;

            bool postureBroken = currentPoise <= 0.001f;
            float recoilDur = postureBroken || reaction.IsHeavyDeflect ? 1.06f : 0.90f;
            float pushSpd = Mathf.Clamp(reaction.PushbackSpeed > 0.01f ? reaction.PushbackSpeed : 4.2f, 1.5f, 14f);
            if (postureBroken)
            {
                pushSpd *= 1.25f;
                ResetPoise();
            }

            // Decisively interrupt the deflected swing into full-body Npc_DeflectedRecoil!
            InterruptIntoStagger(NpcCombatPhase.DeflectedRecoil, recoilDur, pushDir * pushSpd);
            animationDriver?.TriggerImpactRecoil(pushDir, reaction.IsHeavyDeflect || postureBroken ? 1.10f : 0.72f, heavyStagger: postureBroken);

            DevLog.Action("NpcCombat", "DeflectedRecoil",
                $"npc={name} heavy={reaction.IsHeavyDeflect} postureBroken={postureBroken} push={pushSpd:F2} dur={recoilDur:F2}");
        }

        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            threat = default;
            if (activeAttack == null || runtimeWindows.Count == 0) return false;
            if (phase == NpcCombatPhase.None || IsStaggered) return false;

            float distSq = (playerPos - transform.position).sqrMagnitude;
            float rangeLimit = Mathf.Min(maxThreatRange, Mathf.Max(activeAttack.maxRange + 2.0f, 5.5f));
            if (distSq > rangeLimit * rangeLimit) return false;

            float norm = NormalizedActionProgress01;

            for (int i = 0; i < runtimeWindows.Count; i++)
            {
                if (windowResolvedFlags[i]) continue;
                NpcHitWindow w = runtimeWindows[i];
                float winStart = Mathf.Max(0f, w.startNorm01 - w.dodgeLeadNorm01);
                if (norm < winStart || norm > w.endNorm01) continue;

                Vector3 threatPos = ComputeThreatWorldPosition(w.hitHand);
                threat = new DodgeThreatInfo
                {
                    AttackId = windowAttackIds[i],
                    ThreatWorldPos = threatPos,
                    PreferMirrorDodge = w.preferMirrorDodge,
                    RequiresDisplacement = w.requiresDodgeDisplacement,
                    WindowProgress01 = Mathf.InverseLerp(winStart, w.endNorm01, norm)
                };
                return true;
            }

            return false;
        }

        public void NotifyAttackDodged(int attackId)
        {
            if (activeAttack == null) return;
            for (int i = 0; i < runtimeWindows.Count; i++)
            {
                if (windowAttackIds[i] == attackId && !windowResolvedFlags[i])
                {
                    windowResolvedFlags[i] = true;
                    lastOutcome = "PERFECT DODGE";
                    DevLog.Action("NpcCombat", "AttackDodged", $"npc={name} id={attackId} attack={activeAttack.attackId} hitIdx={i}");
                    return;
                }
            }
        }

        private void BuildRuntimeHitWindows(NpcAttackDefinition attack)
        {
            runtimeWindows.Clear();
            if (attack.hitWindows != null && attack.hitWindows.Count > 0)
            {
                int count = Mathf.Min(attack.hitWindows.Count, windowResolvedFlags.Length);
                for (int i = 0; i < count; i++)
                {
                    runtimeWindows.Add(attack.hitWindows[i]);
                    windowResolvedFlags[i] = false;
                    windowSlashFiredFlags[i] = false;
                    windowAttackIds[i] = nextAttackInstanceId++;
                }
            }
            else
            {
                float total = attack.TotalDuration;
                float sNorm = Mathf.Clamp01(attack.anticipationSec / total);
                float eNorm = Mathf.Clamp01((attack.anticipationSec + attack.activeSec) / total);
                float leadNorm = Mathf.Clamp(attack.dodgeWindowLeadSec / total, 0.04f, 0.35f);
                runtimeWindows.Add(new NpcHitWindow
                {
                    startNorm01 = sNorm,
                    endNorm01 = Mathf.Max(sNorm + 0.05f, eNorm),
                    dodgeLeadNorm01 = leadNorm,
                    hitHand = NpcHitHand.RightHand,
                    hitRadiusScale = 1.0f,
                    cameraHitShake = attack.cameraHitShake,
                    requiresDodgeDisplacement = attack.requiresDodgeDisplacement,
                    preferMirrorDodge = attack.preferMirrorDodge
                });
                windowResolvedFlags[0] = false;
                windowSlashFiredFlags[0] = false;
                windowAttackIds[0] = nextAttackInstanceId++;
            }
        }

        private void InterruptIntoStagger(NpcCombatPhase staggerPhase, float durationSec, Vector3 knockbackVel)
        {
            activeAttack = null;
            runtimeWindows.Clear();
            currentHitWindowIndex = -1;
            phase = staggerPhase;
            phaseTimerSec = 0f;
            staggerRemainingSec = Mathf.Max(0.12f, durationSec);
            hasPrevRightBlade = false;
            hasPrevLeftBlade = false;
            pendingLateUpdateHitEval = false;
            pendingLateHitWindowIdx = -1;
            pendingLateHitTarget = null;
            hitTargetIdsThisWindow.Clear();

            motor?.ApplyKnockbackVelocity(knockbackVel);
            motionBlurVfx?.ResetMotionBlur(clearActiveGhosts: true);
            speedLinesVfx?.ResetEmission(clearActiveLines: false);
            blitzGroundBreakVfx?.EndActiveBlitz();
            speedBlitzSmear?.ResetImmediate();
            speedBlitzSmearStartedThisAttack = false;
            speedBlitzSmearEndedThisAttack = false;
            windThrustVfx?.CancelUnlaunchedWavefronts();
            windThrustVfxFiredThisAttack = false;
            windThrustLaunchShakeFiredThisAttack = false;
            takeoffRadialWindFiredThisAttack = false;
            landingRadialWindFiredThisAttack = false;
            animationDriver?.SetCombatActionPresentation(phase, null, 0f, 0f);
        }

        private void StepStaggerPhase(float dt)
        {
            phaseTimerSec += dt;
            staggerRemainingSec -= dt;

            float decay = config != null && config.hitReaction != null ? config.hitReaction.knockbackDecay : 5.4f;
            motor?.StepKnockback(decay, dt);

            float dur = Mathf.Max(0.1f, phaseTimerSec + Mathf.Max(0f, staggerRemainingSec));
            animationDriver?.SetCombatActionPresentation(phase, null, Mathf.Clamp01(phaseTimerSec / dur), phaseTimerSec);

            bool knockbackSettled = motor == null || motor.KnockbackVelocity.sqrMagnitude < 0.08f;
            if (staggerRemainingSec <= 0f && knockbackSettled)
            {
                ExitActionToNone();
            }
        }

        private void StepAttackAction(float dt, Transform target, bool deferBladeEvaluationToLateUpdate)
        {
            actionElapsedSec += dt;
            phaseTimerSec += dt;

            float totalDur = activeAttack.TotalDuration;
            if (actionElapsedSec >= totalDur)
            {
                ExitActionToNone();
                return;
            }

            float norm = Mathf.Clamp01(actionElapsedSec / totalDur);
            float firstStart = runtimeWindows.Count > 0 ? runtimeWindows[0].startNorm01 : 0.35f;
            float lastEnd = runtimeWindows.Count > 0 ? runtimeWindows[runtimeWindows.Count - 1].endNorm01 : 0.55f;

            // Identify if currently inside any active strike window (supports 1-hit, 2-hit, and 3-hit choreography!)
            int prevWinIdx = currentHitWindowIndex;
            currentHitWindowIndex = -1;
            for (int i = 0; i < runtimeWindows.Count; i++)
            {
                if (norm >= runtimeWindows[i].startNorm01 && norm <= runtimeWindows[i].endNorm01)
                {
                    currentHitWindowIndex = i;
                    break;
                }
            }

            if (currentHitWindowIndex != prevWinIdx)
            {
                // Fresh sweep trace & per-window dedup set per strike so chained swings never draw phantom traces or suppress next hit
                hasPrevRightBlade = false;
                hasPrevLeftBlade = false;
                hitTargetIdsThisWindow.Clear();
            }

            if (currentHitWindowIndex >= 0)
            {
                phase = NpcCombatPhase.Active;
            }
            else if (norm < firstStart)
            {
                phase = NpcCombatPhase.Anticipation;
            }
            else if (norm > lastEnd)
            {
                phase = NpcCombatPhase.Recovery;
            }
            else
            {
                // Between chained strikes inside a multi-hit combo: transitional windup/rebound!
                phase = NpcCombatPhase.Anticipation;
            }

            // Sekiro TAE-style per-window turn tracking (or legacy anticipation cutoff fallback),
            // hard-locking to 0 deg/s during active swings & recovery so dodges and parries stay fair.
            Vector3 desiredFaceDir = Vector3.zero;
            float turnRate = 0f;
            int turnSignOverride = 0;
            if (target != null)
            {
                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f)
                {
                    Vector3 targetDir = toTarget.normalized;
                    bool hasExplicitWindows = activeAttack.turnTrackingWindows != null && activeAttack.turnTrackingWindows.Count > 0;
                    if (hasExplicitWindows)
                    {
                        for (int i = 0; i < activeAttack.turnTrackingWindows.Count; i++)
                        {
                            NpcTurnTrackingWindow tw = activeAttack.turnTrackingWindows[i];
                            if (tw == null) continue;
                            if (norm >= tw.startNorm01 && norm <= tw.endNorm01)
                            {
                                turnRate = Mathf.Max(turnRate, tw.turnRateDegPerSec);
                            }
                        }
                        if (turnRate > 0.01f)
                        {
                            desiredFaceDir = targetDir;
                            if (activeAttackForcedTurnSign != 0 &&
                                Mathf.Abs(Vector3.SignedAngle(transform.forward, desiredFaceDir, Vector3.up)) < 90f)
                            {
                                // Release forced clockwise sign once inside the final 90-deg front quadrant so we never overshoot
                                activeAttackForcedTurnSign = 0;
                            }
                            turnSignOverride = activeAttackForcedTurnSign;
                            lockedAttackDir = transform.forward;
                        }
                    }
                    else if (phase == NpcCombatPhase.Anticipation)
                    {
                        bool allowTracking = norm <= firstStart * activeAttack.trackingCutoffNormOfAnticipation ||
                                             (norm > firstStart && norm < lastEnd);
                        if (allowTracking)
                        {
                            desiredFaceDir = targetDir;
                            turnRate = norm > firstStart
                                ? activeAttack.windupTurnTrackingDeg * 0.65f
                                : activeAttack.windupTurnTrackingDeg;
                            lockedAttackDir = transform.forward;
                        }
                    }
                }
            }

            // Single-owner controlled displacement: Animator root motion OR synchronized displacementCurve lunge
            Vector3 worldDelta = Vector3.zero;
            bool usingClipRootMotion =
                activeAttack.overrideClip != null &&
                activeAttack.useRootMotionWhenClipAssigned &&
                motor != null;

            if (usingClipRootMotion)
            {
                worldDelta = motor.ConsumePendingRootMotion();
            }
            else if (activeAttack.lungeDistance > 0.001f)
            {
                float sample = activeAttack.displacementCurve != null
                    ? activeAttack.displacementCurve.Evaluate(norm)
                    : norm;
                float rawDeltaNorm = sample - prevCurveSample;
                float deltaNorm = activeAttack.allowSignedDisplacement ? rawDeltaNorm : Mathf.Max(0f, rawDeltaNorm);
                prevCurveSample = sample;

                Vector3 moveDir = transform.forward;
                moveDir.y = 0f;
                if (moveDir.sqrMagnitude < 1e-4f) moveDir = lockedAttackDir;
                moveDir.Normalize();
                worldDelta = moveDir * (deltaNorm * activeAttack.lungeDistance);
            }

            motor?.StepActionDisplacement(worldDelta, desiredFaceDir, turnRate, target, dt, turnSignOverride);
            animationDriver?.SetCombatActionPresentation(phase, activeAttack, norm, actionElapsedSec);

            // Locked Main Swing Slash: supports per-hit-window multi-hit slashes or single attack-level slash
            if (activeAttack.enableSwordSlashVfx)
            {
                bool usesPerWindowSlashes = false;
                for (int i = 0; i < runtimeWindows.Count; i++)
                {
                    if (runtimeWindows[i] != null && runtimeWindows[i].slashStartNorm01 >= 0f)
                    {
                        usesPerWindowSlashes = true;
                        if (!windowSlashFiredFlags[i] && norm >= runtimeWindows[i].slashStartNorm01)
                        {
                            windowSlashFiredFlags[i] = true;
                            FireMainSwingSlashVfx(activeAttack, i, runtimeWindows[i]);
                        }
                    }
                }

                if (!usesPerWindowSlashes && !slashVfxFiredThisAttack && norm >= activeAttack.slashStartNorm01)
                {
                    slashVfxFiredThisAttack = true;
                    FireMainSwingSlashVfx(activeAttack, 0, null);
                }
            }

            // Live blade hit window: isolated Hit Slash (HitConfirmedSlashVfx) fires ONLY on confirmed valid hits
            if (currentHitWindowIndex >= 0 && !windowResolvedFlags[currentHitWindowIndex] && target != null)
            {
                if (deferBladeEvaluationToLateUpdate)
                {
                    pendingLateUpdateHitEval = true;
                    pendingLateHitWindowIdx = currentHitWindowIndex;
                    pendingLateHitTarget = target;
                }
                else
                {
                    EvaluateActiveWindowHit(currentHitWindowIndex, runtimeWindows[currentHitWindowIndex], target);
                }
            }
        }

        private void FireMainSwingSlashVfx(NpcAttackDefinition attack, int windowIndex, NpcHitWindow windowOverride)
        {
            if (attack == null) return;
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();
            if (swordSlashVfx == null) return;

            SwordSlashStyleKind fallbackStyle = attack.deflectability switch
            {
                IncomingAttackDeflectability.PerilousUndeflectable => SwordSlashStyleKind.PerilousCrimson,
                IncomingAttackDeflectability.HeavyDeflectable => SwordSlashStyleKind.HeavyGold,
                _ => SwordSlashStyleKind.EnemySteel
            };

            SwordSlashSettings settings = swordSlashVfx.ResolveSettings(attack.slashVfxPreset, fallbackStyle);
            int swingId = (windowIndex >= 0 && windowIndex < runtimeWindows.Count)
                ? windowAttackIds[windowIndex]
                : (runtimeWindows.Count > 0 ? windowAttackIds[0] : 0);

            bool hasWindowOffset = windowOverride != null && windowOverride.slashLocalOriginOffset.sqrMagnitude > 1e-5f;
            bool hasWindowEuler = windowOverride != null && windowOverride.slashLocalPlaneEuler.sqrMagnitude > 1e-5f;
            float radiusScale = windowOverride != null && windowOverride.slashRadiusScale > 0.01f ? windowOverride.slashRadiusScale : 1f;
            bool clockwise = windowOverride != null && windowOverride.overrideSlashSweepDirection
                ? windowOverride.slashSweepClockwise
                : attack.slashSweepClockwise;

            var req = new SwordSlashRequest
            {
                AnchorTransform = transform,
                WorldOriginFallback = transform.position,
                WorldRotationFallback = transform.rotation,
                LocalOriginOffset = hasWindowOffset ? windowOverride.slashLocalOriginOffset : attack.slashLocalOriginOffset,
                LocalPlaneEuler = hasWindowEuler ? windowOverride.slashLocalPlaneEuler : attack.slashLocalPlaneEuler,
                DirectionProfile = attack.slashDirectionProfile,
                MirrorDirection = attack.slashMirrorDirection,
                SwingId = swingId,
                Radius = attack.slashRadius * radiusScale,
                DurationSec = attack.slashDurationSec,
                Clockwise = clockwise,
                Settings = settings
            };
            swordSlashVfx.PlaySlash(in req);
        }

        private void PresentNpcHitConfirmedSlash(NpcAttackDefinition attack, in CombatHitResult hitResult)
        {
            if (attack == null || (!attack.enableSwordSlashVfx && !attack.enableHitConfirmedSlashVfx)) return;
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            if (hitSlashVfx == null) return;
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();

            Quaternion mainWorldRot = Quaternion.identity;
            bool mainClockwise = true;
            SwordSlashDirectionProfile mainProfile = SwordSlashDirectionProfile.Custom;
            bool hasMainOrientation = swordSlashVfx != null &&
                swordSlashVfx.TryGetSwingOrientation(
                    hitResult.SwingId,
                    out mainWorldRot,
                    out mainClockwise,
                    out mainProfile);

            var ctx = new SwordSlashHitContext
            {
                SwingId = hitResult.SwingId,
                AttackerId = hitResult.AttackerId,
                TargetId = hitResult.TargetId,
                TargetTransform = hitResult.TargetRoot,
                HitPoint = hitResult.HitPoint,
                TargetAimPoint = hitResult.TargetAimPoint,
                HitNormal = hitResult.HitNormal,
                AttackDirection = hitResult.AttackDirection,
                IsCrit = hitResult.IsCrit,
                DamageDealt = hitResult.DamageDealt,
                ShieldDamageDealt = hitResult.ShieldDamageDealt,
                Accepted = hitResult.Accepted,
                WasBlocked = hitResult.WasBlocked,
                TargetRadius = hitResult.TargetRadius,
                SortingLayerId = hitResult.SortingLayerId,
                SortingOrder = hitResult.SortingOrder,
                ViewCamera = null,
                PresetOverride = null,
                HasMainSwingOrientation = hasMainOrientation,
                MainSwingWorldRot = mainWorldRot,
                MainSwingClockwise = mainClockwise,
                MainSwingDirectionProfile = mainProfile
            };
            hitSlashVfx.PlayAtHit(in ctx);
        }

        private void EvaluateActiveWindowHit(int winIdx, NpcHitWindow window, Transform target)
        {
            ResolveTargetComponents(target);
            float hitRadius = Mathf.Max(SweptBladeCollisionUtility.MinBladeRadius, activeAttack.bladeHitRadius * window.hitRadiusScale);

            bool hitConfirmed = false;
            SweptBladeContact contact = default;

            if (window.hitHand == NpcHitHand.RightHand || window.hitHand == NpcHitHand.BothHands)
            {
                hitConfirmed = SweepBladeSlot(
                    WeaponHandSlot.RightHand, hitRadius, target,
                    ref hasPrevRightBlade, ref prevRightBaseWS, ref prevRightTipWS, out contact);
            }

            if (!hitConfirmed && (window.hitHand == NpcHitHand.LeftHand || window.hitHand == NpcHitHand.BothHands))
            {
                hitConfirmed = SweepBladeSlot(
                    WeaponHandSlot.LeftHand, hitRadius, target,
                    ref hasPrevLeftBlade, ref prevLeftBaseWS, ref prevLeftTipWS, out contact);
            }

            if (hitConfirmed)
            {
                ResolveTargetContact(winIdx, window, in contact);
            }
        }

        private bool SweepBladeSlot(
            WeaponHandSlot slot,
            float hitRadius,
            Transform target,
            ref bool hasPrev,
            ref Vector3 prevBase,
            ref Vector3 prevTip,
            out SweptBladeContact contact)
        {
            contact = default;

            Vector3 curBase = Vector3.zero;
            Vector3 curTip = Vector3.zero;
            bool hasBlade = weaponMount != null && weaponMount.TryGetWeaponBladeSegment(slot, out curBase, out curTip);
            if (!hasBlade)
            {
                if (!allowDevProximityFallback)
                {
                    hasPrev = false;
                    return false;
                }
                curBase = transform.position + Vector3.up * 1.15f + transform.forward * 0.30f;
                curTip = transform.position + Vector3.up * 1.15f + transform.forward * Mathf.Max(0.8f, activeAttack.fallbackMeleeReach);
            }

            bool recordDebug = debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled;
            float nearMissGap = float.MaxValue;
            Vector3 nmBlade = curTip;
            Vector3 nmSurf = curTip;
            Bounds candidateBounds = default;
            bool hasCandidateBounds = false;

            bool hit = false;

            // 1. Primary narrow-phase: 15-bone oriented hurtboxes (CharacterHitboxes) when ready segments exist
            if (targetHitboxes != null)
            {
                targetHitboxes.RefreshNow();
            }

            if (targetHitboxes != null && targetHitboxes.HasReadySegments)
            {
                hit = SweptBladeCollisionUtility.TryTestSweptBladeAgainstHitboxes(
                    targetHitboxes,
                    hasPrev,
                    prevBase,
                    prevTip,
                    curBase,
                    curTip,
                    hitRadius,
                    lockedAttackDir,
                    out contact,
                    out nearMissGap,
                    out nmBlade,
                    out nmSurf);

                if (recordDebug && target != null)
                {
                    candidateBounds = new Bounds(
                        new Vector3(target.position.x, targetHitboxes.MoveMidY, target.position.z),
                        new Vector3(targetHitboxes.MoveRadius * 2f, targetHitboxes.MoveHeight, targetHitboxes.MoveRadius * 2f));
                    hasCandidateBounds = true;
                }
            }
            // 2. Secondary narrow-phase: explicit non-trigger Unity Colliders on the target (e.g. CharacterController, CapsuleCollider, BoxCollider)
            else if (targetColliders != null && targetColliders.Length > 0)
            {
                hit = SweptBladeCollisionUtility.TryTestSweptBladeAgainstColliders(
                    targetColliders,
                    targetColliders.Length,
                    transform,
                    hasPrev,
                    prevBase,
                    prevTip,
                    curBase,
                    curTip,
                    hitRadius,
                    lockedAttackDir,
                    out contact,
                    out nearMissGap,
                    out nmBlade,
                    out nmSurf,
                    out candidateBounds,
                    out hasCandidateBounds);
            }
            // 3. Fail closed when no valid target hurtbox or collider exists (only explicit opt-in dev fallback may synthesize geometry)
            else if (allowDevProximityFallback && target != null)
            {
                Vector3 capA = target.position + Vector3.up * 0.35f;
                Vector3 capB = target.position + Vector3.up * 1.60f;
                const float devCapR = 0.28f;
                int substeps = SweptBladeCollisionUtility.ComputeTemporalSubsteps(hasPrev, prevBase, prevTip, curBase, curTip, hitRadius);
                for (int s = 1; s <= substeps; s++)
                {
                    float t = hasPrev ? s / (float)substeps : 1f;
                    Vector3 sb = hasPrev ? Vector3.Lerp(prevBase, curBase, t) : curBase;
                    Vector3 st = hasPrev ? Vector3.Lerp(prevTip, curTip, t) : curTip;
                    Vector3 mid = (sb + st) * 0.5f;
                    Vector3 spine = new(target.position.x, Mathf.Clamp(mid.y, capA.y, capB.y), target.position.z);
                    Vector3 d = mid - spine;
                    if (d.magnitude <= devCapR + hitRadius)
                    {
                        Vector3 n = d.sqrMagnitude > 1e-5f ? d.normalized : -lockedAttackDir;
                        contact = new SweptBladeContact
                        {
                            Hit = true,
                            ContactPoint = spine + n * devCapR,
                            SurfaceNormal = n,
                            AttackDirection = lockedAttackDir,
                            SweepFraction01 = t,
                            BladeFraction01 = 0.5f
                        };
                        hit = true;
                        break;
                    }
                }
            }

            if (recordDebug)
            {
                debugTrace.Record(new BladeCollisionDebugEntry
                {
                    Valid = true,
                    ExpireTime = (Application.isPlaying ? Time.time : 0f) + 0.35f,
                    PrevBase = prevBase,
                    PrevTip = prevTip,
                    CurBase = curBase,
                    CurTip = curTip,
                    HasPrevious = hasPrev,
                    BladeRadius = hitRadius,
                    SubstepCount = SweptBladeCollisionUtility.ComputeTemporalSubsteps(hasPrev, prevBase, prevTip, curBase, curTip, hitRadius),
                    ConfirmedHit = hit,
                    ContactPoint = contact.ContactPoint,
                    SurfaceNormal = contact.SurfaceNormal,
                    AttackDirection = contact.AttackDirection,
                    HasNearMiss = !hit && nearMissGap < float.MaxValue * 0.5f,
                    NearMissBladePoint = nmBlade,
                    NearMissSurfacePoint = nmSurf,
                    NearMissGap = nearMissGap,
                    CandidateBounds = candidateBounds,
                    HasCandidateBounds = hasCandidateBounds
                });
            }

            prevBase = curBase;
            prevTip = curTip;
            hasPrev = true;
            return hit;
        }

        private Vector3 ComputeThreatWorldPosition(NpcHitHand hitHand)
        {
            if (weaponMount != null)
            {
                WeaponHandSlot slot = hitHand == NpcHitHand.LeftHand ? WeaponHandSlot.LeftHand : WeaponHandSlot.RightHand;
                if (weaponMount.TryGetWeaponBladeSegment(slot, out Vector3 b0, out Vector3 b1))
                {
                    return Vector3.Lerp(b0, b1, 0.65f);
                }
            }
            return transform.position + Vector3.up * 1.24f;
        }

        private void ResolveTargetContact(int winIdx, NpcHitWindow window, in SweptBladeContact contact)
        {
            windowResolvedFlags[winIdx] = true;
            NpcAttackDefinition resolvedAttack = activeAttack;
            int resolvedAttackId = windowAttackIds[winIdx];
            Vector3 contactPoint = contact.ContactPoint;
            Vector3 contactNormal = contact.SurfaceNormal.sqrMagnitude > 1e-5f ? contact.SurfaceNormal.normalized : -lockedAttackDir;
            Vector3 attackDir = contact.AttackDirection.sqrMagnitude > 1e-5f ? contact.AttackDirection.normalized : lockedAttackDir;
            CharacterLocomotionState playerState = targetLocomotion != null ? targetLocomotion.State : null;

            if (playerState != null && playerState.IsEvadeInvulnerable)
            {
                lastOutcome = "EVADED";
                OnAttackResolved?.Invoke(resolvedAttack, contactPoint, lastOutcome);
                DevLog.Action("NpcCombat", "BladeContact",
                    $"npc={name} id={resolvedAttackId} attack={resolvedAttack?.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
                return;
            }

            // Synchronous Sekiro precision parry / deflection evaluation inside real incoming contact!
            if (targetDeflectReceiver != null && resolvedAttack != null)
            {
                var query = new IncomingAttackParryQuery
                {
                    AttackerRoot = transform,
                    Attacker = this,
                    AttackInstanceId = resolvedAttackId,
                    ContactWorldPos = contactPoint,
                    AttackDirection = attackDir,
                    Deflectability = resolvedAttack.deflectability,
                    ImpactStrength = resolvedAttack.deflectability == IncomingAttackDeflectability.HeavyDeflectable ? 1.45f : 1.0f,
                    CameraHitShake = window.cameraHitShake
                };

                ParryResolutionResult parryRes = targetDeflectReceiver.EvaluateIncomingAttack(in query);
                if (parryRes.Outcome == ParryOutcome.PerfectDeflect)
                {
                    lastOutcome = "DEFLECTED";
                    OnAttackResolved?.Invoke(resolvedAttack, parryRes.BladeContactWorldPos, lastOutcome);
                    DevLog.Action("NpcCombat", "BladeDeflected",
                        $"npc={name} id={resolvedAttackId} attack={resolvedAttack.attackId} hitIdx={winIdx} hand={window.hitHand} interrupted={parryRes.AttackerInterrupted}");
                    return;
                }

                if (parryRes.Outcome == ParryOutcome.LateImperfectGuard)
                {
                    lastOutcome = "LATE_GUARD";
                    CombatHitResult blockedRes = BuildNpcBlockedHitResult(resolvedAttackId, contactPoint, contactNormal, attackDir);
                    if (hitSlashVfx != null && hitSlashVfx.SpawnOnBlockedHit)
                    {
                        PresentNpcHitConfirmedSlash(resolvedAttack, in blockedRes);
                    }
                    OnAttackResolved?.Invoke(resolvedAttack, parryRes.BladeContactWorldPos, lastOutcome);
                    DevLog.Action("NpcCombat", "BladeContact",
                        $"npc={name} id={resolvedAttackId} attack={resolvedAttack.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
                    return;
                }

                if (parryRes.Outcome == ParryOutcome.GuardBrokenPerilous)
                {
                    lastOutcome = "PERILOUS_HIT";
                    CameraImpulseFeedback.Active?.AddVerticalImpact(window.cameraHitShake * 1.25f);
                    DispatchConfirmedNpcHit(resolvedAttackId, resolvedAttack, in contact, rawDamage: 35f, isCrit: true);
                    OnAttackResolved?.Invoke(resolvedAttack, contactPoint, lastOutcome);
                    DevLog.Action("NpcCombat", "BladeContact",
                        $"npc={name} id={resolvedAttackId} attack={resolvedAttack.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
                    return;
                }
            }

            if (playerState != null && playerState.Blocking)
            {
                lastOutcome = "BLOCKED";
                CombatHitResult blockedRes = BuildNpcBlockedHitResult(resolvedAttackId, contactPoint, contactNormal, attackDir);
                if (hitSlashVfx != null && hitSlashVfx.SpawnOnBlockedHit)
                {
                    PresentNpcHitConfirmedSlash(resolvedAttack, in blockedRes);
                }
                CameraImpulseFeedback.Active?.AddVerticalImpact(window.cameraHitShake * 0.55f);
            }
            else
            {
                lastOutcome = "HIT";
                CameraImpulseFeedback.Active?.AddVerticalImpact(window.cameraHitShake);
                bool isCrit = resolvedAttack != null && resolvedAttack.deflectability == IncomingAttackDeflectability.HeavyDeflectable;
                DispatchConfirmedNpcHit(resolvedAttackId, resolvedAttack, in contact, rawDamage: isCrit ? 35f : 22f, isCrit: isCrit);
            }

            OnAttackResolved?.Invoke(resolvedAttack, contactPoint, lastOutcome);
            DevLog.Action("NpcCombat", "BladeContact",
                $"npc={name} id={resolvedAttackId} attack={resolvedAttack?.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
        }

        private void DispatchConfirmedNpcHit(int swingId, NpcAttackDefinition attack, in SweptBladeContact contact, float rawDamage, bool isCrit)
        {
            if (cachedTarget == null) return;

            bool accepted = CombatHitResolver.TryResolveTargetHit(
                targetRoot: targetCombatEntity != null ? targetCombatEntity.TargetRoot : cachedTarget,
                combatTarget: targetCombatEntity,
                impactReceiver: targetImpactReceiver,
                hitCollider: contact.HitCollider,
                attackerRoot: transform,
                attackerFaction: CombatFaction.Enemy,
                swingId: swingId,
                hitPoint: contact.ContactPoint,
                hitNormal: contact.SurfaceNormal,
                attackDirection: contact.AttackDirection,
                rawDamage: rawDamage,
                impulseStrength: isCrit ? 1.35f : 0.90f,
                hitstopSec: isCrit ? 0.056f : 0.036f,
                isCrit: isCrit,
                forceHeavyStagger: isCrit,
                allowFriendlyFire: false,
                hitTargetIdsThisSwing: hitTargetIdsThisWindow,
                out CombatHitResult hitResult,
                allowLegacyTargetWithoutContracts: true);

            if (!accepted)
            {
                if (hitResult.WasBlocked && hitSlashVfx != null && hitSlashVfx.SpawnOnBlockedHit)
                {
                    PresentNpcHitConfirmedSlash(attack, in hitResult);
                }
                return;
            }

            totalConfirmedHits++;
            swordSlashVfx?.NotifyHitConfirmedYield(hitResult.SwingId);
            OnHitConfirmed?.Invoke(hitResult);
            PresentNpcHitConfirmedSlash(attack, in hitResult);
        }

        private CombatHitResult BuildNpcBlockedHitResult(int swingId, Vector3 contactPoint, Vector3 surfaceNormal, Vector3 attackDir)
        {
            Transform targetRoot = targetCombatEntity != null ? targetCombatEntity.TargetRoot : cachedTarget;
            Vector3 snapAimPoint = targetCombatEntity != null
                ? targetCombatEntity.AimPointWorld
                : (cachedTarget != null ? cachedTarget.position + Vector3.up * 1.15f : contactPoint);
            float snapRadius = targetCombatEntity != null ? targetCombatEntity.TargetRadius : 0.52f;

            return new CombatHitResult
            {
                SwingId = swingId,
                AttackerId = gameObject.GetInstanceID(),
                TargetId = targetCombatEntity != null ? targetCombatEntity.TargetId : (cachedTarget != null ? cachedTarget.gameObject.GetInstanceID() : 0),
                AttackerRoot = transform,
                TargetRoot = targetRoot,
                Outcome = CombatHitOutcome.Blocked,
                Accepted = false,
                HitPoint = contactPoint,
                TargetAimPoint = snapAimPoint,
                HitNormal = surfaceNormal.sqrMagnitude > 1e-5f ? surfaceNormal.normalized : -attackDir,
                AttackDirection = attackDir.sqrMagnitude > 1e-5f ? attackDir.normalized : lockedAttackDir,
                IsCrit = false,
                DamageDealt = 0f,
                ShieldDamageDealt = 0f,
                WasBlocked = true,
                WasKillingBlow = false,
                TargetRadius = snapRadius,
                SortingLayerId = 0,
                SortingOrder = 0
            };
        }

        private void ResolveTargetComponents(Transform target)
        {
            if (cachedTarget == target) return;
            cachedTarget = target;
            targetHitboxes = target != null ? target.GetComponentInChildren<CharacterHitboxes>(false) : null;
            targetColliders = target != null ? target.GetComponentsInChildren<Collider>(false) : null;
            targetLocomotion = target != null ? target.GetComponent<CharacterLocomotionController>() : null;
            targetDeflectReceiver = target != null ? target.GetComponentInParent<ICombatDeflectableReceiver>() : null;
            targetCombatEntity = target != null ? target.GetComponentInParent<ICombatTarget>() : null;
            targetImpactReceiver = target != null ? target.GetComponentInParent<ICombatImpactReceiver>() : null;
        }

        private void ExitActionToNone()
        {
            activeAttack = null;
            activeAttackForcedTurnSign = 0;
            runtimeWindows.Clear();
            currentHitWindowIndex = -1;
            phase = NpcCombatPhase.None;
            phaseTimerSec = 0f;
            actionElapsedSec = 0f;
            hasPrevRightBlade = false;
            hasPrevLeftBlade = false;
            pendingLateUpdateHitEval = false;
            pendingLateHitWindowIdx = -1;
            pendingLateHitTarget = null;
            hitTargetIdsThisWindow.Clear();
            motor?.ClearKnockback();
            motor?.SetAuthority(NpcMovementAuthority.MotorDriven);
            motionBlurVfx?.ResetMotionBlur(clearActiveGhosts: false);
            speedLinesVfx?.ResetEmission(clearActiveLines: false);
            blitzGroundBreakVfx?.EndActiveBlitz();
            speedBlitzSmear?.EndBlitz(immediateClear: false);
            windThrustVfxFiredThisAttack = false;
            windThrustLaunchShakeFiredThisAttack = false;
            takeoffRadialWindFiredThisAttack = false;
            landingRadialWindFiredThisAttack = false;
            speedBlitzSmearStartedThisAttack = false;
            speedBlitzSmearEndedThisAttack = false;
            animationDriver?.SetCombatActionPresentation(NpcCombatPhase.None, null, 0f, 0f);
        }

        /// <summary>
        /// Steps attack presentation VFX (optional smear, anime speed lines, speed-blitz ground break,
        /// piercing wind thrust, and 3D anime radial wind wave collars).
        /// Called automatically in LateUpdate and directly callable from EditMode verification tests.
        /// </summary>
        public void StepAttackPresentationVfx(float dt, Camera activeCamera = null)
        {
            StepAttackMotionBlurVfx(dt);
            StepAttackSpeedLinesVfx(dt, activeCamera);
            StepBlitzGroundBreakVfx(dt, activeCamera);
            StepWindThrustVfx(dt);
            StepRadialWindWaveVfx(dt);
            StepSpeedBlitzSmearVfx(dt, activeCamera);
        }

        private void StepAttackSpeedLinesVfx(float dt, Camera activeCamera)
        {
            if (speedLinesVfx == null) speedLinesVfx = GetComponent<CombatSpeedLinesVfx>();
            if (speedLinesVfx == null) return;

            float envelope01 = 0f;
            float intensity = 1f;
            bool isBlitz = false;

            if (activeAttack != null &&
                activeAttack.enableAttackSpeedLines &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery))
            {
                float norm = NormalizedActionProgress01;
                float lead = activeAttack.speedLinesLeadNorm01;
                float tail = activeAttack.speedLinesTailNorm01;

                for (int i = 0; i < runtimeWindows.Count; i++)
                {
                    NpcHitWindow w = runtimeWindows[i];
                    if (w == null) continue;
                    float e = NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(norm, w.startNorm01, w.endNorm01, lead, tail);
                    if (e > envelope01) envelope01 = e;
                }

                intensity = activeAttack.speedLinesIntensity;
                isBlitz = activeAttack.speedLinesIsBlitzRush;
            }

            if (envelope01 > 0.001f || speedLinesVfx.HasActiveLines || IsAttacking)
            {
                Vector3 fwd = lockedAttackDir.sqrMagnitude > 1e-4f ? lockedAttackDir : transform.forward;
                speedLinesVfx.StepAndRender(dt, envelope01, intensity, fwd, isBlitz, activeCamera);
            }
        }

        private void StepBlitzGroundBreakVfx(float dt, Camera activeCamera)
        {
            if (blitzGroundBreakVfx == null) blitzGroundBreakVfx = GetComponent<BlitzGroundBreakVfx>();
            if (blitzGroundBreakVfx == null) return;

            bool activeBlitzNow = false;
            float width = -1f;
            float slabHeight = -1f;

            if (activeAttack != null &&
                activeAttack.enableBlitzGroundBreak &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery))
            {
                float norm = NormalizedActionProgress01;
                float sNorm = Mathf.Clamp01(activeAttack.blitzGroundBreakStartNorm01);
                float eNorm = Mathf.Clamp(activeAttack.blitzGroundBreakEndNorm01, sNorm + 0.01f, 1f);
                activeBlitzNow = norm >= sNorm && norm <= eNorm;
                width = activeAttack.blitzGroundBreakWidth;
                slabHeight = activeAttack.blitzGroundBreakSlabHeight;
            }

            if (activeBlitzNow || blitzGroundBreakVfx.IsBlitzBreaking || blitzGroundBreakVfx.HasActiveEffects)
            {
                Vector3 fwd = lockedAttackDir.sqrMagnitude > 1e-4f ? lockedAttackDir : transform.forward;
                blitzGroundBreakVfx.StepAndRender(dt, activeBlitzNow, fwd, width, slabHeight, activeCamera);
            }
        }

        private void StepWindThrustVfx(float dt)
        {
            if (windThrustVfx == null) windThrustVfx = GetComponentInChildren<WindMove1Runner>(true);
            if (windThrustVfx == null) return;

            if (activeAttack != null &&
                activeAttack.enableWindThrustVfx &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active))
            {
                float norm = NormalizedActionProgress01;
                float triggerNorm = Mathf.Clamp01(activeAttack.windThrustTriggerNorm01);

                if (!windThrustVfxFiredThisAttack && norm >= triggerNorm)
                {
                    windThrustVfxFiredThisAttack = true;
                    Vector3 fwd = lockedAttackDir.sqrMagnitude > 1e-4f ? lockedAttackDir : transform.forward;
                    float scale = Mathf.Clamp(activeAttack.windThrustScale, 0.5f, 2.0f);
                    windThrustVfx.TriggerMove1(transform.position, fwd, transform, scale);
                }

                // Subtle tactile launch punch right on Beat 2 explosive takeoff (~0.092s after Beat 1 intake)
                float launchNorm = Mathf.Clamp01(triggerNorm + 0.092f / Mathf.Max(0.15f, activeAttack.TotalDuration));
                if (windThrustVfxFiredThisAttack &&
                    !windThrustLaunchShakeFiredThisAttack &&
                    norm >= launchNorm)
                {
                    windThrustLaunchShakeFiredThisAttack = true;
                    if (activeAttack.windThrustLaunchShake > 0.001f)
                    {
                        CameraImpulseFeedback camImpulse = CameraImpulseFeedback.Active;
                        if (camImpulse != null)
                        {
                            camImpulse.AddShake(activeAttack.windThrustLaunchShake);
                            camImpulse.AddVerticalImpact(activeAttack.windThrustLaunchShake * 0.28f);
                        }
                    }
                }
            }

            if (!Application.isPlaying)
            {
                windThrustVfx.Step(dt);
            }
        }

        private void StepRadialWindWaveVfx(float dt)
        {
            if (radialWindWaveVfx == null) radialWindWaveVfx = GetComponentInChildren<RadialWindWaveRunner>(true);
            if (radialWindWaveVfx == null) return;

            if (activeAttack != null &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery))
            {
                float norm = NormalizedActionProgress01;
                Vector3 fwd = lockedAttackDir.sqrMagnitude > 1e-4f ? lockedAttackDir : transform.forward;

                bool firedTakeoffThisFrame = false;
                if (activeAttack.enableTakeoffRadialWindWave &&
                    !takeoffRadialWindFiredThisAttack &&
                    norm >= Mathf.Clamp01(activeAttack.takeoffRadialWindWaveNorm01))
                {
                    takeoffRadialWindFiredThisAttack = true;
                    firedTakeoffThisFrame = true;
                    // Takeoff aerodynamic Mach shock cone: narrow cutting lip leads FORWARD (+fwd), wide ragged wind-tear tail trails BACKWARD (-fwd)!
                    radialWindWaveVfx.TriggerWave(
                        transform.position,
                        fwd,
                        activeAttack.takeoffRadialWindWaveXzScale,
                        activeAttack.takeoffRadialWindWaveYScale,
                        transform,
                        flareBackward: false,
                        forwardOffsetOverride: 0.55f);
                }

                // Never double-stack takeoff & landing on a single lag-spike frame
                if (!firedTakeoffThisFrame &&
                    activeAttack.enableLandingRadialWindWave &&
                    !landingRadialWindFiredThisAttack &&
                    norm >= Mathf.Clamp01(activeAttack.landingRadialWindWaveNorm01))
                {
                    landingRadialWindFiredThisAttack = true;
                    // Landing brake slam / thrust discharge: sleek aerodynamic shock cone slicing FORWARD (+fwd) at the thrusting blade, skirt sweeping backward (-fwd)!
                    radialWindWaveVfx.TriggerWave(
                        transform.position,
                        fwd,
                        activeAttack.landingRadialWindWaveXzScale,
                        activeAttack.landingRadialWindWaveYScale,
                        transform,
                        flareBackward: false,
                        forwardOffsetOverride: 1.05f);
                }
            }

            if (!Application.isPlaying)
            {
                radialWindWaveVfx.Step(dt);
            }
        }

        private void StepSpeedBlitzSmearVfx(float dt, Camera activeCamera)
        {
            if (speedBlitzSmear == null) speedBlitzSmear = GetComponentInChildren<SpeedBlitzSmearDriver>(true);
            if (speedBlitzSmear == null) return;

            if (activeAttack != null &&
                activeAttack.enableSpeedBlitzSmear &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery))
            {
                float norm = NormalizedActionProgress01;
                float startNorm = Mathf.Clamp01(activeAttack.speedBlitzSmearStartNorm01);
                float endNorm = Mathf.Clamp(activeAttack.speedBlitzSmearEndNorm01, startNorm + 0.02f, 1f);
                Vector3 fwd = lockedAttackDir.sqrMagnitude > 1e-4f ? lockedAttackDir : transform.forward;

                if (!speedBlitzSmearStartedThisAttack && norm >= startNorm && norm < endNorm)
                {
                    speedBlitzSmearStartedThisAttack = true;
                    speedBlitzSmear.BeginBlitz(fwd, activeAttack.speedBlitzSmearLength, activeAttack.speedBlitzSmearIntensity);
                }

                if (speedBlitzSmearStartedThisAttack && !speedBlitzSmearEndedThisAttack)
                {
                    if (norm >= endNorm)
                    {
                        speedBlitzSmearEndedThisAttack = true;
                        speedBlitzSmear.EndBlitz(immediateClear: false);
                        speedBlitzSmear.StepAndRender(dt, activeCamera);
                    }
                    else
                    {
                        float progress01 = Mathf.InverseLerp(startNorm, endNorm, norm);
                        speedBlitzSmear.StepBlitz(dt, progress01, fwd, activeCamera);
                    }
                    return;
                }
            }

            speedBlitzSmear.StepAndRender(dt, activeCamera);
        }

        private void StepAttackMotionBlurVfx(float dt)
        {
            if (motionBlurVfx == null) motionBlurVfx = GetComponent<NpcAttackMotionBlurVfx>();
            if (motionBlurVfx == null) return;

            float envelope01 = 0f;
            float intensity = 0f;
            bool allowArmSmear = false;
            bool allowSwordSmear = false;
            SmearArmSide side = SmearArmSide.Right;

            if (activeAttack != null &&
                activeAttack.enableAttackMotionBlur &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery))
            {
                float norm = NormalizedActionProgress01;
                float lead = activeAttack.motionBlurLeadNorm01;
                float tail = activeAttack.motionBlurTailNorm01;

                for (int i = 0; i < runtimeWindows.Count; i++)
                {
                    NpcHitWindow w = runtimeWindows[i];
                    if (w == null) continue;
                    float e = NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(norm, w.startNorm01, w.endNorm01, lead, tail);
                    if (e > envelope01)
                    {
                        envelope01 = e;
                        side = w.hitHand switch
                        {
                            NpcHitHand.LeftHand => SmearArmSide.Left,
                            NpcHitHand.BothHands => SmearArmSide.Both,
                            _ => SmearArmSide.Right
                        };
                    }
                }

                intensity = activeAttack.motionBlurIntensity;
                allowArmSmear = activeAttack.motionBlurEnableArmSmear;
                allowSwordSmear = activeAttack.motionBlurEnableSwordSmear;
            }

            bool isTwoHanded = activeAttack != null && activeAttack.handlingStyle == NpcWeaponHandlingStyle.TwoHanded;
            motionBlurVfx.StepAndRender(dt, envelope01, intensity, allowArmSmear, allowSwordSmear, side, isTwoHanded);
        }

        private void TickCooldowns(float dt)
        {
            if (cooldownRemainingByAttack.Count == 0 || config == null || config.attacks == null) return;
            for (int i = 0; i < config.attacks.Count; i++)
            {
                string id = config.attacks[i]?.attackId;
                if (string.IsNullOrEmpty(id)) continue;
                if (cooldownRemainingByAttack.TryGetValue(id, out float rem) && rem > 0f)
                {
                    cooldownRemainingByAttack[id] = Mathf.Max(0f, rem - dt);
                }
            }
        }

        private void TickPoiseRegen(float dt)
        {
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;
            float maxPoise = hr != null ? hr.poiseMax : 1f;
            if (currentPoise >= maxPoise) return;

            if (poiseRegenCooldownSec > 0f)
            {
                poiseRegenCooldownSec -= dt;
                return;
            }

            float regenRate = hr != null ? hr.poiseRegenPerSec : 0.65f;
            currentPoise = Mathf.Min(maxPoise, currentPoise + regenRate * dt);
        }
    }
}
