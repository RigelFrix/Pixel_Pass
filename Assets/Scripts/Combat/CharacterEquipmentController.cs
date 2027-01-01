using System;
using EtherealStar.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Modular player/character weapon equipment coordinator reusing <see cref="HumanoidWeaponMount"/>
    /// for anatomical hand attachment, finger grip curl, and blade-segment queries.
    /// Supports world pickup collection (Key.E), weapon replacement, and dropping equipped weapons
    /// back into the world (Key.Q).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(125)]
    [AddComponentMenu("Ethereal Star/Combat/Character Equipment Controller")]
    public sealed class CharacterEquipmentController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private HumanoidWeaponMount weaponMount;

        [Header("Weapon Toggle (Discipline Switching)")]
        [Tooltip("Explicit WeaponDefinition equipped/unequipped by the keyboard stance toggle (default Tab). Never hardcoded by ID.")]
        [SerializeField] private WeaponDefinition defaultToggleWeapon;

        [Header("World Pickup & Drop Controls (Optional — Disabled in DevGym)")]
        [Tooltip("Allow collecting nearby WorldWeaponPickup objects with the pickup key (disabled in DevGym toggle mode).")]
        [SerializeField] private bool enableWorldPickupInput = true;

        [Tooltip("Press near a WorldWeaponPickup to collect and equip it when enableWorldPickupInput is true.")]
        [SerializeField] private Key pickupKey = Key.E;

        [Tooltip("Allow dropping the equipped weapon into the world with the drop key (disabled in DevGym toggle mode).")]
        [SerializeField] private bool enableDropInput = true;

        [Tooltip("Press while holding a weapon to drop it back into the world as a collectible pickup when enableDropInput is true.")]
        [SerializeField] private Key dropKey = Key.Q;

        [Tooltip("Show the bottom-center world pickup prompt when approaching a WorldWeaponPickup.")]
        [SerializeField] private bool showPickupHudPrompt = true;

        [SerializeField] private bool showMinimalHudPrompt = true;

        private WeaponDefinition equippedWeapon;
        private WorldWeaponPickup nearestPickup;
        private GUIStyle promptStyle;
        private GUIStyle statusStyle;

        public event Action<WeaponDefinition> OnWeaponEquipped;
        public event Action<WeaponDefinition> OnWeaponUnequipped;

        public HumanoidWeaponMount WeaponMount => weaponMount;
        public WeaponDefinition DefaultToggleWeapon { get => defaultToggleWeapon; set => defaultToggleWeapon = value; }
        public bool EnableWorldPickupInput { get => enableWorldPickupInput; set => enableWorldPickupInput = value; }
        public bool EnableDropInput { get => enableDropInput; set => enableDropInput = value; }
        public bool ShowPickupHudPrompt { get => showPickupHudPrompt; set => showPickupHudPrompt = value; }
        public WeaponDefinition EquippedWeapon => equippedWeapon;
        public bool HasEquippedWeapon => equippedWeapon != null && weaponMount != null && weaponMount.HasAnyEquippedWeapon;
        public WorldWeaponPickup NearestAvailablePickup => nearestPickup;

        public void Configure(HumanoidWeaponMount mount, WeaponDefinition toggleWeapon = null)
        {
            if (mount != null) weaponMount = mount;
            if (toggleWeapon != null) defaultToggleWeapon = toggleWeapon;
        }

        /// <summary>
        /// Explicitly switches this equipment controller into DevGym keyboard-toggle mode:
        /// binds the toggle weapon and disables world pickup/drop polling &amp; pickup HUD prompts
        /// while preserving reusable <see cref="WorldWeaponPickup"/> architecture for other scenes.
        /// </summary>
        public void ConfigureDevGymToggleMode(
            WeaponDefinition toggleWeapon,
            bool allowWorldPickupInput = false,
            bool allowDropInput = false,
            bool showPickupPrompt = false)
        {
            if (toggleWeapon != null) defaultToggleWeapon = toggleWeapon;
            enableWorldPickupInput = allowWorldPickupInput;
            enableDropInput = allowDropInput;
            showPickupHudPrompt = showPickupPrompt;
            if (!enableWorldPickupInput && !showPickupHudPrompt)
            {
                nearestPickup = null;
            }
        }

        private void Awake()
        {
            EnsureMount();
        }

        private void Update()
        {
            EnsureMount();
            nearestPickup = (enableWorldPickupInput || showPickupHudPrompt)
                ? WorldWeaponPickup.FindNearestInRange(transform.position)
                : null;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (enableWorldPickupInput && pickupKey != Key.None && kb[pickupKey].wasPressedThisFrame)
            {
                TryInteractPickup();
            }
            else if (enableDropInput && dropKey != Key.None && kb[dropKey].wasPressedThisFrame && HasEquippedWeapon)
            {
                DropEquippedWeapon();
            }
        }

        public bool TryInteractPickup()
        {
            WorldWeaponPickup target = WorldWeaponPickup.FindNearestInRange(transform.position);
            if (target == null) return false;
            return target.TryCollect(this);
        }

        public bool EquipWeapon(WeaponDefinition def, bool dropPreviousToWorld = true)
        {
            if (def == null || def.equippedPrefab == null) return false;
            EnsureMount();
            if (weaponMount == null) return false;

            if (equippedWeapon != null)
            {
                WeaponDefinition prev = equippedWeapon;
                UnequipCurrentWeaponInternal(spawnWorldPickup: dropPreviousToWorld);
                OnWeaponUnequipped?.Invoke(prev);
            }

            if (!weaponMount.ResolveBonesAndSockets(forceRefresh: false))
            {
                weaponMount.ResolveBonesAndSockets(forceRefresh: true);
            }

            GameObject inst = weaponMount.Equip(def.preferredSlot, def.equippedPrefab);
            if (inst == null) return false;

            equippedWeapon = def;
            DevLog.Action("Equipment", "Equipped", $"actor={name} weapon={def.weaponId} slot={def.preferredSlot}");
            OnWeaponEquipped?.Invoke(def);
            return true;
        }

        public WorldWeaponPickup DropEquippedWeapon()
        {
            if (equippedWeapon == null) return null;
            WeaponDefinition prev = equippedWeapon;
            WorldWeaponPickup dropped = UnequipCurrentWeaponInternal(spawnWorldPickup: true);
            OnWeaponUnequipped?.Invoke(prev);
            return dropped;
        }

        public void UnequipWithoutDropping()
        {
            if (equippedWeapon == null) return;
            WeaponDefinition prev = equippedWeapon;
            UnequipCurrentWeaponInternal(spawnWorldPickup: false);
            OnWeaponUnequipped?.Invoke(prev);
        }

        public bool TryGetActiveBladeSegment(out Vector3 bladeBaseWS, out Vector3 bladeTipWS)
        {
            if (weaponMount == null || equippedWeapon == null)
            {
                bladeBaseWS = Vector3.zero;
                bladeTipWS = Vector3.zero;
                return false;
            }
            return weaponMount.TryGetWeaponBladeSegment(equippedWeapon.preferredSlot, out bladeBaseWS, out bladeTipWS);
        }

        private WorldWeaponPickup UnequipCurrentWeaponInternal(bool spawnWorldPickup)
        {
            WeaponDefinition prev = equippedWeapon;
            equippedWeapon = null;
            weaponMount?.UnequipAll();
            weaponMount?.SetSecondaryLeftGripCurlWeight(0f);

            if (spawnWorldPickup && prev != null)
            {
                Vector3 dropPos = transform.position + transform.forward * 1.15f;
                dropPos.y = transform.position.y;
                return WorldWeaponPickup.SpawnDropped(prev, dropPos, Quaternion.LookRotation(transform.forward, Vector3.up));
            }
            return null;
        }

        private void EnsureMount()
        {
            if (weaponMount == null)
            {
                weaponMount = GetComponent<HumanoidWeaponMount>() ?? gameObject.AddComponent<HumanoidWeaponMount>();
                weaponMount.ResolveBonesAndSockets(forceRefresh: false);
            }
        }

        private void OnGUI()
        {
            if (!showMinimalHudPrompt || !Application.isPlaying) return;

            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1f, 0.94f, 0.72f, 1f) }
                };
                statusStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    normal = { textColor = new Color(0.92f, 0.96f, 1f, 0.95f) }
                };
            }

            if (showPickupHudPrompt && enableWorldPickupInput && nearestPickup != null && nearestPickup.WeaponDefinition != null)
            {
                string verb = HasEquippedWeapon ? "Swap" : "Equip";
                string text = $"[{pickupKey}] {verb} {nearestPickup.WeaponDefinition.displayName}";
                Rect r = new(Screen.width * 0.5f - 140f, Screen.height - 118f, 280f, 32f);
                GUI.Box(r, text, promptStyle);
            }

            if (HasEquippedWeapon)
            {
                string bar = enableDropInput
                    ? $"{equippedWeapon.displayName}  |  [LMB] Sword Combo  ·  [RMB/C] Parry  ·  [Alt+RMB] Orbit  ·  [Tab] Unequip  ·  [{dropKey}] Drop"
                    : $"ARMED: {equippedWeapon.displayName}  |  [LMB] Sword Combo  ·  [RMB/C] Parry  ·  [Alt+RMB] Orbit  ·  [Tab] Unarmed";
                Rect r = new(Screen.width * 0.5f - 300f, Screen.height - 46f, 600f, 26f);
                GUI.Box(r, bar, statusStyle);
            }
        }
    }
}
