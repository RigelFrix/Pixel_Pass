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
        public Transform StompFoot => bindings.TryGetValue("LeftFoot", out var foot) ? foot.Bone : null;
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

        // Keep the outgoing pose across the hand change. Blend into the next
        // loaded pose directly, without passing through the idle guard.
        public void CaptureFollowThrough()
        {
            foreach (var b in bindings.Values)
            {
                b.ChainPosition = b.Bone.localPosition;
                b.ChainRotation = b.Bone.localRotation;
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
                    b.Bone.SetLocalPositionAndRotation(
                        Vector3.Lerp(b.ChainPosition, b.Bone.localPosition, blend),
                        Quaternion.Slerp(b.ChainRotation, b.Bone.localRotation, blend));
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
                Vector3 rootOffset = new Vector3(-pose.HipsPos.x, pose.HipsPos.y, pose.HipsPos.z) * BakedBossScale;
                Transform hipsParent = hipsBinding.Bone.parent;
                Vector3 localOffset = hipsParent != null && bossRoot != null
                    ? hipsParent.InverseTransformVector(bossRoot.TransformVector(rootOffset))
                    : rootOffset;
                hipsBinding.Bone.localPosition = Vector3.Lerp(
                    hipsBinding.Bone.localPosition,
                    hipsBinding.RestLocalPos + localOffset,
                    alpha);
            }

            // Remove last frame's arm extension before solving the new pose.
            foreach (var pair in bindings)
            {
                BoneBinding b = pair.Value;
                if (b.IsArmOrder || b == leftHandBinding || b == rightHandBinding)
                    b.Bone.localPosition = b.RestLocalPos;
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
