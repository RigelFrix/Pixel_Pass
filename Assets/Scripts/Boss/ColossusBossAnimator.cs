using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Boss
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
    }

    /// <summary>
    /// Additive root-space recoil offsets layered cleanly over the boss's base animation pose
    /// without mutating or feeding back into the base pose Slerp state.
    /// </summary>
    public struct ColossusBossRecoilOffsets
    {
        public Vector3 HipsPos;
        public Vector3 Hips;
        public Vector3 Spine;
        public Vector3 Spine1;
        public Vector3 Spine2;
        public Vector3 Neck;
        public Vector3 Head;
        public Vector3 LeftShoulder;
        public Vector3 RightShoulder;
        public Vector3 LeftArm;
        public Vector3 RightArm;

        public bool HasRecoil =>
            HipsPos.sqrMagnitude > 1e-7f ||
            Hips.sqrMagnitude > 1e-6f ||
            Spine.sqrMagnitude > 1e-6f ||
            Spine1.sqrMagnitude > 1e-6f ||
            Spine2.sqrMagnitude > 1e-6f ||
            Neck.sqrMagnitude > 1e-6f ||
            Head.sqrMagnitude > 1e-6f ||
            LeftShoulder.sqrMagnitude > 1e-6f ||
            RightShoulder.sqrMagnitude > 1e-6f ||
            LeftArm.sqrMagnitude > 1e-6f ||
            RightArm.sqrMagnitude > 1e-6f;
    }

    /// <summary>
    /// Procedural idle, pursuit and committed attacks on the Colossus bind pose.
    /// Root-space rotations preserve the imported rig's bone roll. The striking arm
    /// is solved last so a single ground-relative arc works at either boss scale.
    /// </summary>
    public sealed class ColossusBossAnimator
    {
        private const float BakedBossScale = 2.65f;

        // Planted lower-body stance shared by Idle & Punch (world-boss-anim.js PLANTED_LOWER_BODY)
        private static readonly Vector3 PlantedHipsPos = new(0f, 0.01025f, 0f);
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
            public Vector3 ChainPosition;
            public Quaternion ChainRotation;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
        }

        private readonly Dictionary<string, BoneBinding> bindings = new(24);
        private Transform bossRoot;
        private BoneBinding hipsBinding;
        private BoneBinding rightHandBinding;
        private BoneBinding leftHandBinding;
        private Vector3 leftPalm, rightPalm;

        public bool IsBound => hipsBinding != null && hipsBinding.Bone != null;
        public Transform RightHandBone => rightHandBinding?.Bone;
        public Transform LeftHandBone => leftHandBinding?.Bone;
        public Transform LeftFootBone => bindings.TryGetValue("LeftFoot", out var foot) ? foot.Bone : null;
        public Transform RightFootBone => bindings.TryGetValue("RightFoot", out var foot) ? foot.Bone : null;
        public Transform StompFoot => LeftFootBone;
        public Transform HeadBone => bindings.TryGetValue("Head", out BoneBinding b) ? b.Bone : null;

        public void Bind(Transform root)
        {
            bossRoot = root;
            bindings.Clear();
            hipsBinding = null;
            rightHandBinding = null;
            leftHandBinding = null;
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
                    BaseLocalPos = t.localPosition,
                    BaseLocalRot = t.localRotation,
                    RestInRootRot = restInRoot,
                    InvRestInRootRot = Quaternion.Inverse(restInRoot),
                    IsArmOrder = clean == "LeftArm" || clean == "RightArm" || clean == "LeftForeArm" || clean == "RightForeArm",
                };
                bindings[clean] = b;
            }

            bindings.TryGetValue("Hips", out hipsBinding);
            bindings.TryGetValue("RightHand", out rightHandBinding);
            bindings.TryGetValue("LeftHand", out leftHandBinding);
            leftPalm = PalmOffset(LeftHandBone);
            rightPalm = PalmOffset(RightHandBone);
        }

        // Measured from the wrist to the contact pad of the curled fingers in the bind mesh.
        private Vector3 PalmOffset(Transform hand)
        {
            return hand == null ? Vector3.zero :
                hand.InverseTransformVector(bossRoot.TransformVector(new Vector3(0f, -0.418f, 0.247f)));
        }

        public Vector3 Palm(bool left)
        {
            Transform hand = left ? LeftHandBone : RightHandBone;
            return hand != null ? hand.TransformPoint(left ? leftPalm : rightPalm) : Vector3.zero;
        }

        public static ColossusBossPose ComputePose(
            ColossusBossState state, float time, float runPhase,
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

        /// <summary>
        /// Returns true on the exact frame the titan's heavy braking catch-foot slams down to halt its knockback skid.
        /// </summary>
        public static bool IsStaggerStompFrame(float prevNorm, float curNorm) => prevNorm < 0.54f && curNorm >= 0.54f;

        /// <summary>
        /// Procedural heavyweight titan skid-stagger animation sample synchronized to live knockback velocity:
        ///   Beat 1 (0.00-0.14): Explosive upper-body shock snap (chest arch + asymmetric twist + counterweight arm flare)
        ///                       with delayed secondary head whip follow-through.
        ///   Beat 2 (0.14-0.58): Wide low foot-scraping ground-brake skid driven by live slide speed (lead foot plowing
        ///                       forward, rear foot braced wide, knees deeply bent, subtle terrain-grinding shudder).
        ///   Beat 3 (0.58-0.76): Final braking stomp catch, low crouched mass absorption, heavy torso heave &amp; chin drop.
        ///   Beat 4 (0.76-0.90): Exhausted counter-balance weight shift, heavy reset step, and slow glaring head lift.
        ///   Beat 5 (0.90-1.00): Weighted ease-out settle seamlessly back into Idle combat guard.
        /// </summary>
        public static ColossusBossPose ComputeStaggerPose(
            float norm,
            Vector3 localForceDir,
            float hitSideX,
            float intensity,
            float time,
            float slideSpeed01 = 0f)
        {
            ColossusBossPose idle = ComputePose(ColossusBossState.Idle, time, 0f);
            float u = Mathf.Clamp01(norm);
            if (u >= 0.999f) return idle;

            float amp = Mathf.Clamp(intensity, 0.55f, 1.38f);
            float slide01 = Mathf.Clamp01(slideSpeed01);
            float frontBack = Mathf.Clamp(-localForceDir.z, -1f, 1f);
            float sidePush = Mathf.Clamp(localForceDir.x, -1f, 1f);
            if (Mathf.Abs(frontBack) < 0.25f && Mathf.Abs(sidePush) < 0.25f)
            {
                frontBack = 1f;
            }

            float frontSign = frontBack >= 0f ? 1f : -1f;
            float rawTwist = -hitSideX * frontSign * 0.85f - sidePush * 0.45f;
            float twistSign = Mathf.Abs(rawTwist) < 0.24f ? -0.38f : Mathf.Clamp(rawTwist, -1f, 1f);
            bool catchRight = twistSign <= 0f;

            // Five-beat skid-coupled envelopes (every Pow base clamped strictly >= 0 for NaN safety).
            // Starts immediately in an unmistakable shock recoil at u=0 (never returning upright idle on frame 0!)
            // so confirmed heavy hits decisively break the boss out of its previous walk/idle/attack pose.
            float shockRise = Mathf.Lerp(0.72f, 1.00f, EaseOutCubic(Mathf.InverseLerp(0.00f, 0.075f, u)));
            float shock = shockRise * (1f - Smoothstep(0.18f, 0.44f, u));
            float headRise = Mathf.Lerp(0.30f, 1.00f, EaseOutCubic(Mathf.InverseLerp(0.015f, 0.145f, u)));
            float headBack = headRise * (1f - Smoothstep(0.24f, 0.46f, u));
            float skidCurve = Smoothstep(0.04f, 0.18f, u) * (1f - Smoothstep(0.52f, 0.74f, u));
            float skidEffort = Mathf.Clamp01(Mathf.Max(skidCurve, slide01 * (1f - Smoothstep(0.56f, 0.78f, u))));
            float headStrain = Smoothstep(0.32f, 0.56f, u) * (1f - Smoothstep(0.76f, 0.92f, u));
            float stompSink = Smoothstep(0.48f, 0.60f, u) * (1f - Smoothstep(0.72f, 0.92f, u));
            float resetStepLift = Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.74f, 0.92f, u)) * Mathf.PI));
            float heave = Smoothstep(0.50f, 0.66f, u) * (1f - Smoothstep(0.80f, 0.96f, u));
            float sway = Mathf.Sin(Mathf.Clamp01(Mathf.InverseLerp(0.48f, 0.94f, u)) * Mathf.PI * 1.35f) *
                         (1f - Smoothstep(0.82f, 0.96f, u));
            float idleBlend = Smoothstep(0.88f, 1.00f, u);

            // Subtle high-frequency terrain-scraping shudder while skidding fast across stone/ground
            float groundChatter = Mathf.Sin(time * 32f) * slide01 * (1f - idleBlend);

            ColossusBossPose pose = idle;

            // 1. Center-of-mass weight shift, low braced skid crouch & heavy mass absorption
            float lateralShift = (sidePush * 0.026f + (catchRight ? -0.032f : 0.032f) * skidEffort +
                                  (catchRight ? 0.018f : -0.018f) * sway) * amp;
            float verticalDrop = (-0.024f * shock - 0.064f * skidEffort - 0.042f * stompSink + groundChatter * 0.008f) * amp;
            float backShift = -0.062f * frontBack * (shock * 0.55f + skidEffort * 1.05f) * amp;
            pose.HipsPos = idle.HipsPos + new Vector3(lateralShift, verticalDrop, backShift);

            pose.Hips = idle.Hips + new Vector3(
                (-0.20f * frontBack * shock + 0.12f * skidEffort + 0.16f * heave) * amp,
                twistSign * 0.28f * (shock + skidEffort * 0.65f) * amp,
                (sidePush * 0.14f * shock + (catchRight ? 0.12f : -0.12f) * (skidEffort * 0.85f + stompSink * 0.50f) -
                 (catchRight ? 0.07f : -0.07f) * sway + groundChatter * 0.03f) * amp);

            // 2. Ribcage / Spine chain shock arch -> forward counter-skid strain -> heavy recovery heave
            Vector3 torsoTotal = new Vector3(
                (-0.76f * frontBack * shock + 0.26f * frontBack * skidEffort * (1f - shock * 0.7f) + 0.34f * heave) * amp,
                (twistSign * 0.68f * shock + twistSign * 0.36f * skidEffort - twistSign * 0.16f * sway) * amp,
                (sidePush * 0.28f * shock - twistSign * 0.18f * shock + (catchRight ? -0.15f : 0.15f) * sway) * amp);
            pose.Spine = idle.Spine + torsoTotal * 0.30f;
            pose.Spine1 = idle.Spine1 + torsoTotal * 0.34f;
            pose.Spine2 = idle.Spine2 + torsoTotal * 0.36f;

            // 3. Delayed secondary head whip -> fierce downward brace during skid -> heavy chin drop & lift
            Vector3 headTotal = new Vector3(
                (-0.84f * frontBack * headBack + 0.44f * headStrain) * amp,
                (twistSign * 0.48f * headBack - twistSign * 0.18f * headStrain) * amp,
                (sidePush * 0.24f * headBack - twistSign * 0.16f * headBack) * amp);
            pose.Neck = idle.Neck + headTotal * 0.36f;
            pose.Head = idle.Head + headTotal * 0.64f;

            // 4. Asymmetric shoulders & massive low-wide counterweight arms fighting the skid
            float leftFlare = (shock * (catchRight ? 0.66f : 0.90f) + skidEffort * 0.58f + heave * 0.18f) * amp;
            float rightFlare = (shock * (catchRight ? 0.90f : 0.66f) + skidEffort * 0.58f + heave * 0.18f) * amp;

            pose.LeftShoulder = idle.LeftShoulder + new Vector3(
                0f,
                -twistSign * 0.18f * (shock + skidEffort * 0.45f) * amp,
                0.22f * leftFlare);
            pose.RightShoulder = idle.RightShoulder + new Vector3(
                0f,
                -twistSign * 0.18f * (shock + skidEffort * 0.45f) * amp,
                -0.22f * rightFlare);

            pose.LeftArm = idle.LeftArm + new Vector3(
                (0.40f * frontBack * shock * (catchRight ? 0.55f : 1.0f) - 0.34f * skidEffort - 0.28f * heave) * amp,
                -0.24f * leftFlare,
                0.66f * leftFlare);
            pose.RightArm = idle.RightArm + new Vector3(
                (0.40f * frontBack * shock * (catchRight ? 1.0f : 0.55f) - 0.34f * skidEffort - 0.28f * heave) * amp,
                0.24f * rightFlare,
                -0.66f * rightFlare);

            pose.LeftForeArm = idle.LeftForeArm + new Vector3((0.26f * shock - 0.24f * skidEffort - 0.20f * heave) * amp, 0f, 0.10f * leftFlare);
            pose.RightForeArm = idle.RightForeArm + new Vector3((0.26f * shock - 0.24f * skidEffort - 0.20f * heave) * amp, 0f, -0.10f * rightFlare);

            // 5. Wide foot-scraping skid stance: both feet physically grounded & plowing the earth, then heavy reset step!
            Vector3 catchUpDelta = new Vector3(
                (0.42f * frontBack * skidEffort - 0.26f * resetStepLift) * amp,
                (catchRight ? -0.14f : 0.14f) * skidEffort * amp,
                (catchRight ? -0.24f : 0.24f) * (skidEffort + stompSink * 0.35f) * amp);
            Vector3 catchLegDelta = new Vector3(
                (0.56f * skidEffort + 0.34f * stompSink + 0.36f * resetStepLift + groundChatter * 0.06f) * amp,
                0f,
                0f);
            Vector3 catchFootDelta = new Vector3(
                (-0.24f * skidEffort - 0.20f * stompSink - 0.08f * resetStepLift) * amp,
                0f,
                0f);

            Vector3 leadUpDelta = new Vector3(
                (-0.52f * frontBack * (shock * 0.35f + skidEffort * 0.96f) - 0.14f * stompSink) * amp,
                (catchRight ? 0.12f : -0.12f) * skidEffort * amp,
                (catchRight ? 0.16f : -0.16f) * (skidEffort + stompSink * 0.30f) * amp);
            Vector3 leadLegDelta = new Vector3(
                (0.16f * shock + 0.44f * skidEffort + 0.36f * stompSink - groundChatter * 0.06f) * amp,
                0f,
                0f);
            Vector3 leadFootDelta = new Vector3(
                (-0.34f * (shock * 0.40f + skidEffort * 0.92f) - 0.14f * stompSink) * amp,
                0f,
                0f);

            if (catchRight)
            {
                pose.RightUpLeg = idle.RightUpLeg + catchUpDelta;
                pose.RightLeg = idle.RightLeg + catchLegDelta;
                pose.RightFoot = idle.RightFoot + catchFootDelta;
                pose.LeftUpLeg = idle.LeftUpLeg + leadUpDelta;
                pose.LeftLeg = idle.LeftLeg + leadLegDelta;
                pose.LeftFoot = idle.LeftFoot + leadFootDelta;
            }
            else
            {
                pose.LeftUpLeg = idle.LeftUpLeg + catchUpDelta;
                pose.LeftLeg = idle.LeftLeg + catchLegDelta;
                pose.LeftFoot = idle.LeftFoot + catchFootDelta;
                pose.RightUpLeg = idle.RightUpLeg + leadUpDelta;
                pose.RightLeg = idle.RightLeg + leadLegDelta;
                pose.RightFoot = idle.RightFoot + leadFootDelta;
            }

            return idleBlend > 0.001f ? LerpPose(pose, idle, idleBlend) : pose;
        }

        private static ColossusBossPose LerpPose(in ColossusBossPose a, in ColossusBossPose b, float t)
        {
            return new ColossusBossPose
            {
                HipsPos = Vector3.Lerp(a.HipsPos, b.HipsPos, t),
                Hips = Vector3.Lerp(a.Hips, b.Hips, t),
                Spine = Vector3.Lerp(a.Spine, b.Spine, t),
                Spine1 = Vector3.Lerp(a.Spine1, b.Spine1, t),
                Spine2 = Vector3.Lerp(a.Spine2, b.Spine2, t),
                Neck = Vector3.Lerp(a.Neck, b.Neck, t),
                Head = Vector3.Lerp(a.Head, b.Head, t),
                LeftShoulder = Vector3.Lerp(a.LeftShoulder, b.LeftShoulder, t),
                LeftArm = Vector3.Lerp(a.LeftArm, b.LeftArm, t),
                LeftForeArm = Vector3.Lerp(a.LeftForeArm, b.LeftForeArm, t),
                LeftHand = Vector3.Lerp(a.LeftHand, b.LeftHand, t),
                RightShoulder = Vector3.Lerp(a.RightShoulder, b.RightShoulder, t),
                RightArm = Vector3.Lerp(a.RightArm, b.RightArm, t),
                RightForeArm = Vector3.Lerp(a.RightForeArm, b.RightForeArm, t),
                RightHand = Vector3.Lerp(a.RightHand, b.RightHand, t),
                LeftUpLeg = Vector3.Lerp(a.LeftUpLeg, b.LeftUpLeg, t),
                LeftLeg = Vector3.Lerp(a.LeftLeg, b.LeftLeg, t),
                LeftFoot = Vector3.Lerp(a.LeftFoot, b.LeftFoot, t),
                RightUpLeg = Vector3.Lerp(a.RightUpLeg, b.RightUpLeg, t),
                RightLeg = Vector3.Lerp(a.RightLeg, b.RightLeg, t),
                RightFoot = Vector3.Lerp(a.RightFoot, b.RightFoot, t),
            };
        }

        private static float EaseOutCubic(float t)
        {
            float c = 1f - Mathf.Clamp01(t);
            return 1f - c * c * c;
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        // Keep the outgoing pose across the hand change. Blend into the next
        // loaded pose directly, without passing through the idle guard.
        public void CaptureFollowThrough()
        {
            foreach (var b in bindings.Values)
            {
                b.ChainPosition = b.BaseLocalPos;
                b.ChainRotation = b.BaseLocalRot;
            }
        }

        public void ApplyStrike(in RegentStrike strike, float t, float time, float reach, float scale,
            float dt, float headPitch, float headYaw)
        {
            if (!IsBound) return;
            var pose = ComputePose(ColossusBossState.Idle, time, 0f);
            float weight = strike.Weight(t);
            float u = strike.SwingProgress(t);
            float side = strike.Left ? -1f : 1f;
            float tension = Mathf.Clamp01(t / strike.Windup);
            // Shoulders break first. The wrist catches up through centre, then the ribcage
            // rebounds against the planted hips while the striking arm carries through.
            float drive = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(strike.Windup - 0.055f, strike.Impact + 0.04f, t));
            float recoil = Mathf.Sin(Mathf.Clamp01((t - strike.ReleaseEnd) / 0.16f) * Mathf.PI);
            float fall = Mathf.SmoothStep(0f, 1f, u * u);
            float twist = side * (Mathf.Lerp(-1.01f, 1.18f, drive) - 0.21f * recoil);
            float pitch = 0.19f + 0.46f * drive + 0.16f * Mathf.Sin(u * Mathf.PI) - 0.12f * recoil;
            float bank = side * Mathf.Lerp(strike.Rake ? 0.45f : 0.16f, strike.Rake ? -0.38f : -0.13f, drive);
            if (strike.Stomp)
            {
                float knee = weight * (1f - fall);
                // Shift onto the right leg, chamber the left knee high, then hammer it down.
                pose.LeftUpLeg.x -= 1.62f * knee;
                pose.LeftLeg.x += 1.78f * knee;
                pose.LeftFoot.x -= 0.16f * knee;
                pitch = Mathf.Lerp(-0.18f, 0.86f, fall) - 0.22f * recoil;
                twist = Mathf.Lerp(0.36f, -0.43f, fall);
                bank = 0.34f * knee;
            }
            else if (strike.Slam)
            {
                twist = bank = 0f;
                pitch = Mathf.Lerp(-0.46f, 1.37f, fall) - 0.17f * recoil;
            }
            else
            {
                float shoulder = side * weight * Mathf.Lerp(-0.27f, 0.37f, drive);
                pose.RightShoulder.y += shoulder;
                pose.LeftShoulder.y += shoulder;
            }
            Vector3 bend = new(pitch, twist, bank);
            pose.Spine = Vector3.Lerp(pose.Spine, bend * 0.33f, weight);
            pose.Spine1 = Vector3.Lerp(pose.Spine1, bend * 0.34f, weight);
            pose.Spine2 = Vector3.Lerp(pose.Spine2, bend * 0.33f, weight);
            pose.Neck = Vector3.Lerp(pose.Neck, -bend * 0.32f, weight);
            pose.Head = Vector3.Lerp(pose.Head, -bend * 0.48f, weight);
            // Settle from the pursuit stride before committing to the exact strike arc.
            float entry = strike.FollowUp ? 1f : Mathf.Clamp01(t / 0.12f);
            ApplyPose(pose, entry < 1f ? 26f / (1f - entry) : 0f, dt, true, headPitch, headYaw);
            // Never feed an IK result into the next stride blend.
            if (entry < 1f) return;
            if (!strike.FollowUp) weight *= Mathf.SmoothStep(0f, 1f, (t - 0.12f) / 0.13f);

            if (strike.Stomp)
            {
                SolveArm(true, new Vector3(-1.12f, Mathf.Lerp(1.36f, 0.55f, fall), -0.38f) * scale, weight);
                SolveArm(false, new Vector3(0.87f, Mathf.Lerp(2.39f, 0.69f, fall), 1.06f) * scale, weight);
            }
            else if (strike.Slam)
            {
                // Gather both hands above the crest, then fold the whole spine over the impact.
                float y = Mathf.Lerp((2.87f + 0.19f * tension) * scale, strike.Height, fall);
                float forward = Mathf.Lerp(0.46f * scale, reach, Mathf.SmoothStep(0f, 1f, u * 1.6f));
                float separation = Mathf.Lerp(0.44f, 0.21f, fall) * scale;
                SolveArm(false, new Vector3(separation, y, forward), weight);
                SolveArm(true, new Vector3(-separation, y, forward), weight);
            }
            else
            {
                float angle = strike.SweepAngle(t) * Mathf.Deg2Rad;
                float extend = Mathf.SmoothStep(0f, 1f, u * 3f);
                float distance = Mathf.Lerp(1.54f * scale, reach, extend);
                float lift = (0.68f + 0.28f * tension) * scale;
                float y = strike.Rake
                    ? Mathf.Lerp(2.65f * scale - 0.69f, strike.Height, Mathf.SmoothStep(0f, 1f, 2f * u))
                        + Mathf.SmoothStep(0.69f, -0.69f, u)
                    : strike.Height + lift * (1f - extend);
                SolveArm(strike.Left, new Vector3(Mathf.Sin(angle) * distance, y, Mathf.Cos(angle) * distance), weight);
                SolveArm(!strike.Left, new Vector3(-side * 1.14f, 1.26f + 0.29f * drive, 0.91f - 1.56f * drive) * scale, weight);
            }

            if (strike.FollowUp && t < strike.Windup * 0.78f)
            {
                float blend = Mathf.SmoothStep(0f, 1f, t / (strike.Windup * 0.78f));
                foreach (var b in bindings.Values)
                {
                    b.BaseLocalPos = Vector3.Lerp(b.ChainPosition, b.BaseLocalPos, blend);
                    b.BaseLocalRot = Quaternion.Slerp(b.ChainRotation, b.BaseLocalRot, blend);
                    b.Bone.SetLocalPositionAndRotation(b.BaseLocalPos, b.BaseLocalRot);
                }
            }
        }

        // Analytic two-link IK to the palm, with the elbow outside the chest.
        // Keep a bounded amount of the original golem's telescoping stone-arm reach.
        private void SolveArm(bool left, Vector3 goal, float weight)
        {
            Transform hand = left ? LeftHandBone : RightHandBone;
            if (hand == null || !bindings.TryGetValue(left ? "LeftArm" : "RightArm", out var arm) ||
                !bindings.TryGetValue(left ? "LeftForeArm" : "RightForeArm", out var fore)) return;
            Transform a = arm.Bone, b = fore.Bone;
            Vector3 target = Vector3.Lerp(Palm(left), bossRoot.position + bossRoot.rotation * goal, weight);
            Vector3 aim = target - a.position;
            float upper = Vector3.Distance(a.position,b.position);
            float lower = Vector3.Distance(b.position,Palm(left));
            if (upper < 0.001f || lower < 0.001f || aim.sqrMagnitude < 0.0001f || weight <= 0f) return;
            // The palm offset itself does not telescope. Solve for extension of just the two links.
            float links = upper + Vector3.Distance(b.position, hand.position);
            float stretch = Mathf.Clamp(1f + (aim.magnitude / 0.985f - upper - lower) / links, 1f, 1.64f);
            b.localPosition *= stretch;
            hand.localPosition *= stretch;
            upper *= stretch;
            lower = Vector3.Distance(b.position, Palm(left));
            float d = Mathf.Clamp(aim.magnitude, Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
            Vector3 dir = aim.normalized;
            float along = (upper*upper - lower*lower + d*d) / (2f*d);
            Vector3 pole = bossRoot.rotation * new Vector3(left ? -1f : 1f, 0.32f, -0.85f);
            Vector3 outward = Vector3.ProjectOnPlane(pole, dir).normalized;
            Vector3 elbow = dir * along + outward * Mathf.Sqrt(Mathf.Max(0f, upper*upper - along*along));
            float blend = Mathf.SmoothStep(0f, 1f, weight * 3f);
            a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position-a.position, elbow) * a.rotation, blend);
            Vector3 end = a.position + dir*d;
            b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(Palm(left)-b.position, end-b.position) * b.rotation, blend);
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
                Vector3 safeHipsPos = IsFinite(pose.HipsPos) ? pose.HipsPos : Vector3.zero;
                Vector3 rootOffset = new Vector3(-safeHipsPos.x, safeHipsPos.y, safeHipsPos.z) * BakedBossScale;
                Transform hipsParent = hipsBinding.Bone.parent;
                Vector3 localOffset = hipsParent != null && bossRoot != null
                    ? hipsParent.InverseTransformVector(bossRoot.TransformVector(rootOffset))
                    : rootOffset;
                if (!IsFinite(hipsBinding.BaseLocalPos)) hipsBinding.BaseLocalPos = hipsBinding.RestLocalPos;
                if (IsFinite(localOffset))
                {
                    hipsBinding.BaseLocalPos = Vector3.Lerp(
                        hipsBinding.BaseLocalPos,
                        hipsBinding.RestLocalPos + localOffset,
                        alpha);
                }
                hipsBinding.Bone.localPosition = hipsBinding.BaseLocalPos;
            }

            // Remove last frame's arm extension before solving the new pose.
            foreach (var pair in bindings)
            {
                BoneBinding b = pair.Value;
                if (b.IsArmOrder || b == leftHandBinding || b == rightHandBinding)
                {
                    b.BaseLocalPos = b.RestLocalPos;
                    b.Bone.localPosition = b.RestLocalPos;
                }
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
            if (!IsFinite(threeEulerRad)) return;

            Quaternion qDeltaRoot = ThreeEulerToUnityQuat(threeEulerRad.x, threeEulerRad.y, threeEulerRad.z, b.IsArmOrder);
            Quaternion qInBoneLocal = b.InvRestInRootRot * qDeltaRoot * b.RestInRootRot;
            Quaternion targetLocal = b.RestLocalRot * qInBoneLocal;
            if (!IsFinite(targetLocal)) return;
            if (!IsFinite(b.BaseLocalRot)) b.BaseLocalRot = b.RestLocalRot;

            if (alpha >= 0.999f)
            {
                b.BaseLocalRot = targetLocal;
            }
            else
            {
                b.BaseLocalRot = Quaternion.Slerp(b.BaseLocalRot, targetLocal, alpha);
            }
            b.Bone.localRotation = b.BaseLocalRot;
        }

        /// <summary>
        /// Layers transient second-order hit recoil directly over the posed skeleton without
        /// modifying <c>BaseLocalPos</c> / <c>BaseLocalRot</c> so recoil never drifts or accumulates.
        /// </summary>
        public void ApplyRecoilOverlay(in ColossusBossRecoilOffsets recoil)
        {
            if (!IsBound || !recoil.HasRecoil) return;

            if (hipsBinding != null && hipsBinding.Bone != null && recoil.HipsPos.sqrMagnitude > 1e-7f && IsFinite(recoil.HipsPos))
            {
                Vector3 rootOffset = new Vector3(-recoil.HipsPos.x, recoil.HipsPos.y, recoil.HipsPos.z) * BakedBossScale;
                Transform hipsParent = hipsBinding.Bone.parent;
                Vector3 localOffset = hipsParent != null && bossRoot != null
                    ? hipsParent.InverseTransformVector(bossRoot.TransformVector(rootOffset))
                    : rootOffset;
                Vector3 nextPos = hipsBinding.Bone.localPosition + localOffset;
                if (IsFinite(nextPos))
                {
                    hipsBinding.Bone.localPosition = nextPos;
                }
            }

            ApplyAdditiveBone("Hips", recoil.Hips);
            ApplyAdditiveBone("Spine", recoil.Spine);
            ApplyAdditiveBone("Spine1", recoil.Spine1);
            ApplyAdditiveBone("Spine2", recoil.Spine2);
            ApplyAdditiveBone("Neck", recoil.Neck);
            ApplyAdditiveBone("Head", recoil.Head);
            ApplyAdditiveBone("LeftShoulder", recoil.LeftShoulder);
            ApplyAdditiveBone("RightShoulder", recoil.RightShoulder);
            ApplyAdditiveBone("LeftArm", recoil.LeftArm);
            ApplyAdditiveBone("RightArm", recoil.RightArm);
        }

        private void ApplyAdditiveBone(string key, Vector3 threeEulerRad)
        {
            if (!IsFinite(threeEulerRad) || threeEulerRad.sqrMagnitude < 1e-6f) return;
            if (!bindings.TryGetValue(key, out BoneBinding b) || b.Bone == null) return;

            Quaternion qDeltaRoot = ThreeEulerToUnityQuat(threeEulerRad.x, threeEulerRad.y, threeEulerRad.z, b.IsArmOrder);
            Quaternion qInBoneLocal = b.InvRestInRootRot * qDeltaRoot * b.RestInRootRot;
            Quaternion nextRot = b.Bone.localRotation * qInBoneLocal;
            if (IsFinite(nextRot))
            {
                b.Bone.localRotation = nextRot;
            }
        }

        private static bool IsFinite(Vector3 v) =>
            float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        private static bool IsFinite(Quaternion q) =>
            float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);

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

    }
}
