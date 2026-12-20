using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Character
{
    /// <summary>
    /// Root facade on Niko.prefab providing null-safe access to Niko's skeleton bones,
    /// wardrobe, cloak physics, and eye controller. Never assumes auxiliary clothing bones
    /// remain immutable across wardrobe swaps.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Character/Rig Controller")]
    public sealed class CharacterRigController : MonoBehaviour
    {
        [Header("Rig References")]
        [SerializeField] private Transform armatureRoot;
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private Transform hairTransform;
        [SerializeField] private CharacterWardrobe wardrobe;
        [SerializeField] private CharacterCloakPhysics cloakPhysics;
        [SerializeField] private CharacterEyeController eyeController;

        private readonly Dictionary<string, Transform> boneCache = new();

        public Transform ArmatureRoot => armatureRoot;
        public SkinnedMeshRenderer BodyRenderer => bodyRenderer;
        public Transform HairTransform => hairTransform;
        public CharacterWardrobe Wardrobe => wardrobe;
        public CharacterCloakPhysics CloakPhysics => cloakPhysics;
        public CharacterEyeController EyeController => eyeController;

        public void Configure(
            Transform armature,
            SkinnedMeshRenderer body,
            Transform hair,
            CharacterWardrobe characterWardrobe,
            CharacterCloakPhysics cloak,
            CharacterEyeController eyes)
        {
            armatureRoot = armature;
            bodyRenderer = body;
            hairTransform = hair;
            wardrobe = characterWardrobe;
            cloakPhysics = cloak;
            eyeController = eyes;
            RefreshBoneCache();
        }

        private void Awake()
        {
            if (armatureRoot == null)
            {
                armatureRoot = transform.Find("Armature") ?? transform;
            }
            if (wardrobe == null) wardrobe = GetComponent<CharacterWardrobe>();
            if (cloakPhysics == null) cloakPhysics = GetComponent<CharacterCloakPhysics>();
            if (eyeController == null) eyeController = GetComponent<CharacterEyeController>();
            RefreshBoneCache();
            SmoothOutlineNormals.BakeHierarchy(transform);
        }

        public void RefreshBoneCache()
        {
            boneCache.Clear();
            Transform root = armatureRoot != null ? armatureRoot : transform;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t != null && !boneCache.ContainsKey(t.name))
                {
                    boneCache.Add(t.name, t);
                }
            }
        }

        public bool TryGetBone(string boneName, out Transform bone)
        {
            if (boneCache.Count == 0)
            {
                RefreshBoneCache();
            }

            if (boneCache.TryGetValue(boneName, out bone) && bone != null)
            {
                return true;
            }

            bone = null;
            return false;
        }
    }
}
