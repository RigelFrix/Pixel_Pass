using System;
using UnityEngine;

namespace EtherealStar.Combat
{
    public enum WeaponHandSlot
    {
        RightHand = 0,
        LeftHand = 1
    }

    /// <summary>
    /// Reusable, entity-agnostic weapon socket &amp; equipper for any Unity Humanoid / Mixamo rigged character
    /// (X Bot sparring dummy, Niko, BaseFemale, or future humanoid fighters).
    /// Computes an anatomical palm/knuckle grip basis from Index1/Pinky1/Middle1/Thumb1 bones so weapons
    /// stay cleanly locked inside the closed fist across arbitrary animation clips, optionally curling the
    /// equipped hand's fingers in LateUpdate when idle clips have relaxed open hands.
    /// </summary>
    [DefaultExecutionOrder(150)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Combat/Humanoid Weapon Mount")]
    public sealed class HumanoidWeaponMount : MonoBehaviour
    {
        [Header("Rig Source")]
        [SerializeField] private Animator targetAnimator;

        [Header("Default Equipped Weapons")]
        [SerializeField] private GameObject initialRightWeaponPrefab;
        [SerializeField] private GameObject initialLeftWeaponPrefab;
        [SerializeField] private bool autoEquipOnStart = true;

        [Header("Anatomical Grip Alignment")]
        [Tooltip("Forward blade tilt angle past the index knuckle (degrees; ~35 deg matches natural sword grip).")]
        [Range(0f, 65f)]
        [SerializeField] private float gripForwardDipDeg = 35f;

        [Tooltip("Offset along the inner palm normal (meters in world space) to seat the handle snugly inside the fist.")]
        [Range(0f, 0.08f)]
        [SerializeField] private float palmSeatOffsetMeters = 0.028f;

        [Tooltip("World scale multiplier applied to equipped weapons (automatically compensates for parent bone scale).")]
        [Range(0.4f, 2.0f)]
        [SerializeField] private float weaponWorldScale = 1.0f;

        [SerializeField] private Vector3 rightLocalPosOffset = Vector3.zero;
        [SerializeField] private Vector3 rightLocalEulerOffset = Vector3.zero;
        [SerializeField] private Vector3 leftLocalPosOffset = Vector3.zero;
        [SerializeField] private Vector3 leftLocalEulerOffset = Vector3.zero;

        [Header("Procedural Grip Finger Curl")]
        [Tooltip("Gently curls the equipped hand's finger bones around the hilt in LateUpdate for idle/relaxed animations.")]
        [SerializeField] private bool enableGripFingerCurl = true;

        [Range(0f, 1f)]
        [SerializeField] private float gripCurlWeight = 0.85f;

        private sealed class HandBinding
        {
            public Transform HandBone;
            public Transform SocketTransform;
            public GameObject EquippedInstance;
            public GameObject SourcePrefab;
            public Transform BladeBase;
            public Transform BladeTip;
            public Transform SecondaryGrip;
            public Vector3 LocalPalmDir = Vector3.forward;
            public Vector3 LocalKnucklesDir = Vector3.right;
            public Vector3 LocalFingersDir = Vector3.up;
            public readonly Transform[] FingerJoints = new Transform[15]; // 5 fingers * 3 phalanges
        }

        private readonly HandBinding rightBinding = new();
        private readonly HandBinding leftBinding = new();
        private float secondaryLeftGripCurlWeight;
        private bool bonesResolved;

        public Animator TargetAnimator => targetAnimator;
        public Transform RightHandSocket => rightBinding.SocketTransform;
        public Transform LeftHandSocket => leftBinding.SocketTransform;
        public GameObject EquippedRightWeapon => rightBinding.EquippedInstance;
        public GameObject EquippedLeftWeapon => leftBinding.EquippedInstance;
        public bool HasAnyEquippedWeapon => rightBinding.EquippedInstance != null || leftBinding.EquippedInstance != null;

        public void ConfigureDefaults(GameObject rightWeaponPrefab, GameObject leftWeaponPrefab = null, Animator animator = null)
        {
            if (animator != null) targetAnimator = animator;
            initialRightWeaponPrefab = rightWeaponPrefab;
            initialLeftWeaponPrefab = leftWeaponPrefab;
        }

        public void SetWeaponWorldScale(float scale)
        {
            weaponWorldScale = Mathf.Clamp(scale, 0.4f, 2.0f);
        }

        private void Awake()
        {
            ResolveBonesAndSockets();
        }

        private void Start()
        {
            if (!autoEquipOnStart) return;
            if (initialRightWeaponPrefab != null && rightBinding.EquippedInstance == null)
            {
                Equip(WeaponHandSlot.RightHand, initialRightWeaponPrefab);
            }
            if (initialLeftWeaponPrefab != null && leftBinding.EquippedInstance == null)
            {
                Equip(WeaponHandSlot.LeftHand, initialLeftWeaponPrefab);
            }
        }

        private void LateUpdate()
        {
            if (!enableGripFingerCurl || gripCurlWeight <= 0.01f) return;
            if (rightBinding.EquippedInstance != null)
            {
                ApplyFingerGripCurl(rightBinding, isRightHand: true, gripCurlWeight);
            }
            if (leftBinding.EquippedInstance != null)
            {
                ApplyFingerGripCurl(leftBinding, isRightHand: false, gripCurlWeight);
            }
            else if (secondaryLeftGripCurlWeight > 0.01f && rightBinding.EquippedInstance != null)
            {
                ApplyFingerGripCurl(leftBinding, isRightHand: false, gripCurlWeight * secondaryLeftGripCurlWeight);
            }
        }

        public void SetSecondaryLeftGripCurlWeight(float weight01)
        {
            secondaryLeftGripCurlWeight = Mathf.Clamp01(weight01);
        }

        public bool ResolveBonesAndSockets(bool forceRefresh = false)
        {
            if (bonesResolved && !forceRefresh && rightBinding.HandBone != null)
            {
                return true;
            }

            if (targetAnimator == null)
            {
                targetAnimator = GetComponentInChildren<Animator>(true);
            }

            BindHand(rightBinding, isRightHand: true);
            BindHand(leftBinding, isRightHand: false);
            bonesResolved = rightBinding.HandBone != null || leftBinding.HandBone != null;
            return bonesResolved;
        }

        public GameObject Equip(WeaponHandSlot slot, GameObject weaponPrefab)
        {
            ResolveBonesAndSockets();
            HandBinding binding = slot == WeaponHandSlot.RightHand ? rightBinding : leftBinding;
            if (binding.SocketTransform == null)
            {
                Debug.LogWarning($"[HumanoidWeaponMount] Cannot equip weapon on '{name}': {slot} socket bone was not found.");
                return null;
            }

            Unequip(slot);
            if (weaponPrefab == null) return null;

            GameObject inst = Instantiate(weaponPrefab, binding.SocketTransform, false);
            inst.name = weaponPrefab.name;
            inst.transform.localPosition = slot == WeaponHandSlot.RightHand ? rightLocalPosOffset : leftLocalPosOffset;
            inst.transform.localRotation = Quaternion.Euler(slot == WeaponHandSlot.RightHand ? rightLocalEulerOffset : leftLocalEulerOffset);

            float parentScale = Mathf.Max(0.01f, Mathf.Abs(binding.SocketTransform.lossyScale.x));
            float targetScale = weaponWorldScale / parentScale;
            inst.transform.localScale = Vector3.one * targetScale;

            SetLayerRecursive(inst.transform, gameObject.layer);

            binding.EquippedInstance = inst;
            binding.SourcePrefab = weaponPrefab;
            binding.BladeBase = FindDeepChild(inst.transform, "BladeBase");
            binding.BladeTip = FindDeepChild(inst.transform, "BladeTip");
            binding.SecondaryGrip = FindDeepChild(inst.transform, "SecondaryGrip");
            return inst;
        }

        public void Unequip(WeaponHandSlot slot)
        {
            HandBinding binding = slot == WeaponHandSlot.RightHand ? rightBinding : leftBinding;
            if (binding.EquippedInstance != null)
            {
                SafeDestroy(binding.EquippedInstance);
                binding.EquippedInstance = null;
            }
            binding.SourcePrefab = null;
            binding.BladeBase = null;
            binding.BladeTip = null;
            binding.SecondaryGrip = null;
        }

        public void UnequipAll()
        {
            Unequip(WeaponHandSlot.RightHand);
            Unequip(WeaponHandSlot.LeftHand);
        }

        /// <summary>
        /// Returns world-space hilt/base and tip points of the equipped blade for combat sweep hitboxes,
        /// weapon smear trails, or sword-clash parry sparks.
        /// </summary>
        public bool TryGetWeaponBladeSegment(WeaponHandSlot slot, out Vector3 bladeBaseWS, out Vector3 bladeTipWS)
        {
            HandBinding binding = slot == WeaponHandSlot.RightHand ? rightBinding : leftBinding;
            if (binding.EquippedInstance == null)
            {
                bladeBaseWS = Vector3.zero;
                bladeTipWS = Vector3.zero;
                return false;
            }

            if (binding.BladeBase != null && binding.BladeTip != null)
            {
                bladeBaseWS = binding.BladeBase.position;
                bladeTipWS = binding.BladeTip.position;
                return true;
            }

            Transform t = binding.EquippedInstance.transform;
            bladeBaseWS = t.TransformPoint(new Vector3(0f, 0.14f, 0f));
            bladeTipWS = t.TransformPoint(new Vector3(0f, 0.95f, 0f));
            return true;
        }

        /// <summary>
        /// Returns the world-space secondary (lower hilt / pommel) grip point and blade axes for
        /// two-handed sword handling so an analytical Left-Arm IK solver can seat the off-hand
        /// palm cleanly onto the physical sword handle.
        /// </summary>
        public bool TryGetSecondaryGripWorldPose(
            WeaponHandSlot primarySlot,
            out Vector3 gripPosWS,
            out Vector3 bladeDirWS,
            out Vector3 palmDirWS)
        {
            HandBinding binding = primarySlot == WeaponHandSlot.RightHand ? rightBinding : leftBinding;
            if (binding.EquippedInstance == null)
            {
                gripPosWS = Vector3.zero;
                bladeDirWS = Vector3.up;
                palmDirWS = Vector3.forward;
                return false;
            }

            Transform t = binding.EquippedInstance.transform;
            gripPosWS = binding.SecondaryGrip != null
                ? binding.SecondaryGrip.position
                : t.TransformPoint(new Vector3(0f, -0.125f, 0f));
            bladeDirWS = t.up.normalized;
            palmDirWS = t.forward.normalized;
            return true;
        }

        private void BindHand(HandBinding binding, bool isRightHand)
        {
            HumanBodyBones handEnum = isRightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand;
            string sidePrefix = isRightHand ? "Right" : "Left";

            Transform hand = ResolveBone(handEnum, $"mixamorig:{sidePrefix}Hand", $"{sidePrefix}Hand");
            binding.HandBone = hand;
            if (hand == null) return;

            Transform index1 = ResolveBone(
                isRightHand ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal,
                $"mixamorig:{sidePrefix}HandIndex1", $"{sidePrefix}HandIndex1");
            Transform middle1 = ResolveBone(
                isRightHand ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal,
                $"mixamorig:{sidePrefix}HandMiddle1", $"{sidePrefix}HandMiddle1");
            Transform pinky1 = ResolveBone(
                isRightHand ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal,
                $"mixamorig:{sidePrefix}HandPinky1", $"{sidePrefix}HandPinky1");
            Transform thumb1 = ResolveBone(
                isRightHand ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal,
                $"mixamorig:{sidePrefix}HandThumb1", $"{sidePrefix}HandThumb1");

            CacheFingerJoints(binding, isRightHand, sidePrefix);

            string socketName = isRightHand ? "WeaponSocket_Right" : "WeaponSocket_Left";
            Transform existingSocket = hand.Find(socketName);
            if (existingSocket == null)
            {
                GameObject socketGo = new(socketName);
                existingSocket = socketGo.transform;
                existingSocket.SetParent(hand, false);
            }

            ComputeAnatomicalSocketPose(
                hand, index1, middle1, pinky1, thumb1, isRightHand,
                out Vector3 localPos, out Quaternion localRot,
                out binding.LocalPalmDir, out binding.LocalKnucklesDir, out binding.LocalFingersDir);

            existingSocket.localPosition = localPos;
            existingSocket.localRotation = localRot;
            existingSocket.localScale = Vector3.one;
            binding.SocketTransform = existingSocket;

            // Preserve any already-instantiated weapon child attached during prefab editing
            if (binding.EquippedInstance == null && existingSocket.childCount > 0)
            {
                binding.EquippedInstance = existingSocket.GetChild(0).gameObject;
                binding.BladeBase = FindDeepChild(binding.EquippedInstance.transform, "BladeBase");
                binding.BladeTip = FindDeepChild(binding.EquippedInstance.transform, "BladeTip");
                binding.SecondaryGrip = FindDeepChild(binding.EquippedInstance.transform, "SecondaryGrip");
            }
        }

        private void ComputeAnatomicalSocketPose(
            Transform hand,
            Transform index1,
            Transform middle1,
            Transform pinky1,
            Transform thumb1,
            bool isRightHand,
            out Vector3 localPos,
            out Quaternion localRot,
            out Vector3 outPalm,
            out Vector3 outKnuckles,
            out Vector3 outFingers)
        {
            if (index1 != null && middle1 != null && pinky1 != null)
            {
                Vector3 idxPos = hand.InverseTransformPoint(index1.position);
                Vector3 midPos = hand.InverseTransformPoint(middle1.position);
                Vector3 pnkPos = hand.InverseTransformPoint(pinky1.position);

                Vector3 knuckles = idxPos - pnkPos;
                if (knuckles.sqrMagnitude > 1e-6f)
                {
                    knuckles.Normalize();
                    Vector3 fingers = midPos - knuckles * Vector3.Dot(midPos, knuckles);
                    if (fingers.sqrMagnitude > 1e-6f)
                    {
                        fingers.Normalize();
                        Vector3 palm = Vector3.Cross(knuckles, fingers);
                        if (palm.sqrMagnitude > 1e-6f)
                        {
                            palm.Normalize();
                            if (thumb1 != null)
                            {
                                Vector3 thmPos = hand.InverseTransformPoint(thumb1.position);
                                if (Vector3.Dot(thmPos, palm) < 0f) palm = -palm;
                            }

                            float dipRad = gripForwardDipDeg * Mathf.Deg2Rad;
                            // Weapon local +Y points along the blade (out past the index/thumb side, tilted forward ~35 deg);
                            // weapon local +Z aligns with the inner palm normal so the sharp cutting edge lies in the chop plane!
                            Vector3 bladeAlongY = (knuckles * Mathf.Cos(dipRad) + fingers * Mathf.Sin(dipRad)).normalized;
                            Vector3 palmOrthoZ = Vector3.ProjectOnPlane(palm, bladeAlongY);
                            if (palmOrthoZ.sqrMagnitude < 1e-5f) palmOrthoZ = palm;
                            palmOrthoZ.Normalize();

                            localRot = Quaternion.LookRotation(palmOrthoZ, bladeAlongY);

                            float handWorldScale = Mathf.Max(0.01f, Mathf.Abs(hand.lossyScale.x));
                            localPos = midPos * 0.72f + palm * (palmSeatOffsetMeters / handWorldScale);
                            outPalm = palm;
                            outKnuckles = knuckles;
                            outFingers = fingers;
                            return;
                        }
                    }
                }
            }

            // Fallback socket orientation for simplified rigs without finger bones
            localPos = new Vector3(0f, 0.08f, 0.025f);
            localRot = Quaternion.Euler(isRightHand ? new Vector3(0f, 0f, -85f) : new Vector3(0f, 0f, 85f));
            outPalm = Vector3.forward;
            outKnuckles = isRightHand ? Vector3.right : Vector3.left;
            outFingers = Vector3.up;
        }

        private void CacheFingerJoints(HandBinding binding, bool isRightHand, string sidePrefix)
        {
            HumanBodyBones[] map = isRightHand
                ? new[]
                {
                    HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
                    HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
                    HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
                    HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
                    HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
                }
                : new[]
                {
                    HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
                    HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
                    HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
                    HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
                    HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
                };

            string[] names =
            {
                "Thumb1", "Thumb2", "Thumb3",
                "Index1", "Index2", "Index3",
                "Middle1", "Middle2", "Middle3",
                "Ring1", "Ring2", "Ring3",
                "Pinky1", "Pinky2", "Pinky3",
            };

            for (int i = 0; i < 15; i++)
            {
                binding.FingerJoints[i] = ResolveBone(map[i], $"mixamorig:{sidePrefix}Hand{names[i]}", $"{sidePrefix}Hand{names[i]}");
            }
        }

        private static void ApplyFingerGripCurl(HandBinding binding, bool isRightHand, float weight)
        {
            if (binding.HandBone == null) return;
            float w = Mathf.Clamp01(weight);

            // Prevent double-curling fingers when the active animation clip already closes the fist!
            // Sample intermediate phalanx flexion on Index & Middle fingers (~0-15 deg open, ~60-85 deg closed grip).
            float existingCurlDeg = 0f;
            int samples = 0;
            if (binding.FingerJoints[4] != null) { existingCurlDeg += Quaternion.Angle(Quaternion.identity, binding.FingerJoints[4].localRotation); samples++; }
            if (binding.FingerJoints[7] != null) { existingCurlDeg += Quaternion.Angle(Quaternion.identity, binding.FingerJoints[7].localRotation); samples++; }
            if (samples > 0)
            {
                existingCurlDeg /= samples;
                float autoScale = 1f - Mathf.InverseLerp(22f, 52f, existingCurlDeg);
                w *= autoScale;
                if (w <= 0.01f) return;
            }

            Vector3 handFingersWS = binding.HandBone.TransformDirection(binding.LocalFingersDir).normalized;
            Vector3 handPalmWS = binding.HandBone.TransformDirection(binding.LocalPalmDir).normalized;
            Vector3 fingerCurlAxisWS = Vector3.Cross(handFingersWS, handPalmWS);
            if (fingerCurlAxisWS.sqrMagnitude < 1e-5f) return;
            fingerCurlAxisWS.Normalize();

            // Thumb curls diagonally inward across the palm toward the pinky side
            Vector3 thumbAcrossWS = binding.HandBone.TransformDirection(-binding.LocalKnucklesDir).normalized;
            Vector3 thumbTargetWS = (handPalmWS * 0.65f + thumbAcrossWS * 0.75f).normalized;
            Vector3 thumbAxisWS = Vector3.Cross(handFingersWS, thumbTargetWS);
            if (thumbAxisWS.sqrMagnitude > 1e-5f)
            {
                thumbAxisWS.Normalize();
                ApplyWorldAxisCurl(binding.FingerJoints[0], thumbAxisWS, 28f * w);
                ApplyWorldAxisCurl(binding.FingerJoints[1], thumbAxisWS, 34f * w);
                ApplyWorldAxisCurl(binding.FingerJoints[2], thumbAxisWS, 26f * w);
            }

            // Index, Middle, Ring, Pinky curl strictly from finger-axis into palm-axis around the sword handle
            for (int f = 1; f < 5; f++)
            {
                int b = f * 3;
                float curlBoost = 1.0f + (f - 1) * 0.05f;
                ApplyWorldAxisCurl(binding.FingerJoints[b], fingerCurlAxisWS, 62f * curlBoost * w);
                ApplyWorldAxisCurl(binding.FingerJoints[b + 1], fingerCurlAxisWS, 74f * curlBoost * w);
                ApplyWorldAxisCurl(binding.FingerJoints[b + 2], fingerCurlAxisWS, 46f * curlBoost * w);
            }
        }

        private static void ApplyWorldAxisCurl(Transform joint, Vector3 worldAxis, float degrees)
        {
            if (joint == null || joint.parent == null) return;
            Vector3 parentLocalAxis = joint.parent.InverseTransformDirection(worldAxis);
            if (parentLocalAxis.sqrMagnitude < 1e-5f) return;
            joint.localRotation = Quaternion.AngleAxis(degrees, parentLocalAxis.normalized) * joint.localRotation;
        }

        private Transform ResolveBone(HumanBodyBones bone, string mixamoName, string shortName)
        {
            if (targetAnimator != null && targetAnimator.isHuman)
            {
                Transform t = targetAnimator.GetBoneTransform(bone);
                if (t != null) return t;
            }
            return FindDeepChild(transform, mixamoName) ?? FindDeepChild(transform, shortName);
        }

        private static Transform FindDeepChild(Transform parent, string exactName)
        {
            if (parent == null || string.IsNullOrEmpty(exactName)) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (string.Equals(c.name, exactName, StringComparison.OrdinalIgnoreCase))
                {
                    return c;
                }
                Transform nested = FindDeepChild(c, exactName);
                if (nested != null) return nested;
            }
            return null;
        }

        private static void SetLayerRecursive(Transform root, int layer)
        {
            if (root == null) return;
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
            {
                SetLayerRecursive(root.GetChild(i), layer);
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
