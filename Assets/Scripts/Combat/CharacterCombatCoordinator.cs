using System;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;

namespace EtherealStar.Combat
{
    public enum CombatPrimaryAttackRoute
    {
        None = 0,
        WeaponSlash = 1,
        BlockedByParryWindow = 2,
        UnarmedSmashPunch = 3,
        UnarmedKickCombo = 4
    }

    /// <summary>
    /// Thin stance-aware combat routing coordinator between <see cref="CharacterLocomotionController"/>,
    /// <see cref="CharacterCombatStanceController"/>, <see cref="CharacterWeaponCombatController"/>,
    /// <see cref="CharacterParryController"/>, <see cref="CharacterAttackController"/>, and
    /// <see cref="MeleeImpactVfxDriver"/>.
    /// Keeps combat decision routing out of locomotion without duplicating weapon or stance state.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(98)]
    [AddComponentMenu("Ethereal Star/Combat/Character Combat Coordinator")]
    public sealed class CharacterCombatCoordinator : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterCombatStanceController stanceController;
        [SerializeField] private CharacterWeaponCombatController weaponCombat;
        [SerializeField] private CharacterParryController parryController;
        [SerializeField] private MeleeImpactVfxDriver meleeImpactVfx;

        private bool stanceSubscribed;

        public CharacterCombatStanceController StanceController => stanceController;
        public CharacterWeaponCombatController WeaponCombat => weaponCombat;
        public CharacterParryController ParryController => parryController;
        public MeleeImpactVfxDriver MeleeImpactVfx => meleeImpactVfx;

        public void Configure(
            CharacterCombatStanceController stance,
            CharacterWeaponCombatController weapon,
            CharacterParryController parry,
            MeleeImpactVfxDriver impactVfx = null)
        {
            UnsubscribeStance();
            stanceController = stance;
            weaponCombat = weapon;
            parryController = parry;
            if (impactVfx != null) meleeImpactVfx = impactVfx;
            SubscribeStance();
        }

        private void Awake()
        {
            ResolveReferences();
            SubscribeStance();
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeStance();
        }

        private void OnDisable()
        {
            UnsubscribeStance();
        }

        private void OnDestroy()
        {
            UnsubscribeStance();
        }

        /// <summary>
        /// Routes a primary attack (LMB) according to current Armed/Unarmed stance and parry window.
        /// Armed routes exclusively to equipped weapon combat; Unarmed routes to smash punch (dev test mode)
        /// or the 3-hit kick combo.
        /// </summary>
        public CombatPrimaryAttackRoute TryHandlePrimaryAttack(
            CharacterAttackController attackLoco,
            CharacterRigController rigController,
            Transform actorTransform,
            Vector3 comboAim,
            Vector3 liveInput,
            bool hasLockTarget,
            Transform lockTargetTransform,
            Vector3 targetFocus,
            bool useAnimeImpactPunchMode,
            Action cancelBeforeAttack,
            out Vector3 resolvedWeaponForwardDir)
        {
            resolvedWeaponForwardDir = actorTransform != null ? actorTransform.forward : Vector3.forward;

            CombatStanceCapabilities caps = stanceController != null
                ? stanceController.ActiveCapabilities
                : CombatStanceCapabilities.CreateUnarmedDefault();

            bool allowWeaponAttack = stanceController != null
                ? caps.canUseWeaponCombo
                : (weaponCombat != null && weaponCombat.isActiveAndEnabled);

            if (allowWeaponAttack && weaponCombat != null && weaponCombat.TryHandleEquippedPrimaryAttack(comboAim, lockTargetTransform))
            {
                cancelBeforeAttack?.Invoke();
                meleeImpactVfx?.DisarmPendingImpact();
                resolvedWeaponForwardDir = weaponCombat.LastSwingForwardDir;
                return CombatPrimaryAttackRoute.WeaponSlash;
            }

            if (parryController != null && parryController.IsInPerfectDeflectWindow)
            {
                return CombatPrimaryAttackRoute.BlockedByParryWindow;
            }

            if (!caps.canUseUnarmedCombo)
            {
                return CombatPrimaryAttackRoute.None;
            }

            cancelBeforeAttack?.Invoke();

            if (useAnimeImpactPunchMode)
            {
                if (attackLoco != null && attackLoco.RequestSmashPunch(rigController, actorTransform, liveInput, hasLockTarget, lockTargetTransform, targetFocus))
                {
                    meleeImpactVfx?.ArmForNextPunchImpact();
                }
                return CombatPrimaryAttackRoute.UnarmedSmashPunch;
            }

            meleeImpactVfx?.DisarmPendingImpact();
            attackLoco?.RequestKickCombo(rigController, actorTransform, comboAim);
            return CombatPrimaryAttackRoute.UnarmedKickCombo;
        }

        /// <summary>
        /// Routes follow-up presses while already inside an active unarmed attack state.
        /// </summary>
        public bool TryHandleAttackingFollowUp(
            CharacterAttackController attackLoco,
            CharacterRigController rigController,
            Transform actorTransform,
            Vector3 comboAim,
            bool kickComboPressed,
            bool comboPressed,
            bool useAnimeImpactPunchMode)
        {
            if (attackLoco == null) return false;
            if (stanceController != null && !stanceController.ActiveCapabilities.canUseUnarmedCombo) return false;
            if (kickComboPressed || (comboPressed && !useAnimeImpactPunchMode))
            {
                return attackLoco.RequestKickCombo(rigController, actorTransform, comboAim);
            }
            return false;
        }

        /// <summary>
        /// Starts or chains the unarmed 3-hit kick combo (LowKick -> HighKick -> ComboTornadoKick),
        /// cleanly disarming any pending punch-impact VFX cue.
        /// </summary>
        public bool TryStartKickCombo(
            CharacterAttackController attackLoco,
            CharacterRigController rigController,
            Transform actorTransform,
            Vector3 comboAim,
            Action cancelBeforeAttack)
        {
            if (stanceController != null && !stanceController.ActiveCapabilities.canUseUnarmedCombo) return false;
            cancelBeforeAttack?.Invoke();
            meleeImpactVfx?.DisarmPendingImpact();
            return attackLoco != null && attackLoco.RequestKickCombo(rigController, actorTransform, comboAim);
        }

        public void ResolveReferences()
        {
            if (stanceController == null)
            {
                stanceController = GetComponent<CharacterCombatStanceController>();
            }
            if (weaponCombat == null)
            {
                weaponCombat = GetComponent<CharacterWeaponCombatController>() ?? GetComponentInChildren<CharacterWeaponCombatController>(true);
            }
            if (parryController == null)
            {
                parryController = GetComponent<CharacterParryController>() ?? GetComponentInChildren<CharacterParryController>(true);
            }
            if (meleeImpactVfx == null)
            {
                meleeImpactVfx = GetComponent<MeleeImpactVfxDriver>() ?? GetComponentInChildren<MeleeImpactVfxDriver>(true);
            }
        }

        private void SubscribeStance()
        {
            if (stanceSubscribed || stanceController == null) return;
            stanceController.OnStanceChanged += HandleStanceChanged;
            stanceSubscribed = true;
        }

        private void UnsubscribeStance()
        {
            if (!stanceSubscribed || stanceController == null)
            {
                stanceSubscribed = false;
                return;
            }
            stanceController.OnStanceChanged -= HandleStanceChanged;
            stanceSubscribed = false;
        }

        private void HandleStanceChanged(CharacterCombatStance prev, CharacterCombatStance next)
        {
            meleeImpactVfx?.DisarmPendingImpact();
            if (prev == CharacterCombatStance.Armed || next == CharacterCombatStance.Unarmed)
            {
                parryController?.ForceResetToReady();
                weaponCombat?.ResetCombatStateOnStanceChange();
            }
        }
    }
}
