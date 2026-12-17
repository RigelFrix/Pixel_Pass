using System;
using Niko.Character;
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
    public sealed class ColossusBossController : MonoBehaviour, IDodgeableThreat, ICameraCombatActor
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
        private MaterialPropertyBlock fissureBlock;
        private Vector3 riftCentre;
        private bool riftPlaced;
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
            attackActive = targetLocked = riftPlaced = false;
            punchTime = -1f;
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

            // Lock facing and range after the tell. A miss leaves the giant open during recovery.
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

            // Plant soles cleanly on ground
            bossPos.y = SampleGroundY(bossPos, bodyScale);
            if (dt > 1e-4f)
            {
                Vector3 rawVel = (bossPos - lastSampledBossPos) / dt;
                rawVel.y = 0f;
                estimatedBossVelocity = Vector3.Lerp(estimatedBossVelocity, Vector3.ClampMagnitude(rawVel, 14f), 1f - Mathf.Exp(-10f * dt));
            }
            lastSampledBossPos = bossPos;
            transform.SetPositionAndRotation(bossPos, Quaternion.Euler(0f, currentYawDeg, 0f));

            if (lockOnFocusPoint != null)
            {
                float focusH = config.lockOnFocusHeight;
                lockOnFocusPoint.localPosition = new Vector3(0f, focusH, 0f);
            }

            if (!attackActive)
            {
                var pose = ColossusBossAnimator.ComputePose(activeState, time, runPhase, activeTurnNorm, turnStepPhase);
                bossAnimator.ApplyPose(pose, 12f, dt, hasHeadLook, headLookPitch, headLookYaw);
                bossSmear?.ResetSmear(SmearArmSide.Both);
                return;
            }

            float previousTime = punchTime - dt * attackTimeScale;
            // A 170 ms swing can span 60 degrees in one slow frame. Sample the actual
            // posed hand along the arc so a long chord cannot cut inside the player.
            if (havePalm && !resolved && !strike.Stomp && !strike.Slam && playerTarget != null &&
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
                if (attackActive)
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
