using System.Collections.Generic;
using EtherealStar.CameraRig;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;

namespace EtherealStar.Npc
{
    public enum NpcAiState
    {
        Idle = 0,
        Approach = 1,
        CombatSpacing = 2,
        TurnInPlace = 3,
        Attacking = 4,
        SpecialAbility = 5,
        Staggered = 6
    }

    /// <summary>
    /// High-level Soulslike combat AI coordinator for humanoid NPCs.
    /// Decides engagement, approach gait, deliberate circling/repositioning within preferred combat
    /// distance, natural turning, weapon-style stance transitions (1H / 2H / Dual-Wield), and
    /// distance/cooldown-aware melee &amp; special-ability selection while delegating movement to
    /// <see cref="HumanoidNpcMotor"/>, execution to <see cref="HumanoidNpcCombatExecutor"/>, and
    /// presentation to <see cref="HumanoidNpcAnimationDriver"/>.
    /// Integrates directly with <see cref="ICombatImpactReceiver"/>, <see cref="IDodgeableThreat"/>,
    /// and <see cref="ICameraCombatActor"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/NPC/Humanoid NPC Brain")]
    public sealed class HumanoidNpcBrain : MonoBehaviour, ICombatImpactReceiver, ICombatDeflectableAttacker, IDodgeableThreat, ICameraCombatActor
    {
        [Header("Configuration & Modular Components")]
        [SerializeField] private HumanoidNpcCombatConfig config;
        [SerializeField] private HumanoidNpcMotor motor;
        [SerializeField] private HumanoidNpcCombatExecutor combatExecutor;
        [SerializeField] private HumanoidNpcAnimationDriver animationDriver;
        [SerializeField] private Transform lockOnFocusPoint;

        [Header("Weapon Handling & Behavior Controls")]
        [Tooltip("Primary weapon stance held during combat locomotion (1H, 2H, Dual-Wield, or Unarmed).")]
        [SerializeField] private NpcWeaponHandlingStyle primaryHandlingStyle = NpcWeaponHandlingStyle.TwoHanded;

        [Tooltip("Allows bastard swords / cleavers to mix weighty Two-Handed slams/whirlwinds with agile One-Handed slashes.")]
        [SerializeField] private bool allowMixedOneAndTwoHanded = false;

        [Tooltip("When enabled, NPC actively detects, spaces, circles, and spars with the player. Disable for passive punching-bag mode.")]
        [SerializeField] private bool combatAiEnabled = true;

        [SerializeField] private Transform explicitTarget;

        private readonly List<NpcAttackDefinition> candidateAttacks = new(8);

        private Transform activeTarget;
        private NpcAiState aiState = NpcAiState.Idle;
        private int strafeSign = 1; // -1 left, 0 pause, +1 right
        private float strafeDecisionTimer;
        private float attackDecisionTimer;
        private float rearAttackDecisionTimer;
        private string lastSelectedAttackId = string.Empty;
        private uint rngState = 0x51A7F31Bu;
        private bool initialized;

        public NpcAiState AiState => aiState;
        public HumanoidNpcCombatConfig Config => config;
        public HumanoidNpcMotor Motor => motor;
        public HumanoidNpcCombatExecutor CombatExecutor => combatExecutor;
        public HumanoidNpcAnimationDriver AnimationDriver => animationDriver;
        public NpcWeaponHandlingStyle PrimaryHandlingStyle => primaryHandlingStyle;
        public bool AllowMixedOneAndTwoHanded => allowMixedOneAndTwoHanded;
        public bool CombatAiEnabled
        {
            get => combatAiEnabled;
            set => combatAiEnabled = value;
        }

        public Vector3 CurrentImpactVelocity => motor != null ? motor.KnockbackVelocity : Vector3.zero;
        public float CurrentRecoilIntensity01 => animationDriver != null ? animationDriver.CurrentRecoilIntensity01 : 0f;

        public void Configure(
            HumanoidNpcCombatConfig combatConfig,
            HumanoidNpcMotor npcMotor,
            HumanoidNpcCombatExecutor executor,
            HumanoidNpcAnimationDriver animDriver,
            Transform focusPoint = null)
        {
            if (combatConfig != null) config = combatConfig;
            if (npcMotor != null) motor = npcMotor;
            if (executor != null) combatExecutor = executor;
            if (animDriver != null) animationDriver = animDriver;
            if (focusPoint != null) lockOnFocusPoint = focusPoint;

            HumanoidWeaponMount mount = GetComponent<HumanoidWeaponMount>();
            SwordSlashVfx slashVfx = GetComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            motor?.Configure(config);
            combatExecutor?.Configure(config, motor, animationDriver, mount, slashVfx, hitSlashVfx);
            animationDriver?.Configure(null, motor, config, mount);
            animationDriver?.SetWeaponHandlingStyle(primaryHandlingStyle);
        }

        public void SetWeaponHandlingProfile(NpcWeaponHandlingStyle primaryStyle, bool allowMixed1HAnd2H)
        {
            primaryHandlingStyle = primaryStyle;
            allowMixedOneAndTwoHanded = allowMixed1HAnd2H;
            animationDriver?.SetWeaponHandlingStyle(primaryHandlingStyle);
        }

        public void SetTarget(Transform target)
        {
            explicitTarget = target;
            activeTarget = target;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            DodgeThreatRegistry.Register(this);
            CameraCombatRegistry.Register(this);
        }

        private void OnDisable()
        {
            DodgeThreatRegistry.Unregister(this);
            CameraCombatRegistry.Unregister(this);
        }

        private void Update()
        {
            StepNpc(Time.deltaTime, deferBladeEvaluationToLateUpdate: true);
        }

        public void EnsureInitialized()
        {
            if (initialized) return;

            if (config == null) config = HumanoidNpcCombatConfig.CreateRuntimeDefault();
            if (motor == null) motor = GetComponent<HumanoidNpcMotor>() ?? gameObject.AddComponent<HumanoidNpcMotor>();
            if (animationDriver == null) animationDriver = GetComponent<HumanoidNpcAnimationDriver>() ?? gameObject.AddComponent<HumanoidNpcAnimationDriver>();
            if (combatExecutor == null) combatExecutor = GetComponent<HumanoidNpcCombatExecutor>() ?? gameObject.AddComponent<HumanoidNpcCombatExecutor>();
            if (lockOnFocusPoint == null) lockOnFocusPoint = transform.Find("LockOnFocus");

            HumanoidWeaponMount mount = GetComponent<HumanoidWeaponMount>();
            SwordSlashVfx slashVfx = GetComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlashVfx = GetComponent<HitConfirmedSlashVfx>();
            motor.Configure(config);
            motor.EnsureInitialized();
            animationDriver.Configure(null, motor, config, mount);
            animationDriver.SetWeaponHandlingStyle(primaryHandlingStyle);
            combatExecutor.Configure(config, motor, animationDriver, mount, slashVfx, hitSlashVfx);

            rngState ^= (uint)(GetInstanceID() * 2654435761u);
            if (rngState == 0u) rngState = 0x51A7F31Bu;
            strafeSign = (NextFloat01() >= 0.5f) ? 1 : -1;
            strafeDecisionTimer = 1.6f;
            attackDecisionTimer = 0.75f;
            initialized = true;
        }

        /// <summary>
        /// Deterministic full NPC simulation tick (called by Update and directly testable in EditMode).
        /// </summary>
        public void StepNpc(float dt, bool deferBladeEvaluationToLateUpdate = false)
        {
            if (dt <= 0f) return;
            EnsureInitialized();

            ResolveTargetIfNeeded();

            // 1. If staggered or executing an active attack/special ability, combat executor owns movement & phase
            if (combatExecutor.IsBusy)
            {
                combatExecutor.StepCombat(dt, activeTarget, deferBladeEvaluationToLateUpdate);
                aiState = combatExecutor.IsStaggered
                    ? NpcAiState.Staggered
                    : (combatExecutor.ActiveAttack != null && combatExecutor.ActiveAttack.isSpecialAbility
                        ? NpcAiState.SpecialAbility
                        : NpcAiState.Attacking);

                animationDriver.SetCombatStance(aiState != NpcAiState.Idle);
                if (combatExecutor.ActiveAttack != null)
                {
                    animationDriver.SetWeaponHandlingStyle(combatExecutor.ActiveAttack.handlingStyle);
                }
                animationDriver.StepPresentation(dt);
                return;
            }

            combatExecutor.StepCombat(dt, activeTarget, deferBladeEvaluationToLateUpdate);
            animationDriver.SetWeaponHandlingStyle(primaryHandlingStyle);

            // 2. Passive sparring mode: hold position, face nearby player gently, stay receptive to impacts
            if (!combatAiEnabled)
            {
                aiState = NpcAiState.Idle;
                Vector3 passiveFace = Vector3.zero;
                if (activeTarget != null)
                {
                    Vector3 toT = activeTarget.position - transform.position;
                    toT.y = 0f;
                    if (toT.sqrMagnitude > 0.25f && toT.sqrMagnitude <= config.locomotion.detectionRange * config.locomotion.detectionRange)
                    {
                        passiveFace = toT.normalized;
                    }
                }
                motor.StepLocomotion(Vector3.zero, passiveFace, config.locomotion.idleTurnRateDeg, activeTarget, dt);
                animationDriver.SetCombatStance(false);
                animationDriver.StepPresentation(dt);
                return;
            }

            // 3. Target acquisition / disengagement evaluation
            if (activeTarget == null)
            {
                StepIdleState(dt);
                return;
            }

            NpcLocomotionProfile loco = config.locomotion;
            Vector3 toTarget = activeTarget.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            Vector3 dirToTarget = dist > 1e-4f ? toTarget / dist : transform.forward;

            if (aiState == NpcAiState.Idle)
            {
                if (dist <= loco.detectionRange)
                {
                    aiState = dist > loco.preferredMaxDistance ? NpcAiState.Approach : NpcAiState.CombatSpacing;
                    attackDecisionTimer = NextRange(loco.attackDecisionMinSec, loco.attackDecisionMaxSec);
                    rearAttackDecisionTimer = NextRange(loco.rearAttackDecisionMinSec, loco.rearAttackDecisionMaxSec);
                }
                else
                {
                    StepIdleState(dt);
                    return;
                }
            }
            else if (dist > loco.disengageRange)
            {
                aiState = NpcAiState.Idle;
                StepIdleState(dt);
                return;
            }

            float angleToTarget = Vector3.Angle(transform.forward, dirToTarget);

            // 4. Sekiro AI_DIR_TYPE_B rear-target response: punish close flanking/back-circling with a turnaround attack
            if (angleToTarget >= loco.rearAttackMinAngleDeg)
            {
                rearAttackDecisionTimer -= dt;
                if (rearAttackDecisionTimer <= 0f)
                {
                    NpcAttackDefinition rearAttack = SelectBestAttackForTarget(dist, angleToTarget);
                    if (rearAttack != null && combatExecutor.TryStartAttack(rearAttack, activeTarget))
                    {
                        lastSelectedAttackId = rearAttack.attackId;
                        attackDecisionTimer = NextRange(loco.attackDecisionMinSec, loco.attackDecisionMaxSec);
                        rearAttackDecisionTimer = NextRange(loco.rearAttackDecisionMinSec, loco.rearAttackDecisionMaxSec);
                        aiState = rearAttack.isSpecialAbility ? NpcAiState.SpecialAbility : NpcAiState.Attacking;
                        animationDriver.SetWeaponHandlingStyle(rearAttack.handlingStyle);
                        animationDriver.SetCombatStance(true);
                        animationDriver.StepPresentation(dt);
                        return;
                    }
                    rearAttackDecisionTimer = 0.16f;
                }
            }
            else
            {
                rearAttackDecisionTimer = NextRange(loco.rearAttackDecisionMinSec, loco.rearAttackDecisionMaxSec);
            }

            // 4b. Turn-in-place when off-angle and not actively sprinting/approaching (or when rear attack is on cooldown / out of range)
            if (angleToTarget >= loco.turnInPlaceThresholdDeg && dist <= loco.preferredMaxDistance + 1.2f && motor.PlanarSpeed < 0.75f)
            {
                aiState = NpcAiState.TurnInPlace;
                motor.StepLocomotion(Vector3.zero, dirToTarget, loco.combatTurnRateDeg, activeTarget, dt);
                animationDriver.SetCombatStance(true);
                animationDriver.StepPresentation(dt);
                return;
            }

            // 5. Evaluate Soulslike front-cone attack / special ability commitment when facing target
            attackDecisionTimer -= dt;
            if (attackDecisionTimer <= 0f && angleToTarget <= 36f)
            {
                NpcAttackDefinition chosen = SelectBestAttackForTarget(dist, angleToTarget);
                if (chosen != null && combatExecutor.TryStartAttack(chosen, activeTarget))
                {
                    lastSelectedAttackId = chosen.attackId;
                    attackDecisionTimer = NextRange(loco.attackDecisionMinSec, loco.attackDecisionMaxSec);
                    aiState = chosen.isSpecialAbility ? NpcAiState.SpecialAbility : NpcAiState.Attacking;
                    animationDriver.SetWeaponHandlingStyle(chosen.handlingStyle);
                    animationDriver.SetCombatStance(true);
                    animationDriver.StepPresentation(dt);
                    return;
                }
                attackDecisionTimer = 0.25f;
            }

            // 6. Approach vs Combat Spacing (deliberate Soulslike circling, advancing, or retreating)
            if (dist > loco.preferredMaxDistance + 0.35f)
            {
                aiState = NpcAiState.Approach;
                float approachSpeed = dist >= loco.sprintEngageDistance
                    ? loco.sprintSpeed
                    : (dist >= loco.preferredMaxDistance + 1.35f ? loco.runSpeed : loco.walkSpeed);

                motor.StepLocomotion(dirToTarget * approachSpeed, dirToTarget, loco.combatTurnRateDeg, activeTarget, dt);
            }
            else
            {
                aiState = NpcAiState.CombatSpacing;
                StepCombatSpacing(dirToTarget, dist, dt);
            }

            animationDriver.SetCombatStance(true);
            animationDriver.StepPresentation(dt);
        }

        private void StepIdleState(float dt)
        {
            aiState = NpcAiState.Idle;
            NpcLocomotionProfile loco = config.locomotion;

            Vector3 toHome = motor.SpawnPosition - transform.position;
            toHome.y = 0f;
            Vector3 desiredVel = Vector3.zero;
            Vector3 desiredFace = motor.SpawnRotation * Vector3.forward;

            if (toHome.magnitude > 1.25f)
            {
                Vector3 homeDir = toHome.normalized;
                desiredVel = homeDir * loco.walkSpeed;
                desiredFace = homeDir;
            }

            motor.StepLocomotion(desiredVel, desiredFace, loco.idleTurnRateDeg, separationTarget: null, dt);
            animationDriver.SetCombatStance(false);
            animationDriver.StepPresentation(dt);
        }

        private void StepCombatSpacing(Vector3 dirToTarget, float dist, float dt)
        {
            NpcLocomotionProfile loco = config.locomotion;

            strafeDecisionTimer -= dt;
            if (strafeDecisionTimer <= 0f)
            {
                strafeDecisionTimer = NextRange(loco.strafeDecisionMinSec, loco.strafeDecisionMaxSec);
                if (NextFloat01() < loco.strafePauseChance)
                {
                    strafeSign = 0;
                }
                else
                {
                    strafeSign = strafeSign == 0
                        ? (NextFloat01() >= 0.5f ? 1 : -1)
                        : -strafeSign;
                }
            }

            Vector3 rightPerp = Vector3.Cross(Vector3.up, dirToTarget).normalized;
            Vector3 desiredVel = Vector3.zero;

            if (dist < loco.retreatTriggerDistance)
            {
                Vector3 backDir = (-dirToTarget + rightPerp * (strafeSign * 0.35f)).normalized;
                desiredVel = backDir * loco.retreatSpeed;
            }
            else
            {
                float midBand = 0.5f * (loco.preferredMinDistance + loco.preferredMaxDistance);
                float radialErr = dist - midBand;
                float radialFactor = Mathf.Clamp(radialErr / Mathf.Max(0.5f, loco.preferredMaxDistance - midBand), -0.45f, 0.55f);

                if (strafeSign != 0 || Mathf.Abs(radialFactor) > 0.25f)
                {
                    Vector3 moveVec = rightPerp * strafeSign + dirToTarget * radialFactor;
                    if (moveVec.sqrMagnitude > 1e-4f)
                    {
                        desiredVel = moveVec.normalized * loco.strafeSpeed;
                    }
                }
            }

            motor.StepLocomotion(desiredVel, dirToTarget, loco.combatTurnRateDeg, activeTarget, dt);
        }

        private bool IsAttackCompatibleWithWeaponStyle(NpcAttackDefinition atk)
        {
            if (atk == null) return false;
            if (atk.handlingStyle == primaryHandlingStyle) return true;

            if (primaryHandlingStyle == NpcWeaponHandlingStyle.DualWield)
            {
                // Dual-wielding stays focused on DualWield & agile 1H attacks (never attempts 2H single-sword grip!)
                return atk.handlingStyle == NpcWeaponHandlingStyle.OneHanded;
            }

            if (allowMixedOneAndTwoHanded &&
                (primaryHandlingStyle == NpcWeaponHandlingStyle.TwoHanded || primaryHandlingStyle == NpcWeaponHandlingStyle.OneHanded))
            {
                return atk.handlingStyle == NpcWeaponHandlingStyle.OneHanded || atk.handlingStyle == NpcWeaponHandlingStyle.TwoHanded;
            }

            if (primaryHandlingStyle == NpcWeaponHandlingStyle.Unarmed)
            {
                return atk.handlingStyle == NpcWeaponHandlingStyle.OneHanded;
            }

            return false;
        }

        private static bool IsAttackCompatibleWithAngle(NpcAttackDefinition atk, float angleToTargetDeg)
        {
            if (atk == null) return false;
            switch (atk.facingRequirement)
            {
                case NpcAttackFacingRequirement.RearOrFlank:
                {
                    float minA = Mathf.Clamp(atk.minRelativeAngleDeg, 0f, 180f);
                    float maxA = Mathf.Clamp(Mathf.Max(minA, atk.maxRelativeAngleDeg), 0f, 180f);
                    return angleToTargetDeg >= minA && angleToTargetDeg <= maxA;
                }
                case NpcAttackFacingRequirement.AnyAngle:
                {
                    float minA = Mathf.Clamp(atk.minRelativeAngleDeg, 0f, 180f);
                    float maxA = atk.maxRelativeAngleDeg > 0.01f ? Mathf.Clamp(atk.maxRelativeAngleDeg, minA, 180f) : 180f;
                    return angleToTargetDeg >= minA && angleToTargetDeg <= maxA;
                }
                default: // FrontOnly
                {
                    float frontMax = atk.maxRelativeAngleDeg > 1f ? Mathf.Clamp(atk.maxRelativeAngleDeg, 15f, 180f) : 36f;
                    return angleToTargetDeg <= frontMax;
                }
            }
        }

        private NpcAttackDefinition SelectBestAttackForTarget(float dist, float angleToTargetDeg)
        {
            if (config == null || config.attacks == null || config.attacks.Count == 0) return null;

            candidateAttacks.Clear();
            float totalWeight = 0f;

            for (int i = 0; i < config.attacks.Count; i++)
            {
                NpcAttackDefinition atk = config.attacks[i];
                if (!IsAttackCompatibleWithWeaponStyle(atk)) continue;
                if (!IsAttackCompatibleWithAngle(atk, angleToTargetDeg)) continue;
                if (dist < atk.minRange || dist > atk.maxRange) continue;
                if (!combatExecutor.IsAttackOffCooldown(atk)) continue;

                float rangeSpan = Mathf.Max(0.5f, (atk.maxRange - atk.minRange) * 0.5f);
                float idealFit = 1f - Mathf.Clamp01(Mathf.Abs(dist - atk.idealRange) / rangeSpan) * 0.45f;
                float styleBonus = atk.handlingStyle == primaryHandlingStyle ? 1.25f : 0.90f;
                float repeatPenalty = atk.attackId == lastSelectedAttackId ? 0.40f : 1.0f;
                float weight = Mathf.Max(0.05f, atk.selectionWeight * idealFit * styleBonus * repeatPenalty);

                candidateAttacks.Add(atk);
                totalWeight += weight;
            }

            if (candidateAttacks.Count == 0) return null;

            float roll = NextFloat01() * totalWeight;
            float accum = 0f;
            for (int i = 0; i < candidateAttacks.Count; i++)
            {
                NpcAttackDefinition atk = candidateAttacks[i];
                float rangeSpan = Mathf.Max(0.5f, (atk.maxRange - atk.minRange) * 0.5f);
                float idealFit = 1f - Mathf.Clamp01(Mathf.Abs(dist - atk.idealRange) / rangeSpan) * 0.45f;
                float styleBonus = atk.handlingStyle == primaryHandlingStyle ? 1.25f : 0.90f;
                float repeatPenalty = atk.attackId == lastSelectedAttackId ? 0.40f : 1.0f;
                accum += Mathf.Max(0.05f, atk.selectionWeight * idealFit * styleBonus * repeatPenalty);
                if (roll <= accum) return atk;
            }

            return candidateAttacks[candidateAttacks.Count - 1];
        }

        // --- ICombatImpactReceiver ---
        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            EnsureInitialized();
            if (hit.AttackerRoot != null && activeTarget == null)
            {
                activeTarget = hit.AttackerRoot;
            }

            CombatImpactReactionReport report = combatExecutor.ReceiveCombatImpact(in hit);
            if (combatExecutor.IsStaggered)
            {
                aiState = NpcAiState.Staggered;
            }
            return report;
        }

        // --- ICombatDeflectableAttacker ---
        public void OnAttackDeflected(in DeflectionReactionPayload reaction)
        {
            EnsureInitialized();
            combatExecutor.OnAttackDeflected(in reaction);
            aiState = NpcAiState.Staggered;
        }

        // --- IDodgeableThreat ---
        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            if (combatExecutor == null || !isActiveAndEnabled)
            {
                threat = default;
                return false;
            }
            return combatExecutor.TryQueryPerfectDodgeWindow(playerPos, maxThreatRange, out threat);
        }

        public void NotifyAttackDodged(int attackId)
        {
            combatExecutor?.NotifyAttackDodged(attackId);
        }

        // --- ICameraCombatActor ---
        public bool TryGetCameraCombatSnapshot(Vector3 playerPos, out CameraCombatActorSnapshot snapshot)
        {
            snapshot = default;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return false;
            EnsureInitialized();

            NpcLocomotionProfile loco = config.locomotion;
            Vector3 npcPos = transform.position;
            Vector3 toPlayer = playerPos - npcPos;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            Vector3 focusPt = lockOnFocusPoint != null
                ? lockOnFocusPoint.position
                : npcPos + Vector3.up * 1.24f;

            CameraEnemyAwareness awareness = CameraEnemyAwareness.Unaware;
            bool imminentThreat = false;
            float urgency = 0f;
            Vector3 threatPos = focusPt;

            if (combatExecutor.IsStaggered)
            {
                awareness = CameraEnemyAwareness.Recovering;
                urgency = 0.20f;
            }
            else if (combatExecutor.IsAttacking)
            {
                if (combatExecutor.Phase == NpcCombatPhase.Recovery)
                {
                    awareness = CameraEnemyAwareness.Recovering;
                    urgency = 0.24f;
                }
                else
                {
                    awareness = CameraEnemyAwareness.Attacking;
                    urgency = Mathf.Lerp(0.45f, 0.92f, combatExecutor.NormalizedPhaseProgress01);
                    if (dist <= loco.preferredMaxDistance + 2.5f)
                    {
                        imminentThreat = true;
                    }
                }
            }
            else if (combatAiEnabled && aiState != NpcAiState.Idle)
            {
                awareness = CameraEnemyAwareness.Engaged;
                urgency = Mathf.Clamp01(1f - dist / Mathf.Max(1f, loco.detectionRange)) * 0.42f;
            }
            else if (dist <= loco.detectionRange * 1.25f)
            {
                awareness = CameraEnemyAwareness.Aware;
                urgency = 0.10f;
            }

            if (TryQueryPerfectDodgeWindow(playerPos, loco.detectionRange, out DodgeThreatInfo dodgeThreat))
            {
                imminentThreat = true;
                urgency = Mathf.Max(urgency, Mathf.Lerp(0.74f, 0.98f, dodgeThreat.WindowProgress01));
                threatPos = Vector3.Lerp(focusPt, dodgeThreat.ThreatWorldPos, 0.35f);
            }

            snapshot = new CameraCombatActorSnapshot
            {
                ActorTransform = transform,
                FocusPoint = focusPt,
                Velocity = motor != null ? motor.PlanarVelocity : Vector3.zero,
                BodyRadius = 0.34f,
                BodyHeight = 1.95f,
                Awareness = awareness,
                HasImminentThreat = imminentThreat,
                ThreatUrgency01 = urgency,
                ThreatWorldPos = threatPos,
                IsBoss = false,
                ActorId = GetInstanceID()
            };
            return true;
        }

        private void ResolveTargetIfNeeded()
        {
            if (explicitTarget != null)
            {
                activeTarget = explicitTarget;
                return;
            }
            if (activeTarget != null) return;

            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) activeTarget = player.transform;
        }

        private float NextFloat01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x == 0u ? 0x51A7F31Bu : x;
            return (rngState & 0x00FFFFFFu) / 16777215f;
        }

        private float NextRange(float min, float max)
        {
            return Mathf.Lerp(min, Mathf.Max(min, max), NextFloat01());
        }
    }
}
