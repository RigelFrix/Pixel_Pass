using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Reusable target health, faction, invulnerability, and aim-point component implementing
    /// <see cref="ICombatTarget"/> and <see cref="ICombatImpactReceiver"/>.
    /// Allows enemies, bosses, allies, and DevGym test dummies to participate cleanly in
    /// <see cref="CombatHitResolver"/> validation (alive, faction/friendly-fire, invulnerable,
    /// dodging, blocking, killing blows) while forwarding physical recoil to any sibling responder.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Combat/Combat Target Entity")]
    public sealed class CombatTargetEntity : MonoBehaviour, ICombatTarget, ICombatImpactReceiver
    {
        [Header("Faction & State")]
        [SerializeField] private CombatFaction faction = CombatFaction.Enemy;
        [SerializeField] private bool invulnerable;
        [SerializeField] private bool dodging;
        [SerializeField] private bool blocking;
        [SerializeField] private bool startDead;

        [Header("Health & Shield")]
        [Min(1f)] [SerializeField] private float maxHealth = 100f;
        [Min(0f)] [SerializeField] private float maxShield;
        [Tooltip("When true, disables this GameObject immediately on a killing blow (tests post-death VFX survival).")]
        [SerializeField] private bool disableOnDeath;

        [Header("Hit Presentation Aim & Size")]
        [SerializeField] private Transform aimPointTransform;
        [SerializeField] private Vector3 aimPointLocalOffset = new(0f, 1.10f, 0f);
        [Min(0.15f)] [SerializeField] private float targetRadius = 0.55f;

        private float currentHealth;
        private float currentShield;
        private bool alive = true;
        private bool initialized;
        private ICombatImpactReceiver siblingReceiver;

        public int TargetId => gameObject.GetInstanceID();
        public Transform TargetRoot => transform;
        public CombatFaction Faction => faction;
        public bool IsAlive
        {
            get
            {
                EnsureInitialized();
                return alive;
            }
        }
        public bool IsInvulnerable => invulnerable;
        public bool IsDodging => dodging;
        public bool IsBlocking => blocking;
        public float CurrentHealth
        {
            get
            {
                EnsureInitialized();
                return currentHealth;
            }
        }
        public float CurrentShield
        {
            get
            {
                EnsureInitialized();
                return currentShield;
            }
        }

        public Vector3 AimPointWorld => aimPointTransform != null
            ? aimPointTransform.position
            : transform.TransformPoint(aimPointLocalOffset);

        public float TargetRadius => targetRadius * Mathf.Max(0.25f, transform.lossyScale.y);

        public Vector3 CurrentImpactVelocity => siblingReceiver != null ? siblingReceiver.CurrentImpactVelocity : Vector3.zero;
        public float CurrentRecoilIntensity01 => siblingReceiver != null ? siblingReceiver.CurrentRecoilIntensity01 : 0f;

        public void Configure(
            CombatFaction targetFaction,
            float health = 100f,
            float shield = 0f,
            bool isInvulnerable = false,
            bool isStartDead = false,
            bool isBlocking = false,
            bool isDodging = false,
            bool disableWhenKilled = false,
            Vector3? aimOffset = null,
            float radius = 0.55f,
            Transform aimTransform = null)
        {
            faction = targetFaction;
            maxHealth = Mathf.Max(1f, health);
            maxShield = Mathf.Max(0f, shield);
            invulnerable = isInvulnerable;
            startDead = isStartDead;
            blocking = isBlocking;
            dodging = isDodging;
            disableOnDeath = disableWhenKilled;
            if (aimTransform != null) aimPointTransform = aimTransform;
            if (aimOffset.HasValue) aimPointLocalOffset = aimOffset.Value;
            targetRadius = Mathf.Max(0.15f, radius);
            initialized = false;
            EnsureInitialized();
        }

        public void SetInvulnerable(bool value) => invulnerable = value;
        public void SetDodging(bool value) => dodging = value;
        public void SetBlocking(bool value) => blocking = value;

        public void ResetState()
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            currentHealth = startDead ? 0f : maxHealth;
            currentShield = startDead ? 0f : maxShield;
            alive = !startDead && currentHealth > 0f;
            initialized = true;
        }

        public void KillImmediately()
        {
            EnsureInitialized();
            currentHealth = 0f;
            currentShield = 0f;
            alive = false;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            ResolveSiblingReceiver();
            currentHealth = startDead ? 0f : maxHealth;
            currentShield = startDead ? 0f : maxShield;
            alive = !startDead && currentHealth > 0f;
            initialized = true;
        }

        private void ResolveSiblingReceiver()
        {
            siblingReceiver = null;
            MonoBehaviour[] comps = GetComponents<MonoBehaviour>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != this && comps[i] is ICombatImpactReceiver rec)
                {
                    siblingReceiver = rec;
                    return;
                }
            }
        }

        public bool TryApplyDamage(
            float rawDamage,
            bool isCrit,
            out float damageDealt,
            out float shieldDamageDealt,
            out bool wasBlocked,
            out bool wasKillingBlow)
        {
            EnsureInitialized();
            damageDealt = 0f;
            shieldDamageDealt = 0f;
            wasBlocked = false;
            wasKillingBlow = false;

            if (!alive || invulnerable || dodging)
                return false;

            if (blocking)
            {
                wasBlocked = true;
                return false;
            }

            float dmg = Mathf.Max(0f, rawDamage);
            if (dmg <= 0f)
                return true;

            float remaining = dmg;
            if (currentShield > 0f)
            {
                float absorbed = Mathf.Min(currentShield, remaining);
                currentShield -= absorbed;
                remaining -= absorbed;
                shieldDamageDealt = absorbed;
            }

            if (remaining > 0f)
            {
                float dealt = Mathf.Min(currentHealth, remaining);
                currentHealth -= dealt;
                damageDealt = dealt;
            }

            if (currentHealth <= 0.0001f)
            {
                currentHealth = 0f;
                alive = false;
                wasKillingBlow = true;
                if (disableOnDeath)
                {
                    gameObject.SetActive(false);
                }
            }

            return true;
        }

        public CombatImpactReactionReport ReceiveCombatImpact(in CombatImpactHit hit)
        {
            EnsureInitialized();
            if (siblingReceiver != null)
            {
                return siblingReceiver.ReceiveCombatImpact(in hit);
            }

            return new CombatImpactReactionReport
            {
                Accepted = true,
                RecoilWeight01 = 0.5f,
                Outcome = CombatHitOutcome.Hit
            };
        }
    }
}
