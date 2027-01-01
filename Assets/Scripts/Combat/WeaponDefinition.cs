using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Reusable, Inspector-editable data asset describing a collectible and equippable melee weapon
    /// (shared across world pickups, player equipment, weapon combat swings, and parry parameters).
    /// </summary>
    [CreateAssetMenu(
        fileName = "WeaponDef_NewWeapon",
        menuName = "Ethereal Star/Combat/Weapon Definition",
        order = 15)]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string weaponId = "RunedCleaverSword";
        public string displayName = "Runed Cleaver";

        [Header("Prefabs & Mounting")]
        [Tooltip("Weapon prefab attached to HumanoidWeaponMount (contains Mesh, BladeBase, BladeTip, SecondaryGrip).")]
        public GameObject equippedPrefab;
        public WeaponHandSlot preferredSlot = WeaponHandSlot.RightHand;

        [Header("Combat & Parry Properties")]
        [Min(0.03f)] public float bladeHitRadius = 0.095f;
        [Range(0.4f, 2.0f)] public float lightAttackImpulse = 0.92f;
        [Range(0.6f, 2.5f)] public float heavyAttackImpulse = 1.38f;
        [Range(0.5f, 2.0f)] public float parryPostureDamageMultiplier = 1.0f;

        [Header("World Pickup Presentation")]
        [Min(0f)] public float pickupGroundHeight = 0.62f;
        public Vector3 pickupRestEuler = new(162f, 25f, 14f);
    }
}
