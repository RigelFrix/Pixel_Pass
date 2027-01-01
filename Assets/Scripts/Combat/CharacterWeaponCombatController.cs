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
    /// using subdivided swept blade-segment narrow-phase collision (<see cref="SweptBladeCollisionUtility"/>)
    /// against valid targets via <see cref="CombatHitResolver"/> without replacing unarmed locomotion or kick/punch combat.
    /// Runs at execution order 155 so Play Mode <c>LateUpdate</c> evaluates live blade geometry strictly after
    /// <see cref="CharacterSwordPoseDriver"/> (132) and <see cref="HumanoidWeaponMount"/> (150) pose the weapon,
    /// and before <see cref="HitConfirmedSlashVfx"/> (166) renders the frame.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(155)]
    [AddComponentMenu("Ethereal Star/Combat/Character Weapon Combat Controller")]
    public sealed class CharacterWeaponCombatController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterEquipmentController equipment;
        [SerializeField] private CharacterCombatStanceController stanceController;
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

        [Header("Collision Validation & Debug")]
        [Tooltip("Development-only fallback if equipped blade markers are unavailable. OFF by default so production combat fails closed.")]
        [SerializeField] private bool allowDevProximityFallback = false;
        [Tooltip("Optional temporary collision debug visualization (previous/current blade, swept volume, candidates, contact/normal, near misses). Disabled by default.")]
        [SerializeField] private bool debugCollisionVisualization = false;

        private readonly Collider[] overlapScratch = new Collider[32];
        private readonly HashSet<int> hitTargetIdsThisSwing = new();
        private readonly BladeCollisionDebugTrace debugTrace = new();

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
        private bool pendingLateUpdateHitEval;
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
        public bool AllowDevProximityFallback { get => allowDevProximityFallback; set => allowDevProximityFallback = value; }
        public bool DebugCollisionVisualization { get => debugCollisionVisualization; set => debugCollisionVisualization = value; }

        public void Configure(
            CharacterEquipmentController equip,
            CharacterParryController parry,
            ParryDeflectionFeedbackVfx vfx = null,
            SwordSlashVfx slashVfx = null,
            SwordSlashVfxPreset lightPreset = null,
            SwordSlashVfxPreset heavyPreset = null,
            SwordSlashVfxPreset counterPreset = null,
            HitConfirmedSlashVfx confirmedHitSlashVfx = null,
            CharacterCombatStanceController stance = null)
        {
            if (equip != null) equipment = equip;
            if (parry != null) parryController = parry;
            if (vfx != null) feedbackVfx = vfx;
            if (slashVfx != null) swordSlashVfx = slashVfx;
            if (lightPreset != null) lightSlashPreset = lightPreset;
            if (heavyPreset != null) heavySlashPreset = heavyPreset;
            if (counterPreset != null) deflectCounterSlashPreset = counterPreset;
            if (confirmedHitSlashVfx != null) hitSlashVfx = confirmedHitSlashVfx;
            if (stance != null) stanceController = stance;
        }

        private void Awake()
        {
            if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
            if (stanceController == null) stanceController = GetComponent<CharacterCombatStanceController>();
            if (parryController == null) parryController = GetComponent<CharacterParryController>();
            if (feedbackVfx == null) feedbackVfx = GetComponent<ParryDeflectionFeedbackVfx>() ?? GetComponentInChildren<ParryDeflectionFeedbackVfx>(true);
            if (swordSlashVfx == null) swordSlashVfx = GetComponent<SwordSlashVfx>() ?? GetComponentInChildren<SwordSlashVfx>(true);
            if (hitSlashVfx == null) hitSlashVfx = GetComponent<HitConfirmedSlashVfx>() ?? GetComponentInChildren<HitConfirmedSlashVfx>(true);
        }

        private void Update()
        {
            // Sekiro-style responsive cancel: pressing parry cancels late swing recovery immediately!
            if (IsSwinging && parryController != null && parryController.IsInPerfectDeflectWindow)
            {
                CancelActiveSwing();
                return;
            }

            StepWeaponCombat(Time.deltaTime, deferBladeEvaluationToLateUpdate: true);
        }

        private void LateUpdate()
        {
            if (pendingLateUpdateHitEval)
            {
                pendingLateUpdateHitEval = false;
                if (IsSwinging && IsInActiveHitWindow)
                {
                    EvaluateLiveBladeHits();
                }
            }

            if (debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled)
            {
                debugTrace.DrawRuntimeDebugLines(Time.time);
            }
        }

        private void OnDrawGizmos()
        {
            if (debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled)
            {
                debugTrace.DrawGizmos(Application.isPlaying ? Time.time : 0f);
            }
        }

        /// <summary>
        /// Attempts to handle a primary attack (LMB) using the currently equipped weapon.
        /// Returns false when unarmed so existing kick-combo / Nuke Punch LMB routing runs untouched!
        /// </summary>
        public bool TryHandleEquippedPrimaryAttack(Vector3 aimDirection, Transform lockedTarget = null)
        {
            if (stanceController != null && (!stanceController.IsArmed || !stanceController.ActiveCapabilities.canUseWeaponCombo)) return false;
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
            bool canDeflectCounter = stanceController == null || stanceController.ActiveCapabilities.canDeflectCounter;
            bool isDeflectCounter = canDeflectCounter && parryController != null && parryController.CanCancelIntoCounterAttack;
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

        public void ResetCombatStateOnStanceChange()
        {
            CancelActiveSwing();
            comboWindowResetTimer = 0f;
            comboStepIndex = 0;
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
            pendingLateUpdateHitEval = false;
            hitTargetIdsThisSwing.Clear();
        }

        /// <summary>Deterministic combat step (used by Update and EditMode tests).</summary>
        public void StepWeaponCombat(float dt, bool deferBladeEvaluationToLateUpdate = false)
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
                if (deferBladeEvaluationToLateUpdate)
                {
                    pendingLateUpdateHitEval = true;
                }
                else
                {
                    EvaluateLiveBladeHits();
                }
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
                pendingLateUpdateHitEval = false;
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
            Vector3 curBase = Vector3.zero;
            Vector3 curTip = Vector3.zero;
            bool hasBlade = equipment != null && equipment.TryGetActiveBladeSegment(out curBase, out curTip);
            if (!hasBlade)
            {
                if (!allowDevProximityFallback)
                {
                    hasPrevBladeSample = false;
                    return;
                }
                curBase = transform.position + Vector3.up * 1.15f + transform.forward * 0.25f;
                curTip = transform.position + Vector3.up * 1.15f + transform.forward * 1.15f;
            }

            WeaponDefinition def = equipment != null ? equipment.EquippedWeapon : null;
            float bladeRadius = Mathf.Max(
                SweptBladeCollisionUtility.MinBladeRadius,
                def != null ? def.bladeHitRadius : SweptBladeCollisionUtility.DefaultPhysicalBladeRadius);

            SweptBladeCollisionUtility.ComputeSweptBroadPhaseSphere(
                hasPrevBladeSample,
                prevBladeBaseWS,
                prevBladeTipWS,
                curBase,
                curTip,
                bladeRadius,
                out Vector3 sweepCenter,
                out float sweepRadius);

            int count = Physics.OverlapSphereNonAlloc(sweepCenter, sweepRadius, overlapScratch, targetMask, QueryTriggerInteraction.Ignore);

            bool recordDebug = debugCollisionVisualization || SweptBladeCollisionUtility.GlobalDebugDrawEnabled;
            bool anyConfirmedHit = false;
            Vector3 debugHitPt = Vector3.zero;
            Vector3 debugHitNormal = Vector3.up;
            Vector3 debugAttackDir = swingForwardDir;
            bool hasDebugNearMiss = false;
            float bestNearMissGap = float.MaxValue;
            Vector3 nearMissBladePt = curTip;
            Vector3 nearMissSurfPt = curTip;
            bool hasDebugCandidateBounds = false;
            Bounds debugCandidateBounds = default;

            bool isHeavy = activeAttack == PlayerSwordAttackKind.HeavyOverheadFinisher ||
                           activeAttack == PlayerSwordAttackKind.DeflectCounterSlash;
            float impulse = def != null
                ? (isHeavy ? def.heavyAttackImpulse : def.lightAttackImpulse)
                : (isHeavy ? 1.35f : 0.92f);
            float rawDamage = activeAttack == PlayerSwordAttackKind.DeflectCounterSlash
                ? deflectCounterDamage
                : (isHeavy ? heavyAttackDamage : lightAttackDamage);
            float hitstopSec = isHeavy ? 0.064f : 0.042f;

            for (int i = 0; i < count; i++)
            {
                Collider col = overlapScratch[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;

                // Narrow-phase subdivided swept-blade intersection (broad-phase overlap alone NEVER confirms a hit!)
                if (!SweptBladeCollisionUtility.TryTestSweptBladeAgainstCollider(
                        col,
                        hasPrevBladeSample,
                        prevBladeBaseWS,
                        prevBladeTipWS,
                        curBase,
                        curTip,
                        bladeRadius,
                        swingForwardDir,
                        out SweptBladeContact contact,
                        out float nearMissGap,
                        out Vector3 nmBlade,
                        out Vector3 nmSurf))
                {
                    if (recordDebug && nearMissGap < bestNearMissGap)
                    {
                        bestNearMissGap = nearMissGap;
                        nearMissBladePt = nmBlade;
                        nearMissSurfPt = nmSurf;
                        hasDebugNearMiss = true;
                        debugCandidateBounds = SweptBladeCollisionUtility.ComputeLiveColliderBounds(col);
                        hasDebugCandidateBounds = true;
                    }
                    continue;
                }

                bool accepted = CombatHitResolver.TryResolveColliderHit(
                    candidateCollider: col,
                    attackerRoot: transform,
                    attackerFaction: attackerFaction,
                    swingId: activeSwingId,
                    hitPoint: contact.ContactPoint,
                    hitNormal: contact.SurfaceNormal,
                    attackDirection: contact.AttackDirection,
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

                anyConfirmedHit = true;
                debugHitPt = hitResult.HitPoint;
                debugHitNormal = hitResult.HitNormal;
                debugAttackDir = hitResult.AttackDirection;
                if (recordDebug)
                {
                    debugCandidateBounds = SweptBladeCollisionUtility.ComputeLiveColliderBounds(col);
                    hasDebugCandidateBounds = true;
                }

                totalConfirmedHits++;
                swordSlashVfx?.NotifyHitConfirmedYield(hitResult.SwingId);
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

            if (recordDebug)
            {
                debugTrace.Record(new BladeCollisionDebugEntry
                {
                    Valid = true,
                    ExpireTime = (Application.isPlaying ? Time.time : 0f) + 0.35f,
                    PrevBase = prevBladeBaseWS,
                    PrevTip = prevBladeTipWS,
                    CurBase = curBase,
                    CurTip = curTip,
                    HasPrevious = hasPrevBladeSample,
                    BladeRadius = bladeRadius,
                    SubstepCount = SweptBladeCollisionUtility.ComputeTemporalSubsteps(hasPrevBladeSample, prevBladeBaseWS, prevBladeTipWS, curBase, curTip, bladeRadius),
                    ConfirmedHit = anyConfirmedHit,
                    ContactPoint = debugHitPt,
                    SurfaceNormal = debugHitNormal,
                    AttackDirection = debugAttackDir,
                    HasNearMiss = !anyConfirmedHit && hasDebugNearMiss,
                    NearMissBladePoint = nearMissBladePt,
                    NearMissSurfacePoint = nearMissSurfPt,
                    NearMissGap = bestNearMissGap,
                    CandidateBounds = debugCandidateBounds,
                    HasCandidateBounds = hasDebugCandidateBounds
                });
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
                out SwordSlashDirectionProfile directionProfile,
                out bool mirrorDirection,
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
                DirectionProfile = directionProfile,
                MirrorDirection = mirrorDirection,
                SwingId = activeSwingId,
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
            out SwordSlashDirectionProfile directionProfile,
            out bool mirrorDirection,
            out Vector3 localOffset,
            out Vector3 localEuler,
            out float radius,
            out float dur,
            out bool clockwise)
        {
            switch (kind)
            {
                case PlayerSwordAttackKind.SlashRightToLeft:
                    // Matches CharacterSwordPoseDriver: high-right windup sweeping diagonally down-left across chest
                    settings = swordSlashVfx.ResolveSettings(lightSlashPreset, SwordSlashStyleKind.PlayerAzure);
                    directionProfile = SwordSlashDirectionProfile.DiagonalDescending;
                    mirrorDirection = true;
                    localOffset = new Vector3(0f, 1.14f, 0.22f);
                    localEuler = Vector3.zero;
                    radius = 1.60f;
                    dur = 0.22f;
                    clockwise = false;
                    break;
                case PlayerSwordAttackKind.SlashRisingBackhand:
                    // Matches CharacterSwordPoseDriver: low-left windup rising diagonally up-right
                    settings = swordSlashVfx.ResolveSettings(lightSlashPreset, SwordSlashStyleKind.PlayerAzure);
                    directionProfile = SwordSlashDirectionProfile.DiagonalAscending;
                    mirrorDirection = false;
                    localOffset = new Vector3(0f, 1.10f, 0.24f);
                    localEuler = Vector3.zero;
                    radius = 1.62f;
                    dur = 0.22f;
                    clockwise = true;
                    break;
                case PlayerSwordAttackKind.HeavyOverheadFinisher:
                    // Matches CharacterSwordPoseDriver: vertical overhead downward cleave
                    settings = swordSlashVfx.ResolveSettings(heavySlashPreset, SwordSlashStyleKind.HeavyGold);
                    directionProfile = SwordSlashDirectionProfile.Vertical;
                    mirrorDirection = false;
                    localOffset = new Vector3(0.06f, 1.24f, 0.32f);
                    localEuler = Vector3.zero;
                    radius = 1.75f;
                    dur = 0.24f;
                    clockwise = true;
                    break;
                default: // DeflectCounterSlash
                    // Crisp horizontal retaliatory counter-cut
                    settings = swordSlashVfx.ResolveSettings(deflectCounterSlashPreset, SwordSlashStyleKind.DeflectCounter);
                    directionProfile = SwordSlashDirectionProfile.Horizontal;
                    mirrorDirection = false;
                    localOffset = new Vector3(0f, 1.16f, 0.28f);
                    localEuler = Vector3.zero;
                    radius = 1.72f;
                    dur = 0.20f;
                    clockwise = true;
                    break;
            }
        }

        private void PresentConfirmedHitSlash(in CombatHitResult hitResult)
        {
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
    }
}
