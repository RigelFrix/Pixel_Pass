using System;
using EtherealStar.Diagnostics;
using UnityEngine;

namespace EtherealStar.Combat
{
    public enum CharacterCombatStance
    {
        Unarmed = 0,
        Armed = 1
    }

    /// <summary>
    /// Single source of truth for whether the player is currently Unarmed or Armed.
    /// Derives stance strictly from <see cref="CharacterEquipmentController.HasEquippedWeapon"/>
    /// with zero duplicate weapon state, and deterministically clears stale parry / weapon-combat
    /// state whenever leaving Armed stance or swapping weapons.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-530)]
    [AddComponentMenu("Ethereal Star/Combat/Character Combat Stance Controller")]
    public sealed class CharacterCombatStanceController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterEquipmentController equipment;
        [SerializeField] private CharacterParryController parryController;
        [SerializeField] private CharacterWeaponCombatController weaponCombat;

        private CharacterCombatStance lastNotifiedStance = CharacterCombatStance.Unarmed;
        private bool subscribed;
        private bool hasInitializedStance;

        public event Action<CharacterCombatStance, CharacterCombatStance> OnStanceChanged;

        public CharacterEquipmentController Equipment => equipment;
        public CharacterCombatStance CurrentStance =>
            equipment != null && equipment.HasEquippedWeapon
                ? CharacterCombatStance.Armed
                : CharacterCombatStance.Unarmed;
        public bool IsArmed => CurrentStance == CharacterCombatStance.Armed;
        public bool IsUnarmed => CurrentStance == CharacterCombatStance.Unarmed;

        public void Configure(
            CharacterEquipmentController equip,
            CharacterParryController parry = null,
            CharacterWeaponCombatController combat = null)
        {
            UnsubscribeEquipment();
            equipment = equip;
            if (parry != null) parryController = parry;
            if (combat != null) weaponCombat = combat;
            SubscribeEquipment();
            RefreshStance(notifyEvenIfSame: false);
        }

        private void Awake()
        {
            ResolveReferences();
            SubscribeEquipment();
            SyncInitialStance();
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeEquipment();
            RefreshStance(notifyEvenIfSame: false);
        }

        private void OnDisable()
        {
            UnsubscribeEquipment();
        }

        private void OnDestroy()
        {
            UnsubscribeEquipment();
        }

        /// <summary>
        /// Re-evaluates the derived stance against <see cref="CharacterEquipmentController"/>.
        /// Safe to call from EditMode tests or after manual equipment mutations.
        /// </summary>
        public CharacterCombatStance RefreshStance(bool notifyEvenIfSame = false)
        {
            CharacterCombatStance current = CurrentStance;
            if (!hasInitializedStance)
            {
                lastNotifiedStance = current;
                hasInitializedStance = true;
                if (current == CharacterCombatStance.Unarmed)
                {
                    ClearArmedCombatState();
                }
                if (notifyEvenIfSame)
                {
                    OnStanceChanged?.Invoke(current, current);
                }
                return current;
            }

            if (current != lastNotifiedStance)
            {
                CharacterCombatStance prev = lastNotifiedStance;
                lastNotifiedStance = current;

                if (prev == CharacterCombatStance.Armed || current == CharacterCombatStance.Unarmed)
                {
                    ClearArmedCombatState();
                }

                DevLog.Action("CombatStance", "Changed", $"actor={name} {prev} -> {current}");
                OnStanceChanged?.Invoke(prev, current);
            }
            else if (notifyEvenIfSame)
            {
                OnStanceChanged?.Invoke(current, current);
            }

            return current;
        }

        private void ResolveReferences()
        {
            if (equipment == null)
            {
                equipment = GetComponent<CharacterEquipmentController>();
            }
            if (parryController == null)
            {
                parryController = GetComponent<CharacterParryController>() ?? GetComponentInChildren<CharacterParryController>(true);
            }
            if (weaponCombat == null)
            {
                weaponCombat = GetComponent<CharacterWeaponCombatController>() ?? GetComponentInChildren<CharacterWeaponCombatController>(true);
            }
        }

        private void SyncInitialStance()
        {
            lastNotifiedStance = CurrentStance;
            hasInitializedStance = true;
            if (lastNotifiedStance == CharacterCombatStance.Unarmed)
            {
                ClearArmedCombatState();
            }
        }

        private void SubscribeEquipment()
        {
            if (subscribed || equipment == null) return;
            equipment.OnWeaponEquipped += HandleWeaponEquipped;
            equipment.OnWeaponUnequipped += HandleWeaponUnequipped;
            subscribed = true;
        }

        private void UnsubscribeEquipment()
        {
            if (!subscribed || equipment == null)
            {
                subscribed = false;
                return;
            }
            equipment.OnWeaponEquipped -= HandleWeaponEquipped;
            equipment.OnWeaponUnequipped -= HandleWeaponUnequipped;
            subscribed = false;
        }

        private void HandleWeaponEquipped(WeaponDefinition weapon)
        {
            RefreshStance(notifyEvenIfSame: false);
        }

        private void HandleWeaponUnequipped(WeaponDefinition weapon)
        {
            // Clear immediately on unequip or swap so stale parry windows / buffered sword swings
            // can never bleed into the next weapon or unarmed state.
            ClearArmedCombatState();
            RefreshStance(notifyEvenIfSame: false);
        }

        private void ClearArmedCombatState()
        {
            parryController?.ForceResetToReady();
            weaponCombat?.ResetCombatStateOnStanceChange();
        }
    }
}
