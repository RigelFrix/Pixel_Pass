using System;
using System.Collections.Generic;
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
    /// Single source of truth for the player's combat discipline (<see cref="CharacterCombatStance.Unarmed"/>
    /// Mobility/Evasion/Countering vs. <see cref="CharacterCombatStance.Armed"/> Defense/Parry/Counter).
    ///
    /// - Derives current stance strictly from <see cref="CharacterEquipmentController.HasEquippedWeapon"/>
    ///   with zero duplicate weapon state.
    /// - Resolves the active <see cref="CombatStanceCapabilities"/> from configurable Unarmed/Armed
    ///   profiles (with built-in canonical defaults if no ScriptableObject assets are assigned).
    /// - Validates stance transitions against registered <see cref="IStanceTransitionParticipant"/>s
    ///   (such as locomotion) so unsafe transitions (mid-climb, ledge hang, vault, airborne, active
    ///   uninterruptible special move, stagger, or parry hitstop) are rejected explicitly without queuing.
    /// - Deterministically clears stale parry windows, weapon combat swings, and incompatible movement
    ///   states on every committed transition.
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

        [Header("Discipline Capability Profiles (Optional Overrides)")]
        [Tooltip("Optional ScriptableObject override for Unarmed Mobility discipline. Uses built-in Unarmed defaults when empty.")]
        [SerializeField] private CombatStanceCapabilityProfile unarmedProfile;
        [Tooltip("Optional ScriptableObject override for Armed Defense discipline. Uses built-in Armed defaults when empty.")]
        [SerializeField] private CombatStanceCapabilityProfile armedProfile;

        private readonly List<IStanceTransitionParticipant> participants = new(4);
        private CharacterCombatStance lastNotifiedStance = CharacterCombatStance.Unarmed;
        private bool subscribed;
        private bool hasInitializedStance;
        private string lastTransitionRejectReason;

        public event Action<CharacterCombatStance, CharacterCombatStance> OnStanceChanged;
        public event Action<CharacterCombatStance, string> OnStanceTransitionRejected;

        public CharacterEquipmentController Equipment => equipment;
        public CombatStanceCapabilityProfile UnarmedProfile { get => unarmedProfile; set => unarmedProfile = value; }
        public CombatStanceCapabilityProfile ArmedProfile { get => armedProfile; set => armedProfile = value; }
        public string LastTransitionRejectReason => lastTransitionRejectReason;

        public CharacterCombatStance CurrentStance =>
            equipment != null && equipment.HasEquippedWeapon
                ? CharacterCombatStance.Armed
                : CharacterCombatStance.Unarmed;

        public bool IsArmed => CurrentStance == CharacterCombatStance.Armed;
        public bool IsUnarmed => CurrentStance == CharacterCombatStance.Unarmed;

        /// <summary>
        /// Active sanitized capability snapshot for the current discipline.
        /// </summary>
        public CombatStanceCapabilities ActiveCapabilities => GetCapabilitiesFor(CurrentStance);

        public CombatStanceCapabilities GetCapabilitiesFor(CharacterCombatStance stance)
        {
            if (stance == CharacterCombatStance.Armed)
            {
                return armedProfile != null
                    ? armedProfile.Capabilities
                    : CombatStanceCapabilities.CreateArmedDefault();
            }

            return unarmedProfile != null
                ? unarmedProfile.Capabilities
                : CombatStanceCapabilities.CreateUnarmedDefault();
        }

        public void Configure(
            CharacterEquipmentController equip,
            CharacterParryController parry = null,
            CharacterWeaponCombatController combat = null,
            CombatStanceCapabilityProfile unarmed = null,
            CombatStanceCapabilityProfile armed = null)
        {
            UnsubscribeEquipment();
            equipment = equip;
            if (parry != null) parryController = parry;
            if (combat != null) weaponCombat = combat;
            if (unarmed != null) unarmedProfile = unarmed;
            if (armed != null) armedProfile = armed;
            ResolveParticipants();
            SubscribeEquipment();
            RefreshStance(notifyEvenIfSame: false);
        }

        public void RegisterTransitionParticipant(IStanceTransitionParticipant participant)
        {
            if (participant == null || participants.Contains(participant)) return;
            participants.Add(participant);
            CombatStanceCapabilities caps = ActiveCapabilities;
            participant.OnStanceTransitionApplied(CurrentStance, CurrentStance, in caps);
        }

        public void UnregisterTransitionParticipant(IStanceTransitionParticipant participant)
        {
            if (participant == null) return;
            participants.Remove(participant);
        }

        private void Awake()
        {
            ResolveReferences();
            ResolveParticipants();
            SubscribeEquipment();
            SyncInitialStance();
        }

        private void OnEnable()
        {
            ResolveReferences();
            ResolveParticipants();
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
            participants.Clear();
        }

        /// <summary>
        /// Evaluates whether transitioning to <paramref name="targetStance"/> is currently safe
        /// across parry state and all registered <see cref="IStanceTransitionParticipant"/>s.
        /// Never mutates state or queues a delayed transition.
        /// </summary>
        public StanceTransitionValidation ValidateTransitionTo(CharacterCombatStance targetStance)
        {
            ResolveReferences();
            ResolveParticipants();

            CharacterCombatStance current = CurrentStance;
            if (current == targetStance)
            {
                return StanceTransitionValidation.Allow();
            }

            if (targetStance == CharacterCombatStance.Armed)
            {
                if (equipment == null)
                {
                    return StanceTransitionValidation.Reject("no-equipment-controller");
                }
                WeaponDefinition weapon = equipment.DefaultToggleWeapon;
                if (weapon == null || weapon.equippedPrefab == null)
                {
                    return StanceTransitionValidation.Reject("no-toggle-weapon-configured");
                }
            }

            // Never interrupt active parry hitstop or late-guard recoil stagger
            if (parryController != null && (parryController.IsHitstopActive || parryController.Phase == ParryPhase.LateGuardRecoil))
            {
                return StanceTransitionValidation.Reject("busy-parry-recoil");
            }

            for (int i = participants.Count - 1; i >= 0; i--)
            {
                IStanceTransitionParticipant p = participants[i];
                if (p == null || (p is UnityEngine.Object uo && uo == null))
                {
                    participants.RemoveAt(i);
                    continue;
                }

                StanceTransitionValidation check = p.ValidateStanceTransition(current, targetStance);
                if (!check.Allowed)
                {
                    return check;
                }
            }

            return StanceTransitionValidation.Allow();
        }

        /// <summary>
        /// Keyboard weapon toggle entry point (default Tab):
        /// - UNARMED -> Armed: equips <see cref="CharacterEquipmentController.DefaultToggleWeapon"/> via HumanoidWeaponMount.
        /// - ARMED -> Unarmed: unequips active weapon WITHOUT spawning a world pickup.
        /// Explicitly rejects unsafe transitions without queuing delayed execution.
        /// </summary>
        public bool TryToggleWeapon(WeaponDefinition overrideWeapon = null)
        {
            ResolveReferences();
            CharacterCombatStance target = IsArmed ? CharacterCombatStance.Unarmed : CharacterCombatStance.Armed;
            return TrySwitchStance(target, overrideWeapon);
        }

        /// <summary>
        /// Explicitly transitions to <paramref name="targetStance"/> if safe, using the player's
        /// configured toggle weapon (or <paramref name="overrideWeapon"/>) when arming and unequipping
        /// without spawning a world pickup when disarming.
        /// </summary>
        public bool TrySwitchStance(CharacterCombatStance targetStance, WeaponDefinition overrideWeapon = null)
        {
            ResolveReferences();
            lastTransitionRejectReason = null;

            CharacterCombatStance current = CurrentStance;
            if (current == targetStance)
            {
                return true;
            }

            if (targetStance == CharacterCombatStance.Armed)
            {
                WeaponDefinition weapon = overrideWeapon != null
                    ? overrideWeapon
                    : (equipment != null ? equipment.DefaultToggleWeapon : null);
                if (equipment == null || weapon == null || weapon.equippedPrefab == null)
                {
                    return RejectTransition(targetStance, equipment == null ? "no-equipment-controller" : "no-toggle-weapon-configured");
                }

                // Validate participants and parry/stagger state before mutating equipment
                StanceTransitionValidation check = ValidateParticipantsAndParry(current, targetStance);
                if (!check.Allowed)
                {
                    return RejectTransition(targetStance, check.RejectReason);
                }

                bool equipped = equipment.EquipWeapon(weapon, dropPreviousToWorld: false);
                if (!equipped)
                {
                    return RejectTransition(targetStance, "equip-failed");
                }

                RefreshStance(notifyEvenIfSame: false);
                return IsArmed;
            }
            else
            {
                StanceTransitionValidation check = ValidateParticipantsAndParry(current, targetStance);
                if (!check.Allowed)
                {
                    return RejectTransition(targetStance, check.RejectReason);
                }

                if (equipment == null)
                {
                    return RejectTransition(targetStance, "no-equipment-controller");
                }

                equipment.UnequipWithoutDropping();
                RefreshStance(notifyEvenIfSame: false);
                return IsUnarmed;
            }
        }

        /// <summary>
        /// Re-evaluates the derived stance against <see cref="CharacterEquipmentController"/>.
        /// Safe to call from EditMode tests or after manual equipment mutations.
        /// </summary>
        public CharacterCombatStance RefreshStance(bool notifyEvenIfSame = false)
        {
            CharacterCombatStance current = CurrentStance;
            CombatStanceCapabilities caps = GetCapabilitiesFor(current);

            if (!hasInitializedStance)
            {
                lastNotifiedStance = current;
                hasInitializedStance = true;
                if (current == CharacterCombatStance.Unarmed)
                {
                    ClearArmedCombatState();
                }
                NotifyParticipants(current, current, in caps);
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

                NotifyParticipants(prev, current, in caps);
                DevLog.Action("CombatStance", "Changed", $"actor={name} {prev} -> {current}");
                OnStanceChanged?.Invoke(prev, current);
            }
            else if (notifyEvenIfSame)
            {
                NotifyParticipants(current, current, in caps);
                OnStanceChanged?.Invoke(current, current);
            }

            return current;
        }

        private StanceTransitionValidation ValidateParticipantsAndParry(CharacterCombatStance current, CharacterCombatStance target)
        {
            ResolveParticipants();

            if (parryController != null && (parryController.IsHitstopActive || parryController.Phase == ParryPhase.LateGuardRecoil))
            {
                return StanceTransitionValidation.Reject("busy-parry-recoil");
            }

            for (int i = participants.Count - 1; i >= 0; i--)
            {
                IStanceTransitionParticipant p = participants[i];
                if (p == null || (p is UnityEngine.Object uo && uo == null))
                {
                    participants.RemoveAt(i);
                    continue;
                }

                StanceTransitionValidation check = p.ValidateStanceTransition(current, target);
                if (!check.Allowed)
                {
                    return check;
                }
            }

            return StanceTransitionValidation.Allow();
        }

        private bool RejectTransition(CharacterCombatStance targetStance, string reason)
        {
            lastTransitionRejectReason = reason;
            DevLog.Event("CombatStance", "TransitionRejected", $"actor={name} target={targetStance} reason={reason}");
            OnStanceTransitionRejected?.Invoke(targetStance, reason);
            return false;
        }

        private void NotifyParticipants(CharacterCombatStance prev, CharacterCombatStance next, in CombatStanceCapabilities caps)
        {
            ResolveParticipants();
            for (int i = participants.Count - 1; i >= 0; i--)
            {
                IStanceTransitionParticipant p = participants[i];
                if (p == null || (p is UnityEngine.Object uo && uo == null))
                {
                    participants.RemoveAt(i);
                    continue;
                }

                p.OnStanceTransitionApplied(prev, next, in caps);
            }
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

        private void ResolveParticipants()
        {
            MonoBehaviour[] components = GetComponents<MonoBehaviour>();
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] is IStanceTransitionParticipant p && !participants.Contains(p))
                {
                    participants.Add(p);
                }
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
            CombatStanceCapabilities caps = GetCapabilitiesFor(lastNotifiedStance);
            NotifyParticipants(lastNotifiedStance, lastNotifiedStance, in caps);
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
