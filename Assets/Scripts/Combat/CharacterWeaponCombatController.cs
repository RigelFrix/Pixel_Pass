using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;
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

        [Header("Timing & Reach")]
        [SerializeField] private LayerMask targetMask = ~0;
        [SerializeField] private float comboChainGraceSec = 0.42f;
        [SerializeField] private float forwardStepSpeed = 3.2f;

        private readonly Collider[] overlapScratch = new Collider[24];
        private readonly HashSet<ICombatImpactReceiver> hitTargetsThisSwing = new();

        private PlayerSwordAttackKind activeAttack = PlayerSwordAttackKind.None;
        private float attackTimer;
        private float attackDuration;
        private float activeStartNorm;
        private float activeEndNorm;
        private float comboWindowResetTimer;
        private int comboStepIndex;
        private bool queuedNextSlash;
        private bool hasPrevBladeSample;
        private Vector3 prevBladeBaseWS;
        private Vector3 prevBladeTipWS;
        private Vector3 swingForwardDir = Vector3.forward;
        private int totalConfirmedHits;

        public PlayerSwordAttackKind ActiveAttack => activeAttack;
        public bool IsSwinging => activeAttack != PlayerSwordAttackKind.None;
        public float AttackNorm01 => attackDuration > 1e-4f ? Mathf.Clamp01(attackTimer / attackDuration) : 0f;
        public bool IsInActiveHitWindow => IsSwinging && AttackNorm01 >= activeStartNorm && AttackNorm01 <= activeEndNorm;
        public int TotalConfirmedHits => totalConfirmedHits;
        public Vector3 LastSwingForwardDir => swingForwardDir;

        public void Configure(
            CharacterEquipmentController equip,
            CharacterParryController parry,
            ParryDeflectionFeedbackVfx vfx = null)
        {
            if (equip != null) equipment = equip;
            if (parry != null) parryController = parry;
            if (vfx != null) feedbackVfx = vfx;
        }

        private void Awake()
        {
            if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
            if (parryController == null) parryController = GetComponent<CharacterParryController>();
            if (feedbackVfx == null) feedbackVfx = GetComponent<ParryDeflectionFeedbackVfx>();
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
            queuedNextSlash = false;
            hasPrevBladeSample = false;
            hitTargetsThisSwing.Clear();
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
                hasPrevBladeSample = false;
                hitTargetsThisSwing.Clear();
                comboWindowResetTimer = comboChainGraceSec;
            }
        }

        private void StartSwing(PlayerSwordAttackKind kind, Vector3 aimDir, Transform lockedTarget)
        {
            activeAttack = kind;
            attackTimer = 0f;
            queuedNextSlash = false;
            hasPrevBladeSample = false;
            hitTargetsThisSwing.Clear();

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

                ICombatImpactReceiver receiver = col.GetComponentInParent<ICombatImpactReceiver>();
                if (receiver == null || hitTargetsThisSwing.Contains(receiver)) continue;

                if (!TestBladeOverlap(col, curBase, curTip, bladeRadius, out Vector3 contactPt)) continue;

                hitTargetsThisSwing.Add(receiver);
                totalConfirmedHits++;

                bool isHeavy = activeAttack == PlayerSwordAttackKind.HeavyOverheadFinisher ||
                               activeAttack == PlayerSwordAttackKind.DeflectCounterSlash;
                float impulse = def != null
                    ? (isHeavy ? def.heavyAttackImpulse : def.lightAttackImpulse)
                    : (isHeavy ? 1.35f : 0.92f);

                Vector3 impactDir = (col.bounds.center - transform.position);
                impactDir.y = 0f;
                if (impactDir.sqrMagnitude < 1e-4f) impactDir = swingForwardDir;
                impactDir.Normalize();

                var hit = new CombatImpactHit
                {
                    ContactWorldPos = contactPt,
                    SurfaceNormal = -impactDir,
                    ImpactDirection = impactDir,
                    AttackerWorldPos = transform.position,
                    ImpulseStrength = impulse,
                    HitstopSec = isHeavy ? 0.064f : 0.042f,
                    AttackerRoot = transform,
                    ForceHeavyStaggerOverride = isHeavy
                };

                CombatImpactReactionReport report = receiver.ReceiveCombatImpact(in hit);
                if (report.Accepted && Application.isPlaying)
                {
                    CameraImpulseFeedback.Active?.AddVerticalImpact(isHeavy ? 0.062f : 0.036f);
                    feedbackVfx?.PlaySwordHitImpact(contactPt, -impactDir, isHeavy);
                }

                DevLog.Action("WeaponCombat", "SwordHitConfirmed",
                    $"kind={activeAttack} target={col.transform.root.name} heavy={isHeavy} push={report.AppliedPushbackSpeed:F2}");
            }

            prevBladeBaseWS = curBase;
            prevBladeTipWS = curTip;
            hasPrevBladeSample = true;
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
