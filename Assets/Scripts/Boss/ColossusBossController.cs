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
    public sealed class ColossusBossController : MonoBehaviour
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

        private Vector3 homePosition;
        private float homeYawDeg;
        private float currentYawDeg;

        private ColossusBossState activeState = ColossusBossState.Idle;
        private float runPhase;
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
            float runSpeed = config != null ? config.runSpeed : 3.1f;
            float attackRange = config != null ? config.attackRange : 3.65f;
            float pursuitStopDist = config != null ? config.pursuitStopDist : 2.65f;
            float engageMaxRange = config != null ? config.engageMaxRange : 14.0f;
            float homeReturnDist = config != null ? config.homeReturnDist : 0.40f;
            float preSwingPushSpeed = config != null ? config.preSwingPushSpeed : 2.6f;
            float preSwingStopDist = config != null ? config.preSwingStopDist : 2.05f;
            float punchDur = config != null ? config.punchDuration : ColossusBossAnimator.DefaultPunchDuration;
            float cooldownDur = config != null ? config.comboCooldown : 0.80f;
            bool comboHit2 = config == null || config.enableSecondHit;

            Vector3 bossPos = transform.position;
            Vector3 playerPos = playerTarget != null ? playerTarget.position : homePosition + transform.forward * 20f;
            float dxP = playerPos.x - bossPos.x;
            float dzP = playerPos.z - bossPos.z;
            float distPlayer = Mathf.Sqrt(dxP * dxP + dzP * dzP);

            float dxH = homePosition.x - bossPos.x;
            float dzH = homePosition.z - bossPos.z;
            float distHome = Mathf.Sqrt(dxH * dxH + dzH * dzH);

            float yawToPlayerDeg = distPlayer > 0.001f ? Mathf.Atan2(dxP, dzP) * Mathf.Rad2Deg : homeYawDeg;

            // Compute head-locking offset toward player's chest (world-boss.js lines 224-245)
            bool hasHeadLook = false;
            float headLookPitch = 0f;
            float headLookYaw = 0f;
            if (playerTarget != null && distPlayer < engageMaxRange && distPlayer > 0.01f)
            {
                float nikoChestY = playerPos.y + 1.05f;
                float bossChestY = bossPos.y + 1.85f;
                float vertDist = nikoChestY - bossChestY;
                float horizDist = Mathf.Max(0.4f, distPlayer);
                headLookPitch = Mathf.Clamp(-Mathf.Atan2(vertDist, horizDist), -0.45f, 0.45f);

                // Three.js relYaw is positive turning LEFT; Unity yaw delta is positive turning RIGHT -> negate for Three.js pose space
                float relYawUnityRad = Mathf.DeltaAngle(currentYawDeg, yawToPlayerDeg) * Mathf.Deg2Rad;
                bool isSwinging = (punchTime >= 0.38f && punchTime < 0.65f) || (punchTime >= 1.03f && punchTime < 1.30f);
                float maxHeadYaw = isSwinging ? 0.35f : 1.25f;
                headLookYaw = Mathf.Clamp(-relYawUnityRad, -maxHeadYaw, maxHeadYaw);
                hasHeadLook = true;
            }

            // 1. State machine & Sekiro phased attack commitment (world-boss.js lines 247-393)
            if (mode == ColossusBossMode.Idle)
            {
                activeState = ColossusBossState.Idle;
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;
            }
            else if (mode == ColossusBossMode.Run)
            {
                activeState = ColossusBossState.Run;
                attackActive = false;
                punchTime = -1f;
                targetLocked = false;
                runPhase += dt * 6.2f;
                if (!inPlace && distPlayer > 2.05f)
                {
                    currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 10f, dt);
                    float step = Mathf.Min(distPlayer - 1.95f, runSpeed * dt);
                    MoveHorizontally(ref bossPos, currentYawDeg, step);
                }
            }
            else if (mode == ColossusBossMode.Punch)
            {
                activeState = ColossusBossState.Punch;
                attackActive = true;
                if (punchTime < 0f)
                {
                    punchTime = 0f;
                    impactFired1 = false;
                    impactFired2 = false;
                }
                else
                {
                    punchTime += dt;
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
                    punchTime += dt;
                    float u = punchTime;

                    if (u < 0.38f)
                    {
                        // Hit 1 Telegraph Wind-up: track player + pre-swing forward lunge
                        currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 12f, dt);
                        focusYawDeg = currentYawDeg;
                        targetLocked = false;

                        if (!inPlace && u >= 0.08f && u <= 0.36f && distPlayer > preSwingStopDist)
                        {
                            float step = Mathf.Min(distPlayer - (preSwingStopDist - 0.05f), preSwingPushSpeed * dt);
                            MoveHorizontally(ref bossPos, currentYawDeg, step);
                        }
                    }
                    else if (u < 0.65f)
                    {
                        // Hit 1 Active Swing: LOCKED rotation! Player can sidestep/dodge around!
                        targetLocked = true;
                        currentYawDeg = focusYawDeg;
                    }
                    else if (u < 1.03f)
                    {
                        // Transition & Chamber Hit 2: retarget + pre-swing push
                        targetLocked = false;
                        currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 12f, dt);
                        focusYawDeg = currentYawDeg;

                        if (!inPlace && u >= 0.68f && u <= 0.98f && distPlayer > preSwingStopDist)
                        {
                            float step = Mathf.Min(distPlayer - (preSwingStopDist - 0.05f), preSwingPushSpeed * dt);
                            MoveHorizontally(ref bossPos, currentYawDeg, step);
                        }
                    }
                    else if (u < 1.30f)
                    {
                        // Hit 2 Active Swing: LOCKED rotation!
                        targetLocked = true;
                        currentYawDeg = focusYawDeg;
                    }
                    else
                    {
                        // Recovery tracking
                        targetLocked = false;
                        currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 4f, dt);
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
                else if (playerTarget != null && distPlayer <= attackRange && comboCooldown <= 0f)
                {
                    // Initiate 2-hit claw combo
                    attackActive = true;
                    punchTime = 0f;
                    targetLocked = false;
                    impactFired1 = false;
                    impactFired2 = false;
                    focusYawDeg = yawToPlayerDeg;
                    activeState = ColossusBossState.Punch;
                    DevLog.Action("Boss", "ComboStart", $"dist={distPlayer:F2}");
                }
                else if (playerTarget != null && distPlayer > attackRange && distPlayer < engageMaxRange)
                {
                    // Pursue player to strike distance
                    activeState = ColossusBossState.Run;
                    runPhase += dt * 6.2f;
                    if (!inPlace)
                    {
                        currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 8.5f, dt);
                        float step = Mathf.Max(0f, Mathf.Min(distPlayer - pursuitStopDist, runSpeed * dt));
                        MoveHorizontally(ref bossPos, currentYawDeg, step);
                    }
                }
                else if (playerTarget != null && distPlayer <= attackRange && comboCooldown > 0f)
                {
                    // Combat cadence alert guard stance
                    activeState = ColossusBossState.Idle;
                    currentYawDeg = DampAngleDeg(currentYawDeg, yawToPlayerDeg, 7.5f, dt);
                }
                else if (distHome > homeReturnDist && distPlayer >= engageMaxRange)
                {
                    // Player retreated -> return home
                    activeState = ColossusBossState.Run;
                    runPhase += dt * 6.0f;
                    if (!inPlace)
                    {
                        float yawToHome = Mathf.Atan2(dxH, dzH) * Mathf.Rad2Deg;
                        currentYawDeg = DampAngleDeg(currentYawDeg, yawToHome, 8.5f, dt);
                        float step = Mathf.Max(0f, Mathf.Min(distHome - 0.25f, runSpeed * dt));
                        MoveHorizontally(ref bossPos, currentYawDeg, step);
                    }
                }
                else
                {
                    // Home base idle
                    activeState = ColossusBossState.Idle;
                    float lookYaw = (playerTarget != null && distPlayer < engageMaxRange && distPlayer > 0.01f)
                        ? yawToPlayerDeg
                        : homeYawDeg;
                    currentYawDeg = DampAngleDeg(currentYawDeg, lookYaw, 6f, dt);
                }
            }

            // Plant soles cleanly on ground
            bossPos.y = SampleGroundY(bossPos);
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
                float poseDamp = isSwingOrSettle ? 45f : 18f;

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

                // Upper-body claw contact detection (world-boss.js lines 448-470)
                if (playerTarget != null)
                {
                    float hitR = config != null ? config.hitCheckRadius : 1.25f;
                    float hitY = config != null ? config.hitVerticalTolerance : 1.15f;

                    if (!impactFired1 && u >= 0.42f && u <= 0.64f && bossAnimator.RightHandBone != null)
                    {
                        if (CheckClawHitPlayer(bossAnimator.RightHandBone, playerPos, hitR, hitY, out Vector3 hitPt))
                        {
                            impactFired1 = true;
                            float shake = config != null ? config.hit1CameraShake : 0.25f;
                            cameraImpulse?.AddVerticalImpact(shake * 0.35f);
                            DevLog.Action("Boss", "Hit", $"hit=1 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                            OnHitPlayer?.Invoke(1, hitPt);
                        }
                    }

                    if (!impactFired2 && comboHit2 && u >= 1.07f && u <= 1.29f && bossAnimator.LeftHandBone != null)
                    {
                        if (CheckClawHitPlayer(bossAnimator.LeftHandBone, playerPos, hitR, hitY, out Vector3 hitPt))
                        {
                            impactFired2 = true;
                            float shake = config != null ? config.hit2CameraShake : 0.28f;
                            cameraImpulse?.AddVerticalImpact(shake * 0.40f);
                            DevLog.Action("Boss", "Hit", $"hit=2 pos=({hitPt.x:F2},{hitPt.y:F2},{hitPt.z:F2})");
                            OnHitPlayer?.Invoke(2, hitPt);
                        }
                    }
                }
            }
            else
            {
                ColossusBossPose targetPose = ColossusBossAnimator.ComputePose(activeState, time, runPhase, -1f, comboHit2);
                bossAnimator.ApplyPose(targetPose, 14f, dt, hasHeadLook, headLookPitch, headLookYaw);
                bossSmear?.ResetSmear(SmearArmSide.Both);
            }
        }

        private bool CheckClawHitPlayer(Transform handBone, Vector3 playerPos, float hitRadius, float hitVertTol, out Vector3 hitPoint)
        {
            Vector3 wristWS = handBone.position;
            Vector3 tipWS = handBone.TransformPoint(new Vector3(0f, -0.12f, 0.08f));
            hitPoint = tipWS;

            // Check against unified NikoHitboxes 15-segment OBBs first if present
            if (playerHitboxes != null && playerHitboxes.TestSphereOverlap(tipWS, 0.55f, out _))
            {
                return true;
            }

            float nikoChestY = playerPos.y + 1.05f;
            float wristDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(wristWS.x, wristWS.z));
            float tipDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(tipWS.x, tipWS.z));
            float yDist = Mathf.Abs(tipWS.y - nikoChestY);
            return Mathf.Min(wristDist, tipDist) <= hitRadius && yDist <= hitVertTol;
        }

        private void MoveHorizontally(ref Vector3 pos, float yawDeg, float step)
        {
            if (step <= 1e-5f) return;
            float rad = yawDeg * Mathf.Deg2Rad;
            Vector3 next = new Vector3(pos.x + Mathf.Sin(rad) * step, pos.y, pos.z + Mathf.Cos(rad) * step);
            // Only advance if solid floor exists under destination (keeps boss from walking off cliffs)
            float nextGround = SampleGroundY(next);
            if (Mathf.Abs(nextGround - pos.y) <= 0.75f)
            {
                pos.x = next.x;
                pos.z = next.z;
            }
        }

        private float SampleGroundY(Vector3 pos)
        {
            Vector3 origin = new Vector3(pos.x, pos.y + 1.5f, pos.z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 6.0f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = groundHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (h.normal.y < 0.55f) continue;
                if (h.point.y > pos.y + 0.85f) continue;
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
