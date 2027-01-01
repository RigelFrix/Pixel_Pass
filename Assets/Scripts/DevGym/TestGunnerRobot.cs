using System;
using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.DevGym
{
    public enum TestGunnerState
    {
        Standby = 0,
        Tracking = 1,
        Charging = 2,
        Firing = 3,
    }

    /// <summary>
    /// Grounded heavy gunner robot with an oversized cannon that fires fast medium-sized cube bullets
    /// directly at Niko for testing ground Perfect Dodges (F), Directional Big-Steps, Blocks, and
    /// unlocked Perfect-Timed Jump Dodges (Space Front Twist Flip).
    /// Implements <see cref="IDodgeableThreat"/> so locking onto the robot opens per-bullet Perfect Dodge
    /// windows right before each fast cube bullet arrives.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Test Gunner Robot")]
    public sealed class TestGunnerRobot : MonoBehaviour, IDodgeableThreat, ICounterableProjectileThreat, ICameraCombatActor, ICombatImpactReceiver
    {
        private sealed class TrackedBullet
        {
            public int AttackId;
            public TestCubeMissile Bullet;
            public bool Dodged;
        }

        private static readonly Color VisorStandbyColor = new(0.18f, 0.78f, 1.0f, 1f);
        private static readonly Color VisorTrackingColor = new(1.0f, 0.72f, 0.14f, 1f);
        private static readonly Color VisorFireColor = new(1.0f, 0.16f, 0.14f, 1f);

        [Header("Target & Activation")]
        [SerializeField] private Transform playerTarget;
        [SerializeField] private bool firingEnabled = true;
        [Tooltip("Play Mode hotkey to toggle Gunner Robot firing on/off while testing dodges.")]
        [SerializeField] private Key toggleFiringKey = Key.F9;
        [Min(5f)]
        [SerializeField] private float engageRange = 36f;
        [Min(2f)]
        [SerializeField] private float minEngageRange = 3.0f;

        [Header("Fire Cadence & Telegraph")]
        [Tooltip("When true, fires cube bullets continuously every burstSpacing with no cooldown pause after engaging.")]
        [SerializeField] private bool continuousFire = true;
        [Min(0f)]
        [Tooltip("Cooldown seconds between bursts when continuousFire is disabled.")]
        [SerializeField] private float fireInterval = 0f;
        [Min(0.12f)]
        [Tooltip("Initial charge-up telegraph before starting to fire.")]
        [SerializeField] private float chargeDuration = 0.45f;
        [Range(1, 6)]
        [Tooltip("Number of bullets per burst when continuousFire is disabled.")]
        [SerializeField] private int burstCount = 3;
        [Min(0.15f)]
        [Tooltip("Seconds between consecutive fast medium cube bullets.")]
        [SerializeField] private float burstSpacing = 0.48f;
        [Range(0f, 1f)]
        [Tooltip("0 = fires straight at Niko's current chest position; >0 leads moving player velocity.")]
        [SerializeField] private float aimLeadFactor = 0.12f;

        [Header("Fast Medium Cube Bullet Settings")]
        [SerializeField] private TestCubeMissile bulletPrefab;
        [SerializeField] private Material fallbackBulletMaterial;
        [Min(8f)]
        [Tooltip("Bullet flight speed (m/s) — fast medium cube bullets for reactive dodge testing.")]
        [SerializeField] private float bulletSpeed = 42f;
        [Min(0.2f)]
        [Tooltip("Visual edge length of each medium cube bullet in meters.")]
        [SerializeField] private float bulletCubeSize = 0.65f;
        [Min(0.15f)]
        [Tooltip("Hurtbox hit radius of each medium cube bullet against Niko.")]
        [SerializeField] private float bulletHitRadius = 0.42f;
        [Min(0.5f)]
        [Tooltip("Near-miss radius around Niko's chest.")]
        [SerializeField] private float bulletNearMissRadius = 1.65f;
        [Min(0.5f)]
        [SerializeField] private float bulletMaxLifetime = 3.5f;
        [SerializeField] private LayerMask bulletWorldLayers = ~0;

        [Header("Perfect Dodge Window (Ranged Bullet Timing)")]
        [Tooltip("Seconds before bullet impact during which pressing F (or unlocked Space) triggers a Perfect Dodge.")]
        [Range(0.10f, 0.45f)]
        [SerializeField] private float perfectDodgeLeadSec = 0.26f;
        [Tooltip("Lateral corridor radius (meters) around Niko within which an approaching bullet counts as a dodgeable threat.")]
        [Range(0.8f, 3.5f)]
        [SerializeField] private float perfectDodgeCorridorRadius = 2.25f;

        [Header("Robot Rig & Huge Cannon Visuals")]
        [SerializeField] private Transform upperBodyPivot;
        [SerializeField] private Transform gunPivot;
        [SerializeField] private Transform gunBarrelSlide;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private Transform muzzleFlashVisual;
        [SerializeField] private MeshRenderer visorRenderer;
        [SerializeField] private MeshRenderer barrelCoreRenderer;
        [SerializeField] private LineRenderer telegraphLaser;
        [SerializeField] private float turnSpeedDeg = 160f;
        [SerializeField] private float barrelRecoilDistance = 0.72f;
        [SerializeField] private float bodyRecoilPitchDeg = 8.5f;

        [Header("Live Dodge Telemetry (Read-Only)")]
        [SerializeField] private int bulletsFired;
        [SerializeField] private int playerHits;
        [SerializeField] private int playerDodges;
        [SerializeField] private int playerNearMisses;
        [SerializeField] private int counterHitsTaken;

        private readonly List<TrackedBullet> activeBullets = new(12);
        private CharacterLocomotionController playerLoco;
        private CharacterHitboxes playerHitboxes;
        private CameraImpulseFeedback cameraImpulse;
        private MaterialPropertyBlock glowMpb;
        private Material runtimeFallbackMat;

        private TestGunnerState currentState = TestGunnerState.Standby;
        private Vector3 lastPlayerPos;
        private Vector3 estimatedPlayerVel;
        private Vector3 barrelRestLocalPos;
        private float cooldownTimer;
        private float chargeTimer;
        private int burstRemaining;
        private float burstTimer;
        private float recoilOffset;
        private float muzzleFlashTimer;
        private int nextAttackId = 1000;
        private Vector3 impactPushVelocity;
        private float impactRecoilIntensity01;
        private SecondOrderSpring3 impactTiltSpring;
        private bool impactSpringInit;

        public TestGunnerState CurrentState => currentState;
        public bool FiringEnabled
        {
            get => firingEnabled;
            set
            {
                firingEnabled = value;
                if (!firingEnabled) ResetCycle(TestGunnerState.Standby);
            }
        }
        public int BulletsFired => bulletsFired;
        public int PlayerHits => playerHits;
        public int PlayerDodges => playerDodges;
        public int PlayerNearMisses => playerNearMisses;
        public int CounterHitsTaken => counterHitsTaken;
        public float BulletSpeed => bulletSpeed;
        public float BulletCubeSize => bulletCubeSize;
        public Vector3 CurrentImpactVelocity => impactPushVelocity;
        public float CurrentRecoilIntensity01 => impactRecoilIntensity01;

        private void Awake()
        {
            glowMpb = new MaterialPropertyBlock();
            if (gunBarrelSlide != null) barrelRestLocalPos = gunBarrelSlide.localPosition;
            cooldownTimer = Mathf.Min(0.75f, fireInterval * 0.5f);
            impactTiltSpring.Configure(3.5f, 0.48f, 0.9f);
            impactTiltSpring.Reset(Vector3.zero);
            impactSpringInit = true;
            HideTelegraphs();
        }

        private void OnEnable()
        {
            CameraCombatRegistry.Register(this);
            DodgeThreatRegistry.Register(this);
        }

        private void OnDisable()
        {
            CameraCombatRegistry.Unregister(this);
            DodgeThreatRegistry.Unregister(this);
        }

        private void OnDestroy()
        {
            if (runtimeFallbackMat != null)
            {
                Destroy(runtimeFallbackMat);
                runtimeFallbackMat = null;
            }
        }

        public void ConfigureRuntime(
            Transform target,
            TestCubeMissile prefab,
            Material fallbackMat,
            Transform upperBody,
            Transform gun,
            Transform barrelSlide,
            Transform muzzle,
            Transform muzzleFlash,
            MeshRenderer visor,
            MeshRenderer barrelCore,
            LineRenderer laser)
        {
            playerTarget = target;
            bulletPrefab = prefab;
            fallbackBulletMaterial = fallbackMat;
            upperBodyPivot = upperBody;
            gunPivot = gun;
            gunBarrelSlide = barrelSlide;
            muzzlePoint = muzzle;
            muzzleFlashVisual = muzzleFlash;
            visorRenderer = visor;
            barrelCoreRenderer = barrelCore;
            telegraphLaser = laser;
            if (gunBarrelSlide != null) barrelRestLocalPos = gunBarrelSlide.localPosition;
            HideTelegraphs();
        }

        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            threat = default;
            PruneDeadBullets();
            if (activeBullets.Count == 0) return false;

            Vector3 chestPos = playerPos + Vector3.up * 1.05f;
            float bestLead = float.PositiveInfinity;
            TrackedBullet best = null;

            for (int i = 0; i < activeBullets.Count; i++)
            {
                TrackedBullet tb = activeBullets[i];
                if (tb == null || tb.Dodged || tb.Bullet == null || !tb.Bullet.IsActive) continue;

                Vector3 vel = tb.Bullet.Velocity;
                float spd = vel.magnitude;
                if (spd < 1f) continue;

                Vector3 dir = vel / spd;
                Vector3 toPlayer = chestPos - tb.Bullet.transform.position;
                float along = Vector3.Dot(toPlayer, dir);
                float tImpact = along / spd;
                if (tImpact < -0.04f || tImpact > perfectDodgeLeadSec) continue;

                Vector3 closestOnRay = tb.Bullet.transform.position + dir * Mathf.Max(0f, along);
                float lateralDist = Vector3.Distance(closestOnRay, chestPos);
                if (lateralDist > perfectDodgeCorridorRadius) continue;

                if (tImpact < bestLead)
                {
                    bestLead = tImpact;
                    best = tb;
                }
            }

            if (best == null) return false;

            threat = new DodgeThreatInfo
            {
                AttackId = best.AttackId,
                ThreatWorldPos = best.Bullet.transform.position,
                PreferMirrorDodge = (best.AttackId & 1) == 0,
                WindowProgress01 = 1f - Mathf.Clamp01(Mathf.Max(0f, bestLead) / Mathf.Max(0.05f, perfectDodgeLeadSec)),
            };
            return true;
        }

        public void NotifyAttackDodged(int attackId)
        {
            for (int i = 0; i < activeBullets.Count; i++)
            {
                TrackedBullet tb = activeBullets[i];
                if (tb != null && tb.AttackId == attackId)
                {
                    tb.Dodged = true;
                    playerDodges++;
                    DevLog.Event("GunnerRobot", "BulletPerfectDodged", $"attackId={attackId} totalDodges={playerDodges}");
                    return;
                }
            }
        }

        public bool TryQueryCounterableProjectile(Vector3 playerPos, float maxRange, out CounterProjectileInfo info)
        {
            info = default;
            PruneDeadBullets();
            if (activeBullets.Count == 0) return false;

            float counterLeadSec = Mathf.Max(perfectDodgeLeadSec, 0.34f);
            float counterCorridor = Mathf.Max(perfectDodgeCorridorRadius, 2.65f);
            Vector3 chestPos = playerPos + Vector3.up * 1.05f;
            float bestLead = float.PositiveInfinity;
            TrackedBullet best = null;

            for (int i = 0; i < activeBullets.Count; i++)
            {
                TrackedBullet tb = activeBullets[i];
                if (tb == null || tb.Dodged || tb.Bullet == null || !tb.Bullet.CanBeCounterCaught) continue;

                Vector3 vel = tb.Bullet.Velocity;
                float spd = vel.magnitude;
                if (spd < 1f) continue;

                Vector3 dir = vel / spd;
                Vector3 toPlayer = chestPos - tb.Bullet.transform.position;
                float along = Vector3.Dot(toPlayer, dir);
                float tImpact = along / spd;
                if (tImpact < -0.05f || tImpact > counterLeadSec) continue;

                Vector3 closestOnRay = tb.Bullet.transform.position + dir * Mathf.Max(0f, along);
                float lateralDist = Vector3.Distance(closestOnRay, chestPos);
                if (lateralDist > counterCorridor) continue;

                if (tImpact < bestLead)
                {
                    bestLead = tImpact;
                    best = tb;
                }
            }

            if (best == null) return false;

            Vector3 aimPoint = upperBodyPivot != null
                ? upperBodyPivot.position
                : transform.position + Vector3.up * 1.85f;

            info = new CounterProjectileInfo
            {
                AttackId = best.AttackId,
                Projectile = best.Bullet,
                ShooterTransform = transform,
                ShooterAimPoint = aimPoint,
                ProjectileWorldPos = best.Bullet.transform.position,
                ProjectileSurfaceRadius = best.Bullet.SurfaceRadius,
                ReturnSpeed = Mathf.Max(48f, best.Bullet.Speed * 1.45f),
                WindowProgress01 = 1f - Mathf.Clamp01(Mathf.Max(0f, bestLead) / Mathf.Max(0.05f, counterLeadSec)),
            };
            return true;
        }

        public void NotifyProjectileCounterCaught(int attackId)
        {
            NotifyAttackDodged(attackId);
            DevLog.Action("GunnerRobot", "BulletCounterCaught", $"attackId={attackId}");
        }

        public void NotifyCounterProjectileHit(int attackId, Vector3 hitPoint)
        {
            counterHitsTaken++;
            recoilOffset = Mathf.Max(recoilOffset, barrelRecoilDistance * 1.85f);
            muzzleFlashTimer = 0.14f;
            SetGlowColors(Color.white);
            // Brief recoil stagger so the robot visibly reacts when slammed by its own bullet
            if (currentState == TestGunnerState.Firing)
            {
                burstTimer = Mathf.Max(burstTimer, 0.72f);
            }
            DevLog.Action("GunnerRobot", "CounterHit", $"attackId={attackId} totalCounterHits={counterHitsTaken} pos=({hitPoint.x:F2},{hitPoint.y:F2},{hitPoint.z:F2})");
        }

        public bool TryGetCameraCombatSnapshot(Vector3 playerPos, out CameraCombatActorSnapshot snapshot)
        {
            snapshot = default;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            Vector3 focusPt = upperBodyPivot != null
                ? upperBodyPivot.position
                : transform.position + Vector3.up * 1.85f;

            CameraEnemyAwareness awareness = CameraEnemyAwareness.Unaware;
            bool imminentThreat = false;
            float urgency = 0f;
            Vector3 threatPos = focusPt;

            if (firingEnabled)
            {
                switch (currentState)
                {
                    case TestGunnerState.Tracking:
                        awareness = CameraEnemyAwareness.Aware;
                        urgency = 0.25f;
                        break;
                    case TestGunnerState.Charging:
                        awareness = CameraEnemyAwareness.Attacking;
                        float charge01 = 1f - Mathf.Clamp01(chargeTimer / Mathf.Max(0.05f, chargeDuration));
                        urgency = Mathf.Lerp(0.45f, 0.78f, charge01);
                        imminentThreat = charge01 >= 0.65f;
                        break;
                    case TestGunnerState.Firing:
                        awareness = CameraEnemyAwareness.Attacking;
                        urgency = 0.55f;
                        imminentThreat = false;
                        break;
                }
            }

            if (TryQueryPerfectDodgeWindow(playerPos, Mathf.Max(engageRange, 28f), out DodgeThreatInfo bulletThreat))
            {
                awareness = CameraEnemyAwareness.Attacking;
                imminentThreat = true;
                urgency = Mathf.Max(urgency, Mathf.Lerp(0.75f, 0.95f, bulletThreat.WindowProgress01));
                // Keep camera threat position anchored on the stable gunner turret (focusPt), never on a 42 m/s flying bullet.
            }

            snapshot = new CameraCombatActorSnapshot
            {
                ActorTransform = transform,
                FocusPoint = focusPt,
                Velocity = Vector3.zero,
                BodyRadius = 1.05f,
                BodyHeight = 2.9f,
                Awareness = awareness,
                HasImminentThreat = imminentThreat,
                ThreatUrgency01 = urgency,
                ThreatWorldPos = threatPos,
                IsBoss = false,
                ActorId = GetInstanceID(),
            };
            return true;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (toggleFiringKey != Key.None && Keyboard.current != null && Keyboard.current[toggleFiringKey].wasPressedThisFrame)
            {
                FiringEnabled = !FiringEnabled;
                DevLog.Action("GunnerRobot", "ToggleFiring", $"enabled={firingEnabled}");
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            if (dt <= 1e-6f) return;

            StepGunner(dt);
        }

        public void StepGunner(float dt)
        {
            PruneDeadBullets();

            if (playerTarget == null) ResolvePlayerReferences();
            if (cameraImpulse == null) cameraImpulse = CameraImpulseFeedback.Active;

            UpdateRecoilAndMuzzleFlash(dt);

            if (!firingEnabled || playerTarget == null)
            {
                ResetCycle(TestGunnerState.Standby);
                SetGlowColors(VisorStandbyColor);
                return;
            }

            Vector3 curPlayerPos = playerTarget.position;
            if (lastPlayerPos.sqrMagnitude > 1e-6f && dt > 1e-5f)
            {
                Vector3 rawVel = (curPlayerPos - lastPlayerPos) / dt;
                estimatedPlayerVel = Vector3.Lerp(estimatedPlayerVel, Vector3.ClampMagnitude(rawVel, 14f), 1f - Mathf.Exp(-10f * dt));
            }
            lastPlayerPos = curPlayerPos;

            Vector3 toPlayerFlat = curPlayerPos - transform.position;
            toPlayerFlat.y = 0f;
            float flatDist = toPlayerFlat.magnitude;
            if (flatDist > engageRange || flatDist < minEngageRange)
            {
                ResetCycle(TestGunnerState.Standby);
                SetGlowColors(VisorStandbyColor);
                return;
            }

            Vector3 aimPoint = ComputeAimPoint(curPlayerPos);
            AimToward(aimPoint, dt);

            switch (currentState)
            {
                case TestGunnerState.Standby:
                    currentState = TestGunnerState.Tracking;
                    cooldownTimer = Mathf.Min(cooldownTimer, 0.55f);
                    SetGlowColors(VisorTrackingColor);
                    break;

                case TestGunnerState.Tracking:
                    SetGlowColors(VisorTrackingColor);
                    HideTelegraphs();
                    cooldownTimer -= dt;
                    if (cooldownTimer <= 0f)
                    {
                        currentState = TestGunnerState.Charging;
                        chargeTimer = chargeDuration;
                        DevLog.Event("GunnerRobot", "ChargeStart", $"dist={flatDist:F1}m burst={burstCount}");
                    }
                    break;

                case TestGunnerState.Charging:
                    chargeTimer -= dt;
                    float charge01 = 1f - Mathf.Clamp01(chargeTimer / Mathf.Max(0.05f, chargeDuration));
                    SetGlowColors(Color.Lerp(VisorTrackingColor, VisorFireColor, charge01));
                    UpdateTelegraphLaser(aimPoint, charge01);
                    if (chargeTimer <= 0f)
                    {
                        currentState = TestGunnerState.Firing;
                        burstRemaining = Mathf.Max(1, burstCount);
                        burstTimer = 0f;
                    }
                    break;

                case TestGunnerState.Firing:
                    SetGlowColors(VisorFireColor);
                    UpdateTelegraphLaser(aimPoint, 1f);
                    burstTimer -= dt;
                    if (burstTimer <= 0f)
                    {
                        FireCubeBullet(aimPoint);
                        burstTimer = burstSpacing;
                        if (!continuousFire)
                        {
                            burstRemaining--;
                            if (burstRemaining <= 0)
                            {
                                currentState = TestGunnerState.Tracking;
                                cooldownTimer = fireInterval;
                                HideTelegraphs();
                            }
                        }
                    }
                    break;
            }
        }

        public TestCubeMissile FireCubeBullet(Vector3 aimPoint)
        {
            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : (transform.position + Vector3.up * 1.85f + transform.forward * 1.8f);
            Vector3 vel = TestCubeMissile.ComputeBallisticLaunchVelocity(origin, aimPoint, bulletSpeed, 0f);

            TestCubeMissile bullet;
            if (bulletPrefab != null)
            {
                bullet = Instantiate(bulletPrefab, origin, Quaternion.LookRotation(vel.normalized, Vector3.up));
            }
            else
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "MediumCubeBullet";
                Collider col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = ResolveFallbackMaterial();
                bullet = go.AddComponent<TestCubeMissile>();
            }

            int attackId = ++nextAttackId;
            TrackedBullet tracked = new() { AttackId = attackId, Bullet = bullet, Dodged = false };
            activeBullets.Add(tracked);

            bullet.CanHitPlayerPredicate = _ =>
            {
                if (tracked.Dodged) return false;
                if (playerLoco != null && playerLoco.State != null)
                {
                    if (playerLoco.State.IsEvadeInvulnerable) return false;
                    if (playerLoco.State.Blocking)
                    {
                        cameraImpulse?.AddVerticalImpact(0.025f);
                        DevLog.Event("GunnerRobot", "BulletBlocked", $"attackId={attackId}");
                        return false;
                    }
                }
                return true;
            };

            bullet.OnHitPlayer += (_, hitPos, bone) =>
            {
                playerHits++;
                DevLog.Event("GunnerRobot", "BulletHit", $"attackId={attackId} bone={bone} hits={playerHits}");
            };
            bullet.OnNearMiss += (_, _, dist) =>
            {
                playerNearMisses++;
                DevLog.Event("GunnerRobot", "BulletNearMiss", $"attackId={attackId} dist={dist:F2}m");
            };

            bullet.LaunchWithVelocity(
                transform,
                playerTarget,
                playerHitboxes,
                cameraImpulse,
                origin,
                vel,
                launchGravity: 0f,
                launchHomingDegPerSec: 0f,
                launchHitRadius: bulletHitRadius,
                launchNearMissRadius: bulletNearMissRadius,
                launchMaxLifetime: bulletMaxLifetime,
                launchWorldLayers: bulletWorldLayers,
                visualScale: bulletCubeSize);

            bulletsFired++;
            recoilOffset = barrelRecoilDistance;
            muzzleFlashTimer = 0.065f;
            if (muzzleFlashVisual != null)
            {
                muzzleFlashVisual.gameObject.SetActive(true);
                muzzleFlashVisual.localScale = Vector3.one * (bulletCubeSize * 1.45f);
            }

            DevLog.Action("GunnerRobot", "FireCubeBullet",
                $"attackId={attackId} speed={bulletSpeed:F1} size={bulletCubeSize:F2} fired={bulletsFired}");
            return bullet;
        }

        private Vector3 ComputeAimPoint(Vector3 playerPos)
        {
            Vector3 chest = playerPos + Vector3.up * 1.08f;
            if (aimLeadFactor <= 0.001f) return chest;
            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : (transform.position + Vector3.up * 1.85f);
            float flightTime = Mathf.Clamp(Vector3.Distance(origin, chest) / Mathf.Max(8f, bulletSpeed), 0f, 0.85f);
            Vector3 flatVel = new(estimatedPlayerVel.x, 0f, estimatedPlayerVel.z);
            return chest + flatVel * (flightTime * aimLeadFactor);
        }

        private void AimToward(Vector3 aimPoint, float dt)
        {
            Vector3 toFlat = aimPoint - transform.position;
            toFlat.y = 0f;
            if (toFlat.sqrMagnitude > 1e-4f)
            {
                Quaternion targetYaw = Quaternion.LookRotation(toFlat.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetYaw, turnSpeedDeg * dt);
            }

            if (gunPivot != null)
            {
                Vector3 toAim = aimPoint - gunPivot.position;
                if (toAim.sqrMagnitude > 1e-4f)
                {
                    Vector3 localDir = transform.InverseTransformDirection(toAim.normalized);
                    float pitchDeg = -Mathf.Atan2(localDir.y, Mathf.Max(0.1f, localDir.z)) * Mathf.Rad2Deg;
                    pitchDeg = Mathf.Clamp(pitchDeg, -22f, 22f);
                    float recoilPitch = (recoilOffset / Mathf.Max(0.05f, barrelRecoilDistance)) * -bodyRecoilPitchDeg;
                    Quaternion targetLocal = Quaternion.Euler(pitchDeg + recoilPitch, 0f, 0f);
                    gunPivot.localRotation = Quaternion.Slerp(gunPivot.localRotation, targetLocal, 1f - Mathf.Exp(-14f * dt));
                }
            }
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            if (!impactSpringInit)
            {
                impactTiltSpring.Configure(3.5f, 0.48f, 0.9f);
                impactTiltSpring.Reset(Vector3.zero);
                impactSpringInit = true;
            }

            const float resistance = 0.35f;
            const float pushDecay = 8.0f;
            Vector3 flatDir = hit.ImpactDirection;
            flatDir.y = 0f;
            flatDir = flatDir.sqrMagnitude > 1e-4f ? flatDir.normalized : -transform.forward;

            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.45f, 1.65f);
            float pushDist = 1.0f * (1f - resistance) * impulse;
            float pushSpeed = Mathf.Clamp(pushDist * pushDecay, 0f, 10f);
            impactPushVelocity = flatDir * pushSpeed;

            Vector3 localForce = transform.InverseTransformDirection(flatDir);
            impactTiltSpring.AddVelocityImpulse(new Vector3(localForce.z, 0f, -localForce.x) * (18f * 14f * impulse));
            recoilOffset = Mathf.Max(recoilOffset, barrelRecoilDistance * 1.45f);
            muzzleFlashTimer = Mathf.Max(muzzleFlashTimer, 0.09f);
            SetGlowColors(Color.white);
            if (currentState == TestGunnerState.Firing)
            {
                burstTimer = Mathf.Max(burstTimer, 0.45f);
            }

            float recoilW = Mathf.Clamp01(0.78f * impulse);
            impactRecoilIntensity01 = Mathf.Max(impactRecoilIntensity01, recoilW);
            DevLog.Action("GunnerRobot", "ImpactRecoil", $"pushSpd={pushSpeed:F2} recoilW={recoilW:F2}");

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = pushSpeed,
                RecoilWeight01 = recoilW,
                Resistance01 = resistance,
                TargetVelocityAfterHit = impactPushVelocity
            };
        }

        private void UpdateRecoilAndMuzzleFlash(float dt)
        {
            if (impactPushVelocity.sqrMagnitude > 0.0004f)
            {
                Vector3 nextPos = transform.position + impactPushVelocity * dt;
                nextPos.y = transform.position.y;
                transform.position = nextPos;
                impactPushVelocity *= Mathf.Exp(-8.0f * dt);
                if (impactPushVelocity.sqrMagnitude < 0.0004f) impactPushVelocity = Vector3.zero;
            }

            if (recoilOffset > 0f)
            {
                recoilOffset = Mathf.MoveTowards(recoilOffset, 0f, dt * barrelRecoilDistance * 4.5f);
            }

            if (gunBarrelSlide != null)
            {
                gunBarrelSlide.localPosition = barrelRestLocalPos - Vector3.forward * recoilOffset;
            }

            Vector3 tiltDeg = Vector3.zero;
            if (impactSpringInit && !impactTiltSpring.IsSettled)
            {
                tiltDeg = Vector3.ClampMagnitude(impactTiltSpring.Step(dt, Vector3.zero), 24f);
            }
            impactRecoilIntensity01 = Mathf.Clamp01(Mathf.Max(tiltDeg.magnitude / 18f, impactPushVelocity.magnitude / 6.5f));

            if (upperBodyPivot != null)
            {
                float kickNorm = recoilOffset / Mathf.Max(0.05f, barrelRecoilDistance);
                upperBodyPivot.localRotation = Quaternion.Euler(-kickNorm * (bodyRecoilPitchDeg * 0.55f) + tiltDeg.x, 0f, tiltDeg.z);
            }

            if (muzzleFlashTimer > 0f)
            {
                muzzleFlashTimer -= dt;
                if (muzzleFlashVisual != null)
                {
                    float u = Mathf.Clamp01(muzzleFlashTimer / 0.065f);
                    muzzleFlashVisual.localScale = Vector3.one * (bulletCubeSize * (0.55f + 0.95f * u));
                    if (muzzleFlashTimer <= 0f)
                    {
                        muzzleFlashVisual.gameObject.SetActive(false);
                    }
                }
            }
        }

        private void UpdateTelegraphLaser(Vector3 aimPoint, float charge01)
        {
            if (telegraphLaser == null) return;
            Vector3 start = muzzlePoint != null ? muzzlePoint.position : (transform.position + Vector3.up * 1.85f);
            telegraphLaser.enabled = true;
            telegraphLaser.positionCount = 2;
            telegraphLaser.SetPosition(0, start);
            telegraphLaser.SetPosition(1, aimPoint);
            float w = Mathf.Lerp(0.03f, 0.085f, charge01);
            telegraphLaser.startWidth = w;
            telegraphLaser.endWidth = w * 0.6f;
        }

        private void HideTelegraphs()
        {
            if (telegraphLaser != null) telegraphLaser.enabled = false;
            if (muzzleFlashVisual != null) muzzleFlashVisual.gameObject.SetActive(false);
        }

        private void ResetCycle(TestGunnerState nextState)
        {
            currentState = nextState;
            burstRemaining = 0;
            chargeTimer = 0f;
            HideTelegraphs();
        }

        private void SetGlowColors(Color c)
        {
            if (glowMpb == null) glowMpb = new MaterialPropertyBlock();
            ApplyRendererColor(visorRenderer, c);
            ApplyRendererColor(barrelCoreRenderer, c);
        }

        private void ApplyRendererColor(MeshRenderer r, Color c)
        {
            if (r == null) return;
            r.GetPropertyBlock(glowMpb);
            glowMpb.SetColor("_BaseColor", c);
            glowMpb.SetColor("_Color", c);
            r.SetPropertyBlock(glowMpb);
        }

        private void PruneDeadBullets()
        {
            for (int i = activeBullets.Count - 1; i >= 0; i--)
            {
                TrackedBullet tb = activeBullets[i];
                if (tb == null || tb.Bullet == null || !tb.Bullet.IsActive)
                {
                    activeBullets.RemoveAt(i);
                }
            }
        }

        private void ResolvePlayerReferences()
        {
            playerLoco = FindAnyObjectByType<CharacterLocomotionController>();
            if (playerLoco != null)
            {
                playerTarget = playerLoco.transform;
                playerHitboxes = playerLoco.GetComponent<CharacterHitboxes>();
                return;
            }

            GameObject tagged = GameObject.FindWithTag("Player");
            if (tagged != null)
            {
                playerTarget = tagged.transform;
                playerHitboxes = tagged.GetComponent<CharacterHitboxes>();
            }
        }

        private Material ResolveFallbackMaterial()
        {
            if (fallbackBulletMaterial != null) return fallbackBulletMaterial;
            if (runtimeFallbackMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                runtimeFallbackMat = new Material(sh) { color = new Color(1.0f, 0.36f, 0.14f, 1f) };
            }
            return runtimeFallbackMat;
        }
    }
}
