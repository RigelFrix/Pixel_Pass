using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Post-mixer procedural pose overlays ported from RigelFrix.github.io (loco/procedural-pose.js):
    /// 1. Sprint arc lean, chest twist, shoulder roll, and foot steering along curved running arcs.
    /// 2. Critically-damped additive landing cushion spring (applyLandCushion) for grounded normal landings.
    /// Disabled automatically during root-motion and aerial special moves.
    /// </summary>
    public static class CharacterProceduralPose
    {
        public static void ApplySprintArcPose(
            CharacterRigController rig,
            Transform rootTransform,
            CharacterLocomotionState state,
            bool hasLockTarget,
            CharacterLocomotionConfig config = null,
            float modelToWorldScale = 1f)
        {
            if (rig == null || rootTransform == null || state == null) return;
            if (hasLockTarget || state.Turning180 || state.IsInSpecialMove) return;

            float twist = state.ChestTwist;
            if (!(Mathf.Abs(state.Bank) > 0.002f || Mathf.Abs(twist) > 0.01f || state.Sprint > 0.05f))
            {
                return;
            }

            Vector3 faceForward = rootTransform.forward;
            Vector3 faceRight = rootTransform.right;
            Vector3 worldUp = Vector3.up;

            float bank = state.Bank;
            float turnLead = state.TurnLead;
            float sprintAmt = Mathf.Clamp01(state.Sprint);
            float twistAmt = twist * (0.7f + 0.3f * sprintAmt);
            float inside = bank >= 0f ? 1f : -1f;
            // In Unity LH: turning right has bank < 0 and twist > 0, so twist fallback negates sign to match bank.
            float shoulderSide = Mathf.Abs(bank) > 1e-4f
                ? Mathf.Sign(bank)
                : (Mathf.Abs(twist) > 1e-4f ? -Mathf.Sign(twist) : 1f);

            // Smoothly activate exaggerated low, lean overdrive posture ONLY when evolving past Run into Evolved Sprint.
            float evolvedT = Mathf.Clamp01(state.GaitLevel - 1f);
            float evolvedSmooth = evolvedT * evolvedT * (3f - 2f * evolvedT);
            float evolvedAmt = (state.Airborne || state.Falling) ? 0f : (evolvedSmooth * sprintAmt);
            float evolvedHipDrop = evolvedAmt * (config != null ? config.evolvedSprintHipDrop : 0.08f);
            float evolvedLeanRad = evolvedAmt * (config != null ? config.evolvedSprintLeanDeg : 18.0f) * Mathf.Deg2Rad;
            float evolvedHeadCounter = config != null ? config.evolvedSprintHeadCounterPitchRatio : 0.78f;

            // Port world-niko.js leanDrop + inward CoM hip shift + grounded Evolved Sprint lower center-of-gravity
            // so the whole body drops lower and carves forward while FootIK keeps feet planted cleanly.
            if ((Mathf.Abs(bank) > 0.002f || evolvedHipDrop > 0.0005f) && rig.TryGetBone("Hips", out Transform hipsBone) && hipsBone != null)
            {
                float leanDropScale = config != null ? config.bankLeanDrop : 0.12f;
                float hipShiftScale = config != null ? config.bankHipShift : 0.14f;
                float leanDrop = Mathf.Abs(bank) * leanDropScale * Mathf.Lerp(0.35f, 1f, sprintAmt) + evolvedHipDrop;
                // Turning right has bank < 0, so -bank > 0 shifts hips toward +faceRight (into the turn).
                float hipShift = -bank * hipShiftScale;
                Vector3 wp = hipsBone.position;
                wp += faceRight * hipShift;
                float minY = rootTransform.position.y + 0.26f * Mathf.Max(0.25f, modelToWorldScale);
                wp.y = Mathf.Max(minY, wp.y - leanDrop);
                hipsBone.position = wp;
            }

            // Full-body inward carve bank distributed from pelvis through upper chest (~0.94 * bank total),
            // with head counter-stabilization to keep gaze level on the path.
            RotateBone(rig, "Hips", faceForward, bank * 0.34f);
            RotateBone(rig, "Hips", worldUp, -twistAmt * 0.18f);
            if (evolvedLeanRad > 1e-4f)
            {
                RotateBone(rig, "Hips", faceRight, evolvedLeanRad * 0.15f);
            }
            RotateBone(rig, "LeftUpLeg", faceForward, bank * 0.08f);
            RotateBone(rig, "RightUpLeg", faceForward, bank * 0.08f);

            RotateBone(rig, "Spine", worldUp, twistAmt * 0.28f + turnLead * 0.10f);
            RotateBone(rig, "Spine", faceForward, bank * 0.28f);
            RotateBone(rig, "Spine1", faceForward, bank * 0.16f);
            RotateBone(rig, "Spine2", worldUp, twistAmt * 0.42f + turnLead * 0.16f);
            RotateBone(rig, "Spine2", faceForward, bank * 0.16f);
            RotateBone(rig, "Neck", worldUp, twistAmt * 0.18f);
            RotateBone(rig, "Head", worldUp, twistAmt * 0.30f + turnLead * 0.18f);
            RotateBone(rig, "Head", faceForward, -bank * 0.46f);

            float forwardPitch = sprintAmt * 0.12f + Mathf.Abs(twistAmt) * 0.04f;
            RotateBone(rig, "Spine", faceRight, forwardPitch * 0.55f + evolvedLeanRad * 0.30f);
            if (evolvedLeanRad > 1e-4f)
            {
                RotateBone(rig, "Spine1", faceRight, evolvedLeanRad * 0.30f);
            }
            RotateBone(rig, "Spine2", faceRight, forwardPitch * 0.45f + evolvedLeanRad * 0.25f);
            if (evolvedLeanRad > 1e-4f && evolvedHeadCounter > 1e-4f)
            {
                float headLift = evolvedLeanRad * evolvedHeadCounter;
                RotateBone(rig, "Neck", faceRight, -headLift * 0.38f);
                RotateBone(rig, "Head", faceRight, -headLift * 0.62f);
            }

            float shoulderRoll = (Mathf.Abs(bank) * 0.32f + Mathf.Abs(twistAmt) * 0.22f) * shoulderSide;
            RotateBone(rig, "LeftShoulder", faceForward, -shoulderRoll * 0.85f);
            RotateBone(rig, "RightShoulder", faceForward, shoulderRoll * 0.85f);
            RotateBone(rig, "LeftArm", worldUp, twistAmt * 0.18f);
            RotateBone(rig, "RightArm", worldUp, twistAmt * 0.18f);

            float footAmt = Mathf.Clamp01(sprintAmt * 1.1f);
            float plantFoot = Mathf.Clamp(-twistAmt * 0.22f * footAmt, -0.18f, 0.18f);
            float bankFoot = inside * Mathf.Abs(bank) * 0.05f * footAmt;
            RotateBone(rig, "LeftFoot", worldUp, plantFoot + bankFoot);
            RotateBone(rig, "LeftFoot", faceForward, -bank * 0.22f);
            RotateBone(rig, "RightFoot", worldUp, plantFoot - bankFoot);
            RotateBone(rig, "RightFoot", faceForward, -bank * 0.22f);
            RotateBone(rig, "LeftLeg", worldUp, plantFoot * 0.25f);
            RotateBone(rig, "RightLeg", worldUp, plantFoot * 0.25f);
        }

        public static void ApplyLandCushion(
            CharacterRigController rig,
            Transform rootTransform,
            CharacterLocomotionState state,
            float modelToWorldScale,
            float dt)
        {
            if (rig == null || rootTransform == null || state == null) return;

            float stepDt = Mathf.Clamp(dt, 0f, 0.05f);
            float x = state.LandCushion;
            float v = state.LandCushionVel;

            if (stepDt > 1e-5f && (Mathf.Abs(x) > 1e-5f || Mathf.Abs(v) > 1e-5f))
            {
                const float k = 220f;
                const float c = 26f;
                float acc = -k * x - c * v;
                v += acc * stepDt;
                x = Mathf.Clamp(x + v * stepDt, -0.055f, 0.02f);
                if (Mathf.Abs(x) < 0.0005f && Mathf.Abs(v) < 0.005f)
                {
                    x = 0f;
                    v = 0f;
                }
                state.LandCushion = x;
                state.LandCushionVel = v;
            }

            float compress = Mathf.Max(0f, -x);
            if (compress < 0.001f || state.Airborne || state.Falling || state.HardLanding || state.MediumLanding)
            {
                return;
            }

            if (!state.Jumping && rig.TryGetBone("Hips", out Transform hips) && hips != null)
            {
                Vector3 lp = hips.localPosition;
                float dropWorld = compress * 0.75f * modelToWorldScale;
                float minY = 0.26f * modelToWorldScale;
                // Apply vertical compression in world up converted into Hips parent space
                Vector3 worldPos = hips.position;
                worldPos.y = Mathf.Max(rootTransform.position.y + minY, worldPos.y - dropWorld);
                hips.position = worldPos;
            }

            Vector3 faceRight = rootTransform.right;
            float spineRad = Mathf.Clamp(compress * 3.8f, 0f, 0.22f);
            RotateBone(rig, "Spine", faceRight, spineRad * 0.55f);
            RotateBone(rig, "Spine2", faceRight, spineRad * 0.45f);
            RotateBone(rig, "Neck", faceRight, -spineRad * 0.40f);
            RotateBone(rig, "Head", faceRight, -spineRad * 0.55f);
        }

        private static void RotateBone(CharacterRigController rig, string boneName, Vector3 worldAxis, float radians)
        {
            if (Mathf.Abs(radians) <= 1e-5f) return;
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null || bone.parent == null) return;

            Quaternion delta = Quaternion.AngleAxis(radians * Mathf.Rad2Deg, worldAxis);
            bone.rotation = delta * bone.rotation;
        }
    }
}
