using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Vfx
{
    public enum SmearArmSide
    {
        Both = 0,
        Right = 1,
        Left = -1,
        RightLeg = 2,
        LeftLeg = -2,
    }

    /// <summary>
    /// True per-bone skinned Quadratic-Bezier mesh smearing migrated 1:1 from RigelFrix.github.io
    /// (world-smear.js, based on Godot "Mesh smearing" by celyk).
    ///
    /// Shared across both Niko (body + clothing sleeves) and Colossus Boss:
    /// - Only arm chain bones (Hand=1.0, ForeArm=0.88, Arm=0.55, Shoulder=0.20) + upper spine twist lag behind;
    ///   torso, head, legs, and the non-swinging arm stay 100% locked with zero artifacts.
    /// - Uploads compact 4x80 RGBAFloat bone-matrix textures (mid-arc slerp 0.5 + lag pose) to
    ///   Stylized/Character Lit via per-renderer MaterialPropertyBlocks allocated in Awake().
    /// - Zero CPU/GPU upload cost when not smearing (stretchScale <= 0.001).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/VFX/Skinned Arm Smear")]
    public sealed class StylizedSkinnedSmear : MonoBehaviour
    {
        public const int MaxBones = 80;
        private const int WorldHistoryCapacity = 8;

        private static readonly int MidBoneTexId = Shader.PropertyToID("_SmearMidBoneTex");
        private static readonly int LagBoneTexId = Shader.PropertyToID("_SmearLagBoneTex");
        private static readonly int BoneArmWeightsId = Shader.PropertyToID("_SmearBoneArmWeights");
        private static readonly int SmearStretchId = Shader.PropertyToID("_SmearStretch");
        private static readonly int SmearNoiseScaleId = Shader.PropertyToID("_SmearNoiseScale");
        private static readonly int SmearNoisePowerId = Shader.PropertyToID("_SmearNoisePower");
        private static readonly int SmearSheenColorId = Shader.PropertyToID("_SmearSheenColor");

        private sealed class SkeletonBoneState
        {
            public Transform Bone;
            public string CleanName;
            public float LagWeight;
            public float LegLagWeight;
            public bool IsRightArm;
            public bool IsLeftArm;
            public bool IsRightFinger;
            public bool IsLeftFinger;
            public bool IsRightLeg;
            public bool IsLeftLeg;
            public Vector3 CurrPos;
            public Quaternion CurrRot;
            public Vector3 CurrScale;
            public Vector3 LagPos;
            public Quaternion LagRot;
            public Vector3 LagScale;
            public readonly Vector3[] WorldPosHist = new Vector3[WorldHistoryCapacity];
            public readonly Quaternion[] WorldRotHist = new Quaternion[WorldHistoryCapacity];
            public readonly Vector3[] WorldScaleHist = new Vector3[WorldHistoryCapacity];
            public Matrix4x4 CachedMidWorldMat;
            public Matrix4x4 CachedLagWorldMat;
        }

        private sealed class BoundRenderer
        {
            public SkinnedMeshRenderer Renderer;
            public Mesh OriginalMesh;
            public Mesh ClonedMesh;
            public Transform[] Bones;
            public Matrix4x4[] Bindposes;
            public float[] ArmWeightsRight;
            public float[] ArmWeightsLeft;
            public float[] ArmWeightsBoth;
            public float[] LegWeightsRight;
            public float[] LegWeightsLeft;
            public Texture2D MidTex;
            public Texture2D LagTex;
            public Color[] MidPixels;
            public Color[] LagPixels;
            public MaterialPropertyBlock Mpb;
        }

        [Header("Smear Tuning (world-smear.js)")]
        [SerializeField] private float defaultWeight = 6.8f;
        [SerializeField] private float noiseScale = 12.8f;
        [SerializeField] private float noisePower = 2.35f;
        [SerializeField] private float defaultStretch = 1.48f;
        [SerializeField] private Color sheenColor = new(0.28f, 0.09f, 0.02f, 1f);

        [Header("Continuous World-Space Arc Mode (NPC/Boss 360-720 Spins)")]
        [SerializeField] private bool useWorldSpaceArcLag = false;
        [SerializeField] private bool weldCoincidentNormals = false;
        [SerializeField] private bool lockFingersToHandLag = false;
        [SerializeField] private bool excludeJointSubmeshes = false;

        private readonly List<SkeletonBoneState> skeletonBones = new(64);
        private readonly Dictionary<Transform, int> boneToIndex = new(64);
        private readonly List<BoundRenderer> boundRenderers = new(4);
        private readonly float[] worldHistTimes = new float[WorldHistoryCapacity];

        private Transform rightHandBone;
        private Transform leftHandBone;
        private int rightHandBoneIdx = -1;
        private int leftHandBoneIdx = -1;
        private Transform rightFootBone;
        private Transform leftFootBone;
        private Vector3 lastCurrHandWS;
        private Vector3 lastLagHandWS;
        private float lastLagDistance;
        private int worldHistCount;
        private float worldHistClockSec;
        private bool isBound;
        private bool lagInitialized;
        private bool smearCurrentlyActive;

        public float LagDistance => lastLagDistance;
        public bool IsBound => isBound && boundRenderers.Count > 0;
        public bool UseWorldSpaceArcLag => useWorldSpaceArcLag;

        public Color SheenColor
        {
            get => sheenColor;
            set => sheenColor = value;
        }

        public float NoiseScale
        {
            get => noiseScale;
            set => noiseScale = Mathf.Max(0.01f, value);
        }

        public float NoisePower
        {
            get => noisePower;
            set => noisePower = Mathf.Max(0.01f, value);
        }

        public float DefaultStretch
        {
            get => defaultStretch;
            set => defaultStretch = Mathf.Max(0f, value);
        }

        public float DefaultWeight
        {
            get => defaultWeight;
            set => defaultWeight = Mathf.Max(0.1f, value);
        }

        private void Awake()
        {
            BindSkeleton();
        }

        private void OnDestroy()
        {
            ReleaseBoundResources();
        }

        public void Configure(float weight, float scale, float power, float stretch, Color sheen)
        {
            defaultWeight = Mathf.Max(0.1f, weight);
            noiseScale = Mathf.Max(0.01f, scale);
            noisePower = Mathf.Max(0.01f, power);
            defaultStretch = Mathf.Max(0f, stretch);
            sheenColor = sheen;
        }

        /// <summary>
        /// Opt-in seamless continuous 3D smear configuration for characters/bosses with 360/720 spins
        /// and multi-shell robotic hands (keeps Niko &amp; Colossus legacy defaults 100% untouched).
        /// </summary>
        public void ConfigureContinuousArcMode(
            bool enableWorldArc,
            bool weldNormals,
            bool lockFingers,
            bool excludeJoints)
        {
            bool needsRebind = isBound &&
                               (weldCoincidentNormals != weldNormals || excludeJointSubmeshes != excludeJoints);
            useWorldSpaceArcLag = enableWorldArc;
            weldCoincidentNormals = weldNormals;
            lockFingersToHandLag = lockFingers;
            excludeJointSubmeshes = excludeJoints;
            if (needsRebind)
            {
                BindSkeleton();
            }
        }

        /// <summary>
        /// Discovers all readable SkinnedMeshRenderers weighted to arm bones under this transform,
        /// bakes restPos & bone weights into UV1/UV2/UV3 on a runtime mesh clone, and prepares
        /// per-renderer 4x80 RGBAFloat bone textures & MaterialPropertyBlocks.
        /// Call again after wardrobe swaps that add or remove skinned sleeves/gloves.
        /// </summary>
        public void BindSkeleton()
        {
            ReleaseBoundResources();

            SkinnedMeshRenderer[] allSmrs = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int r = 0; r < allSmrs.Length; r++)
            {
                SkinnedMeshRenderer smr = allSmrs[r];
                if (smr == null || smr.sharedMesh == null || smr.bones == null || smr.bones.Length == 0)
                {
                    continue;
                }

                if (excludeJointSubmeshes && smr.name.IndexOf("Joint", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Keep inner dark knuckle/wrist joint balls crisp so they never spot through the smooth armor smear
                    MaterialPropertyBlock clearMpb = new();
                    smr.GetPropertyBlock(clearMpb);
                    clearMpb.SetFloat(SmearStretchId, 0f);
                    smr.SetPropertyBlock(clearMpb);
                    continue;
                }

                Mesh srcMesh = smr.sharedMesh;
                if (!srcMesh.isReadable)
                {
                    continue;
                }

                Transform[] smrBones = smr.bones;
                Matrix4x4[] bindposes = srcMesh.bindposes;
                if (bindposes == null || bindposes.Length < smrBones.Length)
                {
                    continue;
                }

                float[] wRight = new float[MaxBones];
                float[] wLeft = new float[MaxBones];
                float[] wBoth = new float[MaxBones];
                float[] wRightLeg = new float[MaxBones];
                float[] wLeftLeg = new float[MaxBones];
                bool hasAnyLimbBone = false;

                int boneCount = Mathf.Min(smrBones.Length, MaxBones);
                for (int i = 0; i < boneCount; i++)
                {
                    Transform b = smrBones[i];
                    if (b == null) continue;
                    string clean = StripMixamo(b.name);
                    float armW = ClassifyArmMaskWeight(clean, out bool isRight, out bool isLeft);
                    if (armW > 0f)
                    {
                        hasAnyLimbBone = true;
                        if (isRight) wRight[i] = armW;
                        if (isLeft) wLeft[i] = armW;
                        wBoth[i] = armW;
                    }

                    float legW = ClassifyLegMaskWeight(clean, out bool isRightLeg, out bool isLeftLeg);
                    if (legW > 0f)
                    {
                        hasAnyLimbBone = true;
                        if (isRightLeg) wRightLeg[i] = legW;
                        if (isLeftLeg) wLeftLeg[i] = legW;
                    }
                }

                // Skip meshes with zero arm or leg influence (e.g. eye decals, hair, cape)
                if (!hasAnyLimbBone)
                {
                    continue;
                }

                // Register every bone in this renderer into the shared deduplicated skeleton list
                for (int i = 0; i < smrBones.Length; i++)
                {
                    Transform b = smrBones[i];
                    if (b == null || boneToIndex.ContainsKey(b)) continue;

                    string clean = StripMixamo(b.name);
                    ClassifyArmMaskWeight(clean, out bool isRight, out bool isLeft);
                    ClassifyLegMaskWeight(clean, out bool isRightLeg, out bool isLeftLeg);
                    float lagW = ClassifyBoneLagWeight(clean);
                    float legLagW = ClassifyLegBoneLagWeight(clean);

                    int newIdx = skeletonBones.Count;
                    boneToIndex[b] = newIdx;
                    bool isRightFinger = isRight && clean.Contains("Hand") && clean != "RightHand";
                    bool isLeftFinger = isLeft && clean.Contains("Hand") && clean != "LeftHand";
                    skeletonBones.Add(new SkeletonBoneState
                    {
                        Bone = b,
                        CleanName = clean,
                        LagWeight = lagW,
                        LegLagWeight = legLagW,
                        IsRightArm = isRight,
                        IsLeftArm = isLeft,
                        IsRightFinger = isRightFinger,
                        IsLeftFinger = isLeftFinger,
                        IsRightLeg = isRightLeg,
                        IsLeftLeg = isLeftLeg,
                        CurrPos = b.localPosition,
                        CurrRot = b.localRotation,
                        CurrScale = b.localScale,
                        LagPos = b.localPosition,
                        LagRot = b.localRotation,
                        LagScale = b.localScale,
                    });

                    if (clean == "RightHand") { rightHandBone = b; rightHandBoneIdx = newIdx; }
                    else if (clean == "LeftHand") { leftHandBone = b; leftHandBoneIdx = newIdx; }
                    else if (clean == "RightFoot") rightFootBone = b;
                    else if (clean == "LeftFoot") leftFootBone = b;
                }

                // Bake bind-pose restPos + BoneWeights into TEXCOORD1/2/3 on a lightweight runtime mesh clone
                Mesh cloned = BuildSmearAnnotatedMesh(srcMesh, weldCoincidentNormals);
                smr.sharedMesh = cloned;

                Texture2D midTex = CreateBoneMatrixTexture("SmearMidBoneTex");
                Texture2D lagTex = CreateBoneMatrixTexture("SmearLagBoneTex");

                BoundRenderer br = new BoundRenderer
                {
                    Renderer = smr,
                    OriginalMesh = srcMesh,
                    ClonedMesh = cloned,
                    Bones = smrBones,
                    Bindposes = bindposes,
                    ArmWeightsRight = wRight,
                    ArmWeightsLeft = wLeft,
                    ArmWeightsBoth = wBoth,
                    LegWeightsRight = wRightLeg,
                    LegWeightsLeft = wLeftLeg,
                    MidTex = midTex,
                    LagTex = lagTex,
                    MidPixels = new Color[4 * MaxBones],
                    LagPixels = new Color[4 * MaxBones],
                    Mpb = new MaterialPropertyBlock(),
                };
                boundRenderers.Add(br);
            }

            isBound = boundRenderers.Count > 0 && skeletonBones.Count > 0;
            lagInitialized = false;
            smearCurrentlyActive = false;
            if (isBound)
            {
                ResetSmear(SmearArmSide.Both);
            }
        }

        /// <summary>
        /// Snaps lagging bone transforms to current pose (matching world-smear.js reset(side)).
        /// Pass Right or Left to cleanly cut off one arm's trail between combo hits.
        /// </summary>
        public void ResetSmear(SmearArmSide side = SmearArmSide.Both)
        {
            if (!isBound) return;

            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                if (sb.Bone == null) continue;
                if (side == SmearArmSide.Right && sb.IsLeftArm) continue;
                if (side == SmearArmSide.Left && sb.IsRightArm) continue;

                sb.CurrPos = sb.Bone.localPosition;
                sb.CurrRot = sb.Bone.localRotation;
                sb.CurrScale = sb.Bone.localScale;
                sb.LagPos = sb.CurrPos;
                sb.LagRot = sb.CurrRot;
                sb.LagScale = sb.CurrScale;
            }

            if (side == SmearArmSide.Both)
            {
                worldHistCount = 0;
                if (smearCurrentlyActive || !lagInitialized)
                {
                    for (int r = 0; r < boundRenderers.Count; r++)
                    {
                        BoundRenderer br = boundRenderers[r];
                        if (br.Renderer == null) continue;
                        br.Mpb.SetFloat(SmearStretchId, 0f);
                        br.Renderer.SetPropertyBlock(br.Mpb);
                    }
                    smearCurrentlyActive = false;
                }
                lastLagDistance = 0f;
            }

            lagInitialized = true;
        }

        /// <summary>
        /// Seamless world-space curved-arc smear for fast 360/720-degree spins.
        /// Records a zero-GC 8-frame history of true world-space bone poses (capturing Hips/root spin
        /// with 0.0 deg direction error!), samples exact curved (tMid, tLag) poses clamped to
        /// <paramref name="maxArcAngleDeg"/> (or locked to an external sword <paramref name="syncedLagSecOverride"/>),
        /// and optionally locks all finger bones rigidly to the hand's world lag delta so the entire
        /// forearm, hand, and equipped sword sweep as one continuous seamless 3D anime smear.
        /// </summary>
        public void StepWorldSpaceArcLag(
            float dt,
            float stretchScale,
            SmearArmSide armSide,
            float trailWindowSec,
            float maxArcAngleDeg,
            float? syncedLagSecOverride = null)
        {
            if (!isBound)
            {
                BindSkeleton();
                if (!isBound) return;
            }

            if (stretchScale <= 0.001f)
            {
                ResetSmear(SmearArmSide.Both);
                return;
            }

            float safeDt = Mathf.Max(0f, dt);
            worldHistClockSec += safeDt;

            // 1. Push current world-space pose snapshot into zero-GC circular history buffer
            if (worldHistCount < WorldHistoryCapacity)
            {
                int slot = worldHistCount++;
                worldHistTimes[slot] = worldHistClockSec;
                for (int i = 0; i < skeletonBones.Count; i++)
                {
                    SkeletonBoneState sb = skeletonBones[i];
                    if (sb.Bone == null) continue;
                    sb.WorldPosHist[slot] = sb.Bone.position;
                    sb.WorldRotHist[slot] = sb.Bone.rotation;
                    sb.WorldScaleHist[slot] = sb.Bone.lossyScale;
                }
            }
            else
            {
                for (int s = 1; s < WorldHistoryCapacity; s++)
                {
                    worldHistTimes[s - 1] = worldHistTimes[s];
                }
                worldHistTimes[WorldHistoryCapacity - 1] = worldHistClockSec;
                for (int i = 0; i < skeletonBones.Count; i++)
                {
                    SkeletonBoneState sb = skeletonBones[i];
                    if (sb.Bone == null) continue;
                    for (int s = 1; s < WorldHistoryCapacity; s++)
                    {
                        sb.WorldPosHist[s - 1] = sb.WorldPosHist[s];
                        sb.WorldRotHist[s - 1] = sb.WorldRotHist[s];
                        sb.WorldScaleHist[s - 1] = sb.WorldScaleHist[s];
                    }
                    sb.WorldPosHist[WorldHistoryCapacity - 1] = sb.Bone.position;
                    sb.WorldRotHist[WorldHistoryCapacity - 1] = sb.Bone.rotation;
                    sb.WorldScaleHist[WorldHistoryCapacity - 1] = sb.Bone.lossyScale;
                }
            }

            if (worldHistCount < 2)
            {
                // First frame of burst: prime cleanly with 0 stretch so wind-up stillness never pops
                for (int r = 0; r < boundRenderers.Count; r++)
                {
                    BoundRenderer br = boundRenderers[r];
                    if (br.Renderer == null) continue;
                    br.Mpb.SetFloat(SmearStretchId, 0f);
                    br.Renderer.SetPropertyBlock(br.Mpb);
                }
                smearCurrentlyActive = true;
                lagInitialized = true;
                return;
            }

            // 2. Determine synchronized (tMid, tLag) along the true curved world-space trajectory
            float oldestT = worldHistTimes[0];
            float tLag;
            if (syncedLagSecOverride.HasValue)
            {
                tLag = Mathf.Max(oldestT, worldHistClockSec - Mathf.Max(0.004f, syncedLagSecOverride.Value));
            }
            else
            {
                float maxWin = Mathf.Max(0.02f, trailWindowSec);
                tLag = Mathf.Max(oldestT, worldHistClockSec - maxWin);
                int refIdx = armSide == SmearArmSide.Left
                    ? (leftHandBoneIdx >= 0 ? leftHandBoneIdx : rightHandBoneIdx)
                    : (rightHandBoneIdx >= 0 ? rightHandBoneIdx : leftHandBoneIdx);
                if (refIdx >= 0 && maxArcAngleDeg > 1f)
                {
                    SkeletonBoneState refBone = skeletonBones[refIdx];
                    float accumDeg = 0f;
                    for (int s = worldHistCount - 1; s > 0; s--)
                    {
                        float stepDeg = Quaternion.Angle(refBone.WorldRotHist[s], refBone.WorldRotHist[s - 1]);
                        if (accumDeg + stepDeg >= maxArcAngleDeg && stepDeg > 1e-3f)
                        {
                            float frac = Mathf.Clamp01((maxArcAngleDeg - accumDeg) / stepDeg);
                            float tCut = worldHistTimes[s] - frac * (worldHistTimes[s] - worldHistTimes[s - 1]);
                            if (tCut > tLag) tLag = tCut;
                            break;
                        }
                        accumDeg += stepDeg;
                    }
                }
            }
            float tMid = 0.5f * (worldHistClockSec + tLag);

            // 3. Precompute rigid RightHand / LeftHand world-space lag deltas so fingers move cohesively
            Matrix4x4 rightMidDelta = Matrix4x4.identity;
            Matrix4x4 rightLagDelta = Matrix4x4.identity;
            if (rightHandBoneIdx >= 0 && skeletonBones[rightHandBoneIdx].Bone != null)
            {
                SkeletonBoneState rh = skeletonBones[rightHandBoneIdx];
                Matrix4x4 currInv = rh.Bone.localToWorldMatrix.inverse;
                Matrix4x4 midM = SampleBoneWorldMatrixAtTime(rh, tMid);
                Matrix4x4 lagM = SampleBoneWorldMatrixAtTime(rh, tLag);
                rightMidDelta = midM * currInv;
                rightLagDelta = lagM * currInv;
                if (armSide != SmearArmSide.Left)
                {
                    lastCurrHandWS = rh.Bone.position;
                    lastLagHandWS = lagM.GetColumn(3);
                    lastLagDistance = Vector3.Distance(lastCurrHandWS, lastLagHandWS);
                }
            }

            Matrix4x4 leftMidDelta = Matrix4x4.identity;
            Matrix4x4 leftLagDelta = Matrix4x4.identity;
            if (leftHandBoneIdx >= 0 && skeletonBones[leftHandBoneIdx].Bone != null)
            {
                SkeletonBoneState lh = skeletonBones[leftHandBoneIdx];
                Matrix4x4 currInv = lh.Bone.localToWorldMatrix.inverse;
                Matrix4x4 midM = SampleBoneWorldMatrixAtTime(lh, tMid);
                Matrix4x4 lagM = SampleBoneWorldMatrixAtTime(lh, tLag);
                leftMidDelta = midM * currInv;
                leftLagDelta = lagM * currInv;
                if (armSide == SmearArmSide.Left)
                {
                    lastCurrHandWS = lh.Bone.position;
                    lastLagHandWS = lagM.GetColumn(3);
                    lastLagDistance = Vector3.Distance(lastCurrHandWS, lastLagHandWS);
                }
            }

            bool smearRight = armSide == SmearArmSide.Right || armSide == SmearArmSide.Both;
            bool smearLeft = armSide == SmearArmSide.Left || armSide == SmearArmSide.Both;

            // 4. Evaluate world-space Mid & Lag matrices for every skeleton bone (zero Transform mutations!)
            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                if (sb.Bone == null) continue;
                Matrix4x4 currMat = sb.Bone.localToWorldMatrix;

                bool activeRight = smearRight && sb.IsRightArm;
                bool activeLeft = smearLeft && sb.IsLeftArm;
                if (!activeRight && !activeLeft)
                {
                    sb.CachedMidWorldMat = currMat;
                    sb.CachedLagWorldMat = currMat;
                }
                else if (lockFingersToHandLag && activeRight && sb.IsRightFinger)
                {
                    sb.CachedMidWorldMat = rightMidDelta * currMat;
                    sb.CachedLagWorldMat = rightLagDelta * currMat;
                }
                else if (lockFingersToHandLag && activeLeft && sb.IsLeftFinger)
                {
                    sb.CachedMidWorldMat = leftMidDelta * currMat;
                    sb.CachedLagWorldMat = leftLagDelta * currMat;
                }
                else
                {
                    sb.CachedMidWorldMat = SampleBoneWorldMatrixAtTime(sb, tMid);
                    sb.CachedLagWorldMat = SampleBoneWorldMatrixAtTime(sb, tLag);
                }
            }

            // 5. Upload MidTex & LagTex and smear uniforms to each bound SkinnedMeshRenderer
            float finalStretch = defaultStretch * stretchScale;
            for (int r = 0; r < boundRenderers.Count; r++)
            {
                BoundRenderer br = boundRenderers[r];
                if (br.Renderer == null) continue;

                WriteCachedWorldBoneMatrices(br, useLag: false, br.MidPixels, br.MidTex);
                WriteCachedWorldBoneMatrices(br, useLag: true, br.LagPixels, br.LagTex);

                float[] weights = armSide switch
                {
                    SmearArmSide.Right => br.ArmWeightsRight,
                    SmearArmSide.Left => br.ArmWeightsLeft,
                    SmearArmSide.RightLeg => br.LegWeightsRight,
                    SmearArmSide.LeftLeg => br.LegWeightsLeft,
                    _ => br.ArmWeightsBoth,
                };

                br.Mpb.SetTexture(MidBoneTexId, br.MidTex);
                br.Mpb.SetTexture(LagBoneTexId, br.LagTex);
                br.Mpb.SetFloatArray(BoneArmWeightsId, weights);
                br.Mpb.SetFloat(SmearStretchId, finalStretch);
                br.Mpb.SetFloat(SmearNoiseScaleId, noiseScale);
                br.Mpb.SetFloat(SmearNoisePowerId, noisePower);
                br.Mpb.SetColor(SmearSheenColorId, sheenColor);
                br.Renderer.SetPropertyBlock(br.Mpb);
            }

            smearCurrentlyActive = true;
            lagInitialized = true;
        }

        private Matrix4x4 SampleBoneWorldMatrixAtTime(SkeletonBoneState sb, float targetTime)
        {
            if (worldHistCount <= 1 || targetTime <= worldHistTimes[0])
            {
                return Matrix4x4.TRS(sb.WorldPosHist[0], sb.WorldRotHist[0], sb.WorldScaleHist[0]);
            }
            int last = worldHistCount - 1;
            if (targetTime >= worldHistTimes[last])
            {
                return Matrix4x4.TRS(sb.WorldPosHist[last], sb.WorldRotHist[last], sb.WorldScaleHist[last]);
            }
            for (int s = 0; s < last; s++)
            {
                float t0 = worldHistTimes[s];
                float t1 = worldHistTimes[s + 1];
                if (targetTime >= t0 && targetTime <= t1)
                {
                    float u = (targetTime - t0) / Mathf.Max(1e-5f, t1 - t0);
                    Vector3 p = Vector3.Lerp(sb.WorldPosHist[s], sb.WorldPosHist[s + 1], u);
                    Quaternion q = Quaternion.Slerp(sb.WorldRotHist[s], sb.WorldRotHist[s + 1], u);
                    Vector3 sc = Vector3.Lerp(sb.WorldScaleHist[s], sb.WorldScaleHist[s + 1], u);
                    return Matrix4x4.TRS(p, q, sc);
                }
            }
            return Matrix4x4.TRS(sb.WorldPosHist[last], sb.WorldRotHist[last], sb.WorldScaleHist[last]);
        }

        private void WriteCachedWorldBoneMatrices(BoundRenderer br, bool useLag, Color[] pixels, Texture2D tex)
        {
            int count = Mathf.Min(br.Bones.Length, MaxBones);
            for (int i = 0; i < count; i++)
            {
                Transform b = br.Bones[i];
                Matrix4x4 worldM = Matrix4x4.identity;
                if (b != null)
                {
                    if (boneToIndex.TryGetValue(b, out int sIdx))
                    {
                        SkeletonBoneState sb = skeletonBones[sIdx];
                        worldM = useLag ? sb.CachedLagWorldMat : sb.CachedMidWorldMat;
                    }
                    else
                    {
                        worldM = b.localToWorldMatrix;
                    }
                }
                Matrix4x4 m = worldM * br.Bindposes[i];
                int rowBase = i * 4;
                pixels[rowBase + 0] = new Color(m.m00, m.m01, m.m02, m.m03);
                pixels[rowBase + 1] = new Color(m.m10, m.m11, m.m12, m.m13);
                pixels[rowBase + 2] = new Color(m.m20, m.m21, m.m22, m.m23);
                pixels[rowBase + 3] = new Color(m.m30, m.m31, m.m32, m.m33);
            }
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        /// <summary>
        /// Advances per-bone rotational lag and uploads mid-arc (slerp 0.5) & lag bone textures
        /// to Stylized/Character Lit (exact 1:1 port of world-smear.js stepLag).
        /// </summary>
        public void StepLag(float dt, float weightOverride = -1f, float stretchScale = 1.0f, SmearArmSide armSide = SmearArmSide.Both)
        {
            if (!isBound)
            {
                BindSkeleton();
                if (!isBound) return;
            }

            if (stretchScale <= 0.001f)
            {
                ResetSmear(SmearArmSide.Both);
                return;
            }

            if (!lagInitialized)
            {
                ResetSmear(SmearArmSide.Both);
            }

            float baseWeight = weightOverride > 0f ? weightOverride : defaultWeight;
            float safeDt = Mathf.Max(dt, 0f);
            bool legMode = armSide == SmearArmSide.RightLeg || armSide == SmearArmSide.LeftLeg;

            // 1. Capture current local pose and damp lagging pose per bone
            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                if (sb.Bone == null) continue;

                sb.CurrPos = sb.Bone.localPosition;
                sb.CurrRot = sb.Bone.localRotation;
                sb.CurrScale = sb.Bone.localScale;

                float activeLagW = legMode ? sb.LegLagWeight : sb.LagWeight;
                bool isIgnoredLimb = legMode
                    ? ((armSide == SmearArmSide.RightLeg && sb.IsLeftLeg) || (armSide == SmearArmSide.LeftLeg && sb.IsRightLeg))
                    : ((armSide == SmearArmSide.Right && sb.IsLeftArm) || (armSide == SmearArmSide.Left && sb.IsRightArm));

                if (activeLagW <= 0f || safeDt <= 0f || isIgnoredLimb)
                {
                    sb.LagPos = sb.CurrPos;
                    sb.LagRot = sb.CurrRot;
                    sb.LagScale = sb.CurrScale;
                }
                else
                {
                    float alpha = 1f - Mathf.Exp(-(baseWeight * activeLagW) * safeDt);
                    sb.LagPos = Vector3.Lerp(sb.LagPos, sb.CurrPos, alpha);
                    sb.LagRot = Quaternion.Slerp(sb.LagRot, sb.CurrRot, alpha);
                    sb.LagScale = Vector3.Lerp(sb.LagScale, sb.CurrScale, alpha);
                }
            }

            Transform activeEnd = armSide == SmearArmSide.RightLeg
                ? (rightFootBone != null ? rightFootBone : rightHandBone)
                : (armSide == SmearArmSide.LeftLeg
                    ? (leftFootBone != null ? leftFootBone : leftHandBone)
                    : (armSide == SmearArmSide.Left
                        ? (leftHandBone != null ? leftHandBone : rightHandBone)
                        : (rightHandBone != null ? rightHandBone : leftHandBone)));

            if (activeEnd != null)
            {
                lastCurrHandWS = activeEnd.position;
            }

            // 2. Temporarily apply LAG pose -> snapshot world skinning matrices into lagTex
            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                float activeLagW = legMode ? sb.LegLagWeight : sb.LagWeight;
                if (sb.Bone == null || activeLagW <= 0f) continue;
                sb.Bone.SetLocalPositionAndRotation(sb.LagPos, sb.LagRot);
                sb.Bone.localScale = sb.LagScale;
            }
            for (int r = 0; r < boundRenderers.Count; r++)
            {
                WriteBoneMatrices(boundRenderers[r], boundRenderers[r].LagPixels, boundRenderers[r].LagTex);
            }
            if (activeEnd != null)
            {
                lastLagHandWS = activeEnd.position;
                lastLagDistance = Vector3.Distance(lastCurrHandWS, lastLagHandWS);
            }

            // 3. Temporarily apply MID-ARC pose (slerp 0.5) -> snapshot into midTex
            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                float activeLagW = legMode ? sb.LegLagWeight : sb.LagWeight;
                if (sb.Bone == null || activeLagW <= 0f) continue;
                sb.Bone.SetLocalPositionAndRotation(
                    Vector3.Lerp(sb.LagPos, sb.CurrPos, 0.5f),
                    Quaternion.Slerp(sb.LagRot, sb.CurrRot, 0.5f));
                sb.Bone.localScale = Vector3.Lerp(sb.LagScale, sb.CurrScale, 0.5f);
            }
            for (int r = 0; r < boundRenderers.Count; r++)
            {
                WriteBoneMatrices(boundRenderers[r], boundRenderers[r].MidPixels, boundRenderers[r].MidTex);
            }

            // 4. Restore exact CURRENT pose immediately so gameplay/hitboxes/rendering stay untouched
            for (int i = 0; i < skeletonBones.Count; i++)
            {
                SkeletonBoneState sb = skeletonBones[i];
                float activeLagW = legMode ? sb.LegLagWeight : sb.LagWeight;
                if (sb.Bone == null || activeLagW <= 0f) continue;
                sb.Bone.SetLocalPositionAndRotation(sb.CurrPos, sb.CurrRot);
                sb.Bone.localScale = sb.CurrScale;
            }

            // 5. Push textures & uniforms to MaterialPropertyBlock per bound renderer
            float finalStretch = defaultStretch * stretchScale;
            for (int r = 0; r < boundRenderers.Count; r++)
            {
                BoundRenderer br = boundRenderers[r];
                if (br.Renderer == null) continue;

                float[] weights = armSide switch
                {
                    SmearArmSide.Right => br.ArmWeightsRight,
                    SmearArmSide.Left => br.ArmWeightsLeft,
                    SmearArmSide.RightLeg => br.LegWeightsRight,
                    SmearArmSide.LeftLeg => br.LegWeightsLeft,
                    _ => br.ArmWeightsBoth,
                };

                br.Mpb.SetTexture(MidBoneTexId, br.MidTex);
                br.Mpb.SetTexture(LagBoneTexId, br.LagTex);
                br.Mpb.SetFloatArray(BoneArmWeightsId, weights);
                br.Mpb.SetFloat(SmearStretchId, finalStretch);
                br.Mpb.SetFloat(SmearNoiseScaleId, noiseScale);
                br.Mpb.SetFloat(SmearNoisePowerId, noisePower);
                br.Mpb.SetColor(SmearSheenColorId, sheenColor);
                br.Renderer.SetPropertyBlock(br.Mpb);
            }

            smearCurrentlyActive = true;
        }

        public bool TryGetHandMotion(out Vector3 currPos, out Vector3 lagPos, out Vector3 wakeDir, out float distance)
        {
            currPos = lastCurrHandWS;
            lagPos = lastLagHandWS;
            Vector3 wake = lagPos - currPos;
            distance = wake.magnitude;
            wakeDir = distance > 1e-4f ? wake / distance : Vector3.forward;
            return distance > 1e-4f;
        }

        private static void WriteBoneMatrices(BoundRenderer br, Color[] pixels, Texture2D tex)
        {
            int count = Mathf.Min(br.Bones.Length, MaxBones);
            for (int i = 0; i < count; i++)
            {
                Transform b = br.Bones[i];
                Matrix4x4 m = b != null ? (b.localToWorldMatrix * br.Bindposes[i]) : Matrix4x4.identity;
                int rowBase = i * 4;
                pixels[rowBase + 0] = new Color(m.m00, m.m01, m.m02, m.m03);
                pixels[rowBase + 1] = new Color(m.m10, m.m11, m.m12, m.m13);
                pixels[rowBase + 2] = new Color(m.m20, m.m21, m.m22, m.m23);
                pixels[rowBase + 3] = new Color(m.m30, m.m31, m.m32, m.m33);
            }
            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static Mesh BuildSmearAnnotatedMesh(Mesh src, bool weldNormals = false)
        {
            Mesh copy = Instantiate(src);
            copy.name = src.name + "_SmearRuntime";

            Vector3[] verts = src.vertices;
            BoneWeight[] bws = src.boneWeights;
            int n = verts.Length;

            if (weldNormals)
            {
                Vector3[] normals = src.normals;
                if (normals != null && normals.Length == n)
                {
                    Dictionary<Vector3Int, Vector3> welded = new(n);
                    for (int i = 0; i < n; i++)
                    {
                        Vector3Int key = new(
                            Mathf.RoundToInt(verts[i].x * 2000f),
                            Mathf.RoundToInt(verts[i].y * 2000f),
                            Mathf.RoundToInt(verts[i].z * 2000f));
                        if (welded.TryGetValue(key, out Vector3 acc)) welded[key] = acc + normals[i];
                        else welded[key] = normals[i];
                    }

                    Vector3[] smoothNormals = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        Vector3Int key = new(
                            Mathf.RoundToInt(verts[i].x * 2000f),
                            Mathf.RoundToInt(verts[i].y * 2000f),
                            Mathf.RoundToInt(verts[i].z * 2000f));
                        Vector3 sum = welded[key];
                        smoothNormals[i] = sum.sqrMagnitude > 1e-6f ? sum.normalized : normals[i];
                    }
                    copy.normals = smoothNormals;
                }
            }

            List<Vector4> uv1 = new List<Vector4>(n);
            List<Vector4> uv2 = new List<Vector4>(n);
            List<Vector4> uv3 = new List<Vector4>(n);

            bool hasWeights = bws != null && bws.Length == n;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = verts[i];
                uv1.Add(new Vector4(v.x, v.y, v.z, 1f));
                if (hasWeights)
                {
                    BoneWeight bw = bws[i];
                    uv2.Add(new Vector4(bw.boneIndex0, bw.boneIndex1, bw.boneIndex2, bw.boneIndex3));
                    uv3.Add(new Vector4(bw.weight0, bw.weight1, bw.weight2, bw.weight3));
                }
                else
                {
                    uv2.Add(Vector4.zero);
                    uv3.Add(Vector4.zero);
                }
            }

            copy.SetUVs(1, uv1);
            copy.SetUVs(2, uv2);
            copy.SetUVs(3, uv3);
            return copy;
        }

        private static Texture2D CreateBoneMatrixTexture(string name)
        {
            Texture2D tex = new Texture2D(4, MaxBones, TextureFormat.RGBAFloat, mipChain: false, linear: true)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
            };
            return tex;
        }

        private void ReleaseBoundResources()
        {
            for (int i = 0; i < boundRenderers.Count; i++)
            {
                BoundRenderer br = boundRenderers[i];
                if (br.Renderer != null && br.OriginalMesh != null && br.Renderer.sharedMesh == br.ClonedMesh)
                {
                    br.Renderer.sharedMesh = br.OriginalMesh;
                }
                if (br.ClonedMesh != null) DestroySafe(br.ClonedMesh);
                if (br.MidTex != null) DestroySafe(br.MidTex);
                if (br.LagTex != null) DestroySafe(br.LagTex);
            }
            boundRenderers.Clear();
            skeletonBones.Clear();
            boneToIndex.Clear();
            rightHandBone = null;
            leftHandBone = null;
            rightHandBoneIdx = -1;
            leftHandBoneIdx = -1;
            rightFootBone = null;
            leftFootBone = null;
            worldHistCount = 0;
            isBound = false;
            lagInitialized = false;
            smearCurrentlyActive = false;
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        public static float ClassifyArmMaskWeight(string cleanBoneName, out bool isRight, out bool isLeft)
        {
            isRight = cleanBoneName.StartsWith("Right");
            isLeft = cleanBoneName.StartsWith("Left");
            if (!isRight && !isLeft) return 0f;

            // Exact world-smear.js lines 297-302
            if (cleanBoneName.Contains("Hand")) return 1.00f;
            if (cleanBoneName.Contains("ForeArm")) return 0.88f;
            if (cleanBoneName.Contains("Arm")) return 0.55f;
            if (cleanBoneName.Contains("Shoulder")) return 0.20f;
            return 0f;
        }

        public static float ClassifyBoneLagWeight(string cleanBoneName)
        {
            // Exact world-smear.js lines 314-320: only arm chain + upper spine twist lag behind
            if (cleanBoneName == "Spine1" || cleanBoneName == "Spine2") return 1.85f;
            float armW = ClassifyArmMaskWeight(cleanBoneName, out _, out _);
            return armW > 0f ? 1.0f : 0f;
        }

        public static float ClassifyLegMaskWeight(string cleanBoneName, out bool isRight, out bool isLeft)
        {
            isRight = cleanBoneName.StartsWith("Right");
            isLeft = cleanBoneName.StartsWith("Left");
            if (!isRight && !isLeft) return 0f;

            // Focus leg smear on the whipping distal foot/shin so shorts & upper thigh stay razor-crisp (no fleshy blob)
            if (cleanBoneName.Contains("Toe") || cleanBoneName.Contains("Foot")) return 1.00f;
            if (cleanBoneName.EndsWith("Leg") && !cleanBoneName.Contains("UpLeg")) return 0.68f;
            if (cleanBoneName.Contains("UpLeg")) return 0.14f;
            return 0f;
        }

        public static float ClassifyLegBoneLagWeight(string cleanBoneName)
        {
            // Never lag Hips during a 360-deg aerial spin — only the kicking leg's own joint swing should smear!
            float legW = ClassifyLegMaskWeight(cleanBoneName, out _, out _);
            return legW > 0f ? 1.0f : 0f;
        }

        private static string StripMixamo(string name)
        {
            if (name.StartsWith("mixamorig:")) return name.Substring(10);
            if (name.StartsWith("mixamorig1:")) return name.Substring(11);
            if (name.StartsWith("mixamorig2:")) return name.Substring(11);
            return name;
        }
    }
}
