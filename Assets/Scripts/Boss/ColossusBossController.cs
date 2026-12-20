using System;
using Niko.Character;
using Niko.Combat;
using Niko.Locomotion;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Boss
{
    /// <summary>
    /// Planted giant with a telegraph, committed strike and punishable recovery per beat.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(120)]
    [AddComponentMenu("Niko/Boss/Colossus Boss Controller")]
    public sealed class ColossusBossController : MonoBehaviour, IDodgeableThreat, ICameraCombatActor, ICombatImpactReceiver
    {
        [Header("Configuration & Mode")]
        [SerializeField] private ColossusBossConfig config;
        [SerializeField] private ColossusBossMode mode = ColossusBossMode.Auto;
        [SerializeField] private bool inPlace = false;
        [SerializeField] private LayerMask groundLayers = ~0;

        [Header("Scene References (Auto-Resolved)")]
        [SerializeField] private Transform playerTarget = null;
        [SerializeField] private GameObject targetRingVisual = null;
        [SerializeField] private Transform lockOnFocusPoint = null;

        private readonly ColossusBossAnimator bossAnimator = new();
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        private StylizedSkinnedSmear bossSmear;
        private CameraTargeting playerTargeting;
        private CameraImpulseFeedback cameraImpulse;
        private NikoHitboxes playerHitboxes;
        private NikoLocomotionController playerLocomotion;

        private Vector3 homePosition;
        private float homeYawDeg;
        private float currentYawDeg;
        private float currentYawVelDeg;

        private ColossusBossState activeState = ColossusBossState.Idle;
        private float runPhase;
        private float turnStepPhase;
        private bool attackActive;
        private float punchTime = -1f;
        private float focusYawDeg;
        private bool targetLocked;
        private float comboCooldown;
        private RegentStrike strike;
        private RegentDrill? practiceOverride;
        private RegentDrill activeDrill;
        private int sequence, comboPattern, attackId;
        private bool second, resolved, havePalm;
        private float reach;
        private Vector3 lastPalm;
        private RegentRiftVisual rift;
        private BossGroundSkidVfx groundSkidVfx;
        private PerfectDodgeCharacterSmearModule knockbackSmearModule;
        private PerfectDodgeSpeedLineModule knockbackStreakModule;
        private PerfectDodgeVfxConfig.CharacterSmearSettings knockbackSmearSettings;
        private PerfectDodgeVfxConfig.SpeedLineSettings knockbackStreakSettings;
        private int knockbackVfxSeq;
        private MaterialPropertyBlock fissureBlock;
        private Vector3 riftCentre;
        private bool riftPlaced;
        private Vector3 impactPushVelocity;
        private float impactFreezeTimer;
        private float impactRecoilIntensity01;
        private float lastImpactLocalHitX;
        private bool staggerActive;
        private bool staggerEntryOverridePending;
        private float staggerTimer;
        private float staggerDuration;
        private Vector3 staggerLocalForce;
        private float staggerHitSideX;
        private float staggerIntensity;
        private SecondOrderSpring3 hipsRecoilSpring;
        private SecondOrderSpring3 torsoRecoilSpring;
        private SecondOrderSpring3 headRecoilSpring;
        private bool springsConfigured;
        private readonly RaycastHit[] wallHits = new RaycastHit[8];
        public RegentDrill Drill => practiceOverride ?? config.drill;
        public RegentAttack CurrentAttack => strike.Kind;
        public bool IsRecovering => attackActive && punchTime >= strike.End;
        public bool IsAttacking => attackActive;
        public string Outcome { get; private set; }
        public float WindupProgress => attackActive ? Mathf.Clamp01(punchTime / strike.Impact) : 0f;
        public bool IsPlayerTarget => playerTargeting != null && playerTargeting.CurrentTarget != null &&
            (playerTargeting.CurrentTarget == transform || playerTargeting.CurrentTarget.IsChildOf(transform));

        public void CycleDrill()
        {
            practiceOverride = (RegentDrill)(((int)Drill + 1) % Enum.GetValues(typeof(RegentDrill)).Length);
            sequence = 0;
        }

        public event Action<int, Vector3> OnHitPlayer;

        public ColossusBossMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public ColossusBossState ActiveState => activeState;
        public float PunchTime => punchTime;
        public bool IsTargetLockedInSwing => targetLocked;
        public float CurrentYawDeg => currentYawDeg;
        public Vector3 CurrentImpactVelocity => impactPushVelocity;
        public float CurrentRecoilIntensity01 => impactRecoilIntensity01;
        public bool IsStaggered => staggerActive;
        public float StaggerProgress01 => staggerActive && staggerDuration > 0.01f ? Mathf.Clamp01(staggerTimer / staggerDuration) : 0f;
        public bool IsInImpactRecoil => staggerActive || impactRecoilIntensity01 > 0.02f || impactPushVelocity.sqrMagnitude > 0.01f;
        public BossGroundSkidVfx GroundSkidVfx => groundSkidVfx;
        public bool HasActiveKnockbackSmear => knockbackSmearModule != null && knockbackSmearModule.ActiveCount > 0;
        public int ActiveKnockbackStreakBurstCount => knockbackStreakModule != null ? knockbackStreakModule.ActiveCount : 0;
        public int TotalKnockbackSmearTriggers => knockbackSmearModule != null ? knockbackSmearModule.TotalTriggers : 0;
        public int TotalKnockbackStreakBursts => knockbackStreakModule != null ? knockbackStreakModule.TotalBurstsSpawned : 0;

        public void Configure(ColossusBossConfig bossConfig, GameObject ringVisual, Transform focusPt)
        {
            config = bossConfig;
            targetRingVisual = ringVisual;
            lockOnFocusPoint = focusPt;
        }

        private void Awake()
        {
            fissureBlock = new MaterialPropertyBlock();
            fissureBlock.SetColor("_BaseColor", new Color(3.5f, 0.36f, 0.04f, 1f));
            homePosition = transform.position;
            homeYawDeg = transform.eulerAngles.y;
            currentYawDeg = homeYawDeg;

            bossSmear = GetComponent<StylizedSkinnedSmear>() ?? gameObject.AddComponent<StylizedSkinnedSmear>();
            if (config != null)
            {
                bossSmear.Configure(
                    config.smearLagWeight,
                    config.smearNoiseScale,
                    config.smearNoisePower,
                    config.smearStretch,
                    config.smearSheenColor);
            }
            bossAnimator.Bind(transform);
            EnsureRecoilSprings();

            if (targetRingVisual != null)
            {
                targetRingVisual.SetActive(false);
            }
        }

        private Vector3 lastSampledBossPos;
        private Vector3 estimatedBossVelocity;

        private void OnEnable()
        {
            lastSampledBossPos = transform.position;
            estimatedBossVelocity = Vector3.zero;
            CameraCombatRegistry.Register(this);
            DodgeThreatRegistry.Register(this);
        }

        private void OnDisable()
        {
            CameraCombatRegistry.Unregister(this);
            DodgeThreatRegistry.Unregister(this);
            bossSmear?.ResetSmear();
            rift?.Dispose();
            rift = null;
            groundSkidVfx?.ClearAll();
            knockbackSmearModule?.ClearAll();
            knockbackStreakModule?.ClearAll();
            attackActive = targetLocked = riftPlaced = false;
            punchTime = -1f;
            impactPushVelocity = Vector3.zero;
            impactFreezeTimer = 0f;
            impactRecoilIntensity01 = 0f;
            staggerActive = false;
            staggerEntryOverridePending = false;
            staggerTimer = 0f;
            staggerDuration = 0f;
            if (springsConfigured)
            {
                hipsRecoilSpring.Reset(Vector3.zero);
                torsoRecoilSpring.Reset(Vector3.zero);
                headRecoilSpring.Reset(Vector3.zero);
            }
        }

        private void OnDestroy()
        {
            groundSkidVfx?.Dispose();
            groundSkidVfx = null;
            knockbackSmearModule?.Dispose();
            knockbackSmearModule = null;
            knockbackStreakModule?.Dispose();
            knockbackStreakModule = null;
        }

        private void Start()
        {
            ResolveSceneReferences();
            if (!bossAnimator.IsBound)
            {
                bossAnimator.Bind(transform);
            }
            EnsureSolidBodyCollider();
        }

        private void ResolveSceneReferences()
        {
            if (playerTarget == null)
            {
                NikoLocomotionController loco = FindAnyObjectByType<NikoLocomotionController>();
                if (loco != null)
                {
                    playerTarget = loco.transform;
                }
                else
                {
                    GameObject p = GameObject.FindGameObjectWithTag("Player");
                    if (p != null) playerTarget = p.transform;
                }
            }

            if (playerTarget != null)
            {
                playerTargeting ??= playerTarget.GetComponent<CameraTargeting>();
                playerHitboxes ??= playerTarget.GetComponent<NikoHitboxes>();
                playerLocomotion ??= playerTarget.GetComponent<NikoLocomotionController>();
            }

            if (cameraImpulse == null)
            {
                cameraImpulse = CameraImpulseFeedback.Active;
            }
        }

        private void EnsureSolidBodyCollider()
        {
            CapsuleCollider cap = GetComponent<CapsuleCollider>();
            if (cap == null)
            {
                cap = gameObject.AddComponent<CapsuleCollider>();
            }
            float r = config != null ? config.colliderRadius : 0.85f;
            float h = config != null ? config.colliderHeight : 2.45f;
            cap.radius = r;
            cap.height = h;
            cap.center = new Vector3(0f, h * 0.5f, 0f);
            cap.direction = 1;
            cap.isTrigger = false;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (playerTarget == null) ResolveSceneReferences();
            if (cameraImpulse == null) cameraImpulse = CameraImpulseFeedback.Active;

            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            if (dt <= 1e-6f) return;

            UpdateTargetRingVisibility();
            StepBoss(dt, Time.time);
        }

        private void UpdateTargetRingVisibility()
        {
            if (targetRingVisual == null) return;
            bool isTargeted = IsPlayerTarget;
            if (targetRingVisual.activeSelf != isTargeted)
            {
                targetRingVisual.SetActive(isTargeted);
            }
        }

        public void StepBoss(float dt, float time)
        {
            if (config == null) return;
            if (!bossAnimator.IsBound) bossAnimator.Bind(transform);
            float bodyScale = ComputeBodyScale();
            float reachScale = Mathf.Lerp(1f, bodyScale, 0.78f);
            float engageScale = Mathf.Lerp(1f, bodyScale, 0.55f);
            float weightTurnMul = 1f / Mathf.Sqrt(bodyScale); // Bigger giant -> heavier, slower rotation inertia
            float attackTimeScale = Mathf.Lerp(
                1f,
                config.giantAttackSpeedScale,
                Mathf.InverseLerp(1.10f, 1.80f, bodyScale));
            float runSpeed = config.runSpeed * Mathf.Lerp(1f, bodyScale, 0.35f);
            float attackRange = config.attackRange * reachScale;
            float pursuitStopDist = config.pursuitStopDist * reachScale;
            float engageMaxRange = config.engageMaxRange * engageScale;
            float homeReturnDist = config.homeReturnDist * reachScale;
            bool allowAttackSlide = config.allowAttackLungeMovement;
            float preSwingPushSpeed = config.preSwingPushSpeed * Mathf.Lerp(1f, bodyScale, 0.35f);
            float preSwingStopDist = config.preSwingStopDist * reachScale;
            float cooldownDur = config.comboCooldown;

            float idleTurnMax = config.idleTurnSpeedDeg * weightTurnMul;
            float pursuitTurnMax = config.pursuitTurnSpeedDeg * weightTurnMul;
            float windupTurnMax = config.windupTurnSpeedDeg * weightTurnMul;
            float recoveryTurnMax = config.recoveryTurnSpeedDeg * weightTurnMul;
            float yawAccel = config.yawAccelDegPerSec2 * weightTurnMul;
            float attackStartMaxAngle = config.attackStartMaxAngleDeg;
            float strideFreq = 6.2f * weightTurnMul;

            Vector3 bossPos = transform.position;
            Vector3 playerPos = playerTarget != null ? playerTarget.position : homePosition + transform.forward * 20f;
            float dxP = playerPos.x - bossPos.x;
            float dzP = playerPos.z - bossPos.z;
            float distPlayer = Mathf.Sqrt(dxP * dxP + dzP * dzP);

            float dxH = homePosition.x - bossPos.x;
            float dzH = homePosition.z - bossPos.z;
            float distHome = Mathf.Sqrt(dxH * dxH + dzH * dzH);

            float yawToPlayerDeg = distPlayer > 0.001f ? Mathf.Atan2(dxP, dzP) * Mathf.Rad2Deg : homeYawDeg;
            float absAngleToPlayer = Mathf.Abs(Mathf.DeltaAngle(currentYawDeg, yawToPlayerDeg));

            // Compute head-locking offset toward player's chest (world-boss.js lines 224-245)
            bool hasHeadLook = false;
            float headLookPitch = 0f;
            float headLookYaw = 0f;
            if (playerTarget != null && distPlayer < engageMaxRange && distPlayer > 0.01f)
            {
                float nikoChestY = playerPos.y + 1.05f;
                float bossChestY = bossPos.y + 1.85f * bodyScale;
                float vertDist = nikoChestY - bossChestY;
                float horizDist = Mathf.Max(0.4f, distPlayer);
                headLookPitch = Mathf.Clamp(-Mathf.Atan2(vertDist, horizDist), -0.58f, 0.45f);

                // Three.js relYaw is positive turning LEFT; Unity yaw delta is positive turning RIGHT -> negate for Three.js pose space
                float relYawUnityRad = Mathf.DeltaAngle(currentYawDeg, yawToPlayerDeg) * Mathf.Deg2Rad;
                bool isSwinging = attackActive && punchTime >= strike.Commit && punchTime < strike.End;
                float maxHeadYaw = isSwinging ? 0.35f : 1.25f;
                headLookYaw = Mathf.Clamp(-relYawUnityRad, -maxHeadYaw, maxHeadYaw);
                hasHeadLook = true;
            }

            bool inHitFreeze = impactFreezeTimer > 0f;
            if (inHitFreeze)
            {
                impactFreezeTimer = Mathf.Max(0f, impactFreezeTimer - dt);
            }

            // Lock facing and range after the tell. A miss leaves the giant open during recovery.
            float activeTurnNorm = 0f;
            if (inHitFreeze)
            {
                // Hold committed combat/stagger state and pose clock during brief impact compression freeze
            }
            else if (staggerActive)
            {
                float prevNorm = staggerDuration > 0.01f ? Mathf.Clamp01(staggerTimer / staggerDuration) : 1f;
                staggerTimer += dt;
                float curNorm = staggerDuration > 0.01f ? Mathf.Clamp01(staggerTimer / staggerDuration) : 1f;
                activeState = ColossusBossState.Stagger;
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;

                // Heavy braking stomp rumble & ground-catch rock burst when the titan slams down to stop skidding
                if (ColossusBossAnimator.IsStaggerStompFrame(prevNorm, curNorm))
                {
                    if (distPlayer < 18f)
                    {
                        float atten = 1f - Mathf.Clamp01(distPlayer / 18f);
                        cameraImpulse?.AddVerticalImpact(0.055f * atten);
                    }
                    Vector3 burstDir = impactPushVelocity.sqrMagnitude > 0.04f
                        ? impactPushVelocity.normalized
                        : -transform.forward;
                    EnsureGroundSkidVfx();
                    groundSkidVfx.TriggerStompBurst(
                        bossPos,
                        bossAnimator.LeftFootBone,
                        bossAnimator.RightFootBone,
                        burstDir,
                        bodyScale,
                        config,
                        TryGround);
                }

                // Allow slow weight-recovery facing alignment only during final recovery settle
                if (curNorm > 0.75f && playerTarget != null && mode == ColossusBossMode.Auto)
                {
                    StepGiantYaw(yawToPlayerDeg, recoveryTurnMax * 0.65f, yawAccel * 0.55f, dt);
                }
                else
                {
                    currentYawVelDeg = Mathf.MoveTowards(currentYawVelDeg, 0f, yawAccel * 1.4f * dt);
                }

                if (staggerTimer >= staggerDuration)
                {
                    staggerActive = false;
                    staggerTimer = 0f;
                    activeState = ColossusBossState.Idle;
                    float recCd = config != null ? config.staggerRecoveryCooldown : 0.35f;
                    comboCooldown = Mathf.Max(comboCooldown, recCd);
                }
            }
            else if (mode == ColossusBossMode.Idle)
            {
                activeState = ColossusBossState.Idle;
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;
                currentYawVelDeg = Mathf.MoveTowards(currentYawVelDeg, 0f, yawAccel * dt);
            }
            else if (mode == ColossusBossMode.Run)
            {
                activeState = ColossusBossState.Run;
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;
                runPhase += dt * strideFreq;
                if (!inPlace && distPlayer > preSwingStopDist)
                {
                    StepGiantYaw(yawToPlayerDeg, pursuitTurnMax, yawAccel, dt);
                    float step = Mathf.Min(distPlayer - (preSwingStopDist - 0.10f), runSpeed * dt);
                    MoveHorizontally(ref bossPos, currentYawDeg, step, bodyScale);
                }
            }
            else
            {
                bool preview = mode == ColossusBossMode.Punch;
                comboCooldown = Mathf.Max(0f, comboCooldown - dt);
                if (attackActive)
                {
                    punchTime += dt * attackTimeScale;
                    targetLocked = punchTime >= strike.Commit && punchTime < strike.End;
                    if (punchTime < strike.Commit)
                    {
                        if (!preview) StepGiantYaw(yawToPlayerDeg, windupTurnMax, yawAccel * 0.85f, dt);
                        focusYawDeg = currentYawDeg;
                        reach = AimDistance(distPlayer, attackRange, bodyScale);
                        if (allowAttackSlide && !preview && !inPlace && distPlayer > preSwingStopDist)
                            MoveHorizontally(ref bossPos, currentYawDeg,
                                Mathf.Min(distPlayer - preSwingStopDist, preSwingPushSpeed * dt), bodyScale);
                    }
                    else if (targetLocked)
                    {
                        currentYawDeg = focusYawDeg;
                        currentYawVelDeg = 0f;
                    }
                    else if (!preview)
                    {
                        StepGiantYaw(yawToPlayerDeg, recoveryTurnMax, yawAccel * 0.70f, dt);
                    }

                    if (punchTime >= strike.Duration)
                    {
                        // A flank or a clean retreat breaks the string. Never whip around for hit two.
                        if (strike.Chaining && (preview || (distPlayer <= attackRange + 0.28f && absAngleToPlayer <= attackStartMaxAngle)))
                            StartStrike(true, distPlayer, attackRange, bodyScale);
                        else
                        {
                            attackActive = false;
                            punchTime = -1f;
                            targetLocked = false;
                            comboCooldown = cooldownDur;
                            activeState = ColossusBossState.Idle;
                        }
                    }
                }
                else if (preview || (playerTarget != null && distPlayer <= attackRange &&
                                     comboCooldown <= 0f && absAngleToPlayer <= attackStartMaxAngle))
                {
                    StartStrike(false, distPlayer, attackRange, bodyScale);
                }
                else if (playerTarget != null && distPlayer <= attackRange)
                {
                    // Combat cadence alert guard / heavy giant turn-in-place toward flanking player
                    activeState = ColossusBossState.Idle;
                    StepGiantYaw(yawToPlayerDeg, idleTurnMax, yawAccel, dt);
                    activeTurnNorm = idleTurnMax > 1f ? Mathf.Clamp(currentYawVelDeg / idleTurnMax, -1f, 1f) : 0f;
                    if (Mathf.Abs(activeTurnNorm) > 0.12f)
                    {
                        turnStepPhase += dt * strideFreq * 0.75f * Mathf.Abs(activeTurnNorm);
                    }
                }
                else if (playerTarget != null && distPlayer > attackRange && distPlayer < engageMaxRange)
                {
                    // Pursue player to giant strike distance; pivot toward player first if player is far behind
                    if (absAngleToPlayer > 75f)
                    {
                        activeState = ColossusBossState.Idle;
                        StepGiantYaw(yawToPlayerDeg, idleTurnMax, yawAccel, dt);
                        activeTurnNorm = idleTurnMax > 1f ? Mathf.Clamp(currentYawVelDeg / idleTurnMax, -1f, 1f) : 0f;
                        turnStepPhase += dt * strideFreq * 0.80f * Mathf.Abs(activeTurnNorm);
                    }
                    else
                    {
                        activeState = ColossusBossState.Run;
                        float prevSin = Mathf.Sin(runPhase);
                        runPhase += dt * strideFreq;
                        float curSin = Mathf.Sin(runPhase);
                        // Subtle earth-shaking footstep camera rumble when giant stomps nearby
                        if (bodyScale >= 1.35f && distPlayer < 14f && ((prevSin < 0f && curSin >= 0f) || (prevSin > 0f && curSin <= 0f)))
                        {
                            float atten = 1f - Mathf.Clamp01(distPlayer / 14f);
                            cameraImpulse?.AddVerticalImpact(0.026f * atten);
                        }
                        if (!inPlace)
                        {
                            StepGiantYaw(yawToPlayerDeg, pursuitTurnMax, yawAccel, dt);
                            // Slow forward advance slightly while carving a wide turn
                            float alignFactor = Mathf.Clamp01(Mathf.Cos(absAngleToPlayer * Mathf.Deg2Rad));
                            float step = Mathf.Max(0f, Mathf.Min(distPlayer - pursuitStopDist, runSpeed * Mathf.Lerp(0.45f, 1f, alignFactor) * dt));
                            MoveHorizontally(ref bossPos, currentYawDeg, step, bodyScale);
                        }
                    }
                }
                else if (distHome > homeReturnDist && distPlayer >= engageMaxRange)
                {
                    // Player retreated -> return home
                    activeState = ColossusBossState.Run;
                    runPhase += dt * (strideFreq * 0.95f);
                    if (!inPlace)
                    {
                        float yawToHome = Mathf.Atan2(dxH, dzH) * Mathf.Rad2Deg;
                        StepGiantYaw(yawToHome, pursuitTurnMax, yawAccel, dt);
                        float step = Mathf.Max(0f, Mathf.Min(distHome - 0.25f * reachScale, runSpeed * dt));
                        MoveHorizontally(ref bossPos, currentYawDeg, step, bodyScale);
                    }
                }
                else
                {
                    // Home base idle
                    activeState = ColossusBossState.Idle;
                    float lookYaw = (playerTarget != null && distPlayer < engageMaxRange && distPlayer > 0.01f)
                        ? yawToPlayerDeg
                        : homeYawDeg;
                    StepGiantYaw(lookYaw, idleTurnMax * 0.75f, yawAccel * 0.75f, dt);
                    activeTurnNorm = idleTurnMax > 1f ? Mathf.Clamp(currentYawVelDeg / idleTurnMax, -1f, 1f) : 0f;
                    if (Mathf.Abs(activeTurnNorm) > 0.12f)
                    {
                        turnStepPhase += dt * strideFreq * 0.65f * Mathf.Abs(activeTurnNorm);
                    }
                }
            }

            // Apply grounded, wall-safe pushback velocity from confirmed player hits (never teleports or breaks AI ownership).
            // During the brief hit-freeze compression beat, hold most pushback momentum so the full heavy titan skid
            // erupts visibly right as hitstop and Screen Impact release!
            float pushDecay = config != null ? Mathf.Max(1.5f, config.impactPushbackDecay) : 2.65f;
            if (impactPushVelocity.sqrMagnitude > 0.0004f)
            {
                float slideDt = inHitFreeze ? dt * 0.14f : dt;
                if (!inPlace)
                {
                    MoveHorizontallyByVector(ref bossPos, impactPushVelocity * slideDt, bodyScale);
                }
                impactPushVelocity *= Mathf.Exp(-pushDecay * slideDt);
                if (impactPushVelocity.sqrMagnitude < 0.0004f)
                {
                    impactPushVelocity = Vector3.zero;
                }
            }

            // Plant soles cleanly on ground
            bossPos.y = SampleGroundY(bossPos, bodyScale);
            if (dt > 1e-4f)
            {
                Vector3 rawVel = (bossPos - lastSampledBossPos) / dt;
                rawVel.y = 0f;
                estimatedBossVelocity = Vector3.Lerp(estimatedBossVelocity, Vector3.ClampMagnitude(rawVel, 26f), 1f - Mathf.Exp(-10f * dt));
            }
            lastSampledBossPos = bossPos;
            transform.SetPositionAndRotation(bossPos, Quaternion.Euler(0f, currentYawDeg, 0f));

            if (lockOnFocusPoint != null)
            {
                float focusH = config.lockOnFocusHeight;
                lockOnFocusPoint.localPosition = new Vector3(0f, focusH, 0f);
            }

            ColossusBossRecoilOffsets recoilOffsets = StepRecoilSprings(inHitFreeze ? dt * 0.35f : dt);

            if (staggerActive)
            {
                float staggerNorm = staggerDuration > 0.01f ? Mathf.Clamp01(staggerTimer / staggerDuration) : 1f;
                float evalNorm = inHitFreeze ? Mathf.Max(0.025f, staggerNorm) : staggerNorm;
                float slideSpeed01 = Mathf.Clamp01(impactPushVelocity.magnitude / 14f);
                var staggerPose = ColossusBossAnimator.ComputeStaggerPose(
                    evalNorm,
                    staggerLocalForce,
                    staggerHitSideX,
                    staggerIntensity,
                    time,
                    slideSpeed01);
                float headLookWeight = Mathf.SmoothStep(0.76f, 0.96f, staggerNorm);
                // Decisive pose override on entry (instant frame-0 break out of walk/idle/attack pose),
                // then crisp responsive tracking through heavy skid & recovery.
                float poseDampRate = staggerEntryOverridePending
                    ? 0f
                    : (staggerNorm < 0.14f ? 42f : 22f);
                staggerEntryOverridePending = false;
                bossAnimator.ApplyPose(
                    staggerPose,
                    poseDampRate,
                    dt,
                    hasHeadLook && headLookWeight > 0.01f,
                    headLookPitch * headLookWeight,
                    headLookYaw * headLookWeight);

                // Blend high-frequency spring snap cleanly over the stagger pose so impact reads with explosive weight
                float overlayScale = Mathf.Lerp(0.56f, 0.22f, Mathf.SmoothStep(0.06f, 0.38f, staggerNorm));
                ColossusBossRecoilOffsets scaledRecoil = ScaleRecoilOffsets(in recoilOffsets, overlayScale);
                bossAnimator.ApplyRecoilOverlay(in scaledRecoil);
                bossSmear?.ResetSmear(SmearArmSide.Both);
                StepGroundSkidVfx(dt, bodyScale, inHitFreeze);
                return;
            }

            if (!attackActive)
            {
                var pose = ColossusBossAnimator.ComputePose(activeState, time, runPhase, activeTurnNorm, turnStepPhase);
                bossAnimator.ApplyPose(pose, 12f, dt, hasHeadLook, headLookPitch, headLookYaw);
                bossAnimator.ApplyRecoilOverlay(in recoilOffsets);
                bossSmear?.ResetSmear(SmearArmSide.Both);
                StepGroundSkidVfx(dt, bodyScale, inHitFreeze);
                return;
            }

            float previousTime = inHitFreeze ? punchTime : (punchTime - dt * attackTimeScale);
            // A 170 ms swing can span 60 degrees in one slow frame. Sample the actual
            // posed hand along the arc so a long chord cannot cut inside the player.
            if (!inHitFreeze && havePalm && !resolved && !strike.Stomp && !strike.Slam && playerTarget != null &&
                punchTime >= strike.ActiveStart && previousTime < strike.ActiveEnd)
            {
                float step = strike.Swing / 14f;
                for (float sample = Mathf.Max(previousTime + step, strike.ActiveStart); sample < punchTime &&
                     sample <= strike.ActiveEnd && !resolved; sample += step)
                {
                    bossAnimator.ApplyStrike(strike, sample, time, reach, bodyScale, dt, headLookPitch, headLookYaw);
                    SweepPalm(previousTime, sample, playerPos);
                    previousTime = sample;
                }
            }
            bossAnimator.ApplyStrike(strike, punchTime, time, reach, bodyScale, dt, headLookPitch, headLookYaw);
            bossAnimator.ApplyRecoilOverlay(in recoilOffsets);
            float smear = strike.Smear(punchTime);
            if (smear > 0f)
            {
                SmearArmSide side = strike.Slam ? SmearArmSide.Both : strike.Left ? SmearArmSide.Left : SmearArmSide.Right;
                bossSmear?.StepLag(dt, config.smearLagWeight, smear, side);
            }
            else bossSmear?.ResetSmear();

            if (strike.Stomp)
                StepStomp(previousTime, playerPos, bodyScale, attackRange);
            else if (!resolved && playerTarget != null && bossAnimator.RightHandBone != null && bossAnimator.LeftHandBone != null)
                SweepPalm(previousTime, punchTime, playerPos);

            if (!resolved && punchTime >= strike.ActiveEnd)
            {
                Outcome = "MISS";
                resolved = true;
            }
            StepGroundSkidVfx(dt, bodyScale, inHitFreeze);
        }

        private void EnsureGroundSkidVfx()
        {
            if (groundSkidVfx == null)
            {
                groundSkidVfx = new BossGroundSkidVfx();
            }
        }

        private void StepGroundSkidVfx(float dt, float bodyScale, bool inHitFreeze)
        {
            Camera activeCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : (Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null));

            StepKnockbackMotionVfx(dt, inHitFreeze, activeCam);

            if (config != null && !config.enableGroundSkidVfx && (groundSkidVfx == null || !groundSkidVfx.HasActiveEffects))
            {
                return;
            }

            Vector3 skidVel = (!inHitFreeze && !inPlace) ? impactPushVelocity : Vector3.zero;
            if (groundSkidVfx == null)
            {
                float minSpd = config != null ? config.skidMinSpeed : 1.8f;
                if (skidVel.sqrMagnitude < minSpd * minSpd) return;
                EnsureGroundSkidVfx();
            }

            groundSkidVfx.StepAndRender(
                dt,
                transform,
                bossAnimator.LeftFootBone,
                bossAnimator.RightFootBone,
                skidVel,
                bodyScale,
                config,
                TryGround,
                activeCam,
                gameObject.layer);
        }

        private void TriggerKnockbackMotionVfx(Vector3 originWorldPos, Vector3 pushDir, float bodyScale, float impulse)
        {
            float scale = Mathf.Max(0.75f, bodyScale);
            float impScale = Mathf.Lerp(0.82f, 1.18f, Mathf.InverseLerp(0.60f, 1.45f, impulse));
            float smearDur = config != null ? Mathf.Clamp(config.knockbackSmearDuration, 0.20f, 1.40f) : 0.74f;
            float streakDur = config != null ? Mathf.Clamp(config.knockbackStreakDuration, 0.20f, 1.20f) : 0.68f;
            float smearMaxLen = (config != null ? Mathf.Clamp(config.knockbackSmearMaxLength, 0.8f, 6.0f) : 2.85f) * scale * impScale;
            float smearOpacity = config != null ? Mathf.Clamp01(config.knockbackSmearOpacity) : 0.88f;
            float camEdgeSketch = config != null ? Mathf.Clamp01(config.knockbackCameraEdgeSketch) : 1.0f;
            float charColorBlend = config != null ? Mathf.Clamp01(config.knockbackCharacterColorBlend) : 0.88f;
            float sketchInkMix = config != null ? Mathf.Clamp01(config.knockbackSketchInkMix) : 0.74f;
            float rimAccentMix = config != null ? Mathf.Clamp01(config.knockbackRimAccentMix) : 0.22f;
            int lineCount = config != null ? Mathf.Clamp(config.knockbackStreakLineCount, 3, 18) : 14;
            float streakOpacity = config != null ? Mathf.Clamp01(config.knockbackStreakOpacity) : 0.86f;
            Color coreCol = config != null ? config.knockbackStreakCoreColor : new Color(1.0f, 0.78f, 0.48f, 1f);
            Color edgeCol = config != null ? config.knockbackStreakEdgeColor : new Color(0.08f, 0.06f, 0.07f, 1f);

            knockbackSmearSettings ??= new PerfectDodgeVfxConfig.CharacterSmearSettings();
            knockbackSmearSettings.enabled = true;
            knockbackSmearSettings.duration = smearDur;
            knockbackSmearSettings.maxLength = smearMaxLen;
            knockbackSmearSettings.minDisplacementToShow = 0.20f * Mathf.Lerp(1f, scale, 0.4f);
            knockbackSmearSettings.lagFollowRate = 4.6f;
            knockbackSmearSettings.streakDensity = Mathf.Clamp(6.2f / Mathf.Sqrt(scale), 3.6f, 10.5f);
            knockbackSmearSettings.thinness = 0.32f;
            knockbackSmearSettings.lengthVariation = 0.64f;
            knockbackSmearSettings.tailFadePower = 0.88f;
            knockbackSmearSettings.colorDesaturate = 0.08f;
            knockbackSmearSettings.tipBrighten = 0.18f;
            knockbackSmearSettings.peakOpacity = smearOpacity;
            knockbackSmearSettings.cameraEdgeSketchMode = camEdgeSketch;
            knockbackSmearSettings.edgeRimPower = 1.65f;
            knockbackSmearSettings.sketchInkMix = sketchInkMix;
            knockbackSmearSettings.sketchInkColor = edgeCol;
            knockbackSmearSettings.accentRimColor = coreCol;
            knockbackSmearSettings.accentRimMix = rimAccentMix;

            knockbackStreakSettings ??= new PerfectDodgeVfxConfig.SpeedLineSettings();
            knockbackStreakSettings.enabled = true;
            knockbackStreakSettings.lineCount = lineCount;
            knockbackStreakSettings.minDisplacementToShow = 0.28f * Mathf.Lerp(1f, scale, 0.4f);
            knockbackStreakSettings.minLifetime = streakDur * 0.62f;
            knockbackStreakSettings.maxLifetime = streakDur;
            knockbackStreakSettings.trackDurationSec = streakDur * 0.84f;
            knockbackStreakSettings.headLeadFraction = 0.96f;
            knockbackStreakSettings.minLineLengthFraction = 0.48f;
            knockbackStreakSettings.maxLineLengthFraction = 0.94f;
            float thickScale = Mathf.Lerp(1f, scale, 0.62f);
            knockbackStreakSettings.minThickness = 0.036f * thickScale;
            knockbackStreakSettings.maxThickness = 0.092f * thickScale;
            knockbackStreakSettings.lateralSpread = 0.78f * scale;
            knockbackStreakSettings.minHeight = 0.32f * scale;
            knockbackStreakSettings.maxHeight = 2.28f * scale;
            knockbackStreakSettings.peakOpacity = streakOpacity;
            knockbackStreakSettings.coreColor = coreCol;
            knockbackStreakSettings.edgeColor = edgeCol;
            knockbackStreakSettings.characterColorBlend = charColorBlend;
            knockbackStreakSettings.raggedSketchStyle = camEdgeSketch;
            knockbackStreakSettings.burstPoolSize = 3;

            knockbackSmearModule ??= new PerfectDodgeCharacterSmearModule(knockbackSmearSettings);
            knockbackStreakModule ??= new PerfectDodgeSpeedLineModule(knockbackStreakSettings);

            var evt = new PerfectDodgeEvent(
                characterRoot: transform,
                originPosition: originWorldPos,
                originRotation: transform.rotation,
                dodgeDirection: pushDir,
                isDirectional: true,
                expectedDuration: Mathf.Max(smearDur, streakDur) + 0.12f,
                attackId: ++knockbackVfxSeq,
                activatedDodgeDrive: false,
                isAerial: false);

            knockbackSmearModule.Trigger(in evt);
            knockbackStreakModule.Trigger(in evt);
        }

        private void StepKnockbackMotionVfx(float dt, bool inHitFreeze, Camera activeCam)
        {
            if (knockbackSmearModule == null && knockbackStreakModule == null) return;
            float motionDt = inHitFreeze ? dt * 0.12f : dt;
            knockbackSmearModule?.TickAndRender(motionDt, activeCam, gameObject.layer);
            knockbackStreakModule?.TickAndRender(motionDt, activeCam, gameObject.layer);
        }

        private void SweepPalm(float previous, float current, Vector3 playerPos)
        {
            Vector3 palm = strike.Slam ? (bossAnimator.Palm(true) + bossAnimator.Palm(false)) * 0.5f :
                bossAnimator.Palm(strike.Left);
            if (havePalm && current >= strike.ActiveStart && previous < strike.ActiveEnd)
            {
                Vector3 from = Vector3.Lerp(lastPalm, palm, Mathf.InverseLerp(previous, current, strike.ActiveStart));
                Vector3 to = Vector3.Lerp(lastPalm, palm, Mathf.InverseLerp(previous, current, strike.ActiveEnd));
                ResolveContact(from, to, playerPos);
            }
            lastPalm = palm;
            havePalm = true;
        }

        private void StepStomp(float previous, Vector3 playerPos, float scale, float range)
        {
            if (previous < strike.ReleaseEnd && punchTime >= strike.ReleaseEnd)
            {
                Vector3 foot = bossAnimator.StompFoot != null ? bossAnimator.StompFoot.position : transform.position;
                Vector3 delta = playerPos - transform.position;
                delta.y = 0f;
                // Retreat beyond the stomp's reach leaves the eruption short. Never track after planting.
                Vector3 target = transform.position + Vector3.ClampMagnitude(delta, range + strike.Radius);
                target.y = playerPos.y;
                riftPlaced = TryGround(target, 1f, out riftCentre, out Vector3 normal) && playerTarget != null;
                if (!riftPlaced) return;
                if (Application.isPlaying)
                {
                    cameraImpulse?.AddVerticalImpact(0.09f);
                    rift ??= new RegentRiftVisual(fissureBlock);
                    foot.y = SampleGroundY(foot, scale);
                    rift.Place(foot, riftCentre, normal);
                }
            }
            if (!riftPlaced) return;
            if (previous < strike.Impact && punchTime >= strike.Impact)
                cameraImpulse?.AddVerticalImpact(0.05f);
            rift?.Draw(config, strike, punchTime);
            if (resolved || playerTarget == null || punchTime < strike.ActiveStart || previous >= strike.ActiveEnd) return;
            Vector3 offset = playerPos - riftCentre;
            if (strike.InsideRift(offset) && offset.y <= strike.Height * strike.SpikeRise(punchTime))
                ResolveHit(riftCentre);
        }

        private static float AimDistance(float distance, float range, float scale) =>
            Mathf.Clamp(distance, 0.98f * scale, range);

        private void StartStrike(bool next, float distance, float range, float scale)
        {
            if (!next)
            {
                activeDrill = Drill;
                comboPattern = sequence++ % RegentStrike.PatternCount;
            }
            second = next;
            RegentAttack kind = RegentStrike.Select(activeDrill, comboPattern, next);
            if (next) bossAnimator.CaptureFollowThrough();
            bool followUp = !next && config.enableSecondHit && kind != RegentAttack.OverheadSlam &&
                       kind != RegentAttack.RiftStomp &&
                       (activeDrill == RegentDrill.Mixed || activeDrill == RegentDrill.DoubleSweep);
            strike = new RegentStrike(kind, config, followUp, next);
            attackId++;
            activeState = ColossusBossState.Punch;
            attackActive = true;
            resolved = havePalm = targetLocked = riftPlaced = false;
            Outcome = null;
            reach = AimDistance(distance, range, scale);
            punchTime = currentYawVelDeg = 0f;
            focusYawDeg = currentYawDeg;
            DevLog.Action("Boss", "Strike", $"id={attackId} kind={kind} reach={reach:F2} impact={strike.Impact:F2}");
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            EnsureRecoilSprings();

            float bodyScale = ComputeBodyScale();
            float idleRes = config != null ? Mathf.Clamp01(config.idleArmorResistance) : 0.12f;
            float swingRes = config != null ? Mathf.Clamp01(config.activeSwingArmorResistance) : 0.50f;
            float pushDistBase = config != null ? Mathf.Max(0f, config.impactPushbackDistance) : 8.2f;
            float decay = config != null ? Mathf.Max(1.5f, config.impactPushbackDecay) : 2.65f;
            float freezeCap = config != null ? Mathf.Max(0f, config.impactHitFreezeSec) : 0.055f;

            // Respect combat state & armor:
            // - Overwhelming confirmed heavy hits (ForceHeavyStaggerOverride, e.g. Niko's Nuke Punch) overpower
            //   even committed swings to decisively break the boss out of its current stance into heavy stagger.
            // - Standard non-overriding hits still respect committed-swing hyper-armor without breaking AI.
            bool committedActiveSwing = attackActive && punchTime >= strike.Commit && punchTime < strike.End;
            bool allowInterruptSwing = hit.ForceHeavyStaggerOverride && (config == null || config.allowHeavyStaggerInterruptDuringSwing);
            float resistance;
            if (committedActiveSwing)
            {
                resistance = allowInterruptSwing ? Mathf.Lerp(idleRes, swingRes, 0.28f) : swingRes;
            }
            else if (IsRecovering)
            {
                resistance = idleRes * 0.5f;
            }
            else
            {
                resistance = idleRes;
            }

            Vector3 flatDir = hit.ImpactDirection;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 1e-4f)
            {
                flatDir = transform.position - hit.ContactWorldPos;
                flatDir.y = 0f;
            }
            flatDir = flatDir.sqrMagnitude > 1e-4f ? flatDir.normalized : -transform.forward;

            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.50f, 1.60f);
            float scaleMassFactor = Mathf.Lerp(1.0f, 0.88f, Mathf.InverseLerp(1.0f, 2.0f, bodyScale));
            float pushDist = pushDistBase * (1f - resistance) * impulse * scaleMassFactor;
            float initialSpeed = Mathf.Clamp(pushDist * decay, 0f, 26f);
            impactPushVelocity = flatDir * initialSpeed;

            float minKnockbackVfxSpeed = config != null ? config.knockbackMotionMinSpeed : 3.5f;
            if (!inPlace && (config == null || config.enableKnockbackSmearAndStreaks) && initialSpeed >= minKnockbackVfxSpeed)
            {
                TriggerKnockbackMotionVfx(transform.position, flatDir, bodyScale, impulse);
            }

            // Compute directional & struck-side asymmetric recoil kick in Three.js boss-pose axes (+X left, +Y up, +Z fwd)
            Vector3 localForce = transform.InverseTransformDirection(flatDir);
            Vector3 localContact = transform.InverseTransformPoint(hit.ContactWorldPos);
            float hitSideX = Mathf.Clamp(localContact.x / Mathf.Max(0.4f, 0.85f * bodyScale), -1f, 1f);
            lastImpactLocalHitX = hitSideX;

            // Decisively interrupt current locomotion, idle, windup, or active swing and override with heavy stagger
            bool allowStagger = config == null || config.enableHeavyStagger;
            float staggerThreshold = config != null ? config.staggerImpulseThreshold : 0.72f;
            if (allowStagger && impulse >= staggerThreshold && (!committedActiveSwing || allowInterruptSwing))
            {
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;
                riftPlaced = false;
                resolved = true;
                Outcome = "STAGGERED";
                bossSmear?.ResetSmear(SmearArmSide.Both);

                staggerActive = true;
                staggerEntryOverridePending = true;
                staggerTimer = 0f;
                staggerDuration = config != null ? Mathf.Max(0.75f, config.staggerDuration) : 1.75f;
                staggerLocalForce = localForce.sqrMagnitude > 1e-4f ? localForce.normalized : Vector3.back;
                staggerHitSideX = hitSideX;
                float poseMul = config != null ? config.staggerPoseIntensity : 1.08f;
                staggerIntensity = Mathf.Clamp(Mathf.Lerp(0.92f, 1.28f, (impulse - 0.65f) / 0.75f) * poseMul, 0.75f, 1.38f);
                activeState = ColossusBossState.Stagger;
                currentYawVelDeg = 0f;

                // Immediately apply frame-0 shock stagger override so even the Screen Impact silhouette pass
                // on this exact frame captures the boss decisively breaking backward out of its previous pose!
                if (!bossAnimator.IsBound) bossAnimator.Bind(transform);
                if (bossAnimator.IsBound)
                {
                    var frame0Stagger = ColossusBossAnimator.ComputeStaggerPose(
                        0.025f,
                        staggerLocalForce,
                        staggerHitSideX,
                        staggerIntensity,
                        Time.time,
                        Mathf.Clamp01(initialSpeed / 14f));
                    bossAnimator.ApplyPose(frame0Stagger, 0f, 0.016f, false, 0f, 0f);
                }
            }

            float recoilW = Mathf.Clamp(Mathf.Lerp(0.72f, 1.24f, 1f - resistance * 0.50f) * impulse, 0.50f, 1.48f);
            // Push straight into chest (-localForce.z) pitches torso backward (-x in Three.js X rotation); side push banks (+z)
            Vector3 kickAxis = new Vector3(
                -localForce.z,
                Mathf.Clamp(-hitSideX * localForce.z * 0.85f - localForce.x * 0.35f, -1f, 1f),
                Mathf.Clamp(localForce.x, -1f, 1f));
            if (kickAxis.sqrMagnitude < 0.08f) kickAxis = new Vector3(-1f, 0f, 0f);

            hipsRecoilSpring.AddVelocityImpulse(kickAxis * (8.6f * recoilW));
            torsoRecoilSpring.AddVelocityImpulse(kickAxis * (14.4f * recoilW));
            headRecoilSpring.AddVelocityImpulse(new Vector3(kickAxis.x * 1.18f - 0.38f, kickAxis.y * 1.28f, kickAxis.z) * (17.2f * recoilW));

            impactRecoilIntensity01 = Mathf.Max(impactRecoilIntensity01, Mathf.Clamp01(recoilW));
            impactFreezeTimer = Mathf.Max(impactFreezeTimer, Mathf.Min(Mathf.Max(0f, hit.HitstopSec) * 0.80f, freezeCap));

            DevLog.Action("Boss", "ImpactRecoil",
                $"state={activeState} stagger={staggerActive} recovering={IsRecovering} res={resistance:F2} pushSpd={initialSpeed:F2} recoilW={recoilW:F2} sideX={hitSideX:F2}");

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = initialSpeed,
                RecoilWeight01 = Mathf.Clamp01(recoilW),
                Resistance01 = resistance,
                TargetVelocityAfterHit = impactPushVelocity
            };
        }

        private void EnsureRecoilSprings()
        {
            if (springsConfigured) return;
            hipsRecoilSpring.Configure(4.2f, 0.74f, 0.6f);
            torsoRecoilSpring.Configure(3.1f, 0.54f, 0.9f);
            headRecoilSpring.Configure(2.35f, 0.44f, 1.1f);
            hipsRecoilSpring.Reset(Vector3.zero);
            torsoRecoilSpring.Reset(Vector3.zero);
            headRecoilSpring.Reset(Vector3.zero);
            springsConfigured = true;
        }

        private ColossusBossRecoilOffsets StepRecoilSprings(float dt)
        {
            EnsureRecoilSprings();
            float staggerRecoilFloor = 0f;
            if (staggerActive && staggerDuration > 0.01f)
            {
                float sn = Mathf.Clamp01(staggerTimer / staggerDuration);
                staggerRecoilFloor = Mathf.Clamp01(1f - Mathf.SmoothStep(0.28f, 0.78f, sn)) * 0.72f;
            }

            if (hipsRecoilSpring.IsSettled && torsoRecoilSpring.IsSettled && headRecoilSpring.IsSettled)
            {
                impactRecoilIntensity01 = Mathf.Max(staggerRecoilFloor, Mathf.Clamp01(impactPushVelocity.magnitude / 9f));
                return default;
            }

            Vector3 hipsVal = hipsRecoilSpring.Step(dt, Vector3.zero);
            Vector3 torsoVal = torsoRecoilSpring.Step(dt, Vector3.zero);
            Vector3 headVal = headRecoilSpring.Step(dt, Vector3.zero);

            float torsoAmp = config != null ? config.recoilTorsoRadians : 0.54f;
            float headAmp = config != null ? config.recoilHeadRadians : 0.76f;
            float shoulderAmp = config != null ? config.recoilShoulderRadians : 0.52f;

            Vector3 clampedHips = Vector3.ClampMagnitude(hipsVal, 1.25f);
            Vector3 clampedTorso = Vector3.ClampMagnitude(torsoVal, 1.38f);
            Vector3 clampedHead = Vector3.ClampMagnitude(headVal, 1.48f);

            float peakMag = Mathf.Max(clampedTorso.magnitude, clampedHead.magnitude * 0.85f, impactPushVelocity.magnitude / 9f, staggerRecoilFloor);
            impactRecoilIntensity01 = Mathf.Clamp01(peakMag);

            float recoilPushMag = Mathf.Clamp(clampedHips.x * -0.022f, -0.03f, 0.045f);
            float sideFlare = Mathf.Clamp01(Mathf.Abs(clampedTorso.x) + Mathf.Abs(clampedTorso.z));
            float hitRightBias = Mathf.Clamp01(lastImpactLocalHitX + 0.35f);
            float hitLeftBias = Mathf.Clamp01(-lastImpactLocalHitX + 0.35f);

            return new ColossusBossRecoilOffsets
            {
                HipsPos = new Vector3(clampedHips.z * 0.018f, -Mathf.Abs(clampedHips.x) * 0.018f, -recoilPushMag),
                Hips = new Vector3(clampedHips.x * 0.14f, clampedHips.y * 0.12f, clampedHips.z * 0.10f),
                Spine = clampedTorso * (torsoAmp * 0.34f),
                Spine1 = clampedTorso * (torsoAmp * 0.35f),
                Spine2 = clampedTorso * (torsoAmp * 0.31f),
                Neck = clampedHead * (headAmp * 0.36f),
                Head = clampedHead * (headAmp * 0.64f),
                LeftShoulder = new Vector3(0f, -sideFlare * shoulderAmp * 0.35f * hitLeftBias, sideFlare * shoulderAmp * 0.25f),
                RightShoulder = new Vector3(0f, sideFlare * shoulderAmp * 0.35f * hitRightBias, -sideFlare * shoulderAmp * 0.25f),
                LeftArm = new Vector3(-sideFlare * shoulderAmp * 0.55f * (0.4f + 0.6f * hitLeftBias), 0f, sideFlare * shoulderAmp * 0.68f),
                RightArm = new Vector3(-sideFlare * shoulderAmp * 0.55f * (0.4f + 0.6f * hitRightBias), 0f, -sideFlare * shoulderAmp * 0.68f),
            };
        }

        private static ColossusBossRecoilOffsets ScaleRecoilOffsets(in ColossusBossRecoilOffsets o, float s)
        {
            return new ColossusBossRecoilOffsets
            {
                HipsPos = o.HipsPos * s,
                Hips = o.Hips * s,
                Spine = o.Spine * s,
                Spine1 = o.Spine1 * s,
                Spine2 = o.Spine2 * s,
                Neck = o.Neck * s,
                Head = o.Head * s,
                LeftShoulder = o.LeftShoulder * s,
                RightShoulder = o.RightShoulder * s,
                LeftArm = o.LeftArm * s,
                RightArm = o.RightArm * s,
            };
        }

        private void MoveHorizontallyByVector(ref Vector3 pos, Vector3 delta, float bodyScale)
        {
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist <= 1e-5f) return;

            Vector3 dir = delta / dist;
            float radius = (config != null ? config.colliderRadius : 0.85f) * Mathf.Max(0.7f, bodyScale) * 0.82f;
            Vector3 castOrigin = new Vector3(pos.x, pos.y + Mathf.Max(0.95f, radius * 1.15f), pos.z);
            int hits = Physics.SphereCastNonAlloc(castOrigin, radius * 0.65f, dir, wallHits, dist + 0.12f, groundLayers, QueryTriggerInteraction.Ignore);
            float allowed = dist;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = wallHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform) ||
                    (playerTarget != null && (ht == playerTarget || ht.IsChildOf(playerTarget)))) continue;
                if (h.normal.y > 0.55f) continue; // ignore floor/ramp slopes
                allowed = Mathf.Min(allowed, Mathf.Max(0f, h.distance - 0.08f));
            }

            if (allowed <= 1e-5f)
            {
                impactPushVelocity = Vector3.zero;
                return;
            }

            Vector3 next = new Vector3(pos.x + dir.x * allowed, pos.y, pos.z + dir.z * allowed);
            float nextGround = SampleGroundY(next, bodyScale);
            if (Mathf.Abs(nextGround - pos.y) <= 0.75f * Mathf.Max(1f, bodyScale))
            {
                pos.x = next.x;
                pos.z = next.z;
            }
            else
            {
                impactPushVelocity = Vector3.zero;
            }
        }

        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            threat = default;
            if (!attackActive || resolved) return false;
            if ((playerPos - transform.position).sqrMagnitude > maxThreatRange * maxThreatRange) return false;
            if (strike.Stomp)
            {
                if (!riftPlaced || punchTime < strike.DodgeStart || punchTime > strike.ActiveEnd ||
                    !strike.InsideRift(playerPos - riftCentre)) return false;
            }
            else
            {
                Vector3 local = Quaternion.Inverse(transform.rotation) * (playerPos - transform.position);
                if (local.y > strike.Height + strike.Radius || local.y < -2.1f ||
                    !strike.Threatens(punchTime, local, reach)) return false;
            }
            threat = new DodgeThreatInfo
            {
                AttackId = attackId,
                ThreatWorldPos = strike.Stomp ? riftCentre : bossAnimator.IsBound ? bossAnimator.Palm(strike.Left) : transform.position,
                PreferMirrorDodge = strike.Left,
                RequiresDisplacement = strike.Stomp || strike.Slam || strike.Rake,
                WindowProgress01 = Mathf.InverseLerp(strike.DodgeStart, strike.ActiveEnd, punchTime)
            };
            return true;
        }

        public void NotifyAttackDodged(int id)
        {
            if (!attackActive || resolved || id != attackId) return;
            resolved = true;
            Outcome = "PERFECT DODGE";
            DevLog.Action("Boss", "SwingDodged", $"id={id} kind={strike.Kind} t={punchTime:F3}");
        }

        public bool TryGetCameraCombatSnapshot(Vector3 playerPos, out CameraCombatActorSnapshot snapshot)
        {
            snapshot = default;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            float bodyScale = ComputeBodyScale();
            float reachScale = Mathf.Lerp(1f, bodyScale, 0.78f);
            float engageScale = Mathf.Lerp(1f, bodyScale, 0.55f);
            float engageMaxRange = config != null ? config.engageMaxRange * engageScale : 16f;
            float awareRange = engageMaxRange * 1.28f;
            float attackRange = config != null ? config.attackRange * reachScale : 4.5f;

            Vector3 bossPos = transform.position;
            Vector3 toPlayer = playerPos - bossPos;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            Vector3 focusPt = lockOnFocusPoint != null
                ? lockOnFocusPoint.position
                : bossPos + Vector3.up * (config != null ? config.lockOnFocusHeight : 1.75f * bodyScale);

            CameraEnemyAwareness awareness = CameraEnemyAwareness.Unaware;
            bool imminentThreat = false;
            float urgency = 0f;
            Vector3 threatPos = focusPt;

            if (mode != ColossusBossMode.Idle)
            {
                if (staggerActive)
                {
                    awareness = CameraEnemyAwareness.Recovering;
                    urgency = 0.22f;
                }
                else if (attackActive)
                {
                    if (IsRecovering)
                    {
                        awareness = CameraEnemyAwareness.Recovering;
                        urgency = 0.25f;
                    }
                    else
                    {
                        awareness = CameraEnemyAwareness.Attacking;
                        urgency = Mathf.Clamp01(Mathf.Max(WindupProgress, 0.45f));
                        if (!resolved && dist <= Mathf.Max(attackRange * 1.65f, 8.5f))
                        {
                            imminentThreat = true;
                            if (strike.Stomp && riftPlaced)
                            {
                                threatPos = Vector3.Lerp(focusPt, riftCentre, 0.45f);
                            }
                        }
                    }
                }
                else if (dist <= engageMaxRange)
                {
                    awareness = CameraEnemyAwareness.Engaged;
                    urgency = Mathf.Clamp01(1f - (dist / Mathf.Max(1f, engageMaxRange))) * 0.45f;
                }
                else if (dist <= awareRange)
                {
                    awareness = CameraEnemyAwareness.Aware;
                    urgency = 0.12f;
                }
            }

            if (TryQueryPerfectDodgeWindow(playerPos, Mathf.Max(engageMaxRange, 18f), out DodgeThreatInfo dodgeThreat))
            {
                imminentThreat = true;
                urgency = Mathf.Max(urgency, Mathf.Lerp(0.75f, 1.0f, dodgeThreat.WindowProgress01));
                // Keep threat framing anchored calmly on the boss body/rift rather than fast-swinging palm tips.
            }

            snapshot = new CameraCombatActorSnapshot
            {
                ActorTransform = transform,
                FocusPoint = focusPt,
                Velocity = estimatedBossVelocity,
                BodyRadius = (config != null ? config.colliderRadius : 0.85f) * bodyScale,
                BodyHeight = (config != null ? config.colliderHeight : 2.45f) * bodyScale,
                Awareness = awareness,
                HasImminentThreat = imminentThreat,
                ThreatUrgency01 = urgency,
                ThreatWorldPos = threatPos,
                IsBoss = true,
                ActorId = GetInstanceID(),
            };
            return true;
        }

        private void ResolveContact(Vector3 from, Vector3 to, Vector3 playerPos)
        {
            float r = strike.Radius;
            bool hasSegments = false;
            if (playerHitboxes != null && playerHitboxes.Segments != null)
            {
                playerHitboxes.RefreshNow();
                foreach (var segment in playerHitboxes.Segments)
                {
                    if (segment.Ready) { hasSegments = true; break; }
                }
            }
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / (r * 0.65f)));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 point = Vector3.Lerp(from, to, (float)i / steps);
                // A real animated miss is authoritative. Never re-hit a duck or jump
                // using the old, giant-scale chest tolerance.
                if (hasSegments)
                {
                    if (!playerHitboxes.TestSphereOverlap(point, r, out _)) continue;
                }
                else
                {
                    Vector3 delta = point - playerPos;
                    delta.y -= Mathf.Clamp(delta.y, 0.22f, 1.82f);
                    if (delta.sqrMagnitude > (r + 0.22f) * (r + 0.22f)) continue;
                }
                ResolveHit(point);
                return;
            }
        }

        private void ResolveHit(Vector3 point)
        {
            resolved = true;
            var state = playerLocomotion != null ? playerLocomotion.State : null;
            if (state != null && state.IsEvadeInvulnerable)
                Outcome = "EVADED";
            else if (state != null && state.Blocking)
            {
                Outcome = "BLOCKED";
                cameraImpulse?.AddVerticalImpact(0.055f);
            }
            else
            {
                Outcome = "HIT";
                cameraImpulse?.AddVerticalImpact((second ? config.hit2CameraShake : config.hit1CameraShake) *
                                                 (strike.Slam ? 0.58f : 0.35f));
                OnHitPlayer?.Invoke(second ? 2 : 1, point);
            }
            DevLog.Action("Boss", "Contact", $"id={attackId} kind={strike.Kind} result={Outcome}");
        }

        private float ComputeBodyScale()
        {
            Vector3 s = transform.lossyScale;
            float avg = (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
            return Mathf.Max(0.5f, avg);
        }

        private void StepGiantYaw(float targetYawDeg, float maxTurnDegPerSec, float accelDegPerSec2, float dt)
        {
            float diff = Mathf.DeltaAngle(currentYawDeg, targetYawDeg);
            if (Mathf.Abs(diff) < 0.25f)
            {
                currentYawDeg = targetYawDeg;
                currentYawVelDeg = Mathf.MoveTowards(currentYawVelDeg, 0f, accelDegPerSec2 * dt);
                return;
            }

            // Compute inertial desired angular velocity that smoothly brakes into targetYawDeg
            float brakingSpeed = Mathf.Sqrt(2f * Mathf.Max(10f, accelDegPerSec2) * Mathf.Abs(diff));
            float desiredSpeed = Mathf.Min(maxTurnDegPerSec, brakingSpeed);
            float desiredVel = Mathf.Sign(diff) * desiredSpeed;
            currentYawVelDeg = Mathf.MoveTowards(currentYawVelDeg, desiredVel, accelDegPerSec2 * dt);

            float step = currentYawVelDeg * dt;
            if (Mathf.Abs(step) >= Mathf.Abs(diff) && Mathf.Sign(step) == Mathf.Sign(diff))
            {
                currentYawDeg = targetYawDeg;
                currentYawVelDeg = 0f;
            }
            else
            {
                currentYawDeg += step;
            }
        }

        private void MoveHorizontally(ref Vector3 pos, float yawDeg, float step, float bodyScale)
        {
            if (step <= 1e-5f) return;
            float rad = yawDeg * Mathf.Deg2Rad;
            Vector3 next = new Vector3(pos.x + Mathf.Sin(rad) * step, pos.y, pos.z + Mathf.Cos(rad) * step);
            // Only advance if solid floor exists under destination (keeps boss from walking off cliffs)
            float nextGround = SampleGroundY(next, bodyScale);
            if (Mathf.Abs(nextGround - pos.y) <= 0.75f * Mathf.Max(1f, bodyScale))
            {
                pos.x = next.x;
                pos.z = next.z;
            }
        }

        private float SampleGroundY(Vector3 pos, float bodyScale) =>
            TryGround(pos, bodyScale, out Vector3 ground, out _) ? ground.y : pos.y;

        private bool TryGround(Vector3 pos, float bodyScale, out Vector3 point, out Vector3 normal)
        {
            point = pos;
            normal = Vector3.up;
            float up = 1.5f * Mathf.Max(1f, bodyScale);
            float rayLen = 6.0f * Mathf.Max(1f, bodyScale);
            Vector3 origin = new Vector3(pos.x, pos.y + up, pos.z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, rayLen, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = groundHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform) ||
                    (playerTarget != null && ht.IsChildOf(playerTarget))) continue;
                if (h.normal.y < 0.55f) continue;
                if (h.point.y > pos.y + 0.85f * Mathf.Max(1f, bodyScale)) continue;
                if (h.point.y <= bestY) continue;
                bestY = h.point.y;
                point = h.point;
                normal = h.normal;
            }
            return bestY > float.NegativeInfinity;
        }

    }
}
