using System.Collections.Generic;
using EtherealStar.Diagnostics;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Physical weapon pickup in the world that the player can approach and collect into their
    /// <see cref="CharacterEquipmentController"/> / <see cref="HumanoidWeaponMount"/>.
    /// Maintains a lightweight static registry so nearby pickup detection runs with zero allocations
    /// and supports spawning dropped weapons back into the world cleanly.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Combat/World Weapon Pickup")]
    public sealed class WorldWeaponPickup : MonoBehaviour
    {
        private static readonly List<WorldWeaponPickup> ActivePickups = new(8);
        public static IReadOnlyList<WorldWeaponPickup> AllActive => ActivePickups;

        [Header("Weapon Asset")]
        [SerializeField] private WeaponDefinition weaponDefinition;

        [Header("Interaction")]
        [Min(0.8f)] [SerializeField] private float interactRadius = 2.6f;
        [SerializeField] private bool destroyOnCollect = true;

        [Header("Presentation")]
        [SerializeField] private Transform visualPivot;
        [SerializeField] private Material groundRingMaterial;
        [SerializeField] private float gentleBobAmplitude = 0.045f;
        [SerializeField] private float gentleBobSpeed = 2.2f;
        [SerializeField] private float slowSpinDegPerSec = 26f;

        private Vector3 baseVisualLocalPos;
        private bool collected;
        private bool visualSpawned;

        public WeaponDefinition WeaponDefinition => weaponDefinition;
        public float InteractRadius => interactRadius;
        public bool IsCollected => collected;

        public void Configure(WeaponDefinition def, float radius = 2.6f, bool destroyWhenCollected = true, Material ringMaterial = null)
        {
            weaponDefinition = def;
            interactRadius = Mathf.Max(0.8f, radius);
            destroyOnCollect = destroyWhenCollected;
            if (ringMaterial != null) groundRingMaterial = ringMaterial;
            EnsureVisualPresent();
        }

        private void OnEnable()
        {
            if (!collected && !ActivePickups.Contains(this))
            {
                ActivePickups.Add(this);
            }
            EnsureVisualPresent();
        }

        private void OnDisable()
        {
            ActivePickups.Remove(this);
        }

        private void Update()
        {
            if (collected || visualPivot == null) return;
            float bob = Mathf.Sin(Time.time * gentleBobSpeed) * gentleBobAmplitude;
            visualPivot.localPosition = baseVisualLocalPos + new Vector3(0f, bob, 0f);
            if (Mathf.Abs(slowSpinDegPerSec) > 0.01f)
            {
                visualPivot.Rotate(Vector3.up, slowSpinDegPerSec * Time.deltaTime, Space.World);
            }
        }

        public bool IsWithinRange(Vector3 worldPos)
        {
            if (collected || weaponDefinition == null) return false;
            Vector3 delta = worldPos - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= interactRadius * interactRadius;
        }

        public bool TryCollect(CharacterEquipmentController equipment)
        {
            if (collected || equipment == null || weaponDefinition == null) return false;
            if (!equipment.EquipWeapon(weaponDefinition, dropPreviousToWorld: true)) return false;

            collected = true;
            ActivePickups.Remove(this);
            DevLog.Action("Equipment", "PickupCollected", $"weapon={weaponDefinition.weaponId} by={equipment.name}");

            if (destroyOnCollect)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
            return true;
        }

        public static WorldWeaponPickup FindNearestInRange(Vector3 worldPos, float maxExtraRange = 0f)
        {
            WorldWeaponPickup best = null;
            float bestDistSq = float.MaxValue;

            for (int i = ActivePickups.Count - 1; i >= 0; i--)
            {
                WorldWeaponPickup p = ActivePickups[i];
                if (p == null || p.collected || !p.isActiveAndEnabled || p.weaponDefinition == null)
                {
                    if (p == null) ActivePickups.RemoveAt(i);
                    continue;
                }

                Vector3 delta = p.transform.position - worldPos;
                delta.y = 0f;
                float r = p.interactRadius + maxExtraRange;
                float dSq = delta.sqrMagnitude;
                if (dSq <= r * r && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = p;
                }
            }

            return best;
        }

        /// <summary>
        /// Spawns a physical dropped weapon pickup cleanly grounded in the world.
        /// </summary>
        public static WorldWeaponPickup SpawnDropped(WeaponDefinition def, Vector3 worldPos, Quaternion worldRot)
        {
            if (def == null) return null;

            GameObject go = new($"Pickup_{def.weaponId}");
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            WorldWeaponPickup pickup = go.AddComponent<WorldWeaponPickup>();
            pickup.Configure(def);
            DevLog.Action("Equipment", "PickupSpawned", $"weapon={def.weaponId} pos=({worldPos.x:F2},{worldPos.y:F2},{worldPos.z:F2})");
            return pickup;
        }

        public void EnsureVisualPresent()
        {
            if (visualSpawned) return;

            if (visualPivot == null)
            {
                Transform existing = transform.Find("WeaponVisualPivot");
                if (existing != null)
                {
                    visualPivot = existing;
                    baseVisualLocalPos = visualPivot.localPosition;
                    visualSpawned = visualPivot.childCount > 0;
                    if (visualSpawned) return;
                }
                else
                {
                    GameObject pivotGo = new("WeaponVisualPivot");
                    visualPivot = pivotGo.transform;
                    visualPivot.SetParent(transform, false);
                }
            }

            float hoverY = weaponDefinition != null ? weaponDefinition.pickupGroundHeight : 0.62f;
            Vector3 restEuler = weaponDefinition != null ? weaponDefinition.pickupRestEuler : new Vector3(162f, 25f, 14f);
            baseVisualLocalPos = new Vector3(0f, hoverY, 0f);
            visualPivot.localPosition = baseVisualLocalPos;
            visualPivot.localRotation = Quaternion.Euler(restEuler);

            if (weaponDefinition != null && weaponDefinition.equippedPrefab != null && visualPivot.childCount == 0)
            {
                GameObject meshInst = Instantiate(weaponDefinition.equippedPrefab, visualPivot, false);
                meshInst.name = weaponDefinition.equippedPrefab.name + "_PickupMesh";
                meshInst.transform.localPosition = Vector3.zero;
                meshInst.transform.localRotation = Quaternion.identity;
                meshInst.transform.localScale = Vector3.one * 1.05f;
                // Disable any physics colliders on visual mesh so player walks smoothly up to it
                Collider[] cols = meshInst.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
            }

            EnsureGroundBeaconRing();
            visualSpawned = true;
        }

        private void EnsureGroundBeaconRing()
        {
            if (transform.Find("PickupGroundRing") != null) return;
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "PickupGroundRing";
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            ring.transform.localScale = new Vector3(0.95f, 0.008f, 0.95f);

            Collider c = ring.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }

            MeshRenderer mr = ring.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (groundRingMaterial != null)
                {
                    mr.sharedMaterial = groundRingMaterial;
                }
                else if (Application.isPlaying)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                    if (sh != null)
                    {
                        Material mat = new(sh);
                        Color gold = new(0.98f, 0.84f, 0.42f, 0.55f);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", gold);
                        if (mat.HasProperty("_Color")) mat.SetColor("_Color", gold);
                        mr.sharedMaterial = mat;
                    }
                }
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }
    }
}
