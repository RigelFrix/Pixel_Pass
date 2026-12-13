using System;
using Niko.Character;
using Niko.Locomotion;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Boss
{
    /// <summary>
    /// Full Sekiro-style Colossus Boss AI, combat commitment, target lock-on ring, claw hit detection,
    /// camera shake feedback, and procedural animation controller migrated 1:1 from RigelFrix.github.io
    /// (world-boss.js).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(120)]
    [AddComponentMenu("Niko/Boss/Colossus Boss Controller")]
    public sealed class ColossusBossController : MonoBehaviour, IDodgeableThreat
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
        private bool impactFired1;
        private bool impactFired2;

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

        public void Configure(ColossusBossConfig bossConfig, GameObject ringVisual, Transform focusPt)
        {
            config = bossConfig;
            targetRingVisual = ringVisual;
            lockOnFocusPoint = focusPt;
        }

        private void Awake()
        {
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

            if (targetRingVisual != null)
            {
                targetRingVisual.SetActive(false);
            }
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
            if (!bossAnimator.IsBound)
            {
                bossAnimator.Bind(transform);
                if (!bossAnimator.IsBound) return;
            }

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
            bool isTargeted = playerTargeting != null &&
                              playerTargeting.HasTarget &&
                              playerTargeting.CurrentTarget != null &&
                              (playerTargeting.CurrentTarget == transform || playerTargeting.CurrentTarget.IsChildOf(transform));
            if (targetRingVisual.activeSelf != isTargeted)
            {
                targetRingVisual.SetActive(isTargeted);
            }
        }

        public void StepBoss(float dt, float time)
        {
            float bodyScale = ComputeBodyScale();
            float reachScale = Mathf.Lerp(1f, bodyScale, 0.78f);
            float hitRadiusScale = Mathf.Lerp(1f, bodyScale, 0.65f);
            float hitVertScale = Mathf.Lerp(1f, bodyScale, 0.85f);
            float engageScale = Mathf.Lerp(1f, bodyScale, 0.55f);
            float weightTurnMul = 1f / Mathf.Sqrt(bodyScale); // Bigger giant -> heavier, slower rotation inertia
            float attackTimeScale = Mathf.Lerp(
                1f,
                config != null ? config.giantAttackSpeedScale : 1.05f,
                Mathf.InverseLerp(1.10f, 1.80f, bodyScale));
            float swingSpeedMul = config != null ? Mathf.Max(0.8f, config.swingSpeedMultiplier) : 1.32f;

            float runSpeed = (config != null ? config.runSpeed : 3.1f) * Mathf.Lerp(1f, bodyScale, 0.35f);
            float attackRange = (config != null ? config.attackRange : 3.65f) * reachScale;
            float pursuitStopDist = (config != null ? config.pursuitStopDist : 2.65f) * reachScale;
            float engageMaxRange = (config != null ? config.engageMaxRange : 14.0f) * engageScale;
            float homeReturnDist = (config != null ? config.homeReturnDist : 0.40f) * reachScale;
            bool allowAttackSlide = config != null && config.allowAttackLungeMovement;
            float preSwingPushSpeed = (config != null ? config.preSwingPushSpeed : 2.6f) * Mathf.Lerp(1f, bodyScale, 0.35f);
            float preSwingStopDist = (config != null ? config.preSwingStopDist : 2.05f) * reachScale;
            float punchDur = config != null ? config.punchDuration : ColossusBossAnimator.DefaultPunchDuration;
            float cooldownDur = config != null ? config.comboCooldown : 0.80f;
            bool comboHit2 = config == null || config.enableSecondHit;

            float idleTurnMax = (config != null ? config.idleTurnSpeedDeg : 72f) * weightTurnMul;
            float pursuitTurnMax = (config != null ? config.pursuitTurnSpeedDeg : 82f) * weightTurnMul;
            float windupTurnMax = (config != null ? config.windupTurnSpeedDeg : 38f) * weightTurnMul;
            float recoveryTurnMax = (config != null ? config.recoveryTurnSpeedDeg : 22f) * weightTurnMul;
            float yawAccel = (config != null ? config.yawAccelDegPerSec2 : 220f) * weightTurnMul;
            float attackStartMaxAngle = config != null ? config.attackStartMaxAngleDeg : 42f;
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
                bool isSwinging = (punchTime >= 0.38f && punchTime < 0.65f) || (punchTime >= 1.03f && punchTime < 1.30f);
                float maxHeadYaw = isSwinging ? 0.35f : 1.25f;
                headLookYaw = Mathf.Clamp(-relYawUnityRad, -maxHeadYaw, maxHeadYaw);
                hasHeadLook = true;
            }

            // 1. State machine & Elden Ring giant attack commitment (planted feet during attacks + heavy inertial turning)
            float activeTurnNorm = 0f;
            if (mode == ColossusBossMode.Idle)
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
            else if (mode == ColossusBossMode.Punch)
            {
                activeState = ColossusBossState.Punch;
                attackActive = true;
                currentYawVelDeg = 0f;
                if (punchTime < 0f)
                {
                    punchTime = 0f;
                    impactFired1 = false;
                    impactFired2 = false;
                }
                else
                {
                    bool inActiveSwing = (punchTime >= 0.38f && punchTime < 0.65f) ||
                                         (comboHit2 && punchTime >= 1.03f && punchTime < 1.30f);
                    punchTime += dt * attackTimeScale * (inActiveSwing ? swingSpeedMul : 1f);
                    if (punchTime >= punchDur)
                    {
                        punchTime = 0f;
                        impactFired1 = false;
                        impactFired2 = false;
                    }
                }
            }
            else
            {
                // Auto gameplay AI
                comboCooldown = Mathf.Max(0f, comboCooldown - dt);

                if (attackActive)
                {
                    activeState = ColossusBossState.Punch;
                    bool inActiveSwing = (punchTime >= 0.38f && punchTime < 0.65f) ||
                                         (comboHit2 && punchTime >= 1.03f && punchTime < 1.30f);
                    punchTime += dt * attackTimeScale * (inActiveSwing ? swingSpeedMul : 1f);
                    float u = punchTime;

                    if (u < 0.38f)
                    {
                        // Hit 1 Telegraph Wind-up: planted feet (no sliding!) + slow heavy giant tracking
                        StepGiantYaw(yawToPlayerDeg, windupTurnMax, yawAccel * 0.85f, dt);
                        focusYawDeg = currentYawDeg;
                        targetLocked = false;

                        if (allowAttackSlide && !inPlace && u >= 0.08f && u <= 0.36f && distPlayer > preSwingStopDist)
                        {
                            float step = Mathf.Min(distPlayer - (preSwingStopDist - 0.05f), preSwingPushSpeed * dt);
                            MoveHorizontally(ref bossPos, currentYawDeg, step, bodyScale);
                        }
                    }
                    else if (u < 0.65f)
                    {
                        // Hit 1 Active Swing: LOCKED rotation! Player can roll/skid/dodge around!
                        targetLocked = true;
                        currentYawDeg = focusYawDeg;
                        currentYawVelDeg = 0f;
                    }
                    else if (u < 1.03f)
                    {
                        // Transition & Chamber Hit 2: planted feet + heavy giant tracking (cannot snap-whip 180!)
                        targetLocked = false;
                        StepGiantYaw(yawToPlayerDeg, windupTurnMax, yawAccel * 0.85f, dt);
                        focusYawDeg = currentYawDeg;

                        if (allowAttackSlide && !inPlace && u >= 0.68f && u <= 0.98f && distPlayer > preSwingStopDist)
                        {
                            float step = Mathf.Min(distPlayer - (preSwingStopDist - 0.05f), preSwingPushSpeed * dt);
                            MoveHorizontally(ref bossPos, currentYawDeg, step, bodyScale);
                        }
                    }
                    else if (u < 1.30f)
                    {
                        // Hit 2 Active Swing: LOCKED rotation!
                        targetLocked = true;
                        currentYawDeg = focusYawDeg;
                        currentYawVelDeg = 0f;
                    }
                    else
                    {
                        // Recovery: heavy giant drag while pulling arms back up
                        targetLocked = false;
                        StepGiantYaw(yawToPlayerDeg, recoveryTurnMax, yawAccel * 0.70f, dt);
                    }

                    if (punchTime >= punchDur)
                    {
                        attackActive = false;
                        punchTime = -1f;
                        targetLocked = false;
                        comboCooldown = cooldownDur;
                        activeState = ColossusBossState.Idle;
                    }
                }
                else if (playerTarget != null && distPlayer <= attackRange && comboCooldown <= 0f && absAngleToPlayer <= attackStartMaxAngle)
                {
                    // Initiate planted 2-hit giant claw combo only once the giant has turned into its front strike cone
                    attackActive = true;
                    punchTime = 0f;
                    targetLocked = false;
                    impactFired1 = false;
                    impactFired2 = false;
                    focusYawDeg = currentYawDeg;
                    currentYawVelDeg = 0f;
                    activeState = ColossusBossState.Punch;
                    DevLog.Action("Boss", "ComboStart", $"dist={distPlayer:F2} scale={bodyScale:F2}");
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

            // Plant soles cleanly on ground
            bossPos.y = SampleGroundY(bossPos, bodyScale);
            transform.SetPositionAndRotation(bossPos, Quaternion.Euler(0f, currentYawDeg, 0f));

            if (lockOnFocusPoint != null)
            {
                float focusH = config != null ? config.lockOnFocusHeight : 1.65f;
                lockOnFocusPoint.localPosition = new Vector3(0f, focusH, 0f);
            }

            // 2. Apply procedural pose + update claw smear & contact detection
            if (activeState == ColossusBossState.Punch)
            {
                float u = Mathf.Max(0f, punchTime);
                bool isSwingOrSettle = (u >= 0.38f && u < 0.68f) || (u >= 1.03f && u < 1.33f);
                float poseDamp = isSwingOrSettle ? 42f : 14f;

                ColossusBossPose targetPose = ColossusBossAnimator.ComputePose(ColossusBossState.Punch, time, runPhase, u, comboHit2);
                bossAnimator.ApplyPose(targetPose, poseDamp, dt, hasHeadLook, headLookPitch, headLookYaw);

                // Clean per-bone smear cutoff between swings (exact world-boss.js lines 430-445)
                if (bossSmear != null)
                {
                    if (u >= 0.65f && u < 1.03f) bossSmear.ResetSmear(SmearArmSide.Right);
                    if (u >= 1.30f) bossSmear.ResetSmear(SmearArmSide.Left);

                    float smearScale = ComputeSmearScale(u);
                    if (smearScale > 0f)
                    {
                        SmearArmSide armSide = u < 0.95f ? SmearArmSide.Right : SmearArmSide.Left;
                        float lagWeight = (u >= 0.38f && u <= 0.65f) || (u >= 1.03f && u <= 1.30f)
                            ? (config != null ? config.smearLagWeight : 6.8f)
                            : 18.0f;
                        bossSmear.StepLag(dt, lagWeight, smearScale, armSide);
                    }
                    else
                    {
                        bossSmear.ResetSmear(SmearArmSide.Both);
                    }
                }

                // Upper-body claw contact detection (scaled with giant bodyScale)
                bool playerInvulnerable = playerLocomotion != null &&
                                          playerLocomotion.State != null &&
                                          playerLocomotion.State.IsEvadeInvulnerable;
                bool playerBlocking = playerLocomotion != null &&
                                      playerLocomotion.State != null &&
                                      playerLocomotion.State.Blocking;
                if (playerTarget != null && !playerInvulnerable)
                {
                    float hitR = (config != null ? config.hitCheckRadius : 1.25f) * hitRadiusScale;
                    float hitY = (config != null ? config.hitVerticalTolerance : 1.15f) * hitVertScale;

                    if (!impactFired1 && u >= 0.42f && u <= 0.64f && bossAnimator.RightHandBone != null)
                    {
                        if (CheckClawHitPlayer(bossAnimator.RightHandBone, playerPos, hitR, hitY, bodyScale, out Vector3 hitPt))
                        {
                            impactFired1 = true;
                            if (playerBlocking)
                            {
                                cameraImpulse?.AddVerticalImpact(0.055f);
                                DevLog.Action("Boss", "Blocked", $"hit=1 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                            }
                            else
                            {
                                float shake = config != null ? config.hit1CameraShake : 0.25f;
                                cameraImpulse?.AddVerticalImpact(shake * 0.35f);
                                DevLog.Action("Boss", "Hit", $"hit=1 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                                OnHitPlayer?.Invoke(1, hitPt);
                            }
                        }
                    }

                    if (!impactFired2 && comboHit2 && u >= 1.07f && u <= 1.29f && bossAnimator.LeftHandBone != null)
                    {
                        if (CheckClawHitPlayer(bossAnimator.LeftHandBone, playerPos, hitR, hitY, bodyScale, out Vector3 hitPt))
                        {
                            impactFired2 = true;
                            if (playerBlocking)
                            {
                                cameraImpulse?.AddVerticalImpact(0.065f);
                                DevLog.Action("Boss", "Blocked", $"hit=2 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                            }
                            else
                            {
                                float shake = config != null ? config.hit2CameraShake : 0.28f;
                                cameraImpulse?.AddVerticalImpact(shake * 0.40f);
                                DevLog.Action("Boss", "Hit", $"hit=2 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                                OnHitPlayer?.Invoke(2, hitPt);
                            }
                        }
                    }
                }
            }
            else
            {
                ColossusBossPose targetPose = ColossusBossAnimator.ComputePose(activeState, time, runPhase, -1f, comboHit2, activeTurnNorm, turnStepPhase);
                bossAnimator.ApplyPose(targetPose, 12f, dt, hasHeadLook, headLookPitch, headLookYaw);
                bossSmear?.ResetSmear(SmearArmSide.Both);
            }
        }

        /// <summary>
        /// Exposes the precision Perfect Dodge window right as either boss claw accelerates
        /// toward the player (Hit 1 Right Claw: 0.24..0.62s, Hit 2 Left Claw: 0.89..1.27s).
        /// </summary>
        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            threat = default;
            if (activeState != ColossusBossState.Punch || !attackActive || punchTime < 0f)
            {
                return false;
            }

            float u = punchTime;
            bool comboHit2 = config == null || config.enableSecondHit;
            float bodyScale = ComputeBodyScale();
            float reachScale = Mathf.Lerp(1f, bodyScale, 0.78f);
            float handRange = 2.75f * Mathf.Lerp(1f, bodyScale, 0.65f);
            float scaledAttackRange = (config != null ? config.attackRange : 3.65f) * reachScale;
            float rangeLimit = Mathf.Max(maxThreatRange, scaledAttackRange + 1.35f * bodyScale);
            float distPlayer = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(playerPos.x, playerPos.z));

            // Hit 1 (Right Claw horizontal sweep: active hit 0.42..0.64s)
            if (!impactFired1 && u >= 0.24f && u <= 0.62f)
            {
                Vector3 handPos = bossAnimator.RightHandBone != null
                    ? bossAnimator.RightHandBone.position
                    : transform.position + transform.forward * (1.8f * bodyScale) + Vector3.up * (1.4f * bodyScale);
                float handDist = Vector2.Distance(new Vector2(handPos.x, handPos.z), new Vector2(playerPos.x, playerPos.z));
                if (distPlayer <= rangeLimit || handDist <= handRange)
                {
                    threat = new DodgeThreatInfo
                    {
                        AttackId = 1,
                        ThreatWorldPos = handPos,
                        PreferMirrorDodge = false, // Hit 1 Right Claw sweeps across -> duck Left under the arc
                        WindowProgress01 = Mathf.InverseLerp(0.24f, 0.62f, u),
                    };
                    return true;
                }
            }

            // Hit 2 (Left Claw return sweep: active hit 1.07..1.29s)
            if (comboHit2 && !impactFired2 && u >= 0.89f && u <= 1.27f)
            {
                Vector3 handPos = bossAnimator.LeftHandBone != null
                    ? bossAnimator.LeftHandBone.position
                    : transform.position + transform.forward * (1.8f * bodyScale) + Vector3.up * (1.4f * bodyScale);
                float handDist = Vector2.Distance(new Vector2(handPos.x, handPos.z), new Vector2(playerPos.x, playerPos.z));
                if (distPlayer <= rangeLimit || handDist <= handRange)
                {
                    threat = new DodgeThreatInfo
                    {
                        AttackId = 2,
                        ThreatWorldPos = handPos,
                        PreferMirrorDodge = true, // Hit 2 Left Claw returns -> mirrored duck Right under the arc
                        WindowProgress01 = Mathf.InverseLerp(0.89f, 1.27f, u),
                    };
                    return true;
                }
            }

            return false;
        }

        public void NotifyAttackDodged(int attackId)
        {
            if (attackId == 1)
            {
                impactFired1 = true;
            }
            else if (attackId == 2)
            {
                impactFired2 = true;
            }
            DevLog.Action("Boss", "SwingDodged", $"hit={attackId} punchT={punchTime:F3}");
        }

        private bool CheckClawHitPlayer(Transform handBone, Vector3 playerPos, float hitRadius, float hitVertTol, float bodyScale, out Vector3 hitPoint)
        {
            Vector3 wristWS = handBone.position;
            Vector3 tipWS = handBone.TransformPoint(new Vector3(0f, -0.12f, 0.08f));
            hitPoint = tipWS;

            // Check against unified NikoHitboxes 15-segment OBBs first if present (radius scaled with giant hand)
            float sphereR = 0.55f * Mathf.Lerp(1f, bodyScale, 0.65f);
            if (playerHitboxes != null && playerHitboxes.TestSphereOverlap(tipWS, sphereR, out _))
            {
                return true;
            }

            float nikoChestY = playerPos.y + 1.05f;
            float wristDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(wristWS.x, wristWS.z));
            float tipDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(tipWS.x, tipWS.z));
            float yDist = Mathf.Abs(tipWS.y - nikoChestY);
            return Mathf.Min(wristDist, tipDist) <= hitRadius && yDist <= hitVertTol;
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

        private float SampleGroundY(Vector3 pos, float bodyScale)
        {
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
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (h.normal.y < 0.55f) continue;
                if (h.point.y > pos.y + 0.85f * Mathf.Max(1f, bodyScale)) continue;
                if (h.point.y > bestY) bestY = h.point.y;
            }
            return bestY > float.NegativeInfinity ? bestY : pos.y;
        }

        public static float ComputeSmearScale(float punchTime)
        {
            if (punchTime >= 0.38f && punchTime < 0.65f)
            {
                if (punchTime <= 0.58f) return 1f;
                return 1f - SmoothStep(punchTime, 0.58f, 0.65f);
            }
            if (punchTime >= 1.03f && punchTime < 1.30f)
            {
                if (punchTime <= 1.23f) return 1f;
                return 1f - SmoothStep(punchTime, 1.23f, 1.30f);
            }
            return 0f;
        }

        private static float SmoothStep(float x, float edge0, float edge1)
        {
            if (x <= edge0) return 0f;
            if (x >= edge1) return 1f;
            float t = (x - edge0) / (edge1 - edge0);
            return t * t * (3f - 2f * t);
        }

        private static float DampAngleDeg(float currentDeg, float targetDeg, float rate, float dt)
        {
            float diff = Mathf.DeltaAngle(currentDeg, targetDeg);
            return currentDeg + diff * (1f - Mathf.Exp(-rate * dt));
        }
    }
}
