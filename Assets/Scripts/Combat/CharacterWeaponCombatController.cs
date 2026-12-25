using System;
using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
using EtherealStar.Vfx;
using UnityEngine;

namespace EtherealStar.Combat
{
    public enum PlayerSwordAttackKind
    {
        None = 0,
        SlashRightToLeft = 1,
        SlashRisingBackhand = 2,
        HeavyOverheadFinisher = 3,
        DeflectCounterSlash = 4
    }

    /// <summary>
    /// Modular player melee weapon combat controller triggered when <see cref="CharacterEquipmentController"/>
    /// has an equipped weapon. Drives a responsive 3-hit sword combo + instant post-deflect Counter Slash
    /// using live blade-segment collision (<see cref="HumanoidWeaponMount.TryGetWeaponBladeSegment"/>) against
    /// any <see cref="ICombatImpactReceiver"/> without replacing unarmed player locomotion or kick/punch combat.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(129)]
    [AddComponentMenu("Ethereal Star/Combat/Character Weapon Combat Controller")]
    public sealed class CharacterWeaponCombatController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterEquipmentController equipment;
        [SerializeField] private CharacterParryController parryController;
        [SerializeField] private ParryDeflectionFeedbackVfx feedbackVfx;
        [SerializeField] private SwordSlashVfx swordSlashVfx;
        [SerializeField] private HitConfirmedSlashVfx hitSlashVfx;

        [Header("Sword Slash VFX Presets")]
        [SerializeField] private SwordSlashVfxPreset lightSlashPreset;
        [SerializeField] private SwordSlashVfxPreset heavySlashPreset;
        [SerializeField] private SwordSlashVfxPreset deflectCounterSlashPreset;

        [Header("Timing, Reach & Hit Validation")]
        [SerializeField] private LayerMask targetMask = ~0;
        [SerializeField] private float comboChainGraceSec = 0.42f;
        [SerializeField] private float forwardStepSpeed = 3.2f;
        [SerializeField] private CombatFaction attackerFaction = CombatFaction.Player;
        [SerializeField] private bool allowFriendlyFire = false;
        [Min(1f)] [SerializeField] private float lightAttackDamage = 25f;
        [Min(1f)] [SerializeField] private float heavyAttackDamage = 45f;
        [Min(1f)] [SerializeField] private float deflectCounterDamage = 55f;

        private readonly Collider[] overlapScratch = new Collider[24];
        private readonly HashSet<int> hitTargetIdsThisSwing = new();

        private PlayerSwordAttackKind activeAttack = PlayerSwordAttackKind.None;
        private float attackTimer;
        private float attackDuration;
        private float activeStartNorm;
        private float activeEndNorm;
        private float comboWindowResetTimer;
        private int comboStepIndex;
        private int nextSwingId;
        private int activeSwingId;
        private bool activeSwingIsCrit;
        private bool forceNextSwingCrit;
        private bool queuedNextSlash;
        private bool hasPrevBladeSample;
        private Vector3 prevBladeBaseWS;
        private Vector3 prevBladeTipWS;
        private Vector3 swingForwardDir = Vector3.forward;
        private bool slashVfxFiredThisSwing;
        private int totalConfirmedHits;

        public event Action<CombatHitResult> OnHitConfirmed;

        public PlayerSwordAttackKind ActiveAttack => activeAttack;
        public bool IsSwinging => activeAttack != PlayerSwordAttackKind.None;
        public float AttackNorm01 => attackDuration > 1e-4f ? Mathf.Clamp01(attackTimer / attackDuration) : 0f;
        public bool IsInActiveHitWindow => IsSwinging && AttackNorm01 >= activeStartNorm && AttackNorm01 <= activeEndNorm;
        public int ActiveSwingId => activeSwingId;
        public int TotalConfirmedHits => totalConfirmedHits;
        public Vector3 LastSwingForwardDir => swingForwardDir;
        public bool AllowFriendlyFire { get => allowFriendlyFire; set => allowFriendlyFire = value; }
        public bool ForceNextSwingCrit { get => forceNextSwingCrit; set => forceNextSwingCrit = value; }

        public void Configure(
            CharacterEquipmentController equip,
            CharacterParryController parry,
            ParryDeflectionFeedbackVfx vfx = null,
            SwordSlashVfx slashVfx = null,
            SwordSlashVfxPreset lightPreset = null,
            SwordSlashVfxPreset heavyPreset = null,
            SwordSlashVfxPreset counterPreset = null,
            HitConfirmedSlashVfx confirmedHitSlashVfx = null)
        {
            if (equip != null) equipment = equip;
            if (parry != null) parryController = parry;
            if (vfx != null) feedbackVfx = vfx;
            if (slashVfx != null) swordSlashVfx = slashVfx;
            if (lightPreset != null) lightSlashPreset = lightPreset;
            if (heavyPreset != null) heavySlashPreset = heavyPreset;
            if (counterPreset != null) deflectCounterSlashPreset = counterPreset;
            if (confirmedHitSlashVfx != null) hitSlashVfx = confirmedHitSlashVfx;
        }

        private void Awake()
        {
            if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
            if (parryController == null) parryController = GetComponent<CharacterParryController>();
            if (feedbackVfx == null) feedbackVfx = GetComponent<ParryDeflectionFeedbackVfx>();
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
        }

        private void Update()
        {
            // Sekiro-style responsive cancel: pressing parry cancels late swing recovery immediately!
            if (IsSwinging && parryController != null && parryController.IsInPerfectDeflectWindow)
            {
                CancelActiveSwing();
                return;
            }

            StepWeaponCombat(Time.deltaTime);
        }

        /// <summary>
        /// Attempts to handle a primary attack (LMB) using the currently equipped weapon.
        /// Returns false when unarmed so existing kick-combo / Nuke Punch LMB routing runs untouched!
        /// </summary>
        public bool TryHandleEquippedPrimaryAttack(Vector3 aimDirection, Transform lockedTarget = null)
        {
            if (equipment == null || !equipment.HasEquippedWeapon) return false;

            // If mid-swing past early anticipation, buffer the next combo hit cleanly
            if (IsSwinging)
            {
                if (AttackNorm01 >= 0.35f)
                {
                    queuedNextSlash = true;
                }
                return true;
            }

            // If right after a confirmed Sekiro Perfect Deflect, unleash an instant Deflect Counter Slash!
            bool isDeflectCounter = parryController != null && parryController.CanCancelIntoCounterAttack;
            PlayerSwordAttackKind kind;

            if (isDeflectCounter)
            {
                parryController.NotifyCounterAttackStarted();
                kind = PlayerSwordAttackKind.DeflectCounterSlash;
                comboStepIndex = 1;
            }
            else
            {
                if (comboWindowResetTimer <= 0f) comboStepIndex = 0;
                kind = comboStepIndex switch
                {
                    0 => PlayerSwordAttackKind.SlashRightToLeft,
                    1 => PlayerSwordAttackKind.SlashRisingBackhand,
                    _ => PlayerSwordAttackKind.HeavyOverheadFinisher
                };
                comboStepIndex = (comboStepIndex + 1) % 3;
            }

            StartSwing(kind, aimDirection, lockedTarget);
            return true;
        }

        public void CancelActiveSwing()
        {
            activeAttack = PlayerSwordAttackKind.None;
            attackTimer = 0f;
            attackDuration = 0f;
            activeSwingId = 0;
            activeSwingIsCrit = false;
            queuedNextSlash = false;
            hasPrevBladeSample = false;
            hitTargetIdsThisSwing.Clear();
        }

        /// <summary>Deterministic combat step (used by Update and EditMode tests).</summary>
        public void StepWeaponCombat(float dt)
        {
            if (dt <= 0f) return;

            if (equipment != null && !equipment.HasEquippedWeapon && IsSwinging)
            {
                CancelActiveSwing();
                return;
            }

            if (!IsSwinging)
            {
                if (comboWindowResetTimer > 0f) comboWindowResetTimer = Mathf.Max(0f, comboWindowResetTimer - dt);
                return;
            }

            attackTimer += dt;
            float norm = AttackNorm01;

            // Subtle committed forward step momentum during anticipation/strike
            if (norm >= 0.14f && norm <= activeEndNorm)
            {
                float stepMul = activeAttack == PlayerSwordAttackKind.HeavyOverheadFinisher ||
                                activeAttack == PlayerSwordAttackKind.DeflectCounterSlash
                    ? 1.25f
                    : 0.85f;
                transform.position += swingForwardDir * (forwardStepSpeed * stepMul * dt);
            }

            // Locked Main Swing Slash: plays on every sword swing at the exact approved swing timing
            if (!slashVfxFiredThisSwing && norm >= Mathf.Max(0.08f, activeStartNorm - 0.03f))
            {
                slashVfxFiredThisSwing = true;
                FirePlayerSwordSlashVfx(activeAttack);
            }

            // Live blade hit window: isolated Hit Slash (HitConfirmedSlashVfx) fires ONLY on confirmed valid hits
            if (norm >= activeStartNorm && norm <= activeEndNorm)
            {
                EvaluateLiveBladeHits();
            }

            // Early combo chain transition out of recovery
            if (queuedNextSlash && norm >= activeEndNorm + 0.14f)
            {
                queuedNextSlash = false;
                PlayerSwordAttackKind nextKind = comboStepIndex switch
                {
                    0 => PlayerSwordAttackKind.SlashRightToLeft,
                    1 => PlayerSwordAttackKind.SlashRisingBackhand,
                    _ => PlayerSwordAttackKind.HeavyOverheadFinisher
                };
                comboStepIndex = (comboStepIndex + 1) % 3;
                StartSwing(nextKind, transform.forward, null);
                return;
            }

            if (attackTimer >= attackDuration)
            {
                activeAttack = PlayerSwordAttackKind.None;
                attackTimer = 0f;
                activeSwingId = 0;
                activeSwingIsCrit = false;
                hasPrevBladeSample = false;
                hitTargetIdsThisSwing.Clear();
                comboWindowResetTimer = comboChainGraceSec;
            }
        }

        private void StartSwing(PlayerSwordAttackKind kind, Vector3 aimDir, Transform lockedTarget)
        {
            activeAttack = kind;
            activeSwingId = ++nextSwingId;
            activeSwingIsCrit = forceNextSwingCrit || kind == PlayerSwordAttackKind.DeflectCounterSlash;
            forceNextSwingCrit = false;
            attackTimer = 0f;
            queuedNextSlash = false;
            hasPrevBladeSample = false;
            slashVfxFiredThisSwing = false;
            hitTargetIdsThisSwing.Clear();

            switch (kind)
            {
                case PlayerSwordAttackKind.SlashRightToLeft:
                    attackDuration = 0.56f;
                    activeStartNorm = 0.24f;
                    activeEndNorm = 0.52f;
                    break;
                case PlayerSwordAttackKind.SlashRisingBackhand:
                    attackDuration = 0.54f;
                    activeStartNorm = 0.22f;
                    activeEndNorm = 0.52f;
                    break;
                case PlayerSwordAttackKind.HeavyOverheadFinisher:
                    attackDuration = 0.78f;
                    activeStartNorm = 0.34f;
                    activeEndNorm = 0.58f;
                    break;
                case PlayerSwordAttackKind.DeflectCounterSlash:
                    attackDuration = 0.52f;
                    activeStartNorm = 0.18f;
                    activeEndNorm = 0.48f;
                    break;
            }

            Vector3 dir = aimDir;
            if (lockedTarget != null)
            {
                Vector3 toTarget = lockedTarget.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f) dir = toTarget.normalized;
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            swingForwardDir = dir.normalized;
            transform.rotation = Quaternion.LookRotation(swingForwardDir, Vector3.up);

            bool isHeavy = kind == PlayerSwordAttackKind.HeavyOverheadFinisher || kind == PlayerSwordAttackKind.DeflectCounterSlash;
            if (Application.isPlaying) feedbackVfx?.PlaySwordSwingAudio(isHeavy);

            DevLog.Action("WeaponCombat", "SwordSwingStart", $"kind={kind} weapon={equipment?.EquippedWeapon?.weaponId}");
        }

        private void EvaluateLiveBladeHits()
        {
            Vector3 curBase;
            Vector3 curTip;
            if (equipment == null || !equipment.TryGetActiveBladeSegment(out curBase, out curTip))
            {
                curBase = transform.position + Vector3.up * 1.15f + transform.forward * 0.3f;
                curTip = transform.position + Vector3.up * 1.15f + transform.forward * 1.9f;
            }

            WeaponDefinition def = equipment != null ? equipment.EquippedWeapon : null;
            float bladeRadius = def != null ? def.bladeHitRadius : 0.44f;

            Vector3 sweepCenter = Vector3.Lerp(curBase, curTip, 0.55f);
            float sweepRadius = Vector3.Distance(curBase, curTip) * 0.65f + bladeRadius + 0.55f;

            int count = Physics.OverlapSphereNonAlloc(sweepCenter, sweepRadius, overlapScratch, targetMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlapScratch[i];
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;

                if (!TestBladeOverlap(col, curBase, curTip, bladeRadius, out Vector3 contactPt)) continue;

                bool isHeavy = activeAttack == PlayerSwordAttackKind.HeavyOverheadFinisher ||
                               activeAttack == PlayerSwordAttackKind.DeflectCounterSlash;
                float impulse = def != null
                    ? (isHeavy ? def.heavyAttackImpulse : def.lightAttackImpulse)
                    : (isHeavy ? 1.35f : 0.92f);
                float rawDamage = activeAttack == PlayerSwordAttackKind.DeflectCounterSlash
                    ? deflectCounterDamage
                    : (isHeavy ? heavyAttackDamage : lightAttackDamage);
                float hitstopSec = isHeavy ? 0.064f : 0.042f;

                Vector3 impactDir = col.bounds.center - transform.position;
                impactDir.y = 0f;
                if (impactDir.sqrMagnitude < 1e-4f) impactDir = swingForwardDir;
                impactDir.Normalize();

                bool accepted = CombatHitResolver.TryResolveColliderHit(
                    candidateCollider: col,
                    attackerRoot: transform,
                    attackerFaction: attackerFaction,
                    swingId: activeSwingId,
                    hitPoint: contactPt,
                    hitNormal: -impactDir,
                    attackDirection: impactDir,
                    rawDamage: rawDamage,
                    impulseStrength: impulse,
                    hitstopSec: hitstopSec,
                    isCrit: activeSwingIsCrit,
                    forceHeavyStagger: isHeavy,
                    allowFriendlyFire: allowFriendlyFire,
                    hitTargetIdsThisSwing: hitTargetIdsThisSwing,
                    out CombatHitResult hitResult);

                if (!accepted)
                {
                    // Optionally present blocked-hit slash ONLY if HitConfirmedSlashVfx.SpawnOnBlockedHit was explicitly enabled
                    if (hitResult.WasBlocked && hitSlashVfx != null && hitSlashVfx.SpawnOnBlockedHit)
                    {
                        PresentConfirmedHitSlash(in hitResult);
                    }
                    continue;
                }

                totalConfirmedHits++;
                OnHitConfirmed?.Invoke(hitResult);
                PresentConfirmedHitSlash(in hitResult);

                if (Application.isPlaying)
                {
                    CameraImpulseFeedback.Active?.AddVerticalImpact(isHeavy ? 0.062f : 0.036f);
                    feedbackVfx?.PlaySwordHitImpact(hitResult.HitPoint, hitResult.HitNormal, isHeavy);
                }

                DevLog.Action("WeaponCombat", "SwordHitConfirmed",
                    $"swing={hitResult.SwingId} kind={activeAttack} target={(hitResult.TargetRoot != null ? hitResult.TargetRoot.name : "none")} " +
                    $"dmg={hitResult.DamageDealt:F1} crit={hitResult.IsCrit} kill={hitResult.WasKillingBlow} push={hitResult.ReactionReport.AppliedPushbackSpeed:F2}");
            }

            prevBladeBaseWS = curBase;
            prevBladeTipWS = curTip;
            hasPrevBladeSample = true;
        }

        private void FirePlayerSwordSlashVfx(PlayerSwordAttackKind kind)
        {
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>();
            if (swordSlashVfx == null) return;

            ResolvePlayerSlashSpec(
                kind,
                out SwordSlashSettings settings,
                out Vector3 localOffset,
                out Vector3 localEuler,
                out float radius,
                out float dur,
                out bool clockwise);

            var req = new SwordSlashRequest
            {
                AnchorTransform = transform,
                WorldOriginFallback = transform.position,
                WorldRotationFallback = transform.rotation,
                LocalOriginOffset = localOffset,
                LocalPlaneEuler = localEuler,
                Radius = radius,
                DurationSec = dur,
                Clockwise = clockwise,
                Settings = settings
            };
            swordSlashVfx.PlaySlash(in req);
        }

        private void ResolvePlayerSlashSpec(
            PlayerSwordAttackKind kind,
            out SwordSlashSettings settings,
            out Vector3 localOffset,
            out Vector3 localEuler,
            out float radius,
            out float dur,
            out bool clockwise)
        {
            switch (kind)
            {
                case PlayerSwordAttackKind.SlashRightToLeft:
                    settings = swordSlashVfx.ResolveSettings(lightSlashPreset, SwordSlashStyleKind.PlayerAzure);
                    localOffset = new Vector3(0f, 1.14f, 0.22f);
                    localEuler = new Vector3(4f, 0f, -10f);
                    radius = 1.60f;
                    dur = 0.40f;
                    clockwise = false;
                    break;
                case PlayerSwordAttackKind.SlashRisingBackhand:
                    settings = swordSlashVfx.ResolveSettings(lightSlashPreset, SwordSlashStyleKind.PlayerAzure);
                    localOffset = new Vector3(0f, 1.10f, 0.24f);
                    localEuler = new Vector3(-10f, 0f, 20f);
                    radius = 1.62f;
                    dur = 0.40f;
                    clockwise = true;
                    break;
                case PlayerSwordAttackKind.HeavyOverheadFinisher:
                    settings = swordSlashVfx.ResolveSettings(heavySlashPreset, SwordSlashStyleKind.HeavyGold);
                    localOffset = new Vector3(0.06f, 1.24f, 0.32f);
                    localEuler = new Vector3(0f, -8f, 78f);
                    radius = 1.75f;
                    dur = 0.46f;
                    clockwise = true;
                    break;
                default: // DeflectCounterSlash
                    settings = swordSlashVfx.ResolveSettings(deflectCounterSlashPreset, SwordSlashStyleKind.DeflectCounter);
                    localOffset = new Vector3(0f, 1.16f, 0.28f);
                    localEuler = new Vector3(-6f, 0f, 14f);
                    radius = 1.72f;
                    dur = 0.40f;
                    clockwise = true;
                    break;
            }
        }

        private void PresentConfirmedHitSlash(in CombatHitResult hitResult)
        {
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

        private bool TestBladeOverlap(Collider col, Vector3 curBase, Vector3 curTip, float radius, out Vector3 contactPt)
        {
            contactPt = Vector3.zero;
            int samples = 4;
            for (int i = 0; i <= samples; i++)
            {
                Vector3 pt = Vector3.Lerp(curBase, curTip, i / (float)samples);
                Vector3 closest = col.ClosestPoint(pt);
                if ((closest - pt).sqrMagnitude <= radius * radius)
                {
                    contactPt = closest;
                    return true;
                }
            }

            if (hasPrevBladeSample)
            {
                for (int i = 1; i <= 3; i++)
                {
                    Vector3 pt = Vector3.Lerp(prevBladeTipWS, curTip, i / 3f);
                    Vector3 closest = col.ClosestPoint(pt);
                    if ((closest - pt).sqrMagnitude <= radius * radius)
                    {
                        contactPt = closest;
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
