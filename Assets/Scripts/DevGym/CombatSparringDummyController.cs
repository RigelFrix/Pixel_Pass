using EtherealStar.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.DevGym
{
    public enum SparringWeaponLoadout
    {
        RunedCleaver = 0,
        Longsword = 1,
        Xiphos = 2,
        DualWield = 3,
        Unarmed = 4
    }

    /// <summary>
    /// Humanoid sparring dummy controller for Dev Gym 1v1 combat experiments (Mixamo X Bot or any Humanoid rig).
    /// Supports weapon equipping/swapping via <see cref="HumanoidWeaponMount"/>, Lock-On targeting,
    /// confirmed-hit impact reception (<see cref="ICombatImpactReceiver"/>) with upper-body recoil + grounded
    /// knockback slide, and proximity player-facing so it squares up naturally against Niko.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Combat Sparring Dummy Controller")]
    public sealed class CombatSparringDummyController : MonoBehaviour, ICombatImpactReceiver
    {
        [Header("References")]
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private Animator dummyAnimator;
        [SerializeField] private Transform visualRoot;

        [Header("Weapon Loadouts")]
        [SerializeField] private GameObject runedCleaverPrefab;
        [SerializeField] private GameObject longswordPrefab;
        [SerializeField] private GameObject xiphosPrefab;
        [SerializeField] private SparringWeaponLoadout activeLoadout = SparringWeaponLoadout.RunedCleaver;
        [Tooltip("Press this key near the sparring dummy in Play Mode to cycle Runed Cleaver -> Longsword -> Xiphos -> Dual Wield -> Unarmed.")]
        [SerializeField] private Key cycleWeaponKey = Key.N;

        [Header("Sparring Awareness")]
        [SerializeField] private bool facePlayerWhenNearby = true;
        [SerializeField] private float facePlayerRange = 13.5f;
        [SerializeField] private float faceTurnSpeedDeg = 210f;

        [Header("Impact Recoil & Knockback")]
        [Range(0f, 0.90f)]
        [SerializeField] private float resistance = 0.14f;

        [Range(5f, 45f)]
        [SerializeField] private float maxUpperRecoilDeg = 28f;

        [Min(0f)]
        [SerializeField] private float knockbackDistanceBase = 2.6f;

        [Range(2f, 14f)]
        [SerializeField] private float knockbackDecay = 5.4f;

        [Min(0f)]
        [SerializeField] private float maxTetherFromSpawn = 11.0f;

        [SerializeField] private bool returnToSpawnWhenIdle = false;
        [SerializeField] private float returnHomeDelaySec = 4.0f;

        private SecondOrderSpring3 recoilSpring;
        private Transform playerTarget;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private Vector3 pushVelocity;
        private float recoilIntensity01;
        private float sinceLastHitSec = 99f;
        private bool initialized;

        public HumanoidWeaponMount WeaponMount => weaponMount;
        public Animator DummyAnimator => dummyAnimator;
        public SparringWeaponLoadout ActiveLoadout => activeLoadout;
        public Vector3 CurrentImpactVelocity => pushVelocity;
        public float CurrentRecoilIntensity01 => recoilIntensity01;

        public void ConfigureSetup(
            HumanoidWeaponMount mount,
            Animator animator,
            Transform modelRoot,
            GameObject runedCleaver,
            GameObject longsword,
            GameObject xiphos,
            SparringWeaponLoadout initialLoadout = SparringWeaponLoadout.RunedCleaver)
        {
            weaponMount = mount;
            dummyAnimator = animator;
            visualRoot = modelRoot;
            runedCleaverPrefab = runedCleaver;
            longswordPrefab = longsword;
            xiphosPrefab = xiphos;
            activeLoadout = initialLoadout;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Start()
        {
            EnsureInitialized();
            ApplyLoadout(activeLoadout);
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (dummyAnimator == null) dummyAnimator = GetComponentInChildren<Animator>(true);
            if (visualRoot == null && dummyAnimator != null) visualRoot = dummyAnimator.transform;

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            recoilSpring.Configure(4.2f, 0.42f, 0.85f);
            recoilSpring.Reset(Vector3.zero);
            initialized = true;
        }

        private void Update()
        {
            HandleDevWeaponCycleInput();
            StepSparringDummy(Time.deltaTime);
        }

        public void ApplyLoadout(SparringWeaponLoadout loadout)
        {
            EnsureInitialized();
            activeLoadout = loadout;
            if (weaponMount == null) return;

            weaponMount.UnequipAll();
            switch (loadout)
            {
                case SparringWeaponLoadout.RunedCleaver:
                    if (runedCleaverPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, runedCleaverPrefab);
                    break;
                case SparringWeaponLoadout.Longsword:
                    if (longswordPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, longswordPrefab);
                    break;
                case SparringWeaponLoadout.Xiphos:
                    if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, xiphosPrefab);
                    break;
                case SparringWeaponLoadout.DualWield:
                    if (runedCleaverPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, runedCleaverPrefab);
                    else if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, xiphosPrefab);
                    if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.LeftHand, xiphosPrefab);
                    else if (longswordPrefab != null) weaponMount.Equip(WeaponHandSlot.LeftHand, longswordPrefab);
                    break;
                case SparringWeaponLoadout.Unarmed:
                    break;
            }
        }

        public void CycleWeaponLoadout()
        {
            int next = ((int)activeLoadout + 1) % 5;
            ApplyLoadout((SparringWeaponLoadout)next);
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            EnsureInitialized();
            sinceLastHitSec = 0f;

            Vector3 dir = hit.ImpactDirection.sqrMagnitude > 1e-4f ? hit.ImpactDirection : -transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = -transform.forward;
            dir.Normalize();

            float impulse = Mathf.Clamp(hit.ImpulseStrength > 0.01f ? hit.ImpulseStrength : 1f, 0.45f, 1.65f);
            float scale = (1f - Mathf.Clamp01(resistance)) * impulse;

            float pushSpeed = Mathf.Clamp(knockbackDistanceBase * knockbackDecay * scale, 0f, 18f);
            pushVelocity = dir * pushSpeed;

            // Express recoil tilt in dummy-local coordinates so upper body whips back away from the strike
            Vector3 localDir = transform.InverseTransformDirection(dir);
            Vector3 kickEuler = new Vector3(localDir.z, 0f, -localDir.x) * (maxUpperRecoilDeg * 16f * scale);
            recoilSpring.AddVelocityImpulse(kickEuler);

            float recoilW = Mathf.Clamp01(0.68f * scale + 0.28f);
            recoilIntensity01 = Mathf.Max(recoilIntensity01, recoilW);

            return new CombatImpactReactionReport
            {
                Accepted = true,
                AppliedPushbackSpeed = pushSpeed,
                RecoilWeight01 = recoilW,
                Resistance01 = Mathf.Clamp01(resistance),
                TargetVelocityAfterHit = pushVelocity
            };
        }

        /// <summary>Deterministic simulation step (used by Update and EditMode tests).</summary>
        public void StepSparringDummy(float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();
            sinceLastHitSec += dt;

            // 1. Grounded knockback slide with exponential damping & arena tether
            if (pushVelocity.sqrMagnitude > 1e-4f)
            {
                Vector3 nextPos = transform.position + pushVelocity * dt;
                Vector3 fromSpawn = nextPos - spawnPosition;
                fromSpawn.y = 0f;
                if (maxTetherFromSpawn > 0.5f && fromSpawn.magnitude > maxTetherFromSpawn)
                {
                    fromSpawn = fromSpawn.normalized * maxTetherFromSpawn;
                    nextPos = new Vector3(spawnPosition.x + fromSpawn.x, transform.position.y, spawnPosition.z + fromSpawn.z);
                    pushVelocity *= 0.25f;
                }
                transform.position = nextPos;
                pushVelocity *= Mathf.Exp(-knockbackDecay * dt);
                if (pushVelocity.sqrMagnitude < 0.002f) pushVelocity = Vector3.zero;
            }

            // 2. Second-order spring recoil visual lean
            if (!recoilSpring.IsSettled)
            {
                Vector3 tiltDeg = recoilSpring.Step(dt, Vector3.zero);
                float mag = tiltDeg.magnitude;
                if (mag > maxUpperRecoilDeg) tiltDeg *= maxUpperRecoilDeg / mag;
                if (visualRoot != null)
                {
                    visualRoot.localRotation = Quaternion.Euler(tiltDeg.x, 0f, tiltDeg.z);
                }
                float tiltNorm = maxUpperRecoilDeg > 1f ? Mathf.Clamp01(tiltDeg.magnitude / maxUpperRecoilDeg) : 0f;
                float slideNorm = Mathf.Clamp01(pushVelocity.magnitude / 9f);
                recoilIntensity01 = Mathf.Max(tiltNorm, slideNorm);
            }
            else
            {
                if (visualRoot != null && visualRoot.localRotation != Quaternion.identity)
                {
                    visualRoot.localRotation = Quaternion.identity;
                }
                recoilIntensity01 = Mathf.Clamp01(pushVelocity.magnitude / 9f);
            }

            // 3. Turn calmly toward player when nearby and not actively reeling
            if (facePlayerWhenNearby && pushVelocity.sqrMagnitude < 0.15f && recoilIntensity01 < 0.15f)
            {
                ResolvePlayerIfNeeded();
                if (playerTarget != null)
                {
                    Vector3 toPlayer = playerTarget.position - transform.position;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude > 0.25f && toPlayer.sqrMagnitude <= facePlayerRange * facePlayerRange)
                    {
                        Quaternion desired = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, faceTurnSpeedDeg * dt);
                    }
                    else if (returnToSpawnWhenIdle && sinceLastHitSec > returnHomeDelaySec)
                    {
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, spawnRotation, faceTurnSpeedDeg * 0.5f * dt);
                    }
                }
            }
        }

        private void HandleDevWeaponCycleInput()
        {
            if (cycleWeaponKey == Key.None) return;
            Keyboard kb = Keyboard.current;
            if (kb == null || !kb[cycleWeaponKey].wasPressedThisFrame) return;

            ResolvePlayerIfNeeded();
            if (playerTarget != null)
            {
                Vector3 delta = playerTarget.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > facePlayerRange * facePlayerRange) return;
            }
            CycleWeaponLoadout();
        }

        private void ResolvePlayerIfNeeded()
        {
            if (playerTarget != null) return;
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) playerTarget = player.transform;
        }
    }
}
