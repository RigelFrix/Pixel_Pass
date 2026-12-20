using System;
using System.Collections.Generic;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.Diagnostics;

namespace EtherealStar.Character
{
    /// <summary>
    /// Modular skinned wardrobe controller for Niko (Top, Bottom, Shoes, Cape).
    /// Binds SkinnedMeshRenderers dynamically to Niko's single live skeleton by bone name,
    /// attaches auxiliary spring bones (CapeAnchor + Cape{c}_{k}) safely, and tears down
    /// CharacterCloakPhysics synchronously before destroying cape bones on strip/swap.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Character/Wardrobe")]
    public sealed class CharacterWardrobe : MonoBehaviour
    {
        [Serializable]
        private sealed class SlotRuntimeState
        {
            public WardrobeSlot slot;
            public string equippedItemId;
            public Transform container;
            public List<GameObject> spawnedMeshes = new();
            public List<Transform> spawnedAuxBones = new();
        }

        [Header("Catalog & References")]
        [SerializeField] private CharacterWardrobeCatalog catalog;
        [SerializeField] private Transform skeletonRoot;
        [SerializeField] private Transform wardrobeMountRoot;
        [SerializeField] private CharacterCloakPhysics cloakPhysics;
        [SerializeField] private CharacterRigController rigController;

        [Header("Current Equipped State")]
        [SerializeField] private List<SlotRuntimeState> slotStates = new();

        public CharacterWardrobeCatalog Catalog
        {
            get => catalog;
            set => catalog = value;
        }

        public void Configure(
            CharacterWardrobeCatalog wardrobeCatalog,
            Transform armatureRoot,
            Transform mountRoot,
            CharacterCloakPhysics cloak,
            CharacterRigController rig)
        {
            catalog = wardrobeCatalog;
            skeletonRoot = armatureRoot;
            wardrobeMountRoot = mountRoot;
            cloakPhysics = cloak;
            rigController = rig;
            EnsureSlotStates();
        }

        public string GetEquippedId(WardrobeSlot slot)
        {
            SlotRuntimeState state = GetSlotState(slot);
            return state?.equippedItemId;
        }

        [ContextMenu("Equip Default Outfit")]
        public void EquipDefaultOutfit()
        {
            if (catalog == null)
            {
                return;
            }

            foreach (WardrobeSlot slot in Enum.GetValues(typeof(WardrobeSlot)))
            {
                Equip(slot, catalog.GetDefaultItemId(slot));
            }
        }

        [ContextMenu("Strip To Base Body")]
        public void StripToBaseBody()
        {
            foreach (WardrobeSlot slot in Enum.GetValues(typeof(WardrobeSlot)))
            {
                Unequip(slot);
            }
        }

        public void Unequip(WardrobeSlot slot)
        {
            Equip(slot, null);
        }

        public bool Equip(WardrobeSlot slot, string itemId)
        {
            AutoResolveReferences();
            EnsureSlotStates();
            SlotRuntimeState state = GetSlotState(slot);

            // CRITICAL INVARIANT: Synchronously tear down cloak simulation BEFORE destroying any cape bones.
            if (slot == WardrobeSlot.Cape && cloakPhysics != null)
            {
                cloakPhysics.ClearChains();
            }

            ClearSlotObjects(state);

            if (string.IsNullOrEmpty(itemId))
            {
                state.equippedItemId = null;
                rigController?.RefreshBoneCache();
                if (Application.isPlaying) GetComponentInParent<StylizedSkinnedSmear>()?.BindSkeleton();
                DevLog.Event("Wardrobe", "Unequip", $"slot={slot}");
                return true;
            }

            if (catalog == null)
            {
                Debug.LogWarning("[CharacterWardrobe] Catalog is unassigned.", this);
                return false;
            }

            WardrobeItem item = catalog.FindItem(slot, itemId);
            if (item == null || item.prefab == null)
            {
                Debug.LogWarning($"[CharacterWardrobe] Item '{itemId}' for slot {slot} not found in catalog.", this);
                return false;
            }

            if (skeletonRoot == null)
            {
                Debug.LogWarning("[CharacterWardrobe] SkeletonRoot is unassigned.", this);
                return false;
            }

            Dictionary<string, Transform> boneMap = BuildBoneMap(skeletonRoot);
            Transform mountParent = EnsureSlotContainer(state);

            GameObject tempInstance = Instantiate(item.prefab);
            tempInstance.name = $"__TempWardrobe_{item.id}";
            try
            {
                SkinnedMeshRenderer[] skinnedRenderers = tempInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < skinnedRenderers.Length; i++)
                {
                    SkinnedMeshRenderer srcSmr = skinnedRenderers[i];
                    Transform[] srcBones = srcSmr.bones;
                    Transform[] reboundBones = new Transform[srcBones.Length];

                    for (int b = 0; b < srcBones.Length; b++)
                    {
                        Transform srcBone = srcBones[b];
                        if (srcBone == null)
                        {
                            continue;
                        }

                        reboundBones[b] = ResolveOrAttachAuxBone(srcBone, boneMap, state);
                    }

                    Transform reboundRootBone = srcSmr.rootBone != null
                        ? ResolveOrAttachAuxBone(srcSmr.rootBone, boneMap, state)
                        : (boneMap.TryGetValue("Hips", out Transform hips) ? hips : skeletonRoot);

                    GameObject meshGo = new GameObject(srcSmr.name);
                    meshGo.layer = gameObject.layer;
                    meshGo.transform.SetParent(mountParent, false);
                    meshGo.transform.localPosition = Vector3.zero;
                    meshGo.transform.localRotation = Quaternion.identity;
                    meshGo.transform.localScale = Vector3.one;

                    SkinnedMeshRenderer dstSmr = meshGo.AddComponent<SkinnedMeshRenderer>();
                    dstSmr.sharedMesh = srcSmr.sharedMesh;
                    dstSmr.sharedMaterials = srcSmr.sharedMaterials;
                    dstSmr.bones = reboundBones;
                    dstSmr.rootBone = reboundRootBone;
                    dstSmr.localBounds = srcSmr.localBounds;
                    dstSmr.updateWhenOffscreen = true;
                    dstSmr.shadowCastingMode = srcSmr.shadowCastingMode;
                    dstSmr.receiveShadows = srcSmr.receiveShadows;

                    state.spawnedMeshes.Add(meshGo);
                }
            }
            finally
            {
                DestroySafe(tempInstance);
            }

            state.equippedItemId = item.id;
            rigController?.RefreshBoneCache();
            if (Application.isPlaying) GetComponentInParent<StylizedSkinnedSmear>()?.BindSkeleton();

            if (slot == WardrobeSlot.Cape && cloakPhysics != null)
            {
                cloakPhysics.RebuildChains(skeletonRoot);
            }

            DevLog.Event("Wardrobe", "Equip", $"slot={slot} item={item.id} meshes={state.spawnedMeshes.Count} auxBones={state.spawnedAuxBones.Count}");
            return true;
        }

        private Transform ResolveOrAttachAuxBone(
            Transform srcBone,
            Dictionary<string, Transform> boneMap,
            SlotRuntimeState state)
        {
            if (boneMap.TryGetValue(srcBone.name, out Transform existing) && existing != null)
            {
                return existing;
            }

            Transform parentTarget = skeletonRoot;
            if (srcBone.parent != null)
            {
                if (boneMap.TryGetValue(srcBone.parent.name, out Transform foundParent) && foundParent != null)
                {
                    parentTarget = foundParent;
                }
                else if (srcBone.parent.name != "Armature" && srcBone.parent.parent != null)
                {
                    parentTarget = ResolveOrAttachAuxBone(srcBone.parent, boneMap, state);
                }
            }

            GameObject auxGo = new GameObject(srcBone.name);
            Transform auxT = auxGo.transform;
            auxT.SetParent(parentTarget, false);
            auxT.localPosition = srcBone.localPosition;
            auxT.localRotation = srcBone.localRotation;
            auxT.localScale = srcBone.localScale;

            boneMap[srcBone.name] = auxT;
            state.spawnedAuxBones.Add(auxT);
            return auxT;
        }

        private void ClearSlotObjects(SlotRuntimeState state)
        {
            for (int i = 0; i < state.spawnedMeshes.Count; i++)
            {
                if (state.spawnedMeshes[i] != null)
                {
                    DestroySafe(state.spawnedMeshes[i]);
                }
            }
            state.spawnedMeshes.Clear();

            if (state.container != null)
            {
                for (int i = state.container.childCount - 1; i >= 0; i--)
                {
                    DestroySafe(state.container.GetChild(i).gameObject);
                }
            }

            // Destroy auxiliary bones bottom-up so children are removed cleanly before parents
            for (int i = state.spawnedAuxBones.Count - 1; i >= 0; i--)
            {
                Transform aux = state.spawnedAuxBones[i];
                if (aux != null)
                {
                    DestroySafe(aux.gameObject);
                }
            }
            state.spawnedAuxBones.Clear();
        }

        private Transform EnsureSlotContainer(SlotRuntimeState state)
        {
            if (state.container != null)
            {
                return state.container;
            }

            Transform root = wardrobeMountRoot != null ? wardrobeMountRoot : transform;
            string containerName = $"Slot_{state.slot}";
            Transform existing = root.Find(containerName);
            if (existing != null)
            {
                state.container = existing;
                return existing;
            }

            GameObject go = new GameObject(containerName);
            go.layer = gameObject.layer;
            go.transform.SetParent(root, false);
            state.container = go.transform;
            return state.container;
        }

        private SlotRuntimeState GetSlotState(WardrobeSlot slot)
        {
            EnsureSlotStates();
            for (int i = 0; i < slotStates.Count; i++)
            {
                if (slotStates[i].slot == slot)
                {
                    return slotStates[i];
                }
            }

            SlotRuntimeState created = new SlotRuntimeState { slot = slot };
            slotStates.Add(created);
            return created;
        }

        private void EnsureSlotStates()
        {
            foreach (WardrobeSlot slot in Enum.GetValues(typeof(WardrobeSlot)))
            {
                bool found = false;
                for (int i = 0; i < slotStates.Count; i++)
                {
                    if (slotStates[i].slot == slot)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    slotStates.Add(new SlotRuntimeState { slot = slot });
                }
            }
        }

        private void AutoResolveReferences()
        {
            if (skeletonRoot == null)
            {
                skeletonRoot = transform.Find("Armature") ?? transform;
            }
            if (wardrobeMountRoot == null)
            {
                wardrobeMountRoot = transform.Find("Wardrobe") ?? transform;
            }
            if (cloakPhysics == null)
            {
                cloakPhysics = GetComponent<CharacterCloakPhysics>();
            }
            if (rigController == null)
            {
                rigController = GetComponent<CharacterRigController>();
            }
        }

        private static Dictionary<string, Transform> BuildBoneMap(Transform root)
        {
            Dictionary<string, Transform> map = new();
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t != null && !map.ContainsKey(t.name))
                {
                    map.Add(t.name, t);
                }
            }
            return map;
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(go);
            }
            else
            {
                DestroyImmediate(go);
            }
        }
    }
}
