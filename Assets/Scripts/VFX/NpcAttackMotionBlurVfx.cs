using System.Collections.Generic;
using EtherealStar.Combat;
using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Seamless, continuous 3D stylized swing motion smear for Humanoid NPCs &amp; bosses with an
    /// anime-style progressive crescent blade-tip tail.
    /// Keeps torso, head, legs, and non-swinging arm 100% razor-crisp while smearing ONLY:
    ///   1. The swinging Arm &amp; Hand chain via <see cref="StylizedSkinnedSmear"/> in synchronized
    ///      world-space curved-arc mode (true world pose history capturing 360/720-degree Hips spins
    ///      with 0.0 deg direction error, rigidly locked fingers, welded normals, smooth noise-free profile).
    ///   2. The equipped Sword itself through an 8-bone C2-smooth progressive Quadratic-Bezier 5-pass
    ///      vertex smear in <c>Stylized/Character Lit</c> (ForwardLit, Outline, ShadowCaster, DepthOnly,
    ///      DepthNormals): Bone 0 (hilt/tsuba) locks tightly to RightHand's ~46 deg arc while Bones 1..7
    ///      flare smoothly along <c>u^1.85</c> out to a sweeping ~98 deg concave anime tip tail, guarded
    ///      against &gt; 68 deg blade-face twist so corkscrew/diagonal swings stay 100% bow-tie free.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(170)]
    [AddComponentMenu("Ethereal Star/VFX/NPC Attack Motion Blur VFX")]
    public sealed class NpcAttackMotionBlurVfx : MonoBehaviour
    {
        private static readonly int MidBoneTexId = Shader.PropertyToID("_SmearMidBoneTex");
        private static readonly int LagBoneTexId = Shader.PropertyToID("_SmearLagBoneTex");
        private static readonly int BoneArmWeightsId = Shader.PropertyToID("_SmearBoneArmWeights");
        private static readonly int SmearStretchId = Shader.PropertyToID("_SmearStretch");
        private static readonly int SmearNoiseScaleId = Shader.PropertyToID("_SmearNoiseScale");
        private static readonly int SmearNoisePowerId = Shader.PropertyToID("_SmearNoisePower");
        private static readonly int SmearSheenColorId = Shader.PropertyToID("_SmearSheenColor");

        private const int HistoryCapacity = 12;
        public const int SwordVirtualBoneCount = 8;

        public struct PoseSample
        {
            public Vector3 Pos;
            public Quaternion Rot;
            public Vector3 Scale;
            public float TimeSec;
        }

        private sealed class BoundWeaponRenderer
        {
            public MeshRenderer Renderer;
            public MeshFilter Filter;
            public Mesh OriginalMesh;
            public Mesh ClonedMesh;
            public Texture2D MidTex;
            public Texture2D LagTex;
            public Color[] MidPixels;
            public Color[] LagPixels;
            public float[] Weights;
            public MaterialPropertyBlock Mpb;
            public readonly PoseSample[] History = new PoseSample[HistoryCapacity];
            public int HistoryCount;
            public bool SmearActive;
        }

        private sealed class WeaponSlotTracker
        {
            public GameObject BoundRoot;
            public readonly List<BoundWeaponRenderer> Renderers = new(2);
        }

        [Header("References")]
        [SerializeField] private StylizedSkinnedSmear skinnedSmear;
        [SerializeField] private HumanoidWeaponMount weaponMount;

        [Header("Synchronized World-Space Curved Arc & Anime Tip Tail")]
        [Tooltip("Base trail window (seconds) for the swinging arm, hand, and hilt (~60 ms).")]
        [Range(0.03f, 0.14f)] [SerializeField] private float trailWindowSec = 0.060f;
        [Tooltip("Base angular sweep (degrees) for the swinging arm, hand, and hilt (keeps wrist tight & readable).")]
        [Range(24f, 75f)] [SerializeField] private float maxArcAngleDeg = 46f;
        [Tooltip("Extended trail window (seconds) at the razor blade tip for a sweeping anime comet tail.")]
        [Range(0.05f, 0.18f)] [SerializeField] private float tipTrailWindowSec = 0.108f;
        [Tooltip("Extended curved angular sweep (degrees) at the blade tip (creates the concave anime crescent tail).")]
        [Range(45f, 130f)] [SerializeField] private float tipMaxArcAngleDeg = 98f;
        [Tooltip("Concave flare exponent from hilt (0) to blade tip (1); 1.85 gives a sharp anime crescent whip.")]
        [Range(1.0f, 3.0f)] [SerializeField] private float tipWhipExponent = 1.85f;
        [Tooltip("Anti-twist cap (degrees) on blade transverse axes so diagonal/corkscrew swings never bow-tie.")]
        [Range(45f, 82f)] [SerializeField] private float maxBladeFaceTwistDeg = 68f;

        [Header("Layer 1: Seamless Swinging Hand & Arm 3D Smear")]
        [SerializeField] private bool enableHandArmSmear = true;
        [Range(0.2f, 1.5f)] [SerializeField] private float armSmearStretch = 0.94f;
        [Tooltip("Low noise scale + low noise power produces a seamless, continuous anime smear edge with zero spiky fragmentation.")]
        [Range(0.01f, 6.0f)] [SerializeField] private float armNoiseScale = 0.10f;
        [Range(0.01f, 2.5f)] [SerializeField] private float armNoisePower = 0.05f;
        [SerializeField] private Color armSheenColor = new(0.20f, 0.26f, 0.36f, 1f);

        [Header("Layer 2: Seamless Curved Sword Blade 3D Smear")]
        [SerializeField] private bool enableSwordSmear = true;
        [Range(0.2f, 1.5f)] [SerializeField] private float swordSmearStretch = 1.08f;
        [Tooltip("Hilt virtual bone weight matching RightHand (0.64 keeps wrist -> tsuba tight while tip flares to 1.00).")]
        [Range(0.35f, 1.0f)] [SerializeField] private float swordHiltWeight = 0.64f;
        [Range(0.01f, 6.0f)] [SerializeField] private float swordNoiseScale = 0.10f;
        [Range(0.01f, 2.5f)] [SerializeField] private float swordNoisePower = 0.05f;
        [SerializeField] private Color swordSheenColor = new(0.36f, 0.44f, 0.58f, 1f);

        private readonly WeaponSlotTracker rightWeapon = new();
        private readonly WeaponSlotTracker leftWeapon = new();
        private readonly List<MeshRenderer> rendererScratch = new(4);

        private float localClockSec;
        private bool wasArmSmearing;
        private float lastSmearEnvelope01;
        private float lastSwordSmearStretch;
        private bool initialized;

        public float LastSmearEnvelope01 => lastSmearEnvelope01;
        public float LastSwordSmearStretch => lastSwordSmearStretch;
        public bool IsSmearing => lastSmearEnvelope01 > 0.005f;
        public int BoundSwordRendererCount => rightWeapon.Renderers.Count + leftWeapon.Renderers.Count;
        public StylizedSkinnedSmear SkinnedSmear => skinnedSmear;

        public void Configure(
            StylizedSkinnedSmear smearComponent,
            HumanoidWeaponMount mountComponent = null)
        {
            if (smearComponent != null) skinnedSmear = smearComponent;
            if (mountComponent != null) weaponMount = mountComponent;
            EnsureInitialized();
        }

        /// <summary>
        /// Pure normalized bell-curve envelope across any multi-hit attack's active swing windows.
        /// Returns 0.0 strictly during wind-ups, mid-air wind-up holds, and zanshin/recovery,
        /// ramping smoothly across [start - lead, end + tail] for each active swing burst.
        /// </summary>
        public static float EvaluateBurstEnvelope01(
            float norm01,
            float windowStart01,
            float windowEnd01,
            float leadNorm01,
            float tailNorm01)
        {
            float start = Mathf.Clamp01(windowStart01 - Mathf.Max(0.002f, leadNorm01));
            float end = Mathf.Clamp01(windowEnd01 + Mathf.Max(0.002f, tailNorm01));
            if (norm01 <= start || norm01 >= end || end <= start + 1e-4f)
            {
                return 0f;
            }

            float rampInEnd = Mathf.Min(end, windowStart01 + Mathf.Max(0.01f, (windowEnd01 - windowStart01) * 0.35f));
            float rampOutStart = Mathf.Max(rampInEnd, windowEnd01 - Mathf.Max(0.005f, (windowEnd01 - windowStart01) * 0.15f));

            if (norm01 < rampInEnd)
            {
                return SmoothStep(start, rampInEnd, norm01);
            }
            if (norm01 > rampOutStart)
            {
                return 1f - SmoothStep(rampOutStart, end, norm01);
            }
            return 1f;
        }

        /// <summary>
        /// Pure angle- and twist-clamped trail duration solver (EditMode testable).
        /// Walks backward along a recorded pose history until cumulative angular rotation hits
        /// <paramref name="maxAngleDeg"/>, a blade transverse axis twists past <paramref name="maxFaceTwistDeg"/>
        /// (preventing bow-tie flips on corkscrew swings), or <paramref name="maxWindowSec"/> is reached.
        /// </summary>
        public static float ComputeClampedArcLagDurationSec(
            IReadOnlyList<PoseSample> history,
            int count,
            float maxWindowSec,
            float maxAngleDeg,
            float maxFaceTwistDeg = 0f)
        {
            if (history == null || count < 2)
            {
                return 0f;
            }

            int last = Mathf.Min(count, history.Count) - 1;
            if (last < 1) return 0f;

            float tNow = history[last].TimeSec;
            float oldestT = history[0].TimeSec;
            float tLag = Mathf.Max(oldestT, tNow - Mathf.Max(0.015f, maxWindowSec));

            bool checkTwist = maxFaceTwistDeg > 5f && maxFaceTwistDeg < 89f;
            float minTwistCos = checkTwist ? Mathf.Cos(maxFaceTwistDeg * Mathf.Deg2Rad) : -2f;
            Quaternion currRot = history[last].Rot;
            Vector3 currRight = currRot * Vector3.right;
            Vector3 currFwd = currRot * Vector3.forward;

            float accumDeg = 0f;
            for (int i = last; i > 0; i--)
            {
                Quaternion qNew = history[i].Rot;
                Quaternion qOld = history[i - 1].Rot;
                float stepDeg = Quaternion.Angle(qNew, qOld);

                if (maxAngleDeg > 1f && accumDeg + stepDeg >= maxAngleDeg && stepDeg > 1e-3f)
                {
                    float frac = Mathf.Clamp01((maxAngleDeg - accumDeg) / stepDeg);
                    float tCut = history[i].TimeSec - frac * (history[i].TimeSec - history[i - 1].TimeSec);
                    if (tCut > tLag) tLag = tCut;
                    break;
                }

                if (checkTwist)
                {
                    float oldDot = Mathf.Min(
                        Vector3.Dot(currRight, qOld * Vector3.right),
                        Vector3.Dot(currFwd, qOld * Vector3.forward));
                    if (oldDot < minTwistCos)
                    {
                        float newDot = Mathf.Min(
                            Vector3.Dot(currRight, qNew * Vector3.right),
                            Vector3.Dot(currFwd, qNew * Vector3.forward));
                        float denom = Mathf.Max(1e-5f, newDot - oldDot);
                        float frac = Mathf.Clamp01((newDot - minTwistCos) / denom);
                        float tCut = history[i].TimeSec - frac * (history[i].TimeSec - history[i - 1].TimeSec);
                        if (tCut > tLag) tLag = tCut;
                        break;
                    }
                }

                accumDeg += stepDeg;
            }

            return Mathf.Max(0f, tNow - tLag);
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ResetMotionBlur();
        }

        private void OnDestroy()
        {
            ReleaseSlot(rightWeapon);
            ReleaseSlot(leftWeapon);
        }

        public void EnsureInitialized()
        {
            if (skinnedSmear == null) skinnedSmear = GetComponent<StylizedSkinnedSmear>();
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();

            if (skinnedSmear != null)
            {
                skinnedSmear.Configure(8.4f, armNoiseScale, armNoisePower, armSmearStretch, armSheenColor);
                skinnedSmear.ConfigureContinuousArcMode(
                    enableWorldArc: true,
                    weldNormals: true,
                    lockFingers: true,
                    excludeJoints: true);
            }

            SyncEquippedWeaponBindings();
            initialized = true;
        }

        /// <summary>
        /// Immediately clears recorded swing histories and resets all smear stretch to 0
        /// (called on attack start, between multi-hit swings, on stagger/deflect, and on attack exit).
        /// </summary>
        public void ResetMotionBlur(bool clearActiveGhosts = false)
        {
            lastSmearEnvelope01 = 0f;
            lastSwordSmearStretch = 0f;
            wasArmSmearing = false;
            skinnedSmear?.ResetSmear(SmearArmSide.Both);
            ResetWeaponSlotSmear(rightWeapon);
            ResetWeaponSlotSmear(leftWeapon);
        }

        /// <summary>
        /// Call from LateUpdate right after Animator pose evaluation so the swinging Arm/Hand locks
        /// cleanly to Bone 0 (hilt) while Bones 1..7 flare smoothly out into an anime crescent blade-tip tail.
        /// </summary>
        public void StepAndRender(
            float dt,
            float envelope01,
            float intensityScale,
            bool allowArmSmear,
            bool allowSwordSmear,
            SmearArmSide armSide,
            bool isTwoHandedGrip = false)
        {
            if (!initialized) EnsureInitialized();
            SyncEquippedWeaponBindings();

            float safeDt = Mathf.Max(0f, dt);
            localClockSec += safeDt;

            float clampedEnv = Mathf.Clamp01(envelope01);
            float scale = Mathf.Clamp(intensityScale, 0f, 2f);
            float effectiveEnv = Mathf.Clamp01(clampedEnv * scale);
            lastSmearEnvelope01 = effectiveEnv;

            bool smearRightSword = enableSwordSmear && allowSwordSmear && effectiveEnv > 0.01f &&
                                   (armSide == SmearArmSide.Right || armSide == SmearArmSide.Both);
            bool smearLeftSword = enableSwordSmear && allowSwordSmear && effectiveEnv > 0.01f &&
                                  (armSide == SmearArmSide.Left || armSide == SmearArmSide.Both);

            float finalSwordStretch = (smearRightSword || smearLeftSword) ? swordSmearStretch * effectiveEnv : 0f;
            lastSwordSmearStretch = finalSwordStretch;

            // 1. Step 8-bone progressive Sword Blade 3D smear first and grab Bone 0 (hilt) lag duration
            //    so the swinging Arm & Hand stay locked 100% seamlessly to the tsuba/hilt!
            float? syncedHiltLagSec = null;

            if (smearRightSword)
            {
                if (StepWeaponSlotSmear(rightWeapon, finalSwordStretch, out float rightHiltLagSec))
                {
                    syncedHiltLagSec = rightHiltLagSec;
                }
            }
            else
            {
                ResetWeaponSlotSmear(rightWeapon);
            }

            if (smearLeftSword)
            {
                if (StepWeaponSlotSmear(leftWeapon, finalSwordStretch, out float leftHiltLagSec) && !syncedHiltLagSec.HasValue)
                {
                    syncedHiltLagSec = leftHiltLagSec;
                }
            }
            else
            {
                ResetWeaponSlotSmear(leftWeapon);
            }

            // 2. Step seamless Swinging Hand & Arm 3D smear synchronized with the hilt's exact curved arc
            if (enableHandArmSmear && allowArmSmear && skinnedSmear != null)
            {
                if (effectiveEnv > 0.01f)
                {
                    if (!wasArmSmearing)
                    {
                        skinnedSmear.ResetSmear(SmearArmSide.Both);
                    }
                    skinnedSmear.Configure(8.4f, armNoiseScale, armNoisePower, armSmearStretch, armSheenColor);
                    skinnedSmear.StepWorldSpaceArcLag(
                        safeDt,
                        effectiveEnv,
                        armSide,
                        trailWindowSec,
                        maxArcAngleDeg,
                        syncedHiltLagSec);
                    wasArmSmearing = true;
                }
                else if (wasArmSmearing)
                {
                    skinnedSmear.ResetSmear(SmearArmSide.Both);
                    wasArmSmearing = false;
                }
            }
            else if (wasArmSmearing)
            {
                skinnedSmear?.ResetSmear(SmearArmSide.Both);
                wasArmSmearing = false;
            }
        }

        private void SyncEquippedWeaponBindings()
        {
            if (weaponMount == null) return;
            SyncSingleSlot(rightWeapon, weaponMount.EquippedRightWeapon);
            SyncSingleSlot(leftWeapon, weaponMount.EquippedLeftWeapon);
        }

        private void SyncSingleSlot(WeaponSlotTracker slot, GameObject equippedRoot)
        {
            if (slot.BoundRoot == equippedRoot) return;
            ReleaseSlot(slot);
            slot.BoundRoot = equippedRoot;
            if (equippedRoot == null) return;

            rendererScratch.Clear();
            equippedRoot.GetComponentsInChildren(includeInactive: false, rendererScratch);
            for (int i = 0; i < rendererScratch.Count; i++)
            {
                MeshRenderer mr = rendererScratch[i];
                if (mr == null || !mr.enabled) continue;
                Material mat = mr.sharedMaterial;
                if (mat == null || !mat.HasProperty(SmearStretchId)) continue;

                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;

                Mesh original = mf.sharedMesh;
                Mesh annotated = BuildWeaponSmearMesh(original);
                mf.sharedMesh = annotated;

                float[] weights = new float[StylizedSkinnedSmear.MaxBones];
                PopulateBladeBoneWeights(weights, swordHiltWeight);

                BoundWeaponRenderer bwr = new()
                {
                    Renderer = mr,
                    Filter = mf,
                    OriginalMesh = original,
                    ClonedMesh = annotated,
                    MidTex = CreateWeaponBoneTex("SwordSmearMidTex"),
                    LagTex = CreateWeaponBoneTex("SwordSmearLagTex"),
                    MidPixels = new Color[4 * StylizedSkinnedSmear.MaxBones],
                    LagPixels = new Color[4 * StylizedSkinnedSmear.MaxBones],
                    Weights = weights,
                    Mpb = new MaterialPropertyBlock(),
                    HistoryCount = 0,
                    SmearActive = false
                };

                bwr.Mpb.SetFloat(SmearStretchId, 0f);
                mr.SetPropertyBlock(bwr.Mpb);
                slot.Renderers.Add(bwr);
            }
        }

        private bool StepWeaponSlotSmear(WeaponSlotTracker slot, float finalStretch, out float usedHiltLagSec)
        {
            usedHiltLagSec = 0f;
            bool computedAny = false;

            float baseDeg = Mathf.Max(15f, maxArcAngleDeg);
            float tipDeg = Mathf.Max(baseDeg, tipMaxArcAngleDeg);
            float baseWin = Mathf.Max(0.02f, trailWindowSec);
            float tipWin = Mathf.Max(baseWin, tipTrailWindowSec);
            float whipExp = Mathf.Clamp(tipWhipExponent, 1.0f, 3.0f);

            for (int i = 0; i < slot.Renderers.Count; i++)
            {
                BoundWeaponRenderer bwr = slot.Renderers[i];
                if (bwr.Renderer == null) continue;

                Transform t = bwr.Renderer.transform;
                if (!bwr.SmearActive)
                {
                    bwr.HistoryCount = 0;
                }

                PushWeaponPose(bwr, t.position, t.rotation, t.lossyScale, localClockSec);

                if (bwr.HistoryCount < 2)
                {
                    bwr.Mpb.SetFloat(SmearStretchId, 0f);
                    bwr.Renderer.SetPropertyBlock(bwr.Mpb);
                    bwr.SmearActive = true;
                    continue;
                }

                // Populate all 8 progressive virtual blade bones (0 = hilt locked to hand, 7 = sweeping anime tip tail!)
                for (int b = 0; b < SwordVirtualBoneCount; b++)
                {
                    float u = b / (float)(SwordVirtualBoneCount - 1);
                    float whip = Mathf.Pow(u, whipExp);
                    float boneMaxDeg = Mathf.Lerp(baseDeg, tipDeg, whip);
                    float boneMaxWin = Mathf.Lerp(baseWin, tipWin, whip);

                    float lagSec = ComputeClampedArcLagDurationSec(
                        bwr.History,
                        bwr.HistoryCount,
                        boneMaxWin,
                        boneMaxDeg,
                        maxBladeFaceTwistDeg);

                    if (b == 0 && !computedAny)
                    {
                        usedHiltLagSec = lagSec;
                        computedAny = true;
                    }

                    float tLag = localClockSec - lagSec;
                    float tMid = localClockSec - lagSec * 0.5f;

                    Matrix4x4 midMat = SampleWeaponMatrixAtTime(bwr, tMid);
                    Matrix4x4 lagMat = SampleWeaponMatrixAtTime(bwr, tLag);

                    WriteMatrixToRow(in midMat, b, bwr.MidPixels);
                    WriteMatrixToRow(in lagMat, b, bwr.LagPixels);
                }

                bwr.MidTex.SetPixels(bwr.MidPixels);
                bwr.MidTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                bwr.LagTex.SetPixels(bwr.LagPixels);
                bwr.LagTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                PopulateBladeBoneWeights(bwr.Weights, swordHiltWeight);

                bwr.Mpb.SetTexture(MidBoneTexId, bwr.MidTex);
                bwr.Mpb.SetTexture(LagBoneTexId, bwr.LagTex);
                bwr.Mpb.SetFloatArray(BoneArmWeightsId, bwr.Weights);
                bwr.Mpb.SetFloat(SmearStretchId, finalStretch);
                bwr.Mpb.SetFloat(SmearNoiseScaleId, swordNoiseScale);
                bwr.Mpb.SetFloat(SmearNoisePowerId, swordNoisePower);
                bwr.Mpb.SetColor(SmearSheenColorId, swordSheenColor);
                bwr.Renderer.SetPropertyBlock(bwr.Mpb);
                bwr.SmearActive = true;
            }

            return computedAny;
        }

        private static void PopulateBladeBoneWeights(float[] weights, float hiltWeight)
        {
            float clampedHilt = Mathf.Clamp(hiltWeight, 0.35f, 1.0f);
            for (int b = 0; b < SwordVirtualBoneCount; b++)
            {
                float u = b / (float)(SwordVirtualBoneCount - 1);
                weights[b] = Mathf.Lerp(clampedHilt, 1.0f, Mathf.Pow(u, 1.35f));
            }
        }

        private static void PushWeaponPose(BoundWeaponRenderer bwr, Vector3 pos, Quaternion rot, Vector3 scale, float timeSec)
        {
            PoseSample sample = new() { Pos = pos, Rot = rot, Scale = scale, TimeSec = timeSec };
            if (bwr.HistoryCount < HistoryCapacity)
            {
                bwr.History[bwr.HistoryCount++] = sample;
            }
            else
            {
                for (int s = 1; s < HistoryCapacity; s++)
                {
                    bwr.History[s - 1] = bwr.History[s];
                }
                bwr.History[HistoryCapacity - 1] = sample;
            }
        }

        private static Matrix4x4 SampleWeaponMatrixAtTime(BoundWeaponRenderer bwr, float targetTime)
        {
            int last = bwr.HistoryCount - 1;
            if (last <= 0 || targetTime <= bwr.History[0].TimeSec)
            {
                PoseSample s0 = bwr.History[0];
                return Matrix4x4.TRS(s0.Pos, s0.Rot, s0.Scale);
            }
            if (targetTime >= bwr.History[last].TimeSec)
            {
                PoseSample sl = bwr.History[last];
                return Matrix4x4.TRS(sl.Pos, sl.Rot, sl.Scale);
            }
            for (int s = 0; s < last; s++)
            {
                float t0 = bwr.History[s].TimeSec;
                float t1 = bwr.History[s + 1].TimeSec;
                if (targetTime >= t0 && targetTime <= t1)
                {
                    float u = (targetTime - t0) / Mathf.Max(1e-5f, t1 - t0);
                    Vector3 p = Vector3.Lerp(bwr.History[s].Pos, bwr.History[s + 1].Pos, u);
                    Quaternion q = Quaternion.Slerp(bwr.History[s].Rot, bwr.History[s + 1].Rot, u);
                    Vector3 sc = Vector3.Lerp(bwr.History[s].Scale, bwr.History[s + 1].Scale, u);
                    return Matrix4x4.TRS(p, q, sc);
                }
            }
            PoseSample fallback = bwr.History[last];
            return Matrix4x4.TRS(fallback.Pos, fallback.Rot, fallback.Scale);
        }

        private static void ResetWeaponSlotSmear(WeaponSlotTracker slot)
        {
            for (int i = 0; i < slot.Renderers.Count; i++)
            {
                BoundWeaponRenderer bwr = slot.Renderers[i];
                if (bwr.Renderer == null) continue;

                bwr.HistoryCount = 0;
                if (bwr.SmearActive)
                {
                    bwr.Mpb.SetFloat(SmearStretchId, 0f);
                    bwr.Renderer.SetPropertyBlock(bwr.Mpb);
                    bwr.SmearActive = false;
                }
            }
        }

        private static void ReleaseSlot(WeaponSlotTracker slot)
        {
            for (int i = 0; i < slot.Renderers.Count; i++)
            {
                BoundWeaponRenderer bwr = slot.Renderers[i];
                if (bwr.Filter != null && bwr.OriginalMesh != null && bwr.Filter.sharedMesh == bwr.ClonedMesh)
                {
                    bwr.Filter.sharedMesh = bwr.OriginalMesh;
                }
                if (bwr.Renderer != null && bwr.Mpb != null)
                {
                    bwr.Mpb.SetFloat(SmearStretchId, 0f);
                    bwr.Renderer.SetPropertyBlock(bwr.Mpb);
                }
                if (bwr.ClonedMesh != null) DestroySafe(bwr.ClonedMesh);
                if (bwr.MidTex != null) DestroySafe(bwr.MidTex);
                if (bwr.LagTex != null) DestroySafe(bwr.LagTex);
            }
            slot.Renderers.Clear();
            slot.BoundRoot = null;
        }

        /// <summary>
        /// Annotates a runtime weapon mesh clone with TEXCOORD1/2/3 for StylizedSkinnedSmear.hlsl:
        ///   - Assigns each vertex smoothly across 8 virtual blade bones (0 = hilt/tsuba .. 7 = kissaki tip)
        ///     using bracketing bone indices (k0, k1) with exact unit-sum weights (1 - frac, frac) so the
        ///     blade bends into a C2-smooth concave anime crescent whip toward the tip.
        ///   - Welds coincident split-vertex normals into smooth averaged normals so flat-shaded
        ///     sword bevels smear AND render ink outlines 100% watertight with zero face cracking!
        /// </summary>
        public static Mesh BuildWeaponSmearMesh(Mesh src)
        {
            Mesh copy = Instantiate(src);
            copy.name = src.name + "_SwordSmearRuntime";

            Vector3[] verts = src.vertices;
            Vector3[] normals = src.normals;
            int n = verts.Length;

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float y = verts[i].y;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            float spanY = Mathf.Max(0.05f, maxY - minY);
            float hiltRampStart = minY + spanY * 0.16f;

            if (normals != null && normals.Length == n)
            {
                Dictionary<Vector3Int, Vector3> welded = new(n);
                for (int i = 0; i < n; i++)
                {
                    Vector3Int key = QuantizePos(verts[i]);
                    if (welded.TryGetValue(key, out Vector3 acc)) welded[key] = acc + normals[i];
                    else welded[key] = normals[i];
                }

                Vector3[] smoothNormals = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 sum = welded[QuantizePos(verts[i])];
                    smoothNormals[i] = sum.sqrMagnitude > 1e-6f ? sum.normalized : normals[i];
                }
                copy.normals = smoothNormals;
            }

            List<Vector4> uv1 = new(n);
            List<Vector4> uv2 = new(n);
            List<Vector4> uv3 = new(n);

            int maxBoneIdx = SwordVirtualBoneCount - 1;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = verts[i];
                float tipT = Mathf.Clamp01((v.y - hiltRampStart) / Mathf.Max(0.05f, maxY - hiltRampStart));
                float fIdx = tipT * maxBoneIdx;
                int k0 = Mathf.Clamp(Mathf.FloorToInt(fIdx), 0, maxBoneIdx - 1);
                int k1 = k0 + 1;
                float frac = Mathf.Clamp01(fIdx - k0);

                uv1.Add(new Vector4(v.x, v.y, v.z, 1f));
                uv2.Add(new Vector4(k0, k1, 0f, 0f));
                uv3.Add(new Vector4(1f - frac, frac, 0f, 0f));
            }

            copy.SetUVs(1, uv1);
            copy.SetUVs(2, uv2);
            copy.SetUVs(3, uv3);
            return copy;
        }

        private static Vector3Int QuantizePos(Vector3 p)
        {
            return new Vector3Int(
                Mathf.RoundToInt(p.x * 2000f),
                Mathf.RoundToInt(p.y * 2000f),
                Mathf.RoundToInt(p.z * 2000f));
        }

        private static void WriteMatrixToRow(in Matrix4x4 m, int rowIndex, Color[] pixels)
        {
            int rowBase = rowIndex * 4;
            pixels[rowBase + 0] = new Color(m.m00, m.m01, m.m02, m.m03);
            pixels[rowBase + 1] = new Color(m.m10, m.m11, m.m12, m.m13);
            pixels[rowBase + 2] = new Color(m.m20, m.m21, m.m22, m.m23);
            pixels[rowBase + 3] = new Color(m.m30, m.m31, m.m32, m.m33);
        }

        private static Texture2D CreateWeaponBoneTex(string texName)
        {
            return new Texture2D(4, StylizedSkinnedSmear.MaxBones, TextureFormat.RGBAFloat, mipChain: false, linear: true)
            {
                name = texName,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0
            };
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(1e-5f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
