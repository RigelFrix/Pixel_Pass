using System.Collections.Generic;
using UnityEngine;

namespace Niko.Boss
{
    public struct ColossusBossPose
    {
        public Vector3 HipsPos;
        public Vector3 Hips;
        public Vector3 Spine;
        public Vector3 Spine1;
        public Vector3 Spine2;
        public Vector3 Neck;
        public Vector3 Head;
        public Vector3 LeftShoulder;
        public Vector3 LeftArm;
        public Vector3 LeftForeArm;
        public Vector3 LeftHand;
        public Vector3 RightShoulder;
        public Vector3 RightArm;
        public Vector3 RightForeArm;
        public Vector3 RightHand;
        public Vector3 LeftUpLeg;
        public Vector3 LeftLeg;
        public Vector3 LeftFoot;
        public Vector3 RightUpLeg;
        public Vector3 RightLeg;
        public Vector3 RightFoot;
        public float RightHandScale;
        public float LeftHandScale;
    }

    /// <summary>
    /// Procedural Soulslike / Sekiro Stone Golem pose & joint articulation engine migrated 1:1
    /// from RigelFrix.github.io (world-boss-anim.js).
    ///
    /// - Idle: monolithic stone-golem guard with planted lower body, slow tectonic heave & head scan
    /// - Run: earth-shaking lumbering juggernaut charge with heavy weight shift & stomping stride
    /// - Punch: planted-stance 2-hit claw combo (Hit 1 Right Claw 0.00..1.05s -> Hit 2 Left Claw 1.05..1.95s -> Recovery 1.95..2.45s)
    ///   with uniform claw growth & reach extension strictly during high-velocity swing arcs.
    ///
    /// Uses rest-frame quaternion conjugation so Three.js glTF Euler poses map with 100% axis parity
    /// into Unity regardless of Blender FBX bone roll.
    /// </summary>
    public sealed class ColossusBossAnimator
    {
        public const float DefaultPunchDuration = 2.45f;
        private const float BakedBossScale = 2.65f;

        // Planted lower-body stance shared by Idle & Punch (world-boss-anim.js PLANTED_LOWER_BODY)
        private static readonly Vector3 PlantedHipsPos = new(0f, -0.026f, 0f);
        private static readonly Vector3 PlantedHips = new(0.06f, -0.10f, 0f);
        private static readonly Vector3 PlantedLeftUpLeg = new(-0.22f, 0.05f, 0f);
        private static readonly Vector3 PlantedLeftLeg = new(0.36f, 0f, 0f);
        private static readonly Vector3 PlantedLeftFoot = new(-0.14f, 0f, 0f);
        private static readonly Vector3 PlantedRightUpLeg = new(0.16f, -0.05f, 0f);
        private static readonly Vector3 PlantedRightLeg = new(0.26f, 0f, 0f);
        private static readonly Vector3 PlantedRightFoot = new(-0.30f, 0f, 0f);

        private sealed class BoneBinding
        {
            public Transform Bone;
            public Vector3 RestLocalPos;
            public Quaternion RestLocalRot;
            public Quaternion RestInRootRot;
            public Quaternion InvRestInRootRot;
            public bool IsArmOrder;
            public float ExtendMult;
            public bool IsLeftExtend;
        }

        private readonly Dictionary<string, BoneBinding> bindings = new(24);
        private Transform bossRoot;
        private BoneBinding hipsBinding;
        private BoneBinding rightHandBinding;
        private BoneBinding leftHandBinding;
        private float currentRightScale = 1f;
        private float currentLeftScale = 1f;

        public bool IsBound => hipsBinding != null && hipsBinding.Bone != null;
        public Transform RightHandBone => rightHandBinding?.Bone;
        public Transform LeftHandBone => leftHandBinding?.Bone;
        public Transform HeadBone => bindings.TryGetValue("Head", out BoneBinding b) ? b.Bone : null;

        public void Bind(Transform root)
        {
            bossRoot = root;
            bindings.Clear();
            hipsBinding = null;
            rightHandBinding = null;
            leftHandBinding = null;
            currentRightScale = 1f;
            currentLeftScale = 1f;

            if (root == null) return;

            Quaternion invRootRot = Quaternion.Inverse(root.rotation);
            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                string clean = StripMixamo(t.name);
                if (bindings.ContainsKey(clean)) continue;
                if (!IsTrackedBone(clean)) continue;

                Quaternion restInRoot = invRootRot * t.rotation;
                BoneBinding b = new BoneBinding
                {
                    Bone = t,
                    RestLocalPos = t.localPosition,
                    RestLocalRot = t.localRotation,
                    RestInRootRot = restInRoot,
                    InvRestInRootRot = Quaternion.Inverse(restInRoot),
                    IsArmOrder = clean == "LeftArm" || clean == "RightArm" || clean == "LeftForeArm" || clean == "RightForeArm",
                    ExtendMult = GetArmExtendMultiplier(clean),
                    IsLeftExtend = clean.StartsWith("Left"),
                };
                bindings[clean] = b;
            }

            bindings.TryGetValue("Hips", out hipsBinding);
            bindings.TryGetValue("RightHand", out rightHandBinding);
            bindings.TryGetValue("LeftHand", out leftHandBinding);
        }

        public static ColossusBossPose ComputePose(
            ColossusBossState state,
            float time,
            float runPhase,
            float punchTime,
            bool comboHit2 = true,
            float turnPivotNorm = 0f,
            float turnStepPhase = 0f)
        {
            ColossusBossPose pose = new ColossusBossPose
            {
                HipsPos = PlantedHipsPos,
                Hips = PlantedHips,
                LeftUpLeg = PlantedLeftUpLeg,
                LeftLeg = PlantedLeftLeg,
                LeftFoot = PlantedLeftFoot,
                RightUpLeg = PlantedRightUpLeg,
                RightLeg = PlantedRightLeg,
                RightFoot = PlantedRightFoot,
            };

            if (state == ColossusBossState.Run)
            {
                float p = runPhase;
                float s1 = Mathf.Sin(p);
                float c1 = Mathf.Cos(p);
                float stomp = Mathf.Pow(Mathf.Abs(s1), 1.55f);

                pose.HipsPos = new Vector3(c1 * 0.024f, -0.034f + (stomp - 0.5f) * 0.042f, 0f);
                pose.Hips = new Vector3(0.16f, -s1 * 0.14f, c1 * 0.07f);
                pose.Spine = new Vector3(0.14f + stomp * 0.05f, s1 * 0.11f, c1 * 0.05f);
                pose.Spine1 = new Vector3(0.11f, s1 * 0.12f, 0f);
                pose.Spine2 = new Vector3(0.10f, s1 * 0.14f, 0f);
                pose.Neck = new Vector3(-0.16f, -s1 * 0.09f, 0f);
                pose.Head = new Vector3(-0.16f, -s1 * 0.10f, -c1 * 0.04f);

                pose.LeftShoulder = new Vector3(0f, -s1 * 0.08f, 0.06f);
                pose.LeftArm = new Vector3(-0.16f + s1 * 0.46f, -0.14f, 0.24f);
                pose.LeftForeArm = new Vector3(-0.42f - Mathf.Max(0f, -s1) * 0.20f, 0f, 0.14f);
                pose.RightShoulder = new Vector3(0f, -s1 * 0.08f, -0.06f);
                pose.RightArm = new Vector3(-0.16f - s1 * 0.46f, 0.14f, -0.24f);
                pose.RightForeArm = new Vector3(-0.42f - Mathf.Max(0f, s1) * 0.20f, 0f, -0.14f);

                pose.LeftUpLeg = new Vector3(-s1 * 0.52f - 0.10f, 0.05f, 0f);
                pose.LeftLeg = new Vector3(0.22f + Mathf.Max(0f, -c1) * 0.58f, 0f, 0f);
                pose.LeftFoot = new Vector3(-0.10f + s1 * 0.16f, 0f, 0f);
                pose.RightUpLeg = new Vector3(s1 * 0.52f - 0.10f, -0.05f, 0f);
                pose.RightLeg = new Vector3(0.22f + Mathf.Max(0f, c1) * 0.58f, 0f, 0f);
                pose.RightFoot = new Vector3(-0.10f - s1 * 0.16f, 0f, 0f);
                return pose;
            }

            if (state == ColossusBossState.Punch)
            {
                float u = Mathf.Clamp(punchTime, 0f, DefaultPunchDuration);
                ColossusBossPose idle = ComputePose(ColossusBossState.Idle, time, runPhase, 0f, comboHit2);

                // HIT 1 TELEGRAPH WIND-UP (0.00 .. 0.40s)
                if (u < 0.40f)
                {
                    float w = SmoothStep(u, 0f, 0.38f);
                    float tremor = u > 0.26f ? Mathf.Sin(u * 55f) * 0.018f * SmoothStep(u, 0.26f, 0.40f) : 0f;

                    pose.Spine = Vector3.Lerp(idle.Spine, new Vector3(-0.05f, -0.24f, -0.04f), w);
                    pose.Spine1 = Vector3.Lerp(idle.Spine1, new Vector3(-0.04f, -0.26f, -0.03f), w);
                    pose.Spine2 = Vector3.Lerp(idle.Spine2, new Vector3(0.02f, -0.28f + tremor, 0f), w);
                    pose.Neck = Vector3.Lerp(idle.Neck, new Vector3(0.03f, 0.28f, 0f), w);
                    pose.Head = Vector3.Lerp(idle.Head, new Vector3(0.03f, 0.32f, 0f), w);

                    pose.LeftShoulder = Vector3.Lerp(idle.LeftShoulder, new Vector3(0f, 0f, 0.06f), w);
                    pose.LeftArm = Vector3.Lerp(idle.LeftArm, new Vector3(-0.28f, -0.20f, 0.24f), w);
                    pose.LeftForeArm = Vector3.Lerp(idle.LeftForeArm, new Vector3(-0.48f, 0f, 0.14f), w);
                    pose.RightShoulder = Vector3.Lerp(idle.RightShoulder, new Vector3(0f, -0.24f, -0.10f), w);
                    pose.RightArm = Vector3.Lerp(idle.RightArm, new Vector3(0.08f, -0.86f + tremor, -1.18f), w);
                    pose.RightForeArm = Vector3.Lerp(idle.RightForeArm, new Vector3(-0.06f, 0f, -0.04f), w);
                    pose.RightHand = Vector3.Lerp(idle.RightHand, new Vector3(0f, 0f, -0.06f), w);
                    return pose;
                }

                // HIT 1 EXPLOSIVE RIGHT CLAW SWEEP & LEFT COIL PREP (0.40 .. 1.05s)
                if (u < 1.05f)
                {
                    float rawS = Mathf.Clamp01((u - 0.40f) / 0.22f);
                    float whip = 1f - Mathf.Pow(1f - rawS, 2.5f);
                    float shudder = (u > 0.60f && u < 0.76f)
                        ? Mathf.Sin((u - 0.60f) * 48f) * 0.025f * (1f - (u - 0.60f) / 0.16f)
                        : 0f;

                    pose.Spine = new Vector3(Mathf.Lerp(-0.05f, 0.14f, whip), Mathf.Lerp(-0.24f, 0.23f, whip), Mathf.Lerp(-0.04f, 0.05f, whip));
                    pose.Spine1 = new Vector3(Mathf.Lerp(-0.04f, 0.13f, whip), Mathf.Lerp(-0.26f, 0.25f, whip), Mathf.Lerp(-0.03f, 0.03f, whip));
                    pose.Spine2 = new Vector3(Mathf.Lerp(0.02f, 0.15f, whip), Mathf.Lerp(-0.28f, 0.29f + shudder, whip), 0f);
                    pose.Neck = new Vector3(Mathf.Lerp(0.03f, -0.10f, whip), Mathf.Lerp(0.28f, -0.26f, whip), 0f);
                    pose.Head = new Vector3(Mathf.Lerp(0.03f, -0.10f, whip), Mathf.Lerp(0.32f, -0.30f, whip), 0f);

                    pose.RightShoulder = new Vector3(0f, Mathf.Lerp(-0.24f, 0.34f, whip), Mathf.Lerp(-0.06f, 0.02f, whip));
                    pose.RightArm = new Vector3(Mathf.Lerp(0.08f, 0.04f, whip), Mathf.Lerp(-0.86f, 1.48f + shudder, whip), Mathf.Lerp(-1.18f, -1.12f, whip));
                    pose.RightForeArm = new Vector3(Mathf.Lerp(-0.06f, 0.02f, whip), 0f, Mathf.Lerp(-0.04f, 0f, whip));
                    pose.RightHand = new Vector3(0f, 0f, Mathf.Lerp(-0.06f, -0.04f, whip));

                    float leftPrep = comboHit2 ? SmoothStep(u, 0.62f, 1.05f) : 0f;
                    float leftTremor = (comboHit2 && u > 0.88f) ? Mathf.Sin(u * 55f) * 0.016f * SmoothStep(u, 0.88f, 1.05f) : 0f;
                    pose.LeftShoulder = new Vector3(0f, Mathf.Lerp(0f, 0.24f, leftPrep), Mathf.Lerp(0.06f, 0.10f, leftPrep));
                    pose.LeftArm = new Vector3(Mathf.Lerp(-0.28f, 0.08f, leftPrep), Mathf.Lerp(-0.20f, 0.86f + leftTremor, leftPrep), Mathf.Lerp(0.24f, 1.18f, leftPrep));
                    pose.LeftForeArm = new Vector3(Mathf.Lerp(-0.48f, -0.06f, leftPrep), 0f, Mathf.Lerp(0.14f, 0.04f, leftPrep));
                    pose.LeftHand = new Vector3(0f, 0f, Mathf.Lerp(0f, 0.06f, leftPrep));

                    float grow = SmoothStep(u, 0.40f, 0.46f);
                    float shrink = 1f - SmoothStep(u, 0.50f, 0.58f);
                    pose.RightHandScale = grow * shrink;
                    return pose;
                }

                // HIT 2 MIRROR LEFT CLAW SWEEP (1.05 .. 1.95s)
                if (comboHit2 && u < 1.95f)
                {
                    float rawS2 = Mathf.Clamp01((u - 1.05f) / 0.22f);
                    float whip2 = 1f - Mathf.Pow(1f - rawS2, 2.5f);
                    float shudder2 = (u > 1.25f && u < 1.41f)
                        ? Mathf.Sin((u - 1.25f) * 48f) * 0.025f * (1f - (u - 1.25f) / 0.16f)
                        : 0f;

                    pose.Spine = new Vector3(Mathf.Lerp(-0.05f, 0.14f, whip2), Mathf.Lerp(0.24f, -0.23f, whip2), Mathf.Lerp(0.04f, -0.05f, whip2));
                    pose.Spine1 = new Vector3(Mathf.Lerp(-0.04f, 0.13f, whip2), Mathf.Lerp(0.26f, -0.25f, whip2), Mathf.Lerp(0.03f, -0.03f, whip2));
                    pose.Spine2 = new Vector3(Mathf.Lerp(0.02f, 0.15f, whip2), Mathf.Lerp(0.28f, -0.29f - shudder2, whip2), 0f);
                    pose.Neck = new Vector3(Mathf.Lerp(0.03f, -0.10f, whip2), Mathf.Lerp(-0.28f, 0.26f, whip2), 0f);
                    pose.Head = new Vector3(Mathf.Lerp(0.03f, -0.10f, whip2), Mathf.Lerp(-0.32f, 0.30f, whip2), 0f);

                    pose.LeftShoulder = new Vector3(0f, Mathf.Lerp(0.24f, -0.34f, whip2), Mathf.Lerp(0.06f, -0.02f, whip2));
                    pose.LeftArm = new Vector3(Mathf.Lerp(0.08f, 0.04f, whip2), Mathf.Lerp(0.86f, -1.48f - shudder2, whip2), Mathf.Lerp(1.18f, 1.12f, whip2));
                    pose.LeftForeArm = new Vector3(Mathf.Lerp(-0.06f, 0.02f, whip2), 0f, Mathf.Lerp(0.04f, 0f, whip2));
                    pose.LeftHand = new Vector3(0f, 0f, Mathf.Lerp(0.06f, 0.04f, whip2));

                    pose.RightShoulder = new Vector3(0f, Mathf.Lerp(0.34f, -0.16f, whip2), Mathf.Lerp(0.02f, -0.04f, whip2));
                    pose.RightArm = new Vector3(Mathf.Lerp(0.04f, -0.26f, whip2), Mathf.Lerp(1.48f, 0.18f, whip2), Mathf.Lerp(-1.12f, -0.28f, whip2));
                    pose.RightForeArm = new Vector3(Mathf.Lerp(0.02f, -0.46f, whip2), 0f, -0.14f);
                    pose.RightHand = Vector3.zero;

                    float grow2 = SmoothStep(u, 1.05f, 1.11f);
                    float shrink2 = 1f - SmoothStep(u, 1.15f, 1.23f);
                    pose.LeftHandScale = grow2 * shrink2;
                    return pose;
                }

                // FINAL RECOVERY (1.95 .. 2.45s)
                float recStart = comboHit2 ? 1.95f : 1.05f;
                float rec = SmoothStep(u, recStart, DefaultPunchDuration);
                ColossusBossPose follow = ComputePose(ColossusBossState.Punch, time, runPhase, recStart - 0.01f, comboHit2);

                pose.Spine = Vector3.Lerp(follow.Spine, idle.Spine, rec);
                pose.Spine1 = Vector3.Lerp(follow.Spine1, idle.Spine1, rec);
                pose.Spine2 = Vector3.Lerp(follow.Spine2, idle.Spine2, rec);
                pose.Neck = Vector3.Lerp(follow.Neck, idle.Neck, rec);
                pose.Head = Vector3.Lerp(follow.Head, idle.Head, rec);
                pose.LeftShoulder = Vector3.Lerp(follow.LeftShoulder, idle.LeftShoulder, rec);
                pose.LeftArm = Vector3.Lerp(follow.LeftArm, idle.LeftArm, rec);
                pose.LeftForeArm = Vector3.Lerp(follow.LeftForeArm, idle.LeftForeArm, rec);
                pose.LeftHand = Vector3.Lerp(follow.LeftHand, idle.LeftHand, rec);
                pose.RightShoulder = Vector3.Lerp(follow.RightShoulder, idle.RightShoulder, rec);
                pose.RightArm = Vector3.Lerp(follow.RightArm, idle.RightArm, rec);
                pose.RightForeArm = Vector3.Lerp(follow.RightForeArm, idle.RightForeArm, rec);
                pose.RightHand = Vector3.Lerp(follow.RightHand, idle.RightHand, rec);
                return pose;
            }

            // DEFAULT: IDLE (slow tectonic heave, ominous head scan & optional heavy giant turn-in-place pivot steps)
            float heave = Mathf.Sin(time * 1.25f);
            float scan = Mathf.Sin(time * 0.65f);
            float turnAbs = Mathf.Clamp01(Mathf.Abs(turnPivotNorm));
            float turnSignThree = -Mathf.Clamp(turnPivotNorm, -1f, 1f); // Three.js +Y yaw turns LEFT; Unity +yaw turns RIGHT

            pose.Spine = new Vector3(0.08f + heave * 0.022f, 0.04f + scan * 0.04f + turnSignThree * 0.14f, turnSignThree * 0.05f);
            pose.Spine1 = new Vector3(0.07f + heave * 0.020f, 0.04f + scan * 0.03f + turnSignThree * 0.16f, turnSignThree * 0.04f);
            pose.Spine2 = new Vector3(0.06f + heave * 0.025f, 0.04f + scan * 0.03f + turnSignThree * 0.20f, 0f);
            pose.Neck = new Vector3(-0.08f - heave * 0.018f, -0.04f - scan * 0.06f, 0f);
            pose.Head = new Vector3(-0.08f - heave * 0.018f, -0.04f - scan * 0.08f, 0f);
            pose.LeftShoulder = new Vector3(0f, turnSignThree * 0.06f, 0.04f + heave * 0.015f);
            pose.LeftArm = new Vector3(-0.24f - heave * 0.025f, -0.16f, 0.22f + heave * 0.02f);
            pose.LeftForeArm = new Vector3(-0.42f - heave * 0.03f, 0f, 0.14f);
            pose.RightShoulder = new Vector3(0f, turnSignThree * 0.06f, -0.04f - heave * 0.015f);
            pose.RightArm = new Vector3(-0.20f - heave * 0.025f, 0.14f, -0.22f - heave * 0.02f);
            pose.RightForeArm = new Vector3(-0.46f - heave * 0.03f, 0f, -0.14f);

            if (turnAbs > 0.05f)
            {
                // Heavy stomping pivot weight-shift while turning in place so the giant visibly steps around
                float ps = Mathf.Sin(turnStepPhase);
                float pc = Mathf.Cos(turnStepPhase);
                float liftL = Mathf.Max(0f, ps) * turnAbs;
                float liftR = Mathf.Max(0f, -ps) * turnAbs;
                pose.HipsPos = new Vector3(pc * 0.020f * turnAbs, PlantedHipsPos.y - 0.016f * turnAbs + Mathf.Abs(ps) * 0.014f * turnAbs, 0f);
                pose.Hips = new Vector3(PlantedHips.x + 0.04f * turnAbs, PlantedHips.y - turnSignThree * 0.08f, pc * 0.055f * turnAbs);
                pose.LeftUpLeg = PlantedLeftUpLeg + new Vector3(-liftL * 0.26f, 0f, 0f);
                pose.LeftLeg = PlantedLeftLeg + new Vector3(liftL * 0.34f, 0f, 0f);
                pose.LeftFoot = PlantedLeftFoot + new Vector3(-liftL * 0.08f, 0f, 0f);
                pose.RightUpLeg = PlantedRightUpLeg + new Vector3(-liftR * 0.26f, 0f, 0f);
                pose.RightLeg = PlantedRightLeg + new Vector3(liftR * 0.34f, 0f, 0f);
                pose.RightFoot = PlantedRightFoot + new Vector3(-liftR * 0.08f, 0f, 0f);
            }
            return pose;
        }

        public void ApplyPose(
            in ColossusBossPose pose,
            float dampRate,
            float dt,
            bool hasHeadLook,
            float headLookPitch,
            float headLookYaw)
        {
            if (!IsBound) return;

            float safeDt = Mathf.Max(dt, 0.0001f);
            float alpha = dampRate <= 0f ? 1f : 1f - Mathf.Exp(-dampRate * safeDt);

            // Hips root position offset (converted from unscaled Three.js RH to baked-scale Unity LH)
            if (hipsBinding != null && hipsBinding.Bone != null)
            {
                Vector3 rootOffset = new Vector3(-pose.HipsPos.x, pose.HipsPos.y, pose.HipsPos.z) * BakedBossScale;
                Transform hipsParent = hipsBinding.Bone.parent;
                Vector3 localOffset = hipsParent != null && bossRoot != null
                    ? hipsParent.InverseTransformVector(bossRoot.TransformDirection(rootOffset))
                    : rootOffset;
                hipsBinding.Bone.localPosition = Vector3.Lerp(
                    hipsBinding.Bone.localPosition,
                    hipsBinding.RestLocalPos + localOffset,
                    alpha);
            }

            // Reach extension along active swing arm (ARM_EXTEND_SCALES)
            float extR = pose.RightHandScale;
            float extL = pose.LeftHandScale;
            foreach (KeyValuePair<string, BoneBinding> kv in bindings)
            {
                BoneBinding b = kv.Value;
                if (b.Bone == null || b.ExtendMult <= 0f) continue;
                float ext = b.IsLeftExtend ? extL : extR;
                float s = 1f + ext * b.ExtendMult;
                b.Bone.localPosition = Vector3.Lerp(b.Bone.localPosition, b.RestLocalPos * s, alpha);
            }

            // Uniform hand/claw growth during high-speed sweep arcs
            float scaleAlpha = dampRate <= 0f ? 1f : 1f - Mathf.Exp(-Mathf.Max(dampRate, 36f) * safeDt);
            if (rightHandBinding?.Bone != null)
            {
                currentRightScale = Mathf.Lerp(currentRightScale, 1f + extR * 0.58f, scaleAlpha);
                rightHandBinding.Bone.localScale = Vector3.one * currentRightScale;
            }
            if (leftHandBinding?.Bone != null)
            {
                currentLeftScale = Mathf.Lerp(currentLeftScale, 1f + extL * 0.58f, scaleAlpha);
                leftHandBinding.Bone.localScale = Vector3.one * currentLeftScale;
            }

            // Apply all 20 procedural joint rotations in rest-conjugated boss-root axes
            ApplyBone("Hips", pose.Hips, alpha);
            ApplyBone("Spine", pose.Spine, alpha);
            ApplyBone("Spine1", pose.Spine1, alpha);
            ApplyBone("Spine2", pose.Spine2, alpha);

            Vector3 neckRot = pose.Neck;
            Vector3 headRot = pose.Head;
            if (hasHeadLook)
            {
                neckRot.x += headLookPitch * 0.35f;
                neckRot.y += headLookYaw * 0.35f;
                headRot.x += headLookPitch * 0.65f;
                headRot.y += headLookYaw * 0.65f;
            }
            ApplyBone("Neck", neckRot, alpha);
            ApplyBone("Head", headRot, alpha);

            ApplyBone("LeftShoulder", pose.LeftShoulder, alpha);
            ApplyBone("LeftArm", pose.LeftArm, alpha);
            ApplyBone("LeftForeArm", pose.LeftForeArm, alpha);
            ApplyBone("LeftHand", pose.LeftHand, alpha);
            ApplyBone("RightShoulder", pose.RightShoulder, alpha);
            ApplyBone("RightArm", pose.RightArm, alpha);
            ApplyBone("RightForeArm", pose.RightForeArm, alpha);
            ApplyBone("RightHand", pose.RightHand, alpha);
            ApplyBone("LeftUpLeg", pose.LeftUpLeg, alpha);
            ApplyBone("LeftLeg", pose.LeftLeg, alpha);
            ApplyBone("LeftFoot", pose.LeftFoot, alpha);
            ApplyBone("RightUpLeg", pose.RightUpLeg, alpha);
            ApplyBone("RightLeg", pose.RightLeg, alpha);
            ApplyBone("RightFoot", pose.RightFoot, alpha);
        }

        private void ApplyBone(string key, Vector3 threeEulerRad, float alpha)
        {
            if (!bindings.TryGetValue(key, out BoneBinding b) || b.Bone == null) return;

            Quaternion qDeltaRoot = ThreeEulerToUnityQuat(threeEulerRad.x, threeEulerRad.y, threeEulerRad.z, b.IsArmOrder);
            Quaternion qInBoneLocal = b.InvRestInRootRot * qDeltaRoot * b.RestInRootRot;
            Quaternion targetLocal = b.RestLocalRot * qInBoneLocal;

            if (alpha >= 0.999f)
            {
                b.Bone.localRotation = targetLocal;
            }
            else
            {
                b.Bone.localRotation = Quaternion.Slerp(b.Bone.localRotation, targetLocal, alpha);
            }
        }

        /// <summary>
        /// Converts a Three.js RH glTF bone Euler (radians; +X=left, +Y=up, +Z=fwd) into a Unity LH
        /// boss-root quaternion (+X=right, +Y=up, +Z=fwd) preserving exact XYZ / YXZ intrinsic order.
        /// </summary>
        public static Quaternion ThreeEulerToUnityQuat(float rx, float ry, float rz, bool yxzOrder)
        {
            Quaternion qx = Quaternion.AngleAxis(rx * Mathf.Rad2Deg, Vector3.right);
            Quaternion qy = Quaternion.AngleAxis(-ry * Mathf.Rad2Deg, Vector3.up);
            Quaternion qz = Quaternion.AngleAxis(-rz * Mathf.Rad2Deg, Vector3.forward);
            return yxzOrder ? (qy * qx * qz) : (qx * qy * qz);
        }

        private static float SmoothStep(float x, float edge0, float edge1)
        {
            if (x <= edge0) return 0f;
            if (x >= edge1) return 1f;
            float t = (x - edge0) / (edge1 - edge0);
            return t * t * (3f - 2f * t);
        }

        private static string StripMixamo(string name)
        {
            if (name.StartsWith("mixamorig:")) return name.Substring(10);
            if (name.StartsWith("mixamorig1:")) return name.Substring(11);
            if (name.StartsWith("mixamorig2:")) return name.Substring(11);
            return name;
        }

        private static bool IsTrackedBone(string name)
        {
            switch (name)
            {
                case "Hips":
                case "Spine":
                case "Spine1":
                case "Spine2":
                case "Neck":
                case "Head":
                case "LeftShoulder":
                case "LeftArm":
                case "LeftForeArm":
                case "LeftHand":
                case "RightShoulder":
                case "RightArm":
                case "RightForeArm":
                case "RightHand":
                case "LeftUpLeg":
                case "LeftLeg":
                case "LeftFoot":
                case "RightUpLeg":
                case "RightLeg":
                case "RightFoot":
                    return true;
                default:
                    return false;
            }
        }

        private static float GetArmExtendMultiplier(string name)
        {
            switch (name)
            {
                case "RightArm":
                case "LeftArm":
                    return 0.18f;
                case "RightForeArm":
                case "LeftForeArm":
                    return 0.32f;
                case "RightHand":
                case "LeftHand":
                    return 0.36f;
                default:
                    return 0f;
            }
        }
    }
}
