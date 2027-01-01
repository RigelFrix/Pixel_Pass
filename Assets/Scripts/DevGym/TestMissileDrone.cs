using System;
using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.DevGym
{
    public enum TestDroneState
    {
        Standby = 0,
        Tracking = 1,
        Windup = 2,
        Bursting = 3,
    }

    /// <summary>
    /// Colossal hovering siege robot drone for Dev Gym dodge-mechanic prototyping.
    /// Gathers a massive anime cube-monolith cluster ("Yutapon cubes" / Titan boulder) between its
    /// front grapple claws with a clear pull-back anticipation telegraph and ground impact ring, then
    /// hurls the giant group of cubes at high speed directly onto the player model.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Test Missile Drone")]
    public sealed class TestMissileDrone : MonoBehaviour, ICameraCombatActor, IDodgeableThreat, ICounterableProjectileThreat, ICombatImpactReceiver
    {
        private sealed class TrackedMissile
        {
            public int AttackId;
            public TestCubeMissile Missile;
            public bool Dodged;
        }
        private static readonly Color CoreStandbyColor = new(0.18f, 0.76f, 1.0f, 1f);
        private static readonly Color CoreTrackingColor = new(1.0f, 0.68f, 0.12f, 1f);
        private static readonly Color CoreWindupColor = new(1.0f, 0.14f, 0.12f, 1f);

        [Header("Target & Activation")]
        [Tooltip("Optional explicit player transform. Auto-resolves CharacterLocomotionController or 'Player' tag at runtime.")]
        [SerializeField] private Transform playerTarget;
        [Tooltip("Enables or pauses throwing huge cube clusters (also toggleable in Play Mode via toggleFiringKey).")]
        [SerializeField] private bool firingEnabled = true;
        [Tooltip("Play Mode hotkey to toggle drone throwing on/off while testing dodges.")]
        [SerializeField] private Key toggleFiringKey = Key.F8;
        [Min(4f)]
        [Tooltip("Horizontal distance within which the colossal drone activates and hurls cubes at Niko.")]
        [SerializeField] private float engageRange = 32f;
        [Min(1.5f)]
        [Tooltip("Minimum horizontal distance to keep throwing (prevents zero-distance self-overlap).")]
        [SerializeField] private float minEngageRange = 3.2f;

        [Header("Titan Throw Cadence & Telegraph")]
        [Min(0.25f)]
        [Tooltip("Cooldown seconds between huge cube throws.")]
        [SerializeField] private float fireInterval = 1.90f;
        [Min(0.15f)]
        [Tooltip("Windup telegraph duration before launching the huge cube.")]
        [SerializeField] private float windupDuration = 0.62f;
        [Range(1, 5)]
        [Tooltip("Number of huge cubes launched per volley.")]
        [SerializeField] private int burstCount = 1;
        [Min(0.12f)]
        [Tooltip("Delay between throws when burstCount > 1.")]
        [SerializeField] private float burstSpacing = 0.28f;
        [Range(0f, 1f)]
        [Tooltip("0 = throws directly onto Niko's locked position; >0 leads moving player velocity.")]
        [SerializeField] private float aimLeadFactor = 0f;

        [Header("Huge Plain Cube Parameters")]
        [Tooltip("Prefab for the plain huge cube projectile. Auto-wired by TestMissileDroneSetupTool.")]
        [SerializeField] private TestCubeMissile missilePrefab;
        [SerializeField] private Material fallbackMissileMaterial;
        [Min(2f)]
        [Tooltip("Launch speed of the huge cube (m/s) — fast direct throw for dodge testing.")]
        [SerializeField] private float missileSpeed = 38f;
        [Min(0f)]
        [Tooltip("Optional downward gravity (0 = direct straight-line high-speed throw).")]
        [SerializeField] private float missileGravity = 0f;
        [Min(0f)]
        [Tooltip("Optional homing turn rate (deg/s). 0 = committed Titan throw so clean dodging sidesteps it.")]
        [SerializeField] private float missileHomingDegPerSec = 0f;
        [Min(0.3f)]
        [Tooltip("Overall scale multiplier of the giant cube monolith cluster in meters (~2.15m = taller than Niko!).")]
        [SerializeField] private float missileCubeSize = 2.15f;
        [Min(0.15f)]
        [Tooltip("Hurtbox overlap radius of the giant cube monolith against Niko.")]
        [SerializeField] private float missileHitRadius = 1.05f;
        [Min(0.4f)]
        [Tooltip("Near-miss detection radius around Niko's chest (ready for Perfect Dodge / Witch Time windows).")]
        [SerializeField] private float missileNearMissRadius = 2.65f;
        [Min(0.5f)]
        [SerializeField] private float missileMaxLifetime = 4.5f;
        [SerializeField] private LayerMask missileWorldLayers = ~0;

        [Header("Colossal Hover & Telegraph References")]
        [SerializeField] private Transform chassisPivot;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private Transform thrusterRing;
        [SerializeField] private Transform chargeClusterVisual;
        [SerializeField] private Transform impactRingMarker;
        [SerializeField] private MeshRenderer eyeCoreRenderer;
        [SerializeField] private LineRenderer telegraphLaser;
        [SerializeField] private float hoverAmplitude = 0.28f;
        [SerializeField] private float hoverFrequency = 1.55f;
        [SerializeField] private float turnSpeedDeg = 185f;
        [SerializeField] private float recoilDistance = 0.95f;
        [SerializeField] private float pullBackAnticipation = 0.65f;

        [Header("Live Dodge Telemetry (Read-Only)")]
        [SerializeField] private int missilesLaunched;
        [SerializeField] private int playerHits;
        [SerializeField] private int playerNearMisses;

        private readonly List<TrackedMissile> activeMissiles = new(8);
        private int nextAttackId = 5000;
        private CharacterLocomotionController playerLoco;
        private CharacterHitboxes playerHitboxes;
        private CameraImpulseFeedback cameraImpulse;
        private MaterialPropertyBlock eyeMpb;
        private Material runtimeFallbackMat;

        private TestDroneState currentState = TestDroneState.Standby;
        private Vector3 anchorPosition;
        private Vector3 lastPlayerPos;
        private Vector3 estimatedPlayerVel;
        private float hoverTime;
        private float cooldownTimer;
        private float windupTimer;
        private int burstRemaining;
        private float burstTimer;
        private float recoilOffset;
        private float currentAnticipationOffset;
        private Vector3 lockedAimPoint;
        private SecondOrderSpring3 knockbackOffsetSpring;
        private SecondOrderSpring3 knockbackTiltSpring;
        private bool knockbackSpringsInit;
        private float impactRecoilIntensity01;
        private Quaternion lastAppliedKnockTilt = Quaternion.identity;

        /// <summary>Optional predicate forwarded to every hurled cube cluster for dodge i-frame integration.</summary>
        public Func<TestCubeMissile, bool> CanMissileHitPlayerPredicate { get; set; }

        public event Action<TestCubeMissile> OnMissileLaunched;
        public event Action<TestCubeMissile, Vector3, string> OnMissileHitPlayer;
        public event Action<TestCubeMissile, Vector3, float> OnMissileNearMiss;

        public TestDroneState CurrentState => currentState;
        public bool FiringEnabled
        {
            get => firingEnabled;
            set
            {
                firingEnabled = value;
                if (!firingEnabled)
                {
                    ResetCombatCycle(TestDroneState.Standby);
                }
            }
        }

        public int MissilesLaunched => missilesLaunched;
        public int PlayerHits => playerHits;
        public int PlayerNearMisses => playerNearMisses;
        public float EngageRange => engageRange;
        public Vector3 CurrentImpactVelocity => knockbackSpringsInit ? knockbackOffsetSpring.Velocity : Vector3.zero;
        public float CurrentRecoilIntensity01 => impactRecoilIntensity01;

        public bool TryGetCameraCombatSnapshot(Vector3 playerPos, out CameraCombatActorSnapshot snapshot)
        {
            snapshot = default;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            Vector3 focusPt = chassisPivot != null ? chassisPivot.position : transform.position;
            CameraEnemyAwareness awareness = CameraEnemyAwareness.Unaware;
            bool imminentThreat = false;
            float urgency = 0f;
            Vector3 threatPos = focusPt;

            if (firingEnabled)
            {
                switch (currentState)
                {
                    case TestDroneState.Tracking:
                        awareness = CameraEnemyAwareness.Aware;
                        urgency = 0.22f;
                        break;
                    case TestDroneState.Windup:
                        awareness = CameraEnemyAwareness.Attacking;
                        float charge = Mathf.Clamp01(windupTimer / Mathf.Max(0.05f, windupDuration));
                        urgency = Mathf.Lerp(0.45f, 0.90f, charge);
                        imminentThreat = charge >= 0.45f;
                        threatPos = focusPt;
                        break;
                    case TestDroneState.Bursting:
                        awareness = CameraEnemyAwareness.Attacking;
                        urgency = 0.85f;
                        imminentThreat = true;
                        threatPos = focusPt;
                        break;
                }
            }

            snapshot = new CameraCombatActorSnapshot
            {
                ActorTransform = transform,
                FocusPoint = focusPt,
                Velocity = Vector3.zero,
                BodyRadius = 1.4f,
                BodyHeight = 3.2f,
                Awareness = awareness,
                HasImminentThreat = imminentThreat,
                ThreatUrgency01 = urgency,
                ThreatWorldPos = threatPos,
                IsBoss = false,
                ActorId = GetInstanceID(),
            };
            return true;
        }

        private void Awake()
        {
            anchorPosition = transform.position;
            eyeMpb = new MaterialPropertyBlock();
            cooldownTimer = Mathf.Min(0.65f, fireInterval * 0.45f);
            EnsureKnockbackSprings();
            EnsureTelegraphVisualsHidden();
        }

        private void Start()
        {
            ResolveSceneReferences();
            if (playerTarget != null)
            {
                lastPlayerPos = playerTarget.position;
            }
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

        public bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat)
        {
            threat = default;
            PruneDeadMissiles();
            if (activeMissiles.Count == 0) return false;

            const float leadSec = 0.34f;
            float corridorRadius = Mathf.Max(2.25f, missileNearMissRadius);
            Vector3 chestPos = playerPos + Vector3.up * 1.05f;
            float bestLead = float.PositiveInfinity;
            TrackedMissile best = null;

            for (int i = 0; i < activeMissiles.Count; i++)
            {
                TrackedMissile tm = activeMissiles[i];
                if (tm == null || tm.Dodged || tm.Missile == null || !tm.Missile.IsActive) continue;

                Vector3 vel = tm.Missile.Velocity;
                float spd = vel.magnitude;
                if (spd < 1f) continue;

                Vector3 dir = vel / spd;
                Vector3 toPlayer = chestPos - tm.Missile.transform.position;
                float along = Vector3.Dot(toPlayer, dir);
                float tImpact = along / spd;
                if (tImpact < -0.05f || tImpact > leadSec) continue;

                Vector3 closestOnRay = tm.Missile.transform.position + dir * Mathf.Max(0f, along);
                float lateralDist = Vector3.Distance(closestOnRay, chestPos);
                if (lateralDist > corridorRadius) continue;

                if (tImpact < bestLead)
                {
                    bestLead = tImpact;
                    best = tm;
                }
            }

            if (best == null) return false;

            threat = new DodgeThreatInfo
            {
                AttackId = best.AttackId,
                ThreatWorldPos = best.Missile.transform.position,
                PreferMirrorDodge = (best.AttackId & 1) == 0,
                WindowProgress01 = 1f - Mathf.Clamp01(Mathf.Max(0f, bestLead) / leadSec),
            };
            return true;
        }

        public void NotifyAttackDodged(int attackId)
        {
            for (int i = 0; i < activeMissiles.Count; i++)
            {
                TrackedMissile tm = activeMissiles[i];
                if (tm != null && tm.AttackId == attackId)
                {
                    tm.Dodged = true;
                    return;
                }
            }
        }

        public bool TryQueryCounterableProjectile(Vector3 playerPos, float maxRange, out CounterProjectileInfo info)
        {
            info = default;
            PruneDeadMissiles();
            if (activeMissiles.Count == 0) return false;

            const float counterLeadSec = 0.34f;
            float corridorRadius = Mathf.Max(3.25f, missileNearMissRadius + missileCubeSize * 0.5f);
            Vector3 chestPos = playerPos + Vector3.up * 1.05f;
            float bestLead = float.PositiveInfinity;
            TrackedMissile best = null;

            for (int i = 0; i < activeMissiles.Count; i++)
            {
                TrackedMissile tm = activeMissiles[i];
                if (tm == null || tm.Dodged || tm.Missile == null || !tm.Missile.CanBeCounterCaught) continue;

                Vector3 vel = tm.Missile.Velocity;
                float spd = vel.magnitude;
                if (spd < 1f) continue;

                Vector3 dir = vel / spd;
                Vector3 toPlayer = chestPos - tm.Missile.transform.position;
                float along = Vector3.Dot(toPlayer, dir);
                float tImpact = along / spd;
                if (tImpact < -0.05f || tImpact > counterLeadSec) continue;

                Vector3 closestOnRay = tm.Missile.transform.position + dir * Mathf.Max(0f, along);
                float lateralDist = Vector3.Distance(closestOnRay, chestPos);
                if (lateralDist > corridorRadius) continue;

                if (tImpact < bestLead)
                {
                    bestLead = tImpact;
                    best = tm;
                }
            }

            if (best == null) return false;

            Vector3 aimPoint = chassisPivot != null
                ? chassisPivot.position
                : transform.position + Vector3.up * 1.6f;

            info = new CounterProjectileInfo
            {
                AttackId = best.AttackId,
                Projectile = best.Missile,
                ShooterTransform = transform,
                ShooterAimPoint = aimPoint,
                ProjectileWorldPos = best.Missile.transform.position,
                ProjectileSurfaceRadius = best.Missile.SurfaceRadius,
                ReturnSpeed = Mathf.Max(46f, best.Missile.Speed * 1.45f),
                WindowProgress01 = 1f - Mathf.Clamp01(Mathf.Max(0f, bestLead) / counterLeadSec),
            };
            return true;
        }

        public void NotifyProjectileCounterCaught(int attackId)
        {
            NotifyAttackDodged(attackId);
            DevLog.Action("TestDrone", "MissileCounterCaught", $"attackId={attackId}");
        }

        public void NotifyCounterProjectileHit(int attackId, Vector3 hitPoint)
        {
            cooldownTimer = Mathf.Max(cooldownTimer, 0.85f);
            DevLog.Action("TestDrone", "CounterHit", $"attackId={attackId} pos=({hitPoint.x:F2},{hitPoint.y:F2},{hitPoint.z:F2})");
        }

        private void PruneDeadMissiles()
        {
            for (int i = activeMissiles.Count - 1; i >= 0; i--)
            {
                TrackedMissile tm = activeMissiles[i];
                if (tm == null || tm.Missile == null || !tm.Missile.IsActive)
                {
                    activeMissiles.RemoveAt(i);
                }
            }
        }

        private void OnDestroy()
        {
            if (runtimeFallbackMat != null)
            {
                Destroy(runtimeFallbackMat);
                runtimeFallbackMat = null;
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && toggleFiringKey != Key.None && Keyboard.current[toggleFiringKey].wasPressedThisFrame)
            {
                FiringEnabled = !FiringEnabled;
                DevLog.Action("TestDrone", "ToggleFiring", $"enabled={FiringEnabled}");
            }

            if (playerTarget == null)
            {
                ResolveSceneReferences();
            }

            Step(Time.deltaTime);
        }

        /// <summary>
        /// Explicitly injects dependencies (useful for EditMode tests or custom spawners).
        /// </summary>
        public void ConfigureTarget(Transform target, CharacterHitboxes hitboxes = null, CameraImpulseFeedback impulse = null)
        {
            playerTarget = target;
            playerHitboxes = hitboxes != null ? hitboxes : (target != null ? target.GetComponentInChildren<CharacterHitboxes>() : null);
            playerLoco = target != null ? target.GetComponentInChildren<CharacterLocomotionController>() : null;
            cameraImpulse = impulse;
            if (target != null)
            {
                lastPlayerPos = target.position;
            }
        }

        /// <summary>
        /// Deterministic simulation step (callable directly from EditMode unit tests).
        /// </summary>
        public void Step(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            PruneDeadMissiles();
            hoverTime += dt;
            recoilOffset = Mathf.MoveTowards(recoilOffset, 0f, recoilDistance * 3.4f * dt);

            if (playerTarget != null)
            {
                Vector3 rawVel = (playerTarget.position - lastPlayerPos) / dt;
                estimatedPlayerVel = Vector3.Lerp(estimatedPlayerVel, rawVel, 1f - Mathf.Exp(-12f * dt));
                lastPlayerPos = playerTarget.position;
            }

            if (!firingEnabled || playerTarget == null)
            {
                currentAnticipationOffset = Mathf.MoveTowards(currentAnticipationOffset, 0f, 3f * dt);
                UpdateHoverVisuals(dt);
                ResetCombatCycle(TestDroneState.Standby);
                UpdateTelegraphVisuals(CoreStandbyColor, showTelegraph: false, Vector3.zero, 0f, dt);
                return;
            }

            Vector3 aimPoint = ResolveTargetAimPoint();
            Vector3 flatToPlayer = new(aimPoint.x - transform.position.x, 0f, aimPoint.z - transform.position.z);
            float horizDist = flatToPlayer.magnitude;

            if (horizDist > engageRange || horizDist < minEngageRange)
            {
                currentAnticipationOffset = Mathf.MoveTowards(currentAnticipationOffset, 0f, 3f * dt);
                UpdateHoverVisuals(dt);
                ResetCombatCycle(TestDroneState.Standby);
                UpdateTelegraphVisuals(CoreStandbyColor, showTelegraph: false, aimPoint, 0f, dt);
                return;
            }

            AimChassisAt(aimPoint, dt);

            switch (currentState)
            {
                case TestDroneState.Standby:
                    currentState = TestDroneState.Tracking;
                    cooldownTimer = Mathf.Min(cooldownTimer, 0.55f);
                    currentAnticipationOffset = 0f;
                    UpdateHoverVisuals(dt);
                    UpdateTelegraphVisuals(CoreTrackingColor, showTelegraph: false, aimPoint, 0f, dt);
                    break;

                case TestDroneState.Tracking:
                    cooldownTimer -= dt;
                    currentAnticipationOffset = Mathf.MoveTowards(currentAnticipationOffset, 0f, 3.5f * dt);
                    UpdateHoverVisuals(dt);
                    UpdateTelegraphVisuals(CoreTrackingColor, showTelegraph: false, aimPoint, 0f, dt);
                    if (cooldownTimer <= 0f)
                    {
                        currentState = TestDroneState.Windup;
                        windupTimer = 0f;
                        lockedAimPoint = aimPoint;
                    }
                    break;

                case TestDroneState.Windup:
                    windupTimer += dt;
                    float charge = Mathf.Clamp01(windupTimer / Mathf.Max(0.05f, windupDuration));
                    // Track live up to 80% of windup, then lock the final 20% (~0.16s) so player sees exact incoming lane!
                    if (charge < 0.80f)
                    {
                        lockedAimPoint = aimPoint;
                    }

                    // Pull colossal drone & gathered cube monolith slightly back before hurling forward!
                    currentAnticipationOffset = Mathf.SmoothStep(0f, pullBackAnticipation, charge);
                    UpdateHoverVisuals(dt);

                    Color chargeColor = Color.Lerp(CoreTrackingColor, CoreWindupColor, charge);
                    UpdateTelegraphVisuals(chargeColor, showTelegraph: true, lockedAimPoint, charge, dt);

                    if (windupTimer >= windupDuration)
                    {
                        currentAnticipationOffset = 0f;
                        LaunchCubeMissile(lockedAimPoint);
                        burstRemaining = Mathf.Max(0, burstCount - 1);
                        if (burstRemaining > 0)
                        {
                            currentState = TestDroneState.Bursting;
                            burstTimer = burstSpacing;
                        }
                        else
                        {
                            currentState = TestDroneState.Tracking;
                            cooldownTimer = fireInterval;
                        }
                    }
                    break;

                case TestDroneState.Bursting:
                    burstTimer -= dt;
                    currentAnticipationOffset = Mathf.MoveTowards(currentAnticipationOffset, 0f, 4f * dt);
                    UpdateHoverVisuals(dt);
                    UpdateTelegraphVisuals(CoreWindupColor, showTelegraph: true, aimPoint, 1f, dt);
                    if (burstTimer <= 0f)
                    {
                        LaunchCubeMissile(aimPoint);
                        burstRemaining--;
                        if (burstRemaining > 0)
                        {
                            burstTimer = burstSpacing;
                        }
                        else
                        {
                            currentState = TestDroneState.Tracking;
                            cooldownTimer = fireInterval;
                        }
                    }
                    break;
            }
        }

        /// <summary>
        /// Immediately hurls one colossal cube-monolith cluster ballistically onto <paramref name="aimTargetWorld"/>.
        /// </summary>
        public TestCubeMissile LaunchCubeMissile(Vector3 aimTargetWorld)
        {
            Vector3 origin = ResolveMuzzleOrigin();
            Vector3 launchVel = TestCubeMissile.ComputeBallisticLaunchVelocity(
                origin,
                aimTargetWorld,
                missileSpeed,
                missileGravity);
            Vector3 direction = launchVel.sqrMagnitude > 1e-6f ? launchVel.normalized : transform.forward;

            TestCubeMissile missile = SpawnMissileInstance(origin, direction);
            int attackId = ++nextAttackId;
            TrackedMissile tracked = new() { AttackId = attackId, Missile = missile, Dodged = false };
            activeMissiles.Add(tracked);

            missile.CanHitPlayerPredicate = m =>
            {
                if (tracked.Dodged) return false;
                if (playerLoco != null && playerLoco.State != null && playerLoco.State.IsEvadeInvulnerable)
                {
                    return false;
                }
                return CanMissileHitPlayerPredicate == null || CanMissileHitPlayerPredicate(m);
            };
            missile.OnHitPlayer += HandleMissileHitPlayer;
            missile.OnNearMiss += HandleMissileNearMiss;

            missile.LaunchWithVelocity(
                owner: transform,
                targetPlayer: playerTarget,
                targetHitboxes: playerHitboxes,
                impulse: cameraImpulse,
                launchOrigin: origin,
                initialVelocity: launchVel,
                launchGravity: missileGravity,
                launchHomingDegPerSec: missileHomingDegPerSec,
                launchHitRadius: missileHitRadius,
                launchNearMissRadius: missileNearMissRadius,
                launchMaxLifetime: missileMaxLifetime,
                launchWorldLayers: missileWorldLayers,
                visualScale: missileCubeSize);

            missilesLaunched++;
            recoilOffset = recoilDistance;

            if (chargeClusterVisual != null)
            {
                chargeClusterVisual.gameObject.SetActive(false);
            }

            DevLog.Action("TestDrone", "Launch", $"n={missilesLaunched} scale={missileCubeSize:F2}m speed={launchVel.magnitude:F1} target=({aimTargetWorld.x:F2},{aimTargetWorld.y:F2},{aimTargetWorld.z:F2})");
            OnMissileLaunched?.Invoke(missile);
            return missile;
        }

        private TestCubeMissile SpawnMissileInstance(Vector3 origin, Vector3 direction)
        {
            if (missilePrefab != null)
            {
                return Instantiate(missilePrefab, origin, Quaternion.LookRotation(direction, Vector3.up));
            }

            // Procedural fallback huge cube-cluster if no prefab is assigned (e.g. EditMode unit tests)
            GameObject root = new("TestCubeMissile");
            root.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction, Vector3.up));

            GameObject visualPivot = new("VisualCube");
            visualPivot.transform.SetParent(root.transform, false);

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = "CoreMonolith";
            core.transform.SetParent(visualPivot.transform, false);
            core.transform.localScale = Vector3.one;
            Collider cubeCol = core.GetComponent<Collider>();
            if (cubeCol != null)
            {
                if (Application.isPlaying) Destroy(cubeCol);
                else DestroyImmediate(cubeCol);
            }

            MeshRenderer mr = core.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = GetOrCreateFallbackMissileMaterial();
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = false;
            }

            return root.AddComponent<TestCubeMissile>();
        }

        private void HandleMissileHitPlayer(TestCubeMissile missile, Vector3 hitPoint, string hitSegment)
        {
            playerHits++;
            OnMissileHitPlayer?.Invoke(missile, hitPoint, hitSegment);
        }

        private void HandleMissileNearMiss(TestCubeMissile missile, Vector3 closestPoint, float minDistance)
        {
            playerNearMisses++;
            OnMissileNearMiss?.Invoke(missile, closestPoint, minDistance);
        }

        private void ResolveSceneReferences()
        {
            if (playerTarget == null)
            {
                playerLoco = FindAnyObjectByType<CharacterLocomotionController>();
                if (playerLoco != null)
                {
                    playerTarget = playerLoco.transform;
                }
                else
                {
                    GameObject tagged = GameObject.FindWithTag("Player");
                    if (tagged != null)
                    {
                        playerTarget = tagged.transform;
                    }
                }
            }

            if (playerTarget != null && playerHitboxes == null)
            {
                playerHitboxes = playerTarget.GetComponentInChildren<CharacterHitboxes>();
            }

            if (cameraImpulse == null)
            {
                cameraImpulse = FindAnyObjectByType<CameraImpulseFeedback>();
            }
        }

        private Vector3 ResolveTargetAimPoint()
        {
            Vector3 chest;
            if (playerHitboxes != null && playerHitboxes.TryGetSegmentCenter("chest", out Vector3 segCenter))
            {
                chest = segCenter;
            }
            else
            {
                chest = playerTarget.position + new Vector3(0f, 1.08f, 0f);
            }

            if (aimLeadFactor > 0.001f && missileSpeed > 0.5f)
            {
                float travelT = Vector3.Distance(ResolveMuzzleOrigin(), chest) / missileSpeed;
                Vector3 flatVel = new(estimatedPlayerVel.x, 0f, estimatedPlayerVel.z);
                chest += flatVel * (travelT * aimLeadFactor);
            }

            return chest;
        }

        private Vector3 ResolveMuzzleOrigin()
        {
            if (muzzlePoint != null)
            {
                return muzzlePoint.position;
            }

            Transform pivot = chassisPivot != null ? chassisPivot : transform;
            return pivot.position + pivot.forward * 2.2f;
        }

        private void AimChassisAt(Vector3 aimPoint, float dt)
        {
            Transform pivot = chassisPivot != null ? chassisPivot : transform;
            Vector3 toAim = aimPoint - pivot.position;
            if (toAim.sqrMagnitude <= 1e-5f)
            {
                return;
            }

            Quaternion targetRot = Quaternion.LookRotation(toAim.normalized, Vector3.up);
            pivot.rotation = Quaternion.RotateTowards(pivot.rotation, targetRot, turnSpeedDeg * dt);
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            EnsureKnockbackSprings();
            if (anchorPosition.sqrMagnitude <= 1e-6f && transform.position.sqrMagnitude > 1e-6f)
            {
                anchorPosition = transform.position;
            }

            const float resistance = 0.22f;
            Vector3 pushDir = hit.ImpactDirection.sqrMagnitude > 1e-4f ? hit.ImpactDirection.normalized : -transform.forward;
            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.45f, 1.65f);
            float scaleFactor = (1f - resistance) * impulse;

            Vector3 knockVel = pushDir * (9.2f * scaleFactor);
            knockbackOffsetSpring.AddVelocityImpulse(knockVel);

            Transform pivot = chassisPivot != null ? chassisPivot : transform;
            Vector3 localForce = pivot.InverseTransformDirection(pushDir);
            knockbackTiltSpring.AddVelocityImpulse(new Vector3(localForce.z, 0f, -localForce.x) * (24f * 13f * scaleFactor));

            recoilOffset = Mathf.Max(recoilOffset, recoilDistance * 1.35f);
            cooldownTimer = Mathf.Max(cooldownTimer, 0.55f);
            float recoilW = Mathf.Clamp01(0.84f * scaleFactor + 0.16f);
            impactRecoilIntensity01 = Mathf.Max(impactRecoilIntensity01, recoilW);

            DevLog.Action("TestDrone", "ImpactRecoil", $"pushSpd={knockVel.magnitude:F2} recoilW={recoilW:F2}");

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = knockVel.magnitude,
                RecoilWeight01 = recoilW,
                Resistance01 = resistance,
                TargetVelocityAfterHit = knockbackOffsetSpring.Velocity
            };
        }

        private void EnsureKnockbackSprings()
        {
            if (knockbackSpringsInit) return;
            knockbackOffsetSpring.Configure(1.45f, 0.62f, 0.4f);
            knockbackTiltSpring.Configure(2.9f, 0.42f, 0.9f);
            knockbackOffsetSpring.Reset(Vector3.zero);
            knockbackTiltSpring.Reset(Vector3.zero);
            knockbackSpringsInit = true;
        }

        private void UpdateHoverVisuals(float dt)
        {
            EnsureKnockbackSprings();
            if (anchorPosition.sqrMagnitude <= 1e-6f && transform.position.sqrMagnitude > 1e-6f)
            {
                anchorPosition = transform.position;
            }

            Vector3 knockOffset = Vector3.zero;
            Vector3 knockTilt = Vector3.zero;
            if (!knockbackOffsetSpring.IsSettled)
            {
                knockOffset = Vector3.ClampMagnitude(knockbackOffsetSpring.Step(dt, Vector3.zero), 2.8f);
            }
            if (!knockbackTiltSpring.IsSettled)
            {
                knockTilt = Vector3.ClampMagnitude(knockbackTiltSpring.Step(dt, Vector3.zero), 28f);
            }
            impactRecoilIntensity01 = Mathf.Clamp01(Mathf.Max(knockTilt.magnitude / 22f, knockOffset.magnitude / 1.6f));

            float bobY = Mathf.Sin(hoverTime * hoverFrequency) * hoverAmplitude;
            Transform pivot = chassisPivot != null ? chassisPivot : transform;
            float backShift = recoilOffset + currentAnticipationOffset;
            Vector3 shiftWorld = -pivot.forward * backShift + knockOffset;

            if (chassisPivot != null && chassisPivot != transform)
            {
                chassisPivot.localPosition = new Vector3(0f, bobY, 0f) + transform.InverseTransformVector(shiftWorld);
                // Strip previous frame's additive tilt before applying fresh spring tilt so Standby never accumulates drift
                chassisPivot.localRotation = chassisPivot.localRotation * Quaternion.Inverse(lastAppliedKnockTilt);
                Quaternion nextTilt = knockTilt.sqrMagnitude > 1e-4f
                    ? Quaternion.Euler(knockTilt.x, 0f, knockTilt.z)
                    : Quaternion.identity;
                chassisPivot.localRotation = chassisPivot.localRotation * nextTilt;
                lastAppliedKnockTilt = nextTilt;
            }
            else
            {
                transform.position = anchorPosition + new Vector3(0f, bobY, 0f) + shiftWorld;
            }

            if (thrusterRing != null)
            {
                float spinRate = currentState == TestDroneState.Windup ? 340f : 90f;
                thrusterRing.Rotate(0f, spinRate * dt, 0f, Space.Self);
            }
        }

        private void UpdateTelegraphVisuals(Color coreColor, bool showTelegraph, Vector3 aimPoint, float charge01, float dt)
        {
            if (eyeCoreRenderer != null && eyeMpb != null)
            {
                eyeCoreRenderer.GetPropertyBlock(eyeMpb);
                eyeMpb.SetColor("_BaseColor", coreColor);
                eyeMpb.SetColor("_EmissionColor", coreColor * (1.4f + charge01 * 2.6f));
                eyeCoreRenderer.SetPropertyBlock(eyeMpb);
            }

            // Simple plain cube preview held in front of claws during windup (no spin/jitter animation)
            if (chargeClusterVisual != null)
            {
                bool showCluster = showTelegraph && currentState == TestDroneState.Windup;
                if (chargeClusterVisual.gameObject.activeSelf != showCluster)
                {
                    chargeClusterVisual.gameObject.SetActive(showCluster);
                }

                if (showCluster)
                {
                    chargeClusterVisual.position = ResolveMuzzleOrigin();
                    chargeClusterVisual.rotation = chassisPivot != null ? chassisPivot.rotation : transform.rotation;
                    chargeClusterVisual.localScale = Vector3.one * missileCubeSize;
                }
            }

            // Ground impact danger zone ring at Niko's locked spot during windup!
            if (impactRingMarker != null)
            {
                if (impactRingMarker.gameObject.activeSelf != showTelegraph)
                {
                    impactRingMarker.gameObject.SetActive(showTelegraph);
                }

                if (showTelegraph)
                {
                    float groundY = 0.03f;
                    if (Physics.Raycast(aimPoint + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 12f, missileWorldLayers, QueryTriggerInteraction.Ignore))
                    {
                        groundY = hit.point.y + 0.03f;
                    }
                    impactRingMarker.position = new Vector3(aimPoint.x, groundY, aimPoint.z);
                    impactRingMarker.rotation = Quaternion.identity;
                    float ringDiam = (missileHitRadius * 2.15f) * Mathf.Lerp(1.35f, 1.0f, charge01);
                    impactRingMarker.localScale = new Vector3(ringDiam, 0.025f, ringDiam);
                }
            }

            if (telegraphLaser != null)
            {
                telegraphLaser.enabled = showTelegraph;
                if (showTelegraph)
                {
                    Vector3 origin = ResolveMuzzleOrigin();
                    telegraphLaser.positionCount = 2;
                    telegraphLaser.SetPosition(0, origin);
                    telegraphLaser.SetPosition(1, aimPoint);

                    float pulse = 0.06f + 0.09f * charge01;
                    telegraphLaser.startWidth = pulse;
                    telegraphLaser.endWidth = pulse * 0.75f;
                    Color beamCol = Color.Lerp(new Color(1f, 0.68f, 0.14f, 0.78f), new Color(1f, 0.12f, 0.10f, 0.96f), charge01);
                    telegraphLaser.startColor = beamCol;
                    telegraphLaser.endColor = beamCol;
                }
            }
        }

        private void ResetCombatCycle(TestDroneState targetState)
        {
            currentState = targetState;
            windupTimer = 0f;
            burstRemaining = 0;
            burstTimer = 0f;
        }

        private void EnsureTelegraphVisualsHidden()
        {
            if (telegraphLaser != null)
            {
                telegraphLaser.useWorldSpace = true;
                telegraphLaser.positionCount = 2;
                telegraphLaser.enabled = false;
            }
            if (chargeClusterVisual != null)
            {
                chargeClusterVisual.gameObject.SetActive(false);
            }
            if (impactRingMarker != null)
            {
                impactRingMarker.gameObject.SetActive(false);
            }
        }

        private Material GetOrCreateFallbackMissileMaterial()
        {
            if (fallbackMissileMaterial != null)
            {
                return fallbackMissileMaterial;
            }

            if (runtimeFallbackMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
                runtimeFallbackMat = new Material(sh) { name = "Runtime_TestCubeMissile_Mat" };
                runtimeFallbackMat.SetColor("_BaseColor", new Color(0.32f, 0.34f, 0.40f, 1f));
                runtimeFallbackMat.EnableKeyword("_EMISSION");
                runtimeFallbackMat.SetColor("_EmissionColor", new Color(1.0f, 0.22f, 0.14f, 1f) * 1.15f);
            }

            return runtimeFallbackMat;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.45f, 0.12f, 0.35f);
            Gizmos.DrawWireSphere(new Vector3(transform.position.x, 0.05f, transform.position.z), engageRange);
        }
    }
}
