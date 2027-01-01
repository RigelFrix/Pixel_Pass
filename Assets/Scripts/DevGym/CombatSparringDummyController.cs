using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using EtherealStar.Npc;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.DevGym
{
    public enum SparringWeaponLoadout
    {
        OdachiGreatsword = 0,
        RunedCleaver = 1,
        Longsword = 2,
        Xiphos = 3,
        DualWield = 4,
        Unarmed = 5
    }

    /// <summary>
    /// Dev Gym sparring harness for the humanoid Combat Sparring Dummy.
    /// Keeps DevGym-specific testing conveniences (cycling weapon loadouts via N and toggling
    /// active Soulslike sparring AI vs passive punching-bag mode via F10) cleanly separated from
    /// the reusable <see cref="EtherealStar.Npc"/> combat/movement architecture.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Combat Sparring Dummy Controller")]
    public sealed class CombatSparringDummyController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private HumanoidNpcBrain npcBrain;

        [Header("Weapon Loadouts")]
        [SerializeField] private GameObject odachiGreatswordPrefab;
        [SerializeField] private GameObject runedCleaverPrefab;
        [SerializeField] private GameObject longswordPrefab;
        [SerializeField] private GameObject xiphosPrefab;
        [SerializeField] private SparringWeaponLoadout activeLoadout = SparringWeaponLoadout.OdachiGreatsword;

        [Header("Dev Gym Shortcuts")]
        [Tooltip("Press near the sparring dummy in Play Mode to cycle Odachi Greatsword -> Runed Cleaver -> Longsword -> Xiphos -> Dual Wield -> Unarmed.")]
        [SerializeField] private Key cycleWeaponKey = Key.N;

        [Tooltip("Press near the sparring dummy in Play Mode to toggle active Soulslike sparring AI vs passive dummy mode.")]
        [SerializeField] private Key toggleAiKey = Key.F10;

        [Tooltip("Press near the sparring dummy in Play Mode to immediately trigger the primary configured attack (2H Double Spinning Slash).")]
        [SerializeField] private Key testAnimeSlashKey = Key.V;

        [Tooltip("Press near the sparring dummy in Play Mode to immediately trigger the 2H Double Spinning Slash for testing.")]
        [SerializeField] private Key testDoubleSpinKey = Key.B;

        [Tooltip("Press near the sparring dummy in Play Mode to immediately trigger the 2H Charged Pierce rocket thrust for testing.")]
        [SerializeField] private Key testChargedPierceKey = Key.P;

        [Tooltip("Press near the sparring dummy in Play Mode to immediately trigger the 2H Turnaround Back-Slash (rear-punish cleave) for testing.")]
        [SerializeField] private Key testTurnaroundBackSlashKey = Key.L;

        [Min(2f)]
        [SerializeField] private float shortcutRange = 16.0f;

        private Transform playerTarget;
        private bool initialized;

        public HumanoidWeaponMount WeaponMount => weaponMount;
        public HumanoidNpcBrain NpcBrain => npcBrain;
        public SparringWeaponLoadout ActiveLoadout => activeLoadout;
        public Vector3 CurrentImpactVelocity => npcBrain != null ? npcBrain.CurrentImpactVelocity : Vector3.zero;
        public float CurrentRecoilIntensity01 => npcBrain != null ? npcBrain.CurrentRecoilIntensity01 : 0f;

        public void ConfigureSetup(
            HumanoidWeaponMount mount,
            HumanoidNpcBrain brain,
            GameObject odachiGreatsword,
            GameObject runedCleaver,
            GameObject longsword,
            GameObject xiphos,
            SparringWeaponLoadout initialLoadout = SparringWeaponLoadout.OdachiGreatsword)
        {
            weaponMount = mount;
            npcBrain = brain;
            odachiGreatswordPrefab = odachiGreatsword;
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

        private void Update()
        {
            HandleDevGymShortcuts();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (npcBrain == null) npcBrain = GetComponent<HumanoidNpcBrain>();
            initialized = true;
        }

        public void ApplyLoadout(SparringWeaponLoadout loadout)
        {
            EnsureInitialized();
            activeLoadout = loadout;
            if (weaponMount == null) return;

            weaponMount.UnequipAll();
            switch (loadout)
            {
                case SparringWeaponLoadout.OdachiGreatsword:
                    if (odachiGreatswordPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, odachiGreatswordPrefab);
                    else if (runedCleaverPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, runedCleaverPrefab);
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.TwoHanded, allowMixed1HAnd2H: false);
                    break;
                case SparringWeaponLoadout.RunedCleaver:
                    if (runedCleaverPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, runedCleaverPrefab);
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.OneHanded, allowMixed1HAnd2H: true);
                    break;
                case SparringWeaponLoadout.Longsword:
                    if (longswordPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, longswordPrefab);
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.OneHanded, allowMixed1HAnd2H: true);
                    break;
                case SparringWeaponLoadout.Xiphos:
                    if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, xiphosPrefab);
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.OneHanded, allowMixed1HAnd2H: false);
                    break;
                case SparringWeaponLoadout.DualWield:
                    if (runedCleaverPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, runedCleaverPrefab);
                    else if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.RightHand, xiphosPrefab);
                    if (xiphosPrefab != null) weaponMount.Equip(WeaponHandSlot.LeftHand, xiphosPrefab);
                    else if (longswordPrefab != null) weaponMount.Equip(WeaponHandSlot.LeftHand, longswordPrefab);
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.DualWield, allowMixed1HAnd2H: false);
                    break;
                case SparringWeaponLoadout.Unarmed:
                    npcBrain?.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.Unarmed, allowMixed1HAnd2H: false);
                    break;
            }
        }

        public void CycleWeaponLoadout()
        {
            int next = ((int)activeLoadout + 1) % 6;
            ApplyLoadout((SparringWeaponLoadout)next);
            DevLog.Action("SparringDummy", "LoadoutChanged", $"loadout={activeLoadout}");
        }

        public void ToggleSparringAi()
        {
            EnsureInitialized();
            if (npcBrain == null) return;
            npcBrain.CombatAiEnabled = !npcBrain.CombatAiEnabled;
            DevLog.Action("SparringDummy", "CombatAiToggled", $"enabled={npcBrain.CombatAiEnabled}");
        }

        public bool TryTriggerNamedAttack(string attackId)
        {
            EnsureInitialized();
            if (npcBrain == null || npcBrain.Config == null || npcBrain.CombatExecutor == null) return false;
            NpcAttackDefinition atk = npcBrain.Config.attacks.Find(a => a != null && a.attackId == attackId);
            if (atk == null) return false;

            ResolvePlayerIfNeeded();
            if (npcBrain.CombatExecutor.TryStartAttack(atk, playerTarget))
            {
                npcBrain.AnimationDriver?.SetWeaponHandlingStyle(atk.handlingStyle);
                npcBrain.AnimationDriver?.SetCombatStance(true);
                DevLog.Action("SparringDummy", "ForcedAttack", $"attack={attackId}");
                return true;
            }
            return false;
        }

        private void HandleDevGymShortcuts()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool cyclePressed = cycleWeaponKey != Key.None && kb[cycleWeaponKey].wasPressedThisFrame;
            bool togglePressed = toggleAiKey != Key.None && kb[toggleAiKey].wasPressedThisFrame;
            bool primaryAttackPressed = testAnimeSlashKey != Key.None && kb[testAnimeSlashKey].wasPressedThisFrame;
            bool doubleSpinPressed = testDoubleSpinKey != Key.None && kb[testDoubleSpinKey].wasPressedThisFrame;
            bool chargedPiercePressed = testChargedPierceKey != Key.None && kb[testChargedPierceKey].wasPressedThisFrame;
            bool turnaroundPressed = testTurnaroundBackSlashKey != Key.None && kb[testTurnaroundBackSlashKey].wasPressedThisFrame;
            if (!cyclePressed && !togglePressed && !primaryAttackPressed && !doubleSpinPressed && !chargedPiercePressed && !turnaroundPressed) return;

            ResolvePlayerIfNeeded();
            if (playerTarget != null)
            {
                Vector3 delta = playerTarget.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > shortcutRange * shortcutRange) return;
            }

            if (cyclePressed) CycleWeaponLoadout();
            if (togglePressed) ToggleSparringAi();
            if (turnaroundPressed)
            {
                TryTriggerNamedAttack("TurnaroundBackSlash");
            }
            else if (chargedPiercePressed)
            {
                TryTriggerNamedAttack("ChargedPierce");
            }
            else if (primaryAttackPressed || doubleSpinPressed)
            {
                TryTriggerNamedAttack("DoubleSpinSlash");
            }
        }

        private void ResolvePlayerIfNeeded()
        {
            if (playerTarget != null) return;
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) playerTarget = player.transform;
        }
    }
}
