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
    [AddComponentMenu("Ethereal Star/NPC/Humanoid NPC Combat Executor")]
    public sealed class HumanoidNpcCombatExecutor : MonoBehaviour, ICombatDeflectableAttacker
    {
        [SerializeField] private HumanoidNpcCombatConfig config;
        [SerializeField] private HumanoidNpcMotor motor;
        [SerializeField] private HumanoidNpcAnimationDriver animationDriver;
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private SwordSlashVfx swordSlashVfx;
        [SerializeField] private HitConfirmedSlashVfx hitSlashVfx;

        private readonly Dictionary<string, float> cooldownRemainingByAttack = new(12);
        private readonly List<NpcHitWindow> runtimeWindows = new(4);
        private readonly bool[] windowResolvedFlags = new bool[8];
        private readonly int[] windowAttackIds = new int[8];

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
        private bool slashVfxFiredThisAttack;

        // Poise & hit-reaction state
        private float currentPoise = 1f;
        private float poiseRegenCooldownSec;
        private float staggerRemainingSec;
        private string lastOutcome = string.Empty;

        // Cached player combat components
        private Transform cachedTarget;
        private CharacterHitboxes targetHitboxes;
        private CharacterLocomotionController targetLocomotion;
        private ICombatDeflectableReceiver targetDeflectReceiver;
        private ICombatTarget targetCombatEntity;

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
            HitConfirmedSlashVfx confirmedHitSlashVfx = null)
        {
            if (combatConfig != null) config = combatConfig;
            if (npcMotor != null) motor = npcMotor;
            if (animDriver != null) animationDriver = animDriver;
            if (mount != null) weaponMount = mount;
            if (slashVfx != null) swordSlashVfx = slashVfx;
            if (confirmedHitSlashVfx != null) hitSlashVfx = confirmedHitSlashVfx;
            ResetPoise();
        }

        private void Awake()
        {
            if (motor == null) motor = GetComponent<HumanoidNpcMotor>();
            if (animationDriver == null) animationDriver = GetComponent<HumanoidNpcAnimationDriver>();
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            ResetPoise();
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

            BuildRuntimeHitWindows(attack);

            Vector3 dir = transform.forward;
            if (target != null)
            {
                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f) dir = toTarget.normalized;
            }
            lockedAttackDir = dir;

            if (!string.IsNullOrEmpty(attack.attackId) && attack.cooldownSec > 0f)
            {
                cooldownRemainingByAttack[attack.attackId] = attack.cooldownSec;
            }

            motor?.SetAuthority(NpcMovementAuthority.ActionDriven);
            motor?.ClearPendingRootMotion();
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

        public void StepCombat(float dt, Transform target)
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

            StepAttackAction(dt, target);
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

            motor?.ApplyKnockbackVelocity(knockbackVel);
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

        private void StepAttackAction(float dt, Transform target)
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
                // Fresh sweep trace per strike so chained swings never draw a phantom trace between hits
                hasPrevRightBlade = false;
                hasPrevLeftBlade = false;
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

            // Early anticipation tracking (plus brief re-tracking between chained combo beats, locking before each release!)
            Vector3 desiredFaceDir = Vector3.zero;
            float turnRate = 0f;
            if (phase == NpcCombatPhase.Anticipation && target != null)
            {
                bool allowTracking = norm <= firstStart * activeAttack.trackingCutoffNormOfAnticipation ||
                                     (norm > firstStart && norm < lastEnd);
                if (allowTracking)
                {
                    Vector3 toTarget = target.position - transform.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 1e-4f)
                    {
                        desiredFaceDir = toTarget.normalized;
                        turnRate = norm > firstStart
                            ? activeAttack.windupTurnTrackingDeg * 0.65f
                            : activeAttack.windupTurnTrackingDeg;
                        lockedAttackDir = transform.forward;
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
                float deltaNorm = Mathf.Max(0f, sample - prevCurveSample);
                prevCurveSample = sample;

                Vector3 moveDir = transform.forward;
                moveDir.y = 0f;
                if (moveDir.sqrMagnitude < 1e-4f) moveDir = lockedAttackDir;
                moveDir.Normalize();
                worldDelta = moveDir * (deltaNorm * activeAttack.lungeDistance);
            }

            motor?.StepActionDisplacement(worldDelta, desiredFaceDir, turnRate, target, dt);
            animationDriver?.SetCombatActionPresentation(phase, activeAttack, norm, actionElapsedSec);

            // Locked Main Swing Slash (Steps 1-7 baseline): triggers on every swing at slashStartNorm01
            if (!slashVfxFiredThisAttack && activeAttack.enableSwordSlashVfx && norm >= activeAttack.slashStartNorm01)
            {
                slashVfxFiredThisAttack = true;
                FireMainSwingSlashVfx(activeAttack);
            }

            // Live blade hit window: isolated Hit Slash (HitConfirmedSlashVfx) fires ONLY on confirmed valid hits
            if (currentHitWindowIndex >= 0 && !windowResolvedFlags[currentHitWindowIndex] && target != null)
            {
                EvaluateActiveWindowHit(currentHitWindowIndex, runtimeWindows[currentHitWindowIndex], target);
            }
        }

        private void FireMainSwingSlashVfx(NpcAttackDefinition attack)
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
            var req = new SwordSlashRequest
            {
                AnchorTransform = transform,
                WorldOriginFallback = transform.position,
                WorldRotationFallback = transform.rotation,
                LocalOriginOffset = attack.slashLocalOriginOffset,
                LocalPlaneEuler = attack.slashLocalPlaneEuler,
                Radius = attack.slashRadius,
                DurationSec = attack.slashDurationSec,
                Clockwise = attack.slashSweepClockwise,
                Settings = settings
            };
            swordSlashVfx.PlaySlash(in req);
        }

        private void PresentNpcHitConfirmedSlash(NpcAttackDefinition attack, in CombatHitResult hitResult)
        {
            if (attack == null || !attack.enableSwordSlashVfx) return;
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            if (hitSlashVfx == null) return;

            var ctx = new SwordSlashHitContext
            {
                SwingId = hitResult.SwingId,
                AttackerId = hitResult.AttackerId,
                TargetId = hitResult.TargetId,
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
                PresetOverride = null
            };
            hitSlashVfx.PlayAtHit(in ctx);
        }

        private void EvaluateActiveWindowHit(int winIdx, NpcHitWindow window, Transform target)
        {
            ResolveTargetComponents(target);
            float hitRadius = Mathf.Max(0.20f, activeAttack.bladeHitRadius * window.hitRadiusScale);

            bool hitConfirmed = false;
            Vector3 contactPt = Vector3.zero;

            if (window.hitHand == NpcHitHand.RightHand || window.hitHand == NpcHitHand.BothHands)
            {
                hitConfirmed = SweepBladeSlot(
                    WeaponHandSlot.RightHand, hitRadius, target.position,
                    ref hasPrevRightBlade, ref prevRightBaseWS, ref prevRightTipWS, out contactPt);
            }

            if (!hitConfirmed && (window.hitHand == NpcHitHand.LeftHand || window.hitHand == NpcHitHand.BothHands))
            {
                hitConfirmed = SweepBladeSlot(
                    WeaponHandSlot.LeftHand, hitRadius, target.position,
                    ref hasPrevLeftBlade, ref prevLeftBaseWS, ref prevLeftTipWS, out contactPt);
            }

            if (hitConfirmed)
            {
                ResolveTargetContact(winIdx, window, contactPt);
            }
        }

        private bool SweepBladeSlot(
            WeaponHandSlot slot,
            float hitRadius,
            Vector3 targetPos,
            ref bool hasPrev,
            ref Vector3 prevBase,
            ref Vector3 prevTip,
            out Vector3 contactPt)
        {
            Vector3 curBase;
            Vector3 curTip;
            if (weaponMount != null && weaponMount.TryGetWeaponBladeSegment(slot, out curBase, out curTip))
            {
                // Live blade segment from equipped sword
            }
            else
            {
                curBase = transform.position + Vector3.up * 1.15f + transform.forward * 0.35f;
                curTip = transform.position + Vector3.up * 1.15f + transform.forward * activeAttack.fallbackMeleeReach;
            }

            bool hit = TestSegmentAgainstTarget(curBase, curTip, hitRadius, targetPos, out contactPt);
            if (!hit && hasPrev)
            {
                hit = TestSegmentAgainstTarget(prevTip, curTip, hitRadius, targetPos, out contactPt) ||
                      TestSegmentAgainstTarget(
                          Vector3.Lerp(prevBase, prevTip, 0.55f),
                          Vector3.Lerp(curBase, curTip, 0.55f),
                          hitRadius,
                          targetPos,
                          out contactPt);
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

        private bool TestSegmentAgainstTarget(Vector3 segA, Vector3 segB, float radius, Vector3 targetPos, out Vector3 contactPoint)
        {
            contactPoint = Vector3.zero;
            bool hasHitboxes = targetHitboxes != null && targetHitboxes.Segments != null && targetHitboxes.Segments.Length > 0;
            if (hasHitboxes) targetHitboxes.RefreshNow();

            int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(segA, segB) / Mathf.Max(0.18f, radius * 0.7f)));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 sample = Vector3.Lerp(segA, segB, (float)i / steps);
                if (hasHitboxes)
                {
                    if (targetHitboxes.TestSphereOverlap(sample, radius, out _))
                    {
                        contactPoint = sample;
                        return true;
                    }
                }
                else
                {
                    Vector3 delta = sample - targetPos;
                    delta.y -= Mathf.Clamp(delta.y, 0.20f, 1.75f);
                    float combined = radius + 0.30f;
                    if (delta.sqrMagnitude <= combined * combined)
                    {
                        contactPoint = sample;
                        return true;
                    }
                }
            }
            return false;
        }

        private void ResolveTargetContact(int winIdx, NpcHitWindow window, Vector3 contactPoint)
        {
            windowResolvedFlags[winIdx] = true;
            NpcAttackDefinition resolvedAttack = activeAttack;
            int resolvedAttackId = windowAttackIds[winIdx];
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
                    AttackDirection = lockedAttackDir,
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
                    CombatHitResult blockedRes = BuildNpcTargetHitResult(resolvedAttackId, contactPoint, snapAimPoint: ResolveCachedTargetAimPoint(contactPoint), snapRadius: ResolveCachedTargetRadius(), isCrit: false, accepted: false, wasBlocked: true, damageDealt: 0f, shieldDamageDealt: 0f, wasKillingBlow: false, CombatHitOutcome.Blocked);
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
                    DispatchConfirmedNpcHit(resolvedAttackId, resolvedAttack, contactPoint, rawDamage: 35f, isCrit: true);
                    OnAttackResolved?.Invoke(resolvedAttack, contactPoint, lastOutcome);
                    DevLog.Action("NpcCombat", "BladeContact",
                        $"npc={name} id={resolvedAttackId} attack={resolvedAttack.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
                    return;
                }
            }

            if (playerState != null && playerState.Blocking)
            {
                lastOutcome = "BLOCKED";
                CombatHitResult blockedRes = BuildNpcTargetHitResult(resolvedAttackId, contactPoint, snapAimPoint: ResolveCachedTargetAimPoint(contactPoint), snapRadius: ResolveCachedTargetRadius(), isCrit: false, accepted: false, wasBlocked: true, damageDealt: 0f, shieldDamageDealt: 0f, wasKillingBlow: false, CombatHitOutcome.Blocked);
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
                DispatchConfirmedNpcHit(resolvedAttackId, resolvedAttack, contactPoint, rawDamage: isCrit ? 35f : 22f, isCrit: isCrit);
            }

            OnAttackResolved?.Invoke(resolvedAttack, contactPoint, lastOutcome);
            DevLog.Action("NpcCombat", "BladeContact",
                $"npc={name} id={resolvedAttackId} attack={resolvedAttack?.attackId} hitIdx={winIdx} hand={window.hitHand} result={lastOutcome}");
        }

        private void DispatchConfirmedNpcHit(int swingId, NpcAttackDefinition attack, Vector3 contactPoint, float rawDamage, bool isCrit)
        {
            if (cachedTarget == null) return;

            // Snapshot target aim point & radius BEFORE damage/death so killing blows survive target disable/destroy
            Vector3 snapAimPoint = ResolveCachedTargetAimPoint(contactPoint);
            float snapRadius = ResolveCachedTargetRadius();

            float dmgDealt = rawDamage;
            float shieldDmg = 0f;
            bool wasBlocked = false;
            bool wasKill = false;
            bool accepted = true;

            if (targetCombatEntity != null)
            {
                if (!targetCombatEntity.IsAlive || targetCombatEntity.IsInvulnerable || targetCombatEntity.IsDodging)
                    return;
                if (targetCombatEntity.Faction == CombatFaction.Enemy)
                    return;
                accepted = targetCombatEntity.TryApplyDamage(rawDamage, isCrit, out dmgDealt, out shieldDmg, out wasBlocked, out wasKill);
            }

            CombatHitResult hitResult = BuildNpcTargetHitResult(
                swingId,
                contactPoint,
                snapAimPoint,
                snapRadius,
                isCrit,
                accepted: accepted && !wasBlocked,
                wasBlocked: wasBlocked,
                damageDealt: dmgDealt,
                shieldDamageDealt: shieldDmg,
                wasKillingBlow: wasKill,
                outcome: wasBlocked ? CombatHitOutcome.Blocked : (accepted ? CombatHitOutcome.Hit : CombatHitOutcome.Invulnerable));

            if (!hitResult.Accepted)
            {
                if (hitResult.WasBlocked && hitSlashVfx != null && hitSlashVfx.SpawnOnBlockedHit)
                {
                    PresentNpcHitConfirmedSlash(attack, in hitResult);
                }
                return;
            }

            OnHitConfirmed?.Invoke(hitResult);
            PresentNpcHitConfirmedSlash(attack, in hitResult);
        }

        private Vector3 ResolveCachedTargetAimPoint(Vector3 fallback)
        {
            if (targetCombatEntity != null) return targetCombatEntity.AimPointWorld;
            return cachedTarget != null ? cachedTarget.position + Vector3.up * 1.15f : fallback;
        }

        private float ResolveCachedTargetRadius()
        {
            return targetCombatEntity != null ? targetCombatEntity.TargetRadius : 0.52f;
        }

        private CombatHitResult BuildNpcTargetHitResult(
            int swingId,
            Vector3 contactPoint,
            Vector3 snapAimPoint,
            float snapRadius,
            bool isCrit,
            bool accepted,
            bool wasBlocked,
            float damageDealt,
            float shieldDamageDealt,
            bool wasKillingBlow,
            CombatHitOutcome outcome)
        {
            Vector3 atkDir = cachedTarget != null ? (snapAimPoint - transform.position) : lockedAttackDir;
            atkDir.y = 0f;
            atkDir = atkDir.sqrMagnitude > 1e-4f ? atkDir.normalized : lockedAttackDir;

            return new CombatHitResult
            {
                SwingId = swingId,
                AttackerId = gameObject.GetInstanceID(),
                TargetId = cachedTarget != null ? cachedTarget.gameObject.GetInstanceID() : 0,
                AttackerRoot = transform,
                TargetRoot = cachedTarget,
                Outcome = outcome,
                Accepted = accepted,
                HitPoint = contactPoint,
                TargetAimPoint = snapAimPoint,
                HitNormal = -atkDir,
                AttackDirection = atkDir,
                IsCrit = isCrit,
                DamageDealt = damageDealt,
                ShieldDamageDealt = shieldDamageDealt,
                WasBlocked = wasBlocked,
                WasKillingBlow = wasKillingBlow,
                TargetRadius = snapRadius,
                SortingLayerId = 0,
                SortingOrder = 0
            };
        }

        private void ResolveTargetComponents(Transform target)
        {
            if (cachedTarget == target) return;
            cachedTarget = target;
            targetHitboxes = target != null ? target.GetComponent<CharacterHitboxes>() : null;
            targetLocomotion = target != null ? target.GetComponent<CharacterLocomotionController>() : null;
            targetDeflectReceiver = target != null ? target.GetComponentInParent<ICombatDeflectableReceiver>() : null;
            targetCombatEntity = target != null ? target.GetComponentInParent<ICombatTarget>() : null;
        }

        private void ExitActionToNone()
        {
            activeAttack = null;
            runtimeWindows.Clear();
            currentHitWindowIndex = -1;
            phase = NpcCombatPhase.None;
            phaseTimerSec = 0f;
            actionElapsedSec = 0f;
            hasPrevRightBlade = false;
            hasPrevLeftBlade = false;
            motor?.ClearKnockback();
            motor?.SetAuthority(NpcMovementAuthority.MotorDriven);
            animationDriver?.SetCombatActionPresentation(NpcCombatPhase.None, null, 0f, 0f);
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
