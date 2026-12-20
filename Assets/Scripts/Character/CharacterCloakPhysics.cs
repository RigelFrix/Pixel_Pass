using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Character
{
    /// <summary>
    /// Verlet spring-chain physics for Niko's modular Starlight Cape (Cape0_0..Cape4_3),
    /// ported directly from RigelFrix.github.io (world-niko.js makeCloak).
    /// Mutable-bone safe: ClearChains() tears down simulation synchronously before cape bones
    /// are destroyed or swapped during wardrobe changes.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Character/Cloak Physics")]
    [DefaultExecutionOrder(200)]
    public sealed class CharacterCloakPhysics : MonoBehaviour
    {
        private sealed class SpringLink
        {
            public Transform Bone;
            public Transform Child;
            public Quaternion RestLocalRotation;
            public Vector3 RestLocalPosition;
            public Vector3 RestAxis;
            public Vector3 TailWorld;
            public Vector3 PrevTailWorld;
            public int DepthIndex;
        }

        private struct BodySphereSpec
        {
            public string BoneA;
            public string BoneB;
            public float LerpT;
            public float RawRadius;
        }

        private struct ActiveSphere
        {
            public Transform BoneA;
            public Transform BoneB;
            public float LerpT;
            public float Radius;
            public Vector3 Center;
        }

        // Exact 7 body segment colliders from world-niko.js lines 1899-1907 (raw niko.glb units).
        private static readonly BodySphereSpec[] DefaultColliders =
        {
            new() { BoneA = "Spine2",     BoneB = "Spine1",    LerpT = 0.25f, RawRadius = 0.072f },
            new() { BoneA = "Spine1",     BoneB = "Spine",     LerpT = 0.40f, RawRadius = 0.070f },
            new() { BoneA = "Hips",       BoneB = "Spine",     LerpT = 0.25f, RawRadius = 0.080f },
            new() { BoneA = "LeftUpLeg",  BoneB = "LeftLeg",   LerpT = 0.42f, RawRadius = 0.058f },
            new() { BoneA = "RightUpLeg", BoneB = "RightLeg",  LerpT = 0.42f, RawRadius = 0.058f },
            new() { BoneA = "LeftLeg",    BoneB = "LeftFoot",  LerpT = 0.08f, RawRadius = 0.048f },
            new() { BoneA = "RightLeg",   BoneB = "RightFoot", LerpT = 0.08f, RawRadius = 0.048f },
        };

        [Header("Simulation Tuning (world-niko.js)")]
        [SerializeField] private bool simulate = true;
        [Range(0f, 0.98f)] [SerializeField] private float velocityDamping = 0.62f;
        [Min(0f)] [SerializeField] private float baseStiffness = 2.2f;
        [Min(0f)] [SerializeField] private float stiffnessDepthFalloff = 0.45f;
        [Min(0f)] [SerializeField] private float gravityStrength = 1.4f;
        [Min(0f)] [SerializeField] private float breezeStrength = 0.25f;
        [Min(0f)] [SerializeField] private float movementDragScale = 0.12f;

        [Header("Body Colliders")]
        [Tooltip("Scale applied to raw niko.glb collider radii (matches 2.155x baked character height).")]
        [Min(0.1f)] [SerializeField] private float colliderScale = 2.155f;
        [Min(0f)] [SerializeField] private float colliderPadding = 0.015f;

        private readonly List<List<SpringLink>> chains = new();
        private readonly List<ActiveSphere> spheres = new();

        private bool initialized;
        private float cloakGust;
        private Vector3 prevRootPos;
        private bool hasPrevRootPos;

        public int ActiveChainCount => chains.Count;

        public void AddCloakGust(float amount)
        {
            cloakGust = Mathf.Max(cloakGust, Mathf.Max(0f, amount));
        }

        public void ResetSimulation()
        {
            initialized = false;
        }

        /// <summary>
        /// Immediately clears all chain and collider references. Must be called synchronously
        /// before destroying cape bones on unequip or cape swap.
        /// </summary>
        public void ClearChains()
        {
            chains.Clear();
            spheres.Clear();
            initialized = false;
        }

        public void RebuildChains(Transform skeletonRoot)
        {
            ClearChains();
            if (skeletonRoot == null)
            {
                return;
            }

            Dictionary<string, Transform> boneMap = new();
            Transform[] all = skeletonRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t != null && !boneMap.ContainsKey(t.name))
                {
                    boneMap.Add(t.name, t);
                }
            }

            for (int col = 0; boneMap.TryGetValue($"Cape{col}_0", out _); col++)
            {
                List<SpringLink> links = new();
                for (int k = 0;
                     boneMap.TryGetValue($"Cape{col}_{k}", out Transform bone) &&
                     boneMap.TryGetValue($"Cape{col}_{k + 1}", out Transform child);
                     k++)
                {
                    if (bone == null || child == null || child.parent != bone)
                    {
                        break;
                    }

                    Vector3 restLocal = child.localPosition;
                    if (restLocal.sqrMagnitude < 1e-8f)
                    {
                        break;
                    }

                    links.Add(new SpringLink
                    {
                        Bone = bone,
                        Child = child,
                        RestLocalRotation = bone.localRotation,
                        RestLocalPosition = restLocal,
                        RestAxis = restLocal.normalized,
                        DepthIndex = k,
                    });
                }

                if (links.Count > 0)
                {
                    chains.Add(links);
                }
            }

            if (chains.Count == 0)
            {
                return;
            }

            for (int i = 0; i < DefaultColliders.Length; i++)
            {
                BodySphereSpec spec = DefaultColliders[i];
                if (!boneMap.TryGetValue(spec.BoneA, out Transform boneA) || boneA == null)
                {
                    continue;
                }

                boneMap.TryGetValue(spec.BoneB, out Transform boneB);
                spheres.Add(new ActiveSphere
                {
                    BoneA = boneA,
                    BoneB = boneB,
                    LerpT = spec.LerpT,
                    Radius = spec.RawRadius * colliderScale,
                });
            }

            initialized = false;
        }

        private void Start()
        {
            if (chains.Count == 0)
            {
                RebuildChains(transform);
            }
        }

        private void LateUpdate()
        {
            if (!simulate || chains.Count == 0)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 1e-5f)
            {
                return;
            }

            float step = Mathf.Min(dt, 1f / 30f);
            float scaleMult = transform.lossyScale.y;

            // Update gust decay and estimate horizontal motion drag
            if (cloakGust > 0.001f)
            {
                cloakGust *= Mathf.Exp(-5.2f * dt);
                if (cloakGust < 0.005f) cloakGust = 0f;
            }

            Vector3 velocity = Vector3.zero;
            Vector3 rootPos = transform.position;
            if (hasPrevRootPos)
            {
                velocity = (rootPos - prevRootPos) / Mathf.Max(dt, 1e-4f);
            }
            prevRootPos = rootPos;
            hasPrevRootPos = true;

            float time = Time.time;
            Vector3 gust = new Vector3(
                Mathf.Sin(time * 1.3f) * breezeStrength - velocity.x * movementDragScale,
                cloakGust * 2.2f,
                Mathf.Cos(time * 0.9f) * breezeStrength - velocity.z * movementDragScale);

            // Update collider centers
            for (int i = 0; i < spheres.Count; i++)
            {
                ActiveSphere s = spheres[i];
                if (s.BoneA == null)
                {
                    continue;
                }

                s.Center = s.BoneB != null
                    ? Vector3.Lerp(s.BoneA.position, s.BoneB.position, s.LerpT)
                    : s.BoneA.position;
                spheres[i] = s;
            }

            float paddingWorld = colliderPadding * colliderScale * scaleMult;

            for (int c = 0; c < chains.Count; c++)
            {
                List<SpringLink> links = chains[c];
                for (int i = 0; i < links.Count; i++)
                {
                    SpringLink link = links[i];
                    if (link.Bone == null || link.Child == null || link.Bone.parent == null)
                    {
                        ClearChains();
                        return;
                    }

                    link.Bone.localRotation = link.RestLocalRotation;

                    Vector3 head = link.Bone.position;
                    Vector3 restTail = link.Bone.TransformPoint(link.RestLocalPosition);
                    Vector3 restDir = restTail - head;
                    float length = restDir.magnitude;
                    if (length < 1e-5f)
                    {
                        continue;
                    }

                    if (!initialized)
                    {
                        link.TailWorld = restTail;
                        link.PrevTailWorld = restTail;
                    }

                    float stiffness = Mathf.Max(0.2f, baseStiffness - link.DepthIndex * stiffnessDepthFalloff) * length * 5f;
                    Vector3 next = link.TailWorld + (link.TailWorld - link.PrevTailWorld) * velocityDamping;
                    next += (restDir / length) * (stiffness * step);
                    next.y -= gravityStrength * length * 5f * step;
                    next += gust * (length * 5f * step);

                    Vector3 dir = next - head;
                    if (dir.sqrMagnitude > 1e-8f)
                    {
                        next = head + dir.normalized * length;
                    }

                    for (int sIdx = 0; sIdx < spheres.Count; sIdx++)
                    {
                        ActiveSphere sphere = spheres[sIdx];
                        if (sphere.BoneA == null)
                        {
                            continue;
                        }

                        float reach = sphere.Radius * scaleMult + paddingWorld;
                        Vector3 push = next - sphere.Center;
                        if (push.sqrMagnitude < reach * reach && push.sqrMagnitude > 1e-8f)
                        {
                            next = sphere.Center + push.normalized * reach;
                        }
                    }

                    dir = next - head;
                    if (dir.sqrMagnitude > 1e-8f)
                    {
                        next = head + dir.normalized * length;
                    }

                    link.PrevTailWorld = link.TailWorld;
                    link.TailWorld = next;

                    Vector3 targetWorldDir = (next - head).normalized;
                    Quaternion restWorldRot = link.Bone.parent.rotation * link.RestLocalRotation;
                    Vector3 restWorldDir = (restWorldRot * link.RestAxis).normalized;
                    Quaternion worldDelta = Quaternion.FromToRotation(restWorldDir, targetWorldDir);
                    link.Bone.rotation = worldDelta * restWorldRot;
                }
            }

            initialized = true;
        }
    }
}
