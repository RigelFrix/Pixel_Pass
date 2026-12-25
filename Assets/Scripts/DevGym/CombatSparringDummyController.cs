using EtherealStar.Combat;
using EtherealStar.Diagnostics;
using EtherealStar.Npc;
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
    /// Dev Gym sparring harness for the humanoid Combat Sparring Dummy.
    /// Keeps DevGym-specific testing conveniences (cycling weapon loadouts via N and toggling
    /// active Soulslike sparring AI vs passive punching-bag mode via M) cleanly separated from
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
        [SerializeField] private GameObject runedCleaverPrefab;
        [SerializeField] private GameObject longswordPrefab;
        [SerializeField] private GameObject xiphosPrefab;
        [SerializeField] private SparringWeaponLoadout activeLoadout = SparringWeaponLoadout.RunedCleaver;

        [Header("Dev Gym Shortcuts")]
        [Tooltip("Press near the sparring dummy in Play Mode to cycle Runed Cleaver -> Longsword -> Xiphos -> Dual Wield -> Unarmed.")]
        [SerializeField] private Key cycleWeaponKey = Key.N;

        [Tooltip("Press near the sparring dummy in Play Mode to toggle active Soulslike sparring AI vs passive dummy mode.")]
        [SerializeField] private Key toggleAiKey = Key.F10;

        [Tooltip("Press near the sparring dummy in Play Mode to immediately trigger the stylized Anime Inward Slash for testing.")]
        [SerializeField] private Key testAnimeSlashKey = Key.V;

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
            GameObject runedCleaver,
            GameObject longsword,
            GameObject xiphos,
            SparringWeaponLoadout initialLoadout = SparringWeaponLoadout.RunedCleaver)
        {
            weaponMount = mount;
            npcBrain = brain;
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
            int next = ((int)activeLoadout + 1) % 5;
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
            bool animeSlashPressed = testAnimeSlashKey != Key.None && kb[testAnimeSlashKey].wasPressedThisFrame;
            if (!cyclePressed && !togglePressed && !animeSlashPressed) return;

            ResolvePlayerIfNeeded();
            if (playerTarget != null)
            {
                Vector3 delta = playerTarget.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > shortcutRange * shortcutRange) return;
            }

            if (cyclePressed) CycleWeaponLoadout();
            if (togglePressed) ToggleSparringAi();
            if (animeSlashPressed) TryTriggerNamedAttack("AnimeInwardSlash");
        }

        private void ResolvePlayerIfNeeded()
        {
            if (playerTarget != null) return;
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) playerTarget = player.transform;
        }
    }
}
